using System;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;

namespace Rally.Net
{
    /// <summary>
    /// A guest's own sky while it follows the host's (2026-12-18, a bug from the two-browser test: LEAVE ROOM left the guest on the
    /// host's FOG and time). The guest's own TIME choice, WEATHER choice, forecast and forced extras are kept when the first host
    /// sky arrives and given back exactly once when the room ends, whichever way: LEAVE ROOM, another HOST or JOIN, the session
    /// closed. Pure: RoomSkyTests drive it with a session over a fake transport.
    /// </summary>
    public sealed class GuestSky
    {
        RoomSky own;

        /// <summary>True between the first host sky and <see cref="Release"/>.</summary>
        public bool Following => own != null;

        /// <summary>A host sky arrived: keep our own (made by <paramref name="ownNow"/>) the first time only.</summary>
        public void Follow(Func<RoomSky> ownNow) { if (own == null) own = ownNow(); }

        /// <summary>The room of <paramref name="s"/> is over for us as a guest: closed, gone, or we host now.</summary>
        public static bool Ended(Session s) => s == null || s.Closed || s.IsHost;

        /// <summary>Our own sky to put back (null when we were not following); from then on not following.</summary>
        public RoomSky Release() { var o = own; own = null; return o; }
    }

    /// <summary>
    /// The sky of a room (owner 2026-12-17: "everyone who joins a room has the same weather and time"): the host's TIME choice,
    /// the scene's moment as an instant on the host's clock, the WEATHER choice and, for LIVE, the host's MET forecast from the
    /// scene's time on, plus the link's forced aurora / precipitation / mist / ground fog. Everything else a player sees of time
    /// and weather (sun, moon, stars, aurora night, clouds, fog, rain and snow, snow cover, winter road, lit windows) is a pure
    /// function of these and the start point, so a guest that takes them draws the host's sky. The ctl message
    /// <c>{ t: 'sky', utc, at, tc, w, fs, fc: [[utcMs, cloud, low, mid, high, fog, mm/h, phase, °C, humidity, wind, from], …],
    /// wi, au, pk, pm, mf, gf }</c>: the scene was at <c>utc</c> (ms since 1970, UTC) when the host's clock read <c>at</c>, and runs
    /// on in real time. Old clients ignore the type.
    /// </summary>
    public sealed class RoomSky
    {
        public const string MessageType = "sky";
        /// <summary>At most this many forecast steps (MET: ~60 hourly, then 6-hourly to ~10 days, about 90 in all).</summary>
        public const int MaxSteps = 100;   // ~10 KB of JSON at most; MET's one-decimal values make it ~6 KB
        /// <summary>The forecast is sent from this long before the scene's moment (the step before it kept, for the interpolation).</summary>
        public static readonly TimeSpan SliceBefore = TimeSpan.FromHours(2);
        static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        public TimeChoice Choice = TimeChoice.Now;
        /// <summary>The scene's moment (UTC) when the host's clock read <see cref="HostAtMs"/>.</summary>
        public DateTime SceneUtc;
        public double HostAtMs;
        public WeatherMode Weather;
        /// <summary>The WIND choice (<c>wi</c>, sent when not AUTO; an old host sends none: AUTO).</summary>
        public WindMode Wind;
        public ForecastStatus Status;
        /// <summary>LIVE: the host's forecast (null: none, the season's climate).</summary>
        public Forecast Forecast;
        /// <summary>The NORTHERN LIGHTS choice (null AUTO, not sent) and the link's debug overrides (&amp;precip=, &amp;mist=, &amp;fog=).</summary>
        public bool? ForceAurora;
        public (PrecipKind kind, float mmH)? Precip;
        public float? Mist, GroundFog;
        /// <summary>Guest: the local clock (ms) when it arrived (stands in for the host's clock until a heartbeat has aligned it).</summary>
        public double ReceivedAtMs;

        /// <summary>The scene's moment when the host's clock reads <paramref name="hostMs"/>.</summary>
        public DateTime UtcAtHost(double hostMs) => SceneUtc.AddMilliseconds(hostMs - HostAtMs);

        /// <summary>The scene's moment at a guest's local time: through the heartbeat's clock alignment, or (none yet) as if the message took no time.</summary>
        public DateTime UtcAtLocal(double localMs, in ClockSync clock) =>
            UtcAtHost(clock.Samples > 0 ? clock.ToHost(localMs) : HostAtMs + (localMs - ReceivedAtMs));

        /// <summary>The same sky with its anchor moved to <paramref name="hostMs"/> (a late joiner gets a fresh instant).</summary>
        public RoomSky At(double hostMs)
        {
            var s = (RoomSky)MemberwiseClone();
            s.SceneUtc = UtcAtHost(hostMs);
            s.HostAtMs = hostMs;
            return s;
        }

