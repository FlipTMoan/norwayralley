using System.Collections.Generic;
using Unity.Mathematics;

namespace Rally.Roads
{
    /// <summary>
    /// Snow poles that a car drives over (owner 2026-12-26: "they should bend down and pop back up when car has passed"): flexible plastic, pushed flat in the car's direction
    /// while it is over them, then swinging back upright. Never solid. Pure: the layer hands the bends to the shader (Rally/Roadside, _PoleBend).
    /// </summary>
    public sealed class PoleBend
    {
        /// <summary>Bent at the same time at most (the shader's array); flat under a car (rad); how fast it goes down (rad/s), how it swings back (1/s) and how soon the swing dies.</summary>
        public const int Max = 8;
        public const float Flat = 1.45f, Down = 30f, Swing = 14f, Damp = 0.22f;

        public struct Pole { public double2 Foot; public float Angle, Speed, Dir; public bool Under; }
        public readonly List<Pole> Poles = new List<Pole>(Max);

        /// <summary>A car's body over the ground: middle (EPSG:25833), heading (rad clockwise from grid north), half length and width, its way (+1 forwards, -1 back).</summary>
        public struct Body { public double2 At; public float Yaw, HalfLength, HalfWidth, Way; }

        public static bool Covers(in Body b, double2 foot)
        {
            var d = (float2)(foot - b.At); var f = new float2(math.sin(b.Yaw), math.cos(b.Yaw));
            return math.abs(math.dot(d, f)) <= b.HalfLength && math.abs(d.x * f.y - d.y * f.x) <= b.HalfWidth;
        }

        /// <summary>Once a frame for each pole within reach of a car (before <see cref="Step"/>).</summary>
        public void Touch(in Body b, double2 foot)
        {
            if (!Covers(b, foot)) return;
            int i = Poles.FindIndex(p => math.distancesq(p.Foot, foot) < 0.01);
            float dir = b.Way >= 0f ? b.Yaw : b.Yaw + math.PI;
            if (i < 0) { if (Poles.Count >= Max) Poles.RemoveAt(0); Poles.Add(new Pole { Foot = foot, Dir = dir, Under = true }); return; }
            var q = Poles[i]; q.Under = true;
            if (q.Angle < 0.2f) q.Dir = dir;   // hit again while it swings: down the new way
            Poles[i] = q;
        }

        public void Step(float dt)
        {
            dt = math.min(dt, 0.25f);
            for (int i = Poles.Count - 1; i >= 0; i--)
            {
                var p = Poles[i];
                if (p.Under) { p.Angle = math.min(Flat, p.Angle + Down * dt); p.Speed = 0f; }
                else
                    for (float left = dt; left > 0f; left -= 0.01f)   // small steps: the same swing at 12 and at 60 frames a second
                    {
                        float h = math.min(left, 0.01f);
                        p.Speed += (-Swing * Swing * p.Angle - 2f * Damp * Swing * p.Speed) * h;
                        p.Angle += p.Speed * h;
                    }
                p.Under = false;
                if (math.abs(p.Angle) < 0.01f && math.abs(p.Speed) < 0.1f) { Poles.RemoveAt(i); continue; }
                Poles[i] = p;
            }
        }
    }
}
