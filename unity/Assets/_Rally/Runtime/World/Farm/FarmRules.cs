using System;
using Rally.Core;
using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>What grows on a field: grain, or grass for hay and silage.</summary>
    public enum Crop : byte { Grain, Grass }

    /// <summary>The work a machine does on a field, in the order of the year.</summary>
    public enum FarmJob : byte { None, Plough, Harrow, Combine, Mow, Bale }

    /// <summary>What a field looks like (Farm/Field.shader draws it): nothing of ours (the terrain's green), stubble, turned soil, harrowed soil, ripe grain, stubble with straw rows, mown grass in swaths, short grass.</summary>
    public enum FieldLook : byte { Green, Stubble, Soil, Tilth, Ripe, Straw, Swath, Shorn }

    /// <summary>
    /// The farming year (tasks/plan_20261225_farm_life.md; owner 2026-12-25: "In April may just after snow dissapears one should see tractors on some
    /// fields plowing. In September on should see them harvesting"): which crop a field has, when the work on it starts, at which hours and on which
    /// days it goes on. Everything follows from the field's number, the place and the scene's clock, so a friends room sees the same. The grain shares
    /// are general knowledge of where Norway grows grain (the lowlands of the east, Trøndelag round the fjord, a little on Jæren), set for a drive and not
    /// measured: change them in <see cref="Cores"/>. Pure, EditMode tests: FarmTests.
    /// </summary>
    public static class FarmRules
    {
        // ---- crops ----------------------------------------------------------------------------------------------------

        /// <summary>A grain district: its middle, how far it reaches (km, faded over the outer half), its share of the fields at full numbers, and the height (m) grain grows to (gone 150 m over it).</summary>
        struct Core { public double Lat, Lon; public float Km, Share, Top; public Core(double lat, double lon, float km, float share, float top) { Lat = lat; Lon = lon; Km = km; Share = share; Top = top; } }

        static readonly Core[] Cores =
        {
            new Core(59.35, 11.15, 60, 0.80f, 180), new Core(60.05, 11.25, 55, 0.75f, 230), new Core(60.75, 10.95, 60, 0.62f, 320),   // Østfold and Follo, Romerike, Hedmarken and Toten
            new Core(60.45, 11.95, 45, 0.55f, 230), new Core(59.30, 10.25, 45, 0.70f, 130), new Core(60.15, 10.25, 45, 0.55f, 260),   // Glåmdalen, Vestfold, Ringerike and Hadeland
            new Core(59.35, 9.25, 45, 0.45f, 150), new Core(61.60, 9.75, 45, 0.18f, 380), new Core(58.70, 5.65, 35, 0.15f, 80),       // Telemark, Gudbrandsdalen, Jæren
            new Core(63.80, 11.45, 55, 0.60f, 150), new Core(63.25, 10.30, 45, 0.50f, 150), new Core(63.70, 9.70, 25, 0.40f, 60),     // Innherred, Trondheim and Gauldalen, Ørland
        };

        /// <summary>The share of a district's fields under grain (0..0.8).</summary>
        public static float GrainShare(double lat, double lon, float height)
        {
            float best = 0f;
            foreach (var c in Cores)
            {
                double dy = (lat - c.Lat) * 111.2, dx = (lon - c.Lon) * 111.2 * math.cos(math.radians(c.Lat));
                float d = (float)math.sqrt(dx * dx + dy * dy);
                best = math.max(best, c.Share * math.saturate((c.Km * 1.4f - d) / (c.Km * 0.7f)) * math.saturate(1f - (height - c.Top) / 150f));
            }
            return best;
        }

        public static Crop CropOf(long field, double lat, double lon, float height) => Rand(field, 1) < GrainShare(lat, lon, height) ? Crop.Grain : Crop.Grass;

        // ---- the year -------------------------------------------------------------------------------------------------

        /// <summary>The share of fields worked: grain land ploughed in spring (the rest was in autumn), ley broken up in spring, grain cut, its straw baled, the last silage taken.</summary>
        public const float SpringGrain = 0.9f, SpringGrass = 0.2f, Harvested = 0.95f, StrawBaled = 0.7f, LastSilage = 0.8f;
        /// <summary>Days a season's first work is spread over.</summary>
        public const int SpringDays = 19, HarvestDays = 20, SilageDays = 20;
        /// <summary>A machine drives this share of its working time: stones, a full tank, a word over the fence. In stretches of <see cref="StretchS"/> s.</summary>
        public const double DriveShare = 0.65, StretchS = 540.0;

        /// <summary>The seconds of driving in some seconds of work, and the work a drive takes.</summary>
        public static double Driven(double work, out bool moving)
        {
            double n = math.floor(work / StretchS), rest = work - n * StretchS;
            moving = rest < StretchS * DriveShare;
            return (n * StretchS + math.min(rest / DriveShare, StretchS)) * DriveShare;
        }
        public static double WorkFor(double drive) { double n = math.floor(drive / (StretchS * DriveShare)); return n * StretchS + drive - n * StretchS * DriveShare; }

        /// <summary>The day the ground is bare: the game's own snow (Core/SnowCover) has under a tenth left there.</summary>
        public static DateTime SnowFree(int year, double lat, float height, bool coastal)
            => new DateTime(year, 2, 15).AddDays(math.max(0f, SnowCover.HalfDays(lat, height, coastal, true) + 10f));

        /// <summary>Spring work begins when the snow has gone, not before April.</summary>
        public static DateTime SpringStart(int year, double lat, float height, bool coastal)
        {
            var d = SnowFree(year, lat, height, coastal); var april = new DateTime(year, 4, 5);
            return d < april ? april : d;
        }

        /// <summary>The first grain is cut: mid August by the Oslofjord, three days later a degree north and four a hundred metres up.</summary>
        public static DateTime HarvestStart(int year, double lat, float height) => new DateTime(year, 8, 16).AddDays(math.round(3.0 * math.max(0.0, lat - 59.5) + 0.04 * math.max(0f, height)));

        /// <summary>The last silage: from 1 September, in the north and the hills a week or two earlier.</summary>
        public static DateTime SilageStart(int year, double lat, float height) => new DateTime(year, 9, 1).AddDays(-math.round(math.min(14.0, 1.5 * math.max(0.0, lat - 62.0) + 0.01 * math.max(0f, height))));

        /// <summary>A day of work: not on 1 and 17 May, on one Sunday in ten.</summary>
        public static bool WorkDay(DateTime day, long field)
        {
            if (day.Month == 5 && (day.Day == 1 || day.Day == 17)) return false;
            return day.DayOfWeek != DayOfWeek.Sunday || Rand(field, 700 + day.DayOfYear) < 0.1f;
        }

        /// <summary>The hours (local) a field is worked: tractors from half past seven, combines when the dew has dried; one field in five into the dusk, with lights.</summary>
        public static float2 Hours(FarmJob job, long field)
        {
            float a = Rand(field, 2), b = Rand(field, 3);
            bool late = b > 0.8f;
            if (job == FarmJob.Combine) return new float2(10.5f + a, late ? 22.5f : 19f + 1.5f * b);
            return new float2(7.5f + 1.5f * a, late ? 22f : 18f + 2f * b);
        }

        /// <summary>Rain (mm/h) that stops the work: the combine at the first drops.</summary>
        public static bool TooWet(FarmJob job, float precipMmH) => precipMmH > (job == FarmJob.Combine || job == FarmJob.Bale || job == FarmJob.Mow ? 0.05f : 1f);

        /// <summary>Cattle are out from about 5 May (later in the north and the hills) to late September or October (the coast of the south-west); horses all year, in hard winter fewer.</summary>
        public static float GrazingShare(bool horses, DateTime day, double lat, float height, bool coastal)
        {
            if (horses) return day.Month == 12 || day.Month <= 2 ? 0.45f : 1f;
            double late = 1.5 * math.max(0.0, lat - 59.5) + 0.03 * math.max(0f, height), d = (day - new DateTime(day.Year, 1, 1)).TotalDays + 1;
            double from = 125 + late, to = (coastal ? 300 : 283) - late;   // 5 May; 27 or 10 October
            return d >= from && d <= to ? 1f : 0f;
        }

        // ---- chance ---------------------------------------------------------------------------------------------------

        /// <summary>0..1 from a field's or farm's number: the same on every machine.</summary>
        public static float Rand(long id, int salt) => ScatterJob.Hash3(new uint3((uint)id, (uint)(id >> 32), (uint)salt + 0xFA23u)) * (1f / 4294967296f);

        /// <summary>A place's number: its 8 m square in EPSG:25833.</summary>
        public static long IdAt(double2 p) => ((long)math.floor(p.x / 8.0) << 32) ^ ((long)math.floor(p.y / 8.0) & 0xFFFFFFFFL);
    }

    /// <summary>One piece of work on a field: what, from when, and how many seconds of driving it takes.</summary>
    public struct FieldWork
    {
        public FarmJob Job;
        /// <summary>The first day (local); it goes on over the working days after it until <see cref="Seconds"/> of work are done.</summary>
        public DateTime Day;
        public float2 Hours;
        /// <summary>How long after the day's first hour it begins (h): a short job is not always done by nine.</summary>
        public float Delay;
        public double Seconds;
        /// <summary>The first moment (local) it is all done.</summary>
        public DateTime Done;
    }

    /// <summary>What a field is at a moment: its look where the work has not come, where it has, and the machine on it.</summary>
    public struct FieldState
    {
        public FieldLook Before, After;
        /// <summary>The work under way (None: the whole field is <see cref="After"/>), and the seconds of driving done.</summary>
        public FarmJob Job;
        public double Elapsed;
        /// <summary>The machine is there (its working hours), and drives just now.</summary>
        public bool Working, Moving;
        /// <summary>Days since the last work was done (straw is baled away, bales are fetched, the seed comes up).</summary>
        public float Age;
        /// <summary>The bales of <see cref="FarmJob.Bale"/> still lie there.</summary>
        public bool Bales;
    }

    /// <summary>A field's year: its work, in order. Built once per field and year.</summary>
    public sealed class FieldYear
    {
        public readonly long Field;
        public readonly int Year;
        public readonly Crop Crop;
        public readonly FieldWork[] Works;
        /// <summary>When the grain turns golden (local); year's end when it does not concern the field.</summary>
        public readonly DateTime Ripe;

        /// <param name="seconds">the driving a job takes on this field (FieldPath)</param>
        public FieldYear(long field, Crop crop, int year, double lat, float height, bool coastal, Func<FarmJob, double> seconds)
        {
            Field = field; Year = year; Crop = crop; Ripe = DateTime.MaxValue;
            var list = new System.Collections.Generic.List<FieldWork>(4);
            if (FarmRules.Rand(field, 10) < (crop == Crop.Grain ? FarmRules.SpringGrain : FarmRules.SpringGrass))
            {
                var d = FarmRules.SpringStart(year, lat, height, coastal).Date.AddDays((int)(FarmRules.Rand(field, 11) * FarmRules.SpringDays));
                var plough = Work(FarmJob.Plough, d, seconds); list.Add(plough);
                list.Add(Work(FarmJob.Harrow, plough.Done.Date.AddDays(1), seconds));
            }
            if (crop == Crop.Grain)
            {
                var first = FarmRules.HarvestStart(year, lat, height);
                Ripe = first.AddDays(-10 + 8 * FarmRules.Rand(field, 12));
                if (FarmRules.Rand(field, 13) < FarmRules.Harvested)
                {
                    var cut = Work(FarmJob.Combine, first.Date.AddDays((int)(FarmRules.Rand(field, 14) * FarmRules.HarvestDays)), seconds); list.Add(cut);
                    if (FarmRules.Rand(field, 17) < FarmRules.StrawBaled) list.Add(Work(FarmJob.Bale, cut.Done.Date.AddDays(1 + (int)(FarmRules.Rand(field, 18) * 3f)), seconds));   // the straw, in round bales
                }
            }
            else if (FarmRules.Rand(field, 15) < FarmRules.LastSilage)
            {
                var mow = Work(FarmJob.Mow, FarmRules.SilageStart(year, lat, height).Date.AddDays((int)(FarmRules.Rand(field, 16) * FarmRules.SilageDays)), seconds); list.Add(mow);
                list.Add(Work(FarmJob.Bale, mow.Done.Date.AddDays(1), seconds));
            }
            Works = list.ToArray();
        }

        FieldWork Work(FarmJob job, DateTime day, Func<FarmJob, double> seconds)
        {
            while (!FarmRules.WorkDay(day, Field)) day = day.AddDays(1);
            var w = new FieldWork { Job = job, Day = day, Hours = FarmRules.Hours(job, Field), Seconds = FarmRules.WorkFor(math.max(60.0, seconds(job))) };
            // A job shorter than the day begins at any hour that lets it end that day.
            w.Delay = (float)math.max(0.0, w.Hours.y - w.Hours.x - w.Seconds / 3600.0) * FarmRules.Rand(Field, 20 + (int)job);
            double left = w.Seconds;
            for (int k = 0; k < 40; k++)
            {
                var d = day.AddDays(k);
                if (!FarmRules.WorkDay(d, Field)) continue;
                double from = w.Hours.x + (k == 0 ? w.Delay : 0f), can = (w.Hours.y - from) * 3600.0;
                if (left <= can) { w.Done = d.AddHours(from + left / 3600.0); return w; }
                left -= can;
            }
            w.Done = day.AddDays(40);
            return w;
        }

        /// <summary>The seconds of work done on a job at a moment, and whether it goes on right then.</summary>
        public double Elapsed(in FieldWork w, DateTime local, out bool working)
        {
            working = false;
            if (local >= w.Done) return w.Seconds;
            double done = 0;
            for (var d = w.Day; d <= local.Date; d = d.AddDays(1))
            {
                if (!FarmRules.WorkDay(d, Field)) continue;
                double from = w.Hours.x + (d == w.Day ? w.Delay : 0f);
                if (d < local.Date) { done += (w.Hours.y - from) * 3600.0; continue; }
                double h = local.TimeOfDay.TotalHours;
                working = h >= from && h < w.Hours.y;
                done += math.clamp(h - from, 0.0, w.Hours.y - from) * 3600.0;
            }
            return math.min(done, w.Seconds);
        }

        FieldLook Look(FarmJob job) => job switch
        {
            FarmJob.Plough => FieldLook.Soil, FarmJob.Harrow => FieldLook.Tilth, FarmJob.Combine => FieldLook.Straw, FarmJob.Mow => FieldLook.Swath, FarmJob.Bale => Crop == Crop.Grain ? FieldLook.Stubble : FieldLook.Shorn, _ => FieldLook.Green,
        };

        /// <summary>Straw rows lie this many days before they are fetched, bales these; sown soil is green again after <see cref="SproutDays"/>.</summary>
        public const float StrawDays = 6f, BaleDays = 16f, SproutDays = 26f;

        /// <summary>The field at a moment (local time of <see cref="Year"/>).</summary>
        public FieldState At(DateTime local)
        {
            // The grain land's winter look is last autumn's stubble, where the spring plough finds it.
            var s = new FieldState { After = Crop == Crop.Grain && Works.Length > 0 && Works[0].Job == FarmJob.Plough && local < Works[0].Done ? FieldLook.Stubble : FieldLook.Green };
            if (local >= Ripe) s.After = FieldLook.Ripe;
            foreach (var w in Works)
            {
                if (local < w.Day) break;
                s.Before = w.Job == FarmJob.Combine ? FieldLook.Ripe : w.Job == FarmJob.Bale && Crop == Crop.Grain ? FieldLook.Straw : s.After;
                s.After = Look(w.Job);
                if (local < w.Done) { s.Job = w.Job; s.Elapsed = FarmRules.Driven(Elapsed(w, local, out s.Working), out s.Moving); s.Moving &= s.Working; return s; }
                s.Age = (float)(local - w.Done).TotalDays;
                s.Bales = w.Job == FarmJob.Bale && s.Age < BaleDays;
                if (w.Job == FarmJob.Combine && s.Age > StrawDays) s.After = FieldLook.Stubble;
                if (w.Job == FarmJob.Harrow && s.Age > SproutDays && local < Ripe) s.After = FieldLook.Green;
                if (w.Job == FarmJob.Harrow && local >= Ripe) s.After = FieldLook.Ripe;
                if (w.Job == FarmJob.Bale && Crop == Crop.Grass && s.Age > SproutDays) s.After = FieldLook.Green;
            }
            s.Before = s.After;
            return s;
        }
    }
}
