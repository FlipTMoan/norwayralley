using Rally.Core;
using Rally.Geo;
using Rally.Vehicle;
using UnityEngine;

namespace Rally.Gameplay
{
    /// <summary>
    /// SETTINGS > STEERING: BUTTONS / TILT (owner 2026-12-13, tasks/plan_20261213_tilt_steering.md). Offered only on a touch
    /// screen whose motion sensor has answered (or that asks for motion access, iOS). TILT is the default on phones and tablets (owner 2026-12-24). Saved in localStorage <c>rally.steer</c>;
    /// <c>&amp;steer=tilt|buttons</c> sets it for this visit (read, never written; a change in SETTINGS drops it). With TILT the
    /// phone's roll (Plugins/WebGL/tilt.jslib → Vehicle/BrowserTilt → Core/TiltSteer) feeds <see cref="TouchInput.TiltSteer"/>,
    /// which the car adds to its steer like a gamepad stick; the HUD shows big BRAKE (left) and GAS (right) circles instead of
    /// the arrows (Hud.uss .tilt). Neutral is how the phone is held at GO, and a tap on the speedometer centres it again.
    /// Motion access refused, or no reading at all within 3 s: the buttons instead, said in the LOG, until a reading comes.
    /// </summary>
    public sealed partial class GameController
    {
        const float TiltStaleSeconds = 3f;
        readonly TiltSteer tiltSteer = new TiltSteer();
        bool steerTilt, tiltAskSaid, tiltLost;
        float tiltStale, tiltWait;

        /// <summary>TILT can be offered here: a touch screen with a motion sensor.</summary>
        static bool TiltAvailable => BrowserDom.TouchUi() && BrowserTilt.Supported();
        /// <summary>TILT is chosen and this is a touch screen (the sensor may still be waiting for access, but is not known to be missing).</summary>
        bool TiltActive => steerTilt && !tiltLost && BrowserDom.TouchUi();

        /// <summary>WireSettings: the stored choice, a link's &amp;steer=, the race start and the speedometer tap.</summary>
        void WireTilt()
        {
            BrowserTilt.Supported();   // starts listening (no permission needed outside iOS), so SETTINGS can offer TILT at once
            steerTilt = TiltSteer.FromQuery(BrowserDom.UrlParams()) ?? TiltSteer.Parse(BrowserDom.LocalGet("rally.steer"), PhoneOf(UserAgent(), BrowserDom.TouchUi()) != null);
            if (steerTilt && BrowserDom.TouchUi()) { BrowserTilt.Want(); RallyLog.Info("steering: TILT"); }
            flow.PhaseChanged += p => { if (p == Phase.Racing) tiltSteer.Recentre(); };   // straight ahead = how the phone is held at GO
            Hud.SpeedoTapped += () =>
            {
                if (!TiltActive || OnStartScreen) return;
                tiltSteer.Recentre();
                Say("TILT STEERING CENTRED", 1.5f);
                RallyLog.Info("steering: tilt centred (tap on the speedometer)");
            };
        }

        void StepSteer()
        {
            steerTilt = !steerTilt;
            BrowserDom.LocalSet("rally.steer", TiltSteer.ToStored(steerTilt));
            BrowserDom.UrlReplace(ShareLinks.Without(BrowserDom.UrlParams(), "steer"));   // a link's steer= no longer holds
            tiltStale = 0f; tiltAskSaid = tiltLost = false;
            tiltSteer.Recentre();
            if (steerTilt) BrowserTilt.Want();   // iOS: motion access is asked on the next tap
            RallyLog.Info($"steering: {TiltSteer.Name(steerTilt)} (settings)");
        }

        /// <summary>Every frame: the sensor into the car's steer, the HUD layout, and the fallback to BUTTONS.</summary>
        void UpdateTilt()
        {
            if (tiltLost && steerTilt && BrowserTilt.Read(out _, out _, out _, out float came) == BrowserTilt.State.Listening && came >= 0f)
            {
                tiltLost = false; tiltStale = 0f;   // a slow start, or access given after all
                tiltSteer.Recentre();
                RallyLog.Info("steering: TILT - the motion sensor answers now");
            }
            bool active = TiltActive;
            if (Hud != null) Hud.TiltMode = active;
            if (!active) { TouchInput.TiltSteer = 0f; return; }
            var state = BrowserTilt.Read(out float beta, out float gamma, out float angle, out float age);
            // A reading of any age counts: a phone held still may send only changes (Chrome's emulation does).
            bool fresh = state == BrowserTilt.State.Listening && age >= 0f;
            tiltWait = state == BrowserTilt.State.WaitingForTap ? tiltWait + Time.unscaledDeltaTime : 0f;
            if (tiltWait > 3f && !tiltAskSaid)   // not at once: Chrome has requestPermission too, and its first reading may come seconds later while the game loads
            {
                tiltAskSaid = true;
                RallyLog.Info("steering: TILT - tap the screen once to allow motion access");
            }
            if (state == BrowserTilt.State.Denied) { TiltFallback("motion access was refused", "NO MOTION ACCESS: STEER WITH THE BUTTONS"); return; }
            tiltStale = fresh || state == BrowserTilt.State.WaitingForTap ? 0f : tiltStale + Mathf.Min(Time.unscaledDeltaTime, 0.1f);   // a long frame while loading is not the sensor's silence
            if (tiltStale > TiltStaleSeconds) { TiltFallback($"no reading from the motion sensor in {TiltStaleSeconds:0} s", "NO MOTION SENSOR: STEER WITH THE BUTTONS"); return; }
            TouchInput.TiltSteer = fresh ? tiltSteer.Update(TiltSteer.RollDeg(beta, gamma, angle), Time.unscaledDeltaTime) : 0f;
        }

        /// <summary>The steer buttons until a reading comes (the choice stays), said in the LOG and on the status line.</summary>
        void TiltFallback(string why, string say)
        {
            tiltLost = true;
            Hud.TiltMode = false;
            TouchInput.TiltSteer = 0f;
            RallyLog.Warn($"steering: TILT off, back to BUTTONS - {why}");
            Say(say, 3f);
        }

        /// <summary>The debug window's tilt line (empty with BUTTONS): sensor state, roll, neutral and the steer it gives.</summary>
        string TiltDebug()
        {
            if (!TiltActive) return "";
            var state = BrowserTilt.Read(out float beta, out float gamma, out float angle, out float age);
            return System.FormattableString.Invariant(
                $"tilt {state}   beta {beta:0.0}° gamma {gamma:0.0}° screen {angle:0}°   roll {TiltSteer.RollDeg(beta, gamma, angle):0.0}° neutral {tiltSteer.Neutral:0.0}°   steer {TouchInput.TiltSteer:0.00}   age {age:0.00} s\n");
        }

        /// <summary>RefreshSettings: the STEERING row, shown only where TILT can work.</summary>
        void ShowSteerSetting()
        {
            Hud.SetSettingShown("steerBtn", TiltAvailable || steerTilt && BrowserDom.TouchUi());
            Hud.SetSetting("steerBtn", $"STEERING: {TiltSteer.Name(steerTilt)}", steerTilt && tiltLost
                ? "no motion access: the arrow buttons steer. iPhone: close this tab, open the game again and tap ALLOW when it asks"
                : steerTilt
                ? "tilt the phone like a wheel; held at GO = straight ahead, a tap on the speedometer centres it; big BRAKE left, GAS right"
                : "the arrow buttons; TILT steers by tilting the phone");
        }
    }
}
