using System;
using Rally.Core;

namespace Rally.Gameplay
{
    /// <summary>
    /// Quick TIME and WEATHER while driving (owner 2026-12-19: "shortcuts for choosing time and weather on the hud"): the HUD's TIME
    /// and WEATHER buttons open a bar of chips (NOW, DAWN, NOON, DUSK, NIGHT; LIVE … SNOW), U and V step through them (Shift back).
    /// TIME also shows SETTINGS → TIME's season band (owner 2026-12-20: "The time quick menu should show also the season selector"):
    /// a month moves the scene's date to the nearest such month, the time of day kept; and a box for a date and time (owner
    /// 2026-12-22), like SETTINGS → TIME's.
    /// WEATHER shows a second row, WIND: AUTO, CALM, BREEZE, STRONG (2026-12-23), and NORTHERN LIGHTS: AUTO, ON, OFF (2026-12-24).
    /// The same choices as SETTINGS → TIME and WEATHER (<see cref="ChooseTime"/>, <see cref="ChooseWeather"/>): remembered, in the
    /// link, refused for a room guest.
    /// </summary>
    public sealed partial class GameController
    {
        static readonly string[] QuickTimeNames = Array.ConvertAll(TimePicker.QuickModes, m => m.ToString().ToUpperInvariant());
        static readonly string[] QuickWeatherNames = BuildWeatherNames();
        readonly UnityEngine.UIElements.Button[] quickMonths = new UnityEngine.UIElements.Button[13];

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
            if (which == "TIME")
            {
                Hud.OpenQuick("TIME", QuickTimeNames, QuickTimeIndex(), i => { QuickTime(TimePicker.QuickModes[i]); MarkQuickTime(); },
                              band => UI.TimePickerView.SeasonBand(band, quickMonths, QuickMonth, true));
                MarkQuickTime();
            }
            else
            {
                Hud.OpenQuick("WEATHER", QuickWeatherNames, (int)weatherMode, i => { ChooseWeather((WeatherMode)i); Hud.MarkQuick((int)weatherMode); },
                              row =>
                              {
                                  Hud.QuickChoice(row, "WIND", WindChoice.Names, (int)windMode, i => { ChooseWind((WindMode)i); return (int)windMode; });
                                  Hud.QuickChoice(row, "NORTHERN LIGHTS", Aurora.Names, Aurora.Index(auroraChoice), i => { ChooseAurora(Aurora.FromIndex(i)); return Aurora.Index(auroraChoice); });
                              });
            }
        }

        int QuickTimeIndex() => Sky != null ? Array.IndexOf(TimePicker.QuickModes, Sky.Choice.Mode) : -1;

        /// <summary>The quick TIME bar's lit chip and month.</summary>
        void MarkQuickTime()
        {
            Hud?.MarkQuick(QuickTimeIndex());
            ShowTime();   // the date and time box
            int month = Sky != null ? OsloTime.ToLocal(Sky.Utc).Month : 0;
            for (int m = 1; m <= 12; m++) quickMonths[m]?.EnableInClassList("on", m == month);
        }

        /// <summary>A month from the quick bar's season band: the nearest such month to the scene's date, the day and time kept (SETTINGS → TIME's band does the same).</summary>
        void QuickMonth(int month)
        {
            if (Sky == null) return;
            ChooseTime(TimePicker.Choose(TimePicker.NearestMonth(OsloTime.ToLocal(Sky.Utc), month)));
            MarkQuickTime();
        }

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
                if (Hud?.QuickOpen == "TIME") MarkQuickTime();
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
