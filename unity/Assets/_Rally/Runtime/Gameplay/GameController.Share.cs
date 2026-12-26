using System;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Rally.Presentation;
using Rally.Track;
using Rally.Vehicle;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Gameplay
{
    /// <summary>
    /// Share links (tasks/plan_20261211_share_links.md; the formats are <see cref="ShareLinks"/>, the list unity/README.md "Links"):
    /// a link's state params apply to this visit without touching the saved settings (car, gearbox, sliding, camera, sound here;
    /// time, tyres and weather in LoadFromQuery; quality in Boot); <c>&amp;at=</c> starts the car there (the world loads around it
    /// first, R comes back to it); the address bar follows the stage and settings, checked once a second and replaced only when it
    /// changed, never with the car's position; SHARE (start screen and MENU) copies the full link with <c>&amp;at=</c>.
    /// </summary>
    public sealed partial class GameController
    {
        /// <summary>The link's <c>at</c> for this stage (null: the start line).</summary>
        ShareLinks.Spot? resume;
        Utm33 resumeUtm;
        float resumeYaw;
        /// <summary>Where the stage's world loads first and what the start area counts around: the start pin, or the link's <c>at</c>.</summary>
        Utm33 startArea;
        bool linkRead;
        float nextAddress;

        /// <summary>LoadFromQuery, after the link: the state params this code owns, <c>at</c>, and one log line per value not understood.</summary>
        void ApplyLinkState(string query)
        {
            var ignored = new List<string>();
            var s = ShareLinks.ParseState(query, ignored);
            var said = new List<string>();
            if (s.Car != null)
            {
                int i = Array.IndexOf(ChooserKinds(), Garage.Parse(s.Car));
                if (i >= 0) { carIndex = i; ShowCar(); said.Add("car " + s.Car); }
                else ignored.Add($"car={s.Car} (not in the chooser)");
            }
            if (s.Manual is bool manual) { autoShift = !manual; Hud?.SetGearbox(autoShift); said.Add(manual ? "manual gearbox" : "automatic gearbox"); }
            if (s.Sliding is int level) { sliding = level; Hud?.SetSliding(sliding, GripMode.SlideLevels[sliding]); said.Add($"sliding {level}"); }
            if (s.Camera is int cam && Rig != null) { Rig.CurrentMode = (CameraRig.Mode)cam; said.Add("camera " + Rig.CurrentMode.ToString().ToLowerInvariant()); }
            if (s.Muted is bool mute) { muted = mute; AudioListener.volume = mute ? 0f : 1f; said.Add(mute ? "sound off" : "sound on"); }
            resume = null;
            if (s.At is ShareLinks.Spot at)
            {
                // An endless stage is walked from its start pin as it is driven: a point on it cannot be rebuilt without that drive.
                if (link.Kind == ShareLinks.Kind.Endless) ignored.Add("at= (an endless stage is built from its start as it is driven)");
                else { resume = at; said.Add(FormattableString.Invariant($"car at {at.Pos.Lat:0.00000},{at.Pos.Lon:0.00000}{(at.Heading is double h ? $" heading {h:0}°" : "")}")); }
            }
            if (s.Room != null) { said.Add("room " + s.Room); AskRoom(s.Room); }   // a SHARE or room link from a friend: asked first (GameController.Team.cs)
            startArea = resume != null ? Proj.ToUtm(resume.Value.Pos) : anchor;
            linkRead = true;
            if (said.Count > 0) RallyLog.Info("link: " + string.Join(", ", said) + " (for this visit, not saved)");
            foreach (var x in ignored) RallyLog.Warn($"link: ignored {x}");
        }

        /// <summary>After CreateRoute: the link's spot in UTM and the car's yaw there (the link's heading, else along the stage or the road).</summary>
        void PlanResume()
        {
            if (resume == null || route == null) return;
            var r = resume.Value;
            resumeUtm = Proj.ToUtm(r.Pos);
            var xz = FloatingOrigin.ToWorldXZ(resumeUtm);
            bool guided = true;
            if (r.Heading is double h) resumeYaw = ShareLinks.GridYaw(r.Pos, h);
            else if (!route.Free) resumeYaw = route.SampleAtDistance(route.Nearest(xz, 2000f).S).Yaw;
            else { resumeYaw = roads?.PoseNear(resumeUtm, 60)?.Yaw ?? route.StartPose().Yaw; guided = false; }
            SnapResume(guided ? (double2)CarSim.Forward(resumeYaw) : double2.zero);   // off the road: onto the nearest car road (GameController.StartHere.cs)
        }

        /// <summary>Where the car starts on this visit: the link's <c>at</c>, else the route's start line.</summary>
        RoutePose StartHere()
        {
            if (resume == null) return route.StartPose();
            var xz = FloatingOrigin.ToWorldXZ(resumeUtm);
            return new RoutePose { XZ = xz, Y = world.HeightAtLevel(xz, StartSnap.Level(roads, resumeUtm)), Yaw = resumeYaw };
        }

        /// <summary>SpawnCar (in LoadFromQuery) and ResetToStart: the car to the link's <c>at</c> instead of the start line.</summary>
        void PlaceAtResume()
        {
            if (resume == null || car == null) return;
            var p = StartHere();
            car.ResetTo(p.XZ, p.Yaw);
            var ll = Proj.ToLatLon(resumeUtm);
            string along = route.Free ? "free drive" : FormattableString.Invariant($"{route.Nearest(p.XZ, 2000f).S / 1000f:0.0} km into the stage");
            RallyLog.Info(FormattableString.Invariant($"link: the car starts at {ll.Lat:0.00000},{ll.Lon:0.00000} heading {ShareLinks.TrueHeading(resumeUtm, p.Yaw):0}°, {along}"));
        }

        /// <summary>The state a link carries now: the stored settings always (a friend's saved ones must not win), time and camera unless at their default.</summary>
        ShareLinks.State ShareState(bool withPosition)
        {
            var s = new ShareLinks.State
            {
                Car = Garage.Info(ChosenCar).Id, Tyres = tyres, Weather = weatherMode, Wind = windMode, Aurora = auroraChoice, Manual = !autoShift, Sliding = sliding, Learner = learner,
                Opponents = raceOn ? raceCount : 0, Skill = raceSkill,   // the race (GameController.Opponents.cs)
                Time = Sky != null ? Sky.Choice : (TimeChoice?)null, Camera = Rig != null ? (int)Rig.CurrentMode : (int?)null,
            };
            if (withPosition && car != null && route != null && link.Kind != ShareLinks.Kind.Endless)   // an endless stage cannot start mid-walk (ApplyLinkState)
            {
                var u = FloatingOrigin.ToUtm(car.State.Pos);
                // Still on the stage's own start line: the link without at= says the same.
                if (resume != null || math.distance(car.State.Pos.xz, route.StartPose().XZ) > 25f)
                    s.At = new ShareLinks.Spot(Proj.ToLatLon(u), ShareLinks.TrueHeading(u, car.State.Yaw));
            }
            return s;
        }

        /// <summary>Update, once a second: the address bar to the stage and settings now (replaceState only when it differs; no position).</summary>
        void UpdateAddress()
        {
            if (!linkRead || Time.unscaledTime < nextAddress) return;
            nextAddress = Time.unscaledTime + 1f;
            string current = BrowserDom.UrlParams();
            string want = ShareLinks.Address(current, ShareLinks.Compose(link, ShareState(false), !startHere));   // no link: no stage, never coordinates
            if (want.TrimStart('?') != current.TrimStart('?')) BrowserDom.UrlReplace(want);
        }

        /// <summary>SHARE: the full link with where the car stands to the clipboard, confirmed on the status line.</summary>
        void Share()
        {
            if (gpsOn) { Say("STOP FOLLOWING FIRST: NOT SHARED", 4f); return; }   // GameController.Gps.cs
            // A located start (GameController.StartHere.cs): the stage is free drive where the car stands, never the browser's fix.
            if (hereFix && car == null) { Say("WAIT FOR THE START TO LOAD, THEN SHARE", 2.5f); return; }
            if (world == null) { Say("NOTHING TO SHARE YET: START ENGINE LOADS THE DRIVE", 2.5f); return; }   // GameController.StartChoice.cs
            var l = hereFix ? ShareLinks.Parse(ShareLinks.Drive(Proj.ToLatLon(FloatingOrigin.ToUtm(car.State.Pos)))).Value : link;
            string page = BrowserDom.PageInfo().Split('\t')[0];
            var s = ShareState(true);
            if (session != null && !string.IsNullOrEmpty(session.Code)) s.Room = session.Code;   // in a room: the friend joins it from the link
            string url = page + ShareLinks.Compose(l, s);
            BrowserDom.ClipboardWrite(url);
            if (s.Room != null) Say($"LINK COPIED WITH ROOM {s.Room}: A FRIEND OPENING IT CAN JOIN YOU", 4f); else
            Say(s.At != null ? "LINK COPIED: THIS ROUTE, CAR AND SETTINGS, STARTING WHERE THE CAR STANDS" : "LINK COPIED: THIS ROUTE, CAR AND SETTINGS", 4f);
            RallyLog.Info(hereFix ? "share: link copied (where the car stands)" : "share: " + url);   // a located visit keeps its spot out of the LOG
        }
    }
}
