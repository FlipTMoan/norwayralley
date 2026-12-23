namespace Rally.Vehicle
{
    /// <summary>How the cylinders are laid out and fire: sets the firing angles and the pulse pattern.</summary>
    public enum EngineLayout : byte { FlatSix, InlineFour, VSixNinety, CrossPlaneV8, VwFlatFour, InlineFiveDiesel, VTwelve, InlineFive, FlatTwelve, VSixDino }

    /// <summary>The turbo's extra sounds: none, a blow-off valve "pssh", the 930's wastegate / surge flutter, a diesel whistle.</summary>
    public enum TurboSound : byte { None, BlowOff, Wastegate, Diesel }

    /// <summary>
    /// The engine sound recipe of one car (pure data, read by <see cref="EngineSynth"/>). A four-stroke engine fires each
    /// cylinder once every two crank turns, so the firing frequency is rpm × cylinders / 120 Hz; the pattern of firing angles
    /// and pulse strengths over the 720° cycle gives the layout its character: even pulses (inline-four) buzz on the firing
    /// order alone, alternating banks (flat-six) add the 1.5-order growl, uneven spacing (90° V6) or uneven strength
    /// (cross-plane V8, VW flat-four, inline-five) put half-orders in: rasp, burble, warble. Formants are fixed in Hz per
    /// car: the exhaust body (low-pass) and rasp (band-pass), the intake roar, valve-train clatter, diesel knock.
    /// The sounding idle and redline can differ from the physics spec (the JS 911 revs to 12 000 in the game); the sim rpm
    /// is mapped linearly onto them (<see cref="SoundRpm"/>).
    /// </summary>
    public sealed class EngineVoice
    {
        public CarKind Kind;
        /// <summary>The engine in words (README, report).</summary>
        public string Engine;
        public EngineLayout Layout;
        public int Cylinders;
        /// <summary>Sounding idle and redline (rpm).</summary>
        public float IdleRpm, RedlineRpm;
        /// <summary>Crank angle (0..720°) of each firing in one cycle, in firing order, and its pulse strength.</summary>
        public float[] FiringDeg, PulseGain;
        /// <summary>Exhaust body: low-pass of the pulse train (Hz, Q).</summary>
        public float BodyHz, BodyQ;
        /// <summary>Exhaust rasp: a band-pass resonance of the pulses and combustion noise (Hz, Q, mix vs the body).</summary>
        public float RaspHz, RaspQ, Rasp;
        /// <summary>Intake roar: noise on the intake strokes through a band-pass (mix, Hz).</summary>
        public float Intake, IntakeHz;
        /// <summary>Valve-train clatter: short ticks twice per firing (mix, Hz).</summary>
        public float Clatter, ClatterHz;
        /// <summary>Diesel combustion knock: a hard click on each firing (mix).</summary>
        public float Knock;
        /// <summary>A whine locked to the crank (VW cooling fan, straight-cut gears): order (per crank turn, integer) and mix.</summary>
        public float WhineOrder, Whine;
        /// <summary>Cycle-to-cycle scatter of the pulses on load (0..0.2): a lumpy idle, a raw race engine.</summary>
        public float Jitter;
        /// <summary>Off throttle: how uneven the weak overrun pulses are (burble).</summary>
        public float Overrun;
        public TurboSound Turbo;
        /// <summary>Turbo whine at full boost (Hz) and its level.</summary>
        public float TurboHz, TurboGain;
        /// <summary>Chance of a few backfire pops when the throttle is lifted high in the revs (0 = never).</summary>
        public float Pops;
        public ulong Seed;

        /// <summary>Firing frequency (Hz) of a four-stroke at <paramref name="rpm"/>.</summary>
        public float FiringHz(float rpm) => rpm * Cylinders / 120f;

        /// <summary>The sim's rpm (between the spec's idle and redline) on this voice's sounding range.</summary>
        public float SoundRpm(float simRpm, float simIdle, float simRedline)
        {
            float t = simRedline > simIdle ? (simRpm - simIdle) / (simRedline - simIdle) : 0f;
            if (t < 0f) t = 0f; else if (t > 1.05f) t = 1.05f;
            return IdleRpm + t * (RedlineRpm - IdleRpm);
        }

        static float[] Even(int cylinders) { var d = new float[cylinders]; for (int i = 0; i < cylinders; i++) d[i] = i * 720f / cylinders; return d; }

        // Firing patterns per layout (degrees in the 720° cycle) and pulse strengths.
        // Flat-six 1-6-2-4-3-5: the banks alternate, the left bank a little stronger (the 911's two three-into-one headers).
        static readonly float[] FlatSixGain = { 1f, 0.86f, 0.98f, 0.84f, 1.03f, 0.88f };
        // Inline-four 1-3-4-2: even, one manifold; near-equal pulses -> buzz on the 2nd order.
        static readonly float[] FourGain = { 1f, 0.96f, 0.99f, 0.95f };
        // 90° V6 with common crank pins: 90° / 150° alternating -> rasp on the half-orders.
        static readonly float[] V6Deg = { 0f, 90f, 240f, 330f, 480f, 570f };
        static readonly float[] V6Gain = { 1f, 0.82f, 1f, 0.8f, 0.98f, 0.84f };
        // Cross-plane V8 1-8-4-3-6-5-7-2: banks L R R L R L L R, the right bank's pipe longer and weaker -> burble.
        static readonly float[] V8Deg = { 0f, 96f, 186f, 270f, 366f, 450f, 540f, 636f };
        static readonly float[] V8Gain = { 1f, 0.82f, 0.84f, 1f, 0.81f, 1f, 1.02f, 0.83f };
        // VW Type 1 flat-four: even firing, but unequal header runners -> uneven pulses (the "putt-putt").
        static readonly float[] VwDeg = { 0f, 188f, 356f, 550f };
        static readonly float[] VwGain = { 1f, 0.74f, 0.92f, 0.68f };
        // Inline-five 1-2-4-5-3: 144° apart, each pulse a little different -> the five's warble.
        static readonly float[] FiveGain = { 1f, 0.86f, 0.97f, 0.83f, 0.93f };

        // 60° V12 1-12-4-9-2-11-6-7-3-10-5-8: even firing every 60°, the banks in turn. Each bank is a straight-six on its own pipe (its
        // 3rd order), both together the 6th; one bank a little weaker lets the 3rd through.
        static readonly float[] V12Gain = { 1f, 0.87f, 0.99f, 0.86f, 1.01f, 0.88f, 1f, 0.86f, 0.98f, 0.87f, 1.01f, 0.88f };

        // Flat-twelve (a 180° V12, opposite rods on one pin): even firing every 60°, the banks' long matched headers nearly equal -> smooth.
        static readonly float[] Flat12Gain = { 1f, 0.95f, 0.99f, 0.94f, 1f, 0.96f, 0.99f, 0.95f, 1f, 0.94f, 0.99f, 0.96f };
        // Dino 65° V6: the crank pins are offset, so it fires evenly every 120°; one short pipe per bank -> the 1.5-order snarl.
        static readonly float[] DinoGain = { 1f, 0.8f, 0.98f, 0.82f, 1.02f, 0.79f };

        // The rally five on its short open pipe: the pulses differ more, so the warble is louder than the Ranger's.
        static readonly float[] OpenFiveGain = { 1f, 0.76f, 0.97f, 0.7f, 0.88f };

        public static readonly EngineVoice Porsche = new EngineVoice
        {
            Kind = CarKind.Porsche, Engine = "early air-cooled 911 flat-six on carburettors: hard-edged, loud intake howl",
            Layout = EngineLayout.FlatSix, Cylinders = 6, IdleRpm = 950f, RedlineRpm = 7200f,
            FiringDeg = Even(6), PulseGain = FlatSixGain,
            BodyHz = 160f, BodyQ = 0.9f, RaspHz = 1100f, RaspQ = 1.6f, Rasp = 0.55f, Intake = 0.5f, IntakeHz = 2200f,
            Clatter = 0.25f, ClatterHz = 4200f, Jitter = 0.06f, Overrun = 0.4f, Seed = 911,
        };

        public static readonly EngineVoice Carrera = new EngineVoice
        {
            Kind = CarKind.Carrera, Engine = "3.2 Carrera flat-six on injection: smoother, deeper growl, less intake",
            Layout = EngineLayout.FlatSix, Cylinders = 6, IdleRpm = 900f, RedlineRpm = 6800f,
            FiringDeg = Even(6), PulseGain = FlatSixGain,
            BodyHz = 130f, BodyQ = 1.0f, RaspHz = 850f, RaspQ = 1.4f, Rasp = 0.4f, Intake = 0.25f, IntakeHz = 1600f,
            Clatter = 0.18f, ClatterHz = 3800f, Jitter = 0.04f, Overrun = 0.35f, Seed = 3200,
        };

        public static readonly EngineVoice Turbo930 = new EngineVoice
        {
            Kind = CarKind.Turbo930, Engine = "930 turbo flat-six: exhaust muffled by the turbine, whine and wastegate flutter",
            Layout = EngineLayout.FlatSix, Cylinders = 6, IdleRpm = 900f, RedlineRpm = 6800f,
            FiringDeg = Even(6), PulseGain = FlatSixGain,
            BodyHz = 110f, BodyQ = 0.8f, RaspHz = 650f, RaspQ = 1.2f, Rasp = 0.22f, Intake = 0.15f, IntakeHz = 1400f,
            Clatter = 0.15f, ClatterHz = 3600f, Jitter = 0.04f, Overrun = 0.25f,
            Turbo = TurboSound.Wastegate, TurboHz = 1900f, TurboGain = 0.55f, Seed = 930,
        };

        public static readonly EngineVoice Volvo240 = new EngineVoice
        {
            Kind = CarKind.Volvo240, Engine = "B230FT inline-four turbo: buzzy even four, turbo whistle and blow-off",
            Layout = EngineLayout.InlineFour, Cylinders = 4, IdleRpm = 800f, RedlineRpm = 6000f,
            FiringDeg = Even(4), PulseGain = FourGain,
            BodyHz = 140f, BodyQ = 1.1f, RaspHz = 1300f, RaspQ = 2.0f, Rasp = 0.5f, Intake = 0.2f, IntakeHz = 1800f,
            Clatter = 0.1f, ClatterHz = 3000f, Jitter = 0.03f, Overrun = 0.3f,
            Turbo = TurboSound.BlowOff, TurboHz = 1500f, TurboGain = 0.45f, Seed = 240,
        };

        public static readonly EngineVoice Mv6 = new EngineVoice
        {
            Kind = CarKind.Mv6, Engine = "Group B 90° V6, open pipes and trumpets: raspy, uneven, pops on lift-off",
            Layout = EngineLayout.VSixNinety, Cylinders = 6, IdleRpm = 1100f, RedlineRpm = 9000f,
            FiringDeg = V6Deg, PulseGain = V6Gain,
            BodyHz = 180f, BodyQ = 1.2f, RaspHz = 1500f, RaspQ = 1.3f, Rasp = 0.8f, Intake = 0.35f, IntakeHz = 2600f,
            Clatter = 0.15f, ClatterHz = 5000f, Jitter = 0.08f, Overrun = 0.8f, Pops = 0.75f, Seed = 6,
        };

        public static readonly EngineVoice Ranger = new EngineVoice
        {
            Kind = CarKind.Ranger, Engine = "3.2 l inline-five turbo-diesel: low warble, knock, a soft turbo whistle",
            Layout = EngineLayout.InlineFiveDiesel, Cylinders = 5, IdleRpm = 750f, RedlineRpm = 4500f,
            FiringDeg = Even(5), PulseGain = FiveGain,
            BodyHz = 90f, BodyQ = 0.9f, RaspHz = 500f, RaspQ = 1.0f, Rasp = 0.3f, Intake = 0.1f, IntakeHz = 1200f,
            Clatter = 0.1f, ClatterHz = 2600f, Knock = 0.45f, Jitter = 0.05f, Overrun = 0.2f,
            Turbo = TurboSound.Diesel, TurboHz = 2400f, TurboGain = 0.25f, Seed = 32,
        };

        public static readonly EngineVoice Baja = new EngineVoice
        {
            Kind = CarKind.Baja, Engine = "air-cooled VW flat-four on short pipes: putt-putt, valve clatter, fan whine",
            Layout = EngineLayout.VwFlatFour, Cylinders = 4, IdleRpm = 850f, RedlineRpm = 6000f,
            FiringDeg = VwDeg, PulseGain = VwGain,
            BodyHz = 120f, BodyQ = 1.0f, RaspHz = 900f, RaspQ = 1.8f, Rasp = 0.5f, Intake = 0.2f, IntakeHz = 1500f,
            Clatter = 0.5f, ClatterHz = 3200f, WhineOrder = 12f, Whine = 0.12f, Jitter = 0.1f, Overrun = 0.5f, Seed = 1600,
        };

        public static readonly EngineVoice Type736 = new EngineVoice
        {
            Kind = CarKind.Type736, Engine = "Skoda 1000 MB rear inline-four, 1 litre: thin, high and busy",
            Layout = EngineLayout.InlineFour, Cylinders = 4, IdleRpm = 850f, RedlineRpm = 5500f,
            FiringDeg = Even(4), PulseGain = FourGain,
            BodyHz = 190f, BodyQ = 1.2f, RaspHz = 1700f, RaspQ = 2.2f, Rasp = 0.45f, Intake = 0.25f, IntakeHz = 2400f,
            Clatter = 0.3f, ClatterHz = 4500f, Jitter = 0.05f, Overrun = 0.35f, Seed = 736,
        };

        public static readonly EngineVoice AventadorSvj = new EngineVoice
        {
            Kind = CarKind.AventadorSvj, Engine = "6.5 l 60° V12, high open pipes: a clean scream, hard metallic rasp, intake howl, crackle on lift-off",
            Layout = EngineLayout.VTwelve, Cylinders = 12, IdleRpm = 900f, RedlineRpm = 8700f,
            FiringDeg = Even(12), PulseGain = V12Gain,
            BodyHz = 480f, BodyQ = 0.8f, RaspHz = 2500f, RaspQ = 1.2f, Rasp = 0.36f, Intake = 0.4f, IntakeHz = 3000f,
            Clatter = 0.12f, ClatterHz = 5600f, WhineOrder = 17f, Whine = 0.05f, Jitter = 0.025f, Overrun = 0.7f, Pops = 0.9f, Seed = 770,
        };

        public static readonly EngineVoice Renault5 = new EngineVoice
        {
            Kind = CarKind.Renault5, Engine = "1.4 l turbo inline-four behind the seats: buzzy, nothing, then boost; blow-off on lift-off",
            Layout = EngineLayout.InlineFour, Cylinders = 4, IdleRpm = 950f, RedlineRpm = 6500f,
            FiringDeg = Even(4), PulseGain = FourGain,
            BodyHz = 165f, BodyQ = 1.2f, RaspHz = 1500f, RaspQ = 2.0f, Rasp = 0.6f, Intake = 0.15f, IntakeHz = 2000f,
            Clatter = 0.22f, ClatterHz = 3800f, Jitter = 0.05f, Overrun = 0.45f,
            Turbo = TurboSound.BlowOff, TurboHz = 1800f, TurboGain = 0.65f, Pops = 0.3f, Seed = 5,
        };

        public static readonly EngineVoice QuattroS1 = new EngineVoice
        {
            Kind = CarKind.QuattroS1, Engine = "2.1 l turbo inline-five on an open pipe: the five's warble, a loud turbo whistle, bangs when the throttle is lifted",
            Layout = EngineLayout.InlineFive, Cylinders = 5, IdleRpm = 1100f, RedlineRpm = 8000f,
            FiringDeg = Even(5), PulseGain = OpenFiveGain,
            BodyHz = 185f, BodyQ = 1.1f, RaspHz = 1200f, RaspQ = 1.4f, Rasp = 0.75f, Intake = 0.2f, IntakeHz = 2300f,
            Clatter = 0.14f, ClatterHz = 4600f, WhineOrder = 13f, Whine = 0.05f, Jitter = 0.06f, Overrun = 0.85f,
            Turbo = TurboSound.Wastegate, TurboHz = 2500f, TurboGain = 0.75f, Pops = 0.95f, Seed = 485,
        };

        public static readonly EngineVoice Testarossa = new EngineVoice
        {
            Kind = CarKind.Testarossa, Engine = "4.9 l flat-twelve: deep, round and turbine-smooth",
            Layout = EngineLayout.FlatTwelve, Cylinders = 12, IdleRpm = 900f, RedlineRpm = 6800f,
            FiringDeg = Even(12), PulseGain = Flat12Gain,
            BodyHz = 260f, BodyQ = 0.7f, RaspHz = 900f, RaspQ = 1.0f, Rasp = 0.12f, Intake = 0.2f, IntakeHz = 1100f,
            Clatter = 0.08f, ClatterHz = 4000f, Jitter = 0.02f, Overrun = 0.25f, Seed = 512,
        };

        public static readonly EngineVoice Stratos = new EngineVoice
        {
            Kind = CarKind.Stratos, Engine = "2.4 l Dino 65° V6 on three twin-choke carburettors: a hard metallic howl over loud intakes",
            Layout = EngineLayout.VSixDino, Cylinders = 6, IdleRpm = 1000f, RedlineRpm = 8000f,
            FiringDeg = Even(6), PulseGain = DinoGain,
            BodyHz = 230f, BodyQ = 1.1f, RaspHz = 1800f, RaspQ = 1.6f, Rasp = 0.62f, Intake = 0.55f, IntakeHz = 2600f,
            Clatter = 0.2f, ClatterHz = 4800f, Jitter = 0.05f, Overrun = 0.6f, Pops = 0.5f, Seed = 246,
        };

        public static readonly EngineVoice Buggy = new EngineVoice
        {
            Kind = CarKind.Buggy, Engine = "the JS game's Formula Offroad: big cross-plane V8 burble",
            Layout = EngineLayout.CrossPlaneV8, Cylinders = 8, IdleRpm = 800f, RedlineRpm = 7000f,
            FiringDeg = V8Deg, PulseGain = V8Gain,
            BodyHz = 95f, BodyQ = 1.1f, RaspHz = 700f, RaspQ = 1.2f, Rasp = 0.5f, Intake = 0.2f, IntakeHz = 1300f,
            Clatter = 0.1f, ClatterHz = 3400f, Jitter = 0.06f, Overrun = 0.6f, Pops = 0.25f, Seed = 8,
        };

        public static EngineVoice For(CarKind kind)
        {
            switch (kind)
            {
                case CarKind.Carrera: return Carrera;
                case CarKind.Turbo930: return Turbo930;
                case CarKind.Volvo240: return Volvo240;
                case CarKind.Mv6: return Mv6;
                case CarKind.Ranger: return Ranger;
                case CarKind.Baja: return Baja;
                case CarKind.Type736: return Type736;
                case CarKind.AventadorSvj: return AventadorSvj;
                case CarKind.Renault5: return Renault5;
                case CarKind.QuattroS1: return QuattroS1;
                case CarKind.Testarossa: return Testarossa;
                case CarKind.Stratos: return Stratos;
                case CarKind.Buggy: return Buggy;
                default: return Porsche;
            }
        }
    }
}
