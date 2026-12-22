using System;
using NUnit.Framework;
using Rally.Core;

namespace Rally.Tests.Edit.Core
{
    /// <summary>
    /// Take-offs and landings at the big airports (Core/AirportTraffic, tasks/plan_20261221_airport_traffic.md): a landing
    /// touching down in the active runway's touchdown zone after a 3° approach, a take-off rolling, lifting off and climbing,
    /// the runway into the wind (Gardermoen: land right, take off left), the generated timetable joining the en-route flights
    /// at the 60 km edge with a plausible number of movements at every airport, and no generated flight drawn inside that
    /// edge where the airport's movements are drawn.
    /// </summary>
    public class AirportTrafficTests
    {
        static double T(int y, int mo, int d, int h, int mi = 0, int s = 0) => AirTraffic.Seconds(new DateTime(y, mo, d, h, mi, s, DateTimeKind.Utc));
        static int Osl => Ap("OSL");
        static int Ap(string iata) { for (int i = 0; i < AirportTraffic.AirportCount; i++) if (AirportTraffic.Iata(i) == iata) return i; return -1; }

        [Test]
        public void Runways_FirstDesignatorThreshold_IsWhereThatDirectionStarts()
        {
            for (int rw = 0; rw < AirportTraffic.RunwayCount; rw++)
            {
                AirportTraffic.RunwayEnds(rw, out var a, out var b);
                double len = Math.Sqrt((b.E - a.E) * (b.E - a.E) + (b.N - a.N) * (b.N - a.N));
                Assert.That(len, Is.InRange(1800, 3700), $"runway {rw} length");
            }
            int trd = Ap("TRD");
            AirportTraffic.RunwayEnds(AirportTraffic.RunwayFor(trd, MoveKind.Arrival, 0), out var t09, out var t27);
            Assert.That(t09.E, Is.LessThan(t27.E), "runway 09 starts at the west end");
            AirportTraffic.RunwayEnds(AirportTraffic.RunwayFor(Osl, MoveKind.Departure, 0), out var o01, out var o19);
            Assert.That(o01.N, Is.LessThan(o19.N), "runway 01L starts at the south end");
        }

        [Test]
        public void Gardermoen_LandsRight_TakesOffLeft_IntoTheWind()
        {
            double day = T(2026, 12, 21, 12), night = T(2026, 12, 21, 23);
            int south = AirportTraffic.Flow(Osl, MoveKind.Arrival, 190f, 8f, day);   // wind from the south: fly 19
            int north = AirportTraffic.Flow(Osl, MoveKind.Arrival, 10f, 8f, day);
            Assert.That(south, Is.EqualTo(1)); Assert.That(north, Is.EqualTo(0));
            Assert.That(AirportTraffic.Designator(AirportTraffic.RunwayFor(Osl, MoveKind.Arrival, 1), 1), Is.EqualTo("19R"));
            Assert.That(AirportTraffic.Designator(AirportTraffic.RunwayFor(Osl, MoveKind.Departure, 1), 1), Is.EqualTo("19L"));
            Assert.That(AirportTraffic.Designator(AirportTraffic.RunwayFor(Osl, MoveKind.Arrival, 0), 0), Is.EqualTo("01R"));
            Assert.That(AirportTraffic.Designator(AirportTraffic.RunwayFor(Osl, MoveKind.Departure, 0), 0), Is.EqualTo("01L"));
            Assert.That(AirportTraffic.Flow(Osl, MoveKind.Arrival, 100f, 1f, night), Is.EqualTo(1), "quiet hours, calm: land 19R");
            Assert.That(AirportTraffic.Flow(Osl, MoveKind.Departure, 100f, 1f, night), Is.EqualTo(0), "quiet hours, calm: take off 01L");
            int bgo = Ap("BGO");
            Assert.That(AirportTraffic.Flow(bgo, MoveKind.Arrival, 0f, 6f, day), Is.EqualTo(1), "Bergen, north wind: 35");
            Assert.That(AirportTraffic.Flow(bgo, MoveKind.Arrival, float.NaN, float.NaN, day), Is.EqualTo(0), "no wind known: the preference (17)");
        }

