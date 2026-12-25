using System;
using System.Collections.Generic;
using Rally.Actors;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Gameplay
{
    /// <summary>
    /// Farm life (World/Farm, Actors/LivestockLayer; tasks/plan_20261225_farm_life.md; owner 2026-12-25): cows and horses on fenced pastures beside farms, tractors on
    /// some fields in spring, the harvest from late August. Made with the sights; date and weather once a second from the scene's clock, places from the clock itself, so a friends room
    /// sees the same. Debug: <c>&amp;farm=0</c> leaves it out, <c>&amp;farm=cows | horses</c> puts animals on every pasture whatever the date,
    /// <c>&amp;farm=plough | harrow | combine | mow | bale</c> has that work going on on the fields near the car.
    /// </summary>
    public sealed partial class GameController
    {
        FarmLayer farms;
        LivestockLayer livestock;
        readonly Dictionary<long, Paddock> pastures = new Dictionary<long, Paddock>();
        readonly List<int> farmSolids = new List<int>();
        readonly List<FarmLayer.Solid> machinesNear = new List<FarmLayer.Solid>();
        readonly List<(float3 pos, float yaw, bool horse, float size)> animalsNear = new List<(float3, float, bool, float)>();
        string farmTest = "";
        float nextFarmDate, nextFarmSolids;
        DateTime farmDay;

        /// <summary>The link's <c>&amp;farm=</c> ("" without it). Pure, for tests.</summary>
        public static string FarmTest(string query)
        {
            foreach (var part in (query ?? "").TrimStart('?').Split('&'))
                if (part.StartsWith("farm=", StringComparison.Ordinal)) return part.Substring(5).ToLowerInvariant();
            return "";
        }

        void CreateFarms()
        {
            DisposeFarms();
            string query = BrowserDom.UrlParams();
#if UNITY_EDITOR
            if (string.IsNullOrEmpty(query)) query = EditorQuery;   // editor / batch runs (PreviewShots -previewQuery), as Boot
#endif
            farmTest = FarmTest(query);
            if (farmTest == "0") { RallyLog.Info("farms: off (&farm=0)"); return; }
            world.RoadDataAt = p => overlays.TryGetValue(TileKey.At(TileKind.Coarse, p), out var d) ? d.Roads : null;
            livestock = new LivestockLayer(world.Root, RallyLayers.Actors, world.HeightAt);
            farms = new FarmLayer(world.Root, new TileFarmWorld(world)) { Force = Enum.TryParse(farmTest, true, out FarmJob job) ? job : FarmJob.None };
            farms.PastureShown = p => { pastures[p.Id] = p; PutOut(p); };
            farms.PastureGone = id => { pastures.Remove(id); livestock?.Remove(id); };
            farms.Planned = b => scenery?.Invalidate(b);   // no boulders on a field or pasture
            world.FarmedAt = farms.Farmed;
        }

        /// <summary>The herd goes on its pasture when the season has it out.</summary>
        void PutOut(Paddock p)
        {
            bool horses = farmTest == "horses" || farmTest != "cows" && p.Kind == FarmAnimal.Horses;
            var ll = Proj.ToLatLon(new Utm33(p.Centre.x, p.Centre.y));
            float share = farmTest == "cows" || farmTest == "horses" ? 1f : FarmRules.GrazingShare(horses, farmDay, ll.Lat, p.Height, Coastal(p.Centre));
            if (FarmRules.Rand(p.Id, 46) < share) livestock.Add(new Herd(p.Id, p.Corners, horses, p.Count)); else livestock.Remove(p.Id);
        }

        /// <summary>The oceanic coast, as the snow has it (GameController.Settings.cs).</summary>
        static bool Coastal(double2 p) { Bioclimate.At(new Utm33(p.x, p.y), out _, out var s); return s == BioSection.O2 || s == BioSection.O3; }

        void UpdateFarms(float3 cameraPos, float3 carPos)
        {
            if (farms == null || Sky == null) return;
            long t0 = FrameProbe.Start();
            var utc = Sky.Utc;
            bool phone = world.Scheduler.Budget < 1f;
            float share = QualityLadder.AnimalShare(QualityLadder.Current);
            var local = OsloTime.ToLocal(utc);
            if (Time.unscaledTime >= nextFarmDate)
            {
                nextFarmDate = Time.unscaledTime + 1f;
                var day = local.Date;
                var u = FloatingOrigin.ToUtm(cameraPos); var ll = Proj.ToLatLon(u);
                farms.SetScene(new FarmScene { Local = local, Coastal = Coastal(new double2(u.E, u.N)), PrecipMmH = Sky.Weather.PrecipMmH, Snow = snowSeasonTarget, Sun = (float)SunPosition.At(ll.Lat, ll.Lon, utc).Apparent, Phone = phone, Share = share });
                if (day != farmDay) { farmDay = day; foreach (var p in pastures.Values) PutOut(p); }
            }
            float speed = car != null ? math.abs(car.State.Speed) : 0f;
            farms.Update(cameraPos);
            farms.DrawFields(cameraPos, local, Time.deltaTime);
            long t1 = FrameProbe.Start();
            livestock.Update(cameraPos, (utc - BirdEpoch).TotalSeconds, Time.deltaTime, carPos.xz, speed, phone, share, farmDay.Month >= 11 || farmDay.Month <= 3, snowSeasonTarget);
            FrameProbe.Stop(".farms.herds", t1);
            FarmSolids(carPos);
            FrameProbe.Stop("farms.update", t0);
        }

        /// <summary>The animals, machines and bales round the car are solid: boxes that follow them, ten times a second.</summary>
        void FarmSolids(float3 carPos)
        {
            if (world.PropColliders == null || Time.time < nextFarmSolids) return;
            nextFarmSolids = Time.time + 0.1f;
            foreach (int h in farmSolids) world.PropColliders.Release(h);
            farmSolids.Clear(); animalsNear.Clear();
            livestock.Near(carPos.xz, 25f, animalsNear);
            foreach (var a in animalsNear)
            {
                int h = world.PropColliders.Acquire(PropShape.Box, a.pos + new float3(0f, 0.85f * a.size, 0f), quaternion.RotateY(a.yaw), new float3(0.6f, 1.2f, 2.2f) * a.size);
                if (h != 0) farmSolids.Add(h);
            }
            machinesNear.Clear(); farms.Near(carPos.xz, 25f, machinesNear);
            foreach (var m in machinesNear) { int h = world.PropColliders.Acquire(PropShape.Box, m.At, m.Turn, m.Size); if (h != 0) farmSolids.Add(h); }
        }

        void DisposeFarms()
        {
            farms?.Dispose(); farms = null;
            livestock?.Dispose(); livestock = null;
            if (world?.PropColliders != null) foreach (int h in farmSolids) world.PropColliders.Release(h);
            farmSolids.Clear(); pastures.Clear();
            if (world != null) world.FarmedAt = null;
        }

        /// <summary>The farm layers (review shots, surveys); null when off.</summary>
        public FarmLayer Farms => farms;
        public LivestockLayer Livestock => livestock;
    }
}
