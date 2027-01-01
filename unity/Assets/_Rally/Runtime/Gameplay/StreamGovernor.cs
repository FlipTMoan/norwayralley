using System;
using System.Collections.Generic;
using Rally.Core;
using Rally.Vehicle;
using Unity.Mathematics;

namespace Rally.Gameplay
{
    /// <summary>
    /// A soft top speed while the road ahead is still loading, instead of stopping the car (owner 2026-12-19: "the game does not
    /// allow continuation on a road… after a few seconds I can continue"; that was the LOADING AHEAD hold, which froze the car).
    /// Four times a second the game gives the ready road ahead of the car (metres to the first coarse tile along the line whose
    /// ground or shown roads are missing) and the ready ground ahead (ground only). From the ready road's far end over the
    /// car's odometer the governor measures how fast the stream grows the road ahead (<see cref="Rate"/>, m/s, this device; at least
    /// the stream rate the game's own model expects from the measured fetch and build times, StartBuffer, since readiness comes a
    /// 2 km tile at a time and a window can see no step at all) and caps the car at
    /// <list type="bullet">
    /// <item>the growth rate plus the surplus spread over <see cref="Tau"/> s (<see cref="Sustain"/>): the car settles at what the
    /// stream keeps up with, long before it reaches the end;</item>
    /// <item>at most what still stops the car within the ready road at <see cref="CarSim.GovernorDecel"/> (<see cref="StopCap"/>);</item>
    /// <item>never under a crawl (<see cref="Crawl"/>) while there is ground to drive on: the car rolls on over the terrain where the
    /// road is not drawn yet; only with no ground ahead at all may the cap reach 0. Nor in a tunnel or on a bridge: the ground there is the hill above or the water below, and the car rolled into a tube not
    /// drawn yet (Bjørvikatunnelen, 1 Jan 2027). It stops before the gap, for <see cref="MostStood"/> s at most.</item>
    /// </list>
    /// No cap while all of the line is ready. The HUD names a passing car fault (<see cref="Fault"/>); it does no damage.
    /// </summary>
    public sealed class StreamGovernor
    {
        /// <summary>Metres of ready road kept in hand before its end.</summary>
        public const float Margin = 60f;
        /// <summary>Seconds over which ready road beyond the growth rate may be used up (the look-ahead of the cap).</summary>
        public const float Tau = 15f;
        /// <summary>The lowest cap while there is ground ahead (m/s, 35 km/h): rolling on, never a stop.</summary>
        public const float Crawl = 35f / 3.6f;
        /// <summary>Seconds of the ready road's growth averaged for <see cref="Rate"/> (readiness steps a 2 km tile at a time).</summary>
        public const float Window = 45f;
        /// <summary>The cap counts as limiting while the car is within this of it (m/s) and the cap is under the car's top speed.</summary>
        public const float AtCap = 1.5f;

        readonly Queue<(double t, double end)> ends = new Queue<(double, double)>();
        double odometer, last, stood;
        /// <summary>So long (s) a car stands before a gap in a tunnel or on a bridge; then it may crawl after all (a square that never comes, without a network).</summary>
        public const double MostStood = 30;

        /// <summary>Growth of the ready road's far end (m/s, along the car's path) over the last <see cref="Window"/> s, at least the expected stream rate.</summary>
        public float Rate { get; private set; }
        /// <summary>The cap now (m/s), +∞ for none.</summary>
        public float Cap { get; private set; } = float.PositiveInfinity;
        /// <summary>The ready road ahead last given (m, +∞: all of the line).</summary>
        public float RoadAhead { get; private set; } = float.PositiveInfinity;

        /// <summary>Where the car would stop from <paramref name="v"/> at the governor's ease (m).</summary>
        public static float StopDistance(float v) => v * v / (2f * CarSim.GovernorDecel);

        /// <summary>The highest speed that still stops within <paramref name="ahead"/> m less <see cref="Margin"/> (m/s).</summary>
        public static float StopCap(float ahead) => float.IsPositiveInfinity(ahead) ? float.PositiveInfinity : math.sqrt(2f * CarSim.GovernorDecel * math.max(0f, ahead - Margin));

        /// <summary>The growth rate plus the surplus ready road over <see cref="Tau"/> (m/s): the cruise the stream keeps up with.</summary>
        public static float Sustain(float ahead, float rate) => math.max(0f, rate) + math.max(0f, ahead - Margin) / Tau;

        /// <summary>
        /// The ready road ahead a car at <paramref name="v"/> needs for no cap at a growth rate of 0 (m): the look-ahead the stream
        /// should have built at that speed. Grows with the speed.
        /// </summary>
        public static float Horizon(float v) => Margin + math.max(0f, v) * Tau;

        /// <summary>
        /// Where the car is in <see cref="Tau"/> s at <paramref name="speed"/> (m/s) straight on along <paramref name="yaw"/>, at most
        /// <see cref="MaxAhead"/> m: the stream draws the tiles off the route nearest this point first (GameController.Urgency).
        /// </summary>
        public static Utm33 AheadPoint(Utm33 at, float yaw, float speed)
        {
            double lead = math.min(MaxAhead, math.max(0f, speed) * Tau);
            return new Utm33(at.E + math.sin(yaw) * lead, at.N + math.cos(yaw) * lead);
        }
        /// <summary>The farthest <see cref="AheadPoint"/> goes (m): about a coarse tile.</summary>
        public const float MaxAhead = 2000f;

