#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace Rally.Vehicle
{
    /// <summary>
    /// Force feedback for the Logitech G923 (PlayStation/PC) through WebHID (Plugins/WebGL/ffb.jslib; Core/WheelForceModel makes the
    /// forces, GameController.WheelForce drives it). Chrome and Edge on a desktop only; elsewhere, and outside WebGL, there is none:
    /// <see cref="Current"/> is <see cref="State.Unsupported"/> and every call does nothing.
    /// </summary>
    public static class BrowserWheelForce
    {
        /// <summary>ffb.jslib's states.</summary>
        public enum State { Unsupported = 0, NoWheel = 1, Choosing = 2, Connected = 3, SwitchedMode = 4, OpenFailed = 5 }

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] static extern void RallyFfbInit();
        [DllImport("__Internal")] static extern int RallyFfbState();
        [DllImport("__Internal")] static extern int RallyFfbProduct();
        [DllImport("__Internal")] static extern void RallyFfbConnect();
        [DllImport("__Internal")] static extern void RallyFfbSet(float spring, float force);
        [DllImport("__Internal")] static extern void RallyFfbSafe(float spring);

        /// <summary>Starts listening; a wheel granted on an earlier visit is opened at once.</summary>
        public static void Init() => RallyFfbInit();
        public static State Current => (State)RallyFfbState();
        /// <summary>The open wheel's USB product id (0xc266 PC mode, 0xc267 PlayStation mode), 0 with none.</summary>
        public static int Product => RallyFfbProduct();
        /// <summary>CONNECT WHEEL FORCE: the browser's device chooser (on this click, or the next one if the browser wants a fresh gesture).</summary>
        public static void Connect() => RallyFfbConnect();
        /// <summary>The wheel's centring spring (0..1) and a constant force (−1..1, + pulls right); sent on change, rate-limited.</summary>
        public static void Set(float spring, float force) => RallyFfbSet(spring, force);
        /// <summary>Stop all forces now and leave <paramref name="spring"/> on (also what a hidden tab or closing the page leaves).</summary>
        public static void Safe(float spring) => RallyFfbSafe(spring);
#else
        public static void Init() { }
        public static State Current => State.Unsupported;
        public static int Product => 0;
        public static void Connect() { }
        public static void Set(float spring, float force) { }
        public static void Safe(float spring) { }
#endif
    }
}
