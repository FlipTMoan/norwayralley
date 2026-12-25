using System;
using NUnit.Framework;
using Rally.Core;
using Unity.Mathematics;

namespace Rally.Tests.Edit.Core
{
    /// <summary>
    /// Learner mode's guide (owner 2026-12-13, tasks/plan_20261213_learner_mode.md) on analytic grounds: arming, unknown ground, the
    /// look-ahead along the driver's arc, the kerb never adding speed or pushing outward, and the setting / link. The guide with the
    /// real car sim: Vehicle/LearnerCarTests.
    /// </summary>
    public class LearnerGuideTests
    {
        /// <summary>A straight road along +z, drivable out to |x| = 4.5 m (a 7 m carriageway with its shoulder).</summary>
        static LearnerGround Straight(float2 p) => math.abs(p.x) <= 4.5f ? LearnerGround.Drivable : LearnerGround.Blocked;

        static LearnerCar Car(float x, float z, float yawDeg, float speed, float curvature = 0f)
        {
            float yaw = math.radians(yawDeg);
            return new LearnerCar
            {
                Pos = new float2(x, z), Yaw = yaw, Vel = new float2(math.sin(yaw), math.cos(yaw)) * speed, Curvature = curvature,
                LockCurvature = 0.08f, FrontAxle = 1.25f, RearAxle = -1.2f, HalfTrack = 0.81f,
            };
        }

        [Test]
        public void ArmsOnlyOnKnownDrivableGround()
        {
            var g = new LearnerGuide();
            g.Before(Car(30f, 0f, 0f, 10f), Straight, 1f / 60f);
            Assert.IsFalse(g.Armed, "a start in the field: left alone until the car reaches a road");
            g.Before(Car(0f, 0f, 0f, 10f), _ => LearnerGround.Unknown, 1f / 60f);
            Assert.IsFalse(g.Armed, "nothing loaded under the car yet");
            g.Before(Car(4.2f, 0f, 0f, 10f), Straight, 1f / 60f);
            Assert.IsFalse(g.Armed, "two wheels on the road, two off: not yet");
            g.Before(Car(0f, 0f, 0f, 10f), Straight, 1f / 60f);
            Assert.IsTrue(g.Armed, "all four wheels on the road");
            g.Disarm();
            Assert.IsFalse(g.Armed, "a placement (R, RECOVER, a new stage) disarms it");
        }

        [Test]
        public void LookAheadFollowsTheDriversArc()
        {
            var c = Car(0f, 0f, 0f, 14f);
            Assert.AreEqual(12f, LearnerGuide.FreeAlong(c, Straight, 0f, 1f, 12f, out int side), 1e-4f, "straight on: the whole look-ahead is clear");
            Assert.AreEqual(0, side);
            float right = LearnerGuide.FreeAlong(c, Straight, 0.08f, 1f, 12f, out side);
            Assert.Less(right, 12f, "a 12.5 m radius to the right leaves a 9 m road within 12 m");
            Assert.AreEqual(1, side, "the right wheel leaves first");
            LearnerGuide.FreeAlong(c, Straight, -0.08f, 1f, 12f, out side);
            Assert.AreEqual(-1, side);
            // Reversing, the rear wheels lead and the nose turns the other way: with the wheels turned right the rear goes right, as when
            // backing into a parking space.
            LearnerGuide.FreeAlong(c, Straight, 0.08f, -1f, 12f, out side);
            Assert.AreEqual(1, side, "reversing with the wheels turned right: the rear goes right");
        }

        [Test]
        public void PullsAwayFromTheEdgeTheDriverSteersAt()
        {
            var g = new LearnerGuide();
            g.Before(Car(0f, 0f, 0f, 14f), Straight, 1f / 60f);
            LearnerAssist a = default;
            for (int i = 0; i < 30; i++) a = g.Before(Car(1.5f, 0f, 8f, 14f, 0.08f), Straight, 1f / 60f);   // full right lock toward the edge
            Assert.Less(a.Steer, -0.2f, "pulled left, back onto the road");
            Assert.GreaterOrEqual(a.Steer, -LearnerGuide.MaxBias - 1e-4f, "never more than half the lock: the driver steers");
            for (int i = 0; i < 60; i++) a = g.Before(Car(0f, 0f, 0f, 14f), Straight, 1f / 60f);
            Assert.AreEqual(0f, a.Steer, 1e-3f, "nothing near: the pull lets go");
            Assert.AreEqual(0f, a.Brake);
        }

