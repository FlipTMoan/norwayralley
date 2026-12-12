# Plan 2026-12-11 — a struck animal splats blood and dies on the ground

Owner: "If an animal is hit (muskox, moose, raindeer etc) it should splat blood and die on the ground."
(The game has moose and muskox only; no reindeer kind exists yet.)

## Today (before)
- `CrossingActor` disc test → `ActorState.Hit`, stands 1.5 s, then flees (bounds/gallops off). Retired 80 m behind.
- `GameController.OnActorHit`: GameFlow penalty, `car.ApplyExternalHit` (damage only, no speed loss, no Collided event,
  so **no thud plays** for an animal), HUD text.
- Latent bug: `AnimalView` sets `localPosition` = world-frame `Actor.Pos` under `world.Root`, which TileWorld moves by
  −delta on every FloatingOrigin rebase while the sim also shifts `Pos` → an animal alive across a rebase drawn 2 km off.

## Build
- [x] Sim: `KillSpeed` 15 km/h. Above → `ActorState.Dead`: thrown along the car's travel, deflected to the struck side,
      speed = v·M/(M+m) (car 1300 kg, capped), a short hop, slides to rest (μ 0.9), spins a little; falls onto the side
      away from the blow over 0.7 s (`FallPhase`, `FallSide`), `Resting` at the end. Below → stagger (pushed ~0.5 m) and flee.
- [x] Dead body obstacle: at rest a disc; the car entering it above 2 m/s raises one `Bump` per entry (re-armed when it
      leaves) → gameplay: springs kick + 12 % speed loss + light damage + thud, no time penalty.
- [x] Herd scatter: on a fatal hit every live animal within 60 m bolts/gallops directly away.
- [x] Manager: `ActorHit.Fatal/Actor`, `Bump` event, dead kept until 1500 m behind (or restart), car velocity passed.
- [x] Gait/rig: `AnimalPose.Roll`; dead pose (on its side, legs limp, head to the ground), lift from FK and the body side.
- [x] View: world position (rebase fix), dead lies flat on the slope (ground normal), no head tracking when dead.
- [x] VFX `Actors/AnimalBlood`: dark red droplet burst + mist puff at the impact (exhaust Smoke material instance), ground
      stains (Rally/RoadMark vertex-colour disc, irregular rim) at the impact and a pool growing under the body; fade 2–6 min;
      cap 12; cleared on restart; burst cleared on rebase.
- [x] Audio: `CarAudio.Impact(speed, wet)`: the existing thud + a baked short wet slap.
- [x] Debug links `&moose` / `&muskox`: animals standing in the road from 250 m (muskox bull + grazing herd).
- [x] EditMode tests; full suite in the lock; dev build; headless Chrome shots (asphalt, snow, muskox).
- [x] Docs: unity/README-world.md (actors), CHANGES.md, Help only if needed.

## Sync
Actors are local per client from the seeded plans; hits/deaths are local (ghosts never touch actors). A death is a
local visual: a friend's copy of the same animal stays alive unless they hit it too. Nothing is sent.

## Review
- Done as planned. Throw constants tuned to MaxThrow 14 m/s, hop 0.4 m, friction 1 g (moose ~13 m at 60 km/h, 18 m at
  100). Dead head angle 0.3 rad so the head rests on the ground (0.55 left it under).
- Full EditMode suite 874/874. Editor previews of the dead pose (moose, muskox). Browser (dev build, headless Chrome,
  E6 Hjerkinn): moose at 108 km/h in summer thrown 17.7 m, lying on its side in the verge with the stain on the road;
  muskox at 50 km/h in February thrown 11.1 m onto the snowy shoulder, the herd galloping off across the snow.
- Not done: blood spots on the car (needs a second channel in the car body's damage mask / CarBody.shader); the car loses no
  speed on the first hit (it never did, although the docs said so).
- Browser bump over the body not driven (the damaged car pulls off the road); covered by EditMode tests.
- Follow-up (owner via coordinator): the hit slows the car (CarSim.ApplyAnimalHit, inelastic M/(M+m), nudge 15 % of it)
  and damages the front by speed and mass without ever wrecking it (CarDamage.ApplyAnimal, engine ≤ 0.9);
  tests Tests/EditMode/Vehicle/AnimalHitTests.cs.
