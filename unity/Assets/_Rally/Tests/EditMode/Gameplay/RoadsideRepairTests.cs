using NUnit.Framework;
using Rally.Gameplay;
using Rally.Vehicle;

namespace Rally.Tests.Edit.Gameplay
{
    /// <summary>Roadside repairs (2026-12-08): spare wheel and radiator patch, offered when stopped and damaged, once each per stage.</summary>
    public class RoadsideRepairTests
    {
        static GameFlow Racing() { var g = new GameFlow(); g.WorldReady(); g.StartEngine(); g.Update(3f); return g; }
        static CarDamage Hurt() { var d = new CarDamage { Radiator = 0.4f }; d.Puncture(1); d.Puncture(2); return d; }

        /// <summary>Begin the repair and run it to the end in 0.1 s steps; returns what was repaired.</summary>
        static RepairKind Run(GameFlow g, RepairKind k, ref CarDamage d)
        {
            Assert.IsTrue(g.Repair.Begin(k, g.Phase, 0f, true, d), $"{k} should be offered");
            var done = RepairKind.None;
            for (int i = 0; i < 200 && done == RepairKind.None; i++) done = g.Repair.Update(0.1f, ref d, g);
            return done;
        }

        [Test]
        public void OfferedOnlyWhenStoppedOnTheGroundRacingAndDamaged()
        {
            var g = Racing(); var r = g.Repair; var d = Hurt();
            Assert.AreEqual(RepairOption.Ready, r.Option(RepairKind.Wheel, g.Phase, 0f, true, d));
            Assert.AreEqual(RepairOption.Ready, r.Option(RepairKind.Radiator, g.Phase, 0.2f, true, d), "under 1 km/h counts as stopped");
            Assert.AreEqual(RepairOption.Hidden, r.Option(RepairKind.Wheel, g.Phase, 2f / 3.6f, true, d), "moving");
            Assert.AreEqual(RepairOption.Hidden, r.Option(RepairKind.Wheel, g.Phase, 0f, false, d), "airborne");
            Assert.AreEqual(RepairOption.Hidden, r.Option(RepairKind.Wheel, Phase.Countdown, 0f, true, d), "not racing");
            var healthy = new CarDamage { Body = 0.5f, Engine = 0.3f };
            Assert.AreEqual(RepairOption.Hidden, r.Option(RepairKind.Wheel, g.Phase, 0f, true, healthy), "no flat");
            Assert.AreEqual(RepairOption.Hidden, r.Option(RepairKind.Radiator, g.Phase, 0f, true, healthy), "no leak");
            var wrecked = Hurt(); wrecked.Wrecked = true;
            Assert.AreEqual(RepairOption.Hidden, r.Option(RepairKind.Wheel, g.Phase, 0f, true, wrecked), "wrecked");
            Assert.IsFalse(r.Begin(RepairKind.Wheel, g.Phase, 5f, true, d), "cannot start while moving");
            Assert.IsFalse(r.SpareUsed);
        }

        [Test]
        public void WheelChangeFixesExactlyOneFlatFrontFirstAndAddsItsPenalty()
        {
            var g = Racing(); var d = Hurt();   // flats: front-right, rear-left
            Assert.AreEqual(RepairKind.Wheel, Run(g, RepairKind.Wheel, ref d));
            Assert.AreEqual(1, d.FlatCount);
            Assert.IsFalse(d.Flat(1), "the front flat goes first");
            Assert.IsTrue(d.Flat(2));
            Assert.AreEqual(0.4f, d.Radiator, 1e-6f, "the radiator is untouched");
            Assert.AreEqual(RoadsideRepair.WheelPenaltySeconds, g.PenaltyTime, 1e-4f);
        }

        [Test]
        public void RadiatorPatchClearsTheLeakAndAddsItsPenalty()
        {
            var g = Racing(); var d = Hurt(); d.Engine = 0.2f;
            Assert.AreEqual(RepairKind.Radiator, Run(g, RepairKind.Radiator, ref d));
            Assert.AreEqual(0f, d.Radiator);
            Assert.AreEqual(2, d.FlatCount, "the flats are untouched");
            Assert.AreEqual(0.2f, d.Engine, 1e-6f, "engine damage already done stays");
            Assert.AreEqual(RoadsideRepair.RadiatorPenaltySeconds, g.PenaltyTime, 1e-4f);
            var s = new CarState { OnRoad = true, SurfaceKind = Rally.Core.Surface.Asphalt, Damage = d };
            s.Damage.Flats = 0;
            StringAssert.DoesNotContain("OVERHEAT", CarSim.SlowReason(s, CarSpec.For(default)), "the overheating is cleared");
        }

