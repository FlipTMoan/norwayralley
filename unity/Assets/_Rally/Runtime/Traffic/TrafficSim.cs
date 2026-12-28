using System.Collections.Generic;
using Rally.Core;
using Rally.Roads;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Traffic
{
    public enum CarState : byte { Driving, Parked, Crashed }

    /// <summary>One traffic vehicle (plan_20261212_traffic §2.5): lane link, distance along it, speed; identity from its seed.</summary>
    public struct TrafficCar
    {
        public bool Alive;
        public int Id;
        public int Lane;            // index into TrafficNet.Lanes
        public int Next;            // planned lane link at the end: −1 not chosen yet, −2 a dead end
        public int Prev;            // the lane link driven before this one (the pose blends across the node), −1 none
        public float S, V, A;
        public byte Type;           // index into VehicleSheet.All
        public float4 Paint;
        public float Factor;        // driver factor on the limit (0.95–1.08)
        public float Headway;       // T, s
        public CarState State;
        public sbyte Indicator;     // −1 left, +1 right, 0 off
        public float TurnV;         // speed through the node into Next (m/s): the turn's curve speed
        public long HeldNode;       // the junction box held (0: none)
        public float HitCooldown;
        /// <summary>Seconds it has stood after a contact between the lights of a roadworks site, where it would block the one lane for good.</summary>
        public float StoodInWorks;
        /// <summary>Seconds it has stood after a contact, and how fast it backs away from the player now (m/s): <see cref="TrafficSim.GiveWay"/>.</summary>
        public float StoodHit, Back;
        /// <summary>Going round somebody at the road's edge: m left of the lane's centre now, where it wants to be, and the crab angle's tangent.</summary>
        public float Dodge, DodgeTo, DodgeSlip;
        /// <summary>In contact with the player at the last step: one event per contact, not one per frame.</summary>
        public bool Touching;
        /// <summary>High beam: on a dark, empty road (<see cref="TrafficSim.Dark"/>).</summary>
        public bool High;
        public Rally.Core.BeamDip Dip;
        public ulong Seed;
        public string Plate;
        // For a rebuilt net: the link and lane number.
        internal Rally.Roads.RoadLink Link, NextLink;
        internal int LaneNo, NextLaneNo;
    }

    /// <summary>The player (or a ghost car) as the sim sees it: a box on the ground plane, EPSG:25833.</summary>
    public struct TrafficObstacle
    {
        public double2 Position;
        public double2 Velocity;
        /// <summary>Unit heading (E, N).</summary>
        public double2 Forward;
        public float HalfLength, HalfWidth;
        public float Mass;
    }

    /// <summary>A cyclist or a walker along the road (Actors/RoadPerson), EPSG:25833: never a contact, but slowed for and passed with room.</summary>
    public struct TrafficPerson
    {
        public double2 Position, Velocity;
        public float HalfLength;
    }

    /// <summary>A contact between the player and a traffic vehicle (once per pair, 2 s cooldown).</summary>
    public struct TrafficHit
    {
        public int Car;
        /// <summary>Unit normal from the vehicle to the player (E, N).</summary>
        public double2 Normal;
        public float ClosingSpeed, Mass;
    }

    /// <summary>A vehicle the player's car overlaps this step (every step while touching, not only the first): push the player out by
    /// <see cref="Depth"/> along <see cref="Normal"/> (unit, from the vehicle to the player) so a vehicle is solid (owner 2026-12-21).</summary>
    public struct TrafficPush
    {
        public int Car;
        public double2 Normal;
        public float Depth;
    }

    /// <summary>
    /// Road traffic, pure C# and deterministic (plan_20261212_traffic P1): a spawn ring round the player filled by density per road class and hour
    /// up to a cap, IDM following on the lane links of a <see cref="TrafficNet"/> under each lane's speed profile, a seeded path choice at every
    /// node and one junction box lock per node (no rules beyond following and limits yet: P2), dead ends parked, the player as leader and
    /// obstacle, oriented-box contacts with the player. No Unity objects: the view draws <see cref="Cars"/>.
    /// </summary>
    public sealed class TrafficSim
    {
        public const int Capacity = 64;
        public readonly TrafficCar[] Cars = new TrafficCar[Capacity];
        public TrafficNet Net;
        /// <summary>Live vehicles at most (TRAFFIC NORMAL 32, LOW 12, OFF 0).</summary>
        public int Cap = 32;
        /// <summary>Density scale on the class table (the hour curve, the TRAFFIC level).</summary>
        public float Density = 1f;
        public ulong Seed = 0x7AFF1C;
        /// <summary>Game clock in seconds (the 60 s seeding bucket).</summary>
        public double Clock;
        public int LiveCount { get; private set; }
        public readonly List<TrafficHit> Hits = new List<TrafficHit>();
        /// <summary>This step's overlaps with the player, every step while touching (<see cref="TrafficPush"/>).</summary>
        public readonly List<TrafficPush> Pushes = new List<TrafficPush>();
        /// <summary>Added to each half size of a vehicle's contact box (mirrors, bumpers, and a car that never visibly sinks into
        /// another; owner 2026-12-21: "the crash box for other cars need to be bigger").</summary>
        public const float ContactMargin = 0.2f;

        // Ring (plan §3.1).
        public const float SpawnMin = 400f, SpawnBehindMin = 250f, SpawnMax = 1200f, RetireAt = 1500f, RetireBehind = 600f, NoSpawnInView = 250f;
        /// <summary>The ring's outer radius (≤ <see cref="SpawnMax"/>): smaller on the phone budget and the QUALITY far-traffic step.</summary>
        public float Reach = SpawnMax;
        /// <summary>How far out vehicles spawn now: <see cref="Reach"/>, or less where the cap fills nearer (towns).</summary>
        public float SpawnRadius { get; private set; } = SpawnMax;
        public const float RetireMargin = 300f, BinM = 50f;
        readonly float[] bins = new float[(int)(SpawnMax / BinM) + 1];
        readonly List<float> ringDist = new List<float>();
        public const float JunctionReach = 12f, JunctionClear = 8f, StopShort = 4f;
        /// <summary>Vehicles per km and direction at noon by class 0–4 (plan §3.2, from the default ÅDT).</summary>
        public static readonly float[] KPerKm = { 4f, 1.5f, 0.6f, 0.25f, 0.06f };
        /// <summary>
        /// The signal plants near the player and their clock (plan P2, signals): the caller fills them each frame. A vehicle stops at a stop line of
        /// its direction ahead while the line's group must stop (red, red+amber, a dark plant's red flash; <see cref="SignalCycle.MustStop"/> with
        /// no grace) and at amber when it can still stop at its comfortable rate; past the line it carries on.
        /// </summary>
        public readonly List<TrafficPlant> Plants = new List<TrafficPlant>();
        public double SignalTime;
        /// <summary>Stop lines farther ahead than this (m) are not looked at; the front stops this far short of the line.</summary>
        public const float SignalLook = 120f, SignalShort = 1f;

        /// <summary>The roadworks sites near the player (the caller fills them with <see cref="Plants"/>, which holds their lights): traffic goes round the
        /// closed lane at <see cref="RoadworksRules.TrafficKmh"/>, and none drives in while somebody comes the other way.</summary>
        public readonly List<RoadworksSite> Works = new List<RoadworksSite>();
        /// <summary>A vehicle hit between a site's lights drives on after this (s).</summary>
        public const float WorksClearS = 20f;

        /// <summary>The site the vehicle is at, its place in the site's frame (<paramref name="lat"/>: its own lane, not yet led round) and whether it
        /// drives with the site's axis; null away from sites.</summary>
        RoadworksSite WorksAt(int i, out float s, out float lat, out bool with)
        {
            s = lat = 0; with = false;
            if (Works.Count == 0) return null;
            var c = Cars[i];
            Net.Lanes[c.Lane].Pose(c.S, out _, out var t);
            var p = LaneAt(c, c.S);
            foreach (var w in Works)
                if (w.Project(p, out s, out lat, w.Half + 2f)) { var a = w.Tangent(s); double d = math.dot(a, t); if (math.abs(d) < 0.7) continue; with = d > 0; return w; }
            return null;
        }

        double2 Round(double2 p) { foreach (var w in Works) p = w.Round(p); return p; }

        /// <summary>Between the lights of a site, or within <paramref name="reach"/> m of them.</summary>
        bool InWorks(double2 p, float reach) { foreach (var w in Works) if (w.Project(p, out float s, out _, w.Half + 2f) && s > w.LineA - reach && s < w.LineB + reach) return true; return false; }

        /// <summary>Who is in each site's one lane now: bit 1 somebody driving with its axis, bit 2 against it (filled once a step).</summary>
        readonly List<int> inLane = new List<int>();

        /// <summary>Who is in a site's one lane at the last step: bit 1 with its axis, bit 2 against it (0 for a site not near).</summary>
        public int InLane(RoadworksSite w) { int k = Works.IndexOf(w); return k >= 0 && k < inLane.Count ? inLane[k] : 0; }

        void LookAtWorks(IReadOnlyList<TrafficObstacle> obstacles)
        {
            inLane.Clear();
            foreach (var w in Works)
            {
                int who = 0;
                void Add(double2 p, double2 dir)
                {
                    if (w.Project(p, out float x, out _, w.Half + 1f) && x > w.LineA + 2f && x < w.LineB - 2f && w.Over(x) > 0f) who |= math.dot(dir, w.Tangent(x)) > 0 ? 1 : 2;
                }
                for (int j = 0; j < Capacity; j++) if (Cars[j].Alive) { Pose(j, out var p, out var t, out _); Add(p, t); }
                if (obstacles != null) foreach (var o in obstacles) Add(o.Position, o.Forward);
                inLane.Add(who);
            }
        }

        /// <summary>
        /// At a roadworks site: the speed to keep, and a stop at the line (the gap to it, else +∞) while somebody is in the one lane coming the
        /// other way, whatever the lights say: a driver who ran the red, a car that was hit.
        /// </summary>
        void AtWorks(RoadworksSite w, float s, bool with, float length, float decel, ref float v0, ref float gap)
        {
            v0 = math.min(v0, w.SpeedCap(s, with, RoadworksRules.TrafficKmh(w.Kmh) / 3.6f, decel));
            float front = (with ? w.LineA - s : s - w.LineB) - length * 0.5f;
            int k = Works.IndexOf(w);
            if (front >= 0f && front <= SignalLook && k < inLane.Count && (inLane[k] & (with ? 2 : 1)) != 0) gap = math.min(gap, math.max(front - SignalShort, 0f));
        }

        /// <summary>The people along the road near the player (owner 2026-12-25), filled by the caller each frame.</summary>
        public readonly List<TrafficPerson> People = new List<TrafficPerson>();
        /// <summary>Looked at this far ahead (m); the clear metres beside them a vehicle wants and the least it passes with; how fast it moves over
        /// (m/s) and how much faster than them it goes by (m/s).</summary>
        public const float PeopleLook = 70f, PassRoom = 1.2f, PassRoomLeast = 0.6f, DodgeRate = 1.3f, PassBy = 8f;

        /// <summary>Town streets carry this many times the class density (plan §3.2).</summary>
        public const float TownFactor = 3f;

        /// <summary>
        /// A town street (plan §3.2): a posted OSM limit of 50 km/h or less off the trunk roads. In Norway 50 is the built-up default and lower limits
        /// are town and residential streets; rural roads mostly carry no OSM limit (or 60–80), so they keep the class density.
        /// </summary>
        public static bool TownStreet(RoadLink l) => l.Kmh > 0 && l.Kmh <= 50 && l.RoadClass >= 1;

        /// <summary>Vehicles per km and direction at noon on a link (all its lanes): the class table, ×<see cref="TownFactor"/> on town streets.</summary>
        public static float KOf(RoadLink l) => KPerKm[math.min((int)l.RoadClass, 4)] * (TownStreet(l) ? TownFactor : 1f);

        readonly Dictionary<long, (int owner, int inLane, int outLane, int count)> boxes = new Dictionary<long, (int, int, int, int)>();
        readonly List<int> ring = new List<int>();
        readonly List<float> ringWeight = new List<float>();
        float spawnTimer;
        int nextId = 1, spawned;
        bool fill = true;
        RallyRandom rng;

        public TrafficSim(TrafficNet net) { Net = net; rng = new RallyRandom(Seed); }

        /// <summary>Fill the ring at once on the next step (start, teleport, RECOVER): vehicles near the player but out of view too.</summary>
        public void Refill() { fill = true; spawnTimer = 0; }

        public void Clear()
        {
            for (int i = 0; i < Capacity; i++) Cars[i] = default;
            boxes.Clear(); LiveCount = 0;
        }

        /// <summary>The weekday hour curve (plan §1.3, % of the day per hour) over the noon share: 0.1 at night to 1.6 in the afternoon peak.</summary>
        static readonly float[] HourPct = { 0.6f, 0.5f, 0.5f, 0.5f, 0.7f, 1f, 3f, 7f, 8f, 6f, 5.5f, 5.5f, 5.5f, 5.5f, 6f, 8.5f, 9f, 6f, 5f, 4f, 3f, 2.5f, 2f, 1.5f };

        public static float HourFactor(float hour)
        {
            var pct = HourPct;
            int h = (int)math.floor(((hour % 24f) + 24f) % 24f);
            float f = hour - math.floor(hour);
            return math.lerp(pct[h], pct[(h + 1) % 24], f) / 5.5f;
        }

        /// <summary>The lane link a rebuilt net gives each vehicle (by its road link and lane number); vehicles whose link went are retired.</summary>
        public void Remap()
        {
            boxes.Clear();
            for (int i = 0; i < Capacity; i++)
            {
                ref var c = ref Cars[i];
                if (!c.Alive) continue;
                c.Lane = Net.Find(c.Link, c.LaneNo);
                if (c.Lane < 0) { c.Alive = false; continue; }
                // A dead end may go on now (the next region's roads arrived): choose again.
                c.Next = c.NextLink != null ? Net.Find(c.NextLink, c.NextLaneNo) : -1;
                if (c.Next == -1) c.NextLink = null;
                if (c.State == CarState.Parked) c.State = CarState.Driving;
                c.HeldNode = 0;
                c.Prev = -1;
            }
            Count();
        }

        void Count() { int n = 0; for (int i = 0; i < Capacity; i++) if (Cars[i].Alive) n++; LiveCount = n; }

        /// <summary>The vehicle's pose: lane centre and heading (E, N) in EPSG:25833, road height.</summary>
        public void Pose(int i, out double2 p, out double2 t, out float y)
        {
            var c = Cars[i];
            var type = VehicleSheet.All[c.Type];
            // Heading from the point half a wheelbase ahead: the front axle leads.
            p = At(c, c.S);
            var pa = At(c, c.S + type.Wheelbase * 0.5f);
            Net.Lanes[c.Lane].Pose(c.S, out _, out t);
            var d = pa - p; if (math.lengthsq(d) > 1e-6) t = math.normalize(d);
            if (c.Dodge != 0f || c.DodgeSlip != 0f)
            {
                var left = new double2(-t.y, t.x);
                p += left * c.Dodge;
                t = math.normalize(t + left * c.DodgeSlip);
            }
            y = Net.Lanes[c.Lane].Height(c.S);
        }

        /// <summary>Metres before and after a node over which the lane centre blends from one lane link into the next (lane centres of two
        /// links meet a node at different offsets: no sideways jump).</summary>
        public const float NodeBlend = 6f;

        /// <summary>The lane centre <paramref name="s"/> m along the vehicle's lane, blended across the node into its next or from its previous lane.</summary>
        double2 At(in TrafficCar c, float s) => Works.Count > 0 ? Round(LaneAt(c, s)) : LaneAt(c, s);

        double2 LaneAt(in TrafficCar c, float s)
        {
            var l = Net.Lanes[c.Lane];
            float len = l.Length;
            if (s > len && c.Next >= 0) { Net.Lanes[c.Next].Pose(s - len, out var q, out _); return q; }
            l.Pose(s, out var p, out _);
            float toEnd = len - s;
            if (c.Next >= 0 && toEnd < NodeBlend)
            {
                Net.Lanes[c.Next].Pose(0f, out var n0, out var t0);
                var other = n0 - t0 * toEnd;
                return math.lerp(p, other, 0.5 * (1 - toEnd / NodeBlend));
            }
            if (c.Prev >= 0 && c.Prev < Net.Lanes.Count && s < NodeBlend)
            {
                var pl = Net.Lanes[c.Prev];
                pl.Pose(pl.Length, out var e, out var te);
                var other = e + te * s;
                return math.lerp(p, other, 0.5 * (1 - s / NodeBlend));
            }
            return p;
        }

        /// <summary>
        /// One step: spawn and retire round <paramref name="player"/> (<paramref name="viewFwd"/>: the camera's ground heading), follow, choose
        /// paths, hold junction boxes, move, and test contacts with the obstacles (the player first). <see cref="Hits"/> holds this step's contacts.
        /// </summary>
        public void Step(float dt, double2 player, double2 viewFwd, IReadOnlyList<TrafficObstacle> obstacles)
        {
            Hits.Clear();
            Pushes.Clear();
            Clock += dt;
            if (Net == null || Net.Lanes.Count == 0) return;
            spawnTimer -= dt;
            if (spawnTimer <= 0f) { Ring(player, viewFwd); spawnTimer = 0.5f; }
            if (Works.Count > 0) LookAtWorks(obstacles);
            for (int i = 0; i < Capacity; i++) if (Cars[i].Alive) Drive(i, dt, obstacles);
            for (int i = 0; i < Capacity; i++) if (Cars[i].Alive) Move(i, dt);
            if (obstacles != null && obstacles.Count > 0) { Contacts(obstacles[0]); Beams(dt, obstacles); }
        }

        static bool InView(double2 p, double2 player, double2 viewFwd)
        {
            var d = p - player; double len = math.length(d);
            return len < 1e-3 || math.dot(d / len, viewFwd) > -0.2;
        }

        void Ring(double2 player, double2 viewFwd)
        {
            // Retire far and behind (plan §3.1).
            for (int i = 0; i < Capacity; i++)
            {
                ref var c = ref Cars[i];
                if (!c.Alive) continue;
                Net.Lanes[c.Lane].Pose(c.S, out var p, out _);
                double d = math.distance(p, player);
                if (d > math.min(RetireAt, SpawnRadius + RetireMargin) || d > RetireBehind && !InView(p, player, viewFwd)) Retire(i);
            }
            Count();
            // A lower cap (QUALITY, TRAFFIC LOW): the farthest go first.
            while (LiveCount > Cap)
            {
                int far = -1; double fd = -1;
                for (int i = 0; i < Capacity; i++)
                {
                    if (!Cars[i].Alive) continue;
                    Net.Lanes[Cars[i].Lane].Pose(Cars[i].S, out var p, out _);
                    double d = math.distancesq(p, player);
                    if (d > fd) { fd = d; far = i; }
                }
                Retire(far);
                LiveCount--;
            }
            // The ring's lanes and the target count.
            ring.Clear(); ringWeight.Clear(); ringDist.Clear();
            float reach = math.clamp(Reach, SpawnMin + 100f, SpawnMax);
            System.Array.Clear(bins, 0, bins.Length);
            float target = 0;
            for (int j = 0; j < Net.Lanes.Count; j++)
            {
                var l = Net.Lanes[j];
                double d = math.distance(l.Mid, player);
                if (d > reach + l.Length * 0.5f) continue;
                float k = KOf(l.Link) / TrafficNet.LanesOf(l.Link) * Density;
                float w = k * l.Length / 1000f;
                target += w;
                bins[math.min((int)(d / BinM), bins.Length - 1)] += w;
                ring.Add(j); ringWeight.Add(w); ringDist.Add((float)d);
            }
            // More road than the cap allows (a town): spawn only as far out as the cap fills at the real density, so the vehicles
            // are near the player and not thinned over the whole ring (they would rarely come into view).
            SpawnRadius = reach;
            if (target > Cap)
            {
                float cum = 0;
                for (int b = 0; b < bins.Length; b++)
                {
                    cum += bins[b];
                    if (cum >= Cap) { SpawnRadius = math.clamp((b + 1) * BinM, math.min(SpawnMin + 200f, reach), reach); break; }
                }
                if (SpawnRadius < reach)
                {
                    int n = 0; target = 0;
                    for (int k = 0; k < ring.Count; k++)
                    {
                        if (ringDist[k] > SpawnRadius + Net.Lanes[ring[k]].Length * 0.5f) continue;
                        ring[n] = ring[k]; ringWeight[n] = ringWeight[k]; ringDist[n] = ringDist[k]; target += ringWeight[k]; n++;
                    }
                    ring.RemoveRange(n, ring.Count - n); ringWeight.RemoveRange(n, ringWeight.Count - n); ringDist.RemoveRange(n, ringDist.Count - n);
                }
            }
            int want = math.min(Cap, (int)math.round(target));
            int tries = fill ? 400 : 8;
            for (int t = 0; t < tries && LiveCount < want; t++) TrySpawn(player, viewFwd, target);
            fill = false;
        }

        void TrySpawn(double2 player, double2 viewFwd, float sum)
        {
            if (ring.Count == 0) return;
            float x = rng.NextFloat() * sum;
            int pick = ring[ring.Count - 1];
            for (int k = 0; k < ring.Count; k++) { if (x < ringWeight[k]) { pick = ring[k]; break; } x -= ringWeight[k]; }
            var l = Net.Lanes[pick];
            float s = rng.NextFloat() * l.Length;
            l.Pose(s, out var p, out _);
            double d = math.distance(p, player);
            bool view = InView(p, player, viewFwd);
            if (d > SpawnRadius) return;
            if (view && d < (fill ? NoSpawnInView : SpawnMin)) return;
            if (!view && d < (fill ? 60f : SpawnBehindMin)) return;
            if (InWorks(p, SignalLook)) return;   // it could not stop at the lights any more
            for (int i = 0; i < Capacity; i++)
            {
                if (!Cars[i].Alive) continue;
                Net.Lanes[Cars[i].Lane].Pose(Cars[i].S, out var q, out _);
                if (math.distancesq(p, q) < 30.0 * 30.0) return;   // room to stand: no vehicle within 30 m
            }
            int slot = -1;
            for (int i = 0; i < Capacity; i++) if (!Cars[i].Alive) { slot = i; break; }
            if (slot < 0) return;
            // Identity from (link, 60 s game-clock bucket, spawn count): the same road at the same game time gets the same mix (plan §3.3).
            ulong bucket = (ulong)math.max(0, (long)(Clock / 60.0));
            ulong seed = Seed ^ ((ulong)l.Link.Id * 0x9E3779B97F4A7C15UL) ^ ((ulong)l.Link.From * 0xC2B2AE3D27D4EB4FUL) ^ (bucket * 0x165667B19E3779F9UL) ^ ((ulong)spawned * 0xD6E8FEB86659FD93UL);
            var r = new RallyRandom(seed);
            bool van = r.NextFloat() < 0.16f;   // vans: 16 % of light traffic by vehicle-km (SSB 2025)
            var group = van ? VehicleSheet.Vans : VehicleSheet.Cars;
            var type = VehicleSheet.Pick(group, r.NextFloat());
            int ti = System.Array.IndexOf(VehicleSheet.All, type);
            if (type.WhiteShare <= 0 || r.NextFloat() >= type.WhiteShare) r.NextFloat();   // the paint was drawn here until 2026-12-26 (VehicleSheet.Paint now): the rest of the draw, and so how everybody drives, stays as it was
            float limit = Net.KmhOf(l) / 3.6f;
            float v0 = math.min(limit, Net.Profile(l)[math.min((int)(s / TrafficNet.ProfileStep), Net.Profile(l).Length - 1)]);
            Cars[slot] = new TrafficCar
            {
                Alive = true, Id = nextId++, Lane = pick, Next = -1, Prev = -1, S = s, V = v0 * 0.9f, Type = (byte)ti, Paint = VehicleSheet.Paint(type, seed),
                Factor = r.Range(0.95f, 1.08f), Headway = 2f + r.Range(-0.3f, 0.3f), Seed = seed, Plate = VehicleSheet.Plate(r.NextFloat() < type.ElShare, (uint)r.NextU64()),
                Link = l.Link, LaneNo = l.Lane,
            };
            spawned++;
            LiveCount++;
        }

        /// <summary>
        /// A player's car that is moved, not driven (GPS tracking), stops for nobody: a vehicle ahead of it in its lane goes at least as fast as it, and one
        /// it would run into, or that would run into it, leaves the road. <paramref name="way"/>: the way it goes (unit).
        /// </summary>
        public void MakeWay(double2 p, double2 way, float speed)
        {
            for (int i = 0; i < Capacity; i++)
            {
                ref var c = ref Cars[i];
                if (!c.Alive) continue;
                Pose(i, out var at, out var goes, out _);
                var d = at - p;
                double along = math.dot(d, way), side = math.abs(d.x * -way.y + d.y * way.x);
                if (side > 2.6 || along < -10 || along > 15 + 2 * speed) continue;
                bool same = math.dot(goes, way) > 0.5;
                if (same && along > 9) { c.V = math.max(c.V, speed + 0.5f); continue; }
                if (math.abs(along) < (same ? 7 : 12) && side < (same ? 2.6 : 2.0)) Retire(i);
            }
        }

        void Retire(int i)
        {
            ReleaseBox(i);
            Cars[i].Alive = false;
        }

        void ReleaseBox(int i)
        {
            ref var c = ref Cars[i];
            if (c.HeldNode == 0) return;
            if (boxes.TryGetValue(c.HeldNode, out var b))
            {
                if (b.count <= 1) boxes.Remove(c.HeldNode); else boxes[c.HeldNode] = (b.owner == c.Id ? -1 : b.owner, b.inLane, b.outLane, b.count - 1);
            }
            c.HeldNode = 0;
        }

        /// <summary>Distance before a node from which its box is asked for: a firm stop (4 m/s²) to the stop point, at least <see cref="JunctionReach"/>.</summary>
        public static float BoxReach(float v, float length) => math.max(JunctionReach, v * v / (2f * 4f) + StopShort) + length;

        /// <summary>Room to stand past the junction: not driven into while the queue beyond it reaches back there (2026-12-25; the queue at a site's lights did).</summary>
        bool ExitFree(int lane, float length)
        {
            for (int j = 0; j < Capacity; j++)
                if (Cars[j].Alive && Cars[j].Lane == lane && Cars[j].V < 1.5f && Cars[j].S - VehicleSheet.All[Cars[j].Type].Length * 0.5f < JunctionClear + 1.5f * length + 2f) return false;
            return true;
        }

        /// <summary>The same stretch of road the other way.</summary>
        bool Back(int a, int b) { var x = Net.Lanes[a].Link; var y = Net.Lanes[b].Link; return x.Id == y.Id && x.From == y.To && x.To == y.From; }

        bool Straight(int a, int b) { var x = Net.Lanes[a]; x.Pose(x.Length, out _, out var t0); Net.Lanes[b].Pose(0f, out _, out var t1); return math.dot(t0, t1) > 0.95; }

        /// <summary>Take node <paramref name="node"/>'s box for the path (in, out): free, or held for the same path (a vehicle following) or, straight on, for the same path the other way (they pass each other in their own lanes; before 2026-12-25 a queue at a red light over a joint of two ways shut the road for those coming out).</summary>
        bool TakeBox(int i, long node, int inLane, int outLane)
        {
            ref var c = ref Cars[i];
            if (c.HeldNode == node) return true;
            if (boxes.TryGetValue(node, out var b))
            {
                if ((b.inLane != inLane || b.outLane != outLane) && !(Back(b.inLane, outLane) && Back(b.outLane, inLane) && Straight(inLane, outLane))) return false;
                boxes[node] = (b.owner, b.inLane, b.outLane, b.count + 1);
            }
            else boxes[node] = (c.Id, inLane, outLane, 1);
            if (c.HeldNode != 0) ReleaseBox(i);
            c.HeldNode = node;
            return true;
        }

        void Choose(int i)
        {
            ref var c = ref Cars[i];
            var l = Net.Lanes[c.Lane];
            if (l.Next == null || l.Next.Length == 0) { c.Next = -2; return; }
            l.Pose(l.Length, out _, out var tEnd);
            var r = new RallyRandom(c.Seed ^ (ulong)(c.Lane + 1) * 0x9E3779B97F4A7C15UL ^ (ulong)Clock);
            float sum = 0;
            foreach (int j in l.Next) sum += Weight(l, Net.Lanes[j], tEnd);
            float x = r.NextFloat() * sum;
            c.Next = l.Next[l.Next.Length - 1];
            foreach (int j in l.Next) { float w = Weight(l, Net.Lanes[j], tEnd); if (x < w) { c.Next = j; break; } x -= w; }
            var nl = Net.Lanes[c.Next];
            c.NextLink = nl.Link; c.NextLaneNo = nl.Lane;
            nl.Pose(0f, out _, out var t0);
            double cross = tEnd.x * t0.y - tEnd.y * t0.x;
            c.Indicator = (sbyte)(cross > 0.35 ? -1 : cross < -0.35 ? 1 : 0);
            // The turn through the node: the path blends over 2 × NodeBlend m, so its radius is about that over the turn angle.
            float turn = (float)math.abs(math.atan2(cross, math.dot(tEnd, t0)));
            c.TurnV = turn > 0.05f ? Idm.CurveSpeed(2f * NodeBlend / turn) : float.PositiveInfinity;
        }

        /// <summary>Path weight (plan §2.3): straight on, and the same or a higher class, are favoured.</summary>
        static float Weight(LaneLink from, LaneLink to, double2 tEnd)
        {
            to.Pose(0f, out _, out var t0);
            float straight = (float)math.max(0, math.dot(tEnd, t0));
            float cls = to.Link.RoadClass <= from.Link.RoadClass ? 1f : 0.4f;
            return (0.15f + 2f * straight * straight) * cls;
        }

        void Drive(int i, float dt, IReadOnlyList<TrafficObstacle> obstacles)
        {
            ref var c = ref Cars[i];
            var type = VehicleSheet.All[c.Type];
            var l = Net.Lanes[c.Lane];
            c.HitCooldown = math.max(0f, c.HitCooldown - dt);
            if (c.State == CarState.Crashed)
            {
                c.A = -0.7f * 9.81f;
                c.Back = 0f;
                if (c.V > 0f) return;
                Pose(i, out var at, out var along, out _);
                if (Works.Count == 0 || !InWorks(at, 5f)) { GiveWay(ref c, i, at, along, dt, obstacles); return; }
                if (c.Touching || (c.StoodInWorks += dt) < WorksClearS) return;
                c.State = CarState.Driving; c.StoodInWorks = 0f;
            }
            float toEnd = l.Length - c.S;
            if (c.Next == -1 && toEnd < 80f) Choose(i);
            // v0: the profile here and the look-ahead brake to every lower point within the braking distance (plan §2.2).
            var prof = Net.Profile(l);
            float v0 = prof[math.min((int)(c.S / TrafficNet.ProfileStep), prof.Length - 1)] * c.Factor;
            float b = type.DecelComfort;
            float reach = c.V * c.V / (2f * b) + 10f;
            for (int k = (int)(c.S / TrafficNet.ProfileStep) + 1; k < prof.Length && (k * TrafficNet.ProfileStep - c.S) < reach; k++)
            {
                float d = k * TrafficNet.ProfileStep - c.S;
                v0 = math.min(v0, math.sqrt(prof[k] * prof[k] * c.Factor * c.Factor + 2f * b * math.max(d - 5f, 0f)));
            }
            if (c.Next >= 0 && toEnd < reach)
            {
                var np = Net.Profile(Net.Lanes[c.Next]);
                float vIn = math.min(np[0], c.TurnV);   // slow for the turn: through the node at its curve speed
                v0 = math.min(v0, math.sqrt(vIn * vIn + 2f * b * math.max(toEnd - NodeBlend, 0f)));
            }
            if (c.Prev >= 0 && c.S < NodeBlend && c.TurnV < v0) v0 = c.TurnV;   // still in the turn
            v0 = math.max(v0, 1f);
            // Leader: the nearest vehicle ahead on this lane or on the planned next one; a stop target at a held box or a dead end.
            float gap = float.PositiveInfinity, dv = 0f;
            bool first = true;   // the first in line on this lane before the node
            for (int j = 0; j < Capacity; j++)
            {
                if (j == i || !Cars[j].Alive) continue;
                ref var o = ref Cars[j];
                float half = (type.Length + VehicleSheet.All[o.Type].Length) * 0.5f;
                float g = float.PositiveInfinity;
                if (o.Lane == c.Lane && o.S > c.S) { g = o.S - c.S - half; first = false; }
                else if (c.Next >= 0 && o.Lane == c.Next) g = toEnd + o.S - half;
                if (g < gap) { gap = g; dv = c.V - o.V; }
            }
            // A signal that says stop: a standing leader at its stop line; a vehicle waiting at it neither holds nor asks for the node's box
            // (the crossing traffic has green through it).
            float red = Plants.Count > 0 ? SignalGap(i, type.Length, b) : float.PositiveInfinity;
            var works = WorksAt(i, out float ws, out float wlat, out bool with);
            if (works != null) AtWorks(works, ws, with, type.Length, b, ref v0, ref red);
            if (red < gap) { gap = red; dv = c.V; }
            bool waits = red < float.PositiveInfinity && red < toEnd;
            if (waits && c.HeldNode == l.Link.To) ReleaseBox(i);
            // Standing in the queue at a site's light with its tail still in a junction: those who come out of the one lane may turn off there, or nobody
            // gets on (they wait for the junction, the queue for them).
            if (works != null && red < float.PositiveInfinity && c.V < 0.3f) ReleaseBox(i);
            if (c.Next == -2)
            {
                float g = toEnd - type.Length * 0.5f;   // the front stops s0 short of the road's end
                if (g < gap) { gap = g; dv = c.V; }
            }
            else if (!waits && c.Next >= 0 && first && toEnd < BoxReach(c.V, type.Length) && (c.HeldNode != l.Link.To && !ExitFree(c.Next, type.Length) || !TakeBox(i, l.Link.To, c.Lane, c.Next)))
            {
                // The box is another path's: stop short of the node. Asked for from where a firm stop (4 m/s²) still makes the line, and only by
                // the first vehicle in line (a vehicle behind a leader with another path would hold the box its leader waits for).
                float g = toEnd - StopShort - type.Length * 0.5f;
                if (g < gap) { gap = g; dv = c.V; }
            }
            // The player and ghosts in the lane ahead: leaders (plan §2.6).
            if (obstacles != null)
            {
                Pose(i, out var p, out var t, out _);
                var n = new double2(-t.y, t.x);
                foreach (var ob in obstacles)
                {
                    var d = ob.Position - p;
                    double along = math.dot(d, t), lat = math.dot(d, n);
                    // Round a closed lane the way ahead is not straight on: against where this vehicle will be there (a car waiting in its own lane
                    // at the other light is no leader).
                    if (works != null && along > 0 && works.Project(ob.Position, out float os, out float olat)) lat = olat - works.Line(os, wlat);
                    if (along <= 0 || along > 120 || math.abs(lat) > 1.6 + ob.HalfWidth) continue;
                    float g = (float)along - type.Length * 0.5f - ob.HalfLength;
                    if (g < gap) { gap = g; dv = c.V - (float)math.dot(ob.Velocity, t); }
                }
            }
            GoRound(i, ref v0, ref gap, ref dv, obstacles);
            c.A = Idm.Accel(c.V, v0, gap, dv, type.AccelMax, b, 2f, c.Headway, Idm.EmergencyCar);
            if (c.Next == -2 && c.V < 0.1f && toEnd < type.Length * 0.5f + 4f) c.State = CarState.Parked;
        }

        /// <summary>
        /// Somebody at the road's edge ahead (<see cref="People"/>): the vehicle moves over to pass with <see cref="PassRoom"/> (at least
        /// <see cref="PassRoomLeast"/> on a narrow road) and goes by slowly, over the middle only while nobody comes the other way; until it is beside its
        /// way round it follows them like a slow vehicle, so it never touches them. Behind them it goes back into its lane.
        /// </summary>
        void GoRound(int i, ref float v0, ref float gap, ref float dv, IReadOnlyList<TrafficObstacle> obstacles)
        {
            ref var c = ref Cars[i];
            c.DodgeTo = 0f;
            if (People.Count == 0) return;
            var type = VehicleSheet.All[c.Type];
            var l = Net.Lanes[c.Lane];
            float len = type.Length * 0.5f, wide = type.Width * 0.5f, toEnd = l.Length - c.S;
            Pose(i, out var me, out _, out _);
            foreach (var person in People)
            {
                if (math.distancesq(person.Position, me) > PeopleLook * PeopleLook) continue;
                // Where he is along this lane's link (or the next one) and left of its centre line.
                var on = l; float from = 0f;
                if (!Along(l, person.Position, out float s, out float lat))
                {
                    if (c.Next < 0) continue;
                    on = Net.Lanes[c.Next]; from = l.Length;
                    if (!Along(on, person.Position, out s, out lat)) continue;
                }
                float ahead = from + s - c.S, clear = ahead - len - person.HalfLength;   // m to him
                if (ahead < -(len + person.HalfLength + 1.5f)) continue;
                float half = on.Link.Half > 0 ? on.Link.Half : 3f;
                if (lat > 0f && on.Offset < 0f) continue;   // on the other side of the road: the other lane's
                on.Pose(s, out _, out var t);
                float his = (float)math.dot(person.Velocity, t);
                float need = lat + 0.3f + wide - on.Offset;   // the lane shift at which the bodies would just touch
                float most = half + 0.2f - wide - on.Offset;  // as far over as the road goes
                float to = math.min(need + PassRoom, most);
                if (to <= 0f) continue;                       // passes with room from its lane
                bool over = on.Offset + to + wide > 0.1f && on.Link.Oneway == 0;
                bool beside = clear < 0f, may = to >= need + PassRoomLeast && (beside || !over || MiddleFree(i, math.max(clear, 0f), his, obstacles));
                if (may && clear < 45f) c.DodgeTo = math.max(c.DodgeTo, to);
                else if (beside) c.DodgeTo = math.max(c.DodgeTo, c.Dodge);
                if (beside || c.Dodge >= need + 0.8f * PassRoomLeast)
                {
                    if (clear < 20f) v0 = math.min(v0, math.max(his, 0f) + PassBy);
                    continue;
                }
                if (clear < gap) { gap = math.max(clear, 0.1f); dv = c.V - math.max(his, 0f); }
            }
        }

        /// <summary>A point's place on a lane's link: m along it and m left of its centre line; false past its ends or further than its road and shoulder from it.</summary>
        static bool Along(LaneLink l, double2 p, out float s, out float lat)
        {
            var pts = l.Link.Points;
            double best = double.PositiveInfinity; s = lat = 0f;
            for (int k = 0; k + 1 < pts.Count; k++)
            {
                var ab = pts[k + 1] - pts[k]; double len2 = math.lengthsq(ab);
                if (len2 < 1e-6) continue;
                double f = math.dot(p - pts[k], ab) / len2;
                if (f < 0 && k == 0 || f > 1 && k == pts.Count - 2) continue;
                f = math.saturate(f);
                double d = math.distancesq(p, pts[k] + ab * f);
                if (d >= best) continue;
                best = d; s = math.lerp(l.S[k], l.S[k + 1], (float)f); lat = (float)((ab.x * (p.y - pts[k].y) - ab.y * (p.x - pts[k].x)) / math.sqrt(len2));
            }
            float reach = (l.Link.Half > 0 ? l.Link.Half : 3f) + 2f;
            return best < reach * reach;
        }

        /// <summary>Nobody comes the other way, stands there or overtakes for as long as passing somebody <paramref name="clear"/> m ahead takes.</summary>
        bool MiddleFree(int i, float clear, float his, IReadOnlyList<TrafficObstacle> obstacles)
        {
            ref var c = ref Cars[i];
            Pose(i, out var p, out var t, out _);
            float mine = math.max(c.V, 5f), time = (clear + 15f) / math.max(mine - his, 3f), reach = time * mine + 10f;
            bool In(double2 q, double2 v)
            {
                var d = q - p; double along = math.dot(d, t), across = math.dot(d, new double2(-t.y, t.x)), go = math.dot(v, t);
                return along > -8 && along < reach + math.max(0, -go) * time && across > 0.8 && across < 8 && (go < 1 || along < 8);
            }
            for (int j = 0; j < Capacity; j++)
            {
                if (j == i || !Cars[j].Alive) continue;
                Pose(j, out var q, out var tq, out _);
                if (In(q, tq * Cars[j].V)) return false;
            }
            if (obstacles != null) foreach (var o in obstacles) if (In(o.Position, o.Velocity)) return false;
            return true;
        }

        /// <summary>
        /// The gap (m, front bumper to <see cref="SignalShort"/> before the line) to the nearest stop line ahead of vehicle <paramref name="i"/> that says
        /// stop for it now; +∞ when none. Amber stops only a vehicle that still can at <paramref name="decel"/> (else it clears on amber).
        /// </summary>
        public float SignalGap(int i, float length, float decel)
        {
            ref var c = ref Cars[i];
            Pose(i, out var p, out var t, out _);
            float best = float.PositiveInfinity;
            foreach (var plant in Plants)
            {
                if (math.distancesq(plant.Centre, p) > (SignalLook + 60.0) * (SignalLook + 60.0)) continue;
                foreach (var line in plant.Lines)
                {
                    if (math.dot(t, line.Dir) < 0.7) continue;
                    double ahead = math.dot(line.Point - p, line.Dir);
                    float front = (float)ahead - length * 0.5f;
                    if (front < 0f || ahead > SignalLook) continue;   // the nose is over the line: committed
                    var at = p + line.Dir * ahead;
                    if (math.abs(math.dot(at - line.Point, new double2(-line.Dir.y, line.Dir.x))) > line.Half) continue;
                    bool stop = SignalCycle.MustStop(plant, line.Group, SignalTime, 0);
                    if (!stop && plant.Kind == PlantKind.Cycle && SignalCycle.Vehicle(plant, line.Group, SignalTime) == SignalState.Amber)
                        stop = front - SignalShort > c.V * c.V / (2f * decel);
                    if (stop) best = math.min(best, math.max(front - SignalShort, 0f));
                }
            }
            return best;
        }

        /// <summary>A vehicle the player hit or touched waits so long (s), backs away at this speed (m/s) to this distance (m), and lets him by.</summary>
        public const float GiveWayS = 3f, BackSpeed = 1.5f, BackGap = 8f;

        /// <summary>
        /// After a contact a vehicle stood where it was for good: nose to nose with the player who held the gas, or beside him after a touch at 7 km/h by a traffic light (28 Dec 2026). Now it drives on once he is out of
        /// its way; while he is in it, it backs off along its lane and a little to its right, as far as nobody is behind it, and waits there.
        /// </summary>
        void GiveWay(ref TrafficCar c, int i, double2 at, double2 way, float dt, IReadOnlyList<TrafficObstacle> obstacles)
        {
            if ((c.StoodHit += dt) < GiveWayS || obstacles == null || obstacles.Count == 0) return;
            var me = obstacles[0]; var type = VehicleSheet.All[c.Type]; var d = me.Position - at; var left = new double2(-way.y, way.x);
            double turn = math.abs(math.dot(me.Forward, way)), across = math.sqrt(math.max(0.0, 1 - turn * turn));
            double gap = math.dot(d, way) - type.Length * 0.5 - me.HalfLength * turn - me.HalfWidth * across, aside = math.abs(math.dot(d, left)) - type.Width * 0.5 - me.HalfWidth * turn - me.HalfLength * across;
            if (math.dot(d, way) < 0 || gap > BackGap + 4f || aside > 0.3) { c.State = CarState.Driving; c.StoodHit = 0f; return; }
            if (gap < BackGap && c.S > type.Length * 0.5f + 1f && !AnyoneBehind(i, at, way, type, obstacles)) c.Back = BackSpeed;
        }

        /// <summary>A vehicle, a friend, an animal or a walker within a car's length and a half behind it.</summary>
        bool AnyoneBehind(int i, double2 at, double2 way, VehicleType type, IReadOnlyList<TrafficObstacle> obstacles)
        {
            bool There(double2 p, float half) { var d = p - at; double behind = -math.dot(d, way) - type.Length * 0.5 - half; return behind > -half - 1 && behind < 3 && math.abs(d.x * -way.y + d.y * way.x) < type.Width * 0.5 + 1.2; }
            for (int j = 0; j < Capacity; j++) if (j != i && Cars[j].Alive) { Pose(j, out var p, out _, out _); if (There(p, VehicleSheet.All[Cars[j].Type].Length * 0.5f)) return true; }
            for (int k = 1; k < obstacles.Count; k++) if (There(obstacles[k].Position, obstacles[k].HalfLength)) return true;
            foreach (var p in People) if (There(p.Position, p.HalfLength)) return true;
            return false;
        }

        void Move(int i, float dt)
        {
            ref var c = ref Cars[i];
            if (c.State == CarState.Crashed && c.Back > 0f) { c.S -= c.Back * dt; c.Dodge = math.max(c.Dodge - 0.3f * dt, math.min(c.Dodge, -0.5f)); return; }
            c.V = math.max(0f, c.V + c.A * dt);
            if (c.State == CarState.Parked) c.V = 0f;
            c.S += c.V * dt;
            float over = math.clamp(c.DodgeTo - c.Dodge, -DodgeRate * dt, DodgeRate * dt) * math.saturate(c.V / 3f);
            c.Dodge += over;
            c.DodgeSlip += (math.clamp(over / math.max(dt * c.V, 1e-3f), -0.2f, 0.2f) - c.DodgeSlip) * math.saturate(6f * dt);
            if (c.Dodge == 0f && math.abs(c.DodgeSlip) < 1e-3f) c.DodgeSlip = 0f;
            var l = Net.Lanes[c.Lane];
            if (c.HeldNode != 0 && c.HeldNode != l.Link.To && c.S > JunctionClear + VehicleSheet.All[c.Type].Length) ReleaseBox(i);
            if (c.S > l.Length)
            {
                if (c.Next >= 0)
                {
                    c.S -= l.Length;
                    c.Prev = c.Lane;
                    c.Lane = c.Next; c.Next = -1; c.Indicator = 0;   // TurnV kept until the vehicle is clear of the node
                    var nl = Net.Lanes[c.Lane];
                    c.Link = nl.Link; c.LaneNo = nl.Lane; c.NextLink = null;
                }
                else { c.S = l.Length; c.V = 0f; }
            }
        }

        /// <summary>Dark enough for the high beam (HeadlightRule.HighBelowEv); set by the game.</summary>
        public bool Dark;
        /// <summary>Where every live vehicle is and which way it goes, from the last step (<see cref="Contacts"/>): for whoever asks about all of them without a pose each.</summary>
        public readonly double2[] SeenAt = new double2[Capacity]; public readonly float2[] SeenWay = new float2[Capacity];
        /// <summary>Vehicles that look for others in one step: each looks about seven times a second at 60 steps.</summary>
        const int LookEach = 8;
        int looking;

        /// <summary>The high beams (HeadlightRule): up on a dark road out of town while nobody comes the other way or drives ahead.</summary>
        void Beams(float dt, IReadOnlyList<TrafficObstacle> obstacles)
        {
            for (int n = 0; n < LookEach; n++, looking = (looking + 1) % Capacity)
            {
                ref var c = ref Cars[looking];
                if (!c.Alive) continue;
                if (!Dark || c.State != CarState.Driving || TownStreet(Net.Lanes[c.Lane].Link)) { c.High = false; continue; }
                c.High = !c.Dip.Step(MeetsAny(SeenAt[looking], SeenWay[looking], c.Dip.Dipped, looking) || MeetsAny(obstacles, SeenAt[looking], SeenWay[looking], c.Dip.Dipped), dt * Capacity / LookEach);
            }
        }

        static bool MeetsAny(IReadOnlyList<TrafficObstacle> obstacles, double2 p, float2 way, bool dipped)
        {
            for (int k = 0; k < obstacles.Count; k++) if (obstacles[k].Mass > 600f && HeadlightRule.Meets((float2)(obstacles[k].Position - p), way, (float2)obstacles[k].Forward, dipped)) return true;   // not for a moose
            return false;
        }

        /// <summary>Whether a driver at a place, going that way, has to dip for any of the traffic (<paramref name="but"/>: himself).</summary>
        public bool MeetsAny(double2 p, float2 way, bool dipped, int but = -1)
        {
            for (int j = 0; j < Capacity; j++) if (j != but && Cars[j].Alive && HeadlightRule.Meets((float2)(SeenAt[j] - p), way, SeenWay[j], dipped)) return true;
            return false;
        }

        void Contacts(TrafficObstacle player)
        {
            for (int i = 0; i < Capacity; i++)
            {
                ref var c = ref Cars[i];
                if (!c.Alive) continue;
                Pose(i, out var p, out var t, out _);
                SeenAt[i] = p; SeenWay[i] = (float2)t;
                if (math.distancesq(p, player.Position) > 30.0 * 30.0) { c.Touching = false; continue; }
                var type = VehicleSheet.All[c.Type];
                bool touching = Obb.Overlap(p, t, type.Length * 0.5f + ContactMargin, type.Width * 0.5f + ContactMargin, player.Position, player.Forward, player.HalfLength, player.HalfWidth, out var normal, out double depth);
                if (touching) Pushes.Add(new TrafficPush { Car = i, Normal = normal, Depth = (float)depth });
                bool start = touching && !c.Touching && c.HitCooldown <= 0f;
                c.Touching = touching;
                if (!start) continue;
                var rel = player.Velocity - t * c.V;
                float closing = (float)math.max(0, -math.dot(rel, normal));
                if (closing < 1.5f && math.dot(player.Position - p, t) < 0) continue;   // leaned on from behind it drives on (pushed apart all the same: Pushes); it was stopped anew every three seconds
                Hits.Add(new TrafficHit { Car = i, Normal = normal, ClosingSpeed = closing, Mass = type.Mass });
                c.HitCooldown = 2f;
                if (closing > 5f || c.State != CarState.Crashed) c.StoodHit = 0f;   // (nudged while it backs away it goes on backing)
                c.State = CarState.Crashed;
                c.Indicator = 0;
                ReleaseBox(i);
            }
        }
    }

    /// <summary>2D oriented boxes, separating axis test (plan §2.6 contacts).</summary>
    public static class Obb
    {
        /// <summary>True when box A (centre, unit forward, half length, half width) and box B overlap; <paramref name="normal"/> is the axis of
        /// least overlap, pointing from A to B.</summary>
        public static bool Overlap(double2 ca, double2 fa, float la, float wa, double2 cb, double2 fb, float lb, float wb, out double2 normal)
            => Overlap(ca, fa, la, wa, cb, fb, lb, wb, out normal, out _);

        /// <summary><see cref="Overlap(double2, double2, float, float, double2, double2, float, float, out double2)"/> with the overlap
        /// along <paramref name="normal"/> (<paramref name="depth"/>, m): moving B that far along the normal separates the boxes.</summary>
        public static bool Overlap(double2 ca, double2 fa, float la, float wa, double2 cb, double2 fb, float lb, float wb, out double2 normal, out double depth)
        {
            double best = double.MaxValue;
            double2 nrm = default;
            var d = cb - ca;
            var sa = new double2(-fa.y, fa.x); var sb = new double2(-fb.y, fb.x);
            bool hit = Axis(fa) && Axis(sa) && Axis(fb) && Axis(sb);
            normal = nrm;
            depth = hit ? best : 0;
            return hit;

            bool Axis(double2 ax)
            {
                double ra = la * math.abs(math.dot(fa, ax)) + wa * math.abs(math.dot(sa, ax));
                double rb = lb * math.abs(math.dot(fb, ax)) + wb * math.abs(math.dot(sb, ax));
                double over = ra + rb - math.abs(math.dot(d, ax));
                if (over <= 0) return false;
                if (over < best) { best = over; nrm = math.dot(d, ax) >= 0 ? ax : -ax; }
                return true;
            }
        }
    }
}
