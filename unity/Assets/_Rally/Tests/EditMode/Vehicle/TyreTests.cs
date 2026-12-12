using NUnit.Framework;
using Rally.Core;
using Rally.Vehicle;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Tests.Edit.Vehicle
{
    /// <summary>
    /// Summer, winter and studded tyres on a winter road (TyreGrip; plan_20261209_seasons_daylight_weather §3.3): stopping
    /// distance from 80 km/h and the cornering limit on a flat straight, and the summer road left exactly as it was.
    /// </summary>
    public class TyreTests
    {
        const float Dt = 1f / 60f;

        static CarInput With(CarInput i, WinterRoad road, Tyres tyres) { i.Winter = road; i.Tyres = tyres; return i; }

        /// <summary>Accelerate to 80 km/h on a straight, then brake fully: metres from 80 km/h to a stop.</summary>
        public static float StoppingDistance(WinterRoad road, Tyres tyres, Surface surface = Surface.Asphalt)
        {
            var car = new TestCar(Worlds.FlatRoad(surface, roadWidth: 7f, size: 3200f));
            for (int i = 0; i < 60 * 60 && car.S.SpeedKmh < 80f; i++) car.Update(Dt, With(TestCar.Input(1f), road, tyres));
            Assert.GreaterOrEqual(car.S.SpeedKmh, 80f, $"{road}/{tyres} reached 80 km/h");
            Assert.IsTrue(car.S.OnRoad);
            float from = car.S.Distance;
            for (int i = 0; i < 60 * 60 && car.S.Speed > 0.3f; i++) car.Update(Dt, With(TestCar.Input(0f, 1f), road, tyres));
            Assert.IsTrue(car.S.OnRoad, $"{road}/{tyres} stopped on the road");
            return car.S.Distance - from;
        }

        /// <summary>From 70 km/h, full steer and a steady throttle for 0.8 s on a wide road: how far the path turned (degrees).</summary>
        public static float PathTurn(WinterRoad road, Tyres tyres)
        {
            var car = new TestCar(Worlds.FlatRoad(Surface.Asphalt, roadWidth: 80f, size: 3200f));
            for (int i = 0; i < 60 * 60 && car.S.SpeedKmh < 70f; i++) car.Update(Dt, With(TestCar.Input(1f), road, tyres));
            float2 v0 = car.S.Vel;
            for (int i = 0; i < 48; i++) car.Update(Dt, With(TestCar.Input(0.3f, 0f, 1f), road, tyres));
            Assert.IsTrue(car.S.OnRoad, $"{road}/{tyres} still on the road");
            float2 v1 = car.S.Vel;
            return math.degrees(math.abs(math.atan2(v0.x * v1.y - v0.y * v1.x, math.dot(v0, v1))));
        }

        [Test]
        public void StoppingFrom80OnSnowSummerFarLongerThanWinterLongerThanStudded()
        {
            float dry = StoppingDistance(WinterRoad.Bare, Tyres.Summer);
            float studded = StoppingDistance(WinterRoad.PackedSnow, Tyres.Studded);
            float winter = StoppingDistance(WinterRoad.PackedSnow, Tyres.Winter);
            float summer = StoppingDistance(WinterRoad.PackedSnow, Tyres.Summer);
            Debug.Log($"80-0 km/h packed snow: studded {studded:0.0} m, winter {winter:0.0} m, summer {summer:0.0} m (dry asphalt {dry:0.0} m)");
            Assert.Greater(winter, studded * 1.05f, "winter tyres stop longer than studs");
            Assert.Greater(summer, winter * 2f, "summer tyres on snow: more than twice the winter tyres' distance");
            Assert.Greater(winter, dry * 2.2f, "even good tyres stop much longer on snow than on dry asphalt");
        }

        [Test]
        public void StoppingFrom80OnIceStudsBestSummerTyresWorstOfAll()
        {
            float dry = StoppingDistance(WinterRoad.Bare, Tyres.Summer);
            float studded = StoppingDistance(WinterRoad.Ice, Tyres.Studded);
            float winter = StoppingDistance(WinterRoad.Ice, Tyres.Winter);
            float summer = StoppingDistance(WinterRoad.Ice, Tyres.Summer);
            float summerSnow = StoppingDistance(WinterRoad.PackedSnow, Tyres.Summer);
            Debug.Log($"80-0 km/h dry asphalt: studded {StoppingDistance(WinterRoad.Bare, Tyres.Studded):0.0} m"); Debug.Log($"80-0 km/h ice: studded {studded:0.0} m, winter {winter:0.0} m, summer {summer:0.0} m (dry asphalt {dry:0.0} m)");
            Assert.Greater(winter, studded * 1.25f, "on ice the studs are clearly best");
            Assert.Greater(summer, winter * 1.9f, "summer tyres on ice: about twice the winter tyres' distance");
            Assert.Greater(studded, dry * 2.5f);
            Assert.Less(summerSnow, summer, "summer tyres stop better on snow than on an icy road");   // owner 2026-12-11: icy roads halfway to lake ice
        }

        [Test]
        public void WinterRoadsUnderGravelGripLikeUnderAsphalt()
        {
            float asphalt = StoppingDistance(WinterRoad.PackedSnow, Tyres.Winter, Surface.Asphalt);
            float gravel = StoppingDistance(WinterRoad.PackedSnow, Tyres.Winter, Surface.Gravel);
            Assert.AreEqual(asphalt, gravel, asphalt * 0.12f, "snow covers both: the same brakes within the gravel's rolling drag");
        }

        [Test]
        public void CorneringLimitIsLowerOnWinterRoadsAndLowestOnSummerTyres()
        {
            float dry = PathTurn(WinterRoad.Bare, Tyres.Summer);
            float studded = PathTurn(WinterRoad.PackedSnow, Tyres.Studded);
            float winter = PathTurn(WinterRoad.PackedSnow, Tyres.Winter);
            float summer = PathTurn(WinterRoad.PackedSnow, Tyres.Summer);
            float iceSummer = PathTurn(WinterRoad.Ice, Tyres.Summer);
            Debug.Log($"path turned in 0.8 s from 70 km/h: dry {dry:0.0}°, snow studded {studded:0.0}° winter {winter:0.0}° summer {summer:0.0}°, ice summer {iceSummer:0.0}°");
            Assert.Less(winter, dry * 0.8f, "a winter road turns the car less than dry asphalt");
            Assert.GreaterOrEqual(studded, winter);
            Assert.Less(summer, winter * 0.75f, "summer tyres on snow: the car runs wide");
            Assert.Less(iceSummer, summer);
        }

        [Test]
        public void SummerRoadIsUnchangedForSummerAndWinterTyres()
        {
            // Bit for bit the old physics: the default input (no tyres set) against summer and winter tyres on a bare road.
            foreach (var tyres in new[] { Tyres.Summer, Tyres.Winter })
            {
                var a = new TestCar(Worlds.FlatRoad(Surface.Asphalt, roadWidth: 7f));
                var b = new TestCar(Worlds.FlatRoad(Surface.Asphalt, roadWidth: 7f));
                for (int i = 0; i < 600; i++)
                {
                    var input = TestCar.Input(i < 400 ? 1f : 0f, i >= 400 ? 1f : 0f, i > 200 && i < 260 ? 0.5f : 0f);
                    a.Update(Dt, input);
                    b.Update(Dt, With(input, WinterRoad.Bare, tyres));
                }
                Assert.AreEqual(a.S.Pos, b.S.Pos, $"{tyres} on a bare road");
                Assert.AreEqual(a.S.Vel, b.S.Vel);
            }
            Assert.AreEqual(1f, TyreGrip.For(WinterRoad.Bare, Tyres.Winter).Mu);
        }

        [Test]
        public void StudsCostALittleOnDryAsphaltOnly()
        {
            float summer = StoppingDistance(WinterRoad.Bare, Tyres.Summer);
            float studded = StoppingDistance(WinterRoad.Bare, Tyres.Studded);
            Assert.Greater(studded, summer * 1.02f);
            Assert.Less(studded, summer * 1.12f, "a mild penalty, not a winter road");
            // Off the road the tyres do not change the rough ground.
            var s = TyreGrip.Apply(SurfaceModel.Offroad, Surface.Offroad, WinterRoad.Ice, Tyres.Summer);
            Assert.AreEqual(SurfaceModel.Offroad.Mu, s.Mu);
            Assert.AreEqual(1f, s.Brake);
        }

        [Test]
        public void NoDustFromAWinterRoad()
        {
            var g = TyreGrip.Apply(SurfaceModel.Gravel, Surface.Gravel, WinterRoad.PackedSnow, Tyres.Winter);
            Assert.IsFalse(g.Dust);
            Assert.IsTrue(TyreGrip.Apply(SurfaceModel.Gravel, Surface.Gravel, WinterRoad.Bare, Tyres.Studded).Dust);
        }
    }
}
