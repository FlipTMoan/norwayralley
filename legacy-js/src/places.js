/**
 * Place search for the CHOOSE ROUTE screen's START / FINISH boxes: Kartverket's place-name register (stedsnavn API),
 * asked directly and uncached like the Unity game's template (unity/Assets/WebGLTemplates/Rally/index.html,
 * placeQuery / rankPlaces); keep the two alike.
 */
import { isInNorway } from './worldgen.js';

const PLACES = 'https://ws.geonorge.no/stedsnavn/v1/navn';
// Towns and villages first, then parts of towns and small settlements, then municipalities; all else after.
const TIER = {
  By: 0, Tettsted: 0,
  Tettsteddel: 1, Bydel: 1, Tettbebyggelse: 1, 'Bygdelag (bygd)': 1, Grend: 1, 'Statistisk tettsted': 1, Hyttefelt: 1,
  Kommune: 2, Poststed: 2,
};
const MAX_ROWS = 12;

/** One stedsnavn request: prefix search (`q*`), fuzzy matching on request. Resolves to the raw `navn` rows. */
export async function placeQuery(q, { fuzzy = false, signal } = {}) {
  const params = new URLSearchParams({
    sok: q.includes('*') ? q : `${q}*`,
    fuzzy: String(fuzzy),
    utkoordsys: '4258',
    treffPerSide: '500',
    filtrer: 'navn.skrivemåte,navn.navneobjekttype,navn.kommuner.kommunenavn,navn.representasjonspunkt',
  });
  const response = await fetch(`${PLACES}?${params}`, { signal });
  if (!response.ok) throw new Error(`HTTP ${response.status}`);
  return (await response.json()).navn || [];
}

/**
 * Settlements first, then exact / prefix matches, else the API's order; one row per name + municipality (+ type off
 * the settlement tiers); only places in a Norwegian municipality inside the game's box (no exonyms, no Svalbard).
 * Rows are `{ name, type, kommune, lat, lon }`, at most 12.
 */
export function rankPlaces(q, rows) {
  const lq = q.replace(/\*/g, '').toLowerCase();
  const seen = new Set();
  const out = [];
  rows.map((r, i) => {
    const type = (r.navneobjekttype || '').trim();
    const name = r['skrivemåte'] || '';
    const ln = name.toLowerCase();
    const pt = r.representasjonspunkt || {};
    return {
      name,
      type: type.replace(/ \(.*\)$/, '').toLowerCase(),
      kommune: (r.kommuner || []).map((k) => k.kommunenavn).join(', '),
      lat: pt.nord,
      lon: pt['øst'],
      tier: type in TIER ? TIER[type] : 3,
      match: ln === lq ? 0 : ln.startsWith(lq) ? 1 : 2,
      i,
    };
  }).filter((p) => p.name && p.kommune && Number.isFinite(p.lat) && Number.isFinite(p.lon) && isInNorway(p.lat, p.lon))
    .sort((a, b) => a.tier - b.tier || a.match - b.match || a.i - b.i)
    .forEach((p) => {
      const key = `${p.name.toLowerCase()}|${p.kommune}|${p.tier < 3 ? '' : p.type}`;
      if (!seen.has(key) && out.length < MAX_ROWS) {
        seen.add(key);
        out.push({ name: p.name, type: p.type, kommune: p.kommune, lat: p.lat, lon: p.lon });
      }
    });
  return out;
}

/** Search a place name: prefix first; a typo finds nothing that way, so then fuzzy. Ranked rows (see rankPlaces). */
export async function searchPlaces(q, { signal } = {}) {
  let rows = await placeQuery(q, { signal });
  if (!rows.length) rows = await placeQuery(q, { fuzzy: true, signal });
  return rankPlaces(q, rows);
}
