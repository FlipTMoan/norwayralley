using System.Collections.Generic;
using NUnit.Framework;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Tests.World
{
    /// <summary>LEARNER at ordinary red lights (2 Jan 2027, <see cref="LearnerLights"/>): it stops before the line, waits, goes on with green or when the gas is pressed again, and never stops in the middle of a junction.</summary>
    public class LearnerLightsTests
    {
        /// <summary>A junction's controller: a line at 200 m for who drives north, a second one 20 m on. Group 0 starts its red+amber at t = 0, is green from 1.5 to 19.5, amber to 22.5, then red to 50 s.</summary>
        static TrafficPlant Junction()
        {
            var p = new TrafficPlant { Id = 7, Kind = PlantKind.Cycle, Centre = new double2(0, 212) };
            foreach (double n in new[] { 200.0, 220 }) p.Lines.Add(new StopLine { Point = new double2(0, n), Dir = new double2(0, 1), Half = 5f });
            return p;
        }

        sealed class Car
        {
            public double N; public float V, Hardest; public double T; public bool Press, Under; public readonly LearnerLights Lights = new LearnerLights(); readonly List<TrafficPlant> plants = new List<TrafficPlant> { Junction() }; readonly List<double2> path = new List<double2>();
            public Car(float kmh, double t, double n = 0) { V = kmh / 3.6f; T = t; N = n; }
            /// <summary>Full gas to <paramref name="top"/> km/h and the game's braking, for so many seconds.</summary>
            public Car Drive(float seconds, float top, int fps = 60)
            {
                float dt = 1f / fps;
                for (int i = 0; i < seconds * fps; i++)
                {
                    path.Clear(); path.Add(new double2(1.5, N)); if (V > 1.4f) for (int k = 1; k < 26; k++) path.Add(new double2(0, N + 6 * k)); else path.Add(new double2(1.5, N + 25));
                    float cap = Lights.Cap(plants, path, V, 7.5f, Press, T, dt, _ => !Under, out float pull); pull = math.max(5f, pull); Hardest = math.max(Hardest, V > cap ? pull : 0f);
                    V = V > cap ? math.max(cap, V - pull * dt) : math.min(math.min(top / 3.6f, cap), V + 4f * dt); N += V * dt; T += dt;
                }
                return this;
            }
        }

        [Test]
        public void ItStopsBeforeTheLineAndGoesOnWithGreen([Values(50f, 90f, 140f)] float kmh, [Values(20, 60)] int fps)
        {
            var car = new Car(kmh, 23) { Press = true }.Drive(20, kmh, fps);   // the gas held all the time
            Assert.That(car.N, Is.InRange(195.0, 198), "its nose behind the line"); Assert.Less(car.V, 0.1f); Assert.IsTrue(car.Lights.Waiting); Assert.LessOrEqual(car.Hardest, 7.5f);
            car.Drive(15, kmh, fps); Assert.Greater(car.N, 260, "green at 51.5 s: on by itself, past the second line too"); Assert.IsFalse(car.Lights.Waiting);
        }

        [Test]
        public void TheGasPressedAgainDrivesOn()
        {
            var car = new Car(50, 23) { Press = true }.Drive(18, 50); Assert.IsTrue(car.Lights.Waiting);
            car.Press = false; car.Drive(2, 50); Assert.IsTrue(car.Lights.Waiting, "the foot off: it stays"); Assert.Less(car.N, 198);
            car.Press = true; car.Drive(6, 50); Assert.Greater(car.N, 230, "on past both lines, still red"); Assert.Less(car.T, 50);
        }

        [Test]
        public void GasPressedWhileItStillDrivesDoesNotCount()
        {
            var car = new Car(50, 23).Drive(5, 50); car.Press = true; car.Drive(13, 50); Assert.That(car.N, Is.InRange(195.0, 198));
        }

        [Test]
        public void InTheJunctionNothingStopsIt()
        {
            // Over the first line on the last amber, red before the second.
            var car = new Car(50, 22.3, 198).Drive(6, 50); Assert.Greater(car.N, 260);
        }

        [Test]
        public void GreenOtherWaysAndOtherLevelsAreLeftAlone()
        {
            Assert.Greater(new Car(50, 2).Drive(17, 50).N, 220, "green"); Assert.AreEqual(0f, new Car(50, 2).Drive(17, 50).Hardest);
            Assert.Greater(new Car(50, 23) { Under = true }.Drive(20, 50).N, 260, "in the tunnel under the junction");
            var plants = new List<TrafficPlant> { Junction() }; var l = new LearnerLights();
            Assert.IsTrue(float.IsPositiveInfinity(l.Cap(plants, new List<double2> { new double2(0, 240), new double2(0, 180) }, 10f, 7.5f, false, 30, 0.02f, _ => true, out _)), "the other way");
            Assert.IsTrue(float.IsPositiveInfinity(l.Cap(plants, new List<double2> { new double2(-30, 195), new double2(30, 205) }, 10f, 7.5f, false, 30, 0.02f, _ => true, out _)), "a road across");
            Assert.IsTrue(float.IsPositiveInfinity(l.Cap(plants, new List<double2> { new double2(9, 180), new double2(9, 210) }, 10f, 7.5f, false, 30, 0.02f, _ => true, out _)), "the road beside");
        }

        [Test]
        public void AmberStopsOnlyWhoStillCan()
        {
            Assert.That(new Car(50, 19.6, 170).Drive(10, 50).N, Is.InRange(195.0, 198)); Assert.Greater(new Car(50, 19.6, 186).Drive(5, 50).N, 220);
        }
    }
}
