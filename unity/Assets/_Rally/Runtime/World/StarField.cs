using Rally.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.World
{
    /// <summary>
    /// The real stars: one mesh of a quad per star of the bright star catalogue (<see cref="StarCatalog"/>, Resources/Sky/bsc5.bytes,
    /// 8404 stars to V 6.5), drawn by Rally/Stars. The vertices hold the J2000 directions; the shader turns them with
    /// _StarRotation, which SkyAndTime sets with the sun and the moon, so nothing here changes after the mesh is built.
    /// SkyBinder makes one (not saved with the scene).
    /// </summary>
    public static class StarField
    {
        public static GameObject Create(Transform parent, Material sky)
        {
            var stars = StarCatalog.Decode(Resources.Load<TextAsset>("Sky/bsc5")?.bytes);
            var shader = Resources.Load<Shader>("Sky/Stars");
            if (stars.Length == 0 || shader == null) { Debug.LogWarning("StarField: no star catalogue or shader"); return null; }
            int n = stars.Length;
            var pos = new Vector3[n * 4];
            var col = new Color32[n * 4];
            var corner = new Vector2[n * 4];
            var star = new Vector2[n * 4];
            var idx = new int[n * 6];
            var corners = new[] { new Vector2(-1, -1), new Vector2(1, -1), new Vector2(1, 1), new Vector2(-1, 1) };
            for (int i = 0; i < n; i++)
            {
                var s = stars[i];
                var e = SkyFrame.Equatorial(s.Ra, s.Dec);
                var p = new Vector3((float)e.X, (float)e.Y, (float)e.Z);
                Color32 c = StarCatalog.Colour(s.BV);
                float seed = Mathf.Repeat(i * 0.6180339887f, 1f);
                for (int k = 0; k < 4; k++)
                {
                    pos[i * 4 + k] = p; col[i * 4 + k] = c; corner[i * 4 + k] = corners[k]; star[i * 4 + k] = new Vector2(s.Mag, seed);
                }
                idx[i * 6] = i * 4; idx[i * 6 + 1] = i * 4 + 1; idx[i * 6 + 2] = i * 4 + 2;
                idx[i * 6 + 3] = i * 4; idx[i * 6 + 4] = i * 4 + 2; idx[i * 6 + 5] = i * 4 + 3;
            }
            var mesh = new Mesh { name = "Stars", indexFormat = n * 4 > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.vertices = pos; mesh.colors32 = col; mesh.SetUVs(0, corner); mesh.SetUVs(1, star);
            mesh.SetTriangles(idx, 0, false);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1e7f);   // drawn at the far plane wherever the camera is
            mesh.UploadMeshData(true);

            var mat = new Material(shader) { name = "Stars" };
            if (sky != null && sky.HasProperty("_CloudScale")) mat.SetFloat("_CloudScale", sky.GetFloat("_CloudScale"));
            var go = new GameObject("Stars") { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return go;
        }

        public static void Destroy(GameObject go)
        {
            if (go == null) return;
            var mf = go.GetComponent<MeshFilter>();
            var r = go.GetComponent<MeshRenderer>();
            if (Application.isPlaying)
            {
                if (mf != null) Object.Destroy(mf.sharedMesh);
                if (r != null) Object.Destroy(r.sharedMaterial);
                Object.Destroy(go);
            }
            else
            {
                if (mf != null) Object.DestroyImmediate(mf.sharedMesh);
                if (r != null) Object.DestroyImmediate(r.sharedMaterial);
                Object.DestroyImmediate(go);
            }
        }
    }
}
