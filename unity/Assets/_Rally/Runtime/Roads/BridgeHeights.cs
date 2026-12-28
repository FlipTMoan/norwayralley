using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Roads
{
    /// <summary>
    /// The surveyed road heights over ordinary bridges (law 7 of <see cref="RoadLaws"/>; tasks/plan_20261226_road_laws.md): Statens vegvesen's road lines along the OSM bridge ways, made by
    /// bake/gen_bridge_heights.py (Resources/Bridges/Heights.bytes). A deck whose ways all have them is drawn at them; the others are graded from the terrain as before.
    /// </summary>
    public static class BridgeHeights
    {
        /// <summary>A/B switch: true draws decks at their surveyed heights.</summary>
        public static bool On = false;
        static readonly Packed decks = new Packed("Bridges/Heights"), tubes = new Packed("Bridges/Tubes");

        /// <summary>The heights along a way: metres from its first node (the last point is its end) and metres above sea level.</summary>
        public static bool For(long way, out (double[] s, double[] h) e)
        {
            e = default; return On && decks.Find(way, out e);
        }

        /// <summary>The surveyed floor of a road tunnel's way (NVDB 67; Resources/Bridges/Tubes.bytes, the same maker and format), for <see cref="Tunnels.RegisterFloors"/>.</summary>
        public static bool Tube(long way, out (double[] s, double[] h) e)
            => tubes.Find(way, out e);

        /// <summary>A height file as it is and where each way begins in it: a way is unpacked when it is asked for (all of it unpacked took ten times the file).</summary>
        sealed class Packed
        {
            readonly string name; byte[] file; long[] ids; int[] at;
            public Packed(string name) { this.name = name; }
            public bool Find(long way, out (double[] s, double[] h) e)
            {
                if (ids == null) { var t = Resources.Load<TextAsset>(name); Index(t != null ? t.bytes : null); if (t != null) Resources.UnloadAsset(t); }
                e = default; int k = Array.BinarySearch(ids, way); if (k < 0) return false; int p = at[k]; e = Points(file, ref p); return true;
            }
            void Index(byte[] b)
            {
                file = b; int n = b == null ? 0 : BitConverter.ToInt32(b, 4), p = 8; long id = 0; ids = new long[n]; at = new int[n];
                for (int k = 0; k < n; k++) { id += Var(b, ref p); ids[k] = id; at[k] = p; int c = (int)Var(b, ref p); for (int i = 0; i < 2 * c; i++) Var(b, ref p); }
            }
        }
        static long Var(byte[] b, ref int at) { long v = 0; for (int shift = 0; ; shift += 7) { byte x = b[at++]; v |= (long)(x & 127) << shift; if (x < 128) return v; } }
        static (double[] s, double[] h) Points(byte[] b, ref int at)
        {
            int c = (int)Var(b, ref at); var s = new double[c]; var h = new double[c]; long ps = 0, ph = 0;
            for (int i = 0; i < c; i++) { ps += Var(b, ref at); long z = Var(b, ref at); ph += (z & 1) == 0 ? z >> 1 : -((z + 1) >> 1); s[i] = ps / 2.0; h[i] = ph / 10.0; }
            return (s, h);
        }

        /// <summary>The whole file unpacked (tests).</summary>

        public static Dictionary<long, (double[] s, double[] h)> Read(byte[] b)
        {
            if (b.Length < 8 || b[0] != 'B' || b[1] != 'H' || b[2] != 'I' || b[3] != '1') throw new FormatException("not a height file");
            int n = BitConverter.ToInt32(b, 4), at = 8; long id = 0; var d = new Dictionary<long, (double[], double[])>(n, Rally.Core.LongKeys.Comparer);
            for (int k = 0; k < n; k++) { id += Var(b, ref at); d[id] = Points(b, ref at); }
            return d;
        }
    }
}
