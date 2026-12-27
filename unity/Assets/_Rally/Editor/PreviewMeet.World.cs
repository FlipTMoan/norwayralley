using System;
using System.IO;
using System.Linq;
using Rally.Core;
using Rally.Presentation;
using Rally.Roads;
using Rally.Traffic;
using Rally.Vehicle;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.LowLevel;

namespace Rally.Editor
{
    /// <summary>
    /// <c>-previewMeet</c> (owner 2026-12-27: "Meeting cars at night have far too blinding lights"): one car coming the other way at 200, 100, 50 and 20 m, a traffic car and a garage car
    /// (an opponent's, a friend's), from the driver's place and the chase camera, on a dry road and a wet one. Start on a straight unlit road at night with <c>&amp;traffic=off&amp;parked=0</c>. meet.txt has each picture's numbers:
    /// the mean brightness of the whole picture, the share burnt out, and the road beside the meeting car against the same picture without it.
    /// </summary>
    public static partial class PreviewShots
    {
        static bool meetShots;
        static TrafficView meetView;
        static TrafficSim meetSim;
        static GameObject meetCar;
        static float meetAhead;
        static readonly System.Text.StringBuilder meetLog = new System.Text.StringBuilder("picture\tmean\tburnt_%\troad_beside\troad_beside_alone\n");
        static float meetAlone = float.NaN;

        /// <summary>The traffic body shown: 0 with a light bar, 2 a hatch with two lamps.</summary>
        static int meetType;
        struct MeetDraw { }

        static void MeetShots(CameraRig rig, float3 car, float2 fwd)
        {
            if (rig != null) rig.enabled = false;
            var roads = (RoadGraph)world.Roads;
            var net = new TrafficNet(); net.Build(roads);
            meetSim = new TrafficSim(net); meetView = new TrafficView { Detailed = W > 1000, Shadows = false };
            var loop = PlayerLoop.GetCurrentPlayerLoop();   // drawn every frame like the game's own traffic
            for (int i = 0; i < loop.subSystemList.Length; i++)
                if (loop.subSystemList[i].type == typeof(UnityEngine.PlayerLoop.PreLateUpdate))
                    loop.subSystemList[i].subSystemList = loop.subSystemList[i].subSystemList.Append(new PlayerLoopSystem { type = typeof(MeetDraw), updateDelegate = () => { if (meetView != null && meetSim.Cars[0].Alive) { meetView.Dark = MeetDark; meetView.Draw(meetSim, cam, Time.timeAsDouble, null); } } }).ToArray();
            PlayerLoop.SetPlayerLoop(loop);
            var kind = CarKind.Volvo240;
            // The road's own line ahead, so a gentle bend does not put the meeting car in the ditch.
            (float2 at, float2 along, float half) Ahead(float d)
            {
                var p = car.xz; var f = fwd; float half = 3f;
                for (float s = 0f; s < d; s += 5f)
                {
                    p += f * math.min(5f, d - s);
                    if (roads.Nearest(FloatingOrigin.ToUtm(p), 12, World.RoadLayer.Any, out var h)) { p = FloatingOrigin.ToWorldXZ(new Utm33(h.Point.x, h.Point.y)); f = math.dot((float2)h.Tangent, f) > 0f ? (float2)h.Tangent : -(float2)h.Tangent; half = h.Half; }
                }
                return (p, f, half);
            }
            void Place(string what, float d)
            {
                meetSim.Clear(); if (meetCar != null) UnityEngine.Object.Destroy(meetCar); meetCar = null; meetAhead = d;
                if (what == "none") return;
                var (at, along, half) = Ahead(d);
                if (what == "traffic") { if (!MeetPut(net, FloatingOrigin.ToUtm(at), -(double2)along)) Debug.Log("PreviewShots meet: no lane there"); return; }
                var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(CarGarageBuilder.PrefabPath(kind));
                meetCar = UnityEngine.Object.Instantiate(prefab);
                foreach (var b in meetCar.GetComponentsInChildren<MonoBehaviour>(true)) b.enabled = false;
                foreach (var l in meetCar.GetComponentsInChildren<Light>(true)) l.enabled = false;
                foreach (var r in meetCar.GetComponentsInChildren<Rigidbody>(true)) r.isKinematic = true;
                var q = at + new float2(-along.y, along.x) * (half * 0.5f);   // its right-hand side is our left
                meetCar.transform.SetPositionAndRotation(new Vector3(q.x, world.HeightAt(q), q.y), Quaternion.LookRotation(new Vector3(-along.x, 0f, -along.y)));
                var lamps = CarLamps.Fit(meetCar, kind, "the pictures"); CarLamps.Plain = W <= 1000;
                MeetLamps(lamps, d);
            }
            foreach (bool wet in new[] { false, true })
            {
                bool w = wet;
                shots.Enqueue(($"skip_meet_{(w ? "wet" : "dry")}", () => Rally.Gameplay.GameController.WetHeld = w ? (0.9f, 0.3f) : (0f, 0f)));
                for (int k = 0; k < 14; k++) shots.Enqueue(($"skip_meet_settle{k}", () => { }));
                foreach (var view in new[] { "seat", "chase" })
                    foreach (int d in new[] { 200, 100, 50, 20 })
                        foreach (var what in new[] { "none", "traffic", "garage" })
                        {
                            string v = view, c = what; int m = d;
                            shots.Enqueue(($"meet_{(w ? "wet" : "dry")}_{v}_{m:000}_{c}", () =>
                            {
                                Place(c, m);
                                Rally.Gameplay.GameController.MeetingHeld = !MeetHigh(m);   // also without the car: the same light of our own
                                float2 right = new float2(fwd.y, -fwd.x); var to = Ahead(60f).at + right * 0f;
                                if (v == "seat") Look(car.xz + fwd * 0.3f - right * 0.35f, 1.15f, to, 0.6f); else Look(car.xz - fwd * 6.5f, 2.4f, to, 0.2f);
                            }));
                        }
            }
            shots.Enqueue(("meet_done", () => { Place("none", 0f); Rally.Gameplay.GameController.MeetingHeld = null; File.WriteAllText(Path.Combine(outDir, "meet.txt"), meetLog.ToString()); }));
        }

