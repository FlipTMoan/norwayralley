using System;
using System.Threading.Tasks;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.Track;
using Rally.Vehicle;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Gameplay
{
    /// <summary>
    /// Start where you are (owner 2026-12-14: "The default start point if no route is selected is current location in free drive
    /// mode. Make sure to start at closest road, not inside houses and other structures."; tasks/plan_20261214_start_here.md).
    /// A visit without a stage or <c>at=</c> (<see cref="ShareLinks.StartsHere"/>) asks the browser when START ENGINE is pressed (geo.jslib;
    /// nothing is asked or loaded before, owner 2026-12-19, GameController.StartChoice.cs); a position in Norway, with no other stage picked
    /// meanwhile and no room open, loads free drive there (<see cref="LocatedStart.Decide"/>), else the default start (Karl Johans gate). Every free-drive and <c>at=</c> start goes onto the nearest road
    /// a car may use (<see cref="StartSnap"/>), after the roads of that area are in. Privacy: the position is never written to the
    /// address bar (a link-less start shows no stage there), localStorage or the LOG; once the start is on a road the link holds the
    /// road spot, so a hosted room never carries the raw fix, and SHARE makes its stage from where the car stands.
    /// </summary>
    public sealed partial class GameController
    {
        /// <summary>This stage started without a stage link (the default start or the player's position): the address bar shows no stage.</summary>
        bool startHere;
        /// <summary>This stage is free drive at the player's position: no coordinates in the LOG; SHARE takes the car's spot as the stage.</summary>
        bool hereFix;
        /// <summary>The located link already holds the snapped road spot (<see cref="SettleHere"/>): only then does a hosted room get the stage.</summary>
        bool hereSettled;
        /// <summary>
        /// START ENGINE with no route or spot chosen (GameController.StartChoice.cs): the browser is asked now, and the answer waited for
        /// (a prompt the player leaves open: <see cref="LocatedStart.PromptWaitMs"/>). The position when it is in Norway and nothing
        /// else was picked meanwhile (<see cref="LocatedStart.Decide"/>), else null: the start stays on the default (Oslo), logged.
        /// </summary>
        async Task<LatLon?> AskWhereNow(int gen)
        {
            float asked = Time.realtimeSinceStartup;
            BrowserDom.GeoStart(LocatedStart.TimeoutMs, LocatedStart.MaxAgeMs);
            RallyLog.Info("location: asking the browser where you are (START ENGINE with no route or spot chosen)");
            BrowserDom.LoaderText("Asking where you are…");
            status = "ASKING WHERE YOU ARE";
            double lat = 0, lon = 0, accuracy = 0;
            var fix = LocatedStart.Fix.Pending;
            await WaitUntil(() =>
            {
                fix = (LocatedStart.Fix)math.min(BrowserDom.GeoRead(out lat, out lon, out accuracy), 6);
                return fix != LocatedStart.Fix.Pending || gen != loadGeneration;
            }, LocatedStart.PromptWaitMs / 1000f);
            if (fix == LocatedStart.Fix.Pending) fix = LocatedStart.Fix.Timeout;
            if (fix == (LocatedStart.Fix)6) fix = LocatedStart.Fix.Error;   // taken already: cannot happen with one ask a visit
            var p = new LatLon(lat, lon);
            bool covered = false;
            if (fix == LocatedStart.Fix.Position)
            {
                var mask = await NorwayMask();
                covered = mask != null ? LocatedStart.Covered(p, mask) : LocatedStart.Covered(p, NorwayOutline.Rings, LocatedStart.OutlineBuffer);
            }
            var act = LocatedStart.Decide(fix, covered, false, gen != loadGeneration, session != null && !session.Closed, out string log);
            RallyLog.Info(FormattableString.Invariant($"location: answered after {Time.realtimeSinceStartup - asked:0.0} s - ") + (log ?? "location: no decision").Substring("location: ".Length));
            if (act != LocatedStart.Act.Switch) return null;
            RallyLog.Info(FormattableString.Invariant($"location: accuracy about {accuracy:0} m"));
            return p;
        }

        /// <summary>
        /// The route map's "only Norway" mask (template norway-outline.json beside index.html: land, fjords and sea out to the economic
        /// zone, land borders within 150 m; bake/make_norway_mask.py), null outside the browser or when it does not answer in 5 s.
        /// </summary>
        async Task<System.Collections.Generic.List<System.Collections.Generic.List<LatLon>>> NorwayMask()
        {
            string page = Application.absoluteURL;
            if (string.IsNullOrEmpty(page) || !Uri.TryCreate(page, UriKind.Absolute, out var pageUri) || pageUri.Scheme == "file") return null;
            try
            {
                var rings = NorwayOutline.Parse(await Http.GetText(new Uri(pageUri, "norway-outline.json").ToString(), 5000, cts.Token));
                return rings.Count > 0 ? rings : null;
            }
            catch (OperationCanceledException) { return null; }
            catch (Exception e) { RallyLog.Warn("location: the Norway mask did not load (" + e.Message + "), using the land outline"); return null; }
        }

        /// <summary>Free drive at the player's position, with the visit's own settings params; the room follows if this player hosts.</summary>
        /// <param name="rest">the visit's settings params (car=, t= …), no stage</param>
        Task LoadHere(LatLon p, string rest)
        {
            rest = (rest ?? "").TrimStart('?');
            return LoadFromQuery(ShareLinks.Drive(p) + (rest.Length > 0 ? "&" + rest : ""), here: true, go: true);
        }

        /// <summary>The search for a start road widens to these radii (m), each after the roads of that area are in.</summary>
        static readonly double[] SnapRadii = { EndlessStartRadius, 2500, 4000 };
        /// <summary>Seconds a free start waits for road tiles nearer than the road it found (SnapFreeStart).</summary>
        const float NearerRoadsWait = 60f;

        /// <summary>
        /// CreateRoute (free drive): the start on the nearest road a car may use around <see cref="startArea"/>, waiting for the roads of
        /// each wider ring before looking there (the first ring is in already: LoadFromQuery waited for it). Null: no car road within
        /// 4 km (the car stands at the pin, as before).
        /// </summary>
        async Task<RoutePose?> SnapFreeStart(int gen)
        {
            foreach (double r in SnapRadii)
            {
                if (r > EndlessStartRadius) await WaitUntil(() => gen != loadGeneration || StartRoadsArrived(r), 20f);
                if (gen != loadGeneration) return null;
                bool found = StartSnap.Find(roads, startArea, r, double2.zero, out var pos, out float yaw, out var hit);
                if (!found && !StartRoadsArrived(r))
                {
                    // "No road within r" holds only once the ring's road tiles are in (a slow phone: none had come yet).
                    RallyLog.Info(FormattableString.Invariant($"start: no road within {r:0} m yet, but its road tiles are still loading; waiting for them"));
                    await WaitUntil(() => gen != loadGeneration || StartRoadsArrived(r), NearerRoadsWait);
                    if (gen != loadGeneration) return null;
                    found = StartSnap.Find(roads, startArea, r, double2.zero, out pos, out yaw, out hit);
                }
                if (!found) continue;
                // A road d m away is the nearest only once every road tile within d m is in: one still loading may hold a nearer
                // one (Tåsen 2026-12-20: snapped 921 m off with the pin's own tile late). Wait for those, then look again.
                double d = math.length(new Utm33(pos.x, pos.y).Minus(startArea));
                if (!StartRoadsArrived(d))
                {
                    RallyLog.Info(FormattableString.Invariant($"start: a road {d:0} m away, but road tiles nearer than that are still loading; waiting for them"));
                    await WaitUntil(() => gen != loadGeneration || StartRoadsArrived(d), NearerRoadsWait);
                    if (gen != loadGeneration) return null;
                    if (!StartSnap.Find(roads, startArea, r, double2.zero, out pos, out yaw, out hit)) continue;
                }
                var u = new Utm33(pos.x, pos.y);
                var xz = FloatingOrigin.ToWorldXZ(u);
                RallyLog.Info(FormattableString.Invariant($"start: on {RoadWords(hit)}, {math.length(u.Minus(startArea)):0} m from {(hereFix ? "where you are" : "the pin")}"));
                return new RoutePose { XZ = xz, Y = world.HeightAtLevel(xz, StartSnap.Level(roads, u)), Yaw = yaw };   // a street over a tube: the street
            }
            RallyLog.Warn($"start: no road a car may use within {SnapRadii[SnapRadii.Length - 1] / 1000:0} km of {(hereFix ? "where you are" : "the pin")}; the car starts there");
            return null;
        }

        /// <summary>
        /// PlanResume: a link's <c>at</c> off a car surface goes onto the road (free drive: its snapped start, the nearest car road; a stage:
        /// the stage road's nearest point), else it stays exact.
        /// </summary>
        void SnapResume(double2 guide)
        {
            var xz = FloatingOrigin.ToWorldXZ(resumeUtm);
            if (world.CarMayDrive(xz)) return;   // on a road, a car park, a deck or in a tunnel: the SHARE round trip keeps it exactly
            var from = resumeUtm;
            if (route.Free)
            {
                // The free start was snapped from this spot already (with the widening rings): the same road, in the lane the link's heading asks for.
                var s = route.StartPose();
                var su = FloatingOrigin.ToUtm(s.XZ);
                if (StartSnap.Find(roads, from, math.length(su.Minus(from)) + 5, guide, out var pos, out float yaw, out _)) { resumeUtm = new Utm33(pos.x, pos.y); resumeYaw = yaw; }
                else { resumeUtm = su; resumeYaw = s.Yaw; }
            }
            else
            {
                // A stage: back onto the stage road (as RECOVER), in its right-hand lane, the link's heading or the stage's way.
                var q = route.Nearest(xz, 2000f);
                if (!q.Hit) return;
                var (pos, dir) = Recovery.Pose((double2)q.Point, (double2)q.Tangent, q.HalfWidth, math.lengthsq(guide) > 0 ? guide : (double2)q.Tangent);
                resumeUtm = FloatingOrigin.ToUtm((float2)pos);
                resumeYaw = Recovery.Yaw(dir);
            }
            RallyLog.Info(FormattableString.Invariant($"link: at= was off the road, the car starts on the nearest road {math.length(resumeUtm.Minus(from)):0} m away"));
        }

        /// <summary>CreateRoute, a located free drive: the link and the room frame take the road spot, so SHARE and a hosted room never carry the raw fix.</summary>
        void SettleHere()
        {
            if (!hereFix || route == null) return;
            // As a guest rebuilds it from the room's ?drive= (5 decimals), so both ends share one frame.
            link = ShareLinks.Parse(ShareLinks.Drive(Proj.ToLatLon(FloatingOrigin.ToUtm(route.StartPose().XZ)))).Value;
            anchor = Proj.ToUtm(link.A);
            hereSettled = true;
        }

        /// <summary>
        /// LoadFromQuery, once the car stands (free drive or <c>at=</c>): what it stands on and whether its box is clear of houses and solids,
        /// for the LOG and bug reports (no coordinates).
        /// </summary>
        void LogStartSpot()
        {
            if (car == null || route == null || !(route.Free || resume != null)) return;
            var s = car.State;
            bool road = world.CarMayDrive(s.Pos.xz), clear = car.IsFree(s.Pos.xz, s.Yaw);
            RallyLog.Info($"start: the car stands on {world.SurfaceAt(s.Pos.xz).ToString().ToLowerInvariant()}{(road ? ", a road cars may use" : ", not a car road")}, {(clear ? "clear of houses and solids" : "touching a solid")}");
        }

        /// <summary>"the road (asphalt)" / "a bridge deck (asphalt)" / "a road in a tunnel": what the start stands on, for the LOG.</summary>
        static string RoadWords(in RoadHit hit)
            => hit.Tunnel ? "a road in a tunnel" : (hit.Bridge ? "a bridge deck (" : "the road (") + hit.Surface.ToString().ToLowerInvariant() + ")";
    }
}
