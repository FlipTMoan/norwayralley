namespace Rally.Core
{
    /// <summary>
    /// The one switch between the two GPU paths: compute (WebGPU, desktop) or the WebGL 2 fallbacks
    /// (Burst carve + re-upload, CPU scatter + RenderMeshInstanced, CPU dents). Every GraphicsBuffer /
    /// ComputeBuffer / Dispatch in the project is gated on <see cref="Compute"/>, never on SystemInfo
    /// directly, so <see cref="ForceNoCompute"/> can route the whole C# side through the fallbacks on an
    /// editor GPU that has compute (SceneSmokeTests does this).
    /// </summary>
    public static class GpuCaps
    {
        /// <summary>Debug / test flag: pretend the platform has no compute shaders. Set before the world is built.</summary>
        public static bool ForceNoCompute;

        public static bool Compute => !ForceNoCompute && UnityEngine.SystemInfo.supportsComputeShaders;

        static int blends = -2;   // -2 not asked yet, -1 unknown, 0 no, 1 yes
        /// <summary>
        /// The device blends (filters) 32-bit float textures. Not every phone does; there a read of the ground's heights gave the nearest 8 m point,
        /// the ground stood in steps and grass came up across the roads (Lienvegen, 2026-12-28). false, also where it cannot be found out: the shaders
        /// blend the points themselves (AtlasHeight in TerrainGround.hlsl, ByHand in Scatter.compute, always). Settable for tests and surveys.
        /// </summary>
        public static bool BlendsFloat
        {
            get { if (blends == -2) blends = AskBlend(); return blends == 1; }
            set => blends = value ? 1 : 0;
        }
        /// <summary>For the LOG and the debug snapshot.</summary>
        public static string BlendText => BlendsFloat ? "yes" : blends == 0 ? "no, ground heights blended by hand" : "unknown, ground heights blended by hand";

#if UNITY_WEBGL && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern int RallyFloatBlend();
        static int AskBlend() => RallyFloatBlend();
#else
        static int AskBlend() => UnityEngine.SystemInfo.IsFormatSupported(UnityEngine.Experimental.Rendering.GraphicsFormat.R32_SFloat, UnityEngine.Experimental.Rendering.GraphicsFormatUsage.Linear) ? 1 : 0;
#endif
    }
}
