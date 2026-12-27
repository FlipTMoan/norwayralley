using System.Collections.Generic;
using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>
    /// The famous landmarks (plan_20261214_landmarks §2–§3), reviewed by hand. The OSM shapes (building:part outlines and heights,
    /// footprints, city walls; © OpenStreetMap contributors, ODbL) are in <c>LandmarkTable.Osm.g.cs</c>; the corrections, colours, bespoke
    /// shapes and sources are here. Sources in <see cref="LandmarkSpec.Src"/>: SNL = Store norske leksikon, WP = Wikipedia, LHW =
    /// lokalhistoriewiki, OSM = the extract of 2026-12-08, "ref NN" = file NN in ~/rally-bake/raw/landmark-refs (reference only, never
    /// shipped), est. = estimated from the references. Everything ships in the code: no landmark data is fetched at run time.
    /// </summary>
    public static partial class LandmarkTable
    {
        static float2[] Ring(float[] xy)
        {
            var r = new float2[xy.Length / 2];
            for (int i = 0; i < r.Length; i++) r[i] = new float2(xy[2 * i], xy[2 * i + 1]);
            return r;
        }

        static LandmarkPart P(LandmarkRoof roof, float minH, float h, float roofH, float dir, int across, uint wall, uint roofRgb, byte mat, byte maxLod, params float[] xy)
            => new LandmarkPart { Roof = roof, MinH = minH, H = h, RoofH = roofH, DirDeg = dir, Across = across != 0, Wall = wall, RoofRgb = roofRgb, Mat = mat, MaxLod = maxLod, Ring = Ring(xy) };

        /// <summary>An oriented block: centre, length along <paramref name="azDeg"/> (compass), width across.</summary>
        static LandmarkPart Block(float cx, float cy, float len, float wid, float azDeg, LandmarkRoof roof, float minH, float h, float roofH, uint wall, uint roofRgb, byte mat = 0, byte maxLod = 2)
        {
            float a = math.radians(azDeg);
            float2 u = new float2(math.sin(a), math.cos(a)) * len * 0.5f, v = new float2(math.cos(a), -math.sin(a)) * wid * 0.5f, c = new float2(cx, cy);
            return new LandmarkPart { Roof = roof, MinH = minH, H = h, RoofH = roofH, DirDeg = -1, Wall = wall, RoofRgb = roofRgb, Mat = mat, MaxLod = maxLod, Ring = new[] { c - u - v, c + u - v, c + u + v, c - u + v } };
        }

        /// <summary>An n-gon tower or cone (radius to the corners).</summary>
        static LandmarkPart Round(float cx, float cy, float r, int sides, LandmarkRoof roof, float minH, float h, float roofH, uint wall, uint roofRgb, byte maxLod = 2)
        {
            var ring = new float2[sides];
            for (int i = 0; i < sides; i++) { float a = 2 * math.PI * i / sides; ring[i] = new float2(cx + r * math.cos(a), cy + r * math.sin(a)); }
            return new LandmarkPart { Roof = roof, MinH = minH, H = h, RoofH = roofH, DirDeg = -1, Wall = wall, RoofRgb = roofRgb, MaxLod = maxLod, Ring = ring };
        }

        static LandmarkPart[] Recolour(LandmarkPart[] ps, uint? wall = null, uint? roof = null, byte? mat = null)
        {
            for (int i = 0; i < ps.Length; i++) { if (wall.HasValue) ps[i].Wall = wall.Value; if (roof.HasValue) ps[i].RoofRgb = roof.Value; if (mat.HasValue) ps[i].Mat = mat.Value; }
            return ps;
        }

        static LandmarkPart[] Join(params LandmarkPart[][] lists)
        {
            var l = new List<LandmarkPart>();
            foreach (var x in lists) l.AddRange(x);
            return l.ToArray();
        }

        static LandmarkWall[] Walls(float[][] lines, float height, float bottom, float top)
        {
            var w = new LandmarkWall[lines.Length];
            for (int i = 0; i < lines.Length; i++) w[i] = new LandmarkWall { Line = Ring(lines[i]), Height = height, Base = bottom, Top = top };
            return w;
        }

        const uint Soapstone = 0x80867c, Stone = 0xa9a497, Copper = 0x6c9a85, White = 0xeeece6, Slate = 0x4a4b50, Glass = 0x7f97a8;

        // ---- Records ----------------------------------------------------------------------------------------------------------

        static LandmarkSpec Nidarosdomen()
        {
            var ps = NidarosdomenParts();
            for (int i = 0; i < ps.Length; i++)
            {
                // The crossing spire (OSM 38 → 82 m): 87 m over the ground, measured in 2016 (SNL; earlier given as 91 m).
                if (ps[i].MinH > 37 && ps[i].H > 80) { ps[i].H = 87; ps[i].RoofH = 49; }
                // The west front's screen (OSM flat parts 23 m high, 1–2 m deep): the niche grid, empty (the statues are artworks).
                if (ps[i].Roof == LandmarkRoof.Flat && math.abs(ps[i].H - 23) < 0.6f) ps[i].Mat = 3;
                // Soapstone (kleberstein), grey-green, darker than OSM's building:colour (refs 01–02); the stone roofs and caps too.
                if (ps[i].Wall == 0xc3c0b9) ps[i].Wall = Soapstone;
                if (ps[i].RoofRgb == 0xc3c0b9) ps[i].RoofRgb = Soapstone;
            }
            return new LandmarkSpec
            {
                Name = "Nidarosdomen", Slug = "nidarosdomen", Type = 'w', Id = 417245741, Anchor = NidarosdomenCentroid, Footprint = Ring(NidarosdomenFootprint), Parts = ps,
                Cladding = Cladding.Render, Cover = HouseStyles.MetalGrey,
                Src = "OSM w417245741 footprint 102 × 51 + 120 building:part (nave 35 m with a 12 m copper roof, choir 32, transepts 26, "
                    + "west towers 36, crossing tower 38, octagon 36); SNL 102 × 50 m, crossing spire 87 m (2016); soapstone grey-green (colour from refs 01–02, not OSM's light grey), green "
                    + "copper (WP no, OSM building:colour); west front niches empty (statues are artworks, plan §5); refs 01–03",
            };
        }

        static LandmarkSpec Akershus()
        {
            // OSM measures the castle from the quay below its rock (a 10 m base part); the terrain model already holds the rock, so the
            // parts on it stand 10 m lower. The parts at the quay level (min 0) stay.
            var ps = AkershusParts();
            for (int i = 0; i < ps.Length; i++)
                if (ps[i].MinH >= 9.9f) { ps[i].MinH -= 10; ps[i].H -= 10; }
            return new LandmarkSpec
            {
                Name = "Akershus slott", Slug = "akershus", Type = 'r', Id = 13931023, Anchor = AkershusCentroid, Footprint = Ring(AkershusFootprint), Parts = ps,
                Cladding = Cladding.Render, Cover = HouseStyles.RedTile,
                Src = "OSM r13931023 (building=castle, stone) 117 × 54 + 24 building:part: wings 19–31 m and Blåtårnet/Romeriketårnet 31 m "
                    + "with copper spires to 36 m, all over a 10 m base (dropped: the DTM holds the rock); WP no: grey stone, rendered brick "
                    + "wings; colours refs 04–06",
            };
        }

        static LandmarkSpec AkershusWalls() => new LandmarkSpec
        {
            Name = "Akershus festning", Slug = "akershus-festning", Type = 'p', Anchor = AkershusWallsAnchor,
            Walls = Walls(AkershusWallsLines, 7f, 7f, 3f),
            Src = "OSM barrier=city_wall lines (29, material=stone) of r12391390; height 7 m est. from refs 04–06 (no published wall height)",
        };

        static LandmarkSpec Ishavskatedralen() => new LandmarkSpec
        {
            Name = "Ishavskatedralen", Slug = "ishavskatedralen", Type = 'r', Id = 21003810, Anchor = IshavskatedralenCentroid, Footprint = Ring(IshavskatedralenFootprint),
            // Walls 1 m, then the panels as steep A-frames: their gable ends are the glass strips between the steps.
            Parts = Recolour(IshavskatedralenParts(), wall: 0xc9d3d8, roof: 0xf1f1ee, mat: 1),
            Cover = HouseStyles.MetalGrey, Trim = 0xe9e9e6,
            Src = "OSM r21003810 + 11 gabled building:part (ridges 17.5 → 35 m in 2.5 m steps, eaves 1 m); WP no: west front 35 m, "
                + "aluminium cladding white/pearl grey, 1965 Jan Inge Hovig; the east mosaic (Sparre) is an artwork, not copied; refs 07–09",
        };

        static LandmarkSpec Operahuset()
        {
            var ps = OperahusetParts();
            for (int i = 0; i < ps.Length; i++)
            {
                if (ps[i].Mat == 0) ps[i].Wall = White;
                // The roof is white marble and aluminium all over, the glass foyer's sloping top too (refs 10–12; OSM has dark greys).
                ps[i].RoofRgb = 0xf2f0ea;
                // The fly tower (OSM 35 m): about 1.8 × the 20 m stage roof in ref 12 → 36 m over the plaza; light aluminium.
                if (ps[i].H > 34) { ps[i].H = 36; ps[i].Wall = 0xe4e3de; }
            }
            return new LandmarkSpec
            {
                Name = "Operahuset", Slug = "operahuset", Type = 'w', Id = 810259696, Anchor = OperahusetCentroid, Footprint = Ring(OperahusetFootprint), Parts = ps, NoPad = true,
                Cover = HouseStyles.Membrane, Trim = 0xd9dcdc,
                Src = "OSM w810259696 228 × 122 + 13 building:part (glass foyer 20–23 m skillion to the water, stage 20 m, fly tower 35 m → 36 m from ref 12; the 54 m sometimes quoted is taken to include the stage basement, unverified); "
                    + "WP no 207 × 110 m, white Carrara marble and white aluminium, glass foyer; fly-tower relief and \"She Lies\" are artworks, "
                    + "not copied; refs 10–12",
            };
        }

        static LandmarkSpec Holmenkollbakken() => new LandmarkSpec
        {
            Name = "Holmenkollbakken", Slug = "holmenkollbakken", Type = 'w', Id = 173145217, Anchor = HolmenkollbakkenCentroid, Footprint = Ring(HolmenkollbakkenFootprint),
            Parts = Recolour(HolmenkollbakkenParts(), wall: 0xb9bec2, roof: 0x9aa0a4, mat: 2), Hide = HolmenkollbakkenHide,
            Shape = LandmarkShape.Inrun, Args = new[] { 7f, 3f }, NoPad = true, OneBase = true,
            Src = "OSM w173145217 (ski_jump, steel) + 14 building:part (the tower stacked 10 → 60 m); WP en: 64 m superstructure, in-run "
                + "97 m at up to 36°; steel mesh screen est. light grey from refs 13–14; the King Olav statue is an artwork, not copied",
        };

        static LandmarkSpec Slottet()
        {
            var ps = Recolour(SlottetParts(), wall: 0xeadfc0, roof: 0x6f7472);
            for (int i = 0; i < ps.Length; i++)
            {
                // The wings: low hipped roofs, not flat (refs 15–16 and the view from above).
                if (ps[i].Roof == LandmarkRoof.Flat && ps[i].MinH > 7) { ps[i].Roof = LandmarkRoof.Hipped; ps[i].RoofH = 2.5f; }
                // The main wing: OSM's 8-corner outline (a 3 m step at the back) made the generic roof fold in on itself; the 101 × 25 m
                // block (WP no 100.8 × 24.1) under one low hipped roof.
                if (ps[i].Roof == LandmarkRoof.Hipped && ps[i].Ring.Length == 8) ps[i].Ring = Block(8.1f, -5.2f, 100.6f, 25.4f, 33.7f, LandmarkRoof.Flat, 0, 0, 0, 0, 0).Ring;
            }
            // The portico's six columns (WP no) under its pediment (OSM 19–25 m), at the main wing's east front (facing Karl Johan),
            // 1.2 m in from the outer edge (17.4, −26.6) → (31.6, −5.5), from the terrace (8 m) up; spacing est. from ref 15.
            var cols = new LandmarkPart[6];
            float2 e0 = new float2(17.43f, -26.63f), e1 = new float2(31.59f, -5.52f), inward = math.normalize(new float2(-(e1 - e0).y, (e1 - e0).x));
            for (int i = 0; i < 6; i++)
            {
                var q = math.lerp(e0, e1, (i + 0.5f) / 6f) + inward * 1.2f;
                cols[i] = Round(q.x, q.y, 0.65f, 8, LandmarkRoof.Flat, 8f, 19f, 0, 0xf4f0e6, 0xf4f0e6, 1);
            }
            ps = Join(ps, cols);
            return new LandmarkSpec
            {
                Name = "Det kongelige slott", Slug = "slottet", Type = 'r', Id = 12267199, Anchor = SlottetCentroid, Footprint = Ring(SlottetFootprint), Parts = ps,
                Windows = 3.6f, Storey = 5.5f, Cladding = Cladding.Render, Cover = HouseStyles.MetalGrey, Trim = 0xf4f0e6,
                Src = "OSM r12267199 + building:part relations (main wing 101 × 28, 25 m, drawn as a 101 × 25 m block; wings 41 × 15, 16 m with low hipped roofs; portico 25 m on six columns; base 8 m); "
                    + "WP no 100.8 × 24.1 × 23 m, wings 40.7 × 14.3 × 16 m; colour cream from refs 15–16 (not in the text sources)",
            };
        }

        static LandmarkSpec Stortinget() => new LandmarkSpec
        {
            Name = "Stortinget", Slug = "stortinget", Type = 'w', Id = 29132806, Anchor = StortingetCentroid, Footprint = Ring(StortingetFootprint),
            Parts = Recolour(StortingetParts(), wall: 0xd8bd86),
            Windows = 3.4f, Storey = 5.5f, Cladding = Cladding.Brick, Cover = HouseStyles.MetalGrey, Trim = 0xcfc6b4,
            Src = "OSM w29132806 + 7 building:part (wings 18–20 m with copper roofs, the round hall 27 × 27, 22 m); WP no: yellow brick, "
                + "grey details, granite base; the lions are artworks, not copied; refs 17–18",
        };

        static LandmarkSpec Radhuset() => new LandmarkSpec
        {
            Name = "Oslo rådhus", Slug = "radhuset", Type = 'w', Id = 24900009, Anchor = RadhusetCentroid, Footprint = Ring(RadhusetFootprint),
            Parts = Recolour(RadhusetParts(), wall: 0x8c4c3c, roof: 0x5a4a44),
            Windows = 2.6f, Storey = 3.3f, Cladding = Cladding.Brick, Cover = HouseStyles.MetalGrey, Trim = 0xd8d2c4,
            Src = "OSM w24900009 (height 66) + building:part (towers 20 levels, block 27 m); WP no: towers 63 m (west) and 66 m (east), tops "
                + "level, red brick; clock, reliefs and sculptures are artworks, not copied; refs 19–20",
        };

        static LandmarkSpec StavangerDomkirke()
        {
            var ps = StavangerDomkirkeParts();
            for (int i = 0; i < ps.Length; i++)
            {
                ps[i].Wall = 0x96938a;
                ps[i].RoofRgb = ps[i].Roof == LandmarkRoof.Pyramid && ps[i].H > 20 ? Copper : 0x55585a;
            }
            return new LandmarkSpec
            {
                Name = "Stavanger domkirke", Slug = "stavanger-domkirke", Type = 'w', Id = 31763779, Anchor = StavangerDomkirkeCentroid, Footprint = Ring(StavangerDomkirkeFootprint), Parts = ps,
                Cladding = Cladding.Render, Cover = HouseStyles.Slate,
                Src = "OSM w31763779 66 × 22 + 9 building:part (nave 19 m, aisles 10 m, east towers 26 m with 10 m pyramids); WP no: nave "
                    + "25.8 × 18, choir 20.5 × 8 m, black slate roof; grey stone and green spires from refs 27–28, 29s",
            };
        }

        static LandmarkSpec Hakonshallen() => new LandmarkSpec
        {
            Name = "Håkonshallen", Slug = "hakonshallen", Type = 'w', Id = 26249100, Anchor = HakonshallenCentroid, Footprint = Ring(HakonshallenFootprint),
            Parts = new[] { P(LandmarkRoof.Gable, 0, 25, 9, -1, 0, 0x8f8b82, 0x4a4b50, 0, 2, HakonshallenFootprint) },
            Cladding = Cladding.Render, Cover = HouseStyles.Slate,
            Src = "OSM w26249100 (height 25, roof:height 9, gabled, stone); LHW 37 × 16.4 m, hall 17 m to the ridge on the upper floor; "
                + "grey rubble stone, steep gables from ref 24",
        };

        static LandmarkSpec Rosenkrantztarnet() => new LandmarkSpec
        {
            Name = "Rosenkrantztårnet", Slug = "rosenkrantztarnet", Type = 'w', Id = 487618640, Anchor = RosenkrantztarnetCentroid, Footprint = Ring(RosenkrantztarnetFootprint),
            Parts = Recolour(RosenkrantztarnetParts(), wall: 0x9b968b, roof: 0x55585a),
            Cladding = Cladding.Render, Cover = HouseStyles.Slate,
            Src = "OSM w487618640 + 3 building:part (22 m, gabled top to 28 m, onion turret to 26 m); WP no: parapet, onion-domed stair "
                + "turret; height not published; refs 25–26",
        };

        static LandmarkSpec Frammuseet() => new LandmarkSpec
        {
            Name = "Frammuseet", Slug = "frammuseet", Type = 'w', Id = 128980495, Anchor = FrammuseetCentroid, Footprint = Ring(FrammuseetFootprint),
            Parts = Recolour(FrammuseetParts(), wall: 0x8a8a84, roof: 0xb8a173),
            Cover = HouseStyles.MetalGrey,
            Src = "OSM w128980495 + building:part (A-frame 50 × 26, 26 m, the roof from the ground); frammuseum.no: 1936 A-frame; colour "
                + "golden from ref 44",
        };

        static LandmarkSpec Gjoa() => new LandmarkSpec
        {
            Name = "Gjøa-bygget", Slug = "gjoa", Type = 'w', Id = 360595435, Anchor = GjoaCentroid, Footprint = Ring(GjoaFootprint),
            Parts = new[] { P(LandmarkRoof.Gable, 0, 19, 19, -1, 0, 0x8a8a84, 0xb8a173, 0, 2, GjoaFootprint) },
            Cover = HouseStyles.MetalGrey,
            Src = "OSM w360595435 (height 19, roof:height 19, gabled); frammuseum.no 2013, similar in shape and colour to the Fram building",
        };

        static LandmarkSpec RorosKirke()
        {
            // The body to 11 m with a steep hipped (mansard-like) roof of tarred shingles; the tower at the south-south-east end (main
            // entrance, WP no), white with dark corners, three stages and a lantern (heights est. from refs 40–41: no source gives them).
            const uint Wh = 0xefede6, Dark = 0x2e2d2b;
            return new LandmarkSpec
            {
                Name = "Røros kirke", Slug = "roros-kirke", Type = 'w', Id = 165624467, Anchor = RorosKirkeCentroid, Footprint = Ring(RorosKirkeFootprint),
                Parts = new[]
                {
                    P(LandmarkRoof.Hipped, 0, 20, 9, -1, 0, Wh, 0x3a3631, 0, 2, RorosKirkeFootprint),
                    Block(3.3f, -21.3f, 7.5f, 7.5f, 352, LandmarkRoof.Flat, 0, 27, 0, Wh, Wh),
                    Block(3.3f, -21.3f, 5.6f, 5.6f, 352, LandmarkRoof.Flat, 27, 34, 0, Wh, Wh),
                    Block(3.3f, -21.3f, 3.8f, 3.8f, 352, LandmarkRoof.Pyramid, 34, 42, 4, Dark, Dark),
                    Round(3.3f, -21.3f, 0.6f, 6, LandmarkRoof.Pyramid, 42, 46, 4, Dark, Dark, 1),
                },
                Windows = 4.2f, Storey = 9f, Cladding = Cladding.Render, Cover = HouseStyles.DarkTile, Trim = Dark,
                Src = "OSM w165624467 51 × 30; WP no: 1784, slate stone whitewashed, dark corners, half-hipped mansard of tarred shingles, "
                    + "tower with lantern at the south-east entrance; tower heights est. from refs 40–41 (not published)",
            };
        }

        static LandmarkSpec Nordkapphallen() => new LandmarkSpec
        {
            Name = "Nordkapphallen", Slug = "nordkapphallen", Type = 'w', Id = 29378511, Anchor = NordkapphallenCentroid, Footprint = Ring(NordkapphallenFootprint),
            Parts = new[]
            {
                P(LandmarkRoof.Flat, 0, 7, 0, -1, 0, 0x8d8a83, 0x6b6a66, 0, 2, NordkapphallenFootprint),
                // The round restaurant's cone roof with the white sphere (UiT arkitekturguide), position and sizes est. from refs 51–52.
                Round(18, 6, 11, 12, LandmarkRoof.Pyramid, 0, 13, 5, 0x8d8a83, 0x5e5d59),
                // The sphere's drum starts where the cone is 5.5 m wide (10.5 m), not at its apex: from the road it hovered over the cone.
                Round(18, 6, 5.5f, 12, LandmarkRoof.Dome, 10.5f, 23, 5.5f, 0xf2f2f0, 0xf2f2f0),
            },
            Cladding = Cladding.Concrete, Cover = HouseStyles.Membrane,
            Src = "OSM w29378511 95 × 44; UiT arkitekturguide: 1958 hall of concrete and plateau stone, the 1990 round restaurant with a "
                + "cone roof and a white sphere; heights and the sphere's place est. from refs 51–52",
        };

        static LandmarkSpec NordkappGlobe() => new LandmarkSpec
        {
            // Wikidata 71.17100 N 25.78300 E → EPSG:25833. A simple open ring frame on a pillar and stepped plinth (owner 2026-12-14).
            Name = "Nordkapp globe", Slug = "nordkapp-globe", Type = 'p', Anchor = new double2(886602.42, 7931024.06),
            Shape = LandmarkShape.Globe, Args = new[] { 2.6f, 3.2f }, NoPad = true,
            Src = "Wikidata Q37686286 position; no.wiki Nordkapplatået: steel globe of meridian and parallel rings, 1978; sizes est. "
                + "from ref 53 (sphere about 5 m on a pillar and a stepped base)",
        };

        static LandmarkSpec LindesnesFyr() => new LandmarkSpec
        {
            Name = "Lindesnes fyr", Slug = "lindesnes-fyr", Type = 'p', Anchor = new double2(30321.91, 6454471.13),
            Shape = LandmarkShape.Lighthouse, Args = new[] { 16.1f, 2.1f }, NoPad = true,
            Src = "WP no/en 57.9825 N 7.0467 E; WP en/LHW: 1915 cast-iron tower 16.1 m, white with a red lantern, granite base; "
                + "diameter est. from refs 49–50",
        };

        static LandmarkSpec Stegastein() => new LandmarkSpec
        {
            Name = "Stegastein", Slug = "stegastein", Type = 'p', Anchor = new double2(78297.41, 6777679.13),
            Shape = LandmarkShape.Deck, Args = new[] { 30f, 4f }, NoPad = true, NoCollider = true,
            Src = "nasjonaleturistveger.no 60.90836 N 7.21279 E: deck 30 m out over the trees, glass end, laminated pine and steel (WP en); "
                + "width est. 4 m from refs 56–57s; heading = the steepest drop of the terrain from the anchor",
        };

        static LandmarkSpec Vikingskipet() => new LandmarkSpec
        {
            Name = "Vikingskipet", Slug = "vikingskipet", Type = 'w', Id = 28287844, Anchor = VikingskipetCentroid, Footprint = Ring(VikingskipetFootprint),
            Parts = new[] { P(LandmarkRoof.Flat, 0, 0.5f, 0, -1, 0, 0x7d8a92, 0x7d8a92, 0, 2, VikingskipetFootprint) },
            Shape = LandmarkShape.Hull, Args = new[] { 36f }, Cover = HouseStyles.MetalGrey,
            Src = "OSM w28287844 256 × 105; visitnorway: 250 × 110 m, 36 m high, glulam, an upturned ship's hull; grey from refs 38–39",
        };

        static LandmarkSpec TheTwist() => new LandmarkSpec
        {
            Name = "The Twist", Slug = "the-twist", Type = 'w', Id = 947867299, Anchor = TheTwistCentroid, Footprint = Ring(TheTwistFootprint),
            Shape = LandmarkShape.Twist, Args = new[] { 15f, 6.5f }, NoPad = true, NoCollider = true,
            Src = "OSM w947867299 109 × 19 (with the landings); WP no/designboom: 60 m span over the Randselva, turned 90°, aluminium "
                + "panels 40 cm wide; end sections est. from refs 42–43 (wide and low in the north, tall and narrow in the south)",
        };

        static LandmarkSpec Domkirkeodden() => new LandmarkSpec
        {
            Name = "Domkirkeodden vernebygg", Slug = "domkirkeodden", Type = 'w', Id = 83524057, Anchor = DomkirkeoddenCentroid, Footprint = Ring(DomkirkeoddenFootprint),
            Shape = LandmarkShape.Tent, Args = new[] { 17f, 2.5f },
            Src = "OSM w83524057 72 × 42 (glass); WP no/Pilkington: 1998 Lund & Slaatto, 2 600 m², 1 675 glass panes on thin steel, a "
                + "roof following the old nave with glass gables to a concrete base; ridge height est. 17 m from refs 54–55",
        };

        static LandmarkSpec FredrikstenWalls() => new LandmarkSpec
        {
            Name = "Fredriksten festning", Slug = "fredriksten", Type = 'p', Anchor = FredrikstenWallsAnchor,
            Walls = Walls(FredrikstenWallsLines, 6f, 6f, 2.5f),
            Src = "OSM barrier=city_wall lines (8) of w228874452; height 6 m est. from refs 32–33 (no published wall height)",
        };

        static LandmarkSpec VardohusWalls() => new LandmarkSpec
        {
            Name = "Vardøhus festning", Slug = "vardohus", Type = 'p', Anchor = VardohusWallsAnchor,
            Walls = Walls(VardohusWallsLines, 2.8f, 6f, 3f),
            Src = "OSM barrier=retaining_wall lines (6) of w653561700, the 8-pointed star; SNL/LHW: low earth ramparts, 1734–38; height "
                + "est. 2.8 m from refs 35–37",
        };

        static LandmarkSpec Munkholmen() => new LandmarkSpec
        {
            // The kastell on the island's top: the round cannon tower inside the crescent ring wall (both OSM building:part, no heights
            // mapped). The ring wall under a low roof (no.wiki: "ringmuren har fått tak"); the tower's pyramidal roof (OSM roof:shape),
            // rebuilt after the war. Heights est. (no published figure found): ring wall 7 m, tower 14 m + a 3 m roof.
            Name = "Munkholmen", Slug = "munkholmen", Type = 'w', Id = 88196557, Anchor = MunkholmenCentroid, Footprint = Ring(MunkholmenFootprint),
            Parts = new[]
            {
                P(LandmarkRoof.Flat, 0, 7, 0, -1, 0, 0x8f8b82, 0x5d6b4e, 0, 2, MunkholmenRingmuren),
                P(LandmarkRoof.Pyramid, 0, 17, 3, -1, 0, 0x8f8b82, 0x4a4b50, 0, 2, MunkholmenKanontarnet),
            },
            Cladding = Cladding.Render, Cover = HouseStyles.Slate,
            Src = "OSM w88196557 (building, 1674) 34 × 40 + building:part w1111886447 Ringmuren and w1111886448 Kanontårnet (round, r ≈ 10.3 m, "
                + "roof:shape pyramidal); no.wiki Munkholmen: round tower at the island's top, central tower 1671–74, conical roof removed by the "
                + "Germans and rebuilt after the war, ring wall roofed; heights est. 7 m / 17 m (not published); grey stone est.",
        };

        static LandmarkSpec MunkholmenWalls() => new LandmarkSpec
        {
            Name = "Munkholmen festning", Slug = "munkholmen-festning", Type = 'p', Anchor = MunkholmenWallsAnchor,
            Walls = Walls(MunkholmenWallsLines, 4f, 5f, 2.5f),
            Src = "OSM barrier=city_wall + historic=castle outline w88196568 (on the islet w15954621, all of it on land); height 4 m est. "
                + "(no published wall height; no.wiki: the 1800s sea-fort walls were cut down)",
        };

        static LandmarkSpec OlavTryggvason() => new LandmarkSpec
        {
            // OSM node 78348 (63.4304961 N 10.3950581 E) → EPSG:25833, the middle of Torvet; the pedestrian streets round it are ≥ 11 m away.
            Name = "Olav Tryggvason-monumentet", Slug = "olav-tryggvason", Type = 'p', Anchor = new double2(270337.90, 7041816.00),
            Shape = LandmarkShape.Column, Args = new[] { 18f }, NoPad = true,
            Src = "OSM n78348 (height 18, 1921, Wilhelm Rasmussen) and no.wiki Olav Tryggvason-monumentet: 18 m in all, the column's shadow is the "
                + "hour hand of the 1930 sundial on Torvet; steps, pedestal, shaft and figure proportions est.; the statue (Rasmussen d. 1965, an "
                + "artwork, plan §5) is not copied: a plain figure-sized stand-in",
        };

        static LandmarkSpec Vigelandsparken() => new LandmarkSpec
        {
            // Owner 2026-12-17: 59.92497 N 10.70788 E, the main gate on Kirkeveien → EPSG:25833. The installation's 850 m axis (WP no) runs
            // WNW from here over two coarse tiles (Reach): gate, bridge, fountain, Monolith plateau, Wheel of Life (World/VigelandPark).
            Name = "Vigelandsparken", Slug = "vigelandsparken", Type = 'p', Anchor = new double2(260165.38, 6650834.58),
            Shape = LandmarkShape.Park, Reach = 800f, NoPad = true, Hide = new long[] { 807787567 },
            Src = "OSM extract 2026-12-08 (VigelandPark.Data.g.cs): 7 gate nodes, bridge r11137268, fountain w488565859 (centre w807787567 hidden), "
                + "plateau r5325527/r5325526, Monolitten w807822129 (height 17), 121 artwork nodes (57 bridge bronzes, 8 children, 20 fountain groups, "
                + "36 granite groups), Livshjulet n260642493, 376 natural=tree, 311 footway runs; WP no Vigelandsanlegget: 850 m axis, 58 bronzes on the "
                + "granite bridge, Monolith just over 17 m, 121 figures, Wheel of Life bronze (1933–34, set up 1949); gatehouses, pillar, deck, step and "
                + "wheel sizes est.; the sculptures (Vigeland d. 1943) are drawn as plain original blocks, not copied",
        };

        static LandmarkSpec Torghatten() => new LandmarkSpec
        {
            // Owner 2026-12-17: "the hole in Torghatten near Brønnøysund". The centre of OSM w231514348 (the footpath through the hole,
            // tunnel=yes) → EPSG:25833; the hole runs NE–SW (46° / 226°), not W–E. World/Torghatten draws the rock and cuts the terrain.
            Name = "Torghatten", Slug = "torghatten", Type = 'p', Anchor = Rally.World.Torghatten.Centre,
            Shape = LandmarkShape.Arch, NoPad = true, NoCollider = true,
            Src = "OSM w231514348 (highway=path, tunnel=yes, layer=-1, 190 m; its end nodes give the axis), steps w1537429891 / w1205124598 "
                + "(452 steps) to the mouths, parking w1295086874 on Torghattveien (Fv 7234); Wikipedia (en, no) Torghatten: the hole 160 m long, "
                + "35 m high, 20 m wide, its floor at 112–124 m, the mountain 258 m; Kartverket DTM 1 m (hoydedata.no WCS, CC BY 4.0, 640 × 640 m "
                + "fetched 2026-12-18, World/Torghatten.GroundPatch): the cliffs at 100 m SW / 72 m NE of the centre (172 m), their foot 124 m SW / "
                + "145 m NE (taken as the floor), the plateau 235–240 m; the bundle's DTM 10 had smoothed the cliffs into slopes; no natural=arch / "
                + "cave_entrance / peak point in the extract",
        };

        /// <summary>The shop of Espa Bolleland (World/Shops/EspaBolleland has the place, its signs and buns): white ribbed metal, a red strip along the roof's edge.</summary>
        static LandmarkSpec Espa()
        {
            LandmarkPart Part(float2[] ring, float minH, float h, uint wall, byte mat) => new LandmarkPart { Roof = LandmarkRoof.Flat, MinH = minH, H = h, DirDeg = -1, Wall = wall, RoofRgb = 0xb4b7b8, Mat = mat, MaxLod = 2, Ring = ring };
            // The strip stands 6 cm out from the walls.
            var r = EspaBolleland.Outline; var strip = new float2[r.Length];
            for (int i = 0; i < r.Length; i++)
            {
                float2 a = math.normalize(r[i] - r[(i + r.Length - 1) % r.Length]), b = math.normalize(r[(i + 1) % r.Length] - r[i]);
                float2 na = new float2(a.y, -a.x), nb = new float2(b.y, -b.x);
                strip[i] = r[i] + (na + nb) / (1f + math.dot(na, nb)) * 0.06f;
            }
            return new LandmarkSpec
            {
                Name = "Espa Bolleland", Slug = "espa-bolleland", Type = 'w', Id = EspaBolleland.Shop, Anchor = EspaBolleland.Anchor, Footprint = r, NoPad = true, OneBase = true,
                Parts = new[] { Part(r, 0f, EspaBolleland.WallH, 0xf0f0ed, 2), Part(strip, EspaBolleland.StripFrom, EspaBolleland.StripTo, 0xc8202a, 0) },
                Src = "OSM w130345758 (retail, 1 level, flat roof) 504 m2; 4.0 m walls from Kartverket's DOM - DTM (bundle osmh); white ribbed walls and the red strip from "
                    + "pictures seen 2026-12-27 (visitnorway.com listing 271138, Hamar Arbeiderblad; looked at, not kept)",
            };
        }

        public static readonly LandmarkSpec[] All =
        {
            Nidarosdomen(), Akershus(), AkershusWalls(), Ishavskatedralen(), Operahuset(), Holmenkollbakken(), Slottet(), Radhuset(),
            Stortinget(), Nordkapphallen(), NordkappGlobe(), LindesnesFyr(), StavangerDomkirke(), Hakonshallen(), Rosenkrantztarnet(),
            Stegastein(), FredrikstenWalls(), Vikingskipet(), RorosKirke(), VardohusWalls(), Domkirkeodden(), TheTwist(), Frammuseet(), Gjoa(),
            Munkholmen(), MunkholmenWalls(), OlavTryggvason(), Vigelandsparken(), Torghatten(), Espa(),
        };

        // ---- Tier S: ordinary houses with their landmark's look -----------------------------------------------------------------

        /// <summary>
        /// Bryggen's front row (OSM ways along the Bryggen promenade r7176196), Stiftsgården, Eidsvollsbygningen and Kristiansten's
        /// donjon: the house generator's shape with the real colours and roof (refs 21–23, 30–31, 34, 46–47).
        /// </summary>
        internal static bool Restyle(long way, ref HouseStyle s)
        {
            switch (way)
            {
                case 87313159:   // Stiftsgården: yellow ochre, grey details, black glazed tiles, hipped (LHW, SNL)
                    s.Wall = HouseStyles.Ochre; s.Trim = HouseStyles.TrimWhite; s.Roof = HouseStyles.DarkTile; s.Shape = RoofShape.Hipped;
                    s.Cladding = Cladding.Vertical; s.PitchDeg = 40; s.Jitter = 0; return true;
                case 125813296:  // Eidsvollsbygningen: white panel, red tiled hipped roof (refs 46–47)
                    s.Wall = HouseStyles.White; s.Trim = HouseStyles.TrimWhite; s.Roof = HouseStyles.RedTile; s.Shape = RoofShape.Hipped;
                    s.Cladding = Cladding.Horizontal; s.PitchDeg = 35; s.Jitter = 0; return true;
                case 17693566:   // Kristiansten's donjon: whitewashed stone, hipped stone roof (LHW, OSM)
                    s.Wall = HouseStyles.White; s.Trim = HouseStyles.TrimSame; s.Roof = HouseStyles.Slate; s.Shape = RoofShape.Hipped;
                    s.Cladding = Cladding.Render; s.PitchDeg = 35; s.Jitter = 0; return true;
            }
            if (System.Array.IndexOf(BryggenWays, way) >= 0)
            {
                // The wharf gables: red, ochre, white, cream and brown panel in the order the photos show them vary, dark tiled roofs.
                byte[] pal = { HouseStyles.Red, HouseStyles.Ochre, HouseStyles.White, HouseStyles.Red, HouseStyles.Cream, HouseStyles.Brown, HouseStyles.White };
                s.Wall = pal[(int)(math.abs(way * 2654435761L) % pal.Length)];
                s.Trim = HouseStyles.TrimWhite; s.Roof = HouseStyles.DarkTile; s.Shape = RoofShape.Gable; s.PitchDeg = 50;
                s.Cladding = Cladding.Horizontal; return true;
            }
            return false;
        }

        static readonly long[] BryggenWays = { 292320260, 292320261, 292320266, 292320268, 292320275, 331274541, 331274560, 331274562, 331274567, 331274574, 331274575, 331274578, 331274582, 331274587, 488690084, 488690087, 488690088 };
    }
}
