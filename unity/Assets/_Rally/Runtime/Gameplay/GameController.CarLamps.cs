using System;
using Rally.Core;
using Rally.Net;
using Rally.Vehicle;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Gameplay
{
    /// <summary>
    /// The lamps of the cars a player sees from outside (owner 2026-12-26: "When dark the front lights on cars should show. As well as tail
    /// lights"): <see cref="CarLamps"/> put on the player's car in SpawnCar, on every opponent in OpponentView and on a friend's car the
    /// first time it is placed (GhostCarView.Placed), so none depends on a setting. Every frame each gets what it does and how dark it is where it
    /// stands (night, dusk, a tunnel). The player's brake lamps follow the pedals; the others' their slowing down (the state packet has no pedals).
    /// The traffic has lamps of its own (Rally/TrafficBody).
    /// </summary>
    public sealed partial class GameController
    {
        CarLamps carLamps;
        CarEffects carEffects;
        CarLamps[] oppLamps;

        /// <summary>SpawnCar: after TunnelShade has listed the car's own renderers.</summary>
        void FitCarLamps()
        {
            carLamps = CarLamps.Fit(car.gameObject, car.Kind, "the player's car");
            carEffects = car.GetComponent<CarEffects>();
        }

        void UpdateCarLamps(float dt)
        {
            CarLamps.Plain = nearDetail || !QualityLadder.IsOn(QualityFeature.FullTraffic);
            if (car != null && carLamps != null)
            {
                ref var s = ref car.State;
                float daylight = tunnelShade != null ? tunnelShade.Daylight : 1f;
                bool high = carEffects != null && carEffects.Beam == HeadlightRule.Beam.High;
                carLamps.Show(CarLamps.HeadLamp(s.Damage.LightsL, high), CarLamps.HeadLamp(s.Damage.LightsR, high), CarLamps.Braking(s, car.LastInput, car.Frozen), CarLamps.Reversing(s, car.LastInput),
                    LampDark(daylight), LampMist(), LampWet(daylight), s.Grounded);
            }
            if (race == null || oppLamps == null) return;
            for (int i = 0; i < race.Cars.Length; i++)
            {
                if (oppLamps[i] == null || !oppViews[i].activeSelf) continue;
                var c = race.Cars[i];
                ShowSensed(oppLamps[i], c.State.VF, c.State.Damage, c.State.VisualPos, c.State.Grounded || !c.Physics, dt);
            }
        }

        /// <summary>GhostCarView.Placed: a friend's car in this frame's place.</summary>
        void FriendCarLamps(GameObject go, GhostPose pose)
        {
            if (!go.TryGetComponent<CarLamps>(out var l))
            {
                if (!go.TryGetComponent<CarController>(out var ctl) || (l = CarLamps.Fit(go, ctl.Kind, "friends' cars")) == null) return;
            }
            ShowSensed(l, NoseSpeed(pose), default, go.transform.position, true, Time.deltaTime);
        }

        /// <summary>A friend's speed along its nose (m/s, minus: backwards) from the wire's velocity (x east, z south; yaw 0 south, π/2 east). Pure, for tests.</summary>
        public static float NoseSpeed(in GhostPose p) => (float)(p.Vx * Math.Sin(p.Yaw) + p.Vz * Math.Cos(p.Yaw));

        void ShowSensed(CarLamps l, float speed, in CarDamage damage, float3 at, bool grounded, float dt)
        {
            l.Sense.Step(speed, dt);
            TunnelSpot spot = default;
            bool inTube = world != null && world.TunnelAt(at.xz, out spot);
            float daylight = TunnelShade.DaylightAt(inTube, spot, at.y);
            l.Show(CarLamps.HeadLamp(damage.LightsL, false), CarLamps.HeadLamp(damage.LightsR, false), l.Sense.Brake, l.Sense.Reverse,
                LampDark(daylight), LampMist(), LampWet(daylight), grounded);
        }

        /// <summary>How dark it is for a lamp 0..1: the scene's own darkness, or the tunnel's.</summary>
        static float LampDark(float daylight) => math.max(WindowLights.Darkness(SceneState.Current.ExposureEv), 1f - daylight);

        /// <summary>How wet the road under a car is, 0..1 (GameController.RoadsideWinter); dry in a tunnel.</summary>
        float LampWet(float daylight) => roadWeather.x * daylight;

        /// <summary>Fog and thick snow or rain round the lamps, 0..1.</summary>
        static float LampMist() => math.saturate((SceneState.Current.FogDensityScale - 1f) / SceneLook.FogThickening);
    }
}
