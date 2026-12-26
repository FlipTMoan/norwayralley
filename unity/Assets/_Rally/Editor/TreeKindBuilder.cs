using System;
using System.Collections.Generic;
using UnityEngine;
using Random = System.Random;

namespace Rally.Editor
{
    /// <summary>
    /// The characteristic trees of 2026-12-26 (World/TreeHabitat TreeKind; tasks/plan_20261226_vegetation_types.md, group 1): one parametric broadleaf tree
    /// (<see cref="Form"/>: stems, limbs, a crown envelope, leaf sprays with the kind's own leaves) for silver birch, aspen, rowan, goat willow, grey alder, oak,
    /// ash and maple, and the narrow mountain spruce and the twisted pine. Leaves come from one shared atlas (<see cref="KindLeaves"/>).
    /// </summary>
    public static partial class TreeBuilder
    {
        /// <summary>A rotation about an axis in managed code (Quaternion.AngleAxis is the engine's: with this the builders also run outside Unity).</summary>
        static Quaternion Turn(float degrees, Vector3 axis)
        {
            float a = degrees * Mathf.Deg2Rad * 0.5f;
            axis = axis.normalized * Mathf.Sin(a);
            return new Quaternion(axis.x, axis.y, axis.z, Mathf.Cos(a));
        }

        /// <summary>
        /// Only the kinds after the first six (meshes, materials, impostors, their leaf atlas and bark) into the vegetation set:
        /// <c>-executeMethod Rally.Editor.TreeBuilder.RebuildKinds</c> with a display (the impostor bake needs a graphics device).
        /// </summary>
        [UnityEditor.MenuItem("Rally/Rebuild Tree Kinds Only")]
        public static void RebuildKinds()
        {
            var set = UnityEditor.AssetDatabase.LoadAssetAtPath<Rally.World.VegetationSetSO>("Assets/_Rally/Settings/VegetationSet.asset");
            Kinds(set, "Assets/_Rally/Settings/Trees");
            UnityEditor.AssetDatabase.SaveAssets();
        }

        static void Kinds(Rally.World.VegetationSetSO set, string dir)
        {
            if (set.Prototypes.Length != Rally.World.VegetationSetSO.SpeciesCount) Array.Resize(ref set.Prototypes, Rally.World.VegetationSetSO.SpeciesCount);
            var leaf = new Canvas(KindLeaves.Size, KindLeaves.Size);
            KindLeaves.Paint(leaf);
            var leafN = ProcTex.NormalsFromHeight(leaf.Height, leaf.W, leaf.H, 3f, wrap: false);
            ProcTex.Dilate(leaf.Px, leaf.W, leaf.H, 8);
            var leaves = ProcTex.SavePng($"{dir}/kinds_foliage.png", leaf.Px, leaf.W, leaf.H, imp => ProcTex.Colour(imp, KindLeaves.Size, cutout: true, clamp: true));
            var leavesN = ProcTex.SavePng($"{dir}/kinds_foliage_n.png", leafN, leaf.W, leaf.H, imp => ProcTex.Normal(imp, KindLeaves.Size / 2, clamp: true));
            var bark = KindLeaves.Bark(out var height);
            var old = (ProcTex.SavePng($"{dir}/oldtree_bark.png", bark, Tex, Tex, imp => ProcTex.Colour(imp, Tex)), ProcTex.SavePng($"{dir}/oldtree_bark_n.png", BarkNormals(height), Tex, Tex, imp => ProcTex.Normal(imp, Tex)));
            var birch = Textures("birch", dir, false); var broad = Textures("broadleaf", dir, false); var spruce = Textures("spruce", dir, false); var pine = Textures("pine", dir, false);
            // The bark's tint, silver birch to maple; the first five on the birch's or the smooth broadleaf bark, the big old trees on their own.
            var tint = new[] { Color.white, new Color(0.95f, 1f, 0.86f), new Color(0.90f, 0.86f, 0.80f), new Color(0.80f, 0.80f, 0.72f), new Color(0.85f, 0.88f, 0.85f), Color.white, Color.white, new Color(0.95f, 0.90f, 0.85f) };
            for (int i = 0; i < Forms.Length; i++)
            {
                var f = Forms[i];
                var b = i == 0 ? (birch.Item3, birch.Item4) : i < 5 ? (broad.Item3, broad.Item4) : old;
                MakePrototype(set, Rally.World.VegetationSetSO.FirstKinds + i, new Spec
                {
                    Name = f.Name, File = "kind_" + f.Name.Replace(' ', '_'), Height = f.H, TrunkRadius = f.Foot, Lods = f.H > 10f ? new Vector4(60, 150, 320, 900) : new Vector4(45, 110, 240, 700),
                    Bark = tint[i], Translucency = new Color(0.55f, 0.7f, 0.2f), Build = l => Leafy(f, l), Detail = 2,
                }, (leaves, leavesN, b.Item1, b.Item2), dir);
            }
            MakePrototype(set, Rally.World.VegetationSetSO.SpireSpruce, new Spec { Name = "mountain spruce", File = "kind_mountain_spruce", Height = 14f, TrunkRadius = 0.17f, Lods = new Vector4(60, 150, 320, 1000),
                Translucency = new Color(0.35f, 0.45f, 0.15f), Build = SpireSpruce, Detail = 2 }, spruce, dir);
            MakePrototype(set, Rally.World.VegetationSetSO.GnarledPine, new Spec { Name = "twisted pine", File = "kind_twisted_pine", Height = 6f, TrunkRadius = 0.17f, Lods = new Vector4(45, 110, 240, 700),
                Translucency = new Color(0.45f, 0.55f, 0.2f), Build = GnarledPine, Detail = 2 }, pine, dir);
            UnityEditor.EditorUtility.SetDirty(set);
        }

