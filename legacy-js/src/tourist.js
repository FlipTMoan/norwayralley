/**
 * The National Tourist Routes (NVDB 777 Turistveg) for the start screen's TOURIST ROUTE picker (owner 2026-12-08:
 * pick one from a dropdown / search). From NVDB in one cached request.
 * A route becomes a stage along its own road (touristStagePoints: OSRM through points on the NVDB line), at most the
 * first 30 km of it. The Unity game parses the routes the same way (NvdbSource.FetchTouristRoutes / ParseTouristRoute).
 */
import { cachedJson } from './cache.js';
import { utmInverse } from './geo.js';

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

/**
 * { id, name, a: {lat, lon}, b: {lat, lon}, km, line } of one NVDB 777 object; null for a future route or no line.
 * `line` is the first part of the route ([{lat, lon}], a point every LINE_STEP m and its last point): the road itself,
 * in NVDB's order, up to the first ferry or gap of a route in several parts.
 */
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
  const first = parts[0];
  const line = [ll(first[0])];
  let since = 0;
  for (let i = 1; i < first.length; i++) {
    since += dist(first[i - 1], first[i]);
    if (since >= LINE_STEP || i === first.length - 1) { line.push(ll(first[i])); since = 0; }
  }
  return { id: String(obj.id), name, a: ll(a), b: ll(b), km: length / 1000, line };
}

const LINE_STEP = 100;   // metres between the kept points of a route's line

/** Metres between two {lat, lon} (equirectangular; the points are close together). */
function metres(p, q) {
  const k = Math.cos(((p.lat + q.lat) / 2) * Math.PI / 180);
  return Math.hypot((q.lat - p.lat) * 110950, (q.lon - p.lon) * 111320 * k);
}

/**
 * Where a tourist-route stage goes: the start of the route's line, a via point every `spacing` m along it, and the point
 * `maxM` m along (or the line's end). OSRM routed through these follows the tourist road itself, not the straight line
 * between the two ends. Returns { points, km (along the line), trimmed (the line goes on past maxM) }.
 */
export function touristStagePoints(route, maxM, spacing = 3000) {
  const line = route.line || [route.a, route.b];
  const points = [line[0]];
  let along = 0;
  let nextVia = spacing;
  for (let i = 1; i < line.length; i++) {
    const step = metres(line[i - 1], line[i]);
    if (along + step >= maxM) {
      const t = (maxM - along) / step;
      points.push({ lat: line[i - 1].lat + (line[i].lat - line[i - 1].lat) * t, lon: line[i - 1].lon + (line[i].lon - line[i - 1].lon) * t });
      return { points, km: maxM / 1000, trimmed: true };
    }
    along += step;
    if (i === line.length - 1) points.push(line[i]);
    else if (along >= nextVia) { points.push(line[i]); nextVia = along + spacing; }
  }
  return { points, km: along / 1000, trimmed: false };
}

/** All National Tourist Routes, sorted by name. */
export async function fetchTouristRoutes({ signal } = {}) {
  const data = await cachedJson(NVDB_777, { headers: NVDB_HEADERS }, { kind: 'nvdb', signal });
  return (data.objekter || []).map(parseTouristRoute).filter(Boolean).sort((p, q) => p.name.localeCompare(q.name, 'nb'));
}
