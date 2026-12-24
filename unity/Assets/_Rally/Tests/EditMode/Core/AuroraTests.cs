using System;
using NUnit.Framework;
using Rally.Core;
using UnityEngine;

namespace Rally.Tests.Edit.Core
{
    /// <summary>
    /// The northern lights rule (Core/Aurora): north of Trondheim, in the dark winter half of the year, under a clear sky, a
    /// chance per night that rises with latitude; deterministic per night; bursts through the night; never NaN.
    /// </summary>
    public class AuroraTests
    {
        const double TromsoLat = 69.6496, TromsoLon = 18.956, BodoLat = 67.28, BodoLon = 14.40;
        static DateTime Utc(int y, int mo, int d, int h, int mi = 0) => new DateTime(y, mo, d, h, mi, 0, DateTimeKind.Utc);

        /// <summary>Share of nights (21 UTC, sun far down, clear) from 1 Oct to 15 Mar over three winters that are active.</summary>
        static float ActiveShare(double lat, double lon)
        {
            int on = 0, all = 0;
            for (int y = 2024; y <= 2026; y++)
                for (var d = Utc(y, 10, 1, 21); d < Utc(y + 1, 3, 15, 21); d = d.AddDays(1))
                {
                    all++;
                    if (Aurora.For(d, lat, lon, -30f, 0f).NightActive) on++;
                }
            return (float)on / all;
        }

        [Test]
        public void Chance_RisesWithLatitude_NoneAtTrondheimAndSouth()
        {
            float tromso = ActiveShare(TromsoLat, TromsoLon), bodo = ActiveShare(BodoLat, BodoLon);
            float namsos = ActiveShare(64.47, 11.5), trondheim = ActiveShare(63.43, 10.40), oslo = ActiveShare(59.91, 10.75);
            TestContext.WriteLine($"active nights: Tromsø {tromso:0.00}, Bodø {bodo:0.00}, Namsos {namsos:0.00}, Trondheim {trondheim:0.00}, Oslo {oslo:0.00}");
            Assert.That(tromso, Is.InRange(0.5f, 0.8f));
            Assert.That(bodo, Is.InRange(0.3f, tromso - 0.1f));
            Assert.That(namsos, Is.InRange(0.005f, 0.12f), "north Trøndelag: rarely");
            Assert.That(trondheim, Is.EqualTo(0f));
            Assert.That(oslo, Is.EqualTo(0f));
        }

        [Test]
        public void NoAurora_InSummer_ByDay_OrUnderOvercast()
        {
            // Summer: out of season, and the midnight sun at Tromsø (the real sun at local midnight).
            var mid = Utc(2026, 6, 21, 23);
            var sun = SunPosition.At(TromsoLat, TromsoLon, mid);
            Assert.That(sun.Apparent, Is.GreaterThan(0));
            Assert.That(Aurora.For(mid, TromsoLat, TromsoLon, (float)sun.Apparent, 0f).Strength, Is.EqualTo(0f));
            Assert.That(Aurora.For(mid, TromsoLat, TromsoLon, -30f, 0f).Chance, Is.EqualTo(0f), "June is out of season");
            // An active winter night (17 Jan 2026) at Tromsø: seen at 22:00 local when clear; not in twilight nor under overcast.
            var t = Utc(2026, 1, 17, 21);
            var clear = Aurora.For(t, TromsoLat, TromsoLon, -30f, 0f);
            Assert.That(clear.NightActive, Is.True);
            Assert.That(clear.Strength, Is.GreaterThan(0.2f));
            Assert.That(Aurora.For(t, TromsoLat, TromsoLon, Aurora.DarkStartDeg, 0f).Strength, Is.EqualTo(0f), "too light at −8°");
            Assert.That(Aurora.For(t, TromsoLat, TromsoLon, -11f, 0f).Strength, Is.InRange(0.01f, clear.Strength - 0.01f), "fading in through nautical twilight");
            var overcast = CloudLook.From(WeatherChoice.Preset(WeatherMode.Overcast)).Blocking;
            Assert.That(Aurora.For(t, TromsoLat, TromsoLon, -30f, overcast).Strength, Is.EqualTo(0f));
            var partly = CloudLook.From(WeatherChoice.Preset(WeatherMode.Partly)).Blocking;
            Assert.That(Aurora.For(t, TromsoLat, TromsoLon, -30f, partly).Strength, Is.InRange(0.01f, clear.Strength));
        }

