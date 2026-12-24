using System;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.World
{
    /// <summary>A lamp's colour.</summary>
    public enum LampColour : byte { Red, Amber, Green }

    /// <summary>One lamp of a tile's lamp mesh: whose head it is, its colour and its vertices (start, count) for the colour updates.</summary>
    public struct LampRef
    {
        public TrafficPlant Plant;
        public PlacedHead Head;
        public LampColour Colour;
        /// <summary>The lamp's index in its head (0 = top / left): the second lamp of a red flash lights in the other half.</summary>
        public byte Index;
        public int Start, Count;
    }

    /// <summary>
    /// The geometry of a tile's traffic signals for the Rally/Tunnel shader (vertex colours; alpha 1 = emissive): a grey pole
    /// (sunk <see cref="SignMesh.PostSink"/> m), an arm over the road for gantry-mounted heads, black head housings with their
    /// lamps. Two meshes: the static one (poles, arms, housings) and the lamps, whose colours <see cref="SignalLayer"/> rewrites
    /// when a phase changes (<see cref="Colour"/>). Lamps are 200 mm discs (arrows for arrow heads) a hair in front of the
    /// housing. Positions relative to the tile origin (x = E, z = N, y = height).
    /// </summary>
    public static class SignalMesh
    {
        public const float PoleRadius = 0.055f, PoleHeight = 3.6f, OverheadHeight = 6.2f, ArmRadius = 0.06f;
        public const float HeadWidth = 0.32f, HeadDepth = 0.22f, LampPitch = 0.3f, LampRadius = 0.1f;
        /// <summary>Bottom of the vehicle heads on a plain pole and of the pedestrian heads.</summary>
        public const float VehicleBottom = 2.4f, PedestrianBottom = 1.75f;
        static readonly Color PoleColour = new Color(0.55f, 0.57f, 0.57f, 0f), HousingColour = new Color(0.07f, 0.07f, 0.07f, 0f);

        /// <summary>A lamp's vertex colour: lit (emissive) or dark (a dull lens lit like the world).</summary>
        public static Color Colour(LampColour c, bool lit)
        {
            switch (c)
            {
                case LampColour.Red: return lit ? new Color(1f, 0.12f, 0.06f, 1f) : new Color(0.22f, 0.05f, 0.04f, 0f);
                case LampColour.Amber: return lit ? new Color(1f, 0.6f, 0.06f, 1f) : new Color(0.22f, 0.15f, 0.04f, 0f);
                default: return lit ? new Color(0.2f, 1f, 0.6f, 1f) : new Color(0.04f, 0.18f, 0.12f, 0f);
            }
        }

        /// <summary>Is lamp <paramref name="r"/> lit in head state <paramref name="s"/>?</summary>
        public static bool Lit(in LampRef r, SignalState s)
        {
            switch (s)
            {
                case SignalState.Red: return r.Colour == LampColour.Red;
                case SignalState.RedAmber: return r.Colour == LampColour.Red || r.Colour == LampColour.Amber;
                case SignalState.Green: return r.Colour == LampColour.Green;
                case SignalState.Amber: return r.Colour == LampColour.Amber;
                // A flasher's lamps take turns (a lone lamp blinks); a main head flashing (a dark plant's) blinks its red only.
                case SignalState.FlashOn: return Flasher(r) ? r.Index % 2 == 0 : r.Colour == LampColour.Red;
                case SignalState.FlashOff: return Flasher(r) && r.Index % 2 == 1;
            }
            return false;
        }

        static bool Flasher(in LampRef r) => r.Head != null && (r.Head.Kind == SignalHeadKind.RedFlash || r.Head.Kind == SignalHeadKind.AmberFlash);

        /// <summary>The lamp colours of a head, top (or left) first.</summary>
        public static LampColour[] Lamps(SignalHeadKind kind, int n)
        {
            switch (kind)
            {
                case SignalHeadKind.RedFlash: return Fill(LampColour.Red, n);
                case SignalHeadKind.AmberFlash: return Fill(LampColour.Amber, n);
                case SignalHeadKind.Pedestrian: return n >= 2 ? new[] { LampColour.Red, LampColour.Green } : new[] { LampColour.Green };
            }
            if (n >= 4) return new[] { LampColour.Red, LampColour.Amber, LampColour.Green, LampColour.Green };
            if (n == 3) return new[] { LampColour.Red, LampColour.Amber, LampColour.Green };
            if (n == 2) return new[] { LampColour.Amber, LampColour.Green };
            return new[] { LampColour.Green };
        }

        static LampColour[] Fill(LampColour c, int n) { var a = new LampColour[math.max(1, n)]; for (int i = 0; i < a.Length; i++) a[i] = c; return a; }

        sealed class Builder
        {
            public readonly List<Vector3> V = new List<Vector3>(); public readonly List<Vector3> N = new List<Vector3>();
            public readonly List<Color> C = new List<Color>(); public readonly List<int> T = new List<int>();
            public int Add(float3 p, float3 n, Color c) { V.Add(p); N.Add(n); C.Add(c); return V.Count - 1; }
            /// <summary>The triangle a, b, c wound front-facing towards <paramref name="n"/> (Unity: clockwise seen from the front).</summary>
            public void Tri(int a, int b, int c, float3 n)
            {
                if (math.dot(math.cross((float3)V[b] - (float3)V[a], (float3)V[c] - (float3)V[a]), n) >= 0) { T.Add(a); T.Add(b); T.Add(c); }
                else { T.Add(a); T.Add(c); T.Add(b); }
            }
            public void Quad(int a, int b, int c, int d, float3 n) { Tri(a, b, c, n); Tri(a, c, d, n); }
            /// <param name="changes">its colours are set again later (the lamps): it keeps its copy in the heap</param>
            public Mesh ToMesh(string name, bool changes = false)
            {
                var mesh = new Mesh { name = name, indexFormat = V.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                mesh.SetVertices(V); mesh.SetNormals(N); mesh.SetColors(C);
                mesh.SetTriangles(T, 0, false);
                mesh.RecalculateBounds();
                if (!changes && !UnityEngine.Application.isEditor) mesh.UploadMeshData(true);   // only drawn: no copy kept in the heap
                return mesh;
            }
        }

        /// <summary>
        /// Builds the static mesh and the lamp mesh of <paramref name="plants"/> relative to <paramref name="origin"/> (both null when
        /// there is no pole); <paramref name="lamps"/> receives every lamp, its vertices in the lamp mesh.
        /// </summary>
        public static (Mesh body, Mesh lamps) Build(IReadOnlyList<TrafficPlant> plants, Utm33 origin, Func<Utm33, float> ground, List<LampRef> lamps)
        {
            var body = new Builder();
            var glass = new Builder();
            foreach (var plant in plants)
                foreach (var pole in plant.Poles)
                {
                    var foot = new float3((float)(pole.Position.E - origin.E), ground(pole.Position), (float)(pole.Position.N - origin.N));
                    var toRoad = Flat(pole.ToRoad);
                    bool over = pole.Arm > 0;
                    float top = over ? OverheadHeight : PoleHeight;
                    Tube(body, foot + new float3(0, -SignMesh.PostSink, 0), foot + new float3(0, top, 0), PoleRadius * (over ? 1.6f : 1f), 8, PoleColour);
                    float3 armEnd = foot + toRoad * pole.Arm + new float3(0, top - 0.25f, 0);
                    if (over) Tube(body, foot + new float3(0, top - 0.25f, 0), armEnd, ArmRadius, 6, PoleColour);
                    int vehicles = 0, peds = 0;
                    foreach (var h in pole.Heads) if (h.Kind == SignalHeadKind.Pedestrian) peds++; else vehicles++;
                    int vi = 0, pi = 0;
                    foreach (var h in pole.Heads)
                    {
                        var facing = Flat(h.Facing);
                        var right = math.cross(new float3(0, 1, 0), facing);
                        var colours = Lamps(h.Kind, h.Lamps);
                        bool row = h.Kind == SignalHeadKind.RedFlash && colours.Length == 2;   // the two lamps side by side
                        float height = (row ? 1 : colours.Length) * LampPitch + 0.08f, width = row ? 2 * LampPitch + 0.06f : HeadWidth;
                        float3 centre;
                        if (h.Kind == SignalHeadKind.Pedestrian)
                        {
                            float side = (math.dot(right, toRoad) > 0 ? -1f : 1f) * pi++ * (width + 0.06f);   // away from the road, as below
                            centre = foot + facing * (PoleRadius + HeadDepth / 2) + right * side + new float3(0, PedestrianBottom + height / 2, 0);
                        }
                        else if (over)
                        {
                            float along = (vi++ - (vehicles - 1) / 2f) * (width + 0.1f);
                            centre = armEnd + toRoad * along + new float3(0, -ArmRadius - height / 2, 0);
                        }
                        else
                        {
                            // Side by side heads step away from the road, never over its shoulder (survey 2026-12-15: two heads centred
                            // on a pole 0.6 m beyond the flat band hung 0.25 m from it at 2.4 m, "signals overhead" 55).
                            float away = math.dot(right, toRoad) > 0 ? -1f : 1f;
                            float side = away * vi++ * (width + 0.06f);
                            centre = foot + facing * (PoleRadius + HeadDepth / 2) + right * side + new float3(0, VehicleBottom + height / 2, 0);
                        }
                        Box(body, centre, facing, right, width, height, HeadDepth, HousingColour);
                        for (int j = 0; j < colours.Length; j++)
                        {
                            float3 at = row ? centre + right * ((j - 0.5f) * LampPitch) : centre + new float3(0, (colours.Length - 1) / 2f * LampPitch - j * LampPitch, 0);
                            at += facing * (HeadDepth / 2 + 0.004f);
                            int start = glass.V.Count;
                            Lamp(glass, at, facing, right, h.Kind, Colour(colours[j], false));
                            lamps?.Add(new LampRef { Plant = plant, Head = h, Colour = colours[j], Index = (byte)j, Start = start, Count = glass.V.Count - start });
                        }
                    }
                }
            if (body.V.Count == 0) return (null, null);
            return (body.ToMesh("Signals"), glass.ToMesh("Signal lamps", true));
        }

        static float3 Flat(double2 d) => math.normalizesafe(new float3((float)d.x, 0, (float)d.y), new float3(1, 0, 0));

        /// <summary>A disc of <see cref="LampRadius"/> facing <paramref name="facing"/>, or an arrow for an arrow head's lamps.</summary>
        static void Lamp(Builder b, float3 at, float3 facing, float3 right, SignalHeadKind kind, Color c)
        {
            var up = new float3(0, 1, 0);
            if (kind == SignalHeadKind.ArrowLeft || kind == SignalHeadKind.ArrowRight || kind == SignalHeadKind.ArrowStraight)
            {
                // seen from the front, "right" points to the viewer's left: the arrow's point is along `dir` in the face plane
                float3 dir = kind == SignalHeadKind.ArrowStraight ? up : kind == SignalHeadKind.ArrowLeft ? right : -right;
                float3 side = math.cross(facing, dir);
                float r = LampRadius;
                int t0 = b.Add(at + dir * r, facing, c), t1 = b.Add(at + side * r * 0.75f, facing, c), t2 = b.Add(at - side * r * 0.75f, facing, c);
                b.Tri(t0, t1, t2, facing);
                int s0 = b.Add(at + side * r * 0.3f, facing, c), s1 = b.Add(at - side * r * 0.3f, facing, c);
                int s2 = b.Add(at - side * r * 0.3f - dir * r, facing, c), s3 = b.Add(at + side * r * 0.3f - dir * r, facing, c);
                b.Quad(s0, s1, s2, s3, facing);
                return;
            }
            int centre = b.Add(at, facing, c);
            const int sides = 10;
            int ring = b.V.Count;
            for (int i = 0; i < sides; i++)
            {
                float a = i * math.PI * 2 / sides;
                b.Add(at + (right * math.cos(a) + up * math.sin(a)) * LampRadius, facing, c);
            }
            for (int i = 0; i < sides; i++) b.Tri(centre, ring + i, ring + (i + 1) % sides, facing);
        }

        static void Box(Builder b, float3 c, float3 facing, float3 right, float w, float h, float d, Color col)
        {
            var up = new float3(0, 1, 0);
            float3 ax = facing * (d / 2), ay = up * (h / 2), az = right * (w / 2);
            float3[] n = { facing, -facing, up, -up, right, -right };
            float3[] o = { ax, -ax, ay, -ay, az, -az };
            float3[] e1 = { ay, ay, az, az, ax, ax }, e2 = { az, az, ax, ax, ay, ay };
            for (int f = 0; f < 6; f++)
            {
                var centre = c + o[f];
                int k = b.V.Count;
                b.Add(centre - e1[f] - e2[f], n[f], col); b.Add(centre + e1[f] - e2[f], n[f], col); b.Add(centre + e1[f] + e2[f], n[f], col); b.Add(centre - e1[f] + e2[f], n[f], col);
                b.Quad(k, k + 1, k + 2, k + 3, n[f]);
            }
        }

        static void Tube(Builder b, float3 a, float3 c, float r, int sides, Color col)
        {
            var axis = math.normalizesafe(c - a, new float3(0, 1, 0));
            var u = math.normalizesafe(math.cross(axis, math.abs(axis.y) > 0.9f ? new float3(1, 0, 0) : new float3(0, 1, 0)));
            var v = math.cross(axis, u);
            int k = b.V.Count;
            for (int i = 0; i <= sides; i++)
            {
                float ang = i * math.PI * 2 / sides;
                var dir = u * math.cos(ang) + v * math.sin(ang);
                b.Add(a + dir * r, dir, col);
                b.Add(c + dir * r, dir, col);
            }
            for (int i = 0; i < sides; i++)
            {
                int p = k + i * 2, q = p + 2;
                b.Quad(p, p + 1, q + 1, q, (float3)b.N[p] + (float3)b.N[q]);
            }
        }
    }
}