        [Test]
        public void Landing_TouchesDown_AfterA3DegreeApproach()
        {
            var m = new Movement { Airport = (byte)Osl, Kind = MoveKind.Arrival, T = T(2026, 12, 21, 12), BearingDeg = 270f, Scale = 1f };
            const int flow = 1;   // 19R
            double td = AirportTraffic.RunwayTime(m, flow);
            float field = AirportTraffic.FieldElevM(Osl);
            AirportTraffic.RunwayEnds(AirportTraffic.RunwayFor(Osl, MoveKind.Arrival, flow), out var r01, out var r19);   // 19R's threshold is the north end
            Assert.That(AirportTraffic.Pose(m, flow, td, out var p, out float alt, out _, out float dn, out _, out bool ground), Is.True);
            Assert.That(ground, Is.True, "on the runway at the touchdown time");
            double fromThr = Math.Sqrt((p.E - r19.E) * (p.E - r19.E) + (p.N - r19.N) * (p.N - r19.N));
            Assert.That(fromThr, Is.EqualTo(AirportTraffic.TouchdownM).Within(5), "in the touchdown zone");
            Assert.That(dn, Is.LessThan(-0.9f), "flying south on 19R");
            Assert.That(alt, Is.EqualTo(field).Within(1f));
            float last = float.MaxValue;
            for (int s = 240; s >= 10; s -= 10)
            {
                Assert.That(AirportTraffic.Pose(m, flow, td - s, out var q, out float a, out _, out _, out float pitch, out bool g), Is.True, $"on final {s} s before");
                Assert.That(g, Is.False);
                double d = Math.Sqrt((q.E - p.E) * (q.E - p.E) + (q.N - p.N) * (q.N - p.N));
                Assert.That(a - field, Is.EqualTo(d * AirportTraffic.GlideTan).Within(2f), "on the 3° glide");
                Assert.That(a, Is.LessThan(last)); last = a;
                Assert.That(pitch, Is.InRange(0f, 4f), "nose a little up on the approach");
            }
            AirportTraffic.Span(m, flow, out double start, out double end);
            Assert.That(start, Is.EqualTo(m.T).Within(0.01), "the path starts at the edge time");
            Assert.That(td - start, Is.InRange(400, 900), "the approach takes ~7–15 min from 60 km out");
            Assert.That(end - td, Is.InRange(30, 90), "the roll");
            Assert.That(AirportTraffic.Pose(m, flow, start - 1, out _, out _, out _, out _, out _, out _), Is.False);
            Assert.That(AirportTraffic.Pose(m, flow, end + 1, out _, out _, out _, out _, out _, out _), Is.False);
            Assert.That(AirportTraffic.Pose(m, flow, start + 1, out var entry, out float entryAlt, out _, out _, out _, out _), Is.True);
            var arp = AirportTraffic.Reference(Osl);
            Assert.That(entry.E - arp.E, Is.LessThan(-55000), "entering from the west (the bearing)");
            Assert.That(entryAlt, Is.EqualTo(AirportTraffic.EdgeAltM).Within(30f));
        }

        [Test]
        public void TakeOff_Rolls_LiftsOff_AndClimbs()
        {
            var m = new Movement { Airport = (byte)Osl, Kind = MoveKind.Departure, T = T(2026, 12, 21, 12, 16), BearingDeg = 180f, Scale = 1f };
            const int flow = 0;   // 01L
            double lift = AirportTraffic.RunwayTime(m, flow);
            float field = AirportTraffic.FieldElevM(Osl);
            AirportTraffic.RunwayEnds(AirportTraffic.RunwayFor(Osl, MoveKind.Departure, flow), out var thr, out _);
            Assert.That(AirportTraffic.Pose(m, flow, lift - 75, out var held, out _, out _, out float hdn, out _, out bool g0), Is.True);
            Assert.That(g0, Is.True); Assert.That(hdn, Is.GreaterThan(0.9f), "lined up facing north");
            Assert.That(Math.Abs(held.E - thr.E) + Math.Abs(held.N - thr.N), Is.LessThan(1), "lined up on the threshold");
            Assert.That(AirportTraffic.Pose(m, flow, lift - 0.01, out _, out _, out _, out _, out _, out bool g1), Is.True);
            Assert.That(g1, Is.True, "still rolling just before lift-off");
            Assert.That(AirportTraffic.Pose(m, flow, lift + 60, out _, out float a60, out _, out _, out float pitch, out bool g2), Is.True);
            Assert.That(g2, Is.False);
            Assert.That(a60 - field, Is.InRange(300f, 800f), "climbing 8 % at ~90 m/s");
            Assert.That(pitch, Is.InRange(7f, 12f));
            AirportTraffic.Span(m, flow, out double start, out double end);
            Assert.That(end, Is.EqualTo(m.T).Within(0.01), "the path ends at the edge time");
            Assert.That(AirportTraffic.Pose(m, flow, end - 1, out var exit, out float exitAlt, out _, out _, out _, out _), Is.True);
            var arp = AirportTraffic.Reference(Osl);
            Assert.That(arp.N - exit.N, Is.GreaterThan(55000), "leaving to the south (the bearing) after turning");
            Assert.That(exitAlt, Is.EqualTo(AirportTraffic.EdgeAltM).Within(30f));
        }

