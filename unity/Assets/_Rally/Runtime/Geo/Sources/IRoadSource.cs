using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Rally.Core;

namespace Rally.Geo
{
    /// <summary>One OSM <c>highway=*</c> way with its tags and nodes in EPSG:25833 (buildings.js <c>parseElements</c> roads).</summary>
    public sealed class RoadWay
    {
        public long Id;
        public Dictionary<string, string> Tags = new Dictionary<string, string>();
        public List<Utm33> Nodes = new List<Utm33>();

        public string Kind => Tag("highway");
        public string Name => Tag("name") ?? Tag("ref");
        public string Surface => Tag("surface");
        public bool Oneway => Tag("oneway") == "yes";
        public int Maxspeed => int.TryParse(Tag("maxspeed"), out var v) ? v : 0;
        public string Tag(string key) => Tags.TryGetValue(key, out var v) ? v : null;
    }

    /// <summary>
    /// A paved area from the road answer (tasks/road_types_20261211.md): a car park (<c>amenity=parking</c>) or a pedestrian square
    /// (<c>highway=pedestrian</c> + <c>area=yes</c>). <see cref="Outer"/> is its outline, <see cref="Holes"/> its inner rings (EPSG:25833).
    /// </summary>
    public sealed class RoadArea
    {
        public long Id;
        /// <summary>"parking" or the area's highway class ("pedestrian").</summary>
        public string Kind;
        public Dictionary<string, string> Tags = new Dictionary<string, string>();
        public List<Utm33> Outer = new List<Utm33>();
        public List<List<Utm33>> Holes = new List<List<Utm33>>();
        public string Tag(string key) => Tags.TryGetValue(key, out var v) ? v : null;
    }

    /// <summary>Plain road data for a chunk; the Roads layer builds the graph and ribbons from it.</summary>
    public sealed class RoadGraphData
    {
        public List<RoadWay> Ways = new List<RoadWay>();
        /// <summary>Railway lines (<c>railway=*</c> ways: tram, rail, narrow gauge, light rail): beds and rails (Rally.Roads.RailMesh), not part of the road network.</summary>
        public List<RoadWay> Rails = new List<RoadWay>();
        /// <summary>Car parks and pedestrian squares (Rally.Roads.RibbonMesh areas), not part of the road network.</summary>
        public List<RoadArea> Areas = new List<RoadArea>();
        /// <summary>Cycle and foot paths (<c>cycleway</c>; <c>footway</c> / <c>path</c> designated for walkers or cyclists): drawn as strips
        /// (Rally.Roads.RibbonMesh.LineAreasOf), not part of the road network.</summary>
        public List<RoadWay> Paths = new List<RoadWay>();
        /// <summary>NVDB 67 Tunnelløp meeting the bounds (the bundle; empty live): the road's centre line through a tube with its surveyed
        /// height (Rally.Roads.Tunnels.NetworkProfiles: the floor follows them; tasks/plan_20261214_tunnels_audit.md F1). Neighbouring
        /// regions' runs are added for a tube network that goes on into them (Rally.Roads.SharedTubes).</summary>
        public List<NvdbTubeRun> TubeRuns = new List<NvdbTubeRun>();
        /// <summary>The runs the ways' tags were given from (TubeTags.Apply). Unlike <see cref="TubeRuns"/> they stay when the stubs are pruned (Rally.Roads.RoadStubs): Rally.Roads.SharedTubes gives a
        /// tunnel over a region's border its tags again from the runs of all its regions.</summary>
        public List<NvdbTubeRun> TaggedFrom;
        /// <summary>NVDB 69 Tunnelportal points meeting the bounds (EPSG:25833): where a tube meets daylight.</summary>
        public List<Utm33> TubePortals = new List<Utm33>();
        /// <summary>The same NVDB 69 portals as the middle of their line across the mouth with its surveyed height (x E, y N, z the road at the
        /// portal; NaN unknown): a portal's height where NVDB has it (Rally.Roads.Tunnels.NetworkProfiles; Hardangerbrua 2026-12-18).</summary>
        public List<Unity.Mathematics.double3> TubePortalMids = new List<Unity.Mathematics.double3>();
    }

    /// <summary>One NVDB 67 Tunnelløp: its id, its type (property 1130: Berg, Lokk, Løsmasse, …) and its centre line with heights (E, N, Z);
    /// its name (1081) and length in metres (1317, <see cref="TubeTags.LengthOf"/>), and the Tunnel (581) it is a tube of (0 none), for <see cref="TubeTags"/>.</summary>
    public sealed class NvdbTubeRun
    {
        public long Id, Tunnel;
        public string Type, Name;
        public float Length;
        /// <summary>Its cross-section: the profile (1977: "T8,5", "Rektangulært tverrsnitt"; null unknown) and a rectangular one's width wall to wall (3897) and height (10883), 0 unknown.</summary>
        public string Profile;
        public float BoxWidth, BoxHeight;
        /// <summary>Its Tunnelportaler (NVDB 69): the point (or the points of the line) registered, and the length (3097, m; 0 unknown) of the built portal from the tube's
        /// start to the rock. A portal's point may lie anywhere along that structure.</summary>
        public List<(List<Unity.Mathematics.double3> points, float built)> Portals = new List<(List<Unity.Mathematics.double3>, float)>();
        public List<Unity.Mathematics.double3> Points = new List<Unity.Mathematics.double3>();
        Unity.Mathematics.double2 min, max; bool boxed;
        /// <summary>The line's box in plan.</summary>
        public Unity.Mathematics.double2 Min { get { Box(); return min; } }
        public Unity.Mathematics.double2 Max { get { Box(); return max; } }
        void Box()
        {
            if (boxed) return;
            boxed = true; min = double.PositiveInfinity; max = double.NegativeInfinity;
            foreach (var p in Points) { min = Unity.Mathematics.math.min(min, p.xy); max = Unity.Mathematics.math.max(max, p.xy); }
        }
    }

    public interface IRoadSource
    {
        Task<RoadGraphData> FetchRoads(Bounds25833 bounds, CancellationToken ct);
    }
}
