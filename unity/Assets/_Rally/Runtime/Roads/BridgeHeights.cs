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
        static Dictionary<long, (double[] s, double[] h)> byWay;

        /// <summary>The heights along a way: metres from its first node (the last point is its end) and metres above sea level.</summary>
        public static bool For(long way, out (double[] s, double[] h) e)
        {
            e = default; if (!On) return false;
            if (byWay == null) { var t = Resources.Load<TextAsset>("Bridges/Heights"); byWay = t != null ? Read(t.bytes) : new Dictionary<long, (double[], double[])>(); if (t != null) Resources.UnloadAsset(t); }
            return byWay.TryGetValue(way, out e);
        }

        static Dictionary<long, (double[] s, double[] h)> tubes;
        /// <summary>The surveyed floor of a road tunnel's way (NVDB 67; Resources/Bridges/Tubes.bytes, the same maker and format), for <see cref="Tunnels.RegisterFloors"/>.</summary>
        public static bool Tube(long way, out (double[] s, double[] h) e)
        {
            if (tubes == null) { var t = Resources.Load<TextAsset>("Bridges/Tubes"); tubes = t != null ? Read(t.bytes) : new Dictionary<long, (double[], double[])>(); if (t != null) Resources.UnloadAsset(t); }
            return tubes.TryGetValue(way, out e);
        }

        public static Dictionary<long, (double[] s, double[] h)> Read(byte[] b)
        {
            if (b.Length < 8 || b[0] != 'B' || b[1] != 'H' || b[2] != 'I' || b[3] != '1') throw new FormatException("not a height file");
            int n = BitConverter.ToInt32(b, 4), at = 8; long id = 0; var d = new Dictionary<long, (double[], double[])>(n, Rally.Core.LongKeys.Comparer);
            long Var() { long v = 0; for (int shift = 0; ; shift += 7) { byte x = b[at++]; v |= (long)(x & 127) << shift; if (x < 128) return v; } }
            for (int k = 0; k < n; k++)
            {
                id += Var(); int c = (int)Var(); var s = new double[c]; var h = new double[c]; long ps = 0, ph = 0;
                for (int i = 0; i < c; i++) { ps += Var(); long z = Var(); ph += (z & 1) == 0 ? z >> 1 : -((z + 1) >> 1); s[i] = ps / 2.0; h[i] = ph / 10.0; }
                d[id] = (s, h);
            }
            return d;
        }
    }
}
