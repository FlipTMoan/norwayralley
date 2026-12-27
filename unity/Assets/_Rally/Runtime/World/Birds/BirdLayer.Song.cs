using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>
    /// The birds one could hear (BirdChoir): the placed groups themselves, drawn or not, the eagles drawn, and their unseen fellows. The placed birds are those one sees from
    /// a car: by a farm road near Hamar in May 14 groups with a voice to the km², so less than one is in hearing on average and at nearly half the stops none; real fields and woods have many more singers in the leaves. So the small birds
    /// of a cell are planned once more by the same rules (its place, day and season), <see cref="UnseenShare"/> times as many, and only of the species that are placed near by.
    /// </summary>
    public sealed partial class BirdLayer
    {
        /// <summary>Only the small birds' voices (heard to at most this far, m) come from the leaves: a crane or a crow is seen.</summary>
        public const float UnseenM = 250f;
        /// <summary>Heard for each one seen.</summary>
        public const float UnseenShare = 4f;
        readonly HashSet<BirdSpecies> placed = new HashSet<BirdSpecies>();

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
                    if (BirdRules.Unit(BirdRules.Hash(g.G.Seed, 31)) >= BirdSong.Among(cell.Site.HousesAround, cell.Site.BuiltShare)) continue;   // silent among the houses
                    var v = BirdSong.Voice(g.G.Species);
                    if (v.Range <= 0f || !BirdSong.Awake(v.Hours, g.G, lastTime) || !BirdRules.Kept(g.G, Share)) continue;
                    int k = (int)((g.G.Seed >> 20) % (ulong)g.M.Length);
                    if (!PoseMember(g, ref g.M[k], t, out var pos, out _, out _)) continue;
                    float d = math.distance(pos, ear);
                    if (d < v.Range) into.Add(new Singer { Species = g.G.Species, Count = g.M.Length, Seed = g.G.Seed, Pos = pos, Distance = d, G = g, K = k });
                }
            placed.Clear();
            foreach (var cell in cells.Values) foreach (var g in cell.Groups) placed.Add(g.G.Species);
            var here = FloatingOrigin.ToUtm(ear);
            // In the chorus of April and May every wood and garden is full: all the cell's own species sing, not only those one sees near by (a farm road at dawn on 5 May had two birds in hearing).
            float chorus = BirdSong.Chorus(lastTime), more = math.lerp(1f / BirdSong.ChorusMore, 1f, chorus);
            long cx = CellOf(here.E, BirdRules.Cell), cy = CellOf(here.N, BirdRules.Cell);
            for (int j = -2; j <= 2; j++)
                for (int i = -2; i <= 2; i++)
                {
                    if (!cells.TryGetValue(Key(cx + i, cy + j), out var cell)) continue;
                    if (cell.Unseen == null) BirdRules.PlanCell(cell.Cx + (1L << 20), cell.Cy, cell.Site, date, UnseenShare * BirdSong.ChorusMore * math.min(1f, Density), cell.Unseen = new List<BirdGroup>());   // seeds of their own
                    float among = more * BirdSong.Among(cell.Site.HousesAround, cell.Site.BuiltShare);
                    foreach (var g in cell.Unseen)
                    {
                        if (BirdRules.Unit(BirdRules.Hash(g.Seed, 29)) >= among) continue;   // all of them in the dawn chorus only
                        var v = BirdSong.Voice(g.Species);
                        if (v.Range <= 0f || v.Range > UnseenM || (g.Mode != BirdMode.Perched && g.Mode != BirdMode.Ground) || !(placed.Contains(g.Species) || (chorus > 0.3f && v.From > 0)) || !BirdSong.Awake(v.Hours, g, lastTime)) continue;
                        // The thrushes, the robin and their like open the chorus: before the sun they are the strongest, so each has two neighbours singing against it.
                        int voices = v.Hours == BirdHours.Early && v.From > 0 && chorus > 0.3f ? 3 : 1;
                        for (int n = 0; n < voices; n++)
                        {
                            ulong seed = n == 0 ? g.Seed : BirdRules.Hash(g.Seed, 40UL + (ulong)n);
                            double u = n == 0 ? g.U : BirdRules.Unit(BirdRules.Hash(seed, 1)), w = n == 0 ? g.V : BirdRules.Unit(BirdRules.Hash(seed, 2));
                            var p = new Utm33((cell.Cx + u) * BirdRules.Cell, (cell.Cy + w) * BirdRules.Cell);
                            float d = (float)math.distance(new double2(p.E, p.N), new double2(here.E, here.N)), y = d < v.Range ? world.Natural(p) : float.NaN;
                            if (float.IsNaN(y) || world.Wet(p)) continue;
                            var pos = FloatingOrigin.ToWorld(p, y + 4f);
                            if ((d = math.distance(pos, ear)) < v.Range) into.Add(new Singer { Species = g.Species, Count = 1, Seed = seed, Pos = pos, Distance = d });
                        }
                    }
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
