using System;
using UnityEngine;

namespace Rally.Core
{
    /// <summary>
    /// Everything the light of a moment decides, worked out once (<see cref="SceneLook.Evaluate"/>) and written to the
    /// scene by one owner (Rally.Presentation.SkyAndTime): the sun light, the trilight ambient, fog, the sky shader's
    /// globals, the post exposure and whether the headlight beams show. <see cref="Current"/> is the last state applied.
    /// The weather (<see cref="WeatherState"/>: the forecast, the season's climate or the player's sky) dims the sun and its
    /// shadows, greys the ambient and the fog, thickens the fog and decides the sky's clouds (<see cref="Clouds"/>).
    /// </summary>
    public struct SceneState
    {
        public Sun Sun;
        public DayPhase Phase;
        /// <summary>Unit vector towards the sun (Unity world: +z north, +x east, +y up), from the apparent elevation.</summary>
        public Vector3 ToSun;
        public Color SunColor;
        public float SunIntensity, ShadowStrength;
        public Color AmbientSky, AmbientEquator, AmbientGround;
        public Color FogColor;
        /// <summary>Rally/Sky: the light the atmosphere scatters (rgb × intensity) and 0 (night, stars) … 1 (day).</summary>
        public Color SkyLight;
        public float SkyDay;
        /// <summary>Stops the sky is taken down to make up for half the post exposure: the night sky stays dark while the ground is lifted.</summary>
        public float SkyDim;
        /// <summary>Scene brightness as a camera exposure value (noon ~14, civil dusk ~5, night −1) and the post exposure (stops): the
        /// larger of the night's lift (<see cref="NightExposure"/>) and the eye's adaptation to a dull day (<see cref="DayAdapt"/>).</summary>
        public float ExposureEv, PostExposure;
        /// <summary>The two parts of <see cref="PostExposure"/> (stops): the night rule (as before 2026-12-14) and the day adaptation
        /// under cloud and in twilight (SceneLook.DayAdaptation).</summary>
        public float NightExposure, DayAdapt;
        /// <summary>Stops the whole picture is lifted by day on top of <see cref="PostExposure"/> (SceneLook.DayLift), and how much of it the sky is spared.</summary>
        public float DayLift, SkyHold;
        /// <summary>The scene's key light (sun on a typical surface plus the sky's ambient, luminance), which the day adaptation meters.</summary>
        public float KeyLight;
        /// <summary>Dipped headlights are always on (Norwegian law); their beams only show when it is dark enough.</summary>
        public bool HeadlightBeams;
        /// <summary>Scale of the sky's reflections (water, car paint): they must not shine with a noon sky at night.</summary>
        public float Reflection;
        /// <summary>The weather this state was worked out for, the sky's clouds from it, and the fog density relative to the style's.</summary>
        public WeatherState Weather;
        public CloudLook Clouds;
        public float FogDensityScale;
        /// <summary>The moon (<see cref="MoonPosition"/>), the unit vector towards it (as <see cref="ToSun"/>), its light on the
        /// night before cloud (0 new or down … 1 full and high: the sky's glow and the ambient lift) and as the key light: the
        /// cool directional light the sun's Light takes over when <see cref="MoonLeads"/> (full moon high ≈ 0.06, shadows soft).</summary>
        public Moon Moon;
        public Vector3 ToMoon;
        public float MoonLight, MoonIntensity, MoonShadow;
        public bool MoonLeads => MoonIntensity > SunIntensity && MoonIntensity > 0.001f;
        /// <summary>The northern lights as seen, 0..1 (<see cref="Aurora"/>): the sky shader draws them, the ambient gets a little green.</summary>
        public float Aurora;

        /// <summary>The state applied to the scene last (default: zeros, no beams).</summary>
        public static SceneState Current;
    }

