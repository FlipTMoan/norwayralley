using System;
using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Tests.World
{
    /// <summary>
    /// The birds heard with the engine off (owner 2026-12-25): how far, when, who and how often; the sounds' format; and the player in the made-up world of
    /// BirdTests with tones in place of the recordings.
    /// </summary>
    public class BirdSongTests
    {
        static BirdTime At(int month, int hour, float sun, float rain = 0f) => new BirdTime(new DateTime(2026, month, 10, hour, 0, 0), sun, rain);

        /// <summary>The format's writer, as Tools/birdsong.py: for each block the predictor and the step that miss least.</summary>
        static byte[] Encode(float[] x, int rate)
        {
            var d = new List<byte> { (byte)(rate / 1000) };
            int px1 = 0, px2 = 0;
            for (int b = 0; b + BirdSong.Block <= x.Length; b += BirdSong.Block)
            {
                double best = double.MaxValue; byte[] take = null; int t1 = 0, t2 = 0;
                for (int f = 0; f < 16; f++)
                    for (int shift = 0; shift < 13; shift++)
                    {
                        var o = new byte[1 + BirdSong.Block / 2]; o[0] = (byte)(shift << 4 | f);
                        int x1 = px1, x2 = px2; double miss = 0;
                        for (int i = 0; i < BirdSong.Block && miss < best; i++)
                        {
                            int want = (int)(x[b + i] * 32767f), guess = (BirdSong.A1[f] * x1 + BirdSong.A2[f] * x2) >> 6;
                            int q = math.clamp((int)math.round((want - guess) / (float)(1 << shift)), -8, 7);
                            int v = math.clamp((q << shift) + guess, -32768, 32767);
                            miss += (double)(want - v) * (want - v);
                            x2 = x1; x1 = v;
                            o[1 + i / 2] |= (byte)((q & 15) << (4 * (i & 1)));
                        }
                        if (miss < best) { best = miss; take = o; t1 = x1; t2 = x2; }
                    }
                d.AddRange(take); px1 = t1; px2 = t2;
            }
            return d.ToArray();
        }

        static float[] Tone(float hz, float seconds, int rate = 22050)
        {
            var x = new float[(int)(seconds * rate)];
            for (int i = 0; i < x.Length; i++) x[i] = 0.7f * math.sin(2f * math.PI * hz * i / rate) * math.saturate(i / 400f);
            return x;
        }

        internal static readonly byte[] Placeholder = Encode(Tone(3000f, 1.5f), 22050);

        [Test]
        public void TheFormatKeepsAWhistle([Values(400f, 1000f, 2500f, 4000f, 6500f, 8000f)] float hz)
        {
            var x = Tone(hz, 0.4f);
            var y = BirdSong.Decode(Encode(x, 22050), out int rate);
            Assert.AreEqual(22050, rate);
            double s = 0, n = 0;
            for (int i = 0; i < y.Length; i++) { s += x[i] * x[i]; n += (x[i] - y[i]) * (x[i] - y[i]); }
            Assert.Greater(10 * Math.Log10(s / n), 25, $"{hz} Hz");
            Assert.AreEqual(11025, Rate(Encode(Tone(400f, 0.1f, 11025), 11025)));
        }

        static int Rate(byte[] d) { BirdSong.Decode(d, out int rate); return rate; }

        [Test]
        public void QuieterWithDistanceToNothing()
        {
            Assert.AreEqual(1f, BirdSong.Gain(0f, 150f));
            for (float d = 0; d < 150f; d += 10f) Assert.Greater(BirdSong.Gain(d, 150f), BirdSong.Gain(d + 10f, 150f));
            Assert.AreEqual(0f, BirdSong.Gain(150f, 150f)); Assert.AreEqual(0f, BirdSong.Gain(400f, 150f));
            Assert.That(OwlSong.Gain(1500f, 2200f), Is.InRange(0.15f, 0.3f), "soft but heard"); Assert.AreEqual(0f, OwlSong.Gain(2200f, 2200f));
            foreach (var far in new[] { BirdSpecies.Crane, BirdSpecies.BlackThroatedDiver, BirdSpecies.Cuckoo, BirdSpecies.WhiteTailedEagle })
                Assert.Greater(BirdSong.Voice(far).Range, 2.5f * BirdSong.Usual, $"{far} carries far");
        }

        [Test]
        public void HeardWithTheEngineOff()
        {
            Assert.AreEqual(1f, BirdSong.Ear(true, 0f, false));
            Assert.That(BirdSong.Ear(false, 0f, false), Is.InRange(0.05f, 0.3f), "faint over an idling engine");
            Assert.AreEqual(0f, BirdSong.Ear(false, 8f, false), "driving");
            Assert.AreEqual(0f, BirdSong.Ear(true, 0f, true), "in a tunnel");
            Assert.AreEqual(1f, BirdSong.Weather(0f, 3f)); Assert.AreEqual(0f, BirdSong.Weather(3f, 3f), "heavy rain"); Assert.AreEqual(0f, BirdSong.Weather(0f, 15f), "strong wind");
            Assert.AreEqual(1f, BirdSong.Weather(float.NaN, float.NaN), "unknown weather is no rain and no wind");
        }

        [Test]
        public void MostSongAtDawnInSpring()
        {
            var v = BirdSong.Voice(BirdSpecies.Chaffinch); const BirdSpecies c = BirdSpecies.Chaffinch;
            float dawn = BirdSong.Share(c, At(5, 5, 5f)), noon = BirdSong.Share(c, At(5, 13, 45f)), evening = BirdSong.Share(c, At(5, 20, 5f)), october = BirdSong.Share(c, At(10, 13, 20f));
            Assert.Greater(dawn, evening); Assert.Greater(evening, noon); Assert.Greater(noon, october); Assert.Greater(october, 0f);
            Assert.IsFalse(v.Sings(10)); Assert.IsTrue(v.Sings(5));
        }

        /// <summary>Owner 2026-12-26: "Make sure only nocturnal birds are heard when dark, and daytime birds at daytime".</summary>
        [Test]
        public void InTheDarkOnlyNightBirdsByDayTheOthers()
        {
            foreach (BirdSpecies s in Enum.GetValues(typeof(BirdSpecies)))
            {
                var v = BirdSong.Voice(s); if (v.Range <= 0f) continue;
                foreach (int month in new[] { 1, 4, 5, 6, 10 })
                    foreach (float sun in new[] { -40f, -18f, -12f, -9f, -6.5f })
                        foreach (int hour in new[] { 0, 3, 5, 22 })
                        {
                            var g = new BirdGroup { Species = s, Count = 2, Wake = 0.01f, Seed = 5 }; var t = At(month, hour, sun);
                            bool heard = BirdSong.Awake(v.Hours, g, t) && BirdSong.Share(s, t) > 0f;
                            if (heard) Assert.IsTrue(s == BirdSpecies.Snipe || BirdSong.AtNight(s, month) > 0f || (s == BirdSpecies.Woodcock && sun > -9f), $"{s} in the dark (sun {sun}, month {month}, {hour} h)");
                        }
                float noon = BirdSong.Share(s, At(5, 12, 40f));
                if (s == BirdSpecies.Snipe || s == BirdSpecies.Woodcock) Assert.IsFalse(BirdSong.Awake(v.Hours, new BirdGroup { Species = s, Count = 1, Wake = 0.01f }, At(5, 12, 40f)) && noon > 0f, $"{s} at noon");
                else Assert.Greater(noon, 0f, $"{s} by day");
            }
            Assert.Greater(BirdSong.Share(BirdSpecies.Robin, At(5, 1, -9f)), BirdSong.Share(BirdSpecies.Blackbird, At(5, 1, -9f))); Assert.Greater(BirdSong.Share(BirdSpecies.Blackbird, At(5, 1, -9f)), 0f); Assert.AreEqual(0f, BirdSong.Share(BirdSpecies.Robin, At(10, 1, -30f)));
            foreach (var o in OwlSong.Kinds) { Assert.AreEqual(0f, OwlSong.Hours(o, 5f), $"{o} by day"); }
        }

        /// <summary>Owner 2026-12-26: "Birdsong should be much less common in cities or where houses are dense".</summary>
        [Test]
        public void FewBirdsSingAmongManyHouses()
        {
            Assert.AreEqual(1f, BirdSong.Among(0, 0f)); Assert.Greater(BirdSong.Among(12, 0.02f), 0.95f, "a farm road with some houses");
            Assert.Less(BirdSong.Among(40, 0.08f), 0.5f, "a housing area"); Assert.AreEqual(BirdSong.CityShare, BirdSong.Among(100, 0.1f), 1e-4f); Assert.AreEqual(BirdSong.CityShare, BirdSong.Among(14, 0.3f), 1e-4f, "few but large: a street of blocks");
            for (int n = 0; n < 120; n++) Assert.LessOrEqual(BirdSong.Among(n + 1, 0f), BirdSong.Among(n, 0f));
        }

        /// <summary>Owner 2026-12-26: "Dawn and evening coruss should be quite intense in April may". The thrushes begin before the sun is up, at a clock hour when small birds are not seen; the finches at sunrise.</summary>
        [Test]
        public void TheChorusOfAprilAndMay()
        {
            float dawn = BirdSong.Chorus(At(5, 4, 1f)), evening = BirdSong.Chorus(At(5, 21, 1f)), noon = BirdSong.Chorus(At(5, 13, 45f));
            Assert.Greater(dawn, 0.95f); Assert.Greater(evening, 0.7f); Assert.Less(evening, dawn); Assert.AreEqual(0f, noon); Assert.AreEqual(0f, BirdSong.Chorus(At(5, 1, -10f)), "dark");
            Assert.Greater(BirdSong.Chorus(new BirdTime(new DateTime(2026, 4, 20, 5, 30, 0), 1f)), 0.95f); Assert.AreEqual(0f, BirdSong.Chorus(At(8, 5, 1f))); Assert.AreEqual(0f, BirdSong.Chorus(At(1, 9, 1f)));
            bool On(BirdSpecies s, float sun, int hour) { var g = new BirdGroup { Species = s, Count = 1, Wake = 0.9f }; var v = BirdSong.Voice(s); return BirdSong.Awake(v.Hours, g, At(5, hour, sun)) && BirdSong.Share(s, At(5, hour, sun)) > 0f; }
            Assert.IsTrue(On(BirdSpecies.Blackbird, -4f, 3)); Assert.IsFalse(On(BirdSpecies.Chaffinch, -4f, 3), "the finches wait for the sun"); Assert.IsTrue(On(BirdSpecies.Chaffinch, 1.5f, 4));
            Assert.AreEqual(1f, BirdSong.Share(BirdSpecies.Blackbird, At(5, 4, 1f)), 0.05f); Assert.Greater(BirdSong.Share(BirdSpecies.Chaffinch, At(5, 5, 3f)), 0.9f);
        }

        // --- owls (owner 2026-12-25: "early spring owl hooting based on realistic locations on clear quiet nights") ----------------

        /// <summary>A place and a good vole year.</summary>
        static float Chance(BirdSpecies o, double lat, double lon, float ground = 200, float sea = 60000, float forest = 0.6f, bool conifer = true, bool fields = false, int houses = 0, float steep = 8, float drop = 5, float treeLine = 900, int year = 2022)
            => OwlSong.Chance(o, new BirdSite { Lat = lat, Lon = lon, GroundM = ground, SeaM = sea, Forest = forest, HousesAround = houses, SteepM = steep, DropM = drop, TreeLineM = treeLine }, conifer, fields, year);

        [Test]
        public void OwlsWhereTheyLive()
        {
            float East(BirdSpecies o) => Chance(o, 60.8, 11.45, 350);
            float West(BirdSpecies o) => Chance(o, 60.8, 6.4, 350);
            float Park(BirdSpecies o, double lat = 59.92, double lon = 10.72) => Chance(o, lat, lon, 40, 2000, 0.3f, false, false, 20);
            float Farm(BirdSpecies o) => Chance(o, 59.6, 10.9, 60, 9000, 0.15f, false, true, 3);
            float Crag(BirdSpecies o, double lat = 65.2, double lon = 12.0, float steep = 80) => Chance(o, lat, lon, 40, 200, 0.05f, false, false, 0, steep, 40, 350);
            Assert.Greater(East(BirdSpecies.TengmalmsOwl), 3f * West(BirdSpecies.TengmalmsOwl), "the conifer forests of the east first");
            Assert.Greater(East(BirdSpecies.PygmyOwl), 0f);
            Assert.Greater(Park(BirdSpecies.TawnyOwl), 0f, "old trees in a town"); Assert.Greater(Farm(BirdSpecies.TawnyOwl), 0f);
            Assert.AreEqual(0f, Park(BirdSpecies.TawnyOwl, 69.6, 18.9), "no tawny owls in the north");
            Assert.Greater(Farm(BirdSpecies.LongEaredOwl), 0f); Assert.AreEqual(0f, East(BirdSpecies.LongEaredOwl));
            Assert.Greater(Crag(BirdSpecies.EagleOwl), 0f, "crags by the sea"); Assert.Greater(Crag(BirdSpecies.EagleOwl), 2f * Crag(BirdSpecies.EagleOwl, steep: 8), "more than the low land");
            Assert.AreEqual(0f, East(BirdSpecies.EagleOwl)); Assert.Less(Crag(BirdSpecies.EagleOwl, 59.1, 10.5), 0.1f * Crag(BirdSpecies.EagleOwl), "hardly on the Oslofjord");
            Assert.Greater(East(BirdSpecies.GreatGreyOwl), 0f, "Hedmark"); Assert.AreEqual(0f, Chance(BirdSpecies.GreatGreyOwl, 59.6, 9.2, 350), "not in Telemark");
            Assert.AreEqual(0f, Chance(BirdSpecies.UralOwl, 60.8, 10.2, 350)); Assert.That(Chance(BirdSpecies.UralOwl, 61.2, 12.4, 400), Is.InRange(0.001f, 0.03f), "very rare, along the border");
            Assert.Less(Chance(BirdSpecies.TengmalmsOwl, 60.8, 11.4, 350, year: 2024), 0.6f * East(BirdSpecies.TengmalmsOwl), "few in a poor vole year");
            foreach (var o in OwlSong.Kinds)
            {
                Assert.AreEqual(0f, Chance(o, 60.3, 7.6, 1200, 60000, 0f, false), $"{o} above the tree line");
                foreach (float c in new[] { East(o), West(o), Park(o), Farm(o), Crag(o) }) Assert.LessOrEqual(c, OwlSong.MostChance);
            }
        }

        [Test]
        public void OwlsInEarlySpringOnStillClearNights()
        {
            foreach (var o in OwlSong.Kinds)
            {
                Assert.Greater(OwlSong.Season(o, 60.5, new DateTime(2026, 3, 20)), 0.9f, $"{o} in March");
                foreach (int month in new[] { 6, 7, 8, 11, 12 }) Assert.AreEqual(0f, OwlSong.Season(o, 60.5, new DateTime(2026, month, 15)), $"{o} month {month}");
                Assert.AreEqual(0f, OwlSong.Hours(o, 25f), $"{o} by day");
            }
            Assert.AreEqual(1f, OwlSong.Hours(BirdSpecies.TengmalmsOwl, -30f)); Assert.AreEqual(0f, OwlSong.Hours(BirdSpecies.PygmyOwl, -30f), "the pygmy owl at dusk"); Assert.AreEqual(1f, OwlSong.Hours(BirdSpecies.PygmyOwl, -4f));
            Assert.Greater(OwlSong.Hours(BirdSpecies.EagleOwl, -8f), 0.9f);
            Assert.AreEqual(1f, OwlSong.Calm(0.1f, 0f, 0f, 2f));
            Assert.AreEqual(0f, OwlSong.Calm(0.9f, 0f, 0f, 2f), "clouds"); Assert.AreEqual(0f, OwlSong.Calm(0.1f, 0.5f, 0f, 2f), "rain or snow"); Assert.AreEqual(0f, OwlSong.Calm(0.1f, 0f, 0f, 6f), "wind"); Assert.AreEqual(0f, OwlSong.Calm(0.1f, 0f, 0.9f, 1f), "fog");
        }

        [Test]
        public void OwlsAreRareAndTheSameForAll()
        {
            FloatingOrigin.Set(new Utm33(600, 640));
            var a = new BirdLayer(new BirdTests.TestWorld()); var b = new BirdLayer(new BirdTests.TestWorld());
            try
            {
                var la = new List<BirdLayer.NightOwl>(); var lb = new List<BirdLayer.NightOwl>();
                int nights = 0, second = 0, all = 0;
                for (int d = 0; d < 60; d++)
                {
                    var evening = new DateTime(2026, 3, 1, 22, 0, 0).AddDays(d);
                    a.Owls(new Utm33(1300, 700), evening, la, 99);
                    b.Owls(new Utm33(1400, 800), evening.AddHours(4), lb, 99);   // another player, after midnight
                    Assert.AreEqual(la.Count, lb.Count);
                    foreach (var o in la) Assert.IsTrue(lb.Exists(x => x.Seed == o.Seed && x.At.Equals(o.At) && x.Answer.Equals(o.Answer)));
                    if (la.Count > 0) nights++;
                    foreach (var o in la) { all++; if (o.Answers) second++; }
                }
                Debug.Log($"owls in the made-up world: {nights} of 60 nights, {all} owls, {second} answered");
                Assert.Less(nights, 60, "some nights are silent");
            }
            finally { a.Dispose(); b.Dispose(); }
            int on = 0;
            for (int i = 0; i < 2000; i++) if (OwlSong.Singing(77, i * 60.0, 1f)) on++;
            Assert.That(on / 2000f, Is.InRange(0.3f, 0.8f), "stretches of song and long pauses");
            Assert.IsFalse(OwlSong.Singing(77, 1e6, 0f));
        }

        [Test]
        public void PhrasesDoNotHangOnTheFrameRate()
        {
            for (ulong seed = 1; seed < 20; seed++)
            {
                int Count(double step) { int n = 0; for (int i = 0; i * step < 600.0; i++) if (BirdSong.Begins(seed * 7919, 9f, 0.8f, 1e8 + i * step, 1e8 + (i + 1) * step)) n++; return n; }
                int fast = Count(0.25), slow = Count(1.0);
                Assert.AreEqual(fast, slow, "the same phrases at four ticks a second and at one");
                Assert.That(fast, Is.InRange(30, 75), "some 53 of the 67 nine second stretches in ten minutes");
            }
        }

        [Test]
        public void NeverWhollyInOneEar()
        {
            var right = BirdChoir.Heard(new float3(50f, 0f, 0f)); var left = BirdChoir.Heard(new float3(-50f, 0f, 1f)); var behind = BirdChoir.Heard(new float3(1f, 0f, -80f));
            Assert.That(right.x, Is.InRange(0.8f, 0.9f)); Assert.That(left.x, Is.InRange(-0.9f, -0.8f)); Assert.Less(behind.z, -0.9f);
            Assert.AreEqual(1f, math.length(BirdChoir.Heard(new float3(3f, 40f, 9f))), 1e-3f);
        }

        /// <summary>Every sound in the game belongs to a bird with a voice, and all together they are small.</summary>
        [Test]
        public void TheSoundsAreOfBirdsWithAVoice()
        {
            long bytes = 0;
            foreach (var t in Resources.LoadAll<TextAsset>("Birdsong"))
            {
                bytes += t.bytes.Length;
                var name = t.name.Split('_');
                Assert.IsTrue(((Enum.TryParse(name[0], out BirdSpecies s) && (BirdSong.Voice(s).Range > 0f || Array.IndexOf(OwlSong.Kinds, s) >= 0)) || Enum.TryParse(name[0], out NightVoice _)) && (name[1] == "song" || name[1] == "call"), t.name);
                var x = BirdSong.Decode(t.bytes, out int rate);
                Assert.That(x.Length / (float)rate, Is.InRange(0.2f, 12f), t.name + " length");
                float peak = 0f; foreach (float v in x) peak = math.max(peak, math.abs(v));
                Assert.That(peak, Is.InRange(0.2f, 1f), t.name + " peak");
            }
            Assert.LessOrEqual(bytes, 2 * 1024 * 1024, "2 MB for all");
            foreach (BirdSpecies s in Enum.GetValues(typeof(BirdSpecies)))
                if (BirdSong.Voice(s).Range > 0f)
                    Assert.IsTrue(Resources.Load<TextAsset>($"Birdsong/{BirdSong.SoundOf(s)}_song") != null || Resources.Load<TextAsset>($"Birdsong/{BirdSong.SoundOf(s)}_call") != null, $"{s} has a sound");
        }

        /// <summary>The made-up world with one house in twenty-five: a village by a wood (as it is: 230 houses in a bird's square, a dense town).</summary>
        static BirdTests.TestWorld Village() { var w = new BirdTests.TestWorld(); int k = 0; w.Houses.RemoveAll(_ => k++ % 25 != 12); return w; }

        /// <summary>The birds one sees are too few to fill a May morning (BirdLayer.Song): their fellows in the leaves sing too, of the same species only.</summary>
        [Test]
        public void AMayMorningIsFullOfSong()
        {
            FloatingOrigin.Set(new Utm33(1000, 700));
            int all = 0, winter = 0;
            for (int d = 0; d < 12; d++)
            {
                all += Heard(new BirdTime(new DateTime(2026, 5, 15 + d, 5, 30, 0), 8f)); winter += Heard(new BirdTime(new DateTime(2026, 1, 15 + d, 11, 0, 0), 5f));
            }
            Debug.Log($"birds in hearing where town and wood meet: May {all / 12f:0.0}, January {winter / 12f:0.0}");
            Assert.That(all / 12f, Is.InRange(5f, 60f)); Assert.Less(winter, all);
            int dawn = 0, light = 0, noon = 0, july = 0;
            for (int d = 0; d < 8; d++)
            {
                dawn += Heard(new BirdTime(new DateTime(2026, 5, 3 + d, 5, 20, 0), 2f)); light += Heard(new BirdTime(new DateTime(2026, 5, 3 + d, 4, 10, 0), -3f));
                noon += Heard(new BirdTime(new DateTime(2026, 5, 3 + d, 13, 0, 0), 45f)); july += Heard(new BirdTime(new DateTime(2026, 7, 20 + d, 5, 20, 0), 2f));
            }
            Debug.Log($"in hearing: first light {light / 8f:0.0}, sunrise {dawn / 8f:0.0}, noon {noon / 8f:0.0}, a July sunrise {july / 8f:0.0}");
            int among = 0; for (int d = 0; d < 8; d++) among += Heard(new BirdTime(new DateTime(2026, 5, 3 + d, 5, 20, 0), 2f), true);
            Debug.Log($"in hearing at sunrise: a village {dawn / 8f:0.0}, a dense town {among / 8f:0.0}"); Assert.Less(among, 0.4f * dawn, "owner 26 Dec 2026: much less common where houses are dense");
            Assert.Greater(dawn / 8f, 15f, "the chorus of May (owner 26 Dec 2026: quite intense)"); Assert.Greater(dawn, 2 * noon); Assert.Greater(light / 8f, 4f, "the thrushes and robins before the sun"); Assert.Greater(dawn, july);

            int Heard(BirdTime time, bool town = false)
            {
                var layer = new BirdLayer(town ? new BirdTests.TestWorld() : Village());
                try
                {
                    var here = new Utm33(1000, 700); var ear = new float3(0f, 12f, 0f); var singers = new List<BirdLayer.Singer>();
                    layer.SetDate(time.Local); layer.Update(here, 1000, here, 0f, false); layer.Draw(ear, 1000, time, null, false);
                    layer.Singers(ear, singers);
                    if (BirdSong.Chorus(time) <= 0.3f) foreach (var s in singers) Assert.Greater(layer.Stats.Groups[(int)s.Species], 0, $"{s.Species} is placed near by");
                    return singers.Count;
                }
                finally { layer.Dispose(); }
            }
        }

        [Test]
        public void TheBirdsNearAreHeardAndFadeWhenDriving()
        {
            FloatingOrigin.Set(new Utm33(600, 640));
            var world = Village();
            var layer = new BirdLayer(world) { Density = 20f };
            var choir = new BirdChoir();
            var asked = new HashSet<string>();
            choir.Load = name => { asked.Add(name); return Placeholder; };
            try
            {
                var here = new Utm33(600, 640); var ear = new float3(0f, 12f, 0f); var time = At(5, 6, 8f);
                layer.SetDate(time.Local);
                double t = 1000;
                int most = 0;
                void Run(float level, float seconds)
                {
                    for (float s = 0; s < seconds; s += 0.05f, t += 0.05)
                    {
                        layer.Update(here, t, here, 0f, false);
                        layer.Draw(ear, t, time, null, false);
                        choir.Update(layer, level, ear, quaternion.identity, t, time, 0.2f, 2f, 0.05f);
                        most = math.max(most, choir.Sounding);
                    }
                }
                Run(0f, 5f);
                Assert.AreEqual(0, asked.Count, "driving: nothing is read");
                Run(1f, 60f);
                Assert.Greater(asked.Count, 2, "a town in May: several species");
                Assert.That(most, Is.InRange(2, BirdChoir.ChorusVoices)); Assert.Greater(most, BirdChoir.MaxVoices, "a May morning: the chorus");
                Assert.LessOrEqual(choir.Clips, BirdChoir.ChorusClips);
                foreach (var src in GameObject.Find("birdsong").GetComponentsInChildren<AudioSource>())
                    if (src.clip != null)
                    {
                        Assert.AreEqual(44100, src.clip.frequency, "a directional clip of another rate plays at half speed in the web player");
                        Assert.AreEqual(22050f, src.clip.frequency * src.pitch, 22050f * 0.021f, "at the sound's own speed");
                    }
                var singers = new List<BirdLayer.Singer>(); layer.Singers(ear, singers);
                foreach (var s in singers) Assert.Less(s.Distance, BirdSong.Voice(s.Species).Range);
                var there = new HashSet<string>();
                for (int k = 0; k < layer.Stats.Groups.Length; k++) if (layer.Stats.Groups[k] > 0) there.Add(BirdSong.SoundOf((BirdSpecies)k).ToString());
                if (BirdSong.Chorus(time) <= 0.3f) foreach (var name in asked) Assert.IsTrue(there.Contains(name.Split('_')[0]), name + ": only birds that are there");   // in the chorus the leaves are full
                var watch = System.Diagnostics.Stopwatch.StartNew();
                for (int i = 0; i < 2000; i++, t += 0.05) choir.Update(layer, 1f, ear, quaternion.identity, t, time, 0.2f, 2f, 0.05f);
                Debug.Log(FormattableString.Invariant($"birdsong: {watch.Elapsed.TotalMilliseconds / 2000:0.0000} ms a frame, {singers.Count} birds in hearing"));
                Run(0f, 4f);
                Assert.AreEqual(0, choir.Sounding, "driving off");
                Run(0f, 25f);
                Assert.AreEqual(0, choir.Clips, "nothing is held on the drive");
                choir.Near = true; most = 0;
                Run(1f, 60f);
                Assert.That(most, Is.InRange(1, BirdChoir.NearChorusVoices)); Assert.LessOrEqual(choir.Clips, BirdChoir.NearChorusClips);
            }
            finally { choir.Dispose(); layer.Dispose(); }
        }
    }
}