        /// <summary>A broadleaf tree's build, in metres at scale 1.</summary>
        public struct Form
        {
            public string Name;
            public int Seed, Stems, Limbs, Cell;
            /// <summary>Height; stem radius at the foot; where the crown starts (share of the height); the crown's greatest radius and where that lies (share of the crown's height).</summary>
            public float H, Foot, Base, Radius, Widest;
            /// <summary>How the stems spread and wander; the limbs' angle over the horizontal at the crown's foot and top; how crooked they are.</summary>
            public float Splay, Wander, Low, High, Crook;
            /// <summary>Leaf sprays at LOD 0, their length and width; how they hang (−1 straight down … 1 up); how much of the crown is hollow (0 full … 1 only the skin).</summary>
            public int Sprays;
            public float Length, Width, Hang, Hollow;
            /// <summary>Lumps in the crown's outline (0 smooth … 1 separate clouds on the boughs).</summary>
            public float Lumps;
            /// <summary>Metres up the stem over which the bark goes from the atlas's lower half to its upper (0: the lower half only).</summary>
            public float BarkTo;
        }

        public static readonly Form[] Forms =
        {
            new Form { Name = "silver birch", Seed = 201, Stems = 1, Limbs = 13, Cell = 0, H = 18f, Foot = 0.19f, Base = 0.28f, Radius = 3.3f, Widest = 0.42f, Splay = 0.03f, Wander = 0.25f, Low = 42, High = 72, Crook = 0.15f,
                Sprays = 200, Length = 1.75f, Width = 1.15f, Hang = -0.85f, Hollow = 0.3f, Lumps = 0.45f, BarkTo = 2.6f },
            new Form { Name = "aspen", Seed = 211, Stems = 1, Limbs = 12, Cell = 1, H = 17f, Foot = 0.20f, Base = 0.36f, Radius = 2.9f, Widest = 0.45f, Splay = 0.02f, Wander = 0.2f, Low = 38, High = 62, Crook = 0.25f,
                Sprays = 165, Length = 1.35f, Width = 1.15f, Hang = 0.15f, Hollow = 0.3f, Lumps = 0.45f, BarkTo = 3f },
            new Form { Name = "rowan", Seed = 223, Stems = 2, Limbs = 6, Cell = 2, H = 9f, Foot = 0.10f, Base = 0.24f, Radius = 2.3f, Widest = 0.5f, Splay = 0.10f, Wander = 0.2f, Low = 45, High = 68, Crook = 0.2f,
                Sprays = 125, Length = 1.15f, Width = 0.95f, Hang = 0.05f, Hollow = 0.3f, Lumps = 0.35f, BarkTo = 2f },
            new Form { Name = "goat willow", Seed = 227, Stems = 5, Limbs = 3, Cell = 3, H = 7f, Foot = 0.09f, Base = 0.16f, Radius = 3.0f, Widest = 0.5f, Splay = 0.36f, Wander = 0.35f, Low = 35, High = 65, Crook = 0.3f,
                Sprays = 150, Length = 1.05f, Width = 0.9f, Hang = 0.35f, Hollow = 0.35f, Lumps = 0.4f, BarkTo = 1.5f },
            new Form { Name = "grey alder", Seed = 229, Stems = 3, Limbs = 6, Cell = 4, H = 12f, Foot = 0.11f, Base = 0.12f, Radius = 2.3f, Widest = 0.36f, Splay = 0.10f, Wander = 0.3f, Low = 28, High = 60, Crook = 0.15f,
                Sprays = 190, Length = 1.25f, Width = 1.05f, Hang = 0.0f, Hollow = 0.25f, Lumps = 0.45f, BarkTo = 2f },
            new Form { Name = "oak", Seed = 233, Stems = 1, Limbs = 12, Cell = 5, H = 16f, Foot = 0.46f, Base = 0.20f, Radius = 7.2f, Widest = 0.45f, Splay = 0.02f, Wander = 0.35f, Low = 12, High = 52, Crook = 0.75f,
                Sprays = 300, Length = 2.0f, Width = 1.75f, Hang = 0.15f, Hollow = 0.5f, Lumps = 0.6f, BarkTo = 0f },
            new Form { Name = "ash", Seed = 239, Stems = 1, Limbs = 10, Cell = 6, H = 20f, Foot = 0.30f, Base = 0.36f, Radius = 4.6f, Widest = 0.55f, Splay = 0.02f, Wander = 0.2f, Low = 42, High = 70, Crook = 0.3f,
                Sprays = 160, Length = 1.75f, Width = 1.4f, Hang = 0.1f, Hollow = 0.5f, Lumps = 0.6f, BarkTo = 0.1f },
            new Form { Name = "maple", Seed = 241, Stems = 1, Limbs = 12, Cell = 7, H = 17f, Foot = 0.31f, Base = 0.20f, Radius = 5.6f, Widest = 0.42f, Splay = 0.02f, Wander = 0.15f, Low = 32, High = 68, Crook = 0.25f,
                Sprays = 260, Length = 1.7f, Width = 1.55f, Hang = 0.05f, Hollow = 0.4f, Lumps = 0.3f, BarkTo = 0.1f },
        };

