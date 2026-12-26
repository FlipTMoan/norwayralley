using System;
using Rally.Core;
using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>A place with rock of its own (<see cref="NatureSites.Rocks"/>): a square of <see cref="NatureGround"/> drawn as cliffs, and the shapes on it.</summary>
    public sealed class RockSpec
    {
        public string Name;
        /// <summary>The square's largest height error (m) in the drawn mesh.</summary>
        public float Error = 2.5f;
        /// <summary>What no height map holds, in the frame of the square's centre (x east, z north, heights absolute); null: nothing.</summary>
        public Action<CliffMesh, NatureGround> Shapes;
        public NatureGround Ground => NatureGround.All.Find(g => g.Name == Name);
    }

    public static partial class NatureSites
    {
        /// <summary>
        /// The rocks. Their places from Kartverket's DTM 10 and OSM (Trolltunga n1377795111, Kjeragbolten n711995509, Preikestolen's
        /// viewpoint n1433739221); their sizes from Wikipedia: Preikestolen ~25 × 25 m, 604 m over Lysefjorden, Kjeragbolten 5 m³ wedged 984 m over
        /// the sea, Trolltunga ~700 m over Ringedalsvatnet; the shapes by eye after photographs.
        /// </summary>
        public static readonly RockSpec[] Rocks =
        {
            // The pulpit: a flat square sheer to the south and the east, the higher rock behind it in the terrain. Frame: E −5470, N 6572080.
            new RockSpec { Name = "Preikestolen", Error = 2f, Shapes = (m, g) => m.Pulpit(new[] { new float2(-22, -72), new float2(10, -76), new float2(35, -14), new float2(31, 10), new float2(4, 20), new float2(-20, 10) }, 604.6f, 405f) },
            // The tongue points north-west out over the lake, 14 m out of the edge at 1180 m. Frame: E 42700, N 6694820.
            new RockSpec { Name = "Trolltunga", Error = 2f, Shapes = (m, g) => m.Tongue(new float3(12, 1181.2f, -8), new float2(-0.77f, 0.64f), 16f, 10f, 8f) },
            // Two walls 2.3 m apart and the boulder between them, over the drop to the fjord (north-west). Frame: E 18290, N 6574300.
            new RockSpec { Name = "Kjerag", Error = 2f, Shapes = Kjeragbolten },
            // The pinnacles of Trolltindane between Trollryggen and Store Trolltind (Brudefølget), which 10 m heights level out.
            new RockSpec { Name = "Trollveggen", Error = 3.5f, Shapes = Pinnacles },
            new RockSpec { Name = "Besseggen", Error = 3.5f },
            new RockSpec { Name = "Geirangerfjorden", Error = 4f },
            new RockSpec { Name = "Vettisfossen", Error = 3f },
            new RockSpec { Name = "Mardalsfossen", Error = 3f },
        };

        /// <summary>x east, z north of the square's centre, and how far (m) each stands over the crest there: placed on the heights' own crest.</summary>
        static readonly float3[] Crest =
        {
            new float3(184, -272, 9), new float3(95, -212, 26), new float3(48, -190, 34), new float3(-12, -168, 22), new float3(-62, -150, 40), new float3(-104, -139, 30), new float3(-146, -112, 44),
            new float3(-176, -92, 28), new float3(-204, -76, 36), new float3(-226, -22, 47), new float3(-242, 34, 30), new float3(-256, 92, 24), new float3(-271, 152, 14), new float3(-322, 214, 22), new float3(-340, 292, 16), new float3(-352, 360, 4),
        };

        static void Pinnacles(CliffMesh m, NatureGround g)
        {
            foreach (var c in Crest)
            {
                // The highest ground within 24 m: on the crest, whatever the table's rounding.
                var best = new float3(c.x, float.MinValue, c.y);
                for (int j = -3; j <= 3; j++)
                    for (int i = -3; i <= 3; i++)
                    {
                        float x = c.x + i * 8, z = c.y + j * 8, y = g.Sample(g.Centre.x + x, g.Centre.y + z, out _);
                        if (y > best.y) best = new float3(x, y, z);
                    }
                m.Spire(best, c.z, 9f + c.z * 0.28f);
            }
        }

        /// <summary>The boulder's middle in its square's frame, the cleft's direction (from the edge out over the fjord) and its top (m a.s.l.).</summary>
        public static readonly float2 BoltAt = new float2(12f, -105f), BoltDir = math.normalize(new float2(-0.55f, 0.83f));
        public const float BoltTop = 984f, CleftHalf = 1.15f;

        static void Kjeragbolten(CliffMesh m, NatureGround g)
        {
            float2 d = BoltDir, s = new float2(d.y, -d.x);
            float2 P(float along, float across) => BoltAt + d * along + s * across;
            // The walls reach from the ledges on the plateau's side to where the cleft opens over the fjord; worn at the top.
            m.Pulpit(new[] { P(-6, -CleftHalf - 8), P(-7, -CleftHalf), P(5.5f, -CleftHalf), P(7, -CleftHalf - 6) }, BoltTop + 2.2f, BoltTop - 70, 0.7f, 2.2f);
            m.Pulpit(new[] { P(-7, CleftHalf), P(-6, CleftHalf + 9), P(6, CleftHalf + 8), P(6.5f, CleftHalf) }, BoltTop + 3.4f, BoltTop - 70, 0.7f, 2.6f);
            m.Boulder(new float3(BoltAt.x, BoltTop - 1.35f, BoltAt.y), new float3(1.35f, 1.45f, 1.6f), math.atan2(d.x, d.y), 0.3f);
        }
    }
}
