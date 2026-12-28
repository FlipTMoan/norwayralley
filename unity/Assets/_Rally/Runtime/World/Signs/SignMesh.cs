using System;
using System.Collections.Generic;
using Rally.Core;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.World
{
    /// <summary>
    /// The geometry of a tile's sign posts: galvanised round posts (sunk <see cref="PostSink"/> m into the ground so a
    /// later, finer DTM never shows their foot), each plate cut to its real outline with a face, an aluminium back and a
    /// rim, mounted in front of the post on two clamp brackets. Wide plates (direction signs) stand on two posts. One mesh
    /// per tile, a sub-mesh per atlas page; vertex colour alpha 1 = take the atlas texel, 0 = the vertex colour (metal).
    /// </summary>
    public static class SignMesh
    {
        public const float PostRadius = 0.03f, WidePostRadius = 0.04f, PostSink = 0.5f;
        /// <summary>Plates' lower edge: signs, 9xx markers, and the bar of a road barrier (930, SignPlacement.ClosedEndBarrier: top at 1 m).</summary>
        public const float PlateBottom = 1.5f, MarkerBottom = 0.6f, BarrierBottom = 0.75f, PlateGap = 0.06f, Thickness = 0.012f, Standoff = 0.035f;
        public const float TwoPostWidth = 1.3f;
        /// <summary>Spacing of the undrawn collision capsules along a barrier's bar (a car is wider).</summary>
        public const float BarrierColliderStep = 0.9f;
        /// <summary>The post's top (under its cap) stands this far over the top plate's upper edge.</summary>
        public const float PostOverTop = 0.02f;
        static readonly Color PostColour = new Color(0.60f, 0.62f, 0.62f, 0f), BackColour = new Color(0.66f, 0.68f, 0.69f, 0f),
            RimColour = new Color(0.78f, 0.79f, 0.80f, 0f), BracketColour = new Color(0.42f, 0.43f, 0.44f, 0f), CapColour = new Color(0.08f, 0.08f, 0.08f, 0f);

        /// <summary>One drawn plate, for tests: world centre of its face and the face's normal.</summary>
        public struct PlateInfo { public float3 Centre, Normal; public float Width, Height; public string Key; }

        /// <summary>A/B: <c>&amp;mem=0</c> in a link builds every chunk with new lists, as before 2026-12-28.</summary>
        public static bool KeepLists = true;

        sealed class Builder
        {
            public readonly List<Vector3> V = new List<Vector3>(); public readonly List<Vector3> N = new List<Vector3>();
            public readonly List<Color> C = new List<Color>(); public readonly List<Vector2> UV = new List<Vector2>();
            public readonly Dictionary<int, List<int>> Tris = new Dictionary<int, List<int>>();
            public List<int> T(int page) { if (!Tris.TryGetValue(page, out var l)) Tris[page] = l = new List<int>(); return l; }
            public int Add(float3 p, float3 n, Color c, Vector2 uv) { V.Add(p); N.Add(n); C.Add(c); UV.Add(uv); return V.Count - 1; }

            /// <summary>The last build's, its lists with the room they have: new ones for every chunk grew by doubling, 7 MB asked for in one frame when a chunk was built again after
            /// the ground changed, and the web heap, which cannot collect within a frame, took 64 MB for it for good (central Oslo at phone size, 2026-12-27).</summary>
            static Builder kept;
            public static Builder Take()
            {
                var b = kept ?? new Builder(); kept = null;   // a second build meanwhile gets its own
                b.V.Clear(); b.N.Clear(); b.C.Clear(); b.UV.Clear(); foreach (var l in b.Tris.Values) l.Clear();
                return b;
            }
            public void Give() => kept = KeepLists ? this : null;
        }

        /// <summary>
        /// Builds the mesh for <paramref name="posts"/> relative to <paramref name="origin"/> (x = E, z = N, y = height).
        /// <paramref name="faceOf"/> gives each design's painted atlas face (null: the plate is skipped).
        /// <paramref name="postFeet"/> receives every post's foot (world-relative to origin, for colliders).
        /// </summary>
        public static Mesh Build(IReadOnlyList<SignPost> posts, Utm33 origin, Func<Utm33, float> ground, Func<SignDesign, SignAtlas.Face> faceOf,
            List<int> pagesUsed, List<(float3 foot, float height, float radius)> postFeet = null, List<PlateInfo> plates = null)
            => Build(posts, origin, (p, _) => ground(p), faceOf, pagesUsed, postFeet, plates);

        /// <summary>Build with the ground at a level: <paramref name="ground"/>(point, <see cref="SignPost.Level"/>).</summary>
        public static Mesh Build(IReadOnlyList<SignPost> posts, Utm33 origin, Func<Utm33, float, float> ground, Func<SignDesign, SignAtlas.Face> faceOf,
            List<int> pagesUsed, List<(float3 foot, float height, float radius)> postFeet = null, List<PlateInfo> plates = null)
        {
            Mesh mesh = null;
            var steps = BuildSteps(posts, origin, ground, faceOf, pagesUsed, m => mesh = m, postFeet, plates);
            while (steps.MoveNext()) { }
            return mesh;
        }

        /// <summary>Posts per step of <see cref="BuildSteps"/>: a town tile (~1 000 posts) was one 0.2–0.5 s step in the editor drives of 2026-11-28.</summary>
        public const int PostsPerStep = 32;

        /// <summary>
        /// <see cref="Build"/> in steps of <see cref="PostsPerStep"/> posts per MoveNext (SignLayer runs them while the frame's budget
        /// lasts); <paramref name="done"/> gets the mesh (null when nothing is drawn) after the last step. The ground is asked at the post's
        /// road's level (<paramref name="ground"/>(point, <see cref="SignPost.Level"/>)): a street's post over a shallow tube stands on the
        /// street's ground, not on the tube's floor under it (Tåsentunnelen 2026-12-20).
        /// </summary>
        public static System.Collections.IEnumerator BuildSteps(IReadOnlyList<SignPost> posts, Utm33 origin, Func<Utm33, float, float> ground, Func<SignDesign, SignAtlas.Face> faceOf,
            List<int> pagesUsed, Action<Mesh> done, List<(float3 foot, float height, float radius)> postFeet = null, List<PlateInfo> plates = null)
        {
            var b = Builder.Take();
            int postPage = -1, built = 0; List<SignPost> valves = null;
            foreach (var post in posts)
            {
                if (built++ > 0 && built % PostsPerStep == 0) yield return null;
                // Plates grouped by the way they face; each group is stacked from the top down.
                var groups = new List<(double2 face, List<(PostPlate p, SignAtlas.Face f)> items)>();
                foreach (var pp in post.Plates)
                {
                    var f = faceOf(pp.Design);
                    if (f == null) continue;
                    if (postPage < 0) postPage = f.Page;
                    int gi = groups.FindIndex(g => math.dot(g.face, pp.Face) > 0.7);
                    if (gi < 0) { groups.Add((pp.Face, new List<(PostPlate, SignAtlas.Face)>())); gi = groups.Count - 1; }
                    groups[gi].items.Add((pp, f));
                }
                if (groups.Count == 0)
                {
                    if (post.Valve) (valves ??= new List<SignPost>()).Add(post);
                    continue;
                }
                float y0 = ground(post.Position, post.Level);
                float3 basePos = new float3((float)(post.Position.E - origin.E), y0, (float)(post.Position.N - origin.N));
                if (post.OnWall) { OnWall(b, faceOf, post, groups, basePos, plates); continue; }
                bool markersOnly = true, barrier = true; float widest = 0; double2 wideFace = groups[0].face;
                foreach (var g in groups)
                    foreach (var it in g.items)
                    {
                        if (!it.p.Design.Key.StartsWith("90", System.StringComparison.Ordinal)) markersOnly = false;
                        if (it.p.Design.Key != "930") barrier = false;
                        if (it.p.Design.WidthMm > widest) { widest = it.p.Design.WidthMm; wideFace = g.face; }
                    }
                float bottom = barrier ? BarrierBottom : markersOnly ? MarkerBottom : PlateBottom;
                // Levels from the top: NVDB's Plasseringskode when every plate has one (plates back to back share a level),
                // else each face's plates from the top down. A level is as tall as its tallest face's plates there.
                bool ordered = true;
                foreach (var g in groups) foreach (var it in g.items) if (it.p.Plate.Order <= 0) ordered = false;
                var levelOf = new Dictionary<(int g, int i), int>();
                var levels = new SortedDictionary<int, float>();
                for (int gi = 0; gi < groups.Count; gi++)
                {
                    var sums = new Dictionary<int, float>();
                    for (int i = 0; i < groups[gi].items.Count; i++)
                    {
                        var it = groups[gi].items[i];
                        int lv = ordered ? it.p.Plate.Order : i;
                        levelOf[(gi, i)] = lv;
                        sums.TryGetValue(lv, out var sum);
                        sums[lv] = sum + (sum > 0 ? PlateGap : 0) + it.p.Design.HeightMm / 1000f;
                    }
                    foreach (var kv in sums) levels[kv.Key] = math.max(levels.TryGetValue(kv.Key, out var h0) ? h0 : 0, kv.Value);
                }
                float total = -PlateGap;
                foreach (var h in levels.Values) total += h + PlateGap;
                float top = bottom + total;
                var levelTop = new Dictionary<int, float>();
                float yl = top;
                foreach (var kv in levels) { levelTop[kv.Key] = yl; yl -= kv.Value + PlateGap; }
                float radius = widest > 900 ? WidePostRadius : PostRadius;
                // a hint of hand-mounted sloppiness: up to ±1.5° per post
                float jitter = ((post.Id * 2654435761L) % 1000) / 1000f * 0.05f - 0.025f;
                for (int gi = 0; gi < groups.Count; gi++)
                {
                    var g = groups[gi];
                    var n = math.mul(quaternion.RotateY(jitter), new float3((float)g.face.x, 0, (float)g.face.y));
                    var next = new Dictionary<int, float>(levelTop);
                    for (int i = 0; i < g.items.Count; i++)
                    {
                        var it = g.items[i];
                        int lv = levelOf[(gi, i)];
                        float y = next[lv];
                        float h = it.p.Design.HeightMm / 1000f;
                        float3 centre = basePos + new float3(0, y - h / 2, 0) + n * (radius + Standoff + Thickness / 2);
                        Plate(b, it.f, it.p.Design, centre, n, it.p.TwoSided);
                        Brackets(b, postPage, basePos + new float3(0, y - h, 0), n, h, radius);
                        plates?.Add(new PlateInfo { Centre = centre + n * Thickness / 2, Normal = n, Width = it.p.Design.WidthMm / 1000f, Height = h, Key = it.p.Design.Key });
                        next[lv] = y - h - PlateGap;
                    }
                }
                // the post ends with its cap just over the top plate's edge
                float postTop = top + PostOverTop;
                if (widest / 1000f > TwoPostWidth)
                {
                    var wn = new float3((float)wideFace.x, 0, (float)wideFace.y);
                    var right = math.cross(new float3(0, 1, 0), -wn);
                    float off = widest / 2000f - 0.25f;
                    foreach (var s in new[] { -1f, 1f })
                    {
                        var foot = basePos + right * off * s;
                        foot.y = ground(new Utm33(origin.E + foot.x, origin.N + foot.z), post.Level);
                        Post(b, postPage, foot, basePos.y + postTop - foot.y, radius);
                        postFeet?.Add((foot, basePos.y + postTop - foot.y, radius));
                    }
                    // A barrier stops the car along its whole bar: collision capsules under it every BarrierColliderStep m, none drawn.
                    int gaps = barrier ? (int)math.ceil(2 * off / BarrierColliderStep) : 0;
                    for (int k = 1; k < gaps; k++)
                    {
                        var foot = basePos + right * (-off + 2 * off * k / gaps);
                        foot.y = ground(new Utm33(origin.E + foot.x, origin.N + foot.z), post.Level);
                        postFeet?.Add((foot, basePos.y + postTop - foot.y, radius));
                    }
                }
                else
                {
                    Post(b, postPage, basePos, postTop, radius);
                    postFeet?.Add((basePos, postTop, radius));
                }
            }
            // A hydrant has no plate and no face of its own: with any page the others use (its colours are its own), the distances' strip where there is none.
            // Until 2026-12-28 it always asked for that strip, which the layer had not taken for it: 1 100 hydrants were placed and none was drawn.
            int page = -1; foreach (var t in b.Tris) if (t.Value.Count > 0) page = page < 0 ? t.Key : math.min(page, t.Key); if (page < 0) page = faceOf(SignCatalog.Digits)?.Page ?? -1;
            if (page >= 0 && valves != null)
                foreach (var post in valves)
                    Fitting(b, page, new float3((float)(post.Position.E - origin.E), ground(post.Position, post.Level), (float)(post.Position.N - origin.N)), -new float3((float)post.Wall.x, 0, (float)post.Wall.y), new float3(0, 1, 0), post);
            if (b.V.Count == 0) { b.Give(); done(null); yield break; }
            var mesh = new Mesh { name = "Signs", indexFormat = b.V.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(b.V); mesh.SetNormals(b.N); mesh.SetColors(b.C); mesh.SetUVs(0, b.UV);
            var keys = new List<int>();
            foreach (var t in b.Tris) if (t.Value.Count > 0) keys.Add(t.Key);   // the others are an earlier chunk's pages
            keys.Sort();
            mesh.subMeshCount = keys.Count;
            for (int i = 0; i < keys.Count; i++) mesh.SetTriangles(b.Tris[keys[i]], i, false);
            mesh.RecalculateBounds();
            pagesUsed.Clear(); pagesUsed.AddRange(keys);
            b.Give();
            if (!Application.isEditor) mesh.UploadMeshData(true);   // only drawn: no copy kept in the heap
            done(mesh);
        }

        /// <summary>
        /// Plates on a tunnel's wall, whose face <paramref name="at"/> is on, <paramref name="at"/>.y the road beside it: those across the road from <see cref="AcrossBottom"/> m up (N500: 2 m
        /// free under a sign at the side, over any car's roof), a marker (914) from 0.5 m; those flat on it lower down, a distance to the exit left and right side by side 1.0 to 1.5 m up (N300).
        /// </summary>
        static void OnWall(Builder b, Func<SignDesign, SignAtlas.Face> faceOf, SignPost post, List<(double2 face, List<(PostPlate p, SignAtlas.Face f)> items)> groups, float3 at, List<PlateInfo> plates)
        {
            var room = -new float3((float)post.Wall.x, 0, (float)post.Wall.y); var up = new float3(0, 1, 0);
            if (post.Cabinet || post.Door) Fitting(b, groups[0].items[0].f.Page, at, room, up, post);
            foreach (var g in groups)
            {
                bool flat = math.abs(math.dot(g.face, post.RoadTangent)) < 0.7;
                var n = flat ? room : new float3((float)g.face.x, 0, (float)g.face.y);
                bool Exit(int i) => flat && g.items[i].p.Design.Key.StartsWith("570.2", StringComparison.Ordinal);
                bool Pair(int i) => i + 1 < g.items.Count && Exit(i) && Exit(i + 1) && g.items[i].p.Design.Key != g.items[i + 1].p.Design.Key;
                float H(int i) => g.items[i].p.Design.HeightMm / 1000f * Scaled(g.items[i].p);
                float total = -PlateGap; bool low = true, marker = true;
                for (int i = 0; i < g.items.Count; i++) { low &= Exit(i); marker &= g.items[i].p.Design.Key.StartsWith("914", StringComparison.Ordinal); total += (Pair(i) ? math.max(H(i), H(++i)) : H(i)) + PlateGap; }
                float bottom = low ? ExitBottom : flat ? FlatBottom : marker ? MarkerOnWall : AcrossBottom, fit = math.min(1, (StackTop - bottom) / total), y = bottom + total * fit;   // (a tall stack is drawn smaller, under the arch)
                for (int i = 0; i < g.items.Count; i++)
                {
                    int m = Pair(i) ? 2 : 1; float h = fit * (m == 2 ? math.max(H(i), H(i + 1)) : H(i));
                    for (int k = 0; k < m; k++)
                    {
                        var it = g.items[i + k]; var d = it.p.Design; float s = Scaled(it.p) * fit, w = d.WidthMm / 1000f * s, gap = (float)SignPlacement.WallGap;
                        // A pair: the arrow to the left on the left, tail to tail.
                        float beside = m == 1 ? 0 : (w / 2 + 0.01f) * (d.Key.EndsWith("V", StringComparison.Ordinal) ? -1 : 1);
                        var c = at + up * (y - h / 2) + (flat ? n * (Standoff + Thickness / 2) + math.cross(up, -n) * beside : room * (gap + w / 2));
                        Plate(b, it.f, d, c, n, !flat && it.p.TwoSided, s, d.Letters != null ? faceOf(SignCatalog.Digits) : null, InTube, flat);
                        if (!flat && !marker) foreach (float dy in new[] { -0.25f, 0.25f }) Box(b, it.f.Page, at + up * (y - h / 2 + dy * h) + room * (gap / 2 + 0.02f), room * (gap / 2 + 0.02f), up * 0.02f, n * 0.004f, BracketColour);
                        plates?.Add(new PlateInfo { Centre = c + n * Thickness / 2, Normal = n, Width = w, Height = d.HeightMm / 1000f * s, Key = d.Key });
                    }
                    y -= h + PlateGap * fit; i += m - 1;
                }
            }
        }

        /// <summary>
        /// Flat on the wall, <see cref="Proud"/> m proud at most, so nothing reaches towards the lane: an emergency station's cabinet, signal red round a pale door, its handle 1.1 to 1.2 m up; or an
        /// exit's green double door, 1.4 m wide (N500: at least 1.2 m) from the floor; a kiosk's door with a window; a hydrant's plain cabinet. The register names the kinds only: shapes and colours
        /// are ours. 24 corners a box, in the signs' own mesh: no draw call of its own.
        /// </summary>
        static void Fitting(Builder b, int page, float3 at, float3 room, float3 up, SignPost post)
        {
            var along = math.cross(up, room);
            void Panel(float x, float y, float w, float h, float proud, Color c) => Box(b, page, at + along * x + up * (y + h / 2) + room * (proud / 2), along * (w / 2), up * (h / 2), room * (proud / 2), c);
            if (post.Door) { Panel(0, 0.02f, 1.6f, 2.1f, 0.03f, DoorFrame); foreach (float x in new[] { -0.36f, 0.36f }) Panel(x, 0.04f, 0.68f, 2f, 0.045f, DoorGreen); Panel(0, 1.0f, 1.2f, 0.06f, Proud, DoorBar); return; }
            if (post.Kiosk) { Panel(0, 0.02f, 1.1f, 2.1f, 0.03f, CabinetRed); Panel(0, 0.04f, 0.94f, 1.98f, 0.04f, CabinetDoor); Panel(0, 1.05f, 0.66f, 0.8f, 0.05f, Glass); Panel(0.38f, 0.95f, 0.04f, 0.16f, Proud, DoorBar); return; }
            if (post.Valve) { Panel(0, 0.5f, 0.8f, 0.8f, 0.05f, ValveGrey); Panel(0, 0.54f, 0.72f, 0.72f, 0.06f, DoorFrame); Panel(0.28f, 0.86f, 0.04f, 0.1f, Proud, CabinetRed); return; }
            Panel(0, 0.7f, 0.8f, 1f, 0.04f, CabinetRed); Panel(0, 0.76f, 0.66f, 0.88f, 0.05f, CabinetDoor); Panel(0.25f, 1.1f, 0.03f, 0.12f, Proud, DoorBar);
        }
        /// <summary>The furthest anything on a tunnel's wall under 1.9 m stands out from it (m).</summary>
        public const float Proud = 0.07f;
        /// <summary>The colour that only this kind of fitting has, to find it in a finished mesh (surveys, tests).</summary>
        public static Color Mark(SignPost p) => p.Door ? DoorGreen : p.Kiosk ? Glass : p.Valve ? ValveGrey : CabinetRed;
        static readonly Color Glass = new Color(0.1f, 0.13f, 0.15f, FittingInTube), ValveGrey = new Color(0.42f, 0.44f, 0.45f, FittingInTube), DoorGreen = new Color(0.05f, 0.42f, 0.22f, FittingInTube), DoorFrame = new Color(0.72f, 0.74f, 0.72f, FittingInTube), DoorBar = new Color(0.3f, 0.31f, 0.32f, FittingInTube), CabinetRed = new Color(0.72f, 0.05f, 0.05f, FittingInTube), CabinetDoor = new Color(0.78f, 0.77f, 0.72f, FittingInTube);

        static float Scaled(in PostPlate p) => p.Scale > 0 ? p.Scale : 1;
        /// <summary>Vertex alpha of a painted face on a tunnel's wall: Rally/Sign lights it evenly day and night, as the tunnel's lamps light the wall, and not by the sun and the sky (N500: signs in tunnels are lit
        /// from inside or fully reflective). Taken: 1 a face in the open, 0 metal, 0.75 and 0.85 the shops' signs.</summary>
        public const float InTube = 0.65f;
        /// <summary>The same light on a fitting's own colour (no texture): the cabinets and doors.</summary>
        public const float FittingInTube = 0.4f;
        /// <summary>The lower edge of a tunnel's plates over the road: across it, flat on the wall, the way to the exit, and a marker (914).</summary>
        public const float AcrossBottom = 2f, FlatBottom = 1.5f, ExitBottom = 1.1f, MarkerOnWall = 0.5f, StackTop = 4.1f;

        static void Plate(Builder b, SignAtlas.Face f, SignDesign d, float3 centre, float3 n, bool twoSided, float scale = 1, SignAtlas.Face digits = null, float light = 1, bool onlyFront = false)
        {
            var painted = new Color(1, 1, 1, light);
            var outline = d.Outline();
            var up = new float3(0, 1, 0);
            var right = math.cross(up, -n);                      // the reader's right
            float w = d.WidthMm, h = d.HeightMm;
            // the outline's winding as the reader sees it (x right, y up)
            float area = 0;
            for (int i = 0; i < outline.Count; i++) { var a = outline[i]; var c = outline[(i + 1) % outline.Count]; area += a.x * -c.y - c.x * -a.y; }
            bool ccw = area > 0;
            float3 Pos(float2 mm, float side) => centre + right * ((mm.x - w / 2) / 1000f * scale) + up * ((h / 2 - mm.y) / 1000f * scale) + n * (side * Thickness / 2);
            Vector2 Uv(float2 mm, bool mirror) => new Vector2(f.UvOrigin.x + (mirror ? w - mm.x : mm.x) * f.UvPerMm.x, f.UvOrigin.y + mm.y * f.UvPerMm.y);
            var tris = b.T(f.Page);
            float2 mid = new float2(w / 2, h / 2);
            // face
            int c0 = b.Add(Pos(mid, 1), n, painted, Uv(mid, false));
            int start = b.V.Count;
            foreach (var p in outline) b.Add(Pos(p, 1), n, painted, Uv(p, false));
            for (int i = 0; i < outline.Count; i++)
            {
                int a = start + i, c = start + (i + 1) % outline.Count;
                if (ccw) { tris.Add(c0); tris.Add(c); tris.Add(a); } else { tris.Add(c0); tris.Add(a); tris.Add(c); }
            }
            // (flat on a wall: a tunnel has a pair every 25 m, and a back and a rim nobody sees were 150 of a plate's 180 corners)
            if (!onlyFront)
            {
                // back: aluminium, or the same face again on a two-sided plate (mirrored so it reads right from behind)
                var backCol = twoSided ? painted : BackColour;
                int c1 = b.Add(Pos(mid, -1), -n, backCol, Uv(mid, true));   // (the middle: the same either way)
                start = b.V.Count;
                bool mirror = !SignCatalog.HasWallSide(d);   // an exit's figure runs towards its door from either side
                foreach (var p in outline) b.Add(Pos(p, -1), -n, backCol, Uv(p, mirror));
                for (int i = 0; i < outline.Count; i++)
                {
                    int a = start + i, c = start + (i + 1) % outline.Count;
                    if (ccw) { tris.Add(c1); tris.Add(a); tris.Add(c); } else { tris.Add(c1); tris.Add(c); tris.Add(a); }
                }
            }
            if (digits != null)
            {
                // The plate's own lettering, a quad a character a few millimetres before its face.
                float cw = d.LetterMm * SignCatalog.CellW, ch = d.LetterMm * SignCatalog.CellH, pitch = d.LetterMm * 0.8f, x = d.LettersAt.x - (d.Letters.Length - 1) * pitch / 2;
                var strip = SignCatalog.Digits; var dt = b.T(digits.Page);
                foreach (char letter in d.Letters)
                {
                    int cell = SignCatalog.DigitChars.IndexOf(letter);
                    if (cell >= 0)
                    {
                        // The quad is a letter's pitch wide, so that neighbours do not cover each other.
                        float half = pitch / 2, u0 = (cell + 0.5f - half / cw) * strip.WidthMm / SignCatalog.DigitChars.Length, u1 = (cell + 0.5f + half / cw) * strip.WidthMm / SignCatalog.DigitChars.Length; int k = b.V.Count;
                        foreach (var (qx, qy) in new[] { (0, 0), (1, 0), (1, 1), (0, 1) })
                            b.Add(Pos(new float2(x + (qx - 0.5f) * 2 * half, d.LettersAt.y + (qy - 0.5f) * ch), 1) + n * 0.004f, n, painted,
                                new Vector2(digits.UvOrigin.x + (qx == 0 ? u0 : u1) * digits.UvPerMm.x, digits.UvOrigin.y + qy * strip.HeightMm * digits.UvPerMm.y));
                        dt.Add(k); dt.Add(k + 1); dt.Add(k + 2); dt.Add(k); dt.Add(k + 2); dt.Add(k + 3);
                    }
                    x += pitch;
                }
            }
            // rim
            for (int i = 0; !onlyFront && i < outline.Count; i++)
            {
                var p = outline[i]; var q = outline[(i + 1) % outline.Count];
                float3 pf = Pos(p, 1), qf = Pos(q, 1), pb = Pos(p, -1), qb = Pos(q, -1);
                float3 edge = math.normalizesafe(qf - pf);
                float3 outward = math.normalizesafe(math.cross(edge, n));
                if (math.dot(outward, (pf + qf) / 2 - centre - n * Thickness / 2) < 0) outward = -outward;
                int k = b.V.Count;
                b.Add(pf, outward, RimColour, Vector2.zero); b.Add(qf, outward, RimColour, Vector2.zero);
                b.Add(qb, outward, RimColour, Vector2.zero); b.Add(pb, outward, RimColour, Vector2.zero);
                // wind so the quad faces outward
                float3 tn = math.cross(qf - pf, pb - pf);
                if (math.dot(tn, outward) > 0) { tris.Add(k); tris.Add(k + 1); tris.Add(k + 2); tris.Add(k); tris.Add(k + 2); tris.Add(k + 3); }
                else { tris.Add(k); tris.Add(k + 2); tris.Add(k + 1); tris.Add(k); tris.Add(k + 3); tris.Add(k + 2); }
            }
        }

        /// <summary>Clamp brackets between the post and the plate back, at a quarter and three quarters of its height.</summary>
        static void Brackets(Builder b, int page, float3 bottomAtPost, float3 n, float h, float radius)
        {
            var right = math.cross(new float3(0, 1, 0), -n);
            int count = h > 0.35f ? 2 : 1;
            for (int i = 0; i < count; i++)
            {
                float y = count == 1 ? h / 2 : (i == 0 ? h * 0.25f : h * 0.75f);
                float3 c = bottomAtPost + new float3(0, y, 0) + n * ((radius + Standoff) / 2);
                Box(b, page, c, right * 0.06f, new float3(0, 0.022f, 0), n * ((radius + Standoff) / 2 + radius * 0.3f), BracketColour);
            }
        }

        static void Box(Builder b, int page, float3 c, float3 ax, float3 ay, float3 az, Color col)
        {
            var tris = b.T(page);
            float3[] dirs = { math.normalizesafe(ax), -math.normalizesafe(ax), math.normalizesafe(ay), -math.normalizesafe(ay), math.normalizesafe(az), -math.normalizesafe(az) };
            float3[] u = { ay, ay, az, az, ax, ax }, v = { az, az, ax, ax, ay, ay }, o = { ax, -ax, ay, -ay, az, -az };
            for (int f = 0; f < 6; f++)
            {
                int k = b.V.Count;
                float3 fc = c + o[f];
                b.Add(fc - u[f] - v[f], dirs[f], col, Vector2.zero); b.Add(fc + u[f] - v[f], dirs[f], col, Vector2.zero);
                b.Add(fc + u[f] + v[f], dirs[f], col, Vector2.zero); b.Add(fc - u[f] + v[f], dirs[f], col, Vector2.zero);
                float3 tn = math.cross(u[f], v[f]);
                if (math.dot(tn, dirs[f]) > 0) { tris.Add(k); tris.Add(k + 1); tris.Add(k + 2); tris.Add(k); tris.Add(k + 2); tris.Add(k + 3); }
                else { tris.Add(k); tris.Add(k + 2); tris.Add(k + 1); tris.Add(k); tris.Add(k + 3); tris.Add(k + 2); }
            }
        }

        /// <summary>An 8-sided post from PostSink under the foot to <paramref name="height"/> above it, with a dark cap.</summary>
        static void Post(Builder b, int page, float3 foot, float height, float r)
        {
            var tris = b.T(page);
            const int sides = 8;
            int k = b.V.Count;
            for (int i = 0; i <= sides; i++)
            {
                float a = i * math.PI * 2 / sides;
                var dir = new float3(math.cos(a), 0, math.sin(a));
                b.Add(foot + dir * r + new float3(0, -PostSink, 0), dir, PostColour, Vector2.zero);
                b.Add(foot + dir * r + new float3(0, height, 0), dir, PostColour, Vector2.zero);
            }
            for (int i = 0; i < sides; i++)
            {
                int a = k + i * 2, c = a + 2;
                // Unity: clockwise seen from outside
                tris.Add(a); tris.Add(a + 1); tris.Add(c + 1);
                tris.Add(a); tris.Add(c + 1); tris.Add(c);
            }
            int centre = b.Add(foot + new float3(0, height + 0.012f, 0), new float3(0, 1, 0), CapColour, Vector2.zero);
            int ring = b.V.Count;
            for (int i = 0; i < sides; i++)
            {
                float a = i * math.PI * 2 / sides;
                b.Add(foot + new float3(math.cos(a) * r * 1.15f, height, math.sin(a) * r * 1.15f), new float3(0, 1, 0), CapColour, Vector2.zero);
            }
            for (int i = 0; i < sides; i++) { tris.Add(centre); tris.Add(ring + (i + 1) % sides); tris.Add(ring + i); }
        }
    }
}
