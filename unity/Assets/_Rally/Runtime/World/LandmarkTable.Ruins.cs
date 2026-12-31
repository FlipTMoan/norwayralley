using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>
    /// Ruins, fortresses and the architect-drawn rest stops of the tourist routes (owner, 2026-12-31; tasks/plan_20261231_ruins_and_toilets.md). Plans: © OpenStreetMap contributors (ODbL), copied from the
    /// extract of 2026-12-08. "Photo" in <see cref="LandmarkSpec.Src"/>: looked at on the page named in the plan, nothing kept. Estimates are marked est.
    /// </summary>
    public static partial class LandmarkTable
    {
        const uint OldRoofWood = 0x5c4c46, WallTop = 0x8f8d86, Concrete = 0xaeaca4, FrostedGlass = 0xc4ddd3, FauskeMarble = 0xc7a198;

        static LandmarkRuin Wall(float ax, float ay, float bx, float by, float thick, float[] top, params float[] gaps) => new LandmarkRuin { A = new float2(ax, ay), B = new float2(bx, by), Thick = thick, Top = top, Gaps = gaps };

        /// <summary>Margaretakirken in Maridalen: the west wall and the western half of the south wall stand about 4 m, the rest is low.</summary>
        static LandmarkSpec Margaretakirken() => new LandmarkSpec
        {
            Name = "Margaretakirken", Slug = "margaretakirken", Stone = 0.24f, Deep = true, Clearing = new[] { new float3(0f, 0f, 16f) }, Type = 'p', Anchor = new double2(263865.91, 6658512.28), Cladding = Cladding.Render,
            Ruins = new[]
            {
                Wall(-10.49f, -3.15f, 3.86f, -6.09f, 1.2f, new[] { 0, 3.7f, 0.7f, 4.1f, 3.1f, 3.9f, 5.3f, 3.4f, 6.1f, 2.3f, 7.6f, 1.6f, 9.2f, 1.1f, 12, 1.3f }, 2.1f, 0.4f, 1.9f, 1.1f, 3.9f, 1.05f, 0, 2.4f),   // south: a slit of a window, the doorway
                Wall(-8.23f, 7.05f, -10.49f, -3.15f, 1.2f, new[] { 0, 3.4f, 1.2f, 4f, 4.1f, 4.3f, 8.4f, 3.9f }, 5.3f, 1.3f, 0, 2.7f),                                                            // west, with its doorway
                Wall(6.15f, 3.85f, -8.23f, 7.05f, 1.2f, new[] { 0, 0.9f, 5.5f, 1.1f, 10.8f, 1.5f, 13.4f, 2.6f }),
                Wall(3.86f, -6.09f, 4.35f, -3.68f, 1.2f, new[] { 0, 1.1f }), Wall(5.74f, 1.84f, 6.15f, 3.85f, 1.2f, new[] { 0, 1f }),
                Wall(4.35f, -3.68f, 10.26f, -4.93f, 1.1f, new[] { 0, 0.9f, 4, 1.1f }), Wall(10.26f, -4.93f, 11.48f, 0.63f, 1.1f, new[] { 0, 1f }), Wall(11.48f, 0.63f, 5.74f, 1.84f, 1.1f, new[] { 0, 0.8f }),   // the choir
            },
            Src = "OSM w122080486 outline; lokalhistoriewiki Margaretakirken (Maridalen): c. 1250, nave 16 x 10.7 m, choir 6.5 x 6.5 m, walls about 4 m, west wall whole and about half the south wall, one window and the portal in "
                + "the south wall; steps of the walls, places of the openings and the west doorway from photos; wall thickness est.; the choir's east wall 1 m further west than OSM's, off the shoulder of the track the game draws there",
        };

        /// <summary>Steinvikholm: Archbishop Olav Engelbrektsson's castle on its islet, two round towers with low cone roofs and the thick walls between them.</summary>
        static LandmarkSpec Steinvikholm()
        {
            LandmarkPart Q(float h, float roofH, uint roof, params float[] xy) => new LandmarkPart { Ring = Ring(xy), H = h, RoofH = roofH, Roof = roofH > 0 ? LandmarkRoof.Pyramid : LandmarkRoof.Flat, StoneTo = h, Wall = RubbleC, RoofRgb = roof, DirDeg = -1, MaxLod = 2, Solid = true };
            // Embrasures: dark slits, two rows round the towers and one in the walls (places est.).
            var slits = new System.Collections.Generic.List<LandmarkBody>();
            void Slit(float2 a, float2 b, float t, float y) { var d = math.normalize(b - a); var c = math.lerp(a, b, t) + new float2(d.y, -d.x) * 0.06f; slits.Add(Pane(c.x - d.x * 0.28f, c.y - d.y * 0.28f, c.x + d.x * 0.28f, c.y + d.y * 0.28f, y, y + 1, 0x1a1816)); }
            void Round(LandmarkPart tower, float low, float high)
            {
                var r = tower.Ring; float area = 0; for (int i = 0; i < r.Length; i++) { var q = r[(i + 1) % r.Length]; area += r[i].x * q.y - q.x * r[i].y; }
                for (int i = 0; i < r.Length; i += 3) { var (a, b) = area > 0 ? (r[i], r[(i + 1) % r.Length]) : (r[(i + 1) % r.Length], r[i]); Slit(a, b, 0.5f, i % 2 == 0 ? low : high); }
            }
            foreach (float t in new[] { 0.35f, 0.58f, 0.8f }) { Slit(new float2(-18.06f, -30.87f), new float2(27.74f, -19.57f), t, 2.4f); Slit(new float2(16.54f, 31.63f), new float2(-26.06f, 21.03f), t, 2.4f); Slit(new float2(25.95f, -13.71f), new float2(27.55f, 25.59f), t, 1.6f); }
            var spec = new LandmarkSpec
            {
                Name = "Steinvikholm slott", Slug = "steinvikholm", Stone = 0.3f, Deep = true, Clearing = new[] { new float3(0f, 0f, 52f) }, Type = 'p', Anchor = new double2(291995, 7052973), OneBase = true, Cladding = Cladding.Render, Cover = HouseStyles.MetalGrey,
                Hide = new long[] { 342256673, 342256674, 342256675, 342256676, 342256677, 342256678, 342256679 },
                Pads = new[] { new LandmarkPad { A = new float2(-14, -14), B = new float2(12, 12), Half = 24, Shoulder = 16, Ha = float.NaN, Hb = float.NaN } },
                Parts = new[]
                {
                    Q(11.6f, 3.4f, OldRoofWood, -38.0f, -33.6f, -35.2f, -37.4f, -31.6f, -39.4f, -27.2f, -39.7f, -23.2f, -38.6f, -20.0f, -35.7f, -18.2f, -32.2f, -18.1f, -30.9f, -17.7f, -28.2f, -18.7f, -24.6f, -21.0f, -21.3f, -24.3f, -19.3f, -28.2f, -18.6f, -32.5f, -19.2f, -36.0f, -21.7f, -38.3f, -25.5f, -38.9f, -29.5f),   // the big tower to the land, "Bonden"
                    Q(7.5f, 3, OldRoofWood, 17.9f, 28.4f, 19.2f, 27.4f, 20.4f, 26.5f, 21.5f, 26.0f, 23.5f, 24.9f, 26.9f, 25.2f, 27.5f, 25.6f, 30.0f, 26.7f, 32.3f, 28.8f, 33.5f, 32.3f, 33.4f, 35.9f, 31.8f, 39.1f, 28.9f, 41.6f, 25.4f, 42.7f, 22.2f, 42.0f, 19.3f, 40.4f, 17.1f, 37.9f, 16.1f, 34.8f, 16.5f, 31.6f),   // the small one to the fjord
                    Q(5.5f, 0, WallTop, -15.8f, -17.6f, -16.2f, -24.3f, 20.2f, -15.1f, 25.9f, -13.7f, 27.7f, -19.6f, -18.1f, -30.9f, -17.7f, -28.2f, -18.7f, -24.6f, -21.0f, -21.3f, -24.3f, -19.3f, -22.8f, -9.1f, -26.0f, 21.0f, 16.5f, 31.6f, 17.9f, 28.4f, 19.2f, 27.4f, -20.7f, 16.7f, -19.8f, 10.3f, -19.4f, 9.0f, -17.3f, -3.7f, -16.9f, -4.6f, -15.7f, -12.7f),   // the south, west and north walls
                    Q(4, 0, WallTop, 21.5f, 25.1f, 20.4f, 0.1f, 20.4f, -3.5f, 20.2f, -6.6f, 19.9f, -11.0f, 20.2f, -15.1f, 25.9f, -13.7f, 27.5f, 25.6f, 26.9f, 25.2f, 23.5f, 24.9f, 21.5f, 26.0f),   // the east wall
                    Q(2.2f, 0, WallTop, -19.4f, 9.0f, -14.0f, 10.0f, -12.4f, 10.3f, 12.1f, 15.4f, 13.2f, 2.8f, 13.3f, 1.0f, 4.2f, -0.6f, 4.7f, -8.7f, 6.9f, -8.8f, 15.0f, -7.6f, 14.8f, -4.0f, 20.4f, -3.5f, 20.4f, 0.1f, 14.3f, 0.1f, 13.6f, 17.1f, -19.8f, 10.3f),   // walls of the rooms round the yard
                    Q(2, 0, WallTop, -14.0f, 10.0f, -12.4f, 10.3f, -9.1f, -2.9f, -16.9f, -4.6f, -17.3f, -3.7f, -11.0f, -2.3f), Q(2.2f, 0, WallTop, -15.8f, -17.6f, 4.6f, -13.6f, 19.9f, -11.0f, 20.2f, -6.6f, 15.0f, -7.6f, 6.9f, -8.8f, 4.7f, -8.7f, 3.5f, -8.6f, -15.7f, -12.7f),
                },
                Gates = new[] { new LandmarkGate { At = new float2(-23.15f, -10.9f), Dir = new float2(-1, 0.14f), Width = 2.2f, Height = 2.9f } },   // where the path ends
                Src = "OSM w342256673-79 (outer walls, towers, inner walls as mapped); no.wikipedia Steinvikholm: 52.5 x 50 m, towers 20 and 16 m, walls 3.8-4.4 m thick, soapstone, roofs on the towers; heights over the yard est. from photos "
                    + "by the towers' widths (big tower 8.2 m to the eaves, walls 5.5 to 4 m)",
            };
            Round(spec.Parts[0], 2.6f, 5.6f); Round(spec.Parts[1], 1.4f, 2.8f); spec.Bodies = slits.ToArray(); return spec;
        }

        /// <summary>Kongsvinger: the star of ramparts on the hill and the lower wall of the covered way round it. Its houses: <see cref="Restyle"/>.</summary>
        static LandmarkSpec KongsvingerWalls() => new LandmarkSpec
        {
            Name = "Kongsvinger festning", Slug = "kongsvinger", Deep = true, Clearing = new[] { new float3(0f, 0f, 62f) }, Type = 'p', Anchor = new double2(334368.25, 6677369.98), Asl = true,
            Walls = new[]
            {
                new LandmarkWall { Hold = 4, Top = 1.8f, Line = Ring(new[] { -84.79f, 15.98f, -62.33f, -1.2f, -57.09f, -5.21f, -33.47f, -20.18f, -29.29f, -41.63f, -24.44f, -66.54f, 10f, -50.87f, 23f, -44.96f, 73.79f, -73.01f, 79.99f, -62.1f, 65.17f, -26.82f, 50.39f, -19.22f, 51.16f, 11.45f, 58.35f, 14.28f, 60.83f, 31.53f, 35.84f, 34.83f, 30.2f, 54.99f, 1.33f, 42.14f, -27.78f, 74.5f, -38.87f, 50.84f, -72.41f, 55.47f, -66.47f, 27.54f, -84.79f, 15.98f }) },
                new LandmarkWall { Hold = 1.9f, Top = 1.2f, Line = Ring(new[] { -25f, -100.9f, 13.1f, -82.9f, 37f, -90.9f, 44.5f, -81.5f, 72.8f, -93.4f, 78.8f, -82.4f, 90.1f, -80.2f, 89.8f, -64.4f, 84.6f, -50.1f, 86.1f, -40.7f, 77.5f, -35.4f, 71.3f, -20.7f, 62.2f, -17.1f, 63.3f, 19.1f, 66.3f, 41.6f, 45.6f, 42.7f, 36.5f, 78.1f, 20.8f, 71.1f, 9.7f, 83.9f, -3.3f, 76f, -32.1f, 107.4f, -42.7f, 85.4f, -61f, 88.3f, -66f, 75.1f, -92.6f, 81.1f, -85.4f, 39.6f, -99.3f, 28.6f, -90.4f, 9.6f, -107.8f, 1.9f, -127.2f, 4.1f, -136.1f, -15.7f }) },
            },
            Gates = new[] { new LandmarkGate { At = new float2(-31.35f, -31), Dir = new float2(-0.98f, -0.19f), Width = 2.6f, Height = 3 } },   // OSM's passage w1198338429
            Src = "OSM w546540370 (the star), w603995208 (the outer wall); no.wikipedia Kongsvinger festning: walls 6-10 alen (3.8-6.3 m), the covered way's 3 alen; heights from the terrain by HoldsGround, est.; rough stone, turf on top: photos",
        };

        /// <summary>Kongsvinger's yellow arsenal (1737): two high storeys nearly without windows under a hipped roof, the steep wing with its striped doors to the west.</summary>
        static LandmarkSpec KongsvingerArsenal()
        {
            const uint Yellow = 0xdcae52, Tiles = 0x7d5644, Red = 0x9a3a30, Pale = 0xe9e2d2, Dark = 0x1d1a18; const float Eaves = 7, Ridge = 11.4f;
            float2 n = new float2(4.1f, 11.2f), s = new float2(-7.3f, -13.7f), wn = new float2(-9.1f, 8.3f), ws = new float2(-10.6f, 1.2f); var bodies = new System.Collections.Generic.List<LandmarkBody>();
            void On(float2 a, float2 b, float from, float to, float y0, float y1, uint rgb, float off = 0) { var d = math.normalize(b - a); var o = new float2(d.y, -d.x) * off; float2 p = a + d * from + o, q = a + d * to + o; bodies.Add(Pane(p.x, p.y, q.x, q.y, y0, y1, rgb)); }
            // A gate of two leaves, red with pale stripes that meet in the middle.
            void Striped(float2 a, float2 b, float mid, float wide, float y0, float y1)
            {
                On(a, b, mid - wide / 2 - 0.2f, mid + wide / 2 + 0.2f, y0, y1 + 0.2f, Pale); On(a, b, mid - wide / 2, mid + wide / 2, y0, y1, Red, 0.02f);
                var d = math.normalize(b - a); var o = new float2(d.y, -d.x) * 0.1f; var p = new System.Collections.Generic.List<float3>(); float half = wide / 2, slope = 0.8f;
                foreach (int side in new[] { -1, 1 })
                    for (float y = y0 - half * slope; y < y1; y += 0.46f)
                    {
                        // from the middle (y) out and up, cut at the gate's edges
                        float x0 = math.max(0, (y0 - y) / slope), x1 = math.min(half, (y1 - 0.2f - y) / slope); if (x1 < x0 + 0.05f) continue;
                        foreach (var (x, up) in new[] { (x0, 0f), (x1, 0f), (x1, 0.2f), (x0, 0.2f) }) { var q = a + d * (mid + side * x) + o; p.Add(new float3(q.x, y + x * slope + up, q.y)); }
                    }
                var f = new int[p.Count / 4][]; var r = new uint[f.Length]; for (int i = 0; i < f.Length; i++) { f[i] = new[] { 4 * i, 4 * i + 1, 4 * i + 2, 4 * i + 3 }; r[i] = Pale; }
                bodies.Add(new LandmarkBody { P = p.ToArray(), F = f, Rgb = r, Thin = true, MaxLod = 1 });
            }
            Striped(wn, ws, 3.63f, 3.4f, 0, 3.1f); On(wn, ws, 3.1f, 4.2f, 3.6f, 5.4f, Red);
            Striped(n, s, 24.6f, 2.6f, 2.1f, 4.4f);
            foreach (float y in new[] { 2.3f, 5.1f }) On(n, s, 15.1f, 15.7f, y, y + 1.1f, Dark);
            On(n, s, 20, 21.2f, 5.3f, 6.6f, Dark); On(n, s, 1.6f, 2.2f, 5.1f, 6.2f, Dark);
            // The yard's side, in no photo found: est. in the same manner.
            float2 es = new float2(5.4f, -18.7f), en = new float2(17.2f, 6.2f); Striped(es, en, 13.8f, 3, 0, 2.9f); On(es, en, 13.2f, 14.4f, 4.6f, 6.2f, Red);
            foreach (float x in new[] { 3f, 7.5f, 20, 24.5f }) foreach (float y in new[] { 1.8f, 5 }) On(es, en, x, x + 0.9f, y, y + 1.1f, Dark);
            var d0 = math.normalize(s - n); var step = n + d0 * 24.6f + new float2(d0.y, -d0.x) * 1.2f; var stack = (n + s) / 2 + new float2(6.3f, -2.6f) - d0 * 1.5f;
            return new LandmarkSpec
            {
                Name = "Kongsvinger festning, Arsenalet", Slug = "kongsvinger-arsenal", Type = 'w', Id = 547663195, Anchor = new double2(334330.53, 6677378.3), OneBase = true, Deep = true, Cladding = Cladding.Render, Cover = HouseStyles.RedTile, Trim = Pale,
                Clearing = new[] { new float3(2, -2, 17) }, Footprint = Ring(new[] { 4.1f, 11.2f, 1.4f, 6, -9.1f, 8.3f, -10.6f, 1.2f, -1.1f, -0.6f, -7.3f, -13.7f, 5.4f, -18.7f, 17.2f, 6.2f }), Bodies = bodies.ToArray(),
                Parts = new[]
                {
                    P(LandmarkRoof.Hipped, 0, Ridge, Ridge - Eaves, -1, 0, Yellow, Tiles, 0, 2, 4.1f, 11.2f, -7.3f, -13.7f, 5.4f, -18.7f, 17.2f, 6.2f),
                    P(LandmarkRoof.Gable, 0, 6.5f, 3.9f, -1, 0, Yellow, 0x9a5a44, 0, 2, 2, 5.9f, -9.1f, 8.3f, -10.6f, 1.2f, 0.5f, -1.2f),
                    Block(stack.x, stack.y, 1.2f, 0.9f, 25, LandmarkRoof.Flat, Ridge - 1, Ridge + 0.9f, 0, 0x9c6a52, 0x5a4a44, 0, 1),
                    Block(step.x, step.y, 3.4f, 2.4f, 25, LandmarkRoof.Flat, 0, 2.05f, 0, 0x8c877c, 0x8a7a66, 0, 1),   // the landing at the raised gate
                },
                Src = "OSM w547663195 (outline); colours, hipped tiled roof, wing, striped gates and openings of the west side from the photo commons File:Kongsvinger_festning_arsenal.JPG (1737); heights est. from it by the outline's length; "
                    + "the openings to the yard are in no photo found and are est.",
            };
        }

        /// <summary>Ureddplassen on Fv17: the toilet under a wave of concrete, the terrace with benches of Fauske marble, the memorial to the submarine Uredd.</summary>
        static LandmarkSpec Ureddplassen()
        {
            const float Y = 8.4f; var at = new double2(440248.49, 7426508.65);
            float2 X(double e, double n) => (float2)(new double2(440000 + e, 7426000 + n) - at);
            float[] Up(params float[] q) { for (int i = 1; i < q.Length; i += 2) q[i] += Y; return q; }
            LandmarkPart Stone(double e, double n, float len, float wid, float az, float foot, float h, uint rgb, byte lod) { var c = X(e, n); return Block(c.x, c.y, len, wid, az, LandmarkRoof.Flat, foot, h, 0, rgb, rgb, 0, lod); }
            var ps = new System.Collections.Generic.List<LandmarkPart>();
            foreach (var (e, n, az) in new[] { (239.8, 517.6, 108f), (236.2, 516.6, 108f), (240.6, 514.8, 108f), (233.2, 518, 104f), (236.8, 514.0, 108f) }) ps.Add(Stone(e, n, 2.4f, 0.85f, az, 8.3f, 9.1f, FauskeMarble, 1));
            ps.Add(Stone(199, 523, 1, 0.7f, 100, 8, 11.6f, FauskeMarble, 2)); ps.Add(Stone(199, 523, 1.1f, 0.12f, 100, 11.6f, 12.3f, 0x2b2c2c, 0));   // the memorial; its sculpture (an artwork) only as a dark shape
            return new LandmarkSpec
            {
                Name = "Ureddplassen", Slug = "ureddplassen", Deep = true, Clearing = new[] { new float3(-4f, 3f, 13f), new float3(-20f, 9f, 13f), new float3(-36f, 13f, 13f), new float3(-46f, 14f, 9f) }, Type = 'w', Id = 653077898, Anchor = at, Footprint = Ring(new[] { 0.52f, 2.63f, -2.1f, 1.46f, -0.64f, -2.59f, 2.18f, -1.41f }), Asl = true, NoPad = true, Cladding = Cladding.Render, Parts = ps.ToArray(),
                Sweeps = new[] { new LandmarkSweep { At = new float2(0.07f, -0.62f), Az = 157.7f, Width = 3.6f, Thick = 0.28f, Rgb = Concrete, Glass = new float3(0, 4.35f, 0.45f), GlassRgb = FrostedGlass, FrameRgb = 0x2a2c2d,
                    Section = Up(-2.6f, -0.3f, -2.05f, 1.1f, -1.6f, 2.5f, -1.15f, 3.45f, -0.5f, 3.9f, 0.3f, 4, 1.5f, 3.75f, 3, 3.2f, 4.1f, 2.75f, 4.7f, 2.35f, 4.95f, 1.8f, 4.85f, 1.2f, 4.65f, 0.65f, 4.85f, 0.1f, 5.3f, -0.2f) } },
                Paving = new[] { new LandmarkPaving { Rgb = 0xa19f98, Y = new[] { 8.5f, 8.45f, 8.55f, 8.55f, 8.5f, 8.42f, 8.4f, 8.35f },
                    Left = new[] { X(197, 520.2), X(206, 520.8), X(214, 519), X(223.2, 516.6), X(237.8, 512.8), X(244.4, 508.5), X(246.9, 503), X(248, 500.8) },
                    Right = new[] { X(197.6, 524.6), X(207, 523.6), X(216, 522.5), X(225.3, 521.3), X(240.5, 519.2), X(251.2, 513.2), X(253.2, 506.5), X(253.4, 501) } } },
                Pads = new[]
                {
                    new LandmarkPad { A = X(199, 522), B = X(224, 519), Half = 2.2f, Shoulder = 2, Ha = 8.42f, Hb = 8.5f }, new LandmarkPad { A = X(224, 519), B = X(240, 516), Half = 3.2f, Shoulder = 2, Ha = 8.5f, Hb = 8.5f },
                    new LandmarkPad { A = X(240, 516), B = X(250.2, 506), Half = 4, Shoulder = 2, Ha = 8.5f, Hb = 8.36f }, new LandmarkPad { A = X(250.2, 506), B = X(250.8, 502), Half = 3, Shoulder = 2, Ha = 8.36f, Hb = 8.34f },
                },
                Src = "OSM w653077898 (4.4 x 3.05 m); place, height 4.0 m and slope of the wave, terrace and shore from Kartverket's DOM/DTM on this machine (raw/dom1, raw/dtm2, CC BY 4.0; the building stands 2.6 m south of OSM's outline); "
                    + "the wave's section, glass and benches from photos at nasjonaleturistveger.no and hza.no; architects Haugen/Zohar, 2018; benches' places est.; the steps down to the shore are not built (the ground drawn there is too coarse)",
            };
        }

        /// <summary>Tautra kloster: thick ragged walls of the abbey church, up to some 6 m.</summary>
        static LandmarkSpec Tautra() => new LandmarkSpec
        {
            Name = "Tautra kloster", Slug = "tautra", Stone = 0.2f, Deep = true, Clearing = new[] { new float3(4f, 1f, 27f) }, Type = 'p', Anchor = new double2(282815, 7058116), Cladding = Cladding.Render, Hide = new long[] { 342251858, 342251859, 342251860, 342251861 },
            Ruins = new[]
            {
                Wall(12.5f, 8.1f, -3.1f, 9.3f, 2.6f, new[] { 0, 2.6f, 1.6f, 4.4f, 3, 5.8f, 5.8f, 5.2f, 8.2f, 3.4f, 9.6f, 4.7f, 12.4f, 5.5f, 14.2f, 3.1f }, 3.6f, 1.3f, 1.6f, 2.6f, 10.6f, 1.3f, 1.6f, 2.4f),   // north, two windows
                Wall(-4.5f, -4.1f, 6.1f, -5.1f, 2.7f, new[] { 0, 1.6f, 2.2f, 2.8f, 4.8f, 2.1f, 7.6f, 1.2f }),
                Wall(-16, -3.6f, -6.8f, -4.2f, 2.4f, new[] { 0, 3.6f, 2.6f, 4.8f, 5.2f, 3.3f, 7.4f, 1.9f }),
                Wall(-15.1f, 9.7f, -16, -3.6f, 2.9f, new[] { 0, 3.9f, 3, 5.2f, 5.6f, 4.3f, 8.4f, 2.7f, 11, 4.1f }, 5.9f, 1.4f, 0, 2.5f),
                Wall(-5.4f, 9.1f, -15.1f, 9.7f, 2.6f, new[] { 0, 1.8f, 1.8f, 3.2f, 4.4f, 5, 7.6f, 4.2f }),
                Wall(7.6f, -6.2f, 21, -7.4f, 3, new[] { 0, 1.5f, 2.4f, 2.7f, 5.6f, 4.3f, 8.6f, 5.4f, 11.8f, 4.5f }, 9.2f, 1.2f, 1.5f, 2.4f),
                Wall(21, -7.4f, 22.3f, 7.5f, 2.5f, new[] { 0, 4.6f, 2.8f, 5.9f, 5.4f, 4.1f, 9.6f, 5.6f, 12.4f, 4.7f }, 6.4f, 1.5f, 1.4f, 2.4f),
                Wall(22.3f, 7.5f, 13.5f, 8.1f, 2.6f, new[] { 0, 4.8f, 2.4f, 3.5f, 5, 2.2f, 7.2f, 1.4f }),
            },
            Src = "OSM w342251858-61 (the walls as mapped); no.wikipedia Tautra kloster (photos: grey rubble, ragged, windows in the north wall); heights, steps and the openings' places est.",
        };

        /// <summary>Lysekloster: the low walls of the abbey as they were laid bare, and the arcade of its cloister.</summary>
        static LandmarkSpec Lysekloster()
        {
            LandmarkPart Q(float h, params float[] xy) => new LandmarkPart { Ring = Ring(xy), H = h, StoneTo = h, Wall = RubbleC, RoofRgb = WallTop, DirDeg = -1, MaxLod = 2, Solid = true };
            LandmarkRuin Arcade(LandmarkRuin w) { w.Ashlar = true; return w; }
            float[] Arches(float len) { int n = (int)((len - 0.35f) / 1.25f); var g = new float[4 * n]; for (int i = 0; i < n; i++) { g[4 * i] = 0.35f + 1.25f * i; g[4 * i + 1] = 0.9f; g[4 * i + 2] = 0.55f; g[4 * i + 3] = 1.55f; } return g; }
            return new LandmarkSpec
            {
                Name = "Lysekloster", Slug = "lysekloster", Stone = 0.22f, Deep = true, Clearing = new[] { new float3(-1f, 0f, 36f) }, Type = 'p', Anchor = new double2(-30219, 6715416), Cladding = Cladding.Render, Cover = HouseStyles.Slate,
                Hide = new long[] { 914439696, 914439697, 914439698, 914439699, 914439700, 914439701, 914439702, 914439703, 914439704, 914439705, 914439706, 1040823133 },
                Parts = new[]
                {
                    Q(1.6f, -16.9f, 28.7f, -18.1f, 24.3f, -16.8f, 23.8f, -15.7f, 26.8f, 13.8f, 19.5f, 14.1f, 20.7f, 11.6f, 21.6f, 12.9f, 25.0f, 23.0f, 22.6f, 22.2f, 19.4f, 16.1f, 20.4f, 15.3f, 19.0f, 22.6f, 17.2f, 20.8f, 9.2f, 17.6f, 10.1f, 17.3f, 8.7f, 22.0f, 7.3f, 24.9f, 18.3f, 23.4f, 18.8f, 25.2f, 23.5f, 11.7f, 27.2f, 10.3f, 21.8f),
                    Q(1.3f, 7.4f, 9.5f, 6.9f, 4.6f, 6.0f, 4.7f, 5.7f, 3.4f, 17.4f, 0.4f, 15.9f, -5.9f, 13.7f, -5.4f, 13.7f, -4.8f, 12.5f, -4.6f, 12.1f, -5.1f, 5.8f, -3.6f, 5.9f, -2.3f, 5.2f, -2.1f, 4.2f, -2.6f, 3.9f, -4.8f, 4.4f, -5.5f, 5.5f, -4.7f, 12.0f, -6.0f, 11.3f, -8.2f, 5.0f, -6.9f, 4.3f, -5.9f, 3.0f, -8.0f, 12.2f, -9.8f, 13.3f, -6.5f, 17.0f, -7.3f, 18.8f, 1.1f, 15.3f, 2.0f, 15.5f, 3.0f, 19.2f, 2.3f, 19.6f, 4.4f, 18.3f, 4.7f, 18.2f, 4.0f, 15.4f, 4.5f, 15.1f, 5.2f, 8.4f, 5.8f, 8.0f, 6.6f, 8.8f, 8.7f),
                    Q(1f, 10.2f, -13.0f, 10.4f, -11.9f, 3.7f, -10.3f, 1.1f, -20.6f, -0.4f, -20.3f, 2.6f, -8.9f, 10.4f, -11.1f, 10.6f, -10.6f, 11.9f, -10.9f, 12.9f, -11.7f, 11.3f, -13.3f),
                    Q(1f, 9.7f, -13.7f, 7.2f, -24.6f, 0.8f, -23.1f, 0.9f, -22.1f, -0.6f, -21.4f, -1.0f, -23.5f, -1.7f, -23.4f, -2.0f, -24.4f, 8.8f, -27.6f, 9.1f, -26.5f, 8.3f, -26.1f, 9.2f, -25.8f, 9.4f, -23.1f, 10.1f, -23.5f, 10.5f, -21.8f, 9.6f, -21.9f, 10.2f, -19.8f, 11.3f, -20.1f, 11.5f, -18.5f, 10.3f, -18.1f, 10.9f, -16.2f, 11.3f, -16.4f, 11.4f, -13.9f),
                    Q(0.8f, -3.5f, -5.8f, 1.6f, -7.1f, 1.4f, -8.1f, -4.0f, -7.2f),
                    Q(1.1f, -0.9f, -9.0f, -3.1f, -17.1f, -5.3f, -16.6f, -5.8f, -17.2f, -6.1f, -16.3f, -9.1f, -15.5f, -9.9f, -16.1f, -10.0f, -15.4f, -10.9f, -15.3f, -10.7f, -14.1f, -11.7f, -13.8f, -11.9f, -14.8f, -14.4f, -14.2f, -14.7f, -15.4f, -0.1f, -19.2f, 0.2f, -18.1f, -2.1f, -17.7f, -1.4f, -14.4f, -0.2f, -14.7f, -0.4f, -16.5f, 0.2f, -16.5f, 1.2f, -9.7f, 0.3f, -9.1f, 0.8f, -9.9f, -0.7f, -12.2f, 0.0f, -9.1f),
                    Q(1f, -11.4f, -12.8f, -10.1f, -5.7f, -19.7f, -3.8f, -19.3f, -2.3f, -16.8f, -2.8f, -16.7f, -2.0f, -15.3f, -2.2f, -15.3f, -2.9f, -13.5f, -3.4f, -13.6f, -4.2f, -12.8f, -4.3f, -12.7f, -3.5f, -4.7f, -5.7f, -5.1f, -6.5f, -6.9f, -6.5f, -7.3f, -9.1f, -8.0f, -8.9f, -7.9f, -5.9f, -8.7f, -6.1f, -10.0f, -11.9f, -10.5f, -13.0f),
                    Q(0.8f, -15.7f, -5.4f, -18.2f, -13.2f, -28.1f, -11.0f, -28.5f, -12.3f, -15.8f, -15.3f, -15.4f, -14.1f, -16.9f, -13.5f, -14.6f, -6.8f, -14.6f, -5.8f),
                    Q(1.2f, -16.3f, -0.7f, -12.3f, 15.6f, -15.7f, 16.6f, -15.5f, 18.0f, 0.6f, 13.9f, 1.1f, 12.7f, -10.6f, 15.1f, -11.9f, 8.6f, -13.5f, 5.2f, -14.2f, -0.3f, -14.9f, -1.3f),
                    Q(1.4f, 2.4f, 13.7f, 2.1f, 12.3f, 15.2f, 8.8f, 16.2f, 8.8f, 16.5f, 9.6f, 15.1f, 10.7f),
                },
                Ruins = new[] { Arcade(Wall(4.2f, 8.4f, -8.6f, 11.7f, 0.5f, new[] { 0, 2.4f }, Arches(13.2f))), Arcade(Wall(1.8f, -1.4f, 4.2f, 8.4f, 0.5f, new[] { 0, 2.4f }, Arches(10.1f))) },
                Src = "OSM w914439696-706, w1040823133 (walls as mapped, corners under 0.45 m left out) and the arcade's lines; no.wikipedia Lysekloster: cloister of nearly 20 x 20 m with round arches on a low wall, pairs of columns; heights est. from photos",
            };
        }
    }
}
