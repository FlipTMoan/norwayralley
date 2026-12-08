---
name: build-driving-audio
description: Design and implement the sound of Grand Tour Norway and legacy-js - engine, tyres on asphalt/gravel/snow, wind, water, impacts, cattle grids, tunnel reverb, rain on the roof, speed-camera flash, countdown, moose, ambience of fjord/forest/town - as synthesized or recorded cues with a priority mix that works in the browser. Use for any new sound, a mix problem, mute/volume, or web audio unlock.
---

# Driving audio

Sound confirms what the car is doing and what the road is made of. It is not a wall of noise.

## What exists

- Unity `Vehicle/CarAudio.cs`: port of `legacy-js/src/audio.js`. No audio files: engine (saw + square, low-pass),
  wind, gravel rumble, squeal, wading, thud, splash — each baked once at start-up into a looping `AudioClip` and then
  only pitched and faded, because Unity's web player has **no `OnAudioFilterRead`, no PCM streaming, no runtime
  filters**. The engine pitch follows real rpm. `Started` gates voices until the first user gesture. `M` mutes.
- legacy-js uses Web Audio directly (oscillators, biquads, `setTargetAtTime`).

## Map events to cues

For each event write: name, emitter (car, wheel, world object), material, perspective (cabin or chase), trigger frame,
priority. Norwegian set worth having:

| Event | Cue idea |
|---|---|
| Surface (asphalt / gravel / grass / snow / wet) | rolling bed per surface from the same `surface` the HUD shows; gravel ticks on the arches |
| Cattle grid (ferist), bridge joints, road seams | a short rattle/thump per axle at the crossing, timed from the wheel position |
| Tunnel / avalanche gallery | engine and wind through a reverb/echo baked as a second loop, cross-faded by `TunnelAt` |
| Rain / snow (when weather exists) | roof drum + wiper rhythm in the cabin view, hiss of wet tyres |
| Speed camera flash, red light run, fine | one clear, short cue with a visual twin (`SpeedCameraHud`, red flash) |
| Moose near miss / hit | hooves on asphalt, a heavy thud; never a jump-scare without a visual cue |
| Ambience by place | fjord water lapping and gulls on the coast, wind above the tree line, birds in birch woods in summer, a ferry horn at quays |

## Make it work in the browser

- Synthesize or record short takes; several variants per cue, alternated; trim leading silence to the transient.
  Recorded material only with a redistributable licence (CC0/CC BY) noted next to the file and in README Credits.
- Fire on the simulation crossing (previous → current sim time) so a dropped frame still plays the hit; dedupe per
  event instance; cancel queued hits when interrupted.
- Bounded voice count, priority (warnings and impacts above ambience), shared buses for effects / ambience / music.
- Unlock on the first gesture; mute, tab hide/show and pause (Help overlay sets time scale 0 and pauses sound) must
  not replay old events.

## Verify

Loop one action against its waveform onset. Then drive a real stage with everything on at normal volume: can you hear
the surface change, the cattle grid, the camera flash? With music off and on. Mute, background, resume, open Help.
Check WebGL memory after a long session. The JS and Unity cue names should match where both exist.

## Project rules

Plan in `tasks/`; read `tasks/lessons.md`. Update README/unity README controls (M), Help, CHANGES. Never `git add -A`.
More: `.claude/skills/README.md#project-rules`.

_Adapted from `build-game-audio-feedback` and `author-game-foley` in MengTo/Skills, MIT © 2026 Meng To — see
`.claude/skills/LICENSES/`._
