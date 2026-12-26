using System;
using System.Collections.Generic;
using Rally.Core;
using Unity.Mathematics;
using static Rally.World.BirdSpecies;

namespace Rally.World
{
    /// <summary>
    /// A public bird watching site (owner 2026-12-25: "top 25 bird watching sites ... make sure there good number of suitable species there"): the place on the road it is seen
    /// from (birdsites.json's <c>see</c>) and its species, each with a digit a month, January first: 0 not there, 9 the most of it.
    /// </summary>
    public sealed class BirdPlace
    {
        public readonly string Id;
        public readonly double Lat, Lon;
        public readonly (BirdSpecies Species, string Months)[] Birds;
        public BirdPlace(string id, double lat, double lon, params (BirdSpecies, string)[] birds) { Id = id; Lat = lat; Lon = lon; Birds = birds; }
    }

    /// <summary>
    /// More birds, of the site's own species, round the 25 bird watching sites: groups of their own on top of the ordinary rates, which stay as they are. The digits are the
    /// species' share of all bird records within 3 km of the site that month, 2010 to 2026 (GBIF.org, mostly Artsobservasjoner; about 7 per mille a step, birds of prey and owls
    /// left out on purpose), so a species is there in its months only, and the site is quiet when it is quiet out there.
    /// </summary>
    public static partial class BirdRules
    {
        /// <summary>How far a site reaches (m), and its groups per km² of the ground or water a species uses, for each step of its digit.</summary>
        public const float PlaceRadius = 1500f, PlaceStep = 1f;

