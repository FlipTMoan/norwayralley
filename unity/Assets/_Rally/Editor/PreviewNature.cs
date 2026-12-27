using System;
using System.Collections.Generic;
using Rally.Core;
using Rally.Presentation;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Editor
{
    /// <summary>
    /// <c>-previewViews "PREIKESTOLEN,TROLLTUNGA"</c> (with PreviewShots.Run -previewLive): the lookouts' VIEW (GameController.View) of each name (or
    /// ALL) held at its first, middle and last pose, 12 s after the world was asked for there, and the survey of the lookouts' solids on roads.
    /// The world streams round the view, so one start serves the views of a region. <c>-previewSnaps "NAME|LAT,LON,Y|LAT,LON,Y[|WAITS];…"</c>: a
    /// camera at heights above the sea; WAITS of 0.6 s for its ground (14; 45 for a place far from the start).
    /// </summary>
    public static partial class PreviewShots
    {
        static void NatureShots(CameraRig rig)
        {
            var args = Environment.GetCommandLineArgs();
            string snaps = Arg(args, "-previewSnaps");
            if (snaps != null)
                foreach (var one in snaps.Split(';'))
                {
                    var f = one.Split('|');
                    if (f.Length < 3) continue;
                    double3 P(string s) { var v = s.Split(','); var inv = System.Globalization.CultureInfo.InvariantCulture; return new double3(double.Parse(v[0], inv), double.Parse(v[1], inv), double.Parse(v[2], inv)); }
                    var v = new ViewSpec { Name = f[0], Lat = P(f[1]).x, Lon = P(f[1]).y, From = P(f[1]), To = P(f[1]), Look = P(f[2]) };
                    Held($"21_{f[0]}", v, 0f, f.Length > 3 ? int.Parse(f[3]) : 14);
                }
            string names = Arg(args, "-previewViews");
            if (names != null)
                foreach (var v in NatureSites.Views)
                {
                    if (names != "ALL" && Array.IndexOf(names.Split(','), v.Name) < 0) continue;
                    string n = "20_" + v.Name.Replace("Ø", "O").Replace("Å", "A").ToLowerInvariant();
                    Held(n + "_a", v, 0f, 20); Held(n + "_b", v, 0.5f, 1); Held(n + "_c", v, 1f, 1);
                }

            // waits: 0.6 s each (the queue's rhythm) while the ground streams in; the pictures of the waits are written over by the last one.
            void Held(string name, ViewSpec v, float s, int waits)
            {
                for (int i = 0; i < waits; i++) shots.Enqueue((name, () => { if (rig != null) rig.enabled = false; game.HoldView(v, s); }));
                shots.Enqueue((name, () => { game.HoldView(v, s); if (game.Nature != null) { var (p, on) = game.Nature.SurveyLookouts(); var (c, vs, ts) = game.Nature.Totals(); Debug.Log($"PreviewShots: view {name}: lookout solids {p}, on roads {on}; nature draws {c}, {vs} vertices, {ts} triangles"); } }));
            }
        }
    }
}
