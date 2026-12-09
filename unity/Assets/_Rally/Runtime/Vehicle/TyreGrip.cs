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
    /// Off the road nothing changes (deep snow is phase 3).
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
                case WinterRoad.Ice:                                // real μ: studded 0.15–0.2, friction 0.1–0.15, summer 0.05–0.08
                    return tyres == Tyres.Studded ? new TyreGrip(0.52f, 0.30f, 0.25f)
                         : tyres == Tyres.Winter ? new TyreGrip(0.42f, 0.21f, 0.30f)
                         : new TyreGrip(0.24f, 0.06f, 0.55f);
                default:
                    return tyres == Tyres.Studded ? new TyreGrip(0.97f, 0.92f, 0f) : None;
            }
        }

        /// <summary>
        /// The surface the tyres meet: on a wintry road (asphalt or gravel under snow or ice) the asphalt grip scaled by
        /// <see cref="For"/>, the road's own rolling and drag, its looseness plus the winter's, and no dust; on a bare road the
        /// stud penalty on asphalt only; off the road the surface as it is.
        /// </summary>
        public static SurfaceModel Apply(SurfaceModel surface, Surface kind, WinterRoad road, Tyres tyres)
        {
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
            return surface;
        }
    }
}