        public static readonly BirdPlace[] Places =
        {
            new BirdPlace("ostensjovannet", 59.89346, 10.83286,
                (Coot, "465333434455"), (Mallard, "354434433445"), (GreylagGoose, "455333433335"), (MuteSwan, "235333434454"), (BarnacleGoose, "444322233445"), (CanadaGoose, "235433433333"),
                (Goldeneye, "134423333343"), (GreatCrestedGrebe, "003433444430"), (Moorhen, "001432434431"), (TuftedDuck, "114433333332"), (BlackHeadedGull, "003434421100"), (Teal, "001211123320"),
                (Wigeon, "112200013321"), (ReedBunting, "001222111100"), (GreyHeron, "000000111221"), (Goosander, "002200000020"), (CommonSandpiper, "000021110000"), (MeadowPipit, "000110002100"),
                (WhooperSwan, "001000000010"), (CommonTern, "000011100000")),
            new BirdPlace("oyeren", 59.91391, 11.13099,
                (Mallard, "079845678999"), (WhooperSwan, "038000000598"), (Teal, "003843466940"), (Goldeneye, "257400002688"), (GreylagGoose, "005320697600"), (MuteSwan, "035433224675"),
                (GreyHeron, "005334565300"), (CommonTern, "000035720000"), (Greenshank, "000250652000"), (CanadaGoose, "005100022462"), (Wigeon, "002201214630"), (Goosander, "035210000342"),
                (Oystercatcher, "002432410000"), (BlackHeadedGull, "003423322100"), (CommonSandpiper, "000031430000"), (Crane, "001222253000"), (BarnacleGoose, "000000034100"), (Dunlin, "000010332000"),
                (ReedBunting, "001223101000"), (Curlew, "000520100000"), (Lapwing, "002321110000")),
            new BirdPlace("ora", 59.18962, 10.98692,
                (Mallard, "565333333466"), (TuftedDuck, "464320000357"), (Goldeneye, "575322322345"), (WhooperSwan, "551000000036"), (MuteSwan, "464323333344"), (Teal, "013423333552"),
                (GreylagGoose, "046334223320"), (Cormorant, "343222222344"), (Greenshank, "000132442000"), (Shelduck, "025333221000"), (Goosander, "343210101234"), (GreyHeron, "221012333443"),
                (Dunlin, "000031235200"), (BlackHeadedGull, "015323321220"), (Curlew, "001522222000"), (CommonScoter, "220000000143"), (Oystercatcher, "004323310000"), (Wigeon, "000112123420"),
                (Redshank, "000243231000"), (RingedPlover, "002232133000")),
            new BirdPlace("ilene", 59.27646, 10.39099,
                (GreylagGoose, "045444555620"), (BarnacleGoose, "002433345500"), (Greenshank, "000031564200"), (Skylark, "036433202200"), (TuftedDuck, "033200100355"), (Shelduck, "014344421000"),
                (Mallard, "144322222344"), (Goldeneye, "124212322344"), (Wigeon, "000111012443"), (MuteSwan, "123223322343"), (PinkFootedGoose, "003410002310"), (CommonSandpiper, "000032430000"),
                (GreyHeron, "011112332342"), (Eider, "001233322210"), (Oystercatcher, "003333310000"), (Lapwing, "004321121100"), (Cormorant, "013222322331"), (BlackHeadedGull, "003323322321"),
                (Goosander, "133100000013"), (Teal, "002311122221"), (Redshank, "000131220000")),
            new BirdPlace("molen", 58.97631, 9.83205,
                (VelvetScoter, "775322222347"), (Goldeneye, "664200000135"), (Eider, "665434333345"), (RockPipit, "554200012245"), (Cormorant, "554323333345"), (Merganser, "553323322334"),
                (Mallard, "553222222234"), (CommonScoter, "543211111344"), (Oystercatcher, "015434432211"), (RingedPlover, "025334442000"), (GreylagGoose, "044333222200"), (Linnet, "001434322100"),
                (Skylark, "034323211200"), (Shelduck, "024322100000"), (Shag, "332100001123"), (MuteSwan, "243211000001"), (Dunlin, "000010243100"), (BlackHeadedGull, "002322321100"),
                (Wheatear, "000232221000"), (MeadowPipit, "101210113222")),
            new BirdPlace("akersvika", 60.79293, 11.09969,
                (Mallard, "237755587895"), (Goosander, "237542233476"), (Goldeneye, "006633244660"), (CanadaGoose, "003224465560"), (BlackHeadedGull, "005534532210"), (Teal, "003531145520"),
                (CommonSandpiper, "000063430000"), (WhooperSwan, "003100003450"), (CommonTern, "000044510000"), (Wigeon, "002322234520"), (GreyHeron, "000002443210"), (PinkFootedGoose, "004300003530"),
                (MuteSwan, "002223234420"), (Oystercatcher, "002533310000"), (Greenshank, "000152210000"), (GreylagGoose, "002310024320"), (Lapwing, "002332211000"), (TuftedDuck, "001320111210"),
                (Moorhen, "000112232100"), (BarnacleGoose, "001111022200")),
            new BirdPlace("dokkadeltaet", 60.79023, 10.14751,
                (Goldeneye, "009704999990"), (WhooperSwan, "009400006990"), (GreatCrestedGrebe, "003654999900"), (Mallard, "009733678990"), (TuftedDuck, "000430346990"), (CanadaGoose, "008545944590"),
                (SlavonianGrebe, "000330278630"), (Goosander, "005530211360"), (MuteSwan, "003333556550"), (Wigeon, "000430025630"), (Teal, "001630134400"), (PinkFootedGoose, "007320002000"),
                (Crane, "003531032000"), (CommonSandpiper, "000032430000"), (BlackThroatedDiver, "000231332100"), (GreylagGoose, "002420000000"), (GreyHeron, "001100242000"), (Greenshank, "000140021000"),
                (BlackHeadedGull, "001222100000"), (Curlew, "000410000000")),
            new BirdPlace("fokstumyra", 62.1188, 9.27691,
                (Bluethroat, "000089990000"), (Crane, "000977894000"), (MeadowPipit, "000245899000"), (WhooperSwan, "000445589000"), (ReedBunting, "000568897000"), (Goldeneye, "000000029600"),
                (TuftedDuck, "000052037300"), (YellowWagtail, "000036540000"), (Snipe, "000444212100"), (ArcticTern, "000024400000"), (BlackThroatedDiver, "000033342000"), (Curlew, "000523100000"),
                (Wigeon, "000031125100"), (Mallard, "000231113200"), (Whimbrel, "000132100000"), (GreyHeron, "000000131000"), (SlavonianGrebe, "000141110000"), (GoldenPlover, "000141000000"),
                (Redshank, "000022100000"), (Teal, "000131100000")),
            new BirdPlace("hardangervidda", 60.40089, 7.6158,
                (GoldenPlover, "000099960000"), (Wheatear, "000099940000"), (RingedPlover, "000097900000"), (MeadowPipit, "000099900000"), (Redshank, "000099940000"), (Dunlin, "000099800000"),
                (Dotterel, "000069400000"), (LaplandBunting, "000003200000"), (Teal, "000032110000"), (ReedBunting, "000022200000"), (CommonSandpiper, "000022110000"), (Crane, "000002110000"),
                (Snipe, "000002000000"), (Goosander, "000022000000"), (Bluethroat, "000003000000"), (TuftedDuck, "000002000000")),
            new BirdPlace("lista", 58.1093, 6.56924,
                (Goldeneye, "785200000037"), (Eider, "765335422345"), (Mallard, "675324222335"), (LongTailedDuck, "453100000124"), (CommonScoter, "432212111234"), (Wheatear, "000344332100"),
                (Lapwing, "024333210000"), (Skylark, "024333212210"), (Shelduck, "014334210000"), (Cormorant, "334323322223"), (GreyHeron, "332101222223"), (MeadowPipit, "222333223323"),
                (Merganser, "332211101123"), (Oystercatcher, "003223321000"), (MuteSwan, "342211110013"), (RockPipit, "223211212223"), (Goosander, "331000000002"), (Linnet, "001322322100"),
                (GreylagGoose, "013212121100"), (Dunlin, "000011232100"), (Redshank, "000122231000"), (RingedPlover, "002111222000"), (GreatNorthernDiver, "222110000112")),
            new BirdPlace("orrevatnet", 58.73714, 5.5558,
                (GreylagGoose, "669522233334"), (WhooperSwan, "662000000257"), (Lapwing, "037444322332"), (RingedPlover, "013234442100"), (Dunlin, "000023543100"), (Skylark, "225333203221"),
                (Greenshank, "000011450000"), (Curlew, "003324331000"), (PinkFootedGoose, "433200001333"), (Oystercatcher, "003333310000"), (Shelduck, "003333210000"), (Wigeon, "243211101222"),
                (TuftedDuck, "233321222222"), (Goldeneye, "333212222222"), (BlackHeadedGull, "002223310000"), (Redshank, "000233330000"), (Mallard, "233222221222"), (BarnacleGoose, "222223111322"),
                (SandMartin, "000122321000"), (MeadowPipit, "211212113222")),
            new BirdPlace("revtangen", 58.75297, 5.49524,
                (Dunlin, "001045665431"), (RingedPlover, "025335553200"), (Oystercatcher, "036335432100"), (LongTailedDuck, "455320000234"), (RockPipit, "435100002335"), (Turnstone, "222333453223"),
                (Eider, "444224422223"), (Redshank, "000323452000"), (GreatNorthernDiver, "233431000122"), (Merganser, "443223322223"), (WhooperSwan, "431000000024"), (Shag, "343223322222"),
                (CommonScoter, "333333211333"), (Gannet, "112233333322"), (PurpleSandpiper, "332110010233"), (Skylark, "135322202111"), (BlackGuillemot, "243322221222"), (GreylagGoose, "324100010002"),
                (MeadowPipit, "312323212223"), (Mallard, "332111111122")),
            new BirdPlace("herdla", 60.5738, 4.95109,
                (VelvetScoter, "675420002366"), (Lapwing, "026557520000"), (Merganser, "565433422355"), (Goldeneye, "563000000034"), (Oystercatcher, "006445531000"), (GreylagGoose, "556443453355"),
                (RingedPlover, "005455554200"), (Redshank, "000346631000"), (Mallard, "564334323345"), (LongTailedDuck, "554200000245"), (Cormorant, "553201343345"), (RockPipit, "554200122345"),
                (Eider, "453232323344"), (Dunlin, "101033355310"), (Wheatear, "000344432100"), (GoldenPlover, "002431244200"), (MeadowPipit, "101434443322"), (Skylark, "024334322321"),
                (CommonScoter, "322111111344"), (Shelduck, "003432010000"), (Curlew, "122312342011")),
            new BirdPlace("runde", 62.40733, 5.61814,
                (Gannet, "004677999000"), (Puffin, "000567940000"), (Shag, "022555665000"), (Oystercatcher, "015545552000"), (MeadowPipit, "000345446000"), (RockPipit, "011444455000"),
                (Wheatear, "000455333000"), (Razorbill, "000345500000"), (Shelduck, "002544320000"), (Guillemot, "000234510000"), (Curlew, "342310025200"), (Mallard, "011323234110"),
                (Kittiwake, "001233332000"), (Skylark, "000233101000"), (GreylagGoose, "001321230000"), (Snipe, "000222113000"), (GreyHeron, "111222232000"), (BlackGuillemot, "000122210000"),
                (CommonSandpiper, "000022111000"), (Cormorant, "001211112000"), (Fulmar, "001112111000")),
            new BirdPlace("giske", 62.51067, 6.04215,
                (Shelduck, "067769743302"), (Curlew, "565557432468"), (RingedPlover, "003245687400"), (Dunlin, "020033588532"), (Oystercatcher, "038666630000"), (GreatNorthernDiver, "345752000067"),
                (GreylagGoose, "457544442356"), (Mallard, "554323223465"), (RockPipit, "566322223433"), (LongTailedDuck, "455400000364"), (WhooperSwan, "642000000024"), (Wigeon, "454212002455"),
                (Redshank, "432232443355"), (Eider, "223235631232"), (Skylark, "003445312200"), (BlackHeadedGull, "234554410002"), (PurpleSandpiper, "441000000344"), (CommonScoter, "343341000353"),
                (Teal, "444321012334"), (Lapwing, "003434200001"), (GoldenPlover, "000221133201"), (Turnstone, "221000133112")),
            new BirdPlace("gaulosen", 63.33657, 10.22039,
                (Goldeneye, "999644335689"), (WhooperSwan, "999000000039"), (Mallard, "799756445677"), (CommonScoter, "775000000388"), (Oystercatcher, "009546543000"), (GreylagGoose, "000300047742"),
                (Merganser, "464222324465"), (Wigeon, "234434214652"), (Teal, "002644224320"), (VelvetScoter, "442010000245"), (Curlew, "000644310000"), (Greenshank, "000052441000"),
                (RingedPlover, "000233454000"), (Dunlin, "000010354200"), (Redshank, "000042440000"), (CommonSandpiper, "000043341000"), (GreyHeron, "222100244333"), (BlackHeadedGull, "002323433310"),
                (Eider, "221001012243"), (CanadaGoose, "222100010004"), (PinkFootedGoose, "001320002321")),
            new BirdPlace("orland", 63.67963, 9.57445,
                (WhooperSwan, "996000000479"), (GreylagGoose, "339900245555"), (Skylark, "009867622200"), (Shelduck, "006556443220"), (Dunlin, "553010366433"), (Goldeneye, "675000000345"),
                (Curlew, "555445544565"), (RingedPlover, "003344575000"), (MeadowPipit, "000455534200"), (Linnet, "000444643100"), (Merganser, "354433533344"), (Redshank, "553222353343"),
                (Mallard, "444435222344"), (Oystercatcher, "015334320000"), (PurpleSandpiper, "443100000133"), (ReedBunting, "000244312000"), (CanadaGoose, "343000000113"), (Turnstone, "442000010233"),
                (BlackHeadedGull, "420112211333"), (Crane, "000343234100"), (Lapwing, "003342000110"), (PinkFootedGoose, "102500000223"), (GoldenPlover, "000220143100")),
            new BirdPlace("tautra", 63.5738, 10.6272,
                (Shelduck, "006679964000"), (VelvetScoter, "998402203568"), (Eider, "897488434567"), (GreylagGoose, "003986445400"), (Cormorant, "975000023457"), (Merganser, "665322223355"),
                (Oystercatcher, "008444343200"), (LongTailedDuck, "664000000355"), (Goldeneye, "654100234234"), (GreyHeron, "544222345555"), (Redshank, "221044561111"), (Dunlin, "000000375200"),
                (RingedPlover, "001202474000"), (BlackGuillemot, "355422222443"), (Lapwing, "003545200000"), (Mallard, "444444222342"), (Wigeon, "000354221210"), (Curlew, "000323344410"),
                (Teal, "000344332200"), (BlackHeadedGull, "001333400000")),
            new BirdPlace("skogvoll", 69.16468, 15.81627,
                (WhooperSwan, "000005990000"), (Merganser, "080003730000"), (BlackThroatedDiver, "000053850000"), (ArcticSkua, "000065640000"), (GreylagGoose, "000025650000"), (Eider, "050022710000"),
                (Mallard, "064221011000"), (BlackHeadedGull, "000045200000"), (ArcticTern, "000025400000"), (Oystercatcher, "000012520000"), (Redshank, "000032410000"), (Curlew, "000023240000"),
                (GoldenPlover, "000033330000"), (Whimbrel, "000041140000"), (Wigeon, "000021500000"), (MeadowPipit, "000020510000"), (Cormorant, "050010200000"), (GreyHeron, "010002420000"),
                (MuteSwan, "130000100000"), (PurpleSandpiper, "050000000000"), (PinkFootedGoose, "000041000000"), (BarnacleGoose, "000030000000")),
            new BirdPlace("stabbursnes", 70.18068, 24.91166,
                (GreylagGoose, "000979696000"), (Shelduck, "000958964000"), (Crane, "000845779000"), (Curlew, "000945620000"), (Mallard, "000932000000"), (BlackHeadedGull, "000634622000"),
                (MeadowPipit, "000000249000"), (Wigeon, "000255344200"), (Oystercatcher, "000433521000"), (RingedPlover, "000023362000"), (Lapwing, "000732200000"), (Dunlin, "000032062000"),
                (WhooperSwan, "000800000000"), (Teal, "000044121000"), (ReedBunting, "000000026000"), (Eider, "000101311200"), (Goosander, "000122322100"), (LongTailedDuck, "000000000400"),
                (Redshank, "000021210000"), (Bluethroat, "000011221000")),
            new BirdPlace("slettnes", 71.08855, 28.21797,
                (ArcticSkua, "000569990000"), (Kittiwake, "022633465000"), (RedThroatedDiver, "000553532000"), (LongTailedDuck, "022643314000"), (Gannet, "011543445000"), (Puffin, "000832202000"),
                (Razorbill, "000743202000"), (BlackGuillemot, "011233444000"), (Eider, "022622224000"), (GlaucousGull, "022740000000"), (KingEider, "222640000000"), (LaplandBunting, "000024520000"),
                (Cormorant, "011423433000"), (CommonScoter, "100540000000"), (Fulmar, "011432234000"), (Wheatear, "000013530000"), (Shag, "011522332000"), (RingedPlover, "000013430000"),
                (MeadowPipit, "000023330000"), (LongTailedSkua, "000034220000")),
            new BirdPlace("nesseby", 70.14545, 28.86145,
                (PurpleSandpiper, "079900000400"), (Oystercatcher, "002977730000"), (Merganser, "059943000300"), (Mallard, "069702004300"), (Shelduck, "000946600000"), (Eider, "025756830200"),
                (RingedPlover, "000077763000"), (Dunlin, "000075473200"), (GreylagGoose, "000554443000"), (LongTailedDuck, "037310000300"), (Redshank, "000054420000"), (BlackGuillemot, "026422200200"),
                (MeadowPipit, "000011247000"), (ArcticSkua, "000044521000"), (Kittiwake, "006323300200"), (Goosander, "000034422100"), (ReedBunting, "000000046000"), (BlackHeadedGull, "001412113300"),
                (Bluethroat, "000000054000"), (Cormorant, "013322212210")),
            new BirdPlace("ekkeroy", 70.07078, 30.10348,
                (PurpleSandpiper, "009970003500"), (Kittiwake, "009976850000"), (Eider, "009703554300"), (RingedPlover, "000046469000"), (BlackGuillemot, "007755640200"), (Oystercatcher, "000856654000"),
                (Merganser, "006942204200"), (Dunlin, "000054268000"), (ArcticSkua, "000056763000"), (SnowBunting, "003900000000"), (Shag, "015542332200"), (ArcticTern, "000045530000"),
                (Redshank, "000044520000"), (Goosander, "000024442100"), (Wheatear, "000034530000"), (LongTailedDuck, "027322000200"), (KingEider, "007300000000"), (Cormorant, "004421230200"),
                (MeadowPipit, "000033342000"), (Turnstone, "000033331000")),
            new BirdPlace("vardo", 70.37933, 31.11733,
                (Eider, "999755666955"), (GlaucousGull, "998800000064"), (LongTailedDuck, "996300000042"), (KingEider, "698400000000"), (Kittiwake, "459867763022"), (Shag, "379966763200"),
                (PurpleSandpiper, "576642002344"), (Guillemot, "037656630000"), (Puffin, "006756640000"), (BlackGuillemot, "567645663342"), (Razorbill, "015555630000"), (GreylagGoose, "000243266000"),
                (Goosander, "000003355400"), (ArcticSkua, "000034552000"), (ArcticTern, "000024542000"), (Oystercatcher, "000434430000"), (Cormorant, "444322232211"), (MeadowPipit, "000033434000"),
                (Mallard, "542100001000"), (RockPipit, "000323214000"), (Turnstone, "000010010000")),
            new BirdPlace("pasvik", 69.41648, 29.94344,
                (WhooperSwan, "000954007820"), (Crane, "000330289000"), (Goldeneye, "000355436900"), (ReedBunting, "000044469000"), (Wigeon, "000055566400"), (YellowWagtail, "000034670000"),
                (Mallard, "000544434200"), (Teal, "000044353200"), (TuftedDuck, "000035312400"), (SandMartin, "000000272000"), (MeadowPipit, "000012235000"), (Greenshank, "000032210000"),
                (ArcticTern, "000023410000"), (GoldenPlover, "000242200000"), (Goosander, "000122233200"), (BlackThroatedDiver, "000022231000"), (Snipe, "000023100000"), (SnowBunting, "000500000000"),
                (RedThroatedDiver, "000011120000"), (Lapwing, "000310000000")),
        };

