using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Rally.Core;
using Unity.Mathematics;

namespace Rally.Geo
{
    /// <summary>One Statens vegvesen road webcam (DATEX II CCTV, the open WFS).</summary>
    public sealed class Webcam
    {
        public string Id, Name, Toward, Road, ImageUrl;
        public Utm33 Position;
        /// <summary>STATUS_STILL_IMAGE_AVAILABILITY is "videoOrImagesAvailable".</summary>
        public bool Available;
        /// <summary>"Hemsedalsfjellet → Borlaug · Rv52".</summary>
        public string Caption => Name + (string.IsNullOrEmpty(Toward) ? "" : " → " + Toward) + (string.IsNullOrEmpty(Road) ? "" : " · " + Road);
    }

    /// <summary>
    /// The road webcams of Norway from Statens vegvesen's open DATEX II WFS (layer <c>datex_3_1:CctvSimple_v2</c>, GeoJSON,
    /// no key, <c>Access-Control-Allow-Origin: *</c>; about 920 cameras, 360 kB with the properties asked for; NLOD, credit
    /// Statens vegvesen). Asked once per session and kept in the GeoCache (kind "webcam") for the calendar month, so a new
    /// month asks again. The still images (<c>kamera.atlas.vegvesen.no/api/images/&lt;id&gt;</c>, 800×600 JPEG) carry no CORS
    /// header: the web build shows them as an HTML <c>&lt;img&gt;</c> (<see cref="WebcamDom"/>), the editor loads the bytes.
    /// Offline or failing: an empty list, nothing shown.
    /// </summary>
    public sealed class WebcamList
    {
        public const string Url = "https://ogckart-sn1.atlas.vegvesen.no/datex_3_1/ows?service=WFS&version=2.0.0&request=GetFeature"
            + "&typeNames=datex_3_1:CctvSimple_v2&outputFormat=application/json"
            + "&propertyName=CAMERA_ID,DESCRIPTION,ORIENTATION_DESCRIPTION,STILL_IMAGE_URL,STATUS_STILL_IMAGE_AVAILABILITY,ROAD_NUMBER,GEOM";
        public const int TimeoutMs = 30000;
        /// <summary>A webcam further than this from the flash is not shown.</summary>
        public const double MaxDistance = 50000;

        readonly CachedSource<string> cache;
        Task<List<Webcam>> loading;
        public List<Webcam> Cameras { get; private set; }

        public WebcamList(IGeoCache cache) { this.cache = cache != null ? CachedSource<string>.Text(cache, "webcam") : null; }

        /// <summary>The cache key: the URL and the month (a new month asks again).</summary>
        public static string Key(DateTime now) => Url + "#" + now.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>Starts the one download (later calls share it); null on failure (asked again next time).</summary>
        public Task<List<Webcam>> Load(CancellationToken ct)
        {
            if (Cameras != null) return Task.FromResult(Cameras);
            if (loading == null || loading.IsCompleted) loading = LoadOnce(ct);
            return loading;
        }

        async Task<List<Webcam>> LoadOnce(CancellationToken ct)
        {
            try
            {
                string text = cache != null
                    ? await cache.Get(Key(DateTime.UtcNow), () => Http.GetText(Url, TimeoutMs, ct))
                    : await Http.GetText(Url, TimeoutMs, ct);
                var list = Parse(text);
                RallyLog.Info($"webcams: {list.Count} Statens vegvesen road webcams");
                return Cameras = list;
            }
            catch (Exception e) when (!ct.IsCancellationRequested)
            {
                RallyLog.Info($"webcams: list unavailable ({e.Message}); no webcam image after a flash");
                return null;
            }
        }

        /// <summary>The WFS GeoJSON (EPSG:4326 lon/lat points) → cameras in EPSG:25833; features without a point or an image URL are skipped.</summary>
        public static List<Webcam> Parse(string geojson)
        {
            var list = new List<Webcam>();
            var features = Json.ParseObject(geojson)?.Arr("features");
            if (features == null) return list;
            foreach (var fo in features)
            {
                if (!(fo is Dictionary<string, object> f)) continue;
                var c = f.Obj("geometry")?.Arr("coordinates");
                var p = f.Obj("properties");
                if (c == null || c.Count < 2 || !(c[0] is double lon) || !(c[1] is double lat) || p == null) continue;
                var url = p.Str("STILL_IMAGE_URL");
                if (string.IsNullOrEmpty(url)) continue;
                list.Add(new Webcam
                {
                    Id = p.Str("CAMERA_ID"), Name = p.Str("DESCRIPTION"), Toward = p.Str("ORIENTATION_DESCRIPTION"), Road = p.Str("ROAD_NUMBER"),
                    ImageUrl = url, Available = p.Str("STATUS_STILL_IMAGE_AVAILABILITY") == "videoOrImagesAvailable",
                    Position = Proj.ToUtm(new LatLon(lat, lon)),
                });
            }
            return list;
        }

        /// <summary>The nearest camera with a working image within <paramref name="max"/> m of <paramref name="p"/>; null when none.</summary>
        public static Webcam Nearest(List<Webcam> cams, Utm33 p, out double distance, double max = MaxDistance)
        {
            Webcam best = null; distance = max;
            if (cams == null) return null;
            foreach (var c in cams)
            {
                if (!c.Available) continue;
                double d = math.length(c.Position.Minus(p));
                if (d < distance) { distance = d; best = c; }
            }
            return best;
        }
    }

    /// <summary>
    /// The C# side of <c>Plugins/WebGL/webcam.jslib</c>: a small corner panel over the canvas with a webcam still as an HTML
    /// <c>&lt;img&gt;</c> (the image host sends no CORS header, so WebGL cannot read it as a texture) and a caption; it hides
    /// itself after the given time and on an image error. Outside the web build <see cref="Show"/> returns false.
    /// </summary>
    public static class WebcamDom
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] static extern void RallyWebcamShow(string url, string caption, int ms);
        [DllImport("__Internal")] static extern void RallyWebcamHide();
        public static bool Show(string url, string caption, int ms) { RallyWebcamShow(url ?? "", caption ?? "", ms); return true; }
        public static void Hide() => RallyWebcamHide();
#else
        public static bool Show(string url, string caption, int ms) => false;
        public static void Hide() { }
#endif
    }
}
