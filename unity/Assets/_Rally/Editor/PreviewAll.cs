using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace Rally.Editor
{
    /// <summary>
    /// The rule surveys as repo switches (owner 2026-12-16, "build the extra checks into the project"; editor only, measuring):
    /// <list type="bullet">
    /// <item><c>-previewTunnels [R]</c>: tubes, portals and the crossing audit (PreviewTunnels.cs; trench.txt, cross.txt), and the structure join
    /// survey (PreviewStructJoins.cs; structjoins.txt, decks.txt).</item>
    /// <item><c>-previewSolids [R]</c>: solids on a road's drivable band (PreviewSolids.cs; solids.txt).</item>
    /// <item><c>-previewDupes [R]</c>: the near-duplicate survey per kind (PreviewDupes.cs; dupes.txt).</item>
    /// <item><c>-previewAll</c>: all of those plus <c>-previewPits</c>, <c>-previewFloat</c>, <c>-previewBoats</c>, <c>-previewSignals</c> and
    /// <c>-previewAsphalt</c>, no shots, then one table of the counts in DIR/summary.txt (<c>unity/Tools/surveys.sh</c> runs it per area).
    /// <c>-previewSnow</c> stays apart: it needs a January clock.</item>
    /// </list>
    /// </summary>
    public static partial class PreviewShots
    {
        static bool allSurvey;
        static float solidRadius, dupeRadius;

        static float RadiusArg(string[] args, string name, float dflt) =>
            Array.IndexOf(args, name) < 0 ? 0f : float.TryParse(Arg(args, name), NumberStyles.Float, CultureInfo.InvariantCulture, out var r) ? r : dflt;

        static void AllArgs(string[] args)
        {
            allSurvey = Array.IndexOf(args, "-previewAll") >= 0;
            edgeSurvey = allSurvey || Array.IndexOf(args, "-previewEdge") >= 0;   // PreviewEdge.cs: the NEAR edge (2026-12-17)
            edgeOff = Array.IndexOf(args, "-previewEdgeOff") >= 0;
            kerbSurvey = allSurvey || Array.IndexOf(args, "-previewKerbs") >= 0;   // PreviewKerbs.cs (2026-12-18)
            if (kerbSurvey) Rally.Roads.KerbMesh.Record = new List<(long, int, List<Unity.Mathematics.double2>)>();
            Rally.Roads.KerbMesh.Legacy = Array.IndexOf(args, "-previewKerbsOld") >= 0;   // the 2026-12-17 kerb build, for before/after
            tunnelRadius = allSurvey ? 2500f : RadiusArg(args, "-previewTunnels", 2500f);
            solidRadius = allSurvey ? 1000f : RadiusArg(args, "-previewSolids", 1000f);
            dupeRadius = allSurvey ? 1500f : RadiusArg(args, "-previewDupes", 1500f);
            // The structure join rules off (before 2026-12-18): deck ends from the ground, portals from the DTM; for before/after in one clone.
            if (Array.IndexOf(args, "-previewJoinsOff") >= 0) { Rally.Roads.RoadNetwork.StructureJoinsOn = false; Rally.Roads.Tunnels.NvdbPortalHeights = false; Rally.Roads.RoadStubs.KeepNvdbTubes = false; Rally.Roads.RibbonMesh.StripReach = false; Rally.Roads.RibbonMesh.StripKerbOwnWidth = false; }
            if (Array.IndexOf(args, "-previewNvdbPortalsOff") >= 0) Rally.Roads.Tunnels.NvdbPortalHeights = false;
            if (Array.IndexOf(args, "-previewStripReachOff") >= 0) Rally.Roads.RibbonMesh.StripReach = false;   // strips pulled by every road near (before 2026-12-18)
            if (Array.IndexOf(args, "-previewStripKerbOff") >= 0) Rally.Roads.RibbonMesh.StripKerbOwnWidth = false;   // strips carved at the junction kerb width (before 2026-12-18)
            // The surveyed heights of step D (tasks/plan_20261226_road_laws.md): tunnel floors and mouths; bridges and the roads under them.
            if (Array.IndexOf(args, "-previewWideBeds") >= 0) Rally.World.TileWorld.FitPaths = false;   // before 2027-01-01: paths and railways dug 12 m wider in the coarse ground
            if (Array.IndexOf(args, "-previewNearestLine") >= 0) Rally.World.LowerRoads.KeepDown = false;   // before 2026-12-27: the ground by the nearest road alone
            if (Array.IndexOf(args, "-previewTubeSurvey") >= 0) Rally.Roads.Tunnels.RegisterFloors = Rally.Roads.MouthHeights.On = true;
            // Before and after: junction surfaces stretched between their rim points; roads side by side each at its own height.
            if (Array.IndexOf(args, "-previewStretched") >= 0) Rally.Roads.RibbonMesh.KeepThrough = false;
            if (Array.IndexOf(args, "-previewTwinFloors") >= 0) Rally.Roads.Tunnels.TwinFloors = true;
            if (Array.IndexOf(args, "-previewMouthsOff") >= 0) Rally.Roads.MouthHeights.On = false;
            if (Array.IndexOf(args, "-previewArmsOff") >= 0) Rally.Roads.RoadNetwork.ArmsAside = false;   // a split's arm on the map's line, as before 2026-12-31
            if (Array.IndexOf(args, "-previewSteepEnds") >= 0) Rally.Roads.RoadNetwork.SteepEndsRaised = Rally.Roads.RoadNetwork.SteepEndsCut = false;   // before 2026-12-31: Ring 3 15 m under the ground at Sognsveien
            if (Array.IndexOf(args, "-previewSplitCuts") >= 0) Rally.Roads.RoadGraph.JoinCuts = false;   // a fin of rock between the rock cut by a tunnel's mouth and the soil's
            if (Array.IndexOf(args, "-previewRailPits") >= 0) Rally.Roads.RailTracks.HoldHills = false;   // railway beds cut craters behind their tunnels' mouths
            if (Array.IndexOf(args, "-previewSags") >= 0) { Rally.Roads.RoadNetwork.SagsRaised = false; Rally.Roads.Tunnels.DeadEndsLow = false; }   // bridge ends in gorges on their ground, side arms' dead ends drawing the tunnel up
            if (Array.IndexOf(args, "-previewForksOff") >= 0) Rally.Roads.RoadNetwork.TieAbreast = false;
            if (Array.IndexOf(args, "-previewDeckNodesOff") >= 0) Rally.Roads.RoadNetwork.DeckNodes = false;   // decks that share a node keep their own heights
            if (Array.IndexOf(args, "-previewSeaFloorsOff") >= 0) Rally.Roads.Tunnels.SeaFloors = false;
            if (Array.IndexOf(args, "-previewDeckSurvey") >= 0) Rally.Roads.BridgeHeights.On = Rally.Roads.RoadNetwork.HoldUnder = true;
            if (Array.IndexOf(args, "-previewKeepNvdbOff") >= 0) Rally.Roads.RoadStubs.KeepNvdbTubes = false;   // the prune drops NVDB tube data again
            // The split-tube rules off (before 2026-12-19, Nibetunnelen): one-way halves judged alone, portals at their ground, each half's portal moved alone.
            bool nibeOff = Array.IndexOf(args, "-previewSplitTubeOff") >= 0;
            if (nibeOff || Array.IndexOf(args, "-previewSplitHalvesOff") >= 0) Rally.Roads.RoadWidths.SplitPartners = false;
            if (nibeOff || Array.IndexOf(args, "-previewPortalGradeOff") >= 0) Rally.Roads.Tunnels.MaxGradeBetweenPortals = false;
            if (nibeOff || Array.IndexOf(args, "-previewSharedMouthOff") >= 0) Rally.Roads.RoadNetwork.SharedMouthOnNode = false;
            // NVDB's tube data off (before 2026-12-23): the shapes, the portals at the surveyed mouths, or only those the ground had moved further in.
            if (Array.IndexOf(args, "-previewTubeShapesOff") >= 0) Rally.Geo.TubeTags.Shapes = false;
            if (Array.IndexOf(args, "-previewTubeMouthsOff") >= 0) Rally.Geo.TubeTags.Mouths = false;
            if (Array.IndexOf(args, "-previewOutToSurveyOff") >= 0) Rally.Roads.RoadNetwork.OutToSurvey = false;
            if (allSurvey) { signalSurvey = true; asphaltSurvey = true; }   // both run after the overlays are in (step 50 → Plan)
        }

        /// <summary>-previewSolids / -previewDupes: the reports, and their worst cases as pose candidates.</summary>
        static List<(double score, string spec)> ObjectAudits()
        {
            var poses = new List<(double, string)>();
            if (dupeRadius > 0) try { poses.AddRange(DupeAudit(dupeRadius)); } catch (Exception e) { Debug.Log($"PreviewShots dupes: failed {e}"); }
            if (solidRadius > 0) try { poses.AddRange(SolidAudit(solidRadius)); } catch (Exception e) { Debug.Log($"PreviewShots solids: failed {e}"); }
            return poses;
        }

        /// <summary>-previewAll, once the world has settled: the surveys that need no overlay queue.</summary>
        static void AllStep1()
        {
            void Try(string name, Action a) { try { a(); } catch (Exception e) { Debug.Log($"PreviewShots all: {name} failed {e}"); } }
            Try("tunnels", TunnelAudit);   // also solids and dupes
            Try("float", FloatAudit);
            Try("boats", BoatAudit);
            Try("pits", PitAudit);
            Try("edge", EdgeAudit);
            Try("kerbs", KerbAudit);
        }

        /// <summary>-previewAll, once the overlays are in: signals and asphalt, then DIR/summary.txt.</summary>
        static void AllStep2()
        {
            try { SignalAudit(); } catch (Exception e) { Debug.Log($"PreviewShots all: signals failed {e}"); }
            try { AsphaltReport(); } catch (Exception e) { Debug.Log($"PreviewShots all: asphalt failed {e}"); }
            try { TramAudit(); } catch (Exception e) { Debug.Log($"PreviewShots all: trams failed {e}"); }
            var s = AllSummary(outDir);
            File.WriteAllText(Path.Combine(outDir, "summary.txt"), s);
            Debug.Log("PreviewShots all:\n" + s);
        }

        /// <summary>One row per count read back from the reports in <paramref name="dir"/> (a missing report: one "missing" row).</summary>
        /// <summary>The crossing audit's failure kinds: listed as 0 when the audit found none.</summary>
        static readonly string[] CrossKinds = { "CROWN", "MISSING_SEP", "ROAD_ON_ROAD", "PIER_ON_ROAD", "BLOCKED_BY_BRIDGE", "LOW_HEADROOM", "GRADE_STEP",
            "UNSUPPORTED_SEP", "DECK_LOW_OVER_RAIL", "DECK_LOW_OVER_PATH", "ROAD_IN_STREAM", "TREE_IN_TUBE", "TUBE_GAP" };

        internal static string AllSummary(string dir)
        {
            var sb = new StringBuilder("| survey | count | value |\n|---|---|---|\n");
            void Row(string survey, string key, string v) => sb.Append($"| {survey} | {key} | {v} |\n");
            string Read(string f) { var p = Path.Combine(dir, f); return File.Exists(p) ? File.ReadAllText(p) : null; }
            void Pick(string survey, string text, params (string key, string rx)[] keys)
            {
                if (text == null) { Row(survey, "report", "missing"); return; }
                foreach (var (key, rx) in keys) { var m = Regex.Match(text, rx); Row(survey, key, m.Success ? m.Groups[1].Value : "-"); }
            }
            var tr = Read("trench.txt");
            if (tr == null) Row("crossings", "report", "missing");
            else
            {
                var m = Regex.Match(tr, @"road_crossings (\d+) [^:]*:(.*)");
                if (m.Success)
                {
                    Row("crossings", "road_crossings", m.Groups[1].Value);
                    var kv = m.Groups[2].Value.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    for (int i = 0; i + 1 < kv.Length; i += 2) Row("crossings", kv[i], kv[i + 1]);
                }
                foreach (var k in CrossKinds) if (!Regex.IsMatch(tr, $@"\b{k} \d")) Row("crossings", k, "0");
                Pick("crossings", tr, ("deck_steps", @"deck_steps (\d+)"), ("approach_trench_m", @"approach_trench_m (\d+)"), ("deep_carve_cells", @"deep_carve_cells (\d+)"));
            }
            foreach (var (survey, file) in new[] { ("solids", "solids.txt"), ("dupes", "dupes.txt"), ("trams", "trams.txt"), ("structure joins", "structjoins.txt") })
            {
                var t = Read(file);
                if (t == null) { Row(survey, "report", "missing"); continue; }
                foreach (Match m in Regex.Matches(t, @"^# count (.+?): (\d+)", RegexOptions.Multiline)) Row(survey, m.Groups[1].Value, m.Groups[2].Value);
            }
            Pick("pits", Read("pits.txt"), ("holes", @"holes (\d+)"), ("pits", @", pits (\d+)"), ("trenches", @"\(trenches\): (\d+)"), ("water over roads", @"water over roads: (\d+)"));
            Pick("kerbs", Read("kerbs.txt"), ("on a road (m)", @"on a road (\d+) m"), ("duplicates (m)", @"duplicates (\d+) m"), ("gaps", @"gaps (\d+)"));
            Pick("edge", Read("edge.txt"), ("road ends off the far terrain", @"road ends off the far terrain \(> [^)]*\) (\d+)"), ("holes", @"holes \(no far height\) (\d+)"));
            Pick("float", Read("float.txt"), ("floating houses", @"floating (\d+)"), ("houses on a road's flat band", @"flat band (\d+)"));
            Pick("boats", Read("boats.txt"), ("survey", @"survey: (.*)"), ("harbours over capacity", @"over capacity: (\d+)"));
            Pick("signals", Read("signals.txt"), ("crowded poles", @"crowded poles \([^)]*\) (\d+)"), ("repeated heads", @"repeated heads (\d+)"),
                ("near-duplicate poles", @"near-duplicate poles \([^)]*\) (\d+)"), ("approaches with no signal", @"with no signal (\d+)"),
                ("poles on no approach", @"on no approach (\d+)"), ("poles on the wrong side", @"wrong side (\d+)"));
            Pick("asphalt", Read("asphalt.txt"), ("gaps", @"gaps \(no drawn road under the line\) (\d+)"), ("short runs", @"short runs \([^)]*\) (\d+)"),
                ("terrain above", @"terrain above the drawn road \([^)]*\) (\d+)"));
            return sb.ToString();
        }
    }
}
