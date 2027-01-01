using System;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.World
{
    /// <summary>A building's solid footprint for the car (buildings.js boxes): oriented box in EPSG:25833.</summary>
    public struct FootprintBox
    {
        public double2 Centre;
        public float Yaw, HalfLength, HalfWidth, Height;
    }

    /// <summary>One tile's houses: the combined mesh (vertex colours), the collision boxes and the pads to flatten in the carve.</summary>
    public sealed class BuildingSet
    {
        public Mesh Mesh;
        /// <summary>The faces' parameters for <see cref="Mesh"/> (Rally/House).</summary>
        public HouseFaces Faces;
        /// <summary>
        /// The MeshColliders' meshes, one per <see cref="Buildings.ColliderCellM"/> square of the tile: positions and triangles of the
        /// houses within <see cref="Buildings.ColliderNearRoadM"/> of a road (every house when no roads were given). The others stay solid
        /// through <see cref="Footprints.PushOutOfSet"/>. A town tile's collider as one mesh took 50–80 ms to bake in one frame
        /// (plan_20261209_houses_trees H1), so it is added a few squares a frame (<see cref="Buildings.AddColliderSteps"/>).
        /// </summary>
        public readonly List<Mesh> ColliderMeshes = new List<Mesh>();
        public readonly List<FootprintBox> Boxes = new List<FootprintBox>();
        /// <summary>Each house's footprint ring (counter-clockwise, metres from its box centre), same order as <see cref="Boxes"/>.</summary>
        public readonly List<float2[]> Rings = new List<float2[]>();
        public readonly List<CarveSegment> Pads = new List<CarveSegment>();
        /// <summary>Each house's plinth foot: the height its walls start from (NaN for canopies, stave churches, landmarks), same order as <see cref="Boxes"/>.</summary>
        public readonly List<float> Plinths = new List<float>();
        /// <summary>Each house's ground level (the walls' storeys start there; NaN where <see cref="Plinths"/> is), same order as <see cref="Boxes"/>.</summary>
        public readonly List<float> Floors = new List<float>();
        /// <summary>Each house's style (<see cref="HouseStyles.For"/>), same order as <see cref="Boxes"/>.</summary>
        public readonly List<HouseStyle> Styles = new List<HouseStyle>();
        /// <summary>The lit garden spruces of the Christmas season (<see cref="ChristmasDecor.PlaceSpruces"/>) and their mesh.</summary>
        public readonly List<ChristmasDecor.Spruce> Spruces = new List<ChristmasDecor.Spruce>();
        public Mesh SpruceMesh;
        /// <summary>The flagpoles (<see cref="Flagpoles.Place"/>), their mesh and collider, and how many houses wanted one.</summary>
        public readonly List<Flagpoles.Pole> Poles = new List<Flagpoles.Pole>();
        public Mesh PoleMesh, PoleCollider;
        public int PolesWanted;
        public int Count;
        /// <summary>Footprints left out because a wall stands on a drivable road's carriageway or shoulder (<see cref="Buildings.OnRoadBand"/>).</summary>
        public int OnRoadDropped;
        /// <summary>The tile's stave churches (<see cref="Buildings.StaveChurchMeshes"/>): drawn with their own LODs, not in <see cref="Mesh"/>.</summary>
        public readonly List<StaveChurchPiece> StaveChurches = new List<StaveChurchPiece>();
        /// <summary>The tile's landmarks (<see cref="Buildings.LandmarkMeshes"/>, plan_20261214_landmarks): their own LODs, not in <see cref="Mesh"/>.</summary>
        public readonly List<StaveChurchPiece> Landmarks = new List<StaveChurchPiece>();

        /// <summary>The name signs of the mapped shops on this tile's shopfronts (<see cref="Buildings.AddShopSign"/>; World/Shops draws them).</summary>
        public readonly List<ShopFrontSign> ShopSigns = new List<ShopFrontSign>();

        /// <summary>The meshes made in code (not freed with their GameObject).</summary>
        public void DestroyMeshes()
        {
            foreach (var m in ColliderMeshes) RallyObjects.Destroy(m);
            ColliderMeshes.Clear();
            if (Mesh != null) RallyObjects.Destroy(Mesh);
            Mesh = null;
            Faces?.Destroy(); Faces = null;
            if (SpruceMesh != null) RallyObjects.Destroy(SpruceMesh);
            SpruceMesh = null;
            if (PoleMesh != null) RallyObjects.Destroy(PoleMesh);
            if (PoleCollider != null) RallyObjects.Destroy(PoleCollider);
            PoleMesh = PoleCollider = null;
            foreach (var sc in StaveChurches)
            {
                sc.DestroyFaces();
                for (int i = 0; i < sc.Lods.Length; i++) { if (sc.Lods[i] != null) RallyObjects.Destroy(sc.Lods[i]); sc.Lods[i] = null; }
            }
            StaveChurches.Clear();
            foreach (var lm in Landmarks)
            {
                lm.DestroyFaces();
                for (int i = 0; i < lm.Lods.Length; i++) { if (lm.Lods[i] != null) RallyObjects.Destroy(lm.Lods[i]); lm.Lods[i] = null; }
            }
            Landmarks.Clear();
        }
    }

    /// <summary>
    /// Houses from OSM footprints (port of buildings.js, but extruding the real polygon instead of its
    /// oriented rectangle): walls up from a foundation sunk into the slope, a gabled roof whose ridge runs
    /// along the longest edge for four-corner footprints (unless the style is flat), a flat roof otherwise; eaves from
    /// `height` / `building:levels` else the style's storeys; walls, roofs and pitch from <see cref="HouseStyles"/>
    /// (present-day Norwegian distributions by kind, era and region). Every house also
    /// yields a pad (<see cref="CarveSegment"/> with A == B) that the carve flattens like terrain.js
    /// flattenPad, so houses stand on level ground, and a box for the car.
    /// </summary>
    public static partial class Buildings
    {
        /// <summary>
        /// Houses per coarse tile past which only those within <see cref="KeepNearRoadM"/> of a road are added. It was 220
        /// (buildings.js MAX_PER_CHUNK), kept by OSM id: towns showed 7–12 % of their houses, scattered at random. The densest
        /// tiles measured hold 3 128 (Bergen Fana) and 2 584 (Lillehammer) buildings (plan_20261209_houses_trees H1).
        /// </summary>
        public const int MaxPerTile = 3500;
        /// <summary>Past <see cref="MaxPerTile"/> the houses this near a road are still added (they are what the driver sees).</summary>
        public const float KeepNearRoadM = 150f;
        /// <summary>Houses this near a road go into the tile's MeshColliders (<see cref="BuildingSet.ColliderMeshes"/>).</summary>
        public const float ColliderNearRoadM = 60f;
        /// <summary>The side of a collider square (<see cref="BuildingSet.ColliderMeshes"/>): 16 a tile, a few ms each in a town.</summary>
        public const float ColliderCellM = 512f;

        static readonly HashSet<string> ChurchTags = new HashSet<string> { "church", "chapel", "cathedral" };
        static readonly HashSet<string> BarnTags = new HashSet<string> { "barn", "farm_auxiliary", "cowshed", "stable", "sty", "agricultural", "silo", "greenhouse" };
        static readonly HashSet<string> ShedTags = new HashSet<string> { "garage", "garages", "shed", "roof", "carport", "hut", "service", "outbuilding", "storage_tank", "transformer_tower" };
        static readonly HashSet<string> CabinTags = new HashSet<string> { "cabin", "bungalow" };
        static readonly HashSet<string> BlockTags = new HashSet<string> { "apartments", "dormitory", "hotel", "hospital", "school", "university", "college", "civic", "public", "office" };
        static readonly HashSet<string> BigTags = new HashSet<string> { "industrial", "warehouse", "commercial", "retail", "supermarket", "factory", "hangar", "manufacture", "sports_hall", "kindergarten" };
        static readonly HashSet<string> HouseTags = new HashSet<string> { "house", "detached", "residential", "semidetached_house", "terrace", "farm", "static_caravan" };

        /// <summary>buildings.js familyFor.</summary>
        public static string FamilyFor(Dictionary<string, string> tags, float length, float width)
        {
            string b = tags != null && tags.TryGetValue("building", out var bv) ? bv.ToLowerInvariant() : "yes";
            float area = length * width;
            if (ChurchTags.Contains(b) || (tags != null && tags.TryGetValue("amenity", out var am) && am == "place_of_worship")) return "church";
            if (BarnTags.Contains(b)) return "barn";
            if (ShedTags.Contains(b)) return "shed";
            if (b == "boathouse") return "boathouse";
            if (CabinTags.Contains(b)) return "cabin";
            if (BlockTags.Contains(b)) return "block";
            if (BigTags.Contains(b)) return "big";
            if (HouseTags.Contains(b)) return area > 320 ? "block" : "house";
            if (area < 40) return "shed";
            if (area > 600) return "big";
            if (area > 260) return "barn";
            return "house";
        }

        /// <summary>Editor surveys (PreviewShots -previewWindows): when set, every wall face's eaves, ceiling (the eaves, or a gable's apex) and storey height.</summary>
        public static List<(float eaves, float top, float storey)> WindowFaces;

        /// <summary>buildings.js heightFor: the eaves from OSM `height` (× 0.8, OSM heights include the roof) or `building:levels` (× 2.9 m), 40 m cap; false when neither is tagged.</summary>
        static bool TaggedEaves(Dictionary<string, string> tags, out float eaves)
        {
            eaves = 0;
            if (tags == null) return false;
            if (tags.TryGetValue("height", out var hs) && TryParse(hs, out var h) && h > 1.5f) { eaves = math.min(h * 0.8f, 40f); return true; }
            if (tags.TryGetValue("building:levels", out var ls) && TryParse(ls, out var l) && l > 0) { eaves = math.min(l * 2.9f, 40f); return true; }
            return false;
        }

        static bool TryParse(string s, out float v)
        {
            // "12 m", "3.5" — take the leading number.
            int end = 0;
            while (end < s.Length && (char.IsDigit(s[end]) || s[end] == '.' || s[end] == '-')) end++;
            return float.TryParse(s.Substring(0, end), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v);
        }

        /// <summary>
        /// The mesh's vertex, 24 B: the normal as SNorm8 and UV0 (metres on the face, ≤ 90 m: 6 cm steps at worst) as half2; what is the
        /// same over a face is in a table (<see cref="HouseFaces"/>), its row's number in the normal's and the colour's fourth bytes.
        /// A town tile holds up to ~180 000 house vertices (plan_20261209_houses_trees H1).
        /// </summary>
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        struct Vertex { public float3 Pos; public uint Normal; public Color32 Color; public half2 Uv; }

        static uint Snorm8(float3 n)
        {
            uint C(float v) => (uint)((int)math.round(math.clamp(v, -1f, 1f) * 127f) & 0xff);
            return C(n.x) | C(n.y) << 8 | C(n.z) << 16;
        }

        sealed class Builder
        {
            public readonly ChunkList<Vertex> Verts = new ChunkList<Vertex>();
            public readonly ChunkList<int> Idx = new ChunkList<int>();
            /// <summary>Rally/House's per-face parameters (UV1, UV2; see House.shader) for the next faces.</summary>
            public float4 P1; public half4 P2;
            /// <summary>The table of <see cref="P1"/> and <see cref="P2"/> (<see cref="HouseFaces"/>), two texels a row.</summary>
            public readonly ChunkList<float4> Rows = new ChunkList<float4>();
            /// <summary>The row of the parameters set now: one of the last few (a house's opposite walls are alike), or a new one.</summary>
            int Row()
            {
                float4 p2 = P2; int n = Rows.Count / 2;
                for (int r = n - 1; r >= math.max(0, n - 12); r--) if (math.all(Rows[2 * r] == P1) && math.all(Rows[2 * r + 1] == p2)) return r;
                if (n == HouseFaces.Most) return n - 1;   // more than any tile has (MaxPerTile houses have some 20 000)
                Rows.Add(P1); Rows.Add(p2);
                return n;
            }
            /// <summary>
            /// Vertices drawn somewhere else than the collider has them: the roof corners moved out to the overhang keep their wall-line
            /// position in <see cref="ColliderOf"/> (the car's solid stays the footprint). Vertex index and collider position.
            /// </summary>
            public readonly ChunkList<(int v, float3 p)> SolidPos = new ChunkList<(int, float3)>();
            /// <summary>
            /// A flat face from a ring (ear-clipped), winding fixed so the normal points along `wantNormal`; <paramref name="uv"/>
            /// holds each corner's metres on the face (House.shader UV0).
            /// </summary>
            public void Face(List<float3> ring, List<float2> uv, float3 wantNormal, Color32 color, List<float2> scratch2, List<int> scratchTris)
            {
                if (ring.Count < 3) return;
                var n = math.normalize(math.cross(ring[1] - ring[0], ring[2] - ring[0]));
                if (math.any(math.isnan(n))) return;
                if (math.dot(n, wantNormal) < 0) n = -n;
                scratch2.Clear(); scratchTris.Clear();
                // Project onto the face plane for the ear clipper: drop the axis the normal is most along.
                int drop = math.abs(n.y) >= math.max(math.abs(n.x), math.abs(n.z)) ? 1 : math.abs(n.x) >= math.abs(n.z) ? 0 : 2;
                foreach (var p in ring) scratch2.Add(drop == 1 ? p.xz : drop == 0 ? p.yz : p.xy);
                Geometry2D.EarClip(scratch2, scratchTris);
                int b = Verts.Count;
                int row = Row(); uint pn = Snorm8(n) | HouseFaces.Low(row) << 24; color.a = HouseFaces.High(row);
                for (int k = 0; k < ring.Count; k++) Verts.Add(new Vertex { Pos = ring[k], Normal = pn, Color = color, Uv = new half2(uv[k]) });
                for (int t = 0; t < scratchTris.Count; t += 3)
                {
                    int i0 = b + scratchTris[t], i1 = b + scratchTris[t + 1], i2 = b + scratchTris[t + 2];
                    var tn = math.cross(Verts[i1].Pos - Verts[i0].Pos, Verts[i2].Pos - Verts[i0].Pos);
                    // Unity draws a triangle's front where cross(v1 − v0, v2 − v0) points (its built-in quad: {0,2,1}, normal −z), and
                    // the house material culls back faces: wind every triangle so that cross points along n. The old test was
                    // inverted, so every house showed only the insides of its far walls (2026-11-22).
                    if (math.dot(tn, n) > 0) { Idx.Add(i0); Idx.Add(i1); Idx.Add(i2); } else { Idx.Add(i0); Idx.Add(i2); Idx.Add(i1); }
                }
            }
        }

        /// <summary>
        /// The level ground under a house, along the house and a metre wider. As a round one as wide as the house is long it dug pits up to 7 m deep into the hill beside long blocks
        /// (Oslo, 59.93633, 10.71782 and 59.94079, 10.76900; 31 Dec 2026).
        /// </summary>
        public static CarveSegment PadOf(float2 centre, float2 along, float length, float width, float floor)
        {
            float2 to = (length >= width ? along : new float2(-along.y, along.x)) * (math.abs(length - width) / 2);
            return new CarveSegment { A = centre - to, B = centre + to, Ha = floor, Hb = floor, HalfWidth = math.min(length, width) / 2 + 1f, Shoulder = 6f, Flags = CarveSegment.House };
        }

        /// <summary>
        /// Build a tile's houses in tile-local metres. <paramref name="ground"/> samples the natural ground,
        /// <paramref name="slope"/> its gradient; houses within 8 m of a road, in the fjord or on a cliff are skipped (buildings.js).
        /// Each house's colours, storeys and roof pitch come from <see cref="HouseStyles.For"/>, seeded by its OSM id
        /// (plan_20261202_norwegian_houses), so they no longer depend on the order tiles are built in.
        /// </summary>
        public static BuildingSet Build(Features features, TileKey key, Func<Utm33, float> ground, Func<Utm33, float> slope, IRoadQuery roads)
        {
            BuildingSet set = null;
            var steps = BuildSteps(features, key, ground, slope, roads, s => set = s, double.PositiveInfinity);
            while (steps.MoveNext()) { }
            return set;
        }

        /// <summary>
        /// <see cref="Build"/> in steps of about <paramref name="stepMs"/> (the caller yields a frame between MoveNext calls; a house over it
        /// finishes first); <paramref name="done"/> gets the set at the end. A town tile's 3 000 houses took ~100 ms in the editor, one frame.
        /// </summary>
        public static System.Collections.IEnumerator BuildSteps(Features features, TileKey key, Func<Utm33, float> ground, Func<Utm33, float> slope, IRoadQuery roads, Action<BuildingSet> done, double stepMs = StepMs, Action<BuildingSet> begun = null)
        {
            var set = new BuildingSet(); begun?.Invoke(set);
            var points = new List<LandmarkSpec>();
            Landmarks.PointsIn(new double2(key.Origin.E, key.Origin.N), key.SizeM, points);
            if (features == null || (features.Buildings.Count == 0 && points.Count == 0)) { done(set); yield break; }
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var origin = key.Origin;
            var middle = Proj.ToLatLon(origin + new double2(key.SizeM / 2, key.SizeM / 2)); var region = HouseStyles.RegionAt(middle); float treeLine = LandcoverSplat.TreeLine(middle.Lat);
            var b = new Builder();
            var ring = new List<float2>(32); var face = new List<float3>(32); var fuv = new List<float2>(32);
            var parts = new List<RoofPart>(8); var scratchQ = new List<float2>(32); var scratchX = new List<float>(32); var scratchY = new List<float>(16); var scratch2 = new List<float2>(32); var scratchTris = new List<int>(64);
            // The colliders' houses by square: first vertex, end vertex, first index, end index of the body (the overhang's underside
            // and the chimney follow it), and the range of its SolidPos entries.
            int cells = (int)math.ceil(key.SizeM / ColliderCellM);
            var solid = new List<(int4 r, int2 o)>[cells * cells];
            var undersides = new List<int2>(8);
            var tubes = new List<TunnelPiece>(64);
            var spruceHouses = new List<(int, long)>();
            var poleHouses = new List<(int, long, HouseKind)>();
            foreach (var (poly, nearRoad) in InOrder(features.Buildings, key, roads))
            {
                if (set.Count >= MaxPerTile && !nearRoad && Landmarks.For(Landmarks.TypeOf(poly.Tags), poly.Id) == null) continue;   // a landmark is never dropped
                if (watch.Elapsed.TotalMilliseconds > stepMs) { yield return null; watch.Restart(); }
                if (poly.Polygon == null || poly.Polygon.Count < 3) continue;
                if (NatureSites.DrawsHouse(poly.Id)) continue;   // a lookout's own building (World/Nature)
                ring.Clear();
                foreach (var p in poly.Polygon) ring.Add(new float2((float)(p.E - origin.E), (float)(p.N - origin.N)));
                if (math.all(ring[0] == ring[ring.Count - 1])) ring.RemoveAt(ring.Count - 1);
                if (ring.Count < 3) continue;
                if (Geometry2D.SignedArea2(ring) < 0) ring.Reverse();   // counter-clockwise in the E/N plane
                var c = Geometry2D.Centroid(ring);
                if (c.x < 0 || c.x >= key.SizeM || c.y < 0 || c.y >= key.SizeM) continue;   // the tile holding the centroid owns the house
                {
                    // Norway's famous landmarks (plan_20261214_landmarks): their own shape and LODs, before the size clamp and the road,
                    // fjord and cliff skips; the buildings drawn as part of one are not houses.
                    char lt = Landmarks.TypeOf(poly.Tags);
                    if (Landmarks.Hidden(lt, poly.Id)) continue;
                    var lspec = Landmarks.For(lt, poly.Id);
                    if (lspec != null) { AddLandmark(set, lspec, poly, ring, origin, ground, slope, region); continue; }
                }
                if (IsCanopy(poly.Tags)) { AddCanopy(set, poly, ring, origin, ground, roads, region); continue; }   // a roof on posts (Buildings.Canopy)
                // Oriented box: axis along the longest edge (buildings.js orientedRectangle, cheaper).
                int longest = 0; float longestLen = 0;
                for (int i = 0; i < ring.Count; i++) { float l = math.distance(ring[i], ring[(i + 1) % ring.Count]); if (l > longestLen) { longestLen = l; longest = i; } }
                float2 u = math.normalize(ring[(longest + 1) % ring.Count] - ring[longest]), v = new float2(-u.y, u.x);
                float umin = float.MaxValue, umax = float.MinValue, vmin = float.MaxValue, vmax = float.MinValue;
                foreach (var p in ring) { float pu = math.dot(p - c, u), pv = math.dot(p - c, v); umin = math.min(umin, pu); umax = math.max(umax, pu); vmin = math.min(vmin, pv); vmax = math.max(vmax, pv); }
                float length = math.min(umax - umin, 90f), width = math.min(vmax - vmin, 60f);
                if (length < 2f || width < 1.5f) continue;
                var cUtm = origin + (double2)c;
                RoadHit hit = default;
                bool hasHit = roads != null && roads.Nearest(cUtm, 24, out hit);
                // Keep the road clear; over a tube only where it is near the surface or at a portal (InTunnel), not over one deep in the rock.
                if (hasHit && hit.Distance < 8 && (!hit.Tunnel || roads.Nearest(cUtm, 8, RoadLayer.Ground, out _) || roads.Nearest(cUtm, 8, RoadLayer.Deck, out _))) continue;
                if (roads != null && roads.TunnelSegmentCount > 0)
                {
                    tubes.Clear();
                    roads.TunnelSegmentsNear(cUtm, math.max(length, width) + PortalMouthM + 10, tubes);
                    if (InTunnel(ring, origin, ground, tubes)) continue;
                }
                float h = ground(cUtm);
                if (h < 0.8f) continue;                                   // in the fjord
                float s = slope(cUtm);
                if (s > 0.6f) continue;                                   // a cliff, not a plot
                if (StaveChurches.Matches(poly.Tags))
                {
                    // Norway's stave churches (plan_20261214_stave_churches): their own measured shape and LODs; box, ring, pad and
                    // collider as a house.
                    AddStaveChurch(set, poly, ring, origin, h, s, region);
                    continue;
                }
                string family = FamilyFor(poly.Tags, length, width);
                float area = math.abs(Geometry2D.SignedArea2(ring)) * 0.5f;
                float levels = poly.Tags != null && poly.Tags.TryGetValue("building:levels", out var lv) && TryParse(lv, out var lvf) ? lvf : 0;
                var style = HouseStyles.For(poly.Id, poly.Tags, HouseStyles.KindFor(poly.Tags, family, area, levels), region, length, area);
                // Kartverket's surface model (MeasuredRoof, bake_building_heights.py, tag rally:dom where the bundle has layer osmh): trusted
                // heights first, then OSM height, then levels, then the style's guess; a trusted roof sets the shape, pitch and ridge.
                var dom = MeasuredRoof.Of(poly.Tags);
                MeasuredRoof.Restyle(ref style, dom, width / 2);
                HouseStyles.Rural(ref style, poly.Id, poly.Tags, h, treeLine);   // turf and browns in the mountains, red farms with a white main house (2026-12-24)
                Landmarks.Restyle(Landmarks.TypeOf(poly.Tags), poly.Id, ref style);   // tier S landmarks: Bryggen, Stiftsgården … (plan_20261214_landmarks)
                float eaves = dom.Heights ? math.min(dom.Eaves, 200f) : TaggedEaves(poly.Tags, out var tagged) ? tagged : HouseStyles.EavesFor(style);
                bool flat = style.Shape == RoofShape.Flat;
                // The roof (owner 2026-12-03: "most roofs should not be horizontal in Norway, only modern buildings and offices"):
                //  - a footprint that nearly fills its oriented box (OSM outlines carry small notches and bays) is built as that box
                //    with a gable, its gable-end walls rising into the triangles;
                //  - an L, T or other near-orthogonal outline keeps its walls and gets a gable over each rectangle of it
                //    (RoofParts: cross gables, each wing's end running into the main roof);
                //  - only a flat style (modern blocks, offices) or an outline that is neither gets a flat roof.
                parts.Clear();
                bool box = false;
                int ridgeEdge = longest;   // the box's first eave (P0→P1 of its roof part)
                int uEdge = longest;   // the box edge along u, the footprint's long axis (MeasuredRoof.AngleDeg is relative to it)
                if (!flat)
                {
                    if (ring.Count == 4) box = true;
                    else if (umax - umin <= 90f && vmax - vmin <= 60f && area >= 0.85f * (umax - umin) * (vmax - vmin))
                    {
                        ring.Clear();
                        ring.Add(c + u * umin + v * vmin); ring.Add(c + u * umax + v * vmin); ring.Add(c + u * umax + v * vmax); ring.Add(c + u * umin + v * vmax);
                        longest = umax - umin >= vmax - vmin ? 0 : 1;
                        uEdge = 0;
                        box = true;
                    }
                    else RoofParts(ring, c, u, v, area, parts, scratchQ, scratchX, scratchY);
                    if (box)
                    {
                        int k = dom.Roof ? MeasuredRoof.RidgeEdge(ring, uEdge, dom, u) : longest;
                        ridgeEdge = k;
                        parts.Add(new RoofPart { P0 = ring[k], P1 = ring[(k + 1) % 4], P2 = ring[(k + 2) % 4], P3 = ring[(k + 3) % 4] });
                    }
                }
                bool pitched = parts.Count > 0;
                // A measured hip or shed roof on a box is drawn as one (no overhang); otherwise hipped and shed styles stay gables, as before.
                bool hip = box && dom.Roof && style.Shape == RoofShape.Hipped, shed = box && dom.Roof && style.Shape == RoofShape.Skillion;
                int v0 = b.Verts.Count, i0 = b.Idx.Count, o0 = b.SolidPos.Count;
                float over = pitched && !hip && !shed ? HouseStyles.OverhangM(style, poly.Id) : 0f;
                float tanPitch = math.tan(math.radians(style.PitchDeg));
                float RiseOf(in RoofPart q) => math.clamp(math.distance(q.P1, q.P2) * (shed ? 1f : 0.5f) * tanPitch, 0.3f, 8f);
                // The plinth reaches the lowest ground drawn under the walls (owner 2026-12-16: a barn by Nupsveien hung half in the air):
                // the natural ground round the ring and a road's cut or ditch beside it, not one slope read at the centre (that was the
                // carved grid's, flat on a road's band).
                // No house on a road (owner 2026-12-16): a wall on a drivable road's carriageway or shoulder, at grade, drops the house.
                if (OnRoadBand(ring, origin, roads) || RailLines.HousesInTheWay.Contains(poly.Id)) { set.OnRoadDropped++; continue; }
                float low = GroundUnderRing(ring, origin, ground, roads);
                float sink = math.max(0.4f + s * math.max(length, width) * 0.5f, h - low + 0.4f);   // foundations reach the downhill ground
                var wall = Hex(HouseStyles.WallRgb(style));
                var roof = Hex(pitched ? HouseStyles.RoofRgb(style) : HouseStyles.Roofs[HouseStyles.Membrane]);
                float lip = pitched ? 0 : 0.3f;   // flat roofs: a low parapet lip so big buildings read as blocks, not slabs
                float y0 = h - sink, y1 = h + eaves, top = y1 + lip;
                // Rally/House parameters (House.shader): the code, the trim, the eaves over the ground level, the storey height,
                // the window spacing and the door. Gable ends add their rise per face below.
                int cover = pitched ? style.Roof : HouseStyles.Membrane;
                // + 2048 × the Christmas variant: candles and stars in some windows of homes in the season (ChristmasDecor).
                // + 16384 × weathering (0–3) and + 65536 × the windows' pane layout (scenery plan Phase C).
                int wear = HouseStyles.Weathering(style, poly.Id);
                float wallCode = 4 * (int)style.Cladding + 32 * (int)style.Window + 1024 * style.Frame + 2048 * ChristmasDecor.WindowVariant(poly.Id, style.Kind)
                                 + 16384 * wear + 65536 * HouseStyles.PaneVariant(poly.Id);
                // + 1048576 × the facade's use (FacadeUse, plan_20261219_buildings R1): shopfront, office ribbon windows, balconies.
                var use = Facade.For(style.Kind, style.Era, poly.Tags, eaves, poly.Id);
                wallCode += 1048576 * (int)use;
                float trim = HouseStyles.TrimRgb(style);
                float spacing = use == FacadeUse.Office ? Facade.OfficeBayM : HouseStyles.WindowSpacing(style);
                int doorEdge = HouseStyles.HasDoor(style) ? longest : -1;
                float doorAt = 0.2f + 0.6f * (float)((ulong)poly.Id * 0x9E3779B97F4A7C15UL >> 40) / (1 << 24);
                float boxRise = box ? RiseOf(parts[0]) : 0;
                int e1g = box && !hip && !shed ? (ridgeEdge + 1) % 4 : -1, e3g = box && !hip && !shed ? (ridgeEdge + 3) % 4 : -1;   // the box's gable ends
                // Window rows (owner 2026-12-20): ceil((h − 1) / 3) on the walls, one window under a gable's apex (Facades.StoreyM).
                float storey = Facades.StoreyM(eaves + lip);
                // Walls: one quad per edge, normal outward (the ring is CCW so outward = (dy, -dx)); UV0 = metres along it and up
                // from the ground level h.
                for (int i = 0; i < ring.Count; i++)
                {
                    float2 a = ring[i], d = ring[(i + 1) % ring.Count];
                    float2 e = d - a; float2 outward = math.normalize(new float2(e.y, -e.x));
                    float len = math.length(e);
                    float gableRise = i == e1g || i == e3g ? boxRise : 0;
                    float doorU = i == doorEdge && len > 3f ? math.clamp(doorAt * len, 1.2f, len - 1.2f) : -1;
                    b.P1 = new float4(wallCode, trim, eaves + lip, gableRise);
                    b.P2 = new half4((half)storey, (half)spacing, (half)len, (half)doorU);
                    WindowFaces?.Add((eaves + lip, eaves + lip + gableRise, storey));
                    face.Clear(); fuv.Clear();
                    face.Add(new float3(a.x, y0, a.y)); face.Add(new float3(d.x, y0, d.y)); face.Add(new float3(d.x, top, d.y)); face.Add(new float3(a.x, top, a.y));
                    fuv.Add(new float2(0, y0 - h)); fuv.Add(new float2(len, y0 - h)); fuv.Add(new float2(len, top - h)); fuv.Add(new float2(0, top - h));
                    b.Face(face, fuv, new float3(outward.x, 0, outward.y), wall, scratch2, scratchTris);
                }
                // A mapped shop's name sign (World/Shops, plan_20261221_shops_fuel): on the shopfront's fascia of the wall facing the nearest road.
                if (use == FacadeUse.ShopFront && Facade.MappedShop(poly.Tags))
                    AddShopSign(set, poly, ring, origin, roads, h, eaves + lip, storey);
                float maxRise = 0;
                undersides.Clear();
                int chimneyPart = -1; float chimneyArea = 0;
                for (int pi = 0; pi < parts.Count; pi++)
                {
                    var part = parts[pi];
                    // Gable over P0..P3 (P0→P1 an eave, P1→P2 a gable end): ridge between the gable ends' midpoints, raised by its rise.
                    float rise = RiseOf(part); maxRise = math.max(maxRise, rise);
                    float span = math.distance(part.P1, part.P2);
                    float2 m1 = (part.P1 + part.P2) / 2, m3 = (part.P3 + part.P0) / 2;
                    var r1 = new float3(m1.x, y1 + rise, m1.y); var r2 = new float3(m3.x, y1 + rise, m3.y);
                    if (hip)   // the ridge shortened by half the span at each end: the ends slope at the roof's pitch
                    {
                        float2 al = math.normalizesafe(part.P1 - part.P0); float inset = math.min(span * 0.5f, math.distance(part.P0, part.P1) * 0.5f);
                        r1 -= new float3(al.x, 0, al.y) * inset; r2 += new float3(al.x, 0, al.y) * inset;
                    }
                    if (shed) { r1 = new float3(part.P2.x, y1 + rise, part.P2.y); r2 = new float3(part.P3.x, y1 + rise, part.P3.y); }   // P0→P1 the low eaves
                    float3 P(float2 q) => new float3(q.x, y1, q.y);
                    float partArea = span * math.distance(part.P0, part.P1);
                    if (partArea > chimneyArea) { chimneyArea = partArea; chimneyPart = pi; }
                    // The overhang (scenery plan Phase C): the eaves move out by `over` and down by over × the roof's slope, staying in
                    // its plane; a gable end that is a real wall (not a wing's end inside the main body) gets a verge overhang as well.
                    // The roof keeps its four corners per slope; the collider keeps them on the wall line (SolidPos).
                    float k = rise / math.max(span * 0.5f, 0.1f);
                    float2 along = math.normalizesafe(part.P1 - part.P0);
                    float og1 = over > 0 && !Geometry2D.PointInRing(m1 + along * 0.3f, ring) ? over : 0;   // the P1–P2 end
                    float og3 = over > 0 && !Geometry2D.PointInRing(m3 - along * 0.3f, ring) ? over : 0;   // the P3–P0 end
                    float slopeLen = math.sqrt(rise * rise + span * span * (shed ? 1f : 0.25f)) * (1 + over / math.max(span * 0.5f, 0.1f));
                    b.P1 = new float4(1 + 128 * cover + 16384 * wear, trim, eaves, 0);
                    // Roof slopes: UV0 = metres along the eaves from the outer verge and up the slope from the eaves' edge;
                    // UV2 = (verge overhang at u = 0, verge overhang at the far end, the eaves' length, the eaves' overhang).
                    void Slope(float2 from, float2 to, float3 ra, float3 rb, float ogFrom, float ogTo)
                    {
                        float2 dir = math.normalize(to - from), outward = new float2(dir.y, -dir.x);
                        float3 Out(float2 q, float g) { float2 e = q + dir * g + outward * over; return new float3(e.x, y1 - over * k, e.y); }
                        float3 ea = Out(from, -ogFrom), eb = Out(to, ogTo);
                        float3 ra2 = ra + new float3(dir.x, 0, dir.y) * ogTo, rb2 = rb - new float3(dir.x, 0, dir.y) * ogFrom;
                        float uLen = math.distance(from, to) + ogFrom + ogTo;
                        b.P2 = new half4((half)ogFrom, (half)ogTo, (half)uLen, (half)over);
                        int vs = b.Verts.Count, ist = b.Idx.Count;
                        face.Clear(); fuv.Clear();
                        face.Add(ea); face.Add(eb); face.Add(ra2); face.Add(rb2);
                        fuv.Add(new float2(0, 0)); fuv.Add(new float2(uLen, 0));
                        fuv.Add(new float2(math.dot(ra2.xz - ea.xz, dir), slopeLen)); fuv.Add(new float2(math.dot(rb2.xz - ea.xz, dir), slopeLen));
                        b.Face(face, fuv, new float3(0, 1, 0), roof, scratch2, scratchTris);
                        if (b.Verts.Count != vs + 4) return;
                        if (over > 0)
                        {
                            b.SolidPos.Add((vs, P(from))); b.SolidPos.Add((vs + 1, P(to))); b.SolidPos.Add((vs + 2, ra)); b.SolidPos.Add((vs + 3, rb));
                            undersides.Add(new int2(ist, b.Idx.Count));
                        }
                    }
                    Slope(part.P0, part.P1, r1, r2, og3, og1);
                    if (!shed) Slope(part.P2, part.P3, r2, r1, og1, og3);
                    // Gable triangles: the wall above the eaves, its windows under the roof line (UV1.w = rise). On the box the walls
                    // below carry the rise too, so a window may straddle the eaves; on a part (UV2.w = −2) the windows stay above them.
                    void Gable(float2 from, float2 to, float3 ridge)
                    {
                        float len = math.distance(from, to);
                        float2 g = math.normalize(new float2(to.y - from.y, -(to.x - from.x)));
                        b.P1 = new float4(wallCode, trim, eaves, rise);
                        b.P2 = new half4((half)storey, (half)spacing, (half)len, (half)(box ? -1f : -2f));
                        WindowFaces?.Add((eaves, eaves + rise, storey));
                        face.Clear(); fuv.Clear();
                        face.Add(P(from)); face.Add(P(to)); face.Add(ridge);
                        fuv.Add(new float2(0, eaves)); fuv.Add(new float2(len, eaves)); fuv.Add(new float2(len * 0.5f, eaves + rise));
                        b.Face(face, fuv, new float3(g.x, 0, g.y), wall, scratch2, scratchTris);
                    }
                    // A measured hip: two sloped roof triangles at the ends. A measured shed: wall triangles at the ends and the high wall.
                    void HipEnd(float2 from, float2 to, float3 apex)
                    {
                        float len = math.distance(from, to); float2 dir = math.normalizesafe(to - from);
                        b.P1 = new float4(1 + 128 * cover + 16384 * wear, trim, eaves, 0);
                        b.P2 = new half4((half)0f, (half)0f, (half)len, (half)0f);
                        face.Clear(); fuv.Clear();
                        face.Add(P(from)); face.Add(P(to)); face.Add(apex);
                        fuv.Add(new float2(0, 0)); fuv.Add(new float2(len, 0)); fuv.Add(new float2(math.dot(apex.xz - from, dir), math.distance(apex, P((from + to) * 0.5f))));
                        b.Face(face, fuv, new float3(0, 1, 0), roof, scratch2, scratchTris);
                    }
                    void ShedWall(float2 from, float2 to, float hFrom, float hTo)
                    {
                        float len = math.distance(from, to);
                        float2 g = math.normalize(new float2(to.y - from.y, -(to.x - from.x)));
                        b.P1 = new float4(wallCode, trim, eaves, 0);
                        b.P2 = new half4((half)storey, (half)spacing, (half)len, (half)(-2f));
                        WindowFaces?.Add((eaves, eaves, storey));   // the ceiling Rally/House uses here (UV1.z + UV1.w): no windows above the eaves
                        face.Clear(); fuv.Clear();
                        face.Add(P(from)); fuv.Add(new float2(0, eaves));
                        face.Add(P(to)); fuv.Add(new float2(len, eaves));
                        if (hTo > 0) { face.Add(P(to) + new float3(0, hTo, 0)); fuv.Add(new float2(len, eaves + hTo)); }
                        if (hFrom > 0) { face.Add(P(from) + new float3(0, hFrom, 0)); fuv.Add(new float2(0, eaves + hFrom)); }
                        b.Face(face, fuv, new float3(g.x, 0, g.y), wall, scratch2, scratchTris);
                    }
                    if (hip) { HipEnd(part.P1, part.P2, r1); HipEnd(part.P3, part.P0, r2); }
                    else if (shed) { ShedWall(part.P1, part.P2, 0, rise); ShedWall(part.P2, part.P3, rise, rise); ShedWall(part.P3, part.P0, rise, 0); }
                    else
                    {
                        Gable(part.P1, part.P2, r1);
                        Gable(part.P3, part.P0, r2);
                    }
                }
                if (!pitched)
                {
                    // Flat roof: UV0 = metres in the plane.
                    b.P1 = new float4(2 + 128 * cover, trim, eaves, 0);
                    b.P2 = default;
                    face.Clear(); fuv.Clear();
                    foreach (var p in ring) { face.Add(new float3(p.x, top, p.y)); fuv.Add(p - c); }
                    b.Face(face, fuv, new float3(0, 1, 0), roof, scratch2, scratchTris);
                }
                // The body ends here: the collider takes these ranges. Then what only the eye sees: the overhang's underside (the slope's
                // corners again, wound the other way: Rally/House draws a soffit where it sees a roof from below) and the chimney.
                var body = new int4(v0, b.Verts.Count, i0, b.Idx.Count);
                foreach (var us in undersides)
                    for (int t = us.x; t < us.y; t += 3) { int a0 = b.Idx[t], a1 = b.Idx[t + 1], a2 = b.Idx[t + 2]; b.Idx.Add(a0); b.Idx.Add(a2); b.Idx.Add(a1); }
                if (chimneyPart >= 0 && style.Has(HouseStyle.Chimney) && !hip && !shed)
                    Chimney(b, parts[chimneyPart], RiseOf(parts[chimneyPart]), y1, h, poly.Id, face, fuv, scratch2, scratchTris);
                if (roads == null || hasHit || roads.AnyNear(cUtm, ColliderNearRoadM))
                {
                    int cell = math.min((int)(c.y / ColliderCellM), cells - 1) * cells + math.min((int)(c.x / ColliderCellM), cells - 1);
                    (solid[cell] ??= new List<(int4, int2)>()).Add((body, new int2(o0, b.SolidPos.Count)));
                }
                set.Boxes.Add(new FootprintBox { Centre = new double2(cUtm.E, cUtm.N), Yaw = math.atan2(u.x, u.y), HalfLength = length / 2, HalfWidth = width / 2, Height = eaves + (pitched ? maxRise : lip) });
                set.Plinths.Add(y0); set.Floors.Add(h);
                var rel = new float2[ring.Count];
                for (int i = 0; i < ring.Count; i++) rel[i] = ring[i] - c;
                set.Rings.Add(rel);
                set.Styles.Add(style);
                if (ChristmasDecor.WantsSpruce(poly.Id, style.Kind) && HeathLine.Share(cUtm) < 0.5f) spruceHouses.Add((set.Count, poly.Id));
                if (Flagpoles.WantsPole(poly.Id, style.Kind)) poleHouses.Add((set.Count, poly.Id, style.Kind));
                set.Pads.Add(PadOf(c, u, length, width, h));
                set.Count++;
            }
            foreach (var pl in points) AddPointLandmark(set, pl, origin, ground, roads);   // the lighthouse, the globe, Stegastein, fortress walls
            ChristmasDecor.PlaceSpruces(spruceHouses, set.Boxes, key, roads, ground, slope, set.Spruces);
            set.SpruceMesh = ChristmasDecor.BuildMesh(set.Spruces);
            Flagpoles.Place(poleHouses, set.Boxes, key, roads, ground, slope, set.Spruces, set.Poles);   // the flag on flag days
            set.PolesWanted = poleHouses.Count; set.PoleMesh = Flagpoles.BuildMesh(set.Poles); set.PoleCollider = Flagpoles.BuildCollider(set.Poles);
            if (b.Idx.Count > 0)
            {
                // The mesh and the collider squares in steps of their own (a town tile's mesh is ~180 000 vertices).
                if (watch.Elapsed.TotalMilliseconds > stepMs * 0.5) { yield return null; watch.Restart(); }
                set.Mesh = ToMesh(b, out set.Faces);
                foreach (var houses in solid)
                {
                    if (houses == null) continue;
                    if (watch.Elapsed.TotalMilliseconds > stepMs) { yield return null; watch.Restart(); }
                    set.ColliderMeshes.Add(ColliderOf(b, houses));
                }
            }
            b.Verts.Free(); b.Idx.Free(); b.Rows.Free(); b.SolidPos.Free();
            done(set);
        }

        /// <summary>A footprint may graze a road's band by this much (width noise in the data) and stay.</summary>
        public const float RoadGrazeM = 0.3f;

        /// <summary>
        /// Whether a footprint (<paramref name="ring"/> in metres from <paramref name="origin"/>, sampled every metre round it) stands on a road
        /// a car may use: within its flat band (carriageway and shoulder) less <see cref="RoadGrazeM"/>; on a town street
        /// (<see cref="IDrivableRoads.StreetWay"/>) within its carriageway and kerb (<see cref="RoadConstants.StreetHalf"/>) less <see cref="RoadGrazeM"/>:
        /// a town street has kerbs and pavement at its edge, no rural shoulder (owner 2026-12-17: 60 % of the houses dropped in Oslo, Bergen and Lillehammer stood only on that shoulder). Only roads on the ground count: a deck
        /// over the house or a tube under it is not an overlap; pedestrian streets and busways (<see cref="IDrivableRoads"/>) are not drivable.
        /// </summary>
        public static bool OnRoadBand(IReadOnlyList<float2> ring, Utm33 origin, IRoadQuery roads)
        {
            if (roads == null) return false;
            var drivable = roads as IDrivableRoads;
            for (int i = 0; i < ring.Count; i++)
            {
                float2 a = ring[i], b = ring[(i + 1) % ring.Count];
                int n = math.max(1, (int)math.ceil(math.distance(a, b)));
                for (int k = 0; k < n; k++)
                {
                    var p = origin + (double2)math.lerp(a, b, k / (float)n);
                    if (!roads.Nearest(p, 30, RoadLayer.Ground, out var hit) || hit.Tunnel || hit.Bridge) continue;
                    if (hit.Distance >= RoadConstants.FlatHalf(hit.Half) - RoadGrazeM) continue;
                    if (drivable != null && !drivable.CarWay(hit.Id)) continue;
                    if (drivable != null && hit.Distance >= RoadConstants.StreetHalf(hit.Half) - RoadGrazeM && drivable.StreetWay(hit.Id)) continue;
                    return true;
                }
            }
            return false;
        }

        /// <summary>Ring samples of <see cref="GroundUnderRing"/> are at most this far apart (m).</summary>
        public const float RingSampleM = 2f;
        /// <summary>
        /// Within this of a road's flat band its body (a cut down to the road, a ditch under it) may be the ground under a wall: the
        /// earthwork (<see cref="RoadConstants.MaxEarthwork"/>) past the coarse carve's band, widened by 1.5 cells (TileWorld.Carve).
        /// </summary>
        public const float RoadBodyReachM = RoadConstants.MaxEarthwork + 1.5f * TileScheduler.CoarseCell;
        /// <summary>The same for a railway, from its middle: half its bed and the apron (RibbonMesh.Areas RailBedWidth, StripKerbApron) and a road's reach.</summary>
        public const float RailBodyReachM = 2.7f + RoadBodyReachM;

        /// <summary>
        /// The lowest ground that can be drawn under a footprint's walls (<paramref name="ring"/> in metres from <paramref name="origin"/>):
        /// the natural ground every <see cref="RingSampleM"/> m round the ring and at the coarse grid's nodes round each sample, within <see cref="RoadBodyReachM"/> of a road on the
        /// ground, that road's ditch under the natural ground or the road (its cut slope runs down to it), and within <see cref="RailBodyReachM"/> of a railway on the ground its bed.
        /// </summary>
        public static float GroundUnderRing(List<float2> ring, Utm33 origin, Func<Utm33, float> ground, IRoadQuery roads)
        {
            float low = float.PositiveInfinity;
            // A railway in a cutting is dug like a road. Its height from the trains' table: its bed is drawn with the near roads only, often long after the houses.
            var rail = RailLines.InUse;
            if (rail != null)   // one look a house: few stand by a railway
            {
                float2 lo = ring[0], hi = ring[0]; foreach (var q in ring) { lo = math.min(lo, q); hi = math.max(hi, q); }
                var mid = origin + (double2)((lo + hi) / 2); if (!rail.Nearest(new double2(mid.E, mid.N), default, RailBodyReachM + math.distance(lo, hi) / 2, out _, out _, out _)) rail = null;
            }
            for (int i = 0; i < ring.Count; i++)
            {
                float2 a = ring[i], b = ring[(i + 1) % ring.Count];
                int n = math.max(1, (int)math.ceil(math.distance(a, b) / RingSampleM));
                for (int k = 0; k < n; k++)
                {
                    var p = origin + (double2)math.lerp(a, b, k / (float)n);
                    float g = ground(p);
                    if (!float.IsNaN(g)) low = math.min(low, g);
                    // The 1 m DTM between the coarse grid's nodes (CoarseCell apart) can lie well under their bilinear blend at a cliff
                    // edge or a gully (owner 2026-12-16, Lofoten): reach the lowest of the four nodes round the point too. Deeper than
                    // needed only underground, where the wall is not seen.
                    double nx = math.floor(p.E / TileScheduler.CoarseCell) * TileScheduler.CoarseCell, ny = math.floor(p.N / TileScheduler.CoarseCell) * TileScheduler.CoarseCell;
                    for (int c = 0; c < 4; c++)
                    {
                        float gn = ground(new Utm33(nx + (c & 1) * TileScheduler.CoarseCell, ny + (c >> 1) * TileScheduler.CoarseCell));
                        if (!float.IsNaN(gn)) low = math.min(low, gn);
                    }
                    if (rail != null && rail.Nearest(new double2(p.E, p.N), default, RailBodyReachM, out int link, out float s, out _) && rail.KindAt(link, s) == RailLines.Ground)
                        low = math.min(low, rail.Height(link, s) - RoadBody.DeepDepth - RoadConstants.CarveMargin);
                    if (roads == null || !roads.Nearest(p, RoadBodyReachM + 12f, RoadLayer.Ground, out var hit) || hit.Tunnel || hit.Bridge) continue;
                    // Its ditch dips under the natural ground at a fill's toe, its cut runs down to the road (RoadBody.Height); the coarse carve
                    // sinks its band by CarveMargin.
                    if (hit.Distance < RoadConstants.FlatHalf(hit.Half) + RoadBodyReachM) low = math.min(low, (float.IsNaN(g) ? hit.RoadY : math.min(g, hit.RoadY)) - RoadBody.DeepDepth - RoadConstants.CarveMargin);
                }
            }
            return low;
        }

        /// <summary>Out of a portal, a house is kept off the approach this far (the collar, the terrain cut over the road and the cutting).</summary>
        public const float PortalMouthM = 15f;

        /// <summary>
        /// A house that would stand in a road tunnel (owner 2026-12-09, Hagaåstunnelen / Hagantunnelen: houses in the tunnel hole):
        /// its footprint (<paramref name="ring"/>, tile-local, <paramref name="origin"/> the tile's) within a tube's walls (+1 m) where
        /// the rock over the crown is thinner than <see cref="TileWorld.ThinRock"/> at the house's lowest corner (there the terrain is
        /// cut open for the tube when the camera is in it, TileWorld.UpdateTunnelHoles), or in a portal's mouth: the portal face's
        /// width out to <see cref="PortalMouthM"/> along the approach. A house over a tube deep in the rock stays.
        /// </summary>
        public static bool InTunnel(List<float2> ring, Utm33 origin, Func<Utm33, float> ground, List<TunnelPiece> pieces)
        {
            if (pieces.Count == 0) return false;
            float low = float.MaxValue;
            foreach (var p in ring) low = math.min(low, ground(origin + (double2)p));
            var o = new double2(origin.E, origin.N);
            foreach (var t in pieces)
            {
                float2 a = (float2)(t.A - o), b = (float2)(t.B - o);
                float wall = RoadConstants.TunnelHalf(t.Half, t.Tube) + RoadConstants.TunnelWallThick + 1f;
                float top = math.max(t.Ya, t.Yb) + RoadConstants.TunnelCrown(t.Half, t.Tube) + TileWorld.ThinRock;
                if (low < top && RingSegmentDistance(ring, a, b) <= wall) return true;
                for (int end = 0; end < 2; end++)
                {
                    if (!(end == 0 ? t.PortalA : t.PortalB)) continue;
                    float2 p = end == 0 ? a : b, outward = math.normalizesafe(end == 0 ? a - b : b - a);
                    if (RingSegmentDistance(ring, p, p + outward * PortalMouthM) <= wall + 2.5f) return true;   // the face: TunnelMesh.FaceWidth
                }
            }
            return false;
        }

        /// <summary>Distance from a closed ring (its area included) to the segment a–b; 0 where they overlap.</summary>
        public static float RingSegmentDistance(List<float2> ring, float2 a, float2 b)
        {
            if (Geometry2D.PointInRing(a, ring) || Geometry2D.PointInRing(b, ring)) return 0f;
            float best = float.MaxValue;
            for (int i = 0, n = ring.Count; i < n; i++)
            {
                float2 c = ring[i], d = ring[(i + 1) % n];
                if (Cross(b - a, c - a) * Cross(b - a, d - a) < 0 && Cross(d - c, a - c) * Cross(d - c, b - c) < 0) return 0f;
                best = math.min(best, math.min(math.min(PointSegment(c, a, b), PointSegment(d, a, b)), math.min(PointSegment(a, c, d), PointSegment(b, c, d))));
            }
            return best;
        }

        static float Cross(float2 u, float2 v) => u.x * v.y - u.y * v.x;

        static float PointSegment(float2 p, float2 a, float2 b)
        {
            float2 ab = b - a;
            float t = math.saturate(math.dot(p - a, ab) / math.max(1e-6f, math.lengthsq(ab)));
            return math.distance(p, a + ab * t);
        }

        /// <summary>The longest a <see cref="BuildSteps"/> step runs before it yields (ms).</summary>
        public const double StepMs = 8;

        /// <summary>
        /// The tile's buildings in the order <see cref="Build"/> adds them, each with whether it lies within <see cref="KeepNearRoadM"/>
        /// of a road: as given (OSM id order) while there are no more than <see cref="MaxPerTile"/>; past that, the ones near a road
        /// first, each group in the given order.
        /// </summary>
        static IEnumerable<(Building poly, bool nearRoad)> InOrder(List<Building> buildings, TileKey key, IRoadQuery roads)
        {
            if (buildings.Count <= MaxPerTile || roads == null)
            {
                foreach (var poly in buildings) yield return (poly, false);
                yield break;
            }
            var near = new bool[buildings.Count];
            var origin = key.Origin;
            for (int k = 0; k < buildings.Count; k++)
            {
                var ring = buildings[k].Polygon;
                if (ring == null || ring.Count < 3) continue;
                double e = 0, n = 0;
                foreach (var p in ring) { e += p.E; n += p.N; }
                var c = new Utm33(e / ring.Count, n / ring.Count);
                if (c.E < origin.E - 50 || c.E > origin.E + key.SizeM + 50 || c.N < origin.N - 50 || c.N > origin.N + key.SizeM + 50) continue;   // another tile's
                near[k] = roads.AnyNear(c, KeepNearRoadM);
            }
            for (int k = 0; k < buildings.Count; k++) if (near[k]) yield return (buildings[k], true);
            for (int k = 0; k < buildings.Count; k++) if (!near[k]) yield return (buildings[k], false);
        }

        /// <summary>One gable of a roof: P0→P1 and P2→P3 are the eaves, P1→P2 and P3→P0 the gable ends (counter-clockwise).</summary>
        public struct RoofPart { public float2 P0, P1, P2, P3; }

        /// <summary>
        /// Splits a near-orthogonal footprint into at most <see cref="MaxRoofParts"/> rectangles in its oriented frame (u, v), each
        /// a gable along its longer side: slabs between the corners' (clustered) coordinates along one axis, the inside intervals
        /// across each slab, equal neighbours merged; the axis giving fewer rectangles wins. A gable end that lies inside the
        /// footprint (a wing meeting the main body) is run on into it by up to half its span, so the wing's roof ends under the main
        /// roof instead of in a wall. Leaves <paramref name="parts"/> empty when the rectangles do not cover the footprint (±15 %).
        /// </summary>
        public static void RoofParts(List<float2> ring, float2 c, float2 u, float2 v, float area, List<RoofPart> parts, List<float2> q, List<float> xs, List<float> ys)
        {
            parts.Clear();
            q.Clear();
            foreach (var p in ring) q.Add(new float2(math.dot(p - c, u), math.dot(p - c, v)));
            var best = new List<float4>(); var cur = new List<float4>();
            for (int axis = 0; axis < 2; axis++)
            {
                cur.Clear();
                if (!Slabs(q, axis, xs, ys, cur)) continue;
                float sum = 0; foreach (var r in cur) sum += (r.y - r.x) * (r.w - r.z);
                if (sum < 0.85f * area || sum > 1.15f * area) continue;
                if (best.Count == 0 || cur.Count < best.Count) { best.Clear(); best.AddRange(cur); }
            }
            foreach (var r in best)   // (umin, umax, vmin, vmax)
            {
                float2 W(float pu, float pv) => c + u * pu + v * pv;
                RoofPart part = r.y - r.x >= r.w - r.z
                    ? new RoofPart { P0 = W(r.x, r.z), P1 = W(r.y, r.z), P2 = W(r.y, r.w), P3 = W(r.x, r.w) }
                    : new RoofPart { P0 = W(r.y, r.z), P1 = W(r.y, r.w), P2 = W(r.x, r.w), P3 = W(r.x, r.z) };
                float span = math.distance(part.P1, part.P2);
                float2 along = math.normalize(part.P1 - part.P0);
                float Run(float2 mid, float2 dir)
                {
                    if (!Geometry2D.PointInRing(mid + dir * 0.1f, ring)) return 0;
                    for (float d = span * 0.5f; d > 0.2f; d *= 0.5f)
                        if (Geometry2D.PointInRing(mid + dir * d, ring)) return d;
                    return 0;
                }
                float e1 = Run((part.P1 + part.P2) / 2, along), e3 = Run((part.P3 + part.P0) / 2, -along);
                part.P1 += along * e1; part.P2 += along * e1; part.P3 -= along * e3; part.P0 -= along * e3;
                parts.Add(part);
            }
        }

        public const int MaxRoofParts = 6;

        /// <summary>Rectangles (umin, umax, vmin, vmax) of the footprint <paramref name="q"/> in slabs across <paramref name="axis"/>; false past <see cref="MaxRoofParts"/>.</summary>
        static bool Slabs(List<float2> q, int axis, List<float> xs, List<float> ys, List<float4> rects)
        {
            xs.Clear();
            foreach (var p in q) xs.Add(axis == 0 ? p.x : p.y);
            xs.Sort();
            // Cluster coordinates within 0.4 m (OSM corners are a few centimetres off), each cluster at its mean.
            int w = 0;
            for (int i = 0; i < xs.Count;)
            {
                int j = i; float sum = 0;
                while (j < xs.Count && xs[j] - xs[i] < 0.4f) sum += xs[j++];
                xs[w++] = sum / (j - i); i = j;
            }
            xs.RemoveRange(w, xs.Count - w);
            for (int k = 0; k + 1 < xs.Count; k++)
            {
                float x0 = xs[k], x1 = xs[k + 1], mid = (x0 + x1) * 0.5f;
                ys.Clear();
                for (int i = 0; i < q.Count; i++)
                {
                    float2 a = q[i], b = q[(i + 1) % q.Count];
                    float ax = axis == 0 ? a.x : a.y, bx = axis == 0 ? b.x : b.y, ay = axis == 0 ? a.y : a.x, by = axis == 0 ? b.y : b.x;
                    if ((ax <= mid) == (bx <= mid)) continue;
                    ys.Add(ay + (by - ay) * (mid - ax) / (bx - ax));
                }
                ys.Sort();
                int start = rects.Count;
                for (int i = 0; i + 1 < ys.Count; i += 2)
                {
                    float y0 = ys[i], y1 = ys[i + 1];
                    if (y1 - y0 < 0.3f) continue;
                    // The same interval as a rectangle ending where this slab starts: extend that one.
                    bool merged = false;
                    for (int r = 0; r < start; r++)
                    {
                        var o = rects[r];
                        if (math.abs(o.y - x0) < 0.01f && math.abs(o.z - y0) < 0.3f && math.abs(o.w - y1) < 0.3f) { o.y = x1; rects[r] = o; merged = true; break; }
                    }
                    if (!merged) rects.Add(new float4(x0, x1, y0, y1));
                }
                if (rects.Count > MaxRoofParts) return false;
            }
            if (axis == 1) for (int r = 0; r < rects.Count; r++) { var o = rects[r]; rects[r] = new float4(o.z, o.w, o.x, o.y); }
            return rects.Count > 0;
        }

        static Color32 Hex(uint rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);

        static Mesh ToMesh(Builder b, out HouseFaces faces)
        {
            faces = new HouseFaces(b.Rows); b.Rows.Free();
            var data = Mesh.AllocateWritableMeshData(1);
            var md = data[0];
            md.SetVertexBufferParams(b.Verts.Count,
                new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
                new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.SNorm8, 4),
                new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float16, 2));
            var vb = md.GetVertexData<Vertex>();
            b.Verts.CopyTo(vb);
            bool small = b.Verts.Count < 65536;
            md.SetIndexBufferParams(b.Idx.Count, small ? IndexFormat.UInt16 : IndexFormat.UInt32);
            if (small) { var ib = md.GetIndexData<ushort>(); for (int i = 0; i < ib.Length; i++) ib[i] = (ushort)b.Idx[i]; }
            else { var ib = md.GetIndexData<uint>(); for (int i = 0; i < ib.Length; i++) ib[i] = (uint)b.Idx[i]; }
            md.subMeshCount = 1;
            md.SetSubMesh(0, new SubMeshDescriptor(0, b.Idx.Count), MeshUpdateFlags.DontRecalculateBounds);
            var mesh = new Mesh { name = "Buildings" };
            Mesh.ApplyAndDisposeWritableMeshData(data, mesh);
            mesh.RecalculateBounds();
            return mesh;
        }

        static float3[] colliderAt = new float3[256]; static int[] colliderOf = new int[256];   // ColliderOf: one house's corners, and where each went

        /// <summary>
        /// The houses' body ranges of <paramref name="b"/> as a positions-only mesh (the MeshCollider's): the walls and the roof with its
        /// corners on the wall line (<see cref="Builder.SolidPos"/>), without the overhang's underside and the chimney.
        /// </summary>
        static Mesh ColliderOf(Builder b, List<(int4 r, int2 o)> houses)
        {
            int nv = 0, ni = 0;
            foreach (var (h, _) in houses) { nv += h.y - h.x; ni += h.w - h.z; }
            // Native: a cell of a town was up to a megabyte in one piece, and the web heap grew by some 60 MB to find room (central Oslo, 282 to 340 MB in a frame of .ov.buildings, 2026-12-28).
            var pos = new NativeArray<Vector3>(nv, Allocator.Temp, NativeArrayOptions.UninitializedMemory); var idx = new NativeArray<int>(ni, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            int pv = 0, pi = 0;
            foreach (var (h, o) in houses)
            {
                int n = h.y - h.x;
                if (colliderAt.Length < n) { colliderAt = new float3[n * 2]; colliderOf = new int[n * 2]; }
                for (int v = 0; v < n; v++) colliderAt[v] = b.Verts[h.x + v].Pos;
                for (int k = o.x; k < o.y; k++) colliderAt[b.SolidPos[k].v - h.x] = b.SolidPos[k].p;
                // A corner once: the drawn faces each have their own vertices there (normals, window rows), the collider needs only the place
                // (1.2 M vertices, twice 16 MB, on seven Oslo tiles, 2026-12-27).
                int first = pv;
                for (int v = 0; v < n; v++)
                {
                    int at = -1; var p = colliderAt[v];
                    for (int k = first; k < pv && at < 0; k++) if (math.all(math.abs((float3)pos[k] - p) < 1e-3f)) at = k;
                    if (at < 0) { at = pv; pos[pv++] = p; }
                    colliderOf[v] = at;
                }
                for (int i = h.z; i < h.w; i++) idx[pi++] = colliderOf[b.Idx[i] - h.x];
            }
            var mesh = new Mesh { name = "BuildingsCollider", indexFormat = pv > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(pos, 0, pv);
            mesh.SetIndices(idx, MeshTopology.Triangles, 0);
            pos.Dispose(); idx.Dispose();
            return mesh;
        }

        /// <summary>
        /// A chimney (HouseStyle.Chimney: older detached houses and farmhouses) on the ridge of <paramref name="part"/>: 0.5 × 0.6 m,
        /// somewhere in the middle half of the ridge, a little to one side, 0.6–0.9 m over the ridge, its foot under the roof; black
        /// plate, grey render or brick by the OSM id; a dark cap. 20 vertices (four sides and the top), drawn only (no collider).
        /// </summary>
        static void Chimney(Builder b, in RoofPart part, float rise, float y1, float ground, long id, List<float3> face, List<float2> fuv, List<float2> scratch2, List<int> scratchTris)
        {
            float span = math.distance(part.P1, part.P2);
            if (span < 3f || math.distance(part.P0, part.P1) < 4f) return;
            float2 along = math.normalize(part.P1 - part.P0), across = new float2(-along.y, along.x);
            float t = 0.25f + 0.5f * HouseStyles.Unit(id, 0xC41AUL), side = (HouseStyles.Unit(id, 0xC41BUL) - 0.5f) * 0.3f * span;
            float2 m3 = (part.P3 + part.P0) / 2, m1 = (part.P1 + part.P2) / 2;
            float2 c = math.lerp(m3, m1, t) + across * side;
            const float ha = 0.3f, hc = 0.25f;   // half sizes along and across the ridge
            float k = rise / math.max(span * 0.5f, 0.1f);
            float foot = y1 + rise - (math.abs(side) + hc) * k - 0.15f, top = y1 + rise + 0.6f + 0.3f * HouseStyles.Unit(id, 0xC41CUL);
            float pick = HouseStyles.Unit(id, 0xC41DUL);
            int clad = pick < 0.2f ? (int)Cladding.Brick : (int)Cladding.Render;
            var col = Hex(pick < 0.2f ? HouseStyles.Walls[HouseStyles.BrickRed] : pick < 0.7f ? 0x2b2b2dU : 0x8c8b87U);
            b.P1 = new float4(4 * clad, 0, top - ground + 1f, 0);   // a wall without boards, windows, door or plinth
            var q = new[] { c - along * ha - across * hc, c + along * ha - across * hc, c + along * ha + across * hc, c - along * ha + across * hc };
            for (int i = 0; i < 4; i++)
            {
                float2 a = q[i], d = q[(i + 1) % 4], e = d - a;
                float len = math.length(e);
                b.P2 = new half4((half)2.7f, (half)0f, (half)len, (half)(-1f));
                face.Clear(); fuv.Clear();
                face.Add(new float3(a.x, foot, a.y)); face.Add(new float3(d.x, foot, d.y)); face.Add(new float3(d.x, top, d.y)); face.Add(new float3(a.x, top, a.y));
                fuv.Add(new float2(0, foot - ground)); fuv.Add(new float2(len, foot - ground)); fuv.Add(new float2(len, top - ground)); fuv.Add(new float2(0, top - ground));
                var n = math.normalize(new float2(e.y, -e.x));
                b.Face(face, fuv, new float3(n.x, 0, n.y), col, scratch2, scratchTris);
            }
            b.P1 = new float4(2 + 128 * HouseStyles.Membrane, 0, 0, 0);
            b.P2 = default;
            face.Clear(); fuv.Clear();
            foreach (var p in q) { face.Add(new float3(p.x, top, p.y)); fuv.Add(p - c); }
            b.Face(face, fuv, new float3(0, 1, 0), new Color32(30, 30, 31, 255), scratch2, scratchTris);
        }

        /// <summary>
        /// Renderer + static MeshColliders (<see cref="BuildingSet.ColliderMeshes"/>, unless <paramref name="colliders"/> is false: then
        /// <see cref="AddColliderSteps"/> adds them) on layer "Buildings" under the tile root (placed at the tile origin). The drawn mesh
        /// drops its CPU copy (the colliders have their own).
        /// </summary>
        public static GameObject CreateTileObject(BuildingSet set, Material material, Transform parent, float3 worldOrigin, bool colliders = true)
        {
            if (set.Mesh == null && set.StaveChurches.Count == 0 && set.Landmarks.Count == 0) return null;
            var go = new GameObject("Buildings") { layer = RallyLayers.Buildings, isStatic = true };
            go.transform.SetParent(parent, false);
            go.transform.position = worldOrigin;
            if (set.Mesh != null)
            {
                go.AddComponent<MeshFilter>().sharedMesh = set.Mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = set.Faces.With(material); mr.shadowCastingMode = ShadowCastingMode.On; mr.receiveShadows = true;
                set.Mesh.UploadMeshData(true);
            }
            foreach (var piece in set.StaveChurches) CreateStaveChurchObject(piece, material, go.transform);
            foreach (var piece in set.Landmarks) CreateLandmarkObject(piece, material, go.transform);
            ChristmasDecor.CreateObject(set.SpruceMesh, go.transform);   // shown in the Christmas season only
            Flagpoles.CreateObject(set.PoleMesh, set.PoleCollider, go.transform);   // bare poles, the flag on flag days
            if (colliders) { var steps = AddColliderSteps(set, go, double.PositiveInfinity); while (steps.MoveNext()) { } }
            return go;
        }

        /// <summary>
        /// The set's MeshColliders (each bakes as it is added), yielding after <paramref name="stepMs"/>, on a child "BuildingsSolid"
        /// of <paramref name="go"/>: a child without a MeshFilter, since a MeshCollider added next to one first takes its mesh, here the
        /// drawn mesh, which in a player is no longer readable ("CollisionMeshData couldn't be created", once per collider).
        /// </summary>
        public static System.Collections.IEnumerator AddColliderSteps(BuildingSet set, GameObject go, double stepMs = StepMs)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            GameObject solid = null;
            foreach (var m in set.ColliderMeshes)
            {
                if (watch.Elapsed.TotalMilliseconds > stepMs) { yield return null; watch.Restart(); }
                if (go == null) yield break;   // the tile went away
                if (solid == null)
                {
                    solid = new GameObject("BuildingsSolid") { layer = go.layer, isStatic = true };
                    solid.transform.SetParent(go.transform, false);
                }
                solid.AddComponent<MeshCollider>().sharedMesh = m;
            }
        }
    }
}
