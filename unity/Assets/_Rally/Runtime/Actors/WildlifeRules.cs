using System;
using System.Collections.Generic;
using Rally.Core;
using Unity.Mathematics;

namespace Rally.Actors
{
    /// <summary>A point of the route as the wildlife rules see it: where (WGS84) and how high (m above sea level).</summary>
    public struct WildSite
    {
        public double Lat, Lon;
        public float Height;
        /// <summary>The protected area there (WildlifeAreas.Reserve), none by default.</summary>
        public ReserveKind Reserve;
        /// <summary>In a town, village or city district (WildlifeAreas.PlaceName / DistrictName): no loose sheep, no lynx.</summary>
        public bool Town;
        public WildSite(double lat, double lon, float height, ReserveKind reserve = ReserveKind.None, bool town = false) { Lat = lat; Lon = lon; Height = height; Reserve = reserve; Town = town; }
    }

    /// <summary>When the sector is planned: the local (Norwegian) date and time, the sun's apparent elevation at the place, and <c>&amp;rudolph</c>.</summary>
    public struct WildTime
    {
        public DateTime Local;
        public double SunDeg;
        public bool ForceRudolph;
        public WildTime(DateTime local, double sunDeg, bool forceRudolph = false) { Local = local; SunDeg = sunDeg; ForceRudolph = forceRudolph; }
    }

    public enum DayLight : byte { Night, Twilight, Day }

    /// <summary>
    /// How often reindeer, bears and wolves meet the car (owner 2026-12-11: "Add a probability for seeing reindeers in the reindeer
    /// areas in norway. During december a few (5%) of these should have a red shining nose(Rudulf). Similarly bears and wolfs should
    /// be possible to see in the corresponding areas. Bears are not seen in winter."). Pure rules: the base rate of the area
    /// (<see cref="WildlifeAreas"/>) × the season × the light × the height (wild reindeer) gives encounters per 100 km;
    /// <see cref="Plan"/> places them along a sector deterministically. Only the distribution counts, not the road: a town street or a
    /// motorway inside an area sees them as often as a forest road (owner 2026-12-11: "Animals should stray where they are distributed
    /// independent of roads"). The rates are per 100 km of road at the default animal density 2. Since 2026-12-23 also sheep on the
    /// summer fjell, lynx and red foxes (tasks/plan_20261217_more_mammals.md).
    /// </summary>
    public static class WildlifeRules
    {
        // Encounters per 100 km (density 2, full season, daylight factor 1). A reindeer encounter is a herd. Owner 2026-12-17:
        // rare and real, as a driver meets them (tasks/plan_20261217_animal_rates.md); a 2-hour drive is ~140 km.
        public const float ReindeerFinnmarkPer100Km = 3f;    // a herd every ~30 km in Finnmark in winter: "fairly common"
        public const float ReindeerHerdingPer100Km = 1f;     // elsewhere in the herding areas: about one a 2-hour drive
        public const float ReindeerWildPer100Km = 0.4f;      // wild herds, above the tree line: they shun the roads
        public const float BearPer100Km = 0.03f;             // in the bear regions, awake: most drivers never see one
        public const float WolfZonePer100Km = 0.02f;         // in the wolf zone: rarer still
        public const float WolfWandererPer100Km = 0.0008f;   // a lone wanderer anywhere else in Norway
        public const float RudolphShare = 0.05f;             // of the reindeer in December
        /// <summary>
        /// Moose in national parks and nature reserves below the tree line, before the reserve factor (owner 2026-12-21: "In nature
        /// reserves etc there should be more birds and wildlife"): a stream of its own beside the moose of the NVDB wildlife
        /// stretches (SpawnRules), so those stay where they were. ×2 in a national park: about one in a 100 km at dusk.
        /// </summary>
        public const float ReserveMoosePer100Km = 0.35f;
        /// <summary>
        /// Red and roe deer groups per 100 km at dusk in their heartland (owner 2026-12-21: "seeing very few red deer and other
        /// mammals"; a 20–30 min drive in red deer country at dusk should show several). Most are seen grazing in the fields and
        /// at the forest edge beside the road (<see cref="DeerGrazeShare"/>), some step across it. ~2.2 red deer groups per 10 km
        /// at dusk in Sunnfjord, ~0.8 by day.
        /// </summary>
        public const float RedDeerPer100Km = 22f, RoeDeerPer100Km = 14f;
        public const float DeerGrazeShare = 0.8f, DeerMinGap = 250f;
        public const float DefaultDensity = 2f;              // GameController.ActorDensity's default

