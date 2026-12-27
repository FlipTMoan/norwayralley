using System.Collections.Generic;
using Rally.Actors;
using Rally.Core;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Rally.Gameplay
{
    /// <summary>
    /// A click or tap on an animal shows its name (tasks/plan_20261223_sea_mammals_and_names.md; owner 2026-12-23: "the user should be able to
    /// click on birds and mammals and see their name"): Norwegian and English beside it for <see cref="NameSeconds"/>, following it. Every animal layer
    /// answers through Core/IAnimalNames, on the click only. A press on a button, menu or popup is theirs, a drag the camera's, a held finger a
    /// pedal's (Core/ClickTap). Local: nobody else in a room sees it.
    /// </summary>
    public sealed partial class GameController
    {
        public const float NameSeconds = 4f, TrainNameSeconds = 12f, NameFade = 0.5f;
        readonly ClickTap clicks = new ClickTap();
        readonly double[] endedTouch = new double[10], begunTouch = new double[10];
        AnimalFound named;
        string namedText;
        float namedUntil;

        IEnumerable<IAnimalNames> AnimalLayers()
        {
            if (birds != null && birding) yield return birds;   // SETTINGS > BIRDWATCHING
            if (trout != null) yield return trout;
            if (seaMammals != null) yield return seaMammals;
            if (livestock != null) yield return livestock;
            if (farms != null) yield return farms;
            if (trains != null) yield return new TrainNames(trains);   // GameController.Trains.cs
            yield return new AnimalNames(actorViews.Values);
        }

        /// <summary>After the animals have moved: a click's answer, and the label while one shows.</summary>
        void UpdateAnimalNames()
        {
            bool driving = flow.Phase != Phase.Loading && flow.Phase != Phase.Intro;
            if (Clicked(out var at, out bool touch) && driving && Time.timeScale > 0f && MainCamera != null) NameAnimal(at, touch);
            if (namedText == null) return;
            float left = namedUntil - Time.unscaledTime;
            var p = left > 0f && driving && MainCamera != null ? named.Now() : null;
            if (p == null) { HideName(); return; }
            var v = MainCamera.WorldToViewportPoint((Vector3)p.Value);
            Hud?.ShowAnimal(v.z > 0f ? namedText : null, new Vector2(v.x, v.y), math.saturate(left / NameFade), named.Bird >= 0, named.Train);
        }

        void HideName() { namedText = null; Hud?.ShowAnimal(null, default, 0f); }

        /// <summary>The name of the animal near a point of the screen (pixels, origin bottom left), shown beside it, a bird put into MY BIRDS; false: none there, and nothing changes.</summary>
        public bool NameAnimal(float2 at, bool touch)
        {
            var pick = new AnimalPick(MainCamera, at, touch);
            foreach (var layer in AnimalLayers()) layer.Offer(pick);
            if (!pick.Best(InSight, out var found)) return false;
            named = found;
            namedText = AnimalPick.Label(found.Norwegian, found.English);
            if (found.Bird >= 0) namedText += SeeBird(found);   // GameController.BirdBook.cs
            namedUntil = Time.unscaledTime + (found.Train ? TrainNameSeconds : NameSeconds);
            RallyLog.Info(System.FormattableString.Invariant($"animal: {AnimalPick.Label(found.Norwegian, found.English)}, {math.distance(pick.Eye, found.At):0} m away"));
            return true;
        }

        /// <summary>A click with the left button or a finger, ended this frame. The slot of a finger is its place in the Touchscreen's list.</summary>
        bool Clicked(out float2 at, out bool touch)
        {
            at = default; touch = false;
            bool hit = false;
            double now = Time.unscaledTimeAsDouble;
            float side = math.min(Screen.width, Screen.height);
            bool OnView(float2 p) => Hud == null || !Hud.IsOverUi(p);
            var mouse = Mouse.current;
            if (mouse != null)
            {
                if (mouse.leftButton.wasPressedThisFrame) { float2 p = mouse.position.ReadValue(); clicks.Down(0, p, now, OnView(p)); }
                if (mouse.leftButton.wasReleasedThisFrame) { float2 p = mouse.position.ReadValue(); if (clicks.Up(0, p, now, side)) { at = p; hit = true; } }
            }
            var ts = Touchscreen.current;
            if (ts == null) return hit;
            for (int i = 0; i < ts.touches.Count && i < endedTouch.Length; i++)
            {
                TouchState t = ts.touches[i].ReadValue();
                if (t.touchId == 0) continue;
                // By the time it began: a quick tap may begin and end between two frames, and Chrome gives one tap after another the same id.
                if (begunTouch[i] != t.startTime) { begunTouch[i] = t.startTime; clicks.Down(i + 1, t.startPosition, now, OnView(t.startPosition)); }
                if (endedTouch[i] == t.startTime || (t.phase != UnityEngine.InputSystem.TouchPhase.Ended && t.phase != UnityEngine.InputSystem.TouchPhase.Canceled)) continue;
                endedTouch[i] = t.startTime;
                if (t.phase == UnityEngine.InputSystem.TouchPhase.Ended && clicks.Up(i + 1, t.position, now, side)) { at = t.position; touch = true; hit = true; }
            }
            return hit;
        }

        /// <summary>Nothing between the eye and an animal: no hill, no house, no more than <see cref="WoodSeen"/> m of wood.</summary>
        bool InSight(float3 eye, float3 animal)
        {
            animal.y += 0.6f;   // its back shows over a crest that hides its middle
            float d = math.distance(eye, animal), wood = 0f;
            if (d < 3f) return true;
            int n = (int)math.clamp(d / 4f, 4f, 80f);
            float step = d / n;
            for (int i = 1; i < n; i++)
            {
                var p = math.lerp(eye, animal, (float)i / n);
                var u = FloatingOrigin.ToUtm(p);
                float ground = world.CarvedHeightAt(u);
                if (ground > p.y + 0.3f && d - i * step > 3f) return false;
                if (birdWorld != null && p.y < ground + 8f && birdWorld.Forest(u, out _) > 0.5f && (wood += step) > WoodSeen) return false;
            }
            return math.distance((float3)world.ClearView(eye, animal), animal) < 2f;
        }
        const float WoodSeen = 30f;
    }
}
