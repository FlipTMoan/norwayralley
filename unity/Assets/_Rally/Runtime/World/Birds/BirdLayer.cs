using System;
using System.Collections.Generic;
using Rally.Core;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.World
{
    /// <summary>What the birds read from the world (TileBirdWorld in the game, a made-up world in the tests).</summary>
    public interface IBirdWorld
    {
        /// <summary>The coarse tile's map data (cover, water, houses) is in.</summary>
        bool Ready(Utm33 p);
        /// <summary>The 1 m ground is in there: heights and shores differ a little from the coarse tile's.</summary>
        bool Fine(Utm33 p) => true;
        /// <summary>What a bird stands on: the drawn top (road, deck, ground; the ground over a tunnel); NaN unknown.</summary>
        float Top(Utm33 p);
        /// <summary>Natural ground a.s.l. (the loaded tile's DTM); NaN unknown.</summary>
        float Natural(Utm33 p);
        /// <summary>1 the sea, 0 not, −1 unknown (the loaded tile's DTM; beyond it the bioclimate map's coast).</summary>
        int Sea(Utm33 p);
        /// <summary>1 above the tree line by the bioclimate zones (alpine), 0 below it, −1 not mapped (sea, abroad).</summary>
        int Alpine(Utm33 p);
        /// <summary>Over the sea, a lake or a river.</summary>
        bool Wet(Utm33 p);
        /// <summary>Open water a duck or gull can sit on (not a frozen lake): its surface height and whether it is the sea.</summary>
        bool OpenWater(Utm33 p, out float surface, out bool sea);
        float TreeLine(Utm33 p);
        /// <summary>Crown cover 0..1 and whether OSM maps fields / meadow there.</summary>
        float Forest(Utm33 p, out bool field);
        /// <summary>What grows there: LandcoverSplat's species (none, spruce, pine, deciduous).</summary>
        int Stand(Utm33 p);
        /// <summary>LandcoverSplat's class there (field, wetland, scrub …).</summary>
        int Cls(Utm33 p) => LandcoverSplat.Open;
        /// <summary>Houses with their centre in the 128 m cell (cx, cy) and their footprint area (m²); false while unknown.</summary>
        bool HouseCell(long cx, long cy, out int count, out float area);
        bool InHouse(Utm33 p, float margin);
        /// <summary>The highest roof (m a.s.l.) of the houses that touch a ring of a radius and half width round a point; float.MinValue without any.</summary>
        float RoofsOnRing(Utm33 centre, float radius, float half);
        /// <summary>On a road or a bridge deck, its shoulders included.</summary>
        bool OnRoad(Utm33 p);
        /// <summary>On a road's carriageway: the unit vector toward the nearer verge and the metres to just past it.</summary>
        bool OnCarriageway(Utm33 p, out double2 toVerge, out float metres);
        /// <summary>The nearest real tree within <paramref name="radius"/>: trunk (EPSG:25833), ground, height and crown radius at ~60 % of its height; <paramref name="broadleaf"/>: only a broadleaf tree.</summary>
        bool Tree(Utm33 p, float radius, out double2 trunk, out float groundY, out float height, out float crown, bool broadleaf = false);
    }

    /// <summary>Counts for the log, the survey and the tests.</summary>
    public sealed class BirdStats
    {
        public readonly int[] Groups = new int[BirdRules.SpeciesCount], Birds = new int[BirdRules.SpeciesCount], Drawn = new int[BirdRules.SpeciesCount];
        public int Cells, Unplaced, Flushes, Hops;
        /// <summary>Of the groups and birds, those a bird watching site added.</summary>
        public int PlaceGroups, PlaceBirds;
        /// <summary>Cells planned inside a protected area, by <see cref="ReserveKind"/>.</summary>
        public readonly int[] ReserveCells = new int[7];
        public override string ToString()
        {
            var sb = new System.Text.StringBuilder();
            sb.Append($"{Cells} cells");
            for (int k = 1; k < ReserveCells.Length; k++)
                if (ReserveCells[k] > 0) sb.Append($" ({ReserveCells[k]} in a {NatureReserve.Name((ReserveKind)k)})");
            for (int k = 0; k < BirdRules.SpeciesCount; k++)
                if (Groups[k] > 0) sb.Append($", {BirdRules.Name((BirdSpecies)k)} {Groups[k]} groups / {Birds[k]} birds");
            if (PlaceGroups > 0) sb.Append($"; of these the bird watching site's {PlaceGroups} groups / {PlaceBirds} birds");
            sb.Append($"; unplaced {Unplaced}, take-offs {Flushes}, hops off the road {Hops}");
            return sb.ToString();
        }
    }

    /// <summary>
    /// The birds around the camera (tasks/plan_20261217_birds.md). 128 m cells within <see cref="PlanRadius"/> are planned from
    /// their place (BirdRules.PlanCell: the cell's houses, cover, crown, height, the sea) and the scene's date, nearest first, one or
    /// two a frame within the streaming budget; 2 km cells get a soaring eagle for a 30 min slot of the scene clock now and then
    /// (BirdRules.PlanEagle). Ground flocks peck and take off from the car (crows on the carriageway may hop to the verge), perched
    /// birds sit in real trees, gulls float on the sea or glide, flocks loop over their cell, eagles circle high and drift in and
    /// out. Drawn instanced per species and wing pose (Rally/Boats), at most <see cref="MaxDrawn"/> (NEAR <see cref="NearMaxDrawn"/>),
    /// nearest cells first, each species within its own reach. Scenery only: no colliders, no GameObjects. Positions follow from the
    /// cell, the day and the scene clock, so a friends room sees the same birds; the take-offs are each player's own.
    /// </summary>
    public sealed partial class BirdLayer : IDisposable
    {
        public const float PlanRadius = 480f, NearPlanRadius = 350f, Drop = 200f;
        public const int MaxDrawn = 160, NearMaxDrawn = 70;
        /// <summary>A group with no place is tried again at this many visits of its cell (one cell a frame: about a minute).</summary>
        const int WaitVisits = 60;
        /// <summary>Models (species × pose) kept in memory at most: the ones longest out of sight go first and are built again when needed.</summary>
        public const int MaxMeshes = 64;
        /// <summary>Building new models stops for the frame after this long (ms); the rest follow in the next frames, so a new place is no hitch.</summary>
        public const double BuildMs = 0.7;

        internal struct Member
        {
            public double2 Pos, From, To;
            public float Y, FromY, ToY, Yaw, Phase, FlushT, Dur, Lift;
            public bool Gone;
        }

        internal sealed class Group
        {
            public BirdGroup G;
            public BirdMode Mode;
            public double2 Anchor;
            public float AnchorY, LoopR, LoopH, LoopW;
            public Member[] M;
        }

        sealed class Cell
        {
            public long Cx, Cy;
            public BirdSite Site;
            /// <summary>How much of the map was in when the site was read (<see cref="SeenByCell"/>).</summary>
            public int Seen;
            public BirdHabitat Habitat;
            public readonly List<Group> Groups = new List<Group>();
            /// <summary>Planned, but there was no place for them (yet: a tile's trees are scattered after its water and houses); tried again at the cell's next visits.</summary>
            public readonly List<BirdGroup> Waiting = new List<BirdGroup>();
            public int Tries;
            /// <summary>Its birds that are heard but not seen (BirdLayer.Song); null until one listens.</summary>
            public List<BirdGroup> Unseen;
        }

        sealed class EagleCell
        {
            public long Cx, Cy, Slot = long.MinValue;
            public int Seen;
            public BirdSite Site;
            public float TopY;
            public bool Has;
            public EaglePlan Plan;
        }

        readonly IBirdWorld world;
        readonly Material material;
        readonly Dictionary<long, Cell> cells = new Dictionary<long, Cell>();
        readonly Dictionary<long, EagleCell> eagles = new Dictionary<long, EagleCell>();
        readonly Dictionary<long, (float distance, int seen)> seaCache = new Dictionary<long, (float, int)>();
        readonly List<long> drop = new List<long>();
        readonly List<BirdGroup> planned = new List<BirdGroup>();
        readonly Mesh[] meshes = new Mesh[BirdRules.SpeciesCount * BirdMesh.Poses];
        readonly int[] meshUsed = new int[BirdRules.SpeciesCount * BirdMesh.Poses];
        int meshCount, drawCount;
        double buildMs;
        readonly List<Matrix4x4>[] batches = new List<Matrix4x4>[BirdRules.SpeciesCount * BirdMesh.Poses];
        static int2[] offsets;
        DateTime date; bool dateSet;
        int resnap;
        float nextForced;

        /// <summary>NEAR detail range (the phone budget): a smaller plan radius, fewer birds, shorter reach for all but the eagles.</summary>
        public bool Near;
        /// <summary>The link's <c>&amp;birds=N</c>: N times the rates (review shots); 1 in the game.</summary>
        public float Density = 1f;
        /// <summary>QUALITY's bird share (QualityLadder.BirdShare): 0.5 draws half the groups (by seed) and half as many birds at most.</summary>
        public float Share = 1f;

        /// <summary>Birds drawn at most: <see cref="MaxDrawn"/> (NEAR <see cref="NearMaxDrawn"/>) times the share.</summary>
        public static int DrawCap(bool near, float share) => (int)((near ? NearMaxDrawn : MaxDrawn) * math.clamp(share, 0f, 1f));

        /// <summary>
        /// The protected area at (lat, lon) (the game: Actors/WildlifeAreas.Reserve on the wildlife bundle); null: none anywhere. A
        /// reserve multiplies its guilds' rates (Core/NatureReserve); the draw cap stays, nearest first.
        /// </summary>
        public Func<double, double, ReserveKind> ReserveAt;
        /// <summary>The bundle's protected areas are loaded; they may come after the first cells are planned (null: nothing to wait for).</summary>
        public Func<bool> ReservesIn;
        public readonly BirdStats Stats = new BirdStats();
        public int DrawnLast { get; private set; }
        public int BatchesLast { get; private set; }
        /// <summary>Where the eagles were drawn last frame (world space; review shots).</summary>
        public readonly List<float3> EaglesDrawn = new List<float3>();
        readonly List<BirdSpecies> eagleKinds = new List<BirdSpecies>();

        public BirdLayer(IBirdWorld world)
        {
            this.world = world;
            // Lit vertex colour, instanced, fog: the boats' material asset (Rally/Boats, instancing on: see BoatLayer) fits the birds as it is.
            var m = Resources.Load<Material>("Boats/Boats");
            material = m != null && m.shader.isSupported ? new Material(m) { name = "Birds" } : null;
            for (int i = 0; i < batches.Length; i++) batches[i] = new List<Matrix4x4>();
            if (offsets == null)
            {
                int n = (int)math.ceil(PlanRadius / BirdRules.Cell) + 1;
                var l = new List<int2>();
                for (int j = -n; j <= n; j++) for (int i = -n; i <= n; i++) l.Add(new int2(i, j));
                l.Sort((a, b) => math.lengthsq(a).CompareTo(math.lengthsq(b)));
                offsets = l.ToArray();
            }
        }

        static long Key(long cx, long cy) => (cx << 32) ^ (cy & 0xFFFFFFFFL);
        static long CellOf(double v, float size) => (long)math.floor(v / size);

        public int CellCount => cells.Count;
        /// <summary>Models (species × pose) in memory now.</summary>
        public int ModelCount => meshCount;

        /// <summary>The scene's local date: a new day plans every cell again (the day is in the seeds).</summary>
        public void SetDate(DateTime local)
        {
            if (dateSet && local.Date == date) return;
            date = local.Date; dateSet = true;
            cells.Clear();
            RallyLog.Info($"birds: {date:yyyy-MM-dd} (arrivals, departures and winter by the place's latitude and height)");
        }

        /// <summary>
        /// Plans cells round <paramref name="focus"/> (the camera), drops far ones, sets the eagles' slot, and lets ground flocks
        /// near the car take off (<paramref name="car"/>, <paramref name="carSpeed"/> m/s). <paramref name="timed"/> false: plan
        /// every ready cell now (tests, surveys).
        /// </summary>
        public void Update(Utm33 focus, double sceneSeconds, Utm33 car, float carSpeed, bool timed = true)
        {
            if (!dateSet) return;
            float radius = Near ? NearPlanRadius : PlanRadius;
            drop.Clear();
            foreach (var kv in cells)
            {
                double dx = (kv.Value.Cx + 0.5) * BirdRules.Cell - focus.E, dy = (kv.Value.Cy + 0.5) * BirdRules.Cell - focus.N;
                if (dx * dx + dy * dy > (radius + Drop) * (radius + Drop)) drop.Add(kv.Key);
            }
            foreach (var k in drop) cells.Remove(k);
            if (cells.Count == 0 && drop.Count > 0) seaCache.Clear();
            if (seaCache.Count > 400) seaCache.Clear();
            long t0 = FrameProbe.Start();
            int budget = !timed ? int.MaxValue : WorkBudget.Left ? 2 : Time.unscaledTime >= nextForced ? 1 : 0;
            if (budget > 0 && timed) nextForced = Time.unscaledTime + 0.25f;
            long fx = CellOf(focus.E, BirdRules.Cell), fy = CellOf(focus.N, BirdRules.Cell);
            float r2 = (radius + BirdRules.Cell * 0.71f) * (radius + BirdRules.Cell * 0.71f);
            for (int i = 0; i < offsets.Length && budget > 0; i++)
            {
                var o = offsets[i];
                if (math.lengthsq((float2)o) * BirdRules.Cell * BirdRules.Cell > r2) break;
                long cx = fx + o.x, cy = fy + o.y, key = Key(cx, cy);
                if (cells.ContainsKey(key)) continue;
                if (PlanCellAt(cx, cy, key)) budget--;
            }
            Resnap();
            UpdateEagles(focus, sceneSeconds);
            Flush(car, carSpeed, sceneSeconds);
            FrameProbe.Stop(".birds.plan", t0);
        }

        /// <summary>
        /// One cell a frame, round the ring: the ground birds back onto the drawn top, which changes after they were placed when a
        /// road is graded or a carve lands later (Lofoten survey 2026-12-17: a crow 0.22 m in the air); groups where the map has changed
        /// since (<see cref="Stale"/>: a tile's trees are scattered again when its houses and roads land, water comes in; Oslo and Vardø surveys
        /// 2026-12-23) are placed again.
        /// </summary>
        void Resnap()
        {
            if (cells.Count == 0) return;
            int k = 0, pick = resnap++ % cells.Count;
            foreach (var c in cells.Values)
            {
                if (k++ != pick) continue;
                var mid = new Utm33((c.Cx + 0.5) * BirdRules.Cell, (c.Cy + 0.5) * BirdRules.Cell);
                float ground = world.Natural(mid);
                if (!float.IsNaN(ground) && (world.Wet(mid) != c.Site.Water || math.abs(ground - c.Site.GroundM) > 20f))
                {
                    // planned before the real heights or the water were in (Værøy 2026-12-23: a whole island planned as open sea): from the start
                    seaCache.Remove(Key(CellOf(mid.E, 512f), CellOf(mid.N, 512f)));
                    cells.Remove(Key(c.Cx, c.Cy));
                    break;
                }
                int seen = SeenByCell(mid);
                if (seen > c.Seen) Reread(c, mid, seen);
                if (c.Waiting.Count > 0 && c.Tries++ < WaitVisits)
                    for (int wi = c.Waiting.Count - 1; wi >= 0; wi--)
                    {
                        var late = Place(c, c.Waiting[wi]);
                        if (late == null) continue;
                        c.Groups.Add(late); Count(late); Stats.Unplaced--; c.Waiting.RemoveAt(wi);
                    }
                for (int gi = c.Groups.Count - 1; gi >= 0; gi--)
                {
                    var g = c.Groups[gi];
                    if (Stale(g))
                    {
                        var again = Place(c, g.G);
                        if (again != null) c.Groups[gi] = again; else { c.Groups.RemoveAt(gi); c.Waiting.Add(g.G); c.Tries = 0; Stats.Unplaced++; }
                        continue;
                    }
                    if (g.Mode != BirdMode.Ground) continue;
                    for (int i = 0; i < g.M.Length; i++)
                    {
                        ref var m = ref g.M[i];
                        if (m.FlushT >= 0f) continue;   // in the air: lands on the ground it reads then
                        float y = world.Top(new Utm33(m.Pos.x, m.Pos.y));
                        if (!float.IsNaN(y)) m.Y = y;
                    }
                }
                break;
            }
        }

        /// <summary>
        /// How many of the 25 map tiles round a place are in with their water and houses. A site is read as soon as its own tile is in, while its neighbours are still loading: the sea 300 m off
        /// in the next tile, the houses across the border and the land's shape may be unknown then. When more are in, it is read again (owner 2026-12-25; Reine: no sea eagles beside the sea).
        /// </summary>
        int Seen(Utm33 p)
        {
            int n = ReservesIn != null && ReservesIn() ? 1 : 0;
            for (int j = -2; j <= 2; j++) for (int i = -2; i <= 2; i++) if (world.Ready(p + new double2(i * (double)TileScheduler.CoarseSize, j * (double)TileScheduler.CoarseSize))) n++;
            return n;
        }

        void Count(Group g)
        {
            Stats.Groups[(int)g.G.Species]++; Stats.Birds[(int)g.G.Species] += g.M.Length;
            if (g.G.Place) { Stats.PlaceGroups++; Stats.PlaceBirds += g.M.Length; }
        }

        /// <summary>The same for a cell, with the 1 m ground at the 25 points where its site reads heights and water.</summary>
        int SeenByCell(Utm33 c)
        {
            int n = Seen(c);
            for (int j = -1; j <= 1; j++) for (int i = -1; i <= 1; i++) if (world.Fine(c + new double2(i * BirdRules.Cell / 3.0, j * BirdRules.Cell / 3.0))) n++;
            for (int i = 0; i < 16; i++) if (world.Fine(c + Around(i))) n++;
            return n;
        }

        /// <summary>Eight points 300 m round a cell's middle, then eight at 600 m.</summary>
        static double2 Around(int i) { float a = i * (math.PI / 4f), r = i < 8 ? 300f : 600f; return new double2(r * math.sin(a), r * math.cos(a)); }

        /// <summary>Reads a cell's site again. Groups the new site plans as before stay as they are, in the air or on the ground; only the others go or come.</summary>
        void Reread(Cell c, Utm33 mid, int seen)
        {
            if (!SiteAt(c.Cx, c.Cy, mid, out var site)) return;
            c.Seen = seen;
            if (site.Equals(c.Site)) return;
            c.Site = site; c.Habitat = BirdRules.HabitatOf(site);
            planned.Clear();
            BirdRules.PlanCell(c.Cx, c.Cy, site, date, Density, planned);
            var had = new List<Group>(c.Groups);
            Stats.Unplaced -= c.Waiting.Count; c.Groups.Clear(); c.Waiting.Clear(); c.Tries = 0; c.Unseen = null;   // those only heard too: by the facts now in
            foreach (var g in planned)
            {
                var same = had.Find(h => h.G.Seed == g.Seed && h.G.Species == g.Species && h.G.Mode == g.Mode && h.G.Count == g.Count);
                if (same == null)
                {
                    same = Place(c, g);
                    if (same == null) { c.Waiting.Add(g); Stats.Unplaced++; continue; }
                    Count(same);
                }
                c.Groups.Add(same);
            }
        }

        /// <summary>Open water of the kind a species swims on: gulls and eiders the sea, mallards and geese lakes too, divers lakes only.</summary>
        bool Swims(BirdSpecies s, Utm33 p, out float surface)
            => world.OpenWater(p, out surface, out bool sea) && (sea ? !BirdRules.LakeOnly(s) : BirdRules.FreshWater(s));

        /// <summary>The map under a placed group has changed: its tree gone, water, a house or a road where it stands, land where it swims, no way clear for its loop.</summary>
        bool Stale(Group g)
        {
            switch (g.Mode)
            {
                case BirdMode.Perched:
                    return !(world.Tree(new Utm33(g.Anchor.x, g.Anchor.y), 0.5f, out _, out float gy, out float th, out _) && math.abs(gy - g.AnchorY) < 0.3f && math.abs(th - g.LoopH) < 0.5f);
                case BirdMode.Flying:
                    return ((resnap / math.max(1, cells.Count) + (int)(g.G.Seed & 7)) & 7) == 0 && !ClearLoop(g);   // lifts the loop where something higher has landed; up to 96 heights, so each group every eighth round
                case BirdMode.Ground:
                case BirdMode.Water:
                    foreach (var m in g.M)
                    {
                        if (m.FlushT >= 0f || m.Gone || m.From.x != 0.0) continue;   // it took off: a gull may have settled on the sea
                        var p = new Utm33(m.Pos.x, m.Pos.y);
                        if (g.Mode == BirdMode.Water ? !Swims(g.G.Species, p, out float surf) || math.abs(surf - m.Y) > 0.05f : world.Wet(p) || world.InHouse(p, 0f) || (BirdRules.KeepsOffRoads(g.G.Species) && world.OnRoad(p))) return true;
                    }
                    return false;
                default: return false;
            }
        }

        bool PlanCellAt(long cx, long cy, long key)
        {
            var c = new Utm33((cx + 0.5) * BirdRules.Cell, (cy + 0.5) * BirdRules.Cell);
            if (!world.Ready(c)) return false;
            if (!SiteAt(cx, cy, c, out var site)) return false;
            var cell = new Cell { Cx = cx, Cy = cy, Site = site, Seen = SeenByCell(c), Habitat = BirdRules.HabitatOf(site) };
            planned.Clear();
            BirdRules.PlanCell(cx, cy, site, date, Density, planned);
            foreach (var g in planned)
            {
                var grp = Place(cell, g);
                if (grp == null) { cell.Waiting.Add(g); Stats.Unplaced++; continue; }
                cell.Groups.Add(grp);
                Count(grp);
            }
            cells[key] = cell;
            Stats.Cells++;
            Stats.ReserveCells[(int)site.Reserve]++;
            return true;
        }

        /// <summary>A cell's site from the world; false while its heights or houses are unknown.</summary>
        public bool SiteAt(long cx, long cy, Utm33 c, out BirdSite site)
        {
            site = default;
            float g = world.Natural(c);
            if (float.IsNaN(g)) return false;
            if (!world.HouseCell(cx, cy, out int houses, out _)) return false;
            int around = 0; float area = 0f;
            for (int j = -1; j <= 1; j++)
                for (int i = -1; i <= 1; i++)
                    if (world.HouseCell(cx + i, cy + j, out int n, out float a)) { around += n; area += a; }
            float forest = world.Forest(c, out bool field);
            int wet = 0, sea = 0;
            for (int j = -1; j <= 1; j++)
                for (int i = -1; i <= 1; i++)
                {
                    var q = c + new double2(i * BirdRules.Cell / 3.0, j * BirdRules.Cell / 3.0);
                    if (world.Wet(q)) wet++;
                    if (world.Sea(q) == 1) sea++;
                }
            var ll = Proj.ToLatLon(c);
            float hi = g, lo = g, deep = g;   // the shape of the land round it: eight heights at 300 m, eight at 600 m, those that are loaded
            for (int i = 0; i < 16; i++)
            {
                float q = world.Natural(c + Around(i));
                if (float.IsNaN(q)) continue;
                if (i < 8) { hi = math.max(hi, q); lo = math.min(lo, q); }
                deep = math.min(deep, q);
            }
            site = new BirdSite
            {
                SteepM = hi - lo, DropM = g - deep,
                WaterShare = wet / 9f, SeaShare = math.min(sea, wet) / 9f, Reserve = ReserveAt != null ? ReserveAt(ll.Lat, ll.Lon) : ReserveKind.None,
                Lat = ll.Lat, Lon = ll.Lon, GroundM = g, TreeLineM = world.TreeLine(c), SeaM = SeaDistance(c), Forest = forest,
                Houses = houses, HousesAround = around, BuiltShare = area / (9f * BirdRules.Cell * BirdRules.Cell), Field = field, Water = world.Wet(c),
            };
            return true;
        }

        static readonly float[] SeaRings = { 0f, 128f, 256f, 512f, 1024f, 1536f, 2048f, 3072f, 4096f };

        /// <summary>Distance to the sea (m) from a point, by rings of 12 samples (cached per 512 m); <see cref="BirdRules.FarSea"/> when none.</summary>
        public float SeaDistance(Utm33 p)
        {
            long k = Key(CellOf(p.E, 512f), CellOf(p.N, 512f));
            var c = new Utm33((CellOf(p.E, 512f) + 0.5) * 512.0, (CellOf(p.N, 512f) + 0.5) * 512.0);
            int seen = Seen(c);
            if (seaCache.TryGetValue(k, out var known) && known.seen >= seen) return known.distance;
            float d = BirdRules.FarSea;
            foreach (float r in SeaRings)
            {
                int n = r == 0f ? 1 : 12;
                bool found = false;
                for (int i = 0; i < n && !found; i++)
                {
                    float a = i * (2f * math.PI / 12f);
                    found = world.Sea(c + new double2(r * math.sin(a), r * math.cos(a))) == 1;
                }
                if (found) { d = math.max(0f, r - 256f); break; }
            }
            seaCache[k] = (d, seen);
            return d;
        }

        static float Scatter(BirdSpecies s) => s switch
        {
            BirdSpecies.Pigeon => 4f, _ when BirdRules.IsGull(s) => 5f, BirdSpecies.CommonScoter => 8f, BirdSpecies.Rook or BirdSpecies.Razorbill or BirdSpecies.Shag or BirdSpecies.Teal => 5f, BirdSpecies.Dunlin => 3f, BirdSpecies.KingEider or BirdSpecies.BrentGoose => 7f, BirdSpecies.LittleAuk or BirdSpecies.Coot => 4f,
            BirdSpecies.BarnacleGoose or BirdSpecies.VelvetScoter => 8f, BirdSpecies.CanadaGoose or BirdSpecies.Guillemot or BirdSpecies.TuftedDuck or BirdSpecies.Wigeon or BirdSpecies.Merganser or BirdSpecies.Goosander or BirdSpecies.MuteSwan => 5f,
            BirdSpecies.PurpleSandpiper => 2.5f, BirdSpecies.HoodedCrow => 3f,
            BirdSpecies.Raven or BirdSpecies.Goldeneye or BirdSpecies.Curlew or BirdSpecies.WoodPigeon or BirdSpecies.MeadowPipit => 4f, BirdSpecies.SnowBunting or BirdSpecies.Jackdaw or BirdSpecies.Brambling or BirdSpecies.Starling or BirdSpecies.Puffin => 5f,
            BirdSpecies.LongTailedDuck or BirdSpecies.Lapwing => 7f, BirdSpecies.PinkFootedGoose => 12f, _ => 1.8f,
        };

        /// <summary>A flying group's loop: radius and height over the ground or water (m, ranges) and speed (m/s).</summary>
        static (float r0, float r1, float h0, float h1, float v) Flight(BirdSpecies s) => s switch
        {
            BirdSpecies.Swallow => (15f, 40f, 2f, 8f, 12f),   // low, fast and tight over the fields and the water
            BirdSpecies.PinkFootedGoose => (250f, 450f, 60f, 130f, 17f),
            BirdSpecies.ArcticTern or BirdSpecies.CommonTern => (15f, 40f, 5f, 11f, 6f),
            BirdSpecies.Razorbill => (70f, 160f, 5f, 9f, 17f),
            BirdSpecies.Fulmar => (60f, 160f, 5f, 10f, 13f),
            BirdSpecies.ArcticSkua => (40f, 110f, 6f, 20f, 13f),
            BirdSpecies.SandMartin => (15f, 40f, 3f, 12f, 11f),
            BirdSpecies.ShortEaredOwl or BirdSpecies.LongEaredOwl => (40f, 90f, 4f, 10f, 6f),   // quartering low, slow beats
            BirdSpecies.EagleOwl or BirdSpecies.SnowyOwl => (60f, 140f, 6f, 18f, 9f),
            BirdSpecies.UralOwl or BirdSpecies.GreatGreyOwl => (40f, 100f, 4f, 12f, 7f),
            BirdSpecies.TengmalmsOwl => (25f, 60f, 4f, 10f, 7f),
            BirdSpecies.Peregrine => (60f, 150f, 30f, 70f, 16f),
            BirdSpecies.Woodcock => (80f, 180f, 16f, 24f, 8f),
            BirdSpecies.Snipe => (40f, 90f, 25f, 45f, 14f),
            BirdSpecies.Goldfinch or BirdSpecies.Linnet or BirdSpecies.LongTailedTit => (20f, 45f, 6f, 14f, 9f),
            BirdSpecies.Rook => (30f, 80f, 12f, 30f, 11f),
            BirdSpecies.Sparrowhawk => (40f, 90f, 10f, 35f, 11f),
            BirdSpecies.Puffin => (70f, 160f, 5f, 9f, 17f),
            BirdSpecies.Kittiwake => (30f, 90f, 8f, 25f, 10f),
            BirdSpecies.Swift => (35f, 80f, 12f, 30f, 17f),
            BirdSpecies.Starling => (35f, 80f, 14f, 30f, 14f),
            BirdSpecies.Waxwing => (25f, 60f, 10f, 20f, 12f),
            BirdSpecies.Osprey or BirdSpecies.CommonBuzzard or BirdSpecies.RoughLeggedBuzzard => (45f, 110f, 35f, 90f, 9f),
            BirdSpecies.Goshawk => (60f, 140f, 25f, 60f, 13f),
            BirdSpecies.HenHarrier => (50f, 110f, 3f, 9f, 8f),   // quartering low on raised wings
            BirdSpecies.Merlin => (40f, 110f, 4f, 14f, 15f),
            BirdSpecies.Gyrfalcon => (80f, 180f, 25f, 70f, 16f),
            BirdSpecies.Hobby => (35f, 90f, 12f, 40f, 14f),
            BirdSpecies.Gannet => (60f, 160f, 12f, 30f, 14f),
            BirdSpecies.Guillemot => (70f, 160f, 5f, 9f, 17f),
            BirdSpecies.LongTailedSkua => (40f, 100f, 6f, 20f, 11f),
            BirdSpecies.Crossbill => (30f, 80f, 14f, 30f, 12f),
            BirdSpecies.HouseMartin => (15f, 40f, 6f, 18f, 11f),
            BirdSpecies.Siskin or BirdSpecies.Redpoll or BirdSpecies.Brambling => (25f, 60f, 10f, 20f, 11f),
            BirdSpecies.Jackdaw => (30f, 80f, 12f, 30f, 11f),
            BirdSpecies.Lapwing => (20f, 45f, 7f, 16f, 9f),
            BirdSpecies.Raven => (60f, 140f, 20f, 60f, 11f),
            _ when BirdRules.Vee(s) => (250f, 450f, 40f, 110f, 15f),   // geese and cranes on the move: a wide, high sweep
            _ => (30f, 90f, 12f, 30f, BirdRules.IsGull(s) ? 8f : s == BirdSpecies.Pigeon || s == BirdSpecies.WoodPigeon ? 13f : 11f),
        };

        Group Place(Cell cell, in BirdGroup g)
        {
            var r = new RallyRandom(g.Seed);
            var origin = new double2(cell.Cx * (double)BirdRules.Cell, cell.Cy * (double)BirdRules.Cell);
            var mode = g.Mode;
            bool shore = BirdRules.Shore(g.Species) || g.Place && cell.Site.WaterShare > 0f && BirdRules.Wader(g.Species);   // a bird site's waders too
            if (g.Place) SpotsInView(cell, g, origin, ref r);
            for (int attempt = 0; attempt < (g.Place || shore || BirdRules.OverWater(g.Species) ? spots.Length : 4); attempt++)
            {
                double2 a = g.Place ? spots[attempt] : origin + (attempt == 0 ? new double2(g.U, g.V) : new double2(r.NextFloat(), r.NextFloat())) * BirdRules.Cell;
                var at = new Utm33(a.x, a.y);
                var grp = new Group { G = g, Mode = mode, Anchor = a };
                switch (mode)
                {
                    case BirdMode.Water:
                    {
                        if (!Swims(g.Species, at, out float surf)) continue;
                        grp.AnchorY = surf;
                        break;
                    }
                    case BirdMode.Hovering:
                    {
                        float y = world.Natural(at);
                        if (float.IsNaN(y) || world.Wet(at) || world.InHouse(at, 5f)) continue;   // over open ground
                        grp.AnchorY = y; grp.LoopR = 40f; grp.LoopH = r.Range(12f, 25f);
                        if (g.Species == BirdSpecies.Skylark) { grp.LoopR = 12f; grp.LoopH += 14f; }   // sings high over its field
                        break;
                    }
                    case BirdMode.Flying:
                    {
                        float y = world.Natural(at);
                        if (float.IsNaN(y)) continue;
                        grp.AnchorY = math.max(y, Water.SeaLevel);
                        if (BirdRules.OverWater(g.Species) && (!world.OpenWater(at, out _, out bool salt) || (!salt && g.Species == BirdSpecies.Puffin))) continue;
                        var (r0, r1, h0, h1, v) = Flight(g.Species);
                        grp.LoopR = r.Range(r0, r1);
                        grp.LoopH = r.Range(h0, h1);
                        grp.LoopW = (r.NextFloat() < 0.5f ? -1f : 1f) * v / grp.LoopR;
                        if (!ClearLoop(grp)) continue;
                        break;
                    }
                    case BirdMode.Perched:
                        if (!world.Tree(at, 30f, out var trunk, out float gy, out float th, out float crown, g.Species == BirdSpecies.Waxwing) || th < (g.Species == BirdSpecies.Waxwing ? 5f : 2.5f))   // a flock of waxwings needs a broadleaf tree (their rowan) with room
                        {
                            if (BirdRules.TreesOnly(g.Species)) continue;   // tits and waxwings keep to the trees
                            mode = BirdMode.Ground; attempt--; continue;   // sparrows and crows feed on the ground instead
                        }
                        grp.Anchor = trunk; grp.AnchorY = gy; grp.LoopH = th;   // the tree, for Resnap
                        grp.M = new Member[g.Count];
                        for (int i = 0; i < g.Count; i++)
                        {
                            float ang = r.Range(0f, 2f * math.PI);
                            float out_ = crown * r.Range(0.6f, 0.95f), up = 0f;
                            if (BirdRules.OnTheCrown(g.Species)) { up = r.NextFloat(); out_ = OnCrown(g.Species, crown, th, ref up); }
                            if (BirdRules.OnTrunk(g.Species))
                            {
                                out_ = 0.016f * th;   // the bark at that height
                                grp.M[i] = new Member { Pos = trunk + out_ * new double2(math.sin(ang), math.cos(ang)), Y = gy + th * math.lerp(0.1f, 0.35f, up), Yaw = ang + math.PI, Phase = r.Range(0f, 100f), FlushT = -1f };
                                continue;
                            }
                            grp.M[i] = new Member
                            {
                                Pos = trunk + out_ * new double2(math.sin(ang), math.cos(ang)), Y = gy + th * (up > 0f ? up : r.Range(0.45f, 0.85f)),
                                Yaw = r.Range(0f, 2f * math.PI), Phase = r.Range(0f, 100f), FlushT = -1f,
                            };
                        }
                        return grp;
                    default:   // ground
                        if (world.Wet(at) || world.InHouse(at, 1f) || float.IsNaN(world.Top(at))) continue;
                        if (BirdRules.KeepsOffRoads(g.Species) && world.OnRoad(at)) continue;
                        if (shore && !NearWater(at)) continue;   // herons and oystercatchers at the water's edge
                        grp.AnchorY = world.Top(at);
                        break;
                }
                grp.Mode = mode;
                grp.M = new Member[g.Count];
                int placed = 0;
                float sc = Scatter(g.Species);
                for (int i = 0; i < g.Count; i++)
                {
                    var off = new double2(r.Range(-sc, sc), r.Range(-sc, sc));
                    var m = new Member { Pos = a + (mode == BirdMode.Flying || mode == BirdMode.Hovering ? double2.zero : off), Yaw = r.Range(0f, 2f * math.PI), Phase = r.Range(0f, 100f), FlushT = -1f, Lift = r.Range(-2f, 2f) };
                    if (mode == BirdMode.Ground)
                    {
                        var mp = new Utm33(m.Pos.x, m.Pos.y);
                        if (world.Wet(mp) || world.InHouse(mp, 0.3f) || (BirdRules.KeepsOffRoads(g.Species) && world.OnRoad(mp))) continue;
                        m.Y = world.Top(mp);
                        if (float.IsNaN(m.Y)) continue;
                    }
                    else if (mode == BirdMode.Water)
                    {
                        if (!Swims(g.Species, new Utm33(m.Pos.x, m.Pos.y), out float surf)) continue;
                        m.Y = surf;
                    }
                    else { m.Y = grp.AnchorY; m.Phase = i * 0.07f; }   // a flock flies together, a little apart
                    grp.M[placed++] = m;
                }
                if (placed == 0) continue;
                if (placed < g.Count) Array.Resize(ref grp.M, placed);
                return grp;
            }
            return null;
        }

        static readonly double2[] spots = new double2[10];

        /// <summary>A bird watching site's group tries ten places in its cell, the nearest to the viewpoint first (but not within 25 m of it): a duck is a speck at 150 m.</summary>
        static void SpotsInView(Cell cell, in BirdGroup g, double2 origin, ref RallyRandom r)
        {
            var place = BirdRules.PlaceAt(cell.Site.Lat, cell.Site.Lon, out _);
            var view = Proj.ToUtm(new LatLon(place.Lat, place.Lon));
            double Far(double2 q) { double d = math.distance(q, new double2(view.E, view.N)); return d < 25.0 ? 1000.0 : d; }
            for (int i = 0; i < spots.Length; i++)
            {
                double2 q = origin + (i == 0 ? new double2(g.U, g.V) : new double2(r.NextFloat(), r.NextFloat())) * BirdRules.Cell;
                int k = i;
                for (; k > 0 && Far(spots[k - 1]) > Far(q); k--) spots[k] = spots[k - 1];
                spots[k] = q;
            }
        }

        /// <summary>
        /// A place on the outside of a crown, where the bird is seen: from <paramref name="up"/> (0..1) its height as a share of the tree's
        /// (waxwings and starlings in the top, a raven on the tip, bullfinches and redwings lower too), and the crown's radius there (a cone for
        /// spruce and pine, a dome for a broadleaf tree).
        /// </summary>
        static float OnCrown(BirdSpecies s, float crown, float height, ref float up)
        {
            float low = s == BirdSpecies.Raven || BirdRules.Owl(s) || s == BirdSpecies.Cuckoo || s == BirdSpecies.Goshawk || s == BirdSpecies.GreatGreyShrike || s == BirdSpecies.Whinchat || s == BirdSpecies.ReedBunting ? 0.97f : s == BirdSpecies.Waxwing || s == BirdSpecies.Starling ? 0.74f : 0.55f;
            up = math.lerp(low, 0.98f, up);
            float k = (up - 0.5f) / 0.5f;
            return crown * (crown > 0.2f * height ? 0.3f * math.sqrt(1f - k * k) : 0.8f * (1f - up) / 0.4f);   // well in from the dome: the drawn birches are thin, and a bird past the last twig hangs in the air; TileBirdWorld.Tree: 0.24 × the height for a broadleaf tree, 0.14–0.16 for a conifer
        }

        /// <summary>How far a cloud's birds are from the flock's middle (m): starlings close, terns well apart.</summary>
        static float Spread(BirdSpecies s, int count) => (s == BirdSpecies.Starling || s == BirdSpecies.Waxwing || s == BirdSpecies.Siskin || s == BirdSpecies.Redpoll || s == BirdSpecies.Brambling || s == BirdSpecies.Crossbill || s == BirdSpecies.Goldfinch || s == BirdSpecies.Linnet || s == BirdSpecies.LongTailedTit ? 1.1f : BirdRules.Tern(s) ? 5f : 3f) * math.pow(count, 1f / 3f);

        /// <summary>
        /// Lifts a flying group's loop over everything it crosses: roofs (every house on the ring), ground and bridge decks (a height every
        /// 8 m, for a cloud every 12 m on the ring's inner and outer edge, at most 96). Puffins and terns, low over the sea, are not lifted: false
        /// where their loop leaves the open water or meets a bridge, so another place is tried.
        /// </summary>
        bool ClearLoop(Group g)
        {
            var sp = g.G.Species;
            float spread = BirdRules.Cloud(sp) ? Spread(sp, g.G.Count) : 0f;
            float top = world.RoofsOnRing(new Utm33(g.Anchor.x, g.Anchor.y), g.LoopR, spread + 1f);
            int points = math.clamp((int)(2f * math.PI * g.LoopR / (spread > 0f ? 12f : 8f)), 12, 96);
            for (int k = spread > 0f ? -1 : 1; k <= 1; k += 2)
                for (int i = 0; i < points; i++)
                {
                    float a = i * (2f * math.PI / points), rad = g.LoopR + k * spread;
                    var p = new Utm33(g.Anchor.x + rad * math.sin(a), g.Anchor.y + rad * math.cos(a));
                    if (BirdRules.OverWater(sp) && !world.OpenWater(p, out _, out _)) return false;
                    float y = world.Top(p);
                    if (!float.IsNaN(y)) top = math.max(top, y);
                }
            if (BirdRules.OverWater(sp)) return top < g.AnchorY + 2f;
            float down = 3.5f + 0.5f * spread;   // the birds' own ups and downs about the loop (PoseMember)
            if (BirdRules.Vee(sp)) down = 15f;   // a long V, and ground between the points
            g.LoopH = math.max(g.LoopH, top + down + 1f - g.AnchorY);
            return true;
        }

        /// <summary>Water within ~12 m of a point (the four sides at 6 and 12 m).</summary>
        bool NearWater(Utm33 p)
        {
            for (int d = 1; d <= 2; d++)
                for (int i = 0; i < 4; i++)
                    if (world.Wet(p + new double2(i == 0 ? 6.0 * d : i == 1 ? -6.0 * d : 0, i == 2 ? 6.0 * d : i == 3 ? -6.0 * d : 0))) return true;
            return false;
        }

        void UpdateEagles(Utm33 focus, double sceneSeconds)
        {
            long ex = CellOf(focus.E, BirdRules.EagleCell), ey = CellOf(focus.N, BirdRules.EagleCell);
            long slot = (long)math.floor(sceneSeconds / BirdRules.EagleSlot);
            drop.Clear();
            foreach (var kv in eagles) if (math.abs(kv.Value.Cx - ex) > 1 || math.abs(kv.Value.Cy - ey) > 1) drop.Add(kv.Key);
            foreach (var k in drop) eagles.Remove(k);
            for (int j = -1; j <= 1; j++)
                for (int i = -1; i <= 1; i++)
                {
                    long cx = ex + i, cy = ey + j, key = Key(cx, cy);
                    bool known = eagles.TryGetValue(key, out var e);
                    int seen = !known || (resnap + 3 * j + i) % 9 == 0 ? Seen(new Utm33((cx + 0.5) * BirdRules.EagleCell, (cy + 0.5) * BirdRules.EagleCell)) : 0;   // one of the nine a frame
                    if (!known || seen > e.Seen)
                    {
                        if (!EagleSite(cx, cy, out var site, out float top)) continue;
                        eagles[key] = e = new EagleCell { Cx = cx, Cy = cy, Site = site, TopY = top, Seen = seen };
                    }
                    if (e.Slot == slot) continue;
                    e.Slot = slot;
                    e.Has = BirdRules.PlanEagle(cx, cy, slot, e.Site, Density, out e.Plan);
                    if (e.Has) RallyLog.Info(FormattableString.Invariant($"birds: a {BirdRules.Name(e.Plan.Species)} over the 2 km cell {cx},{cy} this half hour (sea {e.Site.SeaM:0} m, ground {e.Site.GroundM:0} m, relief {e.Site.ReliefM:0} m)"));
                }
        }

        /// <summary>
        /// A 2 km cell's site from 5×5 samples: the loaded tiles' heights (centre, relief, highest point) and, where no tile is in
        /// (NEAR detail range), the bioclimate zones (alpine above the tree line; a cell with alpine and forest zones is steep);
        /// the sea; the town at the centre. A cell of open sea has ground 0.
        /// </summary>
        bool EagleSite(long cx, long cy, out BirdSite site, out float top)
        {
            var c = new Utm33((cx + 0.5) * BirdRules.EagleCell, (cy + 0.5) * BirdRules.EagleCell);
            var cll = Proj.ToLatLon(c);
            double lat = cll.Lat;
            float tl = LandcoverSplat.TreeLine(lat);
            float lo = float.MaxValue, hi = float.MinValue; int known = 0, alpine = 0, below = 0;
            for (int j = 0; j < 5; j++)
                for (int i = 0; i < 5; i++)
                {
                    var q = c + new double2((i - 2) * BirdRules.EagleCell / 5.0, (j - 2) * BirdRules.EagleCell / 5.0);
                    float h = world.Natural(q);
                    if (!float.IsNaN(h)) { known++; lo = math.min(lo, math.max(h, 0f)); hi = math.max(hi, h); }
                    int a = world.Alpine(q);
                    if (a == 1) alpine++; else if (a == 0) below++;
                }
            float g = world.Natural(c);
            float ground = !float.IsNaN(g) ? math.max(g, 0f) : alpine > 0 && alpine * 2 >= alpine + below ? tl + 100f : known > 0 ? (lo + hi) * 0.5f : below > 0 ? 100f : 0f;
            float relief = known >= 2 ? hi - lo : 0f;
            if (alpine > 0 && below > 0) relief = math.max(relief, 300f);
            top = math.max(known > 0 ? hi : ground, alpine > 0 ? tl + 300f : ground);
            long hx = CellOf(c.E, BirdRules.Cell), hy = CellOf(c.N, BirdRules.Cell);
            int around = 0; float area = 0f;
            for (int j = -1; j <= 1; j++) for (int i = -1; i <= 1; i++) if (world.HouseCell(hx + i, hy + j, out int n, out float ar)) { around += n; area += ar; }
            site = new BirdSite
            {
                Lat = lat, GroundM = ground, TreeLineM = tl, SeaM = SeaDistance(c), ReliefM = relief,
                Reserve = ReserveAt != null ? ReserveAt(lat, cll.Lon) : ReserveKind.None,
                HousesAround = around, BuiltShare = area / (9f * BirdRules.Cell * BirdRules.Cell),
            };
            return true;
        }

        /// <summary>Ground flocks within their flush distance of a moving car take off away from it (crows on the carriageway may hop off).</summary>
        void Flush(Utm33 car, float carSpeed, double sceneSeconds)
        {
            if (carSpeed < 1.5f) return;
            float now = (float)(sceneSeconds % 100000.0);
            var cp = new double2(car.E, car.N);
            long ccx = CellOf(car.E, BirdRules.Cell), ccy = CellOf(car.N, BirdRules.Cell);
            for (int j = -1; j <= 1; j++)
                for (int i = -1; i <= 1; i++)
                {
                    if (!cells.TryGetValue(Key(ccx + i, ccy + j), out var cell)) continue;
                    foreach (var g in cell.Groups)
                    {
                        if (g.Mode != BirdMode.Ground && g.Mode != BirdMode.Water) continue;
                        float reach = BirdRules.FlushM(g.G.Species);
                        if (reach <= 0f || math.distancesq(g.Anchor, cp) > (reach + 8.0) * (reach + 8.0)) continue;
                        for (int k = 0; k < g.M.Length; k++)
                        {
                            ref var m = ref g.M[k];
                            if (m.Gone) continue;
                            if (m.FlushT >= 0f && now >= m.FlushT && now < m.FlushT + m.Dur) continue;   // already in the air
                            if (math.distancesq(m.Pos, cp) > reach * reach) continue;
                            TakeOff(ref m, g, cp, now);
                        }
                    }
                }
        }

        void TakeOff(ref Member m, Group g, double2 car, float now)
        {
            var sp = g.G.Species;
            var r = new RallyRandom(g.G.Seed ^ (ulong)(now * 10f) ^ (ulong)m.Phase.GetHashCode());
            var away = math.normalizesafe(m.Pos - car, new double2(0, 1));
            m.From = m.Pos; m.FromY = m.Y; m.FlushT = now;
            if (sp == BirdSpecies.HoodedCrow && g.Mode == BirdMode.Ground && r.NextFloat() < 0.5f && world.OnCarriageway(new Utm33(m.Pos.x, m.Pos.y), out var verge, out float metres))
            {
                m.To = m.Pos + verge * metres; m.Dur = 1.1f; m.Lift = 0.7f;   // hops / flaps low to the verge
                m.ToY = world.Top(new Utm33(m.To.x, m.To.y));
                if (float.IsNaN(m.ToY)) m.ToY = m.Y;
                Stats.Hops++;
                return;
            }
            var (lo, hi, lift, dur) = sp switch
            {
                BirdSpecies.Pigeon => (15f, 30f, 4f, 3f),
                BirdSpecies.Sparrow => (8f, 16f, 2.5f, 1.6f),
                _ when BirdRules.IsGull(sp) => (30f, 60f, 10f, 4f),
                BirdSpecies.MeadowPipit or BirdSpecies.Robin or BirdSpecies.Dunnock or BirdSpecies.Wren or BirdSpecies.Bluethroat or BirdSpecies.Wheatear or BirdSpecies.Redstart
                    or BirdSpecies.Yellowhammer or BirdSpecies.Greenfinch or BirdSpecies.Brambling or BirdSpecies.LaplandBunting or BirdSpecies.Skylark or BirdSpecies.RockPipit or BirdSpecies.GreyWagtail or BirdSpecies.YellowWagtail or BirdSpecies.ReedBunting or BirdSpecies.TreeSparrow or BirdSpecies.Goldfinch or BirdSpecies.Linnet or BirdSpecies.Whinchat => (10f, 25f, 2.5f, 1.8f),
                BirdSpecies.CommonSandpiper or BirdSpecies.Dipper or BirdSpecies.PurpleSandpiper or BirdSpecies.Turnstone or BirdSpecies.Dunlin or BirdSpecies.RingedPlover => (20f, 50f, 0.8f, 3f),   // low over the edge on stiff wings
                BirdSpecies.GreylagGoose or BirdSpecies.GreyHeron or BirdSpecies.Crane or BirdSpecies.PinkFootedGoose or BirdSpecies.Raven or BirdSpecies.Curlew or BirdSpecies.CanadaGoose or BirdSpecies.BarnacleGoose or BirdSpecies.Shelduck or BirdSpecies.BrentGoose or BirdSpecies.Whimbrel => (60f, 120f, 12f, 6f),   // slow, heavy wing beats away
                _ when BirdRules.Grouse(sp) => (40f, 90f, 5f, 3.5f),   // a low whirring burst
                _ => (30f, 60f, 8f, 4f),
            };
            m.Dur = dur * r.Range(0.85f, 1.15f); m.Lift = lift * r.Range(0.8f, 1.2f);
            for (int t = 0; t < 4; t++)
            {
                float ang = r.Range(-0.6f, 0.6f);
                var dir = new double2(away.x * math.cos(ang) - away.y * math.sin(ang), away.x * math.sin(ang) + away.y * math.cos(ang));
                var to = m.Pos + dir * r.Range(lo, hi) * (1f + 0.5f * t);
                var tp = new Utm33(to.x, to.y);
                if (BirdRules.IsGull(sp) && world.OpenWater(tp, out float surf, out bool sea) && sea) { m.To = to; m.ToY = surf - BirdRules.Length(sp) * BirdRules.Draught(sp); Stats.Flushes++; return; }   // settles on the sea
                if (world.Wet(tp) || world.InHouse(tp, 0.5f) || (BirdRules.KeepsOffRoads(sp) && world.OnRoad(tp))) continue;
                float y = world.Top(tp);
                if (float.IsNaN(y)) continue;
                m.To = to; m.ToY = y; Stats.Flushes++;
                return;
            }
            m.To = m.Pos + away * hi * 2.5; m.ToY = m.Y; m.Gone = true;   // nowhere to land near: it flies off out of the scene
            Stats.Flushes++;
        }

        static int Slot(BirdSpecies s, BirdPose p) => (int)s * BirdMesh.Poses + (int)p;

        /// <summary>A slot's model, built when it is first needed; null when this frame has built enough (<see cref="BuildMs"/>).</summary>
        Mesh MeshOf(int slot)
        {
            meshUsed[slot] = drawCount;
            if (meshes[slot] != null) return meshes[slot];
            if (buildMs >= BuildMs) return null;
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            if (meshCount >= MaxMeshes)
            {
                int old = -1;
                for (int i = 0; i < meshes.Length; i++) if (meshes[i] != null && (old < 0 || meshUsed[i] < meshUsed[old])) old = i;
                if (meshUsed[old] < drawCount - 1) { RallyObjects.Destroy(meshes[old]); meshes[old] = null; meshCount--; }   // not one of this frame's or the last's
            }
            meshCount++;
            meshes[slot] = BirdMesh.Build((BirdSpecies)(slot / BirdMesh.Poses), (BirdPose)(slot % BirdMesh.Poses));
            buildMs += (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            return meshes[slot];
        }

        static BirdPose FlapPose(BirdSpecies s, float t, float phase, bool glides)
        {
            if (glides && math.frac(t * 0.08f + phase * 0.37f) > 0.3f) return BirdPose.Glide;
            float c = math.frac(t * BirdRules.FlapHz(s) + phase);
            return c < 0.25f ? BirdPose.Up : c < 0.5f ? BirdPose.Glide : c < 0.75f ? BirdPose.Down : BirdPose.Glide;
        }

        void Add(BirdSpecies s, BirdPose p, float3 pos, quaternion rot, float scale = 1f)
        {
            batches[Slot(s, p)].Add(Matrix4x4.TRS(pos, rot, Vector3.one * scale));
            Stats.Drawn[(int)s]++;
        }

        /// <summary>
        /// Poses this frame's birds and draws them (<paramref name="sceneSeconds"/>: the scene clock; <paramref name="time"/>: local
        /// time, sun and weather for who is about). <paramref name="draw"/> false: pose only (tests, timings). <paramref name="look"/>: the way the
        /// camera looks; when there are more birds than may be drawn, those in view come first (zero: nearest first, all round).
        /// </summary>
        public void Draw(float3 cameraWorld, double sceneSeconds, in BirdTime time, Camera camera = null, bool draw = true, float3 look = default)
        {
            foreach (var l in batches) l.Clear();
            Array.Clear(Stats.Drawn, 0, Stats.Drawn.Length);
            DrawnLast = 0; BatchesLast = 0; EaglesDrawn.Clear(); eagleKinds.Clear();
            lastEye = cameraWorld; lastSeconds = sceneSeconds; lastTime = time; lastLook = look;
            if (!dateSet) return;
            int cap = DrawCap(Near, Share);
            float reachScale = Near ? 0.75f : 1f;
            float t = (float)(sceneSeconds % 100000.0);
            var cam = FloatingOrigin.ToUtm(cameraWorld);
            long fx = CellOf(cam.E, BirdRules.Cell), fy = CellOf(cam.N, BirdRules.Cell);
            int n = 0;
            float2 ahead = math.normalizesafe(look.xz);
            bool any = math.all(ahead == 0f);
            for (int pass = any ? 1 : 0; pass < 2; pass++)   // the groups in view, then the others
            for (int oi = 0; oi < offsets.Length && n < cap; oi++)
            {
                if (!cells.TryGetValue(Key(fx + offsets[oi].x, fy + offsets[oi].y), out var cell)) continue;
                foreach (var g in cell.Groups)
                {
                    if (n >= cap) break;
                    if (!any && InView(g, cameraWorld.xz, ahead) != (pass == 0)) continue;
                    var sp = g.G.Species;
                    if (!BirdRules.Out(g.G, time) || !BirdRules.Kept(g.G, Share)) continue;
                    float reach = BirdRules.DrawM(sp) * reachScale;
                    float2 ga = FloatingOrigin.ToWorldXZ(new Utm33(g.Anchor.x, g.Anchor.y));
                    float gr = g.Mode == BirdMode.Flying || g.Mode == BirdMode.Hovering ? g.LoopR + 10f : 70f;
                    if (math.distancesq(ga, cameraWorld.xz) > (reach + gr) * (reach + gr)) continue;
                    for (int k = 0; k < g.M.Length && n < cap; k++)
                    {
                        if (PoseMember(g, ref g.M[k], t, out var pos, out var rot, out var pose)
                            && math.distancesq(pos.xz, cameraWorld.xz) <= reach * reach)
                        {
                            // a phone draws the common gull as a small herring gull and the lesser black-backed as a small great one: no draw calls of their own
                            var model = BirdRules.ModelOf(sp, k, g.G.Seed, date); float scale = 1f;
                            if (sp == BirdSpecies.RedThroatedDiver && model != sp) scale = BirdRules.Length(sp) / BirdRules.Length(model);
                            if (Near && sp == BirdSpecies.CommonGull) { model = BirdSpecies.Gull; scale = 0.75f; }
                            else if (Near && sp == BirdSpecies.LesserBlackBackedGull) { model = BirdSpecies.GreatBlackBackedGull; scale = 0.8f; }
                            else if (Near && sp == BirdSpecies.GlaucousGull) model = BirdSpecies.Gull;
                            Add(model, pose, pos, rot, scale); n++;
                            if (asked != null) Offer(g, k, pos);
                        }
                    }
                }
            }
            foreach (var e in eagles.Values)
            {
                if (!e.Has || n >= cap) continue;
                var tin = (float)(sceneSeconds - e.Slot * (double)BirdRules.EagleSlot);
                if (!BirdRules.EagleCentre(e.Plan, tin, out var centre)) continue;
                var bt = time;
                if (BirdRules.Activity(e.Plan.Species, bt.SunDeg, bt.Local.Hour) * BirdRules.WeatherFactor(e.Plan.Species, bt.PrecipMmH, bt.Fog) < BirdRules.Unit(e.Plan.Seed)) continue;
                var cc = new double2((e.Cx + 0.5) * BirdRules.EagleCell, (e.Cy + 0.5) * BirdRules.EagleCell) + (double2)centre;
                float y = math.max(e.Site.GroundM, e.TopY - 60f) + e.Plan.Height;
                for (int k = 0; k < (e.Plan.Pair ? 2 : 1); k++)
                {
                    float w = 12f / e.Plan.Radius * (e.Plan.Seed % 2 == 0 ? 1f : -1f);
                    float ang = w * tin + BirdRules.Unit(e.Plan.Seed >> 7) * 6.283f + k * 2.6f;
                    var p = cc + e.Plan.Radius * (1f - 0.15f * k) * new double2(math.sin(ang), math.cos(ang));
                    float under = world.Natural(new Utm33(p.x, p.y));   // never into a hill the cell's samples missed
                    var pos = FloatingOrigin.ToWorld(new Utm33(p.x, p.y), math.max(y, float.IsNaN(under) ? y : under + 60f) + 18f * k + 6f * math.sin(0.05f * tin));
                    if (math.distancesq(pos.xz, cameraWorld.xz) > BirdRules.DrawM(e.Plan.Species) * BirdRules.DrawM(e.Plan.Species)) continue;
                    float heading = ang + (w > 0 ? math.PI * 0.5f : -math.PI * 0.5f);
                    var rot = quaternion.Euler(0f, heading, w > 0 ? -math.radians(18f) : math.radians(18f));   // banked into the circle (clockwise from above = a right turn)
                    Add(e.Plan.Species, BirdPose.Glide, pos, rot); n++; EaglesDrawn.Add(pos); eagleKinds.Add(e.Plan.Species);
                    if (asked != null) OfferEagle(e.Plan.Species, pos);
                }
            }
            DrawnLast = n;
            if (!draw || n == 0 || material == null) return;
            var rp = new RenderParams(material)
            {
                shadowCastingMode = ShadowCastingMode.Off, receiveShadows = true, camera = camera,
                worldBounds = new Bounds(cameraWorld, Vector3.one * 3000f),
                lightProbeUsage = LightProbeUsage.Off, reflectionProbeUsage = ReflectionProbeUsage.Off,
            };
            drawCount++; buildMs = 0;
            for (int s = 0; s < batches.Length; s++)
            {
                int count = batches[s].Count;
                if (count == 0) continue;
                BatchesLast++;
                var mesh = MeshOf(s);
                if (mesh != null) Graphics.RenderMeshInstanced(rp, mesh, 0, batches[s], count);
            }
        }

        /// <summary>Whether a group may be in the picture: within 72° of the way the camera looks, or close by (its loop or its scatter reaching round the camera).</summary>
        static bool InView(Group g, float2 eye, float2 ahead)
        {
            float2 to = FloatingOrigin.ToWorldXZ(new Utm33(g.Anchor.x, g.Anchor.y)) - eye;
            float d = math.length(to), round = g.Mode == BirdMode.Flying || g.Mode == BirdMode.Hovering ? g.LoopR : 15f;
            return math.dot(to, ahead) + round > 0.3f * d;
        }

        /// <summary>One bird's place, turn and wing pose at scene time <paramref name="t"/>; false when it is not drawn (flown off).</summary>
        bool PoseMember(Group g, ref Member m, float t, out float3 pos, out quaternion rot, out BirdPose pose)
        {
            var sp = g.G.Species;
            pos = default; rot = quaternion.identity; pose = BirdPose.Folded;
            if (m.FlushT >= 0f && t < m.FlushT) m.FlushT = -1f;   // the clock went back (TIME picker): sit down again
            if (m.FlushT >= 0f)
            {
                float k = (t - m.FlushT) / m.Dur;
                if (k < 1f)
                {
                    float s = math.smoothstep(0f, 1f, k);
                    var p = math.lerp(m.From, m.To, s);
                    float y = math.lerp(m.FromY, m.ToY, s) + m.Lift * math.sin(math.PI * k);
                    pos = FloatingOrigin.ToWorld(new Utm33(p.x, p.y), y);
                    var d = m.To - m.From;
                    rot = quaternion.RotateY(math.atan2((float)d.x, (float)d.y));
                    pose = FlapPose(sp, t, m.Phase, false);
                    return true;
                }
                if (m.Gone) return false;
                m.Pos = m.To; m.Y = m.ToY; m.FlushT = -1f; m.Yaw = math.atan2((float)(m.To.x - m.From.x), (float)(m.To.y - m.From.y));   // landed
            }
            switch (g.Mode)
            {
                case BirdMode.Flying when BirdRules.Vee(sp):
                {
                    // a V: the leader on the sweep, the others behind it on both sides
                    float ang = g.LoopW * t + BirdRules.Unit(g.G.Seed) * 6.283f;
                    float heading = ang + (g.LoopW > 0 ? math.PI * 0.5f : -math.PI * 0.5f);
                    int i = (int)math.round(m.Phase / 0.07f);
                    float rank = (i + 1) / 2, side = i % 2 == 0 ? 1f : -1f, gap = BirdRules.Span(sp) * 1.1f;
                    float2 fwd = new float2(math.sin(heading), math.cos(heading)), right = new float2(fwd.y, -fwd.x);
                    float2 off = -fwd * rank * gap * 0.8f + right * side * rank * gap;
                    var p = g.Anchor + g.LoopR * new double2(math.sin(ang), math.cos(ang)) + (double2)off;
                    pos = FloatingOrigin.ToWorld(new Utm33(p.x, p.y), g.AnchorY + g.LoopH + 0.6f * math.sin(0.5f * t + i));
                    rot = quaternion.Euler(0f, heading, g.LoopW > 0 ? -math.radians(6f) : math.radians(6f));
                    pose = FlapPose(sp, t, i * 0.13f, false);
                    return true;
                }
                case BirdMode.Flying when BirdRules.Cloud(sp):
                {
                    var p = CloudAt(g, m, t, out float y);
                    var q = CloudAt(g, m, t + 0.1f, out float y1);
                    pos = FloatingOrigin.ToWorld(new Utm33(p.x, p.y), y);
                    var d = (float2)(q - p);
                    rot = quaternion.Euler(-math.clamp(math.atan2(y1 - y, math.length(d)), -0.7f, 0.5f), math.atan2(d.x, d.y), g.LoopW > 0 ? -math.radians(20f) : math.radians(20f));
                    pose = FlapPose(sp, t, m.Phase * 5f, BirdRules.Glides(sp));
                    return true;
                }
                case BirdMode.Flying:
                {
                    float ang = g.LoopW * t + m.Phase * math.sign(g.LoopW) * -1f + BirdRules.Unit(g.G.Seed) * 6.283f;
                    var p = g.Anchor + g.LoopR * new double2(math.sin(ang), math.cos(ang));
                    pos = FloatingOrigin.ToWorld(new Utm33(p.x, p.y), g.AnchorY + g.LoopH + m.Lift + 1.5f * math.sin(0.4f * t + m.Phase * 9f));
                    float heading = ang + (g.LoopW > 0 ? math.PI * 0.5f : -math.PI * 0.5f);
                    rot = quaternion.Euler(0f, heading, g.LoopW > 0 ? -math.radians(15f) : math.radians(15f));   // banked into the loop
                    pose = FlapPose(sp, t, m.Phase * 3f, BirdRules.Glides(sp));
                    return true;
                }
                case BirdMode.Hovering:
                {
                    // a kestrel hangs on fast wing beats over one spot, then slides to another every ~15 s
                    float step = math.floor(t / 15f + m.Phase);
                    float2 Spot(float k) { float u = BirdRules.Unit(BirdRules.Hash((ulong)(long)k, g.G.Seed)), v = BirdRules.Unit(BirdRules.Hash((ulong)(long)k + 7919, g.G.Seed)); return new float2(u - 0.5f, v - 0.5f) * 2f * g.LoopR; }
                    float f = math.frac(t / 15f + m.Phase);
                    float2 o = math.lerp(Spot(step - 1), Spot(step), math.smoothstep(0f, 0.25f, f));
                    pos = FloatingOrigin.ToWorld(new Utm33(g.Anchor.x + o.x, g.Anchor.y + o.y), g.AnchorY + g.LoopH + 0.3f * math.sin(2f * t + m.Phase));
                    rot = quaternion.RotateY(BirdRules.Unit(g.G.Seed >> 3) * 6.283f);   // into the wind
                    pose = f < 0.25f ? BirdPose.Glide : (math.frac(t * BirdRules.FlapHz(sp)) < 0.5f ? BirdPose.Up : BirdPose.Down);
                    return true;
                }
                case BirdMode.Water:
                    pos = FloatingOrigin.ToWorld(new Utm33(m.Pos.x, m.Pos.y), m.Y - BirdRules.Length(sp) * BirdRules.Draught(sp) + 0.03f * math.sin(1.3f * t + m.Phase));
                    rot = quaternion.RotateY(sp == BirdSpecies.RedNeckedPhalarope ? m.Yaw + 2.5f * t : m.Yaw + 0.3f * math.sin(0.07f * t + m.Phase));   // a phalarope spins to stir up its food
                    if (BirdRules.Wades(sp)) pose = BirdPose.Afloat;
                    return true;
                case BirdMode.Perched:
                {
                    if (BirdRules.OnTrunk(sp))   // breast to the bark, up the trunk in short hops
                    {
                        float at = t * 0.12f + m.Phase, up = 0.35f * (math.floor(8f * math.frac(at)) / 8f - 0.5f);
                        pos = FloatingOrigin.ToWorld(new Utm33(m.Pos.x, m.Pos.y), m.Y + up);
                        rot = math.mul(quaternion.RotateY(m.Yaw), quaternion.RotateX(-math.radians(72f)));
                        return true;
                    }
                    float look = math.floor(t * 0.7f + m.Phase);   // the head turns in jerks: a new heading every ~1.4 s
                    rot = quaternion.RotateY(m.Yaw + 0.8f * (BirdRules.Unit(BirdRules.Hash((ulong)look, g.G.Seed)) - 0.5f));
                    pos = FloatingOrigin.ToWorld(new Utm33(m.Pos.x, m.Pos.y), m.Y);
                    return true;
                }
                default:   // on the ground: turn, peck, hop
                {
                    float step = math.floor(t * 0.5f + m.Phase);
                    float u = BirdRules.Unit(BirdRules.Hash((ulong)step, g.G.Seed + (ulong)(m.Phase * 1000f)));
                    float yaw = m.Yaw + (u - 0.5f) * 2.4f;
                    bool big = BirdRules.Length(sp) >= 0.5f;   // crows, gulls, geese, herons, cranes, grouse walk; small birds hop
                    bool still = sp == BirdSpecies.GreyHeron || BirdRules.Owl(sp);
                    float peck = still ? 0f : math.frac(t * 0.9f + m.Phase) < 0.25f ? (big ? 0.35f : 0.5f) : 0f;   // a heron stands still, an owl sits
                    if (still) yaw = m.Yaw + 0.15f * (u - 0.5f);
                    float hop = big ? 0f : 0.03f * math.max(0f, math.sin(t * 6f + m.Phase * 5f));
                    pos = FloatingOrigin.ToWorld(new Utm33(m.Pos.x, m.Pos.y), m.Y + hop);
                    rot = math.mul(quaternion.RotateY(yaw), quaternion.RotateX(peck));
                    return true;
                }
            }
        }

        /// <summary>A bird of a loose flock: the flock's middle on the loop, and the bird's own slow path about it; terns drop to just over the water now and then.</summary>
        static double2 CloudAt(Group g, in Member m, float t, out float y)
        {
            var sp = g.G.Species;
            float ang = g.LoopW * t + BirdRules.Unit(g.G.Seed) * 6.283f, spread = Spread(sp, g.M.Length), i = m.Phase / 0.07f;
            float a = 6.283f * math.frac(i * 0.618f), b = 6.283f * math.frac(i * 0.755f), c = 6.283f * math.frac(i * 0.57f);
            float w = sp == BirdSpecies.Starling || sp == BirdSpecies.Waxwing ? 0.5f : 0.35f;
            y = g.AnchorY + g.LoopH + 0.5f * spread * math.sin(w * 1.3f * t + c) + 0.25f * m.Lift;
            if (BirdRules.Tern(sp))
            {
                float dive = math.frac(t / 9f + i * 0.37f);
                if (dive < 0.2f) y = math.lerp(y, g.AnchorY + 0.4f, math.sin(math.PI * dive / 0.2f));
                y = math.max(y, g.AnchorY + 0.4f);
            }
            return g.Anchor + g.LoopR * new double2(math.sin(ang), math.cos(ang)) + (double2)(spread * new float2(math.sin(w * t + a), math.sin(w * 1.17f * t + b)));
        }

        /// <summary>One of the birds of a species drawn last frame (review shots).</summary>
        public bool DrawnAt(BirdSpecies s, out Matrix4x4 at)
        {
            for (int p = 0; p < BirdMesh.Poses; p++) if (batches[Slot(s, (BirdPose)p)].Count > 0) { at = batches[Slot(s, (BirdPose)p)][0]; return true; }
            at = default;
            return false;
        }
        /// <summary>Speed in the air (m/s) of a flying group.</summary>
        public static float Speed(BirdSpecies s) => Flight(s).v;

        /// <summary>Every flying group's loop (survey): anchor, its height, radius, height over the anchor.</summary>
        public void Loops(List<(BirdSpecies species, double2 anchor, float anchorY, float radius, float height, float spread)> output)
        {
            foreach (var c in cells.Values)
                foreach (var g in c.Groups)
                    if (g.Mode == BirdMode.Flying) output.Add((g.G.Species, g.Anchor, g.AnchorY, g.LoopR, g.LoopH, BirdRules.Cloud(g.G.Species) ? Spread(g.G.Species, g.M.Length) : 0f));
        }

        /// <summary>Every group placed now (survey, tests): species, mode, anchor (EPSG:25833), members' positions and heights.</summary>
        public void Groups(List<(BirdSpecies species, BirdMode mode, double2 anchor, BirdHabitat habitat, BirdSite site, double2[] pos, float[] y)> output)
        {
            foreach (var c in cells.Values)
                foreach (var g in c.Groups)
                {
                    var pos = new double2[g.M.Length]; var y = new float[g.M.Length];
                    for (int i = 0; i < g.M.Length; i++) { pos[i] = g.M[i].Pos; y[i] = g.M[i].Y; }
                    output.Add((g.G.Species, g.Mode, g.Anchor, c.Habitat, c.Site, pos, y));
                }
        }

        /// <summary>Every planned cell and its site (survey).</summary>
        public void Sites(Dictionary<(long, long), BirdSite> output) { foreach (var c in cells.Values) output[(c.Cx, c.Cy)] = c.Site; }

        /// <summary>The eagles planned for the current slot (survey).</summary>
        public void Eagles(List<(long cx, long cy, EaglePlan plan, BirdSite site)> output) { foreach (var e in eagles.Values) if (e.Has) output.Add((e.Cx, e.Cy, e.Plan, e.Site)); }

        public void Dispose()
        {
            for (int i = 0; i < meshes.Length; i++) if (meshes[i] != null) { RallyObjects.Destroy(meshes[i]); meshes[i] = null; }
            meshCount = 0;
            if (material != null) RallyObjects.Destroy(material);
            cells.Clear(); eagles.Clear(); seaCache.Clear();
        }
    }

    /// <summary>
    /// The game's world for the birds: the tiles' DTM (the far terrain beyond them), cover class and crown, lakes and rivers, the
    /// drawn surface, roads, houses (binned once per tile into 128 m cells) and the tree index.
    /// </summary>
    public sealed class TileBirdWorld : IBirdWorld, IDisposable
    {
        readonly TileWorld world;
        readonly TileVergeWorld verge;
        NativeList<TreeHit> trees;

        sealed class HouseGrid { public readonly Dictionary<long, List<int>> Cells = new Dictionary<long, List<int>>(); public readonly Dictionary<long, float> Area = new Dictionary<long, float>(); }
        readonly Dictionary<BuildingSet, HouseGrid> grids = new Dictionary<BuildingSet, HouseGrid>();

        public TileBirdWorld(TileWorld world) { this.world = world; verge = new TileVergeWorld(world, null, null); }

        public bool Ready(Utm33 p) => world.FeaturesIn(p) && world.BuildingsAt(p) != null;
        public bool Fine(Utm33 p) => world.FineIn(p);

        bool Loaded(Utm33 p) => world.IsLoaded(FloatingOrigin.ToWorldXZ(p));

        public float Top(Utm33 p)
        {
            if (!Loaded(p)) return float.NaN;
            var xz = FloatingOrigin.ToWorldXZ(p);
            return world.TunnelAt(xz, out _) ? world.CarvedHeightAt(p) : world.HeightAt(xz);
        }

        public float Natural(Utm33 p) => Loaded(p) ? world.BaseHeightAt(p) : float.NaN;

        /// <summary>
        /// The loaded tile: DTM at sea level and not a lake or river (as the boats). Beyond the tiles (NEAR keeps them within ~0.65 km):
        /// Artsdatabanken's 1 km bioclimate grid, which maps Norway's land only: an unmapped cell beside an oceanic one (sections O1–O3)
        /// is the sea; one beside continental land (the Swedish border) or only sea is unknown.
        /// </summary>
        public int Sea(Utm33 p)
        {
            if (Loaded(p)) return world.BaseHeightAt(p) < 0.1f && !Rally.World.Water.InLakeOrRiver(world.WaterAround(p), p) ? 1 : 0;
            Rally.Geo.Bioclimate.At(p, out var z, out _);
            if (z != Rally.Geo.BioZone.None) return 0;
            for (int k = 0; k < 4; k++)
            {
                var q = p + new double2(k == 0 ? 1000 : k == 1 ? -1000 : 0, k == 2 ? 1000 : k == 3 ? -1000 : 0);
                Rally.Geo.Bioclimate.At(q, out var zn, out var sn);
                if (zn != Rally.Geo.BioZone.None && (sn == Rally.Geo.BioSection.O1 || sn == Rally.Geo.BioSection.O2 || sn == Rally.Geo.BioSection.O3)) return 1;
            }
            return -1;
        }

        public int Alpine(Utm33 p)
        {
            Rally.Geo.Bioclimate.At(p, out var z, out _);
            return z == Rally.Geo.BioZone.None ? -1 : z >= Rally.Geo.BioZone.LA ? 1 : 0;
        }

        public bool Wet(Utm33 p)
        {
            if (!Loaded(p)) return false;
            float g = world.BaseHeightAt(p);
            return g < 0.1f || Rally.World.Water.WaterAt(world.WaterAround(p), p, g).Depth > 0.05f;
        }

        public bool OpenWater(Utm33 p, out float surface, out bool sea)
        {
            surface = 0f; sea = false;
            if (!Loaded(p)) return false;
            float g = world.BaseHeightAt(p);
            var bodies = world.WaterAround(p);
            if (g < 0.1f && !Rally.World.Water.InLakeOrRiver(bodies, p)) { surface = Rally.World.Water.SeaLevel; sea = true; return true; }
            var ws = Rally.World.Water.WaterAt(bodies, p, g);
            if (ws.Depth < 0.3f || world.FrozenLake(p, out _)) return false;   // a lake under ice in winter is no place for a duck
            surface = ws.SurfaceY;
            return true;
        }

        public float TreeLine(Utm33 p) => world.TreeLineAt(p);

        public float Forest(Utm33 p, out bool field)
        {
            var (_, crown, cls) = LandcoverSplat.Decode(verge.Cover(p));
            field = cls == LandcoverSplat.Field || cls == LandcoverSplat.Pasture;
            return cls == LandcoverSplat.Forest ? math.max(crown, 0.3f) : crown;
        }

        public int Stand(Utm33 p) => LandcoverSplat.Decode(verge.Cover(p)).species;
        public int Cls(Utm33 p) => LandcoverSplat.Decode(verge.Cover(p)).cls;

        HouseGrid GridOf(BuildingSet set)
        {
            if (grids.TryGetValue(set, out var g)) return g;
            if (grids.Count >= 12) grids.Clear();   // tiles come and go; the grids are rebuilt on demand
            g = new HouseGrid();
            for (int i = 0; i < set.Boxes.Count; i++)
            {
                var b = set.Boxes[i];
                long k = Key((long)math.floor(b.Centre.x / BirdRules.Cell), (long)math.floor(b.Centre.y / BirdRules.Cell));
                if (!g.Cells.TryGetValue(k, out var l)) g.Cells[k] = l = new List<int>(4);
                l.Add(i);
                g.Area.TryGetValue(k, out float a);
                g.Area[k] = a + 4f * b.HalfLength * b.HalfWidth;
            }
            grids[set] = g;
            return g;
        }

        static long Key(long cx, long cy) => (cx << 32) ^ (cy & 0xFFFFFFFFL);

        public bool HouseCell(long cx, long cy, out int count, out float area)
        {
            count = 0; area = 0f;
            var c = new Utm33((cx + 0.5) * BirdRules.Cell, (cy + 0.5) * BirdRules.Cell);
            var set = world.BuildingsAt(c);
            if (set == null) return false;
            var g = GridOf(set);
            long k = Key(cx, cy);
            if (g.Cells.TryGetValue(k, out var l)) count = l.Count;
            g.Area.TryGetValue(k, out area);
            return true;
        }

        static bool Inside(in FootprintBox b, Utm33 p, float margin)
        {
            double2 d = new double2(p.E, p.N) - b.Centre;
            float s = math.sin(b.Yaw), c = math.cos(b.Yaw);
            double along = d.x * s + d.y * c, across = d.x * c - d.y * s;
            return math.abs(along) < b.HalfLength + margin && math.abs(across) < b.HalfWidth + margin;
        }

        public bool InHouse(Utm33 p, float margin)
        {
            var set = world.BuildingsAt(p);
            if (set == null) return false;
            var g = GridOf(set);
            long cx = (long)math.floor(p.E / BirdRules.Cell), cy = (long)math.floor(p.N / BirdRules.Cell);
            for (int j = -1; j <= 1; j++)
                for (int i = -1; i <= 1; i++)
                {
                    if (!g.Cells.TryGetValue(Key(cx + i, cy + j), out var l)) continue;
                    foreach (int bi in l) if (Inside(set.Boxes[bi], p, margin)) return true;
                }
            return false;
        }

        public float RoofsOnRing(Utm33 centre, float radius, float half)
        {
            float top = float.MinValue;
            long cx = (long)math.floor(centre.E / BirdRules.Cell), cy = (long)math.floor(centre.N / BirdRules.Cell);
            int n = (int)math.ceil((radius + half) / BirdRules.Cell) + 1;
            var c = new double2(centre.E, centre.N);
            for (int j = -n; j <= n; j++)
                for (int i = -n; i <= n; i++)
                {
                    var set = world.BuildingsAt(new Utm33((cx + i + 0.5) * BirdRules.Cell, (cy + j + 0.5) * BirdRules.Cell));
                    if (set == null || !GridOf(set).Cells.TryGetValue(Key(cx + i, cy + j), out var l)) continue;
                    foreach (int bi in l)
                    {
                        var b = set.Boxes[bi];
                        if (math.abs(math.distance(b.Centre, c) - radius) > half + math.length(new float2(b.HalfLength, b.HalfWidth))) continue;
                        top = math.max(top, world.BaseHeightAt(new Utm33(b.Centre.x, b.Centre.y)) + b.Height);
                    }
                }
            return top;
        }

        /// <summary>The roof's height a.s.l. of a house at (or within 1 m of) a point, NaN where there is none (the survey's own check).</summary>
        public float Roof(Utm33 p)
        {
            var set = world.BuildingsAt(p);
            if (set == null) return float.NaN;
            var g = GridOf(set);
            long cx = (long)math.floor(p.E / BirdRules.Cell), cy = (long)math.floor(p.N / BirdRules.Cell);
            float top = float.NaN;
            for (int j = -1; j <= 1; j++)
                for (int i = -1; i <= 1; i++)
                    if (g.Cells.TryGetValue(Key(cx + i, cy + j), out var l))
                        foreach (int bi in l)
                        {
                            var b = set.Boxes[bi];
                            if (!Inside(b, p, 1f)) continue;
                            float y = world.BaseHeightAt(new Utm33(b.Centre.x, b.Centre.y)) + b.Height;
                            if (float.IsNaN(top) || y > top) top = y;
                        }
            return top;
        }

        public bool OnRoad(Utm33 p)
        {
            if (world.Roads == null) return false;
            return On(RoadLayer.Ground) || On(RoadLayer.Deck);
            bool On(RoadLayer layer) => world.Roads.Nearest(p, 15, layer, out var hit) && hit.Distance <= hit.Half + RoadConstants.ShoulderOf(hit.Half) + 0.5f;
        }

        public bool OnCarriageway(Utm33 p, out double2 toVerge, out float metres)
        {
            toVerge = default; metres = 0f;
            if (world.Roads == null || !world.Roads.Nearest(p, 15, RoadLayer.Ground, out var hit) || hit.Distance > hit.Half) return false;
            var d = new double2(p.E, p.N) - hit.Point;
            toVerge = math.lengthsq(d) > 1e-4 ? math.normalize(d) : new double2(-hit.Tangent.y, hit.Tangent.x);
            metres = (float)(hit.Half - hit.Distance) + RoadConstants.ShoulderOf(hit.Half) + 1f;
            return true;
        }

        public bool Tree(Utm33 p, float radius, out double2 trunk, out float groundY, out float height, out float crown, bool broadleaf = false)
        {
            trunk = default; groundY = height = crown = 0f;
            if (!trees.IsCreated) trees = new NativeList<TreeHit>(64, Allocator.Persistent);
            trees.Clear();
            world.Trees.Query(FloatingOrigin.ToWorldXZ(p), radius, trees);
            double best = double.MaxValue;
            var q = new double2(p.E, p.N);
            foreach (var t in trees)
            {
                if (broadleaf && (t.Species < 2 || t.Species >= VegetationSetSO.SpireSpruce)) continue;   // spruces and pines
                double d = math.distancesq(t.Position, q);
                if (d < best || (d == best && t.Position.x < trunk.x))
                {
                    best = d; trunk = t.Position; groundY = t.GroundY; height = t.Height;
                    crown = t.Height * (t.Species == 0 ? 0.16f : t.Species == 1 || t.Species == VegetationSetSO.GnarledPine ? 0.14f : t.Species < VegetationSetSO.FirstKinds ? 0.24f : math.sqrt(ForestCover.CrownArea[t.Species] / math.PI) / ScatterJob.ProtoHeight[t.Species]);   // crown radius at ~60 % of the height: spruce, pine, broadleaf (TreeHit.Radius is the trunk's)
                }
            }
            return best < double.MaxValue;
        }

        public void Dispose() { verge.Dispose(); if (trees.IsCreated) trees.Dispose(); grids.Clear(); }
    }
}
