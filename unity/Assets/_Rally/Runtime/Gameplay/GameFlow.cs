using System;
using System.Collections.Generic;
using Rally.Actors;

namespace Rally.Gameplay
{
    /// <summary>The phases of legacy-js/src/main.js: loading → intro → countdown → racing → finished (+ free drive, which never finishes).</summary>
    public enum Phase : byte { Loading, Intro, Countdown, Racing, Finished }

    /// <summary>
    /// Pure game state: phase, stage clock, sector splits, penalties. The scene's GameController drives it
    /// with dt and events; the HUD reads it. Kept free of Unity types so the whole flow is unit-testable.
    /// </summary>
    public sealed class GameFlow
    {
        public const float CountdownSeconds = 3f;
        public Phase Phase { get; private set; } = Phase.Loading;
        public bool FreeDrive;
        public float Countdown { get; private set; }
        public float StageTime { get; private set; }      // s since the start line, penalties excluded
        public float PenaltyTime { get; private set; }
        public float TotalTime => StageTime + PenaltyTime;
        public readonly List<float> Splits = new List<float>();
        public readonly List<ActorHit> Hits = new List<ActorHit>();
        public int NearMisses { get; private set; }
        /// <summary>The one penalty for running a red light (World.RedLightWatch decides what counts).</summary>
        public const float RedLightPenaltySeconds = 10f;
        /// <summary>Red lights run this stage.</summary>
        public int RedLights { get; private set; }
        /// <summary>Hitting a cyclist or a pedestrian (owner 2026-12-25: "add significant time penalty"): three times a moose.</summary>
        public const float PersonHitPenaltySeconds = 60f;
        /// <summary>Cyclists and pedestrians hit this stage (counted in learner mode and free drive too).</summary>
        public int PeopleHit { get; private set; }
        /// <summary>Penalty for driving off the road (2026-12-02, wear on the car): seconds per km, counted per metre.</summary>
        public const float OffroadSecondsPerKm = 10f;
        /// <summary>Metres driven off the road this stage while racing.</summary>
        public float OffroadMetres { get; private set; }
        /// <summary>Roadside repairs (spare wheel, radiator patch), once each per stage: reset with the clock.</summary>
        public readonly RoadsideRepair Repair = new RoadsideRepair();
        /// <summary>Damage itself lives in the car (Rally.Vehicle.CarState.Damage); the flow only tracks the clock and penalties.</summary>
        public event Action<Phase> PhaseChanged;
        /// <summary>
        /// Learner mode (start screen LEARNER, owner 2026-12-13): no time is added for anything (red lights, off road, animals, RECOVER,
        /// repairs); the events are still counted and the clock runs. It may be switched at any moment (the L plate, 2026-12-15):
        /// switched on during the countdown or the run, the run is a learner run (<see cref="LearnerRun"/>).
        /// </summary>
        public bool Learner
        {
            get => learner;
            set { learner = value; if (value && (Phase == Phase.Countdown || Phase == Phase.Racing)) LearnerRun = true; }
        }
        bool learner;
        /// <summary>
        /// This run had learner mode on at any moment (owner 2026-12-15): set at the countdown of a new run, on by switching LEARNER on
        /// during it or carrying it on with LEARNER on, and never cleared by switching it off again. The top 10 marks such a run L.
        /// </summary>
        public bool LearnerRun { get; private set; }
        /// <summary>Every penalty goes through here: none in learner mode.</summary>
        void AddPenalty(float seconds) { if (!learner) PenaltyTime += seconds; }

        /// <summary>
        /// START ENGINE pressed while the stage still loads (the start screen is up and its button live from the first frame):
        /// remembered, and the countdown starts as soon as the world is ready, on the world already loading. Before 2026-12-10
        /// the press was dropped, the loader went on (LOADING TERRAIN, BUILDING THE ROAD AHEAD) and START looked like a reload.
        /// A new stage (<see cref="Reload"/>) forgets it.
        /// </summary>
        public bool StartWanted { get; private set; }
        public void WorldReady()
        {
            if (Phase != Phase.Loading) return;
            Set(Phase.Intro);
            if (StartWanted) { StartWanted = false; StartEngine(); }
        }
        /// <summary>A new stage arrives mid-room (host hand-over): back to Loading so the start screen returns until the world is ready.</summary>
        public void Reload() { Paused = false; StartWanted = false; FreeDrive = false; StageTime = 0; PenaltyTime = 0; NearMisses = 0; RedLights = 0; PeopleHit = 0; OffroadMetres = 0; Recoveries = 0; Repair.Reset(); Retired = false; Splits.Clear(); Hits.Clear(); Set(Phase.Loading); }
        /// <summary>
        /// Paused on the start screen (owner 2026-12-10: "going to menu and settings resets the drive to the start, just continue
        /// from where the car was"): MENU / Esc while driving keeps the car where it stands and the clock where it was; START ENGINE
        /// carries on (<see cref="StartEngine"/>). R (restart), a new stage and a finished stage still start from the line.
        /// </summary>
        public bool Paused { get; private set; }
        /// <summary>Esc / MENU: while driving, a pause (the clock and the stage's record kept); otherwise back to the start screen with a clean clock.</summary>
        public void ToMenu()
        {
            if (Phase == Phase.Loading) return;
            if (Phase == Phase.Racing || (Phase == Phase.Intro && Paused)) { Paused = true; Set(Phase.Intro); return; }
            ResetToLine();
        }
        void ResetToLine() { Paused = false; StageTime = 0; PenaltyTime = 0; NearMisses = 0; RedLights = 0; PeopleHit = 0; OffroadMetres = 0; Recoveries = 0; Repair.Reset(); Retired = false; Splits.Clear(); Hits.Clear(); Set(Phase.Intro); }
        /// <summary>START ENGINE / Enter: the countdown on the start screen; while loading it waits for the world (<see cref="StartWanted"/>).</summary>
        public void StartEngine()
        {
            if (Phase == Phase.Intro && Paused) { Paused = false; Set(Phase.Racing); return; }   // carry on where the car stands
            if (Phase == Phase.Loading) StartWanted = true;
            else if (Phase == Phase.Intro) { Countdown = CountdownSeconds; Set(Phase.Countdown); }
        }
        /// <summary>
        /// A reload after the browser dropped the tab (GameController.Resume.cs): on the start screen, paused, with the clock and
        /// penalties where they stood, so START ENGINE carries on like after MENU.
        /// </summary>
        public void Resume(float stageTime, float penaltyTime)
        {
            if (Phase != Phase.Intro) return;
            StageTime = Math.Max(0f, stageTime); PenaltyTime = Math.Max(0f, penaltyTime); Paused = true;
        }
        public void Restart() { Paused = false; StageTime = 0; PenaltyTime = 0; NearMisses = 0; RedLights = 0; PeopleHit = 0; OffroadMetres = 0; Recoveries = 0; Repair.Reset(); Splits.Clear(); Hits.Clear(); Countdown = CountdownSeconds; Set(Phase.Countdown); }

