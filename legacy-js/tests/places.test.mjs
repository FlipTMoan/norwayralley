import './browser-stubs.mjs';
import test from 'node:test';
import assert from 'node:assert/strict';
import { rankPlaces } from '../src/places.js';

const row = (name, type, kommune, lat = 62.1, lon = 7.2) => ({
  'skrivemåte': name, navneobjekttype: type, kommuner: kommune ? [{ kommunenavn: kommune }] : [], representasjonspunkt: { nord: lat, 'øst': lon },
});

test('places: settlements first, then exact / prefix matches, one row per name and municipality', () => {
  const rows = [
    row('Geirangerfjorden', 'Fjord', 'Stranda'),
    row('Geiranger kyrkje', 'Kirke', 'Stranda'),
    row('Geiranger', 'Tettsted', 'Stranda'),
    row('Geiranger', 'Tettsted', 'Stranda'),   // a duplicate
  ];
  const out = rankPlaces('Geiranger', rows);
  assert.deepEqual(out.map((p) => p.name), ['Geiranger', 'Geirangerfjorden', 'Geiranger kyrkje']);   // the rest in the API's order
  assert.equal(out[0].type, 'tettsted');
  assert.equal(out[0].kommune, 'Stranda');
});

test('places: no municipality (exonyms) or outside the game box (Svalbard) is left out; at most 12 rows', () => {
  const out = rankPlaces('A', [
    row('Ålbæk', 'By', ''),
    row('Adventdalen', 'Dal', 'Longyearbyen', 78.2, 15.6),
    ...Array.from({ length: 20 }, (_, i) => row(`A${i}`, 'Gard', 'Stranda')),
  ]);
  assert.equal(out.length, 12);
  assert.ok(out.every((p) => p.name.startsWith('A') && p.kommune === 'Stranda'));
});
