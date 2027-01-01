using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Rally.Core;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Tests.Edit
{
    /// <summary>No water drawn inside road tubes (owner 2026-12-24, Oslo: Operatunnelen dives under the sea's plane).</summary>
    public class DryTubesTests
    {
        static readonly double2 O = new double2(262000, 6649000);

        /// <summary>5 m pieces along a plan curve and a profile, s = 0 .. length.</summary>
        static List<TunnelPiece> Tube(double length, System.Func<double, double2> plan, System.Func<double, double> height)
        {
            var l = new List<TunnelPiece>();
            for (double s = 0; s < length; s += 5)
                l.Add(new TunnelPiece { A = O + plan(s), B = O + plan(s + 5), Ya = (float)height(s), Yb = (float)height(s + 5), Half = 3.5f });
            return l;
        }

        static readonly System.Func<double, double2> Bend = s => new double2(400 * math.sin(s / 400), 400 - 400 * math.cos(s / 400));
        static readonly System.Func<double, double> Dive = s => 4 - 12 * math.sin(math.PI * s / 600);   // 4 m, down to −8 m, up again

        [Test]
        public void NoSeaIsLeftInATubeThatDivesUnderIt()
        {
            var all = Tube(600, Bend, Dive);
            var wet = all.FindAll(p => DryTubes.Wet(p, Water.SeaLevel));
            Assert.Less(wet.Count, all.Count, "pieces the water does not reach are left out");
            var runs = new List<DryTubes.Run>(); DryTubes.Join(wet, runs);
            Assert.Less(runs.Count, wet.Count / 2, "straight pieces are joined");
            float inner = RoadConstants.TunnelHalf(3.5f), crown = RoadConstants.TunnelCrown(3.5f); int under = 0;
            foreach (var p in all)
                for (int side = -1; side <= 1; side++)
                    for (double u = 0; u <= 1; u += 0.25)
                    {
                        double2 d = math.normalize(p.B - p.A), q = math.lerp(p.A, p.B, u) + new double2(-d.y, d.x) * side * inner;
                        double floor = math.lerp(p.Ya, p.Yb, u);
                        if (Water.SeaLevel <= floor || Water.SeaLevel >= floor + crown) continue;
                        under++;
                        Assert.IsTrue(runs.Exists(r => DryTubes.Inside(r, q, Water.SeaLevel)), $"water at {q - O}, floor {floor:0.0}");
                    }
            Assert.Greater(under, 100);
        }

        [Test]
        public void NoWedgeOfSeaIsLeftAtTheWallOnTheOutsideOfABend()
        {
            // 59.90667, 10.74151: a thin blue line on the wall, where two straight runs meet at an angle.
            var runs = new List<DryTubes.Run>();
            var tube = Tube(400, s => new double2(150 * math.sin(s / 150), 150 - 150 * math.cos(s / 150)), s => -3); DryTubes.Join(tube, runs);
            float inner = RoadConstants.TunnelHalf(3.5f);
            foreach (var p in tube)
                for (int side = -1; side <= 1; side += 2)
                    for (double u = 0; u <= 1; u += 0.1)
                    {
                        double2 d = math.normalize(p.B - p.A), q = math.lerp(p.A, p.B, u) + new double2(-d.y, d.x) * side * (inner + 0.3);
                        Assert.IsTrue(runs.Exists(r => DryTubes.Inside(r, q, Water.SeaLevel)), $"water at the wall, {q - O}");
                    }
        }

        [Test]
        public void TheSeaBesideAndOverATubeStays()
        {
            var runs = new List<DryTubes.Run>();
            var tube = Tube(100, s => new double2(s, 0), s => -3); DryTubes.Join(tube, runs);
            Assert.AreEqual(1, runs.Count, "a straight, level tube is one run");
            Assert.IsTrue(DryTubes.Inside(runs[0], O + new double2(50, 0), Water.SeaLevel));
            Assert.IsFalse(DryTubes.Inside(runs[0], O + new double2(50, 12), Water.SeaLevel), "beside it");
            Assert.IsFalse(DryTubes.Inside(runs[0], O + new double2(-4, 0), Water.SeaLevel), "in front of it");
            Assert.IsFalse(DryTubes.Wet(new TunnelPiece { A = O, B = O + new double2(5, 0), Ya = -40, Yb = -40, Half = 3.5f }, Water.SeaLevel), "the fjord over a deep tube is not in it");
        }

        [Test]
        public void ALakeInATubeUnderThinGroundIsLeftOutToo()
        {
            var p = new TunnelPiece { A = O, B = O + new double2(5, 0), Ya = 120, Yb = 120, Half = 3.5f };
            Assert.IsTrue(DryTubes.Wet(p, 123f));
            Assert.IsFalse(DryTubes.Wet(p, 160f), "deep in the rock no lake stands in it");
        }

        [Test]
        public void EveryPieceIsInOneRunWhateverTheOrder()
        {
            var tube = Tube(600, Bend, Dive);
            var fork = Tube(100, s => Bend(300) + new double2(s, -0.4 * s), s => Dive(300)); tube.AddRange(fork);
            var rnd = new System.Random(5);
            for (int i = tube.Count - 1; i > 0; i--) { int j = rnd.Next(i + 1); (tube[i], tube[j]) = (tube[j], tube[i]); }
            var runs = new List<DryTubes.Run>(); DryTubes.Join(tube, runs);
            foreach (var p in tube)
            {
                var m = (p.A + p.B) / 2;
                Assert.IsTrue(runs.Exists(r => DryTubes.Inside(r, m, (p.Ya + p.Yb) / 2 + 1)), $"piece at {m - O}");
            }
            double len = 0; foreach (var r in runs) len += math.distance(r.A, r.B);
            double sum = 0; foreach (var p in tube) sum += math.distance(p.A, p.B);
            Assert.AreEqual(sum, len, 1, "no piece twice");
        }

        [Test]
        public void TheShaderTestsTheSameBox()
        {
            string s = File.ReadAllText("Assets/_Rally/Runtime/World/Shaders/Water.shader");
            Assert.AreEqual(DryTubes.Max.ToString(), Regex.Match(s, @"#define MAX_DRY_TUBES (\d+)").Groups[1].Value);
            StringAssert.Contains("t < -2.5 || t > len + 2.5", s); Assert.AreEqual(2.5f, DryTubes.Overlap);
            StringAssert.Contains("over > -1 && over < b.w", s); Assert.AreEqual(1f, DryTubes.Margin);
            StringAssert.Contains("DryTubeClip(i.positionWS);", s);
        }

        static List<DryTubes.Run> Ramp(System.Func<double2, float> ground, System.Func<double, double> road)
        {
            var runs = new List<DryTubes.Run>(); DryTubes.Cuttings(Tube(100, s => new double2(s, 0), road), u => ground(new double2(u.E, u.N) - O), runs); return runs;
        }
        static bool Left(List<DryTubes.Run> runs, double e, double n) => runs.Exists(r => DryTubes.Inside(r, O + new double2(e, n), Water.SeaLevel));

        [Test]
        public void TheSeaDoesNotStandInACuttingOnDryGround()
        {
            // A trough from 1 m over the sea down to 4 m under it, in ground 2 m over it (Bjørvika, 59.90597, 10.74419).
            var runs = Ramp(p => 2f, s => 1.4 - 0.055 * s);
            for (double e = 1; e < 100; e += 3) foreach (double n in new[] { -12.0, -5, 0, 5, 12 }) Assert.IsTrue(Left(runs, e, n), $"water at {e}, {n}");
            Assert.IsFalse(Left(runs, 50, 40), "far beside it");
            Assert.IsFalse(runs.Exists(r => DryTubes.Inside(r, O + new double2(5, 0), 12f)), "a lake 12 m up stays");
        }

        [Test]
        public void ARoadUnderTheSeaIsDryThoughTheSeaLiesBesideIt()
        {
            var runs = Ramp(p => p.y > 4 ? 0f : 2f, s => -5f);
            for (double e = 1; e < 100; e += 3) { Assert.IsTrue(Left(runs, e, 4.5), "the shoulder"); Assert.IsTrue(Left(runs, e, 0)); Assert.IsFalse(Left(runs, e, 12), "the sea"); }
        }

        [Test]
        public void TheTroughInTheTerrainItselfIsNoSea()
        {
            // The 1 m terrain has the trough: its bottom under the sea, its sides through 0, dry ground beyond.
            var runs = Ramp(p => math.min(2f, -4f + 0.6f * (float)math.abs(p.y - 3)), s => -3.9);
            for (double e = 1; e < 100; e += 3) foreach (double n in new[] { -12.0, -6, 0, 6, 12 }) Assert.IsTrue(Left(runs, e, n), $"water at {e}, {n}");
            Assert.Greater(Ramp(p => 0.2f + (math.abs(p.y) > 6 ? 2 : 0), s => -1).Count, 0, "a narrow flat bottom near 0");
        }

        [Test]
        public void TheSeaBesideACuttingStays()
        {
            // The quay's edge 15 m north of the road: real water from there on.
            var runs = Ramp(p => p.y > 15 ? 0f : 2f, s => -3f);
            for (double e = 1; e < 100; e += 3) { Assert.IsTrue(Left(runs, e, 9), "in the cutting"); Assert.IsTrue(Left(runs, e, -12)); for (double n = 15; n < 40; n += 2) Assert.IsFalse(Left(runs, e, n), $"the sea at {e}, {n}"); }
        }

        [Test]
        public void ARoadOnTheSeaOrOverTheGroundGetsNone()
        {
            Assert.AreEqual(0, Ramp(p => 0f, s => 0.95f).Count, "a causeway: its own ground is sea");
            Assert.AreEqual(0, Ramp(p => 1f, s => 1.2f).Count, "a low road that is in no cutting");
        }
    }
}
