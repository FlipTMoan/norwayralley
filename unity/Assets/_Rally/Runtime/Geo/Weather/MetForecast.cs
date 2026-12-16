using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Rally.Core;

namespace Rally.Geo
{
    /// <summary>
    /// The weather at the start point from MET Norway's Locationforecast 2.0 <c>complete</c> product (plan_20261209 §4; CC BY 4.0,
    /// credit "Weather: MET Norway"). Its terms, kept here: a plain GET with no request headers of ours (a browser cannot set the
    /// identifying User-Agent, it sends the page's Origin itself; any custom header would make a CORS preflight, which MET does
    /// not support); coordinates at most 4 decimals — we round to 2 (about 1 km), so nearby starts share one answer and MET's
    /// cache; nothing about the player in the request; one request per start area, never per frame.
    /// Caching: the answer is kept in the GeoCache (kind "weather") under the URL and the UTC hour, compacted to the fields
    /// the game reads, so a start area asks MET at most once an hour (Expires is ~30 min; in the browser its HTTP cache
    /// honours Expires and Last-Modified / If-Modified-Since on top of that). A failing service trips the breaker for 60 s.
    /// </summary>
    public sealed class MetForecast
    {
        public const string Endpoint = "https://api.met.no/weatherapi/locationforecast/2.0/complete";
        public const int TimeoutMs = 15000;

        readonly CachedSource<Forecast> cache;
        readonly CircuitBreaker breaker;
        readonly Func<string, CancellationToken, Task<string>> get;

        /// <param name="get">The GET (tests pass a fake; default <see cref="Http.GetText"/> with no headers of ours).</param>
        public MetForecast(IGeoCache cache, Func<string, CancellationToken, Task<string>> get = null, CircuitBreaker breaker = null)
        {
            this.get = get ?? ((url, ct) => Http.GetText(url, TimeoutMs, ct));
            this.breaker = breaker ?? new CircuitBreaker();
            this.cache = cache != null ? new CachedSource<Forecast>(cache, "weather", f => Encoding.UTF8.GetBytes(ToJson(f)), b => Parse(Encoding.UTF8.GetString(b)), this.breaker, isText: true) : null;
        }

        /// <summary>The request for a place: latitude and longitude rounded to 2 decimals.</summary>
        public static string Url(double lat, double lon)
            => FormattableString.Invariant($"{Endpoint}?lat={Round2(lat)}&lon={Round2(lon)}");

        static string Round2(double v) => Math.Round(v, 2, MidpointRounding.AwayFromZero).ToString("0.00", CultureInfo.InvariantCulture);

        /// <summary>The cache key: the URL and the UTC hour (a new hour asks again).</summary>
        public static string Key(string url, DateTime nowUtc) => url + "#" + nowUtc.ToString("yyyy-MM-ddTHH", CultureInfo.InvariantCulture);

        /// <summary>The forecast at (lat, lon); null when MET cannot be reached (the caller falls back to the season's climate).</summary>
        public async Task<Forecast> Load(double lat, double lon, CancellationToken ct)
        {
            string url = Url(lat, lon);
            try
            {
                Task<Forecast> Fetch() => FetchOnce(url, ct);
                var f = cache != null ? await cache.Get(Key(url, DateTime.UtcNow), Fetch) : breaker.IsOpen ? null : await Fetch();
                return f != null && f.Steps.Count > 0 ? f : null;
            }
            catch (Exception e) when (!ct.IsCancellationRequested)
            {
                breaker.Trip();
                RallyLog.Info($"weather: MET Norway forecast unavailable ({e.Message}); season climate");
                return null;
            }
        }

        async Task<Forecast> FetchOnce(string url, CancellationToken ct)
        {
            var f = Parse(await get(url, ct));
            breaker.Reset();
            return f;
        }

