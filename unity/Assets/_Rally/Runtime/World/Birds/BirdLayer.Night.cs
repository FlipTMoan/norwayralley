using System;
using System.Collections.Generic;
using Rally.Core;
using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>The night singers round the ear (NightSong): one place in each 128 m cell for each kind, drawn from the night's seed; the map is asked only where the dice would allow one.</summary>
    public sealed partial class BirdLayer
    {
        /// <summary>A hidden bird that sings this night.</summary>
        public struct NightSinger
        {
            public NightVoice Kind;
            public Utm33 At;
            public float Y, SeaM;
            public ulong Seed;
        }

        struct NightSpot { public NightSinger S; public float Dice, Away; public bool Asked, Sings; }

        readonly List<NightSpot> hiding = new List<NightSpot>();
        long hideX = long.MinValue, hideY;
        ulong hideNight;

        /// <summary>The night singers within hearing of a place on the night of <paramref name="local"/> (from noon to noon), the nearest first; asks the map for <paramref name="look"/> new places at most.</summary>
        public void NightSingers(Utm33 ear, DateTime local, List<NightSinger> into, int look = 6)
        {
            into.Clear();
            ulong tonight = BirdRules.Day(local.AddHours(-12));
            long ex = CellOf(ear.E, NightSong.Cell), ey = CellOf(ear.N, NightSong.Cell);
            if (ex != hideX || ey != hideY || tonight != hideNight) { hideX = ex; hideY = ey; hideNight = tonight; Spots(ear, local); }
            for (int i = 0; i < hiding.Count; i++)
            {
                var s = hiding[i];
                if (!s.Asked)
                {
                    if (look <= 0) continue;
                    float sea = SeaDistance(s.S.At);
                    if (!NightSiteAt(world, s.S.At, sea, out var site)) continue;   // the map there is not in (a phone never has the far ones): the next is asked
                    look--;
                    s.Asked = true; s.S.Y = site.GroundM + 1f; s.S.SeaM = sea;
                    s.Sings = s.Dice < NightSong.Most(s.S.Kind) * NightSong.Region(s.S.Kind, site.Lat, site.Lon) * NightSong.Habitat(s.S.Kind, site);
                    hiding[i] = s;
                }
                if (s.Sings) into.Add(s.S);
            }
        }

        /// <summary>The cells' places round the ear whose dice would do on the best ground, of the kinds that live in this part of the country and sing at this time of year.</summary>
        void Spots(Utm33 ear, DateTime local)
        {
            hiding.Clear();
            var ll = Proj.ToLatLon(ear);
            for (int k = 0; k < NightSong.Count; k++)
            {
                var kind = (NightVoice)k;
                float most = NightSong.Most(kind), range = NightSong.Range(kind);
                if (NightSong.Region(kind, ll.Lat, ll.Lon) <= 0f || NightSong.Season(kind, ll.Lat, 0f, local) <= 0f) continue;
                int n = (int)math.ceil(range / NightSong.Cell);
                for (int j = -n; j <= n; j++)
                    for (int i = -n; i <= n; i++)
                    {
                        long cx = hideX + i, cy = hideY + j;
                        ulong seed = BirdRules.Hash(BirdRules.CellSeed(cx, cy, hideNight), (ulong)k + 301);
                        float dice = BirdRules.Unit(BirdRules.Hash(seed, 1)) / math.max(Density, 1f);
                        if (dice >= most) continue;
                        var p = new Utm33((cx + (double)BirdRules.Unit(BirdRules.Hash(seed, 2))) * NightSong.Cell, (cy + (double)BirdRules.Unit(BirdRules.Hash(seed, 3))) * NightSong.Cell);
                        float away = (float)math.distance(new double2(p.E, p.N), new double2(ear.E, ear.N));
                        if (away < range + NightSong.Cell) hiding.Add(new NightSpot { S = new NightSinger { Kind = kind, At = p, Seed = seed }, Dice = dice, Away = away });
                    }
            }
            hiding.Sort((a, b) => a.Away.CompareTo(b.Away));
        }

        /// <summary>A place for NightSong's rules; false while the map there is not in.</summary>
        public static bool NightSiteAt(IBirdWorld world, Utm33 p, float seaM, out NightSite s)
        {
            s = default;
            float g = world.Ready(p) ? world.Natural(p) : float.NaN;
            if (float.IsNaN(g)) return false;
            long cx = CellOf(p.E, BirdRules.Cell), cy = CellOf(p.N, BirdRules.Cell);
            int houses = 0;
            for (int j = -1; j <= 1; j++) for (int i = -1; i <= 1; i++) if (world.HouseCell(cx + i, cy + j, out int n, out _)) houses += n;
            int water = 0, bog = 0, shrub = 0, grass = 0;
            for (int i = 0; i < 16; i++)
            {
                float a = i * (math.PI / 8f), r = (i & 1) == 0 ? 45f : 110f;
                var q = p + new double2(r * math.sin(a), r * math.cos(a));
                if (!world.Ready(q)) return false;
                if (world.Wet(q)) { water++; continue; }
                int c = world.Cls(q);
                if (c == LandcoverSplat.Wetland) bog++;
                else if (c == LandcoverSplat.Scrub) shrub++;
                else if (c == LandcoverSplat.Field || c == LandcoverSplat.Pasture || (c == LandcoverSplat.Open && world.Forest(q, out _) < 0.1f)) grass++;
            }
            var ll = Proj.ToLatLon(p);
            s = new NightSite
            {
                Lat = ll.Lat, Lon = ll.Lon, GroundM = g, TreeLineM = world.TreeLine(p), SeaM = seaM, Crown = world.Forest(p, out _), Stand = world.Stand(p), Houses = houses,
                Cls = world.Wet(p) ? LandcoverSplat.Water : world.Cls(p), Water = water / 16f, Bog = bog / 16f, Shrub = shrub / 16f, Grass = grass / 16f,
            };
            return true;
        }
    }
}
