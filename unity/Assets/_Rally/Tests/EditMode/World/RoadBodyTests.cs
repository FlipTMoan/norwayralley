using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Rally.Core;
using UnityEngine;

namespace Rally.Tests.World
{
    /// <summary>
    /// The road body's cross section (Core/RoadBody, plan_20261212_embankment §3.1): the band exact, continuous in the offset and in the
    /// ground, the fill face 1:3 to the knee then 1:1.5, the cut 1:2 (rock 5:1), the shallow and deep ditch, the end wall at the reach,
    /// the mound by road kind and the ditch switch; and the HLSL twin's numbers (World/Shaders/RoadBody.hlsl) against the C# constants.
    /// </summary>
    public class RoadBodyTests
    {
        const float Top = 100f, Reach = 10f;
        static readonly uint[] Specs =
        {
            RoadBody.Body, RoadBody.Body | RoadBody.Ditches, RoadBody.Body | RoadBody.Ditches | RoadBody.Deep, RoadBody.Body | RoadBody.Rock,
            RoadBody.Body | RoadBody.Ditches | RoadBody.Rock, RoadBody.Body | RoadBody.DitchLeft, RoadBody.Body | RoadBody.DitchRight | RoadBody.Deep,
        };

        static float H(float ground, float x, uint flags, float u = 1f) => RoadBody.Height(Top, ground, x, flags, u, Reach);

        [Test]
        public void Band_IsExactlyTheTop_WhateverTheGround()
        {
            foreach (var f in Specs)
                foreach (float g in new[] { 80f, 99.9f, 100f, 100.3f, 130f })
                    foreach (float x in new[] { -3f, -0.01f, 0f })
                        Assert.AreEqual(Top, H(g, x, f), 0f, $"flags {f} ground {g} x {x}");
        }

        [Test]
        public void Continuous_InTheOffset_AndInTheGround()
        {
            foreach (var f in Specs)
                foreach (float u in new[] { 1f, -1f })
                {
                    for (float g = Top - 8f; g <= Top + 8f; g += 0.37f)
                    {
                        float prev = H(g, 0f, f, u);
                        for (float x = 0.001f; x <= Reach + 2f; x += 0.001f)
                        {
                            float h = H(g, x, f, u);
                            if (!(Mathf.Abs(h - prev) < 0.0055f)) Assert.Fail($"a step in x at x={x} ground {g} flags {f} u {u}: {prev} -> {h}");   // ≤ 5:1 slope over 1 mm
                            prev = h;
                        }
                    }
                    for (float x = 0.05f; x <= Reach + 1f; x += 0.45f)
                    {
                        float prev = H(Top - 8f, x, f, u);
                        for (float g = Top - 8f + 0.001f; g <= Top + 8f; g += 0.001f)
                        {
                            float h = H(g, x, f, u);
                            // Continuous, with a bounded gain: a ditch at a fill's toe moves out 3 m per metre the ground falls, so its slopes move
                            // the height by up to 2.5 mm per mm of ground (soil), 16 mm per mm with a 5:1 rock back slope. A step would not shrink with
                            // the 1 mm step of the ground.
                            float gain = (f & RoadBody.Rock) != 0 && (f & RoadBody.Ditches) != 0 ? 0.0165f : 0.0026f;
                            if (!(Mathf.Abs(h - prev) <= gain)) Assert.Fail($"a jump in the ground at {g} x {x} flags {f} u {u}: {prev} -> {h}");
                            prev = h;
                        }
                    }
                }
        }

        /// <summary>The carve's quick claim test answers what the height does: the body differs from the ground exactly where it claims
        /// (away from the boundary itself, where float rounding may go either way).</summary>
        [Test]
        public void Claims_IsWhereTheHeightIsNotTheGround()
        {
            int checkedCells = 0;
            foreach (var f in Specs)
                foreach (float u in new[] { 1f, -1f })
                    for (float g = Top - 8f; g <= Top + 8f; g += 0.0731f)
                        for (float x = 0.013f; x <= Reach + 1f; x += 0.0371f)
                        {
                            float h = RoadBody.Height(Top, g, x, f, u, Reach);
                            bool claims = RoadBody.Claims(Top, g, x, f, u, Reach);
                            if (claims == (h != g)) { checkedCells++; continue; }
                            if (Mathf.Abs(h - g) < 1e-4f) continue;   // at the toe / the end of the ditch: the same height either way
                            Assert.Fail($"flags {f} u {u} ground {g} x {x}: claims {claims}, height {h}");
                        }
            Assert.Greater(checkedCells, 100000);
        }

