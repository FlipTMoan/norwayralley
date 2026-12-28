using System;
using System.Collections.Generic;
using System.Globalization;
using Rally.Core;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Roads
{
    /// <summary>
    /// Closed booms where a road leaves Norway (owner 2026-12-27: "The border crossing roads should have closed barriers showing "Grense""): a red and white boom across the whole road on the
    /// Norwegian side, with a plate GRENSE on its middle that both sides can read. The places are a small table made from OpenStreetMap (bake/make_border_crossings.py); the road's own drawn line
    /// and width there decide where the post, the rest and the boom go, both off the carriageway and its shoulder. Solid. Raised where the stage goes through (<see cref="Update"/>).
    /// </summary>
    public sealed class BorderBooms : IDisposable
    {
        /// <summary>One crossing of the table: the place, the way out of Norway (unit, E and N), the road's width there by its tags (m), its class, S, F or R beyond, its name or number.</summary>
        public struct Row { public long Way; public double2 At, Out; public float Width; public string Kind, Name; public char Country; }

        public sealed class Boom
        {
            public Row Row; public double2 At, Out, Post, Rest; public float Half, Length; public bool PostStands, RestStands;
            /// <summary>Where a car stops: on the way out, on the way in.</summary>
            public readonly List<StopLine> Lines = new List<StopLine>(2);
            /// <summary>0 closed, 1 raised; what it is on its way to.</summary>
            public float Open; public bool Raise;
            internal GameObject Go; internal Transform Arm; internal Mesh Mesh, ArmMesh; internal readonly List<SignAtlas.Face> Faces = new List<SignAtlas.Face>(2); internal float Shown = -1;
        }

        /// <summary>The post and the rest stand this far beyond the shoulder (m); the boom's height; the plate's width at most and at least (m), its height for its width; seconds to raise it.</summary>
        public const float Beside = 0.4f, BoomY = 1.25f, PlateW = 4.8f, PlateLeast = 1.6f, PlateShare = 0.27f, RaiseS = 3f;
        /// <summary>A row's road is looked for this far from its place (m).</summary>
        const double RoadM = 12;

        /// <summary>
        /// Two roads go through Sweden for a short way and come back: Sylsjøvegen in Tydal (0.5 km) and a mountain road south of Narvik (2.4 km). True: closed at both ends like every other
        /// crossing; false: open, so one can drive through. The owner is asked (2026-12-27). This is the one line to change.
        /// </summary>
        public static bool CloseThroughRoads = true;
        /// <summary>Their ways in the table, one at each end; nothing else is reached by them abroad.</summary>
        public static readonly long[] ThroughRoads = { 740011265, 410369236, 1102902939, 1102902940 };

        static Row[] table;
        public static Row[] Table => table ??= Closed(Parse(Resources.Load<TextAsset>("Border/Crossings")?.text), CloseThroughRoads);

        /// <summary>The rows that get a boom.</summary>
        public static Row[] Closed(Row[] rows, bool through) => through ? rows : Array.FindAll(rows, r => Array.IndexOf(ThroughRoads, r.Way) < 0);

        /// <summary>The table's lines (bake/make_border_crossings.py); a broken line is left out.</summary>
        public static Row[] Parse(string text)
        {
            var rows = new List<Row>(); var inv = CultureInfo.InvariantCulture;
            foreach (var line in (text ?? "").Split('\n'))
            {
                var c = line.TrimEnd('\r').Split('\t');
                if (c.Length != 8 || !long.TryParse(c[0], out long way) || !int.TryParse(c[1], NumberStyles.Integer, inv, out int e) || !int.TryParse(c[2], NumberStyles.Integer, inv, out int n)
                    || !int.TryParse(c[3], out int deg) || !int.TryParse(c[4], out int w) || c[6].Length != 1) continue;
                double a = math.radians((double)deg);
                rows.Add(new Row { Way = way, At = new double2(e, n) * 0.1, Out = new double2(math.sin(a), math.cos(a)), Width = w * 0.1f, Kind = c[5], Country = c[6][0], Name = c[7] });
            }
            return rows.ToArray();
        }

        /// <summary>
        /// The boom of a row on the drawn road: <paramref name="on"/> its line there, <paramref name="road"/> its direction, <paramref name="half"/> half its carriageway. <paramref name="free"/>: may
        /// a post stand there (no other road's lane or shoulder)? The post stands right of the traffic out of Norway, or left when only that side is free; without room for the rest on the other
        /// side the boom ends at the shoulder's edge. Pure.
        /// </summary>
        /// <param name="reach">the post may stand this much farther out (m), the boom over what lies between</param>
        public static Boom Plan(in Row row, double2 on, double2 road, float half, Func<double2, bool> free, float reach = 0f)
        {
            double2 dir = math.dot(road, row.Out) < 0 ? -road : road, right = new double2(dir.y, -dir.x);
            float edge = half + RoadConstants.ShoulderOf(half) + Beside;
            float post = edge;
            for (float more = 0f; more <= reach; more += 0.5f)
            {
                bool there = free(on + right * (edge + more)); if (!there && !free(on - right * (edge + more))) continue;
                if (!there) right = -right; post = edge + more; break;
            }
            var b = new Boom { Row = row, At = on, Out = dir, Half = half, Post = on + right * post, Rest = on - right * edge, Length = post + edge };
            b.PostStands = free(b.Post); b.RestStands = free(b.Rest); if (!b.RestStands) b.Length -= Beside;
            float room = half + RoadConstants.ShoulderOf(half);
            b.Lines.Add(new StopLine { Point = on - dir * 1.5, Dir = dir, Half = room }); b.Lines.Add(new StopLine { Point = on + dir * 1.5, Dir = -dir, Half = room });
            return b;
        }

        /// <summary>The plate on a boom of this length (m): 3 m on a narrow road, half the boom on a wide one, never wider than the boom has room for. Large, because a phone shows a metre 80 m away in six pixels.</summary>
        public static float2 PlateOf(float length) { float w = math.max(PlateLeast, math.min(length - 1.2f, math.clamp(length * 0.5f, 3f, PlateW))); return new float2(w, PlateShare * w); }

        /// <summary>White with a black edge and GRENSE in the road signs' letters; painted at 0.4 of its size.</summary>
        public static SignDesign Plate() => new SignDesign
        {
            Key = "border:GRENSE", Shape = PlateShape.Rect, WidthMm = 1200, HeightMm = 320,
            Paint = c => { c.Fill(Color.black); c.Rect(14, 14, 1172, 292, 8, Color.white); c.Text("GRENSE", 600, 160, 215, Color.black, true, 1090); },
        };
        static SignDesign Lamp() => new SignDesign { Key = "border:lamp", Shape = PlateShape.Rect, WidthMm = 40, HeightMm = 40, Paint = c => c.Fill(new Color(0.86f, 0.05f, 0.05f)) };

        // ---- which there are

        readonly RoadGraph roads; readonly SignAtlas atlas; readonly Func<Utm33, float> ground; readonly Transform root; readonly Material plain; readonly Row[] rows;
        readonly Dictionary<int, Boom> booms = new Dictionary<int, Boom>(); readonly List<int> near = new List<int>(); readonly List<int> gone = new List<int>(); readonly HashSet<int> told = new HashSet<int>();
        double2 nearAt = double.PositiveInfinity; float sinceTry = 1f;
        /// <summary>The rows within this of the eye are watched (m): farther than any road the game has loaded.</summary>
        public const double NearM = 20_000;

        public BorderBooms(RoadGraph roads, SignAtlas atlas, Transform parent, Func<Utm33, float> ground, Row[] rows = null)
        {
            this.roads = roads; this.atlas = atlas; this.ground = ground; this.rows = rows ?? Table;
            root = new GameObject("Border booms").transform; root.SetParent(parent, false);
            var s = Resources.Load<Shader>("Signs/Sign"); plain = s != null ? new Material(s) { name = "Border boom" } : null;
        }

        /// <summary>The booms about (drawn, and solid).</summary>
        public IEnumerable<Boom> All => booms.Values;

        /// <summary>The rows (their numbers) within <see cref="NearM"/> of a place.</summary>
        public static void Near(Row[] rows, double2 at, List<int> into) { into.Clear(); for (int i = 0; i < rows.Length; i++) if (math.distancesq(rows[i].At, at) < NearM * NearM) into.Add(i); }

        /// <summary>
        /// A road link a closed boom stands across: no traffic starts towards it or comes from it (Traffic/TrafficNet.Shut). <paramref name="open"/>: that row's boom is raised.
        /// </summary>
        public static bool Shuts(Row[] rows, List<int> near, RoadLink link, Func<int, bool> open)
        {
            foreach (int i in near)
            {
                var r = rows[i];
                for (int k = 1; k < link.Points.Count; k++)
                {
                    double2 a = link.Points[k - 1], ab = link.Points[k] - a; double l2 = math.lengthsq(ab); if (l2 < 1e-6) continue;
                    double t = math.clamp(math.dot(r.At - a, ab) / l2, 0, 1);
                    if (math.distancesq(r.At, a + ab * t) > 6 * 6 || math.abs(math.dot(ab, r.Out)) < 0.7 * math.sqrt(l2)) continue;
                    if (open == null || !open(i)) return true;
                    break;
                }
            }
            return false;
        }
        public bool Shuts(RoadLink link) => near.Count > 0 && Shuts(rows, near, link, i => raised != null && raised(rows[i].At, rows[i].Out));

        Func<double2, double2, bool> raised;

        /// <summary>
        /// The booms within <paramref name="draw"/> m of the eye stand on their roads; <paramref name="raise"/> says of a place and the way out of Norway there whether the player's own route goes
        /// through (its boom is up, whoever looks).
        /// </summary>
        public void Update(float3 eye, float draw, float dt, Func<double2, double2, bool> raise)
        {
            raised = raise;
            var u = FloatingOrigin.ToUtm(eye); var at = new double2(u.E, u.N);
            if (math.distancesq(at, nearAt) > 2000.0 * 2000.0) { nearAt = at; Near(rows, at, near); }
            if (near.Count == 0 && booms.Count == 0) return;
            sinceTry += dt; bool ask = sinceTry > 0.5f; if (ask) sinceTry = 0f;   // the roads come in over seconds
            if (ask) foreach (int i in near)
            {
                if (booms.ContainsKey(i) || math.distancesq(rows[i].At, at) > (double)draw * draw) continue;
                var b = Placed(roads, rows[i]); if (b == null) continue;   // its road is not loaded yet
                b.Raise = raise != null && raise(b.At, b.Out); b.Open = b.Raise ? 1f : 0f;
                booms[i] = b; Make(b);
                if (told.Add(i)) RallyLog.Info(FormattableString.Invariant($"border: a boom on way {b.Row.Way} {b.Row.Name}, road {2 * b.Half:0.0} m, boom {b.Length:0.0} m, post {(b.PostStands ? "clear" : "none")}, rest {(b.RestStands ? "clear" : "none")}{(b.Raise ? ", raised: the route goes through" : "")}"));
            }
            gone.Clear();
            foreach (var kv in booms)
            {
                var b = kv.Value;
                if (math.distancesq(b.At, at) > draw * 1.15 * draw * 1.15) { gone.Add(kv.Key); continue; }
                b.Raise = raise != null && raise(b.At, b.Out);
                b.Open = math.clamp(b.Open + (b.Raise ? dt : -dt) / RaiseS, 0f, 1f);
                if (b.Arm == null || math.abs(b.Shown - b.Open) < 1e-3f) continue;
                b.Shown = b.Open; b.Arm.localRotation = Quaternion.Euler(-84f * math.smoothstep(0f, 1f, b.Open), 0, 0);
            }
            foreach (int i in gone) { Drop(booms[i]); booms.Remove(i); }
        }

        /// <summary>
        /// The boom of a row on the roads as they are drawn; null while its road is not there. Where its post would stand on another road's carriageway or shoulder on both sides (the customs yard
        /// at Ørje) it stands farther back in Norway on the same way, up to <see cref="BackM"/>, else beyond the next lane, up to <see cref="ReachM"/>.
        /// </summary>
        public static Boom Placed(RoadGraph roads, in Row row)
        {
            var p = new Utm33(row.At.x, row.At.y);
            if (!roads.Nearest(p, RoadM, RoadLayer.Ground, 0, id => true, out var hit)) return null;
            // the way of the table when it is there: a parallel road or path may be nearer
            long way = row.Way; if (hit.Id != way && roads.Nearest(p, RoadM, RoadLayer.Ground, 0, id => id == way, out var own)) hit = own;
            if (hit.Bridge || hit.Tunnel || math.abs(math.dot(hit.Tangent, row.Out)) < 0.5) return null;
            bool Clear(double2 q) => Free(roads, q);
            Boom first = null; long on = hit.Id; var at = hit; var dir = row.Out;
            for (double back = 0; back <= BackM; back += 2)
            {
                var b = Plan(row, at.Point, at.Tangent, at.Half, Clear); if (b.PostStands) return b;
                first ??= b; dir = b.Out; var next = at.Point - dir * 2;
                if (!roads.Nearest(new Utm33(next.x, next.y), 3, RoadLayer.Ground, 0, id => id == on, out at) || at.Bridge || at.Tunnel) break;
            }
            // A yard of lanes side by side, each closed by its own boom: the post stands beyond the next lane, and the boom reaches over it.
            return first.PostStands ? first : Plan(row, first.At, row.Out, first.Half, Clear, ReachM);
        }
        public const double BackM = 40; public const float ReachM = 12f;

        /// <summary>No road's carriageway or shoulder there, by the widths as drawn: every road near is asked, not only the one whose middle is nearest.</summary>
        public static bool Free(RoadGraph roads, double2 p)
        {
            var seen = new HashSet<long>(); var u = new Utm33(p.x, p.y);
            while (roads.Nearest(u, 25, RoadLayer.Ground, 0, id => !seen.Contains(id), out var h)) { if (h.Distance < h.Flat + 0.1) return false; seen.Add(h.Id); }
            return true;
        }

        /// <summary>The ground or the roads changed: what stands there is placed again.</summary>
        public void GroundChanged(Bounds25833 b)
        {
            gone.Clear();
            foreach (var kv in booms) { var p = kv.Value.At; if (p.x > b.MinE - 20 && p.x < b.MaxE + 20 && p.y > b.MinN - 20 && p.y < b.MaxN + 20) gone.Add(kv.Key); }
            foreach (int i in gone) { Drop(booms[i]); booms.Remove(i); }
        }

        void Drop(Boom b)
        {
            foreach (var f in b.Faces) atlas?.Release(f); b.Faces.Clear();
            if (b.Go == null) return;
            RallyObjects.Destroy(b.Go); if (b.Mesh != null) RallyObjects.Destroy(b.Mesh); if (b.ArmMesh != null) RallyObjects.Destroy(b.ArmMesh); b.Go = null; b.Arm = null;
        }

        static readonly Color Red = new Color(0.75f, 0.11f, 0.11f, 0f), White = new Color(0.91f, 0.91f, 0.89f, 0f), Grey = new Color(0.48f, 0.49f, 0.50f, 0f), Dark = new Color(0.23f, 0.25f, 0.26f, 0f);

        /// <summary>The boom along +z from its axle: red and white fields of about 0.6 m, red at both ends, its counterweight behind, the plate and two red lamps on both faces.</summary>
        public static void ArmInto(ShopMesh m, float length, SignAtlas.Face plate, SignAtlas.Face lamp, float mid = 0f)
        {
            float3 x = new float3(1, 0, 0), z = new float3(0, 0, 1); int n = (int)math.round(length / 0.6f) | 1; float f = length / n;
            for (int i = 0; i < n; i++) m.Box(new float3(0, -0.07f, (i + 0.5f) * f), new float3(0.08f, 0.14f, f), x, z, (i & 1) == 0 ? Red : White, true);
            m.Box(new float3(0, -0.07f, -0.35f), new float3(0.1f, 0.14f, 0.7f), x, z, Grey, true); m.Box(new float3(0, -0.2f, -0.85f), new float3(0.26f, 0.4f, 0.36f), x, z, Dark, true);
            if (mid <= 0f) mid = length / 2; var size = PlateOf(2 * math.min(mid, length - mid));   // the plate over the road's middle
            m.Box(new float3(0, -size.y / 2, mid), new float3(0.1f, size.y, size.x), x, z, White, true);
            foreach (float s in new[] { -1f, 1f })
            {
                m.Face(plate, new float3(s * 0.054f, 0, mid), x * s, size.x, size.y, false);
                foreach (float at in new[] { length * 0.12f, length * 0.88f }) m.Face(lamp, new float3(s * 0.045f, 0, at), x * s, 0.22f, 0.22f, true);
            }
        }

        void Make(Boom b)
        {
            if (plain == null) return;
            SignAtlas.Face Of(SignDesign d) { var f = atlas?.Acquire(d); if (f != null) b.Faces.Add(f); return f; }
            var pages = new List<int>(); var m = new ShopMesh(); ArmInto(m, b.Length, Of(Plate()), Of(Lamp()), (float)math.distance(b.Post, b.At)); b.ArmMesh = m.Finish("Border boom", pages);
            var u = new Utm33(b.Post.x, b.Post.y); float y = ground(u), over = (roads.Nearest(new Utm33(b.At.x, b.At.y), 5, RoadLayer.Ground, out var hit) ? hit.RoadY + RoadConstants.RoadLift : y) - y;
            float rise = math.clamp(over, -0.6f, 0.6f);   // the boom lies level over the road, whatever the verge does
            double2 across = math.normalizesafe(b.At - b.Post);
            b.Go = new GameObject("Border boom " + b.Row.Way) { layer = RallyLayers.Props }; b.Go.transform.SetParent(root, false);
            b.Go.transform.SetPositionAndRotation(FloatingOrigin.ToWorld(u, y), Quaternion.LookRotation(new Vector3((float)across.x, 0, (float)across.y)));
            float3 x = new float3(1, 0, 0), z = new float3(0, 0, 1);
            var s = new ShopMesh(); if (b.PostStands) s.Box(new float3(-0.2f, -0.5f, 0), new float3(0.28f, 0.5f + rise + BoomY + 0.18f, 0.3f), x, z, Grey);
            if (b.RestStands)
            {
                var r = new Utm33(b.Rest.x, b.Rest.y); float low = ground(r) - y - 0.4f, top = rise + BoomY - 0.08f;
                s.Box(new float3(0, low, b.Length - 0.12f), new float3(0.12f, top - low, 0.12f), x, z, Grey); s.Box(new float3(0, top - 0.05f, b.Length - 0.12f), new float3(0.3f, 0.05f, 0.12f), x, z, Dark, true);
            }
            var pages0 = new List<int>(); b.Mesh = s.Finish("Border post", pages0);
            if (b.Mesh != null) Part("Post", b.Mesh, pages0, b.Go.transform);
            b.Arm = Part("Boom", b.ArmMesh, pages, b.Go.transform); b.Arm.localPosition = new Vector3(0, rise + BoomY, 0); b.Shown = -1;
            // solid: the boom moves with its arm; low enough that no car goes under it
            var solid = b.Arm.gameObject.AddComponent<BoxCollider>(); solid.center = new Vector3(0, -0.35f, b.Length / 2); solid.size = new Vector3(0.3f, 1.1f, b.Length);
            if (!b.PostStands) return;
            var post = b.Go.AddComponent<BoxCollider>(); post.center = new Vector3(-0.2f, 0.6f, 0); post.size = new Vector3(0.3f, 1.6f, 0.3f);
        }

        Transform Part(string name, Mesh mesh, List<int> pages, Transform parent)
        {
            var go = new GameObject(name) { layer = RallyLayers.Props }; go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mats = new Material[pages.Count]; for (int i = 0; i < pages.Count; i++) mats[i] = pages[i] < 0 ? plain : atlas?.MaterialOf(pages[i]) ?? plain;
            go.AddComponent<MeshRenderer>().sharedMaterials = mats; return go.transform;
        }

        public void Dispose()
        {
            foreach (var b in booms.Values) Drop(b); booms.Clear();
            if (root != null) RallyObjects.Destroy(root.gameObject); if (plain != null) RallyObjects.Destroy(plain);
        }
    }
}
