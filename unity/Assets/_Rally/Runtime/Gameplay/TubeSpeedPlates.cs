using System;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Gameplay
{
    /// <summary>
    /// The speed plates in a tunnel show the limit the game holds there (owner 2026-12-27: "speed limits … should all be included in tunnels"; seen for the first time then). NVDB's plates and its limits
    /// are kept apart: 196 of 730 plates in tunnels name another limit than the road they stand by has, most of them the lower step of a variable limit or older than the last change. Pure, for tests.
    /// </summary>
    public static class TubeSpeedPlates
    {
        /// <summary>The limit is asked for this far (m) past the plate, the way its reader drives.</summary>
        public const double Ahead = 20;
        /// <summary>A plate with another limit is left out where one with the right limit hangs within this (m), for the same reader.</summary>
        public const double Near = 30;

        /// <summary>The limit past a plate at <paramref name="at"/> for the driver it faces; 0 unknown. The question is the player's display's (<see cref="SpeedLimitRule.KmhAt"/>).</summary>
        public static int LimitPast(IReadOnlyList<SpeedLimitSegment> limits, SignPost at, double2 face, double wall)
        {
            var on = new double2(at.Position.E, at.Position.N) - at.Wall * wall - face * Ahead;
            return SpeedLimitRule.KmhAt(limits, new Utm33(on.x, on.y), -face, tube: true);
        }

        /// <summary>
        /// Every 362 and 366 on a tunnel's wall in <paramref name="posts"/>: one that names another limit than the game's gets the game's, or goes where the right one hangs near by. What was
        /// registered goes into <paramref name="told"/>, a line each; an unknown limit leaves the plate as it is. <paramref name="wall"/>: metres from the wall to the middle of the road.
        /// </summary>
        public static int Agree(List<SignPost> posts, IReadOnlyList<SpeedLimitSegment> limits, Func<SignPost, double> wall, List<string> told = null)
        {
            var plates = new List<(SignPost post, int i, int says, int holds, double2 face)>(); int changed = 0;
            foreach (var post in posts)
            {
                if (!post.OnWall) continue;
                for (int i = 0; i < post.Plates.Count; i++) { int says = Says(post.Plates[i].Design); if (says > 0) plates.Add((post, i, says, LimitPast(limits, post, post.Plates[i].Face, wall(post)), post.Plates[i].Face)); }
            }
            for (int k = plates.Count - 1; k >= 0; k--)   // from the last, so that a plate taken off does not move the ones still to come
            {
                var (post, i, says, holds, face) = plates[k]; if (holds == 0 || holds == says) continue;
                var pp = post.Plates[i]; changed++;
                told?.Add(FormattableString.Invariant($"{says} registered, {holds} in the game at {post.Position.E:0}, {post.Position.N:0} (plate {pp.Plate.Id})"));
                bool there = plates.Exists(o => o.says == o.holds && o.holds == holds && math.dot(o.face, face) > 0.7
                    && math.distance(new double2(o.post.Position.E, o.post.Position.N), new double2(post.Position.E, post.Position.N)) < Near);
                if (there) { post.Plates.RemoveAt(i); continue; }
                bool zone = pp.Design.Key.StartsWith("366", StringComparison.Ordinal); string number = (zone ? "366." : "362.") + holds;
                pp.Plate = new SignPlate { Id = pp.Plate.Id, Number = number, Code = number, Size = pp.Plate.Size, Facing = pp.Plate.Facing, Side = pp.Plate.Side, Order = pp.Plate.Order, Position = pp.Plate.Position, Height = pp.Plate.Height };
                pp.Design = SignCatalog.For(pp.Plate, holds); post.Plates[i] = pp;
            }
            posts.RemoveAll(p => p.Plates.Count == 0 && !p.Valve);
            return changed;
        }

        /// <summary>The limit a 362 or 366 names, 0 for any other design.</summary>
        static int Says(SignDesign d) => d.Key.Length > 4 && (d.Key.StartsWith("362.", StringComparison.Ordinal) || d.Key.StartsWith("366.", StringComparison.Ordinal)) && int.TryParse(d.Key.Substring(4), out int v) ? v : 0;
    }
}