        public const float ReindeerMinGap = 400f, BearMinGap = 3000f, WolfMinGap = 3000f, ReserveMooseMinGap = 600f;

        // Sheep, lynx, red fox (2026-12-23, tasks/plan_20261217_more_mammals.md), per 100 km at factor 1. A sheep encounter is a small flock.
        public const float SheepFjellPer100Km = 4f;          // on the fjell in summer: a flock every ~25 km, often on the road
        public const float SheepLowlandShare = 0.2f;         // valley and lowland roads: fenced fields, fewer loose sheep
        public const float SheepFinnmarkShare = 0.3f;        // reindeer country: few sheep
        public const float LynxPer100Km = 0.008f;            // in the forest everywhere, the shyest of all: rarer than a bear or a wolf where those live
        public const float FoxPer100Km = 1.5f;               // everywhere (×1.5 at dusk and at night: ~2.2, about 3 a 2-hour drive)
        public const float SheepMinGap = 1500f, LynxMinGap = 5000f, FoxMinGap = 800f;
        /// <summary>A flock lies on, or walks into, the carriageway only where a driver sees it from this far, both ways (<see cref="InSight"/>).</summary>
        public const float SheepSightM = 100f;

        /// <summary>
        /// Sheep graze the outfields (utmark) from about 1 June (the release, sleppet) to mid-September, when they are gathered home
        /// (sanking); none are out from 16 September to the end of May.
        /// </summary>
        public static bool SheepOut(DateTime local) => local.Month >= 6 && (local.Month < 9 || (local.Month == 9 && local.Day <= 15));

        /// <summary>
        /// The share of the fjell rate by height: full on the open fjell and the summer pastures (from 250 m under the tree line), down
        /// to <see cref="SheepLowlandShare"/> 550 m under it (valley roads between fenced fields).
        /// </summary>
        public static float SheepHeight(float metres, double lat) => math.lerp(SheepLowlandShare, 1f, math.saturate((metres - (TreeLine(lat) - 550f)) / 300f));

        /// <summary>Below the tree line (the forest): 1, fading to <paramref name="above"/> over 200 m round it.</summary>
        public static float Forest(float metres, double lat, float above) => math.lerp(1f, above, math.saturate((metres - (TreeLine(lat) - 100f)) / 200f));

        /// <summary>
        /// Whether a driver sees something 0.4 m high on the road at <paramref name="s"/> from <see cref="SheepSightM"/> m before it, from
        /// either side, by the road's own line alone: no bend whose arc leaves the straight view by more than 6 m (a radius of ~200 m)
        /// and no crest above the line from the driver's eye (1.2 m). About 100 km/h to a stop on dry asphalt.
        /// </summary>
        public static bool InSight(Func<float, WildSite> siteAt, float s, float from, float to)
        {
            const float step = 20f;
            var target = siteAt(s);
            double kx = 111320.0 * math.cos(math.radians(target.Lat)), ky = 111320.0;
            float2 Flat(in WildSite p) => new float2((float)((p.Lon - target.Lon) * kx), (float)((p.Lat - target.Lat) * ky));
            for (int dir = -1; dir <= 1; dir += 2)
            {
                float reach = math.min(SheepSightM, dir < 0 ? s - from : to - s);
                if (reach < step * 2f) continue;
                var eye = siteAt(s + dir * reach);
                float2 view = Flat(eye);
                float len = math.max(1f, math.length(view));
                for (float d = step; d < reach; d += step)
                {
                    var p = siteAt(s + dir * d);
                    float2 q = Flat(p);
                    if (math.abs(q.x * view.y - q.y * view.x) / len > 6f) return false;
                    if (p.Height > math.lerp(target.Height + 0.4f, eye.Height + 1.2f, d / reach)) return false;
                }
            }
            return true;
        }

        // ---- season -------------------------------------------------------------------------------------------------

