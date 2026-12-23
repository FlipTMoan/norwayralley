using System;
using Rally.Core;
using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>The whales and seals along the coast (tasks/plan_20261223_sea_mammals_and_names.md). New ones at the end: the value seeds each one's stream.</summary>
    public enum SeaMammal : byte { KillerWhale, Humpback, Minke, SpermWhale, FinWhale, PilotWhale, Porpoise, WhiteBeakedDolphin, HarbourSeal, GreySeal }

    /// <summary>What an animal shows: nothing, its back rolling through, its flukes before a long dive, a leap, a head over the water, lying on a skerry.</summary>
    public enum SeaAct : byte { Under, Roll, Fluke, Breach, Head, Hauled }

    /// <summary>One species: size (m), how it surfaces and how far from the shore it keeps.</summary>
    public readonly struct SeaMammalSpec
    {
        public readonly float Length, SpeedMs, ShoreM, ReachM;
        /// <summary>Breaths in a row, the seconds between them and the dive after them; how long the back shows.</summary>
        public readonly int Breaths;
        public readonly float GapS, DiveS, RollS;
        /// <summary>Height of the blow (m, a third higher than real so that it is seen from a car; 0: none) and the chance of a leap in a round.</summary>
        public readonly float BlowM, Leap;
        public readonly bool Flukes, Outer;
        public readonly int GroupMin, GroupMax;
        public SeaMammalSpec(float length, float speed, float shore, float reach, int breaths, float gap, float dive, float roll, float blow, float leap, bool flukes, bool outer, int min, int max)
        { Length = length; SpeedMs = speed; ShoreM = shore; ReachM = reach; Breaths = breaths; GapS = gap; DiveS = dive; RollS = roll; BlowM = blow; Leap = leap; Flukes = flukes; Outer = outer; GroupMin = min; GroupMax = max; }
    }

    /// <summary>One group in one place for one slot of the scene's clock.</summary>
    public struct SeaVisit
    {
        public SeaMammal Kind;
        public ulong Seed;
        public Utm33 At;
        /// <summary>Radians from north; scene seconds from the start of the slot.</summary>
        public float Heading;
        public double From;
        public int Count;
        /// <summary>Lying on a skerry: the members stand still.</summary>
        public bool Hauled;
    }

    /// <summary>An animal now: where (metres east and north of the visit's place), how its middle lies to the surface, and what it does.</summary>
    public struct SeaPose
    {
        public SeaAct Act;
        public float2 Off;
        /// <summary>The middle's height over the water (m), the nose's angle up and the roll to a side (rad), the heading (rad).</summary>
        public float Y, Pitch, Roll, Heading;
        /// <summary>0..1 through the act; seconds since the last breath or splash (large: none).</summary>
        public float Phase, SinceBreath, SinceSplash;
        public float SplashSize;
    }

    /// <summary>
    /// Which sea mammals are where and when, and how they surface (owner 2026-12-23: "Also add whales, and orcas etc"). Places, months and
    /// habits from general knowledge, not from a data set. The rates are chosen for a drive, not counted: real ones would show a driver
    /// almost nothing. Per 1 km cell and 10 min slot of the scene's clock a seeded chance, everything after it a function of the clock, so a
    /// friends room sees the same. Pure (SeaMammalTests).
    /// </summary>
    public static class SeaMammalRules
    {
        public const int Kinds = 10;
        public const float CellM = 1000f, SlotS = 600f, HaulCellM = 500f;
        /// <summary>Kept clear of ferry lines, harbours and quays (m), and of bridges and boats (m).</summary>
        public const float LaneClearM = 250f, BridgeClearM = 80f, BoatClearM = 80f;

        public static SeaMammalSpec Spec(SeaMammal k) => k switch
        {
            //                                     length speed shore reach  breaths gap dive roll  blow  leap  flukes outer group
            SeaMammal.KillerWhale => new SeaMammalSpec(6.5f, 1.8f, 90f, 1100f, 4, 13f, 55f, 3.2f, 3f, 0.05f, false, false, 3, 9),
            SeaMammal.Humpback => new SeaMammalSpec(13.5f, 1.2f, 110f, 1500f, 4, 17f, 110f, 5f, 4.5f, 0.05f, true, false, 1, 3),
            SeaMammal.Minke => new SeaMammalSpec(8f, 1.8f, 110f, 900f, 3, 14f, 120f, 3.6f, 2f, 0.02f, false, false, 1, 1),
            SeaMammal.SpermWhale => new SeaMammalSpec(15.5f, 0.6f, 450f, 1500f, 12, 13f, 190f, 5f, 4f, 0.01f, true, true, 1, 1),
            SeaMammal.FinWhale => new SeaMammalSpec(19f, 2.2f, 350f, 1600f, 4, 16f, 150f, 5.5f, 7f, 0f, false, true, 1, 2),
            SeaMammal.PilotWhale => new SeaMammalSpec(5f, 1.4f, 140f, 800f, 4, 12f, 60f, 3f, 1.8f, 0.01f, false, true, 6, 12),
            SeaMammal.Porpoise => new SeaMammalSpec(1.6f, 1.4f, 45f, 280f, 4, 6f, 45f, 1.3f, 0f, 0f, false, false, 1, 3),
            SeaMammal.WhiteBeakedDolphin => new SeaMammalSpec(2.7f, 2.6f, 110f, 550f, 4, 6f, 35f, 1.5f, 0f, 0.3f, false, true, 4, 8),
            SeaMammal.HarbourSeal => new SeaMammalSpec(1.6f, 0.3f, 30f, 250f, 1, 34f, 70f, 28f, 0f, 0f, false, false, 1, 2),
            _ => new SeaMammalSpec(2.1f, 0.3f, 35f, 280f, 1, 38f, 80f, 31f, 0f, 0f, false, true, 1, 2),
        };

        public static (string no, string en) Names(SeaMammal k) => k switch
        {
            SeaMammal.KillerWhale => ("spekkhogger", "killer whale"), SeaMammal.Humpback => ("knølhval", "humpback whale"), SeaMammal.Minke => ("vågehval", "minke whale"),
            SeaMammal.SpermWhale => ("spermhval", "sperm whale"), SeaMammal.FinWhale => ("finnhval", "fin whale"), SeaMammal.PilotWhale => ("grindhval", "long-finned pilot whale"),
            SeaMammal.Porpoise => ("nise", "harbour porpoise"), SeaMammal.WhiteBeakedDolphin => ("kvitnos", "white-beaked dolphin"),
            SeaMammal.HarbourSeal => ("steinkobbe", "harbour seal"), _ => ("havert", "grey seal"),
        };

        public static bool Seal(SeaMammal k) => k == SeaMammal.HarbourSeal || k == SeaMammal.GreySeal;

        /// <summary>1 inside the months a..b (1–12, may pass the year's end), 0 outside, half a month of slope.</summary>
        static float Months(float month, float a, float b)
        {
            if (b < a) b += 12f;
            float mid = (a + b) * 0.5f, half = (b - a) * 0.5f, d = math.abs(month - mid);
            d = math.min(d, math.abs(month + 12f - mid));
            return math.saturate((half + 0.25f - d) / 0.5f);
        }

        /// <summary>The chance of a group in a cell in a slot. <paramref name="month"/>: 1–12.99.</summary>
        public static float Rate(SeaMammal k, double lat, double lon, float month)
        {
            bool herring = lat > 69.5 && lat < 70.5 && lon > 19.3 && lon < 22.6;      // the fjords of northern Troms (Skjervøy, Kvænangen)
            bool north = lat > 68.4, stad = lat > 62.0;
            bool canyon = lat > 68.5 && lat < 69.9 && lon > 13.0 && lon < 16.8;       // off Andenes and Vesterålen
            float winter = Months(month, 10.5f, 2f);                                  // mid-October to the end of January
            float summer = Months(month, 5f, 10f);                                    // May to September
            switch (k)
            {
                case SeaMammal.KillerWhale:
                    return math.max(herring ? 0.07f * winter : north ? 0.015f * winter : stad ? 0.008f * Months(month, 1.5f, 4f) : 0f, stad ? 0.003f : 0.001f);
                case SeaMammal.Humpback: return math.max(herring ? 0.06f * winter : north ? 0.012f * winter : 0f, north ? 0.004f * summer : 0f);
                case SeaMammal.Minke: return (stad ? 0.03f : 0.008f) * summer;
                case SeaMammal.SpermWhale: return canyon ? math.lerp(0.04f, 0.09f, summer) : 0f;
                case SeaMammal.FinWhale: return north ? math.max(0.008f * Months(month, 6f, 10f), 0.006f * Months(month, 11f, 2f)) : 0f;
                case SeaMammal.PilotWhale: return stad ? 0.01f * Months(month, 7f, 12f) : 0f;
                case SeaMammal.Porpoise: return 0.5f;
                case SeaMammal.WhiteBeakedDolphin: return stad ? math.lerp(0.02f, 0.05f, summer) : 0f;
                case SeaMammal.HarbourSeal: return 0.3f;
                default: return lat > 58.6 ? 0.15f : 0f;
            }
        }

        /// <summary>The chance that seals lie on a skerry in a 500 m cell today, where there is one (HaulOut finds it).</summary>
        public static float HaulRate(SeaMammal k) => k == SeaMammal.HarbourSeal ? 0.3f : 0.12f;

        /// <summary>0..1: how much of them can be seen: fewer from 8 m/s of wind, none over 11 (the whitecaps hide them) and none in the dark.</summary>
        public static float Activity(float windMs, float sunDeg) => (1f - math.smoothstep(8f, 11f, windMs)) * math.smoothstep(-9f, -6f, sunDeg);

        // ---- seeds ----------------------------------------------------------------------------------------------------------

        static ulong Mix(ulong h) { h ^= h >> 32; h *= 0xD6E8FEB86659FD93UL; h ^= h >> 32; h *= 0xD6E8FEB86659FD93UL; return h ^ (h >> 32); }
        public static float Unit(ulong h, int k) => (Mix(unchecked(h + (ulong)k * 0x9E3779B97F4A7C15UL)) >> 40) / 16777216f;
        static ulong Seed(long cx, long cy, long slot, int stream) { unchecked { return Mix((ulong)cx * 0x9E3779B97F4A7C15UL ^ Mix((ulong)cy * 0xC2B2AE3D27D4EB4FUL ^ Mix((ulong)slot * 31UL + (ulong)stream + 5077UL))); } }

        /// <summary>The group of a species in a cell in a slot, or false; its place and heading are the first try (<see cref="Try"/> gives others).</summary>
        public static bool Visit(SeaMammal k, long cx, long cy, long slot, double lat, double lon, float month, float density, out SeaVisit v)
        {
            v = default;
            float rate = Rate(k, lat, lon, month) * density;
            if (rate <= 0f) return false;
            ulong h = Seed(cx, cy, slot, (int)k);
            if (Unit(h, 0) >= rate) return false;
            var spec = Spec(k);
            v = new SeaVisit { Kind = k, Seed = h, From = slot * (double)SlotS, Count = spec.GroupMin + (int)(Unit(h, 1) * (spec.GroupMax - spec.GroupMin + 0.999f)) };
            Try(ref v, cx, cy, 0);
            return true;
        }

        /// <summary>The place and heading number <paramref name="attempt"/> of a group in its cell.</summary>
        public static void Try(ref SeaVisit v, long cx, long cy, int attempt)
        {
            v.At = new Utm33((cx + Unit(v.Seed, 10 + attempt * 3)) * CellM, (cy + Unit(v.Seed, 11 + attempt * 3)) * CellM);
            v.Heading = Unit(v.Seed, 12 + attempt * 3) * 2f * math.PI;
        }

        /// <summary>Seals on a skerry in a 500 m cell on a day: the seed of the search, or false.</summary>
        public static bool Haul(SeaMammal k, long cx, long cy, long day, double lat, float density, out SeaVisit v)
        {
            v = default;
            if (k == SeaMammal.GreySeal && lat < 58.6) return false;
            ulong h = Seed(cx, cy, day, 100 + (int)k);
            if (Unit(h, 0) >= HaulRate(k) * density) return false;
            v = new SeaVisit { Kind = k, Seed = h, Hauled = true, Count = 1 + (int)(Unit(h, 1) * (k == SeaMammal.HarbourSeal ? 5.99f : 4.99f)), Heading = Unit(h, 2) * 2f * math.PI };
            return true;
        }

        // ---- surfacing -------------------------------------------------------------------------------------------------------

        /// <summary>A tall-finned bull: the first of every group of killer whales and the second of the large ones.</summary>
        public static bool Bull(in SeaVisit v, int member) => v.Kind == SeaMammal.KillerWhale && (member == 0 || (member == 1 && v.Count >= 6));

        /// <summary>This animal's size to the species' (young, cows, bulls).</summary>
        public static float Scale(in SeaVisit v, int member) => Bull(v, member) ? 1.15f : (v.Count > 3 && member == v.Count - 1 ? 0.62f : 0.9f + 0.18f * Unit(v.Seed, 300 + member));

        /// <summary>
        /// Drawn larger with the distance, by up to 1.7 from a hundred body lengths: at its true size a whale 600 m off is a line half a pixel high, and
        /// a driver would never notice it. Close by everything has its true size.
        /// </summary>
        public static float Seen(float length, float distance) => 1f + 0.7f * math.smoothstep(20f * length, 100f * length, distance);

        /// <summary>How far the group is along its course (m), for the clear water it needs.</summary>
        public static float CourseM(SeaMammal k) => Spec(k).SpeedMs * SlotS;

        /// <summary>The group's way through the slot, a wide bend: metres from its place <paramref name="now"/> s into it, and the heading there.</summary>
        public static float2 Course(in SeaVisit v, float now, out float heading)
        {
            float turn = (Unit(v.Seed, 3) - 0.5f) * 0.9f, whole = CourseM(v.Kind), along = whole * (now / SlotS - 0.5f);
            math.sincos(v.Heading, out float s, out float c);
            heading = v.Heading + turn * (now / SlotS - 0.5f);
            return new float2(s, c) * along + new float2(c, -s) * (turn * along * along / math.max(1f, 2f * whole));
        }

        /// <summary>
        /// Member <paramref name="i"/> of a visit, <paramref name="t"/> scene seconds: rounds of breaths and a dive, a leap instead of a breath now and then. Every surfacing
        /// lies whole inside the slot, so nothing is cut off when the next slot comes.
        /// </summary>
        public static SeaPose Pose(in SeaVisit v, int i, double t)
        {
            var p = new SeaPose { SinceBreath = 1e3f, SinceSplash = 1e3f, Heading = v.Heading };
            float u1 = Unit(v.Seed, 100 + i * 5), u2 = Unit(v.Seed, 101 + i * 5), u3 = Unit(v.Seed, 102 + i * 5);
            var s = Spec(v.Kind);
            if (v.Hauled) { p.Act = SeaAct.Hauled; p.Heading += (u1 - 0.5f) * 1.6f + (u2 < 0.5f ? 0f : math.PI); return p; }
            float now = (float)(t - v.From);
            if (now < 0f || now >= SlotS) return p;
            // The group swims abreast and staggered.
            float spread = s.Length * (Seal(v.Kind) ? 9f : 1.9f);
            float2 side = new float2((i % 2 == 0 ? 0.5f : -0.5f) * i * spread * (0.8f + 0.4f * u1), -(i * 0.35f + u2) * spread);
            math.sincos(v.Heading, out float s0, out float c0);
            p.Off = Course(v, now, out p.Heading) + new float2(s0, c0) * side.y + new float2(c0, -s0) * side.x;

            float round = s.Breaths * s.GapS + s.DiveS;
            float shift = Unit(v.Seed, 4) * round + (Seal(v.Kind) ? u3 * round : u3 * s.GapS * 0.55f);   // the group breathes almost together
            float tc = now + shift; int c = (int)(tc / round);
            float inRound = tc - c * round;
            int breath = (int)(inRound / s.GapS);
            if (breath >= s.Breaths)
            {
                // diving: how long ago the last breath was
                float ago = inRound - (s.Breaths - 1) * s.GapS;
                if (now - ago >= 0f && ago < 12f) { p.SinceBreath = ago - 0.12f * s.RollS; p.SinceSplash = ago; }
                return p;
            }
            float into = inRound - breath * s.GapS, start = now - into;
            bool leap = s.Leap > 0f && Unit(v.Seed, 1000 + c * 37 + breath * 7 + i * 1013) < s.Leap && breath == s.Breaths - 2;
            bool last = breath == s.Breaths - 1, fluke = s.Flukes && last;
            float length = s.Length * Scale(v, i), dur = leap ? LeapS(length) : s.RollS * (fluke ? 2.1f : 1f);
            if (start < 0f || start + dur > SlotS) return p;
            p.SinceBreath = leap ? 1e3f : into - 0.12f * s.RollS;
            if (into >= dur) { if (leap) { p.SinceSplash = into - dur * 0.92f; p.SplashSize = length * 0.45f; } return p; }
            float ph = into / dur;
            p.Phase = ph;
            if (Seal(v.Kind))
            {
                p.Act = SeaAct.Head;
                p.Y = -0.27f * length - 0.3f * length * (1f - math.smoothstep(0f, 0.05f, ph) * (1f - math.smoothstep(0.95f, 1f, ph)));
                p.Pitch = math.radians(62f);
                p.Heading += 1.5f * math.sin(0.23f * now + 6f * u1);
                return p;
            }
            if (leap)
            {
                // Out steeply, over on its side at the top, back with a splash.
                p.Act = SeaAct.Breach;
                float half = dur * 0.5f, up = 9.81f * half, tt = into - 0f;
                float top = up * tt - 0.5f * 9.81f * tt * tt;                      // 0 → apex → 0
                p.Y = top - length * 0.42f * (1f - math.sin(math.PI * ph));
                p.Pitch = math.lerp(math.radians(66f), math.radians(v.Kind == SeaMammal.WhiteBeakedDolphin ? -55f : 4f), math.smoothstep(0.15f, 1f, ph));
                p.Roll = (u1 < 0.5f ? -1f : 1f) * math.radians(110f) * math.smoothstep(0.2f, 1f, ph) * (v.Kind == SeaMammal.WhiteBeakedDolphin ? 0.2f : 1f);
                p.SinceSplash = into; p.SplashSize = length * 0.2f;
                return p;
            }
            float roll = fluke ? math.saturate(ph * 1.7f) : ph;
            // The back comes through as part of a wheel: the head first, then the back and the fin, the tail stock last.
            p.Act = fluke && ph > 0.52f ? SeaAct.Fluke : SeaAct.Roll;
            float arch = math.sin(math.PI * roll);
            p.Pitch = math.lerp(math.radians(11f), math.radians(fluke ? -22f : -13f), roll);
            p.Y = BackY(v.Kind) * length - 0.17f * length * (1f - arch);
            if (p.Act == SeaAct.Fluke) p.Phase = (ph - 0.52f) / 0.48f;
            return p;
        }

        /// <summary>The body's middle to the surface at the top of a roll, in lengths: a third of the body is out at most.</summary>
        static float BackY(SeaMammal k) => k switch
        {
            SeaMammal.SpermWhale => -0.045f, SeaMammal.FinWhale => -0.035f, SeaMammal.Humpback => -0.055f, SeaMammal.Minke => -0.05f, SeaMammal.PilotWhale => -0.05f, _ => -0.055f,
        };

        /// <summary>A leap lasts longer for a large animal: up by about half its length.</summary>
        public static float LeapS(float length) => 2f * math.sqrt(2f * math.min(0.45f * length + 0.4f, 4.5f) / 9.81f);
    }
}
