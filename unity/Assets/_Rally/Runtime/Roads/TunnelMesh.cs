using System;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Roads
{
    /// <summary>
    /// The visible tunnels of a tile's runs (<see cref="Tunnels"/>): per tube segment the inside — a floor strip from the
    /// ribbon's shoulder to the wall, the walls (<see cref="RoadConstants.TunnelWall"/>) and an elliptic roof arch — and the
    /// outside of the shell (seen where the rock over it is thin and the terrain is cut away: TileWorld.UpdateTunnelHoles), lamps
    /// on the crown every <see cref="LampSpacing"/> m, and at each portal a 2.5 m concrete collar with a portal face. An avalanche
    /// gallery gets a flat roof on a wall on the mountain side and pillars on the valley side. One vertex-coloured mesh for the
    /// Rally/Tunnel shader (alpha: how far inside, <see cref="Tunnels.InsideWeight"/>; 1 = lamp), in metres relative to the tile
    /// origin, and a collider mesh of the solid parts (walls, portal faces, gallery wall and pillars) for layer Buildings.
    /// The road surface inside is the ordinary ribbon (RibbonMesh), lit by the lamps through its UV1.y.
    /// </summary>
    public static class TunnelMesh
    {
        /// <summary>UV0.x of the galleries: no ground is that high.</summary>
        public const float NeverHidden = 1e6f;
        /// <summary>How far (m) each tube piece is drawn past its ends, so pieces meeting at a cut overlap instead of leaving a crack.</summary>
        public const float SeamOverlap = 0.04f;
        /// <summary>
        /// The mouth: tube pieces with an end this close to a portal (along the tubes, <see cref="RoadSample.Depth"/>), the collars and
        /// the portal faces are never hidden above the ground (UV0.x = <see cref="NeverHidden"/>). TileWorld cuts the terrain open over
        /// the same pieces (PortalHoleIn, also 12 m; a test holds them equal), so where a portal opens on gentle ground (the DTM at road
        /// level, the crown 6.5 m over it: Steinbergtunnelen's Ila mouth 2026-12-12) the clip left neither terrain nor tube — an open
        /// trench with two slabs of portal face below the ground line. Now the concrete collar and face stand there, as a
        /// cut-and-cover portal does. Deeper in, a tube over the ground stays hidden (a shallow tunnel under a street, 2026-12-06).
        /// </summary>
        public const float MouthOpen = 12f;
        /// <summary>
        /// A portal's room reaches this far out over its approach road (<see cref="Rooms"/>; TileWorld.PortalHoleOut, also 8 m, cuts the
        /// terrain there): at Steinbergtunnelen the out-tube runs 5 m past the in-tube's portal, and its wall stood on the in-road.
        /// </summary>
        public const float MouthOut = 8f;
        /// <summary>A wall cut by another tube's room to less than this (m) is not built.</summary>
        public const float MinWall = 0.6f;
        public const float LampSpacing = 24f, CollarLength = 2.5f, FaceWidth = 2.5f, FaceAbove = 1.5f, PillarSpacing = 6f;
        /// <summary>A box's portal frame ends this far over its inside: the slab and a low parapet, a hand over the road it carries.</summary>
        public const float BoxFaceAbove = 0.8f;
        const int ArchSteps = 10, RoofSteps = 6;
        /// <summary>The tube's own floor lies this far (m) under the road's edge: the ribbon reaches to the walls (RibbonMesh), so it is only what is under it.</summary>
        const float FloorUnder = 0.1f;
        /// <summary>A face is cut away where it is more than this (m) inside another tube: a hair of overlap where two walls part, never a slit.</summary>
        public const float CutInside = 0.02f;
        /// <summary>A cap asks which tubes go on this far (m) past it: more than CutInside, little enough that a wall that opens out has hardly moved.</summary>
        const float CapProbe = 0.05f;
        static readonly Color32 Shotcrete = new Color32(0x86, 0x84, 0x7e, 255), ArchColour = new Color32(0x6e, 0x6c, 0x68, 255),
            FloorStrip = new Color32(0x5c, 0x5a, 0x56, 255), Lamp = new Color32(0xff, 0xec, 0xc4, 255),
            // Alpha 0: lit like the world outside. Rally/Tunnel draws alpha 1 as a glowing lamp, and until 2026-12-06 the shell's
            // outside, the portal faces and the galleries were drawn that way (a flat, bright block over a shallow tunnel).
            Concrete = new Color32(0x74, 0x72, 0x6d, 0), Gallery = new Color32(0x62, 0x60, 0x5c, 0);

        /// <summary>A tube's cross-section at one sample: the walls <see cref="L"/> m to the left and <see cref="R"/> to the right of the centre line, each at the tube's
        /// own half width <see cref="W"/> or nearer, at the wall it shares with the next tube (<see cref="TubeWalls"/>).</summary>
        internal struct Section
        {
            public LaneSpec Lanes; public float W, L, R;
            public Section(in LaneSpec lanes, float2 walls) { Lanes = lanes; W = RoadConstants.TunnelHalf(lanes.Half, lanes.Tube); L = math.min(W, walls.x); R = math.min(W, walls.y); }
            public bool Box => Lanes.Tube.Box;
            /// <summary>The same seen the other way along the road.</summary>
            public Section Turned() { var c = this; (c.L, c.R) = (R, L); return c; }
            /// <summary>The wall on the side of a lateral offset (right positive, as the profile's).</summary>
            public float Side(float x) => x >= 0 ? R : L;
            /// <summary>The outside of the shell on that side: half the wall it shares with the next tube.</summary>
            public float Outside(float x) => Side(x) + (Side(x) < W - 0.01f ? TubeWalls.HalfWall : RoadConstants.TunnelWallThick);
        }

        /// <summary>
        /// The tube's inside cross-section, from the centre of the floor over the right wall, the arch and the left wall back to the centre: (lateral,
        /// height above the graded road). The floor runs under the ribbon, so nothing shows through it.
        /// </summary>
        static List<float2> Profile(in Section c)
        {
            float fl = RoadConstants.RoadLift + RoadConstants.CarveLift - FloorUnder;
            var p = new List<float2> { new float2(0, fl), new float2(c.R, fl) };
            // A box's wall in two: the part a car can hit, and a strip under the roof that stays where another tube's room opens the part below.
            if (c.Box) p.Add(new float2(c.R, RoadConstants.TunnelWall));
            Roof(p, c, false, 0f);
            if (c.Box) p.Add(new float2(-c.L, RoadConstants.TunnelWall));
            p.Add(new float2(-c.L, fl)); p.Add(new float2(0, fl));
            return p;
        }

        /// <summary>The inward normal (lateral, up) of the face from <paramref name="u"/> to <paramref name="v"/> of an inside cross-section at one of the two:
        /// the arch's own there, so the tube is shaded round, not in <see cref="ArchSteps"/> flat strips.</summary>
        static float2 Inward(float2 u, float2 v, float2 at, in Section c)
        {
            if (u.y < RoadConstants.TunnelWall - 1f && v.y < RoadConstants.TunnelWall - 1f) return new float2(0, 1);
            if (math.abs(u.x - v.x) < 1e-3f) return new float2(-math.sign(u.x), 0);
            if (c.Box) return new float2(0, -1);
            float a = c.Side(at.x), b = RoadConstants.TunnelArch * c.W;
            return -math.normalizesafe(new float2(at.x / (a * a), math.max(0f, at.y - RoadConstants.TunnelWall) / (b * b)), new float2(0, 1));
        }

        /// <summary>Light sprayed concrete on the walls, darker up the arch: a soft change, no line.</summary>
        static Color32 Inside(float2 at, in Section c) => Color32.Lerp(Shotcrete, ArchColour, c.Box ? 0f : math.smoothstep(0f, 0.75f, (at.y - RoadConstants.TunnelWall) / (RoadConstants.TunnelArch * c.W)));

        /// <summary>From the right wall's top to the left one's, of the inside or the shell's <paramref name="outside"/>: an elliptic arch springing at the walls' height, or a
        /// box's flat roof (in <see cref="RoofSteps"/> pieces: another tube's room may take a part of it away); <paramref name="thick"/> m over the inside.</summary>
        static void Roof(List<float2> p, in Section c, bool outside, float thick)
        {
            if (c.Box)
            {
                for (int k = 0; k <= RoofSteps; k++) p.Add(new float2(math.lerp(outside ? c.Outside(1) : c.R, -(outside ? c.Outside(-1) : c.L), (float)k / RoofSteps), c.Lanes.Tube.Roof + thick));
                return;
            }
            for (int k = 0; k <= ArchSteps; k++)
            {
                math.sincos(math.PI * k / ArchSteps, out float sn, out float cs);
                p.Add(new float2((outside ? c.Outside(cs) : c.Side(cs)) * cs, RoadConstants.TunnelWall + (RoadConstants.TunnelArch * c.W + thick) * sn));
            }
        }

        /// <summary>A flat face that looks along <paramref name="outward"/> (a portal's frame).</summary>
        static Patch Flat(float3 a, float3 bb, float3 c, float3 d, float3 outward, Color32 col)
        {
            float3 n = math.normalizesafe(math.cross(bb - a, c - a)); if (math.lengthsq(n) < 0.5f) n = math.normalizesafe(math.cross(c - a, d - a), math.normalizesafe(outward, new float3(0, 1, 0)));   // (as BridgeMesh.Buf.Quad)
            if (math.dot(n, outward) < 0) n = -n;
            return new Patch { A = a, B = bb, C = c, D = d, Na = n, Nb = n, Nc = n, Nd = n, Ca = col, Cb = col, Cc = col, Cd = col, RoadA = float.PositiveInfinity, RoadD = float.PositiveInfinity };
        }

        /// <summary>One face of a tube: A, B on one cross-section, D, C on the next, with the surface's own normals.</summary>
        struct Patch
        {
            public float3 A, B, C, D, Na, Nb, Nc, Nd; public Color32 Ca, Cb, Cc, Cd;
            /// <summary>The graded road at the two cross-sections (a roof ends under another tube's floor: <see cref="TubeRooms.UnderFloor"/>).</summary>
            public float RoadA, RoadD;

            public float3 At(float2 q) => math.lerp(math.lerp(A, B, q.x), math.lerp(D, C, q.x), q.y);
            BridgeMesh.Vertex Vertex(float2 q, float3 pos) => new BridgeMesh.Vertex { Pos = pos, Normal = math.normalizesafe(math.lerp(math.lerp(Na, Nb, q.x), math.lerp(Nd, Nc, q.x), q.y), new float3(0, 1, 0)),
                Color = Color32.Lerp(Color32.Lerp(Ca, Cb, q.x), Color32.Lerp(Cd, Cc, q.x), q.y) };
            bool Flipped { get { var n = math.cross(B - A, C - A) + math.cross(C - A, D - A); return math.dot(n, Na + Nb + Nc + Nd) < 0; } }

            public void Whole(BridgeMesh.Buf b)
            {
                int k = b.V.Count; bool flip = Flipped;
                b.V.Add(Vertex(new float2(0, 0), A)); b.V.Add(Vertex(new float2(1, 0), B)); b.V.Add(Vertex(new float2(1, 1), C)); b.V.Add(Vertex(new float2(0, 1), D));
                b.I.Add(k); b.I.Add(flip ? k + 2 : k + 1); b.I.Add(flip ? k + 1 : k + 2); b.I.Add(k); b.I.Add(flip ? k + 3 : k + 2); b.I.Add(flip ? k + 2 : k + 3);
            }

            /// <summary>
            /// The part of the face outside the other tubes' rooms (<paramref name="ledge"/>: the part inside them), cut along the line where they meet; asked
            /// every <paramref name="cell"/> m, a coarse one's double along the tube (a nose is 40 cm wide), or once where the whole face lies further from any wall than it is big.
            /// </summary>
            public void Cut(BridgeMesh.Buf b, TubeRooms rooms, in TubeRooms.Self self, bool ledge, float3 probe, float cell = 0.7f)
            {
                if (!rooms.Above)
                {
                    // The depth changes at most 2 m a metre (the arch near its spring), but for the jump where a wall between two tubes begins.
                    float3 p = At(new float2(0.5f, 0.5f)); float r = math.sqrt(math.max(math.max(math.distancesq(p, A), math.distancesq(p, B)), math.max(math.distancesq(p, C), math.distancesq(p, D))));
                    float far = rooms.Depth(p + probe, self) - CutInside;
                    if (math.abs(far) > 2f * r + rooms.Jump) { if (far > 0f == ledge) Whole(b); return; }
                }
                int nu = math.clamp((int)math.ceil(math.max(math.distance(A, B), math.distance(D, C)) / cell), 1, 24), nv = math.clamp((int)math.ceil(math.max(math.distance(A, D), math.distance(B, C)) / math.max(cell, cell * cell * 2.5f)), 1, 24);
                int points = (nu + 1) * (nv + 1), kept = 0; bool low = false;
                if (scratchPos.Length < points) { scratchPos = new float3[points]; scratchKeep = new bool[points]; }
                var pos = scratchPos; var keep = scratchKeep;
                for (int v = 0; v <= nv; v++)
                    for (int u = 0; u <= nu; u++)
                    {
                        int k = v * (nu + 1) + u; var q = new float2((float)u / nu, (float)v / nv);
                        pos[k] = Placed(rooms, self, q, ledge, ref low);
                        if (keep[k] = rooms.Depth(pos[k] + probe, self) > CutInside == ledge) kept++;
                    }
                if (kept == 0) return;
                if (kept == points && !low) { Whole(b); return; }
                bool flip = Flipped, dropped = false;
                for (int u = 0; u < nu; u++)
                {
                    int from = -1;   // whole cells one after the other along the tube are one quad
                    for (int v = 0; v <= nv; v++)
                    {
                        int c0 = v * (nu + 1) + u; bool whole = v < nv && !low && keep[c0] && keep[c0 + 1] && keep[c0 + nu + 1] && keep[c0 + nu + 2];
                        if (whole) { if (from < 0) from = v; continue; }
                        if (from >= 0)
                        {
                            for (int e = 0; e < 4; e++) { int i = u + (e == 1 || e == 2 ? 1 : 0), j = e >= 2 ? v : from; ring[e] = new float2((float)i / nu, (float)j / nv); at[e] = pos[j * (nu + 1) + i]; }
                            Fan(b, 4, flip); from = -1;
                        }
                        if (v == nv) break;
                        int n = 0;
                        for (int e = 0; e < 4; e++)
                        {
                            int2 i = new int2(u + (e == 1 || e == 2 ? 1 : 0), v + (e >= 2 ? 1 : 0)), j = new int2(u + (e <= 1 ? 1 : 0), v + (e == 1 || e == 2 ? 1 : 0));
                            int ki = i.y * (nu + 1) + i.x, kj = j.y * (nu + 1) + j.x;
                            float2 qi = new float2((float)i.x / nu, (float)i.y / nv), qj = new float2((float)j.x / nu, (float)j.y / nv);
                            if (keep[ki]) { ring[n] = qi; at[n++] = pos[ki]; }
                            if (keep[ki] == keep[kj]) continue;
                            float2 lo = keep[ki] ? qi : qj, hi = keep[ki] ? qj : qi;   // lo on the kept side
                            for (int h = 0; h < 6; h++) { var mid = (lo + hi) / 2; if (rooms.Depth(Placed(rooms, self, mid, ledge, ref dropped) + probe, self) > CutInside == ledge) lo = mid; else hi = mid; }
                            ring[n] = lo; at[n++] = Placed(rooms, self, lo, ledge, ref dropped);
                        }
                        if (n >= 3) Fan(b, n, flip);
                    }
                }
            }

            // Scratch of the one face being cut (tile meshes are built on the main thread, a face at a time).
            static float3[] scratchPos = new float3[64]; static bool[] scratchKeep = new bool[64];
            static readonly float2[] ring = new float2[8]; static readonly float3[] at = new float3[8];

            void Fan(BridgeMesh.Buf b, int n, bool flip)
            {
                int k0 = b.V.Count;
                for (int k = 0; k < n; k++) b.V.Add(Vertex(ring[k], at[k]));
                for (int k = 1; k + 1 < n; k++) { b.I.Add(k0); b.I.Add(k0 + (flip ? k + 1 : k)); b.I.Add(k0 + (flip ? k : k + 1)); }
            }

            float3 Placed(TubeRooms rooms, in TubeRooms.Self self, float2 q, bool ledge, ref bool low)
            {
                var p = At(q);
                if (ledge || !rooms.Above) return p;
                float y = rooms.UnderFloor(p, self.Line, math.lerp(RoadA, RoadD, q.y)); low |= y < p.y; p.y = y;
                return p;
            }
        }

        static Color32 WithAlpha(Color32 c, float a) { c.a = (byte)math.round(math.saturate(a) * 255); return c; }

        /// <summary>
        /// One piece of tube between two cross-sections (centre <paramref name="pa"/>/<paramref name="pb"/> on the graded road,
        /// left normals <paramref name="na"/>/<paramref name="nb"/>): inside faces with alpha <paramref name="wa"/>/<paramref name="wb"/>,
        /// the shell's outside, and two wall boxes in <paramref name="solid"/>.
        /// </summary>
        static void Tube(BridgeMesh.Buf draw, BridgeMesh.Buf solid, Section la, Section lb, float3 pa, float3 pb, float3 na, float3 nb, float wa, float wb, TubeRooms rooms, TubeRooms.Self self, Func<float3, bool> hide, bool shell = true, Func<float3, bool> onRoad = null)
        {
            float th = RoadConstants.TunnelWallThick;
            var prof = Profile(la); var profB = Profile(lb);
            float Wall1(in Section c, int side) => side > 0 ? c.L : c.R;   // side: +1 left (along the normals), −1 right
            float3 up = new float3(0, 1, 0);
            // Each piece reaches SeamOverlap past its ends: two pieces meeting at a run or tile cut left a hairline crack the sky showed
            // through (Mosoddentunnelen 2026-12-16).
            var along = math.normalizesafe(pb - pa) * SeamOverlap; pa -= along; pb += along;
            // Another tube within reach: every face is cut where it runs into that one's room (one open room where tubes part or meet).
            bool near = rooms != null && rooms.Near(pa, pb, la, lb, self);
            float3 lift = up * (RoadConstants.RoadLift + 1f);
            bool At(int side, float f, float beyond) => hide != null && hide(math.lerp(pa + na * side * (Wall1(la, side) + beyond), pb + nb * side * (Wall1(lb, side) + beyond), f) + lift);
            // A wall standing inside another tube (two tubes diverging at a split, Steinbergtunnelen 2026-12-12) is not there (false);
            // one that leaves the other tube along the piece is built from where it leaves (the crossing found by bisection): f0..f1 of the piece.
            bool Wall(int side, out float f0, out float f1)
            {
                f0 = 0f; f1 = 1f;
                bool inA = At(side, 0f, 0f), inB = At(side, 1f, 0f);
                if (inA && inB) return false;
                if (inA == inB) return true;
                float lo = 0f, hi = 1f;   // lo on the side of A's state, hi on B's
                for (int k = 0; k < 10; k++) { float mid = (lo + hi) / 2; if (At(side, mid, 0f) == inA) lo = mid; else hi = mid; }
                if (inA) f0 = hi; else f1 = lo;
                return true;
            }
            void Face(float2 u, float2 v, float2 ub, float2 vb, float2 nu, float2 nv, float2 nub, float2 nvb, Color32 cu, Color32 cv, bool cut, bool ledge = false)
            {
                float3 N(float3 n, float2 q) => math.normalizesafe(n * -q.x) * math.abs(q.x) + up * q.y;
                var f = new Patch
                {
                    A = pa + na * -u.x + up * u.y, B = pa + na * -v.x + up * v.y, C = pb + nb * -vb.x + up * vb.y, D = pb + nb * -ub.x + up * ub.y,
                    Na = N(na, nu), Nb = N(na, nv), Nc = N(nb, nvb), Nd = N(nb, nub), Ca = WithAlpha(cu, wa), Cb = WithAlpha(cv, wa), Cc = WithAlpha(cv, wb), Cd = WithAlpha(cu, wb), RoadA = pa.y, RoadD = pb.y,
                };
                if (onRoad != null && onRoad(f.A) && onRoad(f.B) && onRoad(f.C) && onRoad(f.D)) return;
                if (cut) f.Cut(draw, rooms, self, ledge, default); else f.Whole(draw);
            }
            for (int j = 0; j + 1 < prof.Count; j++)
            {
                float2 u = prof[j], v = prof[j + 1], ub = profB[j], vb = profB[j + 1];
                bool floor = j == 0 || j == prof.Count - 2;
                Face(u, v, ub, vb, Inward(u, v, u, la), Inward(u, v, v, la), Inward(ub, vb, ub, lb), Inward(ub, vb, vb, lb), floor ? FloorStrip : Inside(u, la), floor ? FloorStrip : Inside(v, la), near && !floor);
                // Where this road lies higher than the other tube's in one room, its edge is closed down to that floor.
                if (near && floor)
                {
                    float2 e = j == 0 ? v : u, eb = j == 0 ? vb : ub, down = new float2(0, TubeRooms.RoadAbove), o = new float2(math.sign(e.x), 0);
                    Face(e, e - down, eb, eb - down, o, o, o, o, Shotcrete, Shotcrete, true, true);
                }
            }
            // The shell's outside: walls from a metre and a half down and the arch, WallThick out. Lit by the same inside weight as the
            // inside: where the tube narrows (a width change, a new run) the narrower tube's outside faces the wider tube's inside,
            // and with alpha 0 it showed there as a sky-lit ring deep in the tunnel (Hagantunnelen 2026-12-09). Seen from outside
            // only at the mouths (TileWorld.UpdateTunnelHoles, _GroundClip), where the weight is near 0; deep in the rock nobody does, and it is not built.
            List<float2> Shell(in Section c)
            {
                var p = new List<float2> { new float2(c.Outside(1), RoadConstants.RoadLift - 1.5f) };
                Roof(p, c, true, RoadConstants.TunnelRoofThick(c.Lanes.Tube));
                p.Add(new float2(-c.Outside(-1), RoadConstants.RoadLift - 1.5f));
                return p;
            }
            var outer = Shell(la); var outerB = Shell(lb);
            for (int j = 0; shell && j + 1 < outer.Count; j++)
            {
                float2 u = outer[j], v = outer[j + 1], ub = outerB[j], vb = outerB[j + 1];
                Face(u, v, ub, vb, -Inward(u, v, u, la), -Inward(u, v, v, la), -Inward(ub, vb, ub, lb), -Inward(ub, vb, vb, lb), Concrete, Concrete, near);
            }
            // Solid walls for the car: from half a metre under the floor to above a car's roof, the wall's thickness.
            float3 m = (pa + pb) / 2, dir = pb - pa;
            float len = math.length(dir.xz);
            if (len < 1e-3f) return;
            float2 t2 = dir.xz / len;
            float3 n = math.normalizesafe(na + nb);
            float y0 = m.y + RoadConstants.RoadLift - 0.5f, y1 = m.y + RoadConstants.TunnelWall;
            for (int side = -1; side <= 1; side += 2)
            {
                if (!Wall(side, out float f0, out float f1)) continue;
                float Wa = Wall1(la, side), Wb = Wall1(lb, side);
                if ((f1 - f0) * len < MinWall && f1 - f0 < 1f) continue;   // the last bit of a wall at a split's nose
                float ea = f0 > 0f ? 0f : 0.3f, eb = f1 < 1f ? 0f : 0.3f;   // the overlap with the next piece only at an uncut end
                float s0 = f0 * len - ea, s1 = f1 * len + eb;
                // Between two tubes nearer than a wall is thick, either one's wall reached into the other's lane: a thin one there.
                float thick = Wa < la.W || Wb < lb.W || At(side, f0, th) || At(side, (f0 + f1) / 2, th) || At(side, f1, th) ? 0.1f : th;
                float mid = (s0 + s1) / 2, top = y1;
                if (near) foreach (float f in new[] { f0, f1 }) { var q = math.lerp(pa + na * side * Wa, pb + nb * side * Wb, f); top = math.min(top, rooms.UnderFloor(q + up * RoadConstants.TunnelWall, self.Line, q.y)); }
                var c = m + n * side * (math.lerp(Wa, Wb, mid / len) + thick / 2) + new float3(t2.x, 0, t2.y) * (mid - len / 2);
                var along2 = Wa == Wb ? t2 : math.normalize(t2 + n.xz * side * ((Wb - Wa) / len));
                solid.Box(new float3(c.x, (y0 + top) / 2, c.z), along2, (s1 - s0) / 2, thick / 2, (top - y0) / 2, Concrete, Concrete);
            }
        }

        /// <summary>
        /// The tube pieces of a tile's runs (and each portal's collar), to ask whether a point is inside another run's tube
        /// (<see cref="Inside"/>). Where two tubes overlap — a carriageway splitting in two inside the mountain, the two one-way
        /// tubes diverging to their portals (Steinbergtunnelen, Trondheim 2026-12-12: 7 m apart at the portals, 9 m wide each) —
        /// each tube's wall, arch and portal face inside the other were drawn across the other's lane and stood in it as solid
        /// walls: the mouth was blocked. Their union is one room: a face of one tube with every corner inside the other is left out.
        /// </summary>
        public sealed class TubeRooms
        {
            const float Cell = 16f;
            /// <summary>The run asking, and the runs it goes on as at its two ends (−1: none): one tube with it, not another one.</summary>
            public struct Self { public int Line, Before, After; }
            /// <summary>A point this close to another tube's inside surface counts as on it, not in it (the same tube's runs meet end to end).</summary>
            public const float Margin = 0.1f;
            /// <summary>How far under another tube's floor a point still counts as in it (the shell's outside reaches 1.5 m down).</summary>
            public const float Below = 2.5f;
            // In blocks, as the pieces below: at Oslo's 11 000 pieces the list and the array were over a megabyte each in one piece, and the web heap grew by 64 to 80 MB in a frame to find room for
            // one of them (drives into central Oslo, 2026-12-28).
            readonly ChunkList<(float3 a, float3 b, Section sa, Section sb, int line)> segs = new ChunkList<(float3 a, float3 b, Section sa, Section sb, int line)>();
            readonly Dictionary<long, List<int>> cells = new Dictionary<long, List<int>>();
            /// <summary>Per piece: where it goes on at its first point and at its last one, the normal of the plane between the two, into this piece (zero: an open end).</summary>
            readonly ChunkList<(float2 before, float2 after)> joints = new ChunkList<(float2 before, float2 after)>();
            /// <summary>The pieces as <see cref="Depth"/> reads them: worked out once and read in place, it is asked a million times in Oslo.</summary>
            struct Piece { public float2 A, B, Dir, Before, After; public float Len, Y, Climb, L, LClimb, R, RClimb, Widest, ArchA, ArchClimb, Roof; public int Line; public bool OpenA, OpenB; }
            readonly ChunkList<Piece> pieces = new ChunkList<Piece>();
            /// <summary>The pieces <see cref="Near"/> found last: all that <see cref="Depth"/> and <see cref="UnderFloor"/> ask while a piece is cut (null: by place).</summary>
            List<int> found;
            /// <summary>Of those: does one lie over the piece (its roof then ends under that road); how much a wall between two tubes moves in where it begins.</summary>
            internal bool Above = true; internal float Jump;
            List<int> At(float3 q) => found ?? (cells.TryGetValue(CellKey((int)math.floor(q.x / Cell), (int)math.floor(q.z / Cell)), out var l) ? l : None);
            static readonly List<int> None = new List<int>();
            static long CellKey(int x, int z) => ((long)x << 32) ^ (uint)z;

            public int Count => segs.Count;

            /// <summary>Once every piece is in: which ends go on in another piece, each the straightest one from the other, within 45° (as <see cref="Onward"/>), and the
            /// plane between the two.</summary>
            public void Join()
            {
                var at = new Dictionary<int3, List<float2>>();   // the ways into the tubes from each end point
                int3 Key(float3 p) => (int3)math.round(p * new float3(50, 5, 50));
                void End(float3 p, float3 q) { var k = Key(p); if (!at.TryGetValue(k, out var l)) at[k] = l = new List<float2>(2); l.Add(math.normalizesafe((q - p).xz)); }
                for (int k = 0; k < segs.Count; k++) { var (a, b, _, _, _) = segs[k]; End(a, b); End(b, a); }
                float2 Straightest(float3 p, float2 back)
                {
                    var best = float2.zero; float top = 0.7f;
                    foreach (var d in at[Key(p)]) { float c = -math.dot(d, back); if (c > top) { top = c; best = d; } }
                    return best;
                }
                // The normal of the plane between a piece that lies along back from p and the one it goes on in, towards the first.
                float2 Plane(float3 p, float2 back)
                {
                    var on = Straightest(p, back);
                    return math.all(on == 0f) || math.distancesq(Straightest(p, on), back) > 1e-6f ? float2.zero : math.normalizesafe(back - on);
                }
                joints.Free();
                for (int k = 0; k < segs.Count; k++) { var (a, b, _, _, _) = segs[k]; var d = math.normalizesafe((b - a).xz); joints.Add((Plane(a, d), Plane(b, -d))); }
                pieces.Free();
                for (int k = 0; k < segs.Count; k++)
                {
                    var (a, b, sa, sb, ln) = segs[k]; float len = math.max(1e-3f, math.distance(a.xz, b.xz));
                    pieces.Add(new Piece
                    {
                        A = a.xz, B = b.xz, Dir = (b - a).xz / len, Before = joints[k].before, After = joints[k].after, OpenA = math.all(joints[k].before == 0f), OpenB = math.all(joints[k].after == 0f), Len = len, Line = ln,
                        Y = a.y, Climb = (b.y - a.y) / len, L = sa.L, LClimb = (sb.L - sa.L) / len, R = sa.R, RClimb = (sb.R - sa.R) / len, Widest = math.max(sa.W, sb.W),
                        ArchA = RoadConstants.TunnelArch * sa.W, ArchClimb = RoadConstants.TunnelArch * (sb.W - sa.W) / len, Roof = sa.Box ? sa.Lanes.Tube.Roof : 0f,
                    });
                }
            }

            /// <summary>
            /// How far (m) <paramref name="q"/> is inside the open room of the tubes of other runs, from the nearest wall, roof or road of the one it is deepest
            /// in, as they are drawn. Under another tube's road is not in its room.
            /// </summary>
            public float Depth(float3 q, in Self self)
            {
                float best = -99f; float2 at = q.xz; var ask = At(q);
                for (int n = 0; n < ask.Count; n++)
                {
                    ref readonly var p = ref pieces.Ref(ask[n]);
                    if (p.Line == self.Line || p.Line == self.Before || p.Line == self.After) continue;
                    float2 o = at - p.A; float left = o.y * p.Dir.x - o.x * p.Dir.y, lat = math.abs(left);
                    if (p.Widest - lat <= best) continue;
                    float along = math.dot(o, p.Dir), d = 99f;
                    // Where the tube goes on the two pieces share the plane between them (a hair over it: no gap in the room), an open end is square.
                    if (p.OpenA) d = along; else { float past = math.dot(o, p.Before); if (past < -0.005f) d = past; }
                    if (p.OpenB) d = math.min(d, p.Len - along); else { float past = math.dot(at - p.B, p.After); if (past < -0.005f) d = math.min(d, past); }
                    if (d <= best) continue;
                    float t = math.clamp(along, 0f, p.Len), W = left > 0f ? p.L + p.LClimb * t : p.R + p.RClimb * t, y = p.Y + p.Climb * t, over = q.y - y;
                    d = math.min(d, math.min(W - lat, over - RoadConstants.RoadLift));
                    if (d <= best) continue;
                    d = math.min(d, (p.Roof > 0f ? p.Roof : RoofDrawn(math.min(lat, W) / W, p.ArchA + p.ArchClimb * t)) - over);
                    if (d > best && over > RoadAbove && Above) d = math.min(d, UnderFloor(new float3(q.x, q.y + 1f, q.z), p.Line, y) - q.y);   // its roof ends under a road above it
                    best = math.max(best, d);
                }
                return best;
            }

            static readonly float[] ArchCos = new float[ArchSteps / 2 + 1], ArchSin = new float[ArchSteps / 2 + 1];
            static TubeRooms() { for (int k = 0; k < ArchCos.Length; k++) math.sincos(math.PI * k / ArchSteps, out ArchSin[k], out ArchCos[k]); }

            /// <summary>An arch as drawn, over the graded road, at <paramref name="x"/> of the way from the middle to a wall: <see cref="ArchSteps"/> straight pieces, <paramref name="rise"/> m high.</summary>
            static float RoofDrawn(float x, float rise)
            {
                int k = 0; while (k + 1 < ArchSteps / 2 && x < ArchCos[k + 1]) k++;
                return RoadConstants.TunnelWall + rise * math.lerp(ArchSin[k], ArchSin[k + 1], math.saturate((ArchCos[k] - x) / (ArchCos[k] - ArchCos[k + 1])));
            }

            /// <summary>Does another run's tube come within reach of a piece (<paramref name="sa"/>, <paramref name="sb"/> its ends), not with their one wall between the
            /// two? From here on only those that do are asked.</summary>
            internal bool Near(float3 a, float3 b, in Section sa, in Section sb, in Self self, float more = 0f)
            {
                (found ??= new List<int>()).Clear(); Above = false; Jump = 0f;
                float half = math.max(sa.W, sb.W) + RoadConstants.TunnelWallThick + more;
                float2 lo = math.min(a.xz, b.xz) - half, hi = math.max(a.xz, b.xz) + half;
                // How far the tube reaches on the side where the other piece's middle lies.
                float Reach(float3 p, float3 q, in Section sp, in Section sq, float3 other)
                {
                    float2 t = (q - p).xz, o = other.xz - p.xz; float side = o.y * t.x > o.x * t.y ? -1f : 1f;
                    return math.max(sp.Outside(side), sq.Outside(side));
                }
                for (int x = (int)math.floor(lo.x / Cell); x <= (int)math.floor(hi.x / Cell); x++)
                    for (int z = (int)math.floor(lo.y / Cell); z <= (int)math.floor(hi.y / Cell); z++)
                    {
                        if (!cells.TryGetValue(CellKey(x, z), out var l)) continue;
                        foreach (int k in l)
                        {
                            var (c, d, sc, sd, ln) = segs[k];
                            if (ln == self.Line || ln == self.Before || ln == self.After || found.Contains(k)) continue;
                            float top = 8f + RoadConstants.TunnelRoofThick(sc.Lanes.Tube);
                            if (math.min(a.y, b.y) - 2f > math.max(c.y, d.y) + top || math.min(c.y, d.y) - 2f > math.max(a.y, b.y) + top) continue;
                            double apart = Bridges.SegmentDistance((double2)a.xz, (double2)b.xz, (double2)c.xz, (double2)d.xz);
                            if (apart < Reach(a, b, sa, sb, (c + d) / 2) + Reach(c, d, sc, sd, (a + b) / 2) + more + (math.min(c.y, d.y) > math.min(a.y, b.y) + RoadAbove ? UnderSlope : 0f) - CutInside)
                            {
                                found.Add(k); Above |= math.max(c.y, d.y) > math.min(a.y, b.y) + RoadAbove;
                                Jump = math.max(Jump, math.max(sc.W, sd.W) - math.min(math.min(sc.L, sc.R), math.min(sd.L, sd.R)));
                            }
                        }
                    }
                return found.Count > 0;
            }

            internal void Add(float3 a, float3 b, in Section sa, in Section sb, int line)
            {
                int k = segs.Count; segs.Add((a, b, sa, sb, line));
                float r = math.max(sa.W, sb.W) + RoadConstants.TunnelWallThick + UnderSlope;
                int x0 = (int)math.floor((math.min(a.x, b.x) - r) / Cell), x1 = (int)math.floor((math.max(a.x, b.x) + r) / Cell);
                int z0 = (int)math.floor((math.min(a.z, b.z) - r) / Cell), z1 = (int)math.floor((math.max(a.z, b.z) + r) / Cell);
                for (int x = x0; x <= x1; x++)
                    for (int z = z0; z <= z1; z++)
                    {
                        long key = CellKey(x, z);
                        if (!cells.TryGetValue(key, out var l)) cells[key] = l = new List<int>(4);
                        l.Add(k);
                    }
            }

            /// <summary>Is <paramref name="q"/> inside the open room of a tube piece of another run than <paramref name="line"/>: in its plan (beside its floor, within its walls) and under its roof, down to <paramref name="below"/> m under its line?</summary>
            public bool Inside(float3 q, int line, float below = Below)
            {
                if (!cells.TryGetValue(CellKey((int)math.floor(q.x / Cell), (int)math.floor(q.z / Cell)), out var l)) return false;
                foreach (int k in l)
                {
                    var (a, b, sa, sb, ln) = segs[k];
                    if (ln == line) continue;
                    float2 ab = (b - a).xz; float len2 = math.lengthsq(ab);
                    if (len2 < 1e-6f) continue;
                    float t = math.dot((q - a).xz, ab) / len2;
                    // Past a piece's end the next piece of the line has the point, but for the wedge on the outside of a bend: round it, or a wall
                    // starting there left a stub of itself in this tube's lane.
                    if (t < 0f && !(k > 0 && segs[k - 1].line == ln && math.distancesq(segs[k - 1].b, a) < 1e-4f)) continue;
                    if (t > 1f && !(k + 1 < segs.Count && segs[k + 1].line == ln && math.distancesq(segs[k + 1].a, b) < 1e-4f)) continue;
                    t = math.saturate(t);
                    float lat = math.distance(q.xz, a.xz + ab * t);
                    bool left = (q.z - a.z) * ab.x > (q.x - a.x) * ab.y;
                    if (lat >= (left ? math.lerp(sa.L, sb.L, t) : math.lerp(sa.R, sb.R, t)) - Margin) continue;
                    float y = math.lerp(a.y, b.y, t);
                    if (q.y > y - below && q.y < y + RoadConstants.TunnelRoofAt(lat, sa.Lanes.Half, sa.Lanes.Tube) - Margin) return true;
                }
                return false;
            }

            /// <summary>Beside the tube above, a roof kept under it rises to its own height within this (m), three metres a metre.</summary>
            const float UnderSlope = 1.5f;
            /// <summary>Another tube's floor more than this (m) over a tube's road is a road above it, not a step in one room.</summary>
            public const float RoadAbove = 2.5f;

            /// <summary>
            /// How high a tube's wall or roof reaches at <paramref name="q"/>: <paramref name="q"/>'s own height, or just under the floor of another tube that
            /// passes lower over the road (<paramref name="road"/>, its height there). Ramps in Bjørvika leave 4–5 m between them (2026-12-23): the lower roof stood
            /// in the upper lane, or was left out and the sky showed.
            /// </summary>
            public float UnderFloor(float3 q, int line, float road)
            {
                float top = q.y;
                foreach (int k in At(q))
                {
                    var (a, b, sa, sb, ln) = segs[k];
                    float2 ab = (b - a).xz; float len2 = math.lengthsq(ab);
                    if (ln == line || len2 < 1e-6f) continue;
                    float t = math.dot((q - a).xz, ab) / len2, past = 2f * SeamOverlap / math.sqrt(len2);   // a piece's corners lie SeamOverlap past its ends
                    if (t < -past || t > 1f + past) continue;
                    bool left = (q.z - a.z) * ab.x > (q.x - a.x) * ab.y; float wall = left ? math.lerp(sa.L, sb.L, t) : math.lerp(sa.R, sb.R, t);
                    float beside = math.distance(q.xz, a.xz + ab * t) - (wall + RoadConstants.TunnelWallThick);
                    if (beside > UnderSlope || wall < math.min(sa.W, sb.W) - 0.01f && beside > -RoadConstants.TunnelWallThick) continue;   // behind the wall between the two
                    float floor = math.lerp(a.y, b.y, t) + RoadConstants.RoadLift;
                    if (floor > road + RoadAbove) top = math.min(top, floor - 0.15f + 3f * math.max(0f, beside));
                }
                return top;
            }
        }

        /// <summary>A/B switch for previews and tests: false draws every run's tube whole, inside other tubes too (before 2026-12-12).</summary>
        public static bool SplitRooms = true;

        /// <summary>The tube pieces of <paramref name="lines"/> (tile-relative, <paramref name="o"/> the tile origin) and the mouth out of every portal (<see cref="MouthOut"/>: the collar and the approach).</summary>
        public static TubeRooms Rooms(List<RoadPolyline> lines, double2 o)
        {
            var rooms = new TubeRooms(); var ends = TubeEnds(lines);
            for (int li = 0; li < lines.Count; li++)
            {
                var s = lines[li].Samples;
                if (s == null || s.Count < 2) continue;
                var lanes = lines[li].Lanes; int n = s.Count;
                LaneSpec first = Joint(lines, li, Onward(ends, s[0], s[1].P).line), last = Joint(lines, li, Onward(ends, s[n - 1], s[n - 2].P).line);
                float3 P(int i) => new float3((float)(s[i].P.x - o.x), s[i].RoadY, (float)(s[i].P.y - o.y));
                for (int i = 0; i + 1 < s.Count; i++)
                    if (s[i].Tunnel && s[i + 1].Tunnel) { var (wa, wb) = TubeWalls.Of(lines[li], i); rooms.Add(P(i), P(i + 1), new Section(i == 0 ? first : lanes, wa), new Section(i + 2 == n ? last : lanes, wb), li); }
                for (int e = 0; e < 2; e++)
                {
                    int i = e == 0 ? 0 : s.Count - 1, j = e == 0 ? 1 : s.Count - 2;
                    if (!s[i].Portal || !s[i].Tunnel || !s[j].Tunnel) continue;
                    float3 pa = P(i), t = pa - P(j); t.y = 0;
                    var side = MouthWalls(lines[li], i, e == 0 ? 0 : i - 1);
                    var at = new Section(lanes, side); rooms.Add(pa, pa + math.normalizesafe(t) * MouthOut, e == 0 ? at.Turned() : at, e == 0 ? at.Turned() : at, li);
                }
            }
            rooms.Join();
            return rooms;
        }

        /// <summary>Previews only (null in the game): every portal built — position, tube way, and the way a wall or face side was cut for (0: none).</summary>
        public static List<(double e, double n, float y, long way, long cutBy)> Portals;

        /// <summary>How near (m across, m in height) a line's road must pass a portal's centre to be the tube's own continuation (<see cref="OtherRoadAt"/>).</summary>
        public const float JoinReach = 1.5f, JoinLevel = 1f;

        /// <summary>
        /// Whether a road on the ground or a deck of another way than line <paramref name="self"/>'s has its flat band (carriageway and
        /// shoulder) under tile-local point <paramref name="q"/> with its road between <paramref name="below"/> m under and
        /// <paramref name="above"/> m over the point: a portal's collar wall or face side there would stand on that road.
        /// The way id of that road, 0 for none. The tube's own carriageway never counts: its
        /// way, and every line whose road passes the portal's centre (<paramref name="portal"/>, tile-local) at the tube's level (<see cref="PassesPortal"/>) —
        /// the road going on out of the tube as another OSM way (split at the portal node, often wider than the tube) is the tube's own road, not
        /// one crossing the portal.
        /// </summary>
        /// <summary>A line whose road on the ground passes within <see cref="JoinReach"/> m of the portal's centre at its level ±<see cref="JoinLevel"/> m: the
        /// tube's own road going on (at its end or through it), not a road crossing the portal. A twin tube's other carriageway is a tube width away.</summary>
        static bool PassesPortal(List<RoadSample> s, double2 pp, float py)
        {
            for (int i = 0; i + 1 < s.Count; i++)
            {
                if (s[i].Tunnel && s[i + 1].Tunnel) continue;
                double2 a = s[i].P, ab = s[i + 1].P - a;
                double l2 = math.max(1e-6, math.lengthsq(ab)), f = math.saturate(math.dot(pp - a, ab) / l2);
                if (math.distance(pp, a + ab * f) <= JoinReach && math.abs(math.lerp(s[i].RoadY, s[i + 1].RoadY, (float)f) - py) <= JoinLevel) return true;
            }
            return false;
        }

        public static long OtherRoadAt(List<RoadPolyline> lines, int self, double2 o, float3 q, float below, float above, float3 portal)
            => OtherRoadAt(OtherRoadsNear(lines, self, o, portal, math.distance(q.xz, portal.xz) + 1f), o, q, below, above);

        /// <summary>The pieces of the other roads that <see cref="OtherRoadAt"/> looks at for points within <paramref name="radius"/> m of a portal: found once a
        /// portal, not once a corner of its walls (27 portals in an Oslo tile, each corner against 16 000 samples, 2026-12-24).</summary>
        static List<(RoadSample a, RoadSample b, double reach, long id)> OtherRoadsNear(List<RoadPolyline> lines, int self, double2 o, float3 portal, float radius)
        {
            var near = new List<(RoadSample, RoadSample, double, long)>();
            var pp = new double2(portal.x + o.x, portal.z + o.y);
            long way = lines[self].Id;
            for (int li = 0; li < lines.Count; li++)
            {
                var line = lines[li];
                if (li == self || line.Id == way || line.Samples == null || line.Samples.Count < 2) continue;
                var s = line.Samples;
                double reach = RoadConstants.FlatHalf(line.Lanes.Half);
                int first = near.Count;
                for (int i = 0; i + 1 < s.Count; i++)
                {
                    if (s[i].Tunnel || s[i + 1].Tunnel) continue;
                    double2 a = s[i].P, ab = s[i + 1].P - a;
                    double l2 = math.max(1e-6, math.lengthsq(ab)), f = math.saturate(math.dot(pp - a, ab) / l2);
                    if (math.distance(pp, a + ab * f) <= reach + radius) near.Add((s[i], s[i + 1], reach, line.Id));
                }
                if (near.Count > first && PassesPortal(s, pp, portal.y)) near.RemoveRange(first, near.Count - first);
            }
            return near;
        }

        static long OtherRoadAt(List<(RoadSample a, RoadSample b, double reach, long id)> others, double2 o, float3 q, float below, float above)
        {
            var p = new double2(q.x + o.x, q.z + o.y);
            foreach (var (sa, sb, reach, id) in others)
            {
                double2 a = sa.P, ab = sb.P - a;
                double l2 = math.max(1e-6, math.lengthsq(ab)), f = math.saturate(math.dot(p - a, ab) / l2);
                if (math.distance(p, a + ab * f) > reach) continue;
                float y = math.lerp(sa.RoadY, sb.RoadY, (float)f);
                if (y >= q.y - below && y <= q.y + above) return id;
            }
            return 0;
        }

        /// <summary>The walls at a portal sample, as the tube piece from sample <paramref name="piece"/> on has them there.</summary>
        static float2 MouthWalls(RoadPolyline line, int at, int piece) { var (a, b) = TubeWalls.Of(line, piece); return at == piece ? a : b; }

        static (long, long) EndKey(double2 p) => ((long)math.round(p.x * 100), (long)math.round(p.y * 100));

        /// <summary>The tube runs that end at a place: the run and its sample before the end.</summary>
        static Dictionary<(long, long), List<(int line, double2 next)>> TubeEnds(List<RoadPolyline> lines)
        {
            var ends = new Dictionary<(long, long), List<(int, double2)>>();
            void Add(int line, RoadSample at, RoadSample next)
            {
                if (!at.Tunnel || !next.Tunnel) return;
                if (!ends.TryGetValue(EndKey(at.P), out var l)) ends[EndKey(at.P)] = l = new List<(int, double2)>(2);
                l.Add((line, next.P));
            }
            for (int li = 0; li < lines.Count; li++)
            {
                var s = lines[li].Samples;
                if (s == null || s.Count < 2) continue;
                Add(li, s[0], s[1]); Add(li, s[s.Count - 1], s[s.Count - 2]);
            }
            return ends;
        }

        /// <summary>
        /// The run a tube goes on as past a run's end (the straightest of those meeting there, within 45°, if this run is the straightest for it too: not
        /// an arm at a ring), −1 for none, and that run's first sample past the end. <paramref name="inner"/>: this run's sample before it.
        /// </summary>
        static (int line, double2 next) Onward(Dictionary<(long, long), List<(int line, double2 next)>> ends, RoadSample end, double2 inner)
        {
            if (!end.Tunnel || !ends.TryGetValue(EndKey(end.P), out var l) || l.Count < 2) return (-1, end.P);
            (int line, double2 next) Straightest(double2 from)
            {
                double2 t = math.normalizesafe(end.P - from); var best = (-1, end.P); double top = 0.7;
                foreach (var q in l)
                {
                    double c = math.dot(t, math.normalizesafe(q.next - end.P));
                    if (c > top) { top = c; best = q; }
                }
                return best;
            }
            var on = Straightest(inner);
            return on.line >= 0 && math.distancesq(Straightest(on.next).next, inner) < 1e-6 ? on : (-1, end.P);
        }

        /// <summary>
        /// The tube at a run's end: where it goes on as a run of another width (RoadGraph.Widen's and OpenOut's steps), both runs' pieces end at the wider one's
        /// walls, so the walls run on without a step and never stand in a lane.
        /// </summary>
        static LaneSpec Joint(List<RoadPolyline> lines, int li, int on)
        {
            var lanes = lines[li].Lanes;
            if (on < 0) return lanes;
            float next = RoadConstants.TunnelHalf(lines[on].Lanes.Half, lines[on].Lanes.Tube);
            return next > RoadConstants.TunnelHalf(lanes.Half, lanes.Tube) ? new LaneSpec(lanes.Half, lanes.Cut, new TubeShape(next, lanes.Tube.Roof)) : lanes;
        }

        /// <summary>
        /// Build the drawn mesh (null without tunnels or galleries in the tile) and the collider mesh (<paramref name="collider"/>)
        /// for a tile's runs. <paramref name="ground"/> (natural ground) picks a gallery's mountain side. With <paramref name="own"/>
        /// a segment is built by the tile that holds its middle, a portal by the tile that holds it (RibbonMesh.Owns).
        /// </summary>
        public static Mesh Build(List<RoadPolyline> lines, Utm33 origin, Func<Utm33, float> ground, out Mesh collider, Bounds25833? own = null)
        {
            Mesh draw = null, solid = null;
            for (var steps = BuildSteps(lines, origin, ground, own, (d, c) => { draw = d; solid = c; }); steps.MoveNext();) { }
            collider = solid;
            return draw;
        }

        /// <summary><see cref="Build"/> in steps: it stops where this frame's streaming budget is used up (<see cref="WorkBudget.Left"/>; a piece cut against other tubes
        /// takes about a millisecond). <paramref name="done"/> gets the drawn mesh and the collider's.</summary>
        public static IEnumerator<bool> BuildSteps(List<RoadPolyline> lines, Utm33 origin, Func<Utm33, float> ground, Bounds25833? own, Action<Mesh, Mesh> done)
        {
            var draw = new BridgeMesh.Buf(); var solid = new BridgeMesh.Buf(); var open = new BridgeMesh.Buf();
            var o = new double2(origin.E, origin.N);
            float3 up = new float3(0, 1, 0);
            var rooms = SplitRooms ? Rooms(lines, o) : null;
            var ends = TubeEnds(lines);
            var mouth = new List<(int from, int to)>();   // draw vertex ranges never hidden above the ground (MouthOpen)
            for (int li = 0; li < lines.Count; li++)
            {
                var line = lines[li];
                var s = line.Samples;
                if (s == null || s.Count < 2) continue;
                bool any = false;
                foreach (var q in s) if (q.Tunnel || q.Gallery) { any = true; break; }
                if (!any) continue;
                int self = li;
                Func<float3, bool> hide = q => rooms != null && rooms.Inside(q, self);
                var lanes = line.Lanes;
                float W = RoadConstants.TunnelHalf(lanes.Half, lanes.Tube), th = RoadConstants.TunnelWallThick, crown = RoadConstants.TunnelCrown(lanes.Half, lanes.Tube);
                bool box = lanes.Tube.Box;
                // The runs the tube goes on as: one tube with this one, its pieces end where theirs begin.
                var on0 = Onward(ends, s[0], s[1].P); var on1 = Onward(ends, s[s.Count - 1], s[s.Count - 2].P);
                var me = new TubeRooms.Self { Line = li, Before = on0.line, After = on1.line };
                LaneSpec first = Joint(lines, li, on0.line), last = Joint(lines, li, on1.line);
                float3 P(int i) => new float3((float)(s[i].P.x - o.x), s[i].RoadY, (float)(s[i].P.y - o.y));
                float3 Left(int i)
                {
                    // At a run's end the tube goes on in the next run: one normal for both, or a crack opened between them on the outside of a bend.
                    double2 p0 = i > 0 ? s[i - 1].P : on0.next, p1 = i + 1 < s.Count ? s[i + 1].P : on1.next;
                    // Half way between the two directions (not the chord of two pieces of different lengths): both pieces' walls end in one line.
                    double2 d = math.normalizesafe(p1 - s[i].P) + math.normalizesafe(s[i].P - p0);
                    var t = math.normalizesafe((float2)d, new float2(0, 1));
                    return new float3(-t.y, 0, t.x);
                }
                // Along a cross-section between two pieces at an angle the wall is a little further out: the walls stay straight between them.
                float3 Mitre(int i, int j)
                {
                    var n = Left(i); var t = math.normalizesafe((float2)(s[j].P - s[i].P));
                    return n / math.clamp(math.abs(n.x * t.y - n.z * t.x), 0.8f, 1f);
                }
                for (int i = 0; i + 1 < s.Count; i++)
                {
                    if (!RibbonMesh.Owns(own, (s[i].P + s[i + 1].P) * 0.5)) continue;
                    if (!WorkBudget.Left) yield return true;
                    float3 pa = P(i), pb = P(i + 1), na = Mitre(i, i + 1), nb = Mitre(i + 1, i);
                    if (s[i].Tunnel && s[i + 1].Tunnel)
                    {
                        // Under more rock than the terrain is ever cut open through (TileWorld.ThinRock) nobody sees the shell, and the mountain keeps the sun off.
                        bool shell = math.min(s[i].Depth, s[i + 1].Depth) <= MouthOpen;
                        for (int k = 0; k < 6 && !shell; k++)
                        {
                            float3 q = (k < 3 ? pa : pb) + (k < 3 ? na : nb) * ((k % 3 - 1) * (W + th));
                            shell = ground(new Utm33(origin.E + q.x, origin.N + q.z)) < q.y + crown + TileWorld.ThinRock;
                        }
                        int v0 = draw.V.Count; var (wa, wb) = TubeWalls.Of(line, i);
                        Tube(draw, solid, new Section(i == 0 ? first : lanes, wa), new Section(i + 2 == s.Count ? last : lanes, wb), pa, pb, na, nb, Tunnels.InsideWeight(s[i]), Tunnels.InsideWeight(s[i + 1]), rooms, me, hide, shell);
                        // A lamp where the distance along the way passes a multiple of LampSpacing.
                        if (math.floor(s[i].S / LampSpacing) != math.floor(s[i + 1].S / LampSpacing))
                        {
                            float3 c = (pa + pb) / 2 + up * crown;
                            c.y = (rooms != null ? rooms.UnderFloor(c, li, (pa.y + pb.y) / 2) : c.y) - 0.08f;
                            float2 t2 = math.normalizesafe((pb - pa).xz, new float2(0, 1));
                            draw.Box(c, t2, 0.6f, 0.18f, 0.06f, Lamp, Lamp);
                        }
                        // Never hidden at the mouths, and wherever the ground does not cover the crown: clipped above the ground there, the
                        // roof had a hole (Mosoddentunnelen 2026-12-16: the ground 0.4–1.4 m over the floor for 20 m past the south portal,
                        // the roof cut away beyond MouthOpen). A tube is a closed pipe; where it is out of the ground its shell shows.
                        Utm33 G(float3 q) => new Utm33(origin.E + q.x, origin.N + q.z);
                        bool uncovered = false;
                        for (int k = shell ? v0 : draw.V.Count; k < draw.V.Count && !uncovered; k++) uncovered = draw.V[k].Pos.y > ground(G(draw.V[k].Pos));
                        if (math.min(s[i].Depth, s[i + 1].Depth) <= MouthOpen || uncovered) mouth.Add((v0, draw.V.Count));
                    }
                    else if (s[i].Gallery && s[i + 1].Gallery)
                    {
                        float roof = RoadConstants.TunnelWall + 0.3f;
                        float3 m = (pa + pb) / 2, n = math.normalizesafe(na + nb);
                        float2 t2 = math.normalizesafe((pb - pa).xz, new float2(0, 1));
                        float len = math.length((pb - pa).xz);
                        open.Box(m + up * roof, t2, len / 2 + 0.02f, W + 0.6f, 0.3f, Gallery, Gallery);
                        // The mountain side has the higher ground a few metres out: a wall there, pillars on the valley side.
                        Utm33 U(float3 q) => new Utm33(origin.E + q.x, origin.N + q.z);
                        float mside = ground(U(m + n * (W + 5))) >= ground(U(m - n * (W + 5))) ? 1f : -1f;
                        float y0 = m.y + RoadConstants.RoadLift - 0.8f, y1 = m.y + roof - 0.3f;
                        var wc = m + n * mside * (W + th / 2);
                        open.Box(new float3(wc.x, (y0 + y1) / 2, wc.z), t2, len / 2 + 0.02f, th / 2, (y1 - y0) / 2, Gallery, Gallery);
                        solid.Box(new float3(wc.x, (y0 + y1) / 2, wc.z), t2, len / 2 + 0.3f, th / 2, (y1 - y0) / 2, Concrete, Concrete);
                        if (math.floor(s[i].S / PillarSpacing) != math.floor(s[i + 1].S / PillarSpacing))
                        {
                            var pc = m - n * mside * (W + 0.3f);
                            open.Box(new float3(pc.x, (y0 + y1) / 2, pc.z), t2, 0.3f, 0.3f, (y1 - y0) / 2, Gallery, Gallery);
                            solid.Box(new float3(pc.x, (y0 + y1) / 2, pc.z), t2, 0.3f, 0.3f, (y1 - y0) / 2, Concrete, Concrete);
                        }
                    }
                }
                // Where a run ends in the rock and the tube does not go on as wide (a width change, a split in two narrower tubes, a dead end) its cross-section
                // is closed but for the rooms of the tubes that go on there: from a wider tube one looked out at the sky and the town between the two
                // (Hagantunnelen 2026-12-09, Steinbergtunnelen 2026-12-12). So is the open room at the nose, where the wall between two tubes begins.
                int caps0 = draw.V.Count;   // caps are part of the closed pipe: never hidden above the ground (2026-12-16)
                // The cross-section at sample i of the piece towards sample j, seen from there; with inner only what lies outside that one (a nose).
                void Cap(int i, int j, in Section c, TubeRooms.Self others, Section? inner, float cell)
                {
                    float3 pc = P(i), nc = Mitre(i, j), into = math.normalizesafe((P(j) - pc) * new float3(1, 0, 1));
                    float3 X(float2 q) => pc + nc * -q.x + up * q.y;
                    rooms.Near(pc, pc - into, c, c, others);
                    var rim = Profile(c); bool goesOn = inner == null;
                    for (int k = 1; k + 1 < rim.Count && goesOn; k++) goesOn = rooms.Depth(X(new float2(rim[k].x * 0.98f, math.lerp(RoadConstants.TunnelWall / 2, rim[k].y, 0.96f))) - into * CapProbe, others) > 0f;
                    if (goesOn) return;
                    var core = inner != null ? Profile(inner.Value) : null; var mid = new float2(0, RoadConstants.TunnelWall / 2);
                    for (int k = 0; k + 1 < rim.Count; k++)
                    {
                        float2 u = core != null ? core[k] : mid, v = core != null ? core[k + 1] : mid;
                        if (math.distancesq(u, rim[k]) + math.distancesq(v, rim[k + 1]) < 1e-4f) continue;
                        float a = Tunnels.InsideWeight(s[i]); Color32 cu = WithAlpha(Inside(rim[k], c), a), cv = WithAlpha(Inside(rim[k + 1], c), a), cm = WithAlpha(Shotcrete, a);
                        new Patch { A = X(rim[k]), B = X(rim[k + 1]), C = X(v), D = X(u), Na = into, Nb = into, Nc = into, Nd = into, Ca = cu, Cb = cv, Cc = core != null ? cv : cm, Cd = core != null ? cu : cm, RoadA = pc.y, RoadD = pc.y }.Cut(draw, rooms, others, false, -into * CapProbe, cell);
                    }
                }
                for (int e = 0; e < 2 && rooms != null; e++)
                {
                    int i = e == 0 ? 0 : s.Count - 1, j = e == 0 ? 1 : s.Count - 2;
                    if (!s[i].Tunnel || !s[j].Tunnel || s[i].Portal || !RibbonMesh.Owns(own, s[i].P)) continue;
                    var here = new Section(e == 0 ? first : last, MouthWalls(line, i, e == 0 ? 0 : j)); Section? next = null; int on = e == 0 ? on0.line : on1.line;
                    if (on >= 0)
                    {
                        // Where it goes on as one tube only what the next run's cross-section leaves open: nothing, but for a nose or another roof.
                        var l = lines[on]; int m = l.Samples.Count; bool atStart = math.distancesq(l.Samples[0].P, s[i].P) < math.distancesq(l.Samples[m - 1].P, s[i].P);
                        var there = new Section(Joint(lines, on, li), MouthWalls(l, atStart ? 0 : m - 1, atStart ? 0 : m - 2));
                        if (atStart == (e == 0)) there = there.Turned();
                        if (there.Box == here.Box && math.abs(there.L - here.L) + math.abs(there.R - here.R) + math.abs(there.Lanes.Tube.Roof - here.Lanes.Tube.Roof) < 0.05f) continue;
                        if (there.Box == here.Box) next = there;
                    }
                    Cap(i, j, here, new TubeRooms.Self { Line = li, Before = -1, After = -1 }, next, next != null ? TubeWalls.HalfWall : 0.5f);
                }
                for (int i = 1; rooms != null && line.Walls != null && i + 1 < s.Count; i++)
                {
                    if (!s[i - 1].Tunnel || !s[i].Tunnel || !s[i + 1].Tunnel || !RibbonMesh.Owns(own, s[i].P)) continue;
                    float2 before = MouthWalls(line, i, i - 1), after = MouthWalls(line, i, i);
                    if (math.any(math.min(W, before) > math.min(W, after) + 0.05f)) Cap(i, i - 1, new Section(lanes, before), me, new Section(lanes, after), TubeWalls.HalfWall);
                    if (math.any(math.min(W, after) > math.min(W, before) + 0.05f)) Cap(i, i + 1, new Section(lanes, after), me, new Section(lanes, before), TubeWalls.HalfWall);
                }
                mouth.Add((caps0, draw.V.Count));
                // Portals: a collar out of the rock and a face around the opening, facing away from the tube.
                for (int i = 0; i < s.Count; i++)
                {
                    if (!s[i].Portal || !s[i].Tunnel || !RibbonMesh.Owns(own, s[i].P)) continue;
                    bool inward = i + 1 < s.Count && s[i + 1].Tunnel;
                    int f0 = draw.V.Count;
                    float3 n = Left(i), t = new float3(n.z, 0, -n.x) * (inward ? -1 : 1);   // t: out of the tube
                    float3 pa = P(i), pb = pa + t * CollarLength;
                    float fl = RoadConstants.RoadLift + RoadConstants.CarveLift;
                    // A collar wall or face side standing on another road's carriageway (owner 2026-12-20, Tåsentunnelen: the exit ramp up to
                    // Bergrådveien passes 5 m from a street tube's portal, 4.5 m over its floor, and the car stuck on the face's side): left out,
                    // as the walls in another tube's room (no structures on roads). Collar walls are asked at RoadLift + 1 over the floor.
                    long cutBy = 0;
                    var others = OtherRoadsNear(lines, li, o, pa, CollarLength + W + FaceWidth + 2f);
                    Func<float3, bool> otherRoad = q =>
                    {
                        long by = OtherRoadAt(others, o, q, 2f, crown);
                        if (by == 0) return false;
                        cutBy = by; return true;
                    };
                    var end = new Section(lanes, MouthWalls(line, i, inward ? i : i - 1)); var prof = Profile(end);
                    Tube(draw, solid, end, end, pa, pb, n, n, 0f, 0f, rooms, me, q => hide(q) || otherRoad(q), true, otherRoad);
                    var axis = new float2(0, RoadConstants.TunnelWall);
                    float R = W + FaceWidth, top = crown + (box ? BoxFaceAbove : FaceAbove), bottom = fl - 1f;
                    // Each inner contour point (walls + arch) pairs with the point where the ray from the arch's axis through it meets the face's outline.
                    float2 OuterOf(float2 q)
                    {
                        if (box) return q.y >= crown - 1e-3f ? new float2(q.x * R / W, top) : new float2(math.sign(q.x) * R, q.y <= fl + 1e-3f ? bottom : q.y);
                        float2 d = q - axis;
                        if (q.y <= RoadConstants.TunnelWall + 1e-3f) return new float2(math.sign(q.x) * R, q.y <= fl + 1e-3f ? bottom : q.y);
                        float sx = math.abs(d.x) > 1e-4f ? R / math.abs(d.x) : float.PositiveInfinity, sy = (top - axis.y) / math.max(1e-4f, d.y);
                        float k = math.min(sx, sy);
                        return axis + d * k;
                    }
                    bool near = rooms != null && rooms.Near(pa, pb, end, end, me, FaceWidth);
                    void Frame(Patch f) { if (near) f.Cut(draw, rooms, me, false, default); else f.Whole(draw); }   // not in the next tube's room
                    for (int face = 0; face < 2; face++)
                    {
                        float3 c = pb - t * face;   // front (looking out) and back, a metre into the rock
                        float3 outward = face == 0 ? t : -t;
                        for (int j = 1; j + 2 < prof.Count; j++)
                        {
                            float2 u = prof[j], v = prof[j + 1], uo = OuterOf(u), vo = OuterOf(v);
                            float3 A(float2 q) => c + n * -q.x + up * q.y;
                            Frame(Flat(A(u), A(v), A(vo), A(uo), outward, Concrete));
                        }
                    }
                    // Top and sides of the face slab.
                    float3 F(float lat, float h, int back) => pb - t * back + n * -lat + up * h;
                    Frame(Flat(F(R, top, 0), F(-R, top, 0), F(-R, top, 1), F(R, top, 1), up, Concrete));
                    for (int side = -1; side <= 1; side += 2)
                    {
                        // A face's side standing in another tube's room (or its collar) would close that tube's lane: left out.
                        var bc = pb - t * 0.5f + n * -side * (W + FaceWidth / 2) + up * ((bottom + top) / 2);
                        // Any corner of the side's footprint in another room: it would stand at the edge of that tube's lane.
                        bool inRoom = hide(bc);
                        for (int cz = 0; cz < 2 && !inRoom; cz++)
                            for (int cx = 0; cx < 2 && !inRoom; cx++)
                                inRoom = hide(pb - t * cz + n * -side * (W + FaceWidth * cx) + up * (RoadConstants.RoadLift + 1f));
                        bool onRoad = false;
                        for (int cz = 0; cz < 2 && !inRoom && !onRoad; cz++)
                            for (int cx = 0; cx < 2 && !inRoom && !onRoad; cx++)
                            {
                                long by = OtherRoadAt(others, o, pb - t * cz + n * -side * (W + FaceWidth * cx) + up * bottom, 0f, top - bottom);
                                if (by != 0) { onRoad = true; cutBy = by; }
                            }
                        if (inRoom || onRoad) continue;
                        Flat(F(side * R, bottom, 0), F(side * R, top, 0), F(side * R, top, 1), F(side * R, bottom, 1), -n * side, Concrete).Whole(draw);
                        solid.Box(bc, t.xz, 0.5f, FaceWidth / 2, (top - bottom) / 2, Concrete, Concrete);
                    }
                    if (Portals != null) lock (Portals) Portals.Add((pa.x + o.x, pa.z + o.y, pa.y, line.Id, cutBy));
                    mouth.Add((f0, draw.V.Count));
                }
            }
            var collider = solid.V.Count > 0 ? BridgeMesh.ToMesh(solid, "TunnelSolids") : null;
            if (draw.V.Count + open.V.Count == 0) { done(null, collider); yield break; }
            // UV0.x: the natural ground over each tube vertex (Rally/Tunnel hides what is above it while the camera is outside every
            // tube: a shallow tunnel or an underpass stays under the surface). Galleries stand on the ground: never hidden.
            int tubeVerts = draw.V.Count;
            // Native: one array of a town tile's tunnels in the managed heap found no room and made it grow for good (Oslo, 173 to 198 MB in one frame, 2026-12-27).
            var groundY = new Unity.Collections.NativeArray<Vector2>(tubeVerts + open.V.Count, Unity.Collections.Allocator.Temp);
            for (int k = 0; k < tubeVerts; k++) { var v = draw.V[k]; groundY[k] = new Vector2(ground(new Utm33(origin.E + v.Pos.x, origin.N + v.Pos.z)), 0); }
            foreach (var (from, to) in mouth) for (int i = from; i < to; i++) groundY[i] = new Vector2(NeverHidden, 0);
            for (int i = tubeVerts; i < groundY.Length; i++) groundY[i] = new Vector2(NeverHidden, 0);
            var mesh = BridgeMesh.ToMesh(draw, open, "Tunnels");
            mesh.SetUVs(0, groundY); groundY.Dispose();
            done(mesh, collider);
        }
    }
}
