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
    }
}