        /// <summary>
        /// Whose turn it is among the squares waiting to be built (the least first): the car's own; those on its way (<paramref name="onWay"/>: metres along it, NaN when it does not go there), nearest first;
        /// its neighbours by distance; the route's (<paramref name="onRoute"/>, NaN without); the rest by their distance from where the car will be. Before 1 Jan 2027 all neighbours came by distance alone, and
        /// a square beside the road before the one the road goes into.
        /// </summary>
        public static double Turn(bool own, double onWay, bool neighbour, double distance, double onRoute, double fromAhead)
            => own ? 0 : onWay <= MaxAhead ? 1 + onWay * 1e-3 : neighbour ? 10 + distance : !double.IsNaN(onRoute) ? 1e5 + onRoute : 1e6 + fromAhead;

        /// <summary>The cap for ready road and ground ahead (m) and the growth rate (m/s); +∞ when all of the line is ready.</summary>
        /// <param name="closed">the road goes on in a tunnel or on a bridge where it is not drawn yet: no crawl</param>
        public static float CapFor(float roadAhead, float groundAhead, float rate, bool closed = false)
        {
            if (float.IsPositiveInfinity(roadAhead)) return float.PositiveInfinity;
            float cap = math.min(StopCap(roadAhead), Sustain(roadAhead, rate));
            float floor = closed ? 0f : math.min(Crawl, StopCap(groundAhead));   // no ground ahead at all: the ground's own stop distance
            return math.max(cap, floor);
        }

        /// <summary>Back to no cap (a new stage, a teleport): the growth history is dropped.</summary>
        public void Reset()
        {
            ends.Clear(); odometer = 0; Rate = 0f; Cap = float.PositiveInfinity; RoadAhead = float.PositiveInfinity; stood = 0;
        }

        /// <summary>
        /// Every check: the car moved <paramref name="moved"/> m since the last one; the ready road and ground ahead (m, +∞ for all of
        /// the line), and the stream rate the game expects (m/s, StartBuffer's estimate; 0: none). Updates <see cref="Rate"/> and <see cref="Cap"/>.
        /// </summary>
        public float Update(double now, float moved, float roadAhead, float groundAhead, float expected = 0f, bool closed = false)
        {
            if (closed && moved < 0.05f) stood += math.min(now - last, 1.0); else if (!closed || stood < MostStood) stood = 0;
            last = now;
            odometer += math.max(0f, moved);
            RoadAhead = roadAhead;
            if (float.IsPositiveInfinity(roadAhead)) { ends.Clear(); Rate = 0f; return Cap = float.PositiveInfinity; }
            ends.Enqueue((now, odometer + roadAhead));
            while (ends.Count > 1 && now - ends.Peek().t > Window) ends.Dequeue();
            var first = ends.Peek();
            // Over at least a quarter of the window, else unknown (0: the surplus term alone).
            float measured = now - first.t >= Window * 0.25f ? (float)math.max(0.0, (odometer + roadAhead - first.end) / (now - first.t)) : 0f;
            Rate = math.max(measured, float.IsNaN(expected) ? 0f : math.clamp(expected, 0f, 1000f));
            return Cap = CapFor(roadAhead, groundAhead, Rate, closed && stood < MostStood);
        }

        /// <summary>The cap limits the car: under its top speed, and the car is at it (or was eased down to it).</summary>
        public static bool Limiting(float cap, float speed, float topSpeed) => cap < topSpeed && speed >= cap - AtCap;

        /// <summary>Passing faults the HUD names while the cap limits the car (nothing is damaged; it clears with the cap).</summary>
        public static readonly string[] Faults = { "ENGINE HOT", "OIL PRESSURE LOW", "MISFIRE", "TURBO LIMP MODE", "FUEL FILTER CLOGGED" };

        /// <summary>
        /// The fault of a cap episode: seeded by the stage (<paramref name="seed"/>, the same for everyone on it) and the episode's
        /// number, never the one of the previous episode.
        /// </summary>
        public static int Fault(int seed, int episode)
        {
            int Pick(int e) { uint h = (uint)(seed * 73856093) ^ (uint)(e * 19349663) ^ 0x9E3779B9u; h ^= h >> 15; h *= 0x2C1B3C6Du; h ^= h >> 12; return (int)(h % (uint)Faults.Length); }
            int f = Pick(0);
            for (int e = 1; e <= episode; e++) { int g = Pick(e); f = g == f ? (g + 1) % Faults.Length : g; }
            return f;
        }

        /// <summary>The HUD's slow reason for a fault and a cap (m/s): "ENGINE HOT - EASING OFF - MAX 70 KM/H".</summary>
        public static string Reason(int fault, float cap)
            => FormattableString.Invariant($"{Faults[math.clamp(fault, 0, Faults.Length - 1)]} - EASING OFF - MAX {math.max(0f, cap) * 3.6f:0} KM/H");
    }
}
