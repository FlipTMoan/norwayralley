using System;
using System.Collections.Generic;
using System.Globalization;
using Rally.Core;
using Rally.Vehicle;

namespace Rally.Gameplay
{
    /// <summary>
    /// The link formats of legacy-js/src/share.js, unchanged so links made by the JS game open in the Unity one:
    ///   ?route=osrm:LAT,LON;LAT,LON;PROFILE   a stage OSRM routes between two picks (driving|cycling|foot)
    ///   ?route=demo:LAT,LON;LAT,LON           the game's own A* on the demo mountain
    ///   ?drive=LAT,LON                        free drive starting there (also how a car position is shared)
    /// plus the Unity-only ?seed=HEX;LAT,LON for endless stages. Coordinates are rounded to 5 decimals (about a metre).
    /// The rest of the game state follows the stage as <see cref="State"/> (unity/README.md "Links"): <c>&amp;at=</c> where the
    /// car stands (SHARE only), <c>&amp;car= &amp;tyres= &amp;t= &amp;w= &amp;cam= &amp;gear= &amp;slide= &amp;learner=</c>, and the device
    /// preferences <c>&amp;quality= &amp;sound=</c> that are read but never written. JS clients read only the stage.
    /// </summary>
    public static class ShareLinks
    {
        public enum Kind : byte { Free, Osrm, Demo, Endless }

        public readonly struct Link
        {
            public readonly Kind Kind;
            public readonly LatLon A, B;
            public readonly string Profile;
            public readonly ulong Seed;
            public Link(Kind kind, LatLon a, LatLon b, string profile, ulong seed) { Kind = kind; A = a; B = b; Profile = profile; Seed = seed; }
        }

        static readonly string[] Profiles = { "driving", "cycling", "foot" };
        static string Num(double v) => Math.Round(v, 5).ToString(CultureInfo.InvariantCulture);
        static string Pair(LatLon p) => $"{Num(p.Lat)},{Num(p.Lon)}";

        public static string Osrm(LatLon a, LatLon b, string profile) => $"?route=osrm:{Pair(a)};{Pair(b)};{profile}";
        /// <summary>
        /// A route driven the other way (⇄ on the route screen) is the same link with its ends swapped: no new field, so old links
        /// and JS clients read it unchanged, and a room rebuilds the reversed stage from the query alone.
        /// </summary>
        public static string Osrm(LatLon a, LatLon b, string profile, bool reverse) => reverse ? Osrm(b, a, profile) : Osrm(a, b, profile);
        public static string Demo(LatLon a, LatLon b) => $"?route=demo:{Pair(a)};{Pair(b)}";
        public static string Drive(LatLon p) => $"?drive={Pair(p)}";
        public static string Endless(ulong seed, LatLon start) => $"?seed={seed:x};{Pair(start)}";

