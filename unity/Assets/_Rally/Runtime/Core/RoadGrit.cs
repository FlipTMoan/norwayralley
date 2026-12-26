using System;
using Unity.Mathematics;

namespace Rally.Core
{
    /// <summary>
    /// Sand and dirt on the roads (owner 2026-12-26: "In Norway winter roads are sanded to make them less slipery. The sand typically remains on the
    /// roads after snow melts for a couple of weeks, creating dust etc"; "Generally winter roads have a dirty look unless snow has fallen lately";
    /// tasks/plan_20261226_natural_look.md R6). One rule by date and place, the same for every player: Rally/Road and Rally/Roadside draw it (the shader's
    /// <c>GritLeft</c>, <c>GritAcross</c>, <c>GritSanded</c> and <c>GritBusy</c> are twins of these: keep them the same, RoadGritTests compares the numbers), the
    /// wheels raise it as dust (Vehicle/CarPowder) and the tyres feel it (Vehicle/TyreGrip).
    /// <para>Spring: from the melt of the road at that place (WinterRoads' window) a thin layer lies for two to three weeks (<see cref="Left"/>), least in the wheel
    /// tracks and most along the edges, at junctions and on hills (<see cref="Across"/>), then it is swept: towns and main roads first (<see cref="SweepDays"/>).
    /// Salted roads (DkA, DkB) have it at the edges only; where winter is short there is little of it (<see cref="Had"/>).</para>
    /// <para>Winter: roads that are not salted are sanded on the snow and ice (<see cref="Sanded"/>), and every road greys from the second day after a
    /// snowfall over about a week (<see cref="SinceSnow"/>, <see cref="Dirt"/>), a busy one more than a quiet one (<see cref="Busy"/>).</para>
    /// </summary>
    public static class RoadGrit
    {
        /// <summary>Days after the melt when the sweepers have come: towns and main roads, other roads.</summary>
        public const float SweepFirst = 14f, SweepLast = 19f;

        /// <summary>The road's snow window at a place, from its middle to the day the cover is half (days; the same numbers as <see cref="WinterRoads.SnowCover"/>).</summary>
        static float HalfDays(double lat, float height, bool coastal, bool spring)
            => math.min(70f + 3.2f * (float)(lat - 59.0) + WinterRoads.HeightDays(spring) * math.max(0f, height) - (coastal ? 35f : 0f), WinterRoads.MaxHalfDays)
               * WinterRoads.RoadShare - (spring ? WinterRoads.SpringDays(lat) : 0f);

        /// <summary>Days since the road at this place went bare in spring; negative before it, −365 in autumn and early winter.</summary>
        public static float DaysSinceMelt(DateTime date, double lat, float height, bool coastal)
        {
            int d = WinterRoads.DaysFromCentre(date);
            return d <= 0 ? -365f : d - HalfDays(lat, height, coastal, true);
        }

        /// <summary>How much sand the winter took 0..1: none where snow lies on the road for a few weeks at most (the lowland of the south-west coast), all of it from about 50 days each side of its middle.</summary>
        public static float Had(double lat, float height, bool coastal) => math.smoothstep(28f, 50f, HalfDays(lat, height, coastal, false));

        public static float SweepDays(bool town, WinterClass cls) => town || cls == WinterClass.DkA || cls == WinterClass.DkB ? SweepFirst : SweepLast;

        /// <summary>The share still lying so many days after the melt: it comes out of the last snow, lies, and is swept within a week.</summary>
        public static float Left(float daysSinceMelt, float sweepDays)
            => math.smoothstep(-10f, -2f, daysSinceMelt) * (1f - math.smoothstep(sweepDays - 4f, sweepDays + 3f, daysSinceMelt));

        /// <summary>
        /// Where on the road it lies, 0..1: <paramref name="track"/> 0..1 in a wheel track, <paramref name="edge"/> 0..1 towards the edge or kerb,
        /// <paramref name="junction"/> 1 on a junction, <paramref name="grade"/> the slope along the road, <paramref name="path"/> a foot or cycle path, a square.
        /// </summary>
        public static float Across(float track, float edge, float junction, float grade, bool salted, bool path)
        {
            if (path) return 0.8f;
            if (salted) return 0.6f * edge * (1f - 0.9f * track);
            float lane = math.saturate(0.42f + 0.33f * junction + 0.25f * math.smoothstep(0.03f, 0.07f, math.abs(grade)));
            return math.lerp(lane * (1f - 0.8f * track), 1f, edge);
        }

