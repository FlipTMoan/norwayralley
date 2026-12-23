# Room server for Grand Tour Norway

_Updated 2026-12-23. Step 3a of the internet plan: runs on this PC and on the home network. **The released game does not use it yet**; it
still opens its rooms through the public PeerJS server. Messages: [PROTOCOL.md](PROTOCOL.md)._

It opens rooms, lets friends in by link or by knocking with a code, and passes the WebRTC handshake on. Driving goes directly between the browsers. About 800 lines of
JavaScript; needs Node 22 or newer and one package (`ws`).

## Run it on this PC

```bash
cd server && npm ci
npm start                      # ws://127.0.0.1:8790/ws, this PC only
```

## Run it for everybody at home

```bash
cd server && npm ci
DATA_DIR=/path/to/map-data npm run lan        # prints the address to open on the phones and PCs; Ctrl+C stops it
```

This also hands out the game itself, from `unity/Build/Web` or `GAME_DIR`, and the map data from `DATA_DIR` (the folder with `manifest.json`). Put both in
`server/.env` to have it shorter. Anybody on the same network can open it while it runs; nothing else on the PC can be reached through it.
A firewall on the PC must let the port (8790) in.

### Limits of a home network without HTTPS

- **The web build must allow plain http.** Unity refuses it by default (`insecureHttpOption: 0` in ProjectSettings), except on localhost. Tested
  2026-12-23: today's build shows its start screen over the LAN, but then loads neither car files nor map data. With "Allow downloads over HTTP: Always
  allowed" in the Player settings it should; that build has not been made yet.
- The game on GitHub Pages (https) cannot use a plain server on the LAN; that is why the server hands out the game.
- The browser gives such a page no WebGPU (the picture uses WebGL 2), no position and no key storage; the friends list of step 5 will be off.
- Without internet: the page still asks a CDN for Leaflet and PeerJS, so the route map is missing, and weather and some road data are not there.
- Browsers hide their LAN address behind a `.local` name. Two devices find each other only when the Wi-Fi passes multicast on; a guest network often does not.

## Settings

All in [.env.example](.env.example): copy it to `server/.env`, or set environment variables (these win). Wrong ones are listed at the start. The code does not
ask where it runs; the ways differ only in settings:

| Way | Settings |
|---|---|
| this PC | none |
| LAN | `--lan`, `DATA_DIR` |
| behind an HTTPS front (home box, rented machine, container service) | `PUBLIC_URL`, `ALLOWED_ORIGINS` (the game's page), `TRUSTED_FRONT`, `HOST=0.0.0.0` in a container, `RELAY=coturn`, `STUN_URLS`, `SAVE_FILE` |

The last way is prepared, not tried: container set, HTTPS front and coturn are step 3b. Without `TRUSTED_FRONT` all players behind a front count as one address and share its limits.

`GET /health` answers `{"ok":true,"v":1,"rooms":2,"players":5,"connections":5}`, and 503 while stopping. Ctrl+C or SIGTERM tells the players "back in a moment";
with `SAVE_FILE` the rooms are there again after the restart.

## What it protects against

| | |
|---|---|
| Guessing codes | 10 tries a minute per address, then waits of 1, 2, 4 ... 60 minutes; a right code only knocks |
| Links | 128 random bits, 24 h, renewable; only a hash is kept |
| Removed guests | place and link are gone, the address is refused for the room. From another address they can only knock |
| Floods | per connection 5 messages/s (120 at once), 8 kB each; per address 20 connections and 5 rooms; 200 rooms, 1000 connections in all |
| Other web pages | only known origins may connect |
| Files | only the two folders; no `..`, hidden files, or links that lead out |
| Privacy | the log has times and events only. Addresses are in memory for the limits, never written |

Known limits: players behind one shared address (a household, some mobile networks) share the limits, and a REMOVE shuts out the whole address for that room. A program that
is not a browser can claim any origin. The limit per address does not stop somebody with thousands of addresses; the host's yes does.

## Tests

`npm test`: about 3 s, ports 8241-8247 and 9471. Rooms, attacks (plan §8), files, settings, and two real Chrome pages that meet and talk directly
(skipped without Chrome). `TEST_HOST=192.168.x.y npm test` runs the Chrome part over the LAN address.

| File | What |
|---|---|
| `index.js` | start, stop |
| `src/config.js` | settings |
| `src/app.js` | HTTP, connections, limits, time |
| `src/messages.js` | the one reader for what players send |
| `src/rooms.js` | rooms |
| `src/limits.js` | addresses, tries |
| `src/relay.js` | relay plug: none, static, coturn |
| `src/files.js` | game and map files |