        [Test]
        public void TheCarIsHeldForTheRepairAndTheFixLandsAtTheEnd()
        {
            var g = Racing(); var d = Hurt(); var r = g.Repair;
            Assert.IsTrue(r.Begin(RepairKind.Wheel, g.Phase, 0f, true, d));
            Assert.IsTrue(r.Holding);
            Assert.AreEqual(RepairOption.Hidden, r.Option(RepairKind.Radiator, g.Phase, 0f, true, d), "one repair at a time");
            Assert.AreEqual(RepairKind.None, r.Update(RoadsideRepair.WheelHoldSeconds * 0.5f, ref d, g));
            Assert.AreEqual(0.5f, r.Progress, 1e-4f);
            Assert.AreEqual(2, d.FlatCount, "not fixed before the end");
            Assert.AreEqual(0f, g.PenaltyTime);
            Assert.AreEqual(RepairKind.Wheel, r.Update(RoadsideRepair.WheelHoldSeconds * 0.6f, ref d, g));
            Assert.IsFalse(r.Holding);
        }

        [Test]
        public void EachRepairOncePerStage()
        {
            var g = Racing(); var d = Hurt();
            Run(g, RepairKind.Wheel, ref d);
            Run(g, RepairKind.Radiator, ref d);
            Assert.AreEqual(RepairOption.Used, g.Repair.Option(RepairKind.Wheel, g.Phase, 0f, true, d), "the second flat: spare already used");
            Assert.IsFalse(g.Repair.Begin(RepairKind.Wheel, g.Phase, 0f, true, d));
            d.Radiator = 0.3f;
            Assert.AreEqual(RepairOption.Used, g.Repair.Option(RepairKind.Radiator, g.Phase, 0f, true, d));
            Assert.IsFalse(g.Repair.Begin(RepairKind.Radiator, g.Phase, 0f, true, d));
            Assert.AreEqual(RoadsideRepair.WheelPenaltySeconds + RoadsideRepair.RadiatorPenaltySeconds, g.PenaltyTime, 1e-4f);
        }

        [Test]
        public void ANewStageOrRestartGivesTheSpareAndThePatchBack()
        {
            foreach (var reset in new System.Action<GameFlow>[] { f => f.Restart(), f => f.Reload() })
            {
                var g = Racing(); var d = Hurt();
                Run(g, RepairKind.Wheel, ref d);
                Run(g, RepairKind.Radiator, ref d);
                Assert.IsTrue(g.Repair.SpareUsed && g.Repair.PatchUsed);
                reset(g);
                Assert.IsFalse(g.Repair.SpareUsed || g.Repair.PatchUsed || g.Repair.Holding);
                Assert.AreEqual(0f, g.PenaltyTime);
            }
            var h = Racing(); var e = Hurt();
            Assert.IsTrue(h.Repair.Begin(RepairKind.Wheel, h.Phase, 0f, true, e));
            h.Restart();
            Assert.IsFalse(h.Repair.Holding, "a restart drops a repair under way");
        }

        [Test]
        public void MenuWhileDrivingIsAPauseThatKeepsTheRepairsUsed()
        {
            var g = Racing(); var d = Hurt();
            Run(g, RepairKind.Wheel, ref d);
            float penalty = g.PenaltyTime;
            g.ToMenu();
            Assert.IsTrue(g.Paused);
            Assert.IsTrue(g.Repair.SpareUsed, "the same drive carries on: the spare stays used (owner 2026-12-10)");
            Assert.AreEqual(penalty, g.PenaltyTime);
            g.StartEngine();
            Assert.AreEqual(Phase.Racing, g.Phase);
            Assert.IsTrue(g.Repair.SpareUsed);
        }

        [Test]
        public void FreeDriveRepairsWithoutAPenaltyAndAFinishDropsAnUnfinishedRepair()
        {
            var g = Racing(); g.FreeDrive = true; var d = Hurt();
            Assert.AreEqual(RepairKind.Wheel, Run(g, RepairKind.Wheel, ref d));
            Assert.AreEqual(0f, g.PenaltyTime);
            var f = Racing(); var e = Hurt();
            Assert.IsTrue(f.Repair.Begin(RepairKind.Radiator, f.Phase, 0f, true, e));
            f.Finish();
            Assert.AreEqual(RepairKind.None, f.Repair.Update(10f, ref e, f));
            Assert.AreEqual(0.4f, e.Radiator, 1e-6f);
        }
    }
}
