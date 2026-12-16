using System;
using System.Collections.Generic;
using System.Text;
using Rally.Core;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.Presentation
{
    /// <summary>
    /// The big car ferries to Denmark and Germany (tasks/plan_20261216_intl_ferries.md): the nearest few ships of
    /// <see cref="SeaFerries"/> within <see cref="SeaFerries.RadiusM"/> of the camera, each drawn as one original low-poly cruise
    /// ferry (hull, stepped superstructure with window bands that light up at night, funnel, mast, lifeboats, stern car-deck door;
    /// no operator livery, logo or name) scaled to its length, its wake on the water and its navigation and deck lights. Two
    /// static template meshes (Resources/Ships: Ship, ShipGlow), placed per ship on a pooled pair of renderers; positions follow from the
    /// scene's clock (<see cref="SkyAndTime.Utc"/>) alone, so a friends room sees the same ships.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SeaFerryView : MonoBehaviour
    {
        /// <summary>The sea plane (World/Water.SeaLevel): ships float on it.</summary>
        const float SeaLevel = 0.45f;
        /// <summary>The template is built 200 m long and scaled to each ship.</summary>
        const float TemplateLength = 200f;

        static readonly int WakeId = Shader.PropertyToID("_Wake");

        public bool Off;

        SkyAndTime sky;
        Mesh hull, glow;
        Material hullMat, glowMat;
        MaterialPropertyBlock[] props;
        MeshRenderer[] hulls, glows;
        GameObject root;
        readonly ShipPose[] near = new ShipPose[SeaFerries.MaxDrawn];
        int count;
        float nextSearch;
        bool failed;

        void OnDisable()
        {
            if (hull != null) Destroy(hull);
            if (glow != null) Destroy(glow);
            if (hullMat != null) Destroy(hullMat);
            if (glowMat != null) Destroy(glowMat);
            if (root != null) Destroy(root);
            hull = glow = null; hullMat = glowMat = null; root = null; count = 0; nextSearch = 0f;
        }

        bool Ensure()
        {
            if (hull != null) return true;
            if (failed) return false;
            var hs = Resources.Load<Shader>("Ships/Ship");
            var gs = Resources.Load<Shader>("Ships/ShipGlow");
            if (hs == null || gs == null || !hs.isSupported || !gs.isSupported) { failed = true; RallyLog.Warn("ferries: shader missing or unsupported; no ships"); return false; }
            hull = BuildHull();
            glow = BuildGlow();
            hullMat = new Material(hs) { name = "Ship" };
            glowMat = new Material(gs) { name = "ShipGlow" };
            props = new MaterialPropertyBlock[SeaFerries.MaxDrawn];
            for (int i = 0; i < props.Length; i++) props[i] = new MaterialPropertyBlock();
            // One pair of renderers per drawn ship (plain renderers: every camera draws them, the preview's too).
            root = new GameObject("Ferries") { hideFlags = HideFlags.DontSave };
            hulls = new MeshRenderer[SeaFerries.MaxDrawn]; glows = new MeshRenderer[SeaFerries.MaxDrawn];
            for (int i = 0; i < hulls.Length; i++)
            {
                hulls[i] = Part(root.transform, hull, hullMat, true);
                glows[i] = Part(hulls[i].transform, glow, glowMat, false);
                hulls[i].gameObject.SetActive(false);
            }
            return true;
        }

        static MeshRenderer Part(Transform parent, Mesh mesh, Material mat, bool shadows)
        {
            var go = new GameObject(mesh.name) { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            r.receiveShadows = shadows;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return r;
        }

        void LateUpdate()
        {
            var cam = Camera.main;
            if (sky == null) sky = GetComponent<SkyAndTime>();
            if (Off || sky == null || cam == null || !Ensure())
            {
                count = 0;
                if (hulls != null) foreach (var h in hulls) h.gameObject.SetActive(false);
                return;
            }
            double t = AirTraffic.Seconds(sky.Utc);
            var p = cam.transform.position;
            var eye = FloatingOrigin.ToUtm(new float3(p.x, p.y, p.z));
            if (Time.unscaledTime >= nextSearch)
            {
                int was = count;
                count = SeaFerries.Near(t, eye, SeaFerries.RadiusM, near);
                nextSearch = Time.unscaledTime + 2f;
                if (count != was) RallyLog.Info(Describe().TrimEnd());   // once per change: which ships are near
            }
            for (int i = count; i < hulls.Length; i++) hulls[i].gameObject.SetActive(false);
            for (int i = 0; i < count; i++)
            {
                var s = SeaFerries.Pose(near[i].Ship, t);   // every frame: ships move smoothly between searches
                var w = FloatingOrigin.ToWorld(s.Pos, SeaLevel);
                var rot = Quaternion.LookRotation(new Vector3(s.DirE, 0f, s.DirN), Vector3.up);
                var tr = hulls[i].transform;
                tr.SetPositionAndRotation(new Vector3(w.x, w.y, w.z), rot);
                tr.localScale = Vector3.one * (s.LengthM / TemplateLength);
                if (!tr.gameObject.activeSelf) tr.gameObject.SetActive(true);
                props[i].SetFloat(WakeId, Mathf.Clamp01(s.SpeedMs / 9f));
                glows[i].SetPropertyBlock(props[i]);
            }
        }

        /// <summary>The debug window's line: "ferries: 2 near · 4.1 km Larvik–Hirtshals sailing 11.2 m/s, …".</summary>
        public string Describe()
        {
            if (Off) return "ferries off\n";
            var sb = new StringBuilder("ferries: ").Append(count).Append(" near");
            if (sky != null)
            {
                double t = AirTraffic.Seconds(sky.Utc);
                for (int i = 0; i < count; i++)
                {
                    var s = SeaFerries.Pose(near[i].Ship, t);
                    sb.Append(FormattableString.Invariant($" · {near[i].DistM / 1000f:0.0} km {SeaFerries.LineOf(s.Ship)} {(s.Docked ? "at " : "to ")}{SeaFerries.QuayNames[s.Quay]}{(s.Docked ? "" : $" {s.SpeedMs:0.0} m/s")}"));
                }
            }
            return sb.Append('\n').ToString();
        }

        // ---- the template (metres, 200 m long; +z bow, +x starboard, y up from the waterline) -----------------------------------

        static readonly Color White = new Color(0.90f, 0.91f, 0.92f, 0f), Navy = new Color(0.07f, 0.10f, 0.17f, 0f),
            Glass = new Color(0.10f, 0.13f, 0.17f, 1f), Grey = new Color(0.32f, 0.33f, 0.35f, 0f), Black = new Color(0.06f, 0.06f, 0.07f, 0f),
            Orange = new Color(0.95f, 0.42f, 0.08f, 0f), DeckGrey = new Color(0.55f, 0.56f, 0.55f, 0f);

        /// <summary>Half the beam at a station (z): full amidships, a fine bow from z = 45, a little rounded at the transom.</summary>
        static float HalfBeam(float z) => z <= 45f ? 14f : 14f * Mathf.Sqrt(Mathf.Max(0f, 1f - (z - 45f) / 55f));

        static Mesh BuildHull()
        {
            var P = new List<Vector3>(); var N = new List<Vector3>(); var C = new List<Color>(); var I = new List<int>();
            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color col)
            {
                var n = Vector3.Cross(d - a, b - a).normalized;   // Unity's front face winds clockwise: (a, c, b), (a, d, c)
                int o = P.Count;
                P.Add(a); P.Add(b); P.Add(c); P.Add(d);
                for (int k = 0; k < 4; k++) { N.Add(n); C.Add(col); }
                I.Add(o); I.Add(o + 2); I.Add(o + 1); I.Add(o); I.Add(o + 3); I.Add(o + 2);
            }
            void Box(float x0, float x1, float y0, float y1, float z0, float z1, Color col)
            {
                Quad(new Vector3(x0, y0, z1), new Vector3(x0, y1, z1), new Vector3(x1, y1, z1), new Vector3(x1, y0, z1), col);   // front
                Quad(new Vector3(x1, y0, z0), new Vector3(x1, y1, z0), new Vector3(x0, y1, z0), new Vector3(x0, y0, z0), col);   // back
                Quad(new Vector3(x1, y0, z1), new Vector3(x1, y1, z1), new Vector3(x1, y1, z0), new Vector3(x1, y0, z0), col);   // starboard
                Quad(new Vector3(x0, y0, z0), new Vector3(x0, y1, z0), new Vector3(x0, y1, z1), new Vector3(x0, y0, z1), col);   // port
                Quad(new Vector3(x0, y1, z0), new Vector3(x1, y1, z0), new Vector3(x1, y1, z1), new Vector3(x0, y1, z1), col);   // top
            }
            // Hull sides: stations from the transom to the stem, a dark band to 3.5 m, white to the main deck at 11 m (sheer rising
            // to 13 m at the bow), a dark seam where the bow visor opens.
            const int St = 14;
            for (int s = 0; s < St; s++)
            {
                float za = -100f + 200f * s / St, zb = -100f + 200f * (s + 1) / St;
                float wa = HalfBeam(za), wb = HalfBeam(zb);
                float ta = 11f + Mathf.Max(0f, za - 50f) * 0.04f, tb = 11f + Mathf.Max(0f, zb - 50f) * 0.04f;
                bool seam = za <= 78f && zb > 78f;
                foreach (float side in new[] { 1f, -1f })
                {
                    void Side(float y0a, float y1a, float y0b, float y1b, Color col)
                    {
                        var a = new Vector3(side * wa, y0a, za); var b = new Vector3(side * wa, y1a, za);
                        var c = new Vector3(side * wb, y1b, zb); var d = new Vector3(side * wb, y0b, zb);
                        if (side > 0) Quad(d, c, b, a, col); else Quad(a, b, c, d, col);
                    }
                    Side(-1.5f, 3.5f, -1.5f, 3.5f, Navy);
                    Side(3.5f, ta, 3.5f, tb, seam ? Grey : White);
                }
                // main deck
                Quad(new Vector3(-wa, ta, za), new Vector3(wa, ta, za), new Vector3(wb, tb, zb), new Vector3(-wb, tb, zb), DeckGrey);
            }
            // transom with the stern car-deck door (two leaves)
            Quad(new Vector3(14f, -1.5f, -100f), new Vector3(14f, 11f, -100f), new Vector3(-14f, 11f, -100f), new Vector3(-14f, -1.5f, -100f), White);
            Box(-7.5f, -0.1f, 3.6f, 10.4f, -100.35f, -100f, Grey);
            Box(0.1f, 7.5f, 3.6f, 10.4f, -100.35f, -100f, Grey);
            // superstructure: three stepped blocks, a bridge with wings, window bands (alpha 1: lit at night)
            Box(-13.5f, 13.5f, 11f, 20f, -88f, 62f, White);
            Box(-13f, 13f, 20f, 29f, -80f, 56f, White);
            Box(-12f, 12f, 29f, 32.5f, -66f, 22f, White);
            Box(-15f, 15f, 29f, 33f, 34f, 54f, White);   // bridge deck and wings
            foreach (float y in new[] { 13.6f, 16.8f, 22.0f, 25.4f })
            {
                float half = y < 20f ? 13.5f : 13f, z0 = y < 20f ? -86f : -78f, z1 = y < 20f ? 60f : 54f;
                Box(half, half + 0.12f, y, y + 1.4f, z0, z1, Glass);
                Box(-half - 0.12f, -half, y, y + 1.4f, z0, z1, Glass);
            }
            Box(-14f, 14f, 30.3f, 32.2f, 54f, 54.15f, Glass);   // bridge windows
            Box(-12f, 12f, 21.5f, 27.5f, 56f, 56.12f, Glass);   // forward lounge
            // lifeboats along both sides of the boat deck
            for (float z = -50f; z <= 22f; z += 12f)
            {
                Box(13.1f, 15.0f, 20.3f, 22.3f, z, z + 8.5f, Orange);
                Box(-15.0f, -13.1f, 20.3f, 22.3f, z, z + 8.5f, Orange);
            }
            // funnel (raked aft, black top) and mast
            Box(-4.5f, 4.5f, 32.5f, 41f, -60f, -44f, White);
            Box(-4.6f, 4.6f, 41f, 43f, -61f, -45f, Black);
            Box(-0.5f, 0.5f, 33f, 45f, 40f, 41f, White);
            var mesh = new Mesh { name = "Ferry" };
            mesh.SetVertices(P); mesh.SetNormals(N); mesh.SetColors(C); mesh.SetTriangles(I, 0);
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            return mesh;
        }

        static Mesh BuildGlow()
        {
            var P = new List<Vector3>(); var C = new List<Color>(); var U = new List<Vector4>(); var I = new List<int>();
            // wake: a strip on the water from the stern, widening and fading over 700 m
            const int Seg = 14;
            for (int k = 0; k <= Seg; k++)
            {
                float u = k / (float)Seg, z = -100f - 700f * u, half = 13f + 70f * u;
                float a = 0.6f * (1f - u) * (1f - u);
                P.Add(new Vector3(-half, 0.08f, z)); P.Add(new Vector3(half, 0.08f, z));
                C.Add(new Color(0.92f, 0.95f, 0.97f, a)); C.Add(new Color(0.92f, 0.95f, 0.97f, a));
                U.Add(new Vector4(0f, 0f, -1f, z / 10f)); U.Add(new Vector4(0f, 0f, 1f, z / 10f));
                if (k < Seg) { int o = 2 * k; I.Add(o); I.Add(o + 2); I.Add(o + 1); I.Add(o + 1); I.Add(o + 2); I.Add(o + 3); }
            }
            // bow waves along both sides
            foreach (float side in new[] { 1f, -1f })
            {
                int o = P.Count;
                P.Add(new Vector3(0f, 0.08f, 100f)); P.Add(new Vector3(side * 2f, 0.08f, 104f));
                P.Add(new Vector3(side * 40f, 0.08f, -20f)); P.Add(new Vector3(side * 16f, 0.08f, 20f));
                for (int k = 0; k < 4; k++) C.Add(new Color(0.92f, 0.95f, 0.97f, k < 2 ? 0.55f : 0f));
                U.Add(new Vector4(0f, 0f, 0f, 0f)); U.Add(new Vector4(0f, 0f, 0f, 0f)); U.Add(new Vector4(0f, 0f, 0f, 3f)); U.Add(new Vector4(0f, 0f, 0f, 3f));
                I.Add(o); I.Add(o + 1); I.Add(o + 2); I.Add(o); I.Add(o + 2); I.Add(o + 3);
            }
            // lights: masthead and stern white, port red, starboard green, and the deck lights along the superstructure
            void Light(Vector3 at, Color c)
            {
                int o = P.Count;
                for (int q = 0; q < 4; q++)
                {
                    P.Add(at); C.Add(c);
                    U.Add(new Vector4(1f, 0f, q == 0 || q == 3 ? -1f : 1f, q < 2 ? -1f : 1f));
                }
                I.Add(o); I.Add(o + 1); I.Add(o + 2); I.Add(o); I.Add(o + 2); I.Add(o + 3);
            }
            Light(new Vector3(0f, 45.5f, 40.5f), new Color(1f, 0.97f, 0.9f) * 3f);
            Light(new Vector3(0f, 12f, -100.5f), new Color(1f, 0.97f, 0.9f) * 2f);
            Light(new Vector3(-15.2f, 32f, 50f), new Color(1f, 0.08f, 0.05f) * 3f);
            Light(new Vector3(15.2f, 32f, 50f), new Color(0.1f, 1f, 0.3f) * 3f);
            for (float z = -80f; z <= 50f; z += 26f)
            {
                Light(new Vector3(13.8f, 20.6f, z), new Color(1f, 0.85f, 0.6f) * 1.2f);
                Light(new Vector3(-13.8f, 20.6f, z), new Color(1f, 0.85f, 0.6f) * 1.2f);
            }
            var mesh = new Mesh { name = "FerryGlow" };
            mesh.SetVertices(P); mesh.SetColors(C); mesh.SetUVs(0, U); mesh.SetTriangles(I, 0);
            mesh.bounds = new Bounds(new Vector3(0f, 20f, -300f), new Vector3(200f, 60f, 900f));
            mesh.UploadMeshData(true);
            return mesh;
        }
    }
}
