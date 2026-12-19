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

        static readonly float[] raw = new float[PathBuffer.Capacity];

        /// <summary>The car's own top speed (m/s): its real one, or 96 % of the top gear's redline speed when the gearing runs out first.</summary>
        public static float TopSpeed(in CarSpec spec) => math.min(spec.TopSpeed, spec.GearTopSpeed * 0.96f) / 3.6f;

        /// <summary>The grip the tyres have on a surface (μ, the car's own bonus included) and the brakes' share there.</summary>
        public static (float mu, float brake) Grip(in CarSpec spec, Surface kind, WinterRoad winter, Tyres tyres)
        {
            var sm = TyreGrip.Apply(SurfaceModel.For(kind), kind, winter, tyres);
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
                float kappa = sum / cnt;
                path.Kappa(i) = kappa;
                var sf = path.SurfaceOf(i);
                var (mu, brk) = Grip(path.Spec, sf, path.Winter, path.Tyres);
                float v = math.min(BendLimit(kappa, mu, path.Skill), top);
                if (sf == Surface.Gravel) v = math.min(v, CarSim.GravelMaxSpeed);
                for (int span = CrestSpan / 2; span <= CrestSpan; span += CrestSpan / 2)   // ±5 m and ±10 m: a short crest and a long one
                {
                    int c0 = i - span, c1 = i + span;
                    if (c0 < lo || c1 > hi - 1) continue;
                    double r = ProfileCurvature.Radius(c0 * PathBuffer.Step, path.RoadY(c0), i * PathBuffer.Step, path.RoadY(i), c1 * PathBuffer.Step, path.RoadY(c1));
                    if (r < 0) v = math.min(v, CrestShare * math.sqrt(CarSim.Gravity * (float)-r));
                }
                path.VLim(i) = math.max(v, 3f);
                path.BrakeAt(i) = BrakeShare * 21f * brk;
            }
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
