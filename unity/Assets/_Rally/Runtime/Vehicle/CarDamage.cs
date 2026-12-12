using Rally.Core;
using Unity.Mathematics;

namespace Rally.Vehicle
{
    /// <summary>
    /// Per-system damage 0..1, owned by the car (Rally.Gameplay reads <see cref="Total"/>). Not in the JS;
    /// added so hits change how the car drives (CarSim reads these as parameters only, so the sim stays
    /// deterministic) and how it looks (CarDamageVisual). Severity of a hit is the kinetic energy of what hit
    /// relative to a 1.2 t car at 80 km/h, the same yardstick Gameplay used.
    /// </summary>
    public struct CarDamage
    {
        /// <summary>Power loss and misfire; at 1 the car is wrecked.</summary>
        public float Engine;
        /// <summary>Slower steering response.</summary>
        public float Steering;
        /// <summary>Steering pull bias in steer units (−1..1), negative = pulls towards −x (left in the Unity frame).</summary>
        public float SteeringPull;
        /// <summary>Softer spring, lower travel, visible lean, per wheel (0 FL, 1 FR, 2 RL, 3 RR).</summary>
        public float SuspensionFL, SuspensionFR, SuspensionRL, SuspensionRR;
        /// <summary>Overheating: engine damage grows with time at high rpm.</summary>
        public float Radiator;
        /// <summary>Cosmetic panels.</summary>
        public float Body;
        public float Windscreen;
        public float LightsL, LightsR;
        /// <summary>Flat tyres, one bit per wheel (1 FL, 2 FR, 4 RL, 8 RR): the wheel runs on the rim (CarSim: pull, less grip, a speed cap).</summary>
        public int Flats;
        /// <summary>Set once Engine reaches 1: the car stops and the game flow shows RETIRED.</summary>
        public bool Wrecked;

        const float ReferenceEnergy = 1200f * 22.2f * 22.2f; // 1.2 t at 80 km/h (½ cancels)

        public float Suspension(int wheel)
        {
            switch (wheel) { case 0: return SuspensionFL; case 1: return SuspensionFR; case 2: return SuspensionRL; default: return SuspensionRR; }
        }
        public float SuspensionAverage => 0.25f * (SuspensionFL + SuspensionFR + SuspensionRL + SuspensionRR);
        public bool Flat(int wheel) => (Flats & (1 << wheel)) != 0;
        public int FlatCount => math.countbits(Flats);
        public void Puncture(int wheel) { Flats |= 1 << wheel; }

        /// <summary>0..1 for the HUD: weighted so the engine dominates (it is what retires the car).</summary>
        public float Total => math.clamp(
            0.35f * Engine + 0.15f * Steering + 0.15f * SuspensionAverage + 0.1f * Radiator + 0.15f * Body
            + 0.05f * Windscreen + 0.05f * 0.5f * (LightsL + LightsR) + 0.05f * FlatCount, 0f, 1f);

        /// <summary>
        /// A hit. <paramref name="normalLocal"/> is the push-out normal in car space (x right, z forward):
        /// a frontal hit has normal.z &lt; 0 (the wall pushes the car back), a hit on the left side has
        /// normal.x &gt; 0. <paramref name="speedInto"/> is the closing speed (m/s) and <paramref name="mass"/>
        /// the mass of what was hit (a wall: the car's own mass; an animal: its mass).
        /// </summary>
        /// <summary>Hit severities (0..1) that burst a tyre: a side hit at ~45 km/h into a wall, a frontal one at ~55 km/h.</summary>
        public const float PunctureSideSeverity = 0.3f, PunctureFrontSeverity = 0.45f;
        /// <summary>Punctures per km of rough ground at <see cref="WearReferenceSpeed"/> (more at speed, like the wear).</summary>
        public const float PuncturesPerKm = 0.25f;