        /// <summary>The bird watching site a place belongs to, and how near: 12 at its viewpoint (a duck is seen from the car to 100 m or so, a small bird to 50), 2 at 200 m, 1 at 500 m, 0.3 at its edge; null: none.</summary>
        public static BirdPlace PlaceAt(double lat, double lon, out float near)
        {
            foreach (var p in Places)
            {
                double y = (lat - p.Lat) * 111200.0, x = (lon - p.Lon) * 111200.0 * math.cos(math.radians(p.Lat)), d2 = x * x + y * y;
                if (d2 > PlaceRadius * PlaceRadius) continue;
                float d = (float)math.sqrt(d2);
                near = d < 200f ? math.lerp(12f, 2f, d / 200f) : d < 500f ? math.lerp(2f, 1f, (d - 200f) / 300f) : math.lerp(1f, 0.3f, (d - 500f) / (PlaceRadius - 500f));
                return p;
            }
            near = 0f;
            return null;
        }

        /// <summary>A site's digit on a day: from the middle of one month to the middle of the next, and nothing in a month with a 0.</summary>
        static float MonthStep(string months, DateTime local)
        {
            int m = local.Month - 1, own = months[m] - '0';
            if (own == 0) return 0f;
            float d = (local.Day - 0.5f) / DateTime.DaysInMonth(local.Year, local.Month) - 0.5f;
            return math.lerp(own, months[(m + (d < 0f ? 11 : 1)) % 12] - '0', math.abs(d));
        }

