using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Gameplay;
using Rally.Geo;
using Unity.Mathematics;

namespace Rally.Tests.Edit.Gameplay
{
    /// <summary>The 2026-12-10 HUD helpers after coastlinedrive.com: the speed-limit sign, RECOVER and the welcome card.</summary>
    public class HudAssistTests
    {
        static SpeedLimitSegment Line(int kmh, params (double e, double n)[] pts)
        {
            var l = new SpeedLimitSegment { Kmh = kmh };
            foreach (var (e, n) in pts) l.Points.Add(new Utm33(e, n));
            return l;
        }

        // ---- speed-limit sign ----

        [Test]
        public void LimitIsTheNearestPolylineWithinTwelveMetres()
        {
            var limits = new List<SpeedLimitSegment> { Line(80, (0, 0), (1000, 0)), Line(50, (0, 30), (1000, 30)) };
            Assert.AreEqual(80, SpeedLimitRule.KmhAt(limits, new Utm33(500, 4), new double2(1, 0)));
            Assert.AreEqual(50, SpeedLimitRule.KmhAt(limits, new Utm33(500, 26), new double2(1, 0)));
            Assert.AreEqual(0, SpeedLimitRule.KmhAt(limits, new Utm33(500, 15), new double2(1, 0)), "13+ m from both: unknown");
            Assert.AreEqual(0, SpeedLimitRule.KmhAt(null, new Utm33(0, 0), double2.zero));
        }

        [Test]
        public void AtAJunctionTheRoadAlongTheHeadingWins()
        {
            // The main road (60) runs east; a side road (30) leaves it north from x = 500. The car is at the junction,
            // 2 m nearer the side road's start than the main road's centre, heading east.
            var limits = new List<SpeedLimitSegment> { Line(60, (0, 0), (1000, 0)), Line(30, (500, 1), (500, 400)) };
            var p = new Utm33(500.5, 2.5);
            Assert.AreEqual(60, SpeedLimitRule.KmhAt(limits, p, new double2(1, 0)), "heading east: the main road");
            Assert.AreEqual(30, SpeedLimitRule.KmhAt(limits, p, new double2(0, 1)), "turning north: the side road");
            Assert.AreEqual(30, SpeedLimitRule.KmhAt(limits, p, double2.zero), "no heading: plain nearest");
        }

        /// <summary>Tåsentunnelen, 2026-12-27: a tunnel (70, on the register's own line) under a street (40) that runs along it, OSM's tube 3 m nearer the street's line; the road goes on outside.</summary>
        [Test]
        public void ATunnelAndTheStreetAboveKeepTheirOwnLimits()
        {
            var raw = new List<SpeedLimitSegment> { Line(70, (0, 0), (1000, 0)), Line(40, (300, 5), (700, 5)) };
            var run = new NvdbTubeRun { Id = 1, Points = new List<double3> { new double3(200, 0, 0), new double3(800, 0, 0) } };
            var limits = TubeLimits.Mark(raw, new List<NvdbTubeRun> { run });
            Assert.AreEqual(4, limits.Count, "cut at both mouths"); Assert.AreEqual(1, limits.FindAll(l => l.Tube).Count); Assert.AreEqual(2, raw.Count);
            var east = new double2(1, 0); int At(double e, double n, bool? tube) => SpeedLimitRule.KmhAt(limits, new Utm33(e, n), east, tube: tube);
            Assert.AreEqual(40, SpeedLimitRule.KmhAt(raw, new Utm33(500, 3), east), "without the levels: the street's");
            Assert.AreEqual(70, At(500, 3, true), "in the tunnel"); Assert.AreEqual(40, At(500, 2, false), "on the street above, nearer the tunnel's line");
            Assert.AreEqual(70, At(500, -28, true), "OSM's tube 28 m beside the real one"); Assert.AreEqual(70, At(100, 0, false)); Assert.AreEqual(70, At(190, 0, true), "OSM's mouth further out");
            Assert.AreEqual(70, At(210, 0, false), "or further in"); Assert.AreEqual(4, TubeLimits.Mark(limits, new List<NvdbTubeRun> { run }).Count, "marking again changes nothing");
        }

