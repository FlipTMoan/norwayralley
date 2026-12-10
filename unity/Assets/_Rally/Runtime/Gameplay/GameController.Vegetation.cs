using Rally.Core;
using Rally.Geo;
using Rally.World;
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

        string VegetationNote() => VegetationQuality.Current == VegetationLevel.High
            ? "dense forest wall along the roads, forest floor, sharper edges (SMAA); LOW for slow machines and phones"
            : "lighter forest along the roads, verges only, FXAA; HIGH for the dense forest wall";
    }
}
