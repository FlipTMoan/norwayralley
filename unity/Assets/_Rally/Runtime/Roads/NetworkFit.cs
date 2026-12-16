using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using Unity.Mathematics;
using Rally.Core;

namespace Rally.Roads
{
    /// <summary>
    /// The least-squares height fit of a road network (plan_20261127_road_network_heights): minimise
    /// Σ Wᵢ (xᵢ − gᵢ)² + Σ c (second difference along a sequence)² with some x fixed.
    /// A sequence is one road piece's samples in order (its variables and stations); a variable that occurs in several
    /// sequences (an OSM node shared by ways) is one height for all of them, so their heights there are equal by construction.
    /// <para>Solved exactly with the structure of a road network: samples that occur once, away from nodes and fixed
    /// values, form chains (runs along a sequence) that only touch the rest at their two ends; each chain is eliminated by a
    /// banded Cholesky (bandwidth 2), which leaves a small sparse system on the remaining "separator" variables (the Schur
    /// complement), factored exactly (LDLᵀ in minimum-degree order: the network is nearly planar, the fill stays small); then the
    /// chains are solved back. O(samples) plus the
    /// separator system; no allocations per sample beyond the arrays, single-threaded, in steps of at most a given time.</para>
    /// </summary>
    public sealed class NetworkFit
    {
        readonly List<double> dataW = new List<double>(), dataWG = new List<double>(), fixSum = new List<double>();
        readonly List<int> fixCount = new List<int>();
        readonly List<int[]> seqVars = new List<int[]>();
        readonly List<double[]> seqAt = new List<double[]>();
        readonly List<double> seqLambda = new List<double>();

        /// <summary>The fitted heights (after <see cref="SolveSteps"/>), one per variable.</summary>
        public double[] X;
        /// <summary>Statistics of the last solve: separator variables, entries of their factor, relative residual, milliseconds.</summary>
        public int Separators, Iterations; public double Residual, Ms;
        /// <summary>Work of the last solve by part (ms): assembly, chain elimination, separator factor and solve, back-substitution.</summary>
        public double[] PartMs = new double[4], StepMax = new double[4]; int part;
        public int Count => dataW.Count;

        public int AddVariable() { dataW.Add(0); dataWG.Add(0); fixSum.Add(0); fixCount.Add(0); return dataW.Count - 1; }

        /// <summary>Pull <paramref name="v"/> towards <paramref name="target"/> with <paramref name="weight"/> (adds up over calls).</summary>
        public void AddData(int v, double target, double weight) { dataW[v] += weight; dataWG[v] += weight * target; }

        /// <summary>Fix <paramref name="v"/> (a deck, a tube, a border pin); several fixes of one variable take their mean.</summary>
        public void Fix(int v, double value) { fixSum[v] += value; fixCount[v]++; }
        public bool IsFixed(int v) => fixCount[v] > 0;

        /// <summary>
        /// A road piece: its variables in order and their stations (m). Each inner sample adds λ·(h₁+h₂)/2 · (x″)², x″ the
        /// second divided difference over the uneven spacing h₁, h₂ (≈ λ ∫ (h″)² ds). Steps under <see cref="MinStep"/> add nothing.
        /// </summary>
        /// <summary>
        /// Steps shorter than this (m) add no second difference. Over a tiny step any height difference between two constrained samples
        /// (a border pin 0.47 m from a junction node set by other ways) is a steep slope the stiff fit carried on for 100 m: Rostaddalen at
        /// Sørvågen (w419932556) was graded 24 m under the ground, "a huge hole" (2026-12-16). The two samples may now differ there.
        /// </summary>
        public const double MinStep = 1.0;

        public void AddSequence(int[] vars, double[] at, double lambda) { seqVars.Add(vars); seqAt.Add(at); seqLambda.Add(lambda); }


        // ---- solve -------------------------------------------------------------------------------------------------------

