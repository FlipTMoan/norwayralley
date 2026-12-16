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
            int full = LiveCoarse(1f, 7000f, double2.zero, 3), phone = LiveCoarse(GameController.PhoneScale, 7000f, double2.zero, 3);
            Assert.Less(phone * 3, full, $"standing: phone {phone} vs full {full}");
            int fullD = LiveCoarse(1f, 7000f, new double2(30, 0), 600), phoneD = LiveCoarse(GameController.PhoneScale, 7000f, new double2(30, 0), 600);
            Assert.Less(phoneD * 2, fullD, $"driving: phone {phoneD} vs full {fullD}");
        }

        [Test]
        public void BudgetReason()
        {
            const string iphone = "Mozilla/5.0 (iPhone; CPU iPhone OS 18_0_1 like Mac OS X) AppleWebKit/605.1.15 CriOS/159.0 Mobile Safari/604.1";
            const string desktop = "Mozilla/5.0 (X11; Linux x86_64) Chrome/131.0 Safari/537.36";
            Assert.AreEqual("iOS", GameController.PhoneBudgetReason("", iphone, true, false));
            Assert.AreEqual("iOS", GameController.PhoneBudgetReason("", "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) Safari", true, false), "iPad as a Mac");
            Assert.IsNull(GameController.PhoneBudgetReason("", desktop, false, false));
            Assert.AreEqual("the last start stopped", GameController.PhoneBudgetReason("", desktop, false, true));
            Assert.AreEqual("link", GameController.PhoneBudgetReason("?drive=x&budget=phone", desktop, false, false));
            Assert.IsNull(GameController.PhoneBudgetReason("?budget=full", iphone, true, true));
        }
    }
}
