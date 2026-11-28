using System.Collections.Generic;

namespace Rally.Roads
{
    /// <summary>
    /// Triangulation of a polygon with holes for the merged junction surfaces (<see cref="RibbonMesh"/> union, 2026-11-28): ear clipping with
    /// the holes bridged into the outer ring (Eberly's visible-vertex bridge), then Lawson flips to a constrained Delaunay triangulation (the
    /// ring edges stay), then interior edges longer than a limit split at their middle (so the surface follows the fitted heights inside).
    /// No vertex of the input is ever dropped or moved, so a neighbour triangulated from the same ring points shares every edge.
    /// Plain managed code (no unsafe, no threads): WebGL / IL2CPP safe.
    /// </summary>
    public static class PolyTriangulator
    {
        /// <summary>
        /// Triangulate the polygon whose rings are index lists into <paramref name="x"/>, <paramref name="y"/>: <paramref name="rings"/>[0] the
        /// outer ring counter-clockwise, the rest holes clockwise (any orientation is fixed here). Triangles (counter-clockwise) are appended to
        /// <paramref name="tris"/>. False when ear clipping stalls (a ring crossing another or itself); <paramref name="tris"/> is then unchanged.
        /// </summary>
        public static bool Triangulate(List<double> x, List<double> y, List<int[]> rings, List<int> tris)
        {
            if (rings.Count == 0 || rings[0].Length < 3) return false;
            var nodes = new List<Node>(64);
            Node outer = Ring(nodes, x, y, rings[0], true);
            if (outer == null) return false;
            if (rings.Count > 1)
            {
                var holes = new List<Node>(rings.Count - 1);
                for (int r = 1; r < rings.Count; r++)
                {
                    var h = Ring(nodes, x, y, rings[r], false);
                    if (h == null) continue;
                    // The hole's rightmost point (lowest y among equals) is bridged first.
                    Node m = h, p = h.Next;
                    while (p != h) { if (p.X > m.X || p.X == m.X && p.Y < m.Y) m = p; p = p.Next; }
                    holes.Add(m);
                }
                holes.Sort((a, b) => b.X.CompareTo(a.X));
                foreach (var m in holes) if (!Bridge(nodes, m, outer)) return false;
            }
            int before = tris.Count;
            int total = 0; { var q = outer; do { total++; q = q.Next; } while (q != outer); }
            var grid = new PointGrid(); grid.Build(outer, total);
            if (!EarClip(outer, tris, nodes, grid)) { tris.RemoveRange(before, tris.Count - before); return false; }
            return true;
        }

        /// <summary>
        /// Lawson flips: every interior edge whose opposite vertex lies inside the other triangle's circumcircle is flipped (where the quad is
        /// convex), until none is; the edges in <paramref name="fixedEdges"/> (<see cref="Edge"/>) are never flipped.
        /// </summary>
        public static void Delaunay(List<double> x, List<double> y, List<int> tris, HashSet<(int, int)> fixedEdges)
        {
            var adj = new Dictionary<(int, int), int>(tris.Count);
            void Index(int t) { for (int k = 0; k < 3; k++) adj[(tris[t + k], tris[t + (k + 1) % 3])] = t; }
            for (int t = 0; t < tris.Count; t += 3) Index(t);
            var stack = new Stack<int>();
            for (int t = 0; t < tris.Count; t += 3) stack.Push(t);
            int guard = tris.Count * 20 + 100;
            while (stack.Count > 0 && guard-- > 0)
            {
                int t = stack.Pop();
                for (int k = 0; k < 3; k++)
                {
                    int a = tris[t + k], b = tris[t + (k + 1) % 3], c = tris[t + (k + 2) % 3];
                    if (fixedEdges != null && fixedEdges.Contains(Edge(a, b))) continue;
                    if (!adj.TryGetValue((b, a), out int u) || u == t) continue;
                    int d = -1;
                    for (int j = 0; j < 3; j++) { int q = tris[u + j]; if (q != a && q != b) d = q; }
                    if (d < 0 || !InCircle(x, y, a, b, c, d)) continue;
                    // Flip a–b to c–d when a, d, b, c is a convex quad (both new triangles counter-clockwise).
                    if (Orient(x, y, c, a, d) <= 1e-12 || Orient(x, y, d, b, c) <= 1e-12) continue;
                    adj.Remove((a, b)); adj.Remove((b, a));
                    tris[t] = c; tris[t + 1] = a; tris[t + 2] = d;
                    tris[u] = d; tris[u + 1] = b; tris[u + 2] = c;
                    Index(t); Index(u);
                    stack.Push(t); stack.Push(u);
                    break;
                }
            }
        }

