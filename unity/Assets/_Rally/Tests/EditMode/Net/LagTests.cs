using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Rally.Net;
using Unity.Mathematics;

namespace Rally.Tests.Net
{
    /// <summary>Friends' cars over a bad line (LagSim): how far from the true place they are drawn, and how much they jump between two frames.</summary>
    public class LagTests
    {
        public struct Result
        {
            public double Mean, P95, Max, JumpMax, JumpP99, HeightMax;
            public override string ToString() => FormattableString.Invariant($"mean {Mean:0.00} m, 95 % {P95:0.00} m, max {Max:0.00} m; frame jump max {JumpMax:0.00} m, 99 % {JumpP99:0.00} m; height max {HeightMax:0.00} m");
        }

        /// <summary>
        /// A drives the recorded stage; another screen draws A at 60 frames a second. Error = the drawn place against A's true place
        /// at that moment (plan view); jump = how much the drawn step from the last frame differs from the true step.
        /// </summary>
        /// <param name="relayed">A is a guest and the viewer another guest (guest → host → guest); else the host drives and a guest looks</param>
        public static Result Measure(RecordedDrive drive, LagWire wire, bool relayed, double settleMs = 5000)
        {
            const double HostClock = 1000, AClock = 7000, BClock = -400;
            var room = new LagRoom(wire, HostClock);
            var a = room.AddGuest("a", "A", AClock);
            var viewer = room.AddGuest("b", "B", BClock);
            Session driver = relayed ? a : room.Host;
            double driverClock = relayed ? AClock : HostClock;
            string key = relayed ? "a" : "host";
            var errors = new List<double>(); var jumps = new List<double>();
            double height = 0;
            double3 drawnWas = default, trueWas = default; bool has = false;
            double nextSend = 0, nextDraw = 7.3;   // the two screens do not refresh together
            double end = (drive.Frames.Count - 2) * RecordedDrive.FrameMs;
            for (double t = 0; t < end; t += 1)
            {
                room.Step(t);
                if (t >= nextSend)
                {
                    int i = (int)Math.Round(nextSend / RecordedDrive.FrameMs);
                    nextSend += RecordedDrive.FrameMs;
                    driver.SendState(drive.Frames[i], t + driverClock);
                }
                if (t < nextDraw) continue;
                nextDraw += RecordedDrive.FrameMs;
                if (t < settleMs || !viewer.Peers.TryGetValue(key, out var peer) || !peer.Track.TrySample(t + BClock, out var pose)) continue;
                var drawn = new double3(pose.X, pose.Y, pose.Z);
                var truth = drive.At(t);
                errors.Add(math.length((drawn - truth).xz));
                height = Math.Max(height, Math.Abs(drawn.y - truth.y));
                if (has) jumps.Add(math.length((drawn - drawnWas - (truth - trueWas)).xz));
                drawnWas = drawn; trueWas = truth; has = true;
            }
            errors.Sort(); jumps.Sort();
            return new Result
            {
                Mean = errors.Average(), P95 = errors[(int)(errors.Count * 0.95)], Max = errors[errors.Count - 1],
                JumpMax = jumps[jumps.Count - 1], JumpP99 = jumps[(int)(jumps.Count * 0.99)], HeightMax = height,
            };
        }

        static readonly (string name, double delay, double jitter, double loss)[] Lines =
        {
            ("same Wi-Fi     5 ms  ± 3   0 %", 5, 3, 0), ("good line     20 ms  ± 5   1 %", 20, 5, 0.01), ("the target    60 ms  ± 20  3 %", 60, 20, 0.03),
            ("mobile       100 ms  ± 30  5 %", 100, 30, 0.05), ("bad          200 ms  ± 50 10 %", 200, 50, 0.10),
        };

        static LagWire Line(double delay, double jitter, double loss, int seed = 1) => new LagWire(seed) { DelayMs = delay, JitterMs = jitter, Loss = loss, Duplicates = 0.01, Reordered = 0.01 };

        [Test]
        public void ReportTheErrorAndTheJumpsOnEveryKindOfLine()
        {
            foreach (var road in new[] { "fjord", "gravel", "pass" })
            {
                var drive = RecordedDrive.Of(road);
                TestContext.WriteLine(FormattableString.Invariant($"LAG {road}: {drive.Frames.Count / 60.0:0} s of driving, mean {drive.MeanKmh:0} km/h, max {drive.MaxKmh:0} km/h"));
                foreach (var l in Lines)
                    foreach (bool relayed in new[] { false, true })
                        TestContext.WriteLine($"LAG {road} {l.name} {(relayed ? "guest-host-guest" : "host-guest      ")}: {Measure(drive, Line(l.delay, l.jitter, l.loss), relayed)}");
            }
        }

