using Unity.Mathematics;

namespace Rally.Gameplay
{
    /// <summary>One position from the device (GPS tracking mode, tasks/plan_20261226_gps_tracking.md), in the game's terms.</summary>
    public struct GpsFix
    {
        /// <summary>Seconds on the page's clock (geo.jslib); when the device measured it, not when it came.</summary>
        public double Time;
        /// <summary>EPSG:25833 east, north.</summary>
        public double2 P;
        /// <summary>The browser's accuracy (m, about two of three fixes are nearer than this).</summary>
        public double Accuracy;
        /// <summary>m/s; NaN when the browser gives none.</summary>
        public double Speed;
        /// <summary>The way it goes (unit, east and north, grid north); zero when the browser gives none.</summary>
        public double2 Course;
        /// <summary>Where the screen's back looks (unit, east and north; the compass), zero unknown: which way a car faces that has not moved yet.</summary>
        public double2 Facing;
        /// <summary>How well the course is known (rad); set by <see cref="GpsFilter"/>.</summary>
        public double CourseSigma;
        /// <summary>The car stands; set by <see cref="GpsFilter"/>.</summary>
        public bool Still;
        /// <summary>As the browser gave it: no speed to speak of (<see cref="GpsFilter.StillSpeed"/>).</summary>
        public readonly bool Stands => Speed < GpsFilter.StillSpeed;
        /// <summary>The position's error per axis (m) the filters count with.</summary>
        public double Sigma => math.clamp(Accuracy / 1.5, 3.0, 40.0);
    }

    /// <summary>
    /// The raw fixes made fit for use: what is too vague, repeated or out of the way is dropped (<see cref="Take"/>), a speed or course the browser
    /// does not give is told from the positions, a standing car stands (a phone at a red light still wanders by metres), and the plain
    /// position is smoothed for where there is no road (<see cref="P"/>, <see cref="V"/>: a car park, a ferry). Pure, for tests.
    /// </summary>
    public sealed class GpsFilter
    {
        /// <summary>A fix vaguer than this (m) says nothing about a road.</summary>
        public const double WorstAccuracy = 100;
        /// <summary>No car goes from one fix to the next faster than this (m/s) beyond the fixes' own errors.</summary>
        public const double TopSpeed = 80;
        /// <summary>Slower than this (m/s) the car stands, and until it is faster than <see cref="MoveSpeed"/>.</summary>
        public const double StillSpeed = 0.6, MoveSpeed = 1.2;
        /// <summary>Seconds of positions a missing course or speed is told from.</summary>
        const double Back = 4;

        public bool Has { get; private set; }
        /// <summary>The last fix taken lies out of reach of the ones before it, and the next one said the same: a leap.</summary>
        public bool Leapt { get; private set; }
        public GpsFix Last { get; private set; }
        /// <summary>The smoothed position and velocity.</summary>
        public double2 P { get; private set; }
        public double2 V { get; private set; }
        double ppp, ppv, pvv;
        GpsFix strayed; bool hasStrayed, still;
        double2 stoodAt;
        readonly System.Collections.Generic.List<GpsFix> recent = new System.Collections.Generic.List<GpsFix>();

        /// <summary>One raw fix; false when it is dropped. <paramref name="f"/> comes back with speed, course and <see cref="GpsFix.Still"/> filled in as far as they are known.</summary>
        public bool Take(ref GpsFix f)
        {
            if (!(f.Accuracy <= WorstAccuracy) || Has && f.Time <= Last.Time + 0.05) return false;
            double dt = Has ? f.Time - Last.Time : 0;
            Leapt = false;
            // The last position said again (some phones do that when the signal goes) is no news; a car that stands says it too.
            if (Has && math.all(f.P == Last.P) && Last.Speed > 2) return false;
            if (Has && dt < 30 && math.distance(f.P, Last.P) - f.Accuracy - Last.Accuracy > TopSpeed * dt)
            {
                // Out of the way: a stray one, unless the next fix says the same.
                bool again = hasStrayed && math.distance(f.P, strayed.P) - f.Accuracy - strayed.Accuracy < TopSpeed * math.max(f.Time - strayed.Time, 0.5);
                strayed = f; hasStrayed = true;
                if (!again) return false;
                Has = false; Leapt = true;
            }
            hasStrayed = false;
            if (!Has || dt > 10) { recent.Clear(); ppp = double.NaN; stoodAt = f.P; still = false; }
            recent.Add(f);
            while (recent.Count > 2 && f.Time - recent[1].Time >= Back) recent.RemoveAt(0);

            var from = recent[0];
            double2 moved = f.P - from.P; double way = math.length(moved), span = f.Time - from.Time;
            if (double.IsNaN(f.Speed))
            {
                // No speed: standing until the positions leave the spot by more than their error.
                if (math.distance(f.P, stoodAt) > 1.5 * f.Accuracy || way > 1.2 * f.Accuracy) { still = false; stoodAt = f.P; }
                else if (span > 2.5 && way < 0.6 * f.Accuracy) { if (!still) stoodAt = f.P; still = true; }
                if (span > 0.5 && !still) f.Speed = way / span;
                else if (still) f.Speed = 0;
            }
            else still = f.Speed < (still ? MoveSpeed : StillSpeed);
            f.Still = still;
            if (still) f.Course = double2.zero;
            else if (math.lengthsq(f.Course) > 0.5) f.CourseSigma = math.radians(5) + math.radians(40) / math.max(f.Speed, 1);
            else if (way > 1.2 * f.Accuracy && way > 8) { f.Course = moved / way; f.CourseSigma = math.radians(12) + math.min(1.0, 0.7 * f.Accuracy / way); }
            Smooth(f, dt);
            Last = f; Has = true;
            return true;
        }

        /// <summary>The plain position: constant speed, pushed about by 1.5 m/s² (one variance for both axes).</summary>
        void Smooth(in GpsFix f, double dt)
        {
            double2 vel = math.lengthsq(f.Course) > 0 && !double.IsNaN(f.Speed) ? f.Course * f.Speed : double2.zero;
            bool velKnown = f.Still || math.lengthsq(vel) > 0;
            double r = f.Sigma * f.Sigma;
            if (double.IsNaN(ppp) || !Has) { P = f.P; V = vel; ppp = r; ppv = 0; pvv = velKnown ? 1 : 100; return; }
            if (f.Still) { V = double2.zero; ppv = 0; pvv = 0.25; return; }   // a standing car does not wander with its fixes
            const double q = 1.5 * 1.5;
            P += V * dt;
            ppp += 2 * dt * ppv + dt * dt * pvv + q * dt * dt * dt * dt / 4; ppv += dt * pvv + q * dt * dt * dt / 2; pvv += q * dt * dt;
            double kp = ppp / (ppp + r), kv = ppv / (ppp + r);
            var e = f.P - P;
            P += kp * e; V += kv * e;
            pvv -= kv * ppv; ppv -= kp * ppv; ppp -= kp * ppp;
            if (!velKnown) return;
            double rv = 0.5 * 0.5 + math.lengthsq(vel) * f.CourseSigma * f.CourseSigma;
            kp = ppv / (pvv + rv); kv = pvv / (pvv + rv);
            e = vel - V;
            P += kp * e; V += kv * e;
            ppp -= kp * ppv; ppv -= kv * ppv; pvv -= kv * pvv;
        }
    }
}
