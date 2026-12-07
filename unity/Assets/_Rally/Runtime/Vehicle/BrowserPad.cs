#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace Rally.Vehicle
{
    /// <summary>
    /// The first gamepad the browser sees, raw (Plugins/WebGL/pad.jslib): what <see cref="WheelInput"/> needs for a wheel
    /// the browser does not map as a standard pad. Outside WebGL there is none (the editor reads gamepads through the
    /// Input System only).
    /// </summary>
    public static class BrowserPad
    {
        public const int MaxAxes = 16, MaxButtons = 32;

#if UNITY_WEBGL && !UNITY_EDITOR
        static readonly float[] raw = new float[4 + MaxAxes + MaxButtons];
        static int lastIndex = -1, lastAxes = -1;
        static string lastId = "";
        [DllImport("__Internal")] static extern int RallyPadRead(float[] output, int max);
        [DllImport("__Internal")] static extern string RallyPadId(int index);
#endif

        /// <summary>The first connected pad; false with none (or outside WebGL). Arrays are reused, sized MaxAxes / MaxButtons.</summary>
        public static bool Read(out string id, out bool standard, float[] axes, out int nAxes, float[] buttons, out int nButtons)
        {
            id = ""; standard = false; nAxes = nButtons = 0;
#if UNITY_WEBGL && !UNITY_EDITOR
            int n = RallyPadRead(raw, raw.Length);
            if (n < 4) return false;
            int index = (int)raw[0];
            standard = raw[1] > 0.5f;
            nAxes = (int)raw[2]; nButtons = (int)raw[3];
            System.Array.Copy(raw, 4, axes, 0, nAxes);
            System.Array.Copy(raw, 4 + nAxes, buttons, 0, nButtons);
            if (index != lastIndex || nAxes != lastAxes) { lastId = RallyPadId(index) ?? ""; lastIndex = index; lastAxes = nAxes; }
            id = lastId;
            return true;
#else
            return false;
#endif
        }
    }
}
