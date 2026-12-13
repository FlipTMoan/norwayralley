# Plan: photos and postcards (2026-12-13)

Owner (2026-12-13): "there should be a plan where there is possibilities for taking photos, sending post cards etc."

Status: **draft for the owner** — nothing built. The open questions in §8 decide the scope before any code.

Skills to name in briefs: `build-roadtrip-collectibles` (album, stamps, safe saves), `design-driving-hud` (photo mode UI,
postcard layout), `tune-driving-cameras` (the free photo camera), `build-mobile-driving` (phone share sheet, memory),
`test-driving-game`, `keep-game-changelog`.

---

## 1. What the player gets

1. **PHOTO MODE**: pause the drive, move a free camera around the car, hide the HUD, frame the shot, take the photo.
2. **Save / share a photo**: download it as a JPEG, or on a phone hand it to the system share sheet (Messages, WhatsApp,
   mail, Photos).
3. **POSTCARD**: turn a photo into a Norwegian-style postcard: "Hilsen fra Geiranger" on the front; on the back the place,
   date, weather, a small map, a stamp and a short message the player types. Share it as an image, and add a **link that
   opens the game at that exact spot** in the same setup (car, time, weather), so the friend can drive there.
4. **ALBUM**: the photos and postcards are kept on this device. A screen from the start screen lists them by date and
   place, with a map of where each one was taken. Later the road-trip stamps join it (viewpoints, towns, ferries).

Nothing goes to a server. The game is a static GitHub Pages site, so "sending" always means that the player's own device
sends it: the share sheet, a download, or a copied link. We never upload images and never email anyone.

## 2. What already exists to build on

| Piece | Where | Use |
|---|---|---|
| Share links with `&at=LAT,LON,HEADING` + car, tyres, time, weather, camera | `Core/ShareLinks`, `Gameplay/GameController.Share.cs` | the postcard's "drive here" link |
| Clipboard, localStorage, page URL | `Plugins/WebGL/dom.jslib`, `Geo/Dom/BrowserDom.cs` | copy link, settings |
| IndexedDB store `rally-cache` | `Plugins/WebGL/idb.jslib` | a separate `rally-album` store for images (too big for localStorage) |
| Pause under overlays | `HudController.UpdatePause` | photo mode pauses like Help / SETTINGS |
| Camera rig: chase / seat / overhead, mouse look, house and terrain clearance | `Presentation/CameraRig` | the free photo camera starts from the current view |
| Place names (Kartverket stedsnavn in the bundle), sun, weather, season, road surface | world / sky code | text on the postcard back |
| Editor capture (`PreviewShots`) | `Editor/PreviewShots.cs` | reference only: the runtime path is new |

## 3. Design

### 3.1 Photo mode

- Opened with a **camera button** on the HUD (touch and mouse) and a key. Proposal: **V**; free keys are V X Y U I J Z.
  On a gamepad: proposal **Y**. The game pauses, like SETTINGS.
- Free camera: orbit around the car, then move up to ~30 m away, but not under the ground, not inside houses and not through
  tunnel walls (the same clearance the chase camera uses). Roll ±15°, field of view 20–90°.
  - Touch: one finger orbits, two fingers pinch to zoom and drag to move.
  - Desktop: mouse plus WASD/QE; the mouse wheel zooms.
- Toggles: HUD off (default in photo mode), car shown or hidden, the driver's-seat view.
- Optional, phase 3: depth of field, a small set of looks (natural, warm evening, black and white, the retro PS1 look if
  `style-retro-norway-look` lands). No time-of-day change here: TIME in SETTINGS already does that.
- **TAKE PHOTO**: render the camera once into a RenderTexture at up to 2× the screen. Cap the long side at 2560 px on desktop
  and 1920 px on phones, inside the WebGL memory budget. Read it back, encode it as JPEG (quality ~0.9) in the browser
  (canvas `toBlob`), and keep the Blob in JS, so the large image never sits in the wasm heap longer than one frame.
- A strip under the shot: SAVE (download), SHARE (phones: share sheet), POSTCARD, KEEP IN ALBUM, BACK.

### 3.2 Delivering an image (one jslib, `photo.jslib`)

