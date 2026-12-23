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
    /// TEAM (owner 2026-12-17; tidied 2026-12-18): the start screen's TEAM button (TEAM 3 in a room of three) opens a popup with HOST A
    /// ROOM / JOIN, CONNECTING TO ROOM … while a guest waits for the host, or in a room the join card (a QR code of the join link, the
    /// code, COPY CODE, COPY LINK), one row per player (paint, name, car, connection and ping, place and gap, HEALTH, learner, finish)
    /// and LEAVE ROOM; Y, gamepad d-pad up or the TEAM chip show a compact list while driving. The join link is the page and
    /// <c>?room=CODE</c> only (ShareLinks.RoomLink): no stage, position or settings.
    /// The host is asked about everybody who comes (Session.Knocks): a small card for <see cref="KnockSeconds"/> s and LET IN / NO in the popup; REMOVE (twice),
    /// LOCK ROOM and ONLY I CHOOSE THE STAGE (2026-12-23). On a phone the link goes to the share sheet.
    /// Health, stage metres and learner ride on the state packets (StatePacket hp / sd / ln, pg from the host), so nothing new is sent
    /// apart from a few bytes in a packet that already goes out every 80 ms.
    /// </summary>
    public sealed partial class GameController
    {
        const float TeamRefreshSeconds = 0.25f;
        float teamNext;
        /// <summary>How long the card about a knock stays; the TEAM button and popup keep the question.</summary>
        const float KnockSeconds = 15f;
        float knockUntil;
        /// <summary>Our last state packet (GameController.Packet): position, health, stage metres and learner for our own TEAM row.</summary>
        StatePacket myPacket;
        bool myPacketSet;

        /// <summary>Start: the popup's and the chip's events.</summary>
        void WireTeam()
        {
            Hud.TeamCopyCodeClicked += () =>
            {
                if (!Joined) return;
                BrowserDom.ClipboardWrite(session.Code);
                Say($"ROOM CODE {session.Code} COPIED", 3f);
            };
            Hud.TeamCopyLinkClicked += () =>
            {
                if (!Joined) return;
                if (BrowserDom.Share("Grand Tour Norway", InviteText(), RoomLink())) return;
                BrowserDom.ClipboardWrite(RoomLink());
                Say($"LINK COPIED: OPENING IT JOINS ROOM {session.Code}", 4f);
            };
            Hud.TeamLeaveClicked += LeaveRoom;
            Hud.TeamChipClicked += ToggleTeam;
            Hud.TeamAnswered += (id, yes) => { if (yes) session?.LetIn(id); else session?.Refuse(id); teamNext = 0f; };
            Hud.TeamRemoveClicked += key => { session?.Remove(key); teamNext = 0f; };
            Hud.TeamLockClicked += () => { if (session != null) session.Locked = !session.Locked; teamNext = 0f; };
            Hud.TeamHostStageClicked += () =>
            {
                if (session == null) return;
                session.SetHostPicksStage(!session.HostPicksStage);
                BrowserDom.LocalSet("rally.hostStage", session.HostPicksStage ? "1" : "0");
                teamNext = 0f;
            };
            Hud.KnockLaterClicked += () => { knockUntil = 0f; teamNext = 0f; };
        }

        /// <summary>NewSession: the host's saved rule and the question about a newcomer; a guest's way out when the host says no.</summary>
        void WireDoor(bool host)
        {
            session.PlayerId = playerId;
            if (host) session.SetHostPicksStage(BrowserDom.LocalGet("rally.hostStage") != "0");
            session.Knocked += k => { knockUntil = Time.unscaledTime + KnockSeconds; teamNext = 0f; RallyLog.Info($"friends: {k.Name} knocks"); };
            session.Refused += why =>
            {
                RoomOver();
                string words = TeamStatus.WhyNot(why);
                ShowRoom(words);
                Say(words, 6f);
            };
        }

        static string KnockText(Knock k) => $"{k.Name} WANTS TO JOIN";

        /// <summary>What goes with the link in the share sheet: "Drive with me: Rv7 Hardangervidda".</summary>
        string InviteText() => "Drive with me in Grand Tour Norway" + (stage != null && link.Kind == ShareLinks.Kind.Osrm ? ": " + RouteNameNow() : "");

        /// <summary>A guest in a room where only the host picks: say so instead of loading another stage.</summary>
        bool HostsStageOnly()
        {
            if (session == null || session.Closed || session.IsHost || !session.HostPicksStage) return false;
            Say("THE HOST CHOOSES THE STAGE IN THIS ROOM", 4f);
            return true;
        }

        /// <summary>In the room (host, or a guest the host has answered): the code and the join link are real.</summary>
        bool Joined => TeamStatus.StateOf(session) is RoomState.Host or RoomState.Guest;

        /// <summary>The join link that COPY LINK copies and the QR code shows: this page and the room code, nothing else.</summary>
        string RoomLink() => ShareLinks.RoomLink(roomPage ??= BrowserDom.PageInfo().Split('\t')[0], session.Code);
        string roomPage;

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
            RoomOver();
            ShowRoom("");
            Say($"LEFT ROOM {code}", 3f);
            RallyLog.Info($"friends: left room {code}");
        }

        /// <summary>The session is closed: everything the room gave us goes.</summary>
        void RoomOver()
        {
            LeaveRoomSky();   // a guest gets its own time and weather back (GameController.RoomSky.cs)
            carContacts.Clear();
            friendRoutes.Clear(); ShowFriendRoutes();
            mySlot = -1;
            teamNext = 0f;
        }

        /// <summary>Every frame: the TEAM button's count; while the popup or the overlay is open, their rows four times a second.</summary>
        void UpdateTeam()
        {
            if (Hud == null || Time.unscaledTime < teamNext) return;
            teamNext = Time.unscaledTime + TeamRefreshSeconds;
            var state = TeamStatus.StateOf(session);
            bool room = state is RoomState.Host or RoomState.Guest;
            Hud.SetTeamButton(TeamStatus.ButtonText(session), room);
            var knocks = room ? session.Knocks : null;
            bool card = knocks != null && knocks.Count > 0 && Time.unscaledTime < knockUntil && !Hud.TeamVisible;
            Hud.ShowKnock(card ? knocks[0].Id : null, card ? KnockText(knocks[0]) + (knocks.Count > 1 ? $" (+{knocks.Count - 1})" : "") : null);
            if (!Hud.TeamVisible && !Hud.TeamMiniVisible) return;
            var shown = TeamStatus.Sections(state);
            var view = new HudController.TeamView
            {
                Code = room ? session.Code : null, Heading = TeamStatus.Heading(session), Link = room ? RoomLink() : null,
                HostJoin = shown.hostJoin, JoinCard = shown.joinCard, Players = shown.players, Leave = shown.leave, Status = shown.status,
                Tools = state == RoomState.Host, Locked = room && session.Locked, HostStage = room && session.HostPicksStage, Share = BrowserDom.CanShare,
                Knocks = knocks?.ConvertAll(k => (k.Id, KnockText(k) + " · " + Garage.Info(Garage.Parse(k.Kind)).Name)),
            };
            var lines = new List<HudController.TeamLine>();
            if (room)
            {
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
                        Removable = session.IsHost && !r.Me ? r.Key : null,
                    });
                }
            }
            Hud.ShowTeam(view, lines);
        }

        static Color Paint(int hex) => new Color(((hex >> 16) & 255) / 255f, ((hex >> 8) & 255) / 255f, (hex & 255) / 255f);
    }
}
