using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Rally.Tests.World
{
    /// <summary>
    /// Every design of <see cref="SignCatalog.Samples"/> in every size: the plate is cut to the shape its face is painted
    /// for, and the mesh maps the face from its own atlas cell at the right scale (no neighbour's face, no crop).
    /// </summary>
    public class SignPlateShapeTests
    {
        static readonly SignSize[] Sizes = { SignSize.Small, SignSize.Medium, SignSize.Large };

        static SignPlate Plate((string code, string text, string label) s, SignSize size)
            => new SignPlate { Id = 1, Code = s.code, Number = NvdbSource.SignNumber(s.code), Text = s.text, Label = s.label, Size = size };

        /// <summary>The plate shape the Norwegian sign has (skiltnormalen N300).</summary>
        static PlateShape Expected(string code)
        {
            int n = int.Parse(code.Split('.')[0].TrimStart('U').TrimEnd('V', 'H', 'E', 'M', 'R'));
            if ((n >= 100 && n < 200) || n == 210) return PlateShape.TriangleUp;
            if (n == 202) return PlateShape.TriangleDown;
            if (n == 204) return PlateShape.Octagon;
            if (n == 206 || n == 208) return PlateShape.Diamond;
            if (n == 366 || n == 368 || n == 376 || n == 378) return PlateShape.Rect;
            if ((n >= 300 && n < 400) || n == 402 || n == 404 || n == 406) return PlateShape.Disc;
            if (n == 570 && code.StartsWith("570.2")) return code.EndsWith("V") ? PlateShape.ArrowLeft : PlateShape.ArrowRight;
            if (n == 713) return code.StartsWith("713.V") ? PlateShape.ArrowLeft : PlateShape.ArrowRight;
            return PlateShape.Rect;
        }

        /// <summary>
        /// Plates whose face has no border of one colour and thickness all round: the obstacle and tunnel markers' stripes run to the
        /// edge; 302 and the green road-number shield are one field with a symbol or number in it.
        /// </summary>
        static readonly HashSet<string> NoUniformBorder = new HashSet<string> { "906V", "906H", "906VH", "914V", "914H", "302", "723.11" };

        [Test]
        public void EveryDesignIsCutToTheShapeOfItsFace()
        {
            var fails = new List<string>();
            foreach (var s in SignCatalog.Samples)
            {
                var medium = SignCatalog.For(Plate(s, SignSize.Medium), 40);
                Assert.IsNotNull(medium, $"{s.code}: a sample must have a design");
                foreach (var size in Sizes)
                {
                    var d = SignCatalog.For(Plate(s, size), 40);
                    string id = $"{s.code} {size}";
                    if (d.Shape != Expected(s.code)) fails.Add($"{id}: plate {d.Shape}, sign {Expected(s.code)}");
                    if (d.Shape == PlateShape.Disc || d.Shape == PlateShape.Octagon || d.Shape == PlateShape.Diamond)
                        if (math.abs(d.WidthMm - d.HeightMm) > 0.5f) fails.Add($"{id}: {d.Shape} {d.WidthMm}×{d.HeightMm} not square");
                    if (d.Shape == PlateShape.TriangleUp || d.Shape == PlateShape.TriangleDown)
                        if (math.abs(d.HeightMm - d.WidthMm * 0.866f) > 1f) fails.Add($"{id}: triangle {d.WidthMm}×{d.HeightMm} not equilateral");
                    // the face is painted for this outline: a band just inside the plate edge is one colour all round
                    if (size != SignSize.Medium || NoUniformBorder.Contains(s.code)) continue;
                    var misfit = FaceFitsPlate(d);
                    if (misfit != null) fails.Add($"{id}: the face does not fit its {d.Shape} plate: {misfit}");
                }
            }
            Assert.IsEmpty(fails, string.Join("\n", fails));
        }

        /// <summary>
        /// Whether the painted face fits the plate outline: 200 points evenly along the outline, 0.6 % in (at least 2 mm), all
        /// have the face's border colour, and the border is as thick all round (the distance in along the edge's normal to
        /// the first other colour). A face painted for another outline has its border colour at the edge too (the painters
        /// fill their box with it), but its border gets thick where the plate reaches past the face's own outline.
        /// </summary>
        static string FaceFitsPlate(SignDesign d)
        {
            var c = new SignCanvas(d.WidthMm, d.HeightMm, 1.5f, 0);
            d.Paint(c);
            Color At(float2 p) => c.Pixels[math.clamp((int)(p.y * c.PxPerMm), 0, c.Height - 1) * c.Width + math.clamp((int)(p.x * c.PxPerMm), 0, c.Width - 1)];
            float inset = math.max(2f, math.min(d.WidthMm, d.HeightMm) * 0.006f), reach = math.min(d.WidthMm, d.HeightMm) * 0.45f;
            var band = SignCanvas.Inset(d.Outline(), inset);
            float area = 0;
            for (int i = 0; i < band.Count; i++) { var a = band[i]; var b = band[(i + 1) % band.Count]; area += a.x * b.y - b.x * a.y; }
            float perimeter = 0;
            for (int i = 0; i < band.Count; i++) perimeter += math.distance(band[i], band[(i + 1) % band.Count]);
            // thickness only on the straight edges (and a disc's equal segments), not across a rounded corner's short arcs
            float longest = 0;
            for (int i = 0; i < band.Count; i++) longest = math.max(longest, math.distance(band[i], band[(i + 1) % band.Count]));
            var points = new List<(Color col, float thick)>();
            float along = 0, step = perimeter / 200f, next = step / 2;
            for (int i = 0; i < band.Count; i++)
            {
                var a = band[i]; var b = band[(i + 1) % band.Count];
                float len = math.distance(a, b);
                if (len < 1e-4f) continue;
                var dir = (b - a) / len;
                var inward = area > 0 ? new float2(-dir.y, dir.x) : new float2(dir.y, -dir.x);
                for (; next < along + len; next += step)
                {
                    var p = math.lerp(a, b, (next - along) / len);
                    var col = At(p);
                    // the border's thickness: in along the normal and 40° to each side (projected on the normal), the
                    // shortest; a ray along the normal near an acute corner runs along the other edge's border
                    float border = -1;
                    if (len >= longest * 0.25f)
                    {
                        border = float.MaxValue;
                        foreach (var ang in new[] { 0f, 0.7f, -0.7f })
                        {
                            var ray = new float2(inward.x * math.cos(ang) - inward.y * math.sin(ang), inward.x * math.sin(ang) + inward.y * math.cos(ang));
                            float t = 0;
                            while (t < reach && Close(At(p + ray * t), col)) t += 1f;
                            border = math.min(border, t * math.cos(ang) + inset);
                        }
                    }
                    points.Add((col, border));
                }
                along += len;
            }
            Color mode = points[0].col; int best = 0;
            foreach (var m in points)
            {
                int same = 0;
                foreach (var q in points) if (Close(m.col, q.col)) same++;
                if (same > best) { best = same; mode = m.col; }
            }
            if (best < points.Count * 0.9f) return $"only {best * 100 / points.Count} % of the edge is one colour ({mode})";
            var thick = new List<float>();
            foreach (var q in points) if (q.thick >= 0 && Close(q.col, mode)) thick.Add(q.thick);
            thick.Sort();
            float median = thick[thick.Count / 2];
            int odd = 0;
            foreach (var t in thick) if (math.abs(t - median) > math.max(4f, median * 0.5f)) odd++;
            return odd > thick.Count * 0.12f ? $"the border ({mode}) is {thick[thick.Count / 10]:0}–{thick[thick.Count * 9 / 10]:0} mm thick around the edge (median {median:0})" : null;
        }

        [Test]
        public void TheEdgeBandCheckSeesAFaceOnTheWrongPlate()
        {
            var diamond = SignCatalog.For(new SignPlate { Id = 1, Code = "206", Number = "206" });
            var onDisc = new SignDesign { Key = "x", Shape = PlateShape.Disc, WidthMm = 700, HeightMm = 700, Paint = diamond.Paint };
            Assert.IsNull(FaceFitsPlate(diamond));
            Assert.IsNotNull(FaceFitsPlate(onDisc), "a diamond face on a round plate");
            var speed = SignCatalog.For(new SignPlate { Id = 1, Code = "362.50", Number = "362.50" });
            Assert.IsNotNull(FaceFitsPlate(new SignDesign { Key = "y", Shape = PlateShape.Rect, WidthMm = 700, HeightMm = 700, Paint = speed.Paint }), "a round face on a square plate");
            var zone = SignCatalog.For(new SignPlate { Id = 1, Code = "366", Number = "366", Text = "50" });
            Assert.IsNotNull(FaceFitsPlate(new SignDesign { Key = "z", Shape = PlateShape.Disc, WidthMm = zone.WidthMm, HeightMm = zone.WidthMm, Paint = zone.Paint }), "a rectangular face on a round plate");
        }

        static bool Close(Color a, Color b) => math.abs(a.r - b.r) + math.abs(a.g - b.g) + math.abs(a.b - b.b) < 0.15f;

        [TestCase(1f)]
        [TestCase(SignAtlas.PhoneDensity)]
        public void EveryPlateMapsItsOwnAtlasCellAtItsSize(float density)
        {
            SignAtlas.Density = density;
            using var atlas = new SignAtlas(null);
            SignAtlas.Density = 1f;   // read when an atlas is made
            float pxPerMm = SignAtlas.PxPerMm * density;
            // Liten first: the order in which a shared cell drew the larger plates across their neighbours (Hitra, 2026-11-23)
            var items = new List<(string id, SignDesign d, SignAtlas.Face f)>();
            foreach (var size in Sizes)
                foreach (var s in SignCatalog.Samples)
                {
                    var d = SignCatalog.For(Plate(s, size), 40);
                    items.Add(($"{s.code} {size} ({d.Key})", d, atlas.Acquire(d)));
                }
            atlas.PaintAll();
            var fails = new List<string>();
            const int P = SignAtlas.PageSize;
            foreach (var (id, d, f) in items)
            {
                Assert.IsNotNull(f, id);
                var post = new SignPost { Id = 1, Position = new Utm33(0, 0) };
                post.Plates.Add(new PostPlate { Plate = new SignPlate { Id = 1 }, Design = d, Face = new double2(0, -1) });
                var mesh = SignMesh.Build(new List<SignPost> { post }, new Utm33(0, 0), _ => 0f, _ => f, new List<int>());
                var v = mesh.vertices; var uv = mesh.uv; var col = mesh.colors; var nrm = mesh.normals;
                float x0 = float.MaxValue, x1 = float.MinValue, y0 = float.MaxValue, y1 = float.MinValue;
                float u0 = float.MaxValue, u1 = float.MinValue, v0 = float.MaxValue, v1 = float.MinValue;
                for (int i = 0; i < v.Length; i++)
                {
                    if (col[i].a < 0.5f || nrm[i].z > -0.9f) continue;   // the face: atlas texels, facing the reader (south)
                    x0 = math.min(x0, v[i].x); x1 = math.max(x1, v[i].x); y0 = math.min(y0, v[i].y); y1 = math.max(y1, v[i].y);
                    u0 = math.min(u0, uv[i].x * P); u1 = math.max(u1, uv[i].x * P); v0 = math.min(v0, uv[i].y * P); v1 = math.max(v1, uv[i].y * P);
                }
                Object.DestroyImmediate(mesh);
                var cell = f.Cell;
                if (u0 < cell.x + SignAtlas.Gutter - 0.5f || u1 > cell.xMax + 0.5f || v0 < cell.y - 0.5f || v1 > cell.yMax - SignAtlas.Gutter + 0.5f)
                    fails.Add($"{id}: face UV {u0:0},{v0:0}–{u1:0},{v1:0} px leaves its cell {cell}");
                // the face's texels per mm are the painter's in both directions: the aspect is kept
                float sx = (u1 - u0) / ((x1 - x0) * 1000f), sy = (v1 - v0) / ((y1 - y0) * 1000f);
                if (math.abs(sx - pxPerMm) > 0.003f || math.abs(sy - pxPerMm) > 0.003f)
                    fails.Add($"{id}: {sx:0.000} × {sy:0.000} px per mm on the plate, painted at {pxPerMm}");
                if (math.abs(f.Design.WidthMm - d.WidthMm) > 0.5f || math.abs(f.Design.HeightMm - d.HeightMm) > 0.5f)
                    fails.Add($"{id}: {d.WidthMm:0}×{d.HeightMm:0} mm plate on a cell painted for {f.Design.WidthMm:0}×{f.Design.HeightMm:0} mm");
            }
            Assert.IsEmpty(fails, $"{fails.Count} of {items.Count} plates:\n" + string.Join("\n", fails));
        }
    }
}
