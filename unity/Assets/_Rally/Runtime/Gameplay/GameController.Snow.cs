using System;
using Rally.Core;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Gameplay
{
    /// <summary>
    /// The winter look (tasks/winter_look_20261210.md): the season's snow window (Core/SnowCover, the same climate model as
    /// the winter road) for the scene's date and the car's latitude and coast, handed to the terrain, verge and tree shaders as
    /// the global <c>_SnowSeason</c> (World/Shaders/SnowSeason.hlsl), which evaluate it per pixel by height. Worked out with the
    /// winter road once a second and eased over a few seconds, so a TIME change in SETTINGS (or driving from the coast inland)
    /// turns the world white or green without a reload and without a jump. The birches' leaf season (Core/LeafSeason: autumn
    /// yellow, spring green, bare) goes along as <c>_LeafSeason</c> (World/Shaders/LeafSeason.hlsl), eased the same way.
    /// </summary>
    public sealed partial class GameController
    {
        static readonly int SnowSeasonId = Shader.PropertyToID("_SnowSeason"), LeafSeasonId = Shader.PropertyToID("_LeafSeason");
        float4 snowSeason, snowSeasonTarget, leafSeason, leafSeasonTarget;
        bool snowSeasonSet;

        /// <summary>Once a second (UpdateWinter): the target window for this date and place.</summary>
        void SetSnowSeason(DateTime date, double lat, bool coastal)
        {
            snowSeasonTarget = SnowCover.ShaderParams(date, lat, coastal);
            leafSeasonTarget = LeafSeason.ShaderParams(date, lat, coastal);
            if (!snowSeasonSet)
            {
                snowSeason = snowSeasonTarget; leafSeason = leafSeasonTarget; snowSeasonSet = true;
                Shader.SetGlobalVector(SnowSeasonId, (Vector4)snowSeason);
                Shader.SetGlobalVector(LeafSeasonId, (Vector4)leafSeason);
            }
        }

        /// <summary>Every frame (UpdateWinter): ease the shaders' windows toward the target (~3 s).</summary>
        void EaseSnowSeason()
        {
            if (!snowSeasonSet) return;
            float k = math.saturate(Time.unscaledDeltaTime * 0.7f);
            if (!snowSeason.Equals(snowSeasonTarget))
            {
                float4 d = snowSeasonTarget - snowSeason;
                snowSeason = math.cmax(math.abs(d)) < 1e-3f ? snowSeasonTarget : snowSeason + d * k;
                Shader.SetGlobalVector(SnowSeasonId, (Vector4)snowSeason);
            }
            if (!leafSeason.Equals(leafSeasonTarget))
            {
                float4 d = leafSeasonTarget - leafSeason;
                leafSeason = math.cmax(math.abs(d)) < 1e-3f ? leafSeasonTarget : leafSeason + d * k;
                Shader.SetGlobalVector(LeafSeasonId, (Vector4)leafSeason);
            }
        }
    }
}
