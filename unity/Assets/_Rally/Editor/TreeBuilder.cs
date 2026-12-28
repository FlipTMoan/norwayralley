using System;
using System.Collections.Generic;
using System.IO;
using Rally.World;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Random = System.Random;

namespace Rally.Editor
{
    /// <summary>
    /// Generates the six tree prototypes of <see cref="VegetationSetSO"/> in code — Norway spruce, Scots pine, birch,
    /// mountain birch, shrub, broadleaf (aspen / grey alder / rowan / garden trees, 2026-12-12) — with three mesh LODs, a baked billboard impostor and procedural bark / foliage textures,
    /// so every byte of the forest is ours (no downloaded assets) and rebuilds identically from fixed seeds.
    ///
    /// Meshes are bark tubes plus alpha-cut foliage cards in ONE submesh (Rally/Tree tells them apart by the vertex
    /// colour: r ambient occlusion, g branch flex, b 1 = foliage, a lower → upper bark), so a (species, LOD) bucket is
    /// still one indirect or instanced draw. Foliage normals point out of the crown so a crown shades as a volume.
    /// Budgets (triangles): LOD 0 ≤ ~3000, LOD 1 ~800, LOD 2 ~200, then the impostor quad (2).
    /// The impostor renders LOD 0 from <see cref="Frames"/> azimuths into a 4 × 4 atlas (albedo × AO and frame-space
    /// normals); without a graphics device (batch mode with -nographics) it falls back to two crossed quads of LOD 2's
    /// foliage, which the renderer draws like any mesh LOD.
    /// </summary>
    public static partial class TreeBuilder
    {
        /// <summary>Impostor frames: 16 azimuths in a 4 × 4 atlas (was 8 in 4 × 2), the shader blends the two nearest (dithered).</summary>
        public const int Frames = 16, FrameCols = 4, FrameRows = 4, FrameW = 128, FrameH = 256, Tex = 512;

        /// <summary>Species description: mesh height at scale 1, trunk radius, LOD switch distances.</summary>
        sealed class Spec
        {
            public string Name, File;
            public float Height, TrunkRadius;
            public Vector4 Lods;                 // LOD0 → 1, 1 → 2, 2 → impostor, max distance
            public Color Foliage = Color.white, Bark = Color.white, Translucency;
            public Func<int, MeshBuilder> Build;
            public string Textures;              // whose textures (mountain birch reuses birch; the shrub has its own leaves on birch bark)
        }

        /// <summary>
        /// Rebuild only the trees (meshes, impostors, materials, bark and foliage textures) into the vegetation set, without
        /// SceneBuilder's scene, ground art and other materials: <c>-executeMethod Rally.Editor.TreeBuilder.RebuildTrees</c> with a
        /// display (the impostor bake needs a graphics device).
        /// </summary>
        [MenuItem("Rally/Rebuild Tree Art Only")]
        public static void RebuildTrees()
        {
            var set = AssetDatabase.LoadAssetAtPath<VegetationSetSO>("Assets/_Rally/Settings/VegetationSet.asset");
            if (set == null) throw new Exception("VegetationSet.asset missing");
            Build(set, "Assets/_Rally/Settings/Trees", true);
            AssetDatabase.SaveAssets();
        }

        /// <summary>The kinds after the first six, a file of its own in the web build.</summary>
        public const string KindsPath = "Assets/_Rally/Settings/TreeKinds.asset";

        public static void Build(VegetationSetSO set, string dir, bool force)
        {
            EnsureFolder(dir);
            var specs = new[]
            {
                new Spec { Name = "spruce", File = "spruce", Height = 22f, TrunkRadius = 0.3f, Lods = new Vector4(70, 170, 360, 1000), Textures = "spruce", Build = Spruce,
                           Translucency = new Color(0.35f, 0.45f, 0.15f) },
                new Spec { Name = "pine", File = "pine", Height = 19f, TrunkRadius = 0.3f, Lods = new Vector4(70, 170, 360, 1000), Textures = "pine", Build = Pine,
                           Translucency = new Color(0.45f, 0.55f, 0.2f) },
                new Spec { Name = "birch", File = "birch", Height = 15f, TrunkRadius = 0.18f, Lods = new Vector4(60, 150, 320, 900), Textures = "birch", Build = l => Birch(l, 101), Foliage = new Color(0.95f, 0.98f, 0.9f),
                           Translucency = new Color(0.65f, 0.8f, 0.25f) },
                new Spec { Name = "mountain birch", File = "mountain_birch", Height = 6f, TrunkRadius = 0.1f, Lods = new Vector4(45, 110, 240, 700), Textures = "birch", Build = MountainBirch,
                           Foliage = new Color(0.97f, 1f, 0.9f), Translucency = new Color(0.6f, 0.75f, 0.25f) },
                new Spec { Name = "shrub", File = "shrub", Height = 1.4f, TrunkRadius = 0.05f, Lods = new Vector4(25, 60, 140, 350), Textures = "shrub", Build = Shrub,
                           Foliage = new Color(0.62f, 0.7f, 0.55f), Bark = new Color(0.7f, 0.6f, 0.5f), Translucency = new Color(0.4f, 0.5f, 0.2f) },
                new Spec { Name = "broadleaf", File = "broadleaf", Height = 12f, TrunkRadius = 0.22f, Lods = new Vector4(60, 150, 320, 900), Textures = "broadleaf", Build = Broadleaf,
                           Translucency = new Color(0.5f, 0.65f, 0.2f) },
            };
            var textures = new Dictionary<string, (Texture2D leaf, Texture2D leafN, Texture2D bark, Texture2D barkN)>();
            foreach (var name in new[] { "spruce", "pine", "birch", "broadleaf" }) textures[name] = Textures(name, dir, force);
            var (shrubLeaf, shrubLeafN) = Foliage("shrub", dir, force);
            textures["shrub"] = (shrubLeaf, shrubLeafN, textures["birch"].bark, textures["birch"].barkN);
            if (set.Prototypes == null || set.Prototypes.Length != VegetationSetSO.FirstKinds) Array.Resize(ref set.Prototypes, VegetationSetSO.FirstKinds);
            for (int i = 0; i < specs.Length; i++) MakePrototype(set, i, specs[i], textures[specs[i].Textures], dir);
            var kinds = AssetDatabase.LoadAssetAtPath<TreeKindsSO>(KindsPath);
            Kinds(kinds, dir);
            SaveFar(set, kinds, dir);
            EditorUtility.SetDirty(kinds);
            EditorUtility.SetDirty(set);
        }

        /// <summary>One species into the set: its meshes, its material and its far pictures.</summary>
        static void MakePrototype(VegetationSetSO set, int i, Spec sp, (Texture2D leaf, Texture2D leafN, Texture2D bark, Texture2D barkN) tx, string dir)
        {
            var p = set.Prototypes[i] ?? (set.Prototypes[i] = new VegetationSetSO.Prototype());
            p.Name = sp.Name; p.Height = sp.Height; p.TrunkRadius = sp.TrunkRadius; p.LodDistances = sp.Lods;
            p.Material = TreeMaterial($"{dir}/{sp.File}.mat", sp, tx);
            p.Lods = Meshes(i, sp, dir, p.Material, ref p.Far);
        }

        /// <summary>A species' meshes, saved, and its far pictures into the atlas (<paramref name="far"/>: their size in metres; it stays without a graphics device).</summary>
        static Mesh[] Meshes(int i, Spec sp, string dir, Material material, ref Vector2 far)
        {
            var lods = new Mesh[TreeBuckets.Meshes(i)];
            var info = new List<string>();
            Mesh bakeMesh = null; float shade = 1f;
            // The old broadleaved trees' lower levels were up to 46 % wider than the near tree and its far picture: a tree swelled on the way out and shrank again (2026-12-27). The pines' stay: thin crowns, they would lose cover.
            bool fit = i == VegetationSetSO.Birch || i == VegetationSetSO.MountainBirch || i == VegetationSetSO.Broadleaf;
            Vector2 crown = default; Texture2D leaves = null;
            if (fit) { leaves = new Texture2D(2, 2, TextureFormat.RGBA32, false); leaves.LoadImage(File.ReadAllBytes(AssetDatabase.GetAssetPath(material.GetTexture("_BaseMap")))); }
            for (int l = 0; l < lods.Length; l++)
            {
                var mb = sp.Build(l);
                if (fit) { if (l == 0) crown = mb.Visible(leaves); else mb.Fit(crown, mb.Visible(leaves), sp.Height); }
                mb.CrownAo(0.4f);
                if (l == 0) shade = mb.LeafShade(1f); else mb.LeafShade(shade / mb.LeafShade(1f));   // as dark as the near tree (the spruce's third level was much lighter: a jump at 85 m, 2026-12-27)
                if (l == 0) bakeMesh = mb.ToMesh(sp.File + "_bake");   // a fresh mesh for the bake: the saved asset is updated by
                                                                        // CopySerialized, which the GPU copy did not pick up (2026-12-10)
                lods[l] = SaveMesh($"{dir}/{sp.File}_lod{l}.asset", mb.ToMesh(sp.File + "_lod" + l));
                info.Add($"LOD{l} {mb.Triangles} tris");
            }
            if (CanBake) { far = BakeFar(bakeMesh, material, i); info.Add("far picture baked"); }
            UnityEngine.Object.DestroyImmediate(bakeMesh);
            if (leaves != null) UnityEngine.Object.DestroyImmediate(leaves);
            Debug.Log($"TreeBuilder: {sp.Name}: {string.Join(", ", info)}");
            return lods;
        }

