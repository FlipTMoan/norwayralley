using System;
using Unity.Mathematics;

namespace Rally.Core
{
    /// <summary>
    /// How much water a Norwegian waterfall carries through the year and when it stands as ice (tourist sites, 2026-12-24): the snow melt in
    /// May and June (1), the autumn rain (about half), a trickle in late winter. A regulated river (its water taken to a power station) runs
    /// full only in its agreed season. Pure functions; World/Nature draws with them, the sound and the spray follow the same number.
    /// </summary>
    public static class FallFlow
    {
        static readonly float[] Day = { 1, 60, 105, 130, 150, 172, 200, 232, 265, 300, 335, 366 };
        static readonly float[] Share = { 0.22f, 0.16f, 0.30f, 0.80f, 1f, 0.95f, 0.62f, 0.45f, 0.52f, 0.50f, 0.32f, 0.22f };
        /// <summary>What a regulated fall carries outside its season.</summary>
        public const float RegulatedShare = 0.14f;

        /// <summary>The share of the spring flood on a day of the year (1 around 1 June).</summary>
        public static float Season(DateTime date)
        {
            float d = date.DayOfYear;
            for (int i = 1; i < Day.Length; i++)
                if (d <= Day[i]) return math.lerp(Share[i - 1], Share[i], math.smoothstep(Day[i - 1], Day[i], d));
            return Share[Share.Length - 1];
        }

        /// <summary>
        /// The water now, 0 … 1: the season, a little more in rain (<paramref name="mmH"/>), and outside <paramref name="fromDay"/> …
        /// <paramref name="toDay"/> (days of the year, 0: a free river) only <see cref="RegulatedShare"/>.
        /// </summary>
        public static float Now(DateTime date, float mmH, int fromDay = 0, int toDay = 0)
        {
            float f = Season(date);
            if (toDay > 0 && (date.DayOfYear < fromDay || date.DayOfYear > toDay)) f = math.min(f, RegulatedShare);
            float rain = float.IsNaN(mmH) ? 0f : math.saturate(mmH / 6f) * 0.25f;
            return math.saturate(f + rain * (1f - f));
        }

        /// <summary>
        /// How much of the fall stands as ice, 0 … 1: the cold part of the winter (ice takes weeks to grow; none from mid April to
        /// mid November) times the frost now, −3 … −12 °C at the fall's <paramref name="height"/> (0.65 °C less per 100 m over the forecast's
        /// place is left out: the forecast is for the car). An unknown temperature counts as the season's usual.
        /// </summary>
        public static float Ice(DateTime date, float tempC, float height)
        {
            float winter = math.saturate((75f - math.abs(WinterRoads.DaysFromCentre(date))) / 40f);
            if (winter <= 0f) return 0f;
            float t = float.IsNaN(tempC) ? -5f - height / 200f : tempC;
            return winter * math.smoothstep(-3f, -12f, t);
        }
    }
}
