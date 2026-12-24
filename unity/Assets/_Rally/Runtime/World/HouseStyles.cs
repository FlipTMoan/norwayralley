using System.Collections.Generic;
using Rally.Core;

namespace Rally.World
{
    public enum HouseKind : byte { Detached, Terraced, SmallApartments, LargeApartments, Farmhouse, Barn, Cabin, Shed, Commercial, Church }
    public enum HouseEra : byte { Pre1950, From1950, From1980, From2000 }
    public enum HouseRegion : byte { Ostlandet, Sorlandet, Vestlandet, Trondelag, NordNorge }
    public enum Cladding : byte { Horizontal, Vertical, Render, Brick, Log, Panel, Concrete }
    public enum RoofShape : byte { Gable, Hipped, Skillion, Flat, Gambrel }
    public enum WindowStyle : byte { TwoPane, LargePane, Divided }

    /// <summary>
    /// One house's look as small integers (plan_20261202_norwegian_houses §2.4): palette indices into <see cref="HouseStyles"/>,
    /// enums and quantized sizes. No RGB is stored, so the record is tiny and compresses well (<see cref="HouseStyleCodec"/>).
    /// EavesCm / RidgeCm / RidgeDir are 0 until the surface model (phase 4) measures them.
    /// </summary>
    public struct HouseStyle
    {
        public HouseKind Kind; public HouseEra Era; public HouseRegion Region;
        public byte Wall, Trim, Roof, Frame;   // indices into Walls, Trims, Roofs, Frames
        public sbyte Jitter;                    // wall lightness, percent
        public Cladding Cladding; public RoofShape Shape; public WindowStyle Window;
        public byte PitchDeg, Storeys2, WindowsPerStorey, BoardCm, Flags;
        public ushort EavesCm, RidgeCm; public byte RidgeDir;
        public const byte Chimney = 1, Dormer = 2, Balcony = 4;
        public bool Has(byte flag) => (Flags & flag) != 0;
        public float Storeys => Storeys2 * 0.5f;
    }

    /// <summary>
    /// The distributions of present-day Norwegian buildings (plan_20261202_norwegian_houses §3: a photo survey of 620 ordinary
    /// buildings blended with NIBIO, SSB and PBL facts) and the pick: <see cref="For"/> draws every attribute from the weighted
    /// tables, seeded by the OSM id, so the same house looks the same on every visit and in every tile order.
    /// </summary>
    public static class HouseStyles
    {
        /// <summary>Bump whenever a table or the pick changes: cached style records from an older generator are ignored.</summary>
        public const uint Generator = 3;   // 2: flat roofs only on modern blocks, offices and shops (2026-12-03); 3: Matrikkelen types (BuildingType, 2026-12-19)

        // Wall families (sRGB, the survey's medians brought to rendered-material values).
        public const int White = 0, Cream = 1, Ochre = 2, Red = 3, LightGrey = 4, MidGrey = 5, Blue = 6, Brown = 7, Green = 8, Beige = 9, Wood = 10, Black = 11, BrickRed = 12, WarmBrown = 13;   // 13: stained timber in the mountains (Rural only)
        public static readonly uint[] Walls = { 0xf0efea, 0xf2ead4, 0xdcb05e, 0x9a443c, 0xc1beba, 0x75767f, 0x657fa2, 0x5e5245, 0x9fab84, 0xdccab3, 0xa08a6e, 0x2a2a2e, 0x996758, 0x74492c };
        public const int TrimWhite = 0, TrimDark = 1, TrimSame = 2, TrimBlack = 3, TrimWood = 4;
        public static readonly uint[] Trims = { 0xf2f2f0, 0x4a4b4e, 0, 0x222224, 0xa08a6e };
        public const int DarkTile = 0, RedTile = 1, Slate = 2, BrownGlazed = 3, MetalGrey = 4, Membrane = 5, Eternit = 6, Turf = 7;
        public static readonly uint[] Roofs = { 0x4a4b50, 0x8a5446, 0x6f6e66, 0x4e3a32, 0x8e9d9e, 0x333335, 0x8a8a84, 0x4d5a3a };
        public static readonly uint[] Frames = { 0xf2f2f0, 0x2e2f31 };

