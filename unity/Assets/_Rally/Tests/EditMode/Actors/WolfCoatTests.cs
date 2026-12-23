using NUnit.Framework;
using Rally.Actors;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Tests.Edit.Actors
{
    /// <summary>
    /// The wolf's coat (2026-12-12: the owner found the wolves too pale): a Scandinavian grey wolf — a dark, grizzled back over
    /// tawny flanks and legs, a pale cream belly, a dark tail tip; only the wolf carries the fur shader's grizzle (vertex alpha).
    /// </summary>
    public class WolfCoatTests
    {
        static float Lum(Color32 c) => 0.3f * c.r + 0.59f * c.g + 0.11f * c.b;

        [Test]
        public void ADarkGrizzledBackTawnyFlanksAndACreamBelly()
        {
            var mid = new float3(0, 0.65f, 0f);
            Color32 spine = WolfMesh.BodyColour(mid, 1f), flank = WolfMesh.BodyColour(mid, -0.15f), belly = WolfMesh.BodyColour(mid, -1f);
            TestContext.WriteLine($"spine {spine}, flank {flank}, belly {belly}");
            Assert.Less(Lum(spine), 80f, "a dark saddle, not pale grey");
            Assert.Less(Lum(spine), Lum(flank) - 25f, "the back darker than the flanks");
            Assert.Greater(flank.r - flank.b, 28, "tawny flanks (warm, not grey: the old coat was 16)");
            Assert.Greater(Lum(belly), Lum(flank) + 30f, "a pale cream belly");
            Assert.Greater(spine.a, 150, "grizzled back");
            Assert.AreEqual(0, belly.a, "plain belly");
            Assert.That(WolfMesh.Leg.r - WolfMesh.Leg.b, Is.InRange(18, 40), "tawny-grey legs, not orange");
            Assert.Less(Lum(WolfMesh.TailTip), 40f, "dark tail tip");
        }

        [Test]
        public void OnlyTheWolfIsGrizzled()
        {
            var wolf = AnimalLooks.Build(ActorKind.Wolf, true, false, Antlers.None, 0);
            int grizzled = 0;
            foreach (var c in wolf.colors32) if (c.a > 100) grizzled++;
            Assert.Greater(grizzled, wolf.vertexCount / 5, "a good part of the wolf's coat");
            var moose = AnimalLooks.Build(ActorKind.Moose, true, false, Antlers.Hard, 0);
            foreach (var c in moose.colors32) Assert.AreEqual(0, c.a, "the moose's coat is plain");
            Object.DestroyImmediate(wolf); Object.DestroyImmediate(moose);
        }
    }
}
