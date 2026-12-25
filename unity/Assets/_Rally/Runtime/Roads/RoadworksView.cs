using System;
using System.Collections.Generic;
using Rally.Core;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.Roads
{
    /// <summary>A car that may run into the boards and cones: its box on the ground plane (EPSG:25833) and its speed vector.</summary>
    public struct WorksCar { public double2 Position, Forward, Velocity; public float HalfLength, HalfWidth; }

    /// <summary>
    /// One roadworks site as drawn and solid (<see cref="RoadworksMesh"/>): one mesh for all that stands still, one for barriers' boards, marker
    /// boards and cones in the sign atlas' material, three small moving ones for the excavator's house and arm, box colliders on the Props layer
    /// for machines, trailers and barriers. A board or cone that is hit leaves its place in the mesh and flies as an object of its own. Its lights
    /// and signs are drawn by the signal and sign layers.
    /// </summary>
    public sealed class RoadworksView : IDisposable
    {
        public readonly RoadworksSite Site;
        /// <summary>The snowbank's height it was built with (m).</summary>
        public readonly float Snow;
        readonly Func<double2, float, float> ground;
        readonly SignAtlas atlas;
        readonly Material body;
        readonly GameObject root, loose;
        readonly List<UnityEngine.Object> own = new List<UnityEngine.Object>();
        readonly Mesh looseMesh;
        readonly List<WorksLoose> things;
        readonly bool[] gone;
        readonly int[] firstVertex;
        readonly List<Vector3> looseVerts;
        readonly SignAtlas.Face sheet;
        readonly Transform house, boom, stick;
        readonly GameObject beacons;
        readonly Renderer[] renderers;
        Material looseMaterial;
        Mesh boardMesh, coneMesh;
        float time;
        /// <summary>A shovel along +z, its grip at the origin (the crew's; destroyed with the site).</summary>
        public Mesh Shovel { get { if (shovel == null) own.Add(shovel = RoadworksMesh.Shovel()); return shovel; } }
        Mesh shovel;
        /// <summary>Set when the ground under it changed: the owner builds it again.</summary>
        public bool Stale;
        /// <summary>The snowbanks grew or melted: built again whatever the ground.</summary>
        public bool Season;
        /// <summary>Boards and cones knocked over so far, and the speed (m/s) of the last knock (0: none since it was read).</summary>
        public int Knocked { get; private set; }
        public float LastKnock;

        struct Flying { public Transform T; public float3 V, Spin; public bool Lies; public float Radius; }
        readonly List<Flying> flying = new List<Flying>();

        public RoadworksView(RoadworksSite site, Transform parent, Material body, SignAtlas atlas, Func<double2, float, float> ground, bool detailed, bool[] wereGone = null, float snow = 0f)
        {
            Site = site; this.ground = ground; this.atlas = atlas; this.body = body;
            root = new GameObject("Roadworks " + site.Id);
            root.transform.SetParent(parent, false);
            root.transform.position = FloatingOrigin.ToWorld(new Rally.Core.Utm33(site.Mid.x, site.Mid.y), 0);
            var b = new RoadworksMesh.Builder();
            Snow = snow;
            RoadworksMesh.Static(b, site, ground, snow);
            Part("Works", root.transform, b.ToMesh("Works"), body, true);
            // the excavator: house on its ring, boom, stick
            var solids = site.Solids();
            foreach (var s in solids)
            {
                Collide(s);
                if (s.Kind != WorksSolid.Excavator) continue;
                var f = RoadworksMesh.Place(site, s.S, s.Lat, ground);
                house = Part("House", root.transform, RoadworksMesh.House(s.HalfWidth * 2), body, true).transform;
                house.localPosition = f.O + new float3(0, 0.85f, 0);
                house.localRotation = Quaternion.LookRotation(f.F, Vector3.up);
                boom = Part("Boom", house, RoadworksMesh.Boom(), body, true).transform;
                boom.localPosition = new Vector3(0.28f, 0.45f, 0.75f);
                stick = Part("Stick", boom, RoadworksMesh.Stick(), body, true).transform;
                stick.localPosition = new Vector3(0, 0.05f, RoadworksMesh.BoomLength);
                houseYaw = house.localRotation;
            }
            beacons = Part("Beacons", root.transform, Beacons(site, ground), body, false);
            beacons.SetActive(false);
            Pose(false);
            // boards and cones
            sheet = atlas.Acquire(SignCatalog.WorksSheet());
            things = site.Loose();
            gone = wereGone != null && wereGone.Length == things.Count ? wereGone : new bool[things.Count]; firstVertex = new int[things.Count + 1];
            var l = new RoadworksMesh.Builder();
            if (sheet != null)
                foreach (var s in solids)
                {
                    bool entry = s.Kind == WorksSolid.BarrierIn;
                    if (s.Kind != WorksSolid.Panel && !entry && s.Kind != WorksSolid.BarrierOut) continue;
                    var f = RoadworksMesh.Place(site, s.S, s.Lat, ground, s.Kind == WorksSolid.BarrierOut ? -1 : 1);
                    foreach (float y in s.Kind == WorksSolid.Panel ? RoadworksMesh.PanelBoards : RoadworksMesh.BarrierBoards)
                        RoadworksMesh.BarrierBoard(l, f.At(0, y, s.Kind == WorksSolid.Panel ? RoadworksMesh.PanelFace : -0.05f), s.HalfWidth * 2, sheet);
                }
            int sides = detailed ? 10 : 6;
            for (int i = 0; i < things.Count; i++) { firstVertex[i] = l.V.Count; if (!gone[i]) Add(l, things[i], RoadworksMesh.Place(site, things[i].S, things[i].Lat, ground), sides); }
            firstVertex[things.Count] = l.V.Count;
            looseMesh = l.ToMesh("Works boards and cones", true, true);
            looseVerts = l.V;
            loose = Part("Boards and cones", root.transform, looseMesh, null, true);
            coneSides = sides;
            foreach (float at in CheckAt) heights.Add(ground(site.At(at * site.Length, site.FreeEdge + 1.2f), site.RoadY(at * site.Length)));
            renderers = root.GetComponentsInChildren<Renderer>(true);
        }

        readonly int coneSides;
        static readonly float[] CheckAt = { -0.2f, 0.05f, 0.3f, 0.5f, 0.75f, 0.98f, 1.2f };
        readonly List<float> heights = new List<float>();
        /// <summary>The boards and cones knocked over (kept when the site is built again).</summary>
        public bool[] Gone => gone;

        /// <summary>After <see cref="Stale"/>: does the ground now stand more than 2 cm off what it was built on?</summary>
        public bool Moved()
        {
            Stale = false;
            if (Season) return true;
            for (int i = 0; i < CheckAt.Length; i++) if (math.abs(ground(Site.At(CheckAt[i] * Site.Length, Site.FreeEdge + 1.2f), Site.RoadY(CheckAt[i] * Site.Length)) - heights[i]) > 0.02f) return true;
            return false;
        }
        Quaternion houseYaw;

        void Add(RoadworksMesh.Builder l, in WorksLoose t, RoadworksMesh.Frame f, int sides)
        {
            if (sheet == null) return;
            if (t.Board) RoadworksMesh.Board(l, f, sheet); else RoadworksMesh.Cone(l, f, sheet, sides);
        }

        /// <summary>Yellow lamps on the lorry's and the excavator's roof (lit and blinking while the crew works).</summary>
        static Mesh Beacons(RoadworksSite site, Func<double2, float, float> ground)
        {
            var b = new RoadworksMesh.Builder();
            foreach (var s in site.Solids())
            {
                if (s.Kind != WorksSolid.Truck && s.Kind != WorksSolid.Excavator) continue;
                var f = RoadworksMesh.Place(site, s.S, s.Lat, ground);
                var at = s.Kind == WorksSolid.Truck ? f.P(0, 2.78f, 2.85f) : f.P(-s.HalfWidth * 0.48f, 2.53f, -0.1f);
                b.Tube(at, at + new float3(0, 0.16f, 0), 0.08f, 8, RoadworksMesh.Amber);
            }
            return b.ToMesh("Works beacons");
        }

        GameObject Part(string name, Transform parent, Mesh mesh, Material m, bool shadow)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = shadow ? ShadowCastingMode.On : ShadowCastingMode.Off;
            own.Add(mesh);
            return go;
        }

        void Collide(in WorksBox s)
        {
            var f = RoadworksMesh.Place(Site, s.S, s.Lat, ground);
            if (s.Kind == WorksSolid.LightA || s.Kind == WorksSolid.LightB) f = f.At(0, Snow, 0);
            var go = new GameObject("Solid " + s.Kind) { layer = RallyLayers.Props };
            go.transform.SetParent(root.transform, false);
            go.transform.localPosition = f.O;
            go.transform.localRotation = Quaternion.LookRotation(f.F, Vector3.up);
            var box = go.AddComponent<BoxCollider>();
            float k = s.Kind == WorksSolid.Heap ? 0.7f : 1f;   // the heap's foot is flat: solid where it is a wheel high
            box.size = new Vector3(s.HalfWidth * 2 * k, s.Height, s.HalfLength * 2 * k);
            box.center = new Vector3(0, s.Height * 0.5f, 0);
        }

        /// <summary>Drawn within these distances (m): the site, and its boards, cones and moving parts.</summary>
        public static (float all, float small) Ranges(bool nearBudget, bool full) => nearBudget ? (450f, 180f) : full ? (900f, 320f) : (700f, 220f);

        /// <summary>Once a frame while near: what is drawn at this distance, the crew's machines, and the boards and cones the cars run into.</summary>
        public void Update(float dt, float distance, float all, float small, bool shadows, bool working, List<WorksCar> cars)
        {
            time += dt;
            bool on = distance < all;
            if (root.activeSelf != on) root.SetActive(on);
            if (!on) return;
            bool near = distance < small;
            if (looseMaterial == null && sheet != null && sheet.Painted) { looseMaterial = atlas.MaterialOf(sheet.Page); loose.GetComponent<MeshRenderer>().sharedMaterial = looseMaterial; }
            if (loose.activeSelf != (near && looseMaterial != null)) loose.SetActive(near && looseMaterial != null);
            if (house != null && boom.gameObject.activeSelf != near) boom.gameObject.SetActive(near);
            var cast = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            if (shadowNow != cast) { shadowNow = cast; foreach (var r in renderers) if (r != null && r.gameObject != beacons) r.shadowCastingMode = cast; }
            bool lamp = working && time % 1f < 0.35f;
            if (beacons.activeSelf != lamp) beacons.SetActive(lamp);
            if (!near) return;
            if (working || !posed) Pose(working);
            if (cars != null && looseMaterial != null) foreach (var c in cars) RunInto(c);
            for (int i = 0; i < flying.Count; i++) if (!flying[i].Lies) flying[i] = Fly(flying[i], dt);
        }
        ShadowCastingMode shadowNow = ShadowCastingMode.On;
        bool posed;

        /// <summary>The excavator digs: down, curl, up, a turn towards the verge (never over the free lane) and back, about 14 s; without the crew the bucket rests.</summary>
        void Pose(bool working)
        {
            posed = !working;
            if (house == null) return;
            float t = working ? time / 14f % 1f : 0.32f;
            float dig = math.smoothstep(0.1f, 0.3f, t) - math.smoothstep(0.42f, 0.58f, t), curl = math.smoothstep(0.28f, 0.44f, t) - math.smoothstep(0.72f, 0.8f, t);
            float turn = math.smoothstep(0.52f, 0.68f, t) - math.smoothstep(0.82f, 0.98f, t);
            house.localRotation = houseYaw * Quaternion.Euler(0, 38f * turn, 0);
            boom.localRotation = Quaternion.Euler(-38f + 30f * dig, 0, 0);
            stick.localRotation = Quaternion.Euler(18f - 8f * dig + 38f * curl, 0, 0);
        }

        /// <summary>The boards and cones <paramref name="c"/>'s box touches fly off, by its speed.</summary>
        void RunInto(in WorksCar c)
        {
            if (math.distancesq(c.Position, Site.Mid) > (double)(Site.Length * 0.5f + 40f) * (Site.Length * 0.5f + 40f)) return;
            if (!Site.Project(c.Position, out float cs, out _)) return;
            var side = new double2(c.Forward.y, -c.Forward.x);
            for (int i = 0; i < things.Count; i++)
            {
                if (gone[i] || math.abs(things[i].S - cs) > c.HalfLength + 2f) continue;
                var p = Site.At(things[i].S, things[i].Lat);
                var d = p - c.Position;
                if (math.abs(math.dot(d, c.Forward)) > c.HalfLength + 0.12f || math.abs(math.dot(d, side)) > c.HalfWidth + 0.12f) continue;
                Knock(i, c.Velocity, math.dot(d, side) >= 0 ? side : -side);
            }
        }

        void Knock(int i, double2 velocity, double2 side)
        {
            gone[i] = true; Knocked++;
            float speed = (float)math.length(velocity);
            LastKnock = math.max(LastKnock, math.max(0.5f, speed));
            // out of the row's mesh: its corners fall into one point
            var v0 = looseVerts[firstVertex[i]];
            for (int k = firstVertex[i]; k < firstVertex[i + 1]; k++) looseVerts[k] = v0;
            looseMesh.SetVertices(looseVerts);
            var t = things[i];
            ref var mesh = ref boardMesh; if (!t.Board) mesh = ref coneMesh;
            if (mesh == null)
            {
                var b = new RoadworksMesh.Builder();
                Add(b, t, RoadworksMesh.Frame.Local.At(0, -(t.Board ? 0.55f : 0.35f), 0), coneSides);
                mesh = b.ToMesh(t.Board ? "Loose board" : "Loose cone", false, true); own.Add(mesh);
            }
            var go = new GameObject(t.Board ? "Board" : "Cone");
            go.transform.SetParent(root.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = looseMaterial; r.shadowCastingMode = shadowNow;
            var f = RoadworksMesh.Place(Site, t.S, t.Lat, ground);
            go.transform.localPosition = f.O + f.U * (t.Board ? 0.55f : 0.35f);
            go.transform.localRotation = Quaternion.LookRotation(f.F, Vector3.up);
            var rnd = new RallyRandom(Site.Seed + (ulong)i * 977);
            var push = velocity * rnd.Range(0.65f, 0.95f) + side * rnd.Range(0.5f, 1f + 0.12f * speed);
            var axis = math.normalizesafe(new float3((float)velocity.y, 0, -(float)velocity.x), new float3(1, 0, 0));
            flying.Add(new Flying { T = go.transform, V = new float3((float)push.x, math.min(6f, 0.6f + 0.18f * speed), (float)push.y), Spin = axis * math.min(14f, 1.5f + speed * 0.7f) + new float3(0, rnd.Range(-4f, 4f), 0), Radius = t.Board ? 0.1f : 0.14f });
        }

        Flying Fly(Flying f, float dt)
        {
            f.V.y -= 9.81f * dt;
            float3 p = (float3)f.T.localPosition + f.V * dt;
            float y = ground(Site.Mid + new double2(p.x, p.z), p.y) + f.Radius;
            float turn = math.length(f.Spin);
            if (turn > 1e-3f) f.T.localRotation = Quaternion.AngleAxis(math.degrees(turn * dt), f.Spin / turn) * f.T.localRotation;
            if (p.y <= y)
            {
                p.y = y;
                f.V.y = f.V.y < -1f ? -0.3f * f.V.y : 0f;
                float slow = math.exp(-3.5f * dt); f.V.x *= slow; f.V.z *= slow; f.Spin *= slow;
                // it comes to lie on its side
                var up = f.T.localRotation * Vector3.up; var flat = new Vector3(up.x, 0, up.z);
                if (flat.sqrMagnitude < 1e-4f) flat = Vector3.right;
                f.T.localRotation = Quaternion.Slerp(f.T.localRotation, Quaternion.FromToRotation(up, flat.normalized) * f.T.localRotation, 1f - math.exp(-6f * dt));
                if (math.lengthsq(f.V) < 0.02f && math.abs(up.y) < 0.05f) f.Lies = true;
            }
            f.T.localPosition = p;
            return f;
        }

        public void Dispose()
        {
            atlas.Release(sheet);
            RallyObjects.Destroy(root);
            foreach (var o in own) RallyObjects.Destroy(o);
        }
    }
}
