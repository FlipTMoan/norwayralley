using System;
using System.Collections.Generic;
using System.Text;

namespace Rally.Gameplay
{
    /// <summary>
    /// This session's streaming rates, measured as the world loads and kept up to date while driving: per data type the latency
    /// of each answer and how fast answers come in while any is outstanding (a warm cache answers in milliseconds, which is then
    /// what is measured), the main-thread streaming work per frame and the part of it on the way to drawn roads, and the coarse
    /// tiles that got their roads drawn — so the road work per tile and the frame time without the streaming work. <see cref="RatesFor"/> turns that into
    /// <see cref="StartBuffer.Rates"/> for the budget the stream gets while driving. Pure C#: the caller passes the clock.
    /// </summary>
    public sealed class StreamRates
    {
        /// <summary>Data types timed separately (DTM 8 m, DTM 1 m, Overpass road regions, the other overlays: OSM features, SR16, NVDB).</summary>
        public enum Kind { Coarse, Fine, Roads, Overlay }
        const int Kinds = 4;
        /// <summary>Answers of each kind one coarse tile needs along the route: its DTM, a third of a 3 × 3 road region, the six overlay types.</summary>
        static readonly double[] perTile = { 1, 1.0 / 3, 1.0 / 3, 6 };
        /// <summary>Weight of a new sample in the running means (about the last 8–10 samples count).</summary>
        const double Alpha = 0.12;

        readonly double[] latency = new double[Kinds], busy = new double[Kinds], busySince = new double[Kinds];
        readonly int[] answers = new int[Kinds], inFlight = new int[Kinds];
        double workMs, frameMsAvg = 16.7, workMsAvg;
        int tiles;
        /// <summary>The work total at each of the last <see cref="Window"/> tiles done (a ring): the work per tile is the work between them.</summary>
        const int Window = 8;
        readonly double[] workAtTile = new double[Window];

        public int Tiles => tiles;
        public int Answers(Kind k) => answers[(int)k];
        /// <summary>Mean seconds per answer (running mean).</summary>
        public double Latency(Kind k) => latency[(int)k];

        /// <summary>A request of kind <paramref name="k"/> goes out at <paramref name="now"/> (seconds).</summary>
        public void Asked(Kind k, double now)
        {
            int i = (int)k;
            if (inFlight[i]++ == 0) busySince[i] = now;
        }

        /// <summary>Its answer is in (or it failed) after <paramref name="seconds"/>.</summary>
        public void Answered(Kind k, double now, double seconds)
        {
            int i = (int)k;
            if (inFlight[i] > 0 && --inFlight[i] == 0) busy[i] += now - busySince[i];
            latency[i] = answers[i] == 0 ? seconds : latency[i] + Alpha * (seconds - latency[i]);
            answers[i]++;
        }

        /// <summary>
        /// Work on the way to a tile's roads being drawn (ms): its ground, its overlay's steps up to the drawn roads, the carves. What
        /// comes after (houses, forest, signs, verges) waits behind other tiles' roads, so it does not set the pace of the road ahead.
        /// </summary>
        public void RoadWork(double ms) => workMs += ms;

        /// <summary>Once per frame: its duration and all the streaming work in it (ms), for the frame time without the stream.</summary>
        public void Frame(double frameMs, double streamWorkMs)
        {
            frameMsAvg += 0.05 * (frameMs - frameMsAvg);
            workMsAvg += 0.05 * (streamWorkMs - workMsAvg);
        }

        /// <summary>
        /// One more coarse tile has its roads drawn. The world works on many tiles at once (ground, carves, overlays of the whole
        /// ring), so the work between two tiles done is not one tile's: the work per tile is the total over the tiles done so far
        /// (all streaming work counts, each tile's share of the ring included), over the last <see cref="Window"/> tiles once there
        /// are that many, so it follows the area (town, forest) the car drives through.
        /// </summary>
        public void TileDone()
        {
            workAtTile[tiles % Window] = workMs;
            tiles++;
        }

        /// <summary>Main-thread streaming work per coarse tile (ms), NaN before the first tile.</summary>
        public double WorkPerTileMs => tiles == 0 ? double.NaN : tiles <= Window ? workAtTile[(tiles - 1) % Window] / tiles
            : (workAtTile[(tiles - 1) % Window] - workAtTile[tiles % Window]) / (Window - 1);
        /// <summary>The frame time without the streaming work (ms): what a frame costs when the stream gets nothing.</summary>
        public double RenderMs => Math.Max(1.0, frameMsAvg - workMsAvg);

        /// <summary>Seconds between answers of a kind while some were outstanding (parallel lanes), per tile's worth; 0 before any.</summary>
        double Interval(int i) => answers[i] == 0 ? 0 : busy[i] / answers[i] * perTile[i];

        /// <summary>
        /// The rates while driving with <paramref name="budgetMs"/> of streaming per frame: a frame then takes RenderMs + budget, so a
        /// tile's work W takes W × frame ÷ budget of wall clock. Downloads: the slowest kind's interval and latency (all run in parallel).
        /// Before any tile is measured, <paramref name="fallbackWorkMs"/> stands in for W.
        /// </summary>
        public StartBuffer.Rates RatesFor(double budgetMs, double routeMetresPerTile, double fallbackWorkMs)
        {
            double w = tiles == 0 ? fallbackWorkMs : WorkPerTileMs;
            double frame = RenderMs + budgetMs;
            var r = new StartBuffer.Rates { BuildSeconds = w * frame / Math.Max(0.1, budgetMs) / 1000.0, RouteMetresPerTile = routeMetresPerTile };
            for (int i = 0; i < Kinds; i++)
            {
                r.DownloadSeconds = Math.Max(r.DownloadSeconds, Interval(i));
                if (i != (int)Kind.Fine) r.LatencySeconds = Math.Max(r.LatencySeconds, latency[i]);   // the 1 m ground is not needed to drive
            }
            return r;
        }

        /// <summary>One line for the log: latencies, intervals, work per tile, render time.</summary>
        public string Describe()
        {
            var sb = new StringBuilder();
            string[] names = { "dtm8", "dtm1", "roads", "overlay" };
            for (int i = 0; i < Kinds; i++)
                sb.Append(FormattableString.Invariant($"{names[i]} {answers[i]}× {latency[i] * 1000:0} ms (every {Interval(i) * 1000:0} ms/tile) · "));
            sb.Append(FormattableString.Invariant($"work {(tiles == 0 ? "?" : WorkPerTileMs.ToString("0", System.Globalization.CultureInfo.InvariantCulture))} ms/tile over {tiles} tiles · render {RenderMs:0.0} ms"));
            return sb.ToString();
        }
    }
}