    /// <summary>
    /// The clouds of the Rally/Sky shader and their effect on the light, from the weather (<see cref="From"/>): a lower deck
    /// (low cloud plus most of the middle layer: heaps of cumulus when broken, a flat stratus sheet when nearly closed) and
    /// high cirrus wisps with a milky veil when the high layer closes. Fractions 0..1.
    /// </summary>
    public struct CloudLook
    {
        /// <summary>Cover of the lower deck, of the cirrus, and how far the deck is a closed flat grey sheet (overcast).</summary>
        public float Deck, Cirrus, Overcast;
        /// <summary>Stratus (flat, soft-edged) rather than cumulus heaps; dark cloud bases; the milky high sheet.</summary>
        public float Stratus, Grey, Veil;
        /// <summary>The cover that blocks the sun (thin high cloud counts a third).</summary>
        public float Blocking;
        /// <summary>Direct sun and shadow multipliers (overcast: 0.1 and 0.15), ambient scale, greying of ambient and fog, exposure change (stops).</summary>
        public float Direct, Shadow, Ambient, Greying, ExposureShift;

        public static CloudLook From(in WeatherState w)
        {
            float low = Mathf.Clamp01(w.Low), mid = Mathf.Clamp01(w.Mid), high = Mathf.Clamp01(w.High);
            var c = new CloudLook();
            c.Deck = 1f - (1f - low) * (1f - 0.8f * mid);
            c.Cirrus = high;
            c.Overcast = Smooth(0.75f, 0.97f, c.Deck);
            c.Stratus = Smooth(0.55f, 0.92f, Mathf.Max(low, c.Deck * 0.9f));
            c.Grey = 0.25f + 0.6f * Mathf.Pow(c.Deck, 1.5f);
            c.Veil = Smooth(0.6f, 1f, high);
            float e = 1f - (1f - c.Deck) * (1f - 0.35f * high);
            c.Blocking = e;
            float e15 = Mathf.Pow(e, 1.5f);
            c.Direct = 1f - 0.9f * e15;
            c.Shadow = 1f - 0.85f * e15;
            c.Ambient = 1f - 0.15f * e * e;   // a cloud deck is a bright diffuse source: the shade under it is only a little darker than a clear sky's
            c.Greying = 0.7f * e;
            c.ExposureShift = -1.5f * e15;
            return c;
        }

        static float Smooth(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }
    }

    /// <summary>The day colours the look scales: the realistic preset's ambient and fog.</summary>
    public struct DayPalette
    {
        public Color AmbientSky, AmbientEquator, AmbientGround, Fog;
        public static DayPalette Default => new DayPalette
        {
            AmbientSky = new Color(0.50f, 0.60f, 0.78f),
            AmbientEquator = new Color(0.42f, 0.45f, 0.44f),
            AmbientGround = new Color(0.24f, 0.22f, 0.17f),
            Fog = new Color(0.72f, 0.78f, 0.85f),
        };
    }

    /// <summary>
    /// The look of a sun position under a weather (the prototype's clear_light() and scene(), tasks/proto/scene_state.py): pure,
    /// no Unity objects touched, so it is table-tested. Seasons (phase 3) come in as a further input later.
    /// </summary>
    public static class SceneLook
    {
        public const float NoonIntensity = 2.2f;
        /// <summary>Night ambient never falls under this share of the day's, so a dark forest is never pure black.</summary>
        public const float AmbientFloor = 0.08f;
        /// <summary>Beams show below this exposure value (the sun about 2° up on a clear day).</summary>
        public const float BeamsBelowEv = 9f;
        /// <summary>Post exposure at most this many stops up at night: dark but readable.</summary>
        public const float MaxPostExposure = 2.8f;
        /// <summary>Day adaptation (the eye / a camera's auto exposure under cloud and in twilight): this share of the stops the key light
        /// is under a clear noon's, at most <see cref="MaxDayAdapt"/> stops, fading out between civil and nautical twilight (night unchanged).</summary>
        public const float AdaptShare = 0.9f, MaxDayAdapt = 2.7f;
        /// <summary>Stops under a clear noon that are not adapted to (a clear morning, a hazy day: the look keeps its own light).</summary>
        public const float AdaptDeadband = 0.15f;
        /// <summary>The key light's weights: the sun's share (a typical surface's cosine and its shadows) and the ambient's.</summary>
        const float KeySun = 1.6f;
        /// <summary>
        /// A camera's exposure for land by day, stops (2026-12-26, tasks/report_20261226_natural_colours.md): against photos of the same materials in the same light, grass,
        /// asphalt and heath were 15–25 L too dark while the sky was right, so the sky and the haze are held back by <see cref="SkyHeld"/> of it. Fades out by civil dusk; over snow a third is left (as a camera meters it).
        /// </summary>
        public const float DayLift = 0.6f, SkyHeld = 0.75f;