        /// <summary>
        /// Reindeer by month (wild reindeer always; herds only without the bundle's seasonal pastures, see <see cref="HerdSeason"/>): herds are lower in summer (Jun–Aug 0.5: up on the high summer pastures and the coast, out of the
        /// insects), 0.8 in the autumn (Sep–Nov: gathering and slaughter), 0.9 in May (calving), 1 from December to April
        /// (on the winter pastures of the inland plateaus, along the roads and the ploughed verges).
        /// </summary>
        public static float ReindeerSeason(int month) => month switch { 6 or 7 or 8 => 0.5f, 9 or 10 or 11 => 0.8f, 5 => 0.9f, _ => 1f };

        /// <summary>Share of the herding rate outside the current season's pasture (herds on the move between pastures, strays).</summary>
        public const float OffPastureShare = 0.25f;

        /// <summary>
        /// The season factor of semi-domestic herds: with the bundle's seasonal pastures 1 in the pasture of the month's season
        /// (<see cref="WildlifeAreas.PastureOf"/>: the inland plateaus of Finnmark in winter, the coast and the high fjell in summer)
        /// and <see cref="OffPastureShare"/> elsewhere in the herding area; without them the month factor <see cref="ReindeerSeason"/>.
        /// </summary>
        public static float HerdSeason(in WildSite at, int month) => WildlifeAreas.HasPastures
            ? (WildlifeAreas.InSeasonPasture(at.Lat, at.Lon, month) ? 1f : OffPastureShare)
            : ReindeerSeason(month);

        /// <summary>
        /// The bears' den season by latitude (day of a non-leap year): they go in from ~5 November at 60° N to ~15 October at
        /// 70° N and come out from ~15 April at 60° to ~5 May at 70° (later and longer in the north, as the snow lies longer).
        /// </summary>
        public static (int enter, int leave) DenDays(double lat)
        {
            float t = math.saturate((float)(lat - 60.0) / 10f);
            return ((int)math.round(math.lerp(309f, 288f, t)), (int)math.round(math.lerp(105f, 125f, t)));
        }

        /// <summary>True while bears sleep in their dens at that latitude (never seen then).</summary>
        public static bool BearInDen(DateTime local, double lat)
        {
            int doy = new DateTime(2001, local.Month, math.min(local.Day, DateTime.DaysInMonth(2001, local.Month))).DayOfYear;
            var (enter, leave) = DenDays(lat);
            return doy >= enter || doy < leave;
        }

        // ---- light -----------------------------------------------------------------------------------------

        /// <summary>Day above 6° of sun, twilight from −6° (civil dusk/dawn) to 6°, night below.</summary>
        public static DayLight LightOf(double sunApparentDeg) => sunApparentDeg > 6.0 ? DayLight.Day : sunApparentDeg > -6.0 ? DayLight.Twilight : DayLight.Night;

        /// <summary>
        /// Reindeer: about as likely at any hour (0.7 at night, 1.2 at dusk and dawn). Bears: mostly at dusk and dawn (1.5), less
        /// by day (0.5). Wolves: dusk, dawn (1.5) and night (1.2), seldom by day (0.3); lynx the same. Foxes: dusk and night (1.5),
        /// seldom by day (0.25). Sheep: 1 at any hour (they lie on the warm asphalt in the evening).
        /// </summary>
        public static float LightFactor(ActorKind kind, DayLight light) => kind switch
        {
            ActorKind.Reindeer => light == DayLight.Day ? 1f : light == DayLight.Twilight ? 1.2f : 0.7f,
            ActorKind.Bear => light == DayLight.Day ? 0.5f : light == DayLight.Twilight ? 1.5f : 1f,
            ActorKind.Wolf => light == DayLight.Day ? 0.3f : light == DayLight.Twilight ? 1.5f : 1.2f,
            ActorKind.Lynx => light == DayLight.Day ? 0.3f : light == DayLight.Twilight ? 1.5f : 1.2f,
            ActorKind.Fox => light == DayLight.Day ? 0.25f : 1.5f,
            ActorKind.Moose => light == DayLight.Day ? 0.6f : light == DayLight.Twilight ? 1.6f : 1f,
            ActorKind.RedDeer => light == DayLight.Day ? 0.35f : light == DayLight.Twilight ? 1f : 0.6f,   // out on the fields at dusk and dawn
            ActorKind.RoeDeer => light == DayLight.Day ? 0.4f : light == DayLight.Twilight ? 1f : 0.6f,
            _ => 1f,
        };

