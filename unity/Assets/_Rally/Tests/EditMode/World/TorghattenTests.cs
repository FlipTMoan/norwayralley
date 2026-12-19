using System;
using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Tests.World
{
    /// <summary>
    /// Torghatten's hole (World/Torghatten, tasks/plan_20261217_torghatten.md): open along its axis (a ray through meets no drawn rock and
    /// no uncut terrain), closed everywhere else (a ray from inside meets drawn rock or drawn terrain before it is in the rock or out in the
    /// open), the rock outside the cut, faces to the inside, the vertex budget, built once by the tile that holds it. On two made-up
    /// mountains: cliffs at the mouths (as the real one) and the bundle's smoothed ~1:1.6 slopes (a long forecourt).
    /// </summary>
    public class TorghattenTests
    {
        static (float s, float lat) Frame(double2 p)
        {
            var q = (float2)(p - Torghatten.Centre);
            return (math.dot(q, Torghatten.Axis), math.dot(q, Torghatten.Left));
        }

        /// <summary>
        /// A ridge 240 m high across the axis, falling at up to <paramref name="fall"/> m per m beyond <paramref name="edge"/> m outside each
        /// true mouth to 100 m, sampled as the bundle's DTM is (20.48 m cells on the UTM grid, bilinear between them).
        /// </summary>
        static Func<double2, float> Mountain(float edge, float fall) => p =>
        {
            float Smooth(double2 q)
            {
                var (s, lat) = Frame(q);
                float x = math.max(0f, math.max(Torghatten.SwMouth - s, s - Torghatten.NeMouth) - edge) * fall / 140f;   // 0 … 1 over the fall
                return 100f + 140f * (1f - math.smoothstep(0f, 1.5f, x)) - 0.3f * math.max(0f, math.abs(lat) - 40f);
            }
            const double cell = 20.48;
            double fx = p.x / cell, fy = p.y / cell, cx = math.floor(fx), cy = math.floor(fy);
            float u = (float)(fx - cx), v = (float)(fy - cy);
            float a = Smooth(new double2(cx, cy) * cell), b = Smooth(new double2(cx + 1, cy) * cell), c = Smooth(new double2(cx, cy + 1) * cell), d = Smooth(new double2(cx + 1, cy + 1) * cell);
            return math.lerp(math.lerp(a, b, u), math.lerp(c, d, u), v);
        };

        /// <summary>Fixtures/Torghatten/dtm10_44_885.txt: the bundle's DTM round the hole (33 × 33 samples, 20.48 m), bilinear as the game's coarse tile.</summary>
        public static string FixtureFile;

        static Func<double2, float> Dtm()
        {
            var path = FixtureFile ?? System.IO.Path.Combine(Application.dataPath, "_Rally/Tests/EditMode/World/Fixtures/Torghatten/dtm10_44_885.txt");
            var lines = System.IO.File.ReadAllLines(path);
            var head = lines[1].Split(' ');
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            double e0 = double.Parse(head[0], inv), n0 = double.Parse(head[1], inv), cell = double.Parse(head[2], inv);
            int n = int.Parse(head[3], inv);
            var h = new float[n, n];
            for (int r = 0; r < n; r++) { var v = lines[2 + r].Split(' '); for (int c = 0; c < n; c++) h[r, c] = float.Parse(v[c], inv); }
            return p =>
            {
                double fx = math.clamp((p.x - e0) / cell, 0, n - 1.001), fy = math.clamp((p.y - n0) / cell, 0, n - 1.001);
                int c = (int)fx, r = (int)fy; float u = (float)(fx - c), v = (float)(fy - r);
                return math.lerp(math.lerp(h[r, c], h[r, c + 1], u), math.lerp(h[r + 1, c], h[r + 1, c + 1], u), v);
            };
        }

        static (string name, Func<double2, float> g)[] grounds;
        static (string name, Func<double2, float> g)[] Grounds => grounds ??= new[]
        {
            ("cliffs", Mountain(4f, 6f)),
            ("slopes", Mountain(-10f, 1.6f)),
            ("dtm", Dtm()),
            ("dtm1", Dtm1()),
        };

        /// <summary>Resources/Rock/TorghattenGround.bytes (the 1 m DTM patch); the harness outside Unity sets the path.</summary>
        public static string PatchFile;

        static Torghatten.GroundPatch Patch() => Torghatten.GroundPatch.Parse(System.IO.File.ReadAllBytes(PatchFile
            ?? System.IO.Path.Combine(Application.dataPath, "_Rally/Runtime/World/Resources/Rock/TorghattenGround.bytes")));

        /// <summary>The ground the game has since 2026-12-18: the bundle's DTM with the 1 m DTM patch over it (OverrideGround's blend).</summary>
        static Func<double2, float> Dtm1()
        {
            var dtm = Dtm(); var patch = Patch();
            return p => { float g = dtm(p), q = patch.Sample(p.x, p.y, out float w); return w > 0 ? math.lerp(g, q, w) : g; };
        }

        static readonly double2 Origin = new double2(364544, 7254016);   // the corner of the coarse tile that holds the hole

        static float3 World(float s, float lat, float y)
        {
            var p = (float2)(Torghatten.Centre - Origin) + Torghatten.Axis * s + Torghatten.Left * lat;
            return new float3(p.x, y, p.y);
        }

        static float GroundAt(Func<double2, float> g, float3 local) => g(Origin + (double2)local.xz);

        static List<(Vector4 a, Vector4 b)> Cuts(Torghatten.MeshData d)
        {
            var l = new List<(Vector4, Vector4)>();
            Torghatten.CutPieces(d.SFrom, d.STo, p => (float2)(p - Origin), l);
            return l;
        }

        static bool Cut(List<(Vector4 a, Vector4 b)> cuts, float3 p)
        {
            foreach (var (a, b) in cuts) if (Torghatten.ShaderCuts(a, b, p)) return true;
            return false;
        }

        /// <summary>Every crossing of the ray with the rock (distance, drawn by Rally/Rock near the camera: nothing over the ground + 1.5 m, the
        /// floor over the ground − 0.3 m), nearest first.</summary>
        static List<(float t, bool drawn)> RockHits(Torghatten.MeshData d, float3 o, float3 dir, float maxT, bool ringMargin = false)
        {
            var hits = new List<(float, bool)>();
            for (int t = 0; t < d.Idx.Count; t += 3)
            {
                int i0 = d.Idx[t], i1 = d.Idx[t + 1], i2 = d.Idx[t + 2];
                float3 a = d.Pos[i0], b = d.Pos[i1], c = d.Pos[i2];
                float3 e1 = b - a, e2 = c - a, pv = math.cross(dir, e2);
                float det = math.dot(e1, pv);
                if (math.abs(det) < 1e-8f) continue;
                float inv = 1f / det;
                float3 tv = o - a;
                float u = math.dot(tv, pv) * inv;
                if (u < 0 || u > 1) continue;
                float3 qv = math.cross(tv, e1);
                float v = math.dot(dir, qv) * inv;
                if (v < 0 || u + v > 1) continue;
                float dist = math.dot(e2, qv) * inv;
                if (dist <= 0 || dist > maxT) continue;
                Vector2 uv = (1 - u - v) * d.Uv[i0] + u * d.Uv[i1] + v * d.Uv[i2];
                float3 hp = o + dir * dist;
                var dd = math.abs(hp.xz - o.xz);   // the camera's clipmap ring there (o is the camera), else the near margin
                float margin = Torghatten.ClipMargin(ringMargin ? math.max(dd.x, dd.y) : 0);
                hits.Add((dist, hp.y <= uv.x + margin - uv.y * Torghatten.FloorLift));
            }
            hits.Sort((x, y) => x.Item1.CompareTo(y.Item1));
            return hits;
        }

        static float FirstRock(Torghatten.MeshData d, float3 o, float3 dir, float maxT)
        {
            foreach (var (t, drawn) in RockHits(d, o, dir, maxT)) if (drawn) return t;
            return float.PositiveInfinity;
        }

        enum Fate { Rock, Terrain, Open, Gap }

        /// <summary>
        /// March a ray from a point in the hole until it meets drawn rock or drawn terrain (the natural ground where it is not cut, crossed
        /// from above), or leaves into the open. A gap: the ray crosses the rock where Rally/Rock hides it while that point is under the
        /// ground (a hole in the rock), or gets into the open through the terrain's underside (where it is not cut) and meets nothing after.
        /// The terrain kept over the floor by the cut's start (Base + 0.25 m, a lip at the mouths seen from inside at knee height) is allowed.
        /// </summary>
        static Fate March(Torghatten.MeshData d, List<(Vector4, Vector4)> cuts, Func<double2, float> g, float3 o, float3 dir, float maxT, out float3 at, out bool rim)
        {
            rim = false;
            var hits = RockHits(d, o, dir, maxT);
            int next = 0;
            bool below = o.y < GroundAt(g, o), throughUnderside = false;
            float3 under = default;
            at = o;
            for (float t = 0.25f; t <= maxT; t += 0.25f)
            {
                var q = o + dir * t;
                at = q;
                for (; next < hits.Count && hits[next].t <= t; next++)
                {
                    var h = o + dir * hits[next].t;
                    if (hits[next].drawn) return Fate.Rock;
                    if (h.y < GroundAt(g, h) - 0.05f) { at = h; return Fate.Gap; }   // hidden rock under the ground
                }
                bool nowBelow = q.y < GroundAt(g, q);
                if (nowBelow == below) continue;
                var m = o + dir * (t - 0.125f);
                var gm = new float3(m.x, GroundAt(g, m), m.z);
                bool cut = Cut(cuts, gm);
                if (!below && !cut) return Fate.Terrain;
                if (below && !cut && gm.y > Torghatten.FloorAt(Frame(Origin + (double2)gm.xz).s) + Torghatten.Base + 0.3f)
                {
                    // Under the terrain's edge over the shell between the cut and the rock (PushRim): a sliver, counted apart.
                    var (sm, lm) = Frame(Origin + (double2)gm.xz);
                    var inward = World(sm, lm - math.sign(lm) * (Torghatten.PushRim + 0.2f), gm.y);
                    if (Cut(cuts, inward)) rim = true; else { throughUnderside = true; under = gm; }
                }
                below = nowBelow;
            }
            if (throughUnderside) at = under;
            return below || throughUnderside ? Fate.Gap : Fate.Open;
        }

        [Test]
        public void TheHoleIsOpenAlongItsAxis()
        {
            foreach (var (name, g) in Grounds)
            {
                var d = Torghatten.BuildData(g, Origin);
                var cuts = Cuts(d);
                float rise = (Torghatten.FloorNE - Torghatten.FloorSW) / Torghatten.HoleLength;
                foreach (float lat in new[] { -6f, 0f, 6f })
                    foreach (float u in new[] { 0.5f, 0.65f, 0.8f })
                    {
                        // Parallel to the hole's floor, from 20 m outside the SW end of the rock to 20 m past its NE end (lower lines meet the
                        // forecourts' level floors, as a real sight line would).
                        float s0 = d.SFrom - 20, s1 = d.STo + 20;
                        float y0 = Torghatten.FloorSW + Torghatten.Base + u * Torghatten.Height + rise * (s0 - Torghatten.SwMouth);
                        var o = World(s0, lat, y0);
                        var e = World(s1, lat, y0 + rise * (s1 - s0));
                        float len = math.distance(o, e);
                        var dir = (e - o) / len;
                        Assert.IsTrue(float.IsPositiveInfinity(FirstRock(d, o, dir, len)), $"{name}: rock on the axis line at lat {lat}, u {u}");
                        // Where the line passes the natural ground, the terrain is cut.
                        bool below = o.y < GroundAt(g, o);
                        for (float t = 0.25f; t <= len; t += 0.25f)
                        {
                            var q = o + dir * t;
                            bool b = q.y < GroundAt(g, q);
                            if (b != below) Assert.IsTrue(Cut(cuts, new float3(q.x, GroundAt(g, q), q.z)), $"{name}: uncut terrain on the axis line at s {Frame(Origin + (double2)q.xz).s:0} lat {lat} u {u}");
                            below = b;
                            if (b) Assert.IsTrue(Cut(cuts, q), $"{name}: the line in rock at s {Frame(Origin + (double2)q.xz).s:0} lat {lat} u {u}");
                        }
                    }
            }
        }

        [Test]
        public void TheRockIsClosedEverywhereElse()
        {
            foreach (var (name, g) in Grounds)
            {
                var d = Torghatten.BuildData(g, Origin);
                var cuts = Cuts(d);
                int rays = 0, rock = 0, open = 0, slivers = 0;
                var gaps = new List<string>();
                for (float s = Torghatten.SwMouth + 10; s <= Torghatten.NeMouth - 10; s += 15)
                    foreach (float u in new[] { 0.3f, 0.7f })
                    {
                        var o = World(s + 0.37f, 0.23f, Torghatten.FloorAt(s) + Torghatten.Base + u * Torghatten.Height);   // off the rings' and faces' edges
                        for (int i = 0; i < 26; i++)
                            for (int k = 0; k < 13; k++)
                            {
                                float az = 2 * math.PI * (i + 0.5f) / 26, el = math.PI * ((k + 0.5f) / 13 - 0.5f);
                                // In the axis frame: x along the axis, y across (left), z up.
                                float ca = math.cos(az), sa = math.sin(az), ce = math.cos(el);
                                var a3 = new float3(Torghatten.Axis.x, 0, Torghatten.Axis.y);
                                var l3 = new float3(Torghatten.Left.x, 0, Torghatten.Left.y);
                                var dir = math.normalize(a3 * ce * ca + l3 * ce * sa + new float3(0, math.sin(el), 0));
                                var f = March(d, cuts, g, o, dir, 400f, out var at, out bool sliver);
                                rays++;
                                if (sliver && f == Fate.Open) slivers++;
                                if (f == Fate.Rock) rock++;
                                if (f == Fate.Open) open++;
                                if (f == Fate.Gap) gaps.Add(FormattableString.Invariant($"s {s} u {u} az {math.degrees(az):0} el {math.degrees(el):0} at s {Frame(Origin + (double2)at.xz).s:0.0} lat {Frame(Origin + (double2)at.xz).lat:0.00} y {at.y:0.0} ground {GroundAt(g, at):0.0}"));
                            }
                    }
                string line = $"torghatten {name}: {rays} rays from inside, {rock} on rock, {open} out of a mouth ({slivers} under the rim's {Torghatten.PushRim} m shell), {gaps.Count} gaps";
                Assert.AreEqual(0, gaps.Count, line + ": " + string.Join("; ", gaps.GetRange(0, math.min(8, gaps.Count))));
                Assert.Greater(rock, rays / 2, line + ": most rays meet the rock");
                Assert.Greater(open, 0, line + ": some rays leave by a mouth");
                Assert.LessOrEqual(slivers, rays / 200, line + ": slivers under the rim's shell stay rare (grazing looks along the forecourt walls)");
                Debug.Log(line);
            }
        }

        [Test]
        public void TheRockLiesOutsideTheCutAndFacesIn()
        {
            foreach (var (name, g) in Grounds)
            {
                var d = Torghatten.BuildData(g, Origin);
                var cuts = Cuts(d);
                for (int t = 0; t < d.Idx.Count; t += 3)
                {
                    float3 a = d.Pos[d.Idx[t]], b = d.Pos[d.Idx[t + 1]], c = d.Pos[d.Idx[t + 2]];
                    foreach (var w in new[] { new float3(1, 0, 0), new float3(0, 1, 0), new float3(0, 0, 1), new float3(1, 1, 1) / 3, new float3(0.5f, 0.5f, 0), new float3(0, 0.5f, 0.5f), new float3(0.5f, 0, 0.5f) })
                    {
                        var p = a * w.x + b * w.y + c * w.z;
                        Assert.IsFalse(Cut(cuts, p), $"{name}: rock inside the cut at s {Frame(Origin + (double2)p.xz).s:0.0} y {p.y:0.00}");
                    }
                }
                // Faces to the inside: the floor's normals up, the crown's down; the step faces out of the hole.
                int arch = Torghatten.ArchSegments + 3, ring = arch + Torghatten.FloorSegments + 1;
                Assert.Greater(((float3)d.Nrm[arch + 2]).y, 0.7f, name + ": floor normal up");
                Assert.Less(((float3)d.Nrm[1 + Torghatten.ArchSegments / 2]).y, -0.7f, name + ": crown normal down");
                // The last 2 × 2 × arch vertices are the step faces (NE first): their normals along +axis / −axis.
                int ne = d.Pos.Count - 4 * arch, sw = d.Pos.Count - 2 * arch;
                var ax = new float3(Torghatten.Axis.x, 0, Torghatten.Axis.y);
                Assert.Greater(math.dot((float3)d.Nrm[ne + Torghatten.ArchSegments / 2 + 1], ax), 0.7f, name + ": NE step faces NE");
                Assert.Less(math.dot((float3)d.Nrm[sw + Torghatten.ArchSegments / 2 + 1], ax), -0.7f, name + ": SW step faces SW");
                Assert.AreEqual(0, (d.Pos.Count - 4 * arch) % ring, name + ": rings and the two step faces");
            }
        }

        [Test]
        public void TheVertexBudgetHolds()
        {
            // The worst case: rock everywhere along the axis (the rings run out to MaxReach both ways).
            var all = new List<(string, Func<double2, float>)>(Grounds) { ("high", _ => 300f), ("flat", _ => 50f) };
            foreach (var (name, g) in all)
            {
                var d = Torghatten.BuildData(g, Origin);
                if (name == "dtm") Assert.LessOrEqual(d.Pos.Count, 2500, "the real ground: a few thousand at most");
                string line = $"torghatten {name}: rock {d.SFrom:0}…{d.STo:0} m, {d.Pos.Count} vertices, {d.Idx.Count / 3} triangles, {Torghatten.MeshBytes(d.Pos.Count, d.Idx.Count / 3) / 1024} KB";
                Assert.LessOrEqual(d.Pos.Count, Torghatten.VertexBudget, line);
                Assert.LessOrEqual(d.STo - d.SFrom, 2 * Torghatten.MaxReach + 0.01f, name);
                Assert.LessOrEqual(d.SFrom, Torghatten.SwMouth, name + ": the rock always holds the hole");
                Assert.GreaterOrEqual(d.STo, Torghatten.NeMouth, name);
                Debug.Log(line);
            }
        }

        [Test]
        public void TheShaderTwinCutsTheProfileOnly()
        {
            var cuts = new List<(Vector4 a, Vector4 b)>();
            Torghatten.CutPieces(-150, 140, p => (float2)(p - Origin), cuts);
            Assert.AreEqual(3, cuts.Count);
            Assert.Less(cuts[0].b.w, 0, "an arch entry (negative top)");
            Assert.AreEqual(Torghatten.HalfWidth, cuts[0].b.z, 1e-4f);
            for (float s = Torghatten.SwMouth + 10; s <= Torghatten.NeMouth - 10; s += 10)
            {
                float f = Torghatten.FloorAt(s) + Torghatten.Base;
                Assert.IsTrue(Cut(cuts, World(s, 0, f + 1f)), "low on the axis");
                Assert.IsTrue(Cut(cuts, World(s, 0, f + Torghatten.Height - 0.5f)), "under the crown");
                Assert.IsFalse(Cut(cuts, World(s, 0, f + Torghatten.Height + 0.5f)), "over the crown");
                Assert.IsFalse(Cut(cuts, World(s, 0, f + 0.1f)), "the floor stays");
                Assert.IsTrue(Cut(cuts, World(s, 9.5f, f + 3f)), "by the wall's foot");
                Assert.IsFalse(Cut(cuts, World(s, 9.5f, f + 30f)), "the roof's corner is rock");
                Assert.IsFalse(Cut(cuts, World(s, 10.5f, f + 3f)), "beside the wall");
            }
            // The forecourts are wider.
            Assert.IsTrue(Cut(cuts, World(Torghatten.SwMouth - 20, 12.5f, Torghatten.FloorSW + Torghatten.Base + 3f)));
            Assert.IsFalse(Cut(cuts, World(Torghatten.SwMouth + 40, 12.5f, Torghatten.FloorAt(Torghatten.SwMouth + 40) + Torghatten.Base + 3f)));
            Assert.IsFalse(Cut(cuts, World(-160, 0, 130f)), "beyond the rock's end");
        }

        [Test]
        public void TheClipMarginIsSmallNearAndOpenFar()
        {
            Assert.AreEqual(1.5f, Torghatten.ClipMargin(0), 1e-4f, "near the camera: 1.5 m");
            foreach (float cell in new[] { 4f, 8f, 16f, 32f, 64f, 128f })
            {
                float d = 16 * cell + 1;   // just inside that ring
                Assert.AreEqual(cell, Torghatten.RingCell(d), 1e-3f, $"ring at {d} m");
                float m = Torghatten.ClipMargin(d);
                if (cell <= 8) Assert.LessOrEqual(m, 1.5f + 0.35f * cell, $"{cell} m ring: rock fins over the drawn ground stay small");
                else Assert.Greater(m, Torghatten.Flare * (Torghatten.Base + Torghatten.Height) + 100f, $"{cell} m ring: the whole tube is drawn");
            }
        }

        /// <summary>The coarse tile's ground: the DTM sampled every 8 m on the UTM grid, bilinear (TerrainTile.SampleBase).</summary>
        static Func<double2, float> Base8(Func<double2, float> dtm) => p =>
        {
            double fx = p.x / 8, fy = p.y / 8, cx = math.floor(fx), cy = math.floor(fy);
            float u = (float)(fx - cx), v = (float)(fy - cy);
            float a = dtm(new double2(cx, cy) * 8), b = dtm(new double2(cx + 1, cy) * 8), c = dtm(new double2(cx, cy + 1) * 8), d = dtm(new double2(cx + 1, cy + 1) * 8);
            return math.lerp(math.lerp(a, b, u), math.lerp(c, d, u), v);
        };

        static float RingAt(double2 cam, double2 p)
        {
            float cl = 2;
            for (; cl < 128; cl *= 2) { var o = math.floor(cam / (2 * cl)) * 2 * cl; if (math.abs(p.x - o.x) <= 31 * cl && math.abs(p.y - o.y) <= 31 * cl) break; }
            return cl;
        }

        /// <summary>The clipmap's drawn ground seen from <paramref name="cam"/> (UTM): the finest ring whose square holds the point, its
        /// cell-grid triangles split along (i+1, j)–(i, j+1) over the coarse tile's ground (Clipmap.DrawnHeight, no road band).</summary>
        static float Drawn(Func<double2, float> base8, double2 cam, double2 p)
        {
            float cl = 2;
            for (; cl < 128; cl *= 2)
            {
                var o = math.floor(cam / (2 * cl)) * 2 * cl;
                if (math.abs(p.x - o.x) <= 31 * cl && math.abs(p.y - o.y) <= 31 * cl) break;
            }
            double fx = p.x / cl, fy = p.y / cl, ci = math.floor(fx), cj = math.floor(fy);
            float u = (float)(fx - ci), w = (float)(fy - cj);
            float A = base8(new double2(ci, cj) * cl), B = base8(new double2(ci + 1, cj) * cl), C = base8(new double2(ci, cj + 1) * cl), D = base8(new double2(ci + 1, cj + 1) * cl);
            return u + w <= 1 ? A + (B - A) * u + (C - A) * w : D + (C - D) * (1 - u) + (B - D) * (1 - w);
        }

        [Test]
        public void NoGapSeenFromTheRoadTheSeaOrTheMouth()
        {
            // The real ground (DTM fixture + the 1 m patch) as the clipmap draws it from each camera; a grid of rays over the mountain round
            // the hole. A gap: a ray that goes under the drawn ground where it is cut and comes up through its underside where it is not
            // cut, inside the real rock (under the natural ground), or stays under it. Poses: the SW road (900 m), the sea SW (1.45 km), the slope 400 m SW, the SW forecourt.
            var dtm = Grounds[3].g; var base8 = Base8(dtm);   // the game's ground since the 1 m DTM patch
            var d = Torghatten.BuildData(base8, Origin);
            var cuts = Cuts(d);
            var target = new float3((float2)(Torghatten.Centre - Origin), 150).xzy;
            foreach (var (name, e, n, y) in new[] { ("road_sw", 364325.34, 7255389.92, 6.5f), ("sea_sw", 363847.45, 7254886.27, 3f),
                                                     ("near_sw", 364592.32, 7255597.62, 24f), ("mouth_sw", 364751.42, 7255749.62, 110.8f) })
            {
                var camU = new double2(e, n);
                var cam = new float3((float)(e - Origin.x), y, (float)(n - Origin.y));
                float3 fwd = math.normalize(target - cam), right = math.normalize(math.cross(new float3(0, 1, 0), fwd)), up = math.cross(fwd, right);
                float th = math.tan(math.radians(7f));
                int gaps = 0, rockN = 0; var at = new List<string>();
                for (int j = 0; j < 24; j++)
                    for (int i = 0; i < 60; i++)
                    {
                        var dir = math.normalize(fwd + right * (2f * (i + 0.5f) / 60 - 1) * th * 2.5f + up * (1 - 2f * (j + 0.5f) / 24) * th);
                        float rock = float.PositiveInfinity;
                        foreach (var (t, drawn) in RockHits(d, cam, dir, 4000f, ringMargin: true)) if (drawn) { rock = t; break; }
                        bool below = false, under = false, entered = false; bool done = false; string where = "";
                        for (float t = 1; t < 3000 && !done; t += 0.5f)
                        {
                            if (t >= rock) { rockN++; done = true; break; }
                            var q = cam + dir * t; var qu = Origin + (double2)q.xz;
                            var (s, lat) = Frame(qu);
                            if (math.abs(s) > 330 || math.abs(lat) > 330) { if (entered && !below) done = true; continue; }
                            entered = true;
                            float g = Drawn(base8, camU, qu);
                            bool nb = q.y < g;
                            if (nb == below) continue;
                            bool cut = Cut(cuts, new float3(q.x, g, q.z));
                            if (!below && !cut) done = true;          // drawn ground
                            else {
                                   // Up through the drawn ground's underside where it is not cut: a gap if that is inside the real rock (under the
                                   // natural ground); over it the coarse ring only covered open air (a far ring smearing a cliff), and the look is true.
                                   if (below && !cut && !under && q.y < base8(qu)) { under = true; where = FormattableString.Invariant($" s {s:0.0} lat {lat:0.0} y {q.y:0.0} drawn {g:0.0} ring {RingAt(camU, qu)}"); } below = nb; }
                        }
                        if (under || (!done && below)) { gaps++; if (at.Count < 5) at.Add($"ray {i},{j}{where}"); }
                    }
                Assert.AreEqual(0, gaps, $"{name}: gaps " + string.Join(", ", at));
                Assert.Greater(rockN, 0, name + ": the rock is seen");
            }
        }

        [Test]
        public void TheOneMetreGroundHasTheCliffsWhereTheMouthsAre()
        {
            // The 1 m DTM patch (Kartverket, fetched 2026-12-18): the plateau over the hole, the floor's figures at the mouths' foot, the
            // cliffs between, and the patch counting fully round the hole.
            var patch = Patch();
            Assert.AreEqual(160, patch.N); Assert.AreEqual(4f, patch.Cell);
            float At(float s, float lat, out float w) { var q = Torghatten.Centre + (double2)(Torghatten.Axis * s + Torghatten.Left * lat); return patch.Sample(q.x, q.y, out w); }
            float top = At((Torghatten.SwMouth + Torghatten.NeMouth) / 2, 0, out float wc);
            Assert.AreEqual(1f, wc, 1e-4f, "the patch counts fully over the hole");
            Assert.That(top, Is.InRange(230f, 245f), "the plateau over the hole");
            Assert.AreEqual(Torghatten.FloorSW, At(Torghatten.SwMouth - 6, 0, out _), 3f, "the SW mouth's foot is its floor");
            Assert.AreEqual(Torghatten.FloorNE, At(Torghatten.NeMouth + 4, 3, out _), 4f, "the NE mouth's foot is its floor");
            Assert.Greater(At(Torghatten.SwMouth + 6, 0, out _) - At(Torghatten.SwMouth - 6, 0, out _), 60f, "a cliff at the SW mouth");
            Assert.Greater(At(Torghatten.NeMouth - 16, -3, out _) - At(Torghatten.NeMouth + 4, -3, out _), 50f, "a cliff at the NE mouth");
            Assert.IsTrue(float.IsNaN(patch.Sample(Torghatten.Centre.x + 400, Torghatten.Centre.y, out float wo)) && wo == 0, "nothing outside");
        }

        [Test]
        public void TheCoarseTilesTakeTheOneMetreGroundAndStillMeet()
        {
            // OverrideGround on the two coarse tiles the patch spans (it crosses the north edge of the hole's tile): inside it the tile has
            // the patch's ground, outside it is untouched, and the shared edge has the same heights on both sides (no step before the stitch).
            var patch = Patch();
            const int n = TileScheduler.Samples; const float cell = TileScheduler.CoarseCell;
            var home = TileKey.At(TileKind.Coarse, new Utm33(Torghatten.Centre.x, Torghatten.Centre.y));
            var north = new TileKey(TileKind.Coarse, home.I, home.J + 1);
            var a = new Unity.Collections.NativeArray<float>(n * n, Unity.Collections.Allocator.Temp);
            var b = new Unity.Collections.NativeArray<float>(n * n, Unity.Collections.Allocator.Temp);
            try
            {
                for (int i = 0; i < n * n; i++) { a[i] = 50f; b[i] = 50f; }
                Assert.Greater(Torghatten.OverrideGround(home.Origin, cell, n, a, patch), 3000);
                Assert.Greater(Torghatten.OverrideGround(north.Origin, cell, n, b, patch), 100);
                for (int c = 0; c < n; c++) Assert.AreEqual(a[(n - 1) * n + c], b[c], 1e-3f, $"shared edge sample {c}");
                int r = (int)math.round((Torghatten.Centre.y - home.Origin.N) / cell), cc = (int)math.round((Torghatten.Centre.x - home.Origin.E) / cell);
                Assert.Greater(a[r * n + cc], 230f, "over the hole: the plateau");
                Assert.AreEqual(50f, a[0], 1e-4f, "far from the patch: untouched");
                var empty = new Unity.Collections.NativeArray<float>(n * n, Unity.Collections.Allocator.Temp);
                Assert.AreEqual(0, Torghatten.OverrideGround(new TileKey(TileKind.Coarse, home.I + 2, home.J).Origin, cell, n, empty, patch), "a tile it does not reach");
                empty.Dispose();
            }
            finally { a.Dispose(); b.Dispose(); }
        }

        [Test]
        public void TheTileThatHoldsTheCentreBuildsItOnce()
        {
            FloatingOrigin.Set(new Utm33(0, 0));
            LandmarkSpec spec = null;
            foreach (var s in LandmarkTable.All) if (s.Slug == "torghatten") spec = s;
            Assert.IsNotNull(spec);
            Assert.AreEqual(LandmarkShape.Arch, spec.Shape);
            Assert.IsTrue(spec.NoCollider, "the car cannot reach the hole");
            var home = TileKey.At(TileKind.Coarse, new Utm33(spec.Anchor.x, spec.Anchor.y));
            Assert.AreEqual(Origin.x, home.Origin.E, 0.01, "the tests' origin is the home tile's corner");
            Assert.AreEqual(Origin.y, home.Origin.N, 0.01);
            var g = Grounds[0].g;
            int built = 0;
            foreach (var key in new[] { home, new TileKey(TileKind.Coarse, home.I + 1, home.J), new TileKey(TileKind.Coarse, home.I, home.J + 1) })
            {
                var set = Buildings.Build(new Features(), key, p => g(new double2(p.E, p.N)), _ => 0f, null);
                try
                {
                    foreach (var p in set.Landmarks)
                        if (p.Arch != null)
                        {
                            built++;
                            Assert.AreEqual(home, key);
                            Assert.AreEqual(p.Arch.Vertices, p.Lods[0].vertexCount);
                            Assert.LessOrEqual(p.Arch.Vertices, Torghatten.VertexBudget);
                        }
                    Assert.AreEqual(0, set.ColliderMeshes.Count, "no collider");
                }
                finally { set.DestroyMeshes(); foreach (var p in set.Landmarks) foreach (var m in p.Lods) if (m != null) UnityEngine.Object.DestroyImmediate(m); }
            }
            Assert.AreEqual(1, built);
        }
    }
}
