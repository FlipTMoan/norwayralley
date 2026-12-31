using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.World
{
    public static partial class Buildings
    {
        /// <summary>LOD screen heights of a landmark: big buildings, so the silhouette stays out to a few kilometres.</summary>
        public static readonly float[] LandmarkLodHeights = { 0.06f, 0.015f, 0.0008f };

        /// <summary>
        /// The three LOD meshes of a landmark (plan_20261214_landmarks §4) in tile-local metres: its parts (OSM building:part shapes and
        /// hand-made blocks), walls and bespoke shape, in the house vertex layout so they share Rally/House. <paramref name="anchor"/> is
        /// the record's anchor in tile-local metres, <paramref name="ground"/> samples the natural ground (tile-local metres), and
        /// <paramref name="footprint"/> the OSM outline the game has (relative to the anchor; null for a point record).
        /// </summary>
        public static StaveChurchPiece LandmarkMeshes(LandmarkSpec spec, float2 anchor, Func<float2, float> ground, IReadOnlyList<float2> footprint)
        {
            var piece = new StaveChurchPiece { Id = spec.Id, Name = spec.Name, FromTable = true };
            for (int lod = 0; lod < 3; lod++)
            {
                var c = new LmCtx(spec, anchor, ground, footprint, lod);
                c.Emit();
                piece.Lods[lod] = ToMesh(c.B, out piece.Faces[lod]);
                piece.Lods[lod].name = "Landmark" + lod;
                piece.Triangles[lod] = c.B.Idx.Count / 3;
                piece.Top = math.max(piece.Top, c.Top);
            }
            return piece;
        }

        /// <summary>The landmark's LODGroup under the tile's buildings object (same material and layer).</summary>
        static void CreateLandmarkObject(StaveChurchPiece p, Material material, Transform parent)
        {
            if (p.Park != null) { VigelandPark.CreateObject(p, parent); return; }   // Rally/Statues, its own near draws
            if (p.Arch != null) { Torghatten.CreateObject(p, parent); return; }      // Rally/Rock, drawn within its range
            var root = new GameObject("Landmark " + p.Name) { layer = parent.gameObject.layer, isStatic = true };
            root.transform.SetParent(parent, false);
            var lods = new LOD[p.Lods.Length];
            for (int i = 0; i < p.Lods.Length; i++)
            {
                var go = new GameObject("LOD" + i) { layer = root.layer, isStatic = true };
                go.transform.SetParent(root.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = p.Lods[i];
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = (p.Faces[i] ?? p.Faces[0]).With(material); mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On; mr.receiveShadows = true;
                p.Lods[i].UploadMeshData(true);
                lods[i] = new LOD(LandmarkLodHeights[i], new Renderer[] { mr });
            }
            var lg = root.AddComponent<LODGroup>();
            lg.SetLODs(lods);
            lg.RecalculateBounds();
        }

        /// <summary>A landmark's walls (ramparts) as a collider mesh: the LOD1 wall faces, tile-local.</summary>
        public static Mesh LandmarkWallCollider(LandmarkSpec spec, float2 anchor, Func<float2, float> ground)
        {
            if (!LandmarkWallFaces(spec, anchor, ground, out var pos, out var tris)) return null;
            var m = new Mesh { name = "LandmarkWallCollider", indexFormat = pos.Length > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
            m.SetVertices(pos); m.SetTriangles(tris, 0);
            return m;
        }

        /// <summary>The walls of a point record's solid parts (<see cref="LandmarkPart.Solid"/>) and ruined walls, on their ground; false when it has none.</summary>
        public static bool PartsFaces(LandmarkSpec spec, float2 anchor, Func<float2, float> ground, out List<Vector3> pos, out List<int> tris)
        {
            pos = new List<Vector3>(); tris = new List<int>();
            var solid = new List<LandmarkPart>(spec.Parts); foreach (var r in spec.Ruins) solid.Add(RuinBox(r));
            float Up(float2[] ring) { if (spec.Asl) return 0; if (spec.OneBase) return ground(anchor); float2 c = 0; foreach (var q in ring) c += q / ring.Length; return ground(anchor + c); }
            foreach (var p in solid)
            {
                if (!p.Solid) continue;
                var r = p.Ring; float up = Up(r); float area = 0; for (int i = 0; i < r.Length; i++) { var q = r[(i + 1) % r.Length]; area += r[i].x * q.y - q.x * r[i].y; }
                for (int i = 0; i < r.Length; i++)
                {
                    float2 a = anchor + r[i], b = anchor + r[(i + 1) % r.Length]; if (area < 0) (a, b) = (b, a);   // seen from outside
                    int k = pos.Count;
                    pos.Add(new Vector3(a.x, up + p.MinH, a.y)); pos.Add(new Vector3(b.x, up + p.MinH, b.y)); pos.Add(new Vector3(b.x, up + p.H, b.y)); pos.Add(new Vector3(a.x, up + p.H, a.y));
                    foreach (int t in new[] { 0, 2, 1, 0, 3, 2 }) tris.Add(k + t);
                }
            }
            return tris.Count > 0;
        }

        /// <summary>The faces <see cref="LandmarkWallCollider"/> is made of; false when the landmark has no wall.</summary>
        public static bool LandmarkWallFaces(LandmarkSpec spec, float2 anchor, Func<float2, float> ground, out Vector3[] pos, out int[] tris)
        {
            pos = null; tris = null;
            if (spec.Walls.Length == 0) return false;
            var c = new LmCtx(spec, anchor, ground, null, 1) { Solid = true };
            c.EmitWalls();
            if (c.B.Idx.Count == 0) return false;
            pos = new Vector3[c.B.Verts.Count];
            for (int i = 0; i < pos.Length; i++) pos[i] = c.B.Verts[i].Pos;
            tris = c.B.Idx.ToArray();
            return true;
        }

        /// <summary>
        /// A landmark replacing an OSM building (<see cref="Landmarks.For"/>): its LOD meshes, a wall collider round the footprint (4 m, as
        /// the stave churches), and the box, ring, style and pad every house gets (no pad where <see cref="LandmarkSpec.NoPad"/>).
        /// </summary>
        static void AddLandmark(BuildingSet set, LandmarkSpec spec, Rally.Geo.Building poly, List<float2> ring, Rally.Core.Utm33 origin, Func<Rally.Core.Utm33, float> groundUtm, Func<Rally.Core.Utm33, float> slope, HouseRegion region)
        {
            float2 anchor = (float2)(spec.Anchor - new double2(origin.E, origin.N));
            float G(float2 p) => groundUtm(origin + (double2)p);
            var rel = new float2[ring.Count];
            for (int i = 0; i < ring.Count; i++) rel[i] = ring[i] - anchor;
            var piece = LandmarkMeshes(spec, anchor, G, rel);
            piece.Name = spec.Name;
            set.Landmarks.Add(piece);
            var c = Geometry2D.Centroid(ring);
            float h = G(c);
            float sink = 0.5f;
            foreach (var p in ring) sink = math.max(sink, h - G(p) + 0.5f);
            if (!spec.NoCollider) set.ColliderMeshes.Add(StaveChurchCollider(ring, h, sink, 4f));
            StaveChurches.Frame(ring, out var fc, out var axis, out var length, out var width);
            var cUtm = origin + (double2)fc;
            set.Boxes.Add(new FootprintBox { Centre = new double2(cUtm.E, cUtm.N), Yaw = math.atan2(axis.x, axis.y), HalfLength = length / 2, HalfWidth = width / 2, Height = piece.Top - h });
            set.Plinths.Add(float.NaN); set.Floors.Add(float.NaN);
            var rr = new float2[ring.Count];
            for (int i = 0; i < ring.Count; i++) rr[i] = ring[i] - fc;
            set.Rings.Add(rr);
            set.Styles.Add(HouseStyles.For(poly.Id, poly.Tags, HouseKind.Church, region, length, length * width));
            // The pad follows the footprint: a round one as wide as the building is long levelled the ground 40 m out beside it (Akershus: over its ramparts and the cliff, 2026-12-27).
            AddPads(set, spec, anchor, G);
            if (!spec.NoPad)
            {
                float2 to = axis * math.max(length / 2 - width / 4, 0);
                set.Pads.Add(new CarveSegment { A = fc - to, B = fc + to, Ha = h, Hb = h, HalfWidth = width / 2 + 1f, Shoulder = 6f });
            }
            set.Count++;
        }

        /// <summary>
        /// Ramparts are open where a car road goes through them (Akershus, 59.90666, 10.73787: the gate road ran into an unbroken wall, 2026-12-24): a wall whose centre line crosses a road's
        /// carriageway on the ground, or a road tube that comes out of the ground there, leaves out the stretch that would stand on it (<see cref="GateClearM"/> free on either side). A road
        /// along its foot opens nothing. A measured wall (<see cref="LandmarkWall.Crown"/>) is open wherever any of its thickness would stand on a carriageway.
        /// </summary>
        public static LandmarkWall[] OpenAtRoads(LandmarkWall[] walls, double2 anchor, Func<Rally.Core.Utm33, float> ground, IRoadQuery roads)
        {
            if (roads == null || walls.Length == 0) return walls;
            var cars = roads as IDrivableRoads; var open = new List<LandmarkWall>();
            // How far inside the road's free width a point is (m; negative: outside), and whether it is on the carriageway itself.
            // crown: the top of a measured wall there (NaN: a bank): a bridge that comes in under it needs its gate too, a bridge over it does not.
            float On(float2 q, float crown, out bool lane)
            {
                var p = new Rally.Core.Utm33(anchor.x + q.x, anchor.y + q.y); float best = -99f; lane = false;
                if (roads.Nearest(p, 12, RoadLayer.Ground, out var g) && (!g.Bridge || g.RoadY < crown) && !g.Tunnel && (cars == null || cars.CarWay(g.Id))) { best = g.Half + GateClearM - (float)g.Distance; lane = g.Distance < g.Half; }
                if (roads.TunnelSegmentCount > 0 && roads.Nearest(p, 12, RoadLayer.Tunnel, out var t) && (cars == null || cars.CarWay(t.Id)) && t.RoadY + Rally.Core.RoadConstants.TunnelCrown(t.Half, t.Tube) > ground(p) - 1f)
                {
                    best = math.max(best, t.TubeHalf + Rally.Core.RoadConstants.TunnelWallThick - (float)t.Distance); lane |= t.Distance < t.Half;
                }
                return best;
            }
            foreach (var w in walls)
            {
                if (w.Line == null || w.Line.Length < 2) { open.Add(w); continue; }
                // Along the line every half metre: free of the road over the whole foot, and crossing it.
                var at = new List<float2>(); var along = new List<float>(); var shut = new List<bool>(); var gate = new List<bool>();
                for (int i = 0; i + 1 < w.Line.Length; i++)
                {
                    float2 a = w.Line[i], b = w.Line[i + 1], n = math.normalizesafe(b - a), n2 = i + 2 < w.Line.Length ? math.normalizesafe(w.Line[i + 2] - b) : n; n = new float2(n.y, -n.x); n2 = new float2(n2.y, -n2.x); int k = math.max(1, (int)math.ceil(math.distance(a, b) / 0.5f));
                    for (int j = i == 0 ? 0 : 1; j <= k; j++)
                    {
                        var p = math.lerp(a, b, j / (float)k); float up = w.Crown != null ? math.lerp(w.Crown[i], w.Crown[i + 1], j / (float)k) : float.NaN, on = On(p, up, out bool lane);
                        // A sloped bank reaches Base / 2 to both sides. A measured wall goes from its leaning foot outside to the back of its crown: no part of that body on a carriageway. At a corner across both its walls.
                        float front = w.Base * 0.5f, back = front;
                        if (w.Crown != null) { front = WallLean * (up - math.lerp(w.Foot[i], w.Foot[i + 1], j / (float)k)); back = w.Top; }
                        int m = w.Crown != null ? (int)math.ceil((front + back) / 0.5f) : 1;
                        bool near = on > -math.max(front, back) - 4f;   // else no road reaches any of it (4 m: a wider road may be the nearest there)
                        for (int q = 0; near && q < (j == k ? 2 * m + 2 : m + 1); q++)
                        {
                            on = math.max(on, On(p + (q > m ? n2 : n) * math.lerp(front, -back, q % (m + 1) / (float)m), up, out bool body));
                            lane |= w.Crown != null && (body || on > GateClearM - 0.25f);
                        }
                        at.Add(p); along.Add(i + j / (float)k); gate.Add(lane); shut.Add(on <= 0f);
                    }
                }
                if (!gate.Contains(true)) { open.Add(w); continue; }
                var cut = new bool[at.Count];
                for (int i = 0; i < cut.Length; i++)
                {
                    if (!gate[i]) continue;
                    for (int j = i; j >= 0 && !(shut[j] && j != i); j--) cut[j] = true;
                    for (int j = i; j < cut.Length && !(shut[j] && j != i); j++) cut[j] = true;
                }
                for (int i = 0; i < cut.Length; i++)
                {
                    if (cut[i]) continue;
                    var line = new List<float2>(); var pos = new List<float>(); int from = i; while (i < cut.Length && !cut[i]) i++;
                    for (int j = from; j < i; j++) if (j == from || j == i - 1 || math.lengthsq(math.normalizesafe(at[j] - at[j - 1]) - math.normalizesafe(at[j + 1] - at[j])) > 1e-6f) { line.Add(at[j]); pos.Add(along[j]); }   // its corners
                    if (i - from > 3) open.Add(new LandmarkWall { Line = line.ToArray(), Height = w.Height, Base = w.Base, Top = w.Top, Foot = At(w.Foot, pos), Crown = At(w.Crown, pos) });
                }
            }
            // A measured wall's heights at places along it (whole numbers: its own points).
            static float[] At(float[] y, List<float> pos)
            {
                if (y == null) return null;
                var r = new float[pos.Count];
                for (int i = 0; i < r.Length; i++) { int k = math.min((int)pos[i], y.Length - 2); r[i] = math.lerp(y[k], y[k + 1], pos[i] - k); }
                return r;
            }
            return open.ToArray();
        }

        /// <summary>A measured rampart's face leans out this much per metre of its height.</summary>
        const float WallLean = 0.1f;

        /// <summary>Free width beside a carriageway in a rampart's gate (m).</summary>
        public const float GateClearM = 0.75f;

        /// <summary>A point or wall record (<see cref="Landmarks.PointsIn"/>) on its tile: the meshes and, for walls, their collider.</summary>
        static void AddPointLandmark(BuildingSet set, LandmarkSpec spec, Rally.Core.Utm33 origin, Func<Rally.Core.Utm33, float> groundUtm, IRoadQuery roads = null)
        {
            if (spec.Shape == LandmarkShape.Park)
            {
                var park = VigelandPark.Build(set, spec, origin, groundUtm, roads, TileScheduler.CoarseSize);
                if (park != null) set.Landmarks.Add(park);
                return;
            }
            if (spec.Shape == LandmarkShape.Arch) { set.Landmarks.Add(Torghatten.Build(spec, origin, groundUtm)); return; }   // the rock round the hole, no collider
            if (spec.Walls.Length > 0) spec = spec.With(OpenAtRoads(HoldsGround(spec.Walls, spec.Anchor, groundUtm), spec.Anchor, groundUtm, roads));
            float2 anchor = (float2)(spec.Anchor - new double2(origin.E, origin.N));
            float G(float2 p) => groundUtm(origin + (double2)p);
            var piece = LandmarkMeshes(spec, anchor, G, null);
            set.Landmarks.Add(piece);
            AddPads(set, spec, anchor, G);
            if (spec.Level.x > 0) set.Pads.Add(new CarveSegment { A = anchor, B = anchor, Ha = spec.Level.y, Hb = spec.Level.y, HalfWidth = spec.Level.x, Shoulder = 5f });
            var wc = LandmarkWallCollider(spec, anchor, G);
            if (wc != null) set.ColliderMeshes.Add(wc);
            else if (PartsFaces(spec, anchor, G, out var solid, out var tris))
            {
                var m = new Mesh { name = "LandmarkPartsCollider" };
                m.SetVertices(solid); m.SetTriangles(tris, 0);
                set.ColliderMeshes.Add(m);
            }
            else if (!spec.NoCollider && (spec.Shape != LandmarkShape.None || spec.Parts.Length > 0))
            {
                var sq = new List<float2>(8);
                for (int i = 0; i < 8; i++) { float a = 2 * math.PI * i / 8; sq.Add(anchor + 3f * new float2(math.cos(a), math.sin(a))); }
                set.ColliderMeshes.Add(StaveChurchCollider(sq, G(anchor), 1f, 3f));
            }
        }

        /// <summary>One LOD of one landmark. Local frame: x east, z north (metres from the anchor), y up (world metres).</summary>
        sealed partial class LmCtx
        {
            public readonly Builder B = new Builder();
            public float Top;
            readonly LandmarkSpec s;
            readonly float2 a;
            readonly Func<float2, float> ground;
            readonly IReadOnlyList<float2> fp;
            readonly int lod;
            readonly List<float3> face = new List<float3>(64);
            readonly List<float2> fuv = new List<float2>(64), s2 = new List<float2>(64);
            readonly List<int> tris = new List<int>(128);
            readonly uint trim;

            public LmCtx(LandmarkSpec spec, float2 anchor, Func<float2, float> ground, IReadOnlyList<float2> footprint, int lod)
            {
                s = spec; a = anchor; this.ground = ground; fp = footprint; this.lod = lod; trim = spec.Trim;
            }

            float Gl(float2 local) => ground(a + local);
            /// <summary>The ground at the anchor (<see cref="LandmarkSpec.OneBase"/>).</summary>
            float BaseG() => Gl(float2.zero);
            float3 P(float2 local, float y) { Top = math.max(Top, y); return new float3(a.x + local.x, y, a.y + local.y); }

            float WallCode(byte mat) => 4 * (int)s.Cladding + 16384 + 262144 * mat;
            float RoofCode(byte mat, bool flat) => (flat ? 2 : 1) + 128 * s.Cover + 16384 + 262144 * mat;

            void Face(List<float3> pts, List<float2> uv, float3 n, uint rgb)
            {
                B.Face(pts, uv, n, Hex(rgb), s2, tris);
            }

            void Quad(float3 p0, float3 p1, float3 p2, float3 p3, float2 u0, float2 u1, float2 u2, float2 u3, float3 n, uint rgb)
            {
                face.Clear(); fuv.Clear();
                face.Add(p0); face.Add(p1); face.Add(p2); face.Add(p3);
                fuv.Add(u0); fuv.Add(u1); fuv.Add(u2); fuv.Add(u3);
                Face(face, fuv, n, rgb);
            }

            void Tri(float3 p0, float3 p1, float3 p2, float2 u0, float2 u1, float2 u2, float3 n, uint rgb)
            {
                face.Clear(); fuv.Clear();
                face.Add(p0); face.Add(p1); face.Add(p2);
                fuv.Add(u0); fuv.Add(u1); fuv.Add(u2);
                Face(face, fuv, n, rgb);
            }

            /// <summary>A wall from local a0 to a1, bottom y0, tops t0/t1 (world), outward normal; v measured from <paramref name="gBase"/>.</summary>
            void Wall(float2 a0, float2 a1, float y0, float t0, float t1, float gBase, float eave, float rise, byte mat, uint rgb, bool windows)
            {
                float len = math.distance(a0, a1);
                if (len < 0.05f || math.max(t0, t1) <= y0 + 0.01f) return;
                var d = (a1 - a0) / len;
                var n = new float3(d.y, 0, -d.x);   // the ring is counter-clockwise: the right of each edge is outside
                if (arcade)
                {
                    B.P1 = new float4(WallCode(0) + 32 * 3, trim, t0 - y0, 0); B.P2 = new half4((half)3f, (half)0f, (half)len, (half)(-1f));
                    Quad(P(a0, y0), P(a1, y0), P(a1, t1), P(a0, t0), 0, new float2(len, 0), new float2(len, t1 - y0), new float2(0, t0 - y0), n, rgb);
                    return;
                }
                if (stoneTo > 0) { OldWall(a0, a1, y0, t0, t1, n, len, rgb); return; }
                B.P1 = new float4(WallCode(mat), trim, eave, rise);
                B.P2 = new half4((half)s.Storey, (half)(windows ? s.Windows : 0f), (half)len, (half)(-1f));
                Quad(P(a0, y0), P(a1, y0), P(a1, t1), P(a0, t0), new float2(0, y0 - gBase), new float2(len, y0 - gBase), new float2(len, t1 - gBase), new float2(0, t0 - gBase), n, rgb);
            }

            void RoofFace(List<float3> pts, uint rgb, byte mat, bool flat)
            {
                // UV: metres in the plane (flat), or along the first edge and up the slope.
                var n = math.normalizesafe(math.cross(pts[1] - pts[0], pts[2] - pts[0]), new float3(0, 1, 0));
                if (n.y < 0) n = -n;
                var e = math.normalizesafe(pts[1] - pts[0]);
                var up = math.normalizesafe(math.cross(n, e));
                fuv.Clear();
                foreach (var p in pts) fuv.Add(new float2(math.dot(p - pts[0], e), math.abs(math.dot(p - pts[0], up))));
                B.P1 = new float4(RoofCode(mat, flat), trim, 0, 0);
                B.P2 = new half4((half)0f, (half)0f, (half)math.distance(pts[0], pts[1]), (half)0f);
                Face(pts, fuv, n, rgb);
            }

            public void Emit()
            {
                foreach (var p in s.Parts) if (lod <= p.MaxLod) Part(p);
                foreach (var p in BespokeParts()) if (lod <= p.MaxLod) Part(p);
                foreach (var t in s.Turns) if (lod <= t.MaxLod) Turned(t);
                if (lod < 2) foreach (var o in s.Openings) Opening(o);
                foreach (var r in s.Ruins) Ruin(r);
                foreach (var w in s.Sweeps) Sweep(w);
                foreach (var w in s.Gates) Gate(w);
                foreach (var b in s.Bodies) if (lod <= b.MaxLod) Body(b);
                if (lod < 2) foreach (var v in s.Paving) Paved(v);
                EmitWalls();
                switch (s.Shape)
                {
                    case LandmarkShape.Globe: Globe(); break;
                    case LandmarkShape.Deck: Deck(); break;
                    case LandmarkShape.Hull: Hull(); break;
                    case LandmarkShape.Twist: Twist(); break;
                    case LandmarkShape.Inrun: Inrun(); break;
                }
            }

            // ---- Parts ------------------------------------------------------------------------------------------------------------

            static float2 Centroid(float2[] r)
            {
                float2 c = 0; foreach (var p in r) c += p; return c / r.Length;
            }

            void Part(LandmarkPart p)
            {
                var r = p.Ring;
                if (r == null || r.Length < 3) return;
                // Counter-clockwise (x east, z north) like the house rings.
                float area2 = 0;
                for (int i = 0; i < r.Length; i++) { var q0 = r[i]; var q1 = r[(i + 1) % r.Length]; area2 += q0.x * q1.y - q1.x * q0.y; }
                if (area2 < 0) { r = (float2[])r.Clone(); Array.Reverse(r); }
                var c = Centroid(r);
                float g = s.Asl ? 0 : s.OneBase ? BaseG() : Gl(c);
                float y0;
                if (s.Asl)
                {
                    y0 = p.MinH;
                    if (p.StoneTo > 0 || s.Deep && p.MinH < Gl(c)) foreach (var q in r) y0 = math.min(y0, Foot(q, 0.5f));   // stands on the ground: never a gap under it, however coarse the ground drawn there is
                }
                else if (p.MinH > 0.3f) y0 = g + p.MinH;
                else { y0 = g; foreach (var q in r) y0 = math.min(y0, Foot(q, p.StoneTo > 0 ? 3f : 0.5f)); if (!s.Deep) y0 = math.min(y0, g - (p.StoneTo > 0 ? 3f : 0.5f)); }
                float yTop = g + p.H, rh = p.Roof == LandmarkRoof.Flat ? 0 : math.clamp(p.RoofH, 0, p.H - p.MinH), yE = yTop - rh;
                int n = r.Length;
                bool four = n == 4;
                stoneTo = p.StoneTo > 0 ? g + p.StoneTo : 0; arcade = p.Arcade;
                // Skillion: per-vertex tops on one plane sloping down towards DirDeg.
                if (p.Roof == LandmarkRoof.Skillion && rh > 0.05f)
                {
                    float2 d;
                    if (p.DirDeg >= 0) d = new float2(math.sin(math.radians(p.DirDeg)), math.cos(math.radians(p.DirDeg)));
                    else { LongEdge(r, out var u); d = new float2(-u.y, u.x); }
                    float lo = float.MaxValue, hi = float.MinValue;
                    foreach (var q in r) { float t = math.dot(q, d); lo = math.min(lo, t); hi = math.max(hi, t); }
                    var tops = new float[n];
                    for (int i = 0; i < n; i++) tops[i] = yTop - rh * (math.dot(r[i], d) - lo) / math.max(hi - lo, 0.1f);
                    for (int i = 0; i < n; i++) Wall(r[i], r[(i + 1) % n], y0, tops[i], tops[(i + 1) % n], g, yE - g, 0, p.Mat, p.Wall, false);
                    face.Clear();
                    for (int i = 0; i < n; i++) face.Add(P(r[i], tops[i]));
                    RoofFace(face, p.RoofRgb, 0, false);
                    return;
                }
                bool win = s.Windows > 0 && p.Mat == 0 && p.H - p.MinH < 40 && p.MinH < 1;
                if (p.Roof == LandmarkRoof.Gable && four)
                {
                    // Ridge along the long side (or across it): the two short edges are the gable ends.
                    float l0 = math.distance(r[0], r[1]), l1 = math.distance(r[1], r[2]);
                    int k = (l0 >= l1) != p.Across ? 1 : 0;   // gable ends: edges k and k + 2
                    var m0 = (r[k] + r[(k + 1) % 4]) * 0.5f; var m1 = (r[(k + 2) % 4] + r[(k + 3) % 4]) * 0.5f;
                    for (int i = 0; i < 4; i++)
                    {
                        bool gable = i % 2 == k;
                        bool steps = gable && (p.Steps & (math.csum((i == k ? m0 : m1) - (i == k ? m1 : m0)) < 0 ? 1 : 2)) != 0;
                        stoneTo = p.StoneTo <= 0 ? 0 : steps ? math.min(g + p.StoneTo, yE - 8) : g + p.StoneTo;   // a stepped gable is brick from well under the eaves
                        Wall(r[i], r[(i + 1) % 4], y0, yE, yE, g, yE - g, 0, p.Mat, p.Wall, win && !gable);
                        if (steps && rh > 0.05f && lod < 2) SteppedGable(r[i], r[(i + 1) % 4], yE, yTop, p.Wall);
                        else if (gable && rh > 0.05f)
                        {
                            float len = math.distance(r[i], r[(i + 1) % 4]);
                            var mid = (r[i] + r[(i + 1) % 4]) * 0.5f;
                            var dd = (r[(i + 1) % 4] - r[i]) / math.max(len, 1e-3f);
                            B.P1 = new float4(WallCode(p.Mat), trim, yE - g, rh);
                            B.P2 = new half4((half)s.Storey, (half)0f, (half)len, (half)(-1f));
                            Tri(P(r[i], yE), P(r[(i + 1) % 4], yE), P(mid, yTop), new float2(0, yE - g), new float2(len, yE - g), new float2(len * 0.5f, yTop - g), new float3(dd.y, 0, -dd.x), p.Wall);
                        }
                    }
                    if (rh > 0.05f)
                    {
                        // Two slopes: each long edge up to the ridge.
                        int e1 = (k + 1) % 4, e2 = (k + 3) % 4;
                        RoofQuad(r[e1], r[(e1 + 1) % 4], yE, yTop, (m0 + m1) * 0.5f, m0, m1, p);
                        RoofQuad(r[e2], r[(e2 + 1) % 4], yE, yTop, (m0 + m1) * 0.5f, m0, m1, p);
                    }
                    else FlatCap(r, yE, p);
                    return;
                }
                for (int i = 0; i < n; i++) Wall(r[i], r[(i + 1) % n], y0, yE, yE, g, yE - g, 0, p.Mat, p.Wall, win);
                switch (p.Roof)
                {
                    case LandmarkRoof.Flat: FlatCap(r, yE, p); break;
                    case LandmarkRoof.Pyramid:
                        for (int i = 0; i < n; i++) { face.Clear(); face.Add(P(r[i], yE)); face.Add(P(r[(i + 1) % n], yE)); face.Add(P(c, yTop)); RoofFace(face, p.RoofRgb, 0, false); }
                        break;
                    case LandmarkRoof.Dome: case LandmarkRoof.Onion: Lathe(r, c, yE, rh, p); break;
                    default:
                        if (p.Roof == LandmarkRoof.Hipped && four) Hipped(r, yE, yTop, p);
                        else Inset(r, c, yE, yTop, p);   // a hipped (or gabled) roof on any outline: slopes up to a smaller copy, flat on top
                        break;
                }
            }

            void RoofQuad(float2 e0, float2 e1, float yE, float yTop, float2 mid, float2 m0, float2 m1, LandmarkPart p)
            {
                // The ridge end nearer each eave corner.
                float2 r0 = math.distancesq(e0, m0) < math.distancesq(e0, m1) ? m0 : m1, r1 = math.distancesq(e1, m0) < math.distancesq(e1, m1) ? m0 : m1;
                face.Clear(); face.Add(P(e0, yE)); face.Add(P(e1, yE)); face.Add(P(r1, yTop)); face.Add(P(r0, yTop));
                RoofFace(face, p.RoofRgb, p.Mat == 1 && p.RoofRgb == p.Wall ? (byte)1 : (byte)0, false);
            }

            void Hipped(float2[] r, float yE, float yTop, LandmarkPart p)
            {
                float l0 = math.distance(r[0], r[1]), l1 = math.distance(r[1], r[2]);
                int k = l0 >= l1 ? 1 : 0;   // short edges k and k + 2
                var m0 = (r[k] + r[(k + 1) % 4]) * 0.5f; var m1 = (r[(k + 2) % 4] + r[(k + 3) % 4]) * 0.5f;
                float half = math.min(l0, l1) * 0.5f, L = math.distance(m0, m1);
                var dir = (m1 - m0) / math.max(L, 1e-3f);
                float ins = math.min(half, L * 0.45f);
                var q0 = m0 + dir * ins; var q1 = m1 - dir * ins;
                for (int i = 0; i < 4; i++)
                {
                    var e0 = r[i]; var e1 = r[(i + 1) % 4];
                    var t0 = math.distancesq(e0, q0) < math.distancesq(e0, q1) ? q0 : q1; var t1 = math.distancesq(e1, q0) < math.distancesq(e1, q1) ? q0 : q1;
                    face.Clear(); face.Add(P(e0, yE)); face.Add(P(e1, yE));
                    if (math.all(t0 == t1)) face.Add(P(t0, yTop)); else { face.Add(P(t1, yTop)); face.Add(P(t0, yTop)); }
                    RoofFace(face, p.RoofRgb, 0, false);
                }
            }

            void Inset(float2[] r, float2 c, float yE, float yTop, LandmarkPart p)
            {
                const float k = 0.35f;
                int n = r.Length;
                for (int i = 0; i < n; i++)
                {
                    var e0 = r[i]; var e1 = r[(i + 1) % n];
                    face.Clear(); face.Add(P(e0, yE)); face.Add(P(e1, yE)); face.Add(P(c + (e1 - c) * k, yTop)); face.Add(P(c + (e0 - c) * k, yTop));
                    RoofFace(face, p.RoofRgb, 0, false);
                }
                var top = new float2[n];
                for (int i = 0; i < n; i++) top[i] = c + (r[i] - c) * k;
                FlatCap(top, yTop, p);
            }

            void FlatCap(float2[] r, float y, LandmarkPart p)
            {
                face.Clear();
                foreach (var q in r) face.Add(P(q, y));
                RoofFace(face, p.RoofRgb, 0, true);
            }

            void Lathe(float2[] r, float2 c, float yE, float rh, LandmarkPart p)
            {
                float R = 0; foreach (var q in r) R += math.distance(q, c); R /= r.Length;
                float[] rs, ys;
                if (p.Roof == LandmarkRoof.Onion) { rs = new[] { 1f, 1.25f, 1.15f, 0.75f, 0.3f, 0.05f }; ys = new[] { 0f, 0.22f, 0.42f, 0.62f, 0.84f, 1f }; }
                else { rs = new[] { 1f, 0.92f, 0.7f, 0.38f, 0.05f }; ys = new[] { 0f, 0.38f, 0.7f, 0.92f, 1f }; }
                int sides = lod == 0 ? 10 : lod == 1 ? 7 : 5;
                for (int j = 0; j + 1 < rs.Length; j++)
                    for (int i = 0; i < sides; i++)
                    {
                        float a0 = 2 * math.PI * i / sides, a1 = 2 * math.PI * (i + 1) / sides;
                        var d0 = new float2(math.cos(a0), math.sin(a0)); var d1 = new float2(math.cos(a1), math.sin(a1));
                        face.Clear();
                        face.Add(P(c + d0 * R * rs[j], yE + rh * ys[j])); face.Add(P(c + d1 * R * rs[j], yE + rh * ys[j]));
                        face.Add(P(c + d1 * R * rs[j + 1], yE + rh * ys[j + 1]));
                        if (rs[j + 1] > 0.06f) face.Add(P(c + d0 * R * rs[j + 1], yE + rh * ys[j + 1]));
                        var n = math.normalizesafe(new float3((d0.x + d1.x), 0.6f, (d0.y + d1.y)));
                        fuv.Clear();
                        for (int q = 0; q < face.Count; q++) fuv.Add(new float2(q == 1 || q == 2 ? 1 : 0, q >= 2 ? 1 : 0));
                        B.P1 = new float4(RoofCode(0, false), trim, 0, 0);
                        B.P2 = new half4((half)0f, (half)0f, (half)1f, (half)0f);
                        Face(face, fuv, n, p.RoofRgb);
                    }
            }

            static void LongEdge(float2[] r, out float2 u)
            {
                float best = -1; u = new float2(1, 0);
                for (int i = 0; i < r.Length; i++) { var e = r[(i + 1) % r.Length] - r[i]; float l = math.length(e); if (l > best) { best = l; u = e / math.max(l, 1e-4f); } }
            }

            // ---- Bespoke shapes made of parts (lighthouse, the shelter's tent) ----------------------------------------------------

            IEnumerable<LandmarkPart> BespokeParts()
            {
                switch (s.Shape)
                {
                    case LandmarkShape.Lighthouse:
                    {
                        // Lindesnes (1915): a white cast-iron tower on a granite base, a gallery and a red lantern with a cap (WP en, refs).
                        float H = s.Args[0], R = s.Args[1];
                        const uint Granite = 0x8f8a82, Wh = 0xf2f2ef, Red = 0xb3261e;
                        yield return Rnd(0, R + 1.1f, 8, LandmarkRoof.Flat, 0, 1.4f, 0, Granite, Granite, 2);
                        yield return Rnd(0, R, 8, LandmarkRoof.Flat, 1.4f, H - 4.2f, 0, Wh, Wh, 2);
                        yield return Rnd(0, R + 0.7f, 8, LandmarkRoof.Flat, H - 4.2f, H - 3.8f, 0, Red, Red, 1);
                        var lantern = Rnd(0, R * 0.78f, 8, LandmarkRoof.Pyramid, H - 3.8f, H - 0.3f, 1.3f, Red, Red, 2);
                        lantern.Mat = 1;
                        yield return lantern;
                        yield return Rnd(0, 0.12f, 4, LandmarkRoof.Pyramid, H - 0.3f, H + 0.6f, 0.6f, Red, Red, 0);
                        break;
                    }
                    case LandmarkShape.Column:
                    {
                        // A monument column Args[0] m high to the top of its figure (Olav Tryggvason on Torvet): two octagonal steps, a
                        // square pedestal, a round shaft and a capital in grey stone, then a plain figure-sized block with a head in bronze
                        // green — a stand-in, not a copy of the statue (an artwork, plan §5). Proportions est.; the total is the source.
                        float k = s.Args[0] / 18f;
                        const uint StoneC = 0x9a968c, Bronze = 0x4f6b5c;
                        yield return Rnd(0, 3.2f * k, 8, LandmarkRoof.Flat, 0, 0.5f * k, 0, StoneC, StoneC, 2);
                        yield return Rnd(0, 2.5f * k, 8, LandmarkRoof.Flat, 0.5f * k, 1.0f * k, 0, StoneC, StoneC, 1);
                        yield return BlockAt(0, 3.2f * k, 3.2f * k, 0, LandmarkRoof.Flat, 1.0f * k, 4.5f * k, 0, StoneC, StoneC);
                        yield return Rnd(0, 0.8f * k, 12, LandmarkRoof.Flat, 4.5f * k, 14.0f * k, 0, StoneC, StoneC, 2);
                        yield return Rnd(0, 1.1f * k, 8, LandmarkRoof.Flat, 14.0f * k, 14.6f * k, 0, StoneC, StoneC, 1);
                        yield return Rnd(0, 0.5f * k, 8, LandmarkRoof.Flat, 14.6f * k, 17.3f * k, 0, Bronze, Bronze, 2);
                        yield return Rnd(0, 0.33f * k, 8, LandmarkRoof.Dome, 17.3f * k, 18.0f * k, 0.33f * k, Bronze, Bronze, 0);
                        break;
                    }
                    case LandmarkShape.Tent:
                    {
                        // Domkirkeodden's glass shelter: a concrete base round the footprint, a glass roof with a ridge along the old nave
                        // and glass gables, about Args[0] m high (est.).
                        if (fp == null) yield break;
                        var ring = ToArray(fp);
                        StaveChurches.Frame(ring, out var fc, out var ax, out var L, out var W);
                        float az = math.degrees(math.atan2(ax.x, ax.y));
                        var tent = BlockAt(fc, L * 0.96f, W * 0.96f, az, LandmarkRoof.Gable, 0, s.Args[0], s.Args[0] - s.Args[1], 0xa9c2cc, 0xa9c2cc);
                        tent.Mat = 1;
                        yield return tent;
                        var cross = BlockAt(fc, W * 0.5f, L * 0.42f, az + 90, LandmarkRoof.Gable, 0, s.Args[0] * 0.82f, s.Args[0] * 0.82f - s.Args[1], 0xa9c2cc, 0xa9c2cc);
                        cross.Mat = 1; cross.Across = false;
                        yield return cross;
                        yield return new LandmarkPart { Ring = ring, MinH = 0, H = 0.9f, Roof = LandmarkRoof.Flat, Wall = 0xb9b5ac, RoofRgb = 0x8c8a82, DirDeg = -1, MaxLod = 1 };
                        break;
                    }
                }
            }

            static float2[] ToArray(IReadOnlyList<float2> l) { var r = new float2[l.Count]; for (int i = 0; i < r.Length; i++) r[i] = l[i]; return r; }

            static LandmarkPart Rnd(float2 c, float r, int sides, LandmarkRoof roof, float minH, float h, float roofH, uint wall, uint roofRgb, byte maxLod)
            {
                var ring = new float2[sides];
                for (int i = 0; i < sides; i++) { float t = 2 * math.PI * (i + 0.5f) / sides; ring[i] = c + r * new float2(math.cos(t), math.sin(t)); }
                return new LandmarkPart { Ring = ring, MinH = minH, H = h, RoofH = roofH, Roof = roof, Wall = wall, RoofRgb = roofRgb, DirDeg = -1, MaxLod = maxLod };
            }

            static LandmarkPart BlockAt(float2 c, float len, float wid, float azDeg, LandmarkRoof roof, float minH, float h, float roofH, uint wall, uint roofRgb)
            {
                float t = math.radians(azDeg);
                float2 u = new float2(math.sin(t), math.cos(t)) * len * 0.5f, v = new float2(math.cos(t), -math.sin(t)) * wid * 0.5f;
                return new LandmarkPart { Ring = new[] { c - u - v, c + u - v, c + u + v, c - u + v }, MinH = minH, H = h, RoofH = roofH, Roof = roof, Wall = wall, RoofRgb = roofRgb, DirDeg = -1, MaxLod = 2 };
            }

            // ---- Ramparts ---------------------------------------------------------------------------------------------------------

            public void EmitWalls()
            {
                const uint StoneC = 0x8c877c, Grass = 0x5d7a3e;
                foreach (var w in s.Walls)
                {
                    var line = w.Line;
                    if (line == null || line.Length < 2) continue;
                    if (w.Crown != null) { MeasuredWall(w); continue; }
                    int step = lod == 2 ? 2 : 1;
                    var pts = new List<float2>();
                    for (int i = 0; i < line.Length; i += step) pts.Add(line[i]);
                    if (math.any(pts[pts.Count - 1] != line[line.Length - 1])) pts.Add(line[line.Length - 1]);
                    int n = pts.Count;
                    var nrm = new float2[n];
                    for (int i = 0; i < n; i++)
                    {
                        float2 d = 0;
                        if (i > 0) d += math.normalizesafe(pts[i] - pts[i - 1]);
                        if (i < n - 1) d += math.normalizesafe(pts[i + 1] - pts[i]);
                        d = math.normalizesafe(d);
                        nrm[i] = new float2(d.y, -d.x);
                    }
                    var gy = new float[n];
                    for (int i = 0; i < n; i++) gy[i] = Gl(pts[i]);
                    float hb = w.Base * 0.5f, ht = w.Top * 0.5f, H = w.Height;
                    for (int i = 0; i + 1 < n; i++)
                    {
                        float2 p0 = pts[i], p1 = pts[i + 1], n0 = nrm[i], n1 = nrm[i + 1];
                        float len = math.distance(p0, p1);
                        foreach (int side in new[] { 1, -1 })
                        {
                            var b0 = p0 + n0 * hb * side; var b1 = p1 + n1 * hb * side; var t0 = p0 + n0 * ht * side; var t1 = p1 + n1 * ht * side;
                            var dir = math.normalizesafe(p1 - p0);
                            var nn = math.normalizesafe(new float3(dir.y * side, 0.6f, -dir.x * side));
                            B.P1 = new float4(WallCode(0), 0x8c877c, H, 0);
                            B.P2 = new half4((half)3f, (half)0f, (half)len, (half)(-1f));
                            if (side > 0) Quad(P(b0, gy[i] - 1), P(b1, gy[i + 1] - 1), P(t1, gy[i + 1] + H), P(t0, gy[i] + H), new float2(0, -1), new float2(len, -1), new float2(len, H), new float2(0, H), nn, StoneC);
                            else Quad(P(b1, gy[i + 1] - 1), P(b0, gy[i] - 1), P(t0, gy[i] + H), P(t1, gy[i + 1] + H), new float2(0, -1), new float2(len, -1), new float2(len, H), new float2(0, H), nn, StoneC);
                        }
                        face.Clear();
                        face.Add(P(p0 + n0 * ht, gy[i] + H)); face.Add(P(p1 + n1 * ht, gy[i + 1] + H)); face.Add(P(p1 - n1 * ht, gy[i + 1] + H)); face.Add(P(p0 - n0 * ht, gy[i] + H));
                        B.P1 = new float4(2 + 128 * HouseStyles.Turf + 16384, 0x5d7a3e, 0, 0);
                        B.P2 = new half4((half)0f, (half)0f, (half)len, (half)0f);
                        fuv.Clear(); fuv.Add(new float2(0, 0)); fuv.Add(new float2(len, 0)); fuv.Add(new float2(len, w.Top)); fuv.Add(new float2(0, w.Top));
                        Face(face, fuv, new float3(0, 1, 0), Grass);
                    }
                    // End caps.
                    for (int e = 0; e < 2; e++)
                    {
                        int i = e == 0 ? 0 : n - 1;
                        var p = pts[i]; var nn = nrm[i];
                        var outd = e == 0 ? math.normalizesafe(pts[0] - pts[1]) : math.normalizesafe(pts[n - 1] - pts[n - 2]);
                        face.Clear();
                        face.Add(P(p - nn * hb, gy[i] - 1)); face.Add(P(p + nn * hb, gy[i] - 1)); face.Add(P(p + nn * ht, gy[i] + H)); face.Add(P(p - nn * ht, gy[i] + H));
                        fuv.Clear(); fuv.Add(new float2(0, -1)); fuv.Add(new float2(w.Base, -1)); fuv.Add(new float2(w.Base, H)); fuv.Add(new float2(0, H));
                        B.P1 = new float4(WallCode(0), 0x8c877c, H, 0);
                        B.P2 = new half4((half)3f, (half)0f, (half)w.Base, (half)(-1f));
                        Face(face, fuv, new float3(outd.x, 0, outd.y), StoneC);
                    }
                }
            }

            // ---- Tier B: globe, deck, hull, twist, in-run ----------------------------------------------------------------------------

            /// <summary>A tube of four faces along a closed or open polyline of world points.</summary>
            void Tube(List<float3> pts, bool closed, float r, uint rgb)
            {
                int n = pts.Count, segs = closed ? n : n - 1;
                for (int i = 0; i < segs; i++)
                {
                    var p0 = pts[i]; var p1 = pts[(i + 1) % n];
                    var d = math.normalizesafe(p1 - p0);
                    var u = math.normalizesafe(math.cross(d, math.abs(d.y) > 0.9f ? new float3(1, 0, 0) : new float3(0, 1, 0)));
                    var v = math.cross(d, u);
                    float len = math.distance(p0, p1);
                    for (int k = 0; k < 4; k++)
                    {
                        float a0 = math.PI * 0.5f * k, a1 = math.PI * 0.5f * (k + 1);
                        var o0 = (u * math.cos(a0) + v * math.sin(a0)) * r; var o1 = (u * math.cos(a1) + v * math.sin(a1)) * r;
                        B.P1 = new float4(WallCode(0), trim, 100, 0);
                        B.P2 = new half4((half)3f, (half)0f, (half)len, (half)(-1f));
                        Top = math.max(Top, math.max(p0.y, p1.y));
                        Quad(p0 + o0, p0 + o1, p1 + o1, p1 + o0, new float2(0, 0), new float2(r, 0), new float2(r, len), new float2(0, len), math.normalizesafe(o0 + o1), rgb);
                    }
                }
            }

            void Globe()
            {
                // Nordkapp (1978): an open frame of meridian and parallel rings, the axis parallel to the Earth's (tilted 71° up to the
                // north), on a pillar and a stepped base. Sizes est. (plan §3.2 row 10). The base and pillar are parts.
                float R = s.Args[0], pillar = s.Args[1];
                float g = Gl(0);
                foreach (var part in new[]
                {
                    Rnd(0, 4.0f, 8, LandmarkRoof.Flat, 0, 0.35f, 0, 0x8f8a82, 0x8f8a82, 2),
                    Rnd(0, 3.2f, 8, LandmarkRoof.Flat, 0.35f, 0.7f, 0, 0x8f8a82, 0x8f8a82, 2),
                    Rnd(0, 2.4f, 8, LandmarkRoof.Flat, 0.7f, 1.05f, 0, 0x8f8a82, 0x8f8a82, 2),
                    Rnd(0, 0.35f, 8, LandmarkRoof.Flat, 1.05f, 1.05f + pillar, 0, 0x6f7377, 0x6f7377, 2),
                }) Part(part);
                var centre = new float3(a.x, g + 1.05f + pillar + R, a.y);
                float lat = math.radians(71);
                var axis = new float3(0, math.sin(lat), math.cos(lat));
                var e1 = new float3(1, 0, 0); var e2 = math.cross(axis, e1);
                int seg = lod == 0 ? 20 : lod == 1 ? 12 : 8;
                float tr = lod == 2 ? 0.12f : 0.07f;
                const uint Steel = 0x7a7f84;
                var pts = new List<float3>(seg);
                int meridians = lod == 2 ? 3 : 6;
                for (int m = 0; m < meridians; m++)
                {
                    float phi = math.PI * m / meridians;
                    var side = e1 * math.cos(phi) + e2 * math.sin(phi);
                    pts.Clear();
                    for (int i = 0; i < seg; i++) { float t = 2 * math.PI * i / seg; pts.Add(centre + (axis * math.cos(t) + side * math.sin(t)) * R); }
                    Tube(pts, true, tr, Steel);
                }
                foreach (float latc in lod == 2 ? new[] { 0f } : new[] { 0f, 40f, -40f })
                {
                    float rr = R * math.cos(math.radians(latc)), off = R * math.sin(math.radians(latc));
                    pts.Clear();
                    for (int i = 0; i < seg; i++) { float t = 2 * math.PI * i / seg; pts.Add(centre + axis * off + (e1 * math.cos(t) + e2 * math.sin(t)) * rr); }
                    Tube(pts, true, tr, Steel);
                }
                pts.Clear(); pts.Add(centre - axis * R * 1.08f); pts.Add(centre + axis * R * 1.08f);
                Tube(pts, false, tr, Steel);
            }

            void Deck()
            {
                // Stegastein: a laminated-pine deck Args[0] m out from the road bend over the slope, bending down at the end to a glass
                // panel, on a steel frame. Heading: the steepest drop of the terrain from the anchor.
                float L = s.Args[0], W = s.Args[1];
                float g0 = Gl(0), best = float.MaxValue; float2 dir = new float2(0, 1);
                for (int k = 0; k < 24; k++)
                {
                    float t = 2 * math.PI * k / 24; var d = new float2(math.sin(t), math.cos(t));
                    float h = Gl(d * L * 0.8f) + Gl(d * L * 1.2f);
                    if (h < best) { best = h; dir = d; }
                }
                var side = new float2(dir.y, -dir.x);
                int st = lod == 0 ? 12 : lod == 1 ? 6 : 3;
                const uint Wood = 0x9a7a55, Steel = 0x5f6366;
                float y(float x) { float t = x / L; return g0 + 0.3f - 1.6f * t - (t > 0.85f ? 2.6f * (t - 0.85f) / 0.15f : 0); }
                for (int i = 0; i < st; i++)
                {
                    float x0 = L * i / st, x1 = L * (i + 1) / st;
                    var c0 = dir * x0; var c1 = dir * x1;
                    float y0 = y(x0), y1 = y(x1);
                    // Floor (top) and underside.
                    face.Clear(); face.Add(P(c0 - side * W * 0.5f, y0)); face.Add(P(c1 - side * W * 0.5f, y1)); face.Add(P(c1 + side * W * 0.5f, y1)); face.Add(P(c0 + side * W * 0.5f, y0));
                    RoofFace(face, Wood, 0, true);
                    // Side walls 1.1 m (wood), outside down to the slab's underside 0.7 m.
                    foreach (int sg in new[] { 1, -1 })
                    {
                        var o = side * W * 0.5f * sg;
                        var a0 = c0 + o; var a1 = c1 + o;
                        if (sg < 0) { var tmp = a0; a0 = a1; a1 = tmp; }
                        float ya = sg < 0 ? y1 : y0, yb = sg < 0 ? y0 : y1;
                        Wall(a0, a1, math.min(ya, yb) - 0.7f, ya + 1.1f, yb + 1.1f, math.min(ya, yb) - 0.7f, 2f, 0, 0, Wood, false);
                    }
                }
                // The glass end and two steel legs from a third of the way out down to the slope.
                var ce = dir * L; float ye = y(L);
                Wall(ce + side * W * 0.5f, ce - side * W * 0.5f, ye - 0.7f, ye + 1.1f, ye + 1.1f, ye - 0.7f, 1.8f, 0, 1, 0x9fb7c0, false);
                if (lod < 2)
                {
                    var pts = new List<float3>(2);
                    foreach (int sg in new[] { 1, -1 })
                    {
                        var top = dir * L * 0.4f + side * W * 0.4f * sg; var foot = dir * L * 0.2f + side * W * 0.6f * sg;
                        pts.Clear(); pts.Add(P(top, y(L * 0.4f) - 0.7f)); pts.Add(P(foot, Gl(foot) - 0.5f));
                        Tube(pts, false, 0.18f, Steel);
                    }
                }
            }

            void Hull()
            {
                // Vikingskipet: an upturned ship's hull over the footprint's long axis, Args[0] m high, pointed ends, ribbed panels.
                if (fp == null) return;
                var ring = ToArray(fp);
                StaveChurches.Frame(ring, out var fc, out var ax, out var L, out var W);
                var ac = new float2(-ax.y, ax.x);
                float H = s.Args[0], g = Gl(fc);
                int ns = lod == 0 ? 16 : lod == 1 ? 10 : 6, nc = lod == 0 ? 10 : lod == 1 ? 6 : 4;
                const uint Roof = 0x7d8a92;
                float3 Pt(float t, float sx)
                {
                    float hw = W * 0.5f * math.pow(math.max(1 - math.pow(math.abs(t), 2.4f), 0), 0.5f);
                    float keel = H * math.pow(math.max(1 - math.pow(math.abs(t), 2.6f), 0), 0.45f);
                    float y = 3f + (keel - 3f) * math.pow(math.max(1 - math.pow(math.abs(sx), 1.7f), 0), 0.7f);
                    var p = fc + ax * (t * L * 0.5f) + ac * (sx * hw);
                    return P(p, g + math.max(y, 0.5f));
                }
                for (int i = 0; i < ns; i++)
                    for (int j = 0; j < nc; j++)
                    {
                        float t0 = -1 + 2f * i / ns, t1 = -1 + 2f * (i + 1) / ns, s0 = -1 + 2f * j / nc, s1 = -1 + 2f * (j + 1) / nc;
                        face.Clear(); face.Add(Pt(t0, s0)); face.Add(Pt(t1, s0)); face.Add(Pt(t1, s1)); face.Add(Pt(t0, s1));
                        if (math.distancesq(face[0], face[3]) < 1e-4f) face.RemoveAt(3);
                        else if (math.distancesq(face[1], face[2]) < 1e-4f) face.RemoveAt(2);
                        float3 nrm = math.normalizesafe(math.cross(face[1] - face[0], face[2] - face[0]), new float3(0, 1, 0)); if (nrm.y < 0) nrm = -nrm;
                        fuv.Clear();
                        foreach (var q in face) fuv.Add(new float2(math.dot(q.xz - a, ac), math.dot(q.xz - a, ax)));
                        B.P1 = new float4(1 + 128 * s.Cover + 16384 + 262144 * 2, trim, 0, 0);
                        B.P2 = new half4((half)0f, (half)0f, (half)1f, (half)0f);
                        Face(face, fuv, nrm, Roof);
                    }
                // The low side walls under the hull's edge (3 m), dark glass.
                for (int i = 0; i < ns; i++)
                    foreach (int sg in new[] { 1, -1 })
                    {
                        float t0 = -1 + 2f * i / ns, t1 = -1 + 2f * (i + 1) / ns;
                        var q0 = Pt(t0, sg); var q1 = Pt(t1, sg);
                        var a0 = q0.xz - a; var a1 = q1.xz - a;
                        if (sg > 0) { var tmp = a0; a0 = a1; a1 = tmp; }
                        Wall(a0, a1, g - 0.5f, g + 3f, g + 3f, g, 3f, 0, 1, 0x3c4a52, false);
                    }
            }

            void Twist()
            {
                // The Twist (Kistefos): a bar over the river turned 90° in its middle: wide and low (Args[0] × Args[1]) at the north end,
                // tall and narrow at the south end; ribbed aluminium sides, glass ends.
                if (fp == null) return;
                var ring = ToArray(fp);
                StaveChurches.Frame(ring, out var fc, out var ax, out var L, out var Wd);
                if (ax.y < 0) ax = -ax;   // from the south end to the north end
                var ac = new float2(-ax.y, ax.x);
                float span = L * 0.62f;   // the bar; the rest of the outline is its landings (OSM 109 m with the landings, the span 60 m)
                float w = s.Args[0], h = s.Args[1];
                var south = fc - ax * span * 0.5f; var north = fc + ax * span * 0.5f;
                float yb = math.max(Gl(south), Gl(north)) - 0.5f;
                int st = lod == 0 ? 16 : lod == 1 ? 8 : 4;
                const uint Alu = 0xc4c8ca;
                float3[] Sec(float t)   // t 0 south … 1 north
                {
                    float th = math.radians(90f * (1 - math.smoothstep(0.3f, 0.7f, t)));   // tall at the south (90°), wide at the north
                    float hh = math.abs(w * 0.5f * math.sin(th)) + math.abs(h * 0.5f * math.cos(th));
                    var c2 = math.lerp(south, north, t);
                    float cy = yb + hh;
                    var r = new float3[4];
                    float2[] corners = { new float2(-w * 0.5f, -h * 0.5f), new float2(w * 0.5f, -h * 0.5f), new float2(w * 0.5f, h * 0.5f), new float2(-w * 0.5f, h * 0.5f) };
                    for (int k = 0; k < 4; k++)
                    {
                        float cx = corners[k].x * math.cos(th) - corners[k].y * math.sin(th), cz = corners[k].x * math.sin(th) + corners[k].y * math.cos(th);
                        r[k] = P(c2 + ac * cx, cy + cz);
                    }
                    return r;
                }
                var prev = Sec(0);
                for (int i = 1; i <= st; i++)
                {
                    var cur = Sec((float)i / st);
                    for (int k = 0; k < 4; k++)
                    {
                        int k1 = (k + 1) % 4;
                        face.Clear(); face.Add(prev[k]); face.Add(cur[k]); face.Add(cur[k1]); face.Add(prev[k1]);
                        var mid = (prev[k] + cur[k1]) * 0.5f; var cen = (prev[0] + prev[2] + cur[0] + cur[2]) * 0.25f;
                        var nrm = math.normalizesafe(mid - cen);
                        float len = math.distance(prev[k], cur[k]), wid = math.distance(prev[k], prev[k1]);
                        fuv.Clear(); fuv.Add(new float2(0, 0)); fuv.Add(new float2(0, len)); fuv.Add(new float2(wid, len)); fuv.Add(new float2(wid, 0));
                        B.P1 = new float4(WallCode(2), trim, 100, 0);
                        B.P2 = new half4((half)3f, (half)0f, (half)wid, (half)(-1f));
                        Face(face, fuv, nrm, Alu);
                    }
                    prev = cur;
                }
                foreach (float t in new[] { 0f, 1f })
                {
                    var e = Sec(t);
                    face.Clear(); foreach (var q in e) face.Add(q);
                    fuv.Clear(); fuv.Add(new float2(0, 0)); fuv.Add(new float2(w, 0)); fuv.Add(new float2(w, h)); fuv.Add(new float2(0, h));
                    B.P1 = new float4(WallCode(1), trim, 100, 0);
                    B.P2 = new half4((half)3f, (half)0f, (half)w, (half)(-1f));
                    var outd = t > 0.5f ? ax : -ax;
                    Face(face, fuv, new float3(outd.x, 0, outd.y), 0x9fb7c0);
                }
            }

            void Inrun()
            {
                // Holmenkollbakken: the in-run as one cantilevered beam (Args[0] wide, Args[1] deep) from the top of the OSM tower stack
                // down to the take-off, about 80 m out along the footprint, steeper at the top; ribbed steel screen.
                if (fp == null || s.Parts.Length == 0) return;
                int topI = 0;
                for (int i = 1; i < s.Parts.Length; i++) if (s.Parts[i].H > s.Parts[topI].H) topI = i;
                var tp = Centroid(s.Parts[topI].Ring);
                float yTop = (s.OneBase ? BaseG() : Gl(tp)) + s.Parts[topI].H;
                float2 far = tp; float fd = 0;
                foreach (var q in fp) { float d = math.distance(q, tp); if (d > fd) { fd = d; far = q; } }
                var dir = math.normalizesafe(far - tp);
                float run = math.min(fd, 82f);
                var to = tp + dir * run;
                float yTo = Gl(to) + 3f;
                var side = new float2(dir.y, -dir.x);
                float w = s.Args[0], dep = s.Args[1];
                int st = lod == 0 ? 10 : lod == 1 ? 5 : 3;
                const uint Steel = 0xc2c6c9;
                float Y(float t) => yTo + (yTop - yTo) * math.pow(1 - t, 1.35f);
                for (int i = 0; i < st; i++)
                {
                    float t0 = (float)i / st, t1 = (float)(i + 1) / st;
                    var c0 = tp + dir * run * t0; var c1 = tp + dir * run * t1;
                    float y0 = Y(t0), y1 = Y(t1), d0 = dep + 4 * (1 - t0), d1 = dep + 4 * (1 - t1);
                    face.Clear(); face.Add(P(c0 - side * w * 0.5f, y0)); face.Add(P(c1 - side * w * 0.5f, y1)); face.Add(P(c1 + side * w * 0.5f, y1)); face.Add(P(c0 + side * w * 0.5f, y0));
                    RoofFace(face, 0xe8eaeb, 0, false);   // the track (white: snow or the summer mats)
                    face.Clear(); face.Add(P(c0 - side * w * 0.5f, y0 - d0)); face.Add(P(c1 - side * w * 0.5f, y1 - d1)); face.Add(P(c1 + side * w * 0.5f, y1 - d1)); face.Add(P(c0 + side * w * 0.5f, y0 - d0));
                    fuv.Clear(); for (int q = 0; q < 4; q++) fuv.Add(new float2(q == 1 || q == 2 ? 1 : 0, q >= 2 ? 1 : 0));
                    B.P1 = new float4(WallCode(2), trim, 100, 0); B.P2 = new half4((half)3f, (half)0f, (half)w, (half)(-1f));
                    Face(face, fuv, new float3(0, -1, 0), Steel);
                    foreach (int sg in new[] { 1, -1 })
                    {
                        var a0 = c0 + side * w * 0.5f * sg; var a1 = c1 + side * w * 0.5f * sg;
                        if (sg < 0) { var tmp = a0; a0 = a1; a1 = tmp; }
                        float ya = sg < 0 ? y1 : y0, yb = sg < 0 ? y0 : y1, da = sg < 0 ? d1 : d0, db = sg < 0 ? d0 : d1;
                        float len = math.distance(a0, a1);
                        B.P1 = new float4(WallCode(2), trim, 100, 0); B.P2 = new half4((half)3f, (half)0f, (half)len, (half)(-1f));
                        var dd = (a1 - a0) / math.max(len, 1e-3f);
                        Quad(P(a0, ya - da), P(a1, yb - db), P(a1, yb + 2.2f), P(a0, ya + 2.2f), new float2(0, 0), new float2(len, 0), new float2(len, db + 2.2f), new float2(0, da + 2.2f), new float3(dd.y, 0, -dd.x), Steel);
                    }
                }
            }
        }
    }
}
