/**
 * The pre-baked map data bundle ("GTND cells", bake/README.md): Norway's NVDB
 * objects and OSM features, packed per 8 km cell of EPSG:25833 and served
 * next to the game under `data/`. The game asks here first and the live
 * services (NVDB, Overpass) only where the bundle has nothing, so a slow
 * public server stops mattering.
 *
 * The answers are what the live service would have said for the same
 * bounds (NVDB `{ objekter, metadata }`, Overpass `elements` with
 * `out geom` shapes), so the parsers stay as they are. `null` means "ask
 * the live service": no manifest, a cell absent from the manifest, a layer
 * that is not baked, or any failure on the way.
 *
 * Cell format: the docstring of bake/gtnd.py; decodeLayer() here must decode
 * exactly like gtnd.decode_layer().
 */
import { logger } from './log.js';
import { cache } from './cache.js';
import { utmForward } from './geo.js';

const log = logger('bundle');

const CELL = 8192;
const MAX_CELLS = 16;             // a chunk-sized ask touches at most 4 cells; bigger asks go live
const LRU_POINTS = 600000;        // decoded layers kept in memory, by points (~180 B each decoded: ~100 MB)
const MANIFEST_TIMEOUT = 8000;
const CELL_TIMEOUT = 15000;
const LATLON_MARGIN = 50;         // metres around a lat/lon box when picking its cells
const POINT = 0; const POLYGON = 2; const MULTILINESTRING = 3; const MULTIPOLYGON = 4; const RELATION = 5;
const ROLED = new Set([POLYGON, MULTIPOLYGON, RELATION]);

// On Pages the bundle sits at <base>data/ next to the game; under plain Node there is no base (tests inject one).
let base = import.meta.env?.BASE_URL != null ? `${import.meta.env.BASE_URL}data/` : null;
let manifestPromise = null;
const dicts = new Map();          // layer → Promise<{key: [values]}>
const decoded = new Map();        // `${group}/${cell}/${layer}` → { header, objs, points } (LRU order)
let decodedPoints = 0;
const loading = new Map();        // key → Promise of a layer being fetched and decoded
const failedCells = new Set();    // cells that failed to load this visit: not asked again

/** Point the reader at another bundle (tests) or switch it off (null); forgets everything loaded. */
export function setBundleBase(url) {
  base = url;
  manifestPromise = null;
  dicts.clear();
  decoded.clear();
  decodedPoints = 0;
  loading.clear();
  failedCells.clear();
}

async function fetchWithTimeout(url, ms) {
  const controller = new AbortController();
  const timer = setTimeout(() => controller.abort(), ms);
  try {
    const response = await fetch(url, { signal: controller.signal });
    if (!response.ok) throw new Error(`HTTP ${response.status}`);
    return response;
  } finally {
    clearTimeout(timer);
  }
}

/** The manifest, loaded once; null when there is no bundle (the reader stays off). */
function manifest() {
  if (!manifestPromise) {
    manifestPromise = (async () => {
      if (base == null) return null;
      try {
        const m = await (await fetchWithTimeout(`${base}manifest.json`, MANIFEST_TIMEOUT)).json();
        if (m?.format !== GTND_VERSION || !m.groups) return null;
        const groups = {};
        // A cell in any group is covered by the bundle; a group without it has nothing there (no roads on a
        // mountain cell with lakes) and answers empty instead of sending the whole ask to the live service.
        const covered = new Set(m.covered || []);   // land and sea within 12 km of Norway (bake_global.py)
        for (const [name, g] of Object.entries(m.groups)) {
          groups[name] = { layers: new Set(g.layers || []), cells: new Set(g.cells || []) };
          for (const c of g.cells || []) covered.add(c);
        }
        const counts = Object.entries(groups).map(([name, g]) => `${name} ${g.cells.size}`).join(', ');
        log.info(`map data bundle ${m.built || ''}: ${counts} cells`);
        return { built: m.built || '', cell: m.cell || CELL, groups, covered, global: m.global === true };
      } catch (error) {
        log.debug(`no map data bundle (${error.message})`);
        return null;
      }
    })();
  }
  return manifestPromise;
}

function dictFor(layer) {
  if (!dicts.has(layer)) {
    const p = fetchWithTimeout(`${base}dict/${layer}.json`, CELL_TIMEOUT).then((r) => r.json());
    p.catch(() => dicts.delete(layer));
    dicts.set(layer, p);
  }
  return dicts.get(layer);
}

