using System;
using Rally.Core;
using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>One VIEW (<see cref="NatureSites.Views"/>): where the car must stand, and the camera's glide.</summary>
    public sealed class ViewSpec
    {
        public string Name;
        /// <summary>The parking bay (latitude, longitude) and how close (m) the car must stand to it.</summary>
        public double Lat, Lon;
        public float Radius = 90f;
        /// <summary>The camera's glide from one pose to the other and what it looks at (latitude, longitude, metres above the sea).</summary>
        public double3 From, To, Look;
        public Utm33 At => Proj.ToUtm(new LatLon(Lat, Lon));
        /// <summary>One would have to walk there: the picture fades over instead of flying (m from the bay to the first pose).</summary>
        public const float FlyWithin = 450f;
        public bool Far => math.distance(new double2(At.E, At.N), Plan(From)) > FlyWithin;
        public static double2 Plan(double3 p) { var u = Proj.ToUtm(new LatLon(p.x, p.y)); return new double2(u.E, u.N); }
    }

    public static partial class NatureSites
    {
        const double Nan = double.NaN, Level = WalkSpec.Level;

        /// <summary>
        /// The lookouts beside the roads (Statens vegvesen's National Tourist Routes and others), drawn simply: the walkways where OSM maps them
        /// (Ørnesvingen w180977901, Flydalsjuvet's railing w172285673, Trollstigen w180976168 …, Tungeneset w168913003, Vøringsfossen's steps
        /// w304974696/699), Bergsbotn's 44 m ramp from its node n894102406; heights and materials by eye after photographs.
        /// </summary>
        public static readonly LookoutSpec[] Lookouts =
        {
            new LookoutSpec { Name = "Ørnesvingen", Lat = 62.12624, Lon = 7.16710, Walks = new[]
            {
                new WalkSpec { Style = WalkStyle.Concrete, Width = 3.2f, Right = true, Left = false, End = false, Line = new[]
                    { 62.126330, 7.167010, 0.25, 62.126294, 7.167060, 0.3, 62.126262, 7.167040, 0.35, 62.126213, 7.167040, 0.4, 62.126185, 7.167055, 0.4, 62.126150, 7.167085, 0.4, 62.126122, 7.167190, 0.35, 62.126100, 7.167290, 0.3, 62.126080, 7.167440, 0.2 } },
                // The concrete deck out from the bend over the drop (OSM r6535285, 30 m).
                new WalkSpec { Style = WalkStyle.Concrete, Width = 7f, EndWidth = 6f, Line = new[] { 62.126296, 7.167090, 0.35, 62.126292, 7.166820, Level, 62.126308, 7.166540, Level } },
            } },
            new LookoutSpec { Name = "Flydalsjuvet", Lat = 62.08996, Lon = 7.22295, Walks = new[]
            {
                new WalkSpec { Style = WalkStyle.Timber, Width = 2.6f, Left = false, End = false, Line = new[]
                    { 62.0902243, 7.2232952, 0.3, 62.0901941, 7.2232631, 0.3, 62.0901221, 7.2231676, 0.3, 62.0900545, 7.2230332, 0.3, 62.0899848, 7.2229172, 0.35, 62.0899595, 7.2228767, 0.4, 62.0898847, 7.2227993, 0.5 } },
                new WalkSpec { Style = WalkStyle.Timber, Width = 7f, EndWidth = 5f, Line = new[] { 62.0899100, 7.2228600, 0.45, 62.0899150, 7.2227600, Level, 62.0899250, 7.2226700, Level } },
                new WalkSpec { Style = WalkStyle.Timber, Width = 2.6f, Left = false, End = false, Line = new[]
                    { 62.0898794, 7.2228158, 0.5, 62.0898223, 7.2227955, 0.4, 62.0897783, 7.2228170, 0.35, 62.0897331, 7.2228644, 0.3, 62.0896353, 7.2229794, 0.3, 62.0895358, 7.2231415, 0.3 } },
            } },
            new LookoutSpec { Name = "Trollstigen", Lat = 62.45430, Lon = 7.66780, Walks = new[]
            {
                new WalkSpec { Style = WalkStyle.Corten, Width = 2.4f, End = false, Line = new[]
                    { 62.4538434, 7.6651154, 0.6, 62.4539424, 7.6651622, 0.4, 62.4541911, 7.6653961, 0.4, 62.4543296, 7.6658664, 0.4, 62.4545914, 7.6660688, 0.4, 62.4546958, 7.6663968, 0.4, 62.4548368, 7.6668116, 0.5, 62.4549656, 7.6669491, 0.7, 62.4550183, 7.6671123, 0.9 } },
                // Utsikten: two prongs out over the edge, 200 m above Isterdalen.
                new WalkSpec { Style = WalkStyle.Corten, Width = 3.4f, EndWidth = 5.5f, Line = new[] { 62.4550183, 7.6671123, 0.9, 62.4550500, 7.6671550, Level, 62.4551150, 7.6672350, Level } },
                new WalkSpec { Style = WalkStyle.Corten, Width = 2.4f, EndWidth = 3.6f, Line = new[] { 62.4550183, 7.6671123, 0.9, 62.4550262, 7.6670263, Level, 62.4550380, 7.6669000, Level } },
                new WalkSpec { Style = WalkStyle.Corten, Width = 2.2f, End = false, Left = false, Right = false, Line = new[]
                    { 62.4546958, 7.6663968, 0.4, 62.4545399, 7.6667914, 0.25, 62.4543991, 7.6675102, 0.25, 62.4543780, 7.6682250, 0.25, 62.4544084, 7.6685737, 0.25, 62.4545170, 7.6690659, 0.25, 62.4545460, 7.6704651, 0.25, 62.4545861, 7.6709422, 0.25, 62.4546817, 7.6715067, 0.3 } },
                // The lower platform by the edge.
                new WalkSpec { Style = WalkStyle.Corten, Width = 3f, EndWidth = 5f, Line = new[] { 62.4549400, 7.6724100, 0.4, 62.4549968, 7.6723600, Level, 62.4550700, 7.6722700, Level } },
            } },
            new LookoutSpec { Name = "Trollveggen besøkssenter", Lat = 62.48960, Lon = 7.76010, HouseId = 172590431, Building = b => b.Body(
                // A glass front towards the wall, its top a mountain's outline (the footprint: OSM w172590431).
                new[] { 62.489512, 7.759788, 62.489696, 7.759784, 62.489696, 7.759960, 62.489696, 7.760130, 62.489696, 7.760280, 62.489696, 7.760424, 62.489504, 7.760432 },
                new[] { 4.2f, 5.2f, 9.5f, 6.4f, 8.6f, 4.6f, 4.0f }, 0x7fu, LookoutBuild.RailC, LookoutBuild.RailC, 1.2f) },
            new LookoutSpec { Name = "Bergsbotn", Lat = 69.42308, Lon = 17.50384, Walks = new[]
            {
                new WalkSpec { Style = WalkStyle.Timber, Width = 3f, EndWidth = 3.6f, Line = new[]
                    { 69.4230300, 17.5041500, 0.3, 69.4230800, 17.5040200, Level, 69.4231150, 17.5038400, Level, 69.4231300, 17.5036000, Level, 69.4231250, 17.5033300, Level } },
            } },
            new LookoutSpec { Name = "Tungeneset", Lat = 69.48740, Lon = 17.33265, Walks = new[]
            {
                new WalkSpec { Style = WalkStyle.Timber, Width = 2.6f, End = false, Line = new[]
                    { 69.4870300, 17.3329800, 0.3, 69.4870817, 17.3328892, 0.4, 69.4873800, 17.3327200, 0.7, 69.4876900, 17.3325500, 0.8, 69.4879869, 17.3323829, 0.4 } },
            } },
            new LookoutSpec { Name = "Vøringsfossen", Lat = 60.42700, Lon = 7.25270, Walks = new[]
            {
                // The step bridge over the river above the fall: 47 m, 99 steps, 16 m higher on the Fossli side.
                new WalkSpec { Style = WalkStyle.Steel, Width = 1.8f, End = false, Steps = true, Line = new[] { 60.4261960, 7.2512300, 0.8, 60.4261653, 7.2516833, Nan, 60.4261860, 7.2521300, 0.8 } },
                // The platforms along the rim at Fossli.
                new WalkSpec { Style = WalkStyle.Steel, Width = 2.2f, End = false, Left = true, Right = false, Line = new[]
                    { 60.4275861, 7.2536400, 0.3, 60.4278510, 7.2536500, 0.3, 60.4280586, 7.2534200, 0.3 } },
                new WalkSpec { Style = WalkStyle.Steel, Width = 3f, EndWidth = 5f, Line = new[] { 60.4278400, 7.2536600, 0.5, 60.4278500, 7.2535000, Level, 60.4278600, 7.2533600, Level } },
                new WalkSpec { Style = WalkStyle.Steel, Width = 3f, EndWidth = 4.4f, Line = new[] { 60.4269500, 7.2530000, 0.3, 60.4269700, 7.2528400, Level, 60.4269900, 7.2526800, Level } },
            } },
            new LookoutSpec { Name = "Viewpoint Snøhetta", Lat = 62.22398, Lon = 9.49005, HouseId = 236091178, Building = b => b.Body(
                // A plain rusted steel frame round a glass front that looks north to Snøhetta (the footprint: OSM w236091178).
                new[] { 62.22394, 9.489932, 62.224048, 9.490048, 62.22402, 9.49016, 62.223916, 9.490044 }, new[] { 3.4f, 3.4f, 3.4f, 3.4f }, 0b0010u | 0b0001u, LookoutBuild.CortenC, LookoutBuild.CortenC, 2.6f) },
            new LookoutSpec { Name = "Øygardsstølen", Lat = 59.04676, Lon = 6.65206, HouseId = 244225137, Building = b => b.Body(
                // The half-round restaurant at the edge, 640 m over Lysebotn (the footprint: OSM w244225137).
                new[] { 59.046632, 6.651904, 59.046756, 6.651872, 59.046776, 6.651788, 59.046836, 6.651884, 59.046864, 6.652024, 59.046852, 6.652168, 59.046808, 6.652284, 59.046772, 6.652320, 59.046664, 6.652052 },
                new[] { 4.2f, 4.2f, 4.4f, 4.6f, 4.6f, 4.6f, 4.6f, 4.4f, 4.2f }, 0b0_0111_1110u, LookoutBuild.TimberC, LookoutBuild.RailC, 1.5f) },
        };

        /// <summary>Is OSM building <paramref name="id"/> drawn by a lookout here (the houses leave it out)?</summary>
        public static bool DrawsHouse(long id)
        {
            foreach (var l in Lookouts) if (l.HouseId != 0 && l.HouseId == id) return true;
            return false;
        }

        /// <summary>
        /// VIEW: the bays and the camera's glides. Heights are metres above the sea (Kartverket); the game keeps the camera over the drawn ground. The
        /// four walks (Preikestolen, Trolltunga, Kjeragbolten, Besseggen) are shown from the car park their path starts at.
        /// </summary>
        public static readonly ViewSpec[] Views =
        {
            new ViewSpec { Name = "LÅTEFOSSEN", Lat = 59.94830, Lon = 6.58365, Radius = 70, From = new double3(59.94790, 6.58300, 199), To = new double3(59.94770, 6.58275, 213), Look = new double3(59.94765, 6.58800, 258) },
            new ViewSpec { Name = "VØRINGSFOSSEN", Lat = 60.42640, Lon = 7.25520, Radius = 130, From = new double3(60.42800, 7.25360, 724), To = new double3(60.42855, 7.25060, 668), Look = new double3(60.42700, 7.25110, 560) },
            new ViewSpec { Name = "ØRNESVINGEN", Lat = 62.12625, Lon = 7.16770, Radius = 70, From = new double3(62.12590, 7.16660, 527), To = new double3(62.12380, 7.16150, 520), Look = new double3(62.10700, 7.10200, 120) },
            new ViewSpec { Name = "FLYDALSJUVET", Lat = 62.08990, Lon = 7.22310, Radius = 70, From = new double3(62.09000, 7.22260, 316), To = new double3(62.09230, 7.21950, 322), Look = new double3(62.10700, 7.18800, 60) },
            new ViewSpec { Name = "TROLLSTIGEN", Lat = 62.45340, Lon = 7.66380, Radius = 150, From = new double3(62.45470, 7.66720, 704), To = new double3(62.45640, 7.66950, 700), Look = new double3(62.46300, 7.67200, 330) },
            new ViewSpec { Name = "TROLLVEGGEN", Lat = 62.48930, Lon = 7.76090, Radius = 90, From = new double3(62.48950, 7.75900, 75), To = new double3(62.48700, 7.74700, 520), Look = new double3(62.48250, 7.72900, 1250) },
            new ViewSpec { Name = "PREIKESTOLEN", Lat = 58.99170, Lon = 6.13850, Radius = 350, From = new double3(58.98590, 6.18770, 652), To = new double3(58.98560, 6.19230, 640), Look = new double3(58.98770, 6.18890, 588) },
            new ViewSpec { Name = "KJERAGBOLTEN", Lat = 59.04575, Lon = 6.65180, Radius = 200, From = new double3(59.033631, 6.593431, 989.5), To = new double3(59.033680, 6.593321, 986.6), Look = new double3(59.033751, 6.593201, 983.0) },
            new ViewSpec { Name = "TROLLTUNGA", Lat = 60.13150, Lon = 6.63200, Radius = 900, From = new double3(60.133138, 6.754415, 1195), To = new double3(60.133140, 6.754162, 1187.5), Look = new double3(60.132860, 6.754015, 1181) },
            new ViewSpec { Name = "BESSEGGEN", Lat = 61.49350, Lon = 8.81550, Radius = 350, From = new double3(61.50380, 8.73700, 1660), To = new double3(61.50250, 8.72400, 1560), Look = new double3(61.50300, 8.70000, 1330) },
            new ViewSpec { Name = "BERGSBOTN", Lat = 69.42297, Lon = 17.50420, Radius = 70, From = new double3(69.42315, 17.50320, 112), To = new double3(69.42400, 17.49800, 130), Look = new double3(69.44500, 17.45000, 60) },
            new ViewSpec { Name = "TUNGENESET", Lat = 69.48680, Lon = 17.33310, Radius = 90, From = new double3(69.48760, 17.33255, 12), To = new double3(69.48900, 17.33300, 14), Look = new double3(69.51500, 17.39000, 280) },
            new ViewSpec { Name = "SNØHETTA", Lat = 62.22700, Lon = 9.51800, Radius = 500, From = new double3(62.22350, 9.48960, 1232), To = new double3(62.22440, 9.48950, 1226), Look = new double3(62.24400, 9.47000, 1310) },
            new ViewSpec { Name = "SALTSTRAUMEN", Lat = 67.23200, Lon = 14.62200, Radius = 260, From = new double3(67.23270, 14.61950, 14), To = new double3(67.23000, 14.62100, 38), Look = new double3(67.23150, 14.61500, 0) },
            new ViewSpec { Name = "STALHEIM", Lat = 60.83480, Lon = 6.68050, Radius = 120, From = new double3(60.83560, 6.68300, 390), To = new double3(60.83700, 6.68700, 400), Look = new double3(60.84700, 6.73000, 200) },
        };
    }
}
