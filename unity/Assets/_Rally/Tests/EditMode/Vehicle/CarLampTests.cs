using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Rally.Vehicle;
using Rally.World;
using UnityEditor;
using UnityEngine;

namespace Rally.Tests.Edit.Vehicle
{
    /// <summary>The garage cars' lamps (CarLampTable, CarLamps; owner 2026-12-26: "the front lights on cars should show. As well as tail lights").</summary>
    public class CarLampTests
    {
        [Test]
        public void EveryCarHasHeadAndTailLampsWhereACarHasThem()
        {
            foreach (var k in Garage.Choosable)
            {
                var lamps = CarLampTable.For(k);
                var spec = CarSpec.For(k);
                Assert.IsTrue(lamps.Any(l => l.Part == CarLampPart.Head), $"{k} head lamps");
                Assert.IsTrue(lamps.Any(l => l.Part == CarLampPart.Tail), $"{k} tail lamps");
                foreach (var l in lamps)
                {
                    Assert.GreaterOrEqual(l.X, l.W * 0.5f, $"{k} {l.Part}: its own side of the car");
                    Assert.Less(l.X + l.W * 0.5f, spec.BodySize.x * 0.5f + 0.06f, $"{k} {l.Part}: on the body");
                    Assert.That(l.Y, Is.InRange(l.Part == CarLampPart.Head ? 0.3f : 0.35f, 1.45f), $"{k} {l.Part}: the height of a lamp (m)");
                    Assert.That(l.W, Is.InRange(0.03f, 0.5f)); Assert.That(l.H, Is.InRange(0.01f, 0.25f));
                }
            }
        }

        [Test]
        public void ANetLiesOnTheOutermostSurfaceAndIgnoresABarInFrontAndAGapBeside()
        {
            var lamp = new CarLamp(CarLampPart.Tail, 0.6f, 0.7f, 0.2f, 0.1f, 0f);
            var t = new List<Vector3>();
            void Wall(float x0, float x1, float y0, float y1, float z)
            {
                t.Add(new Vector3(x0, y0, z)); t.Add(new Vector3(x1, y0, z)); t.Add(new Vector3(x1, y1, z));
                t.Add(new Vector3(x0, y0, z)); t.Add(new Vector3(x1, y1, z)); t.Add(new Vector3(x0, y1, z));
            }
            Wall(-1f, 0.66f, 0f, 1.5f, -2f); Wall(-1f, 0.66f, 0f, 1.5f, -1.9f);   // the tail, a wall inside it, nothing past x 0.66
            Wall(0.5f, 0.7f, 0.73f, 0.76f, -2.5f);                                 // a bar behind it
            Wall(-1f, 1f, 0f, 1.5f, 2f);                                           // the nose
            var z = CarLampTable.Cut(new[] { lamp }, t);
            Assert.AreEqual(2 * CarLampTable.Net, z.Length);
            foreach (float m in z) Assert.AreEqual(-2f, m, 1e-4f);
        }

        [Test]
        public void TheShapesFileKeepsEveryCarToTheMillimetre()
        {
            var a = new[] { 1.234f, -2.0015f, 0f }; var b = new[] { -0.5f };
            var bytes = CarLampTable.Encode(new[] { (CarKind.Volvo240, a), (CarKind.Baja, b) });
            var back = CarLampTable.Decode(bytes, CarKind.Volvo240);
            for (int i = 0; i < a.Length; i++) Assert.AreEqual(a[i], back[i], 0.0006f);
            Assert.AreEqual(-0.5f, CarLampTable.Decode(bytes, CarKind.Baja)[0], 0.0006f);
            Assert.IsNull(CarLampTable.Decode(bytes, CarKind.Mv6));
        }

        [Test]
        public void TheShapesFileFitsTheModelsAndTheTable()
        {
            var bytes = Resources.Load<TextAsset>(CarLampTable.ShapesPath).bytes;
            foreach (var k in Garage.Choosable)
            {
                string path = k == CarKind.Porsche ? "Assets/_Rally/Prefabs/Car_Porsche911.prefab" : $"Assets/_Rally/Prefabs/Car_{k}.prefab";
                var z = CarLampTable.Decode(bytes, k);
                var cut = CarLampTable.Cut(CarLampTable.For(k), CarLampTable.Triangles(AssetDatabase.LoadAssetAtPath<GameObject>(path)));
                Assert.AreEqual(cut.Length, z?.Length, $"{k}: run PreviewCarLamps.Bake");
                for (int i = 0; i < z.Length; i++) Assert.AreEqual(cut[i], z[i], 0.003f, $"{k}: run PreviewCarLamps.Bake");
            }
        }

