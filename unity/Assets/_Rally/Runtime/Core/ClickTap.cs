using Unity.Mathematics;

namespace Rally.Core
{
    /// <summary>
    /// A click or tap on the view: a press that is let go soon and near where it began. Anything longer or farther is a drag (the camera's) or a
    /// held finger. One slot per finger, slot 0 the mouse. Pure (AnimalPickTests).
    /// </summary>
    public sealed class ClickTap
    {
        public const float MaxSeconds = 0.4f;
        /// <summary>How far a press may move, as a share of the screen's shorter side.</summary>
        public const float MouseSlip = 0.015f, TouchSlip = 0.04f;

        struct Press { public bool Down; public float2 At; public double T; }
        readonly Press[] presses = new Press[11];

        public void Down(int slot, float2 at, double t, bool onView) => presses[slot] = new Press { Down = onView, At = at, T = t };

        /// <summary>True when the press of a slot, let go at a point, was a click on the view.</summary>
        public bool Up(int slot, float2 at, double t, float shorterSide)
        {
            var p = presses[slot];
            presses[slot].Down = false;
            return p.Down && t - p.T <= MaxSeconds && math.distance(p.At, at) <= (slot == 0 ? MouseSlip : TouchSlip) * shorterSide;
        }
    }
}
