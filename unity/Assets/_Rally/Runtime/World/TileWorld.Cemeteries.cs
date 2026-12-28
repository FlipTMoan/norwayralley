using System;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>
    /// The cemetery trees of a coarse tile (Cemeteries.Trees, tasks/plan_20261217_cemeteries.md): appended to the tile's scatter
    /// (VegetationRenderer.ScatterTile extra), so they are culled, LODed, collided with and dressed by the season like every tree.
    /// </summary>
    public sealed partial class TileWorld
    {
        /// <summary>The mapped paths (RoadGraphData.Paths) of the coarse tile under a point, or null; set by the game (its overlays hold them).</summary>
        public Func<Utm33, List<RoadWay>> PathsAt;

        readonly List<float4> cemeteryTrees = new List<float4>();
        readonly List<Cemeteries.Plot> cemeteryPlots = new List<Cemeteries.Plot>();
        readonly List<Cemeteries.Tree> cemeteryTreeScratch = new List<Cemeteries.Tree>();
        readonly List<Cemeteries.PathSeg> cemeteryPaths = new List<Cemeteries.PathSeg>();
        readonly List<FootprintBox> cemeteryBoxes = new List<FootprintBox>();

        /// <summary>The tile's cemetery trees (tile-local x, z, scale, prototype), off roads, mapped paths and houses; null when none.</summary>
        List<float4> CemeteryTrees(TerrainTile tile)
        {
            if (!(tile.UserData is TileView v) || v.Features == null) return null;
            var o = tile.Key.Origin;
            var lo = new double2(o.E, o.N); var hi = lo + tile.Key.SizeM;
            cemeteryPlots.Clear();
            Cemeteries.Near(v.Features.Areas, lo, hi, cemeteryPlots);
            if (cemeteryPlots.Count == 0) return null;
            cemeteryTrees.Clear();
            var paths = PathsAt?.Invoke(new Utm33(o.E + tile.Key.SizeM / 2, o.N + tile.Key.SizeM / 2));
            foreach (var p in cemeteryPlots)
            {
                double2 blo = math.max(lo, p.Min) - 10, bhi = math.min(hi, p.Max) + 10;
                cemeteryPaths.Clear();
                Cemeteries.PathSegs(paths, blo, bhi, cemeteryPaths);
                cemeteryBoxes.Clear();
                if (v.Buildings != null)
                    foreach (var b in v.Buildings.Boxes)
                        if (b.Centre.x > blo.x - 60 && b.Centre.x < bhi.x + 60 && b.Centre.y > blo.y - 60 && b.Centre.y < bhi.y + 60) cemeteryBoxes.Add(b);
                cemeteryTreeScratch.Clear();
                Cemeteries.Trees(p, lo, hi, q => Cemeteries.RoadEdge(Roads, q, 30) < Cemeteries.TreeRoadClearM
                    || Cemeteries.PathEdge(cemeteryPaths, q) < Cemeteries.TreePathClearM || Cemeteries.HouseEdge(cemeteryBoxes, q) < Cemeteries.TreeHouseClearM, cemeteryTreeScratch);
                foreach (var t in cemeteryTreeScratch)
                    if (HeathLine.Share(new Utm33(t.Pos.x, t.Pos.y)) < 0.5f)   // no avenues on the treeless coast of the north
                    cemeteryTrees.Add(new float4((float)(t.Pos.x - o.E), (float)(t.Pos.y - o.N), t.Scale, t.Species));
            }
            RallyLog.Info($"overlay: {tile.Key} cemeteries: {cemeteryPlots.Count}, {cemeteryTrees.Count} trees placed");
            return cemeteryTrees;
        }
    }
}