        // §3.1 homes' walls by era, in Walls order.
        static readonly byte[][] HomeWallByEra =
        {
            new byte[] { 48, 5, 13, 12, 7, 3, 5, 1, 2, 2, 1, 1, 0 },
            new byte[] { 43, 4, 12, 7, 8, 6, 5, 7, 3, 2, 0, 1, 0 },
            new byte[] { 45, 10, 5, 8, 10, 6, 2, 4, 1, 6, 3, 0, 0 },
            new byte[] { 20, 3, 0, 0, 27, 23, 7, 0, 0, 0, 17, 3, 0 },
        };
        // Region multipliers on the homes' walls (×10): Sørlandet is the white coast, Østlandet greyer and browner inland.
        static readonly byte[][] WallRegionX10 =
        {
            new byte[] { 10, 10, 10, 10, 15, 10, 10, 15, 10, 10, 10, 10, 10 },
            new byte[] { 40, 10, 5, 5, 5, 5, 5, 5, 5, 5, 10, 5, 10 },
            new byte[] { 10, 10, 12, 13, 10, 10, 10, 10, 10, 10, 10, 10, 10 },
            new byte[] { 10, 10, 12, 15, 5, 10, 10, 10, 10, 10, 10, 10, 10 },
            new byte[] { 10, 10, 13, 10, 10, 13, 10, 10, 10, 10, 10, 10, 10 },
        };
        static readonly byte[] BarnWall = { 10, 0, 0, 77, 8, 0, 0, 5, 0, 0, 0, 0, 0 };
        static readonly byte[] CabinWall = { 0, 0, 0, 20, 0, 0, 0, 40, 10, 0, 20, 10, 0 };
        static readonly byte[] LargeAptWall = { 27, 0, 0, 0, 23, 10, 0, 0, 0, 30, 0, 0, 10 };
        static readonly byte[] CommercialWall = { 35, 0, 0, 0, 30, 20, 0, 0, 0, 15, 0, 0, 0 };
        static readonly byte[] ShedWall = { 25, 0, 0, 40, 15, 10, 0, 10, 0, 0, 0, 0, 0 };
        static readonly byte[] ChurchWall = { 85, 0, 0, 15, 0, 0, 0, 0, 0, 0, 0, 0, 0 };

        /// <summary>The wall-family weights for a kind, era and region (§3.1), in <see cref="Walls"/> order.</summary>
        public static int[] WallWeights(HouseKind kind, HouseEra era, HouseRegion region)
        {
            byte[] t = kind switch
            {
                HouseKind.Barn => BarnWall, HouseKind.Cabin => CabinWall, HouseKind.LargeApartments => LargeAptWall,
                HouseKind.Commercial => CommercialWall, HouseKind.Shed => ShedWall, HouseKind.Church => ChurchWall,
                HouseKind.SmallApartments => HomeWallByEra[(int)HouseEra.From1950],
                _ => HomeWallByEra[(int)era],
            };
            var w = new int[t.Length];
            bool home = kind == HouseKind.Detached || kind == HouseKind.Terraced || kind == HouseKind.Farmhouse || kind == HouseKind.SmallApartments;
            for (int i = 0; i < w.Length; i++) w[i] = t[i] * (home ? WallRegionX10[(int)region][i] : 10);
            if (kind == HouseKind.Farmhouse)
            {
                // NIBIO 3Q: about 60 % of farmhouses are white.
                int rest = 0; for (int i = 0; i < w.Length; i++) if (i != White) rest += w[i];
                w[White] = rest * 6 / 4;
            }
            return w;
        }

        /// <summary>§3.0 present-day stock by era: houses and blocks.</summary>
        public static readonly byte[] HouseEraWeights = { 17, 38, 27, 18 }, BlockEraWeights = { 15, 45, 15, 25 };

