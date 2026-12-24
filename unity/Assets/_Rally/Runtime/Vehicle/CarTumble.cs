using System;
using Rally.Core;
using Unity.Mathematics;

namespace Rally.Vehicle
{
    /// <summary>
    /// A hard crash into another car throws the car up and over (owner 2026-12-24: "Even in learner mode when car crashes w other cars it might fly into the air and roll over if crashing at
    /// high speed"). <see cref="CarSim"/> knows a car on its wheels or in level flight; from <see cref="TryStart"/> until the car is back on its wheels this rigid box takes over: gravity,
    /// a spin about its centre of mass, and hits and rubbing where its corners, wheels and roof meet the ground. A car that ends on its wheels drives on with the speed it has; one that lies
    /// on its side or roof is set back on its wheels after a moment (<see cref="LieS"/>). Pure, so EditMode tests drive it (CarTumbleTests).
    /// </summary>
    public static class CarTumble
    {
        /// <summary>From this closing speed (m/s) and this change of the car's own speed (m/s) on: 60 km/h, and 25 km/h.</summary>
        public const float FromClosing = 60f / 3.6f, FromDv = 7f;
        /// <summary>How long a car lies still before it is set up (s), how long that takes (s), and the longest it may tumble at all (s).</summary>
        public const float LieS = 0.9f, RightS = 0.9f, LongestS = 9f;
        /// <summary>Upward speed per m/s of the crash beyond <see cref="FromDv"/>, and the most (m/s): 6.5 m/s is 2.1 m up.</summary>
        const float Lift = 0.32f, MostLift = 6.5f, MostSpin = 6f;
        const float H = 1f / 120f, ComY = 0.55f;

        /// <summary>
        /// After the crash's push is in the car's speed: does it leave the ground? <paramref name="normal"/> points from the other car to this one (world x, z), <paramref name="dv"/>: the speed
        /// change (m/s), <paramref name="headroom"/>: how high its body may rise (m; a tunnel's roof).
        /// </summary>
        public static bool TryStart(ref CarState s, in CarSpec spec, float2 normal, float dv, float closing, float headroom)
        {
            if (s.Tumbling || closing < FromClosing || dv < FromDv) return false;
            var rot = s.VisualRotation;
            float luck = 0.25f + 0.75f * s.Random.NextFloat();   // no two crashes alike: one hops, the next goes over
            float up = luck * math.min(math.min(Lift * (dv - FromDv), MostLift), math.sqrt(2f * CarSim.Gravity * math.max(0f, headroom)));
            // Where it was hit: the box's edge towards the other car, at the bumper, a little to one side.
            var d = math.mul(math.inverse(rot), new float3(-normal.x, 0f, -normal.y)); float2 half = 0.5f * new float2(spec.BodySize.x, spec.BodySize.z);
            float t = math.min(half.x / math.max(1e-3f, math.abs(d.x)), half.y / math.max(1e-3f, math.abs(d.z)));
            float aside = (s.Random.NextFloat() - 0.5f) * 0.7f;
            var arm = math.mul(rot, new float3(d.x * t + aside * math.abs(d.z), 0.36f - ComY, d.z * t + aside * math.abs(d.x)));
            var spin = Turn(rot, spec, math.cross(arm, new float3(normal.x, 0f, normal.y) * dv)) * luck;
            // The crumpling car rides up on one side: a roll about its own length, either way.
            float side = s.Random.NextFloat(); side = (side < 0.5f ? -1f : 1f) * (0.5f + 0.5f * math.abs(2f * side - 1f));
            spin += math.mul(rot, new float3(0f, 0f, 1f)) * side * luck * 0.13f * (dv - FromDv);
            float most = headroom < 1.5f ? 0.35f * MostSpin : MostSpin;
            if (math.length(spin) > most) spin *= most / math.length(spin);
            s.Tumbling = true; s.Spin = spin; s.VerticalVel = up; s.TumbleFor = 0f; s.TumbleStill = 0f; s.Righting = 0f;
            s.Pos = s.VisualPos; s.Grounded = false; s.AirborneAt = 0f; s.TumbleRoof = headroom;
            return true;
        }

        /// <summary>The world spin (rad/s) that an angular push per kg gives the car's box.</summary>
        static float3 Turn(quaternion rot, in CarSpec spec, float3 push)
        {
            float3 b = spec.BodySize; b *= b;
            var inertia = 1.1f / 12f * new float3(b.y + b.z, b.x + b.z, b.x + b.y);
            return math.mul(rot, math.mul(math.inverse(rot), push) / inertia);
        }

