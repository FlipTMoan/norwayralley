---
name: build-realistic-car-cabin
description: Make the driver's-seat view of Grand Tour Norway convincing - dashboard, instruments, mirrors, windscreen glass and frost, interior light at dusk and polar night, reflections of the low Norwegian sun - and the interiors seen through roadside windows (kiosks, cafés, homes at night). Use when the cabin view looks flat, props float, glass looks fake, or lit windows at night look empty.
---

# The cabin and the lit window

Start at the driver's eye (`CameraRig` view 3). Pick one frame with a light source, what it lights, a surface touching
another and the world beyond the windscreen. Move the head a little: flat backdrops, floating props and sliding
reflections show at once.

## Build the cabin in this order

1. **Lock a comparison view**: eye position, yaw, pitch, FOV, window size, render scale, HUD state; per car (the
   imported models in `Art/Cars/<name>/` differ in what interior they have).
2. **Fit**: steering wheel, column, dash and A-pillars at the right size; the dash wheel turns with the real steering
   value; the hands (see `build-headlight-troll-ward`) on the rim.
3. **Light**: the low Norwegian sun through the windscreen (long stripes on the dash, `SkyAndTime`), instrument glow at
   dusk, dark cabin in polar night with the road lit only by headlights; no unexplained light sources.
4. **Surfaces then air**: worn edges on the wheel and gear knob, matte dash vs glossy trim, dust on the dash top; then
   glass: a faint reflection of the dash in the windscreen, frost at the edges in winter mornings, rain drops (see
   `build-norwegian-weather`), cracks from damage (`CarDamage` windscreen).
5. **One event in motion**: a gear change, a hard landing shaking the mirror, a speed-camera flash lighting the cabin.

## Windows of the world at night

Homes, kiosks and cafés from `Buildings.cs`/`House.shader`: lit windows varied per house (seeded), a warm interior
colour and a hint of depth (an interior-mapping or parallax trick in the shader — curtains, a lamp, a shelf), never a
flat yellow square; Christmas stars and candle bridges in windows in December are a very Norwegian touch.

## Review

Same fixed view plus a short head move and a drive at night and at low sun; score composition, light, materials and
detail against a real photo of a similar cabin or street; fix the biggest gap first. WebGL 2 and frame time.

## Project rules

Plan first; read `tasks/lessons.md`. Update unity README (cameras), CHANGES. Never `git add -A`. More:
`.claude/skills/README.md#project-rules`.

_Adapted from `build-ultra-realistic-game-interiors` in MengTo/Skills, MIT © 2026 Meng To — see `.claude/skills/LICENSES/`._
