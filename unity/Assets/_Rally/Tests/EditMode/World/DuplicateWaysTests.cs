using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;

namespace Rally.Tests.World
{
    /// <summary>
    /// Owner 2026-12-16, duplicate roads: a way is a second mapping of another when more than 50 % of it lies within the other way's
    /// band over more than 10 m (<see cref="RoadNetwork.DuplicateWays"/>). Real parallel roads stay: a service road beside a main road,
    /// and paired carriageways (one-way in opposite directions).
    /// </summary>
    public class DuplicateWaysTests
    {
        static RoadWay Way(long id, string kind, double width, string oneway, params (double e, double n)[] pts)
        {
            var w = new RoadWay { Id = id };
            w.Tags["highway"] = kind; w.Tags["width"] = width.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (oneway != null) w.Tags["oneway"] = oneway;
            foreach (var p in pts) w.Nodes.Add(new Utm33(p.e, p.n));
            return w;
        }

        static List<(long dup, long of)> Dups(params RoadWay[] ways) => RoadNetwork.DuplicateWays(new List<RoadWay>(ways));

        [Test]
        public void AWayMoreThanHalfOnAnotherIsADuplicate()
        {
            var main = Way(1, "primary", 8, null, (0, 0), (300, 0));
            var copy = Way(2, "residential", 6, null, (100, 1), (200, 1));                 // 100 m, all within main's band
            var half = Way(3, "residential", 6, null, (230, 2), (300, 2), (300, 40));     // 108 m: 70 m on main (65 %)
            var d = Dups(main, copy, half);
            CollectionAssert.Contains(d, (2L, 1L));
            CollectionAssert.Contains(d, (3L, 1L));
        }

        [Test]
        public void HalfOrLessOnAnother_OrTenMetresOrLess_IsNotADuplicate()
        {
            var main = Way(1, "primary", 8, null, (0, 0), (300, 0));
            var spur = Way(2, "residential", 6, null, (260, 2), (300, 2), (300, 60));     // 100 m: 40 m on main (40 %)
            var stub = Way(3, "service", 4, null, (50, 1), (60, 1));                      // all on main, but only 10 m
            CollectionAssert.IsEmpty(Dups(main, spur, stub));
        }

        [Test]
        public void AServiceRoadBesideAMainRoad_Stays()
        {
            var main = Way(1, "trunk", 10, null, (0, 0), (400, 0));                       // band 5 m
            var service = Way(2, "service", 4, null, (50, 7), (350, 7));                  // 7 m off the centre line: outside the band
            CollectionAssert.IsEmpty(Dups(main, service));
        }

        [Test]
        public void PairedCarriageways_OneWayInOppositeDirections_Stay()
        {
            var east = Way(1, "primary", 12, "yes", (0, 0), (400, 0));                    // band 6 m
            var west = Way(2, "primary", 12, "yes", (400, 7), (0, 7));                    // 7 m apart (within the band), travelling the other way
            var westRev = Way(3, "primary", 12, "-1", (0, -7), (380, -7));                // drawn east, travels west (oneway=-1)
            CollectionAssert.IsEmpty(Dups(east, west, westRev));
        }

        [Test]
        public void OppositeOneWaysOverlappingByMoreThanHalfTheirWidth_AreADuplicate()
        {
            // Rv 658, Ellingsøytunnelen: one tube mapped as two one-ways 4 m apart, one each way.
            var a = Way(1, "trunk", 9, "yes", (0, 0), (600, 0));
            var b = Way(2, "trunk", 9, "yes", (600, 4), (5, 4));
            CollectionAssert.AreEqual(new[] { (2L, 1L) }, Dups(a, b));
        }

        [Test]
        public void TwoOneWaysTheSameWay_OnEachOther_AreADuplicate()
        {
            var a = Way(1, "primary", 7, "yes", (0, 0), (400, 0));
            var b = Way(2, "primary", 7, "yes", (20, 2), (380, 2));
            CollectionAssert.AreEqual(new[] { (2L, 1L) }, Dups(a, b));
        }

        [Test]
        public void ALinkMergingIntoItsCarriageway_IsNotADuplicate()
        {
            var main = Way(1, "motorway", 11, null, (0, 0), (500, 0));
            var link = Way(2, "motorway_link", 5, "yes", (100, 3), (300, 2));
            CollectionAssert.IsEmpty(Dups(main, link));
        }

        // Guards for real roads (owner 2026-12-17), with the real OSM ids and tags of the ways the bare 50 % rule dropped.