/* ------------------------------------------------------------------ *
 *  Cell decoding (bake/gtnd.py)                                        *
 * ------------------------------------------------------------------ */

const utf8 = new TextDecoder();

class Reader {
  constructor(bytes) { this.b = bytes; this.i = 0; }
  uvar() {
    // Multiplication, not bit shifts: OSM ids and their deltas pass 2^31.
    let n = 0; let mul = 1; let c;
    do {
      c = this.b[this.i++];
      n += (c & 0x7f) * mul;
      mul *= 128;
    } while (c >= 0x80);
    return n;
  }
  svar() {
    const n = this.uvar();
    return n % 2 ? -(n + 1) / 2 : n / 2;
  }
  byte() { return this.b[this.i++]; }
  bytes(n) { const v = this.b.subarray(this.i, this.i + n); this.i += n; return v; }
}

/** The table of a cell file: `{ name: { packed: Uint8Array, rawLength } }` (layers still deflated). */
/** bake/gtnd.py VERSION: 2 added the no-height flag (gtype bit 0x80). */
export const GTND_VERSION = 2;
const NO_Z = 0x80;

export function readCellTable(buffer) {
  const bytes = buffer instanceof Uint8Array ? buffer : new Uint8Array(buffer);
  const view = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
  if (utf8.decode(bytes.subarray(0, 4)) !== 'GTND') throw new Error('not a GTND cell');
  const version = view.getUint16(4, true);
  if (version !== GTND_VERSION) throw new Error(`GTND version ${version}, expected ${GTND_VERSION}`);
  const count = view.getUint16(6, true);
  let i = 8;
  const toc = [];
  for (let k = 0; k < count; k++) {
    const len = bytes[i];
    const name = utf8.decode(bytes.subarray(i + 1, i + 1 + len));
    toc.push({ name, rawLength: view.getUint32(i + 1 + len, true), packedLength: view.getUint32(i + 5 + len, true) });
    i += 1 + len + 8;
  }
  const out = {};
  for (const t of toc) {
    out[t.name] = { packed: bytes.subarray(i, i + t.packedLength), rawLength: t.rawLength };
    i += t.packedLength;
  }
  return out;
}

/** Raw bytes of one layer (deflate-raw, as the browsers and Node decode it natively). */
export async function inflateLayer({ packed, rawLength }) {
  const stream = new Blob([packed]).stream().pipeThrough(new DecompressionStream('deflate-raw'));
  const raw = new Uint8Array(await new Response(stream).arrayBuffer());
  if (raw.length !== rawLength) throw new Error(`layer is ${raw.length} bytes, expected ${rawLength}`);
  return raw;
}

/**
 * `{ header, objs }` from a layer's raw bytes, like gtnd.decode_layer(): each object is
 * `{ id, gtype, parts: [[role, [[x, y(, z)], …]]], attrs, rels: [[side, typeId, [ids]]], extra }`,
 * rings closed again. `gdicts`: `{ name: {key: [values]} }`.
 */
export function decodeLayer(raw, gdicts = {}) {
  const r = new Reader(raw);
  const secs = [];
  for (let k = 0; k < 10; k++) secs.push(new Reader(r.bytes(r.uvar())));
  const header = JSON.parse(utf8.decode(secs[0].b));
  const { q, zq } = header;
  const [x0, y0] = header.origin;
  const gd = gdicts[header.gdict] || {};
  const objs = [];
  let pid = 0; let px = 0; let py = 0; let pz = 0;
  for (let n = 0; n < header.count; n++) {
    pid += secs[1].svar();
    const gbyte = secs[2].byte();
    const gtype = gbyte & 0x7f;
    const hasZ = zq && !(gbyte & NO_Z);   // a 2-D NVDB geometry: no heights stored, none given back
    const roled = ROLED.has(gtype);
    const parts = [];
    for (let p = secs[3].uvar(); p > 0; p--) {
      const role = roled ? secs[3].byte() : 0;
      const pts = [];
      for (let c = secs[3].uvar(); c > 0; c--) {
        px += secs[4].svar();
        py += secs[5].svar();
        if (hasZ) {
          pz += secs[6].svar();
          pts.push([x0 + px * q, y0 + py * q, pz * zq]);
        } else {
          pts.push([x0 + px * q, y0 + py * q]);
        }
      }
      if (roled && pts.length) pts.push(pts[0].slice());
      parts.push([role, pts]);
    }
    const rels = [];
    for (let g = secs[8].uvar(); g > 0; g--) {
      const side = secs[8].byte();
      const tid = secs[8].uvar();
      const ids = [];
      for (let c = secs[8].uvar(); c > 0; c--) ids.push(pid + secs[8].svar());
      rels.push([side, tid, ids]);
    }
    const len = secs[9].uvar();
    const extra = len ? JSON.parse(utf8.decode(secs[9].bytes(len))) : null;
    objs.push({ id: pid, gtype, parts, attrs: {}, rels, extra });
  }
  for (const k of header.props) {
    const g = gd[k] || [];
    const loc = header.local[k] || [];
    for (const o of objs) {
      const code = secs[7].uvar();
      if (code) o.attrs[k] = code <= g.length ? g[code - 1] : loc[code - 1 - g.length];
    }
  }
  return { header, objs };
}

