using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.World
{
    /// <summary>
    /// Original low-poly boat models (tasks/plan_20261216_boats.md), built in code, one mesh per model variant for Rally/Boats
    /// (vertex colour, flat shaded, drawn instanced by BoatLayer). Object space: x starboard, y up, z forward (bow), the waterline
    /// at y 0, the keel at −draft. Models: motorboat (console, windscreen, outboard), small sailboat (cabin, mast, boom; sails set
    /// to port or starboard when sailing), dinghy (open, outboard), rowing boat (wood, thwarts; oars and a rower when rowing),
    /// canoe (paddler), sjark-style fishing boat (wheelhouse, mast). Covered: the hull under a ridged tarp (blue, white, green).
    /// The cradle (stored boats) is a unit-high stand scaled to the ground by the layer.
    /// </summary>
    public static class BoatMesh
    {
        static readonly Color[] Hulls = { new Color(0.90f, 0.90f, 0.88f), new Color(0.13f, 0.19f, 0.36f), new Color(0.62f, 0.13f, 0.10f), new Color(0.16f, 0.33f, 0.24f) };
        static readonly Color[] Tarps = { new Color(0.13f, 0.30f, 0.66f), new Color(0.86f, 0.87f, 0.85f), new Color(0.19f, 0.40f, 0.22f) };
        static readonly Color Bottom = new Color(0.42f, 0.11f, 0.09f), Deck = new Color(0.74f, 0.71f, 0.64f), Inside = new Color(0.80f, 0.80f, 0.78f),
            Wood = new Color(0.55f, 0.37f, 0.21f), Glass = new Color(0.10f, 0.13f, 0.16f), Steel = new Color(0.62f, 0.64f, 0.66f), Black = new Color(0.08f, 0.08f, 0.09f),
            Sail = new Color(0.94f, 0.94f, 0.92f), SailCover = new Color(0.12f, 0.22f, 0.45f), Jacket = new Color(0.85f, 0.55f, 0.10f), Skin = new Color(0.80f, 0.62f, 0.50f),
            Cradle = new Color(0.25f, 0.30f, 0.38f);

        sealed class B
        {
            public readonly List<Vector3> P = new List<Vector3>();
            public readonly List<Vector3> N = new List<Vector3>();
            public readonly List<Color> C = new List<Color>();
            public readonly List<int> I = new List<int>();
            public void Tri(float3 a, float3 b, float3 c, Color col)
            {
                var n = math.normalizesafe(math.cross(b - a, c - a), new float3(0, 1, 0));
                int i = P.Count;
                P.Add(a); P.Add(b); P.Add(c);
                for (int k = 0; k < 3; k++) { N.Add(n); C.Add(col); }
                I.Add(i); I.Add(i + 1); I.Add(i + 2);
            }
            public void Quad(float3 a, float3 b, float3 c, float3 d, Color col) { Tri(a, b, c, col); Tri(a, c, d, col); }
            /// <summary>An axis-aligned box from min to max.</summary>
            public void Box(float3 lo, float3 hi, Color col)
            {
                float3 a = lo, g = hi;
                float3 b = new float3(g.x, a.y, a.z), c = new float3(g.x, a.y, g.z), d = new float3(a.x, a.y, g.z);
                float3 e = new float3(a.x, g.y, a.z), f = new float3(g.x, g.y, a.z), h = new float3(a.x, g.y, g.z);
                Quad(a, e, f, b, col); Quad(b, f, g, c, col); Quad(c, g, h, d, col); Quad(d, h, e, a, col); Quad(e, h, g, f, col); Quad(a, b, c, d, col);
            }
            /// <summary>A thin beam from p to q (square section, half size r).</summary>
            public void Beam(float3 p, float3 q, float r, Color col)
            {
                float3 d = math.normalizesafe(q - p), u = math.abs(d.y) > 0.9f ? new float3(1, 0, 0) : new float3(0, 1, 0);
                float3 s = math.normalizesafe(math.cross(d, u)) * r, t = math.normalizesafe(math.cross(d, s)) * r;
                float3[] o = { s + t, s - t, -s - t, -s + t };
                for (int k = 0; k < 4; k++) Quad(p + o[k], q + o[k], q + o[(k + 1) % 4], p + o[(k + 1) % 4], col);
            }
            public Mesh Finish(string name)
            {
                var m = new Mesh { name = name, indexFormat = IndexFormat.UInt16 };
                m.SetVertices(P); m.SetNormals(N); m.SetColors(C); m.SetTriangles(I, 0);
                m.RecalculateBounds();
                m.UploadMeshData(true);
                return m;
            }
        }

        /// <summary>The section stations of a hull: half beam, sheer (gunwale height) and keel depth along t 0 (stern) … 1 (bow).</summary>
        static void Station(float t, float len, float beam, float sheer, float draft, bool canoe, out float z, out float w, out float y, out float k)
        {
            z = (t - 0.5f) * len;
            w = canoe ? beam * 0.5f * math.pow(math.max(0.02f, math.sin(math.PI * t)), 0.6f)
                : beam * 0.5f * (t < 0.55f ? 0.86f + 0.14f * t / 0.55f : math.sqrt(math.max(0.004f, 1f - math.pow((t - 0.55f) / 0.45f, 2f))));
            y = sheer * (1f + 0.25f * t * t);
            k = -draft * (t < 0.8f ? 1f : math.lerp(1f, 0.15f, (t - 0.8f) / 0.2f));
        }

        /// <summary>The hull: sides (colour above the waterline, antifouling below), transom, and a deck (closed) or a floor (open).</summary>
        static void Hull(B b, float len, float beam, float sheer, float draft, Color hull, bool open, bool canoe, Color deckColour)
        {
            const int n = 9;
            var sec = new float3[n][];
            for (int i = 0; i < n; i++)
            {
                float t = i / (n - 1f);
                Station(t, len, beam, sheer, draft, canoe, out float z, out float w, out float y, out float k);
                sec[i] = new[]
                {
                    new float3(-w, y, z), new float3(-w * 0.97f, 0f, z), new float3(-w * 0.75f, k * 0.45f, z), new float3(0, k, z),
                    new float3(w * 0.75f, k * 0.45f, z), new float3(w * 0.97f, 0f, z), new float3(w, y, z),
                };
            }
            for (int i = 0; i + 1 < n; i++)
                for (int j = 0; j < 6; j++)
                {
                    var col = j == 0 || j == 5 ? hull : Bottom;
                    b.Quad(sec[i][j], sec[i + 1][j], sec[i + 1][j + 1], sec[i][j + 1], col);
                }
            // transom (a canoe's stern is pointed: none)
            if (!canoe) for (int j = 1; j < 6; j++) b.Tri(sec[0][0], sec[0][j + 1], sec[0][j], j <= 1 || j >= 5 ? hull : Bottom);
            if (!open)
                for (int i = 0; i + 1 < n; i++) b.Quad(sec[i][0], sec[i][6], sec[i + 1][6], sec[i + 1][0], deckColour);
            else
            {
                // floor boards a little above the chines; the shader draws the hull's inside (cull off)
                for (int i = 1; i + 2 < n; i++)
                {
                    float3 a = sec[i][2], c = sec[i + 1][2], d = sec[i + 1][4], e = sec[i][4];
                    a.y = c.y = d.y = e.y = draft * -0.15f;
                    b.Quad(a, e, d, c, deckColour);
                }
                // gunwale rail
                for (int i = 0; i + 1 < n; i++) { b.Beam(sec[i][0], sec[i + 1][0], 0.03f, deckColour); b.Beam(sec[i][6], sec[i + 1][6], 0.03f, deckColour); }
            }
        }

        /// <summary>A tarp over the hull: a ridge from stern to bow <paramref name="rise"/> m over the gunwale, sides down to just outside it.</summary>
        static void Tarp(B b, float len, float beam, float sheer, float draft, float rise, Color tarp)
        {
            const int n = 9;
            float3 pl = default, pr = default, pc = default;
            for (int i = 0; i < n; i++)
            {
                float t = i / (n - 1f);
                Station(t, len, beam, sheer, draft, false, out float z, out float w, out float y, out _);
                w += 0.05f;
                float ridge = y + rise * math.sqrt(math.max(0.05f, math.sin(math.PI * math.clamp(t * 1.1f, 0.05f, 0.95f))));
                float3 l = new float3(-w, y - 0.08f, z), r = new float3(w, y - 0.08f, z), c = new float3(0, ridge, z);
                if (i > 0) { b.Quad(pl, pc, c, l, tarp); b.Quad(pc, pr, r, c, tarp); }
                else b.Tri(l, c, r, tarp);
                pl = l; pr = r; pc = c;
            }
        }

        static void Person(B b, float3 seat, float yaw, Color jacket)
        {
            b.Box(seat + new float3(-0.2f, 0, -0.13f), seat + new float3(0.2f, 0.55f, 0.13f), jacket);
            b.Box(seat + new float3(-0.1f, 0.58f, -0.1f), seat + new float3(0.1f, 0.8f, 0.1f), Skin);
        }

        /// <summary>The model of a kind in a state; <paramref name="colour"/>: the hull colour (or the tarp colour when covered); <paramref name="side"/> +1 / −1: the boom's side when sailing.</summary>
        public static Mesh Build(BoatKind kind, BoatState state, int colour, int side = 1)
        {
            var b = new B();
            float len = BoatRules.Length(kind), beam = BoatRules.Beam(kind), draft = BoatRules.Draft(kind);
            bool covered = state == BoatState.Covered || state == BoatState.OnLand;
            var hull = Hulls[colour & 3];
            if (covered) hull = Hulls[0];
            var tarp = Tarps[math.clamp(colour, 0, 2)];
            switch (kind)
            {
                case BoatKind.Motorboat:
                {
                    float sheer = 0.75f;
                    Hull(b, len, beam, sheer, draft, hull, false, false, Deck);
                    if (covered) { Tarp(b, len, beam, sheer, draft, 1.0f, tarp); break; }
                    b.Box(new float3(-0.5f, sheer, -0.2f), new float3(0.5f, sheer + 0.85f, 0.5f), Inside);                       // console
                    b.Quad(new float3(-0.55f, sheer + 0.85f, 0.5f), new float3(-0.55f, sheer + 1.25f, 0.65f), new float3(0.55f, sheer + 1.25f, 0.65f), new float3(0.55f, sheer + 0.85f, 0.5f), Glass);   // windscreen
                    b.Box(new float3(-0.22f, sheer - 0.7f, -len * 0.5f - 0.35f), new float3(0.22f, sheer + 0.15f, -len * 0.5f + 0.05f), Black);   // outboard
                    break;
                }
                case BoatKind.Sailboat:
                {
                    float sheer = 0.9f, mastZ = len * 0.12f, mastH = 11f;
                    Hull(b, len, beam, sheer, draft, hull, false, false, Deck);
                    b.Box(new float3(-0.18f, -draft - 1.1f, -0.6f), new float3(0.18f, -draft, 0.4f), Bottom);   // fin keel
                    if (covered) { Tarp(b, len, beam, sheer, draft, 1.2f, tarp); break; }   // mast down for the winter
                    b.Box(new float3(-beam * 0.3f, sheer, -0.6f), new float3(beam * 0.3f, sheer + 0.5f, len * 0.22f), Inside);   // cabin
                    b.Box(new float3(-beam * 0.31f, sheer + 0.25f, 0.2f), new float3(beam * 0.31f, sheer + 0.4f, len * 0.18f), Glass);   // cabin windows
                    var foot = new float3(0, sheer + 0.5f, mastZ);
                    var top = foot + new float3(0, mastH, 0);
                    b.Beam(foot, top, 0.07f, Steel);
                    b.Beam(top, new float3(0, sheer, len * 0.5f - 0.1f), 0.015f, Steel);   // forestay
                    b.Beam(top, new float3(0, sheer + 0.3f, -len * 0.5f + 0.2f), 0.015f, Steel);   // backstay
                    float boomLen = len * 0.42f;
                    if (state == BoatState.Sailing)
                    {
                        float a = math.radians(28f) * side;   // eased out to leeward
                        var boomEnd = foot + new float3(math.sin(a) * boomLen, 0.9f, -math.cos(a) * boomLen);
                        b.Beam(foot + new float3(0, 0.9f, 0), boomEnd, 0.05f, Steel);
                        var belly = new float3(side * 0.35f, 0, 0);
                        b.Tri(top, foot + new float3(0, 1f, 0) + belly * 0.5f, boomEnd + new float3(0, 0.1f, 0), Sail);   // main
                        b.Tri(top + new float3(0, -1.2f, 0), new float3(0, sheer + 0.2f, len * 0.5f - 0.15f), foot + new float3(side * 1.1f, 0.6f, -0.8f), Sail);   // jib
                    }
                    else
                    {
                        var boomEnd = foot + new float3(0, 0.9f, -boomLen);
                        b.Beam(foot + new float3(0, 0.9f, 0), boomEnd, 0.05f, Steel);
                        b.Box(new float3(-0.14f, sheer + 1.45f, mastZ - boomLen), new float3(0.14f, sheer + 1.75f, mastZ - 0.1f), SailCover);   // furled main under its cover
                    }
                    break;
                }
                case BoatKind.Dinghy:
                {
                    float sheer = 0.45f;
                    Hull(b, len, beam, sheer, draft, hull, !covered, false, covered ? Deck : Inside);
                    if (covered) { Tarp(b, len, beam, sheer, draft, 0.5f, tarp); break; }
                    b.Box(new float3(-beam * 0.45f, 0.1f, -0.2f), new float3(beam * 0.45f, 0.25f, 0.15f), Inside);   // thwart
                    b.Box(new float3(-0.15f, sheer - 0.5f, -len * 0.5f - 0.3f), new float3(0.15f, sheer + 0.15f, -len * 0.5f + 0.02f), Black);   // outboard
                    break;
                }
                case BoatKind.Rowboat:
                {
                    float sheer = 0.4f;
                    Hull(b, len, beam, sheer, draft, Wood, !covered, false, covered ? Deck : Wood * 0.85f);
                    if (covered) { Tarp(b, len, beam, sheer, draft, 0.4f, tarp); break; }
                    for (int k = -1; k <= 1; k++) b.Box(new float3(-beam * 0.42f, 0.12f, k * 0.9f - 0.08f), new float3(beam * 0.42f, 0.18f, k * 0.9f + 0.08f), Wood * 0.8f);   // thwarts
                    if (state == BoatState.Rowing)
                    {
                        Person(b, new float3(0, 0.18f, 0f), 0f, Jacket);
                        for (int s = -1; s <= 1; s += 2) b.Beam(new float3(s * 0.2f, 0.55f, 0.1f), new float3(s * 1.7f, -0.05f, -0.2f), 0.025f, Wood * 1.2f);   // oars
                    }
                    break;
                }
                case BoatKind.Canoe:
                {
                    float sheer = 0.3f;
                    Hull(b, len, beam, sheer, draft, hull, true, true, Inside);
                    if (state == BoatState.Rowing)
                    {
                        Person(b, new float3(0, 0.02f, -len * 0.25f), 0f, Jacket);
                        Person(b, new float3(0, 0.02f, len * 0.22f), 0f, new Color(0.20f, 0.45f, 0.70f));
                        b.Beam(new float3(0.25f, 0.5f, -len * 0.25f + 0.1f), new float3(0.55f, -0.3f, -len * 0.25f - 0.2f), 0.025f, Wood);
                    }
                    break;
                }
                default:   // fishing boat (sjark)
                {
                    float sheer = 1.3f;
                    Hull(b, len, beam, sheer, draft, hull, false, false, Deck * 0.8f);
                    b.Box(new float3(-beam * 0.32f, sheer, -len * 0.2f), new float3(beam * 0.32f, sheer + 2.0f, len * 0.08f), Hulls[0]);   // wheelhouse
                    b.Box(new float3(-beam * 0.33f, sheer + 1.3f, -len * 0.2f + 0.1f), new float3(beam * 0.33f, sheer + 1.7f, len * 0.085f), Glass);   // windows
                    b.Beam(new float3(0, sheer + 2f, 0), new float3(0, sheer + 5.5f, 0), 0.06f, Steel);   // mast
                    b.Beam(new float3(0, sheer + 3.8f, 0), new float3(0, sheer + 1.2f, len * 0.4f), 0.04f, Steel);   // derrick
                    b.Box(new float3(-beam * 0.5f, sheer, -len * 0.5f + 0.2f), new float3(beam * 0.5f, sheer + 0.15f, -len * 0.5f + 0.5f), Black);   // rail aft
                    break;
                }
            }
            return b.Finish($"Boat {kind} {state} {colour}{(state == BoatState.Sailing ? side > 0 ? " stbd" : " port" : "")}");
        }

        /// <summary>A pier deck piece: 1 m wide (x −0.5 … 0.5), 1 m long (z 0 … 1), deck at y 0, pontoon 0.35 m deep; scaled per segment by the layer.</summary>
        public static Mesh BuildPier()
        {
            var b = new B();
            b.Box(new float3(-0.5f, -0.06f, 0f), new float3(0.5f, 0f, 1f), new Color(0.52f, 0.45f, 0.36f));   // weathered boards
            b.Box(new float3(-0.46f, -0.35f, 0f), new float3(0.46f, -0.06f, 1f), new Color(0.35f, 0.36f, 0.37f));
            return b.Finish("Boat pier");
        }

        /// <summary>A unit-high cradle (y 0 … 1): four legs and two cross bearers, for a stored hull of the given length.</summary>
        public static Mesh BuildCradle()
        {
            var b = new B();
            const float hx = 0.8f, hz = 1.4f;
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                    b.Box(new float3(sx * hx - 0.05f, 0, sz * hz - 0.05f), new float3(sx * hx + 0.05f, 1f, sz * hz + 0.05f), Cradle);
            for (int sz = -1; sz <= 1; sz += 2) b.Box(new float3(-hx - 0.1f, 0.88f, sz * hz - 0.06f), new float3(hx + 0.1f, 1f, sz * hz + 0.06f), Cradle);
            b.Box(new float3(-0.08f, 0.88f, -hz), new float3(0.08f, 1f, hz), Wood);   // keel block
            return b.Finish("Boat cradle");
        }
    }
}
