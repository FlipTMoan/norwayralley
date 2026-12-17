using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Rally.Net;
using Rally.UI;
using Rally.Vehicle;
using UnityEngine;

namespace Rally.Gameplay
{
    /// <summary>
    /// TEAM (owner 2026-12-17): the start screen's TEAM button (TEAM 3 in a room of three) opens a popup with HOST A ROOM / JOIN, or in a
    /// room the code (COPY CODE, COPY LINK with &amp;room=), host or guest, one row per player (paint, name, car, connection and ping,
    /// place and gap, HEALTH, learner, finish) and LEAVE ROOM; Y, gamepad d-pad up or the TEAM chip show a compact list while driving.
    /// Health, stage metres and learner ride on the state packets (StatePacket hp / sd / ln, pg from the host), so nothing new is sent
    /// apart from a few bytes in a packet that already goes out every 80 ms.
    /// </summary>
    public sealed partial class GameController
    {
        const float TeamRefreshSeconds = 0.25f;
        float teamNext;
        /// <summary>Our last state packet (GameController.Packet): position, health, stage metres and learner for our own TEAM row.</summary>
        StatePacket myPacket;
        bool myPacketSet;

        /// <summary>Start: the popup's and the chip's events.</summary>
        void WireTeam()
        {
            Hud.TeamCopyCodeClicked += () =>
            {
                if (!TeamStatus.InRoom(session)) return;
                BrowserDom.ClipboardWrite(session.Code);
                Say($"ROOM CODE {session.Code} COPIED", 3f);
            };
            Hud.TeamCopyLinkClicked += Share;   // GameController.Share.cs: in a room the link carries &room=
            Hud.TeamLeaveClicked += LeaveRoom;
            Hud.TeamChipClicked += ToggleTeam;
        }

        /// <summary>Y, gamepad d-pad up, the TEAM chip: the popup on the start screen, the compact list while driving (TeamStatus.Toggle).</summary>
        void ToggleTeam()
        {
            if (Hud == null) return;
            var (popup, overlay) = TeamStatus.Toggle(Hud.StartScreenVisible, Hud.TeamVisible, Hud.TeamMiniVisible);
            Hud.TeamVisible = popup;
            Hud.TeamMiniVisible = overlay;
            teamNext = 0f;   // fill it at once
        }

        /// <summary>LEAVE ROOM: close the session; friends' cars, routes and contacts go with it.</summary>
        void LeaveRoom()
        {
            if (session == null || session.Closed) return;
            string code = session.Code;
            session.Close();
            carContacts.Clear();
            friendRoutes.Clear(); ShowFriendRoutes();
            mySlot = -1;
            ShowRoom("");
            Say($"LEFT ROOM {code}", 3f);
            RallyLog.Info($"friends: left room {code}");
            teamNext = 0f;
        }

        /// <summary>Every frame: the TEAM button's count; while the popup or the overlay is open, their rows four times a second.</summary>
        void UpdateTeam()
        {
            if (Hud == null || Time.unscaledTime < teamNext) return;
            teamNext = Time.unscaledTime + TeamRefreshSeconds;
            bool room = TeamStatus.InRoom(session);
            Hud.SetTeamButton(TeamStatus.ButtonText(room ? session : null), room);
            if (!Hud.TeamVisible && !Hud.TeamMiniVisible) return;
            var lines = new List<HudController.TeamLine>();
            if (!room) { Hud.ShowTeam(null, null, lines); return; }
            var me = new TeamRow
            {
                Name = session.Name, Kind = kindName, Learner = learner,
                Health = car != null ? Mathf.RoundToInt((1f - Mathf.Clamp01(car.Damage)) * 100f) : 100,
                StageM = myPacketSet && myPacket.StageM.HasValue ? myPacket.StageM.Value : -1,
                X = myPacket.X, Z = myPacket.Z, HasPos = myPacketSet && car != null,
            };
            var rows = TeamStatus.Build(session, me, PeerBridge.NowMs);
            int meIndex = rows.FindIndex(r => r.Me);
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i];
                lines.Add(new HudController.TeamLine
                {
                    Name = r.Name ?? "?", Car = Garage.Info(Garage.Parse(r.Kind)).Name, Connection = TeamStatus.Connection(r),
                    Place = TeamStatus.Place(rows, i), Gap = TeamStatus.Gap(r, rows[meIndex]), Finish = TeamStatus.Time(r.FinishMs),
                    Health = r.Health, Paint = Paint(r.Paint), Me = r.Me, Host = r.Host, Learner = r.Learner,
                });
            }
            string role = session.IsHost
                ? $"You host this room ({session.PlayerCount} in it). Friends JOIN with the code, or open COPY LINK."
                : $"You are a guest in this room ({session.PlayerCount} in it).";
            Hud.ShowTeam(session.Code, role, lines);
        }

        static Color Paint(int hex) => new Color(((hex >> 16) & 255) / 255f, ((hex >> 8) & 255) / 255f, (hex & 255) / 255f);
    }
}
