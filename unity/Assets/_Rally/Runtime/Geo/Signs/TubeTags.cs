using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using Rally.Core;
using Unity.Mathematics;

namespace Rally.Geo
{
    /// <summary>
    /// What NVDB 67 Tunnelløp registers for the tube an OSM way runs through, written onto the way as a tag when the road answer comes in
    /// (OverpassSource.FetchRoads; owner 2026-12-23): the tag follows the way through the stub prune, the tiles and the neighbouring
    /// regions, where NVDB's own lines did not (RoadStubs.Prune). <see cref="NameTag"/>: the tunnel's name and length, "Lærdalstunnelen|24509".
    /// <see cref="ShapeTag"/>: its inside, "width;roof" in metres (<see cref="TubeShape"/>): "8.5;0" a rock tube of profile T8,5, "10;4.9" a
    /// concrete box 10 m wide, "0;4.9" a box as wide as the road asks for. A tube without it is drawn by the road's width, arched.
    /// <see cref="StationTag"/>: "none" where a tunnel of 500 m and more has no emergency station registered (<see cref="TubeStationTable"/>).
    /// <see cref="MouthTag"/>: how far (m) in from the way's start and end the surveyed tube begins, "0;25", −1 not known (<see cref="MouthIn"/>).
    /// </summary>
    public static class TubeTags
    {
        public const string NameTag = "rally:tunnel", ShapeTag = "rally:tube", MouthTag = "rally:mouth", StationTag = "rally:stations";
        /// <summary>A way takes the run that lies within this distance (m) and <see cref="MaxTurnDeg"/> of its direction along most of it …</summary>
        public const double Reach = 8, MaxTurnDeg = 30;
        /// <summary>… when at least this share of the way has a run beside it.</summary>
        public const double MinShare = 0.5;
        /// <summary>A shorter tunnel (m) is not named: an underpass.</summary>
        public const float MinNamed = 100f;

        /// <summary>A box's roof (m over the road) where none is registered: the headroom N100 asks (RoadConstants.OverpassClearance); a registered
        /// one (10883) within <see cref="MinRoof"/>..<see cref="MaxRoof"/>.</summary>
        public const float BoxRoof = RoadConstants.OverpassClearance, MinRoof = 4.5f, MaxRoof = 6f;
        /// <summary>A tube network shorter than this (m) is an underpass (Rally.Roads.Tunnels.UnderpassMax).</summary>
        public const double UnderpassMax = 60;
        /// <summary>A/B switches for previews and tests: false leaves every tube as wide as its road asks for, arched; every OSM tube as long as OSM has it (before 2026-12-23).</summary>
        public static bool Shapes = true, Mouths = true;

        /// <summary>
        /// An OSM <c>tunnel</c> value that means a tube through the ground. Not: a culvert, a passage through a building, <c>covered</c> (a roof over
        /// a road in the open: a canopy, a building over a yard; Ringebu 2026-12-15, a service road under a roof drawn as a tube in the open),
        /// an avalanche gallery (Rally.Roads.TunnelKind.Gallery).
        /// </summary>
        public static bool IsTube(string tunnel)
            => !string.IsNullOrEmpty(tunnel) && tunnel != "no" && tunnel != "culvert" && tunnel != "building_passage" && tunnel != "covered" && tunnel != "avalanche_protector";

