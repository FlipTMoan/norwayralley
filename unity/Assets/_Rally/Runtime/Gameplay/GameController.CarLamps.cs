using System;
using System.Collections.Generic;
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
        BeamDip playerDip;
        /// <summary>Pictures (-previewMeet): the player meets somebody, or not, whatever the lists say.</summary>
        public static bool? MeetingHeld;
        /// <summary>The cars besides the traffic this frame, for whoever has to dip: the player's first, then the opponents or the friends.</summary>
        readonly List<(double2 at, float2 way)> beamCars = new List<(double2, float2)>(12);
        readonly List<(Vector3 pos, Vector3 fwd, int paint)> beamGhosts = new List<(Vector3, Vector3, int)>();

        /// <summary>SpawnCar: after TunnelShade has listed the car's own renderers.</summary>
        void FitCarLamps()
        {
            carLamps = CarLamps.Fit(car.gameObject, car.Kind, "the player's car");
            carEffects = car.GetComponent<CarEffects>();
        }

        void UpdateCarLamps(float dt)
        {
            ListBeamCars();
            CarLamps.Plain = nearDetail || !QualityLadder.IsOn(QualityFeature.FullTraffic);
            if (car != null && carLamps != null)
            {
                ref var s = ref car.State;
                float daylight = tunnelShade != null ? tunnelShade.Daylight : 1f, dark = LampDark(daylight);
                bool meeting = MeetingHeld ?? playerDip.Step(BeamDark && MeetsAnyone(0, playerDip.Dipped), dt);
                if (carEffects != null) carEffects.Meeting = meeting;
                bool high = carEffects != null && carEffects.Beam == HeadlightRule.Beam.High;
                carLamps.Show(CarLamps.HeadLamp(s.Damage.LightsL, high, dark), CarLamps.HeadLamp(s.Damage.LightsR, high, dark), CarLamps.Braking(s, car.LastInput, car.Frozen), CarLamps.Reversing(s, car.LastInput),
                    dark, LampMist(), LampWet(daylight), s.Grounded);
            }
            if (race == null || oppLamps == null) return;
            for (int i = 0; i < race.Cars.Length; i++)
            {
                if (oppLamps[i] == null || !oppViews[i].activeSelf) continue;
                var c = race.Cars[i];
                ShowSensed(oppLamps[i], c.State.VF, c.State.Damage, c.State.VisualPos, c.State.Grounded || !c.Physics, dt, i + 1);
            }
        }

        /// <summary>GhostCarView.Placed: a friend's car in this frame's place.</summary>
        void FriendCarLamps(GameObject go, GhostPose pose)
        {
            if (!go.TryGetComponent<CarLamps>(out var l))
            {
                if (!go.TryGetComponent<CarController>(out var ctl) || (l = CarLamps.Fit(go, ctl.Kind, "friends' cars")) == null) return;
            }
            float3 at = go.transform.position; int me = 0;
            for (int i = 1; i < beamCars.Count; i++) if (math.distancesq(beamCars[i].at, Utm(at)) < 25.0) { me = i; break; }   // himself in the list, as it was a frame ago
            ShowSensed(l, NoseSpeed(pose), default, at, true, Time.deltaTime, me);
        }

        /// <summary>A friend's speed along its nose (m/s, minus: backwards) from the wire's velocity (x east, z south; yaw 0 south, π/2 east). Pure, for tests.</summary>
        public static float NoseSpeed(in GhostPose p) => (float)(p.Vx * Math.Sin(p.Yaw) + p.Vz * Math.Cos(p.Yaw));

        /// <summary>The high beam's darkness (HeadlightRule).</summary>
        static bool BeamDark => SceneState.Current.ExposureEv < HeadlightRule.HighBelowEv;
        static double2 Utm(float3 w) { var u = FloatingOrigin.ToUtm(w); return new double2(u.E, u.N); }

        /// <summary>Once a frame, only when somebody could have his high beam on.</summary>
        void ListBeamCars()
        {
            beamCars.Clear();
            if (car == null || !BeamDark) return;
            beamCars.Add((Utm(car.State.Pos), CarSim.Forward(car.State.Yaw)));
            if (race != null) { foreach (var c in race.Cars) beamCars.Add((Utm(c.State.Pos), CarSim.Forward(c.State.Yaw))); return; }
            if (session == null || session.Closed || Ghosts == null) return;
            Ghosts.Shown(beamGhosts);
            foreach (var g in beamGhosts) beamCars.Add((Utm(g.pos), math.normalizesafe(new float2(g.fwd.x, g.fwd.z), new float2(0, 1))));
        }

        /// <summary>Whether car <paramref name="i"/> of <see cref="beamCars"/> meets or follows any other or the traffic.</summary>
        bool MeetsAnyone(int i, bool dipped)
        {
            if (i >= beamCars.Count) return false;
            var (at, way) = beamCars[i];
            for (int j = 0; j < beamCars.Count; j++) if (j != i && HeadlightRule.Meets((float2)(beamCars[j].at - at), way, beamCars[j].way, dipped)) return true;
            return trafficSim != null && trafficSim.MeetsAny(at, way, dipped);
        }

        /// <param name="who">His place in <see cref="beamCars"/>; 0: not in it, dipped.</param>
        void ShowSensed(CarLamps l, float speed, in CarDamage damage, float3 at, bool grounded, float dt, int who)
        {
            l.Sense.Step(speed, dt);
            TunnelSpot spot = default;
            bool inTube = world != null && world.TunnelAt(at.xz, out spot);
            float daylight = TunnelShade.DaylightAt(inTube, spot, at.y);
            float dark = LampDark(daylight);
            bool high = !l.Dip.Step(!BeamDark || who == 0 || MeetsAnyone(who, l.Dip.Dipped), dt);
            l.Show(CarLamps.HeadLamp(damage.LightsL, high, dark), CarLamps.HeadLamp(damage.LightsR, high, dark), l.Sense.Brake, l.Sense.Reverse,
                dark, LampMist(), LampWet(daylight), grounded);
        }

        /// <summary>How dark it is for a lamp 0..1: the scene's own darkness, or the tunnel's.</summary>
        static float LampDark(float daylight) => math.max(WindowLights.Darkness(SceneState.Current.ExposureEv), 1f - daylight);

        /// <summary>How wet the road under a car is, 0..1 (GameController.RoadsideWinter); dry in a tunnel.</summary>
        float LampWet(float daylight) => roadWeather.x * daylight;

        /// <summary>Fog and thick snow or rain round the lamps, 0..1.</summary>
        static float LampMist() => math.saturate((SceneState.Current.FogDensityScale - 1f) / SceneLook.FogThickening);
    }
}
