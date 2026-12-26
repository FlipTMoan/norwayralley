using System;
using System.Collections.Generic;
using Rally.Core;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.World
{
    /// <summary>
    /// Plays the birds near the car (BirdSong's rules, the owls by OwlSong, the hidden night singers by NightSong) while its engine is off, faintly over an idling one: each from its place, a few at once. The sounds are read
    /// from Resources/Birdsong when a bird first needs one and the least used are let go; nothing is held once the car has driven for a while.
    /// The panner of the web player gives the direction; the loudness is ours, so it falls to nothing at the voice's range.
    /// </summary>
    public sealed class BirdChoir : IDisposable
    {
        public const int MaxVoices = 5, NearMaxVoices = 3, MaxClips = 10, NearMaxClips = 5;
        /// <summary>In the full dawn chorus (BirdSong.Chorus).</summary>
        public const int ChorusVoices = 12, NearChorusVoices = 6, ChorusClips = 14, NearChorusClips = 7;
        float chorus;
        int Most => (int)math.round(math.lerp(Near ? NearMaxVoices : MaxVoices, Near ? NearChorusVoices : ChorusVoices, chorus));
        const float Master = 0.9f, Tick = 0.25f, LetGo = 20f;

        sealed class Voice
        {
            public AudioSource Source;
            public ulong Seed;
            public Func<float3> Where;
            public float Range, Left;
            /// <summary>Far voices of a still night (the owls, the night singers) fall off more slowly.</summary>
            public bool Owl;
            /// <summary>A loop (a reeling warbler, a rasping corncrake): sounds for a whole bout, eased in and out over <see cref="Ease"/> seconds.</summary>
            public bool Loop;
            public float Age;
        }

        /// <summary>
        /// The web player plays a directional source at pitch × the clip's rate / 44100: a clip of 22050 Hz at half speed, an octave low and cut short (heard in the web build 2026-12-25;
        /// the Editor and sources without a direction are right). So every clip says 44100 and its own rate goes into the pitch (Speed): right in both.
        /// </summary>
        const int ClipRate = 44100;

        sealed class Clip { public AudioClip Audio; public float Speed; public int Used; }

        /// <summary>Reads a sound by name ("Chaffinch_song"); null: there is none. The tests put tones here.</summary>
        public Func<string, byte[]> Load = name => Resources.Load<TextAsset>("Birdsong/" + name)?.bytes;
        /// <summary>The phone budget: fewer voices and sounds.</summary>
        public bool Near;
        readonly GameObject root = new GameObject("birdsong");
        readonly List<Voice> voices = new List<Voice>();
        readonly Dictionary<string, Clip> clips = new Dictionary<string, Clip>();   // a null value: no such sound
        readonly List<BirdLayer.Singer> near = new List<BirdLayer.Singer>();
        readonly List<BirdLayer.NightOwl> owls = new List<BirdLayer.NightOwl>();
        readonly List<BirdLayer.NightSinger> hidden = new List<BirdLayer.NightSinger>();
        /// <summary>Night singers that go on for minutes, at once: the others need room too.</summary>
        public const int MaxLoops = 3, NearMaxLoops = 2;
        const float Ease = 1.5f;
        readonly HashSet<string> told = new HashSet<string>();
        double last = double.NaN;
        float level, silent, listening;
        int uses;

        /// <summary>Sounding now; sounds in memory.</summary>
        public int Sounding { get { int n = 0; foreach (var v in voices) if (v.Left > 0f) n++; return n; } }
        public int Clips { get { int n = 0; foreach (var c in clips.Values) if (c != null) n++; return n; } }
        public float Level => level;

        /// <summary>Every frame: <paramref name="ear"/> 0..1 from BirdSong.Ear, the listener's place and turn, the scene clock and the frame's time.</summary>
        public void Update(BirdLayer birds, float ear, float3 at, quaternion turn, double seconds, in BirdTime time, float cloud, float windMs, float dt)
        {
            if (dt <= 0f) { last = seconds; return; }   // the Help is open: the sound is paused, nothing begins
            float before = listening; listening = ear >= 1f ? listening + dt : 0f;
            if (before < 8f && listening >= 8f) Tell(time, cloud, windMs, seconds, birds.OwlSquares);
            float target = ear * BirdSong.Weather(time.PrecipMmH, windMs);
            level = math.lerp(level, target, 1f - math.exp(-dt / (target > level ? 0.8f : 0.35f)));
            if (target <= 0f && level < 0.01f)
            {
                level = 0f; last = double.NaN; silent += dt;
                foreach (var v in voices) if (v.Left > 0f) Stop(v);
                if (silent > LetGo && clips.Count > 0) Free();
                return;
            }
            silent = 0f;
            foreach (var v in voices)
            {
                if (v.Left <= 0f) continue;
                v.Left -= dt; v.Age += dt;
                if (v.Left <= 0f) { Stop(v); continue; }
                Put(v, at, turn);
            }
            if (!(seconds >= last && seconds - last < 2.0)) { last = seconds; return; }   // the first time, or the clock was set
            chorus = BirdSong.Chorus(time);
            if (seconds - last < Tick * (1f - 0.5f * chorus)) return;
            if (!Hoot(birds, at, turn, last, seconds, time, OwlSong.Calm(cloud, time.PrecipMmH, time.Fog, windMs)) && !Skulk(birds, at, turn, last, seconds, time)) Begin(birds, at, turn, last, seconds, time);
            last = seconds;
        }

        /// <summary>One line for the log once the engine has been off for some seconds: who could be heard here.</summary>
        void Tell(in BirdTime time, float cloud, float windMs, double seconds, int squares)
        {
            var kinds = new SortedDictionary<string, int>();
            foreach (var s in near) { string n = BirdRules.Name(s.Species); kinds.TryGetValue(n, out int k); kinds[n] = k + 1; }
            string here = ""; foreach (var kv in kinds) here += $" {kv.Key} {kv.Value},";
            string night = ""; foreach (var o in owls) night += $" {BirdRules.Name(o.Kind)},";
            string skulk = ""; foreach (var h in hidden) skulk += $" {h.Kind},";
            RallyLog.Info(FormattableString.Invariant($"birdsong: listening, level {level:0.00}, sun {time.SunDeg:0}, cloud {cloud:0.0}, rain {time.PrecipMmH:0.0} mm/h, wind {windMs:0.0} m/s, clock {seconds:0.00} after {last:0.00}, birds in hearing {near.Count}:{here} owls within 3 km {owls.Count}:{night} {squares} squares looked at, hidden night singers {hidden.Count}:{skulk}"));
        }

        void Begin(BirdLayer birds, float3 at, quaternion turn, double from, double to, in BirdTime time)
        {
            birds.Singers(at, near);
            near.Sort((a, b) => a.Distance.CompareTo(b.Distance));
            foreach (var s in near)
            {
                if (Sounding >= Most) return;
                var v = BirdSong.Voice(s.Species);
                float every = v.Every / (math.sqrt(math.min(s.Count, 4)) * math.lerp(1f, BirdSong.ChorusRate, v.From > 0 ? chorus : 0f));   // a flock is heard more often, all in the chorus
                if (!BirdSong.Begins(s.Seed, every, BirdSong.Share(s.Species, time), from, to) || Calling(s.Seed)) continue;
                bool song = v.From > 0 && v.Sings(time.Local.Month);
                var kind = BirdSong.SoundOf(s.Species);
                var clip = Take(kind + (song ? "_song" : "_call")) ?? Take(kind + (song ? "_call" : "_song"));
                if (clip == null) continue;
                var bird = s;
                Play(s.Seed, () => birds.Where(bird), v.Range, false, clip, at, turn);
                return;   // one new sound a tick: at most one is read and unpacked in a frame
            }
        }

        /// <summary>The owls of a clear, still night: one at a time, far off, now and then one that answers it.</summary>
        bool Hoot(BirdLayer birds, float3 at, quaternion turn, double from, double to, in BirdTime time, float calm)
        {
            if (calm <= 0f || time.SunDeg > 2f || Sounding >= Most) return false;
            birds.Owls(FloatingOrigin.ToUtm(at), time.Local, owls);
            foreach (var o in owls)
            {
                float share = calm * OwlSong.Hours(o.Kind, time.SunDeg) * OwlSong.Season(o.Kind, Rally.Core.Proj.ToLatLon(o.At).Lat, time.Local), every = OwlSong.Every(o.Kind), range = OwlSong.Range(o.Kind);
                if (!OwlSong.Singing(o.Seed, to, share)) continue;
                for (int k = 0; k < (o.Answers ? 2 : 1); k++)
                {
                    if (!BirdSong.Begins(o.Seed, every, 0.85f, from - 0.45 * k * every, to - 0.45 * k * every) || Calling(o.Seed + (ulong)k)) continue;   // the answer comes half a round later
                    var p = k == 0 ? o.At : o.Answer; float y = o.Y;
                    if (math.distance(FloatingOrigin.ToWorld(p, y), at) >= range) continue;
                    var clip = Take(o.Kind + "_song");
                    if (clip == null) continue;
                    Play(o.Seed + (ulong)k, () => FloatingOrigin.ToWorld(p, y), range, true, clip, at, turn);
                    return true;
                }
            }
            return false;
        }

        /// <summary>The corncrake, the crakes, the reeling and the chattering warblers, the thrush nightingale and the nightjar: from the place each has this night, heard and never seen.</summary>
        bool Skulk(BirdLayer birds, float3 at, quaternion turn, double from, double to, in BirdTime time)
        {
            birds.NightSingers(FloatingOrigin.ToUtm(at), time.Local, hidden);
            if (hidden.Count == 0 || Sounding >= Most) return false;
            int loops = 0; foreach (var v in voices) if (v.Left > 0f && v.Loop) loops++;
            foreach (var h in hidden)
            {
                bool loop = NightSong.Loops(h.Kind);
                float range = NightSong.Range(h.Kind);
                if ((loop && loops >= (Near ? NearMaxLoops : MaxLoops)) || Calling(h.Seed) || math.distance(FloatingOrigin.ToWorld(h.At, h.Y), at) >= range) continue;
                float share = NightSong.Hours(h.Kind, time.SunDeg, time.Local.Month) * NightSong.Season(h.Kind, Rally.Core.Proj.ToLatLon(h.At).Lat, h.SeaM, time.Local);
                if (!NightSong.Singing(h.Kind, h.Seed, to, share, out float left) || (loop ? left < 2f * Ease : !BirdSong.Begins(h.Seed, NightSong.Every(h.Kind), 0.9f, from, to))) continue;
                var clip = Take(h.Kind + "_song");
                if (clip == null) continue;
                return Sing(h, clip, at, turn, loop ? left : 0f);
            }
            return false;
        }

        bool Sing(BirdLayer.NightSinger h, Clip clip, float3 at, quaternion turn, float loopFor)
        {
            Play(h.Seed, () => FloatingOrigin.ToWorld(h.At, h.Y), NightSong.Range(h.Kind), true, clip, at, turn, loopFor);
            return true;
        }

        bool Calling(ulong seed) { foreach (var v in voices) if (v.Left > 0f && v.Seed == seed) return true; return false; }

        void Play(ulong seed, Func<float3> where, float range, bool owl, Clip clip, float3 at, quaternion turn, float loopFor = 0f)
        {
            Voice free = null;
            foreach (var v in voices) if (v.Left <= 0f) { free = v; break; }
            if (free == null)
            {
                var go = new GameObject("bird" + voices.Count);
                go.transform.SetParent(root.transform, false);
                var src = go.AddComponent<AudioSource>();
                src.playOnAwake = false; src.spatialBlend = 1f; src.dopplerLevel = 0f;
                src.rolloffMode = AudioRolloffMode.Linear; src.minDistance = 100f; src.maxDistance = 200f;   // it sits a metre from the ear: no falling off of the engine's own
                voices.Add(free = new Voice { Source = src });
            }
            free.Seed = seed; free.Where = where; free.Range = range; free.Owl = owl;
            free.Source.clip = clip.Audio;
            free.Source.pitch = clip.Speed * (0.98f + 0.04f * BirdRules.Unit(BirdRules.Hash(seed, 3)));   // two of a kind are not the same bird
            free.Loop = free.Source.loop = loopFor > 0f; free.Age = 0f;
            free.Left = free.Loop ? loopFor : clip.Audio.length / free.Source.pitch + 0.1f;
            Put(free, at, turn);
            free.Source.Play();
            if (told.Add(clip.Audio.name)) RallyLog.Info(FormattableString.Invariant($"birdsong: {clip.Audio.name}, {math.distance(where(), at):0} m away"));
        }

        void Put(Voice v, float3 at, quaternion turn)
        {
            var bird = v.Where();
            v.Source.transform.position = at + math.mul(turn, Heard(math.mul(math.conjugate(turn), bird - at)));
            float d = math.distance(bird, at);
            v.Source.volume = Master * level * (v.Loop ? math.saturate(math.min(v.Age, v.Left) / Ease) : 1f) * (v.Owl ? OwlSong.Gain(d, v.Range) : BirdSong.Gain(d, v.Range));
        }

        /// <summary>The direction (1 m, as the listener is turned) a bird is played from: never wholly in one ear.</summary>
        public static float3 Heard(float3 local)
        {
            var d = math.normalizesafe(local, new float3(0f, 0f, 1f));
            float x = 0.85f * d.x;
            return math.normalizesafe(new float3(x, d.y, (d.z < 0f ? -1f : 1f) * math.sqrt(math.max(0f, 1f - x * x - d.y * d.y))), new float3(0f, 0f, 1f));
        }

        Clip Take(string name)
        {
            if (!clips.TryGetValue(name, out var c))
            {
                var data = Load(name);
                if (data != null)
                {
                    if (Clips >= (chorus > 0.5f ? (Near ? NearChorusClips : ChorusClips) : Near ? NearMaxClips : MaxClips)) DropOldest();
                    var x = BirdSong.Decode(data, out int rate);
                    c = new Clip { Audio = AudioClip.Create(name, x.Length, 1, ClipRate, false), Speed = rate / (float)ClipRate };
                    c.Audio.SetData(x, 0);
                }
                clips[name] = c;
            }
            if (c == null) return null;
            c.Used = ++uses;
            return c;
        }

        void DropOldest()
        {
            string old = null;
            foreach (var kv in clips)
                if (kv.Value != null && !Playing(kv.Value.Audio) && (old == null || kv.Value.Used < clips[old].Used)) old = kv.Key;
            if (old == null) return;
            RallyObjects.Destroy(clips[old].Audio);
            clips.Remove(old);
        }

        bool Playing(AudioClip clip) { foreach (var v in voices) if (v.Left > 0f && v.Source.clip == clip) return true; return false; }

        static void Stop(Voice v) { v.Left = 0f; v.Source.Stop(); v.Source.clip = null; v.Where = null; }

        void Free()
        {
            foreach (var c in clips.Values) if (c != null) RallyObjects.Destroy(c.Audio);
            clips.Clear();
        }

        public void Dispose()
        {
            foreach (var v in voices) if (v.Left > 0f) Stop(v);
            Free();
            RallyObjects.Destroy(root);
        }
    }
}