        /// <summary>Wild reindeer keep to the high fjell: full above 900 m, a fifth below 700 m (the tree line in the south is ~900–1100 m).</summary>
        public static float WildReindeerHeight(float metres) => 0.2f + 0.8f * math.saturate((metres - 700f) / 200f);

        /// <summary>The tree line (m) by latitude, as the scenery's (World/LandcoverSplat.TreeLine: 1100 m at 61° N, 75 m less a degree north).</summary>
        public static float TreeLine(double lat) => math.clamp(1100f - 75f * (float)(lat - 61.0), 300f, 1200f);

        /// <summary>
        /// Red deer by height and month: full below 400 m; above it 0.6 (to the tree line) in summer, 0.2 from December to March (down
        /// in the valleys and on the fjord sides in winter), 0.3 above the tree line in summer (the high pastures), none in winter.
        /// </summary>
        public static float RedDeerHeight(float metres, double lat, int month)
        {
            bool winter = month == 12 || month <= 3;
            if (metres < 400f) return 1f;
            if (metres < TreeLine(lat)) return winter ? 0.2f : 0.6f;
            return winter ? 0f : 0.3f;
        }

        /// <summary>Roe deer keep to the lowland: full below 500 m, none above 900 m.</summary>
        public static float RoeDeerHeight(float metres) => 1f - math.saturate((metres - 500f) / 400f);

        /// <summary>Which reserves have the reserve-only moose: the wooded kinds (not seabird islets, not bare landscape areas above the trees).</summary>
        public static bool ReserveMooseIn(ReserveKind r) => r == ReserveKind.NationalPark || r == ReserveKind.Forest || r == ReserveKind.Reserve
            || r == ReserveKind.Wetland || r == ReserveKind.Landscape;

        /// <summary>Rudolph: in December, the animal's own draw under <see cref="RudolphShare"/> (or always with <c>&amp;rudolph</c>).</summary>
        public static bool Rudolph(float draw, DateTime local, bool forced) => forced || (local.Month == 12 && draw < RudolphShare);

        // ---- rates --------------------------------------------------------------------------------------------------

        /// <summary>Encounters per 100 km at the default density, for a kind at a place and time.</summary>
        public static float Per100Km(ActorKind kind, in WildSite at, in WildTime when)
        {
            float area;
            switch (kind)
            {
                case ActorKind.Reindeer:
                {
                    int month = when.Local.Month;
                    float herd = WildlifeAreas.InFinnmark(at.Lat, at.Lon) ? ReindeerFinnmarkPer100Km
                               : WildlifeAreas.InReindeerHerding(at.Lat, at.Lon) ? ReindeerHerdingPer100Km : 0f;
                    if (herd > 0f) herd *= HerdSeason(at, month);
                    float wild = WildlifeAreas.InWildReindeer(at.Lat, at.Lon) ? ReindeerWildPer100Km * WildReindeerHeight(at.Height) * ReindeerSeason(month) : 0f;
                    area = math.max(herd, wild);
                    break;
                }
                case ActorKind.Bear:
                    area = BearInDen(when.Local, at.Lat) ? 0f : BearPer100Km * WildlifeAreas.BearShare(at.Lat, at.Lon);
                    break;
                case ActorKind.Wolf:
                    area = WildlifeAreas.InWolfZone(at.Lat, at.Lon) ? WolfZonePer100Km : WildlifeAreas.InNorway(at.Lat, at.Lon) ? WolfWandererPer100Km : 0f;
                    break;
                case ActorKind.Moose:   // the reserve-only stream: wooded reserves below the tree line
                    area = ReserveMooseIn(at.Reserve) && at.Height < TreeLine(at.Lat) ? ReserveMoosePer100Km : 0f;
                    break;
                case ActorKind.RedDeer:
                    area = RedDeerPer100Km * WildlifeAreas.RedDeerShare(at.Lat, at.Lon) * RedDeerHeight(at.Height, at.Lat, when.Local.Month);
                    break;
                case ActorKind.RoeDeer:
                    area = RoeDeerPer100Km * WildlifeAreas.RoeDeerShare(at.Lat, at.Lon) * RoeDeerHeight(at.Height);
                    break;
                case ActorKind.Sheep:   // livestock: no reserve factor
                    return at.Town || !SheepOut(when.Local) || !WildlifeAreas.InNorway(at.Lat, at.Lon) ? 0f
                        : SheepFjellPer100Km * SheepHeight(at.Height, at.Lat) * (WildlifeAreas.InFinnmark(at.Lat, at.Lon) ? SheepFinnmarkShare : 1f);
                case ActorKind.Lynx:
                    area = !at.Town && WildlifeAreas.InNorway(at.Lat, at.Lon) ? LynxPer100Km * Forest(at.Height, at.Lat, 0.2f) : 0f;
                    break;
                case ActorKind.Fox:     // towns too
                    area = WildlifeAreas.InNorway(at.Lat, at.Lon) ? FoxPer100Km * Forest(at.Height, at.Lat, 0.5f) : 0f;
                    break;
                default: return 0f;
            }
            return area * LightFactor(kind, LightOf(when.SunDeg)) * NatureReserve.Factor(at.Reserve, WildGuild.Mammal);
        }

