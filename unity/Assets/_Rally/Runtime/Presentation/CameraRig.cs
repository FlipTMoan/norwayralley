using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Rally.Presentation
{
    /// <summary>
    /// The three cameras of the JS game (legacy-js/src/main.js, keys 1/2/3): overhead, chase and driver's seat.
    /// The chase camera looks along the car's forward (+Z in car space); screen-right is the car's right, so the
    /// pace-note arrows (Rally.Track.PaceNotes) keep the sign convention from the JS port.
    /// </summary>
    public sealed class CameraRig : MonoBehaviour
    {
        public enum Mode { Overhead = 1, Chase = 2, Seat = 3 }

        /// <summary>The player types in a text box: 1 / 2 / 3 and C are text, not cameras.</summary>
        [System.NonSerialized] public bool KeysOff;

        [Tooltip("The car body transform (position = car pos, rotation = yaw with visual pitch/roll).")]
        public Transform Target;
        [Tooltip("Driver's eye offset in car space (CarSpec.eye: x right, y up, z forward).")]
        public Vector3 SeatEye = new Vector3(-0.36f, 1.1f, 0.12f);
        public Mode CurrentMode = Mode.Chase;

        [Header("Chase")]
        public float ChaseBack = 6.5f;
        public float ChaseUp = 2.4f;
        public float ChaseLookUp = 1.0f;
        public float ChaseDamp = 6f;       // 1/s, the JS damp() rate for the follow point
        [Tooltip("Seconds of the car's velocity the chase camera looks ahead (into a slide or a bend), at most 12 m.")]
        public float LookAhead = 0.3f;
        [Tooltip("Extra field of view (degrees) at FovFullSpeed: the sense of speed.")]
        public float FovGain = 9f;
        public float FovFullSpeed = 45f;   // m/s (160 km/h)
        [Tooltip("Shake amplitude at Shake = 1: degrees of rotation (positional shake is a few cm).")]
        public float ShakeDegrees = 0.35f;
        /// <summary>0–1+, set every frame by the game from the car (surface roughness × speed, landings); 0 = still.</summary>
        [System.NonSerialized] public float Shake;
        [Header("Mouse look")]
        [Tooltip("Degrees the view turns per pixel of mouse drag while the left button is held.")]
        public float LookSensitivity = 0.25f;
        [Tooltip("1/s: how fast the view eases back behind the car after the button is released.")]
        public float LookReturn = 2.5f;
        [Header("Mouse wheel zoom")]
        [Tooltip("Each wheel notch moves the chase / overhead camera this factor closer (wheel up) or further (down).")]
        public float ZoomStep = 1.15f;
        public float ZoomMin = 0.55f, ZoomMax = 4f;
        [Header("Overhead")]
        public float OverheadHeight = 60f;
        public float OverheadBack = 25f;
        const float OverheadClearance = 2f;   // m over the ground, once the view is tilted
        /// <summary>Degrees the view from above can be tilted by a drag: all the way down to the horizon (owner 2026-12-22, the edge of the scene may show).</summary>
        public float OverheadTilt => Mathf.Atan2(OverheadHeight, OverheadBack) * Mathf.Rad2Deg;

        Vector3 chasePos, lastTarget, vel;
        Transform placedBehind;   // the target the chase camera has been put behind
        float chaseYaw, baseFov = -1f;
        Camera cam;

        /// <summary>Set by the world so the camera never goes under the ground (IGround.HeightAt + 0.5 m).</summary>
        public System.Func<float2, float> GroundHeight;
        /// <summary>Set by the world (ILayeredGround.TunnelAt): in a road tunnel the chase camera stays inside the tube.</summary>
        public Rally.Core.TunnelQuery Tunnel;
        /// <summary>Set by the world (TileWorld.ClearView): the chase eye moved in front of a house between it and the car.</summary>
        public System.Func<Vector3, Vector3, Vector3> ClearView;
        /// <summary>
        /// Set by the world (ILayeredGround.ReferenceY; gives the value it had): the height the three questions above are asked at, the car's. Without it, where two tubes cross,
        /// the camera got the other one and was held under that one's roof (Vålerenga, 59.90163, 10.78256; 2026-12-24).
        /// </summary>
        public System.Func<float, float> Level;
        /// <summary>Set by the game (HudController.IsOverUi): a press that starts on a button or menu does not turn the view.</summary>
        public System.Func<Vector2, bool> OverUi;

        float lookYaw, lookPitch;   // degrees, the mouse-look offset from the mode's own view
        bool looking;
        int lookTouch = -1;   // the finger that turns the view on a phone (-1: none)
        /// <summary>Mouse-wheel zoom (owner 2026-12-10): the chase and overhead distances times this; eased towards zoomWant.</summary>
        float zoom = 1f, zoomWant = 1f, nextZoomStep;
        /// <summary>The wheel zoom now (1 = the mode's own distance; the debug window).</summary>
        public float Zoom => zoom;

        void LateUpdate()
        {
            if (Target == null) return;
            float was = Level != null ? Level(Target.position.y) : float.NaN;
            try { Follow(); }
            finally { Level?.Invoke(was); }
        }

        void Follow()
        {
            var kb = KeysOff ? null : Keyboard.current;   // Input System, like CarController (the legacy Input class is off in this project)
            if (kb != null)
            {
                if (kb.cKey.wasPressedThisFrame && !kb.ctrlKey.isPressed) Cycle();   // main.js:1487 C cycles the three cameras (Ctrl+C copies selected debug text)
                if (kb.digit1Key.wasPressedThisFrame) CurrentMode = Mode.Overhead;
                if (kb.digit2Key.wasPressedThisFrame) CurrentMode = Mode.Chase;
                if (kb.digit3Key.wasPressedThisFrame) CurrentMode = Mode.Seat;
            }

            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            MouseLook(dt);
            WheelZoom(dt);
            var t = Target;
            // The car's velocity from its motion (the rig knows only a transform), smoothed over ~0.15 s; a teleport
            // (restart, rebase) is ignored instead of read as a burst of speed.
            var step = (t.position - lastTarget) / dt;
            lastTarget = t.position;
            if (step.sqrMagnitude < 100f * 100f) vel = Vector3.Lerp(vel, step, 1f - Mathf.Exp(-7f * dt));
            if (cam == null) { cam = GetComponent<Camera>(); if (cam != null) baseFov = cam.fieldOfView; }
            float yaw = t.eulerAngles.y * Mathf.Deg2Rad;
            var fwd = new Vector3(Mathf.Sin(yaw), 0, Mathf.Cos(yaw));
            switch (CurrentMode)
            {
                case Mode.Overhead:
                    transform.position = t.position + (Vector3.up * OverheadHeight - fwd * OverheadBack) * zoom;
                    transform.LookAt(t.position + fwd * 10f);
                    Orbit(t.position, OverheadClearance);
                    if (lookPitch > 0f && ClearView != null)   // tilted down towards the horizon: not inside a house
                    {
                        var pivot = t.position + Vector3.up * ChaseLookUp;
                        transform.position = ClearView(pivot, transform.position);
                    }
                    break;
                case Mode.Chase:
                {
                    // Yaw follows with a damped rate so a spin reads as a spin, not a cut (main.js chase camera).
                    // A new car: behind it at once, its placing not read as speed (the look-ahead). The first drive opens paused (the welcome card,
                    // time stands still), and the camera stood where it was, a wheel or a wall filling the screen (iPhone 2026-12-24: "a zoomed in
                    // view of part of screen"). While paused the car may still be put on its spot.
                    float k = 1f - Mathf.Exp(-ChaseDamp * Time.deltaTime);
                    if (placedBehind != t)
                    {
                        k = 1f;
                        vel = Vector3.zero;
                        if (Time.timeScale > 0f) placedBehind = t;
                    }
                    chaseYaw += Mathf.DeltaAngle(chaseYaw * Mathf.Rad2Deg, yaw * Mathf.Rad2Deg) * Mathf.Deg2Rad * k;
                    var back = new Vector3(Mathf.Sin(chaseYaw), 0, Mathf.Cos(chaseYaw));
                    var want = t.position - back * (ChaseBack * zoom) + Vector3.up * (ChaseUp * zoom);
                    chasePos = Vector3.Lerp(chasePos, want, k);
                    KeepInTunnel(t.position);
                    if (GroundHeight != null)
                    {
                        float g = GroundHeight(new float2(chasePos.x, chasePos.z)) + 0.6f;
                        if (chasePos.y < g) chasePos.y = g;
                    }
                    // Look a little ahead along the velocity, so in a slide the view leads to where the car goes
                    // (never behind the car: reversing keeps only the sideways part).
                    var v = new Vector3(vel.x, 0f, vel.z);
                    float along = Vector3.Dot(v, back);
                    if (along < 0f) v -= back * along;
                    var ahead = Vector3.ClampMagnitude(v * LookAhead, 12f);
                    transform.position = chasePos;
                    transform.LookAt(t.position + Vector3.up * ChaseLookUp + ahead);
                    Orbit(t.position + Vector3.up * ChaseLookUp, 0.6f);
                    if (ClearView != null)
                    {
                        var pivot = t.position + Vector3.up * ChaseLookUp;
                        var eye = ClearView(pivot, transform.position);
                        if (eye != transform.position) transform.position = eye;   // keeps the look direction
                    }
                    ApplyShake(dt);
                    break;
                }
                case Mode.Seat:
                    transform.position = t.TransformPoint(SeatEye);
                    transform.rotation = t.rotation * Quaternion.Euler(-lookPitch, lookYaw, 0f);
                    ApplyShake(dt);
                    break;
            }
            if (cam != null && baseFov > 0f)
            {
                float want = baseFov + (CurrentMode == Mode.Overhead ? 0f : FovGain * Mathf.Clamp01(vel.magnitude / FovFullSpeed));
                cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, want, 1f - Mathf.Exp(-3f * dt));
            }
        }

        /// <summary>The view stays where it was turned when the finger or the button lets go (the engine is stopped, owner 2026-12-25).</summary>
        [System.NonSerialized] public bool StickyLook;

        /// <summary>
        /// Look around the landscape: hold the left mouse button and drag, or on a phone drag a finger across the view. Chase and overhead orbit the car, the seat turns the
        /// driver's head. A press that starts on the HUD (a button, a menu) is the HUD's; after release the view eases back.
        /// </summary>
        void MouseLook(float dt)
        {
            var d = Vector2.zero;
            bool touchLook = TouchLook(ref d);
            var mouse = Mouse.current;
            if (!touchLook)
            {
                if (mouse != null && mouse.leftButton.wasPressedThisFrame)
                    looking = OverUi == null || !OverUi(mouse.position.ReadValue());
                if (mouse == null || !mouse.leftButton.isPressed) looking = false;
                if (looking) d = mouse.delta.ReadValue();
            }
            if (touchLook || looking)
            {
                d *= LookSensitivity;
                lookYaw = Mathf.Repeat(lookYaw + d.x + 180f, 360f) - 180f;
                // Drag up looks up in every mode: the seat tilts the head, chase and overhead lower the camera (Orbit keeps it above ground).
                float max = CurrentMode == Mode.Seat ? 70f : CurrentMode == Mode.Overhead ? OverheadTilt : 30f, min = CurrentMode == Mode.Seat ? -60f : -85f;
                lookPitch = Mathf.Clamp(lookPitch + d.y, min, max);
                if (CurrentMode == Mode.Seat) lookYaw = Mathf.Clamp(lookYaw, -160f, 160f);
            }
            else if (!StickyLook)
            {
                float k = Mathf.Exp(-LookReturn * dt);
                lookYaw *= k; lookPitch *= k;
            }
        }

        /// <summary>
        /// Phones and tablets: a finger that lands on the view (not on a button, pedal or menu) and moves turns it like the mouse
        /// drag; other fingers keep steering. The view eases back when that finger lifts. Screen y grows upwards, as for the mouse.
        /// </summary>
        bool TouchLook(ref Vector2 d)
        {
            var ts = Touchscreen.current;
            if (ts == null) { lookTouch = -1; return false; }
            foreach (var t in ts.touches)
            {
                var ph = t.phase.ReadValue();
                int id = t.touchId.ReadValue();
                if (lookTouch < 0 && ph == UnityEngine.InputSystem.TouchPhase.Began && (OverUi == null || !OverUi(t.position.ReadValue())))
                    lookTouch = id;
                if (id != lookTouch) continue;
                if (ph == UnityEngine.InputSystem.TouchPhase.Ended || ph == UnityEngine.InputSystem.TouchPhase.Canceled || ph == UnityEngine.InputSystem.TouchPhase.None) { lookTouch = -1; return false; }
                d = t.delta.ReadValue();
                return true;
            }
            lookTouch = -1;
            return false;
        }

        /// <summary>
        /// The mouse wheel zooms the chase and overhead views in (wheel up) and out, a notch at a time (the browsers' wheel units
        /// differ, so only the direction counts), eased over ~0.2 s; a wheel over a menu or button scrolls that instead.
        /// </summary>
        void WheelZoom(float dt)
        {
            var mouse = Mouse.current;
            if (mouse != null)
            {
                float y = mouse.scroll.ReadValue().y;
                if (y != 0f && Time.unscaledTime >= nextZoomStep && (OverUi == null || !OverUi(mouse.position.ReadValue())))
                {
                    nextZoomStep = Time.unscaledTime + 0.06f;   // a trackpad sends many small events: at most one step per 60 ms
                    zoomWant = Mathf.Clamp(zoomWant * (y > 0f ? 1f / ZoomStep : ZoomStep), ZoomMin, ZoomMax);
                }
            }
            zoom = Mathf.Lerp(zoom, zoomWant, 1f - Mathf.Exp(-12f * dt));
        }

        /// <summary>Turns the camera about <paramref name="pivot"/> by the mouse-look offset, keeping it above the ground.</summary>
        void Orbit(Vector3 pivot, float clearance)
        {
            if (Mathf.Abs(lookYaw) < 0.01f && Mathf.Abs(lookPitch) < 0.01f) return;
            var off = transform.position - pivot;
            float dist = off.magnitude;
            if (dist < 1e-3f) return;
            // Elevation above the pivot, kept between just under it and just short of straight down so it never flips over.
            float elev = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(off.y / dist, -1f, 1f)) * Mathf.Rad2Deg - lookPitch, -10f, 85f) * Mathf.Deg2Rad;
            var flat = Quaternion.AngleAxis(lookYaw, Vector3.up) * new Vector3(off.x, 0f, off.z);
            flat = flat.sqrMagnitude > 1e-6f ? flat.normalized : -transform.forward;
            var pos = pivot + (flat * Mathf.Cos(elev) + Vector3.up * Mathf.Sin(elev)) * dist;
            if (GroundHeight != null && clearance > 0f)
            {
                float g = GroundHeight(new float2(pos.x, pos.z)) + clearance;
                if (pos.y < g) pos.y = g;
            }
            transform.position = pos;
            transform.LookAt(pivot);
        }

        /// <summary>
        /// In a road tunnel the follow point stays in the tube: with the car in a tube and the camera outside its plan (a bend,
        /// a spin) it is pulled towards the car until it is in; inside, it keeps half a metre off the walls and under the roof
        /// arch. Above the roof (the car on the mountain over a tunnel) nothing changes. Without this the ground clamp lifted
        /// the camera onto the mountain over the tube.
        /// </summary>
        void KeepInTunnel(Vector3 car)
        {
            if (Tunnel == null || !Tunnel(new float2(car.x, car.z), out var carSpot) || car.y > carSpot.Crown) return;
            // Out of the rock, towards the car. In the open behind the portal it stays where it is: pulled in, it sat in the car at every tunnel's mouth.
            bool InRock(float2 p) => !Tunnel(p, out _) && (GroundHeight == null || GroundHeight(p) > chasePos.y);
            for (int i = 0; i < 8 && InRock(new float2(chasePos.x, chasePos.z)); i++) chasePos = Vector3.Lerp(chasePos, car, 0.35f);
            if (!Tunnel(new float2(chasePos.x, chasePos.z), out var spot)) return;
            float room = spot.Half - 0.5f;
            if (math.abs(spot.Lateral) > room)
            {
                var c = new Vector3(spot.Centre.x, chasePos.y, spot.Centre.y);
                var side = new Vector3(chasePos.x, chasePos.y, chasePos.z) - c;
                chasePos = c + side * (room / math.abs(spot.Lateral));
                Tunnel(new float2(chasePos.x, chasePos.z), out spot);
            }
            chasePos.y = math.clamp(chasePos.y, spot.Floor + 0.6f, math.max(spot.Floor + 0.6f, spot.Roof - 0.4f));
        }

        float shakeTime;

        /// <summary>Road feel: smooth noise (not random jitter) on pitch / yaw / roll and a few cm of height, scaled by <see cref="Shake"/>.</summary>
        void ApplyShake(float dt)
        {
            float a = Mathf.Clamp(Shake, 0f, 2f);
            if (a <= 0.001f) return;
            shakeTime += dt * (9f + 9f * Mathf.Min(a, 1f));
            float n(float o) => Mathf.PerlinNoise(shakeTime, o) * 2f - 1f;
            transform.rotation *= Quaternion.Euler(n(0.3f) * ShakeDegrees * a, n(7.1f) * ShakeDegrees * 0.6f * a, n(13.7f) * ShakeDegrees * 0.8f * a);
            transform.position += Vector3.up * (n(21.3f) * 0.025f * a);
        }

        /// <summary>Next camera: overhead → chase → seat → overhead.</summary>
        public void Cycle() => CurrentMode = CurrentMode == Mode.Seat ? Mode.Overhead : CurrentMode + 1;

        /// <summary>Called on FloatingOrigin.Rebased so the damped follow point moves with the world.</summary>
        public void Shift(Vector3 delta) { chasePos -= delta; lastTarget -= delta; }
    }
}
