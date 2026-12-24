using Rally.Core;
using Rally.Geo;
using Rally.Vehicle;
using UnityEngine;

namespace Rally.Gameplay
{
    /// <summary>
    /// Holding the speed (Vehicle/SpeedHold, owner 2026-12-24): what the player hears of it. The LOG names the speed; and who keeps a finger on the touch GAS at a steady
    /// speed for a while is told once that two taps hold it (localStorage <c>rally.holdHint</c>).
    /// </summary>
    public sealed partial class GameController
    {
        const float SteadyS = 8f, SteadyKmh = 4f;
        float holdSaid, steadyKmh, steadyFor;
        bool? holdTold;

        void HoldHint(in CarState s)
        {
            float kmh = car.Hold.Kmh;
            if (kmh != holdSaid)
            {
                RallyLog.Info(kmh > 0f ? System.FormattableString.Invariant($"speed: held at {kmh:0} km/h") : "speed: no longer held");
                if (kmh > 0f && holdTold != true) { holdTold = true; BrowserDom.LocalSet("rally.holdHint", "1"); }
                holdSaid = kmh;
            }
            holdTold ??= BrowserDom.LocalGet("rally.holdHint") == "1";
            if (holdTold == true || !TouchInput.Throttle || flow.Phase != Phase.Racing || Mathf.Abs(s.SpeedKmh - steadyKmh) > SteadyKmh || s.SpeedKmh < 30f) { steadyKmh = s.SpeedKmh; steadyFor = 0f; return; }
            steadyFor += Time.deltaTime;
            if (steadyFor < SteadyS) return;
            holdTold = true;
            BrowserDom.LocalSet("rally.holdHint", "1");
            Say("TAP GAS TWICE TO HOLD THE SPEED", 5f);
        }
    }
}