        // ---- planning -----------------------------------------------------------------------------------------------

        static readonly ActorKind[] Kinds = { ActorKind.Reindeer, ActorKind.Bear, ActorKind.Wolf, ActorKind.Moose, ActorKind.RedDeer, ActorKind.RoeDeer, ActorKind.Sheep, ActorKind.Lynx, ActorKind.Fox };

        /// <summary>
        /// The reindeer herds, bears, wolves, deer, sheep, lynx and foxes of a sector, and the moose of the reserves (more of everything in a protected area:
        /// <see cref="NatureReserve.Factor"/> for mammals at the route point). One pass along the route every <see cref="SpawnRules.SampleStep"/> m;
        /// per kind a hazard accumulates at the local rate (<see cref="Per100Km"/> × density / 2) and an encounter falls where it
        /// passes an exponential draw, at least the kind's minimum gap after the last (a Poisson process along the road). Each kind
        /// has its own seeded stream, so adding a kind or an area never moves another kind's animals; the same seed, sector,
        /// route and time give the same animals (friends rooms, replays).
        /// </summary>
        /// <param name="siteAt">route s → place and height; null plans nothing</param>
        public static List<SpawnPlan> Plan(ulong seed, int sector, float sectorStart, float sectorEnd, Func<float, WildSite> siteAt, WildTime when, float density)
        {
            var plans = new List<SpawnPlan>();
            if (siteAt == null || density <= 0 || sectorEnd <= sectorStart) return plans;
            int n = Kinds.Length;
            var rng = new RallyRandom[n];
            var acc = new float[n];
            var next = new float[n];
            var prev = new float[n];
            for (int k = 0; k < n; k++)
            {
                rng[k] = new RallyRandom(seed ^ (0x77696C64UL + (ulong)Kinds[k] * 0x9E3779B97F4A7C15UL)).Fork((ulong)(sector + 1));
                next[k] = Exponential(ref rng[k]);
                prev[k] = float.NegativeInfinity;
            }
            float perMetre = density / DefaultDensity / 100000f;
            for (float s = sectorStart + 100f; s <= sectorEnd - 50f; s += SpawnRules.SampleStep)
            {
                var site = siteAt(s);
                for (int k = 0; k < n; k++)
                {
                    acc[k] += Per100Km(Kinds[k], site, when) * perMetre * SpawnRules.SampleStep;
                    float gap = Kinds[k] switch
                    {
                        ActorKind.Reindeer => ReindeerMinGap, ActorKind.Bear => BearMinGap, ActorKind.Moose => ReserveMooseMinGap,
                        ActorKind.RedDeer or ActorKind.RoeDeer => DeerMinGap,
                        ActorKind.Sheep => SheepMinGap, ActorKind.Lynx => LynxMinGap, ActorKind.Fox => FoxMinGap, _ => WolfMinGap,
                    };
                    if (acc[k] < next[k] || s - prev[k] < gap) continue;
                    if (Kinds[k] == ActorKind.Reindeer) AddReindeer(plans, s, when, ref rng[k]);
                    else if (Kinds[k] == ActorKind.Bear) AddBear(plans, s, ref rng[k]);
                    else if (Kinds[k] == ActorKind.Moose) plans.Add(SpawnRules.Moose(s, ref rng[k]));
                    else if (Kinds[k] == ActorKind.RedDeer || Kinds[k] == ActorKind.RoeDeer) AddDeer(plans, Kinds[k], s, when, ref rng[k]);
                    else if (Kinds[k] == ActorKind.Sheep) AddSheep(plans, s, InSight(siteAt, s, sectorStart, sectorEnd), ref rng[k]);
                    else if (Kinds[k] == ActorKind.Lynx || Kinds[k] == ActorKind.Fox) AddLoner(plans, Kinds[k], s, ref rng[k]);
                    else AddWolves(plans, s, ref rng[k]);
                    acc[k] = 0f; next[k] = Exponential(ref rng[k]); prev[k] = s;
                }
            }
            return plans;
        }

