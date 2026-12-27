using System;
using System.Collections.Generic;
using Rally.Core;
using Rally.Net;
using Rally.Track;
using Rally.Vehicle;
using Unity.Mathematics;

namespace Rally.Opponents
{
    /// <summary>
    /// Mode A RACE (plan §2.1): N AI cars from the roster (<see cref="Roster.Pick"/> by the stage seed) on the <see cref="StartGrid"/>
    /// slots 0..N−1 ahead of the player, who takes slot N (last) where the stage put them (same start on every device: the grid is
    /// built ahead of the player, the player is never moved). Each frame every AI car decides among the others and the player
    /// (<see cref="RaceTraffic"/>), then steps its own model. Positions count metres along the stage line. Pure: the game draws it
    /// (Gameplay/GameController.Opponents.cs) and the tests run it on bare grounds.
    /// </summary>
    public sealed class OpponentRace
    {
        public readonly OpponentCar[] Cars;
        /// <summary>Roster index of each car (pole first).</summary>
        public readonly int[] Who;
        public readonly Skill Skill;
        /// <summary>The player drives in learner mode: no blocking against them (§5.7).</summary>
        public bool LearnerPlayer;
        /// <summary>Metres the AI keeps clear of a learner's car on every side (§5.7).</summary>
        public const float LearnerClearance = 2f;
        RaceCar[] seen;
        /// <summary>The S a finished car is seen at: behind everyone, so no car follows it.</summary>
        public const float Gone = -1e9f;

        public OpponentRace(StageRoute route, ulong seed, int n, Skill skill)
        {
            Skill = skill;
            Who = Roster.Pick(seed, n, skill);
            Cars = new OpponentCar[Who.Length];
            for (int i = 0; i < Cars.Length; i++)
            {
                var c = Roster.All[Who[i]];
                Cars[i] = new OpponentCar(c.Car, route, seed ^ (ulong)(i + 1) * 0x9E37ul);
                Cars[i].Path.Skill = Roster.GripUse(skill, c.Pace); Cars[i].Path.Attack = Roster.AttackOf(skill);
                Cars[i].Path.Margin = c.Aggression > 0.5f ? 0.3f : 0.5f;   // §3.2: an aggressive driver uses more of the road
            }
            seen = new RaceCar[Cars.Length + 1 + MaxPeople];
            Splits = new RaceSplits(Cars.Length + 1);
            Splits.Clear();
            FinishTime = new float[Cars.Length];
            Projected = new bool[Cars.Length];
            for (int i = 0; i < Cars.Length; i++) FinishTime[i] = float.NaN;
        }

        /// <summary>Each car's race time at the line (NaN: not yet, or DNF) and whether it was projected (§2.1, shown "≈").</summary>
        public readonly float[] FinishTime;
        public readonly bool[] Projected;

        /// <summary>The player finished: every car still running goes on to the line at once in the kinematic model (its time projected).</summary>
        public void ProjectRest()
        {
            for (int i = 0; i < Cars.Length; i++)
            {
                var c = Cars[i];
                if (!float.IsNaN(FinishTime[i]) || c.Dnf) continue;
                FinishTime[i] = Clock + c.RunToLine() + c.Penalty;
                Projected[i] = !c.Dnf;
                if (c.Dnf) FinishTime[i] = float.NaN;
            }
        }

        /// <summary>Race time since the start (s; stands during the countdown) and the gap log; the player is car index <see cref="Cars"/>.Length.</summary>
        public float Clock;
        public readonly RaceSplits Splits;

        public Roster.Character Character(int i) => Roster.All[Who[i]];

        /// <summary>Grid slot <paramref name="slot"/> for a player at <paramref name="playerS"/> in slot <paramref name="playerSlot"/>: (S, metres right).</summary>
        public static (float s, float side) Slot(int slot, int playerSlot, float playerS, float half)
        {
            float pole = playerS + StartGrid.Offset(playerSlot, half).back;
            var o = StartGrid.Offset(slot, half);
            return (pole - o.back, o.side);
        }

        /// <summary>The race length from the player's grid slot (m; 0: to the stage's end). Set on an endless stage (the link's &amp;len= km).</summary>
        public float Length;

