using System;
using Rally.Core;

namespace Rally.Gameplay
{
    /// <summary>
    /// Quick TIME and WEATHER while driving (owner 2026-12-19: "shortcuts for choosing time and weather on the hud"): the HUD's TIME
    /// and WEATHER buttons open a bar of chips (NOW, DAWN, NOON, DUSK, NIGHT; LIVE … SNOW), U and V step through them (Shift back).
    /// The same choices as SETTINGS → TIME and WEATHER (<see cref="ChooseTime"/>, <see cref="ChooseWeather"/>): remembered, in the
    /// link, refused for a room guest.
    /// </summary>
    public sealed partial class GameController
    {
        static readonly string[] QuickTimeNames = Array.ConvertAll(TimePicker.QuickModes, m => m.ToString().ToUpperInvariant());
        static readonly string[] QuickWeatherNames = BuildWeatherNames();

        static string[] BuildWeatherNames()
        {
            var n = new string[(int)WeatherMode.Snow + 1];
            for (int i = 0; i < n.Length; i++) n[i] = WeatherChoice.Name((WeatherMode)i);
            return n;
        }

        /// <summary>Start: the HUD buttons open (or close) their bar.</summary>
        void WireQuickSky()
        {
            if (Hud == null) return;
            Hud.TimeQuickClicked += () => ToggleQuick("TIME");
            Hud.WeatherQuickClicked += () => ToggleQuick("WEATHER");
        }

        void ToggleQuick(string which)
        {
            if (Hud.QuickOpen == which) { Hud.CloseQuick(); return; }
            if (which == "TIME") Hud.OpenQuick("TIME", QuickTimeNames, QuickTimeIndex(), i => { QuickTime(TimePicker.QuickModes[i]); Hud.MarkQuick(QuickTimeIndex()); });
            else Hud.OpenQuick("WEATHER", QuickWeatherNames, (int)weatherMode, i => { ChooseWeather((WeatherMode)i); Hud.MarkQuick((int)weatherMode); });
        }

        int QuickTimeIndex() => Sky != null ? Array.IndexOf(TimePicker.QuickModes, Sky.Choice.Mode) : -1;

        /// <summary>A quick time on the scene's date (the TIME picker's NOW, DAWN, NOON, DUSK, NIGHT buttons do the same).</summary>
        void QuickTime(TimeMode mode)
        {
            if (Sky == null) return;
            var picked = OsloTime.ToLocal(Sky.Utc).Date;
            ChooseTime(TimePicker.Quick(mode, picked, OsloTime.ToLocal(DateTime.UtcNow).Date, Sky.LatitudeDeg, Sky.LongitudeDeg));
        }

        /// <summary>HandleKeys: U steps the time, V the weather (Shift back); Esc closes an open bar first. True: the key is used.</summary>
        bool QuickSkyKeys(UnityEngine.InputSystem.Keyboard kb)
        {
            int dir = kb.shiftKey.isPressed ? -1 : 1;
            if (kb.uKey.wasPressedThisFrame && Sky != null)
            {
                var m = TimePicker.NextQuick(Sky.Choice.Mode, dir);
                QuickTime(m);
                if (Sky.Choice.Mode == m) Say($"TIME: {m.ToString().ToUpperInvariant()}", 1.5f);
                if (Hud?.QuickOpen == "TIME") Hud.MarkQuick(QuickTimeIndex());
                return true;
            }
            if (kb.vKey.wasPressedThisFrame)
            {
                var m = WeatherChoice.Next(weatherMode, dir);
                ChooseWeather(m);
                if (weatherMode == m) Say($"WEATHER: {WeatherChoice.Name(m)}", 1.5f);
                if (Hud?.QuickOpen == "WEATHER") Hud.MarkQuick((int)weatherMode);
                return true;
            }
            if (kb.escapeKey.wasPressedThisFrame && Hud?.QuickOpen != null) { Hud.CloseQuick(); return true; }
            return false;
        }
    }
}
