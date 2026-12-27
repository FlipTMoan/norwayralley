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
    /// With <c>-previewRoadSand</c> the pair is without and with the sand and dirt (GameController.RoadSand) instead, a fifth number is how many days ago it snowed.
    /// 1600 × 900. The car is out of the picture. With <c>-previewRoadLookBench</c> each pair is also timed: whole frames of both looks by turns, waited for on
    /// the GPU (the medians in the log, "roadlook bench"); only worth something while nothing else uses the graphics card.
    /// </summary>
    public static partial class PreviewShots
    {
        static string roadLookSpec;

        static void RoadLookShots(CameraRig rig)
        {
            rt = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            bool sand = Array.IndexOf(Environment.GetCommandLineArgs(), "-previewRoadSand") >= 0;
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
                float? snowed = v.Length > 4 ? float.Parse(v[4], inv) : null;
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
                        if (sand) GameController.RoadSand = look; else GameController.RoadLook = look;
                        GameController.SnowedHeld = snowed;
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
                    if (Array.IndexOf(Environment.GetCommandLineArgs(), "-previewRoadLookBench") >= 0)
                        shots.Enqueue(("skip", () => { Aim(true); TimeBothLooks($"{cond}_{part[0]}"); }));
                }
            }
        }

        /// <summary>A picture that came out black: drawn again at once, and the log says whether that was enough.</summary>
        static void RenderBlackAgain(Texture2D tex)
        {
            bool Black() { foreach (var c in tex.GetPixels32()) if (c.r + c.g + c.b > 0) return false; return true; }
            for (int k = 0; k < 3 && Black(); k++)
            {
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                tex.Apply();
                Debug.Log($"roadlook: a black picture drawn again ({k + 1}): {(Black() ? "black still" : "fine")}, look {GameController.RoadLook}");
            }
        }

        static void TimeBothLooks(string name)
        {
            const int Pairs = 40, Frames = 4;
            var one = new Texture2D(1, 1, TextureFormat.RGB24, false);
            var ms = new[] { new System.Collections.Generic.List<double>(), new System.Collections.Generic.List<double>() };
            var look = Shader.GetGlobalVector("_RoadLook");
            var was = RenderTexture.active;
            cam.targetTexture = rt;
            for (int k = 0; k < 2 * Pairs + 4; k++)
            {
                int on = (k & 3) == 1 || (k & 3) == 2 ? 1 : 0;   // old, new, new, old
                Shader.SetGlobalVector("_RoadLook", new Vector4(on, look.y, 0, 0));
                var w = System.Diagnostics.Stopwatch.StartNew();
                for (int f = 0; f < Frames; f++) cam.Render();
                RenderTexture.active = rt;
                one.ReadPixels(new Rect(0, 0, 1, 1), 0, 0);   // waits until the card has drawn them
                if (k >= 4) ms[on].Add(w.Elapsed.TotalMilliseconds / Frames);
            }
            RenderTexture.active = was;
            UnityEngine.Object.DestroyImmediate(one);
            foreach (var l in ms) l.Sort();
            double a = ms[0][Pairs / 2], b = ms[1][Pairs / 2];
            Debug.Log(FormattableString.Invariant($"roadlook bench: {name} before {a:0.00} ms after {b:0.00} ms ({(b / a - 1) * 100:+0.0;-0.0} %)"));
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
