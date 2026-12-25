using System.Collections.Generic;

namespace Rally.Gameplay
{
    /// <summary>The player's input as the welcome card explains it.</summary>
    public enum InputKind : byte { Keyboard, Gamepad, Wheel, Touch }

    /// <summary>
    /// The first-drive welcome card (owner 2026-12-10, after coastlinedrive.com): the goal and the controls for the player's
    /// input, once per browser (localStorage <see cref="StorageKey"/>), at the first countdown; HELP opens it again. Pure
    /// decisions and text; the HUD draws it (HudController.ShowWelcome) and the game pauses under it like under the help.
    /// </summary>
    public static class WelcomeCard
    {
        public const string StorageKey = "rally.welcomed";

        public const string Goal = "Drive real Norwegian roads, built from the map. On a stage the clock runs to the finish: the yellow "
            + "arrow on the road shows the way, the box top right calls the next bend. Off-road driving, moose, red lights and speed "
            + "cameras cost seconds - the round sign by the speed is the limit where you are.";

        /// <summary>The goal, with a line on LEARNER when it is on (on for a new player, owner 2026-12-15).</summary>
        public static string GoalFor(bool learner) => learner
            ? Goal + " LEARNER is on (the red L top left): the car is kept on the roads and nothing adds seconds. Click or tap the L to drive without it."
            : Goal;

        /// <summary>Shown at the first countdown of a browser that has not seen it (<paramref name="stored"/> = the localStorage value).</summary>
        public static bool ShouldShow(string stored, Phase phase) => phase == Phase.Countdown && string.IsNullOrEmpty(stored);

        /// <summary>
        /// Which controls to explain: a steering wheel (a non-standard pad the game reads as a wheel) over a gamepad over a touch
        /// screen over the keyboard; a desktop with nothing plugged in gets the keyboard.
        /// </summary>
        public static InputKind Pick(bool touch, bool gamepad, bool wheel) => wheel ? InputKind.Wheel : gamepad ? InputKind.Gamepad : touch ? InputKind.Touch : InputKind.Keyboard;

        public static string Title(InputKind k) => k switch
        {
            InputKind.Gamepad => "CONTROLS - GAMEPAD",
            InputKind.Wheel => "CONTROLS - STEERING WHEEL",
            InputKind.Touch => "CONTROLS - TOUCH",
            _ => "CONTROLS - KEYBOARD",
        };

        /// <summary>The control rows (what, how) for an input, the most used first; RECOVER and HELP in every list. <paramref name="tilt"/>: touch with STEERING: TILT.</summary>
        public static IReadOnlyList<(string What, string How)> Controls(InputKind k, bool tilt = false) => k switch
        {
            InputKind.Touch when tilt => new[]
            {
                ("Gas", "GAS, the big circle on the right"), ("Hold the speed", "tap GAS twice; GAS or BRAKE ends it"), ("Brake, reverse", "BRAKE, the big circle on the left"), ("Steer", "tilt the phone like a wheel; a tap on the speedometer centres it"),
                ("Handbrake (drift)", "DRIFT, beside BRAKE"), ("Repaired, back to the start", "RECOVER, top row"), ("Help", "the ? button"),
            },
            InputKind.Gamepad => new[]
            {
                ("Gas / brake, reverse", "right / left trigger"), ("Hold the speed", "press the left stick"), ("Steer", "left stick"), ("Handbrake (drift)", "B"),
                ("Gears", "automatic; RB / LB shift by hand"), ("Stuck: back to the road", "View (Back)"), ("Settings", "Start"),
            },
            InputKind.Wheel => new[]
            {
                ("Gas / brake", "pedals - the first time press GAS, then BRAKE when asked (P learns them again)"), ("Steer", "the wheel"),
                ("Gears", "automatic; the paddles shift by hand"), ("Handbrake / jump", "cross / triangle"),
                ("Repaired, back to the start", "RECOVER button or R"), ("Help", "H or the ? button"),
            },
            InputKind.Touch => new[]
            {
                ("Gas / brake, reverse", "GAS / BRAKE, bottom right"), ("Hold the speed", "tap GAS twice; GAS or BRAKE ends it"), ("Steer", "the arrows, bottom left"), ("Handbrake (drift)", "DRIFT"),
                ("Look around", "drag the view"), ("Repaired, back to the start", "RECOVER, top row"), ("Help", "the ? button"),
            },
            _ => new[]
            {
                ("Gas / brake, reverse", "W / S or Up / Down"), ("Hold the speed", "X; gas or brake ends it"), ("Steer", "A / D or Left / Right"), ("Handbrake (drift)", "Shift"),
                ("Gears", "automatic; Q / E shift by hand"), ("Repaired, back to the start", "R; back to the road: Backspace"), ("Camera / look", "C, or drag with the mouse"),
                ("Help / menu", "H / Esc"),
            },
        };

        /// <summary>The closing line under the DRIVE button.</summary>
        public static string CloseHint(InputKind k) => k switch
        {
            InputKind.Gamepad => "any button drives",
            InputKind.Touch => "tap DRIVE",
            _ => "any key drives",
        };

        /// <summary>The key or button named in the "STUCK? BACK TO THE ROAD (...)" hint.</summary>
        public static string RecoverKey(InputKind k) => k switch
        {
            InputKind.Gamepad => "VIEW",
            InputKind.Touch => "TAP TO ROAD",
            _ => "BACKSPACE",
        };
    }
}
