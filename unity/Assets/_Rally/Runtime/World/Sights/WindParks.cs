using System;
using System.Collections.Generic;
using Rally.Core;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.World
{
    /// <summary>One wind turbine of the country's table: its foot (EPSG:25833), hub height and rotor diameter in metres.</summary>
    public struct WindTurbine { public double2 At; public float Hub, Rotor; }

    /// <summary>
    /// The wind parks on the skyline (owner 2026-12-27: "wind-parks with windmills at the right places"). <see cref="SightLayer"/> stands a turbine only on a tile whose map data is
    /// loaded: within a few km on a PC and about one on a phone, where a park was never seen. These come from a table of their own (all 1,430 with a height, 17 kB, bake/bake_wind.py),
    /// on the far terrain, in one light mesh: 36 corners each, blades turning, red lights after dark. A turbine <see cref="SightLayer"/> has drawn is left out here.
    /// </summary>
    public sealed class WindParks : IDisposable
    {
        /// <summary>Seen this far (m) and at most this many, nearest first: on a PC, and on a phone.</summary>
        public const float Range = 30000f, PhoneRange = 15000f;
        public const int Most = 300, PhoneMost = 120;
        /// <summary>The mesh is built again when the car has moved this far (m): the ground's fall with the distance and the width of the far blades follow.</summary>
        const float Step = 700f;

        static WindTurbine[] table;
        /// <summary>Every turbine in the country (Resources/Sights/WindTurbines.bytes).</summary>
        public static WindTurbine[] All => table ??= Read(Resources.Load<TextAsset>("Sights/WindTurbines")?.bytes ?? Array.Empty<byte>());

        public static WindTurbine[] Read(byte[] b)
        {
            var r = new WindTurbine[b.Length / 12];
            for (int i = 0; i < r.Length; i++)
            {
                int o = i * 12; float height = BitConverter.ToUInt16(b, o + 8) / 10f, rotor = BitConverter.ToUInt16(b, o + 10) / 10f;
                var s = new Geo.Sight { Kind = Geo.SightKind.Turbine, Height = height > 0 ? height : float.NaN, Rotor = rotor > 0 ? rotor : float.NaN };
                float hub = SightRules.HeightOf(s);
                r[i] = new WindTurbine { At = new double2(BitConverter.ToInt32(b, o), BitConverter.ToInt32(b, o + 4)), Hub = hub, Rotor = SightRules.RotorOf(s, hub) };
            }
            return r;
        }

        readonly Transform parent; readonly SightLayer near; readonly FarTerrain far; readonly bool phone;
        readonly Material solid, glow;
        readonly SightMesh mesh = new SightMesh();
        readonly List<(double d, int i)> seen = new List<(double, int)>();
        GameObject go; Mesh body, lights;
        Utm33 built; int builtKey; float next;
        public int Drawn { get; private set; }

        public WindParks(Transform parent, SightLayer near, FarTerrain far, Material solid, Material glow, bool phone)
        { this.parent = parent; this.near = near; this.far = far; this.solid = solid; this.glow = glow; this.phone = phone; }

        /// <summary>Once a second: which turbines are in sight, and the mesh again when they, or the place they are seen from, changed.</summary>
        public void Update(Utm33 eye)
        {
            if (solid == null || far == null || !far.Active || Time.unscaledTime < next) return;
            next = Time.unscaledTime + 1f;
            float range = phone ? PhoneRange : Range; var e = new double2(eye.E, eye.N); var all = All;
            seen.Clear(); int key = 17;
            for (int i = 0; i < all.Length; i++)
            {
                double d = math.distance(all[i].At, e);
                if (d > range || near.Has(new Utm33(all[i].At.x, all[i].At.y))) continue;
                seen.Add((d, i));
                key = key * 31 + (float.IsNaN(far.HeightAt(all[i].At.x, all[i].At.y)) ? -i : i);   // its far ground arrived
            }
            if (key == builtKey && math.distance(e, new double2(built.E, built.N)) < Step) return;
            builtKey = key; built = eye;
            seen.Sort((a, b) => a.d.CompareTo(b.d));
            mesh.Clear(); Drawn = 0;
            foreach (var (d, i) in seen)
            {
                if (Drawn == (phone ? PhoneMost : Most)) break;
                float g = far.HeightAt(all[i].At.x, all[i].At.y); if (float.IsNaN(g)) continue;
                var at = all[i].At - e;
                mesh.FarTurbine(new float3((float)at.x, g - FarTerrain.CurvatureDrop((float)d), (float)at.y), all[i].Hub, all[i].Rotor, SightLayer.WindYaw, SightRules.Hash(i + 1) * 6.2832f, (float)d);
                Drawn++;
            }
            Clear();
            if (Drawn == 0) return;
            body = mesh.Finish("Wind parks"); lights = glow != null ? mesh.FinishGlow("Wind park lights") : null;
            go = new GameObject("Wind parks"); go.transform.SetParent(parent, false); go.transform.position = FloatingOrigin.ToWorld(eye, 0);
            SightLayer.Part(go.transform, "turbines", body, solid, false); SightLayer.Part(go.transform, "glow", lights, glow, false);
            RallyLog.Info($"wind parks: {Drawn} turbines on the skyline, nearest {seen[0].d / 1000:0.0} km, {mesh.Vertices} corners");
        }

        void Clear()
        {
            if (go != null) RallyObjects.Destroy(go);
            if (body != null) RallyObjects.Destroy(body);
            if (lights != null) RallyObjects.Destroy(lights);
            go = null; body = lights = null;
        }

        public void Dispose() => Clear();
    }
}
