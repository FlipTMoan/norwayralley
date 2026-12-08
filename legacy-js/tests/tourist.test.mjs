import './browser-stubs.mjs';
import test from 'node:test';
import assert from 'node:assert/strict';
import { parseTouristRoute, wktParts } from '../src/tourist.js';
import { utmForward } from '../src/geo.js';

const route = (name, status, wkt) => ({ id: 245582535, geometri: { wkt }, egenskaper: [{ id: 8129, verdi: name }, { id: 8128, verdi: status }] });

test('tourist route: a route with a ferry runs between its farthest ends', () => {
  const r = parseTouristRoute(route('Ryfylke', 'Nasjonal turistveg', 'MULTILINESTRING Z ((10000 6600000 5, 13000 6604000 9), (15000 6606000 2, 20000 6618000 30))'));
  assert.equal(r.name, 'Ryfylke');
  assert.ok(Math.abs(r.km - 18) < 0.01, '3-4-5 and 5-12-13 km, the ferry gap not counted');
  const es = [utmForward(r.a.lat, r.a.lon), utmForward(r.b.lat, r.b.lon)].map((u) => u.x);
  assert.ok(Math.abs(Math.min(...es) - 10000) < 1 && Math.abs(Math.max(...es) - 20000) < 1, `ends ${es}`);
});

test('tourist route: future routes and broken lines are left out; parts of a multi line', () => {
  assert.equal(parseTouristRoute(route('Ny', 'Framtidig turistveg', 'LINESTRING Z (0 6600000 0, 1000 6600000 0)')), null);
  assert.equal(parseTouristRoute(route('Tom', 'Nasjonal turistveg', 'LINESTRING Z (0 6600000 0)')), null);
  assert.equal(wktParts('MULTILINESTRING ((0 0, 1 1), (2 2, 3 3, 4 4))').length, 2);
  assert.equal(wktParts('LINESTRING Z (0 0 1, 1 1 2, 2 2 3)')[0].length, 3);
});
