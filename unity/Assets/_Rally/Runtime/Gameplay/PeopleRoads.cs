using System;
using System.Collections.Generic;
using Rally.Actors;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Gameplay
{
    /// <summary>
    /// The way of one cyclist or walker over the road graph (<see cref="RoadPath"/>): from a place on a link, on along it and straight on over the
    /// junctions while the road stays one he may be on, never into a tunnel, a roundabout or a road with its own foot or cycle way beside it. A cyclist
    /// keeps to the right edge of the carriageway, a walker to the left shoulder (behind the kerb on a town street, where the band is drawn as pavement),
    /// both clear of houses and water. Null where he cannot be: too short, or hidden from the drivers by a bend or a crest. Pure over its questions.
    /// </summary>
    public sealed class PeopleRoads
    {
        public RoadGraph Roads;
        /// <summary>No house and no water at a point.</summary>
        public Func<double2, bool> Free = _ => true;
        /// <summary>The ground the car drives on at a point, for somebody on a road at a graded height.</summary>
        public Func<double2, float, float> Ground = (_, y) => y + RoadConstants.RoadRibbonLift;
        /// <summary>The ground where he goes is his road's own: within this of its (banked) surface (m).</summary>
        public const float OwnGround = 0.35f;
        /// <summary>The mapped foot and cycle ways of the map tile at a point.</summary>
        public Func<Utm33, List<RoadWay>> Paths = _ => null;
        /// <summary>The limit (km/h) on a link at a point.</summary>
        public Func<RoadLink, double2, int> Kmh = (l, p) => l.Kmh > 0 ? l.Kmh : 50;

        /// <summary>How far he can go before he stops at the side (m), and the least worth coming out for.</summary>
        public const float WalkM = 400f, CycleM = 900f, WalkLeast = 40f, CycleLeast = 100f;
        /// <summary>The first metres of his way must be in sight for the drivers: where they meet him.</summary>
        public const float WalkSeen = 40f, CycleSeen = 150f;
        /// <summary>His own way beside the road: within this of the carriageway's edge (m).</summary>
        public const float OwnWayM = 12f;
        const float Back = 90f;

        struct Pt { public double2 P; public float Y; public RoadLink L; }

        /// <summary>The link the other way round.</summary>
        public static RoadLink Reverse(RoadGraph roads, RoadLink l)
        {
            var ls = roads.LinksFrom(l.To);
            if (ls != null) foreach (var o in ls) if (o.Id == l.Id && o.To == l.From && math.abs(o.Length - l.Length) < 0.01f) return o;
            return null;
        }

        public bool Allowed(PersonKind kind, RoadLink l) => l != null && !l.Tunnel && !l.Roundabout && l.Access == RoadAccess.Public
            && (kind == PersonKind.Walker || l.Oneway >= 0) && PeopleRules.Allowed(kind, Roads.KindOf(l.Id), k => Roads.TagOf(l.Id, k));

        /// <summary>The centre line from <paramref name="s"/> m along <paramref name="l"/>, <paramref name="length"/> m on, straight over the junctions.</summary>
        List<Pt> Line(PersonKind kind, RoadLink l, float s, float length, bool rules)
        {
            var pts = new List<Pt>();
            var along = FreeDriveSectors.Cumulative(l);
            pts.Add(new Pt { P = FreeDriveSectors.At(l, along, s, out _, out float y), Y = y, L = l });
            float run = 0f;
            int first = 0;
            while (first < along.Length && along[first] <= s + 0.5f) first++;
            for (int guard = 0; guard < 40; guard++)
            {
                for (int i = first; i < l.Points.Count; i++)
                {
                    run += (float)math.distance(pts[pts.Count - 1].P, l.Points[i]);
                    pts.Add(new Pt { P = l.Points[i], Y = l.Heights[i], L = l });
                    if (run >= length) return pts;
                }
                RoadLink best = null; double bestCos = 0.5;
                int n = l.Points.Count;
                var dir = math.normalizesafe(l.Points[n - 1] - l.Points[math.max(0, n - 4)]);
                var outs = Roads.LinksFrom(l.To);
                if (outs != null)
                    foreach (var o in outs)
                    {
                        if (o.Id == l.Id && o.To == l.From || o.Tunnel || rules && !Allowed(kind, o)) continue;
                        double c = math.dot(dir, math.normalizesafe(o.Points[math.min(3, o.Points.Count - 1)] - o.Points[0]));
                        if (c > bestCos) { bestCos = c; best = o; }
                    }
                if (best == null) return pts;
                l = best; first = 1;
            }
            return pts;
        }

        /// <summary>His way from <paramref name="s"/> m along <paramref name="link"/> (in that link's direction), or null.</summary>
        /// <param name="anywhere">test links (&amp;people=near): without the rules on road kinds, own ways and sight</param>
        /// <param name="inLane">m from the centre line to his own side instead of the edge (NaN: the edge)</param>
        public RoadPath Build(PersonKind kind, RoadLink link, float s, bool anywhere = false, float inLane = float.NaN)
        {
            if (link == null || link.Tunnel || !anywhere && !Allowed(kind, link)) return null;
            bool cyc = kind == PersonKind.Cyclist;
            var pts = Line(kind, link, s, cyc ? CycleM : WalkM, !anywhere);
            int start = 0;
            if (!anywhere && Reverse(Roads, link) is { } back)
            {
                var b = Line(kind, back, link.Length - s, Back, false);   // the road the drivers come along behind him
                b.Reverse();
                b.RemoveAt(b.Count - 1);
                start = b.Count;
                pts.InsertRange(0, b);
            }
            if (!anywhere)
            {
                var line = new double3[pts.Count];
                for (int i = 0; i < line.Length; i++) line[i] = new double3(pts[i].P.x, pts[i].Y, pts[i].P.y);
                double run = 0;
                for (int i = start; i < pts.Count && run < (cyc ? CycleSeen : WalkSeen); i++)
                {
                    if (i > start) run += math.distance(pts[i].P, pts[i - 1].P);
                    if ((i - start) % 3 == 0 && !PeopleRules.InSight(line, i, PeopleRules.StopM(Kmh(pts[i].L, pts[i].P)), pts[i].L.Half + 1.5f)) return null;
                }
            }
            var p = new List<double2>(); var o = new List<double2>(); var cum = new List<float>(); var y = new List<float>(); var room = new List<float>(); var verge = new List<float>();
            for (int i = start; i < pts.Count; i++)
            {
                var c = pts[i].P;
                var t = math.normalizesafe(pts[math.min(i + 1, pts.Count - 1)].P - pts[math.max(i - 1, 0)].P, new double2(0, 1));
                var side = cyc ? new double2(t.y, -t.x) : new double2(-t.y, t.x);
                float half = pts[i].L.Half, bank = 0f; bool deck = false;
                if (Roads.Nearest(new Utm33(c.x, c.y), 3, out var hit))
                {
                    if (hit.Tunnel) break;
                    deck = hit.Bridge;
                    if (hit.Id == pts[i].L.Id) { half = hit.Half; bank = hit.Bank * (float)math.dot(side, new double2(-hit.Tangent.y, hit.Tangent.x)); }
                }
                if (!anywhere && i % 5 == start % 5 && HasOwnWay(c, t, half)) break;
                // Where the road goes on in a wider way, that one's edge; on the carriageway of another road alongside he does not go.
                if (Roads.Nearest(new Utm33(c.x + side.x * (half + 0.3), c.y + side.y * (half + 0.3)), 8, RoadLayer.Any, pts[i].L.Id, out var other)
                    && other.Distance < other.Half - 0.3 && math.abs(math.dot(other.Tangent, t)) > 0.9 && math.abs(other.RoadY - pts[i].Y) < 1.5f)
                {
                    if (pts[math.max(i - 6, 0)].L.Id != other.Id && pts[math.min(i + 6, pts.Count - 1)].L.Id != other.Id) break;
                    half = math.max(half, other.Half);
                }
                float flat = RoadConstants.FlatHalf(half);
                bool kerb = pts[i].L.Paved && Roads.StreetWay(pts[i].L.Id);
                // Where he goes, and how far out he can step from there: the walker inside the shoulder, the cyclist onto it (not over a kerb).
                float lat = cyc ? half - math.min(0.5f, 0.25f * half) : kerb ? half + RoadConstants.KerbWidth + 0.35f : half + 0.3f;
                float reach = cyc ? kerb ? half - 0.3f : flat - 0.3f : flat - 0.2f;
                if (deck) { lat = math.min(lat, half + 0.15f); reach = lat; }   // a bridge's edge beam and rail stand at the shoulder's end
                if (!float.IsNaN(inLane)) { lat = inLane; reach = inLane; }
                float Surface(float d) => pts[i].Y + RoadConstants.BankHeight(bank, d, flat);
                bool Good(float d) { var q = c + side * d; return Free(q) && math.abs(Ground(q, Surface(d)) - Surface(d) - RoadConstants.RoadRibbonLift) < OwnGround; }
                if (!Good(lat))
                {
                    if (cyc) break;
                    lat = reach = half - 0.35f;   // a house on the shoulder, or none: he takes the carriageway's edge
                    if (!Good(lat)) break;
                }
                if (reach > lat && !Good(reach)) reach = lat;
                var at = c + side * lat;
                float step = p.Count > 0 ? (float)math.distance(at, p[p.Count - 1]) : 0f;
                if (p.Count > 0 && (step < 0.5f || math.dot(at - p[p.Count - 1], t) <= 0)) continue;   // the inside of a tight bend folds back
                p.Add(at); o.Add(side); cum.Add(p.Count > 1 ? cum[cum.Count - 1] + step : 0f); y.Add(Surface(lat)); room.Add(math.max(0f, reach - lat)); verge.Add(math.max(0f, flat - lat));
            }
            if (p.Count < 2 || cum[cum.Count - 1] < (anywhere ? 20f : cyc ? CycleLeast : WalkLeast)) return null;
            return new RoadPath { P = p.ToArray(), Out = o.ToArray(), S = cum.ToArray(), Y = y.ToArray(), Room = room.ToArray(), Verge = verge.ToArray() };
        }

        readonly List<Cemeteries.PathSeg> segs = new List<Cemeteries.PathSeg>();

        /// <summary>A mapped foot or cycle way runs beside the road here: people use that one, not the road.</summary>
        bool HasOwnWay(double2 c, double2 t, float half)
        {
            float reach = half + OwnWayM;
            segs.Clear();
            Cemeteries.PathSegs(Paths(new Utm33(c.x, c.y)), c - reach, c + reach, segs);
            foreach (var s in segs)
            {
                var ab = s.B - s.A; double len = math.length(ab);
                if (len < 1 || math.abs(math.dot(ab / len, t)) < 0.85) continue;   // crosses the road or leads away from it
                if (math.distance(c, s.A + ab * math.saturate(math.dot(c - s.A, ab) / (len * len))) < reach) return true;
            }
            return false;
        }
    }
}
