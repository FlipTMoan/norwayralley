using System;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.Traffic;
using Rally.Vehicle;
using Rally.World;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Gameplay
{
    /// <summary>
    /// The parked cars (Traffic/ParkedCars, tasks/plan_20261226_parked_cars.md; owner 2026-12-26): made with the scenery's layers, updated round the camera, drawn with the traffic
    /// (GameController.Traffic.cs), also with TRAFFIC: OFF and in a RACE (then none along the road). Solid like the traffic: a hit pushes and damages by the masses, LEARNER is not hurt. Walkers go round them, LEARNER's guide keeps
    /// off those in the street. Everything comes from the map's ids and the scene's clock: a friends room sees the same. Debug: <c>&amp;parked=0</c> none, <c>&amp;parked=all</c> every spot taken.
    /// </summary>
    public sealed partial class GameController
    {
        ParkedCars parked;
        ParkedMap parkedMap;
        bool parkedFull;
        Action<double2, float> parkedPush;
        Action<double2, float, VehicleType> parkedHit;
        Func<float2, bool> guideAvoid;

        void CreateParkedCars()
        {
            DisposeParkedCars();
            string query = BrowserDom.UrlParams();
#if UNITY_EDITOR
            if (string.IsNullOrEmpty(query)) query = EditorQuery;
#endif
            string test = QueryValue(query, "parked");
            if (test == "0") { RallyLog.Info("parked cars: off (&parked=0)"); return; }
            parkedFull = test == "all";
            parkedMap = new ParkedMap(this);
            var layer = parked = new ParkedCars(parkedMap) { Planned = b => verges?.Invalidate(b) };   // nothing grows through a car
            world.ParkedIn = layer.Circles;
            world.GroundChanged += layer.GroundChanged;   // gone with the world
            world.Trees.TileAdded += key => layer.Invalidate(key.Bounds);
            world.Trees.NearChanged += b => layer.Invalidate(b);
            RallyLog.Info($"parked cars: on{(parkedFull ? ", every spot taken (&parked=all)" : "")}");
        }

        /// <summary>With the scenery, before there is a car too.</summary>
        void UpdateParkedCars(float3 cameraPos)
        {
            if (parked == null || Sky == null || roads == null) return;
            long t0 = FrameProbe.Start();
            var lim = ParkedRules.Limits(world.Scheduler.Budget < 1f, QualityLadder.Current);
            var u = FloatingOrigin.ToUtm(cameraPos);
            parked.Update(new double2(u.E, u.N), ParkedNow(lim.drawM, lim.cap), Time.unscaledTime, car == null || flow.Phase == Phase.Loading || flow.Phase == Phase.Intro);
            FrameProbe.Stop(".parked", t0);
        }

        ParkedScene ParkedNow(float drawM, int cap)
            => new ParkedScene { Local = OsloTime.ToLocal(Sky.Utc), Race = RaceRunning, Snow = snowSeasonTarget, Full = parkedFull, DrawM = drawM, Cap = cap };

        /// <summary>After the car has moved: contacts, and what LEARNER keeps off.</summary>
        void ParkedContacts()
        {
            if (car == null) return;
            bool solid = parked != null && !gpsOn;
            car.Guide.Avoid = people.Count > 0 || solid && parked.Beside > 0 ? guideAvoid ??= GuideAvoids : null;
            if (!solid) return;
            ref var s = ref car.State;
            var me = FloatingOrigin.ToUtm(s.Pos); var fwd = CarSim.Forward(s.Yaw);
            var box = new TrafficObstacle
            {
                Position = new double2(me.E, me.N) + (double2)(fwd * car.Spec.BodyZ), Velocity = s.Vel, Forward = fwd,
                HalfLength = car.Spec.BodySize.z * 0.5f, HalfWidth = car.Spec.BodySize.x * 0.5f, Mass = car.Spec.Mass,
            };
            parked.Contacts(box, s.Pos.y, Time.time, parkedPush ??= ParkedPush, parkedHit ??= ParkedHit);
        }

        /// <summary>As with the traffic (UpdateTraffic): out of it, and no speed left into it.</summary>
        void ParkedPush(double2 normal, float depth)
        {
            var n = (float2)normal;
            car.PushOut(n * depth);
            float into = math.dot(car.State.Vel, n);
            if (into < 0f) car.ApplyCarHit(-n * into, new float3(n.x, 0, n.y), 0f, 0f);
        }

        void ParkedHit(double2 normal, float closing, VehicleType type)
        {
            var n = (float2)normal; float m = car.Spec.Mass;
            car.ApplyCarHit(n * (1.15f * closing * type.Mass / (m + type.Mass)), new float3(n.x, 0, n.y), closing, type.Mass);
            RallyLog.Info(FormattableString.Invariant($"parked cars: hit {type.Id} at {closing * 3.6f:0} km/h"));
        }

        /// <summary>LEARNER's look-ahead (LearnerGuide.Avoid): people on the road, and cars parked along it.</summary>
        bool GuideAvoids(float2 xz)
        {
            if (people.Count > 0 && AvoidPeople(xz)) return true;
            if (parked == null || gpsOn) return false;
            var u = FloatingOrigin.ToUtm(xz);
            return parked.BesideAt(new double2(u.E, u.N), 2.5f, 0.4f);
        }

        /// <summary>
        /// For LEARNER's soft kerb a car parked by the road is ground that is not there, as the closed lane at roadworks: the look-ahead alone (<see cref="GuideAvoids"/>) only pulls, and on a
        /// narrow street the shoulder it stands on is the road's own, so a fast car was held on its way into it (27 Dec 2026: 6 light touches in a minute). The margin is for the nose, which reaches out past a wheel held at an angle.
        /// </summary>
        bool UnderParkedCar(float2 xz)
        {
            if (parked == null || gpsOn || parked.Beside == 0) return false;
            var u = FloatingOrigin.ToUtm(xz);
            return parked.BesideAt(new double2(u.E, u.N), 1.2f, 0.45f);
        }

        void DisposeParkedCars()
        {
            if (parked != null && world != null) { world.ParkedIn = null; world.GroundChanged -= parked.GroundChanged; }
            parked = null;
            parkedMap?.Dispose(); parkedMap = null;
        }

        /// <summary>The parked cars (surveys, tests); null when off.</summary>
        public ParkedCars Parked => parked;

        /// <summary>
        /// -previewParked: how many stand near now, and every one of them against the drawn world: in a house, a lane, a tree or post, water, another car, or with a wheel off the ground
        /// (all 0), then the places.
        /// </summary>
        public string SurveyParked()
        {
            if (parked == null) return "parked survey: off";
            var u = FloatingOrigin.ToUtm(MainCamera != null ? (float3)MainCamera.transform.position : car.State.Pos); var eye = new double2(u.E, u.N);
            parked.BuildAll(eye, ParkedNow(ParkedRules.Limits(false, 0).drawM, ParkedRules.Limits(false, 0).cap));
            var where = new List<string>();
            string s = parked.Survey(InHouse, where) + "\n" + parked.Numbers(eye, 400f);
            foreach (var w in where) s += "\n  " + w;
            var bad = new SortedDictionary<string, int>();
            foreach (var k in parked.All) if (k.Out && k.Bad) { string key = $"{k.Spot.Kind} {k.Fault}"; bad[key] = bad.TryGetValue(key, out int n) ? n + 1 : 1; }
            s += "\n  ground too rough:"; foreach (var b in bad) s += $" {b.Key} {b.Value};";
            var no = parked.Refused; s += "\n  places refused:";
            for (int k = 0; k < no.GetLength(0); k++) { s += $"\n   {(ParkedKind)k}:"; for (int i = 1; i < no.GetLength(1); i++) if (no[k, i] > 0) s += $" {(ParkedPlanner.Why)i} {no[k, i]}"; }
            return s;
        }

        bool InHouse(double2 p)
        {
            var set = world.BuildingsAt(new Utm33(p.x, p.y));
            if (set == null) return false;
            for (int i = 0; i < set.Boxes.Count; i++)
            {
                var d = p - set.Boxes[i].Centre;
                if (math.lengthsq(d) < 100 * 100 && Footprints.Inside((float2)d, set.Rings[i])) return true;
            }
            return false;
        }

        /// <summary>The running game for the planner.</summary>
        sealed class ParkedMap : IParkedWorld, IDisposable
        {
            readonly GameController g;
            NativeList<TreeHit> trees = new NativeList<TreeHit>(256, Allocator.Persistent);
            readonly List<double2> posts = new List<double2>();
            public ParkedMap(GameController g) { this.g = g; }
            public void Dispose() { if (trees.IsCreated) trees.Dispose(); }

            public RoadGraph Roads => g.roads;

            public bool Tile(TileKey key, out Features features, out RoadGraphData ways)
            {
                features = null; ways = null;
                if (!g.overlays.TryGetValue(key, out var d) || !d.RoadsIn || d.Pending != OverlayData.None || d.Features == null || d.Roads == null || !g.roadsCarved.Contains(key)) return false;
                if (!g.world.FeaturesIn(key.Origin + new double2(key.SizeM / 2, key.SizeM / 2))) return false;
                features = d.Features; ways = d.Roads;
                return true;
            }

            public float PlanGround(double2 p)
            {
                var u = new Utm33(p.x, p.y);
                return g.world.Tiles.TryGetValue(TileKey.At(TileKind.Coarse, u), out var t) && t.HasHeights && t.Base.IsCreated ? t.SampleBase(u) : float.NaN;
            }

            // Not TileWorld.WaterAt: a frozen lake counts as dry there, and the ice goes in spring.
            public bool Dry(double2 p) { var u = new Utm33(p.x, p.y); return Water.WaterAt(g.world.WaterAround(u), u, g.world.CarvedHeightAt(u)).Depth <= 0.02f; }

            public void Obstacles(Bounds25833 b, List<double3> output)
            {
                trees.Clear(); posts.Clear();
                var c = new Utm33((b.MinE + b.MaxE) / 2, (b.MinN + b.MaxN) / 2);
                g.world.Trees.Query(FloatingOrigin.ToWorldXZ(c), (float)math.max(b.Width, b.Height) * 0.71f, trees);
                foreach (var t in trees) output.Add(new double3(t.Position, t.Radius));
                g.signs?.PostsIn(b, posts); g.lights?.PostsIn(b, posts);
                foreach (var p in posts) output.Add(new double3(p, 0.1));
                var o = TileKey.At(TileKind.Coarse, c).Origin; var set = g.world.BuildingsAt(c);
                if (set == null) return;
                foreach (var p in set.Poles) output.Add(new double3(o.E + p.Pos.x, o.N + p.Pos.y, 0.3));
                foreach (var p in set.Spruces) output.Add(new double3(o.E + p.Pos.x, o.N + p.Pos.y, 0.25 * p.Height));   // the garden's Christmas spruce, branches and all
            }

            public void Stops(Bounds25833 b, List<double3> output)
            {
                if (g.signs == null) return;
                Add("512", 20); Add("516", 9); Add("370", 25); Add("372", 25);   // bus stop, crossing, no stopping, no parking
                void Add(string number, double metres) { posts.Clear(); g.signs.PostsWithPlate(b, number, posts); foreach (var p in posts) output.Add(new double3(p, metres)); }
            }

            public bool LotDrawn(double2 p) => g.roads.JunctionSurfaceAt(new Utm33(p.x, p.y), out _, out _, out bool area) && area;
            public bool Farmed(double2 p) => g.world.FarmedAt != null && g.world.FarmedAt(new Utm33(p.x, p.y));

            public bool InHouse(double2 p, double2 f, float halfLength, float halfWidth)
            {
                BuildingSet was = null;
                for (int k = 0; k < 4; k++)   // a house belongs to the tile of its middle and may reach out of it
                {
                    var set = g.world.BuildingsAt(new Utm33(p.x + ((k & 1) == 0 ? -50 : 50), p.y + ((k & 2) == 0 ? -50 : 50)));
                    if (set == null || set == was) continue;
                    was = set;
                    for (int i = 0; i < set.Boxes.Count; i++)
                    {
                        var d = p - set.Boxes[i].Centre;
                        if (math.lengthsq(d) < 80 * 80 && Footprints.Depth((float2)d, (float2)f, halfLength, halfWidth, set.Rings[i]) > 0f) return true;
                    }
                }
                return false;
            }

            public bool Closed(double2 p)
            {
                foreach (var w in g.works) if (w.Site.Project(p, out float s, out _) && s > w.Site.LineA - 25f && s < w.Site.LineB + 25f) return true;
                return false;
            }

            public float Ground(double2 p, float level)
            {
                var u = new Utm33(p.x, p.y); float carved = g.world.CarvedHeightAt(u);
                float y = g.world.HeightAtLevel(FloatingOrigin.ToWorldXZ(u), float.IsNaN(level) ? carved : level);
                // On a drawn road or car park its surface; else the terrain as it is drawn, up to 0.3 m under the car's ground beside a road (as PersonGround).
                if (g.roads.JunctionSurfaceAt(u, out _, out _) || g.roads.Nearest(u, 16, World.RoadLayer.Any, out var h) && h.Distance <= h.Flat) return y;
                // The coarse ground lies 0.3 m under a road's own band beside it, until the 1 m ground is in (before a car is near): a street car is judged by the band, or it would come only then, in view.
                if (!float.IsNaN(level) && carved < level && carved > level - 0.35f && !g.world.FineIn(u)) return level;
                return math.min(y, carved);
            }
        }
    }
}
