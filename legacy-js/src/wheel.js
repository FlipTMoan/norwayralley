// Steering wheels and gamepads through the browser Gamepad API (Logitech G923 and alike).
//
// A pad the browser maps as "standard" (an Xbox-type controller, the Xbox/PC G923) is read by its standard
// layout: left stick x, right trigger gas, left trigger brake. A wheel the browser does not map (the PlayStation/PC
// G923, G29, ...) has its axes in an order that differs between browsers and systems; only axis 0 is always the
// wheel. Its pedals are learnt once: the game asks for GAS, then BRAKE, notes which axis moved and which way, and
// keeps that per device id (localStorage). P learns them again. The Unity game has the same logic
// (Rally.Vehicle.WheelInput); keep the two alike.

export const WHEEL_STORAGE_PREFIX = 'rally.wheel.';
/** Wheel turn (as a fraction of the axis) that gives full steering: 0.4 ≈ 180° of a 900° wheel. */
export const WHEEL_FULL_LOCK = 0.4;
const TRAVEL = 1.2;     // of the axis' 2.0 range a pedal must move from rest to count as floored while learning
const RELEASED = 0.2;  // pedal value under which the GAS counts as let go between the two steps

/** Wheel buttons (Logitech order on Windows and Linux): 0 cross/A, 1 square/X, 2 circle/B, 3 triangle/Y, 4 right paddle, 5 left paddle. */
export const WHEEL_BUTTONS = { handbrake: [0, 1], jump: [3], shiftUp: [4], shiftDown: [5] };

const clamp = (v, lo, hi) => Math.min(hi, Math.max(lo, v));
const pressed = (b) => !!b && (typeof b === 'object' ? b.pressed || b.value > 0.5 : b > 0.5);
const value = (b) => (!b ? 0 : typeof b === 'object' ? b.value : b);

/** A pedal from its learnt axis: 0 released … 1 floored. An axis still at exactly 0 has not been touched yet
 * (Chrome reports untouched pedals as 0, the middle of their range) and counts as released. */
export function pedalValue(axes, pedal, woken) {
  if (!pedal) return 0;
  const v = axes[pedal.axis];
  if (v === undefined || (!woken[pedal.axis] && v === 0)) return 0;
  return clamp((1 + v * pedal.dir) / 2, 0, 1);
}

/**
 * The input state for one device. storage: { getItem, setItem } (localStorage, or a stub in tests).
 * update(pad) takes a Gamepad (or a plain { id, mapping, axes, buttons }) and returns
 * { steer, throttle, brake, handbrake, jump, shiftUp, shiftDown, prompt }; steer is +1 right, prompt a message
 * while pedals are being learnt ('' otherwise). Edges (jump, shifts) are true for one update per press.
 */
export function createWheel(storage) {
  let id = null, cal = null, learn = null, woken = [], held = {};
  const load = (padId) => {
    id = padId; woken = []; held = {}; learn = null;
    try { cal = JSON.parse(storage.getItem(WHEEL_STORAGE_PREFIX + padId) || 'null'); } catch { cal = null; }
  };
  const edge = (name, isDown) => { const was = held[name]; held[name] = isDown; return isDown && !was; };

  function relearn() { cal = null; learn = null; }

  function update(pad) {
    const out = { steer: 0, throttle: 0, brake: 0, handbrake: false, jump: false, shiftUp: false, shiftDown: false, prompt: '' };
    if (!pad) return out;
    if (pad.id !== id) load(pad.id);
    const axes = pad.axes || [], buttons = pad.buttons || [];
    if (pad.mapping === 'standard') {
      const sx = axes[0] || 0;
      out.steer = Math.abs(sx) > 0.1 ? sx : 0;
      out.throttle = value(buttons[7]);
      out.brake = value(buttons[6]);
      out.handbrake = pressed(buttons[1]);
      out.jump = edge('jump', pressed(buttons[0]));
      out.shiftUp = edge('up', pressed(buttons[5]));
      out.shiftDown = edge('down', pressed(buttons[4]));
      return out;
    }
    for (let i = 0; i < axes.length; i++) if (axes[i] !== 0) woken[i] = true;
    out.steer = clamp((axes[0] || 0) / WHEEL_FULL_LOCK, -1, 1);
    const any = (list) => list.some((i) => pressed(buttons[i]));
    out.handbrake = any(WHEEL_BUTTONS.handbrake);
    out.jump = edge('jump', any(WHEEL_BUTTONS.jump));
    out.shiftUp = edge('up', any(WHEEL_BUTTONS.shiftUp));
    out.shiftDown = edge('down', any(WHEEL_BUTTONS.shiftDown));
    if (cal) {
      out.throttle = pedalValue(axes, cal.throttle, woken);
      out.brake = pedalValue(axes, cal.brake, woken);
      return out;
    }
    // Learning: GAS first, then BRAKE. Pedals rest at one end of their axis and run to the other. An axis that
    // still reads an untouched 0 takes the first value it moves to as its rest (the pedal starts from rest), so a
    // pedal counts as pressed once it has travelled most of the range (TRAVEL) from there; its direction is that way.
    if (!learn) learn = { step: 'throttle', rest: axes.slice(), found: {} };
    if (learn.step === 'wait') {
      if (pedalValue(axes, learn.found.throttle, woken) < RELEASED) { learn.step = 'brake'; learn.rest = axes.slice(); }
      else { out.prompt = 'WHEEL: release the GAS pedal'; return out; }
    }
    let best = -1, move = TRAVEL;
    for (let i = 1; i < axes.length; i++) {
      if (learn.rest[i] === 0 && axes[i] !== 0) learn.rest[i] = axes[i];
      if (learn.step === 'brake' && i === learn.found.throttle.axis) continue;
      const d = Math.abs(axes[i] - learn.rest[i]);
      if (d > move) { move = d; best = i; }
    }
    if (best > 0) {
      const pedal = { axis: best, dir: Math.sign(axes[best] - learn.rest[best]) };
      if (learn.step === 'throttle') { learn.found.throttle = pedal; learn.step = 'wait'; out.prompt = 'WHEEL: release the GAS pedal'; return out; }
      cal = { throttle: learn.found.throttle, brake: pedal };
      try { storage.setItem(WHEEL_STORAGE_PREFIX + id, JSON.stringify(cal)); } catch { /* private mode: learnt for this visit only */ }
      learn = null;
      out.prompt = 'WHEEL: pedals learnt (P learns them again)';
      return out;
    }
    out.prompt = learn && learn.step === 'brake' ? 'WHEEL: press the BRAKE pedal fully' : 'WHEEL: press the GAS pedal fully';
    return out;
  }

  return { update, relearn, get calibration() { return cal; } };
}

/** The first connected pad with axes, from navigator.getGamepads() (null entries and empty slots skipped). */
export function firstPad(pads) {
  for (const p of pads || []) if (p && p.connected !== false && p.axes && p.axes.length) return p;
  return null;
}
