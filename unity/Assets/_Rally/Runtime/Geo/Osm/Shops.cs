using System.Collections.Generic;
using Rally.Core;

namespace Rally.Geo
{
    /// <summary>The kinds of the bundle's <c>shop</c> group (bake/bake_shops.py, tasks/plan_20261221_shops_fuel.md).</summary>
    public enum ShopKind : byte { Shop, Fuel, Charging }

    /// <summary>
    /// One object of the bundle layer <c>shop</c> in EPSG:25833: a shop (<c>shop=*</c>, a point inside its building), a petrol station
    /// (<c>amenity=fuel</c>: a point, or its forecourt or shop building outline) or an EV charger (<c>amenity=charging_station</c>).
    /// Kept on <see cref="Features.Shops"/>; World/Shops draws them.
    /// </summary>
    public sealed class ShopPlace
    {
        public long Id;
        public ShopKind Kind;
        /// <summary>The point (a fuel area: its representative point, inside the outline).</summary>
        public Utm33 Pos;
        /// <summary>A fuel area's outline (no closing point); null for a point.</summary>
        public List<Utm33> Outline;
        /// <summary>The outline is a building (the station's shop), not the forecourt.</summary>
        public bool OutlineIsBuilding;
        /// <summary>OSM <c>shop</c> value (supermarket, kiosk …), <c>name</c>, <c>brand</c>, <c>opening_hours</c>.</summary>
        public string Type, Name, Brand, Hours;
        /// <summary>Fuel: diesel / 95 / HVO tagged yes.</summary>
        public bool Diesel, Petrol95, Hvo;
        /// <summary>The text a sign shows: the name, else the brand; null when neither (no sign).</summary>
        public string SignText => !string.IsNullOrWhiteSpace(Name) ? Name.Trim() : !string.IsNullOrWhiteSpace(Brand) ? Brand.Trim() : null;
    }

    public static class ShopParse
    {
        /// <summary>Building tag set by <see cref="TagBuildings"/>: the names of the mapped shops in it, one per line (at most <see cref="MaxPerBuilding"/>).</summary>
        public const string ShopTag = "rally:shops";
        public const int MaxPerBuilding = 3;
        /// <summary>Building tag beside <see cref="ShopTag"/>: each shop's <c>opening_hours</c> on the same line (empty: not mapped).</summary>
        public const string HoursTag = "rally:shophours";
        /// <summary>Building tag beside <see cref="ShopTag"/>: each shop's OSM <c>brand</c> on the same line (empty: not mapped); the sign's colours.</summary>
        public const string BrandTag = "rally:shopbrands";

        /// <summary>The places of decoded <c>shop</c> objects (BundleSource.ShopObjects); unknown kinds and empty geometry are left out.</summary>
        public static List<ShopPlace> From(List<(GtndLayer layer, int k)> objects)
        {
            var list = new List<ShopPlace>(objects?.Count ?? 0);
            if (objects == null) return list;
            foreach (var (l, k) in objects)
            {
                var tags = new Dictionary<string, string>();
                for (int c = 0; c < l.Props.Length; c++) if (l.Attrs[c][k] is string v) tags[l.Props[c]] = v;
                var pts = new List<Utm33>();
                int p0 = l.PartStart[k];
                if (l.PartStart[k + 1] <= p0) continue;
                for (int i = l.PointStart[p0]; i < l.PointStart[p0 + 1]; i++) pts.Add(Proj.ToUtm(new LatLon(l.Y[i], l.X[i])));
                var s = Make(l.Ids[k], tags, pts);
                if (s != null) list.Add(s);
            }
            return list;
        }

