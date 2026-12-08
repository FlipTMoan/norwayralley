import './browser-stubs.mjs';
import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync, existsSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import {
  setBundleBase, readCellTable, inflateLayer, decodeLayer, bundleNvdb, bundleOverpass,
} from '../src/bundle.js';
import { parseSignPlate, fetchRoadSigns } from '../src/signs.js';
import { fetchRoadSurfaces } from '../src/roads.js';
import { fetchOsmChunk, ROAD_CLASSES, resetOverpassState } from '../src/buildings.js';
import { utmInverse } from '../src/geo.js';

// Fixtures written by tests/fixtures/make_bundle.py with the reference writer bake/gtnd.py.
const FIX = fileURLToPath(new URL('./fixtures/', import.meta.url));
const BASE = 'http://bundle.test/data/';
const expected = JSON.parse(readFileSync(`${FIX}bundle-decoded.json`, 'utf8'));
const orig96 = JSON.parse(readFileSync(`${FIX}bundle-orig96.json`, 'utf8'));
const dictOf = (layer) => JSON.parse(readFileSync(`${FIX}bundle/dict/${layer}.json`, 'utf8'));
const CELL = 8192;

/** fetch: bundle URLs from the fixture folder (404 when absent), everything else to `live`. */
function mockFetch(live = async (url) => { throw new Error(`unexpected live request ${url}`); }) {
  const calls = { bundle: [], live: [] };
  globalThis.fetch = async (url, init) => {
    if (String(url).startsWith(BASE)) {
      calls.bundle.push(url);
      const path = `${FIX}bundle/${String(url).slice(BASE.length)}`;
      if (!existsSync(path)) return { ok: false, status: 404 };
      const bytes = readFileSync(path);
      return {
        ok: true,
        json: async () => JSON.parse(bytes.toString('utf8')),
        arrayBuffer: async () => bytes.buffer.slice(bytes.byteOffset, bytes.byteOffset + bytes.byteLength),
      };
    }
    calls.live.push(url);
    return live(url, init);
  };
  return calls;
}

/** A lat/lon bbox around an EPSG:25833 box (the corners' extremes). */
function latLonBox(minE, minN, maxE, maxN) {
  const c = [[minE, minN], [maxE, minN], [minE, maxN], [maxE, maxN]].map(([e, n]) => utmInverse(e, n));
  return {
    minLat: Math.min(...c.map((p) => p.lat)), maxLat: Math.max(...c.map((p) => p.lat)),
    minLon: Math.min(...c.map((p) => p.lon)), maxLon: Math.max(...c.map((p) => p.lon)),
  };
}

test('bundle: every fixture layer decodes exactly like gtnd.decode_layer()', async () => {
  let layers = 0;
  for (const [key, byLayer] of Object.entries(expected)) {
    const table = readCellTable(readFileSync(`${FIX}bundle/${key}.gtnd`));
    assert.deepEqual(Object.keys(table).sort(), Object.keys(byLayer).sort(), key);
    for (const [layer, want] of Object.entries(byLayer)) {
      const got = decodeLayer(await inflateLayer(table[layer]), { [layer]: dictOf(layer) });
      assert.deepEqual(got.header, want.header, `${key} ${layer} header`);
      assert.deepEqual(JSON.parse(JSON.stringify(got.objs)), want.objs, `${key} ${layer} objects`);
      layers++;
    }
  }
  assert.equal(layers, 13);
});

