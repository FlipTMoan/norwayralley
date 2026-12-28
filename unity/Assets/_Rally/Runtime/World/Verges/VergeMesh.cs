using System.Collections.Generic;
using Rally.Core;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.World
{
    /// <summary>
    /// One mesh for a verge cell's plants (Rally/Verge): a herb is two crossed cards (60–120° apart, either side of the picture
    /// out), a bush 3–6 cards made from its seed (<see cref="Bush"/>: count, yaw, tilt, size, offset, mirroring, colour;
    /// saplings' crown cards show the picture above the stem), each showing its kind's cell of the atlas (8 × 8 cells; Editor/VergeTextures). The ground is not
    /// baked: every vertex carries its plant's root (UV1, cell-local xz) and the shader puts the plant on the drawn ground there
    /// (TerrainGround.hlsl), so a re-carve or a fine tile fading in never leaves plants floating. Vertex layout: position =
    /// root + card offset with y = height over the ground; UV0 = (atlas u, v, height fraction for wind and shading, fade rank);
    /// colour = tint (a = 1 herb, 0 bush). Normals lean up (herbs) or out of the bush, so cards shade like a volume.
    /// </summary>
    public static class VergeMesh
    {
        public const int AtlasCells = 8;

        // In blocks (ChunkList): as lists that double, and one array of up to 1.8 MB to pack them, a meadow's cell asked for 4 to 6 MB at once and the web heap grew by 43 to 93 MB (Ring 1, 2026-12-28).
        static readonly ChunkList<Vector3> pos = new ChunkList<Vector3>(), nrm = new ChunkList<Vector3>();
        static readonly ChunkList<Vector4> uv0 = new ChunkList<Vector4>();
        static readonly ChunkList<Vector2> uv1 = new ChunkList<Vector2>();
        static readonly ChunkList<Color32> col = new ChunkList<Color32>();
        static readonly ChunkList<int> idx = new ChunkList<int>();
        static readonly BushCard[] bushCards = new BushCard[BushMaxCards];

        /// <summary>The atlas rectangle (u0, v0, u1, v1) of a kind; row 0 is the top row of the PNG.</summary>
        public static float4 CellRect(VergeKind kind)
        {
            int c = (int)kind % AtlasCells, r = (int)kind / AtlasCells;
            const float inset = 1f / 1024f, s = 1f / AtlasCells;
            return new float4(c * s + inset, 1f - (r + 1) * s + inset, (c + 1) * s - inset, 1f - r * s - inset);
        }

        // ---- bushes (2026-12-11: no longer one fixed star of four cards) -------------------------------------------------

        /// <summary>Cards a bush is made of (the inclusive range; ~4.4 on average, the old fixed star had 4).</summary>
        public const int BushMinCards = 3, BushMaxCards = 6;
        /// <summary>The most a bush card leans out of the vertical (radians, ~24°; saplings and juniper much less).</summary>
        public const float BushMaxTilt = 0.42f;

        /// <summary>
        /// One leaf card of a bush, in units of the bush's width (xz) and height (y). <see cref="Uv"/> is the part of the
        /// kind's atlas cell it shows (0..1 within the cell: u0, v0 bottom, u1, v1 top; u0 &gt; u1 shows it mirrored).
        /// </summary>
        public struct BushCard
        {
            public float Yaw, Tilt, Width, Height, Base;
            public float2 Offset;
            public float4 Uv;
            /// <summary>Brightness and a yellow (+) / blue (−) shift of the plant's tint.</summary>
            public float Shade, Warm;
            /// <summary>True for the full-height cards of the bush (false: a sapling's crown card, a bush's inner card).</summary>
            public bool Main;
        }

        enum BushForm { Bush, Sapling, Column }

        static BushForm FormOf(VergeKind k)
            => k == VergeKind.BirchSapling || k == VergeKind.GreyAlder || k == VergeKind.Rowan ? BushForm.Sapling
             : k == VergeKind.Juniper ? BushForm.Column : BushForm.Bush;

        /// <summary>
        /// The cards of one bush from its <paramref name="seed"/> (the plant's lattice hash, so the same on every visit and for
        /// every friend in a room) into <paramref name="cards"/> (at least <see cref="BushMaxCards"/> long); returns the count.
        /// Multi-stemmed bushes (willow, hazel, raspberry, dog rose, dwarf birch, bog myrtle): 3–5 full-height cards at uneven
        /// yaws, off-centre and splayed outwards, sometimes a smaller inner one. Saplings (birch, grey alder, rowan): 2–3 full
        /// cards and 1–3 crown cards (the upper part of the picture, raised and leaning out), so the crown is a volume above a
        /// thinner stem. Juniper: 3–5 nearly upright cards, a column. Every card has its own width, height, offset, tilt,
        /// mirroring and colour (cropping a card's width was tried: it cut hard straight edges through the leaves); <paramref name="lean"/> is the whole plant's lean
        /// (the top's offset, × height).
        /// </summary>
        public static int Bush(VergeKind kind, uint seed, float yaw, BushCard[] cards, out float2 lean)
        {
            var form = FormOf(kind);
            uint salt = 0;
            float R() => ScatterJob.Hash3(new uint3(seed, (uint)kind + 101u, salt++)) * (1f / 4294967296f);
            float la = R() * 2f * math.PI;
            lean = new float2(math.cos(la), math.sin(la)) * (form == BushForm.Column ? 0.03f : 0.1f) * R();
            int mains = form == BushForm.Sapling ? 2 + (int)(R() * 2f) : 3 + (int)(R() * 3f);
            int n = 0;
            float spacing = math.PI / mains;
            float maxTilt = form == BushForm.Column ? 0.1f : form == BushForm.Sapling ? 0.2f : BushMaxTilt;
            float maxOff = form == BushForm.Column ? 0.06f : form == BushForm.Sapling ? 0.12f : 0.28f;
            for (int i = 0; i < mains; i++)
            {
                var c = new BushCard { Main = true };
                c.Yaw = yaw + i * spacing + (R() - 0.5f) * 0.7f * spacing;   // uneven, never two in one plane
                c.Width = 0.75f + (form == BushForm.Column ? 0.35f : 0.45f) * R();
                c.Height = 0.8f + 0.2f * R();
                float oa = R() * 2f * math.PI;
                c.Offset = new float2(math.cos(oa), math.sin(oa)) * maxOff * R();
                c.Tilt = Splay(c, maxTilt * (0.15f + 0.85f * R()), R());
                c.Uv = R() < 0.5f ? new float4(0, 0, 1, 1) : new float4(1, 0, 0, 1);
                Colour(ref c, R(), R());
                cards[n++] = c;
            }
            if (form == BushForm.Sapling)
            {
                int crowns = math.min(BushMaxCards - n, 1 + (int)(R() * 3f));
                for (int i = 0; i < crowns; i++)
                {
                    var c = new BushCard();
                    c.Yaw = yaw + R() * math.PI;
                    c.Base = 0.3f + 0.2f * R();
                    c.Height = (1f - c.Base) * (0.85f + 0.15f * R());
                    c.Width = 0.55f + 0.3f * R();
                    float oa = R() * 2f * math.PI;
                    c.Offset = new float2(math.cos(oa), math.sin(oa)) * (0.1f + 0.2f * R());
                    c.Tilt = Splay(c, 0.15f + 0.2f * R(), R());
                    float v0 = 0.18f + 0.06f * R();   // the picture above its stem (the leaves start at ~0.2–0.3: no cut edge)
                    c.Uv = R() < 0.5f ? new float4(0, v0, 1, 1) : new float4(1, v0, 0, 1);
                    Colour(ref c, R(), R());
                    cards[n++] = c;
                }
            }
            else if (form == BushForm.Bush && n < BushMaxCards && R() < 0.5f)
            {
                var c = new BushCard { Yaw = yaw + R() * math.PI, Width = 0.5f + 0.15f * R(), Height = 0.6f + 0.2f * R() };
                c.Offset = new float2(R() - 0.5f, R() - 0.5f) * 0.2f;
                c.Tilt = (R() * 2f - 1f) * 0.15f;
                c.Uv = R() < 0.5f ? new float4(0, 0, 1, 1) : new float4(1, 0, 0, 1);
                Colour(ref c, R(), R());
                cards[n++] = c;
            }
            return n;
        }

        /// <summary>A tilt of size <paramref name="amount"/> leaning away from the bush's centre (random side for a centred card).</summary>
        static float Splay(in BushCard c, float amount, float coin)
        {
            float side = math.dot(c.Offset, new float2(-math.sin(c.Yaw), math.cos(c.Yaw)));
            return math.abs(side) > 0.02f ? math.sign(side) * amount : (coin < 0.5f ? -amount : amount);
        }

        static void Colour(ref BushCard c, float a, float b) { c.Shade = 0.9f + 0.2f * a; c.Warm = (b - 0.5f) * 0.1f; }

        /// <summary>A mesh of the plants, null when there are none. <paramref name="minY"/>/<paramref name="maxY"/>: the ground range, for the bounds.</summary>
        public static Mesh Build(List<VergePlant> plants, float size, float minY, float maxY, string name)
        {
            if (plants.Count == 0) return null;
            Free();
            float tallest = 0;
            foreach (var p in plants)
            {
                var info = VergeRules.Kinds[(int)p.Kind];
                float h = info.Height * p.Scale * (p.Stretch > 0 ? p.Stretch : 1f), w = info.Width * p.Scale;
                tallest = math.max(tallest, h);
                var rect = CellRect(p.Kind);
                var c = (Color32)p.Tint;
                if (VergeRules.IsShrub(p.Kind))
                {
                    c.a = (byte)(p.Kind == VergeKind.Juniper ? 128 : 0);   // the shader: juniper evergreen, the other bushes bare in winter
                    int n = Bush(p.Kind, p.Seed, p.Yaw, bushCards, out var lean);
                    for (int q = 0; q < n; q++) BushCardMesh(p, bushCards[q], lean * h, w, h, rect, c);
                }
                else
                {
                    c.a = 255;
                    // the second card 60–120° from the first, each the picture either way round (no two clumps alike)
                    float second = math.PI / 2f + (HerbRand(p.Seed) - 0.5f) * (math.PI / 3f);
                    Card(p, p.Yaw, w, h, -0.04f, rect, c, (p.Seed & 1) != 0);
                    Card(p, p.Yaw + second, w, h, -0.04f, rect, c, (p.Seed & 2) != 0);
                }
            }
            var mesh = new Mesh { name = name };
            if (pos.Count > 65535) mesh.indexFormat = IndexFormat.UInt32;
            SetPacked(mesh);
            using (var t = idx.ToNative()) mesh.SetIndices(t, MeshTopology.Triangles, 0, false);
            Free();
            // The shader moves every vertex onto the ground: the bounds take the cell's ground range, not the mesh's y.
            float lo = float.IsInfinity(minY) ? -10 : minY - 2, hi = float.IsInfinity(maxY) ? 10 : maxY + tallest + 2;
            mesh.bounds = new Bounds(new Vector3(size / 2, (lo + hi) / 2, size / 2), new Vector3(size + 8, hi - lo, size + 8));
            mesh.UploadMeshData(true);
            return mesh;
        }

        /// <summary>Places are kept as shares of this many metres (Verge.shader VERGE_SPAN): 4 mm steps, for cells up to 64 m and what leans out of them.</summary>
        public const float Span = 128f;
        struct Packed { public short X, Y, Z, W; public uint Normal; public Color32 Colour; public ushort U, V, Up, Rank; public short RootX, RootZ; }
        static void Free() { pos.Free(); nrm.Free(); uv0.Free(); uv1.Free(); col.Free(); idx.Free(); }

        /// <summary>28 bytes a vertex instead of 52 (2026-12-28): the plants round the car were 6 to 7 MB on a phone.</summary>
        static void SetPacked(Mesh mesh)
        {
            int n = pos.Count; var packed = new NativeArray<Packed>(n, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            for (int i = 0; i < n; i++)
            {
                var p = pos[i]; var m = nrm[i]; var u = uv0[i]; var r = uv1[i];
                packed[i] = new Packed
                {
                    X = S16(p.x), Y = S16(p.y), Z = S16(p.z), Normal = S8(m.x) | S8(m.y) << 8 | S8(m.z) << 16, Colour = col[i],
                    U = U16(u.x), V = U16(u.y), Up = U16(u.z), Rank = U16(u.w), RootX = S16(r.x), RootZ = S16(r.y),
                };
            }
            mesh.SetVertexBufferParams(n, layout);
            mesh.SetVertexBufferData(packed, 0, 0, n);
            packed.Dispose();

            static short S16(float v) => (short)math.round(math.clamp(v / Span, -1f, 1f) * 32767f);
            static ushort U16(float v) => (ushort)math.round(math.saturate(v) * 65535f);
            static uint S8(float v) => (byte)(sbyte)math.round(math.clamp(v, -1f, 1f) * 127f);
        }

        static readonly VertexAttributeDescriptor[] layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.SNorm16, 4), new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.SNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4), new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.UNorm16, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.SNorm16, 2),
        };

        /// <summary>0..1 from a herb's seed (the angle between its two cards).</summary>
        static float HerbRand(uint seed) => ScatterJob.Hash3(new uint3(seed, 7u, 0u)) * (1f / 4294967296f);

        static void Card(in VergePlant p, float yaw, float w, float h, float sink, float4 rect, Color32 c, bool mirror)
        {
            float2 dir = new float2(math.cos(yaw), math.sin(yaw)) * (w / 2);
            int b = pos.Count;
            var root = new Vector2(p.Pos.x, p.Pos.y);
            // a slight lean per card so a clump is not two flat planes
            float2 lean = new float2(-dir.y, dir.x) / math.max(1e-3f, w / 2) * (h * 0.12f) * (p.Rank - 0.5f);
            for (int v = 0; v < 4; v++)
            {
                bool right = v == 1 || v == 2, top = v >= 2;
                float2 off = (right ? dir : -dir) + (top ? lean : float2.zero);
                pos.Add(new Vector3(p.Pos.x + off.x, top ? h : sink, p.Pos.y + off.y));
                nrm.Add((Vector3.up * 2f + new Vector3(-dir.y, 0, dir.x).normalized * 0.5f * (right ? 1 : -1)).normalized);
                uv0.Add(new Vector4(right != mirror ? rect.z : rect.x, top ? rect.w : rect.y, top ? 1 : 0, p.Rank));
                uv1.Add(root);
                col.Add(c);
            }
            idx.Add(b); idx.Add(b + 2); idx.Add(b + 1);
            idx.Add(b); idx.Add(b + 3); idx.Add(b + 2);
        }

        /// <summary>One bush card (<see cref="Bush"/>) of a plant <paramref name="w"/> wide and <paramref name="h"/> tall; <paramref name="lean"/> in metres at the top.</summary>
        static void BushCardMesh(in VergePlant p, in BushCard k, float2 lean, float w, float h, float4 rect, Color32 c)
        {
            float2 dir = new float2(math.cos(k.Yaw), math.sin(k.Yaw)), side = new float2(-dir.y, dir.x);
            float2 centre = p.Pos + k.Offset * w, half = dir * (k.Width * w / 2);
            float y0 = k.Base * h, y1 = (k.Base + k.Height) * h;
            float2 tilt = side * (math.tan(k.Tilt) * (y1 - y0));
            var tint = new Color32((byte)math.min(255f, c.r * k.Shade * (1f + k.Warm)), (byte)math.min(255f, c.g * k.Shade),
                                   (byte)math.min(255f, c.b * k.Shade * (1f - k.Warm)), c.a);
            int b = pos.Count;
            var root = new Vector2(p.Pos.x, p.Pos.y);
            for (int v = 0; v < 4; v++)
            {
                bool right = v == 1 || v == 2, top = v >= 2;
                float y = top ? y1 : y0;
                float2 xz = centre + (right ? half : -half) + (top ? tilt : float2.zero) + lean * (y / math.max(h, 1e-3f));
                pos.Add(new Vector3(xz.x, y, xz.y));
                var o = new Vector3(xz.x - p.Pos.x, y - h * 0.45f, xz.y - p.Pos.y);
                nrm.Add((o.normalized + Vector3.up * 0.6f).normalized);
                float u = right ? k.Uv.z : k.Uv.x, vv = top ? k.Uv.w : k.Uv.y;
                uv0.Add(new Vector4(math.lerp(rect.x, rect.z, u), math.lerp(rect.y, rect.w, vv), y / math.max(h, 1e-3f), p.Rank));
                uv1.Add(root);
                col.Add(tint);
            }
            idx.Add(b); idx.Add(b + 2); idx.Add(b + 1);
            idx.Add(b); idx.Add(b + 3); idx.Add(b + 2);
        }
    }
}