        /// <summary>
        /// Split every interior edge (not in <paramref name="fixedEdges"/>, not on the boundary) longer than <paramref name="maxLen"/> at its
        /// middle, both triangles beside it in two, until none is (new vertices appended to <paramref name="x"/>, <paramref name="y"/>; at most
        /// <paramref name="maxNew"/>); then <see cref="Delaunay"/> again.
        /// </summary>
        public static void Refine(List<double> x, List<double> y, List<int> tris, HashSet<(int, int)> fixedEdges, double maxLen, int maxNew)
        {
            int added = 0;
            double max2 = maxLen * maxLen;
            var adj = new Dictionary<(int, int), int>(tris.Count * 2);
            void Index(int t) { for (int k = 0; k < 3; k++) adj[(tris[t + k], tris[t + (k + 1) % 3])] = t; }
            for (int t = 0; t < tris.Count; t += 3) Index(t);
            bool any = true;
            while (any && added < maxNew)
            {
                any = false;
                for (int t = 0; t < tris.Count && added < maxNew; t += 3)
                {
                    if (Longest(x, y, tris, t, out _) <= max2) continue;
                    // Rivara's longest-edge propagation path: from t across longest edges to a pair of triangles that share their longest
                    // edge, which is split (both get shorter; it ends). A path ending on the boundary leaves t as it is.
                    int cur = t;
                    for (int hop = 0; hop < 64; hop++)
                    {
                        Longest(x, y, tris, cur, out int bk);
                        int pa = tris[cur + bk], pb = tris[cur + (bk + 1) % 3], pc = tris[cur + (bk + 2) % 3];
                        if (fixedEdges != null && fixedEdges.Contains(Edge(pa, pb)) || !adj.TryGetValue((pb, pa), out int u)) break;
                        Longest(x, y, tris, u, out int uk);
                        int ua = tris[u + uk], ub = tris[u + (uk + 1) % 3];
                        if (!(ua == pb && ub == pa)) { cur = u; continue; }
                        int pd = tris[u + (uk + 2) % 3];
                        int m = x.Count;
                        x.Add((x[pa] + x[pb]) * 0.5); y.Add((y[pa] + y[pb]) * 0.5); added++;
                        adj.Remove((pa, pb)); adj.Remove((pb, pa));
                        // (pa, pb, pc) → (pa, m, pc) + (m, pb, pc); (pb, pa, pd) → (pb, m, pd) + (m, pa, pd).
                        tris[cur] = pa; tris[cur + 1] = m; tris[cur + 2] = pc;
                        tris[u] = pb; tris[u + 1] = m; tris[u + 2] = pd;
                        int t2 = tris.Count; tris.Add(m); tris.Add(pb); tris.Add(pc);
                        int u2 = tris.Count; tris.Add(m); tris.Add(pa); tris.Add(pd);
                        Index(cur); Index(u); Index(t2); Index(u2);
                        any = true;
                        break;
                    }
                }
            }
            Delaunay(x, y, tris, fixedEdges);
        }

        static double Longest(List<double> x, List<double> y, List<int> tris, int t, out int k)
        {
            double best = -1; k = 0;
            for (int j = 0; j < 3; j++)
            {
                int a = tris[t + j], b = tris[t + (j + 1) % 3];
                double dx = x[b] - x[a], dy = y[b] - y[a], l2 = dx * dx + dy * dy;
                if (l2 > best) { best = l2; k = j; }
            }
            return best;
        }