        [Test]
        public void OnTheTargetLineAFriendIsDrawnWithinHalfAMetreWithoutJumps()
        {
            // plan_20261223_internet_multiplayer §8: 60 ms one way, ± 20 ms, 3 % lost; also when the packet goes through the host (120 ms)
            foreach (var road in new[] { "gravel", "pass" })   // means of 86 and 89 km/h, up to 120 and 157
                for (int seed = 1; seed <= 3; seed++)
                    foreach (bool relayed in new[] { false, true })
                    {
                        var r = Measure(RecordedDrive.Of(road), Line(60, 20, 0.03, seed), relayed);
                        TestContext.WriteLine($"LAG target {road} seed {seed} {(relayed ? "relayed" : "direct ")}: {r}");
                        Assert.Less(r.Mean, relayed ? 0.2 : 0.1, road);
                        Assert.Less(r.JumpP99, relayed ? 0.15 : 0.05, road);
                        Assert.Less(r.JumpMax, relayed ? 0.6 : 0.3, road);
                    }
        }

        static StatePacket Moving(double x, double v, int? seq = null, double? sent = null) => new StatePacket { X = x, Yaw = Math.PI / 2, Speed = Math.Abs(v), Vx = v, Vz = 0, Seq = seq, SentMs = sent, Name = "A", Kind = "buggy" };

        [Test]
        public void ACarIsPredictedByItsPacketsAgeAndRollsOutWhenNothingComes()
        {
            var track = new GhostTrack();
            Assert.IsTrue(track.Push(Moving(0, 20, 1), 1060, 1000));
            track.TrySample(1100, out var p);
            Assert.AreEqual(2.0, p.X, 1e-6, "100 ms after it was sent, not after it arrived");
            Assert.AreEqual(100, track.AgeMs(1100), 1e-9);
            track.TrySample(1250, out p); Assert.AreEqual(5.0, p.X, 1e-6);
            double x = p.X, step = double.MaxValue;
            for (double t = 1266; t < 3000; t += 16)
            {
                track.TrySample(t, out p);
                Assert.LessOrEqual(p.X - x, step + 1e-9, "never faster again"); Assert.GreaterOrEqual(p.X, x, "never backwards");
                step = p.X - x; x = p.X;
            }
            Assert.AreEqual(5.0 + 20 * GhostTrack.EaseMs / 1000, x, 0.01, "stands");
            Assert.AreEqual(0, p.Vx, 0.01);

            // braking hard: it stops, it does not roll back
            track = new GhostTrack();
            track.Push(Moving(0, 2.0, 1), 1000, 1000); track.Push(Moving(0.1, 1.0, 2), 1080, 1080);
            track.TrySample(1280, out var a); track.TrySample(1330, out var b);
            Assert.GreaterOrEqual(b.X, a.X - 1e-9); Assert.Greater(b.X, 0.1);

            // a crash's speed change is not carried on
            track = new GhostTrack();
            track.Push(Moving(0, 20, 1), 1000, 1000); track.Push(Moving(1.6, 0, 2), 1080, 1080);
            track.TrySample(1280, out p);
            Assert.Less(Math.Abs(p.X - 1.6), 0.5);
        }

        [Test]
        public void OldAndRepeatedPacketsAreDroppedAndCorrectionsAreBlendedOrSnapped()
        {
            var track = new GhostTrack();
            Assert.IsTrue(track.Push(Moving(0, 20, 5), 1000, 1000));
            Assert.IsFalse(track.Push(Moving(0, 20, 5), 1010, 1000), "the same one again");
            Assert.IsFalse(track.Push(Moving(-1.6, 20, 4), 1020, 920), "overtaken");
            Assert.AreEqual(1, track.Count);

            // the next one says 1 m further than guessed: nothing moves at once, all of it is taken after 150 ms
            track.TrySample(1080, out var before);
            Assert.IsTrue(track.Push(Moving(2.6, 20, 6), 1080, 1080));
            track.TrySample(1080, out var after);
            Assert.AreEqual(before.X, after.X, 1e-9);
            track.TrySample(1080 + GhostTrack.BlendMs, out after);
            Assert.AreEqual(2.6 + 20 * GhostTrack.BlendMs / 1000, after.X, 1e-6);

            // RECOVER: 30 m back is a jump, without a glide and without a guess from the two places
            Assert.IsTrue(track.Push(Moving(-27.4, 0, 7), 1240, 1240));
            track.TrySample(1240, out after); Assert.AreEqual(-27.4, after.X, 1e-6);
            track.TrySample(1340, out after); Assert.AreEqual(-27.4, after.X, 1e-6); Assert.AreEqual(0, after.Y, 1e-6);
        }

