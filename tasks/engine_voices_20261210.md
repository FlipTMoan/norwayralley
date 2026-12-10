# Engine voices per car (2026-12-10)

Owner: "give the different car models different sounds." Synthesis only (no samples), web constraints kept.

- [x] Read CarAudio, CarSpec, CarSim (Rpm, Boost, Limiter, Misfire), GameController car change, lessons
- [x] `Vehicle/EngineVoice.cs`: pure data per CarKind (layout, firing angles, pulse gains, idle/redline, formants, intake,
      clatter, knock, whine, turbo kind, pops)
- [x] `Vehicle/EngineSynth.cs`: pure bake (4 rpm points x on-load exterior / on-load cabin / off-load loops, seamless,
      RMS-normalised) + turbo whine, blow-off / wastegate flutter, pops; `EngineMix` weights shared by runtime and the
      offline renderer
- [x] `CarAudio`: per-car layers cross-faded by rpm, load and view (camera at the driver's eye = cabin), turbo, lift-off
      events, limiter chop, misfire cut; clips destroyed on car change; bake time logged
- [x] EditMode tests `Tests/EditMode/Vehicle/EngineVoiceTests.cs`
- [x] Offline sweep WAVs (mono harness in scratch) + numpy spectra
- [ ] EditMode suite, dev build, isolated headless Chrome: console, car switching, bake time
- [x] unity/README.md Cars/sound, CHANGES.md

## Review
- EditMode suite 814 passed / 0 failed (815 total); dev build OK, ProjectSettings unchanged.
- Browser (isolated headless Chrome, CDP 9617, port 8617): 9 car switches on the start screen, bake 13-45 ms per car over
  5 frames (longest step 3.6-28 ms), no long task > 50 ms around the switches, no audio errors; driving: the layers'
  playbackRate follows the rpm, the 930's whine rises with boost; 17 looping sources (old cars' freed).
- Recipes as data (EngineVoice), pure bake (EngineSynth) shared with an offline mono harness; zero-phase filters keep the
  rpm layers in phase so a linear cross-fade holds the level (sweep within ±1.7 dB of a smooth trend).
- Open: Type 736 voiced as its Skoda inline-four (CarSpec says Skoda 1000 MB), Ranger as its 3.2 inline-five diesel.
