using System;
using System.Collections.Generic;
using Rally.Core;
using UnityEngine;

namespace Rally.World
{
    /// <summary>
    /// The sign faces, painted once each by <see cref="SignCanvas"/> into shared texture pages (2048², sRGB, mip-mapped,
    /// 8× anisotropic) and kept: a face is painted the first time a plate needs it and every later plate with the same
    /// design (the same sign number, text, speed and size, <see cref="KeyOf"/>) reuses its cell, whichever tile it is in. Cells are shelf-packed; a page
    /// whose faces are all unused is freed when another page is needed. Painting is spread over frames
    /// (<see cref="Pump"/>) in bands of <see cref="BandRows"/> pixel rows, so no frame paints more than its budget and a band: a
    /// direction sign's face was one 30–50 ms step in the editor drives of 2026-11-30. The touched pages are uploaded with their
    /// mip chains once the queue is empty, one page per call (six at once were a 61 ms frame).
    /// </summary>
    public sealed class SignAtlas : IDisposable
    {
        public const int PageSize = 2048, Gutter = 6, MaxPages = 12;   // 12 (owner 2026-12-10: towns filled 6): ~22 MB GPU per page (the editor: + ~22 MB CPU copy), made only when needed
        /// <summary>Face resolution: 0.32 px per mm (a 900 mm warning triangle is 288 px wide).</summary>
        public const float PxPerMm = 0.32f;
        /// <summary>Share of <see cref="PxPerMm"/> the next atlas paints with: 1, or <see cref="PhoneDensity"/> under the phone memory budget
        /// (GameController.PhoneBudget.cs). Set before the world is made.</summary>
        public static float Density = 1f;
        /// <summary>0.16 px per mm: a 900 mm warning triangle is 144 px. A phone's picture is 590 px across its short side (1.5 x), where that sign is 46 px
        /// at 10 m and 115 at 4 m. A quarter of the area of a desktop's faces: central Oslo in one page (22 MB) instead of two at 0.7 (2026-12-27).</summary>
        public const float PhoneDensity = 0.5f;
        readonly float px = PxPerMm * Density;
        /// <summary>Under the phone budget: pages half as high and of 2 bytes a texel (5-6-5, no alpha, which a face has none of), where the chip draws into them: 5.6 MB each instead of 22.4 (2026-12-28: one or two pages of
        /// 22 MB were the largest textures of all, on every phone). A country road needs one small page, a town as many as it fills. Set before the world is made.</summary>
        public static bool Small;
        readonly int pageHeight = Small ? PageSize / 2 : PageSize;
        readonly UnityEngine.Experimental.Rendering.GraphicsFormat pageFormat = UnityEngine.Experimental.Rendering.GraphicsFormat.R8G8B8A8_SRGB;
        /// <summary>The page holds the faces' sRGB values as they are (5-6-5 has no sRGB kind): Rally/Sign turns them into light.</summary>
        readonly bool gamma;
        static readonly int GammaId = Shader.PropertyToID("_FaceGamma"), ToGammaId = Shader.PropertyToID("_ToGamma");

        public sealed class Face
        {
            public string Key;
            public SignDesign Design;
            public int Page = -1;
            public RectInt Cell;
            public bool Painted;
            public int Refs;
            /// <summary>Texture UV of the plate's top-left (mm 0,0) and its size in UV per mm (v decreasing downwards).</summary>
            public Vector2 UvOrigin, UvPerMm;
        }

        sealed class Page
        {
            /// <summary>In the player a render texture (<see cref="cellCopy"/>), else a readable Texture2D.</summary>
            public Texture Texture;
            public Material Material;
            public readonly List<(int y, int h, int x)> Shelves = new List<(int, int, int)>();
            public int Top;
            public bool Dirty;
            public readonly List<Face> Faces = new List<Face>();
        }

