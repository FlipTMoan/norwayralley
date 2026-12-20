using System;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>A speed camera in the game: where it measures (a gate across the road), which way, and where its box stands.</summary>
    public sealed class CameraSite
    {
        public long Id;
        public string Name;
        /// <summary>The gate: a line across the road through this centre-line point, ±<see cref="GateHalf"/> m along <see cref="Across"/>.</summary>
        public Utm33 Gate;
        public double2 Across;
        public double GateHalf;
        /// <summary>Unit (E, N) direction of the traffic it measures; zero = both directions.</summary>
        public double2 Travel;
        /// <summary>The pole's foot, and the unit direction the lens looks (towards the oncoming traffic it measures).</summary>
        public Utm33 Foot;
        public double2 Facing;
        /// <summary>False in a tunnel or on a bridge (it measures, but no box is drawn: the walls and decks have no mount yet).</summary>
        public bool Drawn = true;
        /// <summary>An end box of a section control (823): it measures the average, not the spot speed.</summary>
        public long SectionId;
    }

    /// <summary>
    /// Where the speed cameras (NVDB 162) stand against the drawn roads. The gate is the box's nearest point on a ground road
    /// within <see cref="SearchRadius"/> m (else the box is dropped: its road is not drawn). The measured direction is the
    /// metering lookup's (<see cref="AtkPoint.Travel"/>, along the road), else the box's side — a box stands on the right of
    /// the traffic it measures, as Norway keeps right — when it stands at least <see cref="SideMin"/> m off the centre line,
    /// else both directions. The pole stands on the right of that traffic (or on the box's side when both), at the box's own
    /// distance from the centre line but at least <see cref="FromEdge"/> m beyond the flat band and at most
    /// <see cref="MaxSetback"/> m further. Pure (tests).
    /// </summary>
    public static class SpeedCameraPlacement
    {
        public const double SearchRadius = 25, SideMin = 1.5, FromEdge = 1.2, MaxSetback = 4, GateReach = 4;

        public struct Stats { public int Placed, OffRoad, Hidden, Both; }

        public static List<CameraSite> Place(SpeedCameraSet set, IRoadQuery roads, Bounds25833 bounds, Func<Utm33, bool> inTunnel, out Stats stats)
        {
            stats = default;
            var sites = new List<CameraSite>();
            if (set == null || roads == null) return sites;
            foreach (var p in set.Points)
            {
                if (!bounds.Contains(p.Position)) continue;
                var site = PlaceOne(p, roads, inTunnel);
                if (site == null) { stats.OffRoad++; continue; }
                if (!site.Drawn) stats.Hidden++;
                if (site.Travel.Equals(double2.zero)) stats.Both++;
                sites.Add(site);
                stats.Placed++;
            }
            return sites;
        }

        public static CameraSite PlaceOne(AtkPoint p, IRoadQuery roads, Func<Utm33, bool> inTunnel)
        {
            var q = new double2(p.Position.E, p.Position.N);
            if (!roads.Nearest(p.Position, SearchRadius, RoadLayer.Any, out var hit)) return null;
            // A camera of a street over a shallow tube (not one registered in the tunnel): the street's, not the tube's (TubeCover).
            if (hit.Tunnel && !p.InTunnel && roads.Nearest(p.Position, SearchRadius, RoadLayer.Ground, out var g) && !float.IsNaN(TubeCover.Level(roads, p.Position, g, TubeCover.PropReach))) hit = g;
            double2 t = math.normalizesafe(hit.Tangent, new double2(1, 0)), left = new double2(-t.y, t.x);
            double side = math.dot(q - hit.Point, left);
            double2 travel;
            if (p.Travel.HasValue) travel = math.dot(p.Travel.Value, t) >= 0 ? t : -t;
            else if (math.abs(side) >= SideMin) travel = side > 0 ? -t : t;   // the box on the left of t: it measures the traffic going −t
            else travel = double2.zero;
            bool both = travel.Equals(double2.zero);
            double2 right = both ? (side >= 0 ? left : -left) : new double2(travel.y, -travel.x);
            double min = RoadConstants.FlatHalf(hit.Half) + FromEdge;
            double dist = math.clamp(math.abs(side), min, min + MaxSetback);
            var foot = hit.Point + right * dist;
            var footU = new Utm33(foot.x, foot.y);
            bool drawn = !p.InTunnel && !hit.Tunnel && !hit.Bridge && (inTunnel == null || !inTunnel(footU));
            return new CameraSite
            {
                Id = p.Id, Name = p.Name, SectionId = p.SectionId,
                Gate = new Utm33(hit.Point.x, hit.Point.y), Across = left, GateHalf = RoadConstants.FlatHalf(hit.Half) + GateReach,
                Travel = travel, Foot = footU, Facing = both ? -right : -travel, Drawn = drawn,
            };
        }
    }
}
