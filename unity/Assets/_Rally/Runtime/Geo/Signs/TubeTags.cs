using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using Unity.Mathematics;

namespace Rally.Geo
{
    /// <summary>
    /// What NVDB 67 Tunnelløp registers for the tube an OSM way runs through, written onto the way as a tag when the road answer comes in
    /// (OverpassSource.FetchRoads; owner 2026-12-23): the tag follows the way through the stub prune, the tiles and the neighbouring
    /// regions, where NVDB's own lines did not (RoadStubs.Prune). <see cref="NameTag"/>: the tunnel's name and length, "Lærdalstunnelen|24509".
    /// </summary>
    public static class TubeTags
    {
        public const string NameTag = "rally:tunnel";
        /// <summary>A way takes the run that lies within this distance (m) and <see cref="MaxTurnDeg"/> of its direction along most of it …</summary>
        public const double Reach = 8, MaxTurnDeg = 30;
        /// <summary>… when at least this share of the way has a run beside it.</summary>
        public const double MinShare = 0.5;
        /// <summary>A shorter tunnel (m) is not named: an underpass.</summary>
        public const float MinNamed = 100f;

        /// <summary>
        /// An OSM <c>tunnel</c> value that means a tube through the ground. Not: a culvert, a passage through a building, <c>covered</c> (a roof over
        /// a road in the open: a canopy, a building over a yard; Ringebu 2026-12-15, a service road under a roof drawn as a tube in the open),
        /// an avalanche gallery (as Rally.Roads.Tunnels.KindOf).
        /// </summary>
        public static bool IsTube(string tunnel)
            => !string.IsNullOrEmpty(tunnel) && tunnel != "no" && tunnel != "culvert" && tunnel != "building_passage" && tunnel != "covered" && tunnel != "avalanche_protector";

        /// <summary>The tags on every road way through a tunnel in <paramref name="roads"/>, from its <see cref="RoadGraphData.TubeRuns"/>.</summary>
        public static void Apply(RoadGraphData roads)
        {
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
            foreach (var w in roads.Ways)
            {
                if (!IsTube(w.Tag("tunnel")) || w.Nodes.Count < 2) continue;
                var run = RunAlong(w, runs);
                if (run == null) continue;
                var name = CleanName(run.Name);
                if (name != null && longest[(run.Tunnel, name)] is var len && len >= MinNamed)
                    w.Tags[NameTag] = OwnName(name, w.Name) + "|" + len.ToString("0", CultureInfo.InvariantCulture);
            }
        }

        /// <summary>The run beside most of the way (by length), null when less than <see cref="MinShare"/> of it has one.</summary>
        public static NvdbTubeRun RunAlong(RoadWay w, List<NvdbTubeRun> runs)
        {
            if (runs.Count == 0) return null;
            double cos = math.cos(math.radians(MaxTurnDeg)), total = 0, matched = 0;
            var by = new Dictionary<long, (NvdbTubeRun run, double m)>();   // per object: a tube's line may come in several parts
            for (int i = 0; i + 1 < w.Nodes.Count; i++)
            {
                double2 a = new double2(w.Nodes[i].E, w.Nodes[i].N), ab = new double2(w.Nodes[i + 1].E, w.Nodes[i + 1].N) - a;
                double len = math.length(ab);
                if (len < 1e-6) continue;
                int n = math.clamp((int)(len / 10), 1, 50);
                for (int k = 0; k < n; k++)
                {
                    total += len / n;
                    var best = Nearest(a + ab * ((k + 0.5) / n), ab / len, runs, cos);
                    if (best == null) continue;
                    matched += len / n; by.TryGetValue(best.Id, out var s); by[best.Id] = (best, s.m + len / n);
                }
            }
            if (matched < MinShare * total) return null;
            NvdbTubeRun most = null; double m = 0;
            foreach (var kv in by) if (kv.Value.m > m || kv.Value.m == m && kv.Key < most.Id) (most, m) = kv.Value;
            return most;
        }

        static NvdbTubeRun Nearest(double2 p, double2 dir, List<NvdbTubeRun> runs, double cos)
        {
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
                    if (d < bestD) { bestD = d; best = r; }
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
