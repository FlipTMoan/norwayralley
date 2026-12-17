using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.World;

namespace Rally.Gameplay
{
    /// <summary>
    /// Phone memory budget (owner's iPhone 2026-12-16: iOS killed the tab at "Fetching terrain"). The full world keeps every
    /// coarse tile out to 7 km alive, with its houses, forest and roads: the wasm heap passed 1–2.5 GB in a minute at the start.
    /// On iPhone / iPad, after a start that died (the template sets <c>rally.safeStart</c>) or with <c>&amp;budget=phone</c>, the
    /// tile rings shrink to <see cref="PhoneScale"/> (TileScheduler.Budget), idle road networks are not kept and signs are drawn
    /// to 400 m. Measured 2026-12-16 (Oslo start, headless iPhone emulation): wasm heap ~2.0–2.2 GB with it vs ~2.3–2.6 GB without;
    /// not enough for an iPhone, the bulk is the road network's managed data and the town's sign, road and house meshes.
    /// <c>&amp;budget=full</c> turns it off.
    /// </summary>
    public sealed partial class GameController
    {
        public const float PhoneScale = 0.25f;
        /// <summary>Signs drawn out to 400 m instead of 1 km (a town tile holds 3 000–7 000 plates, ~40 k vertices per 128).</summary>
        const double SignScale = 0.4;
        /// <summary>Phones: only sign chunks (up to 128 posts) centred within this of the car get a mesh (SignLayer.ChunkRadius).</summary>
        const double SignChunkRadius = 250;
        bool phoneBudget, safeStart;

        /// <summary>Why the budget is on for this visit, or null: pure, for tests.</summary>
        public static string PhoneBudgetReason(string query, string userAgent, bool touch, bool safe)
        {
            query ??= ""; userAgent ??= "";
            if (query.Contains("budget=full")) return null;
            if (query.Contains("budget=phone")) return "link";
            if (safe) return "the last start stopped";
            if (userAgent.Contains("iPhone") || userAgent.Contains("iPad") || userAgent.Contains("iPod") || (userAgent.Contains("Macintosh") && touch)) return "iOS";
            return null;
        }

        void ChoosePhoneBudget(string query)
        {
            safeStart = BrowserDom.LocalGet("rally.safeStart") == "1";
            string ua = BrowserDom.PageInfo().Split('\t') is var p && p.Length > 2 ? p[2] : "";
            string why = PhoneBudgetReason(query, ua, BrowserDom.TouchUi(), safeStart);
            phoneBudget = why != null;
            if (phoneBudget) RallyLog.Info($"memory: phone budget on ({why}): terrain rings at {PhoneScale:0.00}×");
        }

        void ApplyPhoneBudget()
        {
            if (world != null) world.Scheduler.Budget = phoneBudget ? PhoneScale : 1f;
            if (roads != null) roads.KeepIdle = phoneBudget ? 0 : RoadGraph.KeepNetworks;
            if (signs != null) { signs.RadiusScale = phoneBudget ? SignScale : 1; signs.ChunkRadius = phoneBudget ? SignChunkRadius : 0; }
            RibbonMesh.KeepScratch = phoneBudget ? 0 : 2;
            BundleSource.CellsKept = phoneBudget ? 8 : BundleSource.MaxCells;
            if (roadRegions != null) roadRegions.KeepRegions = phoneBudget ? 6 : RoadRegions.Keep;
            if (safeStart) Say("SAFE START: THE LAST START STOPPED, SO LESS OF THE WORLD IS LOADED", 10f);
        }
    }
}
