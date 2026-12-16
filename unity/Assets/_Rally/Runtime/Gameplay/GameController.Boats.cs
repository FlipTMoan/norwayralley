using System;
using System.Threading.Tasks;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Gameplay
{
    /// <summary>
    /// Boats (World/Boats, tasks/plan_20261216_boats.md): marinas and harbours with their boats for the season, sailboats on the sea
    /// in nice weather, rowing boats and canoes on large lakes when calm. Scenery only. Made with the sights, updated and drawn
    /// around the camera; the scene's date, latitude and coast come from the winter look (UpdateWinter), the wind and rain from the
    /// sky's weather, the clock for boats under way from the scene clock (a friends room shares it). Ferry lines (NVDB 770 in the
    /// bundle's global file) are kept clear. Debug: <c>&amp;boats=0</c> leaves the layer out (frame-time A/B in one build).
    /// </summary>
    public sealed partial class GameController
    {
        BoatLayer boats;
        TileSightWorld boatSights;
        static HarbourTable harbourTable;
        float nextBoatScene;
        static readonly DateTime BoatEpoch = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        void CreateBoats()
        {
            DisposeBoats();
            if (("&" + BrowserDom.UrlParams().TrimStart('?') + "&").Contains("&boats=0&")) { RallyLog.Info("boats: off (&boats=0)"); return; }
            harbourTable ??= HarbourTable.Load();
            boatSights = new TileSightWorld(world, signs, lights);
            boats = new BoatLayer(harbourTable, new TileBoatWorld(world, boatSights));
            RallyLog.Info($"boats: {harbourTable.All.Count} harbours in the table");
            foreach (var lane in SeaFerries.Lanes()) boats.AddFerryLane(lane);   // the international ferries' lanes (Core/SeaFerries)
            _ = LoadFerryLanes(boats);
        }

        async Task LoadFerryLanes(BoatLayer layer)
        {
            try
            {
                var objs = bundle != null ? await bundle.GlobalNvdbObjects(770) : null;
                if (objs == null || layer != boats) return;
                foreach (var o in objs)
                    foreach (var part in NvdbSource.WktParts(o.Obj("geometri")?.Str("wkt"))) layer.AddFerryLane(part);
                RallyLog.Info($"boats: {layer.FerryLaneCount} ferry line parts kept clear (NVDB 770)");
            }
            catch (Exception e) { RallyLog.Info($"boats: ferry lines unavailable ({e.Message})"); }
        }

        void UpdateBoats(float3 cameraPos)
        {
            if (boats == null || Sky == null) return;
            long t0 = FrameProbe.Start();
            var utc = Sky.Utc;
            if (UnityEngine.Time.unscaledTime >= nextBoatScene && winterDate != default)
            {
                nextBoatScene = UnityEngine.Time.unscaledTime + 1f;
                boats.SetScene(winterDate, winterLat, winterCoast, Sky.Weather, OsloTime.ToLocal(utc).Hour);
            }
            double sec = (utc - BoatEpoch).TotalSeconds;
            boats.Update(FloatingOrigin.ToUtm(cameraPos), sec);
            boats.Draw(cameraPos, sec);
            FrameProbe.Stop("boats.update", t0);
        }

        void DisposeBoats() { boats?.Dispose(); boats = null; boatSights?.Dispose(); boatSights = null; }

        /// <summary>The boats layer (review shots, surveys); null when off.</summary>
        public BoatLayer Boats => boats;
    }
}
