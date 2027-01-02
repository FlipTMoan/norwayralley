using System.Collections.Generic;
using Rally.Core;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.World
{
    /// <summary>
    /// A small lookup the clipmap shader uses to go from a world XZ to an atlas slice: a dim × dim window
    /// of tile cells around the camera, each entry the slice index of the tile there or −1. Rebuilt when
    /// tiles come and go or the window moves (never per frame). Window origin is in Unity world metres
    /// (FloatingOrigin-relative), so the shader does plain float maths.
    /// The table is a dim × dim RFloat texture read with a texel fetch, not a StructuredBuffer: GLES 3.0
    /// (WebGL 2) has no SSBOs, and one path that works everywhere beats two.
    /// </summary>
    public sealed class TileTable : System.IDisposable
    {
        public readonly int Dim;
        public readonly float SizeM;
        public readonly Texture2D Texture;
        NativeArray<float> entries;
        public int I0, J0;             // tile index of the window's south-west cell
        public Vector4 Window;         // (originX, originZ, tileSize, dim) for the shader

        public TileTable(int dim, float sizeM)
        {
            Dim = dim; SizeM = sizeM;
            entries = new NativeArray<float>(dim * dim, Allocator.Persistent);
            Texture = new Texture2D(dim, dim, TextureFormat.RFloat, false, true) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "TileTable" };
        }

        /// <summary>Centre the window on a tile index and fill it from the live tiles (slice per key).</summary>
        public void Rebuild(int centreI, int centreJ, Dictionary<TileKey, TerrainTile> tiles, TileKind kind)
        {
            I0 = centreI - Dim / 2; J0 = centreJ - Dim / 2;
            for (int k = 0; k < entries.Length; k++) entries[k] = -1;
            foreach (var kv in tiles)
            {
                var key = kv.Key;
                if (key.Kind != kind || !kv.Value.HasHeights) continue;
                int i = key.I - I0, j = key.J - J0;
                if (i < 0 || j < 0 || i >= Dim || j >= Dim) continue;
                entries[j * Dim + i] = kv.Value.Slice;
            }
            Texture.SetPixelData(entries, 0);
            Texture.Apply(false, false);
            var o = FloatingOrigin.ToWorldXZ(new Utm33((double)I0 * SizeM, (double)J0 * SizeM));
            Window = new Vector4(o.x, o.y, SizeM, Dim);
        }

        public void Dispose() { entries.Dispose(); RallyObjects.Destroy(Texture); }
    }

    /// <summary>
    /// Geometry clipmap terrain: nested square rings of a fixed vertex count centred on the camera, each
    /// twice the cell size of the one inside, displaced in the vertex shader from the tile heightmaps.
    /// There is one surface for the whole world, so there is nothing to stitch between tiles and no
    /// per-tile mesh to rebuild after a carve — the carve writes the texture and the next frame shows it.
    /// Level 0 is a full grid, levels ≥ 1 are rings with a hole for the level inside; every mesh has a
    /// skirt (TEXCOORD0.x = 1, 2 round the hole) dropped by the shader to hide T-junction cracks at ring seams. Ring
    /// origins snap to twice their cell so the finer level's vertices stay on the coarser level's grid.
    /// The finer level then sits 0 or 1 coarse cell off the ring's centre on each axis, so each ring has its hole
    /// where the finer level actually is (four ring meshes, one per offset): a centred hole left a one-cell strip
    /// of nothing on one side and a strip drawn twice (z-fighting) on the other, up to 128 m wide in the far rings.
    /// No GameObjects: <see cref="Render"/> issues Graphics.RenderMesh per level each frame.
    /// </summary>
    public sealed class Clipmap : System.IDisposable
    {
        public readonly int Levels, Cells;
        public readonly float BaseCell;
        readonly Mesh centre;
        readonly Mesh[] rings = new Mesh[4];   // hole shifted by (k & 1, k >> 1) cells: where the finer level is
        readonly MaterialPropertyBlock[] props;
        readonly Material material;
        static readonly int LevelId = Shader.PropertyToID("_Level"), ViewId = Shader.PropertyToID("_ClipView"), MorphOffId = Shader.PropertyToID("_ClipMorphOff"), BandsOffId = Shader.PropertyToID("_ClipBandsOff");
        /// <summary><c>&amp;farbands=0</c> in a link, to compare the frame time: the 16 m triangles and larger look for no lower road beside a road (<see cref="BandGives"/>), as before 2027-01-01.</summary>
        public static bool FarBands = true;
        /// <summary>
        /// How the rings meet. Full: they go over to each other little by little. Rims: only their edges meet, so no sky shows between them, but a strip of hillside still takes its finer
        /// shape in one frame. Off: as before 2026-12-25; for phones (DETAIL RANGE NEAR), where Rims took 14 % and Full a fifth more of the graphics card's time.
        /// </summary>
        public enum MorphMode { Full, Off, Rims }
        public static MorphMode Rings;
        /// <summary>&amp;morph=0, edge or full in the address; null: by the device.</summary>
        public static MorphMode? Asked;
        public static MorphMode? AskedBy(string query) => query == null ? null : query.Contains("morph=0") ? MorphMode.Off : query.Contains("morph=edge") ? MorphMode.Rims : query.Contains("morph=full") ? MorphMode.Full : (MorphMode?)null;
        /// <summary>Off on phones, and on a PC from the ladder's <see cref="Rally.Core.QualityFeature.WaterMirror"/> step down (it cost 6 of 50 ms on a GTX 1060, 2026-12-26).</summary>
        public static MorphMode RingsFor(bool near, int step = 0) => Asked ?? (near || !Rally.Core.QualityLadder.IsOn(Rally.Core.QualityFeature.WaterMirror, step) ? MorphMode.Off : MorphMode.Full);

        /// <param name="levels">7 levels × 64 cells × 2 m: the outermost ring reaches 4096 m, the load radius.</param>
        public Clipmap(Material terrainMaterial, int levels = 7, int cells = 64, float baseCell = 2f)
        {
            material = terrainMaterial; Levels = levels; Cells = cells; BaseCell = baseCell;
            centre = BuildGrid(cells, 0, "ClipmapCentre");
            for (int k = 0; k < 4; k++) rings[k] = BuildGrid(cells, cells / 2, "ClipmapRing" + k, k & 1, k >> 1);
            props = new MaterialPropertyBlock[levels];
            for (int i = 0; i < levels; i++) props[i] = new MaterialPropertyBlock();
        }

        /// <summary>The cell of the outermost level.</summary>
        public float OuterCell => BaseCell * (1 << (Levels - 1));
        /// <summary>Half the side of the square the clipmap covers around <see cref="LevelOrigin"/> of its outermost level (4096 m).</summary>
        public float HalfSize => Cells * 0.5f * OuterCell;

        /// <summary>Called once per frame with the camera position in Unity world space (<paramref name="shadows"/>: cast and receive).</summary>
        public void Render(float3 cameraPos, int layer = 0, bool shadows = true)
        {
            var rp = new RenderParams(material)
            {
                layer = layer,
                shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off,
                receiveShadows = shadows,
                worldBounds = new Bounds(new Vector3(cameraPos.x, 0, cameraPos.z), new Vector3(20000, 8000, 20000)),
            };
            for (int level = 0; level < Levels; level++)
            {
                float cell = BaseCell * (1 << level);
                var o = LevelOrigin(cameraPos.xz, cell);
                // _Level = (originX, originZ, cell, skirtDrop): skirt drop scales with the cell so coarse rings hide bigger steps.
                props[level].SetVector(LevelId, new Vector4(o.x, o.y, cell, 3f + cell * 0.5f));
                rp.matProps = props[level];
                var shift = HoleShift(cameraPos.xz, cell);
                Graphics.RenderMesh(rp, level == 0 ? centre : rings[shift.x + 2 * shift.y], 0, Matrix4x4.identity);
            }
        }

        /// <summary>
        /// Tells the shaders which rings draw the near ground (DrawnGround.hlsl: the rings' morph, streams and falls on the drawn ground). Only the near ground's clipmap
        /// (TileWorld): the far mountains are a Clipmap too, and when its Render set this the streams were laid on 256 m triangles, up to 280 m off (2026-12-25).
        /// </summary>
        public void ShareView(float3 cameraPos)
        {
            Shader.SetGlobalVector(ViewId, new Vector4(cameraPos.x, cameraPos.z, BaseCell, Levels));
            Shader.SetGlobalFloat(MorphOffId, (float)Rings); Shader.SetGlobalFloat(BandsOffId, FarBands ? 0f : 1f);
        }

        /// <summary>A level's origin (world XZ, the centre of its grid): the camera snapped to twice the level's cell.</summary>
        public static float2 LevelOrigin(float2 camera, float cell) => math.floor(camera / (2f * cell)) * (2f * cell);

        /// <summary>
        /// Where the finer level (cell / 2, a multiple of this cell) sits in this level's ring: 0 or 1 cell past the ring's
        /// centre on each axis. The ring's hole is shifted by that much (<see cref="BuildGrid"/>).
        /// </summary>
        public static int2 HoleShift(float2 camera, float cell) => (int2)math.round((LevelOrigin(camera, cell * 0.5f) - LevelOrigin(camera, cell)) / cell);

        /// <summary>
        /// A (cells+1)² vertex grid in cell units centred on 0, minus a square hole of `hole` cells in the
        /// middle (shifted by holeDx, holeDz cells), plus a one-vertex skirt border, along the hole's edge as well. Vertex = (i, 0, j) with TEXCOORD0.x = 1 on skirt
        /// vertices (2 at the hole: twice as deep); the shader does world = _Level.xy + vertex.xz × _Level.z and samples the height there.
        /// </summary>
        public static Mesh BuildGrid(int cells, int hole, string name, int holeDx = 0, int holeDz = 0)
        {
            int n = cells + 1, half = cells / 2, h0 = half - hole / 2, h1 = half + hole / 2;
            var verts = new List<Vector3>(n * n + 4 * n);
            var uvs = new List<Vector2>(n * n + 4 * n);
            var tris = new List<int>(cells * cells * 6 + 4 * cells * 6);
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++) { verts.Add(new Vector3(i - half, 0, j - half)); uvs.Add(Vector2.zero); }
            for (int j = 0; j < cells; j++)
                for (int i = 0; i < cells; i++)
                {
                    if (hole > 0 && i >= h0 + holeDx && i < h1 + holeDx && j >= h0 + holeDz && j < h1 + holeDz) continue;
                    int a = j * n + i, b = a + 1, c = a + n, d = c + 1;
                    tris.Add(a); tris.Add(c); tris.Add(b); tris.Add(b); tris.Add(c); tris.Add(d);
                }
            // Skirt: a copy of each border vertex flagged for the shader to drop, quads to the border.
            void Skirt(System.Func<int, int> border, int len, float drop)
            {
                int start = verts.Count;
                for (int k = 0; k <= len; k++) { verts.Add(verts[border(k)]); uvs.Add(new Vector2(drop, 0)); }
                for (int k = 0; k < len; k++)
                {
                    int a = border(k), b = border(k + 1), c = start + k, d = start + k + 1;
                    tris.Add(a); tris.Add(b); tris.Add(c); tris.Add(b); tris.Add(d); tris.Add(c);
                    tris.Add(a); tris.Add(c); tris.Add(b); tris.Add(b); tris.Add(c); tris.Add(d);   // both windings: skirts face any way
                }
            }
            Skirt(k => k, cells, 1);                       // south edge
            Skirt(k => (n - 1) * n + k, cells, 1);         // north edge
            Skirt(k => k * n, cells, 1);                   // west edge
            Skirt(k => k * n + n - 1, cells, 1);           // east edge
            // The hole's edge: where a hillside stands higher in this ring than in the finer one inside it, that one's own skirt hangs down from below the slit and hides nothing: slanting
            // slits of sky in the Ekeberg hillside on phones (rings that do not go over to each other, 2026-12-27).
            if (hole > 0)
            {
                int x0 = h0 + holeDx, x1 = h1 + holeDx, z0 = h0 + holeDz, z1 = h1 + holeDz;
                Skirt(k => z0 * n + x0 + k, hole, 2); Skirt(k => z1 * n + x0 + k, hole, 2);
                Skirt(k => (z0 + k) * n + x0, hole, 2); Skirt(k => (z0 + k) * n + x1, hole, 2);
            }
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.bounds = new Bounds(Vector3.zero, new Vector3(1e6f, 1e6f, 1e6f));   // displaced in the shader: never cull by mesh bounds
            mesh.UploadMeshData(true);
            return mesh;
        }

        public void Dispose() { RallyObjects.Destroy(centre); foreach (var r in rings) RallyObjects.Destroy(r); }

        /// <summary>CPU twin of DrawnGround.hlsl ClipMorph: how far a ring's vertex has gone over to the ring outside it, 0 … 1.</summary>
        public static float Morph(float2 xz, float2 camera, float cell, float outerCell = 128f)
        {
            if (cell * 1.5f > outerCell) return 0f;
            float2 d = math.abs(xz - camera);
            return math.saturate((math.max(d.x, d.y) / cell - 24f) / 5.5f);
        }

        /// <summary>CPU twin of DrawnGround.hlsl DrawnGround: the ground as drawn at <paramref name="xz"/> from a camera, the finest ring there gone over to the next by <see cref="Morph"/>.</summary>
        public static float DrawnAt(float2 xz, float2 camera, System.Func<float2, float> height, int levels = 7, float baseCell = 2f, bool morph = true)
        {
            float cell = baseCell, outer = baseCell * (1 << (levels - 1));
            for (int k = 0; k < levels; k++, cell *= 2f)
            {
                var d = math.abs(xz - LevelOrigin(camera, cell));
                if (math.max(d.x, d.y) >= 32f * cell) continue;
                float h = DrawnHeight(xz, cell, height, null, dilate: false), a = morph ? Morph(xz, camera, cell, outer) : 0f;
                return a > 0f ? math.lerp(h, DrawnHeight(xz, 2f * cell, height, null, dilate: false), a) : h;
            }
            return height(xz);
        }

        /// <summary>
        /// From cells this large (m) a vertex on a road's own band gives way to a lower road beside it: the carve keeps the ground off that one as far as 8 m cells pull (CarveSegment.WideOf), and the 16 m triangles drew a slope
        /// from the higher road across it, seen from 250 m on (59.60940, 10.18053: 5 m; 1 January 2027). Lower by <see cref="BandFall"/> of the distance and <see cref="BandSpare"/> m: else a single road on a hill pulled its own ground away.
        /// </summary>
        public const float BandGives = 12f, BandFall = 0.05f, BandSpare = 0.3f;

        /// <summary>
        /// CPU twin of the vertex shader (TerrainClipmap VertexHeight) for one ring's cell size: the height the drawn
        /// terrain has at <paramref name="xz"/> — vertices on the cell grid, triangles split along the (i+1, j)–(i, j+1)
        /// diagonal, and for cells over 2 m a vertex off the flat band (mask &lt; 0.75) with neighbours on it takes the lowest
        /// of their heights and of the band points half way to them (a quarter, half and three quarters of the way from 64 m
        /// cells), so a band narrower than the cell is not stepped over (their mean mixed in another road's band or a point
        /// further up a grade: terrain over the road). <paramref name="height"/> / <paramref name="mask"/> are the carved grid
        /// and its mask (TileWorld).
        /// </summary>
        public static float DrawnHeight(float2 xz, float cell, System.Func<float2, float> height, System.Func<float2, float> mask, bool dilate = true)
        {
            float V(float i, float j)
            {
                var p = new float2(i, j) * cell;
                float h = height(p);
                if (!dilate || cell <= 2.5f) return h;
                bool on = mask(p) >= 0.75f; if (on && (cell < BandGives || !FarBands)) return h;
                float lo = float.PositiveInfinity;
                void Add(float di, float dj)
                {
                    var q = new float2(i + di, j + dj) * cell; if (mask(q) < 0.75f) return;
                    float y = height(q); if (!on) { lo = math.min(lo, y); return; }
                    // On a band itself: a lower road half way to the next vertex (a whole cell off this vertex has no weight), lower than a road falls by itself; no lower than keeps the ground between the two vertices off it.
                    if (math.max(math.abs(di), math.abs(dj)) != 0.5f || y > h - BandFall * cell * math.length(new float2(di, dj)) - BandSpare) return;
                    lo = math.min(lo, y + math.max(0f, y - height(new float2(i + 2 * di, j + 2 * dj) * cell)));
                }
                Add(-1, 0); Add(1, 0); Add(0, -1); Add(0, 1); Add(1, -1); Add(-1, 1);
                // And between them: the edges' half-way points (quarter points from 64 m cells).
                for (int s = 1; s <= 3; s++)
                {
                    if (cell <= 32.5f && s != 2) continue;
                    float t = s * 0.25f;
                    Add(t, 0); Add(-t, 0); Add(0, t); Add(0, -t); Add(t, -t); Add(-t, t);
                }
                return lo < float.PositiveInfinity ? on ? math.min(lo, h) : lo : h;
            }
            float fx = xz.x / cell, fz = xz.y / cell, ci = math.floor(fx), cj = math.floor(fz), u = fx - ci, w = fz - cj;
            float a = V(ci, cj), b = V(ci + 1, cj), c = V(ci, cj + 1), d = V(ci + 1, cj + 1);
            return u + w <= 1 ? a + (b - a) * u + (c - a) * w : d + (c - d) * (1 - u) + (b - d) * (1 - w);
        }
    }

    /// <summary>
    /// Binds the atlases and tile tables to the terrain shader globals so the clipmap, the scatter and
    /// the water shader all read the same ground. Call <see cref="Bind"/> once and <see cref="RebuildTables"/>
    /// whenever tiles change or the camera crosses a tile edge.
    /// </summary>
    public sealed class TerrainBinding : System.IDisposable
    {
        public readonly TileTable Coarse = new TileTable(8, TileScheduler.CoarseSize);   // ±4 tiles: the keep radius (5300 m) fits
        public readonly TileTable Fine = new TileTable(12, TileScheduler.FineSize);     // ±6 tiles: 900 m keep radius plus a margin
        readonly TileAtlas coarseAtlas, fineAtlas;

        public TerrainBinding(TileAtlas coarseAtlas, TileAtlas fineAtlas) { this.coarseAtlas = coarseAtlas; this.fineAtlas = fineAtlas; }

        public void Bind()
        {
            Shader.SetGlobalFloat("_HeightsByHand", Rally.Core.GpuCaps.BlendsFloat ? 0 : coarseAtlas.Compute ? 2 : 1);   // (compute: the carve masks are float too)
            Shader.SetGlobalTexture("_HeightsCoarse", coarseAtlas.Heights);
            Shader.SetGlobalTexture("_HeightsFine", fineAtlas.Heights);
            Shader.SetGlobalTexture("_MaskCoarse", coarseAtlas.Mask);
            Shader.SetGlobalTexture("_MaskFine", fineAtlas.Mask);
            Shader.SetGlobalTexture("_SplatAtlas", coarseAtlas.Splat);
            Shader.SetGlobalTexture("_SplatAtlas2", coarseAtlas.Splat2);
            Shader.SetGlobalTexture("_CoverAtlas", coarseAtlas.Cover);
            Shader.SetGlobalTexture("_CoarseSlices", Coarse.Texture);
            Shader.SetGlobalTexture("_FineSlices", Fine.Texture);
            Shader.SetGlobalVector("_AtlasParams", new Vector4(coarseAtlas.N, TileScheduler.CoarseCell, TileScheduler.FineCell, coarseAtlas.SplatRes));
            Shader.SetGlobalFloat("_FineBlend", TileWorld.FineBlendM);
            Shader.SetGlobalFloatArray("_FineFade", new float[TileWorld.FineSlices]);   // sized once; TileWorld.AdvanceFades fills it
        }

        public void RebuildTables(Utm33 focus, Dictionary<TileKey, TerrainTile> tiles)
        {
            var c = TileKey.At(TileKind.Coarse, focus); var f = TileKey.At(TileKind.Fine, focus);
            Coarse.Rebuild(c.I, c.J, tiles, TileKind.Coarse);
            Fine.Rebuild(f.I, f.J, tiles, TileKind.Fine);
            Shader.SetGlobalVector("_CoarseWindow", Coarse.Window);
            Shader.SetGlobalVector("_FineWindow", Fine.Window);
        }

        public void Dispose() { Coarse.Dispose(); Fine.Dispose(); }
    }
}
