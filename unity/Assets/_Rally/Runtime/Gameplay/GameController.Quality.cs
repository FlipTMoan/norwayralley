using System;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using UnityEngine;

namespace Rally.Gameplay
{
    /// <summary>
    /// QUALITY in SETTINGS (tasks/adaptive_quality_20261210.md): AUTO (the default on every device) starts with every feature
    /// on and turns one off at a time while driving is slow (Core/AdaptiveQuality, in the order of Core/QualityLadder); HIGH,
    /// MEDIUM and LOW are fixed. Saved in localStorage <c>rally.quality</c>; AUTO starts all on at every visit (the owner's
    /// rule), so nothing it settled on is kept. Each AUTO step is logged (<c>quality: … off (median 41 ms …)</c>) and shown
    /// on the status line; the debug window (F10) shows the level and what is off. A change takes effect at once
    /// (WorldStyleSO.ApplyQuality; the vegetation step rebuilds the forest and the verge cells). In the editor AUTO never
    /// steps (PreviewShots and the URP asset stay as they are), and the game leaves the editor's assets all on.
    /// <c>&amp;quality=auto|high|medium|low</c> sets the level for this visit (not saved); <c>&amp;bench</c> pins HIGH unless the
    /// link says otherwise, so benches compare the same features. <c>&amp;qsweep</c>: stand at the start for 60 s (the world
    /// around it loads), then log the frame time of every step (10 s each, the first 4 s not counted), all steps twice and
    /// step 0 again, for the cost of each feature.
    /// </summary>
    public sealed partial class GameController
    {
        QualityChoice qualityLevel;
        AdaptiveQuality autoQuality = new AdaptiveQuality();

        void LoadQualitySetting()
        {
            qualityLevel = QualityLadder.Parse(BrowserDom.LocalGet("rally.quality")) ?? QualityChoice.Auto;
            ApplyQuality(QualityLadder.StepOf(qualityLevel));
            RallyLog.Info($"quality: {QualityLadder.Name(qualityLevel)} ({QualityLadder.OffList(QualityLadder.Current)})");
        }

        void QualityFromLink(string query)
        {
            var m = System.Text.RegularExpressions.Regex.Match(query, @"(?:^|[?&])quality=(\w+)");
            var l = m.Success ? QualityLadder.Parse(m.Groups[1].Value) : bench ? QualityChoice.High : (QualityChoice?)null;
            if (l == null) return;
            qualityLevel = l.Value;
            ApplyQuality(QualityLadder.StepOf(qualityLevel));
            RallyLog.Info($"quality: {QualityLadder.Name(qualityLevel)} (link{(m.Success ? "" : ", &bench")})");
        }

        void StepQuality(int dir)
        {
            qualityLevel = (QualityChoice)(((int)qualityLevel + dir + 4) % 4);
            BrowserDom.LocalSet("rally.quality", QualityLadder.ToStored(qualityLevel));
            BrowserDom.UrlReplace(ShareLinks.Without(BrowserDom.UrlParams(), "quality"));   // a link's quality= no longer holds
            autoQuality = new AdaptiveQuality();   // AUTO again: all on, measured afresh
            ApplyQuality(QualityLadder.StepOf(qualityLevel));
            RallyLog.Info($"quality: {QualityLadder.Name(qualityLevel)} (settings; {QualityLadder.OffList(QualityLadder.Current)})");
        }

        /// <summary>The ladder at <paramref name="step"/> features off, into the vegetation, the camera, the URP asset and the shaders.</summary>
        void ApplyQuality(int step)
        {
            QualityLadder.Current = step;
            Rally.World.Clipmap.Rings = Rally.World.Clipmap.RingsFor(nearDetail, QualityLadder.Current);
            var veg = QualityLadder.IsOn(QualityFeature.Vegetation) ? VegetationLevel.High : VegetationLevel.Low;
            bool vegChanged = veg != VegetationQuality.Current;
            VegetationQuality.Current = veg;
            Style?.ApplyQuality(MainCamera);
            if (vegChanged) { world?.RefreshForest(); verges?.InvalidateAll(); }
        }

