using System;
using System.Collections.Generic;
using System.Globalization;
using Rally.Geo;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.World
{
    public enum PlateShape : byte { Rect, Disc, TriangleUp, TriangleDown, Octagon, Diamond, ArrowRight, ArrowLeft }

    /// <summary>What one plate looks like: its outline (the mesh is cut to it), real size and how to paint its face.</summary>
    public sealed class SignDesign
    {
        /// <summary>Identical faces share one atlas cell: the sign code plus whatever text / speed is on it.</summary>
        public string Key;
        public PlateShape Shape;
        public float WidthMm, HeightMm, CornerMm;
        /// <summary>Underskilt (8xx): hangs directly under the sign above it.</summary>
        public bool Supplementary;
        public Action<SignCanvas> Paint;
        /// <summary>
        /// Lettering that is no part of the face (570.2, the distance to an exit): the characters, each a cell of <see cref="SignCatalog.Digits"/>, centred at (x, y) mm and
        /// <see cref="LetterMm"/> tall. A long tunnel has up to 306 different distances within 2 km: a face each was three pages of 21 MB, so all share two faces and one strip.
        /// </summary>
        public string Letters; public float2 LettersAt; public float LetterMm;

        /// <summary>The plate outline in millimetres, y down from the top-left of its box, counter-clockwise on the face.</summary>
        public List<float2> Outline()
        {
            float w = WidthMm, h = HeightMm;
            var o = new List<float2>();
            switch (Shape)
            {
                case PlateShape.Disc:
                    for (int i = 0; i < 48; i++) { float a = -i * math.PI * 2 / 48; o.Add(new float2(w / 2 + math.cos(a) * w / 2, h / 2 + math.sin(a) * h / 2)); }
                    return o;
                case PlateShape.TriangleUp: return Rounded(new[] { new float2(w / 2, 0), new float2(0, h), new float2(w, h) }, CornerMm);
                case PlateShape.TriangleDown: return Rounded(new[] { new float2(0, 0), new float2(w / 2, h), new float2(w, 0) }, CornerMm);
                case PlateShape.Diamond: return Rounded(new[] { new float2(w / 2, 0), new float2(0, h / 2), new float2(w / 2, h), new float2(w, h / 2) }, CornerMm);
                case PlateShape.Octagon:
                    for (int i = 0; i < 8; i++) { float a = -(math.PI / 8 + i * math.PI / 4); o.Add(new float2(w / 2 + math.cos(a) * w / 2 / math.cos(math.PI / 8), h / 2 + math.sin(a) * h / 2 / math.cos(math.PI / 8))); }
                    return o;
                case PlateShape.ArrowRight:
                case PlateShape.ArrowLeft:
                {
                    float tip = h * 0.42f;
                    var pts = new[] { new float2(0, 0), new float2(0, h), new float2(w - tip, h), new float2(w, h / 2), new float2(w - tip, 0) };
                    if (Shape == PlateShape.ArrowLeft) for (int i = 0; i < pts.Length; i++) pts[i].x = w - pts[i].x;
                    if (Shape == PlateShape.ArrowLeft) Array.Reverse(pts);
                    return Rounded(pts, CornerMm);
                }
                default: return Rounded(new[] { new float2(0, 0), new float2(0, h), new float2(w, h), new float2(w, 0) }, CornerMm);
            }
        }

        /// <summary>Corners replaced by arcs of radius r (convex outlines).</summary>
        static List<float2> Rounded(IReadOnlyList<float2> pts, float r)
        {
            var o = new List<float2>();
            if (r <= 0) { o.AddRange(pts); return o; }
            int n = pts.Count;
            for (int i = 0; i < n; i++)
            {
                float2 p = pts[i], a = math.normalize(pts[(i + n - 1) % n] - p), b = math.normalize(pts[(i + 1) % n] - p);
                float half = math.acos(math.clamp(math.dot(a, b), -1, 1)) / 2;
                float t = r / math.tan(half);
                float2 centre = p + math.normalize(a + b) * (r / math.sin(half));
                float2 s = p + a * t, e = p + b * t;
                float a0 = math.atan2(s.y - centre.y, s.x - centre.x), a1 = math.atan2(e.y - centre.y, e.x - centre.x);
                float da = a1 - a0;
                while (da > math.PI) da -= 2 * math.PI;
                while (da < -math.PI) da += 2 * math.PI;
                for (int k = 0; k <= 5; k++) { float an = a0 + da * k / 5; o.Add(centre + new float2(math.cos(an), math.sin(an)) * r); }
            }
            return o;
        }
    }

    /// <summary>
    /// Norwegian sign designs (skiltnormalen, håndbok N300) for the NVDB sign codes the game draws: speed limits and their
    /// ends and zones, warning triangles (white with a red border, black pictograms), yield / stop / priority road,
    /// prohibitions, mandatory blue discs, blue information squares, yellow direction signs with road-number shields,
    /// place and street names, supplementary plates and obstacle markers. Sizes are the "middels" plates (Liten ⅔, Stor
    /// 4⁄3). Codes without a design return null: such a plate is not drawn rather than drawn wrongly.
    /// </summary>
    public static class SignCatalog
    {
        public static readonly Color Red = Hex(0xC8102E), Blue = Hex(0x0A4F9E), White = Hex(0xF6F6F2), Black = Hex(0x161616),
            Yellow = Hex(0xF7C600), Green = Hex(0x00703C), Grey = Hex(0x8C8C8A), Orange = Hex(0xE87722);

        static Color Hex(int rgb) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, 1f);

        /// <summary>Text heights (cap height, mm) of the lettering on text plates.</summary>
        public const float DirectionCap = 100f, NameCap = 120f, PlateCap = 70f;

        /// <summary>
        /// One plate for each design the catalog draws (code, NVDB Tekst, label): the sign sheets (Editor/SignFacesSheet)
        /// and the tests go through all of them, in every size.
        /// </summary>
        public static readonly (string code, string text, string label)[] Samples =
        {
            ("362.30", null, null), ("362.50", null, null), ("362.80", null, null), ("362.100", null, null), ("364.60", null, null),
            ("366", "30", null), ("368", "30", null),
            ("100.1", null, null), ("100.2", null, null), ("102.1", null, null), ("102.2", null, null), ("104", null, null), ("106.1", null, null),
            ("108", null, null), ("109", null, null), ("110", null, null), ("112", null, null), ("122", null, null), ("124", null, null),
            ("126", null, null), ("132", null, null), ("140", null, null), ("142", null, null), ("144", null, null), ("146.1", null, null),
            ("146.2", null, null), ("150", null, null), ("152", null, null), ("156", null, null), ("210", null, null),
            ("202", null, null), ("204", null, null), ("206", null, null), ("208", null, null),
            ("302", null, null), ("306", null, null), ("306.1", null, null), ("306.5", null, null), ("306.8", null, null),
            ("312", null, null), ("314", "3,8 m", null), ("316", null, null), ("318", null, null), ("320", "6t", null), ("334", null, null),
            ("336", null, null), ("370", null, null), ("372", null, null), ("376", null, null), ("378", null, null),
            ("402.1", null, null), ("402.4", null, null), ("404.1", null, null), ("404.2", null, null), ("406", null, null),
            ("512", null, null), ("516", null, null), ("518", null, null), ("520", null, null), ("522", null, null), ("524", null, null),
            ("526.1", null, null), ("526.2", null, null), ("527.1", null, null), ("527.3", null, null), ("552", null, null), ("556.1", null, null),
            ("570.1H", null, null), ("570.1V", null, null), ("570.2H", "150m", null), ("570.2V", "250 m", null), ("605", null, null), ("606", null, null),
            ("335", null, null), ("555", null, null), ("600", "@605@@606@", null), ("600", "@606@605", null), ("601", "Radio P1 88,7", null), ("601", null, null), ("U604", null, null),
            ("914V", null, null), ("914H", null, null), ("916", "@34@9@@km@@44@2", null),
            ("711.H90", "Knarrlagsund@31@", null), ("711.V90", "@723.15@$714$Fillan", null), ("711.R", "Sandstad", null),
            ("713.H", "@723.15@$520$Sauda 3@31@", null), ("713.V", "@650.40@Fjord & Fjell@610.1@Bunker Oil@31@", null), ("713.H", "Åbødalen @31@", null),
            ("723.15", "@723.15@$520$", "Vegnummer for nummerert fylkesveg"), ("723.11", "@E134@", "Vegnummer for europaveg"), ("723.15", "714", null),
            ("727", "Hitra", null), ("727.1", "Knarrlagsund", null), ("729", "Saudavegen", null),
            ("802", "150 m", null), ("804", "Hitra", null), ("806", "Gjelder ikke buss", null), ("807.3", null, null), ("807.6", null, null),
            ("808.115", null, "Ferist"), ("828.1", null, null), ("828.2", null, null), ("828.3", null, null),
            ("902V", null, null), ("902H", null, null), ("904V", null, null), ("904H", null, null), ("906V", null, null), ("906H", null, null), ("906VH", null, null),
        };

        static float SizeFactor(SignSize s) => s == SignSize.Small ? 2f / 3f : s == SignSize.Large ? 4f / 3f : 1f;

        /// <summary>
        /// The design for a plate, or null when the code has none. <paramref name="zoneKmh"/> is the NVDB speed limit at the
        /// plate (366 / 368 zone signs carry no number of their own); 0 when unknown.
        /// </summary>
        public static SignDesign For(SignPlate p, int zoneKmh = 0)
        {
            // One design for every plate that looks the same (its key and size say all there is to see: SignAtlas.KeyOf): a town has thousands of plates and a few
            // hundred faces, each plate's own design, key and painter were ~3 MB in central Oslo (2026-12-27).
            var d = Make(p, zoneKmh);
            if (d == null) return null;
            var look = (d.Key, d.WidthMm, d.HeightMm, d.CornerMm, d.Shape, d.Supplementary, d.Letters);
            if (made.TryGetValue(look, out var same)) return same;
            if (made.Count >= 4096) made.Clear();
            return made[look] = d;
        }
        static readonly Dictionary<(string, float, float, float, PlateShape, bool, string), SignDesign> made = new Dictionary<(string, float, float, float, PlateShape, bool, string), SignDesign>();

        static SignDesign Make(SignPlate p, int zoneKmh)
        {
            var code = p.Code ?? p.Number;
            if (string.IsNullOrEmpty(code)) return null;
            float k = SizeFactor(p.Size);
            string family = code.Split('.')[0];
            if (family == "U604") return Square("U604", 600 * k, c => Service(c, 604));   // the older telephone sign
            string sub = code.Length > family.Length + 1 ? code.Substring(family.Length + 1) : "";
            if (!int.TryParse(family.TrimEnd('V', 'H', 'E', 'M'), NumberStyles.Integer, CultureInfo.InvariantCulture, out int n)) return null;
            string side = family.Length > 0 && !char.IsDigit(family[family.Length - 1]) ? family.Substring(3) : "";
            string text = Clean(p.Text);
            switch (n)
            {
                case 362:
                {
                    int kmh = p.SpeedKmh;
                    if (kmh <= 0) return null;
                    float d = 700 * k;
                    return Disc($"362.{kmh}", d, c => SpeedLimit(c, kmh));
                }
                case 364:
                {
                    if (!int.TryParse(sub, out int kmh)) return null;
                    return Disc($"364.{kmh}", 700 * k, c => EndSpeedLimit(c, kmh));
                }
                case 366: case 368:
                {
                    int kmh = ZoneText(text) is int tk && tk > 0 ? tk : zoneKmh > 0 ? zoneKmh : 30;   // "30" / "366.30" on the plate wins
                    bool end = n == 368;
                    return new SignDesign { Key = $"{n}.{kmh}", Shape = PlateShape.Rect, WidthMm = 600 * k, HeightMm = 840 * k, CornerMm = 30 * k, Paint = c => Zone(c, kmh, end) };
                }
                case 202: return new SignDesign { Key = "202", Shape = PlateShape.TriangleDown, WidthMm = 900 * k, HeightMm = 900 * k * 0.866f, CornerMm = 40 * k, Paint = Yield };
                case 204: return new SignDesign { Key = "204", Shape = PlateShape.Octagon, WidthMm = 800 * k, HeightMm = 800 * k, Paint = Stop };
                case 206: case 208:
                    return new SignDesign { Key = n.ToString(), Shape = PlateShape.Diamond, WidthMm = 700 * k, HeightMm = 700 * k, CornerMm = 20 * k, Paint = c => Priority(c, n == 208) };
                case 302: return Disc("302", 600 * k, NoEntry);
                case 306:
                    if (sub == "8") return Disc("306.8", 600 * k, NoWalkersOrCycles);
                    return sub == "1" || sub == "5" || sub == "" ? Disc($"306.{sub}", 600 * k, c => Prohibited(c, sub == "5", sub == "1")) : null;
                case 336: return Disc("336", 600 * k, EndNoOvertaking);
                case 376: case 378:
                    return new SignDesign { Key = n.ToString(), Shape = PlateShape.Rect, WidthMm = 600 * k, HeightMm = 840 * k, CornerMm = 30 * k, Paint = c => ParkingZone(c, n == 378) };
                case 402:
                    return sub == "1" || sub == "4" ? Disc($"402.{sub}", 600 * k, c => Ahead(c, sub == "4")) : null;
                case 312: case 314: case 316: case 318: case 320:
                {
                    string t = text ?? (n == 312 ? "2,5 m" : n == 314 ? "3,5 m" : n == 316 ? "12 m" : n == 318 ? "12 t" : "8 t");
                    t = LimitText(t, n == 318 || n == 320 ? "t" : "m");
                    return Disc($"{n}|{t}", 600 * k, c => Limit(c, t, n == 314));
                }
                case 334: return Disc("334", 600 * k, NoOvertaking);
                case 335: return Disc("335", 600 * k, NoOvertakingByLorries);
                case 370: case 372: return Disc(n.ToString(), 600 * k, c => NoStopping(c, n == 370));
                case 404: return sub == "1" || sub == "2" ? Disc($"404.{sub}", 600 * k, c => KeepSide(c, sub == "2")) : null;
                case 406: return Disc("406", 600 * k, Roundabout);
                case 512: return new SignDesign { Key = "512", Shape = PlateShape.Rect, WidthMm = 700 * k, HeightMm = 450 * k, CornerMm = 25 * k, Paint = BusStop };
                case 516: return Square("516", 600 * k, Crossing);
                // 518–522 are information signs in Norway: blue squares (not the round mandatory signs of other countries)
                case 518: return Square("518", 600 * k, c => Footpath(c, false, true));
                case 520: return Square("520", 600 * k, c => Footpath(c, true, false));
                case 522: return Square("522", 600 * k, c => Footpath(c, true, true));
                case 524: return Square("524", 600 * k, c => { BlueField(c); c.Text("M", c.WidthMm / 2, c.HeightMm / 2, c.WidthMm * 0.62f, White); });
                // 526.1 stands across the road (faces the traffic): a tall plate, arrow up; 526.2 along it: a wide plate, arrow sideways
                case 526:
                    if (sub == "1") return new SignDesign { Key = "526.1", Shape = PlateShape.Rect, WidthMm = 400 * k, HeightMm = 600 * k, CornerMm = 20 * k, Paint = OneWayAlong };
                    return new SignDesign { Key = "526.2", Shape = PlateShape.Rect, WidthMm = 800 * k, HeightMm = 500 * k, CornerMm = 20 * k, Paint = OneWayAcross };
                case 527: return sub == "1" || sub == "3" ? Square($"527.{sub}", 600 * k, c => DeadEnd(c, sub == "3")) : null;
                case 552: return Square("552", 600 * k, c => { BlueField(c); c.Text("P", c.WidthMm / 2, c.HeightMm / 2, c.WidthMm * 0.62f, White); });
                case 555: return new SignDesign { Key = "555", Shape = PlateShape.Rect, WidthMm = 600 * k, HeightMm = 800 * k, CornerMm = 30 * k, Paint = Bay };
                case 556: return Square("556", 600 * k, SpeedCamera);
                case 570:
                {
                    // tunnel emergency exit: 570.1 a square at the exit, 570.2 a wide arrow plate with the distance
                    bool left = sub.EndsWith("V", System.StringComparison.Ordinal);
                    if (sub.StartsWith("1", System.StringComparison.Ordinal)) return Square($"570.1{(left ? "V" : "H")}", 600 * k, c => EmergencyExit(c, left));
                    // N300 figure 3.21: 715 x 208, 825 x 240 and 1100 x 320 mm.
                    float h = p.Size == SignSize.Small ? 208 : p.Size == SignSize.Large ? 320 : 240, w = h * 825 / 240;
                    return new SignDesign
                    {
                        Key = $"570.2{(left ? "V" : "H")}", Shape = left ? PlateShape.ArrowLeft : PlateShape.ArrowRight, WidthMm = w, HeightMm = h, CornerMm = h * 0.05f, Paint = c => ExitDistance(c, left),
                        Letters = Distance(p.Text), LettersAt = new float2(w * (left ? 0.61f : 0.39f), h * 0.73f), LetterMm = h * 0.25f,
                    };
                }
                case 600: return Services(p.Text, k);
                case 601: return Radio(text, k);
                case 605: case 606: return Square(n.ToString(), 600 * k, c => Service(c, n));
                case 711:
                {
                    var lines = DestinationLines(p.Text);
                    if (lines.Count == 0) return null;
                    return TableSign(code + "|" + p.Text, lines, sub.StartsWith("H", System.StringComparison.Ordinal) ? 1 : sub.StartsWith("V", System.StringComparison.Ordinal) ? -1 : 0);
                }
                case 713:
                {
                    var lines = DestinationLines(p.Text);
                    if (lines.Count == 0) return null;
                    bool left = sub.StartsWith("V", System.StringComparison.Ordinal);
                    return DirectionSign(code + "|" + p.Text, lines, left);
                }
                case 723: return RouteShield(code, p.Label, p.Text);
                case 727:   // 727.1 place name: white on blue
                    return text == null ? null : sub == "1" ? NamePlate($"727.1|{text}", text, Blue, White, NameCap) : NamePlate($"727|{text}", text, Yellow, Black, NameCap);
                case 729: return text == null ? null : NamePlate($"729|{text}", text, White, Black, PlateCap * 1.3f);
                case 804:
                {
                    if (text == null) return null;
                    var d = NamePlate($"804|{text}", text, White, Black, PlateCap);
                    d.Supplementary = true;
                    return d;
                }
                case 807:
                    if (sub != "3" && sub != "6") return null;
                    return new SignDesign { Key = $"807.{sub}", Shape = PlateShape.Rect, WidthMm = 600 * k, HeightMm = 300 * k, CornerMm = 15 * k, Supplementary = true, Paint = c => SymbolPlate(c, sub == "3") };
                case 828:
                    if (sub != "1" && sub != "2" && sub != "3") return null;
                    return new SignDesign { Key = $"828.{sub}", Shape = PlateShape.Rect, WidthMm = 280 * k, HeightMm = 630 * k, CornerMm = 10 * k, Supplementary = true, Paint = c => Extent(c, sub) };
                case 802: case 806: case 808:
                {
                    string t = text ?? (n == 808 ? LabelText(p.Label) : null);
                    if (string.IsNullOrEmpty(t)) return null;
                    var d = NamePlate($"{n}|{t}", t, White, Black, PlateCap);
                    d.Supplementary = true;
                    return d;
                }
                case 914:
                {
                    bool left = side.StartsWith("V", System.StringComparison.Ordinal);
                    return new SignDesign { Key = $"914{(left ? "V" : "H")}", Shape = PlateShape.Rect, WidthMm = 150, HeightMm = 1000, Paint = c => TunnelMarker(c, left) };
                }
                case 916:
                {
                    // "3 km 1", "@34@3@@km@@44@1" (34 and 44 are the arrows): the way ahead and the way back; a third have no figures registered, and none are made up.
                    var km = System.Text.RegularExpressions.Regex.Match(p.Text ?? "", @"^\s*(?:@34@)?\s*(\d{1,2})\s*@*\s*km\s*@*\s*(?:44@)?\s*(\d{1,2})\D*$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                    if (!km.Success) return null;
                    string on = km.Groups[1].Value, back = km.Groups[2].Value;
                    return new SignDesign { Key = $"916|{on}|{back}", Shape = PlateShape.Rect, WidthMm = 600 * k, HeightMm = 780 * k, CornerMm = 40 * k, Paint = c => TunnelDistances(c, on, back) };
                }
                case 902: case 904:
                {
                    bool left = side.StartsWith("V", System.StringComparison.Ordinal);
                    float w = (n == 902 ? 500 : 400) * k, h = (n == 902 ? 700 : 400) * k;
                    return new SignDesign { Key = $"{n}{(left ? "V" : "H")}", Shape = PlateShape.Rect, WidthMm = w, HeightMm = h, CornerMm = 15 * k, Paint = c => Chevron(c, left, n == 902) };
                }
                case 906:
                {
                    bool left = side.StartsWith("V", System.StringComparison.Ordinal) && !side.Contains("H"), both = side.Contains("V") && side.Contains("H");
                    string v = both ? "VH" : left ? "V" : "H";
                    return new SignDesign { Key = "906" + v, Shape = PlateShape.Rect, WidthMm = 300 * k, HeightMm = 1000 * k, CornerMm = 10 * k, Paint = c => ObstacleMarker(c, v) };
                }
                case 210: return Warning("210", k, c => WarningSymbol(c, 210, sub));
            }
            if (n >= 100 && n < 200) return Warning($"{n}.{sub}", k, c => WarningSymbol(c, n, sub));
            return null;
        }

        /// <summary>
        /// The text to print on a plain plate: NVDB's markup dropped (symbols between @…@, "@@" = a new line, $…$ shield
        /// numbers kept), lines joined by '\n'; null for none or a placeholder ("N/A", "???", "xxxx", "Se dokumentasjon").
        /// </summary>
        static string Clean(string t)
        {
            if (string.IsNullOrWhiteSpace(t)) return null;
            t = SignText.Plain(t.Trim(), "\n");
            if (t == null || t == "N/A" || t.StartsWith("Se dok", StringComparison.OrdinalIgnoreCase)) return null;
            bool any = false, allX = true;
            foreach (var ch in t) { if (char.IsLetterOrDigit(ch)) { any = true; if (ch != 'x' && ch != 'X') allX = false; } }
            return !any || allX ? null : t;
        }

        /// <summary>A limit plate's value as the sign prints it: "5" → "5 t", "6t" → "6 t", "4.2 m" → "4,2 m", "Høyde 4,4 meter" → "4,4 m".</summary>
        static string LimitText(string t, string unit)
        {
            var b = new System.Text.StringBuilder();
            foreach (var ch in t) { if (char.IsDigit(ch)) b.Append(ch); else if ((ch == ',' || ch == '.') && b.Length > 0) b.Append(','); else if (b.Length > 0) break; }
            var num = b.ToString().TrimEnd(',');
            return num.Length == 0 ? t : num + " " + unit;
        }

        /// <summary>"Gjelder ikke buss/Gjeld ikkje buss" → "Gjelder ikke buss"; "Ferist" → "Ferist"; parenthesised placeholders dropped.</summary>
        static string LabelText(string label)
        {
            if (string.IsNullOrEmpty(label)) return null;
            var t = label.Split('/')[0].Trim();
            return t.Contains("(") ? null : t;
        }

        static SignDesign Disc(string key, float d, Action<SignCanvas> paint)
            => new SignDesign { Key = key, Shape = PlateShape.Disc, WidthMm = d, HeightMm = d, Paint = paint };

        static SignDesign Square(string key, float s, Action<SignCanvas> paint)
            => new SignDesign { Key = key, Shape = PlateShape.Rect, WidthMm = s, HeightMm = s, CornerMm = s * 0.05f, Paint = paint };

        static SignDesign Warning(string key, float k, Action<SignCanvas> paint)
            => new SignDesign { Key = key, Shape = PlateShape.TriangleUp, WidthMm = 900 * k, HeightMm = 900 * k * 0.866f, CornerMm = 40 * k, Paint = paint };

        // ---- symbols drawn in the JS game's 256-pixel sign frame (legacy-js/src/signs.js) ------------------------

        /// <summary>Maps the 256-px canvas of signs.js onto a plate: x' = ox + x·s, y' = oy + y·s.</summary>
        readonly struct Frame
        {
            readonly SignCanvas c; readonly float s, ox, oy; readonly bool mirror; readonly float w;
            public Frame(SignCanvas c, float s, float ox, float oy, bool mirror = false) { this.c = c; this.s = s; this.ox = ox; this.oy = oy; this.mirror = mirror; w = c.WidthMm; }
            public float2 P(float x, float y) => new float2(mirror ? w - (ox + x * s) : ox + x * s, oy + y * s);
            public float L(float v) => v * s;
            List<float2> Pts(float[] xy) { var l = new List<float2>(xy.Length / 2); for (int i = 0; i + 1 < xy.Length; i += 2) l.Add(P(xy[i], xy[i + 1])); return l; }
            public void Stroke(float width, Color col, params float[] xy) => c.Stroke(Pts(xy), L(width), col);
            public void Poly(Color col, params float[] xy) => c.Polygon(Pts(xy), col);
            public void PolyR(Color col, float r, params float[] xy) => c.Polygon(Pts(xy), col, L(r));
            public void Arrow(float width, Color col, params float[] xy) => c.Arrow(Pts(xy), L(width), L(width) * 2.1f, col);
            public void Disc(float x, float y, float r, Color col) { var p = P(x, y); c.Circle(p.x, p.y, L(r), col); }
            public void Ring(float x, float y, float r, float width, Color col) { var p = P(x, y); c.Ring(p.x, p.y, L(r + width / 2), L(width), col); }
            public void Rect(float x, float y, float rw, float rh, float r, Color col)
            {
                var a = P(x, y); var b = P(x + rw, y + rh);
                c.Rect(math.min(a.x, b.x), math.min(a.y, b.y), math.abs(b.x - a.x), math.abs(b.y - a.y), L(r), col);
            }
            public void Text(string t, float x, float y, float cap, Color col, float maxW = 1e9f) { var p = P(x, y); c.Text(t, p.x, p.y, L(cap), col, true, L(maxW)); }
        }

        /// <summary>Warning-triangle frame: the JS pictogram box (≈ 80…180 × 96…206 px) centred in the white field.</summary>
        static Frame TriangleFrame(SignCanvas c, bool mirror = false)
        {
            float s = c.WidthMm / 232f * 0.86f;
            return new Frame(c, s, c.WidthMm / 2 - 128 * s, c.HeightMm * 0.64f - 158 * s, mirror);
        }

        /// <summary>Disc frame: the JS disc (centre 128, radius 120) on the plate.</summary>
        static Frame DiscFrame(SignCanvas c) { float s = c.WidthMm / 240f; return new Frame(c, s, c.WidthMm / 2 - 128 * s, c.HeightMm / 2 - 128 * s); }

        // ---- families ------------------------------------------------------------------------------------------

        static void RedDisc(SignCanvas c, Color inner, float ring = 0.1f)
        {
            float r = c.WidthMm / 2;
            c.Fill(Red);
            c.Circle(r, r, r * (1 - ring * 2), inner);
        }

        static void SpeedLimit(SignCanvas c, int kmh)
        {
            float d = c.WidthMm, r = d / 2;
            RedDisc(c, White, 0.105f);
            string t = kmh.ToString(CultureInfo.InvariantCulture);
            c.Text(t, r, r, d * (t.Length > 2 ? 0.34f : 0.42f), Black, true, d * 0.64f);
        }

        static void EndSpeedLimit(SignCanvas c, int kmh)
        {
            float d = c.WidthMm, r = d / 2;
            c.Fill(Black);
            c.Circle(r, r, r - d * 0.012f, White);
            string t = kmh.ToString(CultureInfo.InvariantCulture);
            c.Text(t, r, r, d * (t.Length > 2 ? 0.34f : 0.42f), Grey, true, d * 0.64f);
            for (int i = -2; i <= 2; i++)
            {
                float o = i * d * 0.075f;
                c.Line(r - d * 0.36f + o, r + d * 0.36f + o, r + d * 0.36f + o, r - d * 0.36f + o, d * 0.014f, Black);
            }
        }

        /// <summary>366 / 368: "Sone" over a speed-limit disc on a white plate; the end is grey, crossed by three stripes.</summary>
        static void Zone(SignCanvas c, int kmh, bool end)
        {
            float w = c.WidthMm, h = c.HeightMm;
            ZonePlate(c, end);
            float r = w * 0.4f, cx = w / 2, cy = h * 0.6f;
            var ink = end ? Grey : Black;
            c.Circle(cx, cy, r, end ? Grey : Red);
            c.Circle(cx, cy, r * 0.79f, White);
            string t = kmh.ToString(CultureInfo.InvariantCulture);
            c.Text(t, cx, cy, r * (t.Length > 2 ? 0.66f : 0.82f), ink, true, r * 1.3f);
            if (end) ZoneStripes(c);
        }

        static void ZonePlate(SignCanvas c, bool end)
        {
            float w = c.WidthMm, h = c.HeightMm;
            c.Fill(Black);
            c.Rect(w * 0.02f, w * 0.02f, w * 0.96f, h - w * 0.04f, w * 0.04f, White);
            c.Text("Sone", w / 2, h * 0.15f, w * 0.17f, end ? Grey : Black, true, w * 0.85f);
        }

        static void ZoneStripes(SignCanvas c)
        {
            float w = c.WidthMm, h = c.HeightMm;
            for (int i = -1; i <= 1; i++) { float o = i * w * 0.06f; c.Line(w * 0.05f + o, h * 0.95f + o, w * 0.95f + o, h * 0.05f + o, w * 0.025f, Black); }
        }

        /// <summary>376 / 378 parking zone: "Sone" over a blue P square (378: grey, striped).</summary>
        static void ParkingZone(SignCanvas c, bool end)
        {
            float w = c.WidthMm, h = c.HeightMm;
            ZonePlate(c, end);
            c.Rect(w * 0.12f, h * 0.3f, w * 0.76f, w * 0.76f, w * 0.05f, end ? Grey : Blue);
            c.Text("P", w / 2, h * 0.3f + w * 0.38f, w * 0.55f, White);
            if (end) ZoneStripes(c);
        }

        static int? ZoneText(string text)
        {
            if (text == null) return null;
            int end = text.Length;
            while (end > 0 && !char.IsDigit(text[end - 1])) end--;
            int start = end;
            while (start > 0 && char.IsDigit(text[start - 1])) start--;
            return end > start && int.TryParse(text.Substring(start, end - start), out var v) && v >= 10 && v <= 90 && v % 10 == 0 ? v : (int?)null;
        }

        static void Yield(SignCanvas c)
        {
            float w = c.WidthMm, h = c.HeightMm;
            c.Fill(Red);
            var outer = new[] { new float2(0, 0), new float2(w / 2, h), new float2(w, 0) };
            c.Polygon(SignCanvas.Inset(outer, w * 0.14f), White, w * 0.02f);
        }

        static void Stop(SignCanvas c)
        {
            float d = c.WidthMm, r = d / 2;
            var o = new List<float2>();
            for (int i = 0; i < 8; i++) { float a = math.PI / 8 + i * math.PI / 4; o.Add(new float2(r + math.cos(a) * r / math.cos(math.PI / 8), r + math.sin(a) * r / math.cos(math.PI / 8))); }
            c.Fill(White);
            c.Polygon(SignCanvas.Inset(o, d * 0.03f), Red);
            c.Text("STOPP", r, r, d * 0.2f, White, true, d * 0.78f);
        }

        static void Priority(SignCanvas c, bool end)
        {
            float d = c.WidthMm, r = d / 2;
            c.Fill(Hex(0x3A3A3A));
            var dia = new[] { new float2(r, 0), new float2(0, r), new float2(r, d), new float2(d, r) };
            c.Polygon(SignCanvas.Inset(dia, d * 0.008f), White, d * 0.02f);
            c.Polygon(SignCanvas.Inset(dia, d * 0.13f), Yellow, d * 0.01f);
            if (end) for (int i = -2; i <= 2; i++) { float o = i * d * 0.07f; c.Line(d * 0.2f + o, d * 0.8f + o, d * 0.8f + o, d * 0.2f + o, d * 0.016f, Black); }
        }

        static void NoEntry(SignCanvas c)
        {
            float d = c.WidthMm, r = d / 2;
            c.Fill(Red);
            c.Rect(r - d * 0.36f, r - d * 0.085f, d * 0.72f, d * 0.17f, d * 0.01f, White);
        }

        static void Prohibited(SignCanvas c, bool truck, bool motorcycle = false)
        {
            RedDisc(c, White);
            var f = DiscFrame(c);
            if (!motorcycle) { Vehicle(f, 128, 172, truck, Black); return; }
            // 306.1 (motor vehicles): a car over a motorcycle
            Vehicle(f, 128, 128, false, Black);
            Motorcycle(f, 128, 196, Black);
        }

        static void Motorcycle(Frame f, float x, float y, Color col)
        {
            f.Disc(x - 28, y - 12, 13, col); f.Disc(x + 28, y - 12, 13, col);
            f.Disc(x - 28, y - 12, 5, White); f.Disc(x + 28, y - 12, 5, White);
            f.PolyR(col, 3, x - 22, y - 22, x - 8, y - 34, x + 18, y - 34, x + 30, y - 16, x - 18, y - 14);
            f.Disc(x + 2, y - 52, 7, col);
            f.Stroke(9, col, x + 2, y - 44, x + 6, y - 32);
            f.Stroke(6, col, x + 4, y - 40, x + 22, y - 36);
        }

        /// <summary>306.8: no pedestrians, cycles or small e-vehicles: a walker and a bicycle under a red bar.</summary>
        static void NoWalkersOrCycles(SignCanvas c)
        {
            float d = c.WidthMm, r = d / 2;
            RedDisc(c, White);
            var f = DiscFrame(c);
            Figure(f, 160, 70, 0.9f, true);
            Bicycle(f, 100, 196, Black);
            float a = r * 0.8f * 0.7071f;
            c.Line(r - a, r - a, r + a, r + a, d * 0.08f, Red);
        }

        /// <summary>336: end of no overtaking: grey cars, three black stripes on a white disc.</summary>
        static void EndNoOvertaking(SignCanvas c)
        {
            float d = c.WidthMm, r = d / 2;
            c.Fill(Black);
            c.Circle(r, r, r - d * 0.012f, White);
            var f = DiscFrame(c);
            CarFront(f, 94, Grey);
            CarFront(f, 162, Grey);
            for (int i = -1; i <= 1; i++) { float o = i * d * 0.06f; c.Line(r - d * 0.36f + o, r + d * 0.36f + o, r + d * 0.36f + o, r - d * 0.36f + o, d * 0.025f, Black); }
        }

        /// <summary>402.1 ahead only (arrow up), 402.4 turn right: white arrow on a blue disc.</summary>
        static void Ahead(SignCanvas c, bool right)
        {
            float d = c.WidthMm, r = d / 2;
            c.Fill(White);
            c.Circle(r, r, r - d * 0.012f, Blue);
            if (!right) { c.Arrow(new[] { new float2(r, d * 0.82f), new float2(r, d * 0.16f) }, d * 0.13f, d * 0.26f, White); return; }
            var pts = new List<float2> { new float2(d * 0.38f, d * 0.82f), new float2(d * 0.38f, d * 0.5f) };
            foreach (var q in SignCanvas.Arc(d * 0.56f, d * 0.5f, d * 0.18f, math.PI, math.PI * 1.5f, 10)) pts.Add(q);
            pts.Add(new float2(d * 0.82f, d * 0.32f));
            c.Arrow(pts, d * 0.13f, d * 0.26f, White);
        }

        static void Limit(SignCanvas c, string text, bool height)
        {
            float d = c.WidthMm, r = d / 2;
            RedDisc(c, White);
            c.Text(text, r, r, d * 0.2f, Black, true, d * 0.62f);
            if (height)
            {
                c.Polygon(new[] { new float2(r - d * 0.08f, d * 0.22f), new float2(r + d * 0.08f, d * 0.22f), new float2(r, d * 0.3f) }, Black);
                c.Polygon(new[] { new float2(r - d * 0.08f, d * 0.78f), new float2(r + d * 0.08f, d * 0.78f), new float2(r, d * 0.7f) }, Black);
            }
        }

        static void NoOvertaking(SignCanvas c)
        {
            RedDisc(c, White);
            var f = DiscFrame(c);
            CarFront(f, 94, Red);
            CarFront(f, 162, Black);
        }

        /// <summary>335: a red lorry beside a black car.</summary>
        static void NoOvertakingByLorries(SignCanvas c)
        {
            RedDisc(c, White);
            var f = DiscFrame(c);
            f.Rect(62, 78, 60, 88, 6, Red); f.Rect(68, 118, 48, 20, 3, White); f.Rect(62, 162, 13, 14, 2, Red); f.Rect(109, 162, 13, 14, 2, Red);
            CarFront(f, 164, Black);
        }

        static void NoStopping(SignCanvas c, bool cross)
        {
            float d = c.WidthMm, r = d / 2;
            c.Fill(Red);
            c.Circle(r, r, r * 0.8f, Blue);
            float a = r * 0.8f * 0.7071f;
            c.Line(r - a, r - a, r + a, r + a, d * 0.1f, Red);
            if (cross) c.Line(r + a, r - a, r - a, r + a, d * 0.1f, Red);
        }

        static void KeepSide(SignCanvas c, bool left)
        {
            float d = c.WidthMm, r = d / 2;
            c.Fill(Blue);
            float s = left ? -1 : 1;
            c.Arrow(new[] { new float2(r - s * d * 0.2f, r - d * 0.2f), new float2(r + s * d * 0.2f, r + d * 0.2f) }, d * 0.1f, d * 0.24f, White);
        }

        static void Roundabout(SignCanvas c)
        {
            float d = c.WidthMm, r = d / 2;
            c.Fill(Blue);
            for (int k = 0; k < 3; k++)
            {
                // counter-clockwise (right-hand traffic): on the plate (y down) that is decreasing angle
                float a0 = -k * 2 * math.PI / 3 - 0.25f, a1 = a0 - 1.45f;
                var arc = SignCanvas.Arc(r, r, d * 0.25f, a0, a1, 16);
                c.Arrow(arc, d * 0.07f, d * 0.15f, White);
            }
        }

        static void BlueField(SignCanvas c)
        {
            float s = c.WidthMm;
            c.Fill(White);
            c.Rect(s * 0.012f, s * 0.012f, s * 0.976f, c.HeightMm - s * 0.024f, s * 0.045f, Blue);
        }

        /// <summary>556 automatisk trafikkontroll: a white camera on a blue square (body, lens, viewfinder, lens hood to the right).</summary>
        static void SpeedCamera(SignCanvas c)
        {
            float s = c.WidthMm;
            BlueField(c);
            c.Rect(s * 0.3f, s * 0.31f, s * 0.15f, s * 0.1f, s * 0.02f, White);
            c.Rect(s * 0.17f, s * 0.38f, s * 0.52f, s * 0.3f, s * 0.04f, White);
            c.Rect(s * 0.67f, s * 0.44f, s * 0.16f, s * 0.18f, s * 0.02f, White);
            c.Circle(s * 0.43f, s * 0.53f, s * 0.1f, Blue);
            c.Circle(s * 0.43f, s * 0.53f, s * 0.06f, White);
        }

        /// <summary>512: a wide blue plate with a white bus seen from the side (blue windows and wheel arches).</summary>
        static void BusStop(SignCanvas c)
        {
            float w = c.WidthMm, h = c.HeightMm;
            c.Fill(White);
            c.Rect(w * 0.012f, w * 0.012f, w - w * 0.024f, h - w * 0.024f, w * 0.03f, Blue);
            c.Rect(w * 0.1f, h * 0.2f, w * 0.8f, h * 0.48f, h * 0.06f, White);
            for (int i = 0; i < 4; i++) c.Rect(w * (0.16f + i * 0.175f), h * 0.27f, w * 0.15f, h * 0.15f, h * 0.02f, Blue);
            foreach (var x in new[] { 0.27f, 0.72f }) { c.Circle(w * x, h * 0.68f, h * 0.13f, Blue); c.Circle(w * x, h * 0.68f, h * 0.1f, White); }
        }

        static void Crossing(SignCanvas c)
        {
            float s = c.WidthMm;
            BlueField(c);
            c.Polygon(new[] { new float2(s / 2, s * 0.1f), new float2(s * 0.09f, s * 0.86f), new float2(s * 0.91f, s * 0.86f) }, White, s * 0.02f);
            for (int i = 0; i < 4; i++) c.Rect(s * (0.26f + i * 0.13f), s * 0.76f, s * 0.08f, s * 0.05f, 0, Black);
            var f = new Frame(c, s / 256f * 0.95f, s / 2 - 128 * s / 256f * 0.95f, s * 0.02f);
            Figure(f, 132, 112, 1.0f, true);
        }

        /// <summary>518 walkers (adult and child), 520 bicycle, 522 both (walkers over the bicycle): white on a blue square.</summary>
        static void Footpath(SignCanvas c, bool bike, bool walker)
        {
            float d = c.WidthMm;
            BlueField(c);
            Frame At(float scale, float cx, float cy) { float sc = d / 256f * scale; return new Frame(c, sc, cx - 128 * sc, cy - 128 * sc); }
            if (walker && bike)
            {
                var f = At(0.8f, d * 0.5f, d * 0.3f);
                Figure(f, 110, 70, 1.4f, true, White); Figure(f, 160, 110, 0.95f, true, White);
                Bicycle(At(1.05f, d * 0.5f, d * 0.72f), 128, 166, White);
            }
            else if (walker) { var f = At(1f, d * 0.5f, d * 0.5f); Figure(f, 100, 52, 1.75f, true, White); Figure(f, 170, 108, 1.15f, true, White); }
            else Bicycle(At(1.75f, d * 0.5f, d * 0.5f), 128, 166, White);
        }

        /// <summary>527.1 dead end: a white stem under a red bar; 527.3 open to walkers and cycles: a bicycle over it.</summary>
        static void DeadEnd(SignCanvas c, bool cycles)
        {
            float s = c.WidthMm;
            BlueField(c);
            float barTop = cycles ? 0.5f : 0.17f;
            if (cycles)
            {
                float sc = s / 256f * 0.75f;
                Bicycle(new Frame(c, sc, s * 0.5f - 128 * sc, s * 0.2f - 128 * sc), 128, 166, White);
                c.Rect(s * 0.455f, s * 0.38f, s * 0.09f, s * 0.14f, 0, White);
            }
            c.Rect(s * 0.44f, s * (barTop + 0.1f), s * 0.12f, s * (0.9f - barTop - 0.1f), 0, White);
            c.Rect(s * 0.26f, s * (barTop - 0.01f), s * 0.48f, s * 0.14f, 0, White);
            c.Rect(s * 0.275f, s * barTop + s * 0.005f, s * 0.45f, s * 0.11f, 0, Red);
        }

        static readonly Color ExitGreen = Hex(0x00975A);

        /// <summary>570.1: a running figure towards a door, white on green.</summary>
        static void EmergencyExit(SignCanvas c, bool left)
        {
            float s = c.WidthMm;
            c.Fill(White);
            c.Rect(s * 0.02f, s * 0.02f, s * 0.96f, s * 0.96f, s * 0.04f, ExitGreen);
            float X(float x) => left ? s - x : x;
            c.Rect(math.min(X(s * 0.66f), X(s * 0.84f)), s * 0.16f, s * 0.18f, s * 0.68f, 0, White);
            float sc = s / 256f * 1.7f;
            Figure(new Frame(c, sc, s * 0.36f - 128 * sc, s * 0.22f - 30 * sc, left), 128, 40, 1f, true, White);
        }

        /// <summary>570.2: the way to the nearest exit on a green arrow plate: figure, arrow, door; the distance under the arrow is <see cref="SignDesign.Letters"/>.</summary>
        static void ExitDistance(SignCanvas c, bool left)
        {
            float w = c.WidthMm, h = c.HeightMm;
            c.Fill(White);
            var outline = new SignDesign { Shape = left ? PlateShape.ArrowLeft : PlateShape.ArrowRight, WidthMm = w, HeightMm = h, CornerMm = h * 0.05f }.Outline();
            c.Polygon(SignCanvas.Inset(outline, h * 0.04f), ExitGreen);
            float X(float x) => left ? w - x : x;
            float sc = h / 256f * 1.9f;
            Figure(new Frame(c, sc, w * 0.1f - 128 * sc, h * 0.15f - 30 * sc, left), 128, 40, 1f, true, White);
            c.Arrow(new[] { new float2(X(w * 0.2f), h * 0.3f), new float2(X(w * 0.52f), h * 0.3f) }, h * 0.07f, h * 0.17f, White);
            c.Rect(math.min(X(w * 0.58f), X(w * 0.64f)), h * 0.16f, w * 0.06f, h * 0.68f, 0, White);
        }

        /// <summary>"xx M til utgang", "150m", "@150 m@" → "150 m"; null without a number of metres.</summary>
        static string Distance(string text)
        {
            if (text == null) return null;
            var m = System.Text.RegularExpressions.Regex.Match(text, @"(\d+)\s*[mM](?:[VH]?\b)|^\s*@?(\d{2,4})@?\s*$");   // "150mV" too, and a bare number
            return m.Success ? (m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value) + " m" : null;
        }

        /// <summary>The characters of <see cref="SignDesign.Letters"/> in white on the exit signs' green, a cell each: <see cref="CellW"/> x <see cref="CellH"/> of the letter's height.</summary>
        public static readonly SignDesign Digits = new SignDesign { Key = "570.2 digits", Shape = PlateShape.Rect, WidthMm = 11 * 80 * CellW, HeightMm = 80 * CellH, Paint = c =>
        {
            c.Fill(ExitGreen);
            for (int i = 0; i < DigitChars.Length; i++) c.Text(DigitChars[i].ToString(), (i + 0.5f) * 80 * CellW, 40 * CellH, 80, White, true, 80 * 0.94f);
        } };
        public const string DigitChars = "0123456789m";
        public const float CellW = 1.05f, CellH = 1.3f;

        /// <summary>
        /// The designs that have a wall side, for a plate across the road with the wall to the reader's left or right: 570.1 runs towards the door in the wall it hangs on, 914's bars fall from
        /// the wall towards the road. (NVDB's V and H disagree with the plate's own side at 592 of 1 877 exit signs.) Seen from behind such a plate is the same shape, not a second front.
        /// </summary>
        public static SignDesign ForWall(SignDesign d, bool wallLeft)
        {
            if (!HasWallSide(d)) return d;
            bool exit = d.Key.StartsWith("570.1", StringComparison.Ordinal);
            return new SignDesign { Key = $"{(exit ? "570.1" : "914")}{(wallLeft ? "V" : "H")}", Shape = d.Shape, WidthMm = d.WidthMm, HeightMm = d.HeightMm, CornerMm = d.CornerMm, Paint = c => { if (exit) EmergencyExit(c, wallLeft); else TunnelMarker(c, wallLeft); } };
        }
        public static bool HasWallSide(SignDesign d) => d.Key.StartsWith("570.1", StringComparison.Ordinal) || d.Key.StartsWith("914", StringComparison.Ordinal);

        /// <summary>600: a blue plate with the symbols its text names ("@605@@606@", "SOS - SA", "600.21"): the emergency phone, the extinguisher and first aid; stacked, or side by side
        /// where the extinguisher comes first (N300 600.21V and H). Null for any other service sign: its places and distances have no design.</summary>
        static SignDesign Services(string text, float k)
        {
            var at = new List<(int at, int n)>();
            foreach (int n in new[] { 605, 606, 602 }) { int i = text?.IndexOf(n.ToString(), StringComparison.Ordinal) ?? -1; if (i >= 0) at.Add((i, n)); }
            if (at.Count == 0 && text != null && (text.StartsWith("SOS", StringComparison.OrdinalIgnoreCase) || text.StartsWith("600.21", StringComparison.Ordinal))) at.AddRange(new[] { (0, 605), (1, 606) });
            if (!at.Exists(a => a.n != 602)) return null;
            at.Sort();
            var ns = at.ConvertAll(a => a.n).ToArray(); bool wide = ns[0] == 606 && ns.Length > 1; float s = 400 * k;
            return new SignDesign { Key = "600|" + string.Join(",", ns), Shape = PlateShape.Rect, WidthMm = wide ? s * ns.Length : s, HeightMm = wide ? s : s * ns.Length, CornerMm = 20 * k, Paint = c =>
            {
                c.Fill(White); c.Rect(s * 0.02f, s * 0.02f, c.WidthMm - s * 0.04f, c.HeightMm - s * 0.04f, s * 0.05f, Blue);
                for (int i = 0; i < ns.Length; i++) ServiceSymbol(c, ns[i], wide ? i * s : 0, wide ? 0 : i * s, s);
            } };
        }

        /// <summary>The service plate of an emergency station whose register entry has no text.</summary>
        public static SignDesign Station(SignSize size) => Services("@605@@606@", SizeFactor(size));

        /// <summary>601 listen to the radio: the channel black on white over its frequency, where the plate has them.</summary>
        static SignDesign Radio(string text, float k)
        {
            var hz = System.Text.RegularExpressions.Regex.Match(text ?? "", @"\b(\d{2,3})[.,](\d)"); var ch = System.Text.RegularExpressions.Regex.Match(text ?? "", @"\bP\s?(\d)\b");
            string f = hz.Success ? hz.Groups[1].Value + "," + hz.Groups[2].Value : null, p = ch.Success ? "P" + ch.Groups[1].Value : null;
            float w = 700 * k, h = f != null ? 1050 * k : w;
            return new SignDesign { Key = $"601|{p}|{f}", Shape = PlateShape.Rect, WidthMm = w, HeightMm = h, CornerMm = 35 * k, Paint = c =>
            {
                c.Fill(White); c.Rect(w * 0.035f, w * 0.035f, w * 0.93f, h - w * 0.07f, w * 0.03f, Blue);
                c.Rect(w * 0.143f, w * 0.143f, w * 0.714f, w * 0.714f, w * 0.06f, White);
                c.Text("Radio", w / 2, p != null ? w * 0.36f : w / 2, w * 0.18f, Black, true, w * 0.62f);
                if (p != null) c.Text(p, w / 2, w * 0.65f, w * 0.2f, Black);
                if (f != null) c.Text(f, w / 2, w * 1.16f, w * 0.25f, White, true, w * 0.8f);
            } };
        }

        /// <summary>555 breakdown bay: the road and, past its broken edge line, the bay with SOS, white on blue.</summary>
        static void Bay(SignCanvas c)
        {
            float w = c.WidthMm, h = c.HeightMm;
            c.Fill(White); c.Rect(w * 0.024f, w * 0.024f, w * 0.952f, h - w * 0.048f, w * 0.05f, Blue);
            c.Rect(w * 0.2f, h * 0.08f, w * 0.28f, h * 0.84f, 0, White);
            for (int i = 0; i < 8; i++) c.Rect(w * 0.48f, h * (0.08f + i * 0.1125f), w * 0.05f, h * 0.0525f, 0, Black);
            c.Polygon(new[] { new float2(w * 0.55f, h * 0.2f), new float2(w * 0.55f, h * 0.8f), new float2(w * 0.8f, h * 0.68f), new float2(w * 0.8f, h * 0.32f) }, White);
            for (int i = 0; i < 3; i++) c.Text("SOS"[i].ToString(), w * 0.68f, h * (0.38f + i * 0.12f), h * 0.085f, Black);
        }

        /// <summary>914 tunnel marker: white bars on black that fall towards the road.</summary>
        static void TunnelMarker(SignCanvas c, bool left)
        {
            float w = c.WidthMm; c.Fill(Black);
            for (int i = 0; i < 2; i++)
            {
                float y = 200 + i * 500; float a = left ? 0 : w, b = left ? w : 0;   // the upper end at the wall
                c.Polygon(new[] { new float2(a, y), new float2(b, y + w), new float2(b, y + w + 250), new float2(a, y + 250) }, White);
            }
        }

        /// <summary>916: the kilometres to the mouth ahead (arrow up) and to the one behind (arrow down).</summary>
        static void TunnelDistances(SignCanvas c, string on, string back)
        {
            float w = c.WidthMm, h = c.HeightMm;
            c.Fill(White); c.Rect(w * 0.013f, w * 0.013f, w * 0.974f, h - w * 0.026f, w * 0.06f, Black); c.Rect(w * 0.038f, w * 0.038f, w * 0.924f, h - w * 0.076f, w * 0.045f, White);
            c.Arrow(new[] { new float2(w * 0.3f, h * 0.42f), new float2(w * 0.3f, h * 0.1f) }, w * 0.1f, w * 0.3f, Black);
            c.Arrow(new[] { new float2(w * 0.3f, h * 0.58f), new float2(w * 0.3f, h * 0.9f) }, w * 0.1f, w * 0.3f, Black);
            c.Text(on, w * 0.7f, h * 0.24f, h * 0.23f, Black, true, w * 0.36f); c.Text("km", w * 0.7f, h * 0.5f, h * 0.13f, Black); c.Text(back, w * 0.7f, h * 0.76f, h * 0.23f, Black, true, w * 0.36f);
        }

        /// <summary>604 telephone, 605 emergency phone, 606 fire extinguisher: a white field on a blue square, the symbol black / red.</summary>
        static void Service(SignCanvas c, int n)
        {
            BlueField(c);
            ServiceSymbol(c, n, 0, 0, c.WidthMm);
        }

        /// <summary>A service symbol's white field in a cell of <paramref name="s"/> mm at (x, y): 602 a red cross, 604 a handset, 605 one over "SOS", 606 a red extinguisher.</summary>
        static void ServiceSymbol(SignCanvas c, int n, float x, float y, float s)
        {
            c.Rect(x + s * 0.15f, y + s * 0.15f, s * 0.7f, s * 0.7f, s * 0.07f, White);
            if (n == 602) { c.Rect(x + s * 0.41f, y + s * 0.25f, s * 0.18f, s * 0.5f, 0, Red); c.Rect(x + s * 0.25f, y + s * 0.41f, s * 0.5f, s * 0.18f, 0, Red); }
            else if (n != 606)
            {
                // a handset from the ear (upper left) to the mouth (lower right), bulging to the upper right
                var arc = SignCanvas.Arc(x + s * 0.36f, y + s * 0.62f, s * 0.3f, -math.PI * 0.5f, 0f, 16);
                c.Stroke(arc, s * 0.11f, Black);
                c.Line(x + s * 0.31f, y + s * 0.3f, x + s * 0.34f, y + s * 0.4f, s * 0.13f, Black);
                c.Line(x + s * 0.56f, y + s * 0.63f, x + s * 0.67f, y + s * 0.66f, s * 0.13f, Black);
                if (n == 605) c.Text("SOS", x + s * 0.37f, y + s * 0.72f, s * 0.11f, Black, true, s * 0.4f);
            }
            else
            {
                c.Rect(x + s * 0.46f, y + s * 0.35f, s * 0.16f, s * 0.42f, s * 0.05f, Red);
                c.Rect(x + s * 0.5f, y + s * 0.27f, s * 0.08f, s * 0.1f, s * 0.01f, Red);
                c.Line(x + s * 0.52f, y + s * 0.29f, x + s * 0.3f, y + s * 0.27f, s * 0.05f, Red);
                c.Line(x + s * 0.6f, y + s * 0.3f, x + s * 0.7f, y + s * 0.42f, s * 0.025f, Red);
            }
        }

        /// <summary>807.3 bus, 807.6 bicycle: a black symbol on a white supplementary plate.</summary>
        static void SymbolPlate(SignCanvas c, bool bus)
        {
            float w = c.WidthMm, h = c.HeightMm;
            c.Fill(Black);
            c.Rect(h * 0.05f, h * 0.05f, w - h * 0.1f, h * 0.9f, h * 0.04f, White);
            if (bus)
            {
                c.Rect(w * 0.12f, h * 0.18f, w * 0.76f, h * 0.5f, h * 0.06f, Black);
                for (int i = 0; i < 4; i++) c.Rect(w * (0.27f + i * 0.145f), h * 0.25f, w * 0.12f, h * 0.17f, h * 0.02f, White);
                foreach (var x in new[] { 0.3f, 0.7f }) { c.Circle(w * x, h * 0.7f, h * 0.13f, White); c.Circle(w * x, h * 0.7f, h * 0.1f, Black); }
                return;
            }
            float sc = h / 256f * 1.6f;
            Bicycle(new Frame(c, sc, w / 2 - 128 * sc, h / 2 - 128 * sc), 128, 166, Black);
        }

        /// <summary>828.1 both ways (arrows up and down), 828.2 down (against the traffic), 828.3 up: black on a white plate.</summary>
        static void Extent(SignCanvas c, string sub)
        {
            float w = c.WidthMm, h = c.HeightMm;
            c.Fill(Black);
            c.Rect(w * 0.08f, w * 0.08f, w * 0.84f, h - w * 0.16f, w * 0.02f, White);
            float x = w / 2, sw = w * 0.13f, head = w * 0.42f;
            if (sub == "1")
            {
                c.Arrow(new[] { new float2(x, h * 0.46f), new float2(x, h * 0.08f) }, sw, head, Black);
                c.Arrow(new[] { new float2(x, h * 0.54f), new float2(x, h * 0.92f) }, sw, head, Black);
            }
            else if (sub == "2") c.Arrow(new[] { new float2(x, h * 0.1f), new float2(x, h * 0.92f) }, sw, head, Black);
            else c.Arrow(new[] { new float2(x, h * 0.9f), new float2(x, h * 0.08f) }, sw, head, Black);
        }

        static void OneWayAcross(SignCanvas c)
        {
            float w = c.WidthMm, h = c.HeightMm;
            c.Fill(White);
            c.Rect(w * 0.01f, w * 0.01f, w - w * 0.02f, h - w * 0.02f, w * 0.02f, Blue);
            c.Arrow(new[] { new float2(w * 0.12f, h / 2), new float2(w * 0.88f, h / 2) }, h * 0.2f, h * 0.42f, White);
        }

        static void OneWayAlong(SignCanvas c)
        {
            float w = c.WidthMm, h = c.HeightMm;
            BlueField(c);
            c.Arrow(new[] { new float2(w / 2, h - w * 0.15f), new float2(w / 2, w * 0.15f) }, w * 0.16f, w * 0.34f, White);
        }

        static void Chevron(SignCanvas c, bool left, bool tall)
        {
            float w = c.WidthMm, h = c.HeightMm;
            c.Fill(Black);
            float m = left ? -1 : 1, cx = w / 2;
            float2 P(float x, float y) => new float2(cx + m * (x - 0.5f) * w, y * h);
            c.Polygon(new[] { P(0.2f, 0.12f), P(0.48f, 0.12f), P(0.82f, 0.5f), P(0.48f, 0.88f), P(0.2f, 0.88f), P(0.54f, 0.5f) }, Yellow);
        }

        /// <summary>
        /// A road barrier's bar across a street closed to cars (Rally.Roads.RoadEnds): N300 930 Sperremarkering, red and white fields
        /// of equal width (Håndbok 050 del 2, 2014, p. 91: red and fluorescent yellow-green, white "where the barrier is unlikely to be hit
        /// and for looks"; sized to the barrier). An odd number of fields of about 500 mm, red at both ends. Not an NVDB plate: NVDB 930
        /// plates still get no design (<see cref="For"/>).
        /// </summary>
        public static SignDesign Barrier(float widthMm)
        {
            const float h = 250;
            return new SignDesign { Key = "930", Shape = PlateShape.Rect, WidthMm = widthMm, HeightMm = h, CornerMm = 10, Paint = c => BarrierFields(c) };
        }

        /// <summary>The fluorescent yellow-green of temporary signs at roadworks (N301 3.1.1.3: "gul bunnfarge" means this colour).</summary>
        public static readonly Color Fluorescent = Hex(0xD6E80E);

        /// <summary>A design as it stands at roadworks: yellow-green where the permanent sign is white (warning signs, 362, the plates under them, 930).</summary>
        public static SignDesign Temporary(SignDesign d)
            => new SignDesign { Key = "T" + d.Key, Shape = d.Shape, WidthMm = d.WidthMm, HeightMm = d.HeightMm, CornerMm = d.CornerMm, Supplementary = d.Supplementary, Paint = c => { d.Paint(c); c.WhiteTo(Fluorescent); } };

        /// <summary>
        /// The faces of a roadworks site's boards and cones on one sheet (one atlas cell, so one material): two temporary 906 marker boards
        /// (red with yellow-green stripes falling to the side the traffic passes on: left, then right), a cone's (940) side unrolled with its two white
        /// bands, and the red and yellow-green fields of the temporary 930 barrier. Where each lies: the rects below (mm: x, y, w, h).
        /// </summary>
        public static SignDesign WorksSheet()
            => new SignDesign { Key = "Tworks", Shape = PlateShape.Rect, WidthMm = 960, HeightMm = 1040, CornerMm = 0, Paint = c =>
            {
                WorksStripes(c, 0, true); WorksStripes(c, 320, false);
                c.Rect(620, 0, 340, 1040, 0, Hex(0xE8401C)); c.Rect(620, 140, 170, 150, 0, White); c.Rect(620, 400, 170, 110, 0, White);
                c.Rect(790, 0, 170, 520, 0, Red); c.Rect(790, 520, 170, 520, 0, Fluorescent);
            } };
        public static readonly float4 SheetLeft = new float4(20, 20, 250, 1000), SheetRight = new float4(340, 20, 250, 1000), SheetCone = new float4(660, 20, 80, 750),
            SheetRed = new float4(830, 40, 90, 440), SheetYellow = new float4(830, 560, 90, 440);

        static void WorksStripes(SignCanvas c, float x, bool passLeft)
        {
            const float w = 290, step = 180;
            float fall = passLeft ? -w : w;
            c.Rect(x, 0, w, 1040, 0, Red);
            for (float y = -w * 2; y < 1040 + w * 2; y += step * 2)
                c.Polygon(new[] { new float2(x, y), new float2(x + w, y + fall), new float2(x + w, y + fall + step), new float2(x, y + step) }, Fluorescent);
        }

        /// <summary>560.615 "Ved rødt lys stopp her" with an arrow to the place, about 5 m before temporary lights (N301 3.4.3.2).</summary>
        public static SignDesign StopHere()
            => new SignDesign { Key = "T560.615", Shape = PlateShape.Rect, WidthMm = 800, HeightMm = 800, CornerMm = 30, Paint = c =>
            {
                c.Fill(Black); c.Rect(18, 18, 764, 764, 20, Fluorescent);
                c.Text("Ved rødt lys", 400, 150, 100, Black, true, 700); c.Text("stopp her", 400, 310, 100, Black, true, 700);
                c.Arrow(new[] { new float2(560, 430), new float2(250, 700) }, 60, 150, Black);
            } };

        static void BarrierFields(SignCanvas c)
        {
            float w = c.WidthMm, h = c.HeightMm;
            int n = math.max(3, (int)math.round(w / 500f) | 1);
            float f = w / n;
            c.Fill(White);
            for (int i = 0; i < n; i += 2) c.Rect(i * f, 0, f, h, 0, Red);
        }

        static void ObstacleMarker(SignCanvas c, string v)
        {
            float w = c.WidthMm, h = c.HeightMm;
            c.Fill(Yellow);
            float step = w * 0.75f;
            // stripes fall towards the side the traffic passes on: obstacle to the left (V) → pass right
            float dir = v == "V" ? 1 : -1;
            for (float y = -w * 2; y < h + w * 2; y += step * 2)
            {
                if (v == "VH")
                {
                    c.Polygon(new[] { new float2(0, y), new float2(w / 2, y + w * 0.5f), new float2(w, y), new float2(w, y + step), new float2(w / 2, y + step + w * 0.5f), new float2(0, y + step) }, Black);
                    continue;
                }
                float y0 = y, y1 = y + dir * w;
                c.Polygon(new[] { new float2(0, y0), new float2(w, y1), new float2(w, y1 + step), new float2(0, y0 + step) }, Black);
            }
        }

        static void WarningSymbol(SignCanvas c, int code, string sub)
        {
            float w = c.WidthMm, h = c.HeightMm;
            c.Fill(Red);
            var outer = new[] { new float2(w / 2, 0), new float2(0, h), new float2(w, h) };
            c.Polygon(SignCanvas.Inset(outer, w * 0.075f), White, w * 0.02f);
            bool left = sub.StartsWith("2", System.StringComparison.Ordinal);
            var f = TriangleFrame(c, left && (code == 100 || code == 102));
            var B = Black;
            switch (code)
            {
                case 100: f.Arrow(14, B, 118, 206, 118, 152, 152, 122); break;
                case 102: f.Arrow(14, B, 108, 206, 108, 172, 148, 152, 148, 116); break;
                case 104:
                    f.Poly(B, 82, 204, 184, 204, 184, 130);
                    f.Text("10%", 104, 150, 20, B, 46);
                    break;
                case 106:
                    f.Stroke(12, B, 92, 206, 92, 166, 110, 136, 110, 106);
                    f.Stroke(12, B, 164, 206, 164, 166, 146, 136, 146, 106);
                    break;
                case 108: case 109:
                {
                    var pts = new List<float2> { f.P(64, 206), f.P(64, 192) };
                    if (code == 108) { pts.AddRange(ArcPts(f, 98, 192, 22, math.PI, 2 * math.PI)); pts.AddRange(ArcPts(f, 158, 192, 22, math.PI, 2 * math.PI)); }
                    else pts.AddRange(ArcPts(f, 128, 192, 44, math.PI, 2 * math.PI));
                    pts.Add(f.P(192, 192)); pts.Add(f.P(192, 206));
                    c.Polygon(pts, B);
                    break;
                }
                case 110:
                    Figure(f, 128, 108, 1, false);
                    f.Stroke(8, B, 116, 146, 170, 196);
                    c.Polygon(ArcPts(f, 174, 206, 22, math.PI, 2 * math.PI), B);
                    break;
                case 112:
                    Vehicle(f, 108, 190, false, B);
                    f.Stroke(6, B, 62, 204, 82, 196, 100, 206, 118, 196, 136, 206, 154, 196, 172, 206, 194, 198);
                    f.Stroke(6, B, 150, 186, 166, 176, 180, 186, 196, 176);
                    break;
                case 122:
                {
                    var arch = new List<float2> { f.P(76, 206) };
                    arch.AddRange(ArcPts(f, 128, 168, 52, math.PI, 2 * math.PI));
                    arch.Add(f.P(180, 206));
                    c.Polygon(arch, B);
                    var hole = new List<float2> { f.P(96, 206) };
                    hole.AddRange(ArcPts(f, 128, 172, 32, math.PI, 2 * math.PI));
                    hole.Add(f.P(160, 206));
                    c.Polygon(hole, White);
                    break;
                }
                case 124: f.Stroke(14, B, 128, 104, 128, 206); f.Stroke(14, B, 86, 152, 170, 152); break;
                case 210: f.Stroke(22, B, 128, 102, 128, 206); f.Stroke(9, B, 84, 152, 172, 152); break;
                case 126:
                    for (int k = 0; k < 3; k++)
                    {
                        float a0 = -k * 2 * math.PI / 3 - 0.3f, a1 = a0 - 1.4f;
                        var arc = ArcPts(f, 128, 160, 30, a0, a1);
                        c.Arrow(arc, f.L(10), f.L(22), B);
                    }
                    break;
                case 132:
                    f.Rect(106, 100, 44, 106, 8, B);
                    f.Disc(128, 120, 12, Red); f.Disc(128, 153, 12, Yellow); f.Disc(128, 186, 12, Hex(0x1C9B3C));
                    break;
                case 140:
                    Figure(f, 132, 102, 0.95f, true);
                    for (int i = 0; i < 5; i++) f.Rect(70 + i * 24, 196, 14, 10, 0, B);
                    break;
                case 142: Figure(f, 106, 136, 0.75f, true); Figure(f, 148, 114, 1.0f, true); break;
                case 144: Bicycle(f, 128, 196, B); break;
                case 146: if (sub == "1") Elk(f); else Deer(f); break;
                case 150:
                    f.Arrow(12, B, 110, 206, 110, 112);
                    f.Arrow(12, Red, 148, 110, 148, 204);
                    break;
                case 152: for (int i = 0; i < 3; i++) f.Rect(96, 116 + i * 30, 64, 20, 5, B); break;
                default:
                    f.Rect(118, 104, 20, 72, 8, B);
                    f.Disc(128, 194, 12, B);
                    break;
            }
        }

        static List<float2> ArcPts(Frame f, float cx, float cy, float r, float a0, float a1)
        {
            var l = new List<float2>();
            foreach (var p in SignCanvas.Arc(cx, cy, r, a0, a1, 20)) l.Add(f.P(p.x, p.y));
            return l;
        }

        /// <summary>A walking (or standing) person, head at (x, y), in signs.js units.</summary>
        static void Figure(Frame f, float x, float y, float s, bool walking, Color? colour = null)
        {
            var B = colour ?? Black;
            f.Disc(x + 4 * s, y, 11 * s, B);
            f.Stroke(13 * s, B, x + 2 * s, y + 16 * s, x - 4 * s, y + 48 * s);
            if (walking)
            {
                f.Stroke(10 * s, B, x - 4 * s, y + 48 * s, x - 18 * s, y + 66 * s, x - 26 * s, y + 86 * s);
                f.Stroke(10 * s, B, x - 4 * s, y + 48 * s, x + 12 * s, y + 66 * s, x + 16 * s, y + 88 * s);
                f.Stroke(8 * s, B, x + 1 * s, y + 22 * s, x + 14 * s, y + 36 * s, x + 22 * s, y + 48 * s);
                f.Stroke(8 * s, B, x + 1 * s, y + 22 * s, x - 12 * s, y + 34 * s, x - 18 * s, y + 46 * s);
            }
            else
            {
                f.Stroke(9 * s, B, x - 4 * s, y + 48 * s, x - 12 * s, y + 86 * s);
                f.Stroke(9 * s, B, x - 4 * s, y + 48 * s, x + 6 * s, y + 86 * s);
                f.Stroke(8 * s, B, x + 1 * s, y + 22 * s, x + 22 * s, y + 36 * s);
            }
        }

        /// <summary>Side-view car (or lorry) with its wheels on ground line y.</summary>
        static void Vehicle(Frame f, float x, float y, bool truck, Color col)
        {
            if (truck) { f.Rect(x - 58, y - 72, 78, 56, 4, col); f.Rect(x + 22, y - 48, 36, 32, 6, col); }
            else { f.Rect(x - 52, y - 38, 104, 28, 9, col); f.PolyR(col, 4, x - 32, y - 36, x - 18, y - 60, x + 20, y - 60, x + 34, y - 36); }
            f.Disc(x - 30, y - 8, 13, col); f.Disc(x + 30, y - 8, 13, col);
            f.Disc(x - 30, y - 8, 5, White); f.Disc(x + 30, y - 8, 5, White);
        }

        static void CarFront(Frame f, float x, Color col)
        {
            f.Rect(x - 25, 118, 50, 48, 7, col);
            f.PolyR(col, 3, x - 20, 120, x - 14, 96, x + 14, 96, x + 20, 120);
            f.Rect(x - 25, 162, 11, 14, 2, col); f.Rect(x + 14, 162, 11, 14, 2, col);
            f.Disc(x - 15, 134, 6, White); f.Disc(x + 15, 134, 6, White);
        }

        static void Bicycle(Frame f, float x, float y, Color col)
        {
            f.Ring(x - 32, y - 20, 18, 7, col); f.Ring(x + 32, y - 20, 18, 7, col);
            f.Stroke(7, col, x - 32, y - 20, x - 8, y - 54, x + 22, y - 54, x + 32, y - 20);
            f.Stroke(7, col, x - 32, y - 20, x, y - 20, x - 8, y - 54);
            f.Stroke(7, col, x, y - 20, x + 22, y - 54);
            f.Stroke(6, col, x - 14, y - 62, x - 2, y - 62);
            f.Stroke(6, col, x + 22, y - 54, x + 18, y - 66, x + 28, y - 68);
        }

        /// <summary>Elk (146.1): heavy body, high withers, long legs, broad palmate antlers, facing left.</summary>
        static void Elk(Frame f)
        {
            var B = Black;
            f.Poly(B, 76, 150, 82, 140, 96, 132, 106, 132, 114, 128, 128, 124, 148, 130, 168, 134, 178, 142, 178, 160, 174, 172, 176, 206,
                168, 206, 164, 176, 156, 170, 136, 170, 130, 176, 128, 206, 120, 206, 118, 172, 110, 162, 104, 168, 100, 160, 98, 152, 88, 156, 80, 158);
            f.Poly(B, 102, 132, 92, 122, 86, 106, 92, 110, 96, 102, 100, 112, 104, 98, 108, 112, 112, 104, 114, 118, 110, 130);
        }

        /// <summary>Deer / reindeer (146.x): slimmer body and branching antlers, facing left.</summary>
        static void Deer(Frame f)
        {
            var B = Black;
            f.Poly(B, 80, 144, 90, 134, 102, 132, 112, 138, 124, 140, 156, 140, 172, 144, 176, 152, 174, 166, 172, 206, 166, 206, 164, 172,
                156, 168, 134, 168, 128, 172, 126, 206, 120, 206, 118, 168, 112, 160, 106, 150, 96, 150, 86, 152);
            f.Stroke(5, B, 100, 134, 96, 116, 86, 100);
            f.Stroke(5, B, 96, 118, 104, 104);
            f.Stroke(5, B, 92, 110, 82, 112);
        }

        // ---- text plates --------------------------------------------------------------------------------------

        /// <summary>713 vanlig vegviser: a yellow arrow plate, one destination per line, road numbers in shields at the line start.</summary>
        static SignDesign DirectionSign(string key, List<SignText.Line> lines, bool left)
        {
            float cap = DirectionCap, lineH = cap * 1.75f, pad = cap * 0.7f;
            float width = 0;
            foreach (var l in lines) width = math.max(width, LineWidth(l, cap));
            float h = lines.Count * lineH + pad * 0.6f, tip = h * 0.42f;
            float w = width + 2 * pad + tip;
            return new SignDesign
            {
                Key = key, Shape = left ? PlateShape.ArrowLeft : PlateShape.ArrowRight, WidthMm = w, HeightMm = h, CornerMm = cap * 0.25f,
                Paint = c =>
                {
                    c.Fill(Black);
                    var outline = new SignDesign { Shape = left ? PlateShape.ArrowLeft : PlateShape.ArrowRight, WidthMm = w, HeightMm = h, CornerMm = cap * 0.25f }.Outline();
                    c.Polygon(SignCanvas.Inset(outline, cap * 0.12f), Yellow);
                    float x0 = left ? tip + pad : pad;
                    for (int i = 0; i < lines.Count; i++)
                    {
                        float cy = pad * 0.3f + lineH * (i + 0.5f);
                        float x = x0;
                        if (lines[i].Shield != null) x += Shield(c, x, cy, lines[i].Shield, lines[i].ShieldCode, cap) + cap * 0.4f;
                        c.Text(lines[i].Text, x, cy, cap, Black, false);
                    }
                },
            };
        }

        /// <summary>The destination lines of a direction plate: lines that are only a sign code or a number ("650.20", "611") dropped.</summary>
        static List<SignText.Line> DestinationLines(string text)
        {
            var lines = SignText.Parse(text);
            lines.RemoveAll(l => l.Shield == null && !HasLetter(l.Text));
            return lines;
        }

        static bool HasLetter(string s) { if (s != null) foreach (var ch in s) if (char.IsLetter(ch)) return true; return false; }

        /// <summary>711 tabellvegviser: a yellow plate, destinations left-aligned, the direction as an arrow beside them.</summary>
        static SignDesign TableSign(string key, List<SignText.Line> lines, int dir)
        {
            float cap = DirectionCap, lineH = cap * 1.75f, pad = cap * 0.7f, arrowW = cap * 2.2f;
            float width = 0;
            foreach (var l in lines) width = math.max(width, LineWidth(l, cap));
            float h = lines.Count * lineH + pad * 0.6f, w = width + 2 * pad + arrowW;
            return new SignDesign
            {
                Key = key, Shape = PlateShape.Rect, WidthMm = w, HeightMm = h, CornerMm = cap * 0.25f,
                Paint = c =>
                {
                    c.Fill(Black);
                    c.Rect(cap * 0.12f, cap * 0.12f, w - cap * 0.24f, h - cap * 0.24f, cap * 0.18f, Yellow);
                    float x0 = dir < 0 || dir == 0 ? pad + arrowW : pad;
                    for (int i = 0; i < lines.Count; i++)
                    {
                        float cy = pad * 0.3f + lineH * (i + 0.5f), x = x0;
                        if (lines[i].Shield != null) x += Shield(c, x, cy, lines[i].Shield, lines[i].ShieldCode, cap) + cap * 0.4f;
                        c.Text(lines[i].Text, x, cy, cap, Black, false);
                    }
                    float ax = dir > 0 ? w - pad - arrowW / 2 : pad + arrowW / 2 - cap * 0.3f, ay = h / 2, a = cap * 0.8f;
                    var shaft = dir == 0 ? new[] { new float2(ax, ay + a), new float2(ax, ay - a) } : new[] { new float2(ax - dir * a, ay), new float2(ax + dir * a, ay) };
                    c.Arrow(shaft, cap * 0.28f, cap * 0.75f, Black);
                },
            };
        }

        static float LineWidth(SignText.Line l, float cap)
        {
            float w = SignCanvas.TextWidth(l.Text, cap);
            if (l.Shield != null) w += ShieldWidth(l.Shield, cap) + (string.IsNullOrEmpty(l.Text) ? 0 : cap * 0.4f);
            return w;
        }

        static float ShieldWidth(string number, float cap) => SignCanvas.TextWidth(number, cap) + cap * 0.9f;

        static (Color bg, Color fg) ShieldColours(string code, string number)
        {
            if (code == "723.1" || code == "723.2" || (number != null && number.StartsWith("E", System.StringComparison.Ordinal))) return (Green, White);
            if (code == "723.11" || code == "723.12") return (Green, White);   // riksveg
            return (White, Black);                                              // fylkesveg (723.15 / 723.16) and others
        }

        /// <summary>A road-number shield left-aligned at x, centred on cy; returns its width.</summary>
        static float Shield(SignCanvas c, float x, float cy, string number, string code, float cap)
        {
            float w = ShieldWidth(number, cap), h = cap * 1.5f;
            var (bg, fg) = ShieldColours(code, number);
            c.Rect(x, cy - h / 2, w, h, cap * 0.18f, fg == White ? bg : Black);
            c.Rect(x + cap * 0.1f, cy - h / 2 + cap * 0.1f, w - cap * 0.2f, h - cap * 0.2f, cap * 0.1f, bg);
            c.Text(number, x + w / 2, cy, cap, fg);
            return w;
        }

        /// <summary>723.x Vegnummer: the shield as a plate of its own.</summary>
        static SignDesign RouteShield(string code, string label, string text)
        {
            var lines = SignText.Parse(text);
            string number = null;
            foreach (var l in lines) if (l.Shield != null) { number = l.Shield; break; }
            if (number == null && lines.Count == 1) number = SignText.AsRoadNumber(lines[0].Text);   // "64", "E134", "@E 134@"
            if (number == null) return null;
            float cap = 150f, w = ShieldWidth(number, cap) + cap * 0.1f, h = cap * 1.6f;
            var lower = (label ?? "").ToLowerInvariant();
            string colourCode = lower.Contains("europaveg") ? "723.1" : lower.Contains("riksveg") ? "723.11" : "723.15";
            return new SignDesign
            {
                Key = $"723|{colourCode}|{number}", Shape = PlateShape.Rect, WidthMm = w, HeightMm = h, CornerMm = cap * 0.2f,
                Paint = c =>
                {
                    var (bg, fg) = ShieldColours(colourCode, number);
                    c.Fill(fg == White ? bg : Black);
                    c.Rect(cap * 0.1f, cap * 0.1f, w - cap * 0.2f, h - cap * 0.2f, cap * 0.12f, bg);
                    c.Text(number, w / 2, h / 2, cap, fg);
                },
            };
        }

        /// <summary>A plain text plate (727 place name, 729 street name, 8xx supplementary): border, one line.</summary>
        static SignDesign NamePlate(string key, string text, Color bg, Color fg, float cap)
        {
            var lines = text.Split('\n');
            float pad = cap * 0.75f, lineH = cap * 1.6f, w = 0;
            foreach (var l in lines) w = math.max(w, SignCanvas.TextWidth(l, cap));
            w += 2 * pad;
            float h = cap * 2.1f + (lines.Length - 1) * lineH;
            w = math.max(w, cap * 2.1f * 1.4f);
            return new SignDesign
            {
                Key = key, Shape = PlateShape.Rect, WidthMm = w, HeightMm = h, CornerMm = cap * 0.2f,
                Paint = c =>
                {
                    c.Fill(fg);
                    c.Rect(cap * 0.1f, cap * 0.1f, w - cap * 0.2f, h - cap * 0.2f, cap * 0.12f, bg);
                    for (int i = 0; i < lines.Length; i++)
                        c.Text(lines[i], w / 2, h / 2 + (i - (lines.Length - 1) / 2f) * lineH, cap, fg, true, w - 2 * pad * 0.6f);
                },
            };
        }
    }
}
