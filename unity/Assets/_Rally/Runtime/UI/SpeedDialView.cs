using System.Collections.Generic;
using Rally.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace Rally.UI
{
    /// <summary>
    /// The analogue speedometer (owner 2026-12-12, tasks/plan_20261212_speedo.md): a round dial like a classic car instrument,
    /// white ticks and numbers on a dark face with a chrome bezel, a red needle eased toward the speed, the engine speed as an
    /// inner amber arc (red near the redline), and the digital km/h and the gear inside. Drawn with Painter2D, no textures:
    /// the face (ticks, rpm track, gear box) only when the size or the scale changes, the needle layer every frame; the
    /// numbers are Labels. The scale follows the car (Core/SpeedDial.ScaleMax); a dial under 140 px has numbers every 40.
    /// </summary>
    public sealed class SpeedDialView : VisualElement
    {
        static readonly Color Face = new Color(0.055f, 0.06f, 0.075f, 0.86f), Bezel = new Color(0.68f, 0.70f, 0.74f),
            Rim = new Color(0.24f, 0.25f, 0.28f), Tick = new Color(0.93f, 0.93f, 0.93f), Track = new Color(1f, 1f, 1f, 0.13f),
            RedZone = new Color(0.95f, 0.2f, 0.15f, 0.65f), Amber = new Color(1f, 0.77f, 0.25f), Hot = new Color(1f, 0.24f, 0.16f),
            Needle = new Color(0.93f, 0.16f, 0.11f), Held = new Color(0.43f, 0.9f, 0.47f), Hub = new Color(0.12f, 0.125f, 0.14f), HubRing = new Color(0.5f, 0.52f, 0.55f),
            GearBack = new Color(0f, 0f, 0f, 0.55f), GearEdge = new Color(1f, 0.77f, 0.25f, 0.6f);

        readonly VisualElement needle;
        readonly Label digits, unit, gear;
        readonly List<Label> numbers = new List<Label>();
        int max = 240, builtMax = -1;
        bool compact, builtCompact;
        float hold, targetKmh, targetRpm, shownKmh = float.NaN, shownRpm = float.NaN, drawnAngle = float.NaN, drawnRpm = float.NaN;

        public SpeedDialView()
        {
            name = "speedDial";
            AddToClassList("speedDial");
            generateVisualContent += DrawFace;
            needle = new VisualElement { name = "speedDialNeedle", pickingMode = PickingMode.Ignore };
            needle.AddToClassList("speedDialLayer");
            needle.generateVisualContent += DrawNeedle;
            Add(needle);
            digits = Part("speedDialDigits", "0"); unit = Part("speedDialUnit", "km/h"); gear = Part("speedDialGear", "1");
            RegisterCallback<GeometryChangedEvent>(_ => Layout());
        }

        Label Part(string cls, string text)
        {
            var l = new Label(text) { pickingMode = PickingMode.Ignore };
            l.AddToClassList(cls);
            Add(l);
            return l;
        }

        /// <summary>One frame: speed (km/h), engine speed as a share of the redline, the gear text, the car's top speed for the scale.</summary>
        public void Set(float kmh, float rpmShare, string gearText, float topSpeedKmh, float holdKmh = 0f)
        {
            if (Mathf.Abs(holdKmh - hold) > 0.05f)
            {
                hold = holdKmh;
                unit.text = hold > 0f ? $"HOLD {Mathf.RoundToInt(hold)}" : "km/h";
                needle.MarkDirtyRepaint();
            }
            int m = SpeedDial.ScaleMax(topSpeedKmh);
            if (m != max) { max = m; Layout(); MarkDirtyRepaint(); }
            targetKmh = Mathf.Abs(kmh);
            targetRpm = Mathf.Clamp01(rpmShare);
            float dt = Time.unscaledDeltaTime;
            shownKmh = SpeedDial.Ease(shownKmh, targetKmh, dt, 10f);
            shownRpm = SpeedDial.Ease(shownRpm, targetRpm, dt, 14f);
            string d = ((int)targetKmh).ToString();
            if (digits.text != d) digits.text = d;
            if (gear.text != gearText) gear.text = gearText;
            float a = SpeedDial.AngleDeg(shownKmh, max);
            if (float.IsNaN(drawnAngle) || Mathf.Abs(a - drawnAngle) > 0.03f || Mathf.Abs(shownRpm - drawnRpm) > 0.002f) needle.MarkDirtyRepaint();
        }

        /// <summary>Numbers and the readouts placed and sized for the dial's size (they scale with it).</summary>
        void Layout()
        {
            var r = contentRect;
            float R = Mathf.Min(r.width, r.height) * 0.5f;
            if (!(R > 4f)) return;
            compact = R < 70f;
            if (builtMax != max || builtCompact != compact) Numbers();
            var c = r.center;
            float numSize = R * (compact ? 0.17f : 0.125f);
            foreach (var l in numbers)
            {
                var p = Point(c, SpeedDial.AngleDeg((int)l.userData, max), R * (compact ? 0.65f : 0.67f));
                Place(l, p, R * 0.5f, numSize * 1.4f, numSize);
            }
            Place(digits, c + new Vector2(0f, R * 0.33f), R * 0.9f, R * 0.32f, R * 0.27f);
            Place(unit, c + new Vector2(0f, R * 0.53f), R * 0.6f, R * 0.14f, R * 0.105f);
            Place(gear, c + new Vector2(0f, R * 0.76f), R * 0.5f, R * 0.22f, R * 0.17f);
            MarkDirtyRepaint();
            needle.MarkDirtyRepaint();
        }

        void Numbers()
        {
            foreach (var l in numbers) l.RemoveFromHierarchy();
            numbers.Clear();
            int step = SpeedDial.LabelStep(max, compact);
            for (int v = 0; v <= max; v += step)
            {
                var l = new Label(v.ToString()) { pickingMode = PickingMode.Ignore, userData = v };
                l.AddToClassList("speedDialNumber");
                Insert(numbers.Count, l);   // under the needle
                numbers.Add(l);
            }
            builtMax = max; builtCompact = compact;
        }

        static void Place(Label l, Vector2 centre, float w, float h, float font)
        {
            l.style.left = centre.x - w * 0.5f; l.style.top = centre.y - h * 0.5f;
            l.style.width = w; l.style.height = h; l.style.fontSize = font;
        }

        /// <summary>A point <paramref name="radius"/> from the centre at <paramref name="deg"/> clockwise from straight up (y down on screen).</summary>
        static Vector2 Point(Vector2 c, float deg, float radius)
        {
            float a = deg * Mathf.Deg2Rad;
            return c + new Vector2(Mathf.Sin(a), -Mathf.Cos(a)) * radius;
        }

        static void ArcPath(Painter2D p, Vector2 c, float radius, float deg0, float deg1)
        {
            int n = Mathf.Max(2, Mathf.CeilToInt(Mathf.Abs(deg1 - deg0) / 3f));
            p.BeginPath();
            p.MoveTo(Point(c, deg0, radius));
            for (int i = 1; i <= n; i++) p.LineTo(Point(c, Mathf.Lerp(deg0, deg1, i / (float)n), radius));
        }

        static void Circle(Painter2D p, Vector2 c, float radius)
        {
            p.BeginPath();
            p.Arc(c, radius, Angle.Degrees(0f), Angle.Degrees(360f));
            p.ClosePath();
        }

        void DrawFace(MeshGenerationContext mgc)
        {
            var r = contentRect;
            float R = Mathf.Min(r.width, r.height) * 0.5f;
            if (!(R > 4f)) return;
            var c = r.center;
            var p = mgc.painter2D;
            p.fillColor = Face; Circle(p, c, R * 0.97f); p.Fill();
            p.strokeColor = Bezel; p.lineWidth = Mathf.Max(2f, R * 0.05f); Circle(p, c, R * 0.97f); p.Stroke();
            p.strokeColor = Rim; p.lineWidth = 1f; Circle(p, c, R * 0.925f); p.Stroke();

            // Ticks: long every 20 km/h, short between.
            p.lineCap = LineCap.Butt;
            p.strokeColor = Tick;
            int minor = SpeedDial.MinorStep(max);
            for (int v = 0; v <= max; v += minor)
            {
                bool major = v % 20 == 0;
                float a = SpeedDial.AngleDeg(v, max);
                p.lineWidth = major ? Mathf.Max(1.5f, R * 0.028f) : Mathf.Max(1f, R * 0.012f);
                p.BeginPath();
                p.MoveTo(Point(c, a, R * (major ? 0.78f : 0.84f)));
                p.LineTo(Point(c, a, R * 0.9f));
                p.Stroke();
            }

            // The engine-speed track and its red zone (the last 8 % below the redline), filled by the needle layer.
            p.lineWidth = Mathf.Max(2f, R * 0.05f);
            p.strokeColor = Track; ArcPath(p, c, R * 0.5f, SpeedDial.StartDeg, SpeedDial.StartDeg + SpeedDial.SweepDeg); p.Stroke();
            p.strokeColor = RedZone; ArcPath(p, c, R * 0.5f, SpeedDial.StartDeg + SpeedDial.SweepDeg * 0.92f, SpeedDial.StartDeg + SpeedDial.SweepDeg); p.Stroke();

            // The gear box at the bottom, in the gap of the scale.
            float gw = R * 0.21f, gh = R * 0.11f, gy = c.y + R * 0.76f;
            p.fillColor = GearBack; p.strokeColor = GearEdge; p.lineWidth = 1f;
            p.BeginPath();
            p.MoveTo(new Vector2(c.x - gw, gy - gh)); p.LineTo(new Vector2(c.x + gw, gy - gh));
            p.LineTo(new Vector2(c.x + gw, gy + gh)); p.LineTo(new Vector2(c.x - gw, gy + gh));
            p.ClosePath();
            p.Fill(); p.Stroke();
        }

        void DrawNeedle(MeshGenerationContext mgc)
        {
            var r = contentRect;
            float R = Mathf.Min(r.width, r.height) * 0.5f;
            if (!(R > 4f) || float.IsNaN(shownKmh)) return;
            var c = r.center;
            var p = mgc.painter2D;
            drawnAngle = SpeedDial.AngleDeg(shownKmh, max);
            drawnRpm = shownRpm;

            if (shownRpm > 0.005f)
            {
                p.lineCap = LineCap.Butt;
                p.lineWidth = Mathf.Max(2f, R * 0.05f);
                p.strokeColor = shownRpm > 0.92f ? Hot : Amber;
                ArcPath(p, c, R * 0.5f, SpeedDial.StartDeg, SpeedDial.StartDeg + SpeedDial.SweepDeg * shownRpm);
                p.Stroke();
            }

            if (hold > 0f)   // the speed held: a green mark across the ticks
            {
                float h = SpeedDial.AngleDeg(hold, max);
                p.lineCap = LineCap.Butt; p.lineWidth = Mathf.Max(3f, R * 0.055f); p.strokeColor = Held;
                p.BeginPath(); p.MoveTo(Point(c, h, R * 0.76f)); p.LineTo(Point(c, h, R * 0.93f)); p.Stroke();
            }

            // The needle: a tapered blade from a short tail through the hub to just inside the ticks.
            float a = drawnAngle, w0 = Mathf.Max(1.5f, R * 0.035f), w1 = Mathf.Max(0.6f, R * 0.008f);
            Vector2 dir = Point(Vector2.zero, a, 1f), side = new Vector2(-dir.y, dir.x);
            Vector2 tail = c - dir * R * 0.16f, tip = c + dir * R * 0.86f;
            p.fillColor = Needle;
            p.BeginPath();
            p.MoveTo(tail + side * w0); p.LineTo(tip + side * w1); p.LineTo(tip - side * w1); p.LineTo(tail - side * w0);
            p.ClosePath();
            p.Fill();
            p.fillColor = Hub; Circle(p, c, R * 0.085f); p.Fill();
            p.strokeColor = HubRing; p.lineWidth = Mathf.Max(1f, R * 0.02f); Circle(p, c, R * 0.085f); p.Stroke();
        }
    }
}
