using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using Rally.Gameplay;
using Rally.Core;
using Rally.Geo;
using Rally.Tests.Geo;
using Rally.World;

namespace Rally.Tests.Gameplay
{
    /// <summary>No square stays without its roads (GameController.LostRoads.cs; owner's phone, 2 Jan 2027, Maridalsveien 59.99885, 10.77187).</summary>
    public class LostRoadsTests : NoSyncContext
    {
        static GameController.LostRoads Of(TileOverlay d, bool turn = false, bool paused = false, float now = 100) => GameController.LostRoadsOf(d, turn, paused, now);

        [Test]
        public void ASquareNobodyWorksOnIsTakenUpAgain()
        {
            Assert.AreEqual(GameController.LostRoads.Ask, Of(null), "its ground is in and its data was never asked for");
            var d = new TileOverlay { AskedAt = 99 };
            Assert.AreEqual(GameController.LostRoads.None, Of(d), "just asked");
            Assert.AreEqual(GameController.LostRoads.AskAgain, Of(d, now: 99 + GameController.RoadsAnswerWithin + 1), "no answer and no failure: the request is lost");
            d.Roads = new RoadGraphData();
            Assert.AreEqual(GameController.LostRoads.Build, Of(d), "the data is in and nothing is queued");
            d.Failed = GameController.BuildTries;
            Assert.AreEqual(GameController.LostRoads.None, Of(d), "not for ever");
        }

        [Test]
        public void ASquareInWorkIsLeftAlone()
        {
            Assert.AreEqual(GameController.LostRoads.None, Of(null, turn: true), "waits for its turn to ask");
            Assert.AreEqual(GameController.LostRoads.None, Of(new TileOverlay { Roads = new RoadGraphData(), Queued = true }), "queued or being built");
            Assert.AreEqual(GameController.LostRoads.None, Of(new TileOverlay { Roads = new RoadGraphData(), RoadsIn = true }), "drawn");
            Assert.AreEqual(GameController.LostRoads.None, Of(new TileOverlay(), paused: true, now: 1000), "the service is paused: its lane asks again by itself");
        }

        [Test]
        public void WhatHasLandedIsKnownAfterItWasApplied()
        {
            var d = new TileOverlay { Roads = new RoadGraphData(), Signs = new SignSet(), Surfaces = TileOverlay.Used, Pending = OverlayData.None };
            Assert.AreEqual(OverlayData.Roads | OverlayData.Signs, d.Landed, "surfaces already drawn and let go are not applied again");
        }

        [Test]
        public void ARequestThatNeverEndsIsGivenUpAndAskedAnew()
        {
            int asked = 0; var never = new TaskCompletionSource<RoadGraphData>();
            var regions = new RoadRegions((b, ct) => { asked++; return never.Task; });
            var key = new TileKey(TileKind.Coarse, 1, 1); var k = RoadRegions.Of(key);
            regions.Region(k, CancellationToken.None); regions.Region(k, CancellationToken.None);
            Assert.AreEqual(1, asked, "one request shared by all that ask");
            regions.Forget(key); regions.Region(k, CancellationToken.None);
            Assert.AreEqual(2, asked);
        }
    }
}