        [Test]
        public void PacketsWithoutASendTimeAreDrawnAsBeforeAndAGuestSendsNoneBeforeItKnowsTheHostsClock()
        {
            var track = new GhostTrack(100);
            Assert.IsTrue(track.Push(new StatePacket { X = 0, Speed = 100 }, 1000)); Assert.IsTrue(track.Push(new StatePacket { X = 8, Speed = 100 }, 1080));
            Assert.IsTrue(track.Push(new StatePacket { X = 8, Speed = 100 }, 1080), "no sequence number: nothing to tell a copy by");
            track.TrySample(1140, out var p); Assert.AreEqual(4, p.X, 1e-9); Assert.IsFalse(p.Predicted);
            track.TrySample(5000, out p); Assert.AreEqual(8, p.X, 1e-9, "held at the newest");

            var room = new LagRoom(new LagWire(1) { DelayMs = 40 }, hostClock: 1000);
            var a = room.AddGuest("a", "A", 7000); var b = room.AddGuest("b", "B", -400);
            GhostPose At(Session s, string key, double clock) { Assert.IsTrue(s.Peers[key].Track.TrySample(room.NowMs + clock, out var q), key); return q; }
            for (double t = 0; t <= 900; t += 20)
            {
                room.Step(t);
                a.SendState(Moving(t * 0.02, 20), t + 7000); room.Host.SendState(Moving(t * 0.02, 20), t + 1000);
            }
            Assert.IsFalse(At(room.Host, "a", 1000).Predicted, "a has had no heartbeat reply: its packets carry no send time");
            Assert.IsFalse(At(b, "host", -400).Predicted, "the host's do, but b does not know the host's clock yet");
            double was = At(b, "a", -400).X, step = 0;
            for (double t = 920; t <= 3000; t += 20)
            {
                room.Step(t);
                a.SendState(Moving(t * 0.02, 20), t + 7000); room.Host.SendState(Moving(t * 0.02, 20), t + 1000);
                double x = At(b, "a", -400).X; step = Math.Max(step, x - was); was = x;
            }
            Assert.AreEqual(60, At(room.Host, "a", 1000).X, 0.1, "host sees a where it is");
            Assert.AreEqual(60, At(b, "a", -400).X, 0.1, "b sees a (through the host) where it is");
            Assert.AreEqual(60, At(b, "host", -400).X, 0.1);
            Assert.Less(step, 1.5, "0.4 m a step; no jump when the clock comes in");
        }

        [Test]
        public void TheHostDoesNotPassOnWhatWasOvertaken()
        {
            var wire = new LagWire(1);
            var room = new LagRoom(wire);
            room.AddGuest("a", "A", 0); var b = room.AddGuest("b", "B", 0);
            room.Host.OnHostData("a", Moving(1, 10, 2, 100).Encode());
            room.Host.OnHostData("a", Moving(0, 10, 1, 20).Encode());
            room.Host.OnHostData("a", Moving(1, 10, 2, 100).Encode());
            room.Step(10);
            Assert.AreEqual(1, b.Peers["a"].Track.Count);
        }

        [Test]
        public void APredictedCarStaysOnOurGround()
        {
            Assert.AreEqual(100.5, GhostTrack.OnGround(100.0, 100.5, 100.0, 100.0), 1e-9, "uphill ahead: not into the hill");
            Assert.AreEqual(100.1, GhostTrack.OnGround(101.0, 100.0, 100.5, 100.5), 1e-9, "over a crest: not floating");
            Assert.AreEqual(101.4, GhostTrack.OnGround(101.4, 100.0, 101.5, 100.0), 1e-9, "in a jump: it flies on");
            Assert.AreEqual(100.3, GhostTrack.OnGround(100.0, 100.3, 99.6, 100.1), 1e-9, "our coarser ground is higher: on it, not under it");
            Assert.AreEqual(50.0, GhostTrack.OnGround(50.0, 300.0, 50.0, 298.0), 1e-9, "in a tunnel we have not loaded: not up on the mountain");
        }