        static readonly Color NightFog = new Color(0.030f, 0.038f, 0.062f);
        static readonly Color TwilightWarm = new Color(0.95f, 0.58f, 0.36f);
        static readonly Color NightTint = new Color(0.45f, 0.58f, 1.0f);

        /// <summary>Fog density at full fog (MET fog_area_fraction 100 %): this many times the style's (a 5.6 km horizon → 1.7 km).</summary>
        public const float FogThickening = 2f;

        static readonly Color OvercastGrey = new Color(0.96f, 0.98f, 1.0f);

        /// <summary>Moonlight: the full moon high in a clear sky lifts the night ambient by this share of the day's (the floor is
        /// <see cref="AmbientFloor"/>), and its key light has this intensity (the noon sun: <see cref="NoonIntensity"/>).</summary>
        public const float MoonAmbient = 0.07f, MoonKey = 0.06f;
        /// <summary>The colour of moonlight as the eye sees it at night (cool).</summary>
        public static readonly Color MoonColor = new Color(0.72f, 0.82f, 1.0f);
        /// <summary>The ambient light of the strongest northern lights (green 557.7 nm), added to the sky ambient (half to the
        /// horizon, a fifth from the ground) by the strength squared: nothing to see at normal activity, a faint green tint on
        /// snow in a strong burst (about the green of a half moon's ambient).</summary>
        public static readonly Color AuroraAmbient = new Color(0.004f, 0.018f, 0.009f);

        /// <summary>The clear-sky look (no cloud).</summary>
        public static SceneState Evaluate(in Sun sun, in DayPalette day) => Evaluate(sun, day, WeatherState.Layers(0f, 0f, 0f, 0f, WeatherSource.Chosen, 0f));

        public static SceneState Evaluate(in Sun sun, in DayPalette day, in WeatherState weather) => Evaluate(sun, Moon.None, day, weather);

