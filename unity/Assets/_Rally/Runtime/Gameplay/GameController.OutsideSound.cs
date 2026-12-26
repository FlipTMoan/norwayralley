using System.Collections.Generic;
using Rally.Core;
using Rally.Presentation;
using Rally.Traffic;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Gameplay
{
    /// <summary>
    /// What passes outside is heard with the engine off (World/OutsideSound; owner 2026-12-26): the traffic, the planes near by; the trains add theirs through <see cref="MoreOutside"/>. From the first tap on, as the engine.
    /// </summary>
    public sealed partial class GameController
    {
        OutsideChoir outside;
        readonly List<OutsideVoice> outsideVoices = new List<OutsideVoice>();
        /// <summary>Others that sound outside (trains): called with the ear's place while something may be heard.</summary>
        System.Action<float3, List<OutsideVoice>> MoreOutside;

        void UpdateOutsideSound(float dt)
        {
            if (audio == null || !audio.Started || car == null) return;
            float ear = audio.Muted || audio.InTunnel ? 0f : OutsideSound.Ear(car.EngineOff, math.abs(car.State.Speed));
            if (outside == null) { if (ear <= 0f) return; outside = new OutsideChoir(); }
            long t0 = FrameProbe.Start();
            outside.Voices = world != null && world.Scheduler.Budget < 1f ? 3 : 6;
            var ears = MainCamera != null ? MainCamera.transform : car.transform;
            outsideVoices.Clear();
            if (ear > 0f)
            {
                PassBy.Gather(trafficSim, ears.position, car.State.Vel, outsideVoices);
                if (Sky != null && Sky.TryGetComponent<AirTrafficView>(out var planes)) planes.Gather(ears.position, outsideVoices);
                MoreOutside?.Invoke(ears.position, outsideVoices);
            }
            outside.Update(outsideVoices, ear, ears.position, ears.rotation, dt);
            FrameProbe.Stop("outside.sound", t0);
        }
    }
}
