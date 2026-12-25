using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Rally.UI
{
    /// <summary>
    /// MY BIRDS (owner 2026-12-25), the popup of Hud.uxml's birdOverlay: the checklist (ALL / SEEN / NOT SEEN, a search, a tick and a line for each species) and, a
    /// click on a species further, its sightings with the place and a note to type in. What it shows comes from GameController.BirdBook.cs, which hears what
    /// the player does. Typed and stored text stands in labels that read no tags.
    /// </summary>
    public sealed class BirdListView
    {
        /// <summary>A row of the checklist: a group's heading (<see cref="Heading"/> set) or a species.</summary>
        public struct Row
        {
            public string Heading, Norwegian, English, Info;
            public int Species;
            public bool Seen;
        }

        /// <summary>A sighting as shown; <see cref="Key"/> is handed back with what the player does to it.</summary>
        public struct Sighting
        {
            public object Key;
            public string Place, Note, Info;
            /// <summary>It has a position: SHOW ON MAP; DRIVE THERE (not in a friends' room, where the stage is everybody's).</summary>
            public bool Map, Drive;
        }

        /// <summary>The filter (0 ALL, 1 SEEN, 2 NOT SEEN) and the search text, changed.</summary>
        public event Action<int, string> Asked;
        /// <summary>A species' row, or its tick box.</summary>
        public event Action<int> Opened, Ticked;
        public event Action<object, string> PlaceTyped, NoteTyped;
        public event Action<object> DeleteClicked, MapClicked, DriveClicked;
        public event Action DeleteAllClicked;

        /// <summary>A row's height in panel pixels: with a mouse, and for a finger (the panel is 0.6 of its pixels on a phone, so 40 px there).</summary>
        public const float RowHeight = 42f, TouchRowHeight = 68f;

        readonly VisualElement overlay, tools;
        readonly Button back, deleteAll;
        readonly Button[] filters;
        readonly TextField search;
        readonly Label title, summary, warning;
        readonly ListView list;
        readonly ScrollView sightings;
        List<Row> rows = new List<Row>();
        int filter;

        public BirdListView(VisualElement overlay)
        {
            this.overlay = overlay;
            title = overlay.Q<Label>("birdTitle"); summary = overlay.Q<Label>("birdSummary"); warning = overlay.Q<Label>("birdWarning");
            tools = overlay.Q("birdTools"); sightings = overlay.Q<ScrollView>("birdSightings");
            back = overlay.Q<Button>("birdBack"); deleteAll = overlay.Q<Button>("birdDeleteAll");
            back.RegisterCallback<ClickEvent>(_ => ShowList());
            deleteAll.RegisterCallback<ClickEvent>(_ => DeleteAllClicked?.Invoke());
            filters = new[] { overlay.Q<Button>("birdAll"), overlay.Q<Button>("birdSeen"), overlay.Q<Button>("birdNotSeen") };
            for (int i = 0; i < filters.Length; i++) { int k = i; filters[i].RegisterCallback<ClickEvent>(_ => { filter = k; ShowList(); }); }
            search = overlay.Q<TextField>("birdSearch");
            search.textEdition.placeholder = "search";
            search.RegisterValueChangedCallback(_ => ShowList());
            LeaveOnKey(search);
            list = overlay.Q<ListView>("birdList");
            list.virtualizationMethod = CollectionVirtualizationMethod.FixedHeight;
            list.selectionType = SelectionType.None;
            list.makeItem = MakeRow;
            list.bindItem = (e, i) => Bind(e, rows[i]);
            list.itemsSource = rows;
        }

        /// <summary>True while one species' sightings show instead of the checklist.</summary>
        public bool SpeciesOpen => sightings.style.display == DisplayStyle.Flex;

        /// <summary>Back to the checklist, asked for again with the filter and the search as they stand.</summary>
        public void ShowList() => Asked?.Invoke(filter, search.value);

        void Page(string titleText, string summaryText, bool species)
        {
            title.text = titleText; summary.text = summaryText;
            Show(back, species); Show(sightings, species);
            Show(tools, !species); Show(list, !species); Show(deleteAll, !species);
        }

        /// <summary>The checklist. <paramref name="note"/>: a line in red under the summary (not saved …), or null.</summary>
        public void ShowRows(string summaryText, string note, List<Row> what)
        {
            Page("MY BIRDS", summaryText, false);
            ShowWarning(note);
            for (int i = 0; i < filters.Length; i++) filters[i].EnableInClassList("on", i == filter);
            rows = what;
            bool finger = false;
            for (var e = overlay; e != null; e = e.parent) finger |= e.ClassListContains("touch") || e.ClassListContains("narrow");
            list.fixedItemHeight = finger ? TouchRowHeight : RowHeight;
            list.itemsSource = rows;
            list.RefreshItems();
        }

        public void ShowWarning(string note) { warning.text = note ?? ""; Show(warning, !string.IsNullOrEmpty(note)); }

        static void Show(VisualElement e, bool on) => e.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
        static T Classed<T>(T e, string classes) where T : VisualElement { foreach (var c in classes.Split(' ')) e.AddToClassList(c); return e; }
        static Label Text(string text, string classes) => Classed(new Label(text ?? "") { enableRichText = false }, classes);

        // ---- the checklist's rows (made once per line on the screen, filled as the list scrolls) ----

        VisualElement MakeRow()
        {
            var row = Classed(new VisualElement(), "birdRow");
            row.Add(Text("", "birdHead"));
            // Buttons: a finger that scrolls the list takes the press from them.
            var tick = Classed(new Button { tooltip = "Tick or untick this species by hand" }, "birdTick");
            var mark = Classed(new VisualElement { pickingMode = PickingMode.Ignore }, "birdMark");
            mark.generateVisualContent += DrawTick;
            tick.Add(mark);
            tick.RegisterCallback<ClickEvent>(_ => Ticked?.Invoke(((Row)row.userData).Species));
            row.Add(tick);
            var open = Classed(new Button(), "birdOpen");
            open.RegisterCallback<ClickEvent>(_ => Opened?.Invoke(((Row)row.userData).Species));
            var names = Classed(new VisualElement { pickingMode = PickingMode.Ignore }, "birdNames");
            var no = Text("", "birdNo"); var en = Text("", "birdEn"); var info = Text("", "birdInfo");
            foreach (var l in new[] { no, en, info }) l.pickingMode = PickingMode.Ignore;
            names.Add(no); names.Add(en);
            open.Add(names); open.Add(info);
            row.Add(open);
            return row;
        }

        static void Bind(VisualElement row, Row r)
        {
            row.userData = r;
            bool head = r.Heading != null;
            var h = row.Q<Label>(className: "birdHead"); h.text = r.Heading ?? ""; Show(h, head);
            var tick = row.Q<Button>(className: "birdTick"); var open = row.Q<Button>(className: "birdOpen");
            Show(tick, !head); Show(open, !head);
            if (head) return;
            row.EnableInClassList("seen", r.Seen);
            tick.Q(className: "birdMark").MarkDirtyRepaint();
            row.Q<Label>(className: "birdNo").text = r.Norwegian;
            row.Q<Label>(className: "birdEn").text = r.English;
            var info = row.Q<Label>(className: "birdInfo"); info.text = r.Info; Show(info, r.Info.Length > 0);
        }

        /// <summary>The tick, drawn: the web build's only font has none.</summary>
        static void DrawTick(MeshGenerationContext ctx)
        {
            var e = ctx.visualElement;
            var row = e.parent?.parent;
            if (row == null || !row.ClassListContains("seen")) return;
            var r = e.contentRect;
            var p = ctx.painter2D;
            p.strokeColor = new Color32(20, 20, 20, 255); p.lineWidth = r.width * 0.16f; p.lineCap = LineCap.Round; p.lineJoin = LineJoin.Round;
            p.BeginPath();
            p.MoveTo(new Vector2(r.width * 0.2f, r.height * 0.52f)); p.LineTo(new Vector2(r.width * 0.42f, r.height * 0.74f)); p.LineTo(new Vector2(r.width * 0.8f, r.height * 0.28f));
            p.Stroke();
        }

        // ---- one species ----

        public void ShowSpecies(string name, string summaryText, IReadOnlyList<Sighting> what)
        {
            Page(name, summaryText, true);
            sightings.Clear();
            sightings.scrollOffset = Vector2.zero;
            if (what.Count == 0) { sightings.Add(Text("Not seen yet. Click one in the game, or tick it in the list if you have seen it.", "top10Empty")); return; }
            foreach (var s in what)
            {
                var key = s.Key;
                var card = Classed(new VisualElement(), "birdCard");
                card.Add(Text(s.Info, "birdInfo"));
                card.Add(Field("PLACE", s.Place, 60, "no place yet: type one", t => PlaceTyped?.Invoke(key, t)));
                card.Add(Field("NOTE", s.Note, 200, "write a note", t => NoteTyped?.Invoke(key, t)));
                var buttons = Classed(new VisualElement(), "row birdButtons");
                if (s.Map) buttons.Add(Action("SHOW ON MAP", "teamAction", () => MapClicked?.Invoke(key)));
                if (s.Drive) buttons.Add(Action("DRIVE THERE", "teamAction", () => DriveClicked?.Invoke(key)));
                buttons.Add(Action("DELETE", "teamAction birdDelete", () => DeleteClicked?.Invoke(key)));
                card.Add(buttons);
                sightings.Add(card);
            }
        }

        static Button Action(string text, string classes, Action click)
        {
            var b = Classed(new Button { text = text }, classes);
            b.RegisterCallback<ClickEvent>(_ => click());
            return b;
        }

        static VisualElement Field(string label, string value, int max, string placeholder, Action<string> typed)
        {
            var row = Classed(new VisualElement(), "row birdField");
            row.Add(Text(label, "birdLabel"));
            var f = Classed(new TextField { maxLength = max, value = value ?? "" }, "birdText");
            f.textEdition.placeholder = placeholder;
            LeaveOnKey(f);
            f.RegisterCallback<FocusOutEvent>(_ => { if (f.value != value) typed(value = f.value); });
            row.Add(f);
            return row;
        }

        /// <summary>Enter keeps what is typed, Esc puts back what was there (the text field's own rule); both leave it, a moment later: the field takes the focus back on these keys, and
        /// the game must still see it typing in this frame, or Esc would close the popup too.</summary>
        static void LeaveOnKey(TextField f) => f.RegisterCallback<KeyDownEvent>(e =>
        {
            if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter || e.keyCode == KeyCode.Escape) f.schedule.Execute(() => f.Blur());
        }, TrickleDown.TrickleDown);
    }
}
