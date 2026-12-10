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

        public static AuroraState For(DateTime utc, double lat, double lon, float sunElevationDeg, float cloudCover, int seed = 0, bool force = false)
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
            if (force) { u = 0f; margin = 1f; }
            else margin = Mathf.Clamp01((a.Chance - u) / 0.12f);
            a.NightActive = force || u < a.Chance;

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

            // The oval: north of Tromsø (70.5°) at a quiet night's edge, overhead there on a middling one (69.5°), over Helgeland on the
            // biggest (66.5°), and a little further south in a burst.
            float q = 1f - u;
            float ovalLat = 72f - 5.5f * q * q - 0.7f * burst;
            a.NorthKm = Mathf.Clamp((ovalLat - (float)lat) * 111.2f, -1500f, 1500f);

            float el = float.IsNaN(sunElevationDeg) ? 90f : sunElevationDeg;
            float dark = 1f - Smooth(DarkFullDeg, DarkStartDeg, el);
            float cover = float.IsNaN(cloudCover) ? 1f : cloudCover;
            float clear = 1f - Smooth(CloudFadeFrom, CloudGone, cover);
            a.Strength = Mathf.Clamp01(a.Activity * dark * clear);
            return a;
        }

        /// <summary>The debug link switch <c>&amp;aurora=1</c>: an active night wherever it is dark and clear.</summary>
        public static bool ForcedByQuery(string query)
        {
            if (string.IsNullOrEmpty(query)) return false;
            foreach (var part in query.TrimStart('?').Split('&'))
                if (part == "aurora=1" || part == "aurora=on" || part == "aurora") return true;
            return false;
        }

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
