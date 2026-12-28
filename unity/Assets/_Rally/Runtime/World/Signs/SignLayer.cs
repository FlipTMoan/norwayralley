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
    /// tile keeps its posts as data; only tiles within <see cref="BuildRadius"/> of the car get faces and meshes (built once
    /// its faces are painted), and lose them beyond <see cref="DropRadius"/>: a 0.9 m plate is under two pixels at 600 m.
    /// A tile's posts are drawn in chunks of up to <see cref="ChunkPosts"/> neighbouring posts, a mesh each, built one at a time
    /// in steps while the frame's budget lasts: a town tile (2 200 posts, 800 000 vertices) as one mesh was a 75–115 ms step in
    /// the editor drives of 2026-11-30, built again whole whenever one foot moved. Posts within <see cref="ColliderRadius"/> of the
    /// car get capsule colliders from the <see cref="PropColliderPool"/>, so the car can hit them (layer Props: solid, damage).
    /// The ground under built posts can change (roads graded again or shown and carved, a finer DTM landing): the world says
    /// where (<see cref="GroundChanged"/>), the feet in that box are compared with the ground, up to
    /// <see cref="ReseatChecksPerFrame"/> a frame, and a chunk with a foot more than <see cref="ReseatTolerance"/> m off is built
    /// again on the ground as it is now. (A sweep over every foot, 24 ground queries a frame, cost ~0.6 ms a frame in the editor.)
    /// </summary>
    public sealed class SignLayer : IDisposable
    {
        public const double BuildRadius = 1000, DropRadius = 1500;
        /// <summary>Both radii times this: 1, or less under the phone memory budget (GameController.PhoneBudget.cs).</summary>
        public double RadiusScale = 1;
        /// <summary>
        /// 0: a tile in range draws every chunk. Above 0 (phones, GameController.PhoneBudget.cs): only chunks whose posts' centre is within
        /// this many metres of the car get a mesh, and lose it past 1.5 × (a town tile holds 3 000–7 000 plates, ~40 k vertices per 128).
        /// </summary>
        public double ChunkRadius;
        float nextChunkCheck;

        static Utm33 CentreOf(List<SignPost> posts)
        {
            double e = 0, n = 0; foreach (var p in posts) { e += p.Position.E; n += p.Position.N; }
            return posts.Count > 0 ? new Utm33(e / posts.Count, n / posts.Count) : default;
        }

        static double Dist(Utm33 a, Utm33 b) => math.sqrt((a.E - b.E) * (a.E - b.E) + (a.N - b.N) * (a.N - b.N));

        /// <summary>Phones: near chunks of built tiles that have no mesh are built, far ones lose theirs (one tile a check, every 0.5 s).</summary>
        bool UpdateChunks(Utm33 car)
        {
            if (ChunkRadius <= 0 || building != null || Time.realtimeSinceStartup < nextChunkCheck) return false;
            nextChunkCheck = Time.realtimeSinceStartup + 0.5f;
            foreach (var t in tiles.Values)
            {
                if (!t.Acquired) continue;
                List<Chunk> want = null;
                foreach (var c in t.Chunks)
                {
                    double d = Dist(c.Centre, car);
                    if (c.Built && d > ChunkRadius * 1.5)
                    {
                        if (c.Go != null) RallyObjects.Destroy(c.Go);
                        if (c.Mesh != null) RallyObjects.Destroy(c.Mesh);
                        c.Go = null; c.Mesh = null; c.Built = false; c.Feet.Clear();
                        foreach (var f in c.Faces) Atlas.Release(f);
                        c.Faces.Clear();
                        nextColliderUpdate = 0;
                    }
                    else if (!c.Built && d <= ChunkRadius)
                    {
                        if (c.Faces.Count == 0)
                            foreach (var post in c.Posts)
                            {
                                foreach (var p in post.Plates) Acquire(p.Design, c.Faces);
                                if (post.Valve && Atlas.Acquire(SignCatalog.Digits) is { } strip) c.Faces.Add(strip);
                            }
                        (want ??= new List<Chunk>()).Add(c);
                    }
                }
                if (want != null && want.TrueForAll(c => c.Faces.TrueForAll(f => f.Painted)) && Atlas.Settled) { StartBuild(t, want, false); StepBuild(); return true; }
            }
            return false;
        }

        /// <summary>A design's face, and the strip its lettering is set from (SignDesign.Letters).</summary>
        void Acquire(SignDesign d, List<SignAtlas.Face> into)
        {
            var f = Atlas.Acquire(d); if (f != null) into.Add(f);
            if (d.Letters != null && (f = Atlas.Acquire(SignCatalog.Digits)) != null) into.Add(f);
        }

        List<Chunk> Near(TileSigns t, Utm33 car)
        {
            if (ChunkRadius <= 0) return t.Chunks;
            var near = new List<Chunk>();
            foreach (var c in t.Chunks) if (Dist(c.Centre, car) <= ChunkRadius) near.Add(c);
            return near;
        }
        public const float ColliderRadius = 35f, PaintBudgetMs = 4f;
        public const int ReseatChecksPerFrame = 24;
        /// <summary>Feet looked at per frame for <see cref="Reseat"/>, in the changed box or not (a town tile has ~2 000).</summary>
        public const int ReseatScanPerFrame = 4096;
        public const float ReseatTolerance = 0.05f;
        /// <summary>Posts per mesh (~45 000 vertices): one chunk's mesh is a few ms to assemble in the editor, well under one in the player.</summary>
        public const int ChunkPosts = 128;
        /// <summary>Posts are put in chunks in rows of cells this size (m), so a chunk is a compact patch of the tile (culled as one).</summary>
        public const double ChunkCell = 256;

        sealed class Chunk
        {
            public List<SignPost> Posts;
            public GameObject Go;
            public Mesh Mesh;
            /// <summary>Built at least once (an empty one has no mesh).</summary>
            public bool Built;
            /// <summary>The mean of the posts (for <see cref="ChunkRadius"/>).</summary>
            public Utm33 Centre;
            /// <summary>Faces this chunk holds (only with <see cref="ChunkRadius"/>: a tile then holds none, so the atlas keeps only near plates).</summary>
            public readonly List<SignAtlas.Face> Faces = new List<SignAtlas.Face>();
            public readonly List<(float3 foot, float height, float radius)> Feet = new List<(float3, float, float)>();
        }

        sealed class TileSigns
        {
            public TileKey Key;
            public List<SignPost> Posts;
            public List<Chunk> Chunks;
            public readonly List<SignAtlas.Face> Faces = new List<SignAtlas.Face>();
            public bool Acquired;
            /// <summary>Every chunk built (the first time): the tile is drawn.</summary>
            public bool Built;
            public readonly List<int> Handles = new List<int>();
            public int Plates;
        }

        readonly Transform parent;
        readonly PropColliderPool colliders;
        /// <summary>The ground at a point and a level (<see cref="SignPost.Level"/>; NaN: whatever is there), as SignMesh.BuildSteps asks it.</summary>
        readonly Func<Utm33, float, float> ground;
        readonly Dictionary<TileKey, TileSigns> tiles = new Dictionary<TileKey, TileSigns>();
        readonly Dictionary<string, SignAtlas.Face> faceByKey = new Dictionary<string, SignAtlas.Face>();
        readonly List<int> pagesScratch = new List<int>();
        public readonly SignAtlas Atlas;
        float nextColliderUpdate;
        /// <summary>Tiles with feet to check against the ground, and the box where it changed (<see cref="GroundChanged"/>), oldest first.</summary>
        readonly List<(TileKey key, Bounds25833 box)> seatDirty = new List<(TileKey, Bounds25833)>();
        int seatChunk, seatIndex;
        /// <summary>
        /// The tile whose chunks are being built in steps (SignMesh.BuildSteps, while the frame's budget lasts), the chunks still to
        /// build and the one in hand: a chunk's old mesh stays drawn until its new one is complete. One tile at a time; null when none.
        /// </summary>
        TileSigns building;
        readonly Queue<Chunk> buildQueue = new Queue<Chunk>();
        Chunk buildChunk;
        System.Collections.IEnumerator buildSteps;
        Mesh builtMesh;
        bool buildIsReseat;
        readonly List<(float3 foot, float height, float radius)> buildFeet = new List<(float3, float, float)>();

        /// <summary>Chunks built again because the ground under a post moved (for the log and tests).</summary>
        public int Reseated { get; private set; }

        public SignLayer(Transform parent, PropColliderPool colliders, Func<Utm33, float> ground, Shader shader = null)
            : this(parent, colliders, (p, _) => ground(p), shader) { }

        /// <summary>With the ground at a level (<paramref name="ground"/>(point, level)): a post stands at its road's level (TileWorld.HeightAtLevel).</summary>
        public SignLayer(Transform parent, PropColliderPool colliders, Func<Utm33, float, float> ground, Shader shader = null)
        {
            this.parent = parent; this.colliders = colliders; this.ground = ground;
            Atlas = new SignAtlas(shader != null ? shader : Resources.Load<Shader>("Signs/Sign"));
        }

        public int TileCount => tiles.Count;
        public int BuiltTiles { get { int n = 0; foreach (var t in tiles.Values) if (t.Built) n++; return n; } }
        public int PostCount { get { int n = 0; foreach (var t in tiles.Values) n += t.Posts.Count; return n; } }
        public int DrawnPlates { get { int n = 0; foreach (var t in tiles.Values) if (t.Built) n += t.Plates; return n; } }

        /// <summary>Whether a tile's posts are drawn, and their feet (relative to the tile's origin) into <paramref name="feet"/> (tools, tests).</summary>
        public bool FeetOf(TileKey key, List<(float3 foot, float height, float radius)> feet)
        {
            if (!tiles.TryGetValue(key, out var t)) return false;
            foreach (var c in t.Chunks) feet.AddRange(c.Feet);
            return t.Built;
        }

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

        /// <summary>The feet (E, N) of the posts inside <paramref name="b"/> carrying a plate of sign number <paramref name="number"/> ("512": the OSM bus stops leave their own sign out there).</summary>
        public void PostsWithPlate(Bounds25833 b, string number, List<double2> output)
        {
            foreach (var t in tiles.Values)
            {
                var tb = t.Key.Bounds;
                if (tb.MinE > b.MaxE || tb.MaxE < b.MinE || tb.MinN > b.MaxN || tb.MaxN < b.MinN) continue;
                foreach (var p in t.Posts)
                {
                    if (!b.Contains(p.Position)) continue;
                    foreach (var pl in p.Plates)
                        if (pl.Plate != null && pl.Plate.Number == number) { output.Add(new double2(p.Position.E, p.Position.N)); break; }
                }
            }
        }

        /// <summary>A coarse tile's posts (replacing any earlier set for it).</summary>
        public void SetTile(TileKey key, List<SignPost> posts)
        {
            RemoveTile(key);
            posts ??= new List<SignPost>();
            tiles[key] = new TileSigns { Key = key, Posts = posts, Chunks = ChunksOf(key, posts) };
        }

        /// <summary>The posts in <see cref="ChunkCell"/> cells, row by row (each cell's posts in their order), cut every <see cref="ChunkPosts"/>.</summary>
        static List<Chunk> ChunksOf(TileKey key, List<SignPost> posts)
        {
            var o = key.Origin;
            var order = new List<(long cell, int i)>(posts.Count);
            for (int i = 0; i < posts.Count; i++)
            {
                long ci = (long)Math.Floor((posts[i].Position.E - o.E) / ChunkCell), cj = (long)Math.Floor((posts[i].Position.N - o.N) / ChunkCell);
                order.Add((cj * 4096 + ci, i));
            }
            order.Sort((a, b) => a.cell != b.cell ? a.cell.CompareTo(b.cell) : a.i.CompareTo(b.i));
            var chunks = new List<Chunk>();
            for (int s = 0; s < order.Count; s += ChunkPosts)
            {
                var c = new Chunk { Posts = new List<SignPost>(Math.Min(ChunkPosts, order.Count - s)) };
                for (int k = s; k < order.Count && k < s + ChunkPosts; k++) c.Posts.Add(posts[order[k].i]);
                c.Centre = CentreOf(c.Posts);
                chunks.Add(c);
            }
            return chunks;
        }

        public void RemoveTile(TileKey key)
        {
            if (!tiles.TryGetValue(key, out var t)) return;
            Drop(t);
            tiles.Remove(key);
        }

        void Drop(TileSigns t)
        {
            if (building == t) { StopBuild(); }
            foreach (var h in t.Handles) colliders?.Release(h);
            t.Handles.Clear();
            foreach (var c in t.Chunks)
            {
                if (c.Go != null) RallyObjects.Destroy(c.Go);
                if (c.Mesh != null) RallyObjects.Destroy(c.Mesh);
                c.Go = null; c.Mesh = null; c.Built = false;
                c.Feet.Clear();
                foreach (var f in c.Faces) Atlas.Release(f);
                c.Faces.Clear();
            }
            foreach (var f in t.Faces) Atlas.Release(f);
            t.Faces.Clear();
            t.Acquired = false;
            t.Built = false;
        }

        /// <summary>Once per frame: build near tiles, drop far ones, paint faces within the frame budget, move the colliders.</summary>
        public void Update(Utm33 car, float3 carWorld)
        {
            foreach (var t in tiles.Values)
            {
                double d = t.Key.RectDistance(car);
                if (d > DropRadius * RadiusScale) { if (t.Acquired) Drop(t); continue; }
                if (d > BuildRadius * RadiusScale || t.Acquired) continue;
                if (ChunkRadius > 0) { t.Acquired = true; continue; }   // faces per chunk (UpdateChunks)
                foreach (var post in t.Posts)
                {
                    foreach (var p in post.Plates) Acquire(p.Design, t.Faces);
                    if (post.Valve && Atlas.Acquire(SignCatalog.Digits) is { } strip) t.Faces.Add(strip);
                }
                t.Acquired = true;
            }
            long t0 = FrameProbe.Start();
            Atlas.Pump(PaintBudgetMs);
            FrameProbe.Stop(".signs.paint", t0);
            bool built = false;
            t0 = FrameProbe.Start();
            if (building != null) { StepBuild(); built = true; }   // the meshes in steps go on first
            else
                foreach (var t in tiles.Values)
                    if (ChunkRadius <= 0 && t.Acquired && !t.Built && t.Faces.TrueForAll(f => f.Painted) && Atlas.Settled) { StartBuild(t, Near(t, car), false); StepBuild(); built = true; break; }   // one tile at a time
            if (!built) built = UpdateChunks(car);
            FrameProbe.Stop(".signs.build", t0);
            t0 = FrameProbe.Start();
            if (!built) Reseat();
            FrameProbe.Stop(".signs.reseat", t0);
            t0 = FrameProbe.Start();
            if (Time.realtimeSinceStartup >= nextColliderUpdate) { nextColliderUpdate = Time.realtimeSinceStartup + 0.2f; UpdateColliders(carWorld); }
            FrameProbe.Stop(".signs.colliders", t0);
        }

        /// <summary>
        /// The ground changed inside <paramref name="box"/> (TileWorld.GroundChanged): the posts there of every built tile (and of
        /// the one being built) are checked by <see cref="Reseat"/>. A tile not built yet reads the ground when it is.
        /// </summary>
        public void GroundChanged(Bounds25833 box)
        {
            foreach (var t in tiles.Values)
            {
                if (!t.Built && building != t) continue;
                var tb = t.Key.Bounds;
                if (tb.MinE > box.MaxE || tb.MaxE < box.MinE || tb.MinN > box.MaxN || tb.MaxN < box.MinN) continue;
                if (!seatDirty.Contains((t.Key, box))) seatDirty.Add((t.Key, box));
            }
        }

        /// <summary>Boxes still to check against the ground (tests).</summary>
        public int ReseatPending => seatDirty.Count;

        /// <summary>
        /// Checks up to <see cref="ReseatChecksPerFrame"/> post feet inside the boxes where the ground changed against the ground
        /// now and builds a chunk again when one of its feet is more than <see cref="ReseatTolerance"/> m above or below it.
        /// </summary>
        void Reseat()
        {
            int checks = 0, scanned = 0;
            while (seatDirty.Count > 0 && checks < ReseatChecksPerFrame && scanned < ReseatScanPerFrame)
            {
                var (key, box) = seatDirty[0];
                if (!tiles.TryGetValue(key, out var tile) || !tile.Built || seatChunk >= tile.Chunks.Count) { seatDirty.RemoveAt(0); seatChunk = seatIndex = 0; continue; }
                var chunk = tile.Chunks[seatChunk];
                var o = tile.Key.Origin;
                bool moved = false;
                for (; seatIndex < chunk.Feet.Count && checks < ReseatChecksPerFrame && scanned < ReseatScanPerFrame; seatIndex++)
                {
                    scanned++;
                    var foot = chunk.Feet[seatIndex].foot;
                    var p = new Utm33(o.E + foot.x, o.N + foot.z);
                    if (!box.Contains(p)) continue;
                    checks++;
                    if (math.abs(ground(p, foot.y) - foot.y) > ReseatTolerance) { moved = true; break; }   // at the foot's own level (over a tube or in it)
                }
                if (!moved && seatIndex < chunk.Feet.Count) return;   // this frame's checks are spent
                seatChunk++; seatIndex = 0;   // this chunk is done with (or built again now, reading every foot)
                if (moved)
                {
                    StartBuild(tile, null, true, chunk);   // in steps; the old mesh stays until the new one is in (FinishChunk)
                    StepBuild();
                    return;
                }
            }
        }

        /// <summary>Every tile's faces, meshes and colliders dropped (DETAIL RANGE switched): built again in the new mode.</summary>
        public void DropAll() { foreach (var t in tiles.Values) if (t.Acquired) Drop(t); }

        /// <summary>Builds every tile in range now (tests, the preview tool).</summary>
        public void BuildAll(Utm33 car)
        {
            Update(car, float3.zero);
            Atlas.PaintAll();
            if (building != null) { while (!StepBuild(true)) { } }
            foreach (var t in tiles.Values) if (t.Acquired && !t.Built) { StartBuild(t, t.Chunks, false); while (!StepBuild(true)) { } }
            nextColliderUpdate = 0;   // the next Update places the colliders
        }

        void StartBuild(TileSigns t, List<Chunk> chunks, bool reseat, Chunk one = null)
        {
            faceByKey.Clear();
            foreach (var f in t.Faces) faceByKey[f.Key] = f;
            if (chunks != null) foreach (var c in chunks) foreach (var f in c.Faces) faceByKey[f.Key] = f;
            if (one != null) foreach (var f in one.Faces) faceByKey[f.Key] = f;
            building = t; buildIsReseat = reseat;
            buildQueue.Clear();
            if (chunks != null) foreach (var c in chunks) buildQueue.Enqueue(c);
            if (one != null) buildQueue.Enqueue(one);
            NextChunk();
        }

        void NextChunk()
        {
            buildChunk = buildQueue.Count > 0 ? buildQueue.Dequeue() : null;
            buildFeet.Clear(); builtMesh = null; buildSteps = null;
            if (buildChunk != null)
                buildSteps = SignMesh.BuildSteps(buildChunk.Posts, building.Key.Origin, ground, d => faceByKey.TryGetValue(SignAtlas.KeyOf(d), out var f) && f.Painted ? f : null, pagesScratch, m => builtMesh = m, buildFeet);
        }

        void StopBuild()
        {
            if (builtMesh != null) RallyObjects.Destroy(builtMesh);
            building = null; buildChunk = null; buildSteps = null; builtMesh = null; buildQueue.Clear();
        }

        /// <summary>Steps of the chunks being built while the frame's budget lasts (at least one; all with <paramref name="all"/>); true when the last is in.</summary>
        bool StepBuild(bool all = false)
        {
            while (buildChunk != null)
            {
                bool more = buildSteps.MoveNext();
                if (!more) { FinishChunk(building, buildChunk); NextChunk(); }
                if (!all && !WorkBudget.Left) break;
            }
            if (buildChunk != null) return false;
            FinishBuild(building);
            return true;
        }

        void FinishChunk(TileSigns t, Chunk c)
        {
            var mesh = builtMesh;
            builtMesh = null;
            if (c.Go != null) RallyObjects.Destroy(c.Go);
            if (c.Mesh != null) RallyObjects.Destroy(c.Mesh);
            c.Go = null; c.Mesh = null; c.Built = true;
            c.Feet.Clear(); c.Feet.AddRange(buildFeet);
            if (buildIsReseat) { Reseated++; nextColliderUpdate = 0; }   // the capsules follow the new feet
            if (mesh == null) return;
            var mats = new Material[pagesScratch.Count];
            for (int i = 0; i < mats.Length; i++) mats[i] = Atlas.MaterialOf(pagesScratch[i]);
            c.Mesh = mesh;
            c.Go = new GameObject("Signs " + t.Key);
            c.Go.transform.SetParent(parent, false);
            c.Go.transform.position = FloatingOrigin.ToWorld(t.Key.Origin, 0);
            c.Go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = c.Go.AddComponent<MeshRenderer>();
            r.sharedMaterials = mats;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        }

        void FinishBuild(TileSigns t)
        {
            building = null; buildSteps = null;
            if (t.Built) return;   // a chunk built again
            t.Built = true;
            int plates = 0;
            foreach (var post in t.Posts) plates += post.Plates.Count;
            t.Plates = plates;
            RallyLog.Info($"signs: {t.Key} built {t.Posts.Count} posts in {t.Chunks.Count} meshes, {plates} plates ({Atlas.FaceCount} faces in {Atlas.PageCount} atlas pages, {Atlas.Painted} painted in {Atlas.PaintMs:0} ms so far)");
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
                if (!t.Built) continue;
                var origin = (float3)FloatingOrigin.ToWorld(t.Key.Origin, 0);
                foreach (var c in t.Chunks)
                    foreach (var (foot, height, radius) in c.Feet)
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
