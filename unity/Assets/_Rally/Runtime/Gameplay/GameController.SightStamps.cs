using System;
using System.Globalization;
using Rally.Core;
using Rally.Geo;
using Rally.Vehicle;
using UnityEngine;

namespace Rally.Gameplay
{
    /// <summary>50 SIGHTS while driving: once a second, is the car within sight of one without a stamp (<see cref="SightStamps"/>)?</summary>
    public sealed partial class GameController
    {
        SightStamps sightStamps;
        bool sightsAsked;
        float nextSight;

        void UpdateSightStamps()
        {
            if (car == null || (flow.Phase != Phase.Racing && flow.Phase != Phase.Finished) || Time.unscaledTime < nextSight) return;
            nextSight = Time.unscaledTime + 1f;
            if (!sightsAsked) { sightsAsked = true; LoadSights(); }
            string seen = sightStamps?.Pass(Proj.ToLatLon(FloatingOrigin.ToUtm(car.State.Pos)), DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Garage.Info(car.Kind).Name);
            if (seen == null) return;
            BrowserDom.LocalSet(SightStamps.StorageKey, sightStamps.Stored());
            Say($"SIGHT SEEN: {seen.ToUpperInvariant()} · {sightStamps.Count} OF {sightStamps.Sights.Count}", 5f);
            RallyLog.Info($"sights: {seen} seen, {sightStamps.Count} of {sightStamps.Sights.Count}");
        }

        async void LoadSights()
        {
            try { sightStamps = new SightStamps(await PageText("sights.json"), BrowserDom.LocalGet(SightStamps.StorageKey)); }
            catch (Exception e) { RallyLog.Warn("sights: the list did not load, no stamps on this visit: " + e.Message); }
        }
    }
}
