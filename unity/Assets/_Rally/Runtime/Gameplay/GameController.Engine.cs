using Rally.Core;
using Rally.Geo;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Rally.Gameplay
{
    /// <summary>
    /// STOP ENGINE / START ENGINE (owner 2026-12-25; Vehicle/EngineSwitch decides, the car's drift button is the switch while it stands): the
    /// button's word, the view that stays turned while the engine is off, and what the status line says.
    /// </summary>
    public sealed partial class GameController
    {
        bool engineWasOff, engineTold;
        float standing;

        /// <summary>Every frame with a car, after the speed's row of the HUD.</summary>
        void UpdateEngineSwitch()
        {
            bool off = car.EngineOff, ignition = flow.Phase == Phase.Racing && car.Engine.IsIgnition;
            if (Rig != null) Rig.StickyLook = off;
            Hud?.DriftButton(!ignition ? 0 : off ? 2 : 1);
            if (off != engineWasOff)
            {
                engineWasOff = off; engineTold = true;
                Say(off ? "ENGINE OFF - DRAG TO LOOK AROUND" : "ENGINE ON", off ? 4f : 1.5f);
                RallyLog.Info(off ? "engine: stopped by the player" : "engine: started");
            }
            // Without a touch screen no button says it: once a visit, after some seconds of standing, never over another message (the bun at Espa).
            standing = ignition && !off ? standing + Time.deltaTime : 0f;
            if (engineTold || standing < 3f || Time.time < transientUntil || BrowserDom.TouchUi()) return;
            engineTold = true;
            Say((Gamepad.current != null ? "B" : "SHIFT") + " STOPS THE ENGINE", 4f);
        }
    }
}
