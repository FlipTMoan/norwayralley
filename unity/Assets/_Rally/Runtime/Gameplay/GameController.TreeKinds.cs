using System;
using System.Threading.Tasks;
using Rally.Core;
using Rally.World;
using UnityEngine;

namespace Rally.Gameplay
{
    /// <summary>
    /// The ten kinds of trees after the first six: in the editor from the scene, in the web build a file fetched on START where DETAIL RANGE is FULL (phones and NEAR never ask for it: memory). The world
    /// waits a few seconds for it, for the trees are planted once; without it the game goes on with the six.
    /// </summary>
    public sealed partial class GameController
    {
        const float TreeKindsWait = 8f;
        TreeKindsSO kindsArt;
        VegetationSetSO sixteen;

        async Task TreeKindsHere(int gen)
        {
            if (nearDetail || kindsArt != null || Style == null || Style.Vegetation == null) return;
            kindsArt = TreeKinds;
            if (kindsArt != null || carFiles == null) return;
            var file = carFiles.Trees();
            float until = Time.realtimeSinceStartup + TreeKindsWait;
            while (!file.IsCompleted && Time.realtimeSinceStartup < until && gen == loadGeneration) await Task.Yield();
            if (file.Status == TaskStatus.RanToCompletion) kindsArt = file.Result;
            else if (gen == loadGeneration) RallyLog.Warn($"tree kinds: {(file.IsFaulted ? file.Exception.GetBaseException().Message : "not here yet")}, the first six trees this time");
        }

        /// <summary>The trees of this world: sixteen where their art is here and wanted, else the six.</summary>
        VegetationSetSO Forest()
        {
            if (nearDetail || kindsArt == null || kindsArt.Far == null || Style.Vegetation.FarMaterial == null) return Style.Vegetation;
            return sixteen != null ? sixteen : sixteen = kindsArt.Join(Style.Vegetation);
        }
    }
}
