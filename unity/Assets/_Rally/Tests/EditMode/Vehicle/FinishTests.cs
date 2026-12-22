using System;
using System.Linq;
using NUnit.Framework;
using Rally.Core;
using Rally.Gameplay;
using Rally.Geo;
using Rally.Net;
using Rally.Track;
using Rally.Vehicle;
using Unity.Mathematics;

namespace Rally.Tests.Edit.Vehicle
{
    /// <summary>The smooth stop after the finish and the time card's numbers (owner 2026-12-22).</summary>
    public class FinishTests
    {
        [TestCase(50f, Surface.Asphalt)]
        [TestCase(100f, Surface.Asphalt)]
        [TestCase(170f, Surface.Asphalt)]
        [TestCase(80f, Surface.Gravel)]
        public void TheCarComesToASmoothStop(float kmh, Surface surface)
        {
            var ground = new FlatGround { Height = _ => 100f, Surface = surface };
            var route = StageRoute.Make(new[] { new Utm33(0, -5000), new Utm33(0, 5000) }, ground, roadWidth: 7f, surface: surface);
            var spec = CarSpec.For(CarKind.Porsche);
            var s = CarState.Create(spec, 42);
            CarSim.Reset(ref s, spec, ground, new float2(0, -4000), 0f);
            for (int i = 0; i < 60 * 40 && s.SpeedKmh < kmh; i++) CarSim.Step(ref s, spec, new CarInput { Throttle = 1f }, ground, route, ReadOnlySpan<WallBox>.Empty, 1f / 60f);
            float from = s.Pos.z, t = 0f, hardest = 0f, v = s.Speed;
            var player = new CarInput { Throttle = 1f, Handbrake = true, Jump = true };   // the pedals held down: ignored
            while (!FinishStop.Done(s.Speed, t))
            {
                CarSim.Step(ref s, spec, FinishStop.Input(player, s.Speed, t), ground, route, ReadOnlySpan<WallBox>.Empty, 1f / 60f);
                t += 1f / 60f;
                hardest = math.max(hardest, (v - s.Speed) * 60f); v = s.Speed;
                Assert.GreaterOrEqual(s.VF, -0.1f, "never backwards");
            }
            TestContext.WriteLine($"{kmh} km/h on {surface}: {t:0.0} s, {s.Pos.z - from:0} m, hardest {hardest:0.0} m/s2");
            Assert.Less(s.Speed, FinishStop.Still + 0.01f, "standing before the time is up");
            Assert.Less(hardest, 11f, "no emergency stop");
            Assert.Less(s.Pos.z - from, 330f);
        }

        [Test]
        public void SplitsAreAboutEveryTwoKilometres()
        {
            Assert.AreEqual(new[] { 0, 0, 1, 4, 24, StageRecord.Most }, new[] { 400f, 2400f, 3500f, 10100f, 49500f, 900000f }.Select(StageRecord.CountFor).ToArray());
            var r = new StageRecord();
            for (float s = 5f; s < 8400f; s += 0.5f) r.Step(s, 8400f, s / 25f, 25f, 0.02f);
            Assert.AreEqual(new[] { 84f, 168f, 252f }, r.Splits.Select(x => (float)Math.Round(x)).ToArray());
            Assert.AreEqual(2100f, StageRecord.At(0, 8400f), 0.1f);
            Assert.AreEqual(90f, r.TopKmh, 0.1f);
            r.Clear();
            for (float s = 5000f; s < 8400f; s += 0.5f) r.Step(s, 8400f, s, 25f, 0.02f);
            Assert.IsTrue(float.IsNaN(r.Splits[0]) && !float.IsNaN(r.Splits[2]), "a run from further on has no first split");
            Assert.AreEqual("+2.63", StageRecord.Gap(2.63)); Assert.AreEqual("−0.50", StageRecord.Gap(-0.5)); Assert.AreEqual("+1:02.63", StageRecord.Gap(62.63)); Assert.AreEqual("–", StageRecord.Gap(double.NaN));
        }

        [Test]
        public void SplitsAreSavedWithTheRunAndBadOnesDropped()
        {
            var store = new TopTenStore();
            TopTen.Add(store.Get("r1:x", "X"), new TopTenEntry { Name = "A", Player = "a", TimeMs = 66280, Date = 1, Splits = new[] { 20400.0, 39060, 57580 } });
            string text = TopTenCodec.Save(store);
            Assert.AreEqual(new[] { 20400.0, 39060, 57580 }, TopTenCodec.Load(text).Routes["r1:x"].Entries[0].Splits);
            Assert.IsNull(TopTenCodec.Load(text.Replace("57580", "99999")).Routes["r1:x"].Entries[0].Splits, "later than the finish");
            Assert.AreEqual(66280, TopTenCodec.Load(text.Replace("57580", "99999")).Routes["r1:x"].Entries[0].TimeMs);
        }

        [Test]
        public void ThePlaceInTheRace()
        {
            Assert.AreEqual((3, 4, 60f, 65f), GameController.RacePlace(new[] { 65f, 60f, float.NaN }, 70f));
            Assert.AreEqual(1, GameController.RacePlace(new[] { 65f }, 50f).place);
        }
    }
}
