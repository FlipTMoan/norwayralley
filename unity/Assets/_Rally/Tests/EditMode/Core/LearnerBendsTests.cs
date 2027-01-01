using NUnit.Framework;
using Rally.Core;
using Unity.Mathematics;

namespace Rally.Tests.Edit.Core
{
    /// <summary>The road ahead as LEARNER sees it (27 Dec 2026, <see cref="LearnerBends"/>): how fast it may be met, and the steering that follows it. With the car: Vehicle/LearnerCarTests.</summary>
    public class LearnerBendsTests
    {
        const float Dry = 0.9f * 11.6f;

        /// <summary>North for <paramref name="straight"/> steps, then a right turn of <paramref name="deg"/> spread over <paramref name="over"/> steps, then straight.</summary>
        static LearnerBends Road(int straight, float deg, int over, int narrow = 99)
        {
            var b = new LearnerBends(); float2 p = 0f; float h = 0f;
            for (int i = 0; i < LearnerBends.Points; i++)
            {
                b.Add(p, new float2(math.sin(h), math.cos(h)), i < narrow ? 4.5f : 2.8f);
                if (i >= straight && i < straight + over) h += math.radians(deg) / over;
                p += new float2(math.sin(h), math.cos(h)) * LearnerBends.Step;
            }
            return b;
        }

        static float Kmh(LearnerBends b, float grip = Dry, float plan = LearnerBends.Plan) => 3.6f * b.Cap(grip, plan);

        [Test]
        public void StraightsAndGentleBendsAreLeftAlone()
        {
            Assert.IsTrue(float.IsPositiveInfinity(Kmh(Road(5, 0f, 1)))); Assert.IsTrue(float.IsPositiveInfinity(Kmh(new LearnerBends())), "no road known");
            Assert.Greater(Kmh(Road(3, 60f, 25)), 130f, "a country road's bend, R 143 m"); Assert.Greater(Kmh(Road(3, 20f, 20)), 210f, "a motorway's, R 340 m");
        }

        [Test]
        public void ACornerIsSlowedForLateAndInTime()
        {
            float at = Kmh(Road(1, 90f, 2)), near = Kmh(Road(5, 90f, 2)), far = Kmh(Road(18, 90f, 2));
            Assert.That(at, Is.InRange(25f, 50f), "a street corner"); Assert.Greater(near, at + 15f, "24 m before it"); Assert.Greater(far, 120f, "108 m before it nothing happens below 120 km/h");
            Assert.Less(Kmh(Road(1, 90f, 2), 0.25f * 11.6f), at - 10f, "slower on an icy road");
        }

        /// <summary>1 Jan 2027, the ring of a ramp at Nylandsveien (59.91240, 10.75766): at the tyres' limit the car ran wide to the railing. With nobody steering a part of the grip is kept back in a tight bend.</summary>
        [Test]
        public void InATightRingSomeGripIsKeptBack()
        {
            var ring = Road(0, 90f, 5);   // R 19 m
            float mine = 3.6f * ring.Cap(Dry, LearnerBends.Plan, true), led = Kmh(ring);
            Assert.That(led, Is.InRange(0.80f * mine, 0.90f * mine)); Assert.Less(led, 48f);
            var wide = Road(0, 60f, 25); Assert.AreEqual(3.6f * wide.Cap(Dry, LearnerBends.Plan, true), Kmh(wide), 0.1f, "R 143 m: all of it");
        }

        /// <summary>The same ring: followed from where it begins, not when the outer edge is near; a wide bend and a straight are the driver's.</summary>
        [Test]
        public void ATightBendIsFollowedFromItsStart()
        {
            Assert.IsTrue(Road(1, 90f, 5).Astray(Car(0f, 0f)), "R 19 m, 6 m ahead"); Assert.IsFalse(Road(8, 90f, 5).Astray(Car(0f, 0f)), "48 m ahead: not yet");
            Assert.IsFalse(Road(0, 60f, 25).Astray(Car(0f, 0f)), "R 143 m"); Assert.IsFalse(Road(5, 0f, 1).Astray(Car(0f, 0f)));
        }

        [Test]
        public void AnEndIsMetAtItsSpeed()
        {
            var b = new LearnerBends { End = LearnerBends.EndSpeed }; b.Add(0f, new float2(0f, 1f), 4.5f);
            Assert.AreEqual(LearnerBends.EndSpeed, b.Cap(Dry, LearnerBends.Plan), 0.01f);
            for (int i = 1; i < 10; i++) b.Add(new float2(0f, 6f * i), new float2(0f, 1f), 4.5f);
            Assert.AreEqual(math.sqrt(25f + 2f * LearnerBends.Plan * 54f), b.Cap(Dry, LearnerBends.Plan), 0.01f);
        }