        /// <summary>The waders and terns that feed along the water's edge, though some of them nest and rest on open ground too.</summary>
        public static bool Wader(BirdSpecies s) => Shore(s) || Tern(s) || s == Redshank || s == Dunlin || s == Curlew || s == Whimbrel;

        /// <summary>How much of a cell a species can use, the water and its edge counted twice: they are a part of what one sees and the best of the site.</summary>
        static float Room(BirdSpecies s, in BirdSite site, BirdHabitat h)
        {
            float land = h == BirdHabitat.Water || h == BirdHabitat.City ? 0f : 1f, open = h == BirdHabitat.Forest || h == BirdHabitat.Town ? 0.2f * land : land;
            bool edge = site.WaterShare > 0f && site.WaterShare < 1f;
            if (Wader(s)) return edge ? 2f : s == Curlew || s == Whimbrel || !Shore(s) && !Tern(s) && site.SeaM >= FarSea ? 0.5f * open : 0f;   // dunlins and redshanks on the bogs of the fell, not on a field by the sea
            if (s == PinkFootedGoose) return open;
            if (Vee(s) && s != Crane || s == CanadaGoose || s == BarnacleGoose || s == MuteSwan) return s == WhooperSwan || s == MuteSwan ? 2f * site.WaterShare : math.max(2f * site.WaterShare, open);
            if (LakeOnly(s)) return 2f * (site.WaterShare - site.SeaShare);
            if (FreshWater(s) && s != BlackHeadedGull) return 2f * site.WaterShare;
            if (Swimmer(s) || OverWater(s) || s == Cormorant || s == Shag || s == GlaucousGull) return 2f * site.SeaShare;
            return s == BlackHeadedGull || s == ArcticSkua ? 1f : s == ReedBunting || s == Bluethroat ? land : open;
        }