        readonly Dictionary<string, Face> faces = new Dictionary<string, Face>();
        readonly List<Page> pages = new List<Page>();
        readonly Queue<Face> toPaint = new Queue<Face>();
        /// <summary>Pixel rows painted per step: the face's painter runs once per band, clipped to it (SignCanvas.ClipRows).</summary>
        public const int BandRows = 8;
        /// <summary>The face being painted band by band, its canvas and the next row; null when none.</summary>
        Face painting;
        SignCanvas canvas;
        int paintRow;
        readonly Shader shader;
        /// <summary>In the player: draws a painted face into its cell of a page that lives on the graphics side only (2026-12-27: the readable pages
        /// kept 21 MB each in the web heap beside the 21 MB of the texture, and every new face sent its whole page up again). Null in the editor,
        /// where the tests and the sheets read the pages.</summary>
        readonly Material cellCopy;
        static readonly int CellId = Shader.PropertyToID("_Cell");
        public int Painted { get; private set; }
        public double PaintMs { get; private set; }
        public int PageCount { get { int n = 0; foreach (var p in pages) if (p != null) n++; return n; } }
        public int FaceCount => faces.Count;
        /// <summary>For the log: the pages' size, kind and MB with their mips, and how much of them the faces take.</summary>
        public string PagesText
        {
            get
            {
                long used = 0; foreach (var p in pages) if (p != null) foreach (var f in p.Faces) used += f.Cell.width * f.Cell.height;
                int n = PageCount; double area = n * (double)PageSize * pageHeight;
                return FormattableString.Invariant($"{PageSize}x{pageHeight} {(gamma ? "565" : "RGBA8")}, {area * (gamma ? 2 : 4) * 4 / 3 / 1e6:0.0} MB, {(n == 0 ? 0 : 100 * used / area):0} % full");
            }
        }
        public int Pending => toPaint.Count + (painting != null ? 1 : 0);
        /// <summary>Every face painted and every page uploaded: the faces show right on a mesh built now.</summary>
        public bool Settled { get { if (Pending > 0) return false; foreach (var p in pages) if (p != null && p.Dirty) return false; return true; } }

        public SignAtlas(Shader shader)
        {
            this.shader = shader;
            var copy = Application.isEditor ? null : Resources.Load<Shader>("Signs/SignCell");
            if (copy != null && copy.isSupported) cellCopy = new Material(copy) { name = "SignCell" };
            if (cellCopy == null || !Small) return;
            const UnityEngine.Experimental.Rendering.GraphicsFormatUsage use = UnityEngine.Experimental.Rendering.GraphicsFormatUsage.Render | UnityEngine.Experimental.Rendering.GraphicsFormatUsage.Linear;
            foreach (var f in new[] { UnityEngine.Experimental.Rendering.GraphicsFormat.B5G6R5_UNormPack16, UnityEngine.Experimental.Rendering.GraphicsFormat.R5G6B5_UNormPack16 })
                if (SystemInfo.IsFormatSupported(f, use)) { pageFormat = f; gamma = true; cellCopy.SetFloat(ToGammaId, 1f); break; }
        }

        /// <summary>
        /// The cell key of a design: its key and its size. The plate maps its millimetres onto the cell at
        /// <see cref="PxPerMm"/>, so one sign in Liten, Middels and Stor needs three cells (sharing one drew a larger plate
        /// across its neighbours' faces and a smaller one with a crop).
        /// </summary>
        public static string KeyOf(SignDesign d) => FormattableString.Invariant($"{d.Key}@{d.WidthMm:0.#}x{d.HeightMm:0.#}");

        /// <summary>The face for a design (cached by key), one reference more; null when every page is full of used faces.</summary>
        public Face Acquire(SignDesign design)
        {
            var key = KeyOf(design);
            if (!faces.TryGetValue(key, out var f))
            {
                f = new Face { Key = key, Design = design };
                if (!Allocate(f)) return null;
                faces[key] = f;
                toPaint.Enqueue(f);
            }
            f.Refs++;
            return f;
        }

        public void Release(Face f) { if (f != null && f.Refs > 0) f.Refs--; }

        public Material MaterialOf(int page) => page >= 0 && page < pages.Count ? pages[page]?.Material : null;

