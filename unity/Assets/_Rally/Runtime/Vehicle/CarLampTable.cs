using System;
using System.Collections.Generic;
using UnityEngine;

namespace Rally.Vehicle
{
    /// <summary>What a lamp of a garage car is; the numbers are the shader's (Rally/CarLamps). A tail lamp brightens as a brake lamp too.</summary>
    public enum CarLampPart : byte { Head = 1, Tail = 2, Brake = 3, Reverse = 4 }

    /// <summary>One lamp as seen straight from the front or from behind, on the right side (the left one mirrors it), metres in car space (0 the car's middle and the ground).</summary>
    public readonly struct CarLamp
    {
        public readonly CarLampPart Part;
        /// <summary>The lens's middle, its width and height, and how round it is: 0 a rectangle … 1 an ellipse.</summary>
        public readonly float X, Y, W, H, Round;
        public CarLamp(CarLampPart part, float x, float y, float w, float h, float round) { Part = part; X = x; Y = y; W = w; H = h; Round = round; }
        public bool Front => Part == CarLampPart.Head;
    }

    /// <summary>
    /// Where the lamps of each garage car are, measured on the models (Editor/PreviewCarLamps.Measure: straight pictures, 2 mm a pixel), and the
    /// one mesh per car made from them (<see cref="Build"/>, drawn by <see cref="CarLamps"/>). A lens is a small net laid on the model's own
    /// surface: <see cref="Cut"/> reads its depths off the model in the editor, Resources/CarLamps/shapes.bytes keeps them, so nothing floats
    /// and the game never reads a car's vertices. A new car: its row here, then Editor/PreviewCarLamps.Bake.
    /// </summary>
    public static class CarLampTable
    {
        /// <summary>The net on a lens: points across and up.</summary>
        public const int Across = 7, Up = 5, Net = Across * Up;
        public const string ShapesPath = "CarLamps/shapes";

        static CarLamp Head(float x, float y, float w, float h, float round) => new CarLamp(CarLampPart.Head, x, y, w, h, round);
        static CarLamp Tail(float x, float y, float w, float h, float round) => new CarLamp(CarLampPart.Tail, x, y, w, h, round);
        static CarLamp Brake(float x, float y, float w, float h, float round) => new CarLamp(CarLampPart.Brake, x, y, w, h, round);
        static CarLamp Back(float x, float y, float w, float h, float round) => new CarLamp(CarLampPart.Reverse, x, y, w, h, round);

        public static CarLamp[] For(CarKind kind)
        {
            switch (kind)
            {
                case CarKind.Porsche: return new[] { Head(0.615f, 0.715f, 0.17f, 0.17f, 1f), Tail(0.587f, 0.545f, 0.115f, 0.085f, 0f), Back(0.5f, 0.545f, 0.045f, 0.075f, 0f) };
                case CarKind.Carrera: return new[] { Head(0.574f, 0.7f, 0.175f, 0.17f, 1f), Tail(0.615f, 0.547f, 0.12f, 0.055f, 0f), Back(0.43f, 0.547f, 0.07f, 0.05f, 0f) };
                case CarKind.Turbo930: return new[] { Head(0.617f, 0.685f, 0.175f, 0.175f, 1f), Tail(0.645f, 0.55f, 0.15f, 0.075f, 0f), Back(0.535f, 0.55f, 0.045f, 0.07f, 0f) };
                case CarKind.Volvo240: return new[] { Head(0.505f, 0.655f, 0.33f, 0.18f, 0f), Tail(0.605f, 0.645f, 0.27f, 0.15f, 0f), Back(0.39f, 0.645f, 0.1f, 0.13f, 0f) };
                case CarKind.Mv6: return new[] { Head(0.53f, 0.66f, 0.14f, 0.14f, 1f), Tail(0.7f, 0.708f, 0.14f, 0.06f, 0f), Back(0.68f, 0.857f, 0.11f, 0.055f, 0f) };
                case CarKind.Ranger: return new[] { Head(0.63f, 1.145f, 0.2f, 0.15f, 0f), Tail(0.77f, 1.25f, 0.14f, 0.17f, 0f), Back(0.77f, 1.017f, 0.13f, 0.08f, 0f) };
                case CarKind.Baja: return new[] { Head(0.275f, 0.885f, 0.17f, 0.17f, 1f), Tail(0.6f, 0.95f, 0.08f, 0.12f, 1f) };   // no tail lamps on the model: a small oval on the rear wing, as a Beetle's
                case CarKind.Type736: return new[] { Head(0.455f, 0.72f, 0.13f, 0.13f, 1f), Tail(0.467f, 0.47f, 0.036f, 0.115f, 0f), Tail(0.397f, 0.47f, 0.036f, 0.115f, 0f) };
                case CarKind.AventadorSvj: return new[] { Head(0.7f, 0.585f, 0.21f, 0.1f, 0.5f), Tail(0.705f, 0.75f, 0.27f, 0.075f, 0f), Brake(0.143f, 0.853f, 0.282f, 0.014f, 0f), Back(0.46f, 0.773f, 0.04f, 0.045f, 0f) };
                case CarKind.Renault5: return new[] { Head(0.49f, 0.625f, 0.23f, 0.165f, 0f), Tail(0.633f, 0.727f, 0.11f, 0.19f, 0f) };
                case CarKind.QuattroS1: return new[] { Head(0.558f, 0.63f, 0.2f, 0.105f, 0f), Tail(0.648f, 0.73f, 0.09f, 0.17f, 0f) };
                case CarKind.Testarossa: return new[] { Head(0.545f, 0.304f, 0.32f, 0.055f, 0f), Tail(0.703f, 0.592f, 0.4f, 0.08f, 0f), Back(0.547f, 0.677f, 0.1f, 0.075f, 0f) };   // its pop-up lamps are shut on the model: the clear lenses under the bumper
                case CarKind.Stratos: return new[] { Head(0.533f, 0.597f, 0.17f, 0.17f, 1f), Tail(0.63f, 0.618f, 0.16f, 0.16f, 1f), Back(0.385f, 0.63f, 0.1f, 0.045f, 0f) };
                default: return Array.Empty<CarLamp>();
            }
        }

