using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.World
{
    /// <summary>
    /// Original low-poly models of the generated vessels (tasks/plan_20261221_ships.md), built in code: no operator livery, name or
    /// logo. Object space as BoatMesh: x starboard, y up, z bow, waterline at y 0; built at a template length and scaled per ship.
    /// Hulls (Rally/Boats, vertex colour): a container ship (stacks of boxes in mixed colours, white accommodation and funnel aft),
    /// a tanker (flat deck, pipe rack, manifold, accommodation aft), a stern trawler (wheelhouse forward, gantry aft); the sjark is
    /// BoatMesh's fishing boat. Glow (Rally/VesselGlow): the wake on the water and the navigation lights (masthead, red port,
    /// green starboard, stern) and a few deck lights, which open to a minimum pixel size at night so they read at 20 km.
    /// </summary>
    public static class ShipMesh
    {
        /// <summary>Template lengths (m) the models are built at.</summary>
        public static float TemplateLength(ShipKind k) => k switch
        {
            ShipKind.Cargo => 150f, ShipKind.Tanker => 180f, ShipKind.Trawler => 50f, ShipKind.Express => 135f, ShipKind.Leisure => BoatRules.Length(BoatKind.Motorboat), _ => 11f,
        };
        /// <summary>Hull colour variants of a kind (the coastal express has one: white over a dark hull).</summary>
        public static int Colours(ShipKind k) => k == ShipKind.Express ? 1 : k == ShipKind.Sjark || k == ShipKind.Leisure ? 4 : HullColours;
        public const int HullColours = 3;

        static readonly Color[] HullTops =
        {
            new Color(0.10f, 0.16f, 0.30f), new Color(0.12f, 0.12f, 0.13f), new Color(0.55f, 0.12f, 0.09f),
        };
        static readonly Color Bottom = new Color(0.45f, 0.10f, 0.08f), White = new Color(0.88f, 0.89f, 0.88f), Deck = new Color(0.36f, 0.40f, 0.36f),
            Steel = new Color(0.55f, 0.56f, 0.56f), Black = new Color(0.07f, 0.07f, 0.08f), Glass = new Color(0.10f, 0.13f, 0.16f), Orange = new Color(0.92f, 0.45f, 0.10f),
            Yellow = new Color(0.85f, 0.70f, 0.15f);
        static readonly Color[] Boxes =
        {
            new Color(0.62f, 0.14f, 0.11f), new Color(0.12f, 0.30f, 0.55f), new Color(0.80f, 0.80f, 0.78f), new Color(0.20f, 0.42f, 0.25f),
            new Color(0.78f, 0.52f, 0.15f), new Color(0.45f, 0.45f, 0.47f), new Color(0.55f, 0.30f, 0.15f),
        };

        sealed class B
        {
            public readonly List<Vector3> P = new List<Vector3>(), N = new List<Vector3>();
            public readonly List<Color> C = new List<Color>();
            public readonly List<Vector4> U = new List<Vector4>();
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
            public void Box(float3 lo, float3 hi, Color col)
            {
                float3 a = lo, g = hi;
                float3 b = new float3(g.x, a.y, a.z), c = new float3(g.x, a.y, g.z), d = new float3(a.x, a.y, g.z);
                float3 e = new float3(a.x, g.y, a.z), f = new float3(g.x, g.y, a.z), h = new float3(a.x, g.y, g.z);
                Quad(a, e, f, b, col); Quad(b, f, g, c, col); Quad(c, g, h, d, col); Quad(d, h, e, a, col); Quad(e, h, g, f, col);
            }
            /// <summary>A ship's hull: flat sides from the stern to <paramref name="bowFrom"/>, tapering to a stem at +len/2; the bottom colour
            /// up to <paramref name="boot"/>, the top colour to the deck at <paramref name="deck"/>, a deck in <paramref name="deckCol"/>.</summary>
            public void Hull(float len, float halfBeam, float deck, float boot, float bowFrom, Color top, Color deckCol, float sheer = 0f)
            {
                const int St = 10;
                float z0 = -len / 2, z1 = len / 2;
                float W(float z) => z <= bowFrom ? halfBeam : halfBeam * math.sqrt(math.max(0f, 1f - (z - bowFrom) / (z1 - bowFrom)));
                float D(float z) => deck + math.max(0f, z - bowFrom) / (z1 - bowFrom) * sheer;
                var zs = new List<float> { z0, z0 + 0.04f * len };
                for (int s = 0; s <= St; s++) { float z = math.lerp(bowFrom, z1, s / (float)St); if (z > zs[zs.Count - 1]) zs.Add(z); }
                if (zs[1] > bowFrom) zs.RemoveAt(1);
                for (int s = 0; s + 1 < zs.Count; s++)
                {
                    float za = zs[s], zb = zs[s + 1], wa = W(za), wb = math.max(W(zb), 0.05f), da = D(za), db = D(zb);
                    foreach (float side in new[] { 1f, -1f })
                    {
                        Quad(new float3(side * wa, -1.5f, za), new float3(side * wa, boot, za), new float3(side * wb, boot, zb), new float3(side * wb, -1.5f, zb), Bottom);
                        Quad(new float3(side * wa, boot, za), new float3(side * wa, da, za), new float3(side * wb, db, zb), new float3(side * wb, boot, zb), top);
                    }
                    Quad(new float3(-wa, da, za), new float3(wa, da, za), new float3(wb, db, zb), new float3(-wb, db, zb), deckCol);
                }
                Quad(new float3(halfBeam, -1.5f, z0), new float3(halfBeam, deck, z0), new float3(-halfBeam, deck, z0), new float3(-halfBeam, -1.5f, z0), top);   // transom
            }
            public void Light(float3 at, Color c)
            {
                int o = P.Count;
                for (int q = 0; q < 4; q++) { P.Add(at); C.Add(c); N.Add(Vector3.up); U.Add(new Vector4(1f, 0f, q == 0 || q == 3 ? -1f : 1f, q < 2 ? -1f : 1f)); }
                I.Add(o); I.Add(o + 1); I.Add(o + 2); I.Add(o); I.Add(o + 2); I.Add(o + 3);
            }
            /// <summary>The wake behind a stern at <paramref name="stern"/> (half width <paramref name="half"/>), <paramref name="len"/> long.</summary>
            public void Wake(float stern, float half, float len, float alpha, float bowZ)
            {
                const int Seg = 10;
                int o0 = P.Count;
                for (int k = 0; k <= Seg; k++)
                {
                    float u = k / (float)Seg, z = stern - len * u, h = half * (1f + 5f * u);
                    float a = alpha * (1f - u) * (1f - u);
                    P.Add(new Vector3(-h, 0.08f, z)); P.Add(new Vector3(h, 0.08f, z));
                    C.Add(new Color(0.92f, 0.95f, 0.97f, a)); C.Add(new Color(0.92f, 0.95f, 0.97f, a));
                    N.Add(Vector3.up); N.Add(Vector3.up);
                    U.Add(new Vector4(0f, 0f, -1f, z / 10f)); U.Add(new Vector4(0f, 0f, 1f, z / 10f));
                    if (k < Seg) { int o = o0 + 2 * k; I.Add(o); I.Add(o + 2); I.Add(o + 1); I.Add(o + 1); I.Add(o + 2); I.Add(o + 3); }
                }
                foreach (float side in new[] { 1f, -1f })   // bow waves
                {
                    int o = P.Count;
                    P.Add(new Vector3(0f, 0.08f, bowZ)); P.Add(new Vector3(side * half * 0.2f, 0.08f, bowZ + half * 0.3f));
                    P.Add(new Vector3(side * half * 3f, 0.08f, bowZ - len * 0.15f)); P.Add(new Vector3(side * half * 1.2f, 0.08f, bowZ - len * 0.08f));
                    for (int k = 0; k < 4; k++) { C.Add(new Color(0.92f, 0.95f, 0.97f, k < 2 ? alpha * 0.9f : 0f)); N.Add(Vector3.up); }
                    U.Add(new Vector4(0f, 0f, 0f, 0f)); U.Add(new Vector4(0f, 0f, 0f, 0f)); U.Add(new Vector4(0f, 0f, 0f, 3f)); U.Add(new Vector4(0f, 0f, 0f, 3f));
                    I.Add(o); I.Add(o + 1); I.Add(o + 2); I.Add(o); I.Add(o + 2); I.Add(o + 3);
                }
            }
            public Mesh Finish(string name, bool glow)
            {
                var m = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
                m.SetVertices(P); m.SetNormals(N); m.SetColors(C);
                if (glow) m.SetUVs(0, U);
                m.SetTriangles(I, 0);
                m.RecalculateBounds();
                if (glow) { var b = m.bounds; b.Expand(new Vector3(40f, 40f, 40f)); m.bounds = b; }
                m.UploadMeshData(true);
                return m;
            }
        }

        static readonly Color NavWhite = new Color(1f, 0.97f, 0.9f) * 3f, NavRed = new Color(1f, 0.08f, 0.05f) * 3f, NavGreen = new Color(0.1f, 1f, 0.3f) * 3f,
            DeckLight = new Color(1f, 0.85f, 0.6f) * 1.3f, WorkLight = new Color(1f, 0.95f, 0.85f) * 2f;

        /// <summary>The hull of a kind in a colour variant (0..<see cref="HullColours"/>−1). The sjark is BoatMesh's fishing boat.</summary>
        public static Mesh Hull(ShipKind k, int colour, uint seed = 1)
        {
            if (k == ShipKind.Sjark) return BoatMesh.Build(BoatKind.FishingBoat, BoatState.Moored, colour % 4, 1);
            if (k == ShipKind.Leisure) return BoatMesh.Build(BoatKind.Motorboat, BoatState.Moored, colour % 4, 1);
            var b = new B();
            var top = HullTops[colour % HullColours];
            switch (k)
            {
                case ShipKind.Cargo:
                {
                    b.Hull(150f, 12f, 11f, 1.5f, 45f, top, Deck, 2f);
                    b.Box(new float3(-10f, 11f, 66f), new float3(10f, 13.5f, 72f), top);   // forecastle
                    // container bays (6 m), 2–4 tiers of 2.6 m in mixed colours; a hash picks each stack
                    uint h = seed * 0x9E3779B1u + (uint)colour;
                    for (float z = -45f; z < 62f; z += 6.4f)
                        for (int row = -3; row <= 3; row++)
                        {
                            h ^= h << 13; h ^= h >> 17; h ^= h << 5;
                            int tiers = 1 + (int)(h % 4u);
                            if (z > 52f && math.abs(row) > 2) continue;
                            for (int tr = 0; tr < tiers; tr++)
                                b.Box(new float3(row * 3.1f - 1.45f, 11f + tr * 2.6f, z), new float3(row * 3.1f + 1.45f, 11f + tr * 2.6f + 2.5f, z + 6f), Boxes[(h >> (3 * tr + 4)) % (uint)Boxes.Length]);
                        }
                    Accommodation(b, -62f, -50f, 11f, 10f, 5);
                    b.Box(new float3(-2.5f, 11f, -73f), new float3(2.5f, 33f, -68f), White);   // funnel
                    b.Box(new float3(-2.6f, 33f, -73.2f), new float3(2.6f, 35f, -67.8f), Black);
                    b.Box(new float3(-0.4f, 11f, 66.5f), new float3(0.4f, 24f, 67.3f), Yellow);   // fore mast
                    break;
                }
                case ShipKind.Tanker:
                {
                    b.Hull(180f, 15f, 12f, 2f, 55f, top, new Color(0.45f, 0.20f, 0.15f), 2f);
                    b.Box(new float3(-12f, 12f, 80f), new float3(12f, 14.5f, 86f), top);   // forecastle
                    b.Box(new float3(-1.2f, 12f, -60f), new float3(1.2f, 14.5f, 78f), Steel);   // the pipe rack along the middle
                    b.Box(new float3(-13f, 12f, 4f), new float3(13f, 15f, 12f), Steel);   // the manifold across
                    for (float z = -55f; z < 78f; z += 22f) b.Box(new float3(-6f, 12f, z), new float3(6f, 13.2f, z + 2f), Steel);   // catwalk beams
                    b.Box(new float3(-1.5f, 12f, 8f), new float3(1.5f, 22f, 9f), Yellow);   // hose crane
                    Accommodation(b, -80f, -64f, 12f, 12f, 5);
                    b.Box(new float3(-3f, 12f, -87f), new float3(3f, 36f, -81f), White);
                    b.Box(new float3(-3.1f, 36f, -87.2f), new float3(3.1f, 38f, -80.8f), Black);
                    break;
                }
                case ShipKind.Express:   // a generic coastal passenger and car ship: dark hull, white decks, one funnel; no line's colours
                {
                    var hull = new Color(0.08f, 0.09f, 0.11f);
                    b.Hull(135f, 10.5f, 8f, 1.2f, 40f, hull, Deck, 2.5f);
                    b.Box(new float3(-10.4f, 5f, -62f), new float3(10.4f, 8f, 44f), White);   // the white band above the dark hull (car deck)
                    for (int d = 0; d < 6; d++)   // passenger decks, stepped back at the bow and the stern
                    {
                        float y = 8f + d * 3f, z0 = -55f + d * 2.5f, z1 = 46f - d * 3f, half = d < 4 ? 10.2f : 8.5f;
                        b.Box(new float3(-half, y, z0), new float3(half, y + 3f, z1), White);
                        if (d < 5) foreach (float side in new[] { 1f, -1f })   // window bands
                                b.Box(new float3(side * half - 0.06f, y + 1f, z0 + 2f), new float3(side * half + 0.06f, y + 2.1f, z1 - 2f), Glass);
                        b.Box(new float3(-half + 0.6f, y + 1f, z1), new float3(half - 0.6f, y + 2.1f, z1 + 0.12f), Glass);
                    }
                    b.Box(new float3(-12.5f, 23f, 26f), new float3(12.5f, 25.6f, 31f), White);   // bridge wings
                    b.Box(new float3(-12.4f, 23.6f, 31f), new float3(12.4f, 24.8f, 31.14f), Glass);
                    for (float z = -40f; z <= 20f; z += 12f) foreach (float side in new[] { 1f, -1f })   // lifeboats
                            b.Box(new float3(side * 10.3f - 1.4f, 14.5f, z), new float3(side * 10.3f + 1.4f, 17f, z + 8f), Orange);
                    b.Box(new float3(-3f, 26f, -46f), new float3(3f, 35f, -36f), White);   // funnel with a dark top
                    b.Box(new float3(-3.05f, 35f, -46.05f), new float3(3.05f, 37f, -35.95f), Black);
                    b.Box(new float3(-0.5f, 26f, 20f), new float3(0.5f, 36f, 21f), Steel);   // mast
                    break;
                }
                default:   // stern trawler
                {
                    b.Hull(50f, 6f, 4.5f, 0.6f, 10f, top, Deck, 1.5f);
                    b.Box(new float3(-5f, 4.5f, 3f), new float3(5f, 8f, 18f), White);   // shelter deck forward
                    b.Box(new float3(-4f, 8f, 8f), new float3(4f, 11.5f, 16f), White);   // wheelhouse
                    b.Box(new float3(-4.05f, 9.6f, 15.9f), new float3(4.05f, 11f, 16.05f), Glass);
                    b.Box(new float3(-0.3f, 11.5f, 11f), new float3(0.3f, 19f, 11.6f), Steel);   // mast
                    b.Box(new float3(-5.5f, 4.5f, -24f), new float3(-4.7f, 13f, -23.2f), Orange);   // gantry legs and beam
                    b.Box(new float3(4.7f, 4.5f, -24f), new float3(5.5f, 13f, -23.2f), Orange);
                    b.Box(new float3(-5.5f, 12.2f, -24f), new float3(5.5f, 13f, -23.2f), Orange);
                    b.Box(new float3(-3f, 4.5f, -12f), new float3(3f, 6.5f, -6f), Steel);   // winches
                    break;
                }
            }
            return b.Finish(k.ToString(), false);
        }

        /// <summary>A white accommodation block from z0 to z1, <paramref name="decks"/> decks of 3 m on the main deck, with window bands and a bridge with wings.</summary>
        static void Accommodation(B b, float z0, float z1, float deck, float half, int decks)
        {
            float top = deck + decks * 3f;
            b.Box(new float3(-half, deck, z0), new float3(half, top, z1), White);
            b.Box(new float3(-half - 2.5f, top - 3f, z1 - 4f), new float3(half + 2.5f, top - 0.6f, z1), White);   // bridge wings
            for (int d = 1; d < decks; d++)
                b.Box(new float3(-half + 0.5f, deck + d * 3f + 0.9f, z1), new float3(half - 0.5f, deck + d * 3f + 1.9f, z1 + 0.12f), Glass);
            b.Box(new float3(-half - 2.4f, top - 2.4f, z1 + 0.01f), new float3(half + 2.4f, top - 1.2f, z1 + 0.14f), Glass);
            b.Box(new float3(-0.5f, top, z0 + 3f), new float3(0.5f, top + 9f, z0 + 4f), Steel);   // radar mast
        }

        /// <summary>The wake (<paramref name="wake"/> false: none, a drifting boat) and the lights of a kind.</summary>
        public static Mesh Glow(ShipKind k, bool wake)
        {
            var b = new B();
            switch (k)
            {
                case ShipKind.Cargo:
                    if (wake) b.Wake(-75f, 11f, 520f, 0.55f, 75f);
                    b.Light(new float3(0f, 25f, 66.9f), NavWhite); b.Light(new float3(0f, 37f, -59f), NavWhite);
                    b.Light(new float3(-12.6f, 24f, -52f), NavRed); b.Light(new float3(12.6f, 24f, -52f), NavGreen);
                    b.Light(new float3(0f, 12f, -75.3f), NavWhite * 0.7f);
                    for (float z = -40f; z <= 60f; z += 25f) b.Light(new float3(0f, 22f, z), DeckLight);
                    b.Light(new float3(10.2f, 16f, -56f), DeckLight); b.Light(new float3(-10.2f, 16f, -56f), DeckLight);
                    break;
                case ShipKind.Tanker:
                    if (wake) b.Wake(-90f, 14f, 560f, 0.55f, 90f);
                    b.Light(new float3(0f, 20f, 83f), NavWhite); b.Light(new float3(0f, 42f, -75f), NavWhite);
                    b.Light(new float3(-14.6f, 25f, -66f), NavRed); b.Light(new float3(14.6f, 25f, -66f), NavGreen);
                    b.Light(new float3(0f, 13f, -90.3f), NavWhite * 0.7f);
                    for (float z = -50f; z <= 70f; z += 30f) b.Light(new float3(0f, 16f, z), DeckLight);
                    b.Light(new float3(12.2f, 18f, -70f), DeckLight); b.Light(new float3(-12.2f, 18f, -70f), DeckLight);
                    break;
                case ShipKind.Trawler:
                    if (wake) b.Wake(-25f, 5f, 200f, 0.5f, 25f);
                    b.Light(new float3(0f, 19.3f, 11.3f), NavWhite);
                    b.Light(new float3(-4.3f, 11f, 12f), NavRed); b.Light(new float3(4.3f, 11f, 12f), NavGreen);
                    b.Light(new float3(0f, 5f, -25.3f), NavWhite * 0.7f);
                    b.Light(new float3(0f, 13.4f, -23.6f), WorkLight); b.Light(new float3(0f, 12f, 4f), WorkLight);   // working deck floodlights
                    break;
                case ShipKind.Express:   // nav lights and the lit windows of the passenger decks
                    if (wake) b.Wake(-67f, 10f, 480f, 0.6f, 67f);
                    b.Light(new float3(0f, 36.5f, 20.5f), NavWhite); b.Light(new float3(0f, 30f, -50f), NavWhite);
                    b.Light(new float3(-12.6f, 25f, 28f), NavRed); b.Light(new float3(12.6f, 25f, 28f), NavGreen);
                    b.Light(new float3(0f, 9f, -67.8f), NavWhite * 0.7f);
                    for (int d = 0; d < 5; d += 2)   // every other deck, a soft glow every 11 m (point glows: a row reads as lit windows far off)
                        for (float z = -48f + d * 2.5f; z < 40f - d * 3f; z += 11f)
                            foreach (float side in new[] { 1f, -1f }) b.Light(new float3(side * (d < 4 ? 10.3f : 8.6f), 9.5f + d * 3f, z), DeckLight * 0.55f);
                    break;
                case ShipKind.Leisure:   // BoatMesh's motorboat, 6.4 m
                    if (wake) b.Wake(-3.2f, 1.1f, 35f, 0.55f, 3.2f);
                    b.Light(new float3(0f, 2.2f, -0.5f), NavWhite);
                    b.Light(new float3(-1.1f, 1.3f, 1.8f), NavRed); b.Light(new float3(1.1f, 1.3f, 1.8f), NavGreen);
                    break;
                default:   // sjark (BoatMesh's fishing boat, 11 m)
                    if (wake) b.Wake(-5.5f, 1.8f, 45f, 0.45f, 5.5f);
                    b.Light(new float3(0f, 5.2f, 0.6f), NavWhite);
                    b.Light(new float3(-1.6f, 2.7f, 1.2f), NavRed); b.Light(new float3(1.6f, 2.7f, 1.2f), NavGreen);
                    b.Light(new float3(0f, 3.4f, -0.8f), WorkLight * 0.8f);
                    break;
            }
            return b.Finish(k + (wake ? "Glow" : "GlowDrift"), true);
        }
    }
}
