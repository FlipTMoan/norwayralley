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
        [Tooltip("Editor preview when not playing (LIVE previews the season's climate)")] public WeatherMode EditorWeather = WeatherMode.Partly;
        [Tooltip("Debug (link &aurora=1): an active aurora night wherever it is dark and clear")] public bool ForceAurora;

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
        VolumeProfile profile;
        ColorAdjustments exposure;
        Color lastAmbient = new Color(-1, 0, 0);
        float auroraClock;
        bool weatherShown;

        static readonly int WindowLightsId = Shader.PropertyToID("_WindowLights");   // Rally/House: share of windows lit (Core/WindowLights)
        static readonly int XmasId = Shader.PropertyToID("_Xmas");   // Rally/House, Rally/GardenSpruce: (Christmas season amount, darkness) (Core/ChristmasSeason)
        static readonly int SunDirId = Shader.PropertyToID("_SunDir"), SunColorId = Shader.PropertyToID("_SunColor"), SkyDayId = Shader.PropertyToID("_SkyDay"), SkyDimId = Shader.PropertyToID("_SkyDim"), SceneDarkId = Shader.PropertyToID("_SceneDark"),
            CloudsId = Shader.PropertyToID("_Clouds"), Clouds2Id = Shader.PropertyToID("_Clouds2"),
            StarRotationId = Shader.PropertyToID("_StarRotation"), MoonId = Shader.PropertyToID("_Moon"), MoonLightId = Shader.PropertyToID("_MoonLight"),
            AuroraId = Shader.PropertyToID("_Aurora"), Aurora2Id = Shader.PropertyToID("_Aurora2");

        static double Clock() => Application.isPlaying ? Time.timeAsDouble : 0;

        /// <summary>The start point: presets (dawn, noon …) are moments of today there; the clock restarts from the choice.</summary>
        public void Place(double lat, double lon)
        {
            LatitudeDeg = (float)lat; LongitudeDeg = (float)lon;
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

        void OnEnable()
        {
            if (!Application.isPlaying) return;
            // A runtime Volume of its own (not the shared profile asset, which play mode would change on disk).
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            exposure = profile.Add<ColorAdjustments>(true);
            exposure.postExposure.overrideState = true;
            volume = gameObject.AddComponent<Volume>();
            volume.isGlobal = true; volume.priority = 10; volume.sharedProfile = profile;
        }

        void OnDisable()
        {
            if (volume != null) Destroy(volume);
            if (profile != null) Destroy(profile);
            volume = null; profile = null; exposure = null;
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
            RenderSettings.fogColor = s.FogColor;
            if (DayFogDensity > 0f) RenderSettings.fogDensity = FarView.FogDensity(DayFogDensity, s.FogDensityScale, FarView.Active);   // clear air while the far terrain draws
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
            Shader.SetGlobalFloat(SkyDimId, s.SkyDim);
            Shader.SetGlobalFloat(SceneDarkId, 1f - s.Reflection);   // Rally/Water, Rally/Sign: their built-in day light fades
            Shader.SetGlobalFloat(WindowLightsId, Rally.Core.WindowLights.Share(OsloTime.ToLocal(utc), s.ExposureEv));   // lit windows after dark
            Shader.SetGlobalVector(XmasId, new Vector4(Rally.Core.ChristmasSeason.Amount(OsloTime.ToLocal(utc)), Rally.Core.WindowLights.Darkness(s.ExposureEv), 0f, 0f));   // Christmas lights after dark
            if (exposure != null) exposure.postExposure.value = s.PostExposure;
        }
    }
}
