using System;
using System.Globalization;

namespace Rally.Gameplay
{
    /// <summary>What a speed camera's measurement costs (<see cref="SpeedFines.Assess"/>).</summary>
    public readonly struct SpeedFine
    {
        public readonly int LimitKmh;
        /// <summary>The speed the camera measured, km/h (rounded down for the message).</summary>
        public readonly double MeasuredKmh;
        /// <summary>The speed after the measuring deduction, decimals cut (the speed on the fine).</summary>
        public readonly int RegisteredKmh;
        /// <summary><see cref="RegisteredKmh"/> − <see cref="LimitKmh"/>; ≤ 0 is no offence.</summary>
        public readonly int OverKmh;
        /// <summary>The forenklet forelegg in NOK; 0 when none (no offence, or <see cref="Reported"/>).</summary>
        public readonly int Nok;
        /// <summary>Prikker (licence penalty points).</summary>
        public readonly int Points;
        /// <summary>Beyond the forelegg table: reported to the police (anmeldt), licence seized (førerkortbeslag).</summary>
        public readonly bool Reported;

        public SpeedFine(int limit, double measured, int registered, int nok, int points, bool reported)
        { LimitKmh = limit; MeasuredKmh = measured; RegisteredKmh = registered; OverKmh = registered - limit; Nok = nok; Points = points; Reported = reported; }

        public bool Offence => LimitKmh > 0 && OverKmh > 0;

        /// <summary>"NOK 5 950 · 2 PRIKKER", "ANMELDT – FØRERKORTBESLAG", or "" without an offence.</summary>
        public string Outcome => !Offence ? "" : Reported ? "ANMELDT – FØRERKORTBESLAG"
            : "NOK " + SpeedFines.Nok(Nok) + (Points > 0 ? $" · {Points} PRIKKER" : "");
    }

    /// <summary>
    /// The Norwegian speeding fines in force in 2026, as data in one place. Source: Forskrift om forenklet forelegg i
    /// vegtrafikksaker (FOR-1990-06-29-492) § 1 nr. 1, last amended by FOR-2026-02-06-147, in force 15.02.2026
    /// (https://lovdata.no/dokument/SF/forskrift/1990-06-29-492, read 2026-11-23). Beyond the table there is no forenklet
    /// forelegg: the case is reported (anmeldt) and the licence is seized. Prikker: Forskrift om prikkbelastning, as listed by
    /// Statens vegvesen (https://www.vegvesen.no/forerkort/har-forerkort/prikker/, read 2026-11-23).
    /// The measured speed first loses the measuring deduction: 3 km/h up to 100 km/h (Vegdirektoratet: the boxes carry a
    /// "teknisk feilmargin på tre km/t"), 3 % above 100 km/h; decimals are cut in the driver's favour.
    /// </summary>
    public static class SpeedFines
    {
        /// <summary>The § 1 nr. 1 rates per started 5 km/h over the limit (letters a–e), where the limit is 60 km/h or lower.</summary>
        public static readonly int[] UpTo60 = { 1250, 3350, 5950, 8650, 13450 };
        /// <summary>Letters j–p, where the limit is 70 km/h or higher (up to 35 km/h over).</summary>
        public static readonly int[] From70 = { 1250, 3350, 5350, 7450, 10100, 13450, 16050 };
        /// <summary>Letter q: 36 to 40 km/h over on a motorway (motorveg) with a limit of 90 km/h or higher.</summary>
        public const int MotorwayTop = 16700;
        public const double DeductKmh = 3, DeductFraction = 0.03, DeductSwitchKmh = 100;

        /// <summary>The speed on the fine: the measurement less the deduction, decimals cut; never negative.</summary>
        public static int Registered(double measuredKmh)
        {
            double v = measuredKmh <= DeductSwitchKmh ? measuredKmh - DeductKmh : measuredKmh * (1 - DeductFraction);
            return Math.Max(0, (int)Math.Floor(v + 1e-9));
        }

        /// <summary>
        /// The fine for <paramref name="measuredKmh"/> where the limit is <paramref name="limitKmh"/>; <paramref name="motorway"/>
        /// opens letter q (the game counts a limit of 100 km/h or more as a motorway: OSM classes are not kept on the road query).
        /// </summary>
        public static SpeedFine Assess(int limitKmh, double measuredKmh, bool motorway)
        {
            int reg = Registered(measuredKmh), over = reg - limitKmh;
            if (limitKmh <= 0 || over <= 0) return new SpeedFine(limitKmh, measuredKmh, reg, 0, 0, false);
            bool low = limitKmh <= 60;
            var table = low ? UpTo60 : From70;
            int band = (over - 1) / 5;   // 1–5 → 0, 6–10 → 1 …
            int nok = band < table.Length ? table[band] : !low && motorway && limitKmh >= 90 && over <= 40 ? MotorwayTop : 0;
            int points = low ? (over >= 16 ? 3 : over >= 11 ? 2 : 0) : (over >= 21 ? 3 : over >= 16 ? 2 : 0);
            if (nok == 0) return new SpeedFine(limitKmh, measuredKmh, reg, 0, 0, true);
            return new SpeedFine(limitKmh, measuredKmh, reg, nok, points, false);
        }

        /// <summary>12450 → "12 450" (Norwegian thousands with a space).</summary>
        public static string Nok(int nok)
        {
            var nf = (NumberFormatInfo)CultureInfo.InvariantCulture.NumberFormat.Clone();
            nf.NumberGroupSeparator = " ";
            return nok.ToString("#,0", nf);
        }
    }
}
