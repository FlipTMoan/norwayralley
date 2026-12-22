using System.Collections.Generic;

namespace Rally.World
{
    /// <summary>
    /// What a block's walls show of its use (tasks/plan_20261219_buildings.md R1), drawn by Rally/House (+ 1048576 × use on the
    /// wall code): a glazed shopfront with a fascia on the ground floor, an office's ribbon windows, stacked balconies on post-war
    /// flats. Homes, barns, cabins and churches stay <see cref="Plain"/>.
    /// </summary>
    public enum FacadeUse : byte { Plain = 0, ShopFront = 1, Office = 2, Balconies = 3 }

    public static class Facade
    {
        /// <summary>Off (editor before/after renders): every wall plain, as before.</summary>
        public static bool Rule = true;
        /// <summary>The lowest eaves a shopfront goes on: one storey of shop and its fascia.</summary>
        public const float ShopEavesM = 3.5f;
        /// <summary>The share of post-war blocks of flats with balconies.</summary>
        public const float BalconyShare = 0.75f;
        /// <summary>Rally/House's spacing of an office's ribbon window bays (m).</summary>
        public const float OfficeBayM = 1.5f;

        /// <summary>The building holds a mapped shop with a name (its <c>rally:shops</c> tag).</summary>
        public static bool MappedShop(Dictionary<string, string> tags) => tags != null && tags.TryGetValue(Rally.Geo.ShopParse.ShopTag, out var v) && !string.IsNullOrEmpty(v);

        static readonly HashSet<string> ShopBuildings = new HashSet<string> { "retail", "commercial", "supermarket", "kiosk" };

        /// <summary>
        /// The facade for a house of <paramref name="kind"/> and <paramref name="era"/>: the register's type (<see cref="BuildingType"/>)
        /// first, then OSM's <c>building</c> and <c>shop</c> tags; balconies on a seeded share of post-war flats.
        /// </summary>
        public static FacadeUse For(HouseKind kind, HouseEra era, Dictionary<string, string> tags, float eavesM, long osmId)
        {
            // A shop mapped in OSM (Geo ShopParse.TagBuildings, plan_20261221_shops_fuel) is a shopfront first, over the register's type:
            // a shop in a house, a terrace or a farmhouse too, when its ground storey is tall enough for one.
            if (Rule && MappedShop(tags) && eavesM >= ShopEavesM && kind != HouseKind.Barn && kind != HouseKind.Cabin && kind != HouseKind.Shed && kind != HouseKind.Church)
                return FacadeUse.ShopFront;
            if (!Rule || (kind != HouseKind.SmallApartments && kind != HouseKind.LargeApartments && kind != HouseKind.Commercial)) return FacadeUse.Plain;
            var t = BuildingType.Of(tags);
            string b = tags != null && tags.TryGetValue("building", out var bv) ? bv.ToLowerInvariant() : "yes";
            bool shop = t.Known ? t.ShopFront : ShopBuildings.Contains(b) || (tags != null && tags.ContainsKey("shop"));
            if (shop && eavesM >= ShopEavesM) return FacadeUse.ShopFront;
            bool office = t.Known ? t.Code / 10 == 31 : b == "office";
            if (office && era >= HouseEra.From1950) return FacadeUse.Office;
            if (kind != HouseKind.Commercial && era >= HouseEra.From1950 && HouseStyles.Unit(osmId, 0xBA1C0UL) < BalconyShare) return FacadeUse.Balconies;
            return FacadeUse.Plain;
        }
    }
}
