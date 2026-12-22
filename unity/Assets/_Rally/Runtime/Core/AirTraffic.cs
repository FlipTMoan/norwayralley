using System;
using UnityEngine;

namespace Rally.Core
{
    /// <summary>
    /// Planes in the sky (the link's <c>&amp;planes=</c>): none, generated flights, or "live" — which asks for real flight data
    /// and, as no open source can be called from a browser on GitHub Pages (tasks/plan_20261214_planes.md: OpenSky's licence and
    /// CORS, adsb.lol and adsb.fi without CORS, airplanes.live behind a key), flies the generated ones.
    /// </summary>
    public enum PlanesMode : byte { Off, Generated, Live }

    /// <summary>One generated flight: a route of <see cref="AirTraffic"/>, flown forwards or back, its take-off (seconds since
    /// the Unix epoch, UTC), cruise height and a seed for its look and contrail. <see cref="DistM"/>: from the viewer when found.</summary>
    public struct Flight
    {
        public short Route;
        public bool Back;
        public double Depart;
        public float CruiseM;
        public uint Seed;
        public float DistM;
    }

    /// <summary>
    /// Generated air traffic over Norway (tasks/plan_20261214_planes.md): straight lines in UTM 33 between the big airports
    /// (Oslo Gardermoen, Bergen, Trondheim, Stavanger, Bodø, Tromsø, Alta, plus Stockholm and Copenhagen) and gates where the
    /// corridors to Europe, Iceland/North America and Asia leave the map, each with flights per hour. The flights of an hour
    /// come from an integer hash of the hour, the route and the direction, so every client of a room (same scene time) sees
    /// the same sky; fewer at night. A flight climbs out of and descends into an airport along a fixed gradient and cruises
    /// at 9–12 km between, at one ground speed. Pure and allocation-free (the caller passes the array to fill).
    /// </summary>
    public static class AirTraffic
    {
        /// <summary>Ground speed (~800 km/h), one for the whole flight.</summary>
        public const float SpeedMs = 220f;
        /// <summary>Height gained per metre flown out of an airport (and lost into one): ~3.7°, a climb-out and a long approach.</summary>
        public const float ClimbPerM = 0.065f;
        /// <summary>Height where the climb line meets the airport (the runways' own elevation is left out).</summary>
        public const float FieldM = 200f;
        /// <summary>Planes farther than this (horizontally) are not drawn.</summary>
        public const float RadiusM = 90000f;
        /// <summary>Never more planes drawn than this (the nearest).</summary>
        public const int MaxDrawn = 6;
        /// <summary>Mean earth radius for the drop of a far plane below the viewer's horizontal plane (d²/2R).</summary>
        public const double EarthR = 6371000;

        const double Hour = 3600;

        readonly struct Place
        {
            public readonly double Lat, Lon;
            public readonly bool Airport;
            public Place(double lat, double lon, bool airport) { Lat = lat; Lon = lon; Airport = airport; }
        }

        // Public coordinates of the airports (aerodrome reference points, rounded); gates are points at cruise where a corridor
        // leaves the map (the descent into a far airport happens beyond it).
        static readonly Place[] Places =
        {
            new Place(60.1939, 11.1004, true),   // 0 ENGM Oslo Gardermoen
            new Place(60.2934, 5.2181, true),    // 1 ENBR Bergen Flesland
            new Place(63.4578, 10.9240, true),   // 2 ENVA Trondheim Værnes
            new Place(58.8767, 5.6378, true),    // 3 ENZV Stavanger Sola
            new Place(69.6833, 18.9189, true),   // 4 ENTC Tromsø
            new Place(67.2692, 14.3653, true),   // 5 ENBO Bodø
            new Place(59.6519, 17.9186, true),   // 6 ESSA Stockholm Arlanda
            new Place(55.6180, 12.6560, true),   // 7 EKCH Copenhagen
            new Place(56.5, 3.0, false),         // 8 gate North Sea: Amsterdam, London
            new Place(55.5, 9.5, false),         // 9 gate Denmark: Frankfurt, central and southern Europe
            new Place(63.0, -3.0, false),        // 10 gate Norwegian Sea: Iceland, North America
            new Place(60.6, 21.0, false),        // 11 gate Gulf of Bothnia: Helsinki, Stockholm, Asia
            new Place(71.5, 32.0, false),        // 12 gate Barents Sea: Asia across the north
            new Place(69.9761, 23.3717, true),   // 13 ENAT Alta
            new Place(58.2042, 8.0854, true),    // 14 ENCN Kristiansand Kjevik
            new Place(62.5625, 6.1197, true),    // 15 ENAL Ålesund Vigra
        };

