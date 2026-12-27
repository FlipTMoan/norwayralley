using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Roads
{
    /// <summary>
    /// The surveyed road heights at tunnel mouths and on the road outside them, 200 m at most (tasks/plan_20261226_road_laws.md, step D): the 20 m terrain has the mountain there, 3-18 m over the road, and the road
    /// climbed to it. The mouth then stands in a cutting. Made by bake/gen_mouth_heights.py per OSM way (Resources/Bridges/Mouths.bytes), so every region has the same. A mouth not in the file keeps the terrain's height.
    /// </summary>
    public static class MouthHeights
    {
        /// <summary>A/B switch: true takes the surveyed heights.</summary>
        public static bool On = false;
        static Dictionary<long, (double start, double end)> tubes; static Dictionary<long, (float[] s, float[] h, float[] w)> roads;

        static void Load() { if (tubes != null) return; var t = Resources.Load<TextAsset>("Bridges/Mouths"); if (t == null) { tubes = new Dictionary<long, (double, double)>(); roads = new Dictionary<long, (float[], float[], float[])>(); return; } Read(t.bytes, out tubes, out roads); Resources.UnloadAsset(t); }

        /// <summary>The road's height at an end of a tunnel way that is a mouth; NaN: not surveyed.</summary>
        public static double Mouth(long tube, bool start) { if (!On) return double.NaN; Load(); return tubes.TryGetValue(tube, out var e) ? start ? e.start : e.end : double.NaN; }

        /// <summary>The ground a road is fitted to at metres from its first node: <paramref name="g"/> (its body on it), the surveyed height by a mouth, between them where that fades.</summary>
        public static double At(long way, double s, double g)
        {
            if (!On) return g; Load(); if (!roads.TryGetValue(way, out var r)) return g;
            int n = r.s.Length; if (s < r.s[0] - 3 || s > r.s[n - 1] + 3) return g;
            int i = 0; while (i + 2 < n && r.s[i + 1] < s) i++;
            double t = n < 2 ? 0 : math.saturate((s - r.s[i]) / math.max(1e-3, r.s[i + 1] - r.s[i])); int j = math.min(i + 1, n - 1);
            return math.lerp(g, math.lerp(r.h[i], r.h[j], t), math.lerp(r.w[i], r.w[j], t));
        }

        public static void Read(byte[] b, out Dictionary<long, (double start, double end)> tubes, out Dictionary<long, (float[] s, float[] h, float[] w)> roads)
        {
            if (b.Length < 12 || b[0] != 'M' || b[1] != 'H' || b[2] != 'I' || b[3] != '1') throw new FormatException("not a mouth file");
            int nt = BitConverter.ToInt32(b, 4), nr = BitConverter.ToInt32(b, 8), at = 12; long id = 0;
            long Var() { long v = 0; for (int shift = 0; ; shift += 7) { byte x = b[at++]; v |= (long)(x & 127) << shift; if (x < 128) return v; } }
            float H() { float h = (short)(b[at] | b[at + 1] << 8) / 10f; at += 2; return h; }
            tubes = new Dictionary<long, (double, double)>(nt, Rally.Core.LongKeys.Comparer); roads = new Dictionary<long, (float[], float[], float[])>(nr, Rally.Core.LongKeys.Comparer);
            for (int k = 0; k < nt; k++) { id += Var(); int e = b[at++]; double s = (e & 1) != 0 ? H() : double.NaN, f = (e & 2) != 0 ? H() : double.NaN; tubes[id] = (s, f); }
            id = 0;
            for (int k = 0; k < nr; k++)
            {
                id += Var(); int n = (int)Var(); var s = new float[n]; var h = new float[n]; var w = new float[n]; long ps = 0;
                for (int i = 0; i < n; i++) { ps += Var(); s[i] = ps / 2f; h[i] = H(); w[i] = b[at++] / 255f; }
                roads[id] = (s, h, w);
            }
        }
    }
}
