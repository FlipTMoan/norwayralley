using System;
using Rally.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Rally.Presentation
{
    /// <summary>
    /// The one owner of the light: the clock of the scene (the TIME menu's choice resolved at the start point, then running
    /// in real time), the real sun for that moment (<see cref="SunPosition"/>) and its look (<see cref="SceneLook"/>), written
    /// every frame to the sun light, the trilight ambient, the fog colour, the Rally/Sky globals, the reflections and a post
    /// exposure on its own Volume. Nothing else writes these (SkyBinder only scrolls the clouds). Before 2026-12-09 every
    /// stage was 15:00 in July from a month formula, and the sun stood on the wrong side (Euler azimuth, mirrored).
    /// The weather (<see cref="WeatherMode"/>: LIVE takes <see cref="Forecast"/> at the scene's moment, else the season's
    /// climate; a chosen sky wins) is resolved here too, eased over a few seconds when it changes, and goes into the look:
    /// the sky's cloud globals (_Clouds, _Clouds2), the dimmer sun and softer shadows, greyer ambient and fog, and the fog
    /// density (the style's × the weather's; TileScheduler.HorizonFor follows RenderSettings.fogDensity, so fog loads fewer tiles).
    /// The night sky is real too: the stars turn with the sidereal time (_StarRotation, <see cref="SkyFrame"/>; StarField draws
    /// them) and the moon (<see cref="MoonPosition"/>) stands where it is with its phase, lighting the night by its phase and height.
    /// North of Trondheim, on dark clear winter nights, the northern lights may show (<see cref="Rally.Core.Aurora"/>: _Aurora for
    /// Rally/Sky, a little green in the ambient).
    /// The air (tasks/plan_20261212_sky.md): the Hillaire atmosphere's tables (<see cref="AtmosphereLuts"/>: the sky view Rally/Sky
    /// draws, the aerial-perspective atlas) for the camera's height, the sun and the day's haze (<see cref="AirLook"/>); the
    /// full-screen air pass (<see cref="AtmosphereRender"/>: blue haze on far hills, warm in-scatter at a low sun, cloud shadows
    /// drifting with the wind, mist bands on the slopes in humid weather); the colour grade (split toning, bloom) per time of day.
    /// </summary>
    [ExecuteAlways]
    public sealed class SkyAndTime : MonoBehaviour
    {
        public Light Sun;
        [Header("Place (the start point) and time")]
        [Range(57, 72)] public float LatitudeDeg = 61.12f;
        [Range(4, 32)] public float LongitudeDeg = 10.47f;
        [Tooltip("Editor preview when not playing: Oslo local time")] public string EditorTime = "2026-07-15T15:00";
        [Header("Day colours (the look scales them by the light)")]
        public Color AmbientSky = new Color(0.50f, 0.60f, 0.78f);
        public Color AmbientEquator = new Color(0.42f, 0.45f, 0.44f);
        public Color AmbientGround = new Color(0.24f, 0.22f, 0.17f);
        [Tooltip("Daytime fog colour (GameController sets it from the world style)")] public Color DayFog = new Color(0.72f, 0.78f, 0.85f);
        [Tooltip("Fog density of the style in clear weather (GameController sets it from the world style); 0 leaves the fog density alone")] public float DayFogDensity;
        [Header("Weather")]
        [Tooltip("The player's choice (WEATHER setting, link &w=); LIVE uses the forecast when one covers the scene's time")] public WeatherMode WeatherMode = WeatherMode.Live;
        [Tooltip("The WIND choice (link &wind=); AUTO: the forecast's wind on LIVE, else Core/WindModel")] public WindMode WindMode;
        /// <summary>Where the wind blows (GameController.UpdateWinter: the car's place, height, tree line and coast).</summary>
        public WindPlace WindPlace;
        [Tooltip("Editor preview when not playing (LIVE previews the season's climate)")] public WeatherMode EditorWeather = WeatherMode.Partly;
        /// <summary>NORTHERN LIGHTS under WEATHER: null AUTO, true ON, false OFF (link &amp;aurora=).</summary>
        [NonSerialized] public bool? ForceAurora;
        [Header("Air and grade")]
        [Tooltip("Debug (link &atmo=0): the old sky and fog, no aerial perspective, cloud shadows or mist")] public bool AirOff;
        [Tooltip("Link &mist=0..1: forces the slope mist (null: the weather decides)")] public float? MistForced;
        [Tooltip("The camera is in a tunnel (GameController): no cloud shadows, no mist")] public bool Sheltered;
        [Tooltip("The style's bloom intensity (GameController sets it from the world style); 0 leaves the bloom alone")] public float BloomIntensity;
        /// <summary>The season's snow cover at the car, 0..1 (GameController.Snow): the day's exposure lift is for bare land.</summary>
        [System.NonSerialized] public float SnowOnGround;
        [Tooltip("The ground fog lying now, 0..1 (GameController.GroundFog): the low haze of the height fog keeps at least this share")] public float GroundFogNow;
        /// <summary>Debug link <c>&amp;precip=rain|sleet|snow[,mm/h]</c> (GameController): this falls whatever the weather (renders, tests).</summary>
        public (PrecipKind kind, float mmH)? PrecipForced;

        /// <summary>The northern lights now (<see cref="Rally.Core.Aurora"/>).</summary>
        public AuroraState Aurora { get; private set; }

        /// <summary>The MET Norway forecast at the start point (GameController loads it); null: none, LIVE uses the season's climate.</summary>
        public Forecast Forecast { get; set; }
        /// <summary>The weather shown now (eased towards the resolved one).</summary>
        public WeatherState Weather { get; private set; }
        /// <summary>The weather the choice resolves to at the scene's moment (not eased).</summary>
        public WeatherState WeatherTarget { get; private set; }

        /// <summary>The player's choice (TIME menu or share link); <see cref="Choose"/> sets it.</summary>
        public TimeChoice Choice { get; private set; } = TimeChoice.Now;
        /// <summary>The scene's moment now (UTC): the resolved choice plus the real time since.</summary>
        public DateTime Utc => baseUtc.AddSeconds(Clock() - baseAt);
        public SceneState State { get; private set; }

        DateTime baseUtc = DateTime.UtcNow;
        double baseAt;
        Volume volume;
        VolumeProfile profile; float skyHold;
        ColorAdjustments exposure;
        SplitToning split;
        Bloom bloom;
        AtmosphereLuts luts;
        bool lutsFailed;
        Texture2D cloudNoise;
        double cloudDriftE, cloudDriftN;
        float cloudBase = float.NaN;
        Color lastAmbient = new Color(-1, 0, 0);
        float auroraClock;
        bool weatherShown;

        static readonly int WindowLightsId = Shader.PropertyToID("_WindowLights");   // Rally/House: share of windows lit (Core/WindowLights)
        static readonly int XmasId = Shader.PropertyToID("_Xmas");   // Rally/House, Rally/GardenSpruce: (Christmas season amount, darkness) (Core/ChristmasSeason)
        static readonly int SnowLampId = Shader.PropertyToID("_RallySnowLamp");
        static readonly int SunDirId = Shader.PropertyToID("_SunDir"), SunColorId = Shader.PropertyToID("_SunColor"), SkyDayId = Shader.PropertyToID("_SkyDay"), SkyDimId = Shader.PropertyToID("_SkyDim"), SceneDarkId = Shader.PropertyToID("_SceneDark"),
            CloudsId = Shader.PropertyToID("_Clouds"), Clouds2Id = Shader.PropertyToID("_Clouds2"),
            StarRotationId = Shader.PropertyToID("_StarRotation"), MoonId = Shader.PropertyToID("_Moon"), MoonLightId = Shader.PropertyToID("_MoonLight"),
            AuroraId = Shader.PropertyToID("_Aurora"), Aurora2Id = Shader.PropertyToID("_Aurora2"),
            CloudNoiseId = Shader.PropertyToID("_CloudShadowNoise"), CloudShadowId = Shader.PropertyToID("_CloudShadowParams"), CloudShadow2Id = Shader.PropertyToID("_CloudShadowParams2"),
            MistId = Shader.PropertyToID("_MistParams"), AtmoFogId = Shader.PropertyToID("_AtmoFog"), AtmoLookId = Shader.PropertyToID("_AtmoLook"),
            HeightFogThinId = Shader.PropertyToID("_RallyHeightFogThin");
        /// <summary>The cloud-shadow noise repeats every this many metres (one texture; a second scale breaks the repeat).</summary>
        const float CloudPeriodM = 16384f;
        /// <summary>Slope mist: optical depth per metre in the middle of a full band (~250 m to see through).</summary>
        const float MistDensity = 0.004f;

        static double Clock() => Application.isPlaying ? Time.timeAsDouble : 0;

        /// <summary>The start point: presets (dawn, noon …) are moments of today there; the clock restarts from the choice.</summary>
        public void Place(double lat, double lon)
        {
            LatitudeDeg = (float)lat; LongitudeDeg = (float)lon;
            WindPlace = new WindPlace { Lat = lat, Lon = lon };
            weatherShown = false;   // a new stage starts with its weather, not eased from the last one
            Choose(Choice);
        }

        /// <summary>The player's choice always wins; it is resolved now at the place and the clock runs on from it in real time.</summary>
        public void Choose(TimeChoice choice)
        {
            Choice = choice;
            baseUtc = choice.Resolve(LatitudeDeg, LongitudeDeg, DateTime.UtcNow);
            baseAt = Clock();
            Update();
        }

        /// <summary>A room (Net/RoomSky): the scene's moment is the host's, not resolved here; the clock runs on from it in real time.</summary>
        public void Pin(TimeChoice choice, DateTime utc)
        {
            Choice = choice;
            baseUtc = utc;
            baseAt = Clock();
            Update();
        }

        void OnEnable()
        {
            if (!Application.isPlaying) return;
            // A runtime Volume of its own (not the shared profile asset, which play mode would change on disk).
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            exposure = profile.Add<ColorAdjustments>(true);
            exposure.postExposure.overrideState = true;
            // The grade (Core/AirLook.Grade): warm highlights, cool shade, bloom per time of day.
            split = profile.Add<SplitToning>(true);
            split.shadows.overrideState = true; split.highlights.overrideState = true; split.balance.overrideState = true;
            bloom = profile.Add<Bloom>(true);
            volume = gameObject.AddComponent<Volume>();
            volume.isGlobal = true; volume.priority = 10; volume.sharedProfile = profile;
        }

        void OnDisable()
        {
            if (volume != null) Destroy(volume);
            if (profile != null) Destroy(profile);
            volume = null; profile = null; exposure = null; split = null; bloom = null;
            luts?.Dispose(); luts = null; lutsFailed = false;
            AtmosphereRender.Active = false;
            if (cloudNoise != null) DestroyImmediate(cloudNoise);
            cloudNoise = null;
        }

        void Update()
        {
            DateTime utc = Utc;
            if (!Application.isPlaying)
            {
                var t = TimeChoice.Parse(EditorTime);
                if (t != null) utc = t.Value.Resolve(LatitudeDeg, LongitudeDeg, DateTime.UtcNow);
            }
            var palette = new DayPalette { AmbientSky = AmbientSky, AmbientEquator = AmbientEquator, AmbientGround = AmbientGround, Fog = DayFog };
            var target = WeatherChoice.Resolve(Application.isPlaying ? WeatherMode : EditorWeather, Forecast, utc, LatitudeDeg);
            if (PrecipForced != null) target = Precipitation.Force(target, PrecipForced.Value.kind, PrecipForced.Value.mmH);
            if (Application.isPlaying) WindModel.Apply(ref target, WindMode, WindPlace, utc);
            WeatherTarget = target;
            // A new answer or choice eases in over ~2 s rather than jumping (the first state of a stage is taken at once).
            var shown = weatherShown && Application.isPlaying ? WeatherState.Lerp(Weather, target, 1f - Mathf.Exp(-Time.unscaledDeltaTime / 0.7f)) : target;
            shown.Source = target.Source;
            Weather = shown;
            weatherShown = true;
            var sun = SunPosition.At(LatitudeDeg, LongitudeDeg, utc);
            // The northern lights: the night's activity at the place, faded by darkness and the cloud that blocks the sky.
            var aurora = Rally.Core.Aurora.For(utc, LatitudeDeg, LongitudeDeg, (float)sun.Apparent, CloudLook.From(shown).Blocking, 0, ForceAurora);
            Aurora = aurora;
            var s = SceneLook.Evaluate(sun, MoonPosition.At(LatitudeDeg, LongitudeDeg, utc), palette, shown, aurora.Strength);
            State = s;
            SceneState.Current = s;
            if (Sun != null)
            {
                // One directional light: the sun's, taken over by the moon when the moon's light is the stronger (at night).
                bool moon = s.MoonLeads;
                Sun.transform.rotation = Quaternion.LookRotation(-(moon ? s.ToMoon : s.ToSun), Vector3.up);
                Sun.color = moon ? SceneLook.MoonColor : s.SunColor;
                Sun.intensity = moon ? s.MoonIntensity : s.SunIntensity;
                Sun.shadowStrength = moon ? s.MoonShadow : s.ShadowStrength;
                Sun.enabled = Sun.intensity > 0.001f;   // sun under the horizon and no moon: no light, no shadow pass
            }
            // The ambient probe is rebuilt when these change: only on a visible step.
            if (Mathf.Abs(s.AmbientSky.r - lastAmbient.r) + Mathf.Abs(s.AmbientSky.g - lastAmbient.g) + Mathf.Abs(s.AmbientSky.b - lastAmbient.b) > 0.002f)
            {
                lastAmbient = s.AmbientSky;
                RenderSettings.ambientMode = AmbientMode.Trilight;
                RenderSettings.ambientSkyColor = s.AmbientSky;
                RenderSettings.ambientEquatorColor = s.AmbientEquator;
                RenderSettings.ambientGroundColor = s.AmbientGround;
                RenderSettings.reflectionIntensity = s.Reflection;
            }
            // The day lift is the land's; over snow a camera takes most of it back. The sky and the air before the hills (fog, haze) are held.
            float land = 1f - 0.67f * SnowOnGround;
            skyHold = s.SkyHold * land;
            RenderSettings.fogColor = (s.FogColor.linear * Mathf.Pow(2f, -skyHold)).gamma;
            // The style's low haze over fjords and valley floors follows the water in the air (Core/AirLook.HeightFogThin): thin on a
            // clear dry day, full in humid, misty or foggy weather (before 2026-12-14 it was the same in every weather).
            Shader.SetGlobalFloat(HeightFogThinId, AirOff ? 0f : AirLook.HeightFogThin(Weather, GroundFogNow));
            bool aerial = UpdateAir(s);
            // Clear air while the far terrain draws; with the aerial perspective the URP fog keeps only the weather's haze.
            if (DayFogDensity > 0f) RenderSettings.fogDensity = FarView.FogDensity(DayFogDensity, s.FogDensityScale, FarView.Active, aerial);
            var c = s.Clouds;
            Shader.SetGlobalVector(CloudsId, new Vector4(c.Deck, c.Cirrus, c.Overcast, c.Stratus));
            Shader.SetGlobalVector(Clouds2Id, new Vector4(c.Grey, c.Veil, 0f, 0f));
            Shader.SetGlobalVector(SunDirId, s.ToSun);
            Shader.SetGlobalVector(SunColorId, s.SkyLight);
            Shader.SetGlobalFloat(SkyDayId, s.SkyDay);
            // The real night sky: the stars' J2000 → world rotation (sidereal time, latitude, precession) and the moon (direction,
            // angular radius in radians, its light before cloud); the sky shader draws the phase from the moon and sun directions.
            Shader.SetGlobalMatrix(StarRotationId, SkyFrame.StarRotation(LatitudeDeg, LongitudeDeg, utc));
            Shader.SetGlobalVector(MoonId, new Vector4(s.ToMoon.x, s.ToMoon.y, s.ToMoon.z, (float)s.Moon.Radius * Mathf.Deg2Rad));
            Shader.SetGlobalFloat(MoonLightId, s.MoonLight);
            // Northern lights: strength, the curtain's distance towards magnetic north (km), magnetic north's azimuth (rad), night phase.
            Shader.SetGlobalVector(AuroraId, new Vector4(s.Aurora, aurora.NorthKm, aurora.PoleAzimuthDeg * Mathf.Deg2Rad, aurora.Phase));
            // Its own clock: slow folds at quiet times, about three times faster in a burst (a clock, so a change of speed never jumps).
            auroraClock = Mathf.Repeat(auroraClock + (Application.isPlaying ? Time.deltaTime : 0f) * (0.5f + 1.5f * s.Aurora * s.Aurora), 3600f);
            Shader.SetGlobalVector(Aurora2Id, new Vector4(auroraClock, 0f, 0f, 0f));
            Shader.SetGlobalFloat(SkyDimId, s.SkyDim + skyHold);
            Shader.SetGlobalFloat(SceneDarkId, 1f - s.Reflection);   // Rally/Water, Rally/Sign: their built-in day light fades
            Shader.SetGlobalFloat(WindowLightsId, Rally.Core.WindowLights.Share(OsloTime.ToLocal(utc), s.ExposureEv));   // lit windows after dark
            Shader.SetGlobalVector(XmasId, new Vector4(Rally.Core.ChristmasSeason.Amount(OsloTime.ToLocal(utc)), Rally.Core.WindowLights.Darkness(s.ExposureEv), 0f, 0f));   // Christmas lights after dark
            float stops = s.PostExposure + s.DayLift * land;
            if (exposure != null) exposure.postExposure.value = stops;
            Shader.SetGlobalFloat(SnowLampId, exposure != null ? Mathf.Pow(2f, stops) / 1.3f : 0f);   // AdditionalLights.hlsl RallyLampOnSnow
            if (split != null)
            {
                var g = AirLook.Grade((float)s.Sun.Apparent, s.Clouds.Blocking, BloomIntensity);
                split.shadows.value = g.Shadows; split.highlights.value = g.Highlights; split.balance.value = g.Balance;
                bool b = BloomIntensity > 0f;   // the style's bloom off (retro): leave it off
                bloom.threshold.overrideState = b; bloom.intensity.overrideState = b;
                bloom.threshold.value = g.BloomThreshold; bloom.intensity.value = g.BloomIntensity;
            }
        }

        /// <summary>
        /// The atmosphere's tables, the air pass's globals (cloud shadows, slope mist, the in-scatter's greying) and whether the
        /// aerial perspective draws this frame (then the URP fog drops the clear-air term, Core/FarView).
        /// </summary>
        bool UpdateAir(in SceneState s)
        {
            var cam = Camera.main;
            if (AirOff || lutsFailed || cam == null)
            {
                AtmosphereRender.Active = false;
                AtmosphereLuts.SetOff();
                return false;
            }
            if (luts == null) { luts = AtmosphereLuts.Create(); lutsFailed = luts == null; if (lutsFailed) return false; }
            var w = Weather;
            float camY = cam.transform.position.y;
            luts.Render(camY, s.ToSun, AirLook.Haze(w), SceneLook.NoonIntensity);
            if (!Application.isPlaying) return false;   // the editor previews the sky only
            AtmosphereRender.Install();
            if (cloudNoise == null)
            {
                const int size = 256;
                cloudNoise = new Texture2D(size, size, TextureFormat.R8, false, true) { name = "CloudShadowNoise", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
                cloudNoise.SetPixelData(AirLook.CloudNoise(size, 7), 0);
                cloudNoise.Apply(false, true);
            }
            // Clouds drift downwind at about 1.5 × the surface wind (at least a slow drift); the pattern is fixed in UTM.
            float windMs = float.IsNaN(w.WindMs) ? 3f : Mathf.Clamp(w.WindMs * 1.5f, 1f, 25f);
            float to = (w.WindFromDeg + 180f) * Mathf.Deg2Rad;
            cloudDriftE = (cloudDriftE + Mathf.Sin(to) * windMs * Time.deltaTime) % CloudPeriodM;
            cloudDriftN = (cloudDriftN + Mathf.Cos(to) * windMs * Time.deltaTime) % CloudPeriodM;
            var o = FloatingOrigin.Origin;
            float offE = (float)Wrap(o.E - cloudDriftE, CloudPeriodM), offN = (float)Wrap(o.N - cloudDriftN, CloudPeriodM);
            float baseTarget = AirLook.CloudBaseM(w, camY);
            cloudBase = float.IsNaN(cloudBase) ? baseTarget : Mathf.Lerp(cloudBase, baseTarget, 1f - Mathf.Exp(-Time.unscaledDeltaTime / 20f));
            var c = s.Clouds;
            float shadow = Sheltered ? 0f : AirLook.CloudShadow(c, (float)s.Sun.Apparent);
            Shader.SetGlobalTexture(CloudNoiseId, cloudNoise);
            Shader.SetGlobalVector(CloudShadowId, new Vector4(shadow, 1f - Mathf.Clamp01(c.Deck), 1f / Mathf.Lerp(0.07f, 0.2f, c.Stratus), 1f / CloudPeriodM));
            Shader.SetGlobalVector(CloudShadow2Id, new Vector4(cloudBase, offE, offN, 0f));
            var mist = AirLook.SlopeMist(w, camY, MistForced);
            Shader.SetGlobalVector(MistId, new Vector4(Sheltered ? 0f : mist.Amount, mist.BaseM, mist.HalfThicknessM, MistDensity));
            var fog = RenderSettings.fogColor.linear;
            Shader.SetGlobalVector(AtmoFogId, new Vector4(fog.r, fog.g, fog.b, RenderSettings.fog ? RenderSettings.fogDensity : 0f));
            Shader.SetGlobalVector(AtmoLookId, new Vector4(0.85f * c.Blocking, 1f - s.SkyDay, 1f, Mathf.Pow(2f, -skyHold)));
            AtmosphereRender.Active = luts.Ready;
            return luts.Ready;
        }

        static double Wrap(double v, double p) => v - System.Math.Floor(v / p) * p;
    }
}