        [Test]
        public void Generated_Movements_JoinTheEnRouteFlights_AndAreNotDrawnTwice()
        {
            var buf = new Movement[96];
            var flights = new Flight[AirTraffic.MaxDrawn];
            var arp = AirportTraffic.Reference(Osl);
            int place = AirportTraffic.Place(Osl), total = 0, hours = 0;
            for (int day = 1; day <= 5; day++)
                for (int h = 7; h < 19; h++, hours++)
                {
                    double t = T(2026, 6, day, h);
                    int n = AirTraffic.EdgeMovements(place, t, buf, 0);
                    for (int i = 0; i < n; i++)
                    {
                        var m = buf[i];
                        Assert.That(Math.Abs(m.T - t), Is.LessThanOrEqualTo(1200));
                        // The movement's far end is the edge point at the edge time, at the generated climb line's height there.
                        double atEdge = m.Kind == MoveKind.Arrival ? m.T + 0.5 : m.T - 0.5;
                        Assert.That(AirportTraffic.Pose(m, 1, atEdge, out var p, out float alt, out _, out _, out _, out _), Is.True);
                        double d = Math.Sqrt((p.E - arp.E) * (p.E - arp.E) + (p.N - arp.N) * (p.N - arp.N));
                        Assert.That(d, Is.EqualTo(AirportTraffic.EdgeM).Within(250));
                        Assert.That(alt, Is.EqualTo(AirportTraffic.EdgeAltM).Within(30f));
                        if (Math.Abs(m.T - t) < 1800) total++;
                    }
                    // Masked: no generated flight inside the edge of Gardermoen on a route that ends there.
                    for (int s = 0; s < 3600; s += 300)
                    {
                        int c = AirTraffic.Airborne(t + s, arp, 70000f, flights, 1u << place);
                        for (int i = 0; i < c; i++)
                        {
                            AirTraffic.Pose(flights[i], t + s, out var q, out _, out _, out _);
                            double dq = Math.Sqrt((q.E - arp.E) * (q.E - arp.E) + (q.N - arp.N) * (q.N - arp.N));
                            Assert.That(dq >= AirportTraffic.EdgeM - 1 || !EndsAtOsl(flights[i]), Is.True, "a generated flight to or from OSL drawn inside the edge");
                        }
                    }
                }
            float perHour = total / (float)hours / (2400f / 3600f);
            Assert.That(perHour, Is.InRange(15f, 45f), $"a busy but plausible hour at Gardermoen ({perHour:0.0})");
        }

        [TestCase("KRS", 1f, 4f)]
        [TestCase("AES", 1.3f, 5f)]
        [TestCase("BGO", 4f, 15f)]
        public void Generated_Movements_AtEveryAirport_AreSizedToItsTraffic(string iata, float min, float max)
        {
            var buf = new Movement[96];
            int ap = Ap(iata), total = 0, hours = 0;
            for (int day = 1; day <= 10; day++)
                for (int h = 7; h < 19; h++, hours++)
                {
                    double t = T(2026, 6, day, h);
                    int n = AirTraffic.EdgeMovements(AirportTraffic.Place(ap), t, buf, 0);
                    for (int i = 0; i < n; i++)
                    {
                        Assert.That(buf[i].Airport, Is.EqualTo(ap));
                        if (Math.Abs(buf[i].T - t) < 1800) total++;
                    }
                }
            float perHour = total / (float)hours;
            Assert.That(perHour, Is.InRange(min, max), $"{iata}: {perHour:0.0} movements an hour by day");
        }

        static bool EndsAtOsl(Flight f)
        {
            // Generated routes 0..10, 11..17 start at Oslo (place 0) by the route table: test by position instead — a flight
            // to or from OSL passes within 1 km of its reference point at the start or end of its route.
            AirTraffic.Pose(f, f.Depart, out var a, out _, out _, out _);
            AirTraffic.Pose(f, f.Depart + 1e7, out var b, out _, out _, out _);
            var arp = AirportTraffic.Reference(Osl);
            return Near(a, arp) || Near(b, arp);
            static bool Near(Utm33 p, Utm33 q) => Math.Abs(p.E - q.E) + Math.Abs(p.N - q.N) < 1000;
        }

        [Test]
        public void Active_IsNearestFirst_AndCappedByQuality()
        {
            double t = T(2026, 12, 21, 12, 10);
            var src = new[]
            {
                // Edge times: an arrival starts there, a departure ends there.
                new Movement { Airport = (byte)Osl, Kind = MoveKind.Arrival, T = t - 300, BearingDeg = 90f, Scale = 1f },
                new Movement { Airport = (byte)Osl, Kind = MoveKind.Arrival, T = t - 100, BearingDeg = 90f, Scale = 1f },
                new Movement { Airport = (byte)Osl, Kind = MoveKind.Departure, T = t + 120, BearingDeg = 200f, Scale = 1f },
                new Movement { Airport = (byte)Osl, Kind = MoveKind.Departure, T = t - 3600, BearingDeg = 200f, Scale = 1f },
            };
            var into = new Movement[3];
            int n = AirportTraffic.Active(Osl, src, src.Length, t, AirportTraffic.Reference(Osl), 1, 1, into, 3);
            Assert.That(n, Is.EqualTo(3), "the one an hour old is gone");
            Assert.That(into[0].DistM, Is.LessThanOrEqualTo(into[1].DistM)); Assert.That(into[1].DistM, Is.LessThanOrEqualTo(into[2].DistM));
            Assert.That(AirportTraffic.Active(Osl, src, src.Length, t, AirportTraffic.Reference(Osl), 1, 1, into, AirportTraffic.MaxNear(QualityLadder.Steps)), Is.EqualTo(1));
            Assert.That(AirportTraffic.MaxNear(0), Is.EqualTo(3));
        }
    }
}
