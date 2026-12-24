using System;
using UnityEngine;

namespace Rally.Core
{
    /// <summary>What goes up: a single rocket (one burst high up) or a cake / battery ("kake": a row of small shots from the ground).</summary>
    public enum FireworkKind : byte { Rocket, Cake }

    /// <summary>A rocket's burst: peony (a ball of stars), chrysanthemum (stars with trails, gold turning to a colour), willow
    /// (gold, long hanging trails), crackle (a cloud of flickering white pops).</summary>
    public enum BurstKind : byte { Peony, Chrysanthemum, Willow, Crackle }

    /// <summary>A sound of the fireworks for the game's mix (CarAudio).</summary>
    public enum FireworkSound : byte { Bang, Crackle, Thump }

    /// <summary>One planned launch: when (seconds since the Unix epoch, UTC), what, where in its cell (0..1) and its seed.</summary>
    public struct FireworkLaunch
    {
        public double T;
        public FireworkKind Kind;
        public float U, V;
        public uint Seed;
        /// <summary>The cell (<see cref="Fireworks.Cell"/> m, EPSG:25833) of a private launch.</summary>
        public long Cx, Cy;
        /// <summary>A public show's shell (≥ 0), a private launch from a cell (−1) or a distant town's burst (−2 − town).</summary>
        public short Show;
    }

    /// <summary>What the fireworks read from the world (the tiles' houses and ground in the game, a made-up world in the tests).</summary>
    public interface IFireworkGround
    {
        /// <summary>Houses with their centre in the <see cref="Fireworks.Cell"/> m cell (cx, cy); false while the cell is not loaded.</summary>
        bool Houses(long cx, long cy, out int count);
        /// <summary>The drawn ground a.s.l. at a point; NaN unknown.</summary>
        float Ground(Utm33 p);
        /// <summary>No launch here: inside or against a house, or on the sea.</summary>
        bool Blocked(Utm33 p);
    }

    /// <summary>
    /// New Year fireworks (tasks/plan_20261221_fireworks.md; owner 2026-12-21: sparse random fireworks 1–2 days before and after New
    /// Year's Eve, a strong ramp from 20:00 to 01:00 on the 31st with a five-minute climax at midnight). Norwegian local time
    /// (<see cref="OsloTime"/>: the season is in winter time, UTC+1). Private launches come from the houses round the camera
    /// (<see cref="IFireworkGround"/>, 128 m cells), the public shows from a few city centres at midnight. Every launch is an integer
    /// hash of the 1 s slot of the scene clock and the cell or show, so a friends room sees the same sky. Real rule for the record:
    /// private fireworks are legal in Norway only on 31 Dec 18:00–02:00; the owner's design adds the sparse days around it.
    /// Pure (the view is Presentation/FireworksView).
    /// </summary>
    public static class Fireworks
    {
        /// <summary>Planning cell (m), the birds' house grid.</summary>
        public const float Cell = 128f;
        /// <summary>Launches per house per hour at <see cref="Shape"/> 1 (a dark evening of 31 Dec before 20:00).</summary>
        public const float BaseRate = 0.06f;
        /// <summary>Private launches are planned within this of the camera (NEAR detail range: <see cref="NearRadiusM"/>).</summary>
        public const float RadiusM = 2500f, NearRadiusM = 1200f;
        /// <summary>Public shows are drawn within this (m).</summary>
        public const float ShowRadiusM = 15000f;
        /// <summary>Particles in the ring (desktop, NEAR); each QUALITY step takes an equal cut, down to <see cref="MinShare"/> at the last step
        /// (<see cref="QualityLadder.Steps"/>), so every step of the ladder still saves something.</summary>
        public const int FullParticles = 16384, NearParticles = 2048;
        public const float MinShare = 0.4f;
        /// <summary>Star particle-seconds one launch holds in the ring on average (a rocket ~100 from its slot to the burst's end,
        /// ~7 s; a cake's ~30 shots of ~18 for ~3 s each; one in five launches is a cake). Smoke has its own small ring.</summary>
        public const float ParticleSecondsPerLaunch = 800f;
        /// <summary>Speed of sound (m/s) and the farthest bang heard (m).</summary>
        public const float SoundMs = 343f, HearM = 5000f;
        /// <summary>On a jump of the clock the launches of this many seconds before it are replayed (shells already in the air).</summary>
        public const int ReplayS = 6;

