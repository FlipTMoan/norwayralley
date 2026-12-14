using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using UnityEngine;

namespace Rally.Tests.Edit.Core
{
    /// <summary>
    /// Start where you are (owner 2026-12-14, tasks/plan_20261214_start_here.md): what a link-less visit does with the browser's answer,
    /// which positions count as Norway (the route map's mask, the land outline as the fallback), and which level of road a start takes.
    /// The snap onto a road with a real road graph: Gameplay/StartSnapTests.
    /// </summary>
    public class LocatedStartTests
    {
        static LocatedStart.Act Decide(LocatedStart.Fix fix, bool covered = true, bool started = false, bool other = false, bool room = false)
            => LocatedStart.Decide(fix, covered, started, other, room, out _);

        [Test]
        public void APositionInNorwayBeforeTheStartSwitches_EverythingElseStaysInOsloWithAReason()
        {
            Assert.AreEqual(LocatedStart.Act.Wait, Decide(LocatedStart.Fix.Pending));
            Assert.AreEqual(LocatedStart.Act.Switch, Decide(LocatedStart.Fix.Position));
            var said = new List<string>();
            foreach (var (fix, covered, words) in new[] {
                (LocatedStart.Fix.Denied, true, "location: not shared - starting in Oslo"),
                (LocatedStart.Fix.Unavailable, true, "location: not available in this browser - starting in Oslo"),
                (LocatedStart.Fix.Timeout, true, "location: no answer - starting in Oslo"),
                (LocatedStart.Fix.Error, true, "location: not found - starting in Oslo"),
                (LocatedStart.Fix.Position, false, "location: outside Norway - starting in Oslo") })
            {
                Assert.AreEqual(LocatedStart.Act.Stay, LocatedStart.Decide(fix, covered, false, false, false, out string log), fix.ToString());
                Assert.AreEqual(words, log);
                said.Add(log);
            }
            LocatedStart.Decide(LocatedStart.Fix.Position, true, false, false, false, out string switched);
            said.Add(switched);
            foreach (var line in said) Assert.IsFalse(System.Text.RegularExpressions.Regex.IsMatch(line, "[0-9]"), "no coordinates in the LOG: " + line);
        }

        [Test]
        public void ALateAnswer_APickedStage_OrARoom_NeverMovesTheCar()
        {
            Assert.AreEqual(LocatedStart.Act.Ignore, Decide(LocatedStart.Fix.Position, started: true), "after START ENGINE: no jump");
            Assert.AreEqual(LocatedStart.Act.Ignore, Decide(LocatedStart.Fix.Position, other: true), "a route was picked meanwhile");
            Assert.AreEqual(LocatedStart.Act.Ignore, Decide(LocatedStart.Fix.Position, room: true), "a friends room: the position stays here");
            Assert.AreEqual(LocatedStart.Act.Ignore, Decide(LocatedStart.Fix.Denied, other: true), "a picked stage is not 'starting in Oslo'");
            Assert.AreEqual(LocatedStart.Act.Stay, Decide(LocatedStart.Fix.Denied, started: true), "a refusal after the start still says why");
        }

        /// <summary>The route map's mask (WebGLTemplates/Rally/norway-outline.json): land, fjords and sea out to the economic zone.</summary>
        static List<List<LatLon>> Mask()
        {
            var path = Path.Combine(Application.dataPath, "WebGLTemplates", "Rally", "norway-outline.json");
            Assert.IsTrue(File.Exists(path), path);
            return NorwayOutline.Parse(File.ReadAllText(path));
        }

        [Test]
        public void TheMaskTakesIslandsAndCoastalTowns_AndLeavesSwedenFinlandAndRussiaOut()
        {
            var mask = Mask();
            foreach (var (name, lat, lon) in new[] { ("Lillehammer", 61.1153, 10.4662), ("Eidfjord", 60.4667, 7.0717), ("Karl Johans gate", 59.9141, 10.7378),
                ("Utsira", 59.3076, 4.8853), ("Røst", 67.516, 12.106), ("Hvasser", 59.07, 10.44), ("Henningsvær", 68.1545, 14.2034), ("Kirkenes", 69.7271, 30.045), ("Lindesnes", 57.98, 7.05) })
                Assert.IsTrue(LocatedStart.Covered(new LatLon(lat, lon), mask), name);
            foreach (var (name, lat, lon) in new[] { ("Stockholm", 59.3293, 18.0686), ("Gothenburg", 57.7089, 11.9746), ("Strömstad", 58.9395, 11.1712),
                ("Charlottenberg", 59.8838, 12.2897), ("Riksgränsen", 68.43, 18.13), ("Karigasniemi", 69.40, 25.85), ("Nikel", 69.41, 30.22), ("Copenhagen", 55.6761, 12.5683) })
                Assert.IsFalse(LocatedStart.Covered(new LatLon(lat, lon), mask), name);
        }

        [Test]
        public void TheLandOutlineFallbackNeedsItsBufferForCoastalTowns()
        {
            var outline = NorwayOutline.Rings;
            Assert.Greater(outline.Count, 0, "Resources/norway-outline.json");
            var kirkenes = new LatLon(69.7271, 30.045);
            Assert.IsFalse(LocatedStart.Covered(kirkenes, outline), "the ~1 km outline cuts Kirkenes");
            Assert.IsTrue(LocatedStart.Covered(kirkenes, outline, LocatedStart.OutlineBuffer));
            Assert.IsTrue(LocatedStart.Covered(new LatLon(68.1545, 14.2034), outline, LocatedStart.OutlineBuffer), "Henningsvær, 2.2 km outside the outline");
            Assert.IsFalse(LocatedStart.Covered(new LatLon(59.3293, 18.0686), outline, LocatedStart.OutlineBuffer), "Stockholm");
            Assert.IsFalse(LocatedStart.Covered(new LatLon(59.0, 10.0), null), "no rings: nothing is covered");
        }

        [Test]
        public void AStartTakesTheNearestLevel_ATunnelOnlyWhenItIsClearlyNearer()
        {
            double none = double.PositiveInfinity;
            Assert.AreEqual(-1, LocatedStart.PickLayer(none, none, none));
            Assert.AreEqual(0, LocatedStart.PickLayer(12, none, none));
            Assert.AreEqual(1, LocatedStart.PickLayer(8, 0.5, none), "on a bridge: its deck, not the road under it");
            Assert.AreEqual(0, LocatedStart.PickLayer(3, 3, none), "a tie: the ground");
            Assert.AreEqual(0, LocatedStart.PickLayer(40, none, 0), "over a tunnel with a street 40 m away: the street");
            Assert.AreEqual(2, LocatedStart.PickLayer(40 + LocatedStart.TunnelPenalty + 1, none, 0), "no open road near: the tunnel");
            Assert.AreEqual(2, LocatedStart.PickLayer(none, none, 900));
        }
    }
}