        bool Allocate(Face f)
        {
            int w = Mathf.CeilToInt(f.Design.WidthMm * px) + 2 * Gutter, h = Mathf.CeilToInt(f.Design.HeightMm * px) + 2 * Gutter;
            w = Mathf.Min(w, PageSize); h = Mathf.Min(h, pageHeight);
            for (int i = 0; i < pages.Count; i++) if (pages[i] != null && Pack(pages[i], i, f, w, h)) return true;
            // A page whose faces nobody uses any more makes room before a new page is made.
            for (int i = 0; i < pages.Count; i++)
                if (pages[i] != null && pages[i].Faces.TrueForAll(x => x.Refs == 0)) { FreePage(i); break; }
            int slot = pages.IndexOf(null);
            if (slot < 0)
            {
                if (pages.Count >= MaxPages * PageSize / pageHeight) { RallyLog.Warn($"signs: atlas full ({pages.Count} pages in use), {f.Key} not drawn"); return false; }
                pages.Add(null); slot = pages.Count - 1;
            }
            pages[slot] = NewPage();
            return Pack(pages[slot], slot, f, w, h);
        }

        Page NewPage()
        {
            if (cellCopy != null)
            {
                var rt = new RenderTexture(new RenderTextureDescriptor(PageSize, pageHeight, pageFormat, 0) { useMipMap = true, autoGenerateMips = false })
                {
                    name = "SignAtlas", anisoLevel = 8, filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp,
                };
                rt.Create();
                var was = RenderTexture.active;
                RenderTexture.active = rt; GL.Clear(false, true, gamma ? new Color32(200, 200, 200, 255) : ((Color)new Color32(200, 200, 200, 255)).linear); RenderTexture.active = was;
                return new Page { Texture = rt, Material = PageMaterial(rt), Dirty = true };
            }
            var tex = new Texture2D(PageSize, pageHeight, TextureFormat.RGBA32, true, false)
            {
                name = "SignAtlas", anisoLevel = 8, filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp,
            };
            // Grey where no face is: one row filled, then copied into the rest in doubling blocks, in place (a 16 MB managed array
            // and SetPixels32 per page were ~50 ms each; a town's first tile made six pages in one 834 ms frame, 2026-11-30).
            var texels = tex.GetPixelData<Color32>(0);
            for (int i = 0; i < PageSize; i++) texels[i] = new Color32(200, 200, 200, 255);
            for (int done = PageSize; done < texels.Length; done *= 2) Unity.Collections.NativeArray<Color32>.Copy(texels, 0, texels, done, System.Math.Min(done, texels.Length - done));
            return new Page { Texture = tex, Material = PageMaterial(tex), Dirty = true };
        }

        Material PageMaterial(Texture tex)
        {
            if (shader == null) return null;
            var mat = new Material(shader) { name = "SignPlates" };
            mat.SetTexture("_BaseMap", tex);
            mat.SetFloat(GammaId, gamma ? 1f : 0f);
            return mat;
        }

        void FreePage(int i)
        {
            var p = pages[i];
            foreach (var f in p.Faces) faces.Remove(f.Key);
            RallyObjects.Destroy(p.Texture);
            if (p.Material != null) RallyObjects.Destroy(p.Material);
            pages[i] = null;
        }

        bool Pack(Page p, int index, Face f, int w, int h)
        {
            for (int s = 0; s < p.Shelves.Count; s++)
            {
                var (y, sh, x) = p.Shelves[s];
                if (h <= sh && h >= sh * 0.6f && x + w <= PageSize)
                {
                    p.Shelves[s] = (y, sh, x + w);
                    Place(p, index, f, x, y, w, h);
                    return true;
                }
            }
            if (p.Top + h > pageHeight) return false;
            p.Shelves.Add((p.Top, h, w));
            Place(p, index, f, 0, p.Top, w, h);
            p.Top += h;
            return true;
        }

        void Place(Page p, int index, Face f, int x, int y, int w, int h)
        {
            f.Page = index;
            f.Cell = new RectInt(x, y, w, h);
            // canvas row 0 (plate top) is written to the cell's top row: v(mm y) = (top − Gutter − y·px) / size
            f.UvOrigin = new Vector2((x + Gutter) / (float)PageSize, (y + h - Gutter) / (float)pageHeight);
            f.UvPerMm = new Vector2(px / PageSize, -px / pageHeight);
            p.Faces.Add(f);
        }

