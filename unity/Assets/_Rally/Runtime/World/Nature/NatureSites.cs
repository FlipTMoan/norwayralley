using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>
    /// The nature sites with shapes of their own (owner 2026-12-24: "The top 50 tourist destinations should be implemented with nice 3d
    /// rendering"): the named waterfalls (<see cref="Falls"/>, NatureSites.Data.g.cs from bake/bake_nature.py). Pure lookups.
    /// </summary>
    public static partial class NatureSites
    {
        /// <summary>A simple waterfall of the map (World/Sights) this close (m) to a named fall's line is that fall: not drawn twice.</summary>
        public const float SameFallM = 90f;
        /// <summary>Bare rock without trees this far (m) beyond half the water's width.</summary>
        public const float BareM = 7f;

        /// <summary>The named fall that draws the map's waterfall at <paramref name="p"/>, or null.</summary>
        public static FallSpec FallAt(Utm33 p, float within = SameFallM)
        {
            var q = new double2(p.E, p.N);
            foreach (var f in Falls)
            {
                if (math.distance(f.Centre, q) > 3000) continue;
                foreach (var s in f.Strands)
                    for (int i = 1; i < s.Count; i++)
                        if (Distance(q, s.At(i - 1), s.At(i)) <= within) return f;
            }
            return null;
        }

        /// <summary>Distance (m) from <paramref name="p"/> to the segment a–b.</summary>
        public static double Distance(double2 p, double2 a, double2 b)
        {
            var ab = b - a;
            double t = math.saturate(math.dot(p - a, ab) / math.max(math.dot(ab, ab), 1e-9));
            return math.distance(p, a + ab * t);
        }

        /// <summary>The falls' beds in a tile as pieces of bare rock without trees: a segment and its half width (m) each (LandcoverSplat).</summary>
        public static void Beds(Bounds25833 tile, List<(Utm33 a, Utm33 b, float half)> into)
        {
            foreach (var f in Falls)
                foreach (var s in f.Strands)
                    for (int i = 1; i < s.Count; i++)
                    {
                        var a = s.At(i - 1); var b = s.At(i);
                        const double g = 40;
                        if (math.max(a.x, b.x) < tile.MinE - g || math.min(a.x, b.x) > tile.MaxE + g || math.max(a.y, b.y) < tile.MinN - g || math.min(a.y, b.y) > tile.MaxN + g) continue;
                        into.Add((new Utm33(a.x, a.y), new Utm33(b.x, b.y), math.lerp(s.Top, s.Foot, i / (float)(s.Count - 1)) / 2 + BareM));
                    }
        }
    }
}
