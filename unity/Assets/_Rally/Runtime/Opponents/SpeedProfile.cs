using Rally.Core;
using Rally.Vehicle;
using Unity.Mathematics;

namespace Rally.Opponents
{
    /// <summary>
    /// The speed an AI car may carry along its racing line (plan §3.3), the classic lap-time profile: the bend's limit
    /// v = √(a_lat / |κ|) with a_lat = <see cref="LatShare"/> · μ · g · skill (μ from the surface, the winter road and the tyres:
    /// <see cref="TyreGrip"/>, × the car's grip on it), capped by the car's top speed, the gravel limit and a crest's take-off speed
    /// √(g · R); then a backward pass with the brakes (<see cref="BrakeShare"/> of the car's) so every bend is braked for in time.
    /// The car accelerates as hard as it can between, so no forward pass is stored (the kinematic model integrates it).
    /// </summary>
    public static class SpeedProfile
    {
        /// <summary>Lateral grip used at skill 1, as a share of μ·g (CarSim's axles hold ≈ 1.15 μ·g at the limit).</summary>
        public const float LatShare = 1.0f;
        /// <summary>Braking used, as a share of the car's full brakes (21 m/s² × the surface's brake factor).</summary>
        public const float BrakeShare = 0.55f;
        /// <summary>A crest is taken at no more than this share of √(g·R): CarSim's cars leave the ground from 0.91 of it (R 40 m, ±15 %).</summary>
        public const float CrestShare = 0.8f;
        /// <summary>Half-span of the three-point curvature (samples: ±7.5 m) and of the crest's (±10 m, and half that).</summary>
        public const int KappaSpan = 3, CrestSpan = 4;
        /// <summary>Below this the line is straight.</summary>
        public const float MinKappa = 1e-4f;

        /// <summary>The same two shares with everything asked of the car (<see cref="PathBuffer.Attack"/> 1).</summary>
        public const float BrakeAttack = 0.8f, CrestAttack = 0.88f;
        public static float BrakeUse(float attack) => math.lerp(BrakeShare, BrakeAttack, attack);
        public static float CrestUse(float attack) => math.lerp(CrestShare, CrestAttack, attack);

        static readonly float[] raw = new float[PathBuffer.Capacity];

        /// <summary>The car's own top speed (m/s): its real one, or 96 % of the top gear's redline speed when the gearing runs out first.</summary>
        public static float TopSpeed(in CarSpec spec) => math.min(spec.TopSpeed, spec.GearTopSpeed * 0.96f) / 3.6f;

        /// <summary>The grip the tyres have on a surface (μ, the car's own bonus included) and the brakes' share there.</summary>
        public static (float mu, float brake) Grip(in CarSpec spec, Surface kind, WinterRoad winter, Tyres tyres, float grit = 0f)
        {
            var sm = TyreGrip.Apply(SurfaceModel.For(kind), kind, winter, tyres, grit);
            return (sm.Mu * spec.GripBonus(kind), sm.Brake);
        }

        /// <summary>The bend's limit at a curvature on a grip (m/s).</summary>
        public static float BendLimit(float kappa, float mu, float skill)
            => math.sqrt(LatShare * mu * CarSim.Gravity * skill / math.max(math.abs(kappa), MinKappa));