        /// <summary>Paints queued faces band by band until <paramref name="budgetMs"/> is spent (at least one band); with none left, uploads a page it touched.</summary>
        public void Pump(double budgetMs)
        {
            if (painting == null && toPaint.Count == 0) { UploadOne(); return; }
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (painting != null || toPaint.Count > 0)
            {
                if (painting == null)
                {
                    var f = toPaint.Dequeue();
                    if (!Live(f)) continue;
                    painting = f; paintRow = 0;
                    canvas = new SignCanvas(f.Design.WidthMm, f.Design.HeightMm, px, Gutter);
                }
                if (!Live(painting)) { painting = null; canvas = null; continue; }   // its page was freed meanwhile
                PaintBand();
                if (watch.Elapsed.TotalMilliseconds > budgetMs) break;
            }
            PaintMs += watch.Elapsed.TotalMilliseconds;
        }

        bool Live(Face f) => f.Page >= 0 && f.Page < pages.Count && pages[f.Page] != null && faces.TryGetValue(f.Key, out var cur) && cur == f;

        /// <summary>Paints every queued face now (tests, the preview tool).</summary>
        public void PaintAll() { while (!Settled) Pump(1e9); }

        /// <summary>The next <see cref="BandRows"/> rows of the face in hand; at its last row the face goes into its cell.</summary>
        void PaintBand()
        {
            var f = painting;
            var c = canvas;
            c.ClipRows(paintRow, paintRow + BandRows);
            paintRow += BandRows;
            bool failed = false;
            try { f.Design.Paint?.Invoke(c); }
            catch (Exception e) { RallyLog.Warn($"signs: painting {f.Key} failed: {e.Message}"); failed = true; }
            if (paintRow < c.Height && !failed) return;
            painting = null; canvas = null;
            Store(f, c);
        }

        void Store(Face f, SignCanvas c)
        {
            var page = pages[f.Page];
            int w = Mathf.Min(c.Width, f.Cell.width), h = Mathf.Min(c.Height, f.Cell.height);
            var pixels = new Unity.Collections.NativeArray<Color32>(f.Cell.width * f.Cell.height, Unity.Collections.Allocator.Temp);
            for (int row = 0; row < h; row++)
            {
                int dst = (f.Cell.height - 1 - row) * f.Cell.width;
                for (int col = 0; col < w; col++)
                {
                    var v = c.Pixels[row * c.Width + col];
                    pixels[dst + col] = new Color32((byte)(Mathf.Clamp01(v.r) * 255f + 0.5f), (byte)(Mathf.Clamp01(v.g) * 255f + 0.5f), (byte)(Mathf.Clamp01(v.b) * 255f + 0.5f), 255);
                }
            }
            if (page.Texture is Texture2D tex) tex.SetPixels32(f.Cell.x, f.Cell.y, f.Cell.width, f.Cell.height, pixels.ToArray());
            else
            {
                var face = new Texture2D(f.Cell.width, f.Cell.height, TextureFormat.RGBA32, false, false) { filterMode = FilterMode.Point };
                face.SetPixelData(pixels, 0);
                face.Apply(false, true);
                cellCopy.SetVector(CellId, new Vector4(f.Cell.x, f.Cell.y, f.Cell.width, f.Cell.height));
                Graphics.Blit(face, (RenderTexture)page.Texture, cellCopy);
                RallyObjects.Destroy(face);
            }
            pixels.Dispose();
            page.Dirty = true;
            f.Painted = true;
            Painted++;
        }

        /// <summary>One page with new faces up with its mip chain (one upload per batch of faces, not per face).</summary>
        void UploadOne()
        {
            foreach (var p in pages)
                if (p != null && p.Dirty) { long t0 = FrameProbe.Start(); if (p.Texture is Texture2D t) t.Apply(true, false); else ((RenderTexture)p.Texture).GenerateMips(); p.Dirty = false; FrameProbe.Stop(".signs.upload", t0); return; }
        }

        /// <summary>The page texture (tests, the preview tool).</summary>
        public Texture2D TextureOf(int page) => page >= 0 && page < pages.Count ? pages[page]?.Texture as Texture2D : null;

        public void Dispose()
        {
            for (int i = 0; i < pages.Count; i++) if (pages[i] != null) FreePage(i);
            pages.Clear(); faces.Clear(); toPaint.Clear();
            if (cellCopy != null) RallyObjects.Destroy(cellCopy);
            painting = null; canvas = null;
        }
    }
}
