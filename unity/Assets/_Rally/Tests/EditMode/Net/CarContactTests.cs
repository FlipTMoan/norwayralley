using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.Net;
using Rally.Vehicle;
using Unity.Mathematics;

namespace Rally.Tests.Net
{
    /// <summary>Friends' cars on one road (tasks/plan_20261215_car_contact.md): grid slots, car-to-car impulses, damage, the bump message.</summary>
    public class CarContactTests
    {
        sealed class Wire : IPeerTransport
        {
            public readonly List<(string id, Dictionary<string, object> msg)> Out = new List<(string, Dictionary<string, object>)>();
            public bool Send(string id, Dictionary<string, object> msg, string label) { Out.Add((id, new Dictionary<string, object>(msg))); return true; }
            public bool IsOpen(string id, string label) => true;
            public void Disconnect(string id) { }
            public void Close() { }
        }

        static readonly float[] Halves = { 2.5f, 3f, 3.5f, 4.5f, 6f };

        [Test]
        public void GridSlotsAreDistinctInsideTheLanesAndNeverOverlap()
        {
            float wide = StartGrid.MaxCarWidth, longest = 5.36f;
            foreach (float half in Halves)
            {
                var boxes = new List<CarBox>();
                for (int slot = 0; slot < StartGrid.MaxSlots; slot++)
                {
                    var (back, side) = StartGrid.Offset(slot, half);
                    Assert.GreaterOrEqual(back, 0f);
                    if (RoadConstants.IsTwoLane(half)) Assert.LessOrEqual(math.abs(side) + wide * 0.5f, half, $"half {half} slot {slot} off the road");
                    else Assert.AreEqual(0f, side, "one-lane road: single file on the centre");
                    // straight road north from the line at the origin: back = −z, side = +x
                    var box = new CarBox(new float2(side, -back), 0f, wide, longest);
                    foreach (var other in boxes) Assert.IsFalse(CarContact.Overlap(box, other, out _, out _), $"half {half}: slot {slot} overlaps");
                    boxes.Add(box);
                }
            }
            Assert.AreEqual(StartGrid.Offset(5, 3.5f), StartGrid.Offset(5, 3.5f));
            Assert.AreEqual(StartGrid.Offset(0, 3.5f), StartGrid.Offset(-1, 3.5f), "an unknown slot drives as slot 0");
        }

        [Test]
        public void GridSlotsFollowTheHostsJoinOrderAndARejoinKeepsItsSlot()
        {
            double now = 0;
            var host = new Session("HOST", "porsche", new Wire(), () => now) { IsHost = true };
            host.AcceptGuest("a", "ELG-42", "porsche");
            host.AcceptGuest("b", "REV-17", "volvo240");
            host.AcceptGuest("c", "FJO-03", "buggy");
            Assert.AreEqual(new[] { 1, 2, 3 }, new[] { host.Peers["a"].Slot, host.Peers["b"].Slot, host.Peers["c"].Slot });
            host.DropPeer("b");
            host.AcceptGuest("b2", "REV-17", "volvo240");
            Assert.AreEqual(2, host.Peers["b2"].Slot);
            var spots = new HashSet<(float, float)>();
            foreach (var p in host.Peers.Values) Assert.IsTrue(spots.Add(StartGrid.Offset(p.Slot, 3.5f)));
            Assert.IsTrue(spots.Add(StartGrid.Offset(host.Slot, 3.5f)), "the host's slot 0 is free too");
        }

        [Test]
        public void OverlapPushesApartAlongTheShallowAxis()
        {
            var a = new CarBox(new float2(0f, 0f), 0f, 1.8f, 4.2f);
            var b = new CarBox(new float2(1.5f, 0.2f), 0f, 1.8f, 4.2f);   // side by side, 0.3 m into each other
            Assert.IsTrue(CarContact.Overlap(a, b, out var n, out float depth));
            Assert.AreEqual(-1f, n.x, 1e-4f);
            Assert.AreEqual(0.3f, depth, 1e-4f);
            Assert.IsTrue(CarContact.Overlap(b, a, out var n2, out _));
            Assert.AreEqual(-n.x, n2.x, 1e-4f, "symmetric");
            Assert.IsFalse(CarContact.Overlap(a, new CarBox(new float2(0f, 4.3f), 0f, 1.8f, 4.2f), out _, out _));
            Assert.IsTrue(CarContact.Overlap(a, new CarBox(new float2(0f, 2.8f), math.PI / 2, 1.8f, 4.2f), out var n3, out _), "T-bone");
            Assert.AreEqual(-1f, n3.y, 1e-4f);
        }