        /// <summary>The tags on every road way through a tunnel in <paramref name="roads"/>, from its <see cref="RoadGraphData.TubeRuns"/>.</summary>
        public static void Apply(RoadGraphData roads)
        {
            roads.TaggedFrom = roads.TubeRuns;
            var runs = roads.TubeRuns.FindAll(r => r.Name == null || !ForWalkers.IsMatch(r.Name));
            // One tunnel's tubes and ramps (one parent, one name once cleaned) show the length of the longest: the tunnel's.
            var longest = new Dictionary<(long, string), float>();
            foreach (var r in runs)
            {
                var name = CleanName(r.Name);
                if (name == null) continue;
                float m = r.Length;
                if (!longest.TryGetValue((r.Tunnel, name), out var l) || m > l) longest[(r.Tunnel, name)] = m;
            }
            var tubes = roads.Ways.FindAll(w => IsTube(w.Tag("tunnel")) && w.Nodes.Count >= 2);
            var runOf = new NvdbTubeRun[tubes.Count];
            var ways = new Dictionary<long, int>();   // per run: 1 a one-way way along it, 2 one against it
            for (int i = 0; i < tubes.Count; i++)
            {
                var w = tubes[i];
                var run = runOf[i] = RunAlong(w, runs, out bool along);
                if (run == null) continue;
                if (TubeStationTable.None.Contains(run.Id)) w.Tags[StationTag] = "none";   // (Rally.World.TubeEquipment)
                var name = CleanName(run.Name);
                if (name != null && longest[(run.Tunnel, name)] is var len && len >= MinNamed)
                    w.Tags[NameTag] = OwnName(name, w.Name) + "|" + len.ToString("0", CultureInfo.InvariantCulture);
                if (Mouths)
                {
                    double from = MouthIn(w, run, false), to = MouthIn(w, run, true);
                    if (from >= 0 || to >= 0) w.Tags[MouthTag] = FormattableString.Invariant($"{from:0};{to:0}");
                }
                string o = w.Tag("oneway");
                if (o == "yes" || o == "1" || o == "true" || o == "-1") { ways.TryGetValue(run.Id, out var both); ways[run.Id] = both | (along == (o != "-1") ? 1 : 2); }
            }
            if (!Shapes) return;
            var shortNet = ShortNetworks(tubes);
            for (int i = 0; i < tubes.Count; i++)
            {
                var w = tubes[i]; var run = runOf[i];
                float width = 0f, roof = 0f;
                if (run != null) (width, roof) = ShapeOf(run);
                else if (shortNet[i]) roof = BoxRoof;   // an underpass nobody registered: a concrete culvert (owner 2026-12-14)
                // OSM's two one-way halves of one tube (Nibetunnelen, 2026-12-19) run beside its centre: neither has the whole width round it.
                if (run != null && ways.TryGetValue(run.Id, out var sides) && sides == 3 && w.Tag("oneway") is string one && one != "no") width = 0f;
                if (width > 0f || roof > 0f) w.Tags[ShapeTag] = FormattableString.Invariant($"{width:0.##};{roof:0.##}");
            }
        }

        /// <summary>The tags <see cref="Apply"/> gives.</summary>
        public static readonly string[] Own = { NameTag, ShapeTag, MouthTag, StationTag };

        /// <summary>The tube's start and a portal's point agree within this (m).</summary>
        public const double MouthAgree = 8;

        /// <summary>
        /// How far (m) in from a way's start (<paramref name="atEnd"/>: its end) NVDB has the tube begin; −1 where it does not say so clearly. NVDB's own two answers must agree: the
        /// tube's line (67) ends there and a portal (69) stands there. The portal alone is no mouth: of the 223 more than 8 m inside an OSM tube, 89 lie on a tube
        /// that starts at OSM's end, and 43 are the far or middle point of a built portal as long as the distance (its length, 3097), under 15–65 m of rock.
        /// </summary>
        public static double MouthIn(RoadWay w, NvdbTubeRun run, bool atEnd)
        {
            var line = new List<double2>(w.Nodes.Count);
            foreach (var p in w.Nodes) line.Add(new double2(p.E, p.N));
            if (atEnd) line.Reverse();
            // Along the line from its first point to the foot of q, NaN more than Reach beside it.
            double Along(double2 q)
            {
                double best = Reach, at = double.NaN, s = 0;
                for (int i = 0; i + 1 < line.Count; i++)
                {
                    double2 a = line[i], ab = line[i + 1] - a; double l2 = math.lengthsq(ab);
                    if (l2 < 1e-9) continue;
                    double t = math.saturate(math.dot(q - a, ab) / l2), d = math.distance(q, a + ab * t);
                    if (d < best) { best = d; at = s + t * math.sqrt(l2); }
                    s += math.sqrt(l2);
                }
                return at;
            }
            double2 e0 = run.Points[0].xy, e1 = run.Points[run.Points.Count - 1].xy, start = math.distancesq(e0, line[0]) < math.distancesq(e1, line[0]) ? e0 : e1;
            double tube = Along(start);
            if (double.IsNaN(tube)) return -1;
            foreach (var (points, built) in run.Portals)
            {
                double2 near = points[0].xy;
                foreach (var q in points) if (math.distancesq(q.xy, start) < math.distancesq(near, start)) near = q.xy;
                double at = Along(near);
                if (math.abs(at - tube) <= MouthAgree) return built >= 0.6 * at ? 0 : math.min(at, tube);
            }
            return -1;
        }

        /// <summary>The two numbers of a way's <see cref="MouthTag"/>, −1 without one.</summary>
        public static double MouthOf(Dictionary<string, string> tags, bool atEnd)
        {
            if (tags == null || !tags.TryGetValue(MouthTag, out var v)) return -1;
            int semi = v.IndexOf(';');
            return double.Parse(atEnd ? v.Substring(semi + 1) : v.Substring(0, semi), CultureInfo.InvariantCulture);
        }

