namespace Rally.Core
{
    /// <summary>
    /// The class of a protected area (Miljødirektoratet's Naturvernområder, baked by bake/bake_wildlife.py into the wildlife
    /// bundle's <c>protected</c> layer; tasks/plan_20261221_reserve_wildlife.md). Where areas overlap the bake keeps the first
    /// class of: seabird reserve, wetland / bird sanctuary, national park, forest reserve, other nature reserve, landscape area.
    /// </summary>
    public enum ReserveKind : byte { None, Landscape, Reserve, Forest, NationalPark, Wetland, Seabird }

    /// <summary>What a bird or animal lives on, for the reserve factors: people's birds are not more common in a reserve.</summary>
    public enum WildGuild : byte { Town, Water, Forest, Open, Raptor, Mammal }

    /// <summary>
    /// How much richer a protected area is (owner 2026-12-21: "In nature reserves etc there should be more birds and wildlife"):
    /// a factor on the planned rate per guild and class. Bird sanctuaries and wetlands are full of water birds, forest
    /// reserves of forest birds, national parks of everything wild. Pure, so a friends room plans the same.
    /// </summary>
    public static class NatureReserve
    {
        /// <summary>The bake's tag letter as a class (S W N F R L; anything else none).</summary>
        public static ReserveKind FromTag(byte tag) => tag switch
        {
            (byte)'S' => ReserveKind.Seabird, (byte)'W' => ReserveKind.Wetland, (byte)'N' => ReserveKind.NationalPark,
            (byte)'F' => ReserveKind.Forest, (byte)'R' => ReserveKind.Reserve, (byte)'L' => ReserveKind.Landscape, _ => ReserveKind.None,
        };

        /// <summary>The rate factor for a guild in a class (1 outside reserves and for the town birds).</summary>
        public static float Factor(ReserveKind r, WildGuild g)
        {
            if (r == ReserveKind.None || g == WildGuild.Town) return 1f;
            return r switch
            {
                ReserveKind.Seabird => g switch { WildGuild.Water => 5f, WildGuild.Raptor => 3f, WildGuild.Open => 1.5f, WildGuild.Forest => 1.2f, _ => 1f },
                ReserveKind.Wetland => g switch { WildGuild.Water => 5f, WildGuild.Open => 2.5f, WildGuild.Raptor => 2f, WildGuild.Forest => 1.5f, _ => 1.3f },
                ReserveKind.NationalPark => g switch { WildGuild.Open => 2.5f, WildGuild.Raptor => 2.5f, _ => 2f },
                ReserveKind.Forest => g switch { WildGuild.Forest => 3f, _ => 1.5f },
                ReserveKind.Reserve => g switch { WildGuild.Raptor or WildGuild.Mammal => 1.5f, _ => 2f },
                _ => g == WildGuild.Mammal ? 1.3f : 1.5f,   // landscape protection area
            };
        }

        public static string Name(ReserveKind r) => r switch
        {
            ReserveKind.Seabird => "seabird reserve", ReserveKind.Wetland => "wetland / bird sanctuary", ReserveKind.NationalPark => "national park",
            ReserveKind.Forest => "forest reserve", ReserveKind.Reserve => "nature reserve", ReserveKind.Landscape => "landscape protection area", _ => "none",
        };
    }
}
