namespace Rally.World
{
    /// <summary>
    /// The measured stave churches (plan_20261214_stave_churches §3–§4), keyed by OSM way id. Lengths in metres in the church frame
    /// (<see cref="StaveBlock"/>); Length × Width = the OSM footprint's extent along and across the nave axis (StaveChurches.Frame). Source
    /// tags in <see cref="StaveChurchSpec.Src"/>: SNL = Store norske leksikon, WP = Wikipedia, NK = norgeskirker.no, OSM = the footprint,
    /// "ref NN" = the reference file NN in ~/rally-bake/raw/stavechurch-refs (drawing: measured with the footprint as the scale; photo:
    /// proportions estimated against the footprint width). Heights without a drawing are estimates from photos (est.).
    /// </summary>
    public static class StaveChurchTable
    {
        const byte N = StaveChurchSpec.N, S = StaveChurchSpec.S, W = StaveChurchSpec.W, E = StaveChurchSpec.E, Round = N | S | W | E;

        static StaveBlock B(float x0, float x1, float width, float eave, float pitch, float aisle = 0, float aisleEave = 0)
            => new StaveBlock { X0 = x0, X1 = x1, Width = width, Eave = eave, Pitch = pitch, Aisle = aisle, AisleEave = aisleEave };

        /// <summary>A transept arm: X0–X1 along the axis, <paramref name="span"/> across the church, its ridge across.</summary>
        static StaveBlock T(float x0, float x1, float span, float eave, float pitch)
            => new StaveBlock { X0 = x0, X1 = x1, Width = span, Eave = eave, Pitch = pitch, AcrossAxis = true };

        static StaveTurret Tu(float x, float side, float stage1, float cap, byte sides = 4, TurretCap kind = TurretCap.Spire, float side2 = 0, float stage2 = 0, uint rgb = 0, uint capRgb = 0)
            => new StaveTurret { X = x, Side = side, Stage1 = stage1, Cap = cap, Sides = sides, Kind = kind, Side2 = side2, Stage2 = stage2, Rgb = rgb, CapRgb = capRgb };

        /// <summary>Borgund's shape (the Sogn type every reconstruction copied) on another footprint: Gol, Gol nye, Fantoft.</summary>
        static StaveChurchSpec BorgundLike(long way, string name, float length, float width, string src)
        {
            var b = Borgund();
            b.Way = way; b.Name = name; b.Src = src + $"; shape: Borgund's record (drawn for 16.5 × 11.1) scaled onto the {length:0.0} × {width:0.0} footprint";
            return b;
        }

        const uint Black = 0x3a2b20, BlackRoof = 0x332a22, Golden = 0x7a5232, GoldenRoof = 0x5b4532, GreyShingle = 0x6b6862, SlateGrey = 0x5e6062;

        static StaveChurchSpec Borgund() => new StaveChurchSpec
        {
            Way = 557505485, Name = "Borgund", Length = 16.5f, Width = 11.1f,
            Gallery = 1.15f, GalleryEave = 1.9f, GallerySides = Round, Arcade = true, WestPorch = true,
            Nave = B(2.2f, 11.2f, 6.8f, 7.8f, 62, 1.2f, 4.1f),
            Choir = B(11.2f, 14.0f, 3.9f, 6.6f, 62, 0.6f, 3.6f),
            ApseR = 1.3f, ApseEave = 3.0f, ApseTowerR = 0.65f, ApseTowerTop = 6.4f, ApseCap = 1.8f,
            Turrets = new[] { Tu(7.3f, 2.9f, 2.5f, 4.6f, side2: 1.6f, stage2: 1.7f) },
            Dragons = 2, Crests = true, WallRgb = Black, RoofRgb = BlackRoof, TrimRgb = Black,
            Src = "OSM 16.5 × 11.1 (outline: west porch, gallery 9.0 wide, north and south porches to 11.1, choir with gallery 6.0, round "
                + "apse end); NK 1686 survey nave 13 × 11 alen, choir 9 × 6 alen; SNL: 7 roof levels, turret and spire in two stages, "
                + "dragon heads, apse with cylinder and cone, gallery with arcade closed round the apse; heights from ref 01 (Schirmer 1861 "
                + "elevation, scaled by the footprint length): gallery 1.6–1.9, aisle eave 4.1, nave eave 7.8, ridge 11.8, turret 14.3/16.5, "
                + "spire top 21; colour ref 02/03",
        };

