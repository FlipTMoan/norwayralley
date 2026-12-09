using Rally.Core;
using UnityEngine;

namespace Rally.World
{
    /// <summary>
    /// Assigns the Rally/Sky skybox and scrolls its clouds with the weather's wind (SceneState.Current: direction and speed
    /// from the forecast, or the preset's light breeze). The sky's sun and cloud globals, the ambient and the fog colour
    /// belong to Rally.Presentation.SkyAndTime, the one owner of the light (until 2026-12-09 this also wrote ambient and a
    /// fog colour fed back on itself, which stayed night-dark once the sun had set). It also makes the star field (<see cref="StarField"/>).
    /// </summary>
    [ExecuteAlways]
    public sealed class SkyBinder : MonoBehaviour
    {
        [Tooltip("Rally/Sky material also assigned to RenderSettings.skybox")] public Material SkyMaterial;
        [Tooltip("Cloud scroll speed in dome units per second (xy) when no weather is known")] public Vector2 Wind = new Vector2(0.004f, 0.0015f);
        [Tooltip("Dome units per second per m/s of wind")] public float WindScale = 0.0011f;
        Vector2 windOffset;
        GameObject stars;
        static readonly int WindId = Shader.PropertyToID("_WindOffset");

        void OnEnable()
        {
            if (SkyMaterial != null) RenderSettings.skybox = SkyMaterial;
            if (stars == null) stars = StarField.Create(transform, SkyMaterial);
        }

        void OnDisable() { StarField.Destroy(stars); stars = null; }

        void Update()
        {
            windOffset += CloudDrift(SceneState.Current.Weather) * Time.deltaTime;
            Shader.SetGlobalVector(WindId, new Vector4(windOffset.x, windOffset.y, 0, 0));
        }

        /// <summary>The scroll rate: the pattern moves downwind (the offset grows towards where the wind comes from), at least a slow drift.</summary>
        Vector2 CloudDrift(in WeatherState w)
        {
            if (w.WindMs <= 0f) return Wind;
            float a = w.WindFromDeg * Mathf.Deg2Rad;
            return new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * (WindScale * Mathf.Clamp(w.WindMs, 0.5f, 20f));
        }
    }
}