        public static SceneState Evaluate(in Sun sun, in Moon moon, in DayPalette day, in WeatherState weather, float aurora = 0f)
        {
            float el = (float)sun.Apparent;
            var s = new SceneState { Sun = sun, Phase = SunPosition.PhaseOf(sun.Apparent) };
            s.ToSun = Direction(el, (float)sun.Azimuth);

            // Moon: its brightness by phase, rising over the horizon and thinned by the air mass (like the sun's colour); the
            // weather takes most of its direct light and some of its glow.
            var cl = CloudLook.From(weather);
            float mel = (float)moon.Apparent;
            if (!(mel >= -90f)) mel = -90f;   // NaN from a broken input: no moon
            s.Moon = moon;
            s.ToMoon = Direction(mel, (float)moon.Azimuth);
            if (!(s.ToMoon.sqrMagnitude > 0.5f)) s.ToMoon = Vector3.down;
            float moonUp = Smooth(-1.1f, 2f, mel) * Mathf.Exp(-0.1f * (AirMass(Mathf.Max(mel, 0f)) - 1f));
            s.MoonLight = Mathf.Clamp01((float)moon.PhaseBrightness * moonUp);
            if (!(s.MoonLight >= 0f)) s.MoonLight = 0f;   // NaN from a broken input: no moon
            float moonDiffuse = s.MoonLight * (1f - 0.7f * cl.Blocking);
            s.MoonIntensity = MoonKey * s.MoonLight * cl.Direct;
            s.MoonShadow = 0.7f * cl.Shadow * Smooth(2f, 8f, mel);

            // Sun colour: the blue and green are thinned along the air mass (Kasten-Young) relative to the zenith: white
            // at noon, gold at 5°, orange-red on the horizon. Intensity fades to 0 as the disc sets (−0.833°).
            float am = AirMass(Mathf.Max(el, 0f));
            float k = am - 1f;
            s.SunColor = new Color(1f, 0.985f * Mathf.Exp(-0.035f * k), 0.95f * Mathf.Exp(-0.07f * k));
            s.SunIntensity = NoonIntensity * Smooth(-0.833f, 10f, el) * Mathf.Exp(-0.03f * k);
            s.ShadowStrength = Smooth(0f, 2f, el);   // long shadows under 2° alias with 4 cascades: fade them out

            // Ambient: the day's trilight scaled from the night floor to 1, bluer as the sun goes down.
            float amb = Mathf.Lerp(AmbientFloor, 1f, Smooth(-12f, 12f, el)) + MoonAmbient * moonDiffuse * (1f - Smooth(-6f, 6f, el));
            var tint = Color.Lerp(NightTint, Color.white, Smooth(-8f, 5f, el));
            s.AmbientSky = day.AmbientSky * tint * amb;
            s.AmbientEquator = day.AmbientEquator * tint * amb;
            s.AmbientGround = day.AmbientGround * tint * amb;

            // Fog = the horizon: the day colour, a warm band around sunrise and sunset, deep blue at night (no feedback
            // on its own previous value, so it always comes back to the day colour).
            float d = Smooth(-12f, 8f, el);
            float band = Smooth(-8f, 0f, el) * (1f - Smooth(2f, 15f, el));
            var fog = Color.Lerp(NightFog * (1f + 1.5f * moonDiffuse), day.Fog, d);
            s.FogColor = Color.Lerp(fog, TwilightWarm * Mathf.Max(fog.maxColorComponent, 0.05f), 0.45f * band);

            // Sky: the atmosphere keeps scattering light through civil twilight (the shader thins it itself), stars fade in.
            // Its colour stops reddening at 6° (the shader's Rayleigh term reddens the sky by the sun itself; a red source
            // would leave no blue for the twilight zenith).
            float ks = AirMass(Mathf.Max(el, 6f)) - 1f;
            s.SkyLight = new Color(1f, 0.985f * Mathf.Exp(-0.035f * ks), 0.95f * Mathf.Exp(-0.07f * ks)) * (NoonIntensity * Smooth(-12f, 4f, el));
            s.SkyDay = Smooth(-14f, 2f, el);

            s.ExposureEv = Mathf.Lerp(-1f, 14f, Smooth(-14f, 12f, el));
            s.Reflection = amb;

            // Weather: cloud dims the sun and softens its shadows, the ambient goes flatter and greyer, the fog greyer and (with
            // fog or low cloud) denser; the scene gets darker, which the exposure partly makes up. Clouds stay lit by the sun's
            // colour at dawn and dusk (the sky shader takes SkyLight) and go dark at night.
            s.Weather = weather;
            s.Clouds = cl;
            s.SunIntensity *= cl.Direct;
            s.ShadowStrength *= cl.Shadow;
            s.AmbientSky = Grey(s.AmbientSky, cl.Greying) * cl.Ambient;
            s.AmbientEquator = Grey(s.AmbientEquator, cl.Greying) * cl.Ambient;
            s.AmbientGround = Grey(s.AmbientGround, cl.Greying * 0.5f) * cl.Ambient;
            s.FogColor = Grey(s.FogColor, cl.Greying) * Mathf.Lerp(1f, 0.85f, cl.Blocking);
            s.FogDensityScale = 1f + FogThickening * Mathf.Clamp01(weather.Fog) + 0.25f * Mathf.Clamp01(weather.Low) + Precipitation.FogThickening(weather);   // rain and snow shorten the view (0 when dry)
            s.Reflection *= cl.Ambient;
            s.ExposureEv += cl.ExposureShift;
            s.NightExposure = Mathf.Clamp((13f - s.ExposureEv) * 0.2f, 0f, MaxPostExposure);
            s.KeyLight = KeyLight(s.SunIntensity, s.SunColor, s.AmbientSky, s.AmbientEquator);
            s.DayAdapt = DayAdaptation(s.KeyLight, el);
            s.PostExposure = Mathf.Max(s.NightExposure, s.DayAdapt);
            // The sky is taken down against the night's lift only: under cloud and in twilight it brightens with the land, as a camera sees it.
            s.SkyDim = 0.5f * s.NightExposure;
            s.DayLift = DayLift * Smooth(-6f, 6f, el);
            s.SkyHold = SkyHeld * s.DayLift;
            s.HeadlightBeams = s.ExposureEv < BeamsBelowEv;
            // Northern lights (Aurora.For: already faded by darkness and cloud): a little green light from the sky.
            s.Aurora = aurora >= 0f ? Mathf.Min(aurora, 1f) : 0f;   // NaN → 0
            float a2 = s.Aurora * s.Aurora;
            s.AmbientSky += AuroraAmbient * a2;
            s.AmbientEquator += AuroraAmbient * (0.5f * a2);
            s.AmbientGround += AuroraAmbient * (0.2f * a2);
            return s;
        }

