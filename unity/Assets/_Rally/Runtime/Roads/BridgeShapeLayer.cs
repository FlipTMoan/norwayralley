using System;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.Roads
{
    /// <summary>
    /// The large bridges' superstructures (<see cref="BridgeShapes"/>) around the camera: the far shape out to <see cref="FarRadius"/>, from the
    /// table alone (no tile, no road needed), the full one within <see cref="NearRadius"/>. A bridge is built on the deck the road graph drew
    /// where its tiles are in (<see cref="SetDeck"/>), elsewhere on the table's surveyed heights, and again when its deck arrives. One bridge a
    /// frame. Towers and piers near the car are solid (one MeshCollider, layer Buildings), exactly the drawn boxes.
    /// </summary>
    public sealed class BridgeShapeLayer : IDisposable
    {
        public const float FarRadius = 9000f, NearRadius = 1800f, SolidRadius = 400f, Slack = 250f;

        struct Station { public float S, Top, Half, Aside; public float2 P; }
        sealed class Item
        {
            public BridgeSpec Spec; public GameObject Go; public bool Near, Built;
            public readonly List<Mesh> Meshes = new List<Mesh>();
            public readonly Dictionary<TileKey, List<Station>> Decks = new Dictionary<TileKey, List<Station>>();
            public Station[] Deck = new Station[0];
            public List<(float3 c, float3 h, float2 dir)> Feet; public MeshCollider Solid; public Mesh SolidMesh;
            public bool Dirty; public float NotBefore;
        }

        readonly Transform parent;
        readonly Func<Utm33, float> ground;
        readonly Func<IRoadQuery> roads;
        readonly Material solid, glow; readonly Material[] main, web;
        readonly Dictionary<BridgeSpec, Item> items = new Dictionary<BridgeSpec, Item>();
        readonly List<BridgeSpec> drop = new List<BridgeSpec>();
        /// <summary>Both radii times this (phones, the quality ladder).</summary>
        public float RadiusScale
        {
            get => radiusScale;
            set
            {
                if (value == radiusScale) return;
                radiusScale = value;   // hangers and truss bars are gone where the far shape takes over
                if (web != null) foreach (var m in web) m.SetVector("_Fade", Fade(value));
            }
        }
        float radiusScale = 1;
        static Vector4 Fade(float scale) => new Vector4(NearRadius * scale * 0.7f, NearRadius * scale, 0, 0);
        public int Vertices { get; private set; }
        public int Drawn => items.Count;

        /// <param name="ground">the natural ground at a point, NaN where no tile is loaded</param>
        /// <param name="roads">the drawn roads: nothing of a structure enters the room over them</param>
        public BridgeShapeLayer(Transform parent, Func<Utm33, float> ground, Func<IRoadQuery> roads)
        {
            this.parent = parent; this.ground = ground; this.roads = roads;
            solid = Make("Sights/Sights", "Bridges"); glow = Make("Sights/SightGlow", "Bridge glow");
            main = Bars("Bridge cables", new Vector4(60000, 64000, 0, 0)); web = Bars("Bridge hangers", Fade(1));
        }
        /// <summary>Rally/Cable twice: opaque where a bar is a pixel or more wide, blended where it is thinner.</summary>
        static Material[] Bars(string name, Vector4 fade)
        {
            var thin = Make("Bridges/Cable", name); if (thin == null) return null;
            thin.SetVector("_Fade", fade);
            var wide = new Material(thin) { name = name + " (wide)", renderQueue = (int)RenderQueue.Geometry + 10 };
            wide.SetFloat("_Solid", 1); wide.SetFloat("_Src", (float)BlendMode.One); wide.SetFloat("_Dst", (float)BlendMode.Zero); wide.SetFloat("_ZW", 1);
            return new[] { wide, thin };
        }
        static Material Make(string path, string name) { var s = Resources.Load<Shader>(path); return s != null && s.isSupported ? new Material(s) { name = name } : null; }

        /// <summary>The road runs of a drawn tile (null: the tile's roads are gone): the decks of large bridges among them carry their structure.</summary>
        public void SetDeck(TileKey key, List<RoadPolyline> lines)
        {
            foreach (var it in items.Values) if (it.Decks.Remove(key)) it.Dirty = true;
            if (lines == null) return;
            foreach (var line in lines)
            {
                if (line.Samples == null) continue;
                foreach (var sp in BridgeMesh.Spans(line.Samples))
                {
                    var pts = new List<double2>(sp.I1 - sp.I0 + 1);
                    for (int i = sp.I0; i <= sp.I1; i++) pts.Add(line.Samples[i].P);
                    var b = BridgeTable.Of(pts);
                    if (b == null) continue;
                    var it = Get(b); if (!it.Decks.TryGetValue(key, out var l)) it.Decks[key] = l = new List<Station>();
                    Stations(b, pts, i => line.Samples[sp.I0 + i].RoadY, RoadConstants.DeckHalf(line.Lanes.Half), l);
                    if (!it.Dirty) { it.Dirty = true; it.NotBefore = Time.realtimeSinceStartup + (it.Built ? 1.5f : 0); }   // its other tiles come right after: built once
                }
            }
        }

        /// <summary>A drawn deck's samples on a bridge. Two carriageways on one structure: the half width runs from the axis between them to this one's outer edge.</summary>
        static void Stations(BridgeSpec b, List<double2> pts, Func<int, float> roadY, float half, List<Station> into)
        {
            for (int i = 0; i < pts.Count; i++)
            {
                float s = b.Station(pts[i], out float off); if (s < -2 || s > b.Length + 2) continue;
                into.Add(new Station { S = s, P = (float2)(pts[i] - b.Origin), Top = RoadConstants.DeckTop(roadY(i)), Half = b.Sep > 0 ? off + half : half, Aside = off });
            }
        }

        Item Get(BridgeSpec b) { if (!items.TryGetValue(b, out var it)) items[b] = it = new Item { Spec = b }; return it; }

        /// <summary>The deck at a station: the drawn road's samples where they are in, else the table's axis and heights.</summary>
        public static DeckAt DeckOf(BridgeSpec b, float[] at, float2[] p, float[] top, float[] half)
        {
            return (float s, out float2 q, out float2 dir, out float y, out float h) =>
            {
                q = b.At(s, out dir); y = RoadConstants.DeckTop(b.RoadY(s)); h = 0;
                int n = at.Length; if (n < 2 || s < at[0] - 1 || s > at[n - 1] + 1) return;
                int i = Array.BinarySearch(at, s); if (i < 0) i = ~i; i = math.clamp(i, 1, n - 1);
                float gap = at[i] - at[i - 1]; if (gap > 40 || gap < 1e-3f) return;
                float t = math.saturate((s - at[i - 1]) / gap);
                y = math.lerp(top[i - 1], top[i], t); h = math.lerp(half[i - 1], half[i], t);
                if (b.Sep > 0) return;   // two carriageways: the table's axis runs between them
                q = math.lerp(p[i - 1], p[i], t); dir = math.normalizesafe(p[i] - p[i - 1], dir);
            };
        }

        static DeckAt DeckOf(Item it) { var all = new List<Station>(); foreach (var l in it.Decks.Values) all.AddRange(l); return DeckOf(it.Spec, all); }

        static DeckAt DeckOf(BridgeSpec b, List<Station> all)
        {
            all.Sort((a, c) => a.S.CompareTo(c.S));
            // A slip road's deck that joins near the end runs along the axis too, on its way down: the samples nearest the survey, and nearest the axis, are the bridge's (Osterøybrua: the slip road starts on the deck, level with it).
            if ((b.Form & 256) == 0)
            {
                var own = all.ToArray(); float Off(Station x) => math.abs(x.Top - RoadConstants.DeckTop(b.RoadY(x.S)));
                all = all.FindAll(x => { int at = Array.FindIndex(own, q => q.S >= x.S - 5.5f); for (int i = at; i < own.Length && own[i].S < x.S + 5.5f; i++) if (Off(own[i]) < Off(x) - 1 || b.Sep == 0 && own[i].Aside < x.Aside - 3) return false; return true; });
            }
            var keep = new List<Station>();
            foreach (var x in all)   // neighbouring tiles both hold the runs near their border; two carriageways: their mean
                if (keep.Count == 0 || x.S - keep[keep.Count - 1].S > 1.5f) keep.Add(x);
                else if (b.Sep > 0) { var k = keep[keep.Count - 1]; k.Top = (k.Top + x.Top) / 2; k.Half = math.max(k.Half, x.Half); keep[keep.Count - 1] = k; }
            if (b.Sep > 0)   // the two carriageways' samples alternate along the axis: at each, the wider edge and the mean height of those within a sample's length
            {
                var own = keep.ToArray();
                for (int i = 0; i < own.Length; i++)
                {
                    var k = own[i]; float sum = 0; int n = 0;
                    for (int j = i; j >= 0 && k.S - own[j].S < 5.5f; j--) { sum += own[j].Top; n++; k.Half = math.max(k.Half, own[j].Half); }
                    for (int j = i + 1; j < own.Length && own[j].S - k.S < 5.5f; j++) { sum += own[j].Top; n++; k.Half = math.max(k.Half, own[j].Half); }
                    k.Top = sum / n; keep[i] = k;
                }
            }
            return DeckOf(b, keep.ConvertAll(x => x.S).ToArray(), keep.ConvertAll(x => x.P).ToArray(), keep.ConvertAll(x => x.Top).ToArray(), keep.ConvertAll(x => x.Half).ToArray());
        }

        static float Distance(BridgeSpec b, double2 p) => (float)math.length(math.max(math.max(b.Min - p, p - b.Max), 0));

        /// <summary>Drops, builds (one bridge a call; all with <paramref name="timed"/> false) and switches the colliders.</summary>
        public void Update(Utm33 focus, Utm33 car, bool timed = true)
        {
            if (solid == null || !BridgeTable.On || timed && Time.frameCount % 8 != 0) return;   // looks round every eighth frame
            var f = new double2(focus.E, focus.N); var c = new double2(car.E, car.N);
            drop.Clear();
            foreach (var kv in items) if (Distance(kv.Key, f) > FarRadius * RadiusScale + Slack && kv.Value.Decks.Count == 0) drop.Add(kv.Key);
            foreach (var b in drop) { Clear(items[b]); items.Remove(b); }
            for (int pass = 0; pass < (timed ? 1 : 100); pass++)
            {
                if (timed && !WorkBudget.Left) break;
                BridgeSpec best = null; float bestD = float.MaxValue; bool bestNear = false;
                foreach (var b in BridgeTable.All)
                {
                    float d = Distance(b, f); if (d > FarRadius * RadiusScale || d >= bestD) continue;
                    items.TryGetValue(b, out var it);
                    bool near = d < NearRadius * RadiusScale + (it != null && it.Near ? Slack : 0);
                    if (it != null && it.Built && it.Near == near && !(it.Dirty && Time.realtimeSinceStartup >= it.NotBefore)) continue;
                    best = b; bestD = d; bestNear = near;
                }
                if (best == null) break;
                Show(Get(best), bestNear);
            }
            foreach (var it in items.Values) Collide(it, Distance(it.Spec, c));
        }

        /// <summary>The bridges whose decks are in (<see cref="SetDeck"/>), each with its full shape on its present deck and how many tiles gave it (surveys).</summary>
        public IEnumerable<(BridgeSpec spec, BridgeParts parts, DeckAt deck, int tiles)> WithDecks()
        {
            foreach (var it in items.Values)
            {
                if (it.Decks.Count == 0) continue;
                var b = it.Spec; var deck = DeckOf(it);
                yield return (b, BridgeShapes.Build(b, deck, p => ground(new Utm33(b.Origin.x + p.x, b.Origin.y + p.y)), true, roads()), deck, it.Decks.Count);
            }
        }

        void Show(Item it, bool near)
        {
            Clear(it); it.Near = near; it.Built = true; it.Dirty = false;
            var b = it.Spec; var parts = BridgeShapes.Build(b, DeckOf(it), p => ground(new Utm33(b.Origin.x + p.x, b.Origin.y + p.y)), near, it.Decks.Count > 0 ? roads() : null);
            it.Feet = parts.Feet;
            it.Go = new GameObject("Bridge " + b.Name) { layer = RallyLayers.Buildings };
            it.Go.transform.SetParent(parent, false);
            it.Go.transform.position = FloatingOrigin.ToWorld(new Utm33(b.Origin.x, b.Origin.y), 0);
            int v = parts.Solid.Vertices;
            Part(it, "solid", parts.Solid.Finish("Bridge " + b.Name), solid == null ? null : new[] { solid }, near);
            Part(it, "cables", BarMesh(parts.Main, "Cables " + b.Name), main, false);
            Part(it, "hangers", BarMesh(parts.Web, "Hangers " + b.Name), web, false);
            Part(it, "lights", parts.Solid.FinishGlow("Lights " + b.Name), glow == null ? null : new[] { glow }, false);
            Vertices = v + 4 * (parts.Main.Count + parts.Web.Count);
            RallyLog.Info(FormattableString.Invariant($"bridge: {b.Name} {(near ? "near" : "far")}, {b.Kind} {b.Span:0} m, {v / 3 + 2 * (parts.Main.Count + parts.Web.Count)} triangles, deck from {it.Decks.Count} tiles"));
        }

        void Part(Item it, string name, Mesh mesh, Material[] mats, bool shadows)
        {
            if (mesh == null) return;
            if (mats == null) { RallyObjects.Destroy(mesh); return; }
            it.Meshes.Add(mesh);
            var go = new GameObject(name); go.transform.SetParent(it.Go.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterials = mats;
            r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off; r.receiveShadows = shadows;
            r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        /// <summary>Four vertices a bar for Rally/Cable: the end, the bar's direction, its radius with the side as the sign.</summary>
        static Mesh BarMesh(List<Bar> bars, string name)
        {
            if (bars.Count == 0) return null;
            var p = new List<Vector3>(bars.Count * 4); var c = new List<Color32>(bars.Count * 4); var u = new List<Vector4>(bars.Count * 4); var t = new List<int>(bars.Count * 6);
            foreach (var b in bars)
            {
                var d = math.normalizesafe(b.B - b.A, new float3(0, 1, 0)); int i = p.Count;
                p.Add(b.A); p.Add(b.A); p.Add(b.B); p.Add(b.B);
                for (int k = 0; k < 4; k++) { c.Add(b.Colour); u.Add(new Vector4(d.x, d.y, d.z, k % 2 == 0 ? -b.R : b.R)); }
                t.Add(i); t.Add(i + 1); t.Add(i + 3); t.Add(i); t.Add(i + 3); t.Add(i + 2);
            }
            var m = new Mesh { name = name, indexFormat = p.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            m.SetVertices(p); m.SetColors(c); m.SetUVs(0, u); m.SetTriangles(t, 0); m.RecalculateBounds();
            var bb = m.bounds; bb.Expand(4f); m.bounds = bb;
            m.UploadMeshData(true);
            return m;
        }

        /// <summary>The feet's boxes as one collider while the car is within <see cref="SolidRadius"/>.</summary>
        void Collide(Item it, float d)
        {
            bool want = it.Go != null && it.Near && it.Feet != null && it.Feet.Count > 0 && d < SolidRadius + (it.Solid != null ? 100 : 0);
            if (want == (it.Solid != null)) return;
            if (!want) { RallyObjects.Destroy(it.Solid); RallyObjects.Destroy(it.SolidMesh); it.Solid = null; it.SolidMesh = null; return; }
            var buf = new BridgeMesh.Buf(); var grey = new Color32(128, 128, 128, 255);
            foreach (var (c, h, dir) in it.Feet) buf.Box(c, dir, h.x, h.z, h.y, grey, grey);
            it.SolidMesh = BridgeMesh.ToSolid(buf, "Bridge feet");
            it.Solid = it.Go.AddComponent<MeshCollider>(); it.Solid.sharedMesh = it.SolidMesh;
        }

        void Clear(Item it)
        {
            foreach (var m in it.Meshes) RallyObjects.Destroy(m); it.Meshes.Clear();
            if (it.SolidMesh != null) RallyObjects.Destroy(it.SolidMesh); it.SolidMesh = null; it.Solid = null;
            if (it.Go != null) RallyObjects.Destroy(it.Go); it.Go = null; it.Built = false;
        }

        public void Dispose()
        {
            foreach (var it in items.Values) Clear(it); items.Clear();
            foreach (var m in new[] { solid, glow, main?[0], main?[1], web?[0], web?[1] }) if (m != null) RallyObjects.Destroy(m);
        }
    }
}