        public static readonly StaveChurchSpec[] Records =
        {
            Borgund(),
            new StaveChurchSpec
            {
                Way = 436431376, Name = "Heddal", Length = 25.2f, Width = 17.5f,
                Gallery = 2.0f, GalleryEave = 2.6f, GallerySides = Round, Arcade = true, WestPorch = true,
                Nave = B(2.0f, 13.0f, 11.5f, 9.5f, 55, 2.2f, 5.0f),
                Choir = B(13.0f, 20.0f, 9.0f, 8.0f, 55, 1.8f, 4.6f),
                ApseR = 2.0f, ApseEave = 4.5f, ApseTowerR = 1.2f, ApseTowerTop = 9.5f, ApseCap = 7.0f,
                Turrets = new[] { Tu(7.5f, 3.4f, 2.8f, 5.0f, side2: 2.2f, stage2: 2.0f), Tu(16.5f, 2.4f, 1.8f, 4.5f) },
                WallRgb = 0x7a5030, RoofRgb = 0x4f3f31, TrimRgb = 0x7a5030,
                Src = "OSM 25.2 × 17.5; SNL ~20 m long and ~8 m wide without galleries, spire ~25 m over the ground, turrets on nave and choir, "
                    + "apse with cone and spire, gallery with dwarf arcades; WP no: 26 m high; three turrets and golden wood from refs 05/06; "
                    + "proportions ref 04 (P. Hansen south/west facades)",
            },
            new StaveChurchSpec
            {
                Way = 441801479, Name = "Urnes", Length = 16.2f, Width = 7.8f,
                Gallery = 1.8f, GalleryEave = 2.4f, GallerySides = W, Arcade = true,
                Nave = B(1.8f, 10.5f, 7.8f, 7.0f, 58, 1.4f, 3.6f),
                Choir = B(10.5f, 16.2f, 6.0f, 5.6f, 58, 1.0f, 3.2f),
                Turrets = new[] { Tu(6.0f, 1.8f, 2.0f, 5.5f) },
                WallRgb = Black, RoofRgb = BlackRoof, TrimRgb = Black,
                Src = "OSM 16.2 × 7.8; SNL: nave and choir each with a raised centre and aisles on all sides, turret c. 1704, open gallery only at "
                    + "the west door; WP en: centre roof ~2 m over the aisle roofs; heights est. from refs 07 (Bull section), 08, 09",
            },
            new StaveChurchSpec
            {
                Way = 465155871, Name = "Hopperstad", Length = 18.5f, Width = 10.7f,
                Gallery = 1.5f, GalleryEave = 2.0f, GallerySides = Round, Arcade = true, WestPorch = true,
                Nave = B(1.5f, 11.0f, 7.7f, 8.0f, 58, 1.4f, 4.0f),
                Choir = B(11.0f, 15.0f, 5.6f, 6.2f, 58, 1.0f, 3.6f),
                ApseR = 1.6f, ApseEave = 3.0f, ApseTowerR = 0.9f, ApseTowerTop = 6.8f, ApseCap = 2.4f,
                Turrets = new[] { Tu(6.5f, 2.4f, 2.2f, 3.6f, side2: 1.4f, stage2: 1.4f) },
                Dragons = 2, Crests = true, WallRgb = Black, RoofRgb = BlackRoof, TrimRgb = Black,
                Src = "OSM 18.5 × 10.7; SNL: raised nave and choir, apse with tower cap, gallery all round (open west, parapet sides, closed east), "
                    + "turret and dragon heads after Borgund; WP no: centre posts 8 m; heights ref 10 (Bull long section) and photos 11/12",
            },
            new StaveChurchSpec
            {
                Way = 199728286, Name = "Lom", Length = 27.6f, Width = 20.8f,
                Nave = B(1.0f, 15.5f, 12.5f, 8.5f, 55, 2.0f, 5.0f),
                Transept = T(8.0f, 14.0f, 20.8f, 5.2f, 50),
                Choir = B(15.5f, 22.5f, 8.0f, 7.2f, 55, 1.3f, 4.4f),
                ApseR = 2.2f, ApseEave = 4.0f,
                Turrets = new[] { Tu(9.5f, 2.6f, 3.0f, 10.0f) },
                Dragons = 1, Crests = true, Windows = 3.5f, WallRgb = 0x6e4a2c, RoofRgb = 0x3a3028, TrimRgb = StaveChurches.Red,
                Src = "OSM 27.6 × 20.8 (cross plan); SNL nave ~12 × 8.4, choir ~6.4 × 5.3, transepts 1634, tall slender spire on the ridge turret, "
                    + "dragon heads, apse with cone, large red-painted windows; heights est. from ref 13 (Chr. Christie sections) and photos 14/15",
            },
            BorgundLike(161661199, "Gol", 16.8f, 11.9f, "OSM 16.8 × 11.9 (Norsk Folkemuseum, Oslo); SNL: reconstructed 1884 on Borgund's model; ref 16 (Hansteen 1888), 17, 18"),
            new StaveChurchSpec
            {
                Way = 557779921, Name = "Ringebu", Length = 29.3f, Width = 18.5f,
                Nave = B(0.0f, 14.5f, 12.0f, 8.0f, 52, 2.0f, 4.5f),
                Transept = T(14.5f, 21.5f, 18.5f, 6.5f, 50),
                Choir = B(21.5f, 29.3f, 9.5f, 6.0f, 50),
                Turrets = new[] { Tu(18.0f, 4.0f, 4.0f, 12.0f, rgb: StaveChurches.Red, capRgb: StaveChurches.Red) },
                Shingles = false, RoofCover = HouseStyles.Slate, WallRgb = 0x7a5232, RoofRgb = 0x6a6a66, TrimRgb = 0x7a5232,
                Src = "OSM 29.3 × 18.5; SNL: raised nave, cross church 1630–31 with tower and spire over the crossing (the earlier spire 20 m "
                    + "taller); red tower and spire, golden walls, grey roofs from refs 20/21; nave section ref 19 (Thorsen); heights est.",
            },
            new StaveChurchSpec
            {
                Way = 557505494, Name = "Kaupanger", Length = 21.8f, Width = 11.0f,
                Nave = B(0.0f, 15.0f, 11.0f, 8.5f, 52, 2.0f, 4.0f),
                Choir = B(15.0f, 21.8f, 8.0f, 6.6f, 52, 1.6f, 3.6f),
                Turrets = new[] { Tu(3.2f, 2.0f, 2.2f, 5.5f) },
                Wall = Cladding.Horizontal, Windows = 3.0f, WallRgb = 0x5a4130, RoofRgb = 0x6f6c66, TrimRgb = 0xd8d4c8,
                Src = "OSM 21.8 × 11.0; SNL/WP: long midtrom church, nave ~13 × 7.5 m after the medieval extension, narrower choir, turret over "
                    + "the west entrance (1672), horizontal cladding, small-pane windows; lean-to round the raised nave and grey roofs from refs "
                    + "23/24; section ref 22 (Bull); heights est.",
            },
            new StaveChurchSpec
            {
                Way = 557779960, Name = "Hegge", Length = 29.2f, Width = 10.3f,
                Nave = B(0.0f, 20.0f, 10.3f, 7.2f, 45, 2.6f, 4.0f),
                Choir = B(20.0f, 29.2f, 7.5f, 5.0f, 45),
                Turrets = new[] { Tu(2.5f, 2.6f, 2.6f, 7.0f) },
                Shingles = false, RoofCover = HouseStyles.Slate, Windows = 3.5f, WallRgb = 0x7b2b22, RoofRgb = 0x5e5f5c, TrimRgb = 0xe6e2d8,
                Src = "OSM 29.2 × 10.3; SNL: walls moved out to the gallery line c. 1800–40 (basilica profile), standing panel, small-pane windows, "
                    + "strong turret with pointed spire; red paint, slate, turret at the west end from refs 25/26/27; heights est.",
            },
            new StaveChurchSpec
            {
                Way = 558315245, Name = "Torpo", Length = 11.2f, Width = 9.4f,
                Nave = B(0.0f, 11.2f, 9.4f, 8.0f, 58, 2.2f, 3.6f),
                Turrets = new[] { Tu(5.6f, 2.6f, 2.5f, 6.0f) },
                Shingles = false, RoofCover = HouseStyles.Slate, WallRgb = 0x5a3d28, RoofRgb = 0x55585c, TrimRgb = 0x5a3d28,
                Src = "OSM 11.2 × 9.4; SNL: only the nave stands (choir and apse gone 1880), aisles on all four sides, short tall body round a "
                    + "strong turret with a slate-clad spire; WP no: raised centre ~4.6 m wide; ref 28 (Bull sections), photos 29/30; heights est.",
            },
            new StaveChurchSpec
            {
                Way = 220941602, Name = "Uvdal", Length = 18.0f, Width = 11.6f,
                Nave = B(0.0f, 7.0f, 7.0f, 5.2f, 50),
                Transept = T(6.5f, 11.5f, 11.6f, 5.0f, 50),
                Choir = B(11.5f, 16.5f, 5.5f, 4.6f, 50),
                Turrets = new[] { Tu(9.0f, 2.2f, 2.4f, 2.0f, kind: TurretCap.Blunt) },
                TurnedSpires = true, Crosses = false, WallRgb = Golden, RoofRgb = GreyShingle, TrimRgb = Golden,
                Src = "OSM 18.0 × 11.6; SNL: midtmast church, original nave ~5 × 6.2, cross plan, slim square turret with a blunt pyramid roof over "
                    + "the crossing, turned spires on every gable; colours and proportions refs 31/32/33; heights est.",
            },
            new StaveChurchSpec
            {
                Way = 557505375, Name = "Røldal", Length = 21.6f, Width = 9.9f,
                Nave = B(0.0f, 13.0f, 9.9f, 6.6f, 50, 1.6f, 3.2f),
                Choir = B(13.0f, 21.6f, 8.0f, 5.6f, 50, 1.4f, 3.0f),
                Turrets = new[] { Tu(3.0f, 4.4f, 3.2f, 5.6f) },
                Wall = Cladding.Horizontal, Windows = 3.0f, Shingles = false, RoofCover = HouseStyles.Slate,
                WallRgb = 0x3e2c20, RoofRgb = 0x5f665e, TrimRgb = 0xe6e2d8,
                Src = "OSM 21.6 × 9.9; SNL/WP: nave 7.8 (+5 m 1840s) × 6.5–6.7, choir ~4.5 × 4.7, strong turret over the west entrance, a low "
                    + "lean-to round nave and choir; dark walls, slate and white windows from refs 34/35/36; heights est.",
            },
            new StaveChurchSpec
            {
                Way = 48127019, Name = "Høyjord", Length = 28.9f, Width = 10.3f,
                Nave = B(6.0f, 18.0f, 9.0f, 5.5f, 58),
                Choir = B(18.0f, 24.0f, 6.0f, 4.6f, 58),
                Turrets = new[] { Tu(12.0f, 1.6f, 2.4f, 5.0f) },
                WallRgb = 0x2e2a28, RoofRgb = 0x8a8278, TrimRgb = 0x2e2a28,
                Src = "OSM 28.9 × 10.3 (with porch and annex); SNL: midtmast church, nave ~8.5 × 10.4, choir ~5.0 × 5.7, turret with high spire "
                    + "(1950s reconstruction); dark walls, grey shingles from ref 37; heights est.",
            },
            new StaveChurchSpec
            {
                Way = 557779773, Name = "Reinli", Length = 18.9f, Width = 8.9f,
                Gallery = 1.6f, GalleryEave = 2.4f, GallerySides = Round, WestPorch = true,
                Nave = B(1.6f, 15.5f, 5.7f, 5.0f, 55),
                ApseR = 2.6f, ApseEave = 4.6f,
                Turrets = new[] { Tu(8.0f, 1.0f, 1.2f, 2.5f) },
                Shingles = false, RoofCover = HouseStyles.Slate, WallRgb = 0x7a5434, RoofRgb = 0x5d5d5f, TrimRgb = 0x7a5434,
                Src = "OSM 18.9 × 8.9; SNL/WP: langkirke ~11.5 × 5.6 without the apse (same width), closed gallery all round, slate roofs, "
                    + "two-storey west porch, slender spire mid-ridge; ref 38; heights est.",
            },
            new StaveChurchSpec
            {
                Way = 546328493, Name = "Nore", Length = 16.4f, Width = 14.3f,
                Nave = B(0.0f, 7.5f, 7.0f, 5.4f, 50),
                Transept = T(5.0f, 10.0f, 14.3f, 5.2f, 50),
                Choir = B(10.0f, 16.4f, 5.6f, 4.6f, 50),
                Turrets = new[] { Tu(7.5f, 1.8f, 2.0f, 3.5f) },
                TurnedSpires = true, Crosses = false, Shingles = false, RoofCover = HouseStyles.Slate,
                WallRgb = Golden, RoofRgb = 0x606264, TrimRgb = Golden,
                Src = "OSM 16.4 × 14.3; SNL/WP: midtmast church (8 m mast), cross plan, turned spires on all four gables, turret over the crossing "
                    + "(1730); golden wood, slate from ref 39; heights est.",
            },
            new StaveChurchSpec
            {
                Way = 324221606, Name = "Rollag", Length = 21.4f, Width = 12.1f,
                Nave = B(0.0f, 11.0f, 7.5f, 5.0f, 50),
                Transept = T(11.0f, 15.5f, 12.1f, 4.6f, 50),
                Choir = B(15.5f, 21.4f, 6.5f, 4.4f, 50),
                Turrets = new[] { Tu(13.2f, 1.8f, 2.0f, 4.0f, sides: 8, kind: TurretCap.Cone) },
                Shingles = false, RoofCover = HouseStyles.RedTile, WallRgb = 0x3c2a20, RoofRgb = 0x6b4434, TrimRgb = 0x3c2a20,
                Src = "OSM 21.4 × 12.1; SNL: single nave ~5.2 × 8, short transepts (1690s), octagonal turret with conical cap over the crossing; "
                    + "dark walls and red-brown tile from ref 40; heights est.",
            },
            new StaveChurchSpec
            {
                Way = 558315310, Name = "Flesberg", Length = 24.8f, Width = 21.8f,
                Nave = B(0.0f, 12.0f, 8.0f, 5.5f, 48),
                Transept = T(12.0f, 18.0f, 21.8f, 5.0f, 45),
                Choir = B(18.0f, 24.8f, 7.0f, 5.0f, 45),
                Turrets = new[] { Tu(4.0f, 2.4f, 3.0f, 6.5f, rgb: 0x9a3328, capRgb: 0x3a3532) },
                WallRgb = 0x2f2520, RoofRgb = 0x4a3a32, TrimRgb = 0xe6e2d8,
                Src = "OSM 24.8 × 21.8; SNL: former midtrom church, cross church 1735, west arm 7.8 × 6.2, dark tarred walls, white barge boards "
                    + "and windows, red turret on the nave ridge in the west; ref 41; heights est.",
            },
            new StaveChurchSpec
            {
                Way = 557779785, Name = "Hedalen", Length = 26.8f, Width = 17.3f,
                Gallery = 1.8f, GalleryEave = 2.2f, GallerySides = N | S | W, WestPorch = true,
                Nave = B(1.8f, 12.0f, 7.5f, 5.2f, 52),
                Transept = T(12.0f, 18.0f, 17.3f, 5.0f, 50),
                Choir = B(18.0f, 26.8f, 7.0f, 4.8f, 50),
                Turrets = new[] { Tu(15.0f, 2.4f, 2.2f, 9.0f, sides: 8) },
                WallRgb = 0x5e3226, RoofRgb = 0x3a302a, TrimRgb = 0x5e3226,
                Src = "OSM 26.8 × 17.3; SNL: single nave ~5.3 × 6.2, closed gallery intact, two-storey west porch, cross church 1699, turret with "
                    + "high spire over the crossing (1740); red-brown walls from ref 42; heights est.",
            },
            new StaveChurchSpec
            {
                Way = 436646350, Name = "Lomen", Length = 18.1f, Width = 9.8f,
                Nave = B(0.0f, 13.0f, 9.8f, 4.8f, 60),
                Choir = B(13.0f, 18.1f, 7.0f, 4.2f, 58),
                Turrets = new[] { Tu(1.8f, 1.6f, 1.8f, 3.6f) },
                Shingles = false, RoofCover = HouseStyles.Slate, WallRgb = 0x74502f, RoofRgb = 0x6a6a68, TrimRgb = 0x74502f,
                Src = "OSM 18.1 × 9.8; SNL: midtrom on four posts, nave ~7.1 × 6.0 (extended), steep slate roof, turret with pointed cap; ref 43; "
                    + "heights est.",
            },
            new StaveChurchSpec
            {
                Way = 557779782, Name = "Høre", Length = 22.9f, Width = 10.0f,
                Nave = B(0.0f, 15.5f, 10.0f, 7.0f, 52, 2.4f, 3.8f),
                Choir = B(15.5f, 22.9f, 7.0f, 5.0f, 52),
                Turrets = new[] { Tu(2.5f, 2.4f, 2.6f, 5.5f, sides: 8) },
                WallRgb = 0x2b2622, RoofRgb = 0x2f2a26, TrimRgb = 0x2b2622,
                Src = "OSM 22.9 × 10.0; SNL: midtrom church rebuilt 1823 as a basilica (raised middle nave, side aisles), turret with a pointed "
                    + "octagonal cap; ref 53; heights est.",
            },
            new StaveChurchSpec
            {
                Way = 557779845, Name = "Øye", Length = 14.7f, Width = 8.4f,
                Gallery = 1.4f, GalleryEave = 2.0f, GallerySides = Round, WestPorch = true,
                Nave = B(1.4f, 9.0f, 5.6f, 3.6f, 66),
                Choir = B(9.0f, 12.2f, 4.0f, 3.0f, 60),
                ApseR = 1.3f, ApseEave = 2.6f,
                Crests = true, WallRgb = Black, RoofRgb = BlackRoof, TrimRgb = Black,
                Src = "OSM 14.7 × 8.4; SNL: narrower, lower choir with apse, galleries all round with a large west porch; steep nave roof from "
                    + "ref 44; heights est.",
            },
            new StaveChurchSpec
            {
                Way = 557505454, Name = "Undredal", Length = 14.9f, Width = 5.0f,
                Nave = B(0.0f, 9.5f, 5.0f, 3.6f, 45),
                Choir = B(9.5f, 14.9f, 4.6f, 3.4f, 45),
                Turrets = new[] { Tu(1.2f, 1.6f, 1.6f, 3.0f, rgb: StaveChurches.White, capRgb: 0x8a4a3a) },
                Wall = Cladding.Horizontal, Windows = 2.6f, Crosses = false, Shingles = false, RoofCover = HouseStyles.RedTile,
                WallRgb = StaveChurches.White, RoofRgb = 0x8a4a3a, TrimRgb = StaveChurches.White,
                Src = "OSM 14.9 × 5.0; SNL: smallest parish church, nave inside 7.15 × 3.75, turret over the west gable; white panel, red tile "
                    + "and red spire from ref 45; heights est.",
            },
            new StaveChurchSpec
            {
                Way = 537756645, Name = "Garmo", Length = 16.9f, Width = 12.6f,
                Nave = B(0.0f, 8.5f, 7.0f, 4.6f, 55),
                Transept = T(6.0f, 10.5f, 12.6f, 4.4f, 55),
                Choir = B(10.5f, 16.9f, 6.0f, 4.2f, 55),
                Turrets = new[] { Tu(8.2f, 1.8f, 2.0f, 5.0f) },
                Dragons = 1, ChoirDragons = 1, Crests = true, WallRgb = Black, RoofRgb = 0x625d55, TrimRgb = Black,
                Src = "OSM 16.9 × 12.6 (Maihaugen); SNL: cross plan, turret (1690 type) with pointed spire over the crossing, shingled, pierced "
                    + "ridge crests, dragon heads on the east and west gables; ref 46; heights est.",
            },
            BorgundLike(381357658, "Fantoft", 16.2f, 9.1f, "OSM 16.2 × 9.1; SNL: rebuilt 1997 after the Fortun church, Borgund-like; ref 47"),
            new StaveChurchSpec
            {
                Way = 258896669, Name = "Grip", Length = 14.7f, Width = 9.0f,
                Nave = B(0.0f, 10.0f, 6.5f, 3.4f, 45),
                Choir = B(10.0f, 14.7f, 4.5f, 3.0f, 45),
                Turrets = new[] { Tu(0.9f, 1.4f, 1.6f, 3.6f, rgb: 0x8a3a2e, capRgb: 0x3a3634) },
                Shingles = false, RoofCover = HouseStyles.Slate, WallRgb = 0x8a3a2e, RoofRgb = 0x5c5e60, TrimRgb = 0xe6e2d8,
                Src = "OSM 14.7 × 9.0; SNL/WP: Møre type, ~12 × 6.5 m and ~6 m high, turret over the west gable, small sacristy east; red walls, "
                    + "slate from ref 48",
            },
            new StaveChurchSpec
            {
                Way = 170168535, Name = "Haltdalen", Length = 10.3f, Width = 5.3f,
                Nave = B(0.0f, 6.4f, 5.3f, 3.2f, 58),
                Choir = B(6.4f, 10.3f, 3.6f, 2.8f, 58),
                WallRgb = 0x6a6258, RoofRgb = 0x4a4440, TrimRgb = 0x6a6258,
                Src = "OSM 10.3 × 5.3 (Sverresborg museum); SNL/WP: nave ~4.8 × 5.8, choir ~2.9 × 3.4, no gallery or turret; ref 49 (c. 1955)",
            },
            new StaveChurchSpec
            {
                Way = 557722756, Name = "Rødven", Length = 16.6f, Width = 9.6f,
                Nave = B(0.0f, 10.5f, 7.0f, 4.0f, 45),
                Choir = B(10.5f, 16.6f, 7.0f, 3.6f, 45),
                Turrets = new[] { Tu(2.5f, 1.5f, 1.8f, 3.6f) },
                Wall = Cladding.Horizontal, Shingles = false, RoofCover = HouseStyles.RedTile, WallRgb = 0x6a4a32, RoofRgb = 0x8a4b3a, TrimRgb = 0x6a4a32,
                Src = "OSM 16.6 × 9.6; SNL/WP: Møre type, nave ~9 × 6.4, choir 4.5 m long and as wide, horizontal tarred panel, slender spire "
                    + "turret over the west part, wall props (not modelled); red tile from ref 50; heights est.",
            },
            new StaveChurchSpec
            {
                Way = 557722496, Name = "Kvernes", Length = 27.7f, Width = 15.5f,
                Nave = B(0.0f, 17.0f, 9.0f, 4.8f, 45),
                Choir = B(17.0f, 25.0f, 9.0f, 4.6f, 45),
                Turrets = new[] { Tu(8.5f, 2.0f, 2.4f, 6.0f, capRgb: 0x3a3634) },
                Wall = Cladding.Horizontal, Shingles = false, RoofCover = HouseStyles.RedTile, WallRgb = 0x8a3a2c, RoofRgb = 0x8a5040, TrimRgb = 0xe6e2d8,
                Src = "OSM 27.7 × 15.5 (with buttresses); WP: nave 16 × 7.5, choir 7 × 7.5; SNL: turret 1648/1810, tiled roof; tall spire, red "
                    + "walls and tile from ref 51 (SNL's onion dome is not seen there); heights est.",
            },
            new StaveChurchSpec
            {
                Way = 558305495, Name = "Eidsborg", Length = 17.5f, Width = 8.6f,
                Gallery = 1.5f, GalleryEave = 2.2f, GallerySides = N | S | W, WestPorch = true,
                Nave = B(1.5f, 8.5f, 5.4f, 4.0f, 58),
                Choir = B(8.5f, 16.0f, 5.4f, 4.6f, 58),
                Turrets = new[] { Tu(5.0f, 1.8f, 2.2f, 4.2f, side2: 1.2f, stage2: 1.2f) },
                ShingleWalls = true, WallRgb = 0x2a231e, RoofRgb = 0x2e2620, TrimRgb = 0x2a231e,
                Src = "OSM 17.5 × 8.6; SNL/WP: small single nave (6.3 × 5.3), tall later choir, shingled walls, gallery on three sides, two-storey "
                    + "turret with a slender spire (1727); ref 52; heights est.",
            },
            BorgundLike(683260383, "Gol nye", 17.7f, 12.1f, "OSM 17.7 × 12.1; copy of Gol (1994); ref 54"),
        };

        public static StaveChurchSpec[] All => Records;
    }
}
