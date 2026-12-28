using System;
using System.Collections.Generic;
using NUnit.Framework;
using Rally.Actors;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.Traffic;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Tests.World
{
    /// <summary>
    /// A drawn face without a normal: 0 goes to the shader, normalize(0) is NaN there and the bloom makes a white sun of it (27 Dec 2026, the bridge over the E18 at 59.31, 10.37: a flash over the whole road, in 6 to 13 of 30
    /// pictures). No mesh maker may give one, nor two opposite normals on one face, whose middle is 0.
    /// </summary>
    public class MeshNormalTests
    {
        static void Check(string name, IReadOnlyList<Vector3> v, IReadOnlyList<Vector3> n, IReadOnlyList<int> t, List<string> bad)
        {
            if (n.Count == 0) return;   // drawn without normals (a glow)
            Assert.AreEqual(v.Count, n.Count, name + ": a normal for every corner"); int count = 0; string first = null;
            for (int i = 0; i < t.Count; i += 3)
            {
                int a = t[i], b = t[i + 1], c = t[i + 2];
                if (!(Vector3.Cross(v[b] - v[a], v[c] - v[a]).magnitude > 1e-7f)) continue;   // no area: nothing drawn
                float least = math.min(math.min(n[a].magnitude, n[b].magnitude), n[c].magnitude), most = math.max(math.max(n[a].magnitude, n[b].magnitude), n[c].magnitude);
                float mid = math.min(math.min((n[a] + n[b]).magnitude, (n[b] + n[c]).magnitude), math.min((n[c] + n[a]).magnitude, (n[a] + n[b] + n[c]).magnitude));
                if (least > 0.5f && most < 2f && mid > 0.01f) continue;   // (NaN fails too)
                count++; first ??= $"corners {v[a]} {v[b]} {v[c]} normals {n[a]} {n[b]} {n[c]}";
            }
            if (count > 0) bad.Add($"{name}: {count} faces, first {first}");
        }

        static void Check(string name, Mesh m, List<string> bad, bool keep = false)
        {
            if (m == null) return;
            try { for (int s = 0; s < m.subMeshCount; s++) Check(name, m.vertices, m.normals, m.GetTriangles(s), bad); }
            finally { if (!keep) UnityEngine.Object.DestroyImmediate(m); }
        }

        static IEnumerable<T> All<T>() { foreach (T x in Enum.GetValues(typeof(T))) yield return x; }

        [Test]
        public void NoModelHasAFaceWithoutANormal()
        {
            var bad = new List<string>();
            foreach (var set in TrainSets.All) foreach (var car in set.Cars) for (int level = 0; level < 2; level++) Check("train " + set.Name, TrainMesh.Build(car, level), bad);
            foreach (var k in All<BoatKind>()) foreach (var s in All<BoatState>()) Check($"boat {k} {s}", BoatMesh.Build(k, s, 1, -1), bad);
            Check("pier", BoatMesh.BuildPier(), bad); Check("cradle", BoatMesh.BuildCradle(), bad);
            foreach (var k in All<ShipKind>()) Check("ship " + k, ShipMesh.Hull(k, 1), bad);
            foreach (var p in All<FarmPart>()) Check("farm " + p, FarmMesh.Make(p), bad);
            foreach (var t in VehicleSheet.All) { Check(t.Id + " near", VehicleMesh.Near(t), bad); Check(t.Id + " body", VehicleMesh.Body(t), bad); Check(t.Id + " mid", VehicleMesh.Mid(t), bad); Check(t.Id + " far", VehicleMesh.Far(t), bad); }
            Check("wheel", VehicleMesh.Wheel(true), bad); Check("wheel far", VehicleMesh.Wheel(false), bad);
            foreach (var k in All<PersonKind>()) for (int lod = 0; lod < 3; lod++) Check($"person {k} {lod}", PersonMesh.Build(PersonLook.Of(k, 1, false, false), lod), bad);
            foreach (var k in All<SeaMammal>()) Check("sea mammal " + k, k == SeaMammal.HarbourSeal || k == SeaMammal.GreySeal ? SeaMammalMesh.Seal(k, true, true) : SeaMammalMesh.Body(k, false, false), bad);
            foreach (var k in All<BirdSpecies>()) foreach (var p in new[] { BirdPose.Folded, BirdPose.Glide }) Check($"bird {k} {p}", BirdMesh.Build(k, p), bad);
            for (int m = 0; m < VigelandPark.ModelCount; m++) Check("Vigeland " + (VigelandPark.Model)m, VigelandPark.ModelMesh((VigelandPark.Model)m), bad, true);
            Check("speed camera", SpeedCameraMesh.Build(), bad);
            Check("works house", RoadworksMesh.House(2.4f), bad); Check("works boom", RoadworksMesh.Boom(), bad); Check("works stick", RoadworksMesh.Stick(), bad); Check("works shovel", RoadworksMesh.Shovel(), bad);
            var sight = new SightMesh(); sight.Prism(0f, 1f, 0f, 3f, 8, Color.white); sight.Prism(new float3(5, 0, 0), 0f, 1f, 3f, 8, Color.white); sight.FarTurbine(new float3(20, 0, 0), 90, 120, 0f, 0, 900f); Check("sights", sight.Finish("sights"), bad);
            Assert.IsEmpty(bad, string.Join("\n", bad));
        }

        /// <summary>The bridge's own case: a face two of whose corners are one point, whichever two.</summary>
        [Test]
        public void ABridgeFaceThatNarrowsToAPointHasItsNormal()
        {
            var type = typeof(BridgeMesh).GetNestedType("Buf", System.Reflection.BindingFlags.NonPublic); var quad = type.GetMethod("Quad"); var toMesh = typeof(BridgeMesh).GetMethod("ToMesh", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static, null, new[] { type, typeof(string) }, null);
            var p = new[] { new float3(0, 5, 0), new float3(10, 5, 0), new float3(10, 5, 2), new float3(0, 5, 2) }; var bad = new List<string>();
            for (int same = 0; same < 4; same++) foreach (float up in new[] { 1f, -1f })
            {
                var q = (float3[])p.Clone(); q[(same + 1) % 4] = q[same]; var buf = Activator.CreateInstance(type, true);
                quad.Invoke(buf, new object[] { q[0], q[1], q[2], q[3], new float3(0, up, 0), new Color32(100, 100, 100, 255) });
                var mesh = (Mesh)toMesh.Invoke(null, new[] { buf, "face" }); foreach (var n in mesh.normals) Assert.AreEqual(up, n.y, 1e-3f, $"corners {same} and {(same + 1) % 4} in one point: the normal {n}"); Check("face", mesh, bad);
            }
            Assert.IsEmpty(bad, string.Join("\n", bad));
        }
    }
}