        public void Apply(float3 normalLocal, float speedInto, float mass)
        {
            if (speedInto <= 0f) return;
            float sev = math.clamp(mass * speedInto * speedInto / ReferenceEnergy, 0f, 1f);
            if (sev < 0.002f) return;
            float nx = normalLocal.x, nz = normalLocal.z;
            if (-nz > 0.5f)
            {
                // Front: engine, radiator, lights (the side the normal leans to is hit harder), glass.
                Engine = math.min(1f, Engine + 0.8f * sev);
                Radiator = math.min(1f, Radiator + sev);
                float toLeft = math.clamp(0.5f + nx, 0.2f, 1f), toRight = math.clamp(0.5f - nx, 0.2f, 1f);
                LightsL = math.min(1f, LightsL + 1.2f * sev * toLeft);
                LightsR = math.min(1f, LightsR + 1.2f * sev * toRight);
                Windscreen = math.min(1f, Windscreen + 0.5f * sev);
                Body = math.min(1f, Body + 0.5f * sev);
                // A hard frontal hit bursts the front tyre on the side that took it.
                if (sev >= PunctureFrontSeverity) Puncture(nx > 0f ? 0 : 1);
            }
            else if (math.abs(nx) > 0.5f)
            {
                // Side: steering and the suspension on that side. Normal +x = the obstacle is on the left.
                Steering = math.min(1f, Steering + 0.6f * sev);
                SteeringPull = math.clamp(SteeringPull - math.sign(nx) * 0.3f * sev, -1f, 1f);
                if (nx > 0f) { SuspensionFL = math.min(1f, SuspensionFL + sev); SuspensionRL = math.min(1f, SuspensionRL + sev); }
                else { SuspensionFR = math.min(1f, SuspensionFR + sev); SuspensionRR = math.min(1f, SuspensionRR + sev); }
                Body = math.min(1f, Body + 0.6f * sev);
                // A hard side hit bursts the front tyre on that side, a harder one the rear too.
                int side = nx > 0f ? 0 : 1;
                if (sev >= PunctureSideSeverity) Puncture(side);
                if (sev >= 2f * PunctureSideSeverity) Puncture(side + 2);
            }
            else
            {
                Body = math.min(1f, Body + sev);
            }
            if (Engine >= 1f) Wrecked = true;
        }

        /// <summary>
        /// An animal struck head-on (Rally.Actors): <see cref="Apply"/> to the front with its mass at the closing speed —
        /// radiator leak, engine, lights, glass, a burst front tyre from ~85 km/h for a moose — but a soft body is never what
        /// wrecks the car: the engine is left at most at 0.9 (or where it was), so the car limps on, misfiring.
        /// </summary>
        public void ApplyAnimal(float speedInto, float mass)
        {
            float engine = Engine;
            bool wrecked = Wrecked;
            Apply(new float3(0f, 0f, -1f), speedInto, mass);
            Engine = math.min(Engine, math.max(engine, MaxAnimalEngine));
            Wrecked = wrecked;
        }

        /// <summary>The most engine damage an animal hit leaves (owner 2026-12-11: "at most a stalled engine", not a wreck).</summary>
        public const float MaxAnimalEngine = 0.9f;

        /// <summary>Suspension wear per km of rough ground at <see cref="WearReferenceSpeed"/> (each wheel).</summary>
        public const float WearSuspensionPerKm = 0.05f;
        /// <summary>Body wear per km of rough ground at <see cref="WearReferenceSpeed"/>.</summary>
        public const float WearBodyPerKm = 0.03f;
        /// <summary>The speed the wear rates are given at: 50 km/h, the cars' rough-ground speed.</summary>
        public const float WearReferenceSpeed = 50f / 3.6f;

        /// <summary>
        /// Driving off the road (2026-12-02): <paramref name="metres"/> of rough ground at <paramref name="speed"/> m/s wear the
        /// suspension and the body, faster at speed (×0.3 crawling to ×2.5 flat out). Never the engine, so wear alone never
        /// retires the car; it shows on the health bar and softens the springs (CarSim reads the suspension).
        /// Rocks also puncture a tyre now and then (<see cref="PuncturesPerKm"/>, 2026-12-02), drawn from the car's seeded
        /// <paramref name="dice"/> so replays agree.
        /// </summary>
        public void WearOffroad(float metres, float speed, ref RallyRandom dice)
        {
            if (metres <= 0f || Wrecked) return;
            float km = metres / 1000f * math.clamp(speed / WearReferenceSpeed, 0.3f, 2.5f);
            float susp = WearSuspensionPerKm * km;
            SuspensionFL = math.min(1f, SuspensionFL + susp);
            SuspensionFR = math.min(1f, SuspensionFR + susp);
            SuspensionRL = math.min(1f, SuspensionRL + susp);
            SuspensionRR = math.min(1f, SuspensionRR + susp);
            Body = math.min(1f, Body + WearBodyPerKm * km);
            if (dice.NextFloat() < PuncturesPerKm * km) Puncture(dice.Range(0, 4));
        }

        /// <summary>Service park: everything back to new.</summary>
        public void Repair() { this = default; }
    }
}