        /// <summary>The points that can touch the ground: the wheels, the bumpers' and the waist's corners, the roof's.</summary>
        static float3 Point(in CarSpec spec, int i)
        {
            float x = (i & 1) == 0 ? -1f : 1f, z = (i & 2) == 0 ? 1f : -1f; float3 b = spec.BodySize; float top = b.y + 0.1f;
            if (i < 4) { var w = CarSim.WheelOffset(spec, i); return new float3(w.x, 0f, w.y); }
            if (i < 8) return new float3(x * 0.48f * b.x, 0.55f, spec.BodyZ + z * 0.49f * b.z);
            return new float3(x * 0.36f * b.x, top, spec.BodyZ + z * 0.2f * b.z - 0.05f * b.z);
        }

        /// <summary>One frame. Ends with <see cref="CarState.Tumbling"/> false when the car stands on its wheels again.</summary>
        public static void Step(ref CarState s, in CarSpec spec, IGround ground, ReadOnlySpan<WallBox> walls, float dt)
        {
            s.TumbleFor += dt;
            s.Throttle = 0f; s.Drifting = false; s.TyreLimit = 0f; s.WheelSlip = 0f; s.Grounded = false; s.HandbrakeOn = false; s.YawVel = 0f; s.LandingImpact = 0f;
            var rot = s.VisualRotation; var com = new float3(0f, ComY, spec.BodyZ);
            if (s.Righting > 0f) { SetUp(ref s, spec, ground, dt); return; }
            var vel = new float3(s.Vel.x, s.VerticalVel, s.Vel.y); var at = s.Pos + math.mul(rot, com); var spin = s.Spin;
            float floor = ground.HeightAt(at.xz);
            int steps = math.clamp((int)math.ceil(dt / H), 1, 12); float h = dt / steps; bool touching = false; float hardest = 0f;
            for (int k = 0; k < steps; k++)
            {
                vel.y -= CarSim.Gravity * h;
                var next = at + vel * h;
                if (ground.IsLoaded(next.xz)) at = next; else { at.y = next.y; vel.x *= 0.2f; vel.z *= 0.2f; }
                rot = math.normalize(math.mul(quaternion.AxisAngle(math.normalizesafe(spin, new float3(0f, 1f, 0f)), math.length(spin) * h), rot));
                const float D = 0.6f; float here = ground.HeightAt(at.xz);
                var n = math.normalize(new float3(here - ground.HeightAt(at.xz + new float2(D, 0f)), D, here - ground.HeightAt(at.xz + new float2(0f, D))));
                if (n.y < 0.7f) n = new float3(0f, 1f, 0f);   // a kerb, a wall's foot: no slope to slide down
                float deep = 0f; bool hit = false;
                for (int pass = 0; pass < 2; pass++)
                    for (int i = 0; i < 12; i++)
                    {
                        var r = math.mul(rot, Point(spec, i) - com); var p = at + r; float under = ground.HeightAt(p.xz) - p.y;
                        if (under < 0f) continue;
                        hit = true; deep = math.max(deep, under);
                        var v = vel + math.cross(spin, r); float into = math.dot(v, n);
                        if (into >= 0f) continue;
                        hardest = math.max(hardest, -into);
                        float jn = -(into < -2f ? 1.22f : 1f) * into / (1f + math.dot(n, math.cross(Turn(rot, spec, math.cross(r, n)), r)));
                        vel += n * jn; spin += Turn(rot, spec, math.cross(r, n * jn));
                        // Rubbing: tyres roll along the car and grip across it, metal scrapes.
                        v = vel + math.cross(spin, r); var slide = v - n * math.dot(v, n); float fast = math.length(slide);
                        if (fast < 1e-3f) continue;
                        float mu = 0.62f;
                        if (i < 4) { float along = math.abs(math.dot(slide, math.mul(rot, new float3(0f, 0f, 1f)))) / fast; mu = math.lerp(0.75f, 0.08f, along); }
                        var dir = slide / fast; float jt = math.min(mu * jn, fast / (1f + math.dot(dir, math.cross(Turn(rot, spec, math.cross(r, dir)), r))));
                        vel -= dir * jt; spin -= Turn(rot, spec, math.cross(r, dir * jt));
                    }
                if (hit) { at.y += 0.7f * math.max(0f, deep - 0.005f); touching = true; spin *= math.exp(-0.9f * h); if (math.length(vel) < 1.5f) { float stop = math.exp(-5f * h); spin *= stop; vel.x *= stop; vel.z *= stop; } }
                else spin *= math.exp(-0.05f * h);
                // A tunnel's roof: no higher than it, whichever way up.
                float ceiling = floor + ComY + s.TumbleRoof;
                if (at.y > ceiling) { at.y = ceiling; vel.y = math.min(0f, vel.y); }
                for (int i = 0; i < walls.Length; i++)
                {
                    if (!walls[i].PushOut(at.x, at.z, 1.1f, out float wx, out float wz, out float depth)) continue;
                    at.x += wx * depth; at.z += wz * depth; float vn = vel.x * wx + vel.z * wz;
                    if (vn < 0f) { vel.x -= 1.3f * vn * wx; vel.z -= 1.3f * vn * wz; hardest = math.max(hardest, -vn); }
                }
            }
            if (hardest > 1.5f) { s.Crash = math.max(s.Crash, hardest); s.LandingImpact = math.clamp(hardest / 12f, 0f, 1f); }
            s.Spin = spin; s.Vel = vel.xz; s.VerticalVel = vel.y; s.VisualRotation = rot; s.Pos = s.VisualPos = at - math.mul(rot, com); s.Speed = math.length(vel.xz);
            var f = math.mul(rot, new float3(0f, 0f, 1f)); float up = math.mul(rot, new float3(0f, 1f, 0f)).y;
            if (up > 0.3f && math.length(f.xz) > 0.5f) s.Yaw = math.atan2(f.x, f.z);
            s.VF = math.dot(s.Vel, CarSim.Forward(s.Yaw)); s.VR = math.dot(s.Vel, CarSim.Right(s.Yaw)); s.Distance += s.Speed * dt; s.AirTime = touching ? 0f : s.AirTime + dt; s.ShadowOpacity = math.clamp(1f - s.AirTime * 1.4f, 0f, 1f);
            bool wheels = up > 0.93f && touching && s.Pos.y - ground.HeightAt(s.Pos.xz) < 0.2f;
            float turn = math.dot(spin, math.mul(rot, new float3(0f, 1f, 0f)));   // turning on its wheels like a top is a slide: CarSim's
            if (wheels && s.TumbleFor > 0.15f && math.sqrt(math.max(0f, math.lengthsq(spin) - turn * turn)) < 1.3f && math.abs(vel.y) < 1.5f) { OnWheels(ref s, spec, ground, true); return; }
            s.TumbleStill = touching && math.length(vel) < 0.8f && math.length(spin) < 0.8f ? s.TumbleStill + dt : 0f;
            if (s.TumbleStill > LieS || s.TumbleFor > LongestS) { s.Righting = 1e-4f; s.TumbleFrom = rot; s.Vel = float2.zero; s.VerticalVel = 0f; s.Spin = float3.zero; s.Speed = 0f; s.VF = s.VR = 0f; }
        }

