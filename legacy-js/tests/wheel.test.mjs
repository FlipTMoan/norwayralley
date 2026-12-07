import test from 'node:test';
import assert from 'node:assert/strict';
import { createWheel, firstPad, WHEEL_STORAGE_PREFIX } from '../src/wheel.js';

const memory = () => { const m = new Map(); return { getItem: (k) => (m.has(k) ? m.get(k) : null), setItem: (k, v) => m.set(k, String(v)), m }; };
const ID = 'Logitech G923 Racing Wheel for PlayStation and PC (Vendor: 046d Product: c266)';
const btn = (n, down = []) => Array.from({ length: n }, (_, i) => ({ pressed: down.includes(i), value: down.includes(i) ? 1 : 0 }));

// A G923 as Chrome on Windows reports it (no standard mapping): 0 wheel, 1 clutch, 2 gas, 5 brake; pedals rest at +1,
// floored at -1, and read 0 until first touched.
function g923({ wheel = 0, gas = null, brake = null, clutch = null, down = [] } = {}) {
  const axes = [wheel, clutch ?? 0, gas ?? 0, 0, 0, brake ?? 0, 0, 0, 0, 0];
  return { id: ID, mapping: '', axes, buttons: btn(24, down) };
}

function learn(w) {
  assert.match(w.update(g923()).prompt, /GAS/);
  w.update(g923({ gas: 1 }));                 // first touch: the pedal at rest
  assert.match(w.update(g923({ gas: -1 })).prompt, /release the GAS/);
  assert.match(w.update(g923({ gas: 1 })).prompt, /BRAKE/);
  w.update(g923({ gas: 1, brake: 1 }));
  return w.update(g923({ gas: 1, brake: -1 }));
}

test('wheel: the pedals are learnt once (GAS then BRAKE) and remembered per device', () => {
  const store = memory();
  const w = createWheel(store);
  assert.match(learn(w).prompt, /learnt/);
  assert.deepEqual(w.calibration, { throttle: { axis: 2, dir: -1 }, brake: { axis: 5, dir: -1 } });
  assert.ok(store.m.has(WHEEL_STORAGE_PREFIX + ID));
  const again = createWheel(store);
  const out = again.update(g923({ gas: 0, brake: 1 }));   // gas untouched in this visit (0), brake at rest
  assert.equal(out.prompt, '');
  assert.equal(out.throttle, 0, 'an untouched pedal reading 0 is released, not half pressed');
  assert.equal(again.update(g923({ gas: -1, brake: 1 })).throttle, 1);
  assert.equal(again.update(g923({ gas: 0.5, brake: 1 })).throttle, 0.25);
  assert.equal(again.update(g923({ gas: 1, brake: -1 })).brake, 1);
});

test('wheel: no pedal input while learning; a light touch is not taken for a floored gas', () => {
  const w = createWheel(memory());
  w.update(g923());
  let out = w.update(g923({ gas: 0.9 }));      // first touch already a little pressed
  out = w.update(g923({ gas: 0.4 }));
  assert.equal(out.throttle, 0);
  assert.match(out.prompt, /press the GAS/);
  assert.equal(w.calibration, null);
  out = w.update(g923({ gas: -1 }));
  assert.match(out.prompt, /release/);
});

test('wheel: steering from axis 0, full lock at 40 % of the wheel, right is +1', () => {
  const store = memory();
  learn(createWheel(store));
  const w = createWheel(store);
  assert.equal(w.update(g923({ wheel: 0.2 })).steer, 0.5);
  assert.equal(w.update(g923({ wheel: -0.9 })).steer, -1);
});

test('wheel: paddles shift once per pull, cross is the handbrake, triangle jumps once', () => {
  const store = memory();
  learn(createWheel(store));
  const w = createWheel(store);
  assert.equal(w.update(g923({ down: [4] })).shiftUp, true);
  assert.equal(w.update(g923({ down: [4] })).shiftUp, false);
  assert.equal(w.update(g923({ down: [5] })).shiftDown, true);
  assert.equal(w.update(g923({ down: [0] })).handbrake, true);
  assert.equal(w.update(g923({ down: [3] })).jump, true);
  assert.equal(w.update(g923({ down: [3] })).jump, false);
});

test('wheel: other axis orders (Linux: gas 2, brake 3, resting at -1) are learnt the same way', () => {
  const w = createWheel(memory());
  const pad = (gas, brake) => ({ id: 'G923 linux', mapping: '', axes: [0, -1, gas, brake, 0, 0], buttons: btn(20) });
  w.update(pad(-1, -1));
  w.update(pad(1, -1));
  w.update(pad(-1, -1));
  w.update(pad(-1, 1));
  assert.deepEqual(w.calibration, { throttle: { axis: 2, dir: 1 }, brake: { axis: 3, dir: 1 } });
  assert.equal(w.update(pad(0, -1)).throttle, 0.5);
});

test('wheel: a standard-mapped pad (Xbox G923, gamepads) reads stick, triggers and shoulders; no learning', () => {
  const w = createWheel(memory());
  const buttons = btn(17, [5, 1]);
  buttons[7] = { pressed: true, value: 0.8 };
  buttons[6] = { pressed: false, value: 0.1 };
  const out = w.update({ id: 'Xbox G923', mapping: 'standard', axes: [-0.5, 0, 0, 0], buttons });
  assert.deepEqual(out, { steer: -0.5, throttle: 0.8, brake: 0.1, handbrake: true, jump: false, shiftUp: true, shiftDown: false, prompt: '' });
  assert.equal(w.update({ id: 'Xbox G923', mapping: 'standard', axes: [0.05, 0, 0, 0], buttons: btn(17) }).steer, 0, 'stick dead zone');
});

test('wheel: P learns the pedals again; firstPad skips empty slots', () => {
  const store = memory();
  const w = createWheel(store);
  learn(w);
  w.relearn();
  assert.match(w.update(g923({ gas: 1, brake: 1 })).prompt, /GAS/);
  assert.equal(firstPad([null, { connected: true, axes: [] }, { id: 'x', connected: true, axes: [0] }]).id, 'x');
  assert.equal(firstPad([]), null);
});
