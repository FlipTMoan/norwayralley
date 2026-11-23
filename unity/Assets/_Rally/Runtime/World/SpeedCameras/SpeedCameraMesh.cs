using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.World
{
    /// <summary>
    /// The Norwegian ATK box, for the Rally/Tunnel shader (vertex colours; alpha 0 = lit like the world, 1 = emissive), after the
    /// Commons photos in the NVDB scenery plan (§7): a tall off-white box (<see cref="Width"/> × <see cref="Height"/> ×
    /// <see cref="Depth"/> m) with a tapered underside, a small dark lens window near the top and a large round dark-red flash
    /// window below, on a grey round pole with a concrete foot. Built in the site's own frame: the foot at the origin, the lens
    /// looking along +z (the layer turns it to <see cref="CameraSite.Facing"/>). <see cref="Strobe"/> is the flash window's
    /// emissive disc, shown only while it fires.
    /// </summary>
    public static class SpeedCameraMesh
    {
        public const float PoleHeight = 2.6f, PoleRadius = 0.07f, FootRadius = 0.25f, FootHeight = 0.3f, Sink = 0.5f;
        public const float Width = 0.45f, Height = 1.1f, Depth = 0.4f, Taper = 0.2f;
        public const float LensRadius = 0.07f, FlashRadius = 0.12f;
        static readonly Color BoxColour = new Color(0.84f, 0.85f, 0.83f, 0f), PoleColour = new Color(0.56f, 0.58f, 0.58f, 0f),
            ConcreteColour = new Color(0.62f, 0.61f, 0.58f, 0f), LensColour = new Color(0.06f, 0.07f, 0.08f, 0f),
            FlashColour = new Color(0.42f, 0.05f, 0.04f, 0f), StrobeColour = new Color(1f, 0.86f, 0.8f, 1f);

        /// <summary>The box's flash-window centre in the site frame (the strobe disc and the point of the flash).</summary>
        public static float3 FlashCentre => new float3(0, BodyBottom + 0.3f, Depth / 2 + 0.004f);
        static float BodyBottom => PoleHeight + Taper;

        sealed class Builder
        {
            public readonly List<Vector3> V = new List<Vector3>(); public readonly List<Vector3> N = new List<Vector3>();
            public readonly List<Color> C = new List<Color>(); public readonly List<int> T = new List<int>();
            public int Add(float3 p, float3 n, Color c) { V.Add(p); N.Add(n); C.Add(c); return V.Count - 1; }
            public void Tri(int a, int b, int c, float3 n)
            {
                if (math.dot(math.cross((float3)V[b] - (float3)V[a], (float3)V[c] - (float3)V[a]), n) >= 0) { T.Add(a); T.Add(b); T.Add(c); }
                else { T.Add(a); T.Add(c); T.Add(b); }
            }
            public void Quad(float3 a, float3 b, float3 c, float3 d, float3 n, Color col)
            {
                int i = Add(a, n, col); Add(b, n, col); Add(c, n, col); Add(d, n, col);
                Tri(i, i + 1, i + 2, n); Tri(i, i + 2, i + 3, n);
            }
            public Mesh Mesh(string name)
            {
                var m = new Mesh { name = name };
                m.SetVertices(V); m.SetNormals(N); m.SetColors(C); m.SetTriangles(T, 0, false); m.RecalculateBounds();
                return m;
            }
        }

        /// <summary>The pole, foot and box in the site frame.</summary>
        public static Mesh Build()
        {
            var b = new Builder();
            Tube(b, new float3(0, -Sink, 0), new float3(0, FootHeight, 0), FootRadius, FootRadius * 0.92f, 10, ConcreteColour);
            Disc(b, new float3(0, FootHeight, 0), new float3(0, 1, 0), FootRadius * 0.92f, ConcreteColour, 10);
            Tube(b, new float3(0, FootHeight, 0), new float3(0, PoleHeight + 0.05f, 0), PoleRadius, PoleRadius, 8, PoleColour);
            // the body: a box from BodyBottom to the top
            float hx = Width / 2, hz = Depth / 2, y0 = BodyBottom, y1 = PoleHeight + Height;
            Box(b, new float3(-hx, y0, -hz), new float3(hx, y1, hz), BoxColour);
            // the tapered underside: four faces down to a small square over the pole
            float sx = 0.08f, sz = 0.08f, yb = PoleHeight;
            float3 A = new float3(-hx, y0, -hz), B = new float3(hx, y0, -hz), Cc = new float3(hx, y0, hz), D = new float3(-hx, y0, hz);
            float3 a = new float3(-sx, yb, -sz), bb = new float3(sx, yb, -sz), c = new float3(sx, yb, sz), d = new float3(-sx, yb, sz);
            b.Quad(D, Cc, c, d, math.normalize(new float3(0, -Taper, hz - sz)), BoxColour);
            b.Quad(B, A, a, bb, math.normalize(new float3(0, -Taper, -(hz - sz))), BoxColour);
            b.Quad(Cc, B, bb, c, math.normalize(new float3(hx - sx, -Taper, 0)), BoxColour);
            b.Quad(A, D, d, a, math.normalize(new float3(-(hx - sx), -Taper, 0)), BoxColour);
            b.Quad(a, bb, c, d, new float3(0, -1, 0), BoxColour);
            // the windows on the front (+z)
            Disc(b, new float3(0, y1 - 0.2f, hz + 0.003f), new float3(0, 0, 1), LensRadius, LensColour, 12);
            Disc(b, FlashCentre - new float3(0, 0, 0.001f), new float3(0, 0, 1), FlashRadius, FlashColour, 16);
            return b.Mesh("SpeedCamera");
        }

        /// <summary>The emissive disc over the flash window (shown while the camera fires).</summary>
        public static Mesh Strobe()
        {
            var b = new Builder();
            Disc(b, FlashCentre, new float3(0, 0, 1), FlashRadius * 1.05f, StrobeColour, 16);
            return b.Mesh("SpeedCameraStrobe");
        }

        static void Tube(Builder b, float3 a, float3 c, float ra, float rc, int sides, Color col)
        {
            int k = b.V.Count;
            for (int i = 0; i <= sides; i++)
            {
                float ang = i * math.PI * 2 / sides;
                var dir = new float3(math.cos(ang), 0, math.sin(ang));
                b.Add(a + dir * ra, dir, col); b.Add(c + dir * rc, dir, col);
            }
            for (int i = 0; i < sides; i++)
            {
                int p = k + i * 2, q = p + 2;
                float3 n = (float3)b.N[p] + (float3)b.N[q];
                b.Tri(p, p + 1, q + 1, n); b.Tri(p, q + 1, q, n);
            }
        }

        static void Disc(Builder b, float3 centre, float3 n, float r, Color col, int sides)
        {
            var u = math.normalize(math.cross(n, math.abs(n.y) > 0.9f ? new float3(1, 0, 0) : new float3(0, 1, 0)));
            var v = math.cross(n, u);
            int c = b.Add(centre, n, col);
            for (int i = 0; i < sides; i++) { float ang = i * math.PI * 2 / sides; b.Add(centre + (u * math.cos(ang) + v * math.sin(ang)) * r, n, col); }
            for (int i = 0; i < sides; i++) b.Tri(c, c + 1 + i, c + 1 + (i + 1) % sides, n);
        }

        static void Box(Builder b, float3 lo, float3 hi, Color col)
        {
            float3 x = new float3(1, 0, 0), y = new float3(0, 1, 0), z = new float3(0, 0, 1);
            b.Quad(new float3(lo.x, lo.y, hi.z), new float3(hi.x, lo.y, hi.z), new float3(hi.x, hi.y, hi.z), new float3(lo.x, hi.y, hi.z), z, col);
            b.Quad(new float3(hi.x, lo.y, lo.z), new float3(lo.x, lo.y, lo.z), new float3(lo.x, hi.y, lo.z), new float3(hi.x, hi.y, lo.z), -z, col);
            b.Quad(new float3(hi.x, lo.y, hi.z), new float3(hi.x, lo.y, lo.z), new float3(hi.x, hi.y, lo.z), new float3(hi.x, hi.y, hi.z), x, col);
            b.Quad(new float3(lo.x, lo.y, lo.z), new float3(lo.x, lo.y, hi.z), new float3(lo.x, hi.y, hi.z), new float3(lo.x, hi.y, lo.z), -x, col);
            b.Quad(new float3(lo.x, hi.y, hi.z), new float3(hi.x, hi.y, hi.z), new float3(hi.x, hi.y, lo.z), new float3(lo.x, hi.y, lo.z), y, col);
        }
    }
}