/* ------------------------------------------------------------------ *
 *  Cells of a box, loaded through the game's cache                     *
 * ------------------------------------------------------------------ */

/** Cell names covering an EPSG:25833 box, or null when there are too many. */
function cellsOf(minE, minN, maxE, maxN, size) {
  const i0 = Math.floor(minE / size); const i1 = Math.floor(maxE / size);
  const j0 = Math.floor(minN / size); const j1 = Math.floor(maxN / size);
  if ((i1 - i0 + 1) * (j1 - j0 + 1) > MAX_CELLS) return null;
  const out = [];
  for (let i = i0; i <= i1; i++) for (let j = j0; j <= j1; j++) out.push(`${i}_${j}`);
  return out;
}

/** The decoded layer of one cell ({ header, objs }; empty when the cell has no such layer). */
function cellLayer(m, group, cell, layer) {
  const key = `${group}/${cell}/${layer}`;
  const hit = decoded.get(key);
  if (hit) {
    decoded.delete(key);
    decoded.set(key, hit);
    return Promise.resolve(hit);
  }
  if (!loading.has(key)) loading.set(key, loadLayer(m, group, cell, layer, key).finally(() => loading.delete(key)));
  return loading.get(key);
}

async function loadLayer(m, group, cell, layer, key) {
  const url = `${base}${group}/${cell}.gtnd`;
  // Stored in the game's cache, so a cell seen once works offline; a new bake gets new keys.
  const buffer = await cache.fetch(`bundle:${m.built}:${group}/${cell}`,
    async () => (await fetchWithTimeout(url, CELL_TIMEOUT)).arrayBuffer(), { kind: 'bundle' });
  const entry = readCellTable(buffer)[layer];
  const value = entry
    ? decodeLayer(await inflateLayer(entry), { [layer]: await dictFor(layer) })
    : { header: null, objs: [] };
  value.points = value.objs.reduce((n, o) => n + o.parts.reduce((c, [, pts]) => c + pts.length, 0), 0);
  decoded.set(key, value);
  decodedPoints += value.points;
  for (const [k, v] of decoded) {
    if (decodedPoints <= LRU_POINTS || k === key) break;
    decoded.delete(k);
    decodedPoints -= v.points;
  }
  return value;
}

/**
 * The objects of the given layers in every cell covering a box, each (layer, element type, id) once and only
 * when its bounding box meets `bounds` ([minX, minY, maxX, maxY] in the layer's coordinates). Null when a cell
 * or layer is not in the bundle or anything fails.
 */
async function objectsIn(asks, cellBox, bounds) {
  const m = await manifest();
  if (!m) return null;
  const cells = cellsOf(...cellBox, m.cell);
  if (!cells) return null;
  for (const { group, layer } of asks) {
    const g = m.groups[group];
    if (!g || !g.layers.has(layer) || cells.some((c) => !m.covered.has(c) || failedCells.has(`${group}/${c}`))) return null;
  }
  const out = [];
  const seen = new Set();
  try {
    for (const { group, layer } of asks) {
      for (const cell of cells) {
        if (!m.groups[group].cells.has(cell)) continue;   // covered, nothing of this group there
        let objs; let header;
        try {
          ({ objs, header } = await cellLayer(m, group, cell, layer));
        } catch (error) {
          failedCells.add(`${group}/${cell}`);
          throw error;
        }
        for (const o of objs) {
          const id = `${layer}:${o.gtype === RELATION ? 'r' : 'w'}${o.id}`;
          if (seen.has(id) || !meets(o, bounds)) continue;
          seen.add(id);
          out.push({ layer, obj: o, header });
        }
      }
    }
  } catch (error) {
    log.warn(`bundle failed, asking the live service: ${error.message}`);
    return null;
  }
  return { objs: out, cells };
}

