using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.World;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Tests.World
{
    /// <summary>
    /// Owner 2026-12-12: "some places the tyres seem to go through the asphalt". Where two drawn road surfaces lie on each other the one seen
    /// is the higher, and the car must stand on it (<see cref="TileWorld.TopSurface"/>): a car-park polygon whose shoulder ring lies lower over a
    /// road's carriageway (the polygon used to win everywhere inside it). The markings overlays are covered by
    /// JunctionUnionTests.CarGround_IsTheDrawnSurface; the real places by PreviewShots -previewTyres.
    /// </summary>
    public class TyreGroundTests
    {
        const double E0 = 1000, N0 = 600, N1 = 1400, Mid = 1000;
        static float Natural(double e, double n) => (float)(100 + 0.05 * (e - E0) + 0.01 * n);

        static RoadGraphData Data()
        {
            var main = new RoadWay { Id = 1 }; main.Tags["highway"] = "tertiary";
            for (double n = N0; n <= N1 + 1e-6; n += 50) main.Nodes.Add(new Utm33(E0, n));
            var d = new RoadGraphData();
            TestWidths.Legacy(main);   // half 5.25
            d.Ways.Add(main);
            return d;
        }

        static void Load(TileWorld world, TileKey key)
        {
            var dtm = new NativeArray<float>(TileScheduler.Samples * TileScheduler.Samples, Allocator.Temp);
            for (int row = 0; row < TileScheduler.Samples; row++)
                for (int col = 0; col < TileScheduler.Samples; col++)
                    dtm[row * TileScheduler.Samples + col] = Natural(key.Origin.E + col * key.CellM, key.Origin.N + row * key.CellM);
            world.OnTileData(key, dtm, null, null, 60.0);
            dtm.Dispose();
        }

        static TileWorld Build(out RoadGraph roads, out TileKey coarse, out Mesh mesh, RoadGraphData data = null)
        {
            FloatingOrigin.Set(new Utm33(0, 0));
            var world = new TileWorld(null, null);
            roads = new RoadGraph();
            coarse = TileKey.At(TileKind.Coarse, new Utm33(E0, Mid));
            var lines = roads.SetTile(coarse, data ?? Data(), p => Natural(p.E, p.N));
            world.Roads = roads;
            var pts = new List<Utm33>();
            foreach (var l in lines) foreach (var s in l.Samples) pts.Add(new Utm33(s.P.x, s.P.y));
            world.Scheduler.Update(new Utm33(E0, Mid), double2.zero, pts);
            Load(world, coarse);
            mesh = RibbonMesh.Build(lines, coarse.Origin);
            roads.SetJunctionSurfaces(coarse, RibbonMesh.LastJunctionSurfaces);
            return world;
        }

        [Test]
        public void APolygonsShoulderRingUnderACarriagewayDoesNotSinkTheTyres()
        {
            var world = Build(out var roads, out var coarse, out var mesh);
            try
            {
                // A car park's polygon (Area: rule (a) is for car parks, squares and paths, TileWorld.TopOverPieces) (its shoulder ring dropping 0.3 m) reaching 2 m over the main road's carriageway, west side.
                double w0 = E0 - 5.25 - 6, w1 = E0 - 3.25, s0 = Mid - 10, s1 = Mid + 10;
                float Y(double e, double n) => Natural(e, n) + RoadConstants.RoadLift + RoadConstants.RoadRibbonLift - 0.3f;
                var patch = new JunctionPatch
                {
                    At = new double2(w0, Mid), Paved = true, Area = true,
                    TriP = NearPoints.Of(new double2(w0, Mid), new double2(w0, s0), new double2(w1, s0), new double2(w1, s1), new double2(w0, s1)),
                    TriY = new[] { Y(w0, s0), Y(w1, s0), Y(w1, s1), Y(w0, s1) },
                    Tri = Corners.Of(0, 1, 2, 0, 2, 3),
                };
                roads.SetJunctionSurfaces(coarse, new List<JunctionPatch>(RibbonMesh.LastJunctionSurfaces) { patch });
                var onRoad = new float2((float)(E0 - 4.5), (float)Mid);
                var offRoad = new float2((float)(E0 - 8), (float)Mid);
                var hit = roads.Nearest(new Utm33(onRoad.x, onRoad.y), 10, out var q);
                float carriageway = q.RoadY + RoadConstants.RoadLift + RoadConstants.SurfaceLift((float)q.Distance, q.Half);
                TileWorld.TopSurface = false;
                Assert.Less(world.HeightAt(onRoad), carriageway - 0.2f, "fixture: under the old rule the polygon won on the carriageway");
                TileWorld.TopSurface = true;
                Assert.AreEqual(carriageway, world.HeightAt(onRoad), 0.01f, "on the carriageway: the drawn carriageway, not the polygon under it");
                Assert.AreEqual((float)(Y(E0 - 8, Mid)), world.HeightAt(offRoad), 0.01f, "off the carriageway: the polygon");
            }
            finally { TileWorld.TopSurface = true; world.Dispose(); Object.DestroyImmediate(mesh); }
        }

        /// <summary>
        /// The two halves of a bridge, 6 m apart with 8 m carriageways, one some 0.3 m above the other: the higher one's lane lies over the lower one's, and the car stands on what is drawn on top
        /// (Nygårdstangen, Bergen, 60.38577, 5.33658: the wheels were up to a metre inside the other deck). Lanes overlapping by less than some 1.3 m are not found yet (RibbonMesh.OverlapMask asks at 0.8 of the half width).
        /// </summary>
        [Test]
        public void OnTwoDecksLyingPartlyOnEachOther_TheCarStandsOnTheTopOne()
        {
            const double Apart = 6; var d = new RoadGraphData();
            for (int k = 0; k < 2; k++)
            {
                double e = E0 + Apart * k; long id = 10 * k + 1;
                void Way(long i, double n0, double n1, bool bridge) { var w = new RoadWay { Id = i }; w.Tags["highway"] = "trunk"; w.Tags["oneway"] = "yes"; w.Tags["width"] = "8"; if (bridge) { w.Tags["bridge"] = "yes"; w.Tags["layer"] = "1"; } for (double n = n0; n <= n1 + 1e-6; n += 50) w.Nodes.Add(new Utm33(e, n)); d.Ways.Add(w); }
                Way(id, N0, 900, false); Way(id + 1, 900, 1100, true); Way(id + 2, 1100, N1, false);
            }
            var world = Build(out var roads, out var coarse, out var mesh, d);
            try
            {
                var v = mesh.vertices; var t = mesh.triangles; int over = 0, asked = 0; var wrong = new List<string>(); Assert.IsTrue(roads.Nearest(new Utm33(E0, 1000), 1, RoadLayer.Deck, out var own)); float half = own.Half;
                float Top(float2 p)
                {
                    float top = float.NaN;
                    for (int i = 0; i < t.Length; i += 3)
                    {
                        Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]]; float x = p.x - (float)coarse.Origin.E, z = p.y - (float)coarse.Origin.N, den = (b.x - a.x) * (c.z - a.z) - (c.x - a.x) * (b.z - a.z); if (math.abs(den) < 1e-6f) continue;
                        if (math.abs(Vector3.Cross(b - a, c - a).normalized.y) < 0.9f) continue;   // (the skirt down its side)
                        float g = ((x - a.x) * (c.z - a.z) - (c.x - a.x) * (z - a.z)) / den, h = ((b.x - a.x) * (z - a.z) - (x - a.x) * (b.z - a.z)) / den; if (g < 0 || h < 0 || g + h > 1) continue;
                        float y = a.y + g * (b.y - a.y) + h * (c.y - a.y); if (!(y <= top)) top = y;
                    }
                    return top;
                }
                for (double n = 960; n <= 1040; n += 7.3) for (double e = E0 - 3.25; e <= E0 + Apart + 3.5; e += 0.5)
                {
                    // Where only one deck's lane is, the other's shoulder on it is in the mesh but not drawn (Rally/Road EdgeKeep): nothing to compare with.
                    int lanes = 0, near = 0; for (int k = 0; k < 2; k++) { double off = math.abs(e - E0 - Apart * k); if (off < half) lanes++; if (off < RoadConstants.DeckHalf(half) + 0.1) near++; } if (near == 2 && lanes < 2) continue;
                    var p = new float2((float)e, (float)n); float top = Top(p); if (float.IsNaN(top)) continue; float at = world.HeightAt(p); asked++;
                    if (roads.Nearest(new Utm33(e, n), 16, RoadLayer.Deck, out var q) && top > q.RoadY + RoadConstants.RoadLift + RoadConstants.SurfaceLift((float)q.Distance, q.Half) + 0.1f) over++;
                    if (math.abs(top - at) > 0.05f) wrong.Add($"({e}, {n}) {at:0.00} under {top:0.00}");
                }
                Assert.IsEmpty(wrong, $"{wrong.Count} of {asked}: {string.Join("; ", wrong)}");
                Assert.Greater(over, 5, "fixture: the one deck does lie over the other");
            }
            finally { world.Dispose(); Object.DestroyImmediate(mesh); }
        }

        /// <summary>
        /// 27 Dec 2026 (Tools/drivescan): a junction's piece up on a bridge was the ground of the road under it too: the car on the main road at 59.92262, 10.80753 (Oslo) was lifted 7.3 m in one frame, onto the bridge.
        /// Below it the road below answers, up there the piece.
        /// </summary>
        [Test]
        public void AJunctionUpOnABridgeIsNotTheGroundOfTheRoadUnderIt()
        {
            var world = Build(out var roads, out var coarse, out var mesh);
            try
            {
                double w0 = E0 - 6, w1 = E0 + 6, s0 = Mid - 10, s1 = Mid + 10; var at = new float2((float)(E0 + 2), (float)Mid); float road = world.HeightAt(at), top = road + 8f;
                JunctionPatch Piece(float y, bool overlap = false, bool closed = false) => new JunctionPatch
                {
                    At = new double2(w0, Mid), Paved = true, Road = overlap, NoCars = closed,
                    TriP = NearPoints.Of(new double2(w0, Mid), new double2(w0, s0), new double2(w1, s0), new double2(w1, s1), new double2(w0, s1)), TriY = new[] { y, y, y, y }, Tri = Corners.Of(0, 1, 2, 0, 2, 3),
                };
                void With(params JunctionPatch[] pieces) { var l = new List<JunctionPatch>(RibbonMesh.LastJunctionSurfaces); l.AddRange(pieces); roads.SetJunctionSurfaces(coarse, l); }
                With(Piece(top));
                world.ReferenceY = road; Assert.AreEqual(road, world.HeightAt(at), 0.01f, "on the road under it"); Assert.AreEqual(Surface.Asphalt, world.SurfaceAt(at)); Assert.IsTrue(world.CarMayDrive(at));
                world.ReferenceY = top; Assert.AreEqual(top, world.HeightAt(at), 0.01f, "up on it");
                world.ReferenceY = float.NaN; Assert.AreEqual(top, world.HeightAt(at), 0.01f, "for an asker without a level the top, as before");
                // A junction on the road below too: that one there, not nothing.
                With(Piece(road + 0.2f), Piece(top, closed: true)); world.ReferenceY = road; Assert.AreEqual(road + 0.2f, world.HeightAt(at), 0.01f, "the lower junction for the car on it"); Assert.IsTrue(world.CarMayDrive(at));
                // Two roads drawn on each other below (road-sand's overlaps), and a pair on the bridge: each car on the topmost of its own.
                With(Piece(road + 0.3f, true), Piece(top + 0.3f, true)); world.ReferenceY = road; Assert.AreEqual(road + 0.3f, world.HeightAt(at), 0.01f, "the overlap below counts under a bridge with its own");
                With(Piece(top), Piece(top + 0.3f, true), Piece(road + 0.3f, true)); world.ReferenceY = top; Assert.AreEqual(top + 0.3f, world.HeightAt(at), 0.01f, "and the bridge's own up there");
                world.ReferenceY = road; Assert.AreEqual(road + 0.3f, world.HeightAt(at), 0.01f);
            }
            finally { world.Dispose(); Object.DestroyImmediate(mesh); }
        }
    }
}
