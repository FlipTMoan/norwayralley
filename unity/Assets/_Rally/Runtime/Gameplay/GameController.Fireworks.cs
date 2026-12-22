using System;
using Rally.Core;
using Rally.Presentation;
using Rally.World;

namespace Rally.Gameplay
{
    /// <summary>
    /// New Year fireworks (tasks/plan_20261221_fireworks.md; Core/Fireworks, Presentation/FireworksView): placed with the weather
    /// (the link's <c>&amp;fireworks=0</c> hides them, <c>&amp;fireworks=N</c> multiplies the rates), fed each frame with the
    /// houses and ground of the loaded tiles (the birds' house grid), the NEAR detail range and the QUALITY step; their bangs go
    /// through the car's sound (CarAudio: the game's mix, mute and first-gesture start).
    /// </summary>
    public sealed partial class GameController
    {
        FireworksView fireworks;
        FireworkGround fireworkGround;
        TileWorld fireworkWorld;

        /// <summary>PlaceWeather: the view on the sky, its density from the link.</summary>
        void PlaceFireworks(string query)
        {
            fireworks = Sky.GetComponent<FireworksView>();
            if (fireworks == null) fireworks = Sky.gameObject.AddComponent<FireworksView>();
            fireworks.Density = Fireworks.DensityByQuery(query);
            fireworks.Sound = (kind, gain) => { if (audio != null) audio.Firework(kind, gain); };
            if (fireworks.Density <= 0f) RallyLog.Info("fireworks: off (&fireworks=0)");
            else if (fireworks.Density != 1f) RallyLog.Info(FormattableString.Invariant($"fireworks: {fireworks.Density:0.#} times the rates (&fireworks=)"));
        }

        /// <summary>Each frame (before the view's LateUpdate): the world it plants in, the device's budget, the rumble into the car's sound.</summary>
        void UpdateFireworks()
        {
            if (fireworks == null) return;
            if (fireworkWorld != world)
            {
                fireworkGround?.Dispose();
                fireworkGround = world != null ? new FireworkGround(new TileBirdWorld(world)) : null;
                fireworkWorld = world;
            }
            fireworks.Ground = fireworkGround;
            fireworks.Near = world != null && world.Scheduler.Budget < 1f;   // NEAR detail range / the phone budget (GameController.PhoneBudget.cs)
            fireworks.QualityStep = QualityLadder.Current;
            if (audio != null) audio.FireworkRumble = fireworks.Rumble;
        }

        /// <summary>The debug window's fireworks line.</summary>
        string FireworksDebug() => fireworks != null ? fireworks.Describe() : "";

        /// <summary>The fireworks' view of the tiles: houses per 128 m cell, the drawn ground, and no launch in a house or on water.</summary>
        sealed class FireworkGround : IFireworkGround, IDisposable
        {
            readonly TileBirdWorld w;
            public FireworkGround(TileBirdWorld w) { this.w = w; }
            public bool Houses(long cx, long cy, out int count) => w.HouseCell(cx, cy, out count, out _);
            public float Ground(Utm33 p) => w.Top(p);
            public bool Blocked(Utm33 p) => w.Wet(p) || w.InHouse(p, 2f);
            public void Dispose() => w.Dispose();
        }
    }
}
