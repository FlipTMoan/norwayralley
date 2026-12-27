using Unity.Mathematics;

namespace Rally.Traffic
{
    /// <summary>The back of a body: how the roof comes down to the tail (plan_20261212_traffic §1.4).</summary>
    public enum TailKind : byte { Hatch, Notch, Fastback, Estate, Box, Bed }

    /// <summary>
    /// One row of the traffic roster (plan_20261212_traffic §1.2): a generic body type, no brand. Metres, +Y up, +Z to the nose, origin on the
    /// ground under the middle of the body. The silhouette carries the identity: wheelbase, overhangs, bonnet, roofline, tail and lamp signature.
    /// </summary>
    public sealed class VehicleType
    {
        public string Id, Name;
        public float Length, Width, Height, Wheelbase, FrontOverhang;
        public float WheelRadius, Clearance;
        /// <summary>Bonnet height at the windscreen base, and the bonnet's length from the nose to the windscreen base.</summary>
        public float BonnetHeight, BonnetLength;
        /// <summary>How far the bonnet falls from the windscreen base to the nose, and how square the plan's corners are (superellipse exponent: 2.4 round … 6 boxy).</summary>
        public float NoseDrop = 0.2f, Square = 2.8f;
        /// <summary>Windscreen run (horizontal, base to roof) and the roof's length.</summary>
        public float ScreenRun, RoofLength;
        public TailKind Tail;
        /// <summary>A full-width light bar front and back (the EV crossovers and fastbacks), else separate lamps.</summary>
        public bool LightBar;
        /// <summary>A closed front (EV) instead of a grille opening.</summary>
        public bool ClosedFront;
        /// <summary>Share within its group (cars, vans), and the share with EL (E-series) plates.</summary>
        public float Share, ElShare;
        public float Mass, AccelMax, DecelComfort;
        /// <summary>Share of white bodies (vans), 0: the car colour table.</summary>
        public float WhiteShare;

        public float RearOverhang => Length - Wheelbase - FrontOverhang;
        public float FrontAxleZ => Length * 0.5f - FrontOverhang;
        public float RearAxleZ => FrontAxleZ - Wheelbase;
    }

