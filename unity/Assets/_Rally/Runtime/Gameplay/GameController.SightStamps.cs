using System;
using System.Globalization;
using Rally.Core;
using Rally.Geo;
using Rally.Vehicle;
using UnityEngine;

namespace Rally.Gameplay
{
    /// <summary>SIGHTS and BIRD SITES while driving: once a second, is the car within sight of one without a stamp (<see cref="SightStamps"/>)?</summary>
    public sealed partial class GameController
    {
        SightStamps sightStamps, birdSiteStamps;
        bool sightsAsked;
        float nextSight;

        void UpdateSightStamps()
        {
            // Behind the loading screen, after START: the first look at the local date (the browser's time zone) took 100–150 ms in the drive's second second (2027-01-01).
            if (!sightsAsked && world != null && flow.Phase == Phase.Loading) { sightsAsked = true; LoadSights(); _ = DateTime.Now; }
            if (car == null || (flow.Phase != Phase.Racing && flow.Phase != Phase.Finished) || Time.unscaledTime < nextSight) return;
            nextSight = Time.unscaledTime + 1f;
            if (!sightsAsked) { sightsAsked = true; LoadSights(); }
            var at = Proj.ToLatLon(FloatingOrigin.ToUtm(car.State.Pos));
            Stamp(sightStamps, SightStamps.StorageKey, "SIGHT SEEN", at);
            Stamp(birdSiteStamps, SightStamps.BirdSitesKey, "BIRD SITE", at);
        }

        void Stamp(SightStamps stamps, string key, string what, LatLon at)
        {
            string seen = stamps?.Pass(at, DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Garage.Info(car.Kind).Name);
            if (seen == null) return;
            BrowserDom.LocalSet(key, stamps.Stored());
            Say($"{what}: {seen.ToUpperInvariant()} · {stamps.Count} OF {stamps.Sights.Count}", 5f);
            RallyLog.Info($"sights: {seen} seen, {stamps.Count} of {stamps.Sights.Count}");
        }

        async void LoadSights()
        {
            try { sightStamps = new SightStamps(await PageText("sights.json"), BrowserDom.LocalGet(SightStamps.StorageKey)); }
            catch (Exception e) { RallyLog.Warn("sights: the list did not load, no stamps on this visit: " + e.Message); }
            try { birdSiteStamps = new SightStamps(await PageText("birdsites.json"), BrowserDom.LocalGet(SightStamps.BirdSitesKey)); }
            catch (Exception e) { RallyLog.Warn("sights: the bird sites did not load, no stamps on this visit: " + e.Message); }
        }
    }
}
