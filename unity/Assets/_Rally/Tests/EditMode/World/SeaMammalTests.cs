using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Rally.Core;
using Rally.Gameplay;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Tests.World
{
    /// <summary>Whales and seals (owner 2026-12-23): the right ones in the right sea and month, clear of land, ferries and harbours, the same for everyone.</summary>
    public class SeaMammalTests
    {
        const float December = 12.5f, July = 7.5f, April = 4.5f;

        /// <summary>The origin is shared by every test of the run.</summary>
        [TearDown] public void OriginBack() => FloatingOrigin.Set(default);

        [Test]
        public void EachWhereAndWhenItIs()
        {
            float R(SeaMammal k, double lat, double lon, float m) => SeaMammalRules.Rate(k, lat, lon, m);
            Assert.Greater(R(SeaMammal.KillerWhale, 70.03, 20.97, December), 10f * R(SeaMammal.KillerWhale, 70.03, 20.97, July), "after the herring at Skjervøy");
            Assert.Greater(R(SeaMammal.Humpback, 70.03, 20.97, 1.1f), 0.04f); Assert.AreEqual(0f, R(SeaMammal.Humpback, 70.03, 20.97, April));
            Assert.AreEqual(0f, R(SeaMammal.Humpback, 59.0, 10.6, December), "none in the Oslofjord");
            Assert.Greater(R(SeaMammal.SpermWhale, 69.33, 15.6, July), 0f); Assert.AreEqual(0f, R(SeaMammal.SpermWhale, 60.4, 4.9, July), "off Andenes, not off Bergen");
            Assert.Greater(R(SeaMammal.Minke, 67.9, 13.0, July), 0f); Assert.AreEqual(0f, R(SeaMammal.Minke, 67.9, 13.0, December));
            foreach (float m in new[] { 1f, 4f, 7f, 10f, 12.9f }) Assert.Greater(R(SeaMammal.Porpoise, 59.0, 10.6, m), 0.1f, "porpoises everywhere, all year");
            Assert.AreEqual(0f, SeaMammalRules.Activity(12f, 30f)); Assert.AreEqual(1f, SeaMammalRules.Activity(4f, 30f)); Assert.AreEqual(0f, SeaMammalRules.Activity(4f, -12f)); Assert.Greater(SeaMammalRules.Activity(4f, -4f), 0.9f, "the blue noon of the polar night");
        }

        /// <summary>Every surfacing is whole, no jump while an animal shows, a third of the body out at most, and under most of the time.</summary>
        [Test]
        public void TheySurfaceAndVanish()
        {
            for (int k = 0; k < SeaMammalRules.Kinds; k++)
            {
                var kind = (SeaMammal)k; var spec = SeaMammalRules.Spec(kind);
                int up = 0, all = 0, breaches = 0;
                for (int g = 0; g < 40; g++)
                {
                    Assert.IsTrue(SeaMammalRules.Visit(kind, g, 3, 7, kind == SeaMammal.SpermWhale ? 69.3 : 69.9, kind == SeaMammal.SpermWhale ? 15.5 : 20.5, kind == SeaMammal.KillerWhale || kind == SeaMammal.Humpback ? December : 8.5f, 1e5f, out var v));
                    Assert.GreaterOrEqual(v.Count, spec.GroupMin); Assert.LessOrEqual(v.Count, spec.GroupMax);
                    var last = new SeaPose();
                    for (float s = 0; s <= SeaMammalRules.SlotS; s += 0.1f)
                    {
                        var p = SeaMammalRules.Pose(v, 0, v.From + s);
                        all++;
                        if (p.Act != SeaAct.Under) up++;
                        if (p.Act == SeaAct.Breach && last.Act != SeaAct.Breach) breaches++;
                        if (p.Act == SeaAct.Roll) Assert.Less(p.Y, 0f, $"{kind}: its middle stays under");
                        if (s > 0f && p.Act == last.Act && p.Act == SeaAct.Roll) Assert.Less(math.distance(p.Off, last.Off) + math.abs(p.Y - last.Y), 0.1f * (spec.SpeedMs + spec.Length) + 0.05f, $"{kind} at {s}");
                        last = p;
                    }
                    Assert.AreEqual(SeaAct.Under, SeaMammalRules.Pose(v, 0, v.From).Act, "nothing is cut off at the slot's start"); Assert.AreEqual(SeaAct.Under, SeaMammalRules.Pose(v, 0, v.From + 599.99).Act);
                }
                Assert.Less(up / (float)all, SeaMammalRules.Seal(kind) ? 0.4f : 0.28f, $"{kind}"); Assert.Greater(up / (float)all, 0.02f, $"{kind}");
                if (kind == SeaMammal.WhiteBeakedDolphin) Assert.Greater(breaches, 20); else Assert.Less(breaches, 30, $"{kind}: a leap is rare");
            }
        }

        /// <summary>The planned groups on a made-up coast.</summary>
        [Test]
        public void ClearOfLandFerriesAndHarboursAndNoneInland()
        {
            var layer = new SeaMammalLayer(new Coast()) { Density = 60f };
            try
            {
                var seen = new HashSet<SeaMammal>();
                for (int slot = 0; slot < 6; slot++)
                {
                    var eye = new Utm33(Coast.E0 - 40, Coast.N0);
                    layer.Update(eye, slot * 600.0 + 5, new DateTime(2026, 8, 10, 12, 0, 0), all: true);
                    foreach (var v in layer.Planned())
                    {
                        seen.Add(v.Kind);
                        if (v.Hauled) { Assert.IsTrue(math.distance(new double2(v.At.E, v.At.N), Coast.Rock) < Coast.RockR, "on the skerry"); continue; }
                        for (double s = 0; s < 600; s += 20)
                        {
                            var o = SeaMammalRules.Pose(v, 0, v.From + s).Off;
                            double e = v.At.E + o.x, n = v.At.N + o.y;
                            Assert.Greater(e - Coast.E0, SeaMammalRules.Spec(v.Kind).ShoreM * 0.7, $"{v.Kind} off the shore");
                            Assert.Greater(math.abs(n - Coast.FerryN), 180, $"{v.Kind} off the ferry line");
                        }
                    }
                }
                Assert.Contains(SeaMammal.Porpoise, seen.ToList()); Assert.Contains(SeaMammal.HarbourSeal, seen.ToList()); Assert.Contains(SeaMammal.Minke, seen.ToList());
                layer.Update(new Utm33(Coast.E0 - 20000, Coast.N0), 9000, new DateTime(2026, 8, 10, 12, 0, 0), all: true);
                Assert.AreEqual(0, layer.Groups, "none inland"); Assert.AreEqual(0, layer.HauledGroups);
            }
            finally { layer.Dispose(); }
        }

        [Test]
        public void TheSameForEveryoneAndTheClickNamesThem()
        {
            FloatingOrigin.Set(new Utm33(Coast.E0, Coast.N0));
            var a = new SeaMammalLayer(new Coast()) { Density = 60f }; var b = new SeaMammalLayer(new Coast()) { Density = 60f };
            try
            {
                var day = new DateTime(2026, 8, 10, 12, 0, 0);
                a.Update(new Utm33(Coast.E0, Coast.N0), 1300, day, all: true); b.Update(new Utm33(Coast.E0 + 300, Coast.N0 + 700), 1450, day, all: true);
                var other = b.Planned().Select(v => (v.Kind, v.At.E, v.At.N, v.Heading)).ToHashSet();
                Assert.Greater(a.Planned().Count(v => other.Contains((v.Kind, v.At.E, v.At.N, v.Heading))), a.Groups / 2);
                var eye = new float3(0, 5, 0); int named = 0;
                for (double t = 1300; t < 1700; t += 7)
                {
                    a.Update(new Utm33(Coast.E0, Coast.N0), t, day);
                    a.Draw(eye, 1f, 3f, 0f, null, false);
                    Assert.LessOrEqual(a.DrawnLast, SeaMammalLayer.MaxDrawn);
                    if (!a.Nearest(eye, out var kind, out var at)) continue;
                    var view = math.mul(float4x4.PerspectiveFov(math.radians(60f), 16f / 9f, 0.3f, 5000f), math.mul(float4x4.Scale(1, 1, -1), math.fastinverse(float4x4.TRS(eye, quaternion.LookRotation(math.normalize(at - eye), math.up()), 1f))));
                    var pick = new AnimalPick(view, eye, new float2(1280, 720), 60f, new float2(640, 360), false);
                    a.Offer(pick);
                    Assert.IsTrue(pick.Best(null, out var f)); Assert.AreEqual(SeaMammalRules.Names(kind).no, f.Norwegian);
                    Assert.Less(math.distance(f.At, f.Now().Value), 3f);
                    named++;
                }
                Assert.Greater(named, 20);
                a.Draw(eye, 0f, 14f, 0f, null, false);
                Assert.LessOrEqual(a.DrawnLast, a.HauledGroups * 6, "a gale: only those on land");
            }
            finally { a.Dispose(); b.Dispose(); }
        }

        [Test]
        public void MeshesAreLight()
        {
            for (int k = 0; k < SeaMammalRules.Kinds; k++)
            {
                var kind = (SeaMammal)k;
                var made = SeaMammalRules.Seal(kind) ? new[] { SeaMammalMesh.Seal(kind, false, false), SeaMammalMesh.Seal(kind, true, true) } : new[] { SeaMammalMesh.Body(kind, true, false), SeaMammalMesh.Body(kind, true, true) };
                Assert.Less(SeaMammalMesh.Triangles(made[0]), 320); Assert.Less(SeaMammalMesh.Triangles(made[1]), SeaMammalRules.Seal(kind) ? 320 : 110);
                foreach (var m in made) { Assert.AreEqual(1f, m.bounds.size.z, 0.12f, $"{kind}: a metre long"); foreach (var n in m.normals) Assert.AreEqual(1f, n.magnitude, 0.01f); UnityEngine.Object.DestroyImmediate(m); }
            }
        }

        [Test]
        public void TheLink()
        {
            Assert.AreEqual(1f, GameController.WhaleDensity("?drive=1,2")); Assert.AreEqual(0f, GameController.WhaleDensity("?a=1&whales=0")); Assert.AreEqual(20f, GameController.WhaleDensity("whales=20"));
        }

        /// <summary>A straight coast in Vesterålen's latitude: sea to the east, a ferry line across, a skerry 250 m out.</summary>
        sealed class Coast : ISeaMammalWorld
        {
            public const double E0 = 500000, N0 = 7650000, FerryN = 7651000, RockR = 22;
            public static readonly double2 Rock = new double2(E0 + 250, N0 - 300);
            public int Sea(Utm33 p) => p.E > E0 && math.distance(new double2(p.E, p.N), Rock) > RockR ? 1 : 0;
            public bool Lane(Utm33 p, float clear) => math.abs(p.N - FerryN) < clear;
            public bool Blocked(Utm33 p) => false;
            public float Ground(Utm33 p) => Sea(p) == 1 ? 0f : p.E > E0 ? 1.2f : 12f;
            public bool Built(Utm33 p, float radius) => false;
        }
    }
}
