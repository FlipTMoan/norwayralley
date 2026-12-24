// Tilt steering's page script (unity/Assets/_Rally/Plugins/WebGL/tilt.jslib) on an iPhone, played by a few lines: motion access is asked inside a tap,
// a tap Safari does not count is asked again, a refusal is told, and a new wish asks again.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import vm from 'node:vm';

function iphone(answers) {
  const on = {}, library = {}, asked = [];
  const world = vm.createContext({
    mergeInto: (lib, more) => Object.assign(lib, more), LibraryManager: { library }, performance: { now: () => 1000 }, screen: { orientation: { angle: 0 } }, HEAPF32: new Float32Array(4),
    addEventListener: (e, f) => (on[e] ??= new Set()).add(f), removeEventListener: (e, f) => on[e]?.delete(f),
    DeviceOrientationEvent: { requestPermission: () => { const a = answers.shift(); asked.push(a); return a === 'no gesture' ? Promise.reject(new Error(a)) : Promise.resolve(a); } },
  });
  world.window = world;
  vm.runInContext(readFileSync(new URL('../../unity/Assets/_Rally/Plugins/WebGL/tilt.jslib', import.meta.url), 'utf8'), world);
  for (const [k, v] of Object.entries(library)) if (!k.endsWith('__deps')) world[k.replace(/^\$/, '')] = v;
  const fire = async (e, x = {}) => { for (const f of [...(on[e] ?? [])]) f(x); await new Promise((r) => setImmediate(r)); };
  return { world, asked, fire, state: () => world.RallyTiltRead(0), steer: () => [...world.HEAPF32] };
}

test('asked once, on the first tap, and the readings come', async () => {
  const p = iphone(['granted']);
  assert.equal(p.world.RallyTiltSupported(), 1);
  p.world.RallyTiltWant(); p.world.RallyTiltWant();
  assert.equal(p.asked.length, 0, 'nothing before a tap'); assert.equal(p.state(), 1);
  await p.fire('touchend'); await p.fire('click');
  assert.deepEqual(p.asked, ['granted']); assert.equal(p.state(), 2);
  await p.fire('deviceorientation', { beta: 40, gamma: 12 });
  assert.equal(p.state(), 2); assert.deepEqual(p.steer().slice(0, 2), [40, 12]); assert.equal(p.steer()[3], 0);
});

test('the end of a drag is no tap for Safari: the next one asks again', async () => {
  const p = iphone(['no gesture', 'no gesture', 'granted']);
  p.world.RallyTiltWant();
  await p.fire('touchend'); assert.equal(p.state(), 1, 'still waiting for a tap');
  await p.fire('touchend'); await p.fire('touchend');
  assert.equal(p.asked.length, 3); assert.equal(p.state(), 2);
});

test('refused: told as refused; TILT chosen again asks again', async () => {
  const p = iphone(['denied', 'granted']);
  p.world.RallyTiltWant(); await p.fire('touchend');
  assert.equal(p.state(), 3);
  await p.fire('touchend'); assert.equal(p.asked.length, 1, 'not at every tap');
  p.world.RallyTiltWant(); await p.fire('touchend');
  assert.equal(p.state(), 2);
});