        /// <summary>Curvature, grip, brakes and the limit speed of samples [a, b).</summary>
        public static void Limits(PathBuffer path, int a, int b)
        {
            int lo = path.Lo, hi = path.Hi;
            for (int i = a; i < b; i++)
            {
                int i0 = math.max(lo, i - KappaSpan), i1 = math.min(hi - 1, i + KappaSpan);
                raw[i - a] = i1 > i0 ? Curvature(path.LinePoint(i0), path.LinePoint(i), path.LinePoint(i1)) : 0f;
            }
            float top = TopSpeed(path.Spec);
            for (int i = a; i < b; i++)
            {
                // A 5-tap mean: a polyline's corners read as spikes of curvature otherwise.
                float sum = 0f; int cnt = 0;
                for (int k = math.max(a, i - 2); k <= math.min(b - 1, i + 2); k++) { sum += raw[k - a]; cnt++; }
                float kappa = sum / cnt, turn = Turn(path, i, lo, hi);
                for (int j = i - 1; j <= i + 1; j += 2)   // over the whole short corner: its sharpest reading 2.5 m either side too
                {
                    float tj = Turn(path, j, lo, hi);
                    if (math.abs(tj) > math.abs(turn)) turn = tj;
                }
                if (math.abs(turn) > math.abs(kappa)) kappa = turn;   // never less than the line's real (sharp) turn here; signed, + right
                path.Kappa(i) = kappa;
                var sf = path.SurfaceOf(i);
                var (mu, brk) = Grip(path.Spec, sf, path.Winter, path.Tyres, path.Grit);
                float v = math.min(BendLimit(kappa, mu, path.Skill), top);
                if (sf == Surface.Gravel) v = math.min(v, CarSim.GravelMaxSpeed);
                for (int span = CrestSpan / 2; span <= CrestSpan; span += CrestSpan / 2)   // ±5 m and ±10 m: a short crest and a long one
                {
                    int c0 = i - span, c1 = i + span;
                    if (c0 < lo || c1 > hi - 1) continue;
                    double r = ProfileCurvature.Radius(c0 * PathBuffer.Step, path.RoadY(c0), i * PathBuffer.Step, path.RoadY(i), c1 * PathBuffer.Step, path.RoadY(c1));
                    if (r < 0) v = math.min(v, CrestUse(path.Attack) * math.sqrt(CarSim.Gravity * (float)-r));
                }
                path.VLim(i) = math.max(v, 3f);
                path.BrakeAt(i) = BrakeUse(path.Attack) * 21f * brk;
            }
        }

        /// <summary>A turn between two chords sharper than this (rad, 20°) starts to count in <see cref="Turn"/>.</summary>
        public const float SharpTurn = 0.35f;

        /// <summary>
        /// The racing line's real turn at sample i where it is sharp: the angle between the chords to the points 1 and 2 samples
        /// before and after, over the length they span (rad/m), the larger of the two, weighted in from 20° (<see cref="SharpTurn"/>). The circle stencil (±7.5 m) and its mean read a short tight
        /// corner (a 90° town corner of R 4 m, 6 m of arc) as R 10 m or more, so the car came in too fast and ran wide
        /// (browser 2026-12-20, 26–36 m off the road); this reads it as it is. On a smooth bend both equal 1/R. Signed as
        /// <see cref="Curvature"/> (+ right).
        /// </summary>
        public static float Turn(PathBuffer path, int i, int lo, int hi)
        {
            float best = 0f;
            for (int k = 1; k <= 2; k++)
            {
                if (i - k < lo || i + k > hi - 1) continue;
                var p = path.LinePoint(i);
                var a = p - path.LinePoint(i - k); var b = path.LinePoint(i + k) - p;
                float la = math.length(a), lb = math.length(b);
                if (la < 1e-3f || lb < 1e-3f) continue;
                float ang = math.acos(math.clamp(math.dot(a, b) / (la * lb), -1f, 1f));
                // The chords' directions are the tangents at their middles, (la + lb) / 2 apart. Only a sharp turn counts (from 20° to
                // full at 37°): a polyline's small kinks on a country road stay with the smoothed circle (P0's real-stage calibration).
                float w = math.saturate((ang - SharpTurn) / 0.3f);
                float t = w * ang / (0.5f * (la + lb));
                if (t > math.abs(best)) best = (a.x * b.y - a.y * b.x) > 0f ? -t : t;   // Curvature's sign: a left turn (cross > 0) is −
            }
            return best;
        }

        /// <summary>The braking envelope over [lo, hi): from the end back, never faster than the car can brake down to what comes next.</summary>
        public static void Envelope(PathBuffer path, int lo, int hi)
        {
            if (hi <= lo) return;
            path.VMax(hi - 1) = path.VLim(hi - 1);
            for (int i = hi - 2; i >= lo; i--)
            {
                float next = path.VMax(i + 1);
                path.VMax(i) = math.min(path.VLim(i), math.sqrt(next * next + 2f * path.BrakeAt(i) * PathBuffer.Step));
            }
        }

        /// <summary>Signed curvature of the circle through three points (+ turning right, the car's steer sense), 1/m.</summary>
        public static float Curvature(float2 a, float2 b, float2 c)
        {
            var ab = b - a; var bc = c - b; var ac = c - a;
            float den = math.length(ab) * math.length(bc) * math.length(ac);
            if (den < 1e-6f) return 0f;
            // cross(ab, bc) > 0 is a left (counter-clockwise) turn in x-east/z-north; the car's +steer is a right turn.
            return -2f * (ab.x * bc.y - ab.y * bc.x) / den;
        }
    }
}