        // The New Year curve: minutes from 1 Jan 00:00 local → times the base rate.
        static readonly float[] NyMin = { -240f, -120f, -60f, -30f, -10f, -2f, 0f, 5f, 10f, 20f, 40f, 60f, 120f, 180f };
        static readonly float[] NyVal = { 1f, 5f, 15f, 25f, 40f, 60f, 150f, 150f, 50f, 30f, 12f, 4f, 0.8f, 0f };
        // The sparse days: hour of the day → share (wraps at 24); most after dark in the evening.
        static readonly float[] HourAt = { 0f, 2f, 5f, 9f, 12f, 15f, 17f, 22f, 24f };
        static readonly float[] HourVal = { 0.6f, 0.15f, 0.03f, 0.03f, 0.12f, 0.35f, 1f, 1f, 0.6f };

        /// <summary>The climax: 00:00–00:05 on 1 January.</summary>
        public const float ClimaxMin = 5f;

        /// <summary>How the date counts on the sparse days: 29 Dec 0.35, 30 Dec 0.6, 31 Dec 1, 1 Jan 0.6, 2 Jan 0.3, else 0.</summary>
        public static float DayFactor(DateTime local)
        {
            if (local.Month == 12) return local.Day == 29 ? 0.35f : local.Day == 30 ? 0.6f : local.Day == 31 ? 1f : 0f;
            if (local.Month == 1) return local.Day == 1 ? 0.6f : local.Day == 2 ? 0.3f : 0f;
            return 0f;
        }

        public static float HourFactor(float hour) => Interp(HourAt, HourVal, ((hour % 24f) + 24f) % 24f);

        /// <summary>Minutes from the nearest New Year midnight (negative before it); NaN outside 31 Dec / 1 Jan.</summary>
        public static float MinutesFromMidnight(DateTime local)
        {
            if (local.Month == 12 && local.Day == 31) return (float)(local.TimeOfDay.TotalMinutes - 1440.0);
            if (local.Month == 1 && local.Day == 1) return (float)local.TimeOfDay.TotalMinutes;
            return float.NaN;
        }

        /// <summary>Times <see cref="BaseRate"/> at a local (Norwegian) moment: the sparse days, or the New Year curve where it is higher.</summary>
        public static float Shape(DateTime local)
        {
            float sparse = DayFactor(local) * HourFactor((float)local.TimeOfDay.TotalHours);
            float m = MinutesFromMidnight(local);
            if (float.IsNaN(m) || m < NyMin[0] || m > NyMin[NyMin.Length - 1]) return sparse;
            return Mathf.Max(sparse, Interp(NyMin, NyVal, m));
        }

        public static bool IsClimax(DateTime local)
        {
            float m = MinutesFromMidnight(local);
            return m >= 0f && m < ClimaxMin;
        }

        /// <summary>Launches per house per hour at a UTC moment, times the link's density.</summary>
        public static float Rate(DateTime utc, float density = 1f) => BaseRate * Shape(OsloTime.ToLocal(utc)) * density;

        /// <summary>A public show round midnight: its place (approximate harbour / fortress sites), the ground there and its size.</summary>
        public readonly struct Show
        {
            public readonly string Name;
            public readonly double Lat, Lon;
            public readonly float GroundM, Size;
            public Show(string name, double lat, double lon, float groundM, float size) { Name = name; Lat = lat; Lon = lon; GroundM = groundM; Size = size; }
        }

