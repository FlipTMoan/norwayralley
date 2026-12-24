using System;
using System.Threading;
using System.Threading.Tasks;
using Rally.Core;
using Rally.Geo;
using Rally.Presentation;

namespace Rally.Gameplay
{
    /// <summary>
    /// Weather (plan_20261209_seasons_daylight_weather, phase 2, item 6 "clouds"): the WEATHER row of SETTINGS → TIME &amp; WEATHER
    /// (LIVE, CLEAR, FEW CLOUDS, PARTLY CLOUDY, OVERCAST, FOG, RAIN, SNOW), the link's <c>&amp;w=</c> (wins over the saved choice in
    /// localStorage <c>rally.weather</c>), and the MET Norway forecast at the start point (<see cref="MetForecast"/>), asked once per
    /// start area when LIVE and the scene's time is within the forecast's reach. The weather itself is resolved and drawn by
    /// <see cref="Rally.Presentation.SkyAndTime"/> (clouds, light, fog); rain, sleet and snow fall around the camera
    /// (<see cref="PrecipitationView"/>, tasks/plan_20261215_precipitation.md; debug link <c>&amp;precip=rain|sleet|snow[,mm/h]</c>).
    /// </summary>
    public sealed partial class GameController
    {
        WeatherMode weatherMode;
        /// <summary>WIND under WEATHER (Core/WindModel): AUTO, CALM, BREEZE, STRONG.</summary>
        WindMode windMode;
        /// <summary>NORTHERN LIGHTS under WEATHER (Core/Aurora): null AUTO, true ON, false OFF.</summary>
        bool? auroraChoice;
        MetForecast metForecast;
        ForecastStatus forecastStatus;
        string forecastUrl;

        /// <summary>LoadSettings: the saved choice (a link's <c>w</c> overrides it per stage, <see cref="PlaceWeather"/>).</summary>
        void LoadWeatherSetting()
        {
            weatherMode = WeatherChoice.Parse(BrowserDom.LocalGet("rally.weather")) ?? WeatherMode.Live;
            windMode = WindChoice.Parse(BrowserDom.LocalGet("rally.wind")) ?? WindMode.Auto;
            auroraChoice = Aurora.Parse(BrowserDom.LocalGet("rally.aurora"));
        }

        /// <summary>LoadFromQuery, after PlaceSun and CreateSources (the forecast goes through the session cache): a link's <c>w</c> wins over the current choice (not saved, like its tyres); the forecast of the new start.</summary>
        void PlaceWeather(string query)
        {
            var w = WeatherChoice.FromQuery(query);
            if (w != null) weatherMode = w.Value;
            // A link from the game always says w=; without wind= it means AUTO, not this player's saved wind.
            if (ShareLinks.ParseState(query).Wind is WindMode wi) windMode = wi; else if (w != null) windMode = WindMode.Auto;
            if (Aurora.ForcedByQuery(query) is bool au0) auroraChoice = au0; else if (w != null) auroraChoice = null;   // as the wind
            if (Sky == null) return;
            Sky.WeatherMode = weatherMode;
            Sky.WindMode = windMode;
            Sky.ForceAurora = auroraChoice;
            PlaceGroundFog(query);                           // debug: &fog=0..1 forces the ground fog (GameController.GroundFog.cs)
            if (Style != null) Sky.DayFogDensity = Style.FogDensity;
            Sky.AirOff = AirLook.OffByQuery(query);            // debug: &atmo=0 draws the old sky and fog (A/B), &mist=0..1 forces the slope mist
            Sky.MistForced = AirLook.MistByQuery(query);
            PlacePlanes(query);                                // &planes=0|1|live (GameController.Weather.cs)
            PlaceFerries(query);                               // &ferries=0 (GameController.Weather.cs)
            PlaceFireworks(query);                             // New Year fireworks, &fireworks=0|N (GameController.Fireworks.cs)
            Sky.PrecipForced = Precipitation.FromQuery(query);   // debug: &precip=rain|sleet|snow[,mm/h] makes it fall whatever the weather
            if (!Sky.TryGetComponent<PrecipitationView>(out _)) Sky.gameObject.AddComponent<PrecipitationView>();
            if (Style != null) Sky.BloomIntensity = Style.Bloom ? Style.BloomIntensity : 0f;   // the grade's bloom follows the style's
            if (forecastUrl != MetForecast.Url(Sky.LatitudeDeg, Sky.LongitudeDeg)) Sky.Forecast = null;   // the last stage's place
            EnsureForecast();
            RallyLog.Info($"weather: {WeatherChoice.Name(weatherMode)}{(w != null ? " (from the link)" : "")}");
            var au = Aurora.For(Sky.Utc, Sky.LatitudeDeg, Sky.LongitudeDeg, -90f, 0f, 0, Sky.ForceAurora);
            RallyLog.Info($"aurora: chance {au.Chance:0.00} tonight, {(au.NightActive ? "active" : "quiet")}{(Sky.ForceAurora != null ? " (chosen)" : "")}");
            ApplyRoomSky();   // a room guest: the host's time, weather and forecast over all of the above (GameController.RoomSky.cs)
        }

