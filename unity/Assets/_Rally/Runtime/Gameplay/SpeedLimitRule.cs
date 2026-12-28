using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Unity.Mathematics;

namespace Rally.Gameplay
{
    /// <summary>
    /// The posted speed limit for the HUD's round 362 sign (owner 2026-12-10, after coastlinedrive.com): the NVDB Fartsgrense
    /// (type 105) polyline the car is on, the same data the speed cameras and the road markings use. Pure state, no Unity types.
    /// <see cref="KmhAt"/> picks the polyline (nearest within <see cref="MaxDistance"/>, the one running along the car's
    /// heading winning at a junction); <see cref="Update"/> keeps the shown value calm: the first answer shows at once, a
    /// change shows after <see cref="ChangeHold"/> s of the same answer, and the sign goes after <see cref="LoseHold"/> s off
    /// the road or without an answer (a private road, data not in yet).
    /// </summary>
    public sealed class SpeedLimitRule
    {
        /// <summary>A polyline further than this (m) from the car is not its road.</summary>
        public const double MaxDistance = 12;
        /// <summary>Metres added to a polyline's distance when it runs across the heading (|cos| = 0): a side road at a junction.</summary>
        public const double TurnWeight = 6;
        /// <summary>Seconds a different limit must be seen before the sign changes.</summary>
        public const float ChangeHold = 0.5f;
        /// <summary>Seconds off the road or without an answer before the sign is hidden.</summary>
        public const float LoseHold = 1.5f;
        /// <summary>km/h over the limit before the ring pulses (the camera margin is 3, rounded).</summary>
        public const int OverMargin = 5;

        /// <summary>The limit on the HUD, 0 when hidden.</summary>
        public int Shown { get; private set; }
        int candidate; float candidateFor, unknownFor;

        /// <summary>
        /// The limit of the polyline the car at <paramref name="p"/>, heading <paramref name="heading"/> (east, north; any
        /// length, zero for none), is on: the smallest distance + <see cref="TurnWeight"/> × (1 − |cos| of the angle between
        /// the piece and the heading), only pieces within <paramref name="maxDist"/>; 0 when none. <paramref name="tube"/>: the car is in a tunnel (or is not):
        /// the limits of its own level first (<see cref="TubeLimits"/>), a street and the tunnel under it have lines on top of each other.
        /// </summary>
        public static int KmhAt(IReadOnlyList<SpeedLimitSegment> limits, Utm33 p, double2 heading, double maxDist = MaxDistance, bool? tube = null)
        {
            if (limits == null) return 0;
            if (tube is bool inTube)
            {
                int own = Nearest(limits, p, heading, inTube ? math.max(maxDist, TubeLimits.Reach) : maxDist, tube);
                if (own > 0) return own;   // (else any: OSM's portal and the register's are up to some 30 m apart)
            }
            return Nearest(limits, p, heading, maxDist, null);
        }

        static int Nearest(IReadOnlyList<SpeedLimitSegment> limits, Utm33 p, double2 heading, double maxDist, bool? tube)
        {
            double hl = math.length(heading);
            var h = hl > 1e-6 ? heading / hl : double2.zero;
            var q = new double2(p.E, p.N);
            double best = double.PositiveInfinity; int kmh = 0;
            foreach (var l in limits)
            {
                if (l == null || l.Kmh <= 0 || l.Points == null || tube is bool own && l.Tube != own) continue;
                for (int i = 0; i + 1 < l.Points.Count; i++)
                {
                    double2 a = new double2(l.Points[i].E, l.Points[i].N), b = new double2(l.Points[i + 1].E, l.Points[i + 1].N), ab = b - a;
                    double len2 = math.dot(ab, ab);
                    if (len2 < 1e-9) continue;
                    double t = math.saturate(math.dot(q - a, ab) / len2);
                    double d = math.distance(q, a + ab * t);
                    if (d > maxDist) continue;
                    double turn = hl > 1e-6 ? 1 - math.abs(math.dot(ab / math.sqrt(len2), h)) : 0;
                    double score = d + TurnWeight * turn;
                    if (score < best) { best = score; kmh = l.Kmh; }
                }
            }
            return kmh;
        }

        /// <summary>One look at the road: <paramref name="raw"/> from <see cref="KmhAt"/> (0 unknown), <paramref name="onRoad"/> the
        /// car's own on-road flag, <paramref name="dt"/> seconds since the last call. Returns <see cref="Shown"/>.</summary>
        public int Update(int raw, bool onRoad, float dt)
        {
            if (!onRoad) raw = 0;
            if (raw <= 0)
            {
                unknownFor += dt;
                if (unknownFor >= LoseHold) { Shown = 0; candidate = 0; candidateFor = 0; }
                return Shown;
            }
            unknownFor = 0f;
            if (Shown == 0 || raw == Shown) { Shown = raw; candidate = raw; candidateFor = 0f; return Shown; }
            if (raw != candidate) { candidate = raw; candidateFor = 0f; }
            candidateFor += dt;
            if (candidateFor >= ChangeHold) { Shown = raw; candidateFor = 0f; }
            return Shown;
        }

        /// <summary>A new stage or a placement: nothing shown until the road answers again.</summary>
        public void Reset() { Shown = 0; candidate = 0; candidateFor = 0f; unknownFor = 0f; }

        /// <summary>The car is clearly over the limit (more than <see cref="OverMargin"/> km/h): the ring pulses.</summary>
        public static bool Over(float kmh, int limit) => limit > 0 && kmh > limit + OverMargin;
    }
}
