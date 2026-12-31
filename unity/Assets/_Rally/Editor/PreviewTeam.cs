using System;
using System.Collections.Generic;
using System.IO;
using Rally.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;

namespace Rally.Editor
{
    /// <summary>
    /// <c>-executeMethod Rally.Editor.PreviewShots.RunTeam -previewOut DIR [-previewTeamTag TAG]</c> (with a display): the HUD alone
    /// (Hud.uxml, RallyPanel's scaling) rendered into a texture, no world: the TEAM popup out of a room, connecting, as host and as
    /// guest (with the join card's QR code), waiting for the host's yes, the host with two who knock, the start screen in a room, the driving TEAM list the card about a knock and an invite card, at desktop 1280×800, phone portrait 720×1600 and 780×1688 and phone
    /// landscape 1688×780 (390×844 at DPR 2). Writes DIR/team_TAG_STATE_WxH.png and DIR/team_TAG_boxes.txt (where the red X,
    /// the QR code and the buttons are, in panel pixels; the X must be inside the screen).
    /// </summary>
    public static partial class PreviewShots
    {
        static readonly (int w, int h)[] TeamSizes = { (1280, 800), (720, 1600), (780, 1688), (1688, 780) };
        static readonly string[] TeamStates = { "out", "joining", "host", "guest", "start", "mini", "waiting", "knock", "card", "invite", "weather" };   // weather: the driving HUD's WEATHER bar with its WIND row
        static string teamTag;
        static int teamSize, teamState, teamFrames;
        static GameObject teamGo;
        static PanelSettings teamPanel;
        static HudController teamHud;
        static RenderTexture teamRt;
        static readonly System.Text.StringBuilder teamBoxes = new System.Text.StringBuilder();
        static double teamStarted;
        static int teamLeakStep;

        public static void RunTeam()
        {
            var args = Environment.GetCommandLineArgs();
            outDir = Arg(args, "-previewOut") ?? Path.GetFullPath("Logs/preview");
            teamTag = Arg(args, "-previewTeamTag") ?? "now";
            Directory.CreateDirectory(outDir);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            teamSize = 0; teamState = -1; teamFrames = 0; teamStarted = EditorApplication.timeSinceStartup;
            EditorApplication.update += TeamTick;
            EditorApplication.EnterPlaymode();
            Debug.Log($"PreviewShots team: PNGs to {outDir}");
        }

        static void TeamTick()
        {
            try
            {
                if (EditorApplication.timeSinceStartup - teamStarted > 300) throw new Exception("not done in 300 s");
                if (!EditorApplication.isPlaying) return;
                if (teamGo == null) { TeamSetUp(); return; }
                if (teamLeakStep > 0) { if (TeamLeakCheck()) TeamDone(0); return; }
                if (++teamFrames < 8) return;   // layout and a render of the new size or state
                if (teamState >= 0) TeamSave();
                teamFrames = 0;
                if (++teamState >= TeamStates.Length) { teamState = 0; if (++teamSize >= TeamSizes.Length) { teamLeakStep = 1; return; } }
                TeamApply();
            }
            catch (Exception e) { Debug.LogError("PreviewShots team: " + e); TeamDone(1); }
        }

        static void TeamSetUp()
        {
            teamPanel = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/_Rally/Settings/RallyPanel.asset"));
            teamPanel.clearColor = true;
            teamPanel.colorClearValue = new Color(0.33f, 0.42f, 0.5f, 1f);   // a grey fjord sky behind the panels
            TeamResize();
            teamGo = new GameObject("TeamPreviewHud");
            teamGo.SetActive(false);
            var doc = teamGo.AddComponent<UIDocument>();
            doc.panelSettings = teamPanel;
            doc.visualTreeAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/_Rally/Runtime/UI/Hud.uxml");
            teamHud = teamGo.AddComponent<HudController>();
            teamGo.SetActive(true);
        }

        static void TeamResize()
        {
            var (w, h) = TeamSizes[teamSize];
            if (teamRt != null && teamRt.width == w && teamRt.height == h) return;
            var old = teamRt;
            teamRt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            teamPanel.targetTexture = teamRt;
            if (old != null) { old.Release(); UnityEngine.Object.DestroyImmediate(old); }
        }

        static HudController.TeamLine Line(string name, string car, string conn, string place, string gap, int health, int paint, bool me, bool host, bool learner = false, string finish = "", string removable = null)
            => new HudController.TeamLine
            {
                Name = name, Car = car, Connection = conn, Place = place, Gap = gap, Finish = finish, Health = health, Me = me, Host = host, Learner = learner, Removable = removable,
                Paint = new Color(((paint >> 16) & 255) / 255f, ((paint >> 8) & 255) / 255f, (paint & 255) / 255f),
            };