        readonly struct Route
        {
            public readonly byte A, B;
            public readonly float PerHour;   // flights per hour in each direction by day
            public Route(byte a, byte b, float perHour) { A = a; B = b; PerHour = perHour; }
        }

        static readonly Route[] Routes =
        {
            // Domestic: Oslo to the big cities and the north, the west coast, the north among itself (rough daytime frequencies).
            new Route(0, 1, 1.9f), new Route(0, 2, 1.9f), new Route(0, 3, 1.5f), new Route(0, 4, 0.7f), new Route(0, 5, 0.6f),
            new Route(1, 2, 0.5f), new Route(1, 3, 0.5f), new Route(2, 5, 0.4f), new Route(2, 4, 0.4f), new Route(5, 4, 0.5f),
            new Route(4, 13, 0.3f),
            // Abroad: Copenhagen, Stockholm, the North Sea (Amsterdam, London), Denmark (central and southern Europe), Iceland.
            new Route(0, 7, 1.2f), new Route(0, 6, 0.9f), new Route(0, 8, 2.0f), new Route(0, 9, 2.0f), new Route(1, 8, 0.8f),
            new Route(3, 8, 0.7f), new Route(0, 10, 0.3f),
            // Overflights at cruise: Helsinki / Stockholm – North America over the mountains of the south, western Europe – Asia
            // across the north, Helsinki – London over the Skagerrak, Stockholm – North America over the inland valleys.
            new Route(11, 10, 0.8f), new Route(8, 12, 0.5f), new Route(11, 8, 0.8f), new Route(6, 10, 0.4f),
            // Kristiansand and Ålesund (tasks/plan_20261221_airport_traffic.md): roughly 30 and 40 movements a day (estimated)
            // to and from Oslo, Bergen, Trondheim, Copenhagen and the North Sea gate (Amsterdam, London).
            new Route(14, 0, 0.45f), new Route(14, 1, 0.25f), new Route(14, 7, 0.2f), new Route(14, 8, 0.12f),
            new Route(15, 0, 0.7f), new Route(15, 1, 0.25f), new Route(15, 2, 0.12f), new Route(15, 7, 0.12f), new Route(15, 8, 0.12f),
        };

        public static int RouteCount => Routes.Length;

        static Utm33[] utm;
        static Utm33 At(int place)
        {
            if (utm == null)
            {
                var u = new Utm33[Places.Length];
                for (int i = 0; i < u.Length; i++) u[i] = Proj.ToUtm(new LatLon(Places[i].Lat, Places[i].Lon));
                utm = u;
            }
            return utm[place];
        }

        /// <summary>A route's two ends (from <paramref name="back"/>'s start) and its length in metres.</summary>
        static double Ends(int route, bool back, out Utm33 a, out Utm33 b, out bool airA, out bool airB)
        {
            var r = Routes[route];
            int pa = back ? r.B : r.A, pb = back ? r.A : r.B;
            a = At(pa); b = At(pb); airA = Places[pa].Airport; airB = Places[pb].Airport;
            double de = b.E - a.E, dn = b.N - a.N;
            return Math.Sqrt(de * de + dn * dn);
        }