function meets(o, [minX, minY, maxX, maxY]) {
  let x0 = Infinity; let y0 = Infinity; let x1 = -Infinity; let y1 = -Infinity;
  for (const [, pts] of o.parts) {
    for (const p of pts) {
      if (p[0] < x0) x0 = p[0];
      if (p[0] > x1) x1 = p[0];
      if (p[1] < y0) y0 = p[1];
      if (p[1] > y1) y1 = p[1];
    }
  }
  return x0 <= maxX && x1 >= minX && y0 <= maxY && y1 >= minY;
}

/* ------------------------------------------------------------------ *
 *  NVDB answers                                                        *
 * ------------------------------------------------------------------ */

/** Decimals of a quantum (0.5 → 1, 4e-6 → 6): rounding there only removes float noise. */
function decimalsOf(q) {
  for (let d = 0; d < 10; d++) if (Math.abs(Math.round(q * 10 ** d) - q * 10 ** d) < 1e-9) return d;
  return 10;
}

function wktPoint(p, dxy, dz) {
  const xy = `${+p[0].toFixed(dxy)} ${+p[1].toFixed(dxy)}`;
  return p.length > 2 ? `${xy} ${+p[2].toFixed(dz)}` : xy;
}

function wkt(o, header) {
  const dxy = decimalsOf(header.q);
  const dz = header.zq ? decimalsOf(header.zq) : 0;
  const z = header.zq && o.parts[0]?.[1][0]?.length > 2 ? ' Z' : '';
  const line = (pts) => `(${pts.map((p) => wktPoint(p, dxy, dz)).join(', ')})`;
  const pts = o.parts.map(([, p]) => p);
  switch (o.gtype) {
    case POINT: return `POINT${z} ${line(pts[0])}`;
    case POLYGON: return `POLYGON${z} (${pts.map(line).join(', ')})`;
    case MULTILINESTRING: return `MULTILINESTRING${z} (${pts.map(line).join(', ')})`;
    case MULTIPOLYGON: {
      // A polygon starts at each outer ring (role 0); holes (role 1) follow their outer ring.
      const polys = [];
      for (const [role, p] of o.parts) {
        if (role === 0 || !polys.length) polys.push([]);
        polys[polys.length - 1].push(line(p));
      }
      return `MULTIPOLYGON${z} (${polys.map((rings) => `(${rings.join(', ')})`).join(', ')})`;
    }
    default: return `LINESTRING${z} ${line(pts[0])}`;
  }
}

/** One object as the NVDB API (v4, inkluder=geometri,egenskaper,lokasjon) gives it, with the fields kept. */
function nvdbObject(o, header) {
  const a = o.attrs;
  const egenskaper = Object.keys(a).filter((k) => !k.startsWith('_')).map((k) => ({ id: Number(k), verdi: a[k] }));
  let lokasjon = o.extra?.lokasjon;
  if (!lokasjon) {
    lokasjon = {};
    if (a._side != null || a._dir != null) {
      const st = {};
      if (a._side != null) st.sideposisjon = a._side;
      if (a._dir != null) st.retning = a._dir;
      lokasjon.stedfestinger = [st];
    }
    if (a._tg != null || a._al != null) {
      const strekning = {};
      if (a._tg != null) strekning.trafikantgruppe = a._tg;
      if (a._al != null) strekning.adskilte_løp = a._al;
      lokasjon.vegsystemreferanser = [{ strekning }];
    }
  }
  const out = { id: o.id, geometri: { wkt: wkt(o, header) }, egenskaper, lokasjon };
  if (o.rels.length) {
    out.relasjoner = {};
    for (const [side, tid, ids] of o.rels) {
      const name = side === 0 ? 'foreldre' : 'barn';
      (out.relasjoner[name] ||= []).push({ type: { id: tid }, vegobjekter: ids });
    }
  }
  return out;
}

/**
 * NVDB objects of type `typeId` for a kartutsnitt (EPSG:25833 "minE,minN,maxE,maxN" or an array), shaped like
 * one complete API page `{ objekter, metadata }` (no `neste`), or null to ask the live API.
 */
/**
 * Every object of an NVDB layer of the bundle's Norway-wide file (global/global.gtnd: tourist routes 777, ferry
 * connections 770, place names 343) as an API page `{ objekter }`; null when the bundle, the file or the layer is not there.
 */
