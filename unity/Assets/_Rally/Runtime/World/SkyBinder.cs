using UnityEngine;

namespace Rally.World
{
    /// <summary>
    /// Assigns the Rally/Sky skybox and scrolls its clouds. The sky's sun globals, the ambient and the fog colour belong
    /// to Rally.Presentation.SkyAndTime, the one owner of the light (until 2026-12-09 this also wrote ambient and a fog
    /// colour fed back on itself, which stayed night-dark once the sun had set).
    /// </summary>
    [ExecuteAlways]
    public sealed class SkyBinder : MonoBehaviour
    {
        [Tooltip("Rally/Sky material also assigned to RenderSettings.skybox")] public Material SkyMaterial;
        [Tooltip("Cloud scroll speed in dome units per second (xy)")] public Vector2 Wind = new Vector2(0.004f, 0.0015f);
        Vector2 windOffset;
        static readonly int WindId = Shader.PropertyToID("_WindOffset");

        void OnEnable() { if (SkyMaterial != null) RenderSettings.skybox = SkyMaterial; }

        void Update()
        {
            windOffset += Wind * Time.deltaTime;
            Shader.SetGlobalVector(WindId, new Vector4(windOffset.x, windOffset.y, 0, 0));
        }
    }
}
