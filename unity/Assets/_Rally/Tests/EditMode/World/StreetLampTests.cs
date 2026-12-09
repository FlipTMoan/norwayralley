using System;
using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Rally.Tests.World
{
    /// <summary>Street lights at night (plan_20261209 §2.3): the photocells, the per-mast stagger, the light pools on the road.</summary>
    public class StreetLampTests
    {
        static SceneState At(double lat, double lon, DateTime utc, float low = 0f)
            => SceneLook.Evaluate(SunPosition.At(lat, lon, utc), DayPalette.Default, WeatherState.Layers(low, low, 0f, 0f, WeatherSource.Chosen, 0f));

        // Lillehammer 61.12 N 10.47 E; Tromsø 69.65 N 18.96 E (UTC times)
        [TestCase(61.12, 10.47, "2026-06-21T11:00:00Z", false, TestName = "Off at a June noon in Lillehammer")]
        [TestCase(61.12, 10.47, "2026-12-09T11:10:00Z", false, TestName = "Off at the low December noon in Lillehammer (sun 6 degrees)")]
        [TestCase(61.12, 10.47, "2026-12-09T14:50:00Z", true, TestName = "On at civil dusk in Lillehammer")]
        [TestCase(61.12, 10.47, "2026-12-09T22:00:00Z", true, TestName = "On at night in Lillehammer")]
        [TestCase(69.65, 18.96, "2026-12-09T10:36:00Z", true, TestName = "On at noon in the polar night of Tromso")]
        [TestCase(69.65, 18.96, "2026-06-20T22:45:00Z", false, TestName = "Off at midnight in the midnight sun of Tromso")]
        public void PhotocellsFollowTheRealSun(double lat, double lon, string utc, bool dark)
        {
            var s = At(lat, lon, DateTime.Parse(utc, null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal));
            Assert.AreEqual(dark, LampSwitch.Dark(s), $"sun {s.Sun.Apparent:0.00}°, EV {s.ExposureEv:0.0}");
        }

        [Test]
        public void ThresholdsAreTheSunUnderHalfADegreeOrEvUnder8()
        {
            Assert.IsFalse(LampSwitch.Dark(-0.4f, 12f));
            Assert.IsTrue(LampSwitch.Dark(-0.6f, 12f));
            Assert.IsTrue(LampSwitch.Dark(5f, 7.9f), "a dark overcast afternoon");
            Assert.IsFalse(LampSwitch.Dark(5f, 8.1f));
        }

        [Test]
        public void AnOvercastSkySwitchesThemOnEarlier()
        {
            // Lillehammer 9 December: find the first minute after noon each sky is dark enough
            DateTime First(float cloud)
            {
                for (var t = new DateTime(2026, 12, 9, 11, 10, 0, DateTimeKind.Utc); ; t = t.AddMinutes(1))
                    if (LampSwitch.Dark(At(61.12, 10.47, t, cloud))) return t;
            }
            Assert.Less(First(1f), First(0f));
        }

        [Test]
        public void GlowRunsOverTwentySecondsAndSnapsOnAJump()
        {
            float g = 0f;
            for (int i = 0; i < 100; i++) g = LampSwitch.Step(g, true, 0.1f, false);
            Assert.AreEqual(0.5f, g, 1e-4f, "10 s: half way");
            for (int i = 0; i < 100; i++) g = LampSwitch.Step(g, true, 0.1f, false);
            Assert.AreEqual(1f, g, 1e-4f);
            g = LampSwitch.Step(g, true, 5f, false);
            Assert.AreEqual(1f, g, "never past 1");
            Assert.AreEqual(0f, LampSwitch.Step(1f, false, 0.016f, true), "a jump to noon: off at once");
            Assert.AreEqual(1f, LampSwitch.Step(0f, true, 0.016f, true));
            Assert.AreEqual(0f, LampSwitch.Step(float.NaN, false, 0.016f, false), "never stuck on NaN");
            Assert.AreEqual(0f, LampSwitch.Step(0.01f, false, 1f, false), "never under 0");
        }

        [Test]
        public void EveryMastIsOffAtZeroAndOnAtOneAndTheyStagger()
        {
            var rnd = new System.Random(7);
            var at = new List<float>();
            for (int i = 0; i < 2000; i++)
            {
                double e = 250000 + rnd.NextDouble() * 20000, n = 6780000 + rnd.NextDouble() * 20000;
                float a = LampSwitch.MastAt(e, n);
                Assert.AreEqual(a, LampSwitch.MastAt(e, n), "stable");
                Assert.GreaterOrEqual(a, 0f); Assert.LessOrEqual(a, 1f - LampSwitch.Fade);
                Assert.AreEqual(0f, LampSwitch.Mast(0f, a), "off at glow 0");
                Assert.AreEqual(1f, LampSwitch.Mast(1f, a), 1e-5f, "on at glow 1");
                at.Add(a);
            }
            // spread over the whole run: every tenth of the 20 s switches some masts
            var buckets = new int[10];
            foreach (var a in at) buckets[math.min(9, (int)(a / (1f - LampSwitch.Fade) * 10))]++;
            foreach (var b in buckets) Assert.Greater(b, 120, "spread evenly");
            // two masts 40 m apart on the same street switch at different moments
            Assert.AreNotEqual(LampSwitch.MastAt(257000, 6781000), LampSwitch.MastAt(257040, 6781000));
        }

        // ---- light pools -------------------------------------------------------------------------------------

        static readonly Utm33 Origin = new Utm33(256000, 6780000);

        /// <summary>A road along E at N = 6781000: rising 6 % eastwards, banked 6 % across, crowned 6 cm over its 5 m half width.</summary>
        static float Road(Utm33 p)
        {
            double across = p.N - 6781000;
            double crown = math.abs(across) < 5 ? 0.06 * (1 - across * across / 25) : 0;
            return (float)(100 + 0.06 * (p.E - 257000) + 0.06 * across + crown);
        }

        static LightPost Post(double e) => new LightPost { Id = 1, Position = new Utm33(e, 6780993), ToRoad = new double2(0, 1), Height = 8, Arm = 2 };

        [Test]
        public void PoolLiesOnASlopedBankedRoadAFewCentimetresUp()
        {
            var mesh = LightMesh.BuildPools(new[] { Post(257000), Post(257040) }, Origin, Road);
            try
            {
                var v = mesh.vertices; var t = mesh.triangles;
                Assert.AreEqual(2 * LightMesh.PoolAlongN * LightMesh.PoolAcrossN, v.Length);
                Utm33 U(Vector3 p) => new Utm33(Origin.E + p.x, Origin.N + p.z);
                foreach (var p in v)
                    Assert.AreEqual(LightMesh.PoolLift, p.y - Road(U(p)), 1e-3f, "every vertex the lift over the drawn ground");
                for (int i = 0; i < t.Length; i += 3)
                {
                    Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
                    Assert.Greater(Vector3.Cross(b - a, c - a).y, 0f, "faces up");
                    foreach (var w in new[] { (a + b + c) / 3, (a + b) / 2, (b + c) / 2, (a + c) / 2 })
                    {
                        float above = w.y - Road(U(w));
                        Assert.Greater(above, 0.005f, "never under the crowned road between samples");
                        Assert.Less(above, 0.10f, "never floating");
                    }
                }
                // centred under the head, towards the road; long along the road
                var b0 = mesh.bounds;
                Assert.Greater(b0.size.x, b0.size.z * 2.5f, "two ellipses along the road (E)");
                Assert.Greater(b0.center.z, 993f + 2f, "beyond the mast's foot, over the road");
                var uv = new List<Vector3>(); mesh.GetUVs(0, uv);
                Assert.AreEqual(LampSwitch.MastAt(257000, 6780993), uv[0].z, 1e-6f, "the mast's switch point, as its head");
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        [Test]
        public void LampHeadCarriesItsMastsSwitchPoint()
        {
            var mesh = LightMesh.Build(new[] { Post(257000) }, Origin, Road);
            try
            {
                var uv = new List<Vector2>(); mesh.GetUVs(0, uv);
                var c = mesh.colors;
                for (int i = 0; i < c.Length; i++)
                    if (c[i].a > 0.95f) Assert.AreEqual(LampSwitch.MastAt(257000, 6780993), uv[i].y, 1e-6f);
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        [Test]
        public void OneDrawForMastsAndOneForPoolsPerTileAndPoolsOnlyAtNight()
        {
            var key = new TileKey(TileKind.Coarse, 125, 3311);
            var root = new GameObject("street lamp test");
            var layer = new LightLayer(root.transform, null, Road);
            var tunnel = new Material(Shader.Find("Rally/Tunnel"));
            try
            {
                var posts = new List<LightPost>();
                for (int i = 0; i < 20; i++) posts.Add(Post(256100 + i * 40));
                layer.SetTile(key, posts);
                var noon = At(61.12, 10.47, new DateTime(2026, 6, 21, 11, 0, 0, DateTimeKind.Utc));
                var night = At(61.12, 10.47, new DateTime(2026, 12, 9, 22, 0, 0, DateTimeKind.Utc));
                layer.UpdateGlow(noon, 0.02f);
                layer.BuildAll(new Utm33(256500, 6781000));
                var renderers = root.GetComponentsInChildren<MeshRenderer>(true);
                Assert.AreEqual(2, renderers.Length, "20 masts: one mesh for the masts, one for the pools");
                foreach (var r in renderers) Assert.AreEqual(1, r.GetComponent<MeshFilter>().sharedMesh.subMeshCount);
                var pools = Array.Find(renderers, r => r.sharedMaterial.shader.name == "Rally/LightPool");
                Assert.IsNotNull(pools);
                Assert.AreEqual(20 * LightMesh.PoolAlongN * LightMesh.PoolAcrossN, pools.GetComponent<MeshFilter>().sharedMesh.vertexCount);
                Assert.IsFalse(pools.gameObject.activeInHierarchy, "no pool draw by day");
                Assert.AreEqual(0f, layer.Glow);
                Assert.AreEqual(1f, Array.Find(renderers, r => r != pools).sharedMaterial.GetFloat("_StreetLamp"), "the heads switch");
                Assert.AreEqual(0f, tunnel.GetFloat("_StreetLamp"), "tunnel lamps (and signals) stay lit");

                layer.UpdateGlow(night, 0.02f);
                Assert.AreEqual(1f, layer.Glow, "a jump to night: on at once");
                Assert.IsTrue(pools.gameObject.activeInHierarchy);
                Assert.AreEqual(1f, Shader.GetGlobalFloat("_StreetLampGlow"));

                // dawn with the clock running: the sun creeps up, the glow runs down over 20 s
                var dawn = night; dawn.Sun = new Sun(0, 1.0, 120, -23); dawn.ExposureEv = 9f;
                var before = night; before.Sun = new Sun(0, 0.8, 120, -23);
                layer.UpdateGlow(before, 0.02f);   // a jump (night → 0.8°), still dark by the night's EV
                Assert.AreEqual(1f, layer.Glow);
                layer.UpdateGlow(dawn, 10f);
                Assert.AreEqual(0.5f, layer.Glow, 1e-4f, "half the masts off after 10 s");
                layer.UpdateGlow(dawn, 10f);
                Assert.AreEqual(0f, layer.Glow);
                Assert.IsFalse(pools.gameObject.activeInHierarchy);
            }
            finally { layer.Dispose(); Object.DestroyImmediate(tunnel); Object.DestroyImmediate(root); }
        }
    }
}
