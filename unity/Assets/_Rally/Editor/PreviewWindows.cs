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
    /// the rows the shader draws there (<see cref="Facades.Rows"/>) against floor(height / 3 m). Writes DIR/windows.txt; target 0.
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
            Buildings.WindowFaces = windowSurvey ? new List<(float, float)>() : null;
        }

        static void WindowAudit()
        {
            var faces = Buildings.WindowFaces;
            int bad = 0, rows = 0; float worst = 0; string worstAt = "-";
            foreach (var (top, storey) in faces)
            {
                int n = Facades.Rows(top, storey), max = Facades.MaxRows(top);
                rows += n;
                if (n > max) { bad++; if (n - max > worst) { worst = n - max; worstAt = $"top {top:0.00} m storey {storey:0.00} m: {n} rows, {max} allowed"; } }
            }
            string text = $"window rows survey (owner 2026-12-17: ≤ 1 row per 3 m of wall)\nfaces {faces.Count}\nrows {rows}\nfaces_over_rule {bad}\nworst {worstAt}\n"
                          + $"measured_buildings {(BundleSource.MeasuredBuildings ? "on" : "off")} rule {(Facades.Rule ? "on" : "off (2.7 m)")}\n";
            File.WriteAllText(Path.Combine(outDir, "windows.txt"), text);
            Debug.Log("PreviewShots: " + text.Replace('\n', ' '));
        }
    }
}