        /// <summary>§3.4 detached houses' pitch band by era: ≤25°, 26–35°, 36–45°, >45°.</summary>
        static readonly byte[][] DetachedPitchByEra = { new byte[] { 0, 18, 81, 1 }, new byte[] { 18, 62, 20, 0 }, new byte[] { 8, 46, 46, 0 }, new byte[] { 30, 41, 29, 0 } };

        /// <summary>Kind from OSM tags, the old family and the size (§3.0).</summary>
        public static HouseKind KindFor(Dictionary<string, string> tags, string family, float areaM2, float levels)
        {
            // The register's type (BuildingType, layer osmt) wins where it says something; a stave church or landmark is chosen before.
            if (family != "church" && BuildingType.Of(tags).Kind is HouseKind official) return official;
            string b = tags != null && tags.TryGetValue("building", out var bv) ? bv.ToLowerInvariant() : "yes";
            switch (family)
            {
                case "church": return HouseKind.Church;
                case "barn": return HouseKind.Barn;
                case "shed": case "boathouse": return HouseKind.Shed;
                case "cabin": return HouseKind.Cabin;
                case "big": return HouseKind.Commercial;
                case "block":
                    if (b == "apartments" || b == "residential" || b == "house" || b == "detached" || b == "dormitory")
                        return levels > 4 || (levels <= 0 && areaM2 > 900) ? HouseKind.LargeApartments : HouseKind.SmallApartments;
                    return HouseKind.Commercial;
            }
            if (b == "terrace" || b == "semidetached_house") return HouseKind.Terraced;
            if (b == "farm") return HouseKind.Farmhouse;
            return HouseKind.Detached;
        }

        /// <summary>The region from position: simple lat/lon boxes, no lookup data.</summary>
        public static HouseRegion RegionAt(LatLon p)
        {
            if (p.Lat >= 64.95) return HouseRegion.NordNorge;
            if (p.Lat >= 62.45 && p.Lon >= 9.2) return HouseRegion.Trondelag;
            if (p.Lat < 59.2 && p.Lon >= 6.4 && p.Lon < 9.6) return HouseRegion.Sorlandet;
            if (p.Lon < 7.3 || (p.Lat >= 61.9 && p.Lat < 63.6 && p.Lon < 9.2)) return HouseRegion.Vestlandet;
            return HouseRegion.Ostlandet;
        }