| Platform | SHARE | SAVE |
|---|---|---|
| Android Chrome, iOS Safari 15+ | `navigator.share({ files: [jpeg], text, url })` opens the system sheet | `<a download>`; on iOS the share sheet's "Save Image" |
| Desktop Chrome / Edge / Firefox | when `navigator.canShare({files})` is true, else hidden | `<a download>` |
| Any | COPY LINK: the spot link only (an image cannot travel in a link) | — |

- All of these need a user gesture. As with tilt steering's iOS permission, Unity handles the tap one frame late, so the page
  arms a capture listener and does the share on that same tap (the pattern in `tilt.jslib`).
- File names: `grand-tour-norway_<place>_<yyyy-mm-dd_hhmm>.jpg`.

### 3.3 Postcard

- **Front:** the photo, a white border and a big hand-lettered greeting:
  - "Hilsen fra <place>" by default;
  - a choice of three greetings, Norwegian or English;
  - the player can type their own (≤ 40 characters).
- **Place name:** the nearest named place from the bundle's stedsnavn. Order: tourist-route viewpoint, then village or town,
  then mountain, lake or fjord, then the municipality.
- **Back (second image, or one image with front and back side by side, see §8):**
  - message lines (≤ 300 characters, typed by the player);
  - place, county, date and time, weather and temperature (MET when LIVE), the car;
  - a small map with a dot (the CHOOSE ROUTE map style, drawn in a canvas from the outline already in
    `norway-outline.json`; no map tiles fetched for this);
  - a stamp and a postmark with the date. The stamp's design is original: no copies of real Posten stamps;
  - a QR code and short text for the "drive here" link;
  - a tiny credit line: "© Kartverket, OpenStreetMap contributors, NIBIO" (the scene is built from CC BY data).
- **Rendering:** composed in the browser on a 2D canvas (fonts plus the photo Blob). Pure layout, so no Unity UI is
  needed for the card itself, and the result is the JPEG that is shared.
- **Link back:** the existing share link with `&at=` and an optional `&card=<id>`, where the id is a short random id only
  meaningful on the sender's device. The friend's game opens at the spot. Proposal, phase 3: a `&from=<name ≤ 20 chars>`
  so the friend's start screen says "<name> sent you a postcard from Geiranger". It is text only, escaped, never HTML.
- **Collectible tie-in (phase 4):** a postcard taken at a National Tourist Route viewpoint earns that viewpoint's stamp in
  the album (`build-roadtrip-collectibles` rules: one id per viewpoint, atomic award).

### 3.4 Album

- IndexedDB store `rally-album`.
  - Each entry: id, kind (photo / postcard), date, place, lat/lon, heading, setup (the share-link state), the JPEG Blob and a
    320 px thumbnail.
  - Versioned (`v: 1`).
- A cap of ~200 entries or ~300 MB. Over the cap, the album says so and stops keeping: nothing is deleted on its own,
  the same as the map cache.
- Screen from the start screen, ALBUM:
  - a grid of thumbnails, newest first, filtered by kind and county;
  - a map with dots;
  - a click opens an entry with SHARE / SAVE / DRIVE HERE / DELETE (YES / NO in place, no browser dialogs);
  - Esc or the red X closes it, as does a click outside (the SETTINGS pattern).
- CLEAR ALL CACHE in SETTINGS does **not** clear the album. It gets its own DELETE ALL PHOTOS, pressed twice.

## 4. Phases

| Phase | Content | Size |
|---|---|---|
| 0 | Owner answers §8; capture spike: RenderTexture → JPEG Blob on WebGL 2 and WebGPU, heap cost measured at 2560 px | small |
| 1 | PHOTO MODE (pause, free camera with clearance, HUD off) + TAKE PHOTO + SAVE / SHARE / COPY LINK | medium |
| 2 | POSTCARD (front, back, greeting and message, map dot, stamp, QR link, credit line) | medium |
| 3 | ALBUM screen + IndexedDB store; `&from=` greeting on the friend's start screen; looks / depth of field | medium |
| 4 | Collectible stamps for viewpoints and towns tied to postcards; friends room: send a postcard to the room (the image stays local, the room gets place + link) | later |

## 5. Code layout (proposal)

- `Core/PostcardText.cs`: pure; it picks the place name, greeting and back lines from place, date, weather and car.
  EditMode tests.
