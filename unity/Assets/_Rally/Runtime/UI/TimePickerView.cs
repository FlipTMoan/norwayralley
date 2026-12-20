using System;
using System.Collections.Generic;
using Rally.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace Rally.UI
{
    /// <summary>
    /// The graphical TIME picker (owner 2026-12-11: "a popup with winter, summer, spring and fall indicated with month names
    /// and time"; plan_20261211_time_picker). Hud.uxml holds the frame (<c>timeOverlay</c>: title, red X, summary, the typed
    /// field); this class builds the rest into <c>timeBody</c>: quick picks, the season band (four season groups with an icon
    /// and three month cells each), the day slider and the 24-hour strip, coloured by the sun's height on the picked date at
    /// the start point. Every pick is raised at once (<see cref="Picked"/>) so the scene behind follows live; the game fills
    /// the state back in with <see cref="Show"/>. Keys: UP / DOWN a row, LEFT / RIGHT change it, Enter picks; the gamepad's
    /// d-pad, A and B. Esc is GameController.HandleKeys' (it also guards the start screen's keys).
    /// </summary>
    public sealed class TimePickerView
    {
        /// <summary>A date or time picked: the Oslo wall-clock moment, and whether the gesture is over (false while dragging).</summary>
        public event Action<DateTime, bool> Picked;
        /// <summary>NOW, DAWN, NOON, DUSK or NIGHT pressed (on the picked date; the game resolves it).</summary>
        public event Action<TimeMode> QuickPicked;
        /// <summary>The popup was opened: the game fills it.</summary>
        public event Action Opened;
        /// <summary>The popup was closed; true when it was opened from SETTINGS (they come back).</summary>
        public event Action<bool> Closed;

        static readonly TimeMode[] QuickModes = { TimeMode.Now, TimeMode.Dawn, TimeMode.Noon, TimeMode.Dusk, TimeMode.Night };   // no MIDDAY button (owner 2026-12-12); &t=midday links still work
        const int RowQuick = 0, RowMonth = 1, RowDay = 2, RowTime = 3, RowType = 4, Rows = 5;

        readonly VisualElement overlay;
        readonly Label summary, caption, dayValue;
        readonly SliderInt daySlider;
        readonly TimeStrip strip;
        readonly TextField typed;
        readonly Button[] quick = new Button[QuickModes.Length];
        readonly Button[] months = new Button[13];
        readonly VisualElement[] rows = new VisualElement[Rows];
        DateTime local = new DateTime(2026, 1, 1, 12, 0, 0);
        TimeMode mode = TimeMode.Now;
        bool fromSettings;
        int row = RowMonth, quickIndex, openedFrame = -1;

        public TimePickerView(VisualElement root)
        {
            overlay = root.Q("timeOverlay");
            var body = root.Q("timeBody");
            summary = root.Q<Label>("timeSummary");
            typed = root.Q<TextField>("timeField");
            if (overlay == null || body == null) return;
            root.Q<Button>("timeClose")?.RegisterCallback<ClickEvent>(_ => Close());
            rows[RowType] = typed?.parent;

            var q = Row(body, RowQuick, "timeQuick");
            for (int i = 0; i < QuickModes.Length; i++)
            {
                int k = i;
                quick[i] = new Button(() => { quickIndex = k; Select(RowQuick); QuickPicked?.Invoke(QuickModes[k]); }) { text = QuickModes[i].ToString().ToUpperInvariant() };
                quick[i].AddToClassList("timeQuickButton");
                q.Add(quick[i]);
            }

            SeasonBand(Row(body, RowMonth, "timeSeasons"), months, m => { Select(RowMonth); PickMonth(m); });

            var day = Row(body, RowDay, "timeDayRow");
            var dayLabel = new Label("DAY"); dayLabel.AddToClassList("timeRowLabel"); day.Add(dayLabel);
            var minus = new Button(() => { Select(RowDay); StepDay(-1); }) { text = "-" }; minus.AddToClassList("timeStep"); day.Add(minus);
            daySlider = new SliderInt(1, 31) { pageSize = 1, focusable = false };   // LEFT / RIGHT are Navigate's, not a second step by the focused slider
            daySlider.AddToClassList("timeDaySlider");
            daySlider.RegisterValueChangedCallback(e => { Select(RowDay); Pick(TimePicker.Compose(local.Year, local.Month, e.newValue, Minute), true); });
            day.Add(daySlider);
            var plus = new Button(() => { Select(RowDay); StepDay(1); }) { text = "+" }; plus.AddToClassList("timeStep"); day.Add(plus);
            dayValue = new Label(""); dayValue.AddToClassList("timeDayValue"); day.Add(dayValue);

            var time = Row(body, RowTime, "timeStripRow");
            strip = new TimeStrip();
            strip.Changed += (minute, final) => { Select(RowTime); Pick(local.Date.AddMinutes(minute), final); };
            time.Add(strip);
            var hours = new VisualElement(); hours.AddToClassList("timeHours");
            for (int h = 0; h <= 24; h += 3)
            {
                var l = new Label(h.ToString("00")); l.AddToClassList("timeHour");
                l.style.left = Length.Percent(h / 24f * 100f);
                hours.Add(l);
            }
            time.Add(hours);
            caption = new Label(""); caption.AddToClassList("timeCaption"); time.Add(caption);
        }

        /// <summary>
        /// The season band (four season groups, each its icon, name and three month cells) into <paramref name="band"/>; the cells into
        /// <paramref name="months"/>[1..12]; a cell calls <paramref name="picked"/> with its month. Also the HUD's quick TIME bar
        /// (GameController.QuickSky.cs, owner 2026-12-20), with short month names.
        /// </summary>
        public static void SeasonBand(VisualElement band, Button[] months, Action<int> picked, bool shortNames = false)
        {
            foreach (Season s in new[] { Season.Winter, Season.Spring, Season.Summer, Season.Autumn })
            {
                var group = new VisualElement(); group.AddToClassList("seasonGroup"); group.AddToClassList("season" + s);
                var head = new VisualElement(); head.AddToClassList("seasonHead");
                head.Add(new SeasonIcon(s));
                var name = new Label(TimePicker.Name(s)); name.AddToClassList("seasonName"); head.Add(name);
                group.Add(head);
                var cells = new VisualElement(); cells.AddToClassList("seasonMonths");
                foreach (int m in TimePicker.MonthsOf(s))
                {
                    int mm = m;
                    var b = new Button(() => picked(mm)) { text = shortNames ? TimePicker.MonthShort(m) : TimePicker.MonthName(m) };
                    b.AddToClassList("monthCell");
                    months[m] = b;
                    cells.Add(b);
                }
                group.Add(cells);
                band.Add(group);
            }
        }

        VisualElement Row(VisualElement body, int index, string cls)
        {
            var r = new VisualElement(); r.AddToClassList("timeRow"); r.AddToClassList(cls);
            body.Add(r);
            rows[index] = r;
            return r;
        }

        int Minute => local.Hour * 60 + local.Minute;

        public bool Visible => overlay != null && overlay.style.display == DisplayStyle.Flex;

        public void Open(bool openedFromSettings)
        {
            if (overlay == null) return;
            fromSettings = openedFromSettings;
            openedFrame = Time.frameCount;   // the Enter or click that opened it is not also a pick
            overlay.style.display = DisplayStyle.Flex;
            Select(row);
            Opened?.Invoke();
        }

        public void Close()
        {
            if (!Visible) return;
            if (typed != null && typed.panel?.focusController?.focusedElement == typed) typed.Blur();
            overlay.style.display = DisplayStyle.None;
            Closed?.Invoke(fromSettings);
        }

        /// <summary>The game's state into the popup: the scene's Oslo time, the sun's day there, the TIME mode, the summary and the strip's caption.</summary>
        public void Show(DateTime osloLocal, in SunDay day, TimeMode current, string summaryText, string captionText)
        {
            local = osloLocal; mode = current;
            if (summary != null) summary.text = summaryText;
            if (caption != null) caption.text = captionText;
            for (int i = 0; i < quick.Length; i++) quick[i]?.EnableInClassList("on", QuickModes[i] == current);
            for (int m = 1; m <= 12; m++) months[m]?.EnableInClassList("on", m == local.Month);
            if (daySlider != null)
            {
                daySlider.SetValueWithoutNotify(local.Day);   // before and after the range: a shorter month must not clamp (and raise) the old day
                daySlider.highValue = DateTime.DaysInMonth(local.Year, local.Month);
                daySlider.SetValueWithoutNotify(local.Day);
            }
            if (dayValue != null) dayValue.text = $"{local.Day} {TimePicker.MonthShort(local.Month)} {local.Year}";
            strip?.Set(day, Minute);
            if (summary != null)
                foreach (Season s in Enum.GetValues(typeof(Season))) summary.EnableInClassList("sum" + s, s == TimePicker.SeasonOf(local.Month));
        }

        void Pick(DateTime osloLocal, bool final)
        {
            local = osloLocal;
            Picked?.Invoke(osloLocal, final);
        }

        void PickMonth(int month) => Pick(TimePicker.NearestMonth(local, month), true);

        void StepDay(int d)
        {
            var next = local.AddDays(d);   // across month ends too
            Pick(next, true);
        }

        void Select(int r)
        {
            row = r;
            for (int i = 0; i < Rows; i++) rows[i]?.EnableInClassList("selected", i == row);
            for (int i = 0; i < quick.Length; i++) quick[i]?.EnableInClassList("selected", row == RowQuick && i == quickIndex);
        }

        bool Typing => typed != null && typed.panel?.focusController?.focusedElement == typed;

        /// <summary>Every frame (HudController.Update): keyboard and gamepad while the popup is open.</summary>
        public void Navigate()
        {
            if (!Visible || Time.frameCount == openedFrame || Typing) return;
            var kb = UnityEngine.InputSystem.Keyboard.current;
            var gp = UnityEngine.InputSystem.Gamepad.current;
            int move = 0, step = 0; bool enter = false, fast = false;
            if (kb != null)
            {
                if (kb.upArrowKey.wasPressedThisFrame || kb.wKey.wasPressedThisFrame) move = -1;
                if (kb.downArrowKey.wasPressedThisFrame || kb.sKey.wasPressedThisFrame) move = 1;
                if (kb.leftArrowKey.wasPressedThisFrame || kb.aKey.wasPressedThisFrame) step = -1;
                if (kb.rightArrowKey.wasPressedThisFrame || kb.dKey.wasPressedThisFrame) step = 1;
                enter = kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame;
                fast = kb.shiftKey.isPressed;
            }
            if (gp != null)
            {
                if (gp.buttonEast.wasPressedThisFrame) { Close(); return; }
                if (gp.dpad.up.wasPressedThisFrame) move = -1;
                if (gp.dpad.down.wasPressedThisFrame) move = 1;
                if (gp.dpad.left.wasPressedThisFrame) step = -1;
                if (gp.dpad.right.wasPressedThisFrame) step = 1;
                if (gp.buttonSouth.wasPressedThisFrame) enter = true;
                if (gp.leftShoulder.isPressed || gp.rightShoulder.isPressed) fast = true;
            }
            if (move != 0) Select((row + move + Rows) % Rows);
            if (step == 0 && !enter) return;
            switch (row)
            {
                case RowQuick:
                    if (step != 0) { quickIndex = (quickIndex + step + quick.Length) % quick.Length; Select(RowQuick); }
                    if (enter) QuickPicked?.Invoke(QuickModes[quickIndex]);
                    break;
                case RowMonth:
                    if (step != 0) Pick(TimePicker.StepMonth(local, step), true);   // DECEMBER → JANUARY is the next year
                    break;
                case RowDay:
                    if (step != 0) StepDay(step);
                    break;
                case RowTime:
                    if (step != 0) Pick(local.Date.AddMinutes(((Minute / 15 + step * (fast ? 4 : 1)) * 15 % 1440 + 1440) % 1440), true);
                    break;
                case RowType:
                    if (enter && typed != null) typed.schedule.Execute(() => typed.Focus()).ExecuteLater(50);   // after this Enter has been handled
                    break;
            }
        }

        /// <summary>
        /// The 24-hour strip: one column per sample coloured by the sun's height (night, twilight, golden, day), the horizon,
        /// the sun's path, sunrise and sunset ticks, and the picked minute with the sun on its path. Click or drag to pick
        /// (5-minute steps); a drag raises its moves with final = false and the release with final = true.
        /// </summary>
        sealed class TimeStrip : VisualElement
        {
            public event Action<int, bool> Changed;
            SunDay day;
            bool hasDay, dragging;
            int minute;
            const float MaxDeg = 60f;   // the strip's top and bottom: ±60° (Norway's sun peaks at ~54°)

            public TimeStrip()
            {
                AddToClassList("timeStrip");
                generateVisualContent += Draw;
                RegisterCallback<PointerDownEvent>(e => { dragging = true; this.CapturePointer(e.pointerId); Raise(e.localPosition.x, false); e.StopPropagation(); });
                RegisterCallback<PointerMoveEvent>(e => { if (dragging && this.HasPointerCapture(e.pointerId)) Raise(e.localPosition.x, false); });
                RegisterCallback<PointerUpEvent>(e => { if (!dragging) return; dragging = false; this.ReleasePointer(e.pointerId); Raise(e.localPosition.x, true); });
                RegisterCallback<PointerCaptureOutEvent>(_ => dragging = false);
            }

            public void Set(in SunDay d, int pickedMinute)
            {
                day = d; hasDay = d.Elevation != null; minute = pickedMinute;
                MarkDirtyRepaint();
            }

            void Raise(float x, bool final)
            {
                float w = contentRect.width;
                if (w <= 0f) return;
                int m = Mathf.RoundToInt(Mathf.Clamp01(x / w) * 1440f / 5f) * 5;
                minute = Mathf.Min(m, 1435);
                MarkDirtyRepaint();
                Changed?.Invoke(minute, final);
            }

            static Color Sky(float el)
            {
                // night → astronomical/nautical → civil → golden → day (SunPosition.PhaseOf), blended between the bands.
                var night = new Color(0.06f, 0.08f, 0.17f); var naut = new Color(0.16f, 0.18f, 0.38f); var civil = new Color(0.42f, 0.33f, 0.58f);
                var golden = new Color(0.95f, 0.62f, 0.30f); var day = new Color(0.45f, 0.70f, 0.95f);
                if (el < -12f) return Color.Lerp(night, naut, Mathf.InverseLerp(-18f, -12f, el));
                if (el < -6f) return Color.Lerp(naut, civil, Mathf.InverseLerp(-12f, -6f, el));
                if (el < -0.833f) return Color.Lerp(civil, golden, Mathf.InverseLerp(-6f, -0.833f, el));
                return Color.Lerp(golden, day, Mathf.InverseLerp(-0.833f, 8f, el));
            }

            void Draw(MeshGenerationContext mgc)
            {
                var r = contentRect;
                if (r.width <= 0f || r.height <= 0f) return;
                var p = mgc.painter2D;
                float H(float el) => r.y + r.height * 0.5f - Mathf.Clamp(el, -MaxDeg, MaxDeg) / MaxDeg * r.height * 0.5f;
                float X(float m) => r.x + m / 1440f * r.width;
                if (hasDay)
                {
                    var el = day.Elevation;
                    for (int i = 0; i < el.Length - 1; i++)
                    {
                        p.fillColor = Sky(0.5f * (el[i] + el[i + 1]));
                        float x0 = X(i * day.StepMinutes), x1 = X((i + 1) * day.StepMinutes) + 0.6f;
                        p.BeginPath(); p.MoveTo(new Vector2(x0, r.y)); p.LineTo(new Vector2(x1, r.y)); p.LineTo(new Vector2(x1, r.yMax)); p.LineTo(new Vector2(x0, r.yMax)); p.ClosePath(); p.Fill();
                    }
                }
                // Hour lines every 3 h, the horizon.
                p.lineWidth = 1f; p.strokeColor = new Color(1f, 1f, 1f, 0.18f);
                for (int h = 3; h < 24; h += 3) { p.BeginPath(); p.MoveTo(new Vector2(X(h * 60), r.y)); p.LineTo(new Vector2(X(h * 60), r.yMax)); p.Stroke(); }
                p.strokeColor = new Color(1f, 1f, 1f, 0.55f); p.lineWidth = 1.5f;
                p.BeginPath(); p.MoveTo(new Vector2(r.x, H(0f))); p.LineTo(new Vector2(r.xMax, H(0f))); p.Stroke();
                if (!hasDay) return;
                // The sun's path.
                p.strokeColor = new Color(1f, 0.86f, 0.35f, 0.95f); p.lineWidth = 2.2f; p.lineJoin = LineJoin.Round;
                p.BeginPath();
                for (int i = 0; i < day.Elevation.Length; i++)
                {
                    var v = new Vector2(X(i * day.StepMinutes), H(day.Elevation[i]));
                    if (i == 0) p.MoveTo(v); else p.LineTo(v);
                }
                p.Stroke();
                // Sunrise and sunset ticks on the horizon.
                p.strokeColor = new Color(1f, 0.95f, 0.75f, 1f); p.lineWidth = 2.5f;
                foreach (int m in new[] { day.SunriseMinute, day.SunsetMinute })
                    if (m >= 0 && m < 1440) { p.BeginPath(); p.MoveTo(new Vector2(X(m), H(0f) - 9f)); p.LineTo(new Vector2(X(m), H(0f) + 9f)); p.Stroke(); }
                // The picked minute: a line and the sun (or a pale disc when it is down) on its path.
                float xm = X(minute);
                p.strokeColor = Color.white; p.lineWidth = 2f;
                p.BeginPath(); p.MoveTo(new Vector2(xm, r.y)); p.LineTo(new Vector2(xm, r.yMax)); p.Stroke();
                float f = minute / (float)day.StepMinutes; int i0 = Mathf.Clamp(Mathf.FloorToInt(f), 0, day.Elevation.Length - 2);
                float e = Mathf.Lerp(day.Elevation[i0], day.Elevation[i0 + 1], f - i0);
                p.fillColor = e >= -0.833f ? new Color(1f, 0.85f, 0.25f) : new Color(0.75f, 0.80f, 0.92f);
                p.strokeColor = new Color(0f, 0f, 0f, 0.6f); p.lineWidth = 1.5f;
                p.BeginPath(); p.Arc(new Vector2(xm, H(e)), 7f, Angle.Degrees(0f), Angle.Degrees(360f)); p.ClosePath(); p.Fill(); p.Stroke();
            }
        }

        /// <summary>A season's icon in its colour (the element's text colour), drawn with Painter2D in a 24 × 24 view box:
        /// a snowflake, a sprout, a sun, a falling leaf.</summary>
        sealed class SeasonIcon : VisualElement
        {
            readonly Season season;
            public SeasonIcon(Season s) { season = s; AddToClassList("seasonIcon"); pickingMode = PickingMode.Ignore; generateVisualContent += Draw; }

            void Draw(MeshGenerationContext mgc)
            {
                var r = contentRect;
                float k = Mathf.Min(r.width, r.height) / 24f;
                if (k <= 0f) return;
                var o = new Vector2(r.x + (r.width - 24f * k) * 0.5f, r.y + (r.height - 24f * k) * 0.5f);
                Vector2 P(float x, float y) => o + new Vector2(x, y) * k;
                var p = mgc.painter2D;
                var c = resolvedStyle.color;
                p.strokeColor = c; p.fillColor = c; p.lineCap = LineCap.Round; p.lineJoin = LineJoin.Round;
                switch (season)
                {
                    case Season.Winter:   // six arms with a V near each tip
                        p.lineWidth = 1.8f * k;
                        for (int a = 0; a < 6; a++)
                        {
                            float t = a * Mathf.PI / 3f;
                            var d = new Vector2(Mathf.Sin(t), -Mathf.Cos(t)); var n = new Vector2(d.y, -d.x);
                            Vector2 Q(float along, float side) => new Vector2(12f, 12f) + d * along + n * side;
                            p.BeginPath(); p.MoveTo(P(12f, 12f)); var tip = Q(10f, 0f); p.LineTo(P(tip.x, tip.y)); p.Stroke();
                            var v0 = Q(9f, 3f); var v1 = Q(6.5f, 0f); var v2 = Q(9f, -3f);
                            p.BeginPath(); p.MoveTo(P(v0.x, v0.y)); p.LineTo(P(v1.x, v1.y)); p.LineTo(P(v2.x, v2.y)); p.Stroke();
                        }
                        break;
                    case Season.Spring:   // a stem with two leaves
                        p.lineWidth = 1.8f * k;
                        p.BeginPath(); p.MoveTo(P(12f, 22f)); p.LineTo(P(12f, 9f)); p.Stroke();
                        p.BeginPath(); p.MoveTo(P(12f, 13f)); p.BezierCurveTo(P(10f, 6f), P(5f, 5f), P(3f, 6f)); p.BezierCurveTo(P(3f, 11f), P(7f, 14f), P(12f, 13f)); p.ClosePath(); p.Fill();
                        p.BeginPath(); p.MoveTo(P(12f, 10f)); p.BezierCurveTo(P(13f, 4f), P(18f, 2f), P(21f, 3f)); p.BezierCurveTo(P(21f, 8f), P(17f, 11f), P(12f, 10f)); p.ClosePath(); p.Fill();
                        break;
                    case Season.Summer:   // a disc and eight rays
                        p.BeginPath(); p.Arc(P(12f, 12f), 4.6f * k, Angle.Degrees(0f), Angle.Degrees(360f)); p.ClosePath(); p.Fill();
                        p.lineWidth = 2f * k;
                        for (int a = 0; a < 8; a++)
                        {
                            float t = a * Mathf.PI / 4f; var d = new Vector2(Mathf.Cos(t), Mathf.Sin(t));
                            p.BeginPath(); p.MoveTo(P(12f + d.x * 7.5f, 12f + d.y * 7.5f)); p.LineTo(P(12f + d.x * 10.5f, 12f + d.y * 10.5f)); p.Stroke();
                        }
                        break;
                    default:              // a tilted leaf with its stalk and midrib
                        p.BeginPath(); p.MoveTo(P(5f, 19f)); p.BezierCurveTo(P(4f, 9f), P(11f, 3f), P(21f, 3f)); p.BezierCurveTo(P(21f, 13f), P(15f, 20f), P(5f, 19f)); p.ClosePath(); p.Fill();
                        p.lineWidth = 1.6f * k;
                        p.BeginPath(); p.MoveTo(P(2f, 22f)); p.LineTo(P(7f, 17f)); p.Stroke();
                        p.strokeColor = new Color(0f, 0f, 0f, 0.45f); p.lineWidth = 1.1f * k;
                        p.BeginPath(); p.MoveTo(P(7f, 17f)); p.LineTo(P(17f, 7f)); p.Stroke();
                        break;
                }
            }
        }
    }
}