        static float Exponential(ref RallyRandom rng) => -math.log(math.max(1e-6f, 1f - rng.NextFloat()));

        /// <summary>
        /// A reindeer herd of 3–15: 45 % walk into the road and stand there 8–25 s (they move on when the car crawls up, bolt
        /// from a fast one), 35 % cross one by one, 20 % graze on the verge 8–60 m off (bunch up and watch the car).
        /// Everyone in the herd shares the road-factor draw (the herd shows or not as one); each has its own Rudolph draw.
        /// </summary>
        static void AddReindeer(List<SpawnPlan> plans, float s, in WildTime when, ref RallyRandom rng)
        {
            float r = rng.NextFloat();
            var move = r < 0.45f ? ActorMove.WalkAndStand : r < 0.8f ? ActorMove.Walk : ActorMove.Graze;
            int count = rng.Range(3, 16);
            float side = rng.NextFloat() < 0.5f ? 1f : -1f;
            float herd = move == ActorMove.Graze ? rng.Range(8f, 60f) : move == ActorMove.Walk ? rng.Range(8f, 25f) : rng.Range(4f, 12f);
            float trigger = move == ActorMove.WalkAndStand ? rng.Range(170f, 300f) : move == ActorMove.Graze ? rng.Range(130f, 220f) : rng.Range(70f, 160f);
            float stand = rng.Range(8f, 25f);
            for (int m = 0; m < count; m++)
                plans.Add(new SpawnPlan
                {
                    Kind = ActorKind.Reindeer, S = s, Side = side, Herd = herd, Member = m,
                    Offset = math.max(2f, herd + rng.Range(-5f, 5f)),
                    Along = m == 0 ? 0f : rng.Range(-16f, 16f),
                    Lane = rng.Range(-0.8f, 0.8f),
                    SpeedFactor = rng.Range(0.85f, 1.15f),
                    Move = move, Trigger = trigger,
                    Delay = move == ActorMove.Walk ? m * rng.Range(0.4f, 1.0f) : move == ActorMove.WalkAndStand ? rng.Range(0f, 3f) : 0f,
                    StandTime = stand + rng.Range(-2f, 2f),
                    Facing = rng.Range(0f, 2f * math.PI),
                    Bull = rng.NextFloat() < 0.4f,
                    RedNose = Rudolph(rng.NextFloat(), when.Local, when.ForceRudolph),
                });
        }

        /// <summary>
        /// A group of deer. <see cref="DeerGrazeShare"/> graze in the field or at the forest edge 15–70 m off and stand to watch
        /// the car (a fast one sends them bounding off, away from the road); the rest cross: one by one at a walk (15 %) or bounding
        /// (5 %), the road's hazard. Red deer: hinds with calves 2–6, a lone stag in the rut (September–October) or 1–3 young
        /// stags; roe deer: 1–3 (a doe with kids, a buck alone).
        /// </summary>
        static void AddDeer(List<SpawnPlan> plans, ActorKind kind, float s, in WildTime when, ref RallyRandom rng)
        {
            float r = rng.NextFloat();
            var move = r < DeerGrazeShare ? ActorMove.Graze : r < DeerGrazeShare + 0.15f ? ActorMove.Walk : ActorMove.Bound;
            bool red = kind == ActorKind.RedDeer;
            bool rut = when.Local.Month == 9 || when.Local.Month == 10;
            float g = rng.NextFloat();
            bool stags = red && (rut ? g < 0.3f : g < 0.15f);
            int count = red ? (stags ? (rut ? 1 : rng.Range(1, 4)) : rng.Range(2, 7)) : rng.Range(1, 4);
            float side = rng.NextFloat() < 0.5f ? 1f : -1f;
            float off = move == ActorMove.Graze ? rng.Range(15f, 70f) : rng.Range(6f, 18f);
            float trigger = move == ActorMove.Graze ? rng.Range(150f, 260f) : rng.Range(60f, 150f);
            for (int m = 0; m < count; m++)
                plans.Add(new SpawnPlan
                {
                    Kind = kind, S = s, Side = side, Herd = off, Member = m,
                    Offset = math.max(3f, off + (m == 0 ? 0f : rng.Range(-6f, 6f))),
                    Along = m == 0 ? 0f : rng.Range(-12f, 12f),
                    SpeedFactor = rng.Range(0.9f, 1.1f), Move = move, Trigger = trigger,
                    Delay = move == ActorMove.Graze ? 0f : m * rng.Range(0.5f, 1.2f), StandTime = rng.Range(3f, 8f),
                    Facing = rng.Range(0f, 2f * math.PI), Lane = rng.Range(-0.6f, 0.6f),
                    // a stag (red) or buck (roe) leads; the others are hinds / does with this year's young
                    Bull = red ? stags : m == 0 && rng.NextFloat() < 0.4f,
                });
        }