        /// <summary>Seconds since the Unix epoch of a UTC moment (the clock the flights run on).</summary>
        public static double Seconds(DateTime utc)
        {
            if (utc.Kind == DateTimeKind.Local) utc = utc.ToUniversalTime();
            return (utc - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
        }

        /// <summary>
        /// Share of the day's traffic at an hour (Oslo local): 1 from 06 to 22; at night Norway's airports are nearly quiet
        /// (0.15), the long overflights go on (0.6).
        /// </summary>
        public static float Share(double t, bool overflight)
        {
            var local = OsloTime.ToLocal(new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(t));
            bool night = local.Hour >= 23 || local.Hour < 6;
            return night ? (overflight ? 0.6f : 0.15f) : 1f;
        }

        /// <summary>
        /// The flights airborne at <paramref name="t"/> (seconds, <see cref="Seconds"/>) within <paramref name="radiusM"/> of
        /// <paramref name="at"/>, nearest first, at most <c>into.Length</c>. Returns how many it wrote.
        /// </summary>
        public static int Airborne(double t, Utm33 at, float radiusM, Flight[] into) => Airborne(t, at, radiusM, into, 0u);

        /// <summary>
        /// As above, leaving out the part of a flight within <see cref="AirportTraffic.EdgeM"/> of an airport whose bit (by place
        /// index) is set in <paramref name="drawnAtAirport"/>: there its take-off or landing is drawn instead
        /// (<see cref="AirportTraffic"/>, from <see cref="EdgeMovements"/>).
        /// </summary>
        public static int Airborne(double t, Utm33 at, float radiusM, Flight[] into, uint drawnAtAirport)
        {
            int n = 0;
            for (int r = 0; r < Routes.Length; r++)
            {
                double len = Ends(r, false, out var a, out var b, out _, out _);
                if (SegmentDistance(at, a, b) > radiusM) continue;
                bool over = !Places[Routes[r].A].Airport && !Places[Routes[r].B].Airport;
                double dur = len / SpeedMs;
                for (int dir = 0; dir < 2; dir++)
                {
                    long h0 = (long)Math.Floor((t - dur) / Hour), h1 = (long)Math.Floor(t / Hour);
                    for (long h = h0; h <= h1; h++)
                    {
                        float rate = Routes[r].PerHour * Share(h * Hour + Hour / 2, over);
                        int k = InHour(h, r, dir, rate);
                        for (int i = 0; i < k; i++)
                        {
                            var f = Make(h, r, dir, i, over);
                            if (t < f.Depart || (t - f.Depart) * SpeedMs > len) continue;
                            Pose(f, t, out var p, out _, out _, out _);
                            if (drawnAtAirport != 0 && NearDrawnEnd(r, p, drawnAtAirport)) continue;
                            double de = p.E - at.E, dn = p.N - at.N;
                            f.DistM = (float)Math.Sqrt(de * de + dn * dn);
                            if (f.DistM > radiusM) continue;
                            n = Insert(into, n, f);
                        }
                    }
                }
            }
            return n;
        }

        /// <summary>How many flights a route has in an hour and direction (the rate's whole part, one more by chance for the rest).</summary>
        static int InHour(long h, int r, int dir, float rate) => (int)rate + (U(h, r, dir, 0) < rate - (int)rate ? 1 : 0);

        /// <summary>The <paramref name="i"/>-th flight of a route's hour and direction: take-off time, seed, cruise level.</summary>
        static Flight Make(long h, int r, int dir, int i, bool over)
        {
            var f = new Flight { Route = (short)r, Back = dir == 1, Depart = h * Hour + U(h, r, dir, 1 + i) * Hour, Seed = Hash(h, r, dir, 100 + i) };
            float lvl = U(h, r, dir, 200 + i);
            f.CruiseM = over ? 10400f + 300f * Mathf.Floor(lvl * 7f) : 9000f + 300f * Mathf.Floor(lvl * 7f);
            return f;
        }

        /// <summary>A point within <see cref="AirportTraffic.EdgeM"/> of one of the route's ends whose bit is set.</summary>
        static bool NearDrawnEnd(int r, Utm33 p, uint mask)
        {
            int a = Routes[r].A, b = Routes[r].B;
            return (a < 32 && (mask & (1u << a)) != 0 && Places[a].Airport && Near(p, At(a)))
                || (b < 32 && (mask & (1u << b)) != 0 && Places[b].Airport && Near(p, At(b)));
            static bool Near(Utm33 p, Utm33 q) { double de = p.E - q.E, dn = p.N - q.N; return de * de + dn * dn < (double)AirportTraffic.EdgeM * AirportTraffic.EdgeM; }
        }

        /// <summary>
        /// The generated flights that land at or take off from airport place <paramref name="place"/> with their edge crossing
        /// (<see cref="AirportTraffic.EdgeM"/> out) within 20 min of <paramref name="t"/>, as movements timed at that crossing
        /// (<see cref="Movement.T"/>): so the take-off or landing joins the flight's en-route part. Appends from
        /// <paramref name="n"/>; returns the new count.
        /// </summary>
        public static int EdgeMovements(int place, double t, Movement[] into, int n)
        {
            int ap = AirportTraffic.OfPlace(place);
            if (ap < 0) return n;
            const double Window = 1200;
            for (int r = 0; r < Routes.Length; r++)
            {
                if (Routes[r].A != place && Routes[r].B != place) continue;
                bool over = !Places[Routes[r].A].Airport && !Places[Routes[r].B].Airport;
                for (int dir = 0; dir < 2; dir++)
                {
                    double len = Ends(r, dir == 1, out _, out _, out _, out _);
                    if (len <= AirportTraffic.EdgeM) continue;
                    int start = dir == 1 ? Routes[r].B : Routes[r].A, other = dir == 1 ? Routes[r].A : Routes[r].B;
                    bool arrive = start != place;
                    double offset = (arrive ? len - AirportTraffic.EdgeM : AirportTraffic.EdgeM) / SpeedMs;
                    long h0 = (long)Math.Floor((t - Window - offset) / Hour), h1 = (long)Math.Floor((t + Window - offset) / Hour);
                    for (long h = h0; h <= h1; h++)
                    {
                        int k = InHour(h, r, dir, Routes[r].PerHour * Share(h * Hour + Hour / 2, over));
                        for (int i = 0; i < k && n < into.Length; i++)
                        {
                            var f = Make(h, r, dir, i, over);
                            double te = f.Depart + offset;
                            if (Math.Abs(te - t) > Window) continue;
                            into[n++] = new Movement
                            {
                                Airport = (byte)ap, Kind = arrive ? MoveKind.Arrival : MoveKind.Departure, T = te,
                                BearingDeg = AirportTraffic.BearingTo(ap, At(other)), Scale = other == 10 || other == 12 ? 1.75f : 1f, Seed = f.Seed,
                            };
                        }
                    }
                }
            }
            return n;
        }

        /// <summary>Inserts by distance into the first <paramref name="n"/> (sorted) entries; drops the farthest when full.</summary>
        static int Insert(Flight[] into, int n, in Flight f)
        {
            int cap = into.Length;
            if (n == cap && f.DistM >= into[cap - 1].DistM) return n;
            int i = n < cap ? n : cap - 1;
            while (i > 0 && into[i - 1].DistM > f.DistM) { into[i] = into[i - 1]; i--; }
            into[i] = f;
            return n < cap ? n + 1 : n;
        }

        /// <summary>
        /// Where a flight is at <paramref name="t"/>: UTM position, height (m above sea level) and its direction of travel
        /// (unit, east and north). False before take-off and after landing (the outputs then hold the nearer end).
        /// </summary>
        public static bool Pose(in Flight f, double t, out Utm33 pos, out float altM, out float dirE, out float dirN)
        {
            double len = Ends(f.Route, f.Back, out var a, out var b, out bool airA, out bool airB);
            double s = (t - f.Depart) * SpeedMs;
            bool flying = s >= 0 && s <= len;
            s = Math.Max(0, Math.Min(len, s));
            double u = len > 0 ? s / len : 0;
            pos = new Utm33(a.E + (b.E - a.E) * u, a.N + (b.N - a.N) * u);
            dirE = len > 0 ? (float)((b.E - a.E) / len) : 0f;
            dirN = len > 0 ? (float)((b.N - a.N) / len) : 1f;
            float alt = f.CruiseM;
            if (airA) alt = Mathf.Min(alt, FieldM + (float)s * ClimbPerM);
            if (airB) alt = Mathf.Min(alt, FieldM + (float)(len - s) * ClimbPerM);
            altM = alt;
            return flying;
        }

        /// <summary>Elevation (degrees) of a point <paramref name="altM"/> up and <paramref name="distM"/> away as seen from
        /// <paramref name="eyeM"/>, with the earth curving away (d²/2R).</summary>
        public static float ElevationDeg(float distM, float altM, float eyeM)
            => Mathf.Atan2(altM - eyeM - (float)(distM * (double)distM / (2 * EarthR)), Mathf.Max(distM, 1f)) * Mathf.Rad2Deg;

        /// <summary>The link's <c>&amp;planes=</c>: 0/off, 1/on/generated, live; anything else (or none): generated.</summary>
        public static PlanesMode ModeByQuery(string query)
        {
            if (!string.IsNullOrEmpty(query))
                foreach (var part in query.TrimStart('?').Split('&'))
                {
                    if (!part.StartsWith("planes=", StringComparison.Ordinal)) continue;
                    switch (Uri.UnescapeDataString(part.Substring(7)).Trim().ToLowerInvariant())
                    {
                        case "0": case "off": case "no": case "none": return PlanesMode.Off;
                        case "live": case "real": return PlanesMode.Live;
                    }
                }
            return PlanesMode.Generated;
        }

        static double SegmentDistance(Utm33 p, Utm33 a, Utm33 b)
        {
            double ex = b.E - a.E, ey = b.N - a.N, px = p.E - a.E, py = p.N - a.N;
            double l2 = ex * ex + ey * ey;
            double k = l2 > 0 ? Math.Max(0, Math.Min(1, (px * ex + py * ey) / l2)) : 0;
            double dx = px - k * ex, dy = py - k * ey;
            return Math.Sqrt(dx * dx + dy * dy);
        }

        /// <summary>An integer hash of the hour, route, direction and a stream number (the same on every platform).</summary>
        public static uint Hash(long hour, int route, int dir, int stream)
        {
            uint x = (uint)hour * 0x9E3779B1u ^ (uint)(hour >> 32) * 0x27D4EB2Fu ^ (uint)route * 0x85EBCA77u ^ (uint)dir * 0x165667B1u ^ (uint)stream * 0xC2B2AE3Du;
            x ^= x >> 16; x *= 0x7FEB352Du; x ^= x >> 15; x *= 0x846CA68Bu; x ^= x >> 16;
            return x;
        }

        static float U(long hour, int route, int dir, int stream) => (Hash(hour, route, dir, stream) >> 8) / 16777216f;

        /// <summary>A uniform 0..1 from a flight's seed and a stream number.</summary>
        public static float U(uint seed, int stream)
        {
            uint x = seed ^ (uint)stream * 0x9E3779B1u;
            x ^= x >> 16; x *= 0x7FEB352Du; x ^= x >> 15; x *= 0x846CA68Bu; x ^= x >> 16;
            return (x >> 8) / 16777216f;
        }
    }