        /// <summary>
        /// Locationforecast JSON (<c>properties.timeseries[]</c>: <c>time</c>, <c>data.instant.details</c> with per-cent cloud and
        /// fog fractions, temperature and wind; precipitation and its <c>summary.symbol_code</c> (rain / sleet / snow) in <c>next_1_hours</c> or <c>next_6_hours</c>) → a forecast. Steps
        /// without a cloud fraction are skipped; a missing layer takes the total as low cloud, missing fog is 0 (the 6-hourly
        /// steps of <c>complete</c> have none). Also reads the compact form <see cref="ToJson"/> writes (the same shape).
        /// </summary>
        public static Forecast Parse(string json)
        {
            var f = new Forecast();
            var series = Json.ParseObject(json)?.Obj("properties")?.Arr("timeseries");
            if (series == null) return f;
            foreach (var item in series)
            {
                if (!(item is Dictionary<string, object> step)) continue;
                if (!DateTime.TryParse(step.Str("time"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var utc)) continue;
                var data = step.Obj("data");
                var d = data?.Obj("instant")?.Obj("details");
                double cloud = d.Num("cloud_area_fraction");
                if (d == null || double.IsNaN(cloud)) continue;
                double low = d.Num("cloud_area_fraction_low"), mid = d.Num("cloud_area_fraction_medium"), high = d.Num("cloud_area_fraction_high");
                if (double.IsNaN(low) && double.IsNaN(mid) && double.IsNaN(high)) { low = cloud; mid = 0; high = 0; }
                double p1 = data.Obj("next_1_hours")?.Obj("details").Num("precipitation_amount") ?? double.NaN;
                double p6 = data.Obj("next_6_hours")?.Obj("details").Num("precipitation_amount") ?? double.NaN;
                // What falls, as the symbol names it (rain, lightsleetshowers_day, heavysnow…): the hour's, else the 6 hours'.
                var phase = Precipitation.KindOfSymbol(data.Obj("next_1_hours")?.Obj("summary")?.Str("symbol_code"));
                if (phase == PrecipKind.None) phase = Precipitation.KindOfSymbol(data.Obj("next_6_hours")?.Obj("summary")?.Str("symbol_code"));
                f.Steps.Add(new ForecastStep(utc, new WeatherState
                {
                    Cloud = Pct(cloud), Low = Pct(low), Mid = Pct(mid), High = Pct(high), Fog = Pct(d.Num("fog_area_fraction")),
                    PrecipMmH = (float)(!double.IsNaN(p1) ? p1 : !double.IsNaN(p6) ? p6 / 6.0 : 0.0), Phase = phase,
                    TempC = (float)d.Num("air_temperature"),
                    Humidity = Pct(d.Num("relative_humidity"), float.NaN),
                    WindMs = Num0(d.Num("wind_speed")), WindFromDeg = Num0(d.Num("wind_from_direction")),
                    Source = WeatherSource.Forecast,
                }));
            }
            f.Steps.Sort((a, b) => a.Utc.CompareTo(b.Utc));
            return f;
        }

        static float Pct(double v, float missing = 0f) => double.IsNaN(v) ? missing : (float)Math.Max(0, Math.Min(1, v / 100.0));
        static float Num0(double v) => double.IsNaN(v) ? 0f : (float)v;

        /// <summary>The fields the game reads, in Locationforecast's shape (what the GeoCache keeps: ~26 kB instead of ~92 kB).</summary>
        public static string ToJson(Forecast f)
        {
            var sb = new StringBuilder("{\"properties\":{\"timeseries\":[");
            for (int i = 0; i < f.Steps.Count; i++)
            {
                var s = f.Steps[i]; var w = s.Weather;
                if (i > 0) sb.Append(',');
                sb.Append(FormattableString.Invariant(
                    $"{{\"time\":\"{s.Utc:yyyy-MM-ddTHH:mm:ssZ}\",\"data\":{{\"instant\":{{\"details\":{{\"cloud_area_fraction\":{w.Cloud * 100:0.#},\"cloud_area_fraction_low\":{w.Low * 100:0.#},\"cloud_area_fraction_medium\":{w.Mid * 100:0.#},\"cloud_area_fraction_high\":{w.High * 100:0.#},\"fog_area_fraction\":{w.Fog * 100:0.#},\"wind_speed\":{w.WindMs:0.#},\"wind_from_direction\":{w.WindFromDeg:0.#}"));
                if (!float.IsNaN(w.TempC)) sb.Append(FormattableString.Invariant($",\"air_temperature\":{w.TempC:0.#}"));
                if (!float.IsNaN(w.Humidity)) sb.Append(FormattableString.Invariant($",\"relative_humidity\":{w.Humidity * 100:0.#}"));
                sb.Append("}}");
                // The hour's precipitation and what falls (a dry step without a symbol leaves it out: Parse reads 0).
                var sym = Precipitation.Symbol(w.Phase);
                if (sym != null || w.PrecipMmH > 0f)
                {
                    sb.Append(",\"next_1_hours\":{");
                    if (sym != null) sb.Append("\"summary\":{\"symbol_code\":\"").Append(sym).Append("\"},");
                    sb.Append(FormattableString.Invariant($"\"details\":{{\"precipitation_amount\":{w.PrecipMmH:0.###}}}}}"));
                }
                sb.Append("}}");
            }
            return sb.Append("]}}").ToString();
        }
    }
}