        /// <summary>A run's registered inside: the width between its walls (0 unknown) and a box's roof (0 a rock tube's arch). The profile's number
        /// (1977: "T8,5") is the tube's whole width at the road (N500); a "Rektangulært tverrsnitt" has its width (3897) and height (10883) apart.</summary>
        public static (float width, float roof) ShapeOf(NvdbTubeRun r)
        {
            float width = 0f;
            bool rect = r.Profile != null && r.Profile.StartsWith("Rekt", System.StringComparison.Ordinal);
            if (rect) { if (r.BoxWidth >= 3f && r.BoxWidth <= 2f * RoadConstants.MaxHalf) width = r.BoxWidth; }
            else if (r.Profile != null && r.Profile.StartsWith("T", System.StringComparison.Ordinal) && float.TryParse(r.Profile.Substring(1).Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var t)) width = t;
            bool box = rect || r.Type == "Lokk" || r.Type == "Senketunnel";
            return (width, !box ? 0f : r.BoxHeight >= MinRoof && r.BoxHeight <= MaxRoof ? r.BoxHeight : BoxRoof);
        }

        /// <summary>The inside a way's <see cref="ShapeTag"/> gives a road <paramref name="paved"/> m wide (<see cref="TubeShape.Round"/>); the default without one.</summary>
        public static TubeShape ShapeOf(Dictionary<string, string> tags, ref float paved)
        {
            if (tags == null || !tags.TryGetValue(ShapeTag, out var v)) return default;
            int semi = v.IndexOf(';');
            return TubeShape.Round(ref paved, float.Parse(v.Substring(0, semi), CultureInfo.InvariantCulture), float.Parse(v.Substring(semi + 1), CultureInfo.InvariantCulture));
        }

        /// <summary>Per tube way: the tube ways joined to it by shared nodes are together shorter than <see cref="UnderpassMax"/>.</summary>
        public static bool[] ShortNetworks(List<RoadWay> tubes)
        {
            var net = new int[tubes.Count]; var length = new double[tubes.Count];
            int Find(int i) { while (net[i] != i) i = net[i] = net[net[i]]; return i; }
            var at = new Dictionary<(long, long), int>();
            for (int i = 0; i < tubes.Count; i++)
            {
                net[i] = i;
                foreach (var p in tubes[i].Nodes)
                {
                    var k = ((long)math.round(p.E * 100), (long)math.round(p.N * 100));
                    if (at.TryGetValue(k, out var j)) net[Find(i)] = Find(j); else at[k] = i;
                }
            }
            for (int i = 0; i < tubes.Count; i++)
                for (int k = 0; k + 1 < tubes[i].Nodes.Count; k++)
                    length[Find(i)] += math.distance(new double2(tubes[i].Nodes[k].E, tubes[i].Nodes[k].N), new double2(tubes[i].Nodes[k + 1].E, tubes[i].Nodes[k + 1].N));
            var result = new bool[tubes.Count];
            for (int i = 0; i < tubes.Count; i++) result[i] = length[Find(i)] < UnderpassMax;
            return result;
        }

        /// <summary>The run beside most of the way (by length), null when less than <see cref="MinShare"/> of it has one; <paramref name="along"/>: the way runs its way, not against it.</summary>
        public static NvdbTubeRun RunAlong(RoadWay w, List<NvdbTubeRun> runs, out bool along)
        {
            along = true;
            if (runs.Count == 0) return null;
            double cos = math.cos(math.radians(MaxTurnDeg)), total = 0, matched = 0;
            var by = new Dictionary<long, (NvdbTubeRun run, double m, double sense)>();   // per object: a tube's line may come in several parts
            for (int i = 0; i + 1 < w.Nodes.Count; i++)
            {
                double2 a = new double2(w.Nodes[i].E, w.Nodes[i].N), ab = new double2(w.Nodes[i + 1].E, w.Nodes[i + 1].N) - a;
                double len = math.length(ab);
                if (len < 1e-6) continue;
                int n = math.clamp((int)(len / 10), 1, 50);
                for (int k = 0; k < n; k++)
                {
                    total += len / n;
                    var best = Nearest(a + ab * ((k + 0.5) / n), ab / len, runs, cos, out double sense);
                    if (best == null) continue;
                    matched += len / n; by.TryGetValue(best.Id, out var s); by[best.Id] = (best, s.m + len / n, s.sense + sense * len / n);
                }
            }
            if (matched < MinShare * total) return null;
            NvdbTubeRun most = null; double m = 0;
            foreach (var kv in by) if (kv.Value.m > m || kv.Value.m == m && kv.Key < most.Id) { (most, m, _) = kv.Value; along = kv.Value.sense >= 0; }
            return most;
        }

