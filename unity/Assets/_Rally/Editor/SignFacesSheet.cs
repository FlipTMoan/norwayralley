using System;
using System.Collections.Generic;
using System.IO;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using UnityEditor;
using UnityEngine;

namespace Rally.Editor
{
    /// <summary>
    /// A contact sheet of the sign faces (World/Signs/SignCatalog) as a PNG, to check the designs by eye:
    /// menu Rally/Sign faces sheet, or batchmode
    /// <c>-executeMethod Rally.Editor.SignFacesSheet.Run -signSheet out.png</c> (works with -nographics: CPU only).
    /// <c>-executeMethod Rally.Editor.SignFacesSheet.Survey -signSurvey DIR</c>: every NVDB sign plate (type 96) in the editor's
    /// GeoCache through <see cref="SignCatalog"/>: DIR/plates.tsv (one line per plate: code, label, text, position, design key
    /// or empty) and DIR/faces/*.png, the face of each distinct design key (at most <see cref="SurveyFacesPerCode"/> per code),
    /// for a contact sheet against the official designs.
    /// <c>-executeMethod Rally.Editor.SignFacesSheet.Plates -signSheet out.png</c>: every sample of the catalog in Liten, Middels
    /// and Stor (one row block each), painted into one <see cref="SignAtlas"/> as the game does and drawn as the game draws it:
    /// <see cref="SignMesh"/> builds the plate, its face triangles are rasterised with the mesh's UVs from the atlas page
    /// (grey = outside every painted face). out.txt lists each plate's UV rectangle against its atlas cell.
    /// </summary>
    public static class SignFacesSheet
    {
        [MenuItem("Rally/Sign faces sheet")]
        public static void Menu() => Write(Path.Combine(Application.dataPath, "../Logs/sign-faces.png"));

        public static void Run()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-signSheet");
            Write(i >= 0 && i + 1 < args.Length ? args[i + 1] : Path.Combine(Application.dataPath, "../Logs/sign-faces.png"));
        }

        public const int SurveyFacesPerCode = 4;

        public static void Survey()
        {
            var args = Environment.GetCommandLineArgs();
            int ai = Array.IndexOf(args, "-signSurvey");
            string dir = ai >= 0 && ai + 1 < args.Length ? args[ai + 1] : Path.Combine(Application.dataPath, "../Logs/sign-survey");
            Directory.CreateDirectory(Path.Combine(dir, "faces"));
            string root = Path.Combine(Application.persistentDataPath, "rally-cache");
            var plates = new Dictionary<long, SignPlate>();
            int pages = 0;
            foreach (var meta in Directory.EnumerateFiles(root, "*.meta"))
            {
                string url;
                using (var r = new StreamReader(meta)) url = r.ReadLine();
                if (url == null || !url.Contains("/vegobjekter/96?")) continue;
                var bin = Path.ChangeExtension(meta, ".bin");
                if (!File.Exists(bin)) continue;
                var data = Json.ParseObject(File.ReadAllText(bin));
                var batch = data?.Arr("objekter");
                if (batch == null) continue;
                pages++;
                foreach (var o in batch)
                    if (o is Dictionary<string, object> d) { var p = NvdbSource.ParseSignPlate(d); if (p != null) plates[p.Id] = p; }
            }
            var tsv = new System.Text.StringBuilder("id\tcode\tlabel\ttext\te\tn\tz\tsize\tkey\tw\th\n");
            var perCode = new Dictionary<string, HashSet<string>>();
            int painted = 0;
            string Tsv(string v) => (v ?? "").Replace('\t', ' ').Replace('\n', ' ');
            foreach (var p in plates.Values)
            {
                var d = SignCatalog.For(p);
                var code = p.Code ?? p.Number ?? "";
                tsv.Append($"{p.Id}\t{Tsv(code)}\t{Tsv(p.Label)}\t{Tsv(p.Text)}\t{p.Position.E:0.00}\t{p.Position.N:0.00}\t{p.Height:0.00}\t{p.Size}\t{Tsv(d?.Key)}\t{d?.WidthMm:0}\t{d?.HeightMm:0}\n");
                if (d == null) continue;
                if (!perCode.TryGetValue(code, out var keys)) perCode[code] = keys = new HashSet<string>();
                if (keys.Count >= SurveyFacesPerCode || !keys.Add(d.Key)) continue;
                var file = Path.Combine(dir, "faces", Safe(code) + "__" + keys.Count + ".png");
                File.WriteAllBytes(file, FacePng(d, 0.25f));
                File.WriteAllText(Path.ChangeExtension(file, ".txt"), d.Key + "\n" + (p.Text ?? ""));
                painted++;
            }
            File.WriteAllText(Path.Combine(dir, "plates.tsv"), tsv.ToString());
            Debug.Log($"sign survey: {plates.Count} plates from {pages} cached NVDB pages, {painted} faces → {dir}");
        }

