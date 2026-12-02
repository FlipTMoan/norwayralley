# Load check: what did not load, and RETRY (2026-12-02)

User: "it seems not all signs are loaded: make a checklist when loading is done showing any missing bits giving user chance to retry."

Found: a tile's signs are placed against the roads drawn at that moment; a plate within 25 m of a road on a neighbouring
tile whose roads are not drawn yet is dropped ("away from the roads") and never placed again.

- [ ] Root fix: when a tile's roads are drawn, neighbours (within SignPlacement.SearchRadius) with dropped plates place their signs again.
- [ ] TileOverlay keeps SignsPlaced / SignsOffRoad / SignsDone.
- [ ] OverlayFetch.RetryNow(): every service's pause lifted, every lane waiting to ask again asks now.
- [ ] LoadCheck (pure): rows per data type (terrain, OSM roads, OSM features, NVDB surfaces / signs / lights / signals, forest,
      signs drawn) with done / total and a note; tests.
- [ ] HUD panel LOAD CHECK (top left): ✓ / ✗ rows, RETRY (also re-places signs with dropped plates), CLOSE; shown once when the
      start area has loaded (only if something is missing), L toggles it any time.
- [ ] Help, README, CHANGES; EM + PM tests; WebDev build; browser check.
