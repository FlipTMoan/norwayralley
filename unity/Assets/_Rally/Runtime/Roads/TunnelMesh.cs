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
        /// <summary>How far out from the inside a cap closes a run's end inside a tube (a cross-section change).</summary>
        public const float CapWidth = 2.5f;
        /// <summary>A box's portal frame ends this far over its inside: the slab and a low parapet, a hand over the road it carries.</summary>
        public const float BoxFaceAbove = 0.8f;
        const int ArchSteps = 10, RoofSteps = 6;
        static readonly Color32 Shotcrete = new Color32(0x86, 0x84, 0x7e, 255), ArchColour = new Color32(0x6e, 0x6c, 0x68, 255),
            FloorStrip = new Color32(0x5c, 0x5a, 0x56, 255), Lamp = new Color32(0xff, 0xec, 0xc4, 255),
            // Alpha 0: lit like the world outside. Rally/Tunnel draws alpha 1 as a glowing lamp, and until 2026-12-06 the shell's
            // outside, the portal faces and the galleries were drawn that way (a flat, bright block over a shallow tunnel).
            Concrete = new Color32(0x74, 0x72, 0x6d, 0), Gallery = new Color32(0x62, 0x60, 0x5c, 0);

        /// <summary>
        /// The tube's inside cross-section, from the centre of the floor over the right wall, the arch and the left wall back to
        /// the centre: (lateral, height above the graded road). The floor runs under the ribbon (a few cm below its edge), so the
        /// ribbon's ragged shoulder edge shows concrete through its gaps, not the sky under the mountain.
        /// </summary>
        static List<float2> Profile(in LaneSpec lanes)
        {
            float W = RoadConstants.TunnelHalf(lanes.Half, lanes.Tube), fl = RoadConstants.RoadLift + RoadConstants.CarveLift - 0.02f;
            var p = new List<float2> { new float2(0, fl), new float2(W, fl) };
            // A box's wall in two: the part a car can hit, and a strip under the roof that stays where another tube's room opens the part below.
            if (lanes.Tube.Box) p.Add(new float2(W, RoadConstants.TunnelWall));
            Roof(p, lanes, W, RoadConstants.TunnelWall, 0f);
            if (lanes.Tube.Box) p.Add(new float2(-W, RoadConstants.TunnelWall));
            p.Add(new float2(-W, fl)); p.Add(new float2(0, fl));
            return p;
        }

        /// <summary>From the right wall's top to the left one's, <paramref name="W"/> m from the centre: an elliptic arch springing at <paramref name="wall"/> m,
        /// or a box's flat roof (in <see cref="RoofSteps"/> pieces: another tube's room may take a part of it away); <paramref name="thick"/> m outside the inside.</summary>
        static void Roof(List<float2> p, in LaneSpec lanes, float W, float wall, float thick)
        {
            if (lanes.Tube.Box)
            {
                for (int k = 0; k <= RoofSteps; k++) p.Add(new float2(W * (1f - 2f * k / RoofSteps), lanes.Tube.Roof + thick));
                return;
            }
            float inside = RoadConstants.TunnelHalf(lanes.Half, lanes.Tube);
            for (int k = 0; k <= ArchSteps; k++)
            {
                float th = math.PI * k / ArchSteps;
                p.Add(new float2(W * math.cos(th), wall + (RoadConstants.TunnelArch * inside + thick) * math.sin(th)));
            }
        }

        static void Quad(BridgeMesh.Buf b, float3 a, float3 bb, float3 c, float3 d, float3 outward, Color32 ca, Color32 cc)
        {
            // a, bb at one cross-section (colour ca), c, d at the next (colour cc); winding chosen so the face looks along outward.
            float3 n = math.normalizesafe(math.cross(bb - a, c - a));
            bool flip = math.dot(n, outward) < 0;
            if (flip) n = -n;
            int k = b.V.Count;
            b.V.Add(new BridgeMesh.Vertex { Pos = a, Normal = n, Color = ca }); b.V.Add(new BridgeMesh.Vertex { Pos = bb, Normal = n, Color = ca });
            b.V.Add(new BridgeMesh.Vertex { Pos = c, Normal = n, Color = cc }); b.V.Add(new BridgeMesh.Vertex { Pos = d, Normal = n, Color = cc });
            if (!flip) { b.I.Add(k); b.I.Add(k + 1); b.I.Add(k + 2); b.I.Add(k); b.I.Add(k + 2); b.I.Add(k + 3); }
            else { b.I.Add(k); b.I.Add(k + 2); b.I.Add(k + 1); b.I.Add(k); b.I.Add(k + 3); b.I.Add(k + 2); }
        }

        static Color32 WithAlpha(Color32 c, float a) { c.a = (byte)math.round(math.saturate(a) * 255); return c; }

        /// <summary>
        /// One piece of tube between two cross-sections (centre <paramref name="pa"/>/<paramref name="pb"/> on the graded road,
        /// left normals <paramref name="na"/>/<paramref name="nb"/>): inside faces with alpha <paramref name="wa"/>/<paramref name="wb"/>,
        /// the shell's outside, and two wall boxes in <paramref name="solid"/>.
        /// </summary>
        static void Tube(BridgeMesh.Buf draw, BridgeMesh.Buf solid, in LaneSpec la, in LaneSpec lb, float3 pa, float3 pb, float3 na, float3 nb, float wa, float wb, Func<float3, bool> hide = null, Func<float3, bool> over = null, Func<float3, float, float> drop = null)
        {
            bool Hidden(float3 a, float3 b, float3 c, float3 d) => hide != null && hide(a) && hide(b) && hide(c) && hide(d);
            float Wa = RoadConstants.TunnelHalf(la.Half, la.Tube), Wb = RoadConstants.TunnelHalf(lb.Half, lb.Tube), th = RoadConstants.TunnelWallThick;
            var prof = Profile(la); var profB = Wa == Wb ? prof : Profile(lb);
            float3 up = new float3(0, 1, 0);
            // Each piece reaches SeamOverlap past its ends: two pieces meeting at a run or tile cut left a hairline crack the sky showed
            // through (Mosoddentunnelen 2026-12-16).
            var along = math.normalizesafe(pb - pa) * SeamOverlap; pa -= along; pb += along;
            float3 axisA = pa + up * RoadConstants.TunnelWall, axisB = pb + up * RoadConstants.TunnelWall;
            float3 lift = up * (RoadConstants.RoadLift + 1f);
            bool At(int side, float f, float beyond) => hide != null && hide(math.lerp(pa + na * side * (Wa + beyond), pb + nb * side * (Wb + beyond), f) + lift);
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
            for (int j = 0; j + 1 < prof.Count; j++)
            {
                float2 u = prof[j], v = prof[j + 1], ub = profB[j], vb = profB[j + 1];
                float3 a = pa + na * -u.x + up * u.y, b = pa + na * -v.x + up * v.y, c = pb + nb * -vb.x + up * vb.y, d = pb + nb * -ub.x + up * ub.y;
                if (drop != null) { a.y = drop(a, pa.y); b.y = drop(b, pa.y); c.y = drop(c, pb.y); d.y = drop(d, pb.y); }
                var col = j == 0 || j == prof.Count - 2 ? FloorStrip : j == 1 || j == prof.Count - 3 ? Shotcrete : ArchColour;
                bool floor = j == 0 || j == prof.Count - 2;
                // Inside another tube: their union is one open room. A roof wholly under the other's floor is not in its room but closes this one
                // (Bjørvika 2026-12-23: a flat roof 1 m under the next tube's road was left out, a hole beside the road).
                if (!floor && Hidden(a, b, c, d) && (over == null || over(a) || over(b) || over(c) || over(d))) continue;
                // A wall that leaves the other tube along the piece is drawn as it is solid (below), if the part taken away is inside up to its top.
                if ((j == 1 || j == prof.Count - 3) && Wall(u.x > 0 ? -1 : 1, out float f0, out float f1) && (f0 > 0f && hide(a) && hide(b) || f1 < 1f && hide(c) && hide(d)))
                    (a, b, c, d) = (math.lerp(a, d, f0), math.lerp(b, c, f0), math.lerp(b, c, f1), math.lerp(a, d, f1));
                float3 mid = (a + b + c + d) / 4;
                Quad(draw, a, b, c, d, (axisA + axisB) / 2 - mid, WithAlpha(col, wa), WithAlpha(col, wb));
            }
            // The shell's outside: walls from a metre and a half down and the arch, WallThick out. Lit by the same inside weight as the
            // inside: where the tube narrows (a width change, a new run) the narrower tube's outside faces the wider tube's inside,
            // and with alpha 0 it showed there as a sky-lit ring deep in the tunnel (Hagantunnelen 2026-12-09). Seen from outside
            // only at the mouths (TileWorld.UpdateTunnelHoles, _GroundClip), where the weight is near 0.
            List<float2> Shell(in LaneSpec l, float W)
            {
                var p = new List<float2> { new float2(W + th, RoadConstants.RoadLift - 1.5f) };
                Roof(p, l, W + th, RoadConstants.TunnelWall, RoadConstants.TunnelRoofThick(l.Tube));
                p.Add(new float2(-(W + th), RoadConstants.RoadLift - 1.5f));
                return p;
            }
            var outer = Shell(la, Wa); var outerB = Wa == Wb ? outer : Shell(lb, Wb);
            for (int j = 0; j + 1 < outer.Count; j++)
            {
                float2 u = outer[j], v = outer[j + 1], ub = outerB[j], vb = outerB[j + 1];
                float3 a = pa + na * -u.x + up * u.y, b = pa + na * -v.x + up * v.y, c = pb + nb * -vb.x + up * vb.y, d = pb + nb * -ub.x + up * ub.y;
                // Over another tube's roof the shell ends at the floor: its skirt hung as a beam from that tube's ceiling (Bjørvika 2026-12-23).
                if (over != null && j == 0 && (over(a) || over(d))) { a.y = pa.y + RoadConstants.RoadLift; d.y = pb.y + RoadConstants.RoadLift; }
                if (over != null && j == outer.Count - 2 && (over(b) || over(c))) { b.y = pa.y + RoadConstants.RoadLift; c.y = pb.y + RoadConstants.RoadLift; }
                if (drop != null) { a.y = drop(a, pa.y); b.y = drop(b, pa.y); c.y = drop(c, pb.y); d.y = drop(d, pb.y); }
                if (Hidden(a, b, c, d) && (over == null || over(a) || over(b) || over(c) || over(d))) continue;
                // The shell's side reaching into the other tube's lane: that tube's own wall stands behind it.
                if ((j == 0 || j == outer.Count - 2) && hide != null && (hide(math.lerp(a, b, 0.5f)) || hide(math.lerp(d, c, 0.5f)))) continue;
                float3 mid = (a + b + c + d) / 4;
                Quad(draw, a, b, c, d, mid - (axisA + axisB) / 2, WithAlpha(Concrete, wa), WithAlpha(Concrete, wb));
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
                if ((f1 - f0) * len < MinWall && f1 - f0 < 1f) continue;   // the last bit of a wall at a split's nose
                float ea = f0 > 0f ? 0f : 0.3f, eb = f1 < 1f ? 0f : 0.3f;   // the overlap with the next piece only at an uncut end
                float s0 = f0 * len - ea, s1 = f1 * len + eb;
                // Between two tubes nearer than a wall is thick, either one's wall reached into the other's lane: a thin one there.
                float thick = At(side, f0, th) || At(side, (f0 + f1) / 2, th) || At(side, f1, th) ? 0.1f : th;
                float mid = (s0 + s1) / 2, top = y1;
                if (drop != null) foreach (float f in new[] { f0, f1 }) { var q = math.lerp(pa + na * side * Wa, pb + nb * side * Wb, f); top = math.min(top, drop(q + up * RoadConstants.TunnelWall, q.y)); }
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
            /// <summary>A point this close to another tube's inside surface counts as on it, not in it (the same tube's runs meet end to end).</summary>
            public const float Margin = 0.1f;
            /// <summary>How far under another tube's floor a point still counts as in it (the shell's outside reaches 1.5 m down).</summary>
            public const float Below = 2.5f;
            readonly List<(float3 a, float3 b, LaneSpec lanes, int line)> segs = new List<(float3, float3, LaneSpec, int)>();
            readonly Dictionary<long, List<int>> cells = new Dictionary<long, List<int>>();
            static long CellKey(int x, int z) => ((long)x << 32) ^ (uint)z;

            public int Count => segs.Count;

            public void Add(float3 a, float3 b, in LaneSpec lanes, int line)
            {
                int k = segs.Count; segs.Add((a, b, lanes, line));
                float r = RoadConstants.TunnelHalf(lanes.Half, lanes.Tube) + 1f;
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
                    var (a, b, lanes, ln) = segs[k];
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
                    if (lat >= RoadConstants.TunnelHalf(lanes.Half, lanes.Tube) - Margin) continue;
                    float y = math.lerp(a.y, b.y, t);
                    if (q.y > y - below && q.y < y + RoadConstants.TunnelRoofAt(lat, lanes.Half, lanes.Tube) - Margin) return true;
                }
                return false;
            }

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
                if (!cells.TryGetValue(CellKey((int)math.floor(q.x / Cell), (int)math.floor(q.z / Cell)), out var l)) return top;
                foreach (int k in l)
                {
                    var (a, b, lanes, ln) = segs[k];
                    float2 ab = (b - a).xz; float len2 = math.lengthsq(ab);
                    if (ln == line || len2 < 1e-6f) continue;
                    float t = math.dot((q - a).xz, ab) / len2, past = 2f * SeamOverlap / math.sqrt(len2);   // a piece's corners lie SeamOverlap past its ends
                    if (t < -past || t > 1f + past || math.distance(q.xz, a.xz + ab * t) > RoadConstants.TunnelHalf(lanes.Half, lanes.Tube) + RoadConstants.TunnelWallThick) continue;
                    float floor = math.lerp(a.y, b.y, t) + RoadConstants.RoadLift;
                    if (floor > road + RoadAbove) top = math.min(top, floor - 0.15f);
                }
                return top;
            }
        }

        /// <summary>A/B switch for previews and tests: false draws every run's tube whole, inside other tubes too (before 2026-12-12).</summary>
        public static bool SplitRooms = true;

        /// <summary>The tube pieces of <paramref name="lines"/> (tile-relative, <paramref name="o"/> the tile origin) and the mouth out of every portal (<see cref="MouthOut"/>: the collar and the approach).</summary>
        public static TubeRooms Rooms(List<RoadPolyline> lines, double2 o)
        {
            var rooms = new TubeRooms();
            for (int li = 0; li < lines.Count; li++)
            {
                var s = lines[li].Samples;
                if (s == null || s.Count < 2) continue;
                var lanes = lines[li].Lanes;
                float3 P(int i) => new float3((float)(s[i].P.x - o.x), s[i].RoadY, (float)(s[i].P.y - o.y));
                for (int i = 0; i + 1 < s.Count; i++)
                    if (s[i].Tunnel && s[i + 1].Tunnel) rooms.Add(P(i), P(i + 1), lanes, li);
                for (int e = 0; e < 2; e++)
                {
                    int i = e == 0 ? 0 : s.Count - 1, j = e == 0 ? 1 : s.Count - 2;
                    if (!s[i].Portal || !s[i].Tunnel || !s[j].Tunnel) continue;
                    float3 pa = P(i), t = pa - P(j); t.y = 0;
                    rooms.Add(pa, pa + math.normalizesafe(t) * MouthOut, lanes, li);
                }
            }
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
        {
            var p = new double2(q.x + o.x, q.z + o.y);
            var pp = new double2(portal.x + o.x, portal.z + o.y);
            long way = lines[self].Id;
            for (int li = 0; li < lines.Count; li++)
            {
                var line = lines[li];
                if (li == self || line.Id == way || line.Samples == null || line.Samples.Count < 2) continue;
                var s = line.Samples;
                if (PassesPortal(s, pp, portal.y)) continue;
                double reach = RoadConstants.FlatHalf(line.Lanes.Half);
                for (int i = 0; i + 1 < s.Count; i++)
                {
                    if (s[i].Tunnel || s[i + 1].Tunnel) continue;
                    double2 a = s[i].P, ab = s[i + 1].P - a;
                    double l2 = math.max(1e-6, math.lengthsq(ab)), f = math.saturate(math.dot(p - a, ab) / l2);
                    if (math.distance(p, a + ab * f) > reach) continue;
                    float y = math.lerp(s[i].RoadY, s[i + 1].RoadY, (float)f);
                    if (y >= q.y - below && y <= q.y + above) return line.Id;
                }
            }
            return 0;
        }

        /// <summary>
        /// The tube at a run's end sample <paramref name="at"/>: where the way goes on there as a run in a registered tube of another width (RoadGraph.Widen's
        /// steps), both runs' pieces end at the narrower one's walls, so the walls run on without a step.
        /// </summary>
        static LaneSpec Joint(List<RoadPolyline> lines, int li, int at)
        {
            var line = lines[li]; var lanes = line.Lanes; var end = line.Samples[at];
            if (lanes.Tube.Half <= 0f || !end.Tunnel || end.Portal) return lanes;
            foreach (int k in new[] { li - 1, li + 1 })   // a way's runs come in order
            {
                if (k < 0 || k >= lines.Count || lines[k].Id != line.Id || lines[k].Samples == null || lines[k].Samples.Count < 2 || lines[k].Lanes.Tube.Half <= 0f || lines[k].Lanes.Tube.Half >= lanes.Tube.Half) continue;
                var s = lines[k].Samples;
                if (math.distancesq(s[0].P, end.P) < 1e-6 || math.distancesq(s[s.Count - 1].P, end.P) < 1e-6) return new LaneSpec(lanes.Half, lanes.Cut, new TubeShape(lines[k].Lanes.Tube.Half, lanes.Tube.Roof));
            }
            return lanes;
        }

        static (long, long) EndKey(double2 p) => ((long)math.round(p.x * 100), (long)math.round(p.y * 100));

        /// <summary>The next sample's place at each end of a tube run, by the end's place.</summary>
        static Dictionary<(long, long), List<double2>> TubeEnds(List<RoadPolyline> lines)
        {
            var ends = new Dictionary<(long, long), List<double2>>();
            void Add(RoadSample at, RoadSample next)
            {
                if (!at.Tunnel || !next.Tunnel) return;
                if (!ends.TryGetValue(EndKey(at.P), out var l)) ends[EndKey(at.P)] = l = new List<double2>(2);
                l.Add(next.P);
            }
            foreach (var line in lines)
            {
                var s = line.Samples;
                if (s == null || s.Count < 2) continue;
                Add(s[0], s[1]); Add(s[s.Count - 1], s[s.Count - 2]);
            }
            return ends;
        }

        /// <summary>
        /// Where the tube goes on past a run's end (the straightest of the runs meeting there, within 45°, if this run is the straightest for it too: not an
        /// arm at a ring), or the end itself. <paramref name="inner"/>: this run's sample before it.
        /// </summary>
        static double2 Onward(Dictionary<(long, long), List<double2>> ends, RoadSample end, double2 inner)
        {
            if (!end.Tunnel || !ends.TryGetValue(EndKey(end.P), out var l) || l.Count < 2) return end.P;
            double2 Straightest(double2 from)
            {
                double2 t = math.normalizesafe(end.P - from), best = end.P; double top = 0.7;
                foreach (var q in l)
                {
                    double c = math.dot(t, math.normalizesafe(q - end.P));
                    if (c > top) { top = c; best = q; }
                }
                return best;
            }
            var on = Straightest(inner);
            return math.distancesq(Straightest(on), inner) < 1e-6 ? on : end.P;
        }

        /// <summary>
        /// Build the drawn mesh (null without tunnels or galleries in the tile) and the collider mesh (<paramref name="collider"/>)
        /// for a tile's runs. <paramref name="ground"/> (natural ground) picks a gallery's mountain side. With <paramref name="own"/>
        /// a segment is built by the tile that holds its middle, a portal by the tile that holds it (RibbonMesh.Owns).
        /// </summary>
        public static Mesh Build(List<RoadPolyline> lines, Utm33 origin, Func<Utm33, float> ground, out Mesh collider, Bounds25833? own = null)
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
                Func<float3, bool> hide = q => rooms != null && rooms.Inside(q, self), over = q => rooms != null && rooms.Inside(q, self, -RoadConstants.RoadLift);
                Func<float3, float, float> drop = (q, road) => rooms == null ? q.y : rooms.UnderFloor(q, self, road);
                var lanes = line.Lanes;
                float W = RoadConstants.TunnelHalf(lanes.Half, lanes.Tube), th = RoadConstants.TunnelWallThick, crown = RoadConstants.TunnelCrown(lanes.Half, lanes.Tube);
                bool box = lanes.Tube.Box;
                var prof = Profile(lanes);
                LaneSpec first = Joint(lines, li, 0), last = Joint(lines, li, s.Count - 1);
                float3 P(int i) => new float3((float)(s[i].P.x - o.x), s[i].RoadY, (float)(s[i].P.y - o.y));
                float3 Left(int i)
                {
                    // At a run's end the tube goes on in the next run: one normal for both, or a crack opened between them on the outside of a bend.
                    double2 p0 = i > 0 ? s[i - 1].P : Onward(ends, s[0], s[1].P), p1 = i + 1 < s.Count ? s[i + 1].P : Onward(ends, s[i], s[i - 1].P);
                    double2 d = p1 - p0;
                    var t = math.normalizesafe((float2)d, new float2(0, 1));
                    return new float3(-t.y, 0, t.x);
                }
                for (int i = 0; i + 1 < s.Count; i++)
                {
                    if (!RibbonMesh.Owns(own, (s[i].P + s[i + 1].P) * 0.5)) continue;
                    float3 pa = P(i), pb = P(i + 1), na = Left(i), nb = Left(i + 1);
                    if (s[i].Tunnel && s[i + 1].Tunnel)
                    {
                        int v0 = draw.V.Count;
                        Tube(draw, solid, i == 0 ? first : lanes, i + 2 == s.Count ? last : lanes, pa, pb, na, nb, Tunnels.InsideWeight(s[i]), Tunnels.InsideWeight(s[i + 1]), hide, over, drop);
                        // A lamp where the distance along the way passes a multiple of LampSpacing.
                        if (math.floor(s[i].S / LampSpacing) != math.floor(s[i + 1].S / LampSpacing))
                        {
                            float3 c = (pa + pb) / 2 + up * crown;
                            c.y = drop(c, (pa.y + pb.y) / 2) - 0.08f;
                            float2 t2 = math.normalizesafe((pb - pa).xz, new float2(0, 1));
                            draw.Box(c, t2, 0.6f, 0.18f, 0.06f, Lamp, Lamp);
                        }
                        // Never hidden at the mouths, and wherever the ground does not cover the crown: clipped above the ground there, the
                        // roof had a hole (Mosoddentunnelen 2026-12-16: the ground 0.4–1.4 m over the floor for 20 m past the south portal,
                        // the roof cut away beyond MouthOpen). A tube is a closed pipe; where it is out of the ground its shell shows.
                        Utm33 G(float3 q) => new Utm33(origin.E + q.x, origin.N + q.z);
                        bool uncovered = false;
                        for (int k = v0; k < draw.V.Count && !uncovered; k++) uncovered = draw.V[k].Pos.y > ground(G(draw.V[k].Pos));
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
                // Where a run ends inside a way (its width changes, or a tile cut) the next run's tube may be narrower: the ring between
                // the two cross-sections was open, and from the wider tube one looked out through it at the sky and the town
                // (Hagantunnelen 2026-12-09). Each such end gets a cap: CapWidth out from its inside, facing the neighbouring run
                // (behind the neighbour's walls when it is as wide or wider).
                int caps0 = draw.V.Count;   // caps are part of the closed pipe: never hidden above the ground (2026-12-16)
                for (int e = 0; e < 2; e++)
                {
                    int i = e == 0 ? 0 : s.Count - 1, j = e == 0 ? 1 : s.Count - 2;
                    if (!s[i].Tunnel || !s[j].Tunnel || s[i].Portal || !RibbonMesh.Owns(own, s[i].P)) continue;
                    bool wayEnd = s[i].S <= 0.01f || s[i].S >= line.WayLength - 0.01f;
                    if (wayEnd && rooms == null) continue;
                    float3 pc = P(i), nc = Left(i), away = math.normalizesafe(pc - P(j));
                    var col = WithAlpha(Shotcrete, Tunnels.InsideWeight(s[i]));
                    float3 X(float2 q) => pc + nc * -q.x + up * q.y;
                    float2 OutDir(float2 q) => box ? (math.abs(q.x) >= W - 1e-3f ? new float2(math.sign(q.x), q.y >= crown - 1e-3f ? 1 : 0) : new float2(0, 1)) : q.y <= RoadConstants.TunnelWall + 1e-3f ? new float2(math.sign(q.x), 0) : math.normalizesafe(q - new float2(0, RoadConstants.TunnelWall));
                    for (int k = 1; k + 2 < prof.Count; k++)
                    {
                        float2 u = prof[k], v = prof[k + 1];
                        if (!wayEnd)
                        {
                            Quad(draw, X(u), X(v), X(v + OutDir(v) * CapWidth), X(u + OutDir(u) * CapWidth), away, col, col);
                            continue;
                        }
                        // A way's end at a joint (2026-12-12, Steinbergtunnelen: the two-way tube ends where two narrower one-way tubes
                        // begin, and the step between the cross-sections was open to the sky at the crown): a ring CapWidth in from
                        // this tube's inside, except where the tubes going on cover it (probed just past the joint, a little in from
                        // the wall, so a tube going on as wide hides all of it).
                        float2 ui = u - OutDir(u) * CapWidth, vi = v - OutDir(v) * CapWidth;
                        bool Covered(float2 q) => rooms.Inside(X(q - OutDir(q) * 0.15f) + away * 0.3f, self);
                        if (Covered(u) && Covered(v) && Covered(ui) && Covered(vi)) continue;
                        Quad(draw, X(u), X(v), X(vi), X(ui), away, col, col);
                        Quad(draw, X(u), X(v), X(vi), X(ui), -away, col, col);
                    }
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
                    Func<float3, bool> collarHide = q =>
                    {
                        if (hide(q)) return true;
                        long by = OtherRoadAt(lines, li, o, q, 2f, crown, pa);
                        if (by == 0) return false;
                        cutBy = by; return true;
                    };
                    Tube(draw, solid, lanes, lanes, pa, pb, n, n, 0f, 0f, collarHide);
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
                    for (int face = 0; face < 2; face++)
                    {
                        float3 c = pb - t * face;   // front (looking out) and back, a metre into the rock
                        float3 outward = face == 0 ? t : -t;
                        for (int j = 1; j + 2 < prof.Count; j++)
                        {
                            float2 u = prof[j], v = prof[j + 1], uo = OuterOf(u), vo = OuterOf(v);
                            float3 A(float2 q) => c + n * -q.x + up * q.y;
                            if (hide(A(u)) && hide(A(v)) && hide(A(vo)) && hide(A(uo))) continue;   // inside the next tube's room
                            Quad(draw, A(u), A(v), A(vo), A(uo), outward, Concrete, Concrete);
                        }
                    }
                    // Top and sides of the face slab.
                    float3 F(float lat, float h, int back) => pb - t * back + n * -lat + up * h;
                    Quad(draw, F(R, top, 0), F(-R, top, 0), F(-R, top, 1), F(R, top, 1), up, Concrete, Concrete);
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
                                long by = OtherRoadAt(lines, li, o, pb - t * cz + n * -side * (W + FaceWidth * cx) + up * bottom, 0f, top - bottom, pa);
                                if (by != 0) { onRoad = true; cutBy = by; }
                            }
                        if (inRoom || onRoad) continue;
                        Quad(draw, F(side * R, bottom, 0), F(side * R, top, 0), F(side * R, top, 1), F(side * R, bottom, 1), -n * side, Concrete, Concrete);
                        solid.Box(bc, t.xz, 0.5f, FaceWidth / 2, (top - bottom) / 2, Concrete, Concrete);
                    }
                    if (Portals != null) lock (Portals) Portals.Add((pa.x + o.x, pa.z + o.y, pa.y, line.Id, cutBy));
                    mouth.Add((f0, draw.V.Count));
                }
            }
            collider = solid.V.Count > 0 ? BridgeMesh.ToMesh(solid, "TunnelSolids") : null;
            if (draw.V.Count + open.V.Count == 0) return null;
            // UV0.x: the natural ground over each tube vertex (Rally/Tunnel hides what is above it while the camera is outside every
            // tube: a shallow tunnel or an underpass stays under the surface). Galleries stand on the ground: never hidden.
            int tubeVerts = draw.V.Count;
            var groundY = new List<Vector2>(tubeVerts + open.V.Count);
            foreach (var v in draw.V) groundY.Add(new Vector2(ground(new Utm33(origin.E + v.Pos.x, origin.N + v.Pos.z)), 0));
            foreach (var (from, to) in mouth) for (int i = from; i < to; i++) groundY[i] = new Vector2(NeverHidden, 0);
            for (int i = 0; i < open.V.Count; i++) groundY.Add(new Vector2(NeverHidden, 0));
            var mesh = BridgeMesh.ToMesh(draw, open, "Tunnels");
            mesh.SetUVs(0, groundY);
            return mesh;
        }
    }
}