    /// <summary>
    /// The traffic roster (plan_20261212_traffic §1.2, P0/P1: passenger cars C1–C8 and vans V1–V2; buses and trucks come with P3). Dimensions
    /// from the plan's table; shares are the plan's estimates from SSB bilreg 2025 and the 2024–2025 new-car registrations (OFV).
    /// </summary>
    public static class VehicleSheet
    {
        public static readonly VehicleType[] Cars =
        {
            new VehicleType { Id = "C1", Name = "EV crossover", Length = 4.75f, Width = 1.92f, Height = 1.62f, Wheelbase = 2.89f, FrontOverhang = 0.95f, WheelRadius = 0.36f, Clearance = 0.17f,
                BonnetHeight = 1.00f, BonnetLength = 1.22f, NoseDrop = 0.19f, Square = 2.7f, ScreenRun = 0.90f, RoofLength = 1.78f, Tail = TailKind.Hatch, LightBar = true, ClosedFront = true, Share = 0.28f, ElShare = 1f, Mass = 2000, AccelMax = 2.0f, DecelComfort = 2.0f },
            new VehicleType { Id = "C2", Name = "EV fastback saloon", Length = 4.72f, Width = 1.85f, Height = 1.44f, Wheelbase = 2.88f, FrontOverhang = 0.88f, WheelRadius = 0.34f, Clearance = 0.14f,
                BonnetHeight = 0.88f, BonnetLength = 1.20f, NoseDrop = 0.18f, Square = 2.6f, ScreenRun = 1.00f, RoofLength = 1.10f, Tail = TailKind.Fastback, LightBar = true, ClosedFront = true, Share = 0.07f, ElShare = 1f, Mass = 1850, AccelMax = 2.0f, DecelComfort = 2.0f },
            new VehicleType { Id = "C3", Name = "Compact hatch", Length = 4.28f, Width = 1.79f, Height = 1.48f, Wheelbase = 2.65f, FrontOverhang = 0.88f, WheelRadius = 0.32f, Clearance = 0.14f,
                BonnetHeight = 0.92f, BonnetLength = 1.14f, NoseDrop = 0.15f, Square = 2.7f, ScreenRun = 0.78f, RoofLength = 1.73f, Tail = TailKind.Hatch, Share = 0.22f, ElShare = 0.45f, Mass = 1350, AccelMax = 1.5f, DecelComfort = 2.0f },
            new VehicleType { Id = "C4", Name = "Estate", Length = 4.80f, Width = 1.85f, Height = 1.48f, Wheelbase = 2.82f, FrontOverhang = 0.92f, WheelRadius = 0.33f, Clearance = 0.15f,
                BonnetHeight = 0.90f, BonnetLength = 1.25f, NoseDrop = 0.14f, Square = 2.8f, ScreenRun = 0.80f, RoofLength = 2.30f, Tail = TailKind.Estate, Share = 0.20f, ElShare = 0.10f, Mass = 1650, AccelMax = 1.5f, DecelComfort = 2.0f },
            new VehicleType { Id = "C5", Name = "Mid SUV", Length = 4.65f, Width = 1.88f, Height = 1.68f, Wheelbase = 2.70f, FrontOverhang = 0.93f, WheelRadius = 0.36f, Clearance = 0.19f,
                BonnetHeight = 1.05f, BonnetLength = 1.22f, NoseDrop = 0.12f, Square = 3.0f, ScreenRun = 0.75f, RoofLength = 1.98f, Tail = TailKind.Hatch, Share = 0.13f, ElShare = 0.20f, Mass = 1750, AccelMax = 1.5f, DecelComfort = 2.0f },
            new VehicleType { Id = "C6", Name = "Large 7-seat SUV", Length = 4.95f, Width = 1.95f, Height = 1.78f, Wheelbase = 2.98f, FrontOverhang = 0.95f, WheelRadius = 0.38f, Clearance = 0.21f,
                BonnetHeight = 1.12f, BonnetLength = 1.28f, NoseDrop = 0.12f, Square = 3.2f, ScreenRun = 0.72f, RoofLength = 2.50f, Tail = TailKind.Estate, Share = 0.04f, ElShare = 0.10f, Mass = 2200, AccelMax = 1.5f, DecelComfort = 2.0f },
            new VehicleType { Id = "C7", Name = "Double-cab pickup", Length = 5.30f, Width = 1.86f, Height = 1.80f, Wheelbase = 3.10f, FrontOverhang = 0.92f, WheelRadius = 0.38f, Clearance = 0.24f,
                BonnetHeight = 1.15f, BonnetLength = 1.35f, NoseDrop = 0.10f, Square = 3.6f, ScreenRun = 0.66f, RoofLength = 1.44f, Tail = TailKind.Bed, Share = 0.03f, ElShare = 0f, Mass = 2100, AccelMax = 1.3f, DecelComfort = 2.0f },
            new VehicleType { Id = "C8", Name = "Older boxy saloon", Length = 4.70f, Width = 1.75f, Height = 1.45f, Wheelbase = 2.75f, FrontOverhang = 0.90f, WheelRadius = 0.31f, Clearance = 0.15f,
                BonnetHeight = 0.86f, BonnetLength = 1.32f, NoseDrop = 0.08f, Square = 5.5f, ScreenRun = 0.60f, RoofLength = 1.33f, Tail = TailKind.Notch, Share = 0.03f, ElShare = 0f, Mass = 1400, AccelMax = 1.3f, DecelComfort = 2.0f },
        };

        public static readonly VehicleType[] Vans =
        {
            new VehicleType { Id = "V1", Name = "Small van", Length = 4.50f, Width = 1.82f, Height = 1.85f, Wheelbase = 2.75f, FrontOverhang = 0.85f, WheelRadius = 0.33f, Clearance = 0.17f,
                BonnetHeight = 1.05f, BonnetLength = 1.00f, NoseDrop = 0.19f, Square = 3.0f, ScreenRun = 0.75f, RoofLength = 2.60f, Tail = TailKind.Box, Share = 0.40f, ElShare = 0.15f, WhiteShare = 0.70f, Mass = 1700, AccelMax = 1.4f, DecelComfort = 2.0f },
            new VehicleType { Id = "V2", Name = "Large van, high roof", Length = 5.95f, Width = 2.02f, Height = 2.60f, Wheelbase = 3.66f, FrontOverhang = 1.00f, WheelRadius = 0.35f, Clearance = 0.19f,
                BonnetHeight = 1.20f, BonnetLength = 1.05f, NoseDrop = 0.18f, Square = 3.4f, ScreenRun = 0.70f, RoofLength = 4.05f, Tail = TailKind.Box, Share = 0.60f, ElShare = 0.10f, WhiteShare = 0.75f, Mass = 2600, AccelMax = 1.2f, DecelComfort = 2.0f },
        };

        /// <summary>Every type built in this phase, cars first (one array: the sim indexes it every frame).</summary>
        public static readonly VehicleType[] All = Concat(Cars, Vans);

