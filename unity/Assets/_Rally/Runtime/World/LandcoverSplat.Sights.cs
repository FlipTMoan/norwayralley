using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Unity.Collections;
using Unity.Mathematics;

namespace Rally.World
{
    public static partial class LandcoverSplat
    {
        /// <summary>The leaf-hint value that marks a lookout's cell (no trees; <see cref="ClearLookout"/>). OSM leaf hints are 0..2.</summary>
        public const byte ClearMark = 3;
        /// <summary>A landmark's gravel square (<see cref="LandmarkSpec.Square"/>): no trees, gravel all over.</summary>
        public const byte SquareMark = 4;
        /// <summary>Priorities of the sights' cover over the OSM polygons': a cliff's rock band beats fields and forest (not water or glaciers), a lookout's core beats all but water.</summary>
        const byte CliffPri = 8, LookoutPri = 10;

        /// <summary>
        /// The OSM sights onto the cover cells (tasks/plan_20261214_osm_features.md, item 1 and 2): cells within
        /// <see cref="SightRules.CliffBandM"/> of a <c>natural=cliff</c> line become bare rock; at a <c>tourism=viewpoint</c> the cells
        /// within <see cref="SightRules.ViewCoreM"/> become built-up (gravel ground, mown verges) and those within
        /// <see cref="SightRules.ViewClearM"/> are marked <see cref="ClearMark"/>: no trees, so the view stays open (report item 9).
        /// Water stays water.
        /// </summary>
        public static void RasterizeSights(List<Sight> sights, Utm33 origin, float cell, int res, NativeArray<byte> cls, NativeArray<byte> pri, NativeArray<byte> leaf)
        {
            if (sights == null) return;
            foreach (var s in sights)
            {
                if (s.Kind == SightKind.Cliff)
                {
                    for (int n = 1; n < s.Points.Count; n++)
                    {
                        float2 a = Local(s.Points[n - 1], origin), b = Local(s.Points[n], origin);
                        Stamp(math.min(a, b) - SightRules.CliffBandM, math.max(a, b) + SightRules.CliffBandM, cell, res, (k, p) =>
                        {
                            if (SegDist(p, a, b) > SightRules.CliffBandM || cls[k] == Water || cls[k] == Glacier || pri[k] >= CliffPri) return;
                            cls[k] = Rock; pri[k] = CliffPri;
                        });
                    }
                }
                else if (s.Kind == SightKind.Viewpoint)
                {
                    float2 c = Local(s.Points[0], origin);
                    Stamp(c - SightRules.ViewClearM, c + SightRules.ViewClearM, cell, res, (k, p) =>
                    {
                        float d = math.distance(p, c);
                        if (d > SightRules.ViewClearM || cls[k] == Water) return;
                        leaf[k] = ClearMark;
                        if (d <= SightRules.ViewCoreM) { cls[k] = Built; pri[k] = LookoutPri; }
                    });
                }
            }
        }

        /// <summary>
        /// The landmarks' gravel squares onto the cover cells: Slottsplassen is a mapped square of 16 000 m², but it lies over a tile's edge, past the reach of the tile's roads, so
        /// Roads/RibbonMesh.Areas leaves it out and the palace stood in a meadow. Mapped lawns in it stay lawns; the record names those too narrow for the cells.
        /// </summary>
        static void RasterizeSquares(Utm33 origin, float cell, int res, NativeArray<byte> cls, NativeArray<byte> pri, NativeArray<byte> leaf)
        {
            const byte SquarePri = 4;   // over woods and town, under mapped grass and water
            foreach (var spec in Landmarks.Squares)
            {
                float2 at = Local(new Utm33(spec.Anchor.x, spec.Anchor.y), origin), lo = float.MaxValue, hi = float.MinValue; var ring = new List<float2>(spec.Square);
                foreach (var q in ring) { lo = math.min(lo, at + q); hi = math.max(hi, at + q); }
                Stamp(lo, hi, cell, res, (k, p) =>
                {
                    if (pri[k] > SquarePri || !Geometry2D.PointInRing(p - at, ring)) return;
                    foreach (var lawn in spec.Lawns)
                        for (int n = 0; n + 1 < lawn.Length; n++)
                            if (SegDist(p - at, lawn[n], lawn[n + 1]) < 4.5f) { cls[k] = Pasture; pri[k] = SquarePri; leaf[k] = ClearMark; return; }
                    cls[k] = Built; pri[k] = SquarePri; leaf[k] = SquareMark;
                });
            }
        }

        /// <summary>The named waterfalls' beds (<see cref="NatureSites.Beds"/>): bare rock, no trees in the water or its spray. Water stays water.</summary>
        static void RasterizeFallBeds(Utm33 origin, float cell, int res, NativeArray<byte> cls, NativeArray<byte> pri, NativeArray<byte> leaf)
        {
            var beds = new List<(Utm33 a, Utm33 b, float half)>();
            NatureSites.Beds(new Bounds25833(origin.E, origin.N, origin.E + cell * res, origin.N + cell * res), beds);
            foreach (var (pa, pb, half) in beds)
            {
                float2 a = Local(pa, origin), b = Local(pb, origin);
                float r = math.max(half, cell * 0.75f);
                Stamp(math.min(a, b) - r, math.max(a, b) + r, cell, res, (k, p) =>
                {
                    if (SegDist(p, a, b) > r || cls[k] == Water) return;
                    leaf[k] = ClearMark;
                    if (pri[k] < CliffPri) { cls[k] = Rock; pri[k] = CliffPri; }
                });
            }
        }

        /// <summary>A lookout's cell after <see cref="Trees"/>: no trees; forest or open land there is drawn as short meadow.</summary>
        public static void ClearLookout(ref byte c, ref int species, ref float crown)
        {
            species = SpeciesNone; crown = 0f;
            if (c == Forest || c == Open || c == Scrub) c = Pasture;
        }

        static float SegDist(float2 p, float2 a, float2 b)
        {
            float2 ab = b - a;
            float t = math.saturate(math.dot(p - a, ab) / math.max(math.dot(ab, ab), 1e-6f));
            return math.distance(p, a + ab * t);
        }

        static float2 Local(Utm33 p, Utm33 origin) => new float2((float)(p.E - origin.E), (float)(p.N - origin.N));

        static void Stamp(float2 lo, float2 hi, float cell, int res, System.Action<int, float2> f)
        {
            int i0 = math.max(0, (int)math.floor(lo.x / cell)), i1 = math.min(res - 1, (int)math.floor(hi.x / cell));
            int j0 = math.max(0, (int)math.floor(lo.y / cell)), j1 = math.min(res - 1, (int)math.floor(hi.y / cell));
            for (int j = j0; j <= j1; j++)
                for (int i = i0; i <= i1; i++)
                    f(j * res + i, new float2((i + 0.5f) * cell, (j + 0.5f) * cell));
        }
    }
}
