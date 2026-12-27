using System.Globalization;
using Rally.Actors;
using Rally.Core;
using Rally.Geo;
using Rally.Opponents;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Gameplay
{
    /// <summary>
    /// Espa Bolleland while driving (World/Shops/EspaBolleland; owner 2026-12-27): a bun for who stops by the shop (<see cref="BunStop"/>), and the seller in yellow at her stand with a customer
    /// or two, who are among the people by the road (GameController.People.cs: drawn, stepped, hit and sent home there). Asked every other second far away.
    /// </summary>
    public sealed partial class GameController
    {
        BunStop bunStop;
        float nextEspa, lastEspa;
        RoadPerson espaSeller;

        void UpdateEspa()
        {
            float now = Time.unscaledTime;
            if (now < nextEspa) return;
            float dt = now - lastEspa;
            lastEspa = now; nextEspa = now + 2f;
            if (car == null || gpsOn || flow.Phase != Phase.Racing) return;
            float away = EspaBolleland.DistanceToShop(FloatingOrigin.ToUtm(car.State.Pos));
            if (away > 600f) return;
            nextEspa = now + 0.25f;
            if (away < PersonView.DrawM + 60f) BringEspaPeople();
            bunStop ??= new BunStop(BrowserDom.LocalGet(BunStop.StorageKey));
            if (!bunStop.Step(math.min(dt, 0.5f), EspaBolleland.DistanceToGrounds(FloatingOrigin.ToUtm(car.State.Pos)), math.length(car.State.Vel))) return;
            BrowserDom.LocalSet(BunStop.StorageKey, bunStop.Count.ToString(CultureInfo.InvariantCulture));
            Say(bunStop.Says, 5f);
            RallyLog.Info("espa: bun no. " + bunStop.Count);
        }

        void BringEspaPeople()
        {
            if (espaSeller != null && people.Exists(p => p.Person == espaSeller)) return;
            if (Sky == null || PeopleTest || PeopleDensity() <= 0f || people.Count + 3 > OpponentRace.MaxPeople) return;
            var seller = EspaBolleland.AtFront(EspaBolleland.StandAt, 0.55f);
            if (world.BuildingsAt(seller) == null) return;   // the shop first
            var now = PeopleNow(new double2(seller.E, seller.N));
            int n = now.Hour >= 7f && now.Hour < 22f ? 3 : 1;
            for (int i = 0; i < n; i++)
            {
                // the seller behind the stand, a customer before it, one on the way to the door
                var at = i == 0 ? seller : i == 1 ? EspaBolleland.AtFront(6.4f, 2.1f) : EspaBolleland.AtFront(11.9f, 1.1f);
                var to = i == 0 ? EspaBolleland.AtFront(EspaBolleland.StandAt, 2f) : i == 1 ? EspaBolleland.AtFront(5f, 1.2f) : EspaBolleland.AtFront(13f, 0.9f);
                var person = new RoadPerson(new PersonPlan { Kind = PersonKind.Walker, SpeedFactor = 0.5f, Forward = true }, StandingPath(at, to), 0f, PersonFree) { Work = PersonWork.Watch };
                var look = i == 0 ? PersonLook.Seller(1, now.WinterClothes) : PersonLook.Of(PersonKind.Walker, (uint)(i * 5 + 2), now.WinterClothes, false);
                int slot = 0;
                while (people.Exists(p => p.Slot == slot)) slot++;
                people.Add(new PersonOut { Person = person, View = PersonView.Create(person, look, world.Root, PersonToWorld, PersonGround, RallyLayers.Actors), Slot = slot });
                if (i == 0) espaSeller = person;
            }
            RallyLog.Info($"espa: {n} at the shop");
        }

        /// <summary>Somebody who stands at a point and looks at another.</summary>
        RoadPath StandingPath(Utm33 at, Utm33 to)
        {
            var p = new double2(at.E, at.N); var face = math.normalizesafe(new double2(to.E, to.N) - p, new double2(0, 1));
            float y = world.CarvedHeightAt(at); var side = new double2(face.y, -face.x);
            return new RoadPath
            {
                P = new[] { p - face * 0.3, p }, Out = new[] { side, side }, S = new[] { 0f, 0.3f }, Y = new[] { y, y }, Room = new float[2], Verge = new float[2],
            };
        }
    }
}