        [Test]
        public void FillFace_NeverAboveTheCutFace()
        {
            foreach (var f in Specs)
                foreach (float u in new[] { 1f, -1f })
                    for (float x = 0f; x <= Reach; x += 0.05f)
                        if (!(RoadBody.Lower(Top, x) <= RoadBody.Upper(Top, x, f, u) + 1e-5f)) Assert.Fail($"flags {f} u {u} x {x}");
        }

        [Test]
        public void Fill_OneInThreeToTheKnee_ThenOneInOneAndAHalf_ToTheToe()
        {
            float ground = Top - 3f;   // a 3 m embankment: 1.5 m at 1:3 (4.5 m), 1.5 m at 1:1.5 (2.25 m): the toe at 6.75 m
            Assert.AreEqual(Top - 1f, H(ground, 3f, RoadBody.Body), 1e-4f, "1:3 near the top");
            Assert.AreEqual(Top - 1.5f, H(ground, 4.5f, RoadBody.Body), 1e-4f, "the knee at 1.5 m of height");
            Assert.AreEqual(Top - 2.5f, H(ground, 6f, RoadBody.Body), 1e-4f, "1:1.5 below the knee");
            Assert.AreEqual(ground, H(ground, 6.75f, RoadBody.Body), 1e-4f, "the toe meets the ground");
            Assert.AreEqual(ground, H(ground, 8f, RoadBody.Body), 0f, "beyond the toe: untouched");
            Assert.IsFalse(RoadBody.Claims(Top, ground, 8f, RoadBody.Body, 1f, Reach), "beyond the toe the body does not claim the cell");
            Assert.IsTrue(RoadBody.Claims(Top, ground, 5f, RoadBody.Body, 1f, Reach), "on the face it does");
            // Planar: equal steps on each face.
            float a = H(ground, 1f, RoadBody.Body), b = H(ground, 2f, RoadBody.Body), c = H(ground, 3f, RoadBody.Body);
            Assert.AreEqual(a - b, b - c, 1e-4f, "a plane, not an S");
        }

        [Test]
        public void MoundOnFlatGround_NoDitch_AOneInThreeFaceToTheGround()
        {
            float ground = Top - 0.4f;
            Assert.AreEqual(Top - 0.2f, H(ground, 0.6f, RoadBody.Body), 1e-4f);
            Assert.AreEqual(ground, H(ground, 1.2f, RoadBody.Body), 1e-4f, "0.4 m down over 1.2 m");
            Assert.AreEqual(ground, H(ground, 3f, RoadBody.Body), 0f, "then the natural ground");
        }

        [Test]
        public void ShallowDitch_HalfAMetreUnderTheBand_EightyCentimetreBottom_ThenTheBackSlope()
        {
            uint f = RoadBody.Body | RoadBody.Ditches;
            float ground = Top;   // ground at the band's height: the ditch is cut into it
            Assert.AreEqual(Top - 0.25f, H(ground, 0.75f, f), 1e-4f, "inner slope 1:3");
            Assert.AreEqual(Top - 0.5f, H(ground, 1.5f, f), 1e-4f, "bottom: 0.5 m under the band");
            Assert.AreEqual(Top - 0.5f, H(ground, 2.3f, f), 1e-4f, "0.8 m of bottom");
            Assert.AreEqual(Top - 0.25f, H(ground, 2.8f, f), 1e-4f, "back slope 1:2");
            Assert.AreEqual(ground, H(ground, 3.3f, f), 1e-4f, "back at the ground");
            // Deep: 1 m under the band, 0.5 m bottom.
            uint d = f | RoadBody.Deep;
            Assert.AreEqual(Top - 1f, H(ground, 3f, d), 1e-4f, "deep: 1 m down at 3 m");
            Assert.AreEqual(Top - 1f, H(ground, 3.5f, d), 1e-4f, "deep: 0.5 m bottom");
            // Only on its side.
            uint left = RoadBody.Body | RoadBody.DitchLeft;
            Assert.AreEqual(Top - 0.5f, H(ground, 2f, left, u: 1f), 1e-4f, "left: the ditch");
            Assert.AreEqual(Top, H(ground, 2f, left, u: -1f), 1e-4f, "right: no ditch, the ground (at the band's height)");
        }

