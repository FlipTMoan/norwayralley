using System.Collections.Generic;
using Rally.Core;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.World
{
    /// <summary>
    /// What Rally/House has to know of each face (UV1 and UV2 in House.shader's head): eight floats that are the same at a face's four and
    /// more corners, so they lie once in a small texture instead of 24 bytes at every vertex (48 a vertex before). A row is two texels,
    /// exact floats; the vertex holds the row's number in the normal's and the colour's spare bytes (<see cref="Low"/>, <see cref="High"/>;
    /// the shader's twin is FaceRow()). One table a mesh, in the mesh's own copy of the house material.
    /// </summary>
    public sealed class HouseFaces
    {
        /// <summary>Texels in a line (two a row) and the rows a vertex can name: the normal's byte has 255 values (−128 reads as −127).</summary>
        public const int Width = 512, Most = 255 * 256;
        static readonly int TableId = Shader.PropertyToID("_Faces");

        public readonly Texture2D Table;
        Material drawn;

        public HouseFaces(ChunkList<float4> texels)
        {
            int lines = math.max(1, (texels.Count + Width - 1) / Width);
            Table = new Texture2D(Width, lines, TextureFormat.RGBAFloat, false, true) { name = "House faces", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            var to = Table.GetRawTextureData<float4>();
            for (int i = 0; i < to.Length; i++) to[i] = i < texels.Count ? texels[i] : float4.zero;
            Table.Apply(false, !Application.isEditor);   // the editor's tests read it back
        }

        public static uint Low(int row) => (uint)(row % 255 - 127) & 0xff;
        public static byte High(int row) => (byte)(row / 255);
        public static int Row(float normalW, float colourA) => (int)math.round(normalW * 127) + 127 + 255 * (int)math.round(colourA * 255);

        /// <summary><paramref name="house"/> with this table (a material without one, the fallback, as it is).</summary>
        public Material With(Material house)
        {
            if (house == null || !house.HasProperty(TableId)) return house;
            if (drawn == null) { drawn = new Material(house) { name = house.name }; drawn.SetTexture(TableId, Table); }
            return drawn;
        }

        public void Destroy() { RallyObjects.Destroy(Table); if (drawn != null) RallyObjects.Destroy(drawn); drawn = null; }

        /// <summary>UV1 and UV2 of every vertex of a readable house mesh (tests).</summary>
        public void Read(Mesh mesh, List<Vector4> uv1, List<Vector4> uv2)
        {
            var rows = Table.GetRawTextureData<float4>();
            using (var data = Mesh.AcquireReadOnlyMeshData(mesh))
            {
                var v = data[0].GetVertexData<uint>(); int stride = data[0].GetVertexBufferStride(0) / 4;
                for (int i = 0; i < mesh.vertexCount; i++)
                {
                    int row = Row((sbyte)(v[i * stride + 3] >> 24) / 127f, (v[i * stride + 4] >> 24) / 255f);
                    uv1?.Add(rows[2 * row]); uv2?.Add(rows[2 * row + 1]);
                }
            }
        }
    }
}
