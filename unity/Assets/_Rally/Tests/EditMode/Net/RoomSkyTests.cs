using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.Net;

namespace Rally.Tests.Net
{
    /// <summary>
    /// One sky for a room (owner 2026-12-17, Net/RoomSky): a host and guests on their own clocks, linked by an in-memory wire
    /// (every message through JSON, as the data channel carries it), end with the same sky inputs: the TIME choice, the scene's
    /// moment as it runs on, the WEATHER choice, the host's forecast (so the same resolved weather, precipitation and fog), the
    /// aurora, snow cover and winter road that follow from them, and the link's forced extras; late joiners and rejoins too.
    /// </summary>
    public class RoomSkyTests
    {
        const double Lat = 61.12, Lon = 10.47;   // Lillehammer
        static readonly DateTime Scene = new DateTime(2026, 12, 17, 13, 30, 0, DateTimeKind.Utc);

        /// <summary>A room on one wire: the host and guests, each with its own clock (ms), messages delivered by <see cref="Pump"/>.</summary>
        sealed class Room
        {
            public readonly Session Host;
            public readonly Dictionary<string, Session> Guests = new Dictionary<string, Session>();
            public readonly Dictionary<string, double> Clocks = new Dictionary<string, double>();
            readonly Queue<(string from, string to, string json)> queue = new Queue<(string, string, string)>();
            public readonly List<(string to, Dictionary<string, object> m)> Log = new List<(string, Dictionary<string, object>)>();

            sealed class Wire : IPeerTransport
            {
                readonly Room room; readonly string me;
                public Wire(Room r, string id) { room = r; me = id; }
                public bool Send(string id, Dictionary<string, object> msg, string label)
                {
                    room.Log.Add((id, msg));
                    room.queue.Enqueue((me, id, Json.Stringify(msg)));
                    return true;
                }
                public bool IsOpen(string id, string label) => true;
                public void Disconnect(string id) { }
                public void Close() { }
            }

            public Room(double hostClock)
            {
                Clocks["host"] = hostClock;
                Host = new Session("HOST", "porsche", new Wire(this, "host"), () => Clocks["host"]) { IsHost = true };
            }

            /// <summary>A Unity guest (ctl channel) joins: its own clock, the host's accept, both ctl channels open.</summary>
            public Session Join(string id, double clock, bool ctl = true)
            {
                Clocks[id] = clock;
                var g = new Session(id.ToUpperInvariant(), "porsche", new Wire(this, id), () => Clocks[id]);
                Guests[id] = g;
                g.SetHostConnection("nrr-ROOM", ctl);
                Host.AcceptGuest(id, id.ToUpperInvariant(), "porsche", ctl);
                if (ctl) Host.OpenCtl(id);
                Pump();
                return g;
            }

            public void Pump()
            {
                for (int n = 0; queue.Count > 0 && n < 10000; n++)
                {
                    var (from, to, json) = queue.Dequeue();
                    var msg = Json.ParseObject(json);
                    if (from == "host") { if (Guests.TryGetValue(to, out var g) && !g.Closed) g.OnGuestData(msg); }
                    else if (to == "nrr-ROOM") Host.OnHostData(from, msg);
                }
            }

            /// <summary>Real time passes for everyone; heartbeats go both ways (the guests' clocks align on the host's).</summary>
            public void Advance(double ms)
            {
                for (double done = 0; done < ms; done += 1000)   // in steps of the heartbeat, or a quiet peer times out
                {
                    double step = Math.Min(1000, ms - done);
                    foreach (var k in Clocks.Keys.ToList()) Clocks[k] += step;
                    Host.Tick(Clocks["host"]);
                    foreach (var kv in Guests) if (!kv.Value.Closed) kv.Value.Tick(Clocks[kv.Key]);
                    Pump();
                }
            }
        }

        /// <summary>A MET-like forecast: hourly for 60 h, then 6-hourly to 10 days (91 steps), rain and fog in places, temperature and humidity.</summary>
        static Forecast MetLike(DateTime first)
        {
            var f = new Forecast();
            var t = first;
            for (int i = 0; i < 91; i++)
            {
                float u = i * 0.37f;
                var w = WeatherState.Layers(0.5f + 0.5f * MathF.Sin(u), 0.3f + 0.3f * MathF.Cos(u), 0.2f, i % 7 == 3 ? 0.8f : 0f, WeatherSource.Forecast, 2f + i % 9, (i * 37) % 360);
                w.TempC = -6f + 4f * MathF.Sin(u * 0.5f);
                w.Humidity = 0.7f + 0.3f * MathF.Cos(u);
                w.PrecipMmH = i % 5 == 1 ? 1.4f : 0f;
                w.Phase = i % 5 == 1 ? PrecipKind.Snow : PrecipKind.None;
                f.Steps.Add(new ForecastStep(t, w));
                t = t.AddHours(i < 60 ? 1 : 6);
            }
            return f;
        }

