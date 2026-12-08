/**
 * The National Tourist Routes (NVDB 777 Turistveg) for the start screen's TOURIST ROUTE picker (owner 2026-12-08:
 * pick one from a dropdown / search). From the map data bundle's Norway-wide file, else NVDB in one cached request.
 * A route becomes a stage from one end to the other (OSRM), like a route picked on the map. The Unity game has the
 * same logic (NvdbSource.FetchTouristRoutes / ParseTouristRoute); keep the two alike.
 */
import { cachedJson } from './cache.js';
import { utmInverse } from './geo.js';
import { bundleGlobalNvdb } from './bundle.js';

const NVDB_777 = 'https://nvdbapiles.atlas.vegvesen.no/vegobjekter/api/v4/vegobjekter/777?srid=5973&inkluder=geometri,egenskaper&antall=100';
const NVDB_HEADERS = { 'X-Client': 'norwayralley', Accept: 'application/json' };
const PROP_NAME = 8129;
const PROP_STATUS = 8128;

/** The parts of a (MULTI)LINESTRING (Z) as [[e, n], …] lists. */
export function wktParts(wkt) {
  const parts = [];
  for (const m of String(wkt || '').matchAll(/\(([^()]*)\)/g)) {
    const pts = m[1].split(',').map((t) => t.trim().split(/\s+/).map(Number)).filter((v) => v.length >= 2 && Number.isFinite(v[0]) && Number.isFinite(v[1]));
    if (pts.length > 1) parts.push(pts.map((v) => [v[0], v[1]]));
  }
  return parts;
}

const prop = (obj, id) => obj.egenskaper?.find((e) => e.id === id)?.verdi;
const dist = (p, q) => Math.hypot(p[0] - q[0], p[1] - q[1]);

/** { id, name, a: {lat, lon}, b: {lat, lon}, km } of one NVDB 777 object; null for a future route or no line. */
export function parseTouristRoute(obj) {
  const status = prop(obj, PROP_STATUS);
  if (typeof status === 'string' && /framtidig/i.test(status)) return null;
  const name = prop(obj, PROP_NAME);
  const parts = wktParts(obj.geometri?.wkt);
  if (!name || !parts.length) return null;
  let length = 0;
  const ends = [];
  for (const part of parts) {
    for (let i = 1; i < part.length; i++) length += dist(part[i - 1], part[i]);
    ends.push(part[0], part[part.length - 1]);
  }
  // A route with ferries has several parts: the stage runs between the part ends farthest apart.
  let a = ends[0]; let b = ends[ends.length - 1]; let best = -1;
  for (let i = 0; i < ends.length; i++) {
    for (let j = i + 1; j < ends.length; j++) {
      const d = dist(ends[i], ends[j]);
      if (d > best) { best = d; a = ends[i]; b = ends[j]; }
    }
  }
  const ll = (p) => { const r = utmInverse(p[0], p[1]); return { lat: r.lat, lon: r.lon }; };
  return { id: String(obj.id), name, a: ll(a), b: ll(b), km: length / 1000 };
}

/** All National Tourist Routes, sorted by name. */
export async function fetchTouristRoutes({ signal } = {}) {
  const data = (await bundleGlobalNvdb(777)) || await cachedJson(NVDB_777, { headers: NVDB_HEADERS }, { kind: 'nvdb', signal });
  return (data.objekter || []).map(parseTouristRoute).filter(Boolean).sort((p, q) => p.name.localeCompare(q.name, 'nb'));
}
