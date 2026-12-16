using System;
using UnityEngine;

namespace Rally.Gameplay
{
    /// <summary>
    /// What a reload needs to carry on a drive after a phone browser dropped the tab (tasks/plan_20261216_resume.md): the stage
    /// as a share link with the car's spot on it (<c>at=</c>), the address bar it was saved under, the stage clock, penalties,
    /// damage and a guest's room code. Kept in localStorage (<c>rally.resume</c>); never the player's real-world position.
    /// </summary>
    [Serializable]
    public sealed class ResumeSnapshot
    {
        /// <summary>Older than this, a reload starts as usual.</summary>
        public const long MaxAgeMs = 30L * 60 * 1000;
        public const int Format = 1;

        public int v = Format;
        /// <summary>Unix ms when saved.</summary>
        public long savedAt;
        /// <summary>The build that saved it (another build ignores it).</summary>
        public string build = "";
        /// <summary>The address bar's query when saved: a reload of the same page shows it again.</summary>
        public string address = "";
        /// <summary>The share-link query with <c>at=</c> (stage, car, settings, the car's spot on the route).</summary>
        public string query = "";
        public float stageTime, penaltyTime;
        /// <summary>Was racing (true) or paused on the start screen.</summary>
        public bool racing;
        /// <summary>CarDamage fields in order (see GameController.Resume.cs); empty: undamaged.</summary>
        public float[] damage = new float[0];
        /// <summary>The room joined as a guest ("" none; a host's room closes with its tab).</summary>
        public string room = "";

        public string Encode() => JsonUtility.ToJson(this);

        /// <summary>Null for empty, broken or other-format text.</summary>
        public static ResumeSnapshot Decode(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            try
            {
                var s = JsonUtility.FromJson<ResumeSnapshot>(text);
                return s != null && s.v == Format && !string.IsNullOrEmpty(s.query) ? s : null;
            }
            catch (Exception) { return null; }
        }

        /// <summary>Saved by this build, not in the future (a minute's clock skew allowed) and at most <see cref="MaxAgeMs"/> old.</summary>
        public bool Fresh(long nowMs, string buildId)
        {
            long age = nowMs - savedAt;
            return build == (buildId ?? "") && age >= -60000 && age <= MaxAgeMs;
        }

        /// <summary>This reload is the page it was saved on: the same address bar, or a bare address (home-screen icon).</summary>
        public bool Matches(string currentQuery)
        {
            string q = (currentQuery ?? "").TrimStart('?');
            return q.Length == 0 || q == (address ?? "").TrimStart('?');
        }
    }
}
