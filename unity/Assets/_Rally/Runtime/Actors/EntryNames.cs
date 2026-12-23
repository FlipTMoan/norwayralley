using System.Collections.Generic;

namespace Rally.Actors
{
    /// <summary>
    /// When to name the area the car drives into, for one kind of area (a place, a protected area): once per entry, not again while
    /// inside, not when the car comes back into the area it left less than <see cref="ReEntryM"/> of driving ago, and no flicker
    /// on a border: a change counts only once the new area (or none) has held for <see cref="SettleM"/> of driving. Pure: fed the
    /// area's name under the car (null outside) and the metres driven since the last call.
    /// </summary>
    public sealed class EntryWatch
    {
        /// <summary>Driving back into the area left less than this far ago is not a new entry.</summary>
        public const float ReEntryM = 1000f;
        /// <summary>A change of area counts once it has held this far (border hysteresis).</summary>
        public const float SettleM = 100f;

        readonly float settleM;
        /// <param name="settleM">A change counts once it has held this far: <see cref="SettleM"/>; 0 for a tunnel, whose mouths are sharp.</param>
        public EntryWatch(float settleM = SettleM) { this.settleM = settleM; }

        string inside, left, pending;
        bool hasPending;
        double odometer, leftAt = double.NegativeInfinity, pendingSince;

        /// <summary>The name to show now, or null.</summary>
        public string Step(string name, float metres)
        {
            odometer += metres;
            if (name == inside) { hasPending = false; return null; }
            if (!hasPending || name != pending) { hasPending = true; pending = name; pendingSince = odometer; }
            if (inside != null && odometer - pendingSince < settleM) return null;   // leaving an area settles; from nowhere into one: at once
            hasPending = false;
            if (inside != null) { left = inside; leftAt = pendingSince; }   // where the car went out
            inside = name;
            if (name == null) return null;
            return name == left && odometer - leftAt < ReEntryM ? null : name;
        }
    }

    /// <summary>
    /// The names shown on the status line on entry (owner 2026-12-21: the protected area's name, "FOKSTUMYRA NATURRESERVAT", and
    /// "place names of major places (suburbs in cities)", "GRÜNERLØKKA", "SANDVIKA"): one <see cref="EntryWatch"/> per kind of
    /// area, in priority order (the game: road tunnel, town, city district, protected area); entries at the same time are shown in that order,
    /// each for <see cref="ShowSeconds"/>. The caller looks the names up about once a second (<see cref="Step"/>) and asks every
    /// frame for the next one to show (<see cref="Next"/>).
    /// </summary>
    public sealed class EntryNames
    {
        /// <summary>How long the status line shows a name.</summary>
        public const float ShowSeconds = 4f;

        readonly EntryWatch[] kinds;
        readonly Queue<string> waiting = new Queue<string>();
        float freeAt = float.NegativeInfinity;

        /// <param name="sharp">So many of the first kinds have sharp ends (a tunnel): a change counts at once.</param>
        public EntryNames(int kindCount, int sharp = 0)
        {
            kinds = new EntryWatch[kindCount];
            for (int i = 0; i < kindCount; i++) kinds[i] = new EntryWatch(i < sharp ? 0f : EntryWatch.SettleM);
        }

        /// <summary>The name under the car of each kind (null outside), in priority order, after <paramref name="metres"/> of driving: new entries join the queue.</summary>
        public void Step(float metres, params string[] names)
        {
            for (int i = 0; i < kinds.Length; i++)
            {
                string n = kinds[i].Step(i < names.Length ? names[i] : null, metres);
                if (n != null) waiting.Enqueue(n);
            }
        }

        /// <summary>The name to put on the status line at <paramref name="now"/> (seconds), or null while one is still shown or none waits.</summary>
        public string Next(float now)
        {
            if (waiting.Count == 0 || now < freeAt) return null;
            freeAt = now + ShowSeconds;
            return waiting.Dequeue();
        }
    }
}
