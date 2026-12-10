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
        static readonly int WindId = Shader.PropertyToID("_RallyWind"), CarId = Shader.PropertyToID("_RallyCar");
        readonly Vector4[] carCapsule = new Vector4[2];

        /// <summary>
        /// Every frame (UpdateWinter): the wind of the weather for the gust field (World/WindField, Foliage.hlsl) and, at
        /// VEGETATION HIGH, the car's capsule the verge plants bend away from (axle to axle, 1.6 m round; none on LOW).
        /// </summary>
        void UpdateVegetationFrame()
        {
            var w = Sky != null ? Sky.Weather : default;
            var to = WindField.Toward(w.WindFromDeg);
            float ms = float.IsNaN(w.WindMs) ? 3f : w.WindMs;
            Shader.SetGlobalVector(WindId, new Vector4(to.x, to.y, math.clamp(ms, 1f, 15f), WindField.Strength(ms)));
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
