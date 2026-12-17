using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Tests.World
{
    /// <summary>
    /// Outdoor sports areas (tasks/plan_20261217_sports_areas.md; owner 2026-12-17 "the Frogner ice rink is missing at 59.92764, 10.71025"):
    /// bundle layer osms read into Features.Sports, the look rules (surface, summer and winter markings, boards), the frame, the ground mesh
    /// with the roads cut out, the masts and the stand.
    /// </summary>
    public class SportsTests
    {
        static SportArea Area(string leisure, string sport, string surface, string name = null, bool lit = false)
            => new SportArea { Id = 1, Leisure = leisure, Sport = sport, Surface = surface, Name = name, Lit = lit };

        static List<Utm33> Rect(double cx, double cy, double halfL, double halfW, double deg = 0)
        {
            double a = math.radians(deg);
            var ax = new double2(math.cos(a), math.sin(a)); var sd = new double2(-ax.y, ax.x);
            var r = new List<Utm33>();
            foreach (var (u, v) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) })
            {
                var p = new double2(cx, cy) + ax * (u * halfL) + sd * (v * halfW);
                r.Add(new Utm33(p.x, p.y));
            }
            return r;
        }

        [Test]
        public void Frogner_PitchIsFootballInSummerAndBandyOnIceInWinter_TheOvalRoundItSkatingLanes()
        {
            // OSM way 4272321 "Frogner stadion" and relation 17408527 (the 2026-12 extract)
            var pitch = SportsRules.Look(Area("pitch", "bandy;soccer;ice_skating;american_football;speed_skating", "artificial_turf", "Frogner stadion", true));
            Assert.IsTrue(pitch.Drawn);
            Assert.AreEqual(SportSurface.Turf, pitch.Surface);
            Assert.AreEqual(SportMark.Football, pitch.Summer);
            Assert.AreEqual(SportMark.Bandy, pitch.Winter);
            Assert.AreEqual(SportsRules.BandyBoardM, pitch.Boards);
            Assert.IsTrue(pitch.BoardsWinter, "bandy's low boards only while there is ice");
            var oval = SportsRules.Look(Area("track", "ice_skating", "artificial_turf"));
            Assert.IsTrue(oval.Oval);
            Assert.AreEqual(SportMark.SkatingOval, oval.Winter);
            Assert.AreEqual(SportMark.Plain, oval.Summer);
            Assert.IsTrue(SportsRules.IsStadium(Area("pitch", "soccer", null, "Frogner stadion")));
        }

        [Test]
        public void Look_ByTags()
        {
            var bislett = SportsRules.Look(Area("track", "athletics", "tartan"));
            Assert.AreEqual(SportMark.Athletics, bislett.Summer); Assert.AreEqual(SportSurface.Tartan, bislett.Surface); Assert.AreEqual(SportMark.None, bislett.Winter);
            var untagged = SportsRules.Look(Area("track", null, null));
            Assert.AreEqual(SportMark.Athletics, untagged.Summer, "a plain leisure=track is a running track"); Assert.AreEqual(SportSurface.Tartan, untagged.Surface);
            var football = SportsRules.Look(Area("pitch", "soccer", null));
            Assert.AreEqual(SportMark.Football, football.Summer); Assert.AreEqual(SportSurface.Grass, football.Surface); Assert.AreEqual(SportMark.None, football.Winter, "a football pitch takes the snow");
            var grus = SportsRules.Look(Area("pitch", "soccer", "gravel"));
            Assert.AreEqual(SportSurface.Gravel, grus.Surface);
            var tennis = SportsRules.Look(Area("pitch", "tennis", "clay"));
            Assert.AreEqual(SportMark.Tennis, tennis.Summer); Assert.AreEqual(SportSurface.Clay, tennis.Surface);
            var rink = SportsRules.Look(Area("ice_rink", null, null));
            Assert.AreEqual(SportSurface.Asphalt, rink.Surface); Assert.AreEqual(SportMark.Plain, rink.Winter); Assert.AreEqual(SportsRules.HockeyBoardM, rink.Boards); Assert.IsFalse(rink.BoardsWinter);
            var hockey = SportsRules.Look(Area(null, "ice_hockey;ice_skating", null));
            Assert.AreEqual(SportMark.Hockey, hockey.Winter);
            // Valle Hovin: a leisure=stadium that is the oval itself (concrete, speed skating, nothing inside) is drawn; one round a pitch is not
            var valle = SportsRules.Look(Area("stadium", "ice_hockey;ice_skating;speed_skating;roller_skating", "concrete", "Valle Hovin"));
            Assert.IsTrue(valle.Drawn); Assert.IsTrue(valle.Oval); Assert.AreEqual(SportMark.SkatingOval, valle.Winter); Assert.AreEqual(SportSurface.Concrete, valle.Surface);
            Assert.IsFalse(SportsRules.Look(Area("stadium", "soccer", null), hasInside: true).Drawn);
            Assert.IsFalse(SportsRules.Look(Area("stadium", "soccer", null)).Drawn, "a stadium outline with no surface is not a playing area");
        }

        [Test]
        public void Frame_IsTheMinimumRectangle()
        {
            var f = SportsRules.Frame(Rect(1000, 2000, 52.5, 34, 30));
            Assert.AreEqual(52.5, f.HalfL, 0.01); Assert.AreEqual(34, f.HalfW, 0.01);
            Assert.AreEqual(1000, f.Centre.x, 0.01); Assert.AreEqual(2000, f.Centre.y, 0.01);
            Assert.AreEqual(math.cos(math.radians(30)), f.Axis.x, 1e-4); Assert.AreEqual(math.sin(math.radians(30)), f.Axis.y, 1e-4);
            var g = SportsRules.Frame(Rect(0, 0, 10, 40, 0));   // long side north-south
            Assert.AreEqual(40, g.HalfL, 0.01); Assert.AreEqual(0, g.Axis.x, 1e-4); Assert.AreEqual(1, g.Axis.y, 1e-4);
        }

        [Test]
        public void Ground_RoadCutOut_NoVertexOnTheBand_FacesUp()
        {
            var a = Area("pitch", "soccer", "grass");
            a.Outer = Rect(500, 500, 50, 30);
            var origin = new Utm33(500, 500);
            var f = SportsRules.Frame(a.Outer);
            // a road along the pitch's north side, its 4 m flat band reaching 3 m into the pitch
            float2 ra = new float2(-80, 31), rb = new float2(80, 31);
            var mesh = SportsMesh.GroundFor(a, origin, new[] { (ra, rb, 4f) }, f, SportsRules.Look(a), 0, 3f, out var st);
            Assert.NotNull(mesh);
            Assert.AreEqual(6000, st.Outline, 1);
            Assert.AreEqual(300, st.Cut, 3, "3 m by 100 m cut out");
            Assert.AreEqual(5700, st.Drawn, 3);
            var v = mesh.vertices; var t = mesh.triangles;
            double area = 0;
            for (int k = 0; k < t.Length; k += 3)
            {
                Vector3 p0 = v[t[k]], p1 = v[t[k + 1]], p2 = v[t[k + 2]];
                var n = Vector3.Cross(p1 - p0, p2 - p0);
                Assert.Greater(n.y, 0f, "every face up (Unity's clockwise front face seen from above)");
                area += n.magnitude / 2;
                var c = (p0 + p1 + p2) / 3;
                Assert.Less(c.z, 31 - 4 + 0.01f, "no triangle on the road's band");
            }
            Assert.AreEqual(5700, area, 3);
            foreach (var p in v) Assert.LessOrEqual(p.z, 27.01f);
            var uv = new List<Vector4>(); mesh.GetUVs(0, uv);
            Assert.AreEqual(50, uv[0].z, 0.01); Assert.AreEqual(30, uv[0].w, 0.01);
            Object.DestroyImmediate(mesh);
        }

        [Test]
        public void Ground_TrackWithItsInfield_IsARing()
        {
            var a = Area("track", "athletics", "tartan");
            a.Outer = Rect(0, 0, 90, 40);
            a.Holes.Add(Rect(0, 0, 80, 30));
            var origin = new Utm33(0, 0);
            var mesh = SportsMesh.GroundFor(a, origin, null, SportsRules.Frame(a.Outer), SportsRules.Look(a), 8, 3f, out var st);
            Assert.AreEqual(180 * 80 - 160 * 60, st.Drawn, 2);
            Object.DestroyImmediate(mesh);
            // a track mapped as its closed line: a band of the default width round it
            var line = Area("track", "athletics", null); line.Line = true; line.Outer = Rect(0, 0, 80, 30); line.Outer.Add(line.Outer[0]);
            double ring = SportsMesh.OutlineArea(line, origin);
            Assert.AreEqual(2 * (160 + 60) * SportsRules.TrackLineWidth, ring, 150);
        }

        [Test]
        public void Parse_OsmsLayer_SportsAndFloodlights_NotLandCover()
        {
            string json = "{\"elements\":["
                + "{\"type\":\"way\",\"id\":4272321,\"tags\":{\"leisure\":\"pitch\",\"sport\":\"bandy;soccer\",\"surface\":\"artificial_turf\",\"lit\":\"yes\",\"name\":\"Frogner stadion\"},"
                + "\"geometry\":[{\"lat\":59.927,\"lon\":10.709},{\"lat\":59.927,\"lon\":10.711},{\"lat\":59.928,\"lon\":10.711},{\"lat\":59.928,\"lon\":10.709},{\"lat\":59.927,\"lon\":10.709}]},"
                + "{\"type\":\"relation\",\"id\":17408527,\"tags\":{\"leisure\":\"track\",\"sport\":\"ice_skating\",\"type\":\"multipolygon\"},\"members\":["
                + "{\"type\":\"way\",\"ref\":0,\"role\":\"outer\",\"geometry\":[{\"lat\":59.926,\"lon\":10.708},{\"lat\":59.926,\"lon\":10.712},{\"lat\":59.929,\"lon\":10.712},{\"lat\":59.929,\"lon\":10.708},{\"lat\":59.926,\"lon\":10.708}]},"
                + "{\"type\":\"way\",\"ref\":0,\"role\":\"inner\",\"geometry\":[{\"lat\":59.927,\"lon\":10.709},{\"lat\":59.927,\"lon\":10.711},{\"lat\":59.928,\"lon\":10.711},{\"lat\":59.928,\"lon\":10.709},{\"lat\":59.927,\"lon\":10.709}]}]},"
                + "{\"type\":\"way\",\"id\":77,\"tags\":{\"man_made\":\"mast\",\"tower:type\":\"lighting\",\"height\":\"22\"},\"geometry\":[{\"lat\":59.9185,\"lon\":10.8043}]},"
                + "{\"type\":\"way\",\"id\":5,\"tags\":{\"landuse\":\"grass\"},\"geometry\":[{\"lat\":59.9,\"lon\":10.7},{\"lat\":59.9,\"lon\":10.71},{\"lat\":59.91,\"lon\":10.71},{\"lat\":59.9,\"lon\":10.7}]}"
                + "]}";
            var chunk = OverpassSource.Parse(Json.ParseObject(json).Arr("elements"));
            var f = chunk.Features;
            Assert.AreEqual(2, f.Sports.Count);
            Assert.AreEqual("pitch", f.Sports[0].Leisure); Assert.IsTrue(f.Sports[0].Lit); Assert.IsFalse(f.Sports[0].Relation);
            Assert.AreEqual("track", f.Sports[1].Leisure); Assert.IsTrue(f.Sports[1].Relation); Assert.AreEqual(1, f.Sports[1].Holes.Count, "the infield is a hole");
            Assert.AreEqual(1, f.Floodlights.Count); Assert.AreEqual(22f, f.Floodlights[0].Height);
            Assert.AreEqual(1, f.Areas.Count, "the sports areas are not land cover");
            Assert.AreNotEqual(SportsLayer.Key(f.Sports[0]), SportsLayer.Key(new SportArea { Id = 4272321, Relation = true }), "a way and a relation of one id are two areas");
        }

        [Test]
        public void Masts_ForALitAreaWithNoneMapped_AtTheCorners()
        {
            var f = SportsRules.Frame(Rect(0, 0, 52.5, 34));
            var list = new List<(double2, float)>();
            SportsRules.LitMasts(f, 105 * 68, list);
            Assert.AreEqual(6, list.Count, "four corners and the middle of each long side");
            foreach (var (p, h) in list) { Assert.IsTrue(math.abs(p.x) > 52.5 || math.abs(p.y) > 34, "outside the pitch"); Assert.AreEqual(20f, h); }
            list.Clear();
            SportsRules.LitMasts(SportsRules.Frame(Rect(0, 0, 20, 15)), 1200, list);
            Assert.AreEqual(0, list.Count, "a small lit court gets none");
        }

        [Test]
        public void Stand_OnTheFreeLongSide()
        {
            var f = SportsRules.Frame(Rect(0, 0, 50, 30));
            // a road along the +side (north): the stand goes south
            Assert.IsTrue(SportsRules.Stand(f, p => p.y < 30, out var c, out var outward, out var half, out var depth));
            Assert.Less(c.y, -30); Assert.AreEqual(-1, outward.y, 1e-4); Assert.AreEqual(30, half, 0.01); Assert.AreEqual(8, depth);
            Assert.IsFalse(SportsRules.Stand(f, p => math.abs(p.y) < 30, out _, out _, out _, out _), "no room on either side: no stand");
        }
    }
}