        /// <summary>An undirected edge (the smaller index first).</summary>
        public static (int, int) Edge(int a, int b) => a < b ? (a, b) : (b, a);

        static double Orient(List<double> x, List<double> y, int a, int b, int c) => (x[b] - x[a]) * (y[c] - y[a]) - (y[b] - y[a]) * (x[c] - x[a]);

        /// <summary>d strictly inside the circumcircle of the counter-clockwise triangle a, b, c (relative to its size).</summary>
        static bool InCircle(List<double> x, List<double> y, int a, int b, int c, int d)
        {
            double adx = x[a] - x[d], ady = y[a] - y[d], bdx = x[b] - x[d], bdy = y[b] - y[d], cdx = x[c] - x[d], cdy = y[c] - y[d];
            double ad = adx * adx + ady * ady, bd = bdx * bdx + bdy * bdy, cd = cdx * cdx + cdy * cdy;
            double det = adx * (bdy * cd - bd * cdy) - ady * (bdx * cd - bd * cdx) + ad * (bdx * cdy - bdy * cdx);
            double scale = (ad + bd + cd) * (ad + bd + cd) * 1e-12 + 1e-15;
            return det > scale;
        }

        sealed class Node { public int I; public double X, Y; public Node Prev, Next; public bool Removed; }

        /// <summary>The ring's points in a uniform grid, so an ear test looks only at the points near the ear (O(n) clipping, not O(n²)).</summary>
        sealed class PointGrid
        {
            double x0, y0, cell; int nx, ny; List<Node>[] cells;
            public void Build(Node start, int count)
            {
                double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
                var p = start;
                do { minX = System.Math.Min(minX, p.X); minY = System.Math.Min(minY, p.Y); maxX = System.Math.Max(maxX, p.X); maxY = System.Math.Max(maxY, p.Y); p = p.Next; } while (p != start);
                double w = maxX - minX, h = maxY - minY;
                cell = System.Math.Max(1e-6, System.Math.Sqrt(System.Math.Max(w * h, 1e-12) / System.Math.Max(1, count)) * 1.5);
                nx = System.Math.Min(256, (int)(w / cell) + 1); ny = System.Math.Min(256, (int)(h / cell) + 1);
                cell = System.Math.Max(w / nx, h / ny) * 1.0000001 + 1e-9;
                x0 = minX; y0 = minY;
                cells = new List<Node>[nx * ny];
                p = start;
                do { Add(p); p = p.Next; } while (p != start);
            }
            public void Add(Node n)
            {
                int i = Idx(n.X, n.Y);
                (cells[i] ??= new List<Node>(4)).Add(n);
            }
            int Cx(double x) => System.Math.Max(0, System.Math.Min(nx - 1, (int)((x - x0) / cell)));
            int Cy(double y) => System.Math.Max(0, System.Math.Min(ny - 1, (int)((y - y0) / cell)));
            int Idx(double x, double y) => Cy(y) * nx + Cx(x);
            /// <summary>Every live point in the cells the box touches.</summary>
            public void Near(double ax, double ay, double bx, double by, List<Node> into)
            {
                into.Clear();
                for (int y = Cy(ay); y <= Cy(by); y++)
                    for (int x = Cx(ax); x <= Cx(bx); x++)
                    {
                        var l = cells[y * nx + x];
                        if (l == null) continue;
                        foreach (var n in l) if (!n.Removed) into.Add(n);
                    }
            }
        }

        /// <summary>A ring as a circular list, counter-clockwise (outer) or clockwise (hole); consecutive duplicates dropped.</summary>
        static Node Ring(List<Node> nodes, List<double> x, List<double> y, int[] ring, bool ccw)
        {
            double area = 0;
            for (int i = 0; i < ring.Length; i++) { int a = ring[i], b = ring[(i + 1) % ring.Length]; area += x[a] * y[b] - x[b] * y[a]; }
            bool reverse = ccw ? area < 0 : area > 0;
            Node first = null, last = null;
            for (int k = 0; k < ring.Length; k++)
            {
                int i = ring[reverse ? ring.Length - 1 - k : k];
                if (last != null && last.X == x[i] && last.Y == y[i]) continue;
                var n = new Node { I = i, X = x[i], Y = y[i] };
                nodes.Add(n);
                if (first == null) first = n; else { last.Next = n; n.Prev = last; }
                last = n;
            }
            if (first == null || first == last) return null;
            if (last.X == first.X && last.Y == first.Y) { last = last.Prev; last.Next = null; }
            last.Next = first; first.Prev = last;
            int count = 0; var p = first; do { count++; p = p.Next; } while (p != first);
            return count >= 3 ? first : null;
        }

