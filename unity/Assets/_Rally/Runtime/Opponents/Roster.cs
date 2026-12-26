using System;
using Rally.Vehicle;
using Unity.Mathematics;

namespace Rally.Opponents
{
    /// <summary>
    /// The race opponents (plan §3.6, owner Q7 2026-12-19): 12 fictional Norwegian characters with a first name, a home place, a
    /// favourite garage car, one fixed paint and a seeded personality. <see cref="Character.Pace"/> places the driver inside the
    /// skill's grip band (§2.3), <see cref="Character.Aggression"/> sets headway and pass margin, <see cref="Character.Consistency"/>
    /// the mistake rate. No real drivers, no brands.
    /// </summary>
    public static class Roster
    {
        public readonly struct Character
        {
            public readonly string Name, Home;
            public readonly CarKind Car;
            public readonly float3 Paint;
            public readonly float Pace, Aggression, Consistency;

            public Character(string name, string home, CarKind car, float3 paint, float pace, float aggression, float consistency)
            {
                Name = name; Home = home; Car = car; Paint = paint; Pace = pace; Aggression = aggression; Consistency = consistency;
            }
        }

        public static readonly Character[] All =
        {
            new Character("KARI", "Voss", CarKind.Volvo240, new float3(0.05f, 0.33f, 0.75f), 0.45f, 0.15f, 0.90f),
            new Character("OLA", "Røros", CarKind.Turbo930, new float3(0.80f, 0.08f, 0.08f), 0.90f, 0.70f, 0.45f),
            new Character("INGRID", "Bodø", CarKind.Carrera, new float3(0.95f, 0.75f, 0.10f), 0.75f, 0.35f, 0.80f),
            new Character("NILS", "Lillehammer", CarKind.Ranger, new float3(0.10f, 0.45f, 0.20f), 0.55f, 0.55f, 0.70f),
            new Character("SIGRID", "Ålesund", CarKind.Porsche, new float3(0.95f, 0.95f, 0.95f), 0.80f, 0.25f, 0.85f),
            new Character("TORE", "Kongsberg", CarKind.Mv6, new float3(0.95f, 0.45f, 0.05f), 0.65f, 0.80f, 0.55f),
            new Character("ASTRID", "Tromsø", CarKind.Baja, new float3(0.45f, 0.15f, 0.60f), 0.50f, 0.30f, 0.75f),
            new Character("EIRIK", "Hamar", CarKind.Type736, new float3(0.15f, 0.15f, 0.15f), 0.70f, 0.60f, 0.60f),
            new Character("MARIT", "Molde", CarKind.Volvo240, new float3(0.55f, 0.80f, 0.95f), 0.60f, 0.20f, 0.95f),
            new Character("KNUT", "Kristiansand", CarKind.Buggy, new float3(0.85f, 0.20f, 0.55f), 0.40f, 0.50f, 0.50f),
            new Character("LIV", "Stavanger", CarKind.Carrera, new float3(0.20f, 0.70f, 0.65f), 0.85f, 0.45f, 0.70f),
            new Character("BJØRN", "Trondheim", CarKind.Ranger, new float3(0.50f, 0.35f, 0.20f), 0.35f, 0.65f, 0.65f),
        };

        /// <summary>
        /// <paramref name="n"/> distinct characters in starting order (pole first), picked by <paramref name="seed"/> (the stage key,
        /// so a shared link gives the same field). Pure and deterministic: a seeded Fisher–Yates on a splitmix64 stream.
        /// </summary>
        public static int[] Pick(ulong seed, int n)
        {
            n = math.clamp(n, 0, All.Length);
            var order = new int[All.Length];
            for (int i = 0; i < order.Length; i++) order[i] = i;
            ulong x = seed;
            for (int i = order.Length - 1; i > 0; i--)
            {
                int j = (int)(Next(ref x) % (ulong)(i + 1));
                (order[i], order[j]) = (order[j], order[i]);
            }
            var pick = new int[n];
            Array.Copy(order, pick, n);
            return pick;
        }

        /// <summary>
        /// The field for a skill: on HARD the fast cars of the same draw and the fastest on pole (owner 2026-12-26: HARD is not to be held back). A pickup in front held the
        /// whole field on a narrow road, where nobody can pass. EASY and NORMAL: <see cref="Pick(ulong,int)"/> as it is.
        /// </summary>
        public static int[] Pick(ulong seed, int n, Skill skill)
        {
            if (skill != Skill.Hard) return Pick(seed, n);
            var all = Pick(seed, All.Length);
            float Top(int i) => SpeedProfile.TopSpeed(CarSpec.For(All[i].Car));
            var order = System.Linq.Enumerable.ToList(System.Linq.Enumerable.OrderByDescending(all, i => Top(i) >= FastCar ? 1 : 0));   // stable: the draw's order within each group
            var pick = order.GetRange(0, math.clamp(n, 0, order.Count));
            return System.Linq.Enumerable.ToArray(System.Linq.Enumerable.OrderByDescending(pick, i => Top(i) * (0.9f + 0.1f * All[i].Pace)));
        }

        /// <summary>A car this fast (m/s, 190 km/h) races on HARD before the slower ones.</summary>
        public const float FastCar = 190f / 3.6f;

        static ulong Next(ref ulong x)
        {
            ulong z = x += 0x9E3779B97F4A7C15ul;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9ul;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBul;
            return z ^ (z >> 31);
        }

        /// <summary>The skill's grip-use band (§2.3): EASY 0.80–0.86, NORMAL 0.86–0.93, HARD 1.00–1.06 (0.92–0.97 until 2026-12-26; the axles hold about 1.15).</summary>
        public static float GripUse(Skill skill, float pace)
        {
            var (lo, hi) = skill switch { Skill.Easy => (0.80f, 0.86f), Skill.Hard => (1.00f, 1.06f), _ => (0.86f, 0.93f) };
            return math.lerp(lo, hi, math.saturate(pace));
        }

        /// <summary><see cref="PathBuffer.Attack"/> for a skill: only HARD brakes late.</summary>
        public static float AttackOf(Skill skill) => skill == Skill.Hard ? 1f : 0f;

        /// <summary>The link's <c>&amp;skill=easy|normal|hard</c> (NORMAL otherwise).</summary>
        public static Skill ParseSkill(string value) => (value ?? "").ToLowerInvariant() switch
        {
            "easy" => Skill.Easy,
            "hard" => Skill.Hard,
            _ => Skill.Normal,
        };
    }

    public enum Skill : byte { Easy, Normal, Hard }
}
