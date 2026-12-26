using Rally.Core;
using Rally.Geo;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.World
{
    /// <summary>
    /// Tree variety without more meshes (tasks/plan_20261212_trees.md): every tree takes its own shape in Rally/Tree's vertex
    /// stage from a hash of where it stands (fixed in UTM, so it survives a rebase and is the same on the GPU and WebGL 2 paths
    /// and in the shadow map), within a per-species range set on the bucket materials by <see cref="VegetationRenderer"/>:
    /// height and crown width, a one-sided crown with a lean toward its open side, branch droop on the flexible tips, and for
    /// pines the old tree's tall bare stem under a flat, compressed crown (or a young pine's lower, taller crown). Also where the
    /// broadleaf prototype (aspen, grey alder, rowan; garden trees) grows, by the bioclimatic zone. Pure; Tree.shader
    /// (<c>TreeShape</c>) is the twin of <see cref="Remap"/>.
    /// </summary>
    public static class TreeVariety
    {
        /// <summary>One species' ranges (Rally/Tree _TreeShape, _TreeShape2, _TreeShape3).</summary>
        public struct Shape
        {
            /// <summary>Height ± this share; crown width ± this share; one-sided crown (the open side reaches out by up to this share);
            /// branch droop (metres at a 4 m reach, on the flexible tips).</summary>
            public float HeightVar, WidthVar, OneSided, Droop;
            /// <summary>Lean at the top as a share of the height; the crown base (share of the mesh height, pines); the bare stem's
            /// stretch and the crown's compression at their most (old pines; young ones go the other way by 40 %).</summary>
            public float Lean, CrownBase, Stretch, Flatten;
            /// <summary>Share of leaf clusters a birch may lack (airy crowns, per tree up to this); autumn red share (broadleaf: aspen, rowan).</summary>
            public float Airy, AutumnRed;
            /// <summary>Small trees wider for their height: crown width × scale^−this (1 to 2; ForestCover.Width), and how much wider far
            /// crowns are drawn (this share more from 700 m, none under 150 m: the woods are thinned out there, TreeLod.Keep, and still close on a hillside).</summary>
            public float Spread, Far;
            public Vector4 A => new Vector4(HeightVar, WidthVar, OneSided, Droop);
            public Vector4 B => new Vector4(Lean, CrownBase, Stretch, Flatten);
            public Vector4 C => new Vector4(Airy, AutumnRed, Spread, Far);
        }

        /// <summary>
        /// Per prototype (<see cref="VegetationSetSO"/> order). Spruce: narrow to broad, the hanging-branch (kamgran) droop on some;
        /// pine: the widest spread and the bare-stem / flat-top form; birch: airy, a little hanging on some, leaning; mountain birch
        /// and shrub: low and wide or tall and thin; broadleaf: round to oval, one-sided.
        /// </summary>
        public static readonly Shape[] Shapes =
        {
            new Shape { HeightVar = 0.16f, WidthVar = 0.22f, OneSided = 0.25f, Droop = 0.7f, Lean = 0.015f, Spread = 0.35f, Far = 0.7f },                                        // spruce
            new Shape { HeightVar = 0.12f, WidthVar = 0.25f, OneSided = 0.35f, Lean = 0.04f, CrownBase = 0.62f, Stretch = 0.32f, Flatten = 0.32f, Spread = 0.2f, Far = 0.6f },  // pine
            new Shape { HeightVar = 0.15f, WidthVar = 0.25f, OneSided = 0.3f, Droop = 0.45f, Lean = 0.05f, Airy = 0.3f, Spread = 0.3f, Far = 0.7f },                            // birch
            new Shape { HeightVar = 0.22f, WidthVar = 0.3f, OneSided = 0.35f, Droop = 0.2f, Lean = 0.08f, Airy = 0.2f, Spread = 0.5f, Far = 0.7f },                             // mountain birch
            new Shape { HeightVar = 0.25f, WidthVar = 0.3f, OneSided = 0.2f },                                                                       // shrub
            new Shape { HeightVar = 0.15f, WidthVar = 0.3f, OneSided = 0.3f, Droop = 0.25f, Lean = 0.03f, Airy = 0.1f, AutumnRed = 0.85f, Spread = 0.2f, Far = 0.6f },          // broadleaf
            new Shape { HeightVar = 0.14f, WidthVar = 0.22f, OneSided = 0.25f, Droop = 0.5f, Lean = 0.04f, Airy = 0.12f, Spread = 0.3f, Far = 0.6f },                           // silver birch
            new Shape { HeightVar = 0.14f, WidthVar = 0.2f, OneSided = 0.2f, Lean = 0.03f, Airy = 0.1f, AutumnRed = 0.35f, Spread = 0.25f, Far = 0.6f },                        // aspen
            new Shape { HeightVar = 0.2f, WidthVar = 0.28f, OneSided = 0.35f, Droop = 0.15f, Lean = 0.06f, Airy = 0.1f, AutumnRed = 0.9f, Spread = 0.3f, Far = 0.5f },          // rowan
            new Shape { HeightVar = 0.22f, WidthVar = 0.3f, OneSided = 0.4f, Lean = 0.06f, Airy = 0.12f, Spread = 0.3f, Far = 0.5f },                                           // goat willow
            new Shape { HeightVar = 0.16f, WidthVar = 0.25f, OneSided = 0.25f, Lean = 0.05f, Airy = 0.05f, Spread = 0.35f, Far = 0.6f },                                        // grey alder
            new Shape { HeightVar = 0.12f, WidthVar = 0.25f, OneSided = 0.35f, Lean = 0.02f, Airy = 0.05f, Spread = 0.15f, Far = 0.3f },                                        // oak
            new Shape { HeightVar = 0.14f, WidthVar = 0.2f, OneSided = 0.3f, Lean = 0.02f, Airy = 0.25f, Spread = 0.25f, Far = 0.5f },                                          // ash
            new Shape { HeightVar = 0.14f, WidthVar = 0.22f, OneSided = 0.2f, Lean = 0.02f, Airy = 0.05f, AutumnRed = 0.3f, Spread = 0.2f, Far = 0.4f },                        // maple
            new Shape { HeightVar = 0.2f, WidthVar = 0.25f, OneSided = 0.2f, Droop = 0.15f, Lean = 0.02f, Spread = 0.3f, Far = 0.7f },                                          // mountain spruce
            new Shape { HeightVar = 0.25f, WidthVar = 0.3f, OneSided = 0.3f, Lean = 0.12f, Spread = 0.2f, Far = 0.4f },                                                         // twisted pine
        };

        /// <summary>Tallest a tree of a prototype gets over its mesh height × scale (the cull boxes must hold it).</summary>
        public static float MaxHeightFactor(int prototype)
        {
            var s = Shapes[prototype];
            return (1 + s.HeightVar) * Remap(1f, s.CrownBase, s.Stretch, s.Flatten);
        }

        /// <summary>
        /// The pine's height remap at height share <paramref name="y"/> (0 foot … 1 top): below the crown base the stem stretches by
        /// <paramref name="stretch"/>, above it the crown is compressed by <paramref name="flatten"/> (both × the tree's own 0..1 age
        /// in the shader, negative for a young pine). Continuous at the base, monotone while both are &gt; −1. No crown base: identity.
        /// </summary>
        public static float Remap(float y, float crownBase, float stretch, float flatten)
        {
            if (crownBase <= 0) return y;
            return y < crownBase ? y * (1 + stretch) : crownBase * (1 + stretch) + (y - crownBase) * (1 - flatten);
        }

        /// <summary>A tree's age for the pine form: −0.4 (young: a lower, taller crown) … 1 (old: the bare stem and flat top).</summary>
        public static float Age(float hash) => math.lerp(-0.4f, 1f, hash);

        /// <summary>
        /// Share of deciduous stands that are broadleaf (aspen, grey alder, rowan) rather than birch, by bioclimatic zone:
        /// boreonemoral 45 %, south boreal 35 %, middle boreal 22 %, north boreal 10 %, none above the forest (low alpine and up,
        /// where birch is the only tree). Not mapped (sea, Sweden): from the latitude, as the zones run.
        /// </summary>
        public static float BroadleafShare(BioZone zone, double latitude)
        {
            switch (zone)
            {
                case BioZone.BN: return 0.45f;
                case BioZone.SB: return 0.35f;
                case BioZone.MB: return 0.22f;
                case BioZone.NB: return 0.10f;
                case BioZone.LA: case BioZone.MA: case BioZone.HA: return 0f;
                default: return math.clamp(0.45f - 0.04f * (float)(latitude - 59.0), 0.05f, 0.45f);
            }
        }

        /// <summary>The tile's broadleaf share at its centre (TileWorld.SetClimate).</summary>
        public static float BroadleafShareAt(Utm33 p, double latitude)
        {
            Bioclimate.At(p, out var zone, out _);
            return BroadleafShare(zone, latitude);
        }

        /// <summary>Garden trees in residential land: broadleaf at least this share of the deciduous ones (maple, lime, rowan, cherry).</summary>
        public const float ResidentialBroadleaf = 0.7f;
        /// <summary>Rowan under conifers: this × the tile's share of the conifers become a broadleaf (rowan) tree.</summary>
        public const float Understorey = 0.12f;
        /// <summary>Birches gather toward a clump centre in their 16 m cell by this share of the way (groups of 2–4), less under a closed crown (× 1 − 0.6 crown: a dense wood has no gaps between its groups).</summary>
        public const float BirchClump = 0.7f;

        /// <summary>
        /// The broadleaf rule after <see cref="ScatterJob.Prototype"/> (Scatter.compute has the same lines): a birch in a deciduous
        /// or mixed stand becomes broadleaf with the tile's <paramref name="share"/> (residential: at least
        /// <see cref="ResidentialBroadleaf"/>), a spruce or pine with <see cref="Understorey"/> × share. Mountain birch, shrubs and
        /// bog pines stay. <paramref name="r"/> is the tree's own 0..1 draw.
        /// </summary>
        public static int Broadleaf(int proto, uint cls, float share, float r)
        {
            if (share <= 0f) return proto;
            if (proto == VegetationSetSO.Birch)
                return r < (cls == LandcoverSplat.Residential ? math.max(share, ResidentialBroadleaf) : share) ? VegetationSetSO.Broadleaf : proto;
            if ((proto == VegetationSetSO.Spruce || proto == VegetationSetSO.Pine) && cls != LandcoverSplat.Wetland)
                return r < share * Understorey ? VegetationSetSO.Broadleaf : proto;
            return proto;
        }
    }
}
