using System;
using NUnit.Framework;
using Rally.Core;
using Rally.Track;
using Rally.Vehicle;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Tests.Edit.Vehicle
{
    /// <summary>
    /// Studded, winter and summer tyres on a frozen lake (TyreGrip.ForLakeIce, tasks/plan_20261211_lake_ice.md; the owner: studs
    /// "high speed, good control, moderate braking distance", winter tyres "high speed, slides a lot and long braking", summer
    /// tyres "almost no traction, low speed, sliding a lot"): stopping from 80 km/h, turning, top speed and wheelspin on a level
    /// lake, off the stage's road (the off-road penalty still counts) but not rough ground.
    /// </summary>
    public class LakeIceTyreTests
    {
        const float Dt = 1f / 60f;

        sealed class LakeGround : IGround
        {
            public Surface Ice = Surface.Ice;
            public float HeightAt(float2 xz) => 300f;
            public Surface SurfaceAt(float2 xz) => Ice;
            public WaterSample WaterAt(float2 xz) => WaterSample.Dry;
            public bool IsLoaded(float2 xz) => true;
        }

        /// <summary>The stage's road runs 400 m east of the lake: the car on the ice is off it, as in the game.</summary>
        static readonly StageRoute Road = StageRoute.Make(new[] { new Utm33(400, -9000), new Utm33(400, 9000) }, new FlatGround { Height = _ => 300f }, roadWidth: 7f, surface: Surface.Asphalt);

        struct Car
        {
            public CarState S; public CarSpec Spec; public LakeGround G; public Tyres T; public SlideMode M;
            public void Step(CarInput i) { i.Tyres = T; i.GripMode = M; CarSim.Step(ref S, Spec, i, G, Road, ReadOnlySpan<WallBox>.Empty, Dt); }
        }

        static Car New(Surface ice, Tyres t, SlideMode m = SlideMode.Normal, CarKind kind = CarKind.Porsche)
        {
            var c = new Car { Spec = CarSpec.For(kind), G = new LakeGround { Ice = ice }, T = t, M = m };
            c.S = CarState.Create(c.Spec, 42);
            CarSim.Reset(ref c.S, c.Spec, c.G, new float2(0f, -8000f), 0f);
            return c;
        }

        /// <summary>Accelerate on the lake to 80 km/h, then brake fully: metres to a stop.</summary>
        public static float StoppingDistance(Surface ice, Tyres t, CarKind kind = CarKind.Porsche)
        {
            var c = New(ice, t, SlideMode.Normal, kind);
            for (int i = 0; i < 60 * 120 && c.S.SpeedKmh < 80f; i++) c.Step(new CarInput { Throttle = 1f });
            if (c.S.SpeedKmh < 80f) { c.S.VF = 80f / 3.6f; c.S.Gear = 3; }   // summer tyres on bare ice never get there: start rolling at 80
            Assert.AreEqual(ice, c.S.SurfaceKind, "on the lake ice");
            Assert.IsFalse(c.S.OnRoad, "off the stage's road");
            float from = c.S.Distance;
            for (int i = 0; i < 60 * 120 && c.S.Speed > 0.3f; i++) c.Step(new CarInput { Brake = 1f });
            return c.S.Distance - from;
        }

        /// <summary>Full throttle for <paramref name="seconds"/>: the top speed reached (km/h) and the seconds to 50 km/h (∞: never).</summary>
        static (float top, float to50, float slip) Launch(Surface ice, Tyres t, float seconds = 90f)
        {
            var c = New(ice, t);
            float top = 0f, to50 = float.PositiveInfinity, slip = 0f;
            for (int i = 0; i < 60 * seconds; i++)
            {
                c.Step(new CarInput { Throttle = 1f });
                top = math.max(top, c.S.SpeedKmh);
                if (float.IsPositiveInfinity(to50) && c.S.SpeedKmh >= 50f) to50 = i * Dt;
                if (i < 120) slip = math.max(slip, math.abs(c.S.WheelSlip));
            }
            Assert.AreEqual(0f, c.S.WaterDepth, "no water on the ice");
            return (top, to50, slip);
        }

        /// <summary>TyreTests.PathTurn on the lake: from 70 km/h, full steer and a steady throttle for 0.8 s; degrees the path turned.</summary>
        static float PathTurn(Surface ice, Tyres t)
        {
            var c = New(ice, t, SlideMode.Normal);
            for (int i = 0; i < 60; i++) { c.S.VF = 70f / 3.6f; c.S.Gear = 3; c.Step(new CarInput { Throttle = 0.3f }); }
            c.S.VR = 0f; c.S.YawVel = 0f;
            float2 v0 = c.S.Vel;
            for (int i = 0; i < 48; i++) c.Step(new CarInput { Throttle = 0.3f, Steer = 1f });
            float2 v1 = c.S.Vel;
            return math.degrees(math.abs(math.atan2(v0.x * v1.y - v0.y * v1.x, math.dot(v0, v1))));
        }

        /// <summary>A gentle 0.3 steer at 80 km/h held for 3 s: the largest slip angle (degrees).</summary>
        static float SlipAngle(Surface ice, Tyres t, SlideMode m)
        {
            var c = New(ice, t, m);
            for (int i = 0; i < 30; i++) { c.S.VF = 80f / 3.6f; c.S.Gear = 3; c.Step(new CarInput { Throttle = 0.3f }); }
            float beta = 0f;
            for (int i = 0; i < 180; i++)
            {
                var input = ScriptedDriver.Cruise(c.S.SpeedKmh, 80f); input.Steer = 0.3f;
                c.Step(input);
                beta = math.max(beta, math.degrees(math.atan2(math.abs(c.S.VR), math.max(0.5f, math.abs(c.S.VF)))));
            }
            return beta;
        }

        [Test]
        public void StoppingFrom80OnLakeIceStudsModerateWinterLongSummerFarLonger()
        {
            float studded = StoppingDistance(Surface.Ice, Tyres.Studded);
            float winter = StoppingDistance(Surface.Ice, Tyres.Winter);
            float summer = StoppingDistance(Surface.Ice, Tyres.Summer);
            float snowStudded = StoppingDistance(Surface.SnowyIce, Tyres.Studded), snowWinter = StoppingDistance(Surface.SnowyIce, Tyres.Winter), snowSummer = StoppingDistance(Surface.SnowyIce, Tyres.Summer);
            Debug.Log($"80-0 km/h on bare lake ice: studded {studded:0.0} m, winter {winter:0.0} m, summer {summer:0.0} m; snow on the ice: {snowStudded:0.0} / {snowWinter:0.0} / {snowSummer:0.0} m");
            Assert.That(studded, Is.InRange(80f, 110f), "studs: a moderate stop (real μ ~0.28)");
            Assert.That(winter, Is.InRange(120f, 170f), "friction tyres: a long stop (μ ~0.17)");
            Assert.GreaterOrEqual(summer, 300f, "summer tyres: hardly any brakes (μ ~0.07)");
            Assert.Less(snowStudded, studded); Assert.Less(snowWinter, winter); Assert.Less(snowSummer, summer);
            Assert.Less(snowStudded, snowWinter); Assert.Less(snowWinter, snowSummer);
            Assert.Greater(studded, StoppingDistanceOnRoadIce(), "lake ice is slipperier than a gritted road's ice");
        }

        [Test]
        public void AnIcyRoadStopsAboutHalfwayBetweenBareAsphaltAndLakeIce()
        {
            // The owner (2026-12-11): icy roads halfway between frozen lake ice and a bare road, for every tyre.
            foreach (var t in new[] { Tyres.Studded, Tyres.Winter, Tyres.Summer })
            {
                float bare = TyreTests.StoppingDistance(WinterRoad.Bare, t), road = TyreTests.StoppingDistance(WinterRoad.Ice, t), lake = StoppingDistance(Surface.Ice, t);
                float share = (road - bare) / (lake - bare);
                Debug.Log($"80-0 km/h {t}: bare asphalt {bare:0.0} m, icy road {road:0.0} m, lake ice {lake:0.0} m ({share * 100f:0}% of the way)");
                Assert.Less(bare, road, $"{t}: an icy road stops longer than a bare one");
                Assert.Less(road, lake, $"{t}: and shorter than lake ice");
                Assert.That(share, Is.InRange(0.35f, 0.7f), $"{t}: about halfway");
            }
        }

        static float StoppingDistanceOnRoadIce() => TyreTests.StoppingDistance(WinterRoad.Ice, Tyres.Studded);

        [Test]
        public void StudsAndWinterTyresReachTopSpeedSummerTyresSpinAndCrawl()
        {
            var studded = Launch(Surface.Ice, Tyres.Studded);
            var winter = Launch(Surface.Ice, Tyres.Winter);
            var summer = Launch(Surface.Ice, Tyres.Summer);
            Debug.Log($"bare lake ice, 90 s full throttle (Porsche): studded top {studded.top:0} km/h (50 in {studded.to50:0.0} s), winter {winter.top:0} ({winter.to50:0.0} s), summer {summer.top:0} ({summer.to50:0.0} s), launch wheelspin {studded.slip:0.0} / {winter.slip:0.0} / {summer.slip:0.0} m/s");
            float top = CarSpec.For(CarKind.Porsche).TopSpeed;
            Assert.Greater(studded.top, top * 0.9f, "studs: high speed on a long lake");
            Assert.Greater(winter.top, top * 0.85f, "friction tyres: high speed too");
            Assert.Greater(studded.top, CarSpec.For(CarKind.Porsche).OffroadMax * 3.6f * 3f, "lake ice is not rough ground");
            Assert.Less(summer.top, 80f, "summer tyres: low speed");
            Assert.Greater(summer.to50, studded.to50 * 3f, "summer tyres: the car hardly gets going");
            Assert.Greater(summer.slip, 3f, "summer tyres: the wheels spin");
            Assert.Greater(summer.slip, studded.slip, "more wheelspin than on studs");
        }

        [Test]
        public void StudsHoldTheLineWinterTyresSlideSummerTyresHardlyTurn()
        {
            float studded = PathTurn(Surface.Ice, Tyres.Studded), winter = PathTurn(Surface.Ice, Tyres.Winter), summer = PathTurn(Surface.Ice, Tyres.Summer);
            Debug.Log($"path turned in 0.8 s from 70 km/h on bare lake ice: studded {studded:0.0}°, winter {winter:0.0}°, summer {summer:0.0}° (snow on the ice: {PathTurn(Surface.SnowyIce, Tyres.Studded):0.0}° / {PathTurn(Surface.SnowyIce, Tyres.Winter):0.0}° / {PathTurn(Surface.SnowyIce, Tyres.Summer):0.0}°)");
            Assert.Greater(studded, winter * 1.2f, "studs turn the car clearly more");
            Assert.Greater(winter, summer * 3f, "summer tyres hardly turn it");
            Assert.Greater(PathTurn(Surface.SnowyIce, Tyres.Winter), winter, "snow on the ice grips better");
            float bStud = SlipAngle(Surface.Ice, Tyres.Studded, SlideMode.Normal), bWinter = SlipAngle(Surface.Ice, Tyres.Winter, SlideMode.Normal);
            Debug.Log($"slip angle with a gentle steer at 80 km/h (sliding normal): studded {bStud:0.0}°, winter {bWinter:0.0}°");
            Assert.Greater(bWinter, bStud * 1.5f, "friction tyres slide a lot more than studs");
            Assert.Less(bStud, 6f, "studs: good control");
        }

        [Test]
        public void TheSlidingSettingStillGradesTheSlideOnIce()
        {
            float prev = -1f;
            for (int m = 0; m < 4; m++)
            {
                float b = SlipAngle(Surface.Ice, Tyres.Winter, (SlideMode)m);
                Debug.Log($"winter tyres on lake ice, sliding {GripMode.SlideLevels[m]}: slip angle {b:0.0}°");
                Assert.Greater(b, prev, $"sliding {GripMode.SlideLevels[m]} slides more than the level below");
                prev = b;
            }
            Assert.Less(SlipAngle(Surface.Ice, Tyres.Winter, SlideMode.Minimal), 6f, "minimal sliding: a gentle steer does not spin the car");
            Assert.Less(SlipAngle(Surface.Ice, Tyres.Studded, SlideMode.Medium), 8f, "studs keep control even on medium");
        }

        [Test]
        public void LakeIceThrowsNoMudOrSmokeAndPowderOnlyFromItsSnow()
        {
            var s = New(Surface.Ice, Tyres.Winter).S;
            s.Grounded = true; s.Speed = 20f; s.VF = 20f; s.Drifting = true; s.SurfaceKind = Surface.Ice;
            Assert.IsFalse(CarSim.WantDust(s), "no tyre smoke or dust off ice");
            Assert.AreEqual(CarMud.Kind.None, CarMud.Look(Surface.Ice, 6f, 26f, 0f, false, 20f).Kind, "no mud");
            Assert.AreEqual(0f, CarPowder.SnowDepth(s, 1f), "bare ice: no powder even in a white season");
            s.SurfaceKind = Surface.SnowyIce;
            Assert.AreEqual(CarPowder.LakeSnowDepth, CarPowder.SnowDepth(s, 1f));
            Assert.AreEqual(CarPowder.Kind.Snow, CarPowder.Look(s, 1f, 0f, 0f, -8f).Kind, "snow on the ice: powder");
        }
    }
}