        /// <summary>
        /// The house's style: a pure function of its OSM id, tags, kind, region and long-side length. OSM `start_date` beats the
        /// era prior and `building:levels` the storeys pick.
        /// </summary>
        public static HouseStyle For(long osmId, Dictionary<string, string> tags, HouseKind kind, HouseRegion region, float lengthM, float areaM2)
        {
            var r = new RallyRandom((ulong)osmId * 0x9E3779B97F4A7C15UL ^ 0x5851F42D4C957F2DUL);
            var s = new HouseStyle { Kind = kind, Region = region };
            bool block = kind == HouseKind.SmallApartments || kind == HouseKind.LargeApartments || kind == HouseKind.Commercial;
            bool home = kind == HouseKind.Detached || kind == HouseKind.Terraced || kind == HouseKind.Farmhouse;
            var official = BuildingType.Of(tags);
            s.Era = EraFromTags(tags, out var era) ? era : (HouseEra)Pick(ref r, block ? BlockEraWeights : HouseEraWeights);
            if (official.Old && !EraFromTags(tags, out _)) s.Era = HouseEra.Pre1950;   // SEFRAK or listed: before ~1900 (BuildingType)

            s.Wall = (byte)Pick(ref r, WallWeights(kind, s.Era, region));
            s.Jitter = (sbyte)r.Range(-4, 5);
            s.Trim = (byte)TrimFor(ref r, s.Wall, s.Era, home);

            // Roof shape (§3.4). Flat roofs only on modern blocks, offices and shops (owner 2026-12-03: "most roofs should not be
            // horizontal in Norway, only modern buildings and offices"); older blocks and every house kind are pitched.
            bool modern = s.Era >= HouseEra.From1980, postwar = s.Era >= HouseEra.From1950;
            s.Shape = kind switch
            {
                HouseKind.Detached => (RoofShape)PickOf(ref r, (RoofShape.Gable, 92), (RoofShape.Hipped, 6), (RoofShape.Skillion, 2)),
                HouseKind.Terraced => s.Era == HouseEra.From2000 ? (RoofShape)PickOf(ref r, (RoofShape.Gable, 50), (RoofShape.Skillion, 35), (RoofShape.Flat, 15))
                                                                 : (RoofShape)PickOf(ref r, (RoofShape.Gable, 70), (RoofShape.Skillion, 30)),
                HouseKind.SmallApartments => modern ? (RoofShape)PickOf(ref r, (RoofShape.Gable, 50), (RoofShape.Flat, 45), (RoofShape.Hipped, 5))
                                           : postwar ? (RoofShape)PickOf(ref r, (RoofShape.Gable, 60), (RoofShape.Flat, 30), (RoofShape.Hipped, 10))
                                           : (RoofShape)PickOf(ref r, (RoofShape.Gable, 70), (RoofShape.Hipped, 30)),
                HouseKind.LargeApartments => modern ? (RoofShape)PickOf(ref r, (RoofShape.Flat, 97), (RoofShape.Gable, 3))
                                           : postwar ? (RoofShape)PickOf(ref r, (RoofShape.Flat, 85), (RoofShape.Gable, 15))
                                           : (RoofShape)PickOf(ref r, (RoofShape.Hipped, 50), (RoofShape.Gable, 50)),
                HouseKind.Barn => (RoofShape)PickOf(ref r, (RoofShape.Gable, 90), (RoofShape.Gambrel, 10)),
                HouseKind.Shed => (RoofShape)PickOf(ref r, (RoofShape.Gable, 65), (RoofShape.Skillion, 30), (RoofShape.Flat, 5)),
                HouseKind.Commercial => modern ? (RoofShape)PickOf(ref r, (RoofShape.Flat, 65), (RoofShape.Gable, 35))
                                      : postwar ? (RoofShape)PickOf(ref r, (RoofShape.Flat, 50), (RoofShape.Gable, 50))
                                      : (RoofShape)PickOf(ref r, (RoofShape.Gable, 80), (RoofShape.Hipped, 20)),
                _ => RoofShape.Gable,
            };
            byte[] band = kind switch
            {
                HouseKind.Detached => DetachedPitchByEra[(int)s.Era],
                HouseKind.Terraced or HouseKind.Cabin => new byte[] { 60, 40, 0, 0 },
                HouseKind.SmallApartments => new byte[] { 30, 60, 10, 0 },
                HouseKind.Farmhouse or HouseKind.Barn => new byte[] { 5, 60, 35, 0 },
                HouseKind.Shed => new byte[] { 70, 30, 0, 0 },
                HouseKind.Church => new byte[] { 0, 10, 40, 50 },
                _ => new byte[] { 80, 20, 0, 0 },
            };
            int bandIx = Pick(ref r, band);
            s.PitchDeg = s.Shape == RoofShape.Flat ? (byte)2 : s.Shape == RoofShape.Skillion ? (byte)(8 + 2 * r.Range(0, 4)) : (byte)(bandIx switch { 0 => 18, 1 => 26, 2 => 36, _ => 46 } + 5 * r.Range(0, 2));

            s.Roof = (byte)RoofFor(ref r, kind, s.Era, region, s.Shape);
            if (s.Roof == Slate && s.PitchDeg < 22) s.Roof = DarkTile;   // slate needs ≥ 22° [S Huseierne]

            s.Frame = (byte)(r.NextFloat() < (s.Era == HouseEra.From2000 ? 0.39f : 0.98f) ? 0 : 1);
            s.Window = (WindowStyle)Pick(ref r, s.Era switch
            {
                HouseEra.Pre1950 => new byte[] { 74, 1, 25 }, HouseEra.From1950 => new byte[] { 77, 21, 2 },
                HouseEra.From1980 => new byte[] { 27, 41, 32 }, _ => new byte[] { 14, 78, 8 },
            });
            s.Cladding = kind switch
            {
                HouseKind.Barn => (Cladding)PickOf(ref r, (Cladding.Vertical, 88), (Cladding.Horizontal, 12)),
                HouseKind.Cabin => (Cladding)PickOf(ref r, (Cladding.Horizontal, 50), (Cladding.Log, 30), (Cladding.Vertical, 20)),
                HouseKind.SmallApartments => (Cladding)PickOf(ref r, (Cladding.Horizontal, 36), (Cladding.Render, 29), (Cladding.Brick, 14), (Cladding.Concrete, 14), (Cladding.Panel, 7)),
                HouseKind.LargeApartments or HouseKind.Commercial => (Cladding)PickOf(ref r, (Cladding.Render, 35), (Cladding.Concrete, 25), (Cladding.Brick, 20), (Cladding.Panel, 20)),
                HouseKind.Church or HouseKind.Shed => Cladding.Vertical,
                _ => s.Era == HouseEra.From2000 ? (Cladding)PickOf(ref r, (Cladding.Horizontal, 80), (Cladding.Vertical, 20)) : (Cladding)PickOf(ref r, (Cladding.Horizontal, 95), (Cladding.Vertical, 5)),
            };
            if (s.Cladding == Cladding.Brick) s.Wall = BrickRed;
            s.BoardCm = s.Cladding switch { Cladding.Horizontal => 12, Cladding.Vertical => 15, Cladding.Log => 20, _ => 0 };

            // Storeys (§3.7), in half storeys.
            if (tags != null && tags.TryGetValue("building:levels", out var lv) && float.TryParse(lv, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var levels) && levels > 0)
                s.Storeys2 = (byte)System.Math.Clamp((int)(levels * 2 + 0.5f), 1, 80);
            else if (official.StoreyBand(out byte min2, out byte max2)) s.Storeys2 = (byte)(min2 + 2 * r.Range(0, (max2 - min2) / 2 + 1));   // whole floors in the register's band
            else s.Storeys2 = kind switch
            {
                HouseKind.Detached => areaM2 < 50 ? (byte)PickOf(ref r, (2, 60), (3, 40)) : (byte)PickOf(ref r, (2, 2), (3, 18), (4, 75), (5, 5)),
                HouseKind.Terraced => (byte)PickOf(ref r, (2, 15), (3, 15), (4, 40), (6, 30)),
                HouseKind.SmallApartments => (byte)PickOf(ref r, (4, 20), (6, 50), (8, 30)),
                HouseKind.LargeApartments => (byte)PickOf(ref r, (10, 30), (12, 35), (14, 20), (16, 15)),
                HouseKind.Farmhouse => (byte)PickOf(ref r, (3, 30), (4, 60), (5, 10)),
                HouseKind.Cabin => (byte)PickOf(ref r, (2, 70), (3, 30)),
                HouseKind.Commercial => (byte)PickOf(ref r, (2, 40), (4, 40), (6, 20)),
                _ => 2,
            };
            s.WindowsPerStorey = (byte)System.Math.Clamp((int)(lengthM / (s.Era == HouseEra.From2000 ? 3.2f : 2.5f)), 1, 40);

            if (kind == HouseKind.Detached || kind == HouseKind.Farmhouse)
            {
                if (s.Era != HouseEra.From2000 && r.NextFloat() < 0.36f) s.Flags |= HouseStyle.Chimney;
                if (s.Shape == RoofShape.Gable && s.PitchDeg >= 35 && lengthM >= 8 && r.NextFloat() < 0.13f) s.Flags |= HouseStyle.Dormer;
                if (r.NextFloat() < 0.19f) s.Flags |= HouseStyle.Balcony;
            }
            return s;
        }