        static LearnerCar Car(float x, float yaw) => new LearnerCar { Pos = new float2(x, 0f), Yaw = yaw, Vel = new float2(math.sin(yaw), math.cos(yaw)) * 14f, FrontAxle = 1.25f, RearAxle = -1.2f, HalfTrack = 0.8f, LockCurvature = 0.08f };

        [Test]
        public void TheSteeringFollowsTheRoadInTheCarsOwnLane()
        {
            var straight = Road(5, 0f, 1);
            foreach (float x in new[] { -2f, 0f, 2f }) { Assert.IsTrue(straight.Lead(Car(x, 0f), out float k, out _)); Assert.AreEqual(0f, k, 1e-3f, "in its lane it stays there"); }
            Assert.IsTrue(Road(0, 90f, 8).Lead(Car(1.5f, 0f), out float right, out var way)); Assert.Greater(right, 0.01f); Assert.Greater(way.x, 0f);
            Assert.IsTrue(Road(0, -90f, 8).Lead(Car(1.5f, 0f), out float left, out _)); Assert.Less(left, -0.01f);
            Assert.IsTrue(straight.Lead(Car(0f, 0.3f), out float back, out _)); Assert.Less(back, 0f, "pointing off to the right: back to the left");
            Assert.IsTrue(straight.Lead(Car(5f, 0f), out float inward, out _)); Assert.Less(inward, 0f, "past the edge: in again");
            var narrows = Road(99, 0f, 1, 4); Assert.IsTrue(narrows.Astray(Car(2.5f, 0f))); Assert.IsFalse(narrows.Astray(Car(0.5f, 0f))); Assert.IsFalse(straight.Astray(Car(2.5f, 0f)));
            Assert.IsTrue(narrows.Lead(Car(2.5f, 0f), out float room, out _)); Assert.Less(room, 0f, "in before the road gets narrow");
            Assert.IsFalse(new LearnerBends().Lead(Car(0f, 0f), out _, out _), "no road known");
        }

        /// <summary>27 Dec 2026: with the gas held LEARNER drove into an oncoming car at 178 km/h, and up into the ones ahead.</summary>
        [Test]
        public void ItStaysBehindACarAheadAndInItsLaneWhenOneComes()
        {
            var b = Road(99, 0f, 1); b.TwoWay = true; var me = Car(1.6f, 0f);   // 14 m/s in the right-hand lane
            float Behind(in LearnerCar c, float x, float z, float v, bool steered = false) => b.Behind(c, new float2(x, z), new float2(0f, v), 2.3f, 0.9f, 2.2f, 0.85f, LearnerBends.Plan, steered);
            Assert.AreEqual(9f, Behind(me, 1.6f, 14f, 9f), 0.1f, "close behind it: its speed"); Assert.Greater(Behind(me, 1.6f, 80f, 9f), 25f, "farther off nothing yet"); Assert.Less(Behind(me, 1.6f, 8f, 0f), 2f, "one that stands: stopped behind it");
            Assert.IsTrue(float.IsPositiveInfinity(Behind(me, -1.6f, 40f, -14f)), "one that comes in its own lane costs nothing"); Assert.IsTrue(b.Meets);
            Assert.IsTrue(float.IsPositiveInfinity(Behind(me, 9f, 14f, 9f)), "one on another road"); Assert.IsTrue(float.IsPositiveInfinity(Behind(me, 1.6f, -10f, 9f)), "one behind");
            var left = Car(-1.5f, 0f);
            Assert.Less(Behind(left, -1.6f, 30f, -14f, true), 14f, "held in the other lane by the driver: slowed for the one that comes"); Assert.IsTrue(float.IsPositiveInfinity(Behind(left, 1.6f, 14f, 9f, true)), "he overtakes: let him");
            Assert.IsTrue(b.Astray(left), "let go it gets out of the way of the one that comes"); Assert.IsTrue(b.Lead(left, out float k, out _)); Assert.Greater(k, 0f); Assert.IsTrue(b.Astray(me), "while one comes it is led along its lane");
            b.Meets = false; bool was = LearnerBends.OwnLane; Assert.IsFalse(b.Astray(me));
            try { LearnerBends.OwnLane = false; Assert.IsFalse(b.Astray(left), "nobody comes: it stays where it is"); LearnerBends.OwnLane = true; Assert.IsTrue(b.Astray(left), "or goes back to its lane, where that is switched on"); }
            finally { LearnerBends.OwnLane = was; }
            b.TwoWay = false; Assert.IsFalse(b.Astray(left), "one way: any lane");
        }

        [Test]
        public void ItStaysOnTheRoadItReadBefore()
        {
            var b = Road(5, 0f, 1);
            Assert.IsTrue(b.Beside(new float2(2f, 3f), out var at, out var along)); Assert.AreEqual(0f, at.x, 1e-3f); Assert.AreEqual(3f, at.y, 1e-3f); Assert.AreEqual(1f, along.y, 1e-3f);
            Assert.IsFalse(b.Beside(new float2(9f, 3f), out _, out _), "the driver took another road");
        }
    }
}
