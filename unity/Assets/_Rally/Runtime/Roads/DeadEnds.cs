using System.Collections.Generic;
using System.Globalization;
using Rally.Core;
using Rally.Geo;
using Unity.Mathematics;

namespace Rally.Roads
{
    /// <summary>
    /// Short dead ends are gravel (owner 2026-12-26: "Dead en short roads(less than 500m) should be gravel"). Which stretches they are is baked into the map data
    /// (bake/bake_dead_ends.py, over the whole country's road graph, so it never depends on what is loaded): the way's tag <see cref="Tag"/>, "1" for the whole
    /// way, else the stretches as "i-j" node numbers. Here the mark is read. It only replaces the asphalt a way without any surface tag is drawn with by default
    /// (<see cref="ProfileGrader.IsPaved"/>): a surface tag and NVDB's registered surface both go before it. Map data without the mark: as before.
    /// </summary>
    public static class DeadEnds
    {
        public const string Tag = "dead";

        /// <summary>The marked stretches of a way as stations (m along its nodes, as <see cref="RoadSample.S"/>); null: none, or its surface is tagged.</summary>
        public static List<float2> Of(RoadWay way)
        {
            string mark = way?.Tags == null ? null : way.Tag(Tag);
            if (string.IsNullOrEmpty(mark) || !string.IsNullOrEmpty(way.Surface) || way.Nodes == null || way.Nodes.Count < 2) return null;
            int n = way.Nodes.Count;
            var list = new List<float2>(1);
            if (mark == "1") { list.Add(new float2(float.NegativeInfinity, float.PositiveInfinity)); return list; }
            var s = new float[n];
            for (int i = 1; i < n; i++) s[i] = s[i - 1] + (float)math.distance(new double2(way.Nodes[i].E, way.Nodes[i].N), new double2(way.Nodes[i - 1].E, way.Nodes[i - 1].N));
            foreach (var part in mark.Split(','))
            {
                var ij = part.Split('-');
                if (ij.Length != 2 || !int.TryParse(ij[0], NumberStyles.None, CultureInfo.InvariantCulture, out int i) || !int.TryParse(ij[1], NumberStyles.None, CultureInfo.InvariantCulture, out int j) || i >= j || j >= n) continue;
                list.Add(new float2(i == 0 ? float.NegativeInfinity : s[i], j == n - 1 ? float.PositiveInfinity : s[j]));
            }
            return list.Count > 0 ? list : null;
        }

        /// <summary>Is the station on one of the stretches? The junction it begins at keeps the road's own surface.</summary>
        public static bool At(List<float2> stretches, float s)
        {
            if (stretches != null) foreach (var r in stretches) if (s > r.x + 0.01f && s < r.y - 0.01f) return true;
            return false;
        }
    }
}
