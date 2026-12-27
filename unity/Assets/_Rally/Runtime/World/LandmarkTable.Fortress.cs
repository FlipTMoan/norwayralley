using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>
    /// Akershus slott og festning (tasks/plan_20261227_akershus.md): the plan is OSM's (LandmarkTable.Osm.g.cs), the heights are metres above the sea read in Kartverket's 1 m surface and
    /// terrain models (CC BY 4.0, <see cref="Ak"/>). The spires, thinner than the model's metre, and the windows are measured in refs 04–06 with a camera fitted to eight of the castle's corners;
    /// refs 05 and 06 agree within 0.5 m. Which tower is which: no.wikipedia, Akershus slott (Blåtårnet: stair tower of the south wing, lead cap; Romerikstårnet by the north wing).
    /// </summary>
    public static partial class LandmarkTable
    {
        const uint Ochre = 0xc9ad7c, BrickWall = 0xaa7862, RubbleC = 0x91887a, BlackTile = 0x35353a, OldSlate = 0x4d4c48, RedTileC = 0x9c4e38, LeadWhite = 0xc6c7c2, Verdigris = 0x86b59c;

        /// <summary>
        /// The heights, metres above the sea. "D" DOM 1 m, raw/dom1/1021_25971_3x1.nc.gz; "T" DTM, raw/dtm2/1020_25970_4x2.nc.gz (both on this machine since 2026-12-22; Kartverket, CC BY 4.0), printed by
        /// bake/measure_landmarks.py; "ref" the camera fitted to refs 05 and 06.
        /// </summary>
        static class Ak
        {
            public const float NorthRidge = 46f;        // D
            public const float NorthEaves = 40.4f;      // D 41.3 a metre in from the edge, a 45° roof
            public const float WestRidgeN = 39.4f;      // D 39.1 (the median of its length)
            public const float WestRidgeS = 37.6f;      // D 37.3
            public const float SouthRidge = 42.5f;      // D
            public const float SouthEaves = 37.2f;      // D 38.0 a metre in
            public const float EastRidge = 34.8f;       // D 34.4
            public const float EastFlat = 35.2f;        // D
            public const float Pier = 34.7f;            // D
            public const float Terrace = 25.4f;         // D
            public const float Knut = 30.9f;            // D
            public const float JomfruTop = 32.3f;       // D 31.7 over the apex's metre
            public const float MunkTop = 24.9f;         // D 24.5 over the apex's metre
            public const float BatteryRidge = 35.2f, BatteryEaves = 31.2f;   // D 35.2; 31.8 a metre in
            public const float Courtyard = 25.7f, GroundNorth = 24.2f, GroundWestN = 19.1f, GroundWestS = 15.4f, GroundSouth = 16.7f, GroundEast = 9.3f, GroundMunk = 6.7f, GroundBattery = 14.8f;   // T
            public const float SkirtN = 43.8f, SpireN = 55.4f, VaneN = 60.5f;   // ref 55.1 / 55.6, 60.3 / 60.7 (D sees the skirt at 50.5)
            public const float SkirtS = 43.9f, SpireS = 54.7f, VaneS = 58.5f;   // ref 54.6 / 54.7, 58.4 / 58.6 (D sees the lantern at 51.5)
        }

        static LandmarkSpec Akershus()
        {
            var o = AkershusParts();
            // Part i of the OSM outline from foot to top (the roof's rise in it); rough stone up to stone.
            LandmarkPart Q(int i, LandmarkRoof roof, float foot, float top, float rise, float stone, uint wall, uint roofRgb, byte steps = 0)
            {
                var p = o[i]; p.Roof = roof; p.MinH = foot; p.H = top; p.RoofH = rise; p.StoneTo = stone; p.Wall = wall; p.RoofRgb = roofRgb; p.Steps = steps; p.MaxLod = 2; return p;
            }
            var chapel = Q(8, LandmarkRoof.Skillion, Ak.GroundEast, 35.6f, 4.5f, 26, Ochre, OldSlate);   // OSM's part takes in the terrace east of it, which is ground
            chapel.Ring = Ring(new[] { 7.27f, -9.29f, 5.27f, -22.28f, 17.37f, -22.75f, 17.9f, -11.4f });
            var pier = Block(-15.4f, -19.3f, 4.2f, 2.6f, 3.6f, LandmarkRoof.Flat, Ak.GroundWestS - 2, Ak.Pier, 0, Ochre, OldSlate); pier.StoneTo = 17;   // the pier at the south wing's corner (refs 05, 06)
            float yard = Ak.Courtyard - 2;
            return new LandmarkSpec
            {
                Name = "Akershus slott", Slug = "akershus", Type = 'r', Id = 13931023, Anchor = AkershusCentroid, Footprint = Ring(AkershusFootprint), Asl = true, NoPad = true,
                Parts = new[]
                {
                    Q(11, LandmarkRoof.Gable, Ak.GroundNorth - 2, Ak.NorthRidge, Ak.NorthRidge - Ak.NorthEaves, 39.9f, BrickWall, OldSlate, 3),   // the north wing: dark stone, brick gables in steps
                    Q(12, LandmarkRoof.Gable, Ak.GroundWestN - 2, Ak.WestRidgeN, 4.5f, 25, Ochre, BlackTile, 1),                                 // the west wing, north part
                    Q(13, LandmarkRoof.Gable, Ak.GroundWestS - 2, Ak.WestRidgeS, 3.3f, 24, Ochre, BlackTile),                                    // and south part
                    Q(1, LandmarkRoof.Hipped, Ak.GroundSouth - 5, Ak.SouthRidge, Ak.SouthRidge - Ak.SouthEaves, 27, Ochre, BlackTile),           // the south wing with the castle church
                    pier,
                    Q(10, LandmarkRoof.Gable, yard, Ak.EastRidge, 3, 26, Ochre, OldSlate),                                                      // the east range
                    Q(9, LandmarkRoof.Flat, yard, Ak.EastFlat, 0, 26, Ochre, 0x8fa392),
                    Q(7, LandmarkRoof.Skillion, yard, 35.6f, 3, 24, Ochre, OldSlate), chapel,
                    Q(2, LandmarkRoof.Flat, yard, Ak.SkirtN + 0.1f, 0, 24, Ochre, Verdigris),                                                   // Romerikstårnet
                    Q(16, LandmarkRoof.Flat, yard, Ak.SkirtS + 0.1f, 0, 24, BrickWall, LeadWhite),                                              // Blåtårnet
                    Q(0, LandmarkRoof.Pyramid, Ak.GroundEast - 2, Ak.JomfruTop, 5.2f, 27.1f, RubbleC, RedTileC),                                 // Jomfrutårnet
                    Q(17, LandmarkRoof.Flat, Ak.GroundEast, Ak.Terrace, 0, Ak.Terrace, RubbleC, 0x6f7a55),                                       // the terrace at the south wing
                    Q(18, LandmarkRoof.Flat, 16, Ak.Knut, 0, Ak.Knut, RubbleC, 0x8c8a82),                                                       // Knutstårnet
                    Q(5, LandmarkRoof.Gable, 21, 28.4f, 1, 28.4f, RubbleC, RedTileC), Q(6, LandmarkRoof.Skillion, 21, 34.4f, 5, 34.4f, RubbleC, OldSlate),
                    Q(19, LandmarkRoof.Flat, 21, 27.6f, 0, 27.6f, RubbleC, RedTileC),
                },
                Turns = new[]
                {
                    // Romerikstårnet: a flared copper skirt, an open lantern and a slender spire, green.
                    new LandmarkTurn { C = new float2(-6.36f, 29.39f), Sides = 4, Turn = 49, Arcade = -1, MaxLod = 2, RY = new[] { 4f, Ak.SkirtN + 0.1f, 4.8f, Ak.SkirtN - 0.1f, 4f, 44.4f, 3f, 45.5f, 2.7f, 46.1f }, Rgb = new[] { Verdigris, Verdigris, Verdigris, Verdigris } },
                    new LandmarkTurn { C = new float2(-6.36f, 29.39f), Sides = 8, Turn = 26, Arcade = 0, MaxLod = 2, RY = new[] { 2f, 46.1f, 2f, 47.5f, 2.35f, 47.6f, 1.9f, 48.3f, 1.2f, 49.3f, 0.85f, 50.6f, 0.1f, Ak.SpireN }, Rgb = new[] { 0x5f8272u, Verdigris, Verdigris, Verdigris, Verdigris, Verdigris } },
                    Finial(-6.36f, 29.39f, Ak.SpireN - 0.1f, Ak.VaneN),
                    // Blåtårnet: a wide pale skirt with a cornice, a white lantern, a lead spire.
                    new LandmarkTurn { C = new float2(-0.47f, -20.61f), Sides = 4, Turn = 49.5f, Arcade = -1, MaxLod = 2, RY = new[] { 4.5f, Ak.SkirtS - 0.2f, 5.5f, Ak.SkirtS + 0.1f, 5.4f, 44.4f, 3.9f, 45.2f, 3.4f, 46.3f }, Rgb = new[] { LeadWhite, LeadWhite, LeadWhite, LeadWhite } },
                    new LandmarkTurn { C = new float2(-0.47f, -20.61f), Sides = 8, Turn = 27, Arcade = 0, MaxLod = 2, RY = new[] { 2.4f, 46.3f, 2.4f, 47.8f, 2.8f, 47.9f, 2.4f, 48.5f, 1.5f, 49.7f, 1.05f, 51.2f, 0.12f, Ak.SpireS }, Rgb = new[] { 0xdcdcd6u, LeadWhite, 0xb4b5b0u, 0xa9a7a0u, 0x968b7fu, 0x8f8072u } },
                    Finial(-0.47f, -20.61f, Ak.SpireS - 0.1f, Ak.VaneS),
                },
                Openings = new[]
                {
                    Win(-13.88f, 42.93f, -14.34f, 31.82f, 36.9f, 3.3f, 3.3f, 1, 2), Win(-14.09f, 37.9f, -14.13f, 36.9f, 42.6f, 0.4f, 1.5f, 2, 1),          // the north wing's gable: the round window, two slits
                    Win(16.76f, 40.75f, -13.88f, 42.93f, 33.5f, 0.8f, 1.5f, 4), Win(14.64f, 29.82f, 16.76f, 40.75f, 34f, 0.9f, 1.6f, 3),                    // est.: no photo of its north and east sides
                    Win(-17.4f, 32.95f, -19.44f, 2.75f, 32.1f, 1.1f, 1.5f, 6), Win(-17.4f, 32.95f, -19.44f, 2.75f, 27.4f, 0.7f, 1f, 4), Win(-19.44f, 2.75f, -9.8f, 2.32f, 36.3f, 0.8f, 0.9f, 1),
                    Win(-13.3f, 0.9f, -14.7f, -17.3f, 31.4f, 1f, 1.4f, 4), Win(-13.3f, 0.9f, -14.7f, -17.3f, 28f, 1f, 1.4f, 3),
                    Win(-15.15f, -22.2f, -15.63f, -32f, 32.8f, 1.3f, 2.4f, 3), Win(-15.1f, -20.6f, -15.7f, -33.7f, 26.1f, 1.9f, 4f, 2, 1),                  // the south wing: small windows over tall arched ones
                    Win(-12.5f, -34.71f, 13.2f, -35.68f, 32.8f, 1.3f, 2.4f, 5), Win(-12.5f, -34.71f, 13.2f, -35.68f, 26.1f, 1.9f, 4f, 5, 1), Win(16.43f, -35.8f, 17.37f, -22.75f, 32.8f, 1.3f, 2.4f, 3),
                    Win(11.33f, 8.04f, 15.22f, 29.78f, 29f, 1f, 1.4f, 5), Win(9.82f, -9.95f, 14.61f, 7.03f, 30f, 1f, 1.4f, 4), Win(17.37f, -22.75f, 17.9f, -11.4f, 27.8f, 1f, 1.4f, 3),
                    Win(-9.06f, 32.39f, -9.42f, 26.75f, 41.4f, 0.8f, 1.3f, 1), Win(-9.42f, 26.75f, -3.65f, 26.38f, 41.4f, 0.8f, 1.3f, 1),                   // the towers
                    Win(-3.43f, -17.19f, -3.91f, -23.56f, 41.3f, 0.9f, 1.6f, 1, 1), Win(-3.91f, -23.56f, 2.49f, -24.03f, 41.3f, 0.9f, 1.6f, 1, 1),
                    Win(12.18f, -46.86f, 13.43f, -55.76f, 22.5f, 0.6f, 1f, 1), Win(13.43f, -55.76f, 22.69f, -54.49f, 22.5f, 0.6f, 1f, 1),
                },
                Cladding = Cladding.Render, Cover = HouseStyles.Slate,
                Src = "OSM r13931023 + building:part outlines; heights asl Kartverket DOM/DTM (CC BY 4.0), row by row in Ak; "
                    + "WP no: Blåtårnet (1623, brick, lead cap) serves the south wing, Romerikstårnet (1633, brick); stone and brick, once plastered; spires, windows, colours measured or "
                    + "read in refs 04–06; windows of the north, north-east and east walls est.",
            };
        }

        static LandmarkOpenings Win(float ax, float ay, float bx, float by, float sill, float w, float h, int n, byte shape = 0)
            => new LandmarkOpenings { A = new float2(ax, ay), B = new float2(bx, by), Y = sill, W = w, H = h, N = n, Shape = shape };

        /// <summary>A vane's rod with its ball, on a spire.</summary>
        static LandmarkTurn Finial(float x, float y, float from, float to)
            => new LandmarkTurn { C = new float2(x, y), Sides = 3, Arcade = -1, MaxLod = 1, RY = new[] { 0.1f, from, 0.1f, from + 1.5f, 0.3f, from + 1.9f, 0.07f, from + 2.3f, 0.05f, to }, Rgb = new[] { 0x4a4c4au, 0x4a4c4au, 0x4a4c4au, 0x4a4c4au } };

        static LandmarkSpec AkershusWalls()
        {
            var w = Walls(AkershusWallsLines, 0, 3.6f, 1.8f); float[][] foot = AkershusWallsFoot(), crown = AkershusWallsCrown();
            for (int i = 0; i < w.Length; i++) { w[i].Foot = foot[i]; w[i].Crown = crown[i]; }
            return new LandmarkSpec
            {
                Name = "Akershus festning", Slug = "akershus-festning", Type = 'p', Anchor = AkershusWallsAnchor, Asl = true, Walls = w,
                Src = "OSM barrier=city_wall lines (29, material=stone) of r12391390; foot and crown at every point from Kartverket's DTM/DOM 1 m (bake/measure_landmarks.py --walls, CC BY 4.0); rough stone with pale mortar, turf on top: refs 04–06",
            };
        }

        /// <summary>The round tower at the south-west corner of the ramparts, over Akershusstranda.</summary>
        static LandmarkSpec MunksTarn()
        {
            var body = Round(-0.6f, 0.2f, 4.1f, 12, LandmarkRoof.Flat, Ak.GroundMunk - 2, 20.3f, 0, RubbleC, Verdigris); body.StoneTo = 20.3f;
            return new LandmarkSpec
            {
                Name = "Munks tårn", Slug = "munks-tarn", Type = 'w', Id = 592419641, Anchor = new double2(261632.76, 6648604.95), Asl = true, NoPad = true,
                Footprint = Ring(new[] { -6.2f, -1.33f, -5.56f, -1.82f, -4.75f, -3.21f, -3.47f, -4.18f, -0.85f, -5.25f, 0.75f, -4.9f, 2.37f, -4.11f, 3.6f, -2.41f, 4.41f, -0.23f, 4.56f, 2f, 3.78f, 3.84f, 2.05f, 4.84f, 1.6f, 4.87f, 0.07f, 5.42f, -2.34f, 6.46f }),
                Parts = new[] { body },
                Turns = new[]
                {
                    new LandmarkTurn { C = new float2(-0.6f, 0.2f), Sides = 12, Turn = 15, Arcade = -1, MaxLod = 2, RY = new[] { 4f, 20.2f, 4.8f, 20f, 0.15f, Ak.MunkTop }, Rgb = new[] { Verdigris, Verdigris } },
                    new LandmarkTurn { C = new float2(-0.6f, 0.2f), Sides = 3, Arcade = -1, MaxLod = 0, RY = new[] { 0.12f, Ak.MunkTop - 0.1f, 0.05f, Ak.MunkTop + 1.5f }, Rgb = new[] { 0x4a4c4au } },
                },
                Openings = new[] { Win(-4.7f, 0.2f, -4.15f, -1.85f, 17.6f, 0.45f, 0.9f, 1), Win(-2.65f, -3.35f, -0.6f, -3.9f, 17.6f, 0.45f, 0.9f, 1), Win(-2.65f, -3.35f, -0.6f, -3.9f, 13f, 0.45f, 0.9f, 1) },
                Cladding = Cladding.Render, Cover = HouseStyles.MetalGrey,
                Src = "OSM w592419641 (roof:colour green); eaves 20.2 m, top 25 m asl from Kartverket's DOM 1 m; round, light stone, green conical copper roof: ref 04; built 1559 (WP no)",
            };
        }

        /// <summary>The long house on the rampart over the harbour: a battery of rough stone, a low storey of brick in timber framing on it, red and black tiles.</summary>
        static LandmarkSpec DetDobbelteBatteri()
        {
            const uint Framed = 0xb08a7c;
            LandmarkPart H(LandmarkRoof roof, float foot, float eaves, float top, float stone, uint tile, params float[] xy) => new LandmarkPart { Ring = Ring(xy), Roof = roof, MinH = foot, H = top, RoofH = top - eaves, StoneTo = stone, Wall = Framed, RoofRgb = tile, DirDeg = -1, MaxLod = 2 };
            return new LandmarkSpec
            {
                Name = "Det dobbelte batteri", Slug = "det-dobbelte-batteri", Type = 'w', Id = 111833902, Anchor = new double2(261590.16, 6648817.85), Asl = true, NoPad = true,
                Footprint = Ring(new[] { 11.73f, 15.62f, 16.78f, 13.96f, 18.96f, 12.92f, 18.15f, 10.74f, 14.97f, -0.22f, -7.82f, -2.32f, -8.76f, -13.43f, -10.77f, -13.3f, -11.2f, -16.4f, -14.77f, -16.17f, -14.35f, -13.07f, -16.81f, -12.91f, -16.29f, 8.94f, 9.46f, 11.75f, 10.72f, 13.9f }),
                Parts = new[]
                {
                    H(LandmarkRoof.Hipped, Ak.GroundBattery - 2, Ak.BatteryEaves, Ak.BatteryRidge, 28.6f, RedTileC, -16.29f, 8.94f, -16.81f, -12.91f, -8.76f, -13.43f, -7.9f, 9.7f),
                    H(LandmarkRoof.Gable, 18, Ak.BatteryEaves, Ak.BatteryRidge - 0.1f, 28.6f, BlackTile, -12f, 9.35f, -11.6f, -2.65f, 14.97f, -0.22f, 14.3f, 11.7f),
                    H(LandmarkRoof.Hipped, 21, 31.8f, Ak.BatteryRidge - 0.1f, 28.6f, BlackTile, 10.2f, 15.6f, 9.2f, 1.5f, 15.4f, 0.8f, 18.5f, 13.2f),
                },
                Openings = new[]
                {
                    Win(-16.31f, 8f, -16.79f, -12f, 29.2f, 0.9f, 1.4f, 8), Win(12f, 11.4f, -15f, 9.1f, 29.2f, 0.9f, 1.4f, 9),
                },
                Cladding = Cladding.Render, Cover = HouseStyles.RedTile,
                Src = "OSM w111833902; eaves 31–32, ridge 35.3 m asl from Kartverket's DOM 1 m; c. 1692, rebuilt in brick with open timber framing (WP no); stone up to 28.6 m, eight small windows to the harbour, red tiles on "
                    + "the harbour wing and black on the long one: ref 06",
            };
        }
    }
}