        /// <summary>The sim's one car, driving that way at a place.</summary>
        static bool MeetPut(TrafficNet net, Utm33 at, double2 way)
        {
            int lane = -1; float s = 0f; double best = 20;
            for (int i = 0; i < net.Lanes.Count; i++)
            {
                var l = net.Lanes[i];
                if (math.distance(l.Mid, new double2(at.E, at.N)) > l.Length * 0.5f + 30f) continue;
                for (float k = 0f; k <= l.Length; k += 0.5f)
                {
                    l.Pose(k, out var p, out var t); double d = math.distance(p, new double2(at.E, at.N));
                    if (d < best && math.dot(t, way) > 0.8) { best = d; lane = i; s = k; }
                }
            }
            if (lane < 0) return false;
            meetSim.Cars[0] = new TrafficCar { Alive = true, Id = 7, Lane = lane, S = s, Next = -1, Prev = -1, V = 15f, Type = (byte)meetType, High = MeetHigh(meetAhead), Seed = 12345, Paint = VehicleSheet.Paint(VehicleSheet.All[0], 3) };
            return true;
        }

        static void MeetLamps(CarLamps lamps, float d) => lamps.Show(CarLamps.HeadLamp(0f, MeetHigh(d), MeetDark), CarLamps.HeadLamp(0f, MeetHigh(d), MeetDark), false, false, MeetDark, 0f, 0f, true);
        static float MeetDark => WindowLights.Darkness(SceneState.Current.ExposureEv);
        /// <summary>By the game's rule: he and we dip for each other.</summary>
        static bool MeetHigh(float d) => !HeadlightRule.Meets(new float2(0f, d), new float2(0f, 1f), new float2(0f, -1f), false);

        /// <summary>The picture just saved, in numbers (sRGB as it is seen, 0..1).</summary>
        static void MeetMeasure(string name, Texture2D tex)
        {
            if (!meetShots || !name.StartsWith("meet_") || name == "meet_done") return;
            var px = tex.GetPixels32(); double sum = 0; int burnt = 0;
            foreach (var p in px) { float y = (0.2126f * p.r + 0.7152f * p.g + 0.0722f * p.b) / 255f; sum += y; if (y > 0.97f) burnt++; }
            // The road beside the meeting car: its own height in the picture, from a car's width right of the centre line to the edge of our lane.
            float3 c3 = UnityEngine.Object.FindAnyObjectByType<CarController>().transform.position; var f = UnityEngine.Object.FindAnyObjectByType<CarController>().transform.forward; float2 ff = math.normalizesafe(new float2(f.x, f.z)), rr = new float2(ff.y, -ff.x);
            double beside = 0; int n = 0;
            for (float s = 0.6f; s <= 2.6f; s += 0.2f)
                for (float a = -3f; a <= 3f; a += 0.5f)
                {
                    float2 q = c3.xz + ff * (meetAhead + a) + rr * (s + 1.5f - 1.5f); var v = cam.WorldToViewportPoint(new Vector3(q.x, world.HeightAt(q), q.y));
                    int x = (int)(v.x * tex.width), y = (int)(v.y * tex.height); if (v.z < 0 || x < 0 || y < 0 || x >= tex.width || y >= tex.height) continue;
                    var p = px[y * tex.width + x]; beside += (0.2126f * p.r + 0.7152f * p.g + 0.0722f * p.b) / 255f; n++;
                }
            float b = n > 0 ? (float)(beside / n) : float.NaN;
            if (name.EndsWith("_none")) meetAlone = b;
            meetLog.Append(FormattableString.Invariant($"{name}\t{sum / px.Length:0.0000}\t{100.0 * burnt / px.Length:0.000}\t{b:0.0000}\t{meetAlone:0.0000}\n"));
        }
    }
}
