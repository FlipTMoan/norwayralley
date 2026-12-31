using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.World
{
    /// <summary>
    /// Builds a coarse tile's 16 m-cell textures from the land cover (Rally.Geo.CoverRaster, NIBIO SR16) and the OSM
    /// polygons (Rally.Geo.Features.Areas), following landcover.js (rasterizeAreas, applySr16, fillForestDefaults,
    /// tintByCover) and terrain.js terrainColor, turned into weights for the clipmap's ground layers:
    ///   Splat  R conifer floor, G birch floor, B field, A rock
    ///   Splat2 R heath, G bog, B snow, A sand/gravel — meadow grass is 1 − sum of all eight in the shader
    ///   Cover  R species × 64 (0 none, 1 spruce, 2 pine, 3 deciduous), G crown 0..255, B cover class × 25 (+ <see cref="NearFlag"/>),
    ///          A the cell's trees (<see cref="ForestCover.Code"/>: all the map asks for until <see cref="Budget"/> fits them to the tile)
    /// The layer numbers (<see cref="LayerGrass"/> … <see cref="LayerSand"/>) are the slices of the terrain albedo and
    /// normal arrays, so Rally/TerrainClipmap, Editor/GroundTextures and this class must agree on them.
    ///
    /// Trees (the Cover texture, read by Scatter.compute / ScatterJob) follow landcover.js: SR16 species and crown
    /// cover make forest wherever OSM says open, forest or scrub; OSM forest/wood fills the gaps SR16 has no data
    /// for (species from leaf_type or a stand hash, crown 0.55); fields, meadows, water, built-up land and bare
    /// rock and glaciers (OSM natural=glacier: no trees, white all year) get none. Two rules are not in the JS (which drew one valley): bogs carry a few pines, and residential
    /// areas keep a thin scatter of garden trees instead of none. The tree line and snow line come from elevation
    /// and latitude: roughly 1100 m at 61 °N falling 75 m per degree north — Norwegian birch limits — so the
    /// Finnmark plateau is bare while Setesdal is wooded; the baked snow line is the midsummer one (Core/SnowLine).
    /// </summary>
    public static partial class LandcoverSplat
    {
        public const byte Open = 0, Forest = 1, Field = 2, Pasture = 3, Water = 4, Wetland = 5, Built = 6, Rock = 7, Scrub = 8, Residential = 9, Glacier = 10;
        /// <summary>Cover texture B channel step: class × 25 (classes 0..10 fit a byte).</summary>
        public const int ClassStep = 25;
        public const int SpeciesNone = 0, SpeciesSpruce = 1, SpeciesPine = 2, SpeciesDeciduous = 3;
        /// <summary>Ground layers = terrain texture array slices. Grass is the implicit remainder.</summary>
        public const int LayerGrass = 0, LayerConifer = 1, LayerBirch = 2, LayerField = 3, LayerRock = 4, LayerHeath = 5, LayerBog = 6, LayerSnow = 7, LayerSand = 8, LayerCount = 9;
        /// <summary>Crown cover of the sparse stands (bog pines, garden trees) the JS did not have.</summary>
        public const float BogCrown = 0.1f, ResidentialCrown = 0.08f, ScrubCrown = 0.12f;

        /// <summary>landcover.js OSM_COVER: tag value → (class, priority); higher priority wins where polygons overlap.</summary>
        static readonly Dictionary<string, (byte cls, byte pri)> OsmCover = new Dictionary<string, (byte, byte)>
        {
            { "water", (Water, 9) }, { "wetland", (Wetland, 7) }, { "farmland", (Field, 6) }, { "orchard", (Field, 6) },
            { "meadow", (Pasture, 5) }, { "grass", (Pasture, 5) }, { "grassland", (Pasture, 4) }, { "farmyard", (Built, 5) },
            { "residential", (Residential, 3) }, { "industrial", (Built, 3) }, { "commercial", (Built, 3) }, { "retail", (Built, 3) },
            { "cemetery", (Pasture, 3) }, { "quarry", (Rock, 4) }, { "bare_rock", (Rock, 2) }, { "scree", (Rock, 2) },
            { "sand", (Open, 2) }, { "glacier", (Glacier, 8) }, { "heath", (Scrub, 2) }, { "scrub", (Scrub, 2) }, { "forest", (Forest, 1) }, { "wood", (Forest, 1) },
        };

        public static float TreeLine(double latitude) => math.clamp(1100f - 75f * (float)(latitude - 61.0), 300f, 1200f);
        /// <summary>
        /// Permanent snow: the midsummer snow line (Core/SnowLine.Summer, 2200 m in the south). The splat bakes snow above it; the
        /// season's line under it is drawn by the terrain shaders from <c>_SnowLineM</c> (it was tree line + 300 m all year, so
        /// Rondane was white in July).
        /// </summary>
        public static float SnowLine(double latitude) => Rally.Core.SnowLine.Summer(latitude);

        /// <summary>Species, crown (0..1) and class of a cover texel, as the scatter decodes them.</summary>
        public static (int species, float crown, int cls) Decode(Color32 c) => (c.r >> 6, c.g / 255f, (int)math.round(c.b / (float)ClassStep));

        public static void Build(CoverRaster cover, Features features, HeightGrid grid, double latitude, int res,
            NativeArray<Color32> splat, NativeArray<Color32> splat2, NativeArray<Color32> coverOut, float4 heath = default)
        {
            float latitudeLine = TreeLine(latitude), snowLine = SnowLine(latitude);   // heath: HeathLine.Share at the tile's corners (SW, SE, NW, NE)
            float cell = grid.SizeM / res;
            // Cover class per cell from the OSM polygons (point-in-polygon at the cell centre, bounded by the polygon's box).
            var cls = new NativeArray<byte>(res * res, Allocator.Temp, NativeArrayOptions.ClearMemory);
            var pri = new NativeArray<byte>(res * res, Allocator.Temp, NativeArrayOptions.ClearMemory);
            var leaf = new NativeArray<byte>(res * res, Allocator.Temp, NativeArrayOptions.ClearMemory);   // OSM leaf_type hint
            if (features != null) Rasterize(features.Areas, grid.Origin, cell, res, cls, pri, leaf);    // water and wetland polygons are Areas too
            RasterizeSquares(grid.Origin, cell, res, cls, pri, leaf);   // Slottsplassen (LandcoverSplat.Sights.cs)
            RasterizeFallBeds(grid.Origin, cell, res, cls, pri, leaf);   // the named waterfalls' beds (LandcoverSplat.Sights.cs)
            if (features != null) RasterizeSights(features.Sights, grid.Origin, cell, res, cls, pri, leaf);   // cliffs, lookouts (LandcoverSplat.Sights.cs)
            var by = new NativeArray<byte>(res * res, Allocator.Temp, NativeArrayOptions.ClearMemory);
            Surroundings(cover, features, grid, cell, res, cls, by);   // trees outside the mapped forest (LandcoverSplat.Outside.cs)
            var wetLines = new NativeArray<byte>(res * res, Allocator.Temp, NativeArrayOptions.ClearMemory);
            if (features != null) foreach (var way in features.Waterways) if (way.Kind == "river" && !way.Culvert && way.Points != null) MarkLine(way.Points, grid.Origin, cell, res, wetLines);
            int e0 = (int)math.floor(grid.Origin.E / cell), n0 = (int)math.floor(grid.Origin.N / cell);
            for (int j = 0; j < res; j++)
                for (int i = 0; i < res; i++)
                {
                    int k = j * res + i;
                    int sr16 = 0; float dn = 0; int k2 = -1, hcode = 0;
                    if (cover != null && cover.Width > 0)
                    {
                        k2 = cover.IndexOf(grid.Origin + new double2((i + 0.5) * cell, (j + 0.5) * cell));
                        if (k2 >= 0) { sr16 = cover.Trees[k2]; dn = cover.Crown[k2] / 255f; }
                    }
                    byte c = cls[k];
                    var (species, crown) = Trees(c, sr16, dn, leaf[k], i, j, ref c);
                    if (k2 >= 0 && cover.Canopy != null && cover.Canopy[k2] != 255) Canopy(cls[k], cover.Canopy[k2], cover.CanopyHeight[k2], leaf[k], i, j, ref c, ref species, ref crown, out hcode);
                    if (hcode == 0 && sr16 != SpeciesNone && cover.TreeHeight != null && c != Wetland) hcode = HeightCode(cover.TreeHeight[k2]);   // the stand's height; a bog's pines stay stunted
                    if (leaf[k] >= ClearMark) ClearLookout(ref c, ref species, ref crown);   // no trees at a lookout (LandcoverSplat.Sights.cs)
                    float x = (i + 0.5f) * cell, y = (j + 0.5f) * cell;
                    float h = grid.SampleCells(x / grid.CellM, y / grid.CellM);
                    float slope = SlopeAt(grid, x, y);
                    float share = math.lerp(math.lerp(heath.x, heath.y, (i + 0.5f) / res), math.lerp(heath.z, heath.w, (i + 0.5f) / res), (j + 0.5f) / res), treeLine = HeathLine.Line(latitudeLine, share);
                    if (h > latitudeLine && hcode == 0) crown *= math.saturate(1f - (h - latitudeLine) / 100f);   // the forest thins out to the tree line; a wood the map has a height for is there
                    byte scatter = c;
                    if (sr16 == SpeciesNone && hcode == 0 && leaf[k] < ClearMark && (c == Residential || crown <= 0f && (c == Open || c == Built)))
                    {
                        crown = OutsideTrees(c, by[k], treeLine - h, e0 + i, n0 + j, share);
                        if (crown > 0f)
                        {
                            species = OutsideSpecies(Hash(e0 + i, n0 + j, 11), latitude, by[k]);
                            hcode = HeightCode((byte)math.min(255f, OutsideTop(treeLine - h, e0 + i, n0 + j) * 4f));
                            if (c == Built) scatter = Open;   // the ground stays the yard's, the scatter may plant
                        }
                    }
                    bool shore = c != Water && (h < 2f || NextToWater(cls, res, i, j));
                    bool kept = c == Pasture || c == Residential || c == Built;   // meadows and gardens stay green among the heath
                    var w = Weights(c, species, crown, h, slope, kept ? latitudeLine : treeLine, snowLine, shore);
                    if (kept && share > 0f) w.c0.z = math.max(w.c0.z, (c == Pasture ? 0.9f : 0.6f) * share * (1f - math.csum(w.c0) - math.csum(w.c1)));
                    if (leaf[k] == SquareMark) w = (default, new float4(0, 0, 0, 0.95f));   // all gravel
                    splat[k] = new Color32(B(w.c0.x), B(w.c0.y), B(w.c0.z), B(w.c0.w));
                    splat2[k] = new Color32(B(w.c1.x), B(w.c1.y), B(w.c1.z), B(w.c1.w));
                    coverOut[k] = new Color32((byte)(species * 64 + hcode), B(crown), (byte)(scatter * ClassStep + (scatter != Glacier && species == SpeciesDeciduous && NearWater(cls, wetLines, res, i, j) ? MoistFlag : 0)), ForestCover.Code(ForestCover.PerCell(species, crown, scatter, hcode, treeLine - h)));   // R: species × 64 + canopy height code
                }
            cls.Dispose(); pri.Dispose(); leaf.Dispose(); by.Dispose(); wetLines.Dispose();
        }

        /// <summary>The road grid of <see cref="RoadDistance"/>: 64 m squares, this many beyond the tile on each side.</summary>
        public const int Coarse = 32, CoarsePad = 8;

        /// <summary>
        /// Metres to the nearest road over the tile's 64 m squares and <see cref="CoarsePad"/> squares round it (row by row from the padded
        /// south-west corner), at most 512: <paramref name="road"/> says whether a road passes within 48 m of a square's centre (squares
        /// from −CoarsePad to Coarse + CoarsePad − 1), a two-pass chamfer does the rest.
        /// </summary>
        public static float[] RoadDistance(System.Func<int, int, bool> road)
        {
            const int n = Coarse + 2 * CoarsePad;
            var d = new float[n * n];
            for (int j = 0; j < n; j++) for (int i = 0; i < n; i++) d[j * n + i] = road(i - CoarsePad, j - CoarsePad) ? 0f : 512f;
            const float A = 64f, D = 90.5f;
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    float v = d[j * n + i];
                    if (i > 0) v = math.min(v, d[j * n + i - 1] + A);
                    if (j > 0) { v = math.min(v, d[(j - 1) * n + i] + A); if (i > 0) v = math.min(v, d[(j - 1) * n + i - 1] + D); if (i < n - 1) v = math.min(v, d[(j - 1) * n + i + 1] + D); }
                    d[j * n + i] = v;
                }
            for (int j = n - 1; j >= 0; j--)
                for (int i = n - 1; i >= 0; i--)
                {
                    float v = d[j * n + i];
                    if (i < n - 1) v = math.min(v, d[j * n + i + 1] + A);
                    if (j < n - 1) { v = math.min(v, d[(j + 1) * n + i] + A); if (i < n - 1) v = math.min(v, d[(j + 1) * n + i + 1] + D); if (i > 0) v = math.min(v, d[(j + 1) * n + i - 1] + D); }
                    d[j * n + i] = v;
                }
            return d;
        }

        /// <summary><see cref="RoadDistance"/> at a cover cell, bilinear between the squares' centres: no 64 m steps in the wood.</summary>
        public static float RoadDistanceAt(float[] road, int k, int res)
        {
            const int n = Coarse + 2 * CoarsePad;
            float x = (k % res + 0.5f) * Coarse / res - 0.5f + CoarsePad, y = (k / res + 0.5f) * Coarse / res - 0.5f + CoarsePad;
            int i = (int)x, j = (int)y; float tx = x - i, ty = y - j;
            return math.lerp(math.lerp(road[j * n + i], road[j * n + i + 1], tx), math.lerp(road[(j + 1) * n + i], road[(j + 1) * n + i + 1], tx), ty);
        }

        /// <summary>
        /// The tile's trees, cell by cell, into the cover texture's alpha (<see cref="ForestCover.Code"/>): what the forest map asks for
        /// (<see cref="ForestCover.PerCell"/>; <paramref name="belowTreeLine"/>: a cell's metres under the tree line) × min(1, k ×
        /// <see cref="ForestCover.Falloff"/> of its distance from the road), k as large as <paramref name="budget"/> allows: the whole
        /// wood where it fits, else full along the road and slowly thinner behind. Cells in the shrub belt's corridor get
        /// <see cref="NearFlag"/>. <paramref name="belt"/> gives a cell's expected belt plants before the density (null = none);
        /// they take what the forest leaves of <paramref name="room"/>, at least room − budget (<paramref name="beltScale"/>, 0..1).
        /// Returns the share of the asked trees that fit; <paramref name="full"/> gets what was asked, for the dense wood near the car (VegetationRenderer.Near.cs).
        /// </summary>
        public static float Budget(NativeArray<Color32> cover, int res, float[] road, System.Func<int, float> belowTreeLine, int budget, float density,
                                   int room, System.Func<int, float> belt, out float beltScale, float[] kinds = null, NativeArray<byte> full = default)
        {
            int n = res * res;
            const int Bins = 65; const float BinM = 8f;   // 0..512 m from the road: the search for k sums the bins, not the cells
            var want = new float[n]; var bin = new byte[n]; var inBin = new float[Bins];
            float total = 0, beltTotal = 0;
            for (int k = 0; k < n; k++)
            {
                var c = cover[k];
                var (species, crown, cls) = Decode(c);
                float d = RoadDistanceAt(road, k, res);
                bool near = d < ShrubBelt.Corridor;
                if (cls != Glacier) c.b = (byte)(cls * ClassStep + (near ? NearFlag : 0) + (Moist(c) ? MoistFlag : 0));
                cover[k] = c;
                if (belt != null && near && ShrubBelt.Eligible(cls)) beltTotal += belt(k) * density;
                if (crown <= 0 || cls == Field || cls == Pasture || cls == Water || cls == Built || cls == Rock || cls == Glacier) continue;
                want[k] = ForestCover.PerCell(species, crown, cls, c.r & 63, belowTreeLine != null ? belowTreeLine(k) : 1000f, kinds, TreeKinds.Ground(c, cls)) * density;
                bin[k] = (byte)(d / BinM);
                inBin[bin[k]] += want[k];
                total += want[k];
            }
            float Share(int b, float x) => math.min(1f, x * ForestCover.Falloff((b + 0.5f) * BinM));
            float scale = 1e6f, placed = total;
            if (total > budget)
            {
                float lo = 0f, hi = 100f;
                for (int it = 0; it < 24; it++)
                {
                    scale = (lo + hi) / 2; placed = 0;
                    for (int b = 0; b < Bins; b++) placed += inBin[b] * Share(b, scale);
                    if (placed > budget) hi = scale; else lo = scale;
                }
            }
            beltScale = beltTotal > 0 ? math.min(1f, math.max(0f, room - placed) / beltTotal) : 1f;
            if (full.IsCreated) for (int k = 0; k < n; k++) full[k] = ForestCover.Code(density > 0 ? want[k] / density : 0f);
            for (int k = 0; k < n; k++) { var c = cover[k]; c.a = ForestCover.Code(density > 0 ? want[k] * Share(bin[k], scale) / density : 0f); cover[k] = c; }
            return total > 0 ? placed / total : 1f;
        }

        /// <summary>In the cover texture's class channel: the cell is within ShrubBelt.Corridor of a road (class × 25 + this still rounds to the class).</summary>
        public const int NearFlag = 8;
        /// <summary>… and this: a river bank, a lake shore or a bog's edge (<see cref="TreeKinds"/>). Both together are 12, which still rounds to the class; a glacier has neither (250 + 12 is no byte).</summary>
        public const int MoistFlag = 4;
        public static bool Near(Color32 c) => c.b % ClassStep >= NearFlag;
        public static bool Moist(Color32 c) => (c.b % ClassStep & MoistFlag) != 0;

        static byte B(float v) => (byte)math.round(math.saturate(v) * 255f);

        /// <summary>
        /// landcover.js applySr16 + fillForestDefaults for one cell: (species, crown 0..1); may turn the class into Forest.
        /// </summary>
        public static (int species, float crown) Trees(byte c, int sr16, float dn, byte leafHint, int i, int j, ref byte outClass)
        {
            switch (c)
            {
                case Open: case Forest: case Scrub:
                    if (sr16 != SpeciesNone) { outClass = Forest; return (sr16, math.max(0.15f, dn > 0 ? dn : 0.5f)); }
                    if (c == Forest)
                    {
                        int sp = leafHint == 2 ? SpeciesDeciduous : leafHint == 1 ? SpeciesSpruce : StandSpecies(i, j);
                        return (sp, dn > 0 ? dn : 0.55f);
                    }
                    if (c == Scrub) return (SpeciesDeciduous, ScrubCrown);   // heath / scrub: shrubs and a few birches (the scatter decides)
                    return (SpeciesNone, 0f);
                case Wetland:
                    return (SpeciesPine, math.clamp(dn * 0.15f, BogCrown * 0.6f, BogCrown * 1.2f));   // bog: a few stunted pines
                case Residential:
                    if (sr16 != SpeciesNone) return (sr16, math.max(0.04f, dn * 0.35f));
                    float g = Hash(i, j, 11);                                      // garden trees: mostly birch
                    return (g < 0.6f ? SpeciesDeciduous : g < 0.85f ? SpeciesSpruce : SpeciesPine, ResidentialCrown);
                default:
                    return (SpeciesNone, 0f);       // field, pasture, water, built-up, bare rock
            }
        }

        /// <summary>Canopy height code steps (m): R's low 6 bits, 1–63 = 0.75–47 m, 0 = not measured (Scatter.compute / ScatterJob scale).</summary>
        public const float CanopyStepM = 0.75f;

        /// <summary>A height in 0.25 m steps → the scatter's code; 0 stays 0 (not known). The scatter spreads each tree round it at random, seeded by its place.</summary>
        static int HeightCode(byte height4) => height4 == 0 ? 0 : math.clamp((int)math.round(height4 * 0.25f / CanopyStepM), 1, 63);

        /// <summary>
        /// The measured canopy (Kartverket's surface model, bake_canopy.py) over SR16 and OSM in a cell whose OSM class may hold trees
        /// (open land, forest, scrub, grass, bog, gardens): the crown is the measured cover, none under 5 % (fields, clearings and bare
        /// rock stay open); species stays SR16's / OSM's (a stand or garden pick where neither says); open land with ≥ 30 % cover is
        /// drawn as forest; <paramref name="hcode"/> carries the canopy height to the scatter. Classes without trees (field, water,
        /// built, rock, glacier) are left as they are.
        /// </summary>
        public static void Canopy(byte osmClass, byte coverPct, byte height4, byte leafHint, int i, int j, ref byte cls, ref int species, ref float crown, out int hcode)
        {
            hcode = 0;
            switch (osmClass) { case Open: case Forest: case Scrub: case Pasture: case Wetland: case Residential: break; default: return; }
            float cv = math.min(coverPct, 100) / 100f;
            if (cv < 0.05f) { crown = 0f; return; }
            if (species == SpeciesNone)
            {
                float g = Hash(i, j, 11);
                species = leafHint == 2 ? SpeciesDeciduous : leafHint == 1 ? SpeciesSpruce
                        : osmClass == Residential || osmClass == Pasture ? (g < 0.6f ? SpeciesDeciduous : g < 0.85f ? SpeciesSpruce : SpeciesPine) : StandSpecies(i, j);
            }
            if (cv >= 0.3f && (cls == Open || cls == Scrub)) cls = Forest;
            else if (cls == Pasture) cls = Open;   // grass with trees on it (a park): open land, so the scatter plants them
            crown = cv;
            if (height4 != 255) hcode = HeightCode(height4);
        }

        /// <summary>landcover.js fillForestDefaults: 60 % spruce, 20 % pine, 20 % deciduous in 64 m stands.</summary>
        static int StandSpecies(int i, int j)
        {
            float n = Hash(i >> 2, j >> 2, 5);
            return n < 0.6f ? SpeciesSpruce : n < 0.8f ? SpeciesPine : SpeciesDeciduous;
        }

        /// <summary>
        /// Ground layer weights of a cell (two float4 in Splat / Splat2 order). terrain.js: exposed rock only on genuinely
        /// steep faces, the plateau stays mossy; heath takes over towards the tree line; snow by height above the snow line
        /// and on glaciers.
        /// </summary>
        public static (float4 c0, float4 c1) Weights(byte c, int species, float crown, float h, float slope, float treeLine, float snowLine, bool shore)
        {
            float conifer = 0, birch = 0, field = 0, rock = math.saturate((slope - 0.55f) * 2.2f), heath = 0, bog = 0, sand = 0;
            switch (c)
            {
                case Forest:
                    float floor = 0.55f + 0.45f * crown;
                    if (species == SpeciesDeciduous) birch = floor; else conifer = floor;
                    rock *= 1f - 0.85f * crown;   // a wood stands on soil: Norwegian valley sides are wooded well past the 29° where open slopes turn to rock
                    break;
                case Field: field = 0.9f; break;
                case Wetland: bog = 0.85f; break;
                case Water: sand = 0.8f; break;
                case Built: sand = 0.5f; break;
                case Residential: sand = 0.15f; break;
                case Rock: rock = math.max(rock, 0.85f); break;
                case Scrub: heath = 0.75f; break;
            }
            if (shore) sand = math.max(sand, 0.55f);
            if (c != Water && c != Rock && c != Field)
            {
                float alpine = math.saturate((h - (treeLine - 100f)) / 200f) * 0.8f;   // dwarf shrubs and lichen above the forest
                heath = math.max(heath, alpine);
                conifer *= 1 - alpine; birch *= 1 - alpine * 0.5f;
            }
            rock = math.max(rock, math.saturate((h - treeLine - 250f) / 300f) * 0.5f);   // the high fell is stony
            float snow = c == Glacier ? 1f : math.saturate((h - snowLine) / 70f);   // a glacier is white all year
            float bare = 1f - snow;                                                       // snow covers whatever is under it
            conifer *= bare; birch *= bare; field *= bare; rock *= bare; heath *= bare; bog *= bare; sand *= bare;
            float sum = conifer + birch + field + rock + heath + bog + snow + sand;
            if (sum > 1f) { float s = 1f / sum; conifer *= s; birch *= s; field *= s; rock *= s; heath *= s; bog *= s; snow *= s; sand *= s; }
            return (new float4(conifer, birch, field, rock), new float4(heath, bog, snow, sand));
        }

        /// <summary>Marks the cells a river's centre line runs through.</summary>
        static void MarkLine(List<Utm33> points, Utm33 origin, float cell, int res, NativeArray<byte> mark)
        {
            for (int k = 0; k + 1 < points.Count; k++)
            {
                float2 a = new float2((float)(points[k].E - origin.E), (float)(points[k].N - origin.N)), b = new float2((float)(points[k + 1].E - origin.E), (float)(points[k + 1].N - origin.N));
                int n = math.min(4096, 1 + (int)(math.distance(a, b) / (cell * 0.5f)));
                for (int q = 0; q <= n; q++)
                {
                    int2 c = (int2)math.floor(math.lerp(a, b, q / (float)n) / cell);
                    if (c.x >= 0 && c.y >= 0 && c.x < res && c.y < res) mark[c.y * res + c.x] = 1;
                }
            }
        }

        /// <summary>Open water, a river line or a bog within two cells (about 32 m): alder and willow ground.</summary>
        static bool NearWater(NativeArray<byte> cls, NativeArray<byte> lines, int res, int i, int j)
        {
            for (int dj = -2; dj <= 2; dj++)
                for (int di = -2; di <= 2; di++)
                {
                    int x = i + di, y = j + dj;
                    if (x < 0 || y < 0 || x >= res || y >= res) continue;
                    byte c = cls[y * res + x];
                    if (c == Water || (c == Wetland && math.abs(di) <= 1 && math.abs(dj) <= 1) || lines[y * res + x] != 0) return true;
                }
            return false;
        }

        static bool NextToWater(NativeArray<byte> cls, int res, int i, int j)
        {
            for (int dj = -1; dj <= 1; dj++)
                for (int di = -1; di <= 1; di++)
                {
                    int x = i + di, y = j + dj;
                    if (x >= 0 && y >= 0 && x < res && y < res && cls[y * res + x] == Water) return true;
                }
            return false;
        }

        /// <summary>
        /// The OSM cover polygons onto the res × res cells (cell centres inside a polygon's outer ring, even–odd): a cell takes the
        /// class of the highest-priority polygon over it, the first one of that priority (public for the tests).
        /// </summary>
        public static void Rasterize(List<Area> polys, Utm33 origin, float cell, int res, NativeArray<byte> cls, NativeArray<byte> pri, NativeArray<byte> leaf)
        {
            if (polys == null) return;
            var ring = new List<float2>(64);
            var xs = new List<float>(64);
            foreach (var poly in polys)
            {
                if (poly.Rings == null || poly.Rings.Count == 0 || poly.Rings[0].Count < 3 || poly.Kind == null || !OsmCover.TryGetValue(poly.Kind, out var cp)) continue;
                byte hint = (byte)(poly.Leaf == "needleleaved" ? 1 : poly.Leaf == "broadleaved" ? 2 : 0);
                ring.Clear();
                float2 lo = new float2(float.MaxValue), hi = new float2(float.MinValue);
                foreach (var p in poly.Rings[0])
                {
                    var q = new float2((float)(p.E - origin.E), (float)(p.N - origin.N));
                    ring.Add(q); lo = math.min(lo, q); hi = math.max(hi, q);
                }
                int i0 = math.max(0, (int)(lo.x / cell)), i1 = math.min(res - 1, (int)(hi.x / cell));
                int j0 = math.max(0, (int)(lo.y / cell)), j1 = math.min(res - 1, (int)(hi.y / cell));
                // A row at a time: where the ring's edges cross the row's cell centres (the same expression as PointInRing), sorted; a
                // cell is inside when an odd number of crossings lie right of it. A point-in-ring test per cell was a ring's every
                // edge for every cell of its box: a big forest polygon over a tile, much of a 40–130 ms splat step (2026-11-30).
                for (int j = j0; j <= j1; j++)
                {
                    float py = (j + 0.5f) * cell;
                    xs.Clear();
                    for (int a = 0, b = ring.Count - 1; a < ring.Count; b = a++)
                    {
                        float2 pa = ring[a], pb = ring[b];
                        if ((pa.y > py) != (pb.y > py)) xs.Add((pb.x - pa.x) * (py - pa.y) / (pb.y - pa.y) + pa.x);
                    }
                    if (xs.Count == 0) continue;
                    xs.Sort();
                    int left = 0;   // crossings at or left of the cell centre
                    for (int i = i0; i <= i1; i++)
                    {
                        float px = (i + 0.5f) * cell;
                        while (left < xs.Count && xs[left] <= px) left++;
                        if (((xs.Count - left) & 1) == 0) continue;
                        int k = j * res + i;
                        if (pri[k] >= cp.pri) continue;
                        cls[k] = cp.cls; pri[k] = cp.pri;
                        if (cp.cls == Forest) leaf[k] = hint;
                    }
                }
            }
        }

        static float SlopeAt(HeightGrid g, float x, float y)
        {
            int c = math.clamp((int)(x / g.CellM), 1, g.N - 2), r = math.clamp((int)(y / g.CellM), 1, g.N - 2);
            float gx = (g[c + 1, r] - g[c - 1, r]) / (2 * g.CellM), gy = (g[c, r + 1] - g[c, r - 1]) / (2 * g.CellM);
            return math.sqrt(gx * gx + gy * gy);
        }

        /// <summary>geo.js hash2: integer hash to [0, 1).</summary>
        public static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)x * 374761393u + (uint)y * 668265263u + (uint)seed * 1442695041u;
                h = (h ^ (h >> 13)) * 1274126177u;
                return (h ^ (h >> 16)) / 4294967296f;
            }
        }
    }
}