        /// <summary>A bear: 55 % ambles across, 30 % stands at the forest edge 18–45 m off (foraging, then watching the car), 15 % walks into the road and stands 4–10 s.</summary>
        static void AddBear(List<SpawnPlan> plans, float s, ref RallyRandom rng)
        {
            float r = rng.NextFloat();
            var move = r < 0.55f ? ActorMove.Walk : r < 0.85f ? ActorMove.Graze : ActorMove.WalkAndStand;
            float off = move == ActorMove.Graze ? rng.Range(18f, 45f) : rng.Range(8f, 20f);
            plans.Add(new SpawnPlan
            {
                Kind = ActorKind.Bear, S = s, Side = rng.NextFloat() < 0.5f ? 1f : -1f, Offset = off, Herd = off,
                SpeedFactor = rng.Range(0.85f, 1.15f), Move = move,
                Trigger = move == ActorMove.Graze ? rng.Range(150f, 250f) : rng.Range(80f, 170f),
                StandTime = rng.Range(4f, 10f), Facing = rng.Range(0f, 2f * math.PI), Lane = rng.Range(-0.4f, 0.4f),
                Bull = rng.NextFloat() < 0.5f,
            });
        }

        /// <summary>A wolf alone (60 %) or a pair: 60 % trot across, 20 % gallop across, 20 % stand at the verge 15–60 m off and watch, then run.</summary>
        static void AddWolves(List<SpawnPlan> plans, float s, ref RallyRandom rng)
        {
            float r = rng.NextFloat();
            var move = r < 0.6f ? ActorMove.Walk : r < 0.8f ? ActorMove.Bound : ActorMove.Graze;
            int count = rng.NextFloat() < 0.6f ? 1 : 2;
            float side = rng.NextFloat() < 0.5f ? 1f : -1f;
            float off = move == ActorMove.Graze ? rng.Range(15f, 60f) : rng.Range(6f, 18f);
            float trigger = move == ActorMove.Graze ? rng.Range(140f, 240f) : rng.Range(60f, 150f);
            for (int m = 0; m < count; m++)
                plans.Add(new SpawnPlan
                {
                    Kind = ActorKind.Wolf, S = s, Side = side, Herd = off, Member = m,
                    Offset = math.max(3f, off + (m == 0 ? 0f : rng.Range(-3f, 3f))),
                    Along = m == 0 ? 0f : rng.Range(-6f, 6f),
                    SpeedFactor = rng.Range(0.9f, 1.1f), Move = move, Trigger = trigger,
                    Delay = m * rng.Range(0.5f, 1.5f), StandTime = rng.Range(3f, 6f), Facing = rng.Range(0f, 2f * math.PI),
                    Bull = m == 0,
                });
        }

