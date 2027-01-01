using System;
using System.Collections.Generic;
using Rally.Core;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.World
{
    /// <summary>
    /// No water inside road tubes (owner 2026-12-24, Oslo: "some are flooded w water"). The sea is one flat plane at <see cref="Water.SeaLevel"/> that
    /// follows the car, and lakes are flat polygons: a tunnel that dives under that level (Operatunnelen, Bjørvika to −15 m) had it standing across the tube.
    /// The car was dry (TileWorld.WaterAt), only the drawing was wrong. The tubes near the camera that a water surface can cut are sent to Rally/Water, which
    /// leaves its pixels inside them out. The 5 m pieces are joined to long straight runs, so a few cover a whole tunnel.
    /// </summary>
    /// <para>Since 2027-01-01 the road's open cuttings on dry ground too (<see cref="Cuttings"/>): a ramp down to such a tunnel lies under the sea's level before the mouth.</para>
    public sealed class DryTubes
    {
        /// <summary>An open road lower than this (m over sea) is looked at: its ditches, a metre under it, may lie under the sea's plane.</summary>
        public const float LowRoad = Water.SeaLevel + 1f;
        /// <summary>A cutting's box reaches this far from the road's middle (m; over dry ground the plane lies under the terrain anyway), less where the natural ground is sea; it stays this far from that sea.</summary>
        public const float CutReach = 24f, FromSea = 2f;
        /// <summary>Terrain under this is no sea but a trough the terrain model has itself (m; the sea lies near 0 in it), and the sea is at least this wide.</summary>
        const float UnderSea = -0.6f; const double SeaWide = 14;
        /// <summary>A cutting's run is looked at in pieces of this length (m), each as wide as the dry ground there; neighbours of one width are one box.</summary>
        const double CutBox = 30;
        /// <summary>A cutting's run may leave the road's line this far (m).</summary>
        const float CutSide = 2f;
        /// <summary>The most runs sent, nearest first (MAX_DRY_TUBES in Water.shader), the pieces looked at around the camera, and how often.</summary>
        public const int Max = 56;
        public const double Radius = 500;
        /// <summary>A water surface this near under a tube's floor or over its crown counts as in it (m: the swell, a lake against the DTM).</summary>
        public const float Margin = 1f;
        /// <summary>A run is this much wider and higher than the tube inside (m): its wall, and what a tube that changes width differs from its piece; only rock is there.</summary>
        public const float Rock = RoadConstants.TunnelWallThick + 1f;
        /// <summary>Pieces are one run while every joint lies within this of its straight line (m, sideways and up).</summary>
        const float RunSide = 0.4f, RunUp = 0.2f;

        /// <summary>A straight run of tube: its ends, the floor (road surface) at both, the half width and the height into the rock.</summary>
        public struct Run { public double2 A, B; public float Ya, Yb, Half, Top; }

        static readonly int CountId = Shader.PropertyToID("_DryTubeCount"), AId = Shader.PropertyToID("_DryTubeA"), BId = Shader.PropertyToID("_DryTubeB"), BoxId = Shader.PropertyToID("_DryTubeBox");
        readonly Vector4[] a = new Vector4[Max], b = new Vector4[Max];
        readonly List<TunnelPiece> pieces = new List<TunnelPiece>(256), wet = new List<TunnelPiece>(256);
        readonly List<Run> runs = new List<Run>(64), some = new List<Run>(64);
        readonly HashSet<double4> seen = new HashSet<double4>();   // a piece across a bucket's edge comes twice
        int count = -1;

        public IReadOnlyList<Run> Runs => runs;

        /// <summary>Can water at <paramref name="level"/> stand in this piece: the sea, or a lake or river, which lie on the natural ground there.</summary>
        public static bool Wet(in TunnelPiece p, float level)
            => level > math.min(p.Ya, p.Yb) - Margin && level < math.max(p.Ya, p.Yb) + RoadConstants.TunnelCrown(p.Half, p.Tube) + Margin;

        /// <summary>The pieces joined end to end to straight runs; every piece is in one run. Not <paramref name="join"/>: every piece its own (A/B).</summary>
        public static void Join(List<TunnelPiece> pieces, List<Run> output, bool join = true, float side = RunSide)
        {
            output.Clear();
            var from = new Dictionary<double2, int>(pieces.Count);
            var into = new HashSet<double2>();
            for (int i = 0; i < pieces.Count; i++) { from[pieces[i].A] = i; into.Add(pieces[i].B); }
            var used = new bool[pieces.Count];
            var mids = new List<double3>(64);
            for (int pass = 0; pass < 2; pass++)   // the chains' first pieces, then what is left (rings, forks)
                for (int i = 0; i < pieces.Count; i++)
                {
                    if (used[i] || (pass == 0 && into.Contains(pieces[i].A))) continue;
                    int k = i;
                    while (k >= 0 && !used[k])
                    {
                        var p = pieces[k]; used[k] = true; mids.Clear();
                        var run = new Run { A = p.A, B = p.B, Ya = p.Ya, Yb = p.Yb, Half = RoadConstants.TunnelHalf(p.Half, p.Tube) + Rock, Top = RoadConstants.TunnelCrown(p.Half, p.Tube) + Rock };
                        int next = -1;
                        while (join && from.TryGetValue(run.B, out next) && !used[next])
                        {
                            var q = pieces[next];
                            if (math.abs(q.Ya - run.Yb) > 0.05f || !Straight(run, q, mids, side)) break;
                            mids.Add(new double3(run.B, run.Yb));
                            run.B = q.B; run.Yb = q.Yb; used[next] = true;
                            run.Half = math.max(run.Half, RoadConstants.TunnelHalf(q.Half, q.Tube) + Rock);
                            run.Top = math.max(run.Top, RoadConstants.TunnelCrown(q.Half, q.Tube) + Rock);
                            next = -1;
                        }
                        output.Add(run); if (!join) break;
                        k = next >= 0 && next < pieces.Count && !used[next] ? next : -1;   // go on where the run bent
                    }
                }
        }

        static bool Straight(Run run, TunnelPiece q, List<double3> mids, float side)
        {
            double2 d = q.B - run.A; double len = math.length(d);
            if (len < 1e-3) return false;
            d /= len;
            bool On(double2 p, double y)
            {
                double2 r = p - run.A; double t = math.dot(r, d);
                return t > -0.1 && t < len + 0.1 && math.abs(r.x * d.y - r.y * d.x) <= side && math.abs(math.lerp(run.Ya, q.Yb, t / len) - y) <= RunUp;
            }
            if (!On(run.B, run.Yb)) return false;
            foreach (var m in mids) if (!On(m.xy, m.z)) return false;
            return true;
        }

        /// <summary>Is a water surface at <paramref name="y"/> left out at this point (the shader's test)?</summary>
        public static bool Inside(in Run r, double2 p, float y)
        {
            double2 ab = r.B - r.A; double len = math.max(math.length(ab), 1e-3); double2 d = ab / len, q = p - r.A;
            double t = math.dot(q, d);
            if (t < -Overlap || t > len + Overlap || math.abs(q.x * d.y - q.y * d.x) > r.Half) return false;
            float floor = (float)math.lerp(r.Ya, r.Yb, math.saturate(t / len));
            return y > floor - Margin && y < floor + r.Top;
        }

        /// <summary>A run reaches this far past its ends (m), so nothing shows between two that meet at an angle: on the outside of a bend, 8 m from the line, too.</summary>
        public const float Overlap = 2.5f;

        /// <summary>
        /// The boxes over the open roads that lie in a cutting under the sea's level where the natural ground (<paramref name="ground"/>) is dry land. Real sea is left alone: a box ends
        /// <see cref="FromSea"/> before it on either side, but never nearer than the road's own shoulder. A road whose own natural ground is sea (a causeway, a quay on the water) gets none, unless it lies half a metre under the sea: no road is open there.
        /// </summary>
        public static void Cuttings(List<TunnelPiece> low, Func<Utm33, float> ground, List<Run> output)
        {
            output.Clear();
            float G(double2 p) => ground(new Utm33(p.x, p.y));
            bool Flat(float g) => !(g >= Water.SeaLevel || g < UnderSea);   // as the terrain has the sea: near 0 (an unknown height too)
            // The sea is wide: a strip of such ground between dry ground and a trough, or along one's own bottom (the 1 m terrain has the trough itself), is not it.
            bool Sea(double2 p, double2 outward)
            {
                for (double o = 0; o <= SeaWide; o += 2) if (!Flat(G(p + outward * o))) return false;
                return true;
            }
            var cut = new List<TunnelPiece>(low.Count);
            foreach (var p in low)
            {
                var m = (p.A + p.B) / 2; float g = G(m), y = math.min(p.Ya, p.Yb); var d = math.normalizesafe(p.B - p.A); var n = new double2(-d.y, d.x);
                if (y < Water.SeaLevel - 0.5f || (g >= Water.SeaLevel ? g > y + 0.3f : y < Water.SeaLevel && !(Sea(m, n) && Sea(m, -n)))) cut.Add(new TunnelPiece { A = p.A, B = p.B, Ya = Water.SeaLevel, Yb = Water.SeaLevel, Half = p.Half });   // only the sea is kept out: the road's own height does not count, so the runs are long
            }
            if (cut.Count == 0) return;
            var joined = new List<Run>(); Join(cut, joined, true, CutSide);
            foreach (var r in joined)
            {
                double len = math.distance(r.A, r.B); int parts = math.max(1, (int)math.ceil(len / CutBox)), from = 0;
                double2 d = (r.B - r.A) / math.max(len, 1e-3), side = new double2(-d.y, d.x); double2 At(int k) => math.lerp(r.A, r.B, (double)k / parts);
                double Free(int k, double sign)
                {
                    double free = CutReach; int n = math.max(1, (int)math.ceil(len / parts / 5));
                    for (int i = 0; i <= n; i++)
                        for (double o = 0; o < free + FromSea; o += 2)
                            if (Sea(math.lerp(At(k), At(k + 1), (double)i / n) + side * (sign * o), side * sign)) { free = math.max(0, o - 2 - FromSea); break; }
                    return math.max(free, r.Half);   // the road itself and its shoulders, though the sea lies right beside it (62.60563, 6.24631)
                }
                double left = 0, right = 0;
                void Box(int to)
                {
                    if (left + right < 1) return;
                    var shift = side * (left - right) / 2;
                    output.Add(new Run { A = At(from) + shift, B = At(to) + shift, Ya = Water.SeaLevel, Yb = Water.SeaLevel, Half = (float)((left + right) / 2), Top = 1 });
                }
                for (int k = 0; k < parts; k++)
                {
                    double le = Free(k, 1), ri = Free(k, -1);
                    if (k > 0 && (math.abs(le - left) > 2 || math.abs(ri - right) > 2)) { Box(k); from = k; left = le; right = ri; }
                    else if (k > 0) { left = math.min(left, le); right = math.min(right, ri); }
                    else { left = le; right = ri; }
                }
                Box(parts);
            }
        }

        readonly List<Run> cuttings = new List<Run>(32);

        /// <summary>The runs around the camera, worked out and sent to the shaders.</summary>
        public void Update(IRoadQuery roads, float3 camera, Func<Utm33, float> ground, Predicate<TunnelPiece> not = null)
        {
            pieces.Clear(); runs.Clear(); seen.Clear(); cuttings.Clear();
            if (TileWorld.DryCuttings && roads is ISunkenRoads low && low.LowSegmentCount > 0)
            {
                low.LowSegmentsNear(FloatingOrigin.ToUtm(camera), Radius, pieces);
                Cuttings(pieces, ground, cuttings); pieces.Clear();
            }
            if (roads != null && (roads.TunnelSegmentCount > 0 || cuttings.Count > 0))
            {
                roads.TunnelSegmentsNear(FloatingOrigin.ToUtm(camera), Radius, pieces);
                if (not != null) pieces.RemoveAll(not);   // tubes that are not drawn (yet): the water stays whole
                var cam = FloatingOrigin.ToUtm(camera); var c = new double2(cam.E, cam.N);
                for (int fresh = 0; fresh < 2; fresh++)   // the sea's first: a lake seldom stands in a tube
                {
                    wet.Clear();
                    foreach (var p in pieces)
                    {
                        var m = (p.A + p.B) / 2;
                        if (Wet(p, fresh == 0 ? Water.SeaLevel : ground(new Utm33(m.x, m.y))) && seen.Add(new double4(p.A, p.B))) wet.Add(p);
                    }
                    Join(wet, some); if (fresh == 0) some.AddRange(cuttings);
                    if (some.Count == 0) continue;
                    some.Sort((x, y) => Dist(x, c).CompareTo(Dist(y, c)));
                    runs.AddRange(some);
                }
            }
            int n = math.min(Max, runs.Count);
            if (n == 0 && count == 0) return;
            count = n;
            var box = new Vector4(float.MaxValue, float.MaxValue, float.MinValue, float.MinValue);
            for (int i = 0; i < n; i++)
            {
                var r = runs[i];
                var p = FloatingOrigin.ToWorldXZ(new Utm33(r.A.x, r.A.y)); var q = FloatingOrigin.ToWorldXZ(new Utm33(r.B.x, r.B.y));
                a[i] = new Vector4(p.x, p.y, q.x, q.y); b[i] = new Vector4(r.Ya, r.Yb, r.Half, r.Top);
                float g = r.Half + Overlap;
                box.x = math.min(box.x, math.min(p.x, q.x) - g); box.y = math.min(box.y, math.min(p.y, q.y) - g);
                box.z = math.max(box.z, math.max(p.x, q.x) + g); box.w = math.max(box.w, math.max(p.y, q.y) + g);
            }
            Shader.SetGlobalVectorArray(AId, a);
            Shader.SetGlobalVectorArray(BId, b);
            Shader.SetGlobalFloat(CountId, n);
            Shader.SetGlobalVector(BoxId, box);
        }

        static double Dist(in Run r, double2 c)
        {
            double2 ab = r.B - r.A; double l2 = math.lengthsq(ab);
            return math.distancesq(c, r.A + (l2 > 1e-9 ? math.saturate(math.dot(c - r.A, ab) / l2) : 0) * ab);
        }
    }
}
