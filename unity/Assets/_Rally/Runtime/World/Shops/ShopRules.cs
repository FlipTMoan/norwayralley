using System;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.World
{
    /// <summary>
    /// Where a petrol station's parts stand and what the signs show (tasks/plan_20261221_shops_fuel.md). Pure rules for
    /// <see cref="ShopLayer"/> and the tests: nothing solid on a road or its shoulder (<see cref="SightRules.ClearOfRoads"/>), nothing in a
    /// house, a mapped canopy used and never a second one, one station per <see cref="SameStationM"/>.
    /// </summary>
    public static class ShopRules
    {
        /// <summary>A generated canopy's length along the road, depth across it, clear height and slab (fascia) thickness (m).</summary>
        public const float CanopyLength = 14f, CanopyDepth = 9f, CanopyClear = 4.6f, CanopySlab = 0.9f;
        /// <summary>The canopy stands this far (m) beyond the road's shoulder edge.</summary>
        public const float CanopyGap = 3f;
        /// <summary>A mapped canopy (<c>building=roof</c>) whose middle is this near a station (or inside its outline) is the station's.</summary>
        public const double MappedCanopyM = 45;
        /// <summary>Stations nearer than this are one (a node and an area of the same station).</summary>
        public const double SameStationM = 40;
        /// <summary>The nearest road is looked for this far from a station (m); none: no station drawn.</summary>
        public const double StationRoadM = 90;
        /// <summary>The price pylon's foot: this far (m) beyond the shoulder edge; its size (width, depth, height).</summary>
        public const float PylonGap = 1.5f;
        public static readonly float3 PylonSize = new float3(1.6f, 0.35f, 5.2f);
        /// <summary>A pump island: length, width, kerb height; a dispenser: width, depth, height.</summary>
        public const float IslandLength = 6f, IslandWidth = 1.2f, IslandKerb = 0.15f;
        public static readonly float3 PumpSize = new float3(0.6f, 0.9f, 1.9f);
        /// <summary>Clearance (m) of a solid's footprint from a road's shoulder edge, and from a house.</summary>
        public const float SolidClear = 0.5f, HouseClear = 0.5f;
        /// <summary>A shop sign plate: its height (m), the text's cap height on it, and the face's scale (design mm per real mm).</summary>
        public const float SignHeight = 0.7f, SignCap = 0.36f, FaceScale = 0.25f;
        /// <summary>The longest sign plate (m) and the share of the wall it may take.</summary>
        public const float SignMaxLength = 9f, SignWallShare = 0.85f;

        /// <summary>Desktop radius (m) of the drawn shops and stations; phones and NEAR use <see cref="ShopLayer.RadiusScale"/> 0.5.</summary>
        public const float NearRadius = 600f;
        /// <summary>The most shop signs drawn on one tile (desktop; central Oslo has ~420), nearest the camera first (built again 300 m on); scaled with <see cref="ShopLayer.RadiusScale"/>.</summary>
        public const int MaxSignsPerTile = 250;

        /// <summary>The most signs a tile draws at a radius scale (1 desktop, 0.5 phones / NEAR): fewer on smaller budgets, never under 40.</summary>
        public static int SignBudget(float radiusScale) => Mathf.Clamp(Mathf.RoundToInt(MaxSignsPerTile * radiusScale * radiusScale * 1.5f), 40, MaxSignsPerTile);

        /// <summary>A canopy over the forecourt: its middle (EPSG:25833), the unit axis along its length, half length and half depth, the
        /// underside's height and whether it was mapped (drawn by Buildings.Canopy) or is generated here.</summary>
        public struct Canopy
        {
            public Utm33 Centre;
            public double2 Axis;
            public float HalfLength, HalfDepth;
            public bool Mapped;
            /// <summary>The mapped roof (null: generated).</summary>
            public Building Roof;
        }

        /// <summary>The stations to draw: one per <see cref="SameStationM"/> (an outline before a point, then by id).</summary>
        public static List<ShopPlace> Stations(List<ShopPlace> all)
        {
            var fuel = new List<ShopPlace>();
            foreach (var s in all) if (s.Kind == ShopKind.Fuel) fuel.Add(s);
            fuel.Sort((a, b) => (a.Outline != null) != (b.Outline != null) ? (a.Outline != null ? -1 : 1) : a.Id.CompareTo(b.Id));
            var keep = new List<ShopPlace>();
            foreach (var s in fuel)
            {
                bool dup = false;
                foreach (var k in keep) if (Dist(k.Pos, s.Pos) < SameStationM) { dup = true; break; }
                if (!dup) keep.Add(s);
            }
            return keep;
        }

        static double Dist(Utm33 a, Utm33 b) => math.distance(new double2(a.E, a.N), new double2(b.E, b.N));

        /// <summary>The station's mapped canopy (<c>building=roof</c> within <see cref="MappedCanopyM"/>, or in its outline): the largest; false when none.</summary>
        public static bool MappedCanopy(ShopPlace s, List<Building> buildings, out Canopy c)
        {
            c = default;
            double bestArea = 0;
            if (buildings == null) return false;
            foreach (var b in buildings)
            {
                if (!Buildings.IsCanopy(b.Tags) || b.Polygon == null || b.Polygon.Count < 3) continue;
                double cx = 0, cy = 0;
                foreach (var p in b.Polygon) { cx += p.E; cy += p.N; }
                var mid = new Utm33(cx / b.Polygon.Count, cy / b.Polygon.Count);
                bool mine = Dist(mid, s.Pos) <= MappedCanopyM || (s.Outline != null && !s.OutlineIsBuilding && ShopParse.Inside(s.Outline, mid));
                if (!mine) continue;
                // the axis along the longest edge; extents by projection
                int n = b.Polygon.Count; double2 axis = new double2(1, 0); double longest = 0;
                for (int i = 0; i < n; i++)
                {
                    var p = b.Polygon[i]; var q = b.Polygon[(i + 1) % n];
                    var e = new double2(q.E - p.E, q.N - p.N); double l = math.length(e);
                    if (l > longest) { longest = l; axis = e / l; }
                }
                var side = new double2(-axis.y, axis.x);
                double u0 = double.MaxValue, u1 = double.MinValue, v0 = double.MaxValue, v1 = double.MinValue;
                foreach (var p in b.Polygon)
                {
                    var d = new double2(p.E - mid.E, p.N - mid.N);
                    double u = math.dot(d, axis), v = math.dot(d, side);
                    u0 = math.min(u0, u); u1 = math.max(u1, u); v0 = math.min(v0, v); v1 = math.max(v1, v);
                }
                double area = (u1 - u0) * (v1 - v0);
                if (area <= bestArea || area < 20) continue;
                bestArea = area;
                var centre = new Utm33(mid.E + axis.x * (u0 + u1) / 2 + side.x * (v0 + v1) / 2, mid.N + axis.y * (u0 + u1) / 2 + side.y * (v0 + v1) / 2);
                c = new Canopy { Centre = centre, Axis = axis, HalfLength = (float)(u1 - u0) / 2, HalfDepth = (float)(v1 - v0) / 2, Mapped = true, Roof = b };
            }
            return bestArea > 0;
        }

        /// <summary>A mapped roof further (m) from the station's point than this, and not in its outline, has no edge in the chain's colours: it may be somebody else's.</summary>
        public const float RoofEdgeM = 30f;
        /// <summary>
        /// The mapped roof is the station's own, so it wears the chain's edge (owner 2026-12-27): within <see cref="RoofEdgeM"/> of its point or in its outline, and not
        /// mapped as something else (a bus shelter, a car wash). Of 2,286 stations 853 have a mapped roof near, 845 of them their own.
        /// </summary>
        public static bool OwnRoof(ShopPlace s, Building roof)
        {
            if (roof.Tags != null && roof.Tags.TryGetValue("amenity", out var a) && a != "fuel") return false;
            var ring = new float2[roof.Polygon.Count];
            for (int i = 0; i < ring.Length; i++) ring[i] = new float2((float)(roof.Polygon[i].E - s.Pos.E), (float)(roof.Polygon[i].N - s.Pos.N));
            if (SignCanvas.PolygonDistance(ring, float2.zero) <= RoofEdgeM) return true;
            return s.Outline != null && !s.OutlineIsBuilding && ShopParse.Inside(s.Outline, roof.Polygon[0]);
        }

        /// <summary>Points of a canopy's footprint grown by <paramref name="grow"/>: corners, edge middles and the middle.</summary>
        public static IEnumerable<Utm33> Footprint(Canopy c, float grow)
        {
            var side = new double2(-c.Axis.y, c.Axis.x);
            for (int i = -1; i <= 1; i++)
                for (int j = -1; j <= 1; j++)
                {
                    var d = c.Axis * i * (c.HalfLength + grow) + side * j * (c.HalfDepth + grow);
                    yield return new Utm33(c.Centre.E + d.x, c.Centre.N + d.y);
                }
        }

        /// <summary>A canopy may stand there: its footprint clear of every road's shoulder and of every house.</summary>
        public static bool CanopyFits(Canopy c, IRoadQuery roads, List<FootprintBox> houses)
        {
            foreach (var p in Footprint(c, 0)) if (!SightRules.ClearOfRoads(roads, p, 0.3f)) return false;
            foreach (var p in Footprint(c, HouseClear)) if (!SightRules.ClearOfHouses(houses, p, 0)) return false;
            return true;
        }

        /// <summary>
        /// A generated canopy for a station without a mapped one: along the nearest road, <see cref="CanopyGap"/> m beyond its shoulder on
        /// the station's side (a forecourt outline: in its middle when that fits), slid up to 30 m along the road to find room; false when
        /// nowhere fits (not drawn).
        /// </summary>
        public static bool GeneratedCanopy(ShopPlace s, IRoadQuery roads, List<FootprintBox> houses, out Canopy c)
        {
            c = default;
            if (roads == null || !roads.Nearest(s.Pos, StationRoadM, out var hit)) return false;
            var t = math.normalize(hit.Tangent);
            if (s.Outline != null && !s.OutlineIsBuilding)
            {
                c = new Canopy { Centre = s.Pos, Axis = t, HalfLength = CanopyLength / 2, HalfDepth = CanopyDepth / 2 };
                if (CanopyFits(c, roads, houses)) return true;
            }
            int side = SightRules.SideOf(s.Pos, hit, 0);
            if (side == 0) side = SightRules.HashSide(s.Id);
            var left = new double2(-t.y, t.x);
            float edge = hit.Half + RoadConstants.ShoulderOf(hit.Half);
            foreach (double slide in new[] { 0.0, 15, -15, 30, -30 })
            {
                var p = hit.Point + t * slide + left * side * (edge + CanopyGap + CanopyDepth / 2);
                c = new Canopy { Centre = new Utm33(p.x, p.y), Axis = t, HalfLength = CanopyLength / 2, HalfDepth = CanopyDepth / 2 };
                if (CanopyFits(c, roads, houses)) return true;
            }
            return false;
        }

        /// <summary>
        /// The pump islands under a canopy (their middles) and the axis they run along: two across its depth when it is deep enough, else one,
        /// each as near its preferred place (0.45 of the half depth out) as a spot clear of the roads (a service way through the forecourt)
        /// and houses allows, 3.5 m apart at least; across the canopy instead when nothing fits along it. Empty when nothing fits.
        /// </summary>
        public static List<Utm33> Islands(Canopy c, IRoadQuery roads, List<FootprintBox> houses, out double2 axis)
        {
            axis = c.Axis;
            var list = IslandsAlong(c, roads, houses);
            if (list.Count > 0) return list;
            var r = c; r.Axis = new double2(-c.Axis.y, c.Axis.x); r.HalfLength = c.HalfDepth; r.HalfDepth = c.HalfLength;
            list = IslandsAlong(r, roads, houses);
            if (list.Count > 0) axis = r.Axis;
            return list;
        }

        static List<Utm33> IslandsAlong(Canopy c, IRoadQuery roads, List<FootprintBox> houses)
        {
            var list = new List<Utm33>();
            var side = new double2(-c.Axis.y, c.Axis.x);
            float len = math.min(IslandLength, c.HalfLength * 2 - 1f) / 2;
            if (len < 1.5f) return list;
            var mid0 = new double2(c.Centre.E, c.Centre.N);
            bool Clear(float o)
            {
                var m = mid0 + side * o;
                for (int k = -2; k <= 2; k++)
                {
                    var q = m + c.Axis * (k * 0.5f * len);
                    var u = new Utm33(q.x, q.y);
                    if (!SightRules.ClearOfRoads(roads, u, SolidClear + IslandWidth / 2) || !SightRules.ClearOfHouses(houses, u, IslandWidth / 2 + 0.2f)) return false;
                }
                return true;
            }
            var ok = new List<float>();
            float lim = math.max(0f, c.HalfDepth - IslandWidth / 2 - 0.3f);
            for (float o = -lim; o <= lim + 1e-3f; o += 0.5f) if (Clear(o)) ok.Add(o);
            var want = c.HalfDepth >= 3.5f ? new[] { -c.HalfDepth * 0.45f, c.HalfDepth * 0.45f } : new[] { 0f };
            var chosen = new List<float>();
            foreach (var w in want)
            {
                float best = float.NaN;
                foreach (var o in ok)
                {
                    bool apart = true;
                    foreach (var x in chosen) if (math.abs(x - o) < 3.5f) apart = false;
                    if (apart && (float.IsNaN(best) || math.abs(o - w) < math.abs(best - w))) best = o;
                }
                if (float.IsNaN(best)) continue;
                chosen.Add(best);
                var m = mid0 + side * best;
                list.Add(new Utm33(m.x, m.y));
            }
            return list;
        }

        /// <summary>The houses without the ones whose middle lies under the canopy (a mapped canopy is drawn as a house box of its own).</summary>
        public static List<FootprintBox> Without(List<FootprintBox> houses, Canopy c)
        {
            var list = new List<FootprintBox>(houses.Count);
            foreach (var b in houses) if (!InCanopy(c, new Utm33(b.Centre.x, b.Centre.y), 0.5f)) list.Add(b);
            return list;
        }

        /// <summary>Is <paramref name="p"/> within the canopy's footprint grown by <paramref name="grow"/> m?</summary>
        public static bool InCanopy(Canopy c, Utm33 p, float grow)
        {
            if (c.HalfLength <= 0) return false;
            var d = new double2(p.E - c.Centre.E, p.N - c.Centre.N);
            var side = new double2(-c.Axis.y, c.Axis.x);
            return math.abs(math.dot(d, c.Axis)) < c.HalfLength + grow && math.abs(math.dot(d, side)) < c.HalfDepth + grow;
        }

        /// <summary>
        /// The price pylon by the road at the station's nearest point (or past either end of its canopy, never under it), beyond the shoulder on
        /// the station's side, its board across the road so it faces the traffic both ways (<paramref name="along"/>: the road's direction);
        /// false when no spot is clear of roads, houses and the canopy.
        /// </summary>
        public static bool Pylon(ShopPlace s, IRoadQuery roads, List<FootprintBox> houses, Canopy canopy, out Utm33 foot, out double2 along)
        {
            foot = default; along = default;
            if (roads == null || !roads.Nearest(s.Pos, StationRoadM, out var hit)) return false;
            int side = SightRules.SideOf(s.Pos, hit, 0);
            if (side == 0) side = SightRules.HashSide(s.Id);
            along = math.normalize(hit.Tangent);
            var left = new double2(-along.y, along.x);
            float r = PylonSize.x / 2 + 0.1f;
            double slide = canopy.HalfLength > 0 ? canopy.HalfLength + 4 : 0;
            foreach (var sl in new[] { 0.0, slide, -slide })
            {
                var h = hit; h.Point = hit.Point + along * sl;
                var spot = SightRules.At(h, PylonGap + PylonSize.x / 2, side);
                var f = spot.Pos;
                bool ok = !InCanopy(canopy, f, 1f) && SightRules.ClearOfHouses(houses, f, r);
                foreach (var k in new[] { -1f, 1f })
                {
                    var q = new Utm33(f.E + left.x * k * r, f.N + left.y * k * r);
                    if (!SightRules.ClearOfRoads(roads, q, 0.3f)) ok = false;
                }
                if (ok) { foot = f; return true; }
            }
            return false;
        }

        /// <summary>A charger pillar's spot is clear of roads and houses.</summary>
        public static bool ChargerFits(Utm33 p, IRoadQuery roads, List<FootprintBox> houses) => SightRules.ClearOfRoads(roads, p, SolidClear) && SightRules.ClearOfHouses(houses, p, 0.3f);

        /// <summary>The sign plate's length (m) for a text: the text at <see cref="SignCap"/> plus margins, capped by the wall and <see cref="SignMaxLength"/>.</summary>
        public static float SignLength(string text, float wall) => math.min(math.min(SignWidth(text), SignMaxLength), wall * SignWallShare);

        static float SignWidth(string text)
        {
            float w = SignCanvas.TextWidth(text, SignCap * 1000f) / 1000f + SignHeight * 0.9f;
            return w > SignHeight * 0.9f ? w : math.max(1.5f, text.Length * SignCap * 0.62f + SignHeight);   // no font (tests): an estimate
        }

        /// <summary>The letters are not squeezed under this share of their width while the chain's name alone would do.</summary>
        public const float SignSqueeze = 0.8f;
        /// <summary>What the sign says on this wall: the shop's name, or its chain's when the name is too long for the wall ("Esso Express Tigerplassen" on 3.4 m: "Esso").</summary>
        public static string SignText(string name, string brand, float wall)
        {
            string chain = string.IsNullOrWhiteSpace(brand) ? null : brand.Split(';')[0].Trim();
            return chain != null && chain.Length < name.Length && SignLength(name, wall) < SignSqueeze * SignWidth(name) ? chain : name;
        }

        /// <summary>The fuels on a pylon (owner 2026-12-21: types only, no prices): from the tags, 95 and diesel when none is mapped; EL when a
        /// charger stands at the station.</summary>
        public static List<string> FuelTypes(ShopPlace s, bool charging)
        {
            var rows = new List<string>();
            bool any = s.Petrol95 || s.Diesel || s.Hvo;
            if (s.Petrol95 || !any) rows.Add("95");
            if (s.Diesel || !any) rows.Add("DIESEL");
            if (s.Hvo) rows.Add("HVO100");
            if (charging) rows.Add("EL");
            return rows;
        }

        /// <summary>The generated forecourt: asphalt this far beyond the canopy (m), in cells of <see cref="ApronCell"/> m, from the road's edge.</summary>
        public const float ApronMargin = 3f, ApronCell = 2f;
        /// <summary>The generated station shop (a kiosk behind the canopy, only where no house stands near the station): length, height, depth (m).</summary>
        public static readonly float3 KioskSize = new float3(10f, 3.6f, 7f);
        /// <summary>No generated kiosk when a house stands this near the station (its shop is mapped).</summary>
        public const float KioskHouseM = 30f;

        /// <summary>The kiosk behind a generated canopy (away from the road), clear of roads and houses; false when it does not fit or a house stands near.</summary>
        public static bool Kiosk(Canopy c, RoadHit hit, IRoadQuery roads, List<FootprintBox> houses, out Canopy k)
        {
            k = default;
            foreach (var b in houses)
                if (math.distance(new double2(b.Centre.x, b.Centre.y), new double2(c.Centre.E, c.Centre.N)) < KioskHouseM) return false;
            var away = math.normalizesafe(new double2(c.Centre.E - hit.Point.x, c.Centre.N - hit.Point.y));
            var side = new double2(-c.Axis.y, c.Axis.x);
            double depth = math.abs(math.dot(away, side)) > 0.5 ? c.HalfDepth : c.HalfLength;
            var p = new double2(c.Centre.E, c.Centre.N) + away * (depth + ApronMargin + KioskSize.z / 2);
            var t = math.normalizesafe(hit.Tangent);
            k = new Canopy { Centre = new Utm33(p.x, p.y), Axis = t, HalfLength = KioskSize.x / 2, HalfDepth = KioskSize.z / 2 };
            foreach (var q in Footprint(k, 0)) if (!SightRules.ClearOfRoads(roads, q, SolidClear)) return false;
            foreach (var q in Footprint(k, HouseClear)) if (!SightRules.ClearOfHouses(houses, q, 0)) return false;
            return true;
        }

        // ---- faces (the road signs' atlas, SignAtlas): a known chain's name in its own colours (ShopBrands), else a neutral plate; no logos

        public static readonly Color Plate = new Color(0.10f, 0.11f, 0.12f), Letters = new Color(0.97f, 0.97f, 0.95f), Band = new Color(0.93f, 0.94f, 0.94f), Stripe = new Color(0.30f, 0.33f, 0.36f);

        /// <summary>A shop's name plate: the chain's colours (<paramref name="brand"/>, null: white letters on a dark plate), <paramref name="length"/> × <see cref="SignHeight"/> m, painted at
        /// <see cref="FaceScale"/> (a 0.7 m plate is ~56 px tall in the atlas).</summary>
        public static SignDesign ShopSign(string text, float length, ShopBrand brand = null)
        {
            float w = length * 1000f * FaceScale, h = SignHeight * 1000f * FaceScale;
            return new SignDesign
            {
                Key = "shop:" + text + (brand != null ? "|" + brand.Key : ""), Shape = PlateShape.Rect, WidthMm = Mathf.Round(w / 10f) * 10f, HeightMm = h,
                Paint = c =>
                {
                    c.Fill(brand?.Plate ?? Plate);
                    float foot = brand?.Accent != null ? h * 0.12f : 0f;
                    if (foot > 0f) c.Rect(0, h - foot, c.WidthMm, foot, 0, brand.Accent.Value);
                    c.Text(text, c.WidthMm / 2, (c.HeightMm - foot) / 2, SignCap * 1000f * FaceScale, brand?.Letters ?? Letters, true, c.WidthMm - h * 0.6f);
                },
            };
        }

        /// <summary>The pylon's face (both sides): the station's name on top, the fuel types under it (no prices).</summary>
        public static SignDesign PylonFace(ShopPlace s, bool charging)
        {
            string name = s.SignText ?? "";
            var brand = ShopBrands.Of(s.Brand, s.Name);
            var rows = FuelTypes(s, charging);
            float w = PylonSize.x * 1000f * FaceScale, h = (PylonSize.z - 0.6f) * 1000f * FaceScale;
            return new SignDesign
            {
                Key = "fuel:" + name + ":" + string.Join(",", rows) + (brand != null ? "|" + brand.Key : ""), Shape = PlateShape.Rect, WidthMm = w, HeightMm = h,
                Paint = c =>
                {
                    c.Fill(Plate);
                    float band = h * 0.28f;
                    c.Rect(w * 0.06f, w * 0.06f, w * 0.88f, band, 6f, brand?.Plate ?? Band);
                    if (brand?.Accent != null) c.Rect(w * 0.06f, w * 0.06f + band * 0.86f, w * 0.88f, band * 0.14f, 0, brand.Accent.Value);
                    if (name.Length > 0) c.Text(name, w / 2, w * 0.06f + band / 2, band * 0.32f, brand?.Letters ?? Plate, true, w * 0.8f);
                    float y = w * 0.06f + band + h * 0.05f, row = (h - y - w * 0.06f) / math.max(3, rows.Count);
                    foreach (var label in rows)
                    {
                        c.Text(label, w / 2, y + row / 2, row * 0.4f, label == "EL" ? new Color(0.45f, 0.9f, 0.55f) : Letters, true, w * 0.84f);
                        y += row;
                    }
                },
            };
        }

        /// <summary>The canopy's lit band, stretched along every side: the chain's colour with its accent (or letters') stripe, else white with a thin grey one.</summary>
        public static SignDesign CanopyBand(ShopBrand brand = null) => new SignDesign
        {
            Key = "fuel:band" + (brand != null ? "|" + brand.Key : ""), Shape = PlateShape.Rect, WidthMm = 400f, HeightMm = 90f,
            Paint = c => { c.Fill(brand?.Plate ?? Band); c.Rect(0, 62f, 400f, brand != null ? 18f : 10f, 0, brand != null ? brand.Accent ?? brand.Letters : Stripe); },
        };
    }
}
