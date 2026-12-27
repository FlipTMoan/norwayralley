using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Core
{
    /// <summary>
    /// What every layer of animals answers when the player clicks the view (owner 2026-12-23: "click on birds and mammals and see their name"):
    /// it offers the animals it draws now. Asked on a click only, never per frame. A new layer joins in GameController.AnimalNames.cs.
    /// </summary>
    public interface IAnimalNames { void Offer(AnimalPick pick); }

    /// <summary>An animal near the clicked point: its Norwegian and English name and where it is now (null once it is gone).</summary>
    public struct AnimalFound
    {
        public string Norwegian, English;
        public float3 At;
        public Func<float3?> Now;
        public float Score;
        /// <summary>A bird's species (World/Birds/BirdSpecies), −1: another animal; and what its dress tells: 'm', 'f' or ' ' (not to be told).</summary>
        public int Bird;
        public char Sex;
        /// <summary>A train: its line and next stop, shown longer, with a red cross.</summary>
        public bool Train;
    }

    /// <summary>One click on the view: the layers offer their animals, the best one in sight is taken.</summary>
    public sealed class AnimalPick
    {
        /// <summary>How far from the click an animal may be drawn, as a share of the screen's shorter side: birds are a few pixels.</summary>
        public const float MouseReach = 0.045f, TouchReach = 0.11f;
        /// <summary>An animal this much farther away must be this one reach nearer to the click to win.</summary>
        public const float MetresPerReach = 300f;

        readonly float4x4 view;
        readonly float2 point, screen;
        readonly float reach, pixelsPerRadian;
        public readonly float3 Eye;
        readonly List<AnimalFound> found = new List<AnimalFound>();

        public AnimalPick(Camera camera, float2 point, bool touch)
            : this(math.mul((float4x4)camera.projectionMatrix, (float4x4)camera.worldToCameraMatrix), camera.transform.position, new float2(camera.pixelWidth, camera.pixelHeight), camera.fieldOfView, point, touch) { }

        /// <param name="point">pixels, origin bottom left</param>
        public AnimalPick(float4x4 viewProjection, float3 eye, float2 screen, float fovDegrees, float2 point, bool touch)
        {
            view = viewProjection; Eye = eye; this.screen = screen; this.point = point;
            reach = (touch ? TouchReach : MouseReach) * math.cmin(screen);
            pixelsPerRadian = screen.y * 0.5f / math.tan(math.radians(fovDegrees) * 0.5f);
        }

        /// <summary>A world point on the screen (0..1, y up); false behind the eye.</summary>
        public static bool ToView(in float4x4 viewProjection, float3 p, out float2 v)
        {
            var c = math.mul(viewProjection, new float4(p, 1f));
            v = c.w > 1e-3f ? c.xy / c.w * 0.5f + 0.5f : default;
            return c.w > 1e-3f;
        }

        /// <summary>True when an animal of a radius (m) is drawn within reach of the click; then <see cref="Take"/> it.</summary>
        public bool Near(float3 at, float radius, out float score)
        {
            score = 0f;
            if (!ToView(view, at, out var v) || math.any(v < 0f) || math.any(v > 1f)) return false;
            float d = math.distance(at, Eye);
            float gap = math.max(0f, math.distance(v * screen, point) - radius * pixelsPerRadian / math.max(d, 1f));
            score = gap / reach + d / MetresPerReach;
            return gap <= reach;
        }

        public void Take(float score, string norwegian, string english, float3 at, Func<float3?> now, int bird = -1, char sex = ' ', bool train = false)
            => found.Add(new AnimalFound { Train = train, Norwegian = norwegian, English = english, At = at, Now = now, Score = score, Bird = bird, Sex = sex });

        /// <summary>The best animal that <paramref name="inSight"/> lets through (eye, animal); false: none.</summary>
        public bool Best(Func<float3, float3, bool> inSight, out AnimalFound best)
        {
            found.Sort((a, b) => a.Score.CompareTo(b.Score));
            foreach (var f in found) if (inSight == null || inSight(Eye, f.At)) { best = f; return true; }
            best = default;
            return false;
        }

        /// <summary>"Fossekall · White-throated dipper"; one name alone when the other is unknown.</summary>
        public static string Label(string norwegian, string english)
        {
            static string Big(string s) => string.IsNullOrEmpty(s) ? "" : char.ToUpperInvariant(s[0]) + s.Substring(1);
            string n = Big(norwegian), e = Big(english);
            return n.Length == 0 ? e : e.Length == 0 ? n : n + " · " + e;
        }
    }
}
