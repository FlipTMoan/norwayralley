using System;
using System.Collections.Generic;
using Rally.Core;

namespace Rally.Geo
{
    /// <summary>
    /// What the road register says stands on the walls of a tunnel beside its signs: emergency stations (NVDB 500), exits (801), hydrants (209); bake/gen_tube_objects.py. They go the way of the
    /// registered plates (Rally.World.SignPlacement), so they find their road, their wall and each other as those do: a station or an exit without its own sign gets one, <c>600</c> with phone and
    /// extinguisher or <c>570.1</c>; a kiosk that has its sign only says so (<see cref="Kiosk"/>); a hydrant is a cabinet without a sign (<see cref="Valve"/>), there is no road sign for it.
    /// </summary>
    public static partial class TubeObjects
    {
        /// <summary>A plate's code that is no sign: the station near here is a kiosk; a hydrant hangs here. As a made plate's label <see cref="Kiosk"/> says that its station is one.</summary>
        public const string Kiosk = "kiosk", Valve = "hydrant";
        /// <summary>Their ids go down from here.</summary>
        public const long FirstId = -7_000_000_000L;
        const string Digits = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
        const int Tile = 2048, Chars = 7;

        static Dictionary<(int, int), (int from, int n)> index;

        /// <summary>Under <see cref="FirstId"/> in every tile: west of the zone's middle by 500 km (Bergen) the tile's number is negative, and so was the remainder; those objects
        /// passed for NVDB's own plates, and a hydrant beside an open road broke off the whole tile's signs (2026-12-31).</summary>
        static long IdOf(int i, int j, int k) { const long Room = 1_000_000_000L; return FirstId - (((long)(i * 100_003 + j) * 512 + k) % Room + Room) % Room; }

        /// <summary>The objects of the 2 048 m tile (<paramref name="i"/>, <paramref name="j"/>) as plates, with negative ids.</summary>
        public static List<SignPlate> At(int i, int j)
        {
            var made = new List<SignPlate>();
            if (index == null)
            {
                var all = new Dictionary<(int, int), (int, int)>();
                for (int at = 0; at < Table.Length;)
                {
                    int comma = Table.IndexOf(',', at), colon = Table.IndexOf(':', comma), end = Table.IndexOf(';', colon); if (end < 0) end = Table.Length;
                    all[(int.Parse(Table.Substring(at, comma - at)), int.Parse(Table.Substring(comma + 1, colon - comma - 1)))] = (colon + 1, (end - colon - 1) / Chars); at = end + 1;
                }
                index = all;
            }
            if (!index.TryGetValue((i, j), out var run)) return made;
            for (int k = 0; k < run.n; k++)
            {
                long v = 0; for (int c = 0; c < Chars; c++) v = v << 6 | (long)Digits.IndexOf(Table[run.from + k * Chars + c]);
                int kind = (int)(v >> 35 & 7), side = (int)(v >> 38 & 3);
                var p = new SignPlate
                {
                    Id = IdOf(i, j, k), Position = new Utm33(i * (double)Tile + (v & 0xFFF) * 0.5, j * (double)Tile + (v >> 12 & 0xFFF) * 0.5),
                    Height = (v >> 24 & 0x7FF) - 400, Side = side == 1 ? RoadSide.Left : side == 2 ? RoadSide.Right : RoadSide.Unknown, Facing = SignFacing.Both,
                };
                p.Code = p.Number = kind == 2 ? "570.1V" : kind == 3 ? Valve : kind == 4 ? Kiosk : "600";   // (SignCatalog.ForWall turns the exit's figure to its wall)
                if (kind < 2) p.Text = "@605@@606@"; if (kind == 1) p.Label = Kiosk;
                made.Add(p);
            }
            return made;
        }
    }
}
