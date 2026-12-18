using System;
using System.Globalization;
using Rally.Core;
using Rally.Geo;
using Rally.Net;
using UnityEngine;

namespace Rally.Gameplay
{
    /// <summary>
    /// Time of day (plan_20261209_seasons_daylight_weather, phase 1): the TIME menu on the start screen (NOW, DAWN, NOON,
    /// DUSK, NIGHT, or a typed date and hour), the share link's <c>&amp;t=</c> and the sun placed at the start point of each
    /// stage. The light itself is <see cref="Rally.Presentation.SkyAndTime"/>; GameController.cs only calls the hooks below.
    /// </summary>
    public sealed partial class GameController
    {
        float nextTimeLabel;
        float winterHeight;   // the start point's / car's height and coast (UpdateWinter), for the picker's snow word
        bool winterCoast;
        SunDay pickerDay;
        DateTime pickerDayDate;
        float pickerLat = float.NaN, pickerLon;

        /// <summary>Start: the TIME field and the graphical TIME picker (opened from the TIME row of SETTINGS, GameController.Settings.cs, and the start screen).</summary>
        void WireTimeMenu()
        {
            if (Hud == null) return;
            Hud.TimeTyped += text =>
            {
                var t = TimeChoice.Parse(text);
                if (t == null) { Say("TIME: type a date and hour, e.g. 2026-12-24 15:00 (Norwegian time)", 4f); ShowTime(); return; }
                ChooseTime(t.Value);
            };
            var view = Hud.TimeView;
            if (view == null) return;
            view.Opened += ShowTime;
            // Live: every pick moves the sun at once and the snow and leaves start easing (UpdateWinter); a drag logs on release only.
            view.Picked += (local, final) => ChooseTime(TimePicker.Choose(local), final);
            view.QuickPicked += mode =>
            {
                if (Sky == null) return;
                var picked = OsloTime.ToLocal(Sky.Utc).Date;
                ChooseTime(TimePicker.Quick(mode, picked, OsloTime.ToLocal(DateTime.UtcNow).Date, Sky.LatitudeDeg, Sky.LongitudeDeg));
            };
        }

        /// <summary>LoadFromQuery: a link's <c>t</c> wins over the current choice (a link without one keeps it); the sun goes to the start point.</summary>
        void PlaceSun(string query)
        {
            if (Sky == null) return;
            var t = TimeChoice.FromQuery(query);
            if (t != null) Sky.Choose(t.Value);
            if (Style != null) Sky.DayFog = Style.FogColor;
            var ll = Proj.ToLatLon(anchor);
            Sky.Place(ll.Lat, ll.Lon);
            if (SkyFromHost) Sky.Pin(roomSky.Choice, roomSky.UtcAtLocal(PeerBridge.NowMs, session.Clock));   // a room guest: the host's moment (GameController.RoomSky.cs)
            RallyLog.Info($"time: {Describe()}");
        }

        /// <summary>The player's choice always wins (over "now", later over the live weather's time); the address bar follows.</summary>
        void ChooseTime(TimeChoice t, bool log = true)
        {
            if (Sky == null || RefuseSkyChange()) return;   // a room guest: the host's (GameController.RoomSky.cs)
            Sky.Choose(t);   // the address bar follows (UpdateAddress, GameController.Share.cs)
            EnsureForecast();   // a time within the forecast's reach may need it now (GameController.Weather.cs)
            nextWinter = 0f;    // the snow, leaves and winter road for the new date from the next frame (UpdateWinter)
            ShowTime();
            if (log) RallyLog.Info($"time: {Describe()}");
        }

        /// <summary>A query with the time choice (the debug window's "here" link; the address bar is GameController.Share.cs).</summary>
        string WithTime(string query) => Sky != null ? Sky.Choice.Apply(query) : query;

        /// <summary>Update: the button's clock, once a second while the start screen shows.</summary>
        void UpdateTimeMenu()
        {
            if (Time.unscaledTime < nextTimeLabel) return;
            nextTimeLabel = Time.unscaledTime + 1f;
            ShowTime();
            ShowStartSettings();   // the tyre offer and the settings summary (GameController.Settings.cs)
        }

        void ShowTime()
        {
            if (Hud == null || Sky == null) return;
            var local = OsloTime.ToLocal(Sky.Utc);
            string mode = Sky.Choice.Mode == TimeMode.Chosen ? $"{local.Day} {TimePicker.MonthShort(local.Month)}" : Sky.Choice.Mode.ToString().ToUpperInvariant();
            Hud.SetTime($"TIME: {mode} {local:HH:mm} · {SceneTime.PhaseName(Sky.State.Phase)}",
                        local.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
            ShowTimePicker(local);
        }

        /// <summary>The TIME picker's state while it is open: the sun's day at the start point (worked out again when the date or place changes), the summary and the caption.</summary>
        void ShowTimePicker(DateTime local)
        {
            var view = Hud.TimeView;
            if (view == null || !view.Visible) return;
            if (local.Date != pickerDayDate || Sky.LatitudeDeg != pickerLat || Sky.LongitudeDeg != pickerLon)
            {
                pickerDay = TimePicker.Day(Sky.LatitudeDeg, Sky.LongitudeDeg, local.Date);
                pickerDayDate = local.Date; pickerLat = Sky.LatitudeDeg; pickerLon = Sky.LongitudeDeg;
            }
            string mode = Sky.Choice.Mode switch
            {
                TimeMode.Now => "NOW · ",
                TimeMode.Chosen => "",
                TimeMode.Midday => "MIDDAY · ",
                var m => m.ToString().ToUpperInvariant() + " TODAY · ",
            };
            float snow = SnowCover.Ground(local.Date, winterLat != 0 ? winterLat : Sky.LatitudeDeg, winterHeight, winterCoast);
            view.Show(local, pickerDay, Sky.Choice.Mode, mode + TimePicker.Summary(local, Sky.State.Sun.Apparent, snow),
                TimePicker.SunCaption(pickerDay) + FormattableString.Invariant($" · Norwegian time, at the start {Sky.LatitudeDeg:0.0}° N {Sky.LongitudeDeg:0.0}° E"));
        }

        string Describe()
        {
            var s = Sky.State;
            return FormattableString.Invariant($"{Sky.Choice.Mode} {OsloTime.ToLocal(Sky.Utc):yyyy-MM-dd HH:mm} Oslo at {Sky.LatitudeDeg:0.00},{Sky.LongitudeDeg:0.00}: sun {s.Sun.Apparent:0.0}° az {s.Sun.Azimuth:0}°, {s.Phase}, EV {s.ExposureEv:0.0}, beams {(s.HeadlightBeams ? "on" : "off")}");
        }
    }
}
