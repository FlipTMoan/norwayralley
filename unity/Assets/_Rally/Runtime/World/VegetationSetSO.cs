using UnityEngine;

namespace Rally.World
{
    /// <summary>
    /// The tree prototypes the scatter draws, one per species, assigned in the editor (fields only).
    /// Index order is fixed because the scatter writes it into every instance:
    ///   0 spruce, 1 pine, 2 birch, 3 mountain birch (fjellbjørk, near the tree line), 4 shrub (above it), 5 broadleaf (aspen,
    ///   grey alder, rowan and garden trees, 2026-12-12), since 2026-12-26 on phones and in cemeteries only; 6 to 15 the kinds of 2026-12-26 (TreeKinds, TreeHabitat): silver birch, aspen,
    ///   rowan, goat willow, grey alder, oak, ash, maple, the mountain's narrow spruce, the bog's and coast's twisted pine. Phones draw the first six only, and the others' art is a file they do not fetch (TreeKindsSO).
    /// Each prototype has three LOD meshes and a billboard impostor for LOD 3 (Editor/TreeBuilder generates all of
    /// them, with their own LOD distances); the materials use Rally/Tree (wind, per-instance tint and snow) — see
    /// unity/README-world.md.
    /// </summary>
    [CreateAssetMenu(menuName = "Rally/Vegetation Set", fileName = "VegetationSet")]
    public sealed class VegetationSetSO : ScriptableObject
    {
        [System.Serializable]
        public sealed class Prototype
        {
            public string Name = "spruce";
            [Tooltip("LOD 0 (near), 1, 2 meshes; the kinds after the first six have 0 and 1 only")] public Mesh[] Lods = new Mesh[3];
            public Material Material;
            [Tooltip("Width and height in metres at scale 1 of its picture in the far trees' atlas")] public Vector2 Far;
            [Tooltip("Trunk collision radius in metres at scale 1")] public float TrunkRadius = 0.25f;
            [Tooltip("Height in metres at scale 1")] public float Height = 14f;
            [Tooltip("Random scale range (stream.js treeGeometries scale)")] public Vector2 ScaleRange = new Vector2(0.8f, 1.3f);
            [Tooltip("Per-species LOD switches (x LOD0→1, y 1→2, z 2→impostor) and draw distance (w), metres; 0 = the set's LodDistances / the renderer's draw distance. A 1.4 m shrub needs neither the near detail nor the far range of a 22 m spruce")]
            public Vector4 LodDistances;
        }

        public const int SpeciesCount = 16, FirstKinds = 6;
        public const int Spruce = 0, Pine = 1, Birch = 2, MountainBirch = 3, Shrub = 4, Broadleaf = 5;
        public const int SilverBirch = 6, Aspen = 7, Rowan = 8, GoatWillow = 9, GreyAlder = 10, Oak = 11, Ash = 12, Maple = 13, SpireSpruce = 14, GnarledPine = 15;
        public const int Lods = 4;   // 3 meshes + the far picture

        public Prototype[] Prototypes = new Prototype[SpeciesCount];
        [Tooltip("Far trees of every species in one draw: the atlas of 4 × 4 species (Editor/TreeBuilder) on a camera-facing quad of 1 × 1 m")] public Material FarMaterial;
        public Mesh FarQuad;
        [Tooltip("LOD switch distances in metres: LOD0 below x, LOD1 below y, LOD2 below z, the far picture beyond up to the draw distance")]
        public Vector3 LodDistances = new Vector3(60, 180, 450);
        [Tooltip("Shadows only from LOD 0 and 1 (near trees)")] public bool FarShadows = false;

        /// <summary>How far a tree of a height sways at its top (m).</summary>
        public static float Wind(float height) => height > 10f ? 0.35f : 0.12f;

        /// <summary>The far trees' pictures on their material: four species a row, <paramref name="rows"/> rows (2 for the first six, 4 for all), 4 × 4 views each (Tree.shader _ImpostorFrames).</summary>
        public static void FarAtlas(Material m, Texture2D albedo, Texture2D normals, int rows)
        {
            m.SetTexture("_ImpostorMap", albedo); m.SetTexture("_ImpostorNormal", normals); m.SetVector("_ImpostorFrames", new Vector4(4, 4, 16, rows));
        }

        /// <summary>LOD switches (xyz) and draw distance (w) of a prototype, falling back to the set and <paramref name="drawDistance"/>.</summary>
        public Vector4 LodFor(int prototype, float drawDistance)
        {
            var p = Prototypes != null && prototype < Prototypes.Length ? Prototypes[prototype] : null;
            var d = p != null ? p.LodDistances : Vector4.zero;
            return new Vector4(d.x > 0 ? d.x : LodDistances.x, d.y > 0 ? d.y : LodDistances.y, d.z > 0 ? d.z : LodDistances.z,
                               d.w > 0 ? Mathf.Min(d.w, drawDistance) : drawDistance);
        }
    }
}
