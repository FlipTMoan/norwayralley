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
        // The file as it is (137 KB) and where each way begins in it; a way is unpacked when it is asked for, the last one kept (all of it unpacked took some 0.9 MB).
        static byte[] file; static long[] tubeIds, roadIds; static int[] tubeAt, roadAt; static long last; static bool lastHas; static (float[] s, float[] h, float[] w) lastRoad;

        static void Load()
        {
            if (tubeIds != null) return;
            var t = Resources.Load<TextAsset>("Bridges/Mouths"); Index(t != null ? t.bytes : null); if (t != null) Resources.UnloadAsset(t);
        }
        static void Index(byte[] b)
        {
            file = b; last = long.MinValue; int nt = b == null ? 0 : BitConverter.ToInt32(b, 4), nr = b == null ? 0 : BitConverter.ToInt32(b, 8), at = 12; long id = 0;
            tubeIds = new long[nt]; tubeAt = new int[nt]; roadIds = new long[nr]; roadAt = new int[nr];
            for (int k = 0; k < nt; k++) { id += Var(b, ref at); tubeIds[k] = id; tubeAt[k] = at; int e = b[at++]; at += 2 * ((e & 1) + (e >> 1 & 1)); }
            id = 0; for (int k = 0; k < nr; k++) { id += Var(b, ref at); roadIds[k] = id; roadAt[k] = at; int n = (int)Var(b, ref at); for (int i = 0; i < n; i++) { Var(b, ref at); at += 3; } }
        }
        static long Var(byte[] b, ref int at) { long v = 0; for (int shift = 0; ; shift += 7) { byte x = b[at++]; v |= (long)(x & 127) << shift; if (x < 128) return v; } }
        static float High(byte[] b, ref int at) { float h = (short)(b[at] | b[at + 1] << 8) / 10f; at += 2; return h; }
        static bool Road(long way, out (float[] s, float[] h, float[] w) r)
        {
            if (way != last) { last = way; int k = Array.BinarySearch(roadIds, way); lastHas = k >= 0; if (lastHas) { int at = roadAt[k]; lastRoad = Points(file, ref at); } }
            r = lastRoad; return lastHas;
        }
        static (float[] s, float[] h, float[] w) Points(byte[] b, ref int at)
        {
            int n = (int)Var(b, ref at); var s = new float[n]; var h = new float[n]; var w = new float[n]; long ps = 0;
            for (int i = 0; i < n; i++) { ps += Var(b, ref at); s[i] = ps / 2f; h[i] = High(b, ref at); w[i] = b[at++] / 255f; }
            return (s, h, w);
        }

        /// <summary>The road's height at an end of a tunnel way that is a mouth; NaN: not surveyed.</summary>
        public static double Mouth(long tube, bool start) 
        {
            if (!On) return double.NaN; Load(); int k = Array.BinarySearch(tubeIds, tube); if (k < 0) return double.NaN;
            int at = tubeAt[k], e = file[at++]; float s = (e & 1) != 0 ? High(file, ref at) : float.NaN; return start ? s : (e & 2) != 0 ? High(file, ref at) : double.NaN;
        }

        /// <summary>The ground a road is fitted to at metres from its first node: <paramref name="g"/> (its body on it), the surveyed height by a mouth, between them where that fades.</summary>
        public static double At(long way, double s, double g)
        {
            if (!On) return g; Load(); if (!Road(way, out var r)) return g;
            int n = r.s.Length; if (s < r.s[0] - 3 || s > r.s[n - 1] + 3) return g;
            int i = 0; while (i + 2 < n && r.s[i + 1] < s) i++;
            double t = n < 2 ? 0 : math.saturate((s - r.s[i]) / math.max(1e-3, r.s[i + 1] - r.s[i])); int j = math.min(i + 1, n - 1);
            return math.lerp(g, math.lerp(r.h[i], r.h[j], t), math.lerp(r.w[i], r.w[j], t));
        }

        /// <summary>The whole file unpacked (tests).</summary>
        public static void Read(byte[] b, out Dictionary<long, (double start, double end)> tubes, out Dictionary<long, (float[] s, float[] h, float[] w)> roads)
        {
            if (b.Length < 12 || b[0] != 'M' || b[1] != 'H' || b[2] != 'I' || b[3] != '1') throw new FormatException("not a mouth file");
            int nt = BitConverter.ToInt32(b, 4), nr = BitConverter.ToInt32(b, 8), at = 12; long id = 0;
            tubes = new Dictionary<long, (double, double)>(nt, Rally.Core.LongKeys.Comparer); roads = new Dictionary<long, (float[], float[], float[])>(nr, Rally.Core.LongKeys.Comparer);
            for (int k = 0; k < nt; k++) { id += Var(b, ref at); int e = b[at++]; double s = (e & 1) != 0 ? High(b, ref at) : double.NaN, f = (e & 2) != 0 ? High(b, ref at) : double.NaN; tubes[id] = (s, f); }
            id = 0;
            for (int k = 0; k < nr; k++) { id += Var(b, ref at); roads[id] = Points(b, ref at); }
        }
    }
}
