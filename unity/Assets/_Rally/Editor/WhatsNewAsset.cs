using System.IO;
using Rally.UI;
using UnityEditor;

namespace Rally.Editor
{
    /// <summary>
    /// Writes Help's WHAT'S NEW (<see cref="WhatsNew"/>) from the repo's CHANGES.md to <see cref="AssetPath"/>: when the editor
    /// loads (Editor play shows it) and before every web build (<see cref="BuildWeb"/>), only when the text changed. The file is
    /// generated, not in git, so a fresh clone builds the same list from the same CHANGES.md and it can never go stale.
    /// </summary>
    [InitializeOnLoad]
    public static class WhatsNewAsset
    {
        public const string AssetPath = "Assets/_Rally/Runtime/UI/Resources/WhatsNew.txt";
        const string ChangesPath = "../CHANGES.md";   // the editor's working directory is the project (unity/)

        static WhatsNewAsset() => EditorApplication.delayCall += () => Write();

        /// <summary>Regenerates the asset; true when it changed. Without CHANGES.md it leaves what is there.</summary>
        public static bool Write()
        {
            if (!File.Exists(ChangesPath)) return false;
            string text = WhatsNew.Format(WhatsNew.Parse(File.ReadAllText(ChangesPath)));
            if (File.Exists(AssetPath) && File.ReadAllText(AssetPath) == text) return false;
            File.WriteAllText(AssetPath, text);
            AssetDatabase.ImportAsset(AssetPath);
            return true;
        }
    }
}
