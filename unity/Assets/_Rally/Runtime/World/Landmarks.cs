using System.Collections.Generic;
using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>A landmark part's roof (OSM <c>roof:shape</c>).</summary>
    public enum LandmarkRoof : byte { Flat, Gable, Hipped, Pyramid, Skillion, Dome, Onion }

    /// <summary>
    /// One OSM <c>building:part</c> (or a hand-made block): an outline in metres east/north of the landmark's anchor, walls from
    /// <see cref="MinH"/> to <see cref="H"/> − <see cref="RoofH"/> over the ground, then the roof up to <see cref="H"/>.
    /// </summary>
    public struct LandmarkPart
    {
        public float2[] Ring;
        public float MinH, H, RoofH;
        public LandmarkRoof Roof;
        /// <summary>Skillion: the compass direction the roof slopes down towards (−1: along the outline's long side).</summary>
        public float DirDeg;
        /// <summary>Gable: the ridge across the outline's long side (OSM <c>roof:orientation=across</c>).</summary>
        public bool Across;
        public uint Wall, RoofRgb;
        /// <summary>House.shader landmark material: 0 none, 1 glass, 2 ribbed metal, 3 niche grid.</summary>
        public byte Mat;
        /// <summary>Lowest LOD that still draws it (2: all LODs; 0: LOD0 only, small details).</summary>
        public byte MaxLod;
        /// <summary>Old masonry (<see cref="Buildings.MasonryUse"/>): rough stone up to this height, <see cref="Wall"/> over it as worn plaster with the brick showing (0: a plain wall).</summary>
        public float StoneTo;
        /// <summary>A gable part's crow-stepped gable ends: 1 the southern or western one, 2 the other, 3 both.</summary>
        public byte Steps;
        /// <summary>Its walls are an open row of round arches (a balustrade's posts).</summary>
        public bool Arcade;
        /// <summary>A point record's part that stops the car (<see cref="Buildings.PartsFaces"/>).</summary>
        public bool Solid;
    }

    /// <summary>A body turned about an upright axis (a tower's cap, a spire): <see cref="Sides"/> corners, rings of (radius, height); <see cref="Rgb"/> per band between two rings.</summary>
    public struct LandmarkTurn
    {
        public float2 C;
        public int Sides;
        /// <summary>The first corner's direction (compass degrees).</summary>
        public float Turn;
        public float[] RY;
        public uint[] Rgb;
        /// <summary>The band drawn as an open arcade (a lantern under a spire; −1: none).</summary>
        public int Arcade;
        public byte MaxLod;
    }

    /// <summary>N openings (dark glass, panes in the trim colour) spread evenly along a wall from A to B, the outside on the right; Y is the sill's height.</summary>
    public struct LandmarkOpenings
    {
        public float2 A, B;
        public float Y, W, H;
        public int N;
        /// <summary>0 square, 1 a round arch on top, 2 round.</summary>
        public byte Shape;
        /// <summary>Not 0: a tidy row on a plain wall, drawn by the shader on one strip of the <see cref="Wall"/>'s colour, each window with a surround in this one.</summary>
        public uint Frame, Wall;
    }

    /// <summary>The bespoke shapes (plan_20261214_landmarks §4 tier B), built by <see cref="Buildings.LandmarkMeshes"/>; Park by World/VigelandPark,
    /// Arch (a hole through a mountain: Torghatten) by World/Torghatten.</summary>
    public enum LandmarkShape : byte { None, Lighthouse, Globe, Deck, Hull, Twist, Tent, Inrun, Column, Park, Arch }

    /// <summary>A rampart along an OSM wall line (metres east/north of the anchor): a sloped stone face, a grass top.</summary>
    public struct LandmarkWall
    {
        public float2[] Line;
        public float Height, Base, Top;
        /// <summary>Measured walls (metres above the sea at each point of <see cref="Line"/>): the foot outside and the crown. The line is the outer face, the outside on
        /// its right (OSM's rule for city walls), <see cref="Top"/> the crown's width. Null: <see cref="Height"/> over the ground, sloped on both sides.</summary>
        public float[] Foot, Crown;
    }

    /// <summary>
    /// One landmark (plan_20261214_landmarks §3): what it replaces (an OSM building by type and id, or nothing for a point/wall record),
    /// where it stands (<see cref="Anchor"/>, EPSG:25833: the footprint's centroid in the OSM extract, or the point), its parts, walls and
    /// bespoke shape, the buildings it hides, and the sources.
    /// </summary>
    public sealed class LandmarkSpec
    {
        public string Name, Slug;
        /// <summary>'w' way, 'r' relation, 'p' a point record (placed by the tile holding <see cref="Anchor"/>).</summary>
        public char Type;
        public long Id;
        public double2 Anchor;
        /// <summary>The OSM outline in the extract (metres from the anchor; null for a point record): the preview's and tests' footprint.</summary>
        public float2[] Footprint;
        public LandmarkPart[] Parts = new LandmarkPart[0];
        public LandmarkWall[] Walls = new LandmarkWall[0];
        /// <summary>The same landmark with other walls (<see cref="Buildings.OpenAtRoads"/>).</summary>
        public LandmarkSpec With(LandmarkWall[] walls) { var s = (LandmarkSpec)MemberwiseClone(); s.Walls = walls; return s; }
        public LandmarkShape Shape;
        public float[] Args = new float[0];
        /// <summary>Other OSM buildings (way ids) inside it that would draw a house in it.</summary>
        public long[] Hide = new long[0];
        /// <summary>No house pad carve under it (over a river, off a cliff, at the fjord's edge).</summary>
        public bool NoPad;
        /// <summary>Every part's heights from the ground at the anchor, not from its own ground (OSM measures the parts of a structure
        /// on a steep slope from one base: Holmenkollbakken's tower stack overhangs ground falling 33 m (DTM 1), and from each part's own
        /// ground it came out as a near-level staircase hanging over the hill).</summary>
        public bool OneBase;
        /// <summary>Every height is in metres above the sea (measured in Kartverket's surface and terrain models), not from the ground.</summary>
        public bool Asl;
        public LandmarkTurn[] Turns = new LandmarkTurn[0];
        public LandmarkOpenings[] Openings = new LandmarkOpenings[0];
        /// <summary>A point record whose elements reach this far (m) from the anchor: every tile within it builds the ones it holds (the
        /// Vigeland park, World/VigelandPark); 0: only the anchor's tile.</summary>
        public float Reach;
        /// <summary>A point record's ground levelled round its anchor: radius (0: not) and height above the sea.</summary>
        public float2 Level;
        /// <summary>No wall collider (out of the car's reach).</summary>
        public bool NoCollider;
        /// <summary>Window spacing on plain walls (0: none) and the storey height.</summary>
        public float Windows, Storey = 3.6f;
        /// <summary>House.shader wall cladding for plain walls (HouseStyles Cladding) and roof covering (HouseStyles.Roofs index).</summary>
        public Cladding Cladding = Cladding.Render;
        public int Cover = HouseStyles.MetalGrey;
        public uint Trim = 0xe8e6e0;
        /// <summary>A gravel square round it (metres from the anchor; null: none): ground cover only (LandcoverSplat.RasterizeSquares).</summary>
        public float2[] Square;
        /// <summary>Grass strips in it, 9 m wide along these lines.</summary>
        public float2[][] Lawns = new float2[0][];
        public string Src;
        public bool IsPoint => Type == 'p';
    }

    /// <summary>
    /// Norway's famous landmarks (plan_20261214_landmarks): the records keyed by (OSM type, id), the point records, the buildings they
    /// hide, and the restyled ordinary houses (tier S). Everything is in the code: nothing about them is fetched at run time.
    /// </summary>
    public static class Landmarks
    {
        static Dictionary<(char, long), LandmarkSpec> byKey;
        static HashSet<long> hidden;
        static LandmarkSpec[] squares;
        /// <summary>The records with a gravel square.</summary>
        public static LandmarkSpec[] Squares { get { Init(); return squares; } }

        static void Init()
        {
            if (byKey != null) return;
            var d = new Dictionary<(char, long), LandmarkSpec>();
            var h = new HashSet<long>();
            foreach (var s in LandmarkTable.All)
            {
                if (!s.IsPoint) d[(s.Type, s.Id)] = s;
                foreach (var w in s.Hide) h.Add(w);
            }
            squares = System.Array.FindAll(LandmarkTable.All, s => s.Square != null);
            byKey = d; hidden = h;
        }

        /// <summary>'r' for a relation's polygon (the bundle and Overpass tag it <c>type=multipolygon</c>), else 'w'.</summary>
        public static char TypeOf(IReadOnlyDictionary<string, string> tags)
            => tags != null && tags.TryGetValue("type", out var t) && t == "multipolygon" ? 'r' : 'w';

        /// <summary>The landmark that replaces OSM building (<paramref name="type"/>, <paramref name="id"/>), or null.</summary>
        public static LandmarkSpec For(char type, long id) { Init(); return byKey.TryGetValue((type, id), out var s) ? s : null; }

        /// <summary>True for a building drawn as part of a landmark (a way inside it), not as a house.</summary>
        public static bool Hidden(char type, long id) { Init(); return type == 'w' && hidden.Contains(id); }

        /// <summary>The point and wall records whose anchor lies in the square [origin, origin + size).</summary>
        public static void PointsIn(double2 origin, double size, List<LandmarkSpec> into)
        {
            foreach (var s in LandmarkTable.All)
            {
                if (!s.IsPoint) continue;
                var d = s.Anchor - origin;
                if (d.x >= -s.Reach && d.x < size + s.Reach && d.y >= -s.Reach && d.y < size + s.Reach) into.Add(s);
            }
        }

        /// <summary>
        /// Tier S (plan §4): an ordinary OSM house that keeps the house generator but takes its landmark's colours and roof (Bryggen's
        /// wharf row, Stiftsgården, Eidsvollsbygningen, Kristiansten's donjon). True when it changed <paramref name="s"/>.
        /// </summary>
        public static bool Restyle(char type, long id, ref HouseStyle s) => type == 'w' && LandmarkTable.Restyle(id, ref s);
    }
}
