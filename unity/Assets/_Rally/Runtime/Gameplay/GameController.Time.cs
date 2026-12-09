using System;
using System.Globalization;
using Rally.Core;
using Rally.Geo;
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

        /// <summary>Start: the TIME field (the TIME button is a settings row, GameController.Settings.cs).</summary>
        void WireTimeMenu()
        {
            if (Hud == null) return;
            Hud.TimeTyped += text =>
            {
                var t = TimeChoice.Parse(text);
                if (t == null) { Say("TIME: type a date and hour, e.g. 2026-12-24 15:00 (Norwegian time)", 4f); ShowTime(); return; }
                ChooseTime(t.Value);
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
            RallyLog.Info($"time: {Describe()}");
        }

        /// <summary>The player's choice always wins (over "now", later over the live weather's time); the address bar follows.</summary>
        void ChooseTime(TimeChoice t)
        {
            if (Sky == null) return;
            Sky.Choose(t);
            BrowserDom.UrlReplace(t.Apply(BrowserDom.UrlParams()));
            EnsureForecast();   // a time within the forecast's reach may need it now (GameController.Weather.cs)
            ShowTime();
            RallyLog.Info($"time: {Describe()}");
        }

        /// <summary>The query a picked stage puts in the address bar, with the time choice.</summary>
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
            string mode = Sky.Choice.Mode == TimeMode.Chosen ? "CHOSEN" : Sky.Choice.Mode.ToString().ToUpperInvariant();
            Hud.SetTime($"TIME: {mode} {local:HH:mm} · {SceneTime.PhaseName(Sky.State.Phase)}",
                        local.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
        }

        string Describe()
        {
            var s = Sky.State;
            return FormattableString.Invariant($"{Sky.Choice.Mode} {OsloTime.ToLocal(Sky.Utc):yyyy-MM-dd HH:mm} Oslo at {Sky.LatitudeDeg:0.00},{Sky.LongitudeDeg:0.00}: sun {s.Sun.Apparent:0.0}° az {s.Sun.Azimuth:0}°, {s.Phase}, EV {s.ExposureEv:0.0}, beams {(s.HeadlightBeams ? "on" : "off")}");
        }
    }
}