        static List<HudController.TeamLine> TeamLines(bool host) => host
            ? new List<HudController.TeamLine>
            {
                Line("Filip", "Volvo 240 Turbo", "", "P1 · 3.40 km", "", 92, 0xFFC440, true, true),
                Line("Ingrid", "Porsche 911", "LAN direct · 48 ms", "P2 · 3.12 km", "-280 m", 64, 0x2F6FD6, false, false, true, "", "a"),
                Line("Ola-Nordmann", "Ford Ranger Offroad", "relayed · SLOW", "P3 · 2.05 km", "-1.4 km", 31, 0x3BB54A, false, false, false, "", "b"),
            }
            : new List<HudController.TeamLine>
            {
                Line("Filip", "Volvo 240 Turbo", "via internet · 61 ms", "P1 · 3.40 km", "+280 m", 92, 0xFFC440, false, true),
                Line("Ingrid", "Porsche 911", "", "P2 · 3.12 km", "", 64, 0x2F6FD6, true, false, true),
            };

        const string TeamLink = "https://example.github.io/norwayralley/unity/?room=K7PXQ2";

        /// <summary>One state of the TEAM UI through the HUD's own API (as GameController.Team.cs drives it).</summary>
        static void TeamApply()
        {
            TeamResize();
            string state = TeamStates[teamState];
            bool room = state != "out" && state != "joining" && state != "waiting" && state != "invite";
            bool host = state == "host" || state == "start" || state == "mini" || state == "knock" || state == "card" || state == "weather";
            bool asks = state == "knock" || state == "card";
            teamHud.ShowStartScreen(state != "mini" && state != "card" && state != "weather");
            if (state == "weather")
                teamHud.OpenQuick("WEATHER", new[] { "LIVE", "CLEAR", "FEW CLOUDS", "PARTLY CLOUDY", "OVERCAST", "FOG", "RAIN", "SNOW" }, 0, _ => { },
                    row => { teamHud.QuickChoice(row, "WIND", Rally.Core.WindChoice.Names, 1, i => i); teamHud.QuickChoice(row, "NORTHERN LIGHTS", Rally.Core.Aurora.Names, 0, i => i); });
            else teamHud.CloseQuick();
            teamHud.SetTeamButton(room ? (asks ? "TEAM 3 · 2 ASKS" : host ? "TEAM 3" : "TEAM 2") : "TEAM", room);
            teamHud.TeamVisible = state != "start" && state != "mini" && state != "card" && state != "invite" && state != "weather";
            if (state == "invite") teamHud.Ask("ELG-42 INVITES YOU", "Rv7 Hardangervidda\n2 of 8 players\n\n" + Rally.Gameplay.GameController.RoomSees + "\n\nYou drive as REV-17 in the car you have chosen (SETTINGS changes both).", "JOIN", "NOT NOW", _ => { }); else teamHud.AnswerAsk(false);
            teamHud.TeamMiniVisible = state == "mini";
            teamHud.ShowKnock(state == "card" ? "p1" : null, "GAUPE-71 WANTS TO JOIN (+1)");
            teamHud.ShowRoomStatus(state == "out" ? "Room KQ7Q was not found." : state == "joining" ? "" : state == "waiting" ? "Waiting for the host to let you in…" : "Ingrid joined (2 in the room).");
            var v = new HudController.TeamView
            {
                Code = room ? "K7PXQ2" : null, Link = room ? TeamLink : null,
                Heading = state == "joining" ? "CONNECTING TO ROOM K7PXQ2…" : state == "waiting" ? "ROOM K7PXQ2 · WAITING FOR THE HOST TO LET YOU IN…" : !room ? "" : host ? "PLAYERS · 3 · YOU HOST" : "PLAYERS · 2 · GUEST",
                HostJoin = state == "out", JoinCard = room, Players = room, Leave = state != "out", Status = !room,
                Tools = host, HostStage = host, NewLink = host, Locked = false, Share = TeamSizes[teamSize].h > TeamSizes[teamSize].w,
                Knocks = asks ? new List<(string, string)> { ("p1", "GAUPE-71 WANTS TO JOIN · Volvo 240 Turbo"), ("p2", "Kari-Nordmann-12 WANTS TO JOIN · MV6 '83 Group B") } : null,
            };
            teamHud.ShowTeam(v, room ? TeamLines(host) : new List<HudController.TeamLine>());
        }

