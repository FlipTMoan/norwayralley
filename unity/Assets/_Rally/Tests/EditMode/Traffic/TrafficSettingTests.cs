using NUnit.Framework;
using Rally.Gameplay;
using Rally.Traffic;

namespace Rally.Tests.Traffic
{
    /// <summary>The TRAFFIC setting in links (<c>&amp;traffic=off|low|normal</c>), its caps and the lamps the view draws (tasks/plan_20261212_traffic.md P1).</summary>
    public class TrafficSettingTests
    {
        [Test]
        public void LinkParameterAndCaps()
        {
            Assert.IsNull(GameController.TrafficFromQuery("?seed=beef&t=12"));
            Assert.AreEqual(TrafficLevel.Normal, GameController.TrafficFromQuery("?seed=beef&traffic=normal"));
            Assert.AreEqual(TrafficLevel.Low, GameController.TrafficFromQuery("traffic=low&x=1"));
            Assert.AreEqual(TrafficLevel.Off, GameController.TrafficFromQuery("?traffic=off"));
            Assert.IsNull(GameController.TrafficFromQuery("?traffic=lots"));
            Assert.AreEqual(TrafficLevel.Normal, GameController.TrafficDefault, "owner 2026-12-24");
            Assert.AreEqual(32, GameController.TrafficCap(TrafficLevel.Normal));
            Assert.AreEqual(12, GameController.TrafficCap(TrafficLevel.Low));
            Assert.AreEqual(0, GameController.TrafficCap(TrafficLevel.Off));
        }

        [Test]
        public void LimitsFollowThePhoneBudgetAndTheQualityLadder()
        {
            var full = GameController.TrafficLimits(TrafficLevel.Normal, false, 0);
            Assert.AreEqual((32, TrafficSim.SpawnMax, 300f, 1000f), full, "desktop, all on: as before the ladder");
            var phone = GameController.TrafficLimits(TrafficLevel.Normal, true, 0);
            Assert.AreEqual(16, phone.cap, "phone budget: half the cars");
            Assert.Less(phone.reach, full.reach, "and a smaller ring");
            Assert.Less(phone.farM, full.farM);
            Assert.AreEqual(6, GameController.TrafficLimits(TrafficLevel.Low, true, 0).cap);
            int halved = (int)Rally.Core.QualityFeature.FullTraffic + 1;
            var h = GameController.TrafficLimits(TrafficLevel.Normal, false, halved);
            Assert.AreEqual(16, h.cap, "QUALITY full traffic off: half the cars");
            Assert.AreEqual(120f, h.nearM, "and boxes beyond 120 m");
            Assert.AreEqual(1000f, h.farM);
            var f = GameController.TrafficLimits(TrafficLevel.Normal, false, (int)Rally.Core.QualityFeature.FarTraffic + 1);
            Assert.AreEqual(300f, f.farM, "QUALITY far traffic off: none drawn beyond 300 m");
            Assert.AreEqual(600f, f.reach);
            Assert.LessOrEqual(f.nearM, f.farM);
            Assert.AreEqual(8, GameController.TrafficLimits(TrafficLevel.Normal, true, Rally.Core.QualityLadder.Steps).cap, "phone + LOW: a quarter");
            Assert.AreEqual(0, GameController.TrafficLimits(TrafficLevel.Off, false, 0).cap);
        }

        [Test]
        public void LampsFollowTheVehicle()
        {
            var c = new TrafficCar { Alive = true, V = 20, A = 0 };
            Assert.AreEqual(1f, TrafficView.Lamps(c, 0).x, "dipped beams always on (required in Norway day and night)");
            Assert.AreEqual(0f, TrafficView.Lamps(c, 0).y);
            c.A = -1f;
            Assert.AreEqual(1f, TrafficView.Lamps(c, 0).y, "brake lights under −0.5 m/s²");
            c.A = 0; c.Indicator = -1;
            Assert.AreEqual(1f, TrafficView.Lamps(c, 0.1).z, "left indicator on…");
            Assert.AreEqual(0f, TrafficView.Lamps(c, 0.5).z, "…and off: it blinks");
            Assert.AreEqual(0f, TrafficView.Lamps(c, 0.1).w);
            c.State = CarState.Crashed;
            var h = TrafficView.Lamps(c, 0.1);
            Assert.AreEqual(1f, h.z); Assert.AreEqual(1f, h.w, "hazards when crashed");
        }

        [Test]
        public void TheBodyMaterialIsAnAssetWithInstancingSoTheBuildKeepsItsVariants()
        {
            var m = UnityEngine.Resources.Load<UnityEngine.Material>(TrafficView.MaterialPath);
            Assert.IsNotNull(m, "a material asset in Resources (a runtime-only material loses the instancing variants in a build)");
            Assert.IsTrue(m.enableInstancing);
            Assert.AreEqual("Rally/TrafficBody", m.shader.name);
        }

        [Test]
        public void CarsStandOnTheDrawnRoadNotInIt()
        {
            Assert.AreEqual(100f + Rally.Core.RoadConstants.RoadLift + Rally.Core.RoadConstants.RoadRibbonLift + Rally.Core.RoadConstants.RoadCrown, TrafficView.RoadTop(100f), 1e-4f);
        }

        [Test]
        public void CarsAreSaltyWhenTheRoadHasItsWinter()
        {
            var summer = TrafficView.Dirt(new UnityEngine.Vector4(-3f, 0f, -2f, 0f), 100f); var winter = TrafficView.Dirt(new UnityEngine.Vector4(1f, 0f, 1f, 0f), 100f);
            Assert.AreEqual(summer, TrafficView.Dirt(UnityEngine.Vector4.zero, 0f), "before the season is known: summer");
            Assert.Less(summer.w, 0.3f); Assert.Greater(winter.w, 0.6f); Assert.Greater(winter.x, summer.x * 2f, "salt is pale");
        }

        [Test]
        public void GhostsBecomeObstaclesAfterThePlayerWithTheirSpeed()
        {
            var o = Rally.Core.FloatingOrigin.Origin;
            var ghosts = new System.Collections.Generic.List<(UnityEngine.Vector3, UnityEngine.Vector3, int)> { (new UnityEngine.Vector3(10, 0, 20), new UnityEngine.Vector3(0, 0, 1), 0) };
            var was = new System.Collections.Generic.List<Unity.Mathematics.double2>();
            var obs = new System.Collections.Generic.List<TrafficObstacle> { new TrafficObstacle { HalfLength = 2 } };   // the player first
            GameController.AddGhostObstacles(ghosts, was, 0.1f, obs);
            Assert.AreEqual(2, obs.Count, "the player stays first, the ghost after");
            Assert.AreEqual(o.E + 10, obs[1].Position.x, 1e-3); Assert.AreEqual(o.N + 20, obs[1].Position.y, 1e-3);
            Assert.AreEqual(0.0, Unity.Mathematics.math.length(obs[1].Velocity), 1e-6, "a new ghost: speed unknown");
            ghosts[0] = (new UnityEngine.Vector3(10, 0, 22), new UnityEngine.Vector3(0, 0, 1), 0);   // 2 m in 0.1 s north
            obs.RemoveRange(1, 1);
            GameController.AddGhostObstacles(ghosts, was, 0.1f, obs);
            Assert.AreEqual(20.0, obs[1].Velocity.y, 1e-3, "20 m/s from the frame before");
            Assert.AreEqual(1.0, obs[1].Forward.y, 1e-6);
            Assert.AreEqual(1, was.Count);
        }
    }
}
