using System;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>One plate on a post: what it shows, which way its face points and whether its back is a face too.</summary>
    public struct PostPlate
    {
        public SignPlate Plate;
        public SignDesign Design;
        /// <summary>Unit direction (E, N) the face points to: towards the traffic that reads it.</summary>
        public double2 Face;
        public bool TwoSided;
        /// <summary>Drawn this much smaller than its design where a tunnel has no room beside the lane (0: as it is).</summary>
        public float Scale;
    }

    /// <summary>A sign post at the road shoulder with its plates, top to bottom per face direction.</summary>
    public sealed class SignPost
    {
        public long Id;
        public Utm33 Position;
        public readonly List<PostPlate> Plates = new List<PostPlate>();
        /// <summary>Unit road tangent at the post (the plates of a wide sign span across it on two posts).</summary>
        public double2 RoadTangent;
        /// <summary>The graded height of the road the post stands by (no lift; NaN: unknown): the post stands at that road's level, on the
        /// ground over a tube or under a bridge deck when its road is the one on the ground (SignLayer, TileWorld.HeightAtLevel).</summary>
        public float Level = float.NaN;
        /// <summary>
        /// In a tunnel: the unit direction (E, N) into the wall whose face <see cref="Position"/> is on; the plates hang on that wall (SignMesh.OnWall), there is no post. Zero: a post in the open.
        /// Until 2026-12-27 a tunnel's post stood 0.4 m behind the wall's face like any post behind a shoulder, and all but the largest plates were in the rock.
        /// </summary>
        public double2 Wall;
        public bool OnWall => math.lengthsq(Wall) > 0.5;
        /// <summary>On the wall under its plates: a red cabinet with the phone and the extinguishers, a green door to the exit (SignMesh.Fitting).</summary>
        public bool Cabinet, Door;
        /// <summary>The station is a kiosk (a <see cref="Cabinet"/> too): a door with a window. <see cref="Valve"/>: a hydrant's cabinet, with no plate over it.</summary>
        public bool Kiosk, Valve;
    }

    /// <summary>
    /// Where the NVDB plates stand and which way they face. NVDB gives each plate's point (shared by the plates of one
    /// post), its side of the road and the face direction relative to the road's metering direction, which the OSM road
    /// does not have. The metering direction is recovered from the two sides: the plate stands on NVDB side S of the
    /// metering direction and on side S' of the OSM tangent, so metering = tangent when S = S', else −tangent. A plate
    /// "Trafikk i metreringsretning" then faces against it (towards the traffic coming along it), "mot" the other way;
    /// without the sides the Norwegian right-hand rule decides (a plate on the right of a direction of travel faces the
    /// traffic driving that way). Posts are put on the carved shoulder, beyond the flat band of the nearest road, at the
    /// real distance when that is further out (at most <see cref="MaxSetback"/> m more), keeping the real position along it.
    /// </summary>
    public static class SignPlacement
    {
        /// <summary>A plate further than this from every road is dropped (it stands on a road OSM does not have).</summary>
        public const double SearchRadius = 25;
        /// <summary>Post axis beyond the flat band (carriageway + shoulder) of the road: inside the carve's flat apron.</summary>
        public const double PostSetback = 0.9;
        public const double MaxSetback = 2.5;
        /// <summary>Plates closer than this share a post (NVDB gives the plates of one post the same point; owner 2026-12-14: two posts
        /// under 1 m apart are one post — NVDB often has one physical post as two points 0.6–1 m apart).</summary>
        public const double SamePost = 1.0;
        /// <summary>
        /// A post that the setback puts this far inside another road's flat band (carriageway + shoulder) is not built (2026-12-12,
        /// Steinbergtunnelen, Trondheim: a keep-right sign 404.1 with a 906V marker on the nose between two one-way carriageways
        /// 6 m apart, pushed 6.8 m off the nearest one, stood in the middle of the other lane — no island is drawn there).
        /// </summary>
        public const double OnOtherRoad = 0.25;

        /// <summary>
        /// Where another road leaves no room for a post (<see cref="OnOtherRoad"/>): its flat band less that margin; a tube's whole room out to
        /// its walls (owner 2026-12-20, Tåsentunnelen: the two one-way tubes 8–10 m apart overlap and are one room with no wall between
        /// them, and a tunnel sign's post set back into one tube's wall stood on the floor of the other, where the car stuck).
        /// </summary>
        static double OtherRoadBand(in RoadHit r) => r.Tunnel ? r.TubeHalf : RoadConstants.FlatHalf(r.Half) - OnOtherRoad;
        /// <summary>A made-up speed-limit plate is not put where a real one stands within this distance.</summary>
        public const double SpeedSignSuppress = 40;

        /// <summary>
        /// The face direction of a plate. <paramref name="tangent"/> is the OSM road direction at the plate and
        /// <paramref name="realSide"/> &gt; 0 when the plate stands left of it; <paramref name="toRoad"/> points from the
        /// plate to the road.
        /// </summary>
        public static double2 FaceDirection(SignFacing facing, RoadSide nvdbSide, double2 tangent, double realSide, double2 toRoad)
        {
            bool left = realSide > 0;
            double2 rightHand = left ? tangent : -tangent;      // faces the traffic driving on its side of the road
            if (facing == SignFacing.TowardRoad) return toRoad;
            if (facing == SignFacing.AwayFromRoad) return -toRoad;
            if (nvdbSide == RoadSide.Unknown || (facing != SignFacing.With && facing != SignFacing.Against)) return rightHand;
            double2 metering = (nvdbSide == RoadSide.Left) == left ? tangent : -tangent;
            return facing == SignFacing.With ? -metering : metering;
        }

        /// <summary>
        /// Sort rank on a post when NVDB gives no Plasseringskode, in the order NVDB's ordered posts have (Lillehammer, Drammen,
        /// Hitra: 2007 posts): street name, warnings, yield / stop, prohibitions and speed limits, priority road (under the
        /// speed limit: 291 of 298), mandatory, information, service, direction, markers. Plates back to back are paired by
        /// this order, so a speed limit's back is behind the other way's speed limit, not behind a priority sign.
        /// </summary>
        public static int Rank(SignPlate p)
        {
            var c = p.Code ?? p.Number ?? "";
            if (c.Length == 0 || !char.IsDigit(c[0])) return 11;
            if (c.StartsWith("729", System.StringComparison.Ordinal)) return 0;
            if (c.StartsWith("202", System.StringComparison.Ordinal) || c.StartsWith("204", System.StringComparison.Ordinal)) return 2;
            switch (c[0]) { case '1': return 1; case '3': return 3; case '2': return 4; case '4': return 5; case '5': return 6; case '6': return 7; case '7': return 8; case '9': return 10; default: return 9; }
        }

        /// <summary>
        /// Posts for the plates inside <paramref name="bounds"/> (each plate belongs to the tile its point is in).
        /// <paramref name="design"/> picks a plate's design (null = not drawn); plates without a design or a road are
        /// counted in <paramref name="skipped"/> / <paramref name="offRoad"/>.
        /// </summary>
        public static List<SignPost> Place(IReadOnlyList<SignPlate> plates, IRoadQuery roads, Func<SignPlate, SignDesign> design, Bounds25833 bounds, out int skipped, out int offRoad)
        {
            var placed = new Placed();
            var steps = PlaceSteps(plates, roads, design, bounds, placed);
            while (steps.MoveNext()) { }
            skipped = placed.Skipped; offRoad = placed.OffRoad;
            return placed.Posts;
        }

        /// <summary>What <see cref="PlaceSteps"/> made: the posts, and the plates without a design or a road.</summary>
        public sealed class Placed { public List<SignPost> Posts = new List<SignPost>(); public int Skipped, OffRoad; }

        /// <summary>Plates per step of <see cref="PlaceSteps"/>: a town tile's 3 000 plates were one 0.3–0.5 s step in the editor drives of 2026-11-30.</summary>
        public const int PlatesPerStep = 256;

        /// <summary><see cref="Place"/> in steps of <see cref="PlatesPerStep"/> plates per MoveNext (the overlay runs one a frame).</summary>
        public static System.Collections.IEnumerator PlaceSteps(IReadOnlyList<SignPlate> plates, IRoadQuery roads, Func<SignPlate, SignDesign> design, Bounds25833 bounds, Placed result)
        {
            int skipped = 0, offRoad = 0, done = 0;
            var sorted = new List<SignPlate>();
            foreach (var p in plates) if (p != null && bounds.Contains(p.Position)) sorted.Add(p);
            sorted.Sort((a, b) => a.Id.CompareTo(b.Id));
            var posts = new List<SignPost>();
            // NVDB gives every plate of a sign point the same point, the plates on both sides of the road included (a speed
            // hump signed on both sides): a post is the plates at one point on one NVDB side (sideposisjon).
            var byPoint = new List<(Utm33 at, RoadSide nvdb, double side, SignPost post)>();
            // The points by SamePost cells: a post's plates were looked for among all the tile's points so far, every plate (a town
            // tile's 3 000 plates: part of a 0.5 s step in the editor drives of 2026-11-30). The candidates of the 3 × 3 cells
            // around a point are taken in the order they came, as before.
            var grid = new Dictionary<(long, long), List<int>>();
            var near = new List<int>();
            // The posts by where they stand (after the setback): NVDB points more than SamePost apart can land on one spot (two points
            // at different distances from the road both pulled onto the shoulder; survey 2026-12-15: 211 post pairs under 1 m).
            var standing = new Dictionary<(long, long), List<SignPost>>();
            (long, long) CellOf(Utm33 at) => ((long)math.floor(at.E / SamePost), (long)math.floor(at.N / SamePost));
            List<Utm33> kiosks = null;
            foreach (var p in sorted)
            {
                if (p.Code == TubeObjects.Kiosk) { (kiosks ??= new List<Utm33>()).Add(p.Position); continue; }
                bool valve = p.Code == TubeObjects.Valve;
                if (++done % PlatesPerStep == 0) { result.Skipped = skipped; result.OffRoad = offRoad; yield return null; }
                var d = valve ? null : design(p);
                if (d == null && !valve && !(p.Code == "600" && p.Text == null)) { skipped++; continue; }
                if (!RoadOf(roads, p, out var hit)) { offRoad++; continue; }
                bool inTube = InTube(p, hit);
                if (!inTube && (valve || p.Id <= TubeObjects.FirstId)) { skipped++; continue; }   // the register's objects are a tunnel's
                if (d == null && !valve) { if (!inTube) { skipped++; continue; } d = SignCatalog.Station(p.Size); }   // a service sign without a text, in a tunnel: its emergency station's
                double2 q = new double2(p.Position.E, p.Position.N), t = math.normalizesafe(hit.Tangent, new double2(1, 0));
                double2 off = q - hit.Point;
                double2 left = new double2(-t.y, t.x);
                double side = math.dot(off, left);
                if (math.abs(side) < 0.05) side = p.Side == RoadSide.Left ? 1 : -1;   // on the centre line: trust NVDB's side (metering ≈ tangent)
                SignPost post = null;
                near.Clear();
                var (cx, cy) = CellOf(p.Position);
                for (long dy = -1; dy <= 1; dy++)
                    for (long dx = -1; dx <= 1; dx++)
                        if (grid.TryGetValue((cx + dx, cy + dy), out var l)) near.AddRange(l);
                near.Sort();
                foreach (int n in near)
                {
                    var (at, nvdb, s, existing) = byPoint[n];
                    if (math.distance(new double2(at.E, at.N), q) >= SamePost) continue;
                    if (nvdb == p.Side) { post = existing; side = s; break; }
                    // the same point, the other side of the metering direction: the other side of the road
                    if (nvdb != RoadSide.Unknown && p.Side != RoadSide.Unknown) side = -math.sign(s) * math.max(math.abs(s), 1);
                }
                double2 outward = left * math.sign(side);
                var face = FaceDirection(p.Facing, p.Side, t, side, -outward);
                float scale = 0;
                if (inTube)
                {
                    if (!WallOf(roads, p, hit, outward, out var wallAt, out double wall)) { skipped++; continue; }
                    if (valve) { posts.Add(new SignPost { Id = p.Id, Position = wallAt, RoadTangent = t, Level = hit.RoadY, Wall = outward, Valve = true }); continue; }
                    bool exitWay = d.Key.StartsWith("570.2", StringComparison.Ordinal);
                    if (exitWay || math.abs(math.dot(face, t)) < 0.7) face = -outward;   // flat on the wall, the way to the exit always (N300): only its front is ever seen
                    else
                    {
                        // Across the road: clear of the lane, or as much smaller as that takes.
                        d = SignCatalog.ForWall(d, math.dot(outward, new double2(-face.y, face.x)) < 0);
                        double room = wall - WallGap - (hit.Half - RoadConstants.EdgeInset(hit.Half)) - LaneClear;
                        scale = (float)math.min(1, room / (d.WidthMm / 1000));
                        if (scale < MinScale) { skipped++; continue; }
                    }
                    if (Hangs(standing, CellOf(wallAt), wallAt, outward, d.Key, face)) { skipped++; continue; }
                    if (post == null)
                    {
                        post = OnePost(standing, CellOf(wallAt), wallAt, exitWay ? ExitApart : SamePost, outward);
                        if (post == null)
                        {
                            post = new SignPost { Id = p.Id, Position = wallAt, RoadTangent = t, Level = hit.RoadY, Wall = outward };
                            posts.Add(post); Stand(standing, CellOf(wallAt), post);
                        }
                        Index(grid, CellOf(p.Position), byPoint.Count); byPoint.Add((p.Position, p.Side, side, post));
                    }
                    if (post.OnWall) face = exitWay || math.dot(face, -outward) > 0.99 ? -post.Wall : post.RoadTangent * math.sign(math.dot(face, post.RoadTangent));   // as the wall it hangs on runs
                }
                if (post == null)
                {
                    double min = RoadConstants.FlatHalf(hit.Half) + PostSetback;   // (a tube's own mouth: beside the road outside it)
                    double dist = math.clamp(math.abs(side), min, min + MaxSetback);
                    var foot = hit.Point + t * math.dot(off, t);
                    var at = new Utm33(foot.x + outward.x * dist, foot.y + outward.y * dist);
                    if (roads.Nearest(at, RoadConstants.FlatHalf(hit.Half) + MaxSetback, out var under) && under.Distance < OtherRoadBand(under)
                        && math.abs(under.RoadY - hit.RoadY) < RoadConstants.PassOver) { skipped++; continue; }   // not a road over or under it
                    post = OnePost(standing, CellOf(at), at, SamePost, default);
                    if (post == null)
                    {
                        post = new SignPost { Id = p.Id, Position = at, RoadTangent = t, Level = hit.RoadY };
                        posts.Add(post); Stand(standing, CellOf(at), post);
                    }
                    Index(grid, CellOf(p.Position), byPoint.Count); byPoint.Add((p.Position, p.Side, side, post));
                }
                // The same plate facing the same way on one post (a post registered twice, owner 2026-12-14): hung once.
                bool twice = false;
                foreach (var have in post.Plates)
                    if ((inTube ? have.Design.Key == d.Key : have.Plate.Number == p.Number && have.Plate.Text == p.Text) && math.dot(have.Face, face) > 0.9) { twice = true; break; }
                if (twice) { skipped++; continue; }
                post.Plates.Add(new PostPlate { Plate = p, Design = d, Face = face, TwoSided = p.Facing == SignFacing.Both, Scale = scale });
            }
            Fittings(posts, kiosks);
            foreach (var post in posts) { SortPlates(post.Plates); if (!post.OnWall) ClearWidePlates(post, roads); }
            result.Posts = posts; result.Skipped = skipped; result.OffRoad = offRoad;
        }

        /// <summary>A pair of plates with the way to the exits is 1.7 m long: two that are registered nearer than this (m) are one.</summary>
        const double ExitApart = 2;

        /// <summary>The post that stands within <paramref name="reach"/> (at most <see cref="ExitApart"/>) of a point, on the same side of the same wall (<paramref name="wall"/>; zero: a post in the open); null for none.</summary>
        static SignPost OnePost(Dictionary<(long, long), List<SignPost>> standing, (long x, long y) cell, Utm33 at, double reach, double2 wall)
        {
            int n = (int)math.ceil(reach / SamePost);
            for (long dy = -n; dy <= n; dy++)
                for (long dx = -n; dx <= n; dx++)
                    if (standing.TryGetValue((cell.x + dx, cell.y + dy), out var l))
                        foreach (var o in l) if (math.distance(P(o.Position), P(at)) < reach && (o.OnWall ? math.dot(o.Wall, wall) > 0.5 : math.all(wall == 0))) return o;
            return null;
        }
        /// <summary>
        /// A tunnel's wall has a sign once at a place: the register often has the phone of one station two or three times, 1 to 4 m apart (Festningstunnelen: 45 in 1 760 m), and side by side they look like a mistake.
        /// Markers (914) stand 10 m apart at the least.
        /// </summary>
        const double SameSignApart = 5;

        /// <summary>The same design hangs within <see cref="SameSignApart"/> on the same side of the same wall already, for the same reader.</summary>
        static bool Hangs(Dictionary<(long, long), List<SignPost>> standing, (long x, long y) cell, Utm33 at, double2 wall, string key, double2 face)
        {
            int n = (int)math.ceil(SameSignApart / SamePost);
            for (long dy = -n; dy <= n; dy++)
                for (long dx = -n; dx <= n; dx++)
                    if (standing.TryGetValue((cell.x + dx, cell.y + dy), out var l))
                        foreach (var o in l)
                            if (o.OnWall && math.dot(o.Wall, wall) > 0.5 && math.distance(P(o.Position), P(at)) < SameSignApart
                                && o.Plates.Exists(p => p.Design.Key == key && (math.dot(p.Face, face) > 0.7 || p.TwoSided && math.dot(p.Face, face) < -0.7))) return true;
            return false;
        }
        static void Stand(Dictionary<(long, long), List<SignPost>> standing, (long, long) cell, SignPost post) { if (!standing.TryGetValue(cell, out var l)) standing[cell] = l = new List<SignPost>(); l.Add(post); }
        static void Index(Dictionary<(long, long), List<int>> grid, (long, long) cell, int i) { if (!grid.TryGetValue(cell, out var l)) grid[cell] = l = new List<int>(); l.Add(i); }

        /// <summary>One cabinet for the signs of one station (phone and extinguisher often have a post each), one door for the signs of one exit: no second within this (m) on the same wall.</summary>
        public const double FittingApart = 8;

        /// <summary>Between the middles of a hydrant's cabinet and of anything else low on the wall (m).</summary>
        const double ValveClear = 1.75;
        /// <summary>A kiosk and the sign of its station are this far (m) apart at most (bake/gen_tube_objects.py).</summary>
        const double KioskReach = 25;

        static void Fittings(List<SignPost> posts, List<Utm33> kiosks)
        {
            var cells = new Dictionary<(long, long), List<SignPost>>(); (long x, long y) Cell(SignPost p) => ((long)math.floor(p.Position.E / FittingApart), (long)math.floor(p.Position.N / FittingApart));
            foreach (var post in posts)
            {
                if (!post.OnWall) continue;
                bool door = false, box = false;
                foreach (var p in post.Plates)
                {
                    if (math.abs(math.dot(p.Face, post.RoadTangent)) < 0.7) continue;   // (flat on the wall just there)
                    door |= p.Design.Key.StartsWith("570.1", StringComparison.Ordinal); box |= p.Design.Key == "605" || p.Design.Key == "606" || p.Design.Key == "U604" || p.Design.Key.StartsWith("600|", StringComparison.Ordinal);
                }
                if (!door && !box) continue;
                var c = Cell(post);
                for (long dx = -1; dx <= 1; dx++) for (long dy = -1; dy <= 1; dy++)
                    if (cells.TryGetValue((c.x + dx, c.y + dy), out var l))
                        foreach (var o in l) if (math.distance(P(o.Position), P(post.Position)) < FittingApart && math.dot(o.Wall, post.Wall) > 0.5) { door &= !o.Door; box &= !o.Cabinet; }
                post.Door = door; post.Cabinet = box && !door;   // the door's place is taken by the door
                post.Kiosk = post.Cabinet && post.Plates.Exists(p => p.Plate.Label == TubeObjects.Kiosk);
                if (post.Door || post.Cabinet) { if (!cells.TryGetValue(c, out var own)) cells[c] = own = new List<SignPost>(); own.Add(post); }
            }
            // Where the way to the exits hangs flat on the wall there is no room for a cabinet or a door under it, nor for a cabinet in a door: the signs say it.
            static bool Flat(SignPost o) => o.Plates.Exists(p => math.abs(math.dot(p.Face, o.RoadTangent)) < 0.7);
            foreach (var post in posts)
                if ((post.Cabinet || post.Door) && posts.Exists(o => o != post && o.OnWall && math.dot(o.Wall, post.Wall) > 0.5 && math.distance(P(o.Position), P(post.Position)) < ValveClear && (Flat(o) || !post.Door && o.Door)))
                    post.Cabinet = post.Door = post.Kiosk = false;
            // A hydrant beside a station or an exit stands clear of it, and of the signs flat on the wall there.
            posts.RemoveAll(v =>
            {
                if (!v.Valve) return false;
                if (posts.Exists(o => o.Valve && o.Id > v.Id && math.dot(o.Wall, v.Wall) > 0.5 && math.distance(P(o.Position), P(v.Position)) < FittingApart)) return true;
                SignPost InTheWay() => posts.Find(o => o != v && o.OnWall && math.dot(o.Wall, v.Wall) > 0.5 && math.distance(P(o.Position), P(v.Position)) < ValveClear
                    && (o.Door || o.Cabinet || o.Valve || Flat(o)));
                for (int k = 0; k < 2 && InTheWay() is { } by; k++)
                {
                    double along = math.dot(P(v.Position) - P(by.Position), v.RoadTangent); var to = P(v.Position) + v.RoadTangent * ((along < 0 ? -ValveClear : ValveClear) * 1.01 - along); v.Position = new Utm33(to.x, to.y);
                }
                return InTheWay() != null;
            });
            foreach (var k in kiosks ?? new List<Utm33>())
            {
                SignPost of = null; double best = KioskReach;
                foreach (var post in posts) if (post.Cabinet) { double d = math.distance(P(post.Position), P(k)); if (d < best) { best = d; of = post; } }
                if (of != null) of.Kiosk = true;
            }
        }

        /// <summary>In a tunnel: a plate's edge this far (m) from the wall, and from the lane's edge line; one that would have to be smaller than <see cref="MinScale"/> is left out.</summary>
        public const double WallGap = 0.05, LaneClear = 0.1, MinScale = 0.4;

        /// <summary>The plate hangs in the tube: its road there is one, and the point is not past the mouth.</summary>
        static bool InTube(SignPlate p, in RoadHit hit)
            => hit.Tunnel && !(hit.Depth < 1f && math.abs(math.dot(P(p.Position) - hit.Point, math.normalizesafe(hit.Tangent))) > 0.5);

        /// <summary>
        /// The wall's face beside a plate in a tube: the tube's own, or the one it shares with a tube running beside it (RoadConstants.WallBetween). False where there is none: the two are one
        /// room (a ramp leaving its main tube, the halls at Tåsen), or another tube runs through there.
        /// </summary>
        static bool WallOf(IRoadQuery roads, SignPlate p, in RoadHit hit, double2 outward, out Utm33 at, out double wall)
        {
            wall = hit.TubeHalf; var t = math.normalizesafe(hit.Tangent, new double2(1, 0));
            var to = hit.Point + outward * wall; at = new Utm33(to.x, to.y);
            if (!(roads is ITubeLevels tubes) || !tubes.NearestTubeExcept(at, SearchRadius, hit.Id, out var o)) return true;
            if (hit.RoadY >= o.RoadY + RoadConstants.TunnelCrown(o.Half, o.Tube) || o.RoadY >= hit.RoadY + RoadConstants.TunnelCrown(hit.Half, hit.Tube)) return true;   // over or under it
            double d = math.dot(o.Point - hit.Point, outward);
            if (math.abs(math.dot(math.normalizesafe(o.Tangent), t)) >= 0.7)
            {
                if (d < 0.5) return true;   // the same tube going on in another way, or one on the other side
                double shared = RoadConstants.WallBetween(hit.Half, (float)d - hit.Half - o.Half);
                if (double.IsNaN(shared)) return false;
                wall = math.min(wall, shared); to = hit.Point + outward * wall; at = new Utm33(to.x, to.y); return true;
            }
            return o.Distance > o.TubeHalf;   // across: no wall inside its room
        }

        /// <summary>How far (m) an NVDB plate can stand off where its road's posts go (the OSM line off the real road): <see cref="RoadOf"/>.</summary>
        public const double LineSlack = 2;

        /// <summary>A plate height at or below this is NVDB's "not measured" (-99999 in its geometry): no height.</summary>
        public const double MissingHeight = -9999;

        /// <summary>
        /// The road a plate belongs to where a tube runs under a road on the ground (owner 2026-12-20, Tåsentunnelen, Ring 3, Oslo:
        /// Bergrådveien and Kaj Munks vei run over the shallow tube; their plates took the tube as their road, or the tube's own plates
        /// took the street, and posts stood in the tube at its shoulder, where the car stuck). The nearest road within
        /// <see cref="SearchRadius"/>, unless the other layer's road has its posts there too (<see cref="PostsReach"/>): then the tube when
        /// the plate's NVDB height puts it more than <see cref="RoadConstants.PassOver"/> under the road on the ground (an emergency exit
        /// sign, a phone), else the road on the ground (most street plates have no height).
        /// </summary>
        public static bool RoadOf(IRoadQuery roads, SignPlate p, out RoadHit hit)
        {
            if (!roads.Nearest(p.Position, SearchRadius, out hit)) return false;
            if (roads.TunnelSegmentCount == 0 || hit.Bridge) return true;
            RoadHit ground, tube;
            if (hit.Tunnel) { tube = hit; if (!roads.Nearest(p.Position, SearchRadius, RoadLayer.Ground, out ground) || !PostsReach(ground)) return true; }
            else { ground = hit; if (!roads.Nearest(p.Position, SearchRadius, RoadLayer.Tunnel, out tube) || !PostsReach(tube)) return true; }
            hit = p.Height > MissingHeight && p.Height < ground.RoadY - RoadConstants.PassOver ? tube : ground;
            return true;
        }

        /// <summary>A plate stands where <paramref name="r"/>'s posts go: within its flat band + <see cref="PostSetback"/> + <see cref="MaxSetback"/> + <see cref="LineSlack"/>.</summary>
        static bool PostsReach(in RoadHit r) => r.Distance <= RoadConstants.FlatHalf(r.Half) + PostSetback + MaxSetback + LineSlack;

        /// <summary>A plate's edge keeps this far from the flat band of the road beside it.</summary>
        public const double PlateClear = 0.4;

        /// <summary>
        /// A post whose widest plate (across the road: half its width times |face · tangent|) would reach within <see cref="PlateClear"/>
        /// of the nearest road's flat band moves out by the difference, at most <see cref="MaxSetback"/> m, unless that puts it on another
        /// road (survey 2026-12-15, Ålesund / Kristiansand: direction signs centred 0.9 m beyond the band hung over the shoulder).
        /// </summary>
        static void ClearWidePlates(SignPost post, IRoadQuery roads)
        {
            double reach = 0;
            foreach (var pp in post.Plates)
                reach = math.max(reach, pp.Design.WidthMm / 2000.0 * math.abs(math.dot(math.normalizesafe(pp.Face), post.RoadTangent)));
            if (reach + PlateClear <= PostSetback || !roads.Nearest(post.Position, SearchRadius, out var hit)) return;
            // The post's own road at its level: a street's post over a tube moves off the street, not off the tube under it.
            if (!float.IsNaN(post.Level) && math.abs(hit.RoadY - post.Level) >= RoadConstants.PassOver
                && roads.Nearest(post.Position, SearchRadius, RoadLayer.Ground, out var ground) && math.abs(ground.RoadY - post.Level) < RoadConstants.PassOver) hit = ground;
            double2 q = new double2(post.Position.E, post.Position.N), off = q - hit.Point;
            double gap = math.length(off) - hit.FittingBand, need = reach + PlateClear - gap;
            if (need <= 0 || math.length(off) < 1e-3) return;
            var to = q + math.normalize(off) * math.min(need, MaxSetback);
            var at = new Utm33(to.x, to.y);
            if (roads.Nearest(at, SearchRadius, out var other) && other.Distance < RoadConstants.FlatHalf(other.Half) + reach + PlateClear * 0.5
                && math.abs(other.RoadY - hit.RoadY) < RoadConstants.PassOver) return;   // between two roads: no room either way
            post.Position = at;
        }

        /// <summary>
        /// By NVDB's Plasseringskode when every plate has one; else main signs by rank (NVDB id within a rank), each
        /// supplementary plate (8xx) right under the first main sign facing its way.
        /// </summary>
        static void SortPlates(List<PostPlate> plates)
        {
            if (plates.Count < 2) return;
            // NVDB's Plasseringskode is the real order (lowest on top); the rules below only when a plate lacks it
            if (plates.TrueForAll(p => p.Plate.Order > 0))
            {
                plates.Sort((a, b) => { int r = a.Plate.Order.CompareTo(b.Plate.Order); return r != 0 ? r : a.Plate.Id.CompareTo(b.Plate.Id); });
                return;
            }
            var main = new List<PostPlate>(); var extra = new List<PostPlate>();
            foreach (var p in plates) (p.Design.Supplementary ? extra : main).Add(p);
            main.Sort((a, b) => { int r = Rank(a.Plate).CompareTo(Rank(b.Plate)); return r != 0 ? r : a.Plate.Id.CompareTo(b.Plate.Id); });
            plates.Clear();
            plates.AddRange(main);
            foreach (var e in extra)
            {
                int at = plates.FindIndex(m => !m.Design.Supplementary && math.dot(m.Face, e.Face) > 0.5);
                if (at < 0) plates.Add(e);
                else
                {
                    int k = at + 1;
                    while (k < plates.Count && plates[k].Design.Supplementary) k++;
                    plates.Insert(k, e);
                }
            }
        }

        /// <summary>The NVDB speed limit (type 105) nearest to a point within <paramref name="maxDist"/> m, or 0.</summary>
        public static int KmhAt(IReadOnlyList<SpeedLimitSegment> limits, Utm33 p, double maxDist = 15)
        {
            if (limits == null) return 0;
            double best = maxDist; int kmh = 0;
            var q = new double2(p.E, p.N);
            foreach (var l in limits)
                for (int i = 0; i + 1 < l.Points.Count; i++)
                {
                    double2 a = new double2(l.Points[i].E, l.Points[i].N), b = new double2(l.Points[i + 1].E, l.Points[i + 1].N), ab = b - a;
                    double tt = math.saturate(math.dot(q - a, ab) / math.max(1e-9, math.dot(ab, ab)));
                    double d = math.distance(q, a + ab * tt);
                    if (d < best) { best = d; kmh = l.Kmh; }
                }
            return kmh;
        }

        /// <summary>A zone plate (366 start / 368 end of a speed zone): the only plates whose design needs <see cref="ZoneKmhAt"/>.</summary>
        public static bool IsZonePlate(SignPlate p)
        {
            var c = p.Code ?? p.Number ?? "";
            return c.StartsWith("366", StringComparison.Ordinal) || c.StartsWith("368", StringComparison.Ordinal);
        }

        /// <summary>
        /// The speed of the zone a 366 / 368 plate starts or ends: the lowest NVDB limit within <paramref name="maxDist"/> m
        /// (the plate stands where the zone's limit meets the road's), 0 when none.
        /// </summary>
        public static int ZoneKmhAt(IReadOnlyList<SpeedLimitSegment> limits, Utm33 p, double maxDist = 15)
        {
            if (limits == null) return 0;
            int kmh = 0;
            var q = new double2(p.E, p.N);
            foreach (var l in limits)
                for (int i = 0; i + 1 < l.Points.Count; i++)
                {
                    double2 a = new double2(l.Points[i].E, l.Points[i].N), b = new double2(l.Points[i + 1].E, l.Points[i + 1].N), ab = b - a;
                    double tt = math.saturate(math.dot(q - a, ab) / math.max(1e-9, math.dot(ab, ab)));
                    if (math.distance(q, a + ab * tt) <= maxDist && l.Kmh > 0 && (kmh == 0 || l.Kmh < kmh)) kmh = l.Kmh;
                }
            return kmh;
        }

        /// <summary>
        /// signs.js speedChanges, for the whole network: where two NVDB speed-limit polylines meet end to end (and nothing
        /// else meets there) with different limits, each direction of travel gets a 362 plate for the limit it enters, on
        /// its right-hand side a few metres past the change, unless a real speed-limit plate stands within
        /// <see cref="SpeedSignSuppress"/> m. Only changes inside <paramref name="bounds"/>, so neighbouring tiles do not
        /// both make one. The plates have negative ids and Facing Unknown (the right-hand rule faces them).
        /// </summary>
        public static List<SignPlate> SpeedChangePlates(IReadOnlyList<SpeedLimitSegment> limits, IReadOnlyList<SignPlate> real, Bounds25833 bounds)
        {
            var made = new List<SignPlate>();
            if (limits == null) return made;
            var ends = new List<(double2 p, double2 inward, int kmh)>();     // inward: from the end point into its polyline
            foreach (var l in limits)
            {
                if (l.Points.Count < 2) continue;
                var pts = l.Points;
                double2 a = P(pts[0]), a1 = P(pts[1]), b = P(pts[pts.Count - 1]), b1 = P(pts[pts.Count - 2]);
                ends.Add((a, math.normalizesafe(a1 - a), l.Kmh));
                ends.Add((b, math.normalizesafe(b1 - b), l.Kmh));
            }
            var done = new bool[ends.Count];
            // The ends by 1 m cells: every end was compared with every later one (a town tile's thousands of limit segments).
            var grid = new Dictionary<(long, long), List<int>>();
            (long, long) CellOf(double2 q) => ((long)math.floor(q.x), (long)math.floor(q.y));
            for (int i = 0; i < ends.Count; i++)
            {
                var c = CellOf(ends[i].p);
                if (!grid.TryGetValue(c, out var l)) grid[c] = l = new List<int>();
                l.Add(i);
            }
            var near = new List<int>();
            for (int i = 0; i < ends.Count; i++)
            {
                if (done[i]) continue;
                var meet = new List<int> { i };
                near.Clear();
                var (cx, cy) = CellOf(ends[i].p);
                for (long dy = -1; dy <= 1; dy++)
                    for (long dx = -1; dx <= 1; dx++)
                        if (grid.TryGetValue((cx + dx, cy + dy), out var l)) near.AddRange(l);
                near.Sort();   // later ends in their order, as when they were all walked
                foreach (int j in near) if (j > i && !done[j] && math.distance(ends[i].p, ends[j].p) < 1.0) meet.Add(j);
                foreach (var m in meet) done[m] = true;
                if (meet.Count != 2) continue;
                var e0 = ends[meet[0]]; var e1 = ends[meet[1]];
                if (e0.kmh == e1.kmh || !bounds.Contains(new Utm33(e0.p.x, e0.p.y))) continue;
                AddChange(made, real, e0.p, e1.inward, e1.kmh, bounds);   // travelling from e0's line into e1's
                AddChange(made, real, e0.p, e0.inward, e0.kmh, bounds);
            }
            return made;
        }

        /// <summary>The barrier stands this far back from the end of the street on its asphalt.</summary>
        public const double BarrierInset = 0.5;
        /// <summary>The bar's length: the drawn carriageway, within these bounds (m).</summary>
        public const double BarrierMin = 3, BarrierMax = 7;

        /// <summary>
        /// A road barrier across a street closed to cars (Rally.Roads.RoadEnds: <paramref name="end"/> its last node,
        /// <paramref name="outward"/> out of it): a 930 bar as wide as the drawn carriageway (to 0.5 m) on two posts,
        /// <see cref="BarrierInset"/> m inside the end, both faces painted, facing the street. Null when no road is drawn there.
        /// </summary>
        public static SignPost ClosedEndBarrier(Utm33 end, double2 outward, long id, IRoadQuery roads)
        {
            if (!roads.Nearest(end, 5, out var hit)) return null;
            var o = math.normalizesafe(outward, new double2(1, 0));
            var at = P(end) - o * BarrierInset;
            double width = math.clamp(math.round(hit.Half * 4) / 2, BarrierMin, BarrierMax);
            var plate = new SignPlate { Id = id, Number = "930", Code = "930", Label = "Sperremarkering", Facing = SignFacing.Both, Position = new Utm33(at.x, at.y) };
            var post = new SignPost { Id = id, Position = plate.Position, RoadTangent = o };
            post.Plates.Add(new PostPlate { Plate = plate, Design = SignCatalog.Barrier((float)(width * 1000)), Face = -o, TwoSided = true });
            return post;
        }

        static double2 P(Utm33 u) => new double2(u.E, u.N);

        static void AddChange(List<SignPlate> made, IReadOnlyList<SignPlate> real, double2 at, double2 travel, int kmh, Bounds25833 bounds)
        {
            if (kmh <= 0 || kmh > 130 || kmh % 10 != 0) return;
            foreach (var r in real)
            {
                var c = r.Code ?? r.Number ?? "";
                if ((c.StartsWith("362", StringComparison.Ordinal) || c.StartsWith("364", StringComparison.Ordinal) || c.StartsWith("366", StringComparison.Ordinal) || c.StartsWith("368", StringComparison.Ordinal)) && math.distance(P(r.Position), at) < SpeedSignSuppress) return;
            }
            double2 right = new double2(travel.y, -travel.x);
            var p = at + travel * 5 + right * 4;
            made.Add(new SignPlate
            {
                Id = -(made.Count + 1) - (long)(math.abs(at.x * 31 + at.y) % 1e9) * 4,
                Number = $"362.{kmh}", Code = $"362.{kmh}", Label = $"Fartsgrense {kmh} km/t",
                Facing = SignFacing.Unknown, Side = RoadSide.Unknown, Position = new Utm33(p.x, p.y),
            });
        }
    }
}
