using System.Collections.Generic;
using Rally.Actors;
using Rally.Roads;
using Unity.Mathematics;

namespace Rally.Gameplay
{
    /// <summary>Where a roadworks crew stands and walks, in the site's frame, and the way each one has (<see cref="RoadPath"/>). Pure, for tests.</summary>
    public static class RoadworksCrew
    {
        public struct Place { public PersonWork Work; public float S, Lat; /// <summary>Faces this way (along the axis, to the right of it); a walker goes <see cref="Walk"/> m that way and back.</summary>
            public float2 Face; public float Walk; }

        /// <summary>Nobody nearer the free lane than this from the row of boards and cones (m).</summary>
        public const float KeepIn = 0.35f;

        public static List<Place> Places(RoadworksSite s, int most)
        {
            var l = new List<Place>(4);
            float inner = s.FreeEdge + RoadworksSite.BoardsIn + KeepIn, outer = s.PatchOut + 0.25f;
            if (s.Length >= 60f)
            {
                // past the digger's reach
                l.Add(new Place { Work = PersonWork.Dig, S = s.PatchFrom + 6.5f, Lat = outer, Face = new float2(0.3f, -1f) });
                l.Add(new Place { Work = PersonWork.Direct, S = s.PatchFrom + 10.5f, Lat = math.max(inner, s.PatchIn + 0.6f), Face = new float2(-1f, 0.15f) });
                l.Add(new Place { Work = PersonWork.Dig, S = s.PatchFrom + 8.5f, Lat = outer + 0.1f, Face = new float2(0.8f, -0.6f) });
                l.Add(new Place { Work = PersonWork.None, S = s.Length - 9.5f, Lat = math.max(inner, s.FreeEdge + 1.6f), Face = new float2(1f, 0f), Walk = 5.5f });
            }
            else
            {
                l.Add(new Place { Work = PersonWork.Dig, S = s.PatchTo - 0.6f, Lat = outer, Face = new float2(-0.3f, -1f) });
                l.Add(new Place { Work = PersonWork.Watch, S = 8.8f, Lat = math.max(inner, s.FreeEdge + 1.4f), Face = new float2(-1f, 0f) });
            }
            if (l.Count > most) l.RemoveRange(most, l.Count - most);
            return l;
        }

        /// <summary>His way: half a metre up to his place, or up and down his beat; aside means towards the verge, and a hit lands him past the road's edge.</summary>
        public static RoadPath Path(RoadworksSite s, in Place c)
        {
            var axis = s.Tangent(c.S); var right = new double2(axis.y, -axis.x);
            var face = math.normalizesafe(axis * c.Face.x + right * c.Face.y, axis);
            var at = s.At(c.S, c.Lat);
            int laps = c.Walk > 0f ? 60 : 0, n = 2 + laps;
            var p = new RoadPath { P = new double2[n], Out = new double2[n], S = new float[n], Y = new float[n], Room = new float[n], Verge = new float[n] };
            float edge = s.Half + s.Shoulder - c.Lat, y = s.RoadY(c.S);
            for (int i = 0; i < n; i++)
            {
                p.P[i] = laps > 0 ? at + face * (i % 2 == 0 ? 0f : c.Walk) + right * (0.25 * (i % 2)) : at + face * (i == 0 ? -0.3 : 0.0);
                p.Out[i] = right; p.Y[i] = y; p.Room[i] = 0.25f; p.Verge[i] = edge;
                p.S[i] = i == 0 ? 0f : p.S[i - 1] + (float)math.distance(p.P[i], p.P[i - 1]);
            }
            return p;
        }
    }
}
