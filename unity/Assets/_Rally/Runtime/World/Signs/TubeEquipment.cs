using System;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>A straight piece of a road tube as its equipment is laid out on it (RoadGraph.TubesIn): ends (E, N), graded heights and metres along the tube to the nearest mouth at each.</summary>
    public struct TubeStretch
    {
        public double2 A, B; public float Ya, Yb, Da, Db;
        /// <summary>+1 one-way from A to B, −1 against it, 0 both ways.</summary>
        public int Oneway;
        /// <summary>A public road for all traffic whose tunnel has no registered station (TubeTags.StationTag).</summary>
        public bool NoStation;
    }

    /// <summary>
    /// The signs a tunnel must have where the road register has none, as plates that <see cref="SignPlacement"/> hangs on the wall like registered ones (negative ids). Only what the rules fix by length:
    /// <list type="bullet">
    /// <item>An emergency station (600: phone and extinguisher, read from both sides) every <see cref="StationEvery"/> m, on alternate sides, in tubes of 500 m and more without any registered one
    /// (56 of 743, TubeStationTable: neither a sign nor a station). The spacing is N500's, hearing draft of 2021, §5.3.2.3; the edition in force was not at hand.</item>
    /// <item>The speed limit again on the driver's right: 70 km/h and less every 500 m, 90 and 100 every 5 km (N300, hearing draft of 2008, 362 "Gjentagelse"), unless a registered 362 hangs within half of that.</item>
    /// </list>
    /// Never made up: exits (a wrong exit sign is worse than none) and hydrants (the registered ones: Geo.TubeObjects), no overtaking (the game's centre lines never forbid it), bays,
    /// kilometres. Placed by the distance to the nearest mouth, so a tile needs to know nothing of the others.
    /// </summary>
    public static class TubeEquipment
    {
        public const float StationEvery = 125f, LimitEvery = 500f, HighLimitEvery = 5000f;
        /// <summary>In the middle of a tube the rows from its two mouths meet: none within this (m) of another.</summary>
        public const double StationClear = 60;

        /// <param name="kmhAt">The game's limit at a point for a driver heading there (the player's display); 0 unknown.</param>
        public static List<SignPlate> Plates(IReadOnlyList<TubeStretch> tubes, IReadOnlyList<SignPlate> registered, Func<double2, double2, int> kmhAt)
        {
            var made = new List<SignPlate>(); var stations = new List<double2>(); var limits = new List<double2>();
            foreach (var p in registered) if (p?.Number != null && p.Number.StartsWith("362", StringComparison.Ordinal)) limits.Add(new double2(p.Position.E, p.Position.N));
            foreach (var t in tubes)
            {
                double2 ab = t.B - t.A; double len = math.length(ab); if (len < 1e-3 || t.Da == t.Db) continue;
                var along = ab / len; if (t.Db < t.Da) along = -along;   // inwards, away from the nearest mouth
                if (t.NoStation)
                    foreach (var (at, y, k) in Every(t, StationEvery))
                    {
                        if (stations.Exists(s => math.distance(s, at) < StationClear)) continue;
                        stations.Add(at); made.Add(Plate(at, y, Right(along) * ((k & 1) == 0 ? 1 : -1), "600", "@605@@606@", SignFacing.Both));
                    }
                for (int way = 1; way >= -1; way -= 2)
                {
                    var drive = ab / len * way; if (t.Oneway == -way) continue;
                    foreach (var (at, y, k) in Every(t, LimitEvery))
                    {
                        int here = kmhAt(at, drive); double every = here >= 90 ? HighLimitEvery : LimitEvery;
                        if (here <= 0 || here > 70 && here < 90 || here >= 90 && k % (int)(HighLimitEvery / LimitEvery) != 0) continue;
                        if (kmhAt(at + drive * 20, drive) == here && !limits.Exists(s => math.distance(s, at) < every / 2)) made.Add(Plate(at, y, Right(drive), "362." + here, null, SignFacing.Unknown));
                    }
                }
            }
            return made;
        }

        static double2 Right(double2 along) => new double2(along.y, -along.x);

        /// <summary>Where the distance to the mouth passes a multiple of <paramref name="every"/> on a stretch, but the mouth itself.</summary>
        static IEnumerable<(double2 at, float y, int k)> Every(TubeStretch t, float every)
        {
            float lo = math.min(t.Da, t.Db), hi = math.max(t.Da, t.Db);
            for (int k = math.max(1, (int)math.floor(lo / every) + 1); k * every <= hi; k++) { float u = (k * every - t.Da) / (t.Db - t.Da); yield return (math.lerp(t.A, t.B, u), math.lerp(t.Ya, t.Yb, u), k); }
        }

        /// <summary>Its point a metre to its side of the centre line: SignPlacement takes the side from there and looks for the wall itself. The height puts it in the tube, not on a street over it.</summary>
        static SignPlate Plate(double2 at, float y, double2 side, string code, string text, SignFacing facing)
        {
            var p = at + side;
            return new SignPlate { Id = -(long)(math.abs(p.x * 31 + p.y * 7) % 1e9) - 5_000_000_000L, Number = code, Code = code, Text = text, Facing = facing, Side = RoadSide.Unknown, Position = new Utm33(p.x, p.y), Height = y };
        }
    }
}
