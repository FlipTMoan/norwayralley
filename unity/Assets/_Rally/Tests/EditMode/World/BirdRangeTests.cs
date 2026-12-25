using System;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using Rally.World;

namespace Rally.Tests.World
{
    /// <summary>
    /// Where and when the birds are (owner 2026-12-25: "Make sure other species are distributed approximately correctly according to season"): the rules held against a table of 148
    /// species, 15 parts of the country and 12 months. The table is made from counts at GBIF.org (occurrences of birds in Norway 2010-2026 by month and box, 25 December 2026; mostly
    /// Artsobservasjoner / Artsdatabanken, CC BY 4.0, with eBird, Fuglevennen.no and others): a species' share of all bird records there and then, so that it does not matter how
    /// many people looked. Against the eighth highest cell of the species: x a quarter or more (the bird must be there), . under 1.5 % (it must be all but gone), - between, or
    /// too few records. Known differences are let be: m on record but not in the game (a box with more kinds of country than the places here, a few birds on passage), g in the
    /// game but hardly on record (shy birds, few watchers). The owls and eagles have tests of their own; the gyrfalcon's records are blurred or held back.
    /// </summary>
    public class BirdRangeTests
    {
        static readonly string[] Regions = { "Oslofjord", "Hedmark", "Dovre", "Hardangervidda", "Sørlandet", "Jæren", "Vestlandet", "Møre", "Trøndelag", "Helgeland", "Lofoten", "Tromsø", "inner Finnmark", "Varanger", "Pasvik" };

        /// <summary>Two or three places a region: latitude, longitude, height, distance to the sea, and the kinds of country there (<see cref="Site"/>).</summary>
        static readonly (int region, double lat, double lon, float ground, float sea, string land)[] Places =
        {
            (0, 59.92, 10.75, 60, 2000, "CWTFOLRSHfZ"), /* Oslo */ (0, 59.25, 11.0, 30, 3000, "WTFOLRSHfZ"), /* Ostfold */ (1, 61.3, 12.26, 450, 5000, "WTFOBUMLRl"), /* Trysil */
            (1, 60.8, 11.1, 180, 5000, "WTFOLR"), /* Hamar */ (-1, 61.12, 10.45, 250, 5000, "WTFOBUMLRl"), /* Lillehammer */ (2, 62.2, 9.55, 900, 5000, "TFBUMlR"), /* Dovre */
            (2, 62.07, 9.12, 650, 5000, "WTFOR"), /* Dombaas */ (3, 60.53, 8.2, 790, 5000, "WTFOR"), /* Geilo */ (3, 60.47, 7.07, 20, 5000, "WTFOR"), /* Eidfjord */
            (3, 60.4, 8.0, 1000, 5000, "TFBUMlR"), /* Hardangervidda */ (4, 58.15, 8.0, 20, 2000, "CWTFOLRSHfZ"), /* Kristiansand */ (-1, 58.9, 7.8, 300, 5000, "WTFOBUMLR"), /* Setesdal */
            (5, 58.75, 5.65, 25, 2500, "CTFOLRSHfZ"), /* Jaeren */ (6, 60.38, 5.33, 40, 2000, "CWTFOLRSHfZ"), /* Bergen */ (-1, 61.23, 7.1, 60, 5000, "WTFOBUMLRl"), /* Sogndal */
            (7, 62.4, 5.62, 20, 200, "FOSHfZ"), /* Runde */ (7, 62.47, 6.2, 20, 1000, "CWTFOLRSHfZ"), /* Alesund */ (8, 63.42, 10.4, 60, 2000, "CWTFOLRSHfZ"), /* Trondheim */
            (8, 64.0, 11.5, 40, 3000, "WTFOBUMLRSHfZ"), /* Steinkjer */ (9, 65.47, 12.2, 15, 1000, "WTFOLRSHfZ"), /* Bronnoysund */ (9, 67.28, 14.4, 20, 1500, "CWTFOBMLRSHfZ"), /* Bodo */
            (10, 68.15, 14.2, 10, 800, "TFOBMLRSHfZ"), /* Lofoten */ (10, 67.66, 12.66, 10, 200, "OSHfZ"), /* Vaeroy */ (11, 69.65, 18.96, 30, 1000, "CWTFOBUMLRSHfZl"), /* Tromso */
            (-1, 69.97, 23.27, 40, 2000, "WTFOBMLRSHfZ"), /* Alta */ (12, 69.47, 25.5, 150, 5000, "WTFOBUMLRl"), /* Karasjok */ (13, 70.37, 31.1, 20, 400, "OSHfZM"), /* Vardo */
            (13, 70.07, 29.75, 30, 1500, "TFOBMLRSHfZ"), /* Vadso */ (14, 69.3, 29.3, 60, 5000, "WTFOLR"), /* Pasvik */
        };

        static BirdSite Site(double lat, double lon, float ground, float sea, char land)
        {
            float line = (float)Math.Min(1200, Math.Max(300, 1100 - 75 * (lat - 61)));
            var s = new BirdSite { Lat = lat, Lon = lon, GroundM = ground, SeaM = sea, Forest = 0.1f, TreeLineM = line };
            if ("BUMLlR".IndexOf(land) >= 0) s.SeaM = Math.Max(sea, 2000f);
            switch (land)
            {
                case 'C': s.Houses = 12; s.HousesAround = 90; s.BuiltShare = 0.35f; s.SeaM = Math.Min(sea, 1200f); break;   // city
                case 'W': s.Forest = 0.65f; break;                                                                    // wood
                case 'T': s.Houses = 4; s.HousesAround = 25; s.BuiltShare = 0.08f; break;                                // town
                case 'F': s.Field = true; s.Houses = 1; s.HousesAround = 3; break;                                       // farm
                case 'B': s.Forest = 0.45f; s.GroundM = line - 60f; break;                                               // birch wood and
                case 'U': s.GroundM = line - 60f; break;                                                                 // bog at the tree line
                case 'M': s.GroundM = line + 200f; break;                                                                // fell
                case 'L': s.Water = true; s.WaterShare = 1f; break;                                                      // lake
                case 'l': s.Water = true; s.WaterShare = 1f; s.GroundM = line + 60f; break;                              // fell lake
                case 'R': s.WaterShare = 0.3f; s.Forest = 0.2f; break;                                                   // river bank
                case 'S': s.GroundM = 5; s.SeaM = 100; s.WaterShare = s.SeaShare = 0.3f; break;                          // shore
                case 'H': s.GroundM = 8; s.SeaM = 100; s.WaterShare = s.SeaShare = 0.2f; s.Houses = 3; s.HousesAround = 20; s.BuiltShare = 0.06f; break;   // harbour town
                case 'f': s.GroundM = 8; s.SeaM = 250; s.Field = true; s.Houses = 1; s.HousesAround = 2; break;          // farm by the shore
                case 'Z': s.GroundM = 0; s.SeaM = 0; s.Water = true; s.WaterShare = s.SeaShare = 1f; break;              // sea
            }                                                                                                            // O: open ground, bog, heath
            return s;
        }

        static float Rate(BirdSpecies sp, in BirdSite s, int month)
        {
            var day = new DateTime(2026, month, 15, 12, 0, 0);
            return BirdRules.Rate(sp, s, day) - BirdRules.PlaceRate(sp, s, day) + (sp == BirdSpecies.Ptarmigan ? BirdRules.Rate(BirdSpecies.PtarmiganWhite, s, day) : 0f);
        }

