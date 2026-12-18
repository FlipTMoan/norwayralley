using System;
using System.Collections.Generic;
using Clipper2Lib;
using Rally.Core;
using Rally.Geo;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.World
{
    /// <summary>What the sports layer reads of the world: the map features of a point's coarse tile, the roads, the drawn ground.</summary>
    public interface ISportsWorld
    {
        /// <summary>The map features of the coarse tile under <paramref name="p"/>; null before they are in.</summary>
        Features FeaturesAt(Utm33 p);
        IRoadQuery Roads { get; }
        /// <summary>The drawn ground (m a.s.l.); NaN or 0 where nothing is loaded.</summary>
        float Ground(Utm33 p);
        /// <summary>The terrain's material (Rally/TerrainClipmap: its ground-layer array and tiling, for the same snow); null when none.</summary>
        Material Terrain { get; }
    }

    /// <summary>The game's world for the sports areas (TileWorld).</summary>
    public sealed class TileSportsWorld : ISportsWorld
    {
        readonly TileWorld world;
        public TileSportsWorld(TileWorld world) { this.world = world; }
        public Features FeaturesAt(Utm33 p) => world.FeaturesAt(p);
        public IRoadQuery Roads => world.Roads;
        public float Ground(Utm33 p) => world.CarvedHeightAt(p);
        public Material Terrain => world.Style != null ? world.Style.TerrainMaterial : null;
    }

    /// <summary>
    /// Outdoor sports areas around the camera (tasks/plan_20261217_sports_areas.md; owner 2026-12-17 "the Frogner ice rink is missing"): the
    /// pitches, tracks, rinks and stadiums of bundle layer osms within <see cref="BuildRadius"/> are drawn (nearest first, one a frame while
    /// the streaming budget lasts, at least one every half second), dropped beyond <see cref="DropRadius"/>. Each is one flat grid patch
    /// (Rally/Sports, laid on the drawn ground with the roads and smaller areas on top of it cut out: <see cref="SportsMesh.Ground"/>) and
    /// one props mesh (Rally/Props): boards round rinks (bandy's only in winter), mapped floodlight masts (or four to six at the corners of a
    /// lit area with none mapped), and a simple stand at a stadium with no mapped stand. Nothing stands on a road's band. When the roads
    /// change (<see cref="IRoadQuery.Version"/>) an area whose road cut changed is built again. Scenery only: no colliders.
    /// </summary>
    public sealed class SportsLayer : IDisposable
    {
        public const float BuildRadius = 900f, DropRadius = 1100f, ShadowRadius = 160f;
        /// <summary>The road's band is cut out this much wider (m) than the carve's flat band.</summary>
        public const float RoadMargin = 0.3f;
        /// <summary>Areas over this (m²) are not drawn (a horse-racing track's whole infield, a ski stadium's hillside).</summary>
        public const double MaxArea = 120000;
        /// <summary>The A/B switch (&amp;sports=0 in the browser, the survey's "before").</summary>
        public static bool Enabled = true;
        /// <summary>Keep the drawn polygons for the survey (Editor).</summary>
        public static bool KeepDrawn;

        public sealed class Built
        {
            public SportArea A;
            public SportFrame F;
            public SportLook L;
            public Utm33 Origin;
            public GameObject Go;
            public Mesh Ground, Props;
            public MeshRenderer GroundR, PropsR;
            public long RoadHash;
            public bool Winter;
            public SportsMesh.GroundStats Stats;
            public Paths64 Drawn;
            /// <summary>Whether the drawn ground covers a point (EPSG:25833); false without <see cref="KeepDrawn"/>.</summary>
            public bool DrawnContains(double2 p) => Drawn != null && Drawn.Count > 0 && SportsMesh.DrawnContains(Drawn, Origin, p);
            /// <summary>The drawn ground's box (min E, min N, max E, max N); empty (min > max) without <see cref="KeepDrawn"/>.</summary>
            public double4 DrawnBox => Drawn != null && Drawn.Count > 0 ? SportsMesh.DrawnBox(Drawn, Origin) : new double4(1, 1, 0, 0);
            /// <summary>The roots of the props (masts, board pieces, the stand's centre), EPSG:25833, kept with <see cref="KeepDrawn"/> (the survey).</summary>
            public List<double2> Roots;
            public int Masts, LitMasts, MastsOnRoad, Stands, BoardPieces;
        }

        readonly Transform parent;
        readonly ISportsWorld world;
        readonly Material ground, props;
        readonly Dictionary<long, Built> built = new Dictionary<long, Built>();
        readonly Dictionary<long, SportArea> known = new Dictionary<long, SportArea>();
        readonly Dictionary<long, (SportFrame f, SportLook l, double area)> frames = new Dictionary<long, (SportFrame, SportLook, double)>();
        readonly Dictionary<long, Floodlight> lights = new Dictionary<long, Floodlight>();
        readonly Dictionary<long, Features> featuresOf = new Dictionary<long, Features>();
        readonly HashSet<long> dirty = new HashSet<long>();
        readonly List<long> drop = new List<long>();
        readonly List<CarveSegment> segs = new List<CarveSegment>();
        float4 season;
        int roadVersion = -1;
        float nextScan, nextForced, nextRoadCheck;
        Utm33 focus;

        public SportsLayer(Transform parent, ISportsWorld world)
        {
            this.parent = parent; this.world = world;
            var gs = Resources.Load<Shader>("Sports/Sports");
            ground = gs != null && gs.isSupported ? new Material(gs) { name = "SportsGround" } : null;
            var ps = Resources.Load<Shader>("Scenery/Props");
            props = ps != null && ps.isSupported ? new Material(ps) { name = "SportsProps" } : null;
            props?.SetVector("_Fade", new Vector4(BuildRadius * 0.65f, BuildRadius * 0.95f, 0, 0));
        }

        public IReadOnlyDictionary<long, Built> BuiltAreas => built;
        /// <summary>The areas within reach of the last scan (key: <see cref="Key"/>).</summary>
        public IReadOnlyDictionary<long, SportArea> Known => known;
        public static long Key(SportArea a) => a.Id * 2 + (a.Relation ? 1 : 0);

        /// <summary>The season's snow window (SnowCover.ShaderParams, as the shaders have it): winter boards come and go with the ice.</summary>
        public void SetSeason(float4 snowParams) => season = snowParams;

        bool WinterAt(in SportFrame f)
        {
            float h = world.Ground(new Utm33(f.Centre.x, f.Centre.y));
            return SnowCover.CoverFromParams(season, float.IsNaN(h) ? 0f : h) > 0.25f;
        }

        public (SportFrame f, SportLook l, double area) FrameOf(SportArea a)
        {
            long k = Key(a);
            if (frames.TryGetValue(k, out var v)) return v;
            var f = SportsRules.Frame(a.Outer);
            double area = a.Line ? SportsRules.Area(a.Outer) : SportsRules.Area(a.Outer);
            if (a.Line)
            {
                float w = a.Width > 0 ? a.Width : a.Lanes > 0 ? a.Lanes * SportsRules.LaneM + 0.3f : SportsRules.TrackLineWidth;
                f.HalfL += w / 2; f.HalfW += w / 2;   // the band reaches half its width outside the line
            }
            // a stadium is not drawn itself when another area lies inside it
            bool inside = false;
            if (a.Leisure == "stadium")
                foreach (var o in known.Values)
                    if (o != a && o.Leisure != "stadium" && o.Outer.Count > 0 && SportsRules.Inside(a.Outer, new double2(o.Outer[0].E, o.Outer[0].N))) { inside = true; break; }
            var look = SportsRules.Look(a, inside);
            if (area > MaxArea) look.Drawn = false;
            v = (f, look, area);
            frames[k] = v;
            return v;
        }

        static double FrameDistance(in SportFrame f, Utm33 p)
        {
            var l = f.Local(new double2(p.E, p.N));
            var q = math.max(math.abs(l) - new float2(f.HalfL, f.HalfW), 0);
            return math.length(q);
        }

        public void Update(Utm33 at, bool timed = true)
        {
            focus = at;
            if (ground == null || !Enabled) return;
            long t0 = FrameProbe.Start();
            if (!timed || Time.unscaledTime >= nextScan) { nextScan = Time.unscaledTime + 1f; Scan(); }
            drop.Clear();
            foreach (var kv in built) if (FrameDistance(kv.Value.F, focus) > DropRadius || !known.ContainsKey(kv.Key)) drop.Add(kv.Key);
            foreach (var k in drop) { Destroy(built[k]); built.Remove(k); }
            // roads changed: build again the areas whose road cut changed; the season: the winter boards
            var roads = world.Roads;
            if (roads != null && roads.Version != roadVersion && (!timed || Time.unscaledTime >= nextRoadCheck))
            {
                roadVersion = roads.Version; nextRoadCheck = Time.unscaledTime + 2f;
                foreach (var kv in built) if (RoadHash(kv.Value.A, kv.Value.F, kv.Value.Origin, null) != kv.Value.RoadHash) dirty.Add(kv.Key);
            }
            foreach (var kv in built) if (kv.Value.L.BoardsWinter && WinterAt(kv.Value.F) != kv.Value.Winter) dirty.Add(kv.Key);
            if (!timed || WorkBudget.Left || Time.unscaledTime >= nextForced)
            {
                nextForced = Time.unscaledTime + 0.5f;
                while (BuildNext() && !timed) { }
            }
            UpdateShadows();
            FrameProbe.Stop(".sports.build", t0);
        }

        static readonly int AlbedoId = Shader.PropertyToID("_Albedo"), TilingId = Shader.PropertyToID("_Tiling"), HasAlbedoId = Shader.PropertyToID("_HasAlbedo");

        /// <summary>The terrain's snow on snow-covered areas: its ground-layer array and tiling (the QUALITY preset can change the tiling).</summary>
        void FollowTerrain()
        {
            var t = world.Terrain;
            bool has = t != null && t.HasProperty(AlbedoId) && t.GetTexture(AlbedoId) != null;
            ground.SetFloat(HasAlbedoId, has ? 1f : 0f);
            if (!has) return;
            ground.SetTexture(AlbedoId, t.GetTexture(AlbedoId));
            if (t.HasProperty(TilingId)) ground.SetFloat(TilingId, t.GetFloat(TilingId));
        }

        void Scan()
        {
            FollowTerrain();
            known.Clear(); lights.Clear(); featuresOf.Clear();
            double r = BuildRadius + 300;
            int i0 = (int)math.floor((focus.E - r) / TileScheduler.CoarseSize), i1 = (int)math.floor((focus.E + r) / TileScheduler.CoarseSize);
            int j0 = (int)math.floor((focus.N - r) / TileScheduler.CoarseSize), j1 = (int)math.floor((focus.N + r) / TileScheduler.CoarseSize);
            for (int j = j0; j <= j1; j++)
                for (int i = i0; i <= i1; i++)
                {
                    var c = new Utm33((i + 0.5) * TileScheduler.CoarseSize, (j + 0.5) * TileScheduler.CoarseSize);
                    var fs = world.FeaturesAt(c);
                    if (fs == null) continue;
                    foreach (var a in fs.Sports)
                    {
                        long k = Key(a);
                        if (known.ContainsKey(k) || a.Outer.Count < 3) continue;
                        known[k] = a; featuresOf[k] = fs;
                    }
                    foreach (var m in fs.Floodlights) lights[m.Id] = m;
                }
            // the frames of areas no longer near are forgotten (memory), the rest kept
            drop.Clear();
            foreach (var k in frames.Keys) if (!known.ContainsKey(k)) drop.Add(k);
            foreach (var k in drop) frames.Remove(k);
            drop.Clear();
            foreach (var kv in known) if (FrameDistance(FrameOf(kv.Value).f, focus) > DropRadius) drop.Add(kv.Key);
            foreach (var k in drop) known.Remove(k);
        }

        bool BuildNext()
        {
            long best = 0; double bestD = double.MaxValue; bool found = false;
            foreach (var kv in known)
            {
                if (built.ContainsKey(kv.Key) && !dirty.Contains(kv.Key)) continue;
                var (f, l, _) = FrameOf(kv.Value);
                if (!l.Drawn && !SportsRules.IsStadium(kv.Value)) continue;
                double d = FrameDistance(f, focus);
                if (d > BuildRadius || d >= bestD) continue;
                best = kv.Key; bestD = d; found = true;
            }
            if (!found) return false;
            dirty.Remove(best);
            if (built.TryGetValue(best, out var old)) { Destroy(old); built.Remove(best); }
            built[best] = Build(known[best]);
            return true;
        }

        /// <summary>Every road segment near the area, as capsules (local cm, into <paramref name="cuts"/> when given); its hash.</summary>
        long RoadHash(SportArea a, in SportFrame f, Utm33 origin, Paths64 cuts)
        {
            var roads = world.Roads;
            if (roads == null) return 0;
            double r = math.length(new float2(f.HalfL, f.HalfW)) + 40;
            segs.Clear();
            roads.CollectCarveSegments(new Bounds25833(f.Centre.x - r, f.Centre.y - r, f.Centre.x + r, f.Centre.y + r), origin, segs);
            long h = 17;
            foreach (var s in segs)
            {
                if ((s.Flags & CarveSegment.Layer) != 0 || (s.Flags & RoadBody.Stream) != 0) continue;   // decks and tubes (a pitch under a bridge stays), streams
                h = h * 31 + (long)math.round(s.A.x * 10) * 7 + (long)math.round(s.A.y * 10) * 13 + (long)math.round(s.B.x * 10) * 3 + (long)math.round(s.B.y * 10) + (long)math.round(s.HalfWidth * 100);
                cuts?.Add(SportsMesh.Capsule(s.A, s.B, s.HalfWidth + RoadMargin));
            }
            return h;
        }

        /// <summary>On a drivable road's band (carriageway and shoulder, as the house and boat rules), with <paramref name="margin"/>.</summary>
        public bool OnRoad(double2 p, float margin)
            => world.Roads != null && world.Roads.Nearest(new Utm33(p.x, p.y), 40, RoadLayer.Ground, out var hit) && !hit.Tunnel
               && hit.Distance < hit.Half + RoadConstants.ShoulderOf(hit.Half) + margin;

        Built Build(SportArea a)
        {
            var (f, look, area) = FrameOf(a);
            var b = new Built { A = a, F = f, L = look, Origin = new Utm33(math.round(f.Centre.x), math.round(f.Centre.y)) };
            var go = new GameObject($"Sports {a.Leisure ?? "ice"} {a.Id}");
            go.transform.SetParent(parent, false);
            go.transform.position = FloatingOrigin.ToWorld(b.Origin, 0);
            b.Go = go;
            var cuts = new Paths64();
            b.RoadHash = RoadHash(a, f, b.Origin, cuts);
            if (look.Drawn)
            {
                // the smaller drawn areas lying over this one are cut out of it (a 7-a-side pitch on a big one, the pitch in a track's infield)
                foreach (var kv in known)
                {
                    var o = kv.Value;
                    if (o == a) continue;
                    var (of, ol, oa) = FrameOf(o);
                    if (!ol.Drawn || oa > area || (oa == area && Key(o) > Key(a))) continue;
                    if (FrameDistance(f, new Utm33(of.Centre.x, of.Centre.y)) > of.HalfL + of.HalfW) continue;
                    cuts.AddRange(SportsMesh.Outline(o, b.Origin));
                }
                float step = math.max(3f, (float)math.sqrt(area / 3000.0));
                b.Drawn = KeepDrawn ? new Paths64() : null;
                b.Ground = SportsMesh.Ground(SportsMesh.Outline(a, b.Origin), cuts, f, b.Origin, look, a.Lanes, step, out b.Stats, b.Drawn);
                if (b.Ground != null)
                {
                    b.Ground.UploadMeshData(true);   // the GPU copy only (no collider, no CPU reader)
                    var g = new GameObject("ground"); g.transform.SetParent(go.transform, false);
                    g.AddComponent<MeshFilter>().sharedMesh = b.Ground;
                    b.GroundR = g.AddComponent<MeshRenderer>(); b.GroundR.sharedMaterial = ground;
                    b.GroundR.shadowCastingMode = ShadowCastingMode.Off;
                }
            }
            BuildProps(b, area);
            return b;
        }

        void BuildProps(Built b, double area)
        {
            if (props == null) return;
            var a = b.A; var f = b.F;
            var pb = new SportsMesh.PropsBuilder();
            var o = new double2(b.Origin.E, b.Origin.N);
            if (KeepDrawn) b.Roots = new List<double2>();
            float2 L(double2 p) => (float2)(p - o);
            b.Winter = WinterAt(f);
            // boards round a rink (bandy's low ones while there is ice), off the roads
            if (b.L.Drawn && b.L.Boards > 0 && (!b.L.BoardsWinter || b.Winter))
            {
                var ring = new List<float2>(a.Outer.Count);
                foreach (var q in a.Outer) ring.Add(L(new double2(q.E, q.N)));
                if (ring.Count > 1 && math.all(ring[0] == ring[ring.Count - 1])) ring.RemoveAt(ring.Count - 1);
                int before = pb.Pieces;
                SportsMesh.Boards(pb, ring, b.L.Boards, m => { bool keep = !OnRoad(o + (double2)m, 0.3f); if (keep) b.Roots?.Add(o + (double2)m); return keep; });
                b.BoardPieces = pb.Pieces - before;
            }
            // floodlight masts: the mapped ones nearest this area; else four to six on a lit area
            var c = L(f.Centre);
            if (b.L.Drawn)
            {
                foreach (var m in lights.Values)
                {
                    if (FrameDistance(f, m.Pos) > SportsRules.MastReach || Owner(m) != Key(a)) continue;
                    if (OnRoad(new double2(m.Pos.E, m.Pos.N), 0.3f)) { b.MastsOnRoad++; continue; }
                    SportsMesh.Mast(pb, L(new double2(m.Pos.E, m.Pos.N)), m.Height > 4 ? math.min(m.Height, 45f) : 18f, c);
                    b.Roots?.Add(new double2(m.Pos.E, m.Pos.N));
                    b.Masts++;
                }
                if (b.Masts == 0 && b.MastsOnRoad == 0 && a.Lit && !HasMappedMasts(f))
                {
                    var list = new List<(double2 pos, float height)>();
                    SportsRules.LitMasts(f, area, list);
                    foreach (var (p, h) in list)
                    {
                        if (OnRoad(p, 0.5f) || InBuilding(Key(a), p) || InOtherArea(a, p)) continue;
                        SportsMesh.Mast(pb, L(p), h, c);
                        b.Roots?.Add(p);
                        b.LitMasts++;
                    }
                }
            }
            // a stand at a stadium with none mapped
            if (SportsRules.IsStadium(a) && NeedsStand(a, out var group))
            {
                if (SportsRules.Stand(group, p => StandFree(a, p), out var sc, out var outward, out var halfLen, out var depth))
                {
                    SportsMesh.Stand(pb, L(sc), outward, halfLen, depth);
                    b.Roots?.Add(sc);
                    b.Stands = 1;
                }
            }
            b.Props = pb.Build("SportsProps");
            if (b.Props == null) return;
            b.Props.UploadMeshData(true);
            var go = new GameObject("props"); go.transform.SetParent(b.Go.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = b.Props;
            b.PropsR = go.AddComponent<MeshRenderer>(); b.PropsR.sharedMaterial = props;
            b.PropsR.shadowCastingMode = ShadowCastingMode.Off;
        }

        /// <summary>The area a mapped mast belongs to: the nearest drawn one (by its frame).</summary>
        long Owner(in Floodlight m)
        {
            long best = -1; double bestD = double.MaxValue;
            foreach (var kv in known)
            {
                var (f, l, _) = FrameOf(kv.Value);
                if (!l.Drawn) continue;
                double d = FrameDistance(f, m.Pos);
                if (d < bestD) { bestD = d; best = kv.Key; }
            }
            return best;
        }

        bool HasMappedMasts(in SportFrame f)
        {
            foreach (var m in lights.Values) if (FrameDistance(f, m.Pos) <= SportsRules.MastReach) return true;
            return false;
        }

        bool InBuilding(long key, double2 p)
        {
            if (!featuresOf.TryGetValue(key, out var fs)) return false;
            foreach (var h in fs.Buildings)
            {
                if (h.Polygon.Count < 3) continue;
                var q = h.Polygon[0];
                if (math.abs(q.E - p.x) > 200 || math.abs(q.N - p.y) > 200) continue;
                if (SportsRules.Inside(h.Polygon, p)) return true;
            }
            return false;
        }

        bool InOtherArea(SportArea a, double2 p)
        {
            foreach (var o in known.Values)
            {
                if (o == a || o.Leisure == "stadium") continue;
                if (FrameOf(o).l.Drawn && SportsRules.Inside(o.Outer, p)) return true;
            }
            return false;
        }

        /// <summary>
        /// A stadium gets a stand when none is mapped: no building inside a <c>leisure=stadium</c> outline, no <c>building=grandstand | stadium</c>
        /// within 30 m; a pitch named "… stadion" inside a mapped stadium leaves it to that stadium. <paramref name="group"/>: the frame round it and
        /// every area it holds or that holds it (Frogner: the pitch and the oval round it).
        /// </summary>
        bool NeedsStand(SportArea a, out SportFrame group)
        {
            group = FrameOf(a).f;
            var c = new double2(group.Centre.x, group.Centre.y);
            var pts = new List<Utm33>(a.Outer);
            foreach (var o in known.Values)
            {
                if (o == a) continue;
                if (o.Leisure == "stadium" && a.Leisure != "stadium" && SportsRules.Inside(o.Outer, c)) return false;
                var oc = FrameOf(o).f.Centre;
                if (SportsRules.Inside(a.Outer, oc) || SportsRules.Inside(o.Outer, c)) pts.AddRange(o.Outer);
            }
            group = SportsRules.Frame(pts);
            if (!featuresOf.TryGetValue(Key(a), out var fs)) return false;
            foreach (var h in fs.Buildings)
            {
                if (h.Polygon.Count < 3) continue;
                var q = h.Polygon[0];
                if (FrameDistance(group, q) > 60) continue;
                string kind = h.Tags != null && h.Tags.TryGetValue("building", out var v) ? v : null;
                double2 hc = default; foreach (var p in h.Polygon) hc += new double2(p.E, p.N); hc /= h.Polygon.Count;
                if ((kind == "grandstand" || kind == "stadium") && FrameDistance(group, new Utm33(hc.x, hc.y)) <= 30) return false;
                if (a.Leisure == "stadium" && SportsRules.Inside(a.Outer, hc)) return false;
            }
            return true;
        }

        bool StandFree(SportArea a, double2 p)
        {
            if (OnRoad(p, 1f) || InBuilding(Key(a), p)) return false;
            foreach (var o in known.Values)
            {
                if (o.Leisure == "stadium") continue;
                if (FrameOf(o).l.Drawn && SportsRules.Inside(o.Outer, p)) return false;
            }
            return world.FeaturesAt(new Utm33(p.x, p.y)) != null;
        }

        void UpdateShadows()
        {
            foreach (var b in built.Values)
                if (b.PropsR != null)
                    b.PropsR.shadowCastingMode = FrameDistance(b.F, focus) < ShadowRadius ? ShadowCastingMode.On : ShadowCastingMode.Off;
        }

        /// <summary>The layer's memory: meshes (GPU bytes, estimated from the vertex formats: ground 12 + 16 + 16 B, props 12 + 12 + 4 + 16 B, 16-bit indices).</summary>
        public (int areas, int groundVerts, int propVerts, long bytes) Memory()
        {
            int gv = 0, pv = 0; long bytes = 0;
            foreach (var b in built.Values)
            {
                if (b.Ground != null) { gv += b.Ground.vertexCount; bytes += b.Ground.vertexCount * 44L + b.Stats.Triangles * 6L; }
                if (b.Props != null) { pv += b.Props.vertexCount; bytes += b.Props.vertexCount * 44L + b.Props.vertexCount * 3L; }
            }
            return (built.Count, gv, pv, bytes);
        }

        static void Destroy(Built b)
        {
            if (b.Ground != null) RallyObjects.Destroy(b.Ground);
            if (b.Props != null) RallyObjects.Destroy(b.Props);
            if (b.Go != null) RallyObjects.Destroy(b.Go);
        }

        public void Dispose()
        {
            foreach (var b in built.Values) Destroy(b);
            built.Clear(); known.Clear(); frames.Clear();
            if (ground != null) RallyObjects.Destroy(ground);
            if (props != null) RallyObjects.Destroy(props);
        }
    }
}
