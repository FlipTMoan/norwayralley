using System;
using Rally.Core;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.World
{
    /// <summary>
    /// A passing train is heard (tasks/plan_20261226_trains.md), made in code like the car's sounds: the roll of its wheels, louder and higher with speed, the beat of the axles
    /// close by, the hum of a diesel engine, and the bell of a level crossing until its barriers are down. One train at a time, the loudest. Pitch and level follow its nearest
    /// car; a train coming is a little higher than one going away.
    /// </summary>
    public sealed class TrainSound : IDisposable
    {
        const int Rate = 22050;
        readonly GameObject root = new GameObject("Train sound");
        AudioSource roll, dull, beat, diesel, bell; float level, pitch = 1f, pan, bellLevel;

        /// <summary>Made with the world, while it loads.</summary>
        public TrainSound() { roll = Voice("Roll", RollSamples()); dull = Voice("Roll far off", DullSamples()); beat = Voice("Beat", BeatSamples()); }

        /// <summary>How loud (0..1) a train is (<see cref="PassingSound.Level"/>). Pure.</summary>
        public static float Level(float distance, float speed) => PassingSound.Level(distance, speed, 28f, 38f);

        /// <summary>The roll from far off: its low tones alone.</summary>
        public static float[] DullSamples()
        {
            var x = RollSamples(); float a = 0, b = 0; const float k = 0.055f;   // two poles at about 200 Hz; once round before it is kept, so the loop closes
            var y = new float[x.Length];
            for (int turn = 0; turn < 2; turn++) for (int i = 0; i < x.Length; i++) { a += (x[i] - a) * k; b += (a - b) * k; y[i] = b; }
            return Normal(y, 0.8f);
        }

        /// <summary>The roll (looped without a seam): brown noise under a band round 300 Hz and a thin hiss; the beat: four wheels over a joint.</summary>
        public static float[] RollSamples()
        {
            var r = new System.Random(4711); int n = Rate * 3, fade = Rate / 4; var x = new float[n + fade]; float low = 0, band = 0, bandWas = 0, hiss = 0;
            for (int i = 0; i < x.Length; i++)
            {
                float w = (float)r.NextDouble() * 2f - 1f; low += (w - low) * 0.02f; bandWas += (w - bandWas) * 0.16f; band += (bandWas - band) * 0.05f; hiss += (w - hiss) * 0.45f;
                float t = (float)i / Rate; x[i] = low * 5f + (bandWas - band) * 1.3f * (0.85f + 0.15f * math.sin(2 * math.PI * 5f * t)) + (hiss - bandWas) * 0.10f;
            }
            return Loop(x, n, fade, 0.8f);
        }

        public static float[] BeatSamples()
        {
            int n = Rate; var x = new float[n]; var r = new System.Random(99);
            foreach (float at in new[] { 0.02f, 0.13f, 0.42f, 0.53f })
                for (int i = 0; i < Rate / 8; i++) { int k = (int)(at * Rate) + i; if (k >= n) break; float t = (float)i / Rate; x[k] += math.exp(-t * 42f) * (math.sin(2 * math.PI * 92f * t) + 0.35f * ((float)r.NextDouble() * 2f - 1f) * math.exp(-t * 90f)); }
            return Normal(x, 0.8f);
        }

        public static float[] DieselSamples()
        {
            int n = Rate * 2; var x = new float[n]; var r = new System.Random(5); float low = 0;
            for (int i = 0; i < n; i++) { float t = (float)i / Rate; low += ((float)r.NextDouble() * 2f - 1f - low) * 0.05f; x[i] = 0.5f * math.sin(2 * math.PI * 38f * t) + 0.35f * math.sin(2 * math.PI * 76f * t + 0.7f) + 0.2f * math.sin(2 * math.PI * 114f * t) * (1f + 0.4f * math.sin(2 * math.PI * 9.5f * t)) + low * 0.8f; }
            return Loop(x, n - Rate / 10, Rate / 10, 0.8f);
        }

        /// <summary>The bell: a struck gong of a few partials, two strokes a second.</summary>
        public static float[] BellSamples()
        {
            int n = Rate; var x = new float[n];
            for (int k = 0; k < 2; k++) for (int i = 0; i + k * n / 2 < n; i++) { float t = (float)i / Rate; x[i + k * n / 2] += math.exp(-t * 7f) * (math.sin(2 * math.PI * 1180f * t) + 0.6f * math.sin(2 * math.PI * 2010f * t) * math.exp(-t * 5f) + 0.4f * math.sin(2 * math.PI * 2790f * t) * math.exp(-t * 9f)); }
            return Normal(x, 0.7f);
        }

        /// <summary>The first <paramref name="n"/> samples, their end faded into what follows them, so that they repeat without a click.</summary>
        static float[] Loop(float[] x, int n, int fade, float peak)
        {
            var y = new float[n]; Array.Copy(x, y, n); for (int i = 0; i < fade && n + i < x.Length; i++) { float f = (float)i / fade; y[i] = x[i] * math.sqrt(f) + x[n + i] * math.sqrt(1f - f); }
            return Normal(y, peak);
        }
        static float[] Normal(float[] x, float peak) { float m = 1e-6f; foreach (var v in x) m = math.max(m, math.abs(v)); for (int i = 0; i < x.Length; i++) x[i] *= peak / m; return x; }

        AudioSource Voice(string name, float[] samples)
        {
            var clip = AudioClip.Create(name, samples.Length, 1, Rate, false); clip.SetData(samples, 0);
            var go = new GameObject(name); go.transform.SetParent(root.transform, false); var s = go.AddComponent<AudioSource>(); s.clip = clip; s.loop = true; s.playOnAwake = false; s.spatialBlend = 0f; s.volume = 0f; return s;
        }

        static void Set(AudioSource s, float volume, float pitch, float pan) { if (s == null) return; if (volume < 0.002f) { if (s.isPlaying) s.Stop(); return; } s.volume = volume; s.pitch = pitch; s.panStereo = pan; if (!s.isPlaying) s.Play(); }

        /// <summary>Every frame: the loudest train (its nearest car's distance, speed, how fast it comes nearer in m/s, −1 left to 1 right, diesel), and the nearest ringing crossing's distance (infinite: none); <paramref name="ear"/>: <see cref="PassingSound.Ear"/>.</summary>
        public void Update(float distance, float speed, float closing, float side, bool isDiesel, float bellDistance, float ear, float dt)
        {
            float want = Level(distance, speed) * ear;
            if (isDiesel && distance < 200f && diesel == null) diesel = Voice("Diesel", DieselSamples());
            float k = 1f - math.exp(-dt / 0.12f); level = math.lerp(level, want, k); pan = math.lerp(pan, math.clamp(side, -0.85f, 0.85f), k);
            pitch = math.lerp(pitch, (0.72f + 0.4f * math.saturate(speed / 45f)) * PassingSound.Doppler(closing), k);
            float far = PassingSound.Dull(distance); Set(roll, level * 0.75f * math.sqrt(1f - far), pitch, pan); Set(dull, level * 1.1f * math.sqrt(far), pitch, pan); Set(beat, level * 0.8f * math.saturate(1.2f - distance / 45f), math.clamp(speed / 17f, 0.4f, 2.6f), pan);
            Set(diesel, isDiesel ? ear * 0.4f / (1f + math.pow(math.max(0f, distance - 6f) / 24f, 1.6f)) : 0f, 0.85f + 0.5f * math.saturate(speed / 30f), pan);
            float ring = bellDistance < 180f ? ear * 0.22f / (1f + bellDistance * bellDistance / 1200f) : 0f; if (ring > 0.003f && bell == null) bell = Voice("Bell", BellSamples());
            bellLevel = math.lerp(bellLevel, ring, k); Set(bell, bellLevel, 1f, 0f);
        }

        public void Dispose()
        {
            foreach (var s in new[] { roll, dull, beat, diesel, bell }) if (s != null) UnityEngine.Object.Destroy(s.clip);
            UnityEngine.Object.Destroy(root);
        }
    }
}
