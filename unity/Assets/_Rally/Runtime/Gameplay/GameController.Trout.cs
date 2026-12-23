using System;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Gameplay
{
    /// <summary>
    /// Trout on the lakes (World/Trout, tasks/plan_20261223_wind_and_trout.md; owner 2026-12-23): now and then a rise with its rings, more
    /// rarely a leap, on lakes inland that are free of ice; most at dusk and dawn in calm weather. Scenery only, on the scene's clock (a room
    /// shares it). Debug: <c>&amp;trout=0</c> leaves the layer out.
    /// </summary>
    public sealed partial class GameController
    {
        TroutLayer trout;
        float troutActivity, nextTroutScene;
        static readonly DateTime TroutEpoch = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        void CreateTrout()
        {
            DisposeTrout();
            if (("&" + BrowserDom.UrlParams().TrimStart('?') + "&").Contains("&trout=0&")) { RallyLog.Info("trout: off (&trout=0)"); return; }
            trout = new TroutLayer(TroutWater);
        }

        /// <summary>Open water of a lake with room for a fish: not the sea or a river, a brackish lake or one under ice.</summary>
        (bool lake, float surface) TroutWater(Utm33 p)
        {
            if (world == null || !world.IsLoaded(FloatingOrigin.ToWorldXZ(p)) || world.FrozenLake(p, out _)) return (false, 0f);
            if (!Water.FrozenLakeAt(world.WaterAround(p), p, 30f, out float level)) return (false, 0f);   // any lake that could freeze, from 30 m up: inland
            return (level - world.BaseHeightAt(p) >= 0.3f && world.WaterAt(FloatingOrigin.ToWorldXZ(p)).Depth > 0.3f, level);
        }

        void UpdateTrout(float3 cameraPos)
        {
            if (trout == null || Sky == null) return;
            long t0 = FrameProbe.Start();
            var utc = Sky.Utc;
            if (UnityEngine.Time.unscaledTime >= nextTroutScene)
            {
                nextTroutScene = UnityEngine.Time.unscaledTime + 1f;
                // The mean wind, not the lull of the moment: the same for everyone at the lake.
                troutActivity = TroutRules.Activity(Sky.Weather, (float)Sky.State.Sun.Apparent, Sky.Weather.WindMs, OsloTime.ToLocal(utc));
            }
            bool low = !QualityLadder.IsOn(QualityFeature.WaterMirror);
            double sec = (utc - TroutEpoch).TotalSeconds;
            trout.Update(FloatingOrigin.ToUtm(cameraPos), sec, troutActivity, low);
            trout.Draw(cameraPos, sec, low);
            FrameProbe.Stop("trout.update", t0);
        }

        void DisposeTrout() { trout?.Dispose(); trout = null; }

        /// <summary>The debug window's line.</summary>
        string TroutDebug() => trout == null ? "" : FormattableString.Invariant($"trout: activity {troutActivity * 100:0} %, {trout.Rises} rises and {trout.Leaps} leaps so far\n");

        /// <summary>The trout layer (review shots); null when off.</summary>
        public TroutLayer Trout => trout;
    }
}