        /// <summary>Groups per km² that a bird watching site adds to a species' own (<see cref="Rate"/>); 0 outside the sites.</summary>
        public static float PlaceRate(BirdSpecies sp, in BirdSite s, DateTime local)
        {
            var p = PlaceAt(s.Lat, s.Lon, out float near);
            if (p != null)
                foreach (var (species, months) in p.Birds)
                    if (species == sp) return PlaceStep * near * MonthStep(months, local) * Room(sp, s, HabitatOf(s));
            return 0f;
        }

        /// <summary>The groups a bird watching site adds to a cell, from random numbers of their own: the others stay where they were.</summary>
        static void PlanPlace(ulong seed, in BirdSite s, DateTime local, float density, List<BirdGroup> output)
        {
            var p = PlaceAt(s.Lat, s.Lon, out float near);
            if (p == null) return;
            var h = HabitatOf(s);
            bool winter = Winter(s, local);
            foreach (var (sp, months) in p.Birds)
            {
                float lambda = PlaceStep * near * MonthStep(months, local) * Room(sp, s, h) * CellKm2 * density;
                if (lambda <= 0f) continue;
                var r = new RallyRandom(seed).Fork(0xB15D000UL + (ulong)sp);
                for (int n = Poisson(ref r, lambda); n > 0; n--)
                {
                    var mode = ModeOf(sp, h, r.NextFloat(), false);
                    float u = r.NextFloat(), v = r.NextFloat();
                    var (lo, hi) = PlannedSize(sp, mode, s, local, winter);
                    output.Add(new BirdGroup { Species = sp, Mode = mode, U = u, V = v, Count = (byte)r.Range(lo, hi + 1), Wake = r.NextFloat(), Seed = r.NextU64(), Place = true });
                }
            }
        }
    }
}
