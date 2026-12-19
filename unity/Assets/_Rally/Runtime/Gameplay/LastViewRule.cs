namespace Rally.Gameplay
{
    /// <summary>
    /// When to keep a picture of the drive for the next start screen (owner 2026-12-19: "The background image on the initial screen
    /// should be an image from the last previous run in the game"; GameController.LastView.cs takes and stores it). Only while driving
    /// and not paused; the first after <see cref="FirstAfter"/> s of driving, then every <see cref="Every"/> s (the newest wins), each at
    /// the first good moment once due: the car on the ground at <see cref="MinKmh"/> km/h or more, the camera out of tunnels, and no
    /// loading cap (the scenery around is ready). A drive's last good moment is what the next start screen shows.
    /// </summary>
    public sealed class LastViewRule
    {
        public const float FirstAfter = 20f, Every = 45f, MinKmh = 30f;

        float driven, nextAt = FirstAfter;

        /// <summary>A new drive: the first picture after <see cref="FirstAfter"/> s again.</summary>
        public void Reset() { driven = 0f; nextAt = FirstAfter; }

        /// <summary>Seconds of driving counted so far (paused frames and other phases do not count).</summary>
        public float Driven => driven;

        /// <summary>Count <paramref name="dt"/> of driving; true when a picture should be taken now.</summary>
        public bool Tick(float dt, bool driving, bool paused, bool grounded, float kmh, bool cameraInTube, bool loadingCap)
        {
            if (!driving || paused) return false;
            driven += dt;
            if (driven < nextAt) return false;
            if (!grounded || kmh < MinKmh || cameraInTube || loadingCap) return false;   // due: wait for a good moment
            nextAt = driven + Every;
            return true;
        }
    }
}
