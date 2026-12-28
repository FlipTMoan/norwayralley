using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Tests.World
{
    /// <summary>Owner 2026-12-14: "pylons must not stand in the middle of roads" (tasks/plan_20261214_tunnels_audit.md §8, S2/S3).</summary>
    public class PowerPoleRoadTests
    {
        static List<CarveSegment> Segments(IEnumerable<RoadWay> ways, Utm33 origin)
        {
            var list = new List<CarveSegment>();
            foreach (var w in ways)
            {
                var spec = ProfileGrader.LaneSpecFor(w.Tags);
                if (spec == null) continue;
                for (int i = 0; i + 1 < w.Nodes.Count; i++)
                    list.Add(new CarveSegment
                    {
                        A = new float2((float)(w.Nodes[i].E - origin.E), (float)(w.Nodes[i].N - origin.N)),
                        B = new float2((float)(w.Nodes[i + 1].E - origin.E), (float)(w.Nodes[i + 1].N - origin.N)),
                        HalfWidth = RoadConstants.FlatHalf(spec.Value.Half),
                    });
            }
            return list;
        }

        static float Distance(float2 p, CarveSegment s)
        {
            var ab = s.B - s.A; float t = math.saturate(math.dot(p - s.A, ab) / math.max(1e-6f, math.lengthsq(ab)));
            return math.distance(p, s.A + t * ab);
        }

        /// <summary>Owner 2026-12-25, Hardangerfjorden: a line mapped with a tower on each shore, 1.4 km apart, had three made-up towers standing in the fjord.</summary>
        [Test]
        public void NoPoleInTheFjord_TheWiresHangFromShoreToShore_AndClearADeck()
        {
            var f = new Features(); var line = new PowerLine { Id = 1, Kind = "line" }; var o = new Utm33(0, 0);
            foreach (float x in new[] { 60f, 100f, 800f, 1500f, 1540f }) line.Points.Add(new Utm33(x, 1000));   // the middle one is a bend in the water
            f.PowerLines.Add(line); bool Water(float2 p) => p.x > 150 && p.x < 1450; var poles = new List<PowerPole>(); var wires = new List<WireSpan>();
            PowerLines.Build(f, o, 2048, poles, wires);
            Assert.Greater(poles.FindAll(p => Water(p.Pos)).Count, 2, "as it was");
            PowerLines.Build(f, o, 2048, poles, wires, null, Water, p => 20);
            Assert.AreEqual(4, poles.Count); Assert.IsEmpty(poles.FindAll(p => Water(p.Pos)));
            var across = wires.FindAll(w => math.distance(w.A, w.B) > 1000); Assert.AreEqual(3, across.Count, "one span over the fjord, three conductors");
            foreach (var w in across) Assert.Greater(20 + w.Ha - w.Sag, 10, "not in the water");
            // A bridge under the line: over a low deck the wires pass as they are, over one 28 m up they are drawn tight, at their own height they are left out.
            List<WireSpan> Over(float deck)
            {
                var roads = new List<CarveSegment> { new CarveSegment { A = new float2(800, 900), B = new float2(800, 1100), Ha = deck, Hb = deck, HalfWidth = 6, Flags = CarveSegment.DeckOnly } };
                PowerLines.Build(f, o, 2048, poles, wires, roads, Water, p => 20); return wires.FindAll(w => math.distance(w.A, w.B) > 1000);
            }
            Assert.AreEqual(across[0].Sag, Over(5)[0].Sag, 1e-3f); var tight = Over(28); Assert.AreEqual(3, tight.Count); Assert.Less(tight[0].Sag, across[0].Sag);
            Assert.GreaterOrEqual(20 + tight[0].Ha - tight[0].Sag, 28 + PowerLines.OverDeck - 0.01f); Assert.IsEmpty(Over(38)); Assert.AreEqual(1, PowerLines.SpansOverDecks); Assert.AreEqual(3, Over(80).Count, "far under a high deck");
        }

        [Test]
        public void HPoleOnPrimaryRoad_Rv2_SlidesOffTheRoad()
        {
            // 60.63300, 11.23379: minor line 208738118 has a mapped vertex on primary road 411757863; the H-pole stood in its lanes.
            var (data, raw) = TunnelRoundTests.Load("hpole");
            var f = new Features();
            foreach (var o in raw.Arr("power"))
            {
                var d = (Dictionary<string, object>)o;
                var line = new PowerLine { Id = d.Long("id"), Kind = d.Get("kind") as string };
                foreach (var p in d.Arr("nodes")) { var v = (List<object>)p; line.Points.Add(new Utm33((double)v[0], (double)v[1])); }
                f.PowerLines.Add(line);
            }
            var key = TileKey.At(TileKind.Coarse, Proj.ToUtm(new LatLon(60.63300, 11.23379)));
            var roads = Segments(data.Ways, key.Origin);
            var poles = new List<PowerPole>(); var wires = new List<WireSpan>();
            PowerLines.Build(f, key.Origin, (float)key.SizeM, poles, wires, roads);
            Assert.Greater(poles.Count, 5, "the lines keep their poles");
            foreach (var pole in poles)
            {
                float half = (pole.Tower ? SceneryRules.LineBeam : SceneryRules.MinorLegs) / 2;
                foreach (var s in roads)
                    for (int k = -1; k <= 1; k += 2)
                        Assert.GreaterOrEqual(Distance(pole.Pos + pole.Across * (k * half), s), s.HalfWidth, $"a pole foot at {pole.Pos} on a road's flat band");
            }
            // every wire starts and ends on a pole of the tile or outside it
            foreach (var w in wires) Assert.Greater(math.distance(w.RootA, w.RootB), 1f);
        }

        [Test]
        public void TwoLinesOnOneTower_SharedPole()
        {
            // Owner default 2026-12-14: one tower carries two lines; poles of different lines within PowerLines.SharedPole are one.
            var f = new Features();
            f.PowerLines.Add(new PowerLine { Id = 1, Kind = "line", Points = { new Utm33(1000, 1000), new Utm33(1300, 1000) } });
            f.PowerLines.Add(new PowerLine { Id = 2, Kind = "line", Points = { new Utm33(1001, 1001), new Utm33(1001, 1300) } });
            var poles = new List<PowerPole>(); var wires = new List<WireSpan>();
            PowerLines.Build(f, new Utm33(0, 0), 4000, poles, wires);
            Assert.AreEqual(3, poles.Count, "the shared corner once, and the two far ends");
        }

        [Test]
        public void LineAlongARoad_AllPolesOnIt_EndsAndDropsThem()
        {
            // The Tryvann preview hang (2026-12-14): a short line whose poles all stood on a road. The first went, the last was left
            // with no neighbour, its slide reach became float.MaxValue and the 1 m steps never ended (d + 1 == d from 16.7 km).
            var road = new CarveSegment { A = new float2(0, 500), B = new float2(1000, 500), HalfWidth = 6f };
            var index = new PowerLines.RoadIndex();
            index.Set(new List<CarveSegment> { road });
            var pts = new List<float2> { new float2(400, 500), new float2(430, 500) };
            var across = new List<float2> { new float2(0, 1), new float2(0, 1) };
            PowerLines.OffRoads(pts, across, false, index);
            Assert.AreEqual(0, pts.Count, "no free spot along the line: both poles left out");
            Assert.AreEqual(0, across.Count);
        }

        /// <summary>The roads near the lines alone give the same poles and wires as all of a tile's, and are few (the web heap grew by 6 MB asked for in one frame, 2026-12-28).</summary>
        [Test]
        public void OnlyTheRoadsNearTheLines_GiveTheSameLines()
        {
            var r = new Random(7); var o = new Utm33(0, 0); var f = new Features();
            foreach (var kind in new[] { "line", "minor_line", "minor_line" })
            {
                var line = new PowerLine { Id = f.PowerLines.Count + 1, Kind = kind }; var p = new float2(-300, r.NextFloat(200, 1800));
                for (int k = 0; k < 12; k++) { line.Points.Add(new Utm33(p.x, p.y)); p += new float2(r.NextFloat(120, 320), r.NextFloat(-180, 180)); }
                f.PowerLines.Add(line);
            }
            var all = new List<CarveSegment>();
            for (int k = 0; k < 20000; k++)
            {
                var a = r.NextFloat2(-100, 2148); float deck = r.NextFloat();
                all.Add(new CarveSegment { A = a, B = a + r.NextFloat2(-14, 14), Ha = 25, Hb = 25, HalfWidth = r.NextFloat(2, 9), Flags = deck < 0.005f ? CarveSegment.DeckOnly : 0u });
            }
            var near = new PowerLines.Near(f, o, 2048); var few = all.FindAll(s => near.Keeps(s)); Assert.Less(few.Count, all.Count / 2); Assert.Greater(few.Count, 1000);
            var poles = new List<PowerPole>(); var wires = new List<WireSpan>(); PowerLines.Build(f, o, 2048, poles, wires, all, null, q => 20); var p0 = poles.ToArray(); var w0 = wires.ToArray();
            PowerLines.Build(f, o, 2048, poles, wires, few, null, q => 20); Assert.Greater(p0.Length, 20); Assert.AreEqual(p0.Length, poles.Count); Assert.AreEqual(w0.Length, wires.Count);
            for (int k = 0; k < p0.Length; k++) Assert.AreEqual(p0[k].Pos, poles[k].Pos);
            for (int k = 0; k < w0.Length; k++) { Assert.AreEqual(w0[k].A, wires[k].A); Assert.AreEqual(w0[k].Sag, wires[k].Sag); }
        }
    }
}
