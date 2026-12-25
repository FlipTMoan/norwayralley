using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Roads
{
    /// <summary>
    /// Where ordinary bridges have their piers (owner 2026-12-25: "this bridge is a suspension bridge so no pilars underneath. Try to work this
    /// out for other bridges in norway"): Statens vegvesen's register (NVDB 60) gives each bridge's length and longest span, so a bridge has at most
    /// ceil(length / longest span - 0.05) - 1 piers, none where one span carries it, and its longest span lies over the water, railway or road it
    /// crosses. Made by bake/gen_bridge_piers.py per OSM way (Resources/Bridges/Piers.bytes, ~40 kB): a pier's place is metres from the way's first
    /// node, the same whichever region or tile holds that part of the deck. A bridge not in the file has a pier about every 30 m, as before
    /// (<see cref="Bridges.MarkSpans"/>); the largest ones are <see cref="BridgeTable"/>'s.
    /// </summary>
    public static class BridgePiers
    {
        public readonly struct Entry
        {
            /// <summary>The longest span (m); 0: carried from above or by an arch, the deck is thin.</summary>
            public readonly int Span;
            /// <summary>A road, railway or path passes under it.</summary>
            public readonly bool Passes;
            /// <summary>The piers, metres from the way's first node.</summary>
            public readonly float[] At;
            public Entry(int span, bool passes, float[] at) { Span = span; Passes = passes; At = at; }
        }

        /// <summary>A/B switch for previews and tests: false gives every bridge piers by the old rule.</summary>
        public static bool On = true;
        static Dictionary<long, Entry> byWay;

        public static bool For(long way, out Entry e)
        {
            e = default; if (!On) return false;
            if (byWay == null) { var t = Resources.Load<TextAsset>("Bridges/Piers"); byWay = t != null ? Read(t.bytes) : new Dictionary<long, Entry>(); if (t != null) Resources.UnloadAsset(t); }
            return byWay.TryGetValue(way, out e);
        }

        /// <summary>The file: "BPI1", the number of ways, then per way its id less the last one's (varint), piers | 128 when something passes under, span, the piers (uint16, half metres).</summary>
        public static Dictionary<long, Entry> Read(byte[] b)
        {
            if (b.Length < 8 || b[0] != 'B' || b[1] != 'P' || b[2] != 'I' || b[3] != '1') throw new FormatException("not a pier file");
            int n = BitConverter.ToInt32(b, 4), at = 8; long id = 0; var d = new Dictionary<long, Entry>(n, Rally.Core.LongKeys.Comparer);
            for (int k = 0; k < n; k++)
            {
                for (int shift = 0; ; shift += 7) { byte v = b[at++]; id += (long)(v & 127) << shift; if (v < 128) break; }
                int c = b[at++], span = b[at++]; var p = (c & 127) == 0 ? Array.Empty<float>() : new float[c & 127];
                for (int i = 0; i < p.Length; i++, at += 2) p[i] = (b[at] | b[at + 1] << 8) / 2f;
                d[id] = new Entry(span, (c & 128) != 0, p);
            }
            return d;
        }

        /// <summary>
        /// The register's piers on a piece of a way: <paramref name="s"/> its samples' metres from the way's first node. A pier that would stand on
        /// something (<paramref name="blocked"/>) moves along the deck to the nearest free sample, at most <see cref="Bridges.PierShift"/> of
        /// the way to its neighbours; none free: no pier, as in <see cref="Bridges.MarkSpans"/>.
        /// </summary>
        public static void Place(in Entry e, float[] s, bool[] pier, Func<int, bool> blocked = null)
        {
            int n = s.Length; Array.Clear(pier, 0, n);
            for (int k = 0; k < e.At.Length; k++)
            {
                float at = e.At[k]; if (n < 2 || at < s[0] || at >= s[n - 1]) continue;   // another piece's
                float reach = (float)Bridges.PierShift * math.min(k > 0 ? at - e.At[k - 1] : at + 1, k + 1 < e.At.Length ? e.At[k + 1] - at : 1e9f);
                int best = -1; float bestD = float.MaxValue, first = float.MaxValue; int near = 0;
                for (int i = 0; i < n; i++) { float d = math.abs(s[i] - at); if (d < first) { first = d; near = i; } }
                if (blocked == null || !blocked(near)) best = near;
                else for (int i = 0; i < n; i++) { float d = math.abs(s[i] - at); if (d <= reach && d < bestD && !blocked(i)) { bestD = d; best = i; } }
                if (best > 0 && best < n - 1) pier[best] = true;
            }
        }

        /// <summary>
        /// How deep (m under the slab's top) the girder of a registered bridge is: 1/22 of its longest span, at least the slab, at most 3.5 m; no deeper than
        /// the room over what is under it: 5.2 m over the ground where a road, railway or path passes, else about a third of the height.
        /// </summary>
        public static float Girder(in Entry e, float top, float ground)
        {
            float slab = Rally.Core.RoadConstants.DeckThickness, room = e.Passes ? top - ground - 5.2f : (top - ground) * 0.35f;
            return math.max(slab, math.min(math.min(e.Span / 22f, 3.5f), room));
        }
    }
}
