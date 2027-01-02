using System;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using UnityEngine;

namespace Rally.Gameplay
{
    /// <summary>
    /// No square stays without its roads. Owner's phone, 2 Jan 2027 (Maridalsveien, 59.99885, 10.77187): the ground of a square was there, nothing was queued or asked for, and its roads never came:
    /// the car stood at the end of the asphalt for good. Once a second every square with its ground in and no roads drawn, and with nobody at work on it, is taken up again.
    /// </summary>
    public sealed partial class GameController
    {
        /// <summary>What a square without roads gets done.</summary>
        public enum LostRoads { None, Ask, AskAgain, Build }

        /// <summary>A square is left alone this long (s) after it was first found without work on it: a step between two frames is not a loss.</summary>
        const float LostAfter = 3f;
        /// <summary>Roads asked for and no answer and no failure in this time (s): the request is lost.</summary>
        public const float RoadsAnswerWithin = 60f;
        /// <summary>So often a square whose building failed is built again.</summary>
        public const int BuildTries = 3;

        /// <param name="d">The square's data, null: never asked for.</param>
        /// <param name="waitsItsTurn">It waits for its turn to ask (<see cref="OverlayTurn"/>).</param>
        /// <param name="paused">The roads' service is paused, or one of our own files for the roads is being asked for again (FileAsks): its lane goes on by itself.</param>
        public static LostRoads LostRoadsOf(TileOverlay d, bool waitsItsTurn, bool paused, float now)
        {
            if (waitsItsTurn) return LostRoads.None;
            if (d == null) return LostRoads.Ask;
            if (d.RoadsIn || d.Queued) return LostRoads.None;
            if (d.Roads != null) return d.Failed < BuildTries ? LostRoads.Build : LostRoads.None;
            return !paused && now - d.AskedAt > RoadsAnswerWithin ? LostRoads.AskAgain : LostRoads.None;
        }

        readonly Dictionary<TileKey, float> lostSince = new Dictionary<TileKey, float>();
        readonly List<TileKey> lostScratch = new List<TileKey>();
        float nextLostCheck; int lostFound;
        /// <summary><c>&amp;losesquares</c>: the first building of every square fails, to see that it is taken up again.</summary>
        bool loseSquares;

        void LostRoadsTick()
        {
            if (world == null || Time.realtimeSinceStartup < nextLostCheck) return;
            float now = nextLostCheck = Time.realtimeSinceStartup; nextLostCheck += 1f;
            lostScratch.Clear();
            foreach (var key in world.Tiles.Keys)
                if (key.Kind == TileKind.Coarse && world.Scheduler.IsReady(key)) lostScratch.Add(key);
            foreach (var key in lostScratch)
            {
                overlays.TryGetValue(key, out var d);
                var what = LostRoadsOf(d, overlayTurns.Contains(key), (breakers?.Overpass.IsOpen ?? false) || bundle?.Asks.Longest(FileAsks.ForRoads) > 0, now);
                if (what == LostRoads.None) { lostSince.Remove(key); continue; }
                if (!lostSince.TryGetValue(key, out float since)) { lostSince[key] = now; continue; }
                if (now - since < LostAfter) continue;
                lostSince.Remove(key); lostFound++;
                RallyLog.Warn(FormattableString.Invariant($"roads: {key} had its ground and no roads, and nobody at work on it ({(d == null ? "never asked" : d.Roads == null ? $"no answer in {now - d.AskedAt:0} s" : $"data in, building failed {d.Failed}x")}): {what}"));
                if (what == LostRoads.Build) { d.Pending |= d.Landed; QueueOverlay(key, d); }
                else { if (what == LostRoads.AskAgain) roadRegions?.Forget(key); AskOverlay(key); }
            }
            if (lostSince.Count > 64) lostSince.Clear();   // squares long gone
        }

        async void AskOverlay(TileKey key)
        {
            try { await FetchFeatures(key, cts.Token); }
            catch (OperationCanceledException) { }
            catch (Exception e) { RallyLog.Warn($"roads: {key} asked again and failed: {e.Message}"); }
        }

        /// <summary>A step of a square's building failed: said, and what has landed waits for the next try (<see cref="LostRoadsTick"/>), not lost with the step.</summary>
        void OverlayFailed(TileKey key, TileOverlay d, Exception e)
        {
            d.Failed++; d.Queued = false;
            RallyLog.Warn($"overlay: {key} building failed ({d.Failed}x): {e.GetType().Name}: {e.Message} {FirstLines(e.StackTrace, 3)}");
            if (d.RoadsIn) { var rest = d.Landed & ~(OverlayData.Roads | OverlayData.Surfaces); if (d.Failed < BuildTries) { d.Pending |= rest; QueueOverlay(key, d); } }
        }

        static string FirstLines(string text, int n)
        {
            if (string.IsNullOrEmpty(text)) return "";
            var lines = text.Split('\n'); return string.Join(" | ", lines, 0, Math.Min(n, lines.Length)).Trim();
        }

        /// <summary>For the debug text: the squares with ground and without roads, and why; "" when there is none.</summary>
        string LostRoadsReport()
        {
            if (world == null) return "";
            var sb = new System.Text.StringBuilder();
            foreach (var key in world.Tiles.Keys)
            {
                if (key.Kind != TileKind.Coarse || !world.Scheduler.IsReady(key)) continue;
                overlays.TryGetValue(key, out var d);
                if (d != null && d.RoadsIn) continue;
                sb.Append(sb.Length > 0 ? ", " : "").Append(key).Append(d == null ? overlayTurns.Contains(key) ? " waits its turn" : " never asked" : d.Roads == null ? FormattableString.Invariant($" no answer for {Time.realtimeSinceStartup - d.AskedAt:0} s") : d.Queued ? " being built" : $" lost, failed {d.Failed}x");
            }
            return FormattableString.Invariant($"squares without roads: {(sb.Length == 0 ? "none" : sb.ToString())} · taken up again {lostFound}x");
        }
    }
}
