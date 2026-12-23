using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.World
{
    /// <summary>The wing poses of a bird model: folded (on the ground, perched), up and down strokes, spread for gliding, and folded without legs on the water.</summary>
    public enum BirdPose : byte { Folded, Up, Glide, Down, Afloat }

    /// <summary>
    /// The bird models as meshes: one per species and <see cref="BirdPose"/> (<see cref="BirdModels"/>: original low-poly birds built in code, real sizes,
    /// <see cref="BirdRules.Length"/>, <see cref="BirdRules.Span"/>), drawn instanced by BirdLayer with Rally/Boats (lit vertex colour, cull off). Object space:
    /// x right, y up, z forward (the beak); the feet at y 0. All species have had the rounded models since 2026-12-23.
    /// </summary>
    public static class BirdMesh
    {
        /// <summary>Poses a species can have (<see cref="BirdPose"/>).</summary>
        public const int Poses = 5;

        /// <summary>The model of a species in a pose.</summary>
        public static Mesh Build(BirdSpecies s, BirdPose pose)
        {
            var p = new List<Vector3>(); var n = new List<Vector3>(); var c = new List<Color>(); var i = new List<int>();
            BirdModels.Build(s, pose, p, n, c, i);
            var m = new Mesh { name = $"Bird {s} {pose}", indexFormat = IndexFormat.UInt16 };
            m.SetVertices(p); m.SetNormals(n); m.SetColors(c); m.SetTriangles(i, 0);
            m.RecalculateBounds();
            m.UploadMeshData(true);   // no CPU copy kept (the layer never reads it back)
            return m;
        }
    }
}
