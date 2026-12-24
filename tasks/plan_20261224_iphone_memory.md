# iPhone memory and the freeze at the start — 2026-12-24

Owner's iPhone: 414×896 @2, iOS 18.0.1, Chrome for iOS (WKWebView), WebGL 2: an XR or 11 with 3–4 GB. "It freezes at start".

## What was found
- [x] **Each growth of the wasm memory can cost the whole memory again.** WebKit grows it in place only where it could reserve 4 GB of addresses ("fast memory"); else
  `Memory::grow` makes a new block, copies, frees (WasmMemory.cpp, MemoryMode::BoundsChecking). Test page in WebKitGTK 2.52 with fast memory off: growing 256 → 768 MB
  in 32 MB steps peaked at 1721 MB and each step took 0.5–1.4 s; one growth at the start: 987 MB. The game grew 21 times. Live build 6ba9ca0 at the Oslo start, same
  setting: 3264 MB at the peak for a heap of 935 MB. Whether an iPhone XR runs in that mode is **not proven** (its address space is small, so likely);
  the start diagnostics now time every growth.
- [x] One frame of the ribbon step made 48 km of kerbs (0.8–1.1 s and ~130 MB of garbage), one of the bridge step 3.4 s (barrier points and portal walls each
  against all 16 000 road samples of the tile). Four times slower on a phone.
- [x] The map answers of the four start tiles were rebuilt in a few frames: +300 MB managed heap in 2 s, for good.
- [x] Buffers sized for 96 tiles where a phone holds 9–16: tree instances 49 MB, tree index 14 MB.
- [x] Drawn-only meshes kept a copy in the heap (tunnels, tracks, bridges, lights, signals, signs), sign pages 21 MB each.
- [x] The managed heap grows by a third of its size whenever a frame finds no room (Boehm, GC_free_space_divisor 3): 4 MB asked, 326 → 438 MB. Set to 16 in
  NEAR; alone it did nothing while single arrays of 29 MB were asked for (the ribbon's scratch vertices, doubled).

## Measurements
Chrome on the PC at 414×726, dpr 2, as an iPhone, WebGL 2, NEAR; the heap is what the game really used (sbrk), not what was reserved.

| Oslo start | heap top | managed, reserved | native, used / reserved | GPU peak (counted) | longest frame after START |
|---|---|---|---|---|---|
| live 6ba9ca0 | 1092 MB | 586 MB | 363 / 438 MB | 553 MB | 2.2–3.4 s |
| + decode in pieces, tile buffers, meshes without a copy | 916 | 442 | 339 / 438 | | 3.9 s (first picture) |
| + kerbs, tunnels, barriers in steps, small heap steps | 811 | 432 | 240 / 342 | | none over 1 s |
| + Unity's own allocator, terrain arrays of 48 + 16 tiles | 685 | 421 | 195 / 218 | 449 MB | none over 1 s |
| + first hidden pictures a layer each | 688–798 (9 runs) | 424–533 | 196 / 219 | 455–476 MB | none over 1 s |
| + a collection after every 16 MB instead of 32 (final) | 640–693 (6 runs) | 374–427 | 196 / 219 | | one of 1.3 s in 6 runs, on a busy machine |

One run says little: the same build gave 688 and 798 MB. On a busy machine (load 25–70), turn about with 149810a, the build before this work: that one 1000, 1049, 1125 MB,
engine started after 50–53 s, eight or nine frames over 1 s in each start (longest 3.1–3.3 s); final, six runs, 640–693 MB, 50–54 s. Collecting after 8 MB: 655–706 MB, 53–57 s.

Same build: country road (58.9105, 6.0772) 299 MB, Atlanterhavsvegen 326 MB (live: 516 MB). Start screen about 120 MB (188).
The peak is at the end of the Oslo load, not in the page's start. A 60 s drive from there (70 km/h) adds next to nothing: managed 445 MB, native 219 MB, longest
frame 215 ms.

Processor slowed ×4, Oslo: longest frame after START 7.8 s (live), none over 1 s (final); before START, while the engine itself starts, 2.9 s (live 4.7 s; Unity's own start).
WebKitGTK 2.52 with fast memory off, Oslo: one growth of 0.2–0.6 s; web process at most 2301 MB at a heap of 651 MB (live 3264 MB, stalls to 10.7 s); longest
frame after START 1.7 s. About 0.45 GB of that process is the browser's own for the 51 MB of wasm and JS, before any world is loaded.

## Review
- Unity's allocator (ProjectSettings/MemorySettings.asset, WebGL) holds for desktops too: the default one reserves 32–64 MB at a time. Desktop FULL at Oslo,
  one or two runs a side on a busy machine: 341 MB reserved against 470, frame times inside the noise (131–179 ms before, 149 ms after). Worth a look at the next bench.
- `GC.Collect()` inside a frame does nothing in the web player: Boehm runs between frames only. The older note that a full collection frees nothing measured that.
- An iPhone was not at hand. What to ask for: COPY after a freeze. GAME MEMORY tells the use, the growths and their time; STALL lines the long frames.
- Left: 420 MB managed heap at Oslo with 150–180 MB reachable; the rest is garbage and holes from the load. The next step would be fewer short-lived arrays in the
  overlay build.
