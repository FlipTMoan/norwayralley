using System;
using Rally.Core;
using Rally.Roads;
using Unity.Mathematics;

namespace Rally.Traffic
{
    /// <summary>What a parked car stands by (tasks/plan_20261226_parked_cars.md).</summary>
    public enum ParkedKind : byte { House, SecondCar, Row, Farm, Cabin, Shop, Church, LotHome, LotWork, LotTrail, Street, Gate }

    /// <summary>The parts of a day in which the same cars stand in the same places.</summary>
    public enum DayPart : byte { Night, Day, Evening }

    /// <summary>
    /// When a parking spot is taken: by its kind, the part of the day and the kind of day. A spot's own number for the date is held against the share, so whoever stands somewhere
    /// by day stands there in the night too where the share is higher, and every player sees the same. Pure.
    /// </summary>
    public static class ParkedRules
    {
        public const int NightFrom = 22, DayFrom = 7, EveningFrom = 16;

        public static DayPart PartOf(DateTime local) => local.Hour >= NightFrom || local.Hour < DayFrom ? DayPart.Night : local.Hour < EveningFrom ? DayPart.Day : DayPart.Evening;
        /// <summary>The date a moment belongs to: the hours after midnight to the night before.</summary>
        public static DateTime DateOf(DateTime local) => local.AddHours(-DayFrom).Date;

        /// <summary>People are at their cabins: Friday evening to Sunday, Palm Saturday to Easter Monday, midsummer to mid-August, Christmas to New Year.</summary>
        public static bool CabinTime(DateTime date, DayPart part)
        {
            var w = date.DayOfWeek;
            if (w == DayOfWeek.Saturday || w == DayOfWeek.Sunday && part == DayPart.Day || w == DayOfWeek.Friday && part != DayPart.Day) return true;
            double easter = (date - FlagDays.EasterSunday(date.Year)).TotalDays;
            if (easter >= -8 && easter <= 1) return true;
            int md = date.Month * 100 + date.Day;
            return md >= 620 && md <= 815 || md >= 1226;
        }

        // Night, day, evening of a workday; day, evening of a day off (its night as a workday's). Estimates.
        static readonly float[][] Shares =
        {
            new[] { 0.85f, 0.40f, 0.80f, 0.70f, 0.75f },   // House
            new[] { 0.45f, 0.15f, 0.40f, 0.35f, 0.35f },   // SecondCar
            new[] { 0.75f, 0.35f, 0.70f, 0.60f, 0.65f },   // Row
            new[] { 0.85f, 0.65f, 0.80f, 0.75f, 0.80f },   // Farm
            new[] { 0.10f, 0.10f, 0.10f, 0.10f, 0.10f },   // Cabin (CabinTime: CabinShare)
            new[] { 0.05f, 0.55f, 0.35f, 0.45f, 0.25f },   // Shop
            new[] { 0.02f, 0.10f, 0.10f, 0.10f, 0.05f },   // Church (Sundays and holidays by day: ChurchShare)
            new[] { 0.70f, 0.35f, 0.65f, 0.55f, 0.60f },   // LotHome
            new[] { 0.06f, 0.60f, 0.20f, 0.35f, 0.15f },   // LotWork
            new[] { 0.05f, 0.15f, 0.08f, 0.45f, 0.15f },   // LotTrail
            new[] { 0.80f, 0.45f, 0.75f, 0.65f, 0.70f },   // Street
            new[] { 0.05f, 0.20f, 0.10f, 0.45f, 0.15f },   // Gate
        };
        public const float CabinShare = 0.45f, ChurchShare = 0.70f;

        /// <summary>The share of the spots of a kind that are taken on a date in a part of the day.</summary>
        public static float Share(ParkedKind kind, DateTime date, DayPart part)
        {
            bool work = RoadworksRules.Workday(date);
            if (kind == ParkedKind.Cabin && CabinTime(date, part)) return CabinShare;
            if (kind == ParkedKind.Church && part == DayPart.Day && !work && date.DayOfWeek != DayOfWeek.Saturday) return ChurchShare;
            return Shares[(int)kind][part == DayPart.Night ? 0 : work ? (int)part : 2 + (int)part];
        }

        /// <summary>Whether the spot with this seed is taken.</summary>
        public static bool Taken(ulong seed, ParkedKind kind, DateTime date, DayPart part) => VehicleSheet.Draw(seed, 1000u + (uint)(date - new DateTime(2000, 1, 1)).TotalDays) < Share(kind, date, part);

        /// <summary>A van instead of a car.</summary>
        public static float VanShare(ParkedKind k) => k == ParkedKind.Farm ? 0.35f : k == ParkedKind.Shop || k == ParkedKind.LotWork ? 0.15f : k == ParkedKind.Street ? 0.08f : k == ParkedKind.Cabin || k == ParkedKind.Church ? 0f : 0.05f;

        /// <summary>The roster row of the car that belongs to a spot, at most <paramref name="maxLength"/> m long.</summary>
        public static int TypeOf(ulong seed, ParkedKind kind, float maxLength = 99f)
        {
            var group = VehicleSheet.Draw(seed, 5) < VanShare(kind) ? VehicleSheet.Vans : VehicleSheet.Cars;
            for (uint k = 0; k < 6; k++)
            {
                var t = VehicleSheet.Pick(group, VehicleSheet.Draw(seed, 6 + k));
                if (t.Length <= maxLength) return Array.IndexOf(VehicleSheet.All, t);
            }
            return 2;   // the compact hatch
        }

        /// <summary>How far parked cars are drawn (m) and how many at most: by the detail range and the QUALITY step (Core/QualityLadder).</summary>
        public static (float drawM, int cap) Limits(bool nearBudget, int step)
        {
            float d = nearBudget ? 120f : 260f; int cap = nearBudget ? 40 : 140;
            if (!QualityLadder.IsOn(QualityFeature.FullTraffic, step)) { d = math.min(d, 160f); cap = (int)(cap * 0.6f); }
            if (!QualityLadder.IsOn(QualityFeature.FarTraffic, step)) d = math.min(d, 100f);
            return (d, cap);
        }

        /// <summary>How far a street car reaches into the carriageway (m): what the outermost lane leaves free beside the widest vehicle, and 3 m free in all; negative: it does not fit there.</summary>
        public static float Intrusion(float half, float laneWidth)
        {
            const float Widest = 2.02f, Gap = 0.35f, Free = 3f;
            if (2f * half < Free) return -1f;
            return math.clamp(laneWidth * 0.5f - Widest * 0.5f - Gap, 0f, math.min(1.2f, 2f * half - Free));
        }
    }
}