    /// <summary>
    /// When a plane leaves a contrail and what it looks like (tasks/plan_20261214_planes.md). A trail forms where the air is
    /// cold enough (Schmidt–Appleman for modern engines: about −40 °C, i.e. at cruise, not on the climb near an airport; the
    /// temperature from the weather's surface temperature and the standard lapse rate, ISA 15 °C when unknown) and is seen only
    /// under a sky that is not closed or foggy (the sky shader hides it behind the clouds it draws). How long it lasts depends
    /// on the moisture up there, which the weather knows only roughly: the high-cloud fraction (cirrus means ice-supersaturated
    /// air, where trails persist and spread) and the ground humidity raise the chance of a long trail; each plane draws its own.
    /// Short trails last 8–38 s (a few km behind the plane), long ones 3–10 min, widening into a band and drifting with the wind
    /// aloft.
    /// </summary>
    public static class ContrailRule
    {
        public const float FormsAtOrBelowC = -40f, LapseCPerM = 0.0065f, TropopauseM = 11000f, IsaSurfaceC = 15f;
        /// <summary>The lower deck above which no trail is drawn (the sky is closed).</summary>
        public const float MaxDeck = 0.5f;

        /// <summary>Air temperature at a height from the surface temperature (standard lapse, constant above the tropopause).</summary>
        public static float AirTempC(float altM, float surfaceC)
            => (float.IsNaN(surfaceC) ? IsaSurfaceC : surfaceC) - LapseCPerM * Mathf.Clamp(altM, 0f, TropopauseM);

