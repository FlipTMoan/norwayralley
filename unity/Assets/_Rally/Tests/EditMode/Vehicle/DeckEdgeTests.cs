using System;
using NUnit.Framework;
using Rally.Core;
using Rally.Track;
using Rally.Vehicle;
using Unity.Mathematics;

namespace Rally.Tests.Edit.Vehicle
{
    /// <summary>
    /// 27 Dec 2026 (Tools/drivescan, Fetsund bru): in its own lane on a bridge the car is less than 1.8 m from the deck's side, and the river 20 m under it was taken for a hillside:
    /// the car was pulled into the railing and braked. On the deck it now rolls as it does in the middle. A real hillside beside a road, and a fall over the side, are as they were.
    /// </summary>
    public class DeckEdgeTests
    {
        /// <summary>A road through the origin in direction <see cref="Yaw"/>, level out to 4.4 m each side, then <see cref="Beside"/> (metres past that side, + right) above it.</summary>
        sealed class Road : IGround
        {
            public float Yaw; public Func<float, float> Beside;
            public float HeightAt(float2 xz) { float x = math.dot(xz, CarSim.Right(Yaw)); return 100f + (math.abs(x) <= 4.4f ? 0f : Beside(x - math.sign(x) * 4.4f)); }
            public Surface SurfaceAt(float2 xz) => math.abs(math.dot(xz, CarSim.Right(Yaw))) <= 4.4f ? Surface.Asphalt : Surface.Offroad;
            public WaterSample WaterAt(float2 xz) => WaterSample.Dry;
            public bool IsLoaded(float2 xz) => true;
        }

        /// <summary>Rolls without gas for so long from <paramref name="side"/> m right of the middle; <paramref name="aim"/>: degrees to the right of the road.</summary>
        static (float aside, float kmh, float y) Roll(float yawDeg, float side, Func<float, float> beside, float aim = 0f, float seconds = 3f)
        {
            float yaw = math.radians(yawDeg); var ground = new Road { Yaw = yaw, Beside = beside }; var f = CarSim.Forward(yaw);
            var route = StageRoute.Make(new[] { new Utm33(-1000 * f.x, -1000 * f.y), new Utm33(1000 * f.x, 1000 * f.y) }, new FlatGround { Height = _ => 100f }, roadWidth: 3.5f, surface: Surface.Asphalt);
            var spec = CarSpec.For(CarKind.Porsche); var s = CarState.Create(spec, 1); float head = yaw + math.radians(aim);
            CarSim.Reset(ref s, spec, ground, CarSim.Right(yaw) * side, head);
            s.Vel = CarSim.Forward(head) * 25f; CarSim.SyncBodyVelocity(ref s); s.Speed = 25f;
            for (int i = 0; i < seconds * 60; i++) CarSim.Step(ref s, spec, new CarInput { GripMode = SlideMode.Minimal }, ground, route, ReadOnlySpan<WallBox>.Empty, 1f / 60f);
            return (math.dot(s.Pos.xz, CarSim.Right(yaw)), s.SpeedKmh, s.Pos.y);
        }

        [Test]
        public void TheDropBesideADeckDoesNotPullTheCar([Values(0f, 45f, 110f)] float yaw, [Values(-3f, 3f)] float side, [Values(5f, 20f)] float drop)
        {
            var middle = Roll(yaw, 0f, _ => -drop); var by = Roll(yaw, side, _ => -drop);
            Assert.AreEqual(side, by.aside, 0.1f, "metres from the middle after three seconds with the wheel straight");
            Assert.AreEqual(middle.kmh, by.kmh, 0.5f, "km/h after three seconds without gas, as in the middle");
        }

        [Test]
        public void AHillsideAndAFallAreAsBefore()
        {
            // The numbers are the car's before the change (c13e9f60). The two falls differ a little: up to the edge the drop no longer pulls the car over it.
            foreach (var (name, side, aim, beside, aside, y, room) in new (string, float, float, Func<float, float>, float, float, float)[]
            {
                ("a 35 deg slope down beside the lane", 3f, 0f, x => -0.7f * math.abs(x), 3.25f, 100f, 0.02f), ("a 35 deg slope up", 3f, 0f, x => 0.7f * math.abs(x), 2.84f, 100f, 0.02f),
                ("over the side, down 35 deg", 1f, 12f, x => -0.7f * math.abs(x), 14.71f, 92.81f, 0.02f), ("down 60 deg", 1f, 12f, x => -1.7f * math.abs(x), 24.78f, 65.38f, 1f), ("off a deck without a railing", 1f, 12f, x => -20f, 16.12f, 80f, 1.5f),
            }) { var r = Roll(0f, side, beside, aim); Assert.AreEqual(aside, r.aside, room, name + ": m to the side"); Assert.AreEqual(y, r.y, room, name + ": height"); }
        }
    }
}
