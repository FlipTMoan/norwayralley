# iPhone memory and the freeze at the start — 2026-12-24

Owner's iPhone: 414×896 @2, iOS 18.0.1, Chrome for iOS (WKWebView), WebGL 2: an XR or 11 with 3–4 GB. "It freezes at start".

## What was found
- [x] **Each growth of the wasm memory can cost the whole memory again.** WebKit grows it in place only where it could reserve 4 GB of addresses ("fast memory"); else
  `Memory::grow` makes a new block, copies, frees (WasmMemory.cpp, MemoryMode::BoundsChecking). Test page in WebKitGTK 2.52 with fast memory off: growing 256 → 768 MB
  in 32 MB steps peaked at 1721 MB and each step took 0.5–1.4 s; one growth at the start: 987 MB. The game grew ~25 times. Live build 6ba9ca0 at the Oslo start, same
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
(see the table in the review below)
