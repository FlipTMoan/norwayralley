using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using Rally.Core;
using UnityEngine;

namespace Rally.Vehicle
{
    /// <summary>
    /// Port of legacy-js/src/audio.js: a tiny synthesized soundtrack — engine, wind, gravel rumble, tyre squeal,
    /// wading — plus the thud and splash one-shots. No audio files.
    /// Unity's web player has no OnAudioFilterRead, no PCM streaming and no runtime audio filters, so every
    /// voice is baked into looping AudioClips (with the JS biquads applied offline) and then only pitched and
    /// faded, which is what audio.js did with setTargetAtTime. Web audio starts only after a user gesture: Unity
    /// resumes the context on the first click/key itself; <see cref="Started"/> gates the voices until then.
    ///
    /// Engine (2026-12-10): each car has its own <see cref="EngineVoice"/> recipe, baked by <see cref="EngineSynth"/>
    /// into 4 rpm layers × (on load outside, on load in the cabin, off load), one layer per frame after the car is
    /// spawned (no hitch on a car change), and freed with the car. The layers play in step (whole engine cycles per
    /// loop, every loop starts on a firing), each pitched to the real rpm (mapped to the voice's sounding range) and
    /// cross-faded by rpm, throttle and the view (camera at the driver's eye = cabin). Turbo cars add a whine with
    /// the boost and a blow-off / wastegate flutter when the throttle is lifted on boost; the rally car pops on
    /// lift-off high in the revs. The rev limiter chops, a misfire cuts the note.
    /// </summary>
    [RequireComponent(typeof(CarController))]
    public sealed class CarAudio : MonoBehaviour
    {
        const int Rate = 22050;
        const float Master = 0.55f;           // audio.js:22

        public bool Muted;
        /// <summary>Set true on the first user gesture (the UI does this); until then nothing plays.</summary>
        public bool Started;
        /// <summary>The camera is in a tunnel (the game sets it each frame): the engine sounds deeper and louder (owner 2026-12-19).</summary>
        public bool InTunnel;

        CarController car;
        AudioSource wind, gravel, skid, screech, sing, wade, oneShot;
        bool biting;   // TyreSqueal.Biting
        float knock;   // seconds until the next knock of a rolling car may sound
        AudioClip thudClip, splashClip, wetClip;
        // New Year fireworks (Presentation/FireworksView through GameController): bangs, crackles, cake thumps and the climax rumble.
        AudioSource fwShot, fwRumble;
        AudioClip[] fwBangs;
        AudioClip fwCrackle, fwThump;
        int fwNext;
        /// <summary>A waterfall's roar at the camera, 0..1 (set each frame by the game, World/Nature); its voice is made at the first fall.</summary>
        public float FallRoar;
        AudioSource fallRoar;
        /// <summary>The fireworks' climax rumble, 0..1 (set each frame by the game).</summary>
        public float FireworkRumble;
        float[] noise; // the shared 2 s noise bed (audio.js:48)
        readonly List<AudioClip> clips = new List<AudioClip>();   // everything this car made: destroyed with it

        // Engine voice: per rpm layer an on-load (outside / cabin) and an off-load loop, all playing in step.
        EngineVoice voice;
        float[] layerRpm;
        float[] layerW;
        AudioSource[] onExt, onCab, offLoad;
        AudioSource turbo, popSource;
        AudioClip turboRelease;
        AudioClip[] pops;
        bool engineReady, enginePlaying;
        float soundRpm, throttleS, engineLevel, cabinW, tunnelW, dieselBoost, lastThrottle, lastBoost, popTimer;
        int popsLeft;
        float catching;   // seconds left of an engine that has just been started
        RallyRandom dice;