        static string Safe(string s) { var b = new System.Text.StringBuilder(); foreach (var ch in s) b.Append(char.IsLetterOrDigit(ch) || ch == '.' ? ch : '_'); return b.ToString(); }

        /// <summary>One face as a PNG, cut to its outline (transparent outside), at <paramref name="px"/> pixels per mm.</summary>
        public static byte[] FacePng(SignDesign d, float px)
        {
            var c = new SignCanvas(d.WidthMm, d.HeightMm, px, 0);
            d.Paint(c);
            var outline = d.Outline().ToArray();
            var tex = new Texture2D(c.Width, c.Height, TextureFormat.RGBA32, false);
            var pix = new Color[c.Width * c.Height];
            for (int row = 0; row < c.Height; row++)
                for (int col = 0; col < c.Width; col++)
                {
                    var mm = new Unity.Mathematics.float2((col + 0.5f) / px, (row + 0.5f) / px);
                    float cov = Mathf.Clamp01(0.5f - SignCanvas.PolygonDistance(outline, mm) * px);
                    var v = c.Pixels[row * c.Width + col]; v.a *= cov;
                    pix[(c.Height - 1 - row) * c.Width + col] = v;
                }
            tex.SetPixels(pix);
            tex.Apply(false);
            var png = tex.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(tex);
            return png;
        }

        static SignPlate SamplePlate(string code, string text, string label, SignSize size)
            => new SignPlate { Id = 1, Code = code, Number = NvdbSource.SignNumber(code), Text = text, Label = label, Size = size };