        static double Cross(Node a, Node b, Node c) => (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);

        /// <summary>Bridge the hole (its rightmost point <paramref name="m"/>) into the outer ring: a visible outer vertex P, then the ring runs
        /// … P → M … (the hole) … M′ → P′ … (copies of M and P).</summary>
        static bool Bridge(List<Node> nodes, Node m, Node outer)
        {
            // Ray from M to +x: the nearest outer edge it hits.
            Node e = outer, hitA = null; double hx = double.PositiveInfinity;
            do
            {
                Node a = e, b = e.Next;
                if (a.Y <= m.Y && b.Y >= m.Y && b.Y != a.Y || b.Y <= m.Y && a.Y >= m.Y && b.Y != a.Y)
                {
                    double ix = a.X + (m.Y - a.Y) * (b.X - a.X) / (b.Y - a.Y);
                    if (ix >= m.X - 1e-12 && ix < hx) { hx = ix; hitA = a; }
                }
                else if (a.Y == m.Y && a.X >= m.X - 1e-12 && a.X < hx) { hx = a.X; hitA = a; }
                e = e.Next;
            } while (e != outer);
            if (hitA == null) return false;
            // The candidate: the hit edge's end with the larger x (or the hit vertex itself).
            Node p = hitA.Next.X > hitA.X ? hitA.Next : hitA;
            if (hitA.Y == m.Y && hitA.X == hx) p = hitA;
            else if (hitA.Next.Y == m.Y && hitA.Next.X == hx) p = hitA.Next;
            else
            {
                // Reflex outer vertices inside the triangle M, I, P block it: the one nearest the ray's angle (then the nearest) instead.
                double ix = hx, iy = m.Y;
                Node best = p; double bestTan = double.PositiveInfinity, bestD = double.PositiveInfinity;
                Node q = outer;
                do
                {
                    if (q != p && q.X >= m.X && InTri(m.X, m.Y, ix, iy, p.X, p.Y, q.X, q.Y) && Cross(q.Prev, q, q.Next) <= 0)
                    {
                        double dx = q.X - m.X, tan = dx > 1e-12 ? System.Math.Abs(q.Y - m.Y) / dx : double.PositiveInfinity, d = dx * dx + (q.Y - m.Y) * (q.Y - m.Y);
                        if (tan < bestTan || tan == bestTan && d < bestD) { bestTan = tan; bestD = d; best = q; }
                    }
                    q = q.Next;
                } while (q != outer);
                p = best;
            }
            // Of several outer nodes at P's position (earlier bridges), the one whose wedge holds the bridge direction.
            p = WedgeNode(p, m.X - p.X, m.Y - p.Y);
            var m2 = new Node { I = m.I, X = m.X, Y = m.Y }; var p2 = new Node { I = p.I, X = p.X, Y = p.Y };
            nodes.Add(m2); nodes.Add(p2);
            Node pn = p.Next, mp = m.Prev;
            p.Next = m; m.Prev = p;
            mp.Next = m2; m2.Prev = mp;
            m2.Next = p2; p2.Prev = m2;
            p2.Next = pn; pn.Prev = p2;
            return true;
        }

        static Node WedgeNode(Node p, double dx, double dy)
        {
            Node best = p;
            Node q = p.Next;
            while (q != p)
            {
                if (q.X == p.X && q.Y == p.Y && InWedge(q, dx, dy)) return q;
                q = q.Next;
            }
            return InWedge(p, dx, dy) ? p : best;
        }