        public void Update(float dt)
        {
            switch (Phase)
            {
                case Phase.Countdown:
                    Countdown -= dt;
                    if (Countdown <= 0) { Countdown = 0; Set(Phase.Racing); }
                    break;
                case Phase.Racing:
                    StageTime += dt;
                    break;
            }
        }

        public void Sector() { if (Phase == Phase.Racing) Splits.Add(TotalTime); }
        public void Finish() { if (Phase == Phase.Racing && !FreeDrive) Set(Phase.Finished); }

        /// <summary>
        /// A finished route carries on as free drive (owner 2026-12-20: "when a routes is finished, the driving mode should switch to free
        /// drive"): racing again with no clock, after the finish's listeners have had the result. A retirement stays finished.
        /// </summary>
        public void ContinueFree()
        {
            if (Phase != Phase.Finished || Retired) return;
            FreeDrive = true; StageTime = 0; PenaltyTime = 0;
            Set(Phase.Racing);
        }

        /// <summary>R after <see cref="ContinueFree"/>: the route again (the line, its clock).</summary>
        public void BackToStage() => FreeDrive = false;

        /// <summary>An animal hit: time penalty here (none in free drive: no clock), damage through CarController.HitAnimal.</summary>
        public void OnHit(ActorHit hit)
        {
            Hits.Add(hit);
            if (!FreeDrive) AddPenalty(hit.PenaltySeconds);
        }

        /// <summary>A cyclist or a pedestrian hit: counted, and <see cref="PersonHitPenaltySeconds"/> onto the clock (none in free drive: no clock).</summary>
        public void OnPersonHit()
        {
            PeopleHit++;
            if (!FreeDrive) AddPenalty(PersonHitPenaltySeconds);
        }

        /// <summary>The car ran a red light (racing only): <see cref="RedLightPenaltySeconds"/> onto the clock.</summary>
        public void OnRedLight()
        {
            if (Phase != Phase.Racing) return;
            RedLights++;
            AddPenalty(RedLightPenaltySeconds);
        }

        /// <summary>The car drove <paramref name="metres"/> off the road (racing on a stage only): <see cref="OffroadSecondsPerKm"/> per km onto the clock.</summary>
        public void AddOffroad(float metres)
        {
            if (Phase != Phase.Racing || FreeDrive || metres <= 0f) return;
            OffroadMetres += metres;
            AddPenalty(metres * OffroadSecondsPerKm / 1000f);
        }

        /// <summary>A roadside repair is done (<see cref="RoadsideRepair"/>): its time onto the clock (racing on a stage only).</summary>
        public void OnRepair(float seconds)
        {
            if (Phase != Phase.Racing || FreeDrive || seconds <= 0f) return;
            AddPenalty(seconds);
        }

        /// <summary>Recoveries this stage (RECOVER, Backspace).</summary>
        public int Recoveries { get; private set; }
        /// <summary>RECOVER put the car back on the road: counted, and <see cref="Recovery.PenaltySeconds"/> onto the clock (racing on a stage only).</summary>
        public void OnRecover()
        {
            if (Phase != Phase.Racing) return;
            Recoveries++;
            if (!FreeDrive) AddPenalty(Recovery.PenaltySeconds);
        }

        /// <summary>The car is wrecked (CarState.Damage.Wrecked): the stage ends as a retirement.</summary>
        public bool Retired { get; private set; }
        public void Retire() { if (Phase == Phase.Racing) { Retired = true; Set(Phase.Finished); } }

        public void OnNearMiss() { NearMisses++; PenaltyTime = Math.Max(0, PenaltyTime - 1f); }

        void Set(Phase p)
        {
            Phase = p;
            if (p == Phase.Countdown) LearnerRun = learner;      // a new run from the line
            else if (p == Phase.Racing) LearnerRun |= learner;   // carried on after the start screen: LEARNER switched on there counts
            PhaseChanged?.Invoke(p);
        }
    }
}
