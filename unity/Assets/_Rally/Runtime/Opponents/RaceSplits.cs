using System.Collections.Generic;
using Unity.Mathematics;

namespace Rally.Opponents
{
    /// <summary>
    /// Gaps in seconds (plan §2.1): every car logs the race clock when it first reaches each <see cref="Mark"/> m along the stage
    /// line. The gap from a car behind to the car ahead is now minus the time the car ahead was where the car behind is now. Until
    /// the car ahead has passed that mark since the start (the grid), the gap is the distance over the car behind's speed.
    /// </summary>
    public sealed class RaceSplits
    {
        public const float Mark = 25f;
        readonly List<float>[] times;
        readonly float[] start;

        public RaceSplits(int cars)
        {
            times = new List<float>[cars];
            start = new float[cars];
            for (int i = 0; i < cars; i++) times[i] = new List<float>(512);
        }

        public void Clear()
        {
            foreach (var l in times) l.Clear();
            for (int i = 0; i < start.Length; i++) start[i] = float.NaN;
        }

        /// <summary>Car <paramref name="car"/> is at <paramref name="s"/> m at race time <paramref name="t"/>.</summary>
        public void Record(int car, float s, float t)
        {
            if (float.IsNaN(start[car])) start[car] = s;
            var l = times[car];
            while (l.Count * Mark <= s) l.Add(t);
        }

        /// <summary>Seconds the car behind (at <paramref name="sBehind"/>, <paramref name="vBehind"/> m/s) trails the car ahead (index <paramref name="ahead"/>, at <paramref name="sAhead"/>).</summary>
        public float Gap(int ahead, float sAhead, float sBehind, float vBehind, float now)
        {
            int k = (int)math.ceil(sBehind / Mark);
            var l = times[ahead];
            if (k < l.Count && k * Mark > start[ahead])
            {
                // Interpolate between the marks around sBehind.
                float t1 = l[k], t0 = k > 0 ? l[k - 1] : t1;
                float f = 1f - (k * Mark - sBehind) / Mark;
                return math.max(0f, now - math.lerp(t0, t1, math.saturate(f)));
            }
            return math.max(0f, sAhead - sBehind) / math.max(vBehind, 5f);
        }
    }
}
