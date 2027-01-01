using Unity.Mathematics;

namespace Rally.Vehicle
{
    /// <summary>
    /// Holding the speed, like a real car's cruise control (owner 2026-12-24: "when driving at constant speed we need to be able to hold the speed. What about a
    /// quick double tap on gas button?"). Two quick taps on the touch GAS, X on a keyboard, a press on the gamepad's left stick: the car keeps the speed it has when
    /// the finger leaves the button (so tap, press on to 80 and let go holds 80). Gas, brake or handbrake end it, as do a stop, a crash, leaving the road and a car
    /// put back on it. One tap after another beyond two (feathering the gas) holds nothing. Pure, so EditMode tests drive it (SpeedHoldTests).
    /// Where the game itself slows the car (<see cref="CarState.Governor"/>: LEARNER before a bend, a red light, a level crossing or roadworks, a road not drawn yet) the speed stays held and is taken up
    /// again after it, also from a standstill. Until 1 Jan 2027 a bend at half the speed held ended it, and the car stood there (Skar in Maridalen). So it is where LEARNER's roadside takes the speed
    /// (<see cref="Guided"/>: the small roundabout under Kong Håkon 5.s gate, 59.90172, 10.76039).
    /// </summary>
    public sealed class SpeedHold
    {
        /// <summary>A press this short is a tap; the next one this soon after it makes two (s).</summary>
        public const float TapS = 0.25f, GapS = 0.3f;
        /// <summary>Slower than this nothing is held (m/s): 20 km/h.</summary>
        public const float MinSpeed = 20f / 3.6f;
        /// <summary>This much slower than asked for this long is no hill but an obstacle.</summary>
        const float LostShare = 0.5f, LostS = 1.5f;
        /// <summary>After the game has slowed the car it is given the time to gather speed at this rate (m/s²); half of it will do (<see cref="LostShare"/>).</summary>
        const float Regain = 1.5f;

        /// <summary>LEARNER has the car and it has touched nothing lately: speed lost is no obstacle, the roadside or a slide took it. Set every frame by the car.</summary>
        public bool Guided;
        /// <summary>A car that does not get away for this long (s), with nothing to wait for, is let go all the same.</summary>
        const float StandS = 5f;

        float stood;
        float target, push, lost, due;   // due: the speed the car should have by now (m/s): the one held, or what the game allows
        float pressed, released = float.PositiveInfinity;   // s since the button went down / came up
        int taps;
        bool wasDown, armed;   // armed: the key was pressed with a foot on the gas

        public bool On { get; private set; }
        /// <summary>The speed held (km/h), 0 when none.</summary>
        public float Kmh => On ? target * 3.6f : 0f;

        public void Off() { On = false; }

        /// <summary>The touch GAS button, every frame: true when its release asks to hold the speed.</summary>
        public bool Taps(bool down, float dt)
        {
            bool ask = false;
            if (down && !wasDown) { if (released > GapS) taps = 0; pressed = 0f; }
            if (!down && wasDown)
            {
                ask = taps == 1;
                taps = ask ? 2 : pressed > TapS ? 0 : taps == 0 ? 1 : 2;   // 2: spent, until a pause; a long press before the two taps does not count
                released = 0f;
            }
            if (down) pressed += dt; else released += dt;
            wasDown = down;
            return ask;
        }

        /// <summary>
        /// One frame, on the player's own input: <paramref name="ask"/> starts to hold the present speed (or, from a key, ends it when it is on), any pedal of the player's
        /// ends it, and while it is on the gas is set (a little brake downhill). <paramref name="key"/>: asked by a key or stick, which toggles; pressed with the gas down it holds the
        /// speed the car has when the gas is let up, as in a real car.
        /// </summary>
        public CarInput Apply(in CarState s, CarInput input, bool ask, bool key, float dt)
        {
            if (ask && key && !On && input.Throttle > 0.1f) armed = !armed;
            if (input.Brake > 0.1f || input.Handbrake || input.Frozen) armed = false;
            if (armed && input.Throttle <= 0.1f) { armed = false; ask = true; key = false; }
            bool pedal = input.Throttle > 0.1f || input.Brake > 0.1f || input.Handbrake;
            if (On && (pedal || ask && key || s.Gear == CarSim.Reverse || !s.OnRoad && s.Grounded || input.Frozen)) { Off(); if (key) return input; }
            if (ask && !On && input.Throttle <= 0.1f && !input.Handbrake && input.Brake <= 0.1f && s.VF >= MinSpeed) { On = true; target = due = s.VF; push = 0.15f; lost = stood = 0f; }
            if (!On) return input;
            float miss = target - s.VF;
            float may = s.Governor > 0f ? math.min(target, s.Governor) : target;
            if (Guided) due = math.min(due, math.max(0f, s.VF));
            due = math.min(may, due + Regain * dt);
            stood = s.VF < 1f && may >= MinSpeed ? stood + dt : 0f;
            lost = s.VF < due * LostShare ? lost + dt : 0f;
            if (s.VF < 0.6f * MinSpeed && due >= MinSpeed || lost > LostS || stood > StandS) { Off(); return input; }
            if (miss < 0f || push + 0.6f * miss < 1f) push = math.clamp(push + 0.35f * miss * dt, 0f, 1f);   // (full gas already: nothing to add, which would carry it past the speed later)
            input.Throttle = math.clamp(push + 0.6f * miss, 0f, 1f);
            input.Brake = math.clamp(0.12f * (-miss - 0.8f), 0f, 0.4f);
            if (input.Brake > 0f) input.Throttle = 0f;
            input.Cruise = true;
            return input;
        }
    }
}