        [Test]
        public void SameNight_SameAnswer_AcrossTheNightAndReloads()
        {
            var evening = Aurora.For(Utc(2026, 1, 17, 18), TromsoLat, TromsoLon, -30f, 0f);
            var lateNight = Aurora.For(Utc(2026, 1, 18, 3), TromsoLat, TromsoLon, -30f, 0f);
            Assert.That(lateNight.Night, Is.EqualTo(evening.Night), "one night from local noon to noon");
            Assert.That(lateNight.NightActive, Is.EqualTo(evening.NightActive));
            Assert.That(lateNight.Phase, Is.EqualTo(evening.Phase));
            var again = Aurora.For(Utc(2026, 1, 17, 18), TromsoLat, TromsoLon, -30f, 0f);
            Assert.That(again.Strength, Is.EqualTo(evening.Strength));
            Assert.That(Aurora.For(Utc(2026, 1, 18, 18), TromsoLat, TromsoLon, -30f, 0f).Night, Is.EqualTo(evening.Night + 1));
        }

        [Test]
        public void ActiveNight_SwellsAndBurstsThroughTheNight()
        {
            float min = 1f, max = 0f;
            for (int m = 0; m <= 12 * 60; m += 10)
            {
                float s = Aurora.For(Utc(2026, 1, 17, 16).AddMinutes(m), TromsoLat, TromsoLon, -30f, 0f).Strength;
                min = Mathf.Min(min, s); max = Mathf.Max(max, s);
            }
            Assert.That(max - min, Is.GreaterThan(0.25f), $"min {min}, max {max}");
            Assert.That(max, Is.LessThanOrEqualTo(1f));
        }

        [Test]
        public void Oval_OverTromsoOnQuietNights_SouthOnBigOnes_TowardsMagneticNorth()
        {
            var t = Utc(2026, 1, 17, 21);
            var tromso = Aurora.For(t, TromsoLat, TromsoLon, -30f, 0f);
            float strongest = 9999f;   // a big storm, as nature sends one some nights in ten years of winters
            for (int d = 0; d < 1500; d++) { var a = Aurora.For(Utc(2026, 1, 1, 22).AddDays(d), 63.9, 10.75, -30f, 0f); if (a.NightActive) strongest = Mathf.Min(strongest, a.NorthKm); }
            var oslo = Aurora.For(t, 59.91, 10.75, -30f, 0f, 0, force: true);
            Assert.That(tromso.NorthKm, Is.InRange(-400f, 300f), "near overhead at Tromsø");
            Assert.That(strongest, Is.InRange(200f, 1000f), "by themselves in the north from Trøndelag");
            Assert.That(oslo.NorthKm, Is.InRange(0f, Aurora.ChosenNorthKm), "chosen ON: high in the sky in Oslo too");
            Assert.That(tromso.PoleAzimuthDeg, Is.InRange(-35f, -15f), "magnetic north is north-north-west");
        }