        /// <summary>Port of parseShare(): the drive a query string asks for, or null.</summary>
        public static Link? Parse(string query)
        {
            if (string.IsNullOrEmpty(query)) return null;
            if (query[0] == '?') query = query.Substring(1);
            string drive = null, route = null, seed = null;
            foreach (var part in query.Split('&'))
            {
                int eq = part.IndexOf('=');
                if (eq < 0) continue;
                var key = part.Substring(0, eq);
                var val = Uri.UnescapeDataString(part.Substring(eq + 1));
                if (key == "drive") drive = val; else if (key == "route") route = val; else if (key == "seed") seed = val;
            }
            var d = ParsePair(drive);
            if (d != null) return new Link(Kind.Free, d.Value, default, "driving", 0);
            if (seed != null)
            {
                var parts = seed.Split(';');
                var s = parts.Length == 2 ? ParsePair(parts[1]) : null;
                if (s != null && ulong.TryParse(parts[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var value))
                    return new Link(Kind.Endless, s.Value, default, "driving", value);
            }
            if (route == null) return null;
            int colon = route.IndexOf(':');
            if (colon < 0) return null;
            var kind = route.Substring(0, colon);
            var rest = route.Substring(colon + 1).Split(';');
            var a = rest.Length > 0 ? ParsePair(rest[0]) : null;
            var b = rest.Length > 1 ? ParsePair(rest[1]) : null;
            if (a == null || b == null) return null;
            if (kind == "osrm")
            {
                var profile = rest.Length > 2 && Array.IndexOf(Profiles, rest[2]) >= 0 ? rest[2] : "driving";
                return new Link(Kind.Osrm, a.Value, b.Value, profile, 0);
            }
            if (kind == "demo") return new Link(Kind.Demo, a.Value, b.Value, "driving", 0);
            return null;
        }

        // ---- the game state after the stage ----

        /// <summary><c>&amp;at=</c>: where the car stands and its heading in degrees clockwise from true north (null: along the road).</summary>
        public readonly struct Spot
        {
            public readonly LatLon Pos;
            public readonly double? Heading;
            public Spot(LatLon pos, double? heading) { Pos = pos; Heading = heading; }
        }

        /// <summary>
        /// Everything a link can say besides the stage; null = the link does not say (the player's saved setting stays).
        /// <see cref="Camera"/> holds CameraRig.Mode's numbers (1 overhead, 2 chase, 3 seat).
        /// </summary>
        public struct State
        {
            public Spot? At;
            public string Car;
            public Tyres? Tyres;
            public TimeChoice? Time;
            public WeatherMode? Weather;
            /// <summary>WIND (<c>&amp;wind=calm|breeze|strong</c>; AUTO, the default, is not written).</summary>
            public WindMode? Wind;
            /// <summary>NORTHERN LIGHTS (<c>&amp;aurora=1|0</c>; AUTO, the default, is not written).</summary>
            public bool? Aurora;
            public int? Camera;
            public bool? Manual;
            public int? Sliding;
            public QualityChoice? Quality;
            public bool? Muted;
            /// <summary>Learner mode (<c>&amp;learner=1|0</c>, 2026-12-15): a friend opening the link drives as the sharer does.</summary>
            public bool? Learner;
            /// <summary>
            /// The race (AI opponents P1, 2026-12-20): <c>&amp;mode=race&amp;opp=N</c> for N AI cars (0, free drive, is the default and is not written), and
            /// <c>&amp;skill=easy|hard</c> (NORMAL left out). A friend opening the link races the same field.
            /// </summary>
            public int? Opponents;
            public Rally.Opponents.Skill? Skill;
            /// <summary>The friends room the sharer is in (<c>&amp;room=CODE</c>, SHARE only, 2026-12-16): the friend joins it on opening the link.</summary>
            public string Room;
        }

        static readonly string[] Cameras = { "overhead", "chase", "seat" };
        /// <summary>The keys the game writes (stage and state): an address bar refresh replaces these and keeps every other key (debug flags, gl=, quality=, sound=).</summary>
        static readonly string[] Written = { "drive", "route", "seed", "at", "car", "tyres", "t", "w", "wind", "aurora", "cam", "gear", "slide", "learner", "mode", "opp", "skill" };

        /// <summary>
        /// The state params of a query; a value that is not understood is left out (the saved setting stays) and described in
        /// <paramref name="ignored"/> ("w=sunnyish"). The first of a repeated key counts, like the older per-setting readers.
        /// </summary>
        public static State ParseState(string query, List<string> ignored = null)
        {
            var s = new State();
            var seen = new HashSet<string>();
            foreach (var part in (query ?? "").TrimStart('?').Split('&'))
            {
                int eq = part.IndexOf('=');
                if (eq <= 0) continue;
                var key = part.Substring(0, eq);
                if (!seen.Add(key)) continue;
                var val = Uri.UnescapeDataString(part.Substring(eq + 1));
                var v = val.Trim().ToLowerInvariant();
                bool ok = true;
                switch (key)
                {
                    case "at": s.At = ParseSpot(val); ok = s.At != null; break;
                    case "car": s.Car = Array.Find(Garage.All, c => c.Id == v)?.Id; ok = s.Car != null; break;
                    case "tyres": s.Tyres = WinterRoads.ParseTyres(v); ok = s.Tyres != null; break;
                    case "t": s.Time = TimeChoice.Parse(val); ok = s.Time != null; break;
                    case "w": s.Weather = WeatherChoice.Parse(v); ok = s.Weather != null; break;
                    case "wind": s.Wind = WindChoice.Parse(v); ok = s.Wind != null; break;
                    case "aurora": s.Aurora = Rally.Core.Aurora.Parse(v); ok = s.Aurora != null; break;
                    case "cam": { int i = Array.IndexOf(Cameras, v); if (i >= 0) s.Camera = i + 1; else ok = false; break; }
                    case "gear": if (v == "auto" || v == "manual") s.Manual = v == "manual"; else ok = false; break;
                    case "slide":
                        if (int.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out var level) && level < GripMode.SlideLevels.Length) s.Sliding = level; else ok = false;
                        break;
                    case "room": { var code = Rally.Net.RoomCodes.NormaliseCode(val); if (code.Length >= 4) s.Room = code; else ok = false; break; }
                    case "learner": s.Learner = Rally.Core.LearnerGuide.FromQuery("learner=" + v); ok = s.Learner != null; break;
                    case "quality": s.Quality = QualityLadder.Parse(v); ok = s.Quality != null; break;
                    case "sound": if (v == "on" || v == "off") s.Muted = v == "off"; else ok = false; break;
                    default: continue;   // the stage keys (Parse) and debug flags are not state
                }
                if (!ok) ignored?.Add($"{key}={val}");
            }
            return s;
        }

