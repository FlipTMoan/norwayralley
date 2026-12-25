using System;
using System.Collections.Generic;
using Rally.Core;
using Unity.Mathematics;

namespace Rally.Actors
{
    public enum PersonKind : byte { Walker, Cyclist }

    /// <summary>One candidate along a piece of road: whether he is there is decided when the car comes near (<see cref="PeopleRules.Rate"/> against <see cref="Keep"/>).</summary>
    public struct PersonPlan
    {
        public PersonKind Kind;
        public float S;            // m along the piece's link
        public bool Forward;       // the way he goes: along the link, or back
        public float Keep;         // 0..1: he is out when Rate / MaxPerKm is above this
        public float SpeedFactor;  // 0.85..1.15
        public uint Look;          // build and clothes (PersonLook)
        public bool Pair;          // two walkers, one behind the other
    }

    /// <summary>The hour, the light, the season and the weather the people go out in.</summary>
    public struct PeopleWhen
    {
        public float Hour, SunDeg, PrecipMmH, Fog, WindMs;
        public int Month;
        public bool WinterRoad, Snowing;
        public bool Dark => SunDeg < -4f;
        public bool WinterClothes => WinterRoad || Month >= 11 || Month <= 3;
    }

    /// <summary>
    /// The odd cyclist and pedestrian along the smaller roads (owner 2026-12-25: "We need to add the odd bicyclist and pedestrians along smaller
    /// roads. If any are hit add significant time penalty."). Which roads, how many, when: pure. The candidates of a piece of road come from its own
    /// seed and the date of the game's clock, so everyone in a room meets the same people at the same places that day; the hour, the weather and
    /// the houses about then thin them out. They live ALONG the road (<see cref="RoadPerson"/>), unlike the animals that cross it (<see cref="SpawnRules"/>).
    /// </summary>
    public static class PeopleRules
    {
        /// <summary>Candidates per km and kind; no <see cref="Rate"/> is higher.</summary>
        public const float MaxPerKm = 0.9f;
        /// <summary>Share of the walkers who are two.</summary>
        public const float PairShare = 0.25f;

        /// <summary>
        /// People of a kind per km of road at noon on a fine summer day: <paramref name="built"/> 0 open country .. 1 a town or village.
        /// 0 on every road they are not on: motorways, trunk and primary roads, a secondary road over 50 km/h, anything over 80, tracks.
        /// </summary>
        public static float Rate(PersonKind kind, string highway, int kmh, float built)
        {
            if (kmh > 80) return 0f;
            bool cyc = kind == PersonKind.Cyclist;
            float town, country;
            switch (highway)
            {
                case "residential": case "living_street": town = cyc ? 0.35f : 0.9f; country = cyc ? 0.08f : 0.12f; break;
                case "unclassified": case "tertiary": town = 0.5f; country = cyc ? 0.09f : 0.06f; break;
                case "secondary": if (kmh > 50) return 0f; town = cyc ? 0.4f : 0.3f; country = cyc ? 0.08f : 0.04f; break;
                case "service": town = cyc ? 0.1f : 0.4f; country = 0f; break;
                default: return 0f;
            }
            return math.lerp(country, town, math.saturate(built));
        }

        /// <summary>A way people may be on at all, by its tags: a small public road that does not forbid them (<paramref name="tag"/>: the way's value of a key, or null).</summary>
        public static bool Allowed(PersonKind kind, string highway, Func<string, string> tag)
        {
            if (Rate(kind, highway, 50, 1f) <= 0f || tag("motorroad") == "yes") return false;
            string v = tag(kind == PersonKind.Cyclist ? "bicycle" : "foot");
            return v != "no" && v != "private" && v != "use_sidepath";
        }