        /// <summary>Owner 2026-12-14: the ditch depth is measured from the natural ground. On a fill (or a road on its mound over flat
        /// land) the face runs down to its toe and the ditch is cut into the ground there; in a cut it stays at the band's foot (N200).</summary>
        [Test]
        public void Ditch_FromTheNaturalGround_AtTheToeOfTheFill()
        {
            uint f = RoadBody.Body | RoadBody.Ditches;
            float g = Top - 0.5f;   // a road on its 0.5 m mound over flat ground: the toe 1.5 m out (1:3)
            Assert.AreEqual(g, H(g, 1.5f, f), 1e-4f, "the face meets the ground at its toe");
            Assert.AreEqual(g - 0.5f / 3f, H(g, 2f, f), 1e-4f, "the inner slope 1:3 into the ground");
            Assert.AreEqual(g - 0.5f, H(g, 3f, f), 1e-4f, "the bottom 0.5 m under the natural ground");
            Assert.AreEqual(g - 0.5f, H(g, 3.8f, f), 1e-4f, "0.8 m of bottom");
            Assert.AreEqual(g - 0.25f, H(g, 4.3f, f), 1e-4f, "the back slope 1:2");
            Assert.AreEqual(g, H(g, 4.8f, f), 1e-4f, "back at the ground");
            Assert.AreEqual(g, H(g, 6f, f), 0f, "then untouched");
            Assert.AreEqual(g - 1f, H(g, 4.5f, f | RoadBody.Deep), 1e-4f, "deep: 1 m under the ground");
            float low = Top - 3f;   // a 3 m fill: toe at 6.75 m, the ditch after it
            Assert.AreEqual(low, H(low, 6.75f, f), 1e-4f);
            Assert.AreEqual(low - 0.5f, H(low, 8.25f, f), 1e-4f, "a fill: the ditch at its toe, 0.5 m into the ground");
            Assert.AreEqual(Top - 1.5f, H(low, 4.5f, f), 1e-4f, "the face itself unchanged");
            Assert.IsTrue(RoadBody.Claims(Top, g, 3f, f, 1f, Reach), "the ditch claims its cells");
            Assert.IsFalse(RoadBody.Claims(Top, g, 6f, f, 1f, Reach), "beyond it the natural ground is free");
        }

        [Test]
        public void Cut_BackSlopeOneInTwo_RockFiveInOne_EndWallAtTheReach()
        {
            float ground = Top + 3f;
            Assert.AreEqual(Top + 1f, H(ground, 2f, RoadBody.Body), 1e-4f, "soil 1:2");
            Assert.AreEqual(ground, H(ground, 6f, RoadBody.Body), 1e-4f, "top of the cut at 6 m");
            Assert.AreEqual(Top + 2.5f, H(ground, 0.5f, RoadBody.Body | RoadBody.Rock), 1e-4f, "rock 5:1");
            // A cut that does not reach the ground within the reach ends in a 5:1 wall: at the reach it is the ground, no step.
            float high = Top + 20f;
            Assert.AreEqual(Top + 2.5f, H(high, 5f, RoadBody.Body), 1e-4f, "still the 1:2 face at 5 m");
            Assert.AreEqual(high - 5f, H(high, Reach - 1f, RoadBody.Body), 1e-4f, "the last metres: the 5:1 wall"); 
            Assert.AreEqual(high, H(high, Reach, RoadBody.Body), 1e-4f, "the wall meets the ground at the reach");
            Assert.AreEqual(high, H(high, Reach + 1f, RoadBody.Body), 0f, "beyond the reach: untouched");
            float low = Top - 30f;
            Assert.AreEqual(low, H(low, Reach, RoadBody.Body), 1e-4f, "a fill too: the wall goes down to the ground at the reach");
        }

        [Test]
        public void SidelongGround_FillBelowCutAbove()
        {
            // Ground rising 1:4 to the left: the right side is a fill, the left a cut (with its ditch).
            uint f = RoadBody.Body | RoadBody.Ditches;
            float GroundAt(float lateral) => Top + 0.25f * lateral;
            float edge = 5f;
            float right = H(GroundAt(-(edge + 2f)), 2f, f, u: -1f), left = H(GroundAt(edge + 2f), 2f, f, u: 1f);
            Assert.Less(right, Top, "right: below the band (the fill face)");
            Assert.Greater(right, GroundAt(-(edge + 2f)), "right: above the natural ground");
            Assert.AreEqual(Top - 0.5f, left, 1e-4f, "left: the ditch bottom cut into the hillside");
        }