        [Test]
        public void ImpulsesAreEqualAndOppositeClampedAndZeroWhenParting()
        {
            var n = new float2(0f, -1f);   // a is behind b (south), pushed back south
            var va = new float2(0f, 20f); var vb = new float2(0f, 5f);
            var ja = CarContact.Impulse(n, va, vb, 1200f, 1400f, out float closing);
            var jb = CarContact.Impulse(-n, vb, va, 1400f, 1200f, out float closingB);
            Assert.AreEqual(15f, closing, 1e-4f);
            Assert.AreEqual(closing, closingB, 1e-4f);
            Assert.AreEqual(-ja.y, jb.y, 1e-2f, "equal and opposite");
            float dva = math.length(ja) / 1200f, dvb = math.length(jb) / 1400f;
            // momentum is kept: m_a dv_a = m_b dv_b, and the pair parts at restitution × closing
            Assert.AreEqual(1200f * dva, 1400f * dvb, 1f);
            Assert.AreEqual(CarContact.Restitution * 15f, (5f + dvb) - (20f - dva), 1e-3f, "they part at restitution × closing");
            var hard = CarContact.Impulse(n, new float2(0f, 60f), new float2(0f, -60f), 1200f, 1200f, out _);
            Assert.LessOrEqual(math.length(hard) / 1200f, CarContact.MaxDeltaV + 1e-3f, "clamped");
            Assert.AreEqual(float2.zero, CarContact.Impulse(n, new float2(0f, -3f), vb, 1200f, 1200f, out float none));
            Assert.AreEqual(0f, none);
            Assert.Greater(CarContact.PushShare(900f, 1800f), CarContact.PushShare(1800f, 900f), "the lighter car moves more");
            Assert.AreEqual(1f, CarContact.PushShare(900f, 1800f) + CarContact.PushShare(1800f, 900f), 1e-5f);
        }

        [Test]
        public void ContactBookGivesOneImpactPerContact()
        {
            var book = new ContactBook();
            Assert.IsTrue(book.Touch("a", 10.0));
            Assert.IsFalse(book.Touch("a", 10.1), "still touching");
            Assert.IsFalse(book.Touch("a", 10.35), "a long push is one contact");
            Assert.IsTrue(book.Touch("b", 10.35), "per peer");
            Assert.IsTrue(book.Touch("a", 10.35 + CarContact.Cooldown + 0.01), "apart for the cooldown: a new hit");
        }

        static CarState Car(CarKind kind)
        {
            var s = CarState.Create(CarSpec.For(kind));
            s.VisualRotation = quaternion.identity;   // facing north (+z)
            return s;
        }

        [Test]
        public void CarHitsAccumulateDamageByLocationAndLearnerTakesOnlyThePush()
        {
            var s = Car(CarKind.Porsche);
            float m = CarContact.DamageMass(1200f, 1200f);
            CarController.CarHit(ref s, new float2(0f, -5f), new float3(0f, 0f, -1f), 12f, m, false);   // hit from the front
            float first = s.Damage.Total;
            Assert.Greater(first, 0f);
            Assert.Greater(s.Damage.Radiator, 0f, "front: the radiator");
            Assert.AreEqual(-5f, s.Vel.y, 1e-4f);
            CarController.CarHit(ref s, new float2(3f, 0f), new float3(1f, 0f, 0f), 12f, m, false);    // from the left side
            Assert.Greater(s.Damage.Total, first, "damage accumulates");
            Assert.Greater(s.Damage.SuspensionFL, 0f, "left side: the left suspension");
            float soft = Car(CarKind.Porsche).Damage.Total;
            var slow = Car(CarKind.Porsche);
            CarController.CarHit(ref slow, float2.zero, new float3(0f, 0f, -1f), 4f, m, false);
            Assert.Less(slow.Damage.Total, first, "a slower hit does less");
            var rear = Car(CarKind.Porsche);
            CarController.CarHit(ref rear, float2.zero, new float3(0f, 0f, 1f), 12f, m, false);
            Assert.AreEqual(0f, rear.Damage.Radiator, "a rear hit leaves the radiator");
            Assert.Greater(rear.Damage.Body, 0f);

            var learner = Car(CarKind.Porsche);
            CarController.CarHit(ref learner, new float2(0f, -5f), new float3(0f, 0f, -1f), 25f, m, true);
            Assert.AreEqual(soft, learner.Damage.Total, "learner mode: no damage");
            Assert.AreEqual(-5f, learner.Vel.y, 1e-4f, "learner mode: still pushed");
        }