        /// <summary>0..1 by the hour and the light, the weather and (cyclists above all) the season.</summary>
        public static float When(PersonKind kind, in PeopleWhen w)
        {
            float h = ((w.Hour % 24f) + 24f) % 24f;
            float hour = h < 5f ? 0.02f : h < 8f ? math.lerp(0.02f, 1f, (h - 5f) / 3f) : h < 20f ? 1f : math.lerp(1f, 0.02f, math.saturate((h - 20f) / 3.5f));
            float light = math.lerp(0.35f, 1f, math.saturate((w.SunDeg + 6f) / 6f));
            float wet = math.lerp(1f, 0.05f, math.saturate(w.PrecipMmH * (w.Snowing ? 2f : 1f) / 3f));   // 1 mm of water is 1 cm of snow
            float k = hour * light * wet * math.lerp(1f, 0.3f, math.saturate(w.Fog));
            if (kind == PersonKind.Walker) return k * (w.WinterRoad ? 0.6f : 1f);
            float season = w.WinterRoad || w.Month == 12 || w.Month <= 2 ? 0.08f : w.Month == 11 || w.Month == 3 ? 0.35f : w.Month == 4 || w.Month == 10 ? 0.7f : 1f;
            return k * season * math.lerp(1f, 0.2f, math.saturate((w.WindMs - 8f) / 8f));
        }

        /// <summary>The seed of a piece of road on a day: the same for everyone, other people tomorrow.</summary>
        public static ulong DaySeed(ulong roadSeed, int index, DateTime day) => new RallyRandom(roadSeed ^ (ulong)(day.Year * 372 + day.Month * 31 + day.Day) * 0x9E3779B97F4A7C15UL).Fork((ulong)index + 0x70656F706CUL).NextU64();

        /// <summary>The candidates over s0..s1 of a link; <paramref name="density"/> scales their number (TRAFFIC LOW, &amp;people=N).</summary>
        public static void Plan(ulong seed, float s0, float s1, float density, List<PersonPlan> into)
        {
            if (density <= 0f) return;
            float mean = 1000f / (MaxPerKm * density);
            for (int k = 0; k < 2; k++)
            {
                var rng = new RallyRandom(seed).Fork((ulong)k + 1);
                for (float s = s0 - mean * math.log(1f - rng.NextFloat()); s < s1; s -= mean * math.log(1f - rng.NextFloat()))
                    into.Add(new PersonPlan
                    {
                        Kind = (PersonKind)k, S = s, Forward = rng.NextFloat() < 0.5f, Keep = rng.NextFloat(), SpeedFactor = rng.Range(0.85f, 1.15f),
                        Look = (uint)rng.NextU64(), Pair = rng.NextFloat() < PairShare && k == 0,
                    });
            }
        }

        /// <summary>Metres a driver at the limit needs to stop: 1.5 s to react, then 5 m/s².</summary>
        public static float StopM(int kmh) { float v = kmh / 3.6f; return 1.5f * v + v * v / 10f; }

        /// <summary>
        /// Whether the drivers of a road see somebody at point <paramref name="i"/> of its centre line from <paramref name="metres"/> before him, from both
        /// ways: the straight line there stays within <paramref name="side"/> m of the road between (no bend hides him) and over its surface (no crest).
        /// </summary>
        public static bool InSight(IReadOnlyList<double3> line, int i, float metres, float side)
        {
            for (int dir = -1; dir <= 1; dir += 2)
            {
                int j = i; double run = 0;
                while (j + dir >= 0 && j + dir < line.Count && run < metres) { run += math.distance(line[j].xz, line[j + dir].xz); j += dir; }
                double3 a = line[i] + new double3(0, 1, 0), b = line[j] + new double3(0, 1.1, 0);   // his middle, the driver's eye
                double2 ab = b.xz - a.xz; double len = math.length(ab);
                if (len < 1) continue;
                ab /= len;
                for (int k = i + dir; k != j; k += dir)
                {
                    double2 d = line[k].xz - a.xz;
                    double t = math.dot(d, ab) / len;
                    if (math.abs(d.x * ab.y - d.y * ab.x) > side || line[k].y > math.lerp(a.y, b.y, t)) return false;
                }
            }
            return true;
        }

        /// <summary>At most this many alive on a full machine and on the phone budget; <paramref name="share"/>: the QUALITY step's (QualityLadder.AnimalShare).</summary>
        public static int LiveCap(bool phone, float share) => (int)math.ceil((phone ? 3 : 6) * share);
        /// <summary>Drawn within this many metres; they come out beyond it, so nobody appears in view (<see cref="ComesOut"/>).</summary>
        public static float DrawM(bool phone, float share) => phone ? 160f : share < 1f ? 200f : 260f;
        /// <summary>Whether somebody comes out <paramref name="d"/> m from the car: past what is drawn, before the start line anywhere but right beside it.</summary>
        public static bool ComesOut(float d, float drawM, bool waiting) => d < drawM + 60f && d > (waiting ? 40f : drawM + 5f);
    }
}
