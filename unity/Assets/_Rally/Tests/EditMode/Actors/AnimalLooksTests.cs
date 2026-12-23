using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Rally.Actors;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Tests.Edit.Actors
{
    /// <summary>
    /// How the mammals look (owner 2026-12-23: "Try to refresh all the mammals so they look more realistic"): the antlers' and the coats' year, three levels of detail
    /// inside their budgets, sound meshes, feet that do not slide.
    /// </summary>
    public class AnimalLooksTests
    {
        static readonly ActorKind[] Kinds = (ActorKind[])Enum.GetValues(typeof(ActorKind));

        /// <summary>The triangles of each kind's one mesh until 2026-12-23 (female, male): from 24 m on an animal must not cost more than that.</summary>
        static (int female, int male) Before(ActorKind k) => k switch
        {
            ActorKind.Moose => (2748, 2996), ActorKind.Muskox => (2662, 2662), ActorKind.Reindeer => (2928, 2928), ActorKind.Bear => (2220, 2220), ActorKind.Wolf => (2000, 2000),
            ActorKind.RoeDeer => (1952, 2156), ActorKind.RedDeer => (1942, 2314), ActorKind.Sheep => (2068, 2148), ActorKind.Lynx => (1972, 1972), _ => (1870, 1870),
        };

        [Test]
        public void AntlersBySexAndSeason()
        {
            Antlers A(ActorKind k, bool male, int month) => AnimalLooks.AntlersOf(k, male, month);
            for (int m = 1; m <= 12; m++)
            {
                foreach (var k in new[] { ActorKind.Moose, ActorKind.RedDeer, ActorKind.RoeDeer }) Assert.AreEqual(Antlers.None, A(k, false, m), $"{k} female, month {m}");
                foreach (var k in new[] { ActorKind.Muskox, ActorKind.Bear, ActorKind.Wolf, ActorKind.Sheep, ActorKind.Lynx, ActorKind.Fox }) Assert.AreEqual(Antlers.None, A(k, true, m), $"{k}");
            }
            Assert.AreEqual(Antlers.Hard, A(ActorKind.Moose, true, 9), "the rut"); Assert.AreEqual(Antlers.None, A(ActorKind.Moose, true, 1), "a moose bull has cast his by the new year"); Assert.AreEqual(Antlers.Velvet, A(ActorKind.Moose, true, 6));
            Assert.AreEqual(Antlers.Hard, A(ActorKind.RedDeer, true, 10)); Assert.AreEqual(Antlers.Hard, A(ActorKind.RedDeer, true, 2), "a stag keeps his over the winter"); Assert.AreEqual(Antlers.None, A(ActorKind.RedDeer, true, 4)); Assert.AreEqual(Antlers.Velvet, A(ActorKind.RedDeer, true, 6));
            Assert.AreEqual(Antlers.Hard, A(ActorKind.RoeDeer, true, 6)); Assert.AreEqual(Antlers.None, A(ActorKind.RoeDeer, true, 11)); Assert.AreEqual(Antlers.Velvet, A(ActorKind.RoeDeer, true, 1));
            Assert.AreEqual(Antlers.Hard, A(ActorKind.Reindeer, true, 10)); Assert.AreEqual(Antlers.None, A(ActorKind.Reindeer, true, 1), "the bulls cast after the rut");
            Assert.AreEqual(Antlers.Hard, A(ActorKind.Reindeer, false, 1), "the cows keep theirs"); Assert.AreEqual(Antlers.Hard, A(ActorKind.Reindeer, false, 4), "into spring"); Assert.AreEqual(Antlers.Velvet, A(ActorKind.Reindeer, false, 7));
        }

        [Test]
        public void CoatsBySeason()
        {
            DateTime jan = new DateTime(2026, 1, 15), jul = new DateTime(2026, 7, 15);
            foreach (var k in Kinds) Assert.IsFalse(AnimalLooks.WinterCoat(k, jul), $"{k} in July");
            foreach (var k in new[] { ActorKind.Moose, ActorKind.Reindeer, ActorKind.Wolf, ActorKind.RoeDeer, ActorKind.RedDeer, ActorKind.Lynx, ActorKind.Fox }) Assert.IsTrue(AnimalLooks.WinterCoat(k, jan), $"{k} in January");
            float Lum(ActorKind k, bool winter)
            {
                var s = AnimalLooks.Shape(k, true, winter, Antlers.None, 1);
                float sum = 0f; int n = 0;
                for (int i = 0; i < s.P.Length; i++) if (s.Part[i] == AnimalMesh.Part.Body && math.abs(s.N[i].y) < 0.6f) { var c = s.Coat[i].C; sum += 0.3f * c.r + 0.59f * c.g + 0.11f * c.b; n++; }
                return sum / n;
            }
            Assert.Greater(Lum(ActorKind.Reindeer, true), Lum(ActorKind.Reindeer, false) * 1.25f, "reindeer pale in winter");
            float Red(bool winter)
            {
                var s = AnimalLooks.Shape(ActorKind.RoeDeer, false, winter, Antlers.None, 1);
                return s.Coat.Where((c, i) => s.Part[i] == AnimalMesh.Part.Body && math.abs(s.N[i].x) > 0.7f).Average(c => c.C.r - (float)c.C.b);
            }
            Assert.Greater(Red(false), 70f, "roe deer red-brown in summer"); Assert.Less(Red(true), 45f, "grey-brown in winter");
        }

        static IEnumerable<(ActorKind kind, bool male, bool winter, Antlers antlers)> Looks()
        {
            foreach (var k in Kinds)
                foreach (bool male in new[] { false, true })
                    foreach (int month in new[] { 1, 6, 10 })
                        yield return (k, male, AnimalLooks.WinterCoat(k, new DateTime(2026, month, 1)), AnimalLooks.AntlersOf(k, male, month));
        }

        [Test]
        public void ThreeLevelsInsideTheirBudgetsAndSound()
        {
            var lines = new List<string>();
            foreach (var (kind, male, winter, antlers) in Looks().Distinct())
            {
                var count = new int[3];
                for (int lod = 0; lod < 3; lod++)
                {
                    var s = AnimalLooks.Shape(kind, male, winter, antlers, lod);
                    string who = $"{kind} {(male ? "male" : "female")}{(winter ? " winter" : "")} {antlers} LOD{lod}";
                    count[lod] = s.T.Length / 3;
                    foreach (var p in s.P) Assert.IsTrue(math.all(math.isfinite(p)) && math.all(math.abs(p) < 4f), who);
                    foreach (var n in s.N) Assert.AreEqual(1f, math.length(n), 0.01f, who);
                    foreach (var w in s.W) { Assert.AreEqual(1f, w.weight0 + w.weight1, 1e-3f, who); Assert.Less(math.max(w.boneIndex0, w.boneIndex1), AnimalRig.Bones, who); }
                    Assert.AreEqual(0f, s.P.Min(p => p.y), 0.02f, who + ": feet on the ground");
                }
                var before = Before(kind);
                Assert.LessOrEqual(count[0], 4300, $"{kind}: the near mesh");
                Assert.Less(count[1], male ? before.male : before.female, $"{kind}: from {AnimalView.NearM} m on cheaper than the old mesh");
                Assert.Less(count[2], count[1] * 0.55f, $"{kind}: the far mesh");
                lines.Add($"{kind} {(male ? "male" : "female")}{(winter ? " winter" : "")} {antlers}: {count[0]} / {count[1]} / {count[2]} triangles (was {(male ? before.male : before.female)})");
            }
            TestContext.WriteLine(string.Join("\n", lines));
        }

        [Test]
        public void TheLevelFollowsTheDistanceAndTheDevice()
        {
            Assert.AreEqual(0, AnimalView.LodAt(10f, false, -1)); Assert.AreEqual(1, AnimalView.LodAt(40f, false, -1)); Assert.AreEqual(2, AnimalView.LodAt(120f, false, -1));
            Assert.AreEqual(1, AnimalView.LodAt(5f, true, -1), "never the near mesh on the phone budget"); Assert.AreEqual(2, AnimalView.LodAt(60f, true, -1));
            Assert.AreEqual(0, AnimalView.LodAt(25f, false, 0), "no flicker at the edge"); Assert.AreEqual(1, AnimalView.LodAt(25f, false, 1));
        }

        /// <summary>A foot on the ground goes back as fast as the animal goes forward: within 12 % of the speed on average, in a walk (and a trot for the fox and the wolf).</summary>
        [Test]
        public void StandingFeetDoNotSlide()
        {
            foreach (var kind in Kinds)
            {
                var rig = AnimalRig.For(kind); var gait = AnimalGait.For(kind);
                float speed = ActorSpec.For(kind).WalkSpeed, dt = 1f / 120f, slide = 0f; int n = 0;
                AnimalPose was = default;
                for (int i = 0; i < 600; i++)
                {
                    var p = gait.Step(dt, speed, 0f, -1f);
                    if (i > 120)
                        for (int leg = 0; leg < 4; leg++)
                        {
                            float3 a = rig.Foot(was, leg), b = rig.Foot(p, leg);
                            if (a.y > 0.004f || b.y > 0.004f) continue;
                            slide += math.abs((b.z - a.z) / dt + speed); n++;
                        }
                    was = p;
                }
                Assert.Greater(n, 400, $"{kind}: feet on the ground");
                Assert.Less(slide / n / speed, 0.12f, $"{kind}: slides {slide / n / speed:P0} of its speed");
            }
        }

        /// <summary>The cost of a kind's meshes: how long they take to build and what they hold.</summary>
        [Test]
        public void BuildingIsQuickAndSmall()
        {
            var lines = new List<string>();
            foreach (var kind in Kinds)
            {
                long bytes = 0; var ms = new double[3];
                for (int lod = 2; lod >= 0; lod--)
                {
                    var t = System.Diagnostics.Stopwatch.StartNew();
                    var mesh = AnimalLooks.Build(kind, true, false, AnimalLooks.AntlersOf(kind, true, 9), lod);
                    ms[lod] = t.Elapsed.TotalMilliseconds;
                    bytes += UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(mesh);
                    UnityEngine.Object.DestroyImmediate(mesh);
                }
                lines.Add($"{kind}: built in {ms[0]:0.0} / {ms[1]:0.0} / {ms[2]:0.0} ms, {bytes / 1024} KB for the three levels");
                Assert.Less(bytes, 1024 * 1024, $"{kind}");
            }
            Debug.Log("AnimalLooksTests: " + string.Join("; ", lines));
            TestContext.WriteLine(string.Join("\n", lines));
        }
    }
}
