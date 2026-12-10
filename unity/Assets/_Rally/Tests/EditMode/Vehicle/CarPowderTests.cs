using System;
using NUnit.Framework;
using Rally.Core;
using Rally.Vehicle;

namespace Rally.Tests.Edit.Vehicle
{
    /// <summary>
    /// tasks/snow_spray_20261210.md: the rear wheels' snow powder and gravel dust (CarPowder.Look): none on bare asphalt or
    /// in July, snow on a packed-snow road and much more off road in deep cover, more with wheelspin, a drift, the handbrake
    /// and braking; dust on dry gravel only, none after rain; bounded rates, sizes and lives.
    /// </summary>
    public class CarPowderTests
    {
        static CarState Car(Surface surface, bool onRoad, float speed, WinterRoad winter = WinterRoad.Bare)
        {
            var s = default(CarState);
            s.Grounded = true; s.SurfaceKind = surface; s.OnRoad = onRoad; s.Speed = speed; s.VF = speed; s.Winter = winter;
            return s;
        }

        static CarPowder.PowderLook Look(in CarState s, float cover = 0f, float brake = 0f, float wet = 0f, float temp = float.NaN)
            => CarPowder.Look(s, cover, brake, wet, temp);

        [Test]
        public void NoneOnBareAsphaltNorInJuly()
        {
            foreach (var speed in new[] { 5f, 20f, 40f })
                Assert.AreEqual(CarPowder.Kind.None, Look(Car(Surface.Asphalt, true, speed)).Kind, $"bare asphalt {speed} m/s");
            var spin = Car(Surface.Asphalt, true, 10f); spin.WheelSlip = 8f; spin.Drifting = true;
            Assert.AreEqual(CarPowder.Kind.None, Look(spin).Kind, "spinning on bare asphalt: CarMud's smoke, no powder");

            // Lillehammer (61.1 N, ~200 m) in July: no cover, no winter road: off road gives dust, never snow.
            var july = SnowCover.ShaderParams(new DateTime(2026, 7, 15), 61.1, false);
            float cover = SnowCover.CoverFromParams(july, 200f);
            Assert.AreEqual(0f, cover, 1e-4f);
            var off = Car(Surface.Offroad, false, 20f); off.WheelSlip = 4f;
            Assert.AreNotEqual(CarPowder.Kind.Snow, Look(off, cover).Kind);
            Assert.AreEqual(CarPowder.Kind.None, Look(Car(Surface.Asphalt, true, 25f), cover).Kind);
        }

        [Test]
        public void SnowInJanuaryOnRoadAndOffRoad()
        {
            var jan = SnowCover.ShaderParams(new DateTime(2026, 1, 15), 61.1, false);
            float cover = SnowCover.CoverFromParams(jan, 200f);
            Assert.Greater(cover, 0.9f, "Lillehammer in January is white");
            var road = Look(Car(Surface.Asphalt, true, 20f, WinterRoad.PackedSnow), cover);
            Assert.AreEqual(CarPowder.Kind.Snow, road.Kind);
            var deep = Look(Car(Surface.Offroad, false, 20f), cover);
            Assert.AreEqual(CarPowder.Kind.Snow, deep.Kind);
            Assert.Greater(deep.Rate, road.Rate, "off road in deep cover throws more than a packed road");
            Assert.Greater(deep.Size, road.Size, "and a bigger cloud");
            var ice = Look(Car(Surface.Asphalt, true, 8f, WinterRoad.Ice), cover);
            Assert.AreEqual(CarPowder.Kind.Snow, ice.Kind, "thin wisps on ice");
            Assert.Less(ice.Rate, road.Rate * 0.5f);
            Assert.AreEqual(CarPowder.Kind.None, Look(Car(Surface.Asphalt, true, 0.5f, WinterRoad.PackedSnow), cover).Kind, "standing still: nothing");
            Assert.AreEqual(CarPowder.Kind.Snow, Look(Car(Surface.Gravel, true, 20f, WinterRoad.PackedSnow), cover).Kind, "a snowy gravel road throws snow, not dust");
            var air = Car(Surface.Offroad, false, 20f); air.Grounded = false;
            Assert.AreEqual(CarPowder.Kind.None, Look(air, cover).Kind, "airborne");
            var wade = Car(Surface.Offroad, false, 10f); wade.WaterDepth = 0.3f;
            Assert.AreEqual(CarPowder.Kind.None, Look(wade, cover).Kind, "in water");
            Assert.AreEqual(0f, CarPowder.SnowDepth(false, WinterRoad.Bare, 0.2f), "patchy cover: none off road");
        }

