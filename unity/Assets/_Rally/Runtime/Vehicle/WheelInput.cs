using System;
using UnityEngine;

namespace Rally.Vehicle
{
    /// <summary>
    /// Steering wheels (Logitech G923, G29 …) the browser does not map as a standard gamepad: axis 0 is the wheel, the
    /// pedals are learnt once (the game asks for GAS, then BRAKE, and notes which axis moved and which way) and kept per
    /// device id in localStorage under the JS game's key, so the two versions share what was learnt. P learns them again.
    /// A port of legacy-js/src/wheel.js (keep the two alike); standard-mapped pads (the Xbox G923, gamepads) are left to
    /// the Input System's <c>Gamepad</c> in <see cref="CarController"/>.
    /// </summary>
    public sealed class WheelInput
    {
        public const string StoragePrefix = "rally.wheel.";
        /// <summary>Wheel turn (as a fraction of the axis) that gives full steering: 0.4 ≈ 180° of a 900° wheel.</summary>
        public const float FullLock = 0.4f;
        const float Travel = 1.2f;    // of the axis' 2.0 range a pedal must move from rest to count as floored while learning
        const float Released = 0.2f;  // pedal value under which the GAS counts as let go between the two steps
        /// <summary>Logitech button order (Windows and Linux): 0 cross, 1 square, 2 circle, 3 triangle, 4 right paddle, 5 left paddle.</summary>
        static readonly int[] HandbrakeButtons = { 0, 1 }, JumpButtons = { 3 }, UpButtons = { 4 }, DownButtons = { 5 };

        public struct Output
        {
            public float Steer, Throttle, Brake;   // steer +1 right
            public bool Handbrake, Jump, ShiftUp, ShiftDown;
            public string Prompt;                  // while the pedals are being learnt, "" otherwise
        }

        [Serializable] public class Pedal { public int axis; public int dir; }
        [Serializable] public class Calibration { public Pedal throttle, brake; }

        readonly Func<string, string> load;
        readonly Action<string, string> save;
        string id;
        Calibration cal;
        bool[] woken = new bool[0];
        bool jumpHeld, upHeld, downHeld;
        // learning
        enum Step { None, Throttle, Wait, Brake }
        Step step;
        float[] rest = new float[0];
        Pedal foundThrottle;

        public WheelInput(Func<string, string> load, Action<string, string> save) { this.load = load; this.save = save; }

        public Calibration Learnt => cal;

        public void Relearn() { cal = null; step = Step.None; }

        void Load(string padId)
        {
            id = padId; woken = new bool[0]; step = Step.None; jumpHeld = upHeld = downHeld = false;
            cal = null;
            try
            {
                var json = load?.Invoke(StoragePrefix + padId);
                if (!string.IsNullOrEmpty(json) && json != "null")
                {
                    var c = JsonUtility.FromJson<Calibration>(json);
                    if (c?.throttle != null && c.brake != null && c.throttle.axis > 0 && c.brake.axis > 0) cal = c;
                }
            }
            catch (Exception) { cal = null; }
        }

        /// <summary>A pedal from its learnt axis: 0 released … 1 floored. An axis still at exactly 0 has not been touched
        /// (Chrome reports untouched pedals as 0, the middle of their range) and counts as released.</summary>
        public static float PedalValue(float[] axes, int n, Pedal p, bool[] woken)
        {
            if (p == null || p.axis >= n) return 0f;
            float v = axes[p.axis];
            if ((p.axis >= woken.Length || !woken[p.axis]) && v == 0f) return 0f;
            return Mathf.Clamp01((1f + v * p.dir) * 0.5f);
        }

        static bool Any(int[] list, float[] buttons, int n)
        {
            foreach (int i in list) if (i < n && buttons[i] > 0.5f) return true;
            return false;
        }

        static bool Edge(ref bool held, bool down) { bool e = down && !held; held = down; return e; }

        /// <summary>One frame of a non-standard pad: its id, its first <paramref name="nAxes"/> axes and <paramref name="nButtons"/> button values.</summary>
        public Output Update(string padId, float[] axes, int nAxes, float[] buttons, int nButtons)
        {
            var o = new Output { Prompt = "" };
            if (padId != id) Load(padId);
            if (woken.Length < nAxes) Array.Resize(ref woken, nAxes);
            for (int i = 0; i < nAxes; i++) if (axes[i] != 0f) woken[i] = true;
            o.Steer = nAxes > 0 ? Mathf.Clamp(axes[0] / FullLock, -1f, 1f) : 0f;
            o.Handbrake = Any(HandbrakeButtons, buttons, nButtons);
            o.Jump = Edge(ref jumpHeld, Any(JumpButtons, buttons, nButtons));
            o.ShiftUp = Edge(ref upHeld, Any(UpButtons, buttons, nButtons));
            o.ShiftDown = Edge(ref downHeld, Any(DownButtons, buttons, nButtons));
            if (cal != null)
            {
                o.Throttle = PedalValue(axes, nAxes, cal.throttle, woken);
                o.Brake = PedalValue(axes, nAxes, cal.brake, woken);
                return o;
            }
            // Learning: GAS first, then BRAKE. Pedals rest at one end of their axis and run to the other. An axis that still
            // reads an untouched 0 takes the first value it moves to as its rest (the pedal starts from rest), so a pedal
            // counts as pressed once it has travelled most of the range (Travel) from there; its direction is that way.
            if (step == Step.None) { step = Step.Throttle; Snapshot(axes, nAxes); }
            if (step == Step.Wait)
            {
                if (PedalValue(axes, nAxes, foundThrottle, woken) < Released) { step = Step.Brake; Snapshot(axes, nAxes); }
                else { o.Prompt = "WHEEL: release the GAS pedal"; return o; }
            }
            int best = -1; float move = Travel;
            for (int i = 1; i < nAxes; i++)
            {
                if (i >= rest.Length) continue;
                if (rest[i] == 0f && axes[i] != 0f) rest[i] = axes[i];
                if (step == Step.Brake && i == foundThrottle.axis) continue;
                float d = Mathf.Abs(axes[i] - rest[i]);
                if (d > move) { move = d; best = i; }
            }
            if (best > 0)
            {
                var pedal = new Pedal { axis = best, dir = axes[best] > rest[best] ? 1 : -1 };
                if (step == Step.Throttle) { foundThrottle = pedal; step = Step.Wait; o.Prompt = "WHEEL: release the GAS pedal"; return o; }
                cal = new Calibration { throttle = foundThrottle, brake = pedal };
                try { save?.Invoke(StoragePrefix + id, JsonUtility.ToJson(cal)); } catch (Exception) { /* learnt for this visit only */ }
                step = Step.None;
                o.Prompt = "WHEEL: pedals learnt (P learns them again)";
                return o;
            }
            o.Prompt = step == Step.Brake ? "WHEEL: press the BRAKE pedal fully" : "WHEEL: press the GAS pedal fully";
            return o;
        }

        void Snapshot(float[] axes, int n)
        {
            if (rest.Length < n) rest = new float[n];
            Array.Copy(axes, rest, n);
        }
    }
}
