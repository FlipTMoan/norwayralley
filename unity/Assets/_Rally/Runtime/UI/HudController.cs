using UnityEngine;
using UnityEngine.UIElements;

namespace Rally.UI
{
    /// <summary>
    /// UI Toolkit HUD (port of the HUD block in legacy-js/index.html + main.js): speed, gear, rpm bar, stage
    /// clock, the pace-note box (metres to the next turn and its kind; the direction arrow lies on the road since
    /// 2026-11-20, Gameplay/RoadArrow), surface tag and damage. Element names match Hud.uxml.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class HudController : MonoBehaviour
    {
        Label speed, speedUnit, gear, clock, penalty, noteDist, surface, status, distLeft;
        TurnArrow turnArrow;
        Label healthText, healthParts, slowReason, roadHint;
        VisualElement rpmBar, damageBar, turnBox, startScreen, redFlash;
        float flashUntil;
        const float FlashSeconds = 0.45f;
        Label startInfo, roomStatus;
        TextField roomCode;

        /// <summary>Start-screen buttons (index.html: START ENGINE, HOST A ROOM, JOIN). GameController subscribes.</summary>
        public event System.Action StartClicked, HostClicked;
        /// <summary>CHOOSE ROUTE (start screen and the HUD's MAP button: the route screen) and three quick taps on the speed (debug on phones).</summary>
        public event System.Action MapClicked, DebugTapped;
        /// <summary>Any tap on the speedometer (the dial or the digits): re-centres tilt steering (GameController.Tilt).</summary>
        public event System.Action SpeedoTapped;
        /// <summary>COPY in the debug window: the game puts the whole debug snapshot on the clipboard (also F9).</summary>
        public event System.Action DebugCopyClicked;
        /// <summary>SHARE on the start screen: the game copies the full share link (stage, settings, where the car stands).</summary>
        public event System.Action ShareClicked;
        /// <summary>LEARNER on the start screen (GameController.Learner.cs toggles it).</summary>
        public event System.Action LearnerClicked;
        /// <summary>STOP FOLLOWING, on the start screen and while driving (GameController.Gps.cs; it is started with MODE: FOLLOW GPS and START ENGINE).</summary>
        public event System.Action GpsClicked;
        bool gps;
        /// <summary>The HUD's MENU button (Esc on a keyboard): back to the start screen.</summary>
        public event System.Action MenuClicked;
        /// <summary>The HUD's RECOVER button (R): repaired and back at the start. TO ROAD (Backspace / gamepad View; shown while stuck): back onto the road here. HELP's WELCOME button: the welcome card again.</summary>
        public event System.Action RecoverClicked, ToRoadClicked, WelcomeHelpClicked;
        /// <summary>The driving HUD's TIME and WEATHER buttons (GameController.QuickSky.cs opens the quick bar).</summary>
        public event System.Action TimeQuickClicked, WeatherQuickClicked;
        VisualElement quickBar, quickChips, quickSeasons;
        VisualElement raceBox; Label racePos, raceGaps;
        Label quickTitle;
        System.Action<int> quickChosen;
        VisualElement speedSign, welcomeOverlay, welcomeRows;
        Label speedSignText, welcomeTitle, welcomeGoal, welcomeHint;
        Button roadButton;
        int signShown = -1;
        /// <summary>A roadside repair button: 1 CHANGE WHEEL, 2 PATCH RADIATOR (T / F on a keyboard).</summary>
        public event System.Action<int> RepairClicked;
        /// <summary>The VIEW button at a lookout (GameController.View).</summary>
        public event System.Action ViewClicked;
        VisualElement repairPanel, repairTrack, repairBar, repairWork;
        Button repairWheel, repairRadiator;
        Label repairInfo;
        Button gearboxBtn, slideBtn, timeBtn;
        TimePickerView timeView;
        /// <summary>The graphical TIME picker (date and time popup); GameController.Time.cs fills it and takes its picks.</summary>
        public TimePickerView TimeView => timeView;
        TextField timeField, quickTimeField;
        string timeShown;
        /// <summary>A date and hour typed in the TIME field of the settings (Enter or leaving it); the TIME button is a <see cref="SettingStep"/>.</summary>
        public event System.Action<string> TimeTyped;
        Label debugText, helpLine;
        VisualElement debugPanel;
        VisualElement touchControls, hud;
        bool menu;
        readonly float[] speedTaps = new float[3];
        int tapIndex;
        public event System.Action<string> JoinClicked;
        SpeedDialView speedDial;

        /// <summary>SETTINGS > SPEEDOMETER: the analogue dial (true, the default) or the digital row with the rpm bar.</summary>
        public bool SpeedoDial
        {
            get => hud != null && hud.ClassListContains("dialMode");
            set => hud?.EnableInClassList("dialMode", value && speedDial != null);
        }
        /// <summary>SETTINGS > STEERING: TILT on a touch screen: big BRAKE (left) and GAS (right) circles, no steer buttons (Hud.uss .tilt).</summary>
        public bool TiltMode { set => hud?.EnableInClassList("tilt", value); }
        public bool Visible { set => root.style.display = value ? DisplayStyle.Flex : DisplayStyle.None; }
        VisualElement root;

        void OnEnable()
        {
            root = GetComponent<UIDocument>().rootVisualElement;
            speedUnit = root.Q<Label>("speedUnit");
            speed = root.Q<Label>("speed"); gear = root.Q<Label>("gear"); clock = root.Q<Label>("clock");
            penalty = root.Q<Label>("penalty"); noteDist = root.Q<Label>("noteDist");
            surface = root.Q<Label>("surface"); status = root.Q<Label>("status"); distLeft = root.Q<Label>("distLeft");
            rpmBar = root.Q("rpmBar"); damageBar = root.Q("damageBar"); healthText = root.Q<Label>("healthText"); healthParts = root.Q<Label>("healthParts"); slowReason = root.Q<Label>("slowReason"); roadHint = root.Q<Label>("roadHint"); turnBox = root.Q("turnBox"); redFlash = root.Q("redFlash");
            turnArrow = new TurnArrow(); turnBox?.Insert(0, turnArrow);   // the pace note's arrow above the metres (owner 2026-12-20)
            if (!TryGetComponent<LogWindow>(out _)) gameObject.AddComponent<LogWindow>();   // the log window ships with the HUD, no scene edit needed
            startScreen = root.Q("startScreen");
            startInfo = root.Q<Label>("startInfo"); roomStatus = root.Q<Label>("roomStatus"); roomCode = root.Q<TextField>("roomCode");
            root.Q<Button>("startButton")?.RegisterCallback<ClickEvent>(_ => StartClicked?.Invoke());
            root.Q<Button>("hostButton")?.RegisterCallback<ClickEvent>(_ => HostClicked?.Invoke());
            root.Q<Button>("joinButton")?.RegisterCallback<ClickEvent>(_ => JoinClicked?.Invoke(roomCode != null ? roomCode.value : ""));
            roomCode?.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) { roomCode.Blur(); JoinClicked?.Invoke(roomCode.value); }
                else if (e.keyCode == KeyCode.Escape) roomCode.Blur();
            });
            gearboxBtn = root.Q<Button>("gearboxBtn"); slideBtn = root.Q<Button>("slideBtn");
            timeBtn = root.Q<Button>("timeBtn"); timeField = root.Q<TextField>("timeField"); quickTimeField = root.Q<TextField>("quickTimeField");
            timeView = new TimePickerView(root);
            timeView.Closed += backToSettings => { if (backToSettings) SettingsVisible = true; UpdatePause(); };
            foreach (var f in new[] { timeField, quickTimeField })   // SETTINGS → TIME's box and the quick TIME bar's
            {
                f?.RegisterCallback<KeyDownEvent>(e =>
                {
                    if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) { SubmitTime(f); f.Blur(); }
                    else if (e.keyCode == KeyCode.Escape) f.Blur();
                }, TrickleDown.TrickleDown);
                f?.RegisterCallback<FocusOutEvent>(_ => SubmitTime(f));
            }
            root.Q<Button>("gpsBtn")?.RegisterCallback<ClickEvent>(_ => GpsClicked?.Invoke());
            root.Q<Button>("gpsStop")?.RegisterCallback<ClickEvent>(_ => GpsClicked?.Invoke());
            root.Q<Button>("mapBtn")?.RegisterCallback<ClickEvent>(_ => MapClicked?.Invoke());
            root.Q<Button>("mapButton")?.RegisterCallback<ClickEvent>(_ => MapClicked?.Invoke());
            root.Q<Button>("menuButton")?.RegisterCallback<ClickEvent>(_ => MenuClicked?.Invoke());
            root.Q<Button>("recoverButton")?.RegisterCallback<ClickEvent>(_ => RecoverClicked?.Invoke());
            roadButton = root.Q<Button>("roadButton");
            roadButton?.RegisterCallback<ClickEvent>(_ => ToRoadClicked?.Invoke());
            root.Q<Button>("timeButton")?.RegisterCallback<ClickEvent>(_ => QuickButton("TIME", TimeQuickClicked));
            root.Q<Button>("weatherButton")?.RegisterCallback<ClickEvent>(_ => QuickButton("WEATHER", WeatherQuickClicked));
            raceBox = root.Q("raceBox"); racePos = root.Q<Label>("racePos"); raceGaps = root.Q<Label>("raceGaps");
            quickBar = root.Q("quickBar"); quickChips = root.Q("quickChips"); quickSeasons = root.Q("quickSeasons"); quickTitle = root.Q<Label>("quickTitle");
            speedSign = root.Q("speedSign"); speedSignText = root.Q<Label>("speedSignText");
            welcomeOverlay = root.Q("welcomeOverlay"); welcomeRows = root.Q("welcomeRows");
            welcomeTitle = root.Q<Label>("welcomeTitle"); welcomeGoal = root.Q<Label>("welcomeGoal"); welcomeHint = root.Q<Label>("welcomeHint");
            root.Q<Button>("welcomeDrive")?.RegisterCallback<ClickEvent>(_ => WelcomeVisible = false);
            root.Q<Button>("welcomeClose")?.RegisterCallback<ClickEvent>(_ => WelcomeVisible = false);
            root.Q<Button>("helpWelcome")?.RegisterCallback<ClickEvent>(_ => WelcomeHelpClicked?.Invoke());
            repairPanel = root.Q("repairPanel"); repairTrack = root.Q("repairTrack"); repairBar = root.Q("repairBar"); repairInfo = root.Q<Label>("repairInfo");
            repairWheel = root.Q<Button>("repairWheel"); repairRadiator = root.Q<Button>("repairRadiator");
            repairWork = root.Q("repairWork");
            root.Q("repairIcon")?.Add(new ToolsIcon());
            ToolButton(repairWheel); ToolButton(repairRadiator);
            repairWheel?.RegisterCallback<ClickEvent>(_ => RepairClicked?.Invoke(1));
            var viewBtn = root.Q<Button>("viewButton");
            if (viewBtn != null) { viewBtn.RegisterCallback<ClickEvent>(_ => ViewClicked?.Invoke()); }
            repairRadiator?.RegisterCallback<ClickEvent>(_ => RepairClicked?.Invoke(2));
            hud = root.Q("hud");
            // The start column is at least as tall as the view: centred when it fits, scrolls when it does not (phones).
            var scroll = root.Q<ScrollView>("startScroll"); var column = root.Q("startColumn");
            scroll?.contentViewport.RegisterCallback<GeometryChangedEvent>(e => column.style.minHeight = e.newRect.height);
            helpOverlay = root.Q("helpOverlay");
            root.Q<Button>("helpButton")?.RegisterCallback<ClickEvent>(_ => HelpVisible = !HelpVisible);
            root.Q<Button>("helpBtn")?.RegisterCallback<ClickEvent>(_ => HelpVisible = true);
            root.Q<Button>("shareBtn")?.RegisterCallback<ClickEvent>(_ => ShareClicked?.Invoke());
            root.Q<Button>("learnerBadge")?.RegisterCallback<ClickEvent>(_ => LearnerClicked?.Invoke());   // the L plate while driving
            root.Q<Button>("helpClose")?.RegisterCallback<ClickEvent>(_ => HelpVisible = false);
            FillWhatsNew(root);
            WireSettings();
            WireTopTen();
            if (root.Q("finishOverlay") is VisualElement fo) FinishView = new FinishCardView(fo);
            WireBirds();
            WireTeam();
            helpLine = root.Q<Label>("helpLine");
            debugPanel = root.Q("debugPanel"); debugText = root.Q<Label>("debugText");
            if (debugText != null) debugText.selection.isSelectable = true;   // drag to select; the refresh waits while a selection is up
            root.Q<Button>("debugCopy")?.RegisterCallback<ClickEvent>(_ => DebugCopyClicked?.Invoke());
            root.Q<Button>("debugClose")?.RegisterCallback<ClickEvent>(_ => DebugVisible = false);
            touchControls = root.Q("touchControls");
            driftButtons = new[] { root.Q<Button>("touchDrift"), root.Q<Button>("tiltDrift") };
            Touch("touchLeft", v => Rally.Core.TouchInput.Left = v);
            Touch("touchRight", v => Rally.Core.TouchInput.Right = v);
            DrawArrow(root.Q("touchLeft"), -1); DrawArrow(root.Q("touchRight"), 1);
            Touch("touchBrake", v => Rally.Core.TouchInput.Brake = v);
            Touch("touchThrottle", v => Rally.Core.TouchInput.Throttle = v);
            Touch("touchDrift", v => Rally.Core.TouchInput.Handbrake = v);
            Touch("tiltBrake", v => Rally.Core.TouchInput.Brake = v);   // the TILT layout's pedals (Hud.uss .tilt)
            Touch("tiltGas", v => Rally.Core.TouchInput.Throttle = v);
            Touch("tiltDrift", v => Rally.Core.TouchInput.Handbrake = v);
            // The analogue dial (SpeedDialView, owner 2026-12-12) beside the digital row; SpeedoDial picks which one shows.
            var digital = root.Q("digitalSpeedo");
            if (digital != null) { speedDial = new SpeedDialView(); digital.parent.Insert(digital.parent.IndexOf(digital) + 1, speedDial); }
            SpeedoDial = true;
            // main.js:2072 phones have no F10: three quick taps on the speedometer (the digits or the dial) open the debug window.
            EventCallback<PointerDownEvent> tap = _ =>
            {
                SpeedoTapped?.Invoke();
                speedTaps[tapIndex] = Time.unscaledTime; tapIndex = (tapIndex + 1) % 3;
                if (Time.unscaledTime - speedTaps[tapIndex] < 0.9f) { DebugTapped?.Invoke(); System.Array.Clear(speedTaps, 0, 3); }
            };
            speed?.RegisterCallback(tap);
            speedDial?.RegisterCallback(tap);
            if (speed != null) speed.pickingMode = PickingMode.Position;
            ShowStartScreen(true);   // the UXML opens on the start screen; the game's first phase (Loading) keeps it
        }

        /// <summary>A steering button's arrow, drawn: the web build's only font has no arrow signs, and the buttons stood empty (2026-12-24).</summary>
        static void DrawArrow(VisualElement button, int side)
        {
            if (button == null) return;
            button.generateVisualContent += ctx =>
            {
                var c = button.contentRect.center; float r = Mathf.Min(button.contentRect.width, button.contentRect.height) * 0.22f;
                var p = ctx.painter2D;
                p.fillColor = button.resolvedStyle.color;
                p.BeginPath();
                p.MoveTo(c + new Vector2(side * r * 1.1f, 0)); p.LineTo(c + new Vector2(-side * r * 0.8f, -r)); p.LineTo(c + new Vector2(-side * r * 0.8f, r));
                p.ClosePath(); p.Fill();
            };
        }

        /// <summary>
        /// The chosen car (owner 2026-12-12: chosen in SETTINGS, only shown on the start screen): the start screen's car panel
        /// (picture, name, stats) and the picture beside SETTINGS > CAR.
        /// </summary>
        public void SetCarShown(string name, string stats, Texture2D picture)
        {
            if (root == null) return;
            var bg = picture != null ? new StyleBackground(picture) : new StyleBackground(StyleKeyword.None);
            if (root.Q("carShownPicture") is VisualElement p) p.style.backgroundImage = bg;
            if (root.Q("carBtnPicture") is VisualElement q) q.style.backgroundImage = bg;
            if (root.Q<Label>("carShownName") is Label n) n.text = name;
            if (root.Q<Label>("carShownStats") is Label st) st.text = stats;
        }

        /// <summary>
        /// Show or hide the start screen. While it is up the driving HUD (clock, pace note, speed, status line, MENU / MAP / ?)
        /// is hidden (.menu on the HUD root) and the status line moves into the start column under START ENGINE.
        /// </summary>
        public void ShowStartScreen(bool visible)
        {
            if (startScreen == null) return;
            startScreen.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (root.Q("startBackdrop") is VisualElement b) b.style.display = visible && backdropOn ? DisplayStyle.Flex : DisplayStyle.None;
            menu = visible;
            hud?.EnableInClassList("menu", visible);
            if (visible) turnBox.style.display = DisplayStyle.None;
            else if (TeamVisible) TeamVisible = false;   // a room's stage started under the TEAM popup: the drive is not covered
            ShowTeamChrome();
            SetRacingHud(!visible);
        }

        /// <summary>True while the start screen is up.</summary>
        public bool StartScreenVisible => menu;

        /// <summary>A held touch button: pressed while the pointer is down on it, released on up, leave or cancel.</summary>
        Button[] driftButtons;
        int driftSays = -1;

        /// <summary>The drift button's word: 0 DRIFT, 1 STOP ENGINE (the car stands), 2 START ENGINE (EngineSwitch).</summary>
        public void DriftButton(int says)
        {
            if (says == driftSays || driftButtons == null) return;
            driftSays = says;
            foreach (var b in driftButtons)
                if (b != null) { b.text = says == 0 ? "DRIFT" : says == 1 ? "STOP\nENGINE" : "START\nENGINE"; b.EnableInClassList("ignition", says != 0); }
        }

        void Touch(string name, System.Action<bool> set)
        {
            var b = root.Q<Button>(name);
            if (b == null) return;
            void Down() { set(true); b.AddToClassList("held"); }
            void Up() { set(false); b.RemoveFromClassList("held"); }
            b.RegisterCallback<PointerDownEvent>(_ => Down(), TrickleDown.TrickleDown);
            b.RegisterCallback<PointerUpEvent>(_ => Up());
            b.RegisterCallback<PointerLeaveEvent>(_ => Up());
            b.RegisterCallback<PointerCancelEvent>(_ => Up());
        }

        void Update()
        {
            // Touch controls (BRAKE / GAS / DRIFT, steering circles) only on touch screens, never on desktops (owner 2026-12-10;
            // a narrow desktop window keeps its keyboard); the help line is for keyboards.
            bool touch = Rally.Geo.BrowserDom.TouchUi();
            if (touchControls != null) touchControls.style.display = touch && racingHud && !gps ? DisplayStyle.Flex : DisplayStyle.None;
            if (helpLine != null) helpLine.style.display = touch || menu || gps ? DisplayStyle.None : DisplayStyle.Flex;
            // Phones in portrait (the panel scales with the screen, see RallyPanel): buttons under the clock, a smaller car panel.
            if (hud != null && !float.IsNaN(root.layout.width)) hud.EnableInClassList("narrow", root.layout.width < 900f);
            hud?.EnableInClassList("touch", touch);   // the dial moves between the thumb clusters (Hud.uss, .dialMode.touch)
            if (redFlash != null) redFlash.style.opacity = Mathf.Clamp01((flashUntil - Time.unscaledTime) / FlashSeconds);
            NavigateSettings();
            timeView?.Navigate();
        }

        bool racingHud = true;

        /// <summary>The start screen also hides the touch buttons (they would sit on top of it).</summary>
        void SetRacingHud(bool value) { racingHud = value; if (!value) Rally.Core.TouchInput.Release(); }

        /// <summary>Learner mode: the L plates (start screen and driving HUD) red while on, gray while off (<see cref="LearnerPlateClass"/>).</summary>
        public void SetLearner(bool on) { if (root != null) ShowLearner(root, on); }

        /// <summary>Both L plates under <paramref name="root"/>: class <c>off</c> (gray L and border) while off, none while on (red L, red border).</summary>
        public static void ShowLearner(VisualElement root, bool on)
        {
            root.Q<Button>("learnerBadge")?.EnableInClassList("off", !on);
        }

        /// <summary>A short red flash over the screen (a red light run).</summary>
        public void FlashRed() => flashUntil = Time.unscaledTime + FlashSeconds;

        /// <summary>The car follows the device's position: no pedals, RECOVER or car health, STOP FOLLOWING among the buttons (Hud.uss .gps).</summary>
        public void SetGps(bool on)
        {
            gps = on;
            if (on) Rally.Core.TouchInput.Release();
            hud?.EnableInClassList("gps", on);
            var b = root?.Q<Button>("gpsBtn");
            if (b != null) b.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;   // the mode is chosen with MODE
        }

        /// <summary>The named route being driven, upper left beside the L plate; null or empty hides it.</summary>
        public void SetRouteName(string name)
        {
            var l = root?.Q<Label>("routeName");
            if (l == null) return;
            l.text = string.IsNullOrEmpty(name) ? "" : Plain(name).ToUpperInvariant();
            l.style.display = string.IsNullOrEmpty(name) ? DisplayStyle.None : DisplayStyle.Flex;
        }

        /// <summary>A route name for the HUD's font, which has no arrow ("Moelv → Brumunddal" showed a gap): a dash.</summary>
        static string Plain(string s) => s.Replace('→', '-');

        /// <summary>The start screen's route button: CHOOSE ROUTE, or what is chosen (StartChoice.ButtonText).</summary>
        public void SetRouteButton(string text) { var b = root?.Q<Button>("mapBtn"); if (b != null) b.text = Plain(text); }

        /// <summary>The start screen's line under GRAND TOUR: a named route's name, or NORWAY when <paramref name="routeName"/> is empty.</summary>
        public void SetStartTitle(string routeName)
        {
            var l = root?.Q<Label>("titleSub");
            if (l == null) return;
            bool named = !string.IsNullOrEmpty(routeName);
            l.text = named ? Plain(routeName).ToUpperInvariant() : "N O R W A Y";
            l.EnableInClassList("titleRoute", named);
        }

        public void SetGearbox(bool automatic) { if (gearboxBtn != null) gearboxBtn.text = automatic ? "GEARBOX: AUTOMATIC" : "GEARBOX: MANUAL (Q/E)"; }
        public void SetSliding(int level, string name) { if (slideBtn != null) slideBtn.text = $"SLIDING: {level} {name.ToUpperInvariant()}"; }

        /// <summary>The TIME button's text and the date and hour in the time boxes (left alone while the player types in one).</summary>
        public void SetTime(string button, string field)
        {
            if (timeBtn != null) timeBtn.text = button;
            var focused = root?.panel?.focusController?.focusedElement;
            if (focused != null && (focused == timeField || focused == quickTimeField)) return;
            timeShown = field;
            timeField?.SetValueWithoutNotify(field);
            quickTimeField?.SetValueWithoutNotify(field);
        }

        void SubmitTime(TextField f)
        {
            if (f.value == timeShown) return;
            timeShown = f.value;
            TimeTyped?.Invoke(f.value);
        }

        VisualElement helpOverlay;

        /// <summary>WHAT'S NEW at the bottom of Help: the last Unity entries of CHANGES.md (<see cref="WhatsNew"/>); hidden when the
        /// generated Resources/WhatsNew.txt is missing or empty.</summary>
        static void FillWhatsNew(VisualElement root)
        {
            var label = root.Q<Label>("helpWhatsNew");
            if (label == null) return;
            string text = Resources.Load<TextAsset>(WhatsNew.ResourceName)?.text?.TrimEnd() ?? "";
            label.text = text;
            var show = text.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            label.style.display = show;
            var head = root.Q("helpWhatsNewHead");
            if (head != null) head.style.display = show;
        }
        bool paused;
        float timeScaleBefore = 1f;

        /// <summary>
        /// The help screen (H / F1, the ? buttons). While it is open the game is paused (time stops, sound pauses) unless
        /// a room is open (the others keep driving), so closing it hands everything back as it was.
        /// </summary>
        public bool HelpVisible
        {
            get => helpOverlay != null && helpOverlay.style.display == DisplayStyle.Flex;
            set
            {
                if (helpOverlay == null) return;
                helpOverlay.style.display = value ? DisplayStyle.Flex : DisplayStyle.None;
                if (value) Rally.Core.TouchInput.Release();
                UpdatePause();
            }
        }

        /// <summary>The help or the settings open: the game is paused (unless a room is open), closing both hands it back.</summary>
        void UpdatePause()
        {
            bool pause = (HelpVisible || SettingsVisible || WelcomeVisible || TimeVisible || TopTenVisible || TeamVisible || BirdsVisible || (FinishView != null && FinishView.Visible)) && !KeepRunningUnderHelp;
            if (pause && !paused) { timeScaleBefore = Time.timeScale; Time.timeScale = 0f; AudioListener.pause = true; paused = true; }
            else if (!pause && paused) { Time.timeScale = timeScaleBefore; AudioListener.pause = false; paused = false; }
        }

        /// <summary>The first-drive welcome card (Gameplay.WelcomeCard): over everything, pauses like the help; DRIVE, a key or a pad button closes it.</summary>
        public bool WelcomeVisible
        {
            get => welcomeOverlay != null && welcomeOverlay.style.display == DisplayStyle.Flex;
            set
            {
                if (welcomeOverlay == null) return;
                welcomeOverlay.style.display = value ? DisplayStyle.Flex : DisplayStyle.None;
                if (value) Rally.Core.TouchInput.Release();
                UpdatePause();
            }
        }

        /// <summary>Fill and open the welcome card: a title naming the input, the goal, one row per control (what, how), the closing hint.</summary>
        public void ShowWelcome(string title, string goal, System.Collections.Generic.IReadOnlyList<(string What, string How)> rows, string hint)
        {
            if (welcomeOverlay == null) return;
            if (welcomeTitle != null) welcomeTitle.text = title;
            if (welcomeGoal != null) welcomeGoal.text = goal;
            if (welcomeHint != null) welcomeHint.text = hint;
            welcomeRows?.Clear();
            foreach (var (what, how) in rows)
            {
                var row = new VisualElement(); row.AddToClassList("welcomeRow");
                var a = new Label(what); a.AddToClassList("welcomeWhat"); row.Add(a);
                var b = new Label(how); b.AddToClassList("welcomeHow"); row.Add(b);
                welcomeRows?.Add(row);
            }
            WelcomeVisible = true;
        }

        /// <summary>
        /// The round speed-limit sign (362 Fartsgrense) beside the speed: <paramref name="kmh"/> 0 hides it; <paramref name="over"/>
        /// (clearly over the limit) makes the ring pulse slowly.
        /// </summary>
        public void SetSpeedLimit(int kmh, bool over)
        {
            if (speedSign == null) return;
            if (kmh != signShown)
            {
                signShown = kmh;
                speedSign.style.display = kmh > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                if (kmh > 0) { speedSignText.text = kmh.ToString(); speedSign.EnableInClassList("three", kmh >= 100); }
            }
            speedSign.EnableInClassList("pulse", over && kmh > 0 && ((int)(Time.unscaledTime / 0.6f) & 1) == 0);
        }

        /// <summary>The VIEW button of the lookout the car stands at (its name), null: none.</summary>
        public void SetView(string name)
        {
            var b = root?.Q<Button>("viewButton");
            if (b == null) return;
            bool touch = Rally.Geo.BrowserDom.TouchUi();
            b.text = name == null ? "" : touch ? $"VIEW: {name}" : $"VIEW: {name} (I)";
            b.style.display = name == null ? DisplayStyle.None : DisplayStyle.Flex;
        }

        /// <summary>A view is shown: the driving HUD away, the place's name at the foot of the picture.</summary>
        public void SetViewing(bool on, string name)
        {
            if (hud != null) hud.style.visibility = on ? Visibility.Hidden : StyleKeyword.Null;
            if (touchControls != null) touchControls.style.visibility = on ? Visibility.Hidden : StyleKeyword.Null;
            var l = root?.Q<Label>("viewName");
            if (l != null) { l.text = name ?? ""; l.style.display = on ? DisplayStyle.Flex : DisplayStyle.None; }
            if (!on) SetViewFade(0f);
        }

        /// <summary>Black over the picture, 0 … 1 (a cut to a far lookout).</summary>
        public void SetViewFade(float v) { var f = root?.Q("viewFade"); if (f != null) f.style.opacity = v; }

        /// <summary>Stuck off the road: the TO ROAD button shows, lit amber.</summary>
        public bool ToRoadSuggested { set { roadButton?.EnableInClassList("on", value); } }

        /// <summary>The time card at the finish (GameController.FinishCard.cs); it pauses the game like the settings.</summary>
        public FinishCardView FinishView { get; private set; }
        public void RefreshPause() => UpdatePause();

        // ---- TOP 10 (Hud.uxml top10Overlay; GameController.TopTen.cs fills it; plan_20261213_route_top10) ----

        /// <summary>One row of a route's top 10 as shown: place (empty for the learner row, which shows the L plate), name, time, car, date.</summary>
        public struct TopTenRow { public string Place, Name, Time, Car, Date; public bool Learner, Mine; }
        /// <summary>A route in the TOP 10 LISTS index was clicked (its key); BACK in a route's list; a name typed in SETTINGS > NAME.</summary>
        public event System.Action<string> TopTenRouteClicked, NameTyped;
        public event System.Action TopTenBackClicked;
        VisualElement top10Overlay;
        TextField nameField;

        void WireTopTen()
        {
            top10Overlay = root.Q("top10Overlay");
            root.Q<Button>("top10Close")?.RegisterCallback<ClickEvent>(_ => TopTenVisible = false);
            root.Q<Button>("top10Back")?.RegisterCallback<ClickEvent>(_ => TopTenBackClicked?.Invoke());
            top10Overlay?.RegisterCallback<ClickEvent>(e => { if (e.target == top10Overlay) TopTenVisible = false; });
            nameField = root.Q<TextField>("nameField");
            nameField?.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) nameField.Blur();
                else if (e.keyCode == KeyCode.Escape) nameField.Blur();
            });
            nameField?.RegisterCallback<FocusOutEvent>(_ => NameTyped?.Invoke(nameField.value));
        }

        /// <summary>The top 10 panel (the finish screen, SETTINGS > TOP 10 LISTS): over everything, pauses like the settings; Esc, X or a click outside close it.</summary>
        public bool TopTenVisible
        {
            get => top10Overlay != null && top10Overlay.style.display == DisplayStyle.Flex;
            set
            {
                if (top10Overlay == null) return;
                top10Overlay.style.display = value ? DisplayStyle.Flex : DisplayStyle.None;
                if (value) Rally.Core.TouchInput.Release();
                UpdatePause();
            }
        }

        /// <summary>SETTINGS > NAME shows this (not while it is being typed in).</summary>
        public void SetName(string name)
        {
            if (nameField != null && root?.panel?.focusController?.focusedElement != nameField) nameField.SetValueWithoutNotify(name ?? "");
        }

        VisualElement TopTenFrame(string title, string summary, bool back)
        {
            if (root.Q<Label>("top10Title") is Label t) t.text = title;
            if (root.Q<Label>("top10Summary") is Label s) { s.text = summary ?? ""; s.style.display = string.IsNullOrEmpty(summary) ? DisplayStyle.None : DisplayStyle.Flex; }
            if (root.Q<Button>("top10Back") is Button b) b.style.display = back ? DisplayStyle.Flex : DisplayStyle.None;
            var list = root.Q<ScrollView>("top10Rows");
            list?.Clear();
            TopTenVisible = true;
            return list;
        }

        static Label Cell(string text, string cls) { var l = new Label(text ?? ""); l.AddToClassList("top10Cell"); l.AddToClassList(cls); return l; }

        /// <summary>A route's top 10: its name, a summary line (NEW BEST · #3 OF 10), the rows (yours highlighted, a learner run with the L plate); BACK when opened from the index.</summary>
        public void ShowTopTen(string title, string summary, System.Collections.Generic.IReadOnlyList<TopTenRow> rows, bool back)
        {
            var list = TopTenFrame(title, summary, back);
            if (list == null) return;
            if (rows.Count == 0) { list.Add(Cell("No runs on this route yet.", "top10Empty")); return; }
            foreach (var r in rows)
            {
                var row = new VisualElement();
                row.AddToClassList("top10Row");
                row.EnableInClassList("mine", r.Mine);
                if (r.Learner) { var plate = new Label("L") { tooltip = "Learner mode run (only on this device)" }; plate.AddToClassList("learnerPlate"); row.Add(plate); }
                else row.Add(Cell(r.Place, "top10Place"));
                row.Add(Cell(r.Name, "top10Name"));
                row.Add(Cell(r.Time, "top10Time"));
                row.Add(Cell(r.Car, "top10Car"));
                row.Add(Cell(r.Date, "top10Date"));
                list.Add(row);
            }
        }

        /// <summary>SETTINGS > TOP 10 LISTS: one button per route (key, text), newest driven first; a click opens that route's list.</summary>
        public void ShowTopTenIndex(System.Collections.Generic.IReadOnlyList<(string Key, string Text)> routes)
        {
            var list = TopTenFrame("TOP 10 LISTS", routes.Count == 0 ? "" : "newest driven first · a click opens the route's top 10", false);
            if (list == null) return;
            if (routes.Count == 0) { list.Add(Cell("No top 10 lists yet: finish a route stage (START and FINISH, MY ROUTES or a National Tourist Route) to start one.", "top10Empty")); return; }
            foreach (var (key, text) in routes)
            {
                var b = new Button(() => TopTenRouteClicked?.Invoke(key)) { text = text };
                b.AddToClassList("toggleButton"); b.AddToClassList("top10RouteButton");
                list.Add(b);
            }
        }

        // ---- MY BIRDS (Hud.uxml birdOverlay; UI/BirdListView; GameController.BirdBook.cs fills it; owner 2026-12-25) ----

        /// <summary>The checklist and the sightings in the popup.</summary>
        public BirdListView Birds { get; private set; }
        /// <summary>A clicked bird's name label was itself clicked or tapped.</summary>
        public event System.Action BirdNameClicked;
        /// <summary>The red cross beside a train's name.</summary>
        public event System.Action NameClosed;
        Button tagCross;
        VisualElement birdOverlay;

        void WireBirds()
        {
            birdOverlay = root.Q("birdOverlay");
            if (birdOverlay == null) return;
            Birds = new BirdListView(birdOverlay);
            root.Q<Button>("birdClose")?.RegisterCallback<ClickEvent>(_ => BirdsVisible = false);
            birdOverlay.RegisterCallback<ClickEvent>(e => { if (e.target == birdOverlay) BirdsVisible = false; });
        }

        /// <summary>MY BIRDS (SETTINGS > MY BIRDS, a bird's name label): over everything, pauses like the settings; Esc, X or a click outside close it.</summary>
        public bool BirdsVisible
        {
            get => birdOverlay != null && birdOverlay.style.display == DisplayStyle.Flex;
            set
            {
                if (birdOverlay == null) return;
                if (!value && IsTyping) ((TextField)root.panel.focusController.focusedElement).Blur();   // what was typed counts
                Shown(birdOverlay, value);
                if (value) Rally.Core.TouchInput.Release();
                UpdatePause();
            }
        }

        // ---- TEAM (Hud.uxml teamOverlay, teamMini, teamButton; GameController.Team.cs fills them; owner 2026-12-17) ----

        /// <summary>One player as the TEAM popup and overlay show them (texts made by Rally.Net.TeamStatus).</summary>
        public struct TeamLine
        {
            public string Name, Car, Connection, Place, Gap, Finish;
            /// <summary>Health %, −1 unknown (no bar).</summary>
            public int Health;
            public Color Paint;
            public bool Me, Host, Learner;
            /// <summary>The player's key when the host may REMOVE them, else null.</summary>
            public string Removable;
        }
        /// <summary>
        /// What the TEAM popup shows (Rally.Net.TeamStatus.Sections and Heading): the host / join row, the join card (QR, code, link),
        /// the player rows, LEAVE ROOM and the status line; <see cref="Link"/> is the join link the QR code encodes.
        /// </summary>
        public struct TeamView
        {
            public string Code, Heading, Link;
            public bool HostJoin, JoinCard, Players, Leave, Status;
            /// <summary>The host's tools, and how they stand.</summary>
            public bool Tools, Locked, HostStage;
            /// <summary>The invite link can be renewed (a room on the room server).</summary>
            public bool NewLink;
            /// <summary>The link goes to the phone's share sheet (else COPY LINK).</summary>
            public bool Share;
            /// <summary>Who waits for the host's yes: id and text.</summary>
            public System.Collections.Generic.IReadOnlyList<(string id, string text)> Knocks;
        }
        /// <summary>The host's LET IN (true) or NO to a knock's id; REMOVE a player's key (pressed twice).</summary>
        public event System.Action<string, bool> TeamAnswered;
        public event System.Action<string> TeamRemoveClicked;
        public event System.Action TeamLockClicked, TeamHostStageClicked, TeamNewLinkClicked, KnockLaterClicked;
        VisualElement teamKnocks, teamTools, knockCard, askOverlay;
        System.Action<bool> asked;
        Label knockWho;
        Button teamLock, teamHostStage, teamCopyLink;
        string knocksShown = "", knockId, removeKey;
        float removeUntil;
        /// <summary>A press on a row: its REMOVE button must live until the click, so the rows are not built again meanwhile (the release is not heard here: the button has captured the pointer).</summary>
        float rowsHeldUntil;
        /// <summary>COPY CODE, COPY LINK (the join link) and LEAVE ROOM in the TEAM popup; the TEAM chip while driving.</summary>
        public event System.Action TeamCopyCodeClicked, TeamCopyLinkClicked, TeamLeaveClicked, TeamChipClicked;
        VisualElement teamOverlay, teamMini, teamOut, teamCard, teamQr, teamRows, teamMiniRows;
        Label teamCode, teamLink, teamRole;
        Button teamBtn, teamChip, teamLeave;
        bool inRoom, teamMiniOn;
        /// <summary>The join card's QR code: one small texture, made when the popup shows a room, freed when it closes.</summary>
        Texture2D teamQrTex;
        string teamQrLink;

        void WireTeam()
        {
            teamOverlay = root.Q("teamOverlay"); teamMini = root.Q("teamMini");
            teamOut = root.Q("teamOut"); teamCard = root.Q("teamCard"); teamQr = root.Q("teamQr");
            teamRows = root.Q("teamRows"); teamMiniRows = root.Q("teamMiniRows");
            teamCode = root.Q<Label>("teamCode"); teamLink = root.Q<Label>("teamLink"); teamRole = root.Q<Label>("teamRole");
            teamBtn = root.Q<Button>("teamBtn"); teamChip = root.Q<Button>("teamButton"); teamLeave = root.Q<Button>("teamLeave");
            if (roomCode != null) roomCode.textEdition.placeholder = "CODE";
            teamBtn?.RegisterCallback<ClickEvent>(_ => TeamVisible = true);
            teamChip?.RegisterCallback<ClickEvent>(_ => TeamChipClicked?.Invoke());
            root.Q<Button>("teamClose")?.RegisterCallback<ClickEvent>(_ => TeamVisible = false);
            // A click on the dimmed backdrop outside the panel closes it, as SETTINGS.
            teamOverlay?.RegisterCallback<ClickEvent>(e => { if (e.target == teamOverlay) TeamVisible = false; });
            root.Q<Button>("teamCopyCode")?.RegisterCallback<ClickEvent>(_ => TeamCopyCodeClicked?.Invoke());
            teamKnocks = root.Q("teamKnocks"); teamTools = root.Q("teamTools"); teamLock = root.Q<Button>("teamLock"); teamHostStage = root.Q<Button>("teamHostStage");
            root.Q<Button>("teamNewLink")?.RegisterCallback<ClickEvent>(_ => TeamNewLinkClicked?.Invoke());
            askOverlay = root.Q("askOverlay");
            root.Q<Button>("askYes")?.RegisterCallback<ClickEvent>(_ => AnswerAsk(true));
            root.Q<Button>("askNo")?.RegisterCallback<ClickEvent>(_ => AnswerAsk(false));
            root.Q<Button>("askClose")?.RegisterCallback<ClickEvent>(_ => AnswerAsk(false));
            teamLock?.RegisterCallback<ClickEvent>(_ => TeamLockClicked?.Invoke());
            teamHostStage?.RegisterCallback<ClickEvent>(_ => TeamHostStageClicked?.Invoke());
            knockCard = root.Q("knockCard"); knockWho = root.Q<Label>("knockWho");
            root.Q<Button>("knockYes")?.RegisterCallback<ClickEvent>(_ => { if (knockId != null) TeamAnswered?.Invoke(knockId, true); });
            root.Q<Button>("knockNo")?.RegisterCallback<ClickEvent>(_ => { if (knockId != null) TeamAnswered?.Invoke(knockId, false); });
            root.Q<Button>("knockClose")?.RegisterCallback<ClickEvent>(_ => KnockLaterClicked?.Invoke());
            teamRows?.RegisterCallback<PointerDownEvent>(_ => rowsHeldUntil = Time.unscaledTime + 1.5f, TrickleDown.TrickleDown);
            teamCopyLink = root.Q<Button>("teamCopyLink");
            teamCopyLink?.RegisterCallback<ClickEvent>(_ => TeamCopyLinkClicked?.Invoke());
            teamLeave?.RegisterCallback<ClickEvent>(_ => TeamLeaveClicked?.Invoke());
            ShowTeamChrome();
        }

        /// <summary>
        /// TIME or WEATHER clicked: the button changes colour in this frame, its bar opens or closes in the next one (owner 2026-12-31: on a
        /// phone the bar's first layout takes a moment, and the button looked dead).
        /// </summary>
        void QuickButton(string which, System.Action clicked)
        {
            bool open = QuickOpen != which;
            LightQuickButtons(open && which == "TIME", open && which == "WEATHER");
            if (isActiveAndEnabled) StartCoroutine(NextFrame(clicked)); else clicked?.Invoke();
        }

        static System.Collections.IEnumerator NextFrame(System.Action then) { yield return null; then?.Invoke(); }

        /// <summary>The quick bar's words on a phone in portrait, where a row of chips has some 360 px.</summary>
        public static string QuickShort(string name) => name switch { "FEW CLOUDS" => "FEW", "PARTLY CLOUDY" => "PARTLY", "NORTHERN LIGHTS" => "AURORA", _ => name };
        string QuickText(string name) => hud != null && hud.ClassListContains("narrow") ? QuickShort(name) : name;

        /// <summary>Which quick bar is open ("TIME", "WEATHER"), or null.</summary>
        public string QuickOpen { get; private set; }

        /// <summary>
        /// Opens the quick bar under the driving HUD's buttons: <paramref name="title"/>, one chip per name (the
        /// <paramref name="current"/> one lit); a chip calls <paramref name="chosen"/> with its index and stays open. The game keeps running.
        /// <paramref name="seasons"/>: builds a second row (TIME's season band, WEATHER's WIND) into the bar; null hides it.
        /// </summary>
        public void OpenQuick(string title, string[] names, int current, System.Action<int> chosen, System.Action<VisualElement> seasons = null)
        {
            if (quickBar == null) return;
            QuickOpen = title; quickChosen = chosen;
            if (quickSeasons != null)
            {
                quickSeasons.Clear();
                seasons?.Invoke(quickSeasons);
                quickSeasons.EnableInClassList("open", seasons != null);
            }
            if (quickTitle != null) quickTitle.text = title;
            quickChips.Clear();
            for (int i = 0; i < names.Length; i++)
            {
                int k = i;
                var b = new Button(() => quickChosen?.Invoke(k)) { text = QuickText(names[i]) };
                b.AddToClassList("logButton");
                quickChips.Add(b);
            }
            MarkQuick(current);
            quickBar.AddToClassList("open");
            quickBar.EnableInClassList("time", title == "TIME"); quickBar.EnableInClassList("weather", title == "WEATHER");
            LightQuickButtons("TIME" == title, "WEATHER" == title);
        }

        /// <summary>A labelled row of chips in the quick bar's second row (WEATHER's WIND); a chip calls <paramref name="chosen"/>, which returns the one to light.</summary>
        public void QuickChoice(VisualElement row, string label, string[] names, int current, System.Func<int, int> chosen)
        {
            var group = new VisualElement(); group.AddToClassList("quickGroup"); group.EnableInClassList("quickFirst", row.childCount == 0); row.Add(group);
            var title = new Label(QuickText(label));
            title.AddToClassList("quickTitle"); title.AddToClassList("quickRowTitle");
            group.Add(title);
            var chips = new Button[names.Length];
            void Light(int on) { for (int i = 0; i < chips.Length; i++) chips[i].EnableInClassList("on", i == on); }
            for (int i = 0; i < names.Length; i++)
            {
                int k = i;
                chips[i] = new Button(() => Light(chosen(k))) { text = QuickText(names[i]) };
                chips[i].AddToClassList("logButton");
                group.Add(chips[i]);
            }
            Light(current);
        }

        /// <summary>Lights the chip at <paramref name="current"/> (-1: none).</summary>
        public void MarkQuick(int current)
        {
            if (quickChips == null) return;
            for (int i = 0; i < quickChips.childCount; i++) quickChips[i].EnableInClassList("on", i == current);
        }

        public void CloseQuick()
        {
            QuickOpen = null; quickChosen = null;
            quickBar?.RemoveFromClassList("open");
            LightQuickButtons(false, false);
        }

        void LightQuickButtons(bool time, bool weather)
        {
            root.Q<Button>("timeButton")?.EnableInClassList("on", time);
            root.Q<Button>("weatherButton")?.EnableInClassList("on", weather);
        }

        /// <summary>The TEAM popup (start screen TEAM, Y there): over everything, pauses like SETTINGS unless a room is open; Esc, Y, X or a click outside close it.</summary>
        public bool TeamVisible
        {
            get => teamOverlay != null && teamOverlay.style.display == DisplayStyle.Flex;
            set
            {
                if (teamOverlay == null) return;
                teamOverlay.style.display = value ? DisplayStyle.Flex : DisplayStyle.None;
                if (value) Rally.Core.TouchInput.Release();
                else
                {
                    if (root.panel?.focusController?.focusedElement is TextField tf) tf.Blur();
                    ShowTeamQr(null);   // the QR texture lives only while the popup is open
                }
                UpdatePause();
            }
        }

        /// <summary>The compact TEAM list while driving (hidden on the start screen whatever this says).</summary>
        public bool TeamMiniVisible { get => teamMiniOn; set { teamMiniOn = value; ShowTeamChrome(); } }

        /// <summary>The start screen's TEAM button ("TEAM", "TEAM 3") and whether a room is open (the TEAM chip shows then, while driving).</summary>
        public void SetTeamButton(string text, bool room)
        {
            if (teamBtn != null && teamBtn.text != text) teamBtn.text = text;
            if (teamChip != null && teamChip.text != text) teamChip.text = text;
            if (room == inRoom) return;
            inRoom = room;
            ShowTeamChrome();
        }

        void ShowTeamChrome()
        {
            if (teamChip != null) teamChip.style.display = inRoom && !menu ? DisplayStyle.Flex : DisplayStyle.None;
            if (teamMini != null) teamMini.style.display = teamMiniOn && !menu ? DisplayStyle.Flex : DisplayStyle.None;
            teamBtn?.EnableInClassList("on", inRoom);
        }

        static void Shown(VisualElement e, bool on) { if (e != null) e.style.display = on ? DisplayStyle.Flex : DisplayStyle.None; }

        /// <summary>
        /// Fill the TEAM popup and overlay: the sections <paramref name="v"/> asks for, the code, the join link and its QR code (while the
        /// popup is open), the heading over the rows and one row per player (paint, name with HOST / YOU and the L plate, car and
        /// connection, place and gap, health bar and %, finish time).
        /// </summary>
        public void ShowTeam(in TeamView v, System.Collections.Generic.IReadOnlyList<TeamLine> lines)
        {
            if (teamOverlay == null) return;
            Shown(teamOut, v.HostJoin); Shown(teamCard, v.JoinCard); Shown(teamRows, v.Players); Shown(teamLeave, v.Leave);
            Shown(teamRole, !string.IsNullOrEmpty(v.Heading));
            Shown(roomStatus, v.Status && !string.IsNullOrEmpty(roomStatus?.text));
            if (teamCode != null) teamCode.text = v.Code ?? "";
            if (teamLink != null) teamLink.text = v.Link ?? "";
            if (teamRole != null) teamRole.text = v.Heading ?? "";
            Shown(teamTools, v.Tools); Shown(root.Q("teamNewLink"), v.NewLink);
            if (teamLock != null) { teamLock.text = v.Locked ? "ROOM LOCKED · UNLOCK" : "LOCK ROOM"; teamLock.EnableInClassList("on", v.Locked); }
            if (teamHostStage != null) { teamHostStage.text = v.HostStage ? "ONLY I CHOOSE THE STAGE" : "ANYONE CHOOSES THE STAGE"; teamHostStage.EnableInClassList("on", v.HostStage); }
            if (teamCopyLink != null) teamCopyLink.text = v.Share ? "SEND INVITE" : "COPY LINK";
            ShowKnocks(v.Knocks);
            ShowTeamQr(TeamVisible && v.JoinCard ? v.Link : null);
            if (TeamVisible && teamRows != null && Time.unscaledTime >= rowsHeldUntil)
            {
                teamRows.Clear();
                foreach (var l in lines) teamRows.Add(TeamRowElement(l));
            }
            if (teamMiniOn && teamMiniRows != null)
            {
                teamMiniRows.Clear();
                if (!v.Players) teamMiniRows.Add(MiniText(v.HostJoin ? "Not in a room: TEAM on the start screen (Esc) hosts or joins one." : v.Heading));
                foreach (var l in lines) teamMiniRows.Add(TeamMiniElement(l));
            }
        }

        void ShowKnocks(System.Collections.Generic.IReadOnlyList<(string id, string text)> knocks)
        {
            if (teamKnocks == null) return;
            string ids = "";
            if (knocks != null) foreach (var k in knocks) ids += k.id + " ";
            Shown(teamKnocks, ids.Length > 0);
            if (ids == knocksShown) return;   // the buttons must live through a press
            knocksShown = ids;
            teamKnocks.Clear();
            if (knocks == null) return;
            foreach (var k in knocks)
            {
                var row = new VisualElement(); row.AddToClassList("teamKnock");
                row.Add(TeamText(k.text, "teamName"));
                string id = k.id;
                foreach (bool yes in new[] { true, false })
                {
                    var b = new Button { text = yes ? "LET IN" : "NO" };
                    b.AddToClassList("teamAction"); b.EnableInClassList("primary", yes);
                    b.RegisterCallback<ClickEvent>(_ => TeamAnswered?.Invoke(id, yes));
                    row.Add(b);
                }
                teamKnocks.Add(row);
            }
        }

        public bool AskVisible => askOverlay != null && askOverlay.style.display == DisplayStyle.Flex;

        /// <summary>One question over everything; X, Esc and <paramref name="no"/> answer false. A second one answers the first with false.</summary>
        public void Ask(string title, string text, string yes, string no, System.Action<bool> answer)
        {
            if (AskVisible) AnswerAsk(false);
            if (askOverlay == null) { answer(false); return; }
            asked = answer;
            root.Q<Label>("askTitle").text = title; root.Q<Label>("askText").text = text;
            root.Q<Button>("askYes").text = yes; root.Q<Button>("askNo").text = no;
            Shown(askOverlay, true);
            Rally.Core.TouchInput.Release();
        }

        public void AnswerAsk(bool yes)
        {
            if (!AskVisible) return;
            Shown(askOverlay, false);
            var a = asked; asked = null;
            a?.Invoke(yes);
        }

        /// <summary>The small card for a knock, on the start screen and while driving; null takes it away.</summary>
        public void ShowKnock(string id, string text)
        {
            knockId = id;
            if (knockWho != null) knockWho.text = text ?? "";
            Shown(knockCard, id != null);
        }

        /// <summary>REMOVE takes two presses within 4 s: the first turns it into SURE?.</summary>
        void PressRemove(string key)
        {
            rowsHeldUntil = 0f;
            if (removeKey == key && Time.unscaledTime < removeUntil) { removeKey = null; TeamRemoveClicked?.Invoke(key); return; }
            removeKey = key; removeUntil = Time.unscaledTime + 4f;
        }

        /// <summary>The join card's QR code for <paramref name="link"/> (null frees it); made again only when the link changes.</summary>
        void ShowTeamQr(string link)
        {
            if (link == teamQrLink) return;
            if (teamQrTex != null) { Destroy(teamQrTex); teamQrTex = null; }
            if (teamQr != null) teamQr.style.backgroundImage = StyleKeyword.None;
            teamQrLink = link;
            if (string.IsNullOrEmpty(link) || teamQr == null) return;
            try { teamQrTex = QrTexture(Rally.Core.QrCode.EncodeText(link, Rally.Core.QrCode.Ecc.M)); }
            catch (System.ArgumentException e) { Debug.LogWarning("TEAM: no QR code for the join link: " + e.Message); return; }   // a page address over ~210 bytes
            teamQr.style.backgroundImage = new StyleBackground(teamQrTex);
        }

        /// <summary>
        /// A QR code as a texture: one texel per module plus a light quiet zone of <paramref name="quiet"/> modules (4, the standard),
        /// black on white, point filtered so it scales up sharp, no mipmaps and no CPU copy kept (41×41 RGBA, 6.7 KB, for a version 4 code).
        /// </summary>
        public static Texture2D QrTexture(Rally.Core.QrCode q, int quiet = 4)
        {
            var px = QrPixels(q, quiet, out int n);
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "TeamQr", hideFlags = HideFlags.DontSave };
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }

        /// <summary><see cref="QrTexture"/>'s texels, rows bottom up as a texture holds them; <paramref name="n"/> the side.</summary>
        public static Color32[] QrPixels(Rally.Core.QrCode q, int quiet, out int n)
        {
            n = q.Size + 2 * quiet;
            var px = new Color32[n * n];
            var dark = new Color32(0, 0, 0, 255); var light = new Color32(255, 255, 255, 255);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++) px[(n - 1 - y) * n + x] = q[x - quiet, y - quiet] ? dark : light;
            return px;
        }

        static Label TeamText(string text, string cls) { var l = new Label(text ?? "") { pickingMode = PickingMode.Ignore }; l.AddToClassList(cls); return l; }

        static Label MiniText(string text) { var l = TeamText(text, "teamSub"); l.style.whiteSpace = WhiteSpace.Normal; return l; }

        static VisualElement Bar(int health, string track, string bar)
        {
            var t = new VisualElement { pickingMode = PickingMode.Ignore }; t.AddToClassList(track);
            var b = new VisualElement { pickingMode = PickingMode.Ignore }; b.AddToClassList(bar);
            float h = Mathf.Clamp01(health / 100f);
            b.style.width = Length.Percent(h * 100f);
            b.EnableInClassList("worn", h < 0.7f && h >= 0.4f);   // green, amber under 70 %, red under 40 %, as the car's own bar
            b.EnableInClassList("bad", h < 0.4f);
            t.Add(b);
            if (health < 0) t.style.visibility = Visibility.Hidden;
            return t;
        }

        VisualElement TeamRowElement(in TeamLine l)
        {
            var row = new VisualElement(); row.AddToClassList("teamRow"); row.EnableInClassList("mine", l.Me);
            var paint = new VisualElement(); paint.AddToClassList("teamPaint"); paint.style.backgroundColor = l.Paint; row.Add(paint);
            var who = new VisualElement(); who.AddToClassList("teamWho");
            var nameRow = new VisualElement(); nameRow.AddToClassList("teamNameRow");
            nameRow.Add(TeamText(l.Name + (l.Host ? " · HOST" : "") + (l.Me ? " · YOU" : ""), "teamName"));
            if (l.Learner) { var plate = new Label("L") { tooltip = "Learner mode" }; plate.AddToClassList("learnerPlate"); nameRow.Add(plate); }
            who.Add(nameRow);
            who.Add(TeamText(string.IsNullOrEmpty(l.Connection) ? l.Car : l.Car + " · " + l.Connection, "teamSub"));
            row.Add(who);
            var health = new VisualElement(); health.AddToClassList("teamHealth");
            health.Add(TeamText(l.Health >= 0 ? $"HEALTH {l.Health}%" : "HEALTH ?", "teamHealthText"));
            health.Add(Bar(l.Health, "teamTrack", "teamBar"));
            row.Add(health);
            var where = new VisualElement(); where.AddToClassList("teamWhere");
            if (!string.IsNullOrEmpty(l.Finish)) where.Add(TeamText(l.Finish, "teamFinish"));
            if (!string.IsNullOrEmpty(l.Place)) where.Add(TeamText(l.Place, "teamWhereText"));
            if (!string.IsNullOrEmpty(l.Gap)) where.Add(TeamText(l.Gap, "teamWhereText"));
            if (l.Removable is string key)
            {
                bool sure = removeKey == key && Time.unscaledTime < removeUntil;
                var b = new Button { text = sure ? "SURE?" : "REMOVE", tooltip = "Out of the room, and not back into it" };
                b.AddToClassList("teamAction"); b.AddToClassList("teamRemove"); b.EnableInClassList("on", sure);
                b.RegisterCallback<ClickEvent>(_ => PressRemove(key));
                where.Add(b);
            }
            row.Add(where);
            return row;
        }

        static VisualElement TeamMiniElement(in TeamLine l)
        {
            var row = new VisualElement { pickingMode = PickingMode.Ignore }; row.AddToClassList("teamMiniRow"); row.EnableInClassList("mine", l.Me);
            var paint = new VisualElement { pickingMode = PickingMode.Ignore }; paint.AddToClassList("teamMiniPaint"); paint.style.backgroundColor = l.Paint; row.Add(paint);
            row.Add(TeamText(l.Name + (l.Learner ? " (L)" : ""), "teamMiniName"));
            row.Add(Bar(l.Health, "teamMiniTrack", "teamBar"));
            row.Add(TeamText(!string.IsNullOrEmpty(l.Finish) ? l.Finish : l.Me ? (l.Health >= 0 ? $"{l.Health}%" : "") : l.Gap, "teamMiniGap"));
            return row;
        }

        // ---- SETTINGS (Hud.uxml settingsOverlay; GameController.Settings.cs fills the rows) ----

        /// <summary>A settings row stepped: its button's name and the direction (+1 a click, Enter, RIGHT, gamepad A; −1 LEFT).</summary>
        public event System.Action<string, int> SettingStep;
        /// <summary>The settings menu was opened: the game fills its rows.</summary>
        public event System.Action SettingsOpened;
        VisualElement settingsOverlay, tyrePrompt;
        readonly System.Collections.Generic.List<VisualElement> settingRows = new System.Collections.Generic.List<VisualElement>();
        int settingIndex;

        void WireSettings()
        {
            settingsOverlay = root.Q("settingsOverlay"); tyrePrompt = root.Q("tyrePrompt");
            root.Q<Button>("settingsBtn")?.RegisterCallback<ClickEvent>(_ => SettingsVisible = true);
            root.Query<Button>(className: "raceStep").ForEach(b => b.RegisterCallback<ClickEvent>(_ => SettingStep?.Invoke(b.name, 1)));   // MODE / OPPONENTS / SKILL
            root.Q<Button>("helpSettings")?.RegisterCallback<ClickEvent>(_ => { HelpVisible = false; SettingsVisible = true; });
            root.Q<Button>("settingsClose")?.RegisterCallback<ClickEvent>(_ => SettingsVisible = false);
            // A click on the dimmed backdrop outside the panel closes it too (owner 2026-12-13).
            settingsOverlay?.RegisterCallback<ClickEvent>(e => { if (e.target == settingsOverlay) SettingsVisible = false; });
            root.Q("carShown")?.RegisterCallback<ClickEvent>(_ => OpenSettingsAt("carBtn"));
            tyrePrompt?.RegisterCallback<ClickEvent>(_ => OpenSettingsAt("tyresBtn"));
            settingRows.Clear();
            settingsOverlay?.Query(className: "settingValue").ForEach(e =>
            {
                settingRows.Add(e);
                if (e is Button b) b.RegisterCallback<ClickEvent>(_ => { settingIndex = settingRows.IndexOf(b); MarkSetting(); SettingStep?.Invoke(b.name, 1); });
            });
        }

        /// <summary>The TIME picker is open (it pauses like the settings).</summary>
        public bool TimeVisible => timeView != null && timeView.Visible;

        /// <summary>Open the TIME picker (the TIME row in SETTINGS); opened from SETTINGS it hides them and they come back on close.</summary>
        public void ShowTimePicker()
        {
            if (timeView == null) return;
            bool fromSettings = SettingsVisible;
            Rally.Core.TouchInput.Release();
            timeView.Open(fromSettings);
            if (fromSettings) SettingsVisible = false;
            UpdatePause();
        }

        /// <summary>The settings menu (start screen SETTINGS or its car panel, the help's SETTINGS, O, gamepad Start): over everything, pauses like the help.</summary>
        public bool SettingsVisible
        {
            get => settingsOverlay != null && settingsOverlay.style.display == DisplayStyle.Flex;
            set
            {
                if (settingsOverlay == null) return;
                bool was = SettingsVisible;
                settingsOverlay.style.display = value ? DisplayStyle.Flex : DisplayStyle.None;
                if (value) { Rally.Core.TouchInput.Release(); MarkSetting(); if (!was) SettingsOpened?.Invoke(); }
                else if (root.panel?.focusController?.focusedElement is TextField tf) tf.Blur();
                UpdatePause();
            }
        }

        /// <summary>Open SETTINGS with row <paramref name="row"/> (a settingValue button's name) picked: the start screen's car panel
        /// opens it on CAR, the winter tyre notice on TYRES.</summary>
        public void OpenSettingsAt(string row)
        {
            int i = settingRows.FindIndex(e => e.name == row);
            if (i >= 0) settingIndex = i;
            SettingsVisible = true;
            MarkSetting();
        }

        void MarkSetting()
        {
            for (int i = 0; i < settingRows.Count; i++) settingRows[i].EnableInClassList("selected", i == settingIndex);
            if (settingIndex < settingRows.Count) root.Q<ScrollView>("settingsScroll")?.ScrollTo(settingRows[settingIndex]);
        }

        /// <summary>Keyboard and gamepad in the settings: UP / DOWN (W / S, d-pad) pick a row, LEFT / RIGHT (A / D, d-pad), Enter, Space or
        /// gamepad A change it (on the date field Enter starts typing), gamepad B closes; Esc and O close in GameController.HandleKeys.</summary>
        void NavigateSettings()
        {
            if (!SettingsVisible || settingRows.Count == 0 || IsTyping) return;
            var kb = UnityEngine.InputSystem.Keyboard.current;
            var gp = UnityEngine.InputSystem.Gamepad.current;
            int move = 0, step = 0;
            if (kb != null)
            {
                if (kb.upArrowKey.wasPressedThisFrame || kb.wKey.wasPressedThisFrame) move = -1;
                if (kb.downArrowKey.wasPressedThisFrame || kb.sKey.wasPressedThisFrame) move = 1;
                if (kb.leftArrowKey.wasPressedThisFrame || kb.aKey.wasPressedThisFrame) step = -1;
                if (kb.rightArrowKey.wasPressedThisFrame || kb.dKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame
                    || kb.numpadEnterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame) step = 1;
            }
            if (gp != null)
            {
                if (gp.buttonEast.wasPressedThisFrame) { SettingsVisible = false; return; }
                if (gp.dpad.up.wasPressedThisFrame) move = -1;
                if (gp.dpad.down.wasPressedThisFrame) move = 1;
                if (gp.dpad.left.wasPressedThisFrame) step = -1;
                if (gp.dpad.right.wasPressedThisFrame || gp.buttonSouth.wasPressedThisFrame) step = 1;
            }
            int n = settingRows.Count;
            if (move != 0)
            {
                for (int k = 0; k < n; k++)   // past rows hidden by SetSettingShown
                {
                    settingIndex = (settingIndex + move + n) % n;
                    if (settingRows[settingIndex].parent.style.display != DisplayStyle.None) break;
                }
                MarkSetting();
            }
            if (step == 0) return;
            var row = settingRows[settingIndex];
            if (row is TextField tf) tf.schedule.Execute(() => tf.Focus()).ExecuteLater(50);   // after this Enter has been handled
            else SettingStep?.Invoke(row.name, step);
        }

        /// <summary>Show or hide a settings row (its button's name), e.g. STEERING only on a touch screen with a motion sensor.</summary>
        public void SetSettingShown(string name, bool shown)
        {
            if (root?.Q<Button>(name)?.parent is VisualElement row) row.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
        }

        /// <summary>The start screen's race buttons: MODE always; OPPONENTS and SKILL only for RACE (null hides them).</summary>
        public void SetRaceChoice(string mode, string opponents, string skill)
        {
            if (root == null) return;
            if (root.Q<Button>("raceModeBtn") is Button m) m.text = mode;
            foreach (var (name, text) in new[] { ("raceOppBtn", opponents), ("raceSkillBtn", skill) })
                if (root.Q<Button>(name) is Button b) { b.style.display = text != null ? DisplayStyle.Flex : DisplayStyle.None; if (text != null) b.text = text; }
        }

        /// <summary>A settings row's value (its button's text, null keeps it) and the note beside it (label <c>name + "Note"</c>, null keeps it).</summary>
        public void SetSetting(string name, string value, string note = null)
        {
            if (root == null) return;
            if (value != null && root.Q<Button>(name) is Button b) b.text = value;
            if (note != null && root.Q<Label>(name + "Note") is Label l) l.text = note;
        }

        /// <summary>A named row of the settings shown or not.</summary>
        public void ShowSettingRow(string name, bool on) { if (root?.Q(name) is VisualElement row) row.style.display = on ? DisplayStyle.Flex : DisplayStyle.None; }

        /// <summary>Start screen: the winter tyre notice (null hides it; a click opens SETTINGS on TYRES), amber while the tyres are summer tyres.</summary>
        public void SetTyrePrompt(string text, bool warn)
        {
            if (tyrePrompt == null) return;
            tyrePrompt.style.display = text == null ? DisplayStyle.None : DisplayStyle.Flex;
            if (text == null) return;
            if (tyrePrompt is Label l) l.text = text;
            tyrePrompt.EnableInClassList("warn", warn);
        }

        /// <summary>Start screen: the one-line summary of the settings under the SETTINGS button.</summary>
        bool backdropOn;

        /// <summary>
        /// The generated picture behind the start screen while no world is loaded (World/StartBackdrop, owner 2026-12-19), null to drop it;
        /// the start screen's veil is lighter over it.
        /// </summary>
        public void SetBackdrop(Texture2D picture)
        {
            if (root?.Q("startBackdrop") is not VisualElement b) return;
            backdropOn = picture != null;
            b.style.backgroundImage = picture != null ? new StyleBackground(picture) : new StyleBackground(StyleKeyword.None);
            b.style.display = backdropOn && menu ? DisplayStyle.Flex : DisplayStyle.None;
            startScreen?.EnableInClassList("overBackdrop", backdropOn);
        }

        /// <summary>The start screen's info line while no world exists (the HUD frame sets it once one does).</summary>
        public void SetStartInfo(string text) { if (startInfo != null) startInfo.text = text ?? ""; }

        /// <summary>The build stamp, small under the credits ("build 008444c 2026-12-19 05:32:10 UTC").</summary>
        public void SetBuildStamp(string text) { if (root?.Q<Label>("buildStamp") is Label l) l.text = text; }

        public void SetSettingsSummary(string text) { var l = root?.Q<Label>("settingsSummary"); if (l != null) l.text = text; }

        /// <summary>Set by the game while a multiplayer room is open: the help screen then overlays without pausing.</summary>
        public bool KeepRunningUnderHelp;

        void OnDisable() { if (paused) { Time.timeScale = timeScaleBefore; AudioListener.pause = false; paused = false; } ShowTeamQr(null); }

        /// <summary>RETRY / CLOSE on the load check.</summary>
        public event System.Action LoadCheckRetry, LoadCheckClosed, LoadCheckOpened;
        VisualElement loadCheck;

        public bool LoadCheckVisible => loadCheck != null && loadCheck.style.display == DisplayStyle.Flex;

        /// <summary>
        /// The load check panel: one line per row, <c>state</c> 0 complete (OK), 1 complete with a warning (CHECK), 2 missing (MISSING), 3 still on its way (IN PROGRESS); RETRY
        /// shown while <paramref name="canRetry"/>. <paramref name="small"/>: one line with the first thing missing; a click on it opens the list.
        /// </summary>
        public void ShowLoadCheck(string title, System.Collections.Generic.IReadOnlyList<(string text, int state)> rows, bool canRetry, bool small)
        {
            if (loadCheck == null)
            {
                loadCheck = root.Q("loadCheck");
                if (loadCheck == null) return;
                root.Q<Button>("loadCheckRetry")?.RegisterCallback<ClickEvent>(_ => LoadCheckRetry?.Invoke());
                root.Q<Button>("loadCheckClose")?.RegisterCallback<ClickEvent>(_ => { HideLoadCheck(); LoadCheckClosed?.Invoke(); });
                root.Q<Label>("loadCheckTitle")?.RegisterCallback<ClickEvent>(_ => { if (loadCheck.ClassListContains("small")) LoadCheckOpened?.Invoke(); });
            }
            loadCheck.style.display = DisplayStyle.Flex;
            loadCheck.EnableInClassList("small", small);
            if (small)
            {
                int most = -1;
                for (int i = 0; i < rows.Count; i++) if (rows[i].state >= 2 && (most < 0 || rows[i].state < rows[most].state)) most = i;   // missing before in progress
                if (most >= 0) title = (rows[most].state == 2 ? "MISSING  " : "LOADING  ") + rows[most].text;
            }
            var t = root.Q<Label>("loadCheckTitle"); if (t != null) { t.text = title; t.tooltip = small ? "Click: everything that has loaded or not (L)" : ""; }
            var list = root.Q("loadCheckRows");
            list.Clear();
            foreach (var (text, state) in rows)
            {
                var l = new Label((state == 2 ? "MISSING  " : state == 3 ? "IN PROGRESS  " : state == 1 ? "CHECK  " : "OK  ") + text);   // words, not ✓ / ✗: the HUD font may lack them
                l.AddToClassList("loadCheckRow");
                if (state == 2) l.AddToClassList("missing"); else if (state == 1 || state == 3) l.AddToClassList("warn");
                list.Add(l);
            }
            var retry = root.Q<Button>("loadCheckRetry");
            if (retry != null) retry.style.display = canRetry ? DisplayStyle.Flex : DisplayStyle.None;
        }

        public void HideLoadCheck() { if (loadCheck != null) loadCheck.style.display = DisplayStyle.None; }

        /// <summary>The debug window (F10 / F3): shown or hidden; the text is refreshed by the game a few times a second.</summary>
        public bool DebugVisible
        {
            get => debugPanel != null && debugPanel.style.display == DisplayStyle.Flex;
            set { if (debugPanel != null) debugPanel.style.display = value ? DisplayStyle.Flex : DisplayStyle.None; }
        }
        /// <summary>The debug text; kept as it is while the player has part of it selected (a new text would drop the selection).</summary>
        public void SetDebug(string text) { if (debugText != null && !debugText.selection.HasSelection()) debugText.text = text; }

        /// <summary>The HUD's size in its own pixels (the panel settings scale the 1280 × 720 reference), zero before the first layout.</summary>
        public Vector2 HudSize => root != null && !float.IsNaN(root.layout.width) ? root.layout.size : Vector2.zero;

        /// <summary>The debug window's place: pixels from the top and the right edge, and its tallest (it scrolls past that).</summary>
        public void PlaceDebug(float top, float right, float maxHeight)
        {
            if (debugPanel == null) return;
            debugPanel.style.top = top; debugPanel.style.right = right; debugPanel.style.maxHeight = maxHeight;
        }

        /// <summary>True while a text field (the room code) has the keyboard, so letter keys do not restart the stage.</summary>
        /// <summary>True when a mouse press at <paramref name="screen"/> (Input System pixels, origin bottom-left) lands on a control
        /// (button, text field, scroll view, slider, toggle) or an open overlay (start screen, help, map) rather than the 3D view;
        /// the full-screen containers over the view take clicks too, so only these count.</summary>
        public bool IsOverUi(Vector2 screen)
        {
            var panel = root?.panel;
            if (panel == null) return false;
            for (var e = panel.Pick(RuntimePanelUtils.ScreenToPanel(panel, new Vector2(screen.x, Screen.height - screen.y))); e != null; e = e.parent)
                if (e is Button || e is TextField || e is ScrollView || e is Slider || e is Toggle
                    || e.ClassListContains("helpOverlay") || e == animalTag || e == startScreen || e == debugPanel) return true;
            return false;
        }

        public bool IsTyping => root?.panel?.focusController?.focusedElement is TextField;

        /// <summary>Room code / join status shown in the TEAM popup (also mirrored in the HUD status line).</summary>
        public void ShowRoomStatus(string text) { if (roomStatus != null) roomStatus.text = text ?? ""; }

        /// <summary>
        /// RACE: the place chip ("P3/5") and the gaps under it (null hides the box); after the finish the result table
        /// (<paramref name="table"/>: every line, also on a phone). On a phone width only the first gap line, and the box gives way
        /// to the open quick bar (it sits where the quick bar opens).
        /// </summary>
        readonly System.Collections.Generic.List<Label> raceTags = new System.Collections.Generic.List<Label>();

        /// <summary>
        /// RACE name tags over the AI cars: tag <paramref name="i"/> at viewport point (<paramref name="vx"/>, <paramref name="vy"/>)
        /// (0..1, y up) or hidden (<paramref name="text"/> null). Kept out of the top HUD row and the bottom cluster, so a tag never
        /// lies on MENU / MAP / ?, the quick bar, the pace-note arrow, the race box, the speedometer or LOG.
        /// </summary>
        public void ShowTag(int i, string text, float vx, float vy)
        {
            if (hud == null) return;
            while (raceTags.Count <= i)
            {
                var l = new Label { pickingMode = PickingMode.Ignore };
                l.AddToClassList("raceTag");
                hud.Add(l);
                raceTags.Add(l);
            }
            var tag = raceTags[i];
            float w = hud.layout.width, h = hud.layout.height;
            bool narrow = hud.ClassListContains("narrow");
            float x = vx * w, y = (1f - vy) * h;
            float top = narrow ? 190f : 175f, bottom = h - (narrow ? 230f : 150f);
            bool on = text != null && !menu && !float.IsNaN(w) && y > top && y < bottom && x > 40f && x < w - 40f && !(x < 260f && y > h - 290f);   // not on the speedometer
            tag.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
            if (!on) return;
            tag.text = text;
            tag.style.left = x; tag.style.top = y;
        }

        VisualElement animalTag; Label animalText;

        /// <summary>The name of a clicked animal just over it (viewport point 0..1, y up), kept inside the screen; null hides it. <paramref name="opens"/>: a click on it
        /// opens MY BIRDS (a bird); else it takes none.</summary>
        public void ShowAnimal(string text, Vector2 at, float alpha, bool opens = false, bool cross = false)
        {
            if (hud == null) return;
            if (animalTag == null)
            {
                if (text == null) return;
                animalTag = new VisualElement { pickingMode = PickingMode.Ignore };
                animalTag.Add(animalText = new Label { pickingMode = PickingMode.Ignore });   // of its own: a label with the cross in it is not measured by its text
                animalTag.AddToClassList("animalTag");
                animalTag.RegisterCallback<PointerDownEvent>(_ => { if (animalTag.pickingMode == PickingMode.Position) BirdNameClicked?.Invoke(); });   // the press: the label follows a flying bird
                tagCross = new Button(() => NameClosed?.Invoke()) { text = "X", tooltip = "Close" }; tagCross.AddToClassList("closeX"); tagCross.AddToClassList("tagCross");
                animalTag.Add(tagCross);
                hud.Insert(0, animalTag);   // under the buttons and the instruments
            }
            float w = hud.layout.width, h = hud.layout.height;
            bool on = text != null && !menu && !float.IsNaN(w) && at.x > 0f && at.x < 1f && at.y > 0f && at.y < 1f;
            animalTag.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
            if (!on) return;
            animalText.text = text;
            animalTag.EnableInClassList("crossed", cross); tagCross.style.display = cross ? DisplayStyle.Flex : DisplayStyle.None;   // a name that stays longer (a train's) has its red cross
            animalTag.pickingMode = opens ? PickingMode.Position : PickingMode.Ignore;
            float half = float.IsNaN(animalTag.layout.width) ? 90f : animalTag.layout.width * 0.5f + 4f;
            animalTag.style.left = Mathf.Clamp(at.x * w, half, Mathf.Max(half, w - half));
            animalTag.style.top = Mathf.Max((1f - at.y) * h - 16f, 34f);
            animalTag.style.opacity = alpha;
        }

        public void ShowRace(string place, string gaps, bool table = false)
        {
            if (raceBox == null) return;
            bool narrow = hud != null && hud.ClassListContains("narrow");
            bool on = !string.IsNullOrEmpty(place) && !(narrow && quickBar != null && quickBar.ClassListContains("open"));
            raceBox.EnableInClassList("on", on);
            if (!on) return;
            racePos.text = place;
            string g = gaps ?? "";
            if (narrow && !table) { int nl = g.IndexOf('\n'); if (nl >= 0) g = g.Substring(0, nl); }
            raceGaps.text = g;
            raceGaps.style.display = g.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }

        int holdShown = -1;
        /// <summary>The speed held on the speedometer (green, "HOLD 80") and on the touch GAS button.</summary>
        void ShowHold(float kmh)
        {
            int v = Mathf.RoundToInt(kmh);
            if (v == holdShown) return;
            holdShown = v;
            hud?.EnableInClassList("holding", v > 0);
            if (speedUnit != null) speedUnit.text = v > 0 ? $"HOLD {v}" : "km/h";
            foreach (var n in new[] { "touchThrottle", "tiltGas" })
                if (root.Q<Button>(n) is Button b) b.text = v > 0 ? $"HOLD\n{v}" : "GAS";
        }

        public void Show(in HudFrame f)
        {
            speed.text = ((int)f.SpeedKmh).ToString();
            gear.text = (f.Gear == 0 ? "R" : f.Gear.ToString()) + (f.Manual ? " M" : "");
            rpmBar.style.width = Length.Percent(Mathf.Clamp01(f.Rpm / f.Redline) * 100f);
            rpmBar.EnableInClassList("redline", f.Rpm > f.Redline * 0.92f);
            ShowHold(f.HoldKmh);
            if (SpeedoDial) speedDial.Set(f.SpeedKmh, f.Redline > 0f ? f.Rpm / f.Redline : 0f, gear.text, f.TopSpeed, f.HoldKmh);
            clock.text = Clock(f.StageTime + f.PenaltyTime);
            penalty.text = f.PenaltyTime > 0 ? $"+{f.PenaltyTime:0}s" : "";
            bool note = !string.IsNullOrEmpty(f.NoteKind) && !menu;
            turnBox.style.display = note ? DisplayStyle.Flex : DisplayStyle.None;
            if (note)
            {
                turnArrow.Angle = f.NoteArrow;
                noteDist.text = f.NoteDistance > 0 ? f.NoteDistance + " m" : "NOW";
            }
            surface.text = f.Surface;
            if (roadHint != null) roadHint.text = f.Road ?? "";
            distLeft.text = f.DistanceLeft > 0 ? $"{f.DistanceLeft / 1000f:0.00} km" : "";
            float health = 1f - Mathf.Clamp01(f.Damage);
            damageBar.style.width = Length.Percent(health * 100f);
            damageBar.EnableInClassList("worn", health < 0.7f && health >= 0.4f);
            damageBar.EnableInClassList("bad", health < 0.4f);
            if (healthText != null) healthText.text = $"CAR {Mathf.RoundToInt(health * 100f)}%";
            if (healthParts != null) healthParts.text = f.Parts ?? "";
            if (slowReason != null) slowReason.text = menu ? "" : f.SlowReason ?? "";
            if (menu) { if (startInfo != null) startInfo.text = f.Status ?? ""; }
            else status.text = f.Status ?? "";
            ShowRepair(f);
        }

        /// <summary>The roadside repair panel: the offered buttons (a used one greyed, "SPARE USED"), or the repair under way with its bar.</summary>
        void ShowRepair(in HudFrame f)
        {
            if (repairPanel == null) return;
            bool working = !string.IsNullOrEmpty(f.RepairInfo);
            bool show = !menu && (working || f.RepairWheel != 0 || f.RepairRadiator != 0);
            repairPanel.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (!show) return;
            RepairButton(repairWheel, working ? 0 : f.RepairWheel, "CHANGE WHEEL (T)", "SPARE USED");
            RepairButton(repairRadiator, working ? 0 : f.RepairRadiator, "PATCH RADIATOR (F)", "RADIATOR PATCHED");
            repairInfo.text = working ? f.RepairInfo : "";
            if (repairWork != null) repairWork.style.display = working ? DisplayStyle.Flex : DisplayStyle.None;
            repairBar.style.width = Length.Percent(Mathf.Clamp01(f.RepairProgress) * 100f);
        }

        /// <summary>A repair button as the tools icon and a label (the button's own text left empty).</summary>
        static void ToolButton(Button b)
        {
            if (b == null) return;
            b.text = "";
            b.AddToClassList("toolButton");
            b.Add(new ToolsIcon());
            var l = new Label { name = b.name + "Text", pickingMode = PickingMode.Ignore }; l.AddToClassList("toolButtonText");
            b.Add(l);
        }

        static void RepairButton(Button b, int option, string ready, string used)
        {
            if (b == null) return;
            b.style.display = option == 0 ? DisplayStyle.None : DisplayStyle.Flex;
            var label = b.Q<Label>(b.name + "Text");
            if (label != null) label.text = option == 2 ? used : ready; else b.text = option == 2 ? used : ready;
            if (b.ClassListContains("used") != (option == 2)) b.Q<ToolsIcon>()?.MarkDirtyRepaint();   // the icon takes the new text colour
            b.EnableInClassList("used", option == 2);   // a used one stays readable; the game ignores its click (RoadsideRepair.Begin)
        }

        public static string Clock(float t)
        {
            int m = (int)(t / 60); float s = t - m * 60;
            return $"{m}:{s:00.00}";
        }
    }
}
