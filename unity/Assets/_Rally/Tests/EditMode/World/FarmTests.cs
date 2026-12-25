using System;
using System.Collections.Generic;
using NUnit.Framework;
using Rally.Actors;
using Rally.Core;
using Rally.Gameplay;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Tests.Edit.World
{
    /// <summary>Farm life (tasks/plan_20261225_farm_life.md): the year by place, the hours, where fields and pastures may lie, who stays inside.</summary>
    public class FarmTests
    {
        // ---- a made-up tile: a road west to east with a track off it, a farm yard, a house with a garden, a stream, a wood, OSM farmland in the north ----

        sealed class Map : IFarmMap
        {
            public Features Features { get; } = new Features();
            public RoadGraphData Roads { get; } = new RoadGraphData();
            public double TreeLine => 1100;
            public float Slope;
            public int Cover(double2 p, out bool trees) { trees = (p - O).x > 1700; return trees ? LandcoverSplat.Forest : LandcoverSplat.Open; }
            public float Height(double2 p) => 120f + (float)(p - O).x * Slope;
        }

        static readonly double2 O = new double2(272384, 6731776);   // Toten
        static Utm33 U(double e, double n) => new Utm33(O.x + e, O.y + n);

        static Building House(long id, double e, double n, double l, double w, string kind, string type)
        {
            var b = new Building { Id = id, Polygon = new List<Utm33> { U(e, n), U(e + l, n), U(e + l, n + w), U(e, n + w) } };
            b.Tags["building"] = kind; b.Tags[BuildingType.Tag] = type;
            return b;
        }

        static RoadWay Way(long id, string kind, params Utm33[] nodes) { var w = new RoadWay { Id = id, Nodes = new List<Utm33>(nodes) }; w.Tags["highway"] = kind; return w; }

        static Map Make(float slope = 0.02f)
        {
            var m = new Map { Slope = slope };
            m.Roads.Ways.Add(Way(1, "secondary", U(0, 1000), U(900, 1010), U(2048, 1000)));
            m.Roads.Ways.Add(Way(2, "track", U(700, 1008), U(720, 1400)));
            for (int k = 0; k < 5; k++)
            {
                double e = 200 + 300 * k;
                m.Features.Buildings.Add(House(100 + k, e, 1070, 35, 14, "barn", "241 A 0 0"));
                m.Features.Buildings.Add(House(200 + k, e + 60, 1080, 12, 9, "farm", "113 A 0 0"));
            }
            m.Features.Buildings.Add(House(300, 300, 700, 260, 180, "greenhouse", "243 A 0 0"));   // a field fits inside its walls
            m.Features.Waterways.Add(new Waterway { Kind = "stream", Width = 2, Points = new List<Utm33> { U(1000, 0), U(1050, 980) } });
            m.Features.Areas.Add(new Area { Id = 9, Kind = "farmland", Rings = new List<List<Utm33>> { new List<Utm33> { U(100, 1120), U(650, 1120), U(650, 1330), U(100, 1310) } } });
            m.Features.Areas.Add(new Area { Id = 10, Kind = "grass", Rings = new List<List<Utm33>> { new List<Utm33> { U(1200, 700), U(1400, 700), U(1400, 900), U(1200, 900) } } });
            return m;
        }

        static double Distance(Utm33 p, List<Utm33> line)
        {
            double best = 1e9; var q = new double2(p.E, p.N);
            for (int k = 0; k + 1 < line.Count; k++)
            {
                var a = new double2(line[k].E, line[k].N); var ab = new double2(line[k + 1].E, line[k + 1].N) - a;
                best = math.min(best, math.distance(q, a + ab * math.saturate(math.dot(q - a, ab) / math.lengthsq(ab))));
            }
            return best;
        }

        static IEnumerable<double2> Border(FarmField f) { for (int i = 0; i < FarmField.Rows; i++) { float v = f.VMin + i * f.VStep; for (float s = 0; s <= 1f; s += 0.125f) yield return f.At(math.lerp(f.Ends[i].x, f.Ends[i].y, s), v); } }
        static IEnumerable<double2> Border(Paddock p) { for (int k = 0; k < 4; k++) for (int s = 0; s < 12; s++) yield return math.lerp(p.Corners[k], p.Corners[(k + 1) & 3], s / 12.0); }

        [Test]
        public void FieldsAndPasturesKeepOffEverythingThatIsNotFarmland()
        {
            var m = Make(); var t = FarmPlanner.Plan(m, O);
            Assert.That(t.Fields.Count, Is.GreaterThan(6)); Assert.That(t.Paddocks.Count, Is.GreaterThan(0));
            var all = new List<(string what, double2 p)>();
            foreach (var f in t.Fields) foreach (var p in Border(f)) all.Add(("field", p));
            foreach (var d in t.Paddocks) foreach (var p in Border(d)) all.Add(("pasture", p));
            foreach (var (what, p) in all)
            {
                var u = new Utm33(p.x, p.y); var q = p - O;
                Assert.That(Distance(u, m.Roads.Ways[0].Nodes), Is.GreaterThan(5.5 + 1.5 + 4), $"{what} on the road at {q}");
                Assert.That(Distance(u, m.Roads.Ways[1].Nodes), Is.GreaterThan(4), $"{what} on the track at {q}");
                Assert.That(Distance(u, m.Features.Waterways[0].Points), Is.GreaterThan(4), $"{what} in the stream at {q}");
                Assert.That(q.x, Is.InRange(8, 1705), $"{what} in the wood or outside the tile");
                Assert.IsFalse(q.x > 1200 && q.x < 1400 && q.y > 700 && q.y < 900, $"{what} on the lawn at {q}");
                foreach (var b in m.Features.Buildings)
                {
                    var ring = new List<Utm33>(b.Polygon) { b.Polygon[0] };
                    if (b.Id == 300) Assert.IsFalse(q.x > 300 && q.x < 560 && q.y > 700 && q.y < 880, $"{what} in the greenhouse at {q}");
                    Assert.That(Distance(u, ring), Is.GreaterThan(b.Id >= 200 ? 13 : 0.5), $"{what} too near house {b.Id} at {q}");
                }
            }
        }

        [Test]
        public void AFieldNeverRunsFromMappedFarmlandIntoTheLandBeside()
        {
            var t = FarmPlanner.Plan(Make(), O); int inside = 0;
            foreach (var f in t.Fields)
            {
                int n = 0, k = 0;
                foreach (var p in Border(f)) { var q = p - O; k++; if (q.x > 100 && q.x < 650 && q.y > 1120 && q.y < 1330) n++; }
                Assert.IsTrue(n == 0 || n == k, "a field crosses the farmland's edge"); if (n > 0) inside++;
            }
            Assert.That(inside, Is.GreaterThan(0));
        }

        [Test]
        public void PasturesAndFieldsNeverOverlap()
        {
            var t = FarmPlanner.Plan(Make(), O);
            for (int i = 0; i < t.Fields.Count; i++)
                foreach (var p in Border(t.Fields[i]))
                {
                    foreach (var d in t.Paddocks) Assert.That(d.Inside(p), Is.LessThan(-2f));
                    for (int k = 0; k < t.Fields.Count; k++) if (k != i) Assert.That(t.Fields[k].Inside(p), Is.LessThan(0f));
                }
        }

        [Test]
        public void TheSameMapGivesTheSameFarms()
        {
            var a = FarmPlanner.Plan(Make(), O); var b = FarmPlanner.Plan(Make(), O);
            Assert.AreEqual(a.Fields.Count, b.Fields.Count); Assert.AreEqual(a.Paddocks.Count, b.Paddocks.Count);
            for (int i = 0; i < a.Fields.Count; i++) { Assert.AreEqual(a.Fields[i].Id, b.Fields[i].Id); Assert.AreEqual(a.Fields[i].Crop, b.Fields[i].Crop); Assert.AreEqual(a.Fields[i].Ends, b.Fields[i].Ends); }
            for (int i = 0; i < a.Paddocks.Count; i++) { Assert.AreEqual(a.Paddocks[i].Corners, b.Paddocks[i].Corners); Assert.AreEqual(a.Paddocks[i].Count, b.Paddocks[i].Count); }
        }

        [Test]
        public void NoFarmNoFields()
        {
            var m = Make(); m.Features.Buildings.RemoveAll(b => b.Id < 200);
            var t = FarmPlanner.Plan(m, O);
            Assert.AreEqual(0, t.Fields.Count); Assert.AreEqual(0, t.Paddocks.Count);
        }

        [Test]
        public void SteepLandIsNotPloughed()
        {
            Assert.AreEqual(0, FarmPlanner.Plan(Make(0.25f), O).Fields.Count);
            Assert.AreEqual(0, FarmPlanner.Plan(Make(0.35f), O).Paddocks.Count);
        }

        // ---- the machines' way ----------------------------------------------------------------------------------------

        [Test]
        public void AMachineStaysInItsField()
        {
            foreach (var job in new[] { FarmJob.Plough, FarmJob.Harrow, FarmJob.Combine, FarmJob.Mow, FarmJob.Bale })
            foreach (var f in FarmPlanner.Plan(Make(), O).Fields.GetRange(0, 7))
            {
                var path = new FieldPath(f, job); float2 last = path.At(0).Pos;
                for (double t = 0; t < path.Seconds; t += 1.0)
                {
                    var m = path.At(t);
                    // its nose and its sides
                    var fwd = new float2(math.cos(m.Heading), math.sin(m.Heading)); var side = new float2(-fwd.y, fwd.x);
                    foreach (var q in new[] { m.Pos, m.Pos + fwd * 3f + side * 1.3f, m.Pos + fwd * 3f - side * 1.3f }) Assert.That(f.Inside(f.At(q.x, q.y)), Is.GreaterThan(0f), $"{job} out of the field at {t} s of {path.Seconds}");
                    Assert.That(math.distance(m.Pos, last), Is.LessThan(path.Gang.Speed + FieldPath.TurnSpeed + 0.5f), $"{job} jumps at {t}");
                    last = m.Pos;
                }
            }
        }

        [Test]
        public void TheLoopComesRoundOnToTheNextRow()
        {
            var f = FarmPlanner.Plan(Make(), O).Fields[0]; var path = new FieldPath(f, FarmJob.Plough);
            for (double t = 0; t < path.Seconds - 1; t += 0.25)
            {
                var a = path.At(t); var b = path.At(t + 0.25);
                if (a.Pass != b.Pass || a.Turning == b.Turning) continue;
                Assert.That(math.abs(math.sin((a.Heading - b.Heading) * 0.5f)), Is.LessThan(0.15f), $"it snaps round at {t}");
            }
        }

        // ---- the year -------------------------------------------------------------------------------------------------

        [Test]
        public void SpringWorkFollowsTheSnow()
        {
            var jaeren = FarmRules.SpringStart(2026, 58.7, 20, true); var toten = FarmRules.SpringStart(2026, 60.67, 220, false); var hill = FarmRules.SpringStart(2026, 60.67, 500, false); var troms = FarmRules.SpringStart(2026, 69.0, 60, false);
            Assert.AreEqual(4, jaeren.Month); Assert.That(toten, Is.InRange(new DateTime(2026, 4, 15), new DateTime(2026, 5, 10)));
            Assert.That(hill, Is.GreaterThan(toten)); Assert.That(troms, Is.GreaterThan(toten));
            Assert.That(troms, Is.LessThan(new DateTime(2026, 6, 15)));
            foreach (var (lat, h, c) in new[] { (58.7, 20f, true), (60.67, 220f, false), (63.8, 60f, false), (69.0, 60f, false) })
                Assert.That(SnowCover.Ground(FarmRules.SpringStart(2026, lat, h, c), lat, h, c), Is.LessThan(0.13f), $"snow on the field at {lat}");
        }

        static FieldYear Year(long id, Crop crop, double lat = 60.67, float h = 220) => new FieldYear(id, crop, 2026, lat, h, false, _ => 4 * 3600.0);

        [Test]
        public void PloughedInSpringHarvestedInAutumn()
        {
            int plough = 0, combine = 0, bale = 0, august = 0;
            for (long id = 1; id < 400; id++)
                foreach (var w in Year(id, id % 2 == 0 ? Crop.Grain : Crop.Grass).Works)
                {
                    if (w.Job == FarmJob.Plough) { plough++; Assert.That(w.Day, Is.InRange(new DateTime(2026, 4, 5), new DateTime(2026, 6, 1))); }
                    if (w.Job == FarmJob.Combine) { combine++; if (w.Day.Month == 8) august++; Assert.AreEqual(0, id % 2); Assert.That(w.Day, Is.InRange(new DateTime(2026, 8, 16), new DateTime(2026, 10, 10))); }
                    if (w.Job == FarmJob.Bale && id % 2 == 0) Assert.That(w.Day, Is.InRange(new DateTime(2026, 8, 17), new DateTime(2026, 10, 15)));   // straw
                    if (w.Job == FarmJob.Bale && id % 2 == 1) { bale++; Assert.That(w.Day, Is.InRange(new DateTime(2026, 8, 25), new DateTime(2026, 10, 5))); }
                    Assert.That(w.Done, Is.GreaterThan(w.Day)); Assert.That(w.Done, Is.LessThan(w.Day.AddDays(6)));
                }
            Assert.That(plough, Is.GreaterThan(100)); Assert.That(combine, Is.GreaterThan(140)); Assert.That(bale, Is.GreaterThan(100));
            Assert.That(august, Is.LessThan(combine / 2), "most of the harvest is in September");
        }

        [Test]
        public void NobodyWorksAtNightNorOnMostSundays()
        {
            int sundays = 0, other = 0;
            for (long id = 1; id < 300; id++)
            {
                var y = Year(id, Crop.Grain);
                foreach (var w in y.Works)
                    for (var t = w.Day; t < w.Done.AddHours(1); t = t.AddMinutes(20))
                    {
                        y.Elapsed(w, t, out bool working);
                        if (!working) continue;
                        Assert.That(t.TimeOfDay.TotalHours, Is.InRange(7.4, 22.6));
                        if (t.DayOfWeek == DayOfWeek.Sunday) sundays++; else other++;
                    }
            }
            Assert.That(other, Is.GreaterThan(500)); Assert.That(sundays, Is.LessThan(other / 30));
            Assert.IsFalse(FarmRules.WorkDay(new DateTime(2026, 5, 17), 3));
        }

        [Test]
        public void TheWorkOnlyGoesForward()
        {
            var y = Year(8, Crop.Grain);
            for (long id = 8; id < 60; id += 2) if (Year(id, Crop.Grain).Works.Length == 4) { y = Year(id, Crop.Grain); break; }
            Assert.AreEqual(4, y.Works.Length);
            double last = 0; FarmJob job = FarmJob.None;
            for (var t = new DateTime(2026, 1, 1); t < new DateTime(2026, 12, 31); t = t.AddMinutes(17))
            {
                var s = y.At(t);
                if (s.Job != job) { job = s.Job; last = 0; }
                Assert.That(s.Elapsed, Is.GreaterThanOrEqualTo(last)); last = s.Elapsed;
            }
            Assert.AreEqual(FieldLook.Stubble, y.At(new DateTime(2026, 4, 1)).After);
            Assert.AreEqual(FieldLook.Ripe, y.At(y.Works[2].Day.AddDays(-1)).After);
            Assert.AreEqual(FieldLook.Straw, y.At(y.Works[2].Done.AddHours(3)).After);
            Assert.AreEqual(FieldLook.Straw, y.At(y.Works[3].Day.AddMinutes(1)).Before); Assert.AreEqual(FieldLook.Stubble, y.At(y.Works[3].Done.AddHours(1)).After); Assert.IsTrue(y.At(y.Works[3].Done.AddHours(1)).Bales);
            Assert.AreEqual(FieldLook.Tilth, y.At(y.Works[1].Done.AddDays(2)).After);
            Assert.AreEqual(FieldLook.Green, y.At(new DateTime(2026, 7, 10)).After);
        }

        [Test]
        public void GrainInTheEastGrassInTheWestAndTheNorth()
        {
            Assert.That(FarmRules.GrainShare(60.67, 10.8, 220), Is.GreaterThan(0.5f));    // Toten
            Assert.That(FarmRules.GrainShare(59.42, 11.35, 120), Is.GreaterThan(0.7f));   // Rakkestad
            Assert.That(FarmRules.GrainShare(63.79, 11.5, 40), Is.GreaterThan(0.5f));     // Verdal
            Assert.That(FarmRules.GrainShare(58.67, 5.65, 30), Is.InRange(0.05f, 0.25f)); // Jæren
            Assert.AreEqual(0f, FarmRules.GrainShare(60.63, 6.43, 60)); Assert.AreEqual(0f, FarmRules.GrainShare(69.05, 18.6, 60));   // Voss, Målselv
            Assert.AreEqual(0f, FarmRules.GrainShare(60.67, 10.8, 520), "no grain in the hills");
        }

        [Test]
        public void AMachineDrivesMostOfItsHoursAndNeverBack()
        {
            double last = 0; int moving = 0, n = 0;
            for (double t = 0; t < 5 * FarmRules.StretchS; t += 5) { double d = FarmRules.Driven(t, out bool m); Assert.That(d, Is.InRange(last, last + 5.001)); last = d; n++; if (m) moving++; }
            Assert.That(moving / (double)n, Is.EqualTo(FarmRules.DriveShare).Within(0.02));
            foreach (double d in new[] { 100.0, 350.0, 2000.0, 9999.0 }) Assert.That(FarmRules.Driven(FarmRules.WorkFor(d), out _), Is.EqualTo(d).Within(0.01));
        }

        [Test]
        public void TheCombineStopsForRain()
        {
            Assert.IsTrue(FarmRules.TooWet(FarmJob.Combine, 0.3f)); Assert.IsFalse(FarmRules.TooWet(FarmJob.Plough, 0.3f)); Assert.IsTrue(FarmRules.TooWet(FarmJob.Plough, 3f)); Assert.IsFalse(FarmRules.TooWet(FarmJob.Combine, 0f));
        }

        [Test]
        public void CattleAreOutInSummerHorsesAllYear()
        {
            Assert.AreEqual(0f, FarmRules.GrazingShare(false, new DateTime(2026, 4, 20), 60.67, 220, false)); Assert.AreEqual(1f, FarmRules.GrazingShare(false, new DateTime(2026, 6, 20), 60.67, 220, false));
            Assert.AreEqual(1f, FarmRules.GrazingShare(false, new DateTime(2026, 9, 10), 60.67, 220, false)); Assert.AreEqual(0f, FarmRules.GrazingShare(false, new DateTime(2026, 11, 5), 60.67, 220, false));
            Assert.AreEqual(1f, FarmRules.GrazingShare(false, new DateTime(2026, 10, 20), 58.7, 20, true)); Assert.AreEqual(0f, FarmRules.GrazingShare(false, new DateTime(2026, 5, 12), 69.0, 100, false));
            Assert.AreEqual(1f, FarmRules.GrazingShare(true, new DateTime(2026, 4, 20), 60.67, 220, false)); Assert.That(FarmRules.GrazingShare(true, new DateTime(2026, 1, 20), 60.67, 220, false), Is.InRange(0.2f, 0.7f));
        }

        // ---- what the drawing needs -----------------------------------------------------------------------------------

        [Test]
        public void TheGridsFitTheShaders()
        {
            var g = FarmLayer.GridMesh(); var c = FarmLayer.CropMesh(); var d = FarmLayer.DustMesh();
            Assert.AreEqual(48 * 33, g.vertexCount); Assert.That(c.vertexCount, Is.GreaterThan(g.vertexCount)); Assert.That(c.vertexCount, Is.LessThan(2200)); Assert.AreEqual(72, d.vertexCount);
            foreach (var m in new[] { g, c, d }) { Assert.IsFalse(m.isReadable, "no CPU copy"); UnityEngine.Object.DestroyImmediate(m); }
            foreach (var n in new[] { "Farm/Field", "Farm/Crop", "Farm/Dust" }) { var s = UnityEngine.Resources.Load<UnityEngine.Shader>(n); Assert.IsNotNull(s, n); Assert.IsFalse(UnityEditor.ShaderUtil.ShaderHasError(s), n); }
        }

        [Test]
        public void TheMachinesAreSmallAndOfTheRightSize()
        {
            int all = 0;
            foreach (FarmPart part in Enum.GetValues(typeof(FarmPart)))
            {
                var a = FarmMesh.Build(part); all += a.I.Count / 3;
                Assert.That(a.P.Count, Is.InRange(4, 4000), part.ToString()); Assert.AreEqual(a.P.Count, a.C.Count); Assert.AreEqual(a.P.Count, a.N.Count);
                foreach (var p in a.P) Assert.IsFalse(float.IsNaN(p.x + p.y + p.z), part.ToString());
            }
            Assert.That(all, Is.LessThan(8000));
            float lo = 9, hi = 0, len = 0; foreach (var p in FarmMesh.Build(FarmPart.TractorRed).P) { lo = math.min(lo, p.y); hi = math.max(hi, p.y); len = math.max(len, p.z); }
            Assert.That(hi, Is.InRange(2.6f, 3.2f)); Assert.That(lo, Is.GreaterThan(0.3f)); Assert.That(len, Is.InRange(3f, 4f));
        }

        [Test]
        public void FewerFieldsAndMachinesOnAPhone()
        {
            var (f, r, m) = FarmLayer.FieldLimits(false, 1f); var (pf, pr, pm) = FarmLayer.FieldLimits(true, 1f); var (sf, _, sm) = FarmLayer.FieldLimits(true, 0.75f);
            Assert.That(pf, Is.LessThan(f)); Assert.That(pr, Is.LessThan(r)); Assert.That(pm, Is.LessThan(m)); Assert.That(sf, Is.LessThanOrEqualTo(pf)); Assert.That(sm, Is.LessThan(pm));
        }

        [Test]
        public void BalesLieInTheFieldInTheOrderTheyAreMade()
        {
            foreach (var f in FarmPlanner.Plan(Make(), O).Fields)
            {
                var path = new FieldPath(f, FarmJob.Bale); var (at, t) = FarmLayer.LayBales(f, path);
                float worked = 0; for (int i = 0; i < path.Count; i++) worked += (path.WorkOf(i).y - path.WorkOf(i).x) * path.Gang.Width;
                Assert.That(at.Length, Is.EqualTo(worked / FarmLayer.BaleM2).Within(1.1));
                for (int i = 0; i < at.Length; i++)
                {
                    Assert.That(f.Inside(at[i]), Is.GreaterThan(3f)); if (i > 0) Assert.That(t[i], Is.GreaterThan(t[i - 1]));
                    var m = path.At(t[i]); Assert.That((float)math.distance(f.At(m.Pos.x, m.Pos.y), at[i]), Is.InRange(5f, 16f), "it drops behind the baler");
                }
            }
        }

        [Test]
        public void AFenceGoesRoundWithOneGate()
        {
            foreach (var p in FarmPlanner.Plan(Make(), O).Paddocks)
            {
                var bars = new List<SceneryMesh.Bar>(); var wires = new List<WireSpan>();
                FarmFence.Build(p, p.Corners[0], bars, wires);
                float round = 0; for (int k = 0; k < 4; k++) round += (float)math.distance(p.Corners[k], p.Corners[(k + 1) & 3]);
                int posts = 0; foreach (var b in bars) { if (math.all(b.A == b.B)) posts++; Assert.That(math.abs(p.Inside(p.Corners[0] + (double2)b.A)), Is.LessThan(0.1f), "a post off the line"); }
                Assert.That(posts, Is.InRange((int)(round / 4.6f), (int)(round / 3f) + 12)); Assert.That(bars.Count, Is.LessThan(420));
            }
        }

        // ---- the animals ----------------------------------------------------------------------------------------------

        [Test]
        public void NoAnimalLeavesItsPasture()
        {
            foreach (var d in FarmPlanner.Plan(Make(), O).Paddocks)
                foreach (bool horses in new[] { false, true })
                {
                    var h = new Herd(d.Id, d.Corners, horses, d.Count);
                    Assert.That(h.Looks.Length, Is.GreaterThan(0));
                    for (double t = 3e7; t < 3e7 + 4 * HerdMotion.Slot; t += 7.3)
                        for (int i = 0; i < h.Looks.Length; i++)
                        {
                            var p = h.At(i, t, out var pose);
                            Assert.That(d.Inside(p), Is.GreaterThan(1.2f), $"animal {i} at the fence at {t}");
                            Assert.That(math.length(pose.Velocity), Is.LessThan(1.6f));
                            for (int k = 0; k < i; k++) Assert.That(math.distance(p, h.At(k, t, out _)), Is.GreaterThan(0.9), $"{i} and {k} in one place at {t}");
                        }
                }
        }

        [Test]
        public void AnimalsMoveWithoutJumps()
        {
            var m = new HerdMotion(77, 9, new float2(80, 52), false); int lying = 0, grazing = 0, walking = 0, n = 0;
            for (int i = 0; i < m.Count; i++)
            {
                var last = m.At(i, 0);
                for (double t = 0.5; t < 10 * HerdMotion.Slot; t += 0.5)
                {
                    var p = m.At(i, t); n++;
                    Assert.That(math.distance(p.At, last.At), Is.LessThan(0.75f), $"animal {i} jumps at {t}"); last = p;
                    if (p.Lying > 0.5f) lying++; if (p.Grazing) grazing++; if (math.length(p.Velocity) > 0.05f) { walking++; Assert.That(p.Lying, Is.LessThan(0.01f), "walks lying down"); }
                }
            }
            Assert.That(lying, Is.InRange(n / 20, n / 2)); Assert.That(grazing, Is.GreaterThan(n / 4)); Assert.That(walking, Is.InRange(n / 50, n / 3));
        }

        [Test]
        public void FewerAnimalsOnAPhone()
        {
            var (pc, far) = LivestockLayer.Limits(false, 1f); var (phone, near) = LivestockLayer.Limits(true, 1f); var (slow, _) = LivestockLayer.Limits(true, 0.75f);
            Assert.That(phone, Is.LessThan(pc)); Assert.That(near, Is.LessThan(far)); Assert.That(slow, Is.LessThan(phone));
        }

        [Test]
        public void AGrazingMuzzleIsInTheGrass()
        {
            foreach (bool horse in new[] { false, true })
            {
            var rig = horse ? AnimalRig.Horse : AnimalRig.Cow; var g = new AnimalGait(rig, horse ? AnimalGait.HorseStyle : AnimalGait.CowStyle, 5); AnimalPose p = default;
            for (int i = 0; i < 300; i++) p = g.Step(0.03f, 0f, 0f, -1f, 0f, true);
            var muzzle = rig.HeadPoint(p, rig.Muzzle);
            Assert.That(muzzle.y, Is.InRange(-0.05f, 0.16f)); Assert.That(muzzle.z, Is.GreaterThan(rig.HipPivot[0].z + 0.25f), "the head is between its legs");
            }
        }

        [Test]
        public void TheDebugLink() { Assert.AreEqual("plough", GameController.FarmTest("?drive=60,10&farm=PLOUGH&w=clear")); Assert.AreEqual("", GameController.FarmTest("?drive=60,10")); }
    }
}