        /// <summary>
        /// After the shots, over a few frames (Destroy is done at the end of a frame): Texture2D count and managed heap after 200
        /// open / refresh / close cycles without the join card, then 200 with it (the QR texture), then 200 more with it (does it
        /// keep growing?). True when done.
        /// </summary>
        static bool TeamLeakCheck()
        {
            static int Textures() => Resources.FindObjectsOfTypeAll<Texture2D>().Length;
            var withQr = new HudController.TeamView { Code = "K7PXQ2", Link = TeamLink, Heading = "PLAYERS · 3 · YOU HOST", JoinCard = true, Players = true, Leave = true };
            var noQr = withQr; noQr.JoinCard = false; noQr.Link = null;
            void Cycles(HudController.TeamView v)
            {
                for (int i = 0; i < 200; i++)
                {
                    teamHud.TeamVisible = true;
                    teamHud.ShowTeam(v, TeamLines(true));
                    teamHud.ShowTeam(v, TeamLines(true));   // a refresh with the same link keeps the texture
                    teamHud.TeamVisible = false;
                }
            }
            string Measure(string what) { GC.Collect(); GC.WaitForPendingFinalizers(); return $"{what}: Texture2D {Textures()}, managed {GC.GetTotalMemory(true) / 1024} KB"; }
            int step = teamLeakStep++;
            if (step == 1) { teamHud.ShowStartScreen(true); teamHud.TeamVisible = false; return false; }
            if (step % 4 != 2) return false;   // 3 frames between a loop and its measurement
            int phase = (step - 2) / 4;        // 0: baseline, then 1, 2, 3 after each loop
            string line = Measure(phase == 0 ? "leak check, before" : phase == 1 ? "after 200 without the join card" : phase == 2 ? "after 200 with the QR" : "after 200 more with the QR");
            teamBoxes.Append(line).Append('\n');
            Debug.Log("PreviewShots team: " + line);
            if (phase == 0) Cycles(noQr);
            else if (phase == 1 || phase == 2) Cycles(withQr);
            else
            {
                teamHud.TeamVisible = true; teamHud.ShowTeam(withQr, TeamLines(true));
                string open = $"popup open with the QR: Texture2D {Textures()}";
                teamHud.TeamVisible = false;
                teamBoxes.Append(open).Append('\n'); Debug.Log("PreviewShots team: " + open);
                return true;
            }
            return false;
        }

        static void TeamSave()
        {
            var (w, h) = TeamSizes[teamSize];
            string state = TeamStates[teamState];
            var prev = RenderTexture.active;
            RenderTexture.active = teamRt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            File.WriteAllBytes(Path.Combine(outDir, $"team_{teamTag}_{state}_{w}x{h}.png"), tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            var root = teamGo.GetComponent<UIDocument>().rootVisualElement;
            teamBoxes.Append($"{state} {w}x{h} panel {root.layout.width:0}x{root.layout.height:0}:");
            foreach (var n in new[] { "teamClose", "teamCopyCode", "teamCopyLink", "teamLeave", "teamQr", "hostButton", "joinButton", "roomCode", "teamBtn", "teamMini", "quickSeasons" })
            {
                var e = root.Q(n);
                if (e == null || e.resolvedStyle.display == DisplayStyle.None || float.IsNaN(e.worldBound.width) || e.worldBound.width <= 0) continue;
                bool shown = true;
                for (var p = e; p != null; p = p.parent) if (p.resolvedStyle.display == DisplayStyle.None) { shown = false; break; }
                if (!shown) continue;
                var b = e.worldBound;
                bool inside = b.xMin >= 0 && b.yMin >= 0 && b.xMax <= root.layout.width + 0.5f && b.yMax <= root.layout.height + 0.5f;
                teamBoxes.Append($" {n}[{b.xMin:0},{b.yMin:0} {b.width:0}x{b.height:0}{(inside ? "" : " OUTSIDE")}]");
            }
            teamBoxes.Append('\n');
        }

        static void TeamDone(int code)
        {
            EditorApplication.update -= TeamTick;
            try { File.WriteAllText(Path.Combine(outDir, $"team_{teamTag}_boxes.txt"), teamBoxes.ToString()); } catch (Exception e) { Debug.LogError(e); }
            Debug.Log($"PreviewShots team: done ({code})");
            EditorApplication.Exit(code);
        }
    }
}