        /// <summary>A cyclist at the right-hand edge (owner 2026-12-25): the guide pulls round him, never at him, and brakes behind him where there is no way round.</summary>
        [Test]
        public void SomebodyAtTheEdgeIsGoneRoundNotSteeredAt()
        {
            bool At(float2 p) => math.abs(p.y - 10f) < 3.4f && math.abs(p.x - 2.8f) < 0.95f;
            var g = new LearnerGuide { Avoid = At };
            LearnerAssist a = default;
            for (int i = 0; i < 30; i++) a = g.Before(Car(2f, 0f, 0f, 14f), Straight, 1f / 60f);
            Assert.Less(a.Steer, -0.1f, "driven straight at him: pulled left, round him");
            Assert.IsTrue(math.all(a.Push == 0f), "the kerb does not hold a wheel at a person");
            g = new LearnerGuide { Avoid = At };
            for (int i = 0; i < 30; i++) a = g.Before(Car(-1.5f, 0f, 0f, 14f), Straight, 1f / 60f);
            Assert.AreEqual(0f, a.Steer, 1e-3f, "passing with room: left alone");
            g = new LearnerGuide { Avoid = p => math.abs(p.y - 10f) < 3.4f };
            for (int i = 0; i < 30; i++) a = g.Before(Car(0f, 0f, 0f, 14f), Straight, 1f / 60f);
            Assert.Greater(a.Brake, 0.1f, "no way round: brakes");
        }

        [Test]
        public void ATurnIntoASideRoadIsNotFought()
        {
            // A T-junction: the main road along +z ends at z = 4.5, the side road runs along +x at |z| <= 4.5.
            LearnerGround Tee(float2 p) => (math.abs(p.x) <= 4.5f && p.y <= 4.5f) || (math.abs(p.y) <= 4.5f && p.x >= -60f) ? LearnerGround.Drivable : LearnerGround.Blocked;
            var g = new LearnerGuide();
            g.Before(Car(-1.8f, -20f, 0f, 8f), Tee, 1f / 60f);
            // Turning right into it at 30 km/h on an 8 m radius (the driver's arc), from 7 m before the side road's centre line:
            var a = g.Before(Car(-1.8f, -7f, 0f, 8f, 0.125f), Tee, 1f / 60f);
            Assert.AreEqual(0f, a.Steer, 1e-4f, "the arc stays on the junction: no pull");
            Assert.AreEqual(0f, a.Brake);
        }

        [Test]
        public void ADeadEndBrakesForwardsOnly()
        {
            LearnerGround End(float2 p) => math.abs(p.x) <= 4.5f && p.y <= 0f ? LearnerGround.Drivable : LearnerGround.Blocked;
            var g = new LearnerGuide();
            g.Before(Car(0f, -40f, 0f, 14f), End, 1f / 60f);
            var a = g.Before(Car(0f, -12f, 0f, 14f), End, 1f / 60f);
            Assert.Greater(a.Brake, 0.2f, "no bend clears a dead end inside the braking distance: brake");
            a = g.Before(Car(0f, -12f, 180f, 2f), End, 1f / 60f);   // the same spot, rolling backwards slowly
            Assert.AreEqual(0f, a.Brake, "never a brake that would turn into reverse");
        }