        /// <summary>The key light a camera meters: the sun on a typical surface (<c>KeySun</c> of its intensity, by its colour's luminance)
        /// plus the luminance of the mean of the sky and horizon ambient.</summary>
        public static float KeyLight(float sunIntensity, Color sunColor, Color ambientSky, Color ambientEquator)
        {
            float amb = 0.5f * (Lum(ambientSky) + Lum(ambientEquator));
            return Mathf.Max(0f, KeySun * sunIntensity * Lum(sunColor) + amb);
        }

        /// <summary>The key light of a clear noon with the default palette (the reference the adaptation measures against).</summary>
        public static readonly float ClearNoonKey = KeyLight(NoonIntensity, Color.white, DayPalette.Default.AmbientSky, DayPalette.Default.AmbientEquator);

        /// <summary>
        /// The eye's adaptation to a dull day (stops up): <see cref="AdaptShare"/> of the stops the key light is under a clear noon's (less a small
        /// <see cref="AdaptDeadband"/>),
        /// clamped to 0..<see cref="MaxDayAdapt"/>, and only while the sun is above about −9° (gone by nautical twilight, so the night
        /// keeps its own rule: stars, lamps, headlights and the northern lights read as before). A clear day gives ~0.
        /// </summary>
        public static float DayAdaptation(float keyLight, float sunElDeg)
        {
            if (!(keyLight > 1e-4f)) keyLight = 1e-4f;
            float stops = AdaptShare * (Mathf.Log(ClearNoonKey / keyLight, 2f) - AdaptDeadband);
            return Mathf.Clamp(stops, 0f, MaxDayAdapt) * Smooth(-9f, -3f, sunElDeg);
        }

        static float Lum(Color c) => 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;

        /// <summary>Unit vector (Unity world: +z north, +x east, +y up) of an elevation and an azimuth clockwise from north, degrees.</summary>
        public static Vector3 Direction(float elevationDeg, float azimuthDeg)
        {
            float er = elevationDeg * Mathf.Deg2Rad, ar = azimuthDeg * Mathf.Deg2Rad;
            return new Vector3(Mathf.Cos(er) * Mathf.Sin(ar), Mathf.Sin(er), Mathf.Cos(er) * Mathf.Cos(ar));
        }

        /// <summary>A colour moved towards a neutral grey of the same brightness (overcast light has no blue sky in it).</summary>
        static Color Grey(Color c, float amount)
        {
            float y = 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;
            return Color.Lerp(c, OvercastGrey * y, Mathf.Clamp01(amount));
        }

        /// <summary>Relative air mass at an elevation (Kasten and Young 1989): 1 overhead, about 38 on the horizon.</summary>
        public static float AirMass(float elevationDeg)
        {
            float z = 90f - elevationDeg;
            return 1f / (Mathf.Cos(z * Mathf.Deg2Rad) + 0.50572f * Mathf.Pow(96.07995f - z, -1.6364f));
        }

        static float Smooth(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }
    }
}