        [Test]
        public void EveryBirdInItsMonthsAndPartsOfTheCountry()
        {
            var sites = new List<(int region, BirdSite site)>();
            foreach (var p in Places) foreach (char land in p.land) sites.Add((p.region, Site(p.lat, p.lon, p.ground, p.sea, land)));
            var wrong = new StringBuilder(); int faults = 0, held = 0;
            foreach (var (sp, table) in Table)
            {
                var most = new float[Regions.Length, 12]; float best = 0f;
                foreach (var (region, site) in sites)
                    for (int m = 0; m < 12; m++) { float r = Rate(sp, site, m + 1); best = Math.Max(best, r); if (region >= 0) most[region, m] = Math.Max(most[region, m], r); }
                var rows = table.Split(' ');
                Assert.AreEqual(Regions.Length, rows.Length, $"{sp}"); Assert.Greater(best, 0f, $"{sp} is somewhere");
                for (int k = 0; k < rows.Length; k++)
                    for (int m = 0; m < 12; m++)
                    {
                        char c = rows[k][m]; float q = most[k, m] / best;
                        if (c == 'x' || c == '.') held++;
                        if (c == 'x' && q < 0.008f || c == '.' && q > 0.12f)   // a hundredth and a tenth of the best place's, and some room
                        { faults++; if (faults <= 40) wrong.AppendLine($"{BirdRules.Name(sp)}, {Regions[k]}, month {m + 1}: {(c == 'x' ? "missing" : "should be gone")} ({q:0.000} of its best)"); }
                    }
            }
            Assert.Greater(held, 13000); Assert.AreEqual(0, faults, wrong.ToString());
        }

        /// <summary>The plain cases by name, so that a change of the table cannot hide them.</summary>
        [Test]
        public void NoSwallowsInJanuary()
        {
            foreach (var p in Places) foreach (char land in p.land)
            {
                var s = Site(p.lat, p.lon, p.ground, p.sea, land);
                foreach (var sp in new[] { BirdSpecies.Swallow, BirdSpecies.HouseMartin, BirdSpecies.SandMartin, BirdSpecies.Swift, BirdSpecies.Cuckoo, BirdSpecies.WillowWarbler, BirdSpecies.PiedFlycatcher, BirdSpecies.Redstart,
                             BirdSpecies.Wheatear, BirdSpecies.Whinchat, BirdSpecies.YellowWagtail, BirdSpecies.SpottedFlycatcher, BirdSpecies.Bluethroat, BirdSpecies.ArcticTern, BirdSpecies.CommonTern, BirdSpecies.Osprey, BirdSpecies.Dotterel, BirdSpecies.Whimbrel })
                    foreach (int m in new[] { 11, 12, 1, 2, 3 }) Assert.AreEqual(0f, Rate(sp, s, m), $"{sp} at {p.lat}, {p.lon} ({land}) in month {m}");
            }
        }

        /// <summary>Some of the coast's migrants stay the winter, on the mild coast only and far fewer than in summer.</summary>
        [Test]
        public void SomeStayTheWinterOnTheCoast()
        {
            BirdSite bergen = Site(60.38, 5.33, 40, 2000, 'T'), hamar = Site(60.8, 11.1, 180, BirdRules.FarSea, 'T'), field = Site(58.75, 5.65, 25, 2500, 'F'), shore = Site(62.4, 5.62, 20, 200, 'S');
            foreach (var sp in new[] { BirdSpecies.Chaffinch, BirdSpecies.Fieldfare, BirdSpecies.Robin, BirdSpecies.Starling, BirdSpecies.WoodPigeon })
            {
                Assert.Greater(Rate(sp, bergen, 1), 0f, $"{sp} in Bergen"); Assert.Less(Rate(sp, bergen, 1), 0.6f * Rate(sp, bergen, 6), $"{sp}: fewer than in summer");
                Assert.AreEqual(0f, Rate(sp, hamar, 1), $"{sp} inland");
            }
            foreach (var sp in new[] { BirdSpecies.GreylagGoose, BirdSpecies.Curlew, BirdSpecies.Lapwing, BirdSpecies.HenHarrier, BirdSpecies.PinkFootedGoose }) Assert.Greater(Rate(sp, field, 1), 0f, $"{sp} on Jæren");
            foreach (var sp in new[] { BirdSpecies.RockPipit, BirdSpecies.Turnstone }) Assert.Greater(Rate(sp, shore, 1), 0f, $"{sp} on Runde's shore");
            // the red-throated diver winters at sea, grey and white
            Assert.Greater(Rate(BirdSpecies.RedThroatedDiver, Site(60.38, 5.33, 0, 0, 'Z'), 1), 0f); Assert.AreEqual(BirdSpecies.GreatNorthernDiver, BirdRules.ModelOf(BirdSpecies.RedThroatedDiver, 0, 1, new DateTime(2026, 1, 15)));
            Assert.AreEqual(BirdSpecies.RedThroatedDiver, BirdRules.ModelOf(BirdSpecies.RedThroatedDiver, 0, 1, new DateTime(2026, 6, 15)));
        }

