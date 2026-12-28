using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.Tests.Geo;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Rally.Tests.World
{
    /// <summary>Real road signs: NVDB parsing, the plate text, designs and faces, placement and facing, the mesh, the cache.</summary>
    public class SignTests : NoSyncContext
    {
        static Dictionary<string, object> Obj(string json) => Json.ParseObject(json);

        // ---- parsing -----------------------------------------------------------------------------------------

        [Test]
        public void SkiltplateParsesCodeSizeFacingAndSide()
        {
            var p = NvdbSource.ParseSignPlate(Obj("{\"id\":80234879,\"egenskaper\":["
                + "{\"id\":1894,\"verdi\":\"Trafikk mot metreringsretning\"},{\"id\":5530,\"verdi\":\"906V - Hindermarkering, hinder til venstre\"},"
                + "{\"id\":1970,\"verdi\":\"Liten størrelse\"},{\"id\":1910,\"verdi\":\"N/A\"}],"
                + "\"geometri\":{\"wkt\":\"POINT Z (10176.267 6642408.124 20.218)\"},\"lokasjon\":{\"stedfestinger\":[{\"sideposisjon\":\"VT\"}]}}"));
            Assert.AreEqual("906", p.Number);
            Assert.AreEqual("906V", p.Code);
            Assert.AreEqual(SignSize.Small, p.Size);
            Assert.AreEqual(SignFacing.Against, p.Facing);
            Assert.AreEqual(RoadSide.Left, p.Side);
            Assert.AreEqual("713.H", NvdbSource.CodeOf("713.H - Vanlig vegviser, Høyre"));
            Assert.AreEqual(SignFacing.TowardRoad, NvdbSource.Facing("Parallelt mot veg"));
            Assert.AreEqual(SignFacing.AwayFromRoad, NvdbSource.Facing("Parallelt fra veg"));
            Assert.AreEqual(SignFacing.Both, NvdbSource.Facing("Tosidig"));
            Assert.AreEqual(SignFacing.With, NvdbSource.Facing("Trafikk i metreringsretning"));
            Assert.AreEqual(RoadSide.Unknown, NvdbSource.SideOf("M"));
            Assert.AreEqual(RoadSide.Right, NvdbSource.SideOf("H"));
        }

        [Test]
        public void DirectionTextSplitsIntoLinesWithRoadShields()
        {
            var l = SignText.Parse("@723.15@$520$Sauda 3@31@");
            Assert.AreEqual(1, l.Count);
            Assert.AreEqual("520", l[0].Shield); Assert.AreEqual("723.15", l[0].ShieldCode); Assert.AreEqual("Sauda 3", l[0].Text);
            l = SignText.Parse("@650.40@Fjord & Fjell@610.1@Bunker Oil@31@");
            Assert.AreEqual(2, l.Count);
            Assert.AreEqual("Fjord & Fjell", l[0].Text); Assert.IsNull(l[0].Shield); Assert.AreEqual("Bunker Oil", l[1].Text);
            l = SignText.Parse("@723.15@$520$");
            Assert.AreEqual(1, l.Count); Assert.AreEqual("520", l[0].Shield); Assert.AreEqual("", l[0].Text);
            l = SignText.Parse("Åbødalen @31@");
            Assert.AreEqual("Åbødalen", l[0].Text);
            Assert.AreEqual(0, SignText.Parse("@611@@31@").Count, "pictograms only: nothing to write");
        }

        // ---- designs and faces ----------------------------------------------------------------------------------

        static SignPlate Plate(string code, string text = null, SignSize size = SignSize.Medium)
            => new SignPlate { Id = 1, Code = code, Number = NvdbSource.SignNumber(code), Text = text, Size = size };

        [Test]
        public void CatalogHasTheNorwegianShapesAndSizes()
        {
            var speed = SignCatalog.For(Plate("362.50"));
            Assert.AreEqual(PlateShape.Disc, speed.Shape); Assert.AreEqual(700, speed.WidthMm, 1e-3); Assert.AreEqual("362.50", speed.Key);
            Assert.AreEqual(PlateShape.TriangleUp, SignCatalog.For(Plate("100.1")).Shape);
            Assert.AreEqual(600, SignCatalog.For(Plate("100.1", null, SignSize.Small)).WidthMm, 1e-3);
            Assert.AreEqual(PlateShape.TriangleDown, SignCatalog.For(Plate("202")).Shape);
            Assert.AreEqual(PlateShape.Octagon, SignCatalog.For(Plate("204")).Shape);
            Assert.AreEqual(PlateShape.Diamond, SignCatalog.For(Plate("206")).Shape);
            Assert.AreEqual("366.40", SignCatalog.For(Plate("366"), 40).Key, "the zone sign takes the NVDB speed limit at the plate");
            var dir = SignCatalog.For(Plate("713.V", "@723.15@$520$Sauda 3@31@"));
            Assert.AreEqual(PlateShape.ArrowLeft, dir.Shape);
            Assert.Greater(dir.WidthMm, 900); Assert.Less(dir.HeightMm, 260);
            Assert.IsTrue(SignCatalog.For(Plate("802", "100 m")).Supplementary);
            Assert.AreEqual("906V", SignCatalog.For(Plate("906V")).Key);
            Assert.IsNull(SignCatalog.For(Plate("701.1", "@36@Svandal")), "boards without a design are not drawn");
            Assert.IsNull(SignCatalog.For(Plate("U722.3")));
            Assert.IsNull(SignCatalog.For(Plate("727.1")), "a place-name sign without its name");
        }

        static Color At(SignCanvas c, float xMm, float yMm)
            => c.Pixels[(Mathf.FloorToInt(yMm * c.PxPerMm) + c.Gutter) * c.Width + Mathf.FloorToInt(xMm * c.PxPerMm) + c.Gutter];

        [Test]
        public void NoSliversOfOtherLettersRoundAWord([Values("95", "DIESEL", "St1 Espa", "BOLLELAND")] string text)
        {
            // As a phone paints a station's price sign (0.16 px a mm), squeezed to 200 mm.
            const float px = SignAtlas.PxPerMm * SignAtlas.PhoneDensity;
            var c = new SignCanvas(500, 300, px, 0);
            c.Fill(Color.black);
            float w = c.Text(text, 250, 150, 90, Color.white, true, 200);
            // A squeezed letter's own edge is softer up and down: its distances are taken at the narrow scale, so half a pixel (3.1 mm) becomes that much more. BOLLELAND, squeezed to
            // about 0.27, has an O with 2 % of its colour 14 mm under it: its own edge, inside its own padding, no neighbour.
            float soft = Mathf.Max(12f, 4f + 3.5f * SignCanvas.TextWidth(text, 90) / w);
            int lit = 0;
            for (int y = 0; y < c.Height; y++)
                for (int x = 0; x < c.Width; x++)
                {
                    float mx = (x + 0.5f) / px - 250, my = (y + 0.5f) / px - 150;
                    bool near = Mathf.Abs(mx) < w / 2 + 8 && my > -45 - soft && my < 45 + (text.Contains("p") ? 35 : soft);
                    if (c.Pixels[y * c.Width + x].r > 0.02f) { lit++; Assert.IsTrue(near, $"{text}: a speck at {mx:0},{my:0} mm"); }
                }
            Assert.Greater(lit, 20, "the word itself");
        }

        static Color Paint(SignDesign d, out SignCanvas c) { c = new SignCanvas(d.WidthMm, d.HeightMm, SignAtlas.PxPerMm, SignAtlas.Gutter); d.Paint(c); return default; }

        static bool Near(Color a, Color b, float tol = 0.08f) => Mathf.Abs(a.r - b.r) < tol && Mathf.Abs(a.g - b.g) < tol && Mathf.Abs(a.b - b.b) < tol;

        [Test]
        public void SpeedLimitFaceIsARedRingWithBlackNumerals()
        {
            Paint(SignCatalog.For(Plate("362.80")), out var c);
            Assert.IsTrue(Near(At(c, 350, 20), SignCatalog.Red), "ring at the top");
            Assert.IsTrue(Near(At(c, 350, 140), SignCatalog.White), "white field inside the ring");
            int dark = 0;
            for (int y = 260; y < 440; y += 4) for (int x = 180; x < 520; x += 4) if (At(c, x, y).r < 0.2f) dark++;
            Assert.Greater(dark, 300, "the numerals are drawn (font atlas works)");
            // anti-aliased edge: some pixels between ring and field are neither
            int mixed = 0;
            for (int y = 0; y < c.Height; y++) { var p = c.Pixels[y * c.Width + c.Width / 2]; if (p.g > 0.2f && p.g < 0.8f && p.r > 0.85f) mixed++; }
            Assert.Greater(mixed, 0, "edges are anti-aliased");
        }

        [Test]
        public void WarningFaceIsWhiteWithARedBorderAndTheLettersHaveNorwegianCharacters()
        {
            Paint(SignCatalog.For(Plate("146.1")), out var c);
            Assert.IsTrue(Near(At(c, 450, 760), SignCatalog.Red), "border at the bottom edge");
            Assert.IsTrue(Near(At(c, 450, 300), SignCatalog.White) || At(c, 450, 300).r < 0.2f, "field or pictogram inside");
            var font = SignFont.Shared;
            Assert.IsNotNull(font);
            foreach (var ch in "ÆØÅæøå0123456789") Assert.IsTrue(font.TryGlyph(ch, out _), "glyph " + ch);
        }

        [Test]
        public void AtlasPaintsEachFaceOnceAndSharesIt()
        {
            using var atlas = new SignAtlas(null);
            var a = atlas.Acquire(SignCatalog.For(Plate("362.50")));
            var b = atlas.Acquire(SignCatalog.For(Plate("362.50")));
            var d = atlas.Acquire(SignCatalog.For(Plate("713.H", "Saudasjøen")));
            Assert.AreSame(a, b);
            Assert.AreEqual(2, atlas.Pending);
            atlas.PaintAll();
            Assert.AreEqual(2, atlas.Painted);
            Assert.IsTrue(a.Painted && d.Painted);
            Assert.AreEqual(2, a.Refs);
            var cellA = new RectInt(a.Cell.position, a.Cell.size);
            Assert.IsFalse(cellA.Overlaps(d.Cell) && a.Page == d.Page, "cells do not overlap");
            var tex = atlas.TextureOf(a.Page);
            var centre = tex.GetPixel(a.Cell.x + a.Cell.width / 2, a.Cell.y + a.Cell.height / 2);
            Assert.Greater(centre.r + centre.g + centre.b, 0.5f);
            atlas.Release(a); atlas.Release(b);
            Assert.AreSame(a, atlas.Acquire(SignCatalog.For(Plate("362.50"))), "kept after release, not painted again");
            atlas.PaintAll();
            Assert.AreEqual(2, atlas.Painted);
        }

        [Test]
        public void EveryFacePaintedInBandsOfRowsIsTheSameAsInOnePass()
        {
            int faces = 0;
            foreach (var (code, text, label) in SignCatalog.Samples)
                foreach (var size in new[] { SignSize.Small, SignSize.Medium, SignSize.Large })
                {
                    var p = Plate(code, text, size); p.Label = label;
                    var d = SignCatalog.For(p);
                    if (d == null) continue;
                    Paint(d, out var whole);
                    var banded = new SignCanvas(d.WidthMm, d.HeightMm, SignAtlas.PxPerMm, SignAtlas.Gutter);
                    for (int y = 0; y < banded.Height; y += SignAtlas.BandRows) { banded.ClipRows(y, y + SignAtlas.BandRows); d.Paint(banded); }
                    for (int i = 0; i < whole.Pixels.Length; i++)
                        if (!whole.Pixels[i].Equals(banded.Pixels[i])) Assert.Fail($"{d.Key} {size}: pixel {i % whole.Width},{i / whole.Width} {banded.Pixels[i]} instead of {whole.Pixels[i]}");
                    faces++;
                }
            Assert.Greater(faces, 200);
        }

        [Test]
        public void TheAtlasPaintsAFaceABandAtATimeWithinItsBudget()
        {
            using var atlas = new SignAtlas(null);
            using var once = new SignAtlas(null);
            var design = SignCatalog.For(Plate("713.V", "@30@Drammens-@@badet@790.20@@"));
            var f = atlas.Acquire(design);
            var g = once.Acquire(design);
            once.PaintAll();
            int bands = (f.Cell.height + SignAtlas.BandRows - 1) / SignAtlas.BandRows, pumps = 0;
            while (!f.Painted && pumps < 1000) { atlas.Pump(0); pumps++; }
            Assert.AreEqual(bands, pumps, "one band per call when the budget is spent");
            Assert.AreEqual(0, atlas.Pending);
            var a = atlas.TextureOf(f.Page).GetPixels32();
            var b = once.TextureOf(g.Page).GetPixels32();
            CollectionAssert.AreEqual(b, a, "the same page as painted at once");
        }

        // ---- placement -----------------------------------------------------------------------------------------

        /// <summary>An east–west tertiary road along N = 6 781 000.</summary>
        static RoadGraph EastRoad()
        {
            var g = new RoadGraph();
            var w = new RoadWay { Id = 7 };
            w.Tags["highway"] = "tertiary";
            for (double e = 256000; e <= 258000; e += 50) w.Nodes.Add(new Utm33(e, 6781000));
            var data = new RoadGraphData(); data.Ways.Add(w);
            g.SetTile(new TileKey(TileKind.Coarse, 125, 3311), data, _ => 100f);
            return g;
        }

        static readonly Bounds25833 Tile = new TileKey(TileKind.Coarse, 125, 3311).Bounds;

        [Test]
        public void FaceDirectionFollowsNvdbMeteringOrTheRightHandRule()
        {
            var t = new double2(1, 0);
            // right of the tangent, NVDB right of metering: metering = tangent, "i metreringsretning" faces against it
            Assert.AreEqual(new double2(-1, 0), SignPlacement.FaceDirection(SignFacing.With, RoadSide.Right, t, -1, new double2(0, 1)));
            // the same plate, but NVDB says left of metering: metering runs the other way
            Assert.AreEqual(new double2(1, 0), SignPlacement.FaceDirection(SignFacing.With, RoadSide.Left, t, -1, new double2(0, 1)));
            Assert.AreEqual(new double2(-1, 0), SignPlacement.FaceDirection(SignFacing.Against, RoadSide.Left, t, -1, new double2(0, 1)));
            // unknown: right-hand rule (right of the tangent faces traffic driving along it)
            Assert.AreEqual(new double2(-1, 0), SignPlacement.FaceDirection(SignFacing.Unknown, RoadSide.Unknown, t, -1, new double2(0, 1)));
            Assert.AreEqual(new double2(1, 0), SignPlacement.FaceDirection(SignFacing.Unknown, RoadSide.Unknown, t, 1, new double2(0, -1)));
            Assert.AreEqual(new double2(0, 1), SignPlacement.FaceDirection(SignFacing.TowardRoad, RoadSide.Right, t, -1, new double2(0, 1)));
        }

        [Test]
        public void PlatesStandOnTheShoulderFacingTheirTrafficAndShareAPost()
        {
            var roads = EastRoad();
            Assert.IsTrue(roads.Nearest(new Utm33(257000, 6781000), 5, out var hit));
            var plates = new List<SignPlate>
            {
                // south of an eastbound road = right of the tangent: faces west, towards eastbound traffic
                new SignPlate { Id = 3, Code = "802", Number = "802", Text = "150 m", Position = new Utm33(257000.2, 6780994), Facing = SignFacing.Unknown },
                new SignPlate { Id = 2, Code = "100.1", Number = "100.1", Position = new Utm33(257000, 6780994), Facing = SignFacing.Unknown },
                // north side, 1.5 m off the centre line (OSM line off): pushed out to the shoulder
                new SignPlate { Id = 4, Code = "362.60", Number = "362.60", Position = new Utm33(257300, 6781001.5), Side = RoadSide.Right, Facing = SignFacing.With },
                new SignPlate { Id = 5, Code = "U722.3", Number = null, Position = new Utm33(257400, 6780995) },
                new SignPlate { Id = 6, Code = "362.50", Number = "362.50", Position = new Utm33(257500, 6780960) },
                new SignPlate { Id = 7, Code = "362.50", Number = "362.50", Position = new Utm33(250000, 6780995) },
            };
            var posts = SignPlacement.Place(plates, roads, p => SignCatalog.For(p), Tile, out int skipped, out int offRoad);
            Assert.AreEqual(1, skipped, "U722.3 has no design");
            Assert.AreEqual(1, offRoad, "40 m from the road");
            Assert.AreEqual(2, posts.Count, "the plate outside the tile is another tile's");
            var a = posts[0];
            Assert.AreEqual(2, a.Plates.Count);
            Assert.AreEqual("100.1", a.Plates[0].Plate.Code, "the main sign above its supplementary plate");
            Assert.AreEqual("802", a.Plates[1].Plate.Code);
            Assert.AreEqual(-1, a.Plates[0].Face.x, 1e-6);
            double setback = RoadConstants.FlatHalf(hit.Half) + SignPlacement.PostSetback;
            Assert.AreEqual(6781000 - math.max(6, setback), a.Position.N, 1e-6, "the real distance when beyond the shoulder");
            var b = posts[1];
            Assert.AreEqual(6781000 + setback, b.Position.N, 1e-6, "a plate too close to the line is moved out to the shoulder");
            Assert.AreEqual(257300, b.Position.E, 1e-6, "keeping its place along the road");
            Assert.AreEqual(1, b.Plates[0].Face.x, 1e-6, "NVDB right of metering but left of the tangent: metering runs west, so 'i metreringsretning' faces east");
        }

        [Test]
        public void PointsPulledOntoOneShoulderSpotShareAPost_WidePlatesStandClearOfTheBand()
        {
            // two NVDB points 1.5 m apart across the road, both inside the setback: pulled to one spot, one post (survey 2026-12-15)
            var roads = EastRoad();
            Assert.IsTrue(roads.Nearest(new Utm33(257000, 6781000), 5, out var hit));
            var posts = SignPlacement.Place(new List<SignPlate>
            {
                new SignPlate { Id = 1, Code = "362.50", Number = "362.50", Position = new Utm33(257000, 6781001), Side = RoadSide.Left },
                new SignPlate { Id = 2, Code = "100.1", Number = "100.1", Position = new Utm33(257000, 6781002.5), Side = RoadSide.Left },
            }, roads, p => SignCatalog.For(p), Tile, out _, out _);
            Assert.AreEqual(1, posts.Count);
            Assert.AreEqual(2, posts[0].Plates.Count);
            // every plate's edge across the road keeps PlateClear from the flat band
            foreach (var post in posts)
                foreach (var pp in post.Plates)
                {
                    double reach = pp.Design.WidthMm / 2000.0 * math.abs(math.dot(pp.Face, post.RoadTangent));
                    Assert.GreaterOrEqual(math.abs(post.Position.N - 6781000) - RoadConstants.FlatHalf(hit.Half) - reach, SignPlacement.PlateClear - 1e-6);
                }
        }

        [Test]
        public void PlatesWithinAMetreShareAPostAcrossTheIndexCells_FarOnesDoNot()
        {
            // pairs 0.5 m apart, straddling a SamePost cell border (multiples of 1 m), one pair per 20 m along the road; a third plate
            // 1.2 m along the road from each first one: its own post (owner 2026-12-14: posts under 1 m apart are one post; it was 1.2 m
            // further from the road, which the setback now puts on the same spot as the first: one post since 2026-12-15)
            var plates = new List<SignPlate>();
            for (int k = 0; k < 40; k++)
            {
                double e = System.Math.Round((256100 + k * 20) / SignPlacement.SamePost) * SignPlacement.SamePost - 0.25;
                plates.Add(new SignPlate { Id = 3 * k + 1, Code = "362.50", Number = "362.50", Position = new Utm33(e, 6780994 + (k % 2) * 0.3), Side = RoadSide.Right });
                plates.Add(new SignPlate { Id = 3 * k + 2, Code = "802", Number = "802", Text = "100 m", Position = new Utm33(e + 0.5, 6780994 + (k % 2) * 0.3), Side = RoadSide.Right });
                plates.Add(new SignPlate { Id = 3 * k + 3, Code = "100.1", Number = "100.1", Position = new Utm33(e - 1.2, 6780994 + (k % 2) * 0.3), Side = RoadSide.Right });
            }
            var posts = SignPlacement.Place(plates, EastRoad(), p => SignCatalog.For(p), Tile, out _, out _);
            Assert.AreEqual(80, posts.Count);
            foreach (var post in posts)
                Assert.AreEqual(post.Plates[0].Plate.Code == "100.1" ? 1 : 2, post.Plates.Count, $"post {post.Id}");
            // in steps (the overlay places a town tile's signs over frames): the same posts
            var many = new List<SignPlate>();
            for (int k = 0; k < 6; k++) foreach (var p in plates) many.Add(new SignPlate { Id = p.Id + 1000 * k, Code = p.Code, Number = p.Number, Text = p.Text, Side = p.Side, Position = new Utm33(p.Position.E + k * 3.1, p.Position.N) });   // copies > 1 m apart
            var placed = new SignPlacement.Placed();
            var steps = SignPlacement.PlaceSteps(many, EastRoad(), p => SignCatalog.For(p), Tile, placed);
            int frames = 0;
            while (steps.MoveNext()) frames++;
            Assert.AreEqual(many.Count / SignPlacement.PlatesPerStep, frames, "a step per PlatesPerStep plates");
            var once = SignPlacement.Place(many, EastRoad(), p => SignCatalog.For(p), Tile, out _, out _);
            Assert.AreEqual(480, once.Count);
            Assert.AreEqual(once.Count, placed.Posts.Count);
            for (int i = 0; i < once.Count; i++) { Assert.AreEqual(once[i].Id, placed.Posts[i].Id); Assert.AreEqual(once[i].Plates.Count, placed.Posts[i].Plates.Count); }
        }

        [Test]
        public void SpeedChangesWithoutAPlateGetOneEachWay()
        {
            var a = new SpeedLimitSegment { Kmh = 80, Points = { new Utm33(256500, 6781000), new Utm33(257000, 6781000) } };
            var b = new SpeedLimitSegment { Kmh = 50, Points = { new Utm33(257000, 6781000), new Utm33(257500, 6781000) } };
            var made = SignPlacement.SpeedChangePlates(new[] { a, b }, new List<SignPlate>(), Tile);
            Assert.AreEqual(2, made.Count);
            var east = made.Find(p => p.SpeedKmh == 50);
            var west = made.Find(p => p.SpeedKmh == 80);
            Assert.Greater(east.Position.E, 257000); Assert.Less(east.Position.N, 6781000, "eastbound: past the change, on the right (south)");
            Assert.Less(west.Position.E, 257000); Assert.Greater(west.Position.N, 6781000);
            var posts = SignPlacement.Place(made, EastRoad(), p => SignCatalog.For(p), Tile, out _, out _);
            Assert.AreEqual(2, posts.Count);
            foreach (var post in posts)
                Assert.AreEqual(post.Plates[0].Plate.SpeedKmh == 50 ? -1 : 1, post.Plates[0].Face.x, 1e-6, "each faces the traffic entering its limit");
            var real = new List<SignPlate> { new SignPlate { Code = "362.50", Number = "362.50", Position = new Utm33(257010, 6780994) } };
            Assert.AreEqual(0, SignPlacement.SpeedChangePlates(new[] { a, b }, real, Tile).Count, "a real plate nearby: none made up");
            Assert.AreEqual(80, SignPlacement.KmhAt(new[] { a, b }, new Utm33(256800, 6781005)));
            Assert.AreEqual(0, SignPlacement.KmhAt(new[] { a, b }, new Utm33(256800, 6781100)));
        }

        // ---- mesh ----------------------------------------------------------------------------------------------

        [Test]
        public void AChunkBuiltAfterAnother_OrWhileOneIsBuilt_IsTheSame()
        {
            // The builder's lists are kept from build to build (2026-12-27): nothing of the last chunk may be left in the next.
            using var atlas = new SignAtlas(null); var origin = new Utm33(256000, 6780000); var faces = new Dictionary<string, SignAtlas.Face>();
            List<SignPost> Posts(int n)
            {
                var plates = new List<SignPlate>();
                for (int i = 0; i < n; i++) plates.Add(new SignPlate { Id = 10 + i, Code = i % 2 == 0 ? "362.50" : "206", Number = i % 2 == 0 ? "362.50" : "206", Position = new Utm33(257000 + i * 15, 6780994) });
                var posts = SignPlacement.Place(plates, EastRoad(), p => SignCatalog.For(p), Tile, out _, out _);
                foreach (var post in posts) foreach (var p in post.Plates) faces[SignAtlas.KeyOf(p.Design)] = atlas.Acquire(p.Design);
                return posts;
            }
            var few = Posts(2); var many = Posts(40); atlas.PaintAll(); Assert.Greater(many.Count, SignMesh.PostsPerStep, "in steps");
            (Vector3[], Vector2[], Color[], string) Of(Mesh m) { string t = ""; for (int i = 0; i < m.subMeshCount; i++) t += string.Join(",", m.GetTriangles(i)) + ";"; return (m.vertices, m.uv, m.colors, t); }
            void Same(Mesh a, Mesh b) { var x = Of(a); var y = Of(b); Assert.AreEqual(x.Item1, y.Item1); Assert.AreEqual(x.Item2, y.Item2); Assert.AreEqual(x.Item3, y.Item3); Assert.AreEqual(x.Item4, y.Item4); }
            Mesh Whole(List<SignPost> posts) => SignMesh.Build(posts, origin, _ => 100f, d => faces[SignAtlas.KeyOf(d)], new List<int>());
            var first = Whole(few); var big = Whole(many); var again = Whole(few); Same(first, again); Assert.Greater(big.vertexCount, first.vertexCount);
            Mesh steps = null; var e = SignMesh.BuildSteps(many, origin, (p, _) => 100f, d => faces[SignAtlas.KeyOf(d)], new List<int>(), m => steps = m);
            Assert.IsTrue(e.MoveNext()); var between = Whole(few); while (e.MoveNext()) { }
            Same(first, between); Same(big, steps);
            foreach (var m in new[] { first, big, again, between, steps }) UnityEngine.Object.DestroyImmediate(m);
        }

        [Test]
        public void MeshPutsThePlateInFrontOfThePostFacingItsTraffic()
        {
            using var atlas = new SignAtlas(null);
            var posts = SignPlacement.Place(new List<SignPlate>
            {
                new SignPlate { Id = 2, Code = "362.50", Number = "362.50", Position = new Utm33(257000, 6780994) },
                new SignPlate { Id = 3, Code = "364.50", Number = "364.50", Position = new Utm33(257000, 6780994), Facing = SignFacing.Unknown },
            }, EastRoad(), p => SignCatalog.For(p), Tile, out _, out _);
            // make the second plate face the other way (a start and an end of the limit back to back)
            var pp = posts[0].Plates[1]; pp.Face = -pp.Face; posts[0].Plates[1] = pp;
            var faces = new Dictionary<string, SignAtlas.Face>();
            foreach (var p in posts[0].Plates) faces[p.Design.Key] = atlas.Acquire(p.Design);
            atlas.PaintAll();
            var pages = new List<int>(); var feet = new List<(float3, float, float)>(); var info = new List<SignMesh.PlateInfo>();
            var origin = new Utm33(256000, 6780000);
            var mesh = SignMesh.Build(posts, origin, _ => 100f, d => faces[d.Key], pages, feet, info);
            Assert.IsNotNull(mesh);
            Assert.AreEqual(1, feet.Count);
            Assert.AreEqual(2, info.Count);
            var foot = feet[0].Item1;
            Assert.AreEqual(100f, foot.y, 1e-4);
            Assert.AreEqual(1000f, foot.x, 1e-3);
            var front = info[0];
            Assert.AreEqual(-1f, front.Normal.x, 0.03f, "faces west");
            Assert.Less(front.Centre.x, foot.x, "in front of the post");
            Assert.AreEqual(100f + SignMesh.PlateBottom + 0.35f, front.Centre.y, 1e-3, "a 700 mm disc with its lower edge at 1.5 m");
            Assert.AreEqual(1f, info[1].Normal.x, 0.03f);
            Assert.Greater(feet[0].Item2, SignMesh.PlateBottom + 0.6f, "the post reaches up behind the plate");
            // the face triangles are front-facing towards the reader (Unity: cross(b − a, c − a) points at the viewer)
            var v = mesh.vertices; var t = mesh.GetTriangles(0); var c = mesh.colors;
            int facing = 0, away = 0;
            for (int i = 0; i < t.Length; i += 3)
            {
                if (c[t[i]].a < 0.5f) continue;
                var n = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                var centre = (v[t[i]] + v[t[i + 1]] + v[t[i + 2]]) / 3;
                if (centre.x < foot.x) { if (n.x < 0) facing++; else away++; }
            }
            Assert.Greater(facing, 0); Assert.AreEqual(0, away);
            UnityEngine.Object.DestroyImmediate(mesh);
        }

        [Test]
        public void LayerBuildsNearTilesAndGivesNearPostsColliders()
        {
            var root = new GameObject("signs test");
            var pool = new PropColliderPool(8, 0);
            var key = new TileKey(TileKind.Coarse, 125, 3311);
            var layer = new SignLayer(root.transform, pool, _ => 100f);
            try
            {
                var posts = SignPlacement.Place(new List<SignPlate>
                {
                    new SignPlate { Id = 2, Code = "362.50", Number = "362.50", Position = new Utm33(257000, 6780994) },
                    new SignPlate { Id = 3, Code = "100.1", Number = "100.1", Position = new Utm33(257400, 6780994) },
                }, EastRoad(), p => SignCatalog.For(p), Tile, out _, out _);
                layer.SetTile(key, posts);
                var car = new Utm33(257010, 6781000);
                layer.BuildAll(car);
                Assert.AreEqual(1, layer.BuiltTiles);
                Assert.AreEqual(2, layer.DrawnPlates);
                layer.Update(car, FloatingOrigin.ToWorld(car, 100f));
                int active = 0;
                foreach (var c in Object.FindObjectsByType<CapsuleCollider>(FindObjectsSortMode.None)) if (c.gameObject.activeInHierarchy && c.gameObject.layer == RallyLayers.Props) active++;
                Assert.AreEqual(1, active, "only the post within 35 m of the car");
                layer.Update(new Utm33(259000, 6790000), float3.zero);
                Assert.AreEqual(0, layer.BuiltTiles, "dropped beyond 1.5 km");
            }
            finally { layer.Dispose(); pool.Dispose(); Object.DestroyImmediate(root); }
        }

        // ---- cache ---------------------------------------------------------------------------------------------

        [Test]
        public void SignPagesComeFromTheGeoCache()
        {
            // Bounds in the sea off Africa: NVDB itself would answer nothing, so plates can only come from the cache.
            var b = new Bounds25833(0, 0, 10, 10);
            var cache = new GeoCache(new MemoryBackend());
            string plates = "{\"objekter\":[{\"id\":9,\"egenskaper\":[{\"id\":5530,\"verdi\":\"362.70 - Fartsgrense 70 km/t\"}],\"geometri\":{\"wkt\":\"POINT Z (5 5 1)\"},\"lokasjon\":{\"stedfestinger\":[{\"sideposisjon\":\"H\"}]}}],\"metadata\":{\"returnert\":1}}";
            string limits = "{\"objekter\":[{\"id\":10,\"egenskaper\":[{\"id\":2021,\"verdi\":70}],\"geometri\":{\"wkt\":\"LINESTRING Z (0 5 1, 10 5 1)\"}}],\"metadata\":{\"returnert\":1}}";
            int loads = 0;
            cache.Fetch(NvdbSource.FirstPageUrl(NvdbSource.TypeSignPlate, b), () => { loads++; return Task.FromResult(Encoding.UTF8.GetBytes(plates)); }, "nvdb", true).Sync();
            cache.Fetch(NvdbSource.FirstPageUrl(NvdbSource.TypeSpeedLimit, b), () => { loads++; return Task.FromResult(Encoding.UTF8.GetBytes(limits)); }, "nvdb", true).Sync();
            var set = new NvdbSource(cache).FetchSigns(b, default).Sync();
            Assert.AreEqual(1, set.Plates.Count);
            Assert.AreEqual(70, set.Plates[0].SpeedKmh);
            Assert.AreEqual(1, set.SpeedLimits.Count);
            Assert.AreEqual(70, set.SpeedLimits[0].Kmh);
            Assert.AreEqual(2, loads);
        }

        [Test]
        public void FakeSourcesPutSignsBesideTheFakeRoad()
        {
            var osm = new FakeSources.Osm();
            var set = new FakeSources.Signs { Road = osm }.FetchSigns(Tile, default).Sync();
            Assert.GreaterOrEqual(set.Plates.Count, 5);
            var roads = EastRoadAt(osm);
            var posts = SignPlacement.Place(set.Plates, roads, p => SignCatalog.For(p, SignPlacement.KmhAt(set.SpeedLimits, p.Position)), Tile, out int skipped, out int offRoad);
            Assert.AreEqual(0, skipped); Assert.AreEqual(0, offRoad);
            Assert.AreEqual(set.Plates.Count, CountPlates(posts));
            Assert.AreEqual(set.Plates.Count - 1, posts.Count, "802 shares the bend warning's post");
        }

        // ---- 2026-11-22 fixes: stacking, order, text, designs, re-seating ----------------------------------------

        [Test]
        public void PlatesOnBothSidesOfOneNvdbPointStandOnTwoPosts()
        {
            // NVDB gives the plates of both sides of the road one point (a speed hump signed on both sides, both ways)
            var at = new Utm33(257000, 6781000);
            var plates = new List<SignPlate>();
            long id = 10;
            foreach (var side in new[] { RoadSide.Left, RoadSide.Right })
                foreach (var facing in new[] { SignFacing.With, SignFacing.Against })
                    plates.Add(new SignPlate { Id = id++, Code = "109", Number = "109", Position = at, Side = side, Facing = facing, Order = 1 });
            var posts = SignPlacement.Place(plates, EastRoad(), p => SignCatalog.For(p), Tile, out _, out _);
            Assert.AreEqual(2, posts.Count, "one post per side, not four plates on one");
            Assert.AreEqual(2, posts[0].Plates.Count); Assert.AreEqual(2, posts[1].Plates.Count);
            Assert.Less((posts[0].Position.N - 6781000) * (posts[1].Position.N - 6781000), 0, "on opposite sides of the road");
            // the same off the centre line: the second side goes to the other side of the road
            foreach (var p in plates) p.Position = new Utm33(257000, 6780996);
            posts = SignPlacement.Place(plates, EastRoad(), p => SignCatalog.For(p), Tile, out _, out _);
            Assert.AreEqual(2, posts.Count);
            Assert.Less((posts[0].Position.N - 6781000) * (posts[1].Position.N - 6781000), 0);
            foreach (var post in posts)
                foreach (var pp in post.Plates)
                {
                    // each face looks along the road, and on its side the plate facing the traffic driving on that side is there
                    Assert.AreEqual(1, math.abs(pp.Face.x), 1e-6);
                }
        }

        [Test]
        public void PlasseringskodeOrdersThePlatesOnAPost()
        {
            var p = NvdbSource.ParseSignPlate(Obj("{\"id\":1,\"egenskaper\":[{\"id\":5530,\"verdi\":\"729 - Gate-/vegnavnskilt\"},{\"id\":5128,\"verdi\":10}],"
                + "\"geometri\":{\"wkt\":\"POINT Z (257000 6780994 20)\"}}"));
            Assert.AreEqual(10, p.Order);
            var at = new Utm33(257000, 6780994);
            var posts = SignPlacement.Place(new List<SignPlate>
            {
                new SignPlate { Id = 1, Code = "362.50", Number = "362.50", Position = at, Order = 20 },
                new SignPlate { Id = 2, Code = "729", Number = "729", Text = "Storgata", Position = at, Order = 10 },
            }, EastRoad(), q => SignCatalog.For(q), Tile, out _, out _);
            Assert.AreEqual("729", posts[0].Plates[0].Plate.Code, "the street name is on top in NVDB");
        }

        [Test]
        public void BackToBackPlatesShareTheirLevelAndThePostReachesTheTopPlate()
        {
            using var atlas = new SignAtlas(null);
            var at = new Utm33(257000, 6780994);
            var posts = SignPlacement.Place(new List<SignPlate>
            {
                new SignPlate { Id = 1, Code = "109", Number = "109", Position = at, Facing = SignFacing.With, Side = RoadSide.Right, Order = 1 },
                new SignPlate { Id = 2, Code = "362.40", Number = "362.40", Position = at, Facing = SignFacing.With, Side = RoadSide.Right, Order = 2 },
                new SignPlate { Id = 3, Code = "109", Number = "109", Position = at, Facing = SignFacing.Against, Side = RoadSide.Right, Order = 1 },
            }, EastRoad(), p => SignCatalog.For(p), Tile, out _, out _);
            Assert.AreEqual(1, posts.Count);
            var faces = new Dictionary<string, SignAtlas.Face>();
            foreach (var p in posts[0].Plates) faces[p.Design.Key] = atlas.Acquire(p.Design);
            atlas.PaintAll();
            var info = new List<SignMesh.PlateInfo>(); var feet = new List<(float3, float, float)>();
            var mesh = SignMesh.Build(posts, new Utm33(256000, 6780000), _ => 100f, d => faces[d.Key], new List<int>(), feet, info);
            var humps = info.FindAll(i => i.Key == "109.");
            Assert.AreEqual(2, humps.Count);
            Assert.AreEqual(humps[0].Centre.y, humps[1].Centre.y, 1e-4, "Plasseringskode 1 on both faces: the same height");
            float topEdge = humps[0].Centre.y + humps[0].Height / 2;
            Assert.AreEqual(100f + feet[0].Item2, topEdge + SignMesh.PostOverTop, 1e-3, "the post ends just over the top plate");
            var speed = info.Find(i => i.Key == "362.40");
            Assert.AreEqual(100f + SignMesh.PlateBottom + speed.Height / 2, speed.Centre.y, 1e-3, "the lowest plate's edge at 1.5 m");
            Object.DestroyImmediate(mesh);
        }

        [Test]
        public void WithoutPlasseringskodeSpeedLimitsGoOverPriorityRoadAndBackToBack()
        {
            // Hitra, Knarrlagsund (NVDB 2026-11-23): 362.50 and 362.40 without an order, back to back, 206 with order 20.
            // The old rank put the 206 on top, so its back was the 362.40's: a big round blank behind the diamond.
            using var atlas = new SignAtlas(null);
            var at = new Utm33(257000, 6780994);
            var posts = SignPlacement.Place(new List<SignPlate>
            {
                new SignPlate { Id = 1, Code = "362.40", Number = "362.40", Position = at, Facing = SignFacing.Against, Side = RoadSide.Right },
                new SignPlate { Id = 2, Code = "362.50", Number = "362.50", Position = at, Facing = SignFacing.With, Side = RoadSide.Right },
                new SignPlate { Id = 3, Code = "206", Number = "206", Position = at, Facing = SignFacing.With, Side = RoadSide.Right, Order = 20 },
            }, EastRoad(), p => SignCatalog.For(p), Tile, out _, out _);
            Assert.AreEqual(1, posts.Count);
            var faces = new Dictionary<string, SignAtlas.Face>();
            foreach (var p in posts[0].Plates) faces[SignAtlas.KeyOf(p.Design)] = atlas.Acquire(p.Design);
            atlas.PaintAll();
            var info = new List<SignMesh.PlateInfo>();
            var mesh = SignMesh.Build(posts, new Utm33(256000, 6780000), _ => 100f, d => faces[SignAtlas.KeyOf(d)], new List<int>(), null, info);
            var s40 = info.Find(i => i.Key == "362.40"); var s50 = info.Find(i => i.Key == "362.50"); var pr = info.Find(i => i.Key == "206");
            Assert.AreEqual(s50.Centre.y, s40.Centre.y, 1e-4, "the two speed limits back to back");
            Assert.Less(pr.Centre.y, s50.Centre.y, "the priority road sign under the speed limit, as NVDB orders it");
            Assert.Less(SignPlacement.Rank(new SignPlate { Code = "146.1" }), SignPlacement.Rank(new SignPlate { Code = "362.60" }), "warnings over speed limits");
            Assert.Less(SignPlacement.Rank(new SignPlate { Code = "729" }), SignPlacement.Rank(new SignPlate { Code = "202" }), "street names over yield");
            Object.DestroyImmediate(mesh);
        }

        [Test]
        public void NvdbTextMarkupIsReadNotPrinted()
        {
            var l = SignText.Parse("@723.15@285@@Hønefoss@31@");
            Assert.AreEqual(1, l.Count); Assert.AreEqual("285", l[0].Shield); Assert.AreEqual("Hønefoss", l[0].Text);
            l = SignText.Parse("@723.11 E134Seljord");
            Assert.AreEqual("E134", l[0].Shield); Assert.AreEqual("Seljord", l[0].Text);
            l = SignText.Parse("@723.16¤282¤@Asker");
            Assert.AreEqual("282", l[0].Shield); Assert.AreEqual("Asker", l[0].Text);
            l = SignText.Parse("@723.31@@31@");
            Assert.AreEqual(0, l.Count, "a tourist-route symbol has no number; 31 is the arrow tip");
            Assert.AreEqual("802|100 m", SignCatalog.For(Plate("802", "@100 m@")).Key);
            Assert.AreEqual("808|Skole", SignCatalog.For(Plate("808", "$Skole$")).Key);
            Assert.AreEqual("713.H|Hågå@", SignCatalog.For(Plate("713.H", "Hågå@")).Key);
            Assert.IsNull(SignCatalog.For(Plate("713.V", "@650.20@723.31@")), "symbols only: nothing to write");
            Assert.IsNull(SignCatalog.For(Plate("808", "???")), "a placeholder is not printed");
            Assert.AreEqual("723|723.15|64", SignCatalog.For(Plate("723.15", "64")).Key, "a plain number is the shield");
            Assert.AreEqual("723|723.1|E134", SignCatalog.For(new SignPlate { Id = 1, Code = "723.11", Number = "723.11", Text = "@E134@", Label = "Vegnummer for europaveg" }).Key);
            Assert.AreEqual("320|6 t", SignCatalog.For(Plate("320", "6t")).Key);
            Assert.AreEqual("314|4,4 m", SignCatalog.For(Plate("314", "Høyde 4,4 meter")).Key);
            Assert.AreEqual("366.30", SignCatalog.For(Plate("366", "30"), 50).Key, "the zone's number on the plate wins over the limit nearby");
            var two = SignCatalog.For(Plate("727.1", "Nordkjosbotn@@Gárgán"));
            Assert.AreEqual("727.1|Nordkjosbotn\nGárgán", two.Key, "two names, two lines");
            Paint(two, out var c);
            Assert.IsTrue(Near(At(c, two.WidthMm / 2, two.HeightMm * 0.06f), SignCatalog.Blue) || Near(At(c, 30, two.HeightMm / 2), SignCatalog.Blue), "a place name is white on blue");
        }

        [Test]
        public void ZoneSignsTakeTheZonesLimit()
        {
            var zone = new SpeedLimitSegment { Kmh = 30, Points = { new Utm33(257000, 6781000), new Utm33(257500, 6781000) } };
            var road = new SpeedLimitSegment { Kmh = 50, Points = { new Utm33(256500, 6781000), new Utm33(257000, 6781000) } };
            Assert.AreEqual(30, SignPlacement.ZoneKmhAt(new[] { road, zone }, new Utm33(256998, 6781004)), "at the boundary the zone's 30, not the nearer 50");
            Assert.AreEqual(0, SignPlacement.ZoneKmhAt(new[] { road, zone }, new Utm33(256998, 6781100)));
        }

        [Test]
        public void CorrectedAndAddedDesigns()
        {
            var one = SignCatalog.For(Plate("526.1"));
            Assert.Greater(one.HeightMm, one.WidthMm, "526.1 (across the road) is the tall plate with the arrow up");
            var two = SignCatalog.For(Plate("526.2"));
            Assert.Greater(two.WidthMm, two.HeightMm, "526.2 (along the road) the wide one");
            foreach (var code in new[] { "518", "520", "522" }) Assert.AreEqual(PlateShape.Rect, SignCatalog.For(Plate(code)).Shape, code + " is a blue square in Norway");
            var bus = SignCatalog.For(Plate("512"));
            Assert.Greater(bus.WidthMm, bus.HeightMm, "512 is a wide plate");
            Paint(SignCatalog.For(Plate("366")), out var z);
            int dark = 0;
            for (int y = 40; y < 200; y += 4) for (int x = 100; x < 500; x += 4) if (At(z, x, y).r < 0.2f) dark++;
            Assert.Greater(dark, 50, "366: 'Sone' is written at the top");
            foreach (var (code, text) in new[] { ("552", (string)null), ("570.2H", "xx M til utgang Høyre side"), ("570.1V", null), ("527.1", null), ("527.3", null),
                ("605", null), ("606", null), ("828.1", null), ("828.2", null), ("804", "0-700 m"), ("524", null), ("807.6", null), ("306.8", null),
                ("402.4", null), ("336", null), ("376.1", null), ("378.2", null), ("711.H90", "Gulskogen@33@") })
            {
                var d = SignCatalog.For(Plate(code, text));
                Assert.IsNotNull(d, code);
                Paint(d, out _);
            }
            Assert.IsTrue(SignCatalog.For(Plate("828.1")).Supplementary);
            var exit = SignCatalog.For(Plate("570.2H", "150m"));   // one face for every distance, the distance beside it (2026-12-27)
            Assert.AreEqual("570.2H", exit.Key); StringAssert.Contains("150", exit.Letters);
            Paint(SignCatalog.For(Plate("552")), out var pk);
            Assert.IsTrue(Near(At(pk, 60, 60), SignCatalog.Blue), "552 is blue");
        }

        [Test]
        public void PostsAreReseatedWhereTheWorldSaysTheGroundChanged()
        {
            var root = new GameObject("signs reseat test");
            float groundY = 100f;
            int asked = 0;
            var key = new TileKey(TileKind.Coarse, 125, 3311);
            var layer = new SignLayer(root.transform, null, _ => { asked++; return groundY; });
            try
            {
                var posts = SignPlacement.Place(new List<SignPlate>
                {
                    new SignPlate { Id = 2, Code = "362.50", Number = "362.50", Position = new Utm33(257000, 6780994) },
                }, EastRoad(), p => SignCatalog.For(p), Tile, out _, out _);
                layer.SetTile(key, posts);
                var car = new Utm33(257010, 6781000);
                layer.BuildAll(car);
                var feet = new List<(float3 foot, float height, float radius)>();
                Assert.IsTrue(layer.FeetOf(key, feet));
                Assert.AreEqual(100f, feet[0].foot.y, 1e-4);
                groundY = 101.5f;   // the road was graded again under the post
                asked = 0;
                for (int i = 0; i < 4; i++) layer.Update(car, float3.zero);
                Assert.AreEqual(0, asked, "no ground queries while nothing says the ground changed");
                Assert.AreEqual(0, layer.Reseated);
                layer.GroundChanged(new Bounds25833(258000, 6780000, 258500, 6780500));   // elsewhere in the tile
                for (int i = 0; i < 4; i++) layer.Update(car, float3.zero);
                Assert.AreEqual(0, asked, "a foot outside the changed box is not checked");
                Assert.AreEqual(0, layer.ReseatPending);
                layer.GroundChanged(new Bounds25833(256900, 6780900, 257100, 6781100));   // the carve under the post is in
                for (int i = 0; i < 4; i++) layer.Update(car, float3.zero);
                feet.Clear(); layer.FeetOf(key, feet);
                Assert.AreEqual(101.5f, feet[0].foot.y, 1e-4, "the post stands on the new ground");
                Assert.AreEqual(1, layer.Reseated);
                asked = 0;
                for (int i = 0; i < 4; i++) layer.Update(car, float3.zero);
                Assert.AreEqual(1, layer.Reseated, "built once, not every frame");
                Assert.AreEqual(0, asked, "checked once, not every frame");
                layer.GroundChanged(new Bounds25833(256900, 6780900, 257100, 6781100));   // carved again, same height
                for (int i = 0; i < 4; i++) layer.Update(car, float3.zero);
                Assert.AreEqual(1, layer.Reseated, "a foot still on the ground is not built again");
                Assert.AreEqual(1, asked, "one foot, one query");
            }
            finally { layer.Dispose(); Object.DestroyImmediate(root); }
        }

        [Test]
        public void ATownTileIsDrawnInChunksBuiltOneStepAFrame_AndOnlyTheChunkWhoseGroundMovedIsBuiltAgain()
        {
            var root = new GameObject("signs chunk test");
            float westY = 100f;
            var key = new TileKey(TileKind.Coarse, 125, 3311);
            var layer = new SignLayer(root.transform, null, p => p.E < 256100 ? westY : 100f);
            float keepMs = WorkBudget.FrameMs;
            try
            {
                var design = SignCatalog.For(Plate("362.50"));
                var posts = new List<SignPost>();
                for (int i = 0; i < 300; i++)
                {
                    var post = new SignPost { Id = i + 1, Position = new Utm33(256003 + i * 6, 6781008), RoadTangent = new double2(1, 0) };
                    post.Plates.Add(new PostPlate { Plate = Plate("362.50"), Design = design, Face = new double2(-1, 0) });
                    posts.Add(post);
                }
                layer.SetTile(key, posts);
                var car = new Utm33(257000, 6781000);
                WorkBudget.FrameMs = 0f;   // every step spends the frame
                int frames = 0;
                while (layer.BuiltTiles == 0 && frames < 200) { WorkBudget.BeginFrame(); layer.Update(car, float3.zero); frames++; }
                Assert.AreEqual(1, layer.BuiltTiles);
                Assert.AreEqual(3, root.transform.childCount, "300 posts in three meshes of up to 128");
                Assert.GreaterOrEqual(frames, 300 / SignMesh.PostsPerStep, "a step of posts per frame");
                var before = new List<GameObject>();
                foreach (Transform c in root.transform) before.Add(c.gameObject);
                westY = 100.5f;   // the ground moved under the westmost posts only
                layer.GroundChanged(new Bounds25833(256000, 6780900, 256200, 6781100));
                for (int i = 0; i < 20; i++) { WorkBudget.BeginFrame(); layer.Update(car, float3.zero); }
                Assert.AreEqual(1, layer.Reseated, "one chunk built again");
                Assert.AreEqual(3, root.transform.childCount);
                int kept = 0;
                foreach (Transform c in root.transform) if (before.Contains(c.gameObject)) kept++;
                Assert.AreEqual(2, kept, "the other two meshes stay as they were");
                var feet = new List<(float3 foot, float height, float radius)>();
                layer.FeetOf(key, feet);
                Assert.AreEqual(300, feet.Count);
                foreach (var (foot, _, _) in feet) Assert.AreEqual(key.Origin.E + foot.x < 256100 ? 100.5f : 100f, foot.y, 1e-4);
            }
            finally { WorkBudget.FrameMs = keepMs; WorkBudget.Reset(); layer.Dispose(); Object.DestroyImmediate(root); }
        }

        static int CountPlates(List<SignPost> posts) { int n = 0; foreach (var p in posts) n += p.Plates.Count; return n; }

        static RoadGraph EastRoadAt(FakeSources.Osm osm)
        {
            var g = new RoadGraph();
            var key = new TileKey(TileKind.Coarse, 125, 3311);
            g.SetTile(key, osm.FetchRoads(key.Bounds, default).Sync(), _ => 100f);
            return g;
        }
    }
}