        [Test]
        public void MoreWithSpinDriftHandbrakeAndBraking()
        {
            var baseCar = Car(Surface.Asphalt, true, 12f, WinterRoad.PackedSnow);
            float calm = Look(baseCar).Rate;
            var spin = baseCar; spin.WheelSlip = 5f;
            var drift = baseCar; drift.Drifting = true; drift.VR = 4f;
            var hb = baseCar; hb.HandbrakeOn = true;
            Assert.Greater(Look(spin).Rate, calm * 1.5f, "wheelspin");
            Assert.Greater(Look(drift).Rate, calm * 1.5f, "drift");
            Assert.Greater(Look(hb).Rate, calm, "handbrake");
            Assert.Greater(Look(baseCar, 0f, 1f).Rate, calm, "braking");
            Assert.Greater(Look(Car(Surface.Asphalt, true, 30f, WinterRoad.PackedSnow)).Rate, calm, "faster");
            var gravel = Car(Surface.Gravel, true, 15f); float g0 = Look(gravel).Rate;
            gravel.WheelSlip = 5f; Assert.Greater(Look(gravel).Rate, g0, "dust: wheelspin");
        }

        [Test]
        public void DustOnDryGravelOnly()
        {
            var dry = Look(Car(Surface.Gravel, true, 20f));
            Assert.AreEqual(CarPowder.Kind.Dust, dry.Kind, "dry summer gravel road");
            Assert.Greater(dry.Life, Look(Car(Surface.Asphalt, true, 20f, WinterRoad.PackedSnow)).Life, "dust hangs longer than snow");
            Assert.Greater(dry.Rate, Look(Car(Surface.Gravel, true, 8f)).Rate, "grows with speed");
            Assert.AreEqual(CarPowder.Kind.None, Look(Car(Surface.Gravel, true, 20f), 0f, 0f, 1f).Kind, "wet gravel: no dust");
            Assert.Less(Look(Car(Surface.Gravel, true, 20f), 0f, 0f, 0f, -8f).Rate, dry.Rate * 0.5f, "frozen gravel dusts little");
            var off = Look(Car(Surface.Offroad, false, 20f));
            Assert.AreEqual(CarPowder.Kind.Dust, off.Kind, "dry ground off road");
            Assert.Less(off.Rate, dry.Rate, "less than a gravel road");
            Assert.AreEqual(CarPowder.Kind.None, Look(Car(Surface.Gravel, true, 2f)).Kind, "crawling: none");
        }

        [Test]
        public void WetnessFollowsRainAndDries()
        {
            float w = 0f;
            for (int i = 0; i < 600; i++) w = CarPowder.Wetness(w, 2f, 1f);     // 10 min of rain
            Assert.Greater(w, 0.99f);
            for (int i = 0; i < 300; i++) w = CarPowder.Wetness(w, 0f, 1f);     // 5 min after
            Assert.Greater(w, 0.5f, "still wet 5 min after the rain");
            for (int i = 0; i < 3600; i++) w = CarPowder.Wetness(w, 0f, 1f);    // an hour later
            Assert.Less(w, 0.05f, "dry again");
            Assert.AreEqual(0f, CarPowder.Wetness(0f, 0.02f, 10f), 1e-5f, "a trace is dry");
        }

        [Test]
        public void Bounded()
        {
            var worst = Car(Surface.Offroad, false, 60f); worst.WheelSlip = 30f; worst.VR = 20f; worst.Drifting = true; worst.HandbrakeOn = true;
            foreach (var cover in new[] { 0f, 1f })
            {
                var l = Look(worst, cover, 1f);
                Assert.LessOrEqual(l.Rate, CarPowder.MaxRate);
                Assert.LessOrEqual(l.Life, 5f);
                Assert.LessOrEqual(l.Size, 2f);
                Assert.LessOrEqual(l.Alpha, 0.5f);
            }
        }
    }
}
