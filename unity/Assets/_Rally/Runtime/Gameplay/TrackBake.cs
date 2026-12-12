namespace Rally.Gameplay
{
    /// <summary>
    /// Baked tracks (plan_20261130_baked_tracks): a saved route's corridor tiles built once and stored as records
    /// (<see cref="Rally.World.BakeFormat"/>), restored instead of built when that route is raced. Phase 1 holds only the
    /// version; the bake step, the capture predicate and the record assembly follow in later phases.
    /// </summary>
    public static class TrackBake
    {
        /// <summary>
        /// The producers' version, written into every record and the route's manifest. Bump it whenever any code whose output
        /// is baked changes what it produces (carve, splat, roads, meshes, signs …): a route baked by another generator races
        /// live as a whole, and records of two generators are never mixed. <see cref="Rally.World.BakeFormat.Version"/> is the
        /// byte layout only. 2 (2026-12-08): the coarse ground comes from the bundle's terrain with generated detail (Rally.Geo.BundleDem).
        /// 3 (2026-12-11): glaciers in the splat and cover (LandcoverSplat.Glacier), snow baked only above the summer snow line.
        /// </summary>
        public const uint Generator = 3;
    }
}