        /// <summary>Every frame: the AUTO controller on driving frames (or the <c>&amp;qsweep</c> run).</summary>
        void UpdateQuality()
        {
            if (qsweep) { QualitySweep(); return; }
            if (qualityLevel != QualityChoice.Auto || Application.isEditor) return;
            bool driving = car != null && flow.Phase == Phase.Racing && Time.timeScale > 0f;
            int d = autoQuality.Tick(Time.unscaledDeltaTime, driving);
            if (d == 0) return;
            var f = (QualityFeature)(d > 0 ? autoQuality.Step - 1 : autoQuality.Step);
            ApplyQuality(autoQuality.Step);
            RallyLog.Info($"quality: {QualityLadder.Name(f)} {(d > 0 ? "off" : "back on")} ({autoQuality.LastReason}; AUTO step {autoQuality.Step}/{QualityLadder.Steps})");
            Say(d > 0 ? $"QUALITY AUTO: {QualityLadder.Name(f).ToUpperInvariant()} OFF - THE GAME RAN SLOW" : $"QUALITY AUTO: {QualityLadder.Name(f).ToUpperInvariant()} BACK ON", 3f);
        }

        /// <summary>A recover or a teleport: the next frames are not the game's steady pace.</summary>
        void InterruptQuality() => autoQuality.Interrupt();

        string QualityNote()
        {
            switch (qualityLevel)
            {
                case QualityChoice.Auto: return $"all on, then one feature off at a time while driving runs under ~28 fps · now {QualityLadder.OffList(QualityLadder.Current)}";
                case QualityChoice.High: return "everything on";
                case QualityChoice.Medium: return "no ambient occlusion, water reflection or snow detail, shadows to 80 m, half the traffic and birds, fewer animals at once, FXAA";
                default: return "also lighter vegetation, traffic only within 300 m, 70 % resolution, no shadows: for slow machines and phones";
            }
        }

        string QualityDebug() => $"quality {QualityLadder.Name(qualityLevel)}   step {QualityLadder.Current}/{QualityLadder.Steps}   {QualityLadder.OffList(QualityLadder.Current)}\n";

        /// <summary>The editor's URP asset and SSAO feature as committed, whatever the game set (OnDestroy).</summary>
        void RestoreQuality()
        {
            if (QualityLadder.Current == 0) return;
            QualityLadder.Current = 0;
            Rally.World.Clipmap.Rings = Rally.World.Clipmap.RingsFor(nearDetail, QualityLadder.Current);
            VegetationQuality.Current = VegetationLevel.High;
            Style?.ApplyQuality(MainCamera);
        }

        // ---- &qsweep ----
        bool qsweep;
        int sweepStep = -1;
        float sweepAt;
        readonly FrameStats sweepFrames = new FrameStats();

        void QualitySweep()
        {
            if (car == null) return;
            if (flow.Phase == Phase.Intro) { StartEngine(); return; }
            if (flow.Phase != Phase.Racing) return;
            float now = Time.unscaledTime;
            if (sweepStep < 0) { sweepStep = 0; sweepAt = now + 60f; ApplyQuality(0); RallyLog.Info("quality sweep: standing 60 s, then 10 s per step, twice"); return; }
            if (now < sweepAt - 6f) { sweepFrames.Clear(); return; }
            sweepFrames.Record(Time.unscaledDeltaTime);
            if (now < sweepAt) return;
            RallyLog.Info(FormattableString.Invariant($"quality sweep: step {QualityLadder.Current} median {sweepFrames.PercentileMs(0.5f):0.0} ms avg {sweepFrames.AvgMs:0.0} ms p90 {sweepFrames.PercentileMs(0.9f):0.0} ms ({QualityLadder.OffList(QualityLadder.Current)})"));
            if (++sweepStep > 2 * (QualityLadder.Steps + 1)) { qsweep = false; ApplyQuality(QualityLadder.StepOf(qualityLevel)); RallyLog.Info("quality sweep: done"); return; }
            ApplyQuality(sweepStep % (QualityLadder.Steps + 1));
            sweepAt = now + 10f;
        }
    }
}
