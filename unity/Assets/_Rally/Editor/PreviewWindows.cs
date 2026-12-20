using System;
using System.Collections.Generic;
using System.IO;
using Rally.Geo;
using Rally.World;
using UnityEngine;

namespace Rally.Editor
{
    /// <summary>
    /// <c>-previewWindows</c> (owner 2026-12-17: at most one window row per 3 m of wall height): every wall face of every house built in
    /// the run (<see cref="Buildings.WindowFaces"/>: its ceiling, the eaves or a gable's apex, and the storey height Rally/House gets) —
    /// the rows the shader draws there (<see cref="Facades.Rows"/>) against ceil((h − 1) / 3) (<see cref="Facades.RowsFor"/>). Writes DIR/windows.txt; target 0.
    /// <c>-previewNoDom</c>: the bundle's measured heights off (<see cref="BundleSource.MeasuredBuildings"/>); <c>-previewOldWindows</c>: the
    /// old fixed 2.7 m storey (<see cref="Facades.Rule"/>); <c>-previewNoCanopy</c>: the measured canopy off
    /// (<see cref="BundleSource.MeasuredCanopy"/>), for before / after renders in one clone (tasks/plan_20261217_building_heights.md).
    /// </summary>
    public static partial class PreviewShots
    {
        static bool windowSurvey;

        static void WindowArgs(string[] args)
        {
            windowSurvey = Array.IndexOf(args, "-previewWindows") >= 0;
            if (Array.IndexOf(args, "-previewNoDom") >= 0) BundleSource.MeasuredBuildings = false;
            if (Array.IndexOf(args, "-previewOldWindows") >= 0) Facades.Rule = false;
            if (Array.IndexOf(args, "-previewNoCanopy") >= 0) BundleSource.MeasuredCanopy = false;   // the DOM canopy off (bake_canopy.py)
            Buildings.WindowFaces = windowSurvey ? new List<(float, float, float)>() : null;
        }

        static void WindowAudit()
        {
            var faces = Buildings.WindowFaces;
            int bad = 0, rows = 0; float worst = 0; string worstAt = "-";
            foreach (var (eaves, top, storey) in faces)
            {
                // The walls' rows (a gable adds its one window under the apex in the shader): exactly ceil((eaves − 1) / 3).
                int n = Facades.Rows(eaves, storey), want = Facades.RowsFor(eaves);
                rows += n;
                if (n != want) { bad++; if (System.Math.Abs(n - want) > worst) { worst = System.Math.Abs(n - want); worstAt = $"eaves {eaves:0.00} m storey {storey:0.00} m: {n} rows, {want} wanted"; } }
            }
            string text = $"window rows survey (owner 2026-12-20: ceil((h − 1) / 3) rows on a wall h m tall)\nfaces {faces.Count}\nrows {rows}\nfaces_off_rule {bad}\nworst {worstAt}\n"
                          + $"measured_buildings {(BundleSource.MeasuredBuildings ? "on" : "off")} rule {(Facades.Rule ? "on" : "off (2.7 m)")}\n";
            File.WriteAllText(Path.Combine(outDir, "windows.txt"), text);
            Debug.Log("PreviewShots: " + text.Replace('\n', ' '));
        }
    }
}
