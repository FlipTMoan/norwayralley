using System.Collections.Generic;
using System.Text.RegularExpressions;
using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>The cap of a turret or tower (<see cref="StaveTurret"/>).</summary>
    public enum TurretCap : byte { Spire, Blunt, Onion, Cone }

    /// <summary>
    /// A church body (nave, choir or a transept arm) in the church's frame: x along the axis from the footprint's west end (metres),
    /// z across (north positive), y up from the ground level. <see cref="Aisle"/> &gt; 0 is a raised centre (midtrom): outer walls to
    /// <see cref="AisleEave"/> with a lean-to all round, the centre walls on up to <see cref="Eave"/>. <see cref="AcrossAxis"/> turns a
    /// transept arm: it spans <see cref="Width"/> across the axis and X0–X1 along it, its ridge across the church.
    /// </summary>
    public struct StaveBlock
    {
        public float X0, X1, Width, Aisle, AisleEave, Eave, Pitch;
        public bool AcrossAxis;
        public bool Valid => X1 > X0 && Width > 0;
    }

    /// <summary>A ridge turret or tower at <see cref="X"/> along the axis: one or two stages (square or octagonal) and a cap.</summary>
    public struct StaveTurret
    {
        /// <summary>Along the axis; the turret stands on the ridge of the body under it (or on the ground when <see cref="FromGround"/>).</summary>
        public float X;
        /// <summary>Side of the lower stage, its height over the ridge, side and height of the upper stage (0: none), cap height.</summary>
        public float Side, Stage1, Side2, Stage2, Cap;
        public byte Sides;   // 4 or 8
        public TurretCap Kind;
        public bool FromGround;
        /// <summary>0: the church's wall colour; else its own (Ringebu's red tower, Flesberg's red turret).</summary>
        public uint Rgb;
        /// <summary>0: the church's roof colour; else the cap's own (Ringebu's red spire, Undredal's red spire on a white turret).</summary>
        public uint CapRgb;
    }

    /// <summary>
    /// One stave church's measured shape (plan_20261214_stave_churches §4): parts in metres in the church's frame (see
    /// <see cref="StaveBlock"/>), drawn for a footprint of <see cref="Length"/> × <see cref="Width"/> (the OSM polygon's extent
    /// along and across the nave axis); <see cref="StaveChurches.Fit"/> scales it onto the footprint the game really has.
    /// <see cref="Src"/> names the source of every value group.
    /// </summary>
    public sealed class StaveChurchSpec
    {
        public long Way;
        public string Name;
        public float Length, Width;
        public StaveBlock Nave, Choir, Transept;
        /// <summary>Apse at the choir's east end: radius (0: none), wall height, and the round tower on it (radius, top, cap).</summary>
        public float ApseR, ApseEave, ApseTowerR, ApseTowerTop, ApseCap;
        /// <summary>Gallery (svalgang): depth (0: none), eave height, sides (bits <see cref="N"/>, <see cref="S"/>, <see cref="W"/>, <see cref="E"/>), arcade or closed.</summary>
        public float Gallery, GalleryEave;
        public byte GallerySides;
        public bool Arcade, WestPorch;
        public StaveTurret[] Turrets = new StaveTurret[0];
        /// <summary>Dragon heads per gable end of the nave's top roof (0–2), and on the choir.</summary>
        public byte Dragons, ChoirDragons;
        public bool Crests, TurnedSpires, Crosses = true;
        public uint WallRgb = StaveChurches.Tar, RoofRgb = StaveChurches.TarRoof, TrimRgb = StaveChurches.Tar;
        public Cladding Wall = Cladding.Vertical;
        /// <summary>True: shingle roofs (spon); false: <see cref="RoofCover"/> (a HouseStyles.Roofs index: slate, tile).</summary>
        public bool Shingles = true;
        public int RoofCover = HouseStyles.Slate;
        public bool ShingleWalls;
        /// <summary>Window spacing on the walls (0: none; House.shader windows, trim colour = <see cref="TrimRgb"/>).</summary>
        public float Windows;
        public string Src;

        public const byte N = 1, S = 2, W = 4, E = 8;
    }

    /// <summary>
    /// Norway's stave churches (plan_20261214_stave_churches): which OSM buildings are one (<see cref="Matches"/>), their measured shapes
    /// keyed by OSM way id (<see cref="For"/>), a template for the ones without a record, and the fit onto the footprint. Sources: SNL
    /// (Store norske leksikon), WP (Wikipedia), NK (norgeskirker.no), the measured drawings and photos in
    /// <c>~/rally-bake/raw/stavechurch-refs/</c> (reference only, never shipped; credits in README).
    /// </summary>
    public static class StaveChurches
    {
        /// <summary>Tarred wood in light: walls, and the shingle roofs a little darker.</summary>
        public const uint Tar = 0x4a3526, TarRoof = 0x3d3026, Golden = 0x6e4a2c, White = 0xe8e4da, Red = 0x8e2f23;

        static readonly Regex Name = new Regex("stav(kirke|kyrkje)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex NotAChurch = new Regex("tuft|museum", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>
        /// A stave church: <c>building=church</c> named "… stavkirke" / "… stavkyrkje", not a ruin site (<c>tuft</c>) or a museum
        /// building. Churchyards, car parks and sites carry the same names without <c>building=church</c>.
        /// </summary>
        public static bool Matches(IReadOnlyDictionary<string, string> tags)
        {
            if (tags == null || !tags.TryGetValue("building", out var b) || b != "church") return false;
            if (!tags.TryGetValue("name", out var n) || string.IsNullOrEmpty(n)) return false;
            return Name.IsMatch(n) && !NotAChurch.IsMatch(n);
        }

        static Dictionary<long, StaveChurchSpec> byWay;

        /// <summary>The record for OSM way <paramref name="way"/>, or null (then <see cref="Template"/>).</summary>
        public static StaveChurchSpec For(long way)
        {
            if (byWay == null)
            {
                var d = new Dictionary<long, StaveChurchSpec>();
                foreach (var s in StaveChurchTable.All) d[s.Way] = s;
                byWay = d;
            }
            return byWay.TryGetValue(way, out var r) ? r : null;
        }

        /// <summary>
        /// A small single-nave stave church with a narrower choir, a gallery and a ridge turret, for a match without a record (the modern
        /// ones: Beiarn, Flaaten, Hindrem), sized to its footprint.
        /// </summary>
        public static StaveChurchSpec Template(long way, float length, float width)
        {
            float L = math.max(length, 6), W = math.max(width, 4), g = W > 6 ? 1.2f : 0;
            float naveW = W - 2 * g, naveL = L * 0.62f;
            return new StaveChurchSpec
            {
                Way = way, Name = "template", Length = L, Width = W,
                Nave = new StaveBlock { X0 = g, X1 = g + naveL, Width = naveW, Eave = 4.2f, Pitch = 55 },
                Choir = new StaveBlock { X0 = g + naveL, X1 = L - g * 0.5f, Width = naveW * 0.7f, Eave = 3.6f, Pitch = 55 },
                Gallery = g, GalleryEave = 2.1f, GallerySides = StaveChurchSpec.N | StaveChurchSpec.S | StaveChurchSpec.W, Arcade = true,
                Turrets = new[] { new StaveTurret { X = g + naveL * 0.5f, Side = 1.4f, Stage1 = 1.6f, Cap = 3.5f, Sides = 4, Kind = TurretCap.Spire } },
                Dragons = 1, Crests = true,
                Src = "template (plan §4): proportions of the small single-nave churches (Undredal, Haltdalen, Eidsborg)",
            };
        }

        /// <summary>
        /// The church's frame on a footprint <paramref name="ring"/> (any metres frame, counter-clockwise, x east, y north): the nave axis
        /// (unit vector pointing east-ish), the west end's coordinate along it, and the extents along and across. The axis is the
        /// footprint's dominant edge direction (length-weighted, modulo 90°), of the two perpendicular candidates the one nearer east–west
        /// (every church here has its choir to the east: plan §3), unless that one is clearly the short side; for a cross plan this is still
        /// the nave, not the bounding box's diagonal.
        /// </summary>
        public static void Frame(IReadOnlyList<float2> ring, out float2 centre, out float2 axis, out float length, out float width)
        {
            // Length-weighted mean of 4 × the edge angle (folds the four directions of a rectangle onto one).
            float sx = 0, sy = 0;
            for (int i = 0; i < ring.Count; i++)
            {
                var e = ring[(i + 1) % ring.Count] - ring[i];
                float l = math.length(e);
                if (l < 1e-3f) continue;
                float a = math.atan2(e.y, e.x) * 4;
                sx += l * math.cos(a); sy += l * math.sin(a);
            }
            float t = math.atan2(sy, sx) / 4;   // one of the four directions, (−45°, 45°] from east
            axis = new float2(math.cos(t), math.sin(t));
            if (math.abs(axis.y) > math.abs(axis.x)) axis = new float2(axis.y, -axis.x);
            if (axis.x < 0) axis = -axis;
            Extents(ring, axis, out centre, out length, out width);
            if (length < 0.85f * width)
            {
                // Clearly the short side (Hindrem, 42°): the nave runs the other way; east stays the end with the larger easting.
                axis = new float2(-axis.y, axis.x);
                if (axis.x < 0 || (axis.x == 0 && axis.y < 0)) axis = -axis;
                Extents(ring, axis, out centre, out length, out width);
            }
        }

        static void Extents(IReadOnlyList<float2> ring, float2 axis, out float2 centre, out float length, out float width)
        {
            var across = new float2(-axis.y, axis.x);
            float umin = float.MaxValue, umax = float.MinValue, vmin = float.MaxValue, vmax = float.MinValue;
            foreach (var p in ring) { float u = math.dot(p, axis), v = math.dot(p, across); umin = math.min(umin, u); umax = math.max(umax, u); vmin = math.min(vmin, v); vmax = math.max(vmax, v); }
            length = umax - umin; width = vmax - vmin;
            centre = axis * (umin + umax) * 0.5f + across * (vmin + vmax) * 0.5f;
        }

        /// <summary>
        /// The scales that put <paramref name="spec"/> onto a footprint of <paramref name="length"/> × <paramref name="width"/> (x along,
        /// z across; heights stay as measured), clamped to 0.7–1.3; <paramref name="mismatch"/> is true when the footprint and the record
        /// differ by more than 15 % (a mapped churchyard, a wrong polygon: logged by the caller).
        /// </summary>
        public static float2 Fit(StaveChurchSpec spec, float length, float width, out bool mismatch)
        {
            float sx = length / math.max(spec.Length, 1), sz = width / math.max(spec.Width, 1);
            mismatch = math.abs(sx - 1) > 0.15f || math.abs(sz - 1) > 0.15f;
            return math.clamp(new float2(sx, sz), 0.7f, 1.3f);
        }
    }
}
