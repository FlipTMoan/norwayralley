using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Rally.Core;
using Unity.Mathematics;

namespace Rally.Geo
{
    /// <summary>NVDB 162 / 823 "Kontrollretning": the traffic the camera watches, relative to the object's own direction.</summary>
    public enum ControlDirection : byte { Unknown, With, Against }

    /// <summary>One NVDB 162 ATK-punkt (a speed camera box).</summary>
    public sealed class AtkPoint
    {
        public long Id;
        public string Name;
        /// <summary>The box (its own geometry) or, without one, its point on the centre line.</summary>
        public Utm33 Position;
        /// <summary>Its point on the road's reference line (lokasjon.geometri).</summary>
        public Utm33 RoadPoint;
        public bool InTunnel;
        public ControlDirection Control;
        /// <summary>The placement (lokasjon.stedfestinger[0]): veglenkesekvens, relative position, and whether it runs MOT the sequence.</summary>
        public long SequenceId;
        public double RelPos = double.NaN;
        public bool AgainstSequence;
        /// <summary>The 823 Streknings-ATK it belongs to (an end box of a section control), 0 when none.</summary>
        public long SectionId;
        /// <summary>Unit (E, N) direction of the traffic it watches, from the metering lookup; null when unknown.</summary>
        public double2? Travel;
        /// <summary>The bundle baked the metering lookup (<see cref="NvdbSpeedCameras.TravelKey"/>, 2026-12-17): no live lookup for it.</summary>
        public bool Metered;
    }

    /// <summary>One NVDB 823 Streknings-ATK (average-speed section): its line in the controlled travel direction.</summary>
    public sealed class AtkSection
    {
        public long Id;
        public string Name;
        /// <summary>The section in the controlled direction (first point = entry); empty when the direction is unknown.</summary>
        public List<Utm33> Line = new List<Utm33>();
        public double Length;
    }

    public sealed class SpeedCameraSet
    {
        public List<AtkPoint> Points = new List<AtkPoint>();
        public List<AtkSection> Sections = new List<AtkSection>();
        public static readonly SpeedCameraSet Empty = new SpeedCameraSet();
    }

    /// <summary>
    /// Speed cameras from Statens vegvesen's NVDB (API Les v4, NLOD): 162 ATK-punkt and 823 Streknings-ATK in a coarse
    /// tile, through the GeoCache (kind "nvdb") like the signs and lights. The direction a box watches: its Kontrollretning
    /// against the veglenkesekvens' metering direction, found with one <c>vegnett/api/v4/veg</c> lookup a little further
    /// along the sequence (cached too); the stedfesting's own <c>retning</c> MOT flips it. Checked 2026-11-23 on 37 boxes
    /// with their own geometry: 35 stand on the right of the traffic this gives. Unreachable NVDB yields null (asked again
    /// later); a failed metering lookup leaves <see cref="AtkPoint.Travel"/> null (the placement then uses the box's side).
    /// Since 2026-12-17 the bundle bakes that lookup (bake/bake_nvdb.py travel_of, <see cref="TravelKey"/>): ~30 vegnett requests at
    /// the Oslo start became none; a bundle baked before it, or a box the bake could not look up, is still asked live.
    /// </summary>
    public sealed class NvdbSpeedCameras
    {
        public const int TypePoint = 162, TypeSection = 823;
        public const int PropName = 9522, PropControl = 9527, PropInfo = 11583;
        public const int PropSectionName = 9520, PropSectionControl = 9519;
        public const string Include = "geometri,egenskaper,lokasjon,relasjoner";
        public const string VegBase = "https://nvdbapiles.atlas.vegvesen.no/vegnett/api/v4/veg";
        /// <summary>How far along the sequence (as a fraction) the metering lookup asks.</summary>
        public const double MeterStep = 0.0005;
        /// <summary>The baked metering result on a bundle object (BundleSource.NvdbObject): [dE, dN], or [] when the lookup gave no direction.</summary>
        public const string TravelKey = "rally:travel";

        readonly CachedSource<string> cache;
        public NvdbSpeedCameras(IGeoCache cache) { this.cache = CachedSource<string>.Text(cache, "nvdb"); }

        /// <summary>The map-data bundle, asked before NVDB for 162 / 823 (null: NVDB only). It also carries the metering result (<see cref="TravelKey"/>).</summary>
        public BundleSource Bundle;

