using System;
using Rally.Core;
using Rally.Geo;
using Rally.Vehicle;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Gameplay
{
    /// <summary>
    /// Steering-wheel force feedback and recentring (owner 2026-12-13, tasks/plan_20261213_wheel_force.md): SETTINGS > CONTROLS >
    /// WHEEL FORCE: OFF / LIGHT / NORMAL (default) / STRONG, saved in localStorage <c>rally.wheelforce</c> (a device preference, not in
    /// links), and CONNECT WHEEL FORCE while no wheel is granted (the browser's device chooser; Chrome / Edge on a computer, WebHID).
    /// Both rows show only where they can work: WebHID exists, or the Gamepad API has seen a wheel (then the note says which browser).
    /// Every frame the car's state (speed, the front tyres' slip angle as CarSim works it out, the surface, wall hits, landings and a
    /// front wheel's sudden compression on a kerb) goes through Core/WheelForceModel, and its spring and constant force to the wheel
    /// (Vehicle/BrowserWheelForce → Plugins/WebGL/ffb.jslib). Paused (Help, SETTINGS), or OFF: all forces stop at once and a moderate
    /// spring stays on (OFF: the spring off too); a hidden tab and closing the page do the same in the page itself. The car's physics
    /// are not touched.
    /// </summary>
    public sealed partial class GameController
    {
        readonly WheelForceModel wheelForce = new WheelForceModel();
        WheelForceLevel wheelForceLevel = WheelForceLevel.Normal;
        BrowserWheelForce.State ffbState = BrowserWheelForce.State.Unsupported;
        bool ffbHeld;   // the last frame sent "stop, safe spring" (paused, OFF, no car): sent once until driving resumes
        bool ffbWasAirborne;
        int ffbResets = -1;
        float2 ffbFrontComp;

        /// <summary>WireSettings: the stored level, and the page starts listening for a granted wheel.</summary>
        void WireWheelForce()
        {
            wheelForceLevel = WheelForceModel.Parse(BrowserDom.LocalGet("rally.wheelforce"));
            BrowserWheelForce.Init();
            ffbState = BrowserWheelForce.Current;
            flow.PhaseChanged += p => { if (p == Phase.Countdown || p == Phase.Loading) wheelForce.Reset(); };   // straight again for the start
        }

        void StepWheelForce(int dir)
        {
            wheelForceLevel = WheelForceModel.Next(wheelForceLevel, dir);
            BrowserDom.LocalSet("rally.wheelforce", WheelForceModel.ToStored(wheelForceLevel));
            ffbHeld = false;
            RallyLog.Info($"wheel force: {WheelForceModel.Name(wheelForceLevel)} (settings)");
        }

        void ConnectWheelForce()
        {
            RallyLog.Info("wheel force: opening the browser's device chooser");
            BrowserWheelForce.Connect();
        }

        /// <summary>Every frame: the wheel's state, and the forces for this frame.</summary>
        void UpdateWheelForce()
        {
            var st = BrowserWheelForce.Current;
            if (st != ffbState)
            {
                ffbState = st;
                ffbHeld = false;
                RallyLog.Info($"wheel force: {st}{(st == BrowserWheelForce.State.Connected ? $" (046d:{BrowserWheelForce.Product:x4}), {WheelForceModel.Name(wheelForceLevel)}" : "")}");
                if (Hud != null && Hud.SettingsVisible) RefreshSettings();
            }
            if (st != BrowserWheelForce.State.Connected) return;
            if (wheelForceLevel == WheelForceLevel.Off || Time.timeScale == 0f)
            {
                // OFF: nothing from the game (the spring off too). Paused: everything stops, the wheel is held gently straight.
                if (!ffbHeld) BrowserWheelForce.Safe(wheelForceLevel == WheelForceLevel.Off ? 0f : WheelForceModel.SafeSpring);
                ffbHeld = true;
                wheelForce.Reset();
                return;
            }
            ffbHeld = false;
            var input = new WheelForceInput();
            if (car != null)
            {
                ref var s = ref car.State;
                if (s.Resets != ffbResets) { ffbResets = s.Resets; wheelForce.Reset(); }
                input.Driving = flow.Phase == Phase.Racing;
                input.Speed = s.Speed;
                // The fronts' slip angle exactly as CarSim's two-axle model has it (forward only; reversing has no aligning pull here).
                input.FrontSlip = s.VF > 1f ? math.atan2(s.VR + car.Spec.FrontAxle * s.YawVel, s.VF) - s.SteerAngle : 0f;
                input.Surface = s.SurfaceKind;
                input.Airborne = !s.Grounded;
                // Knocks: a wall (m/s into it), a landing (on touching down), a kerb or pothole under one front wheel (compression jump).
                float2 comp = s.WheelCompression.xy;
                float2 rise = comp - ffbFrontComp;
                ffbFrontComp = comp;
                float kerb = math.saturate((math.cmax(rise) - 0.04f) * 5f);
                float landing = ffbWasAirborne && s.Grounded ? s.LandingImpact : 0f;
                ffbWasAirborne = !s.Grounded;
                float knock = math.max(math.saturate(s.Crash / 12f), math.max(landing * 0.8f, kerb));
                input.Jolt = rise.x >= rise.y ? -knock : knock;   // the side that was hit kicks first (front-left: to the left)
            }
            var o = wheelForce.Step(input, wheelForceLevel, Time.deltaTime);
            BrowserWheelForce.Set(o.Spring, o.Force);
        }

        /// <summary>RefreshSettings: the WHEEL FORCE and CONNECT WHEEL FORCE rows.</summary>
        void ShowWheelForceSetting()
        {
            var st = BrowserWheelForce.Current;
            bool hid = st != BrowserWheelForce.State.Unsupported, connected = st == BrowserWheelForce.State.Connected;
            Hud.SetSettingShown("wheelForceBtn", hid || car != null && car.WheelSeen);
            Hud.SetSettingShown("wheelConnectBtn", hid && !connected);
            int cap = Mathf.RoundToInt(WheelForceModel.ForceCap(wheelForceLevel) * 100f);
            string note = !hid ? "force feedback needs Chrome or Edge on a computer (WebHID)"
                : wheelForceLevel == WheelForceLevel.Off ? "the game sends no forces to the wheel"
                : (connected ? $"G923 connected: " : "connect the wheel below first; then ")
                  + $"it centres firmer with speed, pulls back in bends, goes light in a slide, shakes on gravel (at most {cap} % of its force)";
            Hud.SetSetting("wheelForceBtn", $"WHEEL FORCE: {WheelForceModel.Name(wheelForceLevel)}", note);
            switch (st)
            {
                case BrowserWheelForce.State.Choosing:
                    Hud.SetSetting("wheelConnectBtn", "CONNECT WHEEL FORCE", "pick the G923 in the browser's list (if no list opened, click once more)"); break;
                case BrowserWheelForce.State.SwitchedMode:
                    Hud.SetSetting("wheelConnectBtn", "CONNECT WHEEL FORCE AGAIN", "the wheel switched from its PlayStation mode to its PC mode: press once more and pick it again (P may need to learn the pedals again)"); break;
                case BrowserWheelForce.State.OpenFailed:
                    Hud.SetSetting("wheelConnectBtn", "CONNECT WHEEL FORCE", "the browser could not open the wheel (another program using it?): press to try again"); break;
                default:
                    Hud.SetSetting("wheelConnectBtn", "CONNECT WHEEL FORCE", "Logitech G923 (PlayStation/PC): opens the browser's list once; the game remembers it on this computer"); break;
            }
        }
    }
}
