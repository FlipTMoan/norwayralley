using System;
using System.Collections.Generic;
using System.IO;
using Rally.Core;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.World
{
    public enum HarbourKind : byte { Marina, Harbour, Fishing, Slipway }

    /// <summary>One harbour of the table: OSM marina, harbour or slipway, its outline (areas) and the piers boats tie to.</summary>
    public sealed class Harbour
    {
        public long Id;
        public HarbourKind Kind;
        public Utm33 Centre;
        public float Radius;
        /// <summary>OSM capacity (berths); 0: not tagged.</summary>
        public int Capacity;
        /// <summary>The area's outline (m from <see cref="Centre"/>), empty for a node.</summary>
        public readonly List<float2> Ring = new List<float2>();
        /// <summary>Piers / jetties (m from <see cref="Centre"/>); an area pier is its closed outline.</summary>
        public readonly List<Pier> Piers = new List<Pier>();
    }

    public sealed class Pier
    {
        public bool Area;
        public readonly List<float2> Points = new List<float2>();
        float2 lo = float.MaxValue, hi = float.MinValue;
        /// <summary>A point within <paramref name="margin"/> of the pier's box (worked out on first use).</summary>
        public bool Near(float2 q, float margin)
        {
            if (lo.x > hi.x) foreach (var p in Points) { lo = math.min(lo, p); hi = math.max(hi, p); }
            return math.all(q >= lo - margin) && math.all(q <= hi + margin);
        }
    }

    /// <summary>
    /// The harbour table (bake/bake_harbours.py → Resources/Boats/Harbours.bytes, © OpenStreetMap contributors, ODbL): read once,
    /// looked up by a 4 km grid. Plan: tasks/plan_20261216_boats.md (the table moves into the bundle's poi group at the next bake).
    /// </summary>
    public sealed class HarbourTable
    {
        public const double CellM = 4096;
        public readonly List<Harbour> All = new List<Harbour>();
        readonly Dictionary<long, List<Harbour>> grid = new Dictionary<long, List<Harbour>>();

        public static HarbourTable Load()
        {
            var asset = Resources.Load<TextAsset>("Boats/Harbours");
            if (asset == null) { RallyLog.Info("boats: no harbour table (Resources/Boats/Harbours)"); return new HarbourTable(); }
            var t = Parse(asset.bytes);
            Resources.UnloadAsset(asset);
            return t;
        }

        public static HarbourTable Parse(byte[] data)
        {
            var t = new HarbourTable();
            using var r = new BinaryReader(new MemoryStream(data));
            if (r.ReadByte() != 'G' || r.ReadByte() != 'T' || r.ReadByte() != 'B' || r.ReadByte() != 'H') throw new InvalidDataException("not a harbour table");
            if (r.ReadUInt16() != 1) throw new InvalidDataException("harbour table version");
            uint n = r.ReadUInt32();
            for (uint i = 0; i < n; i++)
            {
                var h = new Harbour { Id = r.ReadInt64(), Kind = (HarbourKind)r.ReadByte() };
                r.ReadByte();
                h.Centre = new Utm33(r.ReadInt32() * 0.1, r.ReadInt32() * 0.1);
                h.Radius = r.ReadUInt16();
                h.Capacity = r.ReadUInt16();
                int rn = r.ReadUInt16();
                for (int k = 0; k < rn; k++) h.Ring.Add(new float2(r.ReadInt16() * 0.5f, r.ReadInt16() * 0.5f));
                int pn = r.ReadUInt16();
                for (int k = 0; k < pn; k++)
                {
                    var p = new Pier { Area = (r.ReadByte() & 1) != 0 };
                    int c = r.ReadUInt16();
                    for (int j = 0; j < c; j++) p.Points.Add(new float2(r.ReadInt16() * 0.5f, r.ReadInt16() * 0.5f));
                    h.Piers.Add(p);
                }
                t.Add(h);
            }
            return t;
        }

        public void Add(Harbour h)
        {
            All.Add(h);
            long key = Key((int)math.floor(h.Centre.E / CellM), (int)math.floor(h.Centre.N / CellM));
            if (!grid.TryGetValue(key, out var list)) grid[key] = list = new List<Harbour>();
            list.Add(h);
        }

        static long Key(int i, int j) => ((long)i << 32) ^ (uint)j;

        /// <summary>The harbours whose centre is within <paramref name="radius"/> m of <paramref name="p"/>.</summary>
        public void Near(Utm33 p, double radius, List<Harbour> output)
        {
            int i0 = (int)math.floor((p.E - radius) / CellM), i1 = (int)math.floor((p.E + radius) / CellM);
            int j0 = (int)math.floor((p.N - radius) / CellM), j1 = (int)math.floor((p.N + radius) / CellM);
            for (int i = i0; i <= i1; i++)
                for (int j = j0; j <= j1; j++)
                    if (grid.TryGetValue(Key(i, j), out var list))
                        foreach (var h in list)
                        {
                            double dx = h.Centre.E - p.E, dy = h.Centre.N - p.N;
                            if (dx * dx + dy * dy <= radius * radius) output.Add(h);
                        }
        }
    }
}