        [Test]
        public void ShownLimitIsCalm()
        {
            var r = new SpeedLimitRule();
            Assert.AreEqual(80, r.Update(80, true, 0.2f), "the first answer shows at once");
            Assert.AreEqual(80, r.Update(50, true, 0.2f), "a change waits");
            Assert.AreEqual(80, r.Update(80, true, 0.2f), "a blip back resets the wait");
            r.Update(50, true, 0.2f); r.Update(50, true, 0.2f);
            Assert.AreEqual(50, r.Update(50, true, 0.2f), "0.6 s of 50: shown");
            Assert.AreEqual(50, r.Update(0, true, 0.2f), "a moment without an answer keeps it");
            Assert.AreEqual(50, r.Update(50, false, 0.6f), "off the road briefly keeps it");
            Assert.AreEqual(50, r.Update(0, false, 0.6f));
            Assert.AreEqual(0, r.Update(0, false, 1.0f), "1.6 s off the road: hidden");
            Assert.AreEqual(60, r.Update(60, true, 0.2f), "back on a road: at once");
            r.Reset();
            Assert.AreEqual(0, r.Shown);
        }

        [Test]
        public void OverTheLimitOnlyPastTheMargin()
        {
            Assert.IsFalse(SpeedLimitRule.Over(55f, 50));
            Assert.IsTrue(SpeedLimitRule.Over(55.5f, 50));
            Assert.IsFalse(SpeedLimitRule.Over(200f, 0), "no limit known");
        }

        // ---- TO ROAD (RECOVER until 2026-12-25) ----

        [Test]
        public void RecoverPoseIsTheRightLaneAlongTheGuide()
        {
            // A two-lane road (half 3.5 m) running north; heading north: right lane is east of the centre.
            var (pos, dir) = Recovery.Pose(new double2(100, 200), new double2(0, 5), 3.5f, new double2(0.2, 1));
            Assert.AreEqual(101.75, pos.x, 1e-6); Assert.AreEqual(200, pos.y, 1e-6);
            Assert.AreEqual(1, dir.y, 1e-9);
            Assert.AreEqual(0f, Recovery.Yaw(dir), 1e-6f);
            // Heading south on the same road: the tangent flips and the right lane is west.
            (pos, dir) = Recovery.Pose(new double2(100, 200), new double2(0, 5), 3.5f, new double2(0, -1));
            Assert.AreEqual(98.25, pos.x, 1e-6); Assert.AreEqual(-1, dir.y, 1e-9);
            Assert.AreEqual(math.PI, math.abs(Recovery.Yaw(dir)), 1e-5f);
            // A one-lane road (half 2 m): the centre line.
            (pos, _) = Recovery.Pose(new double2(100, 200), new double2(1, 0), 2f, new double2(1, 0));
            Assert.AreEqual(100, pos.x, 1e-6); Assert.AreEqual(200, pos.y, 1e-6);
        }

        [Test]
        public void RecoverPoseRightSideMatchesTheCarsRight()
        {
            // Whatever the direction, the offset is CarSim.Right of the chosen yaw.
            var (pos, dir) = Recovery.Pose(double2.zero, new double2(1, 1), 4f, new double2(1, 1));
            float yaw = Recovery.Yaw(dir);
            var right = Rally.Vehicle.CarSim.Right(yaw);
            Assert.AreEqual(2.0, math.dot(pos, (double2)right), 1e-5);
        }

        [Test]
        public void StageRecoveryIsNoShortcut()
        {
            Assert.AreEqual(1200f, Recovery.StageS(1200f, 1500f), "behind the best point: the nearest point");
            Assert.AreEqual(1530f, Recovery.StageS(1800f, 1500f), "across a hairpin: back to where the car left the road");
        }