        [Test]
        public void Mound_ByRoadKind()
        {
            Assert.AreEqual(0.5f, RoadBody.Mound("primary", 0, null, null));
            Assert.AreEqual(0.5f, RoadBody.Mound("trunk_link", 80, null, null));
            Assert.AreEqual(0.4f, RoadBody.Mound("tertiary", 0, null, null));
            Assert.AreEqual(0.4f, RoadBody.Mound("unclassified", 0, null, "asphalt"));
            Assert.AreEqual(0.3f, RoadBody.Mound("unclassified", 0, null, "gravel"), "a gravel minor road: the track's");
            Assert.AreEqual(0.3f, RoadBody.Mound("track", 0, null, null));
            Assert.AreEqual(0.3f, RoadBody.Mound("service", 0, null, "gravel"), "a gravel farm road");
            Assert.AreEqual(0f, RoadBody.Mound("service", 0, null, null), "a paved service road (town, industry)");
            Assert.AreEqual(0f, RoadBody.Mound("service", 0, "driveway", "gravel"), "a driveway");
            Assert.AreEqual(0f, RoadBody.Mound("residential", 0, null, null), "a town street");
            Assert.AreEqual(0f, RoadBody.Mound("living_street", 0, null, null));
            Assert.AreEqual(0f, RoadBody.Mound("primary", 50, null, null), "a main road at 50 km/h: through a town");
            Assert.AreEqual(0f, RoadBody.Mound(null, 0, null, null));
            Assert.IsTrue(RoadBody.Rural("secondary", 80, null, null));
            Assert.IsFalse(RoadBody.Rural("residential", 0, null, null));
        }

        [Test]
        public void DitchSwitch_AndTheLinkParameter()
        {
            var old = RoadBody.Ditch;
            try
            {
                uint rural = RoadBody.Body | RoadBody.Ditches;
                RoadBody.Ditch = DitchKind.Shallow;
                Assert.AreEqual(rural, RoadBody.WithSwitch(rural));
                RoadBody.Ditch = DitchKind.Deep;
                Assert.AreEqual(rural | RoadBody.Deep, RoadBody.WithSwitch(rural));
                Assert.AreEqual(RoadBody.Body, RoadBody.WithSwitch(RoadBody.Body), "a town street: no ditch, so not deep either");
                RoadBody.Ditch = DitchKind.Off;
                Assert.AreEqual(RoadBody.Body, RoadBody.WithSwitch(rural | RoadBody.Rock) & ~RoadBody.Rock);
                Assert.AreEqual(0u, RoadBody.WithSwitch(0u), "no body: nothing");
            }
            finally { RoadBody.Ditch = old; }
            Assert.AreEqual(DitchKind.Off, RoadBody.DitchFromQuery("?drive=1,2&ditch=off"));
            Assert.AreEqual(DitchKind.Deep, RoadBody.DitchFromQuery("drive=1,2&ditch=deep&t=now"));
            Assert.AreEqual(DitchKind.Shallow, RoadBody.DitchFromQuery("?ditch=shallow"));
            Assert.IsNull(RoadBody.DitchFromQuery("?drive=1,2"));
            Assert.IsNull(RoadBody.DitchFromQuery(""));
        }

        /// <summary>Every <c>#define BODY_… value // RoadBody.Name</c> in RoadBody.hlsl equals that C# constant, and every constant the HLSL needs is there.</summary>
        [Test]
        public void HlslTwin_HasTheSameNumbers()
        {
            string text = File.ReadAllText(Path.Combine(Application.dataPath, "_Rally/Runtime/World/Shaders/RoadBody.hlsl"));
            var seen = new HashSet<string>();
            foreach (Match m in Regex.Matches(text, @"#define\s+BODY_\w+\s+([0-9.]+)u?\s*//\s*RoadBody\.(\w+)"))
            {
                string name = m.Groups[2].Value;
                var field = typeof(RoadBody).GetField(name, BindingFlags.Public | BindingFlags.Static);
                Assert.IsNotNull(field, $"RoadBody.{name} named in RoadBody.hlsl");
                double cs = System.Convert.ToDouble(field.GetValue(null), System.Globalization.CultureInfo.InvariantCulture);
                double hl = double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
                Assert.AreEqual(cs, hl, 1e-6, $"RoadBody.{name}: C# {cs}, HLSL {hl}");
                seen.Add(name);
            }
            foreach (var name in new[] { "Body", "DitchLeft", "DitchRight", "Deep", "Rock", "Stream", "FillRun", "FillKnee", "FillRunLow", "DitchRun", "BackRun", "RockRun", "WallRun",
                                         "ShallowDepth", "ShallowBottom", "DeepDepth", "DeepBottom" })
                Assert.IsTrue(seen.Contains(name), $"RoadBody.{name} has no #define in RoadBody.hlsl");
            StringAssert.Contains("#include \"Shaders/RoadBody.hlsl\"", File.ReadAllText(Path.Combine(Application.dataPath, "_Rally/Runtime/World/Carve.compute")), "Carve.compute uses the twin");
        }
    }
}