        /// <summary>"LAT,LON" or "LAT,LON,HEADING" (degrees, any turn, kept as 0-360), else null.</summary>
        public static Spot? ParseSpot(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            var parts = text.Split(',');
            if (parts.Length != 2 && parts.Length != 3) return null;
            var p = ParsePair(parts[0] + "," + parts[1]);
            if (p == null) return null;
            if (parts.Length == 2) return new Spot(p.Value, null);
            if (!double.TryParse(parts[2].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var h) || double.IsNaN(h) || double.IsInfinity(h)) return null;
            return new Spot(p.Value, (h % 360 + 360) % 360);
        }

        /// <summary>The stage's query (the formats above) followed by the state, in a fixed order, defaults of unsaved settings left out.</summary>
        public static string Compose(in Link link, in State s) => Compose(link, s, true);

        /// <summary>
        /// <see cref="Compose(in Link, in State)"/>; <paramref name="withStage"/> false leaves the stage out: the address bar of a start
        /// without a link (the default start or the player's own position, plan_20261214_start_here), which never shows coordinates,
        /// so a reload asks for the position again.
        /// </summary>
        public static string Compose(in Link link, in State s, bool withStage)
        {
            string stage = !withStage ? "" : link.Kind switch
            {
                Kind.Osrm => Osrm(link.A, link.B, link.Profile),
                Kind.Demo => Demo(link.A, link.B),
                Kind.Endless => Endless(link.Seed, link.A),
                _ => Drive(link.A),
            };
            var q = new System.Text.StringBuilder(stage);
            if (s.At is Spot at) q.Append("&at=").Append(Pair(at.Pos)).Append(at.Heading is double h ? "," + (Math.Round(h, MidpointRounding.AwayFromZero) % 360).ToString(CultureInfo.InvariantCulture) : "");
            if (s.Car != null) q.Append("&car=").Append(s.Car);
            if (s.Tyres is Tyres t) q.Append("&tyres=").Append(WinterRoads.ToQuery(t));
            var time = s.Time?.ToQuery();
            if (time != null) q.Append("&t=").Append(time);
            if (s.Weather is WeatherMode w) q.Append("&w=").Append(WeatherChoice.ToQuery(w));
            if (s.Wind is WindMode wi && wi != WindMode.Auto) q.Append("&wind=").Append(WindChoice.ToQuery(wi));
            if (s.Aurora is bool au) q.Append("&aurora=").Append(Rally.Core.Aurora.ToQuery(au));
            if (s.Camera is int c && c != 2 && c >= 1 && c <= 3) q.Append("&cam=").Append(Cameras[c - 1]);
            if (s.Manual is bool m) q.Append("&gear=").Append(m ? "manual" : "auto");
            if (s.Sliding is int sl) q.Append("&slide=").Append(sl.ToString(CultureInfo.InvariantCulture));
            if (s.Learner is bool le) q.Append("&learner=").Append(Rally.Core.LearnerGuide.ToStored(le));
            if (s.Opponents is int op && op > 0) q.Append("&mode=race&opp=").Append(op.ToString(CultureInfo.InvariantCulture));   // FREE is the default: not written
            if (s.Opponents > 0 && s.Skill is Rally.Opponents.Skill sk && sk != Rally.Opponents.Skill.Normal) q.Append("&skill=").Append(sk.ToString().ToLowerInvariant());
            if (!string.IsNullOrEmpty(s.Room)) q.Append("&room=").Append(s.Room);
            if (s.Quality is QualityChoice ql) q.Append("&quality=").Append(QualityLadder.ToStored(ql));
            if (s.Muted is bool mu) q.Append("&sound=").Append(mu ? "off" : "on");
            if (!withStage && q.Length > 0) q[0] = '?';
            return q.ToString();
        }