        /// <summary>The host's sky as GameController builds it (GameController.RoomSky.cs) from its full forecast.</summary>
        static RoomSky HostSky(TimeChoice choice, DateTime sceneUtc, double hostMs, WeatherMode mode, Forecast full) => new RoomSky
        {
            Choice = choice, SceneUtc = sceneUtc, HostAtMs = hostMs, Weather = mode, Status = full != null ? ForecastStatus.Ready : ForecastStatus.None,
            Forecast = RoomSky.Slice(full, sceneUtc),
        };

        /// <summary>Everything the sky, weather, snow and winter road are drawn from at one moment (SkyAndTime, GroundFog, WinterRoads).</summary>
        static string Inputs(TimeChoice choice, DateTime utc, WeatherMode mode, Forecast f)
        {
            var w = WeatherChoice.Resolve(mode, f, utc, Lat);
            var sun = SunPosition.At((float)Lat, (float)Lon, utc);
            var au = Aurora.For(utc, Lat, Lon, (float)sun.Apparent, w.Cloud, 0);
            var day = OsloTime.ToLocal(utc).Date;
            return FormattableString.Invariant(
                $"{choice.Mode} {utc:yyyy-MM-dd HH:mm:ss} sun {sun.Apparent:0.000} cloud {w.Cloud:0.000} low {w.Low:0.000} fog {w.Fog:0.000} precip {w.PrecipMmH:0.000} {Precipitation.Kind(w)} temp {w.TempC:0.00} hum {w.Humidity:0.000} wind {w.WindMs:0.00}/{w.WindFromDeg:0} src {w.Source} aurora {au.Chance:0.000} snow {SnowCover.Ground(day, (float)Lat, 200f, false):0.000} road {WinterRoads.At(day, Lat, 200f, false, default)}");
        }

        [Test]
        public void GuestOnAnotherClockDrawsTheHostsSkyForTheWholeStage()
        {
            var room = new Room(5_000_000);
            var guest = room.Join("g", 123_456);   // the guest's clock is ~81 min behind the host's
            RoomSky got = null;
            guest.SkyReceived += s => got = s;
            room.Advance(1500);                    // a heartbeat round: the guest's clock is aligned on the host's
            Assert.Greater(guest.Clock.Samples, 0);

            var full = MetLike(new DateTime(2026, 12, 17, 13, 0, 0, DateTimeKind.Utc));
            room.Host.SendSky(HostSky(TimeChoice.Now, Scene, room.Clocks["host"], WeatherMode.Live, full));
            room.Pump();
            Assert.NotNull(got, "the guest receives the host's sky");

            // The stage runs for 3 h 20 min; the host's sky (full forecast, its clock) and the guest's (the sent slice, its own clock
            // mapped through the heartbeat) agree at every moment, including the forecast's rain, fog, wind and temperature.
            for (int i = 0; i <= 20; i++)
            {
                var hostUtc = room.Host.Sky.UtcAtHost(room.Clocks["host"]);
                var guestUtc = got.UtcAtLocal(room.Clocks["g"], guest.Clock);
                Assert.AreEqual(0, (guestUtc - hostUtc).TotalMilliseconds, 1.0, $"scene clock at step {i}");
                Assert.AreEqual(Inputs(TimeChoice.Now, hostUtc, WeatherMode.Live, full), Inputs(got.Choice, guestUtc, got.Weather, got.Forecast), $"step {i}");
                room.Advance(600_000);
            }
            Assert.AreEqual(Scene.AddMinutes(210), room.Host.Sky.UtcAtHost(room.Clocks["host"]), "the scene ran on in real time");
            Assert.AreEqual(2, room.Host.PlayerCount, "nobody timed out");
        }

