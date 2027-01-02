using System;
using System.Text;
using Rally.Core;
using Rally.Geo;
using Rally.Presentation;
using Rally.Vehicle;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.Gameplay
{
    /// <summary>
    /// The debug window (F10 / F3, three taps on the speed, SETTINGS → DISPLAY): its text a few times a second, grouped for bug
    /// reports (clock and build, car, nearest road, time / season / weather, view and machine, stage and links, last warnings);
    /// COPY or F9 puts it on the clipboard with a UTC stamp, the page's address and a link to where the car is
    /// (<see cref="DebugReport.Snapshot"/>). The panel moves out from under the position map (K). Pure text: <see cref="DebugReport"/>.
    /// </summary>
    public sealed partial class GameController
    {
        string textureKinds;
        /// <summary>
        /// The packed texture formats this device reads, the one ours are in, and the MB of all textures as Unity counts them (28 Dec 2026: many phones have no S3TC, and what it cannot read Unity unpacks to 4 to 8 times
        /// the size, silently).
        /// </summary>
        string TexturesText()
        {
            if (textureKinds == null)
            {
                TextureFormat ours = 0;
                foreach (var t in Resources.FindObjectsOfTypeAll<Texture2DArray>()) if (t.format == TextureFormat.DXT1 || t.format == TextureFormat.DXT5 || t.format.ToString().StartsWith("ASTC") || t.format.ToString().StartsWith("ETC2")) { ours = t.format; break; }
                static string Has(string name, TextureFormat f) => name + (SystemInfo.SupportsTextureFormat(f) ? " yes" : " no");
                textureKinds = $"{Has("S3TC", TextureFormat.DXT5)}, {Has("ASTC", TextureFormat.ASTC_6x6)}, {Has("ETC2", TextureFormat.ETC2_RGBA8)} · ours {(ours == 0 ? "not loaded yet" : ours + (SystemInfo.SupportsTextureFormat(ours) ? "" : " UNPACKED"))}";
                if (ours == 0) { string now = textureKinds; textureKinds = null; return now; }
            }
            double bytes = 0;
            foreach (var t in Resources.FindObjectsOfTypeAll<Texture>())
            {
                var f = t.graphicsFormat; int depth = t is RenderTexture r ? r.volumeDepth : t is Texture2DArray a ? a.depth : t is Texture3D v ? v.depth : t is Cubemap ? 6 : 1;
                if (f == UnityEngine.Experimental.Rendering.GraphicsFormat.None) { if (t is RenderTexture z) bytes += (double)z.width * z.height * depth * Math.Max(1, z.antiAliasing) * 4; continue; }
                bool packed = UnityEngine.Experimental.Rendering.GraphicsFormatUtility.IsCompressedFormat(f), reads = !packed || SystemInfo.IsFormatSupported(f, UnityEngine.Experimental.Rendering.GraphicsFormatUsage.Sample);
                // Bark, leaves and the car's skins are loaded without their largest step on phones, but still say their full size (28 Dec 2026: 219 MB said, 159 asked of WebGL).
                int cut = t is Texture2D d ? d.activeMipmapLimit : 0, w = Math.Max(1, t.width >> cut), h = Math.Max(1, t.height >> cut);
                double one = reads ? UnityEngine.Experimental.Rendering.GraphicsFormatUtility.ComputeMipmapSize(w, h, f) : 4.0 * w * h;
                bytes += one * depth * (t.mipmapCount > 1 ? 4.0 / 3 : 1) * (t is RenderTexture q ? Math.Max(1, q.antiAliasing) : 1);
            }
            return FormattableString.Invariant($"{textureKinds} · about {bytes / 1e6:0} MB of textures{(signs?.Atlas != null ? ", sign pages " + signs.Atlas.PageCount + " x " + signs.Atlas.PagesText : "")}");
        }
        string debugPage, debugBuild, debugMachine;   // fixed for the visit (dom.jslib RallyPageInfo, SystemInfo)
        RoadWay debugWay; long debugWayId; float debugWayRetry;
        int debugLogVersion = -1; string debugProblems = "";

        /// <summary>Update, while the window is open: its text and its place, every 0.25 s.</summary>
        void UpdateDebug()
        {
            Hud.SetDebug(DebugText());
            var size = Hud.HudSize;
            if (size.x <= 0f) return;
            bool open = DebugReport.ParseRect(BrowserDom.MiniRect(), out float l, out float t, out float r, out float b);
            var p = DebugReport.Placement(size.x, size.y, open, l, t, r, b);
            Hud.PlaceDebug(p.Top, p.Right, p.MaxHeight);
        }

        /// <summary>COPY in the window, or F9 (open or not): the whole snapshot to the clipboard.</summary>
        void CopyDebug()
        {
            EnsureDebugStatics();
            string here = "";
            if (car != null && !gpsOn)
                here = DebugReport.PageUrl(debugPage, DebugReport.HereQuery(BrowserDom.UrlParams(), ShareLinks.Drive(Proj.ToLatLon(FloatingOrigin.ToUtm(car.State.Pos)))));
            BrowserDom.ClipboardWrite(DebugReport.Snapshot(DebugText(), DateTime.UtcNow, DebugReport.PageUrl(debugPage, BrowserDom.UrlParams()), here));
            Say("DEBUG INFO COPIED", 2f);
            RallyLog.Info("debug: snapshot copied to the clipboard");
        }

        void EnsureDebugStatics()
        {
            if (debugMachine != null) return;
            var info = BrowserDom.PageInfo().Split('\t');
            debugPage = info.Length > 0 ? info[0] : "";
            debugBuild = info.Length > 1 && info[1].Length > 0 ? info[1] : Application.isEditor ? "editor" : "unknown";
            string api = SystemInfo.graphicsDeviceType switch
            {
                GraphicsDeviceType.WebGPU => "WebGPU",
                GraphicsDeviceType.OpenGLES3 when Application.platform == RuntimePlatform.WebGLPlayer => "WebGL 2",
                var other => other.ToString(),
            };
            string browser = info.Length > 2 ? DebugReport.ShortAgent(info[2]) : Application.platform.ToString();
            debugMachine = $"graphics {api} · {SystemInfo.graphicsDeviceName} · float blend {GpuCaps.BlendText}\nbrowser {browser}";
        }

        string DebugText()
        {
            EnsureDebugStatics();
            var sb = new StringBuilder(1600);
            sb.Append("GRAND TOUR NORWAY · debug (F10 / F3)\n").Append(DebugReport.Clock(DateTime.UtcNow)).Append("   build ").Append(debugBuild).Append('\n');
            sb.Append(FormattableString.Invariant($"fps {fps:0}   frame {frames.AvgMs:0.0} ms, p95 {frames.PercentileMs(0.95f):0.0} ms   phase {flow.Phase}\n"));
            float height = 0f;
            if (car != null)
            {
                ref var s = ref car.State;
                height = s.Pos.y;
                var ll = Proj.ToLatLon(FloatingOrigin.ToUtm(s.Pos));
                float heading = (math.degrees(s.Yaw) % 360f + 360f) % 360f;
                sb.Append("[car]\n");
                if (gpsOn) ll = new LatLon(Math.Round(ll.Lat, 2), Math.Round(ll.Lon, 2));   // the player's own place: not in a copied report
                sb.Append(FormattableString.Invariant($"lat {ll.Lat:0.00000}  lon {ll.Lon:0.00000}\naltitude {s.Pos.y:0.0} m   heading {heading:0}°\n"));
                sb.Append(FormattableString.Invariant($"speed {s.SpeedKmh:0} km/h   gear {s.Gear} ({(car.Automatic ? "auto" : "manual")})   rpm {s.Rpm:0}\n"));
                sb.Append($"sliding {GripMode.SlideLevels[learner ? 0 : sliding]}   surface {SurfaceName(s, false)}\n");
                sb.Append(FormattableString.Invariant($"water {s.WaterDepth:0.00} m   airborne {(s.Grounded ? "no" : "yes")}   damage {car.Damage * 100f:0}%\n"));
                sb.Append("car ").Append(Garage.Info(car.Kind).Name).Append("   ").Append(WinterDebug()).Append(TiltDebug()).Append(LearnerDebug());   // GameController.Tilt.cs, GameController.Learner.cs
                sb.Append(DebugRoad(s.Pos)).Append('\n');
                sb.Append(GovernorReport()).Append('\n');   // GameController.Streaming.cs: road ready ahead, the cap
                sb.Append(LostRoadsReport()).Append("\n");   // GameController.LostRoads.cs
                if (bundle?.Asks.Report() is string files && files.Length > 0) sb.Append("map files on their way: ").Append(files).Append("\n");
            }
            if (Sky != null)
            {
                var st = Sky.State; var w = Sky.Weather;
                sb.Append("[time and weather]\n");
                sb.Append(FormattableString.Invariant($"scene {OsloTime.ToLocal(Sky.Utc):yyyy-MM-dd HH:mm} Oslo ({Sky.Choice.Mode})   {SceneTime.PhaseName(st.Phase)}, sun {st.Sun.Apparent:0.0}° az {st.Sun.Azimuth:0}°\n"));
                sb.Append(FormattableString.Invariant($"season snow {SnowCover.CoverFromParams(snowSeasonTarget, height) * 100f:0} %   birches {(leafSeasonTarget.z > 0.5f ? "autumn" : "fresh")} {LeafSeason.ColourFromParams(leafSeasonTarget, height) * 100f:0} %, bare {LeafSeason.BareFromParams(leafSeasonTarget, height) * 100f:0} %\n"));
                sb.Append("weather ").Append(WeatherChoice.Summary(weatherMode, forecastStatus, w));
                sb.Append(FormattableString.Invariant($"{(w.PrecipMmH > 0.05f ? $"   {w.PrecipMmH:0.0} mm/h" : "")}\n")).Append(WindDebug()).Append('\n').Append(TroutDebug()).Append(SeaMammalDebug());   // GameController.Weather.cs
                sb.Append(GroundFogDebug());   // GameController.GroundFog.cs
                sb.Append(PlanesDebug());      // GameController.Weather.cs
                sb.Append(FireworksDebug());   // GameController.Fireworks.cs
                sb.Append(FerriesDebug());     // GameController.Weather.cs
                sb.Append(ShipsDebug());       // GameController.Ships.cs
                sb.Append(TrainsDebug());      // GameController.Trains.cs
                sb.Append(PrecipDebug()).Append('\n');   // GameController.Weather.cs
                sb.Append(DescribeSnowDrift()).Append('\n');   // GameController.SnowDrift.cs
            }
            sb.Append("[view and machine]\n");
            if (Rig != null) sb.Append(FormattableString.Invariant($"camera {Rig.CurrentMode} zoom {Rig.Zoom:0.00}   "));
            sb.Append(FormattableString.Invariant($"screen {Screen.width}×{Screen.height}, render {QualityLadder.RenderScale(QualityLadder.Current) * 100f:0} %\n"));
            sb.Append(QualityDebug());   // GameController.Quality.cs
            sb.Append(debugMachine).Append('\n').Append("texture formats ").Append(TexturesText()).Append('\n');
            if (world != null)
            {
                var st = world.GetStats();
                sb.Append($"detail {(nearDetail ? "NEAR" : "FULL")}   tiles {st.CoarseLoaded} coarse + {st.FineLoaded} fine, {st.Pending} pending, {st.Bytes / 1048576} MB heights");
                if (breakers?.Paused() is { Length: > 0 } paused) sb.Append("   ").Append(paused);   // "NVDB paused 42 s"
            }
            double heap = BrowserDom.HeapBytes();
            sb.Append(heap > 0 ? FormattableString.Invariant($"   wasm heap {WebHeap.UsedMB} of {heap / 1048576:0} MB\n") : "\n");
            sb.Append(CacheDebug());   // GameController.Cache.cs: size, persistent storage, FULL, the version sweep
            sb.Append(TimingsDebug());   // GameController.Timings.cs: what takes time here
            sb.Append("[stage]\n");
            sb.Append($"stage {link.Kind}{(stage != null ? " · " + stage.Name : "")}   sound {(muted ? "off" : "on")}\nlink {(gpsOn ? "GPS" : CurrentQuery())}\n");
            if (debugLogVersion != RallyLog.Version)
            {
                debugLogVersion = RallyLog.Version;
                debugProblems = DebugReport.RecentProblems(RallyLog.Count, RallyLog.Line);
            }
            sb.Append(debugProblems.Length > 0 ? "[last warnings]\n" + debugProblems : "no warnings in the log");
            return sb.ToString();
        }

        /// <summary>The nearest drawn road within 60 m: its OSM tags (the overlay data of the tile, looked up once per way), width, limits, distance.</summary>
        string DebugRoad(float3 pos)
        {
            if (roads == null) return "road -";
            var utm = FloatingOrigin.ToUtm(pos);
            if (!roads.Nearest(utm, 60, out var h)) return "road none within 60 m";
            if (h.Id != debugWayId || (debugWay == null && Time.unscaledTime >= debugWayRetry))
            {
                debugWayId = h.Id; debugWay = null; debugWayRetry = Time.unscaledTime + 2f;
                if (overlays.TryGetValue(TileKey.At(TileKind.Coarse, utm), out var d)) debugWay = FindWay(d.Roads, h.Id);
                if (debugWay == null) foreach (var o in overlays.Values) if ((debugWay = FindWay(o.Roads, h.Id)) != null) break;
            }
            return DebugReport.Road(debugWay?.Tag("name"), debugWay?.Tag("ref"), debugWay?.Kind, h.Id, h.Half * 2f, debugWay?.Maxspeed ?? 0,
                                    limitRule.Shown, h.Distance, h.Bridge, h.Tunnel);
        }

        static RoadWay FindWay(RoadGraphData data, long id)
        {
            if (data == null) return null;
            foreach (var w in data.Ways) if (w.Id == id) return w;
            return null;
        }
    }
}
