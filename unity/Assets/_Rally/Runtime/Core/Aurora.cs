using System;
using UnityEngine;

namespace Rally.Core
{
    /// <summary>The northern lights at one moment and place (<see cref="Aurora.For"/>).</summary>
    public struct AuroraState
    {
        /// <summary>How strong they are as seen, 0..1: <see cref="Activity"/> × darkness × clear sky (the sky shader and the ambient take it).</summary>
        public float Strength;
        /// <summary>The aurora's own brightness now, 0..1, before darkness and cloud (0 on a quiet night here).</summary>
        public float Activity;
        /// <summary>The chance of an active night here at this date (latitude, season, equinoxes), 0..0.75.</summary>
        public float Chance;
        /// <summary>Whether tonight is an active night here (or forced).</summary>
        public bool NightActive;
        /// <summary>Distance of the main curtain towards magnetic north, km (negative: in the southern sky).</summary>
        public float NorthKm;
        /// <summary>Azimuth of magnetic north (the great-circle bearing to the geomagnetic pole), degrees clockwise from north.</summary>
        public float PoleAzimuthDeg;
        /// <summary>0..1 per night: the shader's fold and ray phases.</summary>
        public float Phase;
        /// <summary>The night (days since 2000-01-01 of the local evening): the same from local noon to the next noon.</summary>
        public long Night;
    }

    /// <summary>
    /// The northern lights (owner 2026-12-10: "north of Trondheim, during winter months and clear skies, a chance of northern
    /// lights"). Pure and deterministic: the night is drawn from its date (the local evening) and an optional seed, so a reload
    /// and a friends room see the same night. One activity draw u per night is shared by every place (geomagnetic activity is
    /// global): a night is active where u is under the place's chance, so the big nights reach south and the far north sees most
    /// nights. Through an active night the light swells towards magnetic midnight (~22:45 local solar time in Norway) with three
    /// substorm bursts (fast rise, half-hour decay); the oval (the curtains) lies north of Tromsø on quiet nights and moves south on
    /// big ones. Seen only when it is dark (the sun below −8°, full below −14°, where the sky shader's night is complete) and
    /// faded by cloud (none under an overcast deck).
    /// </summary>
    public static class Aurora
    {
        /// <summary>No aurora with the sun above this (nautical twilight is too bright); full below <see cref="DarkFullDeg"/>.</summary>
        public const float DarkStartDeg = -8f, DarkFullDeg = -14f;
        /// <summary>The chance of an active night rises from 0 at this latitude (Trondheim) to <see cref="MaxChance"/> at <see cref="FullLat"/> (Tromsø).</summary>
        public const float SouthLimitLat = 63.4f, FullLat = 69.5f, MaxChance = 0.75f;
        /// <summary>The season: full within this many days of the winter solstice (12 Sep – 31 Mar), none beyond <see cref="SeasonEndDays"/>.</summary>
        public const float SeasonFullDays = 100f, SeasonEndDays = 125f;
        /// <summary>Cloud cover (CloudLook.Blocking) from which the aurora fades, and where it is gone.</summary>
        public const float CloudFadeFrom = 0.2f, CloudGone = 0.85f;
        /// <summary>The geomagnetic (dipole) north pole, IGRF 2025.</summary>
        public const double PoleLat = 80.8, PoleLon = -72.7;
        /// <summary>Magnetic midnight in Norway, hours of local solar time after noon (22:45).</summary>
        public const float MagneticMidnight = 10.75f;

