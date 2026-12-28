using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.World
{
    /// <summary>
    /// Procedural low-poly models of the OSM sights (tasks/plan_20261214_osm_features.md), written into one mesh per coarse tile for
    /// Rally/Sights: tile-local positions with absolute heights (minus the mesh's base), vertex colour (alpha: 0 plain, 1 a red aviation
    /// light, 0.5 a lighthouse lamp — both lit after dark by the shader), UV0 = a rotor vertex's hub (xyz) and 1 in w, UV1.x = the rotor
    /// axis' yaw, UV1.y its phase. The waterfall strips and mist go into a second mesh for Rally/Waterfall (UV0: across, along, kind).
    /// </summary>
    public sealed class SightMesh
    {
        readonly List<Vector3> pos = new List<Vector3>();
        readonly List<Vector3> nrm = new List<Vector3>();
        readonly List<Color> col = new List<Color>();
        readonly List<Vector4> uv0 = new List<Vector4>();
        readonly List<Vector2> uv1 = new List<Vector2>();
        readonly List<int> idx = new List<int>();
        Vector4 rotor; Vector2 rotorAxis;
        float rotorReach;   // the longest blade: a turning rotor leaves the bounds of its first pose by up to this

        /// <summary>The centres of the red aviation lights written (tile-local), for their glow sprites (<see cref="FinishGlow"/>).</summary>
        public readonly List<Vector3> Lights = new List<Vector3>();

        public int Vertices => pos.Count;
        public int Triangles => idx.Count / 3;
        /// <summary>Every triangle's corners (tests: what stands where).</summary>
        public IEnumerable<float3> Corners() { foreach (var p in pos) yield return p; }
        public void Clear() { pos.Clear(); nrm.Clear(); col.Clear(); uv0.Clear(); uv1.Clear(); idx.Clear(); Lights.Clear(); rotor = default; rotorAxis = default; rotorReach = 0; }

        /// <summary>Following parts turn about <paramref name="hub"/> on a horizontal axis looking along <paramref name="yaw"/> (until <see cref="EndRotor"/>).</summary>
        public void BeginRotor(float3 hub, float yaw, float phase) { rotor = new Vector4(hub.x, hub.y, hub.z, 1); rotorAxis = new Vector2(yaw, phase); }
        public void EndRotor() { rotor = default; rotorAxis = default; }

        void Tri(float3 a, float3 b, float3 c, Color colour)
        {
            var n = math.normalizesafe(math.cross(b - a, c - a), new float3(0, 1, 0));
            int i = pos.Count;
            pos.Add(a); pos.Add(b); pos.Add(c);
            for (int k = 0; k < 3; k++) { nrm.Add(n); col.Add(colour); uv0.Add(rotor); uv1.Add(rotorAxis); }
            idx.Add(i); idx.Add(i + 1); idx.Add(i + 2);
        }

        /// <summary>A quad a b c d (clockwise seen from its front, Unity's left-handed winding).</summary>
        public void Quad(float3 a, float3 b, float3 c, float3 d, Color colour) { Tri(a, b, c, colour); Tri(a, c, d, colour); }

        /// <summary>A frustum of <paramref name="sides"/> sides from <paramref name="foot"/> up <paramref name="height"/> m, radius r0 at the foot, r1 on top, with a top cap.</summary>
        public void Prism(float3 foot, float r0, float r1, float height, int sides, Color colour, float yaw = 0f, bool cap = true)
        {
            var top = foot + new float3(0, height, 0);
            for (int s = 0; s < sides; s++)
            {
                float a0 = yaw + s * 2 * math.PI / sides, a1 = yaw + (s + 1) * 2 * math.PI / sides;
                float3 d0 = new float3(math.sin(a0), 0, math.cos(a0)), d1 = new float3(math.sin(a1), 0, math.cos(a1));
                Quad(foot + d0 * r0, top + d0 * r1, top + d1 * r1, foot + d1 * r0, colour);
                if (cap) Tri(top, top + d1 * r1, top + d0 * r1, colour);
            }
        }

        /// <summary>A box: centre of its foot, half sizes (x across, z along <paramref name="yaw"/>), height.</summary>
        public void Box(float3 foot, float hx, float hz, float height, float yaw, Color colour)
        {
            float3 u = new float3(math.sin(yaw), 0, math.cos(yaw)) * hz, v = new float3(math.cos(yaw), 0, -math.sin(yaw)) * hx, up = new float3(0, height, 0);
            float3 a = foot - u - v, b = foot - u + v, c = foot + u + v, d = foot + u - v;
            Quad(a, a + up, b + up, b, colour);
            Quad(b, b + up, c + up, c, colour);
            Quad(c, c + up, d + up, d, colour);
            Quad(d, d + up, a + up, a, colour);
            Quad(a + up, d + up, c + up, b + up, colour);
            if (colour.a > 0.75f) Lights.Add(foot + new float3(0, height * 0.5f, 0));
        }

        /// <summary>
        /// The glow sprites of <see cref="Lights"/> for Rally/SightGlow: four vertices at each light's centre, normal.xy the corner
        /// (the shader opens the quad on screen, at least a few pixels wide, so a light reads at several km). Null without lights.
        /// </summary>
        public Mesh FinishGlow(string name)
        {
            if (Lights.Count == 0) return null;
            var p = new List<Vector3>(Lights.Count * 4); var n = new List<Vector3>(Lights.Count * 4); var t = new List<int>(Lights.Count * 6);
            foreach (var c in Lights)
            {
                int i = p.Count;
                p.Add(c); p.Add(c); p.Add(c); p.Add(c);
                n.Add(new Vector3(-1, -1, 0)); n.Add(new Vector3(-1, 1, 0)); n.Add(new Vector3(1, 1, 0)); n.Add(new Vector3(1, -1, 0));
                t.Add(i); t.Add(i + 1); t.Add(i + 2); t.Add(i); t.Add(i + 2); t.Add(i + 3);
            }
            var m = new Mesh { name = name };
            m.SetVertices(p); m.SetNormals(n); m.SetTriangles(t, 0);
            m.RecalculateBounds();
            var b = m.bounds; b.Expand(4f); m.bounds = b;
            m.UploadMeshData(true);
            return m;
        }

        public Mesh Finish(string name)
        {
            if (pos.Count == 0) return null;
            var m = new Mesh { name = name, indexFormat = pos.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            m.SetVertices(pos); m.SetNormals(nrm); m.SetColors(col); m.SetUVs(0, uv0); m.SetUVs(1, uv1);
            m.SetTriangles(idx, 0);
            m.RecalculateBounds();
            var b = m.bounds;
            b.Expand(rotorReach * 2f);
            m.bounds = b;
            m.UploadMeshData(true);
            return m;
        }

        // ---- models ----------------------------------------------------------------------------------------------------------

        public static readonly Color White = new Color(0.86f, 0.87f, 0.88f, 0), Concrete = new Color(0.62f, 0.62f, 0.60f, 0), Steel = new Color(0.45f, 0.47f, 0.50f, 0),
            Red = new Color(0.70f, 0.10f, 0.08f, 0), Dark = new Color(0.12f, 0.13f, 0.14f, 0), AviationRed = new Color(1f, 0.05f, 0.02f, 1f),
            Lamp = new Color(1f, 0.92f, 0.70f, 0.5f), SignBlue = new Color(0.05f, 0.24f, 0.55f, 0), SightBrown = new Color(0.36f, 0.20f, 0.10f, 0),
            Glass = new Color(0.20f, 0.26f, 0.30f, 0), Frame = new Color(0.30f, 0.31f, 0.32f, 0);

        /// <summary>
        /// A wind turbine: a white tapered tube to the hub, a nacelle, three blades turning (~14 rpm) in a rotor plane across
        /// <paramref name="windYaw"/>, a red light on the nacelle.
        /// </summary>
        public void Turbine(float3 foot, float hub, float rotorD, float windYaw, float phase)
        {
            float r0 = math.clamp(hub * 0.028f, 1.2f, 3.2f);
            Prism(foot - new float3(0, 1.5f, 0), r0, r0 * 0.55f, hub + 1.5f, 10, White);
            float3 f = new float3(math.sin(windYaw), 0, math.cos(windYaw));
            float nl = math.clamp(rotorD * 0.09f, 5f, 14f), nh = nl * 0.36f;
            Box(foot + new float3(0, hub - nh * 0.5f, 0) - f * nl * 0.25f, nh * 0.5f, nl * 0.5f, nh, windYaw, White);
            Box(foot + new float3(0, hub + nh * 0.5f, 0) - f * nl * 0.6f, 0.35f, 0.35f, 0.7f, windYaw, AviationRed);
            float3 hubP = foot + new float3(0, hub, 0) + f * (nl * 0.3f);
            BeginRotor(hubP, windYaw, phase);
            Prism(hubP - f * 0.5f - new float3(0, nh * 0.35f, 0), nh * 0.35f, nh * 0.1f, nh * 0.7f, 6, White);
            float R = rotorD * 0.5f;
            rotorReach = math.max(rotorReach, R);
            float3 side = new float3(math.cos(windYaw), 0, -math.sin(windYaw));
            for (int b = 0; b < 3; b++)
            {
                float a = b * 2 * math.PI / 3;
                float3 dir = math.cos(a) * new float3(0, 1, 0) + math.sin(a) * side;   // in the rotor plane
                float3 w = math.normalize(math.cross(dir, f));
                float c0 = math.max(1.2f, R * 0.07f), c1 = 0.35f;
                float3 p0 = hubP + dir * 1.5f, p1 = hubP + dir * R;
                Quad(p0 - w * c0, p1 - w * c1, p1 + w * c1, p0 + w * c0, White);
                Quad(p0 + w * c0, p1 + w * c1, p1 - w * c1, p0 - w * c0, White);   // both faces
            }
            EndRotor();
        }

        /// <summary>
        /// A turbine km away (<see cref="WindParks"/>), 36 corners: a three-sided tower that begins under the coarse far ground, three blades towards the eye (at the origin), a light. Nothing
        /// is thinner than about half a pixel at <paramref name="distance"/>, or the blades would flicker.
        /// </summary>
        public void FarTurbine(float3 foot, float hub, float rotorD, float windYaw, float phase, float distance)
        {
            float r0 = math.max(math.clamp(hub * 0.028f, 1.2f, 3.2f), distance * 0.0002f), R = rotorD * 0.5f, under = 40f;
            Prism(foot - new float3(0, under, 0), r0, math.max(r0 * 0.55f, distance * 0.00015f), hub + under, 3, White, 0f, false);
            float3 f = new float3(math.sin(windYaw), 0, math.cos(windYaw)), side = new float3(math.cos(windYaw), 0, -math.sin(windYaw)), hubP = foot + new float3(0, hub, 0) + f * (rotorD * 0.03f);
            Lights.Add(foot + new float3(0, hub + 3f, 0));
            BeginRotor(hubP, windYaw, phase);
            rotorReach = math.max(rotorReach, R);
            bool front = math.dot(f, hubP) < 0;   // the side of the rotor plane the eye is on
            for (int b = 0; b < 3; b++)
            {
                float a = b * 2 * math.PI / 3; float3 dir = math.cos(a) * new float3(0, 1, 0) + math.sin(a) * side, w = math.normalize(math.cross(dir, f));
                float c0 = math.max(math.max(1.2f, R * 0.07f), distance * 0.00015f), c1 = math.max(0.35f, distance * 0.0001f);
                float3 p1 = hubP + dir * R;
                if (front) Quad(hubP + w * c0, p1 + w * c1, p1 - w * c1, hubP - w * c0, White); else Quad(hubP - w * c0, p1 - w * c1, p1 + w * c1, hubP + w * c0, White);
            }
            EndRotor();
        }

        /// <summary>A guyed / lattice mast: a slim tapered square shaft, red and white bands from 100 m (marked obstacles), lights on top (and at half height from 105 m).</summary>
        public void Mast(float3 foot, float h, bool lit)
        {
            float r0 = math.clamp(h * 0.012f, 0.6f, 2.0f);
            if (h >= 100f)
            {
                int bands = 7;
                float step = (h + 1f) / bands;
                for (int b = 0; b < bands; b++)
                    Prism(foot + new float3(0, b * step - 1f, 0), math.lerp(r0, r0 * 0.5f, b / (float)bands), math.lerp(r0, r0 * 0.5f, (b + 1) / (float)bands), step, 4, b % 2 == 0 ? Red : White, math.PI / 4, b == bands - 1);
            }
            else Prism(foot - new float3(0, 1f, 0), r0, r0 * 0.45f, h + 1f, 4, Steel, math.PI / 4);
            if (lit)
            {
                Box(foot + new float3(0, h, 0), 0.3f, 0.3f, 0.6f, 0, AviationRed);
                if (h >= 105f) Box(foot + new float3(0, h * 0.5f, 0), r0 * 0.8f, r0 * 0.8f, 0.5f, 0, AviationRed);
            }
        }

        /// <summary>A tower: a concrete shaft; communication towers over 50 m carry a wider equipment ring at three quarters of their height.</summary>
        public void Tower(float3 foot, float h, bool communication, bool lit)
        {
            float r = math.clamp(h * 0.05f, 1.2f, 6f);
            Prism(foot - new float3(0, 1.5f, 0), r, r * 0.7f, h + 1.5f, 10, Concrete);
            if (communication && h > 50f) Prism(foot + new float3(0, h * 0.72f, 0), r * 1.6f, r * 1.6f, h * 0.07f, 10, White);
            if (lit) Box(foot + new float3(0, h, 0), 0.4f, 0.4f, 0.7f, 0, AviationRed);
        }

        /// <summary>A lighthouse: a white tapered tower with a red band, a lantern (lit after dark) and a dark cap.</summary>
        public void Lighthouse(float3 foot, float h)
        {
            float r = math.clamp(h * 0.14f, 1.2f, 3.5f);
            float body = h * 0.82f;
            Prism(foot - new float3(0, 1f, 0), r, r * 0.75f, body * 0.55f + 1f, 10, White, 0, false);
            Prism(foot + new float3(0, body * 0.55f, 0), r * 0.75f + (r * 0.25f) * 0f, r * 0.68f, body * 0.2f, 10, Red, 0, false);
            Prism(foot + new float3(0, body * 0.75f, 0), r * 0.68f, r * 0.62f, body * 0.25f, 10, White);
            Prism(foot + new float3(0, body, 0), r * 0.5f, r * 0.5f, h * 0.12f, 8, Lamp, 0, false);
            Prism(foot + new float3(0, body + h * 0.12f, 0), r * 0.6f, 0.1f, h * 0.06f + 0.4f, 8, Dark);
        }

        /// <summary>A piece of a dam's crest wall between two feet (heights each), <paramref name="width"/> m wide, standing <paramref name="up"/> m and reaching <paramref name="down"/> m into the ground.</summary>
        public void DamWall(float3 a, float3 b, float width, float up, float down)
        {
            float3 d = b - a; d.y = 0;
            float len = math.length(d);
            if (len < 0.1f) return;
            float3 n = new float3(d.z, 0, -d.x) / len * (width * 0.5f);
            float3 lo = new float3(0, -down, 0), hi = new float3(0, up, 0);
            Quad(a - n + lo, a - n + hi, b - n + hi, b - n + lo, Concrete);
            Quad(b + n + lo, b + n + hi, a + n + hi, a + n + lo, Concrete);
            Quad(a - n + hi, a + n + hi, b + n + hi, b - n + hi, Concrete);
            Quad(a + n + lo, a + n + hi, a - n + hi, a - n + lo, Concrete);
            Quad(b - n + lo, b - n + hi, b + n + hi, b + n + lo, Concrete);
        }

        /// <summary>A sign on a post: <paramref name="face"/> colour panel (w × h m) with a white inner panel, its face looking along <paramref name="yaw"/>.</summary>
        public void Sign(float3 foot, float yaw, float postH, float w, float h, Color face)
        {
            Prism(foot - new float3(0, 0.4f, 0), 0.045f, 0.04f, postH + 0.4f + h * 0.5f, 6, Steel);
            float3 f = new float3(math.sin(yaw), 0, math.cos(yaw)), s = new float3(math.cos(yaw), 0, -math.sin(yaw));
            float3 c = foot + new float3(0, postH, 0) + f * 0.06f;
            float3 up = new float3(0, h * 0.5f, 0), across = s * (w * 0.5f);
            // front (seen from the road along -f), back in grey
            Quad(c - across - up, c - across + up, c + across + up, c + across - up, face);
            Quad(c + across - up - f * 0.02f, c + across + up - f * 0.02f, c - across + up - f * 0.02f, c - across - up - f * 0.02f, Steel);
            float3 c2 = c + f * 0.005f;
            Quad(c2 - across * 0.55f - up * 0.55f, c2 - across * 0.55f + up * 0.55f, c2 + across * 0.55f + up * 0.55f, c2 + across * 0.55f - up * 0.55f, White);
        }

        /// <summary>A bus shelter (leskur): glass back and ends in a dark frame, a flat roof, open to the road (its front looks along <paramref name="yaw"/>).</summary>
        public void Shelter(float3 foot, float yaw)
        {
            const float L = 3.6f, D = 1.5f, H = 2.3f;
            float3 f = new float3(math.sin(yaw), 0, math.cos(yaw)), s = new float3(math.cos(yaw), 0, -math.sin(yaw));
            float3 back = foot - f * (D * 0.5f);
            Box(back - new float3(0, 0.2f, 0), L * 0.5f, 0.04f, H + 0.2f, yaw, Glass);
            Box(back + s * (L * 0.5f) + f * (D * 0.4f) - new float3(0, 0.2f, 0), 0.04f, D * 0.4f, H + 0.2f, yaw, Glass);
            Box(back - s * (L * 0.5f) + f * (D * 0.4f) - new float3(0, 0.2f, 0), 0.04f, D * 0.4f, H + 0.2f, yaw, Glass);
            Box(foot + new float3(0, H, 0), L * 0.55f, D * 0.6f, 0.12f, yaw, Frame);
            for (int k = -1; k <= 1; k += 2)
                Box(back + s * (k * L * 0.5f) - new float3(0, 0.2f, 0), 0.05f, 0.05f, H + 0.2f, yaw, Frame);
            Box(back + f * 0.35f + new float3(0, 0.45f, 0), L * 0.35f, 0.18f, 0.06f, yaw, Frame);   // the bench
        }
    }

    /// <summary>The waterfalls' mesh for Rally/Waterfall: strips along the streams and mist cards at their feet.</summary>
    public sealed class WaterfallMesh
    {
        readonly List<Vector3> pos = new List<Vector3>();
        readonly List<Vector3> nrm = new List<Vector3>();
        readonly List<Vector4> uv = new List<Vector4>();
        readonly List<int> idx = new List<int>();
        public int Vertices => pos.Count;
        /// <summary>The points (tile-local) and their UV0, for the tests and the survey.</summary>
        public IReadOnlyList<Vector3> Positions => pos;
        public IReadOnlyList<Vector4> Uvs => uv;
        public void Clear() { pos.Clear(); nrm.Clear(); uv.Clear(); idx.Clear(); }

        public const int Columns = 5;

        /// <summary>
        /// A strip along <paramref name="line"/> (top first), <see cref="Columns"/> points across, from <paramref name="top"/> m wide at its lip to <paramref name="foot"/> m;
        /// UV0 = (across 0..1, metres along, 0, seed). Rally/Waterfall lays every point on the drawn ground; the heights here are for the bounds and the tests.
        /// </summary>
        public void Strip(List<float3> line, float top, float foot, float seed, System.Func<float2, float> ground)
        {
            float along = 0;
            int i0 = pos.Count, n = line.Count;
            for (int i = 0; i < n; i++)
            {
                if (i > 0) along += math.distance(line[i - 1], line[i]);
                float2 d = math.normalizesafe(line[math.min(i + 2, n - 1)].xz - line[math.max(i - 2, 0)].xz, new float2(0, 1)), side = new float2(d.y, -d.x);
                float w = math.lerp(top, foot, i / math.max(1f, n - 1f));
                for (int c = 0; c < Columns; c++)
                {
                    float u = c / (Columns - 1f);
                    float2 q = line[i].xz + side * (u - 0.5f) * w;
                    pos.Add(new Vector3(q.x, ground(q), q.y)); nrm.Add(Vector3.up);
                    uv.Add(new Vector4(u, along, 0, seed));
                }
                if (i == 0) continue;
                for (int c = 0; c + 1 < Columns; c++)
                {
                    int a = i0 + (i - 1) * Columns + c;
                    idx.Add(a); idx.Add(a + 1); idx.Add(a + Columns + 1); idx.Add(a); idx.Add(a + Columns + 1); idx.Add(a + Columns);   // (Cull Off: one winding does)
                }
            }
        }

        /// <summary>Three mist cards at <paramref name="foot"/>, <paramref name="size"/> m, turned to the camera by the shader (normal.x: the size); UV0 = (u, v, 1, seed).</summary>
        public void Mist(float3 foot, float size, float seed)
        {
            for (int k = 0; k < 3; k++)
            {
                float a = (k / 3f + seed) * 2 * math.PI, s = size * (1f - 0.2f * k);
                var p = foot + new float3(math.cos(a), 0, math.sin(a)) * size * 0.18f;
                int i = pos.Count;
                for (int j = 0; j < 4; j++)
                {
                    pos.Add(p); nrm.Add(new Vector3(s, 0, 0));
                    uv.Add(new Vector4(j == 0 || j == 1 ? 0 : 1, j == 0 || j == 3 ? 0 : 1, 1, math.frac(seed + k * 0.37f)));
                }
                idx.Add(i); idx.Add(i + 1); idx.Add(i + 2); idx.Add(i); idx.Add(i + 2); idx.Add(i + 3);
            }
        }

        public Mesh Finish(string name)
        {
            if (pos.Count == 0) return null;
            var m = new Mesh { name = name, indexFormat = pos.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            m.SetVertices(pos); m.SetNormals(nrm); m.SetUVs(0, uv); m.SetTriangles(idx, 0);
            m.RecalculateBounds();
            var b = m.bounds; b.Expand(new Vector3(40, 120, 40)); m.bounds = b;   // laid on the drawn ground, the mist opened, in the shader
            m.UploadMeshData(true);
            return m;
        }
    }
}