        /// <summary>One car on a line with the game's contact rules (GameController.UpdateCarContact / OnBump).</summary>
        sealed class LineCar
        {
            public Session Session; public string Other; public double Clock, X, V; public int Impacts;
            readonly ContactBook book = new ContactBook();
            const float Mass = 1200f;
            static CarBox Box(double x) => new CarBox(new float2((float)x, 0), math.PI / 2, 1.8f, 4.2f);
            public void Listen() => Session.BumpReceived += (f, b) => { if (book.Touch(f, now / 1000, RoundTrip, b.AtMs / 1000)) { Impacts++; V += b.Nx * b.J / Mass; } };
            double now;
            double RoundTrip => Session.Peers.TryGetValue(Other, out var p) ? 2 * p.Track.TravelMs / 1000 : 0;
            public void Frame(double t, double dt)
            {
                now = t + Clock;
                X += V * dt;
                Session.SendState(Moving(X, V), now);
                if (!Session.Peers.TryGetValue(Other, out var p) || p.Track.AgeMs(now) > 300 || !p.Track.TrySample(now, out var pose)) return;
                if (!CarContact.Overlap(Box(X), Box(pose.X), out var n, out float depth)) return;
                X += n.x * Math.Min(depth * 0.5f, CarContact.MaxPushPerFrame);
                float j = CarContact.Impulse(n, new float2((float)V, 0), new float2((float)pose.Vx, 0), Mass, Mass, out float closing).x;
                if (!book.Touch(Other, now / 1000, RoundTrip)) { if (closing > 0) V += n.x * closing * 0.5; return; }
                if (j == 0) return;
                Impacts++;
                V += j / Mass;
                Session.SendBump(Other, new Bump { Nx = -n.x, Nz = 0, V = closing, J = Math.Abs(j), M = Mass });
            }
        }

        [Test]
        public void OneCrashIsOneImpactForEachCarHoweverLateTheBumpArrives()
        {
            // both guests, so everything goes through the host: twice these times
            foreach (var (delay, jitter) in new[] { (5.0, 0.0), (60.0, 20.0), (90.0, 30.0), (110.0, 30.0), (120.0, 10.0) })
                foreach (double speed in new[] { 15.0, 30.0 })
                    for (int seed = 1; seed <= 20; seed++)
                    {
                        var room = new LagRoom(new LagWire(seed) { DelayMs = delay, JitterMs = jitter, Duplicates = 0.2, Reordered = 0.05 }, 1000);
                        var a = new LineCar { Session = room.AddGuest("a", "A", 7000), Other = "b", Clock = 7000, X = -80 * speed / 30, V = speed };
                        var b = new LineCar { Session = room.AddGuest("b", "B", -400), Other = "a", Clock = -400, X = 0, V = 10 };
                        a.Listen(); b.Listen();
                        for (double t = 0; t < 12000; t += 1000.0 / 60) { room.Step(t); a.Frame(t, 1 / 60.0); b.Frame(t, 1 / 60.0); }
                        string on = $"{delay} ± {jitter} ms, {speed} m/s, seed {seed}: impacts {a.Impacts} / {b.Impacts}, speeds {a.V:0.0} / {b.V:0.0}";
                        Assert.AreEqual(1, a.Impacts, on); Assert.AreEqual(1, b.Impacts, on);
                    }
        }

        [Test]
        public void ABumpThatIsLateIsStillTheContactAlreadyTaken()
        {
            var book = new ContactBook();
            Assert.IsTrue(book.Touch("a", 10.0));
            Assert.IsFalse(book.Touch("a", 10.45, 0, 10.02), "450 ms on the way: that crash");
            Assert.IsTrue(book.Touch("a", 10.8, 0, 10.6), "a later one");
            Assert.IsTrue(book.Touch("b", 10.8, 0, 10.3), "one only they saw");
            Assert.IsFalse(book.Touch("b", 10.9), "and then our own screen sees it too");
            Assert.IsFalse(book.Touch("b", 11.4, 0.4), "240 ms each way: what we see of them is still from before the crash");
        }
    }
}