        public async Task<SpeedCameraSet> Fetch(Bounds25833 bounds, CancellationToken ct)
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(NvdbSource.TimeoutMs);
            try
            {
                var tally = new BundleSource.Tally();
                var points = Objects(TypePoint, bounds, cts.Token, tally);
                var sections = Objects(TypeSection, bounds, cts.Token, tally);
                var set = new SpeedCameraSet();
                foreach (var o in await points) { var p = ParsePoint(o); if (p != null) set.Points.Add(p); }
                foreach (var o in await sections) { var s = ParseSection(o); if (s != null) set.Sections.Add(s); }
                tally.Log("speed cameras", bounds);
                var lookups = new List<Task>();
                foreach (var p in set.Points) if (!p.Metered && bounds.Contains(p.Position)) lookups.Add(Meter(p, cts.Token));
                await Task.WhenAll(lookups);
                return set;
            }
            catch (Exception e) when (!ct.IsCancellationRequested)
            {
                RallyLog.Warn($"overlay: speed cameras unavailable: {e.Message}");
                return null;
            }
        }

        async Task<List<Dictionary<string, object>>> Objects(int type, Bounds25833 b, CancellationToken ct, BundleSource.Tally tally)
        {
            if (Bundle != null)
            {
                var baked = await Bundle.NvdbObjects(type, b);
                if (baked != null) { tally.Add(type, baked.Count); return baked; }
            }
            string url = NvdbSource.FirstPageUrl(type, b, Include);
            var list = new List<Dictionary<string, object>>();
            for (int page = 0; page < NvdbSource.MaxPages && url != null; page++)
            {
                var text = await cache.Get(url, () => Http.GetText(url, NvdbSource.TimeoutMs, ct, NvdbSource.Headers));
                var data = Json.ParseObject(text);
                var batch = data.Arr("objekter");
                if (batch == null || batch.Count == 0) break;
                foreach (var o in batch) if (o is Dictionary<string, object> d) list.Add(d);
                url = data.Obj("metadata")?.Obj("neste")?.Str("href");
            }
            return list;
        }

        /// <summary>The URL of the point <see cref="MeterStep"/> further along (or back, at the sequence's end) from the box.</summary>
        public static string MeterUrl(AtkPoint p, out bool back)
        {
            back = p.RelPos + MeterStep > 1;
            double rel = back ? p.RelPos - MeterStep : p.RelPos + MeterStep;
            return $"{VegBase}?veglenkesekvens={rel.ToString("0.00000000", CultureInfo.InvariantCulture)}@{p.SequenceId}&srid=5973";
        }

        async Task Meter(AtkPoint p, CancellationToken ct)
        {
            if (p.Control == ControlDirection.Unknown || p.SequenceId == 0 || double.IsNaN(p.RelPos)) return;
            try
            {
                var url = MeterUrl(p, out bool back);
                var text = await cache.Get(url, () => Http.GetText(url, NvdbSource.TimeoutMs, ct, NvdbSource.Headers));
                var g = Wkt.Parse(Json.ParseObject(text).Obj("geometri")?.Str("wkt"));
                if (g != null) p.Travel = TravelOf(p, g.Points[0], back);
            }
            catch (Exception e) when (!ct.IsCancellationRequested) { RallyLog.Info($"overlay: speed camera {p.Id} metering lookup failed: {e.Message}"); }
        }

        /// <summary>
        /// The watched travel direction from the box's road point and a point further along the sequence (<paramref name="back"/>:
        /// further back): the metering direction, flipped for a stedfesting MOT the sequence, flipped for "Mot metreringsretning".
        /// </summary>
        public static double2? TravelOf(AtkPoint p, Utm33 along, bool back)
        {
            var d = along.Minus(p.RoadPoint);
            if (math.length(d) < 1e-3) return null;
            d = math.normalize(d);
            if (back) d = -d;
            if (p.AgainstSequence) d = -d;
            if (p.Control == ControlDirection.Against) d = -d;
            return d;
        }

        static string Property(Dictionary<string, object> obj, int id)
        {
            var props = obj.Arr("egenskaper");
            if (props == null) return null;
            foreach (var po in props)
                if (po is Dictionary<string, object> p && (long)p.Num("id", -1) == id)
                {
                    var v = p.Get("verdi");
                    return v == null ? null : v is string s ? s : Json.Stringify(v);
                }
            return null;
        }

        public static ControlDirection ControlOf(string verdi)
            => verdi == null ? ControlDirection.Unknown : verdi.StartsWith("Med", StringComparison.Ordinal) ? ControlDirection.With
             : verdi.StartsWith("Mot", StringComparison.Ordinal) ? ControlDirection.Against : ControlDirection.Unknown;

