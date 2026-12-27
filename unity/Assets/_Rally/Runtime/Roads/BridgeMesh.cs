using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Rally.Core;
using Rally.Geo;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.Roads
{
    /// <summary>
    /// The visible bridge structure of a tile's runs (bridges.js buildBridgeParts): per span a concrete deck slab under the
    /// road ribbon (out to <see cref="RoadConstants.DeckHalf"/>), a kerb beam and a steel guard rail on posts along both
    /// edges, piers down to the ground every ~30 m and an abutment wall at each end. One flat-shaded, vertex-coloured mesh
    /// (the house material: one draw call, casts shadows) in metres relative to the tile origin, and a second mesh of the
    /// solid parts for a MeshCollider: the rails (a band from just under the deck to above the rail, so a car on the deck
    /// is held but one in the river below passes under) and the piers and abutments.
    /// </summary>
    public static class BridgeMesh
    {
        public const float RailHeight = 0.85f, KerbHeight = 0.25f, KerbWidth = 0.45f;
        static readonly Color32 Concrete = new Color32(0x9a, 0x97, 0x8f, 255), ConcreteDark = new Color32(0x6a, 0x68, 0x63, 255),
            Rail = new Color32(0xc4, 0xc7, 0xc6, 255), Post = new Color32(0x77, 0x79, 0x7a, 255);

        [StructLayout(LayoutKind.Sequential)]
        internal struct Vertex { public float3 Pos; public float3 Normal; public Color32 Color; }

        internal sealed class Buf
        {
            public readonly ChunkList<Vertex> V = new ChunkList<Vertex>();
            public readonly ChunkList<int> I = new ChunkList<int>();

            /// <summary>One flat quad; the winding is chosen so its face looks along <paramref name="outward"/> (Unity: clockwise is front).</summary>
            public void Quad(float3 a, float3 b, float3 c, float3 d, float3 outward, Color32 col)
            {
                float3 n = math.normalizesafe(math.cross(b - a, c - a));
                if (math.dot(n, outward) < 0) { (b, d) = (d, b); n = -n; }
                int k = V.Count;
                V.Add(new Vertex { Pos = a, Normal = n, Color = col }); V.Add(new Vertex { Pos = b, Normal = n, Color = col });
                V.Add(new Vertex { Pos = c, Normal = n, Color = col }); V.Add(new Vertex { Pos = d, Normal = n, Color = col });
                I.Add(k); I.Add(k + 1); I.Add(k + 2); I.Add(k); I.Add(k + 2); I.Add(k + 3);
            }

            /// <summary>Oriented box: centre, unit along-direction (horizontal), half length / half width / half height.</summary>
            public void Box(float3 c, float2 t, float hl, float hw, float hh, Color32 col, Color32 under)
            {
                float3 T = new float3(t.x, 0, t.y) * hl, N = new float3(-t.y, 0, t.x) * hw, U = new float3(0, hh, 0);
                float3 P(int a, int b, int u) => c + T * a + N * b + U * u;
                Quad(P(-1, -1, 1), P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1), new float3(0, 1, 0), col);
                Quad(P(-1, -1, -1), P(1, -1, -1), P(1, 1, -1), P(-1, 1, -1), new float3(0, -1, 0), under);
                Quad(P(1, -1, -1), P(1, 1, -1), P(1, 1, 1), P(1, -1, 1), T, col);
                Quad(P(-1, -1, -1), P(-1, 1, -1), P(-1, 1, 1), P(-1, -1, 1), -T, col);
                Quad(P(-1, 1, -1), P(1, 1, -1), P(1, 1, 1), P(-1, 1, 1), N, col);
                Quad(P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1), P(-1, -1, 1), -N, col);
            }
        }

        /// <summary>Spans <c>[i0, i1]</c> of the run's samples flagged <see cref="RoadSample.Bridge"/>.</summary>
        public static List<BridgeSpan> Spans(List<RoadSample> s)
        {
            var spans = new List<BridgeSpan>();
            for (int i = 0; i < s.Count; i++)
            {
                if (!s[i].Bridge) continue;
                int j = i;
                while (j + 1 < s.Count && s[j + 1].Bridge) j++;
                if (j > i) spans.Add(new BridgeSpan(i, j));
                i = j;
            }
            return spans;
        }

        /// <summary>
        /// Build the drawn mesh (null without bridges) and the collider mesh (<paramref name="collider"/>, null without
        /// bridges) for a tile's runs. <paramref name="ground"/> is the natural ground the piers stand on. With
        /// <paramref name="own"/> a span is built only by the tile that holds its middle sample (RibbonMesh.Owns), not by
        /// both tiles whose padded runs reach it.
        /// </summary>
        public static Mesh Build(List<RoadPolyline> lines, Utm33 origin, Func<Utm33, float> ground, out Mesh collider, Bounds25833? own = null)
        {
            var draw = new Buf(); var solid = new Buf();
            var o = new double2(origin.E, origin.N);
            // Other roads' bands in 20 m cells (built at the first bridge): a deck's kerb and rail are left out where they stand on
            // another road at its height (Fåvang 2026-12-15, Tromsa bru: two link decks merging into the E6's deck, each with its rails
            // across the others' lanes: the road was blocked).
            Dictionary<(int, int), List<(int line, float2 a, float2 b, float ya, float yb, float half)>> bands = null;
            void Bands()
            {
                bands = new Dictionary<(int, int), List<(int, float2, float2, float, float, float)>>();
                for (int li = 0; li < lines.Count; li++)
                {
                    var ss = lines[li].Samples; if (ss == null) continue;
                    float fh = RoadConstants.FlatHalf(lines[li].Lanes.Half), dh = RoadConstants.DeckHalf(lines[li].Lanes.Half);
                    for (int i = 0; i + 1 < ss.Count; i++)
                    {
                        if (ss[i].Tunnel) continue;
                        float2 a = (float2)(ss[i].P - o), b = (float2)(ss[i + 1].P - o);
                        var e = (li, a, b, ss[i].RoadY, ss[i + 1].RoadY, ss[i].Bridge && ss[i + 1].Bridge ? dh : fh);
                        for (int gx = (int)math.floor(math.min(a.x, b.x) / 20); gx <= (int)math.floor(math.max(a.x, b.x) / 20); gx++)
                            for (int gy = (int)math.floor(math.min(a.y, b.y) / 20); gy <= (int)math.floor(math.max(a.y, b.y) / 20); gy++)
                            { if (!bands.TryGetValue((gx, gy), out var l)) bands[(gx, gy)] = l = new List<(int, float2, float2, float, float, float)>(); l.Add(e); }
                    }
                }
            }
            bool OnOtherRoad(int me, float2 q, float y)
            {
                if (bands == null) Bands();
                if (!bands.TryGetValue(((int)math.floor(q.x / 20), (int)math.floor(q.y / 20)), out var l)) return false;
                foreach (var (li, a, b, ya, yb, half) in l)
                {
                    if (li == me) continue;
                    var ab = b - a; float l2 = math.lengthsq(ab); float t = l2 > 1e-6f ? math.saturate(math.dot(q - a, ab) / l2) : 0;
                    if (math.distance(q, a + t * ab) < half - 0.3f && math.abs(math.lerp(ya, yb, t) - y) < RoadConstants.PassOver) return true;
                }
                return false;
            }
            bool DeckGoesOn(int me, double2 p)
            {
                for (int li = 0; li < lines.Count; li++)
                {
                    var ss = lines[li].Samples; if (li == me || ss == null || ss.Count < 2) continue;
                    if (ss[0].Bridge && ss[1].Bridge && math.distance(ss[0].P, p) < 0.5 || ss[ss.Count - 1].Bridge && ss[ss.Count - 2].Bridge && math.distance(ss[ss.Count - 1].P, p) < 0.5) return true;
                }
                return false;
            }
            // The road tubes in the tile: a deck over one is no thicker than there is room over its roof, and no pier or abutment goes down into it (owner
            // 2026-12-24, "no other graphics elements intersect the walls and space inside": Lysaker's decks hung 0.5 m into the tubes under them).
            var tubes = new List<(float2 a, float2 b, float ya, float yb, float half, float top)>();
            foreach (var l in lines)
                for (int i = 0; l.Samples != null && i + 1 < l.Samples.Count; i++)
                    if (l.Samples[i].Tunnel && l.Samples[i + 1].Tunnel)
                        tubes.Add(((float2)(l.Samples[i].P - o), (float2)(l.Samples[i + 1].P - o), l.Samples[i].RoadY, l.Samples[i + 1].RoadY, RoadConstants.TunnelHalf(l.Lanes.Half, l.Lanes.Tube) + RoadConstants.TunnelWallThick,
                            RoadConstants.TunnelCrown(l.Lanes.Half, l.Lanes.Tube) + RoadConstants.TunnelRoofThick(l.Lanes.Tube)));
            // The highest tube roof under a level (its road at least PassOver under it) within reach of p; −∞ for none.
            float RoofUnder(float2 p, float reach, float level)
            {
                float top = float.NegativeInfinity;
                foreach (var (a, b, ya, yb, half, crown) in tubes)
                {
                    var ab = b - a; float t = math.saturate(math.dot(p - a, ab) / math.max(1e-6f, math.lengthsq(ab)));
                    if (math.distance(p, a + ab * t) < half + reach && math.lerp(ya, yb, t) < level - RoadConstants.PassOver) top = math.max(top, math.lerp(ya, yb, t) + crown);
                }
                return top;
            }
            for (int lineIndex = 0; lineIndex < lines.Count; lineIndex++)
            {
                var line = lines[lineIndex];
                var s = line.Samples;
                if (s == null || s.Count < 2) continue;
                float W = RoadConstants.DeckHalf(line.Lanes.Half);
                bool registered = BridgePiers.For(line.Id, out var register) && register.Span / 22f > RoadConstants.DeckThickness;   // a long span has a girder under its slab
                foreach (var sp in Spans(s))
                {
                    if (!RibbonMesh.Owns(own, s[(sp.I0 + sp.I1) / 2].P)) continue;
                    float2 L(int i) => (float2)(s[i].P - o);
                    float Top(int i) => RoadConstants.DeckTop(s[i].RoadY);
                    float Under(int i) => tubes.Count == 0 ? Top(i) - RoadConstants.DeckThickness : math.clamp(RoofUnder(L(i), W, Top(i)), Top(i) - RoadConstants.DeckThickness, Top(i) - 0.1f);
                    float2 Tangent(int i)
                    {
                        float2 d = L(math.min(sp.I1, i + 1)) - L(math.max(sp.I0, i - 1));
                        return math.normalizesafe(d, new float2(0, 1));
                    }
                    float[] deep = null;
                    if (registered && BridgeTable.Of(line.Samples.ConvertAll(x => x.P)) == null)
                    {
                        deep = new float[sp.I1 - sp.I0 + 1];
                        for (int i = sp.I0; i <= sp.I1; i++) { var q = L(i); var side = Tangent(i); var n = new float2(-side.y, side.x) * W; float G(float2 at) => ground(new Utm33(origin.E + at.x, origin.N + at.y)); deep[i - sp.I0] = BridgePiers.Girder(register, Top(i), math.max(G(q), math.max(G(q + n), G(q - n)))); }
                        for (int i = 1; i < deep.Length; i++) deep[i] = math.min(deep[i], deep[i - 1] + 0.5f);   // no step where the bank falls away
                        for (int i = deep.Length - 2; i >= 0; i--) deep[i] = math.min(deep[i], deep[i + 1] + 0.5f);
                    }
                    float Bottom(int i) => deep == null || deep[i - sp.I0] < RoadConstants.DeckThickness + 0.05f ? Under(i) : math.max(Top(i) - deep[i - sp.I0], tubes.Count == 0 ? float.MinValue : RoofUnder(L(i), W, Top(i)));
                    // Deck slab: top, bottom and both faces between consecutive cross-sections, end caps at the abutments.
                    for (int i = sp.I0; i < sp.I1; i++)
                    {
                        float2 pa = L(i), pb = L(i + 1), ta = Tangent(i), tb = Tangent(i + 1);
                        float2 na = new float2(-ta.y, ta.x) * W, nb = new float2(-tb.y, tb.x) * W;
                        float ya = Top(i), yb = Top(i + 1);
                        float3 V(float2 p, float y) => new float3(p.x, y, p.y);
                        float3 up = new float3(0, 1, 0);
                        float2 seg = math.normalizesafe(pb - pa);
                        float3 left = new float3(-seg.y, 0, seg.x);
                        draw.Quad(V(pa - na, ya), V(pb - nb, yb), V(pb + nb, yb), V(pa + na, ya), up, Concrete);
                        float da = Under(i), db = Under(i + 1);
                        draw.Quad(V(pa - na, da), V(pb - nb, db), V(pb + nb, db), V(pa + na, da), -up, ConcreteDark);
                        draw.Quad(V(pa + na, da), V(pb + nb, db), V(pb + nb, yb), V(pa + na, ya), left, Concrete);
                        draw.Quad(V(pa - na, da), V(pb - nb, db), V(pb - nb, yb), V(pa - na, ya), -left, Concrete);
                        if (deep != null && (Bottom(i) < da - 0.05f || Bottom(i + 1) < db - 0.05f))
                        {
                            float2 ga = na * 0.6f, gb = nb * 0.6f; float ba = math.min(da, Bottom(i)), bb = math.min(db, Bottom(i + 1));
                            draw.Quad(V(pa - ga, ba), V(pb - gb, bb), V(pb + gb, bb), V(pa + ga, ba), -up, ConcreteDark);
                            draw.Quad(V(pa + ga, ba), V(pb + gb, bb), V(pb + gb, db), V(pa + ga, da), left, Concrete);
                            draw.Quad(V(pa - ga, ba), V(pb - gb, bb), V(pb - gb, db), V(pa - ga, da), -left, Concrete);
                        }
                        // Kerb beam, guard rail and a post at every sample, both sides.
                        float len = math.distance(pa, pb);
                        if (len < 1e-3f) continue;
                        float2 mid = (pa + pb) / 2;
                        float ym = (ya + yb) / 2;
                        for (int side = -1; side <= 1; side += 2)
                        {
                            float2 n = new float2(-seg.y, seg.x) * side;
                            if (OnOtherRoad(lineIndex, mid + n * (W - KerbWidth / 2), ym - RoadConstants.RoadLift)) continue;   // another road's lanes there
                            float2 kerb = mid + n * (W - KerbWidth / 2);
                            draw.Box(new float3(kerb.x, ym + KerbHeight / 2, kerb.y), seg, len / 2 + 0.01f, KerbWidth / 2, KerbHeight / 2, Concrete, ConcreteDark);
                            float2 r = mid + n * (W - 0.12f);
                            draw.Box(new float3(r.x, ym + RailHeight - 0.15f, r.y), seg, len / 2 + 0.02f, 0.06f, 0.15f, Rail, Rail);
                            float2 pp = pa + n * (W - 0.12f);
                            draw.Box(new float3(pp.x, ya + RailHeight / 2, pp.y), seg, 0.07f, 0.07f, RailHeight / 2, Post, Post);
                            // Solid band for the car: from 0.5 m under the deck top to 0.4 m over the rail, 0.3 m thick at the deck edge.
                            float2 c = mid + n * (W - 0.15f);
                            float y0 = ym - 0.5f, y1 = ym + RailHeight + 0.4f;
                            solid.Box(new float3(c.x, (y0 + y1) / 2, c.y), seg, len / 2 + 0.3f, 0.15f, (y1 - y0) / 2, Post, Post);
                        }
                    }
                    // A span end where the run is only cut (a tile or a lane-width change inside the deck: the deck goes on in the next run)
                    // gets no end face and no abutment wall: they stood across the road under the deck (Lillehammer 2026-12-16, the E6 under
                    // Gudbrandsdalsvegen's deck).
                    // Nor does an end where the next way's deck begins (a deck split into OSM ways stood on a wall in the fjord at every split:
                    // Hardangerbrua 2026-12-24, 222 m from its north end).
                    bool Cut(int i) => (i == 0 || i == s.Count - 1) && (!s[i].WayEnd || DeckGoesOn(lineIndex, s[i].P));
                    for (int end = 0; end < 2; end++)
                    {
                        int i = end == 0 ? sp.I0 : sp.I1;
                        if (Cut(i)) continue;
                        float2 p = L(i), t = Tangent(i), n = new float2(-t.y, t.x) * W;
                        float y = Top(i), d = Under(i);
                        float3 outward = new float3(t.x, 0, t.y) * (end == 0 ? -1 : 1);
                        draw.Quad(new float3(p.x - n.x, d, p.y - n.y), new float3(p.x + n.x, d, p.y + n.y), new float3(p.x + n.x, y, p.y + n.y), new float3(p.x - n.x, y, p.y - n.y), outward, Concrete);
                    }
                    // Piers (and the two abutment walls) from the deck's underside down into the ground.
                    for (int i = sp.I0; i <= sp.I1; i++)
                    {
                        bool isEnd = i == sp.I0 || i == sp.I1;
                        if (isEnd && Cut(i)) continue;
                        if (!s[i].Pier && !isEnd) continue;
                        float2 p = L(i), t = Tangent(i), n = new float2(-t.y, t.x) * W;
                        float bottom = isEnd ? Under(i) : Bottom(i);
                        Utm33 U(float2 q) => new Utm33(origin.E + q.x, origin.N + q.y);
                        float g = math.min(ground(U(p)), math.min(ground(U(p + n)), ground(U(p - n)))) - 1f;
                        if (tubes.Count > 0) g = math.max(g, RoofUnder(p, W, Top(i)));
                        if (bottom - g < 0.3f) continue;
                        float hl = isEnd ? 0.5f : 0.7f, hw = isEnd ? W : W * 0.55f;
                        var axis = s[i].PierAxis;
                        if (!isEnd && math.lengthsq(axis) > 0.5f)
                        {
                            // A wall parallel to the line under the span (Bridges.PierAxis), long enough to carry the deck's width.
                            hw = (float)Bridges.PierLength(axis, t, hw);
                            t = new float2(axis.y, -axis.x);   // Box's width runs along (-t.y, t.x) = axis
                        }
                        var c = new float3(p.x, (bottom + g) / 2, p.y);
                        draw.Box(c, t, hl, hw, (bottom - g) / 2, Concrete, ConcreteDark);
                        solid.Box(c, t, hl, hw, (bottom - g) / 2, Concrete, Concrete);
                    }
                }
            }
            collider = solid.V.Count > 0 ? ToMesh(solid, "BridgeSolids") : null;
            return draw.V.Count > 0 ? ToMesh(draw, "Bridges") : null;
        }

        internal static Mesh ToMesh(Buf b, string name) => ToMesh(b, null, name);

        /// <summary>One mesh (and both lists empty again), <paramref name="b"/> as submesh 0 and <paramref name="second"/> (when given) as submesh 1 (TunnelMesh: tubes, then galleries).</summary>
        internal static Mesh ToMesh(Buf b, Buf second, string name)
        {
            if (second != null)
            {
                int baseV = b.V.Count, baseI = b.I.Count;
                b.V.AddRange(second.V);
                for (int k = 0; k < second.I.Count; k++) b.I.Add(second.I[k] + baseV);
                second.V.Free(); second.I.Free();
                return ToMeshSplit(b, baseI, name);
            }
            return ToMeshSplit(b, b.I.Count, name);
        }

        static Mesh ToMeshSplit(Buf b, int split, string name)
        {
            var data = Mesh.AllocateWritableMeshData(1);
            var md = data[0];
            md.SetVertexBufferParams(b.V.Count,
                new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
                new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.Float32, 3),
                new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4));
            var vb = md.GetVertexData<Vertex>();
            b.V.CopyTo(vb);
            md.SetIndexBufferParams(b.I.Count, IndexFormat.UInt32);
            var ib = md.GetIndexData<uint>();
            for (int i = 0; i < b.I.Count; i++) ib[i] = (uint)b.I[i];
            md.subMeshCount = split < b.I.Count ? 2 : 1;
            md.SetSubMesh(0, new SubMeshDescriptor(0, split), MeshUpdateFlags.DontRecalculateBounds);
            if (split < b.I.Count) md.SetSubMesh(1, new SubMeshDescriptor(split, b.I.Count - split), MeshUpdateFlags.DontRecalculateBounds);
            var mesh = new Mesh { name = name };
            Mesh.ApplyAndDisposeWritableMeshData(data, mesh);
            mesh.RecalculateBounds();
            b.V.Free(); b.I.Free();
            return mesh;
        }
    }
}
