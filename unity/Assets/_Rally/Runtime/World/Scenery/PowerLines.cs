using System.Collections;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.World
{
    /// <summary>A power pole or tower: its root (tile-local xz), the unit vector along its cross-arm, and its kind.</summary>
    public struct PowerPole { public float2 Pos, Across; public bool Tower; }

    /// <summary>
    /// Poles and wires of the OSM power lines of one coarse tile (Features.PowerLines: power=line → steel portal towers, minor_line →
    /// wooden H-poles; tasks/plan_20261212_shores.md). A pole stands on every mapped vertex and, where a straight piece is longer
    /// than <see cref="SceneryRules.MinorSpan"/> / <see cref="SceneryRules.LineSpan"/>, evenly between. The cross-arm lies across the
    /// line (the bisector at a bend). Each tile's features hold the whole way, so a tile draws the poles inside its square and the spans
    /// that start at them: every pole and span is drawn once, whichever tiles are loaded. Three conductors a span, sagging
    /// (<see cref="SceneryRules.Sag"/>), each end on the drawn ground at its pole (Rally/Wire).
    /// </summary>
    public static class PowerLines
    {
        public static readonly Color32 Conductor = new Color32(96, 98, 100, 255);
        readonly static List<float2> pts = new List<float2>();
        readonly static List<float2> across = new List<float2>();

        public static void Build(Features f, Utm33 tileOrigin, float size, List<PowerPole> poles, List<WireSpan> wires)
        {
            var e = Steps(f, tileOrigin, size, poles, wires);
            while (e.MoveNext()) { }
        }

        /// <summary>Mapped poles looked at between two steps of <see cref="Steps"/>.</summary>
        const int PolesPerStep = 120;

        /// <summary><see cref="Build"/> in steps of about <see cref="PolesPerStep"/> mapped and added poles (SceneryLayer runs ~1.5 ms of steps a frame); the same result.</summary>
        public static IEnumerator Steps(Features f, Utm33 tileOrigin, float size, List<PowerPole> poles, List<WireSpan> wires)
        {
            poles.Clear(); wires.Clear();
            if (f?.PowerLines == null) yield break;
            int work = 0;
            foreach (var line in f.PowerLines)
            {
                if (work >= PolesPerStep) { work = 0; yield return null; }
                if (line.Points == null || line.Points.Count < 2) continue;
                bool tower = SceneryRules.IsTransmission(line.Kind);
                Poles(line.Points, tileOrigin, tower, pts, across);
                work += pts.Count;
                float h = tower ? SceneryRules.LineHeight - SceneryRules.LineWireDrop : SceneryRules.MinorHeight + SceneryRules.MinorWireDrop;
                var offsets = tower ? SceneryRules.LineConductors : SceneryRules.MinorConductors;
                for (int i = 0; i < pts.Count; i++)
                {
                    if ((i & 255) == 255) yield return null;   // a long line through the tile (hundreds of km of pylons)
                    if (!Inside(pts[i], size)) continue;
                    poles.Add(new PowerPole { Pos = pts[i], Across = across[i], Tower = tower });
                    if (i + 1 >= pts.Count) continue;
                    float span = math.distance(pts[i], pts[i + 1]);
                    if (span < 1f) continue;
                    float sag = SceneryRules.Sag(span, tower);
                    int segs = math.clamp((int)math.ceil(span / 12f), 2, 16);
                    foreach (float o in offsets)
                        wires.Add(new WireSpan
                        {
                            A = pts[i] + across[i] * o, B = pts[i + 1] + across[i + 1] * o, RootA = pts[i], RootB = pts[i + 1],
                            Ha = h, Hb = h, Sag = sag, Radius = tower ? 0.016f : 0.007f, Segments = segs, Colour = Conductor,
                        });
                }
            }
        }

        static bool Inside(float2 p, float size) => p.x >= 0 && p.y >= 0 && p.x < size && p.y < size;

        /// <summary>The poles along a way (tile-local) and their cross-arm directions (left of the way's direction: the same for every span, so a conductor keeps its side).</summary>
        public static void Poles(List<Utm33> way, Utm33 origin, bool tower, List<float2> outPts, List<float2> outAcross)
        {
            outPts.Clear(); outAcross.Clear();
            int m = way.Count;
            for (int k = 0; k < m; k++)
            {
                var a = Local(way[k], origin);
                float2 dirIn = k > 0 ? Dir(Local(way[k - 1], origin), a) : 0, dirOut = k + 1 < m ? Dir(a, Local(way[k + 1], origin)) : 0;
                var d = dirIn + dirOut;
                if (math.lengthsq(d) < 1e-6f) d = math.lengthsq(dirOut) > 0 ? dirOut : dirIn;
                d = math.normalizesafe(d, new float2(1, 0));
                outPts.Add(a); outAcross.Add(new float2(-d.y, d.x));
                if (k + 1 >= m) break;
                var b = Local(way[k + 1], origin);
                int spans = SceneryRules.Spans(math.distance(a, b), tower);
                var side = new float2(-dirOut.y, dirOut.x);
                for (int j = 1; j < spans; j++) { outPts.Add(math.lerp(a, b, j / (float)spans)); outAcross.Add(side); }
            }
        }

        static float2 Local(Utm33 p, Utm33 o) => new float2((float)(p.E - o.E), (float)(p.N - o.N));
        static float2 Dir(float2 a, float2 b) => math.normalizesafe(b - a);
    }
}
