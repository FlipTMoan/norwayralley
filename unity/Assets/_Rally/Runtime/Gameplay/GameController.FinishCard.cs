using System;
using System.Collections.Generic;
using Rally.Core;
using Rally.UI;
using Rally.Vehicle;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Rally.Gameplay
{
    /// <summary>
    /// After the finish line (owner 2026-12-22): the car brakes to a smooth stop by itself, kept on the road by the learner guide
    /// (<see cref="FinishStop"/>), then the time card is shown (<see cref="FinishCardView"/>): splits about every 2 km and the finish against the best
    /// run on this route's list, the place in the race or on the list, top speed and average. Closing it drives on freely; a retirement has no card.
    /// </summary>
    public sealed partial class GameController
    {
        readonly StageRecord record = new StageRecord();
        FinishCard finishCard;
        FinishCardView finishView;
        float stopping = -1f;   // s since the line; negative: not stopping
        TopTenEntry? bestBefore;
        string finishSummary;
        (int place, int field, float first, float ahead)? raceResult;

        void WireFinishCard()
        {
            finishView = Hud.FinishView;
            if (finishView == null) return;
            finishView.Closed += CloseFinishCard;
            finishView.Restart += () => { CloseFinishCard(); Restart(); };
            finishView.TopTen += () => { string key = finishKey; CloseFinishCard(); if (key != null) ShowRouteTopTen(key, finishSummary, false); };
        }

        string finishKey;

        /// <summary>Metres from the start to the line of the run being timed (0: none).</summary>
        float TimedMetres => stage == null ? 0f : walk == null ? stage.Length - FinishBefore : race != null && !float.IsInfinity(race.FinishAt) ? race.FinishAt : 0f;

        /// <summary>Each frame of a timed run, before the finish is looked at.</summary>
        void RecordRun(float carS, float dt)
        {
            if (flow.Phase == Phase.Racing && !flow.FreeDrive) record.Step(carS, TimedMetres, flow.TotalTime, car.State.Speed, dt);
        }

        /// <summary>A new start forgets the last run; over the line (the stage still there) the card is filled and the stop begins.</summary>
        void OnFinishCardPhase(Phase p)
        {
            if (p == Phase.Countdown || p == Phase.Loading || p == Phase.Intro) { EndStop(); finishCard = null; finishView?.Hide(); Hud?.RefreshPause(); }
            if (p == Phase.Countdown) record.Clear();
            if (p != Phase.Finished || flow.Retired) return;
            raceResult = null;
            finishKey = RouteKeyNow();
            bestBefore = finishKey != null && top10.Routes.TryGetValue(finishKey, out var before) && before.Entries.Count > 0 ? before.Entries[0] : (TopTenEntry?)null;
            TopTenFinish();
            finishCard = MakeFinishCard();
            stopping = 0f;
        }

        FinishCard MakeFinishCard()
        {
            float length = TimedMetres, total = flow.TotalTime;
            var card = new FinishCard
            {
                Title = NamedRouteNow() ?? "FINISH", Driver = playerName, Learner = flow.LearnerRun, Car = Garage.Info(car.Kind).Name, Road = RoadNumber(car.State.Pos), HasList = finishKey != null,
                Time = HudController.Clock(total), Gap = bestBefore is { } e ? total - e.TimeMs / 1000 : double.NaN, Km = Km(length),
            };
            for (int i = 0; i < record.Splits.Length; i++)
            {
                float t = record.Splits[i];
                double best = bestBefore?.Splits is { } b && b.Length == record.Splits.Length ? b[i] / 1000.0 : double.NaN;
                card.Splits.Add((Km(StageRecord.At(i, length)), float.IsNaN(t) ? "–" : HudController.Clock(t), t - best));
            }
            if (flow.PenaltyTime >= 0.005f) card.Penalties = FormattableString.Invariant($"including {flow.PenaltyTime:0.00} s of penalties");
            card.Facts.Add(("TOP SPEED", FormattableString.Invariant($"{record.TopKmh:0} km/h")));
            card.Facts.Add(("AVERAGE", flow.StageTime > 0f ? FormattableString.Invariant($"{record.Metres / flow.StageTime * 3.6f:0} km/h") : "–"));
            if (finishKey != null)
            {
                card.NewBest = !flow.LearnerRun && (bestBefore == null || total * 1000 < bestBefore.Value.TimeMs);
                card.Facts.Add(("BEST TIME", card.NewBest ? HudController.Clock(total) : bestBefore is { } o ? HudController.Clock((float)(o.TimeMs / 1000)) : "–"));
            }
            return card;
        }

        static string Km(float m) => FormattableString.Invariant($"{m / 1000f:0.00} km");

        /// <summary>The last row: the place in the race, else on the route's list, and the gaps to the first and to the place ahead.</summary>
        void AddPlace(FinishCard card, float total)
        {
            if (raceResult is { } r)
            {
                while (card.Facts.Count < 3) card.Facts.Add(("", ""));
                card.Facts.Add(("PLACE IN THE RACE", FormattableString.Invariant($"{r.place} of {r.field}")));
                if (r.place > 1)
                {
                    card.Facts.Add(("TO THE WINNER", StageRecord.Gap(total - r.first)));
                    if (r.place > 2) card.Facts.Add(($"TO PLACE {r.place - 1}", StageRecord.Gap(total - r.ahead)));
                }
                return;
            }
            if (finishKey == null || flow.LearnerRun || !top10.Routes.TryGetValue(finishKey, out var route)) return;
            int at = 0;
            foreach (var e in route.Entries) if (e.Player != playerId && e.TimeMs <= total * 1000) at++;
            int field = 1;
            foreach (var e in route.Entries) if (e.Player != playerId) field++;
            card.Facts.Add(("YOUR PLACE", FormattableString.Invariant($"{at + 1} of {field}")));
            if (at == 0) return;
            var others = route.Entries.FindAll(e => e.Player != playerId);
            card.Facts.Add(("TO THE FIRST", StageRecord.Gap(total - others[0].TimeMs / 1000)));
            if (at > 1) card.Facts.Add(($"TO PLACE {at}", StageRecord.Gap(total - others[at - 1].TimeMs / 1000)));
        }

        /// <summary>The number of the road at a place ("63", "E39"), or null.</summary>
        string RoadNumber(Unity.Mathematics.float3 pos)
        {
            DebugRoad(pos);   // looks up the nearest road's tags
            string n = debugWay?.Tag("ref");
            if (string.IsNullOrEmpty(n)) return null;
            int cut = n.IndexOf(';');
            n = (cut > 0 ? n.Substring(0, cut) : n).Replace(" ", "");
            return n.Length <= 5 ? n : null;
        }

        /// <summary>Each frame after the line: the braking, then the card once the car stands.</summary>
        void UpdateFinishStop(float dt)
        {
            if (stopping < 0f || car == null) return;
            if (!flow.FreeDrive || flow.Phase != Phase.Racing) { EndStop(); return; }
            if (stopping == 0f)
            {
                car.Override = (state, input) => FinishStop.Input(input, state.Speed, stopping);
                if (car.Learner == null) car.Learner = learnerProbe ??= LearnerProbe;   // on the road until it stands
            }
            stopping += dt;
            if (!FinishStop.Done(car.State.Speed, stopping)) return;
            EndStop();
            if (finishCard == null || finishView == null) return;
            AddPlace(finishCard, finishedTime);
            Hud.SettingsVisible = false;
            finishView.Show(finishCard);
            TouchInput.Release();
            Hud.RefreshPause();
            RallyLog.Info("finish: time card shown");
        }

        void EndStop()
        {
            if (stopping < 0f) return;
            stopping = -1f;
            if (car == null) return;
            car.Override = null;
            ApplyLearner();
        }

        void CloseFinishCard()
        {
            HideRaceResult();   // driving on: no P4/4 box with the race's times (owner 2026-12-26)
            finishView?.Hide();
            Hud?.RefreshPause();
        }

        /// <summary>The card has the keys: Esc, Enter or gamepad B close it, R restarts. True while it is up.</summary>
        bool FinishCardKeys()
        {
            if (finishView == null || !finishView.Visible) return false;
            var kb = Keyboard.current; var gp = Gamepad.current;
            if (kb != null && kb.rKey.wasPressedThisFrame) { CloseFinishCard(); Restart(); }
            else if ((kb != null && (kb.escapeKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame)) || (gp != null && gp.buttonEast.wasPressedThisFrame)) CloseFinishCard();
            return true;
        }

        /// <summary>The player's place among the race's times (NaN: did not finish), the winner's time and the one just ahead. Pure, for tests.</summary>
        public static (int place, int field, float first, float ahead) RacePlace(IReadOnlyList<float> others, float mine)
        {
            int place = 1; float first = mine, ahead = float.NegativeInfinity;
            foreach (float t in others)
            {
                if (float.IsNaN(t) || t > mine) continue;
                place++; first = Mathf.Min(first, t); ahead = Mathf.Max(ahead, t);
            }
            return (place, others.Count + 1, first, ahead);
        }
    }
}
