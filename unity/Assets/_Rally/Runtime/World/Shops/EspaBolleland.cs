using System;
using Rally.Core;
using Rally.Geo;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.World
{
    /// <summary>
    /// Espa Bolleland (owner 2026-12-27: "the famous Espa boller gas station and bun sales must be included"): the St1 station at Falletvegen 11 by the E6 in
    /// Stange, 60.56219 N, 11.25612 E, dressed as on the pictures of 2026-12-27. The map has the station, its pump roof and its shop; <see cref="ShopLayer"/>
    /// builds the ordinary station there and this adds what makes it Espa: the roof's white, yellow and red edge with "St1", the 24t sign, the yellow
    /// BOLLELAND front with windows full of buns, the board on the north wall, posters, bins and a stand with trays of buns. The white shop itself is a
    /// landmark (<see cref="LandmarkTable"/>). One mesh, material and sign atlas with the other shops of the tile; the lettering is the game's own, no logo.
    /// The wall of the big board: on the pictures rocks and a road's guard rail rise behind its left end, and only Falletvegen, 5 m over the station on its east
    /// side, does that (Kartverket's ground model), so it is the north wall, over the mapped parking places.
    /// </summary>
    public static class EspaBolleland
    {
        /// <summary>OSM: the station (point), its shop (way) and the roof over its pumps (way).</summary>
        public const long Station = 6082909887, Shop = 130345758, Roof = 912906485;
        /// <summary>The shop outline's middle, EPSG:25833.</summary>
        public static readonly double2 Anchor = new double2(294806.4, 6719861.9);
        /// <summary>The shop in metres east and north of <see cref="Anchor"/> (OSM; the west front's joints with the pump roof, 0.1 m off its line, left out), counter-clockwise.</summary>
        public static readonly float2[] Outline =
        {
            new float2(-12.4f, -9.2f), new float2(-1.8f, -12.5f), new float2(-2.6f, -15.1f), new float2(4.9f, -17.8f), new float2(6.0f, -14.7f), new float2(5.3f, -14.7f),
            new float2(11.7f, 5.9f), new float2(6.1f, 7.6f), new float2(8.0f, 13.7f), new float2(-4.1f, 17.5f),
        };
        /// <summary>The front towards the pumps and the E6, from its north end to its south end; the north wall from its east end to its west end.</summary>
        static readonly float2 FrontN = Outline[9], FrontS = Outline[0], NorthE = Outline[8], NorthW = Outline[9];
        /// <summary>The walls' height (Kartverket's surface model) and the red strip along the roof's edge: from, to (m over the ground).</summary>
        public const float WallH = 4f, StripFrom = 3.7f, StripTo = 4.15f;

        /// <summary>The shop with the pumps under their roof: the outline with the roof's two corners towards the E6 in the front's place.</summary>
        static readonly float2[] Grounds = Yard();
        static float2[] Yard()
        {
            var g = new System.Collections.Generic.List<float2>(Outline) { new float2(-18.4f, 13.4f), new float2(-24.9f, -8.1f) };
            return g.ToArray();
        }
        /// <summary>Is the car this near the shop or the pumps (m) it can stop for a bun: the outer pump lane and the parking places, not the slip road or Falletvegen.</summary>
        public const float BunNearM = 12f;
        /// <summary>From the shop's walls or the edge of the pump roof (m); 0 or less inside.</summary>
        public static float DistanceToGrounds(Utm33 p) => SignCanvas.PolygonDistance(Grounds, (float2)(new double2(p.E, p.N) - Anchor));
        /// <summary>From the shop's walls (m); 0 or less inside.</summary>
        public static float DistanceToShop(Utm33 p) => SignCanvas.PolygonDistance(Outline, (float2)(new double2(p.E, p.N) - Anchor));

        /// <summary>A place <paramref name="along"/> m from the front's north end and <paramref name="outM"/> m out from it.</summary>
        public static Utm33 AtFront(float along, float outM)
        {
            var p = Anchor + Front(along, outM);
            return new Utm33(p.x, p.y);
        }
        static float2 Front(float along, float outM) { var d = math.normalize(FrontS - FrontN); return FrontN + d * along + new float2(d.y, -d.x) * outM; }

        /// <summary>The price pylon at the edge of the station's shelf, 5 m over the slip road, read from the E6 both ways. (By the nearest road, as elsewhere, it stood 0.7 m from the shop's
        /// south wall: that road is a loop on the forecourt. Its real place is not on the pictures.)</summary>
        public static bool Pylon(out Utm33 foot, out double2 along)
        {
            foot = new Utm33(Anchor.x - 32.9, Anchor.y - 1.4); along = math.normalize(new double2(41.7, 123.1));
            return true;
        }

        /// <summary>The bun stand's middle at the front: along, out; its length, height and depth. The seller stands behind it.</summary>
        public const float StandAt = 5f, StandOut = 1.35f;
        static readonly float3 StandSize = new float3(2.2f, 0.9f, 0.8f);

        static Color Hex(int rgb, float a = 1f) => new Color((rgb >> 16 & 255) / 255f, (rgb >> 8 & 255) / 255f, (rgb & 255) / 255f, a);
        static readonly Color Yellow = Hex(0xFDB813), Red = Hex(0xD9202A), Edge = Hex(0x2B1210), White = Hex(0xF4F4F1), OrangeRed = Hex(0xE8341C), Bun = Hex(0xC98237), BunTop = Hex(0xE0A35A);
        static readonly Color YellowPaint = Hex(0xFDB813, 0f), RedPaint = Hex(0xC8202A, 0f), GreyPaint = Hex(0x8b9197, 0f), DarkPaint = Hex(0x1d2226, 0f), WoodPaint = Hex(0xb98d5a, 0f), BunPaint = Hex(0xb8702c, 0f);

        // ---- the faces

        /// <summary>Fat red letters with a dark edge, as on all of Bolleland's own signs.</summary>
        static void Fat(SignCanvas c, string text, float x, float cy, float cap, float maxWidth, Color letters, Color dark)
        {
            void Ring(float r, int n, Color col) { for (int i = 0; i < n; i++) { float a = 2f * math.PI * i / n; c.Text(text, x + r * math.cos(a), cy + r * math.sin(a), cap, col, true, maxWidth); } }
            Ring(cap * 0.08f, 8, dark);
            Ring(cap * 0.025f, 4, letters);
        }

        static SignDesign Design(string key, float wM, float hM, float scale, Action<SignCanvas> paint)
            => new SignDesign { Key = "espa:" + key, Shape = PlateShape.Rect, WidthMm = Mathf.Round(wM * 1000f * scale), HeightMm = Mathf.Round(hM * 1000f * scale), Paint = paint };

        /// <summary>The pump roof's edge: white, a yellow band, a thin orange-red line under it (stretched along every side).</summary>
        public static SignDesign RoofEdge() => Design("edge", 0.2f, ShopRules.CanopySlab, 0.1f, c =>
        {
            c.Fill(White);
            c.Rect(-40f, c.HeightMm * 0.34f, c.WidthMm + 80f, c.HeightMm * 0.40f, 0f, Yellow);
            c.Rect(-40f, c.HeightMm * 0.76f, c.WidthMm + 80f, c.HeightMm * 0.13f, 0f, OrangeRed);
        });
        const float St1W = 1.9f, St1H = 1.2f, DayW = 2.4f, DayH = 1.35f, FasciaL = 8.4f, FasciaH = 0.8f, BoardW = 4.4f, BoardH = 2.4f, WindowW = 2.2f, WindowH = 1.45f, SillH = 0.85f, PosterW = 1f, PosterH = 1.5f;
        static SignDesign St1() => Design("st1", St1W, St1H, 0.2f, c => { c.Fill(White); Fat(c, "St1", c.WidthMm / 2, c.HeightMm / 2, c.HeightMm * 0.5f, c.WidthMm * 0.82f, Hex(0xE30613), Hex(0xFFC20E)); });
        static SignDesign Day() => Design("24t", DayW, DayH, 0.2f, c => { c.Fill(Yellow); Fat(c, "24t", c.WidthMm / 2, c.HeightMm / 2, c.HeightMm * 0.6f, c.WidthMm * 0.84f, Red, Edge); });
        static SignDesign Fascia() => Design("fascia", FasciaL, FasciaH, 0.25f, c =>
        {
            float h = c.HeightMm;
            c.Fill(Yellow);
            c.Text("Butikk", c.WidthMm * 0.085f, h / 2, h * 0.3f, Red, true, c.WidthMm * 0.12f);
            Fat(c, "BOLLELAND", c.WidthMm * 0.56f, h / 2, h * 0.58f, c.WidthMm * 0.72f, Red, Edge);
        });
        /// <summary>The number is the round one of 2025's sales; no year on it.</summary>
        static SignDesign Board() => Design("board", BoardW, BoardH, 0.4f, c =>
        {
            float w = c.WidthMm, h = c.HeightMm;
            c.Fill(Yellow);
            Fat(c, "BOLLELAND", w / 2, h * 0.21f, h * 0.22f, w * 0.88f, Red, Edge);
            Fat(c, "Salgsmål", w / 2, h * 0.45f, h * 0.14f, w * 0.8f, Red, Edge);
            Fat(c, "2 millioner", w / 2, h * 0.66f, h * 0.15f, w * 0.8f, Red, Edge);
            Fat(c, "Espaboller", w / 2, h * 0.87f, h * 0.14f, w * 0.8f, Red, Edge);
        });
        static SignDesign Sill(string one, string two) => Design("sill:" + one, WindowW, SillH, 0.2f, c =>
        {
            c.Fill(Yellow);
            c.Text(one, c.WidthMm / 2, c.HeightMm * 0.33f, c.HeightMm * 0.2f, Red, true, c.WidthMm * 0.86f);
            c.Text(two, c.WidthMm / 2, c.HeightMm * 0.67f, c.HeightMm * 0.2f, Red, true, c.WidthMm * 0.86f);
        });
        static void Buns(SignCanvas c, float x0, float x1, float foot, float size)
        {
            for (float x = x0 + size / 2; x < x1 - size * 0.4f; x += size * 1.08f)
            {
                c.Rect(x - size / 2, foot - size * 0.62f, size, size * 0.62f, size * 0.3f, Bun);
                c.Rect(x - size * 0.34f, foot - size * 0.56f, size * 0.62f, size * 0.24f, size * 0.12f, BunTop);
            }
        }
        /// <summary>A shop window from outside: the bright room and three shelves of buns on trays.</summary>
        static SignDesign Window() => Design("window", WindowW, WindowH, 0.35f, c =>
        {
            float w = c.WidthMm, h = c.HeightMm;
            c.Fill(Hex(0xF7E3B4));
            c.Rect(0, 0, w, h * 0.16f, 0f, Hex(0xFFF3D2));
            for (int i = 0; i < 3; i++)
            {
                float y = h * (0.42f + 0.25f * i);
                Buns(c, w * 0.05f, w * 0.95f, y, h * 0.125f);
                c.Rect(w * 0.03f, y, w * 0.94f, h * 0.025f, 0f, Hex(0x5E4630));
            }
            foreach (var x in new[] { 0f, w * 0.5f, w }) c.Rect(x - w * 0.012f, 0, w * 0.024f, h, 0f, White);
        });
        static SignDesign Poster() => Design("poster", PosterW, PosterH, 0.32f, c =>
        {
            float w = c.WidthMm, h = c.HeightMm;
            c.Fill(Yellow);
            c.Text("Espa Boller", w / 2, h * 0.16f, h * 0.1f, Red, true, w * 0.88f);
            Buns(c, w * 0.22f, w * 0.86f, h * 0.50f, w * 0.27f); Buns(c, w * 0.08f, w * 0.98f, h * 0.68f, w * 0.27f);
            c.Text("Verdens beste!!!!", w / 2, h * 0.85f, h * 0.06f, Red, true, w * 0.86f);
        });

        // ---- the place

        /// <summary>Lit as a closed shop's sign, a quarter of an open one's (Sign.shader): bright yellow and white at full strength burn out to white in the dark, red letters with them.</summary>
        const bool Soft = true;

        /// <summary>
        /// What Espa has over the ordinary station, into the tile's mesh. <paramref name="canopy"/>: the mapped pump roof (<see cref="ShopLayer"/> has put
        /// <see cref="RoofEdge"/> round it). Nothing where the houses of the tile did not draw the shop.
        /// </summary>
        public static void Build(BuildingSet set, ShopRules.Canopy canopy, IShopWorld world, ShopMesh m, ShopStats st, Utm33 origin, Func<SignDesign, SignAtlas.Face> face)
        {
            var shop = set?.Landmarks.Find(p => p.Id == Shop);
            if (shop == null) return;
            var o = (float2)(Anchor - new double2(origin.E, origin.N));
            float g = shop.Top - StripTo;
            var up = new float3(0, 1, 0);
            float3 P(float2 p, float y) => new float3(o.x + p.x, y, o.y + p.y);
            void Solid(float2 at, float3 size, float3 ax, float y)
            {
                st.Solids.Add(new SightSolid { Shape = PropShape.Box, Pos = P(at, y + size.y / 2), Size = size, Yaw = ShopLayer.Yaw(ax) });
                st.Placed.Add((new Utm33(Anchor.x + at.x, Anchor.y + at.y), math.max(size.x, size.z) / 2));
            }

            // the front, u m from its north end: posters and the stand, the door with BOLLELAND over it and the windows, the red end of the fascia, the grey door
            var ax2 = math.normalize(FrontS - FrontN); var n2 = new float2(ax2.y, -ax2.x);
            float3 ax = new float3(ax2.x, 0, ax2.y), n = new float3(n2.x, 0, n2.y);
            float3 F(float u, float outM, float y) => P(FrontN + ax2 * u + n2 * outM, g + y);
            void Flat(float u, float y, float w, float h, Color col) => m.Box(F(u, 0.02f, y - h / 2), new float3(w, h, 0.06f), ax, n, col);
            foreach (float u in new[] { 1.4f, 2.6f, 8.6f, 9.8f })
            {
                Flat(u, 1.55f, PosterW + 0.06f, PosterH + 0.06f, GreyPaint);
                m.Face(face(Poster()), F(u, 0.06f, 1.55f), n, PosterW, PosterH, true, Soft);
            }
            const float door = 13.2f;
            Flat(door, 1.15f, 1.9f, 2.3f, DarkPaint);
            m.Face(face(Window()), F(door, 0.06f, 1.5f), n, 1.5f, 1f, true, Soft);
            const float fasciaY = 2.9f;
            m.Box(F(door - 1f + FasciaL / 2, 0.12f, fasciaY - FasciaH / 2), new float3(FasciaL, FasciaH, 0.24f), ax, n, YellowPaint, true);
            m.Face(face(Fascia()), F(door - 1f + FasciaL / 2, 0.25f, fasciaY), n, FasciaL, FasciaH, true, Soft);
            m.Box(F(door - 1f + FasciaL + 1.2f, 0.12f, fasciaY - FasciaH / 2), new float3(2.4f, FasciaH, 0.24f), ax, n, RedPaint, true);
            for (int i = 0; i < 3; i++)
            {
                float u = door + 2.2f + i * (WindowW + 0.12f);
                m.Face(face(Window()), F(u, 0.03f, SillH + 0.1f + WindowH / 2), n, WindowW, WindowH, true, Soft);
                m.Face(face(i == 1 ? Sill("VELKOMMEN TIL", "BOLLELAND") : Sill("ESPA BOLLER", "VERDENS BESTE")), F(u, 0.03f, 0.08f + SillH / 2), n, WindowW, SillH, true, Soft);
            }
            Flat(door + 9.4f, 1.05f, 1f, 2.1f, GreyPaint);

            // the bun stand: a yellow table, three trays, eight buns on each
            var stand = FrontN + ax2 * StandAt + n2 * StandOut;
            m.Box(P(stand, g), StandSize, ax, n, YellowPaint);
            m.Face(face(Sill("ESPA BOLLER", "VERDENS BESTE")), P(stand, g + StandSize.y / 2) + n * (StandSize.z / 2 + 0.005f), n, StandSize.x * 0.92f, StandSize.y * 0.8f, true, Soft);
            for (int t = -1; t <= 1; t++)
            {
                var tray = stand + ax2 * (t * 0.7f);
                m.Box(P(tray, g + StandSize.y), new float3(0.62f, 0.03f, 0.6f), ax, n, WoodPaint);
                for (int k = 0; k < 8; k++) m.Dome(P(tray + ax2 * ((k % 4 - 1.5f) * 0.145f) + n2 * (k / 4 * 0.24f - 0.12f), g + StandSize.y + 0.03f), 0.068f, 0.06f, BunPaint);
            }
            Solid(stand, StandSize, ax, g);

            // yellow bins at the front and under the board
            void Bin(float2 at, float3 along, float3 outward)
            {
                var size = new float3(0.5f, 1.05f, 0.45f);
                m.Box(P(at, g), size, along, outward, YellowPaint);
                m.Box(P(at, g + size.y), new float3(0.54f, 0.06f, 0.49f), along, outward, DarkPaint);
                Solid(at, size, along, g);
            }
            Bin(FrontN + ax2 * 11.4f + n2 * 0.4f, ax, n); Bin(FrontN + ax2 * 21.6f + n2 * 0.4f, ax, n);

            // the board on the north wall
            var ex = math.normalize(NorthW - NorthE); var en = new float2(ex.y, -ex.x);
            float3 bx = new float3(ex.x, 0, ex.y), bn = new float3(en.x, 0, en.y);
            var mid = NorthE + ex * 5.4f;
            m.Box(P(mid + en * 0.03f, g + 1.2f), new float3(BoardW + 0.05f, BoardH + 0.05f, 0.06f), bx, bn, GreyPaint);
            m.Face(face(Board()), P(mid + en * 0.065f, g + 1.225f + BoardH / 2), bn, BoardW, BoardH, true, Soft);
            Bin(NorthE + ex * 2.2f + en * 0.4f, bx, bn); Bin(NorthE + ex * 6.6f + en * 0.4f, bx, bn);

            // on the pump roof: "St1" at its corner nearest the E6 and the slip road, on both sides, and 24t over it, read from the south and the north
            var roof = canopy.Roof == null ? null : (world.BuildingsAt(canopy.Centre) ?? set).Landmarks.Find(p => p.Id == canopy.Roof.Id);
            if (roof == null) return;
            var cAx = canopy.Axis.y > 0 ? -canopy.Axis : canopy.Axis;   // to the south
            var cSide = new double2(cAx.y, -cAx.x);                     // to the west: the E6
            float3 south = new float3((float)cAx.x, 0, (float)cAx.y), west = new float3((float)cSide.x, 0, (float)cSide.y);
            var c0 = new float3((float)(canopy.Centre.E - origin.E), roof.Top - Buildings.CanopySlab + ShopRules.CanopySlab / 2 + 0.1f, (float)(canopy.Centre.N - origin.N));
            void Plate(float3 at, float3 along, float3 outward)
            {
                m.Box(at + outward * 0.06f - up * (St1H / 2 + 0.02f), new float3(St1W + 0.04f, St1H + 0.04f, 0.14f), along, outward, Hex(0xE9E9E6, 0f), true);
                m.Face(face(St1()), at + outward * 0.135f, outward, St1W, St1H, true, Soft);
            }
            Plate(c0 + west * canopy.HalfDepth + south * (canopy.HalfLength - 2.2f), south, west);
            Plate(c0 + west * canopy.HalfDepth - south * (canopy.HalfLength - 2.2f), south, west);
            var day = c0 + west * (canopy.HalfDepth - 1.6f) - south * (canopy.HalfLength - 4f);
            float top = roof.Top + 0.75f;
            foreach (float k in new[] { -0.8f, 0.8f }) m.Box(new float3(day.x, roof.Top, day.z) + west * k, new float3(0.1f, 0.8f, 0.1f), west, south, DarkPaint);
            m.Box(new float3(day.x, top, day.z), new float3(DayW + 0.06f, DayH + 0.06f, 0.16f), west, south, DarkPaint, true);
            foreach (float k in new[] { -1f, 1f }) m.Face(face(Day()), new float3(day.x, top + 0.03f + DayH / 2, day.z) + south * k * 0.085f, south * k, DayW, DayH, true, Soft);
        }

        /// <summary>The pumps' yellow foot with a red corner, round the ordinary pump at <paramref name="foot"/>.</summary>
        public static void PumpSkirt(ShopMesh m, float3 foot, float3 ax, float3 az)
        {
            var s = ShopRules.PumpSize;
            m.Box(foot, new float3(s.x + 0.03f, 0.75f, s.z + 0.03f), ax, az, YellowPaint);
            m.Box(foot + new float3(0, 0.75f, 0), new float3(s.x + 0.03f, 0.07f, s.z + 0.03f), ax, az, RedPaint);
        }
    }
}