        [Test]
        public void HostChangesBeforeGoReachGuestsAndAGuestCannotChangeTheRoomsSky()
        {
            var room = new Room(1000);
            var guest = room.Join("g", 70_000);
            var seen = new List<RoomSky>();
            guest.SkyReceived += s => seen.Add(s);
            room.Host.SendSky(HostSky(TimeChoice.Now, Scene, 1000, WeatherMode.Live, null));
            room.Pump();
            var dusk = new TimeChoice(TimeMode.Dusk);
            room.Host.SendSky(HostSky(dusk, new DateTime(2026, 12, 17, 14, 41, 0, DateTimeKind.Utc), room.Clocks["host"], WeatherMode.Snow, null));
            room.Pump();
            Assert.AreEqual(2, seen.Count);
            Assert.AreEqual(TimeMode.Dusk, seen[1].Choice.Mode);
            Assert.AreEqual(WeatherMode.Snow, seen[1].Weather);
            Assert.IsNull(seen[1].Forecast, "a fixed sky sends no forecast");
            Assert.AreEqual(Inputs(dusk, room.Host.Sky.UtcAtHost(room.Clocks["host"]), WeatherMode.Snow, null),
                Inputs(seen[1].Choice, seen[1].UtcAtLocal(room.Clocks["g"], guest.Clock), seen[1].Weather, seen[1].Forecast));

            // A guest's own message of the type is not taken by the host (only the host sets the room's sky).
            var forged = HostSky(TimeChoice.Now, Scene.AddDays(100), 0, WeatherMode.Rain, null).Encode();
            room.Host.OnHostData("g", forged);
            Assert.AreEqual(WeatherMode.Snow, room.Host.Sky.Weather);
            Assert.IsFalse(guest.IsHost);
            guest.SendSky(HostSky(TimeChoice.Now, Scene, 0, WeatherMode.Rain, null));   // no-op on a guest
            Assert.AreSame(seen[1], guest.Sky, "the guest keeps the host's sky");
        }

        [Test]
        public void LateJoinersAndRejoinsGetTheSkyAsOfNow()
        {
            var room = new Room(10_000);
            var a = room.Join("a", 0);
            var full = MetLike(new DateTime(2026, 12, 17, 12, 0, 0, DateTimeKind.Utc));
            room.Host.SendSky(HostSky(new TimeChoice(TimeMode.Chosen, Scene), Scene, room.Clocks["host"], WeatherMode.Live, full));
            room.Pump();
            room.Advance(45 * 60_000);   // 45 min into the stage

            // A new guest, no heartbeat yet: the sky it gets is re-anchored to the host's now, so it is right without clock alignment.
            var b = room.Join("b", 987_654);
            var late = b.Sky;
            Assert.NotNull(late, "a late joiner gets the sky");
            Assert.AreEqual(0, b.Clock.Samples);
            var hostUtc = room.Host.Sky.UtcAtHost(room.Clocks["host"]);
            Assert.AreEqual(Scene.AddMinutes(45), hostUtc);
            Assert.AreEqual(0, (late.UtcAtLocal(room.Clocks["b"], b.Clock) - hostUtc).TotalMilliseconds, 1.0);
            Assert.AreEqual(Inputs(room.Host.Sky.Choice, hostUtc, WeatherMode.Live, full),
                Inputs(late.Choice, late.UtcAtLocal(room.Clocks["b"], b.Clock), late.Weather, late.Forecast));
            room.Advance(20 * 60_000);
            Assert.Greater(b.Clock.Samples, 0);
            hostUtc = room.Host.Sky.UtcAtHost(room.Clocks["host"]);
            Assert.AreEqual(Inputs(room.Host.Sky.Choice, hostUtc, WeatherMode.Live, full),
                Inputs(late.Choice, late.UtcAtLocal(room.Clocks["b"], b.Clock), late.Weather, late.Forecast), "and stays right once the clocks are aligned");

            // Guest a drops and comes back (the host keeps its slot): it gets the sky again, as of the moment it rejoins.
            a.Close();
            room.Host.DropPeer("a", "timeout");
            room.Advance(30_000);
            var a2 = room.Join("a", room.Clocks["a"]);
            Assert.NotNull(a2.Sky, "a rejoin gets the sky");
            Assert.AreEqual(0, (a2.Sky.UtcAtLocal(room.Clocks["a"], a2.Clock) - room.Host.Sky.UtcAtHost(room.Clocks["host"])).TotalMilliseconds, 1.0);
            Assert.AreEqual(Scene.AddMinutes(45 + 20).AddSeconds(30), room.Host.Sky.UtcAtHost(room.Clocks["host"]));
        }