        static NvdbTubeRun Nearest(double2 p, double2 dir, List<NvdbTubeRun> runs, double cos, out double sense)
        {
            sense = 0;
            NvdbTubeRun best = null; double bestD = Reach;
            foreach (var r in runs)
            {
                if (p.x < r.Min.x - Reach || p.x > r.Max.x + Reach || p.y < r.Min.y - Reach || p.y > r.Max.y + Reach) continue;
                for (int i = 0; i + 1 < r.Points.Count; i++)
                {
                    double2 a = r.Points[i].xy, ab = r.Points[i + 1].xy - a;
                    double l2 = math.lengthsq(ab);
                    if (l2 < 1e-6 || math.abs(math.dot(ab, dir)) < cos * math.sqrt(l2)) continue;
                    double d = math.distance(p, a + ab * math.saturate(math.dot(p - a, ab) / l2));
                    if (d < bestD) { bestD = d; best = r; sense = math.sign(math.dot(ab, dir)); }
                }
            }
            return best;
        }

        /// <summary>A tube's length (m): the registered one (1317), the length of its lines where that is missing or not half to twice it (Fåbergtunnelen: 2.9, in km).</summary>
        public static float LengthOf(double registered, List<List<double3>> lines)
        {
            double sum = 0;
            foreach (var l in lines) for (int i = 0; i + 1 < l.Count; i++) sum += math.distance(l[i].xy, l[i + 1].xy);
            return (float)(registered > 0.5 * sum && registered < 2 * sum ? registered : sum);
        }

        static readonly RegexOptions Rx = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
        // The name up to its word for the tunnel, with the number that tells two neighbours apart ("Breimsfjelltunnelen 2 hovedløp").
        static readonly Regex Whole = new Regex(@"^.*?(tunn?ell?en|tunellen|lokket|porten)(?![\p{L}])(\s+(\d+|I+)(?!\S))?", Rx);
        // From here on it names one tube of several, not the tunnel.
        static readonly Regex TubePart = new Regex(@"[\s,–-]+((\S+-)?arm|rampe|(av|på)[- ]?(på)?rampe|avkjøring|avkj|påkjøring|env|(hoved|sekundær|felles|krabbe)?-?løp|sekundær-|nytt løp|(nord|sør|øst|vest)gående|vestg|østg|mot|fra|retning|trafikk|rundkjøring|lokk|GS-?\s?tunnel|GS|sykkel|privat|for)(?![\p{L}]).*$", Rx);
        // A walkers' and cyclists' tunnel beside the road's: not the road's tube.
        static readonly Regex ForWalkers = new Regex(@"(?<!\p{L})(GS(-|\s|t|$)|gang(-|veg)|gående|sykkel)", Rx);
        static readonly Regex RoadNumber = new Regex(@"^(E|Rv\.?|Fv\.?)\s?\d+\s*", Rx);

        /// <summary>The tunnel's own name out of NVDB's name of one tube: "Hundvågtunnelen pårampe mot Stavanger" → "Hundvågtunnelen"; null when nothing is left.</summary>
        public static string CleanName(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;
            var s = Regex.Replace(raw.Replace('_', ' '), @"\s+", " ").Trim();
            s = RoadNumber.Replace(Regex.Replace(s, @"\s*\(.*$", ""), "");
            var whole = Whole.Match(s); var part = TubePart.Match(" " + s);
            s = whole.Success && (!part.Success || part.Index >= whole.Length) ? whole.Value : TubePart.Replace(" " + s, "").Trim();
            s = s.Trim(' ', ',', '.', '-');
            return s.Length == 0 ? null : s;   // "Å" in Lofoten is a name
        }

        /// <summary>
        /// NVDB's name, or the map's where that is the tunnel's and NVDB's only its place: "Opera Ekeberg" on a way named "Operatunnelen / Ekebergtunnelen" →
        /// "Ekebergtunnelen", "Vålerenga" → "Vålerengtunnelen".
        /// </summary>
        static string OwnName(string nvdb, string osm)
        {
            if (osm == null || Whole.IsMatch(nvdb)) return nvdb;
            var last = osm.Substring(osm.LastIndexOf('/') + 1).Trim();
            return Whole.IsMatch(last) ? CleanName(last) ?? nvdb : nvdb;
        }

        /// <summary>The status line's text for a way's <see cref="NameTag"/>: "LÆRDALSTUNNELEN 24.5 KM", "FRETHEIMTUNNELEN 650 M" (from a kilometre up in km); null without one.</summary>
        public static string Sign(string tag)
        {
            int bar = tag?.LastIndexOf('|') ?? -1;
            if (bar < 0 || !float.TryParse(tag.Substring(bar + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out var m)) return null;
            return tag.Substring(0, bar).ToUpperInvariant() + (m >= 995f ? FormattableString.Invariant($" {m / 1000f:0.0} KM") : FormattableString.Invariant($" {math.round(m / 10f) * 10f:0} M"));
        }
    }
}
