using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>
    /// Architect-drawn toilets of the National Tourist Routes (owner, 2026-12-31; tasks/plan_20261231_ruins_and_toilets.md). Plans: © OpenStreetMap contributors (ODbL). Shapes and colours: photos on
    /// nasjonaleturistveger.no, looked at, nothing kept. Heights: Kartverket's DOM/DTM on this machine where it is named, else est. from the photos against a door of 2.1 m.
    /// </summary>
    public static partial class LandmarkTable
    {
        static float3[] Corners(params float[] v) { var r = new float3[v.Length / 3]; for (int i = 0; i < r.Length; i++) r[i] = new float3(v[3 * i], v[3 * i + 1], v[3 * i + 2]); return r; }

        /// <summary>An upright body: the plan's corners (x, y, height), from 1.2 m under the ground; the walls' colours corner by corner, then the top's.</summary>
        static LandmarkBody Upright(float[] xyh, params uint[] rgb)
        {
            int n = xyh.Length / 3; var p = new float3[2 * n]; var f = new int[n + 1][]; f[n] = new int[n];
            for (int i = 0; i < n; i++) { p[i] = new float3(xyh[3 * i], -1.2f, xyh[3 * i + 1]); p[n + i] = new float3(xyh[3 * i], xyh[3 * i + 2], xyh[3 * i + 1]); f[i] = new[] { i, (i + 1) % n, n + (i + 1) % n, n + i }; f[n][i] = n + i; }
            return new LandmarkBody { P = p, F = f, Rgb = rgb, MaxLod = 2 };
        }

        /// <summary>A door or a pane: an upright rectangle from a to b, 5 cm off the wall whose outside is on the right of a → b.</summary>
        static LandmarkBody Pane(float ax, float ay, float bx, float by, float y0, float y1, uint rgb)
        {
            var d = math.normalize(new float2(bx - ax, by - ay)); float ox = d.y * 0.05f, oy = -d.x * 0.05f;
            return new LandmarkBody { P = Corners(ax + ox, y0, ay + oy, bx + ox, y0, by + oy, bx + ox, y1, by + oy, ax + ox, y1, ay + oy), F = new[] { new[] { 0, 1, 2, 3 } }, Rgb = new[] { rgb }, Thin = true, MaxLod = 1 };
        }

        /// <summary>The joints of diamond shingles on an upright wall from a to b, ha and hb high: dark lines both ways, 2 cm off it.</summary>
        static LandmarkBody Shingles(float ax, float ay, float ha, float bx, float by, float hb, uint rgb)
        {
            const float Step = 0.62f, Rise = 1.25f, Half = 0.022f; float2 a = new float2(ax, ay), b = new float2(bx, by); float len = math.distance(a, b); var d = (b - a) / len; var o = new float2(d.y, -d.x) * 0.02f;
            float Top(float u) => math.lerp(ha, hb, u / len); var p = new System.Collections.Generic.List<float3>();
            foreach (int way in new[] { 1, -1 })
                for (float c = way > 0 ? -10 : 0; c < len + 10; c += Step)
                {
                    // the line u = c + v / (way · Rise) between the ground, the wall's ends and its slanting top
                    float U(float v) => c + v / (way * Rise); float v0 = -0.4f, v1 = 8;
                    float e0 = (0 - c) * way * Rise, e1 = (len - c) * way * Rise; v0 = math.max(v0, math.min(e0, e1)); v1 = math.min(v1, math.max(e0, e1));
                    float slope = (hb - ha) / len, at = (ha + slope * c) / (1 - slope / (way * Rise)); v1 = math.min(v1, at);
                    if (v1 < v0 + 0.05f) continue;
                    foreach (var (v, s) in new[] { (v0, -Half), (v0, Half), (v1, Half), (v1, -Half) }) { var q = a + d * math.clamp(U(v) + s, 0, len) + o; p.Add(new float3(q.x, v, q.y)); }
                }
            var f = new int[p.Count / 4][]; var r = new uint[f.Length]; for (int i = 0; i < f.Length; i++) { f[i] = new[] { 4 * i, 4 * i + 1, 4 * i + 2, 4 * i + 3 }; r[i] = rgb; }
            return new LandmarkBody { P = p.ToArray(), F = f, Rgb = r, Thin = true, MaxLod = 0 };
        }

        static LandmarkSpec RestStop(string name, string slug, long id, double e, double n, float[] ring, string src) => new LandmarkSpec
        { Name = name, Slug = slug, Type = 'w', Id = id, Anchor = new double2(e, n), Footprint = Ring(ring), OneBase = true, Cladding = Cladding.Render, Deep = true, Clearing = new[] { new float3(0, 0, 8) }, Src = "OSM w" + id + "; " + src };

        /// <summary>Ersfjordstranda on Senja: "Gulldassen", a leaning triangle in golden metal.</summary>
        static LandmarkSpec Gulldassen()
        {
            const uint Gold = 0x9a7626, Dark = 0x5f4f22, Joint = 0x5d4718;
            var s = RestStop("Gulldassen", "gulldassen", 560389190, 593669.9, 7709609.91, new[] { -0.71f, -3.3f, 3.36f, 0.88f, -2.65f, 2.43f },
                "nasjonaleturistveger.no Ersfjordstranda (Tupelo Arkitektur, 2014), tu.no: 5.5 m high; which corner is the high one from the two official photos against the road and the sea; the other heights est.");
            s.Bodies = new[]
            {
                Upright(new[] { -0.71f, -3.3f, 3.9f, 2.6f, 0.1f, 5.5f, 2.3f, 1.15f, 5.3f, -2.65f, 2.43f, 1.7f }, Gold, Dark, Gold, Gold, 0xb79a5a),
                Shingles(-0.71f, -3.3f, 3.9f, 2.6f, 0.1f, 5.5f, Joint), Shingles(2.3f, 1.15f, 5.3f, -2.65f, 2.43f, 1.7f, Joint),
                Pane(0.05f, -2.52f, 0.68f, -1.88f, 0, 2.1f, 0xb5344c), Pane(1.1f, 1.46f, 0.2f, 1.69f, 0, 2.1f, 0x8d6d34),
            };
            return s;
        }

        /// <summary>Hellåga on Fv17: a wave of concrete in shingles of tempered glass, the steep side to the road.</summary>
        static LandmarkSpec Hellaga()
        {
            var s = RestStop("Hellåga", "hellaga", 598500283, 423089.63, 7355953.22, new[] { -5.12f, -0.31f, -3.77f, -3.47f, 5.12f, 0.31f, 3.77f, 3.47f },
                "nasjonaleturistveger.no Hellåga (Nordplan, Arild Waage, 2006); length, height 3.3 m and the steep side from Kartverket's DOM/DTM (raw/dom1, raw/dtm2, CC BY 4.0)");
            s.Sweeps = new[] { new LandmarkSweep { Az = 337, Width = 9.6f, Thick = 0.3f, Rgb = 0x9fb9c0, Under = 0x8d8578, Joints = 0x5f757c, Glass = new float3(-1.4f, 1.35f, 1.1f), GlassRgb = 0x6fa9b0, FrameRgb = 0x9fb0b2,
                Section = new[] { -1.6f, -1, -1.72f, 0.5f, -1.75f, 1.3f, -1.62f, 2.1f, -1.3f, 2.85f, -0.8f, 3.25f, -0.25f, 3.35f, 0.35f, 3.05f, 0.9f, 2.45f, 1.35f, 1.65f, 1.7f, 0.7f, 2.1f, -1 } } };
            return s;
        }

        /// <summary>Flotane on Aurlandsfjellet: a tilted box of board-marked concrete, its south wall mirror glass with solar cells.</summary>
        static LandmarkSpec Flotane()
        {
            const uint C = 0x908e88, G = 0x4a5660;
            var s = RestStop("Flotane", "flotane", 701442050, 85992.54, 6787922.49, new[] { -2.52f, 2.66f, -3.1f, -2.22f, 2.55f, -2.44f, 3.07f, 2f },
                "nasjonaleturistveger.no Flotane (LJB, Lars Berge); ridge 3.3 m, its place and the roof's slope from Kartverket's DOM/DTM (raw/dom1, raw/dtm2, CC BY 4.0); the walls' lean from the photo");
            // Section from north to south: the foot, the overhanging north edge, the ridge, the foot of the glass.
            float3 At(float x, float y, float h) => new float3(x, h, y);
            s.Bodies = new[]
            {
                new LandmarkBody { MaxLod = 2, Rgb = new[] { C, C, C, C, C }, F = new[] { new[] { 0, 1, 2, 3 }, new[] { 4, 5, 6, 7 }, new[] { 0, 1, 5, 4 }, new[] { 1, 2, 6, 5 }, new[] { 2, 3, 7, 6 } },
                    P = new[] { At(-2.57f, 1.37f, -1.2f), At(-2.5f, 2.6f, 1.75f), At(-2.9f, -1f, 3.35f), At(-3.08f, -2.7f, -1.2f), At(2.83f, 1.27f, -1.2f), At(2.95f, 2.5f, 1.75f), At(2.6f, -1.1f, 3.35f), At(2.42f, -2.8f, -1.2f) } },
                new LandmarkBody { MaxLod = 2, Thin = true, Rgb = new[] { G }, F = new[] { new[] { 0, 1, 2, 3 } }, P = new[] { At(-2.7f, -1.12f, 3.2f), At(2.4f, -1.22f, 3.2f), At(2.25f, -2.2f, 0.55f), At(-2.85f, -2.1f, 0.55f) } },
                new LandmarkBody { MaxLod = 0, Thin = true, Rgb = new[] { C, C }, F = new[] { new[] { 0, 1, 2, 3 }, new[] { 4, 5, 6, 7 } },
                    P = new[] { At(-0.28f, -1.2f, 3.2f), At(-0.2f, -1.2f, 3.2f), At(-0.34f, -2.18f, 0.55f), At(-0.42f, -2.18f, 0.55f), At(-2.8f, -1.62f, 1.95f), At(2.3f, -1.72f, 1.95f), At(2.3f, -1.75f, 1.87f), At(-2.8f, -1.65f, 1.87f) } },
            };
            return s;
        }

        /// <summary>Akkarvikodden in Lofoten: rusted steel plates, two peaks like the mountains behind.</summary>
        static LandmarkSpec Akkarvikodden()
        {
            const uint Rust = 0x8a4c27, Roof = 0xb4bcc0, Slab = 0x85837c;
            // Along the long side from the south-east corner (the narrow peak, 1.4 m) to the north-west one; corners of OSM's plan.
            float2 a = new float2(3.29f, 0.52f), b = new float2(-1.46f, 3), back = new float2(1.46f, -2.99f) - a; float len = math.distance(a, b);
            float2 X(float along, float depth) => math.lerp(a, b, along / len) + back * depth;
            LandmarkBody Peak(float x0, float h0, float x1, float h1)
            {
                float2 p = X(x0, 0), q = X(x1, 0), r = X(x1, 1), t = X(x0, 1); return Upright(new[] { p.x, p.y, h0, q.x, q.y, h1, r.x, r.y, h1, t.x, t.y, h0 }, Rust, Rust, Rust, x0 == 0 ? 0xa9a49au : Rust, Roof);
            }
            var s = RestStop("Akkarvikodden", "akkarvikodden", 199080264, 422608.43, 7539777.62, new[] { 3.29f, 0.52f, -1.46f, 3f, -3.29f, -0.53f, 1.46f, -2.99f },
                "nasjonaleturistveger.no Akkarvikodden (Manthey Kula, 2009); corten plates (architects' text); the two peaks and the concrete doors from the photo, heights est.");
            float2 d0 = X(0.15f, 0), d1 = X(0.95f, 0), d2 = X(4.4f, 0), d3 = X(5.25f, 0);
            s.Bodies = new[] { Peak(0, 4.5f, 1.4f, 2.4f), Peak(1.4f, 2.4f, len, 4.5f), Pane(d0.x, d0.y, d1.x, d1.y, 0, 2.2f, Slab), Pane(d2.x, d2.y, d3.x, d3.y, 0, 2.2f, Slab) };
            return s;
        }

        /// <summary>Strømbu in Rondane: a drum of concrete with a slanting roof, the turf that climbs from the car park to the roof terrace.</summary>
        static LandmarkSpec Strombu()
        {
            const uint C = 0x9b9992; var ring = new[] { 1.65f, 2.24f, 0.63f, 2.76f, -0.63f, 2.86f, -1.04f, 2.89f, -2.16f, 2.08f, -2.4f, 1.65f, -2.89f, 0.8f, -2.92f, 0.35f, -2.75f, -0.11f, -2.57f, -0.57f, -2.22f, -1.49f, -0.61f, -2.51f, 0.19f, -3.02f, 0.61f, -3.05f, 1.69f, -2.69f, 2.15f, -2.27f, 2.6f, -1.86f, 2.88f, -0.99f, 2.98f, 0.35f, 2.59f, 0.82f, 2.24f, 1.75f };
            int n = ring.Length / 2; var up = new float[3 * n]; var rgb = new uint[n + 1];
            for (int i = 0; i < n; i++) { up[3 * i] = ring[2 * i]; up[3 * i + 1] = ring[2 * i + 1]; up[3 * i + 2] = 3.9f - 0.28f * (ring[2 * i] + 2.9f); rgb[i] = C; }
            rgb[n] = 0x7f7d77;
            var s = RestStop("Strømbu", "strombu", 932596388, 240428.93, 6875333.99, ring,
                "w932592042 (the kiosk under the terrace); nasjonaleturistveger.no Strømbu (Carl-Viggo Hølmebakk); heights and the turf slope from Kartverket's DOM/DTM (raw/dom1, raw/dtm2, CC BY 4.0)");
            s.Hide = new long[] { 932592042 }; s.Clearing = new[] { new float3(-10, -2, 21) };
            float2 k = new float2(240411.9f - 240428.93f, 6875330.95f - 6875333.99f); var house = Ring(new[] { 2f, 13.27f, -3.77f, 1.18f, -7.22f, -5.26f, -2.88f, -6.49f, -0.2f, -1.77f, 3.36f, -2.05f, 3.6f, 1.53f, 1.22f, 3.04f, 5.25f, 11.68f });
            for (int i = 0; i < house.Length; i++) house[i] += k;
            s.Parts = new[] { new LandmarkPart { Ring = house, H = 3.9f, Wall = C, RoofRgb = 0x8b8982, DirDeg = -1, MaxLod = 2 } };
            // The terrace's railing: two bars and a post at each corner, along the roof's edge.
            var rp = new System.Collections.Generic.List<float3>(); void Bar(float3 a, float3 b, float3 t) { rp.Add(a); rp.Add(b); rp.Add(b + t); rp.Add(a + t); }
            for (int i = 0; i < house.Length; i++)
            {
                float2 a = house[i], b = house[(i + 1) % house.Length];
                foreach (float y in new[] { 4.4f, 4.9f }) Bar(new float3(a.x, y, a.y), new float3(b.x, y, b.y), new float3(0, 0.06f, 0));
                Bar(new float3(a.x, 3.9f, a.y), new float3(a.x, 4.96f, a.y), math.normalize(new float3(b.x - a.x, 0, b.y - a.y)) * 0.06f);
            }
            var rf = new int[rp.Count / 4][]; var rr = new uint[rf.Length]; for (int i = 0; i < rf.Length; i++) { rf[i] = new[] { 4 * i, 4 * i + 1, 4 * i + 2, 4 * i + 3 }; rr[i] = 0xb9bbbb; }
            s.Bodies = new[]
            {
                new LandmarkBody { P = rp.ToArray(), F = rf, Rgb = rr, Thin = true, MaxLod = 1 }, Upright(up, rgb), Upright(new[] { 0.45f, 1.5f, 5.2f, 0.45f, 0.9f, 5.2f, 0.95f, 0.9f, 5.2f, 0.95f, 1.5f, 5.2f }, C, C, C, C, C),
                new LandmarkBody { MaxLod = 2, Rgb = new uint[] { 0x4f5c2c, 0x4f5c2c, C, C, C }, F = new[] { new[] { 0, 1, 2 }, new[] { 0, 2, 3 }, new[] { 0, 1, 5, 4 }, new[] { 0, 3, 7, 4 }, new[] { 1, 2, 6, 5 } },
                    P = Corners(-13.4f, 3.6f, 5.4f, -13.4f, 2f, -12f, -1.6f, 0, -11.5f, -4.4f, 0, 3.6f, -13.4f, -0.4f, 5.4f, -13.4f, -0.4f, -12f, -1.6f, -0.4f, -11.5f, -4.4f, -0.4f, 3.6f) },
            };
            return s;
        }
    }
}
