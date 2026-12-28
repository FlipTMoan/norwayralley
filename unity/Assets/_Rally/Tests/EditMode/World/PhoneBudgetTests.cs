using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Gameplay;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Tests.World
{
    /// <summary>The phone memory budget (iPhone 2026-12-16): fewer coarse tiles alive, none dropped and fetched again, and who gets it.</summary>
    public class PhoneBudgetTests
    {
        static int LiveCoarse(float budget, float horizon, double2 velocity, int frames)
        {
            var s = new TileScheduler { Budget = budget };
            s.SetHorizon(horizon);
            var live = new HashSet<TileKey>(); int recreated = 0; var gone = new HashSet<TileKey>();
            s.Created += k => { if (k.Kind != TileKind.Coarse) return; if (gone.Contains(k)) recreated++; live.Add(k); };
            s.Disposed += k => { if (k.Kind != TileKind.Coarse) return; live.Remove(k); gone.Add(k); };
            for (int f = 0; f < frames; f++)
            {
                s.Update(new Utm33(1000 + f * velocity.x * 0.1, 1000 + f * velocity.y * 0.1), velocity, null);
                while (s.TryDequeue(out var k)) s.MarkReady(k);
            }
            Assert.AreEqual(0, recreated, "a tile dropped and created again (thrash)");
            return live.Count;
        }

        [Test]
        public void HalfBudgetKeepsFarFewerCoarseTiles_StandingAndDriving()
        {
            int full = LiveCoarse(1f, 7000f, double2.zero, 3), phone = LiveCoarse(GameController.NearScale, 7000f, double2.zero, 3);
            Assert.Less(phone * 3, full, $"standing: phone {phone} vs full {full}");
            int fullD = LiveCoarse(1f, 7000f, new double2(30, 0), 600), phoneD = LiveCoarse(GameController.NearScale, 7000f, new double2(30, 0), 600);
            Assert.Less(phoneD * 2, fullD, $"driving: phone {phoneD} vs full {fullD}");
            Assert.LessOrEqual(LiveCoarse(GameController.NearTight, 7000f, new double2(14, 0), 600), 4, "a heavy town at 50 km/h");
        }

        /// <summary>The most tiles of either kind alive at once on a winding 40 km stage driven at 180 km/h.</summary>
        static (int coarse, int fine) MostAlive(float budget)
        {
            var s = new TileScheduler { Budget = budget };
            s.SetHorizon(7000f);
            int coarse = 0, fine = 0, mostC = 0, mostF = 0;
            s.Created += k => { if (k.Kind == TileKind.Coarse) mostC = math.max(mostC, ++coarse); else mostF = math.max(mostF, ++fine); };
            s.Disposed += k => { if (k.Kind == TileKind.Coarse) coarse--; else fine--; };
            var line = new List<Utm33>(); double a = 0.3; var at = new Utm33(0, 0);
            for (int i = 0; i < 1000; i++) { line.Add(at); a += 0.25 * math.sin(i * 0.037) + 0.1 * math.sin(i * 0.21); at = new Utm33(at.E + 40 * math.cos(a), at.N + 40 * math.sin(a)); }
            for (int i = 0; i + 1 < line.Count; i++)
            {
                if (i % 5 == 0) s.SetPrefetchPath(line.GetRange(i, math.min(150, line.Count - i)));   // 6 km ahead, renewed every 200 m
                s.Update(line[i], (line[i + 1].Minus(line[i])) * (50.0 / 40), null);
                while (s.TryDequeue(out var k)) s.MarkReady(k);
            }
            return (mostC, mostF);
        }

        [TestCase(GameController.NearTight)]
        [TestCase(GameController.NearScale)]
        [TestCase(GameController.SmallWorldScale)]
        public void TheRingsFitTheSmallerTextureArrays(float budget)
        {
            var (coarse, fine) = MostAlive(budget);
            Assert.LessOrEqual(coarse, GameController.NearCoarseSlices, "coarse tiles alive at once");
            Assert.LessOrEqual(fine, GameController.NearFineSlices, "fine tiles alive at once");
        }

        [Test]
        public void AHeavyTownHoldsLessOfTheRouteAhead()
        {
            Assert.Greater(GameController.NearAhead(150L << 20), 5000f, "a country road: the whole buffer");
            Assert.AreEqual(1500f, GameController.NearAhead(240L << 20), 1f);
            Assert.AreEqual(1500f, GameController.NearAhead(500L << 20), 1f, "never less");
            float last = float.MaxValue;
            for (int mb = 100; mb < 300; mb += 10) { float a = GameController.NearAhead((long)mb << 20); Assert.LessOrEqual(a, last); last = a; }
        }

        [Test]
        public void EveryHiddenPictureHoldsOneLayerAndFiveOfThemTheWorld()
        {
            const int world = ~0;
            Assert.AreEqual(0, GameController.HiddenMask(0, world), "the sky alone");
            for (int round = 0; round < 3; round++)
            {
                int seen = 0;
                for (int k = 1; k <= GameController.HiddenLayers; k++)
                {
                    int m = GameController.HiddenMask(round * GameController.HiddenLayers + k, world);
                    if (k < GameController.HiddenLayers) Assert.AreEqual(1, math.countbits(m), $"round {round}, picture {k}: one layer");
                    Assert.AreEqual(0, seen & m, "a new layer every time"); seen |= m;
                }
                Assert.AreEqual(world, seen, "nothing left out");
            }
            Assert.AreEqual(0, GameController.HiddenMask(4, 0), "a layer the camera leaves out stays out");
        }

        [Test]
        public void DetailRangeChoice()
        {
            const string iphone = "Mozilla/5.0 (iPhone; CPU iPhone OS 18_0_1 like Mac OS X) AppleWebKit/605.1.15 CriOS/159.0 Mobile Safari/604.1";
            const string desktop = "Mozilla/5.0 (X11; Linux x86_64) Chrome/131.0 Safari/537.36";
            Assert.AreEqual((true, "iOS"), GameController.DetailFor("", iphone, true, false, null));
            Assert.IsTrue(GameController.DetailFor("", "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) Safari", true, false, null).near, "iPad as a Mac");
            Assert.AreEqual((false, "default"), GameController.DetailFor("", desktop, false, false, null));
            Assert.AreEqual((true, "the last start stopped"), GameController.DetailFor("", desktop, false, true, "full"), "a start that died is NEAR whatever was chosen");
            Assert.AreEqual((true, "settings"), GameController.DetailFor("", desktop, false, false, "near"));
            Assert.AreEqual((false, "settings"), GameController.DetailFor("", iphone, true, false, "full"));
            Assert.AreEqual((true, "link"), GameController.DetailFor("?drive=x&detail=near", desktop, false, false, "full"));
            Assert.AreEqual((false, "link"), GameController.DetailFor("?detail=full", iphone, true, true, null));
            Assert.AreEqual((true, "link"), GameController.DetailFor("?budget=phone", desktop, false, false, null), "the older name");
            const string android = "Mozilla/5.0 (Linux; Android 14; SM-A356B) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/159.0.0.0 Mobile Safari/537.36";
            Assert.AreEqual((true, "Android"), GameController.DetailFor("", android, true, false, null), "Android phones too (2959 MB in FULL, 2026-12-19)");
            Assert.AreEqual((true, "Android"), GameController.DetailFor("", "Mozilla/5.0 (Linux; Android 14; SM-X210) Chrome/159.0.0.0 Safari/537.36", true, false, null), "an Android tablet");
            Assert.AreEqual((false, "settings"), GameController.DetailFor("", android, true, false, "full"), "FULL chosen in SETTINGS stays");
            Assert.AreEqual((false, "link"), GameController.DetailFor("?detail=full", android, true, false, null));
        }

        /// <summary>Coarse tiles a stage's prefetch path creates on a scheduler with this budget (the car standing at its start).</summary>
        static HashSet<TileKey> StageCoarse(float budget, List<Utm33> path)
        {
            var s = new TileScheduler { Budget = budget };
            s.SetHorizon(7000f);
            s.SetPrefetchPath(path);
            s.Update(path[0], double2.zero, null);
            var keys = new HashSet<TileKey>();
            foreach (var k in s.Keys) if (k.Kind == TileKind.Coarse) keys.Add(k);
            return keys;
        }

        [Test]
        public void NearStagePrefetchTakesOnlyTheNeighboursTheLineComesNear()
        {
            // 5.5 km of stage north from a start in the middle of a tile, then east 408 m from the row of tiles below: FULL takes the
            // 3 × 3 block round every tile the line crosses; NEAR every tile under the line, its neighbours only where the line
            // passes within the near ring of them (Android 2026-12-19).
            var path = new List<Utm33>();
            for (int i = 0; i <= 87; i++) path.Add(new Utm33(1024, 1024 + i * 40));             // north on the tiles' middle line
            for (int i = 1; i <= 50; i++) path.Add(new Utm33(1024 + i * 40, 4504));             // east, 408 m from tile row 1
            var full = StageCoarse(1f, path);
            var near = StageCoarse(GameController.NearScale, path);
            var ring = StageCoarse(GameController.NearScale, new List<Utm33> { path[0] });       // NEAR without the line: its own rings
            var oldNear = new HashSet<TileKey>(ring);                                            // the old rule: every block, in NEAR too
            foreach (var p in path)
            {
                var u = TileKey.At(TileKind.Coarse, p);
                for (int dj = -1; dj <= 1; dj++) for (int di = -1; di <= 1; di++) oldNear.Add(new TileKey(TileKind.Coarse, u.I + di, u.J + dj));
            }
            foreach (var p in path) Assert.IsTrue(near.Contains(TileKey.At(TileKind.Coarse, p)), "every tile under the line: " + p);
            double side = TileScheduler.LoadRadius * GameController.NearScale;
            foreach (var k in near)
            {
                if (ring.Contains(k)) continue;
                double d = double.MaxValue;
                foreach (var p in path) d = math.min(d, k.RectDistance(p));
                Assert.LessOrEqual(d, side + 1e-6, "a neighbour the line passes near: " + k);
            }
            Assert.IsTrue(near.Contains(new TileKey(TileKind.Coarse, 1, 1)), "the east leg passes 408 m from it");
            Assert.IsFalse(near.Contains(new TileKey(TileKind.Coarse, -1, 1)), "the line runs 1 km from its west neighbours");
            Assert.IsTrue(full.Contains(new TileKey(TileKind.Coarse, -1, 1)), "FULL keeps the whole block");
            foreach (var k in oldNear) Assert.IsTrue(full.Contains(k), "FULL unchanged: " + k);
            Assert.Less(near.Count * 2, oldNear.Count, $"NEAR {near.Count} vs {oldNear.Count} coarse tiles with the whole blocks");
        }

        [Test]
        public void EveryTreesBarkAndLeavesAreInTheGroupThatPhonesLoadAtHalfSize()
        {
            Assert.IsTrue(UnityEngine.TextureMipmapLimitGroups.HasGroup("Trees"), "QualitySettings.asset");
            int n = 0;
            foreach (var guid in UnityEditor.AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/_Rally/Settings/Trees" }))
            {
                string path = UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
                if (!path.Contains("_bark") && !path.Contains("_foliage")) continue;
                Assert.AreEqual("Trees", UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.Texture2D>(path).mipmapLimitGroup, path); n++;
            }
            Assert.GreaterOrEqual(n, 18);
        }
    }
}
