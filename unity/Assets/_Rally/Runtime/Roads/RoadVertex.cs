using System.Collections.Generic;
using System.Runtime.InteropServices;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.Roads
{
    /// <summary>
    /// A road vertex as the graphics card holds it: 32 bytes (the plain floats RibbonMesh writes are 56; central Oslo's 0.93 M road vertices
    /// took 52 MB). Rally/Road's RoadVertex() is the shader's twin of <see cref="Unpack"/>: change both together.
    /// <para>The position and the metres along the road stay floats: seams between tiles and the dashes must not move.</para>
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct RoadVertex
    {
        public float3 Pos;
        /// <summary>UV0.y.</summary>
        public float Along;
        /// <summary>The normal's x and z (SNorm16); y is the rest of its length, never down.</summary>
        public short Nx, Nz;
        /// <summary>UV0.x (<see cref="Metres"/>); the half width × 512 in 14 bits, over it the two low bits of the tunnel light.</summary>
        public ushort Across, Half;
        /// <summary>UV2 (<see cref="Mouth"/>, on a junction polygon <see cref="Metres"/>).</summary>
        public ushort MouthNeg, MouthPos;
        /// <summary>The marking code in 11 bits, over it the high five bits of the tunnel light; UV3: the layer in the low byte, the cover in the high one.</summary>
        public ushort Code, Layer;

        public const int Stride = 32;
        /// <summary>The largest half width (m), marking code and layer the format holds.</summary>
        public const float HalfMost = 16383 / 512f;
        public const int CodeMost = 2047, LayerMost = 255;
        /// <summary>The largest round trip errors: metres near 0 (to 16 m) and further out (to 271 m), a mouth value where the edge line and
        /// shoulder read it (to 1.25) and further out, the half width, the tunnel light and the cover.</summary>
        public const float NearErr = 0.5f / 1024, FarErr = 0.5f / 64, MouthErr = 0.5f / 2048, MouthFarErr = 0.5f / 10, HalfErr = 0.5f / 512, InsideErr = 0.9f / 126, CoverErr = 0.02f;
        const float MouthNear = 1.25f;
        const int Junction = 127;   // the tunnel light's value for a junction polygon (UV1.y < 0)

        public static readonly VertexAttributeDescriptor[] Layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 1),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.SNorm16, 2),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord2, VertexAttributeFormat.UNorm16, 2),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord3, VertexAttributeFormat.UNorm16, 4),
        };

        public static RoadVertex Pack(float3 pos, float3 normal, float2 uv, float2 uv1, float2 uv2, float2 uv3)
        {
            float code = math.floor(uv1.x / 16 + 1e-4f);
            bool junction = uv1.y < 0;
            // Light over 0 stays over 0 (the shader's InTube), and a cover its side of 0.
            int light = junction ? Junction : uv1.y <= 0 ? 0 : math.clamp((int)math.round(uv1.y / 0.9f * 126), 1, 126);
            int c = (int)code, half = (int)math.clamp(math.round((uv1.x - 16 * code) * 512), 0, 16383);
            float cov = uv3.y;
            int cover = cov > 2.01f ? 200 + math.min((int)math.round(cov), 55) : cov > 0 ? math.clamp((int)math.round(cov * 50), 1, 100) + 100 : math.clamp((int)math.round(cov * 50), -100, 0) + 100;
            return new RoadVertex
            {
                Pos = pos, Along = uv.y,
                Nx = (short)math.round(math.clamp(normal.x, -1, 1) * 32767), Nz = (short)math.round(math.clamp(normal.z, -1, 1) * 32767),
                Across = Metres(uv.x), Half = (ushort)(half | (light & 3) << 14),
                MouthNeg = junction ? Metres(uv2.x) : Mouth(uv2.x), MouthPos = junction ? Metres(uv2.y) : Mouth(uv2.y),
                Code = (ushort)(math.min(c, CodeMost) | (light >> 2) << 11),
                Layer = (ushort)((int)math.clamp(math.round(uv3.x), 0, LayerMost) | cover << 8),
            };
        }

        public void Unpack(out float3 normal, out float2 uv, out float2 uv1, out float2 uv2, out float2 uv3)
        {
            float x = Nx / 32767f, z = Nz / 32767f;
            normal = new float3(x, math.sqrt(math.max(1 - x * x - z * z, 0)), z);
            uv = new float2(Metres(Across), Along);
            int light = Half >> 14 | (Code >> 11) << 2, cover = Layer >> 8;
            uv1 = new float2((Half & 16383) / 512f + 16 * (Code & CodeMost), light == Junction ? -1 : light / 126f * 0.9f);
            uv2 = light == Junction ? new float2(Metres(MouthNeg), Metres(MouthPos)) : new float2(Mouth(MouthNeg), Mouth(MouthPos));
            uv3 = new float2(Layer & 255, cover > 200 ? cover - 200 : (cover - 100) / 50f);
        }

        /// <summary>Metres either side of 0: steps of 1 mm to 16 m, of 16 mm to 271 m.</summary>
        static ushort Metres(float m)
        {
            float a = math.abs(m);
            int k = math.min((int)math.round(a <= 16 ? a * 1024 : 16384 + (a - 16) * 64), 32767);
            return (ushort)(32768 + (m < 0 ? -k : k));
        }

        static float Metres(ushort v) { int k = v - 32768, a = math.abs(k); float m = a <= 16384 ? a / 1024f : 16 + (a - 16384) / 64f; return k < 0 ? -m : m; }

        /// <summary>A ribbon's mouth: the edge line's mode in 3 bits, the value in 13: fine to 1.25 (the mouth ends at 1), coarse past it (60 and 99 are only "far").</summary>
        static ushort Mouth(float m)
        {
            float mode = math.clamp(math.round(m / RibbonMesh.MouthModeStep), 0, 7); m -= RibbonMesh.MouthModeStep * mode;
            float a = math.abs(m);
            int k = math.min((int)math.round(a <= MouthNear ? a * 2048 : 2560 + (a - MouthNear) * 10), 4095);
            return (ushort)(4096 + (m < 0 ? -k : k) | (int)mode << 13);
        }

        static float Mouth(ushort v)
        {
            int k = (v & 8191) - 4096, a = math.abs(k); float m = a <= 2560 ? a / 2048f : MouthNear + (a - 2560) / 10f;
            return (k < 0 ? -m : m) + RibbonMesh.MouthModeStep * (v >> 13);
        }

        /// <summary>A road mesh's plain values again (surveys and tests in the editor; the player's meshes are not readable). Any other mesh's as they are.</summary>
        public static Vector2[] UVs(Mesh mesh, int channel)
        {
            if (!Is(mesh)) { var l = new List<Vector2>(); mesh.GetUVs(channel, l); return l.ToArray(); }
            var r = new Vector2[mesh.vertexCount];
            using (var data = Mesh.AcquireReadOnlyMeshData(mesh))
            {
                var v = data[0].GetVertexData<RoadVertex>();
                for (int i = 0; i < r.Length; i++) { v[i].Unpack(out _, out var a, out var b, out var c, out var d); r[i] = channel == 0 ? a : channel == 1 ? b : channel == 2 ? c : d; }
            }
            return r;
        }

        public static Vector3[] Normals(Mesh mesh)
        {
            if (!Is(mesh)) return mesh.normals;
            var r = new Vector3[mesh.vertexCount];
            using (var data = Mesh.AcquireReadOnlyMeshData(mesh))
            {
                var v = data[0].GetVertexData<RoadVertex>();
                for (int i = 0; i < r.Length; i++) { v[i].Unpack(out var n, out _, out _, out _, out _); r[i] = n; }
            }
            return r;
        }

        static bool Is(Mesh mesh) => mesh.GetVertexAttributeFormat(VertexAttribute.TexCoord3) == VertexAttributeFormat.UNorm16 && mesh.GetVertexBufferStride(0) == Stride;
    }
}