        /// <summary>The atlas cell of a kind's leaves (KindLeaves: 2 columns, 4 rows).</summary>
        static Rect KindCell(int cell) => new Rect((cell & 1) * 0.5f, (cell >> 1) * 0.25f, 0.5f, 0.25f);

        /// <summary>
        /// The crown is an egg on its axis, <see cref="Form.Radius"/> wide at <see cref="Form.Widest"/>. The limbs grow from the stems towards its skin, the sprays sit in
        /// its outer shell round the limbs' ends (evenly by the golden angle, pulled to the nearest bough by <see cref="Form.Lumps"/>) and face outwards.
        /// Lower LODs have fewer and larger sprays on the same limbs, so the outline stays.
        /// </summary>
        public static MeshBuilder Leafy(Form f, int lod)
        {
            var r = new Random(f.Seed);
            var mb = new MeshBuilder();
            float y0 = f.Base * f.H, top = f.H - y0, bk = lod == 0 ? 1f : 0.75f;
            float leanAz = R(r, 0, 6.28f);
            // How wide the crown is at a height (share of the crown's height).
            float Wide(float t) => f.Radius * Mathf.Sqrt(Mathf.Max(0f, 1f - Mathf.Pow(t < f.Widest ? (f.Widest - t) / (f.Widest + 0.12f) : (t - f.Widest) / (1f - f.Widest), 2f)));
            var ends = new List<Vector3>();
            Func<float, Vector3> first = null;
            for (int s = 0; s < f.Stems; s++)
            {
                float az = leanAz + s * 6.2832f / f.Stems + R(r, -0.35f, 0.35f), tilt = f.Splay * R(r, 0.75f, 1.2f), ph = R(r, 0, 6.28f), h = f.H * (s == 0 ? 0.93f : R(r, 0.72f, 0.9f)), w = f.Wander;
                Vector3 P(float y) => Horizontal(az) * (tilt * y + (f.Stems > 1 ? 0.12f : 0f)) + (Horizontal(ph) * Mathf.Sin(y * 5f / f.H + ph) + Horizontal(ph + 1.7f) * Mathf.Sin(y * 8f / f.H)) * w * (y / f.H) + Vector3.up * y;
                if (s == 0) first = P;
                var pts = new List<Vector3>(); var rad = new List<float>();
                int segs = lod == 0 ? 12 : lod == 1 ? 6 : 3;
                float foot = f.Foot * (s == 0 ? 1f : 0.8f);
                for (int i = 0; i <= segs; i++)
                {
                    float y = h * 0.95f * i / segs;
                    pts.Add(P(y)); rad.Add(foot * Mathf.Pow(1f - y / h, 0.85f) + 0.012f + foot * 0.45f * Mathf.Exp(-y / (foot * 2.2f)));
                }
                mb.Tube(pts, rad, lod == 0 ? (f.Foot > 0.25f ? 10 : 7) : lod == 1 ? 6 : 4, y => f.BarkTo <= 0 ? 0f : f.BarkTo < 0.2f ? 1f : Smooth(f.BarkTo * 0.25f, f.BarkTo, y), y => 0.5f + 0.5f * Smooth(0, f.H * 0.4f, y), y => 0.12f * y / f.H);
                float a0 = R(r, 0, 6.28f);
                for (int b = 0; b < f.Limbs; b++)
                {
                    float t = (b + 0.3f) / f.Limbs, y = Mathf.Lerp(y0 * 0.95f, h * 0.9f, t);
                    a0 += Golden + R(r, -0.35f, 0.35f);
                    var o = f.Stems > 1 ? (Horizontal(a0) + Horizontal(az) * 0.8f).normalized : Horizontal(a0);
                    float elev = (Mathf.Lerp(f.Low, f.High, t) + R(r, -7, 7)) * Mathf.Deg2Rad;
                    var at = P(y);
                    var dir = (o * Mathf.Cos(elev) + Vector3.up * Mathf.Sin(elev)).normalized;
                    float reach = Mathf.Max(0.5f, Wide(Mathf.Clamp01((y - y0) / top + 0.18f)) * R(r, 0.62f, 0.85f)) / Mathf.Max(0.35f, Mathf.Cos(elev));
                    reach = Mathf.Min(reach, (f.H * 0.92f - y) / Mathf.Max(0.15f, Mathf.Sin(elev)));
                    var path = new List<Vector3> { at }; var pr = new List<float>();
                    float r0 = Mathf.Min(foot * Mathf.Pow(1f - y / h, 0.85f) * 0.72f, 0.022f * reach + 0.02f) * bk;
                    pr.Add(r0);
                    int n = lod == 0 ? (f.Crook > 0.5f ? 5 : 3) : 2;
                    var d = dir;
                    for (int k = 1; k <= n; k++)
                    {
                        d = (d + RandomDir(r) * f.Crook * 0.55f + Vector3.up * 0.08f).normalized;
                        path.Add(path[k - 1] + d * reach / n); pr.Add(Mathf.Lerp(r0, 0.012f, k / (float)n));
                    }
                    if (lod < 2 || b % 2 == 0) mb.Tube(path, pr, lod == 0 ? (r0 > 0.06f ? 6 : 4) : 3, _ => f.BarkTo <= 0 ? 0f : 1f, _ => 0.6f, _ => 0.4f);
                    ends.Add(path[n]); ends.Add(Vector3.Lerp(path[n - 1], path[n], 0.35f));
                    int forks = lod == 0 ? 2 : lod == 1 ? 1 : 0;
                    for (int k = 0; k < forks; k++)
                    {
                        var fa = Vector3.Lerp(path[Mathf.Max(0, n - 2)], path[n - 1], R(r, 0.4f, 1f));
                        var fd = (Turn((k == 0 ? 1 : -1) * R(r, 30, 60), Vector3.up) * dir + Vector3.up * R(r, 0f, 0.35f)).normalized;
                        var fe = fa + fd * reach * R(r, 0.35f, 0.55f);
                        mb.Tube(new List<Vector3> { fa, fe }, new List<float> { r0 * 0.45f, 0.008f }, 3, _ => f.BarkTo <= 0 ? 0f : 1f, _ => 0.6f, _ => 0.5f);
                        ends.Add(fe);
                    }
                }
                ends.Add(P(h * 0.95f));
            }
            Vector3 Mid(float t) => f.Stems > 1 ? new Vector3(0, y0 + top * t, 0) : first(Mathf.Min(y0 + top * t, f.H * 0.93f)) + Vector3.up * Mathf.Max(0f, y0 + top * t - f.H * 0.93f);
            var mid = Mid(f.Widest);
            Func<Vector3, Vector3> nrm = p => { var q = p - mid; q.y *= f.Radius / (top * 0.5f); return (q.normalized + Vector3.up * 0.3f).normalized; };
            int count = lod == 0 ? f.Sprays : lod == 1 ? f.Sprays * 2 / 5 : f.Sprays / 6;
            float size = lod == 0 ? 1f : lod == 1 ? 1.5f : 2.5f;
            var cell = KindCell(f.Cell);
            int tips = lod < 2 ? Mathf.Min(ends.Count, count / 2) : 0;   // every bough ends in leaves, none in a bare spike; the rest fill the crown
            for (int k = 0; k < count; k++)
            {
                bool tip = k < tips;
                float t = tip ? Mathf.Clamp01((ends[k * ends.Count / tips].y - y0) / top) : Mathf.Pow((k - tips + 0.5f) / (count - tips), 0.85f), az = k * Golden + leanAz;
                float depth = Mathf.Lerp(R(r, 0.25f, 1f), 1f, f.Hollow);
                var axis = Mid(t);
                var at = axis + Horizontal(az) * Wide(t) * 0.93f * Mathf.Sqrt(depth);
                // To the nearest bough's end: clouds of leaves with sky between them, on the lumpy ones.
                var near = ends[0]; float best = float.MaxValue;
                foreach (var e in ends) { float dd = (e - at).sqrMagnitude; if (dd < best) { best = dd; near = e; } }
                at = Vector3.Lerp(at, near + RandomDir(r) * f.Length * 0.8f, f.Lumps * R(r, 0.45f, 1f));
                if (tip) at = ends[k * ends.Count / tips] + RandomDir(r) * f.Length * 0.15f;
                if (at.y < 0.35f) at.y = 0.35f + 0.3f * (float)r.NextDouble();
                var outw = at - axis; outw.y = 0; outw = outw.sqrMagnitude > 0.01f ? outw.normalized : Horizontal(az);
                float up = f.Hang + R(r, -0.35f, 0.35f) + 0.5f * Smooth(0.75f, 1f, t);
                bool hangs = f.Hang < -0.5f;
                var d = hangs ? (outw * R(r, 0.15f, 0.5f) + Vector3.up * (t > 0.88f ? 0.6f : -1f) + RandomDir(r) * 0.2f).normalized
                              : (outw * R(r, 0.7f, 1f) + Vector3.up * up + RandomDir(r) * 0.35f).normalized;
                var side = Vector3.Cross(d, Vector3.up).sqrMagnitude > 0.02f ? Vector3.Cross(d, Vector3.up).normalized : Horizontal(az + 1.57f);
                side = (Turn(R(r, -50, 50), d) * side).normalized;
                float len = f.Length * size * R(r, 0.8f, 1.2f), wid = f.Width * size * R(r, 0.8f, 1.15f), ao = 0.68f + 0.32f * t;
                var from = at - d * len * 0.45f;
                mb.Card(from, d, side, len, wid, lod == 0 ? 1 : 0, hangs ? 0.1f : -0.12f, cell, nrm, ao, 1f);
                if (lod < 2 || (k & 1) == 0) mb.Card(from, d, (Turn(R(r, 65, 105), d) * side).normalized, len * 0.92f, wid * 0.9f, 0, 0, cell, nrm, ao * 0.95f, 1f);
            }
            return mb;
        }

