using System;
using NUnit.Framework;
using Rally.Actors;
using Rally.Core;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Tests.World
{
    /// <summary>A click on an animal shows its name (owner 2026-12-23): what a click is, which animal it means, and that every layer answers.</summary>
    public class AnimalPickTests
    {
        static readonly float2 Size = new float2(1280, 720);
        static float4x4 Look(float3 eye, quaternion turn) => math.mul(float4x4.PerspectiveFov(math.radians(60f), 1280f / 720f, 0.3f, 5000f),
            math.mul(float4x4.Scale(1, 1, -1), math.fastinverse(float4x4.TRS(eye, turn, 1f))));
        static readonly float4x4 View = Look(new float3(0, 2, 0), quaternion.identity);
        static AnimalPick Pick(float2 at, bool touch = false) => new AnimalPick(View, new float3(0, 2, 0), Size, 60f, at, touch);
        static float2 Pixel(float3 p) { Assert.IsTrue(AnimalPick.ToView(View, p, out var v)); return v * Size; }

        [TearDown] public void OriginBack() => FloatingOrigin.Set(default);   // shared by every test of the run

        [Test]
        public void AClickIsShortAndStill()
        {
            var c = new ClickTap();
            c.Down(0, 100, 1.0, true); Assert.IsTrue(c.Up(0, 104, 1.2, 720f));
            Assert.IsFalse(c.Up(0, 104, 1.2, 720f), "one press, one click");
            c.Down(0, 100, 1.0, true); Assert.IsFalse(c.Up(0, 100, 1.6, 720f), "held");
            c.Down(0, 100, 1.0, true); Assert.IsFalse(c.Up(0, 130, 1.1, 720f), "dragged: the camera's");
            c.Down(0, 100, 1.0, false); Assert.IsFalse(c.Up(0, 100, 1.1, 720f), "a button's");
            // A finger holds GAS while two others tap, one after the other.
            c.Down(1, new float2(1200, 80), 1.0, false); c.Down(2, 300, 5.0, true); c.Down(3, 500, 5.05, true);
            Assert.IsTrue(c.Up(2, 312, 5.2, 720f)); Assert.IsFalse(c.Up(1, new float2(1200, 80), 5.3, 720f)); Assert.IsTrue(c.Up(3, 500, 5.3, 720f));
        }

        [Test]
        public void TheNearerAnimalWinsUnlessTheClickIsOnTheFartherOne()
        {
            float3 near = new float3(0, 2, 15), far = new float3(6f, 2, 120);
            AnimalFound Click(float2 at, Func<float3, float3, bool> sight = null)
            {
                var p = Pick(at);
                if (p.Near(near, 0.1f, out float s)) p.Take(s, "fossekall", "white-throated dipper", near, () => near);
                if (p.Near(far, 0.5f, out s)) p.Take(s, "elg", "moose", far, () => far);
                p.Best(sight, out var best);
                return best;
            }
            Assert.AreEqual("fossekall", Click(Pixel(near)).Norwegian);
            Assert.AreEqual("fossekall", Click((Pixel(near) + Pixel(far)) * 0.5f).Norwegian, "between them: the nearer");
            Assert.AreEqual("elg", Click(Pixel(far)).Norwegian, "on the farther one");
            Assert.AreEqual("elg", Click((Pixel(near) + Pixel(far)) * 0.5f, (eye, a) => a.z > 50f).Norwegian, "the nearer one is behind a house");
            Assert.IsNull(Click(new float2(100, 100)).Norwegian, "a click on nothing");
        }

        [Test]
        public void AFingerReachesFartherThanTheMouse()
        {
            var bird = new float3(0, 2, 15);
            var off = Pixel(bird) + new float2(60, 0);
            Assert.IsFalse(Pick(off).Near(bird, 0.1f, out _)); Assert.IsTrue(Pick(off, true).Near(bird, 0.1f, out _));
            Assert.IsFalse(Pick(Size / 2, true).Near(new float3(0, 2, -15), 1f, out _), "behind the camera");
        }

        [Test]
        public void TheLabelHasBothNames()
        {
            Assert.AreEqual("Fossekall · White-throated dipper", AnimalPick.Label("fossekall", "white-throated dipper"));
            Assert.AreEqual("Ørret · Brown trout", AnimalPick.Label("ørret", "brown trout"));
            Assert.AreEqual("Hooded crow", AnimalPick.Label("", "hooded crow"));
            foreach (ActorKind k in Enum.GetValues(typeof(ActorKind)))
            {
                var (no, en) = AnimalNames.Of(k);
                Assert.IsNotEmpty(no, $"{k}"); Assert.IsNotEmpty(en, $"{k}");
            }
        }

        /// <summary>Every kind of bird drawn is found by a click on it, followed, and asking changes nothing.</summary>
        [Test]
        public void EveryDrawnBirdAnswers()
        {
            FloatingOrigin.Set(new Utm33(0, 0));
            var layer = new BirdLayer(new Meadow()) { Density = 30f };
            try
            {
                var day = new DateTime(2026, 6, 10, 11, 0, 0);
                var time = new BirdTime(day, 45f);
                layer.SetDate(day);
                layer.Update(new Utm33(0, 0), 1000, new Utm33(-99999, -99999), 0f, timed: false);
                var eye = new float3(0, 12, 0);
                layer.Draw(eye, 1000, time, null, false);
                int drawn = layer.DrawnLast, found = 0;
                Assert.Greater(drawn, 20);
                foreach (BirdSpecies s in Enum.GetValues(typeof(BirdSpecies)))
                {
                    if (!layer.DrawnAt(s, out var m)) continue;
                    var pick = new AnimalPick(Look(eye, quaternion.LookRotation(math.normalize((float3)m.GetPosition() - eye), math.up())), eye, Size, 60f, Size / 2, false);
                    layer.Offer(pick);
                    Assert.IsTrue(pick.Best(null, out var a), $"{s}");
                    Assert.IsNotEmpty(a.Norwegian); Assert.IsNotEmpty(a.English);
                    Assert.AreEqual(BirdRules.Hen(s), a.Norwegian.EndsWith(" (hunn)"), $"{s}: {a.Norwegian}"); Assert.AreEqual(BirdRules.Hen(s), a.English.EndsWith(" (female)"), $"{s}: {a.English}");
                    var sp = (BirdSpecies)a.Bird;
                    StringAssert.StartsWith(BirdNames.Of(sp).no, a.Norwegian, "MY BIRDS gets the species of the name");
                    Assert.AreEqual(BirdNames.SpeciesOf(sp), sp); Assert.AreEqual(a.Norwegian.EndsWith(" (hunn)"), a.Sex == 'f');
                    if (BirdNames.HenOf(sp) == sp) Assert.AreEqual(' ', a.Sex, "not to be told");
                    Assert.Less(math.distance(a.At, a.Now().Value), 0.01f, "posed alone it is where it was drawn");
                    layer.Draw(eye, 1002, time, null, false);
                    if (a.Now() is float3 later) Assert.Less(math.distance(a.At, later), 60f, "followed");
                    layer.Draw(eye, 1000, time, null, false);
                    Assert.AreEqual(drawn, layer.DrawnLast, "asking changes nothing");
                    found++;
                }
                Assert.Greater(found, 3);
            }
            finally { layer.Dispose(); }
        }

        [Test]
        public void AFemaleAnswersAsOne()
        {
            FloatingOrigin.Set(new Utm33(0, 0));
            int hens = 0;
            for (int d = 0; d < 50; d++)
            {
                var layer = new BirdLayer(new Meadow()) { Density = 30f };
                try
                {
                    var day = new DateTime(2026, 5, 10, 11, 0, 0).AddDays(d); var time = new BirdTime(day, 45f); var eye = new float3(0, 12, 0);
                    layer.SetDate(day);
                    layer.Update(new Utm33(0, 0), 1000, new Utm33(-99999, -99999), 0f, timed: false);
                    layer.Draw(eye, 1000, time, null, false);
                    foreach (BirdSpecies s in Enum.GetValues(typeof(BirdSpecies)))
                    {
                        if (!BirdRules.Hen(s) || !layer.DrawnAt(s, out var m)) continue;
                        var pick = new AnimalPick(Look(eye, quaternion.LookRotation(math.normalize((float3)m.GetPosition() - eye), math.up())), eye, Size, 60f, Size / 2, false);
                        layer.Offer(pick);
                        Assert.IsTrue(pick.Best(null, out var a), $"{s}");
                        Assert.AreEqual(BirdNames.Of(s).no + " (hunn)", a.Norwegian); Assert.AreEqual(BirdNames.Of(s).en + " (female)", a.English);
                        hens++;
                    }
                }
                finally { layer.Dispose(); }
            }
            TestContext.WriteLine($"{hens} females asked");
            Assert.Greater(hens, 5);
        }

        [Test]
        public void ALeapingTroutAnswers()
        {
            FloatingOrigin.Set(new Utm33(0, 0));
            var layer = new TroutLayer(p => (true, 2f));
            try
            {
                Assert.IsTrue(layer.Add(new TroutRise { T = 10, At = new Utm33(0, 20), Leap = true, Length = 0.4f, Roll = 1f }));
                layer.Draw(new float3(0, 2, 0), 10.3, true);
                var pick = Pick(Pixel(new float3(0, 2.5f, 20)));
                layer.Offer(pick);
                Assert.IsTrue(pick.Best(null, out var a)); Assert.AreEqual("ørret", a.Norwegian); Assert.AreEqual(-1, a.Bird, "no bird");
                layer.Draw(new float3(0, 2, 0), 30, true);
                Assert.IsNull(a.Now(), "the rings are gone");
            }
            finally { layer.Dispose(); }
        }

        /// <summary>Open meadow with a wood in the east and the sea in the south.</summary>
        sealed class Meadow : IBirdWorld
        {
            public bool Ready(Utm33 p) => true;
            public float Top(Utm33 p) => p.N < -200 ? 0f : 10f;
            public float Natural(Utm33 p) => Top(p);
            public int Sea(Utm33 p) => p.N < -200 ? 1 : 0;
            public int Alpine(Utm33 p) => 0;
            public bool Wet(Utm33 p) => p.N < -200;
            public bool OpenWater(Utm33 p, out float surface, out bool sea) { surface = Rally.World.Water.SeaLevel; return sea = p.N < -200; }
            public float TreeLine(Utm33 p) => 900f;
            public float Forest(Utm33 p, out bool field) { field = p.E < 0; return p.E > 200 ? 0.5f : 0.05f; }
            public int Stand(Utm33 p) => LandcoverSplat.SpeciesSpruce;
            public bool HouseCell(long cx, long cy, out int count, out float area) { count = 0; area = 0f; return true; }
            public bool InHouse(Utm33 p, float margin) => false;
            public float RoofsOnRing(Utm33 centre, float radius, float half) => float.MinValue;
            public bool OnRoad(Utm33 p) => false;
            public bool OnCarriageway(Utm33 p, out double2 toVerge, out float metres) { toVerge = default; metres = 0f; return false; }
            public bool Tree(Utm33 p, float radius, out double2 trunk, out float groundY, out float height, out float crown, bool broadleaf = false)
            {
                trunk = math.round(new double2(p.E, p.N) / 20.0) * 20.0; groundY = 10f; height = 12f; crown = 2.9f;
                return p.E > 200 && math.distance(trunk, new double2(p.E, p.N)) <= radius;
            }
        }
    }
}
