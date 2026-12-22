using System.Collections.Generic;
using Rally.Core;
using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>
    /// A mapped shop's name sign on a shopfront (tile-local metres): the wall's ends at the fascia's middle height, the wall's outward
    /// normal, the names (one per line of <see cref="Rally.Geo.ShopParse.ShopTag"/>) and the building's OSM id.
    /// </summary>
    public struct ShopFrontSign
    {
        public float3 A, B;
        public float2 Out;
        public string Names;
        /// <summary>The shops' <c>opening_hours</c>, one per line of <see cref="Names"/> (empty: not mapped).</summary>
        public string Hours;
        /// <summary>The shops' OSM <c>brand</c>, one per line of <see cref="Names"/> (empty: not mapped).</summary>
        public string Brands;
        public long Id;
        /// <summary>The fascia's band (m): the sign plate is this tall at most.</summary>
        public float Band;
    }

    public static partial class Buildings
    {
        /// <summary>A wall shorter than this gets no sign (m).</summary>
        public const float ShopSignMinWall = 3f;

        /// <summary>
        /// The wall of <paramref name="ring"/> (CCW, tile-local) a shop sign goes on: the one of at least <see cref="ShopSignMinWall"/> m
        /// whose outward normal points most towards the nearest road within 60 m of the house (each wall's middle to that road), else the
        /// longest; −1 when no wall is long enough.
        /// </summary>
        public static int ShopSignWall(List<float2> ring, Utm33 origin, IRoadQuery roads)
        {
            int best = -1; float bestScore = float.NegativeInfinity;
            var c = Geometry2D.Centroid(ring);
            bool road = roads != null && roads.Nearest(origin + (double2)c, 60, out _);
            for (int i = 0; i < ring.Count; i++)
            {
                float2 a = ring[i], d = ring[(i + 1) % ring.Count], e = d - a;
                float len = math.length(e);
                if (len < ShopSignMinWall) continue;
                float2 outward = new float2(e.y, -e.x) / len, mid = (a + d) / 2;
                float score = len * 0.01f;
                if (road && roads.Nearest(origin + (double2)mid, 80, out var hit))
                {
                    var to = new float2((float)(hit.Point.x - origin.E), (float)(hit.Point.y - origin.N)) - mid;
                    score += math.dot(outward, math.normalizesafe(to)) * 10f - (float)hit.Distance * 0.02f;
                }
                if (score > bestScore) { bestScore = score; best = i; }
            }
            return best;
        }

        /// <summary>The fascia's middle over the ground level (m), as Rally/House draws it: from 0.05 to 0.42 m over the shop window's top.</summary>
        public static float FasciaMid(float eaves, float storey) => math.min(storey + 0.4f, eaves) - 0.45f + 0.235f;

        static void AddShopSign(BuildingSet set, Rally.Geo.Building poly, List<float2> ring, Utm33 origin, IRoadQuery roads, float ground, float eaves, float storey)
        {
            int w = ShopSignWall(ring, origin, roads);
            if (w < 0) return;
            float2 a = ring[w], d = ring[(w + 1) % ring.Count], e = math.normalize(d - a);
            float y = ground + FasciaMid(eaves, storey);
            set.ShopSigns.Add(new ShopFrontSign
            {
                A = new float3(a.x, y, a.y), B = new float3(d.x, y, d.y), Out = new float2(e.y, -e.x),
                Names = poly.Tags[Rally.Geo.ShopParse.ShopTag], Hours = poly.Tags.TryGetValue(Rally.Geo.ShopParse.HoursTag, out var hv) ? hv : null,
                Brands = poly.Tags.TryGetValue(Rally.Geo.ShopParse.BrandTag, out var bv) ? bv : null, Id = poly.Id, Band = 0.37f,
            });
        }
    }
}