        /// <summary>How much of the mountains a place is, 0..1: from 450 m under the tree line to 150 m under it, never lower than 250 m (the north's tree line is near its villages).</summary>
        public static float MountainShare(float groundM, float treeLineM)
            => System.Math.Clamp((groundM - (treeLineM - 450f)) / 300f, 0f, 1f) * System.Math.Clamp((groundM - 250f) / 150f, 0f, 1f);

        // The mountains' own colours, in Walls order: stained brown, tarred and bare timber; at a seter white for the main house, red and brown.
        static readonly byte[] MountainCabinWall = { 1, 0, 2, 6, 0, 2, 0, 20, 4, 0, 14, 5, 0, 46 }, MountainHomeWall = { 22, 2, 5, 14, 3, 3, 0, 12, 3, 0, 10, 2, 0, 24 };
        static readonly byte[] SeterWall = { 50, 0, 0, 33, 0, 0, 0, 3, 0, 0, 5, 0, 0, 9 }, FarmBarnWall = { 5, 0, 0, 90, 2, 0, 0, 3, 0, 0, 0, 0, 0 }, MountainShedWall = { 3, 0, 0, 30, 2, 0, 0, 15, 0, 0, 12, 4, 0, 34 };

        /// <summary>
        /// The look of the mountains and the farms (owner 2026-12-24: "Up in the mountains it is common to have grass on roofs. Also paint is mostly browns. Farms and sætrer have red colors w main
        /// house white"), over the picks of <see cref="For"/>: turf roofs and brown walls the more the nearer the tree line, a farm's main house white (four of five) and its barns red
        /// everywhere, a seter's house white or red. By the OSM id, so a house looks the same on every visit; colours, roofing and cladding only, never the measured shape.
        /// </summary>
        public static void Rural(ref HouseStyle s, long osmId, Dictionary<string, string> tags, float groundM, float treeLineM)
        {
            float m = MountainShare(groundM, treeLineM);
            int code = BuildingType.Of(tags).Code;
            bool seter = code == 171 && groundM > 200f;   // 171 is also a rorbu, by the sea
            var r = new RallyRandom((ulong)osmId * 0xD1B54A32D192ED03UL ^ 0x5E7E12UL);
            float dice = r.NextFloat(), roof = r.NextFloat(); byte[] walls = null; float turf = 0f;
            switch (s.Kind)
            {
                case HouseKind.Farmhouse:
                    if (dice < 0.5f) s.Wall = White;   // with the survey's 60 %: four of five
                    turf = 0.15f * m; break;
                case HouseKind.Barn: walls = FarmBarnWall; turf = 0.35f * m; break;
                case HouseKind.Cabin:
                    if (seter) { walls = SeterWall; turf = 0.35f + 0.4f * m; }
                    else { if (dice < m) walls = MountainCabinWall; turf = 0.75f * m; }
                    break;
                case HouseKind.Detached: if (dice < 0.7f * m) walls = MountainHomeWall; turf = 0.3f * m; break;
                case HouseKind.Shed: if (dice < 0.8f * m) walls = MountainShedWall; turf = 0.45f * m; break;
                default: return;
            }
            if (walls != null)
            {
                s.Wall = (byte)Pick(ref r, walls);
                if (s.Cladding == Cladding.Brick || s.Cladding == Cladding.Render) s.Cladding = Cladding.Horizontal;   // painted or stained timber
                bool dark = s.Wall == Brown || s.Wall == WarmBrown || s.Wall == Wood || s.Wall == Black;
                if (dark && s.Kind == HouseKind.Cabin && r.NextFloat() < 0.4f) { s.Cladding = Cladding.Log; s.BoardCm = 20; }
                s.Trim = (byte)(dark ? PickOf(ref r, (TrimSame, 45), (TrimWhite, 30), (TrimDark, 25)) : TrimWhite);
            }
            else if (s.Kind == HouseKind.Farmhouse && s.Wall == White && s.Trim == TrimSame) s.Trim = TrimWhite;
            if (s.Shape != RoofShape.Flat && s.PitchDeg <= 40 && roof < turf) s.Roof = Turf;   // turf slides off a steeper roof
        }