test('bundle: decoded details: closing points, global and local dictionary codes, relations, extra, ids past 2^31', async () => {
  const table = readCellTable(readFileSync(`${FIX}bundle/nvdb/11_841.gtnd`));
  const { header, objs } = decodeLayer(await inflateLayer(table.nvdb823), { nvdb823: dictOf('nvdb823') });
  const poly = objs.find((o) => o.id === 2000001);
  assert.equal(poly.gtype, 2);
  for (const [, ring] of poly.parts) assert.deepEqual(ring[ring.length - 1], ring[0], 'ring closed again');
  assert.deepEqual(poly.parts.map(([role, ring]) => [role, ring.length]), [[0, 4], [1, 4]]);
  assert.deepEqual(poly.rels, [[0, 162, [2000004, 1999990]], [1, 105, [1000105]]]);
  assert.deepEqual(poly.extra, { lokasjon: { stedfestinger: [{ retning: 'MOT' }], kommuner: [4651] } });
  // "Strekning A" is used twice → global dictionary; "Strekning B" once → the cell's own list.
  assert.deepEqual(dictOf('nvdb823')['10020'], ['Strekning A']);
  assert.deepEqual(header.local['10020'], ['Strekning B']);
  assert.equal(objs.find((o) => o.id === 2000003).attrs['10020'], 'Strekning B');
  assert.equal(objs.find((o) => o.id === 2000002).attrs['10020'], 'Strekning A');
  // Coordinates within half the quantum of what was written.
  const line = objs.find((o) => o.id === 2000003).parts[0][1];
  assert.ok(Math.abs(line[0][0] - (11 * CELL + 500.3)) <= 0.25 && Math.abs(line[0][1] - (841 * CELL + 500.2)) <= 0.25);
  assert.ok(Math.abs(line[0][2] - 3.25) <= 0.05);
  // OSM ids above 2^31 survive the varints.
  const osm = readCellTable(readFileSync(`${FIX}bundle/osm/31_815.gtnd`));
  const b = decodeLayer(await inflateLayer(osm.osmb), { osmb: dictOf('osmb') });
  assert.deepEqual(b.objs.map((o) => o.id).sort(), [55, 9000000001, 9000000002, 9000000003]);
});

test('bundle: a synthesized NVDB sign parses like the original object', async () => {
  mockFetch();
  setBundleBase(BASE);
  try {
    const answers = [
      await bundleNvdb(96, [11 * CELL, 841 * CELL, 12 * CELL - 1, 842 * CELL - 1]),
      await bundleNvdb(96, `${-2 * CELL},${838 * CELL},${-1 * CELL - 1},${839 * CELL - 1}`),
    ];
    const objekter = answers.flatMap((a) => a.objekter);
    assert.equal(answers[0].metadata.returnert, answers[0].objekter.length);
    assert.equal(answers[0].metadata.neste, undefined);
    assert.equal(objekter.length, orig96.length);
    const sample = objekter.find((o) => o.id === 78748717);
    assert.match(sample.geometri.wkt, /^POINT Z \(98054 6897335\.5 -999999\)$/);
    assert.deepEqual(sample.lokasjon, { stedfestinger: [{ sideposisjon: 'M' }] });
    for (const o of orig96) {
      const live = parseSignPlate(o);
      const baked = parseSignPlate(objekter.find((b) => b.id === o.id));
      assert.ok(live && baked, `sign ${o.id}`);
      for (const k of ['id', 'number', 'label', 'text', 'facing', 'side']) assert.equal(baked[k], live[k], `${o.id} ${k}`);
      assert.ok(Math.abs(baked.lat - live.lat) < 4e-6 && Math.abs(baked.lon - live.lon) < 8e-6, `${o.id} position`);
      // A plate without a height (2-D WKT) comes back with its neighbour's height: the format has no "missing".
      if (live.height != null) assert.ok(Math.abs(baked.height - live.height) <= 0.05, `${o.id} height`);
    }
  } finally {
    setBundleBase(null);
  }
});

test('bundle: fetchRoadSigns takes plates and speed limits from the bundle, without NVDB', async () => {
  const calls = mockFetch();
  setBundleBase(BASE);
  try {
    const result = await fetchRoadSigns(latLonBox(94450, 6891450, 94650, 6891650));
    assert.equal(calls.live.length, 0);
    assert.deepEqual(result.signs.map((s) => s.id).sort(), [78749905, 78777214, 78777216]);
    assert.deepEqual(result.signs.find((s) => s.id === 78777214).facing, 'both');
    assert.deepEqual(result.speedLimits, []);
  } finally {
    setBundleBase(null);
  }
});

