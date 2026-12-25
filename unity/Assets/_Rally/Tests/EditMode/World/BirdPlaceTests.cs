using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using UnityEngine;

namespace Rally.Tests.World
{
    /// <summary>The 25 bird watching sites (owner 2026-12-25): the list of CHOOSE ROUTE (birdsites.json) against the birds' own table (BirdRules.Places).</summary>
    public class BirdPlaceTests
    {
        static List<Dictionary<string, object>> List()
            => ((List<object>)Json.Parse(File.ReadAllText(Path.Combine(Application.dataPath, "WebGLTemplates/Rally/birdsites.json")))).Cast<Dictionary<string, object>>().ToList();
        static int[] Months(Dictionary<string, object> s, string key) => s.Arr(key).Select(m => (int)(double)m).ToArray();
        static BirdPlace Place(string id) => BirdRules.Places.Single(p => p.Id == id);

        /// <summary>The cells one finds at a viewpoint: open water (the sea or a lake), its edge, a field, a bog or heath, a wood; outside: the same 4 km away, beyond the site.</summary>
        static IEnumerable<BirdSite> Cells(BirdPlace p, bool outside = false)
        {
            bool sea = p.Birds.Any(b => b.Species is BirdSpecies.Eider or BirdSpecies.Merganser), fell = p.Id is "hardangervidda" or "fokstumyra";
            BirdSite At(float water, bool field, float forest) => new BirdSite
            {
                Lat = p.Lat + (outside ? 0.036 : 0.0), Lon = p.Lon, GroundM = fell ? 950 : 3, TreeLineM = fell ? 1000 : 600, SeaM = sea ? 0 : BirdRules.FarSea,
                Water = water >= 1f, WaterShare = water, SeaShare = sea ? water : 0f, Field = field, Forest = forest,
            };
            yield return At(1f, false, 0f); yield return At(0.4f, false, 0f); yield return At(0f, true, 0f); yield return At(0f, false, 0.1f); yield return At(0f, false, 0.6f);
        }

        /// <summary>Groups per km² of the site's own kinds of birds, over the five cells.</summary>
        static float Total(BirdPlace p, DateTime day, bool outside = false)
        {
            float sum = 0f;
            foreach (var c in Cells(p, outside)) foreach (var b in p.Birds) sum += BirdRules.Rate(b.Species, c, day);
            return sum;
        }

        [Test]
        public void TheListAndTheBirdsKnowTheSame25Places()
        {
            var list = List();
            Assert.AreEqual(25, list.Count);
            CollectionAssert.AreEqual(list.Select(s => s.Str("id")), BirdRules.Places.Select(p => p.Id));
            CollectionAssert.AllItemsAreUnique(list.Select(s => s.Str("id")));
            foreach (var s in list)
            {
                string id = s.Str("id");
                var p = Place(id);
                var see = new LatLon((double)s.Arr("see")[0], (double)s.Arr("see")[1]);
                var start = s.Arr("start");
                Assert.AreEqual(p.Lat, see.Lat, 1e-9, id); Assert.AreEqual(p.Lon, see.Lon, 1e-9, id);
                Assert.IsTrue(NorwayOutline.Contains(see) || NorwayOutline.Rings.Any(r => r.Any(q => OsrmRouter.Haversine(q, see) < 12000)), id + " in Norway (the outline leaves the small islands out)");
                Assert.That(s.Num("km"), Is.InRange(1, 3), id);
                Assert.Greater(OsrmRouter.Haversine(new LatLon((double)start[0], (double)start[1]), see), s.Num("r") + 100, id + ": no stamp at the start");
                Assert.That((double)start[2], Is.InRange(0, 360), id);
                Assert.IsNotEmpty(s.Str("name")); Assert.IsNotEmpty(s.Str("region")); Assert.Less(s.Str("text").Length, 125, id);
                CollectionAssert.Contains(Months(s, "best"), (int)s.Num("go"), id + ": IN MAY and so on is a best month");
                CollectionAssert.IsEmpty(Months(s, "best").Intersect(Months(s, "quiet")), id);
            }
        }