        /// <summary>A place from its tags (<c>rally:kind</c> and the kept OSM tags) and points (one: a point; three or more: a fuel outline); null when not one.</summary>
        public static ShopPlace Make(long id, Dictionary<string, string> tags, List<Utm33> pts)
        {
            if (pts == null || pts.Count == 0 || !tags.TryGetValue("rally:kind", out var kind)) return null;
            ShopKind sk;
            switch (kind) { case "shop": sk = ShopKind.Shop; break; case "fuel": sk = ShopKind.Fuel; break; case "charging": sk = ShopKind.Charging; break; default: return null; }
            string T(string key) => tags.TryGetValue(key, out var v) ? v : null;
            var s = new ShopPlace
            {
                Id = id, Kind = sk, Type = T("shop"), Name = T("name"), Brand = T("brand"), Hours = T("opening_hours"),
                Diesel = T("fuel:diesel") == "yes", Petrol95 = T("fuel:octane_95") == "yes", Hvo = T("fuel:HVO100") == "yes",
            };
            if (pts.Count >= 3 && sk == ShopKind.Fuel)
            {
                s.Outline = pts;
                s.OutlineIsBuilding = T("rally:building") == "yes";
                s.Pos = Centroid(pts);
            }
            else s.Pos = pts[0];
            return s;
        }

        static Utm33 Centroid(List<Utm33> ring)
        {
            double a = 0, cx = 0, cy = 0;
            for (int i = 0; i < ring.Count; i++)
            {
                var p = ring[i]; var q = ring[(i + 1) % ring.Count];
                double x0 = p.E - ring[0].E, y0 = p.N - ring[0].N, x1 = q.E - ring[0].E, y1 = q.N - ring[0].N;
                double c = x0 * y1 - x1 * y0;
                a += c; cx += (x0 + x1) * c; cy += (y0 + y1) * c;
            }
            if (System.Math.Abs(a) < 1e-9) return ring[0];
            return new Utm33(ring[0].E + cx / (3 * a), ring[0].N + cy / (3 * a));
        }

        /// <summary>Is <paramref name="p"/> inside the ring <paramref name="poly"/> (even-odd)?</summary>
        public static bool Inside(List<Utm33> poly, Utm33 p)
        {
            bool inside = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                var a = poly[i]; var b = poly[j];
                if ((a.N > p.N) != (b.N > p.N) && p.E < (b.E - a.E) * (p.N - a.N) / (b.N - a.N) + a.E) inside = !inside;
            }
            return inside;
        }

