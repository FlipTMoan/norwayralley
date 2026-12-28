using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using Rally.Core;
using Rally.Gameplay;
using Rally.Geo;
using Rally.Roads;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Rally.Editor
{
    /// <summary>
    /// <c>-previewInside [R]</c> (owner 2026-12-24: "make sure the inside is smooth an tubelike and no other graphics elements intersect the walls and
    /// space inside"; editor only, measuring): what is DRAWN inside every road tube within R m (default 900) of the car. The camera stands 1.4 m over the
    /// road every <see cref="InsideStep"/> m of every tube, both ways, and sees <see cref="InsideFar"/> m far at most and never past a portal. Each view is
    /// rendered as the tunnel meshes alone, those and the road ribbons, and everything, depth and colour, and every third pixel is asked:
    /// <list type="bullet">
    /// <item>HOLE: its ray leaves the tubes' common room (the registered cross-sections, one room where they overlap) by more than <see cref="InsideOut"/> m (a wall that opens out
    /// is drawn up to 0.25 m further than its 5 m piece says) through a wall, floor or roof;</item>
    /// <item>WALL_IN: a tunnel face stands over a carriageway (its width and <see cref="InsideTol"/> m, 0.5 to 4 m up); SIDE_IN: elsewhere in the clear space, more
    /// than <see cref="InsideTol"/> m from every wall, roof and floor (the nose between two tubes counts here); ROAD_IN: a ribbon more than that over its road (0.8 m at 50 m, where a
    /// pixel is seen at a grazing angle);</item>
    /// <item>FOREIGN: something that is neither tunnel nor ribbon is seen in front of them (or tints them); which, by leaving out one kind at a time.</item>
    /// </list>
    /// And the drawn faces themselves, by exact rays every half metre along every tube: STEP, the wall or roof jumps by more than
    /// <see cref="InsideJump"/> m; STEEP, a 5 m piece of tube steeper than 15 %. DIR/inside.txt, the worst views as pictures; <c>-previewInsideAt FILE</c> ("name e n y yaw" lines, as inside_views.txt
    /// has them) takes the same pictures again.
    /// </summary>
    public static partial class PreviewShots
    {
        const float InsideStep = 20f, InsideFar = 50f, InsideTol = 0.3f, InsideOut = 0.5f, InsideJump = 0.08f;
        const int InsideW = 480, InsideH = 270, InsidePick = 3, InsideFew = 6;
        const int TubeLayer = 31, RibbonLayer = 30;
        static float insideRadius;
        static string insideAt;

        /// <summary><c>-previewInsideHeights</c>: the pieces, STEP and STEEP only, no pictures and no car; <c>-previewLevelSplitsOff</c>: without the floor rules (<see cref="Tunnels.LevelSplits"/>).</summary>
        static bool insideHeights;
        static void InsideArgs(string[] args) { insideRadius = RadiusArg(args, "-previewInside", 900f); insideAt = Arg(args, "-previewInsideAt"); insideHeights = Array.IndexOf(args, "-previewInsideHeights") >= 0; borderFile = Arg(args, "-previewTubeBorders"); netsFile = Arg(args, "-previewTubeNets"); int.TryParse(Arg(args, "-previewTubeOrder") ?? "0", out netsOrder); borderTrace = Array.IndexOf(args, "-previewTubeTrace") >= 0; if (Array.IndexOf(args, "-previewLevelSplitsOff") >= 0) Tunnels.LevelSplits = false; }

        sealed class InView
        {
            public double2 P; public float2 Dir; public float RoadY, Far; public long Way; public bool Mouth;
            public int Hole, WallIn, SideIn, RoadIn, Foreign, Glass, Asked; public string Kinds = ""; public float3 HoleAt, InAt, ForeignAt;
        }

        struct RoomPiece { public float2 A, B; public float Ya, Yb, W, Half; public TubeShape Tube; public bool PortalA, PortalB; }

        /// <summary>The tubes round one view as one room, in Unity world coordinates.</summary>
        sealed class InRoom
        {
            public readonly List<RoomPiece> Pieces = new List<RoomPiece>();
            public readonly List<(float2 p, float2 o, float y, float w)> Portals = new List<(float2, float2, float, float)>();

            /// <summary>How far (m) a point is inside the room, from the nearest wall, roof or floor of the tube it is deepest in; negative outside.</summary>
            public float Clear(float3 q) => Clear(q, out _, out _);
            /// <summary><paramref name="lane"/>: over a carriageway, 0.5 to 4 m up; <paramref name="over"/>: how far over the nearest road under it, a bank and its shoulder allowed for.</summary>
            public float Clear(float3 q, out bool lane, out float over)
            {
                float best = -99f; lane = false; over = 99f;
                foreach (var r in Pieces)
                {
                    float2 ab = r.B - r.A; float l2 = math.lengthsq(ab); if (l2 < 1e-6f) continue;
                    float t = math.dot(q.xz - r.A, ab) / l2;
                    if (t < 0f && r.PortalA || t > 1f && r.PortalB) continue;
                    t = math.saturate(t);
                    float lat = math.distance(q.xz, r.A + ab * t);
                    if (lat > r.W + 2f) continue;
                    float floor = math.lerp(r.Ya, r.Yb, t) + RoadConstants.RoadLift, roof = RoadConstants.TunnelRoofAt(lat, r.Half, r.Tube) - RoadConstants.RoadLift;
                    if (q.y < floor - 2f || q.y > floor + roof + 2f) continue;
                    foreach (var o in Pieces)   // a road over this one: the roof ends under it (TubeRooms.UnderFloor)
                    {
                        float2 cd = o.B - o.A; float m2 = math.lengthsq(cd); if (m2 < 1e-6f) continue;
                        float u = math.dot(q.xz - o.A, cd) / m2; if (u < -0.02f || u > 1.02f) continue;
                        u = math.saturate(u);
                        float up = math.lerp(o.Ya, o.Yb, u) + RoadConstants.RoadLift - floor;
                        if (up > TunnelMesh.TubeRooms.RoadAbove && up < roof && math.distance(q.xz, o.A + cd * u) < o.W + RoadConstants.TunnelWallThick) roof = up - 0.15f;
                    }
                    float h = q.y - floor;
                    if (lat < r.Half + InsideTol && h > 0.5f && h < math.min(roof - 0.4f, 4f)) lane = true;
                    if (h > -0.3f && lat < r.W) over = math.min(over, h - 0.06f * lat);
                    best = math.max(best, math.min(r.W - lat, math.min(roof - (q.y - floor), q.y - floor)));
                }
                return best;
            }

            /// <summary>Is a point just past a portal, in its opening: the ray goes out into the open there.</summary>
            public bool Out(float3 q)
            {
                foreach (var (p, o, y, w) in Portals)
                {
                    float d = math.dot(q.xz - p, o);
                    if (d > -0.6f && d < 60f && math.abs(math.dot(q.xz - p, new float2(-o.y, o.x))) < w + 1f + math.max(0f, d) && q.y > y - 1f - math.max(0f, d)) return true;
                }
                return false;
            }
        }

        static readonly List<InView> inViews = new List<InView>();
        static readonly List<TunnelPiece> inPieces = new List<TunnelPiece>();
        static List<GameObject> inTunnels;
        static Dictionary<string, List<Renderer>> inKinds;
        static readonly Queue<(string name, float3 p, float yaw)> inPoses = new Queue<(string, float3, float)>();
        static RenderTexture inRaw, inColour, inBig;
        static DepthGrab inGrab;

        /// <summary>The survey camera's depth after the opaque passes, copied into a float texture.</summary>
        sealed class DepthGrab : ScriptableRenderPass
        {
            public RTHandle To; public Material Blit;
            public DepthGrab() { renderPassEvent = RenderPassEvent.AfterRenderingTransparents; ConfigureInput(ScriptableRenderPassInput.Depth); }
            sealed class Data { public TextureHandle From; public Material Blit; }
            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                var res = frame.Get<UniversalResourceData>();
                using var b = graph.AddRasterRenderPass<Data>("PreviewInside depth", out var d);
                d.From = res.cameraDepthTexture; d.Blit = Blit;
                b.UseTexture(d.From); b.SetRenderAttachment(graph.ImportTexture(To), 0); b.AllowPassCulling(false);
                b.SetRenderFunc((Data x, RasterGraphContext c) => Blitter.BlitTexture(c.cmd, x.From, new Vector4(1, 1, 0, 0), x.Blit, 0));
            }
        }
        static void EnqueueGrab(ScriptableRenderContext _, Camera c) { if (c == cam) c.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(inGrab); }
        static int inAt = -1, inSkipped, inSteps, inSections;
        static bool inRan; static float inFarWas;
        static int inStops, inBumps, inEdges, inDriven; static string inStopKinds = "";
        static int[] inNext; static long inTris; static int inOverlays, inSteep;
        static readonly StringBuilder inOut = new StringBuilder();
        static StringBuilder inStepList = new StringBuilder();

        /// <summary>Step 90: once the overlays are in, everything is set up and the views run one a frame, after the scripts' LateUpdate (HookInside).</summary>
        static void InsideTick(double now)
        {
            if (borderFile != null || netsFile != null) { if (BordersTick()) Finish(0); return; }   // -previewTubeBorders, -previewTubeNets (PreviewBorders.cs, PreviewTubeNets.cs)
            if (inRan) { HookInside(false); InsideReport(); Finish(0); return; }
            if (inAt >= 0 || !ContinuityReady(now)) return;
            InsidePlan();
            inAt = 0;
            HookInside(true);
        }

        static void HookInside(bool on)
        {
            var loop = UnityEngine.LowLevel.PlayerLoop.GetCurrentPlayerLoop();
            for (int i = 0; i < loop.subSystemList.Length; i++)
            {
                if (loop.subSystemList[i].type != typeof(UnityEngine.PlayerLoop.PreLateUpdate)) continue;
                var subs = new List<UnityEngine.LowLevel.PlayerLoopSystem>(loop.subSystemList[i].subSystemList);
                subs.RemoveAll(x => x.type == typeof(InView));
                if (on) subs.Add(new UnityEngine.LowLevel.PlayerLoopSystem { type = typeof(InView), updateDelegate = InsideFrame });
                loop.subSystemList[i].subSystemList = subs.ToArray();
            }
            UnityEngine.LowLevel.PlayerLoop.SetPlayerLoop(loop);
        }

        static string RootName(Transform t) { while (t.parent != null && t.parent != world.Root) t = t.parent; var n = t.name; int k = n.IndexOf(' '); return k > 0 ? n.Substring(0, k) : n; }

        static void InsidePlan()
        {
            cam = game.MainCamera != null ? game.MainCamera : Camera.main;
            var rig = UnityEngine.Object.FindAnyObjectByType<Rally.Presentation.CameraRig>(); if (rig != null) rig.enabled = false;
            var car = UnityEngine.Object.FindAnyObjectByType<Rally.Vehicle.CarController>();
            foreach (var r in car.GetComponentsInChildren<Renderer>(true)) r.forceRenderingOff = true;
            foreach (var l in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None)) l.shadows = LightShadows.None;
            var at = FloatingOrigin.ToUtm(((float3)car.transform.position).xz);
            // The tubes' pieces, each once, and their chains.
            var all = new List<TunnelPiece>(); world.Roads.TunnelSegmentsNear(at, insideRadius + 150, all);
            var seen = new HashSet<double4>();
            foreach (var p in all) if (seen.Add(new double4(p.A, p.B)) && math.distance(p.A, p.B) > 0.05) inPieces.Add(p);
            inTunnels = new List<GameObject>(); inKinds = new Dictionary<string, List<Renderer>>();
            foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                var go = r.gameObject;
                if (go.transform.IsChildOf(car.transform)) continue;
                if (go.name.StartsWith("Tunnels ")) { go.layer = TubeLayer; inTunnels.Add(go); inTris += go.GetComponent<MeshFilter>().sharedMesh.GetIndexCount(0) / 3; continue; }
                if (go.name.StartsWith("Ribbon ")) { go.layer = RibbonLayer; continue; }
                string kind = go.transform.parent != null && go.transform.parent.name.StartsWith("Ribbon ") ? go.name.Split(' ')[0] : RootName(go.transform);
                if (!inKinds.TryGetValue(kind, out var l)) inKinds[kind] = l = new List<Renderer>();
                l.Add(r);
            }
            StepSurvey(at);
            if (insideHeights) return;
            CarSurvey(at);
            var from = new Dictionary<double2, int>(); var into = new HashSet<double2>();
            for (int i = 0; i < inPieces.Count; i++) { from[inPieces[i].A] = i; into.Add(inPieces[i].B); }
            var used = new bool[inPieces.Count];
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < inPieces.Count; i++)
                {
                    if (used[i] || pass == 0 && into.Contains(inPieces[i].A)) continue;
                    double since = InsideStep;
                    for (int k = i; k >= 0 && !used[k];)
                    {
                        var p = inPieces[k]; used[k] = true; double len = math.distance(p.A, p.B);
                        since += len;
                        if (since >= InsideStep) { since = 0; View(p, at); }
                        k = from.TryGetValue(p.B, out var next) ? next : -1;
                    }
                }
            inRaw = new RenderTexture(InsideW, InsideH, 0, RenderTextureFormat.RFloat) { filterMode = FilterMode.Point };
            inColour = new RenderTexture(InsideW, InsideH, 24, RenderTextureFormat.ARGB32);
            inBig = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            inGrab = new DepthGrab { To = RTHandles.Alloc(inRaw), Blit = new Material(Shader.Find("Hidden/Rally/PreviewDepth")) };
            if (blur == null && game.Style != null && game.Style.PostProfile != null && game.Style.PostProfile.TryGet<MotionBlur>(out var mb)) { blur = mb; blurWasActive = mb.active; mb.active = false; }
            if (insideAt != null)
                foreach (var line in File.ReadAllLines(insideAt))
                {
                    var f = line.Split(' '); if (f.Length < 5 || f[0].StartsWith("#")) continue;
                    var iv = CultureInfo.InvariantCulture;
                    var at0 = new double2(double.Parse(f[1], iv), double.Parse(f[2], iv)); float y = float.Parse(f[3], iv), yaw = float.Parse(f[4], iv); double best = 30;
                    // On the floor of the tube that lies there in this direction now (its height may have changed since the file was written).
                    foreach (var p in inPieces)
                    {
                        double2 ab = p.B - p.A; double l2 = math.lengthsq(ab), t = math.saturate(math.dot(at0 - p.A, ab) / l2), d = math.distance(at0, p.A + ab * t);
                        math.sincos(math.radians(yaw), out float sx, out float cz); if (d > 2 || math.abs(math.dot(ab, new double2(sx, cz))) < 0.9 * math.sqrt(l2)) continue;
                        float fy = math.lerp(p.Ya, p.Yb, (float)t) + RoadConstants.RoadLift + 1.4f; double score = d + 0.1 * math.abs(fy - float.Parse(f[3], iv)); if (score < best) { best = score; y = fy; }
                    }
                    inPoses.Enqueue((f[0], FloatingOrigin.ToWorld(new Utm33(at0.x, at0.y), y), yaw));
                }
            if (insideAt != null) FittingViews(at);
            Debug.Log($"PreviewShots inside: {inPieces.Count} pieces, {inViews.Count} views, {inSkipped} not drawn");
        }

        /// <summary>
        /// Placed against drawn (28 December 2026: 1 100 hydrants placed, none drawn): every tunnel post of the tiles whose signs are built, looked for in the finished meshes: a fitting by the colour only its kind
        /// has, a plate by its face's place on its sign page. DIR/drawn.txt.
        /// </summary>
        static void FittingsDrawn(System.Collections.IDictionary tiles, BindingFlags any)
        {
            var n = new SortedDictionary<string, (int placed, int drawn, string first)>(); var atlas = ((SignLayer)typeof(GameController).GetField("signs", any).GetValue(game)).Atlas; int left = 0;
            var faces = (System.Collections.IDictionary)typeof(SignAtlas).GetField("faces", any).GetValue(atlas);
            foreach (var t in tiles.Values)
                foreach (var c in (System.Collections.IEnumerable)t.GetType().GetField("Chunks", any).GetValue(t))
                {
                    var list = (List<SignPost>)c.GetType().GetField("Posts", any).GetValue(c); var mesh = (Mesh)c.GetType().GetField("Mesh", any).GetValue(c);
                    if (!(bool)c.GetType().GetField("Built", any).GetValue(c)) { foreach (var p in list) if (p.OnWall) left++; continue; }
                    // The mesh's corners in 2 m cells: place, colour, place on the page, page.
                    var cells = new Dictionary<int2, List<(Vector3 v, Color c, Vector2 uv, Material page)>>(); var origin = (Utm33)((TileKey)t.GetType().GetField("Key", any).GetValue(t)).Origin;
                    if (mesh != null)
                    {
                        var v = mesh.vertices; var col = mesh.colors; var uv = mesh.uv; var mats = ((GameObject)c.GetType().GetField("Go", any).GetValue(c)).GetComponent<MeshRenderer>().sharedMaterials;
                        for (int s = 0; s < mesh.subMeshCount; s++) foreach (int i in new HashSet<int>(mesh.GetIndices(s))) { var k = (int2)math.floor(new float2(v[i].x, v[i].z) / 2f); if (!cells.TryGetValue(k, out var l)) cells[k] = l = new List<(Vector3, Color, Vector2, Material)>(); l.Add((v[i], col[i], uv[i], mats[s])); }
                    }
                    foreach (var p in list)
                    {
                        if (!p.OnWall) continue;
                        var at = new float2((float)(p.Position.E - origin.E), (float)(p.Position.N - origin.N)); var near = new List<(Vector3 v, Color c, Vector2 uv, Material page)>(); var k0 = (int2)math.floor(at / 2f);
                        for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) if (cells.TryGetValue(k0 + new int2(x, y), out var l)) near.AddRange(l.FindAll(q => math.distance(new float2(q.v.x, q.v.z), at) < 1.6f));
                        void Say(string kind, bool drawn) { n.TryGetValue(kind, out var a); if (!drawn && a.first == null) a.first = LL(new double2(p.Position.E, p.Position.N)); n[kind] = (a.placed + 1, a.drawn + (drawn ? 1 : 0), a.first); }
                        if (p.Door || p.Cabinet || p.Valve) { var mark = SignMesh.Mark(p); Say(p.Door ? "exit door" : p.Valve ? "hydrant" : p.Kiosk ? "kiosk" : "cabinet", near.Exists(q => math.abs(q.c.r - mark.r) + math.abs(q.c.g - mark.g) + math.abs(q.c.b - mark.b) + math.abs(q.c.a - mark.a) < 0.03f)); }
                        foreach (var pp in p.Plates)
                        {
                            var d = pp.Design; string key = d.Key.Split('|')[0], kind = key == "605" ? "605 phone" : key == "606" ? "606 extinguisher" : key == "600" ? "600 phone and extinguisher" : key.StartsWith("570.1") ? "570.1 exit" : key.StartsWith("570.2") ? "570.2 way to the exit" : "other signs";
                            bool drawn = false;
                            if (faces[SignAtlas.KeyOf(d)] is SignAtlas.Face f)
                            {
                                var a = f.UvOrigin; var b = a + new Vector2(d.WidthMm * f.UvPerMm.x, d.HeightMm * f.UvPerMm.y); var page = atlas.MaterialOf(f.Page); const float E = 1e-4f; int inside = 0;
                                foreach (var q in near) if (q.page == page && q.c.a > 0.6f && q.uv.x > math.min(a.x, b.x) - E && q.uv.x < math.max(a.x, b.x) + E && q.uv.y > math.min(a.y, b.y) - E && q.uv.y < math.max(a.y, b.y) + E) inside++;
                                drawn = inside >= 4;
                            }
                            Say(kind, drawn);
                        }
                    }
                }
            var sb = new StringBuilder("# in the finished meshes: kind, placed, drawn, the first that is not\n"); foreach (var x in n) sb.Append($"{x.Key}: placed {x.Value.placed}, drawn {x.Value.drawn}{(x.Value.first != null ? ", not at " + x.Value.first : "")}\n");
            sb.Append($"tunnel posts in chunks not built (far off): {left}\n"); File.WriteAllText(Path.Combine(outDir, "drawn.txt"), sb.ToString()); Debug.Log("PreviewShots inside: " + sb);
        }

        /// <summary>With -previewInsideAt: the nearest two of each thing low on the walls (cabinet, kiosk, door, hydrant), as the game placed them, from the lane 5 m and 14 m before them.</summary>
        static void FittingViews(Utm33 at)
        {
            const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
            var tiles = (System.Collections.IDictionary)typeof(SignLayer).GetField("tiles", Any).GetValue(typeof(GameController).GetField("signs", Any).GetValue(game));
            var posts = new List<(double d, string kind, SignPost post)>();
            foreach (var t in tiles.Values)
                foreach (var p in (List<SignPost>)t.GetType().GetField("Posts", Any).GetValue(t))
                    if (p.Cabinet || p.Door || p.Valve) posts.Add((math.distance(new double2(p.Position.E, p.Position.N), new double2(at.E, at.N)), p.Door ? "door" : p.Valve ? "hydrant" : p.Kiosk ? "kiosk" : "cabinet", p));
            FittingsDrawn(tiles, Any);
            posts.Sort((x, y) => x.d.CompareTo(y.d)); var had = new Dictionary<string, int>();
            foreach (var (d, kind, p) in posts)
            {
                had.TryGetValue(kind, out int n); if (n == 2 || d > insideRadius) continue; had[kind] = n + 1;
                foreach (var (name, back, off) in new[] { ("near", 5.0, 3.0), ("lane", 14.0, 2.6) })
                {
                    var from = new double2(p.Position.E, p.Position.N) - p.RoadTangent * back - p.Wall * off; var to = new double2(p.Position.E, p.Position.N) - from;
                    inPoses.Enqueue(($"fit_{kind}{n + 1}_{name}", FloatingOrigin.ToWorld(new Utm33(from.x, from.y), p.Level + RoadConstants.RoadLift + 1.4f), (float)math.degrees(math.atan2(to.x, to.y))));
                }
            }
            Debug.Log($"PreviewShots inside: fittings {posts.Count} placed: {string.Join(", ", had.Keys)}");
        }

        static void View(in TunnelPiece p, Utm33 at)
        {
            var mid = (p.A + p.B) / 2;
            if (math.distance(mid, new double2(at.E, at.N)) > insideRadius) return;
            float y = (p.Ya + p.Yb) / 2;
            var w = FloatingOrigin.ToWorld(new Utm33(mid.x, mid.y), y + 2f);
            bool drawn = false;
            foreach (var go in inTunnels) if (go.GetComponent<Renderer>().bounds.Contains(w)) { drawn = true; break; }
            if (!drawn) { inSkipped++; return; }
            var d = (float2)math.normalize(p.B - p.A);
            long way = world.Roads.Nearest(new Utm33(mid.x, mid.y), 4, RoadLayer.Tunnel, out var h) ? h.Id : 0;
            for (int s = 0; s < 2; s++)
            {
                var v = new InView { P = mid, Dir = s == 0 ? d : -d, RoadY = y, Far = InsideFar, Way = way };
                foreach (var q in inPieces)
                    for (int e = 0; e < 2; e++)
                    {
                        if (!(e == 0 ? q.PortalA : q.PortalB)) continue;
                        var r = (float2)((e == 0 ? q.A : q.B) - mid); float fwd = math.dot(r, v.Dir), lat = math.abs(math.dot(r, new float2(-v.Dir.y, v.Dir.x)));
                        if (math.length(r) > 60f || math.abs((e == 0 ? q.Ya : q.Yb) - y) > 6f) continue;
                        v.Mouth = true;
                        if (fwd > 0 && lat < 12f) v.Far = math.min(v.Far, fwd - 0.5f);
                    }
                if (v.Far > 6f) inViews.Add(v);
            }
        }

        static void InsidePose(float3 p, Quaternion rot)
        {
            cam.transform.SetPositionAndRotation(p, rot);
            typeof(TileWorld).GetField("tunnelHoleSegs", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(world, -1);   // the holes for this place, as after 20 m of driving
        }
        static float3 EyeOf(InView v) => FloatingOrigin.ToWorld(new Utm33(v.P.x, v.P.y), v.RoadY + RoadConstants.RoadLift + 1.4f);
        static Quaternion TurnOf(InView v) => Quaternion.LookRotation(new Vector3(v.Dir.x, 0, v.Dir.y));

        static (string name, float3 p, float yaw) inShot; static bool inPosed;
        static List<InView> inWorst;

        static void InsideFrame()
        {
            if (inRan) return;
            try
            {
                if (inAt < inViews.Count)
                {
                    var v = inViews[inAt];
                    if (!inPosed) { InsidePose(EyeOf(v), TurnOf(v)); inPosed = true; return; }
                    InsideMeasure(v);
                    inAt++; inPosed = false;
                    if (inAt < inViews.Count) { InsidePose(EyeOf(inViews[inAt]), TurnOf(inViews[inAt])); inPosed = true; }
                    return;
                }
                if (inWorst == null)
                {
                    inWorst = new List<InView>();
                    void Worst(string kind, Func<InView, int> score, int most)
                    {
                        var l = new List<InView>(inViews); l.Sort((a, b) => score(b).CompareTo(score(a)));
                        int n = 0;
                        foreach (var v in l)
                        {
                            if (n == most || score(v) < InsideFew) break;
                            bool near = false; foreach (var o in inWorst) if (math.distance(o.P, v.P) < 45) { near = true; break; }
                            if (near) continue;
                            inWorst.Add(v); inPoses.Enqueue(($"{kind}{n++}", EyeOf(v), math.degrees(math.atan2(v.Dir.x, v.Dir.y))));
                        }
                    }
                    { Worst("foreign", v => v.Foreign + v.Glass, 4); Worst("hole", v => v.Hole, 4); Worst("wall", v => v.WallIn, 3); Worst("road", v => v.RoadIn, 3); }
                    inPosed = false;
                }
                if (inPosed)
                {
                    cam.targetTexture = inBig; cam.Render(); cam.targetTexture = null;
                    SavePng(inBig, "in_" + inShot.name);
                    inPosed = false;
                }
                if (inPoses.Count == 0) { inRan = true; return; }
                inShot = inPoses.Dequeue();
                InsidePose(inShot.p, Quaternion.Euler(0, inShot.yaw, 0)); inPosed = true;
            }
            catch (Exception e) { Debug.LogError($"PreviewShots inside: view {inAt} failed {e}"); inRan = true; }
        }

        static void SavePng(RenderTexture from, string name)
        {
            var was = RenderTexture.active; RenderTexture.active = from;
            var tex = new Texture2D(from.width, from.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, from.width, from.height), 0, 0); tex.Apply();
            RenderTexture.active = was;
            File.WriteAllBytes(Path.Combine(outDir, name + ".jpg"), tex.EncodeToJPG(88));
            UnityEngine.Object.DestroyImmediate(tex);
        }

        static float[] Depth(int mask, float near, float far)
        {
            cam.cullingMask = mask; cam.targetTexture = inColour;
            RenderPipelineManager.beginCameraRendering += EnqueueGrab;
            try { cam.Render(); } finally { RenderPipelineManager.beginCameraRendering -= EnqueueGrab; cam.targetTexture = null; }
            var was = RenderTexture.active; RenderTexture.active = inRaw;
            var tex = new Texture2D(InsideW, InsideH, TextureFormat.RFloat, false); tex.ReadPixels(new Rect(0, 0, InsideW, InsideH), 0, 0);
            RenderTexture.active = was;
            var raw = tex.GetRawTextureData<float>(); var d = new float[raw.Length]; bool rev = SystemInfo.usesReversedZBuffer;
            for (int i = 0; i < d.Length; i++) d[i] = rev ? near * far / (raw[i] * (far - near) + near) : near * far / (far - raw[i] * (far - near));
            UnityEngine.Object.DestroyImmediate(tex);
            return d;
        }

        static Color32[] Colour(int mask)
        {
            cam.cullingMask = mask; cam.targetTexture = inColour; cam.Render(); cam.targetTexture = null;
            var was = RenderTexture.active; RenderTexture.active = inColour;
            var tex = new Texture2D(InsideW, InsideH, TextureFormat.RGBA32, false); tex.ReadPixels(new Rect(0, 0, InsideW, InsideH), 0, 0);
            RenderTexture.active = was;
            var c = tex.GetPixels32(); UnityEngine.Object.DestroyImmediate(tex);
            return c;
        }

        static void InsideMeasure(InView v)
        {
            var post = cam.GetUniversalAdditionalCameraData();
            bool postWas = post.renderPostProcessing; float farWas = cam.farClipPlane; int maskWas = cam.cullingMask;
            var flagsWas = cam.clearFlags; var backWas = cam.backgroundColor;
            post.renderPostProcessing = false; cam.farClipPlane = v.Far; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.magenta;
            // The tunnel's own signs hang in it (since 2026-12-27): TubePlateTests has where they may be; here they would hide what does not belong.
            var signs = new List<Renderer>(); foreach (var kv in inKinds) if (kv.Key.StartsWith("Signs")) foreach (var r in kv.Value) if (r != null && !r.forceRenderingOff) { r.forceRenderingOff = true; signs.Add(r); }
            try
            {
                float near = cam.nearClipPlane, far = v.Far;
                int tubes = 1 << TubeLayer, own = tubes | 1 << RibbonLayer, everything = maskWas | own;
                var dT = Depth(tubes, near, far); var dR = Depth(own, near, far); var dA = Depth(everything, near, far);
                var cR = Colour(own); var cA = Colour(everything);
                // The room round the view.
                var room = new InRoom(); float3 eye = cam.transform.position;
                foreach (var p in inPieces)
                {
                    if (math.distancesq((p.A + p.B) / 2, v.P) > 65 * 65) continue;
                    var a = FloatingOrigin.ToWorldXZ(new Utm33(p.A.x, p.A.y)); var b = FloatingOrigin.ToWorldXZ(new Utm33(p.B.x, p.B.y));
                    float hw = RoadConstants.TunnelHalf(p.Half, p.Tube);
                    room.Pieces.Add(new RoomPiece { A = a, B = b, Ya = p.Ya, Yb = p.Yb, W = hw, Half = p.Half, Tube = p.Tube, PortalA = p.PortalA, PortalB = p.PortalB });
                    if (p.PortalA) room.Portals.Add((a, math.normalize(a - b), p.Ya, hw));
                    if (p.PortalB) room.Portals.Add((b, math.normalize(b - a), p.Yb, hw));
                }
                float th = math.tan(math.radians(cam.fieldOfView) / 2), asp = (float)InsideW / InsideH;
                float3 right = cam.transform.right, up = cam.transform.up, fwd = cam.transform.forward;
                int nx = InsideW / InsidePick, ny = InsideH / InsidePick; var kind = new byte[nx * ny]; var where = new float3[nx * ny];
                Parallel.For(0, ny, j =>
                {
                    for (int i = 0; i < nx; i++)
                    {
                        int px = i * InsidePick + 1, py = j * InsidePick + 1, k = py * InsideW + px;
                        float3 ray = fwd + right * ((2f * (px + 0.5f) / InsideW - 1f) * th * asp) + up * ((2f * (py + 0.5f) / InsideH - 1f) * th);   // one metre deep
                        float z = dR[k], len = math.length(ray), reach = z * len; float3 dir = ray / len;
                        bool sky = z > far * 0.995f, gone = false, hole = false; float3 at = eye;
                        float c = 0f;
                        for (float s = 0.8f; ; s += math.max(0.75f, 0.9f * c))
                        {
                            bool last = s >= reach; float3 q = eye + dir * math.min(s, reach);
                            c = room.Clear(q, out bool lane, out float over);
                            if (c < -InsideOut)
                            {
                                if (room.Out(q)) gone = true; else { hole = true; at = q; }
                                break;
                            }
                            if (last)
                            {
                                if (!sky) { bool tube = dT[k] <= z * 1.001f + 0.005f; int o2 = j * nx + i; if (tube ? c > InsideTol : over > InsideTol + 0.02f * math.max(0f, reach - 25f) && over < 90f && c > InsideTol) { kind[o2] = (byte)(!tube ? 3 : lane ? 2 : 4); where[o2] = q; } }
                                break;
                            }
                        }
                        if (hole) { kind[j * nx + i] = 1; where[j * nx + i] = at; }
                        // Something else in front, or over it (glass, water, light).
                        int o = j * nx + i; bool glass = math.abs(cA[k].r - cR[k].r) > 14 || math.abs(cA[k].g - cR[k].g) > 14 || math.abs(cA[k].b - cR[k].b) > 14;
                        if (gone) continue;
                        if (dA[k] < z * 0.998f - 0.01f && dA[k] < far * 0.995f) { kind[o] = (byte)(kind[o] | 16); if ((kind[o] & 15) == 0) where[o] = eye + ray * dA[k]; }
                        else if (glass) kind[o] = (byte)(kind[o] | 32);
                    }
                });
                v.Asked = nx * ny; float3 sum = 0;
                for (int k = 0; k < kind.Length; k++)
                {
                    int g = kind[k] & 15;
                    if (g == 1) { v.Hole++; v.HoleAt = where[k]; }
                    if (g == 2) { v.WallIn++; v.InAt = where[k]; }
                    if (g == 3) { v.RoadIn++; v.InAt = where[k]; }
                    if (g == 4) { v.SideIn++; v.InAt = where[k]; }
                    if ((kind[k] & 16) != 0) { v.Foreign++; if (g == 0) v.ForeignAt = where[k]; }
                    if ((kind[k] & 32) != 0) v.Glass++;
                }
                if (v.Hole + v.WallIn + v.RoadIn + v.Foreign + v.Glass >= InsideFew && inOverlays++ < 60)
                {   // DIR/ov_vN.jpg: the view with its faults (hole red, wall yellow, road blue, foreign green, beside the lane grey)
                    var ov = new Texture2D(InsideW, InsideH, TextureFormat.RGB24, false); var px = (Color32[])cA.Clone();
                    for (int k = 0; k < px.Length; k++)
                    {
                        int i = math.min(nx - 1, k % InsideW / InsidePick), j = math.min(ny - 1, k / InsideW / InsidePick); byte f = kind[j * nx + i]; int g = f & 15;
                        px[k] = (Color32)Color.Lerp((Color)px[k] * 1.6f, (f & 48) != 0 ? Color.green : g == 1 ? Color.red : g == 2 ? Color.yellow : g == 3 ? Color.blue : g == 4 ? Color.white : Color.black, f == 0 ? 0f : g == 4 ? 0.15f : 0.6f);
                    }
                    ov.SetPixels32(px); ov.Apply(); File.WriteAllBytes(Path.Combine(outDir, $"ov_v{inAt}.jpg"), ov.EncodeToJPG(85)); UnityEngine.Object.DestroyImmediate(ov);
                }
                if (v.Foreign + v.Glass < InsideFew) return;
                // Which: one kind of object left out at a time; what no renderer makes is drawn instanced (the terrain, by its height, or the rest).
                int Left(float[] d, Color32[] c)
                {
                    int n = 0;
                    for (int j = 0; j < ny; j++) for (int i = 0; i < nx; i++)
                    {
                        int k = (j * InsidePick + 1) * InsideW + i * InsidePick + 1; var f = kind[j * nx + i];
                        if ((f & 16) != 0 && d[k] < dR[k] * 0.998f - 0.01f || (f & 32) != 0 && (math.abs(c[k].r - cR[k].r) > 14 || math.abs(c[k].g - cR[k].g) > 14 || math.abs(c[k].b - cR[k].b) > 14)) n++;
                    }
                    return n;
                }
                int sumAll = v.Foreign + v.Glass; var hidden = new List<Renderer>(); var names = new StringBuilder();
                var planes = GeometryUtility.CalculateFrustumPlanes(cam);
                foreach (var kv in inKinds)
                {
                    var off = new List<Renderer>();
                    foreach (var r in kv.Value) if (r != null && !r.forceRenderingOff && r.enabled && r.gameObject.activeInHierarchy && GeometryUtility.TestPlanesAABB(planes, r.bounds)) { r.forceRenderingOff = true; off.Add(r); }
                    if (off.Count == 0) continue;
                    int left = Left(Depth(everything, near, far), Colour(everything));
                    if (sumAll - left >= InsideFew) names.Append($"{kv.Key}:{sumAll - left} ");
                    sumAll = left; hidden.AddRange(off);
                    if (sumAll < InsideFew) break;
                }
                foreach (var r in hidden) r.forceRenderingOff = false;
                if (sumAll >= InsideFew)
                {
                    int ground = 0, rest = 0;
                    for (int k = 0; k < kind.Length; k++)
                    {
                        if ((kind[k] & 16) == 0) continue;
                        int j = k / nx, i = k % nx, px = i * InsidePick + 1, py = j * InsidePick + 1;
                        float3 q = eye + (fwd + right * ((2f * (px + 0.5f) / InsideW - 1f) * th * asp) + up * ((2f * (py + 0.5f) / InsideH - 1f) * th)) * dA[py * InsideW + px];
                        if (math.abs(world.CarvedHeightAt(FloatingOrigin.ToUtm(q.xz)) - q.y) < 1f) ground++; else rest++;
                    }
                    if (ground >= InsideFew) names.Append($"terrain:{ground} "); if (rest >= InsideFew) names.Append($"instanced:{rest} ");
                    if (ground < InsideFew && rest < InsideFew) names.Append($"tint:{sumAll} ");
                }
                v.Kinds = names.ToString().Trim();
            }
            finally { foreach (var r in signs) if (r != null) r.forceRenderingOff = false; post.renderPostProcessing = postWas; cam.farClipPlane = farWas; cam.cullingMask = maskWas; cam.clearFlags = flagsWas; cam.backgroundColor = backWas; }
        }

        /// <summary>
        /// What a car meets in every tube (owner 2026-12-24, Vålerenga: a car stopped by something unseen, that a survey of what is drawn does not find): its box at both
        /// edges and in the middle of the carriageway, every metre. STOP: any collider in its way, whosever it is, with houses' and trees' colliders loaded round it as round a
        /// car, or a house that pushes it (the footprint rule). BUMP: a step in the ground its wheels ride on. EDGE: a step in the asphalt that is drawn, out to the walls.
        /// </summary>
        static void CarSurvey(Utm33 at)
        {
            var car = UnityEngine.Object.FindAnyObjectByType<Rally.Vehicle.CarController>();
            var c = new double2(at.E, at.N); float was = world.ReferenceY; var kinds = new SortedDictionary<string, int>(); var said = new HashSet<string>(); var last = new float3(1e9f);
            var road = new List<GameObject>(); var made = new List<GameObject>();
            foreach (var r in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                if (r.enabled && r.sharedMaterial != null && r.sharedMaterial.shader.name == "Rally/Road" && r.GetComponent<MeshFilter>()?.sharedMesh is Mesh m && m.isReadable)
                { var g = new GameObject("RoadProbe"); g.transform.SetParent(r.transform, false); var mc = g.AddComponent<MeshCollider>(); mc.enabled = false; mc.sharedMesh = m; road.Add(g); made.Add(g); }
            var faces = new FaceGrid(road);
            void Say(string what, double2 p, string more) { if (said.Add(what + (long)(p.x / 5) + "," + (long)(p.y / 5))) inStepList.Append(FormattableString.Invariant($"{what} {LL(p)} {p.x:0.0} {p.y:0.0} {more}\n")); }
            try
            {
                foreach (var q in inPieces)
                {
                    double len = math.distance(q.A, q.B); if (len < 0.3 || math.distance(q.A, c) > insideRadius) continue;
                    var t = (q.B - q.A) / len; var n = new double2(-t.y, t.x); float W0 = RoadConstants.TunnelHalf(q.Half, q.Tube), yaw = (float)math.atan2(t.x, t.y), rise = (q.Yb - q.Ya) / (float)len;
                    var here = FloatingOrigin.ToWorld(new Utm33(q.A.x, q.A.y), q.Ya);
                    if (math.distance(here, last) > 25) { last = here; world.RefreshColliders(here); world.UpdateHouseColliders(here, true); Physics.SyncTransforms(); }
                    for (int side = -1; side <= 1; side++)
                        for (double s = 0; s < len; s += 1)
                        {
                            var p = q.A + t * s + n * (side * math.max(0f, q.Half - 1f)); float y = q.Ya + rise * (float)s; var w = FloatingOrigin.ToWorld(new Utm33(p.x, p.y), y); inDriven++;
                            world.ReferenceY = y + 0.5f; string stop = null;
                            if (world.FootprintPush(w.xz, yaw, 2.1f, 0.9f, 0.5f, out _)) stop = "house_rule";
                            foreach (var h in Physics.OverlapBox(new Vector3(w.x, y + 1f, w.z), new Vector3(0.9f, 0.6f, 2f), Quaternion.Euler(-math.degrees(math.atan(rise)), math.degrees(yaw), 0), RallyLayers.SolidMask, QueryTriggerInteraction.Ignore))
                                if (car == null || !h.transform.IsChildOf(car.transform)) stop = h.gameObject.name.Split('(')[0].Trim().Replace(' ', '_');
                            if (stop == null) continue;
                            inStops++; kinds[stop] = kinds.TryGetValue(stop, out int had) ? had + 1 : 1; Say("STOP", p, $"{stop} side {side}");
                        }
                    // Along five lines, on into the next piece: the ground (in the lanes) and the drawn asphalt (to the walls) rise with the road, no more.
                    world.Roads.Nearest(new Utm33((q.A.x + q.B.x) / 2, (q.A.y + q.B.y) / 2), 4, RoadLayer.Tunnel, out var own);
                    for (int l = -2; l <= 2; l++)
                    {
                        float lat = l == 0 ? 0f : math.sign(l) * (math.abs(l) == 1 ? math.max(0f, q.Half - 0.3f) : W0 - 0.25f), g0 = float.NaN, d0 = float.NaN; bool lane = math.abs(l) < 2;
                        for (double s = -0.3; s < len + 0.3; s += 0.3)
                        {
                            var p = q.A + t * s + n * lat; float y = q.Ya + rise * (float)s; var w = FloatingOrigin.ToWorld(new Utm33(p.x, p.y), y); world.ReferenceY = y + RoadConstants.RoadLift + RoadConstants.SurfaceLift(0f, q.Half);   // the car's base
                            if (s > 0 && s < len && world.TunnelWayAt(w.xz, out long there) && there != own.Id) { g0 = d0 = float.NaN; continue; }   // behind the wall between two tubes: the other one
                            float down = faces.Near(new Vector3(w.x, y + 1.6f, w.z), Vector3.down, 2.6f), d = 1.6f - down;   // over the graded road
                            if (lane)
                            {
                                float g = world.HeightAt(w.xz) - y;
                                if (!float.IsNaN(g0) && math.abs(g - g0) > 0.06f) { inBumps++; Say("BUMP", p, FormattableString.Invariant($"{g0:0.00} {g:0.00} line {l}")); }
                                g0 = g;
                            }
                            if (!float.IsNaN(d0) && (float.IsNaN(d) ? lane : math.abs(d - d0) > 0.06f)) { inEdges++; Say("EDGE", p, FormattableString.Invariant($"{d0:0.00} {d:0.00} line {l}")); }
                            if (!float.IsNaN(d) || lane) d0 = d;
                        }
                    }
                }
            }
            finally { world.ReferenceY = was; foreach (var g in made) UnityEngine.Object.DestroyImmediate(g); }
            var ks = new StringBuilder(); foreach (var kv in kinds) ks.Append($" {kv.Key} {kv.Value}"); inStopKinds = ks.ToString().Trim();
        }

        /// <summary>The drawn inside every half metre along every piece: rays across (0.4, 1.4 and 3 m up), and up at five places over the road. A step is a
        /// jump between two neighbours that both lie near the tube's own wall or roof (an opening into another tube is none).</summary>
        static void StepSurvey(Utm33 at)
        {
            var probes = new List<GameObject>();
            foreach (var go in inTunnels) { var p = new GameObject("TubeProbe"); p.transform.SetParent(go.transform, false); p.AddComponent<MeshCollider>().sharedMesh = go.GetComponent<MeshFilter>().sharedMesh; probes.Add(p); }
            var faces = new FaceGrid(probes);
            var c = new double2(at.E, at.N);
            inNext = new int[inPieces.Count];
            {   // the piece a tube goes on as: the straightest from its end
                var starts = new Dictionary<double2, List<int>>();
                for (int i = 0; i < inPieces.Count; i++) { if (!starts.TryGetValue(inPieces[i].A, out var l)) starts[inPieces[i].A] = l = new List<int>(1); l.Add(i); }
                for (int i = 0; i < inPieces.Count; i++)
                {
                    inNext[i] = -1; double top = 0.7; var d = math.normalize(inPieces[i].B - inPieces[i].A);
                    if (starts.TryGetValue(inPieces[i].B, out var l)) foreach (int k in l) { double c1 = math.dot(d, math.normalize(inPieces[k].B - inPieces[k].A)); if (c1 > top) { top = c1; inNext[i] = k; } }
                }
            }
            var dump = new StringBuilder("# way Ae An Be Bn Ya Yb half tubehalf roof portalA portalB\n");
            foreach (var p in inPieces)
                dump.Append(FormattableString.Invariant($"{(world.Roads.Nearest(new Utm33((p.A.x + p.B.x) / 2, (p.A.y + p.B.y) / 2), 4, RoadLayer.Tunnel, out var dh) ? dh.Id : 0)} {p.A.x:0.00} {p.A.y:0.00} {p.B.x:0.00} {p.B.y:0.00} {p.Ya:0.00} {p.Yb:0.00} {p.Half:0.00} {RoadConstants.TunnelHalf(p.Half, p.Tube):0.00} {p.Tube.Roof:0.0} {(p.PortalA ? 1 : 0)} {(p.PortalB ? 1 : 0)}\n"));
            File.WriteAllText(Path.Combine(outDir, "inside_pieces.txt"), dump.ToString());
            foreach (var p in inPieces) if (math.distance(p.A, p.B) > 1.5 && math.abs(p.Yb - p.Ya) > 0.15f * (float)math.distance(p.A, p.B)) { inSteep++; inStepList.Append(FormattableString.Invariant($"STEEP {LL(p.A)} {p.Ya:0.0} {p.Yb:0.0} in {math.distance(p.A, p.B):0.0} m\n")); }
            var lines = new string[inPieces.Count]; int[] hits = new int[inPieces.Count], cuts = new int[inPieces.Count];
            // Coordinates on the main thread: FloatingOrigin is not asked from the workers.
            var A = new float3[inPieces.Count]; var B = new float3[inPieces.Count]; var ll = new string[inPieces.Count];
            for (int i = 0; i < inPieces.Count; i++) { var p = inPieces[i]; A[i] = FloatingOrigin.ToWorld(new Utm33(p.A.x, p.A.y), p.Ya); B[i] = FloatingOrigin.ToWorld(new Utm33(p.B.x, p.B.y), p.Yb); ll[i] = LL(p.A) + " " + (world.Roads.Nearest(new Utm33((p.A.x + p.B.x) / 2, (p.A.y + p.B.y) / 2), 4, RoadLayer.Tunnel, out var rh) ? rh.Id : 0); }
            Parallel.For(0, inPieces.Count, i =>
            {
                var p = inPieces[i]; if (math.distance(p.A, c) > insideRadius) return;
                int nx = inNext[i]; bool has = nx >= 0;
                float[] was = null; float wasW = 0;
                foreach (int k in has ? new[] { i, nx } : new[] { i })
                {
                    var q = inPieces[k]; float W0 = RoadConstants.TunnelHalf(q.Half, q.Tube);
                    float3 ab = B[k] - A[k]; float len = math.length(ab.xz); if (len < 0.3f) continue;
                    float2 t = ab.xz / len; float3 n = new float3(-t.y, 0, t.x);
                    int m = k == i ? math.max(1, (int)(len / 0.5f)) : 1;
                    for (int s = 0; s < m; s++)
                    {
                        float3 o = A[k] + ab * ((s + 0.5f) * 0.5f / len > 1 ? 0.5f : (s + 0.5f) * 0.5f / len) + new float3(0, RoadConstants.RoadLift, 0);
                        var now = new float[11]; cuts[i]++;
                        for (int side = 0; side < 2; side++)
                            for (int h = 0; h < 3; h++) now[side * 3 + h] = faces.Near(o + new float3(0, h == 0 ? 0.4f : h == 1 ? 1.4f : 3f, 0), side == 0 ? n : -n, W0 + 0.6f);
                        for (int u = 0; u < 5; u++) now[6 + u] = faces.Near(o + n * (u == 2 ? 0.5f : (u - 2) * 0.35f * W0) + new float3(0, 2f, 0), new float3(0, 1, 0), 8f);
                        if (was != null)
                            for (int r = 0; r < 11; r++)
                            {
                                if (float.IsNaN(now[r]) || float.IsNaN(was[r]) || math.abs(now[r] - was[r]) < InsideJump) continue;
                                if (r < 6 && (now[r] < W0 - 1f || was[r] < W0 - 1f)) continue;   // a wall running out at a split's nose
                                if (r >= 6 && (now[r] > RoadConstants.TunnelRoofAt((r - 8) * 0.35f * W0, q.Half, q.Tube) - 1.5f) != (was[r] > RoadConstants.TunnelRoofAt((r - 8) * 0.35f * W0, q.Half, q.Tube) - 1.5f)) continue;   // a lower tube's roof passes over
                                hits[i]++;
                                lines[i] += FormattableString.Invariant($"STEP {ll[i]} {(r < 6 ? $"wall{(r < 3 ? "L" : "R")}{r % 3}" : "roof" + (r - 6))} {was[r]:0.00} {now[r]:0.00} width {wasW:0.00} {W0:0.00} {(k == i ? "in piece" : "joint")}\n");
                                break;
                            }
                        was = now; wasW = W0;
                    }
                }
            });
            for (int i = 0; i < lines.Length; i++) { inSteps += hits[i]; inSections += cuts[i]; if (lines[i] != null) inStepList.Append(lines[i]); }
            foreach (var p in probes) UnityEngine.Object.DestroyImmediate(p);
        }

        static void InsideReport()
        {
            int foreign = 0, holes = 0, walls = 0, sides = 0, roads = 0, mouths = 0, bad = 0, share = 0; var kinds = new SortedDictionary<string, int>();
            var vb = new StringBuilder("# name e n y yaw: the views (-previewInsideAt)\n");
            inOut.Append("# view ll way roadY far mouth | hole wall_in side_in road_in foreign glass of asked | kinds | hole_at in_at foreign_at (lat,lon,height over road)\n");
            string At(float3 q, InView v) => math.all(q == 0) ? "-" : FormattableString.Invariant($"{LL(new double2(FloatingOrigin.ToUtm(q.xz).E, FloatingOrigin.ToUtm(q.xz).N))},{q.y - v.RoadY:0.0}");
            for (int i = 0; i < inViews.Count; i++)
            {
                var v = inViews[i]; if (v.Mouth) mouths++;
                vb.Append(FormattableString.Invariant($"v{i} {v.P.x:0.00} {v.P.y:0.00} {v.RoadY + RoadConstants.RoadLift + 1.4f:0.00} {math.degrees(math.atan2(v.Dir.x, v.Dir.y)):0.0}\n"));
                bool f = v.Foreign + v.Glass >= InsideFew, h = v.Hole >= InsideFew, w = v.WallIn >= InsideFew, r = v.RoadIn >= InsideFew, sd = v.SideIn >= InsideFew;
                if (f) foreign++; if (h) holes++; if (w) walls++; if (r) roads++; if (sd) sides++;
                if (!(f || h || w || r || sd)) continue;
                if (f || h || w || r) bad++; share += v.Hole + v.WallIn + v.RoadIn + v.Foreign + v.Glass;
                foreach (var k in v.Kinds.Split(' ')) if (f && k.Length > 0) { var n = k.Split(':')[0]; kinds[n] = kinds.TryGetValue(n, out var c) ? c + 1 : 1; }
                inOut.Append(FormattableString.Invariant($"v{i} {LL(v.P)} {v.Way} {v.RoadY:0.0} {v.Far:0} {(v.Mouth ? "mouth" : "deep")} | {v.Hole} {v.WallIn} {v.SideIn} {v.RoadIn} {v.Foreign} {v.Glass} of {v.Asked} | {v.Kinds} | {At(v.HoleAt, v)} {At(v.InAt, v)} {At(v.ForeignAt, v)}\n"));
            }
            var ks = new StringBuilder(); foreach (var kv in kinds) ks.Append($" {kv.Key} {kv.Value}");
            string sum = $"inside: views {inViews.Count} (within 60 m of a portal {mouths}, not drawn {inSkipped}) bad {bad} FOREIGN {foreign} [{ks.ToString().Trim()}] HOLE {holes} WALL_IN {walls} ROAD_IN {roads} (SIDE_IN {sides}) bad_pixels {share} STEP {inSteps} of {inSections} sections, STEEP {inSteep}, tunnel triangles {inTris} | CAR: STOP {inStops} [{inStopKinds}] BUMP {inBumps} EDGE {inEdges} of {inDriven}\n";
            File.WriteAllText(Path.Combine(outDir, "inside.txt"), sum + inOut + inStepList);
            File.WriteAllText(Path.Combine(outDir, "inside_views.txt"), vb.ToString());
            Debug.Log("PreviewShots " + sum);
        }
    }
}