        bool[] fixd; double[] xf;
        int[] chainOf, posOf, sepIdx;
        List<int[]> chains;
        double[][] cD0, cD1, cD2, cB;      // per chain: band of H (diagonal, first and second sub-diagonal) and right-hand side
        List<(int pos, int sep, double v)>[] cCouple;
        Dictionary<long, double> aSS; double[] bS; int[] sepVar;

        /// <summary>Fit; yields whenever a step has run <paramref name="stepMs"/> (0: never). <see cref="X"/> holds the result.</summary>
        public IEnumerator SolveSteps(double stepMs = 0)
        {
            var sw = Stopwatch.StartNew();
            bool Over() => stepMs > 0 && sw.Elapsed.TotalMilliseconds > stepMs;
            double cpu = 0;
            double Now() => cpu + sw.Elapsed.TotalMilliseconds;
            int n = dataW.Count;
            fixd = new bool[n]; xf = new double[n];
            for (int v = 0; v < n; v++) if (fixCount[v] > 0) { fixd[v] = true; xf[v] = fixSum[v] / fixCount[v]; }
            // Which variables are separators: shared (in more than one place), isolated, or next to any of those or to a
            // fixed one (a second difference across a node or a fixed value would otherwise join two chains).
            if (Over()) { cpu += sw.Elapsed.TotalMilliseconds; StepMax[part] = math.max(StepMax[part], sw.Elapsed.TotalMilliseconds); yield return null; sw.Restart(); }
            var occ = new int[n];
            foreach (var vars in seqVars) foreach (var v in vars) occ[v]++;
            var hard = new bool[n];
            for (int v = 0; v < n; v++) hard[v] = fixd[v] || occ[v] != 1;
            var sep = new bool[n];
            for (int v = 0; v < n; v++) sep[v] = hard[v] && !fixd[v];
            foreach (var vars in seqVars)
                for (int k = 0; k < vars.Length; k++)
                {
                    if (!hard[vars[k]]) continue;
                    if (k > 0 && !fixd[vars[k - 1]]) sep[vars[k - 1]] = true;
                    if (k + 1 < vars.Length && !fixd[vars[k + 1]]) sep[vars[k + 1]] = true;
                }
            if (Over()) { cpu += sw.Elapsed.TotalMilliseconds; StepMax[part] = math.max(StepMax[part], sw.Elapsed.TotalMilliseconds); yield return null; sw.Restart(); }
            chainOf = new int[n]; posOf = new int[n]; sepIdx = new int[n];
            for (int v = 0; v < n; v++) { chainOf[v] = -1; sepIdx[v] = -1; }
            var sepList = new List<int>();
            for (int v = 0; v < n; v++) if (sep[v]) { sepIdx[v] = sepList.Count; sepList.Add(v); }
            sepVar = sepList.ToArray();
            int m = sepVar.Length;
            if (Over()) { cpu += sw.Elapsed.TotalMilliseconds; StepMax[part] = math.max(StepMax[part], sw.Elapsed.TotalMilliseconds); yield return null; sw.Restart(); }
            chains = new List<int[]>();
            var run = new List<int>();
            foreach (var vars in seqVars)
            {
                for (int k = 0; k <= vars.Length; k++)
                {
                    bool plain = k < vars.Length && !fixd[vars[k]] && !sep[vars[k]];
                    if (plain) { run.Add(vars[k]); continue; }
                    if (run.Count > 0) { AddChain(run); run.Clear(); }
                }
            }
            if (Over()) { cpu += sw.Elapsed.TotalMilliseconds; StepMax[part] = math.max(StepMax[part], sw.Elapsed.TotalMilliseconds); yield return null; sw.Restart(); }
            int nc = chains.Count;
            cD0 = new double[nc][]; cD1 = new double[nc][]; cD2 = new double[nc][]; cB = new double[nc][];
            cCouple = new List<(int, int, double)>[nc];
            for (int c = 0; c < nc; c++)
            {
                if ((c & 1023) == 1023) if (Over()) { cpu += sw.Elapsed.TotalMilliseconds; StepMax[part] = math.max(StepMax[part], sw.Elapsed.TotalMilliseconds); yield return null; sw.Restart(); }
                int len = chains[c].Length;
                cD0[c] = new double[len]; cD1[c] = new double[len]; cD2[c] = new double[len]; cB[c] = new double[len];
                cCouple[c] = new List<(int, int, double)>(4);
            }
            if (Over()) { cpu += sw.Elapsed.TotalMilliseconds; StepMax[part] = math.max(StepMax[part], sw.Elapsed.TotalMilliseconds); yield return null; sw.Restart(); }
            aSS = new Dictionary<long, double>(m * 6, LongKeys.Comparer);
            bS = new double[m];
            // Assemble: data terms, second differences.
            for (int v = 0; v < n; v++)
            {
                if ((v & 4095) == 4095) if (Over()) { cpu += sw.Elapsed.TotalMilliseconds; StepMax[part] = math.max(StepMax[part], sw.Elapsed.TotalMilliseconds); yield return null; sw.Restart(); }
                if (fixd[v]) continue;
                double w = math.max(dataW[v], 1e-9);
                AddPair(v, v, w);
                AddRhs(v, dataW[v] > 0 ? dataWG[v] : 0);
            }
            if (Over()) { cpu += sw.Elapsed.TotalMilliseconds; StepMax[part] = math.max(StepMax[part], sw.Elapsed.TotalMilliseconds); yield return null; sw.Restart(); }
            var cv = new int[3]; var ca = new double[3];
            for (int q = 0; q < seqVars.Count; q++)
            {
                var vars = seqVars[q]; var at = seqAt[q]; double lambda = seqLambda[q];
                for (int k = 1; k + 1 < vars.Length; k++)
                {
                    double h1 = at[k] - at[k - 1], h2 = at[k + 1] - at[k];
                    if (h1 < MinStep || h2 < MinStep) continue;
                    double a0 = 2 / (h1 * (h1 + h2)), a2 = 2 / (h2 * (h1 + h2));
                    cv[0] = vars[k - 1]; cv[1] = vars[k]; cv[2] = vars[k + 1];
                    ca[0] = a0; ca[1] = -(a0 + a2); ca[2] = a2;
                    Term(cv, ca, lambda * (h1 + h2) / 2);
                }
                if (Over()) { cpu += sw.Elapsed.TotalMilliseconds; StepMax[part] = math.max(StepMax[part], sw.Elapsed.TotalMilliseconds); yield return null; sw.Restart(); }
            }
            PartMs[0] = Now(); part = 1;
            // Eliminate the chains: factor each band, fold its couplings into the separator system.
            for (int c = 0; c < nc; c++)
            {
                Factor(c);
                var y0 = (double[])cB[c].Clone();
                SolveBand(c, y0);
                var cp = cCouple[c];
                if (cp.Count > 0)
                {
                    // Columns by separator (a chain touches a few: the samples next to it at both ends).
                    var seps = new List<int>(4);
                    foreach (var e in cp) if (!seps.Contains(e.sep)) seps.Add(e.sep);
                    int len = chains[c].Length;
                    var z = new double[seps.Count][];
                    for (int a = 0; a < seps.Count; a++)
                    {
                        var col = new double[len];
                        foreach (var e in cp) if (e.sep == seps[a]) col[e.pos] += e.v;
                        SolveBand(c, col);
                        z[a] = col;
                    }
                    for (int a = 0; a < seps.Count; a++)
                    {
                        // u_a · y0 and u_a · z_b over the coupling entries of separator a.
                        double ry = 0;
                        foreach (var e in cp) if (e.sep == seps[a]) ry += e.v * y0[e.pos];
                        bS[seps[a]] -= ry;
                        for (int b = 0; b < seps.Count; b++)
                        {
                            if (seps[b] < seps[a]) continue;
                            double s = 0;
                            foreach (var e in cp) if (e.sep == seps[a]) s += e.v * z[b][e.pos];
                            AddSS(seps[a], seps[b], -s);
                        }
                    }
                }
                if (Over()) { cpu += sw.Elapsed.TotalMilliseconds; StepMax[part] = math.max(StepMax[part], sw.Elapsed.TotalMilliseconds); yield return null; sw.Restart(); }
            }
            PartMs[1] = Now() - PartMs[0];
            double cgStart = Now(); part = 2;
            // The separator system, exactly: LDLᵀ in minimum-degree order (a road network is nearly planar, so the fill stays small).
            var xS = new double[m];
            if (m > 0)
            {
                var row = new Dictionary<int, double>[m];
                var diag = new double[m];
                for (int i = 0; i < m; i++) { row[i] = new Dictionary<int, double>(6); if ((i & 2047) == 2047) if (Over()) { cpu += sw.Elapsed.TotalMilliseconds; StepMax[part] = math.max(StepMax[part], sw.Elapsed.TotalMilliseconds); yield return null; sw.Restart(); } }
                var entries = new List<KeyValuePair<long, double>>(aSS);
                for (int q = 0; q < entries.Count; q++)
                {
                    var kv = entries[q];
                    int i = (int)(kv.Key / m), j = (int)(kv.Key % m);
                    if (i == j) diag[i] += kv.Value; else { row[i][j] = kv.Value; row[j][i] = kv.Value; }
                    if ((q & 4095) == 4095) if (Over()) { cpu += sw.Elapsed.TotalMilliseconds; StepMax[part] = math.max(StepMax[part], sw.Elapsed.TotalMilliseconds); yield return null; sw.Restart(); }
                }
                var done = new bool[m];
                var order = new int[m]; var dPiv = new double[m];
                var lIdx = new List<int>(m * 4); var lVal = new List<double>(m * 4); var lStart = new int[m + 1];
                // Degree buckets with lazy entries (an entry is stale when the row's degree has changed since).
                var buckets = new List<List<int>>();
                void Push(int i) { int d = row[i].Count; while (buckets.Count <= d) buckets.Add(new List<int>()); buckets[d].Add(i); }
                for (int i = 0; i < m; i++) Push(i);
                if (Over()) { cpu += sw.Elapsed.TotalMilliseconds; StepMax[part] = math.max(StepMax[part], sw.Elapsed.TotalMilliseconds); yield return null; sw.Restart(); }
                int minD = 0;
                var nb = new List<int>(64); var nv = new List<double>(64);
                for (int k = 0; k < m; k++)
                {
                    int piv = -1;
                    while (piv < 0)
                    {
                        while (minD < buckets.Count && buckets[minD].Count == 0) minD++;
                        var bl = buckets[minD];
                        int cand = bl[bl.Count - 1]; bl.RemoveAt(bl.Count - 1);
                        if (!done[cand] && row[cand].Count == minD) piv = cand;
                    }
                    done[piv] = true;
                    double dp = diag[piv];
                    if (dp < 1e-12) dp = 1e-12;
                    order[k] = piv; dPiv[k] = dp;
                    nb.Clear(); nv.Clear();
                    foreach (var e in row[piv]) { nb.Add(e.Key); nv.Add(e.Value); }
                    lStart[k] = lIdx.Count;
                    for (int a2 = 0; a2 < nb.Count; a2++) { lIdx.Add(nb[a2]); lVal.Add(nv[a2] / dp); }
                    // Schur update among the neighbours (their clique: the fill), and the pivot out of their rows.
                    for (int a2 = 0; a2 < nb.Count; a2++)
                    {
                        int i = nb[a2]; var ri = row[i];
                        ri.Remove(piv);
                        double li = nv[a2] / dp;
                        diag[i] -= li * nv[a2];
                        for (int b2 = 0; b2 < nb.Count; b2++)
                        {
                            if (b2 == a2) continue;
                            int j = nb[b2];
                            ri.TryGetValue(j, out var old);
                            ri[j] = old - li * nv[b2];
                        }
                    }
                    for (int a2 = 0; a2 < nb.Count; a2++) { Push(nb[a2]); if (row[nb[a2]].Count < minD) minD = row[nb[a2]].Count; }
                    row[piv] = null;
                    if (((k & 3) == 0 || nb.Count > 16) && Over()) { cpu += sw.Elapsed.TotalMilliseconds; yield return null; sw.Restart(); }
                }
                lStart[m] = lIdx.Count;
                if (Over()) { cpu += sw.Elapsed.TotalMilliseconds; StepMax[part] = math.max(StepMax[part], sw.Elapsed.TotalMilliseconds); yield return null; sw.Restart(); }
                Iterations = lIdx.Count;   // the factor's off-diagonal entries
                // Solve L D Lᵀ x = b in elimination order.
                Array.Copy(bS, xS, m);
                for (int k = 0; k < m; k++) { int piv = order[k]; double y = xS[piv]; for (int q = lStart[k]; q < lStart[k + 1]; q++) xS[lIdx[q]] -= lVal[q] * y; }
                for (int k = 0; k < m; k++) xS[order[k]] /= dPiv[k];
                for (int k = m - 1; k >= 0; k--) { int piv = order[k]; double x = xS[piv]; for (int q = lStart[k]; q < lStart[k + 1]; q++) x -= lVal[q] * xS[lIdx[q]]; xS[piv] = x; }
                if (Over()) { cpu += sw.Elapsed.TotalMilliseconds; StepMax[part] = math.max(StepMax[part], sw.Elapsed.TotalMilliseconds); yield return null; sw.Restart(); }
                // The residual of the separator system (a check).
                var ax = new double[m];
                foreach (var kv in aSS)
                {
                    int i = (int)(kv.Key / m), j = (int)(kv.Key % m);
                    ax[i] += kv.Value * xS[j]; if (i != j) ax[j] += kv.Value * xS[i];
                }
                double rn = 0, bn = 0;
                for (int i = 0; i < m; i++) { rn += (bS[i] - ax[i]) * (bS[i] - ax[i]); bn += bS[i] * bS[i]; }
                Residual = math.sqrt(rn / math.max(bn, 1e-30));
            }
            Separators = m;
            PartMs[2] = Now() - cgStart; PartMs[3] = Now(); part = 3;
            // Back-substitution.
            X = new double[n];
            for (int v = 0; v < n; v++) if (fixd[v]) X[v] = xf[v];
            for (int i = 0; i < m; i++) X[sepVar[i]] = xS[i];
            for (int c = 0; c < nc; c++)
            {
                var y = (double[])cB[c].Clone();
                foreach (var e in cCouple[c]) y[e.pos] -= e.v * xS[e.sep];
                SolveBand(c, y);
                var ch = chains[c];
                for (int k = 0; k < ch.Length; k++) X[ch[k]] = y[k];
                if (Over()) { cpu += sw.Elapsed.TotalMilliseconds; StepMax[part] = math.max(StepMax[part], sw.Elapsed.TotalMilliseconds); yield return null; sw.Restart(); }
            }
            Ms = Now(); PartMs[3] = Ms - PartMs[3]; StepMax[3] = math.max(StepMax[3], sw.Elapsed.TotalMilliseconds);
            // Free the work arrays (the fit object may be kept with the result).
            cD0 = cD1 = cD2 = cB = null; cCouple = null; aSS = null; chains = null;
        }

