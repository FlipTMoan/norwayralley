using System;
using Rally.Core;
using Rally.Roads;
using Rally.Vehicle;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Gameplay
{
    /// <summary>
    /// The closed booms at the border (Roads/BorderBooms; owner 2026-12-27): made with the signs, whose letters they use. The car is stopped by the boom itself; LEARNER brakes for it as for a
    /// closed level crossing. A boom is raised where the stage goes through it, so everybody on that stage in a friends' room has it raised, and before the real car with FOLLOW MY GPS.
    /// </summary>
    public sealed partial class GameController
    {
        BorderBooms border; bool borderSeen;
        /// <summary>With FOLLOW MY GPS the booms within this of the car are up (m).</summary>
        const double GpsRaiseM = 600;

        void CreateBorder()
        {
            DisposeBorder();
            border = new BorderBooms(roads, signs.Atlas, world.Root, PropHeight);
            world.GroundChanged += border.GroundChanged;   // gone with the world
            if (BorderBooms.Table.Length == 0) RallyLog.Warn("border: the table of crossings is missing (Resources/Border)");
        }

        void DisposeBorder() { border?.Dispose(); border = null; }

        /// <summary>The booms about (surveys, pictures); null without a world.</summary>
        public BorderBooms Border => border;

        void UpdateBorder(float3 cameraPos, float dt)
        {
            if (border == null) return;
            long t0 = FrameProbe.Start();
            bool near = world.Scheduler.Budget < 1f;
            border.Update(cameraPos, near ? 250f : 600f, dt, borderRaised ??= BorderRaised);
            FrameProbe.Stop(".border", t0);
        }
        Func<double2, double2, bool> borderRaised;

        /// <summary>The way through a boom is the player's own: the stage goes over that place and on, or the real car is near.</summary>
        bool BorderRaised(double2 at, double2 way)
        {
            if (gpsOn && car != null) { var u = FloatingOrigin.ToUtm(car.State.Pos); if (math.distancesq(new double2(u.E, u.N), at) < GpsRaiseM * GpsRaiseM) return true; }
            return !flow.FreeDrive && stage != null && StageThrough(stage, at, way);
        }

        /// <summary>The stage's line passes within a lane of the place, along the road there, and does not end before it. Pure.</summary>
        public static bool StageThrough(Rally.Track.StageRoute stage, double2 at, double2 way)
        {
            var q = stage.Nearest(FloatingOrigin.ToWorldXZ(new Utm33(at.x, at.y)), 12f);
            return q.Distance < 7f && q.S > 3f && q.S < stage.Length - 3f && math.abs(math.dot(q.Tangent, (float2)way)) > 0.7f;
        }

        /// <summary>LEARNER brakes for a closed boom (<see cref="LevelCrossings.Cap"/>); infinite with none ahead.</summary>
        float BorderCap()
        {
            if (!learner || border == null || car == null) return float.PositiveInfinity;
            var u = FloatingOrigin.ToUtm(car.State.Pos); var at = new double2(u.E, u.N); float cap = float.PositiveInfinity;
            foreach (var b in border.All) if (!b.Raise && math.distancesq(b.At, at) < 450 * 450) cap = math.min(cap, LevelCrossings.Cap(b.Lines, at, (double2)CarSim.Forward(car.State.Yaw)));
            if (float.IsPositiveInfinity(cap)) borderSeen = false;
            else if (!borderSeen && car.State.Speed > cap) { borderSeen = true; RallyLog.Info(FormattableString.Invariant($"border: LEARNER brakes for the closed boom, {car.State.Speed * 3.6f:0} km/h now")); }
            return cap;
        }
    }
}
