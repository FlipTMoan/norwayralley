using System;
using Rally.Core;
using Rally.Gameplay;
using Rally.Presentation;
using Rally.Vehicle;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Editor
{
    /// <summary>
    /// <c>-previewRoadLook "NAME=TIME,WEATHER,FILM,PUDDLES[:POSE,POSE];…"</c> with <c>-previewPoses</c> (PreviewShots.Run -previewLive): every pose (or the ones
    /// named) in each condition, twice at the same moment: Rally/Road's plain look (NAME_POSE_before, GameController.RoadLook off) and the look of
    /// 2026-12-26 (NAME_POSE_after). TIME as the TIME menu (2026-07-10T13:00), WEATHER as &amp;w=, FILM and PUDDLES 0..1 (GameController.WetHeld).
    /// 1600 × 900. The car is out of the picture.
    /// </summary>
    public static partial class PreviewShots
    {
        static string roadLookSpec;

        static void RoadLookShots(CameraRig rig)
        {
            rt = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var car = UnityEngine.Object.FindAnyObjectByType<CarController>();
            foreach (var spec in roadLookSpec.Split(';'))
            {
                int eq = spec.IndexOf('=');
                string cond = spec.Substring(0, eq), only = null, val = spec.Substring(eq + 1);
                int colon = val.LastIndexOf(':');
                if (colon > val.IndexOf(',')) { only = val.Substring(colon + 1); val = val.Substring(0, colon); }
                var v = val.Split(',');
                var time = TimeChoice.Parse(v[0]).Value;
                var weather = WeatherChoice.Parse(v[1]).Value;
                float film = float.Parse(v[2], inv), puddles = float.Parse(v[3], inv);
                bool first = true;
                foreach (var pose in poseSpec.Split(';'))
                {
                    var part = pose.Split('|');
                    if (part.Length != 3 || only != null && Array.IndexOf(only.Split(','), part[0]) < 0) continue;
                    float2 from = PoseAt(part[1], out float upFrom), to = PoseAt(part[2], out float upTo);
                    void Aim(bool look)
                    {
                        if (rig != null) rig.enabled = false;
                        foreach (var r in car.GetComponentsInChildren<Renderer>()) r.enabled = false;
                        GameController.RoadLook = look;
                        Look(from, upFrom, to, upTo);
                    }
                    for (int k = 0; k < (first ? 16 : 3); k++)   // the light and the wet ease in; the ground streams to the camera
                    {
                        bool start = first && k == 0;
                        shots.Enqueue(("skip", () => { if (start) { game.Sky.WeatherMode = weather; game.Sky.Choose(time); } GameController.WetHeld = (film, puddles); Aim(true); }));
                    }
                    first = false;
                    shots.Enqueue(($"{cond}_{part[0]}_before", () => Aim(false)));
                    shots.Enqueue(($"{cond}_{part[0]}_after", () => Aim(true)));
                }
            }
        }

        static float2 PoseAt(string latLon, out float up)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var v = latLon.Split(',');
            up = v.Length > 2 ? float.Parse(v[2], inv) : 0f;
            return FloatingOrigin.ToWorldXZ(Proj.ToUtm(new LatLon(double.Parse(v[0], inv), double.Parse(v[1], inv))));
        }
    }
}
