using System;
using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Tests.World
{
    /// <summary>The hidden night singers (NightSong, owner 2026-12-26): corncrake, spotted crake, water rail, grasshopper warbler, thrush nightingale, sedge warbler and nightjar: where, when and how they sing, and the player with tones.</summary>
    public class NightSongTests
    {
        static readonly NightVoice[] All = (NightVoice[])Enum.GetValues(typeof(NightVoice));

        static NightSite Place(double lat, double lon, int cls, float ground = 30, float water = 0, float bog = 0, float shrub = 0, float grass = 0, int stand = 0, float crown = 0, int houses = 0, float sea = 3000)
            => new NightSite { Lat = lat, Lon = lon, GroundM = ground, TreeLineM = LandcoverSplat.TreeLine(lat), SeaM = sea, Cls = cls, Stand = stand, Crown = crown, Houses = houses, Water = water, Bog = bog, Shrub = shrub, Grass = grass };
        static float Chance(NightVoice v, NightSite s) => NightSong.Region(v, s.Lat, s.Lon) * NightSong.Habitat(v, s);

        static NightSite Meadow(double lat, double lon, float ground = 30) => Place(lat, lon, LandcoverSplat.Pasture, ground, grass: 1f, houses: 2);
        static NightSite Reeds(double lat, double lon, float ground = 30, float sea = 3000) => Place(lat, lon, LandcoverSplat.Wetland, ground, 0.3f, 0.5f, 0f, 0.2f, sea: sea);
        static NightSite Pines(double lat, double lon, float crown = 0.3f) => Place(lat, lon, LandcoverSplat.Forest, 120, stand: LandcoverSplat.SpeciesPine, crown: crown);
        static NightSite Grove(double lat, double lon) => Place(lat, lon, LandcoverSplat.Forest, 20, 0.1f, 0f, 0f, 0.3f, LandcoverSplat.SpeciesDeciduous, 0.5f);

        [Test]
        public void EachInItsPartOfTheCountryAndOnItsGround()
        {
            Assert.Greater(Chance(NightVoice.Corncrake, Meadow(58.7, 5.7)), 0.9f, "Jæren's hay meadows"); Assert.Greater(Chance(NightVoice.Corncrake, Meadow(60.0, 11.3)), 0.4f, "Akershus");
            Assert.Less(Chance(NightVoice.Corncrake, Meadow(63.6, 10.8)), 0.3f); Assert.AreEqual(0f, Chance(NightVoice.Corncrake, Meadow(69.5, 19))); Assert.AreEqual(0f, Chance(NightVoice.Corncrake, Meadow(61.5, 9, 700)), "a mountain farm");
            Assert.AreEqual(0f, Chance(NightVoice.Corncrake, Place(58.7, 5.7, LandcoverSplat.Pasture, grass: 1f, houses: 40)), "a town park");
            Assert.AreEqual(1f, Chance(NightVoice.SpottedCrake, Reeds(59.6, 11))); Assert.AreEqual(0f, Chance(NightVoice.SpottedCrake, Meadow(59.6, 11))); Assert.AreEqual(0f, Chance(NightVoice.SpottedCrake, Reeds(61.5, 9, 900)), "a mountain bog");
            Assert.AreEqual(1f, Chance(NightVoice.WaterRail, Reeds(58.2, 7.5))); Assert.Less(Chance(NightVoice.WaterRail, Reeds(63.6, 10.8)), 0.2f); Assert.AreEqual(0f, Chance(NightVoice.WaterRail, Place(58.2, 7.5, LandcoverSplat.Wetland, bog: 1f)), "a bog without water");
            var rough = Place(58.7, 5.7, LandcoverSplat.Pasture, 20, 0.1f, 0.2f, 0.1f, 0.6f); var east = rough; east.Lat = 59.9; east.Lon = 11.2;
            Assert.Greater(Chance(NightVoice.GrasshopperWarbler, rough), 5f * Chance(NightVoice.GrasshopperWarbler, east), "most on Jæren"); Assert.Greater(Chance(NightVoice.GrasshopperWarbler, east), 0f);
            Assert.AreEqual(1f, Chance(NightVoice.ThrushNightingale, Grove(59.3, 10.4))); Assert.AreEqual(0f, Chance(NightVoice.ThrushNightingale, Pines(59.3, 10.4))); Assert.AreEqual(0f, Chance(NightVoice.ThrushNightingale, Grove(63.4, 10.4)));
            Assert.Greater(Chance(NightVoice.SedgeWarbler, Reeds(59.6, 11)), 0.8f); Assert.Greater(Chance(NightVoice.SedgeWarbler, Reeds(70.1, 25)), 0.2f, "Finnmark has them too"); Assert.AreEqual(0f, Chance(NightVoice.SedgeWarbler, Pines(59.6, 11)));
            Assert.AreEqual(1f, Chance(NightVoice.Nightjar, Pines(59.2, 11.4)), "Østfold's open pine woods"); Assert.AreEqual(0f, Chance(NightVoice.Nightjar, Pines(59.2, 11.4, 0.9f)), "too dense"); Assert.AreEqual(0f, Chance(NightVoice.Nightjar, Pines(63.4, 10.4))); Assert.AreEqual(0f, Chance(NightVoice.Nightjar, Grove(59.2, 11.4)));
            foreach (var v in All)
            {
                Assert.AreEqual(0f, NightSong.Habitat(v, Place(59.6, 11, LandcoverSplat.Water, water: 1f)), $"{v} on open water"); Assert.AreEqual(0f, NightSong.Habitat(v, Place(59.6, 11, LandcoverSplat.Built, houses: 30)), $"{v} in a town");
                Assert.LessOrEqual(NightSong.Range(v), NightSong.Farthest);
            }
        }

        [Test]
        public void InTheirMonthsAndHours()
        {
            float When(NightVoice v, int month, int day, float sea = 1000f, double lat = 59.5) => NightSong.Season(v, lat, sea, new DateTime(2026, month, day));
            foreach (var v in All)
            {
                Assert.Greater(When(v, 6, 5), 0.8f, $"{v} in early June");
                if (v != NightVoice.WaterRail) foreach (int m in new[] { 1, 2, 3, 9, 10, 11, 12 }) Assert.AreEqual(0f, When(v, m, 10), $"{v} in month {m}: in Africa");
                Assert.Greater(NightSong.Hours(v, -6f, 6), 0.45f, $"{v} on a June night"); Assert.Greater(NightSong.Hours(v, -6f, 6) + 0.2f, NightSong.Hours(v, 40f, 6), $"{v} not more at noon");
            }
            Assert.AreEqual(0f, When(NightVoice.Corncrake, 5, 5)); Assert.AreEqual(0f, When(NightVoice.Nightjar, 5, 10)); Assert.Greater(When(NightVoice.Nightjar, 7, 10), 0.9f); Assert.AreEqual(0f, When(NightVoice.ThrushNightingale, 7, 5));
            Assert.Greater(When(NightVoice.WaterRail, 1, 10), 0f, "winters on the mild coast"); Assert.AreEqual(0f, When(NightVoice.WaterRail, 1, 10, 80000f)); Assert.AreEqual(0f, When(NightVoice.WaterRail, 1, 10, 1000f, 69));
            Assert.AreEqual(0f, NightSong.Hours(NightVoice.Nightjar, 10f, 6)); Assert.AreEqual(0f, NightSong.Hours(NightVoice.SpottedCrake, 10f, 6)); Assert.Greater(NightSong.Hours(NightVoice.Nightjar, -7f, 6), NightSong.Hours(NightVoice.Nightjar, -18f, 6), "most at dusk and dawn");
        }

        [Test]
        public void TheyGoOnForMinutesAndPause()
        {
            foreach (var v in All)
            {
                var (bout, pause) = NightSong.Bout(v); int on = 0, begun = 0; float longest = 0f; bool was = false;
                for (int i = 0; i < 40000; i++)
                {
                    bool sings = NightSong.Singing(v, 4711, i * 2.0, 1f, out float left);
                    if (sings) { on++; longest = math.max(longest, left); Assert.Greater(left, 0f); if (!was) begun++; }
                    was = sings;
                }
                Assert.That(on / 40000f, Is.InRange(0.3f, 0.75f), $"{v}: bouts and pauses"); Assert.That(longest, Is.InRange(bout * 0.9f, bout * 1.51f), $"{v}"); Assert.Greater(begun, 20);
                Assert.IsFalse(NightSong.Singing(v, 4711, 100, 0f, out _));
            }
            Assert.Greater(NightSong.Bout(NightVoice.GrasshopperWarbler).bout, 60f, "reels for minutes"); Assert.Greater(NightSong.Bout(NightVoice.Corncrake).bout, 5f * NightSong.Bout(NightVoice.Corncrake).pause, "rasps for hours, hardly stops");
        }

        /// <summary>Jæren in small: a hay meadow by a farm west of E −200, a reedy lake side to E 400, a lake east of it; every kind of ground is there for the asking.</summary>
        sealed class Marsh : IBirdWorld
        {
            public static readonly Utm33 O = Proj.ToUtm(new LatLon(58.7, 5.7));
            public int Asked;
            public bool Near;
            public bool Ready(Utm33 p) => !Near || math.distance(new double2(p.E, p.N), new double2(O.E, O.N)) < 650;
            public float Top(Utm33 p) => 20f;
            public float Natural(Utm33 p) { Asked++; return 20f; }
            public int Sea(Utm33 p) => 0;
            public int Alpine(Utm33 p) => 0;
            public bool Wet(Utm33 p) => p.E - O.E > 400;
            public bool OpenWater(Utm33 p, out float surface, out bool sea) { surface = 20f; sea = false; return Wet(p); }
            public float TreeLine(Utm33 p) => 1000f;
            public float Forest(Utm33 p, out bool field) { field = p.E - O.E < -200; return 0f; }
            public int Stand(Utm33 p) => LandcoverSplat.SpeciesNone;
            public int Cls(Utm33 p) => p.E - O.E < -200 ? LandcoverSplat.Pasture : p.E - O.E < 400 ? LandcoverSplat.Wetland : LandcoverSplat.Water;
            public bool HouseCell(long cx, long cy, out int count, out float area) { count = 0; area = 0f; return true; }
            public bool InHouse(Utm33 p, float margin) => false;
            public float RoofsOnRing(Utm33 centre, float radius, float half) => float.MinValue;
            public bool OnRoad(Utm33 p) => false;
            public bool OnCarriageway(Utm33 p, out double2 toVerge, out float metres) { toVerge = default; metres = 0f; return false; }
            public bool Tree(Utm33 p, float radius, out double2 trunk, out float groundY, out float height, out float crown, bool broadleaf = false) { trunk = default; groundY = height = crown = 0f; return false; }
        }

        [Test]
        public void ThePlaceIsReadFromTheMap()
        {
            var w = new Marsh();
            Assert.IsTrue(BirdLayer.NightSiteAt(w, Marsh.O + new double2(330, 0), 5000f, out var edge));
            Assert.AreEqual(LandcoverSplat.Wetland, edge.Cls); Assert.That(edge.Water, Is.InRange(0.1f, 0.4f)); Assert.Greater(edge.Bog, 0.5f); Assert.AreEqual(1f, NightSong.Habitat(NightVoice.WaterRail, edge));
            Assert.IsTrue(BirdLayer.NightSiteAt(w, Marsh.O + new double2(-600, 0), 5000f, out var hay)); Assert.AreEqual(1f, hay.Grass); Assert.AreEqual(1f, NightSong.Habitat(NightVoice.Corncrake, hay));
            Assert.IsTrue(BirdLayer.NightSiteAt(w, Marsh.O + new double2(900, 0), 5000f, out var lake)); foreach (var v in All) Assert.AreEqual(0f, NightSong.Habitat(v, lake), $"{v} on the lake");
            w.Near = true; Assert.IsFalse(BirdLayer.NightSiteAt(w, Marsh.O + new double2(600, 0), 5000f, out _), "its surroundings are not in yet");
        }

        [Test]
        public void TheSameForAllAndAnotherPlaceTheNextNight()
        {
            FloatingOrigin.Set(Marsh.O);
            var a = new BirdLayer(new Marsh()) { Density = 20f }; var b = new BirdLayer(new Marsh()) { Density = 20f };
            try
            {
                var la = new List<BirdLayer.NightSinger>(); var lb = new List<BirdLayer.NightSinger>(); var before = new HashSet<ulong>(); int all = 0;
                for (int d = 0; d < 10; d++)
                {
                    var evening = new DateTime(2026, 6, 1, 22, 0, 0).AddDays(d);
                    a.NightSingers(Marsh.O, evening, la, 9999); b.NightSingers(Marsh.O, evening.AddHours(4), lb, 9999);
                    Assert.AreEqual(la.Count, lb.Count, "after midnight, at another player's");
                    foreach (var s in la)
                    {
                        Assert.IsTrue(lb.Exists(x => x.Seed == s.Seed && x.At.Equals(s.At))); Assert.IsTrue(before.Add(s.Seed), "another place than any night before");
                        Assert.Less(s.At.E - Marsh.O.E, 400, "not on the lake"); if (s.Kind == NightVoice.Corncrake) Assert.Less(s.At.E - Marsh.O.E, -200, "in the meadow");
                    }
                    all += la.Count;
                }
                Assert.Greater(all, 20);
                a.NightSingers(Marsh.O, new DateTime(2026, 11, 20, 22, 0, 0), la, 9999); foreach (var s in la) Assert.AreEqual(NightVoice.WaterRail, s.Kind, "the others are in Africa");
            }
            finally { a.Dispose(); b.Dispose(); }
        }

        [Test]
        public void TheLoopsRunThroughABoutAndStopWithTheEngine()
        {
            FloatingOrigin.Set(Marsh.O);
            var layer = new BirdLayer(new Marsh()) { Density = 50f }; var choir = new BirdChoir(); var asked = new HashSet<string>();
            choir.Load = name => { asked.Add(name); return BirdSongTests.Placeholder; };
            try
            {
                var ear = new float3(0f, 21f, 0f); var time = new BirdTime(new DateTime(2026, 6, 10, 0, 30, 0), -7f); double t = 1000; int loops = 0;
                layer.SetDate(time.Local);
                void Run(float level, float seconds)
                {
                    for (float s = 0; s < seconds; s += 0.1f, t += 0.1)
                    {
                        choir.Update(layer, level, ear, quaternion.identity, t, time, 0.2f, 1f, 0.1f);
                        int now = 0; foreach (var src in GameObject.Find("birdsong").GetComponentsInChildren<AudioSource>()) if (src.loop && src.clip != null) { now++; Assert.AreEqual(44100, src.clip.frequency); }
                        loops = math.max(loops, now);
                    }
                }
                Run(1f, 120f);
                Assert.That(loops, Is.InRange(1, BirdChoir.MaxLoops)); Assert.IsTrue(asked.Contains("Corncrake_song") || asked.Contains("SpottedCrake_song") || asked.Contains("GrasshopperWarbler_song"));
                foreach (var name in asked) Assert.IsTrue(Enum.TryParse(name.Split('_')[0], out NightVoice _), name);
                Run(0f, 5f); Assert.AreEqual(0, choir.Sounding, "driving off");
                choir.Near = true; loops = 0; Run(1f, 60f); Assert.LessOrEqual(loops, BirdChoir.NearMaxLoops);
            }
            finally { choir.Dispose(); layer.Dispose(); }
        }
    }
}