        /// <summary>
        /// Planes in the sky (tasks/plan_20261214_planes.md): generated flights unless the link says <c>&amp;planes=0</c>; near the
        /// big airports their take-offs and landings on the active runway (tasks/plan_20261221_airport_traffic.md). "live" is
        /// accepted but flies the generated ones: no open flight-data service may be called from this page (licence or CORS).
        /// </summary>
        void PlacePlanes(string query)
        {
            var mode = AirTraffic.ModeByQuery(query);
            var view = Sky.GetComponent<AirTrafficView>();
            if (view == null) view = Sky.gameObject.AddComponent<AirTrafficView>();
            view.Mode = mode;
            view.Ground = PlaneGround;
            RallyLog.Info(mode switch
            {
                PlanesMode.Off => "planes: off (from the link)",
                PlanesMode.Live => "planes: live flight data asked for, but no open source may be called from a browser here (OpenSky licence, no CORS at adsb.lol / adsb.fi, a key at airplanes.live): generated planes",
                _ => "planes: generated",
            });
        }

        /// <summary>The drawn ground under a plane on a runway: the near tiles (0 = not loaded: no runway lies at sea level), else the far terrain, else NaN.</summary>
        float PlaneGround(Utm33 p, out bool curved)
        {
            curved = false;
            if (world == null) return float.NaN;
            float h = world.CarvedHeightAt(p);
            if (h > 0.5f) return h;
            curved = true;
            return world.Far != null && world.Far.Active ? world.Far.HeightAt(p.E, p.N) : float.NaN;
        }

        /// <summary>The ferries to Denmark and Germany on their timetable (tasks/plan_20261216_intl_ferries.md); &amp;ferries=0 hides them.</summary>
        void PlaceFerries(string query)
        {
            var view = Sky.GetComponent<SeaFerryView>();
            if (view == null) view = Sky.gameObject.AddComponent<SeaFerryView>();
            view.Off = !string.IsNullOrEmpty(query) && Array.IndexOf(query.TrimStart('?').Split('&'), "ferries=0") >= 0;
            // Fjord Line's times live from Entur for the scene's day (cached per day); the bundled table until then or on failure.
            var day = OsloTime.ToLocal(Sky.Utc).Date;
            if (view.Off || day == ferriesDay) return;
            ferriesDay = day;
            if (fakeSources) { RallyLog.Info("ferries: Fjord Line times from the " + SeaFerries.FjordLineSource + " (no live sources)"); return; }
            _ = LoadFerries(day);
        }

        DateTime ferriesDay;

        async Task LoadFerries(DateTime day) => RallyLog.Info(await EnturFerries.Load(cache, day, CancellationToken.None));

        /// <summary>The debug window's ferries line (Presentation/SeaFerryView).</summary>
        string FerriesDebug() => Sky != null && Sky.TryGetComponent<SeaFerryView>(out var v) ? v.Describe() : "";

        /// <summary>The debug window's precipitation line (Presentation/PrecipitationView).</summary>
        string PrecipDebug() => Sky != null && Sky.TryGetComponent<PrecipitationView>(out var v) ? v.Describe() : "";

