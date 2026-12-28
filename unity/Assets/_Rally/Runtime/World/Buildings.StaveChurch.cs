using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.World
{
    /// <summary>A stave church on a tile (<see cref="Buildings.StaveChurchMeshes"/>): its three LOD meshes in tile-local metres.</summary>
    public sealed class StaveChurchPiece
    {
        public long Id;
        public string Name;
        public bool FromTable;
        public readonly Mesh[] Lods = new Mesh[3];
        /// <summary>The faces' parameters per LOD where it is drawn with Rally/House.</summary>
        public readonly HouseFaces[] Faces = new HouseFaces[3];
        public void DestroyFaces() { for (int i = 0; i < Faces.Length; i++) { Faces[i]?.Destroy(); Faces[i] = null; } }
        public readonly int[] Triangles = new int[3];
        public float Top;
        /// <summary>The Vigeland park's instances and stats (World/VigelandPark: Lods[0] its forms, Lods[1] its paths); null otherwise.</summary>
        public VigelandPark.Piece Park;
        /// <summary>Torghatten's rock (World/Torghatten: Lods[0] the mesh); null otherwise.</summary>
        public Torghatten.Piece Arch;
    }

    public static partial class Buildings
    {
        /// <summary>LOD screen heights of a stave church (Unity LODGroup): full detail, no carvings, the silhouette; culled under the last.</summary>
        public static readonly float[] StaveLodHeights = { 0.12f, 0.03f, 0.002f };

        /// <summary>
        /// The three meshes of a stave church (plan_20261214_stave_churches §4), in the vertex layout of the tile's houses so they share
        /// Rally/House: LOD 0 everything (dragon heads, ridge crests, crosses, turned gable spires, porch), LOD 1 without the carvings,
        /// LOD 2 the silhouette (bodies, gallery, turrets). <paramref name="centre"/>/<paramref name="axis"/> place the footprint (tile-local
        /// metres, axis pointing east-ish), <paramref name="scale"/> fits the record onto it (<see cref="StaveChurches.Fit"/>),
        /// <paramref name="ground"/> is the ground level and <paramref name="sink"/> how far the sills reach down the slope.
        /// </summary>
        public static StaveChurchPiece StaveChurchMeshes(StaveChurchSpec spec, float2 centre, float2 axis, float2 scale, float ground, float sink)
        {
            var piece = new StaveChurchPiece { Id = spec.Way, Name = spec.Name };
            for (int lod = 0; lod < 3; lod++)
            {
                var c = new StaveCtx(spec, centre, axis, scale, ground, sink, lod);
                c.Emit();
                piece.Lods[lod] = ToMesh(c.B, out piece.Faces[lod]);
                piece.Lods[lod].name = "StaveChurch" + lod;
                piece.Triangles[lod] = c.B.Idx.Count / 3;
                piece.Top = math.max(piece.Top, c.Top);
            }
            return piece;
        }

        /// <summary>
        /// Add a stave church (<see cref="StaveChurches.Matches"/>) to the tile: its frame from the footprint, the record by OSM way id (or
        /// the template), the three LOD meshes, a wall collider round the footprint (4 m: the car meets the walls, not the dragon heads), and
        /// the box, ring, style and carve pad every house gets.
        /// </summary>
        static void AddStaveChurch(BuildingSet set, Rally.Geo.Building poly, List<float2> ring, Rally.Core.Utm33 origin, float h, float slope, HouseRegion region)
        {
            StaveChurches.Frame(ring, out var centre, out var axis, out var length, out var width);
            var spec = StaveChurches.For(poly.Id);
            bool table = spec != null;
            spec ??= StaveChurches.Template(poly.Id, length, width);
            var scale = StaveChurches.Fit(spec, length, width, out bool mismatch);
            string name = poly.Tags != null && poly.Tags.TryGetValue("name", out var nm) ? nm : spec.Name;
            if (mismatch) Rally.Core.RallyLog.Info($"stave church {poly.Id} {name}: footprint {length:0.0} x {width:0.0} m, record {spec.Length:0.0} x {spec.Width:0.0} m (scaled {scale.x:0.00} x {scale.y:0.00})");
            float sink = 0.4f + slope * math.max(length, width) * 0.5f;
            var piece = StaveChurchMeshes(spec, centre, axis, scale, h, sink);
            piece.Name = name; piece.FromTable = table;
            set.StaveChurches.Add(piece);
            set.ColliderMeshes.Add(StaveChurchCollider(ring, h, sink, 4f));
            var cUtm = origin + (double2)centre;
            set.Boxes.Add(new FootprintBox { Centre = new double2(cUtm.E, cUtm.N), Yaw = math.atan2(axis.x, axis.y), HalfLength = length / 2, HalfWidth = width / 2, Height = piece.Top });
            set.Plinths.Add(float.NaN); set.Floors.Add(float.NaN);
            var rel = new float2[ring.Count];
            for (int i = 0; i < ring.Count; i++) rel[i] = ring[i] - centre;
            set.Rings.Add(rel);
            set.Styles.Add(HouseStyles.For(poly.Id, poly.Tags, HouseKind.Church, region, length, length * width));
            set.Pads.Add(new CarveSegment { A = centre, B = centre, Ha = h, Hb = h, HalfWidth = math.max(length, width) / 2 + 1f, Shoulder = 6f });
            set.Count++;
        }

        /// <summary>The church's LODGroup under the tile's buildings object (same material and layer).</summary>
        static void CreateStaveChurchObject(StaveChurchPiece p, Material material, Transform parent)
        {
            var root = new GameObject("StaveChurch " + p.Name) { layer = parent.gameObject.layer, isStatic = true };
            root.transform.SetParent(parent, false);
            var lods = new LOD[p.Lods.Length];
            for (int i = 0; i < p.Lods.Length; i++)
            {
                var go = new GameObject("LOD" + i) { layer = root.layer, isStatic = true };
                go.transform.SetParent(root.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = p.Lods[i];
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = p.Faces[i].With(material); mr.shadowCastingMode = ShadowCastingMode.On; mr.receiveShadows = true;
                p.Lods[i].UploadMeshData(true);
                lods[i] = new LOD(StaveLodHeights[i], new Renderer[] { mr });
            }
            var lg = root.AddComponent<LODGroup>();
            lg.SetLODs(lods);
            lg.RecalculateBounds();
        }

        /// <summary>A footprint's solid for the car: its walls from the sills to <paramref name="height"/> over the ground (no roof).</summary>
        public static Mesh StaveChurchCollider(IReadOnlyList<float2> ring, float ground, float sink, float height)
        {
            int n = ring.Count;
            var pos = new Vector3[n * 4]; var idx = new int[n * 6];
            for (int i = 0; i < n; i++)
            {
                float2 a = ring[i], d = ring[(i + 1) % n];
                pos[i * 4] = new Vector3(a.x, ground - sink, a.y); pos[i * 4 + 1] = new Vector3(d.x, ground - sink, d.y);
                pos[i * 4 + 2] = new Vector3(d.x, ground + height, d.y); pos[i * 4 + 3] = new Vector3(a.x, ground + height, a.y);
                int b = i * 4;
                idx[i * 6] = b; idx[i * 6 + 1] = b + 2; idx[i * 6 + 2] = b + 1; idx[i * 6 + 3] = b; idx[i * 6 + 4] = b + 3; idx[i * 6 + 5] = b + 2;
            }
            var m = new Mesh { name = "StaveChurchCollider" };
            m.SetVertices(pos); m.SetTriangles(idx, 0);
            return m;
        }

        /// <summary>
        /// One LOD of one church: parts in the church frame (x along the axis from the west end, z across, north positive, y up from the
        /// ground level), mapped onto the footprint by <see cref="P"/>.
        /// </summary>
        sealed class StaveCtx
        {
            public readonly Builder B = new Builder();
            readonly StaveChurchSpec s;
            readonly float2 c, ax, ac, sc;
            readonly float g, foot;
            readonly int lod;
            readonly Color32 wall, roof, trim;
            readonly float trimRgb;
            readonly List<float3> face = new List<float3>(16);
            readonly List<float2> fuv = new List<float2>(16), s2 = new List<float2>(16);
            readonly List<int> tris = new List<int>(48);
            public float Top;
            const float Over = 0.3f;   // eaves overhang

            public StaveCtx(StaveChurchSpec spec, float2 centre, float2 axis, float2 scale, float ground, float sink, int lod)
            {
                s = spec; c = centre; ax = math.normalize(axis); ac = new float2(-ax.y, ax.x); sc = scale; g = ground; foot = -sink; this.lod = lod;
                wall = Hex(spec.WallRgb); roof = Hex(spec.RoofRgb); trim = Hex(spec.TrimRgb);
                trimRgb = spec.TrimRgb;
            }

            float3 P(float x, float y, float z)
            {
                var p = c + ax * ((x - s.Length * 0.5f) * sc.x) + ac * (z * sc.y);
                Top = math.max(Top, y);
                return new float3(p.x, g + y, p.y);
            }

            float3 N(float nx, float ny, float nz) { var h = ax * nx + ac * nz; return math.normalizesafe(new float3(h.x, ny, h.y)); }

            // ---- House.shader codes (header of House.shader): wall = 4 × cladding + 32 × window style; roof = 1 + 128 × cover; cladding 7
            // is the stave churches' shingle (spon) on a roof or a wall, window style 3 their arcade (svalgang) on a wall.
            const int Shingle = 7, Arcade = 3;
            float WallCode(bool arcade, bool shingle) => 4 * (shingle ? Shingle : (int)s.Wall) + 32 * (arcade ? Arcade : 0) + 16384;
            float RoofCode() => 1 + (s.Shingles ? 4 * Shingle : 128 * s.RoofCover) + 16384;

            void Quad(float3 a, float3 b, float3 cc, float3 d, float2 ua, float2 ub, float2 uc, float2 ud, float3 n, Color32 col)
            {
                face.Clear(); fuv.Clear();
                face.Add(a); face.Add(b); face.Add(cc); face.Add(d);
                fuv.Add(ua); fuv.Add(ub); fuv.Add(uc); fuv.Add(ud);
                B.Face(face, fuv, n, col, s2, tris);
            }

            void Tri(float3 a, float3 b, float3 cc, float2 ua, float2 ub, float2 uc, float3 n, Color32 col)
            {
                face.Clear(); fuv.Clear();
                face.Add(a); face.Add(b); face.Add(cc);
                fuv.Add(ua); fuv.Add(ub); fuv.Add(uc);
                B.Face(face, fuv, n, col, s2, tris);
            }

            /// <summary>A vertical wall from (x0,z0) to (x1,z1), y0..y1, its outward normal (nx, nz); a gable rise for the shader.</summary>
            void Wall(float x0, float z0, float x1, float z1, float y0, float y1, float nx, float nz, bool arcade = false, bool shingle = false, Color32? col = null, float windows = 0)
            {
                shingle |= s.ShingleWalls;
                float len = math.distance(new float2(x0, z0), new float2(x1, z1));
                if (len < 0.05f || y1 <= y0) return;
                B.P1 = new float4(WallCode(arcade, shingle), trimRgb, y1, 0);
                B.P2 = new half4((half)3.2f, (half)windows, (half)len, (half)(-1f));
                Quad(P(x0, y0, z0), P(x1, y0, z1), P(x1, y1, z1), P(x0, y1, z0), new float2(0, y0), new float2(len, y0), new float2(len, y1), new float2(0, y1), N(nx, 0, nz), col ?? wall);
            }

            void Gable(float x, float z0, float z1, float yE, float yR, float nx, bool shingle = false, Color32? col = null)
            {
                float len = math.abs(z1 - z0);
                B.P1 = new float4(WallCode(false, shingle), trimRgb, yE, yR - yE);
                B.P2 = new half4((half)3.2f, (half)0f, (half)len, (half)(-1f));
                Tri(P(x, yE, z0), P(x, yE, z1), P(x, yR, (z0 + z1) * 0.5f), new float2(0, yE), new float2(len, yE), new float2(len * 0.5f, yR), N(nx, 0, 0), col ?? wall);
            }

            /// <summary>A roof plane from the eave edge e0–e1 up to the top edge t0–t1 (both given along the eave direction).</summary>
            void RoofPlane(float3 e0, float3 e1, float3 t1, float3 t0, float3 up, Color32? col = null)
            {
                float uLen = math.distance(e0, e1), slope = math.distance((e0 + e1) * 0.5f, (t0 + t1) * 0.5f);
                var dir = math.normalizesafe(e1 - e0);
                B.P1 = new float4(RoofCode(), trimRgb, 0, 0);
                B.P2 = new half4((half)0f, (half)0f, (half)uLen, (half)0f);
                if (math.distancesq(t0, t1) < 1e-6f)
                {
                    Tri(e0, e1, t0, new float2(0, 0), new float2(uLen, 0), new float2(math.dot(t0 - e0, dir), slope), up, col ?? roof);
                    return;
                }
                Quad(e0, e1, t1, t0, new float2(0, 0), new float2(uLen, 0), new float2(math.dot(t1 - e0, dir), slope), new float2(math.dot(t0 - e0, dir), slope), up, col ?? roof);
            }

            public void Emit()
            {
                float naveRidge = 0, naveHw = 0;
                if (s.Nave.Valid) Block(s.Nave, s.Choir.Valid ? 0 : 1, out naveRidge, out naveHw);
                float choirRidge = 0, choirHw = 0;
                if (s.Choir.Valid) Block(s.Choir, 1, out choirRidge, out choirHw);
                float trRidge = 0;
                if (s.Transept.Valid) Block(s.Transept, 1, out trRidge, out _);
                if (s.ApseR > 0 && s.Choir.Valid) Apse(s.Choir.X1);
                else if (s.ApseR > 0 && s.Nave.Valid) Apse(s.Nave.X1);
                if (s.Gallery > 0) Gallery();
                if (s.WestPorch && lod < 2 && s.Gallery > 0 && s.Nave.Valid)
                    Block(new StaveBlock { X0 = -0.15f, X1 = s.Nave.X0 + 0.1f, Width = 2.6f, Eave = s.GalleryEave + 0.5f, Pitch = 52 }, 1, out _, out _, walls: false);
                foreach (var t in s.Turrets)
                {
                    float baseY = t.FromGround ? foot : RidgeAt(t.X, naveRidge, choirRidge, trRidge) - 0.6f;
                    Turret(t, baseY);
                }
                if (lod == 0)
                {
                    if (s.Nave.Valid)
                    {
                        float x0 = s.Nave.X0 + (s.Nave.Aisle > 0 ? s.Nave.Aisle : 0), x1 = s.Nave.X1 - (s.Choir.Valid || s.Nave.Aisle <= 0 ? 0 : s.Nave.Aisle);
                        if (s.Crests) Crest(x0, x1, naveRidge);
                        Ends(x0, x1, naveRidge, s.Dragons, true);
                    }
                    if (s.Choir.Valid)
                    {
                        float x0 = s.Choir.X0, x1 = s.Choir.X1 - (s.Choir.Aisle > 0 && s.ApseR <= 0 ? s.Choir.Aisle : 0);
                        if (s.Crests) Crest(x0, x1, choirRidge);
                        Ends(float.NaN, x1, choirRidge, s.ChoirDragons, false);
                    }
                }
                if (lod < 2 && s.TurnedSpires)
                {
                    if (s.Nave.Valid) { TurnedSpire(s.Nave.X0 + (s.Nave.Aisle > 0 ? s.Nave.Aisle : 0), 0, naveRidge); }
                    if (s.Choir.Valid) TurnedSpire(s.Choir.X1, 0, choirRidge);
                    if (s.Transept.Valid) { float xm = (s.Transept.X0 + s.Transept.X1) * 0.5f; TurnedSpire(xm, s.Transept.Width * 0.5f, trRidge); TurnedSpire(xm, -s.Transept.Width * 0.5f, trRidge); }
                }
            }

            float RidgeAt(float x, float nave, float choir, float tr)
            {
                if (s.Transept.Valid && x >= s.Transept.X0 && x <= s.Transept.X1) return math.max(nave, tr);
                if (s.Choir.Valid && x >= s.Choir.X0 && !(s.Nave.Valid && x <= s.Nave.X1)) return choir;
                return nave > 0 ? nave : choir;
            }

            /// <summary>
            /// A body: <paramref name="b"/> along the axis (or across it for a transept arm); with an aisle the outer walls to its eave,
            /// a lean-to round the four sides (none at an end joined to the next body: <paramref name="eastInset"/> = 0), the raised centre
            /// on up to the eave; a steep gable roof. Returns the ridge height and the centre's half width.
            /// </summary>
            void Block(StaveBlock b, int eastInset, out float ridge, out float hwIn, bool walls = true)
            {
                bool across = b.AcrossAxis;
                // Block frame: a along the ridge, w across it. Church frame: along → (x = a, z = w); across → (x = xm + w, z = a).
                float xm = (b.X0 + b.X1) * 0.5f;
                float a0, a1, hw;
                if (!across) { a0 = b.X0; a1 = b.X1; hw = b.Width * 0.5f; }
                else { a0 = -b.Width * 0.5f; a1 = b.Width * 0.5f; hw = (b.X1 - b.X0) * 0.5f; }
                float3 Q(float a, float y, float w) => across ? P(xm + w, y, a) : P(a, y, w);
                float3 Nn(float na, float ny, float nw) => across ? N(nw, ny, na) : N(na, ny, nw);
                void W(float aa0, float w0, float aa1, float w1, float y0, float y1, float na, float nw, float windows = 0)
                {
                    if (!walls) return;
                    if (across) Wall(xm + w0, aa0, xm + w1, aa1, y0, y1, nw, na, windows: windows);
                    else Wall(aa0, w0, aa1, w1, y0, y1, na, nw, windows: windows);
                }
                float k = math.tan(math.radians(math.clamp(b.Pitch, 20, 70)));
                bool aisle = b.Aisle > 0.2f && b.Eave > b.AisleEave;
                float ia0 = aisle ? b.Aisle : 0, ia1 = aisle && eastInset > 0 ? b.Aisle : 0;
                if (across) ia0 = ia1 = aisle ? b.Aisle : 0;
                float eaveOuter = aisle ? b.AisleEave : b.Eave;
                float win = s.Windows;
                // Outer walls.
                W(a0, -hw, a1, -hw, foot, eaveOuter, 0, -1, win);
                W(a1, hw, a0, hw, foot, eaveOuter, 0, 1, win);
                W(a0, hw, a0, -hw, foot, eaveOuter, -1, 0);
                W(a1, -hw, a1, hw, foot, eaveOuter, 1, 0);
                hwIn = aisle ? hw - b.Aisle : hw;
                float yBase = eaveOuter;
                if (aisle)
                {
                    // The lean-to round the raised centre: four trapezoids from the outer eave (with its overhang) to the centre walls.
                    float yIn = b.AisleEave + b.Aisle * k;
                    float o = Over, yo = b.AisleEave - o * k;
                    float ci0 = a0 + ia0, ci1 = a1 - ia1;
                    var up = Nn(0, 1, 0);
                    // Long sides.
                    RoofPlane(Q(a0 - (ia0 > 0 ? o : 0), yo, -hw - o), Q(a1 + (ia1 > 0 ? o : 0), yo, -hw - o), Q(ci1, yIn, -hwIn), Q(ci0, yIn, -hwIn), up);
                    RoofPlane(Q(a1 + (ia1 > 0 ? o : 0), yo, hw + o), Q(a0 - (ia0 > 0 ? o : 0), yo, hw + o), Q(ci0, yIn, hwIn), Q(ci1, yIn, hwIn), up);
                    if (ia0 > 0) RoofPlane(Q(a0 - o, yo, hw + o), Q(a0 - o, yo, -hw - o), Q(ci0, yIn, -hwIn), Q(ci0, yIn, hwIn), up);
                    if (ia1 > 0) RoofPlane(Q(a1 + o, yo, -hw - o), Q(a1 + o, yo, hw + o), Q(ci1, yIn, hwIn), Q(ci1, yIn, -hwIn), up);
                    a0 = ci0; a1 = ci1; hw = hwIn; yBase = yIn - 0.3f;
                    W(a0, -hw, a1, -hw, yBase, b.Eave, 0, -1);
                    W(a1, hw, a0, hw, yBase, b.Eave, 0, 1);
                    W(a0, hw, a0, -hw, yBase, b.Eave, -1, 0);
                    W(a1, -hw, a1, hw, yBase, b.Eave, 1, 0);
                }
                ridge = b.Eave + hw * k;
                // Gable ends and the two slopes (eaves overhang, a small verge).
                {
                    if (across) { Gable2(Q(a0, b.Eave, -hw), Q(a0, b.Eave, hw), Q(a0, ridge, 0), Nn(-1, 0, 0), 2 * hw, ridge - b.Eave, b.Eave); Gable2(Q(a1, b.Eave, hw), Q(a1, b.Eave, -hw), Q(a1, ridge, 0), Nn(1, 0, 0), 2 * hw, ridge - b.Eave, b.Eave); }
                    else { Gable(a0, hw, -hw, b.Eave, ridge, -1); Gable(a1, -hw, hw, b.Eave, ridge, 1); }
                }
                float v = 0.25f, o2 = Over, ye = b.Eave - o2 * k;
                var up2 = Nn(0, 1, 0);
                RoofPlane(Q(a0 - v, ye, -hw - o2), Q(a1 + v, ye, -hw - o2), Q(a1 + v, ridge, 0), Q(a0 - v, ridge, 0), up2);
                RoofPlane(Q(a1 + v, ye, hw + o2), Q(a0 - v, ye, hw + o2), Q(a0 - v, ridge, 0), Q(a1 + v, ridge, 0), up2);
            }

            void Gable2(float3 a, float3 b, float3 r, float3 n, float len, float rise, float yE)
            {
                B.P1 = new float4(WallCode(false, false), trimRgb, yE, rise);
                B.P2 = new half4((half)3.2f, (half)0f, (half)len, (half)(-1f));
                Tri(a, b, r, new float2(0, yE), new float2(len, yE), new float2(len * 0.5f, yE + rise), n, wall);
            }

            /// <summary>The half-round apse at <paramref name="x"/> (the choir's east wall), its cone roof and the round tower on it.</summary>
            void Apse(float x)
            {
                int seg = lod == 0 ? 10 : lod == 1 ? 6 : 4;
                float R = s.ApseR, yE = s.ApseEave;
                float rT = s.ApseTowerR > 0 && lod < 2 ? s.ApseTowerR : 0;
                float k = math.tan(math.radians(45));
                float yRoofTop = rT > 0 ? yE + (R - rT) * k : yE + R * 1.2f;
                for (int i = 0; i < seg; i++)
                {
                    float t0 = -math.PI / 2 + math.PI * i / seg, t1 = -math.PI / 2 + math.PI * (i + 1) / seg, tm = (t0 + t1) * 0.5f;
                    float x0 = x + R * math.cos(t0), z0 = R * math.sin(t0), x1 = x + R * math.cos(t1), z1 = R * math.sin(t1);
                    Wall(x0, z0, x1, z1, foot, yE, math.cos(tm), math.sin(tm));
                    float Ro = R + Over;
                    var e0 = P(x + Ro * math.cos(t0), yE - Over * k, Ro * math.sin(t0));
                    var e1 = P(x + Ro * math.cos(t1), yE - Over * k, Ro * math.sin(t1));
                    if (rT > 0)
                    {
                        RoofPlane(e0, e1, P(x + rT * math.cos(t1), yRoofTop, rT * math.sin(t1)), P(x + rT * math.cos(t0), yRoofTop, rT * math.sin(t0)), N(0, 1, 0));
                        Wall(x + rT * math.cos(t0), rT * math.sin(t0), x + rT * math.cos(t1), rT * math.sin(t1), yRoofTop - 0.3f, s.ApseTowerTop, math.cos(tm), math.sin(tm), shingle: true);
                        float Rc = rT + 0.15f;
                        var c0 = P(x + Rc * math.cos(t0), s.ApseTowerTop, Rc * math.sin(t0));
                        var c1 = P(x + Rc * math.cos(t1), s.ApseTowerTop, Rc * math.sin(t1));
                        var apex = P(x, s.ApseTowerTop + s.ApseCap, 0);
                        RoofPlane(c0, c1, apex, apex, N(0, 1, 0));
                    }
                    else
                    {
                        var apex = P(x, yRoofTop, 0);
                        RoofPlane(e0, e1, apex, apex, N(0, 1, 0));
                    }
                }
            }

            /// <summary>
            /// The svalgang: a lean-to shed along each chosen side of the nave (and the choir), its outer wall an arcade (House.shader
            /// window style 3) or closed; on the west across the nave's end; on the east across the choir's (or the apse's) end.
            /// </summary>
            void Gallery()
            {
                float gd = s.Gallery, ye = s.GalleryEave, k = math.tan(math.radians(32)), yTop = ye + gd * k;
                void ShedX(float x0, float x1, float zw, float side)   // along the axis on the north (side 1) or south (−1) wall zw
                {
                    float zo = zw + side * gd;
                    if (side > 0) Wall(x1, zo, x0, zo, foot, ye, 0, 1, arcade: s.Arcade);
                    else Wall(x0, zo, x1, zo, foot, ye, 0, -1, arcade: s.Arcade);
                    var up = N(0, 1, 0);
                    float zoo = zo + side * Over;
                    if (side > 0) RoofPlane(P(x1, ye - Over * k, zoo), P(x0, ye - Over * k, zoo), P(x0, yTop, zw), P(x1, yTop, zw), up);
                    else RoofPlane(P(x0, ye - Over * k, zoo), P(x1, ye - Over * k, zoo), P(x1, yTop, zw), P(x0, yTop, zw), up);
                    // Closed ends.
                    EndQuad(x0, zw, zo, ye, yTop, -1);
                    EndQuad(x1, zw, zo, ye, yTop, 1);
                }
                void ShedZ(float z0, float z1, float xw, float side)   // across the axis at the west (side −1) or east (1) wall xw
                {
                    float xo = xw + side * gd;
                    if (side < 0) Wall(xo, z1, xo, z0, foot, ye, -1, 0, arcade: s.Arcade);
                    else Wall(xo, z0, xo, z1, foot, ye, 1, 0, arcade: s.Arcade);
                    float xoo = xo + side * Over;
                    var up = N(0, 1, 0);
                    if (side < 0) RoofPlane(P(xoo, ye - Over * k, z1), P(xoo, ye - Over * k, z0), P(xw, yTop, z0), P(xw, yTop, z1), up);
                    else RoofPlane(P(xoo, ye - Over * k, z0), P(xoo, ye - Over * k, z1), P(xw, yTop, z1), P(xw, yTop, z0), up);
                }
                void EndQuad(float x, float zw, float zo, float yE, float yT, float nx)
                {
                    float len = math.abs(zo - zw);
                    B.P1 = new float4(WallCode(false, false), trimRgb, yE, 0);
                    B.P2 = new half4((half)3.2f, (half)0f, (half)len, (half)(-1f));
                    Quad(P(x, foot, zw), P(x, foot, zo), P(x, yE, zo), P(x, yT, zw), new float2(0, foot), new float2(len, foot), new float2(len, yE), new float2(0, yT), N(nx, 0, 0), wall);
                }
                var n = s.Nave; var ch = s.Choir;
                bool hasN = n.Valid, hasC = ch.Valid;
                float nhw = hasN ? n.Width * 0.5f : 0, chw = hasC ? ch.Width * 0.5f : 0;
                float west = hasN ? n.X0 : ch.X0;
                float eastEnd = hasC ? ch.X1 + s.ApseR : n.X1 + s.ApseR;
                bool sideN = (s.GallerySides & StaveChurchSpec.N) != 0, sideS = (s.GallerySides & StaveChurchSpec.S) != 0;
                bool sideW = (s.GallerySides & StaveChurchSpec.W) != 0, sideE = (s.GallerySides & StaveChurchSpec.E) != 0;
                float wx0 = sideW ? west - gd : west;
                // Transept arms interrupt the side galleries.
                float tx0 = s.Transept.Valid ? s.Transept.X0 : float.NaN, tx1 = s.Transept.Valid ? s.Transept.X1 : float.NaN;
                void Side(float x0, float x1, float zw, float side)
                {
                    if (x1 - x0 < 0.3f) return;
                    if (!float.IsNaN(tx0) && x0 < tx1 && x1 > tx0) { if (tx0 - x0 > 0.3f) ShedX(x0, tx0, zw, side); if (x1 - tx1 > 0.3f) ShedX(tx1, x1, zw, side); return; }
                    ShedX(x0, x1, zw, side);
                }
                if (hasN)
                {
                    float nx1 = hasC ? n.X1 : n.X1 + (sideE ? gd : 0);
                    if (sideN) Side(wx0, nx1, nhw, 1);
                    if (sideS) Side(wx0, nx1, -nhw, -1);
                    if (sideW) ShedZ(-nhw - (sideS ? gd : 0), nhw + (sideN ? gd : 0), n.X0, -1);
                }
                if (hasC)
                {
                    float cx1 = eastEnd;
                    float cx0 = hasN ? n.X1 : ch.X0 - (sideW ? gd : 0);
                    if (sideN) Side(cx0, cx1, chw, 1);
                    if (sideS) Side(cx0, cx1, -chw, -1);
                    if (sideE) ShedZ(-chw - (sideS ? gd : 0), chw + (sideN ? gd : 0), eastEnd, 1);
                }
                else if (sideE && hasN) ShedZ(-nhw - (sideS ? gd : 0), nhw + (sideN ? gd : 0), eastEnd, 1);
            }

            /// <summary>A ridge turret or tower: one or two stages (4 or 8 sides), a skirt roof between them, the cap.</summary>
            void Turret(StaveTurret t, float y0)
            {
                int sides = lod == 2 ? 4 : math.max((int)t.Sides, 4);
                var col = t.Rgb != 0 ? Hex(t.Rgb) : wall;
                Color32? capCol = t.CapRgb != 0 ? Hex(t.CapRgb) : (Color32?)null;
                float r1 = t.Side * 0.5f;
                float y1 = (t.FromGround ? 0 : y0 + 0.6f) + t.Stage1;
                Prism(t.X, r1, sides, y0, y1, col, arcadeTop: lod < 2);
                float top = y1, r = r1;
                if (t.Side2 > 0.1f && t.Stage2 > 0.1f)
                {
                    float r2 = t.Side2 * 0.5f, ys = y1 + (r1 - r2) * 0.8f;
                    Frustum(t.X, r1 + 0.25f, y1 - 0.2f, r2, ys, sides, capCol);
                    Prism(t.X, r2, sides, ys - 0.2f, ys + t.Stage2, col, arcadeTop: lod < 2);
                    top = ys + t.Stage2; r = r2;
                }
                float rc = r + 0.2f;
                switch (t.Kind)
                {
                    case TurretCap.Onion:
                    {
                        // A bulb over a neck, then a slender spike: a lathe of a few rings.
                        float[] rr = { rc, r * 1.25f, r * 0.9f, r * 0.25f, 0.06f };
                        float[] yy = { top, top + t.Cap * 0.12f, top + t.Cap * 0.3f, top + t.Cap * 0.42f, top + t.Cap };
                        for (int i = 0; i + 1 < rr.Length; i++) Frustum(t.X, rr[i], yy[i], rr[i + 1], yy[i + 1], math.max(sides, 8), capCol);
                        break;
                    }
                    default:
                        Frustum(t.X, rc, top, 0, top + t.Cap, t.Kind == TurretCap.Cone ? math.max(sides, 8) : sides, capCol);
                        break;
                }
                if (lod == 0 && s.Crosses) Cross(t.X, 0, top + t.Cap, 0.9f);
            }

            void Prism(float x, float r, int sides, float y0, float y1, Color32 col, bool arcadeTop)
            {
                float rr = r / math.cos(math.PI / sides);   // corner radius of a polygon with apothem r
                for (int i = 0; i < sides; i++)
                {
                    float t0 = math.PI / sides + 2 * math.PI * i / sides, t1 = t0 + 2 * math.PI / sides, tm = (t0 + t1) * 0.5f;
                    Wall(x + rr * math.cos(t0), rr * math.sin(t0), x + rr * math.cos(t1), rr * math.sin(t1), y0, y1, math.cos(tm), math.sin(tm), arcade: arcadeTop, col: col);
                }
            }

            /// <summary>A cone or frustum roof (rings of <paramref name="sides"/>), from radius r0 at y0 to r1 at y1 (r1 = 0: apex).</summary>
            void Frustum(float x, float r0, float y0, float r1, float y1, int sides, Color32? col = null)
            {
                float c0 = 1 / math.cos(math.PI / sides);
                for (int i = 0; i < sides; i++)
                {
                    float t0 = math.PI / sides + 2 * math.PI * i / sides, t1 = t0 + 2 * math.PI / sides;
                    var e0 = P(x + r0 * c0 * math.cos(t0), y0, r0 * c0 * math.sin(t0));
                    var e1 = P(x + r0 * c0 * math.cos(t1), y0, r0 * c0 * math.sin(t1));
                    var u0 = P(x + r1 * c0 * math.cos(t0), y1, r1 * c0 * math.sin(t0));
                    var u1 = P(x + r1 * c0 * math.cos(t1), y1, r1 * c0 * math.sin(t1));
                    RoofPlane(e0, e1, u1, u0, N(0, 1, 0), col);
                }
            }

            /// <summary>The pierced ridge crest: a thin board along the ridge, both faces.</summary>
            void Crest(float x0, float x1, float y)
            {
                float hgt = 0.45f;
                B.P1 = new float4(WallCode(false, false), trimRgb, y + hgt, 0);
                B.P2 = new half4((half)3.2f, (half)0f, (half)(x1 - x0), (half)(-1f));
                float len = x1 - x0;
                Quad(P(x0, y, 0.03f), P(x1, y, 0.03f), P(x1, y + hgt, 0.03f), P(x0, y + hgt, 0.03f), new float2(0, y), new float2(len, y), new float2(len, y + hgt), new float2(0, y + hgt), N(0, 0, 1), wall);
                Quad(P(x1, y, -0.03f), P(x0, y, -0.03f), P(x0, y + hgt, -0.03f), P(x1, y + hgt, -0.03f), new float2(0, y), new float2(len, y), new float2(len, y + hgt), new float2(0, y + hgt), N(0, 0, -1), wall);
            }

            /// <summary>The ridge ends at x0 (west) and x1 (east): dragon heads (<paramref name="dragons"/> each, outward), else a cross.</summary>
            void Ends(float x0, float x1, float ridge, int dragons, bool west)
            {
                if (!float.IsNaN(x0))
                {
                    if (dragons > 0) Dragons(x0, ridge, -1, dragons);
                    else if (s.Crosses && !s.TurnedSpires) Cross(x0, 0, ridge, 1.0f);
                }
                if (dragons > 0) Dragons(x1, ridge, 1, dragons);
                else if (s.Crosses && !s.TurnedSpires) Cross(x1, 0, ridge, 1.0f);
            }

            /// <summary>
            /// Dragon heads at a gable top: a tapering four-sided neck curving out and up from the ridge end, the snout tipped down (Borgund,
            /// Lom; Schirmer's drawing). Two at an end splay ±22° across the ridge.
            /// </summary>
            void Dragons(float x, float ridge, float dirX, int count)
            {
                float2[] path = { new float2(-0.2f, -0.15f), new float2(0.3f, 0.35f), new float2(0.75f, 0.85f), new float2(1.25f, 1.1f), new float2(1.75f, 0.95f) };
                float[] th = { 0.26f, 0.22f, 0.18f, 0.15f, 0.09f };
                for (int d = 0; d < count; d++)
                {
                    float splay = count == 1 ? 0 : (d == 0 ? -1 : 1) * math.radians(22);
                    float2 dir = new float2(dirX * math.cos(splay), math.sin(splay));
                    var ring0 = new float3[4]; var ring1 = new float3[4];
                    for (int i = 0; i + 1 < path.Length; i++)
                    {
                        for (int k = 0; k < 2; k++)
                        {
                            var p = path[i + k]; float hth = th[i + k] * 0.5f;
                            float px = x + dir.x * p.x, pz = dir.y * p.x;
                            var side = new float2(-dir.y, dir.x) * hth;
                            var r = k == 0 ? ring0 : ring1;
                            r[0] = P(px + side.x, ridge + p.y - hth, pz + side.y); r[1] = P(px - side.x, ridge + p.y - hth, pz - side.y);
                            r[2] = P(px - side.x, ridge + p.y + hth, pz - side.y); r[3] = P(px + side.x, ridge + p.y + hth, pz + side.y);
                        }
                        B.P1 = new float4(WallCode(false, false), trimRgb, 99, 0);
                        B.P2 = new half4((half)3.2f, (half)0f, (half)1f, (half)(-1f));
                        for (int f = 0; f < 4; f++)
                        {
                            var a = ring0[f]; var b = ring0[(f + 1) % 4]; var b1 = ring1[(f + 1) % 4]; var a1 = ring1[f];
                            var cen = (ring0[0] + ring0[2]) * 0.5f;
                            Quad(a, b, b1, a1, new float2(0, 0), new float2(0.2f, 0), new float2(0.2f, 0.5f), new float2(0, 0.5f), math.normalizesafe((a + b) * 0.5f - cen), wall);
                        }
                    }
                }
            }

            void Cross(float x, float z, float y, float h)
            {
                var col = wall;
                Stick(x, z, y, y + h, 0.05f, col);
                // The arm: a short horizontal bar across the axis at 2/3 of the height.
                float ya = y + h * 0.62f, wdt = h * 0.3f;
                B.P1 = new float4(WallCode(false, false), trimRgb, 99, 0);
                B.P2 = new half4((half)3.2f, (half)0f, (half)1f, (half)(-1f));
                Quad(P(x + 0.04f, ya - 0.05f, z - wdt), P(x + 0.04f, ya - 0.05f, z + wdt), P(x + 0.04f, ya + 0.05f, z + wdt), P(x + 0.04f, ya + 0.05f, z - wdt), default, default, default, default, N(1, 0, 0), col);
                Quad(P(x - 0.04f, ya - 0.05f, z + wdt), P(x - 0.04f, ya - 0.05f, z - wdt), P(x - 0.04f, ya + 0.05f, z - wdt), P(x - 0.04f, ya + 0.05f, z + wdt), default, default, default, default, N(-1, 0, 0), col);
            }

            void Stick(float x, float z, float y0, float y1, float r, Color32 col)
            {
                for (int i = 0; i < 4; i++)
                {
                    float t0 = math.PI / 4 + i * math.PI / 2, t1 = t0 + math.PI / 2, tm = (t0 + t1) * 0.5f;
                    Wall(x + r * math.cos(t0) * 1.414f, z + r * math.sin(t0) * 1.414f, x + r * math.cos(t1) * 1.414f, z + r * math.sin(t1) * 1.414f, y0, y1, math.cos(tm), math.sin(tm), col: col);
                }
            }

            /// <summary>A turned spire (dreid spir) on a gable top: a slender six-sided spike (Uvdal, Nore).</summary>
            void TurnedSpire(float x, float z, float y)
            {
                if (z == 0) Frustum(x, 0.14f, y - 0.2f, 0, y + 1.6f, 6);
                else
                {
                    // A transept's gable top: z is the gable's across-axis position.
                    float c0 = 1 / math.cos(math.PI / 6);
                    for (int i = 0; i < 6; i++)
                    {
                        float t0 = math.PI / 6 + 2 * math.PI * i / 6, t1 = t0 + 2 * math.PI / 6;
                        RoofPlane(P(x + 0.14f * c0 * math.cos(t0), y - 0.2f, z + 0.14f * c0 * math.sin(t0)), P(x + 0.14f * c0 * math.cos(t1), y - 0.2f, z + 0.14f * c0 * math.sin(t1)), P(x, y + 1.6f, z), P(x, y + 1.6f, z), N(0, 1, 0));
                    }
                }
            }
        }
    }
}