        /// <summary>Lying on its side or roof: turned back over its length, gently, on the spot.</summary>
        static void SetUp(ref CarState s, in CarSpec spec, IGround ground, float dt)
        {
            s.Righting = math.min(1f, s.Righting + dt / RightS);
            float k = math.smoothstep(0f, 1f, s.Righting); var com = new float3(0f, ComY, spec.BodyZ); var at = s.Pos + math.mul(s.VisualRotation, com);
            var rot = math.slerp(s.TumbleFrom, quaternion.RotateY(s.Yaw), k);
            float low = float.MaxValue; for (int i = 0; i < 12; i++) { var p = math.mul(rot, Point(spec, i) - com); low = math.min(low, at.y + p.y - ground.HeightAt(at.xz + p.xz)); }
            at.y -= low;   // its lowest point on the ground all the way
            s.VisualRotation = rot; s.Pos = s.VisualPos = at - math.mul(rot, com);
            if (s.Righting >= 1f) OnWheels(ref s, spec, ground, false);
        }

        /// <summary>Back to <see cref="CarSim"/>: on its wheels, with the speed and turn it has.</summary>
        static void OnWheels(ref CarState s, in CarSpec spec, IGround ground, bool moving)
        {
            var f = math.mul(s.VisualRotation, new float3(0f, 0f, 1f)); var r = math.mul(s.VisualRotation, new float3(1f, 0f, 0f));
            s.Tumbling = false; s.Righting = 0f; s.Yaw = math.atan2(f.x, f.z); s.YawVel = moving ? math.clamp(s.Spin.y, -2.5f, 2.5f) : 0f; s.Spin = float3.zero;
            s.Pitch = math.asin(math.clamp(-f.y, -1f, 1f)); s.Roll = math.asin(math.clamp(r.y, -1f, 1f)); s.BodyPitch = s.BodyRoll = 0f;
            s.Pos.y = ground.HeightAt(s.Pos.xz); s.Grounded = true; s.AirborneAt = -1f; s.AirTime = 0f; s.VerticalVel = 0f; s.GroundVy = 0f; s.HasPrevGroundY = false; s.HasPrevVF = false;
            s.Bounce = 0f; s.BounceVel = moving ? -0.6f : 0f; s.RollLoad = s.RollLoadVel = 0f;
            if (!moving) { s.Vel = float2.zero; s.Gear = 1; }
            CarSim.SyncBodyVelocity(ref s);
        }
    }
}