        [Test]
        public void UnknownGroundIsFree()
        {
            // The road's tile is not ready to the right: no pull, no push, no hold toward it.
            LearnerGround Half(float2 p) => p.x > 2f ? LearnerGround.Unknown : Straight(p);
            var g = new LearnerGuide();
            g.Before(Car(0f, 0f, 0f, 14f), Half, 1f / 60f);
            Assert.IsTrue(g.Armed);
            var a = g.Before(Car(3f, 0f, 20f, 14f, 0.08f), Half, 1f / 60f);
            Assert.AreEqual(0f, a.Steer, 1e-4f);
            Assert.IsTrue(math.all(a.Push == 0f));
            var before = Car(3f, 0f, 20f, 14f); var after = Car(6f, 1f, 25f, 14f);
            Assert.IsFalse(g.Hold(before, ref after, Half, 1f / 60f), "nothing known to hold against");
        }

        [Test]
        public void TheKerbCutsTheStepAtTheEdgeAndNeverAddsSpeed()
        {
            var g = new LearnerGuide();
            g.Before(Car(0f, 0f, 0f, 14f), Straight, 1f / 60f);
            var before = Car(3.3f, 0f, 10f, 14f);
            var after = Car(3.6f, 0.23f, 11f, 14f);
            float speed = math.length(after.Vel);
            Assert.IsTrue(g.Hold(before, ref after, Straight, 1f / 60f), "the front right wheel would cross x = 4.5");
            for (int i = 0; i < 4; i++)
                Assert.LessOrEqual(math.abs(LearnerGuide.Wheel(after, after.Pos, after.Yaw, i).x), 4.5f + 1e-4f, $"wheel {i} on the road");
            Assert.LessOrEqual(after.Pos.x, 3.6f, "never pushed further out than the step went");
            Assert.GreaterOrEqual(after.Pos.x, before.Pos.x - 0.05f, "nor thrown back across the road");
            Assert.LessOrEqual(math.length(after.Vel), speed + 1e-4f, "no speed added: no bounce, no launch");
            Assert.LessOrEqual(after.Vel.x, 1e-4f, "the velocity into the edge is gone");
            Assert.Greater(after.Vel.y, 13f, "the speed along the road is kept");
            Assert.AreEqual(1, g.Holds);
        }

        [Test]
        public void TheCushionOnlyTakesSpeedAway()
        {
            var g = new LearnerGuide();
            g.Before(Car(0f, 0f, 0f, 14f), Straight, 1f / 60f);
            var c = Car(3.2f, 0f, 20f, 14f);   // 20° into the right edge, the front wheel ~0.1 m from it
            var a = g.Before(c, Straight, 1f / 60f);
            Assert.Less(a.Push.x, 0f, "pushed back from the edge");
            Assert.LessOrEqual(math.length(c.Vel + a.Push), math.length(c.Vel) + 1e-4f, "only speed toward the edge is taken");
            Assert.GreaterOrEqual((c.Vel + a.Push).x, -1e-4f, "never pushed across toward the other side");
            Assert.Less(a.Turn, 0f, "turned along the edge (to the left)");
            Assert.LessOrEqual(math.abs(a.Turn), math.radians(LearnerGuide.AlignRate) / 60f + 1e-5f, "at the align rate, no sudden swing");
        }

        [Test]
        public void TheSettingAndTheLink()
        {
            Assert.IsTrue(LearnerGuide.Parse("1"));
            Assert.IsTrue(LearnerGuide.Parse(null), "nothing saved: on for a new player (owner 2026-12-15)");
            Assert.IsFalse(LearnerGuide.Parse("0"));
            Assert.AreEqual("1", LearnerGuide.ToStored(true));
            Assert.AreEqual("0", LearnerGuide.ToStored(false));
            Assert.AreEqual(true, LearnerGuide.FromQuery("?drive=61.1,10.4&learner=1"));
            Assert.AreEqual(false, LearnerGuide.FromQuery("?learner=0&car=volvo240"));
            Assert.AreEqual(true, LearnerGuide.FromQuery("learner=ON"));
            Assert.IsNull(LearnerGuide.FromQuery("?drive=61.1,10.4"));
            Assert.IsNull(LearnerGuide.FromQuery("?learner=maybe"));
            Assert.IsNull(LearnerGuide.FromQuery("?learnerlog"), "the debug key is not the setting");
        }
    }
}