        /// <summary>Direction (dx, dy) from n lies inside the polygon's angle at n (between n → next and n → prev, counter-clockwise).</summary>
        static bool InWedge(Node n, double dx, double dy)
        {
            double ax = n.Next.X - n.X, ay = n.Next.Y - n.Y, bx = n.Prev.X - n.X, by = n.Prev.Y - n.Y;
            double ca = ax * dy - ay * dx, cb = dx * by - dy * bx, cab = ax * by - ay * bx;
            return cab >= 0 ? ca >= 0 && cb >= 0 : ca >= 0 || cb >= 0;
        }

        static bool InTri(double ax, double ay, double bx, double by, double cx, double cy, double px, double py)
        {
            // On an edge within rounding (points interpolated along a straight kerb) counts as inside.
            const double eps = 1e-9;
            double d1 = (bx - ax) * (py - ay) - (by - ay) * (px - ax), d2 = (cx - bx) * (py - by) - (cy - by) * (px - bx), d3 = (ax - cx) * (py - cy) - (ay - cy) * (px - cx);
            bool neg = d1 < -eps || d2 < -eps || d3 < -eps, pos = d1 > eps || d2 > eps || d3 > eps;
            return !(neg && pos);
        }

        /// <summary>Ear clipping of the (bridged) counter-clockwise ring: an ear is a convex corner with no other ring point inside or on it
        /// (points at a corner's own position — bridge copies — do not count). Every ring point is kept (a point on a straight edge too, so a
        /// neighbour triangulated from the same points shares the edge); only a bridge's back-and-forth spike is closed without a triangle.
        /// Where no ear is left (points on a diagonal), the ring is split along a diagonal that crosses nothing and each part clipped.</summary>
        static bool EarClip(Node start, List<int> tris, List<Node> nodes, PointGrid grid, int depth = 0)
        {
            int count = 0; var p = start; do { count++; p = p.Next; } while (p != start);
            Node cur = start; int stall = 0;
            while (count > 3)
            {
                Node a = cur.Prev, b = cur, c = cur.Next;
                if (a.X == c.X && a.Y == c.Y)
                {
                    // a → b → back to a's position: a spike (a bridge with nothing left beside it); b and c's copy of a go.
                    Node cn = c.Next;
                    a.Next = cn; cn.Prev = a; count -= 2; cur = a; stall = 0; b.Removed = true; c.Removed = true;
                    if (count < 3) return true;
                    continue;
                }
                double cr = Cross(a, b, c);
                if (cr > 1e-9 && IsEar(a, b, c, grid))
                {
                    tris.Add(a.I); tris.Add(b.I); tris.Add(c.I);
                    a.Next = c; c.Prev = a; count--; cur = a; stall = 0; b.Removed = true;
                    continue;
                }
                cur = c;
                if (++stall > count + 1)
                {
                    if (depth > 64) return false;
                    // No ear: split along a diagonal and clip both parts.
                    Node q = cur;
                    do
                    {
                        for (Node r = q.Next.Next; r != q.Prev; r = r.Next)
                        {
                            if (r.X == q.X && r.Y == q.Y || !Diagonal(q, r)) continue;
                            Node q2 = new Node { I = q.I, X = q.X, Y = q.Y }, r2 = new Node { I = r.I, X = r.X, Y = r.Y };
                            nodes.Add(q2); nodes.Add(r2); grid.Add(q2); grid.Add(r2);
                            Node qn = q.Next, rp = r.Prev;
                            q.Next = r; r.Prev = q;
                            q2.Next = qn; qn.Prev = q2;
                            r2.Next = q2; q2.Prev = r2;
                            rp.Next = r2; r2.Prev = rp;
                            return EarClip(q, tris, nodes, grid, depth + 1) && EarClip(q2, tris, nodes, grid, depth + 1);
                        }
                        q = q.Next;
                    } while (q != cur);
                    return false;
                }
            }
            if (Cross(cur, cur.Next, cur.Next.Next) > 1e-12) tris.Add(cur.I); else return true;
            tris.Add(cur.Next.I); tris.Add(cur.Next.Next.I);
            return true;
        }

