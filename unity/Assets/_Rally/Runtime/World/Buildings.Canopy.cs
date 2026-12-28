using System;
using System.Collections.Generic;
using Rally.Core;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.World
{
    public static partial class Buildings
    {
        /// <summary>Clear height under a canopy without a <c>min_height</c> tag (m), and its slab's thickness.</summary>
        public const float CanopyClearance = 4.6f, CanopySlab = 0.5f;
        /// <summary>A canopy post keeps this far (m) off a road's flat band (owner 2026-12-15: posts off the drive lanes).</summary>
        public const float CanopyPostClear = 0.4f;

        /// <summary>
        /// <c>building=roof</c>: a roof on posts with open sides (a petrol station's canopy, a car-park roof). Drawn as a flat slab over
        /// its outline on posts instead of a house, also over a road (a house there is left out to keep the road clear; Circle K Ringebu
        /// 2026-12-15: the forecourt under the canopy had been drawn as a tunnel tube instead).
        /// </summary>
        public static bool IsCanopy(Dictionary<string, string> tags) => tags != null && tags.TryGetValue("building", out var b) && b == "roof";

        /// <summary>
        /// The canopy's slab (tile-local metres) over its outline <paramref name="ring"/>: underside <see cref="CanopyClearance"/> (or the
        /// tagged <c>min_height</c>) over the highest ground or road under it; posts at its corners and edge middles, 0.6 m inside, except
        /// those on or within <see cref="CanopyPostClear"/> of a road's flat band. Posts are solid; the slab is out of reach.
        /// </summary>
        static void AddCanopy(BuildingSet set, Rally.Geo.Building poly, List<float2> ring, Utm33 origin, Func<Utm33, float> groundUtm, IRoadQuery roads, HouseRegion region)
        {
            float G(float2 p) => groundUtm(origin + (double2)p);
            var c = Geometry2D.Centroid(ring);
            float baseY = float.MinValue;
            foreach (var p in ring) baseY = math.max(baseY, G(p));
            if (roads != null && roads.Nearest(origin + (double2)c, 30, out var hit)) baseY = math.max(baseY, hit.RoadY + RoadConstants.RoadLift);
            float clear = poly.Tags != null && poly.Tags.TryGetValue("min_height", out var mh) && TryParse(mh, out var mhf) && mhf > 2.5f ? mhf : CanopyClearance;
            float y0 = baseY + clear, y1 = y0 + CanopySlab;
            var b = new Builder(); var solid = new Builder();
            var s2 = new List<float2>(); var st = new List<int>(); var face = new List<float3>(); var uv = new List<float2>();
            var slab = Hex(0xd9d9d6); var under = Hex(0xb8b8b4); var post = Hex(0xc4c6c7);
            void Ring(float y, float3 n, Color32 col, Builder to)
            {
                face.Clear(); uv.Clear();
                foreach (var p in ring) { face.Add(new float3(p.x, y, p.y)); uv.Add(p); }
                b.P1 = new float4(2 + 128 * HouseStyles.Membrane, 0, 0, 0);   // Rally/House: a flat roof
                b.P2 = default;
                to.Face(face, uv, n, col, s2, st);
            }
            void Quad(float3 a, float3 bb, float3 cc, float3 d, float3 n, Color32 col, Builder to)
            {
                face.Clear(); uv.Clear();
                face.Add(a); face.Add(bb); face.Add(cc); face.Add(d);
                float w = math.distance(a.xz, bb.xz), h = math.abs(cc.y - bb.y);
                uv.Add(new float2(0, 0)); uv.Add(new float2(w, 0)); uv.Add(new float2(w, h)); uv.Add(new float2(0, h));
                // Rally/House: a plain rendered wall. Without these the posts had the last house's or none: a black shaft on a brown foot at every mapped canopy (2026-12-27).
                b.P1 = new float4(4 * (int)Cladding.Render, 0xe8e6e0, 99f, 0);
                b.P2 = new half4((half)3.6f, (half)0f, (half)w, (half)(-1f));
                to.Face(face, uv, n, col, s2, st);
            }
            Ring(y1, new float3(0, 1, 0), slab, b);
            Ring(y0, new float3(0, -1, 0), under, b);
            for (int i = 0; i < ring.Count; i++)
            {
                float2 p = ring[i], q = ring[(i + 1) % ring.Count], e = math.normalizesafe(q - p);
                var n = new float3(e.y, 0, -e.x);   // outward for a counter-clockwise ring
                Quad(new float3(p.x, y0, p.y), new float3(q.x, y0, q.y), new float3(q.x, y1, q.y), new float3(p.x, y1, p.y), n, slab, b);
            }
            // Posts: corners and edge middles, 0.6 m in, off the roads.
            var spots = new List<float2>();
            for (int i = 0; i < ring.Count; i++) { spots.Add(ring[i]); spots.Add((ring[i] + ring[(i + 1) % ring.Count]) / 2); }
            int posts = 0;
            foreach (var s in spots)
            {
                var p = s + math.normalizesafe(c - s) * 0.6f;
                var u = origin + (double2)p;
                if (roads != null && roads.Nearest(u, 30, out var rh) && rh.Distance < RoadConstants.FlatHalf(rh.Half) + CanopyPostClear + 0.2f) continue;
                float g = G(p) - 0.3f; const float hw = 0.18f;
                foreach (var to in new[] { b, solid })
                {
                    Quad(new float3(p.x - hw, g, p.y - hw), new float3(p.x + hw, g, p.y - hw), new float3(p.x + hw, y0, p.y - hw), new float3(p.x - hw, y0, p.y - hw), new float3(0, 0, -1), post, to);
                    Quad(new float3(p.x + hw, g, p.y + hw), new float3(p.x - hw, g, p.y + hw), new float3(p.x - hw, y0, p.y + hw), new float3(p.x + hw, y0, p.y + hw), new float3(0, 0, 1), post, to);
                    Quad(new float3(p.x + hw, g, p.y - hw), new float3(p.x + hw, g, p.y + hw), new float3(p.x + hw, y0, p.y + hw), new float3(p.x + hw, y0, p.y - hw), new float3(1, 0, 0), post, to);
                    Quad(new float3(p.x - hw, g, p.y + hw), new float3(p.x - hw, g, p.y - hw), new float3(p.x - hw, y0, p.y - hw), new float3(p.x - hw, y0, p.y + hw), new float3(-1, 0, 0), post, to);
                }
                posts++;
            }
            var piece = new StaveChurchPiece { Id = poly.Id, Name = "Canopy " + poly.Id, Top = y1 };
            var mesh = ToMesh(b, out piece.Faces[0]);
            for (int i = 0; i < piece.Lods.Length; i++) piece.Lods[i] = mesh;   // one mesh for every LOD (small)
            set.Landmarks.Add(piece);
            if (posts > 0)
            {
                var pos = new Vector3[solid.Verts.Count];
                for (int i = 0; i < pos.Length; i++) pos[i] = solid.Verts[i].Pos;
                var m = new Mesh { name = "CanopyPosts" };
                m.SetVertices(pos); m.SetTriangles(solid.Idx.ToArray(), 0);
                set.ColliderMeshes.Add(m);
            }
            // The box, ring and style every house gets (their indices follow set.Count: Flagpoles, ChristmasDecor); no pad (the forecourt
            // under it is not levelled).
            StaveChurches.Frame(ring, out var fc, out var axis, out var length, out var width);
            var cu = origin + (double2)fc;
            set.Boxes.Add(new FootprintBox { Centre = new double2(cu.E, cu.N), Yaw = math.atan2(axis.x, axis.y), HalfLength = length / 2, HalfWidth = width / 2, Height = y1 - G(fc) });
            set.Plinths.Add(float.NaN); set.Floors.Add(float.NaN);
            set.Rings.Add(new float2[0]);   // no footprint ring: the car is not pushed out from under it (Footprints), only its posts are solid
            float area = math.abs(Geometry2D.SignedArea2(ring)) * 0.5f;
            set.Styles.Add(HouseStyles.For(poly.Id, poly.Tags, HouseStyles.KindFor(poly.Tags, "shed", area, 0), region, length, area));
            set.Count++;
        }
    }
}
