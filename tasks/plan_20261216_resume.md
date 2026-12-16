# Resume after the phone drops the tab (2026-12-16)

Owner: "Opening other app on phone causes the game to restart from start with reloading everything... make sure to use last cached state."

Cause: mobile browsers discard a backgrounded tab's memory (a 256 MB-4 GB wasm heap is a prime target); on return the page
reloads. Unity has no state outside the heap, so: full engine start, start screen, stage clock and car position lost
(the address bar keeps the stage, never the car's position).

- [x] Pure codec `Gameplay/ResumeSnapshot.cs`: link query with at= (car on the route), address bar, stage clock, penalties,
      damage, guest room code, time stamp, build id. Stale after 30 min, another build, or a clock in the future.
- [x] `GameController.Resume.cs`: save every 3 s while racing or paused (and on the template's `hide` event:
      visibilitychange→hidden / pagehide); cleared on start line, countdown, finish. Never for a located start (GPS privacy)
      or an endless stage (cannot start mid-walk).
- [x] Boot: a fresh snapshot whose address equals the address bar (or an empty bar) becomes the query; after the load the
      flow is paused (start screen, START ENGINE drives on), clock and damage restored, a guest rejoins its room.
- [x] index.html: send `{ev:'hide'}` to Unity on hidden/pagehide. ffb.jslib: drop the redundant beforeunload (bfcache).
- [x] EditMode tests: codec round trip, staleness, address rule. GameFlow.Resume test.
- [x] Docs: Help (Hud.uxml), README, unity/README, CHANGES.md.
- [x] Verify: EditMode 1321/1321; headless Chrome `?drive=`: saved, reload loaded the stage with at= and the clock (paused end screen not reached in slow headless).

## Review
(see the agent report)
