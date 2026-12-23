using System;
using System.Collections.Generic;
using Rally.Geo;
using Rally.Net;
using Rally.Tests.Edit.Opponents;
using Unity.Mathematics;
using Random = System.Random;

namespace Rally.Tests.Net
{
    /// <summary>
    /// A bad internet line in a box (seeded, no network): every message goes through JSON text as in the browser and arrives
    /// <see cref="DelayMs"/> ± <see cref="JitterMs"/> later. On the state channel (unreliable, unordered) a share is lost, sent twice or
    /// held back <see cref="HeldMs"/> so that later ones overtake it; the ctl channel (reliable, ordered) is late instead of lossy.
    /// </summary>
    public sealed class LagWire
    {
        public double DelayMs, JitterMs, Loss, Duplicates, Reordered;
        public const double HeldMs = 120, ResendMs = 200;
        public int Sent, Lost;

        readonly Random random;
        readonly SortedDictionary<(double at, long order), (Dictionary<string, object> msg, Action<Dictionary<string, object>> to)> onTheWay
            = new SortedDictionary<(double, long), (Dictionary<string, object>, Action<Dictionary<string, object>>)>();
        readonly Dictionary<string, double> lastCtl = new Dictionary<string, double>();
        long order;

        public LagWire(int seed) { random = new Random(seed); }

        public void Send(double nowMs, string line, Dictionary<string, object> msg, bool reliable, Action<Dictionary<string, object>> to)
        {
            string json = Json.Stringify(msg);
            Sent++;
            double Late() => nowMs + Math.Max(0, DelayMs + (random.NextDouble() * 2 - 1) * JitterMs);
            void Put(double at) => onTheWay.Add((at, order++), (Json.ParseObject(json), to));
            if (reliable)
            {
                double at = Late() + (random.NextDouble() < Loss ? ResendMs : 0);
                if (lastCtl.TryGetValue(line, out var last)) at = Math.Max(at, last);
                lastCtl[line] = at;
                Put(at);
                return;
            }
            if (random.NextDouble() < Loss) { Lost++; return; }
            Put(Late() + (random.NextDouble() < Reordered ? HeldMs : 0));
            if (random.NextDouble() < Duplicates) Put(Late());
        }

        /// <summary>Deliver everything due by <paramref name="nowMs"/>, in order of arrival.</summary>
        public void Run(double nowMs)
        {
            while (onTheWay.Count > 0)
            {
                (double at, long order) key = default;
                (Dictionary<string, object> msg, Action<Dictionary<string, object>> to) item = default;
                foreach (var kv in onTheWay) { key = kv.Key; item = kv.Value; break; }
                if (key.at > nowMs) return;
                onTheWay.Remove(key);
                item.to(item.msg);
            }
        }
    }

    /// <summary>A host and its guests as real <see cref="Session"/>s over a <see cref="LagWire"/>, each with its own clock (ms ahead of the simulation's).</summary>
    public sealed class LagRoom
    {
        public const string HostWireId = "nrr-ROOM";
        public double NowMs;
        public readonly LagWire Wire;
        public readonly Session Host;
        public readonly double HostClock;
        public readonly Dictionary<string, (Session session, double clock)> Guests = new Dictionary<string, (Session, double)>();

        sealed class Transport : IPeerTransport
        {
            public Func<string, Dictionary<string, object>, string, bool> OnSend;
            public bool Send(string id, Dictionary<string, object> msg, string label) => OnSend(id, msg, label);
            public bool IsOpen(string id, string label) => true;
            public void Disconnect(string id) { }
            public void Close() { }
        }

        public LagRoom(LagWire wire, double hostClock = 0)
        {
            Wire = wire;
            HostClock = hostClock;
            Host = new Session("HOST", "porsche", new Transport { OnSend = ToGuest }, () => NowMs + HostClock) { IsHost = true };
        }

        bool ToGuest(string id, Dictionary<string, object> msg, string label)
        {
            if (Guests.TryGetValue(id, out var g)) Wire.Send(NowMs, "host>" + id + label, msg, label == PeerBridge.Ctl, m => g.session.OnGuestData(m));
            return true;
        }

        public Session AddGuest(string id, string name, double clock)
        {
            var guest = new Session(name, "volvo240", new Transport
            {
                OnSend = (_, msg, label) => { Wire.Send(NowMs, id + ">host" + label, msg, label == PeerBridge.Ctl, m => Host.OnHostData(id, m)); return true; },
            }, () => NowMs + clock);
            Guests[id] = (guest, clock);
            Host.AcceptGuest(id, name, "volvo240", ctl: true);
            Host.OpenCtl(id);
            guest.SetHostConnection(HostWireId, ctl: true);
            return guest;
        }

        /// <summary>To the time <paramref name="ms"/>: arrivals, heartbeats.</summary>
        public void Step(double ms)
        {
            NowMs = ms;
            Wire.Run(ms);
            Host.Tick(ms + HostClock);
            foreach (var g in Guests.Values) g.session.Tick(ms + g.clock);
        }
    }

    /// <summary>
    /// A realistic drive at 60 frames a second: the game's own car physics (<c>CarSim</c>) with the AI racer at the wheel on a real stage
    /// line of <c>race_routes.txt</c> (accelerating, braking, bends, slides, hills), as the state packets the game would send.
    /// </summary>
    public sealed class RecordedDrive
    {
        public const double FrameMs = 1000.0 / 60.0;
        public readonly List<StatePacket> Frames = new List<StatePacket>();
        public OpponentRoads.Road Road;
        public double MeanKmh, MaxKmh;

        static readonly Dictionary<string, RecordedDrive> made = new Dictionary<string, RecordedDrive>();

        public static RecordedDrive Of(string road, float skill = 0.9f)
        {
            if (made.TryGetValue(road, out var d)) return d;
            d = new RecordedDrive { Road = OpponentRoads.Real(road) };
            double sum = 0;
            OpponentRoads.Drive(d.Road, skill: skill, maxSeconds: 180f, each: car =>
            {
                var s = car.State;
                d.Frames.Add(new StatePacket   // GameController.Packet: x east, y up, z south, yaw 0 = south
                {
                    X = s.VisualPos.x, Y = s.VisualPos.y, Z = -s.VisualPos.z, Yaw = math.PI - s.Yaw, Pitch = s.Pitch, Roll = s.Roll, Speed = s.Speed,
                    Vx = s.Vel.x, Vz = -s.Vel.y, YawRate = -s.YawVel,
                    Kind = "volvo240", Name = "A",
                });
                sum += s.Speed * 3.6;
                d.MaxKmh = Math.Max(d.MaxKmh, s.Speed * 3.6);
            });
            d.MeanKmh = sum / d.Frames.Count;
            return made[road] = d;
        }

        /// <summary>The true place at <paramref name="ms"/> into the drive (between two frames: on the line between them).</summary>
        public double3 At(double ms)
        {
            double f = Math.Max(0, Math.Min(Frames.Count - 1.001, ms / FrameMs));
            int i = (int)f; double u = f - i;
            var a = Frames[i]; var b = Frames[i + 1];
            return new double3(a.X + (b.X - a.X) * u, a.Y + (b.Y - a.Y) * u, a.Z + (b.Z - a.Z) * u);
        }
    }
}