export async function bundleGlobalNvdb(typeId) {
  try {
    const m = await manifest();
    if (!m?.global) return null;
    const { objs, header } = await cellLayer(m, 'global', 'global', `nvdb${typeId}`);
    if (!header) return null;
    return { objekter: objs.map((o) => nvdbObject(o, header)), metadata: { returnert: objs.length } };
  } catch (error) {
    log.debug(`bundle: nvdb${typeId} of the global file unavailable (${error.message})`);
    return null;
  }
}

export async function bundleNvdb(typeId, kartutsnitt) {
  try {
    const box = (Array.isArray(kartutsnitt) ? kartutsnitt : String(kartutsnitt).split(',')).map(Number);
    if (box.length !== 4 || !box.every(Number.isFinite)) return null;
    const layer = `nvdb${typeId}`;
    const found = await objectsIn([{ group: 'nvdb', layer }], box, box);
    if (!found) return null;
    const objekter = found.objs.sort((a, b) => a.obj.id - b.obj.id).map(({ obj, header }) => nvdbObject(obj, header));
    log.info(`${layer}: ${objekter.length} objects from the bundle (${found.cells.join(' ')})`);
    return { objekter, metadata: { returnert: objekter.length, sidestørrelse: objekter.length } };
  } catch (error) {
    log.warn(`bundle failed, asking NVDB: ${error.message}`);
    return null;
  }
}

/* ------------------------------------------------------------------ *
 *  Overpass answers                                                    *
 * ------------------------------------------------------------------ */

const latLon = (p) => ({ lat: +p[1].toFixed(7), lon: +p[0].toFixed(7) });

function boundsOf(o) {
  let minlat = Infinity; let minlon = Infinity; let maxlat = -Infinity; let maxlon = -Infinity;
  for (const [, pts] of o.parts) {
    for (const [lon, lat] of pts) {
      if (lat < minlat) minlat = lat;
      if (lat > maxlat) maxlat = lat;
      if (lon < minlon) minlon = lon;
      if (lon > maxlon) maxlon = lon;
    }
  }
  return { minlat: +minlat.toFixed(7), minlon: +minlon.toFixed(7), maxlat: +maxlat.toFixed(7), maxlon: +maxlon.toFixed(7) };
}

/** One way or multipolygon relation as Overpass `out geom` gives it. */
function overpassElement(o) {
  const bounds = boundsOf(o);
  if (o.gtype === RELATION) {
    return {
      type: 'relation', id: o.id, bounds, tags: o.attrs,
      members: o.parts.map(([role, pts]) => ({ type: 'way', ref: 0, role: role === 1 ? 'inner' : 'outer', geometry: pts.map(latLon) })),
    };
  }
  return { type: 'way', id: o.id, bounds, geometry: o.parts[0][1].map(latLon), tags: o.attrs };
}

/**
 * The elements the JS game's chunk query (buildings.js) would get from Overpass for a lat/lon bbox: buildings
 * (osmb), land cover (osml), the waterways of osmw (no water relations) and the roads of `roadClasses`. Ways
 * first, then relations, each by id, like Overpass. Null to ask Overpass.
 */
export async function bundleOverpass({ minLat, minLon, maxLat, maxLon }, roadClasses) {
  try {
    let minE = Infinity; let minN = Infinity; let maxE = -Infinity; let maxN = -Infinity;
    for (const [lat, lon] of [[minLat, minLon], [minLat, maxLon], [maxLat, minLon], [maxLat, maxLon]]) {
      const { x, y } = utmForward(lat, lon);
      minE = Math.min(minE, x); maxE = Math.max(maxE, x); minN = Math.min(minN, y); maxN = Math.max(maxN, y);
    }
    const M = LATLON_MARGIN;
    const asks = [{ group: 'osm', layer: 'osmb' }, { group: 'osm', layer: 'osml' }, { group: 'osm', layer: 'osmw' },
      { group: 'roads', layer: 'roads' }];
    const found = await objectsIn(asks, [minE - M, minN - M, maxE + M, maxN + M], [minLon, minLat, maxLon, maxLat]);
    if (!found) return null;
    const classes = new Set(roadClasses);
    const elements = found.objs
      .filter(({ layer, obj }) => (layer === 'osmw' ? obj.gtype !== RELATION
        : layer === 'roads' ? classes.has(obj.attrs.highway) : true))
      .map(({ obj }) => overpassElement(obj))
      .sort((a, b) => (a.type === b.type ? a.id - b.id : a.type === 'way' ? -1 : 1));
    log.info(`osm: ${elements.length} elements from the bundle (${found.cells.join(' ')})`);
    return elements;
  } catch (error) {
    log.warn(`bundle failed, asking Overpass: ${error.message}`);
    return null;
  }
}
