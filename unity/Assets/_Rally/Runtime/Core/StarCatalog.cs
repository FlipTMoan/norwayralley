using System;
using UnityEngine;

namespace Rally.Core
{
    /// <summary>One star: J2000 position (moved to epoch 2026.0 by its proper motion), visual magnitude and B−V colour index.</summary>
    public readonly struct Star
    {
        public readonly float Ra, Dec, Mag, BV;
        public Star(float ra, float dec, float mag, float bv) { Ra = ra; Dec = dec; Mag = mag; BV = bv; }
    }

    /// <summary>
    /// The naked-eye sky: the Yale Bright Star Catalogue (BSC5, Hoffleit &amp; Warren 1991, via NASA HEASARC) to V 6.5, baked by
    /// bake/bake_stars.py into Resources/Sky/bsc5.bytes (6 bytes a star, brightest first; the format is in the script).
    /// </summary>
    public static class StarCatalog
    {
        /// <summary>The stars of a baked file; an unreadable file gives none (no sky is better than a crash).</summary>
        public static Star[] Decode(byte[] b)
        {
            if (b == null || b.Length < 8 || b[0] != 'R' || b[1] != 'S' || b[2] != 'T' || b[3] != 'R' || U16(b, 4) != 1) return Array.Empty<Star>();
            int n = U16(b, 6);
            if (b.Length < 8 + 6 * n) return Array.Empty<Star>();
            var s = new Star[n];
            for (int i = 0, o = 8; i < n; i++, o += 6)
                s[i] = new Star(U16(b, o) * (360f / 65536f), (short)U16(b, o + 2) * (90f / 32767f), b[o + 4] / 20f - 2f, (sbyte)b[o + 5] / 50f);
            return s;
        }

        static int U16(byte[] b, int o) => b[o] | (b[o + 1] << 8);

        /// <summary>
        /// The colour of a star from its B−V index (linear RGB, brightest channel 1): the temperature by Ballesteros (2012), its
        /// blackbody colour by Tanner Helland's fit, then halfway to white (to the eye only the brightest stars show colour):
        /// blue-white for hot stars (Rigel, −0.03), white (Vega, 0.0), yellow (the sun, 0.65), orange (Arcturus 1.23, Betelgeuse 1.85).
        /// </summary>
        public static Color Colour(float bv)
        {
            bv = Mathf.Clamp(bv, -0.4f, 2.0f);
            float k = 4600f * (1f / (0.92f * bv + 1.7f) + 1f / (0.92f * bv + 0.62f)) / 100f;
            float r = k <= 66 ? 255 : 329.698727446f * Mathf.Pow(k - 60, -0.1332047592f);
            float g = k <= 66 ? 99.4708025861f * Mathf.Log(k) - 161.1195681661f : 288.1221695283f * Mathf.Pow(k - 60, -0.0755148492f);
            float bl = k >= 66 ? 255 : k <= 19 ? 0 : 138.5177312231f * Mathf.Log(k - 10) - 305.0447927307f;
            var c = new Color(Mathf.Clamp01(r / 255f), Mathf.Clamp01(g / 255f), Mathf.Clamp01(bl / 255f));
            c = Color.Lerp(c, Color.white, 0.5f).linear;
            float max = Mathf.Max(c.r, Mathf.Max(c.g, c.b));
            return max > 0 ? c / max : Color.white;
        }
    }
}
