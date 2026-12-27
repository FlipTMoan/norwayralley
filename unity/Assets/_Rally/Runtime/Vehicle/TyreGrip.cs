using Rally.Core;

namespace Rally.Vehicle
{
    /// <summary>
    /// Tyres on a winter road (plan_20261209_seasons_daylight_weather §3.3, D4 game-scaled). On a wintry road (snow or ice
    /// over asphalt or gravel alike) the tyres grip <see cref="Mu"/> × the asphalt grip (lateral, drive, yaw and handbrake),
    /// the brakes stop with <see cref="Brake"/> × their full 21 m/s², and <see cref="Loose"/> is added to the surface's
    /// looseness (the tail steps out more readily, the car wanders). Real friction in the comments; the game keeps the order
    /// and roughly the ratios between them, a little kinder on ice. A bare road is the summer physics for every tyre, except
    /// studs, which grip a little less on dry asphalt (the pins stand on the stone, ~5–10 % longer stops in tyre tests).
    /// Off the road nothing changes (deep snow is phase 3), except on a frozen lake (<see cref="ForLakeIce"/>, whatever the road is).
    /// </summary>
    public readonly struct TyreGrip
    {
        public readonly float Mu, Brake, Loose;
        public TyreGrip(float mu, float brake, float loose) { Mu = mu; Brake = brake; Loose = loose; }

        public static readonly TyreGrip None = new TyreGrip(1f, 1f, 0f);

        public static TyreGrip For(WinterRoad road, Tyres tyres)
        {
            switch (road)
            {
                case WinterRoad.PackedSnow:                         // real μ: winter 0.25–0.3, studded ~0.3, summer 0.1–0.15
                    return tyres == Tyres.Studded ? new TyreGrip(0.66f, 0.40f, 0.15f)
                         : tyres == Tyres.Winter ? new TyreGrip(0.62f, 0.36f, 0.15f)
                         : new TyreGrip(0.36f, 0.15f, 0.45f);
                case WinterRoad.Ice:                                // owner 2026-12-11: halfway (80→0) between bare asphalt and lake ice (ForLakeIce)
                    return tyres == Tyres.Studded ? new TyreGrip(0.60f, 0.165f, 0.25f)
                         : tyres == Tyres.Winter ? new TyreGrip(0.50f, 0.095f, 0.30f)
                         : new TyreGrip(0.24f, 0.016f, 0.55f);
                default:
                    return tyres == Tyres.Studded ? new TyreGrip(0.97f, 0.92f, 0f) : None;
            }
        }

        /// <summary>
        /// Tyres on a frozen lake (tasks/plan_20261211_lake_ice.md), × <see cref="SurfaceModel.LakeIce"/>. Polished, wind-swept lake
        /// ice is slipperier than a gritted road: the brakes follow the real friction (bare ice μ: studded ~0.28, friction ~0.17,
        /// summer ~0.07; snow on the ice is better for all three), the grip for driving and turning is a little kinder so studs
        /// and friction tyres still reach top speed on a long lake, and the looseness gives the owner's feel: studs hold their
        /// line, friction tyres slide a lot, summer tyres hardly move the car and slide at walking pace.
        /// </summary>
        /// <summary>Rolling loss on snow over lake ice (m/s²): more than bare ice (0.1), less than a road (0.4).</summary>
        public const float SnowRolling = 0.25f;

        public static TyreGrip ForLakeIce(bool snow, Tyres tyres)
        {
            if (snow)
                return tyres == Tyres.Studded ? new TyreGrip(0.50f, 0.137f, 0.20f)
                     : tyres == Tyres.Winter ? new TyreGrip(0.42f, 0.091f, 0.45f)
                     : new TyreGrip(0.12f, 0.027f, 0.65f);
            return tyres == Tyres.Studded ? new TyreGrip(0.42f, 0.105f, 0.20f)
                 : tyres == Tyres.Winter ? new TyreGrip(0.30f, 0.062f, 0.55f)
                 : new TyreGrip(0.06f, 0.015f, 0.75f);
        }

        /// <summary>
        /// The surface the tyres meet: on a wintry road (asphalt or gravel under snow or ice) the asphalt grip scaled by
        /// <see cref="For"/>, the road's own rolling and drag, its looseness plus the winter's, and no dust; on a bare road the
        /// stud penalty on asphalt only; off the road the surface as it is. <paramref name="grit"/> 0..1: the sand under the wheels (Core/RoadGrit) -
        /// on snow and ice it helps a little, on bare asphalt it is loose grit under the rubber.
        /// </summary>
        public static SurfaceModel Apply(SurfaceModel surface, Surface kind, WinterRoad road, Tyres tyres, float grit = 0f)
        {
            if (kind == Surface.Ice || kind == Surface.SnowyIce)
            {
                var ice = ForLakeIce(kind == Surface.SnowyIce, tyres);
                if (kind == Surface.SnowyIce) surface.Rolling = SnowRolling;
                surface.Mu *= ice.Mu;
                surface.Brake *= ice.Brake;
                surface.Loose += ice.Loose;
                return surface;
            }
            if (kind != Surface.Asphalt && kind != Surface.Gravel) return surface;
            if (road == WinterRoad.Bare && kind != Surface.Asphalt) return surface;
            var g = For(road, tyres);
            if (road != WinterRoad.Bare)
            {
                var a = SurfaceModel.Asphalt;
                surface.Mu = a.Mu; surface.Peak = a.Peak; surface.SlipK = a.SlipK;
                surface.Dust = false;
            }
            surface.Mu *= g.Mu;
            surface.Brake *= g.Brake;
            surface.Loose += g.Loose;
            if (grit > 0f)
            {
                bool snow = road != WinterRoad.Bare;
                surface.Mu *= 1f + (snow ? SandedMu : LooseMu) * grit;
                surface.Brake *= 1f + (snow ? SandedBrake : LooseBrake) * grit;
                surface.Loose = snow ? surface.Loose * (1f - 0.1f * grit) : surface.Loose + 0.06f * grit;
            }
            return surface;
        }

        /// <summary>What a full layer of sand does to the grip and the brakes: on snow and ice, and on bare asphalt (off the wheel tracks).</summary>
        public const float SandedMu = 0.08f, SandedBrake = 0.15f, LooseMu = -0.06f, LooseBrake = -0.08f;
    }
}