        public static bool Forms(float altM, float surfaceC) => AirTempC(altM, surfaceC) <= FormsAtOrBelowC;

        /// <summary>A sky where trails can be seen: the lower deck (as Core/CloudLook counts it) at most half, no fog.</summary>
        public static bool SkyAllows(in WeatherState w)
            => w.Fog < 0.25f && 1f - (1f - Mathf.Clamp01(w.Low)) * (1f - 0.8f * Mathf.Clamp01(w.Mid)) <= MaxDeck;

        /// <summary>Chance that a plane's trail is a long (persistent) one: more with cirrus and humid air.</summary>
        public static float LongChance(in WeatherState w)
        {
            float c = 0.3f + Mathf.Clamp01(w.High);
            if (!float.IsNaN(w.Humidity)) c += 0.25f * Mathf.Clamp01((w.Humidity - 0.6f) / 0.3f);
            return Mathf.Clamp(c, 0.1f, 0.9f);
        }

        /// <summary>A plane's trail life in seconds (its own draw against the chance), and whether it is a long one.</summary>
        public static float LifeS(uint seed, float longChance, out bool longLived)
        {
            longLived = AirTraffic.U(seed, 7) < longChance;
            float v = AirTraffic.U(seed, 8);
            return longLived ? 180f + 420f * v : 8f + 30f * v;
        }

