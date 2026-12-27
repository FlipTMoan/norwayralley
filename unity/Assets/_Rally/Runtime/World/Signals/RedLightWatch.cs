using System.Collections.Generic;
using Unity.Mathematics;
using Rally.Core;

namespace Rally.World
{
    /// <summary>
    /// The red-light rule: the car runs a red when, between two frames, it crosses a stop line of a plant (in the line's
    /// direction, within its half width) at <see cref="MinSpeed"/> m/s or more while the line's group must stop
    /// (<see cref="SignalCycle.MustStop"/>: red after its grace, red+amber, a dark plant's red flash). One violation per
    /// plant per <see cref="Cooldown"/> s (a main head and its repeater are two lines of one approach). Pure (tests).
    /// </summary>
    public sealed class RedLightWatch
    {
        public const float MinSpeed = 1f, Cooldown = 8f;
        /// <summary>A step longer than this is a placement (reset, teleport), not driving: nothing is crossed.</summary>
        public const double MaxStep = 30;

        readonly Dictionary<long, double> last = new Dictionary<long, double>(LongKeys.Comparer);

        /// <summary>The plant whose red the car ran moving <paramref name="from"/> → <paramref name="to"/> (E, N) at time <paramref name="t"/>; null when none.</summary>
        public TrafficPlant Check(List<TrafficPlant> plants, double2 from, double2 to, float speed, double t)
        {
            if (speed < MinSpeed || math.distance(from, to) > MaxStep || math.all(from == to)) return null;
            foreach (var plant in plants)
            {
                if (plant.Warning) continue;
                if (last.TryGetValue(plant.Id, out var when) && t - when < Cooldown && t >= when) continue;
                foreach (var line in plant.Lines)
                {
                    if (!Crosses(line, from, to)) continue;
                    if (!SignalCycle.MustStop(plant, line.Group, t)) continue;
                    last[plant.Id] = t;
                    return plant;
                }
            }
            return null;
        }

        /// <summary>The step <paramref name="from"/> → <paramref name="to"/> crosses the line forwards (along its direction) within its half width.</summary>
        public static bool Crosses(in StopLine line, double2 from, double2 to)
        {
            double s0 = math.dot(from - line.Point, line.Dir), s1 = math.dot(to - line.Point, line.Dir);
            if (!(s0 < 0 && s1 >= 0)) return false;
            var at = from + (to - from) * (-s0 / (s1 - s0));
            return math.abs(math.dot(at - line.Point, new double2(-line.Dir.y, line.Dir.x))) <= line.Half;
        }

        public void Reset() => last.Clear();
    }
}