        /// <summary>The forecast steps a room needs: from <see cref="SliceBefore"/> before <paramref name="sceneUtc"/> (and the step before that), at most <see cref="MaxSteps"/>.</summary>
        public static Forecast Slice(Forecast f, DateTime sceneUtc)
        {
            if (f == null || f.Steps.Count == 0) return null;
            var from = sceneUtc - SliceBefore;
            int i = 0;
            while (i + 1 < f.Steps.Count && f.Steps[i + 1].Utc <= from) i++;
            var s = new Forecast();
            for (; i < f.Steps.Count && s.Steps.Count < MaxSteps; i++) s.Steps.Add(f.Steps[i]);
            return s;
        }

        /// <summary>A float as its shortest text, so the guest reads back exactly the host's value (MET's 87.5 % stays 0.875).</summary>
        static double R(float v) => float.IsNaN(v) || float.IsInfinity(v) ? double.NaN
            : double.Parse(v.ToString("R", System.Globalization.CultureInfo.InvariantCulture), System.Globalization.CultureInfo.InvariantCulture);
        static float F(List<object> a, int i) => i < a.Count && a[i] is double d ? (float)d : float.NaN;
        static double Ms(DateTime utc) => Math.Round((utc - Epoch).TotalMilliseconds);

        public Dictionary<string, object> Encode()
        {
            var m = new Dictionary<string, object>
            {
                { "t", MessageType }, { "utc", Ms(SceneUtc) }, { "at", HostAtMs }, { "tc", Choice.ToQuery() ?? "now" },
                { "w", WeatherChoice.ToQuery(Weather) }, { "fs", (double)Status },
            };
            if (Forecast != null)
            {
                var steps = new List<object>(Forecast.Steps.Count);
                foreach (var st in Forecast.Steps)
                {
                    var w = st.Weather;
                    steps.Add(new List<object> { Ms(st.Utc), R(w.Cloud), R(w.Low), R(w.Mid), R(w.High), R(w.Fog), R(w.PrecipMmH), (double)w.Phase, R(w.TempC), R(w.Humidity), R(w.WindMs), R(w.WindFromDeg) });
                }
                m["fc"] = steps;
            }
            if (Wind != WindMode.Auto) m["wi"] = WindChoice.ToQuery(Wind);
            if (ForceAurora != null) m["au"] = ForceAurora.Value;
            if (Precip != null) { m["pk"] = (double)Precip.Value.kind; m["pm"] = R(Precip.Value.mmH); }
            if (Mist != null) m["mf"] = R(Mist.Value);
            if (GroundFog != null) m["gf"] = R(GroundFog.Value);
            return m;
        }

        /// <summary>A received message, or null when it lacks the scene's moment or the host's clock (nothing is applied then).</summary>
        public static RoomSky Decode(Dictionary<string, object> m)
        {
            double utc = m.Num("utc"), at = m.Num("at");
            if (double.IsNaN(utc) || double.IsNaN(at) || Math.Abs(utc) > 4.1e12) return null;   // ±2100
            var s = new RoomSky
            {
                SceneUtc = Epoch.AddMilliseconds(utc), HostAtMs = at,
                Choice = TimeChoice.Parse(m.Str("tc")) ?? TimeChoice.Now,
                Weather = WeatherChoice.Parse(m.Str("w")) ?? WeatherMode.Live,
                Wind = WindChoice.Parse(m.Str("wi")) ?? WindMode.Auto,
                ForceAurora = m.Get("au") is bool au ? au : (bool?)null,
            };
            double fs = m.Num("fs", 0);
            s.Status = fs >= 0 && fs <= (double)ForecastStatus.Failed ? (ForecastStatus)(int)fs : ForecastStatus.None;
            var fc = m.Arr("fc");
            if (fc != null)
            {
                s.Forecast = new Forecast();
                var last = DateTime.MinValue;
                foreach (var o in fc)
                {
                    if (s.Forecast.Steps.Count >= MaxSteps) break;
                    if (!(o is List<object> a) || a.Count < 12 || !(a[0] is double t) || Math.Abs(t) > 4.1e12) continue;
                    var when = Epoch.AddMilliseconds(t);
                    if (when <= last) continue;   // in time order, as Forecast.At needs
                    last = when;
                    float phase = F(a, 7);
                    s.Forecast.Steps.Add(new ForecastStep(when, new WeatherState
                    {
                        Cloud = F(a, 1), Low = F(a, 2), Mid = F(a, 3), High = F(a, 4), Fog = F(a, 5), PrecipMmH = F(a, 6),
                        Phase = phase >= 0 && phase <= (float)PrecipKind.Snow ? (PrecipKind)(int)phase : PrecipKind.None,
                        TempC = F(a, 8), Humidity = F(a, 9), WindMs = F(a, 10), WindFromDeg = F(a, 11), Source = WeatherSource.Forecast,
                    }));
                }
            }
            double pk = m.Num("pk"), pm = m.Num("pm");
            if (!double.IsNaN(pk) && !double.IsNaN(pm) && pk >= 0 && pk <= (double)PrecipKind.Snow) s.Precip = ((PrecipKind)(int)pk, (float)pm);
            double mf = m.Num("mf"), gf = m.Num("gf");
            if (!double.IsNaN(mf)) s.Mist = (float)mf;
            if (!double.IsNaN(gf)) s.GroundFog = (float)gf;
            return s;
        }
    }
}