        static readonly (BirdSpecies, string)[] Table =
        {
            // Oslofjord  Hedmark      Dovre        Hardangervidda Sørlandet  Jæren        Vestlandet   Møre         Trøndelag    Helgeland    Lofoten      Tromsø       inner Finnm. Varanger     Pasvik
            (BirdSpecies.HoodedCrow, "xxxxxxxxxxxx xxx-----xxxx x-xx----xx-- xxxxx---xxx- xxxxxxxxxxxx xxxxxxxxxxxx xxxxxxxxxxxx xxxx-xxxxxxx xxxx-xxxxxxx xxxxxxxxxxxx xxxx-xxxxxxx xxxx-xxxxxxx ----x------- xxxx-----x-- ------xxx---"),
            (BirdSpecies.Pigeon, "xxxxxxxxxxxx mmm-------mm ---------m-- mmmm----mmm- xx---------- xxxxxxxxxxxx xxx--xxxx-xx ------xx---x xxx---xxxxxx xxx-------xx mm---------m xxxx-xxxxxxx ----..-.---- mmmm--m-mm-- ----..-.----"),
            (BirdSpecies.Sparrow, "xx---------x xx---------- x----------- xx------x-x- xxxxxxxxxxxx xxxxxxxxxxxx xxxxxxxxxxxx xxxxxxxxxxxx xxx--xxxxxxx xxxx-xxxxxxx xxx-----xxxx xxxx-xxxxxxx ----x------- xxxxxxx-xx-- ------------"),
            (BirdSpecies.Tit, "xxxx----xxxx xxx-----xxxx x-x------x-- xxxx----xxx- xxxxx---xxxx xxx------xxx xxxxx---xxxx xxx------xxx xxxx----xxxx xxxx----xxxx xxx------xxx xxxx----xxxx ------------ xx----g--x-- --------x---"),
            (BirdSpecies.Gull, "xxxx-xxxxxxx -mm----mmmmm .-.--...---- ------------ xxxxxxxxxxxx xxxxxxxxxxxx xxxxxxxxxxxx -xxxxxxxxxxx xxx---xxxxxx xxxxxxxxxxxx xxxxxxxxxxxx xxxxxxxxxxxx -----.-.---- xxxxxxxxxx-- ------------"),
            (BirdSpecies.Kestrel, "--------x--- ---xxxxxx--- .--mxxxxx--- ..-xxxxxx--- --------x--- -----ggxx--- --------x--- ------------ ------------ -------x---- -------xx--- --.----x-.-. ----xx-x---- ...------.-- ----xxx-----"),
            (BirdSpecies.Chaffinch, "--xxxxxxxx-- --mxxxxxxm-- m-mxx---xm-- --mxxxxxxxm- xxxxxxxxxxxx xxxxxx--xxxx xxxxxxxxxxxx xxxxxx--xxxx xxxxxxxxxx-x --xxxxxxxx-x m-mxx---xx-m ---mx------- -------g---- ....-..gg.-- ----xx--x---"),
            (BirdSpecies.Fieldfare, "xx-xxxx-xxxx mm-xxxxxxxmm ---mxxxxxx-- ---xxxxxxxm- xxxx-----xxx x--xxx---xxx xx-xxx--xxxx ----xx---xxx xx-xxxxxxxxx ---xxxxxxxxx xx--xxx-xxxx xx-xxxxxxxxx ----xx-x---- xx--xxxxxx-- ----xxxxx---"),
            (BirdSpecies.Wagtail, "..-xxxxxx--. ..-xxxxxx--. .-.mxxxxx--- ..-xxxxxx-.- ..-xxxxxxm-- ---xxxxxxmm- ..-xxxxxx-.. ..-xxxxxx-.. ...xxxxxx--. ...mxxxxx-.. ...mxxxxx--. ...mxxxxx-.. ----x--x---- ....xxxxm--- ----xxxxm---"),
            (BirdSpecies.Swallow, "...-xxxxx-.. ...-xxxxx-.. .-.-x-xxx--- ....xx-x-..- ...mxxxxxm-. ...mxxxxxm-. ...mxxxxx-.. ...mxxxxx-.. ...-xxxxx-.. ...-xxxxx-.. ...-xx-xx-.. ....------.. -------g---- ....-------- -----xxxm---"),
            (BirdSpecies.Magpie, "xxx-----xxxx xxx------xxx x-x-----xx-- xxxx----xxx- xxx-----xxxx xxx------xxx xxxx-xxxxxxx xx--------xx xxx-----xxxx xxxx----xxxx xxx------xxx xxxx--xxxxxx ------------ xx-------x-- --------x---"),
            (BirdSpecies.Mallard, "xxxxxxxxxxxx -xxxxxxxxxxx --xxx---xx-- -xxxx---xxx- xxxxxxxxxxxx xxxxxxxxxxxx xxxxxxxxxxxx -xxxxxxxxxxx xxxxxxxxxxxx xxxxxxxxxxxx xxxxxxxxxxxx xxxxxxxxxxxx ----x------- xxxx----xx-- ----xxx-x---"),
            (BirdSpecies.Eider, "xxxxxxxxxxxx ............ .-........-- ...........- xxxxxxxxxxxx xxxxxxxxxxxx xxxxxxxxxxxx -xxxxxxxxxxx xxx--xxxxxxx xxxxxxx---xx xxxxxxxxxxxx xxxxxxxxxxxx ----..-.---- xxxxxxxxxx-- ----.....---"),
            (BirdSpecies.GreylagGoose, "-xxxxxxxxx-- .-xx---xxx-- .----..----- ..-x--.-...- -xxxxxxx---- -xxxx-xx---- -xxxxxxx---- --xxxxxxxxxx --xxx--xxm-- --xxxxxxx--- .-mxxxxx---- ..-xxxxxx-.. -----.-.---- ...xxx-xx--- -----..-----"),
            (BirdSpecies.WhooperSwan, "-xx-------xx --xx----xxx- --xxxx--xx-- xxxxx---xxx- -xx-.....-xx xx---------x xxx--....--x -xx-------xx xxxx------xx --xx------xx xxxxxxxxxxxx ------------ ----xx------ ...xxx--xx-- ----xxxxx---"),
            (BirdSpecies.GreyHeron, "xxxxxxxxxxxx .-----xxxx-- .-mxx-xxxx-- -------xx--- xxxx-xxxxxxx xxxx-xxxxxxx xxxxxxxxxxxx xxxxxxxxxxxx xxxxxxxxxxxx xxxxxxxxxxxx xxxxxxxxxxxx xxxxxxxxxxxx ----..------ ...---.-..-- ----.....---"),
            (BirdSpecies.Oystercatcher, "--xxxxx----- ..-x----.... .-.-gggg..-- ..------...- --xxxxxx---- .-xxxxxx---- .-xxxxxx---- --xxxxxx---- --xxxxxx---- .-mxxxxx--.. --mxxxxx---- ..mxxxxxm--. ----gg-.---- ..-xxxxxm--- ----ggg..---"),
            (BirdSpecies.Cormorant, "xxxxxxxxxxxx -mm----mmmmm .----.--m--- ---...--m--- xxxxxxxxxxxx xxxxxxxxxxxx xxxx--xxxxxx -xxx---xxxxx xxx----xxxxx xxxx----xxxx xxx---xxxxxx xxxx---xxxxx ----..-.---- xxxxxxxxxx-- ----....----"),
            (BirdSpecies.Crane, "..mxx--x-... ..mxxxxxx-.. .--mxxxxx--- ..-xxxx--..- ..------g... .-----.-.... ...-----.... ..-xxx-xx-.. ..-xxxxxx--. ...mxxxx--.. ...------... ...----g.... ----x------- ...-----m--- ----xxxxm---"),
            (BirdSpecies.BlackGrouse, "------------ xxxxxxxxxxxx --xx-----x-- xxxx----xxx- ---x-------- -----.....-. ---xx------- ---xxx------ ---xxx-x-x-- xxxxxx--xxxx xxxxxx--xxxx --xxx----x-- ----gg-g---- ..........-- ----xxxxx---"),
            (BirdSpecies.Capercaillie, "------------ -xxxxxxxxxxx --x-----xx-- -xxx----xxx- ------------ ............ ...--.....-. g----------- -------x-x-- ---------x-- ------..---- -----.-..--. ----x--x---- ..........-- ----xxxxx---"),
            (BirdSpecies.Ptarmigan, "............ -------x--g- --x-xx-xxx-- xxxxxxxxx--- ............ ............ ............ ...----.-... -g--g--xggg- -------x---- --xxxx-x--xx -xxxxxxx---x ----xx-x---- --xxxx-x---- ----x-xx----"),
            (BirdSpecies.GoldenPlover, "...--.----.. ..--xx----.. .-.-xxxx---- ...-xxxx--.- ..-----mx-.. ..-----mx--. ..-----mxm-. ..-xm--mx--- ...-x-----.. ...-xxx---.. ...mxxxxm--. ...-xxxx--.. ----xx-x---- ....xxxx-.-- ----xmm-----"),
            (BirdSpecies.Raven, "xxxx--xxxxxx xxx--xx-xxxx x-xxxxxxxx-- xxxxxxxxxxx- xxxx--xxxxxx xxx--------x xxxxxxxxxxxx -xxxxxxxxxxx xxxx---xxxxx xxxx--xxxxxx xxxxxxxxxxxx xxxx--xxxxxx ----xx-x---- xxxxxxxxxx-- ------xxx---"),
            (BirdSpecies.Bullfinch, "xx--------xx xxx------xxx x-x------x-- xxxx-----xx- xx--------xx ----.....--- x----------- xxx--------x xxx------xxx xxxx-----xxx xxx------xxx xxxx-----xxx -------.---- xx--.....--- ------------"),
            (BirdSpecies.Waxwing, "xx--.....xxx xxx-.----xxx x-x-..-..x-- -xx-....-xx- ---......mxx --g......-x- --.......-x- ----.....xx- xx--.----xxx xx--.----xxx xxx------xxx xxx------xxx ------------ xx----.--x-- ----xxxxx---"),
            (BirdSpecies.SnowBunting, "----.....--- -.x-g------- .-xx-xxxxx-- --xx--x----- ----.....--- x---....--xx ------..---- --m-----mxxm ----gggg---- --mx----m--- -mmx----mxxm --mxx---mx-- ----x--x---- mmmxxxx-mx-- -----...----"),
            (BirdSpecies.LongTailedDuck, "---g.....--- .....--..--. .-..-mmm-.-- ....------.- ----.....--- xxxx-----xxx -x---....-x- -xx--...-xxx xxx---..-xxx -xx-------xx xxx------xxx xxxx---.-xxx ----mm------ xxxxxmmmmx-- ------..----"),
            (BirdSpecies.Goldeneye, "xxxxxxxxxxxx -xxxxxxxxxxx --xxx---xx-- xxxxx---xxx- xxxx-----xxx xxxx-----xxx xxx--..---xx -xxx------xx xxxxxxxxxxxx -xxxxx---xx- ------------ -----------g ----xx------ ggg-----x--- ----xxxxx---"),
            (BirdSpecies.ArcticTern, "....------.. ....-xx-.... .-..mxx--.-- ....-----..- ....-g--.... ...-xxx---.. ....-xx---.. ....--x---.. ....--x-.... ....-xxx-... ....xxxx--.. ....xxxxm... ----mx-x---- ....xxxxm--- ----xxx-.---"),
            (BirdSpecies.Puffin, "........---. ............ .-........-- ...........- ---.--..---- -------.---- .---------.. ---xxxxx---. --...--...-- -----mm---.. ----xxxxm--. ----mmmm---- ----..-.---- --mxxxxx-m-- ----.....---"),
            (BirdSpecies.Kittiwake, "--......---- ............ .-........-- ...........- ---.-------- ------------ ------------ -xxxxxxxxxx- ---.....---- xx------xxxx xxx-xxxxxxx- xxxxxxxxxxxx ----..-.---- xxxxxxxxxx-- ----.....---"),
            (BirdSpecies.Starling, "--xxxxxxxx-- --mxxxxxxx-- --mx----xm-- .-xx----xx-- -xxxxxxxxxxx xxxxxxxxxxxx xxxxxxxxxxxx -xxxxxxxxxxx -xxxxxxxxxxx xxxxxxxxxx-- mmxxxxx-xmmm --mxx---xm-- ----..-.---- ....gg....-- -----....---"),
            (BirdSpecies.Lapwing, ".-xxxxxx---. ..mxxxx---.. .-mxx------- ..-x---....- --xxxx------ -xxxxxxxxxx- --xxxxx----- --xxxx------ ..mxxxxx---- .-mxxx-----. --mxxxx----- ..-xxx---... -----.-.---- ...----...-- ------.-.---"),
            (BirdSpecies.Curlew, ".--x---x---- ...xx----... .-.mm---..-- ...--g--...- ..-----x--.. --xxxxxxx--- --xxxxxx---- -xxxxxxxxxxx ---xxxxx---- --xxxxxx---- xxxxxxxxxxxx ---xxxxxxx-- ----..-.---- ...------.-- ------...---"),
            (BirdSpecies.Redwing, "-.-xxx--xx-- ..-xxxx-xx-- .--mxxxxxm-- -.-xxxxxxx-- ---x-----xx- x--xxx---xxx xx-xxx--xxxx ---xxx---xxx ---xxxx-xx-- ---mxxxxxx-- m--mxxxxxmmm ---mxxxxxmm- ----xx-x---- --.-xxxxxm-- ----xxxxx---"),
            (BirdSpecies.Swift, "....xxxx-... ....mxxx-... .-..-xxx-.-- ....-xx--..- ....xxxx-... ....xxxx-... ....xxxx-... ....-xxx-... ....-xxx-... ....--x--... .....-.--... ............ ----..-.---- ......--..-- ----.---.---"),
            (BirdSpecies.BlackThroatedDiver, "-..--------- .--mxxxxxm-- .-.-mxxxx--- ...-mxxxx-.- ------------ ------------ ------------ ------------ ----xxxxx--- .---xx-----. ----xxxx---- .---xxx----. ----xx-x---- ----xxxxxm-- ----xxxxx---"),
            (BirdSpecies.PinkFootedGoose, ".-mx----xx-- ..mxm---xxm- .-mm--..-m-- ..----...--- -----...-mm- xx---...-xxx -----..--x-- ---m--.--xm- --mxx---xxm- ..--x-.-xm-. ..-mm---mm-- ...mm-.-m-.. ----..-.---- ...-m-.--.-- -----....---"),
            (BirdSpecies.WillowWarbler, "...-xxxx-... ...-xxxx-... .-.-xxxx-.-- ...-xxxx-..- ...mxxxx-... ...-xx-x-... ...-xxxx--.. ...-xxx---.. ....xxx--... ....xxxx--.. ....xxxxm-.. ....xxxx-... ----xx-x---- ....-xxx-.-- ----xxxxm---"),
            (BirdSpecies.Brambling, "xx-m-..-xxxx ---mxx--xxmm m-m-xxx-xx-- m--mxxx-xxm- xx--...-xxxx xx--....-xxx xx---..-xxxx xx-------xxx xx--x---xxxx xx-mxxxxxm-x mm--xx-xxmmm ----xxxxx--- ----xx------ -...----x.-- ----xxxxx---"),
            (BirdSpecies.MeadowPipit, "..-x----xx-- ...-----x-.. .---xxxxx--- ...-xxxxx-.- ---x---xxx-- ---xxxxxxxm- ---xxxxxxx-- ---xxxxxx--- ...----xx-.. ...-xxxxx--. ...-xxxxxm-. ...-xxxxx-.. ----xx-x---- ....xxxxx--- -------xx---"),
            (BirdSpecies.Robin, "xxxxxxxxxxxx --mxxxxxxm-- ---x----xm-- --mx---xxx-- xxxxxxxxxxxx xxxxxx--xxxx xxxxxxxxxxxx xxxxxxxx-xxx x--xxxxxxxxx ---x-x-xxm-- ------------ --.m----m--- -------.---- ..........-- -------.----"),
            (BirdSpecies.Blackbird, "xxxxxxx-xxxx --xxxxx--x-- --xx-----x-- --xx----xxx- xxxxxxxxxxxx xxxxxxx--xxx xxxxxxxxxxxx xxxxxxx--xxx x-xxxxx--x-- xxxx-----xxx xxxx-----xxx xxxx-------x ----.--.---- -..-......-- ----.-..----"),
            (BirdSpecies.Siskin, "xxxxxxxxxxxx xxxxxxxxxmxx x-xxxxxxxm-- xxxxxxxxxxx- xxxxxxxxxxxx xxx--xx-xxxx xxxxxxxxxxxx xxxxxxxxx--x xxxxxxxxxxxx xxxxxxxxxx-x -----x------ ----xxx-x-.. ------------ ....g-g-g.-- ----xxxxx---"),
            (BirdSpecies.Redpoll, "xx-------xxx xxx------mxx x-x--xxxxm-- xxxx-xxxxmx- ----xxx----- ----xx------ ----xxxxxm-- xx--xxx----- xxx------xxx xxx--xxxxxxx xx----xxxxxx xxx--xxxxxxx ----xx-x---- xx---xxxxx-- ----xxxxx---"),
            (BirdSpecies.SongThrush, "..-xxxx-xx-. ...xxxx-x--. .--mxx---m-- ..-xxxx-x-.- -.mxxxxxxx-- --mxxx---m-- --mxxxxxxx-- ---xxx---m-- ...xxxx-x-.. ...mxxx-xm-. ..-mxx--xm-- ...mxx----.. ------------ ....---g-.-- ----xxxxx---"),
            (BirdSpecies.Goldcrest, "xxxxxx-xxxxx xxxxxxxxxxxx --------xx-- --------xxx- xxxx----xxxx mmmm---mmmmm xxxxxxxxxxxx --------xxxx --xxxx-xxxxx --------xxx- --------mmmm --------xxx- ----..-.---- ........---- ----.....---"),
            (BirdSpecies.WillowTit, "x----------- xxx-----xxxx x-x-----xx-- xxxx---xxxx- ------------ ----gg------ x----------- xx--------xx xxx-----xxxx xxx-----xxxx xxx------xxx xxxx----xxxx ------------ x---ggg----- -------xx---"),
            (BirdSpecies.BlueTit, "xxxx---xxxxx xxx-----xxxx x-x------x-- xxxx-----xx- xxxx---xxxxx xx-------xxx xxxx----xxxx xxx------xxx xxxx----xxxx xxxx-----xxx xx--------xx xxxx----xxxx ----..-.---- --g-ggggg--- ------------"),
            (BirdSpecies.Dunnock, "---xxx--x--- ..-xxx--x-.. .-.mxx--x.-- ..-xxxxxx--- ---xxx-xxx-- ---xxx--x--- -.-xxx-xxm-- -.-xxx------ ---xxxx-x-.- ..-xxxx-x--. ...mxx--x-.. ...mxxxxx-.. -------g---- ....----x--- ----x-g-x---"),
            (BirdSpecies.Wren, "xxxxxxx-xxxx -----xx-xmmm .----------- --------x--- xxxxxxx-xxxx xxxx----xxxx xxxxxxxxxxxx xxxx-xxxxxxx --------xxxx --------xxmm --------xmmm ...-------.- ----..-.---- .-........-- ----.....---"),
            (BirdSpecies.PiedFlycatcher, "...-xx---... ...-xxx--... .-.-xx--..-- ...-xxx-...- ...-xxxx-... ...-x----... ...-xx----.. ...-xx----.. ...-xxx-.... ....xxx---.. ...-xxxxm-.. ...-xxxx-... -------.---- ....----..-- ----xxxx----"),
            (BirdSpecies.Wheatear, "...-x--xx-.. ...-xxx-m-.. .-.-xxxxm--- ..-mxxxxm-.- ..-xxxxxx-.. ..-xxxxxxm-. ..-xxxxxx--. ...xxxxxx--. ...----xx-.. ...-xxxx--.. ...-xxxxxm-. ....xxxx-... ----xx-x---- ....xxxxm--- ------.-.---"),
            (BirdSpecies.Bluethroat, "....-..--... ....-----... .-..xxxx-.-- ....xxxx-..- ......--.... ............ ............ ....----.... .....---.... ....-----... ....-----... ....-x-x-... ----mx-x---- ....mxxxm.-- -------xm---"),
            (BirdSpecies.WoodPigeon, "xxxxxxxxxxxx --mxxxxxxx-. .-mmx---x--- .-mxx---x-.- xxxxxxxxxxxx xxxxxxxxxxxx xxxxxxxxxxxx --xxxx-xx--- xxxxxxxxxxxx --mxxxxxx--. -.-m-----m-- ..-m----m--. -------g---- ..........-- ----xxxx----"),
            (BirdSpecies.Redstart, "...-xxxxm-.. ...-xxxx-... .-.-xxxx-.-- ...-xxxx--.- ...-xxxxx-.. ...-x-g---.. ...-x---mm.. ....xx----.. ....xxxx-... ....xxxxm-.. ....xxxxm-.. ....xxxx-... ----mx------ ....-----.-- ----xxxxm---"),
            (BirdSpecies.Greenfinch, "xxxxxxx-xxxx xxx------xxx x-xx-----x-- xxxx-----xx- xxxx--x--xxx xxx--------x xxxxxxxxxxxx xxxx------xx xxxxxxx-xxxx xxxx--xxxxxx xxxx-----xxx xxxxxxxxxxxx ----x------- xxxx----xx-- ------x-----"),
            (BirdSpecies.HouseMartin, "...-xxxx-... ...-xxxx-... .-..xxxxm--- ...-xxxx--.- ...-xxxxx-.. ...-xxxx--.. ...-xxxx--.. ...-xxxx-... ...-xxxx-... ....xxxx-... ....-----... ....----.... ------------ ....----..-- -----xxx----"),
            (BirdSpecies.CommonGull, "--xxxxxx---- ---xxxxxxxmm .-.xxxxx-.-- -.-xxxxx---- --xxxxxx---- xxxxxxxxxxxx --xxxxxxx--- --xxxxxxx--- --xxxxxxxx-- -xxxxxxxxxx- --xxxxxxxx-- --xxxxxxxx-- ----x------- ---xxxxxxx-- -----xx-----"),
            (BirdSpecies.CommonSandpiper, "...-xxxx-... ...-xxxx-... .-.-xxxx-.-- ...-xxxx-..- ...-xxxx--.. ...-xxxxm--. ...-xxxx--.. ...-xxxxm-.. ...-xxxx-... ....xxxx-... ....xxx--... ....xxx--... ----mx-x---- ....----..-- ----xxxx.---"),
            (BirdSpecies.Yellowhammer, "xxxxxxxxxxxx xxxxxxx-xxxx x-xx-------- xxxx----xxx- x-xxxx--xx-- xx-------xxx ------------ xx--------xx xxxxxxx-xxxx xxxx-----xxx ----ggggg--- -------.---- -------.---- ..........-- ------------"),
            (BirdSpecies.Jackdaw, "xxxxxxxxxxxx xxxxxxxxxxxx m-mm----mm-- g-x---g--x-- xxxx-----xxx xxxxxxxxxxxx xxx-------xx ---------xxx xxxxxxxxxxxx ------------ .--.....---- ............ ----..-.---- ..........-- ----.....---"),
            (BirdSpecies.GreatBlackBackedGull, "xxxx-xxxxxxx .----------- .-........-- .-.-.....--- xxxxxxxxxxxx xxxxxxxxxxxx xxxxxxxxxxxx -xxxxxxxxxxx xxxx-xxxxxxx xxxxxxxxxxxx xxxxxxxxxxxx xxxxxxxxxxxx -----.-.---- xxxxxxxxxx-- ------------"),
            (BirdSpecies.Guillemot, "xx------xxxx -mm--.--m-m- .-......-.-- .........-.- xxx------xxx -xx------xx- -xx------x-- -x--xxx----- ----....---- ------------ -----xxx---- ------x----- ----..-.---- -xxxxxxx-x-- ----.....---"),
            (BirdSpecies.BlackGuillemot, "g----------- ............ .-........-- ...........- ------------ ------------ ------------ -xx-xxxx--xx xxx------xxx xxxxxxxxxxxx xxxxxxxxxxxx xxxx--xxxxxx ----..-.---- xxxxxxxxxx-- ----.....---"),
            (BirdSpecies.Gannet, "...--------- ............ .-........-- ...........- --xxxxxxxxxm --xxxxxxxxxm --xxxxxxxxx- --xxxxxxxxx- ..--gg----.. .-------x--. -mxxxxxxxx-- ..---------. ----..-.---- .-xxxxxxxx-- ----.....---"),
            (BirdSpecies.PurpleSandpiper, "----.....--- ............ .-...---..-- .....--....- ----...----- -----.----x- -----.------ -x---.---xxx -xx-...-.--- xxx--.----xx xxx--..--xxx xxxx--.--xxx ----..-.---- xxxxxm-mxx-- ----.....---"),
            (BirdSpecies.Turnstone, "....-g---... ....-..-.... .-........-- ...........- ....-g-xm... xx-xxxxxxxxx -------xxxxx -xx----xxxxx -x---g-x---- -----xx----- ----xxxxm--- .-..xxxx-... ----..-.---- .---xxxx-.-- ----...-.---"),
            (BirdSpecies.Merganser, "xxxxxxxxxxxx ----x------- .-.-xx------ ----x---x--- xxxxxxxxx-xx xxxx-xx-xxxx xxxxxxx--xxx -xxxxxxxxxxx xxxxxxxxxxxx xxxxxxxxxxxx xxxxxxxxxxxx xxxxxxxxxxxx ----x------- xxxxxxxxxx-- ----xxx-x---"),
            (BirdSpecies.VelvetScoter, "xxx------xxx ...--------- .-..xxxxx--- --..-xxx---- xx--------xx xxxxx-xxxxxx xxx------xxx -xxx-----xxx xxxxx-xxxxxx xxxxx----xxx xxxx-g----xx xxxx----xxx- ----xx------ -xxx-xxxxx-- -------gg---"),
            (BirdSpecies.Shelduck, ".mxxxxxx---. ..---..---.. .---..-.---- ...-..-....- .-xxxx---... -mxxxxxxm--- .-xx------.. -mxxxxxxmm-- .-xxxxxxm--- ..mxxxx--... ..mxxxxx--.. ..-xxx---.-. ----..-.---- ..-xxxx----- ----.....---"),
            (BirdSpecies.BarnacleGoose, "-mmxxxxxxx-- ..mmm--mmm-. .-..-.....-- ....-......- ---xxxxx---- xx-xxx-x-xxx ---------m-- .---m---mmmm .--m----mm-- ...mx-.----. .--mx---mm-- ...---.---.- ----..-.---- -...mmmmm--- ------...---"),
            (BirdSpecies.CanadaGoose, "-xxxxxxxxxxx .-xxxxxxxxmm .-mx---...-- --xxxx-xxxm- --xxxx------ xx------x--- --x--------- --xxxx-xxxx- -mxxx--xxmmm ..---------- ....--.-.... ...--....... ----..-.---- ..........-- ----.....---"),
            (BirdSpecies.MuteSwan, "xxxxxxxxxxxx -xxxx--xxxxx --mmm-m-mm-- ------gg---- xxxxxxxxxxxx xxxxxxxxxxxx xxxxxxxxxxxx ------------ ...---...-.. ......--.--. .-.....--... ............ ----..-.---- ..........-- ----.....---"),
            (BirdSpecies.Dipper, "-x-----g---x xxx-------xx x-xxx-xxxx-- xxxxxxx-xxx- xx-----gg-xx xx----gg---- -------gg--- ----------x- xxx-------xx xxxxx-----xx ---------xxx ---x-------- ----x--g---- ------------ ------g-g---"),
            (BirdSpecies.Osprey, "..-xxxxxx... ...xxxxxx... .-.------.-- ...-------.- ..-xxxxxx-.. ...------... ...---.--... ...g-----... ...------... ....-g---... .....-..-... ............ ----x------- .......-..-- ----xxxxm---"),
            (BirdSpecies.Goosander, "xxxx------xx xxxxx-xxxxxx --xxx---xx-- xxxxxx--xxx- xxxx-------x xxx--------x -----ggggg-- --x--------- xxxxx------x ------------ -----xxx---- -----xxxx--- ----xx------ ----xxxxxx-- ----xxxxx---"),
            (BirdSpecies.RedThroatedDiver, "----------x- .---xxxx---- .-.------.-- ...----x--.- xx-----g-xxx xxxxxx--xxxx ---------xx- -xxxx---xxxx xxxxxxxxxxxx --xxxxxx---- xxxxxxxxxxx- ---xxxxxx--g ----x------- ---xxxxxxx-- ----xxxxx---"),
            (BirdSpecies.TuftedDuck, "-xxxx-x-xxxx ..-xxxx--x-. .--mxxxxxx-- .-.xxxxxxxm- xxx-------xx xxxxxxx-xxxx xxxxxxxx-xxx ---xx----xx- ---xxxx--xxx .---xxx----- ---mxxxx---- ..--xxx---.. ----xx-x---- .---xxx-x--- ----xxxxx---"),
            (BirdSpecies.Wigeon, "---x----xxxx --mxxxxxxxm- .--mxxxxxx-- .--xx---xxm- ----g..--x-- xxxxxx--xxxx xxxx----xxxx --xx----xxxx -xxxxxxxxxxx .--mxxxxxx-- .--mxxxxxx-- ---mxxxxxx-- ----xx-x---- .--.xx--xx-- ----xxxxx---"),
            (BirdSpecies.BlackHeadedGull, "--xxxxxxxx-- .-mxxxxxxm-- .--mm---..-- ..-xx----.-- --xxxxx----- -xxxxxxxxxxx --xx--xx---- -xxxx-xxxxxx -xxxxxxxxxxx -xxxxxxxxxxx -mmxxxxx-mmm .---x------- -------.---- ---xx--xxm-- -------..---"),
            (BirdSpecies.RingOuzel, "...m-....-.. ...m------.. .-.mxxxxx--- ...mxxxxxm-- ...m---..-.. ...----..-.. ...--------. ...xxxx---.. ...xx-----.. .--xxxx---.. --mmxxx-xm-- ---mxx----.. ------------ ....-----.-- -----.-..---"),
            (BirdSpecies.RoughLeggedBuzzard, "----....---- ---x-------- .--xxxxxxm-- ---xxxxxxm-- ----....---- ----....---m ----....---- ...------... ---x----x--- ...x-------- .---x------- ...-x-xxx-.. ----xx-x---- .-.mxxxxxm-- ----xxxxx---"),
            (BirdSpecies.LongTailedSkua, "........-... .....g-g.... .-..mxx--.-- ....-----..- ............ ....-...-... ....-....... ....-.-.--.. ....-----... ....-xxx-... ....mxxx-... ....-xx--... ----mx-x---- ...-mxxx-.-- ----m--..---"),
            (BirdSpecies.Dotterel, "....m....... ....----.... .-..mxxxm.-- ....mxxx-..- ....m....... ...-m..--... ....--...... ....----.-.. ....m-gg-... ....-----... ....-----... ....-xxx--.. ----.x-x---- ....-xxx..-- -------..---"),
            (BirdSpecies.BlackWoodpecker, "xxxxxxxxxxxx xxxxxxxxxxxx --xx----xx-- xxxx----xxx- xxxxxxxxxxxx ----....---- ............ g-----g----- -xxxxxxxxxx- --------xxx- ............ ............ ----gg-g---- ..........-- ----x-xxx---"),
            (BirdSpecies.SpottedWoodpecker, "xxxxxxxxxxxx xxxxxxxxxxxx x-xx-----x-- xxxx----xxx- xxxx-xxxxxxx x-----g--xxx xx-------xxx xxx------xxx xxxx----xxxx xx-------xxx ----ggg---xx ----ggg----- ----gg------ ---....----- -------xx---"),
            (BirdSpecies.Crossbill, "xxx--xxxxxxx xxxxxxxxxxxx ---------x-- xxx-----xxx- xx---xxxxxxx m------mmmmm xx---xxxxxxx ---------xx- xxx---xxxxxx xxx---xxxxxx mm------mmmm xxxx---xxxxx ----gg-g---- ......---.-- -----xxxx---"),
            (BirdSpecies.SiberianJay, "............ xxx--xxxxxxx x-x-----xx-- xxxx-xxxxxx- ............ ............ ............ ............ ------------ ----.------- ............ ............ -----x------ ---.......-- ----xxxxx---"),
            (BirdSpecies.Jay, "xx------xxxx xxx-----xxxx x----gg-xx-- xxx-----xxx- xxx-----xxxx -----..----- x-------xxxx xx-------xxx xx------xxxx xx------xxxx x----ggg-xxx xxxx----xxxx ----..-.---- --.......--- --------m---"),
            (BirdSpecies.Goshawk, "xxxx--xxxxxx xxxx--xxxxxx x-x--g--xx-- xx-x----xxx- xxx----xxxxx xxxx---xxxxx xxx----xxxxx -xx----xxxxx xxxx---xxxxx -x-----xxxxx xx------xxxx ---x-----xx- ----gg------ ---gggg----- ------------"),
            (BirdSpecies.Nuthatch, "xxxx---xxxxx xxx-----xxxx m-m------m-- xxx-----xxx- xxxx--xxxxxx x----------- xxxx--xxxxxx xxx------xxx xxx-----xxxx ---.....---- ............ ............ ----..-.---- ..........-- ----.....---"),
            (BirdSpecies.CommonBuzzard, "xxxxxxxxxxxx --mxxxxxxx-m .-.--gg-x.-- ..--ggg-x-.- xxxxxxxxxxxx xxx-----xxxx ------------ .......--.-. .-.....---.. .......--... ........-... ............ ----..-.---- ..........-- ----.....---"),
            (BirdSpecies.Cuckoo, "....xx---... ....xxx-.... .-..xxx--.-- ....xxx-...- ....xx---... ....xx---... ...-xx--.... ....xx---... ....-x--.... ....xxx--... ....xx--.... ....mxx-.... -----x-.---- ....---...-- ----mxx-.---"),
            (BirdSpecies.Redshank, "...-x--x-... ...-x----... .-.-xxxx-.-- ...-xxxx...- ...----x-... ---xxxxxx--- ggg-xxxx-ggg ----xxxx---- ----xxxx---- ----xxxx---- ----xxxx---- .---xxxx-... ------------ ....xxxx-.-- -------..---"),
            (BirdSpecies.Razorbill, "---.--..-xxx ............ .-........-- ...........- xx-------xxx ------m--xxx -------.-x-- ----xxx-xxxx xx-.....-xxx xx----x---xx xx-xxxxxxxx- xxxxxxxx-xxx ----..-.---- xxxxxxxx-x-- ----.....---"),
            (BirdSpecies.Shag, "------------ ............ .-........-- ...........- xxx------xxx xxxxxxxxxxxx xxxxxxxxxxxx -xxxxxxxxxxx ------------ xxx-----xx-x xxxxxxxxxxxx xxx-------xx ----..-.---- xxxxxxxxxx-- ----.....---"),
            (BirdSpecies.CommonScoter, "-x-------xxx ..---------- .-.-xxxx---- ------xx-mm- xxx------xxx xxxxxxx--xxx xx-------xxx -xxxx---xxxx xxx-x----xxx -xx-x----xxx xxx------xxx xxxxx----xxx ----xx------ x-xxxxxxxx-- ----x--g----"),
            (BirdSpecies.Teal, "--xxxxxxxxx- ..mxxxxxxxm- .--xxxxxxx-- ..-xxxx-x-.- ---xx------- xxxxxxxxxxxx --xxxxxxx--- -xxxx--xxxxx --xxxxxxxxx- ---xxxxxxx-- ---xxxxxxxm- .--mxx-xxx-. ----xx------ ..-.xx-xxx-- ----xxxxx---"),
            (BirdSpecies.CommonTern, "...-xxxx--.. ...-mxxx.... .-..---...-- .....gg....- ...-xxx--... ...-xxxx-... ...-xxxx-... ....xxxx-... ....xxxx-... ....-xxx-... ....xxxx-... ....-xxx-... -------.---- ....--xx-.-- --------.---"),
            (BirdSpecies.LesserBlackBackedGull, "..xxxxxxx--. ..mmm-mmm-.. .-..--.-..-- ...------..- ..xxxxxxx-.. .-xxxxxxx--- ..xxxxxxx--. .--xxxxxx--- ..-xxxxx--.. ..--xxxxx-.. .-mxxxxx-... ..--x-xx-... ----..-.---- -..--------- --------.---"),
            (BirdSpecies.RockPtarmigan, "............ g-g-g----ggg --xxxxxxxx-- -xxxxxxxx-x- ......-..... ............ .....-...... ..--------.. ggggg---gg-g g----xxx---- ------------ -----xxx---- ------------ --x-xxx----- -----....---"),
            (BirdSpecies.HazelGrouse, "---------mm- xxxxxxxxxxxx g-xg-g--xx-- xxxx--gxxxx- .....---.... ............ ............ ............ xxxxxxxxxxxx ------mmmmmm ..-...-..... ............ ----gg------ ..........-- ----xxxxx---"),
            (BirdSpecies.Dunlin, "....---xx-.. ....---xm-.. .-..-x------ ....xxx--..- ..-.-.-xx-.. ----mmmxxm-- ..-.---xx--. ---.---xxm-- ---.--xxxm-- ....---x--.. ....xxxxx--. ....x--xx-.. -----x------ ....xxxxx--- -------.----"),
            (BirdSpecies.CollaredDove, "xxx--xxx--xx xxxxxxxxxxxx ---.--..---- mmmm--mmmmm- xxxxxxxxxxxx xxxxxxxxxxxx xxxxxxxxxxxx xxxxxxxxxxxx xxx-----x-xx xxxx--x-x--x x---------xx -----------. -----.-.---- ..........-- ----.--.----"),
            (BirdSpecies.Rook, "------------ xxxxx-xxxxxx .----....--- ..-.-......- --mm--.----- xxxxxxxxxxxx ------..---- ------------ xxx---xxxxxx ..--........ -----...---- ...........- ----..-.---- ...-......-- ----.....---"),
            (BirdSpecies.Sparrowhawk, "xxxx--xxxxxx xxxx--xxxxxx x-xx---xxx-- xxxx---xxxx- xxx----xxxxx xxx----xxxxx xxx----xxxxx xxx----xxxxx xxxx---xxxxx xxxx---xxxxx xxx-----xxxx xxx----xxxxx ------------ --gggggg---- -------x----"),
            (BirdSpecies.Treecreeper, "xxxx--xxxxxx xxx-----xxxx x-x------x-- xxx-----xxx- xxxx----xxxx mm-------mmm xx------xxxx xxx-----xxxx xxx-----xxxx x--------xxx ----g----x-- xxxx---xxxxx ----.--.---- gggggggggg-- ----.-...---"),
            (BirdSpecies.Nutcracker, "------xxxxx- xx----xxxxxx --x-ggg-x--- -ggg-gg-xx-- --ggggg-x--- --ggggg----- -------xx--- -g-ggg--x--- xx---xxxxxxx -.....--m--- --.....----- .---....m--- ----..-.---- ..........-- ----....----"),
            (BirdSpecies.LaplandBunting, "...-....--.. ...----g.... .-.-xxxx-.-- ...--xxx-..- ...-.....--. ----....---- ..---...---. ...--...-m-. .-..gggg-... ...-------.. ..------mm-- ...--g---... ----xx-x---- ...-xxxxm--- ----m.--m---"),
            (BirdSpecies.RedNeckedPhalarope, "............ ....---g.... .-..mxx-..-- ....-xx--..- ............ ....------.. ............ .......-.... ....----.... ....----.... ....mxx-.... ....-xxx.... ----mx-x---- ....mxxx-.-- -------g.---"),
            (BirdSpecies.Skylark, ".mxxxxxxxm-. .-mxxxx-x-.. .-..---..--- ..--ggggg-.- -mxxx---xxm- -mxxxxxxxmm- --xxxxx-xmm- --xxxxx-xm-- ..mxxxx---.. ..-----g-... ..--mm------ ...----..... -----.-.---- ...----.-.-- ----.....---"),
            (BirdSpecies.LittleAuk, "--.......mxx ..........-- .-........-- ...........- x-.......mxx ---......mxx ---......mxx ----.....mx- xx-......-xx xx--...--mxx xx--....-mxx xx--.-----xx ----..-.---- gg-----.-x-- ----.....---"),
            (BirdSpecies.ArcticSkua, "....---.-... ............ .-........-- ...........- ....----.... ....-----... ....------.. ...---xxm-.. ....-----... ....-xxx-... ...-xxxxm-.. ....xxxx-... ----..-.---- ...-xxxxm--- ----.--..---"),
            (BirdSpecies.Fulmar, "--..-----m-m ............ .-........-- ...........- ----mmmmm--- ----xxxxx--- ----xxxxxx-- g--xxxxxxx-- ...ggg----.. .--g--xxx--- -xx-xxxxxxxg .-----x----. ----.--.---- ggxxxxxxxx-- ----.....---"),
            (BirdSpecies.GlaucousGull, "---........- ..--......-. .-........-- .........-.- ---........- -m-----...-- -----....--- -mm---..---m ------....-- ------.-.--- xxxx------x- x------.--xx ----..-.---- xxxxmmm-mx-- ----.....---"),
            (BirdSpecies.KingEider, "............ ............ .-........-- ...........- -........... ............ ---.......-- .---..-.-.-- ----.....--- -----.....-- xxx---..---- xxxx---.---x ----..-.---- xxxxmmmm---- ----.....---"),
            (BirdSpecies.GreatNorthernDiver, "..........-. ---.-......- .-........-- ...........- -----....--- xxxxm----xxx -x--------xx xxxxx----xxx -x----.----- --x--------- xxxxx-----xx ------------ ----..-.---- --g--------- ----.....---"),
            (BirdSpecies.RingedPlover, ".------x-... ..------m-.. .-..-xxx---- ....xxx-...- ..-----xx-.. .-xxxxxxx--. .-----xxx-.. .-m---xxxm-- ..-xxxxxx-.. ..--xxxxx-.. ..mxxxxxm-.- ..-xxxxxm... -----x-x---- ...gxxxxm--- ------------"),
            (BirdSpecies.RockPipit, "----------x- ..--........ .-.-......-- ..--.......- xxx---xxxxxx xxxxxxxxxxxx xxxxxxxxxxxx -xxxxxxxxxxx ------------ --xm--xxxx-- xxxmxxxxxxxx ..-m------.. ----..-.---- ---mxxx-x--- ----.....---"),
            (BirdSpecies.BrentGoose, "..--m------. ....--..mm-. .-........-- ....-......- --.-m----m-- ----mmmmxxmm ----m---xxm- .---m---xxm. ...-----xm-- ...----.-... ...mm---mm-. ...---.---.. ----..-.---- ....m---m--- -----....---"),
            (BirdSpecies.GreatCrestedGrebe, "-xxxxxxxxxxx ---x-------- .-......-.-- ...........- ----.....--- xxxxxxxxxxxx .---........ ..--.....-.. ------------ .....-...... ............ .......-.... ----..-.---- ..........-- ----....----"),
            (BirdSpecies.SlavonianGrebe, "-------mmmm- -m-xxxxxxmmm .-.mxxxxx--- ...mxx-xm-.- -m--...---mm mmmm-----mmm -m--....--mm -mmx-gg--mmm mmmxxxxxxmmm ---xxxx---.- -mmmxxxxxmm- .----x----.- -------g---- .-.....-.--- ----gg-g----"),
            (BirdSpecies.Coot, "xxxxxxxxxxxx ..-xxxxxxx-. .--mmmmmmm-- --.-gggggg.- xx---gg----x xxxxxxxxxxxx xxxxxxxxx-xx ------.----- ---mmmm----- ...----..... ...--------. .----....... ----..-.---- ....-.....-- ----.....---"),
            (BirdSpecies.Moorhen, "---xxxxxxxx- ...xxxxxxx-. .-.--...-.-- ...ggggggg.- x---------x- xxxx--xxxxxx xxx---g---xx -----.------ ...---...--- ....-....--. ....-....--. ............ -----.-.---- ..........-- ----.....---"),
            (BirdSpecies.GreyWagtail, "--xxxxxxxx-- ..mxxxxxxx-. .-mx----xm-- ..-x---xx-.- --xxxxxxxxx- x-xx----xxxx --xxx--xxxx- ------------ -.-x---xx--- ...-------.. .....--..-.. ........-... ----..-.---- ..........-- ----.....---"),
            (BirdSpecies.Greenshank, "...-m-xxm-.. ...mxxxx-... .-.-xx---.-- ...-xx--...- ...---xxm-.. ...-m-xxm-.. ...--.-x-... ....---x--.. ...-xxxx-... ...-xxxx-... ....---x-... ....x---.... ----mx------ ....----..-- ----xxx-.---"),
            (BirdSpecies.Whimbrel, "...-x---.... ...-xxx-.... .-.-mmm--.-- ...-----...- ...-x---.... ...-xxx--... ...-x----... .-.-x-xx--.- ...-xxxx-... ...-xxx--... ...-xxxx-... ...-xxxx-... ----xx-x---- ...-xxxx-.-- ----xxx-.---"),
            (BirdSpecies.Snipe, "---xx--xxx-- ...xxxxxxx.. .--mxxx-xm-- ...xxxx-xx.- ---x----xx-- ---xx-xxxxmm ---xxxxxxxmm ---xxxxxxxmm -.-xxx-xxx-- ---mxxxxxmmm ---mxxxxxmmm ---mxxxxx--- ----xx------ ....xx------ ----xxxxx---"),
            (BirdSpecies.SandMartin, "...-xxxx-... ....xxxx-... .-.-xxx--.-- ..-.----...- ...-xxxx-... ...mxxxxm-.. ...mxxxx-... ...-xxxx-... ...-xxxx-... ....xxxx-... ....mxxx-..- ....mxxx-... ----mx------ ....-xx-..-- ----mxxxm---"),
            (BirdSpecies.Peregrine, "xx----xxxxxx ---x---xxx-- g-------x--- gg--------g- xx----xxxxxx xxx---xxxxxx xxx---xxxxxx -------xxxx- -------xxx-- g------xx-g- -------xxx-- ...------... ------------ ....---xx.-- ------------"),
            (BirdSpecies.Woodcock, "--xxxxx----- ..-xxxx----. .-mxxx---x-- ..mxxxx--x-- xxxxxxx--xxx mmm----..-mm xxxxxx---xxx -xxxxx---xxx gg-xxxx----- ---xxxx--x-- --mmxxx-xmm- -.-mxxx----- -----x-g---- ....--gg.--- ----xxxxx---"),
            (BirdSpecies.GreatGreyShrike, "xxx-....mmxx xxxx--x-xxxx --xx---xxx-- xxxxg--g-xx- -x--....-mxx ----....--xx ----....---- ------..-mxx xxx-----mxxx ----------xx ---.....---- ....-....-.. ----xx------ ....-..-m.-- ----xxxxx---"),
            (BirdSpecies.ReedBunting, "--mxxxxxxm-- ..-xxxx-x-.. .-.mxxxxx--- ...xxxxxx-.- ..-xxx--xm-. -.-xxx------ ..--x------. ...-x------. ...-xxx-x-.. ...-xxxxx-.. ...-xxxxxm.. ...-xxxxx-.. ----xx------ ....---xx--- ----xxxxx---"),
            (BirdSpecies.TreeSparrow, "xxxxxxxxxxxx xxx---x-xxxx m-m------m-- xxxx----xxx- xx------xxxx xxxxxxxxxxxx xx----xxxxxx x--------xxx xxxx--xxxxxx xxx------xxx ------.----- ----------m- -------.---- m--------m-- ------------"),
            (BirdSpecies.Goldfinch, "xxxxxxxxxxxx xxxxxxxxxxxx m-m-..-.---- xxx--ggg-xx- xxxxxxxxxxxx xxxxxxxxxxxx xxxxxxxxxxxx x----gg--xxx xx--------xx ----.....--- ---.......-- ............ -----.-.---- ..........-- ----.....---"),
            (BirdSpecies.Linnet, "..mxxxxxxx-. ..-xxxxxx--. .-.-----.--- ...-g-----.- ..-xxxxxxx-. ..-xxxxxxx-. ..-xxxxxxx-. ..-xxxxxxx-. ..----xxx-.. ...------... ....---..... ...-........ ----..-.---- ..........-- ----.....---"),
            (BirdSpecies.Whinchat, "...-xxxxm... ...-xxxx-... .-..xxxx-.-- ...-xx-x-..- ...-xxxxx--. ...-xxxxm--. ...-xxxxm-.. ...-xxxxm--. ....xxxx-... ....xxxx--.. ....-------. ....----.... ----.--g---- .....gg--.-- ----mxxx----"),
            (BirdSpecies.YellowWagtail, "....---x-... ....xxxx-... .-..xxxx-.-- ....xxxx-..- ...----xm... ....---m--.. ....------.. ....-----... ....--xx-... ....---x-... ....------.- ....----.... ----xx-x---- ....---x-.-- ----xxxx----"),
            (BirdSpecies.CrestedTit, "xxx---xxxxxx xxx--xxxxxxx x-x--g---x-- xxx-----xxx- xxx--xxxxxxx ------------ xxx--xxxxxxx xxx---x-xxxx xxx---xxxxxx --......--.. ............ ............ ----..-.---- ..........-- ----.....---"),
            (BirdSpecies.LongTailedTit, "xxxx----xxxx xxx-----xxxx x-xx----xx-- xxx-g----xx- --x------xxx ---------xxx xxx-----xxxx xxxx-x--xxxx --x------xxx --g-ggg--xx- --gggggg-xx- -.-......m-- ----..------ .........m-- ----.-------"),
            (BirdSpecies.GreenWoodpecker, "xxxxxxxxxxxx --x--------- m-mm----mm-- -xxx----xxx- xxxxxxxxxxxx ------------ ------------ --xxx----x-- -xxxxxxxxxx- -----------. -........... ............ ----..-.---- ..........-- ----.....---"),
            (BirdSpecies.Blackcap, "----xxxxx--- ----xxx-x--- .------g---- --.-xx--x--- ---mxxxxxx-- ---xxxx-xx-- ---mxxxxxmm- m---xxx--mmm ----xxx-x--- -----x--xmm- --------xmmm ----.------- ----..-.---- ........---- ----.....---"),
            (BirdSpecies.SpottedFlycatcher, "....xxxx-... ....xxxx-... .-..mxxx-.-- ....xxxxm..- ....xxxxm... ....xxxxm-.. ....xxxxm-.. ....xxxxm-.. ....xxxx-... ....-xxxm-.. ....-xxxm-.. ....-xxx-... ------------ .....----.-- -----xxx----"),
            (BirdSpecies.HenHarrier, "-----..-x--- ..-x-gg-x-.. .-.mxxxxx--- ..-xx--xxx-- ...--..-x--. xxx--..-xxxx ---gg..--x-- .---g..----- .-.--gg---.. ....-gg---.. ....-gggg..- ....-gggg... ------------ ....-----.-- ----x--xx---"),
            (BirdSpecies.Merlin, "..---g--x--. .--x--xxx--- .--xxxxxx--- .--xxxxxx-.- ..------x--. -----g--x--- ------------ -------xx--- -------xx--- ------xxx--. ----x--xxm-- ..--x-xxx-.. ----xx-x---- .---x--xxm-- ----xxxxx---"),
            (BirdSpecies.Hobby, "...-xxxxx-.. ...-xxxxx... .-......-.-- ......--...- ....----m-.. ....--.--... ....--...... ....-...-... .......--... ........-... .....-...... ............ ----.--.---- .......-..-- ----.--..---"),
        };
    }
}
