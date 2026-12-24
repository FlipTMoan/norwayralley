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
    }
}
