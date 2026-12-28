using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Rally.Core;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace Rally.Tests.Core
{
    /// <summary>The timers that are always on (owner 2026-12-27): what a section counts, what the lines say, and that they cost next to nothing.</summary>
    public class FrameTimesTests
    {
        static readonly long Ms = Stopwatch.Frequency / 1000;

        [SetUp] public void On() { FrameTimes.Reset(); FrameTimes.On = true; FrameTimes.EndFrame(0.01f); }
        [TearDown] public void Off() { FrameTimes.On = false; FrameTimes.Reset(); }

        [Test]
        public void ASectionCountsItsOwnTimeOnly()
        {
            var s = FrameTimes.Into = new FrameTimes.Sum();
            // world 0-20 ms with trees 2-7 and planting 8-11, of which 1 ms is houses; then signs 20-24.
            FrameTimes.Stop(".veg.render", 2 * Ms, 7 * Ms); FrameTimes.Stop(".ov.buildings", 9 * Ms, 10 * Ms); FrameTimes.Stop(".scatter", 8 * Ms, 11 * Ms);
            FrameTimes.Stop("world.update", 0, 20 * Ms); FrameTimes.Stop("signs.update", 20 * Ms, 24 * Ms);
            FrameTimes.EndFrame(0.030f);
            Assert.AreEqual(12, s.Of("world.update"), 1e-6); Assert.AreEqual(5, s.Of(".veg.render"), 1e-6); Assert.AreEqual(2, s.Of(".scatter"), 1e-6);
            Assert.AreEqual(1, s.Of(".ov.buildings"), 1e-6); Assert.AreEqual(4, s.Of("signs.update"), 1e-6);
            FrameTimes.Stop("signs.update", 0, 2 * Ms); FrameTimes.EndFrame(0.010f);
            Assert.AreEqual(6, s.Of("signs.update"), 1e-6, "summed over the pictures"); Assert.AreEqual(12, s.Of("world.update"), 1e-6); Assert.AreEqual(20, s.AvgMs, 1e-3); Assert.AreEqual(2, s.Frames);
            StringAssert.StartsWith("the landscape 6.0, road signs 3.0, trees 2.5", s.Most(5, 2, 0.05)); StringAssert.DoesNotContain("houses", s.Most(4, 2, 0.6));
        }

        [Test]
        public void TheLineSaysMeasuredOnlyWhereItIs()
        {
            var s = FrameTimes.Into = new FrameTimes.Sum(); FrameTimes.Stop(".veg.render", 0, 8 * Ms); FrameTimes.EndFrame(0.040f);
            string line = FrameTimes.Line(s, float.NaN, "this browser does not offer it");
            StringAssert.Contains("25 frames a second, 40.0 ms each", line); StringAssert.Contains("graphics chip not measured: this browser does not offer it", line); StringAssert.Contains("most: trees 8.0", line);
            StringAssert.Contains("graphics chip 12.5 ms, measured", FrameTimes.Line(s, 12.5f, null));
        }

        [Test]
        public void ASlowPictureIsNamedByItsCulprit_AHiddenPageIsNot()
        {
            FrameTimes.EndFrame(0.099f); Assert.IsNull(FrameTimes.TakeSlow());
            FrameTimes.Stop(".ov.buildings", 0, 90 * Ms); FrameTimes.Stop(".veg.render", 90 * Ms, 95 * Ms); FrameTimes.EndFrame(0.143f); FrameTimes.EndFrame(0.120f); FrameTimes.EndFrame(30f);
            string line = FrameTimes.TakeSlow(); StringAssert.Contains("143 ms", line); StringAssert.Contains("houses, 90 ms", line); StringAssert.Contains("1 more over 100 ms", line);
            Assert.IsNull(FrameTimes.TakeSlow());
        }

        [Test]
        public void ManyPicturesAllocateNothing_AndTheCostIsKnown()
        {
            FrameTimes.Into = new FrameTimes.Sum(); FrameTimes.Calibrate();
            void Picture() { for (int i = 0; i < 40; i++) { long t = FrameProbe.Start(); FrameProbe.Stop(i % 2 == 0 ? "ui" : "markers", t); } FrameProbe.EndFrame(0.016f); }
            Picture();
            Assert.That(Picture, Is.Not.AllocatingGCMemory());
            for (int i = 0; i < 200; i++) Picture();
            UnityEngine.Debug.Log("[timers] " + FrameTimes.CostLine); Assert.Greater(FrameTimes.CostMs, 0); Assert.Less(FrameTimes.CostMs, 0.1, "under 0.1 ms a picture here");
        }

        [Test]
        public void EverySectionOfTheGameHasPlainWords()
        {
            var bare = new SortedSet<string>();
            foreach (var f in Directory.GetFiles(Path.Combine(Application.dataPath, "_Rally/Runtime"), "*.cs", SearchOption.AllDirectories))
                foreach (Match m in Regex.Matches(File.ReadAllText(f), @"FrameProbe\.(?:Stop|Next)\(([^;]*?), (?:ref )?t\w*\)"))
                    foreach (Match n in Regex.Matches(m.Groups[1].Value, "\"(\\.?[a-z][\\w.]*)\"")) if (!FrameTimes.HasWords(n.Groups[1].Value)) bare.Add(n.Groups[1].Value);
            Assert.IsEmpty(bare, "give these words in FrameTimes: " + string.Join(" ", bare));
        }
    }
}