- `Core/AlbumEntry.cs`: the record and its JSON (versioned). Tests.
- `Presentation/PhotoCamera.cs`: the free camera, reusing CameraRig's clearance queries.
- `Gameplay/GameController.Photo.cs`: the mode, capture, wiring to the HUD.
- `Plugins/WebGL/photo.jslib` + `Vehicle/BrowserPhoto.cs`, or `Geo/Dom`: JPEG encode, share, download, the postcard canvas,
  the album IndexedDB.
- `Hud.uxml` / `Hud.uss`: the camera button, photo strip, postcard editor, album screen.
- Docs: Help (photo key, postcard, album), unity/README (controls, links `&card=` `&from=`), CHANGES, ARCHITECTURE (a
  mermaid flow: camera → RenderTexture → JPEG Blob → share / album).

## 6. Risks

- **Memory:** a 2560 px read-back is ~26 MB RGBA for one frame. Phones use 1920 px; the Blob lives in JS, not the heap.
  Measure in phase 0.
- **iOS:** the share must happen inside the tap (the gesture rule). Without file sharing, fall back to opening the JPEG in a
  new tab, where the player long-presses to save it.
- **WebGPU vs WebGL 2:** the read-back path differs; test both (iPhone and iPad now default to WebGL 2).
- **Fonts on the card:** a hand-lettered display font must have a licence that allows embedding (OFL). Record it in README
  Credits.
- **Privacy:** a postcard carries a location by design, but only where the player chose to take it, and nothing is sent by
  us. `&from=` is the only personal text in the link, typed by the player, and optional.

## 7. Verification

- EditMode: place-name choice (viewpoint over village over municipality), greeting and back text, album record round-trip and
  version, the cap.
- Browser (headless, desktop + phone portrait / landscape): photo mode opens and pauses, the camera does not enter the ground
  or a house, the JPEG has the right size and is not black on WebGL 2 or WebGPU, SAVE downloads, the postcard image matches
  its layout, the link opens the game at the spot.
- Real phones: the Android share sheet and the iPhone share sheet ("Save Image", Messages).
- Heap before and after 20 photos: no growth beyond the album thumbnails.

## 8. Questions for the owner

1. **Photo mode scope:** free camera around the car, or just "take a photo of the current view" first (much smaller)?
2. **Postcard shape:** one image with the front only and the text on it, or front and back side by side (more like a real
   card)?
3. **Language:** Norwegian greetings ("Hilsen fra …"), English, or the player picks?
4. **Link back:** should a postcard include the "drive here" link and QR code, and the optional sender name (`&from=`)?
5. **Album:** wanted in the first round, or photos only shared and not kept?
6. **Stamps / collectibles:** tie postcards to viewpoint stamps now, or keep that for the road-trip round?
7. **Key:** V for photo mode (gamepad Y), or another?

## 9. Owner decisions (2026-12-13)

1. Photo mode: **free camera** around the car (orbit, up to ~30 m, clearance from ground and houses), HUD hidden.
2. Postcard: **front and back** side by side in one image.
3. Greeting: **Norwegian** ("Hilsen fra <place>"), the player may type their own.
4. Link back: **"drive here" link + QR code + optional sender name** (`&from=`, ≤ 20 characters, text only).
5. Album: **in the first round** (IndexedDB `rally-album`).
6. Viewpoint stamps: **later**, with the road-trip / collectibles round; the postcard stamp is decoration for now.
7. Key: **V**, gamepad **Y**, plus a camera button on the HUD.
8. Timing: **after the road body round** (roads on a raised road body first, then photos and postcards, traffic after).

So the first round is phases 0–3 (§4), with the album moved into it; phase 4 waits for the collectibles round.
9. Email (owner: "Postcards should open email on users phone"): a web page cannot attach an image to a `mailto:` email,
   so **EMAIL POSTCARD opens the phone's share sheet with the postcard JPEG attached** (`navigator.share({ files, title,
   text })`); the player taps Mail or Gmail once and gets an email with the picture, the subject "Hilsen fra <place>" and
   the message plus the drive-here link in the text. On a desktop without file sharing it downloads the JPEG and opens a
   `mailto:` with the subject, message and link, and the status line says to attach the downloaded postcard.
