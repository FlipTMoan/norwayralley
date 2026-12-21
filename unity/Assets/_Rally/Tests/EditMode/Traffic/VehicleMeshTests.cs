using NUnit.Framework;
using Rally.Traffic;
using UnityEngine;

namespace Rally.Tests.Traffic
{
    /// <summary>The traffic roster and its procedural bodies (tasks/plan_20261212_traffic.md P0): sizes from the sheet, triangle budgets, outward
    /// faces, generic plates.</summary>
    public class VehicleMeshTests
    {
        [Test]
        public void SheetRowsAreConsistentAndSharesSumToOne()
        {
            foreach (var group in new[] { VehicleSheet.Cars, VehicleSheet.Vans })
            {
                float sum = 0;
                foreach (var t in group)
                {
                    sum += t.Share;
                    Assert.Greater(t.RearOverhang, 0.4f, t.Id);
                    Assert.Greater(t.FrontOverhang, 0.5f, t.Id);
                    Assert.Less(t.BonnetHeight, t.Height - 0.3f, t.Id);
                    Assert.Less(t.BonnetLength + t.ScreenRun + t.RoofLength, t.Length - 0.1f, t.Id + ": the cabin fits the body");
                    Assert.Greater(t.Mass, 1000f, t.Id);
                }
                Assert.AreEqual(1f, sum, 1e-4f);
            }
            float cs = 0; foreach (var c in VehicleSheet.Colours) cs += c.share;
            Assert.AreEqual(1f, cs, 1e-4f);
            Assert.AreEqual(10, VehicleSheet.All.Length, "C1–C8 and V1–V2 in this phase");
            Assert.AreSame(VehicleSheet.Cars[0], VehicleSheet.Pick(VehicleSheet.Cars, 0f));
            Assert.AreSame(VehicleSheet.Cars[7], VehicleSheet.Pick(VehicleSheet.Cars, 0.9999f));
        }

        [Test]
        public void BodiesMatchTheSheetAndKeepTheTriangleBudget()
        {
            var wheel = VehicleMesh.Wheel();
            Assert.LessOrEqual(VehicleMesh.Triangles(wheel), 120, "wheel");
            Object.DestroyImmediate(wheel);
            var centres = new Vector3[4];
            foreach (var t in VehicleSheet.All)
            {
                var body = VehicleMesh.Body(t);
                var far = VehicleMesh.Far(t);
                try
                {
                    Assert.LessOrEqual(VehicleMesh.Triangles(body), 350, t.Id + " body (LOD0 and LOD1)");
                    Assert.LessOrEqual(VehicleMesh.Triangles(far), 40, t.Id + " LOD2");
                    var b = body.bounds;
                    Assert.AreEqual(t.Length, b.size.z, 0.03f, t.Id + " length");
                    Assert.AreEqual(t.Width, b.size.x, 0.03f, t.Id + " width");
                    Assert.AreEqual(t.Height, b.max.y, 0.03f, t.Id + " height");
                    Assert.AreEqual(0f, b.center.z, 0.03f, t.Id + " origin under the middle of the body");
                    // Every triangle's front face is its normal's side (cull back draws the outside).
                    var v = body.vertices; var n = body.normals; var tri = body.triangles;
                    for (int i = 0; i < tri.Length; i += 3)
                    {
                        var c = Vector3.Cross(v[tri[i + 1]] - v[tri[i]], v[tri[i + 2]] - v[tri[i]]);
                        Assert.Greater(Vector3.Dot(c, n[tri[i]]), 0f, $"{t.Id} triangle {i / 3} wound against its normal");
                    }
                    // Outward: the side faces' normals point away from the centre line.
                    int sideOut = 0, side = 0;
                    for (int i = 0; i < tri.Length; i += 3)
                    {
                        var nn = n[tri[i]];
                        if (Mathf.Abs(nn.x) < 0.7f) continue;
                        side++;
                        var mid = (v[tri[i]] + v[tri[i + 1]] + v[tri[i + 2]]) / 3f;
                        if (mid.x * nn.x > 0) sideOut++;
                    }
                    Assert.AreEqual(side, sideOut, t.Id + " side faces face out");
                    VehicleMesh.Wheels(t, centres, out var scale);
                    foreach (var w in centres)
                    {
                        Assert.AreEqual(t.WheelRadius, w.y, 1e-4f, t.Id + " wheels stand on the ground");
                        Assert.Less(Mathf.Abs(w.z) + t.WheelRadius, t.Length * 0.5f, t.Id + " wheels inside the body's length");
                        Assert.LessOrEqual(Mathf.Abs(w.x) + scale.x * 0.5f, t.Width * 0.5f + 0.04f, t.Id + " wheels within the body's width");
                    }
                }
                finally { Object.DestroyImmediate(body); Object.DestroyImmediate(far); }
            }
        }

        [Test]
        public void PlatesAreGenericNeverRealRegistrations()
        {
            for (uint s = 0; s < 2000; s += 7)
            {
                foreach (bool el in new[] { false, true })
                {
                    var p = VehicleSheet.Plate(el, s);
                    StringAssert.IsMatch(@"^[A-Z]{2} 0\d{4}$", p);
                    Assert.AreEqual(el, p[0] == 'E', p + (el ? ": E-series on an EV" : ": no E-series on a fuel car"));
                }
            }
        }
    }
}