        [Test]
        public void TheBirdsToLookForAreThereInTheBestMonths()
        {
            foreach (var s in List())
            {
                var p = Place(s.Str("id"));
                Assert.That(s.Arr("birds").Count, Is.InRange(4, 6), p.Id);
                foreach (string name in s.Arr("birds"))
                {
                    var bird = p.Birds.SingleOrDefault(b => BirdRules.Name(b.Species) == name);
                    Assert.IsNotNull(bird.Months, $"{p.Id}: {name}");
                    Assert.IsTrue(Months(s, "best").Any(m => bird.Months[m - 1] >= '2'), $"{p.Id}: {name} {bird.Months}");
                }
            }
        }

        [Test]
        public void InABestMonthThereAreTwelveKindsAndFarMoreBirdsThanElsewhere()
        {
            foreach (var s in List())
            {
                var p = Place(s.Str("id"));
                int most = 0;
                foreach (int m in Months(s, "best"))
                {
                    var day = new DateTime(2026, m, 15, 12, 0, 0);
                    most = Math.Max(most, p.Birds.Count(b => Cells(p).Any(c => BirdRules.PlaceRate(b.Species, c, day) > 0f)));
                    float here = Total(p, day), elsewhere = Total(p, day, true);
                    Assert.Greater(here, 2f * elsewhere, $"{p.Id} month {m}: {here:0} groups against {elsewhere:0}");
                }
                Assert.GreaterOrEqual(most, 12, p.Id);
                foreach (int m in Months(s, "quiet"))
                    Assert.Less(p.Birds.Sum(b => b.Months[m - 1] - '0'), 0.5f * Months(s, "best").Max(k => p.Birds.Sum(b => b.Months[k - 1] - '0')), $"{p.Id}: quiet in month {m}");
            }
        }

        [Test]
        public void NoSpeciesOutsideItsMonthsAndNoBirdsOfPreyOrOwls()
        {
            foreach (var p in BirdRules.Places)
            {
                CollectionAssert.AllItemsAreUnique(p.Birds.Select(b => b.Species), p.Id);
                foreach (var (species, months) in p.Birds)
                {
                    StringAssert.IsMatch("^[0-9]{12}$", months, $"{p.Id}: {species}");
                    Assert.AreNotEqual("000000000000", months, $"{p.Id}: {species}");
                    Assert.IsFalse(BirdRules.Raptor(species) || BirdRules.WinterHunter(species) || BirdRules.Guild(species) == WildGuild.Raptor, $"{p.Id}: {species} is not told");
                    for (var day = new DateTime(2026, 1, 1, 12, 0, 0); day.Year == 2026; day = day.AddDays(1))
                        if (months[day.Month - 1] == '0')
                            foreach (var c in Cells(p)) Assert.AreEqual(0f, BirdRules.PlaceRate(species, c, day), $"{p.Id}: {species} on {day:d MMMM}");
                }
            }
        }

        [Test]
        public void ASiteAddsItsOwnGroupsAndLeavesTheOthersWhereTheyWere()
        {
            var p = Place("tautra");
            var day = new DateTime(2026, 5, 15, 12, 0, 0);
            var shore = Cells(p).ElementAt(1);
            Assert.IsNull(BirdRules.PlaceAt(p.Lat + 0.02, p.Lon, out _), "2.2 km away");
            int extra = 0, waders = 0;
            for (int i = 0; i < 400; i++)
            {
                List<BirdGroup> all = new List<BirdGroup>(), again = new List<BirdGroup>();
                BirdRules.PlanCell(i, 3, shore, day, 1f, all);
                BirdRules.PlanCell(i, 3, shore, day, 1f, again);
                CollectionAssert.AreEqual(all.Select(g => g.Seed), again.Select(g => g.Seed), "the same for every player");
                foreach (var g in all) Assert.Greater(BirdRules.Rate(g.Species, shore, day), 0f, g.Species.ToString());
                extra += all.Count(g => g.Place); waders += all.Count(g => g.Place && BirdRules.Wader(g.Species));
            }
            Assert.Greater(waders, 40);
            Assert.Greater(extra, waders);
        }
    }
}
