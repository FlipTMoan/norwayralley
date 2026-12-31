using System.Diagnostics;
using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace Rally.Tests.Geo
{
    /// <summary>The counter of what the page makes outside the game's memory (WebGLTemplates/Rally/lib/made.js; owner 2026-12-31), its own code in node: data comes through unchanged, the sums are right, and it
    /// holds nothing: with <c>?memlog</c> what is let go of is counted as cleared.</summary>
    public class PageMadeTests
    {
        [TestCase("")] [TestCase("?memlog")]
        public void CountsWhatThePageMakes_AndHoldsNothing(string search)
        {
            Process p;
            try { p = Process.Start(new ProcessStartInfo("node", $"--expose-gc \"{Path.GetFullPath(Path.Combine(Application.dataPath, "../Tools/made-test.mjs"))}\" {search}") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false }); }
            catch (System.ComponentModel.Win32Exception) { Assert.Ignore("no node on this machine"); return; }
            string said = p.StandardOutput.ReadToEnd(), wrong = p.StandardError.ReadToEnd(); p.WaitForExit();
            Assert.AreEqual(0, p.ExitCode, wrong); Assert.AreEqual("ok", said.Trim());
        }
    }
}