        /// <summary>The city centres' midnight shows (fired from a harbour, a fortress or a lake in town; the places vary by year).</summary>
        public static readonly Show[] Shows =
        {
            new Show("Oslo, the harbour by Rådhusplassen", 59.9094, 10.7330, 2f, 1.3f),
            new Show("Bergen, Vågen", 60.3990, 5.3205, 2f, 1.2f),
            new Show("Trondheim, Kristiansten festning", 63.4270, 10.4100, 70f, 1.1f),
            new Show("Stavanger, Breiavatnet", 58.9678, 5.7335, 8f, 1f),
            new Show("Tromsø, the harbour", 69.6485, 18.9580, 2f, 1f),
            new Show("Kristiansand, Gjestehavna", 58.1435, 8.0010, 2f, 1f),
            new Show("Drammen, Drammenselva", 59.7425, 10.2050, 2f, 0.9f),
            new Show("Fredrikstad, Glomma", 59.2170, 10.9330, 2f, 0.9f),
            new Show("Bodø, the harbour", 67.2830, 14.3780, 2f, 0.9f),
            new Show("Ålesund, Brosundet", 62.4720, 6.1530, 2f, 0.9f),
        };

        /// <summary>Shells a second of a public show: 00:00–00:10 on 1 January (2 a second, the last minute a finale of 5), else 0.</summary>
        public static float ShowRate(DateTime local)
        {
            float m = MinutesFromMidnight(local);
            if (float.IsNaN(m) || m < 0f || m >= 10f) return 0f;
            return m >= 9f ? 5f : 2f;
        }

        /// <summary>
        /// The launches of a cell with <paramref name="houses"/> houses in the 1 s slot <paramref name="slot"/> (seconds since the
        /// epoch) at <paramref name="perHouseHour"/>: a Poisson count from the slot's hash (at most 6), each kept when its own draw is
        /// under <paramref name="thin"/> (the device budget). Appends to <paramref name="into"/> from <paramref name="n"/>; returns
        /// the new count.
        /// </summary>
        public static int PlanCell(long cx, long cy, long slot, int houses, float perHouseHour, float thin, FireworkLaunch[] into, int n)
        {
            if (houses <= 0 || perHouseHour <= 0f) return n;
            float lambda = perHouseHour * houses / 3600f;
            int k = Poisson(lambda, U(Hash(slot, cx, cy, 0)), 6);
            for (int i = 0; i < k && n < into.Length; i++)
            {
                uint seed = Hash(slot, cx, cy, 1 + i);
                if (U(seed, 9) >= thin) continue;
                into[n++] = new FireworkLaunch
                {
                    T = slot + (double)U(seed, 1), Kind = U(seed, 2) < 0.2f ? FireworkKind.Cake : FireworkKind.Rocket,
                    U = U(seed, 3), V = U(seed, 4), Seed = seed, Cx = cx, Cy = cy, Show = -1,
                };
            }
            return n;
        }

        /// <summary>A public show's shells in a slot (<see cref="ShowRate"/>, thinned like the cells but never under half).</summary>
        public static int PlanShow(int show, long slot, float perSecond, float thin, FireworkLaunch[] into, int n)
        {
            if (perSecond <= 0f) return n;
            int k = Poisson(perSecond, U(Hash(slot, show, -7, 0)), 12);
            for (int i = 0; i < k && n < into.Length; i++)
            {
                uint seed = Hash(slot, show, -7, 1 + i);
                if (U(seed, 9) >= Mathf.Max(thin, 0.5f)) continue;
                into[n++] = new FireworkLaunch { T = slot + (double)U(seed, 1), Kind = FireworkKind.Rocket, U = U(seed, 3), V = U(seed, 4), Seed = seed, Show = (short)show };
            }
            return n;
        }

