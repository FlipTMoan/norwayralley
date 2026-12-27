# Unpacking in the background, then tighter packing (2026-12-26)

Owner: "Do 1. Threaded unpacking, and 2. The more expensive unpacking when done w 1."

Measured in a 98 s drive over Fetsund bru (build 95afecba, a busy PC, logged frames only), on the thread that draws: generated detail of the coarse ground 3.9 s (worst frame 126 ms),
its 20 m surface 0.7 s, NVDB objects 0.43 s, layers decoded 0.21 s, OSM 0.43 s: about 5.5 s in all.

## Step 1: a Web Worker (`WebGLTemplates/Rally/lib/unpack.js`)
C# has no threads in the web build and GitHub Pages cannot send the headers shared memory needs, so: a plain worker in JavaScript, bytes in, heights out, buffers handed over (no copies between the threads).
- [ ] coarse terrain tiles: GTDM cells unpacked and kept there, surface + detail; the same floats as `BundleDem`, bit for bit
- [ ] fine 1 m tiles: `AdaptiveGround` + `FineBlock.Fill`, bit for bit
- [ ] GTND layers: inflated there, the objects still built in C#
- [ ] falls back to the C# code by itself (no worker, an error, no answer in 10 s); `&worker=0` turns it off, to compare
- [ ] the log says that it works: jobs, milliseconds, fallbacks
- [ ] tests: node against the C# results on real cells (bits equal); the C# side with a made-up worker (answers late, wrong, never)
- [ ] measured: worst frames and streaming time with and without, quiet PC and phone size

## Step 2: tighter packing, unpacked in the worker
- [ ] GTDM version 3: the same heights, context coder (estimate −13 %, about 30 MB)
- [ ] GTND version 3: coordinates with a context coder, the fourth corner of a house from the other three (estimate −8 to −15 %, 35–50 MB)
- [ ] the old game must keep working on the site while pages are open: new files are only used by a game that reads them (order of publishing, `format` in the manifest)
- [ ] C# reads version 3 as well (fallback, tests); every cell decoded and compared with today's before anything is published
- [ ] site size before and after

Nothing is published without the owner's yes.
