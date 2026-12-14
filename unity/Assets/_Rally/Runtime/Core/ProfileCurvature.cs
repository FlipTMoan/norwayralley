using System.Collections.Generic;
using Unity.Mathematics;

namespace Rally.Core
{
    /// <summary>
    /// How round a road's long section is (plan_20261212_embankment §3.2, check-road-surface-norms "no kink"): the vertical-curve
    /// radius at each sample of a graded line and the grade change over 10 m, against the N100 floor for the road's design speed.
    /// A measure only (PreviewShots -previewEmbank, RoadProfileCurvatureTests): the fit's smoothness is a cut-off wavelength
    /// (RoadNetwork.CutoffM), not a radius, and the real road may be steeper than the norm.
    /// </summary>
    public static class ProfileCurvature
    {
        /// <summary>
        /// Signed vertical-curve radius (m) at the middle of three samples (station, height): the mean spacing over the grade change.
        /// Positive in a sag (the grade rises), negative on a crest; +∞ on a straight grade.
        /// </summary>
        public static double Radius(double s0, double h0, double s1, double h1, double s2, double h2)
        {
            if (!(s1 > s0) || !(s2 > s1)) return double.PositiveInfinity;
            double dg = (h2 - h1) / (s2 - s1) - (h1 - h0) / (s1 - s0);
            if (math.abs(dg) < 1e-12) return double.PositiveInfinity;
            return 0.5 * (s2 - s0) / dg;
        }

        /// <summary>
        /// Grade change (rise per metre) at station <paramref name="s"/>: the mean grade over the <paramref name="window"/> metres after
        /// it minus the mean grade over the window before it (heights interpolated linearly between samples). NaN near the ends.
        /// </summary>
        public static double GradeChange(IReadOnlyList<double> st, IReadOnlyList<double> h, double s, double window = 10)
        {
            int n = st.Count;
            if (n < 2 || s - window < st[0] - 1e-9 || s + window > st[n - 1] + 1e-9) return double.NaN;
            double y0 = At(st, h, s - window), y1 = At(st, h, s), y2 = At(st, h, s + window);
            return (y2 - y1) / window - (y1 - y0) / window;
        }

        /// <summary>Height at station <paramref name="s"/> by linear interpolation (clamped to the ends).</summary>
        public static double At(IReadOnlyList<double> st, IReadOnlyList<double> h, double s)
        {
            int n = st.Count;
            if (s <= st[0]) return h[0];
            if (s >= st[n - 1]) return h[n - 1];
            int lo = 0, hi = n - 1;
            while (hi - lo > 1) { int m = (lo + hi) >> 1; if (st[m] <= s) lo = m; else hi = m; }
            double t = (s - st[lo]) / math.max(1e-12, st[hi] - st[lo]);
            return h[lo] + (h[hi] - h[lo]) * t;
        }

        /// <summary>
        /// The design speed (km/h) the survey judges a road by: its <c>maxspeed</c> when tagged, else a typical limit for its class
        /// (motorway 110, trunk 90, primary / secondary 80, tertiary / unclassified 60, track 40, streets 50, service 30).
        /// </summary>
        public static int DesignKmh(string highway, int maxspeed)
        {
            if (maxspeed > 0) return maxspeed;
            switch (highway)
            {
                case "motorway": case "motorway_link": return 110;
                case "trunk": case "trunk_link": return 90;
                case "primary": case "primary_link": case "secondary": case "secondary_link": return 80;
                case "tertiary": case "tertiary_link": case "unclassified": return 60;
                case "track": return 40;
                case "service": return 30;
                default: return 50;
            }
        }

        /// <summary>
        /// The smallest crest and sag radius (m) N100 allows at a design speed (plan_20261212_embankment §1: the low end of each range;
        /// hearing drafts, verify against the edition in force): 60 km/h (Hø2) 900 / 600, 80 km/h (Hø1) 2300 / 1000, 90 km/h (H3)
        /// 5300 / 2600, 100 km/h (H3) 7500 / 3100; streets at 50 km/h sag 400, minor local roads crest 1100 / sag 400 (used up to
        /// 50 km/h with the crest lowered to 600: interpolated, not found in the text); 70 km/h interpolated (1600 / 800).
        /// </summary>
        public static void N100Floor(int kmh, out double crest, out double sag)
        {
            if (kmh <= 50) { crest = 600; sag = 400; }
            else if (kmh <= 60) { crest = 900; sag = 600; }
            else if (kmh <= 70) { crest = 1600; sag = 800; }
            else if (kmh <= 80) { crest = 2300; sag = 1000; }
            else if (kmh <= 90) { crest = 5300; sag = 2600; }
            else { crest = 7500; sag = 3100; }
        }

        /// <summary>
        /// Radii of a whole graded line (station per sample): the signed radius at every inner sample (ends: +∞), and how many are under
        /// the N100 floor for <paramref name="kmh"/> as crests / sags.
        /// </summary>
        public static double[] Radii(IReadOnlyList<double> st, IReadOnlyList<double> h, int kmh, out int crestsUnder, out int sagsUnder)
        {
            int n = st.Count;
            var r = new double[n];
            crestsUnder = sagsUnder = 0;
            N100Floor(kmh, out double crest, out double sag);
            for (int i = 0; i < n; i++)
            {
                r[i] = i == 0 || i == n - 1 ? double.PositiveInfinity : Radius(st[i - 1], h[i - 1], st[i], h[i], st[i + 1], h[i + 1]);
                if (r[i] < 0 && -r[i] < crest) crestsUnder++;
                else if (r[i] > 0 && r[i] < sag) sagsUnder++;
            }
            return r;
        }
    }
}