        /// <summary>
        /// Where a private launch goes up: its hashed point in the cell, or a second one when that is blocked (a house, the sea, a
        /// lake); false when both are blocked or the ground is unknown. The site stands on the drawn ground (<paramref name="groundY"/>).
        /// </summary>
        public static bool Site(in FireworkLaunch l, IFireworkGround ground, out Utm33 site, out float groundY)
        {
            groundY = float.NaN;
            site = new Utm33((l.Cx + l.U) * Cell, (l.Cy + l.V) * Cell);
            if (ground == null) return false;
            if (ground.Blocked(site))
            {
                site = new Utm33((l.Cx + U(l.Seed, 20)) * Cell, (l.Cy + U(l.Seed, 21)) * Cell);
                if (ground.Blocked(site)) return false;
            }
            groundY = ground.Ground(site);
            return !float.IsNaN(groundY);
        }

        /// <summary>A rocket's burst kind from its seed: peony 35 %, chrysanthemum 25 %, willow 20 %, crackle 20 %.</summary>
        public static BurstKind Burst(uint seed)
        {
            float u = U(seed, 5);
            return u < 0.35f ? BurstKind.Peony : u < 0.6f ? BurstKind.Chrysanthemum : u < 0.8f ? BurstKind.Willow : BurstKind.Crackle;
        }

        /// <summary>
        /// Displacement after <paramref name="t"/> s of a particle thrown at <paramref name="v0"/> with linear drag
        /// <paramref name="k"/> (1/s) toward the air moving at <paramref name="wind"/> and gravity <paramref name="g"/> (m/s², down):
        /// the closed form the shader uses (Fireworks.shader), so the CPU knows where a rocket bursts.
        /// </summary>
        public static Vector3 Ballistic(Vector3 v0, float k, float g, Vector3 wind, float t)
        {
            k = Mathf.Max(k, 1e-3f);
            var term = wind + new Vector3(0f, -g / k, 0f);
            return term * t + (v0 - term) * ((1f - Mathf.Exp(-k * t)) / k);
        }

        /// <summary>The ring's size on a device: desktop <see cref="FullParticles"/>, NEAR / phone <see cref="NearParticles"/>, less per QUALITY step.</summary>
        public static int Particles(bool near, int qualityStep)
        {
            float share = 1f - (1f - MinShare) * Mathf.Clamp01(qualityStep / (float)QualityLadder.Steps);
            return Mathf.Max(64, (int)((near ? NearParticles : FullParticles) * share));
        }

        /// <summary>Stars per burst: NEAR 0.6, less per QUALITY step (never under half of that).</summary>
        public static float SparkScale(bool near, int qualityStep) => (near ? 0.6f : 1f) * Mathf.Max(0.5f, 1f - 0.05f * Mathf.Max(qualityStep, 0));

        /// <summary>Launches this close to the camera (m) are thinned last: they are the ones seen over the nearest roofs.</summary>
        public const float NearKeepM = 500f;
        /// <summary>Within this (m) launches are full rockets and cakes, boosted on New Year's night; beyond it (and over the towns of
        /// <see cref="Towns"/> out to <see cref="FarRadiusM"/>) each burst is one procedural sprite (owner via coordinator 2026-12-21:
        /// "several bursts in view at once", "distant fireworks over every town out to the horizon").</summary>
        public const float FullM = 1500f;
        /// <summary>Distant town bursts are drawn out to this (m; NEAR <see cref="NearFarRadiusM"/>).</summary>
        public const float FarRadiusM = 25000f, NearFarRadiusM = 12000f;

        /// <summary>
        /// A cell's rate factor: within <see cref="FullM"/> ×3 on New Year's night (<see cref="Shape"/> ≥ 2) so the sky round the
        /// camera is busy; in front of the camera (within 60° of the view) ×2, behind it ×0.6, overhead (under 150 m) ×1, so the
        /// launches go up where they can be seen. The cell's own hashes stay the same; only its rate changes with the view.
        /// </summary>
        public static float CellBoost(float distM, float cosToView, float shape)
        {
            float k = distM <= FullM && shape >= 2f ? 3f : 1f;
            if (distM < 150f) return k;
            return k * (cosToView >= 0.5f ? 2f : 0.6f);
        }

