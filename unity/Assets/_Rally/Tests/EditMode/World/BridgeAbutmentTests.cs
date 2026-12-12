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
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Tests.World
{
    /// <summary>
    /// A real bridge end where the terrain stood on the deck (owner 2026-12-12: "At bridge by lat 60.4679 lon 7.0720 the ground goes
    /// above, on top of road"; plan tasks/plan_20261212_bridge_abutment.md). Eidfjordelv bru (OSM 779068376, Fv 5096, 88.6 m over the
    /// Eio in Eidfjord): the road networks are fitted on the bundle's 20.48 m DTM, which averages the 5 m banks into the river
    /// (3.6 m / 3.3 m at the abutments), while the fine tiles draw Kartverket's 1 m DTM (5.0 m). A cell the deck wins in the carve
    /// kept its natural ground, so the real bank stood up to 1.3 m over the deck near the NE abutment, across both rails.
    /// Fixture (Fixtures/EidfjordBridge): the bundle's ways within 1 km of the NE abutment and terrain cells 7_821 / 8_821 (data
    /// bundle of 2026-12-12), and the 1 m DTM over both abutments (Kartverket WCS, 257 × 113 m, eidfjord_bru_dtm1.geotiff) as the
    /// two fine tiles there; everything built as in the game (CPU carve path).
    /// </summary>
    public class BridgeAbutmentTests
    {
        static string Dir => Path.Combine(Application.dataPath, "_Rally/Tests/EditMode/World/Fixtures/EidfjordBridge");
        const long BridgeId = 779068376;
        /// <summary>The 1 m DTM crop: sample (c, r) at E = <see cref="CropE"/> + c, N = <see cref="CropN"/> − r.</summary>
        const double CropE = 64640, CropN = 6729840;

        sealed class NoDem : IDemSource
        {
            public System.Threading.Tasks.Task<HeightGrid> Fetch(Bounds25833 b, float cellM, CancellationToken ct, ProgressCallback progress = null)
                => throw new InvalidOperationException("the fixture's terrain cells answer every tile: " + b);
        }

        [SetUp] public void NoFrame() => WorkBudget.Reset();

        static RoadGraphData Ways()
        {
            var data = new RoadGraphData();
            foreach (var o in (List<object>)Json.Parse(File.ReadAllText(Path.Combine(Dir, "eidfjord_ways.json"))))
            {
                var d = (Dictionary<string, object>)o;
                var w = new RoadWay { Id = d.Long("id") };
                foreach (var kv in d.Obj("tags")) w.Tags[kv.Key] = (string)kv.Value;
                foreach (var p in d.Arr("nodes")) { var xy = (List<object>)p; w.Nodes.Add(new Utm33((double)xy[0], (double)xy[1])); }
                data.Ways.Add(w);
            }
            return data;
        }

        sealed class Site : IDisposable
        {
            public TileWorld World; public RoadGraph Roads; public RoadWay Bridge; public List<TileKey> Fine = new List<TileKey>();
            public readonly Dictionary<TileKey, HeightGrid> Grids = new Dictionary<TileKey, HeightGrid>();
            public void Dispose() { World?.Dispose(); foreach (var g in Grids.Values) g?.Dispose(); }
        }

        static Site Build()
        {
            var site = new Site();
            var data = Ways();
            site.Bridge = data.Ways.Find(w => w.Id == BridgeId);
            var mid = new Utm33((site.Bridge.Nodes[0].E + site.Bridge.Nodes[1].E) / 2, (site.Bridge.Nodes[0].N + site.Bridge.Nodes[1].N) / 2);
            var dem = new BundleDem(BundleSource.InDirectory(Path.Combine(Dir, "data")), new NoDem());
            var key = TileKey.At(TileKind.Coarse, mid);
            var want = new List<TileKey> { key };
            foreach (var r in RoadGraph.RegionsFor(key)) want.AddRange(RoadGraph.GroundTilesFor(r, data));
            foreach (var k in want) if (!site.Grids.ContainsKey(k)) site.Grids[k] = dem.Fetch(k.Bounds, k.CellM, CancellationToken.None).Sync();
            float Ground(Utm33 p) => site.Grids.TryGetValue(TileKey.At(TileKind.Coarse, p), out var g) ? g.Sample(p) : 0f;
            FloatingOrigin.Set(key.Origin);
            site.World = new TileWorld(null, null);
            site.Roads = new RoadGraph();
            site.World.Roads = site.Roads;
            var lines = site.Roads.SetTile(key, data, Ground, null, new WaterProbe(null, Ground).Wet);   // the network's water: the sea (GameController)
            var pts = new List<Utm33>();
            foreach (var l in lines) foreach (var s in l.Samples) pts.Add(new Utm33(s.P.x, s.P.y));
            site.World.Scheduler.Update(mid, double2.zero, pts);
            site.World.OnTileData(key, site.Grids[key].Heights, null, null, 60.47);
            // The two fine tiles under the bridge: the 1 m DTM where the crop covers them, the coarse ground beyond.
            var img = GeoTiff.Decode(File.ReadAllBytes(Path.Combine(Dir, "eidfjord_bru_dtm1.geotiff")));
            Assert.AreEqual(CropE - 0.5, img.OriginX, 1e-6); Assert.AreEqual(CropN + 0.5, img.OriginY, 1e-6);
            int n = TileScheduler.Samples;
            foreach (var node in site.Bridge.Nodes)
            {
                var fk = TileKey.At(TileKind.Fine, node);
                if (site.Fine.Contains(fk)) continue;
                Assert.IsTrue(site.World.Tiles.ContainsKey(fk), $"the scheduler wants the fine tile {fk} under the bridge");
                var dtm = new NativeArray<float>(n * n, Allocator.Temp);
                for (int row = 0; row < n; row++)
                    for (int col = 0; col < n; col++)
                    {
                        double e = fk.Origin.E + col, nn = fk.Origin.N + row;
                        int c = (int)math.round(e - CropE), r = (int)math.round(CropN - nn);
                        dtm[row * n + col] = c >= 0 && c < img.Width && r >= 0 && r < img.Height ? img.Samples[r * img.Width + c] : Ground(new Utm33(e, nn));
                    }
                site.World.OnTileData(fk, dtm, null, null, 60.47);
                dtm.Dispose();
                site.Fine.Add(fk);
            }
            site.World.RecarveWithin(key.Bounds);
            return site;
        }

        [Test]
        public void EidfjordelvBru_TheBankNeverStandsOnTheDeck_TheRiverUnderItStaysNatural()
        {
            using var site = Build();
            var world = site.World;
            double2 a = new double2(site.Bridge.Nodes[0].E, site.Bridge.Nodes[0].N), b = new double2(site.Bridge.Nodes[1].E, site.Bridge.Nodes[1].N);
            double len = math.distance(a, b);
            double2 t = (b - a) / len, nrm = new double2(-t.y, t.x);
            Assert.IsTrue(site.Roads.Nearest(new Utm33(b.x - t.x * 10, b.y - t.y * 10), 3, RoadLayer.Deck, out var deck) && deck.Id == BridgeId, "the tagged way is the deck");
            foreach (var fk in site.Fine) Assert.IsTrue(world.Tiles[fk].HasHeights, $"fine tile {fk} loaded");

            // On the deck, out to the rails, from abutment to abutment: the drawn ground never above the deck top (where the deck wins
            // the cell — no ground road or junction kerb nearer — under its slab), and never filled up.
            float worstOver = float.NegativeInfinity, worstNatural = float.NegativeInfinity, worstUnder = float.NegativeInfinity, worstFill = 0; string where = "", fillAt = "";
            int cells = 0, cut = 0;
            for (double s = 0.5; s <= len - 0.5; s += 0.5)
                for (double u = -8; u <= 8; u += 0.5)
                {
                    var p = a + t * s + nrm * u;
                    var q = new Utm33(p.x, p.y);
                    if (!site.Roads.Nearest(q, 16, RoadLayer.Deck, out var d) || d.Id != BridgeId) continue;
                    float carved = world.CarvedHeightAt(q), baseH = world.BaseHeightAt(q), top = RoadConstants.DeckTop(d.RoadY);
                    bool deckWins = !(site.Roads.Nearest(q, d.Distance, RoadLayer.Ground, out var g) && g.Distance < d.Distance);
                    if (d.Distance > RoadConstants.DeckHalf(d.Half)) continue;
                    cells++;
                    if (carved < baseH - 0.01f) cut++;
                    worstNatural = math.max(worstNatural, baseH - top);
                    // Well inside the slab (every grid vertex around the point is a deck cell too): at most its underside, never filled (nearer the
                    // ends and rails the approaches' and junctions' own carve and the 1 m sampling decide).
                    if (deckWins && d.Distance < RoadConstants.DeckHalf(d.Half) - 1.5f && s > 2 && s < len - 2)
                    {
                        worstUnder = math.max(worstUnder, carved - (top - RoadConstants.DeckThickness));
                        if (carved - baseH > worstFill) { worstFill = carved - baseH; fillAt = $"s={s:0.0} u={u:0.0}"; }
                    }
                    if (carved - top > worstOver) { worstOver = carved - top; where = $"s={s:0.0} u={u:0.0} carved {carved:0.00} deck top {top:0.00} natural {baseH:0.00}"; }
                }
            string report = $"{cells} deck cells, {cut} cut; natural ground up to {worstNatural:0.00} m over the deck top; worst terrain over the deck top {worstOver:0.00} m at {where}; over the slab's underside {worstUnder:0.00} m; worst fill {worstFill:0.00} m {fillAt}";
            Debug.Log("EidfjordelvBru: " + report);
            Assert.Greater(cells, 1000, report);
            // The defect's premise (the fixture keeps it): the real bank stands well over the deck near its ends (graded on the 20 m DTM).
            Assert.Greater(worstNatural, 0.5f, "the 1 m bank is higher than the deck near an abutment: " + report);
            Assert.Greater(cut, 0, "the bank under the deck ends is cut: " + report);
            Assert.LessOrEqual(worstOver, 0.02f, "no terrain on the deck: " + report);
            Assert.LessOrEqual(worstUnder, 0.02f, "where the deck wins, the ground stays under its slab: " + report);
            Assert.LessOrEqual(worstFill, 0.01f, "a deck never fills the ground under it: " + report);

            // The river under the middle of the span is not touched; the car's ground on the deck is the ribbon.
            var m = (a + b) / 2;
            Assert.AreEqual(world.BaseHeightAt(new Utm33(m.x, m.y)), world.CarvedHeightAt(new Utm33(m.x, m.y)), 1e-3, "the river bed under the span stays natural");
            Assert.IsTrue(site.Roads.Nearest(new Utm33(m.x, m.y), 3, RoadLayer.Deck, out var mid));
            float ribbon = mid.RoadY + RoadConstants.RoadLift + RoadConstants.SurfaceLift((float)mid.Distance, mid.Half);
            Assert.AreEqual(ribbon, world.HeightAt(FloatingOrigin.ToWorldXZ(new Utm33(m.x, m.y))), 0.02f, "the car rides on the deck's ribbon");
        }
    }
}