        void AddChain(List<int> run)
        {
            int c = chains.Count;
            var arr = run.ToArray();
            for (int k = 0; k < arr.Length; k++) { chainOf[arr[k]] = c; posOf[arr[k]] = k; }
            chains.Add(arr);
        }

        void Term(int[] v, double[] a, double w)
        {
            for (int i = 0; i < 3; i++)
                for (int j = 0; j < 3; j++)
                    AddFull(v[i], v[j], w * a[i] * a[j]);
        }

        /// <summary>A data term's diagonal entry.</summary>
        void AddPair(int v, int u, double val) => AddFull(v, u, val);

        void AddRhs(int v, double val)
        {
            if (fixd[v]) return;
            if (sepIdx[v] >= 0) bS[sepIdx[v]] += val;
            else cB[chainOf[v]][posOf[v]] += val;
        }

        /// <summary>H[p, q] += val for one ordered pair (every ordered pair of a term is passed; the symmetric half is stored once).</summary>
        void AddFull(int p, int q, double val)
        {
            if (fixd[p]) return;                       // row of a fixed variable: no equation
            if (fixd[q]) { AddRhs(p, -val * xf[q]); return; }
            int sp = sepIdx[p], sq = sepIdx[q];
            if (sp < 0 && sq < 0)
            {
                int c = chainOf[p], i = posOf[p], j = posOf[q];
                if (i < j) return;                     // the lower half
                int d = i - j;
                if (d == 0) cD0[c][i] += val; else if (d == 1) cD1[c][i] += val; else if (d == 2) cD2[c][i] += val;
                else throw new InvalidOperationException("NetworkFit: a term reaches beyond the band");
                return;
            }
            if (sp < 0) { cCouple[chainOf[p]].Add((posOf[p], sq, val)); return; }   // chain row, separator column
            if (sq < 0) return;                        // separator row, chain column: the transpose of the above
            if (sp <= sq) AddSS(sp, sq, val);
        }

