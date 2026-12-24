using System.Collections.Generic;

namespace Rally.Net
{
    /// <summary>
    /// Host clock alignment from the ctl heartbeat: a guest sends <c>hb {ts}</c>, the host answers
    /// <c>hbr {ts, at}</c> with its own clock; RTT = now − ts and the host clock read at the moment of
    /// the reply is assumed to be halfway (one-way delay = RTT/2). A slow reply (one leg held up or sent again) says
    /// little, so the offset is the mean over the faster half of the last <see cref="Window"/> replies: on a LAN the error is a few
    /// milliseconds, on a line of 60 ± 20 ms with losses under 7 ms 19 times out of 20. Friends' cars are drawn by it (GhostTrack).
    /// </summary>
    public struct ClockSync
    {
        const int Window = 16;
        /// <summary>host time = local time + OffsetMs.</summary>
        public double OffsetMs;
        /// <summary>The fastest round trip of the last replies.</summary>
        public double RttMs;
        public int Samples;
        List<(double rtt, double offset)> last;

        /// <summary>Fold in one reply (times in ms, all on the local clock except <paramref name="hostAt"/>).</summary>
        public void OnReply(double sentTs, double hostAt, double now)
        {
            double rtt = now - sentTs;
            last ??= new List<(double, double)>(Window + 1);
            last.Add((rtt, hostAt - (sentTs + rtt / 2)));
            if (last.Count > Window) last.RemoveAt(0);
            var byRtt = new List<(double rtt, double offset)>(last);
            byRtt.Sort((x, y) => x.rtt.CompareTo(y.rtt));
            int n = (byRtt.Count + 1) / 2;
            double sum = 0;
            for (int i = 0; i < n; i++) sum += byRtt[i].offset;
            OffsetMs = sum / n;
            RttMs = byRtt[0].rtt;
            Samples++;
        }

        public double ToHost(double localMs) => localMs + OffsetMs;
        public double ToLocal(double hostMs) => hostMs - OffsetMs;
    }

    /// <summary>One finisher on the room leaderboard (<c>result</c> / <c>board</c> messages).</summary>
    public struct StageResult
    {
        public string Name;
        /// <summary>Host: whose it is (a connection's key): one row each, whatever it calls itself.</summary>
        internal string From;
        public double TimeMs, PenaltyMs;
        public double TotalMs => TimeMs + PenaltyMs;
    }
}