        /// <summary>
        /// The mountain's spruce: a spire. Short drooping branches in dense whorls from the ground up, a third as wide as the lowland tree. 14 m.
        /// </summary>
        public static MeshBuilder SpireSpruce(int lod)
        {
            var r = new Random(251);
            var mb = new MeshBuilder();
            const float H = 14f;
            var trunk = new List<Vector3>(); var radii = new List<float>();
            int segs = lod == 0 ? 12 : lod == 1 ? 5 : 2;
            Vector3 Axis(float y) => new Vector3(Mathf.Sin(y * 0.4f) * 0.06f, y, Mathf.Cos(y * 0.33f) * 0.06f);
            for (int i = 0; i <= segs; i++) { float y = H * i / segs; trunk.Add(Axis(y)); radii.Add(0.17f * Mathf.Pow(1 - y / H, 0.9f) + 0.012f + 0.05f * Mathf.Exp(-y / 0.3f)); }
            mb.Tube(trunk, radii, lod == 0 ? 7 : 4, y => Smooth(H * 0.45f, H * 0.75f, y), y => 0.4f + 0.6f * Smooth(0, H * 0.6f, y), y => 0.12f * y / H);
            if (lod == 2)
            {
                // Skirts of hanging cards, one over the other: the spire's outline.
                for (float y = 0.9f; y < H - 0.8f; y += 1.05f)
                    for (int k = 0; k < 4; k++)
                    {
                        var h = Horizontal(k * 1.5708f + y * 1.9f);
                        float L = 0.75f + 1.3f * Mathf.Pow(1 - y / H, 0.75f);
                        mb.Card(Axis(y + 0.45f), (h * 0.8f + Vector3.down).normalized, Vector3.Cross(Vector3.up, h).normalized, L * 1.3f, 1.0f + L * 0.7f, 0, 0, CellSpruce(k & 1), p => SpruceNormal(p, H), 0.6f + 0.4f * y / H, 0.5f);
                    }
                foreach (var sd in new[] { Vector3.right, Vector3.forward }) mb.Card(Axis(H - 1.5f), Vector3.up, sd, 1.6f, 0.7f, 0, 0, CellSpruce(0), p => SpruceNormal(p, H), 1f, 0.5f);
                return mb;
            }
            float az0 = 0, spacing = lod == 0 ? 0.4f : 0.8f;
            for (float y = 0.5f; y < H - 0.7f; y += spacing * R(r, 0.85f, 1.15f))
            {
                float t = y / H;
                int n = lod == 0 ? 5 : 4;
                az0 += Golden;
                for (int k = 0; k < n; k++)
                {
                    if (r.NextDouble() < 0.12) continue;
                    var h = Horizontal(az0 + k * 6.2832f / n + R(r, -0.3f, 0.3f));
                    float L = (0.36f + 1.25f * Mathf.Pow(1 - t, 0.75f)) * R(r, 0.75f, 1.3f);
                    float elev = Mathf.Lerp(-34f, 14f, t * t) + R(r, -8, 8);
                    var dir = (h * Mathf.Cos(elev * Mathf.Deg2Rad) + Vector3.up * Mathf.Sin(elev * Mathf.Deg2Rad)).normalized;
                    var side = Vector3.Cross(Vector3.up, h).normalized;
                    float ao = 0.55f + 0.45f * t, wid = (0.45f * L + 0.55f) * (lod == 0 ? 1f : 1.5f);
                    mb.Card(Axis(y), dir, Turn(R(r, -15, 15), dir) * side, L * 1.1f, wid, lod == 0 ? 1 : 0, -0.2f, CellSpruce(r.Next(2)), p => SpruceNormal(p, H), ao, 0.7f);
                    mb.Card(Axis(y), dir, (Turn(70f + R(r, -10, 10), dir) * side).normalized, L, wid, 0, 0, CellSpruce(r.Next(2)), p => SpruceNormal(p, H), ao * 0.9f, 0.7f);
                }
            }
            foreach (var sd in new[] { Vector3.right, Vector3.forward }) mb.Card(Axis(H - 1.2f), Vector3.up, sd, 1.35f, 0.5f, 0, 0, CellSpruce(0), p => SpruceNormal(p, H), 1f, 0.5f);
            return mb;
        }