        /// <summary>
        /// The trail at an age: half its width (m: from ~12 m behind the engines, spreading ~0.8 m/s, a long one ~2.5 m/s) and
        /// its opacity (forming over the first ~2.5 s, i.e. half a km behind the plane; fading towards the end of its life;
        /// thinner as it spreads). Zero outside 0..life.
        /// </summary>
        public static void Shape(float age, float life, bool longLived, out float halfWidthM, out float alpha)
        {
            halfWidthM = 12f + (longLived ? 2.5f : 0.8f) * Mathf.Max(age, 0f);
            if (age <= 0f || age >= life) { alpha = 0f; return; }
            float form = Mathf.SmoothStep(0f, 1f, age / 2.5f);
            float left = 1f - age / life;
            float fade = longLived ? left : left * Mathf.Sqrt(left);
            float thin = Mathf.Max(Mathf.Sqrt(12f / halfWidthM), 0.25f);
            alpha = 0.75f * form * fade * thin;
        }

        /// <summary>The wind aloft (m/s east, north): the surface wind's direction, about three times its speed (8–35 m/s; 15 when unknown).</summary>
        public static Vector2 WindAloft(in WeatherState w)
        {
            float ms = float.IsNaN(w.WindMs) ? 15f : Mathf.Clamp(w.WindMs * 3f, 8f, 35f);
            float to = (w.WindFromDeg + 180f) * Mathf.Deg2Rad;
            return new Vector2(Mathf.Sin(to), Mathf.Cos(to)) * ms;
        }
    }
}