        [Test]
        public void Forced_ShowsAnywhereDarkAndClear_StillNotByDayOrOvercast()
        {
            var t = Utc(2026, 7, 1, 23);
            Assert.That(Aurora.For(t, 59.91, 10.75, -20f, 0f, 0, force: true).Strength, Is.GreaterThan(0.2f));
            Assert.That(Aurora.For(t, 59.91, 10.75, 10f, 0f, 0, force: true).Strength, Is.EqualTo(0f));
            Assert.That(Aurora.For(t, 59.91, 10.75, -20f, 1f, 0, force: true).Strength, Is.EqualTo(0f));
            Assert.That(Aurora.ForcedByQuery("?drive=69.6,18.9&aurora=1"), Is.True);
            Assert.That(Aurora.ForcedByQuery("?drive=69.6,18.9&aurora=0"), Is.False);
            Assert.That(Aurora.ForcedByQuery(null), Is.Null);
            Assert.That(Aurora.ForcedByQuery("?w=clear"), Is.Null);
        }

        [Test]
        public void Chosen_OnLastsAllNight_OffIsOff_AutoIsNature()
        {
            // Owner 2026-12-24: "In weather selector allow toggle for northern lights".
            for (int h = 17; h < 31; h++)
            {
                var t = Utc(2026, 12, 20, 0).AddHours(h);
                Assert.That(Aurora.For(t, 59.91, 10.75, -20f, 0f, 0, true).Strength, Is.GreaterThanOrEqualTo(Aurora.ChosenActivity), $"ON, hour {h}");
                Assert.That(Aurora.For(t, TromsoLat, TromsoLon, -20f, 0f, 0, false).Strength, Is.EqualTo(0f), $"OFF, hour {h}");
                Assert.That(Aurora.For(t, TromsoLat, TromsoLon, -20f, 0f, 0, null).Strength, Is.EqualTo(Aurora.For(t, TromsoLat, TromsoLon, -20f, 0f).Strength));
            }
            for (int i = 0; i < 3; i++) Assert.That(Aurora.Index(Aurora.FromIndex(i)), Is.EqualTo(i));
            foreach (var c in new bool?[] { true, false }) Assert.That(Aurora.Parse(Aurora.ToQuery(c)), Is.EqualTo(c));
            Assert.That(Aurora.Hidden(5f, 0f), Does.Contain("DARK"));
            Assert.That(Aurora.Hidden(-20f, 1f), Does.Contain("CLEAR"));
            Assert.That(Aurora.Hidden(-20f, 0f), Is.Null);
        }

        [Test]
        public void BrokenInputs_GiveFiniteValues()
        {
            var t = Utc(2026, 1, 17, 21);
            foreach (var a in new[]
            {
                Aurora.For(t, double.NaN, double.NaN, float.NaN, float.NaN),
                Aurora.For(t, 90, 180, -90f, -1f, 0, true),
                Aurora.For(t, -90, -180, float.NegativeInfinity, 2f),
            })
            {
                Assert.That(float.IsNaN(a.Strength) || float.IsNaN(a.NorthKm) || float.IsNaN(a.PoleAzimuthDeg), Is.False);
                Assert.That(a.Strength, Is.InRange(0f, 1f));
            }
        }

        [Test]
        public void Look_StrongAurora_AddsGreenAmbient()
        {
            var sun = new Sun(-30, -30, 0, 0);
            var w = WeatherChoice.Preset(WeatherMode.Clear);
            var plain = SceneLook.Evaluate(sun, Moon.None, DayPalette.Default, w);
            var lit = SceneLook.Evaluate(sun, Moon.None, DayPalette.Default, w, 1f);
            Assert.That(lit.Aurora, Is.EqualTo(1f));
            float dg = lit.AmbientSky.g - plain.AmbientSky.g, dr = lit.AmbientSky.r - plain.AmbientSky.r, db = lit.AmbientSky.b - plain.AmbientSky.b;
            Assert.That(dg, Is.GreaterThan(0.01f));
            Assert.That(dg, Is.GreaterThan(2 * dr).And.GreaterThan(dg * 0.4f + db));
            Assert.That(SceneLook.Evaluate(sun, Moon.None, DayPalette.Default, w, float.NaN).Aurora, Is.EqualTo(0f));
        }
    }
}
