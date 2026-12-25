using Unity.Mathematics;

namespace Rally.Actors
{
    /// <summary>What one animal of a herd does at a moment.</summary>
    public struct HerdPose
    {
        /// <summary>Where on its pasture (m from the first corner, along and across).</summary>
        public float2 At;
        public float2 Velocity;
        public bool Grazing;
        /// <summary>0 standing .. 1 lying.</summary>
        public float Lying;
    }

    /// <summary>
    /// A herd on a rectangular pasture as a function of the clock alone (tasks/plan_20261225_farm_life.md), so a friends room sees every animal at the same
    /// place. The herd keeps together: each animal has its own square of a loose grid, wanders in it grazing, and the whole grid moves to another part of the
    /// pasture now and then. In some of the long slots (<see cref="Slot"/>) nobody walks: most cattle lie down and chew, horses doze standing. Everything stays
    /// <see cref="Margin"/> m inside the fence, and two animals never share a square. Pure, no garbage.
    /// </summary>
    public sealed class HerdMotion
    {
        public const double Slot = 420.0;
        public const float Margin = 2.6f;
        const int Steps = 9;
        const double StepS = Slot / Steps;

        public readonly int Count;
        readonly uint seed;
        readonly bool horses;
        readonly int across;
        readonly float2 square, play, range;

        public HerdMotion(uint seed, int count, float2 size, bool horses)
        {
            this.seed = seed; this.horses = horses;
            float2 room = math.max(size - 2f * Margin, 1f);
            int nx = math.clamp((int)math.ceil(math.sqrt(count * room.x / room.y)), 1, count), ny = (count + nx - 1) / nx;
            square = math.min(room / new float2(nx, ny), horses ? new float2(8.5f, 7.5f) : new float2(7f, 6f));
            // A pasture too small for all: fewer animals, never two in one square.
            while (count > 1 && math.cmin(square) < 4.2f) { count--; nx = math.clamp((int)math.ceil(math.sqrt(count * room.x / room.y)), 1, count); ny = (count + nx - 1) / nx; square = math.min(room / new float2(nx, ny), new float2(7f, 6f)); }
            Count = count; across = nx;
            play = math.max(square - 3.4f, 0.4f);   // an animal is about 2.4 m long
            range = math.max(room - square * new float2(nx, ny), 0f);
        }

        float H(long a, int b, int c)
        {
            uint3 v = new uint3((uint)a ^ seed, (uint)(a >> 32) + (uint)b * 0x9E3779B9u, (uint)c * 0x85EBCA6Bu + seed);
            return (math.hash(v) & 0xFFFFFF) * (1f / 16777216f);
        }

        /// <summary>A slot of rest: never two on end.</summary>
        public bool Resting(long slot) => (slot & 1) != 0 && H(slot, 1, 0) < 0.55f;

        float2 Middle(long slot) => new float2(H(slot, 2, 0), H(slot, 3, 0)) * range;
        float2 Place(long slot, int animal, int step) => (new float2(H(slot, 10 + animal, step), H(slot, 40 + animal, step)) - 0.5f) * play;

        static float2 Walk(float2 a, float2 b, double t, float speed)
        {
            float d = math.distance(a, b);
            return d < 1e-3f ? b : math.lerp(a, b, math.saturate((float)t * speed / d));
        }

        float2 Where(int i, double t, out bool rest, out double into, out bool settled)
        {
            long slot = (long)math.floor(t / Slot); into = t - slot * Slot;
            rest = Resting(slot);
            long last = Resting(slot - 1) ? slot - 2 : slot - 1;   // where the herd came from
            float2 home = Margin + square * (new float2(i % across, i / across) + 0.5f);
            if (rest) { settled = true; return home + Middle(last) + Place(last, i, Steps); }
            float2 herd = Walk(Middle(last), Middle(slot), into - 3.0 * H(slot, 5, i), 0.6f);
            int k = (int)(into / StepS); double s = into - k * StepS - 12.0 * H(slot, 70 + i, k);
            // It takes a few steps in about half of the short slots; the last always brings it to its place for the next slot.
            float2 P(int n) { while (n > 0 && n < Steps && H(slot, 100 + i, n) < 0.45f) n--; return n <= 0 ? Place(last, i, Steps) : Place(slot, i, n); }
            float2 a = P(k), b = P(k + 1);
            settled = s > math.distance(a, b) / 0.4f || math.all(a == b);
            return home + herd + Walk(a, b, math.max(s, 0.0), 0.4f);
        }

        public HerdPose At(int animal, double t)
        {
            var p = new HerdPose { At = Where(animal, t, out bool rest, out double into, out bool settled) };
            p.Velocity = (Where(animal, t + 0.2, out _, out _, out _) - p.At) * 5f;
            if (math.lengthsq(p.Velocity) > 4f) p.Velocity = 0f;
            bool still = math.lengthsq(p.Velocity) < 0.0025f;
            long slot = (long)math.floor(t / Slot);
            if (rest)
            {
                if (H(slot, 200, animal) < (horses ? 0.12f : 0.72f))
                {
                    double down = 4.0 + 40.0 * H(slot, 201, animal), up = Slot - 8.0 - 40.0 * H(slot, 202, animal);
                    p.Lying = math.saturate((float)math.min(into - down, up - into) / 2.5f);
                }
            }
            else p.Grazing = still && H(slot, 300 + animal, (int)(into / 21.0)) < 0.85f;
            return p;
        }
    }
}