        static VehicleType[] Concat(VehicleType[] a, VehicleType[] b)
        {
            var all = new VehicleType[a.Length + b.Length];
            a.CopyTo(all, 0); b.CopyTo(all, a.Length);
            return all;
        }

        /// <summary>
        /// The ten most common car colours in Norway (owner 2026-12-26). An ESTIMATE: no complete table exists. OFV's figures for new cars give black, grey and silver
        /// 65 % together and those with white, blue and red nearly 90 %, white growing; Sweden's car park is two thirds white, black or a grey tone. Linear light, as car paint
        /// reflects it (2026-12-22: the greys and blues were far too pale for real paint). <c>vary</c>: how far a car's tone lies from its paint's, in stops either way.
        /// </summary>
        public static readonly (float share, float r, float g, float b, float vary)[] Colours =
        {
            (0.21f, 0.012f, 0.012f, 0.014f, 0.55f),   // black
            (0.19f, 0.74f, 0.74f, 0.72f, 0.10f),      // white
            (0.13f, 0.045f, 0.048f, 0.053f, 0.35f),   // dark grey
            (0.13f, 0.40f, 0.41f, 0.42f, 0.18f),      // silver
            (0.11f, 0.018f, 0.045f, 0.135f, 0.45f),   // blue, mostly dark
            (0.09f, 0.13f, 0.138f, 0.142f, 0.30f),    // grey
            (0.06f, 0.30f, 0.013f, 0.012f, 0.30f),    // red
            (0.03f, 0.075f, 0.045f, 0.028f, 0.35f),   // brown, bronze
            (0.03f, 0.018f, 0.06f, 0.036f, 0.40f),    // green
            (0.02f, 0.38f, 0.28f, 0.14f, 0.25f),      // beige, gold
        };

        /// <summary>Which of <see cref="Colours"/> a 0..1 draw is.</summary>
        public static int ColourOf(float u)
        {
            int i = 0;
            while (i < Colours.Length - 1 && u >= Colours[i].share) u -= Colours[i++].share;
            return i;
        }

        /// <summary>The paint of the car with this seed: one of <see cref="Colours"/> (a van mostly white, <see cref="VehicleType.WhiteShare"/>) in a tone of its own. Always the
        /// same for the same car; neighbouring seeds share nothing (<see cref="Draw"/>).</summary>
        public static float4 Paint(VehicleType type, ulong seed)
        {
            if (type.WhiteShare > 0 && Draw(seed, 1) < type.WhiteShare) return new float4(0.93f, 0.93f, 0.92f, 1);
            var c = Colours[ColourOf(Draw(seed, 2))];
            float tone = math.exp2(c.vary * (2f * Draw(seed, 3) - 1f)), warm = 0.06f * (Draw(seed, 4) - 0.5f);
            return new float4(math.min(new float3(c.r * (1f + warm), c.g, c.b * (1f - warm)) * tone, 0.86f), 1);
        }

        /// <summary>A 0..1 draw from a seed and a salt, well mixed: seeds that differ by one give unrelated draws (RallyRandom's first number after such seeds does not).</summary>
        public static float Draw(ulong seed, uint salt)
        {
            ulong z = seed + (salt + 1UL) * 0x9E3779B97F4A7C15UL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL; z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL; z ^= z >> 31;
            return (z >> 40) * (1f / 16777216f);
        }

        /// <summary>The roster row for a 0..1 draw by share within <paramref name="group"/>.</summary>
        public static VehicleType Pick(VehicleType[] group, float u)
        {
            float sum = 0;
            foreach (var t in group) sum += t.Share;
            float x = u * sum;
            foreach (var t in group) { if (x < t.Share) return t; x -= t.Share; }
            return group[group.Length - 1];
        }

        /// <summary>
        /// A generic plate, never a real registration (plan §1.4): the real pattern (an E-series pair on an EV, else a district-like pair) with five
        /// digits that start with 0. Car numbers run 10000–99999, so a leading 0 is never a real car's plate.
        /// </summary>
        public static string Plate(bool el, uint seed)
        {
            string[] e = { "EL", "EK", "EV", "EB", "EC", "EE", "EF", "EH", "EJ", "EP" };
            string[] d = { "AB", "BT", "CF", "DN", "KH", "LJ", "NF", "PC", "RF", "SU", "TV", "UB", "VH", "ZT" };
            string pair = el ? e[seed % (uint)e.Length] : d[seed % (uint)d.Length];
            return $"{pair} 0{(seed / 16u) % 10000u:0000}";
        }
    }
}