        /// <summary>The debug window's planes line (Presentation/AirTrafficView).</summary>
        string PlanesDebug() => Sky != null && Sky.TryGetComponent<AirTrafficView>(out var v) ? v.Describe() : "";

        /// <summary>The player's choice: saved, in the address bar, drawn at once (eased over ~2 s).</summary>
        void ChooseWeather(WeatherMode m)
        {
            if (RefuseSkyChange()) return;   // a room guest: the host's (GameController.RoomSky.cs)
            weatherMode = m;
            BrowserDom.LocalSet("rally.weather", WeatherChoice.ToQuery(m));   // the address bar follows (UpdateAddress, GameController.Share.cs)
            SettingChosen("w");
            if (Sky != null) Sky.WeatherMode = m;
            EnsureForecast();
            RallyLog.Info($"weather: {WeatherChoice.Name(m)} chosen");
        }

        /// <summary>The player's northern lights: saved, in the address bar, drawn at once; says what they still need to be seen.</summary>
        void ChooseAurora(bool? on)
        {
            if (RefuseSkyChange()) return;
            auroraChoice = on;
            BrowserDom.LocalSet("rally.aurora", Aurora.ToQuery(on) ?? "auto");
            SettingChosen("aurora", Aurora.ToQuery(on));
            if (Sky != null) Sky.ForceAurora = on;
            string hidden = on == true && Sky != null ? Aurora.Hidden((float)Sky.State.Sun.Apparent, Sky.State.Clouds.Blocking) : null;
            if (hidden != null) Say("NORTHERN LIGHTS SHOW " + hidden, 4f);
            RallyLog.Info($"northern lights: {Aurora.Names[Aurora.Index(on)]} chosen{(hidden != null ? ", seen " + hidden.ToLowerInvariant() : "")}");
        }

        /// <summary>The player's wind: saved, in the address bar, drawn at once (eased over ~2 s) on water, trees and flags.</summary>
        void ChooseWind(WindMode m)
        {
            if (RefuseSkyChange()) return;
            windMode = m;
            BrowserDom.LocalSet("rally.wind", WindChoice.ToQuery(m));
            SettingChosen("wind", WindChoice.ToQuery(m));   // a w= without wind= would mean AUTO (PlaceWeather)
            if (Sky != null) Sky.WindMode = m;
            RallyLog.Info($"wind: {WindChoice.Name(m)} chosen");
        }

        /// <summary>Once a second (UpdateWinter): where the wind blows. The coast's exposure and the fell's ease in over ~20 s of driving.</summary>
        WindPlace PlaceWind(Utm33 utm, LatLon ll, float height, bool coast)
        {
            float line = world != null ? world.TreeLineAt(utm) : float.PositiveInfinity;
            float fell = float.IsInfinity(line) || float.IsNaN(line) ? 0f : Unity.Mathematics.math.smoothstep(-100f, 150f, height - line);
            float c = coast ? 1f - Unity.Mathematics.math.saturate(height / 600f) * 0.6f : 0f;
            var was = Sky.WindPlace;
            bool same = Math.Abs(was.Lat - ll.Lat) + Math.Abs(was.Lon - ll.Lon) < 0.05 && was.Height != 0f;   // the first answer, or a jump: at once
            float k = same ? 0.05f : 1f;
            return new WindPlace { Lat = ll.Lat, Lon = ll.Lon, Height = height == 0f ? 0.01f : height, Fell = was.Fell + (fell - was.Fell) * k, Coast = was.Coast + (c - was.Coast) * k };
        }

        /// <summary>"3.2 m/s now, light breeze (mean 3.8 from 240°, WIND AUTO: MET Norway)" for the debug window.</summary>
        string WindDebug()
        {
            var w = Sky.Weather;
            string by = windMode != WindMode.Auto ? "" : w.Source == WeatherSource.Forecast ? ": MET Norway" : FormattableString.Invariant($": model, coast {Sky.WindPlace.Coast:0.0} fell {Sky.WindPlace.Fell:0.0}");
            return FormattableString.Invariant($"wind {windNow:0.0} m/s now, {WindModel.Beaufort(windNow)} (mean {w.WindMs:0.0} from {w.WindFromDeg:0}°, WIND {WindChoice.Name(windMode)}{by})");
        }

