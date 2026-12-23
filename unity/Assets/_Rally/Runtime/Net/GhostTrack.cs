using System;
using System.Collections.Generic;

namespace Rally.Net
{
    /// <summary>A pose of another player's car (frame as <see cref="StatePacket"/>).</summary>
    public struct GhostPose
    {
        public double X, Y, Z, Yaw, Pitch, Roll, Speed;
        /// <summary>The car's velocity over the ground (m/s, wire frame: x east, z south).</summary>
        public double Vx, Vz;
        /// <summary>Predicted from the newest packet, whose own place is <see cref="FromX"/> … (the game keeps the car on the ground from there); false: between two old ones.</summary>
        public bool Predicted;
        public double FromX, FromY, FromZ;
    }

    /// <summary>
    /// Another player's car between its packets (one every ~80 ms). Packets with a send time (<see cref="StatePacket.SentMs"/>) are drawn
    /// where the car is NOW: the newest one moved on by its age with its velocity, the change of it (braking, bends) and its yaw rate,
    /// at most <see cref="MaxPredictMs"/>, then easing to a stop. Each packet corrects the guess before it; the difference is blended out
    /// over <see cref="BlendMs"/>, or taken at once from <see cref="SnapMetres"/> (RECOVER, a restart). Packets that carry a sequence number are
    /// dropped when a newer one is in. Without a send time (the JS game, an older build, a clock not measured yet) the car is drawn as
    /// before: <see cref="DelayMs"/> behind, interpolated between the two packets around that time, held at the newest.
    /// Times are milliseconds on the receiver's clock.
    /// </summary>
    public sealed class GhostTrack
    {
        /// <summary>Predicted at most this far (ms); after it the car rolls out, <see cref="EaseMs"/> of its speed further at most.</summary>
        public const double MaxPredictMs = 250, EaseMs = 200;
        /// <summary>A correction is blended out over this (ms), one of more than <see cref="SnapMetres"/> is a jump.</summary>
        public const double BlendMs = 150, SnapMetres = 8;
        /// <summary>The largest speed change between two packets that is carried on (m/s²): the tyres' grip, not a crash.</summary>
        public const double MaxAccel = 12;
        /// <summary>Two packets further apart than this say nothing about how the speed changes now (ms).</summary>
        const double MaxPairMs = 400;
        const int MaxSamples = 20;

        struct Sample { public double At; public double? Sent; public StatePacket State; }

        readonly List<Sample> samples = new List<Sample>(MaxSamples + 1);
        public double DelayMs;
        public string Name = "";
        public string Kind = "porsche";
        // what is left of the last correction: the drawn pose minus the new packet's, fading from blendAt
        GhostPose error;
        double blendAt = double.NegativeInfinity;

        public GhostTrack(double delayMs = 120) { DelayMs = delayMs; }

        /// <summary>A packet that arrived at <paramref name="nowMs"/>, sent at <paramref name="sentMs"/> on our own clock (null: unknown). False when it is older than one already here, or the same one again.</summary>
        public bool Push(StatePacket state, double nowMs, double? sentMs = null)
        {
            if (state.Seq.HasValue && samples.Count > 0 && samples[samples.Count - 1].State.Seq is int last && state.Seq.Value <= last) return false;
            if (!string.IsNullOrEmpty(state.Name)) Name = state.Name;
            if (!string.IsNullOrEmpty(state.Kind)) Kind = state.Kind;
            bool predicts = sentMs.HasValue, was = TrySample(nowMs, out var drawn) && (predicts || drawn.Predicted);
            samples.Add(new Sample { At = nowMs, Sent = predicts ? Math.Min(sentMs.Value, nowMs) : (double?)null, State = state });
            if (samples.Count > MaxSamples) samples.RemoveAt(0);
            blendAt = double.NegativeInfinity;
            if (!was || !Raw(nowMs, out var next)) return true;
            double dx = drawn.X - next.X, dy = drawn.Y - next.Y, dz = drawn.Z - next.Z;
            if (dx * dx + dy * dy + dz * dz > SnapMetres * SnapMetres) return true;
            error = new GhostPose { X = dx, Y = dy, Z = dz, Yaw = LerpAngle(0, drawn.Yaw - next.Yaw, 1), Pitch = drawn.Pitch - next.Pitch, Roll = drawn.Roll - next.Roll };
            blendAt = nowMs;
            return true;
        }

        public double LastSeen => samples.Count > 0 ? samples[samples.Count - 1].At : double.NegativeInfinity;
        public int Count => samples.Count;

        /// <summary>How old the newest packet is: since it was sent, or since it arrived when that is not known.</summary>
        public double AgeMs(double nowMs) => samples.Count == 0 ? double.PositiveInfinity : nowMs - (samples[samples.Count - 1].Sent ?? samples[samples.Count - 1].At);

        /// <summary>How long the newest packet was on the way (ms), 0 when not known.</summary>
        public double TravelMs => samples.Count > 0 && samples[samples.Count - 1].Sent is double sent ? samples[samples.Count - 1].At - sent : 0;

        public bool TrySample(double nowMs, out GhostPose pose)
        {
            if (!Raw(nowMs, out pose)) return false;
            double u = 1 - (nowMs - blendAt) / BlendMs;
            if (u <= 0 || u > 1) return true;
            pose.X += error.X * u; pose.Y += error.Y * u; pose.Z += error.Z * u;
            pose.Yaw += error.Yaw * u; pose.Pitch += error.Pitch * u; pose.Roll += error.Roll * u;
            return true;
        }