        /// <summary>
        /// A flock of 2–7 sheep (ewes with bells and their lambs; <see cref="SpawnPlan.Bull"/> = a grown sheep, false = a lamb). 45 %
        /// rest: half of them (at least one) lie on the carriageway, the others on the verge 1.5–6 m off, and they get up one after
        /// another when the car is 25–60 m away and stand there 4–12 s (a crawling car makes them walk off; a fast one does not scare
        /// them off the road). 30 % stroll from the verge's edge (0.5–2 m off) into the road when the car is 250–340 m away and stand
        /// there 8–20 s. 25 % graze on the verge 3–15 m off. Always seen from the moment they appear (350 m ahead): a hazard to slow
        /// for, never a surprise. Where the road's line hides them (<paramref name="inSight"/> false, a bend or a crest) none is on the
        /// road: a resting flock lies on the verge, a strolling one grazes there.
        /// </summary>
        static void AddSheep(List<SpawnPlan> plans, float s, bool inSight, ref RallyRandom rng)
        {
            float r = rng.NextFloat();
            var move = r < 0.45f ? ActorMove.Rest : r < 0.75f ? ActorMove.WalkAndStand : ActorMove.Graze;
            int count = rng.Range(2, 8);
            float side = rng.NextFloat() < 0.5f ? 1f : -1f;
            float herd = move == ActorMove.Graze ? rng.Range(6f, 15f) : move == ActorMove.Rest ? rng.Range(1.5f, 6f) : rng.Range(0.5f, 2f);
            float trigger = move == ActorMove.Rest ? rng.Range(25f, 60f) : move == ActorMove.WalkAndStand ? rng.Range(250f, 340f) : rng.Range(120f, 200f);
            int onRoad = inSight ? math.max(1, count / 2) : 0;
            if (!inSight && move == ActorMove.WalkAndStand) { move = ActorMove.Graze; herd += 6f; }
            for (int m = 0; m < count; m++)
            {
                float off = herd + (move == ActorMove.WalkAndStand ? rng.Range(-0.5f, 0.5f) : rng.Range(-1.5f, 1.5f));
                plans.Add(new SpawnPlan
                {
                    Kind = ActorKind.Sheep, S = s, Side = side, Herd = herd, Member = m,
                    Offset = move == ActorMove.Rest && m < onRoad ? 0f : math.max(move == ActorMove.WalkAndStand ? 0.5f : 1f, off),
                    Along = m == 0 ? 0f : rng.Range(-8f, 8f),
                    Lane = rng.Range(-0.8f, 0.8f),
                    SpeedFactor = rng.Range(0.85f, 1.15f), Move = move, Trigger = trigger,
                    Delay = move == ActorMove.Graze ? 0f : rng.Range(0f, 1.5f),
                    StandTime = move == ActorMove.Rest ? rng.Range(4f, 12f) : rng.Range(8f, 20f),
                    Facing = rng.Range(0f, 2f * math.PI),
                    Bull = m == 0 || rng.NextFloat() < 0.5f,
                });
            }
        }

        /// <summary>
        /// A lynx or a fox, alone. Lynx: 60 % prowls across, 25 % bounds across, 15 % sits at the verge 10–30 m off and watches; from
        /// 60–150 m. Fox: 55 % gallops across (from 40–130 m), 35 % trots across (from 60–150 m), 10 % sits mousing at the verge 6–25 m
        /// off. Both turn back from a fast car rather than cross in its last 25 m (<see cref="ActorSpec.Shy"/>).
        /// </summary>
        static void AddLoner(List<SpawnPlan> plans, ActorKind kind, float s, ref RallyRandom rng)
        {
            bool fox = kind == ActorKind.Fox;
            float r = rng.NextFloat();
            var move = fox ? (r < 0.55f ? ActorMove.Bound : r < 0.9f ? ActorMove.Walk : ActorMove.Graze)
                           : (r < 0.6f ? ActorMove.Walk : r < 0.85f ? ActorMove.Bound : ActorMove.Graze);
            float off = move == ActorMove.Graze ? (fox ? rng.Range(6f, 25f) : rng.Range(10f, 30f)) : (fox ? rng.Range(3f, 10f) : rng.Range(5f, 15f));
            plans.Add(new SpawnPlan
            {
                Kind = kind, S = s, Side = rng.NextFloat() < 0.5f ? 1f : -1f, Offset = off, Herd = off,
                SpeedFactor = rng.Range(0.9f, 1.1f), Move = move,
                Trigger = move == ActorMove.Graze ? rng.Range(80f, 200f) : fox && move == ActorMove.Bound ? rng.Range(40f, 130f) : rng.Range(60f, 150f),
                StandTime = rng.Range(3f, 6f), Facing = rng.Range(0f, 2f * math.PI),
                Bull = rng.NextFloat() < 0.5f,
            });
        }
    }
}
