using System.Reflection;
using NUnit.Framework;
using Rally.Presentation;
using UnityEngine;

namespace Rally.Tests.Edit.Gameplay
{
    /// <summary>The first drive opens paused behind the welcome card: the chase camera stands behind the car in that picture already (2026-12-24).</summary>
    public class CameraRigTests
    {
        [Test]
        public void APausedNewCarHasTheCameraBehindIt()
        {
            float scale = Time.timeScale;
            var car = new GameObject("car");
            var eye = new GameObject("eye", typeof(Camera));
            try
            {
                var rig = eye.AddComponent<CameraRig>();
                rig.KeysOff = true;
                var frame = typeof(CameraRig).GetMethod("LateUpdate", BindingFlags.NonPublic | BindingFlags.Instance);
                Time.timeScale = 0f;
                rig.Target = car.transform;
                frame.Invoke(rig, null);
                car.transform.SetPositionAndRotation(new Vector3(40f, 3f, -7f), Quaternion.Euler(0f, 90f, 0f));   // put on its spot while paused
                frame.Invoke(rig, null);
                var local = car.transform.InverseTransformPoint(eye.transform.position);
                Assert.AreEqual(0f, local.x, 0.01f, "straight behind");
                Assert.AreEqual(-rig.ChaseBack, local.z, 0.01f);
                Assert.AreEqual(rig.ChaseUp, local.y, 0.01f);
                var ahead = car.transform.InverseTransformDirection(eye.transform.forward);
                Assert.AreEqual(0f, ahead.x, 0.01f, "looks along the car: its placing is not read as speed");
                Assert.Greater(ahead.z, 0.9f);
            }
            finally
            {
                Time.timeScale = scale;
                Object.DestroyImmediate(eye);
                Object.DestroyImmediate(car);
            }
        }

        /// <summary>Vålerenga, 59.90163, 10.78256 (2026-12-24): two tunnels cross and the camera was held under the roof of the lower one, under the car's floor.</summary>
        [Test]
        public void WhereTwoTunnelsCross_TheCameraAsksAtTheCarsLevel()
        {
            float scale = Time.timeScale, level = float.NaN;
            var car = new GameObject("car"); var eye = new GameObject("eye", typeof(Camera));
            try
            {
                var rig = eye.AddComponent<CameraRig>(); rig.KeysOff = true;
                rig.Level = y => { float was = level; level = y; return was; };
                rig.Tunnel = (Unity.Mathematics.float2 xz, out Rally.Core.TunnelSpot spot) =>
                {
                    float floor = level > 5f ? 8f : 0f;   // no level: the lower one
                    spot = new Rally.Core.TunnelSpot { Floor = floor, Roof = floor + 6f, Crown = floor + 6f, Half = 5f, Centre = xz, Tangent = new Unity.Mathematics.float2(0, 1) };
                    return true;
                };
                Time.timeScale = 0f;
                car.transform.position = new Vector3(0f, 8f, 0f); rig.Target = car.transform;
                typeof(CameraRig).GetMethod("LateUpdate", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(rig, null);
                Assert.Greater(eye.transform.position.y, 8.5f, "over the car's own floor");
                Assert.IsNaN(level, "and the world has its own answer again afterwards");
            }
            finally { Time.timeScale = scale; Object.DestroyImmediate(eye); Object.DestroyImmediate(car); }
        }

        /// <summary>A car just inside a tunnel's mouth: the camera behind it, in the open, stays there (it went into the car); in the rock it comes to the car.</summary>
        [Test]
        public void AtATunnelsMouth_TheCameraIsPulledInFromTheRockOnly([Values(0f, 30f)] float groundBehind)
        {
            float scale = Time.timeScale;
            var car = new GameObject("car"); var eye = new GameObject("eye", typeof(Camera));
            try
            {
                var rig = eye.AddComponent<CameraRig>(); rig.KeysOff = true;
                rig.Tunnel = (Unity.Mathematics.float2 xz, out Rally.Core.TunnelSpot spot) =>
                {
                    spot = new Rally.Core.TunnelSpot { Floor = 0f, Roof = 6f, Crown = 6f, Half = 5f, Centre = xz, Tangent = new Unity.Mathematics.float2(0, 1) };
                    return xz.y > 0f;   // the portal at z 0
                };
                rig.GroundHeight = xz => xz.y > 0f ? 0f : groundBehind;
                Time.timeScale = 0f;
                car.transform.position = new Vector3(0f, 0f, 2f); rig.Target = car.transform;
                typeof(CameraRig).GetMethod("LateUpdate", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(rig, null);
                if (groundBehind == 0f) Assert.AreEqual(2f - rig.ChaseBack, eye.transform.position.z, 0.01f, "in the open behind the portal");
                else Assert.Greater(eye.transform.position.z, 0f, "out of the rock");
            }
            finally { Time.timeScale = scale; Object.DestroyImmediate(eye); Object.DestroyImmediate(car); }
        }
    }
}