        [Test]
        public void RecoverOnlyWhileRacingAndNotHeld()
        {
            Assert.IsTrue(Recovery.Allowed(Phase.Racing, false, false, 10f));
            Assert.IsFalse(Recovery.Allowed(Phase.Countdown, false, false, 10f));
            Assert.IsFalse(Recovery.Allowed(Phase.Finished, false, false, 10f));
            Assert.IsFalse(Recovery.Allowed(Phase.Racing, true, false, 10f), "repair under way");
            Assert.IsFalse(Recovery.Allowed(Phase.Racing, false, true, 10f), "LOADING AHEAD hold");
            Assert.AreEqual("", Recovery.Refusal(Phase.Racing, false, false, 1f), "a double tap: ignored without a message");
        }

        [Test]
        public void RecoverCostsFiveSecondsOnAStageOnly()
        {
            var g = new GameFlow(); g.WorldReady(); g.StartEngine();
            g.OnRecover();
            Assert.AreEqual(0, g.Recoveries, "not before the start");
            g.Update(3f);
            g.OnRecover();
            Assert.AreEqual(1, g.Recoveries); Assert.AreEqual(Recovery.PenaltySeconds, g.PenaltyTime, 1e-6f);
            g.Restart();
            Assert.AreEqual(0, g.Recoveries); Assert.AreEqual(0f, g.PenaltyTime);
            var free = new GameFlow { FreeDrive = true }; free.WorldReady(); free.StartEngine(); free.Update(3f);
            free.OnRecover();
            Assert.AreEqual(1, free.Recoveries); Assert.AreEqual(0f, free.PenaltyTime, "free drive: no clock to charge");
        }

        [Test]
        public void HintAfterFourStuckSecondsOffTheRoad()
        {
            var h = new RecoverHint();
            for (int i = 0; i < 39; i++) h.Update(0.1f, true, false, 0f, 0.5f);
            Assert.IsFalse(h.Show, "3.9 s");
            Assert.IsTrue(h.Update(0.2f, true, false, 0f, 0.5f), "4.1 s stuck off the road");
            Assert.IsFalse(h.Update(0.1f, true, false, 0f, 4f), "moving again clears it");
            for (int i = 0; i < 50; i++) h.Update(0.1f, true, true, 0f, 0f);
            Assert.IsFalse(h.Show, "stopped on the road: not stuck");
            for (int i = 0; i < 50; i++) h.Update(0.1f, true, true, 0.5f, 0f);
            Assert.IsTrue(h.Show, "standing in water on a road: stuck");
            Assert.IsFalse(h.Update(0.1f, false, false, 0f, 0f), "not racing");
        }

        [Test]
        public void RepairWorkLineNamesWhatIsFixed()
        {
            StringAssert.StartsWith("TYRE", RoadsideRepair.WorkText(RepairKind.Wheel));
            StringAssert.Contains("+60 S", RoadsideRepair.WorkText(RepairKind.Wheel));
            StringAssert.StartsWith("RADIATOR", RoadsideRepair.WorkText(RepairKind.Radiator));
            StringAssert.Contains("+90 S", RoadsideRepair.WorkText(RepairKind.Radiator));
            Assert.AreEqual("", RoadsideRepair.WorkText(RepairKind.None), "no repair: the panel's work row hides");
        }

        // ---- welcome card ----

        [Test]
        public void WelcomeOnceAtTheFirstCountdown()
        {
            Assert.IsTrue(WelcomeCard.ShouldShow(null, Phase.Countdown));
            Assert.IsTrue(WelcomeCard.ShouldShow("", Phase.Countdown));
            Assert.IsFalse(WelcomeCard.ShouldShow("1", Phase.Countdown), "seen in this browser");
            Assert.IsFalse(WelcomeCard.ShouldShow(null, Phase.Intro));
            Assert.IsFalse(WelcomeCard.ShouldShow(null, Phase.Racing));
        }