        [Test]
        public void BumpRoundTripsAndRejectsBadInput()
        {
            var b = new Bump { To = "b", Nx = 0.6, Nz = -0.8, V = 13.37, J = 9000, M = 1200 };
            var d = Bump.Decode(b.Encode()).Value;
            Assert.AreEqual("b", d.To); Assert.AreEqual(0.6, d.Nx, 1e-3); Assert.AreEqual(-0.8, d.Nz, 1e-3);
            Assert.AreEqual(13.37, d.V, 1e-2); Assert.AreEqual(9000, d.J); Assert.AreEqual(1200, d.M);
            Dictionary<string, object> M(params (string k, object v)[] kv)
            {
                var m = b.Encode();
                foreach (var (k, v) in kv) m[k] = v;
                return m;
            }
            Assert.IsNull(Bump.Decode(M(("nx", double.NaN))));
            Assert.IsNull(Bump.Decode(M(("nx", 0.0), ("nz", 0.0))), "no normal");
            Assert.IsNull(Bump.Decode(M(("j", 1e9))), "huge impulse");
            Assert.IsNull(Bump.Decode(M(("j", -1.0))));
            Assert.IsNull(Bump.Decode(M(("v", 500.0))));
            Assert.IsNull(Bump.Decode(M(("m", 10.0))));
            Assert.IsNull(Bump.Decode(M(("m", "heavy"))));
            Assert.IsNull(Bump.Decode(M(("to", null))));
            Assert.IsNull(Bump.Decode(M(("to", new string('x', 200)))));
            Assert.IsNull(Bump.Decode(M(("t", "s"))));
            Assert.AreEqual(1.0, math.length(new double2(Bump.Decode(M(("nx", 1.2), ("nz", 0.0)))!.Value.Nx, 0)), 1e-9, "normalised");
        }

        [Test]
        public void TwoGuestsBumpThroughTheHostWhoRelaysOnlyToTheCarHit()
        {
            double now = 0;
            var hw = new Wire(); var aw = new Wire(); var bw = new Wire();
            var host = new Session("HOST", "porsche", hw, () => now) { IsHost = true };
            var a = new Session("A", "porsche", aw, () => now);
            var b = new Session("B", "volvo240", bw, () => now);
            a.SetHostConnection("nrr-ROOM"); b.SetHostConnection("nrr-ROOM");
            host.AcceptGuest("a", "A", "porsche"); host.AcceptGuest("b", "B", "volvo240"); host.AcceptGuest("c", "C", "buggy");
            void Pump()
            {
                foreach (var (id, m) in hw.Out.ToArray()) { if (id == "a") a.OnGuestData(m); else if (id == "b") b.OnGuestData(m); }
                hw.Out.Clear();
            }
            void FromGuest(Wire w, string id) { foreach (var (_, m) in w.Out.ToArray()) host.OnHostData(id, m); w.Out.Clear(); }
            Pump();   // hello / join: everyone knows everyone
            Assert.IsTrue(a.Peers.ContainsKey("b") && b.Peers.ContainsKey("a"));

            var gotB = new List<(string, Bump)>(); var gotHost = new List<(string, Bump)>(); int gotC = 0;
            b.BumpReceived += (f, x) => gotB.Add((f, x));
            host.BumpReceived += (f, x) => gotHost.Add((f, x));
            a.SendBump("b", new Bump { Nx = 1, Nz = 0, V = 10, J = 6000, M = 1200 });
            FromGuest(aw, "a");
            foreach (var (id, m) in hw.Out) if (id == "c" && m.Str("t") == Bump.MessageType) gotC++;
            Pump();
            Assert.AreEqual(1, gotB.Count);
            Assert.AreEqual("a", gotB[0].Item1, "from the guest that hit");
            Assert.AreEqual(6000, gotB[0].Item2.J);
            Assert.AreEqual(0, gotC, "relayed only to the car hit");
            Assert.AreEqual(0, gotHost.Count);

            // a second bump inside 0.2 s is dropped, one later passes
            now = 100; a.SendBump("b", new Bump { Nx = 1, Nz = 0, V = 10, J = 6000, M = 1200 }); FromGuest(aw, "a"); Pump();
            Assert.AreEqual(1, gotB.Count, "rate limited");
            now = 400; a.SendBump("b", new Bump { Nx = 1, Nz = 0, V = 10, J = 6000, M = 1200 }); FromGuest(aw, "a"); Pump();
            Assert.AreEqual(2, gotB.Count);

            // a guest hits the host's car; the host's car hits a guest's
            b.SendBump("host", new Bump { Nx = 0, Nz = 1, V = 5, J = 2000, M = 1400 }); FromGuest(bw, "b");
            Assert.AreEqual(1, gotHost.Count); Assert.AreEqual("b", gotHost[0].Item1);
            var gotA = new List<(string, Bump)>(); a.BumpReceived += (f, x) => gotA.Add((f, x));
            host.SendBump("a", new Bump { Nx = 0, Nz = -1, V = 5, J = 2000, M = 1200 }); Pump();
            Assert.AreEqual(1, gotA.Count); Assert.AreEqual("host", gotA[0].Item1);

            // garbage is ignored, and an unknown sender never reaches the game
            host.OnHostData("b", new Dictionary<string, object> { { "t", "bump" }, { "to", "host" }, { "j", "lots" } });
            host.OnHostData("zz", new Bump { To = "host", Nx = 1, Nz = 0, V = 5, J = 100, M = 1200 }.Encode());
            Assert.AreEqual(1, gotHost.Count);
        }
    }
}
