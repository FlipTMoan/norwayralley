using System;
using System.Collections.Generic;
using Rally.Core;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.World
{
    /// <summary>Plays the loudest few of the things outside, each from its own side.</summary>
    public sealed class OutsideChoir : IDisposable
    {
        const float Master = 0.9f;
        const int Rate = 44100;   // see BirdChoir.ClipRate: the web plays a directional source at the clip's rate / 44100; so every clip says 44100 and its own rate goes into the pitch
        const float LetGo = 20f;   // s of silence after which the sounds leave the memory
        float silent;

        sealed class Voice { public AudioSource Near, Far; public OutsideKind Kind; public ulong Id; public bool Live; public float Level; }

        readonly GameObject root = new GameObject("outside-sound");
        readonly List<Voice> voices = new List<Voice>();
        readonly AudioClip[] near = new AudioClip[Enum.GetValues(typeof(OutsideKind)).Length], far = new AudioClip[Enum.GetValues(typeof(OutsideKind)).Length];
        readonly bool[] told = new bool[Enum.GetValues(typeof(OutsideKind)).Length];
        /// <summary>Things heard at once (fewer on a phone).</summary>
        public int Voices = 4;
        /// <summary>How many are heard now.</summary>
        public int Playing { get; private set; }

        AudioClip Clip(OutsideKind kind, bool distant)
        {
            var set = distant ? far : near;
            if (set[(int)kind] != null) return set[(int)kind];
            var x = OutsideSound.Loop(kind, distant);
            var c = AudioClip.Create(kind + (distant ? "-far" : "-near"), x.Length, 1, Rate, false); c.SetData(x, 0);
            return set[(int)kind] = c;
        }

        /// <summary>Every frame. <paramref name="things"/> is sorted here; <paramref name="ear"/> 0..1 (0 when muted); <paramref name="at"/> and <paramref name="turn"/>: the listener.</summary>
        public void Update(List<OutsideVoice> things, float ear, float3 at, quaternion turn, float dt)
        {
            if (ear <= 0.001f) things.Clear();
            silent = ear <= 0.001f ? silent + dt : 0f;
            if (silent > LetGo) { if (voices.Count > 0) Free(); return; }
            for (int i = things.Count - 1; i >= 0; i--) if (things[i].Level < 0.003f) things.RemoveAt(i);
            things.Sort((a, b) => b.Level.CompareTo(a.Level));
            int most = math.min(Voices, things.Count);
            foreach (var v in voices) { bool kept = false; for (int k = 0; k < most && v.Live; k++) if (things[k].Id == v.Id && things[k].Kind == v.Kind) kept = true; v.Live = kept; }
            float follow = 1f - math.exp(-dt / 0.12f);
            Playing = 0;
            for (int k = 0; k < most; k++)
            {
                var h = things[k]; Voice v = null;
                foreach (var x in voices) if (x.Live && x.Id == h.Id && x.Kind == h.Kind) { v = x; break; }
                if (v == null)
                {
                    foreach (var x in voices) if (!x.Live && x.Level <= 0f && x.Kind == h.Kind) { v = x; break; }
                    if (v == null) { if (voices.Count >= 4 * Voices) continue; voices.Add(v = new Voice { Kind = h.Kind, Near = Source(Clip(h.Kind, false)), Far = Source(Clip(h.Kind, true)) }); }
                    v.Id = h.Id; v.Live = true; v.Level = 0f;
                    if (!told[(int)h.Kind]) { told[(int)h.Kind] = true; RallyLog.Info(FormattableString.Invariant($"outside: {h.Kind} heard, {math.distance(h.At, at):0} m away, level {h.Level * ear:0.00}")); }
                }
                v.Level = math.lerp(v.Level, h.Level * ear, follow);
                var where = at + math.mul(turn, BirdChoir.Heard(math.mul(math.conjugate(turn), h.At - at)));
                Set(v.Near, v.Level * math.sqrt(math.saturate(h.Bright)), h.Pitch * OutsideSound.Rate(h.Kind, false) / Rate, where); Set(v.Far, v.Level * math.sqrt(1f - math.saturate(h.Bright)), h.Pitch * OutsideSound.Rate(h.Kind, true) / Rate, where);
                Playing++;
            }
            foreach (var v in voices)
            {
                if (v.Live) continue;
                v.Level *= 1f - follow;
                if (v.Level < 0.002f) { v.Level = 0f; if (v.Near.isPlaying) v.Near.Stop(); if (v.Far.isPlaying) v.Far.Stop(); }
                else { v.Near.volume = math.min(v.Near.volume, v.Level); v.Far.volume = math.min(v.Far.volume, v.Level); }
            }
        }

        static void Set(AudioSource s, float volume, float pitch, float3 at)
        {
            s.transform.position = at; s.volume = Master * volume; s.pitch = pitch;
            if (!s.isPlaying && volume > 0.002f) { s.time = UnityEngine.Random.value * (s.clip.length - 0.1f); s.Play(); }
        }

        AudioSource Source(AudioClip clip)
        {
            var go = new GameObject(clip.name); go.transform.SetParent(root.transform, false);
            var s = go.AddComponent<AudioSource>();
            s.clip = clip; s.loop = true; s.playOnAwake = false; s.spatialBlend = 1f; s.dopplerLevel = 0f; s.volume = 0f;
            s.rolloffMode = AudioRolloffMode.Linear; s.minDistance = 100f; s.maxDistance = 200f;   // it sits a metre from the ear, as the birds do
            return s;
        }

        /// <summary>Driving again for a while: the voices and their loops leave the memory; the next stop makes them anew.</summary>
        void Free()
        {
            foreach (var v in voices) { UnityEngine.Object.Destroy(v.Near.gameObject); UnityEngine.Object.Destroy(v.Far.gameObject); }
            voices.Clear(); Playing = 0;
            for (int k = 0; k < near.Length; k++) { if (near[k] != null) UnityEngine.Object.Destroy(near[k]); if (far[k] != null) UnityEngine.Object.Destroy(far[k]); near[k] = far[k] = null; }
        }

        public void Dispose()
        {
            Free();
            if (root != null) UnityEngine.Object.Destroy(root);
        }
    }
}