        /// <summary>The pose the packets give, before the blending.</summary>
        bool Raw(double nowMs, out GhostPose pose)
        {
            pose = default;
            if (samples.Count == 0) return false;
            var newest = samples[samples.Count - 1];
            if (newest.Sent.HasValue) { pose = Predict(newest, nowMs - newest.Sent.Value); return true; }
            double t = nowMs - DelayMs;
            for (int i = samples.Count - 1; i >= 0; i--)
            {
                if (samples[i].At > t) continue;
                var a = samples[i];
                if (i + 1 >= samples.Count) { pose = Pose(a.State); return true; } // newest packet: hold
                var b = samples[i + 1];
                double u = Math.Min(1, (t - a.At) / Math.Max(1, b.At - a.At));
                pose = new GhostPose
                {
                    X = a.State.X + (b.State.X - a.State.X) * u,
                    Y = a.State.Y + (b.State.Y - a.State.Y) * u,
                    Z = a.State.Z + (b.State.Z - a.State.Z) * u,
                    Yaw = LerpAngle(a.State.Yaw, b.State.Yaw, u),
                    Pitch = a.State.Pitch + (b.State.Pitch - a.State.Pitch) * u,
                    Roll = a.State.Roll + (b.State.Roll - a.State.Roll) * u,
                    Speed = a.State.Speed + (b.State.Speed - a.State.Speed) * u,
                };
                Along(ref pose);
                return true;
            }
            pose = Pose(samples[0].State);
            return true;
        }

        /// <summary>The newest packet's car <paramref name="ageMs"/> after it was sent.</summary>
        GhostPose Predict(in Sample s, double ageMs)
        {
            var p = Pose(s.State);
            p.Predicted = true;
            p.FromX = p.X; p.FromY = p.Y; p.FromZ = p.Z;
            double over = Math.Max(0, ageMs - MaxPredictMs);
            double t = (Math.Min(Math.Max(0, ageMs), MaxPredictMs) + EaseMs * (1 - Math.Exp(-over / EaseMs))) / 1000, fade = Math.Exp(-over / EaseMs);
            double ax = 0, az = 0, vy = 0;
            if (samples.Count > 1 && samples[samples.Count - 2] is var b && b.Sent.HasValue && s.Sent.Value - b.Sent.Value is double ms && ms > 1 && ms < MaxPairMs)
            {
                var before = Pose(b.State);
                double dt = ms / 1000;
                ax = (p.Vx - before.Vx) / dt; az = (p.Vz - before.Vz) / dt; vy = (p.Y - before.Y) / dt;
                double a = Math.Sqrt(ax * ax + az * az);
                if (a > MaxAccel) { ax *= MaxAccel / a; az *= MaxAccel / a; }
                double dx = p.X - before.X, dz = p.Z - before.Z;
                if (dx * dx + dz * dz > SnapMetres * SnapMetres * 4) ax = az = vy = 0;   // moved by RECOVER between the two
            }
            double along = p.Vx * ax + p.Vz * az;
            double tv = along < 0 ? Math.Min(t, (p.Vx * p.Vx + p.Vz * p.Vz) / -along) : t;   // braking ends at a standstill, not in reverse
            p.X += p.Vx * tv + ax * tv * tv / 2;
            p.Z += p.Vz * tv + az * tv * tv / 2;
            p.Y += vy * tv;
            p.Yaw += s.State.YawRate * t;
            p.Vx = (p.Vx + ax * tv) * fade; p.Vz = (p.Vz + az * tv) * fade;
            p.Speed *= fade;
            return p;
        }

        /// <summary>
        /// The height of a predicted car on our own ground: never under it, and not floating over a crest it is guessed past. In a jump it
        /// keeps the height over the ground its packet had. A packet more than <see cref="SunkMetres"/> under our ground (a tunnel or a
        /// cutting that is not loaded here) says our ground is not the one it drives on: the guess stays.
        /// </summary>
        /// <param name="y">the predicted height</param><param name="ground">our ground there</param>
        /// <param name="fromY">the packet's height</param><param name="fromGround">our ground at the packet's place</param>
        public static double OnGround(double y, double ground, double fromY, double fromGround)
        {
            double over = fromY - fromGround;
            return over < -SunkMetres ? y : Math.Min(Math.Max(y, ground), ground + Math.Max(0, over) + 0.1);
        }
        const double SunkMetres = 1.5;

        static GhostPose Pose(StatePacket s)
        {
            var p = new GhostPose { X = s.X, Y = s.Y, Z = s.Z, Yaw = s.Yaw, Pitch = s.Pitch, Roll = s.Roll, Speed = s.Speed, Vx = s.Vx ?? 0, Vz = s.Vz ?? 0 };
            if (!s.Vx.HasValue || !s.Vz.HasValue) Along(ref p);
            return p;
        }

        /// <summary>No velocity in the packet: the speed along the nose (yaw 0 = south, π/2 = east).</summary>
        static void Along(ref GhostPose p) { p.Vx = Math.Sin(p.Yaw) * p.Speed; p.Vz = Math.Cos(p.Yaw) * p.Speed; }

        static double LerpAngle(double a, double b, double u)
        {
            double d = b - a;
            while (d > Math.PI) d -= Math.PI * 2;
            while (d < -Math.PI) d += Math.PI * 2;
            return a + d * u;
        }
    }
}
