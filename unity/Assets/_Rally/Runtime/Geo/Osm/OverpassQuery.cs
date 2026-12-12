namespace Rally.Geo
{
    /// <summary>
    /// The Overpass queries. <see cref="Build"/>: one per coarse tile (buildings.js <c>fetchOsmChunkNow</c>), buildings, land
    /// use / natural polygons, waterways and power lines with full geometry; ways only for land cover (multipolygon relations
    /// for forests can span hundreds of km² and make Overpass time out). Water multipolygons come too, up to
    /// <see cref="MaxLakeOutlineM"/> of outline: lakes mapped as relations (Kasfjordvatnet, r17085159) were never drawn
    /// (2026-12-02). <see cref="BuildRoads"/>:
    /// the drivable roads alone, one per road region of 3 × 3 tiles (Rally.Gameplay.RoadRegions), so neighbouring tiles share
    /// one answer and roads never wait behind a tile's houses and fields (2026-11-22).
    /// </summary>
    public static class OverpassQuery
    {
        public static readonly string[] AreaLanduse = { "farmland", "meadow", "orchard", "farmyard", "grass", "forest",
            "residential", "industrial", "commercial", "retail", "quarry", "cemetery" };
        public static readonly string[] AreaNatural = { "wood", "water", "wetland", "scrub", "grassland", "heath", "bare_rock", "scree", "sand", "glacier" };
        public static readonly string[] Waterways = { "river", "stream", "canal", "drain", "ditch" };
        /// <summary>
        /// The drawn classes. The <c>*_link</c> ways are the ramps and slip roads of junctions: without them roads stopped
        /// short of every motorway / trunk junction (2026-11-22). <c>pedestrian</c> streets and <c>busway</c>s are drawn and driven in free drive
        /// but never part of a stage (Rally.Roads.RoadGraph.IsBarred; tasks/road_types_20261211.md). Not <c>road</c> (unknown class), <c>construction</c>.
        /// </summary>
        public static readonly string[] RoadClasses = { "motorway", "trunk", "primary", "secondary", "tertiary", "unclassified", "residential", "living_street", "service", "track",
            "motorway_link", "trunk_link", "primary_link", "secondary_link", "tertiary_link", "pedestrian", "busway", "raceway" };
        /// <summary>The railway lines asked with the roads (Rally.Roads.RailMesh): tram tracks, railways (abandoned, disused, razed are other
        /// values and not asked).</summary>
        public static readonly string[] RailClasses = { "tram", "rail", "narrow_gauge", "light_rail" };
        /// <summary>Path classes drawn as strips (Rally.Geo.RoadGraphData.Paths): every cycleway (gang- og sykkelvei), footways and paths
        /// designated for walkers or cyclists; not sidewalks or crossings (the street is drawn there), not trails or steps.</summary>
        public static readonly string[] PathClasses = { "cycleway", "footway", "path" };
        public static readonly string[] PowerLines = { "line", "minor_line" };

        /// <summary>
        /// The longest water multipolygon outline asked for, in metres (Overpass <c>length()</c>, the sum of its member ways).
        /// Mjøsa (r5301, 32 700 nodes) made each Lillehammer tile's answer 1.9 MB instead of 0.18 MB; the lakes and river
        /// pieces under this are a few hundred nodes each.
        /// </summary>
        public const int MaxLakeOutlineM = 50000;

        public static string Build(LatLonBounds b)
        {
            string bbox = Bbox(b);
            return "[out:json][timeout:45];("
                + $"way[\"building\"]({bbox});"
                + $"relation[\"building\"][\"type\"=\"multipolygon\"]({bbox});"
                + $"way[\"landuse\"~\"^({string.Join("|", AreaLanduse)})$\"]({bbox});"
                + $"way[\"natural\"~\"^({string.Join("|", AreaNatural)})$\"]({bbox});"
                + $"relation[\"natural\"~\"^(water|glacier)$\"][\"type\"=\"multipolygon\"]({bbox})(if:length()<{MaxLakeOutlineM});"
                + $"way[\"waterway\"~\"^({string.Join("|", Waterways)})$\"]({bbox});"
                + $"way[\"power\"~\"^({string.Join("|", PowerLines)})$\"]({bbox});"
                + ");out geom;";
        }

        /// <summary>
        /// The roads of a road region: <c>out tags geom</c> (no node ids, 18 % smaller than <c>out geom</c>; measured 3.4 vs
        /// 4.1 MB for Lillehammer's 3 × 3 tiles). Only <see cref="RoadTags"/> are kept of the tags (<see cref="OverpassSource"/>).
        /// </summary>
        public static string BuildRoads(LatLonBounds b)
        {
            string bbox = Bbox(b);
            // Version 3: the railway lines and the paved areas (car parks, pedestrian squares) too (tasks/road_types_20261211.md).
            return "[out:json][timeout:45];("
                + $"way[\"highway\"~\"^({string.Join("|", RoadClasses)})$\"]({bbox});"
                + $"way[\"railway\"~\"^({string.Join("|", RailClasses)})$\"]({bbox});"
                + $"way[\"highway\"=\"cycleway\"][\"cycleway\"!=\"crossing\"]({bbox});"
                + $"way[\"highway\"~\"^(footway|path)$\"][\"foot\"=\"designated\"][\"footway\"!~\"^(sidewalk|crossing)$\"]({bbox});"
                + $"way[\"highway\"~\"^(footway|path)$\"][\"bicycle\"=\"designated\"][\"footway\"!~\"^(sidewalk|crossing)$\"]({bbox});"
                + $"way[\"amenity\"=\"parking\"]({bbox});"
                + $"relation[\"amenity\"=\"parking\"][\"type\"=\"multipolygon\"]({bbox});"
                + $"relation[\"highway\"=\"pedestrian\"][\"type\"=\"multipolygon\"]({bbox});"
                + ");out tags geom;";
        }

        /// <summary>The road tags the game reads (lanes and width, surface, bridges, tunnels, barred, names, signs, limits and one-way for the
        /// markings, roundabouts); the rest is dropped before caching. <c>width</c> / <c>est_width</c> came with <see cref="RoadsVersion"/> 2. <c>junction</c> was added without bumping <see cref="RoadsVersion"/> (that would
        /// fetch every cached region again): answers cached before it have no roundabout tags, and rings are then found as closed ways
        /// (RoadGraph.IsRoundabout).</summary>
        public static readonly string[] RoadTags = { "highway", "name", "ref", "surface", "lanes", "bridge", "tunnel", "ford", "access", "motorroad", "oneway", "maxspeed", "layer", "junction", "width", "est_width",
            // RoadsVersion 3: bus / psv-only streets (barred), the railway lines and the paved areas (car parks: which kind, not under ground).
            "motor_vehicle", "motorcar", "vehicle", "psv", "bus", "railway", "area", "amenity", "parking", "location", "building", "type",
            // Paths and railways: which paths (designated, not sidewalks or crossings), which tracks (yards and sidings left out).
            "foot", "bicycle", "footway", "cycleway", "service" };

        static string Bbox(LatLonBounds b) => $"{Http.Fixed(b.MinLat, 6)},{Http.Fixed(b.MinLon, 6)},{Http.Fixed(b.MaxLat, 6)},{Http.Fixed(b.MaxLon, 6)}";

        /// <summary>
        /// Bumped whenever <see cref="Build"/> changes: answers cached for an older query (no link roads in version 1, roads
        /// inside in version 2, no water relations in version 3, no glaciers in version 4) are not used for the new one.
        /// </summary>
        public const int Version = 5;

        /// <summary>
        /// The key of a tile's answer from the version 2 query (roads, houses, fields, water and power lines in one): read when
        /// cached, never asked for any more. A browser that has an area cached under it loads no Overpass answer there again.
        /// </summary>
        public static string OldCacheKey(LatLonBounds b)
            => $"overpass2:{Http.Fixed(b.MinLat, 5)},{Http.Fixed(b.MinLon, 5)},{Http.Fixed(b.MaxLat, 5)},{Http.Fixed(b.MaxLon, 5)}";

        /// <summary>
        /// The key of a tile's answer from the version 3 query (no water multipolygons, 2026-12-03): used when cached, so the bump
        /// to version 4 did not make every cached area ask Overpass again (owner 2026-12-06: "cache all downloaded data so that
        /// reruns go fast"); such a tile lacks only the lakes mapped as relations.
        /// </summary>
        public static string PreviousCacheKey(LatLonBounds b)
            => $"overpass3:{Http.Fixed(b.MinLat, 5)},{Http.Fixed(b.MinLon, 5)},{Http.Fixed(b.MaxLat, 5)},{Http.Fixed(b.MaxLon, 5)}";

        /// <summary>Bumped whenever <see cref="BuildRoads"/> or <see cref="RoadTags"/> change: version 3 (2026-12-11) adds pedestrian streets,
        /// busways, tram lines and car parks; answers cached under <c>osmroads2:</c> are no longer read (the cache ages them out).</summary>
        public const int RoadsVersion = 3;

        /// <summary>The road region's cache key, <c>osmroads3:minLat,minLon,maxLat,maxLon</c> at 5 decimals.</summary>
        public static string RoadsCacheKey(LatLonBounds b)
            => $"osmroads{RoadsVersion}:{Http.Fixed(b.MinLat, 5)},{Http.Fixed(b.MinLon, 5)},{Http.Fixed(b.MaxLat, 5)},{Http.Fixed(b.MaxLon, 5)}";

        /// <summary>buildings.js cache key <c>overpass:minLat,minLon,maxLat,maxLon</c> at 5 decimals, with the query <see cref="Version"/>: <c>overpass5:…</c>.</summary>
        public static string CacheKey(LatLonBounds b)
            => $"overpass{Version}:{Http.Fixed(b.MinLat, 5)},{Http.Fixed(b.MinLon, 5)},{Http.Fixed(b.MaxLat, 5)},{Http.Fixed(b.MaxLon, 5)}";

        /// <summary>The POST body: <c>data=</c> + encodeURIComponent(query).</summary>
        public static string Body(string query) => "data=" + Http.EncodeUriComponent(query);
    }
}