        public static AtkPoint ParsePoint(Dictionary<string, object> obj)
        {
            var own = Wkt.Parse(obj.Obj("geometri")?.Str("wkt"));
            var loc = obj.Obj("lokasjon");
            var road = Wkt.Parse(loc?.Obj("geometri")?.Str("wkt"));
            if ((own == null || own.Type != "POINT") && road == null) return null;
            var p = new AtkPoint
            {
                Id = obj.Long("id"),
                Name = Property(obj, PropName),
                Control = ControlOf(Property(obj, PropControl)),
                InTunnel = (Property(obj, PropInfo) ?? "").IndexOf("tunnel", StringComparison.OrdinalIgnoreCase) >= 0,
            };
            p.Position = own != null && own.Type == "POINT" ? own.Points[0] : road.Points[0];
            p.RoadPoint = road != null ? road.Points[0] : p.Position;
            var placements = loc?.Arr("stedfestinger");
            if (placements != null && placements.Count > 0 && placements[0] is Dictionary<string, object> st)
            {
                p.SequenceId = (long)st.Num("veglenkesekvensid", 0);
                p.RelPos = st.Num("relativPosisjon", double.NaN);
                p.AgainstSequence = st.Str("retning") == "MOT";
            }
            if (obj.Get(TravelKey) is List<object> travel)
            {
                p.Metered = true;
                if (travel.Count == 2 && travel[0] is double te && travel[1] is double tn) p.Travel = new double2(te, tn);
            }
            var parents = obj.Obj("relasjoner")?.Arr("foreldre");
            if (parents != null)
                foreach (var r in parents)
                    if (r is Dictionary<string, object> rel && (long)(rel.Obj("type")?.Num("id", -1) ?? -1) == TypeSection)
                        foreach (var id in rel.Arr("vegobjekter") ?? new List<object>())
                            if (id is double d) p.SectionId = (long)d;
            return p;
        }

        /// <summary>
        /// One Streknings-ATK: its (MULTI)LINESTRING chained into one line (the parts joined end to nearest end, the first part
        /// keeping its order: NVDB draws the line in the object's own direction, a stedfesting MOT its sequence included),
        /// reversed for "Mot metreringsretning". Checked 2026-11-23 against the names of the 18 sections placed MOT their
        /// sequence ("Gudvanga – Flenjatunnelen mot Oslo" runs east, "Bømlafjordtunnelen mot Stavanger" south …). Null without
        /// a line or a direction.
        /// </summary>
        public static AtkSection ParseSection(Dictionary<string, object> obj)
        {
            var parts = Lines(obj.Obj("geometri")?.Str("wkt"));
            var control = ControlOf(Property(obj, PropSectionControl));
            if (parts.Count == 0 || control == ControlDirection.Unknown) return null;
            var line = Chain(parts);
            if (control == ControlDirection.Against) line.Reverse();
            double len = 0;
            for (int i = 1; i < line.Count; i++) len += math.length(line[i].Minus(line[i - 1]));
            if (len < 50) return null;
            return new AtkSection { Id = obj.Long("id"), Name = Property(obj, PropSectionName), Line = line, Length = len };
        }

        /// <summary>The parts of a LINESTRING or MULTILINESTRING (Z) as point lists; empty for anything else.</summary>
        public static List<List<Utm33>> Lines(string wkt)
        {
            var parts = new List<List<Utm33>>();
            if (string.IsNullOrEmpty(wkt)) return parts;
            var s = wkt.Trim();
            if (s.StartsWith("MULTILINESTRING", StringComparison.OrdinalIgnoreCase))
            {
                int open = s.IndexOf('('), close = s.LastIndexOf(')');
                if (open < 0 || close <= open) return parts;
                foreach (var piece in s.Substring(open + 1, close - open - 1).Split(new[] { "),", ")" }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var body = piece.Trim().TrimStart(',').Trim().TrimStart('(');
                    if (body.Length == 0) continue;
                    var g = Wkt.Parse("LINESTRING (" + body + ")");
                    if (g != null && g.Points.Count >= 2) parts.Add(g.Points);
                }
                return parts;
            }
            var one = Wkt.Parse(s);
            if (one != null && one.Type == "LINESTRING" && one.Points.Count >= 2) parts.Add(one.Points);
            return parts;
        }

        /// <summary>The parts joined into one line: from the first part's end, each next the part with the nearest end (reversed when needed).</summary>
        public static List<Utm33> Chain(List<List<Utm33>> parts)
        {
            var line = new List<Utm33>(parts[0]);
            var left = new List<List<Utm33>>(parts.GetRange(1, parts.Count - 1));
            while (left.Count > 0)
            {
                Utm33 head = line[0], tail = line[line.Count - 1];
                int best = 0; double bestD = double.MaxValue; int how = 0;   // 0 append, 1 append reversed, 2 prepend, 3 prepend reversed
                for (int i = 0; i < left.Count; i++)
                {
                    var q = left[i];
                    double[] d = { Dist(tail, q[0]), Dist(tail, q[q.Count - 1]), Dist(head, q[q.Count - 1]), Dist(head, q[0]) };
                    for (int k = 0; k < 4; k++) if (d[k] < bestD) { bestD = d[k]; best = i; how = k; }
                }
                var part = new List<Utm33>(left[best]);
                left.RemoveAt(best);
                if (how == 1 || how == 3) part.Reverse();
                if (how <= 1) line.AddRange(part); else line.InsertRange(0, part);
            }
            return line;
        }

        static double Dist(Utm33 a, Utm33 b) => math.length(a.Minus(b));
    }
}
