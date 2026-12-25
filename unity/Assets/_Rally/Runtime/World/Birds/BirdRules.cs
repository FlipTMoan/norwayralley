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
        // owner 2026-12-23: "Maybe also add more bird species reflecting seasonal changes" (tasks/plan_20261223_seasonal_birds.md)
        Raven, Bullfinch, Waxwing, SnowBunting, LongTailedDuck, Goldeneye, ArcticTern, Puffin, Kittiwake, Starling, Lapwing, Curlew, Redwing,
        Swift, BlackThroatedDiver, PinkFootedGoose,
        // models only (never planned): the brown hens in a flock of mallards or eiders, and the drakes' own late-summer plumage (BirdRules.ModelOf)
        MallardHen, EiderHen,
        // owner 2026-12-23: "the birds look great, add 25 most common missing birds to the collection" (tasks/plan_20261223_common_birds.md).
        // They share the groups of the older species (BirdRules.Share); Gull is the herring gull since.
        WillowWarbler, Brambling, MeadowPipit, Robin, Blackbird, Siskin, Redpoll, SongThrush, Goldcrest, WillowTit, BlueTit, Dunnock, Wren,
        PiedFlycatcher, Wheatear, Bluethroat, WoodPigeon, Redstart, Greenfinch, HouseMartin, CommonGull, CommonSandpiper, Yellowhammer, Jackdaw,
        GreatBlackBackedGull,
        // owner 2026-12-23: "Keep adding typical norwegian bird species..." (tasks/plan_20261223_typical_birds.md); they share groups in the same way
        Guillemot, BlackGuillemot, Gannet, PurpleSandpiper, Turnstone, Merganser, VelvetScoter, Shelduck, BarnacleGoose, CanadaGoose, MuteSwan, Dipper,
        Osprey, Goosander, RedThroatedDiver, TuftedDuck, Wigeon, BlackHeadedGull, RingOuzel, RoughLeggedBuzzard, LongTailedSkua, Dotterel, BlackWoodpecker, SpottedWoodpecker,
        Crossbill, SiberianJay, Jay, Goshawk, HawkOwl, Nuthatch, CommonBuzzard, Cuckoo, Redshank,
        // owner 2026-12-23: "If the birds are not too resource hungry make 50 more species", "Make it 150 species" (tasks/plan_20261223_more_birds.md); shares again
        Razorbill, Shag, CommonScoter, Teal, CommonTern, LesserBlackBackedGull, RockPtarmigan, HazelGrouse, Dunlin, CollaredDove, Rook, Sparrowhawk, TawnyOwl,
        Treecreeper, Nutcracker, LaplandBunting, RedNeckedPhalarope, Skylark,
        LittleAuk, ArcticSkua, Fulmar, GlaucousGull, KingEider, GreatNorthernDiver, RingedPlover, RockPipit, BrentGoose, GreatCrestedGrebe, SlavonianGrebe, Coot, Moorhen,
        GreyWagtail, Greenshank, Whimbrel, Snipe, SandMartin, ShortEaredOwl, Peregrine, Woodcock, GreatGreyShrike, ReedBunting, TreeSparrow, Goldfinch, Linnet, Whinchat, YellowWagtail,
        CrestedTit, LongTailedTit, GreenWoodpecker, Blackcap, SpottedFlycatcher,
        // owner 2026-12-24: "Add more raptors. Hawk an pygmy owls at daytime in winter": planned by themselves (HostRate), as the hawks, buzzards and falcons are now besides their shares
        PygmyOwl, GreatGreyOwl, HenHarrier, Merlin, Gyrfalcon, Hobby,
        // owner 2026-12-25: "for ducks and passerines make sure to have female versions in addition. Flocks typically contain both": models only, as MallardHen (BirdRules.ModelOf),
        // for the ducks and the songbirds whose sexes can be told apart; and the great northern diver in the summer dress it leaves in
        LongTailedDuckHen, GoldeneyeHen, MerganserHen, VelvetScoterHen, GoosanderHen, TuftedDuckHen, WigeonHen, CommonScoterHen, TealHen, KingEiderHen,
        SparrowHen, ChaffinchHen, BramblingHen, BullfinchHen, GreenfinchHen, SiskinHen, LinnetHen, RedpollHen, CrossbillHen, YellowhammerHen, ReedBuntingHen,
        SnowBuntingHen, LaplandBuntingHen, BlackbirdHen, RingOuzelHen, RedstartHen, WheatearHen, WhinchatHen, BluethroatHen, PiedFlycatcherHen, BlackcapHen,
        GreyWagtailHen, YellowWagtailHen,
        GreatNorthernDiverSummer,
        // owner 2026-12-25: "Eagle owl, great gray owl, ural owl are large owls needed in addition to tengmalms etc . Make sure they are distributed correctly" (BirdRules.Owls.cs); the snowy owl's female is a model only
        EagleOwl, UralOwl, TengmalmsOwl, LongEaredOwl, SnowyOwl, SnowyOwlHen,
    }

    /// <summary>What a group does: on the ground (pecking, flushed by the car), perched in a tree, on the water, looping in the air, soaring high.</summary>
    public enum BirdMode : byte { Ground, Perched, Water, Flying, Soaring, Hovering }

    /// <summary>The kind of place a cell is, for the rates.</summary>
    public enum BirdHabitat : byte { City, Town, Farm, Forest, Open, Mountain, Water }

    /// <summary>One cell of the map as the birds see it (from the tiles: houses, cover class, crown, heights, the sea).</summary>
    public struct BirdSite
    {
        public double Lat, Lon;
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
        /// <summary>Highest less lowest ground within some 300 m, and how far the ground falls below the centre within some 600 m (m): crags and valley sides, for the eagle owl.</summary>
        public float SteepM, DropM;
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
        /// <summary>One of the groups a bird watching site adds (<see cref="BirdRules.Places"/>).</summary>
        public bool Place;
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
    public static partial class BirdRules
    {
        /// <summary>All values of <see cref="BirdSpecies"/>, the models only among them (<see cref="BirdNames.Count"/>: the species).</summary>
        public const int SpeciesCount = 199;
        /// <summary>Planning cell (m) and its area (km²); eagle cell (m) and slot (s).</summary>
        public const float Cell = 128f, CellKm2 = Cell * Cell * 1e-6f, EagleCell = 2048f, EagleSlot = 1800f;
        /// <summary>"No sea found" distance (m).</summary>
        public const float FarSea = 5000f;
        /// <summary>City: footprint share over the 3×3 cells and houses there.</summary>
        public const float CityShare = 0.2f;
        public const int CityHouses = 20, TownHouses = 12;
        /// <summary>White-tailed eagles: sea within this (m), ground under <see cref="SeaEagleMaxGround"/>; golden eagles: ground or relief.</summary>
        public const float SeaEagleSea = 2500f, SeaEagleMaxGround = 600f, GoldenGround = 300f, GoldenRelief = 250f;

        /// <summary>The English name (<see cref="BirdNames"/>), for the log and the survey; the model values say which they are.</summary>
        public static string Name(BirdSpecies s) => BirdNames.Of(s).en + (s == BirdSpecies.PtarmiganWhite ? " (winter white)" : s == BirdSpecies.GreatNorthernDiverSummer ? " (summer)" : Hen(s) ? " hen" : "");

        /// <summary>A model value of a female (<see cref="BirdNames.SpeciesOf"/>: of which species).</summary>
        public static bool Hen(BirdSpecies s) => BirdNames.SpeciesOf(s) != s && BirdNames.HenOf(BirdNames.SpeciesOf(s)) == s;
        /// <summary>A model of another species' value, never planned by itself: the females and the great northern diver's summer dress.</summary>
        public static bool ModelOnly(BirdSpecies s) => s == BirdSpecies.GreatNorthernDiverSummer || Hen(s);

        /// <summary>Body length and wingspan (m): real sizes.</summary>
        public static float Length(BirdSpecies s) => s switch
        {
            BirdSpecies.HoodedCrow => 0.47f, BirdSpecies.Pigeon => 0.32f, BirdSpecies.Sparrow => 0.15f, BirdSpecies.Tit => 0.14f, BirdSpecies.Gull => 0.6f,
            BirdSpecies.GoldenEagle => 0.85f, BirdSpecies.WhiteTailedEagle => 0.9f, BirdSpecies.Kestrel => 0.34f, BirdSpecies.Chaffinch => 0.15f,
            BirdSpecies.Fieldfare => 0.26f, BirdSpecies.Wagtail => 0.18f, BirdSpecies.Swallow => 0.18f, BirdSpecies.Magpie => 0.45f, BirdSpecies.Mallard => 0.58f,
            BirdSpecies.GreylagGoose => 0.82f, BirdSpecies.WhooperSwan => 1.5f, BirdSpecies.GreyHeron => 0.95f, BirdSpecies.Oystercatcher => 0.42f,
            BirdSpecies.Cormorant => 0.9f, BirdSpecies.Crane => 1.15f, BirdSpecies.BlackGrouse => 0.55f, BirdSpecies.Capercaillie => 0.85f,
            BirdSpecies.Ptarmigan or BirdSpecies.PtarmiganWhite => 0.38f, BirdSpecies.GoldenPlover => 0.28f,
            BirdSpecies.Raven => 0.64f, BirdSpecies.Bullfinch => 0.16f, BirdSpecies.Waxwing => 0.2f, BirdSpecies.SnowBunting => 0.165f, BirdSpecies.LongTailedDuck => 0.53f,
            BirdSpecies.Goldeneye => 0.46f, BirdSpecies.ArcticTern => 0.36f, BirdSpecies.Puffin => 0.29f, BirdSpecies.Kittiwake => 0.4f, BirdSpecies.Starling => 0.215f,
            BirdSpecies.Lapwing => 0.3f, BirdSpecies.Curlew => 0.56f, BirdSpecies.Redwing => 0.21f, BirdSpecies.Swift => 0.17f, BirdSpecies.BlackThroatedDiver => 0.68f,
            BirdSpecies.PinkFootedGoose => 0.7f, BirdSpecies.MallardHen => 0.58f,
            BirdSpecies.WillowWarbler => 0.115f, BirdSpecies.Brambling => 0.15f, BirdSpecies.MeadowPipit => 0.15f, BirdSpecies.Robin => 0.135f, BirdSpecies.Blackbird => 0.25f, BirdSpecies.Siskin => 0.12f,
            BirdSpecies.Redpoll => 0.125f, BirdSpecies.SongThrush => 0.225f, BirdSpecies.Goldcrest => 0.09f, BirdSpecies.WillowTit => 0.12f, BirdSpecies.BlueTit => 0.115f, BirdSpecies.Dunnock => 0.14f,
            BirdSpecies.Wren => 0.095f, BirdSpecies.PiedFlycatcher => 0.13f, BirdSpecies.Wheatear => 0.15f, BirdSpecies.Bluethroat => 0.14f, BirdSpecies.WoodPigeon => 0.41f, BirdSpecies.Redstart => 0.14f,
            BirdSpecies.Greenfinch => 0.15f, BirdSpecies.HouseMartin => 0.14f, BirdSpecies.CommonGull => 0.42f, BirdSpecies.CommonSandpiper => 0.2f, BirdSpecies.Yellowhammer => 0.165f, BirdSpecies.Jackdaw => 0.33f,
            BirdSpecies.GreatBlackBackedGull => 0.71f,
            BirdSpecies.Guillemot => 0.42f, BirdSpecies.BlackGuillemot => 0.33f, BirdSpecies.Gannet => 0.92f, BirdSpecies.PurpleSandpiper => 0.21f, BirdSpecies.Turnstone => 0.23f, BirdSpecies.Merganser => 0.55f,
            BirdSpecies.VelvetScoter => 0.55f, BirdSpecies.Shelduck => 0.62f, BirdSpecies.BarnacleGoose => 0.64f, BirdSpecies.CanadaGoose => 0.98f, BirdSpecies.MuteSwan => 1.5f, BirdSpecies.Dipper => 0.185f,
            BirdSpecies.Osprey => 0.57f, BirdSpecies.Goosander => 0.64f, BirdSpecies.RedThroatedDiver => 0.6f, BirdSpecies.TuftedDuck => 0.43f, BirdSpecies.Wigeon => 0.48f, BirdSpecies.BlackHeadedGull => 0.38f,
            BirdSpecies.RingOuzel => 0.25f, BirdSpecies.RoughLeggedBuzzard => 0.57f, BirdSpecies.LongTailedSkua => 0.5f, BirdSpecies.Dotterel => 0.215f, BirdSpecies.BlackWoodpecker => 0.48f, BirdSpecies.SpottedWoodpecker => 0.24f,
            BirdSpecies.PygmyOwl => 0.17f, BirdSpecies.GreatGreyOwl => 0.66f, BirdSpecies.HenHarrier => 0.48f, BirdSpecies.Merlin => 0.29f, BirdSpecies.Gyrfalcon => 0.56f, BirdSpecies.Hobby => 0.33f,
            BirdSpecies.Crossbill => 0.165f, BirdSpecies.SiberianJay => 0.29f, BirdSpecies.Jay => 0.34f, BirdSpecies.Goshawk => 0.58f, BirdSpecies.HawkOwl => 0.38f, BirdSpecies.Nuthatch => 0.14f,
            BirdSpecies.CommonBuzzard => 0.54f, BirdSpecies.Cuckoo => 0.34f, BirdSpecies.Redshank => 0.28f,
            BirdSpecies.Razorbill => 0.39f, BirdSpecies.Shag => 0.72f, BirdSpecies.CommonScoter => 0.49f, BirdSpecies.Teal => 0.36f, BirdSpecies.CommonTern => 0.34f, BirdSpecies.LesserBlackBackedGull => 0.54f, BirdSpecies.RockPtarmigan => 0.35f, BirdSpecies.HazelGrouse => 0.36f, BirdSpecies.Dunlin => 0.19f, BirdSpecies.CollaredDove => 0.32f, BirdSpecies.Rook => 0.45f, BirdSpecies.Sparrowhawk => 0.35f, BirdSpecies.TawnyOwl => 0.38f, BirdSpecies.Treecreeper => 0.125f, BirdSpecies.Nutcracker => 0.33f, BirdSpecies.LaplandBunting => 0.155f, BirdSpecies.RedNeckedPhalarope => 0.18f, BirdSpecies.Skylark => 0.175f,
            BirdSpecies.LittleAuk => 0.18f, BirdSpecies.ArcticSkua => 0.44f, BirdSpecies.Fulmar => 0.48f, BirdSpecies.GlaucousGull => 0.66f, BirdSpecies.KingEider => 0.58f, BirdSpecies.GreatNorthernDiver => 0.8f, BirdSpecies.RingedPlover => 0.19f,
            BirdSpecies.RockPipit => 0.165f, BirdSpecies.BrentGoose => 0.59f, BirdSpecies.GreatCrestedGrebe => 0.49f, BirdSpecies.SlavonianGrebe => 0.35f, BirdSpecies.Coot => 0.38f, BirdSpecies.Moorhen => 0.33f, BirdSpecies.GreyWagtail => 0.19f,
            BirdSpecies.Greenshank => 0.32f, BirdSpecies.Whimbrel => 0.42f, BirdSpecies.Snipe => 0.26f, BirdSpecies.SandMartin => 0.12f, BirdSpecies.ShortEaredOwl => 0.38f, BirdSpecies.Peregrine => 0.45f, BirdSpecies.Woodcock => 0.35f,
            BirdSpecies.GreatGreyShrike => 0.25f, BirdSpecies.ReedBunting => 0.155f, BirdSpecies.TreeSparrow => 0.14f, BirdSpecies.Goldfinch => 0.125f, BirdSpecies.Linnet => 0.135f, BirdSpecies.Whinchat => 0.13f, BirdSpecies.YellowWagtail => 0.17f,
            BirdSpecies.CrestedTit => 0.115f, BirdSpecies.LongTailedTit => 0.14f, BirdSpecies.GreenWoodpecker => 0.33f, BirdSpecies.Blackcap => 0.14f, BirdSpecies.SpottedFlycatcher => 0.145f,
            BirdSpecies.EagleOwl => 0.68f, BirdSpecies.UralOwl => 0.59f, BirdSpecies.TengmalmsOwl => 0.26f, BirdSpecies.LongEaredOwl => 0.36f, BirdSpecies.SnowyOwl => 0.61f,
            _ when ModelOnly(s) => Length(BirdNames.SpeciesOf(s)), _ => 0.6f,
        };
        public static float Span(BirdSpecies s) => s switch
        {
            BirdSpecies.HoodedCrow => 0.95f, BirdSpecies.Pigeon => 0.65f, BirdSpecies.Sparrow => 0.23f, BirdSpecies.Tit => 0.24f, BirdSpecies.Gull => 1.4f,
            BirdSpecies.GoldenEagle => 2.1f, BirdSpecies.WhiteTailedEagle => 2.3f, BirdSpecies.Kestrel => 0.75f, BirdSpecies.Chaffinch => 0.26f,
            BirdSpecies.Fieldfare => 0.42f, BirdSpecies.Wagtail => 0.28f, BirdSpecies.Swallow => 0.33f, BirdSpecies.Magpie => 0.56f, BirdSpecies.Mallard => 0.9f,
            BirdSpecies.GreylagGoose => 1.6f, BirdSpecies.WhooperSwan => 2.3f, BirdSpecies.GreyHeron => 1.85f, BirdSpecies.Oystercatcher => 0.83f,
            BirdSpecies.Cormorant => 1.45f, BirdSpecies.Crane => 2.2f, BirdSpecies.BlackGrouse => 0.85f, BirdSpecies.Capercaillie => 1.2f,
            BirdSpecies.Ptarmigan or BirdSpecies.PtarmiganWhite => 0.6f, BirdSpecies.GoldenPlover => 0.72f,
            BirdSpecies.Raven => 1.3f, BirdSpecies.Bullfinch => 0.26f, BirdSpecies.Waxwing => 0.34f, BirdSpecies.SnowBunting => 0.35f, BirdSpecies.LongTailedDuck => 0.76f,
            BirdSpecies.Goldeneye => 0.72f, BirdSpecies.ArcticTern => 0.78f, BirdSpecies.Puffin => 0.55f, BirdSpecies.Kittiwake => 1.02f, BirdSpecies.Starling => 0.39f,
            BirdSpecies.Lapwing => 0.8f, BirdSpecies.Curlew => 0.9f, BirdSpecies.Redwing => 0.35f, BirdSpecies.Swift => 0.44f, BirdSpecies.BlackThroatedDiver => 1.2f,
            BirdSpecies.PinkFootedGoose => 1.5f, BirdSpecies.MallardHen => 0.9f,
            BirdSpecies.WillowWarbler => 0.2f, BirdSpecies.Brambling => 0.26f, BirdSpecies.MeadowPipit => 0.24f, BirdSpecies.Robin => 0.21f, BirdSpecies.Blackbird => 0.36f, BirdSpecies.Siskin => 0.21f,
            BirdSpecies.Redpoll => 0.22f, BirdSpecies.SongThrush => 0.35f, BirdSpecies.Goldcrest => 0.145f, BirdSpecies.WillowTit => 0.19f, BirdSpecies.BlueTit => 0.19f, BirdSpecies.Dunnock => 0.2f,
            BirdSpecies.Wren => 0.15f, BirdSpecies.PiedFlycatcher => 0.225f, BirdSpecies.Wheatear => 0.29f, BirdSpecies.Bluethroat => 0.21f, BirdSpecies.WoodPigeon => 0.77f, BirdSpecies.Redstart => 0.225f,
            BirdSpecies.Greenfinch => 0.26f, BirdSpecies.HouseMartin => 0.28f, BirdSpecies.CommonGull => 1.15f, BirdSpecies.CommonSandpiper => 0.35f, BirdSpecies.Yellowhammer => 0.265f, BirdSpecies.Jackdaw => 0.68f,
            BirdSpecies.GreatBlackBackedGull => 1.6f,
            BirdSpecies.Guillemot => 0.68f, BirdSpecies.BlackGuillemot => 0.55f, BirdSpecies.Gannet => 1.75f, BirdSpecies.PurpleSandpiper => 0.43f, BirdSpecies.Turnstone => 0.53f, BirdSpecies.Merganser => 0.78f,
            BirdSpecies.VelvetScoter => 0.94f, BirdSpecies.Shelduck => 1.2f, BirdSpecies.BarnacleGoose => 1.4f, BirdSpecies.CanadaGoose => 1.72f, BirdSpecies.MuteSwan => 2.2f, BirdSpecies.Dipper => 0.28f,
            BirdSpecies.Osprey => 1.6f, BirdSpecies.Goosander => 0.92f, BirdSpecies.RedThroatedDiver => 1.1f, BirdSpecies.TuftedDuck => 0.7f, BirdSpecies.Wigeon => 0.8f, BirdSpecies.BlackHeadedGull => 1.02f,
            BirdSpecies.RingOuzel => 0.4f, BirdSpecies.RoughLeggedBuzzard => 1.38f, BirdSpecies.LongTailedSkua => 1.1f, BirdSpecies.Dotterel => 0.6f, BirdSpecies.BlackWoodpecker => 0.7f, BirdSpecies.SpottedWoodpecker => 0.38f,
            BirdSpecies.PygmyOwl => 0.36f, BirdSpecies.GreatGreyOwl => 1.42f, BirdSpecies.HenHarrier => 1.1f, BirdSpecies.Merlin => 0.62f, BirdSpecies.Gyrfalcon => 1.25f, BirdSpecies.Hobby => 0.8f,
            BirdSpecies.Crossbill => 0.29f, BirdSpecies.SiberianJay => 0.43f, BirdSpecies.Jay => 0.55f, BirdSpecies.Goshawk => 1.1f, BirdSpecies.HawkOwl => 0.76f, BirdSpecies.Nuthatch => 0.25f,
            BirdSpecies.CommonBuzzard => 1.24f, BirdSpecies.Cuckoo => 0.58f, BirdSpecies.Redshank => 0.62f,
            BirdSpecies.Razorbill => 0.66f, BirdSpecies.Shag => 1.0f, BirdSpecies.CommonScoter => 0.84f, BirdSpecies.Teal => 0.6f, BirdSpecies.CommonTern => 0.8f, BirdSpecies.LesserBlackBackedGull => 1.3f, BirdSpecies.RockPtarmigan => 0.57f, BirdSpecies.HazelGrouse => 0.51f, BirdSpecies.Dunlin => 0.4f, BirdSpecies.CollaredDove => 0.51f, BirdSpecies.Rook => 0.9f, BirdSpecies.Sparrowhawk => 0.68f, BirdSpecies.TawnyOwl => 0.99f, BirdSpecies.Treecreeper => 0.19f, BirdSpecies.Nutcracker => 0.53f, BirdSpecies.LaplandBunting => 0.27f, BirdSpecies.RedNeckedPhalarope => 0.36f, BirdSpecies.Skylark => 0.33f,
            BirdSpecies.LittleAuk => 0.44f, BirdSpecies.ArcticSkua => 1.15f, BirdSpecies.Fulmar => 1.07f, BirdSpecies.GlaucousGull => 1.55f, BirdSpecies.KingEider => 0.95f, BirdSpecies.GreatNorthernDiver => 1.35f, BirdSpecies.RingedPlover => 0.52f,
            BirdSpecies.RockPipit => 0.26f, BirdSpecies.BrentGoose => 1.15f, BirdSpecies.GreatCrestedGrebe => 0.88f, BirdSpecies.SlavonianGrebe => 0.62f, BirdSpecies.Coot => 0.75f, BirdSpecies.Moorhen => 0.52f, BirdSpecies.GreyWagtail => 0.26f,
            BirdSpecies.Greenshank => 0.69f, BirdSpecies.Whimbrel => 0.82f, BirdSpecies.Snipe => 0.45f, BirdSpecies.SandMartin => 0.28f, BirdSpecies.ShortEaredOwl => 1.0f, BirdSpecies.Peregrine => 1.05f, BirdSpecies.Woodcock => 0.6f,
            BirdSpecies.GreatGreyShrike => 0.32f, BirdSpecies.ReedBunting => 0.24f, BirdSpecies.TreeSparrow => 0.21f, BirdSpecies.Goldfinch => 0.235f, BirdSpecies.Linnet => 0.235f, BirdSpecies.Whinchat => 0.23f, BirdSpecies.YellowWagtail => 0.25f,
            BirdSpecies.CrestedTit => 0.185f, BirdSpecies.LongTailedTit => 0.175f, BirdSpecies.GreenWoodpecker => 0.5f, BirdSpecies.Blackcap => 0.215f, BirdSpecies.SpottedFlycatcher => 0.245f,
            BirdSpecies.EagleOwl => 1.74f, BirdSpecies.UralOwl => 1.34f, BirdSpecies.TengmalmsOwl => 0.56f, BirdSpecies.LongEaredOwl => 0.94f, BirdSpecies.SnowyOwl => 1.5f,
            _ when ModelOnly(s) => Span(BirdNames.SpeciesOf(s)), _ => 0.95f,
        };
        /// <summary>Wing beats per second in flapping flight.</summary>
        public static float FlapHz(BirdSpecies s) => s switch
        {
            BirdSpecies.HoodedCrow => 3.5f, BirdSpecies.Pigeon => 5.5f, BirdSpecies.Sparrow => 12f, BirdSpecies.Tit => 12f, BirdSpecies.Gull => 2.8f,
            BirdSpecies.Kestrel => 6f, BirdSpecies.Chaffinch => 14f, BirdSpecies.Fieldfare => 8f, BirdSpecies.Wagtail => 12f, BirdSpecies.Swallow => 8f,
            BirdSpecies.Magpie => 5f, BirdSpecies.Mallard => 5f, BirdSpecies.Eider => 5f,
            BirdSpecies.GreylagGoose => 3.5f, BirdSpecies.WhooperSwan => 2.8f, BirdSpecies.GreyHeron => 2.2f, BirdSpecies.Oystercatcher => 5f,
            BirdSpecies.Cormorant => 3.5f, BirdSpecies.Crane => 2.4f, BirdSpecies.BlackGrouse => 9f, BirdSpecies.Capercaillie => 6f,
            BirdSpecies.Ptarmigan or BirdSpecies.PtarmiganWhite => 9f, BirdSpecies.GoldenPlover => 6f,
            BirdSpecies.Raven => 3.2f, BirdSpecies.Bullfinch or BirdSpecies.SnowBunting => 12f, BirdSpecies.Waxwing or BirdSpecies.Starling => 10f, BirdSpecies.Redwing => 9f,
            BirdSpecies.LongTailedDuck or BirdSpecies.Goldeneye => 8f, BirdSpecies.ArcticTern => 3.2f, BirdSpecies.Puffin => 10f, BirdSpecies.Kittiwake => 3.4f,
            BirdSpecies.Lapwing => 3f, BirdSpecies.Curlew => 4f, BirdSpecies.Swift => 9f, BirdSpecies.BlackThroatedDiver => 4.5f, BirdSpecies.PinkFootedGoose => 4f,
            BirdSpecies.Goldcrest or BirdSpecies.Wren => 18f, BirdSpecies.Blackbird or BirdSpecies.SongThrush => 9f, BirdSpecies.WoodPigeon => 5f, BirdSpecies.HouseMartin => 8f,
            BirdSpecies.CommonGull => 3.2f, BirdSpecies.GreatBlackBackedGull => 2.4f, BirdSpecies.CommonSandpiper => 8f, BirdSpecies.Jackdaw => 5f,
            BirdSpecies.Guillemot => 9f, BirdSpecies.BlackGuillemot => 9f, BirdSpecies.Gannet => 2.6f, BirdSpecies.PurpleSandpiper => 8f, BirdSpecies.Turnstone => 7f, BirdSpecies.Merganser => 7f,
            BirdSpecies.VelvetScoter => 6f, BirdSpecies.Shelduck => 4.5f, BirdSpecies.BarnacleGoose => 4f, BirdSpecies.CanadaGoose => 3.4f, BirdSpecies.MuteSwan => 2.8f, BirdSpecies.Dipper => 11f,
            BirdSpecies.Osprey => 2.6f, BirdSpecies.Goosander => 6f, BirdSpecies.RedThroatedDiver => 4.6f, BirdSpecies.TuftedDuck => 8f, BirdSpecies.Wigeon => 7f, BirdSpecies.BlackHeadedGull => 3.4f,
            BirdSpecies.RingOuzel => 9f, BirdSpecies.RoughLeggedBuzzard => 2.8f, BirdSpecies.LongTailedSkua => 3.2f, BirdSpecies.Dotterel => 6f, BirdSpecies.BlackWoodpecker => 4f, BirdSpecies.SpottedWoodpecker => 7f,
            BirdSpecies.PygmyOwl => 9f, BirdSpecies.GreatGreyOwl => 2f, BirdSpecies.HenHarrier => 2.8f, BirdSpecies.Merlin => 6f, BirdSpecies.Gyrfalcon => 3.6f, BirdSpecies.Hobby => 5f,
            BirdSpecies.Crossbill => 12f, BirdSpecies.SiberianJay => 5f, BirdSpecies.Jay => 4.5f, BirdSpecies.Goshawk => 3.4f, BirdSpecies.HawkOwl => 4f, BirdSpecies.Nuthatch => 12f,
            BirdSpecies.CommonBuzzard => 2.8f, BirdSpecies.Cuckoo => 4f, BirdSpecies.Redshank => 6f,
            BirdSpecies.Razorbill => 9f, BirdSpecies.Shag => 4f, BirdSpecies.CommonScoter => 7f, BirdSpecies.Teal => 9f, BirdSpecies.CommonTern => 3.2f, BirdSpecies.LesserBlackBackedGull => 2.7f, BirdSpecies.RockPtarmigan => 9f, BirdSpecies.HazelGrouse => 10f, BirdSpecies.Dunlin => 9f, BirdSpecies.CollaredDove => 5.5f, BirdSpecies.Rook => 3.6f, BirdSpecies.Sparrowhawk => 5f, BirdSpecies.TawnyOwl => 3f, BirdSpecies.Treecreeper => 13f, BirdSpecies.Nutcracker => 4.5f, BirdSpecies.LaplandBunting => 12f, BirdSpecies.RedNeckedPhalarope => 9f, BirdSpecies.Skylark => 9f,
            BirdSpecies.LittleAuk => 11f, BirdSpecies.ArcticSkua => 3.4f, BirdSpecies.Fulmar => 3f, BirdSpecies.GlaucousGull => 2.5f, BirdSpecies.KingEider => 5f, BirdSpecies.GreatNorthernDiver => 4f, BirdSpecies.RingedPlover => 8f,
            BirdSpecies.RockPipit => 13f, BirdSpecies.BrentGoose => 4.5f, BirdSpecies.GreatCrestedGrebe => 6f, BirdSpecies.SlavonianGrebe => 7f, BirdSpecies.Coot => 7f, BirdSpecies.Moorhen => 8f, BirdSpecies.GreyWagtail => 12f,
            BirdSpecies.Greenshank => 6f, BirdSpecies.Whimbrel => 5f, BirdSpecies.Snipe => 7f, BirdSpecies.SandMartin => 8f, BirdSpecies.ShortEaredOwl => 2.4f, BirdSpecies.Peregrine => 4.5f, BirdSpecies.Woodcock => 4f,
            BirdSpecies.GreatGreyShrike => 9f, BirdSpecies.ReedBunting => 13f, BirdSpecies.TreeSparrow => 13f, BirdSpecies.Goldfinch => 13f, BirdSpecies.Linnet => 13f, BirdSpecies.Whinchat => 13f, BirdSpecies.YellowWagtail => 12f,
            BirdSpecies.CrestedTit => 13f, BirdSpecies.LongTailedTit => 15f, BirdSpecies.GreenWoodpecker => 6f, BirdSpecies.Blackcap => 13f, BirdSpecies.SpottedFlycatcher => 13f,
            BirdSpecies.EagleOwl or BirdSpecies.SnowyOwl => 2f, BirdSpecies.UralOwl => 2.2f, BirdSpecies.LongEaredOwl => 2.6f, BirdSpecies.TengmalmsOwl => 5f,
            _ when Common(s) => 13f, _ => 1.8f,
        };
        /// <summary>Distance (m) at which a group on the ground takes off from the car (0: never).</summary>
        public static float FlushM(BirdSpecies s) => s switch
        {
            BirdSpecies.HoodedCrow => 35f, BirdSpecies.Gull => 25f, BirdSpecies.Pigeon => 12f, BirdSpecies.Sparrow => 10f,
            BirdSpecies.Magpie => 20f, BirdSpecies.Fieldfare => 20f, BirdSpecies.Chaffinch => 8f, BirdSpecies.Wagtail => 8f,
            BirdSpecies.GreylagGoose => 60f, BirdSpecies.GreyHeron => 70f, BirdSpecies.Crane => 90f, BirdSpecies.Oystercatcher => 25f,
            BirdSpecies.BlackGrouse => 30f, BirdSpecies.Capercaillie => 20f, BirdSpecies.Ptarmigan or BirdSpecies.PtarmiganWhite => 10f, BirdSpecies.GoldenPlover => 15f,
            BirdSpecies.Raven => 45f, BirdSpecies.SnowBunting => 20f, BirdSpecies.Starling => 15f, BirdSpecies.Lapwing => 35f, BirdSpecies.Curlew => 50f,
            BirdSpecies.Redwing => 15f, BirdSpecies.Bullfinch => 9f, BirdSpecies.PinkFootedGoose => 80f,
            BirdSpecies.CommonGull => 22f, BirdSpecies.GreatBlackBackedGull => 35f, BirdSpecies.WoodPigeon => 30f, BirdSpecies.Jackdaw => 20f, BirdSpecies.CommonSandpiper => 20f,
            BirdSpecies.Blackbird or BirdSpecies.SongThrush or BirdSpecies.Wheatear => 12f, BirdSpecies.HouseMartin => 0f,
            BirdSpecies.PurpleSandpiper => 15f, BirdSpecies.Turnstone => 18f, BirdSpecies.Shelduck => 45f, BirdSpecies.BarnacleGoose => 45f, BirdSpecies.CanadaGoose => 40f, BirdSpecies.Dipper => 18f,
            BirdSpecies.BlackHeadedGull => 22f, BirdSpecies.RingOuzel => 25f, BirdSpecies.LongTailedSkua => 40f, BirdSpecies.Dotterel => 12f, BirdSpecies.Jay => 25f, BirdSpecies.Redshank => 40f,
            BirdSpecies.LesserBlackBackedGull => 28f, BirdSpecies.RockPtarmigan => 8f, BirdSpecies.HazelGrouse => 15f, BirdSpecies.Dunlin => 15f, BirdSpecies.CollaredDove => 12f, BirdSpecies.Rook => 30f, BirdSpecies.Nutcracker => 25f, BirdSpecies.LaplandBunting => 10f, BirdSpecies.Skylark => 12f,
            BirdSpecies.GlaucousGull => 30f, BirdSpecies.RingedPlover => 15f, BirdSpecies.RockPipit => 12f, BirdSpecies.BrentGoose => 45f, BirdSpecies.GreyWagtail => 12f, BirdSpecies.Greenshank => 40f, BirdSpecies.Whimbrel => 45f,
            BirdSpecies.Snipe => 8f, BirdSpecies.ShortEaredOwl => 30f, BirdSpecies.ReedBunting => 10f, BirdSpecies.TreeSparrow => 10f, BirdSpecies.Goldfinch => 9f, BirdSpecies.Linnet => 10f, BirdSpecies.Whinchat => 12f,
            BirdSpecies.YellowWagtail => 10f, BirdSpecies.GreenWoodpecker => 25f,
            BirdSpecies.EagleOwl or BirdSpecies.SnowyOwl => 60f,
            _ when Common(s) => 8f,
            _ => 0f,   // ducks, divers, swans and cormorants paddle on, swallows, swifts and terns fly
        };
        /// <summary>Drawn out to this (m); eagles far, small birds near (a 14 cm tit is a pixel at 70 m).</summary>
        public static float DrawM(BirdSpecies s) => s switch
        {
            BirdSpecies.Sparrow => 70f, BirdSpecies.Tit => 70f, BirdSpecies.Chaffinch => 60f, BirdSpecies.Wagtail => 70f, BirdSpecies.Fieldfare => 120f,
            BirdSpecies.Swallow => 120f, BirdSpecies.Pigeon => 180f, BirdSpecies.Magpie => 200f, BirdSpecies.HoodedCrow => 250f, BirdSpecies.Mallard => 250f,
            BirdSpecies.Gull => 350f, BirdSpecies.Eider => 350f, BirdSpecies.Kestrel => 400f,
            BirdSpecies.GreylagGoose => 600f, BirdSpecies.WhooperSwan => 500f, BirdSpecies.GreyHeron => 350f, BirdSpecies.Oystercatcher => 200f,
            BirdSpecies.Cormorant => 350f, BirdSpecies.Crane => 600f, BirdSpecies.BlackGrouse => 200f, BirdSpecies.Capercaillie => 250f,
            BirdSpecies.Ptarmigan or BirdSpecies.PtarmiganWhite => 120f, BirdSpecies.GoldenPlover => 120f,
            BirdSpecies.Raven => 400f, BirdSpecies.Bullfinch or BirdSpecies.Redwing => 80f, BirdSpecies.Waxwing or BirdSpecies.Starling or BirdSpecies.Swift => 150f,
            BirdSpecies.SnowBunting => 120f, BirdSpecies.LongTailedDuck or BirdSpecies.Goldeneye or BirdSpecies.ArcticTern or BirdSpecies.Curlew => 250f,
            BirdSpecies.Puffin or BirdSpecies.Lapwing => 200f, BirdSpecies.Kittiwake or BirdSpecies.BlackThroatedDiver => 350f, BirdSpecies.PinkFootedGoose => 600f,
            BirdSpecies.CommonGull => 300f, BirdSpecies.GreatBlackBackedGull => 400f, BirdSpecies.WoodPigeon or BirdSpecies.Jackdaw => 200f, BirdSpecies.HouseMartin => 120f,
            BirdSpecies.Blackbird or BirdSpecies.SongThrush or BirdSpecies.CommonSandpiper => 100f,
            BirdSpecies.Guillemot => 250f, BirdSpecies.BlackGuillemot => 220f, BirdSpecies.Gannet => 600f, BirdSpecies.PurpleSandpiper => 100f, BirdSpecies.Turnstone => 110f, BirdSpecies.Merganser => 280f,
            BirdSpecies.VelvetScoter => 300f, BirdSpecies.Shelduck => 350f, BirdSpecies.BarnacleGoose => 450f, BirdSpecies.CanadaGoose => 500f, BirdSpecies.MuteSwan => 500f, BirdSpecies.Dipper => 90f,
            BirdSpecies.Osprey => 700f, BirdSpecies.Goosander => 320f, BirdSpecies.RedThroatedDiver => 320f, BirdSpecies.TuftedDuck => 230f, BirdSpecies.Wigeon => 250f, BirdSpecies.BlackHeadedGull => 280f,
            BirdSpecies.RingOuzel => 110f, BirdSpecies.RoughLeggedBuzzard => 700f, BirdSpecies.LongTailedSkua => 350f, BirdSpecies.Dotterel => 110f, BirdSpecies.BlackWoodpecker => 220f, BirdSpecies.SpottedWoodpecker => 120f,
            BirdSpecies.PygmyOwl => 130f, BirdSpecies.GreatGreyOwl => 350f, BirdSpecies.HenHarrier => 450f, BirdSpecies.Merlin => 280f, BirdSpecies.Gyrfalcon => 550f, BirdSpecies.Hobby => 320f,
            BirdSpecies.Crossbill => 90f, BirdSpecies.SiberianJay => 140f, BirdSpecies.Jay => 180f, BirdSpecies.Goshawk => 450f, BirdSpecies.HawkOwl => 250f, BirdSpecies.Nuthatch => 70f,
            BirdSpecies.CommonBuzzard => 650f, BirdSpecies.Cuckoo => 220f, BirdSpecies.Redshank => 180f,
            BirdSpecies.Razorbill => 240f, BirdSpecies.Shag => 320f, BirdSpecies.CommonScoter => 280f, BirdSpecies.Teal => 220f, BirdSpecies.CommonTern => 240f, BirdSpecies.LesserBlackBackedGull => 360f, BirdSpecies.RockPtarmigan => 120f, BirdSpecies.HazelGrouse => 110f, BirdSpecies.Dunlin => 100f, BirdSpecies.CollaredDove => 160f, BirdSpecies.Rook => 250f, BirdSpecies.Sparrowhawk => 300f, BirdSpecies.TawnyOwl => 150f, BirdSpecies.Treecreeper => 60f, BirdSpecies.Nutcracker => 170f, BirdSpecies.LaplandBunting => 80f, BirdSpecies.RedNeckedPhalarope => 100f, BirdSpecies.Skylark => 130f,
            BirdSpecies.LittleAuk => 120f, BirdSpecies.ArcticSkua => 350f, BirdSpecies.Fulmar => 380f, BirdSpecies.GlaucousGull => 380f, BirdSpecies.KingEider => 320f, BirdSpecies.GreatNorthernDiver => 360f, BirdSpecies.RingedPlover => 100f,
            BirdSpecies.RockPipit => 80f, BirdSpecies.BrentGoose => 400f, BirdSpecies.GreatCrestedGrebe => 270f, BirdSpecies.SlavonianGrebe => 200f, BirdSpecies.Coot => 230f, BirdSpecies.Moorhen => 180f, BirdSpecies.GreyWagtail => 80f,
            BirdSpecies.Greenshank => 180f, BirdSpecies.Whimbrel => 220f, BirdSpecies.Snipe => 200f, BirdSpecies.SandMartin => 110f, BirdSpecies.ShortEaredOwl => 350f, BirdSpecies.Peregrine => 500f, BirdSpecies.Woodcock => 200f,
            BirdSpecies.GreatGreyShrike => 140f, BirdSpecies.ReedBunting => 80f, BirdSpecies.TreeSparrow => 70f, BirdSpecies.Goldfinch => 80f, BirdSpecies.Linnet => 70f, BirdSpecies.Whinchat => 75f, BirdSpecies.YellowWagtail => 85f,
            BirdSpecies.CrestedTit => 65f, BirdSpecies.LongTailedTit => 75f, BirdSpecies.GreenWoodpecker => 180f, BirdSpecies.Blackcap => 60f, BirdSpecies.SpottedFlycatcher => 65f,
            _ when Common(s) => 70f,
            BirdSpecies.EagleOwl or BirdSpecies.SnowyOwl => 450f, BirdSpecies.UralOwl => 350f, BirdSpecies.LongEaredOwl => 300f, BirdSpecies.TengmalmsOwl => 170f,
            _ => 1200f,
        };
        /// <summary>The small passerines that rest at night (the night rule); the magpie, a crow, keeps the crows' hours.</summary>
        public static bool Songbird(BirdSpecies s) => s == BirdSpecies.Sparrow || s == BirdSpecies.Tit || s == BirdSpecies.Chaffinch || s == BirdSpecies.Fieldfare
            || s == BirdSpecies.Wagtail || s == BirdSpecies.Swallow || s == BirdSpecies.Bullfinch || s == BirdSpecies.Waxwing || s == BirdSpecies.SnowBunting
            || s == BirdSpecies.Starling || s == BirdSpecies.Redwing || s == BirdSpecies.Swift
            || (Common(s) && !IsGull(s) && s != BirdSpecies.WoodPigeon && s != BirdSpecies.CommonSandpiper && s != BirdSpecies.Jackdaw)
            || s == BirdSpecies.Dipper || s == BirdSpecies.RingOuzel || s == BirdSpecies.Crossbill || s == BirdSpecies.Nuthatch || s == BirdSpecies.SpottedWoodpecker
            || s == BirdSpecies.Treecreeper || s == BirdSpecies.LaplandBunting || s == BirdSpecies.Skylark || s == BirdSpecies.RockPipit || s == BirdSpecies.GreyWagtail || s == BirdSpecies.SandMartin || s == BirdSpecies.GreatGreyShrike || s == BirdSpecies.ReedBunting || s == BirdSpecies.TreeSparrow || s == BirdSpecies.Goldfinch || s == BirdSpecies.Linnet || s == BirdSpecies.Whinchat || s == BirdSpecies.YellowWagtail || s == BirdSpecies.CrestedTit || s == BirdSpecies.LongTailedTit || s == BirdSpecies.Blackcap || s == BirdSpecies.SpottedFlycatcher;
        /// <summary>The 25 common birds of 2026-12-23 (evening): planned as shares of the older species' groups (<see cref="Share"/>).</summary>
        public static bool Common(BirdSpecies s) => s >= BirdSpecies.WillowWarbler && s <= BirdSpecies.GreatBlackBackedGull;
        /// <summary>Birds that share the groups of others: the common ones and the typical ones after them.</summary>
        public static bool Shares(BirdSpecies s) => s >= BirdSpecies.WillowWarbler;
        /// <summary>The gulls but the kittiwake: herring (Gull), common, great black-backed and black-headed gull.</summary>
        public static bool IsGull(BirdSpecies s) => s == BirdSpecies.Gull || s == BirdSpecies.CommonGull || s == BirdSpecies.GreatBlackBackedGull || s == BirdSpecies.BlackHeadedGull
            || s == BirdSpecies.LesserBlackBackedGull || s == BirdSpecies.GlaucousGull;
        public static bool Eagle(BirdSpecies s) => s == BirdSpecies.GoldenEagle || s == BirdSpecies.WhiteTailedEagle;
        /// <summary>Birds of prey: up only with the sun (thermals, hunting by sight).</summary>
        public static bool Raptor(BirdSpecies s) => Eagle(s) || s == BirdSpecies.Kestrel || s == BirdSpecies.Osprey || s == BirdSpecies.Goshawk || s == BirdSpecies.CommonBuzzard || s == BirdSpecies.RoughLeggedBuzzard
            || s == BirdSpecies.Sparrowhawk || s == BirdSpecies.Peregrine || s == BirdSpecies.HenHarrier || s == BirdSpecies.Merlin || s == BirdSpecies.Gyrfalcon || s == BirdSpecies.Hobby;
        /// <summary>Those that stay the winter and hunt in its short day and blue hours too (<see cref="Activity"/>): north of the Arctic Circle the sun is not up at all then.</summary>
        public static bool WinterHunter(BirdSpecies s) => s == BirdSpecies.Goshawk || s == BirdSpecies.Sparrowhawk || s == BirdSpecies.Peregrine || s == BirdSpecies.Merlin || s == BirdSpecies.Gyrfalcon
            || s == BirdSpecies.PygmyOwl || s == BirdSpecies.HawkOwl || s == BirdSpecies.GreatGreyOwl;
        public static bool Duck(BirdSpecies s) => s == BirdSpecies.Merganser || s == BirdSpecies.Goosander || s == BirdSpecies.VelvetScoter || s == BirdSpecies.TuftedDuck || s == BirdSpecies.Wigeon || s == BirdSpecies.Mallard || s == BirdSpecies.Eider || s == BirdSpecies.LongTailedDuck || s == BirdSpecies.Goldeneye
            || s == BirdSpecies.CommonScoter || s == BirdSpecies.Teal || s == BirdSpecies.KingEider;
        /// <summary>Water birds that also sit on lakes and rivers (the others on water keep to the sea).</summary>
        public static bool FreshWater(BirdSpecies s) => s == BirdSpecies.Mallard || s == BirdSpecies.GreylagGoose || s == BirdSpecies.WhooperSwan
            || s == BirdSpecies.Goldeneye || s == BirdSpecies.BlackThroatedDiver || s == BirdSpecies.RedThroatedDiver || s == BirdSpecies.Goosander || s == BirdSpecies.TuftedDuck
            || s == BirdSpecies.Wigeon || s == BirdSpecies.MuteSwan || s == BirdSpecies.CanadaGoose || s == BirdSpecies.BarnacleGoose || s == BirdSpecies.BlackHeadedGull || s == BirdSpecies.CommonGull
            || s == BirdSpecies.Teal || s == BirdSpecies.RedNeckedPhalarope || s == BirdSpecies.GreatCrestedGrebe || s == BirdSpecies.SlavonianGrebe || s == BirdSpecies.Coot || s == BirdSpecies.Moorhen
            || s == BirdSpecies.Merganser || s == BirdSpecies.CommonScoter || s == BirdSpecies.VelvetScoter;   // these on their breeding lakes
        /// <summary>The black-throated diver keeps to lakes here (it is only drawn in the breeding season); the red-throated fishes and winters at sea.</summary>
        public static bool LakeOnly(BirdSpecies s) => s == BirdSpecies.BlackThroatedDiver
            || s == BirdSpecies.RedNeckedPhalarope || s == BirdSpecies.GreatCrestedGrebe || s == BirdSpecies.SlavonianGrebe || s == BirdSpecies.Coot || s == BirdSpecies.Moorhen;
        /// <summary>The terns: they hang over the shallows and drop to the water.</summary>
        public static bool Tern(BirdSpecies s) => s == BirdSpecies.ArcticTern || s == BirdSpecies.CommonTern;
        /// <summary>Birds that climb the trunk: placed on it, breast to the bark, not on the crown.</summary>
        public static bool OnTrunk(BirdSpecies s) => s == BirdSpecies.Treecreeper;
        /// <summary>Flying birds that keep over open water (their loop never crosses land or a bridge).</summary>
        public static bool OverWater(BirdSpecies s) => s == BirdSpecies.ArcticTern || s == BirdSpecies.Puffin || s == BirdSpecies.Gannet || s == BirdSpecies.Guillemot
            || s == BirdSpecies.CommonTern || s == BirdSpecies.Razorbill || s == BirdSpecies.Fulmar;
        /// <summary>Flocks that fly as a loose cloud, each bird on its own path about the middle (the others follow each other round the loop).</summary>
        public static bool Cloud(BirdSpecies s) => s == BirdSpecies.ArcticTern || s == BirdSpecies.Kittiwake || s == BirdSpecies.Starling || s == BirdSpecies.Swift || s == BirdSpecies.Lapwing
            || s == BirdSpecies.Waxwing || s == BirdSpecies.Brambling || s == BirdSpecies.Siskin || s == BirdSpecies.Redpoll || s == BirdSpecies.Jackdaw || s == BirdSpecies.HouseMartin || s == BirdSpecies.Crossbill || s == BirdSpecies.LongTailedSkua || s == BirdSpecies.Redshank
            || s == BirdSpecies.CommonTern || s == BirdSpecies.SandMartin || s == BirdSpecies.Goldfinch || s == BirdSpecies.Linnet || s == BirdSpecies.LongTailedTit;
        /// <summary>Birds that glide between wing beats.</summary>
        public static bool Glides(BirdSpecies s) => IsGull(s) || (Raptor(s) && s != BirdSpecies.Kestrel) || s == BirdSpecies.Gannet || s == BirdSpecies.LongTailedSkua || s == BirdSpecies.HouseMartin || s == BirdSpecies.HoodedCrow || s == BirdSpecies.Raven || s == BirdSpecies.Kittiwake || s == BirdSpecies.Swift || s == BirdSpecies.ArcticSkua || s == BirdSpecies.Fulmar || s == BirdSpecies.SandMartin || Owl(s) && s != BirdSpecies.PygmyOwl && s != BirdSpecies.HawkOwl;
        /// <summary>Birds that only perch in trees here (the others feed on the ground where there is no tree).</summary>
        public static bool TreesOnly(BirdSpecies s) => s == BirdSpecies.Tit || s == BirdSpecies.Waxwing || s == BirdSpecies.BlueTit || s == BirdSpecies.WillowTit
            || s == BirdSpecies.Goldcrest || s == BirdSpecies.WillowWarbler || s == BirdSpecies.PiedFlycatcher
            || s == BirdSpecies.BlackWoodpecker || s == BirdSpecies.SpottedWoodpecker || s == BirdSpecies.Crossbill || s == BirdSpecies.SiberianJay || s == BirdSpecies.HawkOwl || s == BirdSpecies.Nuthatch || s == BirdSpecies.Cuckoo
            || s == BirdSpecies.Treecreeper || s == BirdSpecies.TawnyOwl || s == BirdSpecies.PygmyOwl || s == BirdSpecies.GreatGreyOwl || s == BirdSpecies.UralOwl || s == BirdSpecies.TengmalmsOwl || s == BirdSpecies.LongEaredOwl || s == BirdSpecies.GreatGreyShrike || s == BirdSpecies.CrestedTit || s == BirdSpecies.LongTailedTit || s == BirdSpecies.Blackcap || s == BirdSpecies.SpottedFlycatcher;
        /// <summary>The species of 2026-12-23: they are never placed on a road or a bridge (crows, pigeons, wagtails of before may be).</summary>
        public static bool KeepsOffRoads(BirdSpecies s) => s >= BirdSpecies.Raven;
        /// <summary>The perching birds of 2026-12-23 sit on the outside of the crown, where they are seen (the older ones in it).</summary>
        public static bool OnTheCrown(BirdSpecies s) => s >= BirdSpecies.Raven;
        /// <summary>Birds that only swim or fly here: their models have no legs (seen through the water), the body starts at y 0.</summary>
        public static bool Swimmer(BirdSpecies s) => Duck(BirdNames.SpeciesOf(s)) || s == BirdSpecies.Puffin || s == BirdSpecies.Kittiwake || s == BirdSpecies.BlackThroatedDiver || s == BirdSpecies.GreatNorthernDiverSummer
            || s == BirdSpecies.Guillemot || s == BirdSpecies.BlackGuillemot || s == BirdSpecies.RedThroatedDiver
            || s == BirdSpecies.Razorbill || s == BirdSpecies.RedNeckedPhalarope || s == BirdSpecies.LittleAuk || s == BirdSpecies.Fulmar || s == BirdSpecies.GreatNorthernDiver || s == BirdSpecies.GreatCrestedGrebe || s == BirdSpecies.SlavonianGrebe || s == BirdSpecies.Coot || s == BirdSpecies.Moorhen;
        /// <summary>Birds that both stand and swim: their floating pose has no legs (BirdPose.Afloat).</summary>
        public static bool Wades(BirdSpecies s) => IsGull(s) || s == BirdSpecies.GreylagGoose || s == BirdSpecies.WhooperSwan || s == BirdSpecies.Cormorant || s == BirdSpecies.MuteSwan || s == BirdSpecies.CanadaGoose || s == BirdSpecies.BarnacleGoose || s == BirdSpecies.Shelduck
            || s == BirdSpecies.Shag || s == BirdSpecies.BrentGoose;
        /// <summary>How deep a model sits in the water (× body length, from y 0).</summary>
        public static float Draught(BirdSpecies s) => s == BirdSpecies.BlackThroatedDiver || s == BirdSpecies.RedThroatedDiver || s == BirdSpecies.GreatNorthernDiver ? 0.075f : Swimmer(s) ? 0.055f : 0.17f;
        /// <summary>Waders that stand at the water's edge (placed within a few metres of water).</summary>
        public static bool Shore(BirdSpecies s) => s == BirdSpecies.GreyHeron || s == BirdSpecies.Oystercatcher || s == BirdSpecies.CommonSandpiper || s == BirdSpecies.PurpleSandpiper || s == BirdSpecies.Turnstone
            || s == BirdSpecies.Dipper || s == BirdSpecies.Shelduck || s == BirdSpecies.RingedPlover || s == BirdSpecies.GreyWagtail || s == BirdSpecies.Greenshank;
        /// <summary>Big birds that fly in a V (geese, cranes, swans) when they travel.</summary>
        public static bool Vee(BirdSpecies s) => s == BirdSpecies.GreylagGoose || s == BirdSpecies.Crane || s == BirdSpecies.WhooperSwan || s == BirdSpecies.PinkFootedGoose || s == BirdSpecies.BrentGoose;
        /// <summary>Long-necked birds (the model gets a neck).</summary>
        public static bool LongNeck(BirdSpecies s) => s == BirdSpecies.GreylagGoose || s == BirdSpecies.WhooperSwan || s == BirdSpecies.GreyHeron
            || s == BirdSpecies.Crane || s == BirdSpecies.Cormorant;
        /// <summary>Grouse: ptarmigan, black grouse, capercaillie (ground birds busiest at dawn and dusk; never in a tree here).</summary>
        public static bool Grouse(BirdSpecies s) => s == BirdSpecies.BlackGrouse || s == BirdSpecies.Capercaillie || s == BirdSpecies.Ptarmigan || s == BirdSpecies.PtarmiganWhite
            || s == BirdSpecies.RockPtarmigan || s == BirdSpecies.HazelGrouse;

        /// <summary>What a species lives on, for the reserve factors (<see cref="NatureReserve.Factor"/>): the birds of people stay as they are.</summary>
        public static WildGuild Guild(BirdSpecies s) => s switch   // of the common birds only the sandpiper is planned by itself: the others have their group's factor
        {
            BirdSpecies.HoodedCrow or BirdSpecies.Pigeon or BirdSpecies.Sparrow or BirdSpecies.Magpie or BirdSpecies.Swallow
                or BirdSpecies.Waxwing or BirdSpecies.Swift => WildGuild.Town,
            BirdSpecies.Gull or BirdSpecies.Mallard or BirdSpecies.Eider or BirdSpecies.GreylagGoose or BirdSpecies.WhooperSwan or BirdSpecies.GreyHeron
                or BirdSpecies.Oystercatcher or BirdSpecies.Cormorant or BirdSpecies.Crane or BirdSpecies.LongTailedDuck or BirdSpecies.Goldeneye or BirdSpecies.ArcticTern
                or BirdSpecies.Puffin or BirdSpecies.Kittiwake or BirdSpecies.BlackThroatedDiver or BirdSpecies.PinkFootedGoose or BirdSpecies.CommonSandpiper
                or BirdSpecies.CommonGull or BirdSpecies.GreatBlackBackedGull or BirdSpecies.Dipper => WildGuild.Water,
            BirdSpecies.Tit or BirdSpecies.Chaffinch or BirdSpecies.BlackGrouse or BirdSpecies.Capercaillie or BirdSpecies.Bullfinch or BirdSpecies.Redwing => WildGuild.Forest,
            BirdSpecies.GoldenEagle or BirdSpecies.WhiteTailedEagle or BirdSpecies.Kestrel => WildGuild.Raptor,
            _ when Raptor(s) || Owl(s) => WildGuild.Raptor,
            _ => WildGuild.Open,   // fieldfare, wagtail, ptarmigan, golden plover, raven, snow bunting, starling, lapwing, curlew
        };

        /// <summary>
        /// When a species is in Norway (2026-12-23: by latitude and height, before that one month for the whole country). Days of the
        /// year at 59.5° N at sea level: a summer visitor's first birds and full numbers in spring (S0, S1), the first to leave and the
        /// last gone in autumn (A0, A1); a winter visitor (<see cref="Winter"/>) comes A0–A1 and leaves S0–S1. Spring is SLat days later
        /// per degree north and SUp days per 100 m up, autumn ALat and AUp days earlier.
        /// </summary>
        readonly struct Stay
        {
            public readonly bool Winter;
            public readonly float S0, S1, A0, A1, SLat, SUp, ALat, AUp;
            public Stay(bool winter, (int m, int d) s0, (int m, int d) s1, (int m, int d) a0, (int m, int d) a1, float sLat, float sUp, float aLat, float aUp)
            { Winter = winter; S0 = Doy(s0); S1 = Doy(s1); A0 = Doy(a0); A1 = Doy(a1); SLat = sLat; SUp = sUp; ALat = aLat; AUp = aUp; }
            static int Doy((int m, int d) x) => new DateTime(2026, x.m, x.d).DayOfYear;
        }

        static readonly Dictionary<BirdSpecies, Stay> Stays = new Dictionary<BirdSpecies, Stay>
        {
            // summer visitors: arrival, full numbers, first leave, last gone
            { BirdSpecies.Kestrel, new Stay(false, (4, 5), (4, 28), (9, 5), (10, 10), 2f, 2f, 1.5f, 1.5f) },
            { BirdSpecies.Swallow, new Stay(false, (4, 25), (5, 14), (8, 28), (9, 28), 2f, 1.5f, 1.5f, 1f) },
            { BirdSpecies.Chaffinch, new Stay(false, (3, 20), (4, 10), (9, 20), (10, 20), 2.5f, 2f, 1.5f, 1.5f) },
            { BirdSpecies.Wagtail, new Stay(false, (4, 1), (4, 20), (8, 28), (10, 1), 2.5f, 2f, 1.5f, 1.5f) },
            { BirdSpecies.Fieldfare, new Stay(false, (3, 28), (4, 18), (10, 12), (11, 18), 2.5f, 2f, 2f, 2f) },
            { BirdSpecies.GreylagGoose, new Stay(false, (2, 20), (3, 14), (9, 12), (10, 28), 3f, 2f, 3.5f, 2f) },
            { BirdSpecies.Oystercatcher, new Stay(false, (3, 1), (3, 20), (8, 10), (9, 20), 2.5f, 2f, 0.5f, 0f) },
            { BirdSpecies.Crane, new Stay(false, (4, 3), (4, 20), (8, 28), (10, 1), 2.5f, 1.5f, 2f, 1f) },
            { BirdSpecies.GoldenPlover, new Stay(false, (4, 14), (5, 5), (8, 25), (9, 20), 1.5f, 1.5f, 1f, 1f) },
            { BirdSpecies.ArcticTern, new Stay(false, (5, 1), (5, 14), (7, 28), (8, 25), 1.2f, 1.5f, 0f, 0f) },
            { BirdSpecies.Puffin, new Stay(false, (4, 1), (4, 20), (7, 28), (8, 20), 0.5f, 0f, 0f, 0f) },
            { BirdSpecies.Kittiwake, new Stay(false, (2, 25), (3, 25), (8, 10), (9, 15), -2.5f, 0f, 0f, 0f) },
            { BirdSpecies.Starling, new Stay(false, (3, 8), (3, 30), (9, 25), (10, 31), 3f, 3f, 3f, 3f) },
            { BirdSpecies.Lapwing, new Stay(false, (3, 8), (3, 28), (7, 20), (9, 25), 3f, 3f, 1f, 1f) },
            { BirdSpecies.Curlew, new Stay(false, (4, 1), (4, 18), (7, 10), (9, 5), 2.5f, 2f, 0f, 0f) },
            { BirdSpecies.Redwing, new Stay(false, (4, 1), (4, 20), (9, 22), (11, 1), 2.5f, 2f, 2f, 2f) },
            { BirdSpecies.Swift, new Stay(false, (5, 12), (5, 25), (7, 30), (8, 22), 1.5f, 1f, 0f, 0.5f) },
            { BirdSpecies.BlackThroatedDiver, new Stay(false, (4, 20), (5, 8), (9, 1), (10, 5), 2f, 2.5f, 1f, 1.5f) },
            // the common birds (2026-12-23, evening); tits, goldcrest, wren, finches, yellowhammer, jackdaw and the big gulls stay all year
            { BirdSpecies.WillowWarbler, new Stay(false, (4, 26), (5, 12), (8, 10), (9, 18), 1.6f, 1.5f, 1f, 1f) },
            { BirdSpecies.Brambling, new Stay(false, (4, 12), (4, 30), (9, 25), (10, 31), 2f, 1.5f, 2f, 1.5f) },
            { BirdSpecies.MeadowPipit, new Stay(false, (4, 6), (4, 24), (9, 10), (10, 20), 2.2f, 1.8f, 1.5f, 1f) },
            { BirdSpecies.Robin, new Stay(false, (3, 25), (4, 15), (9, 25), (11, 5), 2.5f, 2f, 2f, 1.5f) },
            { BirdSpecies.Blackbird, new Stay(false, (3, 5), (3, 30), (10, 5), (11, 15), 3f, 2f, 3f, 2f) },
            { BirdSpecies.SongThrush, new Stay(false, (3, 30), (4, 18), (9, 15), (10, 22), 2.5f, 2f, 2f, 2f) },
            { BirdSpecies.Dunnock, new Stay(false, (3, 30), (4, 20), (9, 10), (10, 20), 2.5f, 2f, 1.5f, 1.5f) },
            { BirdSpecies.PiedFlycatcher, new Stay(false, (4, 27), (5, 12), (8, 1), (9, 5), 1.6f, 1.5f, 0.5f, 0.5f) },
            { BirdSpecies.Redstart, new Stay(false, (4, 28), (5, 14), (8, 10), (9, 15), 1.6f, 1.3f, 0.5f, 0.5f) },
            { BirdSpecies.Wheatear, new Stay(false, (4, 10), (5, 2), (8, 20), (9, 25), 2f, 1.3f, 1f, 1f) },
            { BirdSpecies.Bluethroat, new Stay(false, (5, 1), (5, 14), (8, 20), (9, 15), 1.4f, 0.8f, 0.5f, 0.5f) },
            { BirdSpecies.WoodPigeon, new Stay(false, (3, 10), (4, 1), (9, 20), (10, 28), 2.5f, 2f, 2f, 2f) },
            { BirdSpecies.HouseMartin, new Stay(false, (4, 30), (5, 18), (8, 22), (9, 22), 1.8f, 1.2f, 1f, 1f) },
            { BirdSpecies.CommonGull, new Stay(false, (3, 10), (4, 5), (9, 10), (10, 31), 2.5f, 2f, 1.5f, 1f) },
            // the typical birds (2026-12-23, night); woodpeckers, jays, crossbill, nuthatch, hawk owl, goshawk, dipper, black guillemot, mute swan stay
            { BirdSpecies.Gannet, new Stay(false, (2, 15), (3, 25), (10, 5), (11, 30), 0.5f, 0f, 0f, 0f) },
            { BirdSpecies.Shelduck, new Stay(false, (2, 22), (3, 20), (7, 15), (9, 1), 2.5f, 2f, 0f, 0f) },
            { BirdSpecies.CanadaGoose, new Stay(false, (3, 1), (3, 25), (10, 15), (11, 30), 2.5f, 2f, 2f, 2f) },
            { BirdSpecies.Osprey, new Stay(false, (4, 5), (4, 25), (8, 20), (9, 20), 2f, 1.5f, 1f, 1f) },
            { BirdSpecies.RedThroatedDiver, new Stay(false, (4, 15), (5, 8), (8, 20), (9, 25), 1.8f, 2f, 0.5f, 1f) },
            { BirdSpecies.TuftedDuck, new Stay(false, (4, 1), (4, 25), (10, 1), (11, 10), 2f, 2f, 1f, 1f) },
            { BirdSpecies.Wigeon, new Stay(false, (4, 5), (4, 28), (9, 25), (11, 10), 2f, 2f, 1f, 1f) },
            { BirdSpecies.BlackHeadedGull, new Stay(false, (3, 5), (3, 28), (7, 25), (10, 15), 2.5f, 2f, 0f, 1f) },
            { BirdSpecies.RingOuzel, new Stay(false, (4, 1), (4, 18), (9, 5), (10, 10), 1.8f, 1.2f, 1f, 1f) },
            { BirdSpecies.RoughLeggedBuzzard, new Stay(false, (4, 3), (4, 22), (9, 1), (10, 15), 1.5f, 0.8f, 0.5f, 0.5f) },
            { BirdSpecies.CommonBuzzard, new Stay(false, (3, 15), (4, 8), (9, 15), (10, 31), 2f, 1.5f, 1f, 1f) },
            { BirdSpecies.LongTailedSkua, new Stay(false, (5, 8), (5, 22), (8, 1), (8, 28), 0.8f, 0.5f, 0f, 0f) },
            { BirdSpecies.Dotterel, new Stay(false, (5, 5), (5, 20), (8, 5), (9, 5), 1f, 0.7f, 0f, 0f) },
            { BirdSpecies.Cuckoo, new Stay(false, (5, 1), (5, 14), (7, 1), (8, 10), 1.4f, 1f, 0f, 0f) },
            { BirdSpecies.Redshank, new Stay(false, (4, 1), (4, 20), (7, 15), (9, 10), 2f, 1.5f, 0f, 0f) },
            { BirdSpecies.Turnstone, new Stay(false, (4, 25), (5, 10), (8, 1), (9, 20), 1f, 0f, 0f, 0f) },
            { BirdSpecies.PurpleSandpiper, new Stay(true, (4, 20), (5, 15), (9, 25), (10, 25), 0.5f, 0f, 1f, 0f) },
            // 51 more (2026-12-23, late): the auks, shag, scoter, fulmar, dove, rook, grouse, hawk and falcon, tawny owl, shrike, tits, treecreeper, woodpecker, nutcracker, tree sparrow and goldfinch stay
            { BirdSpecies.Teal, new Stay(false, (3, 25), (4, 20), (9, 20), (11, 5), 2f, 2f, 1f, 1f) },
            { BirdSpecies.CommonTern, new Stay(false, (4, 25), (5, 8), (8, 1), (9, 5), 1.5f, 1.5f, 0f, 0f) },
            { BirdSpecies.LesserBlackBackedGull, new Stay(false, (3, 15), (4, 10), (8, 10), (9, 25), 2.5f, 0f, 0.5f, 0f) },
            { BirdSpecies.LaplandBunting, new Stay(false, (4, 28), (5, 15), (8, 15), (9, 15), 1.2f, 0.8f, 1f, 0.5f) },
            { BirdSpecies.RedNeckedPhalarope, new Stay(false, (5, 16), (5, 28), (7, 20), (8, 18), 0.8f, 0.5f, 0f, 0f) },
            { BirdSpecies.Skylark, new Stay(false, (3, 5), (3, 30), (9, 10), (10, 15), 3f, 3f, 2f, 1f) },
            { BirdSpecies.ArcticSkua, new Stay(false, (4, 28), (5, 14), (8, 1), (9, 5), 1f, 0f, 0f, 0f) },
            { BirdSpecies.RingedPlover, new Stay(false, (3, 15), (4, 8), (8, 15), (9, 28), 2.5f, 2f, 0.5f, 1f) },
            { BirdSpecies.RockPipit, new Stay(false, (3, 1), (3, 25), (9, 25), (11, 5), 2f, 0f, 1.5f, 0f) },
            { BirdSpecies.GreatCrestedGrebe, new Stay(false, (3, 20), (4, 15), (9, 15), (11, 5), 2f, 2f, 1f, 1f) },
            { BirdSpecies.SlavonianGrebe, new Stay(false, (4, 5), (4, 22), (8, 25), (10, 1), 1.5f, 2f, 0.5f, 1f) },
            { BirdSpecies.Coot, new Stay(false, (3, 10), (4, 1), (10, 10), (11, 25), 2f, 2f, 1f, 1f) },
            { BirdSpecies.Moorhen, new Stay(false, (3, 20), (4, 12), (9, 20), (11, 5), 2f, 2f, 1f, 1f) },
            { BirdSpecies.GreyWagtail, new Stay(false, (3, 20), (4, 10), (9, 10), (10, 20), 2f, 2f, 1f, 1f) },
            { BirdSpecies.Greenshank, new Stay(false, (4, 20), (5, 8), (7, 25), (9, 10), 1.5f, 1f, 0f, 0f) },
            { BirdSpecies.Whimbrel, new Stay(false, (4, 28), (5, 14), (7, 25), (9, 1), 1.2f, 1f, 0f, 0f) },
            { BirdSpecies.Snipe, new Stay(false, (4, 1), (4, 25), (9, 1), (10, 25), 2f, 1.5f, 1f, 1f) },
            { BirdSpecies.SandMartin, new Stay(false, (5, 1), (5, 18), (8, 10), (9, 8), 1.6f, 1f, 0f, 0.5f) },
            { BirdSpecies.HenHarrier, new Stay(false, (4, 5), (4, 28), (9, 10), (11, 5), 1.5f, 1f, 0.5f, 0.5f) },
            { BirdSpecies.Hobby, new Stay(false, (5, 5), (5, 20), (8, 25), (9, 25), 1.5f, 1f, 1f, 1f) },
            { BirdSpecies.LongEaredOwl, new Stay(false, (4, 1), (4, 28), (9, 10), (10, 28), 1.5f, 1f, 0.5f, 0.5f) },
            { BirdSpecies.ShortEaredOwl, new Stay(false, (4, 1), (4, 25), (9, 1), (10, 20), 1.5f, 1f, 0.5f, 0.5f) },
            { BirdSpecies.Woodcock, new Stay(false, (3, 20), (4, 12), (9, 25), (11, 5), 2.5f, 2f, 1.5f, 1.5f) },
            { BirdSpecies.ReedBunting, new Stay(false, (3, 28), (4, 18), (9, 10), (10, 15), 2.2f, 1.5f, 1f, 1f) },
            { BirdSpecies.Linnet, new Stay(false, (3, 25), (4, 18), (9, 20), (10, 25), 2f, 2f, 1f, 1f) },
            { BirdSpecies.Whinchat, new Stay(false, (4, 30), (5, 14), (8, 12), (9, 15), 1.5f, 1.2f, 0.5f, 0.5f) },
            { BirdSpecies.YellowWagtail, new Stay(false, (4, 28), (5, 12), (8, 10), (9, 12), 1.5f, 1f, 0.5f, 0.5f) },
            { BirdSpecies.Blackcap, new Stay(false, (4, 22), (5, 8), (8, 25), (10, 20), 1.6f, 1.5f, 1f, 1f) },
            { BirdSpecies.SpottedFlycatcher, new Stay(false, (5, 8), (5, 20), (8, 12), (9, 10), 1.5f, 1.2f, 0.5f, 0.5f) },
            { BirdSpecies.LittleAuk, new Stay(true, (2, 10), (3, 15), (10, 25), (11, 25), 0.5f, 0f, 1f, 0f) },
            { BirdSpecies.GlaucousGull, new Stay(true, (3, 20), (4, 30), (10, 25), (11, 25), 0.5f, 0f, 1f, 0f) },
            { BirdSpecies.KingEider, new Stay(true, (3, 15), (4, 25), (10, 25), (11, 25), 0.5f, 0f, 1f, 0f) },
            { BirdSpecies.GreatNorthernDiver, new Stay(true, (4, 10), (5, 15), (10, 1), (11, 1), 0.5f, 0f, 0.5f, 0f) },
            { BirdSpecies.CommonSandpiper, new Stay(false, (4, 28), (5, 12), (7, 20), (8, 28), 1.6f, 1.5f, 0f, 0.5f) },
            // the snow bunting on the fell (its passage through the lowland: SnowBuntingPassage)
            { BirdSpecies.SnowBunting, new Stay(false, (4, 5), (4, 28), (8, 25), (9, 25), 1.5f, 1f, 1f, 0.5f) },
            // winter visitors: last leave in spring, come in autumn. The waxwings come from the north-east and eat their way south
            // through the rowans: the north has them first; they thin out everywhere from New Year to March (2026-12-25: records in Tromsø until then).
            { BirdSpecies.Waxwing, new Stay(true, (1, 1), (3, 31), (10, 15), (11, 5), -1f, -1f, 2f, 1f) },
            { BirdSpecies.LongTailedDuck, new Stay(true, (4, 10), (5, 10), (10, 10), (11, 5), 1f, 0f, 1.5f, 0f) },
        };

        /// <summary><see cref="Stays"/> by species (A1 0: about all year).</summary>
        static readonly Stay[] StayOf = Table();
        static Stay[] Table() { var t = new Stay[SpeciesCount]; foreach (var kv in Stays) t[(int)kv.Key] = kv.Value; return t; }

        /// <summary>North of 59.5° (degrees) and up (100 m): what the seasons shift by. The outer west coast to Stad has its spring a week early.</summary>
        static void Shift(in BirdSite s, out float north, out float up, out float mild)
        {
            north = math.clamp((float)s.Lat - 59.5f, -1.5f, 11.5f);
            up = math.clamp(s.GroundM / 100f, 0f, 14f);
            mild = s.Lon > 0 && s.Lon < 6.5 && s.Lat < 62.5 && s.GroundM < 300f ? 7f : 0f;
        }

        static float Ramp(float day, float from, float to) => math.saturate((day - from) / math.max(1f, to - from));

        /// <summary>The ramps of a species' arrival and departure at a place (0..1; residents 1). With those that stay the winter: <see cref="Season"/>.</summary>
        static float Travels(BirdSpecies sp, in BirdSite s, DateTime local)
        {
            if (sp == BirdSpecies.Ptarmigan) return PtarmiganWhiteSeason(s, local) ? 0f : 1f;
            if (sp == BirdSpecies.PtarmiganWhite) return PtarmiganWhiteSeason(s, local) ? 1f : 0f;
            if (sp == BirdSpecies.SnowBunting && HabitatOf(s) != BirdHabitat.Mountain)
                return math.max(SnowBuntingPassage(s, local), Jaeren(s) && Winter(s, local) ? 0.2f : 0f);   // a few winter in the south-west
            var y = StayOf[(int)sp];
            if (y.A1 <= 0f) return 1f;
            Shift(s, out float north, out float up, out float mild);
            float day = local.DayOfYear, spring = north * y.SLat + up * y.SUp - (y.Winter ? 0f : mild), autumn = north * y.ALat + up * y.AUp;
            float inS = Ramp(day, y.S0 + spring, y.S1 + spring), outA = Ramp(day, y.A0 - autumn, y.A1 - autumn);
            if (!y.Winter) return math.max(math.min(inS, 1f - outA), sp == BirdSpecies.Starling && Jaeren(s) ? 0.3f : sp == BirdSpecies.LongEaredOwl && s.SeaM <= 3000f && s.Lat < 60.5 ? 0.1f : 0f);   // some starlings stay the winter on Jæren, single long-eared owls along the snowless coast
            return day < 182f ? 1f - inS : math.min(outA, 1f - Ramp(day - 365f, y.S0 + spring, y.S1 + spring));
        }

        /// <summary>
        /// Birds on the move through a place: from the first arrival to <paramref name="after"/> days past full numbers in spring, and
        /// while they leave in autumn. Geese and cranes then fly over in a V.
        /// </summary>
        public static bool Passage(BirdSpecies sp, in BirdSite s, DateTime local, float after, out bool autumnal)
        {
            autumnal = false;
            var y = StayOf[(int)sp];
            if (y.A1 <= 0f) return false;
            Shift(s, out float north, out float up, out float mild);
            float day = local.DayOfYear, spring = north * y.SLat + up * y.SUp - mild, autumn = north * y.ALat + up * y.AUp;
            autumnal = day >= y.A0 - autumn && day < y.A1 - autumn;
            return autumnal || (day >= y.S0 + spring && day < y.S1 + spring + after);
        }

        static bool Migrating(BirdSpecies sp, in BirdSite s, DateTime local) => sp switch
        {
            BirdSpecies.GreylagGoose => Passage(sp, s, local, 28f, out _),
            BirdSpecies.Crane => Passage(sp, s, local, 10f, out _),
            _ => false,
        };

        /// <summary>
        /// The willow ptarmigan is white in winter: from late October to the start of May at 61° N on the fell at 1000 m; a few days
        /// earlier in autumn and later in spring further north or up.
        /// </summary>
        public static bool PtarmiganWhiteSeason(in BirdSite s, DateTime local)
        {
            float d = 1.2f * ((float)s.Lat - 61f) + (s.GroundM - 1000f) / 100f, day = local.DayOfYear;
            return day < 122f + d || day >= 302f - d;   // 2 May, 29 October
        }

        /// <summary>
        /// Flocks of snow buntings on the lowland's fields and shores: on the way north from mid March (Jæren) to mid May (Varanger),
        /// and south from late September in the north to the end of November in the south (0..1).
        /// </summary>
        public static float SnowBuntingPassage(in BirdSite s, DateTime local)
        {
            Shift(s, out float north, out _, out _);
            float day = local.DayOfYear, a = 2.8f * north, b = 1.5f * north;
            float spring = math.min(Ramp(day, 66f + a, 78f + a), 1f - Ramp(day, 92f + a, 110f + a));    // 7–19 March … 2–20 April at 59.5° N
            float autumn = math.min(Ramp(day, 278f - b, 292f - b), 1f - Ramp(day, 318f - b, 338f - b));   // 5–19 October … 14 November–4 December
            return math.max(spring, autumn);
        }

        // Bird cliffs known for puffins and for kittiwakes, and the towns where kittiwakes nest on the houses (positions from general
        // knowledge, good to a kilometre or two: the birds are on the sea round them).
        static readonly (double lat, double lon)[] PuffinCliffs =
        {
            (62.41, 5.59), /* Runde */ (65.20, 10.99), /* Sklinna */ (66.37, 12.36), /* Lovund */ (67.44, 11.90), /* Røst */ (67.63, 12.60), /* Værøy */
            (69.07, 15.17), /* Anda */ (69.28, 15.88), /* Bleiksøya */ (70.25, 20.20), /* Nord-Fugløya */ (71.11, 24.73), /* Hjelmsøya */ (71.14, 25.34), /* Gjesværstappan */
            (70.39, 31.15), /* Hornøya, Vardø */
        };
        static readonly (double lat, double lon)[] KittiwakeCliffs =
        {
            (62.41, 5.59), /* Runde */ (62.47, 6.15), /* Ålesund */ (64.86, 11.24), /* Rørvik */ (67.28, 14.38), /* Bodø */ (67.48, 12.05), /* Røst */ (67.63, 12.60), /* Værøy */
            (69.32, 16.12), /* Andenes */ (69.65, 18.96), /* Tromsø */ (70.66, 23.68), /* Hammerfest */ (71.11, 24.73), /* Hjelmsøya */ (71.14, 25.34), /* Gjesværstappan */
            (70.86, 29.10), /* Berlevåg */ (70.63, 29.72), /* Båtsfjord */ (70.39, 31.15), /* Hornøya, Vardø */ (70.07, 30.13), /* Ekkerøy */
        };

        /// <summary>1 within 5 km of the nearest of <paramref name="places"/>, 0 beyond <paramref name="reachKm"/>.</summary>
        static float NearOne(in BirdSite s, (double lat, double lon)[] places, float reachKm)
        {
            double best = double.MaxValue, c = math.cos(math.radians(s.Lat));
            foreach (var (lat, lon) in places) { double y = (s.Lat - lat) * 111.2, x = (s.Lon - lon) * 111.2 * c; best = math.min(best, x * x + y * y); }
            return 1f - Ramp((float)math.sqrt(best), 5f, reachKm);
        }

        /// <summary>The flat farmland of Jæren, the country's best for waders and starlings, mild all winter.</summary>
        static bool Jaeren(in BirdSite s) => s.Lat > 58.35 && s.Lat < 59.0 && s.Lon > 5.4 && s.Lon < 6.1 && s.GroundM < 200f;

        /// <summary>
        /// The model a bird is drawn with: the hens in a flock (<see cref="Female"/>) are brown, and in late summer the drakes moult into the hens' brown
        /// (<see cref="Eclipse"/>), so all are brown then; the grouse's and the diver's dress of the season.
        /// </summary>
        public static BirdSpecies ModelOf(BirdSpecies sp, int member, ulong seed, DateTime local)
        {
            if (sp == BirdSpecies.RockPtarmigan) return local.DayOfYear < 135 || local.DayOfYear >= 290 ? BirdSpecies.PtarmiganWhite : sp;   // white as the willow ptarmigan in winter, a little longer
            if (sp == BirdSpecies.RedThroatedDiver && (local.Month >= 10 || local.Month <= 3)) return BirdSpecies.GreatNorthernDiver;   // grey and white in winter too, drawn at its own size (BirdLayer)
            if (sp == BirdSpecies.GreatNorthernDiver) return local.Month >= 4 && local.Month <= 9 ? BirdSpecies.GreatNorthernDiverSummer : sp;   // in its summer dress before it leaves in May
            return Eclipse(sp, local) || Female(sp, member, seed, local) ? BirdNames.HenOf(sp) : sp;
        }

        /// <summary>The drakes in their late-summer dress, brown as the hens: mallards until late September, eiders until mid October, the others until they are bright again. The scoters stay black.</summary>
        static bool Eclipse(BirdSpecies sp, DateTime local) => local.Month >= 7 && local.DayOfYear < (sp switch
        {
            BirdSpecies.Mallard => 265, BirdSpecies.Eider => 288, BirdSpecies.Teal or BirdSpecies.Wigeon or BirdSpecies.TuftedDuck => 285, BirdSpecies.Goldeneye or BirdSpecies.Merganser or BirdSpecies.Goosander => 300, _ => 0,
        });

        /// <summary>
        /// Whether a group's bird is a female (or, from July, a young bird that looks like one), where the sexes can be told apart: from the group's seed, so a friends room
        /// sees the same. In pairs, one of each, until June; ducks pair in winter already. The migrant songbirds' males come first in April.
        /// </summary>
        public static bool Female(BirdSpecies sp, int member, ulong seed, DateTime local)
        {
            if (BirdNames.HenOf(sp) == sp) return false;
            float share = HenShare(sp, local);
            if (share == 0.5f) return ((member + (int)(seed & 1)) & 1) == 1;   // one of each, pair by pair
            return math.frac(Unit(Hash(seed, 0xF)) + member * 0.618034f) < share;   // spread through the flock
        }

        /// <summary>The share of females and brown young birds in a species' groups (from general knowledge of the flocks seen in Norway).</summary>
        public static float HenShare(BirdSpecies sp, DateTime local)
        {
            int m = local.Month;
            bool winter = m >= 10 || m <= 3;
            switch (sp)
            {
                case BirdSpecies.Mallard: case BirdSpecies.Eider: return 0.5f;
                case BirdSpecies.Goldeneye: return winter ? 0.6f : 0.5f;   // "brownheads": hens and the young of the year
                case BirdSpecies.Goosander: case BirdSpecies.Merganser: return m >= 10 ? 0.6f : 0.5f;
                case BirdSpecies.CommonScoter: case BirdSpecies.VelvetScoter: return winter ? 0.4f : 0.5f;   // more drakes winter in the north
                case BirdSpecies.Blackbird: return winter ? 0.35f : 0.5f;   // so do the cocks of the blackbird
                case BirdSpecies.Crossbill: case BirdSpecies.Siskin: case BirdSpecies.Redpoll: return m >= 4 && m <= 6 ? 0.5f : 0.6f;
            }
            if (Duck(sp)) return 0.5f;
            if (m >= 7 && m <= 9) return 0.65f;   // the young of the summer
            return m == 4 && StayOf[(int)sp].A1 > 0f ? 0.3f : 0.5f;   // the males arrive first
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

        /// <summary>
        /// The winter rules (fewer residents in the woods, inland gulls gone, bigger crow flocks): 1 November – 31 March in the south's
        /// lowland; longer north of 62° and above 300 m, at most 10 October – 30 April.
        /// </summary>
        public static bool Winter(in BirdSite s, DateTime local)
        {
            float more = math.saturate(((float)s.Lat - 62f) / 8f + math.max(0f, s.GroundM - 300f) / 900f), day = local.DayOfYear;
            return day <= 90f + 30f * more || day >= 305f - 22f * more;
        }

        // Who shares whose groups: the common birds of 2026-12-23 (evening) under the older species they live beside.
        static readonly (BirdSpecies host, BirdSpecies[] kin)[] Kinship =
        {
            (BirdSpecies.HoodedCrow, new[] { BirdSpecies.Jackdaw, BirdSpecies.Jay, BirdSpecies.SiberianJay, BirdSpecies.BlackWoodpecker, BirdSpecies.HawkOwl, BirdSpecies.Cuckoo, BirdSpecies.Osprey, BirdSpecies.Rook, BirdSpecies.Nutcracker, BirdSpecies.TawnyOwl, BirdSpecies.GreenWoodpecker, BirdSpecies.GreatGreyShrike, BirdSpecies.WoodPigeon }),
            (BirdSpecies.Pigeon, new[] { BirdSpecies.WoodPigeon, BirdSpecies.CollaredDove }),
            (BirdSpecies.Sparrow, new[] { BirdSpecies.Yellowhammer, BirdSpecies.Greenfinch, BirdSpecies.TreeSparrow, BirdSpecies.Goldfinch }),
            (BirdSpecies.Tit, new[] { BirdSpecies.BlueTit, BirdSpecies.WillowTit, BirdSpecies.Goldcrest, BirdSpecies.Greenfinch, BirdSpecies.Siskin, BirdSpecies.Redpoll, BirdSpecies.Blackbird, BirdSpecies.Wren,
                BirdSpecies.SpottedWoodpecker, BirdSpecies.Crossbill, BirdSpecies.Nuthatch, BirdSpecies.Treecreeper, BirdSpecies.CrestedTit, BirdSpecies.LongTailedTit, BirdSpecies.Robin }),
            (BirdSpecies.Gull, new[] { BirdSpecies.CommonGull, BirdSpecies.GreatBlackBackedGull, BirdSpecies.BlackHeadedGull, BirdSpecies.Gannet, BirdSpecies.PurpleSandpiper, BirdSpecies.BarnacleGoose, BirdSpecies.LesserBlackBackedGull, BirdSpecies.Dunlin, BirdSpecies.GlaucousGull, BirdSpecies.Fulmar, BirdSpecies.RockPipit, BirdSpecies.Turnstone, BirdSpecies.Redshank }),
            (BirdSpecies.Kittiwake, new[] { BirdSpecies.Gannet, BirdSpecies.Fulmar }),
            (BirdSpecies.Eider, new[] { BirdSpecies.Merganser, BirdSpecies.VelvetScoter, BirdSpecies.Guillemot, BirdSpecies.BlackGuillemot, BirdSpecies.Razorbill, BirdSpecies.CommonScoter, BirdSpecies.LittleAuk, BirdSpecies.KingEider, BirdSpecies.GreatNorthernDiver, BirdSpecies.RedThroatedDiver }),
            (BirdSpecies.Mallard, new[] { BirdSpecies.TuftedDuck, BirdSpecies.Wigeon, BirdSpecies.Goosander, BirdSpecies.MuteSwan, BirdSpecies.Teal, BirdSpecies.RedNeckedPhalarope, BirdSpecies.GreatCrestedGrebe, BirdSpecies.SlavonianGrebe, BirdSpecies.Coot, BirdSpecies.Moorhen,
                BirdSpecies.CommonScoter, BirdSpecies.VelvetScoter, BirdSpecies.Merganser }),
            (BirdSpecies.WhooperSwan, new[] { BirdSpecies.MuteSwan }),
            (BirdSpecies.GreylagGoose, new[] { BirdSpecies.CanadaGoose, BirdSpecies.BarnacleGoose, BirdSpecies.BrentGoose }),
            (BirdSpecies.Oystercatcher, new[] { BirdSpecies.Redshank, BirdSpecies.Turnstone, BirdSpecies.Shelduck, BirdSpecies.RingedPlover }),
            (BirdSpecies.BlackThroatedDiver, new[] { BirdSpecies.RedThroatedDiver }),
            (BirdSpecies.GoldenPlover, new[] { BirdSpecies.Dotterel, BirdSpecies.LongTailedSkua, BirdSpecies.Dunlin }),
            (BirdSpecies.Kestrel, new[] { BirdSpecies.RoughLeggedBuzzard, BirdSpecies.CommonBuzzard, BirdSpecies.ShortEaredOwl }),
            (BirdSpecies.Raven, new[] { BirdSpecies.Goshawk, BirdSpecies.Sparrowhawk, BirdSpecies.Peregrine }),
            (BirdSpecies.Chaffinch, new[] { BirdSpecies.WillowWarbler, BirdSpecies.Brambling, BirdSpecies.Robin, BirdSpecies.Siskin, BirdSpecies.Redpoll, BirdSpecies.Dunnock, BirdSpecies.Wren,
                BirdSpecies.PiedFlycatcher, BirdSpecies.Redstart, BirdSpecies.Bluethroat, BirdSpecies.Greenfinch, BirdSpecies.Yellowhammer, BirdSpecies.Linnet, BirdSpecies.Blackcap, BirdSpecies.SpottedFlycatcher }),
            (BirdSpecies.Fieldfare, new[] { BirdSpecies.Blackbird, BirdSpecies.SongThrush, BirdSpecies.WoodPigeon, BirdSpecies.MeadowPipit, BirdSpecies.Wheatear, BirdSpecies.Bluethroat, BirdSpecies.Brambling, BirdSpecies.RingOuzel, BirdSpecies.Skylark, BirdSpecies.Whinchat }),
            (BirdSpecies.Redwing, new[] { BirdSpecies.SongThrush, BirdSpecies.Blackbird, BirdSpecies.ReedBunting, BirdSpecies.Snipe, BirdSpecies.Whinchat, BirdSpecies.YellowWagtail, BirdSpecies.Woodcock }),
            (BirdSpecies.Wagtail, new[] { BirdSpecies.MeadowPipit, BirdSpecies.Wheatear, BirdSpecies.Skylark, BirdSpecies.RockPipit, BirdSpecies.YellowWagtail }),
            (BirdSpecies.Swallow, new[] { BirdSpecies.HouseMartin, BirdSpecies.SandMartin }),
            (BirdSpecies.Dipper, new[] { BirdSpecies.GreyWagtail }), (BirdSpecies.CommonSandpiper, new[] { BirdSpecies.Greenshank }), (BirdSpecies.Curlew, new[] { BirdSpecies.Whimbrel }),
            (BirdSpecies.Cormorant, new[] { BirdSpecies.Shag }),
            (BirdSpecies.ArcticTern, new[] { BirdSpecies.CommonTern, BirdSpecies.ArcticSkua }),
            (BirdSpecies.PtarmiganWhite, new[] { BirdSpecies.RockPtarmigan }),
            (BirdSpecies.BlackGrouse, new[] { BirdSpecies.HazelGrouse, BirdSpecies.Woodcock }),
            (BirdSpecies.Capercaillie, new[] { BirdSpecies.HazelGrouse }),
            (BirdSpecies.Magpie, new[] { BirdSpecies.CollaredDove, BirdSpecies.Sparrowhawk }),
            (BirdSpecies.Ptarmigan, new[] { BirdSpecies.MeadowPipit, BirdSpecies.RockPtarmigan, BirdSpecies.LaplandBunting }),
        };
        static readonly BirdSpecies[][] KinOf = KinTable();
        static BirdSpecies[][] KinTable() { var t = new BirdSpecies[SpeciesCount][]; foreach (var (host, kin) in Kinship) t[(int)host] = kin; return t; }

        /// <summary>How far a place is from the southern lowland's bird life toward the birch belt and the north (0..1): chaffinches give way to bramblings and redpolls.</summary>
        static float Boreal(in BirdSite s) => math.saturate(math.max(((float)s.Lat - 62.5f) / 5f, (s.GroundM - (s.TreeLineM - 450f)) / 350f));
        /// <summary>1 south of <paramref name="full"/> degrees north, 0 from <paramref name="none"/>.</summary>
        static float South(in BirdSite s, float full, float none) => 1f - Ramp((float)s.Lat, full, none);

        /// <summary>
        /// The share of a host's groups that are a common bird of 2026-12-23 (evening) at a place and date (0..1): the total stays the host's. By habitat, by
        /// how far north and up, and by the bird's own season; before it comes and after it has left the group is the host's.
        /// </summary>
        static float Share(BirdSpecies bird, BirdSpecies host, in BirdSite s, BirdHabitat h, bool winter, DateTime local)
        {
            float here = Season(bird, s, local);
            bool forest = h == BirdHabitat.Forest, town = h == BirdHabitat.Town, city = h == BirdHabitat.City, farm = h == BirdHabitat.Farm, open = h == BirdHabitat.Open, fell = h == BirdHabitat.Mountain;
            bool coast = s.SeaM <= 1500f;
            float b = Boreal(s);
            switch (bird)
            {
                case BirdSpecies.Jackdaw:   // lowland towns, farms and church towers to Trøndelag
                    return s.GroundM > 400f ? 0f : South(s, 63.5f, 65f) * (farm || town ? 0.15f : city ? 0.12f : 0f);
                case BirdSpecies.WoodPigeon:
                    if (host == BirdSpecies.HoodedCrow) return winter && (farm || town || forest) ? 0.06f * Mild(s) * South(s, 63.5f, 65f) : 0f;   // a few stay the winter
                    return here * math.max(South(s, 64.5f, 67f) * (1f - 0.8f * b), Taiga(s) ? 0.2f : 0f) * (host == BirdSpecies.Pigeon ? 0.12f : farm || forest ? 0.15f : town ? 0.1f : 0f);
                case BirdSpecies.Yellowhammer:   // farmland's hedges and edges, all year
                    return s.GroundM > 700f || !farm ? 0f : South(s, 64.5f, 68.5f) * (host == BirdSpecies.Sparrow ? 0.12f : 0.08f);
                case BirdSpecies.Greenfinch:
                    return South(s, 68f, 73f) * (town || city ? 0.08f : farm ? 0.06f : 0f);
                case BirdSpecies.BlueTit:   // gardens and broadleaf woods of the south, thinning out along the coast to Tromsø
                    return s.GroundM > 700f || InnerNorth(s) ? 0f : South(s, 63.5f, 71f) * (town || city ? 0.32f : farm ? 0.25f : forest ? 0.1f : 0.15f);
                case BirdSpecies.WillowTit:   // the woods' tit, all there is of tits in the far north's inland
                    return forest || open ? math.lerp(0.35f, 0.7f, b) : town || farm ? math.lerp(0.04f, 0.3f, b) : 0f;
                case BirdSpecies.Goldcrest:   // spruce and pine
                    return forest && s.Forest >= 0.5f ? 0.22f * South(s, 66f, 71f) * (1f - (s.SeaM < FarSea ? 0.6f : 1f) * b) : 0f;
                case BirdSpecies.Siskin:
                    if (host == BirdSpecies.Tit) return winter ? South(s, 62f, 64.5f) * (forest || farm ? 0.04f : town ? 0.015f : 0f) : 0f;
                    return forest ? 0.07f * (1f - 0.7f * b) : town ? 0.04f * (1f - b) : 0f;
                case BirdSpecies.Redpoll:   // the birch belt and the north; winter flocks everywhere
                    if (host == BirdSpecies.Tit) return winter ? (forest || open ? 0.06f : farm ? 0.03f : town ? 0.015f : 0f) : 0f;
                    return forest || open ? math.lerp(0.02f, 0.13f, b) : town ? 0.1f * b : 0f;
                case BirdSpecies.Blackbird:   // gardens and woods; a part stays the winter in the south's coastal towns
                    if (host == BirdSpecies.Tit) return (1f - here) * (town || city ? 0.05f : 0f) * (s.SeaM < FarSea || s.Lat < 60.6 ? 1f : 0.3f) * South(s, 65f, 71f);
                    return here * South(s, 65f, 70.5f) * (1f - 0.7f * b) * (town ? 0.4f : forest ? 0.25f : farm ? 0.12f : 0f);
                case BirdSpecies.SongThrush:
                    return here * South(s, 67f, 72f) * (host == BirdSpecies.Redwing ? (forest ? 0.35f : town || farm ? 0.2f : 0f) : forest ? 0.12f : 0f);
                case BirdSpecies.Wren:   // the coast's woods and gardens keep it in winter
                    if (host == BirdSpecies.Tit) return winter && s.SeaM <= 1500f && s.Lat < 64 && !city ? 0.03f : 0f;
                    return winter ? 0f : South(s, 65f, 68.5f) * (forest ? 0.04f : town ? 0.02f : 0f);
                case BirdSpecies.WillowWarbler:   // the commonest of all in the birch
                    return here * (forest ? math.lerp(0.26f, 0.34f, b) : open ? 0.45f : town ? 0.18f : farm ? 0.25f : 0f);
                case BirdSpecies.Brambling:   // the chaffinch of the birch belt and the north; flocks on the lowland's fields in autumn
                    if (host == BirdSpecies.Fieldfare) return farm && b < 0.5f && Leaving(s, local) ? 0.15f : 0f;
                    if (winter && Season(host, s, local) <= 0.15f) return town || farm ? 0.3f : 0f;   // with the chaffinches that stay
                {
                    float far = InnerNorth(s) || Varanger(s) ? math.saturate(((float)s.Lat - 68f) / 1.3f) : 0f;   // inner Finnmark has hardly a chaffinch
                    return here * (forest ? (0.22f + 0.13f * far) * b : open ? 0.25f * b : town ? 0.2f * b + 0.3f * far : farm ? 0.1f * b + 0.4f * far : 0f);
                }
                case BirdSpecies.Robin:
                    if (host == BirdSpecies.Tit) return winter && (town || forest) ? 0.03f * Mild(s) * South(s, 64f, 67f) : 0f;   // some stay the winter in the coast's gardens
                    return here * South(s, 66f, 69f) * (forest ? 0.09f : town ? 0.14f : farm ? 0.06f : 0f) * (1f - 0.5f * b);
                case BirdSpecies.Dunnock:
                    return here * (forest ? 0.04f : open ? 0.06f : 0f);
                case BirdSpecies.PiedFlycatcher:
                    return here * South(s, 67f, 70f) * (forest ? 0.05f : town ? 0.07f : 0f);
                case BirdSpecies.Redstart:
                    return here * (forest ? 0.04f : open ? 0.04f : 0f);
                case BirdSpecies.Bluethroat:   // willow and birch bogs at the tree line and in the north
                {
                    float belt = math.max(math.saturate(((float)s.Lat - 67f) / 2f), math.saturate((s.GroundM - (s.TreeLineM - 250f)) / 100f));
                    if (s.GroundM > s.TreeLineM + 150f) return 0f;
                    return here * belt * (host == BirdSpecies.Fieldfare ? (open ? 0.15f : fell ? 0.1f : 0f) : forest || open ? 0.05f : 0f);
                }
                case BirdSpecies.MeadowPipit:   // heath, bog and coastal meadow: the fell's commonest bird
                    if (host == BirdSpecies.Ptarmigan) return here * (fell ? 0.35f : 0f);
                    if (host == BirdSpecies.Wagtail) return here * (farm && s.SeaM <= 3000f || open && coast ? 0.15f : 0f);
                    return here * (fell ? 0.52f : open ? 0.4f : 0f);
                case BirdSpecies.Wheatear:   // stones: the fell and the outer coast
                    if (host == BirdSpecies.Wagtail) return here * (open && coast ? 0.2f : 0f);
                    return here * (fell ? 0.26f : open && (coast || s.GroundM > s.TreeLineM - 200f) ? 0.12f : 0f);
                case BirdSpecies.HouseMartin:
                    return here * South(s, 69f, 71f) * (town ? 0.6f : farm ? 0.2f : 0.15f);
                case BirdSpecies.CommonGull:   // the gull of fields, lakes and football pitches; most leave in winter
                    if (s.SeaM > 1500f) return 1f - Share(BirdSpecies.BlackHeadedGull, host, s, h, winter, local);
                    return math.lerp(s.Lat < 63 ? 0.12f : 0.04f, city ? 0.3f : 0.38f, here);
                case BirdSpecies.GreatBlackBackedGull:   // one here and there among the herring gulls, all year
                    return s.SeaM > 1500f || fell ? 0f : city ? 0.05f : 0.12f;

                // the typical birds (2026-12-23, night)
                case BirdSpecies.Jay:   // spruce and oak woods of the south
                    return forest && s.GroundM < 700f ? (0.28f * South(s, 63.5f, 66f) * (1f - 0.7f * b) + (s.Lat > 63.5 && s.Lat < 70 && !InnerNorth(s) ? 0.05f : 0f)) * (OuterWest(s) || Jaeren(s) ? 0.4f : 1f) : 0f;
                case BirdSpecies.SiberianJay:   // old spruce and pine inland, from Hedmark north
                    return forest && s.Forest >= 0.4f && s.SeaM >= FarSea && s.Lat > 59.9 ? 0.3f * b : 0f;
                case BirdSpecies.BlackWoodpecker:
                    return forest && s.Forest >= 0.4f && !OuterWest(s) ? 0.12f * math.max(South(s, 64f, 67.5f) * (1f - 0.7f * b), Taiga(s) ? 0.25f : 0f) : 0f;
                case BirdSpecies.HawkOwl:   // by day on a treetop, in some winters further south
                    return (forest || open) && s.SeaM >= FarSea ? 0.06f * b * (open ? 0.4f : 1f) : 0f;
                case BirdSpecies.Cuckoo:
                    return here * (forest ? 0.06f : open ? 0.05f : 0f);
                case BirdSpecies.Osprey:   // over the lakes of the east and the south
                    return here * (h == BirdHabitat.Water && s.SeaShare == 0f ? 0.1f * (Taiga(s) ? 1f : South(s, 63f, 66f)) * (s.GroundM < 700f ? 1f : 0f) * (OuterWest(s) || Jaeren(s) ? 0.1f : 1f) : 0f);
                case BirdSpecies.SpottedWoodpecker:
                    return South(s, 68.8f, 70f) * (forest ? 0.03f : town ? 0.012f : 0f);
                case BirdSpecies.Crossbill:   // where the spruces have cones, winter and summer
                    return forest && s.Forest >= 0.5f ? 0.04f * South(s, 68f, 72f) : 0f;
                case BirdSpecies.Nuthatch:   // old broadleaf trees and feeders to Trøndelag
                    return South(s, 62.5f, 64.5f) * (s.GroundM < 400f ? 1f : 0f) * (town ? 0.04f : forest ? 0.02f : 0f);
                case BirdSpecies.BlackHeadedGull:   // lakes, fields and harbours of the south and Trøndelag, spring and summer; fewer on to Varanger's coast
                    return here * (InnerNorth(s) ? 0f : math.lerp(0.35f, 1f, South(s, 63.8f, 68f))) * (s.GroundM < 500f ? 1f : 0f) * (s.SeaM > 1500f ? 0.4f : city ? 0.12f : 0.07f);
                case BirdSpecies.Gannet:   // out from its four or five cliffs, a few along the outer coast
                {
                    float near = NearOne(s, GannetCliffs, 60f);
                    if (h != BirdHabitat.Water || s.SeaShare < 0.7f) return 0f;
                    return here * (host == BirdSpecies.Kittiwake ? 0.12f * near : 0.02f + 0.05f * near) * (s.Lon > 9.0 && s.Lat < 62 ? 0f : 1f);
                }
                case BirdSpecies.PurpleSandpiper:   // the winter shores' little flocks, on the wave-washed rocks
                    return here * (open || town && s.SeaM <= 150f ? (s.SeaM <= 300f ? 0.035f : 0f) : 0f);
                case BirdSpecies.BarnacleGoose:   // the Oslofjord's parks and shores; Helgeland's meadows on the way to Svalbard
                    if (OsloFjord(s)) return Winter(s, local) || h == BirdHabitat.Water ? 0f : host == BirdSpecies.GreylagGoose ? 0.4f : s.SeaM <= 1500f ? 0.05f : 0f;
                    if (host == BirdSpecies.GreylagGoose && Jaeren(s)) return 0.12f;
                    if (host == BirdSpecies.GreylagGoose && s.Lat < 58.95 && s.Lon > 7 && s.SeaM <= 1500f) return local.Month >= 4 && local.Month <= 9 ? 0.2f : 0f;   // the Skagerrak's islands
                    return host == BirdSpecies.GreylagGoose && s.Lat > 65 && s.Lat < 69.4 && s.Lon < 17 && local.DayOfYear >= 110 && local.DayOfYear < 142 ? 0.45f : 0f;
                case BirdSpecies.Merganser: return host == BirdSpecies.Mallard ? (s.SeaShare == 0f && s.Lat > 60 ? 0.05f * FellLakes(local) : 0f) : 0.09f;   // breeds on lakes too
                case BirdSpecies.VelvetScoter: return host == BirdSpecies.Mallard ? FellLake(s) * 0.06f * FellLakes(local) : winter ? 0.08f : 0.015f;
                case BirdSpecies.Guillemot:   // under its cliffs in spring and summer; along the coast in winter
                    return winter ? 0.05f : local.Month > 8 ? 0.03f : 0.2f * math.max(NearOne(s, PuffinCliffs, 20f), 0.6f * NearOne(s, KittiwakeCliffs, 12f));
                case BirdSpecies.BlackGuillemot: return math.lerp(0.02f, 0.1f, math.saturate(((float)s.Lat - 61f) / 3f));
                case BirdSpecies.TuftedDuck: return here * (s.SeaShare > 0.3f ? 0f : 0.14f);
                case BirdSpecies.Wigeon: return here * (s.Lat < 60.2 && s.Lon > 4 && local.Month >= 6 && local.Month <= 8 ? 0.25f : 1f) * (s.SeaShare > 0.3f ? 0.03f : math.lerp(0.06f, 0.16f, b));
                case BirdSpecies.Goosander: return (s.SeaShare > 0.3f ? 0.04f : 0.12f) * (OuterWest(s) && !winter ? 0.3f : 1f);
                case BirdSpecies.MuteSwan:   // the south's lowland lakes and sheltered bays, all year
                    return s.GroundM > 200f ? 0f : South(s, 60.2f, 61.5f) * (host == BirdSpecies.WhooperSwan ? 0.4f : 0.1f);
                case BirdSpecies.CanadaGoose: return here * South(s, 63.8f, 65.5f) * (h == BirdHabitat.Water || farm ? 0.25f : 0f);
                case BirdSpecies.Redshank: return host == BirdSpecies.Gull ? (s.SeaM <= 300f && (open || farm) ? 0.01f * (1f - here) * Mild(s) * (Skagerrak(s) ? 0f : South(s, 63.5f, 65f)) : 0f) : here * 0.18f;
                case BirdSpecies.Turnstone: return host == BirdSpecies.Gull ? (s.SeaM <= 300f && open ? 0.015f * (1f - here) * (Skagerrak(s) ? 0f : Mild(s) * South(s, 63.5f, 66f)) : 0f) : here * (s.SeaM <= 300f ? math.lerp(0.04f, 0.14f, math.saturate(((float)s.Lat - 61f) / 3f)) : 0f);
                case BirdSpecies.Shelduck: return here * South(s, 69.5f, 71.5f) * (s.SeaM <= 300f ? 0.1f : 0f);
                case BirdSpecies.RedThroatedDiver: return host == BirdSpecies.Eider ? 0.04f * math.max(1f - here, 0.25f) * South(s, 69f, 71f) * (s.Lon > 9 && s.Lat < 60.2 ? 0.4f : 1f) :   // fishes at sea, and winters there
                    here * math.lerp(0.3f, 0.6f, b);
                case BirdSpecies.Dotterel: return here * (fell && s.GroundM > s.TreeLineM + 150f ? 0.13f : 0f);
                case BirdSpecies.LongTailedSkua: return here * (fell && s.Lat > 60 ? 0.12f : 0f);
                case BirdSpecies.RoughLeggedBuzzard: return here * (fell || open && b > 0.5f ? 0.55f : 0f);
                case BirdSpecies.CommonBuzzard: return here * South(s, 61f, 62.5f) * (farm ? OuterWest(s) ? 0.1f : 0.4f : 0f);
                case BirdSpecies.Goshawk: return forest ? 0.12f : 0f;
                case BirdSpecies.RingOuzel:   // stony slopes at and over the tree line, and the outer coast's hills
                    if (open && s.SeaM <= 3000f && s.Lat > 60 && s.Lat < 69 && s.GroundM <= s.TreeLineM - 200f) return here * 0.03f;
                    return here * (fell && s.GroundM < s.TreeLineM + 350f ? 0.1f : open && s.GroundM > s.TreeLineM - 200f ? 0.08f : 0f);

                // 51 more (2026-12-23, late)
                case BirdSpecies.Razorbill:   // with the guillemots: by the cliffs in spring and summer, along the coast in winter
                    return winter ? 0.04f : local.Month > 8 ? 0.03f : 0.12f * math.max(NearOne(s, PuffinCliffs, 20f), 0.6f * NearOne(s, KittiwakeCliffs, 12f));
                case BirdSpecies.CommonScoter: return host == BirdSpecies.Mallard ? FellLake(s) * 0.09f * FellLakes(local) : winter ? 0.05f : 0.01f;
                case BirdSpecies.Shag:   // the outer coast from Rogaland north; fewer on the Skagerrak, few in the Oslofjord and the Trondheimsfjord
                    return s.Lon > 9.5 && s.Lat < 64.3 ? 0.1f : s.Lon > 7.5 && s.Lat < 60.2 ? 0.25f : 0.4f;
                case BirdSpecies.Teal: return here * (s.SeaShare > 0.3f ? 0f : 0.14f);
                case BirdSpecies.RedNeckedPhalarope:   // pools and small lakes of the fell and the north
                    return here * (s.SeaShare == 0f ? 0.12f * math.saturate((b - 0.5f) * 3f) : 0f);
                case BirdSpecies.CommonTern:   // the south's tern, on the lakes too; the Arctic tern takes over northward
                    return here * (InnerNorth(s) ? 0f : South(s, 60.5f, 71f)) * (s.Lon > 9.0 && s.Lat < 62 ? 0.65f : 0.45f);
                case BirdSpecies.LesserBlackBackedGull:   // the Skagerrak and the west coast in summer, a few in Trøndelag and on Helgeland
                    return s.SeaM > 1500f ? 0f : here * math.lerp(0.03f, 0.1f, South(s, 62.5f, 64f)) * South(s, 69f, 71f);
                case BirdSpecies.Dunlin:   // flocks on the shores from late July to September; pairs on the high bogs
                    if (host == BirdSpecies.GoldenPlover) return fell && s.Lat > 60 ? 0.12f : 0f;
                    return open && s.SeaM <= 300f ? 0.04f * math.min(Ramp(local.DayOfYear, 200f, 212f), 1f - Ramp(local.DayOfYear, 262f, 285f)) : 0f;
                case BirdSpecies.RockPtarmigan:   // above the willows, up to the snow
                    return fell ? 0.4f * math.saturate((s.GroundM - s.TreeLineM - 100f) / 200f) : 0f;
                case BirdSpecies.LaplandBunting:   // damp heath over the birches, most in the north
                    return here * (fell ? 0.12f : open && (s.GroundM > s.TreeLineM - 100f || Varanger(s)) ? 0.1f : 0f);
                case BirdSpecies.HazelGrouse:   // dense damp spruce, not in the west
                    return forest && s.Forest >= 0.5f && s.GroundM < s.TreeLineM - 150f && (s.SeaM >= FarSea || s.SeaM >= 1500f && s.Lon > 8 && s.Lat > 63 && s.Lat < 67) && !(s.Lon < 7.5 && s.Lat < 62.5) ? 0.35f : 0f;
                case BirdSpecies.CollaredDove:   // gardens and silos along the southern coast to Trøndelag
                    return s.SeaM > 3000f && !Mjosa(s) || s.GroundM > 250f ? 0f : South(s, 63.6f, 70f) * (Mjosa(s) ? 0.6f : 1f) * (city ? 0.04f : town ? 0.06f : farm ? 0.03f : 0f);
                case BirdSpecies.Rook:   // its few districts: the inner Trondheimsfjord and Hedmarken
                    return RookLand(s) ? (farm ? 0.25f : town ? 0.12f : 0f) : Jaeren(s) && farm ? (local.Month >= 10 || local.Month <= 4 ? 0.07f : 0.03f) : 0f;
                case BirdSpecies.Sparrowhawk:   // after the small birds: woods, farms, and the gardens with feeders
                    return South(s, 68f, 70.5f) * (host == BirdSpecies.Magpie ? (town || farm ? 0.015f : 0f) : town || farm ? 0.3f : forest ? 0.15f : 0f);
                case BirdSpecies.TawnyOwl:   // old broadleaf trees of the lowland, out at dusk only (Activity)
                    return s.GroundM < 400f ? South(s, 62.8f, 64.6f) * (forest ? 0.08f : farm ? 0.012f : town ? 0.006f : 0f) : 0f;
                case BirdSpecies.Treecreeper: return forest && s.Forest >= 0.4f ? 0.02f * (InnerNorth(s) ? 0f : South(s, 66f, 72f)) : 0f;
                case BirdSpecies.Nutcracker:   // spruce by hazel: the south-east and the fjords of the west
                    return South(s, 63.5f, 65f) * (s.GroundM < 700f ? 1f : 0f) * (forest ? 0.1f : town ? 0.015f : 0f);
                case BirdSpecies.Skylark:   // open fields of the lowland, singing over them
                    return here * (farm && s.GroundM < 500f ? 0.1f * South(s, 64.5f, 67f) : 0f);
                case BirdSpecies.LittleAuk:   // from the Arctic, in the fjords too after a storm
                    return here * math.lerp(0.02f, 0.05f, math.saturate(((float)s.Lat - 60f) / 4f));
                case BirdSpecies.KingEider: return here * 0.12f * math.saturate(((float)s.Lat - 68f) / 2f);   // the north's winter sea, most in Varanger
                case BirdSpecies.GreatNorthernDiver: return here * (s.Lon > 9 && s.Lat < 62 ? 0f : s.Lon > 7.5 && s.Lat < 62 ? 0.01f : 0.03f);
                case BirdSpecies.GlaucousGull: return s.SeaM > 1500f ? 0f : here * 0.05f * math.saturate(((float)s.Lat - 66f) / 3f);
                case BirdSpecies.Fulmar:   // the outer coast's glider, more by the bird cliffs
                {
                    if (h != BirdHabitat.Water || s.SeaShare < 0.7f || s.Lon > 7.5 && s.Lat < 62) return 0f;
                    float near = NearOne(s, PuffinCliffs, 40f);
                    return (winter ? 0.3f : 1f) * (host == BirdSpecies.Kittiwake ? 0.08f * near : 0.01f + 0.03f * near);   // most are out on the ocean in winter
                }
                case BirdSpecies.ArcticSkua:   // over the shores and islands from Stad north, after the terns
                    return here * (s.SeaM <= 1500f ? 0.12f * math.saturate(((float)s.Lat - 61.5f) / 2f) : 0f);
                case BirdSpecies.RingedPlover: return here * (s.SeaM <= 300f ? 0.12f : 0.05f);
                case BirdSpecies.RockPipit:   // the outer shore's rocks
                    if (host == BirdSpecies.Gull) return s.SeaM <= 300f && (open || town) ? 0.03f * (1f - here) * Mild(s) : 0f;   // many stay the winter
                    return here * (s.SeaM <= 300f ? (open ? 0.3f : town ? 0.08f : 0f) : 0f);
                case BirdSpecies.BrentGoose:   // between Denmark and Svalbard along the west coast: the last days of May, September and October
                    return s.Lat < 66 && s.Lon < 11 && s.SeaM <= 1500f && !(s.Lon > 7.5 && s.Lat < 62) && (local.DayOfYear >= 138 && local.DayOfYear < 152 || local.DayOfYear >= 246 && local.DayOfYear < (Jaeren(s) ? 310 : 290)) ? 0.3f : 0f;
                case BirdSpecies.GreatCrestedGrebe: return s.SeaShare > 0f || s.GroundM > 200f ? 0f : here * 0.1f * South(s, 60.9f, 61.6f) * (s.Lon > 9 || Jaeren(s) ? 1f : 0.1f);   // Østfold to Mjøsa, and Jæren
                case BirdSpecies.SlavonianGrebe: return s.SeaShare > 0f || s.GroundM > 1000f || OuterWest(s) ? 0f : here * 0.08f * (s.Lon > 4 && s.Lon < 8 ? 0.2f : 1f) * math.saturate(((float)s.Lat - 60.3f) / 2f) * South(s, 69f, 70f);   // Mjøsa's country and Hallingdal to Troms
                case BirdSpecies.Coot: return s.SeaShare > 0f || s.GroundM > 200f ? 0f : here * 0.12f * South(s, 60.4f, 61.6f);
                case BirdSpecies.Moorhen: return s.SeaShare > 0f || s.GroundM > 200f ? 0f : here * 0.05f * South(s, 60.4f, 61.6f);
                case BirdSpecies.GreyWagtail: return here * 0.35f * South(s, 63f, 65.5f) * (s.GroundM < 700f ? 1f : 0f);   // the same rushing brooks as the dipper
                case BirdSpecies.Greenshank: return s.SeaM <= 300f && s.Lat < 64.5 ? (local.DayOfYear >= 190 ? here * 0.25f : 0f) : here *   // on the south's shores from July, on the way
                    (forest || open ? 0.25f * math.max(b, s.Lat > 60.5 && s.Lon > 10.5 ? 0.3f : 0f) : 0f);
                case BirdSpecies.Whimbrel: return here * math.lerp(0.05f, 0.6f, math.saturate(((float)s.Lat - 62f) / 5f));
                case BirdSpecies.Snipe: return here * (open ? 0.15f : 0f);   // drumming over the bog
                case BirdSpecies.Whinchat: return here * (host == BirdSpecies.Redwing ? (open ? 0.15f : 0f) : farm ? 0.04f : 0f) * South(s, 68f, 70.5f);
                case BirdSpecies.YellowWagtail:   // bogs and damp fields of the east and the north, not the west
                    return s.Lon < 7.5 && s.Lat < 63 ? 0f : here * (host == BirdSpecies.Redwing ? (open ? 0.12f : 0f) : farm ? 0.05f : 0f);
                case BirdSpecies.ReedBunting: return here * (open ? 0.3f : 0f);
                case BirdSpecies.Woodcock:   // over the woods at dusk (Activity)
                    return here * (forest ? (host == BirdSpecies.Redwing ? 0.03f : 0.15f) * South(s, 69f, 72f) : 0f);
                case BirdSpecies.SandMartin: return here * (farm ? 0.1f : h == BirdHabitat.Water ? 0.2f : 0f);
                case BirdSpecies.ShortEaredOwl: return here * (fell || open ? 0.2f : farm ? 0.05f : 0f);   // by day, low over fell and heath
                case BirdSpecies.Peregrine: return (winter ? South(s, 63f, 66f) : 1f) * (s.SeaM <= 2500f ? 0.12f : farm || open ? 0.05f : 0f);   // the north's leave for the winter
                case BirdSpecies.GreatGreyShrike:   // alone on the top of a tree over a bog; by the fields in winter
                    return open ? (winter ? 0.02f * South(s, 64f, 67f) : s.SeaM >= FarSea ? 0.04f * b : 0f) : farm && winter ? 0.01f * South(s, 64f, 67f) : 0f;
                case BirdSpecies.GreenWoodpecker: return s.GroundM > 500f ? 0f : South(s, 63f, 65f) * (forest ? 0.06f : farm ? 0.012f : town ? 0.01f : 0f);
                case BirdSpecies.TreeSparrow: return s.GroundM > 400f ? 0f : South(s, 62.5f, 66.5f) * (farm ? 0.2f : town ? 0.05f : 0f);
                case BirdSpecies.Goldfinch: return s.GroundM > 400f ? 0f : South(s, 62f, 64.6f) * (farm ? 0.05f : town ? 0.04f : 0f);
                case BirdSpecies.Linnet: return s.GroundM > 400f ? 0f : here * South(s, 61.5f, 65.5f) * (farm ? 0.06f : 0f);
                case BirdSpecies.Blackcap: return here * South(s, 65f, 70f) * (1f - (s.SeaM < FarSea ? 0.6f : 1f) * b) * (forest ? 0.04f : town ? 0.06f : 0f);   // not in the birch belt (Dovre survey)
                case BirdSpecies.SpottedFlycatcher: return here * (forest ? math.lerp(0.05f, 0.015f, b) : town ? 0.03f : 0f);
                case BirdSpecies.CrestedTit: return forest && s.Forest >= 0.5f ? 0.045f * South(s, 63.5f, 65.5f) * (1f - 0.5f * b) : 0f;   // pine and spruce
                case BirdSpecies.LongTailedTit: return South(s, 66f, 69f) * (1f - 0.7f * b) * (forest ? 0.02f : town ? 0.01f : 0f);
                default: return 0f;
            }
        }

        /// <summary>1 on lakes at the tree line and over it and in inner Finnmark, where the scoters breed; the weeks they are there.</summary>
        static float FellLake(in BirdSite s) => s.SeaShare == 0f && s.Lat > 60 && (s.GroundM > s.TreeLineM - 150f || Taiga(s)) ? 1f : 0f;
        static float FellLakes(DateTime local) => math.min(Ramp(local.DayOfYear, 130f, 150f), 1f - Ramp(local.DayOfYear, 235f, 265f));
        /// <summary>The country round Mjøsa: lowland farms and towns far inland.</summary>
        static bool Mjosa(in BirdSite s) => s.Lat > 60.4 && s.Lat < 61.2 && s.Lon > 10.3 && s.Lon < 11.7;
        /// <summary>The districts with rooks, from general knowledge: round the inner Trondheimsfjord and Hedmarken by Mjøsa.</summary>
        static bool RookLand(in BirdSite s) => s.GroundM < 350f && (s.Lat > 63.1 && s.Lat < 64.1 && s.Lon > 9.8 && s.Lon < 12.0 || s.Lat > 60.6 && s.Lat < 61.0 && s.Lon > 10.7 && s.Lon < 11.5);
        static bool OsloFjord(in BirdSite s) => s.Lat > 58.9 && s.Lat < 60.05 && s.Lon > 10.2 && s.Lon < 11.2;
        // the gannets' cliffs, from general knowledge
        static readonly (double lat, double lon)[] GannetCliffs = { (62.41, 5.59), /* Runde */ (69.15, 15.65), /* Vesterålen */ (71.14, 25.34), /* Gjesværstappan */ (70.55, 30.35), /* Syltefjord */ };

        /// <summary>Bramblings pour through the lowland from the middle of September to early November.</summary>
        static bool Leaving(in BirdSite s, DateTime local) => local.DayOfYear >= 258 && local.DayOfYear < 310 && s.Lat < 65;

        /// <summary>The species of one of a host's groups: itself, or by the group's seed one that shares its groups there and then.</summary>
        static BirdSpecies KinFor(BirdSpecies host, in BirdSite s, BirdHabitat h, bool winter, DateTime local, ulong seed)
        {
            var kin = KinOf[(int)host];
            if (kin == null) return host;
            float u = Unit(Hash(seed, 0xC0332));
            foreach (var k in kin)   // an owl's share outside its region or in a year without voles stays the host's, so the birds after it in the list are where they were
            { u -= Share(k, host, s, h, winter, local); if (u < 0f) return Unit(Hash(seed, 0x0317)) < OwlPart(k, s, local) ? k : host; }
            return host;
        }

        /// <summary>Groups per km² of a species at a site and date (summer daylight values times the season), with what it gives to and takes from others.</summary>
        public static float Rate(BirdSpecies sp, in BirdSite s, DateTime local)
        {
            float r = HostRate(sp, s, local);
            if (Eagle(sp)) return r;
            var h = HabitatOf(s);
            bool winter = Winter(s, local);
            if (r > 0f && KinOf[(int)sp] != null)
            {
                float given = 0f;
                foreach (var k in KinOf[(int)sp]) given += Share(k, sp, s, h, winter, local) * OwlPart(k, s, local);
                r *= math.max(0f, 1f - given);
            }
            if (Shares(sp))
                foreach (var (host, kin) in Kinship)
                    if (Array.IndexOf(kin, sp) >= 0) { float q = Share(sp, host, s, h, winter, local) * OwlPart(sp, s, local); if (q > 0f) r += q * HostRate(host, s, local); }
            return r + PlaceRate(sp, s, local);
        }

        /// <summary>Groups per km² planned under a species' name (its own and those of the common birds that share them: <see cref="Share"/>).</summary>
        static float HostRate(BirdSpecies sp, in BirdSite s, DateTime local)
        {
            var h = HabitatOf(s);
            bool winter = Winter(s, local);
            float here = Season(sp, s, local);   // 1 in full season: the plans of high summer are those of before 2026-12-23
            if (here <= 0f) return 0f;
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
                    return here * (OuterWest(s) || Jaeren(s) ? 0.3f : 1f) * (h switch { BirdHabitat.Farm => 0.1f, BirdHabitat.Open => 0.08f, BirdHabitat.Mountain => 0.05f, _ => 0f });
                case BirdSpecies.Chaffinch:   // Norway's commonest bird in the woods; gardens too
                    return here * (h switch { BirdHabitat.Forest => here > 0.15f ? 12f : 4f, /* those that stay the winter are at the feeders */ BirdHabitat.Town => 6f, BirdHabitat.Farm => 4f, BirdHabitat.Open => 2f, BirdHabitat.City => 2f, _ => 0f });
                case BirdSpecies.Fieldfare:   // flocks on fields and lawns, birch woods up to the tree line; fewer, larger flocks as they leave
                    return here * (Flocking(sp, s, local) ? 0.5f : 1f) * (h switch { BirdHabitat.Farm => 5f, BirdHabitat.Town => 3f, BirdHabitat.Open => 3f, BirdHabitat.Forest => 1.5f, BirdHabitat.Mountain => 0.5f, _ => 0f });
                case BirdSpecies.Wagtail:   // farmyards, roads, shores
                {
                    float r = h switch { BirdHabitat.Farm => 4f, BirdHabitat.Town => 4f, BirdHabitat.City => 1f, BirdHabitat.Open => 0.5f, _ => 0f };
                    return here * (s.SeaM <= 300f && h != BirdHabitat.Water ? r + 2f : r);
                }
                case BirdSpecies.Swallow:   // over farms (barns) and the water near them
                    return here * (h switch { BirdHabitat.Farm => 4f, BirdHabitat.Town => 1f, BirdHabitat.Water => s.SeaShare < 0.5f ? 1.5f : 0f, _ => 0f });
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
                case BirdSpecies.GreylagGoose:   // breeds by the coast to Finnmark and lowland lakes; grazes the fields near water
                {
                    if (InnerNorth(s) || s.GroundM > 700f) return 0f;
                    float fresh = math.max(0f, s.WaterShare - s.SeaShare);
                    if (h == BirdHabitat.Water) return here * (1.5f * fresh + 0.8f * s.SeaShare);
                    if (h != BirdHabitat.Farm) return 0f;
                    float r = s.SeaM <= 3000f || s.WaterShare > 0f ? 0.5f : 0.1f;
                    return here * (Migrating(sp, s, local) ? r * 2f : r);
                }
                case BirdSpecies.WhooperSwan:   // winters on open water in the south, breeds on northern and mountain lakes
                {
                    int m = local.Month;
                    float fresh = math.max(0f, s.WaterShare - s.SeaShare);
                    bool north = s.Lat >= 65.0 || s.GroundM > s.TreeLineM - 200f;
                    if (m >= 11 || m <= 3) return s.Lat < 66.0 ? 1.2f * fresh + 0.5f * s.SeaShare : s.Lat < 69.5 && s.SeaM < FarSea ? 0.6f * fresh + 0.3f * s.SeaShare : 0f;
                    if (m >= 5 && m <= 9) return north ? 0.8f * fresh : 0f;
                    return 0.5f * fresh + 0.2f * s.SeaShare;   // April, October: on the way
                }
                case BirdSpecies.GreyHeron:   // stands at the water's edge: all year on the coast to Troms, lakes and rivers in summer
                {
                    if (s.Lat > 70 || InnerNorth(s) || h == BirdHabitat.City || h == BirdHabitat.Mountain || h == BirdHabitat.Water) return 0f;
                    if (s.SeaM <= 300f) return 0.35f;
                    return s.WaterShare > 0f && local.Month >= 4 && local.Month <= 10 ? 0.3f : 0f;
                }
                case BirdSpecies.Oystercatcher:   // shores and coastal fields, March–September
                {
                    if (h == BirdHabitat.Water || h == BirdHabitat.City) return 0f;
                    if (s.SeaM <= 300f) return here * 1.5f;
                    if (s.SeaM <= 1500f && h == BirdHabitat.Farm) return here * 0.8f;
                    return s.WaterShare > 0f && h != BirdHabitat.Mountain ? here * 0.2f : 0f;   // some inland by lakes and rivers
                }
                case BirdSpecies.Cormorant:   // the sea near the shore all year
                    return 1.5f * s.SeaShare;
                case BirdSpecies.Crane:   // bogs and fields in summer; flocks on the fields on the way
                {
                    if (s.Lat > 70.0 || s.GroundM > s.TreeLineM + 100f) return 0f;
                    float r = h switch { BirdHabitat.Open => 0.15f, BirdHabitat.Farm => 0.08f, _ => 0f };
                    if ((OuterWest(s) || Jaeren(s)) || s.Lat > 68 && s.SeaM < FarSea) r *= 0.15f;   // hardly any on the outer coast
                    return here * (h == BirdHabitat.Farm && Migrating(sp, s, local) ? r * 3f : r);
                }
                case BirdSpecies.BlackGrouse:   // forest edges, bogs and the birch belt below the tree line
                {
                    if (s.GroundM > s.TreeLineM + 50f) return 0f;
                    float land = Jaeren(s) ? 0.1f : Varanger(s) ? 0.05f : OuterWest(s) ? 0.4f : math.lerp(0.3f, 1f, South(s, 67.5f, 69.5f));   // thinly spread in Troms and Finnmark
                    return land * (h switch { BirdHabitat.Forest => 0.35f, BirdHabitat.Open => 0.45f, BirdHabitat.Farm => 0.08f, _ => 0f });
                }
                case BirdSpecies.Capercaillie:   // old coniferous forest
                    return h == BirdHabitat.Forest && s.Forest >= 0.5f && s.GroundM < s.TreeLineM - 150f ? 0.25f * (OuterWest(s) || s.Lat > 68.3 && !Taiga(s) ? 0.08f : s.Lon > 4 && s.Lon < 8 && s.Lat >= 62.2 && s.Lat < 63.5 ? 0.4f : 1f) : 0f;
                case BirdSpecies.Ptarmigan:
                case BirdSpecies.PtarmiganWhite:   // the mountain birch and the heath above it, all year (white in winter); down to the shore in Finnmark
                {
                    if (s.GroundM < s.TreeLineM - 150f && !Taiga(s) && !Varanger(s)) return 0f;
                    return h switch { BirdHabitat.Mountain => 1.2f, BirdHabitat.Open => 0.6f, BirdHabitat.Forest => 0.4f, _ => 0f };
                }
                case BirdSpecies.GoldenPlover:   // mountain heath in summer; fields on the way in spring and autumn
                    if (h == BirdHabitat.Mountain) return here * 0.6f;
                    return h == BirdHabitat.Farm && Passage(sp, s, local, 0f, out _) ? 0.3f : 0f;

                // 2026-12-23: the seasons' birds
                case BirdSpecies.Raven:   // all year, nowhere many: fell, coast, forest, farmland; not in the city
                    return h switch { BirdHabitat.Mountain => 0.1f, BirdHabitat.Open => 0.15f, BirdHabitat.Forest => 0.1f, BirdHabitat.Farm => 0.1f, BirdHabitat.Town => 0.05f, BirdHabitat.Water => s.SeaShare > 0f ? 0.05f : 0f, _ => 0f };
                case BirdSpecies.Bullfinch:   // shy in the spruce in summer; at the feeders in the gardens from October to March
                {
                    if (s.GroundM > s.TreeLineM) return 0f;
                    float r = winter ? h switch { BirdHabitat.Town => 1.2f, BirdHabitat.Farm => 0.5f, BirdHabitat.City => 0.4f, BirdHabitat.Forest => 0.25f, _ => 0f }
                                     : h switch { BirdHabitat.Forest => 0.25f, BirdHabitat.Town => 0.1f, _ => 0f };
                    return s.Lat > 69 ? r * 0.3f : r;
                }
                case BirdSpecies.Waxwing:   // flocks in the towns' rowans from October until the berries are gone; half of them have gone on over the border by New Year
                {
                    if (s.GroundM > s.TreeLineM) return 0f;
                    return here * (local.Month <= 4 ? 0.55f : 1f) * (h switch { BirdHabitat.Town => 0.6f, BirdHabitat.City => 0.6f, BirdHabitat.Farm => 0.08f, BirdHabitat.Forest => Taiga(s) ? 0.4f : 0f, _ => 0f });   // breeds in Pasvik's woods
                }
                case BirdSpecies.SnowBunting:   // the high fell in summer; flocks on fields and shores in spring and autumn; a few winter in the south-west
                {
                    if (h == BirdHabitat.Mountain) return s.GroundM > s.TreeLineM + 100f ? here * 0.3f : 0f;
                    if (h != BirdHabitat.Farm && h != BirdHabitat.Open) return 0f;
                    return here * (h == BirdHabitat.Farm ? 0.35f : 0.2f) * (s.SeaM <= 1500f ? 1.5f : 1f);
                }
                case BirdSpecies.LongTailedDuck:   // from the Arctic to the coast's sea in winter, most from Trøndelag north
                    return here * s.SeaShare * math.lerp(0.4f, 1.4f, math.saturate(((float)s.Lat - 60f) / 6f));
                case BirdSpecies.Goldeneye:   // forest lakes in summer; open rivers, lakes and sheltered sea in winter
                {
                    float fresh = math.max(0f, s.WaterShare - s.SeaShare);
                    if (winter) return 0.6f * fresh + math.lerp(0.1f, 0.5f, South(s, 67.5f, 69.5f)) * s.SeaShare;
                    return s.GroundM < s.TreeLineM ? 0.6f * fresh * (OuterWest(s) ? 0.1f : 1f) : 0f;
                }
                case BirdSpecies.ArcticTern:   // the coast from May to August, more to the north; a few at mountain and northern lakes
                {
                    if (h == BirdHabitat.City) return 0f;
                    float k = math.lerp(0.35f, 1f, math.saturate(((float)s.Lat - 60f) / 4f));
                    if (s.SeaM <= 300f && s.WaterShare > 0f) return here * 1.2f * k;
                    return h == BirdHabitat.Water && s.SeaShare == 0f && (s.Lat > 66 || s.GroundM > s.TreeLineM - 100f) ? here * 0.15f : 0f;
                }
                case BirdSpecies.Puffin:   // only on the sea round its cliffs, April to early August
                    return s.SeaShare <= 0f || here <= 0f ? 0f : here * 4f * s.SeaShare * NearOne(s, PuffinCliffs, 20f);
                case BirdSpecies.Kittiwake:   // at its cliffs and towns March–August, few elsewhere on the coast; out at sea in winter
                {
                    if (s.SeaM > 300f || h == BirdHabitat.Forest) return 0f;
                    float k = 2.5f * NearOne(s, KittiwakeCliffs, 15f);
                    return here * (s.Lat > 62 && s.SeaShare > 0f ? math.max(k, 0.2f) : k);
                }
                case BirdSpecies.Starling:   // farmland and towns; pairs in spring, flocks from July; some stay the winter on Jæren
                {
                    if (s.GroundM > 700f) return 0f;
                    float r = h switch { BirdHabitat.Farm => 1.2f, BirdHabitat.Town => 0.8f, BirdHabitat.City => 0.3f, BirdHabitat.Open => 0.1f, _ => 0f };
                    if (Flocking(sp, s, local)) r *= 0.4f;   // the same birds in fewer, larger flocks
                    r *= InnerNorth(s) ? 0.1f : s.Lat > 68.5 ? 0.3f : 1f;
                    return here * (Jaeren(s) ? r * 1.3f : r);
                }
                case BirdSpecies.Lapwing:   // scarce now: flat fields, Jæren first, up to Nordland's coast
                {
                    if (h != BirdHabitat.Farm || s.Lat > 70 || InnerNorth(s) || s.GroundM > 700f) return 0f;
                    return here * (Jaeren(s) ? 0.6f : s.SeaM <= 5000f && s.SeaM < FarSea ? 0.15f : 0.08f);
                }
                case BirdSpecies.Curlew:   // fields and coastal heath, shores in late summer
                {
                    if (s.GroundM > 600f) return 0f;
                    bool coast = s.SeaM < 3000f;
                    if (h == BirdHabitat.Farm) return here * (coast ? 0.2f : InnerNorth(s) ? 0.02f : 0.1f);
                    return h == BirdHabitat.Open && coast ? here * 0.15f : 0f;
                }
                case BirdSpecies.Redwing:   // birch and mixed woods to the tree line; flocks on fields and in berry trees in autumn
                    return here * (Flocking(sp, s, local) ? 0.5f : 1f) * (h switch { BirdHabitat.Forest => 1.2f, BirdHabitat.Open => 0.5f, BirdHabitat.Town => 0.5f, BirdHabitat.Farm => 0.5f, _ => 0f });
                case BirdSpecies.Swift:   // over the towns' roofs from the middle of May to August
                    if (s.Lat > 69.5) return 0f;
                    return here * (s.Lat > 66 ? 0.2f : 1f) * (h switch { BirdHabitat.City => 1.2f, BirdHabitat.Town => 0.6f, BirdHabitat.Farm => 0.05f, _ => 0f });
                case BirdSpecies.BlackThroatedDiver:   // a pair on a large clear lake
                {
                    float fresh = s.WaterShare - s.SeaShare;
                    return fresh > 0.7f && (s.GroundM > 100f || s.Lat > 63) && !OuterWest(s) ? here * 0.3f * fresh : 0f;
                }
                case BirdSpecies.PinkFootedGoose:
                    return h == BirdHabitat.Farm ? PinkFeet(s, local) : 0f;
                case BirdSpecies.CommonSandpiper:   // bobbing at the edge of lakes, rivers and the shore
                    return h == BirdHabitat.City || h == BirdHabitat.Water || s.WaterShare <= 0f || s.GroundM > s.TreeLineM + 100f ? 0f : here * 0.4f;
                case BirdSpecies.Dipper:   // the national bird: at rivers and brooks, all winter where the water runs
                    return h == BirdHabitat.City || h == BirdHabitat.Water || s.WaterShare <= s.SeaShare || s.GroundM > s.TreeLineM + 100f ? 0f : 0.2f;
                // --- the birds of prey by themselves (owner 2026-12-24: "Add more raptors"), besides what they share with raven, kestrel and magpie. In winter the hawks come down to
                // farms, gardens and feeders after the small birds, and the young ones wander.
                case BirdSpecies.Goshawk:
                    return South(s, 69f, 71f) * (h switch { BirdHabitat.Forest => winter ? 0.1f : 0.06f, BirdHabitat.Farm => winter ? 0.16f : 0.04f, BirdHabitat.Town => winter ? 0.04f : 0f, BirdHabitat.Open => 0.02f, _ => 0f });
                case BirdSpecies.Sparrowhawk:
                    return South(s, 68f, 70.5f) * (h switch { BirdHabitat.Town => winter ? 0.14f : 0.05f, BirdHabitat.Farm => winter ? 0.16f : 0.08f, BirdHabitat.Forest => winter ? 0.03f : 0.08f, BirdHabitat.City => winter ? 0.08f : 0.02f, _ => 0f });
                case BirdSpecies.PygmyOwl: case BirdSpecies.HawkOwl: case BirdSpecies.GreatGreyOwl: case BirdSpecies.EagleOwl: case BirdSpecies.UralOwl: case BirdSpecies.TengmalmsOwl: case BirdSpecies.LongEaredOwl: case BirdSpecies.SnowyOwl:
                    return OwlRate(sp, s, h, winter, here, local);
                case BirdSpecies.HenHarrier: return here * (h == BirdHabitat.Mountain || h == BirdHabitat.Open && Boreal(s) > 0.3f && s.SeaM >= FarSea ? (s.SeaM < FarSea ? 0.01f : 0.06f)
                    : h == BirdHabitat.Farm && ((local.Month is 4 or 5 or 9 or 10) || Jaeren(s) && winter) ? (s.Lat > 62 || OuterWest(s) ? 0.01f : 0.05f) : 0f);   // some winter on Jæren
                case BirdSpecies.Merlin:   // the fell's small falcon; on the outer coast's fields in winter
                    return local.Month >= 4 && local.Month <= 9 ? (h == BirdHabitat.Mountain || h == BirdHabitat.Open ? 0.07f : 0f) : s.SeaM <= 1500f && s.Lat < 64 && s.Lon < 7.5 && (h == BirdHabitat.Farm || h == BirdHabitat.Open) ? 0.04f : 0f;
                case BirdSpecies.Gyrfalcon:   // the fell all year; the young ones by the coast in winter
                    return h == BirdHabitat.Mountain ? 0.05f : winter && s.SeaM <= 1500f && h != BirdHabitat.City && h != BirdHabitat.Town ? 0.02f * math.saturate(((float)s.Lat - 62f) / 4f) : 0f;
                case BirdSpecies.Hobby: return here * South(s, 60.8f, 61.8f) * (s.Lon > 8 && s.GroundM < 400f && (h == BirdHabitat.Farm || h == BirdHabitat.Water && s.SeaShare == 0f) ? 0.09f : 0f);
                case BirdSpecies.CommonBuzzard: return here * South(s, 61f, 62.5f) * (OuterWest(s) ? 0.3f : 1f) * (h == BirdHabitat.Farm ? 0.14f : h == BirdHabitat.Forest ? 0.04f : 0f);
                case BirdSpecies.RoughLeggedBuzzard: return h == BirdHabitat.Farm ? (Passage(sp, s, local, 0f, out _) ? 0.02f : 0f) : here * (h == BirdHabitat.Mountain ? 0.08f : 0f);   // over the lowland's fields on the way
                case BirdSpecies.Peregrine: return h == BirdHabitat.City || h == BirdHabitat.Forest ? 0f : s.SeaM <= 2500f ? 0.05f * (winter ? South(s, 63f, 66f) : 1f) : 0f;
                default: return 0f;   // eagles: EagleChance; the other common birds share the groups above
            }
        }

        /// <summary>
        /// Pink-footed geese between Denmark and Svalbard: thousands rest on the fields round the inner Trondheimsfjord from mid April to
        /// mid May and from mid September to mid October, some in Vesterålen in May; in autumn they fly on over Jæren and the west coast,
        /// others by the Glomma and Mjøsa; a few stay on Jæren.
        /// </summary>
        static float PinkFeet(in BirdSite s, DateTime local)
        {
            float day = local.DayOfYear;
            float spring = math.min(Ramp(day, 102f, 112f), 1f - Ramp(day, 130f, 140f)), autumn = math.min(Ramp(day, 252f, 262f), 1f - Ramp(day, 283f, 295f));
            if (s.Lat > 63.1 && s.Lat < 64.4 && s.Lon > 9.5 && s.Lon < 12.3 && s.SeaM < FarSea) return 0.6f * math.max(spring, autumn);
            if (s.Lat > 68.4 && s.Lat < 69.4 && s.Lon > 14 && s.Lon < 16.5) return math.max(0.4f * math.min(Ramp(day, 112f, 126f), 1f - Ramp(day, 140f, 148f)), 0.15f * math.min(Ramp(day, 252f, 260f), 1f - Ramp(day, 270f, 280f)));
            if (s.Lat > 65 && s.Lat < 67.5 && s.SeaM < FarSea) return 0.06f * math.max(math.min(Ramp(day, 115f, 122f), 1f - Ramp(day, 135f, 143f)), math.min(Ramp(day, 252f, 260f), 1f - Ramp(day, 275f, 285f)));   // Helgeland
            if (s.Lat < 62.5 && s.Lon > 4.5 && s.Lon < 6.5 && s.SeaM < FarSea) return math.max(0.15f * math.min(Ramp(day, 262f, 272f), 1f - Ramp(day, 298f, 310f)), Jaeren(s) && (day >= 298f || day < 90f) ? 0.04f : 0f);   // some winter on Jæren
            if (s.Lat > 59.2 && s.Lat < 62 && s.Lon > 10 && s.Lon < 12.6 && s.GroundM < 400f)   // the eastern way, by the Glomma and Mjøsa
                return 0.1f * math.max(math.min(Ramp(day, 90f, 98f), 1f - Ramp(day, 112f, 120f)), math.min(Ramp(day, 256f, 266f), 1f - Ramp(day, 288f, 298f)));
            return 0f;
        }

        /// <summary>Starlings from July, fieldfares and redwings while they leave: in flocks on the fields and in the berry trees.</summary>
        static bool Flocking(BirdSpecies sp, in BirdSite s, DateTime local) => sp switch
        {
            BirdSpecies.Starling => local.Month >= 7 || local.Month <= 2,
            BirdSpecies.Fieldfare or BirdSpecies.Redwing => Passage(sp, s, local, 0f, out bool autumnal) && autumnal,
            _ => false,
        };

        /// <summary>
        /// How active a species is (0..1) at a sun elevation and local hour: none in the dark (sun under −6°), fewer in twilight;
        /// songbirds and pigeons also rest 23–04 local, under the midnight sun too; eagles soar only with the sun up.
        /// </summary>
        public static float Activity(BirdSpecies sp, float sunDeg, int localHour)
        {
            if ((Songbird(sp) || sp == BirdSpecies.Pigeon) && (localHour >= 23 || localHour < 4)) return 0f;
            if (Owl(sp)) return OwlActivity(sp, sunDeg);
            if (sp == BirdSpecies.Woodcock) return sunDeg <= 2f && sunDeg >= -8f ? 1f : 0f;   // the display flight in the dusk
            if (WinterHunter(sp)) return sunDeg >= 0f ? 1f : sunDeg >= -6f ? 0.7f : 0f;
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
            => !(g.Mode == BirdMode.Flying && NightOwl(g.Species) && t.SunDeg > 2f)   // by day they sit
               && g.Wake < Activity(g.Species, t.SunDeg, t.Local.Hour) * WeatherFactor(g.Species, t.PrecipMmH, t.Fog);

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
            BirdSpecies.Raven => (1, 2),
            BirdSpecies.Bullfinch => winter ? (2, 6) : (1, 2),
            BirdSpecies.Waxwing => winter ? (10, 35) : (4, 15),
            BirdSpecies.SnowBunting => HabitatOf(s) == BirdHabitat.Mountain ? (1, 2) : (8, 30),
            BirdSpecies.LongTailedDuck => (4, 18),
            BirdSpecies.Goldeneye => winter ? (3, 10) : (1, 4),
            BirdSpecies.ArcticTern => (2, 7),
            BirdSpecies.Puffin => (3, 12),
            BirdSpecies.Kittiwake => (3, 12),
            BirdSpecies.Starling => (1, 4),
            BirdSpecies.Lapwing => (1, 4),
            BirdSpecies.Curlew => (1, 2),
            BirdSpecies.Redwing => (1, 3),
            BirdSpecies.Swift => (3, 10),
            BirdSpecies.BlackThroatedDiver => (1, 2),
            BirdSpecies.PinkFootedGoose => (20, 50),
            BirdSpecies.Jackdaw => winter ? (2, 10) : (2, 6),
            BirdSpecies.Guillemot => (2, 12), BirdSpecies.BlackGuillemot => (1, 5), BirdSpecies.Gannet => (1, 4), BirdSpecies.PurpleSandpiper => (5, 25), BirdSpecies.Turnstone => (1, 4),
            BirdSpecies.Merganser => winter ? (3, 10) : (1, 4), BirdSpecies.VelvetScoter => winter ? (5, 18) : (2, 6), BirdSpecies.Shelduck => (2, 4), BirdSpecies.BarnacleGoose => (8, 35),
            BirdSpecies.CanadaGoose => (2, 12), BirdSpecies.MuteSwan => (1, 4), BirdSpecies.Goosander => (2, 7), BirdSpecies.RedThroatedDiver => (1, 2), BirdSpecies.TuftedDuck => (2, 9),
            BirdSpecies.Wigeon => (2, 10), BirdSpecies.BlackHeadedGull => (2, 12), BirdSpecies.LongTailedSkua => (1, 3), BirdSpecies.Dotterel => (1, 3), BirdSpecies.Crossbill => (3, 10),
            BirdSpecies.SiberianJay => (1, 4), BirdSpecies.Jay => (1, 2), BirdSpecies.Redshank => (1, 2),
            BirdSpecies.CommonGull => (1, 8),
            BirdSpecies.LittleAuk => (2, 12), BirdSpecies.Fulmar => (1, 4), BirdSpecies.GlaucousGull => (1, 2), BirdSpecies.KingEider => (3, 15), BirdSpecies.RingedPlover => (1, 3), BirdSpecies.BrentGoose => (10, 35),
            BirdSpecies.GreatCrestedGrebe or BirdSpecies.SlavonianGrebe or BirdSpecies.Moorhen or BirdSpecies.Whimbrel or BirdSpecies.YellowWagtail or BirdSpecies.CrestedTit or BirdSpecies.RockPipit or BirdSpecies.ArcticSkua => (1, 2),
            BirdSpecies.Coot => (2, 9), BirdSpecies.SandMartin => (3, 9), BirdSpecies.TreeSparrow => winter ? (4, 12) : (2, 6), BirdSpecies.Goldfinch => winter ? (3, 10) : (1, 3), BirdSpecies.Linnet => (2, 6), BirdSpecies.LongTailedTit => (5, 12),
            BirdSpecies.Razorbill => (1, 8), BirdSpecies.Shag => (1, 5), BirdSpecies.CommonScoter => winter ? (6, 25) : (2, 8), BirdSpecies.Teal => (2, 8), BirdSpecies.CommonTern => (2, 6),
            BirdSpecies.LesserBlackBackedGull => (1, 4), BirdSpecies.RockPtarmigan => winter ? (3, 10) : (1, 4), BirdSpecies.HazelGrouse => (1, 2), BirdSpecies.Dunlin => HabitatOf(s) == BirdHabitat.Mountain ? (1, 2) : (8, 30),
            BirdSpecies.CollaredDove => (1, 3), BirdSpecies.Rook => winter ? (5, 20) : (3, 12), BirdSpecies.Nutcracker => (1, 2), BirdSpecies.LaplandBunting => (1, 2), BirdSpecies.RedNeckedPhalarope => (1, 4),
            BirdSpecies.GreatBlackBackedGull => (1, 3),
            BirdSpecies.WoodPigeon => (1, 3),
            BirdSpecies.HouseMartin => (3, 8),
            BirdSpecies.Siskin => winter ? (5, 15) : (1, 3),
            BirdSpecies.Redpoll => winter ? (5, 18) : (1, 4),
            BirdSpecies.Yellowhammer => winter ? (3, 12) : (1, 2),
            BirdSpecies.Greenfinch => winter ? (1, 5) : (1, 3),
            BirdSpecies.BlueTit or BirdSpecies.WillowTit or BirdSpecies.Goldcrest => winter ? (1, 3) : (1, 2),
            BirdSpecies.Brambling or BirdSpecies.MeadowPipit => (1, 3),
            BirdSpecies.WillowWarbler or BirdSpecies.Blackbird or BirdSpecies.Wheatear => (1, 2),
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
            if (sp == BirdSpecies.Starling && Flocking(sp, s, local)) return (12, 40);
            if ((sp == BirdSpecies.Fieldfare || sp == BirdSpecies.Redwing) && Flocking(sp, s, local)) return (5, 20);
            if (sp == BirdSpecies.Brambling && HabitatOf(s) == BirdHabitat.Farm) return (8, 30);
            if (sp == BirdSpecies.MeadowPipit && Passage(sp, s, local, 0f, out bool off) && off) return (3, 12);
            if (sp == BirdSpecies.WoodPigeon && Passage(sp, s, local, 0f, out bool gone) && gone) return (4, 20);
            if (sp == BirdSpecies.GoldenPlover && HabitatOf(s) == BirdHabitat.Farm) return (5, 20);
            if (sp == BirdSpecies.Lapwing && local.Month >= 7) return (4, 15);
            if (sp == BirdSpecies.BlackGrouse && (local.Month == 4 || local.Month == 5)) return (4, 12);
            return GroupSize(sp, s, winter);
        }

        static BirdMode ModeOf(BirdSpecies sp, BirdHabitat h, float u, bool migrating) => sp switch
        {
            BirdSpecies.GreylagGoose => migrating && u < 0.35f ? BirdMode.Flying : h == BirdHabitat.Water ? BirdMode.Water : BirdMode.Ground,
            BirdSpecies.Crane => migrating && u < 0.4f ? BirdMode.Flying : BirdMode.Ground,
            BirdSpecies.WhooperSwan or BirdSpecies.Cormorant => BirdMode.Water,
            BirdSpecies.GreyHeron or BirdSpecies.BlackGrouse or BirdSpecies.Capercaillie or BirdSpecies.Ptarmigan or BirdSpecies.PtarmiganWhite
                or BirdSpecies.GoldenPlover or BirdSpecies.Oystercatcher => BirdMode.Ground,
            BirdSpecies.HoodedCrow => u < 0.7f ? BirdMode.Ground : u < 0.85f ? BirdMode.Perched : BirdMode.Flying,
            BirdSpecies.Pigeon => u < 0.85f ? BirdMode.Ground : BirdMode.Flying,
            BirdSpecies.Sparrow => u < 0.5f ? BirdMode.Ground : BirdMode.Perched,
            BirdSpecies.Tit => BirdMode.Perched,
            BirdSpecies.Gull when h == BirdHabitat.Forest => BirdMode.Flying,   // over a wood by the sea, not down in it
            BirdSpecies.Gull or BirdSpecies.CommonGull or BirdSpecies.GreatBlackBackedGull or BirdSpecies.BlackHeadedGull or BirdSpecies.LesserBlackBackedGull or BirdSpecies.GlaucousGull => h == BirdHabitat.Forest ? BirdMode.Flying : h == BirdHabitat.Water ? (u < 0.5f ? BirdMode.Water : BirdMode.Flying) : (u < 0.4f ? BirdMode.Ground : BirdMode.Flying),
            BirdSpecies.Kestrel => BirdMode.Hovering,
            BirdSpecies.Chaffinch => u < 0.3f ? BirdMode.Ground : BirdMode.Perched,
            BirdSpecies.Fieldfare => u < 0.7f ? BirdMode.Ground : BirdMode.Perched,
            BirdSpecies.Wagtail => BirdMode.Ground,
            BirdSpecies.Swallow => BirdMode.Flying,
            BirdSpecies.Magpie => u < 0.6f ? BirdMode.Ground : BirdMode.Perched,
            BirdSpecies.Mallard or BirdSpecies.Eider or BirdSpecies.LongTailedDuck or BirdSpecies.Goldeneye or BirdSpecies.BlackThroatedDiver => BirdMode.Water,
            BirdSpecies.Raven => u < 0.25f && h != BirdHabitat.Water ? BirdMode.Ground : u < 0.45f && h != BirdHabitat.Water ? BirdMode.Perched : BirdMode.Flying,
            BirdSpecies.Bullfinch => u < 0.45f ? BirdMode.Ground : BirdMode.Perched,   // seeds on the snow, under the feeders
            BirdSpecies.Waxwing => u < 0.6f ? BirdMode.Perched : BirdMode.Flying,   // the flock wheels from tree to tree
            BirdSpecies.SnowBunting => BirdMode.Ground,
            BirdSpecies.ArcticTern or BirdSpecies.Swift => BirdMode.Flying,
            BirdSpecies.Puffin => u < 0.6f ? BirdMode.Water : BirdMode.Flying,
            BirdSpecies.Kittiwake => h == BirdHabitat.Water && u < 0.3f ? BirdMode.Water : BirdMode.Flying,
            BirdSpecies.Starling => u < 0.55f ? BirdMode.Ground : u < 0.75f ? BirdMode.Perched : BirdMode.Flying,
            BirdSpecies.Lapwing => u < 0.7f ? BirdMode.Ground : BirdMode.Flying,
            BirdSpecies.Curlew => BirdMode.Ground,
            BirdSpecies.Redwing => u < 0.4f ? BirdMode.Ground : BirdMode.Perched,
            BirdSpecies.PinkFootedGoose => u < 0.4f ? BirdMode.Flying : BirdMode.Ground,
            BirdSpecies.WillowWarbler or BirdSpecies.Goldcrest or BirdSpecies.WillowTit or BirdSpecies.BlueTit or BirdSpecies.PiedFlycatcher => BirdMode.Perched,
            BirdSpecies.MeadowPipit or BirdSpecies.Wheatear or BirdSpecies.CommonSandpiper => BirdMode.Ground,
            BirdSpecies.HouseMartin => BirdMode.Flying,
            BirdSpecies.Blackbird => u < 0.7f ? BirdMode.Ground : BirdMode.Perched,
            BirdSpecies.Robin or BirdSpecies.Dunnock or BirdSpecies.Wren or BirdSpecies.Yellowhammer or BirdSpecies.Bluethroat => u < 0.5f ? BirdMode.Ground : BirdMode.Perched,
            BirdSpecies.SongThrush or BirdSpecies.Greenfinch or BirdSpecies.Redstart => u < 0.35f ? BirdMode.Ground : BirdMode.Perched,
            BirdSpecies.Brambling => h == BirdHabitat.Farm ? (u < 0.6f ? BirdMode.Ground : BirdMode.Flying) : BirdMode.Perched,
            BirdSpecies.Siskin or BirdSpecies.Redpoll => u < 0.75f ? BirdMode.Perched : BirdMode.Flying,
            BirdSpecies.WoodPigeon => u < 0.4f ? BirdMode.Ground : u < 0.7f ? BirdMode.Perched : BirdMode.Flying,
            BirdSpecies.Jackdaw => u < 0.65f ? BirdMode.Ground : BirdMode.Flying,
            BirdSpecies.Merganser or BirdSpecies.Goosander or BirdSpecies.VelvetScoter or BirdSpecies.TuftedDuck or BirdSpecies.Wigeon or BirdSpecies.BlackGuillemot or BirdSpecies.RedThroatedDiver
                or BirdSpecies.MuteSwan => BirdMode.Water,
            BirdSpecies.Guillemot => u < 0.75f ? BirdMode.Water : BirdMode.Flying,
            BirdSpecies.CanadaGoose or BirdSpecies.BarnacleGoose => h == BirdHabitat.Water ? BirdMode.Water : BirdMode.Ground,
            BirdSpecies.PurpleSandpiper or BirdSpecies.Turnstone or BirdSpecies.Dipper or BirdSpecies.Shelduck or BirdSpecies.Dotterel => BirdMode.Ground,
            BirdSpecies.Redshank => u < 0.75f ? BirdMode.Ground : BirdMode.Flying,
            BirdSpecies.Gannet or BirdSpecies.Osprey or BirdSpecies.CommonBuzzard => BirdMode.Flying,
            BirdSpecies.RoughLeggedBuzzard => u < 0.6f ? BirdMode.Hovering : BirdMode.Flying,
            BirdSpecies.LongTailedSkua => u < 0.35f ? BirdMode.Ground : BirdMode.Flying,
            BirdSpecies.Goshawk => u < 0.4f ? BirdMode.Perched : BirdMode.Flying,
            BirdSpecies.PygmyOwl => BirdMode.Perched,
            BirdSpecies.GreatGreyOwl or BirdSpecies.UralOwl or BirdSpecies.TengmalmsOwl or BirdSpecies.LongEaredOwl => u < 0.7f ? BirdMode.Perched : BirdMode.Flying,
            BirdSpecies.EagleOwl => u < 0.7f ? (h == BirdHabitat.Forest ? BirdMode.Perched : BirdMode.Ground) : BirdMode.Flying,   // on a rock where there is no wood
            BirdSpecies.SnowyOwl => u < 0.7f ? BirdMode.Ground : BirdMode.Flying,
            BirdSpecies.HenHarrier or BirdSpecies.Merlin or BirdSpecies.Gyrfalcon or BirdSpecies.Hobby => BirdMode.Flying,
            BirdSpecies.RingOuzel => u < 0.6f ? BirdMode.Ground : BirdMode.Perched,
            BirdSpecies.Jay => u < 0.3f ? BirdMode.Ground : u < 0.8f ? BirdMode.Perched : BirdMode.Flying,
            BirdSpecies.Crossbill or BirdSpecies.Cuckoo => u < 0.65f ? BirdMode.Perched : BirdMode.Flying,
            BirdSpecies.BlackWoodpecker or BirdSpecies.SpottedWoodpecker or BirdSpecies.SiberianJay or BirdSpecies.HawkOwl or BirdSpecies.Nuthatch => BirdMode.Perched,
            BirdSpecies.Shag or BirdSpecies.CommonScoter or BirdSpecies.Teal or BirdSpecies.RedNeckedPhalarope => BirdMode.Water,
            BirdSpecies.LittleAuk or BirdSpecies.KingEider or BirdSpecies.GreatNorthernDiver or BirdSpecies.GreatCrestedGrebe or BirdSpecies.SlavonianGrebe or BirdSpecies.Coot or BirdSpecies.Moorhen => BirdMode.Water,
            BirdSpecies.Fulmar => u < 0.2f ? BirdMode.Water : BirdMode.Flying,
            BirdSpecies.ArcticSkua or BirdSpecies.SandMartin or BirdSpecies.Woodcock or BirdSpecies.Peregrine => BirdMode.Flying,
            BirdSpecies.BrentGoose => u < 0.4f ? BirdMode.Flying : h == BirdHabitat.Water ? BirdMode.Water : BirdMode.Ground,
            BirdSpecies.RingedPlover or BirdSpecies.RockPipit or BirdSpecies.GreyWagtail or BirdSpecies.Greenshank or BirdSpecies.Whimbrel or BirdSpecies.YellowWagtail => BirdMode.Ground,
            BirdSpecies.Snipe => u < 0.75f ? BirdMode.Flying : BirdMode.Ground,
            BirdSpecies.ShortEaredOwl => u < 0.2f ? BirdMode.Ground : BirdMode.Flying,
            BirdSpecies.GreenWoodpecker or BirdSpecies.ReedBunting or BirdSpecies.Whinchat or BirdSpecies.TreeSparrow => u < 0.5f ? BirdMode.Ground : BirdMode.Perched,
            BirdSpecies.Goldfinch or BirdSpecies.Linnet => u < 0.35f ? BirdMode.Ground : u < 0.75f ? BirdMode.Perched : BirdMode.Flying,
            BirdSpecies.LongTailedTit => u < 0.8f ? BirdMode.Perched : BirdMode.Flying,
            BirdSpecies.GreatGreyShrike or BirdSpecies.CrestedTit or BirdSpecies.Blackcap or BirdSpecies.SpottedFlycatcher => BirdMode.Perched,
            BirdSpecies.Razorbill => u < 0.75f ? BirdMode.Water : BirdMode.Flying,
            BirdSpecies.CommonTern => BirdMode.Flying,
            BirdSpecies.RockPtarmigan or BirdSpecies.HazelGrouse or BirdSpecies.Dunlin or BirdSpecies.LaplandBunting => BirdMode.Ground,
            BirdSpecies.CollaredDove => u < 0.4f ? BirdMode.Ground : u < 0.85f ? BirdMode.Perched : BirdMode.Flying,
            BirdSpecies.Rook => u < 0.7f ? BirdMode.Ground : BirdMode.Flying,
            BirdSpecies.Sparrowhawk => u < 0.25f ? BirdMode.Perched : BirdMode.Flying,
            BirdSpecies.TawnyOwl or BirdSpecies.Treecreeper => BirdMode.Perched,
            BirdSpecies.Nutcracker => u < 0.25f ? BirdMode.Ground : u < 0.8f ? BirdMode.Perched : BirdMode.Flying,
            BirdSpecies.Skylark => u < 0.55f ? BirdMode.Hovering : BirdMode.Ground,   // the song flight, high over the field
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
        /// Some groups then turn out to be a common bird that lives beside the host (<see cref="KinFor"/>), in the same place, with its own ways and numbers;
        /// the rest are where they were before there were common birds (<paramref name="shared"/> false: all of them, for the tests).
        /// </summary>
        public static void PlanCell(long cx, long cy, in BirdSite site, DateTime local, float density, List<BirdGroup> output, bool shared = true)
        {
            var h = HabitatOf(site);
            bool winter = Winter(site, local);
            ulong seed = CellSeed(cx, cy, Day(local));
            for (int k = 0; k < SpeciesCount; k++)
            {
                var sp = (BirdSpecies)k;
                if (Eagle(sp) || ModelOnly(sp)) continue;   // PlanEagle
                float lambda = HostRate(sp, site, local) * CellKm2 * density * NatureReserve.Factor(site.Reserve, Guild(sp));
                if (lambda <= 0f) continue;
                var r = new RallyRandom(seed).Fork((ulong)k + 1);
                int n = Poisson(ref r, lambda);
                if (n == 0) continue;
                bool migrating = Migrating(sp, site, local);
                for (int i = 0; i < n; i++)
                {
                    var mode = ModeOf(sp, h, r.NextFloat(), migrating);
                    float u = r.NextFloat(), v = r.NextFloat();
                    var (lo, hi) = PlannedSize(sp, mode, site, local, winter);
                    var g = new BirdGroup
                    {
                        Species = sp, Mode = mode, U = u, V = v,
                        Count = (byte)r.Range(lo, hi + 1), Wake = r.NextFloat(), Seed = r.NextU64(),
                    };
                    var kin = shared ? KinFor(sp, site, h, winter, local, g.Seed) : sp;
                    if (kin != sp)
                    {
                        var kr = new RallyRandom(Hash(g.Seed, (ulong)kin));
                        g.Species = kin; g.Mode = ModeOf(kin, h, kr.NextFloat(), false);
                        (lo, hi) = PlannedSize(kin, g.Mode, site, local, winter);
                        g.Count = (byte)kr.Range(lo, hi + 1);
                    }
                    output.Add(g);
                }
            }
            PlanPlace(seed, site, local, density, output);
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