        float roadEnd = float.PositiveInfinity;
        /// <summary>The stage's metre where the road turns back on itself (an endless stage in a dead end): the race ends there at the latest.</summary>
        public float RoadEnd { get => roadEnd; set { roadEnd = value; SetFinish(); } }

        void SetFinish()
        {
            FinishAt = Length > 0f ? math.min(startS + Length, roadEnd) : float.PositiveInfinity;
            foreach (var c in Cars) c.FinishAt = FinishAt;
        }
        float startS;

        /// <summary>The finish line on the stage after <see cref="PlaceGrid"/> (m; infinite: the stage's end).</summary>
        public float FinishAt { get; private set; } = float.PositiveInfinity;

        /// <summary>Every car on its grid slot ahead of a player standing at <paramref name="playerS"/>, standing.</summary>
        public void PlaceGrid(float playerS, IGround ground, Func<int, bool> physics)
        {
            if (Cars.Length == 0) return;
            Clock = 0f;
            Splits.Clear();
            for (int i = 0; i < Cars.Length; i++) { FinishTime[i] = float.NaN; Projected[i] = false; }
            Cars[0].Path.Reset(playerS);
            startS = playerS;
            SetFinish();
            float half = Cars[0].Path.At(playerS).Half;
            for (int i = 0; i < Cars.Length; i++)
            {
                var (s, side) = Slot(i, Cars.Length, playerS, half);
                s = math.min(s, Cars[i].Path.Length - PathBuffer.Step);
                Cars[i].StartOver();
                Cars[i].Place(s, ground, physics(i), side);
            }
        }

        /// <summary>
        /// The cyclists and walkers along the stage near the player (owner 2026-12-25), on the line like cars: followed and passed with the same rules. Filled by
        /// the caller each frame; everybody keeps his place in the list (a pass under way knows whom it passes), S = <see cref="Gone"/> when he is away.
        /// </summary>
        public const int MaxPeople = 8;
        public readonly RaceCar[] People = new RaceCar[MaxPeople];
        public int PeopleCount;

        /// <summary>
        /// One frame: each car sees the others and <paramref name="player"/> (when <paramref name="hasPlayer"/>), decides, then steps;
        /// <paramref name="physics"/>(i) says which model car i wants; <paramref name="frozen"/>: the countdown.
        /// </summary>
        /// <summary>A frame however long, in steps of at most <see cref="MaxStep"/>: on a slow device a frame was cut to 50 ms and the field raced in slow motion (a third slower at 13 frames a second).</summary>
        public void Frame(float dt, IGround ground, IRoute route, in RaceCar player, bool hasPlayer, Func<int, bool> physics, bool frozen)
        {
            int n = math.clamp((int)math.ceil(dt / MaxStep - 1e-3f), 1, 5);
            for (int i = 0; i < n; i++) Step(math.min(dt / n, MaxStep), ground, route, player, hasPlayer, physics, frozen);
        }
        public const float MaxStep = 0.05f;

        /// <summary>Closed level crossings on the stage now: the metre of the stop line and whether the barriers are going down already (the game fills it each frame).</summary>
        public readonly List<(float s, bool down)> Stops = new List<(float, bool)>();