        /// <summary>0..1 in a wheel track, from the distance to the centre line (Rally/Road's tracks: 0.85 m either side of each lane's middle, two lanes from a half width of 3 m).</summary>
        public static float Track(float distance, float half)
        {
            float lane = half >= 2.999f ? half * 0.5f : 0f;
            return 1f - math.smoothstep(0.22f, 0.47f, math.abs(math.abs(distance - lane) - 0.85f));
        }

        /// <summary>0..1 towards the carriageway's edge or kerb.</summary>
        public static float Edge(float distance, float half) => 1f - math.smoothstep(0.1f, 0.9f, half - distance);

        /// <summary>The spring's sand at a point 0..1.</summary>
        public static float Spring(DateTime date, double lat, float height, bool coastal, WinterClass cls, bool town, float track, float edge, float junction, float grade, bool path)
            => Had(lat, height, coastal) * Left(DaysSinceMelt(date, lat, height, coastal), SweepDays(town, cls))
               * Across(track, edge, junction, grade, cls == WinterClass.DkA || cls == WinterClass.DkB, path);

        /// <summary>The sand on a snowy or icy road that is not salted, 0..1: more at junctions and on hills, less where tyres throw it out, a snowfall hides most of it.</summary>
        public static float Sanded(float track, float junction, float grade, float dirt)
            => math.saturate((0.55f + 0.3f * junction + 0.3f * math.smoothstep(0.03f, 0.07f, math.abs(grade))) * math.lerp(0.35f, 1f, dirt) * (1f - 0.3f * track));

        /// <summary>How dirty the traffic makes a road's snow, 0..1: trunk roads and town streets most, small roads in the country and gravel roads least.</summary>
        public static float Busy(WinterClass cls, bool town, bool paved)
            => cls == WinterClass.DkA ? 1f : cls == WinterClass.DkB ? 0.95f : cls == WinterClass.DkC ? 0.8f : !paved ? 0.3f : town ? 0.85f : 0.5f;

        /// <summary>Snow falls on one day in this many (a fall that whitens the roads), and at most so many days are looked back.</summary>
        public const float SnowEveryDays = 7.7f;
        public const int LookBack = 21;
        const double RegionM = 150000;

        static int DaysAgo(int cx, int cy, int day)
        {
            uint odds = (uint)(uint.MaxValue / (double)SnowEveryDays);
            for (int k = 0; k < LookBack; k++) if (Mix(math.hash(new int3(cx, cy, day - k))) < odds) return k;
            return LookBack;
        }

        /// <summary>math.hash goes up by the same step from day to day: mixed, so the days have nothing to do with each other.</summary>
        static uint Mix(uint h) { h ^= h >> 16; h *= 0x85ebca6bu; h ^= h >> 13; h *= 0xc2b2ae35u; return h ^ (h >> 16); }

        /// <summary>
        /// Days since the last snowfall in winter when the weather does not say (0 today): seeded by the calendar day and the region, running smoothly from one
        /// region into the next, so everybody sees the same; oftener up high, rarer on the coast.
        /// </summary>
        public static float SinceSnow(DateTime date, Utm33 at, float height, bool coastal)
        {
            int day = (int)(date.Date - new DateTime(2000, 1, 1)).TotalDays;
            double x = at.E / RegionM, y = at.N / RegionM;
            int cx = (int)math.floor(x), cy = (int)math.floor(y);
            float fx = math.smoothstep(0f, 1f, (float)(x - cx)), fy = math.smoothstep(0f, 1f, (float)(y - cy));
            float days = math.lerp(math.lerp(DaysAgo(cx, cy, day), DaysAgo(cx + 1, cy, day), fx), math.lerp(DaysAgo(cx, cy + 1, day), DaysAgo(cx + 1, cy + 1, day), fx), fy);
            return math.min(days * math.lerp(1f, 0.6f, math.smoothstep(200f, 900f, height)) * (coastal ? 1.4f : 1f), LookBack);
        }

        /// <summary>How grey the snow on and by the roads is, 0..1: clean for a day or two after a snowfall, dirty after about a week.</summary>
        public static float Dirt(float daysSinceSnow) => math.smoothstep(1.5f, 7.5f, daysSinceSnow);

        /// <summary>The link's <c>&amp;snowed=DAYS</c> (debug, pictures): the last snowfall held so many days back; null: by the rule.</summary>
        public static float? FromQuery(string query)
        {
            foreach (var part in (query ?? "").TrimStart('?').Split('&'))
                if (part.StartsWith("snowed=", StringComparison.Ordinal) && float.TryParse(part.Substring(7), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float d))
                    return math.max(d, 0f);
            return null;
        }
    }
}
