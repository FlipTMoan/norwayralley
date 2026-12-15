using Rally.Core;
using Rally.Geo;
using Rally.World;

namespace Rally.Gameplay
{
    /// <summary>
    /// The near scenery (World/Scenery, tasks/plan_20261212_shores.md): shore bands, boulders, reeds, field fences and power lines.
    /// Made with the world's layers, invalidated where the verges are (new roads, houses, trees), updated around the camera.
    /// Debug: <c>&amp;scenery=0</c> leaves the layer out (frame-time and heap A/B in one build).
    /// </summary>
    public sealed partial class GameController
    {
        SceneryLayer scenery;

        void CreateScenery()
        {
            scenery?.Dispose();
            scenery = null;
            if (("&" + BrowserDom.UrlParams().TrimStart('?') + "&").Contains("&scenery=0&")) { RallyLog.Info("scenery: off (&scenery=0)"); CreateSights(); return; }
            scenery = new SceneryLayer(world.Root, new TileSceneryWorld(world, signs, lights));
            world.Trees.TileAdded += key => scenery?.Invalidate(key.Bounds);   // boulders keep clear of the new trunks
            CreateSights();   // GameController.Sights.cs
        }

        void DisposeScenery() { scenery?.Dispose(); scenery = null; DisposeSights(); }
    }
}
