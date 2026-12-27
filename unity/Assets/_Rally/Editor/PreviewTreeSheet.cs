using System;
using System.Reflection;
using Rally.Presentation;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Editor
{
    /// <summary>
    /// <c>-previewTreeSheet "NAME=TIME;…"</c>: every tree of the vegetation set on a plane 3 km below the world, in the game's own
    /// materials, light and leaf calendar (sea level) at each time (as -previewTimes): 24_NAME_SPECIES, two of the kind with a red post of 1.8 m (a person) between them, and
    /// 24_NAME_far_SPECIES at its levels of detail side by side, the last its far picture for the first time. For the owner's review sheet (2026-12-26).
    /// </summary>
    public static partial class PreviewShots
    {
        static void TreeSheetShots(CameraRig rig, string spec)
        {
            var veg = world.Vegetation;
            var materials = (Material[])typeof(VegetationRenderer).GetField("materials", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(veg);
            var set = (VegetationSetSO)typeof(VegetationRenderer).GetField("set", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(veg);
            bool first = true;
            foreach (var one in spec.Split(';'))
            {
                var kv = one.Split('=');
                PoseOptions(rig, kv[0], "t=" + kv[1] + ",fov=30");
                shots.Enqueue(("24_warmup_" + kv[0], () => Studio(0, new[] { 0, 0 })));   // the first picture after a new time may be black
                for (int s = 0; s < VegetationSetSO.SpeciesCount; s++)
                {
                    int species = s; string name = kv[0] + "_" + s.ToString("00") + "_" + VegetationRenderer.NameOf(s).Replace(' ', '_');
                    shots.Enqueue(("24_" + name, () => Studio(species, new[] { 0, 0 })));
                    if (first) shots.Enqueue(("24_far_" + name, () => Studio(species, set.Prototypes[Drawn(species)].Lods.Length == 3 ? new[] { 0, 1, 2, 3 } : new[] { 0, 1, 3 })));
                }
                first = false;
            }

            int Drawn(int s) => veg.SixTrees ? TreeKinds.Nearest[s] : s;   // &detail=near: what a phone draws

            void Studio(int s, int[] lods)
            {
                ClearLineup();
                var origin = new Vector3(0, -3000, 0);
                GameObject Part(PrimitiveType type, Vector3 at, Vector3 size, Color colour)
                {
                    var go = GameObject.CreatePrimitive(type);
                    go.transform.position = origin + at; go.transform.localScale = size;
                    var m = new Material(Shader.Find("Universal Render Pipeline/Lit")); m.SetColor("_BaseColor", colour); m.SetFloat("_Smoothness", 0f);
                    go.GetComponent<Renderer>().sharedMaterial = m;
                    lineup.Add(go);
                    return go;
                }
                Part(PrimitiveType.Plane, Vector3.zero, new Vector3(100, 1, 100), new Color(0.30f, 0.36f, 0.18f));
                var p = set.Prototypes[Drawn(s)]; float taller = Drawn(s) == s ? 1f : TreeKinds.Taller(s);
                float wide = Mathf.Max(p.Lods[0].bounds.size.x, p.Lods[0].bounds.size.z) * 1.15f * taller + 0.8f, tall = Mathf.Max(p.Lods[0].bounds.max.y * taller, 3f);
                for (int k = 0; k < lods.Length; k++)
                {
                    var go = new GameObject("sheet " + p.Name);
                    go.transform.position = origin + new Vector3((k - (lods.Length - 1) / 2f) * wide, 0, lods.Length == 2 ? k * 0.7f : 0);
                    go.transform.rotation = Quaternion.Euler(0, lods.Length == 2 ? 40 + 130 * k : 40, 0);
                    bool far = lods[k] >= p.Lods.Length;
                    go.AddComponent<MeshFilter>().sharedMesh = far ? set.FarQuad : p.Lods[lods[k]];
                    var r = go.AddComponent<MeshRenderer>();
                    r.sharedMaterial = materials[TreeBuckets.Of(Drawn(s), far ? 3 : lods[k], materials.Length - 1)];
                    var props = new MaterialPropertyBlock(); props.SetVector("_LodFade", new Vector4(-1, 1e6f, 0, 0)); if (far || veg.SixTrees) props.SetFloat("_FarKind", s); go.transform.localScale = Vector3.one * taller; r.SetPropertyBlock(props);
                    lineup.Add(go);
                }
                Part(PrimitiveType.Cube, new Vector3(0, 0.9f, -wide * 0.3f), new Vector3(0.4f, 1.8f, 0.25f), new Color(0.6f, 0.05f, 0.05f));
                float half = Mathf.Max(tall * 0.62f, lods.Length * wide * 0.5f / cam.aspect), dist = half / Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) + wide * 0.4f;
                var sun = -(RenderSettings.sun != null ? RenderSettings.sun.transform.forward : Vector3.down);
                // From the sunny side, the sun over the shoulder.
                var side = Quaternion.Euler(0, 40, 0) * new Vector3(sun.x, 0, sun.z).normalized;
                cam.transform.position = origin + side * dist + new Vector3(0, tall * 0.35f, 0);
                cam.transform.rotation = Quaternion.LookRotation(origin + new Vector3(0, tall * 0.5f, 0) - cam.transform.position);
                var turn = Quaternion.LookRotation(-side);   // the row across the view
                foreach (var g in lineup) { if (g.name == "Plane") continue; g.transform.position = origin + turn * (g.transform.position - origin); g.transform.rotation = turn * g.transform.rotation; }
            }
        }
    }
}