        static readonly DateTime Epoch = new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        public static AuroraState For(DateTime utc, double lat, double lon, float sunElevationDeg, float cloudCover, int seed = 0, bool? force = null)
        {
            var a = new AuroraState();
            if (double.IsNaN(lat) || double.IsInfinity(lat)) lat = 0;
            if (double.IsNaN(lon) || double.IsInfinity(lon)) lon = 0;
            // The night: local solar days, switching at local noon.
            double localDays = (utc - Epoch).TotalDays + lon / 360.0 - 0.5;
            long night = (long)Math.Floor(localDays);
            float hoursSinceNoon = (float)((localDays - night) * 24.0);
            a.Night = night;
            a.Phase = U(night, seed, 7);
            a.PoleAzimuthDeg = PoleBearing(lat, lon);

            int doy = utc.DayOfYear;
            float fromSolstice = Mathf.Repeat(doy - 355f, 365.25f);
            fromSolstice = Mathf.Min(fromSolstice, 365.25f - fromSolstice);
            float season = 1f - Smooth(SeasonFullDays, SeasonEndDays, fromSolstice);
            float equinox = 0.85f + 0.15f * Mathf.Cos(4f * Mathf.PI * (doy - 80f) / 365.25f);
            a.Chance = MaxChance * Smooth(SouthLimitLat, FullLat, (float)lat) * season * equinox;

            float u = U(night, seed, 1);
            float margin;
            if (force == true) { u = 0f; margin = 1f; }
            else margin = Mathf.Clamp01((a.Chance - u) / 0.12f);
            a.NightActive = force ?? u < a.Chance;

            // Through the night: a swell towards magnetic midnight and three substorm bursts.
            float dm = (hoursSinceNoon - MagneticMidnight) / 3f;
            float env = Mathf.Exp(-dm * dm);
            float burst = 0f;
            for (int k = 0; k < 3; k++)
            {
                float tc = MagneticMidnight + (U(night, seed, 10 + k) - 0.5f) * 7f;
                float amp = 0.4f + 0.6f * U(night, seed, 20 + k);
                float dt = hoursSinceNoon - tc;
                float b = dt < 0f ? Mathf.Exp(-(dt / 0.15f) * (dt / 0.15f)) : Mathf.Exp(-dt / 0.6f);
                burst = Mathf.Max(burst, amp * b);
            }
            a.Activity = a.NightActive ? Mathf.Clamp01(margin * (0.3f + 0.35f * env + 0.75f * burst)) : 0f;
            if (force == true) a.Activity = Mathf.Max(a.Activity, ChosenActivity);   // chosen: the whole dark night, not only near midnight

            // The oval: north of Tromsø (70.5°) at a quiet night's edge, overhead there on a middling one (69.5°), over Helgeland on the
            // biggest (66.5°), and a little further south in a burst.
            float q = 1f - u;
            float ovalLat = 72f - 5.5f * q * q - 0.7f * burst;
            a.NorthKm = Mathf.Clamp((ovalLat - (float)lat) * 111.2f, -1500f, force == true ? ChosenNorthKm : 1500f);

            float el = float.IsNaN(sunElevationDeg) ? 90f : sunElevationDeg;
            float dark = 1f - Smooth(DarkFullDeg, DarkStartDeg, el);
            float cover = float.IsNaN(cloudCover) ? 1f : cloudCover;
            float clear = 1f - Smooth(CloudFadeFrom, CloudGone, cover);
            a.Strength = Mathf.Clamp01(a.Activity * dark * clear);
            return a;
        }

        /// <summary>NORTHERN LIGHTS: ON (owner 2026-12-24: "In weather selector allow toggle for northern lights"): at least this strong all night, and in the south as in a great
        /// storm, no farther north than this (km), so they stand high in the sky in Oslo too.</summary>
        public const float ChosenActivity = 0.7f, ChosenNorthKm = 250f;

        /// <summary>The choice under WEATHER: AUTO (null: by place, season and night, as in nature), ON, OFF; localStorage <c>rally.aurora</c>, link <c>&amp;aurora=1|0</c>.</summary>
        public static readonly string[] Names = { "AUTO", "ON", "OFF" };
        public static int Index(bool? choice) => choice == null ? 0 : choice.Value ? 1 : 2;
        public static bool? FromIndex(int i) => i == 1 ? true : i == 2 ? false : (bool?)null;
        public static string ToQuery(bool? choice) => choice == null ? null : choice.Value ? "1" : "0";
        public static bool? Parse(string text) => text switch { "1" => true, "on" => true, "0" => false, "off" => false, _ => null };

        /// <summary>A link's <c>&amp;aurora=1</c> (ON) or <c>0</c> (OFF); null when it does not say.</summary>
        public static bool? ForcedByQuery(string query)
        {
            foreach (var part in (query ?? "").TrimStart('?').Split('&'))
                if (part == "aurora") return true;
                else if (part.StartsWith("aurora=", StringComparison.Ordinal)) return Parse(part.Substring(7).ToLowerInvariant());
            return null;
        }

        /// <summary>Why ON shows nothing here and now: the sun, then the clouds; null when they show.</summary>
        public static string Hidden(float sunElevationDeg, float cloudCover)
            => sunElevationDeg > DarkStartDeg ? "WHEN IT IS DARK (TIME: NIGHT, NOT IN THE LIGHT SUMMER)" : cloudCover > 0.5f ? "UNDER A CLEAR SKY (WEATHER: CLEAR)" : null;

        /// <summary>Great-circle bearing to the geomagnetic north pole, degrees clockwise from north (Tromsø ≈ −25°).</summary>
        public static float PoleBearing(double lat, double lon)
        {
            double p1 = lat * Math.PI / 180, p2 = PoleLat * Math.PI / 180, dl = (PoleLon - lon) * Math.PI / 180;
            double y = Math.Sin(dl) * Math.Cos(p2), x = Math.Cos(p1) * Math.Sin(p2) - Math.Sin(p1) * Math.Cos(p2) * Math.Cos(dl);
            double b = Math.Atan2(y, x) * 180 / Math.PI;
            return double.IsNaN(b) ? 0f : (float)b;
        }

        /// <summary>A uniform 0..1 from the night, the seed and a stream number (integer hash: the same on every platform).</summary>
        static float U(long night, int seed, int stream)
        {
            uint x = (uint)night * 0x9E3779B1u ^ (uint)seed * 0x85EBCA77u ^ (uint)stream * 0xC2B2AE3Du;
            x ^= x >> 16; x *= 0x7FEB352Du; x ^= x >> 15; x *= 0x846CA68Bu; x ^= x >> 16;
            return (x >> 8) / 16777216f;
        }

        static float Smooth(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }
    }
}
