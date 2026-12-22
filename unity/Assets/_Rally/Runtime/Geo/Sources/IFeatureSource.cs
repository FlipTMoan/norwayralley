using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Rally.Core;

namespace Rally.Geo
{
    /// <summary>A building footprint: the outer ring with the most vertices (buildings.js ignores holes and courtyards).</summary>
    public sealed class Building
    {
        public long Id;
        public List<Utm33> Polygon = new List<Utm33>();
        public Dictionary<string, string> Tags = new Dictionary<string, string>();
    }

    /// <summary>
    /// A land-use / natural polygon (fields, forest, water, wetland, built-up, rock …), as buildings.js
    /// <c>areas</c>: <see cref="Kind"/> is the landuse or natural value, water and wetland polygons are
    /// in here too (<see cref="IsWater"/>).
    /// </summary>
    public sealed class Area
    {
        public string Kind, Leaf, Water, Wetland, Name;
        /// <summary>The OSM way or relation id (a piece of a lake cut by the bundle has its own negative id); 0 when unknown.</summary>
        public long Id;
        /// <summary>The lake's surface, metres, baked into the bundle for water wider than a coarse tile (tag <c>rally:level</c>); NaN: none.</summary>
        public float Level = float.NaN;
        /// <summary>Flowing water that drops too much for one flat level (tag <c>rally:sloped</c>, bake_osm.py): not drawn as a lake.</summary>
        public bool Sloped;
        public List<List<Utm33>> Rings = new List<List<Utm33>>();
        public bool IsWater => Kind == "water";
    }

    /// <summary>River / stream centre line (buildings.js <c>waterways</c>).</summary>
    public sealed class Waterway
    {
        public string Kind, Name;
        public float Width;
        /// <summary>
        /// Underground (<see cref="IsUnderground"/>): piped or tunnelled under whatever crosses it, so a road over it is not a bridge,
        /// and it is not drawn as open water nor waded (Water.Build).
        /// </summary>
        public bool Culvert;
        public List<Utm33> Points = new List<Utm33>();

        /// <summary>
        /// A waterway out of sight: <c>tunnel=*</c> other than <c>no</c> (culvert, yes, flooded, covered, pipe …) or
        /// <c>location=underground</c>. <c>layer&lt;0</c> alone is not enough: 720 Norwegian waterways carry it without a tunnel tag,
        /// a third of them rivers over 200 m long that only pass under a bridge (OSM extract 2026-12-11); a road over such a
        /// stream still wins through Water.CutUnderRoads.
        /// </summary>
        public static bool IsUnderground(string tunnel, string location)
            => (!string.IsNullOrEmpty(tunnel) && tunnel != "no") || location == "underground";
    }

    /// <summary>A <c>power=line|minor_line</c> way (not in the JS game; added for the Unity scenery).</summary>
    public sealed class PowerLine
    {
        public long Id;
        public string Kind;
        public List<Utm33> Points = new List<Utm33>();
    }

    /// <summary>A mapped <c>barrier=fence</c> way (bundle layer osmp only, bake_osm.py since 2026-12-12; the Overpass query does not ask for it).</summary>
    public sealed class Fence
    {
        public long Id;
        public List<Utm33> Points = new List<Utm33>();
    }

    /// <summary>
    /// An outdoor sports area (bundle layer osms, bake_osm.py bake_sports, 2026-12-17; World/Sports): <c>leisure=pitch | track | stadium |
    /// ice_rink</c> or an ice area tagged only <c>sport=*</c>, its outer ring and holes (a track's infield); a closed athletics / running
    /// <c>leisure=track</c> line has <see cref="Line"/> set and its points in <see cref="Outer"/>.
    /// </summary>
    public sealed class SportArea
    {
        public long Id;
        /// <summary>The leisure value ("pitch", "track", "stadium", "ice_rink"), or null for an ice area tagged only with its sport.</summary>
        public string Leisure, Sport, Surface, Name;
        public bool Lit, Line;
        /// <summary>An OSM relation (its id is not a way's).</summary>
        public bool Relation;
        /// <summary>The <c>width</c> tag (m; 0 unknown) and <c>lanes</c> (0 unknown) of a track.</summary>
        public float Width;
        public int Lanes;
        public List<Utm33> Outer = new List<Utm33>();
        public List<List<Utm33>> Holes = new List<List<Utm33>>();
    }

    /// <summary>A mapped floodlight mast (layer osms: <c>man_made=mast | tower</c> with <c>tower:type=lighting</c>, or <c>light_source=floodlight</c>).</summary>
    public struct Floodlight
    {
        public long Id;
        public Utm33 Pos;
        /// <summary>The <c>height</c> tag (m); 0 unknown.</summary>
        public float Height;
    }

    public sealed class Features
    {
        public List<Building> Buildings = new List<Building>();
        public List<Area> Areas = new List<Area>();
        public List<Waterway> Waterways = new List<Waterway>();
        public List<PowerLine> PowerLines = new List<PowerLine>();
        public List<Fence> Fences = new List<Fence>();
        /// <summary>The OSM sights of the bundle's <c>poi</c> group (bake_poi.py, 2026-12-14; Geo/Osm/Sights.cs); empty without it.</summary>
        public List<Sight> Sights = new List<Sight>();
        /// <summary>Outdoor sports areas and floodlight masts (bundle layer osms, 2026-12-17; World/Sports); empty without it.</summary>
        public List<SportArea> Sports = new List<SportArea>();
        public List<Floodlight> Floodlights = new List<Floodlight>();
        /// <summary>Petrol stations, EV chargers and shops of the bundle's <c>shop</c> group (bake_shops.py, 2026-12-21; World/Shops); empty without it.</summary>
        public List<ShopPlace> Shops = new List<ShopPlace>();
    }

    public interface IFeatureSource
    {
        Task<Features> FetchFeatures(Bounds25833 bounds, CancellationToken ct);
    }
}