        /// <summary>The eaves height above the ground for a style when neither OSM nor the surface model says (§3.7).</summary>
        public static float EavesFor(in HouseStyle s)
        {
            switch (s.Kind)
            {
                case HouseKind.Barn: return 5.2f;
                case HouseKind.Church: return 6.5f;
                case HouseKind.Shed: return 2.5f;
            }
            int full = s.Storeys2 / 2; bool half = (s.Storeys2 & 1) != 0;
            float ground = s.Kind == HouseKind.Commercial ? 3.2f : 2.7f;
            float e = 0.4f + (full > 0 ? ground + (full - 1) * 2.7f : 0f) + (half ? 1.0f : 0f);
            return s.Kind == HouseKind.Detached || s.Kind == HouseKind.Farmhouse ? System.Math.Min(e, 8f) : e;   // PBL: eaves ≤ 8 m for houses
        }

        /// <summary>Metres between window centres along a wall (House.shader); 0 for barns, sheds and churches (no window rows).</summary>
        public static float WindowSpacing(in HouseStyle s) => s.Kind switch
        {
            HouseKind.Barn or HouseKind.Shed or HouseKind.Church => 0f,
            HouseKind.SmallApartments or HouseKind.LargeApartments => 2.6f,
            HouseKind.Commercial => 3.0f,
            _ => s.Era == HouseEra.From2000 ? 3.2f : 2.5f,
        };

