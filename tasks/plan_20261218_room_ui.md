# Room UI tidy-up and a QR code for joining (2026-12-18)

Owner: "Tidy up the room interface, but add a QR code for easy joining".
Skills: design-driving-hud, build-mobile-driving, test-driving-game. Clone `~/rally-bake/work/roomui` (main 7ecdeb7).

## Audit (before; code read end to end, renders `~/rally-bake/work/roomui-shots/team_before_*`)

Renders (software GL in a nested Xephyr, the GPU driver being out of step): `team_before_{out,host,guest,start,mini}_{1280x800,720x1600,780x1688,1688x780}.png`, boxes in `team_before_boxes.txt`: the red X inside the screen in every state and size.

Paths: start screen TEAM → TEAM popup (`teamOverlay`): out of a room HOST A ROOM / code / JOIN; in a room the code row
(COPY CODE, COPY LINK), a role sentence, one row per player, LEAVE ROOM, and the shared `roomStatus` line under everything.
`Y` / d-pad up / TEAM chip: the driving list (`teamMini`). A `&room=` link joins on load (GameController.Share.ApplyLinkState).

States shown at the wrong time
1. **A failed JOIN leaves a dead room.** `Session.Join` sets `Code` before it connects; a wrong code or a host that is gone
   throws, the game only says it on the status line, and the session stays open: the button reads TEAM 1, the popup shows
   "You are a guest in this room (1 in it)" with COPY CODE / COPY LINK for a room that does not exist, until LEAVE ROOM.
2. **Joining looks like being in.** Between JOIN and the host's answer (up to 2 × 12 s) the popup already shows the in-room
   view with only you; a guest whose host dropped (rejoin with backoff) sees the same, and the reason only on the status line.
3. **Errors are not in the popup.** HOST / JOIN failures go to `Say` (the status line under START ENGINE, dimmed behind the
   popup); `roomStatus` gets only `Session.Status`.

Redundant / cluttered
4. Three lines say the same thing in a room: the role sentence ("You host this room (3 in it). Friends JOIN with the code, or
   open COPY LINK."), `roomStatus` ("Room KQ7M: friends press JOIN with this code", later "Ingrid joined (2 in the room).",
   "Ingrid: LAN direct", the results board as one long line) and the code row. The rows already show who is in, the link
   and ping, places and finish times.
