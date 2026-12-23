using System;
using System.Collections.Generic;
using Rally.Geo;

namespace Rally.Net
{
    /// <summary>
    /// Compact car state for the wire (multiplayer.js <c>encodeState</c>, about 90 bytes as JSON):
    /// <c>{ t:'s', x, y, z, h, p, r, v, k, n }</c>. Positions are in the room's shared frame — the JS
    /// client's local projection (x east, y up, z south, metres from the stage anchor) — so a Unity
    /// client converts from its UTM frame before sending (World layer). Rounded like the JS so a packet
    /// from either client is byte-compatible. TEAM (2026-12-17) adds optional keys the JS and older builds ignore:
    /// <c>hp</c> health 0-100, <c>sd</c> metres along the stage, <c>ln</c> 1 in learner mode, and from the host
    /// relaying a guest's state <c>pg</c>, that guest's ping to the host in ms. Lag (2026-12-23, GhostTrack): <c>vx</c>/<c>vz</c> the
    /// velocity over the ground and <c>w</c> the yaw rate, <c>q</c> a sequence number, <c>at</c> the send time in ms on the host's clock
    /// (<see cref="Session.SendState"/>; left out until a guest has measured that clock). Absent keys mean "unknown".
    /// </summary>
    public struct StatePacket
    {
        public double X, Y, Z;
        public double Yaw, Pitch, Roll;
        public double Speed;
        public string Kind;
        public string Name;
        /// <summary>Set by the host when fanning out: who this state belongs to ('host' or a peer id).</summary>
        public string From;
        /// <summary>Car health in % (100 − the damage model's total), null when unknown (JS, older builds).</summary>
        public int? Health;
        /// <summary>Metres along the stage line; null off a stage (free drive, endless) or unknown.</summary>
        public int? StageM;
        /// <summary>LEARNER mode is on.</summary>
        public bool Learner;
        /// <summary>Set by the host when relaying a guest's state: that guest's heartbeat round trip in ms.</summary>
        public int? PingMs;
        /// <summary>Velocity over the ground (m/s, x east, z south): not along the nose in a slide or in reverse. Null when unknown.</summary>
        public double? Vx, Vz;
        /// <summary>How fast <see cref="Yaw"/> changes (rad/s), 0 when unknown.</summary>
        public double YawRate;
        /// <summary>Counts up by one per packet of this sender; null from the JS game and older builds.</summary>
        public int? Seq;
        /// <summary>When it was sent, ms on the host's clock; null when unknown.</summary>
        public double? SentMs;

        public Dictionary<string, object> Encode()
        {
            var m = new Dictionary<string, object>
            {
                { "t", "s" },
                { "x", Math.Round(X, 2) }, { "y", Math.Round(Y, 2) }, { "z", Math.Round(Z, 2) },
                { "h", Math.Round(Yaw, 3) }, { "p", Math.Round(Pitch, 3) }, { "r", Math.Round(Roll, 3) },
                { "v", Math.Round(Speed, 1) },
                { "k", Kind }, { "n", Name },
            };
            if (From != null) m["from"] = From;
            if (Health.HasValue) m["hp"] = (double)Health.Value;
            if (StageM.HasValue) m["sd"] = (double)StageM.Value;
            if (Learner) m["ln"] = 1.0;
            if (PingMs.HasValue) m["pg"] = (double)PingMs.Value;
            if (Vx.HasValue && Vz.HasValue) { m["vx"] = Math.Round(Vx.Value, 2); m["vz"] = Math.Round(Vz.Value, 2); m["w"] = Math.Round(YawRate, 3); }
            if (Seq.HasValue) m["q"] = (double)Seq.Value;
            if (SentMs.HasValue) m["at"] = Math.Round(SentMs.Value);
            return m;
        }

        public static StatePacket Decode(Dictionary<string, object> m) => new StatePacket
        {
            X = m.Num("x", 0), Y = m.Num("y", 0), Z = m.Num("z", 0),
            Yaw = m.Num("h", 0), Pitch = m.Num("p", 0), Roll = m.Num("r", 0),
            Speed = m.Num("v", 0), Kind = m.Str("k"), Name = m.Str("n"), From = m.Str("from"),
            Health = Opt(m, "hp"), StageM = Opt(m, "sd"), Learner = m.Num("ln", 0) > 0.5, PingMs = Opt(m, "pg"),
            Vx = OptD(m, "vx"), Vz = OptD(m, "vz"), YawRate = m.Num("w", 0), Seq = Opt(m, "q"), SentMs = OptD(m, "at"),
        };

        static int? Opt(Dictionary<string, object> m, string key) => m.Get(key) is double d ? (int)Math.Round(d) : (int?)null;
        static double? OptD(Dictionary<string, object> m, string key) => m.Get(key) is double d ? d : (double?)null;
    }
}
