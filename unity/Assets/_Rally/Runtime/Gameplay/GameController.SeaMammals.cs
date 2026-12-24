using System;
using System.Collections.Generic;
using System.Globalization;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Gameplay
{
    /// <summary>
    /// Whales and seals along the coast (World/SeaMammals, tasks/plan_20261223_sea_mammals_and_names.md; owner 2026-12-23: "Also add whales, and orcas
    /// etc"). Scenery only, on the scene's clock (a room shares it). Debug: <c>&amp;whales=0</c> leaves the layer out, <c>&amp;whales=N</c> multiplies the rates, <c>&amp;whales=review</c> puts a group of every kind near by.
    /// </summary>
    public sealed partial class GameController
    {
        SeaMammalLayer seaMammals;
        float nextSeaScene, seaActivity, nextSeaLog = 60f;
        int seaLanes = -1;
        Vector2 seaBlow;

        /// <summary>The link's <c>&amp;whales=</c>: 0 off, N (0.1–100) times the rates; 1 without it. Pure, for tests.</summary>
        public static float WhaleDensity(string query)
        {
            foreach (var part in (query ?? "").TrimStart('?').Split('&'))
                if (part.StartsWith("whales=", StringComparison.Ordinal) && float.TryParse(part.Substring(7), NumberStyles.Float, CultureInfo.InvariantCulture, out float n))
                    return !(n > 0f) ? 0f : math.clamp(n, 0.1f, 100f);
            return 1f;
        }

        void CreateSeaMammals()
        {
            DisposeSeaMammals();
            string query = BrowserDom.UrlParams();
#if UNITY_EDITOR
            if (string.IsNullOrEmpty(query)) query = EditorQuery;   // editor / batch runs (PreviewShots -previewQuery), as Boot
#endif
            float density = WhaleDensity(query);
            if (density <= 0f) { RallyLog.Info("sea mammals: off (&whales=0)"); return; }
            seaMammals = new SeaMammalLayer(new SeaMammalWorld(this)) { Density = density, Review = (query ?? "").Contains("whales=review") };
            seaLanes = -1;
        }

        void UpdateSeaMammals(float3 cameraPos)
        {
            if (seaMammals == null || Sky == null) return;
            long t0 = FrameProbe.Start();
            var utc = Sky.Utc;
            var local = OsloTime.ToLocal(utc);
            var eye = FloatingOrigin.ToUtm(cameraPos);
            if (UnityEngine.Time.unscaledTime >= nextSeaScene)
            {
                nextSeaScene = UnityEngine.Time.unscaledTime + 1f;
                var w = Sky.Weather;
                seaActivity = SeaMammalRules.Activity(w.WindMs, (float)Sky.State.Sun.Apparent);
                float to = math.radians(w.WindFromDeg + 180f);
                seaBlow = new Vector2(math.sin(to), math.cos(to)) * math.min(w.WindMs, 12f);
                seaMammals.Low = (world != null && world.Scheduler.Budget < 1f) || !QualityLadder.IsOn(QualityFeature.FullBirds);
                int lanes = boats != null ? boats.FerryLaneCount : 0;
                if (lanes != seaLanes) { seaLanes = lanes; seaMammals.Replan(); }
                if (seaMammals.Groups + seaMammals.HauledGroups > 0 && UnityEngine.Time.unscaledTime >= nextSeaLog)
                {
                    nextSeaLog = UnityEngine.Time.unscaledTime + 60f;
                    RallyLog.Info($"sea mammals: {seaMammals.Describe()}");
                }
            }
            double sec = (utc - TroutEpoch).TotalSeconds;
            seaMammals.Update(eye, sec, local);
            seaMammals.Draw(cameraPos, seaActivity, Shader.GetGlobalVector(WindId).z, seaBlow);
            FrameProbe.Stop("seamammals.update", t0);
        }

        void DisposeSeaMammals() { seaMammals?.Dispose(); seaMammals = null; }

        /// <summary>The sea mammals (review shots); null when off.</summary>
        public SeaMammalLayer SeaMammals => seaMammals;

        /// <summary>The debug window's line.</summary>
        string SeaMammalDebug() => seaMammals == null || seaMammals.Groups + seaMammals.HauledGroups == 0 ? "" : FormattableString.Invariant($"sea mammals: {seaMammals.Describe()}; {seaMammals.DrawnLast} drawn, activity {seaActivity * 100:0} %\n");

        /// <summary>The sea as the game knows it: the far heights (every player's the same), the loaded tiles near by, ferry lines, harbours, bridges and boats.</summary>
        sealed class SeaMammalWorld : ISeaMammalWorld
        {
            readonly GameController g;
            readonly List<Harbour> near = new List<Harbour>();
            public SeaMammalWorld(GameController game) { g = game; }

            public int Sea(Utm33 p)
            {
                float h = g.world.Far != null ? g.world.Far.HeightAt(p.E, p.N) : float.NaN;
                if (float.IsNaN(h)) { h = Ground(p); if (float.IsNaN(h)) return -1; return h < 0.1f ? 1 : 0; }
                return h < ShipTraffic.SeaBelowM ? 1 : 0;
            }

            public float Ground(Utm33 p) => g.world.IsLoaded(FloatingOrigin.ToWorldXZ(p)) ? g.world.BaseHeightAt(p) : float.NaN;

            public bool Lane(Utm33 p, float clear)
            {
                if (g.boats != null && g.boats.NearFerry(p, clear)) return true;
                if (harbourTable == null) return false;
                near.Clear();
                harbourTable.Near(p, clear + 1500.0, near);
                foreach (var h in near)
                {
                    double dx = h.Centre.E - p.E, dy = h.Centre.N - p.N, r = h.Radius + clear;
                    if (dx * dx + dy * dy < r * r) return true;
                }
                return false;
            }

            public bool Blocked(Utm33 p)
            {
                for (int k = 0; k < 4; k++)
                    if (Ground(new Utm33(p.E + (k == 0 ? 25 : k == 1 ? -25 : 0), p.N + (k == 2 ? 25 : k == 3 ? -25 : 0))) >= 0.1f) return true;
                if (Rally.World.Water.InLakeOrRiver(g.world.WaterAround(p), p)) return true;
                if (g.world.Roads != null && g.world.Roads.Nearest(p, SeaMammalRules.BridgeClearM, World.RoadLayer.Deck, out _)) return true;
                if (g.ships != null && g.ships.VesselNear(p, SeaMammalRules.BoatClearM)) return true;
                if (g.boats == null || g.Sky == null) return false;
                double sec = (g.Sky.Utc - BoatEpoch).TotalSeconds;
                foreach (var c in g.boats.Courses)
                {
                    BoatPlacement.Pose(c, sec, out var at, out _);
                    if (math.distancesq(new double2(at.E, at.N), new double2(p.E, p.N)) < SeaMammalRules.BoatClearM * SeaMammalRules.BoatClearM) return true;
                }
                return false;
            }

            public bool Built(Utm33 p, float radius)
            {
                if (g.world.Roads != null && g.world.Roads.AnyNear(p, radius)) return true;
                var houses = g.world.BuildingsAt(p);
                if (houses != null) foreach (var b in houses.Boxes) if (math.distancesq(b.Centre, new double2(p.E, p.N)) < radius * radius) return true;
                return false;
            }
        }
    }
}