        /// <summary>The net's point k on a lamp's lens on a side (−1 left, 1 right): across −1..1 (outwards on both sides) and up −1..1.</summary>
        static void Point(in CarLamp l, int side, int k, out float u, out float v, out float x, out float y)
        {
            u = -1f + 2f * (k % Across) / (Across - 1); v = -1f + 2f * (k / Across) / (Up - 1);
            x = side * (l.X + u * l.W * 0.5f); y = l.Y + v * l.H * 0.5f;
        }

        /// <summary>
        /// The depths (z) of every lens's net on a car: the outermost surface at each point, for the lamps of <see cref="For"/> in order, left then right. Points beside
        /// the car, or far from the lens's middle depth (a bumper bar in front, a gap beside), take the nearest good one's depth. Triangles: three points each, in car space.
        /// </summary>
        public static float[] Cut(CarLamp[] lamps, List<Vector3> triangles)
        {
            var z = new float[lamps.Length * 2 * Net];
            var hits = new List<float>(Net);
            int n = 0;
            foreach (var l in lamps)
                for (int side = -1; side <= 1; side += 2, n += Net)
                {
                    float sign = l.Front ? 1f : -1f, x0 = side * l.X - l.W * 0.5f, x1 = side * l.X + l.W * 0.5f, y0 = l.Y - l.H * 0.5f, y1 = l.Y + l.H * 0.5f;
                    for (int k = 0; k < Net; k++) z[n + k] = float.NegativeInfinity;
                    for (int t = 0; t + 2 < triangles.Count; t += 3)
                    {
                        Vector3 a = triangles[t], b = triangles[t + 1], c = triangles[t + 2];
                        if (sign * (a.z + b.z + c.z) < 0f || Mathf.Max(a.x, Mathf.Max(b.x, c.x)) < x0 || Mathf.Min(a.x, Mathf.Min(b.x, c.x)) > x1
                            || Mathf.Max(a.y, Mathf.Max(b.y, c.y)) < y0 || Mathf.Min(a.y, Mathf.Min(b.y, c.y)) > y1) continue;
                        float det = (b.y - c.y) * (a.x - c.x) + (c.x - b.x) * (a.y - c.y);
                        if (Mathf.Abs(det) < 1e-9f) continue;
                        for (int k = 0; k < Net; k++)
                        {
                            Point(l, side, k, out _, out _, out float x, out float y);
                            float p = ((b.y - c.y) * (x - c.x) + (c.x - b.x) * (y - c.y)) / det, q = ((c.y - a.y) * (x - c.x) + (a.x - c.x) * (y - c.y)) / det, r = 1f - p - q;
                            if (p < -1e-4f || q < -1e-4f || r < -1e-4f) continue;
                            z[n + k] = Mathf.Max(z[n + k], sign * (p * a.z + q * b.z + r * c.z));
                        }
                    }
                    hits.Clear();
                    for (int k = 0; k < Net; k++) if (!float.IsNegativeInfinity(z[n + k])) hits.Add(z[n + k]);
                    if (hits.Count == 0) throw new Exception($"no car at the lamp {l.Part} x {side * l.X} y {l.Y}");
                    hits.Sort();
                    float mid = hits[hits.Count / 2], far = 0.05f + 0.6f * l.W;
                    var kept = new float[Net];
                    for (int k = 0; k < Net; k++)
                    {
                        int near = k, least = int.MaxValue;
                        for (int j = 0; j < Net; j++)
                        {
                            int di = j % Across - k % Across, dj = j / Across - k / Across, d2 = di * di + dj * dj;
                            if (d2 < least && Mathf.Abs(z[n + j] - mid) <= far) { least = d2; near = j; }
                        }
                        kept[k] = sign * z[n + near];
                    }
                    Array.Copy(kept, 0, z, n, Net);
                }
            return z;
        }