        /// <summary>Stars per burst by distance: all within 300 m, fewer farther (a 1 km burst is a few px wide), never under 35 %.</summary>
        public static float StarScale(float distM) => Mathf.Clamp(300f / Mathf.Max(distM, 1f), 0.35f, 1f);

        /// <summary>Particle-seconds a launch at a distance holds in the ring (<see cref="ParticleSecondsPerLaunch"/> × <see cref="StarScale"/>).</summary>
        public static float LaunchCost(float distM, float sparkScale) => ParticleSecondsPerLaunch * StarScale(distM) * sparkScale;

        /// <summary>A town for the distant fireworks: centre, people (tettsted, rounded) and the radius (m) its bursts spread over.</summary>
        public readonly struct Town
        {
            public readonly string Name;
            public readonly double Lat, Lon;
            public readonly int People;
            public Town(string name, double lat, double lon, int people) { Name = name; Lat = lat; Lon = lon; People = people; }
            /// <summary>~600 m for 10 000 people, ~6 km for a million.</summary>
            public float RadiusM => 600f * Mathf.Sqrt(People / 10000f);
            /// <summary>Homes that may fire: about one per 2.2 people.</summary>
            public float Homes => People / 2.2f;
        }

        /// <summary>Norway's towns (SSB tettsteder, people rounded; centres approximate) for the distant bursts.</summary>
        public static readonly Town[] Towns =
        {
            new Town("Oslo", 59.913, 10.752, 1000000), new Town("Bergen", 60.392, 5.324, 265000), new Town("Stavanger/Sandnes", 58.940, 5.730, 230000),
            new Town("Trondheim", 63.430, 10.395, 190000), new Town("Drammen", 59.744, 10.204, 120000), new Town("Fredrikstad/Sarpsborg", 59.230, 11.020, 115000),
            new Town("Porsgrunn/Skien", 59.160, 9.640, 95000), new Town("Kristiansand", 58.146, 7.996, 65000), new Town("Tromsø", 69.649, 18.955, 65000),
            new Town("Tønsberg", 59.267, 10.408, 55000), new Town("Ålesund", 62.472, 6.150, 55000), new Town("Moss", 59.434, 10.658, 50000),
            new Town("Haugesund", 59.413, 5.268, 45000), new Town("Sandefjord", 59.131, 10.216, 45000), new Town("Bodø", 67.280, 14.405, 42000),
            new Town("Arendal", 58.461, 8.772, 35000), new Town("Hamar", 60.794, 11.068, 30000), new Town("Larvik", 59.053, 10.027, 25000),
            new Town("Halden", 59.122, 11.387, 25000), new Town("Lillehammer", 61.115, 10.466, 22000), new Town("Kongsberg", 59.668, 9.650, 22000),
            new Town("Molde", 62.737, 7.160, 22000), new Town("Gjøvik", 60.795, 10.692, 22000), new Town("Horten", 59.417, 10.483, 21000),
            new Town("Harstad", 68.799, 16.541, 20000), new Town("Jessheim", 60.142, 11.175, 20000), new Town("Mo i Rana", 66.313, 14.142, 18000),
            new Town("Kristiansund", 63.110, 7.728, 18000), new Town("Hønefoss", 60.168, 10.257, 16000), new Town("Askim", 59.583, 11.163, 15000),
            new Town("Alta", 69.968, 23.272, 15000), new Town("Elverum", 60.881, 11.564, 15000), new Town("Drøbak", 59.663, 10.630, 14000),
            new Town("Narvik", 68.438, 17.427, 14000), new Town("Stjørdal", 63.470, 10.926, 13000), new Town("Grimstad", 58.340, 8.593, 13000),
            new Town("Leirvik", 59.779, 5.500, 13000), new Town("Steinkjer", 64.014, 11.495, 12000), new Town("Kongsvinger", 60.190, 11.997, 12000),
            new Town("Bryne", 58.736, 5.648, 12000), new Town("Egersund", 58.452, 6.000, 11000), new Town("Mandal", 58.029, 7.461, 11000),
            new Town("Førde", 61.452, 5.857, 10000), new Town("Levanger", 63.746, 11.300, 10000), new Town("Namsos", 64.466, 11.495, 10000),
            new Town("Brumunddal", 60.880, 10.940, 10000), new Town("Mosjøen", 65.837, 13.190, 10000), new Town("Florø", 61.600, 5.035, 9000),
            new Town("Notodden", 59.560, 9.260, 9000), new Town("Hammerfest", 70.663, 23.682, 8000), new Town("Orkanger", 63.300, 9.850, 8000),
            new Town("Voss", 60.628, 6.418, 7000), new Town("Raufoss", 60.726, 10.611, 7000), new Town("Ørsta", 62.200, 6.130, 7000),
            new Town("Mysen", 59.567, 11.326, 7000), new Town("Sogndal", 61.230, 7.100, 6000), new Town("Fauske", 67.259, 15.394, 6000),
            new Town("Flekkefjord", 58.297, 6.660, 6000), new Town("Ulsteinvik", 62.343, 5.848, 6000), new Town("Vadsø", 70.074, 29.750, 5000),
            new Town("Sortland", 68.695, 15.413, 5000), new Town("Svolvær", 68.234, 14.568, 5000), new Town("Kragerø", 58.869, 9.410, 5000),
            new Town("Brønnøysund", 65.474, 12.212, 5000), new Town("Kirkenes", 69.727, 30.045, 4000), new Town("Røros", 62.574, 11.385, 4000),
            new Town("Oppdal", 62.594, 9.690, 4000),
        };

