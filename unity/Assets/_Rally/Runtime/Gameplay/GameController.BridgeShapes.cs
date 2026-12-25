using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Unity.Mathematics;

namespace Rally.Gameplay
{
    /// <summary>
    /// The superstructures of Norway's large bridges (Roads/BridgeShapeLayer, tasks/plan_20261223_tourist_sites.md package 1): towers, cables,
    /// arches and trusses, seen from several km. Made with the sights. Debug: <c>&amp;bridges=0</c> leaves them out and grades the decks as before.
    /// </summary>
    public sealed partial class GameController
    {
        BridgeShapeLayer bridgeShapes;

        void CreateBridgeShapes()
        {
            bridgeShapes?.Dispose();
            bridgeShapes = null;
            if (("&" + BrowserDom.UrlParams().TrimStart('?') + "&").Contains("&bridges=0&")) { BridgeTable.On = BridgePiers.On = false; RallyLog.Info("bridges: large ones off (&bridges=0)"); }
            if (!BridgeTable.On) return;
            bridgeShapes = new BridgeShapeLayer(world.Root, p => world.IsLoaded(FloatingOrigin.ToWorld(p, 0).xz) ? world.BaseHeightAt(p) : float.NaN, () => roads);
        }

        void UpdateBridgeShapes(float3 cameraPos, float3 carPos)
        {
            if (bridgeShapes == null) return;
            long t0 = FrameProbe.Start();
            bridgeShapes.RadiusScale = (nearDetail ? 0.6f : 1f) * (QualityLadder.IsOn(QualityFeature.Vegetation) ? 1f : 0.7f);
            bridgeShapes.Update(FloatingOrigin.ToUtm(cameraPos), FloatingOrigin.ToUtm(carPos));
            FrameProbe.Stop("bridges.update", t0);
        }

        void DisposeBridgeShapes() { bridgeShapes?.Dispose(); bridgeShapes = null; }

        /// <summary>The large bridges' layer (review shots, surveys); null when off.</summary>
        public BridgeShapeLayer BridgeLayer => bridgeShapes;
    }
}
