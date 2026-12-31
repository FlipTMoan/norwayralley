using System;
using Rally.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.Presentation
{
    /// <summary>
    /// The low veil of drifting snow round the camera (tasks/plan_20261230_drifting_snow.md): one mesh of <see cref="Max"/> ribbons in one draw
    /// (Resources/SnowVeil/SnowVeil.shader). GameController.SnowDrift gives the ground's height by <see cref="Ground"/> and calls
    /// <see cref="Draw"/> each frame; at most <see cref="CellsPerFrame"/> of the 64 × 64 ground cells are asked for in one. Nothing exists
    /// until snow drifts for the first time.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SnowVeilView : MonoBehaviour
    {
        public const int Max = 900, Cells = 64, CellsPerFrame = 48;
        const float CellM = 2f, Box = 128f;
        static readonly int GroundId = Shader.PropertyToID("_VeilGround"), MoveId = Shader.PropertyToID("_VeilMove");
        /// <summary>The ground's height (m) at a scene point x, z, the decks and roads included; NaN where it is not known.</summary>
        public Func<float, float, float> Ground;
        GameObject go; Mesh mesh; Material mat; Texture2D tex; float[] heights; long[] keys; bool failed; int next; Vector2 move;

        void OnDisable()
        {
            if (go != null) Destroy(go); if (mesh != null) Destroy(mesh); if (mat != null) Destroy(mat); if (tex != null) Destroy(tex);
            go = null; mesh = null; mat = null; tex = null;
        }

        bool Ensure()
        {
            if (mesh != null) return true;
            if (failed) return false;
            var shader = Resources.Load<Shader>("SnowVeil/SnowVeil");
            if (shader == null || !shader.isSupported || !SystemInfo.SupportsTextureFormat(TextureFormat.RFloat)) { failed = true; RallyLog.Warn("drifting snow: no veil on this machine (shader or texture format)"); return false; }
            var rng = new System.Random(1230); var pos = new Vector3[Max * 4]; var uv = new Vector4[Max * 4]; var idx = new int[Max * 6];
            for (int i = 0; i < Max; i++)
            {
                var seed = new Vector3((float)rng.NextDouble(), 0f, (float)rng.NextDouble()); float r = (float)rng.NextDouble(), f = (i + 0.5f) / Max;
                for (int c = 0; c < 4; c++) { pos[i * 4 + c] = seed; uv[i * 4 + c] = new Vector4(c == 0 || c == 3 ? -1f : 1f, c < 2 ? 0f : 1f, r, f); }
                int v = i * 4, k = i * 6; idx[k] = v; idx[k + 1] = v + 1; idx[k + 2] = v + 2; idx[k + 3] = v; idx[k + 4] = v + 2; idx[k + 5] = v + 3;
            }
            mesh = new Mesh { name = "SnowVeil", indexFormat = IndexFormat.UInt16 };
            mesh.SetVertices(pos); mesh.SetUVs(0, uv); mesh.SetTriangles(idx, 0, false); mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1e7f); mesh.UploadMeshData(true);
            mat = new Material(shader) { name = "SnowVeil" };
            tex = new Texture2D(Cells, Cells, TextureFormat.RFloat, false, true) { name = "SnowVeilGround", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat };
            heights = new float[Cells * Cells]; keys = new long[Cells * Cells];
            for (int i = 0; i < heights.Length; i++) { heights[i] = -1000f; keys[i] = long.MinValue; }
            go = new GameObject("SnowVeil") { hideFlags = HideFlags.DontSave }; go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r0 = go.AddComponent<MeshRenderer>(); r0.sharedMaterial = mat; r0.shadowCastingMode = ShadowCastingMode.Off; r0.receiveShadows = false;
            r0.lightProbeUsage = LightProbeUsage.Off; r0.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return true;
        }

        /// <summary>One frame: <paramref name="share"/> 0..1 of the ribbons (0: nothing drawn), the wind's way and speed (m/s), the scene's origin in UTM (whole metres).</summary>
        public void Draw(float share, Vector2 to, float windMs, double originE, double originN)
        {
            var cam = Camera.main;
            if (share <= 0f || cam == null || Ground == null || !Ensure()) { if (go != null) go.SetActive(false); return; }
            go.SetActive(true);
            move += to * (windMs * 0.85f * Mathf.Min(Time.deltaTime, 0.1f));
            move = new Vector2(Mathf.Repeat(move.x, Box), Mathf.Repeat(move.y, Box));
            var c = cam.transform.position;
            int ci = Mathf.FloorToInt(c.x / CellM), cj = Mathf.FloorToInt(c.z / CellM), asked = 0; bool changed = false;
            for (int n = 0; n < Cells * Cells && asked < CellsPerFrame; n++)
            {
                int k = next; next = (next + 1) % (Cells * Cells);
                // The cell of this texel that lies in the box round the camera.
                int i = ci - Cells / 2 + (((k % Cells) - (ci - Cells / 2)) & (Cells - 1)), j = cj - Cells / 2 + (((k / Cells) - (cj - Cells / 2)) & (Cells - 1));
                double x = (i + 0.5) * CellM, z = (j + 0.5) * CellM;
                long key = ((long)Math.Floor((x + originE) / CellM) << 24) ^ ((long)Math.Floor((z + originN) / CellM) & 0xFFFFFF);
                if (keys[k] == key && heights[k] > -999f) continue;
                float h = Ground((float)x, (float)z); asked++;
                keys[k] = key; float now = float.IsNaN(h) ? -1000f : h;
                if (now != heights[k]) { heights[k] = now; changed = true; }
            }
            if (changed) { tex.SetPixelData(heights, 0); tex.Apply(false, false); }
            Shader.SetGlobalTexture(GroundId, tex);
            Shader.SetGlobalVector(MoveId, new Vector4(move.x, move.y, share, Time.time % 1000f));
        }
    }
}