        [Test]
        public void TheMessageRoundTripsIsSmallAndOldOrBrokenOnesAreIgnored()
        {
            var full = MetLike(new DateTime(2026, 12, 17, 13, 0, 0, DateTimeKind.Utc));
            var sky = HostSky(TimeChoice.Parse("2026-12-17T14:30").Value, Scene, 12_345.5, WeatherMode.Live, full);
            sky.ForceAurora = true; sky.Precip = (PrecipKind.Sleet, 3.5f); sky.Mist = 0.4f; sky.GroundFog = 0.7f; sky.Wind = WindMode.Breeze;
            string json = Json.Stringify(sky.Encode());
            Assert.Less(json.Length, 16000, "the whole forecast (91 steps of full-precision values) fits one ctl message");
            var back = RoomSky.Decode(Json.ParseObject(json));
            Assert.AreEqual(sky.SceneUtc, back.SceneUtc);
            Assert.AreEqual(12_345.5, back.HostAtMs);
            Assert.AreEqual(sky.Choice, back.Choice);
            Assert.AreEqual(WeatherMode.Live, back.Weather);
            Assert.AreEqual(ForecastStatus.Ready, back.Status);
            Assert.AreEqual(true, back.ForceAurora);
            sky.ForceAurora = false; Assert.AreEqual(false, RoomSky.Decode(Json.ParseObject(Json.Stringify(sky.Encode()))).ForceAurora, "OFF");
            sky.ForceAurora = true;
            Assert.AreEqual((PrecipKind.Sleet, 3.5f), back.Precip);
            Assert.AreEqual(WindMode.Breeze, back.Wind, "the host's WIND choice");
            Assert.AreEqual(0.4f, back.Mist.Value, 1e-6);
            Assert.AreEqual(0.7f, back.GroundFog.Value, 1e-6);
            Assert.AreEqual(sky.Forecast.Steps.Count, back.Forecast.Steps.Count);
            for (int i = 0; i < sky.Forecast.Steps.Count; i++)
            {
                Assert.AreEqual(sky.Forecast.Steps[i].Utc, back.Forecast.Steps[i].Utc);
                var x = sky.Forecast.Steps[i].Weather; var y = back.Forecast.Steps[i].Weather;
                Assert.AreEqual((x.Cloud, x.Low, x.Mid, x.High, x.Fog, x.PrecipMmH, x.Phase, x.TempC, x.Humidity, x.WindMs, x.WindFromDeg, x.Source),
                    (y.Cloud, y.Low, y.Mid, y.High, y.Fog, y.PrecipMmH, y.Phase, y.TempC, y.Humidity, y.WindMs, y.WindFromDeg, y.Source), "bit for bit, step " + i);
            }
            for (var t = Scene.AddHours(-2); t < full.Last; t = t.AddMinutes(37))
                Assert.AreEqual(Inputs(TimeChoice.Now, t, WeatherMode.Live, full), Inputs(TimeChoice.Now, t, back.Weather, back.Forecast), t.ToString("o"));

            var climate = RoomSky.Decode(Json.ParseObject(Json.Stringify(HostSky(TimeChoice.Now, Scene, 0, WeatherMode.Live, null).Encode())));
            Assert.IsNull(climate.Forecast);
            Assert.IsNull(climate.ForceAurora);
            Assert.IsNull(climate.Precip);
            Assert.AreEqual(WindMode.Auto, climate.Wind, "none sent (an older host too): AUTO");
            Assert.IsNull(climate.Mist);
            var nan = new Forecast();
            var w = WeatherState.Layers(0.5f, 0, 0, 0, WeatherSource.Forecast);
            nan.Steps.Add(new ForecastStep(Scene, w));
            var nanBack = RoomSky.Decode(Json.ParseObject(Json.Stringify(HostSky(TimeChoice.Now, Scene, 0, WeatherMode.Live, nan).Encode())));
            Assert.IsTrue(float.IsNaN(nanBack.Forecast.Steps[0].Weather.TempC), "an unknown temperature stays unknown");

            Assert.IsNull(RoomSky.Decode(Json.ParseObject("{\"t\":\"sky\"}")), "no moment, nothing applied");
            Assert.IsNull(RoomSky.Decode(Json.ParseObject("{\"t\":\"sky\",\"utc\":1e20,\"at\":0}")));
            var odd = RoomSky.Decode(Json.ParseObject("{\"t\":\"sky\",\"utc\":0,\"at\":0,\"w\":\"hail\",\"tc\":\"teatime\",\"fs\":9,\"fc\":[[1,2],\"x\",[0,0,0,0,0,0,0,9,null,null,1,1]]}"));
            Assert.AreEqual(WeatherMode.Live, odd.Weather);
            Assert.AreEqual(TimeMode.Now, odd.Choice.Mode);
            Assert.AreEqual(ForecastStatus.None, odd.Status);
            Assert.AreEqual(1, odd.Forecast.Steps.Count);
            Assert.AreEqual(PrecipKind.None, odd.Forecast.Steps[0].Weather.Phase);

            // A guest session ignores a broken sky; an old host simply never sends one.
            var room = new Room(0);
            var g = room.Join("g", 0);
            int n = 0;
            g.SkyReceived += _ => n++;
            g.OnGuestData(Json.ParseObject("{\"t\":\"sky\",\"w\":\"rain\"}"));
            Assert.AreEqual(0, n);
            Assert.IsNull(g.Sky);
        }