        /// <summary>q–r is a diagonal of the ring: inside the angle at both ends, crossing or touching no edge and passing through no point.</summary>
        static bool Diagonal(Node q, Node r)
        {
            if (!InWedge(q, r.X - q.X, r.Y - q.Y) || !InWedge(r, q.X - r.X, q.Y - r.Y)) return false;
            if (Cross(q.Prev, q, q.Next) > 0 && !(Cross(q, q.Next, r) > 1e-12 && Cross(q.Prev, q, r) > 1e-12)) return false;
            if (Cross(r.Prev, r, r.Next) > 0 && !(Cross(r, r.Next, q) > 1e-12 && Cross(r.Prev, r, q) > 1e-12)) return false;
            Node e = q;
            do
            {
                Node f = e.Next;
                bool atQ = e.X == q.X && e.Y == q.Y || f.X == q.X && f.Y == q.Y, atR = e.X == r.X && e.Y == r.Y || f.X == r.X && f.Y == r.Y;
                if (!(atQ && atR) && SegTouch(q, r, e, f, atQ, atR)) return false;
                e = f;
            } while (e != q);
            return true;
        }

        /// <summary>Segment q–r meets segment e–f (an end it shares with q or r does not count).</summary>
        static bool SegTouch(Node q, Node r, Node e, Node f, bool atQ, bool atR)
        {
            double d1 = Cross(q, r, e), d2 = Cross(q, r, f), d3 = Cross(e, f, q), d4 = Cross(e, f, r);
            const double eps = 1e-12;
            if ((d1 > eps && d2 < -eps || d1 < -eps && d2 > eps) && (d3 > eps && d4 < -eps || d3 < -eps && d4 > eps)) return true;
            bool OnSeg(Node a, Node b, Node pt, double d) => System.Math.Abs(d) <= eps && pt.X >= System.Math.Min(a.X, b.X) && pt.X <= System.Math.Max(a.X, b.X) && pt.Y >= System.Math.Min(a.Y, b.Y) && pt.Y <= System.Math.Max(a.Y, b.Y);
            bool eAtEnd = e.X == q.X && e.Y == q.Y || e.X == r.X && e.Y == r.Y, fAtEnd = f.X == q.X && f.Y == q.Y || f.X == r.X && f.Y == r.Y;
            if (!eAtEnd && OnSeg(q, r, e, d1)) return true;
            if (!fAtEnd && OnSeg(q, r, f, d2)) return true;
            if (!atQ && OnSeg(e, f, q, d3)) return true;
            if (!atR && OnSeg(e, f, r, d4)) return true;
            return false;
        }

        static double Len2(Node a, Node b) => (b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y);

        static readonly List<Node> near = new List<Node>(64);

        static bool IsEar(Node a, Node b, Node c, PointGrid grid)
        {
            double minX = System.Math.Min(a.X, System.Math.Min(b.X, c.X)), maxX = System.Math.Max(a.X, System.Math.Max(b.X, c.X));
            double minY = System.Math.Min(a.Y, System.Math.Min(b.Y, c.Y)), maxY = System.Math.Max(a.Y, System.Math.Max(b.Y, c.Y));
            grid.Near(minX, minY, maxX, maxY, near);
            foreach (var q in near)
            {
                if (q == a || q == b || q == c) continue;
                if (q.X < minX || q.X > maxX || q.Y < minY || q.Y > maxY) continue;
                if (q.X == a.X && q.Y == a.Y || q.X == b.X && q.Y == b.Y || q.X == c.X && q.Y == c.Y) continue;
                if (InTri(a.X, a.Y, b.X, b.Y, c.X, c.Y, q.X, q.Y) && Cross(q.Prev, q, q.Next) <= 1e-9) return false;
                // A convex point strictly inside can only be there when another ring enters the ear: reject too.
                if (InTriStrict(a, b, c, q)) return false;
            }
            return true;
        }

        static bool InTriStrict(Node a, Node b, Node c, Node q)
            => Cross(a, b, q) > 1e-12 && Cross(b, c, q) > 1e-12 && Cross(c, a, q) > 1e-12;
    }
}