        void AddSS(int i, int j, double val)
        {
            // min · m + max: unique, and spread over the hash (a (min << 32) | max key hashes to min ^ max: every diagonal entry to 0).
            long key = (long)math.min(i, j) * sepVar.Length + math.max(i, j);
            aSS.TryGetValue(key, out var old);
            aSS[key] = old + val;
        }

        /// <summary>In-place banded Cholesky of chain c (L stored over the band arrays: D0 the diagonal of L, D1 / D2 below it).</summary>
        void Factor(int c)
        {
            double[] d0 = cD0[c], d1 = cD1[c], d2 = cD2[c];
            int len = d0.Length;
            for (int k = 0; k < len; k++)
            {
                double l2 = k >= 2 ? d2[k] / d0[k - 2] : 0;
                double l1 = k >= 1 ? (d1[k] - (k >= 2 ? l2 * d1[k - 1] : 0)) / d0[k - 1] : 0;
                double dd = d0[k] - l1 * l1 - l2 * l2;
                d0[k] = math.sqrt(math.max(dd, 1e-12));
                d1[k] = l1; d2[k] = l2;
            }
        }

        void SolveBand(int c, double[] y)
        {
            double[] l0 = cD0[c], l1 = cD1[c], l2 = cD2[c];
            int len = l0.Length;
            for (int k = 0; k < len; k++)
                y[k] = (y[k] - (k >= 1 ? l1[k] * y[k - 1] : 0) - (k >= 2 ? l2[k] * y[k - 2] : 0)) / l0[k];
            for (int k = len - 1; k >= 0; k--)
                y[k] = (y[k] - (k + 1 < len ? l1[k + 1] * y[k + 1] : 0) - (k + 2 < len ? l2[k + 2] * y[k + 2] : 0)) / l0[k];
        }

        /// <summary>The fitted heights of a single road line (a border pin): one sequence, data on every sample.</summary>
        public static double[] FitLine(IReadOnlyList<double> ground, IReadOnlyList<double> at, double lambda, double weightPerM)
        {
            var fit = new NetworkFit();
            int n = ground.Count;
            var vars = new int[n]; var st = new double[n];
            for (int i = 0; i < n; i++) { vars[i] = fit.AddVariable(); st[i] = at[i]; }
            for (int i = 0; i < n; i++)
            {
                double len = ((i > 0 ? at[i] - at[i - 1] : 0) + (i + 1 < n ? at[i + 1] - at[i] : 0)) / 2;
                fit.AddData(vars[i], ground[i], weightPerM * math.max(len, 0.1));
            }
            fit.AddSequence(vars, st, lambda);
            var s = fit.SolveSteps();
            while (s.MoveNext()) { }
            return fit.X;
        }
    }
}