        /// <summary>
        /// Puts every shop with a sign text on the building it lies in (<see cref="ShopTag"/>: the names, one per line, each once, at most
        /// <see cref="MaxPerBuilding"/>): the building gets a shopfront (World/FacadeUse) and the names a sign (World/Shops). A shop in
        /// no building gets nothing. A petrol station's shop building without a name of its own gets the station's (owner 2026-12-27,
        /// <see cref="StationShop"/>). Returns how many shops and stations found their building.
        /// </summary>
        public static int TagBuildings(Features f)
        {
            if (f == null || f.Shops == null || f.Shops.Count == 0 || f.Buildings.Count == 0) return 0;
            int n = 0;
            List<(double minE, double minN, double maxE, double maxN)> boxes = null;
            var stations = new List<ShopPlace>();
            foreach (var s in f.Shops)
            {
                if (s.Kind == ShopKind.Charging) continue;
                var text = s.SignText;
                if (text == null) continue;
                if (s.Kind == ShopKind.Fuel) { stations.Add(s); continue; }
                if (boxes == null)
                {
                    boxes = new List<(double, double, double, double)>(f.Buildings.Count);
                    foreach (var b in f.Buildings)
                    {
                        double x0 = double.MaxValue, y0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue;
                        foreach (var p in b.Polygon) { if (p.E < x0) x0 = p.E; if (p.E > x1) x1 = p.E; if (p.N < y0) y0 = p.N; if (p.N > y1) y1 = p.N; }
                        boxes.Add((x0, y0, x1, y1));
                    }
                }
                for (int i = 0; i < f.Buildings.Count; i++)
                {
                    var bx = boxes[i];
                    if (s.Pos.E < bx.minE || s.Pos.E > bx.maxE || s.Pos.N < bx.minN || s.Pos.N > bx.maxN) continue;
                    var b = f.Buildings[i];
                    if (b.Polygon.Count < 3 || !Inside(b.Polygon, s.Pos)) continue;
                    b.Tags = b.Tags == null ? new Dictionary<string, string>() : new Dictionary<string, string>(b.Tags);   // houses with the same tags share theirs (OverpassSource.ParseFeatures)
                    b.Tags.TryGetValue(ShopTag, out var have);
                    var names = string.IsNullOrEmpty(have) ? new List<string>() : new List<string>(have.Split('\n'));
                    b.Tags.TryGetValue(HoursTag, out var hv);
                    var hours = names.Count == 0 ? new List<string>() : new List<string>((hv ?? "").Split('\n'));
                    while (hours.Count < names.Count) hours.Add("");
                    b.Tags.TryGetValue(BrandTag, out var bv);
                    var brands = names.Count == 0 ? new List<string>() : new List<string>((bv ?? "").Split('\n'));
                    while (brands.Count < names.Count) brands.Add("");
                    if (!names.Contains(text) && names.Count < MaxPerBuilding) { names.Add(text); hours.Add((s.Hours ?? "").Replace('\n', ' ')); brands.Add((s.Brand ?? "").Replace('\n', ' ')); }
                    b.Tags[ShopTag] = string.Join("\n", names);
                    b.Tags[HoursTag] = string.Join("\n", hours);
                    b.Tags[BrandTag] = string.Join("\n", brands);
                    n++;
                    break;
                }
            }
            foreach (var s in stations)   // after the shops: a shop mapped in the building keeps its own sign
            {
                var b = StationShop(s, f.Buildings);
                if (b == null || b.Tags != null && b.Tags.ContainsKey(ShopTag)) continue;
                b.Tags = b.Tags == null ? new Dictionary<string, string>() : new Dictionary<string, string>(b.Tags);
                b.Tags[ShopTag] = s.SignText; b.Tags[HoursTag] = (s.Hours ?? "").Replace('\n', ' '); b.Tags[BrandTag] = (s.Brand ?? "").Replace('\n', ' ');
                n++;
            }
            return n;
        }

        /// <summary>A station's shop: this far (m) from its point when only the register says what it is.</summary>
        public const double StationShopM = 45;
        /// <summary>
        /// The shop building of a petrol station: the one its point (its outline's middle) lies in, else the nearest within <see cref="StationShopM"/>
        /// that Matrikkelen calls a petrol station (building type 323). Never a roof on posts, and never a guess: null when neither.
        /// </summary>
        public static Building StationShop(ShopPlace s, List<Building> buildings)
        {
            Building best = null; double bestD = StationShopM;
            foreach (var b in buildings)
            {
                if (b.Polygon.Count < 3) continue;
                if (b.Tags != null && b.Tags.TryGetValue("building", out var kind) && kind == "roof") continue;
                double x0 = double.MaxValue, y0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue;
                foreach (var p in b.Polygon) { if (p.E < x0) x0 = p.E; if (p.E > x1) x1 = p.E; if (p.N < y0) y0 = p.N; if (p.N > y1) y1 = p.N; }
                double dx = System.Math.Max(0, System.Math.Max(x0 - s.Pos.E, s.Pos.E - x1)), dy = System.Math.Max(0, System.Math.Max(y0 - s.Pos.N, s.Pos.N - y1));
                double d = System.Math.Sqrt(dx * dx + dy * dy);
                if (d == 0 && Inside(b.Polygon, s.Pos)) return b;
                if (d < bestD && b.Tags != null && b.Tags.TryGetValue(BundleSource.TypeTag, out var type) && type.StartsWith("323 ")) { best = b; bestD = d; }
            }
            return best;
        }
    }
}