        public void Step(float dt, IGround ground, IRoute route, in RaceCar player, bool hasPlayer, Func<int, bool> physics, bool frozen)
        {
            int n = Cars.Length;
            for (int i = 0; i < n; i++)
            {
                seen[i] = RaceCar.Of(Cars[i]);
                if (Cars[i].Out) seen[i].S = Gone;   // past the line, or a wreck taken off the road: nobody follows or avoids it
            }
            int count = n;
            if (hasPlayer)
            {
                seen[count] = player;
                if (LearnerPlayer) { seen[count].HalfWidth += LearnerClearance; seen[count].HalfLength += LearnerClearance; }   // §5.7: 2 m clear of a learner
                count++;
            }
            if (hasPlayer) for (int k = 0; k < PeopleCount; k++) seen[count++] = People[k];
            var span = new ReadOnlySpan<RaceCar>(seen, 0, count);
            for (int i = 0; i < n; i++)
                if (!frozen) RaceTraffic.Decide(Cars[i], span, i, Character(i).Aggression,
                    new RaceTraffic.Rules { Skill = Skill, Player = hasPlayer ? n : -1, Learner = LearnerPlayer, Dt = dt });
            if (!frozen) for (int i = 0; i < n; i++) foreach (var stop in Stops) RaceTraffic.StopAt(Cars[i], stop.s, stop.down);
            for (int i = 0; i < n; i++) Cars[i].Step(dt, ground, route, physics(i), frozen);
            if (frozen) return;
            Clock += dt;
            for (int i = 0; i < n; i++)
            {
                if (!Cars[i].Out) Splits.Record(i, Cars[i].S, Clock);
                if (Cars[i].Finished && float.IsNaN(FinishTime[i])) FinishTime[i] = Clock + Cars[i].Penalty;
            }
            if (hasPlayer) Splits.Record(n, player.S, Clock);
        }

        /// <summary>
        /// The player's place (1 = leading, counting AI cars still in the race or finished ahead) and the nearest AI car ahead and
        /// behind along the line (−1 none) with the gaps in seconds, for the HUD.
        /// </summary>
        public (int place, int ahead, float gapAhead, int behind, float gapBehind) Around(float playerS, float playerSpeed)
        {
            int place = 1, ahead = -1, behind = -1;
            for (int i = 0; i < Cars.Length; i++)
            {
                var c = Cars[i];
                if (c.Retired) continue;
                if (c.S > playerS) { place++; if (!c.Finished && (ahead < 0 || c.S < Cars[ahead].S)) ahead = i; }
                else if (!c.Out && (behind < 0 || c.S > Cars[behind].S)) behind = i;
            }
            float ga = ahead >= 0 ? Splits.Gap(ahead, Cars[ahead].S, playerS, playerSpeed, Clock) : 0f;
            float gb = behind >= 0 ? Splits.Gap(Cars.Length, playerS, Cars[behind].S, Cars[behind].Speed, Clock) : 0f;
            return (place, ahead, ga, behind, gb);
        }

        /// <summary>Contacts between AI cars this frame (both sides owned here); a book per race keeps an impact to its first frame. Counted in <see cref="Contacts"/>.</summary>
        public void Collide(ContactBook book, double nowS)
        {
            for (int i = 0; i < Cars.Length; i++)
                for (int j = i + 1; j < Cars.Length; j++)
                {
                    var a = Cars[i]; var b = Cars[j];
                    if (a.Out || b.Out || math.abs(a.S - b.S) > 12f) continue;
                    var ba = OpponentContact.Box(a.State, a.Spec); var bb = OpponentContact.Box(b.State, b.Spec);
                    if (!CarContact.Overlap(ba, bb, out _, out _)) continue;
                    bool fresh = book.Touch(PairKey(i, j), nowS);
                    if (!OpponentContact.Resolve(ba, a.State.Vel, a.Spec.Mass, bb, b.State.Vel, b.Spec.Mass, fresh, out var hit)) continue;
                    a.TakeHit(hit.PushA, hit.DvA, hit.Normal, hit.Closing, hit.Mass, hit.New);
                    b.TakeHit(hit.PushB, hit.DvB, -hit.Normal, hit.Closing, hit.Mass, hit.New);
                    if (hit.New) Contacts++;
                }
        }

        /// <summary>AI–AI impacts so far (surveys: 0 at EASY).</summary>
        public int Contacts;

        static readonly string[] pairKeys = new string[64];
        static string PairKey(int i, int j)
        {
            int k = i * 8 + j;
            return k < pairKeys.Length ? pairKeys[k] ??= $"ai:{i}:{j}" : $"ai:{i}:{j}";
        }

        /// <summary>The race position (1 = leading) of a car at <paramref name="s"/> among the AI cars, the car itself excluded by index (−1: the player).</summary>
        public int PlaceOf(float s, int self = -1)
        {
            int place = 1;
            for (int i = 0; i < Cars.Length; i++)
                if (i != self && Cars[i].S > s) place++;
            return place;
        }
    }
}
