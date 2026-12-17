using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Rally.Core;

namespace Rally.Geo
{
    /// <summary>
    /// Fjord Line's sailings live from Entur's Journey Planner v3 (national timetable, NLOD; tasks/plan_20261216_intl_ferries.md):
    /// one small GraphQL POST (~1.5 kB answer) for the two journeys of the scene's day, kept in the GeoCache (kind "ferries") per
    /// day, then <see cref="SeaFerries.SetFjordLine"/>. Any failure or an unexpected shape keeps the bundled table. The answer is
    /// the planned timetable, the same for every client of a room.
    /// </summary>
    public static class EnturFerries
    {
        public const string Endpoint = "https://api.entur.io/journey-planner/v3/graphql";
        public const string ClientName = "grandtournorway";
        public const int TimeoutMs = 15000;
        static readonly Dictionary<string, string> Headers = new Dictionary<string, string> { { "ET-Client-Name", ClientName } };

        public static string Body(DateTime localDate) =>
            "{\"query\":\"{ serviceJourneys(lines:[\\\"FJL:Line:BGO-KRS\\\",\\\"FJL:Line:KRS-BGO\\\"], activeDates:[\\\""
            + localDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            + "\\\"]) { id passingTimes { quay { stopPlace { id } } arrival { time dayOffset } departure { time dayOffset } } } }\"}";

        /// <summary>Fetch (or read the cache for) the day and apply it. Returns the source line for the log.</summary>
        public static async Task<string> Load(IGeoCache cache, DateTime localDate, CancellationToken ct)
        {
            string body = Body(localDate);
            try
            {
                Task<string> Fetch() => Http.PostJson(Endpoint, body, TimeoutMs, ct, Headers);
                string json = cache != null
                    ? await CachedSource<string>.Text(cache, "ferries").Get("entur-fjl#" + localDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Fetch)
                    : await Fetch();
                if (json != null && Apply(json, "live Entur timetable for " + localDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)))
                    return "ferries: Fjord Line times from the " + SeaFerries.FjordLineSource;
                return "ferries: Entur answer not usable; Fjord Line times from the " + SeaFerries.FjordLineSource;
            }
            catch (Exception e) when (!ct.IsCancellationRequested)
            {
                return $"ferries: Entur unavailable ({e.Message}); Fjord Line times from the {SeaFerries.FjordLineSource}";
            }
        }

        /// <summary>Entur's answer → <see cref="SeaFerries.SetFjordLine"/>; false when it lacks the two journeys or does not fit.</summary>
        public static bool Apply(string json, string source)
        {
            List<object> list;
            try { list = Json.ParseObject(json)?.Obj("data")?.Arr("serviceJourneys"); }
            catch (Exception) { return false; }
            if (list == null) return false;
            bool haveS = false, haveN = false;
            SeaFerries.Q[] sq = null, nq = null; int[] sa = null, sd = null, na = null, nd = null;
            foreach (var o in list)
            {
                if (!(o is Dictionary<string, object> j)) continue;
                string id = j.Str("id") ?? "";
                bool south = id.Contains("BGO-KRS"), north = id.Contains("KRS-BGO");
                if ((!south && !north) || (south && haveS) || (north && haveN)) continue;
                var pts = j.Arr("passingTimes");
                if (pts == null) continue;
                var q = new SeaFerries.Q[pts.Count]; var a = new int[pts.Count]; var d = new int[pts.Count];
                bool ok = true;
                for (int i = 0; i < pts.Count && ok; i++)
                {
                    var p = pts[i] as Dictionary<string, object>;
                    ok = p != null && SeaFerries.QuayOfNsr(p.Obj("quay")?.Obj("stopPlace")?.Str("id"), out q[i])
                        && Minutes(p.Obj("arrival"), out a[i]) && Minutes(p.Obj("departure"), out d[i]);
                }
                if (!ok) continue;
                if (south) { sq = q; sa = a; sd = d; haveS = true; } else { nq = q; na = a; nd = d; haveN = true; }
            }
            return haveS && haveN && SeaFerries.SetFjordLine(sq, sa, sd, nq, na, nd, source);
        }

        static bool Minutes(Dictionary<string, object> t, out int minutes)
        {
            minutes = 0;
            var s = t?.Str("time");
            if (s == null || s.Length < 5) return false;
            if (!int.TryParse(s.Substring(0, 2), NumberStyles.None, CultureInfo.InvariantCulture, out int h)
                || !int.TryParse(s.Substring(3, 2), NumberStyles.None, CultureInfo.InvariantCulture, out int m)) return false;
            double off = t.Num("dayOffset", 0);
            minutes = (int)(double.IsNaN(off) ? 0 : off) * 1440 + h * 60 + m;
            return true;
        }
    }
}