test('bundle: NVDB bbox filtering and one object per id across cells', async () => {
  mockFetch();
  setBundleBase(BASE);
  try {
    // The 105 line crosses E = 98304 and is stored in cells 11_841 and 12_841.
    const both = await bundleNvdb(105, [98000, 6897000, 98500, 6897400]);
    assert.deepEqual(both.objekter.map((o) => o.id), [1000105, 1000106]);
    const limit = both.objekter[0];
    assert.deepEqual(limit.egenskaper, [{ id: 2021, verdi: 80 }]);
    assert.deepEqual(limit.lokasjon, { vegsystemreferanser: [{ strekning: { trafikantgruppe: 'K', adskilte_løp: 'Nei' } }] });
    assert.equal(limit.geometri.wkt, 'LINESTRING Z (98200 6897300.5 12, 98401 6897350 14.3)');
    const east = await bundleNvdb(105, [98310, 6897300, 98500, 6897400]);
    assert.deepEqual(east.objekter.map((o) => o.id), [1000105]);
    const none = await bundleNvdb(105, [98320, 6897000, 98500, 6897100]);
    assert.deepEqual(none.objekter, []);
    // Geometry kinds, relations and the stored location of 823.
    const x0 = 11 * CELL; const y0 = 841 * CELL;
    const s = await bundleNvdb(823, [x0, y0, x0 + 1000, y0 + 1000]);
    const byId = Object.fromEntries(s.objekter.map((o) => [o.id, o]));
    assert.equal(byId[2000001].geometri.wkt, `POLYGON Z ((${x0 + 100} ${y0 + 100} 5, ${x0 + 200} ${y0 + 100} 5, ${x0 + 200} ${y0 + 200} 6, ${x0 + 100} ${y0 + 100} 5), (${x0 + 150} ${y0 + 120} 5, ${x0 + 180} ${y0 + 120} 5, ${x0 + 180} ${y0 + 150} 5, ${x0 + 150} ${y0 + 120} 5))`);
    assert.match(byId[2000002].geometri.wkt, /^MULTIPOLYGON Z \(\(\([^()]+\)\), \(\([^()]+\), \([^()]+\)\)\)$/);
    assert.match(byId[2000003].geometri.wkt, /^MULTILINESTRING Z \(\([^()]+\), \([^()]+ -999999, [^()]+ -999999\)\)$/);
    assert.deepEqual(byId[2000001].relasjoner, {
      foreldre: [{ type: { id: 162 }, vegobjekter: [2000004, 1999990] }],
      barn: [{ type: { id: 105 }, vegobjekter: [1000105] }],
    });
    assert.deepEqual(byId[2000001].lokasjon, { stedfestinger: [{ retning: 'MOT' }], kommuner: [4651] });
    assert.deepEqual(byId[2000003].egenskaper.sort((a, b) => a.id - b.id), [{ id: 9800, verdi: 12.5 }, { id: 10020, verdi: 'Strekning B' }]);
  } finally {
    setBundleBase(null);
  }
});

// The OSM fixture cell 31_815 (Oslo); x/y are metres from its south-west corner.
const OX = 31 * CELL; const OY = 815 * CELL;

test('bundle: Overpass elements for a lat/lon bbox, shaped like out geom, deduplicated across cells', async () => {
  mockFetch();
  setBundleBase(BASE);
  try {
    const elements = await bundleOverpass(latLonBox(OX + 800, OY + 800, OX + CELL + 400, OY + 3200), ROAD_CLASSES);
    const ids = elements.map((e) => `${e.type}/${e.id}`);
    assert.deepEqual(ids, ['way/5000000001', 'way/5000000003', 'way/7000000001', 'way/7000000002', 'way/8000000001',
      'way/8000000002', 'way/9000000001', 'way/9000000002', 'way/9000000003', 'relation/55'],
    'ways then relations by id; no motorway_link, power line or water relation; edge objects once');
    const house = elements.find((e) => e.id === 9000000001);
    assert.equal(house.geometry.length, 5);
    assert.deepEqual(house.geometry[4], house.geometry[0]);
    assert.deepEqual(house.tags, { building: 'house', 'building:levels': '2' });
    assert.ok(house.bounds.minlat < house.bounds.maxlat && house.bounds.minlon < house.bounds.maxlon);
    const rel = elements.find((e) => e.type === 'relation');
    assert.deepEqual(rel.members.map((m) => [m.type, m.ref, m.role, m.geometry.length]), [['way', 0, 'outer', 5], ['way', 0, 'inner', 5]]);
    assert.equal(rel.geometry, undefined);

    const small = await bundleOverpass(latLonBox(OX + 995, OY + 995, OX + 1015, OY + 1010), ROAD_CLASSES);
    assert.deepEqual(small.map((e) => e.id), [5000000001, 9000000001], 'only what meets the bbox');
  } finally {
    setBundleBase(null);
  }
});

