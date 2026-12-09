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
        /// <summary><c>tunnel=culvert</c>: piped under whatever crosses it, so a road over it is not a bridge.</summary>
        public bool Culvert;
        public List<Utm33> Points = new List<Utm33>();
    }

    /// <summary>A <c>power=line|minor_line</c> way (not in the JS game; added for the Unity scenery).</summary>
    public sealed class PowerLine
    {
        public long Id;
        public string Kind;
        public List<Utm33> Points = new List<Utm33>();
    }

    public sealed class Features
    {
        public List<Building> Buildings = new List<Building>();
        public List<Area> Areas = new List<Area>();
        public List<Waterway> Waterways = new List<Waterway>();
        public List<PowerLine> PowerLines = new List<PowerLine>();
    }

    public interface IFeatureSource
    {
        Task<Features> FetchFeatures(Bounds25833 bounds, CancellationToken ct);
    }
}