        /// <summary>
        /// A town's distant bursts in a slot: Poisson at <paramref name="perHomeHour"/> × homes × <paramref name="share"/> (the
        /// device's share), each at a hashed point within the town's radius (U, V: polar, 0..1). Appended like <see cref="PlanCell"/>.
        /// </summary>
        public static int PlanTown(int town, long slot, float perHomeHour, float share, FireworkLaunch[] into, int n)
        {
            if (perHomeHour <= 0f || share <= 0f) return n;
            float lambda = perHomeHour * Towns[town].Homes * share / 3600f;
            int k = Poisson(lambda, U(Hash(slot, town, -11, 0)), 40);
            for (int i = 0; i < k && n < into.Length; i++)
            {
                uint seed = Hash(slot, town, -11, 1 + i);
                into[n++] = new FireworkLaunch { T = slot + (double)U(seed, 1), Kind = FireworkKind.Rocket, U = U(seed, 3), V = U(seed, 4), Seed = seed, Show = (short)(-2 - town) };
            }
            return n;
        }

        /// <summary>
        /// The budget spent near first: the shares of launches kept within <see cref="NearKeepM"/> and beyond it, so the expected
        /// live particles fit 80 % of the ring — the far ones go first, the near ones only when they alone do not fit.
        /// </summary>
        public static void ThinSplit(float nearPerS, float farPerS, float sparkScale, int particles, out float thinNear, out float thinFar)
            => ThinSplitCost(nearPerS * ParticleSecondsPerLaunch * sparkScale, farPerS * ParticleSecondsPerLaunch * sparkScale, particles, out thinNear, out thinFar);

        /// <summary>As <see cref="ThinSplit"/> from the demands themselves (particle-seconds per second, e.g. summed <see cref="LaunchCost"/>).</summary>
        public static void ThinSplitCost(float near, float far, int particles, out float thinNear, out float thinFar)
        {
            float room = 0.8f * particles;
            if (near + far <= room) { thinNear = 1f; thinFar = 1f; return; }
            if (near >= room) { thinNear = Mathf.Clamp01(room / Mathf.Max(near, 1e-6f)); thinFar = 0f; return; }
            thinNear = 1f;
            thinFar = Mathf.Clamp01((room - near) / Mathf.Max(far, 1e-6f));
        }

