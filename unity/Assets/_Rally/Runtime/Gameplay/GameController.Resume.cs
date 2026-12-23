using System;
using Rally.Core;
using Rally.Geo;
using Rally.Vehicle;
using UnityEngine;

namespace Rally.Gameplay
{
    /// <summary>
    /// Carry on after a phone browser dropped the tab (owner 2026-12-16, tasks/plan_20261216_resume.md). A backgrounded tab's
    /// memory may be discarded by the phone; coming back reloads the page. While racing or paused, a <see cref="ResumeSnapshot"/>
    /// is saved every few seconds and when the page is hidden (the template sends <c>{ev:'hide'}</c>); a reload of the same page
    /// within 30 min loads that stage with the car where it stood, paused on the start screen with the clock where it was.
    /// Not for a located start (its spot is the player's own, never stored) nor an endless stage (it cannot start mid-walk).
    /// </summary>
    public sealed partial class GameController
    {
        const string ResumeKey = "rally.resume";
        const float ResumeSaveEvery = 3f;
        float nextResumeSave;
        bool resumeStored = true;   // clear a leftover at the first check
        ResumeSnapshot resumed;

        static string BuildId() => Application.version + "/" + Application.buildGUID;

        /// <summary>Boot: the query of a fresh snapshot of this page instead of the address bar's (debug flags kept).</summary>
        string ResumeQuery(string query)
        {
            var s = ResumeSnapshot.Decode(BrowserDom.LocalGet(ResumeKey));
            if (s == null) return query;
            if (!s.Fresh((long)NowMs(), BuildId())) { RallyLog.Info("resume: the saved drive is too old or from another build, starting as usual"); return query; }
            if (!s.Matches(query)) { RallyLog.Info("resume: another link was opened, the saved drive is not used"); return query; }
            resumed = s;
            RallyLog.Info(FormattableString.Invariant($"resume: carrying on the drive saved {((long)NowMs() - s.savedAt) / 1000} s ago, clock {s.stageTime:0.0} s"));
            return ShareLinks.Address(query, s.query);
        }

        /// <summary>Boot, after the stage loaded: paused where the car stood, clock and damage back, a guest back in its room.</summary>
        void ApplyResume()
        {
            var s = resumed; resumed = null;
            if (s == null || car == null || flow.Phase != Phase.Intro) return;
            flow.Resume(s.stageTime, s.penaltyTime);
            if (s.damage != null && s.damage.Length == 14) car.State.Damage = DamageFrom(s.damage);
            if (!string.IsNullOrEmpty(s.room) && session == null) JoinRoom(s.room);
            if (session != null && session.IsHost && !session.Closed) session.SendRoute(RoomRoute());   // our own room, taken up again
            Say("RESUMED WHERE YOU LEFT OFF: START ENGINE TO DRIVE ON", 8f);
        }

        /// <summary>Update: the snapshot every few seconds while there is a drive to carry on, else cleared once.</summary>
        void ResumeTick()
        {
            if (Time.unscaledTime < nextResumeSave) return;
            nextResumeSave = Time.unscaledTime + ResumeSaveEvery;
            try { SaveResume(); }
            catch (Exception e) { RallyLog.Warn("resume: saving the drive failed: " + e.Message); }
        }

        /// <summary>Also on the template's <c>hide</c> (visibilitychange→hidden, pagehide): the last moment before a phone may drop the tab.</summary>
        void SaveResume()
        {
            bool drive = car != null && linkRead && !startHere && !hereFix && link.Kind != ShareLinks.Kind.Endless
                         && (flow.Phase == Phase.Racing || (flow.Phase == Phase.Intro && flow.Paused));
            if (!drive)
            {
                if (resumeStored && resumed == null) { BrowserDom.LocalSet(ResumeKey, ""); resumeStored = false; }
                return;
            }
            var st = ShareState(true);
            var u = FloatingOrigin.ToUtm(car.State.Pos);
            if (st.At == null) st.At = new ShareLinks.Spot(Proj.ToLatLon(u), ShareLinks.TrueHeading(u, car.State.Yaw));   // near the line too: the clock runs
            var s = new ResumeSnapshot
            {
                savedAt = (long)NowMs(), build = BuildId(), address = BrowserDom.UrlParams() ?? "",
                query = ShareLinks.Compose(link, st), stageTime = flow.StageTime, penaltyTime = flow.PenaltyTime,
                racing = flow.Phase == Phase.Racing, damage = DamageTo(car.State.Damage),
                room = session != null && !session.Closed && !session.IsHost ? session.Code ?? "" : "",
            };
            BrowserDom.LocalSet(ResumeKey, s.Encode());
            if (!resumeStored) RallyLog.Info("resume: the drive is saved for a reload (every 3 s and when the page is hidden)");
            resumeStored = true;
        }

        static float[] DamageTo(CarDamage d) => new[]
        {
            d.Engine, d.Steering, d.SteeringPull, d.SuspensionFL, d.SuspensionFR, d.SuspensionRL, d.SuspensionRR,
            d.Radiator, d.Body, d.Windscreen, d.LightsL, d.LightsR, d.Flats, d.Wrecked ? 1f : 0f,
        };

        static CarDamage DamageFrom(float[] a) => new CarDamage
        {
            Engine = a[0], Steering = a[1], SteeringPull = a[2], SuspensionFL = a[3], SuspensionFR = a[4], SuspensionRL = a[5], SuspensionRR = a[6],
            Radiator = a[7], Body = a[8], Windscreen = a[9], LightsL = a[10], LightsR = a[11], Flats = (int)a[12], Wrecked = a[13] > 0.5f,
        };
    }
}
