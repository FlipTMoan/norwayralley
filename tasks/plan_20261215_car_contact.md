# Car contact in friends rooms (2026-12-15)

Owner: "make sure the cars are not on top of each other at start. Also when crashing cars should accumulate damages. Also it
should not be possible to drive through other car, just crash, and push cars around. In learning mode, no damages, just pushing about..."

## Interpretation (recorded)
- The room already hands out grid slots (host = 0, guests in join order, a rejoin keeps its slot) and `OnSlot` placed the car once,
  but every RESTART / countdown / free-drive start went through `ResetToStart`, which put the car back on the bare start pose: all
  cars on top of each other. Fix: one grid rule (`Net/StartGrid`) applied in `ResetToStart` and `OnSlot`, relative to the start (or
  the link's at=) pose, following the road graph backwards, inside the lanes (2-wide staggered on a two-lane road, single file on a
  one-lane road). RECOVER moves back along the road if the spot is taken by another car.
- "Solid" remote cars: the car physics is our own sim with PhysX queries for walls (kinematic body). Putting ghosts on a PhysX layer
  would need a new layer / collision matrix entry (ProjectSettings, not allowed) and would treat a car like a wall (no pushing). So the
  remote car is a pure-C# oriented box (`Net/CarContact`, 2D SAT) at the drawn, interpolated ghost pose with the ghost's velocity
  (speed along its yaw): what you see is what you hit.
- Authority: each client owns its own car. On overlap the own car is pushed out by its mass share of the depth every frame (both
  clients do it, so pushing a car moves it on its owner's screen). At the start of a contact (per peer, 0.3 s cooldown) the own car
  takes the impulse of a 1-D inelastic-ish collision (restitution 0.3) along the contact normal, clamped (dv ≤ 12 m/s), plus damage
  (CarDamage.Apply at the closing speed with the reduced mass; front/side/rear from the local normal). It sends `bump`
  {to, nx, nz, v, j, m} on the state channel (unreliable: a stale bump is worse than a lost one). The other car's owner applies the
  equal-and-opposite impulse and its own damage — unless it already started that contact itself (dedupe: one impact per contact per car).
- Learner: impulse and push-out yes, damage no (CarController.Unhurt); no time penalty for contact (none exists).
- Lag: the ghost is drawn ~120 ms + network behind; the owner applies the bump when it arrives (the victim's authority), so a hit
  is never missed; continuous pushing works from each owner's own overlap test. Bumps older than the cooldown are just a nudge.
- Old clients: the JS client and older Unity builds ignore unknown `t`; the host relays `bump` only to its `to`.
- Validation: finite numbers, |n| normalised, v in [0, 60] m/s, j ≤ 30 000 N·s, mass 300–4000 kg, one bump per peer per 0.2 s.

## Steps
- [x] Net/StartGrid.cs (slot → back/side for a half width), Net/CarContact.cs (OBB overlap, impulse, contact book, bump codec)
- [x] Session: SendBump, Bump event, host relay to `to`, rate limit
- [x] GameController.CarContact.cs: grid in ResetToStart/OnSlot, contact per frame, RECOVER clear of cars
- [x] CarController.ApplyCarHit (impulse + damage, learner no damage)
- [x] EditMode tests; docs (Hud.uxml help, unity/README, CHANGES, ARCHITECTURE, todo)
