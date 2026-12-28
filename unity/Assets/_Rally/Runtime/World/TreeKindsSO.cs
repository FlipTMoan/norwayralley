using UnityEngine;

namespace Rally.World
{
    /// <summary>
    /// The art of the ten kinds of trees after the first six (VegetationSetSO.SilverBirch to GnarledPine), kept apart from <see cref="VegetationSetSO"/>: phones draw the six and must not carry these
    /// (2026-12-27: the whole page under 1,000 MB there). In the web build it is a file of its own beside the cars (Editor/CarBundles, CarFiles.Trees), fetched on START where DETAIL RANGE is FULL;
    /// without it a PC draws the six too, at the same places. Only meshes and textures: the materials are made from the six's (<see cref="Join"/>), so the file carries no second Rally/Tree shader.
    /// </summary>
    public sealed class TreeKindsSO : ScriptableObject
    {
        [System.Serializable]
        public sealed class Kind
        {
            public string Name;
            [Tooltip("LOD 0 and 1")] public Mesh[] Lods;
            public float Height, TrunkRadius;
            public Vector4 LodDistances;
            [Tooltip("Width and height in metres of its far picture")] public Vector2 Far;
            public Color Bark = Color.white, Translucency = Color.white;
            [Tooltip("Whose leaves and bark (VegetationSetSO index of the first six); −1: this file's own")] public int LeavesOf = -1, BarkOf = -1;
        }

        public Kind[] Kinds = new Kind[VegetationSetSO.SpeciesCount - VegetationSetSO.FirstKinds];
        public Texture2D Leaves, LeavesNormal, Bark, BarkNormal;
        [Tooltip("The far pictures of all sixteen, four species a row")] public Texture2D Far, FarNormal;

        /// <summary>The whole set of sixteen, in memory: the six as they are, the kinds with materials of their own, the far trees with the larger atlas.</summary>
        public VegetationSetSO Join(VegetationSetSO six)
        {
            var set = CreateInstance<VegetationSetSO>();
            set.name = "sixteen trees"; set.LodDistances = six.LodDistances; set.FarShadows = six.FarShadows; set.FarQuad = six.FarQuad;
            System.Array.Copy(six.Prototypes, set.Prototypes, VegetationSetSO.FirstKinds);
            for (int k = 0; k < Kinds.Length; k++)
            {
                var kind = Kinds[k];
                var m = new Material(six.Prototypes[VegetationSetSO.Broadleaf].Material) { name = kind.Name };
                Dress(m, kind.LeavesOf < 0 ? null : six.Prototypes[kind.LeavesOf].Material, "_BaseMap", "_LeafNormal", Leaves, LeavesNormal);
                Dress(m, kind.BarkOf < 0 ? null : six.Prototypes[kind.BarkOf].Material, "_BarkMap", "_BarkNormal", Bark, BarkNormal);
                m.SetColor("_Color", Color.white); m.SetColor("_BarkColor", kind.Bark); m.SetColor("_TranslucencyColor", kind.Translucency);
                m.SetFloat("_TreeHeight", kind.Height); m.SetFloat("_Wind", VegetationSetSO.Wind(kind.Height)); m.SetFloat("_Flutter", k == 0 ? 0.09f : 0.04f);   // the silver birch's twigs hang
                set.Prototypes[VegetationSetSO.FirstKinds + k] = new VegetationSetSO.Prototype
                {
                    Name = kind.Name, Lods = kind.Lods, Material = m, Height = kind.Height, TrunkRadius = kind.TrunkRadius, LodDistances = kind.LodDistances, Far = kind.Far,
                };
            }
            set.FarMaterial = new Material(six.FarMaterial) { name = "far trees, sixteen" };
            VegetationSetSO.FarAtlas(set.FarMaterial, Far, FarNormal, VegetationSetSO.SpeciesCount / 4);
            return set;
        }

        static void Dress(Material m, Material from, string map, string normal, Texture2D own, Texture2D ownNormal)
        {
            m.SetTexture(map, from != null ? from.GetTexture(map) : own); m.SetTexture(normal, from != null ? from.GetTexture(normal) : ownNormal);
        }
    }
}