        [Test]
        public void NeverDroppedInFavourOfALowerRankedOrNonCarWay_Brugata()
        {
            // Oslo, Brugata: the car street (4348101, tertiary) and a longer pedestrian mapping (4241770) on it: the car street stays.
            var car = Way(4348101, "tertiary", 8, null, (0, 0), (120, 0));
            var ped = Way(4241770, "pedestrian", 8, null, (-20, 1), (130, 1));
            CollectionAssert.AreEqual(new[] { (4241770L, 4348101L) }, Dups(car, ped));
            // A service road on a longer ski track (Totlandsvegen 984269931 on Lysløype Totland 346706142) and on a raceway stays.
            var service = Way(984269931, "service", 4, null, (0, 50), (100, 50));
            var track = Way(346706142, "track", 4, null, (-30, 51), (150, 51)); track.Tags["piste:type"] = "nordic";
            var race = Way(92343999, "raceway", 6, null, (-30, 49), (150, 49));
            CollectionAssert.DoesNotContain(Dups(service, track), (984269931L, 346706142L));
            CollectionAssert.DoesNotContain(Dups(service, race), (984269931L, 92343999L));
            // A residential street on a longer service way: never in favour of the lower rank.
            var res = Way(1, "residential", 6, null, (0, 200), (100, 200));
            var svc = Way(2, "service", 6, null, (-20, 201), (120, 201));
            CollectionAssert.AreEqual(new[] { (2L, 1L) }, Dups(res, svc));
        }

        [Test]
        public void AOneWayThatDivergesOrMerges_Stays_Rv213()
        {
            // Lillehammer, Rv 213: a 1-lane one-way (565932181) runs on the 2-lane one-way (565932179) for 70 m, then turns off.
            var main = Way(565932179, "primary", 7, "yes", (0, 0), (300, 0));
            var turn = Way(565932181, "primary", 4, "yes", (100, 2), (170, 2), (190, 20));
            CollectionAssert.IsEmpty(Dups(main, turn));
            // Lying on it end to end but tagged as a lane (placement / turn:lanes, Sotraveien 365134886): stays too.
            var lane = Way(365134886, "trunk", 7, "yes", (120, 1), (220, 1)); lane.Tags["placement"] = "middle_of:1";
            CollectionAssert.IsEmpty(Dups(main, lane));
            // A one-way lying end to end on a way tagged lane by lane (565932179: turn:lanes through|right) stays.
            main.Tags["turn:lanes"] = "through|right";
            var right = Way(565932181, "primary", 4, "yes", (150, 2), (250, 2));
            CollectionAssert.IsEmpty(Dups(main, right));
        }

        [Test]
        public void BusAndPsvWays_Stay_SchweigaardsGate()
        {
            // Oslo: a bus-only service way (161325281, bus=yes, vehicle=no) on Schweigaards gate (161325296).
            var street = Way(161325296, "tertiary", 8, "yes", (0, 0), (200, 0));
            var bus = Way(161325281, "service", 4, "yes", (20, 1), (180, 1)); bus.Tags["bus"] = "yes"; bus.Tags["vehicle"] = "no";
            var psv = Way(3, "service", 4, "yes", (20, -1), (180, -1)); psv.Tags["psv"] = "designated";
            CollectionAssert.IsEmpty(Dups(street, bus, psv));
        }

        [Test]
        public void TheBandIsCappedAtALaneWidth_Width30ServiceArea()
        {
            // Oslo: service way 256465814 tagged width=30; service ways 8 m off its centre line (256466793) are not on it.
            var wide = Way(256465814, "service", 30, "yes", (0, 0), (300, 0));
            var beside = Way(256466793, "service", 4, "yes", (50, 8), (200, 8));
            CollectionAssert.IsEmpty(Dups(wide, beside));
            Assert.AreEqual(4.5, RoadNetwork.DuplicateMaxBand);
        }

        [Test]
        public void ATwoWayWayIsNeverDroppedForAOneWayWay_Baerumsveien()
        {
            // Oslo: Bærumsveien (110152636, primary, two-way) on the longer one-way Bærumsdiagonalen (971662084, primary).
            var oneWay = Way(971662084, "primary", 7, "yes", (-50, 0), (300, 0));
            var twoWay = Way(110152636, "primary", 7, null, (0, 1), (200, 1));
            CollectionAssert.IsEmpty(Dups(oneWay, twoWay));
        }

        [Test]
        public void WaysOnDifferentDecks_AreNotDuplicates_CoveredParkingAisles()
        {
            // Oslo: parking aisle 334620547 over the covered aisle 1179790338 (a garage deck).
            var covered = Way(1179790338, "service", 5, null, (0, 0), (100, 0)); covered.Tags["covered"] = "yes";
            var open = Way(334620547, "service", 5, null, (10, 1), (90, 1));
            CollectionAssert.IsEmpty(Dups(covered, open));
            var lvl1 = Way(3, "service", 5, null, (0, 50), (100, 50)); lvl1.Tags["level"] = "1";
            var lvl0 = Way(4, "service", 5, null, (10, 51), (90, 51)); lvl0.Tags["level"] = "0";
            var lay1 = Way(5, "service", 5, null, (0, 100), (100, 100)); lay1.Tags["layer"] = "1";
            var lay0 = Way(6, "service", 5, null, (10, 101), (90, 101));
            CollectionAssert.IsEmpty(Dups(lvl1, lvl0, lay1, lay0));
            // Both covered, same deck: still a duplicate (406260966 on 1179790338).
            var covered2 = Way(406260966, "service", 5, null, (10, -1), (90, -1)); covered2.Tags["covered"] = "yes";
            CollectionAssert.AreEqual(new[] { (406260966L, 1179790338L) }, Dups(covered, covered2));
        }
    }
}