5. The title hint "drive with friends · updates live · Y, Esc or the red X closes" is long; on a phone it is cut (it does not
   wrap in this panel; only SETTINGS' hint wraps).
6. The out-of-room text is one long paragraph (and still says "open a SHARE link"); the code box has no label or placeholder,
   and in the render it is a blank **white** box: the old `#roomCode > .unity-text-field__input` rule does not reach Unity 6's input.

Inconsistent
7. Button styles: HOST A ROOM / JOIN are filled `smallButton` (12 px), COPY CODE / COPY LINK outlined `toggleButton` (11 px),
   LEAVE ROOM a red-outlined `toggleButton`; heights 27–29 panel px next to a 41 px code box. Touch targets 26–30 panel px (≈ 31–36 device px on a
   390×844 phone at DPR 2, i.e. 16–18 CSS px): below the 44 px the mobile skill asks for.
8. COPY LINK is SHARE (`GameController.Share`): the link carries the stage, `&at=` (where the car stands) and the sharer's car,
   tyres, time, weather, camera, gearbox and sliding — a guest who opens it drives the *host's* car for that visit — and on a
   located start (free drive where the player is) the stage itself is the car's spot near the player's real position. A room
   invitation needs none of that: the room sends the stage, time and weather. (SHARE keeps doing what it says.)
9. A `?room=` link with no stage also asks the browser for the position (a located start), whose answer the room then drops.

Fine as is (kept): TEAM between SETTINGS and SHARE, TEAM n / `.on` when in a room, the player rows (paint, name, HOST / YOU,
L, car, link + ping, place + gap, HEALTH, finish), the driving list and chip, Y / Esc / X / click-outside close, the guests'
"set by the host" notes on TIME and WEATHER, FRIENDS' ROUTES (DRIVE / KEEP) in CHOOSE ROUTE.

## Proposal

- [x] One state for the popup, from the session: OUT, JOINING (connecting or reconnecting), HOST, GUEST (`TeamStatus.StateOf`,
      pure, tested); the popup shows OUT's host/join row, JOINING's "Connecting to room KQ7M…" and LEAVE (cancel), HOST /
      GUEST's join card, players and LEAVE (`TeamStatus.Sections`).
- [x] A failed JOIN (or HOST) closes the half-open session and its reason shows in the popup (`roomStatus`, out of a room
      and while joining only; hidden in a room, where the rows say it all).
- [x] In a room, one **join card**: the QR code of the join link (dark on white, 4-module quiet zone, ECC M), beside it ROOM,
      the code, the link as text, "Scan with a phone camera to join", COPY CODE and COPY LINK; on a narrow screen the QR above.
      Host and guests both show it.
- [x] COPY LINK copies the **join link**: the page + `?room=CODE`, nothing else (no stage, position, car or settings); the QR
      encodes exactly that string (`ShareLinks.RoomLink`). SHARE is unchanged (stage, spot, settings and `&room=`).
- [x] A `?room=` link without a stage does not ask for the position (the room brings the stage).
- [x] The role sentence becomes a short header over the rows: "PLAYERS · 3 · YOU HOST" / "PLAYERS · 2 · GUEST".
- [x] Short title hint ("Y or Esc closes"), wraps; a short out-of-room text; the code box gets a CODE placeholder.
- [x] One button look in the popup: 12 px, the same padding, ≥ 36 panel px high (≈ 44 device px at a phone's scale); filled
      yellow for the step to take (HOST A ROOM, JOIN), outlined for COPY, red outline for LEAVE ROOM; the red X unchanged.
- [x] QR texture: one RGBA32 texture, one texel per module incl. quiet zone (41×41 for a 33-module code, 6.7 KB), point
      filtered, built when the popup shows a room and freed when it closes, the room is left or the link changes.
- [x] Encoder: own minimal byte-mode encoder (`Core/QrCode.cs`, versions 1–10, ECC L/M/Q/H, mask by the ISO penalty rules), no
      download, no web service. Tests: matrices from segno 1.6.6 (BSD, installed locally) at fixed masks, and a round trip
      through a small decoder in the test (format BCH, Reed–Solomon syndromes, byte-mode payload).
- [x] Tests: QrCodeTests, TeamStatus states/sections, room link, uxml (QR in the join card, the X); renders before/after at
      1280×800, 720×1600, 780×1688 and 1688×780 (`PreviewShots.RunTeam`), the QR in the render decoded by OpenCV; open/close
      the popup 200× and count textures.
- [x] Two bugs from the coordinator's two-browser test (b40dc51), fixed here: (1) LEAVE ROOM left a guest on the host's sky
      (`LeaveRoomSky` ran only from NewSession, and after `Close()` `SkyFromHost` was false): keep the guest's own sky on the
      host's first one (`Net/GuestSky`) and give it back however the room ends; RoomSkyTests. (2) `RallyPeer.destroy()` destroyed
      the peer before forgetting it, so its 'disconnected' handler reconnected it (WebSocket id=null 400 after leaving): forget
      first, ignore events of a replaced or destroyed peer; a node model of peer.jslib (fake Peer whose destroy() fires
      'disconnected'): main 1 reconnect on leave, fixed 0, a real drop in a room still 1.
- [x] Docs: README Rooms + keys, unity/README, Help (Hud.uxml), CHANGES; ARCHITECTURE only if the structure changes.

## Review (2026-12-18)

- Clone `~/rally-bake/work/roomui` (main 7ecdeb7; main moved to e8ecf38 meanwhile with no code changes). The GPU driver is out of
  step with its library (NVML mismatch), so Unity found no fbconfig on :0; renders ran in a nested `Xephyr :77` with Mesa's
  software GLX (`-force-glcore`, `__GLX_VENDOR_LIBRARY_NAME=mesa`).
- Renders `~/rally-bake/work/roomui-shots/`: `team_before_*` (5 states) and `team_after_*` / `team_final_*` (6 states: out,
  joining, host, guest, start, mini) at 1280×800, 720×1600, 780×1688, 1688×780; boxes in `team_*_boxes.txt`. The red X is inside
  the screen in every state and size; popup buttons 36 panel px high (before 27–29). The QR code in all 8 host/guest renders
  decodes with OpenCV to exactly `https://example.github.io/norwayralley/unity/?room=KQ7M` (landscape: from a crop of the card).
- Memory (`RunTeam` leak check, popup opened, refreshed twice and closed 200× per phase): Texture2D 376 → 376 → 376 → 376, 377
  only while open; managed heap 35.3 MB → 37.2 MB after the first 200 (rows without the QR; warm-up) → 37.4 → 37.1 MB with the QR.
- Encoder checks: module-for-module equal to segno 1.6.6 in 117 of 125 cases at fixed masks over L/M/Q/H and versions 1–10 (the
  8 differences are segno choosing another mask on its own: it scores masks before the format bits); every symbol read back by
  OpenCV (20/21; the miss is a v10-M mask-1 symbol OpenCV also fails on when segno makes it).
- peer.jslib: a node model (fake Peer whose destroy() fires 'disconnected'): main reconnects once on LEAVE (host and guest);
  fixed 0; a real drop in a room still reconnects once.
- EditMode full suite in the clone: 1450 total, 1449 passed, 0 failed (1 explicit, skipped).
- Not done here: a live two-browser check of the QR join on real phones (the GPU is down; needs a web build after a reboot).
