using System;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>The night's owls round the ear (OwlSong): one square kilometre after the other is looked at, once a night.</summary>
    public sealed partial class BirdLayer
    {
        /// <summary>An owl that sings this night, and now and then a second one that answers it from another side.</summary>
        public struct NightOwl
        {
            public Owl Kind;
            public Utm33 At, Answer;
            public float Y;
            public ulong Seed;
            public bool Answers;
        }

        readonly Dictionary<long, NightOwl[]> owls = new Dictionary<long, NightOwl[]>();
        static readonly NightOwl[] NoOwl = new NightOwl[0];
        ulong night;

        /// <summary>The owls round a place on the night of <paramref name="local"/> (from noon to noon), nearest squares first; looks at <paramref name="look"/> new squares at most.</summary>
        public void Owls(Utm33 ear, DateTime local, List<NightOwl> into, int look = 2)
        {
            into.Clear();
            ulong tonight = BirdRules.Day(local.AddHours(-12));
            if (tonight != night || owls.Count > 200) { owls.Clear(); night = tonight; }
            long ex = CellOf(ear.E, OwlSong.Cell), ey = CellOf(ear.N, OwlSong.Cell);
            for (int ring = 0; ring <= 2; ring++)
                for (int j = -ring; j <= ring; j++)
                    for (int i = -ring; i <= ring; i++)
                    {
                        if (math.max(math.abs(i), math.abs(j)) != ring) continue;
                        long cx = ex + i, cy = ey + j, key = Key(cx, cy);
                        if (!owls.TryGetValue(key, out var here))
                        {
                            if (look <= 0) continue;
                            look--;
                            here = OwlsOf(cx, cy);
                            if (here == null) continue;   // the map there is not in yet
                            owls[key] = here;
                        }
                        into.AddRange(here);
                    }
        }

        NightOwl[] OwlsOf(long cx, long cy)
        {
            List<NightOwl> found = null;
            for (int k = 0; k < OwlSong.Count; k++)
            {
                ulong seed = BirdRules.Hash(BirdRules.CellSeed(cx, cy, night), (ulong)k + 101);
                float Dice(ulong n) => BirdRules.Unit(BirdRules.Hash(seed, n));
                float dice = Dice(1) / math.max(Density, 1f);
                if (dice >= OwlSong.MostChance) continue;   // silent whatever the place is: the map need not be asked
                var p = new Utm33((cx + (double)Dice(2)) * OwlSong.Cell, (cy + (double)Dice(3)) * OwlSong.Cell);
                if (!OwlSiteAt(p, out var site)) return null;
                if (dice >= OwlSong.Chance((Owl)k, site)) continue;
                float a = 2f * math.PI * Dice(5), away = OwlSong.Range((Owl)k) * (0.3f + 0.2f * Dice(6));
                (found ??= new List<NightOwl>()).Add(new NightOwl { Kind = (Owl)k, At = p, Y = site.GroundM + 8f, Seed = seed, Answers = Dice(4) < 0.3f, Answer = p + new double2(math.sin(a), math.cos(a)) * away });
            }
            return found?.ToArray() ?? NoOwl;
        }

        /// <summary>
        /// A place for the owls' rules; false while the map there is not in. A phone has the map of the nearest half kilometre only: farther places are judged by
        /// Artsdatabanken's 1 km bioclimate grid, as conifer forest in the southern to the northern boreal zone and as nothing elsewhere.
        /// </summary>
        bool OwlSiteAt(Utm33 p, out OwlSite s)
        {
            var ll = Proj.ToLatLon(p);
            s = new OwlSite { Lat = ll.Lat, Lon = ll.Lon };
            float g = world.Natural(p);
            if (float.IsNaN(g) || !world.Ready(p))
            {
                if (!Near) return false;
                Bioclimate.At(p, out var zone, out _);
                if (zone < BioZone.SB || zone > BioZone.NB) return true;
                s.SeaM = SeaDistance(p); s.GroundM = 250f; s.TreeLineM = 700f; s.Forest = 0.5f; s.Conifer = true;
                return true;
            }
            if (world.Wet(p)) return true;
            s.GroundM = g; s.TreeLineM = world.TreeLine(p); s.SeaM = SeaDistance(p);
            s.Forest = world.Forest(p, out s.Fields);
            s.Conifer = world.Stand(p) != LandcoverSplat.SpeciesDeciduous;
            float lo = g, hi = g;
            for (int i = 0; i < 8; i++)
            {
                var d = new double2(math.sin(i * math.PI / 4.0), math.cos(i * math.PI / 4.0));
                float y = world.Natural(p + d * (i % 2 == 0 ? 60.0 : 120.0));
                if (!float.IsNaN(y)) { lo = math.min(lo, y); hi = math.max(hi, y); }
                world.Forest(p + d * 250.0, out bool field);
                s.Fields |= field;
            }
            s.Steep = hi - lo;
            long cx = CellOf(p.E, BirdRules.Cell), cy = CellOf(p.N, BirdRules.Cell);
            for (int j = -1; j <= 1; j++) for (int i = -1; i <= 1; i++) if (world.HouseCell(cx + i, cy + j, out int n, out _)) s.Houses += n;
            return true;
        }
    }
}
