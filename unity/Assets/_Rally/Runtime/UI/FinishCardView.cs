using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Rally.UI
{
    /// <summary>What the time card shows; the texts are made by GameController.FinishCard.cs.</summary>
    public sealed class FinishCard
    {
        /// <summary>The finish road's number as signed ("63", "E39"; null: none).</summary>
        public string Title, Driver, Car, Road, Penalties, Time, Km;
        /// <summary>Seconds to the best run (NaN: none).</summary>
        public double Gap = double.NaN;
        public bool Learner, NewBest, HasList;
        /// <summary>About every 2 km: distance, time, seconds to the best run there.</summary>
        public readonly List<(string Km, string Time, double Gap)> Splits = new List<(string, string, double)>();
        /// <summary>Label and value, three to a row.</summary>
        public readonly List<(string Label, string Value)> Facts = new List<(string, string)>();
    }

    /// <summary>
    /// The time card at the finish (owner 2026-12-22: "make your own design for the time card, the point was being the fields"): the time large,
    /// the figures under it, and the splits as posts along a road up to the finish, green where faster than the best run, red where slower.
    /// Laid out at one size and scaled to fit any screen. Closes with the red X, Esc or DRIVE ON; also RESTART and TOP 10.
    /// </summary>
    public sealed class FinishCardView
    {
        public event Action Closed, Restart, TopTen;
        readonly VisualElement overlay, holder;

        public FinishCardView(VisualElement overlay)
        {
            this.overlay = overlay;
            holder = new VisualElement();
            holder.AddToClassList("timeCardHolder");
            overlay.Add(holder);
            overlay.RegisterCallback<GeometryChangedEvent>(_ => Fit());
            holder.RegisterCallback<GeometryChangedEvent>(_ => Fit());
        }

        public bool Visible => overlay.style.display == DisplayStyle.Flex;
        public void Hide() => overlay.style.display = DisplayStyle.None;

        void Fit()
        {
            float w = overlay.layout.width, h = overlay.layout.height, cw = holder.layout.width, ch = holder.layout.height;
            if (!(w > 0) || !(h > 0) || !(cw > 0) || !(ch > 0)) return;
            float k = Mathf.Min(1.15f, (w - 28f) / cw, (h - 24f) / ch);
            holder.style.scale = new Scale(new Vector3(k, k, 1f));
        }

        static VisualElement Box(VisualElement parent, string cls)
        {
            var e = new VisualElement();
            foreach (var c in cls.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)) e.AddToClassList(c);
            parent.Add(e);
            return e;
        }

        static Label Text(VisualElement parent, string text, string cls)
        {
            var l = new Label(text ?? "");
            foreach (var c in cls.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)) l.AddToClassList(c);
            parent.Add(l);
            return l;
        }

        static void Button(VisualElement parent, string text, string tip, string cls, Action click)
        {
            var b = new Button(click) { text = text, tooltip = tip };
            b.AddToClassList(cls);
            parent.Add(b);
        }

        static void Gap(VisualElement parent, double gap, string cls)
        {
            Text(parent, double.IsNaN(gap) ? "" : Rally.Core.StageRecord.Gap(gap), cls + (gap < 0 ? " tcFaster" : gap > 0 ? " tcSlower" : ""));
        }

        /// <summary>One post on the road: the line down through it, the dot, the distance, the time and the gap.</summary>
        static void Post(VisualElement parent, string cls, string name, string time, double gap)
        {
            var row = Box(parent, "tcPost " + cls);
            var road = Box(row, "tcRoad");
            Box(road, "tcLine"); Box(road, "tcDot");
            Text(row, name, "tcKm");
            Text(row, time, "tcTime");
            Gap(row, gap, "tcGap");
        }

        public void Show(FinishCard c)
        {
            holder.Clear();
            var card = Box(holder, "timeCard");
            var head = Box(card, "tcHead");
            if (!string.IsNullOrEmpty(c.Road)) Text(head, c.Road, c.Road.StartsWith("E") ? "tcShield tcEuropean" : "tcShield");
            Text(head, c.Title, "tcTitle");
            Button(head, "X", "Close and drive on (Esc)", "closeX", () => Closed?.Invoke());

            var driver = Box(card, "tcDriverRow");
            if (c.Learner) Text(driver, "L", "learnerPlate");
            Text(driver, c.Driver, "tcDriver");
            Text(driver, c.Car, "tcCar");

            var result = Box(card, "tcResult");
            Text(result, c.Time, "tcBig");
            var side = Box(result, "tcSide");
            if (c.NewBest) Text(side, "NEW BEST", "tcNewBest");
            Gap(side, c.Gap, "tcBigGap");
            if (!string.IsNullOrEmpty(c.Penalties)) Text(card, c.Penalties, "tcPenalties");

            VisualElement line = null;
            for (int i = 0; i < c.Facts.Count; i++)
            {
                if (i % 3 == 0) line = Box(card, "tcFacts");
                var f = Box(line, "tcFact");
                Text(f, c.Facts[i].Label, "tcLabel");
                Text(f, c.Facts[i].Value, "tcValue");
            }

            if (c.Splits.Count > 0)
            {
                var top = Box(card, "tcPost tcTop");
                Box(top, "tcRoad");
                Text(top, "SPLIT", "tcKm tcLabel"); Text(top, "TIME", "tcTime tcLabel"); Text(top, "TO BEST", "tcGap tcLabel");
                var list = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
                list.AddToClassList("tcList");
                card.Add(list);
                for (int i = 0; i < c.Splits.Count; i++) Post(list, i == 0 ? "tcFirst" : "", c.Splits[i].Km, c.Splits[i].Time, c.Splits[i].Gap);
                Post(card, "tcLast", c.Km, c.Time, c.Gap);
            }

            var buttons = Box(card, "tcButtons");
            Button(buttons, "DRIVE ON", "Free drive from here (Esc)", "smallButton", () => Closed?.Invoke());
            Button(buttons, "RESTART", "The route again from its start (R)", "smallButton", () => Restart?.Invoke());
            if (c.HasList) Button(buttons, "TOP 10", "The route's ten best drivers", "smallButton", () => TopTen?.Invoke());
            overlay.style.display = DisplayStyle.Flex;
            Fit();
        }
    }
}
