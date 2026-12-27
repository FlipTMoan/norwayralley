using System.Collections.Generic;
using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>
    /// Det kongelige slott and Slottsplassen (tasks/plan_20261227_akershus.md): the plan is OSM's, the heights are metres above the sea read in Kartverket's 1 m surface and terrain models
    /// (hoydedata.no, CC BY 4.0), the front's rows and bays are read in refs 15–16 at the scale its 100.6 m give. Three storeys, plastered brick on a hewn stone base, six Ionic columns under a
    /// pediment (no.wikipedia, Det kongelige slott).
    /// </summary>
    public static partial class LandmarkTable
    {
        const uint PalaceYellow = 0xdeba7e, PalaceBase = 0xaeaaa0, PalaceTrim = 0xeee3c8, PalaceCornice = 0xd2bd92, PalaceRoof = 0x55585a, Granite = 0x9d8c80;

        /// <summary>
        /// The heights, metres above the sea. "D" DOM 1 m, raw/dom1/1017_25976_7x2.nc.gz (the monument 1016_25973_8x3); "T" DTM, raw/dtm2/1019_25976_5x1.nc.gz (the square 1019_25972_5x4), all on this
        /// machine since 2026-12-22 (Kartverket, CC BY 4.0), printed by bake/measure_landmarks.py; "ref" read in ref 16 between the ground and the parapet.
        /// </summary>
        static class Sl
        {
            public const float Parapet = 59.5f, Roof = 60.6f, Wings = 51.1f, Pediment = 60.5f;   // D 59.5, 60.5, 51.1 / 51.2, 60.3
            public const float Ground = 34.1f;                                                  // T in front (34.7 behind)
            public const float Balcony = 44.3f, Capitals = 54.9f, Cornice = 57f;                 // ref
            public const float Square = 30.1f, Edge = 29.6f, Foot = 26.7f;                       // T by the monument, at the terrace's edge, at the foot of its stairs
            public const float Rider = 39.8f;                                                   // D 39.7
        }

        /// <summary>The palace front's own axes: s metres along it from its southern corner (it is 100.55 m long, its middle at 50.3), t metres out towards Karl Johans gate.</summary>
        static float2 Front(float s, float t) => new float2(-9.24f, -54f) + s * new float2(0.55475f, 0.83202f) + t * new float2(0.83202f, -0.55475f);

        static LandmarkPart FrontPart(LandmarkRoof roof, float s0, float s1, float t0, float t1, float foot, float top, float rise, uint wall, uint roofRgb, byte maxLod = 2)
            => new LandmarkPart { Ring = new[] { Front(s0, t0), Front(s0, t1), Front(s1, t1), Front(s1, t0) }, Roof = roof, MinH = foot, H = top, RoofH = rise, DirDeg = -1, Wall = wall, RoofRgb = roofRgb, MaxLod = maxLod };

        static LandmarkSpec Slottet()
        {
            var ps = new List<LandmarkPart>();
            LandmarkPart R(float foot, float top, uint wall, uint roofRgb, byte maxLod, params float[] xy) => new LandmarkPart { Ring = Ring(xy), MinH = foot, H = top, Wall = wall, RoofRgb = roofRgb, DirDeg = -1, MaxLod = maxLod };
            // Each body: a grey stone base, the yellow storeys, the string course between them and the cornice; the roofs are flat behind a parapet.
            void Body(float top, params float[] xy)
            {
                var c = float2.zero; var r = Ring(xy); foreach (var q in r) c += q / r.Length;
                float[] Wide(float by) { var w = new float[xy.Length]; for (int i = 0; i < r.Length; i++) { var q = r[i] + math.normalizesafe(r[i] - c) * by * 1.35f; w[2 * i] = q.x; w[2 * i + 1] = q.y; } return w; }
                ps.Add(R(Sl.Ground - 1, Sl.Balcony, PalaceBase, PalaceBase, 2, xy)); ps.Add(R(Sl.Balcony, top, PalaceYellow, PalaceRoof, 2, xy));
                ps.Add(R(Sl.Balcony - 0.2f, Sl.Balcony + 0.2f, PalaceTrim, PalaceTrim, 0, Wide(0.2f))); ps.Add(R(top - 2.8f, top - 2.2f, PalaceCornice, PalaceCornice, 1, Wide(0.6f)));
            }
            Body(Sl.Parapet, -9.24f, -54f, 46.54f, 29.66f, 25.41f, 43.68f, -30.29f, -40.04f);
            Body(Sl.Parapet, 4.3f, 12.02f, 1.77f, 13.71f, -11.78f, -6.65f, -9.18f, -8.38f);
            Body(Sl.Wings, -21.86f, -27.43f, -56.05f, -4.63f, -64.43f, -17.37f, -30.29f, -40.04f);
            Body(Sl.Wings, 25.41f, 43.68f, -8.47f, 66.16f, -16.68f, 54.07f, 17.12f, 31.3f);
            ps.Add(FrontPart(LandmarkRoof.Flat, 4, 96.5f, -21, -3.5f, Sl.Parapet - 0.3f, Sl.Roof, 0, PalaceRoof, PalaceRoof));
            // The portico: five arches below, six columns, the pediment with its ridge towards the city.
            ps.Add(FrontPart(LandmarkRoof.Flat, 37.6f, 63, 0, 7, Sl.Ground - 1, Sl.Balcony, 0, PalaceBase, PalaceBase));
            var gable = FrontPart(LandmarkRoof.Gable, 37.4f, 63.2f, -8, 7.3f, Sl.Capitals, Sl.Pediment, 3.3f, PalaceYellow, PalaceRoof); gable.Across = true; ps.Add(gable);
            ps.Add(FrontPart(LandmarkRoof.Flat, 37.1f, 63.5f, 0, 7.6f, Sl.Cornice - 0.2f, Sl.Cornice + 0.2f, 0, PalaceTrim, PalaceTrim, 1));
            for (int i = 0; i < 6; i++)
            {
                var c = Front(50.3f + 4.3f * (i - 2.5f), 6.1f);
                ps.Add(Round(c.x, c.y, 0.62f, 8, LandmarkRoof.Flat, Sl.Balcony, Sl.Capitals, 0, 0xf2ede0, 0xf2ede0, 1));
                ps.Add(Round(c.x, c.y, 0.95f, 4, LandmarkRoof.Flat, Sl.Capitals - 0.7f, Sl.Capitals, 0, 0xf2ede0, 0xf2ede0, 0));
            }
            ps.Add(Block(9.2f, -5.8f, 3.2f, 0.08f, 146, LandmarkRoof.Flat, 69.4f, 71.8f, 0, 0xb3202a, 0xb3202a, 0, 1));   // a plain red flag (the royal standard's lion is left out)

            var ws = new List<LandmarkOpenings>();
            void Row(float2 a, float2 b, float sill, float w, float h, int n, byte shape = 0) => ws.Add(new LandmarkOpenings { A = a, B = b, Y = sill, W = w, H = h, N = n, Shape = shape, Frame = PalaceTrim, Wall = sill < 44 ? PalaceBase : PalaceYellow });
            void Storeys(float2 a, float2 b, int n, bool main, bool arched = false)
            {
                Row(a, b, 38, 1.5f, 2.6f, n, (byte)(arched ? 1 : 0)); Row(a, b, 45.2f, 1.6f, 3f, n);
                if (main) { Row(a, b, 50.6f, 1.6f, 2.7f, n); Row(a, b, 55.1f, 1.5f, 0.7f, n); }
            }
            // The front: 3 + 5 bays, five behind the columns, 5 + 3.
            Storeys(Front(0.85f, 0), Front(13.75f, 0), 3, true); Storeys(Front(14.6f, 0), Front(37.4f, 0), 5, true, true); Storeys(Front(63.2f, 0), Front(86, 0), 5, true, true); Storeys(Front(86.8f, 0), Front(99.7f, 0), 3, true);
            Row(Front(39.55f, 0), Front(61.05f, 0), 45.2f, 1.6f, 3f, 5); Row(Front(39.55f, 0), Front(61.05f, 0), 50.6f, 1.6f, 2.7f, 5);
            ws.Add(new LandmarkOpenings { A = Front(39.55f, 7), B = Front(61.05f, 7), Y = 34.8f, W = 2.7f, H = 5f, N = 5, Shape = 1, Frame = PalaceTrim, Wall = PalaceBase });
            // Its ends, the court side and the wings: the same storeys, the number of bays est. from their length.
            Storeys(new float2(-30.29f, -40.04f), new float2(-9.24f, -54f), 5, true); Storeys(new float2(46.54f, 29.66f), new float2(25.41f, 43.68f), 5, true);
            Storeys(new float2(17.12f, 31.3f), new float2(4.3f, 12.02f), 5, true); Storeys(new float2(1.77f, 13.71f), new float2(-11.78f, -6.65f), 5, true); Storeys(new float2(-9.18f, -8.38f), new float2(-21.86f, -27.43f), 5, true);
            Storeys(new float2(-64.43f, -17.37f), new float2(-30.29f, -40.04f), 8, false); Storeys(new float2(-21.86f, -27.43f), new float2(-56.05f, -4.63f), 8, false); Storeys(new float2(-56.05f, -4.63f), new float2(-64.43f, -17.37f), 3, false);
            Storeys(new float2(25.41f, 43.68f), new float2(-8.47f, 66.16f), 8, false); Storeys(new float2(-16.68f, 54.07f), new float2(17.12f, 31.3f), 8, false); Storeys(new float2(-8.47f, 66.16f), new float2(-16.68f, 54.07f), 3, false);
            return new LandmarkSpec
            {
                Name = "Det kongelige slott", Slug = "slottet", Type = 'r', Id = 12267199, Anchor = SlottetCentroid, Footprint = Ring(SlottetFootprint), Parts = ps.ToArray(), Openings = ws.ToArray(), Asl = true, NoPad = true,
                Turns = new[] { new LandmarkTurn { C = new float2(8f, -4.6f), Sides = 3, Arcade = -1, MaxLod = 1, RY = new[] { 0.1f, Sl.Roof - 0.1f, 0.05f, 72f }, Rgb = new[] { 0xe8e8e4u } } },
                Cladding = Cladding.Render, Cover = HouseStyles.MetalGrey, Trim = PalaceTrim,
                Src = "OSM r12267199 footprint; heights asl Kartverket DOM/DTM (CC BY 4.0), row by row in Sl; WP no: main wing 100.8 × 24.1 m, wings 40.7 × 14.3 m, three "
                    + "storeys, plastered brick on hewn stone, six Ionic columns; yellow plaster, grey base, bays and rows: refs 15–16 (ends, court side and wings est.); flagpole top 72 est. from ref 15",
            };
        }

        /// <summary>The square's middle: Karl Johan on his horse, and the terrace edge with its balustrades and the stairs down towards Karl Johans gate.</summary>
        static LandmarkSpec Slottsplassen()
        {
            var ps = new List<LandmarkPart>(); var at = new double2(261283, 6649837); var off = (float2)(SlottetCentroid - at);
            void Add(LandmarkPart p) { for (int i = 0; i < p.Ring.Length; i++) p.Ring[i] += off; ps.Add(p); }
            void B(float s, float t, float along, float outw, float foot, float top, uint rgb, byte maxLod = 0, bool solid = false) { var p = FrontPart(LandmarkRoof.Flat, s - along / 2, s + along / 2, t - outw / 2, t + outw / 2, foot, top, 0, rgb, rgb, maxLod); p.Solid = solid; Add(p); }
            // The stairs: 24 m wide, 3 m down (the straight edge of the terrace), and the terrace's balustrades in an arc on both sides.
            for (int k = 0; k < 9; k++) B(50.3f, 106.4f + 0.9f * k + 0.45f, 24, 0.9f, Sl.Foot - 1.5f, Sl.Edge + 0.15f - 0.33f * k, Granite, 0, true);
            foreach (int side in new[] { -1, 1 })
            {
                B(50.3f + side * 12.6f, 107.4f, 1.2f, 3, Sl.Foot - 1, Sl.Edge + 1.3f, Granite, 1, true);
                var arc = new[] { new float2(13.2f, 106.2f), new float2(20.6f, 103f), new float2(26.2f, 97), new float2(29.4f, 85.8f) };
                for (int i = 0; i + 1 < arc.Length; i++)
                {
                    float2 a = Front(50.3f + side * arc[i].x, arc[i].y), b = Front(50.3f + side * arc[i + 1].x, arc[i + 1].y), m = (a + b) / 2, d = b - a;
                    var rail = Block(m.x, m.y, math.length(d) + 0.1f, 0.4f, math.degrees(math.atan2(d.x, d.y)), LandmarkRoof.Flat, Sl.Edge - 0.3f, Sl.Edge + 1.4f, 0, Granite, Granite, 0, 1); rail.Arcade = rail.Solid = true; Add(rail);
                }
            }
            // The monument (Brynjulf Bergslien, 1875): a plain horse and rider in the statue's size and stance, not a copy.
            const float S = 49.6f, T = 79, G = Sl.Square, R = Sl.Rider; const uint Bronze = 0x5f8b79, Pedestal = 0x8b6d5e;
            B(S, T, 4.6f, 6.4f, G - 0.8f, G + 0.8f, Pedestal, 1, true); B(S, T, 2.6f, 4.2f, G + 0.8f, G + 5.5f, Pedestal, 2, true); B(S, T, 3, 4.6f, G + 5.5f, R - 4.1f, Pedestal);
            foreach (int x in new[] { -1, 1 }) { B(S + 0.32f * x, T + 1.05f, 0.24f, 0.28f, R - 4.1f, R - 2.5f, Bronze); B(S + 0.32f * x, T - 1.05f, 0.26f, 0.3f, R - 4.1f, R - 2.5f, Bronze); }
            B(S, T, 0.95f, 2.6f, R - 2.7f, R - 1.7f, Bronze, 2); B(S, T + 1.35f, 0.5f, 0.75f, R - 2.1f, R - 0.9f, Bronze); B(S, T + 1.8f, 0.36f, 0.9f, R - 1.3f, R - 0.8f, Bronze); B(S, T - 1.45f, 0.25f, 0.3f, R - 3.2f, R - 1.9f, Bronze);
            B(S, T, 1.3f, 0.45f, R - 2.6f, R - 1.6f, Bronze); B(S, T - 0.05f, 0.75f, 0.5f, R - 1.8f, R - 0.7f, Bronze, 1); B(S, T, 0.3f, 0.34f, R - 0.7f, R - 0.25f, Bronze); B(S, T, 0.75f, 0.3f, R - 0.3f, R, Bronze);
            // The grass slope under the balustrades.
            float2[] Arc(int side) => new[] { Front(50.3f + side * 18, 110) + off, Front(50.3f + side * 28, 103) + off, Front(50.3f + side * 34, 91) + off };
            var lamps = new List<LandmarkTurn>();
            foreach (var q in new[] { new float2(-12.6f, 107), new float2(12.6f, 107), new float2(-28, 93), new float2(28, 93) })
                lamps.Add(new LandmarkTurn { C = Front(50.3f + q.x, q.y) + off, Sides = 4, Arcade = -1, MaxLod = 0, RY = new[] { 0.2f, Sl.Edge, 0.1f, Sl.Edge + 4.6f, 0.7f, Sl.Edge + 5, 0.1f, Sl.Edge + 5.7f }, Rgb = new[] { 0x4b5a50u, 0xe9e8dfu, 0xe9e8dfu } });
            return new LandmarkSpec
            {
                Name = "Slottsplassen", Slug = "slottsplassen", Type = 'p', Anchor = at, Asl = true, Parts = ps.ToArray(), Turns = lamps.ToArray(),
                Level = new float2(4.5f, Sl.Square),   // the terrain model has the monument's foot as a mound
                Square = Ring(new[] { -29f, 100, -37, 87, -93, 1, -103, -10, -83, -24, -79, -29, -76, -39, -82, -52, -74, -57, -59, -39, -49, -37, 83, -70, 90, -73, 102, -56, 16, 61, 15, 69, 18, 82, 12, 83, 5, 80, -2, 83, -3, 88, 3, 97, -12, 107, -18, 102 }), Cladding = Cladding.Render, Cover = HouseStyles.MetalGrey,
                Lawns = new[] { Arc(-1), Arc(1) },
                Src = "Kartverket DTM/DOM 1 m (CC BY 4.0): the monument at E 261283 N 6649837, the terrace and its stairs, heights in Sl; WP no: Karl Johan by Brynjulf Bergslien, 1875; lokalhistoriewiki: a gravel square, "
                    + "terrace, stairs and balustrades by Georg Andreas Bull; the square's outline OSM w12806921 (chipseal), here up to the palace's front; the lawns on the terrace's slope OSM w24934233, w24934234; pedestal, balustrades, lamps: refs 15–16",
            };
        }
    }
}
