using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Rally.Core;

namespace Rally.Geo
{
    /// <summary>
    /// The files of our own map-data bundle, asked for until they are here: a file that fails for the connection's sake (no network, timeout, the server busy) is asked for again after
    /// <see cref="Waits"/> s, then every <see cref="Every"/> s. Before, one failure sent every square that needs the file to the public Overpass and Kartverket for the rest of the drive, though the file
    /// was there again a second later (owner's phone, 2 Jan 2027, Maridalsveien 59.99885, 10.77187: the first square that needs roads/31_813 and 32_813 stood without roads). A file the server does not
    /// have (404) fails at once: then the live services are the right ones to ask.
    /// </summary>
    public sealed class FileAsks
    {
        public static readonly double[] Waits = { 1, 3, 10 };
        /// <summary>After those, this often (s); and given up after so long (s): then the live services.</summary>
        public const double Every = 15, GiveUp = 600;
        /// <summary>A file that timed out gets twice the time the next time, up to this (ms): on a slow connection it would never come whole.</summary>
        public const int LongestTimeoutMs = 120000;

        /// <summary>The request, the wait and the clock (s); tests put their own.</summary>
        public Func<string, int, Task<byte[]>> Get = (url, ms) => Http.GetBytes(url, ms, CancellationToken.None);
        public Func<double, CancellationToken, Task> Delay = (s, ct) => Task.Delay(TimeSpan.FromSeconds(s), ct);
        public Func<double> Clock = () => System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency;

        sealed class Ask { public string Path, Why; public double Since, Next; public int Failed; }
        readonly List<Ask> open = new List<Ask>();
        CancellationTokenSource wake = new CancellationTokenSource();

        /// <summary>Failed for the connection's sake: worth asking again.</summary>
        public static bool Again(Exception e) => e is HttpException h && (h.Status == 0 || h.Status == 408 || h.Status == 429 || h.Status >= 500);

        public async Task<byte[]> Load(string path, string url, int timeoutMs, double giveUp = GiveUp)
        {
            var ask = new Ask { Path = path, Since = Clock() }; open.Add(ask);
            try
            {
                for (;;)
                {
                    try
                    {
                        var bytes = await Get(url, timeoutMs);
                        if (ask.Failed > 0) RallyLog.Info(FormattableString.Invariant($"bundle: {path} is here after {ask.Failed + 1} requests in {Clock() - ask.Since:0} s"));
                        return bytes;
                    }
                    catch (Exception e) when (Again(e) && Clock() - ask.Since < giveUp)
                    {
                        if (((HttpException)e).TimedOut) timeoutMs = Math.Min(2 * timeoutMs, LongestTimeoutMs);
                        double wait = ask.Failed < Waits.Length ? Waits[ask.Failed] : Every;
                        ask.Failed++; ask.Why = e.Message; ask.Next = Clock() + wait;
                        string line = FormattableString.Invariant($"bundle: {path} failed {ask.Failed}x ({e.Message}), asked again in {wait:0} s");
                        if (ask.Failed == 1 || ask.Failed == Waits.Length + 1) RallyLog.Warn(line); else RallyLog.Info(line);   // the debug text shows only the last few warnings
                        try { await Delay(wait, wake.Token); } catch (OperationCanceledException) { }
                        ask.Next = 0;
                    }
                }
            }
            finally { open.Remove(ask); }
        }

        /// <summary>RETRY (the load check): every file waiting to be asked for again is asked for now.</summary>
        public void AskNow() { var old = wake; wake = new CancellationTokenSource(); old.Cancel(); old.Dispose(); }

        /// <summary>How long (s) the longest awaited file of <paramref name="which"/> (by path) has been on its way; 0: none.</summary>
        public double Longest(Func<string, bool> which)
        {
            double most = 0, now = Clock();
            foreach (var a in open) if (which(a.Path)) most = Math.Max(most, now - a.Since);
            return most;
        }

        /// <summary>A file that a square's roads are made from: waited for, the road ahead waits.</summary>
        public static bool ForRoads(string path) => path.StartsWith("roads/", StringComparison.Ordinal) || path.StartsWith("dict/", StringComparison.Ordinal) || path.StartsWith("dem/", StringComparison.Ordinal) || path.StartsWith("manifest", StringComparison.Ordinal);

        /// <summary>For the debug text: the files that failed or have been on their way for over 5 s; "" when there is none.</summary>
        public string Report()
        {
            var sb = new StringBuilder(); double now = Clock();
            foreach (var a in open)
                if (a.Failed > 0 || now - a.Since > 5)
                    sb.Append(sb.Length > 0 ? ", " : "").Append(a.Path).Append(FormattableString.Invariant($" {now - a.Since:0} s")).Append(a.Failed > 0 ? FormattableString.Invariant($" failed {a.Failed}x ({a.Why}), {(a.Next > now ? $"again in {a.Next - now:0} s" : "asked again")}") : "");
            return sb.ToString();
        }
    }
}