        // ---- materials and assets ---------------------------------------------------------------------------------

        static Material TreeMaterial(string path, Spec sp, (Texture2D leaf, Texture2D leafN, Texture2D bark, Texture2D barkN) tx)
        {
            var shader = Shader.Find("Rally/Tree");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
            m.shader = shader;
            Dress(m, sp, tx);
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        static void Dress(Material m, Spec sp, (Texture2D leaf, Texture2D leafN, Texture2D bark, Texture2D barkN) tx)
        {
            m.SetTexture("_BaseMap", tx.leaf); m.SetTexture("_LeafNormal", tx.leafN);
            m.SetTexture("_BarkMap", tx.bark); m.SetTexture("_BarkNormal", tx.barkN);
            m.SetColor("_Color", sp.Foliage); m.SetColor("_BarkColor", sp.Bark);
            m.SetColor("_TranslucencyColor", sp.Translucency);
            m.SetFloat("_TreeHeight", sp.Height);
            m.SetFloat("_Wind", VegetationSetSO.Wind(sp.Height));
            m.SetFloat("_Flutter", sp.Name.Contains("birch") ? 0.09f : 0.04f);
            m.SetFloat("_Cutoff", 0.4f);
        }

        /// <summary>32 bytes a vertex instead of 64 (2026-12-27): place and texture place as they are, normal, tangent and colour (0..1) in one byte a number. The web build packs neither readable meshes nor the
        /// kinds' own file well: 0.7 MB less there, 0.3 MB in the file everybody loads, and half the memory.</summary>
        static void Pack(Mesh m)
        {
            var p = m.vertices; var n = m.normals; var t = m.tangents; var c = m.colors; var uv = m.uv; var tri = m.triangles; var bounds = m.bounds;
            if (n.Length != p.Length || t.Length != p.Length || c.Length != p.Length || uv.Length != p.Length) return;   // the far trees' quad
            var v = new PackedVertex[p.Length];
            for (int i = 0; i < v.Length; i++)
                v[i] = new PackedVertex { Pos = p[i], Normal = Signed(n[i]), Tangent = Signed(t[i]), Colour = c[i], Uv = uv[i] };
            m.Clear();
            m.SetVertexBufferParams(v.Length, new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3), new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.SNorm8, 4),
                new VertexAttributeDescriptor(VertexAttribute.Tangent, VertexAttributeFormat.SNorm8, 4), new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2));
            m.SetVertexBufferData(v, 0, 0, v.Length);
            m.SetTriangles(tri, 0, false); m.bounds = bounds;
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        struct PackedVertex { public Vector3 Pos; public uint Normal, Tangent; public Color32 Colour; public Vector2 Uv; }

        static uint Signed(Vector4 v)
        {
            uint B(float x) => (byte)(sbyte)Mathf.RoundToInt(Mathf.Clamp(x, -1f, 1f) * 127f);
            return B(v.x) | B(v.y) << 8 | B(v.z) << 16 | B(v.w) << 24;
        }