        /// <summary>
        /// The roof's overhang past the walls in metres (scenery plan Phase C; plan_20261202 §3: 0.3–0.5 m on 99 % of detached
        /// houses, none on most large blocks): houses 0.4–0.6 m (pre-1950 and sveitserstil 0.5–0.65), barns and churches
        /// 0.5–0.7, sheds and small blocks 0.25–0.45, large blocks and shops 0.15–0.3, flat roofs 0. A pure function of the
        /// style and the OSM id (no stored field, so no new <see cref="Generator"/>).
        /// </summary>
        public static float OverhangM(in HouseStyle s, long osmId)
        {
            if (s.Shape == RoofShape.Flat) return 0f;
            float t = Unit(osmId, 0x0E4E5UL);
            return s.Kind switch
            {
                HouseKind.LargeApartments or HouseKind.Commercial => 0.15f + 0.15f * t,
                HouseKind.SmallApartments or HouseKind.Shed => 0.25f + 0.2f * t,
                HouseKind.Barn or HouseKind.Church => 0.5f + 0.2f * t,
                _ => s.Era == HouseEra.Pre1950 ? 0.5f + 0.15f * t : 0.4f + 0.2f * t,
            };
        }

        /// <summary>
        /// How weathered the house looks, 0 (new) to 3 (old, unpainted for years): dirt splashed above the plinth, streaks under the
        /// window sills, a darker, mossier roof (House.shader). By era (pre-1950 2, 1950–79 1–2, 1980–99 1, 2000+ 0), barns and
        /// sheds one more, ±1 by the OSM id.
        /// </summary>
        public static int Weathering(in HouseStyle s, long osmId)
        {
            int w = s.Era switch { HouseEra.Pre1950 => 2, HouseEra.From1950 => 1, HouseEra.From1980 => 1, _ => 0 };
            if (s.Kind == HouseKind.Barn || s.Kind == HouseKind.Shed) w++;
            float t = Unit(osmId, 0x3EA7E2UL);
            w += t < 0.25f ? -1 : t > 0.7f ? 1 : 0;
            return System.Math.Clamp(w, 0, 3);
        }

        /// <summary>The window's pane layout variant 0–3 (House.shader: 2–6 panes by window style), by the OSM id.</summary>
        public static int PaneVariant(long osmId) => (int)(Unit(osmId, 0x9A7E5UL) * 4f) & 3;

        /// <summary>A uniform [0, 1) value from the OSM id and a salt (splitmix64), for looks that need no stored field.</summary>
        public static float Unit(long osmId, ulong salt)
        {
            ulong z = (ulong)osmId * 0x9E3779B97F4A7C15UL + salt * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL; z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL; z ^= z >> 31;
            return (z >> 40) / (float)(1 << 24);
        }

        /// <summary>Homes and blocks get a front door on their longest wall.</summary>
        public static bool HasDoor(in HouseStyle s) => s.Kind != HouseKind.Barn && s.Kind != HouseKind.Shed && s.Kind != HouseKind.Church;

