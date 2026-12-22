using System;
using System.Collections.Generic;
using Rally.Core;
using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>The generated vessels (tasks/plan_20261221_ships.md): a sjark (small coastal fishing boat), a trawler, a cargo ship, a tanker,
    /// the coastal express (<see cref="CoastalExpress"/>) and a small leisure motorboat (summer).</summary>
    public enum ShipKind : byte { Sjark, Trawler, Cargo, Tanker, Express, Leisure }

    /// <summary>One vessel under way at a moment (<see cref="ShipTraffic.Pose"/>). The fields up to <see cref="Seed"/> say who it
    /// is (same for every client), the rest where it is at the time last posed.</summary>
    public struct Vessel
    {
        public ShipKind Kind;
        /// <summary>Ships: the track's cell key; sjarker: the fishing cell's key.</summary>
        public long Cell;
        public bool Back;
        /// <summary>Ships: departure (s, UTC epoch) from the track's start. Sjarker: out from / home at (s).</summary>
        public double Depart, Until;
        public float SpeedMs, LengthM;
        /// <summary>Sjarker: the loop's centre and radius (m); speed 0.2 m/s = drifting while fishing.</summary>
        public Utm33 Centre;
        public float LoopM;
        public uint Seed;
        // --- posed ---
        public Utm33 Pos;
        public float DirE, DirN;
        /// <summary>0 under the water … 1 afloat: a ship rises at the start of its track and sinks at the end (no pop).</summary>
        public float Rise;
        public float DistM;
    }

    /// <summary>
    /// Generated traffic on the fjords and the sea (tasks/plan_20261221_ships.md). No live AIS (a key that cannot ship in a public
    /// page) and no fairway data yet: every vessel is placed by integer hashes of a world cell and the clock, in water that the
    /// bundle's far heights (Kartverket DTM, 163.84 m; sea = below <see cref="SeaBelowM"/>) show as sea with room to land, so a
    /// friends room with the same scene time sees the same sea.
    /// <list type="bullet">
    /// <item>Ships (cargo, tanker, trawler) sail <b>tracks</b>: one per <see cref="CellM"/> cell, walked from a seed point in open
    /// water (<see cref="ShipClearM"/> to land) both ways in <see cref="StepM"/> steps turning at most 45° a step and keeping
    /// <see cref="LaneClearM"/> to land (narrow sounds such as Drøbaksundet stay passable), up to
    /// <see cref="HalfTrackM"/> each way: long straight lines on the open sea, along-fjord lines in the fjords. Each hour and
    /// direction a hash gives the departures; a ship keeps to starboard, rises out of the water over the first
    /// <see cref="RiseM"/> of its track and sinks over the last (read as hull-down far away).</item>
    /// <item>Sjarker fish near the coast: per <see cref="FishCellM"/> cell a few boats a day on a small loop (or drifting while
    /// fishing) with <see cref="SjarkClearM"/> to land (four spots tried, the loop halved each time); in a coast cell the spot must lie
    /// within <see cref="InshoreM"/> of the shore, so they are seen from the coast roads. Out by day, fewer at night, none in a gale,
    /// three times as many in the Lofoten/Vesterålen skrei season (January–April).</item>
    /// <item>Leisure motorboats (May–September, by day) in the same coast cells, also within <see cref="InshoreM"/> of the shore.</item>
    /// <item>The coastal express ships (<see cref="CoastalExpress"/>) on their timetable, kept ahead of nearer small boats when the budget is full.</item>
    /// </list>
    /// Pure apart from the height sampler it is given; tracks are cached per cell. Unknown heights (NaN: a far tile not decoded) stop a walk.
    /// </summary>
    public sealed class ShipTraffic
    {
        public const float SeaBelowM = 0.5f;
        public const float CellM = 16000f, StepM = 400f, HalfTrackM = 20000f, MinTrackM = 6000f, ShipClearM = 350f, LaneClearM = 250f, RiseM = 1200f;
        public const float FishCellM = 3000f, SjarkClearM = 100f, CoastWithinM = 4000f, InshoreM = 2000f;
        /// <summary>Ships (tracks) and sjarker farther than these are not drawn.</summary>
        public const float ShipRadiusM = 30000f, SjarkRadiusM = 8000f;
        /// <summary>Ships farther than this are "far" (no shadows; halved by the quality ladder).</summary>
        public const float FarM = 3000f;
        /// <summary>Starboard offset of a ship from its track (m), eased in over the first and last 1.5 km.</summary>
        public const float KeepRightM = 100f;
        /// <summary>Departures per hour per track direction by day (06–22 local) and at night.</summary>
        public const float DayRate = 0.35f, NightRate = 0.25f;
        const double Hour = 3600;

        sealed class Track
        {
            public double2[] P; public double[] S;
            public double Length => S[S.Length - 1];
        }

        readonly Func<double, double, float> height;
        readonly Dictionary<long, Track> tracks = new Dictionary<long, Track>();   // null value = no water track in that cell
        readonly Dictionary<long, sbyte> fishCells = new Dictionary<long, sbyte>(); // -1 no sea, 0 open sea, 1 coast
        readonly Vessel[] express = new Vessel[CoastalExpress.Ships];
        /// <summary>Include the coastal express (its route is real; tests on synthetic heights leave it out).</summary>
        public bool WithExpress = true;

        /// <param name="height">The far terrain height at (E, N) in metres; NaN where unknown.</param>
        public ShipTraffic(Func<double, double, float> height) { this.height = height; }

        public int TrackCount { get { int n = 0; foreach (var t in tracks.Values) if (t != null) n++; return n; } }

        // ---- water ---------------------------------------------------------------------------------------------------------

        /// <summary>True when the far heights show land within <paramref name="r"/> of a point (8 directions at r/2 and r).</summary>
        bool Shore(double e, double n, float r)
        {
            for (int k = 0; k < 16; k++)
            {
                double a = (k % 8) * Math.PI / 4, d = k < 8 ? r * 0.5 : r;
                if (Sea(e + d * Math.Sin(a), n + d * Math.Cos(a)) == 0) return true;
            }
            return false;
        }

        /// <summary>1 sea, 0 land, −1 unknown.</summary>
        int Sea(double e, double n)
        {
            float h = height(e, n);
            return float.IsNaN(h) ? -1 : h < SeaBelowM ? 1 : 0;
        }

        /// <summary>Sea at the point and on two rings round it (r and r/2, 8 points each): 1 clear, 0 land near, −1 unknown.</summary>
        public int Clear(double e, double n, float r)
        {
            int c = Sea(e, n);
            if (c != 1) return c;
            for (int ring = 0; ring < 2; ring++)
            {
                float rr = ring == 0 ? r : r * 0.5f;
                for (int k = 0; k < 8; k++)
                {
                    double a = k * (Math.PI / 4) + ring * (Math.PI / 8);
                    int s = Sea(e + rr * Math.Sin(a), n + rr * Math.Cos(a));
                    if (s != 1) return s;
                }
            }
            return 1;
        }

        // ---- cells and hashes ------------------------------------------------------------------------------------------------

        public static long Key(int i, int j) => ((long)i << 32) ^ (uint)j;
        static int CellI(double v, float size) => (int)Math.Floor(v / size);

        public static uint Hash(long a, long b, int stream)
        {
            uint x = (uint)a * 0x9E3779B1u ^ (uint)(a >> 32) * 0x27D4EB2Fu ^ (uint)b * 0x85EBCA77u ^ (uint)(b >> 32) * 0x165667B1u ^ (uint)stream * 0xC2B2AE3Du;
            x ^= x >> 16; x *= 0x7FEB352Du; x ^= x >> 15; x *= 0x846CA68Bu; x ^= x >> 16;
            return x;
        }
        public static float U(long a, long b, int stream) => (Hash(a, b, stream) >> 8) / 16777216f;

        // ---- tracks ----------------------------------------------------------------------------------------------------------

        /// <summary>The track of a cell: built once its water is known (false: not yet; <paramref name="t"/> null: no track there).</summary>
        bool TrackOf(long key, out Track t)
        {
            if (tracks.TryGetValue(key, out t)) return true;
            int ci = (int)(key >> 32), cj = (int)(uint)key;
            double2 seed = default; bool found = false;
            for (int k = 0; k < 8 && !found; k++)
            {
                double e = (ci + 0.1 + 0.8 * U(key, 1, k)) * CellM, n = (cj + 0.1 + 0.8 * U(key, 2, k)) * CellM;
                int c = Clear(e, n, ShipClearM);
                if (c < 0) return false;   // its far tile is not in yet
                if (c == 1) { seed = new double2(e, n); found = true; }
            }
            if (!found) { tracks[key] = null; return true; }
            double h0 = U(key, 3, 0) * Math.PI;
            var fwd = Walk(seed, h0, key, 10);
            var back = Walk(seed, h0 + Math.PI, key, 20);
            var pts = new List<double2>(back.Count + fwd.Count + 1);
            for (int i = back.Count - 1; i >= 0; i--) pts.Add(back[i]);
            pts.Add(seed);
            pts.AddRange(fwd);
            var s = new double[pts.Count];
            for (int i = 1; i < s.Length; i++) s[i] = s[i - 1] + math.distance(pts[i - 1], pts[i]);
            t = s[s.Length - 1] >= MinTrackM ? new Track { P = pts.ToArray(), S = s } : null;
            tracks[key] = t;
            return true;
        }

        static readonly float[] Turns = { 0f, 15f, -15f, 30f, -30f, 45f, -45f };

        /// <summary>From <paramref name="p"/> along heading <paramref name="h"/> (radians from north) while the water lets it.</summary>
        List<double2> Walk(double2 p, double h, long key, int stream)
        {
            var o = new List<double2>();
            int steps = (int)(HalfTrackM / StepM);
            for (int k = 0; k < steps; k++)
            {
                bool flip = U(key, stream, k) < 0.5f;   // which side a turn tries first
                bool moved = false;
                foreach (float t0 in Turns)
                {
                    double hh = h + math.radians(flip ? -t0 : t0);
                    var q = p + StepM * new double2(Math.Sin(hh), Math.Cos(hh));
                    var mid = (p + q) * 0.5;
                    if (Clear(q.x, q.y, LaneClearM) != 1 || Sea(mid.x, mid.y) != 1) continue;
                    o.Add(q); p = q; h = hh; moved = true;
                    break;
                }
                if (!moved) break;
            }
            return o;
        }

        static void At(Track tr, double s, bool back, out double2 pos, out double2 dir)
        {
            double len = tr.Length;
            s = math.clamp(s, 0, len);
            double sp = back ? len - s : s;
            pos = PointAt(tr, sp);
            var a = PointAt(tr, math.max(0, sp - 120)); var b = PointAt(tr, math.min(len, sp + 120));   // a chord: the heading turns smoothly at the bends
            dir = math.normalizesafe(b - a, new double2(0, 1));
            if (back) dir = -dir;
        }

        static double2 PointAt(Track tr, double sp)
        {
            int i = 1;
            while (i < tr.S.Length - 1 && tr.S[i] < sp) i++;
            double seg = tr.S[i] - tr.S[i - 1], u = seg > 0 ? (sp - tr.S[i - 1]) / seg : 0;
            return math.lerp(tr.P[i - 1], tr.P[i], math.saturate(u));
        }

        // ---- the rules of who sails ------------------------------------------------------------------------------------------

        /// <summary>The kind of a ship on a track from its seed: half cargo, a quarter tankers, a quarter trawlers.</summary>
        public static ShipKind ShipKindOf(float u) => u < 0.5f ? ShipKind.Cargo : u < 0.75f ? ShipKind.Tanker : ShipKind.Trawler;

        public static float SpeedOf(ShipKind k, float u) => k switch
        {
            ShipKind.Cargo => 5.8f + 1.8f * u, ShipKind.Tanker => 5.4f + 1.4f * u, ShipKind.Trawler => 4f + 1.2f * u, ShipKind.Leisure => 4f + 6f * u, _ => 2f + 1.5f * u,
        };

        public static float LengthOf(ShipKind k, float u) => k switch
        {
            ShipKind.Cargo => 90f + 90f * u, ShipKind.Tanker => 120f + 110f * u, ShipKind.Trawler => 42f + 20f * u, ShipKind.Express => CoastalExpress.LengthM,
            ShipKind.Leisure => BoatRules.Length(BoatKind.Motorboat), _ => 11f,
        };

        /// <summary>Departures per hour per track direction at a local hour.</summary>
        public static float Rate(int localHour) => localHour >= 6 && localHour < 22 ? DayRate : NightRate;

        /// <summary>The Lofoten/Vesterålen skrei fishery (cod spawning, January–April).</summary>
        public static bool SkreiSeason(int month, double lat, double lon) => month >= 1 && month <= 4 && lat >= 67.5 && lat <= 69.4 && lon >= 11.5 && lon <= 16.8;

        /// <summary>Expected sjarker out in a coastal fishing cell for a day (before the gale rule).</summary>
        public static float SjarkPerCell(bool coast, bool skrei) => (coast ? 1.1f : 0.12f) * (skrei ? 3f : 1f);

        /// <summary>Expected leisure motorboats out in a coast fishing cell for a day (summer only; none on the open sea).</summary>
        public static float LeisurePerCell(bool coast, int month) => !coast ? 0f : month >= 6 && month <= 8 ? 1.6f : month == 5 || month == 9 ? 0.6f : 0f;

        /// <summary>Share of the sjarker that go out at a wind: all to 10 m/s, 40 % to 14, none in a gale.</summary>
        public static float WindShare(float windMs) => float.IsNaN(windMs) || windMs <= 10f ? 1f : windMs <= 14f ? 0.4f : 0f;

        /// <summary>The per-device budget of drawn vessels: <paramref name="nearDetail"/> = NEAR (phones) has half.</summary>
        public static int Budget(bool nearDetail) => nearDetail ? 16 : 32;

        /// <summary>Whether a vessel is drawn at a quality step: once dense vegetation is off, every other far ship (by seed) goes.</summary>
        public static bool Kept(float distM, uint seed, int qualityStep)
            => QualityLadder.IsOn(QualityFeature.Vegetation, qualityStep) || distM < FarM || (seed & 1u) == 0;

        // ---- the vessels near a point ----------------------------------------------------------------------------------------

        /// <summary>
        /// The vessels within reach of <paramref name="at"/> at <paramref name="t"/> (s, UTC epoch; <see cref="AirTraffic.Seconds"/>),
        /// nearest first, at most <c>into.Length</c>. <paramref name="month"/>: Oslo local (the hour's rate comes from the clock);
        /// <paramref name="windMs"/>: the scene's wind (NaN unknown); <paramref name="maxBuilds"/>: new cell tracks built in this call
        /// (each walks the far heights, ~2 ms).
        /// </summary>
        public int Near(double t, Utm33 at, int month, float windMs, int qualityStep, Vessel[] into, int maxBuilds = 2)
        {
            int n = 0;
            int x = WithExpress ? CoastalExpress.Near(t, at, ShipRadiusM, express) : 0;
            for (int i = 0; i < x; i++) n = Insert(into, n, express[i]);
            // ships on the tracks of the cells whose track can reach the circle
            int ci0 = CellI(at.E, CellM), cj0 = CellI(at.N, CellM);
            foreach (var o in Offsets)   // nearest cells first: their tracks are built first
                {
                    long key = Key(ci0 + o.x, cj0 + o.y);
                    if (!tracks.ContainsKey(key)) { if (maxBuilds <= 0) continue; maxBuilds--; }
                    if (!TrackOf(key, out var tr) || tr == null) continue;
                    double vmin = 3.5;
                    long h0 = (long)Math.Floor((t - tr.Length / vmin) / Hour), h1 = (long)Math.Floor(t / Hour);
                    for (int dir = 0; dir < 2; dir++)
                        for (long h = h0; h <= h1; h++)
                        {
                            var local = OsloTime.ToLocal(new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(h * Hour + 1800));
                            float rate = Rate(local.Hour);
                            int k = (int)rate + (U(key, h, 40 + dir) < rate - (int)rate ? 1 : 0);
                            for (int i = 0; i < k; i++)
                            {
                                int st = 100 * (1 + i) + 10 * dir;
                                var kind = ShipKindOf(U(key, h, st + 1));
                                var v = new Vessel
                                {
                                    Kind = kind, Cell = key, Back = dir == 1, Depart = h * Hour + U(key, h, st + 2) * Hour,
                                    SpeedMs = SpeedOf(kind, U(key, h, st + 3)), LengthM = LengthOf(kind, U(key, h, st + 4)), Seed = Hash(key, h, st + 5),
                                };
                                if (t < v.Depart || (t - v.Depart) * v.SpeedMs > tr.Length) continue;
                                Pose(ref v, t);
                                v.DistM = (float)math.distance(new double2(v.Pos.E, v.Pos.N), new double2(at.E, at.N));
                                if (v.DistM > ShipRadiusM || !Kept(v.DistM, v.Seed, qualityStep)) continue;
                                n = Insert(into, n, v);
                            }
                        }
                }
            // sjarker in the fishing cells round the point
            float share = WindShare(windMs);
            if (share <= 0f) return n;
            int f = (int)Math.Ceiling(SjarkRadiusM / FishCellM);
            int fi0 = CellI(at.E, FishCellM), fj0 = CellI(at.N, FishCellM);
            long day = (long)Math.Floor((t + 3600) / 86400.0);   // ~ the Oslo day (the boats keep their spots all day)
            for (int dj = -f; dj <= f; dj++)
                for (int di = -f; di <= f; di++)
                {
                    long key = Key(fi0 + di, fj0 + dj);
                    int coast = FishCell(key);
                    if (coast < 0) continue;
                    var ll = Proj.ToLatLon(new Utm33((fi0 + di + 0.5) * FishCellM, (fj0 + dj + 0.5) * FishCellM));
                    float mean = SjarkPerCell(coast == 1, SkreiSeason(month, ll.Lat, ll.Lon)) * share;
                    int k = (int)mean + (U(key, day, 1) < mean - (int)mean ? 1 : 0);
                    float lmean = LeisurePerCell(coast == 1, month) * share;
                    int kl = (int)lmean + (U(key, day, 2) < lmean - (int)lmean ? 1 : 0);
                    k = Math.Min(k, 4); kl = Math.Min(kl, 3);
                    for (int i = 0; i < k + kl; i++)
                    {
                        bool leisure = i >= k;
                        int st = leisure ? 1000 + 10 * (i - k + 1) : 10 * (i + 1);
                        if (leisure && !(t >= (day * 86400.0 - 3600) + 9 * 3600 && t <= (day * 86400.0 - 3600) + 21 * 3600)) continue;   // cheap: leisure only by day
                        bool drift = U(key, day, st + 2) < (leisure ? 0.3f : 0.4f);
                        float loop = drift ? 15f : leisure ? 120f + 280f * U(key, day, st + 3) : 80f + 170f * U(key, day, st + 3);
                        double ce = 0, cn = 0; bool spot = false;
                        for (int a = 0; a < 4 && !spot; a++)   // up to four spots in the cell, the loop halved each time: narrow fjords keep some boats
                        {
                            if (a > 0) loop = Math.Max(15f, loop * 0.5f);
                            ce = (fi0 + di + 0.1 + 0.8 * U(key, day, st + 100 * a)) * FishCellM; cn = (fj0 + dj + 0.1 + 0.8 * U(key, day, st + 100 * a + 1)) * FishCellM;
                            spot = Clear(ce, cn, loop + SjarkClearM) == 1 && (coast == 0 || Shore(ce, cn, InshoreM));
                        }
                        if (!spot) continue;
                        double dayStart = day * 86400.0 - 3600;   // ~ local midnight (CET)
                        double outAt, homeAt;
                        if (leisure)   // out from 09–12 to 16–21 local
                        {
                            outAt = dayStart + (9 + 3 * U(key, day, st + 5)) * 3600; homeAt = dayStart + (16 + 5 * U(key, day, st + 6)) * 3600;
                        }
                        else
                        {
                            // out from 04–08 to 14–20 local by day; one in six works through the night instead
                            bool night = U(key, day, st + 4) < 1f / 6f;
                            outAt = night ? dayStart - 4 * 3600 + U(key, day, st + 5) * 3600 : dayStart + (4 + 4 * U(key, day, st + 5)) * 3600;
                            homeAt = night ? dayStart + (5 + U(key, day, st + 6)) * 3600 : dayStart + (14 + 6 * U(key, day, st + 6)) * 3600;
                        }
                        var kind = leisure ? ShipKind.Leisure : ShipKind.Sjark;
                        var v = new Vessel
                        {
                            Kind = kind, Cell = key, Depart = outAt, Until = homeAt, Centre = new Utm33(ce, cn), LoopM = loop,
                            SpeedMs = drift ? 0.2f : SpeedOf(kind, U(key, day, st + 7)), LengthM = LengthOf(kind, 0f), Back = U(key, day, st + 8) < 0.5f,
                            Seed = Hash(key, day, st + 9),
                        };
                        if (t < outAt || t > homeAt) continue;
                        Pose(ref v, t);
                        v.DistM = (float)math.distance(new double2(v.Pos.E, v.Pos.N), new double2(at.E, at.N));
                        if (v.DistM > SjarkRadiusM) continue;
                        n = Insert(into, n, v);
                    }
                }
            return n;
        }

        /// <summary>A fishing cell: −1 no sea (or not known yet), 0 open sea, 1 coast (land within <see cref="CoastWithinM"/>).</summary>
        int FishCell(long key)
        {
            if (fishCells.TryGetValue(key, out var c)) return c;
            int ci = (int)(key >> 32), cj = (int)(uint)key;
            double e = (ci + 0.5) * FishCellM, n = (cj + 0.5) * FishCellM;
            int sea = Sea(e, n), any = 0;
            for (int k = 0; k < 9; k++)   // some water in the cell
            {
                int s = Sea((ci + 0.1 + 0.4 * (k % 3)) * FishCellM, (cj + 0.1 + 0.4 * (k / 3)) * FishCellM);
                if (s < 0) return -1;   // not known yet: not cached
                if (s == 1) any = 1;
            }
            if (sea < 0) return -1;
            sbyte v = -1;
            if (any == 1)
            {
                v = 0;
                for (int k = 0; k < 12 && v == 0; k++)
                {
                    double a = k * Math.PI / 6;
                    if (Sea(e + CoastWithinM * Math.Sin(a), n + CoastWithinM * Math.Cos(a)) == 0) v = 1;
                }
            }
            fishCells[key] = v;
            return v;
        }

        /// <summary>The track cells round the point's cell that can reach the circle, nearest first.</summary>
        static readonly int2[] Offsets = MakeOffsets();
        static int2[] MakeOffsets()
        {
            int r = (int)Math.Ceiling((ShipRadiusM + HalfTrackM) / CellM);
            var l = new List<int2>();
            for (int j = -r; j <= r; j++) for (int i = -r; i <= r; i++) l.Add(new int2(i, j));
            l.Sort((a, b) => math.lengthsq(a).CompareTo(math.lengthsq(b)));
            return l.ToArray();
        }

        /// <summary>The order the budget keeps vessels in: nearest first, but the coastal express as if ten times nearer.</summary>
        static float Rank(in Vessel v) => v.Kind == ShipKind.Express ? v.DistM * 0.1f : v.DistM;

        static int Insert(Vessel[] into, int n, in Vessel v)
        {
            int cap = into.Length;
            if (cap == 0 || (n == cap && Rank(v) >= Rank(into[cap - 1]))) return n;
            int i = n < cap ? n : cap - 1;
            while (i > 0 && Rank(into[i - 1]) > Rank(v)) { into[i] = into[i - 1]; i--; }
            into[i] = v;
            return n < cap ? n + 1 : n;
        }

        /// <summary>Where <paramref name="v"/> is at <paramref name="t"/> (fills Pos, DirE/N, Rise). False when its track is not cached.</summary>
        public bool Pose(ref Vessel v, double t)
        {
            if (v.Kind == ShipKind.Express) { CoastalExpress.Pose(ref v, t); return true; }
            if (v.Kind == ShipKind.Sjark || v.Kind == ShipKind.Leisure)
            {
                double ang = (t - v.Depart) * v.SpeedMs / Math.Max(v.LoopM, 1f) * (v.Back ? -1 : 1) + (v.Seed & 0xFFFF) / 65536.0 * 2 * Math.PI;
                double se = Math.Sin(ang), co = Math.Cos(ang);
                v.Pos = new Utm33(v.Centre.E + v.LoopM * se, v.Centre.N + v.LoopM * co);
                float sgn = v.Back ? -1f : 1f;   // the tangent of the loop
                v.DirE = (float)co * sgn; v.DirN = (float)-se * sgn;
                double edge = Math.Min(t - v.Depart, v.Until - t);
                v.Rise = (float)math.saturate(edge / 60.0);   // a minute to come and go
                return true;
            }
            if (!tracks.TryGetValue(v.Cell, out var tr) || tr == null) return false;
            double s = (t - v.Depart) * v.SpeedMs;
            At(tr, s, v.Back, out var p, out var d);
            double off = KeepRightM * math.saturate(math.min(s, tr.Length - s) / 1500.0);
            p += new double2(d.y, -d.x) * off;   // starboard
            v.Pos = new Utm33(p.x, p.y);
            v.DirE = (float)d.x; v.DirN = (float)d.y;
            v.Rise = v.Cell < long.MinValue + 16 ? 1f : (float)math.saturate(math.min(s, tr.Length - s) / RiseM);
            return true;
        }

        /// <summary>
        /// Review (<c>&amp;ships=review</c>): one vessel of every kind side by side on the nearest open water (250 m clear) within
        /// 3 km of <paramref name="at"/>, sailing slowly across the view (0.5 m/s, afloat all the way), 250 m apart; 0 when there is none. Tracks of their own
        /// (keys below every cell's), so <see cref="Pose"/> moves them.
        /// </summary>
        public int Review(double t, Utm33 at, Vessel[] into)
        {
            for (float r = 300f; r <= 3000f; r += 150f)
                for (int k = 0; k < 24; k++)
                {
                    double a = k * Math.PI / 12, e = at.E + r * Math.Sin(a), n = at.N + r * Math.Cos(a);
                    var across = new double2(Math.Cos(a), -Math.Sin(a));   // perpendicular to the line of sight
                    var outward = new double2(Math.Sin(a), Math.Cos(a));
                    bool ok = true;
                    for (int i = 0; i < 4 && ok; i++)
                    {
                        var c = new double2(e, n) + outward * (250.0 * i);
                        ok = Clear(c.x - across.x * 600, c.y - across.y * 600, 250f) == 1 && Clear(c.x + across.x * 600, c.y + across.y * 600, 250f) == 1 && Clear(c.x, c.y, 250f) == 1;
                    }
                    if (!ok) continue;
                    int m = Math.Min(4, into.Length);
                    for (int i = 0; i < m; i++)
                    {
                        var c = new double2(e, n) + outward * (250.0 * i);
                        long key = long.MinValue + i;
                        tracks[key] = new Track { P = new[] { c - across * 600, c + across * 600 }, S = new[] { 0.0, 1200.0 } };
                        var kind = (ShipKind)(i);
                        var v = new Vessel { Kind = kind == ShipKind.Sjark ? ShipKind.Trawler : kind, Cell = key, SpeedMs = 0.5f, LengthM = LengthOf(kind, 0.5f), Seed = (uint)(i * 2 + 2) };
                        v.Depart = t - 600.0 / v.SpeedMs;   // mid-track now: 20 minutes to either end
                        if (kind == ShipKind.Sjark) { v.Kind = ShipKind.Sjark; v.Centre = new Utm33(c.x, c.y); v.LoopM = 120f; v.SpeedMs = 2.5f; v.Depart = t - 3600; v.Until = t + 86400; }
                        Pose(ref v, t);
                        v.DistM = (float)math.distance(new double2(v.Pos.E, v.Pos.N), new double2(at.E, at.N));
                        into[i] = v;
                    }
                    return m;
                }
            return 0;
        }

        /// <summary>Forget the cells farther than <paramref name="keepM"/> from <paramref name="at"/> (memory; a revisit builds them again).</summary>
        public void Trim(Utm33 at, double keepM)
        {
            var drop = new List<long>();
            foreach (var k in tracks.Keys) if (k >= long.MinValue + 16 && Far(k, CellM)) drop.Add(k);   // the review's own tracks stay
            foreach (var k in drop) tracks.Remove(k);
            drop.Clear();
            foreach (var k in fishCells.Keys) if (Far(k, FishCellM)) drop.Add(k);
            foreach (var k in drop) fishCells.Remove(k);
            bool Far(long k, float size)
            {
                double e = ((int)(k >> 32) + 0.5) * size - at.E, n = ((int)(uint)k + 0.5) * size - at.N;
                return e * e + n * n > keepM * keepM;
            }
        }
    }
}
