using Rally.Core;
using Rally.Geo;
using Rally.Vehicle;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Gameplay
{
    /// <summary>
    /// VEGETATION in SETTINGS (tasks/trees_verge_realism_20261210.md, phase 2): HIGH or LOW (World/VegetationQuality), saved in
    /// localStorage <c>rally.vegetation</c>; without a saved choice touch devices start on LOW and desktops on HIGH. A change
    /// takes effect at once: the loaded tiles get their tree budget and trees again (TileWorld.RefreshForest), the verge cells
    /// are rebuilt (forest floor in or out) and the camera's anti-aliasing switches (SMAA / FXAA).
    /// </summary>
    public sealed partial class GameController
    {
        void LoadVegetationSetting()
        {
            VegetationQuality.Current = VegetationQuality.Parse(BrowserDom.LocalGet("rally.vegetation")) ?? VegetationQuality.Default(BrowserDom.TouchUi());
            RallyLog.Info($"vegetation: {VegetationQuality.Name(VegetationQuality.Current)}");
        }

        void StepVegetation()
        {
            VegetationQuality.Current = VegetationQuality.Current == VegetationLevel.High ? VegetationLevel.Low : VegetationLevel.High;
            BrowserDom.LocalSet("rally.vegetation", VegetationQuality.ToStored(VegetationQuality.Current));
            RallyLog.Info($"vegetation: {VegetationQuality.Name(VegetationQuality.Current)} (settings)");
            world?.RefreshForest();
            verges?.InvalidateAll();
            Style?.ApplyAntialiasing(MainCamera);
        }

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

        string VegetationNote() => VegetationQuality.Current == VegetationLevel.High
            ? "dense forest wall along the roads, forest floor, sharper edges (SMAA); LOW for slow machines and phones"
            : "lighter forest along the roads, verges only, FXAA; HIGH for the dense forest wall";
    }
}
