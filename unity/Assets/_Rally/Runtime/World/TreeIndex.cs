using System.Collections.Generic;
using Rally.Core;
using Unity.Collections;
using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>A tree the car can hit: position in EPSG:25833, trunk radius and height at its scale.</summary>
    public struct TreeHit
    {
        public double2 Position;
        public float GroundY, Radius, Height;
        public byte Species;
    }

    /// <summary>
    /// CPU copy of every live tile's trees in 32 m buckets, because the trees are indirect-drawn with no
    /// GameObject and the car still has to hit them. Bucket keys are (floor(E/32), floor(N/32)); tiles
    /// are 2048 m so a bucket never straddles two tiles and RemoveTile can drop whole keys.
    /// Queries are allocation-free (NativeParallelMultiHashMap iteration into a caller-owned list).
    /// </summary>
    public sealed class TreeIndex : System.IDisposable
    {
        public const float BucketM = 32f;
        /// <summary>A tree as it is kept: 16 bytes, its place within the bucket to half a millimetre (<see cref="TreeHit"/> has 40: 6 MB for 86 000 trees).</summary>
        struct Kept
        {
            ushort x, z; half radius, height; float groundY; uint species;
            public Kept(in TreeHit h, int2 b)
            {
                x = (ushort)math.clamp((int)math.round((h.Position.x / BucketM - b.x) * 65535.0), 0, 65535); z = (ushort)math.clamp((int)math.round((h.Position.y / BucketM - b.y) * 65535.0), 0, 65535);
                radius = new half(h.Radius); height = new half(h.Height); groundY = h.GroundY; species = h.Species;
            }
            public TreeHit At(int2 b) => new TreeHit { Position = new double2((b.x + x / 65535.0) * BucketM, (b.y + z / 65535.0) * BucketM), GroundY = groundY, Radius = radius, Height = height, Species = (byte)species };
        }
        NativeParallelMultiHashMap<int2, Kept> map = new NativeParallelMultiHashMap<int2, Kept>(32768, Allocator.Persistent);   // doubles when full
        /// <summary>The dense wood near the car (VegetationRenderer.Near.cs), apart from the tiles' trees: a block of 128 m comes and goes on its own.</summary>
        NativeParallelMultiHashMap<int2, Kept> near = new NativeParallelMultiHashMap<int2, Kept>(16384, Allocator.Persistent);
        readonly Dictionary<TileKey, List<int2>> keysByTile = new Dictionary<TileKey, List<int2>>();
        readonly HashSet<int2> seen = new HashSet<int2>();

        public int Count => map.Count();
        public int NearCount => near.Count();
        /// <summary>A tile's trees were added (the verge plants keep clear of the trunks: VergeLayer rebuilds its cells there).</summary>
        public event System.Action<TileKey> TileAdded;

        public void AddTile(TileKey key, Utm33 origin, NativeArray<TreeInstance> instances, int count, VegetationSetSO set)
        {
            RemoveTile(key);
            var keys = new List<int2>();
            seen.Clear();
            for (int i = 0; i < count; i++)
            {
                var hit = Hit(origin, instances[i], set);
                var b = new int2((int)math.floor(hit.Position.x / BucketM), (int)math.floor(hit.Position.y / BucketM));
                if (seen.Add(b)) keys.Add(b);
                map.Add(b, new Kept(hit, b));
            }
            keysByTile[key] = keys;
            TileAdded?.Invoke(key);
        }

        static TreeHit Hit(Utm33 origin, in TreeInstance t, VegetationSetSO set)
        {
            int own = (int)t.Species, drawn = set != null && own >= set.Prototypes.Length ? TreeKinds.Nearest[own] : own;   // (phones: the substitute's trunk, at the kind's height)
            var proto = set != null && drawn < set.Prototypes.Length ? set.Prototypes[drawn] : null; float taller = drawn == own ? 1f : TreeKinds.Taller(own);
            return new TreeHit
            {
                Position = new double2(origin.E + t.Pos.x, origin.N + t.Pos.z), GroundY = t.Pos.y,
                Radius = (proto != null ? proto.TrunkRadius : 0.25f) * taller * t.Scale, Height = (proto != null ? proto.Height : 12f) * taller * t.Scale, Species = (byte)t.Species,
            };
        }

        /// <summary>The trees of a near block, in the square of <paramref name="blockM"/> metres from (E, N) on; those it had before go. Places without a tree have scale 0. <paramref name="tell"/> false: a block left behind;
        /// its grass stays as it is (built again just before it goes, until 2027-01-01), and comes the block back, its trees stand where they stood.</summary>
        public void SetNear(int2 block, float blockM, Utm33 origin, NativeArray<TreeInstance> instances, int count, VegetationSetSO set, bool tell = true)
        {
            int n = (int)math.round(blockM / BucketM); var first = block * n;
            // Told on is only where trees went or came, in whole buckets: every block was, also in town with no tree before or after, and the grass and bushes there were built a second time (the grass by
            // the road took 15 % longer with the dense wood; 2026-12-31).
            int2 lo = int.MaxValue, hi = int.MinValue;
            for (int j = 0; j < n; j++) for (int i = 0; i < n; i++) { var b = first + new int2(i, j); if (near.ContainsKey(b)) { near.Remove(b); lo = math.min(lo, b); hi = math.max(hi, b); } }
            for (int i = 0; i < count; i++)
            {
                if (instances[i].Scale <= 0f) continue;
                var hit = Hit(origin, instances[i], set);
                var b = math.clamp(new int2((int)math.floor(hit.Position.x / BucketM), (int)math.floor(hit.Position.y / BucketM)), first, first + n - 1);
                near.Add(b, new Kept(hit, b)); lo = math.min(lo, b); hi = math.max(hi, b);
            }
            if (tell && hi.x >= lo.x) NearChanged?.Invoke(new Bounds25833(lo.x * (double)BucketM, lo.y * (double)BucketM, (hi.x + 1) * (double)BucketM, (hi.y + 1) * (double)BucketM));
        }
        /// <summary>A near block's trees changed (the verge plants keep clear of the trunks; mostly far outside their reach).</summary>
        public event System.Action<Bounds25833> NearChanged;

        public void RemoveTile(TileKey key)
        {
            if (!keysByTile.TryGetValue(key, out var keys)) return;
            foreach (var b in keys) map.Remove(b);
            keysByTile.Remove(key);
        }

        /// <summary>Every tree within <paramref name="radius"/> of a world XZ, appended to <paramref name="result"/>.</summary>
        public void Query(float2 worldXZ, float radius, NativeList<TreeHit> result)
        {
            var p = FloatingOrigin.ToUtm(worldXZ);
            double r2 = (double)radius * radius;
            int i0 = (int)math.floor((p.E - radius) / BucketM), i1 = (int)math.floor((p.E + radius) / BucketM);
            int j0 = (int)math.floor((p.N - radius) / BucketM), j1 = (int)math.floor((p.N + radius) / BucketM);
            for (int j = j0; j <= j1; j++)
                for (int i = i0; i <= i1; i++)
                {
                    var b = new int2(i, j);
                    Add(map, b, p, r2, result); Add(near, b, p, r2, result);
                }
        }

        static void Add(in NativeParallelMultiHashMap<int2, Kept> from, int2 b, Utm33 p, double r2, NativeList<TreeHit> result)
        {
            if (!from.TryGetFirstValue(b, out var kept, out var it)) return;
            do
            {
                var hit = kept.At(b);
                double dx = hit.Position.x - p.E, dy = hit.Position.y - p.N;
                if (dx * dx + dy * dy <= r2) result.Add(hit);
            } while (from.TryGetNextValue(out kept, ref it));
        }

        public void Dispose() { if (map.IsCreated) { map.Dispose(); near.Dispose(); } }
    }
}