        public static void Plates()
        {
            var args = Environment.GetCommandLineArgs();
            int ai = Array.IndexOf(args, "-signSheet");
            string path = ai >= 0 && ai + 1 < args.Length ? args[ai + 1] : Path.Combine(Application.dataPath, "../Logs/sign-plates.png");
            using var atlas = new SignAtlas(null);
            var items = new List<(SignDesign d, SignAtlas.Face f, SignSize size)>();
            foreach (var size in new[] { SignSize.Small, SignSize.Medium, SignSize.Large })
                foreach (var (code, text, label) in SignCatalog.Samples)
                {
                    var d = SignCatalog.For(SamplePlate(code, text, label, size), 40);
                    if (d != null) items.Add((d, atlas.Acquire(d), size));
                }
            atlas.PaintAll();
            const float pxPerM = SignAtlas.PxPerMm * 1000f;
            const int width = 3600, pad = 10;
            var cells = new List<(Color[] px, int w, int h, SignSize size)>();
            var report = new System.Text.StringBuilder("size\tkey\tshape\tw_mm\th_mm\tpage\tcell(x,y,w,h)\tuv_px(x0,y0,x1,y1)\tinside\tpx_per_mm(x,y)\n");
            foreach (var (d, f, size) in items)
            {
                var post = new SignPost { Id = 1, Position = new Utm33(0, 0) };
                post.Plates.Add(new PostPlate { Plate = new SignPlate { Id = 1 }, Design = d, Face = new Unity.Mathematics.double2(0, -1) });
                var mesh = SignMesh.Build(new List<SignPost> { post }, new Utm33(0, 0), _ => 0f, _ => f, new List<int>());
                var v = mesh.vertices; var uv = mesh.uv; var col = mesh.colors; var nrm = mesh.normals;
                var tris = new List<int>();
                for (int sm = 0; sm < mesh.subMeshCount; sm++)
                {
                    var t = mesh.GetTriangles(sm);
                    for (int i = 0; i < t.Length; i += 3)
                        if (col[t[i]].a > 0.5f && col[t[i + 1]].a > 0.5f && col[t[i + 2]].a > 0.5f && nrm[t[i]].z < -0.9f) { tris.Add(t[i]); tris.Add(t[i + 1]); tris.Add(t[i + 2]); }
                }
                float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
                float u0 = float.MaxValue, v0 = float.MaxValue, u1 = float.MinValue, v1 = float.MinValue;
                foreach (var i in tris)
                {
                    x0 = Mathf.Min(x0, v[i].x); x1 = Mathf.Max(x1, v[i].x); y0 = Mathf.Min(y0, v[i].y); y1 = Mathf.Max(y1, v[i].y);
                    u0 = Mathf.Min(u0, uv[i].x); u1 = Mathf.Max(u1, uv[i].x); v0 = Mathf.Min(v0, uv[i].y); v1 = Mathf.Max(v1, uv[i].y);
                }
                int w = Mathf.CeilToInt((x1 - x0) * pxPerM), h = Mathf.CeilToInt((y1 - y0) * pxPerM);
                var px = new Color[w * h];
                var bg = new Color(0.35f, 0.43f, 0.37f);
                for (int k = 0; k < px.Length; k++) px[k] = bg;
                var tex = atlas.TextureOf(f.Page);
                for (int k = 0; k < tris.Count; k += 3)
                {
                    Vector3 a = v[tris[k]], b = v[tris[k + 1]], c = v[tris[k + 2]];
                    float area = (b.x - a.x) * (c.y - a.y) - (c.x - a.x) * (b.y - a.y);
                    if (Mathf.Abs(area) < 1e-12f) continue;
                    for (int row = 0; row < h; row++)
                        for (int cx = 0; cx < w; cx++)
                        {
                            float x = x0 + (cx + 0.5f) / pxPerM, y = y1 - (row + 0.5f) / pxPerM;
                            float wa = ((b.x - x) * (c.y - y) - (c.x - x) * (b.y - y)) / area, wb = ((c.x - x) * (a.y - y) - (a.x - x) * (c.y - y)) / area, wc = 1 - wa - wb;
                            if (wa < 0 || wb < 0 || wc < 0) continue;
                            var q = uv[tris[k]] * wa + uv[tris[k + 1]] * wb + uv[tris[k + 2]] * wc;
                            px[(h - 1 - row) * w + cx] = tex.GetPixelBilinear(q.x, q.y);
                        }
                }
                cells.Add((px, w, h, size));
                int P = SignAtlas.PageSize;
                var cell = f.Cell;
                bool inside = u0 * P >= cell.x - 0.5f && u1 * P <= cell.xMax + 0.5f && v0 * P >= cell.y - 0.5f && v1 * P <= cell.yMax + 0.5f;
                report.Append(FormattableString.Invariant($"{size}\t{d.Key}\t{d.Shape}\t{d.WidthMm:0}\t{d.HeightMm:0}\t{f.Page}\t{cell.x},{cell.y},{cell.width},{cell.height}\t{u0 * P:0.0},{v0 * P:0.0},{u1 * P:0.0},{v1 * P:0.0}\t{(inside ? "yes" : "NO")}\t{(u1 - u0) * P / ((x1 - x0) * 1000):0.000},{(v1 - v0) * P / ((y1 - y0) * 1000):0.000}\n"));
                UnityEngine.Object.DestroyImmediate(mesh);
            }
            // shelf layout, a new block for each size
            var at = new List<(int x, int y)>();
            int cx0 = pad, cy0 = pad, rowH = 0; SignSize last = cells.Count > 0 ? cells[0].size : SignSize.Small;
            foreach (var c in cells)
            {
                if (c.size != last) { cx0 = pad; cy0 += rowH + pad * 6; rowH = 0; last = c.size; }
                if (cx0 + c.w > width - pad) { cx0 = pad; cy0 += rowH + pad; rowH = 0; }
                at.Add((cx0, cy0)); cx0 += c.w + pad; rowH = Mathf.Max(rowH, c.h);
            }
            int height = cy0 + rowH + pad;
            var sheet = new Texture2D(width, height, TextureFormat.RGBA32, false);
            var fill = new Color32[width * height];
            for (int k = 0; k < fill.Length; k++) fill[k] = new Color32(90, 110, 95, 255);
            sheet.SetPixels32(fill);
            for (int i = 0; i < cells.Count; i++) sheet.SetPixels(at[i].x, height - at[i].y - cells[i].h, cells[i].w, cells[i].h, cells[i].px);
            sheet.Apply(false);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            File.WriteAllBytes(path, sheet.EncodeToPNG());
            File.WriteAllText(Path.ChangeExtension(path, ".txt"), report.ToString());
            UnityEngine.Object.DestroyImmediate(sheet);
            Debug.Log($"sign plates sheet: {cells.Count} plates ({atlas.FaceCount} atlas faces in {atlas.PageCount} pages) → {path}");
        }