        static Mesh SaveMesh(string path, Mesh mesh)
        {
            Pack(mesh);
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null)
            {
                EditorUtility.CopySerialized(mesh, existing);
                existing.name = Path.GetFileNameWithoutExtension(path);
                UnityEngine.Object.DestroyImmediate(mesh);
                EditorUtility.SetDirty(existing);
                return existing;
            }
            mesh.name = Path.GetFileNameWithoutExtension(path);
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            AssetDatabase.CreateFolder(Path.GetDirectoryName(path).Replace('\\', '/'), Path.GetFileName(path));
        }

        /// <summary>Rows of the impostor quad: Rally/Tree reshapes each tree by height (the pine's stretched stem and flat crown,
        /// TreeVariety.Remap), and a quad cut into rows bends with it, so the impostor keeps the 3D tree's shape (2026-12-12).</summary>
        public const int QuadRows = 8;

        /// <summary>The impostor quad: x −w/2..w/2, y 0..h in <see cref="QuadRows"/> rows, uv 0..1 (the shader picks the atlas frame), cut off at
        /// <paramref name="top"/>: a frame is twice as tall as wide, a mountain birch fills the lower 43 % of it, and thousands of far quads
        /// shaded the empty rest (2026-12-23).</summary>
        static Mesh Quad(string name)
        {
            var mesh = new Mesh { name = name };
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var nrm = new List<Vector3>(); var tg = new List<Vector4>(); var col = new List<Color>();
            var tri = new List<int>();
            for (int row = 0; row <= QuadRows; row++)
            {
                float t = row / (float)QuadRows;
                v.Add(new Vector3(-0.5f, t, 0)); v.Add(new Vector3(0.5f, t, 0));
                uv.Add(new Vector2(0, t)); uv.Add(new Vector2(1, t));
                for (int k = 0; k < 2; k++) { nrm.Add(Vector3.forward); tg.Add(new Vector4(1, 0, 0, 1)); col.Add(Color.white); }
                if (row < QuadRows) { int a = row * 2; tri.AddRange(new[] { a, a + 3, a + 1, a, a + 2, a + 3 }); }
            }
            mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetNormals(nrm); mesh.SetTangents(tg); mesh.SetColors(col);
            mesh.SetTriangles(tri, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        // ---- impostor bake ----------------------------------------------------------------------------------------

        /// <summary>The far trees' atlas: 4 × 4 species in the order of the set, each 4 × 4 views of <see cref="FarW"/> × <see cref="FarH"/> (a 20 m tree is under 128 pixels high from 150 m on a 1080 screen).</summary>
        const int FarW = FrameW / 2, FarH = FrameH / 2, FarSpecies = 4, AtlasW = FarW * FrameCols * FarSpecies, AtlasH = FarH * FrameRows * FarSpecies;
        static readonly Color[] farAlbedo = new Color[AtlasW * AtlasH], farNormals = new Color[AtlasW * AtlasH];
        static bool CanBake => SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null && Shader.Find("Hidden/Rally/TreeBake") != null;

        /// <summary>Writes the atlases (the first six's upper two rows for the game, all sixteen for the kinds' file), the six's material and the quad all far trees share. Without a graphics device the ones there stay.</summary>
        static void SaveFar(VegetationSetSO set, TreeKindsSO kinds, string dir)
        {
            set.FarQuad = SaveMesh($"{dir}/far_quad.asset", Quad("far_quad"));
            if (!CanBake) { Debug.LogWarning("TreeBuilder: no graphics device: the far trees' pictures were not baked"); return; }
            for (int i = 0; i < farNormals.Length; i++) farNormals[i].a = farAlbedo[i].a;
            ProcTex.Dilate(farAlbedo, AtlasW, AtlasH, 4);
            ProcTex.Dilate(farNormals, AtlasW, AtlasH, 4);
            for (int i = 0; i < farNormals.Length; i++) farNormals[i].a = 1;
            (Texture2D, Texture2D) Save(string name, int rows)
            {
                int h = AtlasH / FarSpecies * rows; var a = new Color[AtlasW * h]; var n = new Color[AtlasW * h];
                Array.Copy(farAlbedo, AtlasW * (AtlasH - h), a, 0, a.Length); Array.Copy(farNormals, AtlasW * (AtlasH - h), n, 0, n.Length);   // (row 0 is the bottom)
                if (rows < FarSpecies)   // the cells after the six are the kinds': empty here
                    for (int y = 0; y < h / rows; y++) for (int x = AtlasW / FarSpecies * (VegetationSetSO.FirstKinds % FarSpecies); x < AtlasW; x++) { a[y * AtlasW + x] = Color.clear; n[y * AtlasW + x] = new Color(0.5f, 0.5f, 1f, 1f); }
                int size = Mathf.Max(AtlasW, h);
                // Frame-space normals are data, not a tangent-space normal map: linear, uncompressed-ish, no NormalMap packing. Half the pictures' size (2026-12-27): a far tree is some 50 pixels high.
                return (ProcTex.SavePng($"{dir}/{name}.png", a, AtlasW, h, imp => ProcTex.Colour(imp, size, cutout: true, clamp: true)),
                        ProcTex.SavePng($"{dir}/{name}_n.png", n, AtlasW, h, imp => { ProcTex.Colour(imp, size / 2, clamp: true); imp.sRGBTexture = false; }));
            }
            var (six, sixN) = Save("far_six", 2); (kinds.Far, kinds.FarNormal) = Save("far_sixteen", FarSpecies);
            var path = $"{dir}/far_trees.mat"; var shader = Shader.Find("Rally/Tree");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
            m.shader = shader; m.SetFloat("_Billboard", 1); m.enableInstancing = true;
            VegetationSetSO.FarAtlas(m, six, sixN, 2);
            EditorUtility.SetDirty(m);
            set.FarMaterial = m;
        }

        /// <summary>One species' views into the atlas, drawn at twice the size and averaged: a far crown keeps the share of sky it has. Returns the picture's width and height in metres.</summary>
        static Vector2 BakeFar(Mesh mesh, Material treeMat, int species)
        {
            var b = mesh.bounds;
            float radius = Mathf.Max(Mathf.Max(Mathf.Abs(b.min.x), Mathf.Abs(b.max.x)), Mathf.Max(Mathf.Abs(b.min.z), Mathf.Abs(b.max.z)));
            float height = b.max.y;
            float halfW = Mathf.Max(radius * 1.04f, height * 0.25f * 1.02f);   // frame aspect 1:2
            float halfH = halfW * FrameH / FrameW;
            var bake = new Material(Shader.Find("Hidden/Rally/TreeBake"));
            bake.SetTexture("_BaseMap", treeMat.GetTexture("_BaseMap"));
            bake.SetTexture("_BarkMap", treeMat.GetTexture("_BarkMap"));
            bake.SetColor("_Color", treeMat.GetColor("_Color"));
            bake.SetColor("_BarkColor", treeMat.GetColor("_BarkColor"));
            var rt = new RenderTexture(FrameW, FrameH, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            var read = new Texture2D(FrameW, FrameH, TextureFormat.RGBA32, false, true);
            var cmd = new CommandBuffer { name = "TreeBake" };
            var camGo = new GameObject("TreeBakeCamera") { hideFlags = HideFlags.HideAndDontSave };
            var cam = camGo.AddComponent<Camera>();
            cam.enabled = false;
            cam.orthographic = true; cam.orthographicSize = halfH; cam.aspect = halfW / halfH;
            cam.nearClipPlane = 0.1f; cam.farClipPlane = 2 * (radius + 5);
            for (int k = 0; k < Frames; k++)
            {
                float a = k / (float)Frames * Mathf.PI * 2;
                var d = new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a));
                var right = Vector3.Cross(Vector3.up, d);          // the shader's billboard right (= the bake camera's left: mirrored below)
                camGo.transform.SetPositionAndRotation(new Vector3(0, halfH, 0) + d * (radius + 5), Quaternion.LookRotation(-d, Vector3.up));
                bake.SetVector("_BakeRight", right);
                bake.SetVector("_BakeDir", d);
                for (int pass = 0; pass < 2; pass++)
                {
                    cmd.Clear();
                    cmd.SetRenderTarget(rt);
                    cmd.ClearRenderTarget(true, true, new Color(0, 0, 0, 0));
                    cmd.SetViewProjectionMatrices(cam.worldToCameraMatrix, cam.projectionMatrix);
                    cmd.DrawMesh(mesh, Matrix4x4.identity, bake, 0, pass);
                    Graphics.ExecuteCommandBuffer(cmd);
                    var prev = RenderTexture.active;
                    RenderTexture.active = rt;
                    read.ReadPixels(new Rect(0, 0, FrameW, FrameH), 0, 0);
                    read.Apply(false);
                    RenderTexture.active = prev;
                    var px = read.GetPixels();
                    int x0 = (species % FarSpecies * FrameCols + k % FrameCols) * FarW, y0 = ((FarSpecies - 1 - species / FarSpecies) * FrameRows + FrameRows - 1 - k / FrameCols) * FarH;   // frame 0 top left
                    var target = pass == 0 ? farAlbedo : farNormals;
                    for (int y = 0; y < FarH; y++)
                        for (int x = 0; x < FarW; x++)
                        {
                            Vector4 sum = Vector4.zero;
                            for (int q = 0; q < 4; q++)
                            {
                                var c = px[(2 * y + (q >> 1)) * FrameW + (FrameW - 1 - 2 * x - (q & 1))];   // camera right = −billboard right
                                sum += new Vector4(c.r * c.a, c.g * c.a, c.b * c.a, c.a);
                            }
                            target[(y0 + y) * AtlasW + x0 + x] = sum.w > 0 ? new Color(sum.x / sum.w, sum.y / sum.w, sum.z / sum.w, sum.w / 4) : Color.clear;
                        }
                }
            }
            cmd.Release();
            UnityEngine.Object.DestroyImmediate(camGo);
            rt.Release();
            UnityEngine.Object.DestroyImmediate(rt); UnityEngine.Object.DestroyImmediate(read); UnityEngine.Object.DestroyImmediate(bake);
            return new Vector2(halfW * 2, Mathf.Min(halfH * 2, height * 1.04f));
        }

        // ---- textures ---------------------------------------------------------------------------------------------

        /// <summary>Bark and leaves are in this mipmap limit group (QualitySettings): under the phone budget they are loaded at half size (GameController.PhoneBudget.cs, 28 Dec 2026).</summary>
        const string NearGroup = "Trees";

        static (Texture2D, Texture2D, Texture2D, Texture2D) Textures(string species, string dir, bool force)
        {
            string lp = $"{dir}/{species}_foliage.png", lnp = $"{dir}/{species}_foliage_n.png", bp = $"{dir}/{species}_bark.png", bnp = $"{dir}/{species}_bark_n.png";
            if (!force)
            {
                var a = AssetDatabase.LoadAssetAtPath<Texture2D>(lp); var b = AssetDatabase.LoadAssetAtPath<Texture2D>(lnp);
                var c = AssetDatabase.LoadAssetAtPath<Texture2D>(bp); var d = AssetDatabase.LoadAssetAtPath<Texture2D>(bnp);
                if (a && b && c && d) return (a, b, c, d);
            }
            var (leafTex, leafNTex) = Foliage(species, dir, true);
            var bark = BarkTextures.Make(species, out var barkH);
            var barkN = BarkNormals(barkH);
            return (leafTex, leafNTex,
                    ProcTex.SavePng(bp, bark, Tex, Tex, imp => { ProcTex.Colour(imp, Tex); imp.mipmapLimitGroupName = NearGroup; }),
                    ProcTex.SavePng(bnp, barkN, Tex, Tex, imp => { ProcTex.Normal(imp, Tex); imp.mipmapLimitGroupName = NearGroup; }));
        }

        static Color[] BarkNormals(float[] barkH)
        {
            var barkN = new Color[Tex * Tex];
            for (int half = 0; half < 2; half++)   // each half tiles on its own
            {
                var h = new float[256 * Tex];
                for (int y = 0; y < Tex; y++) for (int x = 0; x < 256; x++) h[y * 256 + x] = barkH[y * Tex + half * 256 + x];
                var n = ProcTex.NormalsFromHeight(h, 256, Tex, 4f);
                for (int y = 0; y < Tex; y++) for (int x = 0; x < 256; x++) barkN[y * Tex + half * 256 + x] = n[y * 256 + x];
            }
            return barkN;
        }

        /// <summary>The foliage atlas and its normal map; the shrub's is the birch sprays as they were before 2026-11-20 (same seed).</summary>
        static (Texture2D, Texture2D) Foliage(string species, string dir, bool force)
        {
            string lp = $"{dir}/{species}_foliage.png", lnp = $"{dir}/{species}_foliage_n.png";
            if (!force)
            {
                var a = AssetDatabase.LoadAssetAtPath<Texture2D>(lp); var b = AssetDatabase.LoadAssetAtPath<Texture2D>(lnp);
                if (a && b) return (a, b);
            }
            var leaf = new Canvas(Tex, Tex);
            var rnd = new Random((species == "shrub" ? "birch" : species).GetHashCode() & 0x7fffffff);
            switch (species)
            {
                case "spruce": FoliageAtlas.Spruce(leaf, rnd); break;
                case "pine": FoliageAtlas.Pine(leaf, rnd); break;
                case "shrub": FoliageAtlas.Shrub(leaf, rnd); break;
                case "broadleaf": FoliageAtlas.Broadleaf(leaf, rnd); break;
                default: FoliageAtlas.Birch(leaf, rnd); break;
            }
            var leafN = ProcTex.NormalsFromHeight(leaf.Height, Tex, Tex, 3f, wrap: false);
            ProcTex.Dilate(leaf.Px, Tex, Tex, 8);
            return (ProcTex.SavePng(lp, leaf.Px, Tex, Tex, imp => { ProcTex.Colour(imp, Tex, cutout: true, clamp: true); imp.mipmapLimitGroupName = NearGroup; }),
                    ProcTex.SavePng(lnp, leafN, Tex, Tex, imp => { ProcTex.Normal(imp, Tex, clamp: true); imp.mipmapLimitGroupName = NearGroup; }));
        }

        // ---- species ----------------------------------------------------------------------------------------------

        static float Smooth(float a, float b, float x) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, x));
        static float R(Random r, float a, float b) => a + (float)r.NextDouble() * (b - a);
        static Vector3 Horizontal(float az) => new Vector3(Mathf.Sin(az), 0, Mathf.Cos(az));
        const float Golden = 2.39996f;

        /// <summary>
        /// Norway spruce (gran): straight dark trunk, a dense conical crown to near the ground of drooping branch whorls,
        /// each branch a horizontal frond card plus a hanging "curtain" card (the comb-like hanging branchlets), tips
        /// upturned at the top, lengths jittered so the silhouette is not a perfect cone. 22 m at scale 1.
        /// </summary>
        static MeshBuilder Spruce(int lod)
        {
            var r = new Random(11);
            var mb = new MeshBuilder();
            const float H = 22f, crownBase = 1.0f;
            var trunk = new List<Vector3>(); var radii = new List<float>();
            int segs = lod == 0 ? 18 : lod == 1 ? 6 : 2;
            for (int i = 0; i <= segs; i++)
            {
                float y = H * i / segs;
                trunk.Add(new Vector3(Mathf.Sin(y * 0.37f) * 0.05f, y, Mathf.Cos(y * 0.29f) * 0.05f));
                radii.Add(0.30f * Mathf.Pow(1 - y / H, 0.9f) + 0.015f + 0.09f * Mathf.Exp(-y / 0.4f));
            }
            mb.Tube(trunk, radii, lod == 0 ? 9 : lod == 1 ? 6 : 4, y => Smooth(H * 0.45f, H * 0.75f, y), y => 0.35f + 0.65f * Smooth(0, H * 0.6f, y), y => 0.15f * y / H);
            Vector3 Axis(float y) => new Vector3(Mathf.Sin(y * 0.37f) * 0.05f, y, Mathf.Cos(y * 0.29f) * 0.05f);
            if (lod == 2)
            {
                // Skirts of steep hanging cards, each tier over the next one's root: the cone's outline without gaps (2026-12-26: flat tiers were a coat rack with sky between).
                for (float y = crownBase + 0.9f; y < H - 1.2f; y += Mathf.Lerp(1.9f, 1.2f, y / H))
                {
                    float t = (y - crownBase) / (H - crownBase), L = 0.55f + 3.3f * (1 - t);
                    int n = t < 0.5f ? 6 : 4;
                    for (int k = 0; k < n; k++)
                    {
                        var h = Horizontal(k * Mathf.PI * 2 / n + y * 1.9f);
                        mb.Card(Axis(y + 0.35f * L + 0.3f), (h * 0.95f + Vector3.down).normalized, Vector3.Cross(Vector3.up, h).normalized, L * 1.35f + 0.3f, 1.3f + L * 0.75f, 0, 0, CellSpruce(k & 1), p => SpruceNormal(p, H), 0.75f, 0.5f);
                    }
                }
                mb.Card(Axis(H - 2.6f), Vector3.up, Vector3.right, 2.8f, 1.4f, 0, 0, CellSpruce(0), p => SpruceNormal(p, H), 1f, 0.4f);
                mb.Card(Axis(H - 2.6f), Vector3.up, Vector3.forward, 2.8f, 1.4f, 0, 0, CellSpruce(1), p => SpruceNormal(p, H), 1f, 0.4f);
                return mb;
            }
            float spacing = lod == 0 ? 0.8f : 1.45f;
            int perWhorl = lod == 0 ? 5 : 4;
            float az0 = 0;
            for (float y = crownBase; y < H - 1.0f; y += spacing * R(r, 0.85f, 1.15f) * Mathf.Lerp(1.15f, lod == 0 ? 0.5f : 0.55f, y / H))   // closer whorls up the thin top, or it is a stack of discs (2026-12-26)
            {
                float t = (y - crownBase) / (H - crownBase);
                int n = perWhorl - (t > 0.45f ? 1 : 0) + (lod == 0 && r.NextDouble() < 0.4 ? 1 : 0);
                az0 += Golden;
                for (int k = 0; k < n; k++)
                {
                    if (r.NextDouble() < 0.07 && t < 0.8f) continue;                     // a missing branch: irregular silhouette
                    float az = az0 + k * Mathf.PI * 2 / n + R(r, -0.3f, 0.3f);
                    float L = (0.45f + 3.7f * Mathf.Pow(1 - t, 0.95f)) * R(r, 0.8f, 1.2f + 0.2f * t);
                    float elev = Mathf.Lerp(-28f, 22f, t * t) + R(r, -8, 8) * (1 + t);
                    var h = Horizontal(az);
                    var dir = (h * Mathf.Cos(elev * Mathf.Deg2Rad) + Vector3.up * Mathf.Sin(elev * Mathf.Deg2Rad)).normalized;
                    var side = Vector3.Cross(Vector3.up, h).normalized;
                    var start = Axis(y) + h * 0.05f;
                    if (lod == 0 && L > 1.4f)
                        mb.Tube(new List<Vector3> { start, start + dir * L * 0.5f, start + dir * L * 0.85f + Vector3.down * 0.05f * L }, new List<float> { 0.03f + 0.012f * L, 0.02f, 0.008f }, 3,
                            _ => 0.6f, _ => 0.45f, _ => 0.2f + 0.4f * t);
                    float bend = Mathf.Lerp(-0.22f, -0.05f, t);                               // fronds droop, more at the bottom
                    float sizeK = lod == 0 ? 1f + 0.35f * t : 1.3f + 0.5f * t;
                    float ao = 0.5f + 0.5f * t;
                    // Flat frond (seen from above and from the side as a dark layer) and the hanging curtain under it.
                    var flatSide = Turn(R(r, -15, 15), dir) * side;
                    mb.Card(start, dir, flatSide, L * 1.05f, (0.45f * L + 0.35f) * sizeK, lod == 0 ? 2 : 1, bend, CellSpruce(r.Next(2)), p => SpruceNormal(p, H), ao, 0.85f);
                    var hang = (Turn(65f + R(r, -10, 10), dir) * side).normalized;
                    mb.Card(start + Vector3.down * 0.05f, dir, hang, L, (0.38f * L + 0.35f) * sizeK * (lod == 0 ? 1f : 1.25f), lod == 0 ? 2 : 1, bend * 1.2f, CellSpruce(r.Next(2)), p => SpruceNormal(p, H), ao * 0.9f, 0.85f);
                }
            }
            // Leader: two crossed upright cards at the top.
            mb.Card(Axis(H - 1.6f), Vector3.up, Vector3.right, 1.8f, 0.9f, 0, 0, CellSpruce(0), p => SpruceNormal(p, H), 1f, 0.5f);
            mb.Card(Axis(H - 1.6f), Vector3.up, Vector3.forward, 1.8f, 0.9f, 0, 0, CellSpruce(1), p => SpruceNormal(p, H), 1f, 0.5f);
            return mb;
        }

        static Rect CellSpruce(int k) => new Rect(0, k * 0.5f, 1, 0.5f);
        /// <summary>Out of the cone: horizontal from the axis, tilted up as the cone does.</summary>
        static Vector3 SpruceNormal(Vector3 p, float H) => (new Vector3(p.x, 0, p.z).normalized + Vector3.up * 0.45f).normalized;

        /// <summary>
        /// Scots pine (furu): tall straight trunk, grey-brown plated below and orange-red above, no branches on the lower
        /// 62 %, a flattish irregular umbrella of upswept branches ending in tufts of needle clumps. 19 m at scale 1.
        /// </summary>
        static MeshBuilder Pine(int lod)
        {
            var r = new Random(23);
            var mb = new MeshBuilder();
            const float H = 19f, crownBase = 0.62f * H;
            Vector3 Axis(float y) => new Vector3(Mathf.Sin(y * 0.21f + 0.5f) * 0.22f * (y / H), y, Mathf.Sin(y * 0.17f + 2f) * 0.18f * (y / H));
            var trunk = new List<Vector3>(); var radii = new List<float>();
            int segs = lod == 0 ? 16 : lod == 1 ? 6 : 3;
            for (int i = 0; i <= segs; i++)
            {
                float y = H * 0.97f * i / segs;
                trunk.Add(Axis(y));
                radii.Add(0.30f * Mathf.Pow(1 - y / H, 0.75f) + 0.03f + 0.08f * Mathf.Exp(-y / 0.5f));
            }
            mb.Tube(trunk, radii, lod == 0 ? 9 : lod == 1 ? 6 : 4, y => Smooth(H * 0.35f, H * 0.6f, y), y => 0.4f + 0.6f * Smooth(0, H * 0.5f, y), y => 0.12f * y / H);
            var crownC = Axis(H * 0.82f);
            Func<Vector3, Vector3> nrm = p => { var d = p - crownC; d.y *= 1.8f; return (d.normalized + Vector3.up * 0.6f).normalized; };
            if (lod == 0)
                for (int k = 0; k < 4; k++)   // dead stubs on the bare stem
                {
                    float y = R(r, 3f, crownBase - 1f), az = R(r, 0, 6.28f);
                    var s = Axis(y);
                    mb.Tube(new List<Vector3> { s, s + (Horizontal(az) + Vector3.down * 0.2f).normalized * R(r, 0.3f, 0.7f) }, new List<float> { 0.03f, 0.01f }, 3, _ => 0.3f, _ => 0.4f, _ => 0f);
                }
            int branches = lod == 0 ? 11 : lod == 1 ? 10 : 8;   // (8 and 5 until 2026-12-26: a few tufts with sky between from 60 m on)
            float az0 = R(r, 0, 6.28f);
            for (int b = 0; b < branches; b++)
            {
                float t = (b + 0.5f) / branches, y = Mathf.Lerp(crownBase, H * 0.93f, t);
                az0 += Golden + R(r, -0.4f, 0.4f);
                var h = Horizontal(az0);
                float L = (1.6f + 3.4f * Mathf.Pow(1 - t, 0.7f)) * R(r, 0.75f, 1.2f);
                // Old pine (2026-12-10, phase 3): a flatter, wider top (the upper branches spread rather than climb) and branches
                // in clumps with sky between them (two in five carry their needles only at the tip).
                if (t > 0.6f) L *= 1.15f;
                float elev = Mathf.Lerp(16f, 38f, t) + R(r, -8, 8);
                var dir = (h * Mathf.Cos(elev * Mathf.Deg2Rad) + Vector3.up * Mathf.Sin(elev * Mathf.Deg2Rad)).normalized;
                var s = Axis(y);
                var p1 = s + dir * L * 0.55f;
                var p2 = p1 + (h + Vector3.up * 0.25f).normalized * L * 0.45f;   // the tip turns up: the umbrella
                bool sparse = lod < 2 && b % 5 >= 3;
                var path = new List<Vector3> { s, p1, p2 };
                float bk = lod == 0 ? 1f : 0.6f;   // thinner branches far away: bark must not outweigh the needles in a few pixels
                mb.Tube(path, new List<float> { (0.07f + 0.02f * L) * bk, 0.045f * bk, 0.02f * bk }, lod == 0 ? 5 : lod == 1 ? 4 : 3, _ => 0.5f, _ => 0.55f, _ => 0.4f);
                var tips = new List<(Vector3 at, Vector3 dir)>();
                int clumps = lod == 0 ? 7 : lod == 1 ? 5 : 2;
                for (int c = 0; c < clumps; c++)
                {
                    float u = Mathf.Lerp(sparse ? 0.8f : 0.45f, 1f, c / (float)Mathf.Max(1, clumps - 1));
                    if (sparse && c % 2 == 1) continue;
                    var at = u < 0.55f ? Vector3.Lerp(s, p1, u / 0.55f) : Vector3.Lerp(p1, p2, (u - 0.55f) / 0.45f);
                    tips.Add((at, (dir + Vector3.up * 0.4f + RandomDir(r) * 0.4f).normalized));
                }
                if (lod == 0)
                    for (int sb = 0; sb < 3; sb++)   // side branches, each with its own tufts
                    {
                        var at = Vector3.Lerp(s, p1, R(r, 0.5f, 1f));
                        var sd = (Turn(R(r, -70, 70), Vector3.up) * h + Vector3.up * R(r, 0.2f, 0.6f)).normalized;
                        float sl = L * R(r, 0.35f, 0.55f);
                        var end = at + sd * sl;
                        mb.Tube(new List<Vector3> { at, end }, new List<float> { 0.03f, 0.012f }, 3, _ => 0.5f, _ => 0.6f, _ => 0.6f);
                        tips.Add((Vector3.Lerp(at, end, 0.55f), (sd + Vector3.up * 0.5f).normalized));
                        tips.Add((end, (sd + Vector3.up * 0.3f + RandomDir(r) * 0.3f).normalized));
                    }
                foreach (var (at, td) in tips) PineClump(mb, r, at, td, lod, nrm, 0.55f + 0.45f * t);
            }
            for (int k = 0; k < (lod == 2 ? 1 : 3); k++) PineClump(mb, r, Axis(H * 0.96f), (Vector3.up + RandomDir(r) * 0.4f).normalized, lod, nrm, 1f);
            return mb;
        }

        /// <summary>A pine needle tuft: crossed cards from the twig outward, bigger and fewer at lower LODs.</summary>
        static void PineClump(MeshBuilder mb, Random r, Vector3 at, Vector3 dir, int lod, Func<Vector3, Vector3> nrm, float ao)
        {
            int cards = lod == 0 ? 3 : 2;
            float size = (lod == 0 ? 1.5f : lod == 1 ? 2.4f : 3.8f) * R(r, 0.8f, 1.2f);
            float spin = R(r, 0, 180);
            for (int c = 0; c < cards; c++)
            {
                var side = Turn(spin + c * 180f / cards, dir) * Perp(dir);
                int cell = r.Next(4);
                mb.Card(at - dir * size * 0.15f, dir, side, size, size * 0.95f, 0, 0, new Rect((cell & 1) * 0.5f, (cell >> 1) * 0.5f, 0.5f, 0.5f), nrm, ao, 0.9f);
            }
        }

        /// <summary>
        /// Birch (bjørk): slender white trunk with a black base, leaning a little, an oval crown of ascending branches,
        /// each with side branches, set with twig sprays that overlap into a full crown, and more sprays in the crown's core
        /// so it is a dense oval, not sparse arms. The default is the downy birch (Betula pubescens, Norway's commonest:
        /// short upright twiggy sprays, steeper branches, a narrower crown); <paramref name="pendula"/> gives the silver birch's
        /// long hanging streamers (the only form before 2026-12-10; it read as a weeping willow at a distance). 15 m at scale 1.
        /// </summary>
        static MeshBuilder Birch(int lod, int seed, bool pendula = false)
        {
            var r = new Random(seed);
            var mb = new MeshBuilder();
            const float H = 15f;
            float leanAz = R(r, 0, 6.28f), lean = R(r, 0.03f, 0.08f);
            Vector3 Axis(float y) => Horizontal(leanAz) * (lean * y + Mathf.Sin(y * 0.4f) * 0.12f) + Vector3.up * y;
            var trunk = new List<Vector3>(); var radii = new List<float>();
            int segs = lod == 0 ? 14 : lod == 1 ? 5 : 3;
            for (int i = 0; i <= segs; i++)
            {
                float y = H * 0.95f * i / segs;
                trunk.Add(Axis(y));
                radii.Add(0.16f * Mathf.Pow(1 - y / H, 0.9f) + 0.02f + 0.05f * Mathf.Exp(-y / 0.4f));
            }
            mb.Tube(trunk, radii, lod == 0 ? 9 : lod == 1 ? 6 : 4, y => Smooth(0.5f, 2.4f, y), y => 0.5f + 0.5f * Smooth(0, H * 0.4f, y), y => 0.2f * y / H);
            var crownC = Axis(H * 0.65f);
            Func<Vector3, Vector3> nrm = p => { var d = p - crownC; d.y *= 0.8f; return (d.normalized + Vector3.up * 0.25f).normalized; };
            int branches = lod == 0 ? 16 : lod == 1 ? 10 : 7;
            int twigs = lod == 0 ? 8 : lod == 1 ? 6 : 4;
            float size = lod == 0 ? 1.25f : lod == 1 ? 1.8f : 2.8f;
            float az0 = R(r, 0, 6.28f);
            // A twig spray from `at`, outward along `h`: downy birch out and a little up, short and broad; silver birch hanging
            // streamers, long and narrow. LOD 0 and 1 add a second card across it.
            void Spray(Vector3 at, Vector3 h, float t, float k)
            {
                var hangDir = pendula ? (h * R(r, 0.2f, 0.55f) + Vector3.down * 1f + RandomDir(r) * 0.25f).normalized
                                      : (h * R(r, 0.6f, 1f) + Vector3.up * R(r, 0.05f, 0.6f) + RandomDir(r) * 0.25f).normalized;
                var side = Vector3.Cross(hangDir, h).normalized;
                if (side.sqrMagnitude < 0.01f) side = Perp(hangDir);
                float len = (pendula ? R(r, 1.5f, 2.4f) : R(r, 1.05f, 1.6f)) * size * k, wid = (pendula ? R(r, 0.65f, 0.9f) : R(r, 0.8f, 1.05f)) * size * k;
                int cell = r.Next(2);
                mb.Card(at, hangDir, side, len, wid, lod == 2 ? 0 : 1, 0.15f, CellBirch(cell), nrm, 0.7f + 0.3f * t, 1f);
                mb.Card(at, hangDir, (Turn(R(r, 70, 100), hangDir) * side).normalized, len * 0.9f, wid * 0.85f, lod == 2 ? 0 : 1, 0.15f, CellBirch(1 - cell), nrm, 0.65f + 0.3f * t, 1f);
            }
            for (int b = 0; b < branches; b++)
            {
                float t = (b + 0.5f) / branches, y = Mathf.Lerp(H * 0.33f, H * 0.91f, t);
                az0 += Golden + R(r, -0.3f, 0.3f);
                var h = Horizontal(az0);
                float L = (2.2f + 2.8f * Mathf.Sin(Mathf.PI * (0.25f + 0.6f * (1 - t)))) * R(r, 0.8f, 1.15f) * (1 - 0.4f * t);
                if (!pendula) L *= 0.85f;                                              // downy: a narrower oval crown
                float elev = (pendula ? Mathf.Lerp(45f, 70f, t) : Mathf.Lerp(52f, 76f, t)) + R(r, -8, 8);
                var dir = (h * Mathf.Cos(elev * Mathf.Deg2Rad) + Vector3.up * Mathf.Sin(elev * Mathf.Deg2Rad)).normalized;
                var s = Axis(y);
                var p1 = s + dir * L * 0.55f;
                var p2 = p1 + (h * 1f + Vector3.down * (pendula ? 0.15f : -0.2f)).normalized * L * 0.5f;   // silver: arching over; downy: still rising
                float bk = lod == 0 ? 1f : 0.7f;
                mb.Tube(new List<Vector3> { s, p1, p2 }, new List<float> { (0.045f + 0.01f * L) * bk, 0.025f * bk, 0.01f }, lod == 0 ? 4 : 3, _ => 1f, _ => 0.6f, _ => 0.5f);
                Vector3 On(float u) => u < 0.55f ? Vector3.Lerp(s, p1, u / 0.55f) : Vector3.Lerp(p1, p2, Mathf.Clamp01((u - 0.55f) / 0.45f));
                for (int k = 0; k < twigs; k++)
                {
                    float u = Mathf.Lerp(0.25f, 1f, k / (float)Mathf.Max(1, twigs - 1)) + R(r, -0.05f, 0.05f);
                    Spray(On(u), h, t, 1f);
                }
                // Side branches (LOD 0, 1): out of the arch at ±30–60°, drooping, each with its own sprays.
                int sides = lod == 0 ? 2 : lod == 1 ? 1 : 0;
                for (int k = 0; k < sides; k++)
                {
                    var at = On(R(r, 0.35f, 0.75f));
                    var sh = Turn((k == 0 ? 1 : -1) * R(r, 30, 60), Vector3.up) * h;
                    float sl = L * R(r, 0.35f, 0.5f);
                    var end = at + (sh + Vector3.down * (pendula ? R(r, 0.1f, 0.4f) : R(r, -0.3f, 0.05f))).normalized * sl;   // downy: side shoots rise
                    if (lod == 0) mb.Tube(new List<Vector3> { at, end }, new List<float> { 0.018f, 0.007f }, 3, _ => 1f, _ => 0.65f, _ => 0.6f);
                    int n = lod == 0 ? 3 : 2;
                    for (int q = 0; q < n; q++) Spray(Vector3.Lerp(at, end, (q + 1f) / n), sh, t, 0.85f);
                }
            }
            // The crown's core: sprays on short shoots near the stem, so the crown is full from inside, not a few arms.
            int core = pendula ? (lod == 0 ? 10 : lod == 1 ? 5 : 3) : (lod == 0 ? 18 : lod == 1 ? 9 : 5);
            for (int k = 0; k < core; k++)
            {
                float t = (k + 0.5f) / core, y = Mathf.Lerp(H * 0.42f, H * 0.85f, t);
                var h = Horizontal(az0 + k * Golden * 1.3f);
                Spray(Axis(y) + h * R(r, 0.4f, 1.2f) * (1.2f - 0.6f * t), h, t, 0.9f);
            }
            // Top of the crown: a few upright twig cards so it ends in fine twigs, not a branch stump.
            int top = lod == 0 ? 6 : lod == 1 ? 3 : 2;
            for (int k = 0; k < top; k++)
            {
                var d = (Vector3.up + RandomDir(r) * 0.6f).normalized;
                mb.Card(Axis(H * 0.88f), d, Perp(d), (lod == 2 ? 2.6f : 1.8f) * R(r, 0.8f, 1.1f), 1.1f * (lod == 2 ? 1.6f : 1f), 0, -0.1f, CellBirch(k & 1), nrm, 1f, 1f);
            }
            return mb;
        }

        static Rect CellBirch(int k) => new Rect(0, k * 0.5f, 1, 0.5f);

        /// <summary>
        /// Mountain birch (fjellbjørk): 3–4 twisted stems from one base, low and wide and bushy: each stem with short
        /// side branches, all set with the birch's drooping twig sprays, crossed so the bush is as full as the birch. 6 m.
        /// </summary>
        static MeshBuilder MountainBirch(int lod)
        {
            var r = new Random(37);
            var mb = new MeshBuilder();
            const float H = 6f;
            int stems = lod == 0 ? 4 : lod == 1 ? 3 : 2;
            var crownC = new Vector3(0, H * 0.65f, 0);
            Func<Vector3, Vector3> nrm = p => { var d = p - crownC; d.y *= 0.9f; return (d.normalized + Vector3.up * 0.3f).normalized; };
            float size = lod == 0 ? 1.3f : lod == 1 ? 1.8f : 2.7f;
            void Spray(Vector3 at, Vector3 o, float y, float h, float k, bool second)
            {
                var d = (o * R(r, 0.5f, 1f) + Vector3.down * R(r, 0.2f, 0.8f) + Vector3.up * (y > h * 0.8f ? 0.9f : 0)).normalized;
                var side = Vector3.Cross(d, o).sqrMagnitude > 0.01f ? Vector3.Cross(d, o).normalized : Perp(d);
                float len = R(r, 1.1f, 1.6f) * size * k, wid = R(r, 0.75f, 1.05f) * size * k;
                int cell = r.Next(2);
                mb.Card(at, d, side, len, wid, lod == 2 ? 0 : 1, 0.1f, CellBirch(cell), nrm, 0.6f + 0.4f * y / h, 1f);
                if (second) mb.Card(at, d, (Turn(R(r, 70, 100), d) * side).normalized, len * 0.9f, wid * 0.85f, lod == 2 ? 0 : 1, 0.1f, CellBirch(1 - cell), nrm, 0.55f + 0.4f * y / h, 1f);
            }
            for (int s = 0; s < stems; s++)
            {
                float az = s * 6.28f / stems + R(r, -0.4f, 0.4f), tilt = R(r, 0.18f, 0.4f), ph = R(r, 0, 6.28f);
                float h = H * R(r, 0.75f, 1f);
                Vector3 P(float y) => Horizontal(az) * (tilt * y + Mathf.Sin(y * 1.3f + ph) * 0.18f) + Horizontal(az + 1.57f) * Mathf.Sin(y * 0.9f + ph) * 0.15f + Vector3.up * y;
                var pts = new List<Vector3>(); var rad = new List<float>();
                int segs = lod == 0 ? 7 : lod == 1 ? 4 : 2;
                for (int i = 0; i <= segs; i++) { float y = h * 0.9f * i / segs; pts.Add(P(y)); rad.Add(0.085f * (1 - 0.8f * y / h) + 0.01f); }
                mb.Tube(pts, rad, lod == 0 ? 6 : 4, y => Smooth(0.2f, 1.2f, y), y => 0.5f + 0.5f * Smooth(0, 3, y), y => 0.25f * y / H);
                int twigs = lod == 0 ? 14 : lod == 1 ? 8 : 5;
                for (int k = 0; k < twigs; k++)
                {
                    float y = Mathf.Lerp(h * 0.3f, h * 0.98f, k / (float)(twigs - 1));
                    Spray(P(y), Horizontal(az + R(r, -1.4f, 1.4f)), y, h, 1f, lod < 2 || (k & 1) == 0);
                }
                // Short side branches (LOD 0, 1): out and a little down, each ending in sprays — the bushy, wide shape.
                int sides = lod == 0 ? 3 : lod == 1 ? 2 : 0;
                for (int k = 0; k < sides; k++)
                {
                    float y = h * R(r, 0.35f, 0.75f);
                    var o = Horizontal(az + (k - (sides - 1) * 0.5f) * 1.3f + R(r, -0.3f, 0.3f));
                    var at = P(y);
                    var end = at + (o + Vector3.up * R(r, -0.1f, 0.35f)).normalized * R(r, 0.9f, 1.6f);
                    if (lod == 0) mb.Tube(new List<Vector3> { at, end }, new List<float> { 0.03f, 0.01f }, 3, _ => 1f, _ => 0.6f, _ => 0.4f);
                    Spray(Vector3.Lerp(at, end, 0.5f), o, y, h, 0.85f, true);
                    Spray(end, o, y, h, 0.9f, true);
                }
            }
            return mb;
        }

        /// <summary>Shrub above the tree line (dwarf birch / willow / juniper scrub): a low dome of leaf cards on a few twigs. 1.4 m.</summary>
        static MeshBuilder Shrub(int lod)
        {
            var r = new Random(41);
            var mb = new MeshBuilder();
            var c = new Vector3(0, 0.45f, 0);
            Func<Vector3, Vector3> nrm = p => (p - c * 0.6f).normalized;
            int cards = lod == 0 ? 22 : lod == 1 ? 10 : 5;
            if (lod == 0)
                for (int k = 0; k < 4; k++)
                {
                    var d = (Horizontal(k * 1.57f + 0.3f) * 0.6f + Vector3.up).normalized;
                    mb.Tube(new List<Vector3> { Vector3.zero, d * 0.9f }, new List<float> { 0.025f, 0.008f }, 3, _ => 0.3f, _ => 0.5f, _ => 0.3f);
                }
            for (int k = 0; k < cards; k++)
            {
                var o = Horizontal(k * Golden);
                var d = (o * R(r, 0.6f, 1f) + Vector3.up * R(r, 0.4f, 1f)).normalized;
                float size = (lod == 0 ? 0.75f : lod == 1 ? 1.0f : 1.4f) * R(r, 0.8f, 1.2f);
                mb.Card(new Vector3(0, R(r, 0.05f, 0.35f), 0) + o * 0.1f, d, Perp(d), size, size * 0.8f, 0, -0.1f, CellBirch(k & 1), nrm, 0.6f + 0.4f * d.y, 0.6f);
            }
            return mb;
        }

        /// <summary>
        /// Broadleaf (2026-12-12): aspen, grey alder, rowan and the garden trees of towns (maple, lime) in one round-crowned model —
        /// a straight grey trunk to about a third of the height, then 5–6 main limbs spreading at 35–60° that fork, set with
        /// outward-facing leaf sprays over a dome, more sprays in the core so it is full, not a few arms. Rally/Tree gives every
        /// tree its own height, width and one-sided crown (TreeVariety), so towns get round, oval and lopsided trees from it. 12 m.
        /// </summary>
        static MeshBuilder Broadleaf(int lod)
        {
            var r = new Random(53);
            var mb = new MeshBuilder();
            const float H = 12f, trunkTop = 0.36f * H;
            float leanAz = R(r, 0, 6.28f);
            Vector3 Axis(float y) => Horizontal(leanAz) * (0.03f * y + Mathf.Sin(y * 0.5f) * 0.06f) + Vector3.up * y;
            var trunk = new List<Vector3>(); var radii = new List<float>();
            int segs = lod == 0 ? 10 : lod == 1 ? 5 : 3;
            for (int i = 0; i <= segs; i++)
            {
                float y = H * 0.8f * i / segs;
                trunk.Add(Axis(y));
                radii.Add(0.2f * Mathf.Pow(1 - y / H, 1.1f) + 0.02f + 0.06f * Mathf.Exp(-y / 0.4f));
            }
            mb.Tube(trunk, radii, lod == 0 ? 9 : lod == 1 ? 6 : 4, y => Smooth(0.5f, 3f, y), y => 0.5f + 0.5f * Smooth(0, H * 0.4f, y), y => 0.15f * y / H);
            var crownC = Axis(H * 0.62f);
            Func<Vector3, Vector3> nrm = p => { var d = p - crownC; d.y *= 0.9f; return (d.normalized + Vector3.up * 0.3f).normalized; };
            float size = lod == 0 ? 1.8f : lod == 1 ? 2.4f : 3.6f;   // big, overlapping sprays: a closed dome, not arms (first bake 1.35 / 1.95 / 3.0 read sparse)
            void Spray(Vector3 at, Vector3 o, float t, float k)
            {
                var d = ((at - crownC).normalized * 0.7f + o * 0.5f + RandomDir(r) * 0.3f).normalized;   // outward over the dome
                var side = Vector3.Cross(d, Vector3.up).sqrMagnitude > 0.01f ? Vector3.Cross(d, Vector3.up).normalized : Perp(d);
                side = (Turn(R(r, -40, 40), d) * side).normalized;
                float len = R(r, 1.0f, 1.5f) * size * k, wid = R(r, 0.85f, 1.1f) * size * k;
                int cell = r.NextDouble() < 0.7 ? 0 : 1;   // round leaves mostly, some rowan
                mb.Card(at, d, side, len, wid, lod == 2 ? 0 : 1, -0.08f, CellBirch(cell), nrm, 0.7f + 0.3f * t, 1f);
                mb.Card(at, d, (Turn(R(r, 70, 100), d) * side).normalized, len * 0.9f, wid * 0.85f, lod == 2 ? 0 : 1, -0.08f, CellBirch(cell), nrm, 0.65f + 0.3f * t, 1f);
            }
            int limbs = lod == 0 ? 8 : lod == 1 ? 6 : 5;
            int twigs = lod == 0 ? 11 : lod == 1 ? 7 : 4;
            float az0 = R(r, 0, 6.28f);
            for (int b = 0; b < limbs; b++)
            {
                float t = (b + 0.5f) / limbs, y = Mathf.Lerp(trunkTop, H * 0.62f, t);
                az0 += Golden + R(r, -0.3f, 0.3f);
                var h = Horizontal(az0);
                float L = (3.6f - 1.2f * t) * R(r, 0.85f, 1.15f);
                float elev = Mathf.Lerp(35f, 60f, t) + R(r, -8, 8);
                var dir = (h * Mathf.Cos(elev * Mathf.Deg2Rad) + Vector3.up * Mathf.Sin(elev * Mathf.Deg2Rad)).normalized;
                var s0 = Axis(y);
                var p1 = s0 + dir * L * 0.55f;
                var p2 = p1 + (h * 0.8f + Vector3.up * 0.5f).normalized * L * 0.55f;   // the limb turns up into the dome
                float bk = lod == 0 ? 1f : 0.7f;
                mb.Tube(new List<Vector3> { s0, p1, p2 }, new List<float> { (0.07f + 0.012f * L) * bk, 0.04f * bk, 0.015f }, lod == 0 ? 5 : 3, _ => 1f, _ => 0.6f, _ => 0.45f);
                Vector3 On(float u) => u < 0.5f ? Vector3.Lerp(s0, p1, u / 0.5f) : Vector3.Lerp(p1, p2, (u - 0.5f) / 0.5f);
                for (int k = 0; k < twigs; k++) Spray(On(Mathf.Lerp(0.3f, 1f, k / (float)Mathf.Max(1, twigs - 1))), h, t, 1f);
                // A fork (LOD 0, 1): a second limb off the first, toward the side, with its own sprays.
                if (lod < 2)
                {
                    var at = On(R(r, 0.35f, 0.55f));
                    var fh = Turn((b % 2 == 0 ? 1 : -1) * R(r, 35, 60), Vector3.up) * h;
                    var end = at + (fh + Vector3.up * R(r, 0.3f, 0.8f)).normalized * L * R(r, 0.5f, 0.7f);
                    if (lod == 0) mb.Tube(new List<Vector3> { at, end }, new List<float> { 0.035f, 0.012f }, 3, _ => 1f, _ => 0.6f, _ => 0.5f);
                    int n = lod == 0 ? 5 : 2;
                    for (int q = 0; q < n; q++) Spray(Vector3.Lerp(at, end, (q + 1f) / n), fh, t, 0.9f);
                }
            }
            // The crown's core and top: sprays on short shoots near the axis, so the dome is full from inside and closes on top.
            int core = lod == 0 ? 40 : lod == 1 ? 16 : 10;
            for (int k = 0; k < core; k++)
            {
                float t = (k + 0.5f) / core, y = Mathf.Lerp(H * 0.48f, H * 0.95f, t);
                var h = Horizontal(az0 + k * Golden * 1.3f);
                Spray(Axis(Mathf.Min(y, H * 0.8f)) + h * R(r, 0.8f, 2.6f) * (1.25f - 0.6f * t) + Vector3.up * (y - Mathf.Min(y, H * 0.8f)), h, t, 0.95f);
            }
            return mb;
        }

        static Vector3 RandomDir(Random r) => new Vector3(R(r, -1, 1), R(r, -1, 1), R(r, -1, 1)).normalized;
        static Vector3 Perp(Vector3 d) { var p = Vector3.Cross(d, Mathf.Abs(d.y) < 0.9f ? Vector3.up : Vector3.right); return p.normalized; }

        // ---- mesh assembly ----------------------------------------------------------------------------------------

        /// <summary>Vertices, colours and triangles of one LOD; tubes for bark, bent cards for foliage.</summary>
        public sealed class MeshBuilder
        {
            readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
            readonly List<Vector4> tg = new List<Vector4>();
            readonly List<Vector2> uv = new List<Vector2>();
            readonly List<Color> col = new List<Color>();
            readonly List<int> tri = new List<int>();
            public int Triangles => tri.Count / 3;

            /// <summary>
            /// A bark tube along a polyline. u wraps around (repeats so a texel stays roughly square), v runs up in
            /// metres / tile; colour: r AO(y), g flex(y), b 0 (bark), a upper-bark blend(y).
            /// </summary>
            public void Tube(List<Vector3> pts, List<float> radii, int sides, Func<float, float> upper, Func<float, float> ao, Func<float, float> flex)
            {
                float circ = 2 * Mathf.PI * radii[0];
                int uRep = Mathf.Max(1, Mathf.RoundToInt(circ / 0.9f));
                float vTile = circ / uRep * 2f;            // the half-atlas is 1:2
                float len = 0;
                Vector3 prevSide = Vector3.zero;
                int baseIdx = v.Count;
                for (int i = 0; i < pts.Count; i++)
                {
                    if (i > 0) len += Vector3.Distance(pts[i], pts[i - 1]);
                    var dir = (i < pts.Count - 1 ? pts[i + 1] - pts[i] : pts[i] - pts[i - 1]).normalized;
                    if (i > 0 && i < pts.Count - 1) dir = ((pts[i + 1] - pts[i]).normalized + (pts[i] - pts[i - 1]).normalized).normalized;
                    var side = i == 0 ? Perp(dir) : Vector3.ProjectOnPlane(prevSide, dir).normalized;   // parallel transport: no twist
                    if (side.sqrMagnitude < 1e-4f) side = Perp(dir);
                    prevSide = side;
                    var other = Vector3.Cross(dir, side);
                    float y = pts[i].y;
                    for (int k = 0; k <= sides; k++)
                    {
                        float a = k / (float)sides * Mathf.PI * 2;
                        var radial = side * Mathf.Cos(a) + other * Mathf.Sin(a);
                        v.Add(pts[i] + radial * radii[i]);
                        n.Add(radial);
                        var t = Vector3.Cross(dir, radial).normalized;   // around the tube
                        tg.Add(new Vector4(t.x, t.y, t.z, 1));
                        uv.Add(new Vector2(k / (float)sides * uRep, len / vTile));
                        col.Add(new Color(ao(y), flex(y), 0, upper(y)));
                    }
                }
                int ring = sides + 1;
                for (int i = 0; i + 1 < pts.Count; i++)
                    for (int k = 0; k < sides; k++)
                    {
                        int a = baseIdx + i * ring + k, b = a + ring;
                        tri.Add(a); tri.Add(b); tri.Add(a + 1);
                        tri.Add(a + 1); tri.Add(b); tri.Add(b + 1);
                    }
            }

            /// <summary>
            /// A foliage card from <paramref name="at"/> along <paramref name="dir"/> (texture u: 0 at the twig base, 1 at
            /// the tip) and <paramref name="side"/> (v across, centred), in <paramref name="segments"/> + 1 pieces, each
            /// turned by <paramref name="bend"/> radians about the side axis (negative droops). Normal from
            /// <paramref name="normalOf"/> (out of the crown), AO and flex (more at the tip) in the colour, b = 1.
            /// </summary>
            public void Card(Vector3 at, Vector3 dir, Vector3 side, float length, float width, int segments, float bend, Rect cell, Func<Vector3, Vector3> normalOf, float ao, float flex)
            {
                int baseIdx = v.Count;
                side = side.normalized;
                var p = at; var d = dir.normalized;
                int pieces = segments + 1;
                float seg = length / pieces;
                for (int i = 0; i <= pieces; i++)
                {
                    float u = i / (float)pieces;
                    for (int s = 0; s < 2; s++)
                    {
                        var q = p + side * (s - 0.5f) * width * Mathf.Lerp(0.8f, 1f, u);
                        var nn = normalOf(q);
                        var t = Vector3.ProjectOnPlane(d, nn).normalized;
                        if (t.sqrMagnitude < 1e-4f) t = Perp(nn);
                        float w = Vector3.Dot(Vector3.Cross(nn, t), side) >= 0 ? 1 : -1;
                        v.Add(q); n.Add(nn); tg.Add(new Vector4(t.x, t.y, t.z, w));
                        uv.Add(new Vector2(cell.x + u * cell.width, cell.y + s * cell.height));
                        col.Add(new Color(Mathf.Lerp(ao * 0.75f, ao, u), flex * Mathf.Lerp(0.3f, 1f, u), 1, 0));
                    }
                    if (i < pieces)
                    {
                        p += d * seg;
                        var axis = Vector3.Cross(d, Vector3.up);
                        if (axis.sqrMagnitude > 1e-4f) d = Turn(bend * Mathf.Rad2Deg, axis.normalized) * d;   // Unity: +angle about d × up lifts d
                    }
                }
                for (int i = 0; i < pieces; i++)
                {
                    int a = baseIdx + i * 2;
                    tri.Add(a); tri.Add(a + 2); tri.Add(a + 1);
                    tri.Add(a + 1); tri.Add(a + 2); tri.Add(a + 3);
                }
            }

            /// <summary>
            /// Crown occlusion (2026-12-10, phase 2): foliage deep inside the crown is darker than at its skin. In 12 height
            /// slices the foliage's centre and its outermost radius (the hull, smoothed over neighbouring slices) are found; each
            /// foliage vertex's AO (colour r) is scaled by lerp(1 − <paramref name="strength"/>, 1, √(radius / hull)), and a
            /// little more toward the bottom of the crown. The impostor bake (TreeBake: albedo × AO) inherits it.
            /// </summary>
            public void CrownAo(float strength)
            {
                const int Slices = 12;
                float y0 = float.MaxValue, y1 = float.MinValue;
                for (int i = 0; i < v.Count; i++) if (col[i].b > 0.5f) { y0 = Mathf.Min(y0, v[i].y); y1 = Mathf.Max(y1, v[i].y); }
                if (y1 <= y0) return;
                var cx = new float[Slices]; var cz = new float[Slices]; var cn = new int[Slices]; var hull = new float[Slices];
                int Slice(float y) => Mathf.Clamp((int)((y - y0) / (y1 - y0) * Slices), 0, Slices - 1);
                for (int i = 0; i < v.Count; i++) if (col[i].b > 0.5f) { int s = Slice(v[i].y); cx[s] += v[i].x; cz[s] += v[i].z; cn[s]++; }
                for (int s = 0; s < Slices; s++) if (cn[s] > 0) { cx[s] /= cn[s]; cz[s] /= cn[s]; }
                for (int i = 0; i < v.Count; i++)
                    if (col[i].b > 0.5f) { int s = Slice(v[i].y); hull[s] = Mathf.Max(hull[s], new Vector2(v[i].x - cx[s], v[i].z - cz[s]).magnitude); }
                var smooth = new float[Slices];
                for (int s = 0; s < Slices; s++) smooth[s] = Mathf.Max(hull[s], 0.8f * Mathf.Max(s > 0 ? hull[s - 1] : 0, s < Slices - 1 ? hull[s + 1] : 0), 0.2f);
                for (int i = 0; i < v.Count; i++)
                {
                    if (col[i].b <= 0.5f) continue;
                    int s = Slice(v[i].y);
                    float depth = Mathf.Clamp01(new Vector2(v[i].x - cx[s], v[i].z - cz[s]).magnitude / smooth[s]);
                    float low = Mathf.Lerp(0.9f, 1f, (v[i].y - y0) / (y1 - y0));
                    var c = col[i]; c.r *= Mathf.Lerp(1 - strength, 1, Mathf.Sqrt(depth)) * low; col[i] = c;
                }
            }

            /// <summary>The leaves' built-in shade (colour r) times <paramref name="by"/>; returns its mean by area.</summary>
            public float LeafShade(float by)
            {
                if (by != 1f) for (int i = 0; i < col.Count; i++) if (col[i].b > 0.5f) { var c = col[i]; c.r = Mathf.Clamp01(c.r * by); col[i] = c; }
                float all = 0, sum = 0;
                for (int t = 0; t < tri.Count; t += 3)
                {
                    int a = tri[t], b = tri[t + 1], c = tri[t + 2];
                    if (col[a].b <= 0.5f) continue;
                    float area = Vector3.Cross(v[b] - v[a], v[c] - v[a]).magnitude; all += area; sum += area * (col[a].r + col[b].r + col[c].r) / 3f;
                }
                return all > 0 ? sum / all : 1f;
            }

            /// <summary>What one sees of the crown: the radius (95 %) and the top (99.5 %) of the leaf cards' points that pass the alpha test, by area.</summary>
            public Vector2 Visible(Texture2D leaves)
            {
                const int Grid = 12;
                var px = leaves.GetPixels32(); int w = leaves.width, h = leaves.height;
                var radius = new List<(float at, float area)>(); var height = new List<(float at, float area)>();
                for (int t = 0; t < tri.Count; t += 3)
                {
                    int a = tri[t], b = tri[t + 1], c = tri[t + 2];
                    if (col[a].b <= 0.5f) continue;
                    float area = Vector3.Cross(v[b] - v[a], v[c] - v[a]).magnitude;
                    for (int x = 0; x < Grid; x++)
                        for (int y = 0; x + y < Grid; y++)
                        {
                            float s = (x + 1f / 3f) / Grid, r = (y + 1f / 3f) / Grid, q = 1 - s - r;
                            var at = uv[a] * q + uv[b] * s + uv[c] * r;
                            if (px[Mathf.Clamp((int)(at.y * h), 0, h - 1) * w + Mathf.Clamp((int)(at.x * w), 0, w - 1)].a < 102) continue;
                            var p = v[a] * q + v[b] * s + v[c] * r;
                            radius.Add((new Vector2(p.x, p.z).magnitude, area)); height.Add((p.y, area));
                        }
                }
                return new Vector2(Share(radius, 0.95f), Share(height, 0.995f));

                static float Share(List<(float at, float area)> l, float share)
                {
                    l.Sort((m, n) => m.at.CompareTo(n.at));
                    float all = 0, sum = 0; foreach (var e in l) all += e.area;
                    foreach (var e in l) if ((sum += e.area) >= all * share) return e.at;
                    return 1f;
                }
            }

            /// <summary>This level's crown (<paramref name="has"/>) to the size of the near tree's (<paramref name="want"/>); the foot keeps its girth.</summary>
            public void Fit(Vector2 want, Vector2 has, float treeHeight)
            {
                float wide = want.x / has.x, tall = want.y / has.y;
                for (int i = 0; i < v.Count; i++)
                {
                    float k = Mathf.Lerp(1f, wide, Mathf.Clamp01(v[i].y / (0.25f * treeHeight)));
                    v[i] = new Vector3(v[i].x * k, v[i].y * tall, v[i].z * k);
                }
            }

            public Mesh ToMesh(string name)
            {
                var m = new Mesh { name = name };
                m.SetVertices(v); m.SetNormals(n); m.SetTangents(tg); m.SetUVs(0, uv); m.SetColors(col);
                m.SetTriangles(tri, 0);
                m.RecalculateBounds();
                return m;
            }
        }
    }
}
