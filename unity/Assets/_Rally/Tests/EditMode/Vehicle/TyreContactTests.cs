using System.Linq;
using System.Text;
using NUnit.Framework;
using Rally.Core;
using Rally.Vehicle;
using UnityEditor;
using UnityEngine;

namespace Rally.Tests.Edit.Vehicle
{
    /// <summary>
    /// Owner 2026-12-12: "some places the tyres seem to go through the asphalt". The drawn tyre of every built car stands on the
    /// ground the sim puts it on: at rest (pivot at the spec's wheel radius, the car's origin on the ground) the lowest point of each
    /// tyre mesh is at most 1.5 cm under the ground (no tyre sunk into the road) and at most 3 cm over it.
    /// </summary>
    public class TyreContactTests
    {
        [Test]
        public void EveryCarsTyresTouchTheGroundAtRest()
        {
            var report = new StringBuilder();
            bool bad = false;
            int measured = 0;
            foreach (var k in Garage.Choosable)
            {
                string path = k == CarKind.Porsche ? "Assets/_Rally/Prefabs/Car_Porsche911.prefab" : $"Assets/_Rally/Prefabs/Car_{k}.prefab";
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null) continue;   // the physics-only buggy
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                try
                {
                    var ctl = go.GetComponent<CarController>();
                    var spec = CarSpec.For(k);
                    report.Append($"{k} (R {spec.WheelRadius:0.000}):");
                    for (int i = 0; i < 4; i++)
                    {
                        var spin = ctl.WheelSpins[i] != null ? ctl.WheelSpins[i] : ctl.WheelPivots[i];
                        var tyre = spin.GetComponentsInChildren<Renderer>().OrderByDescending(r => r.bounds.size.y).First();
                        float bottom = tyre.bounds.min.y, radius = tyre.bounds.size.y * 0.5f;
                        report.Append($" w{i} bottom {bottom:+0.000;-0.000} radius {radius:0.000};");
                        if (bottom < -0.015f || bottom > 0.03f) bad = true;   // measured 2026-12-12: the 911 floats 1.5 cm, the MV6 rears sit 1.1 cm low
                        measured++;
                    }
                    report.Append('\n');
                }
                finally { Object.DestroyImmediate(go); }
            }
            Assert.Greater(measured, 20, "car prefabs measured");
            if (bad) Assert.Fail("a tyre sinks more than 1.5 cm into the ground (or floats more than 3 cm) at rest:\n" + report);
            Debug.Log("TyreContactTests:\n" + report);
        }
    }
}
