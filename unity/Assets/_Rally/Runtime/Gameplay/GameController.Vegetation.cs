using Rally.Core;
using Rally.Vehicle;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Gameplay
{
    /// <summary>
    /// The vegetation's per-frame inputs (tasks/trees_verge_realism_20261210.md, phase 3). Its level (World/VegetationQuality)
    /// is one step of QUALITY: GameController.Quality.cs.
    /// </summary>
    public sealed partial class GameController
    {
        static readonly int WindId = Shader.PropertyToID("_RallyWind"), WindDriftId = Shader.PropertyToID("_RallyWindDrift"), CarId = Shader.PropertyToID("_RallyCar");
        readonly Vector4[] carCapsule = new Vector4[2];
        float2 windDrift;
        /// <summary>The wind now (m/s): the weather's with its lulls over minutes, before the gusts (debug window, trout).</summary>
        float windNow;

        /// <summary>
        /// Every frame (UpdateWinter): the wind of the weather for the gust field (World/WindField, Foliage.hlsl, Water.shader) and, at
        /// VEGETATION HIGH, the car's capsule the verge plants bend away from (axle to axle, 1.6 m round; none on LOW).
        /// </summary>
        void UpdateVegetationFrame()
        {
            var w = Sky != null ? Sky.Weather : default;
            var to = WindField.Toward(w.WindFromDeg);
            float ms = float.IsNaN(w.WindMs) ? 3f : w.WindMs;
            windNow = math.clamp(ms * WindModel.Lull(Sky != null ? Sky.Utc : System.DateTime.UtcNow), 0.01f, 20f);   // over 0: "set" for the shaders
            windDrift = WindField.Drift(windDrift, to, windNow, Time.deltaTime);
            Shader.SetGlobalVector(WindId, new Vector4(to.x, to.y, windNow, WindField.Strength(windNow)));
            Shader.SetGlobalVector(WindDriftId, new Vector4(windDrift.x, windDrift.y, 0f, 0f));
            UpdateSnowDrift(to);   // GameController.SnowDrift.cs
            if (car != null && VegetationQuality.Current == VegetationLevel.High)
            {
                var p = car.State.Pos;
                var f = CarSim.Forward(car.State.Yaw) * 1.3f;
                carCapsule[0] = new Vector4(p.x + f.x, p.y, p.z + f.y, 1.6f);
                carCapsule[1] = new Vector4(p.x - f.x, p.y, p.z - f.y, 1.6f);
            }
            else carCapsule[0] = carCapsule[1] = Vector4.zero;
            Shader.SetGlobalVectorArray(CarId, carCapsule);
        }
    }
}