        /// <summary>
        /// An invite to a room on the room server: the ticket stands after the #, so it reaches no web server. A page opened with
        /// <c>?server=</c> hands that on, and nothing else of <paramref name="query"/>.
        /// </summary>
        public static string InviteLink(string page, string query, string ticket)
        {
            string server = "";
            foreach (var part in (query ?? "").TrimStart('?').Split('&')) if (part.StartsWith("server=", StringComparison.Ordinal)) server = "?" + part;
            return (page ?? "") + server + "#invite=" + ticket;
        }

        /// <summary>
        /// The TEAM popup's join link and QR code (2026-12-18): the page and the room code, nothing else — no stage, no position, no
        /// car or settings (the room sends the host's stage, time and weather; the guest keeps their own car). COPY LINK copies it.
        /// </summary>
        public static string RoomLink(string page, string code) => (page ?? "") + "?room=" + Rally.Net.RoomCodes.NormaliseCode(code);

        /// <summary>
        /// A visit that starts where the player is (owner 2026-12-14): no stage (<c>route=</c>, <c>seed=</c>, <c>drive=</c>) and no
        /// <c>at=</c> in the query. Settings (<c>car=</c>, <c>t=</c> …) and debug flags do not count.
        /// </summary>
        public static bool StartsHere(string query) => Parse(query) == null && ParseState(query).At == null;

        /// <summary>
        /// The address bar: <paramref name="composed"/> (stage and state) followed by every key of <paramref name="current"/> the
        /// game does not write (debug flags, <c>gl=</c>, a link's <c>quality=</c> or <c>sound=</c>), unchanged and in order.
        /// </summary>
        public static string Address(string current, string composed)
        {
            var q = new System.Text.StringBuilder(composed);
            foreach (var part in (current ?? "").TrimStart('?').Split('&'))
            {
                if (part.Length == 0) continue;
                int eq = part.IndexOf('=');
                if (Array.IndexOf(Written, eq < 0 ? part : part.Substring(0, eq)) >= 0) continue;
                q.Append(q.Length == 0 ? '?' : '&').Append(part);
            }
            return q.ToString();
        }

        /// <summary>The query without <paramref name="key"/> (a setting changed in SETTINGS no longer follows the link).</summary>
        public static string Without(string query, string key)
        {
            var parts = new List<string>();
            foreach (var part in (query ?? "").TrimStart('?').Split('&'))
                if (part.Length > 0 && part != key && !part.StartsWith(key + "=", StringComparison.Ordinal)) parts.Add(part);
            return parts.Count == 0 ? "" : "?" + string.Join("&", parts);
        }

        /// <summary>The query with <paramref name="key"/> set to <paramref name="value"/>, or without the key for null.</summary>
        public static string With(string query, string key, string value)
        {
            string q = Without(query, key);
            return value == null ? q : q + (q.Length > 0 ? "&" : "?") + key + "=" + value;
        }

        /// <summary>The car's yaw (radians clockwise from UTM grid north) for a true-north heading at <paramref name="p"/>.</summary>
        public static float GridYaw(LatLon p, double headingDeg)
        {
            double h = headingDeg * Math.PI / 180.0, d = 50.0 / 111320.0;
            var a = Proj.ToUtm(p);
            var b = Proj.ToUtm(new LatLon(p.Lat + Math.Cos(h) * d, p.Lon + Math.Sin(h) * d / Math.Cos(p.Lat * Math.PI / 180.0)));
            return (float)Math.Atan2(b.E - a.E, b.N - a.N);
        }

        /// <summary>The true-north heading (degrees, 0-360) of a car at <paramref name="p"/> with grid yaw <paramref name="yaw"/>: the inverse of <see cref="GridYaw"/>.</summary>
        public static double TrueHeading(Utm33 p, float yaw)
        {
            var a = Proj.ToLatLon(p);
            var b = Proj.ToLatLon(new Utm33(p.E + Math.Sin(yaw) * 50.0, p.N + Math.Cos(yaw) * 50.0));
            double h = Math.Atan2((b.Lon - a.Lon) * Math.Cos(a.Lat * Math.PI / 180.0), b.Lat - a.Lat) * 180.0 / Math.PI;
            return (h % 360 + 360) % 360;
        }

        /// <summary>parsePair(): "lat, lon" with sane ranges, else null.</summary>
        public static LatLon? ParsePair(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            var parts = text.Split(',');
            if (parts.Length != 2) return null;
            if (!double.TryParse(parts[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var lat)) return null;
            if (!double.TryParse(parts[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var lon)) return null;
            if (!(Math.Abs(lat) <= 90 && Math.Abs(lon) <= 180)) return null;   // written so that NaN fails too
            return new LatLon(lat, lon);
        }
    }
}