        [Test]
        public void OnlyUnityGuestsGetTheSkyAndTheSliceKeepsTheStepBeforeTheWindow()
        {
            var room = new Room(0);
            room.Join("js", 0, ctl: false);   // a JS peer: no ctl channel, no use for the sky
            room.Join("u", 0);
            room.Log.Clear();
            room.Host.SendSky(HostSky(TimeChoice.Now, Scene, 0, WeatherMode.Fog, null));
            Assert.IsTrue(room.Log.Any(x => x.to == "u" && x.m.Str("t") == "sky"));
            Assert.IsFalse(room.Log.Any(x => x.to == "js" && x.m.Str("t") == "sky"));
            room.Log.Clear();
            room.Host.AcceptGuest("js2", "JS2", "porsche");
            Assert.IsFalse(room.Log.Any(x => x.m.Str("t") == "sky"), "nor does a JS late joiner");

            var full = MetLike(new DateTime(2026, 12, 15, 0, 0, 0, DateTimeKind.Utc));
            var slice = RoomSky.Slice(full, Scene);
            Assert.LessOrEqual(slice.First, Scene - RoomSky.SliceBefore);
            Assert.Greater(slice.Steps[1].Utc, Scene - RoomSky.SliceBefore);
            Assert.AreEqual(full.Last, slice.Last);
            Assert.IsNull(RoomSky.Slice(null, Scene));
        }

        [Test]
        public void AGuestThatLeavesGetsItsOwnWeatherAndTimeBack()
        {
            // Two-browser test 2026-12-18 (build b40dc51): B, its own WEATHER CLEAR, joined a FOG host and pressed LEAVE ROOM; 9 min
            // later B still drew FOG. Now the guest's own sky is kept on the host's first sky and given back when the room ends.
            var room = new Room(1000);
            var guest = room.Join("b", 50_000);
            var ownTime = TimeChoice.Parse("2026-07-01T12:00").Value;
            var own = new RoomSky { Choice = ownTime, Weather = WeatherMode.Clear, Status = ForecastStatus.None };
            var shown = own;                            // what B draws (GameController: weatherMode, Sky.Choice, the forced extras)
            var keep = new GuestSky();
            int asked = 0;
            guest.SkyReceived += s => { keep.Follow(() => { asked++; return shown; }); shown = s; };

            room.Host.SendSky(HostSky(TimeChoice.Now, Scene, room.Clocks["host"], WeatherMode.Fog, null));
            room.Pump();
            Assert.AreEqual(WeatherMode.Fog, shown.Weather, "in the room: the host's fog");
            Assert.IsTrue(keep.Following);
            room.Host.SendSky(HostSky(TimeChoice.Parse("2026-12-17T22:00").Value, Scene, room.Clocks["host"], WeatherMode.Snow, null));
            room.Pump();
            Assert.AreEqual(WeatherMode.Snow, shown.Weather);
            Assert.AreEqual(1, asked, "our own sky is kept once, on the first host sky: never one of the host's");
            Assert.IsFalse(GuestSky.Ended(guest), "still in the room");

            guest.Close();                              // LEAVE ROOM (the same for a session that ends any other way)
            Assert.IsTrue(GuestSky.Ended(guest));
            var back = keep.Release();
            Assert.NotNull(back);
            Assert.AreEqual(WeatherMode.Clear, back.Weather, "CLEAR again, not the host's FOG or SNOW");
            Assert.AreEqual(ownTime, back.Choice, "our own TIME choice, not the host's");
            Assert.IsFalse(keep.Following);
            Assert.IsNull(keep.Release(), "given back once");

            // A host never follows: nothing to give back when its room ends.
            Assert.IsTrue(GuestSky.Ended(room.Host), "a host's room is not a guest's");
            Assert.IsTrue(GuestSky.Ended(null));
        }
    }
}
