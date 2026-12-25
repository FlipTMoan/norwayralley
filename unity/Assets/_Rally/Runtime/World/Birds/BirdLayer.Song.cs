using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>The birds one could hear (BirdChoir): the placed groups themselves, drawn or not, and the eagles drawn.</summary>
    public sealed partial class BirdLayer
    {
        /// <summary>A bird with a voice near the ear: one of its group.</summary>
        public struct Singer
        {
            public BirdSpecies Species;
            public int Count;
            public ulong Seed;
            public float3 Pos;
            public float Distance;
            internal Group G; internal int K;
        }

        /// <summary>Fills <paramref name="into"/> with the groups that are awake and within their voice's range of the ear (world space) at the last drawn moment.</summary>
        public void Singers(float3 ear, List<Singer> into)
        {
            into.Clear();
            if (!dateSet) return;
            float t = (float)(lastSeconds % 100000.0);
            foreach (var cell in cells.Values)
                foreach (var g in cell.Groups)
                {
                    var v = BirdSong.Voice(g.G.Species);
                    if (v.Range <= 0f || !BirdSong.Awake(v.Hours, g.G, lastTime) || !BirdRules.Kept(g.G, Share)) continue;
                    int k = (int)((g.G.Seed >> 20) % (ulong)g.M.Length);
                    if (!PoseMember(g, ref g.M[k], t, out var pos, out _, out _)) continue;
                    float d = math.distance(pos, ear);
                    if (d < v.Range) into.Add(new Singer { Species = g.G.Species, Count = g.M.Length, Seed = g.G.Seed, Pos = pos, Distance = d, G = g, K = k });
                }
            for (int i = 0; i < EaglesDrawn.Count; i++)
            {
                float d = math.distance(EaglesDrawn[i], ear), range = BirdSong.Voice(eagleKinds[i]).Range;
                if (d < range) into.Add(new Singer { Species = eagleKinds[i], Count = 1, Seed = 977UL + (ulong)i, Pos = EaglesDrawn[i], Distance = d });
            }
        }

        /// <summary>Where the bird is now (it flies on while it calls).</summary>
        public float3 Where(in Singer s) => s.G != null && PoseMember(s.G, ref s.G.M[s.K], (float)(lastSeconds % 100000.0), out var pos, out _, out _) ? pos : s.Pos;
    }
}
