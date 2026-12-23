using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.World
{
    /// <summary>
    /// A brown trout (Salmo trutta) built in code, ~200 triangles, 1 m long along +z (scaled to the fish), y up, for Rally/Boats (vertex
    /// colour): olive-brown back, golden flanks, cream belly, dark spots over the lateral line and red ones along it, an adipose fin and a
    /// broad, hardly forked tail. <see cref="Build"/> bends the body sideways (a leaping fish bends to and fro). And the drop of a splash.
    /// Colours are given as seen (sRGB) and turned linear, as the shader takes them (lessons 2026-12-23).
    /// </summary>
    public static class TroutMesh
    {
        static Color Lin(float r, float g, float b) => new Color(math.pow(r / 255f, 2.2f), math.pow(g / 255f, 2.2f), math.pow(b / 255f, 2.2f));
        static readonly Color Back = Lin(92, 80, 44), Side = Lin(134, 113, 62), Flank = Lin(178, 149, 88), Belly = Lin(228, 212, 172), Dark = Lin(38, 30, 24), Red = Lin(182, 52, 34), Fin = Lin(120, 98, 56), Eye = Lin(18, 16, 14);
        // From the nose (z = +0.5) to the tail's root: z, half height, half width.
        static readonly float3[] Stations = { new float3(0.5f, 0.012f, 0.012f), new float3(0.44f, 0.052f, 0.036f), new float3(0.33f, 0.088f, 0.054f), new float3(0.15f, 0.112f, 0.062f), new float3(-0.05f, 0.108f, 0.058f), new float3(-0.22f, 0.078f, 0.040f), new float3(-0.36f, 0.047f, 0.021f), new float3(-0.41f, 0.046f, 0.012f) };
        const int Around = 10;

        /// <summary>The body's sideways bend: the tail swings most, the head a little the other way.</summary>
        static float3 Bend(float3 p, float bend) { float k = 0.25f - p.z; p.x += bend * (0.32f * k * k - 0.02f); return p; }

        public static Mesh Build(float bend)
        {
            var pos = new List<Vector3>(); var nor = new List<Vector3>(); var col = new List<Color>(); var idx = new List<int>();
            int n = Stations.Length;
            // Around: angle 0 at the back, half a turn at the belly. A row per colour band, so the flanks shade from olive to gold to cream.
            Color At(float a) { float up = math.cos(a); return up > 0.75f ? Back : up > 0.25f ? Side : up > -0.45f ? Flank : Belly; }
            float3 P(int i, float a) { var s = Stations[i]; return new float3(math.sin(a) * s.z, math.cos(a) * s.y, s.x); }
            for (int i = 0; i < n; i++)
                for (int k = 0; k < Around; k++)
                {
                    float a = 2f * math.PI * k / Around;
                    var s = Stations[i];
                    pos.Add(Bend(P(i, a), bend));
                    float slope = i == 0 ? 0.8f : i == n - 1 ? -0.2f : (Stations[i + 1].y - Stations[i - 1].y) / (Stations[i - 1].x - Stations[i + 1].x);
                    nor.Add(math.normalize(new float3(math.sin(a) / math.max(s.z, 0.01f), math.cos(a) / math.max(s.y, 0.01f), slope / math.max(s.y, 0.01f) * 0.5f)));
                    col.Add(At(a));
                }
            for (int i = 0; i + 1 < n; i++)
                for (int k = 0; k < Around; k++)
                {
                    int a = i * Around + k, b = i * Around + (k + 1) % Around, c = a + Around, d = b + Around;
                    idx.Add(a); idx.Add(b); idx.Add(c); idx.Add(b); idx.Add(d); idx.Add(c);
                }
            void Tri(float3 a, float3 b, float3 c, float3 normal, Color k)
            {
                int i = pos.Count;
                // Front faces look along the normal (Unity: clockwise); the shader turns a back face's normal round.
                if (math.dot(math.cross(b - a, c - a), normal) < 0) (b, c) = (c, b);
                foreach (var p in new[] { a, b, c }) { pos.Add(Bend(p, bend)); nor.Add(math.normalize(normal)); col.Add(k); idx.Add(i++); }
            }
            void FinQuad(float3 a, float3 b, float3 c, float3 d) { var m = math.cross(b - a, c - a); if (math.lengthsq(m) < 1e-12f) m = new float3(1, 0, 0); m *= 1e3f; Tri(a, b, c, m, Fin); Tri(a, c, d, m, Fin); }
            FinQuad(new float3(0, 0.044f, -0.40f), new float3(0, 0.105f, -0.5f), new float3(0, 0, -0.485f), new float3(0, 0, -0.40f));          // tail, upper and lower lobe
            FinQuad(new float3(0, -0.044f, -0.40f), new float3(0, -0.105f, -0.5f), new float3(0, 0, -0.485f), new float3(0, 0, -0.40f));
            FinQuad(new float3(0, 0.108f, 0.10f), new float3(0, 0.185f, 0.03f), new float3(0, 0.155f, -0.05f), new float3(0, 0.104f, -0.05f));   // dorsal
            FinQuad(new float3(0, 0.066f, -0.25f), new float3(0, 0.098f, -0.30f), new float3(0, 0.082f, -0.31f), new float3(0, 0.056f, -0.29f)); // adipose
            FinQuad(new float3(0, -0.074f, -0.22f), new float3(0, -0.140f, -0.28f), new float3(0, -0.10f, -0.31f), new float3(0, -0.056f, -0.30f)); // anal
            foreach (float s in new[] { -1f, 1f })
            {
                FinQuad(new float3(0.030f * s, -0.075f, 0.30f), new float3(0.085f * s, -0.125f, 0.20f), new float3(0.06f * s, -0.115f, 0.17f), new float3(0.034f * s, -0.082f, 0.24f));   // pectoral
                FinQuad(new float3(0.022f * s, -0.100f, 0.00f), new float3(0.055f * s, -0.150f, -0.08f), new float3(0.035f * s, -0.135f, -0.10f), new float3(0.022f * s, -0.098f, -0.06f));   // pelvic
                Spot(0.415f, 1.25f, s, 0.011f, Eye);
                for (int i = 0; i < 13; i++)   // dark over the lateral line
                    Spot(0.34f - i * 0.056f, 0.55f + 0.62f * math.frac(i * 0.618f), s, 0.0085f + 0.003f * math.frac(i * 0.37f), Dark);
                for (int i = 0; i < 6; i++) Spot(0.24f - i * 0.095f, 1.5f + 0.25f * math.frac(i * 0.618f), s, 0.0085f, Red);   // red along it
            }
            // A round-ish spot of two triangles just over the skin.
            void Spot(float z, float a, float s, float r, Color k)
            {
                int i = 0; while (i + 2 < n && Stations[i + 1].x > z) i++;
                float t = math.saturate((Stations[i].x - z) / (Stations[i].x - Stations[i + 1].x));
                var st = math.lerp(Stations[i], Stations[i + 1], t);
                float3 On(float az, float zz) => new float3(math.sin(az) * s * st.z * 1.06f, math.cos(az) * st.y * 1.03f, zz);
                var m = new float3(s * math.sin(a) / st.z, math.cos(a) / st.y, 0);
                float da = r / math.max(st.y, 0.02f);
                Tri(On(a - da, z), On(a, z - r * 1.2f), On(a + da, z), m, k); Tri(On(a - da, z), On(a + da, z), On(a, z + r * 1.2f), m, k);
            }
            var mesh = new Mesh { name = "Trout", indexFormat = IndexFormat.UInt16 };
            mesh.SetVertices(pos); mesh.SetNormals(nor); mesh.SetColors(col); mesh.SetTriangles(idx, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>A drop of water: an octahedron of unit radius, near white.</summary>
        public static Mesh Drop()
        {
            var v = new[] { Vector3.up, Vector3.right, Vector3.forward, Vector3.left, Vector3.back, Vector3.down };
            var c = new Color[6]; for (int i = 0; i < 6; i++) c[i] = Lin(214, 226, 232);
            var m = new Mesh { name = "TroutDrop" };
            m.SetVertices(v); m.SetNormals(v); m.SetColors(c);
            m.SetTriangles(new[] { 0, 2, 1, 0, 3, 2, 0, 4, 3, 0, 1, 4, 5, 1, 2, 5, 2, 3, 5, 3, 4, 5, 4, 1 }, 0);
            m.RecalculateBounds();
            return m;
        }
    }
}
