using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.Tests.Geo;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Tests.World
{
    /// <summary>
    /// A bridge that runs straight into tunnel mouths in cliffs (owner 2026-12-18: "Tunnel has opening high above bridge" at 60.48329,
    /// 6.82438, the same at the Bu end, and "the bridge seems to be placed too low"). Hardangerbrua (Rv 13, OSM 71221277 + 718438249,
    /// 1.3 km over Eidfjorden) meets Vallaviktunnelen (244905661) in the north over a 13 m way (1167323627) and Butunnelen (718438262)
    /// in the south over a 15 m way (734949157). Before the fix the deck took the 20 m DTM at its end nodes (31.8 m and 57.7 m: the
    /// cliff averaged with the fjord), the tubes their portal nodes' DTM (50.3 m and 69.4 m), and the two met on the short ways, which
    /// climbed 18.5 m and 11.7 m: the portals stood over the deck at both ends and the deck fell 26 m across the fjord. NVDB 69 surveyed
    /// the portals at 52.05 m and 50.6 m. Rule (RoadNetwork.StructureJoins, Tunnels.NvdbPortalHeights): where structures meet, directly
    /// or over a short connector, one height holds at the joint; a portal takes NVDB's height where NVDB has one; the deck ends there.
    /// Fixture (Fixtures/StructJoins, from the local data bundle of 2026-12-12, nothing downloaded): the bundle's road ways within 2 km
    /// of the span, its NVDB 69 portal lines (middle and mean height) and terrain cells 6_821 / 6_822; built as in the game.
    /// </summary>
    public class StructureJoinTests
    {
        static string Dir => Path.Combine(Application.dataPath, "_Rally/Tests/EditMode/World/Fixtures/StructJoins");
        /// <summary>The chain from Butunnelen to Vallaviktunnelen, south to north.</summary>
        static readonly long[] Chain = { 718438262, 734949157, 718438249, 71221277, 1167323627, 244905661 };
        const long SouthTube = 718438262, SouthLink = 734949157, NorthLink = 1167323627, NorthTube = 244905661;
        const double NvdbNorth = 52.05, NvdbSouth = 50.6;
        static readonly Utm33 Mid = new Utm33(51700, 6732580);

        sealed class NoDem : IDemSource
        {
            public System.Threading.Tasks.Task<HeightGrid> Fetch(Bounds25833 b, float cellM, CancellationToken ct, ProgressCallback progress = null)
                => throw new InvalidOperationException("the fixture's terrain cells answer every tile: " + b);
        }

        [SetUp] public void NoFrame() => WorkBudget.Reset();

        static RoadGraphData Data()
        {
            var data = new RoadGraphData();
            foreach (var o in (List<object>)Json.Parse(File.ReadAllText(Path.Combine(Dir, "hardanger_ways.json"))))
            {
                var d = (Dictionary<string, object>)o;
                var w = new RoadWay { Id = d.Long("id") };
                foreach (var kv in d.Obj("tags")) w.Tags[kv.Key] = (string)kv.Value;
                foreach (var p in d.Arr("nodes")) { var xy = (List<object>)p; w.Nodes.Add(new Utm33((double)xy[0], (double)xy[1])); }
                data.Ways.Add(w);
            }
            foreach (var o in (List<object>)Json.Parse(File.ReadAllText(Path.Combine(Dir, "hardanger_portals.json"))))
            {
                var v = (List<object>)o;
                data.TubePortals.Add(new Utm33((double)v[0], (double)v[1]));
                data.TubePortalMids.Add(new double3((double)v[0], (double)v[1], v[2] is double z ? z : double.NaN));
            }
            return data;
        }

        /// <summary>The region's network, fitted on the fixture's terrain as in the game.</summary>
        static RoadNetwork Build()
        {
            var data = Data();
            var dem = new BundleDem(BundleSource.InDirectory(Path.Combine(Dir, "data")), new NoDem());
            var key = TileKey.At(TileKind.Coarse, Mid);
            var grids = new Dictionary<TileKey, HeightGrid>();
            try
            {
                var want = new List<TileKey> { key };
                foreach (var r in RoadGraph.RegionsFor(key)) want.AddRange(RoadGraph.GroundTilesFor(r, data));
                foreach (var k in want) if (!grids.ContainsKey(k)) grids[k] = dem.Fetch(k.Bounds, k.CellM, CancellationToken.None).Sync();
                float Ground(Utm33 p) => grids.TryGetValue(TileKey.At(TileKind.Coarse, p), out var g) ? g.Sample(p) : 0f;
                FloatingOrigin.Set(key.Origin);
                var roads = new RoadGraph();
                roads.SetTile(key, data, Ground, null, new WaterProbe(null, Ground).Wet);
                return roads.NetworkOf(RegionKey.Of(new double2(Mid.E, Mid.N)));
            }
            finally { foreach (var g in grids.Values) g?.Dispose(); }
        }

        /// <summary>With the joint rules given. The surveyed mouths are off unless asked for: with them the portals already stand within the deck's grade, and the rules have nothing to do.</summary>
        static RoadNetwork BuildWith(bool joins, bool nvdb, bool mouths = false)
        {
            bool j0 = RoadNetwork.StructureJoinsOn, n0 = Tunnels.NvdbPortalHeights, m0 = MouthHeights.On;
            try { RoadNetwork.StructureJoinsOn = joins; Tunnels.NvdbPortalHeights = nvdb; MouthHeights.On = mouths; return Build(); }
            finally { RoadNetwork.StructureJoinsOn = j0; Tunnels.NvdbPortalHeights = n0; MouthHeights.On = m0; }
        }

        /// <summary>The chain's pieces end to end, south to north: per way its (point, height) samples, oriented along the chain.</summary>
        static List<(long way, List<(double2 p, double h)> line)> ChainOf(RoadNetwork net)
        {
            var result = new List<(long, List<(double2, double)>)>();
            double2? last = null;
            foreach (long id in Chain)
            {
                var pcs = net.Pieces.FindAll(p => p.Way == id);
                Assert.AreEqual(1, pcs.Count, $"way {id}: one piece in the region");
                var pc = pcs[0];
                var line = new List<(double2, double)>();
                for (int i = 0; i < pc.Points.Count; i++) line.Add((pc.Points[i], pc.Heights[i]));
                if (last.HasValue && math.distance(line[line.Count - 1].Item1, last.Value) < math.distance(line[0].Item1, last.Value)) line.Reverse();
                if (last.HasValue) Assert.Less(math.distance(line[0].Item1, last.Value), 0.5, $"way {id} starts where the chain ended");
                last = line[line.Count - 1].Item1;
                result.Add((id, line));
            }
            return result;
        }

        static (List<double> s, List<double> h) Flatten(List<(long way, List<(double2 p, double h)> line)> chain)
        {
            var s = new List<double>(); var h = new List<double>();
            double2 prev = chain[0].line[0].p;
            foreach (var (_, line) in chain)
                foreach (var (p, y) in line)
                {
                    s.Add((s.Count > 0 ? s[s.Count - 1] : 0) + math.distance(p, prev)); h.Add(y); prev = p;
                }
            return (s, h);
        }

        /// <summary>At every joint of the chain the two ways share one height; the deck's ends and the connectors are the portal heights.</summary>
        [Test]
        public void Hardangerbrua_DeckEndsAtThePortals_OneHeightAtEveryJoint()
        {
            var net = BuildWith(true, true);
            var chain = ChainOf(net);
            for (int k = 0; k + 1 < chain.Count; k++)
            {
                var a = chain[k].line; var b = chain[k + 1].line;
                Assert.AreEqual(a[a.Count - 1].h, b[0].h, 0.02, $"joint {chain[k].way} → {chain[k + 1].way}: one height");
            }
            var south = chain[0].line; var north = chain[5].line;
            Assert.AreEqual(NvdbSouth, south[south.Count - 1].h, 0.05, "Butunnelen's portal at NVDB 69's height");
            Assert.AreEqual(NvdbNorth, north[0].h, 0.05, "Vallaviktunnelen's portal at NVDB 69's height");
            foreach (var (h, name) in new[] { (chain[1].line, "south link"), (chain[4].line, "north link") })
            {
                double y0 = h[0].h;
                foreach (var (_, y) in h) Assert.AreEqual(y0, y, 0.05, $"{name}: level between the deck's end and the portal");
            }
            Assert.AreEqual(NvdbSouth, chain[2].line[0].h, 0.05, "the deck's south end at the portal's height");
            Assert.AreEqual(NvdbNorth, chain[3].line[chain[3].line.Count - 1].h, 0.05, "the deck's north end at the portal's height");
        }

        /// <summary>
        /// From 60 m inside one tube to 60 m inside the other: no grade over 8 % on any 5 m (N100 for a trunk road through a portal), and the
        /// deck never sags under the line between its ends (a deck is level or arches up; real Hardangerbrua runs ~50–55 m end to end).
        /// </summary>
        [Test]
        public void Hardangerbrua_SmoothFromTubeToTube_DeckNeverSags([Values(false, true)] bool mouths)
        {
            var net = BuildWith(true, true, mouths);
            var chain = ChainOf(net);
            for (int k = 0; k + 1 < chain.Count; k++) Assert.AreEqual(chain[k].line[chain[k].line.Count - 1].h, chain[k + 1].line[0].h, 0.02, $"joint {chain[k].way} → {chain[k + 1].way}: one height");
            var (s, h) = Flatten(chain);
            double sIn = s[chain[0].line.Count - 1], sOut = s[s.Count - chain[5].line.Count];   // the two portals
            for (int i = 0; i < s.Count; i++)
                for (int j = i + 1; j < s.Count && s[j] - s[i] <= 5.0 + 1e-6; j++)
                {
                    if (s[i] < sIn - 60 || s[j] > sOut + 60 || s[j] - s[i] < 2) continue;
                    double g = math.abs(h[j] - h[i]) / (s[j] - s[i]);
                    Assert.Less(g, 0.08, $"grade at station {s[i]:0} m (portals at {sIn:0} / {sOut:0} m)");
                }
            var deck = new List<(double2 p, double h)>(chain[2].line);
            deck.AddRange(chain[3].line.GetRange(1, chain[3].line.Count - 1));
            double y0 = deck[0].h, y1 = deck[deck.Count - 1].h, L = 0, at = 0;
            for (int k = 1; k < deck.Count; k++) L += math.distance(deck[k].p, deck[k - 1].p);
            for (int k = 0; k < deck.Count; k++)
            {
                if (k > 0) at += math.distance(deck[k].p, deck[k - 1].p);
                Assert.GreaterOrEqual(deck[k].h, math.lerp(y0, y1, at / L) - 0.05, $"deck sample {k} ({at:0} m) under the line between its ends");
                Assert.Greater(deck[k].h, 45, "the deck stands high over the fjord, as the real one (sailing clearance 55 m)");
            }
        }

        /// <summary>
        /// A path on a terrace 30 m over a road (the Bu portal, 2026-12-18: cycleway 237168107 on the hillside over Butunnelen's mouth) is not
        /// pulled down toward the road: it stays on its own ground (RibbonMesh.StripReach), so its kerb lines carve no pit into the hill.
        /// The old blend (switch off) pulled it about half way down.
        /// </summary>
        [Test]
        public void PathOnATerraceOverARoad_StaysOnItsGround()
        {
            float Cliff(Utm33 p) => p.N < 505 ? 100f : p.N >= 510 ? 130f : 100f + 6f * (float)(p.N - 505);
            float PathY(bool reach)
            {
                bool r0 = RibbonMesh.StripReach;
                RibbonMesh.StripReach = reach;
                var key = new TileKey(TileKind.Coarse, 0, 0);
                var d = new RoadGraphData();
                var road = new RoadWay { Id = 1 }; road.Tags["highway"] = "secondary"; road.Tags["width"] = "8";
                road.Nodes.Add(new Utm33(300, 500)); road.Nodes.Add(new Utm33(700, 500)); d.Ways.Add(road);
                var path = new RoadWay { Id = 20 }; path.Tags["highway"] = "cycleway";
                path.Nodes.Add(new Utm33(350, 514)); path.Nodes.Add(new Utm33(650, 514)); d.Paths.Add(path);
                var roads = new RoadGraph();
                var lines = roads.SetTile(key, d, Cliff);
                var mesh = RibbonMesh.Build(lines, key.Origin, key.Bounds, null, d.Areas, Cliff, RibbonMesh.LineAreasOf(d));
                roads.SetJunctionSurfaces(key, RibbonMesh.LastJunctionSurfaces);
                try
                {
                    Assert.IsTrue(roads.JunctionSurfaceAt(new Utm33(500, 514), out float y, out _), "the path is drawn");
                    return y;
                }
                finally { RibbonMesh.StripReach = r0; if (mesh != null) UnityEngine.Object.DestroyImmediate(mesh); }
            }
            float on = PathY(true), off = PathY(false);
            Assert.Greater(on, 115f, "the path on its (smoothed) terrace ground, not pulled toward the road at ~100 m");
            Assert.Greater(on - off, 5f, $"the old blend pulled it down (on {on:0.0}, off {off:0.0})");
        }

        /// <summary>
        /// A path over a tube just inside its portal: the ground there is over the tube's roof, but the open road in front pulls the path down under it, and it hung across the tube (Gulli's western tube,
        /// 2026-12-28). It is not drawn over the tube there; beside the tube, and further in where it lies over the roof, it is.
        /// </summary>
        [Test]
        public void APathPulledUnderATubesRoofIsNotDrawnAcrossTheTube()
        {
            // 11 m of ground from the mouths on: less than the two tube heights that move a portal in (RoadNetwork.PortalAt), and none that high within its 60 m.
            float Hill(Utm33 p) { double x = math.min(p.E - 500, 700 - p.E); return (float)(100 + 11 * math.saturate(x / 8) + 24 * math.saturate((x - 65) / 20)); }
            var key = new TileKey(TileKind.Coarse, 0, 0); var d = new RoadGraphData();
            RoadWay Road(long id, double e0, double e1) { var w = new RoadWay { Id = id }; w.Tags["highway"] = "secondary"; w.Tags["width"] = "8"; for (double e = e0; e <= e1; e += 10) w.Nodes.Add(new Utm33(e, 500)); d.Ways.Add(w); return w; }
            Road(1, 300, 500); var tube = Road(2, 500, 700); tube.Tags["tunnel"] = "yes"; tube.Tags["layer"] = "-1";
            foreach (double e in new[] { 512.0, 600 }) { var path = new RoadWay { Id = (long)e }; path.Tags["highway"] = "cycleway"; path.Nodes.Add(new Utm33(e, 440)); path.Nodes.Add(new Utm33(e, 560)); d.Paths.Add(path); }
            var roads = new RoadGraph(); var lines = roads.SetTile(key, d, Hill);
            var mesh = RibbonMesh.Build(lines, key.Origin, key.Bounds, null, d.Areas, Hill, RibbonMesh.LineAreasOf(d)); roads.SetJunctionSurfaces(key, RibbonMesh.LastJunctionSurfaces);
            try
            {
                Assert.IsTrue(roads.Nearest(new Utm33(512, 500), 3, RoadLayer.Tunnel, out var t), "in the tube here");
                float roof = RoadConstants.TunnelCrown(t.Half, t.Tube) + RoadConstants.TunnelRoofThick(t.Tube);
                Assert.Greater(Hill(new Utm33(512, 500)) - t.RoadY, roof, "the ground lies over the roof (else this shows nothing)");
                Assert.IsTrue(roads.JunctionSurfaceAt(new Utm33(512, 512), out float beside, out _), "the path beside the tube is drawn"); Assert.Less(beside - t.RoadY, roof, "and is pulled lower than the roof (else this shows nothing)");
                for (double n = 495; n <= 505; n++) Assert.IsFalse(roads.JunctionSurfaceAt(new Utm33(512, n), out _, out _), $"a path across the tube at N {n}");
                Assert.IsTrue(roads.JunctionSurfaceAt(new Utm33(600, 500), out _, out _), "far over the tube the path goes on");
            }
            finally { if (mesh != null) UnityEngine.Object.DestroyImmediate(mesh); }
        }

        /// <summary>A car park or square on a tunnel's roof is pulled down by the open road before the mouth in the same way: it lay over the lanes of all three tubes of Økerntunnelen (59.92900, 10.80620; 2026-12-31).</summary>
        [Test]
        public void ACarParkPulledUnderATubesRoofIsNotDrawnInTheTube()
        {
            float Hill(Utm33 p) { double x = math.min(p.E - 500, 700 - p.E); return (float)(100 + 11 * math.saturate(x / 8) + 24 * math.saturate((x - 65) / 20)); }
            var key = new TileKey(TileKind.Coarse, 0, 0); var d = new RoadGraphData();
            RoadWay Road(long id, double e0, double e1) { var w = new RoadWay { Id = id }; w.Tags["highway"] = "secondary"; w.Tags["width"] = "8"; for (double e = e0; e <= e1; e += 10) w.Nodes.Add(new Utm33(e, 500)); d.Ways.Add(w); return w; }
            Road(1, 300, 500); var tube = Road(2, 500, 700); tube.Tags["tunnel"] = "yes"; tube.Tags["layer"] = "-1";
            var park = new RoadArea { Id = 5, Kind = "parking" }; park.Tags["amenity"] = "parking";
            foreach (var (e, n) in new[] { (504.0, 480.0), (560.0, 480.0), (560.0, 520.0), (504.0, 520.0), (504.0, 480.0) }) park.Outer.Add(new Utm33(e, n));
            d.Areas.Add(park);
            var roads = new RoadGraph(); var lines = roads.SetTile(key, d, Hill);
            int InTube(bool rule)
            {
                RibbonMesh.AreasLeaveTubes = rule; Mesh mesh = null; int hung = 0;
                try
                {
                    mesh = RibbonMesh.Build(lines, key.Origin, key.Bounds, null, d.Areas, Hill, null); roads.SetJunctionSurfaces(key, RibbonMesh.LastJunctionSurfaces);
                    Assert.IsTrue(roads.JunctionSurfaceAt(new Utm33(540, 515), out _, out _), "the car park beside the tube is drawn");
                    for (double e = 505; e < 560; e++) for (double n = 497; n <= 503; n++)
                    {
                        Assert.IsTrue(roads.Nearest(new Utm33(e, 500), 3, RoadLayer.Tunnel, out var t));
                        if (roads.JunctionSurfaceAt(new Utm33(e, n), out float y, out _) && y - t.RoadY < RoadConstants.TunnelCrown(t.Half, t.Tube)) hung++;
                    }
                }
                finally { RibbonMesh.AreasLeaveTubes = true; if (mesh != null) UnityEngine.Object.DestroyImmediate(mesh); }
                return hung;
            }
            Assert.Greater(InTube(false), 0, "before: it hung into the tube (else this shows nothing)");
            Assert.AreEqual(0, InTube(true));
        }

        /// <summary>The fixture shows the defect with the old rules (both switches off): the north link climbed from the deck to the portal.</summary>
        [Test]
        public void Hardangerbrua_OldRules_PortalStoodHighOverTheDeck()
        {
            BridgeTable.On = false;   // and the deck's ends on the terrain model's ground, not at the survey (2026-12-25)
            RoadNetwork.SagsRaised = false;   // nor a deck's end raised for the road beyond it (31 December 2026)
            RoadNetwork net; try { net = BuildWith(false, false); } finally { BridgeTable.On = RoadNetwork.SagsRaised = true; }
            var chain = ChainOf(net);
            var link = chain[4].line;
            Assert.Greater(link[link.Count - 1].h - link[0].h, 10, "before 2026-12-18: the 13 m link climbed 18 m from the deck to Vallaviktunnelen's portal");
            Assert.Greater(chain[2].line[0].h - chain[3].line[chain[3].line.Count - 1].h, 15, "before: the deck fell from the Bu end to the Vallavik end");
        }

        /// <summary>Without NVDB heights the joint rule alone still leaves no step: the deck ends at the portal's DTM height.</summary>
        [Test]
        public void Hardangerbrua_WithoutNvdbHeights_TheDeckStillEndsAtThePortals()
        {
            var net = BuildWith(true, false);
            var chain = ChainOf(net);
            for (int k = 0; k + 1 < chain.Count; k++)
            {
                var a = chain[k].line; var b = chain[k + 1].line;
                Assert.AreEqual(a[a.Count - 1].h, b[0].h, 0.02, $"joint {chain[k].way} → {chain[k + 1].way}: one height");
            }
            foreach (var link in new[] { chain[1].line, chain[4].line })
                Assert.AreEqual(link[0].h, link[link.Count - 1].h, 0.05, "the link is level");
        }
    }
}