        static void Write(string path)
        {
            var designs = new List<SignDesign>();
            foreach (var (code, text, label) in SignCatalog.Samples)
            {
                var d = SignCatalog.For(SamplePlate(code, text, label, SignSize.Medium), 40);
                if (d == null) { Debug.LogWarning($"sign sheet: no design for {code}"); continue; }
                designs.Add(d);
            }
            const float px = SignAtlas.PxPerMm;
            const int cell = 320, cols = 8, pad = 12;
            int rows = 0, x = 0;
            var placed = new List<(SignDesign d, SignCanvas c, int x, int y)>();
            var times = new List<string>();
            int rowH = 0, y = pad, cx = pad, width = cols * cell;
            foreach (var d in designs)
            {
                var c = new SignCanvas(d.WidthMm, d.HeightMm, px, 0);
                var watch = System.Diagnostics.Stopwatch.StartNew();
                d.Paint(c);
                times.Add($"{d.Key} {watch.Elapsed.TotalMilliseconds:0.0}");
                if (cx + c.Width > width - pad) { cx = pad; y += rowH + pad; rowH = 0; rows++; }
                placed.Add((d, c, cx, y));
                cx += c.Width + pad; rowH = Mathf.Max(rowH, c.Height);
                x++;
            }
            int height = y + rowH + pad;
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
            var bg = new Color32[width * height];
            for (int k = 0; k < bg.Length; k++) bg[k] = new Color32(90, 110, 95, 255);
            tex.SetPixels32(bg);
            foreach (var (d, c, ox, oy) in placed)
            {
                var outline = d.Outline().ToArray();
                for (int row = 0; row < c.Height; row++)
                    for (int col = 0; col < c.Width; col++)
                    {
                        // show the plate as the mesh cuts it: only inside the outline
                        var mm = new Unity.Mathematics.float2((col + 0.5f) / px, (row + 0.5f) / px);
                        float dist = SignCanvas.PolygonDistance(outline, mm) * px;
                        float cov = Mathf.Clamp01(0.5f - dist);
                        if (cov <= 0) continue;
                        int tx = ox + col, ty = height - 1 - (oy + row);
                        var under = tex.GetPixel(tx, ty);
                        tex.SetPixel(tx, ty, Color.Lerp(under, c.Pixels[row * c.Width + col], cov));
                    }
            }
            tex.Apply(false);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Debug.Log($"sign sheet: {placed.Count} faces → {path}; paint ms: {string.Join(", ", times)}");
            UnityEngine.Object.DestroyImmediate(tex);
        }
    }
}
