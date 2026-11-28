using System;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.World
{
    /// <summary>
    /// The real road signs of the loaded coarse tiles (NVDB Skiltplate, placed by <see cref="SignPlacement"/>). Every
    /// tile keeps its posts as data; only tiles within <see cref="BuildRadius"/> of the car get faces and a mesh (one
    /// mesh per tile, built once its faces are painted), and lose them beyond <see cref="DropRadius"/>: a 0.9 m plate is
    /// under two pixels at 600 m. Posts within <see cref="ColliderRadius"/> of the car get capsule colliders from the
    /// <see cref="PropColliderPool"/>, so the car can hit them (layer Props: solid, damage). The ground under a built tile's
    /// posts can change after its mesh is built (roads graded again or shown and carved, a finer DTM landing): every frame
    /// <see cref="ReseatChecksPerFrame"/> post feet are compared with the ground in turn, and a tile with a foot more than
    /// <see cref="ReseatTolerance"/> m off is built again on the ground as it is now.
    /// </summary>
    public sealed class SignLayer : IDisposable
    {
        public const double BuildRadius = 1000, DropRadius = 1500;
        public const float ColliderRadius = 35f, PaintBudgetMs = 4f;
        public const int ReseatChecksPerFrame = 24;
        public const float ReseatTolerance = 0.05f;

        sealed class TileSigns
        {
            public TileKey Key;
            public List<SignPost> Posts;
            public readonly List<SignAtlas.Face> Faces = new List<SignAtlas.Face>();
            public GameObject Go;
            public Mesh Mesh;
            public bool Acquired;
            public readonly List<(float3 foot, float height, float radius)> Feet = new List<(float3, float, float)>();
            public readonly List<int> Handles = new List<int>();
            public int Plates;
        }

        readonly Transform parent;
        readonly PropColliderPool colliders;
        readonly Func<Utm33, float> ground;
        readonly Dictionary<TileKey, TileSigns> tiles = new Dictionary<TileKey, TileSigns>();
        readonly Dictionary<string, SignAtlas.Face> faceByKey = new Dictionary<string, SignAtlas.Face>();
        readonly List<int> pagesScratch = new List<int>();
        public readonly SignAtlas Atlas;
        float nextColliderUpdate;
        readonly Queue<TileKey> seatQueue = new Queue<TileKey>();
        int seatIndex;
        /// <summary>
        /// The tile whose mesh is being built in steps (SignMesh.BuildSteps, while the frame's budget lasts): its old mesh stays drawn
        /// until the new one is complete. One at a time; null when none.
        /// </summary>
        TileSigns building;
        System.Collections.IEnumerator buildSteps;
        Mesh builtMesh;
        bool buildIsReseat;
        readonly List<(float3 foot, float height, float radius)> buildFeet = new List<(float3, float, float)>();

        /// <summary>Tiles built again because the ground under a post moved (for the log and tests).</summary>
        public int Reseated { get; private set; }

        public SignLayer(Transform parent, PropColliderPool colliders, Func<Utm33, float> ground, Shader shader = null)
        {
            this.parent = parent; this.colliders = colliders; this.ground = ground;
            Atlas = new SignAtlas(shader != null ? shader : Resources.Load<Shader>("Signs/Sign"));
        }

        public int TileCount => tiles.Count;
        public int BuiltTiles { get { int n = 0; foreach (var t in tiles.Values) if (t.Go != null) n++; return n; } }
        public int PostCount { get { int n = 0; foreach (var t in tiles.Values) n += t.Posts.Count; return n; } }
        public int DrawnPlates { get { int n = 0; foreach (var t in tiles.Values) if (t.Go != null) n += t.Plates; return n; } }

        /// <summary>The feet (E, N) of the posts inside <paramref name="b"/> (the verge plants keep clear of them).</summary>
        public void PostsIn(Bounds25833 b, List<double2> output)
        {
            foreach (var t in tiles.Values)
            {
                var tb = t.Key.Bounds;
                if (tb.MinE > b.MaxE || tb.MaxE < b.MinE || tb.MinN > b.MaxN || tb.MaxN < b.MinN) continue;
                foreach (var p in t.Posts) if (b.Contains(p.Position)) output.Add(new double2(p.Position.E, p.Position.N));
            }
        }

        /// <summary>A coarse tile's posts (replacing any earlier set for it).</summary>
        public void SetTile(TileKey key, List<SignPost> posts)
        {
            RemoveTile(key);
            tiles[key] = new TileSigns { Key = key, Posts = posts ?? new List<SignPost>() };
        }

        public void RemoveTile(TileKey key)
        {
            if (!tiles.TryGetValue(key, out var t)) return;
            Drop(t);
            tiles.Remove(key);
        }

        void Drop(TileSigns t)
        {
            if (building == t) { building = null; buildSteps = null; if (builtMesh != null) RallyObjects.Destroy(builtMesh); builtMesh = null; }
            foreach (var h in t.Handles) colliders?.Release(h);
            t.Handles.Clear();
            if (t.Go != null) RallyObjects.Destroy(t.Go);
            if (t.Mesh != null) RallyObjects.Destroy(t.Mesh);
            t.Go = null; t.Mesh = null;
            foreach (var f in t.Faces) Atlas.Release(f);
            t.Faces.Clear();
            t.Acquired = false;
            t.Feet.Clear();
        }

        /// <summary>Once per frame: build near tiles, drop far ones, paint faces within the frame budget, move the colliders.</summary>
        public void Update(Utm33 car, float3 carWorld)
        {
            foreach (var t in tiles.Values)
            {
                double d = t.Key.RectDistance(car);
                if (d > DropRadius) { if (t.Acquired) Drop(t); continue; }
                if (d > BuildRadius || t.Acquired) continue;
                foreach (var post in t.Posts)
                    foreach (var p in post.Plates)
                    {
                        var f = Atlas.Acquire(p.Design);
                        if (f != null) t.Faces.Add(f);
                    }
                t.Acquired = true;
            }
            long t0 = FrameProbe.Start();
            Atlas.Pump(PaintBudgetMs);
            FrameProbe.Stop(".signs.paint", t0);
            bool built = false;
            t0 = FrameProbe.Start();
            if (building != null) { StepBuild(); built = true; }   // the mesh in steps goes on first
            else
                foreach (var t in tiles.Values)
                    if (t.Acquired && t.Go == null && t.Faces.TrueForAll(f => f.Painted) && Atlas.Pending == 0) { StartBuild(t, false); StepBuild(); built = true; break; }   // one mesh at a time
            FrameProbe.Stop(".signs.build", t0);
            t0 = FrameProbe.Start();
            if (!built) Reseat();
            FrameProbe.Stop(".signs.reseat", t0);
            t0 = FrameProbe.Start();
            if (Time.realtimeSinceStartup >= nextColliderUpdate) { nextColliderUpdate = Time.realtimeSinceStartup + 0.2f; UpdateColliders(carWorld); }
            FrameProbe.Stop(".signs.colliders", t0);
        }

        /// <summary>
        /// Checks the next <see cref="ReseatChecksPerFrame"/> post feet (the built tiles in turn) against the ground now and
        /// builds a tile again when one of its feet is more than <see cref="ReseatTolerance"/> m above or below it.
        /// </summary>
        void Reseat()
        {
            if (seatQueue.Count == 0)
            {
                foreach (var t in tiles.Values) if (t.Go != null && t.Feet.Count > 0) seatQueue.Enqueue(t.Key);
                seatIndex = 0;
                if (seatQueue.Count == 0) return;
            }
            var key = seatQueue.Peek();
            if (!tiles.TryGetValue(key, out var tile) || tile.Go == null) { seatQueue.Dequeue(); seatIndex = 0; return; }
            var o = tile.Key.Origin;
            int end = math.min(tile.Feet.Count, seatIndex + ReseatChecksPerFrame);
            for (; seatIndex < end; seatIndex++)
            {
                var foot = tile.Feet[seatIndex].foot;
                if (math.abs(ground(new Utm33(o.E + foot.x, o.N + foot.z)) - foot.y) <= ReseatTolerance) continue;
                StartBuild(tile, true);   // in steps; the old mesh stays until the new one is in (FinishBuild)
                StepBuild();
                seatIndex = tile.Feet.Count;
                break;
            }
            if (seatIndex >= tile.Feet.Count) { seatQueue.Dequeue(); seatIndex = 0; }
        }

        /// <summary>Builds every tile in range now (tests, the preview tool).</summary>
        public void BuildAll(Utm33 car)
        {
            Update(car, float3.zero);
            Atlas.PaintAll();
            if (building != null) { while (!StepBuild(true)) { } }
            foreach (var t in tiles.Values) if (t.Acquired && t.Go == null) { StartBuild(t, false); while (!StepBuild(true)) { } }
            nextColliderUpdate = 0;   // the next Update places the colliders
        }

        void StartBuild(TileSigns t, bool reseat)
        {
            faceByKey.Clear();
            foreach (var f in t.Faces) faceByKey[f.Key] = f;
            buildFeet.Clear();
            building = t; buildIsReseat = reseat; builtMesh = null;
            buildSteps = SignMesh.BuildSteps(t.Posts, t.Key.Origin, ground, d => faceByKey.TryGetValue(SignAtlas.KeyOf(d), out var f) && f.Painted ? f : null, pagesScratch, m => builtMesh = m, buildFeet);
        }

        /// <summary>Steps of the mesh being built while the frame's budget lasts (at least one; all with <paramref name="all"/>); true when it is in.</summary>
        bool StepBuild(bool all = false)
        {
            while (buildSteps.MoveNext())
                if (!all && !WorkBudget.Left) return false;
            FinishBuild(building);
            return true;
        }

        void FinishBuild(TileSigns t)
        {
            var mesh = builtMesh;
            building = null; buildSteps = null; builtMesh = null;
            if (t.Go != null) RallyObjects.Destroy(t.Go);
            if (t.Mesh != null) RallyObjects.Destroy(t.Mesh);
            t.Go = null; t.Mesh = null;
            t.Feet.Clear(); t.Feet.AddRange(buildFeet);
            if (buildIsReseat) { Reseated++; nextColliderUpdate = 0; }   // the capsules follow the new feet
            int plates = 0;
            foreach (var post in t.Posts) plates += post.Plates.Count;
            t.Plates = plates;
            if (mesh == null) { t.Go = new GameObject("Signs " + t.Key + " (empty)"); t.Go.transform.SetParent(parent, false); return; }
            var mats = new Material[pagesScratch.Count];
            for (int i = 0; i < mats.Length; i++) mats[i] = Atlas.MaterialOf(pagesScratch[i]);
            t.Mesh = mesh;
            t.Go = new GameObject("Signs " + t.Key);
            t.Go.transform.SetParent(parent, false);
            t.Go.transform.position = FloatingOrigin.ToWorld(t.Key.Origin, 0);
            t.Go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = t.Go.AddComponent<MeshRenderer>();
            r.sharedMaterials = mats;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            RallyLog.Info($"signs: {t.Key} built {t.Posts.Count} posts, {plates} plates ({Atlas.FaceCount} faces in {Atlas.PageCount} atlas pages, {Atlas.Painted} painted in {Atlas.PaintMs:0} ms so far)");
        }

        readonly List<(float d2, TileSigns tile, float3 w, float height, float radius)> nearPosts = new List<(float, TileSigns, float3, float, float)>();
        bool warnedFull;

        /// <summary>
        /// Posts within <see cref="ColliderRadius"/> get the pooled capsules, nearest first: when the pool runs out (a town
        /// full of signs) the far posts go without one, never the post in front of the car, and the log says so once.
        /// </summary>
        void UpdateColliders(float3 carWorld)
        {
            if (colliders == null) return;
            nearPosts.Clear();
            foreach (var t in tiles.Values)
            {
                foreach (var h in t.Handles) colliders.Release(h);
                t.Handles.Clear();
                if (t.Go == null || t.Feet.Count == 0) continue;
                var origin = (float3)FloatingOrigin.ToWorld(t.Key.Origin, 0);
                foreach (var (foot, height, radius) in t.Feet)
                {
                    var w = origin + foot;
                    float d2 = math.distancesq(w.xz, carWorld.xz);
                    if (d2 <= ColliderRadius * ColliderRadius) nearPosts.Add((d2, t, w, height, radius));
                }
            }
            nearPosts.Sort((a, b) => a.d2.CompareTo(b.d2));
            for (int i = 0; i < nearPosts.Count; i++)
            {
                var (d2, t, w, height, radius) = nearPosts[i];
                int h = colliders.Acquire(PropShape.Capsule, w, quaternion.identity, new float3(math.max(radius, 0.06f), height, 0));
                if (h == 0)
                {
                    if (!warnedFull) { warnedFull = true; RallyLog.Warn($"signs: collider pool full, {nearPosts.Count - i} posts beyond {math.sqrt(d2):0} m have no collision (nearest first)"); }
                    break;
                }
                t.Handles.Add(h);
            }
        }

        public void Dispose()
        {
            foreach (var t in tiles.Values) Drop(t);
            tiles.Clear();
            Atlas.Dispose();
        }
    }
}
