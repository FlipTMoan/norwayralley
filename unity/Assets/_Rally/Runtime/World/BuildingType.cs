using System.Collections.Generic;
using System.Globalization;

namespace Rally.World
{
    /// <summary>
    /// A building's official type from Kartverket's Matrikkelen – Bygningspunkt (CC BY 4.0; bake/bake_building_types.py, layer
    /// <c>osmt</c> of the osm cells, tasks/plan_20261219_buildings.md D3), joined to OSM by <c>ref:bygningsnr</c>.
    /// <see cref="Rally.Geo.BundleSource"/> puts it on the building's tags as <see cref="Tag"/> = "t g u f": the 3-digit bygningstype,
    /// the næringsgruppe letter ("-" none), the units bucket (0: 0–1, 1: 2, 2: 3–5, 3: 6–10, 4: 11–30, 5: 31–100, 6: over 100) and the
    /// flags (1 SEFRAK, built before ~1900; 2 listed). Without the tag nothing changes.
    /// </summary>
    public readonly struct BuildingType
    {
        public const string Tag = Rally.Geo.BundleSource.TypeTag;
        public const byte Sefrak = 1, Listed = 2;

        public readonly int Code;
        public readonly char Group;
        public readonly byte Units, Flags;

        public BuildingType(int code, char group, byte units, byte flags) { Code = code; Group = group; Units = units; Flags = flags; }

        public bool Known => Code >= 100 && Code <= 999;
        /// <summary>SEFRAK-registered or listed: an old building (the era prior gives way to Pre1950).</summary>
        public bool Old => (Flags & (Sefrak | Listed)) != 0;

        /// <summary>The tag's type; default (unknown) when absent or malformed.</summary>
        public static BuildingType Of(Dictionary<string, string> tags)
        {
            if (tags == null || !tags.TryGetValue(Tag, out var s) || s == null) return default;
            var p = s.Split(' ');
            if (p.Length != 4 || p[1].Length != 1) return default;
            if (!int.TryParse(p[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int t) || t < 100 || t > 999) return default;
            if (!byte.TryParse(p[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out byte u) || u > 6) return default;
            if (!byte.TryParse(p[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out byte f) || f > 3) return default;
            return new BuildingType(t, p[1][0] == '-' ? '\0' : p[1][0], u, f);
        }

        /// <summary>
        /// The house kind for the code (NS 3457 bygningstype as the register uses it), or null when the code says nothing the
        /// OSM rules do not (then <see cref="HouseStyles.KindFor"/> goes on as before).
        /// </summary>
        public HouseKind? Kind
        {
            get
            {
                if (!Known) return null;
                switch (Code)
                {
                    case 113: case 123: case 124: case 163: return HouseKind.Farmhouse;           // våningshus
                    case 121: case 131: case 133: case 135: case 136: return HouseKind.Terraced; // side by side: tomannsbolig, rekkehus, kjedehus
                    case 141: case 142: case 144: case 145: return HouseKind.SmallApartments;     // blocks of flats, 2–4 floors
                    case 143: case 146: return HouseKind.LargeApartments;                         // 5 floors and more
                    case 183: case 245: return HouseKind.Shed;                                    // naust, boathouses and fishing sheds
                    case 671: return HouseKind.Church;
                }
                switch (Code / 10)
                {
                    case 11: case 12: case 19: return HouseKind.Detached;                         // eneboliger, other tomannsboliger, other homes
                    case 15: return Units >= 4 ? HouseKind.LargeApartments : HouseKind.SmallApartments;   // bo- og servicesenter, student homes
                    case 16: case 17: return HouseKind.Cabin;                                     // fritidsboliger, seterhus, koier
                    case 18: return HouseKind.Shed;                                               // garages, outbuildings
                    case 24: return HouseKind.Barn;                                               // farm buildings
                }
                return Code >= 200 ? HouseKind.Commercial : (HouseKind?)null;                     // industry, offices, shops, schools …
            }
        }

        /// <summary>The storeys (in half storeys, as <see cref="HouseStyle.Storeys2"/>) the code's floor band allows: 141/144 two floors,
        /// 142/145 three to four, 143/146 five or more; false for any other code.</summary>
        public bool StoreyBand(out byte min2, out byte max2)
        {
            switch (Code)
            {
                case 141: case 144: min2 = 4; max2 = 4; return true;
                case 142: case 145: min2 = 6; max2 = 8; return true;
                case 143: case 146: min2 = 10; max2 = 16; return true;
            }
            min2 = max2 = 0; return false;
        }

        /// <summary>A shop or café at street level: a shop or shopping centre (32x), or a block, office or hotel whose business group is
        /// retail (G) or hotels and food (I).</summary>
        public bool ShopFront => Known && (Code / 10 == 32 || ((Group == 'G' || Group == 'I') && (Code / 10 == 14 || Code / 10 == 15 || Code / 100 == 3 || Code / 100 == 5)));
    }
}