        /// <summary>Every triangle a car draws, in car space (three points each): what <see cref="Cut"/> reads. In the editor and tests.</summary>
        public static List<Vector3> Triangles(GameObject car)
        {
            var t = new List<Vector3>();
            foreach (var f in car.GetComponentsInChildren<MeshFilter>(true))
            {
                if (f.sharedMesh == null) continue;
                var m = car.transform.worldToLocalMatrix * f.transform.localToWorldMatrix;
                var v = f.sharedMesh.vertices;
                foreach (int i in f.sharedMesh.triangles) t.Add(m.MultiplyPoint3x4(v[i]));
            }
            return t;
        }

        /// <summary>shapes.bytes: per car its kind, how many depths and the depths in mm (little endian).</summary>
        public static byte[] Encode(IEnumerable<(CarKind kind, float[] z)> cars)
        {
            var b = new List<byte>();
            foreach (var (kind, z) in cars)
            {
                b.Add((byte)kind); b.Add((byte)z.Length); b.Add((byte)(z.Length >> 8));
                foreach (float m in z) { short mm = (short)Mathf.RoundToInt(m * 1000f); b.Add((byte)mm); b.Add((byte)(mm >> 8)); }
            }
            return b.ToArray();
        }

        /// <summary>The depths of one car in shapes.bytes, null when it is not there.</summary>
        public static float[] Decode(byte[] bytes, CarKind kind)
        {
            for (int i = 0; i + 3 <= bytes.Length;)
            {
                int n = bytes[i + 1] | bytes[i + 2] << 8;
                if (bytes[i] == (byte)kind)
                {
                    var z = new float[n];
                    for (int k = 0; k < n; k++) z[k] = (short)(bytes[i + 3 + 2 * k] | bytes[i + 4 + 2 * k] << 8) * 0.001f;
                    return z;
                }
                i += 3 + 2 * n;
            }
            return null;
        }

        /// <summary>How far behind the car the red shine reaches on the road, and how far over it it lies (m).</summary>
        const float ShineBack = 2.4f, ShineUp = 0.03f, Proud = 0.004f;

        /// <summary>The lamps' one mesh: the lenses, a glow a lamp and the shine on the road (the vertex layout is in CarLamps.shader).</summary>
        public static Mesh Build(CarLamp[] lamps, float[] z)
        {
            if (z == null || z.Length != lamps.Length * 2 * Net) throw new Exception("the lamp shapes do not fit the lamp table: run PreviewCarLamps.Bake");
            var pos = new List<Vector3>(); var axis = new List<Vector3>(); var kind = new List<Vector4>(); var at = new List<Vector4>(); var tris = new List<int>();
            void Add(Vector3 p, Vector3 n, Vector4 k, Vector4 a) { pos.Add(p); axis.Add(n); kind.Add(k); at.Add(a); }
            void Quad(int a, int b, int c, int d) { tris.Add(a); tris.Add(b); tris.Add(c); tris.Add(a); tris.Add(c); tris.Add(d); }
            int n = 0;
            float back = 0f, wide = 0f;
            foreach (var l in lamps)
                for (int side = -1; side <= 1; side += 2, n += Net)
                {
                    float sign = l.Front ? 1f : -1f, mean = 0f;
                    var outward = new Vector3(0f, 0f, sign);
                    int first = pos.Count;
                    for (int k = 0; k < Net; k++)
                    {
                        Point(l, side, k, out float u, out float v, out float x, out float y);
                        mean += z[n + k] / Net;
                        Add(new Vector3(x, y, z[n + k] + sign * Proud), outward, new Vector4(0f, (float)l.Part, side, l.Round), new Vector4(u, v, 0f, 0f));
                    }
                    for (int j = 0; j + 1 < Up; j++)
                        for (int i = 0; i + 1 < Across; i++) { int k = first + j * Across + i; Quad(k, k + 1, k + Across + 1, k + Across); }
                    first = pos.Count;
                    for (int c = 0; c < 4; c++)
                        Add(new Vector3(side * l.X, l.Y, mean), outward, new Vector4(1f, (float)l.Part, side, l.Round), new Vector4(c == 0 || c == 3 ? -1f : 1f, c < 2 ? -1f : 1f, l.W * 0.5f, l.H * 0.5f));
                    Quad(first, first + 1, first + 2, first + 3);
                    if (l.Part == CarLampPart.Tail) { back = Mathf.Min(back, mean); wide = Mathf.Max(wide, l.X + 0.45f); }
                }
            if (wide > 0f)
            {
                int first = pos.Count;
                for (int c = 0; c < 4; c++)
                {
                    float u = c == 0 || c == 3 ? -1f : 1f, v = c < 2 ? -1f : 1f;
                    Add(new Vector3(u * wide, ShineUp, back + 0.6f - (ShineBack + 0.6f) * 0.5f * (1f - v)), Vector3.up, new Vector4(2f, (float)CarLampPart.Tail, 0f, 1f), new Vector4(u, v, 0f, 0f));
                }
                Quad(first, first + 1, first + 2, first + 3);
            }
            var mesh = new Mesh { name = "car lamps" };
            mesh.SetVertices(pos); mesh.SetNormals(axis); mesh.SetUVs(0, kind); mesh.SetUVs(1, at);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
