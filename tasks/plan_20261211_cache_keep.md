# Plan 2026-12-11 — the local cache stays on the machine

Owner: "Make sure cached data stay put on local machine, and are not removed unless versioning requires it or user asks for it".

## Before
- `GeoCache` evicted least-recently-used entries past its budget (32 GB, lowered by `BudgetFor` to keep 10 % of the disk /
  quota free, re-measured every 5 min and 256 MB), pins of saved routes skipped. `SetBudget` and `RefreshBudget` evicted too.
- `navigator.storage.persist()` was already asked when the first stage's sources were made (all browsers, Firefox's prompt
  included) and again at the first saved route; `RequestPersistence` kept one callback (a second call replaced the first).
- idb.jslib's put answered on the request's success, so a commit aborted by `QuotaExceededError` counted as stored.
- CLEAR (start-screen footer) cleared at once; no SETTINGS entry.

## Steps
- [x] `GeoCache`: no eviction; `Budget` is the write limit; `Full` (limit reached or `CacheFullException`), log once, skip
      writes, no retry loop; re-measure clears it (after a refusal only ≥ 5 min later with room). `Sweep`, `ClearUnpinned`.
- [x] Backends: `DeleteMany`; `CacheFullException` (IdbBackend result 2, FileBackend ENOSPC, MemoryBackend test quota).
- [x] idb.jslib: put waits for the transaction's end and reports quota; `RallyIdbDeleteMany`; persist with `persisted()`
      first and Firefox not asked at the session start.
- [x] `CacheVersions` (roads version, weather hours) + `BundleSource.StaleRule/IsStale` (folder stamps); sweep once a session
      30 s after the first stage, routes with swept pins download again.
- [x] UI: footer CLEAR pressed twice; SETTINGS → LOCAL CACHE (KEEP MY ROUTES / ALL, pressed twice, size + persistence);
      debug window `cache` line; MY ROUTES note unchanged. Help text.
- [x] Tests: `CacheKeepTests`; eviction tests rewritten.
- [x] Docs: README, unity/README (Local cache section), README-world, ARCHITECTURE, CHANGES.
- [x] EditMode suite in the Unity lock (965: 962 pass; my fixture bug fixed, filtered rerun queued; 2 CulvertTests are another agent's); dev build; headless Chrome check.

## Review
- Full EditMode suite (12:56–13:19 UTC): 962/965. Failures: `CacheKeepTests.AQuotaExceeded…` (test fixture used zero "dem"
  values, which `Intact` drops; switched to "data", filtered rerun `scratchpad/cachekeep/job2.sh` queued on the lock) and two
  `CulvertTests` (World, not touched here). All other cache, budget, pin and saved-route tests pass.
- Dev build (BuildDevFromMenu → Build/WebDev, copied to scratchpad) in isolated headless Chrome, Pages layout: first load
  102 entries / 13 MB; reload: entries kept and grown to 194, 115 cache hits; the sweep removed exactly the 2 planted
  old-version keys (`osmroads1:`, a bundle `?v=OLDSTAMP`) and kept the planted `overpass2:`; SETTINGS → CLEAR ALL CACHE (UP,
  Enter = "PRESS AGAIN: CLEAR ALL", Enter) left 0 entries. `persisted()` false (headless Chrome refuses; logged
  "persistent storage not granted", shown on the cache line).

## Follow-up (coordinator, 2026-12-11)
- [x] legacy-js `cache.js`: no eviction (backends have no per-key delete), full state (limit or QuotaExceededError, put
      answered at the commit), only CLEAR deletes; start-screen line says "kept until you CLEAR" / FULL. `npm test`: 159 pass.
- [x] Saved-route download while full: `PinningCache.NotStored` → status `notstored`, row "NOT STORED: CACHE FULL";
      retried when the cache has room (`RetryPartialRoutes`, after CLEAR CACHE, KEEP MY ROUTES). Test
      `ADownloadWhileTheCacheIsFullSaysNotStoredInsteadOfDone`.
- [x] Filtered EditMode rerun (CacheKeep, GeoCache, CacheBudget, SavedRoutes) in the Unity lock, 16:12 UTC: 37/37 pass.
