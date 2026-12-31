using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Rally.Core;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.World
{
    /// <summary>
    /// The wing walls of the tunnel portals (2026-12-27, Tåsentunnelen's western mouth: sky and water through the ground beside the portal). On the 8 m grid, all the ground most of the country has, the
    /// terrain climbs from the road's cutting to the rock over up to a cell in front of a portal. It is cut away over the road there (<see cref="TileWorld.UpdateTunnelHoles"/>), and where the ground at
    /// the cut's side stands over the road one looked in under it. A concrete wall closes each side now, from the portal's collar out to where the cut ends, as high as the ground behind it and no
    /// higher: none where the ground is flat, none in another road's lane. Where a slip road runs up beside the mouth the cut ends at that road's edge: nothing is cut away under a road.
    /// </summary>
    public sealed class PortalWings
    {
        /// <summary>Walls are built this near the camera (m): further off a cut's side is a few pixels.</summary>
        public const float Near = 700f;
        /// <summary>The cut's end from the portal; a wall point every <see cref="Step"/> m; how far the wall goes over the ground, a kerb that also covers the coarser rings; its thickness.</summary>
        public const float Out = TileWorld.PortalHoleOut + TileWorld.TunnelHoleOverlap, Step = 0.5f, Lip = 0.15f, Thick = 0.3f;
        /// <summary>A wall stands this far off the road's shoulder, and at most this far outside the tube's inside: the face (2.5 m) covers it there.</summary>
        public const float Clear = 0.15f, Wider = 2f;
        /// <summary>The terrain shader cuts from this far over a hole's floor (TunnelClip); beside the road's surface, up to the wall, the cut begins <see cref="LowCut"/> over the road, more on a banked one,
        /// whose edge is that much higher: no knee-high kerb where the ground is as good as level. Under the surface itself it begins well below (<see cref="Mouth.UnderRoad"/>).</summary>
        public const float ShaderCut = 0.25f, LowCut = 0.2f;

        /// <summary>A portal's cut over its approach: the portal and the way out (world xz), the road there and its rise per metre out, how far the cut goes to the left and right of the way out, the tube's inside, the cut's top.</summary>
        public struct Mouth
        {
            public float2 At, Dir; public float Y, Rise, Left, Right, Inside, Top, Cut, Ribbon;
            public float2 Nrm => new float2(-Dir.y, Dir.x);
            /// <summary>The road's surface height <paramref name="t"/> m out.</summary>
            public float Road(float t) => Y + Rise * t + RoadConstants.RoadLift;
            /// <summary>The cut as the terrain shader takes it, which reaches TunnelHoleOverlap past both ends of a piece: at the portal itself the tube's inside (the collar and its face stand round it), and
            /// from the face out to where the cut ends.</summary>
            public (Vector4 a, Vector4 b) MouthHole => (Piece(0, 0.01f, 0), new Vector4(Road(0), Road(0), Inside, Top));
            public (Vector4 a, Vector4 b) RoadHole => (Piece(2 * TileWorld.TunnelHoleOverlap, TileWorld.PortalHoleOut, (Left - Right) / 2), new Vector4(Road(2 * TileWorld.TunnelHoleOverlap) + Cut - ShaderCut, Road(TileWorld.PortalHoleOut) + Cut - ShaderCut, (Left + Right) / 2, Top + ShaderCut - Cut));
            /// <summary>Under the road's own surface out there, from well below it: the ground's last few centimetres over it showed as a green line across the lane.</summary>
            public (Vector4 a, Vector4 b) UnderRoad => (Piece(2 * TileWorld.TunnelHoleOverlap, TileWorld.PortalHoleOut, 0), new Vector4(Road(2 * TileWorld.TunnelHoleOverlap) - 0.6f, Road(TileWorld.PortalHoleOut) - 0.6f, Ribbon, 1.2f));
            Vector4 Piece(float from, float to, float lat) { float2 a = At + Nrm * lat + Dir * from, b = At + Nrm * lat + Dir * to; return new Vector4(a.x, a.y, b.x, b.y); }
        }

        /// <summary>
        /// The cut in front of a portal at <paramref name="at"/>: as wide as the tube inside, and as its road with its shoulders, which widens on the way out, so that no wall stands on it; but no wider than to
        /// the edge of another road that runs higher up beside it, and always over its own road's <paramref name="flat"/>. No <paramref name="roads"/>: the plain cut, far off.
        /// </summary>
        public static Mouth MouthAt(IRoadQuery roads, float2 at, float2 dir, float y, float inside, float flat, float top)
        {
            var m = new Mouth { At = at, Dir = dir, Y = y, Inside = inside, Left = inside, Right = inside, Top = top, Cut = LowCut, Ribbon = 0.1f };
            if (roads == null) return m;
            long own = 0;
            if (roads.Nearest(FloatingOrigin.ToUtm(at + dir * Out), 4, RoadLayer.Ground, out var road) && math.abs(road.RoadY - y) < RoadConstants.PassOver) { m.Rise = (road.RoadY - y) / Out; own = road.Id; m.Cut += math.abs(road.Bank) * inside; }
            float ribbon = float.PositiveInfinity;
            for (float t = TileWorld.TunnelHoleOverlap; t <= Out + 0.01f; t += 2f)
                if (roads.Nearest(FloatingOrigin.ToUtm(at + dir * t), 4, RoadLayer.Ground, out var r) && math.abs(r.RoadY - (y + m.Rise * t)) < 1f)
                {
                    float mid = math.dot(FloatingOrigin.ToWorldXZ(new Utm33(r.Point.x, r.Point.y)) - at, m.Nrm), half = RoadConstants.FlatHalf(r.Half) + Clear;
                    m.Left = math.clamp(mid + half, m.Left, inside + Wider); m.Right = math.clamp(half - mid, m.Right, inside + Wider);
                    ribbon = math.min(ribbon, r.Half - math.abs(mid));   // (the carriageway only: under the shoulder's ragged edge one saw through, Ekeberg 2026-12-28)
                }
            if (ribbon < 100f) m.Ribbon = math.max(0.1f, ribbon);
            for (int side = -1; side <= 1; side += 2)
                for (float t = 0.5f; t <= Out; t += 2f)
                {
                    var q = at + dir * t + m.Nrm * side * ((side > 0 ? m.Left : m.Right) + 1f);
                    if (!roads.Nearest(FloatingOrigin.ToUtm(q), 8, RoadLayer.Ground, out var o) || o.Id == own || o.RoadY - (y + m.Rise * t) < 0.5f || o.RoadY > y + top) continue;
                    float edge = math.dot(FloatingOrigin.ToWorldXZ(new Utm33(o.Point.x, o.Point.y)) - at, m.Nrm * side) - RoadConstants.FlatHalf(o.Half);
                    if (side > 0) m.Left = math.min(m.Left, math.max(edge, flat)); else m.Right = math.min(m.Right, math.max(edge, flat));
                }
            return m;
        }

        /// <summary>
        /// The wall's points along one side (+1 left of the way out, −1 right): from the collar's inner wall in to the cut's edge where that is nearer, then out along it, and at the cut's end in over the
        /// road's edge as far as ground is cut there; each with the road beside it and
        /// the wall's top, the drawn ground just behind (the higher of the 2 and the 4 m ring's; <paramref name="mask"/>: the carve's, 1 on a road, where the wall has no lip). Top NaN: no wall there; none on a road or a path, and none higher than one over it (<paramref name="onRoad"/>: point, foot, top → top).
        /// </summary>
        public static void Points(in Mouth m, int side, Func<float2, float> ground, Func<float2, float> mask, List<(float2 at, float road, float top)> into, Func<float2, float, float, float> onRoad = null)
        {
            into.Clear();
            float edge = side > 0 ? m.Left : m.Right, from = TileWorld.TunnelHoleOverlap;
            var mouth = m;
            void Add(float t, float lat, float2 behind)
            {
                float2 at = mouth.At + mouth.Dir * t + mouth.Nrm * side * lat, b = at + behind * 0.2f;
                float road = mouth.Road(t), g = math.max(Clipmap.DrawnHeight(b, 2f, ground, mask), Clipmap.DrawnHeight(b, 4f, ground, mask));
                g = math.max(g, Clipmap.DrawnHeight(at, 2f, ground, mask));
                float top = g <= road + mouth.Cut - 0.02f ? float.NaN : math.min(g + (mask(b) > 0.9f ? 0f : Lip), road + mouth.Top);
                if (!float.IsNaN(top) && onRoad != null) { top = onRoad(at, road, top); if (!float.IsNaN(top)) top = onRoad(at + behind * Thick, road, top); }
                into.Add((at, road, top));
            }
            for (float lat = m.Inside; lat > edge + 0.05f; lat -= Step) Add(from, lat, m.Dir);
            for (float t = from; t < Out + 0.01f; t += Step) Add(t, edge, m.Nrm * side);
            for (float lat = edge - Step; lat > 0 && !float.IsNaN(into[into.Count - 1].top); lat -= Step) Add(Out, lat, m.Dir);
        }

        /// <summary>As the tubes' own mesh (Roads.BridgeMesh.ToMesh, which this assembly does not see): 20 bytes, the normal as SNorm8, and in a stream of its own the ground's height over the vertex.</summary>
        [StructLayout(LayoutKind.Sequential)]
        struct Packed { public float3 Pos; public uint Normal; public Color32 Color; }
        static readonly VertexAttributeDescriptor[] Layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3), new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.SNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4), new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 1, 1),
        };
        /// <summary>Never hidden by the ground (Roads.TunnelMesh.NeverHidden).</summary>
        const float NeverHidden = 1e6f;
        readonly List<Packed> v = new List<Packed>();
        readonly List<float> over = new List<float>();
        readonly List<ushort> tris = new List<ushort>();
        readonly List<(float2 at, float road, float top)> points = new List<(float2, float, float)>();
        Mesh mesh; Material material;
        /// <summary>The walls as drawn, world space; null for none (surveys).</summary>
        public Mesh Drawn => any ? mesh : null;
        bool any; float sum;
        /// <summary>As the portal's collar and face (Roads.TunnelMesh); alpha 0: lit as outside.</summary>
        static readonly Color32 Concrete = new Color32(0x74, 0x72, 0x6d, 0);

        public void Update(List<Mouth> mouths, Func<float2, float> ground, Func<float2, float> mask, Func<float2, float, float, float> onRoad)
        {
            if (mouths.Count == 0) { any = false; return; }
            v.Clear(); over.Clear(); tris.Clear();
            foreach (var m in mouths)
                for (int side = -1; side <= 1; side += 2)
                {
                    Points(m, side, ground, mask, points, onRoad);
                    for (int i = 0; i + 1 < points.Count; i++)
                    {
                        var (a, ra, ta) = points[i]; var (b, rb, tb) = points[i + 1];
                        if (float.IsNaN(ta) && float.IsNaN(tb)) continue;
                        if (float.IsNaN(ta)) ta = ra; if (float.IsNaN(tb)) tb = rb;   // the wall runs out into the road's level
                        float2 d = math.normalizesafe(b - a), to = new float2(-d.y, d.x) * side;   // behind the wall
                        if (math.dot(to, m.Nrm * side) + math.dot(to, m.Dir) < 0) to = -to;   // (out of the cut: to the side, or on along the road)
                        float3 P(float2 p, float y) => new float3(p.x, y, p.y);
                        Quad(P(a, ra - 0.6f), P(b, rb - 0.6f), P(b, tb), P(a, ta), P(-to, 0));
                        Quad(P(a, ta), P(b, tb), P(b + to * Thick, tb), P(a + to * Thick, ta), new float3(0, 1, 0));
                        Quad(P(a + to * Thick, ta - 0.8f), P(b + to * Thick, tb - 0.8f), P(b + to * Thick, tb), P(a + to * Thick, ta), P(to, 0));
                    }
                }
            int nv = v.Count; any = nv > 0; if (!any) return;
            float now = nv; foreach (var q in v) now += q.Pos.x * 0.37f + q.Pos.y * 1.7f + q.Pos.z * 0.61f;
            if (now == sum && mesh != null) return;
            sum = now;
            if (mesh == null) { mesh = new Mesh { name = "Portal wings" }; mesh.MarkDynamic(); }
            mesh.Clear(); mesh.SetVertexBufferParams(nv, Layout); mesh.SetVertexBufferData(v, 0, 0, nv, 0); mesh.SetVertexBufferData(over, 0, 0, nv, 1);
            mesh.SetTriangles(tris, 0); mesh.RecalculateBounds();
        }

        static readonly int[] Two = { 0, 1, 2, 0, 2, 3 };
        void Quad(float3 a, float3 b, float3 d, float3 e, float3 outward)
        {
            float3 nr = math.normalizesafe(math.cross(b - a, d - a)); if (math.lengthsq(nr) < 0.5f) nr = math.normalizesafe(math.cross(d - a, e - a));
            if (math.dot(nr, outward) < 0) { (b, e) = (e, b); nr = -nr; }
            int k = v.Count; if (k + 4 > ushort.MaxValue) return;
            var t = (int3)math.round(nr * 127f); uint n = (uint)(t.x & 255) | (uint)(t.y & 255) << 8 | (uint)(t.z & 255) << 16;
            void Add(float3 p) { v.Add(new Packed { Pos = p, Normal = n, Color = Concrete }); over.Add(NeverHidden); }
            Add(a); Add(b); Add(d); Add(e);
            foreach (int i in Two) tris.Add((ushort)(k + i));
        }

        public void Render()
        {
            if (!any || mesh == null) return;
            if (material == null) { var shader = Resources.Load<Shader>("Tunnel/Tunnel"); if (shader == null) { any = false; return; } material = new Material(shader) { name = "Portal wings" }; }
            Graphics.RenderMesh(new RenderParams(material) { worldBounds = mesh.bounds, receiveShadows = true, shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On }, mesh, 0, Matrix4x4.identity);
        }

        public void Dispose() { if (mesh != null) RallyObjects.Destroy(mesh); if (material != null) RallyObjects.Destroy(material); mesh = null; material = null; any = false; }
    }
}
