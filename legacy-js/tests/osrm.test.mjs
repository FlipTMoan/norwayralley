import './browser-stubs.mjs';
import test from 'node:test';
import assert from 'node:assert/strict';
import { osrmRouteUrl, nearestWithin, SNAP_RADIUS } from '../src/stage.js';

test('route URLs carry a snap radius per point, unlimited where none is set', () => {
  const base = 'https://router.example/route/v1/driving';
  const pts = [{ lat: 59.0, lon: 6.0 }, { lat: 59.1, lon: 6.2 }];
  assert.equal(osrmRouteUrl(base, pts), `${base}/6,59;6.2,59.1?overview=full&geometries=geojson&steps=false`);
  assert.equal(osrmRouteUrl(base, pts, [null, null]), `${base}/6,59;6.2,59.1?overview=full&geometries=geojson&steps=false`);
  assert.equal(
    osrmRouteUrl(base, pts, [SNAP_RADIUS, null]),
    `${base}/6,59;6.2,59.1?overview=full&geometries=geojson&steps=false&radiuses=1000;unlimited`,
  );
});

test('nearestWithin takes the first waypoint inside the radius', () => {
  const data = { code: 'Ok', waypoints: [
    { location: [6.01, 59.01], name: 'Fv 523', distance: 1240 },
    { location: [6.02, 59.02], name: '', distance: 310 },
  ] };
  assert.deepEqual(nearestWithin(data), { lat: 59.02, lon: 6.02, name: null, distance: 310 });
  assert.deepEqual(nearestWithin(data, null), { lat: 59.01, lon: 6.01, name: 'Fv 523', distance: 1240 });
  assert.equal(nearestWithin(data, 100), null);
  assert.equal(nearestWithin({ code: 'NoSegment' }), null);
  assert.equal(nearestWithin(null), null);
});

test('osrm: trimGeometry keeps the first maxM metres and scales the duration', async () => {
  const { trimGeometry } = await import('../src/stage.js');
  const coordinates = Array.from({ length: 11 }, (_, i) => ({ lat: 62 + i * 0.01, lon: 7 }));   // ~11.1 km north
  const g = { coordinates, distance: 11119, duration: 600 };
  const t = trimGeometry(g, 5000);
  assert.equal(t.trimmed, true);
  assert.ok(Math.abs(t.distance - 5000) < 1);
  assert.ok(Math.abs(t.duration - 600 * 5000 / 11119) < 1);
  assert.ok(t.coordinates.length === 6 || t.coordinates.length === 7);
  assert.equal(trimGeometry(g, 20000).trimmed, false);
});