test('bundle: fetchOsmChunk parses the bundled elements with no Overpass request', async () => {
  const calls = mockFetch();
  setBundleBase(BASE);
  try {
    const osm = await fetchOsmChunk(latLonBox(OX + 800, OY + 800, OX + CELL + 400, OY + 3200));
    assert.equal(calls.live.length, 0);
    assert.equal(osm.buildings.length, 4);
    assert.ok(osm.buildings.some((b) => b.tags.type === 'multipolygon' && b.polygon.length === 5), 'relation: outer ring');
    assert.deepEqual(osm.areas.map((a) => [a.kind, a.leaf, a.water, a.name]),
      [['forest', 'needleleaved', null, null], ['water', null, 'pond', 'Tjern']]);
    assert.deepEqual(osm.waterways.map((w) => [w.kind, w.name, w.points.length]), [['stream', 'Bekken', 3]], 'culvert skipped');
    const [primary, track] = osm.roads;
    assert.deepEqual({ ...primary, points: primary.points.length }, {
      id: 5000000001, kind: 'primary', name: 'Rv4', surface: 'asphalt', maxspeed: 60, oneway: true, lanes: '2', bridge: true, points: 3,
    });
    assert.equal(track.name, 'Skogsvegen');
  } finally {
    setBundleBase(null);
  }
});

test('bundle: absent cell, unbaked layer or no manifest → the live service, unchanged', async () => {
  const nvdbAnswer = { objekter: [orig96[1]], metadata: { returnert: 1 } };
  const calls = mockFetch(async (url) => ({ ok: true, json: async () => (String(url).includes('/96?') ? nvdbAnswer : { objekter: [] }) }));
  setBundleBase(BASE);
  try {
    assert.equal(await bundleNvdb(96, [13 * CELL + 10, 841 * CELL + 10, 13 * CELL + 20, 841 * CELL + 20]), null, 'cell not in the manifest');
    assert.equal(await bundleNvdb(241, [11 * CELL + 10, 841 * CELL + 10, 11 * CELL + 20, 841 * CELL + 20]), null, 'layer not baked');
    assert.equal(await bundleNvdb(96, [0, 0, 100 * CELL, 100 * CELL]), null, 'too many cells');
    const signs = await fetchRoadSigns(latLonBox(13 * CELL + 1000, 841 * CELL + 1000, 13 * CELL + 1200, 841 * CELL + 1200));
    assert.deepEqual(signs.signs.map((s) => s.id), [orig96[1].id], 'parsed from the live answer');
    assert.ok(calls.live.some((u) => u.includes('nvdbapiles') && u.includes('/96?')));
    // Surfaces (241) are not in the fixture bundle: straight to NVDB.
    const before = calls.live.length;
    await fetchRoadSurfaces(latLonBox(11 * CELL + 1000, 841 * CELL + 1000, 11 * CELL + 1200, 841 * CELL + 1200));
    assert.ok(calls.live.slice(before).some((u) => u.includes('/vegobjekter/241?')));

    // Overpass where the bundle has no cell.
    resetOverpassState();
    const answer = { elements: [{ type: 'way', id: 1, tags: { building: 'house' }, geometry: [{ lat: 61, lon: 9 }, { lat: 61, lon: 9.0001 }, { lat: 61.0001, lon: 9.0001 }, { lat: 61, lon: 9 }] }] };
    mockFetch(async () => ({ ok: true, json: async () => answer }));
    const osm = await fetchOsmChunk({ minLat: 61, minLon: 9, maxLat: 61.01, maxLon: 9.02 });
    assert.equal(osm.buildings.length, 1);

    // No manifest at all: the reader is off.
    setBundleBase(`${BASE}missing/`);
    const off = mockFetch(async () => ({ ok: true, json: async () => nvdbAnswer }));
    assert.equal(await bundleNvdb(96, [11 * CELL, 841 * CELL, 11 * CELL + 10, 841 * CELL + 10]), null);
    assert.equal(off.live.length, 0);
  } finally {
    setBundleBase(null);
    resetOverpassState();
  }
});