        void Awake()
        {
            car = GetComponent<CarController>();
            noise = new float[Rate * 2];
            var rng = new RallyRandom(7);
            float last = 0f;
            for (int i = 0; i < noise.Length; i++)
            {
                float white = rng.NextFloat() * 2f - 1f;
                last = last * 0.72f + white * 0.28f;
                noise[i] = last;
            }
            wind = Voice("wind", NoiseClip(Biquad.Bandpass(900f, 0.6f)), true);     // audio.js:74
            gravel = Voice("gravel", NoiseClip(Biquad.Lowpass(340f, 1.2f)), true);  // audio.js:75
            skid = Voice("skid", NoiseClip(Biquad.Bandpass(1500f, 3.5f)), true);    // audio.js:76
            screech = TyreVoice("squeal_brake");
            sing = TyreVoice("squeal_limit");
            wade = Voice("wade", NoiseClip(Biquad.Lowpass(420f, 0.9f)), true);      // audio.js:77
            oneShot = Voice("oneshot", null, false);
            thudClip = ThudClip();
            splashClip = SplashClip();
            wetClip = WetClip();
            fwShot = Voice("fireworks", null, false);
            fwRumble = Voice("fireworks-rumble", NoiseClip(Biquad.Lowpass(110f, 0.7f)), true);
            fwBangs = new[] { BangClip(0, 1f), BangClip(1, 0.8f), BangClip(2, 1.25f) };
            fwCrackle = CrackleClip();
            fwThump = ThumpClip();
            car.Collided += OnCollided;
            voice = EngineVoice.For(car.Kind);
            dice = new RallyRandom(voice.Seed * 31UL + 5UL);
            StartCoroutine(BakeEngine());
        }

        /// <summary>A loop of a real car's tyres (Resources/Tyres, raw: a compressed clip has a gap where it loops in the web player).</summary>
        AudioSource TyreVoice(string file) => Voice(file, Make(file, TyreSqueal.Samples(Resources.Load<TextAsset>("Tyres/" + file).bytes)), true);

        void OnDestroy()
        {
            if (car != null) car.Collided -= OnCollided;
            foreach (var c in clips) if (c != null) Destroy(c);
            clips.Clear();
        }

        /// <summary>Bake the car's engine voice one rpm layer per frame (each a few ms), then the turbo and pop one-shots.</summary>
        IEnumerator BakeEngine()
        {
            var watch = new Stopwatch();
            double total = 0, longest = 0;
            int n = EngineSynth.Points, samples = 0;
            var rpms = EngineSynth.LayerRpms(voice);
            layerRpm = new float[n]; layerW = new float[n];
            onExt = new AudioSource[n]; onCab = new AudioSource[n]; offLoad = new AudioSource[n];
            for (int i = 0; i <= n; i++)
            {
                watch.Restart();
                if (i < n)
                {
                    var layer = EngineSynth.BakeLayer(voice, rpms[i], i);
                    layerRpm[i] = layer.Rpm;
                    onExt[i] = Voice("engine" + i, Make("engine" + i, layer.OnExt), true);
                    onCab[i] = Voice("cabin" + i, Make("cabin" + i, layer.OnCab), true);
                    offLoad[i] = Voice("overrun" + i, Make("overrun" + i, layer.Off), true);
                    samples += 3 * layer.OnExt.Length;
                }
                else
                {
                    var whine = EngineSynth.TurboWhine(voice);
                    if (whine != null) { turbo = Voice("turbo", Make("turbo", whine), true); samples += whine.Length; }
                    var release = EngineSynth.TurboRelease(voice);
                    if (release != null) { turboRelease = Make("turbo-release", release); samples += release.Length; }
                    if (voice.Pops > 0f)
                    {
                        pops = new AudioClip[3];
                        for (int v = 0; v < 3; v++) { var p = EngineSynth.Pop(voice, v); pops[v] = Make("pop" + v, p); samples += p.Length; }
                        popSource = Voice("pops", null, false);
                    }
                }
                double ms = watch.Elapsed.TotalMilliseconds;
                total += ms; if (ms > longest) longest = ms;
                yield return null;
            }
            engineReady = true;
            RallyLog.Info($"audio: {Garage.Info(car.Kind).Name} engine ({voice.Layout}, {voice.IdleRpm:0}-{voice.RedlineRpm:0} rpm) baked in {total:0.0} ms over {n + 1} frames (longest {longest:0.0} ms), {samples * 4 / 1024} KB");
        }

