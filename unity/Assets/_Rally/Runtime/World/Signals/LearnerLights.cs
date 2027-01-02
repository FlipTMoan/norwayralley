using System;
using System.Collections.Generic;
using Unity.Mathematics;
using Rally.Core;

namespace Rally.World
{
    /// <summary>
    /// LEARNER stops at ordinary red lights (owner 2 Jan 2027), also while somebody steers; until then it only did at roadworks, closed level crossings and the border, and drove on here at 118 km/h. Red and red+amber stop the car, amber where it
    /// still can (<see cref="AmberBrake"/>). Its line is the one the road ahead crosses, so bends and turns come with it. Who stands and presses the gas again drives on. Pure (tests); the game asks it every frame (GameController.Learner.cs).
    /// </summary>
    public sealed class LearnerLights
    {
        /// <summary>The share of the tyres' grip it brakes with for a red light; for amber it stops when that takes no more than so much (m/s²): at 50 km/h from 19 m on.</summary>
        public const float Grip = 0.8f, AmberBrake = 6f;
        /// <summary>A junction passed is done with until the car is this far from its middle (m), or so long (s): a second light behind the first would stop it in the middle of the junction.</summary>
        const float Away = 60f, DoneS = 30f;
        const float Stands = 1f;   // m/s

        readonly Dictionary<long, float> done = new Dictionary<long, float>(LongKeys.Comparer);
        readonly List<long> over = new List<long>();
        double2 last = double.NaN; bool gas; long at;

        /// <summary>The car stands at a red light.</summary>
        public bool Waiting { get; private set; }

        public void Reset() { done.Clear(); last = double.NaN; Waiting = false; }

        /// <summary>
        /// One frame: the most speed (m/s) now, infinite with no red light ahead. <paramref name="path"/>: the car and the middle of its road ahead (E, N); <paramref name="most"/>: the hardest it may brake, <paramref name="pull"/>: how hard it must (m/s²); <paramref name="press"/>:
        /// the driver's own foot on the gas (not HOLD's); <paramref name="t"/>: the signals' clock; <paramref name="mine"/>: the line lies on the car's own level (not over its tunnel, not under its bridge).
        /// </summary>
        public float Cap(List<TrafficPlant> plants, List<double2> path, float v, float most, bool press, double t, float dt, Func<StopLine, bool> mine, out float pull)
        {
            pull = 0f; float cap = float.PositiveInfinity; var car = path[0]; bool again = press && !gas; gas = press; long stop = 0;
            over.Clear(); over.AddRange(done.Keys); foreach (long id in over) if ((done[id] += dt) > DoneS) done.Remove(id);
            bool drove = math.distance(last, car) < RedLightWatch.MaxStep;   // (false at first, and after a placement)
            foreach (var plant in plants)
            {
                if (plant.Kind != PlantKind.Cycle) continue;
                if (drove) foreach (var line in plant.Lines) if (RedLightWatch.Crosses(line, last, car) && mine(line)) done[plant.Id] = 0f;
                if (done.ContainsKey(plant.Id)) { if (math.distance(plant.Centre, car) > Away) done.Remove(plant.Id); else continue; }
                foreach (var line in plant.Lines)
                {
                    bool amber = SignalCycle.Vehicle(plant, line.Group, t) == SignalState.Amber;
                    if (!amber && !SignalCycle.MustStop(plant, line.Group, t, 0)) continue;
                    float ahead = Ahead(line, path); if (float.IsPositiveInfinity(ahead) || !mine(line)) continue;
                    float c = Stop(ahead, v, amber ? math.min(most, AmberBrake) : most, out float p);
                    if (c < cap) { cap = c; pull = p; stop = plant.Id; }
                }
            }
            last = car;
            if (Waiting && again && at == stop && stop != 0) { done[stop] = 0f; cap = float.PositiveInfinity; pull = 0f; stop = 0; }
            at = stop; Waiting = stop != 0 && v < Stands;
            return cap;
        }

        /// <summary>How far along the path (m) it crosses the line the line's way; infinite: not at all.</summary>
        static float Ahead(in StopLine line, List<double2> path)
        {
            double s = 0;
            for (int i = 1; i < path.Count; i++)
            {
                double2 a = path[i - 1], b = path[i]; double len = math.distance(a, b);
                if (len > 0.01 && math.dot(b - a, line.Dir) > 0.5 * len && RedLightWatch.Crosses(line, a, b)) return (float)(s + math.dot(line.Point - a, line.Dir) / math.dot(b - a, line.Dir) * len);
                s += len;
            }
            return float.PositiveInfinity;
        }

        /// <summary>
        /// What a car <paramref name="v"/> m/s fast may do with its middle <paramref name="ahead"/> m before a stop line: easily down to a stop before it, and in <paramref name="pull"/> how hard it must brake for that (m/s²). ∞ when even
        /// <paramref name="most"/> does not stop it: it drives on, and past the line. LEARNER came at 122 to 150 km/h, needed 5 to 6 m/s² and was asked whether 5 would do: it slowed for the limit and ran the red light (Fetsund, 31 Dec 2026).
        /// </summary>
        public static float Stop(float ahead, float v, float most, out float pull)
        {
            ahead -= 2.5f;   // the car's nose before the stop line
            pull = v * v / (2f * math.max(0.5f, ahead));
            if (ahead <= -1.5f || v * v > 2f * most * math.max(0f, ahead) + 1f) { pull = 0f; return float.PositiveInfinity; }
            pull = math.min(pull * 1.1f, most);
            return math.sqrt(math.max(0f, ahead - 0.5f) * 4.4f);
        }
    }
}
