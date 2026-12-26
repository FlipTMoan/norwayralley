using System.Collections.Generic;
using System.Globalization;
using Rally.Core;
using Rally.Geo;
using Unity.Mathematics;

namespace Rally.Roads
{
    /// <summary>
    /// Small roads that are gravel although the map does not say so (owner 2026-12-26: "Dead en short roads(less than 500m) should be gravel"; "in cities and such asphalt is fine, but it seems to
    /// me that on the country side too many small roads are asphalt"). Which they are is baked into the map data (bake/bake_surfaces.py, over the whole country at once, so it never depends on
    /// what is loaded): the way's tag <see cref="Tag"/>, "1" for the whole way, else its stretches as "i-j" node numbers with commas between; after each "&lt;" and / or "&gt;" where its start / end meets an asphalt road.
    /// The mark only replaces the asphalt that a way without a surface tag is drawn with by default (<see cref="ProfileGrader.IsPaved"/>): a surface tag and NVDB's registered surface both go
    /// before it. Map data without the mark: as before.
    /// </summary>
    public static class DeadEnds
    {
        public const string Tag = "dead";
        /// <summary>The asphalt of the road it leaves runs on this far (m) into a gravel road's mouth.</summary>
        public const float Apron = 10f;

        /// <summary>A gravel stretch as stations (m along the way's nodes, as <see cref="RoadSample.S"/>; infinite to a whole way's ends), and whether each end meets asphalt.</summary>
        public struct Stretch { public float From, To, Start, End; public bool ApronStart, ApronEnd; }

        /// <summary>The gravel stretches of a way; null: none, or its surface is tagged.</summary>
        public static List<Stretch> Of(RoadWay way)
        {
            string mark = way?.Tags == null ? null : way.Tag(Tag);
            if (string.IsNullOrEmpty(mark) || !string.IsNullOrEmpty(way.Surface) || way.Nodes == null || way.Nodes.Count < 2) return null;
            int n = way.Nodes.Count;
            var s = new float[n];
            for (int i = 1; i < n; i++) s[i] = s[i - 1] + (float)math.distance(new double2(way.Nodes[i].E, way.Nodes[i].N), new double2(way.Nodes[i - 1].E, way.Nodes[i - 1].N));
            var list = new List<Stretch>(1);
            foreach (var part in mark.Split(','))
            {
                var body = part.TrimEnd('<', '>');
                int i = 0, j = n - 1;
                if (body != "1")
                {
                    var ij = body.Split('-');
                    if (ij.Length != 2 || !int.TryParse(ij[0], NumberStyles.None, CultureInfo.InvariantCulture, out i) || !int.TryParse(ij[1], NumberStyles.None, CultureInfo.InvariantCulture, out j) || i >= j || j >= n) continue;
                }
                list.Add(new Stretch
                {
                    From = i == 0 ? float.NegativeInfinity : s[i], To = j == n - 1 ? float.PositiveInfinity : s[j], Start = s[i], End = s[j],
                    ApronStart = part.IndexOf('<') >= 0, ApronEnd = part.IndexOf('>') >= 0,
                });
            }
            return list.Count > 0 ? list : null;
        }

        /// <summary>Is the station on gravel? The junction a stretch begins at keeps the road's own surface.</summary>
        public static bool At(List<Stretch> stretches, float s)
        {
            if (stretches != null) foreach (var r in stretches) if (s > r.From + 0.01f && s < r.To - 0.01f) return true;
            return false;
        }

        /// <summary>Is the station in a mouth, where the asphalt of the other road runs on? Never more than a third of the stretch.</summary>
        public static bool InApron(List<Stretch> stretches, float s)
        {
            if (stretches == null) return false;
            foreach (var r in stretches)
            {
                float reach = math.min(Apron, (r.End - r.Start) / 3f);
                if (r.ApronStart && s <= r.Start + reach + 0.01f && s >= r.Start - 0.01f || r.ApronEnd && s >= r.End - reach - 0.01f && s <= r.End + 0.01f) return true;
            }
            return false;
        }
    }
}
