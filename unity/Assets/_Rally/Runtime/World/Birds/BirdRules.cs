using System;
using System.Collections.Generic;
using Rally.Core;
using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>The birds of the scenery (tasks/plan_20261217_birds.md).</summary>
    public enum BirdSpecies : byte
    {
        HoodedCrow, Pigeon, Sparrow, Tit, Gull, GoldenEagle, WhiteTailedEagle,
        // owner 2026-12-17: "in summer maybe some kestrel and generally more birdlife passerines, ducks etc"
        Kestrel, Chaffinch, Fieldfare, Wagtail, Swallow, Magpie, Mallard, Eider,
        // owner 2026-12-21: "In nature reserves etc there should be more birds and wildlife, make sure also to add more suiting
        // species for both place and time of year" (tasks/plan_20261221_reserve_wildlife.md). The willow ptarmigan is two values:
        // brown May–October, white November–April (one model each).
        GreylagGoose, WhooperSwan, GreyHeron, Oystercatcher, Cormorant, Crane, BlackGrouse, Capercaillie, Ptarmigan, PtarmiganWhite, GoldenPlover,
    }

    /// <summary>What a group does: on the ground (pecking, flushed by the car), perched in a tree, on the water, looping in the air, soaring high.</summary>
    public enum BirdMode : byte { Ground, Perched, Water, Flying, Soaring, Hovering }

    /// <summary>The kind of place a cell is, for the rates.</summary>
    public enum BirdHabitat : byte { City, Town, Farm, Forest, Open, Mountain, Water }

    /// <summary>One cell of the map as the birds see it (from the tiles: houses, cover class, crown, heights, the sea).</summary>
    public struct BirdSite
    {
        public double Lat;
        /// <summary>Ground a.s.l. (m) at the cell's centre; the tree line there (m).</summary>
        public float GroundM, TreeLineM;
        /// <summary>Distance to the sea (m); <see cref="BirdRules.FarSea"/> when none was found.</summary>
        public float SeaM;
        /// <summary>SR16 crown cover 0..1.</summary>
        public float Forest;
        /// <summary>Houses in the cell; houses and their footprint share (0..1) over the 3×3 cells around it.</summary>
        public int Houses, HousesAround;
        public float BuiltShare;
        /// <summary>OSM farmland / meadow under the centre; the centre over the sea or a lake.</summary>
        public bool Field, Water;
        /// <summary>Share of 9 points over the cell on water (sea, lake or river) and on the sea (0..1).</summary>
        public float WaterShare, SeaShare;
        /// <summary>Highest minus lowest ground over an eagle cell (m).</summary>
        public float ReliefM;
        /// <summary>The protected area at the cell's centre (the wildlife bundle's <c>protected</c> layer; none without it).</summary>
        public ReserveKind Reserve;
    }

    /// <summary>The moment: local date and hour, the sun's apparent elevation (degrees) and the weather that keeps birds down.</summary>
    public struct BirdTime
    {
        public DateTime Local;
        public float SunDeg, PrecipMmH, Fog;
        public BirdTime(DateTime local, float sunDeg, float precipMmH = 0f, float fog = 0f) { Local = local; SunDeg = sunDeg; PrecipMmH = precipMmH; Fog = fog; }
    }

    /// <summary>A planned group in a cell: where (0..1 across the cell), how many, what it does, and when it is about (<see cref="Wake"/>).</summary>
    public struct BirdGroup
    {
        public BirdSpecies Species;
        public BirdMode Mode;
        public float U, V;
        public byte Count;
        /// <summary>The group is out when <see cref="BirdRules.Activity"/> exceeds this (0..1): dawn and dusk thin the groups out.</summary>
        public float Wake;
        public ulong Seed;
    }

    /// <summary>An eagle in its 2 km cell for one slot of the scene clock: centre path (drifting in and out) and the circle.</summary>
    public struct EaglePlan
    {
        public BirdSpecies Species;
        public bool Pair;
        /// <summary>Entry and exit points of the circle's centre (m from the cell's centre), the circle radius and height over the ground (m).</summary>
        public float2 From, To;
        public float Radius, Height;
        /// <summary>Start of the soaring within the slot and its length (s).</summary>
        public float Start, Length;
        public ulong Seed;
    }

    /// <summary>
    /// The birds' rules (tasks/plan_20261217_birds.md): habitat of a cell from real data, rates per species and habitat, the
    /// season and the time of day, group sizes and modes, eagles per 2 km cell and slot, and the seeds. Pure, so the tests and a
    /// friends room agree. Rates are groups per km² in summer daylight; a cell's count is Poisson.
    /// </summary>
    public static class BirdRules
    {
        public const int SpeciesCount = 26;
        /// <summary>Planning cell (m) and its area (km²); eagle cell (m) and slot (s).</summary>
        public const float Cell = 128f, CellKm2 = Cell * Cell * 1e-6f, EagleCell = 2048f, EagleSlot = 1800f;
        /// <summary>"No sea found" distance (m).</summary>
        public const float FarSea = 5000f;
        /// <summary>City: footprint share over the 3×3 cells and houses there.</summary>
        public const float CityShare = 0.2f;
        public const int CityHouses = 20, TownHouses = 12;
        /// <summary>White-tailed eagles: sea within this (m), ground under <see cref="SeaEagleMaxGround"/>; golden eagles: ground or relief.</summary>
        public const float SeaEagleSea = 2500f, SeaEagleMaxGround = 600f, GoldenGround = 300f, GoldenRelief = 250f;

        public static string Name(BirdSpecies s) => s switch
        {
            BirdSpecies.HoodedCrow => "hooded crow", BirdSpecies.Pigeon => "pigeon", BirdSpecies.Sparrow => "house sparrow", BirdSpecies.Tit => "great tit",
            BirdSpecies.Gull => "gull", BirdSpecies.GoldenEagle => "golden eagle", BirdSpecies.WhiteTailedEagle => "white-tailed eagle",
            BirdSpecies.Kestrel => "kestrel", BirdSpecies.Chaffinch => "chaffinch", BirdSpecies.Fieldfare => "fieldfare", BirdSpecies.Wagtail => "white wagtail",
            BirdSpecies.Swallow => "barn swallow", BirdSpecies.Magpie => "magpie", BirdSpecies.Mallard => "mallard", BirdSpecies.Eider => "common eider",
            BirdSpecies.GreylagGoose => "greylag goose", BirdSpecies.WhooperSwan => "whooper swan", BirdSpecies.GreyHeron => "grey heron",
            BirdSpecies.Oystercatcher => "oystercatcher", BirdSpecies.Cormorant => "great cormorant", BirdSpecies.Crane => "common crane",
            BirdSpecies.BlackGrouse => "black grouse", BirdSpecies.Capercaillie => "capercaillie", BirdSpecies.Ptarmigan => "willow ptarmigan",
            BirdSpecies.PtarmiganWhite => "willow ptarmigan (winter white)", _ => "golden plover",
        };

        /// <summary>Body length and wingspan (m): real sizes.</summary>
        public static float Length(BirdSpecies s) => s switch
        {
            BirdSpecies.HoodedCrow => 0.47f, BirdSpecies.Pigeon => 0.32f, BirdSpecies.Sparrow => 0.15f, BirdSpecies.Tit => 0.14f, BirdSpecies.Gull => 0.6f,
            BirdSpecies.GoldenEagle => 0.85f, BirdSpecies.WhiteTailedEagle => 0.9f, BirdSpecies.Kestrel => 0.34f, BirdSpecies.Chaffinch => 0.15f,
            BirdSpecies.Fieldfare => 0.26f, BirdSpecies.Wagtail => 0.18f, BirdSpecies.Swallow => 0.18f, BirdSpecies.Magpie => 0.45f, BirdSpecies.Mallard => 0.58f,
            BirdSpecies.GreylagGoose => 0.82f, BirdSpecies.WhooperSwan => 1.5f, BirdSpecies.GreyHeron => 0.95f, BirdSpecies.Oystercatcher => 0.42f,
            BirdSpecies.Cormorant => 0.9f, BirdSpecies.Crane => 1.15f, BirdSpecies.BlackGrouse => 0.55f, BirdSpecies.Capercaillie => 0.85f,
            BirdSpecies.Ptarmigan or BirdSpecies.PtarmiganWhite => 0.38f, BirdSpecies.GoldenPlover => 0.28f, _ => 0.6f,
        };
        public static float Span(BirdSpecies s) => s switch
        {
            BirdSpecies.HoodedCrow => 0.95f, BirdSpecies.Pigeon => 0.65f, BirdSpecies.Sparrow => 0.23f, BirdSpecies.Tit => 0.24f, BirdSpecies.Gull => 1.4f,
            BirdSpecies.GoldenEagle => 2.1f, BirdSpecies.WhiteTailedEagle => 2.3f, BirdSpecies.Kestrel => 0.75f, BirdSpecies.Chaffinch => 0.26f,
            BirdSpecies.Fieldfare => 0.42f, BirdSpecies.Wagtail => 0.28f, BirdSpecies.Swallow => 0.33f, BirdSpecies.Magpie => 0.56f, BirdSpecies.Mallard => 0.9f,
            BirdSpecies.GreylagGoose => 1.6f, BirdSpecies.WhooperSwan => 2.3f, BirdSpecies.GreyHeron => 1.85f, BirdSpecies.Oystercatcher => 0.83f,
            BirdSpecies.Cormorant => 1.45f, BirdSpecies.Crane => 2.2f, BirdSpecies.BlackGrouse => 0.85f, BirdSpecies.Capercaillie => 1.2f,
            BirdSpecies.Ptarmigan or BirdSpecies.PtarmiganWhite => 0.6f, BirdSpecies.GoldenPlover => 0.72f, _ => 0.95f,
        };
        /// <summary>Wing beats per second in flapping flight.</summary>
        public static float FlapHz(BirdSpecies s) => s switch
        {
            BirdSpecies.HoodedCrow => 3.5f, BirdSpecies.Pigeon => 5.5f, BirdSpecies.Sparrow => 12f, BirdSpecies.Tit => 12f, BirdSpecies.Gull => 2.8f,
            BirdSpecies.Kestrel => 6f, BirdSpecies.Chaffinch => 14f, BirdSpecies.Fieldfare => 8f, BirdSpecies.Wagtail => 12f, BirdSpecies.Swallow => 8f,
            BirdSpecies.Magpie => 5f, BirdSpecies.Mallard => 5f, BirdSpecies.Eider => 5f,
            BirdSpecies.GreylagGoose => 3.5f, BirdSpecies.WhooperSwan => 2.8f, BirdSpecies.GreyHeron => 2.2f, BirdSpecies.Oystercatcher => 5f,
            BirdSpecies.Cormorant => 3.5f, BirdSpecies.Crane => 2.4f, BirdSpecies.BlackGrouse => 9f, BirdSpecies.Capercaillie => 6f,
            BirdSpecies.Ptarmigan or BirdSpecies.PtarmiganWhite => 9f, BirdSpecies.GoldenPlover => 6f, _ => 1.8f,
        };
        /// <summary>Distance (m) at which a group on the ground takes off from the car (0: never).</summary>
        public static float FlushM(BirdSpecies s) => s switch
        {
            BirdSpecies.HoodedCrow => 35f, BirdSpecies.Gull => 25f, BirdSpecies.Pigeon => 12f, BirdSpecies.Sparrow => 10f,
            BirdSpecies.Magpie => 20f, BirdSpecies.Fieldfare => 20f, BirdSpecies.Chaffinch => 8f, BirdSpecies.Wagtail => 8f,
            BirdSpecies.GreylagGoose => 60f, BirdSpecies.GreyHeron => 70f, BirdSpecies.Crane => 90f, BirdSpecies.Oystercatcher => 25f,
            BirdSpecies.BlackGrouse => 30f, BirdSpecies.Capercaillie => 20f, BirdSpecies.Ptarmigan or BirdSpecies.PtarmiganWhite => 10f, BirdSpecies.GoldenPlover => 15f,
            _ => 0f,   // ducks, swans and cormorants paddle on, swallows fly
        };
        /// <summary>Drawn out to this (m); eagles far, small birds near (a 14 cm tit is a pixel at 70 m).</summary>
        public static float DrawM(BirdSpecies s) => s switch
        {
            BirdSpecies.Sparrow => 70f, BirdSpecies.Tit => 70f, BirdSpecies.Chaffinch => 60f, BirdSpecies.Wagtail => 70f, BirdSpecies.Fieldfare => 120f,
            BirdSpecies.Swallow => 120f, BirdSpecies.Pigeon => 180f, BirdSpecies.Magpie => 200f, BirdSpecies.HoodedCrow => 250f, BirdSpecies.Mallard => 250f,
            BirdSpecies.Gull => 350f, BirdSpecies.Eider => 350f, BirdSpecies.Kestrel => 400f,
            BirdSpecies.GreylagGoose => 600f, BirdSpecies.WhooperSwan => 500f, BirdSpecies.GreyHeron => 350f, BirdSpecies.Oystercatcher => 200f,
            BirdSpecies.Cormorant => 350f, BirdSpecies.Crane => 600f, BirdSpecies.BlackGrouse => 200f, BirdSpecies.Capercaillie => 250f,
            BirdSpecies.Ptarmigan or BirdSpecies.PtarmiganWhite => 120f, BirdSpecies.GoldenPlover => 120f, _ => 1200f,
        };
        /// <summary>The small passerines that rest at night (the night rule); the magpie, a crow, keeps the crows' hours.</summary>
        public static bool Songbird(BirdSpecies s) => s == BirdSpecies.Sparrow || s == BirdSpecies.Tit || s == BirdSpecies.Chaffinch || s == BirdSpecies.Fieldfare
            || s == BirdSpecies.Wagtail || s == BirdSpecies.Swallow;
        public static bool Eagle(BirdSpecies s) => s == BirdSpecies.GoldenEagle || s == BirdSpecies.WhiteTailedEagle;
        /// <summary>Birds of prey: up only with the sun (thermals, hunting by sight).</summary>
        public static bool Raptor(BirdSpecies s) => Eagle(s) || s == BirdSpecies.Kestrel;
        public static bool Duck(BirdSpecies s) => s == BirdSpecies.Mallard || s == BirdSpecies.Eider;
        /// <summary>Water birds that also sit on lakes and rivers (the others on water keep to the sea).</summary>
        public static bool FreshWater(BirdSpecies s) => s == BirdSpecies.Mallard || s == BirdSpecies.GreylagGoose || s == BirdSpecies.WhooperSwan;
        /// <summary>Waders that stand at the water's edge (placed within a few metres of water).</summary>
        public static bool Shore(BirdSpecies s) => s == BirdSpecies.GreyHeron || s == BirdSpecies.Oystercatcher;
        /// <summary>Big birds that fly in a V (geese, cranes, swans) when they travel.</summary>
        public static bool Vee(BirdSpecies s) => s == BirdSpecies.GreylagGoose || s == BirdSpecies.Crane || s == BirdSpecies.WhooperSwan;
        /// <summary>Long-necked birds (the model gets a neck).</summary>
        public static bool LongNeck(BirdSpecies s) => s == BirdSpecies.GreylagGoose || s == BirdSpecies.WhooperSwan || s == BirdSpecies.GreyHeron
            || s == BirdSpecies.Crane || s == BirdSpecies.Cormorant;
        /// <summary>Grouse: ptarmigan, black grouse, capercaillie (ground birds busiest at dawn and dusk; never in a tree here).</summary>
        public static bool Grouse(BirdSpecies s) => s == BirdSpecies.BlackGrouse || s == BirdSpecies.Capercaillie || s == BirdSpecies.Ptarmigan || s == BirdSpecies.PtarmiganWhite;

        /// <summary>What a species lives on, for the reserve factors (<see cref="NatureReserve.Factor"/>): the birds of people stay as they are.</summary>
        public static WildGuild Guild(BirdSpecies s) => s switch
        {
            BirdSpecies.HoodedCrow or BirdSpecies.Pigeon or BirdSpecies.Sparrow or BirdSpecies.Magpie or BirdSpecies.Swallow => WildGuild.Town,
            BirdSpecies.Gull or BirdSpecies.Mallard or BirdSpecies.Eider or BirdSpecies.GreylagGoose or BirdSpecies.WhooperSwan or BirdSpecies.GreyHeron
                or BirdSpecies.Oystercatcher or BirdSpecies.Cormorant or BirdSpecies.Crane => WildGuild.Water,
            BirdSpecies.Tit or BirdSpecies.Chaffinch or BirdSpecies.BlackGrouse or BirdSpecies.Capercaillie => WildGuild.Forest,
            BirdSpecies.GoldenEagle or BirdSpecies.WhiteTailedEagle or BirdSpecies.Kestrel => WildGuild.Raptor,
            _ => WildGuild.Open,   // fieldfare, wagtail, ptarmigan, golden plover
        };

        /// <summary>Greylag geese on the move: flocks fly over in spring (15 March – April) and autumn (September – October).</summary>
        public static bool GooseMigration(DateTime local) => (local.Month == 3 && local.Day >= 15) || local.Month == 4 || local.Month == 9 || local.Month == 10;
        /// <summary>Cranes on the move: April, and from 20 August through September.</summary>
        public static bool CraneMigration(DateTime local) => local.Month == 4 || (local.Month == 8 && local.Day >= 20) || local.Month == 9;
        /// <summary>The willow ptarmigan is white November–April.</summary>
        public static bool PtarmiganWhiteSeason(DateTime local) => local.Month >= 11 || local.Month <= 4;

        /// <summary>
        /// The summer visitors' season (they winter in the south): kestrel and swallow May–September, chaffinch and white wagtail
        /// April–September, fieldfare April–October; every other species here is about all year.
        /// </summary>
        public static bool InSeason(BirdSpecies s, DateTime local)
        {
            int m = local.Month;
            return s switch
            {
                BirdSpecies.Kestrel or BirdSpecies.Swallow => m >= 5 && m <= 9,
                BirdSpecies.Chaffinch or BirdSpecies.Wagtail => m >= 4 && m <= 9,
                BirdSpecies.Fieldfare => m >= 4 && m <= 10,
                BirdSpecies.GreylagGoose => (m == 3 && local.Day >= 15) || (m >= 4 && m <= 10),
                BirdSpecies.Oystercatcher => m >= 3 && m <= 9,
                BirdSpecies.Crane => m >= 4 && m <= 9,
                BirdSpecies.GoldenPlover => m >= 5 && m <= 9,
                BirdSpecies.Ptarmigan => !PtarmiganWhiteSeason(local),
                BirdSpecies.PtarmiganWhite => PtarmiganWhiteSeason(local),
                _ => true,   // whooper swans: by region (Rate), herons, cormorants and grouse all year
            };
        }

        /// <summary>The kind of place: water, city, town, mountain (over the tree line, no houses), farm, forest, open.</summary>
        public static BirdHabitat HabitatOf(in BirdSite s)
        {
            if (s.Water) return BirdHabitat.Water;
            if (s.BuiltShare >= CityShare && s.HousesAround >= CityHouses) return BirdHabitat.City;
            if (s.HousesAround >= TownHouses) return BirdHabitat.Town;
            if (s.GroundM > s.TreeLineM && s.Houses == 0) return BirdHabitat.Mountain;
            if (s.Field || s.Houses > 0) return BirdHabitat.Farm;
            if (s.Forest >= 0.3f) return BirdHabitat.Forest;
            return BirdHabitat.Open;
        }

        /// <summary>Houses in the cell or close by: where sparrows live (towns, villages, farmyards).</summary>
        public static bool BuiltUp(in BirdSite s) => !s.Water && (s.Houses > 0 || s.HousesAround >= 3);

        /// <summary>Nov–Mar: the winter rules (resident birds only, fewer in the woods, inland gulls gone).</summary>
        public static bool Winter(DateTime local) => local.Month >= 11 || local.Month <= 3;

        /// <summary>Groups per km² for a species at a site and date (summer daylight values times the season).</summary>
        public static float Rate(BirdSpecies sp, in BirdSite s, DateTime local)
        {
            var h = HabitatOf(s);
            bool winter = Winter(local);
            switch (sp)
            {
                case BirdSpecies.HoodedCrow:
                {
                    float r = h switch
                    {
                        BirdHabitat.City => 3f, BirdHabitat.Town => 4f, BirdHabitat.Farm => 4f, BirdHabitat.Forest => 0.4f, BirdHabitat.Open => 1.5f,
                        BirdHabitat.Mountain => 0.15f, _ => 0.5f,
                    };
                    if (s.SeaM <= 300f) r *= 1.5f;   // shores: crows work the tide line
                    if (winter) r *= 0.7f;   // the same crows in fewer, larger groups
                    if (winter && s.Lat >= 66 && s.SeaM > 20000f) r *= 0.3f;   // the far north's inland crows go to the coast or south
                    return r;
                }
                case BirdSpecies.Pigeon:
                    return h == BirdHabitat.City ? 4f : 0f;
                case BirdSpecies.Sparrow:
                {
                    if (!BuiltUp(s) || s.GroundM > s.TreeLineM + 100f) return 0f;
                    float r = h switch { BirdHabitat.City => 3f, BirdHabitat.Town => 5f, _ => 5f };
                    return winter ? r * 0.9f : r;
                }
                case BirdSpecies.Tit:
                {
                    if (s.GroundM > s.TreeLineM && s.Houses == 0) return 0f;
                    float r = h switch
                    {
                        BirdHabitat.City => 5f, BirdHabitat.Town => 10f, BirdHabitat.Farm => 4f, BirdHabitat.Forest => 3f, BirdHabitat.Open => 1f, _ => 0f,
                    };
                    if (winter) r *= h == BirdHabitat.City || h == BirdHabitat.Town ? 1.2f : 0.5f;   // feeders in the gardens
                    return r;
                }
                case BirdSpecies.Gull:
                {
                    if (s.SeaM <= 300f) return (h == BirdHabitat.City ? 21f : 14f) * (winter ? 0.8f : 1f);
                    if (s.SeaM <= 1500f) return 3f * (winter ? 0.8f : 1f);
                    // inland: common gulls in towns and on fields in summer; they leave in winter
                    return !winter && (h == BirdHabitat.Town || h == BirdHabitat.City || h == BirdHabitat.Farm) ? 0.3f : 0f;
                }
                case BirdSpecies.Kestrel:   // hovers over open farmland, verges and moorland; uncommon
                    if (!InSeason(sp, local)) return 0f;
                    return h switch { BirdHabitat.Farm => 0.1f, BirdHabitat.Open => 0.08f, BirdHabitat.Mountain => 0.05f, _ => 0f };
                case BirdSpecies.Chaffinch:   // Norway's commonest bird in the woods; gardens too
                    if (!InSeason(sp, local)) return 0f;
                    return h switch { BirdHabitat.Forest => 12f, BirdHabitat.Town => 6f, BirdHabitat.Farm => 4f, BirdHabitat.Open => 2f, BirdHabitat.City => 2f, _ => 0f };
                case BirdSpecies.Fieldfare:   // flocks on fields and lawns, birch woods up to the tree line
                    if (!InSeason(sp, local)) return 0f;
                    return h switch { BirdHabitat.Farm => 5f, BirdHabitat.Town => 3f, BirdHabitat.Open => 3f, BirdHabitat.Forest => 1.5f, BirdHabitat.Mountain => 0.5f, _ => 0f };
                case BirdSpecies.Wagtail:   // farmyards, roads, shores
                {
                    if (!InSeason(sp, local)) return 0f;
                    float r = h switch { BirdHabitat.Farm => 4f, BirdHabitat.Town => 4f, BirdHabitat.City => 1f, BirdHabitat.Open => 0.5f, _ => 0f };
                    return s.SeaM <= 300f && h != BirdHabitat.Water ? r + 2f : r;
                }
                case BirdSpecies.Swallow:   // over farms (barns) and the water near them
                    if (!InSeason(sp, local)) return 0f;
                    return h switch { BirdHabitat.Farm => 4f, BirdHabitat.Town => 1f, BirdHabitat.Water => s.SeaShare < 0.5f ? 1.5f : 0f, _ => 0f };
                case BirdSpecies.Magpie:   // all year, near houses
                    if (!BuiltUp(s)) return 0f;
                    return h switch { BirdHabitat.Town => 3f, BirdHabitat.Farm => 3f, BirdHabitat.City => 2f, _ => 0f };
                case BirdSpecies.Mallard:   // open fresh water all year, some on sheltered sea; never on ice (the layer checks the water)
                {
                    float fresh = math.max(0f, s.WaterShare - s.SeaShare);
                    return 4f * fresh + 1f * s.SeaShare;   // groups per km² of the cell's open water
                }
                case BirdSpecies.Eider:   // the coast all year: rafts on the sea near the shore
                    return 5f * s.SeaShare;
                case BirdSpecies.GreylagGoose:   // breeds by the coast and lakes to Nordland; grazes the fields near water
                {
                    if (!InSeason(sp, local) || s.Lat > 69.5) return 0f;
                    float fresh = math.max(0f, s.WaterShare - s.SeaShare);
                    if (h == BirdHabitat.Water) return 1.5f * fresh + 0.8f * s.SeaShare;
                    if (h != BirdHabitat.Farm) return 0f;
                    float r = s.SeaM <= 3000f || s.WaterShare > 0f ? 0.5f : 0.1f;
                    return GooseMigration(local) ? r * 2f : r;
                }
                case BirdSpecies.WhooperSwan:   // winters on open water in the south, breeds on northern and mountain lakes
                {
                    int m = local.Month;
                    float fresh = math.max(0f, s.WaterShare - s.SeaShare);
                    bool north = s.Lat >= 65.0 || s.GroundM > s.TreeLineM - 200f;
                    if (m >= 11 || m <= 3) return s.Lat < 66.0 ? 1.2f * fresh + 0.5f * s.SeaShare : 0f;
                    if (m >= 5 && m <= 9) return north ? 0.8f * fresh : 0f;
                    return 0.5f * fresh + 0.2f * s.SeaShare;   // April, October: on the way
                }
                case BirdSpecies.GreyHeron:   // stands at the water's edge: all year on the coast to Nordland, lakes and rivers in summer
                {
                    if (s.Lat > 67.5 || h == BirdHabitat.City || h == BirdHabitat.Mountain || h == BirdHabitat.Water) return 0f;
                    if (s.SeaM <= 300f) return 0.35f;
                    return s.WaterShare > 0f && local.Month >= 4 && local.Month <= 10 ? 0.3f : 0f;
                }
                case BirdSpecies.Oystercatcher:   // shores and coastal fields, March–September
                {
                    if (!InSeason(sp, local) || h == BirdHabitat.Water || h == BirdHabitat.City) return 0f;
                    if (s.SeaM <= 300f) return 1.5f;
                    if (s.SeaM <= 1500f && h == BirdHabitat.Farm) return 0.8f;
                    return s.WaterShare > 0f && h != BirdHabitat.Mountain ? 0.2f : 0f;   // some inland by lakes and rivers
                }
                case BirdSpecies.Cormorant:   // the sea near the shore all year
                    return 1.5f * s.SeaShare;
                case BirdSpecies.Crane:   // bogs and fields in summer; flocks on the fields on the way
                {
                    if (!InSeason(sp, local) || s.Lat > 70.0 || s.GroundM > s.TreeLineM + 100f) return 0f;
                    float r = h switch { BirdHabitat.Open => 0.15f, BirdHabitat.Farm => 0.08f, _ => 0f };
                    return CraneMigration(local) && h == BirdHabitat.Farm ? r * 3f : r;
                }
                case BirdSpecies.BlackGrouse:   // forest edges, bogs and the birch belt below the tree line
                {
                    if (s.GroundM > s.TreeLineM + 50f) return 0f;
                    return h switch { BirdHabitat.Forest => 0.35f, BirdHabitat.Open => 0.45f, BirdHabitat.Farm => 0.08f, _ => 0f };
                }
                case BirdSpecies.Capercaillie:   // old coniferous forest
                    return h == BirdHabitat.Forest && s.Forest >= 0.5f && s.GroundM < s.TreeLineM - 150f ? 0.25f : 0f;
                case BirdSpecies.Ptarmigan:
                case BirdSpecies.PtarmiganWhite:   // the mountain birch and the heath above it, all year (white in winter)
                {
                    if (!InSeason(sp, local) || s.GroundM < s.TreeLineM - 150f) return 0f;
                    return h switch { BirdHabitat.Mountain => 1.2f, BirdHabitat.Open => 0.6f, BirdHabitat.Forest => 0.4f, _ => 0f };
                }
                case BirdSpecies.GoldenPlover:   // mountain heath in summer, fields in September
                {
                    if (!InSeason(sp, local)) return 0f;
                    if (local.Month == 9) return h == BirdHabitat.Farm ? 0.3f : 0f;
                    return h == BirdHabitat.Mountain ? 0.6f : 0f;
                }
                default: return 0f;   // eagles: EagleChance
            }
        }

        /// <summary>
        /// How active a species is (0..1) at a sun elevation and local hour: none in the dark (sun under −6°), fewer in twilight;
        /// songbirds and pigeons also rest 23–04 local, under the midnight sun too; eagles soar only with the sun up.
        /// </summary>
        public static float Activity(BirdSpecies sp, float sunDeg, int localHour)
        {
            if ((Songbird(sp) || sp == BirdSpecies.Pigeon) && (localHour >= 23 || localHour < 4)) return 0f;
            if (Raptor(sp)) return sunDeg >= 3f ? 1f : sunDeg >= 0f ? 0.4f : 0f;
            // grouse (not the ptarmigan), cranes and herons are busiest at dawn and dusk
            bool dusk = sp == BirdSpecies.BlackGrouse || sp == BirdSpecies.Capercaillie || sp == BirdSpecies.Crane || sp == BirdSpecies.GreyHeron;
            if (dusk) return sunDeg >= 10f ? 0.7f : sunDeg >= -6f ? 1f : 0f;
            if (sunDeg >= 3f) return 1f;
            if (sunDeg >= -6f) return Songbird(sp) || sp == BirdSpecies.Pigeon ? 0.3f : 0.5f;
            return 0f;
        }

        /// <summary>Weather factor: heavy rain or snow (&gt; 2 mm/h) halves the birds out; fog grounds the eagles.</summary>
        public static float WeatherFactor(BirdSpecies sp, float precipMmH, float fog)
        {
            float f = precipMmH > 2f ? 0.5f : 1f;
            if (Eagle(sp) && (fog > 0.6f || precipMmH > 2f)) f *= 0.4f;
            return f;
        }

        /// <summary>Whether a planned group is about at this moment.</summary>
        public static bool Out(in BirdGroup g, in BirdTime t)
            => g.Wake < Activity(g.Species, t.SunDeg, t.Local.Hour) * WeatherFactor(g.Species, t.PrecipMmH, t.Fog);

        /// <summary>Group size range by species, season and place.</summary>
        public static (int min, int max) GroupSize(BirdSpecies sp, in BirdSite s, bool winter) => sp switch
        {
            BirdSpecies.HoodedCrow => winter ? (1, 5) : (1, 3),
            BirdSpecies.Pigeon => (4, 20),
            BirdSpecies.Sparrow => (3, 10),
            BirdSpecies.Tit => (1, 3),
            BirdSpecies.Gull => s.SeaM <= 300f ? (2, 10) : (1, 6),
            BirdSpecies.Chaffinch => (1, 3),
            BirdSpecies.Fieldfare => (2, 8),
            BirdSpecies.Wagtail => (1, 2),
            BirdSpecies.Swallow => (2, 6),
            BirdSpecies.Magpie => (1, 3),
            BirdSpecies.Mallard => winter ? (4, 15) : (2, 6),
            BirdSpecies.Eider => (3, 15),
            BirdSpecies.GreylagGoose => (2, 8),
            BirdSpecies.WhooperSwan => winter ? (4, 14) : (2, 4),
            BirdSpecies.Oystercatcher => (1, 4),
            BirdSpecies.Cormorant => (1, 6),
            BirdSpecies.Crane => (1, 3),
            BirdSpecies.BlackGrouse => (1, 4),
            BirdSpecies.Ptarmigan => (2, 6),
            BirdSpecies.PtarmiganWhite => (3, 12),
            BirdSpecies.GoldenPlover => (1, 3),
            _ => (1, 1),   // heron, capercaillie, eagles, kestrel
        };

        /// <summary>
        /// The size of a group as planned: <see cref="GroupSize"/>, but geese and cranes on the move fly in flocks of 15–50 and
        /// 10–40, and black grouse cocks gather at the lek in April and May (4–12).
        /// </summary>
        static (int min, int max) PlannedSize(BirdSpecies sp, BirdMode mode, in BirdSite s, DateTime local, bool winter)
        {
            if (mode == BirdMode.Flying && sp == BirdSpecies.GreylagGoose) return (15, 50);
            if (mode == BirdMode.Flying && sp == BirdSpecies.Crane) return (10, 40);
            if (sp == BirdSpecies.BlackGrouse && (local.Month == 4 || local.Month == 5)) return (4, 12);
            return GroupSize(sp, s, winter);
        }

        static BirdMode ModeOf(BirdSpecies sp, BirdHabitat h, float u, DateTime local) => sp switch
        {
            BirdSpecies.GreylagGoose => GooseMigration(local) && u < 0.35f ? BirdMode.Flying : h == BirdHabitat.Water ? BirdMode.Water : BirdMode.Ground,
            BirdSpecies.Crane => CraneMigration(local) && u < 0.4f ? BirdMode.Flying : BirdMode.Ground,
            BirdSpecies.WhooperSwan or BirdSpecies.Cormorant => BirdMode.Water,
            BirdSpecies.GreyHeron or BirdSpecies.BlackGrouse or BirdSpecies.Capercaillie or BirdSpecies.Ptarmigan or BirdSpecies.PtarmiganWhite
                or BirdSpecies.GoldenPlover or BirdSpecies.Oystercatcher => BirdMode.Ground,
            BirdSpecies.HoodedCrow => u < 0.7f ? BirdMode.Ground : u < 0.85f ? BirdMode.Perched : BirdMode.Flying,
            BirdSpecies.Pigeon => u < 0.85f ? BirdMode.Ground : BirdMode.Flying,
            BirdSpecies.Sparrow => u < 0.5f ? BirdMode.Ground : BirdMode.Perched,
            BirdSpecies.Tit => BirdMode.Perched,
            BirdSpecies.Gull => h == BirdHabitat.Water ? (u < 0.5f ? BirdMode.Water : BirdMode.Flying) : (u < 0.4f ? BirdMode.Ground : BirdMode.Flying),
            BirdSpecies.Kestrel => BirdMode.Hovering,
            BirdSpecies.Chaffinch => u < 0.3f ? BirdMode.Ground : BirdMode.Perched,
            BirdSpecies.Fieldfare => u < 0.7f ? BirdMode.Ground : BirdMode.Perched,
            BirdSpecies.Wagtail => BirdMode.Ground,
            BirdSpecies.Swallow => BirdMode.Flying,
            BirdSpecies.Magpie => u < 0.6f ? BirdMode.Ground : BirdMode.Perched,
            BirdSpecies.Mallard or BirdSpecies.Eider => BirdMode.Water,
            _ => BirdMode.Soaring,
        };

        /// <summary>A day's number for the seeds (local date).</summary>
        public static ulong Day(DateTime local) => (ulong)(local.Year * 400 + local.DayOfYear);

        /// <summary>Whether a group is drawn at a QUALITY bird share (1 all, 0.5 half): from its seed, so the same half stays.</summary>
        public static bool Kept(in BirdGroup g, float share) => share >= 1f || ((g.Seed >> 40) & 0xFFFF) < share * 65536f;

        /// <summary>The seed of a cell (its grid index) on a day.</summary>
        public static ulong CellSeed(long cx, long cy, ulong day)
        {
            ulong h = (ulong)cx * 0x9E3779B97F4A7C15UL ^ ((ulong)cy + 0x632BE59BD9B4E019UL) * 0xBF58476D1CE4E5B9UL ^ day * 0x94D049BB133111EBUL;
            h ^= h >> 31; h *= 0xD6E8FEB86659FD93UL; h ^= h >> 29;
            return h;
        }

        /// <summary>Poisson draw (Knuth; λ is small here).</summary>
        public static int Poisson(ref RallyRandom r, float lambda)
        {
            if (lambda <= 0f) return 0;
            float l = math.exp(-math.min(lambda, 30f)), p = 1f;
            int k = 0;
            do { k++; p *= r.NextFloat(); } while (p > l && k < 60);
            return k - 1;
        }

        /// <summary>
        /// The groups of one cell on a day (<paramref name="density"/>: the debug link's multiplier, 1 in the game; a protected area
        /// multiplies each species by its guild's <see cref="NatureReserve.Factor"/>). Every species has
        /// its own stream (RallyRandom(cell seed).Fork(species)), so a change to one species' rate leaves the others where they were.
        /// </summary>
        public static void PlanCell(long cx, long cy, in BirdSite site, DateTime local, float density, List<BirdGroup> output)
        {
            var h = HabitatOf(site);
            bool winter = Winter(local);
            ulong seed = CellSeed(cx, cy, Day(local));
            for (int k = 0; k < SpeciesCount; k++)
            {
                var sp = (BirdSpecies)k;
                if (Eagle(sp)) continue;   // PlanEagle
                float lambda = Rate(sp, site, local) * CellKm2 * density * NatureReserve.Factor(site.Reserve, Guild(sp));
                if (lambda <= 0f) continue;
                var r = new RallyRandom(seed).Fork((ulong)k + 1);
                int n = Poisson(ref r, lambda);
                for (int i = 0; i < n; i++)
                {
                    var mode = ModeOf(sp, h, r.NextFloat(), local);
                    float u = r.NextFloat(), v = r.NextFloat();
                    var (lo, hi) = PlannedSize(sp, mode, site, local, winter);
                    output.Add(new BirdGroup
                    {
                        Species = sp, Mode = mode, U = u, V = v,
                        Count = (byte)r.Range(lo, hi + 1), Wake = r.NextFloat(), Seed = r.NextU64(),
                    });
                }
            }
        }

        /// <summary>Chance of a white-tailed eagle soaring in a 2 km cell during one slot (before time of day and weather).</summary>
        public static float SeaEagleChance(in BirdSite s)
        {
            if (s.SeaM > SeaEagleSea || s.GroundM > SeaEagleMaxGround) return 0f;
            float p = s.Lat >= 63 ? 0.02f : s.Lat >= 59.5 ? 0.012f : 0.004f;   // Trøndelag to Finnmark, the west coast, the Skagerrak
            return HabitatOf(s) == BirdHabitat.City ? p * 0.3f : p;
        }

        /// <summary>Chance of a golden eagle: inland (or the north's coastal mountains), high ground or steep relief, never over a city.</summary>
        public static float GoldenEagleChance(in BirdSite s)
        {
            if (HabitatOf(s) == BirdHabitat.City) return 0f;
            bool inland = s.SeaM > SeaEagleSea || s.Lat >= 65;
            if (!inland) return 0f;
            return s.GroundM >= GoldenGround || s.ReliefM >= GoldenRelief ? 0.006f : 0f;
        }

        /// <summary>
        /// The eagle of a 2 km cell in one slot of the scene clock, if any (<paramref name="slot"/>: seconds since the epoch / slot).
        /// Its circle's centre drifts in from ~1.5 km, circles for most of the slot and drifts out, so it never pops in close.
        /// </summary>
        public static bool PlanEagle(long cx, long cy, long slot, in BirdSite site, float density, out EaglePlan plan)
        {
            plan = default;
            ulong h = CellSeed(cx ^ 0x5EA, cy, (ulong)slot);
            var r = new RallyRandom(h).Fork(0xEA61E);
            float u = r.NextFloat();
            float rf = NatureReserve.Factor(site.Reserve, WildGuild.Raptor);
            float pw = SeaEagleChance(site) * density * rf, pg = GoldenEagleChance(site) * density * rf;
            BirdSpecies sp;
            if (u < pw) sp = BirdSpecies.WhiteTailedEagle;
            else if (u < pw + pg) sp = BirdSpecies.GoldenEagle;
            else return false;
            float a = r.Range(0f, 2f * math.PI), b = a + math.PI + r.Range(-0.8f, 0.8f);
            plan = new EaglePlan
            {
                Species = sp, Pair = sp == BirdSpecies.WhiteTailedEagle && r.NextFloat() < 0.1f,
                From = 1500f * new float2(math.sin(a), math.cos(a)), To = 1500f * new float2(math.sin(b), math.cos(b)),
                Radius = r.Range(60f, 150f), Height = r.Range(80f, 250f),
                Start = r.Range(0f, 600f), Length = r.Range(900f, 1200f), Seed = r.NextU64(),
            };
            return true;
        }

        /// <summary>The eagle's circle centre (m from the cell centre) at <paramref name="t"/> seconds into the slot; false when not there.</summary>
        public static bool EagleCentre(in EaglePlan e, float t, out float2 centre)
        {
            centre = default;
            float k = (t - e.Start) / e.Length;
            if (k < 0f || k > 1f) return false;
            // in over the first fifth, near the middle for most of the time, out over the last fifth
            float2 mid = (e.From + e.To) * 0.1f;
            centre = k < 0.2f ? math.lerp(e.From, mid, math.smoothstep(0f, 1f, k / 0.2f))
                   : k > 0.8f ? math.lerp(mid, e.To, math.smoothstep(0f, 1f, (k - 0.8f) / 0.2f))
                   : mid;
            return true;
        }

        public static ulong Hash(ulong a, ulong b)
        {
            ulong h = a * 0x9E3779B97F4A7C15UL ^ (b + 0x632BE59BD9B4E019UL + (a << 6) + (a >> 2));
            h ^= h >> 31; h *= 0xBF58476D1CE4E5B9UL; h ^= h >> 27; h *= 0x94D049BB133111EBUL; h ^= h >> 31;
            return h;
        }
        public static float Unit(ulong h) => (h >> 40) * (1f / 16777216f);
    }
}
