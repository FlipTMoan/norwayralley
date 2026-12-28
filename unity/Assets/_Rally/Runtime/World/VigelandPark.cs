using System;
using System.Collections.Generic;
using Rally.Core;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.World
{
    /// <summary>
    /// The Vigeland installation in Frognerparken, Oslo (tasks/plan_20261217_vigeland.md; owner 2026-12-17): the landmark record
    /// <c>vigelandsparken</c> (<see cref="LandmarkShape.Park"/>) built along its axis from the OSM data in VigelandPark.Data.g.cs —
    /// the granite main gate on Kirkeveien with its gatehouses, the bridge with its bronze figures on the parapets, the fountain
    /// (basin, centre group, the 20 tree groups), the stepped plateau with the Monolith and its 36 granite groups, the Wheel of Life,
    /// the mapped trees of the avenues and the park's paths. Simplified original low-poly forms, not copies of the sculptures (Vigeland
    /// d. 1943). Three draws: the main forms as a tile mesh (LODGroup), the paths as a near mesh on the drawn ground, the figures,
    /// groups and trees instanced per model within <see cref="DrawRadius"/> (one shared mesh per model). All in Rally/Statues
    /// (granite and bronze colours, the season's snow, bare crowns in winter). The record reaches over two coarse tiles: each tile
    /// builds the elements whose root it holds. Nothing solid stands on a road's carriageway or shoulder (dropped and counted) or on a
    /// drawn path (avenue trees nudged off the strip, up to <see cref="MaxNudge"/>, else dropped); <see cref="Stats"/> counts what is
    /// left on either independently (both must be 0).
    /// </summary>
    public static partial class VigelandPark
    {
        public const float DrawRadius = 450f, MaxNudge = 1.2f;
        /// <summary>Colours (sRGB hex): light Iddefjord granite, the bronze's dark patina, wrought iron, the gatehouses' copper.</summary>
        public const uint Granite = 0xa6a39b, GraniteDark = 0x8f8c85, Bronze = 0x434c3e, Iron = 0x1e1f1f, Copper = 0x6c9a85, Water = 0x3f5a66;

        /// <summary>The instanced models (one shared mesh each).</summary>
        public enum Model { Figure, Pair, Mother, Child, GroupA, GroupB, TreeGroup, Broadleaf, Birch, Conifer }
        public const int ModelCount = 10;

        /// <summary>Counts of one tile's part of the park (or the sum), for the log, the tests and the survey.</summary>
        public sealed class Stats
        {
            public int Forms, Figures, Trees, PathRuns, FormVertices, PathVertices, TreesNudged, TreesDropped, RoadDropped, PathsOnRoads;
            /// <summary>The independent survey: solids placed whose footprint reaches a road's carriageway or shoulder / a drawn path strip.</summary>
            public int OnRoads, OnPaths;
            public void Add(Stats o)
            {
                Forms += o.Forms; Figures += o.Figures; Trees += o.Trees; PathRuns += o.PathRuns; FormVertices += o.FormVertices; PathVertices += o.PathVertices;
                TreesNudged += o.TreesNudged; TreesDropped += o.TreesDropped; RoadDropped += o.RoadDropped; PathsOnRoads += o.PathsOnRoads; OnRoads += o.OnRoads; OnPaths += o.OnPaths;
            }
            public override string ToString() => FormattableString.Invariant(
                $"forms {Forms}, figures {Figures}, trees {Trees} (nudged off paths {TreesNudged}, dropped {TreesDropped}), path runs {PathRuns}, vertices forms {FormVertices} paths {PathVertices}, dropped by roads {RoadDropped}, path pieces on roads left out {PathsOnRoads}, solids on roads {OnRoads}, on paths {OnPaths}");
        }

        /// <summary>One tile's part: the instances per model (tile-local matrices), the near path mesh is <see cref="StaveChurchPiece.Lods"/>[1].</summary>
        public sealed class Piece
        {
            public readonly List<Matrix4x4>[] Instances = new List<Matrix4x4>[ModelCount];
            public readonly Stats Stats = new Stats();
            /// <summary>Footprints of every solid placed (tile-local xz, radius), for the survey.</summary>
            public readonly List<(float2 p, float r)> Solids = new List<(float2, float)>();
            public Piece() { for (int i = 0; i < ModelCount; i++) Instances[i] = new List<Matrix4x4>(); }
        }

        /// <summary>Every tile part built since the start (the survey's sum; reset by the tests).</summary>
        public static readonly Stats Totals = new Stats();

        // ---- Axis frame --------------------------------------------------------------------------------------------------------

        static float2 Gate => VigelandData.Gate;
        static float2 Axis => VigelandData.Axis;
        static float2 V => new float2(-Axis.y, Axis.x);
        /// <summary>A point s m along the axis from the gate and t m to its left, in metres from the anchor.</summary>
        public static float2 At(float s, float t) => Gate + Axis * s + V * t;
        static float2 P2(float[] a, int i) => new float2(a[2 * i], a[2 * i + 1]);
        static float Yaw(float2 dir) => math.degrees(math.atan2(dir.x, dir.y));

        /// <summary>The park's path runs (metres from the anchor): points, half width, surface, steps.</summary>
        public struct PathRun { public float2[] Pts; public float Half; public int Surface; public bool Steps; }

        static List<PathRun> paths;
        /// <summary>Path segments left out because they would pass under a solid form (<see cref="FixedSolids"/>).</summary>
        public static int PathPiecesCut { get; private set; }
        public static IReadOnlyList<PathRun> Paths()
        {
            if (paths != null) return paths;
            var l = new List<PathRun>();
            var fixedSolids = FixedSolids(); PathPiecesCut = 0;
            for (int i = 0; i < VigelandData.Paths.Length;)
            {
                int sf = (int)VigelandData.Paths[i], kind = (int)VigelandData.Paths[i + 1], n = (int)VigelandData.Paths[i + 2];
                var pts = new float2[n];
                for (int j = 0; j < n; j++) pts[j] = new float2(VigelandData.Paths[i + 3 + 2 * j], VigelandData.Paths[i + 4 + 2 * j]);
                float half = kind == 2 ? 1.5f : sf == 0 ? 1.25f : 1.75f;
                // Split the run where a segment would pass under a solid form (a path through the gate between two pillars, a walk
                // ending at the Monolith): those segments are not drawn.
                var run = new List<float2> { pts[0] };
                for (int j = 1; j < n; j++)
                {
                    bool blocked = false;
                    foreach (var (fp, fr) in fixedSolids) if (SegDist(fp, pts[j - 1], pts[j]) < half + fr + 0.05f) { blocked = true; break; }
                    if (blocked) { PathPiecesCut++; if (run.Count >= 2) l.Add(new PathRun { Pts = run.ToArray(), Surface = sf, Steps = kind == 2, Half = half }); run = new List<float2> { pts[j] }; }
                    else run.Add(pts[j]);
                }
                if (run.Count >= 2) l.Add(new PathRun { Pts = run.ToArray(), Surface = sf, Steps = kind == 2, Half = half });
                i += 3 + 2 * n;
            }
            return paths = l;
        }

        static float SegDist(float2 p, float2 a, float2 b)
        {
            var d = b - a; float l2 = math.lengthsq(d);
            float t = l2 < 1e-6f ? 0 : math.saturate(math.dot(p - a, d) / l2);
            return math.distance(p, a + d * t);
        }

        /// <summary>How far a circle (anchor frame) reaches into the nearest drawn path strip (≤ 0: clear), and the way out.</summary>
        public static float IntoPath(float2 p, float r, out float2 away)
        {
            float worst = float.MinValue; away = float2.zero;
            foreach (var run in Paths())
                for (int i = 1; i < run.Pts.Length; i++)
                {
                    float2 a = run.Pts[i - 1], b = run.Pts[i];
                    float d = SegDist(p, a, b), into = run.Half + r - d;
                    if (into > worst)
                    {
                        worst = into;
                        var ab = b - a; float l2 = math.lengthsq(ab);
                        var q = a + ab * (l2 < 1e-6f ? 0 : math.saturate(math.dot(p - a, ab) / l2));
                        away = math.normalizesafe(p - q, new float2(-ab.y, ab.x) / math.max(math.sqrt(l2), 1e-3f));
                    }
                }
            return worst;
        }

        // ---- Building a tile's part ------------------------------------------------------------------------------------------

        internal sealed class Ctx
        {
            public BuildingSet Set; public LandmarkSpec Spec; public Utm33 Origin; public float2 Anchor; public float Size;
            public Func<Utm33, float> GroundUtm; public IRoadQuery Roads; public Piece Piece; public MeshB Forms, Paths, Collider;
            public bool Mine(float2 a) { var p = Anchor + a; return p.x >= 0 && p.y >= 0 && p.x < Size && p.y < Size; }
            public float G(float2 a) => GroundUtm(Origin + (double2)(Anchor + a));
            public float3 L(float2 a, float y) => new float3(Anchor.x + a.x, y, Anchor.y + a.y);
            public bool OnRoad(float2 a, float r)
            {
                if (Roads == null) return false;
                return Roads.Nearest(Origin + (double2)(Anchor + a), 60, out var hit) && !hit.Tunnel
                    && hit.Distance - r < hit.Half + RoadConstants.ShoulderOf(hit.Half);
            }
        }

        /// <summary>
        /// The tile's part of the park (<see cref="Buildings"/>' point records): the forms mesh (<see cref="StaveChurchPiece.Lods"/>[0]),
        /// the near path mesh ([1]), the instances, the solids' collider. <paramref name="groundUtm"/> samples the tile's ground.
        /// </summary>
        public static StaveChurchPiece Build(BuildingSet set, LandmarkSpec spec, Utm33 origin, Func<Utm33, float> groundUtm, IRoadQuery roads, float tileSize)
        {
            var c = new Ctx
            {
                Set = set, Spec = spec, Origin = origin, Anchor = (float2)(spec.Anchor - new double2(origin.E, origin.N)), Size = tileSize,
                GroundUtm = groundUtm, Roads = roads, Piece = new Piece(), Forms = new MeshB(), Paths = new MeshB(), Collider = new MeshB(),
            };
            GateForms(c); BridgeForms(c); FountainForms(c); PlateauForms(c); WheelForms(c); Trees(c); PathStrips(c);
            var st = c.Piece.Stats;
            foreach (var (p, r) in c.Piece.Solids)
            {
                var a = p - c.Anchor;
                if (c.OnRoad(a, r)) st.OnRoads++;
                if (IntoPath(a, r, out _) > 0.01f) st.OnPaths++;
            }
            var piece = new StaveChurchPiece { Id = 0, Name = spec.Name, FromTable = true, Park = c.Piece };
            st.FormVertices = c.Forms.Count; st.PathVertices = c.Paths.Count;
            if (c.Forms.Count > 0) { piece.Lods[0] = c.Forms.ToMesh("VigelandForms"); piece.Top = c.Forms.Top; piece.Triangles[0] = c.Forms.Idx.Count / 3; }
            if (c.Paths.Count > 0) piece.Lods[1] = c.Paths.ToMesh("VigelandPaths");
            if (c.Collider.Count > 0) set.ColliderMeshes.Add(c.Collider.ToColliderMesh("VigelandSolid"));
            int inst = 0; foreach (var l in c.Piece.Instances) inst += l.Count;
            if (c.Forms.Count + c.Paths.Count + inst == 0) return null;
            Totals.Add(st);
            Debug.Log(FormattableString.Invariant($"vigeland: tile {origin.E:F0},{origin.N:F0}: {st}"));
            return piece;
        }

        /// <summary>A solid's footprint: dropped (false) when it reaches a road's carriageway or shoulder, else recorded for the survey.</summary>
        static bool Solid(Ctx c, float2 a, float r)
        {
            if (c.OnRoad(a, r)) { c.Piece.Stats.RoadDropped++; return false; }
            c.Piece.Solids.Add((c.Anchor + a, r));
            return true;
        }

        static void Instance(Ctx c, Model m, float2 a, float y, float yawDeg, float scale)
        {
            c.Piece.Instances[(int)m].Add(Matrix4x4.TRS(c.L(a, y), Quaternion.Euler(0, yawDeg, 0), Vector3.one * scale));
            if (m < Model.Broadleaf) c.Piece.Stats.Figures++; else c.Piece.Stats.Trees++;
        }

        static float Hash(int i, uint salt) => (math.hash(new uint2((uint)i, salt)) & 0xffff) / 65535f;

        // ---- The main gate -----------------------------------------------------------------------------------------------------

        /// <summary>The gate's pillars (metres from the anchor): between the 7 OSM gate nodes and half a gap beyond the ends; the gate line.</summary>
        static List<float2> GatePillars(out float2 line)
        {
            var g = VigelandData.GateNodes; int n = g.Length / 2;
            line = math.normalize(P2(g, n - 1) - P2(g, 0));
            var pil = new List<float2>();
            pil.Add(P2(g, 0) - (P2(g, 1) - P2(g, 0)) * 0.5f);
            for (int i = 1; i < n; i++) pil.Add((P2(g, i - 1) + P2(g, i)) * 0.5f);
            pil.Add(P2(g, n - 1) + (P2(g, n - 1) - P2(g, n - 2)) * 0.5f);
            return pil;
        }

        /// <summary>The solid main forms' footprints (metres from the anchor, radius): pillars, gatehouses, the bridge's end columns, the
        /// fountain's centre, the Monolith, the Wheel. No path strip is drawn through them (<see cref="Paths"/>).</summary>
        public static List<(float2 p, float r)> FixedSolids()
        {
            var l = new List<(float2, float)>();
            var pil = GatePillars(out var line);
            foreach (var p in pil) l.Add((p, 0.8f));
            l.Add((pil[0] - line * 4.1f, 3.3f)); l.Add((pil[pil.Count - 1] + line * 4.1f, 3.3f));
            foreach (float s in new[] { BridgeS0, BridgeS1 }) foreach (float side in new[] { -1f, 1f }) l.Add((At(s, side * (BridgeHalf + 0.4f)), 0.9f));
            l.Add((VigelandData.FountainCentre, 3.6f)); l.Add((VigelandData.Monolith, 2.4f)); l.Add((VigelandData.Wheel, 1.9f));
            return l;
        }

        static void GateForms(Ctx c)
        {
            // Hovedportalen on Kirkeveien: granite pillars between the 7 OSM gate nodes and beyond the ends, the iron leaves standing open
            // against them, a gatehouse with a copper pyramid roof at each end. Sizes est. (no published figures found).
            int n = VigelandData.GateNodes.Length / 2;
            var pil = GatePillars(out var line);
            float yaw = Yaw(line);
            foreach (var p in pil)
            {
                if (!c.Mine(p) || !Solid(c, p, 0.8f)) continue;
                float y = c.G(p);   // (no path strip passes a pillar: FixedSolids)
                c.Forms.Box(c.L(p, y - 0.5f), new float3(1.1f, 3.7f, 1.1f), yaw, Granite, 1f);
                c.Forms.Box(c.L(p, y + 3.2f), new float3(1.4f, 0.35f, 1.4f), yaw, GraniteDark, 1f);
                c.Forms.Box(c.L(p, y + 3.55f), new float3(0.5f, 0.5f, 0.5f), yaw, Iron, 0.5f);   // the lantern
                c.Collider.Box(c.L(p, y - 2f), new float3(1.1f, 6f, 1.1f), yaw);
                c.Piece.Stats.Forms++;
            }
            // The leaves, open: two per passage, along the axis from the pillars' inner faces.
            for (int i = 0; i < n; i++)
            {
                float2 a = pil[i], b = pil[i + 1];
                float w = math.distance(a, b) - 1.1f;
                if (w < 1f) continue;
                foreach (var (from, sgn) in new[] { (a, 1f), (b, -1f) })
                {
                    var hinge = from + line * sgn * 0.6f;
                    var mid = hinge + Axis * (w * 0.25f);
                    if (!c.Mine(mid) || IntoPath(mid, 0.05f, out _) > 0) continue;
                    float y = c.G(mid);
                    c.Forms.Box(c.L(mid, y + 0.05f), new float3(0.06f, 2.6f, w * 0.5f), yaw, Iron, 0.3f);
                }
            }
            for (int e = 0; e < 2; e++)
            {
                var end = e == 0 ? pil[0] - line * 4.1f : pil[pil.Count - 1] + line * 4.1f;
                if (!c.Mine(end) || !Solid(c, end, 3.2f)) continue;
                float y = c.G(end), lo = y;
                foreach (var d in new[] { new float2(-2.3f, -2.3f), new float2(2.3f, -2.3f), new float2(2.3f, 2.3f), new float2(-2.3f, 2.3f) }) lo = math.min(lo, c.G(end + d));
                c.Forms.Box(c.L(end, lo - 0.5f), new float3(4.6f, y - lo + 4.0f, 4.6f), yaw, Granite, 1f);
                c.Forms.Pyramid(c.L(end, y + 3.5f), 5.2f, 5.2f, 2.8f, yaw, Copper, 1f);
                c.Collider.Box(c.L(end, lo - 1f), new float3(4.6f, y - lo + 5f, 4.6f), yaw);
                c.Piece.Stats.Forms++;
            }
        }

        // ---- The bridge --------------------------------------------------------------------------------------------------------

        const float BridgeS0 = 192f, BridgeS1 = 310f, BridgeHalf = 8.2f, Parapet = 1.0f;

        /// <summary>The deck's walking level over the anchor's datum: level, 0.4 m over the higher bank.</summary>
        /// <summary>Where the game already draws a deck along the axis (the OSM pedestrian street w807750159 / w5094604, bridge=yes), the
        /// park's deck takes its height and leaves its band (carriageway + shoulder) to it: one deck, not two.</summary>
        static float DeckY(Ctx c) => GameDeck(c, out float y, out _) ? y : math.max(c.G(At(BridgeS0, 0)), c.G(At(BridgeS1, 0))) + 0.4f;

        static bool GameDeck(Ctx c, out float y, out float band)
        {
            y = 0; band = 0;
            if (c.Roads == null || c.Roads.BridgeSegmentCount == 0) return false;
            if (!c.Roads.Nearest(c.Origin + (double2)(c.Anchor + At(251, 0)), 4, RoadLayer.Deck, out var hit)) return false;
            y = hit.RoadY; band = hit.Half + RoadConstants.ShoulderOf(hit.Half) + 0.05f;
            return band < BridgeHalf - 1.5f;
        }

        static void BridgeForms(Ctx c)
        {
            // Broen (granite, 58 bronze figures; WP no). Built here between the bridge's ends on the axis (OSM man_made=bridge r11137268
            // spans the pond), 16.4 m wide (the figures stand 7.5–9.5 m off the axis), a level deck on three piers.
            var root = At(BridgeS0 + 4, 0);
            if (c.Mine(root))
            {
                float y = DeckY(c), len = BridgeS1 - BridgeS0, yaw = Yaw(Axis);
                var mid = At((BridgeS0 + BridgeS1) * 0.5f, 0);
                if (GameDeck(c, out _, out float band))
                    foreach (float side in new[] { -1f, 1f })   // the walks either side of the game's deck
                        c.Forms.Box(c.L(mid + V * side * (band + BridgeHalf) * 0.5f, y - 1.3f), new float3(BridgeHalf - band, 1.3f, len), yaw, Granite, 1f);
                else c.Forms.Box(c.L(mid, y - 1.3f), new float3(2 * BridgeHalf, 1.3f, len), yaw, Granite, 1f);
                foreach (float side in new[] { -1f, 1f })
                    c.Forms.Box(c.L(mid + V * side * (BridgeHalf - 0.4f), y), new float3(0.8f, Parapet, len), yaw, GraniteDark, 1f);
                foreach (float s in new[] { 225f, 251f, 277f })
                {
                    var p = At(s, 0); float lo = math.min(c.G(p + V * 6), c.G(p - V * 6));
                    c.Forms.Box(c.L(p, lo - 0.5f), new float3(2 * BridgeHalf - 1f, y - 1.3f - lo + 0.5f, 3f), yaw, GraniteDark, 0.3f);
                }
                // The four granite columns at the bridge's ends.
                foreach (float s in new[] { BridgeS0, BridgeS1 })
                    foreach (float side in new[] { -1f, 1f })
                    {
                        var p = At(s, side * (BridgeHalf + 0.4f));
                        if (!Solid(c, p, 0.9f)) continue;
                        c.Forms.Box(c.L(p, math.min(y, c.G(p)) - 0.5f), new float3(1.3f, y + 3.6f - math.min(y, c.G(p)) + 0.5f, 1.3f), yaw, Granite, 1f);
                        c.Forms.Box(c.L(p, y + 3.6f), new float3(0.9f, 1.4f, 0.9f), yaw, GraniteDark, 1f);   // the carved top, est.
                    }
                c.Piece.Stats.Forms++;
            }
            var f = VigelandData.BridgeFigures;
            for (int i = 0; i < f.Length / 2; i++)
            {
                var p = P2(f, i);
                if (!c.Mine(p)) continue;
                float t = math.dot(p - Gate, V), s = math.dot(p - Gate, Axis);
                bool onDeck = s > BridgeS0 && s < BridgeS1 && math.abs(t) < BridgeHalf + 0.5f;
                float y = onDeck ? DeckY(c) + Parapet : c.G(p);
                if (!Solid(c, p, 0.5f)) continue;
                float h = Hash(i, 0xb51u);
                Instance(c, h < 0.55f ? Model.Figure : h < 0.8f ? Model.Pair : Model.Mother, p, y, Yaw(V * -math.sign(t)), 1.1f + 0.15f * Hash(i, 0xb52u));
            }
            var k = VigelandData.Children; float2 cc = 0;
            for (int i = 0; i < k.Length / 2; i++) cc += P2(k, i) / (k.Length / 2);
            for (int i = 0; i < k.Length / 2; i++)
            {
                var p = P2(k, i);
                if (!c.Mine(p) || !Solid(c, p, 0.3f)) continue;
                Instance(c, Model.Child, p, c.G(p) - 0.05f, Yaw(cc - p), 0.9f + 0.2f * Hash(i, 0xc11u));
            }
        }

        // ---- The fountain ------------------------------------------------------------------------------------------------------

        static void FountainForms(Ctx c)
        {
            // Fontenen (designed 1909, water 1947; WP no): the basin as OSM w488565859, the centre group as a plinth, a ring of giants'
            // shoulders and the bowl (est.), the 20 bronze tree groups at their OSM nodes on pedestals.
            var r = VigelandData.FountainRing; int n = r.Length / 2;
            var cen = VigelandData.FountainCentre;
            if (c.Mine(cen) && Solid(c, cen, 3.6f))
            {
                float y = c.G(cen), lo = y;
                for (int i = 0; i < n; i++) lo = math.min(lo, c.G(P2(r, i)));
                for (int i = 0; i < n; i++)
                {
                    float2 a = P2(r, i), b = P2(r, (i + 1) % n), d = math.normalize(b - a);
                    var inward = math.normalize(cen - (a + b) * 0.5f);
                    var mid = (a + b) * 0.5f + inward * 0.55f;
                    c.Forms.Box(c.L(mid, lo - 0.5f), new float3(1.1f, y - lo + 1.25f, math.distance(a, b)), Yaw(d), Granite, 1f);
                }
                var inner = new float2[n];
                for (int i = 0; i < n; i++) inner[i] = cen + (P2(r, i) - cen) * 0.93f;
                c.Forms.Cap(c, inner, y + 0.45f, Water, 1f);
                c.Forms.Lathe(c.L(cen, y), new[] { 3.4f, 3.4f, 3.1f }, new[] { 0f, 0.9f, 0.9f }, 12, Granite, 1f);
                c.Forms.Lathe(c.L(cen, y), new[] { 2.3f, 2.6f, 2.2f, 1.6f }, new[] { 0.9f, 2.0f, 3.2f, 3.7f }, 6, Bronze, 0.6f);   // the six giants, as one mass
                c.Forms.Lathe(c.L(cen, y), new[] { 1.4f, 3.0f, 4.3f, 4.4f, 0.1f }, new[] { 3.7f, 4.0f, 4.6f, 4.9f, 4.9f }, 16, Bronze, 1f);   // the bowl
                c.Collider.Box(c.L(cen, y - 1f), new float3(5f, 6f, 5f), Yaw(Axis));
                c.Piece.Stats.Forms++;
            }
            var gr = VigelandData.FountainGroups;
            for (int i = 0; i < gr.Length / 2; i++)
            {
                var p = P2(gr, i);
                if (!c.Mine(p) || !Solid(c, p, 1.0f)) continue;
                Instance(c, Model.TreeGroup, p, c.G(p), Yaw(p - cen), 0.95f + 0.1f * Hash(i, 0xf01u));
            }
        }

        // ---- The Monolith plateau --------------------------------------------------------------------------------------------------

        public const int Steps = 7;
        public const float StepRise = 0.42f, MonolithH = 17f;

        /// <summary>The plateau's square frame round the Monolith (axis-aligned): the outer and the top half sizes (from OSM r5325527 and r5325526).</summary>
        public static void PlateauFrame(out float2 outer, out float2 top)
        {
            outer = 0; top = 0;
            var o = VigelandData.Plateau1; var t = VigelandData.Plateau2; var m = VigelandData.Monolith;
            for (int i = 0; i < o.Length / 2; i++) { var d = P2(o, i) - m; outer = math.max(outer, math.abs(new float2(math.dot(d, Axis), math.dot(d, V)))); }
            for (int i = 0; i < t.Length / 2; i++) { var d = P2(t, i) - m; top = math.max(top, math.abs(new float2(math.dot(d, Axis), math.dot(d, V)))); }
        }

        /// <summary>The step a point stands on (0 the outer platform … <see cref="Steps"/> − 1 the top) and its top over the Monolith's ground.</summary>
        public static float StepTop(float2 a, out int step)
        {
            PlateauFrame(out var outer, out var top);
            var d = a - VigelandData.Monolith; var q = math.abs(new float2(math.dot(d, Axis), math.dot(d, V)));
            step = 0;
            for (int k = Steps - 1; k >= 0; k--)
            {
                var h = math.lerp(outer, top, k / (float)(Steps - 1));
                if (q.x <= h.x && q.y <= h.y) { step = k; break; }
            }
            return 0.3f + StepRise * step;
        }

        static void PlateauForms(Ctx c)
        {
            // Monolittplatået: square terraces from the outer platform (OSM r5325527) up to the top (r5325526) in seven steps (rise est.),
            // the Monolith on the top: just over 17 m of granite (WP no; OSM height 17), here a column whose bulges stand in for the 121
            // carved figures; the 36 granite groups on the steps at their OSM nodes.
            var m = VigelandData.Monolith;
            PlateauFrame(out var outer, out var top);
            float yaw = Yaw(Axis);
            if (c.Mine(m))
            {
                float g = c.G(m), lo = g;
                foreach (var d in new[] { new float2(-1, -1), new float2(1, -1), new float2(1, 1), new float2(-1, 1) })
                    lo = math.min(lo, c.G(m + Axis * d.x * outer.x + V * d.y * outer.y));
                for (int k = 0; k < Steps; k++)
                {
                    var h = math.lerp(outer, top, k / (float)(Steps - 1));
                    float ytop = g + 0.3f + StepRise * k;
                    c.Forms.Box(c.L(m, lo - 0.6f), new float3(2 * h.y, ytop - lo + 0.6f, 2 * h.x), yaw, k % 2 == 0 ? Granite : GraniteDark, 1f);
                }
                float y0 = g + 0.3f + StepRise * (Steps - 1);
                if (Solid(c, m, 2.4f))
                {
                    c.Forms.Box(c.L(m, y0), new float3(4.4f, 0.9f, 4.4f), yaw, GraniteDark, 1f);
                    // The column: 12 sides, bulging rings (the bodies), a rounded top; total 17 m over the top step.
                    var rs = new List<float>(); var ys = new List<float>();
                    rs.Add(1.75f); ys.Add(0.9f);
                    for (int j = 0; j < 10; j++) { float t = j / 9f; rs.Add(math.lerp(1.7f, 1.25f, t) + (j % 2 == 0 ? 0.16f : -0.06f)); ys.Add(math.lerp(1.6f, MonolithH - 1.4f, t)); }
                    rs.Add(1.05f); ys.Add(MonolithH - 0.6f); rs.Add(0.05f); ys.Add(MonolithH);
                    c.Forms.Lathe(c.L(m, y0), rs.ToArray(), ys.ToArray(), 12, Granite, 0.6f);
                    c.Collider.Box(c.L(m, y0 - 3f), new float3(3.6f, MonolithH + 3f, 3.6f), yaw);
                }
                c.Piece.Stats.Forms++;
            }
            var gr = VigelandData.GraniteGroups;
            for (int i = 0; i < gr.Length / 2; i++)
            {
                var p = P2(gr, i);
                if (!c.Mine(p) || !Solid(c, p, 0.9f)) continue;
                float y = c.G(m) + StepTop(p, out _);
                Instance(c, Hash(i, 0x9a1u) < 0.5f ? Model.GroupA : Model.GroupB, p, y, Yaw(p - m), 0.95f + 0.1f * Hash(i, 0x9a2u));
            }
        }

        // ---- The Wheel of Life ---------------------------------------------------------------------------------------------------

        static void WheelForms(Ctx c)
        {
            // Livshjulet (bronze, modelled 1933–34, set up 1949; WP no) at its OSM node, facing along the axis: a ring of bodies about
            // 3 m across (est.) on a granite pedestal.
            var w = VigelandData.Wheel;
            if (!c.Mine(w) || !Solid(c, w, 1.9f)) return;
            float y = c.G(w), yaw = Yaw(Axis);
            c.Forms.Box(c.L(w, y - 0.5f), new float3(3.6f, 1.6f, 1.8f), yaw, Granite, 1f);
            c.Forms.Torus(c.L(w, y + 1.1f + 1.6f), Axis, 1.5f, 0.38f, 18, 6, Bronze, 0.5f);
            c.Collider.Box(c.L(w, y - 1f), new float3(3.6f, 5f, 1.8f), yaw);
            c.Piece.Stats.Forms++;
        }

        // ---- Trees and paths -----------------------------------------------------------------------------------------------------

        static void Trees(Ctx c)
        {
            // The mapped trees (OSM natural=tree, 2 706 in the park; most of the axis avenues: maple, lime, elm). A trunk standing in a
            // drawn path strip is moved out of it (mapping accuracy), at most MaxNudge, else left out.
            var t = VigelandData.Trees;
            for (int i = 0; i < t.Length / 4; i++)
            {
                var p = new float2(t[4 * i], t[4 * i + 1]);
                if (!c.Mine(p)) continue;
                int kind = (int)t[4 * i + 2]; float circ = t[4 * i + 3];
                const float r = 0.35f;
                float into = IntoPath(p, r, out var away);
                if (into > 0)
                {
                    if (into > MaxNudge) { c.Piece.Stats.TreesDropped++; continue; }
                    var q = p + away * (into + 0.05f);
                    if (IntoPath(q, r, out _) > 0) { c.Piece.Stats.TreesDropped++; continue; }
                    p = q; c.Piece.Stats.TreesNudged++;
                }
                if (!Solid(c, p, r)) continue;
                float h = circ > 0 ? math.clamp(7f + 4.5f * circ, 8f, 20f) : 11f + 5f * Hash(i, 0x7e1u);
                var model = kind == 2 ? Model.Conifer : kind == 1 ? Model.Birch : Model.Broadleaf;
                Instance(c, model, p, c.G(p) - 0.2f, 360f * Hash(i, 0x7e2u), h / 10f);
            }
        }

        static void PathStrips(Ctx c)
        {
            // The park's footways from OSM as strips on the drawn ground (the shader puts each vertex on it): gravel, asphalt or paving.
            foreach (var run in Paths())
            {
                var pts = run.Pts; int n = pts.Length;
                uint col = run.Steps ? GraniteDark : run.Surface == 0 ? 0x8a8070u : run.Surface == 1 ? 0x4a4b4cu : 0x7a7975u;
                int start = -1;
                bool any = false;
                for (int i = 0; i + 1 < n; i++)
                {
                    var mid = (pts[i] + pts[i + 1]) * 0.5f;
                    bool keep = c.Mine(mid);
                    if (keep && c.OnRoad(mid, run.Half)) { keep = false; c.Piece.Stats.PathsOnRoads++; }
                    if (keep && start < 0) start = i;
                    if ((!keep || i + 2 == n) && start >= 0)
                    {
                        int end = keep ? i + 1 : i;
                        if (end > start) { c.Paths.Strip(c, pts, start, end, run.Half, col); any = true; }
                        start = -1;
                    }
                }
                if (any) c.Piece.Stats.PathRuns++;
            }
        }

        // ---- Mesh building -----------------------------------------------------------------------------------------------------

        /// <summary>Positions, normals, colours (alpha: snow), UV0 (root x, root z, root y, kind) and triangles of one Rally/Statues mesh.</summary>
        public sealed class MeshB
        {
            public readonly List<Vector3> Pos = new List<Vector3>();
            public readonly List<Vector3> Nrm = new List<Vector3>();
            public readonly List<Color32> Col = new List<Color32>();
            public readonly List<Vector4> Uv = new List<Vector4>();
            public readonly List<int> Idx = new List<int>();
            public float Top = float.MinValue;
            public float Kind;
            public int Count => Pos.Count;

            static Color32 C(uint rgb, float snow) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, (byte)math.round(math.saturate(snow) * 255));

            public int V(float3 p, float3 n, uint rgb, float snow, float4 uv)
            {
                Pos.Add(p); Nrm.Add(n); Col.Add(C(rgb, snow)); Uv.Add(uv); Top = math.max(Top, p.y);
                return Pos.Count - 1;
            }
            int V(float3 p, float3 n, uint rgb, float snow) => V(p, n, rgb, snow, new float4(0, 0, 0, Kind));

            void Quad(float3 a, float3 b, float3 cc, float3 d, uint rgb, float snow)
            {
                var n = math.normalizesafe(math.cross(b - a, d - a), new float3(0, 1, 0));
                int i = V(a, n, rgb, snow), j = V(b, n, rgb, snow), k = V(cc, n, rgb, snow), l = V(d, n, rgb, snow);
                Idx.Add(i); Idx.Add(j); Idx.Add(k); Idx.Add(i); Idx.Add(k); Idx.Add(l);
            }

            /// <summary>A box standing on <paramref name="foot"/> (its base centre), size (x across, y up, z along <paramref name="yawDeg"/>).</summary>
            public void Box(float3 foot, float3 size, float yawDeg, uint rgb, float snow)
            {
                float a = math.radians(yawDeg);
                float3 f = new float3(math.sin(a), 0, math.cos(a)) * size.z * 0.5f, r = new float3(math.cos(a), 0, -math.sin(a)) * size.x * 0.5f, u = new float3(0, size.y, 0);
                float3 p0 = foot - f - r, p1 = foot - f + r, p2 = foot + f + r, p3 = foot + f - r;
                // Unity is left-handed (x east, z north, y up): a quad a,b,c,d winding clockwise seen from outside.
                Quad(p0, p0 + u, p1 + u, p1, rgb, snow);
                Quad(p1, p1 + u, p2 + u, p2, rgb, snow);
                Quad(p2, p2 + u, p3 + u, p3, rgb, snow);
                Quad(p3, p3 + u, p0 + u, p0, rgb, snow);
                Quad(p0 + u, p3 + u, p2 + u, p1 + u, rgb, snow);
            }

            /// <summary>A pyramid roof from a <paramref name="w"/> × <paramref name="d"/> eave at <paramref name="eave"/> up <paramref name="h"/>.</summary>
            public void Pyramid(float3 eave, float w, float d, float h, float yawDeg, uint rgb, float snow)
            {
                float a = math.radians(yawDeg);
                float3 f = new float3(math.sin(a), 0, math.cos(a)) * d * 0.5f, r = new float3(math.cos(a), 0, -math.sin(a)) * w * 0.5f, apex = eave + new float3(0, h, 0);
                var c = new[] { eave - f - r, eave - f + r, eave + f + r, eave + f - r };
                for (int i = 0; i < 4; i++)
                {
                    float3 p = c[i], q = c[(i + 1) % 4];
                    var n = math.normalizesafe(math.cross(apex - p, q - p), new float3(0, 1, 0));
                    int x = V(p, n, rgb, snow), y = V(apex, n, rgb, snow), z = V(q, n, rgb, snow);
                    Idx.Add(x); Idx.Add(y); Idx.Add(z);
                }
            }

            /// <summary>A surface of revolution round the vertical through <paramref name="foot"/>: radii at heights over it, smooth sides.</summary>
            public void Lathe(float3 foot, float[] rs, float[] ys, int sides, uint rgb, float snow)
            {
                int b0 = Pos.Count;
                for (int j = 0; j < rs.Length; j++)
                {
                    float dr = rs[math.min(j + 1, rs.Length - 1)] - rs[math.max(j - 1, 0)], dy = ys[math.min(j + 1, rs.Length - 1)] - ys[math.max(j - 1, 0)];
                    for (int i = 0; i < sides; i++)
                    {
                        float t = 2 * math.PI * (i + 0.5f) / sides;
                        var dir = new float3(math.cos(t), 0, math.sin(t));
                        var n = math.normalizesafe(dir * math.max(dy, 0.01f) + new float3(0, -dr, 0));
                        V(foot + dir * rs[j] + new float3(0, ys[j], 0), n, rgb, snow);
                    }
                }
                for (int j = 0; j + 1 < rs.Length; j++)
                    for (int i = 0; i < sides; i++)
                    {
                        int a = b0 + j * sides + i, b = b0 + j * sides + (i + 1) % sides, cc = a + sides, d = b + sides;
                        Idx.Add(a); Idx.Add(cc); Idx.Add(b); Idx.Add(b); Idx.Add(cc); Idx.Add(d);
                    }
                // A flat cap on the last ring.
                int top = b0 + (rs.Length - 1) * sides;
                if (rs[rs.Length - 1] > 0.08f)
                    for (int i = 1; i + 1 < sides; i++) { Idx.Add(top); Idx.Add(top + i + 1); Idx.Add(top + i); }
            }

            /// <summary>A ring (torus) about <paramref name="centre"/>, its plane across <paramref name="normal"/> (horizontal).</summary>
            public void Torus(float3 centre, float2 normal, float R, float r, int seg, int sides, uint rgb, float snow)
            {
                var ax = math.normalize(new float3(normal.x, 0, normal.y));
                var e1 = new float3(-ax.z, 0, ax.x); var e2 = new float3(0, 1, 0);
                int b0 = Pos.Count;
                for (int i = 0; i < seg; i++)
                {
                    float u = 2 * math.PI * i / seg;
                    var radial = e1 * math.cos(u) + e2 * math.sin(u);
                    for (int j = 0; j < sides; j++)
                    {
                        float v = 2 * math.PI * j / sides;
                        var n = radial * math.cos(v) + ax * math.sin(v);
                        // Lumps: the bodies in the ring.
                        float rr = r * (1f + 0.25f * math.sin(u * seg * 0.5f));
                        V(centre + radial * R + n * rr, n, rgb, snow);
                    }
                }
                for (int i = 0; i < seg; i++)
                    for (int j = 0; j < sides; j++)
                    {
                        int a = b0 + i * sides + j, b = b0 + ((i + 1) % seg) * sides + j, cc = b0 + i * sides + (j + 1) % sides, d = b0 + ((i + 1) % seg) * sides + (j + 1) % sides;
                        Idx.Add(a); Idx.Add(cc); Idx.Add(b); Idx.Add(cc); Idx.Add(d); Idx.Add(b);
                    }
            }

            /// <summary>A flat polygon (convex, metres from the anchor) at height <paramref name="y"/>.</summary>
            internal void Cap(Ctx c, float2[] ring, float y, uint rgb, float snow)
            {
                int b0 = Pos.Count;
                foreach (var p in ring) V(c.L(p, y), new float3(0, 1, 0), rgb, snow);
                // Fan, wound to face up whichever way the ring runs.
                float area = 0; for (int i = 0; i < ring.Length; i++) { var p = ring[i]; var q = ring[(i + 1) % ring.Length]; area += p.x * q.y - q.x * p.y; }
                for (int i = 1; i + 1 < ring.Length; i++)
                {
                    if (area > 0) { Idx.Add(b0); Idx.Add(b0 + i + 1); Idx.Add(b0 + i); }
                    else { Idx.Add(b0); Idx.Add(b0 + i); Idx.Add(b0 + i + 1); }
                }
            }

            /// <summary>A path strip over points [start, end] (metres from the anchor), each vertex its own root on the drawn ground.</summary>
            internal void Strip(Ctx c, float2[] pts, int start, int end, float half, uint rgb)
            {
                int b0 = Pos.Count;
                for (int i = start; i <= end; i++)
                {
                    float2 d0 = i > start ? math.normalizesafe(pts[i] - pts[i - 1]) : math.normalizesafe(pts[i + 1] - pts[i]);
                    float2 d1 = i < end ? math.normalizesafe(pts[i + 1] - pts[i]) : d0;
                    var t = math.normalizesafe(d0 + d1, d0);
                    var nrm = new float2(-t.y, t.x);
                    float k = 1f / math.max(math.dot(nrm, new float2(-d0.y, d0.x)), 0.5f);   // mitre, capped
                    foreach (float side in new[] { -1f, 1f })
                    {
                        var p = pts[i] + nrm * half * k * side;
                        var l = c.L(p, c.G(p));
                        V(l, new float3(0, 1, 0), rgb, 1f, new float4(l.x, l.z, l.y, 1));
                    }
                }
                for (int i = 0; i < end - start; i++)
                {
                    int a = b0 + 2 * i, b = a + 1, cc = a + 2, d = a + 3;
                    // Facing up either way the run is drawn: pick the winding by the cross product.
                    var e = Pos[cc] - Pos[a]; var s = Pos[b] - Pos[a];
                    if (Vector3.Cross(e, s).y > 0) { Idx.Add(a); Idx.Add(cc); Idx.Add(b); Idx.Add(b); Idx.Add(cc); Idx.Add(d); }
                    else { Idx.Add(a); Idx.Add(b); Idx.Add(cc); Idx.Add(b); Idx.Add(d); Idx.Add(cc); }
                }
            }

            public Mesh ToMesh(string name)
            {
                var m = new Mesh { name = name, indexFormat = Pos.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                m.SetVertices(Pos); m.SetNormals(Nrm); m.SetColors(Col); m.SetUVs(0, Uv); m.SetTriangles(Idx, 0);
                m.RecalculateBounds();
                return m;
            }

            public Mesh ToColliderMesh(string name)
            {
                var m = new Mesh { name = name };
                m.SetVertices(Pos); m.SetTriangles(Idx, 0);
                return m;
            }

            /// <summary>A collider box (positions only).</summary>
            public void Box(float3 foot, float3 size, float yawDeg) => Box(foot, size, yawDeg, 0, 0);
        }

        // ---- The instanced models ----------------------------------------------------------------------------------------------

        static Mesh[] models;

        /// <summary>The shared model meshes (made once, kept for the session: about 1 500 vertices in all).</summary>
        public static Mesh ModelMesh(Model m)
        {
            if (models == null) models = new Mesh[ModelCount];
            if (models[(int)m] == null) { models[(int)m] = BuildModel(m).ToMesh("Vigeland" + m); models[(int)m].UploadMeshData(true); }
            return models[(int)m];
        }

        /// <summary>A model's vertices (built fresh: tests and the stats).</summary>
        public static int ModelVertices(Model m) => BuildModel(m).Count;

        /// <summary>A plain standing body ~1.85 m (facing +z): two legs apart, a torso wide at the shoulders, arms hanging free, a head —
        /// a human silhouette at a glance, no detail (stylised blocks, not a copy of a sculpture).</summary>
        static void Body(MeshB b, float3 at, float scale, float yaw, uint rgb, float snow)
        {
            float a = math.radians(yaw);
            float3 side = new float3(math.cos(a), 0, -math.sin(a)) * scale, up = new float3(0, scale, 0);
            b.Box(at - side * 0.12f, new float3(0.15f, 0.88f, 0.19f) * scale, yaw, rgb, snow);
            b.Box(at + side * 0.12f, new float3(0.15f, 0.88f, 0.19f) * scale, yaw, rgb, snow);
            b.Box(at + up * 0.86f, new float3(0.46f, 0.62f, 0.25f) * scale, yaw, rgb, snow);
            b.Box(at - side * 0.3f + up * 0.78f, new float3(0.1f, 0.68f, 0.13f) * scale, yaw, rgb, snow);
            b.Box(at + side * 0.3f + up * 0.78f, new float3(0.1f, 0.68f, 0.13f) * scale, yaw, rgb, snow);
            b.Box(at + up * 1.5f, new float3(0.21f, 0.27f, 0.23f) * scale, yaw, rgb, snow);
        }

        static MeshB BuildModel(Model m)
        {
            var b = new MeshB();
            switch (m)
            {
                case Model.Figure: Body(b, 0, 1f, 0, Bronze, 0.4f); break;
                case Model.Pair: Body(b, new float3(-0.28f, 0, 0), 1f, 15, Bronze, 0.4f); Body(b, new float3(0.28f, 0, 0.05f), 0.93f, -15, Bronze, 0.4f); break;
                case Model.Mother: Body(b, new float3(-0.15f, 0, 0), 1f, 0, Bronze, 0.4f); Body(b, new float3(0.32f, 0, 0.1f), 0.55f, -30, Bronze, 0.4f); break;
                case Model.Child: Body(b, 0, 0.5f, 0, Bronze, 0.4f); break;
                case Model.GroupA:
                    b.Box(0, new float3(1.6f, 0.5f, 1.6f), 0, Granite, 1f);
                    Body(b, new float3(-0.35f, 0.5f, 0), 1f, 20, Granite, 0.6f); Body(b, new float3(0.35f, 0.5f, 0.1f), 0.95f, -25, Granite, 0.6f);
                    Body(b, new float3(0, 0.5f, -0.4f), 0.6f, 180, Granite, 0.6f);
                    break;
                case Model.GroupB:
                    b.Box(0, new float3(1.6f, 0.5f, 1.6f), 0, Granite, 1f);
                    b.Box(new float3(0, 0.5f, 0), new float3(1.3f, 0.6f, 0.9f), 10, Granite, 1f);   // bodies huddled low
                    Body(b, new float3(0, 1.1f, 0), 0.9f, 0, Granite, 0.6f);
                    break;
                case Model.TreeGroup:
                    b.Box(0, new float3(1.4f, 1.0f, 1.4f), 0, Granite, 1f);
                    b.Lathe(new float3(0, 1f, 0), new[] { 0.3f, 0.22f, 0.2f }, new[] { 0f, 1.3f, 2.0f }, 6, Bronze, 0.3f);
                    b.Lathe(new float3(0, 1f, 0), new[] { 0.2f, 1.1f, 1.2f, 0.7f, 0.05f }, new[] { 1.6f, 2.1f, 2.8f, 3.4f, 3.6f }, 8, Bronze, 0.8f);
                    Body(b, new float3(0.2f, 1.0f, 0.5f), 0.75f, 0, Bronze, 0.4f);
                    break;
                case Model.Broadleaf: Tree(b, 0.24f, 3.0f, new[] { 0.5f, 2.6f, 3.6f, 3.4f, 2.2f, 0.3f }, new[] { 2.6f, 3.6f, 5.6f, 7.6f, 9.2f, 10f }, 0x4a3f33, 0x3d5a2a); break;
                case Model.Birch: Tree(b, 0.15f, 3.5f, new[] { 0.4f, 1.8f, 2.4f, 2.0f, 1.1f, 0.2f }, new[] { 3.2f, 4.2f, 6.0f, 7.8f, 9.3f, 10f }, 0xd8d6cc, 0x5b7a35); break;
                case Model.Conifer:
                    b.Lathe(0, new[] { 0.2f, 0.15f }, new[] { -0.3f, 1.5f }, 6, 0x4a3f33, 0.2f);
                    b.Lathe(0, new[] { 2.6f, 1.9f, 2.1f, 1.3f, 1.4f, 0.05f }, new[] { 1.2f, 3.8f, 4.0f, 6.6f, 6.8f, 10f }, 8, 0x2a3f2a, 0.8f);
                    break;
            }
            return b;
        }

        static void Tree(MeshB b, float trunkR, float trunkH, float[] rs, float[] ys, uint bark, uint leaf)
        {
            b.Lathe(new float3(0, -0.3f, 0), new[] { trunkR * 1.2f, trunkR }, new[] { 0f, trunkH + 0.3f }, 6, bark, 0.2f);
            b.Kind = 2;
            b.Lathe(0, rs, ys, 8, leaf, 0.5f);
            b.Kind = 0;
        }

        // ---- In the scene ------------------------------------------------------------------------------------------------------

        static Material material;

        public static Material Material
        {
            get
            {
                if (material == null)
                {
                    // The material asset (instancing on), not new Material(shader): see BoatLayer (the build strips unused instancing variants).
                    var m = Resources.Load<Material>("Statues/Statues");
                    if (m != null && m.shader.isSupported) material = new Material(m) { name = "Statues" };
                }
                return material;
            }
        }

        /// <summary>The forms (MeshRenderer under a LODGroup that culls them when tiny) and the near draws (<see cref="View"/>).</summary>
        public static void CreateObject(StaveChurchPiece p, Transform parent)
        {
            var mat = Material;
            if (mat == null) return;
            var root = new GameObject("Landmark " + p.Name) { layer = parent.gameObject.layer, isStatic = true };
            root.transform.SetParent(parent, false);
            if (p.Lods[0] != null)
            {
                var go = new GameObject("Forms") { layer = root.layer, isStatic = true };
                go.transform.SetParent(root.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = p.Lods[0];
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat; mr.shadowCastingMode = ShadowCastingMode.On; mr.receiveShadows = true;
                p.Lods[0].UploadMeshData(true);
                var lg = root.AddComponent<LODGroup>();
                lg.SetLODs(new[] { new LOD(0.004f, new Renderer[] { mr }) });
                lg.RecalculateBounds();
            }
            if (p.Lods[1] != null) p.Lods[1].UploadMeshData(true);
            var v = root.AddComponent<View>();
            v.Init(p);
        }

        /// <summary>Draws a tile part's paths and instances within <see cref="DrawRadius"/> of the camera, each frame.</summary>
        public sealed class View : MonoBehaviour
        {
            StaveChurchPiece piece;
            Matrix4x4[][] local, world;
            Matrix4x4[] scratch = new Matrix4x4[64];
            Matrix4x4 lastL2W;
            bool first = true;
            Camera cam;
            /// <summary>Instances drawn in the last frame (survey, tests).</summary>
            public int DrawnLast { get; private set; }

            public void Init(StaveChurchPiece p)
            {
                piece = p;
                local = new Matrix4x4[ModelCount][]; world = new Matrix4x4[ModelCount][];
                for (int i = 0; i < ModelCount; i++) { local[i] = p.Park.Instances[i].ToArray(); world[i] = new Matrix4x4[local[i].Length]; }
            }

            void LateUpdate()
            {
                if (piece == null || Material == null) return;
                if (cam == null || !cam.isActiveAndEnabled) cam = Camera.main;
                if (cam == null) return;
                var l2w = transform.localToWorldMatrix;
                if (first || l2w != lastL2W)
                {
                    for (int i = 0; i < ModelCount; i++) for (int k = 0; k < local[i].Length; k++) world[i][k] = l2w * local[i][k];
                    lastL2W = l2w; first = false;
                }
                Vector3 cp = cam.transform.position;
                float r2 = DrawRadius * DrawRadius;
                var rp = new RenderParams(Material)
                {
                    shadowCastingMode = ShadowCastingMode.On, receiveShadows = true,
                    worldBounds = new Bounds(cp, Vector3.one * (DrawRadius * 2 + 100)),
                    lightProbeUsage = LightProbeUsage.Off, reflectionProbeUsage = ReflectionProbeUsage.Off,
                };
                var paths = piece.Lods[1];
                if (paths != null)
                {
                    var b = paths.bounds; b.center = l2w.MultiplyPoint3x4(b.center);
                    if (b.SqrDistance(cp) < r2) Graphics.RenderMesh(rp, paths, 0, l2w);
                }
                int drawn = 0;
                for (int i = 0; i < ModelCount; i++)
                {
                    var w = world[i]; int n = 0;
                    if (scratch.Length < w.Length) scratch = new Matrix4x4[math.ceilpow2(w.Length)];
                    for (int k = 0; k < w.Length; k++)
                    {
                        float dx = w[k].m03 - cp.x, dz = w[k].m23 - cp.z;
                        if (dx * dx + dz * dz < r2) scratch[n++] = w[k];
                    }
                    if (n == 0) continue;
                    drawn += n;
                    Graphics.RenderMeshInstanced(rp, ModelMesh((Model)i), 0, scratch, n);
                }
                DrawnLast = drawn;
            }
        }
    }
}