        /// <summary>The bog's and the outer coast's pine: low, a bent and twisted stem, a few crooked boughs to one side, the needles in flat clumps. 6 m.</summary>
        public static MeshBuilder GnarledPine(int lod)
        {
            var r = new Random(257);
            var mb = new MeshBuilder();
            const float H = 6f;
            Vector3 Axis(float y) => new Vector3(0.55f * Mathf.Sin(y * 0.75f) + 0.05f * y * y, y, 0.4f * Mathf.Sin(y * 1.05f + 0.8f) - 0.28f);
            var trunk = new List<Vector3>(); var radii = new List<float>();
            int segs = lod == 0 ? 12 : lod == 1 ? 6 : 3;
            for (int i = 0; i <= segs; i++) { float y = H * 0.9f * i / segs; trunk.Add(Axis(y)); radii.Add(0.17f * Mathf.Pow(1 - y / H, 0.7f) + 0.02f + 0.08f * Mathf.Exp(-y / 0.3f)); }
            mb.Tube(trunk, radii, lod == 0 ? 8 : lod == 1 ? 6 : 4, y => 0.6f * Smooth(H * 0.45f, H * 0.8f, y), y => 0.45f + 0.55f * Smooth(0, H * 0.4f, y), y => 0.1f * y / H);
            var c = Axis(H * 0.72f);
            Func<Vector3, Vector3> nrm = p => { var d = p - c; d.y *= 1.6f; return (d.normalized + Vector3.up * 0.6f).normalized; };
            void Clump(Vector3 at, Vector3 dir, float ao)
            {
                float size = (lod == 0 ? 1.05f : lod == 1 ? 1.45f : 2.4f) * R(r, 0.8f, 1.25f), spin = R(r, 0, 180);
                int cards = lod == 0 ? 3 : 2;
                for (int q = 0; q < cards; q++)
                {
                    int cell = r.Next(4);
                    mb.Card(at - dir * size * 0.2f, dir, Turn(spin + q * 180f / cards, dir) * Perp(dir), size, size, 0, 0, new Rect((cell & 1) * 0.5f, (cell >> 1) * 0.5f, 0.5f, 0.5f), nrm, ao, 0.7f);
                }
            }
            int boughs = lod == 0 ? 12 : lod == 1 ? 10 : 8;
            for (int b = 0; b < boughs; b++)
            {
                float t = (b + 0.4f) / boughs, y = Mathf.Lerp(H * 0.34f, H * 0.88f, t);
                float az = 0.4f + b * Golden + R(r, -0.4f, 0.4f);
                var h = (Horizontal(az) + new Vector3(0.55f, 0, 0.1f)).normalized;                       // the wind side is short
                float L = (0.9f + 1.5f * Mathf.Sin(3.1f * (0.25f + 0.6f * (1 - t)))) * R(r, 0.7f, 1.2f);
                var path = new List<Vector3> { Axis(y) }; var pr = new List<float> { 0.055f };
                var d = (h + Vector3.up * R(r, -0.05f, 0.45f)).normalized;
                int n = lod == 0 ? 4 : 2;
                for (int k = 1; k <= n; k++) { d = (d + RandomDir(r) * 0.5f + Vector3.up * 0.12f).normalized; path.Add(path[k - 1] + d * L / n); pr.Add(Mathf.Lerp(0.055f, 0.012f, k / (float)n)); }
                mb.Tube(path, pr, lod == 0 ? 5 : 3, _ => 0.45f, _ => 0.6f, _ => 0.35f);
                int clumps = lod == 0 ? 6 : lod == 1 ? 4 : 2;
                for (int k = 0; k < clumps; k++)
                {
                    float u = clumps == 1 ? 1f : Mathf.Lerp(0.4f, 1f, k / (float)(clumps - 1));
                    var at = Vector3.Lerp(path[n / 2], path[n], (u - 0.4f) / 0.6f) + RandomDir(r) * 0.2f;
                    Clump(at, (d * 0.5f + Vector3.up * 0.8f + RandomDir(r) * 0.4f).normalized, 0.6f + 0.4f * t);
                }
            }
            for (int k = 0; k < (lod == 2 ? 1 : 3); k++) Clump(Axis(H * 0.88f) + RandomDir(r) * 0.15f, (Vector3.up + RandomDir(r) * 0.5f).normalized, 1f);
            return mb;
        }
    }
}
