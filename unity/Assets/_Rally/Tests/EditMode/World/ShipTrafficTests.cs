using System;
using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Tests.World
{
    /// <summary>
    /// Generated ships (World/Ships/ShipTraffic, tasks/plan_20261221_ships.md) on synthetic far heights: never on land and keeping
    /// room to it (open coast with an island, a bending fjord), the same sea for every viewer at the same moment, nothing until
    /// the heights are known, the per-device budget and the quality ladder's halving, the season / night / gale rules, the
    /// rise and sink at a track's ends, more small boats within 2 km of the shore, and the coastal express: its ports in order and
    /// one departure a day each way on an 11-day round trip.
    /// </summary>
    public class ShipTrafficTests
    {
        // Lofoten-ish UTM 33 origin so the skrei rule and the Oslo clock apply as in the game.
        static readonly Utm33 O = Proj.ToUtm(new LatLon(68.0, 13.5));

        /// <summary>A straight coast: land north of O.N + 6 km, sea south of it; an island 3 km across 10 km south.</summary>
        static float Coast(double e, double n)
        {
            if (n > O.N + 6000) return 20f;
            double de = e - O.E, dn = n - (O.N - 10000);
            return de * de + dn * dn < 1500.0 * 1500.0 ? 15f : 0f;
        }

        /// <summary>A fjord 1.6 km wide bending east and west as it runs north; land elsewhere.</summary>
        static double FjordAxis(double n) => O.E + 4000 * Math.Sin((n - O.N) / 9000.0);
        static float Fjord(double e, double n) => Math.Abs(e - FjordAxis(n)) < 800 ? 0f : 40f;

        static double T(int mo, int d, int h) => AirTraffic.Seconds(new DateTime(2027, mo, d, h, 0, 0, DateTimeKind.Utc));

        static int Run(ShipTraffic st, double t, Utm33 at, Vessel[] buf, int month = 7, float wind = 5f, int step = 0)
        {
            st.WithExpress = false;   // the coastal express sails the real route, not these synthetic heights
            return st.Near(t, at, month, wind, step, buf, 1000);
        }

        /// <summary>Distance (m) from a point to the nearest land of a height field, searched on rings out to <paramref name="max"/>.</summary>
        static float LandWithin(Func<double, double, float> h, Utm33 p, float max)
        {
            for (float r = 0; r <= max; r += 20f)
                for (int k = 0; k < 36; k++)
                {
                    double a = k * Math.PI / 18;
                    if (h(p.E + r * Math.Sin(a), p.N + r * Math.Cos(a)) >= ShipTraffic.SeaBelowM) return r;
                }
            return float.PositiveInfinity;
        }

        [Test]
        public void ShipsStayOnTheSeaWithRoomToLand()
        {
            var st = new ShipTraffic(Coast);
            var buf = new Vessel[64];
            int ships = 0, sjarker = 0;
            for (int i = 0; i < 48; i++)
            {
                double t = T(7, 1 + i / 12, 6 + i % 12);
                int c = Run(st, t, new Utm33(O.E, O.N), buf);
                for (int k = 0; k < c; k++)
                {
                    var v = buf[k];
                    bool small = v.Kind == ShipKind.Sjark || v.Kind == ShipKind.Leisure;
                    float need = small ? 60f : 100f;   // ships: 250 m lane clearance less the 100 m keep-right; sjarker: 100 m round the loop (16 sampled points)
                    Assert.That(LandWithin(Coast, v.Pos, need), Is.GreaterThan(need), $"{v.Kind} at {v.Pos} too close to land");
                    if (small) sjarker++; else ships++;
                }
            }
            Assert.That(ships, Is.GreaterThan(20), "freighters and trawlers off the coast");
            Assert.That(sjarker, Is.GreaterThan(5), "fishing boats near the coast by day");
        }

        [Test]
        public void ShipsFollowABendingFjord()
        {
            var st = new ShipTraffic(Fjord);
            var buf = new Vessel[64];
            int seen = 0;
            for (int i = 0; i < 96; i++)
            {
                double t = T(5, 1 + i / 24, i % 24);
                int c = Run(st, t, new Utm33(FjordAxis(O.N + 3000), O.N + 3000), buf);
                for (int k = 0; k < c; k++)
                {
                    var v = buf[k];
                    Assert.That(Fjord(v.Pos.E, v.Pos.N), Is.LessThan(ShipTraffic.SeaBelowM), $"{v.Kind} on land at {v.Pos}");
                    if (v.Kind == ShipKind.Sjark || v.Kind == ShipKind.Leisure) continue;   // small boats circle
                    seen++;
                    // the heading runs along the fjord (its axis turns at most ~24° from north; a walk zigzags a little)
                    Assert.That(Math.Abs(v.DirN), Is.GreaterThan(0.6f), $"heading ({v.DirE:0.00}, {v.DirN:0.00}) across the fjord");
                }
            }
            Assert.That(st.TrackCount, Is.GreaterThan(0), "the fjord got tracks");
            Assert.That(seen, Is.GreaterThan(0), "ships sail the fjord");
        }

        [Test]
        public void TheSameSeaForEveryViewer()
        {
            var a = new ShipTraffic(Coast); var b = new ShipTraffic(Coast);
            var ba = new Vessel[64]; var bb = new Vessel[64];
            int matched = 0;
            for (int i = 0; i < 24; i++)
            {
                double t = T(8, 3, i);
                int ca = Run(a, t, new Utm33(O.E, O.N), ba);
                int cb = Run(b, t, new Utm33(O.E + 4000, O.N - 3000), bb);
                for (int x = 0; x < ca; x++)
                    for (int y = 0; y < cb; y++)
                        if (ba[x].Cell == bb[y].Cell && ba[x].Seed == bb[y].Seed)
                        {
                            Assert.That(ba[x].Pos.E, Is.EqualTo(bb[y].Pos.E).Within(1e-6));
                            Assert.That(ba[x].Pos.N, Is.EqualTo(bb[y].Pos.N).Within(1e-6));
                            Assert.That(ba[x].Kind, Is.EqualTo(bb[y].Kind));
                            matched++;
                        }
            }
            Assert.That(matched, Is.GreaterThan(10), "both viewers see the shared vessels in the same places");
        }

        [Test]
        public void NothingUntilTheHeightsAreKnown()
        {
            bool known = false;
            var st = new ShipTraffic((e, n) => known ? Coast(e, n) : float.NaN);
            var buf = new Vessel[64];
            Assert.That(Run(st, T(7, 1, 10), O, buf), Is.EqualTo(0));
            Assert.That(st.TrackCount, Is.EqualTo(0), "no track cached from unknown heights");
            known = true;
            int c = 0;
            for (int h = 6; h < 18; h++) c += Run(st, T(7, 1, h), O, buf);
            Assert.That(c, Is.GreaterThan(0), "the ships come once the far tiles are in");
        }

        [Test]
        public void NoSjarkerOnALakeOrInAGale()
        {
            var lake = new ShipTraffic((e, n) => Math.Abs(e - O.E) < 3000 && Math.Abs(n - O.N) < 3000 ? 120f : 300f);   // a lake 120 m up: not the sea
            var buf = new Vessel[64];
            for (int h = 0; h < 24; h++) Assert.That(Run(lake, T(7, 2, h), O, buf), Is.EqualTo(0));
            var gale = new ShipTraffic(Coast);
            for (int h = 6; h < 18; h++)
            {
                int c = Run(gale, T(7, 2, h), O, buf, wind: 18f);
                for (int k = 0; k < c; k++) Assert.That(buf[k].Kind, Is.Not.EqualTo(ShipKind.Sjark), "no sjark out in a gale");
            }
        }

        [Test]
        public void SeasonNightAndWindRules()
        {
            Assert.That(ShipTraffic.SkreiSeason(2, 68.2, 14.0), Is.True, "Lofoten in February");
            Assert.That(ShipTraffic.SkreiSeason(7, 68.2, 14.0), Is.False, "Lofoten in July");
            Assert.That(ShipTraffic.SkreiSeason(2, 60.4, 5.3), Is.False, "Bergen");
            Assert.That(ShipTraffic.SjarkPerCell(true, true), Is.EqualTo(3f * ShipTraffic.SjarkPerCell(true, false)).Within(1e-5f));
            Assert.That(ShipTraffic.SjarkPerCell(false, false), Is.LessThan(ShipTraffic.SjarkPerCell(true, false)), "more near the coast");
            Assert.That(ShipTraffic.Rate(2), Is.LessThan(ShipTraffic.Rate(12)));
            Assert.That(ShipTraffic.WindShare(8f), Is.EqualTo(1f));
            Assert.That(ShipTraffic.WindShare(12f), Is.InRange(0.01f, 0.99f));
            Assert.That(ShipTraffic.WindShare(16f), Is.EqualTo(0f));
            Assert.That(ShipTraffic.LengthOf(ShipKind.Tanker, 1f), Is.GreaterThan(ShipTraffic.LengthOf(ShipKind.Trawler, 1f)));
        }

        [Test]
        public void BudgetScalesWithDeviceAndQuality()
        {
            Assert.That(ShipTraffic.Budget(true), Is.EqualTo(ShipTraffic.Budget(false) / 2), "NEAR (phones) has half");
            int vegOff = (int)QualityFeature.Vegetation + 1;
            Assert.That(ShipTraffic.Kept(10000f, 1u, 0), Is.True, "all kept at full quality");
            Assert.That(ShipTraffic.Kept(10000f, 1u, vegOff), Is.False, "odd far ships go once dense vegetation is off");
            Assert.That(ShipTraffic.Kept(10000f, 2u, vegOff), Is.True);
            Assert.That(ShipTraffic.Kept(1000f, 1u, vegOff), Is.True, "near ships stay");

            var st = new ShipTraffic(Coast);
            var buf = new Vessel[256];
            int full = 0, halved = 0;
            for (int h = 0; h < 24; h++)
            {
                full += Run(st, T(7, 5, h), O, buf, step: 0);
                halved += Run(st, T(7, 5, h), O, buf, step: vegOff);
            }
            Assert.That(halved, Is.LessThan(full * 0.8f), "the far half is dropped");
            var small = new Vessel[ShipTraffic.Budget(true)];
            Assert.That(Run(st, T(7, 5, 12), O, small), Is.LessThanOrEqualTo(small.Length), "never more than the budget");
        }

        [Test]
        public void ReviewPutsEveryKindOnOpenWater()
        {
            var st = new ShipTraffic(Coast);
            var buf = new Vessel[8];
            var at = new Utm33(O.E, O.N + 5500);   // 500 m off the shore
            int c = st.Review(T(7, 1, 12), at, buf);
            Assert.That(c, Is.EqualTo(4));
            var kinds = new HashSet<ShipKind>();
            for (int i = 0; i < c; i++)
            {
                kinds.Add(buf[i].Kind);
                Assert.That(Coast(buf[i].Pos.E, buf[i].Pos.N), Is.LessThan(ShipTraffic.SeaBelowM), $"{buf[i].Kind} on the sea");
                Assert.That(buf[i].DistM, Is.LessThan(4500f));
                var later = buf[i];
                Assert.That(st.Pose(ref later, T(7, 1, 12) + 60), Is.True, "it keeps sailing");
                Assert.That(later.Rise, Is.EqualTo(1f));
            }
            Assert.That(kinds.Count, Is.EqualTo(4), "one of every kind");
        }

        [Test]
        public void ShipsRiseAndSinkAtTheEndsOfTheirTrack()
        {
            var st = new ShipTraffic(Coast);
            var buf = new Vessel[64];
            Vessel? ship = null;
            for (int h = 6; h < 30 && ship == null; h++)
            {
                int c = Run(st, T(7, 9, h % 24) + (h / 24) * 86400, O, buf);
                for (int k = 0; k < c; k++) if (buf[k].Kind != ShipKind.Sjark && buf[k].Kind != ShipKind.Leisure) { ship = buf[k]; break; }
            }
            Assert.That(ship.HasValue, "a ship found");
            var v = ship.Value;
            Assert.That(st.Pose(ref v, v.Depart), Is.True);
            Assert.That(v.Rise, Is.EqualTo(0f).Within(1e-4f), "under the water at the start");
            st.Pose(ref v, v.Depart + 0.5 * ShipTraffic.RiseM / v.SpeedMs);
            Assert.That(v.Rise, Is.EqualTo(0.5f).Within(0.02f));
            st.Pose(ref v, v.Depart + 2 * ShipTraffic.RiseM / v.SpeedMs);
            Assert.That(v.Rise, Is.EqualTo(1f), "afloat after the first stretch");
        }

        [Test]
        public void SmallBoatsKeepNearTheShoreAndLeisureBoatsComeInSummer()
        {
            var st = new ShipTraffic(Coast);
            var buf = new Vessel[256];
            var at = new Utm33(O.E, O.N + 3000);   // 3 km off the coast road
            int Count(int mo, int h, ShipKind kind, out int inshore)
            {
                int c = Run(st, T(mo, 10, h), at, buf, month: mo), n = 0; inshore = 0;
                for (int k = 0; k < c; k++)
                {
                    if (buf[k].Kind != kind) continue;
                    n++;
                    if (LandWithin(Coast, buf[k].Pos, ShipTraffic.InshoreM + 500f) <= ShipTraffic.InshoreM + 500f) inshore++;
                }
                return n;
            }
            int sj = Count(7, 10, ShipKind.Sjark, out int sjIn), le = Count(7, 10, ShipKind.Leisure, out int leIn);
            Assert.That(sj, Is.GreaterThanOrEqualTo(5), "sjarker along the shore on a July midday");
            Assert.That(le, Is.GreaterThanOrEqualTo(4), "leisure boats on a July midday");
            Assert.That(sjIn, Is.GreaterThanOrEqualTo(sj * 0.6f), "most sjarker within ~2 km of the shore (the rest on the open sea)");
            Assert.That(leIn, Is.EqualTo(le), "leisure boats within ~2 km of the shore");
            Assert.That(Count(1, 10, ShipKind.Leisure, out _), Is.EqualTo(0), "no leisure boats in January");
            Assert.That(Count(7, 1, ShipKind.Leisure, out _), Is.EqualTo(0), "none at night");
            Assert.That(ShipTraffic.LeisurePerCell(false, 7), Is.EqualTo(0f), "not on the open sea");
        }

        [Test]
        public void CoastalExpressCallsAtTheRealPortsInOrder()
        {
            var names = CoastalExpress.PortNames;
            Assert.That(names.Length, Is.EqualTo(34));
            Assert.That(names[0], Is.EqualTo("Bergen"));
            Assert.That(names[names.Length - 1], Is.EqualTo("Kirkenes"));
            Assert.That(Array.IndexOf(names, "Trondheim"), Is.LessThan(Array.IndexOf(names, "Bodø")));
            Assert.That(Array.IndexOf(names, "Bodø"), Is.LessThan(Array.IndexOf(names, "Tromsø")));
            Assert.That(Array.IndexOf(names, "Tromsø"), Is.LessThan(Array.IndexOf(names, "Honningsvåg")));
            Assert.That(CoastalExpress.LengthMeters, Is.InRange(2.6e6, 3.6e6), "Bergen–Kirkenes by sea is some 2,900 km");
            for (int i = 1; i < names.Length; i++)
            {
                var a = CoastalExpress.Call(i - 1, false); var b = CoastalExpress.Call(i, false);
                Assert.That(b.arrive, Is.GreaterThan(a.depart), $"northbound: {names[i - 1]} before {names[i]}");
                var sa = CoastalExpress.Call(i, true); var sb = CoastalExpress.Call(i - 1, true);
                Assert.That(sb.arrive, Is.GreaterThan(sa.depart), $"southbound: {names[i]} before {names[i - 1]}");
            }
            Assert.That(CoastalExpress.Call(33, false).arrive, Is.EqualTo(CoastalExpress.KirkenesArriveH).Within(1e-6));
            Assert.That(CoastalExpress.Call(0, true).arrive, Is.EqualTo(CoastalExpress.BergenArriveH).Within(1e-6));
            // at a call the ship lies still at the port; between calls it sails at a coastal-express speed
            var tr = CoastalExpress.Call(21, false);   // Tromsø
            double tromso = CoastalExpress.Along((tr.arrive + tr.depart) / 2, out float still, out bool south);
            Assert.That(still, Is.EqualTo(0f)); Assert.That(south, Is.False);
            Assert.That(CoastalExpress.Along(tr.depart + 0.5, out float sp, out _), Is.GreaterThan(tromso));
            Assert.That(sp, Is.InRange(4f, 10f), "8–19 knots");
        }

        [Test]
        public void CoastalExpressLeavesOnceADayEachWayOnAnElevenDayRoundTrip()
        {
            Assert.That(CoastalExpress.Ships, Is.EqualTo(CoastalExpress.CycleDays), "one ship per day of the round trip");
            Assert.That(CoastalExpress.BergenArriveH, Is.LessThan(24.0 * CoastalExpress.CycleDays));
            foreach (int mo in new[] { 1, 7 })   // winter and summer time
            {
                double t0 = AirTraffic.Seconds(new DateTime(2027, mo, 10, 0, 0, 0, DateTimeKind.Utc));
                var north = new List<double>(); var south = new List<double>();
                var hours = new SortedSet<long>();
                for (int k = 0; k < CoastalExpress.Ships; k++) hours.Add((long)Math.Round(CoastalExpress.TripHours(t0, k) * 60));
                Assert.That(hours.Count, Is.EqualTo(11), "11 ships, a day apart");
                double end = CoastalExpress.LengthMeters;
                for (double t = t0; t < t0 + 2 * 86400; t += 60)
                    for (int k = 0; k < CoastalExpress.Ships; k++)
                    {
                        double a = CoastalExpress.Along(CoastalExpress.TripHours(t, k), out _, out bool s0);
                        double b = CoastalExpress.Along(CoastalExpress.TripHours(t + 60, k), out _, out bool s1);
                        if (a == 0 && b > 0 && !s1) north.Add(t + 60);   // left Bergen northbound
                        if (a == end && b < a && s1) south.Add(t + 60);   // left Kirkenes southbound
                    }
                Assert.That(north.Count, Is.EqualTo(2), $"month {mo}: one northbound departure a day");
                Assert.That(south.Count, Is.EqualTo(2), $"month {mo}: one southbound departure a day");
                Assert.That(north[1] - north[0], Is.EqualTo(86400).Within(61));
                var local = OsloTime.ToLocal(new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(north[0]));
                Assert.That(local.Hour * 60 + local.Minute, Is.EqualTo(CoastalExpress.BergenDepart).Within(1), "Bergen 20:30 local");
                local = OsloTime.ToLocal(new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(south[0]));
                Assert.That(local.Hour * 60 + local.Minute, Is.EqualTo(CoastalExpress.KirkenesDepart).Within(1), "Kirkenes 12:30 local");
            }
            // the express is in the search where it passes, and kept even when the budget is full of nearer boats
            var st = new ShipTraffic((e, n) => 0f);
            double tt = AirTraffic.Seconds(new DateTime(2027, 7, 10, 12, 0, 0, DateTimeKind.Utc));
            var v = new Vessel { Kind = ShipKind.Express, Cell = 3 };
            st.Pose(ref v, tt);
            var near = new Vessel[4];
            int c = st.Near(tt, new Utm33(v.Pos.E + 8000, v.Pos.N), 7, 5f, 0, near, 0);
            bool found = false;
            for (int i = 0; i < c; i++) found |= near[i].Kind == ShipKind.Express;
            Assert.That(found, Is.True, "the coastal express 8 km off is drawn");
        }
    }
}