        AudioSource Voice(string name, AudioClip clip, bool loop)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var src = go.AddComponent<AudioSource>();
            src.clip = clip;
            src.loop = loop;
            src.playOnAwake = false;
            src.spatialBlend = 0f;
            src.volume = 0f;
            return src;
        }

        AudioClip NoiseClip(Biquad filter)
        {
            var data = (float[])noise.Clone();
            filter.Apply(data);
            return Make(filter.ToString(), data);
        }

        /// <summary>audio.js:125 thud: noise through a low-pass sweeping 420 → 90 Hz over 0.3 s, a fast attack and decay.</summary>
        AudioClip ThudClip()
        {
            int n = (int)(Rate * 0.4f);
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                float env = t < 0.012f ? t / 0.012f : Mathf.Exp(-(t - 0.012f) * 11f);
                data[i] = noise[i] * env;
            }
            Biquad.Lowpass(200f, 0.8f).Apply(data);
            return Make("thud", data);
        }

        /// <summary>A short wet slap laid over the thud when an animal is struck: noise band-passed round 750 Hz, a 4 ms attack, gone in ~0.2 s.</summary>
        AudioClip WetClip()
        {
            int n = (int)(Rate * 0.25f);
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                data[i] = noise[(i * 3) % noise.Length] * (t < 0.004f ? t / 0.004f : Mathf.Exp(-(t - 0.004f) * 24f));
            }
            Biquad.Bandpass(750f, 1.1f).Apply(data);
            return Make("wet", data);
        }

        /// <summary>audio.js:145 splash: a bright slap, then a low whoomph that darkens as it decays.</summary>
        AudioClip SplashClip()
        {
            int n = (int)(Rate * 1.1f);
            var slap = new float[n]; var whoomph = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                slap[i] = noise[i] * (t < 0.025f ? t / 0.025f : Mathf.Exp(-(t - 0.025f) * 22f));
                whoomph[i] = noise[(i * 7) % noise.Length] * (t < 0.025f ? t / 0.025f : Mathf.Exp(-(t - 0.025f) * 4f));
            }
            Biquad.Bandpass(1800f, 1f).Apply(slap);
            Biquad.Lowpass(600f, 0.7f).Apply(whoomph);
            var data = new float[n];
            for (int i = 0; i < n; i++) data[i] = Mathf.Clamp(slap[i] * 0.6f + whoomph[i] * 1.2f, -1f, 1f);
            return Make("splash", data);
        }

        AudioClip Make(string name, float[] data)
        {
            var clip = AudioClip.Create(name, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            clips.Add(clip);
            return clip;
        }

        static float Fade(float current, float target, float tau, float dt) => Mathf.Lerp(current, target, 1f - Mathf.Exp(-dt / tau));

        void Update()
        {
            if (!Started) return;
            if (!wind.isPlaying) { wind.Play(); gravel.Play(); skid.Play(); screech.Play(); sing.Play(); wade.Play(); }
            ref var s = ref car.State;
            float dt = Time.deltaTime;
            float master = Muted ? 0f : Master;
            float speed = s.Speed;
            float throttle = s.Throttle;
            bool running = !car.Frozen && !s.Damage.Wrecked && !car.EngineOff;

            UpdateEngine(ref s, dt, master, running);

            wind.volume = Fade(wind.volume, Mathf.Min(0.14f, speed * 0.0028f) * master * (1f - 0.35f * cabinW), 0.12f, dt);
            wind.pitch = Fade(wind.pitch, (700f + speed * 22f) / 900f, 0.15f, dt);
            // Surface rumble: open ground as in the JS, half of it on a gravel road, none on asphalt; on lake ice the same noise
            // pitched up: a hiss on bare ice, a crunch on snow over it.
            bool ice = CarSim.IsLakeIce(s.SurfaceKind), snowIce = s.SurfaceKind == Surface.SnowyIce;
            float rumble = !running ? 0f : ice ? (snowIce ? 0.6f : 0.45f) : !s.OnRoad ? 1f : s.SurfaceKind == Surface.Gravel ? 0.5f : 0f;
            gravel.pitch = Fade(gravel.pitch, ice ? (snowIce ? 1.8f : 3.2f) : 1f, 0.2f, dt);
            // The pedal that slows the car (in reverse the gas does), and what it does under the tyres: a screech on bare asphalt, more crunch on loose ground.
            var pedals = car.LastInput;
            float brake = s.Gear == CarSim.Reverse ? pedals.Throttle : pedals.Brake;
            bool bare = s.OnRoad && s.SurfaceKind == Surface.Asphalt && pedals.Winter == WinterRoad.Bare && s.WaterDepth <= 0f;
            biting = running && bare && s.Grounded && TyreSqueal.Biting(biting, brake, speed);
            bool grip = running && bare && s.Grounded;
            float loud = grip ? TyreSqueal.Braking(biting, pedals.Handbrake, s.TyreLimit, s.WheelSlip, speed) : 0f, hum = grip ? TyreSqueal.Limit(s.TyreLimit, speed) : 0f;
            if (!bare) rumble *= 1f + 0.8f * brake * Mathf.Clamp01(speed / 15f);
            float tyres = 0.75f * master * (1f - 0.25f * cabinW);   // the loops are quiet (RMS 0.2)
            screech.volume = Fade(screech.volume, loud * tyres, loud * tyres > screech.volume ? 0.04f : 0.09f, dt);
            sing.volume = Fade(sing.volume, hum * tyres, hum * tyres > sing.volume ? 0.05f : 0.12f, dt);
            screech.pitch = Fade(screech.pitch, 0.92f + 0.12f * Mathf.Clamp01(speed / 40f), 0.15f, dt);
            sing.pitch = Fade(sing.pitch, 1f + 0.05f * Mathf.Clamp(s.TyreLimit - 1f, -0.5f, 1f), 0.15f, dt);
            gravel.volume = Fade(gravel.volume, Mathf.Min(0.16f, speed * 0.0032f * rumble) * master, 0.09f, dt);
            skid.volume = Fade(skid.volume, running && s.Drifting ? Mathf.Min(0.10f, speed * 0.0025f) * master : 0f, 0.05f, dt);
            float depth = s.WaterDepth;
            wade.volume = Fade(wade.volume, depth > 0f ? Mathf.Min(0.16f, speed * 0.006f * Mathf.Min(1f, depth / 0.4f)) * master : 0f, 0.08f, dt);
            if (FireworkRumble > 0.01f && !fwRumble.isPlaying) fwRumble.Play();
            fwRumble.volume = Fade(fwRumble.volume, Mathf.Min(0.35f, FireworkRumble * 0.35f) * master, 0.6f, dt);
            if (FireworkRumble <= 0.01f && fwRumble.volume < 0.002f && fwRumble.isPlaying) fwRumble.Stop();

            if (FallRoar > 0.01f && fallRoar == null) fallRoar = Voice("waterfall", NoiseClip(Biquad.Lowpass(1100f, 0.5f)), true);
            if (fallRoar != null)
            {
                fallRoar.volume = Fade(fallRoar.volume, FallRoar * (car.EngineOff ? 0.65f : 0.42f) * master * (1f - 0.4f * cabinW), 0.4f, dt);
                fallRoar.pitch = 0.75f + 0.25f * FallRoar;
                if (fallRoar.volume > 0.002f) { if (!fallRoar.isPlaying) fallRoar.Play(); } else if (fallRoar.isPlaying) fallRoar.Stop();
            }

            // Thrown over by a crash (CarTumble): every knock of a corner or the roof on the road.
            knock -= dt;
            if (s.Tumbling && s.LandingImpact > 0.15f && knock <= 0f) { oneShot.PlayOneShot(thudClip, (0.25f + 0.5f * s.LandingImpact) * master); knock = 0.12f; }

            if (s.Splash > 0f) oneShot.PlayOneShot(splashClip, (0.22f + 0.45f * s.Splash) * master);
        }

        void UpdateEngine(ref CarState s, float dt, float master, bool running)
        {
            if (!engineReady) return;
            if (!enginePlaying)
            {
                // Started together, so every layer stays on the same firing (whole cycles per loop, pitched alike).
                for (int i = 0; i < layerRpm.Length; i++) { onExt[i].Play(); onCab[i].Play(); offLoad[i].Play(); }
                if (turbo != null) turbo.Play();
                enginePlaying = true;
                soundRpm = voice.IdleRpm;
            }
            var spec = car.Spec;
            float revs = Mathf.InverseLerp(spec.Idle, spec.Redline, s.Rpm);
            float throttle = running ? s.Throttle : 0f;
            float rpm = voice.SoundRpm(s.Rpm, spec.Idle, spec.Redline);
            // Damage: a sick engine stutters.
            if (s.Damage.Engine > 0.2f && Mathf.PerlinNoise(Time.time * 9f, 0f) < s.Damage.Engine * 0.5f) rpm *= 0.85f;
            // STOP ENGINE: it runs down in a moment; started again it catches from low revs, a little over the idle at first.
            bool stopped = car.EngineOff;
            if (stopped) { rpm = voice.IdleRpm * 0.3f; catching = 0.7f; }
            else if (catching > 0f) { catching -= dt; if (catching > 0.25f) rpm *= 1.5f; }
            soundRpm = Fade(soundRpm, rpm, stopped || catching > 0f ? 0.12f : 0.035f, dt);
            throttleS = Fade(throttleS, throttle, 0.05f, dt);

            float level = running ? EngineMix.Level(throttleS, revs) * master : 0f;
            if (s.Misfire > 0f) level *= 0.3f;                                                       // a misfire cuts the note
            if (s.Limiter && throttle > 0.5f && Mathf.Repeat(Time.time * 14f, 1f) < 0.45f) level *= 0.35f;   // the rev limiter chops
            engineLevel = Fade(engineLevel, level, stopped ? 0.15f : 0.025f, dt);

            // Cabin view: the camera at the driver's eye.
            var cam = Camera.main;
            bool cabin = cam != null && (cam.transform.position - transform.TransformPoint((Vector3)spec.Eye)).sqrMagnitude < 0.36f;
            cabinW = Fade(cabinW, cabin ? 1f : 0f, 0.12f, dt);
            tunnelW = Fade(tunnelW, InTunnel ? 1f : 0f, 0.35f, dt);   // the walls close in over a third of a second
            EngineMix.TunnelMix(cabinW, tunnelW, out float extW, out float cabW, out float gain);

            float load = EngineMix.Load(throttleS, revs);
            float on = Mathf.Sqrt(load) * engineLevel * gain, off = Mathf.Sqrt(1f - load) * EngineMix.OffLevel * engineLevel * gain;
            EngineMix.RpmWeights(layerRpm, soundRpm, layerW);
            for (int i = 0; i < layerRpm.Length; i++)
            {
                float pitch = soundRpm / layerRpm[i], w = layerW[i];
                onExt[i].pitch = pitch; onCab[i].pitch = pitch; offLoad[i].pitch = pitch;
                onExt[i].volume = Mathf.Min(1f, w * on * extW);
                onCab[i].volume = Mathf.Min(1f, w * on * cabW);
                offLoad[i].volume = Mathf.Min(1f, w * off * (1f - 0.25f * cabinW));
            }

            // Turbo: the whine follows the boost (the diesel's has no boost in the sim: throttle × revs, slowly).
            dieselBoost = Fade(dieselBoost, throttle * revs, 0.6f, dt);
            float boost = spec.TurboLag > 0f ? s.Boost : voice.Turbo == TurboSound.Diesel ? dieselBoost : 0f;
            if (turbo != null)
            {
                turbo.pitch = (0.45f + 0.75f * boost) * (0.8f + 0.3f * revs);
                turbo.volume = running ? voice.TurboGain * boost * Mathf.Sqrt(boost) * (0.35f + 0.65f * throttleS) * 0.2f * master * (1f + 0.3f * cabinW) : 0f;
            }

            // Lift-off: blow-off / wastegate on boost, a few pops high in the revs.
            bool lift = running && lastThrottle > 0.55f && throttle < 0.15f;
            if (lift && turboRelease != null && lastBoost > 0.4f) oneShot.PlayOneShot(turboRelease, voice.TurboGain * lastBoost * 0.6f * master);
            if (pops != null && running)
            {
                if (lift && revs > 0.5f && dice.NextFloat() < voice.Pops) { popsLeft = dice.Range(2, 6); popTimer = dice.Range(0.03f, 0.1f); }
                else if (popsLeft == 0 && throttle < 0.1f && revs > 0.6f && dice.NextFloat() < voice.Pops * 0.8f * dt) { popsLeft = 1; popTimer = 0f; }
                popTimer -= dt;
                if (popsLeft > 0 && popTimer <= 0f)
                {
                    popSource.pitch = dice.Range(0.85f, 1.15f);
                    popSource.PlayOneShot(pops[dice.Range(0, pops.Length)], dice.Range(0.25f, 0.45f) * master * (1f - 0.4f * cabinW));
                    popsLeft--; popTimer = dice.Range(0.04f, 0.16f);
                }
            }
            else popsLeft = 0;
            lastThrottle = throttle; lastBoost = boost;
        }

        void OnCollided(CollisionEvent ev)
        {
            if (!Started || ev.SpeedInto < 1f) return;
            float strength = Mathf.Clamp01(ev.SpeedInto / 15f);
            oneShot.PlayOneShot(thudClip, (0.3f + 0.5f * strength) * (Muted ? 0f : Master));
        }

        /// <summary>An animal struck (Rally.Actors, through GameController): the heavy thud, and with <paramref name="wet"/> the wet slap over it.</summary>
        public void Impact(float speedInto, bool wet)
        {
            if (!Started) return;
            float strength = Mathf.Clamp01(speedInto / 15f), m = Muted ? 0f : Master;
            oneShot.PlayOneShot(thudClip, (0.4f + 0.6f * strength) * m);
            if (wet) oneShot.PlayOneShot(wetClip, (0.3f + 0.35f * strength) * m);
        }

        /// <summary>A firework heard now (already delayed by its distance) at a level 0..1; three bang takes alternate.</summary>
        public void Firework(FireworkSound kind, float gain)
        {
            if (!Started || Muted || fwShot == null) return;
            var clip = kind == FireworkSound.Crackle ? fwCrackle : kind == FireworkSound.Thump ? fwThump : fwBangs[fwNext++ % fwBangs.Length];
            fwShot.PlayOneShot(clip, Mathf.Clamp01(gain) * 0.6f * Master);
        }

        /// <summary>A firework's bang: a sharp crack (band-passed noise, 2 ms attack) over a low boom, with a far echo; <paramref name="pitch"/> varies the takes.</summary>
        AudioClip BangClip(int take, float pitch)
        {
            int n = (int)(Rate * 1.4f);
            var crack = new float[n]; var boom = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                float echo = t > 0.35f + 0.1f * take ? 0.25f * Mathf.Exp(-(t - 0.35f - 0.1f * take) * 6f) : 0f;
                crack[i] = noise[(i * (3 + take)) % noise.Length] * (t < 0.002f ? t / 0.002f : Mathf.Exp(-(t - 0.002f) * 38f));
                boom[i] = noise[(i * (5 + take)) % noise.Length] * ((t < 0.004f ? t / 0.004f : Mathf.Exp(-(t - 0.004f) * 7f)) + echo);
            }
            Biquad.Bandpass(1400f * pitch, 0.8f).Apply(crack);
            Biquad.Lowpass(180f * pitch, 0.9f).Apply(boom);
            var data = new float[n];
            for (int i = 0; i < n; i++) data[i] = Mathf.Clamp(crack[i] * 0.9f + boom[i] * 2.2f, -1f, 1f);
            return Make("fw-bang" + take, data);
        }

        /// <summary>A crackle: some forty sharp little pops scattered over ~1.2 s.</summary>
        AudioClip CrackleClip()
        {
            int n = (int)(Rate * 1.3f);
            var data = new float[n];
            var rng = new RallyRandom(41);
            for (int p = 0; p < 40; p++)
            {
                int at = (int)(rng.NextFloat() * Rate * 1.15f);
                float amp = 0.3f + 0.6f * rng.NextFloat();
                for (int i = 0; i < Rate / 60 && at + i < n; i++)
                    data[at + i] += noise[(at * 7 + i * 11) % noise.Length] * amp * Mathf.Exp(-i / (Rate * 0.0025f));
            }
            Biquad.Bandpass(2600f, 0.7f).Apply(data);
            for (int i = 0; i < n; i++) data[i] = Mathf.Clamp(data[i] * 2f, -1f, 1f);
            return Make("fw-crackle", data);
        }

        /// <summary>A cake's mortar: a short hollow thump.</summary>
        AudioClip ThumpClip()
        {
            int n = (int)(Rate * 0.3f);
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                data[i] = noise[(i * 13) % noise.Length] * (t < 0.003f ? t / 0.003f : Mathf.Exp(-(t - 0.003f) * 22f));
            }
            Biquad.Lowpass(320f, 1.4f).Apply(data);
            for (int i = 0; i < n; i++) data[i] = Mathf.Clamp(data[i] * 2.5f, -1f, 1f);
            return Make("fw-thump", data);
        }

        /// <summary>RBJ cookbook biquad, applied offline so the web build needs no runtime filters.</summary>
        struct Biquad
        {
            float b0, b1, b2, a1, a2;
            string label;

            public static Biquad Lowpass(float freq, float q)
            {
                float w0 = 2f * Mathf.PI * freq / Rate, cs = Mathf.Cos(w0), sn = Mathf.Sin(w0), alpha = sn / (2f * q);
                float a0 = 1f + alpha;
                return new Biquad { b0 = (1f - cs) / 2f / a0, b1 = (1f - cs) / a0, b2 = (1f - cs) / 2f / a0, a1 = -2f * cs / a0, a2 = (1f - alpha) / a0, label = "lowpass" + freq };
            }

            public static Biquad Bandpass(float freq, float q)
            {
                float w0 = 2f * Mathf.PI * freq / Rate, cs = Mathf.Cos(w0), sn = Mathf.Sin(w0), alpha = sn / (2f * q);
                float a0 = 1f + alpha;
                return new Biquad { b0 = alpha / a0, b1 = 0f, b2 = -alpha / a0, a1 = -2f * cs / a0, a2 = (1f - alpha) / a0, label = "bandpass" + freq };
            }

            public void Apply(float[] x)
            {
                float x1 = 0f, x2 = 0f, y1 = 0f, y2 = 0f;
                for (int i = 0; i < x.Length; i++)
                {
                    float x0 = x[i];
                    float y0 = b0 * x0 + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
                    x2 = x1; x1 = x0; y2 = y1; y1 = y0;
                    x[i] = Mathf.Clamp(y0, -1f, 1f);
                }
            }

            public override string ToString() => label;
        }
    }
}