        string WindNote()
        {
            if (SkyFromHost) return "set by the host of the room";
            string now = Sky != null ? FormattableString.Invariant($"{Sky.Weather.WindMs:0} m/s now, {WindModel.Beaufort(Sky.Weather.WindMs)}") : "";
            return windMode == WindMode.Auto ? now + (Sky != null && Sky.Weather.Source == WeatherSource.Forecast ? " (MET Norway)" : " (from the place, the hour and the weather)") : now;
        }

        /// <summary>A query with the weather choice, LIVE adds nothing (the debug window's "here" link; the address bar is GameController.Share.cs).</summary>
        string WithWeather(string query) => WeatherChoice.Apply(query, weatherMode);

        /// <summary>
        /// Ask MET for the start point's forecast when LIVE needs it (the scene's time within its reach) and it is not loaded or
        /// loading for this place yet; one request per start area (2-decimal coordinates), the GeoCache keeps it for the hour.
        /// </summary>
        void EnsureForecast()
        {
            if (Sky == null || fakeSources || SkyFromHost || !WeatherChoice.WantsForecast(weatherMode, Sky.Utc, DateTime.UtcNow)) return;
            string url = MetForecast.Url(Sky.LatitudeDeg, Sky.LongitudeDeg);
            if (url == forecastUrl && (forecastStatus == ForecastStatus.Loading || forecastStatus == ForecastStatus.Ready)) return;
            forecastUrl = url;
            forecastStatus = ForecastStatus.Loading;
            Sky.Forecast = null;
            _ = LoadForecast(url, Sky.LatitudeDeg, Sky.LongitudeDeg);
        }

        async Task LoadForecast(string url, double lat, double lon)
        {
            metForecast ??= new MetForecast(cache);
            var f = await metForecast.Load(lat, lon, CancellationToken.None);
            if (url != forecastUrl || Sky == null) return;   // a newer start asked meanwhile
            if (f == null) { forecastStatus = ForecastStatus.Failed; return; }
            Sky.Forecast = f;
            forecastStatus = ForecastStatus.Ready;
            var now = WeatherChoice.Resolve(weatherMode, f, Sky.Utc, lat);
            RallyLog.Info(FormattableString.Invariant($"weather: MET Norway forecast at {lat:0.00},{lon:0.00}: {f.Steps.Count} steps {f.First:yyyy-MM-dd HH:mm} to {f.Last:yyyy-MM-dd HH:mm} UTC; at the scene's time {WeatherSummary(now)}"));
        }

        /// <summary>The log line: "LIVE · 7/8 CLOUD, -2 °C (cloud 87 %: low 49, mid 57, high 0; fog 0 %)".</summary>
        string WeatherSummary(in WeatherState w) => WeatherChoice.Summary(weatherMode, forecastStatus, w)
            + FormattableString.Invariant($" (cloud {w.Cloud * 100:0} %: low {w.Low * 100:0}, mid {w.Mid * 100:0}, high {w.High * 100:0}; fog {w.Fog * 100:0} %{(w.PrecipMmH > 0 ? $"; {w.PrecipMmH:0.0} mm/h, {Precipitation.Kind(w)} falling" : "")})");

        string WeatherNote()
        {
            if (SkyFromHost) return "set by the host of the room: everyone in it has the same weather";
            if (weatherMode != WeatherMode.Live) return weatherMode == WeatherMode.Rain || weatherMode == WeatherMode.Snow ? "a fixed overcast sky with moderate rain or snow; LIVE follows the MET Norway forecast at the start" : "a fixed sky; LIVE follows the MET Norway forecast at the start";
            return Sky != null && Sky.WeatherTarget.Source == WeatherSource.Forecast
                ? FormattableString.Invariant($"MET Norway forecast at the start: clouds, light and fog follow it{(Precipitation.Kind(Sky.WeatherTarget) != PrecipKind.None ? $" ({Precipitation.Kind(Sky.WeatherTarget).ToString().ToLowerInvariant()}, {Sky.WeatherTarget.PrecipMmH:0.0} mm/h)" : "")}")
                : "outside the forecast (a date more than 10 days away, or offline): a typical dry sky for the season";
        }
    }
}
