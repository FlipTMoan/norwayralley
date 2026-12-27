using Rally.Core;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Rally.Gameplay
{
    /// <summary>
    /// VIEW (owner 2026-12-24): standing in the parking bay of a lookout (<see cref="NatureSites.Views"/>) with no stage clock running, a VIEW button
    /// and the I key show; the camera glides out over the edge for <see cref="GlideSeconds"/> and comes back. Sites one would have to walk to are
    /// cut to through a short fade once their ground is in. Any key, tap or gamepad button returns at once. Debug: <c>&amp;view=NAME</c>
    /// offers that view wherever the car stands.
    /// </summary>
    public sealed partial class GameController
    {
        public const float GlideSeconds = 11f, FadeSeconds = 0.45f, GroundWaitSeconds = 8f;
        /// <summary>The car stands (m/s).</summary>
        public const float ViewStill = 0.6f;

        ViewSpec viewOffered, viewing;
        float viewHome;   // s left to wait for the car's own ground after a far view
        float viewAt, viewFade, viewWait, nextViewCheck, viewFov;
        Vector3 viewFromPos; Quaternion viewFromRot;
        int viewOpenedFrame;

        /// <summary>The view being shown (tests, review shots), or null.</summary>
        public ViewSpec Viewing => viewing;
        /// <summary>What the world is streamed round while a far view is shown; else the car.</summary>
        float3 StreamFocus(float3 carPos) => viewing != null && viewing.Far ? ViewWorld(viewing.From) : carPos;

        static Vector3 ViewWorld(double3 p) => FloatingOrigin.ToWorld(Proj.ToUtm(new LatLon(p.x, p.y)), (float)p.z);

        /// <summary>The view whose bay the car stands in (the nearest), if it may be shown now.</summary>
        public static ViewSpec ViewFor(Utm33 car, float speed, bool clockRuns)
        {
            if (clockRuns || math.abs(speed) > ViewStill) return null;
            ViewSpec best = null; double bestD = double.MaxValue;
            foreach (var v in NatureSites.Views)
            {
                var a = v.At;
                double d = math.distance(new double2(a.E, a.N), new double2(car.E, car.N));
                if (d <= v.Radius && d < bestD) { best = v; bestD = d; }
            }
            return best;
        }

        bool ClockRuns => stage != null && (flow.Phase == Phase.Racing || flow.Phase == Phase.Countdown);

        /// <summary>HandleKeys: I opens the offered view; while one is shown every key returns (and does nothing else).</summary>
        bool ViewKeys()
        {
            var kb = Keyboard.current;
            if (viewing == null)
            {
                if (viewOffered != null && kb != null && kb.iKey.wasPressedThisFrame && (Hud == null || (!Hud.IsTyping && !Hud.HelpVisible && !Hud.SettingsVisible && !Hud.TimeVisible && !Hud.TeamVisible && !Hud.AskVisible))) { StartView(); return true; }
                return false;
            }
            if (Time.frameCount == viewOpenedFrame) return true;
            var gp = Gamepad.current; var ts = Touchscreen.current; var mouse = Mouse.current;
            if (kb != null && kb.anyKey.wasPressedThisFrame || mouse != null && mouse.leftButton.wasPressedThisFrame || ts != null && ts.primaryTouch.press.wasPressedThisFrame
                || gp != null && (gp.buttonSouth.wasPressedThisFrame || gp.buttonEast.wasPressedThisFrame || gp.startButton.wasPressedThisFrame || gp.rightTrigger.wasPressedThisFrame || gp.leftTrigger.wasPressedThisFrame))
                EndView();
            return true;
        }

        void StartView()
        {
            if (viewing != null || viewHome > 0f || viewOffered == null || MainCamera == null || car == null) return;
            viewing = viewOffered;
            viewAt = 0f; viewWait = 0f; viewFade = 0f; viewOpenedFrame = Time.frameCount;
            viewFromPos = MainCamera.transform.position; viewFromRot = MainCamera.transform.rotation; viewFov = MainCamera.fieldOfView;
            if (Rig != null) Rig.enabled = false;
            car.Frozen = true;
            Rally.Core.TouchInput.Release();
            Hud?.SetView(null); Hud?.SetViewing(true, viewing.Name);
            RallyLog.Info($"view: {viewing.Name}{(viewing.Far ? " (far)" : "")}");
        }

        /// <summary>Back to the car at once; after a far view black and the car held until the ground under it is in again (the world had moved to the view).</summary>
        void EndView()
        {
            if (viewing == null) return;
            bool far = viewing.Far;
            viewing = null;
            viewHome = far ? GroundWaitSeconds * 2f : 0f;
            if (Rig != null) Rig.enabled = true;
            if (MainCamera != null) { MainCamera.transform.SetPositionAndRotation(viewFromPos, viewFromRot); MainCamera.fieldOfView = viewFov; }
            if (car != null) car.Frozen = far || flow.Phase != Phase.Racing;
            Hud?.SetViewing(false, null);
            if (far) Hud?.SetViewFade(1f);
            nextViewCheck = Time.unscaledTime + 1f;
        }

        /// <summary>Every frame, after the car and the rig: offers the view of the bay the car stands in, or moves the camera along the one shown.</summary>
        void UpdateView()
        {
            if (viewHome > 0f && car != null)
            {
                viewHome -= Mathf.Min(Time.unscaledDeltaTime, 0.1f);
                if (viewHome > 0f && !world.IsLoaded(((float3)car.transform.position).xz)) return;
                viewHome = 0f;
                car.Frozen = flow.Phase != Phase.Racing;
                viewFade = 1f;
            }
            if (viewing == null && viewFade > 0f) { viewFade = Mathf.MoveTowards(viewFade, 0f, Time.unscaledDeltaTime / FadeSeconds); Hud?.SetViewFade(viewFade); }
            if (viewing == null)
            {
                if (Time.unscaledTime < nextViewCheck) return;
                nextViewCheck = Time.unscaledTime + 0.4f;
                var v = car == null || gpsOn || nature == null || flow.Phase != Phase.Racing ? null : ViewFor(FloatingOrigin.ToUtm((float3)car.transform.position), car.State.Speed, ClockRuns) ?? DebugView();
                if (v == viewOffered) return;
                viewOffered = v;
                Hud?.SetView(v?.Name);
                return;
            }
            if (viewHeld) return;
            if (car == null || MainCamera == null || ClockRuns) { EndView(); return; }
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            bool far = viewing.Far;
            var a = ViewWorld(viewing.From); var b = ViewWorld(viewing.To); var look = ViewWorld(viewing.Look);
            if (far && viewAt <= 0f)
            {
                // Black until the ground under the first pose is in (or it takes too long: the table's heights hold without it).
                viewFade = Mathf.MoveTowards(viewFade, 1f, dt / FadeSeconds);
                Hud?.SetViewFade(viewFade);
                if (viewFade < 1f) return;
                viewWait += dt;
                bool ready = world.Tiles.TryGetValue(TileKey.At(TileKind.Coarse, FloatingOrigin.ToUtm((float3)look)), out var t) && t.HasHeights;
                Pose(a, look, 0f);
                if (!(ready && viewWait > 1.2f) && viewWait < GroundWaitSeconds) return;
            }
            viewAt += dt;
            float s = Mathf.Clamp01(viewAt / GlideSeconds), e = s * s * (3f - 2f * s);
            if (far)
            {
                viewFade = viewAt > GlideSeconds - FadeSeconds ? Mathf.MoveTowards(viewFade, 1f, dt / FadeSeconds) : Mathf.MoveTowards(viewFade, 0f, dt / FadeSeconds);
                Hud?.SetViewFade(viewFade);
                Pose(Vector3.Lerp(a, b, e), look, 0f);
            }
            else
            {
                // Out from the car's camera over the edge (a third of the time), along the view, and back to it.
                float go = Mathf.SmoothStep(0f, 1f, s / 0.3f), back = Mathf.SmoothStep(0f, 1f, (s - 0.78f) / 0.22f);
                float w = go * (1f - back);
                Pose(Vector3.Lerp(viewFromPos, Vector3.Lerp(a, b, Mathf.SmoothStep(0f, 1f, s / 0.8f)), w), look, 1f - w);
            }
            if (viewAt >= GlideSeconds) EndView();
        }

        /// <summary>The camera at a place, kept over the drawn ground, looking at <paramref name="look"/> (by <paramref name="car"/> back to the car's own view).</summary>
        void Pose(Vector3 at, Vector3 look, float car)
        {
            float g = world.CarvedHeightAt(FloatingOrigin.ToUtm((float3)at)) + 1.6f;
            if (at.y < g && g - at.y < 60f) at.y = g;
            var rot = Quaternion.LookRotation(look - at, Vector3.up);
            MainCamera.transform.SetPositionAndRotation(at, car > 0f ? Quaternion.Slerp(rot, viewFromRot, car) : rot);
        }

        /// <summary>Review shots (Editor/PreviewNature): the view held at <paramref name="s"/> of its glide, the world streaming round it.</summary>
        public void HoldView(ViewSpec v, float s)
        {
            viewing = v; viewHeld = true;
            var a = ViewWorld(v.From); var b = ViewWorld(v.To);
            Pose(Vector3.Lerp(a, b, s), ViewWorld(v.Look), 0f);
            Hud?.SetViewing(false, null);
        }

        bool viewHeld;
        bool viewDebugRead; ViewSpec viewDebug;
        ViewSpec DebugView()
        {
            if (!viewDebugRead)
            {
                viewDebugRead = true;
                foreach (var part in Rally.Geo.BrowserDom.UrlParams().TrimStart('?').Split('&'))
                    if (part.StartsWith("view=", System.StringComparison.Ordinal)) { var n = System.Uri.UnescapeDataString(part.Substring(5)); viewDebug = System.Array.Find(NatureSites.Views, v => string.Equals(v.Name, n, System.StringComparison.OrdinalIgnoreCase)); }
            }
            return viewDebug;
        }
    }
}
