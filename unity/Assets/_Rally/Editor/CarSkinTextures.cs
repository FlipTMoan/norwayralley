using UnityEditor;
using UnityEngine;

namespace Rally.Editor
{
    /// <summary>
    /// The cars' textures that come out 2048 dots across go into the mipmap limit group "CarSkins" (QualitySettings): under the phone budget the game leaves their top step out (GameController.PhoneBudget.cs), 2 x 5.6 MB a car,
    /// 2 x 22 where the phone cannot read the format. On a phone's picture the car is some 500 dots long (28 Dec 2026).
    /// </summary>
    public sealed class CarSkinTextures : AssetPostprocessor
    {
        public const string Group = "CarSkins";
        public override uint GetVersion() => 1;

        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith("Assets/_Rally/Art/Cars/")) return;
            var t = (TextureImporter)assetImporter;
            t.GetSourceTextureWidthAndHeight(out int w, out int h);
            var web = t.GetPlatformTextureSettings("WebGL");
            int size = Mathf.Min(Mathf.Max(w, h), web.overridden ? web.maxTextureSize : t.maxTextureSize);
            t.mipmapLimitGroupName = size >= 2048 && t.mipmapEnabled ? Group : "";
        }
    }
}