        public static uint WallRgb(in HouseStyle s)
        {
            uint c = Walls[s.Wall];
            float k = 1f + s.Jitter * 0.01f;
            uint Ch(int sh) => (uint)System.Math.Clamp((int)(((c >> sh) & 0xFF) * k + 0.5f), 0, 255) << sh;
            return Ch(16) | Ch(8) | Ch(0);
        }
        public static uint RoofRgb(in HouseStyle s) => Roofs[s.Roof];
        public static uint TrimRgb(in HouseStyle s) => s.Trim == TrimSame ? WallRgb(s) : Trims[s.Trim];

        static int TrimFor(ref RallyRandom r, int wall, HouseEra era, bool home)
        {
            if (home && era == HouseEra.From2000 && r.NextFloat() < 0.5f) return TrimSame;
            switch (wall)
            {
                case White: case Cream: return r.NextFloat() < 0.8f ? TrimWhite : TrimDark;
                case Wood: return r.NextFloat() < 0.78f ? TrimDark : TrimWood;
                case Black: return r.NextFloat() < 0.5f ? TrimBlack : TrimWood;
                default: return r.NextFloat() < 0.9f ? TrimWhite : TrimSame;
            }
        }

        static int RoofFor(ref RallyRandom r, HouseKind kind, HouseEra era, HouseRegion region, RoofShape shape)
        {
            if (shape == RoofShape.Flat) return Membrane;
            switch (kind)
            {
                case HouseKind.Barn: return PickOf(ref r, (MetalGrey, 35), (DarkTile, 27), (RedTile, 20), (Eternit, 18));
                case HouseKind.Cabin: return PickOf(ref r, (Turf, 30), (DarkTile, 40), (Slate, 15), (MetalGrey, 15));
                case HouseKind.Commercial: case HouseKind.Shed: return PickOf(ref r, (MetalGrey, 50), (DarkTile, 50));
                case HouseKind.Church: return PickOf(ref r, (DarkTile, 50), (Slate, 50));
            }
            // §3.5 homes: dark tile 61, red tile 16, slate 11, brown glazed 5, metal 5 (×10 to keep the region factors integer).
            int dark = 610, red = 160, slate = 110, brown = 50, metal = 50;
            switch (region)
            {
                case HouseRegion.Sorlandet: red *= 4; break;
                case HouseRegion.Ostlandet: red = red * 14 / 10; break;
                case HouseRegion.Vestlandet: slate *= 2; break;
                case HouseRegion.NordNorge: slate = slate * 25 / 10; break;
            }
            if (era == HouseEra.From2000) metal *= 3;
            return PickOf(ref r, (DarkTile, dark), (RedTile, red), (Slate, slate), (BrownGlazed, brown), (MetalGrey, metal));
        }

        static bool EraFromTags(Dictionary<string, string> tags, out HouseEra era)
        {
            era = default;
            if (tags == null || !tags.TryGetValue("start_date", out var sd) || sd.Length < 4 || !int.TryParse(sd.Substring(0, 4), out var year)) return false;
            era = year < 1950 ? HouseEra.Pre1950 : year < 1980 ? HouseEra.From1950 : year < 2000 ? HouseEra.From1980 : HouseEra.From2000;
            return true;
        }

        public static int Pick(ref RallyRandom r, byte[] w) { var iw = new int[w.Length]; for (int i = 0; i < w.Length; i++) iw[i] = w[i]; return Pick(ref r, iw); }
        public static int Pick(ref RallyRandom r, int[] w)
        {
            int total = 0; foreach (var x in w) total += x;
            if (total <= 0) return 0;
            int k = r.Range(0, total);
            for (int i = 0; i < w.Length; i++) { k -= w[i]; if (k < 0) return i; }
            return w.Length - 1;
        }
        static int PickOf<T>(ref RallyRandom r, params (T v, int w)[] opts) where T : System.IConvertible
        {
            int total = 0; foreach (var o in opts) total += o.w;
            int k = r.Range(0, total);
            foreach (var o in opts) { k -= o.w; if (k < 0) return o.v.ToInt32(null); }
            return opts[opts.Length - 1].v.ToInt32(null);
        }
    }
}
