using Rally.Core;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.World
{
    /// <summary>
    /// Where the plants of the mountain come down to the shore (owner 2026-12-26: "in the north the alpine flora goes down to sealevel, not so many flowers and lush grass"): an 8 km grid from 65.7° N
    /// of how far the plants' line is lowered from the latitude's tree line (<see cref="LandcoverSplat.TreeLine"/>, 300 m at the least) to <see cref="Sea"/>. Baked from the wood on the low ground
    /// (SR16) and the climate zones by unity/Tools/bake_heathline.py: 1 at Vardø and Nordkapp, about a half on Senja's outer side, 0 at Tromsø, in Tana and Målselv and everywhere further south.
    /// The ground's colour near and far, the verge, the shrub belt and the trees all go by it, between nodes in straight lines, so nothing changes at an edge. Farms, houses, birds and snow poles keep
    /// the latitude's line (TerrainTile.TreeLine). TerrainGround.hlsl RallyHeathShare is the twin.
    /// </summary>
    public static class HeathLine
    {
        public const double X0 = 296000, Y0 = 7288000, Node = 8000;
        public const int Cols = 104, Rows = 83;
        /// <summary>The plants' line where the share is 1 (m): so far under the sea that all ground is heath, whatever the edge's noise.</summary>
        public const float Sea = -150f;

        static byte[] data;
        static bool tried;
        public static byte[] Data
        {
            get
            {
                if (tried) return data;
                tried = true;
                var asset = Resources.Load<TextAsset>("heathline");
                if (asset != null && asset.bytes.Length == Cols * Rows) data = asset.bytes;
                if (asset != null) Resources.UnloadAsset(asset);
                return data;
            }
        }

        static float At(byte[] grid, int c, int r) => grid[math.clamp(r, 0, Rows - 1) * Cols + math.clamp(c, 0, Cols - 1)] / 255f;

        /// <summary>0..1 at a place.</summary>
        public static float Share(Utm33 p) => Share(Data, p);
        public static float Share(byte[] grid, Utm33 p)
        {
            if (grid == null || p.N <= Y0) return 0f;
            double x = math.max(0, (p.E - X0) / Node), y = (p.N - Y0) / Node;
            int c = (int)x, r = (int)y; float tx = (float)(x - c), ty = (float)(y - r);
            return math.lerp(math.lerp(At(grid, c, r), At(grid, c + 1, r), tx), math.lerp(At(grid, c, r + 1), At(grid, c + 1, r + 1), tx), ty);
        }

        /// <summary>The line the wood and the heath go by: the latitude's tree line, lowered by the share.</summary>
        public static float Line(float treeLine, float share) => share > 0f ? math.lerp(treeLine, Sea, share) : treeLine;   // (an unknown line is infinite)

        /// <summary>
        /// 0..0.9: how much of the open grass at height <paramref name="h"/> is heath (LeafSeason.hlsl RallyAlpine, line for line; <paramref name="noise"/> 0..1 moves the edge ±60 m,
        /// <paramref name="fresh"/> = _GrassFresh, 0.8 in the north).
        /// </summary>
        public static float Alpine(float h, float treeLine, float share, float noise, float fresh = 0.8f)
        {
            float edge = math.lerp(treeLine - 250f * fresh, Sea, share);
            return 0.9f * math.smoothstep(math.min(0.55f * edge, edge - 63f), edge + 40f, h + (noise - 0.5f) * 120f);
        }

        /// <summary>The nodes round a place for the shaders: 8 × 8 values (rows south to north, four to a vector) from (<paramref name="col"/>, <paramref name="row"/>). False: all 0, the shaders skip it.</summary>
        public static bool Window(Utm33 focus, Vector4[] nodes, out int col, out int row)
        {
            col = (int)math.floor((focus.E - X0) / Node) - 3; row = (int)math.floor((focus.N - Y0) / Node) - 3;
            var grid = Data; bool any = false;
            for (int k = 0; k < 64; k++)
            {
                int c = col + k % 8, r = row + k / 8;
                float v = grid == null || r < 0 ? 0f : At(grid, c, r);
                nodes[k >> 2][k & 3] = v; any |= v > 0f;
            }
            return any;
        }
    }
}