        /// <summary>How far a burst is seen (m): ~30 km in clear air, a few hundred metres in thick fog, less in rain or snow.</summary>
        public static float VisibilityM(in WeatherState w)
        {
            float fog = Mathf.Clamp01(w.Fog);
            float v = Mathf.Lerp(30000f, 250f, Mathf.Sqrt(fog));
            return v / (1f + 0.6f * Mathf.Max(w.PrecipMmH, 0f));
        }

        /// <summary>Height over the ground (m) above which bursts are inside the cloud: fog 300 → 40 m, a closed low deck 900 → 250 m, else none.</summary>
        public static float CloudBaseM(in WeatherState w)
        {
            if (w.Fog > 0.4f) return Mathf.Lerp(300f, 40f, (w.Fog - 0.4f) / 0.6f);
            if (w.Low > 0.75f) return Mathf.Lerp(900f, 250f, (w.Low - 0.75f) / 0.25f);
            return 1e5f;
        }

        /// <summary>Seconds a bang takes to the ear.</summary>
        public static float SoundDelayS(float distM) => distM / SoundMs;

        /// <summary>A bang's level at a distance (1 at ~50 m for size 1), 0 beyond <see cref="HearM"/>.</summary>
        public static float SoundGain(float distM, float size)
            => distM > HearM ? 0f : Mathf.Clamp01(size * 120f / (70f + distM));

        /// <summary>The link's <c>&amp;fireworks=</c>: 0 (or off) none, N (0.1–50) times the rates; 1 without it.</summary>
        public static float DensityByQuery(string query)
        {
            if (!string.IsNullOrEmpty(query))
                foreach (var part in query.TrimStart('?').Split('&'))
                {
                    if (!part.StartsWith("fireworks=", StringComparison.Ordinal)) continue;
                    string v = Uri.UnescapeDataString(part.Substring(10)).Trim().ToLowerInvariant();
                    if (v == "off" || v == "no") return 0f;
                    if (float.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float n))
                        return !(n > 0f) ? 0f : Mathf.Clamp(n, 0.1f, 50f);   // NaN: none
                }
            return 1f;
        }

        /// <summary>An integer hash of the slot, the cell (or show) and a stream (the same on every platform).</summary>
        public static uint Hash(long slot, long cx, long cy, int stream)
        {
            uint x = (uint)slot * 0x9E3779B1u ^ (uint)(slot >> 32) * 0x27D4EB2Fu ^ (uint)cx * 0x85EBCA77u ^ (uint)(cx >> 32) * 0x2545F491u
                     ^ (uint)cy * 0x165667B1u ^ (uint)(cy >> 32) * 0x61C88647u ^ (uint)stream * 0xC2B2AE3Du;
            x ^= x >> 16; x *= 0x7FEB352Du; x ^= x >> 15; x *= 0x846CA68Bu; x ^= x >> 16;
            return x;
        }

        public static float U(uint h) => (h >> 8) / 16777216f;

        /// <summary>A uniform 0..1 from a seed and a stream.</summary>
        public static float U(uint seed, int stream) => AirTraffic.U(seed, stream);

        /// <summary>The Poisson count of mean <paramref name="lambda"/> at the uniform draw <paramref name="u"/> (inverse CDF), at most <paramref name="max"/>.</summary>
        public static int Poisson(float lambda, float u, int max)
        {
            if (lambda <= 0f) return 0;
            double p = Math.Exp(-lambda), cdf = p;
            int k = 0;
            while (u > cdf && k < max) { k++; p *= lambda / k; cdf += p; }
            return k;
        }

        static float Interp(float[] xs, float[] ys, float x)
        {
            if (x <= xs[0]) return ys[0];
            for (int i = 1; i < xs.Length; i++)
                if (x <= xs[i]) return ys[i - 1] + (ys[i] - ys[i - 1]) * (x - xs[i - 1]) / (xs[i] - xs[i - 1]);
            return ys[ys.Length - 1];
        }
    }
}
