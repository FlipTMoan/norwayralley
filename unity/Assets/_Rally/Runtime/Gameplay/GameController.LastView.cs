using System;
using System.Threading.Tasks;
using Rally.Core;
using Rally.Geo;
using UnityEngine;

namespace Rally.Gameplay
{
    /// <summary>
    /// The start screen stands on a view from the previous drive (owner 2026-12-19, tasks/plan_20261219_last_run_backdrop.md). While
    /// driving, <see cref="LastViewRule"/> says when: the main camera is then rendered once more into a small texture (no HUD: UI Toolkit
    /// is not in the camera's picture), encoded as a JPEG and kept in the browser's IndexedDB (<c>rally-cache</c>, key
    /// <see cref="LastViewKey"/>, kind <c>backdrop</c>; the editor: the file cache); a stage finish keeps one too. At the next page open the
    /// start screen shows the generated picture at once (World/StartBackdrop) and swaps in the stored view when it has decoded; nothing
    /// is fetched from the network. CLEAR in SETTINGS removes it with the rest of the cache, and the generated picture comes back.
    /// </summary>
    public sealed partial class GameController
    {
        const string LastViewKey = "ui:lastview";
        /// <summary>The kept picture's long side in pixels (a JPEG of ~60–150 KB).</summary>
        const int LastViewMaxSide = 960;

        readonly LastViewRule lastViewRule = new LastViewRule();
        ICacheBackend lastViewStore;
        bool lastViewStoring;

        ICacheBackend LastViewStore()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return lastViewStore ??= new IdbBackend();
#else
            return lastViewStore ??= FileBackend.Default();
#endif
        }

        /// <summary>Every frame: keep a picture of the drive when the rule says so.</summary>
        void UpdateLastView(float dt)
        {
            if (car == null || MainCamera == null) return;
            ref var s = ref car.State;
            if (lastViewRule.Tick(dt, flow.Phase == Phase.Racing, Time.timeScale == 0f, s.Grounded, s.SpeedKmh, world != null && world.CameraInTube, capOn))
                KeepLastView("driving");
        }

        /// <summary>Render the main camera into a small texture and store it as the next start screen's picture.</summary>
        void KeepLastView(string why)
        {
            if (MainCamera == null || !MainCamera.enabled || lastViewStoring) return;
            StartCoroutine(TakeLastView(why));
        }

        /// <summary>Drawn in one frame, read back in the next, encoded in the one after: all three in one were 30–50 ms every 45 s on this PC, 72 ms on a phone ("buttons, texts and maps", 2027-01-01).</summary>
        System.Collections.IEnumerator TakeLastView(string why)
        {
            lastViewStoring = true;
            int w = Mathf.Max(64, Screen.width), h = Mathf.Max(64, Screen.height);
            float scale = Mathf.Min(1f, LastViewMaxSide / (float)Mathf.Max(w, h));
            int tw = Mathf.Max(32, Mathf.RoundToInt(w * scale)), th = Mathf.Max(32, Mathf.RoundToInt(h * scale));
            var rt = RenderTexture.GetTemporary(tw, th, 24, RenderTextureFormat.ARGB32);
            var target = MainCamera.targetTexture;
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.WebGPU) { ReadLastView(rt, target, why); yield break; }   // no ReadPixels there
            var watch = System.Diagnostics.Stopwatch.StartNew();
            try { MainCamera.targetTexture = rt; MainCamera.Render(); }
            finally { MainCamera.targetTexture = target; }
            double drawMs = watch.Elapsed.TotalMilliseconds;
            yield return null;
            watch.Restart();
            var active = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(tw, th, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, tw, th), 0, 0, false);
            RenderTexture.active = active;
            RenderTexture.ReleaseTemporary(rt);
            double readMs = watch.Elapsed.TotalMilliseconds;
            yield return null;
            watch.Restart();
            byte[] jpg = tex.EncodeToJPG(80);
            Destroy(tex);
            _ = StoreLastView(jpg, FormattableString.Invariant($"{tw}×{th}, {jpg.Length / 1024} KB, drawn in {drawMs:0} ms, read in {readMs:0}, encoded in {watch.Elapsed.TotalMilliseconds:0}, {why}"));
        }

        /// <summary>WebGPU hands a texture back some frames later only (ReadPixels logs an error and gives nothing).</summary>
        void ReadLastView(RenderTexture rt, RenderTexture target, string why)
        {
            lastViewStoring = true;
            try { MainCamera.targetTexture = rt; MainCamera.Render(); }
            finally { MainCamera.targetTexture = target; }
            int w = rt.width, h = rt.height;
            UnityEngine.Rendering.AsyncGPUReadback.Request(rt, 0, TextureFormat.RGBA32, r =>
            {
                RenderTexture.ReleaseTemporary(rt);
                lastViewStoring = false;
                if (r.hasError) { RallyLog.Warn("last view: not read back"); return; }
                if (this == null) return;
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
                tex.LoadRawTextureData(r.GetData<byte>());
                byte[] jpg = tex.EncodeToJPG(80);
                Destroy(tex);
                _ = StoreLastView(jpg, FormattableString.Invariant($"{w}×{h}, {jpg.Length / 1024} KB, {why}"));
            });
        }

        async Task StoreLastView(byte[] jpg, string what)
        {
            lastViewStoring = true;
            try
            {
                await LastViewStore().Put(new CacheEntry
                {
                    Key = LastViewKey, Kind = "backdrop", Value = jpg, IsText = false, Size = jpg.Length,
                    At = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                });
                RallyLog.Info($"last view: kept for the next start screen ({what})");
            }
            catch (Exception e) { RallyLog.Warn("last view: not stored: " + e.Message); }
            finally { lastViewStoring = false; }
        }

        /// <summary>Boot, over the generated picture: swap in the previous drive's view once it is read and decoded.</summary>
        async void ShowLastView()
        {
            try
            {
                var e = await LastViewStore().Get(LastViewKey);
                if (e?.Value == null || e.Value.Length == 0) { RallyLog.Info("start: backdrop generated (no last drive kept)"); return; }
                if (pendingQuery == null || backdrop == null) return;   // START already pressed, the world took over
                var t = new Texture2D(2, 2, TextureFormat.RGB24, false) { name = "LastView", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
                if (!t.LoadImage(e.Value, true)) { Destroy(t); RallyLog.Warn("start: the kept last view did not decode; backdrop generated"); return; }
                Hud?.SetBackdrop(t);
                Destroy(backdrop);
                backdrop = t;   // DropBackdrop releases it when the world is ready
                var at = DateTimeOffset.FromUnixTimeMilliseconds((long)e.At).UtcDateTime;
                RallyLog.Info(FormattableString.Invariant($"start: backdrop from the last drive ({t.width}×{t.height}, taken {at:yyyy-MM-dd HH:mm} UTC)"));
            }
            catch (Exception ex) { RallyLog.Warn("start: last view not read: " + ex.Message); }
        }
    }
}