        [Test]
        public void WelcomeExplainsThePlayersInput()
        {
            Assert.AreEqual(InputKind.Keyboard, WelcomeCard.Pick(false, false, false));
            Assert.AreEqual(InputKind.Touch, WelcomeCard.Pick(true, false, false));
            Assert.AreEqual(InputKind.Gamepad, WelcomeCard.Pick(true, true, false), "a pad on a tablet: the pad");
            Assert.AreEqual(InputKind.Wheel, WelcomeCard.Pick(false, true, true));
            foreach (InputKind k in System.Enum.GetValues(typeof(InputKind)))
            {
                var rows = WelcomeCard.Controls(k);
                Assert.That(rows.Count, Is.InRange(5, 8), $"{k}: short");
                bool recover = false;
                foreach (var (what, how) in rows) { Assert.IsNotEmpty(how); if (what.Contains("back to the")) recover = true; }
                Assert.IsTrue(recover, $"{k} names RECOVER or TO ROAD");
            }
            StringAssert.Contains("Backspace", string.Join(" ", WelcomeCard.Controls(InputKind.Keyboard)));
            CollectionAssert.Contains(WelcomeCard.Controls(InputKind.Touch), ("Repaired, back to the start", "RECOVER, top row"), "RECOVER is the start, not the road (owner 2026-12-25)");
            StringAssert.Contains("View", string.Join(" ", WelcomeCard.Controls(InputKind.Gamepad)));
            var tilt = string.Join(" ", WelcomeCard.Controls(InputKind.Touch, true));   // STEERING: TILT (owner 2026-12-13)
            StringAssert.Contains("tilt the phone", tilt);
            StringAssert.Contains("RECOVER", tilt);
            StringAssert.DoesNotContain("arrows", tilt);
            Assert.AreEqual(WelcomeCard.Controls(InputKind.Keyboard), WelcomeCard.Controls(InputKind.Keyboard, true), "tilt only changes the touch card");
        }

        /// <summary>28 Dec 2026: LEARNER with the gas held stood at a road's end for good. Three seconds there and it is turned round; not one who steers, brakes, drives or waits where the road goes on.</summary>
        [Test]
        public void LearnerIsTurnedRoundAtARoadsEnd()
        {
            int Turns(bool learner = true, float speed = 0.3f, float gas = 1f, float brake = 0f, bool steered = false, bool on = false) { var d = new Rally.Gameplay.DeadEnd(); int n = 0; for (float t = 0f; t < 4f; t += 0.05f) if (d.Update(0.05f, learner, speed, gas, brake, steered, () => on)) n++; return n; }
            Assert.AreEqual(1, Turns()); Assert.AreEqual(0, Turns(learner: false)); Assert.AreEqual(1, Turns(speed: 1.4f), "nobody steers: over the end at 5 km/h"); Assert.AreEqual(0, Turns(speed: 3f)); Assert.AreEqual(0, Turns(gas: 0f)); Assert.AreEqual(0, Turns(brake: 1f)); Assert.AreEqual(0, Turns(steered: true)); Assert.AreEqual(0, Turns(on: true));
            // Steered off the road, then straight on over the grass: the driver's own way, for as long as it creeps. Standing there it is turned; back on the road it is forgotten.
            var own = new Rally.Gameplay.DeadEnd(); int turns = 0;
            void Drive(float seconds, float speed, bool steered, bool on) { for (float t = 0f; t < seconds; t += 0.05f) if (own.Update(0.05f, true, speed, 1f, 0f, steered, () => on)) turns++; }
            Drive(1f, 1.4f, true, true); Drive(10f, 1.4f, false, false); Assert.AreEqual(0, turns, "steered off, creeping on");
            Drive(4f, 0.3f, false, false); Assert.AreEqual(1, turns, "stands there");
            Drive(25f, 1.4f, false, true); Drive(4f, 1.4f, false, false); Assert.AreEqual(2, turns, "the next end, nobody steering");
        }
    }
}