        [Test]
        public void ACarGetsItsLampsWithoutAnySetting()
        {
            var car = new GameObject("car");
            try
            {
                var l = CarLamps.Fit(car, CarKind.Volvo240, "a test");
                Assert.IsNotNull(l);
                var r = car.GetComponentInChildren<MeshRenderer>();
                Assert.AreEqual("Rally/CarLamps", r.sharedMaterial.shader.name);
                Assert.AreEqual(1, r.sharedMaterials.Length, "one draw");
                Assert.AreEqual(UnityEngine.Rendering.ShadowCastingMode.Off, r.shadowCastingMode);
                var b = r.GetComponent<MeshFilter>().sharedMesh.bounds;
                Assert.Less(b.max.y, 1.2f, "no higher than the car (the camera asks the renderers)");
                var block = new MaterialPropertyBlock();
                r.GetPropertyBlock(block);
                Assert.AreEqual(1f, block.GetVector("_CarLampRear").x, "tail lamps lit from the start");
                l.Show(0f, 1f, true, false, 1f, 0f, 0f, true);
                r.GetPropertyBlock(block);
                Assert.AreEqual(1f, block.GetVector("_CarLampFront").z, "a braking car reddens a dry road");
                l.Show(0f, 1f, false, false, 1f, 0f, 0f, true); r.GetPropertyBlock(block); Assert.AreEqual(0f, block.GetVector("_CarLampFront").z, "tail lamps alone do not");
                l.Show(0f, 1f, true, false, 1f, 0f, 1f, true); r.GetPropertyBlock(block);
                Assert.AreEqual(1f, block.GetVector("_CarLampRear").y, "brake"); Assert.AreEqual(0f, block.GetVector("_CarLampFront").x, "the broken left one");
            }
            finally { Object.DestroyImmediate(car); }
        }

        [Test]
        public void TheBrakeLampsFollowThePedals()
        {
            var forward = new CarState { Gear = 3, VF = 20f };
            Assert.IsTrue(CarLamps.Braking(forward, new CarInput { Brake = 1f }, false));
            Assert.IsFalse(CarLamps.Braking(forward, new CarInput { Throttle = 1f }, false));
            Assert.IsFalse(CarLamps.Braking(forward, new CarInput { Brake = 1f }, true), "held by the countdown");
            var back = new CarState { Gear = CarSim.Reverse, VF = -3f };
            Assert.IsFalse(CarLamps.Braking(back, new CarInput { Brake = 1f }, false), "the brake pedal drives backwards");
            Assert.IsTrue(CarLamps.Braking(back, new CarInput { Throttle = 1f }, false), "and the gas brakes");
            Assert.IsTrue(CarLamps.Reversing(back, default));
            Assert.IsFalse(CarLamps.Reversing(forward, default));
            Assert.IsFalse(CarLamps.Reversing(new CarState { Gear = CarSim.Reverse, VF = 0f }, default), "stopped, the box still in reverse");
        }

        [Test]
        public void ABrokenHeadLampIsDark()
        {
            Assert.AreEqual(0f, CarLamps.HeadLamp(0.6f, true));
            Assert.AreEqual(1f, CarLamps.HeadLamp(0.3f, false));
            Assert.Greater(CarLamps.HeadLamp(0f, true), 1f);
            Assert.Less(CarLamps.HeadLamp(0f, false, 1f), 0.5f, "dipped at night: the road beside a meeting car is seen"); Assert.AreEqual(CarLamps.HeadLamp(0f, true), CarLamps.HeadLamp(0f, true, 1f));
        }

        static bool Brakes(System.Func<float, float> speedAt, float at, float fps = 60f, float round = 0f)
        {
            var s = new CarLampSense();
            for (float t = 0f; t <= at; t += 1f / fps) { float v = speedAt(t); s.Step(round > 0f ? Mathf.Round(v / round) * round : v, 1f / fps); }
            return s.Brake;
        }

        [Test]
        public void AFriendsBrakeLampsAreReadOffItsSpeed([Values(12f, 60f)] float fps)
        {
            Assert.IsTrue(Brakes(t => 25f - 6f * t, 1f, fps), "6 m/s² of braking");
            Assert.IsFalse(Brakes(t => 25f - 1.5f * t, 3f, fps), "rolling out");
            Assert.IsFalse(Brakes(t => 25f, 2f, fps, 0.01f));
            Assert.IsFalse(Brakes(t => 5f + 4f * t, 2f, fps), "speeding up");
            Assert.IsFalse(Brakes(t => t < 1f ? 25f : 0f, 1.5f, fps), "RECOVER is no braking");
            Assert.IsTrue(Brakes(t => Mathf.Max(0f, 10f - 5f * t), 4f, fps), "standing after a stop");
            Assert.IsFalse(Brakes(t => t < 3f ? Mathf.Max(0f, 10f - 5f * t) : 3f * (t - 3f), 5f, fps), "and off again");
        }

        [Test]
        public void AFriendBackingHasAReversingLamp()
        {
            var s = new CarLampSense();
            for (int i = 0; i < 60; i++) s.Step(-0.05f * i, 1f / 60f);
            Assert.IsTrue(s.Reverse); Assert.IsFalse(s.Brake);
            Assert.AreEqual(-2f, Rally.Gameplay.GameController.NoseSpeed(new Rally.Net.GhostPose { Yaw = System.Math.PI / 2, Vx = -2 }), 1e-4f, "nose east, moving west");
        }
    }
}
