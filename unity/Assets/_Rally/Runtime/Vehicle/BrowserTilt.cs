#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace Rally.Vehicle
{
    /// <summary>
    /// The phone's orientation sensor (Plugins/WebGL/tilt.jslib) for tilt steering (Core/TiltSteer, GameController.Tilt).
    /// Outside WebGL there is no sensor: <see cref="Supported"/> is false and nothing is read.
    /// </summary>
    public static class BrowserTilt
    {
        public enum State { Idle = 0, WaitingForTap = 1, Listening = 2, Denied = 3 }   // tilt.jslib returns 1..3

#if UNITY_WEBGL && !UNITY_EDITOR
        static readonly float[] raw = new float[4];
        [DllImport("__Internal")] static extern int RallyTiltSupported();
        [DllImport("__Internal")] static extern void RallyTiltWant();
        [DllImport("__Internal")] static extern int RallyTiltRead(float[] output);

        /// <summary>The sensor has sent a reading, or the browser asks for permission first (iOS).</summary>
        public static bool Supported() => RallyTiltSupported() != 0;
        /// <summary>TILT is wanted: listen, and on iOS ask for permission on the next tap.</summary>
        public static void Want() => RallyTiltWant();
        /// <summary>The latest reading: beta, gamma (degrees), the screen's rotation (degrees), its age in seconds (−1 none).</summary>
        public static State Read(out float beta, out float gamma, out float screenAngle, out float age)
        {
            var s = (State)RallyTiltRead(raw);
            beta = raw[0]; gamma = raw[1]; screenAngle = raw[2]; age = raw[3];
            return s;
        }
#else
        public static bool Supported() => false;
        public static void Want() { }
        public static State Read(out float beta, out float gamma, out float screenAngle, out float age)
        {
            beta = gamma = screenAngle = 0f; age = -1f;
            return State.Idle;
        }
#endif
    }
}
