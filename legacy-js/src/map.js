import L from 'leaflet';
import 'leaflet/dist/leaflet.css';
import { logger } from './log.js';
import { NORWAY_BOUNDS, isInNorway } from './worldgen.js';
import { parseLatLon } from './geo.js';
import { listRoutes, saveRoute, deleteRoute, describeSaved } from './saved.js';
// Mainland Norway and its larger islands as [lat, lon] rings (geoBoundaries
// gbOpen ADM0, CC BY 4.0; simplified to ~1 km). Svalbard and Jan Mayen are
// outside the game's box and left out.
import NORWAY_RINGS from './norway-outline.json';
import { cache } from './cache.js';
import { copyText } from './share.js';
import { searchPlaces } from './places.js';

/**
 * 2D route picker (Phase 2 of the V3 plan).
 *
 * A Leaflet map sits over the game (CHOOSE ROUTE, opened from the start screen or the minimap). Search a place name in
 * the START / FINISH boxes, or click once for the start and once for the finish (or type "lat, lon"), then "Generate
 * route" hands the two lat/lon pairs to `main.js`: OSRM for the road profiles,
 * the game's own A* for "off-road". One point plus FREE DRIVE streams the
 * world around that spot instead.
 */

const log = logger('map');

const TILE_URL = 'https://tile.openstreetmap.org/{z}/{x}/{y}.png';
const ATTRIBUTION = '&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a> contributors';

/** OSM tiles served through the local cache (a blob URL per tile). */
const CachedTileLayer = L.TileLayer.extend({
  createTile(coords, done) {
    const img = document.createElement('img');
    img.alt = '';
    img.setAttribute('role', 'presentation');
    const url = this.getTileUrl(coords);
    cache.fetch(url, async () => {
      // The tile servers refuse a request without a referrer (OSM tile usage policy).
      const response = await fetch(url, { referrerPolicy: 'strict-origin-when-cross-origin' });
      if (!response.ok) throw new Error(`HTTP ${response.status}`);
      return response.blob();
    }, { kind: 'tile' }).then((blob) => {
      const objectUrl = URL.createObjectURL(blob);
      img.onload = () => { URL.revokeObjectURL(objectUrl); done(null, img); };
      img.onerror = () => { URL.revokeObjectURL(objectUrl); done(new Error('tile decode failed'), img); };
      img.src = objectUrl;
    }).catch((error) => done(error, img));
    return img;
  },
});

function markerIcon(label, color) {
  return L.divIcon({
    className: 'route-pin',
    html: `<span style="--pin:${color}">${label}</span>`,
    iconSize: [30, 38],
    iconAnchor: [15, 34],
    popupAnchor: [0, -30],
  });
}

export function createMapPicker({ getTerrain, onRoute, onFreeDrive = null, onSave = null, onLoad = null, onTourist = null, onShare = null, onSharePosition = null, onSnap = null }) {
  const root = document.getElementById('mapPicker');
  const mapEl = document.getElementById('mapCanvas');
  const statusEl = document.getElementById('mapStatus');
  const generateBtn = document.getElementById('mapGenerate');
  const coordEl = document.getElementById('mapCoord');
  const closeBtn = document.getElementById('mapClose');
  const stageBtn = document.getElementById('mapUseStage');
  const freeBtn = document.getElementById('mapFreeDrive');
  const profileEl = document.getElementById('mapProfile');
  const savedEl = document.getElementById('mapSaved');
  const loadBtn = document.getElementById('mapLoad');
  const deleteBtn = document.getElementById('mapDelete');
  const saveNameEl = document.getElementById('mapSaveName');
  const saveBtn = document.getElementById('mapSave');
  const shareBtn = document.getElementById('mapShareRoute');
  const sharePosBtn = document.getElementById('mapSharePosition');
  const touristEl = document.getElementById('touristPick');
  const touristInput = document.getElementById('touristInput');
  const touristList = document.getElementById('touristList');
  if (!root || !mapEl) log.error('map picker DOM is missing');
  let map = null;
  let boundsRect = null;
  let markers = [];
  let pins = { a: null, b: null };     // the A and B markers
  let raw = { a: null, b: null };      // where A and B were picked, before snapping
  let snapSeq = { a: 0, b: 0 };        // drops a snap answer that arrives after the pin moved again
  let stageLine = null;
  let carMarker = null;
  let points = { a: null, b: null };
  let busy = false;
  let visible = false;
  let lastRoute = null;
  let tourist = [];

  function setStatus(text, kind = '') {
    if (!statusEl) return;
    statusEl.textContent = text;
    statusEl.className = `map-status ${kind}`.trim();
  }

  function updateButtons() {
    if (generateBtn) generateBtn.disabled = busy || !points.a || !points.b;
    if (generateBtn) generateBtn.textContent = busy ? 'ROUTING…' : 'GENERATE ROUTE';
    if (freeBtn) freeBtn.disabled = busy || !points.a || !onFreeDrive;
    const picked = Boolean(savedEl?.value);
    if (loadBtn) loadBtn.disabled = busy || !picked || !onLoad;
    if (deleteBtn) deleteBtn.disabled = busy || !picked;
    if (saveBtn) saveBtn.disabled = busy || !onSave;
  }

  /** Fill the saved-routes select, keeping the current choice if it still exists. */
  function refreshSaved() {
    if (!savedEl) return;
    const current = savedEl.value;
    const routes = listRoutes();
    savedEl.innerHTML = '';
    const head = document.createElement('option');
    head.value = '';
    head.textContent = routes.length ? `SAVED ROUTES (${routes.length})…` : 'NO SAVED ROUTES YET';
    savedEl.appendChild(head);
    for (const r of routes) {
      const opt = document.createElement('option');
      opt.value = r.name;
      opt.textContent = `${r.name} — ${describeSaved(r)}`;
      savedEl.appendChild(opt);
    }
    savedEl.value = routes.some((r) => r.name === current) ? current : '';
    updateButtons();
  }

  function clearMarkers() {
    for (const box of boxes) box.input.value = '';
    for (const m of markers) m.remove();
    markers = [];
    pins = { a: null, b: null };
    raw = { a: null, b: null };
    points = { a: null, b: null };
    updateButtons();
  }

  const profile = () => profileEl?.value || 'driving';

  function place(point, kind) {
    raw[kind] = point;
    points[kind] = point;
    const marker = L.marker([point.lat, point.lon], {
      icon: markerIcon(kind.toUpperCase(), kind === 'a' ? '#8fe6a3' : '#f0ce58'),
      draggable: true,
    }).addTo(map);
    marker.on('dragend', () => {
      const ll = marker.getLatLng();
      raw[kind] = { lat: ll.lat, lon: ll.lng };
      points[kind] = raw[kind];
      boxOf(kind).input.value = '';   // a place name stays only while its pin has not moved
      setStatus(`${kind.toUpperCase()} moved.`);
      snapPin(kind);
    });
    markers.push(marker);
    pins[kind] = marker;
    updateButtons();
    snapPin(kind);
  }

  /**
   * Put the pin on the nearest road of the chosen profile within 1 km of
   * where it was picked (OSRM `/nearest`), and say how far it moved. Off-road
   * keeps the raw pick; so does a pin with no road near it, with a warning,
   * and a pin OSRM could not be asked about.
   */
  async function snapPin(kind) {
    const pin = pins[kind];
    const pick = raw[kind];
    if (!pin || !pick) return;
    const seq = ++snapSeq[kind];
    const label = kind === 'a' ? 'Start' : 'Finish';
    const next = kind === 'a' && !points.b
      ? ' Click the finish point, or press FREE DRIVE HERE.'
      : points.a && points.b ? ' Press GENERATE ROUTE to build that world.' : '';
    if (profile() === 'offroad' || !onSnap) {
      points[kind] = pick;
      pin.setLatLng([pick.lat, pick.lon]);
      return;
    }
    try {
      const road = await onSnap(pick, profile());
      if (seq !== snapSeq[kind] || pins[kind] !== pin) return; // picked again meanwhile
      if (!road) {
        points[kind] = pick;
        pin.setLatLng([pick.lat, pick.lon]);
        setStatus(`${label}: no ${profile()} road within 1 km. Move the pin nearer a mapped road or trail, or route by off-road.`, 'err');
        return;
      }
      points[kind] = { lat: road.lat, lon: road.lon };
      pin.setLatLng([road.lat, road.lon]);
      setStatus(`${label} snapped ${Math.round(road.distance)} m onto ${road.name || 'the nearest road'}.${next}`, 'ok');
    } catch (error) {
      if (seq !== snapSeq[kind] || pins[kind] !== pin) return;
      points[kind] = pick;
      setStatus(`${label} set where you picked; ${error.message}`);
    }
  }
  // A new profile has different roads: snap both pins again (or un-snap them for off-road).
  profileEl?.addEventListener('change', () => { snapPin('a'); snapPin('b'); });

  function ensureMap() {
    if (map) return map;
    log.info('creating Leaflet map');
    // Norway only: the map cannot be panned or zoomed out beyond the
    // country's box, tiles are only requested inside it, and every other
    // country (and the sea beyond the coast) is shaded by a world polygon
    // with Norway cut out of it.
    const norway = norwayBounds();
    map = L.map(mapEl, {
      zoomControl: true,
      attributionControl: true,
      minZoom: 4,
      maxZoom: 18,
      worldCopyJump: false,
      // No CSS zoom/fade animations: they depend on animation frames that a
      // background tab never gets, which leaves the panes stuck mid-zoom.
      zoomAnimation: false,
      fadeAnimation: false,
      markerZoomAnimation: false,
      maxBounds: norway.pad(0.02),
      maxBoundsViscosity: 1.0,
    }).setView([64.5, 12], 4);
    new CachedTileLayer(TILE_URL, { attribution: ATTRIBUTION, maxZoom: 19, bounds: norway }).addTo(map);
    const mask = L.polygon(
      [[[-89, -180], [89, -180], [89, 180], [-89, 180]], ...NORWAY_RINGS],
      { stroke: false, fillColor: '#0b100d', fillOpacity: 0.78, interactive: false, fillRule: 'evenodd' },
    ).addTo(map);
    // The outline is ~1 km coarse: close in it would shade real shoreline,
    // so it only shows at country and regional zooms.
    const toggleMask = () => { if (map.getZoom() > 11) map.removeLayer(mask); else if (!map.hasLayer(mask)) mask.addTo(map); };
    map.on('zoomend', toggleMask);
    boundsRect = L.rectangle([[-1, -1], [1, 1]], {
      color: '#f0ce58',
      weight: 2,
      dashArray: '6 6',
      fill: false,
      interactive: false,
    }).addTo(map);

    // Leaflet calls the longitude `lng`; the game uses `lon` everywhere.
    map.on('click', (event) => pick(event.latlng.lat, event.latlng.lng));

    return map;
  }

  /** Place the next pin: A, then B, then start over with a new A. */
  function pick(lat, lon) {
    if (busy) return;
    if (!isInNorway(lat, lon)) {
      setStatus('That spot is outside Norway. Pick a start and finish inside the country.', 'err');
      return;
    }
    if (!points.a || (points.a && points.b)) {
      clearMarkers();
      setStatus('Start set. Click the finish point for a stage, or press FREE DRIVE HERE.');
      place({ lat, lon }, 'a');
    } else {
      setStatus('Both points set. Press GENERATE ROUTE to build that world.');
      boxOf('b').input.value = '';
      place({ lat, lon }, 'b');
    }
    updateButtons();
  }

  // ---- Place search (Kartverket stedsnavn, src/places.js): START / FINISH boxes above the map ----------------
  // A chosen place becomes that pin (the other pin stays) and is snapped to the road like a click.
  const boxes = ['a', 'b'].map((kind) => ({
    kind,
    input: document.getElementById(`place-${kind}`),
    list: document.getElementById(`place-${kind}-list`),
    items: [],
    active: -1,
    timer: 0,
    ctrl: null,
  })).filter((box) => box.input && box.list);
  const boxOf = (kind) => boxes.find((box) => box.kind === kind) || { input: {} };

  function showList(box) {
    box.list.replaceChildren(...box.items.map((p, i) => {
      const li = document.createElement('li');
      li.id = `place-${box.kind}-opt${i}`;
      li.setAttribute('role', 'option');
      li.setAttribute('aria-selected', i === box.active ? 'true' : 'false');
      li.append(p.name, Object.assign(document.createElement('span'), { textContent: ` — ${p.type}, ${p.kommune}` }));
      li.addEventListener('mousedown', (e) => e.preventDefault());   // keep focus: no blur before the click
      li.addEventListener('click', () => choosePlace(box, i));
      return li;
    }));
    const open = box.items.length > 0 && document.activeElement === box.input;
    box.list.hidden = !open;
    box.input.setAttribute('aria-expanded', open ? 'true' : 'false');
    if (open && box.active >= 0) {
      box.input.setAttribute('aria-activedescendant', `place-${box.kind}-opt${box.active}`);
      box.list.children[box.active].scrollIntoView({ block: 'nearest' });
    } else box.input.removeAttribute('aria-activedescendant');
  }
  function hideList(box) {
    box.list.hidden = true;
    box.input.setAttribute('aria-expanded', 'false');
  }
  async function runSearch(box) {
    const q = box.input.value.trim();
    box.ctrl?.abort();
    box.ctrl = null;
    if (q.length < 2) { box.items = []; box.active = -1; showList(box); return; }
    const ctrl = new AbortController();
    let timedOut = false;
    const timeout = setTimeout(() => { timedOut = true; ctrl.abort(); }, 8000);
    box.ctrl = ctrl;
    try {
      box.items = await searchPlaces(q, { signal: ctrl.signal });
      box.active = box.items.length ? 0 : -1;
      showList(box);
      if (!box.items.length) setStatus(`No place called “${q}” found. Try another spelling, or click the map.`, 'err');
    } catch (error) {
      if (ctrl.signal.aborted && !timedOut) return;   // a newer search replaced this one
      box.items = [];
      showList(box);
      setStatus(`Place search failed (${timedOut ? 'no answer' : navigator.onLine === false ? 'offline' : error.message}). Click the map to set the pin instead.`, 'err');
    } finally {
      clearTimeout(timeout);
      if (box.ctrl === ctrl) box.ctrl = null;
    }
  }
  function choosePlace(box, i) {
    const p = box.items[i];
    if (!p || busy || !map) return;
    box.input.value = p.name;
    box.items = [];
    box.active = -1;
    hideList(box);
    box.input.blur();   // phones: the keyboard goes away so the map shows
    const kind = box.kind;
    if (pins[kind]) {
      pins[kind].remove();
      markers = markers.filter((m) => m !== pins[kind]);
      pins[kind] = null;
    }
    setStatus(`${kind === 'a' ? 'Start' : 'Finish'}: ${p.name} — finding the nearest road…`);
    place({ lat: p.lat, lon: p.lon }, kind);
    if (points.a && points.b) {
      map.fitBounds(L.latLngBounds([[points.a.lat, points.a.lon], [points.b.lat, points.b.lon]]).pad(0.2), { maxZoom: 13 });
    } else map.setView([p.lat, p.lon], 13);
  }
  for (const box of boxes) {
    box.input.addEventListener('input', () => {
      clearTimeout(box.timer);
      box.timer = setTimeout(() => runSearch(box), 300);
    });
    box.input.addEventListener('focus', () => showList(box));
    box.input.addEventListener('blur', () => hideList(box));
    // Keys typed in a box are the box's (R, M, WASD ... are game keys); Esc closes the list, then the screen.
    box.input.addEventListener('keydown', (e) => {
      const n = box.items.length;
      const open = !box.list.hidden;
      if (e.key === 'Escape' && !open) return;
      e.stopPropagation();
      if (e.key === 'ArrowDown' || e.key === 'ArrowUp') {
        if (!n) return;
        e.preventDefault();
        box.active = open ? (box.active + (e.key === 'ArrowDown' ? 1 : n - 1)) % n : Math.max(box.active, 0);
        showList(box);
      } else if (e.key === 'Enter') {
        e.preventDefault();
        clearTimeout(box.timer);
        if (open && n) choosePlace(box, Math.max(box.active, 0));
        else runSearch(box);
      } else if (e.key === 'Escape') {
        e.preventDefault();
        hideList(box);
      }
    });
  }

  const norwayBounds = () => L.latLngBounds(
    [NORWAY_BOUNDS.minLat, NORWAY_BOUNDS.minLon],
    [NORWAY_BOUNDS.maxLat, NORWAY_BOUNDS.maxLon],
  );

  function fitNorway() {
    if (!map) return;
    const bounds = norwayBounds();
    if (boundsRect) boundsRect.setBounds(bounds);
    map.fitBounds(bounds, { padding: [12, 12] });
    // Never zoom out past the whole country.
    map.setMinZoom(Math.max(3, map.getBoundsZoom(bounds, false, L.point(12, 12))));
  }

  function terrainCorners(terrain) {
    const b = terrain.streaming
      ? terrain.bounds
      : {
        minX: -terrain.sizeX / 2,
        maxX: terrain.sizeX / 2,
        minZ: -terrain.sizeZ / 2,
        maxZ: terrain.sizeZ / 2,
      };
    return [
      terrain.latLonFromWorld(b.minX, b.minZ),
      terrain.latLonFromWorld(b.maxX, b.minZ),
      terrain.latLonFromWorld(b.maxX, b.maxZ),
      terrain.latLonFromWorld(b.minX, b.maxZ),
    ].map((p) => [p.lat, p.lon]);
  }

  function fitToTerrain(terrain) {
    if (!map) return;
    if (!terrain) {
      fitNorway();
      return;
    }
    const corners = terrainCorners(terrain);
    if (boundsRect) boundsRect.setBounds(corners);
    if (terrain.generated) {
      // Zoom to the world that was generated for the current stage.
      map.fitBounds(L.latLngBounds(corners), { padding: [24, 24] });
      return;
    }
    // The baked demo tile is tiny: show the whole country so the player can
    // pick points anywhere, and outline the small loaded world as a hint.
    fitNorway();
  }

  /** Draw the stage being driven and where the car is. */
  function showCurrent({ stage = null, car = null } = {}) {
    stageLine?.remove();
    carMarker?.remove();
    stageLine = null;
    carMarker = null;
    if (stage?.length > 1) {
      stageLine = L.polyline(stage.map((p) => [p.lat, p.lon]), {
        color: '#f0ce58', weight: 4, opacity: 0.9, interactive: false,
      }).addTo(map);
    }
    if (car) {
      carMarker = L.marker([car.lat, car.lon], {
        icon: L.divIcon({ className: 'car-pin', html: '<span>▲ YOU</span>', iconSize: [60, 16], iconAnchor: [30, 8] }),
        interactive: false,
        zIndexOffset: 1000,
      }).addTo(map);
    }
  }

  function open(terrain, route, current = {}) {
    if (!root || !mapEl) return;
    ensureMap();
    lastRoute = route;
    clearMarkers();
    refreshSaved();
    stageLine?.remove();
    carMarker?.remove();
    stageLine = null;
    carMarker = null;
    setStatus('Search a place name above or click anywhere in Norway to set the START point, then the FINISH — or FREE DRIVE from the start.');
    root.classList.remove('hidden');
    visible = true;
    // Leaflet needs a size recalculation after the container is shown. Fit the
    // terrain bounds only once it knows how big it is, otherwise fitBounds
    // computes a zoom for a zero-sized viewport and shows half of Europe.
    // rAF can stay paused in a background tab, so a timer backs it up.
    let fitted = false;
    const fit = () => {
      if (fitted) return;
      fitted = true;
      map?.invalidateSize();
      if (current.stage?.length > 1) {
        // The stage being driven, with room around it; zoom out for the country.
        map.fitBounds(L.latLngBounds(current.stage.map((p) => [p.lat, p.lon])).pad(0.35), { maxZoom: 14 });
        if (boundsRect) boundsRect.setBounds(norwayBounds());
      } else if (current.car) {
        map.setView([current.car.lat, current.car.lon], 13);
        if (boundsRect) boundsRect.setBounds(norwayBounds());
      } else {
        fitToTerrain(terrain);
      }
      // Added after the view is final, so the overlay is projected at this zoom.
      showCurrent(current);
    };
    requestAnimationFrame(fit);
    window.setTimeout(fit, 150);
    log.info('opened route map');
  }

  function close() {
    root?.classList.add('hidden');
    visible = false;
    busy = false;
    updateButtons();
  }

  function useStage() {
    const terrain = getTerrain();
    if (!terrain || !lastRoute) return;
    clearMarkers();
    const a = terrain.latLonFromWorld(lastRoute.start.x, lastRoute.start.z);
    const b = terrain.latLonFromWorld(lastRoute.finish.x, lastRoute.finish.z);
    place({ lat: a.lat, lon: a.lon }, 'a');
    place({ lat: b.lat, lon: b.lon }, 'b');
    setStatus('Loaded the current stage. Press GENERATE ROUTE to re-route it.');
  }

  if (generateBtn) {
    generateBtn.addEventListener('click', async () => {
      if (!points.a || !points.b || busy) return;
      busy = true;
      updateButtons();
      setStatus(profileEl?.value === 'offroad' ? 'Routing across the terrain…' : 'Asking OSRM for a road…');
      const started = performance.now();
      try {
        const answer = await onRoute({
          a: points.a,
          b: points.b,
          profile: profileEl?.value || 'driving',
        });
        log.info(`OSRM map route finished in ${(performance.now() - started).toFixed(0)} ms`);
        setStatus(answer.message, answer.ok ? 'ok' : 'err');
        if (answer.ok) {
          busy = false;
          close();
          return;
        }
      } catch (error) {
        log.error('map route failed', error);
        setStatus(error.message || 'Routing failed.', 'err');
      } finally {
        busy = false;
        updateButtons();
      }
    });
  }
  freeBtn?.addEventListener('click', async () => {
    if (!points.a || busy || !onFreeDrive) return;
    busy = true;
    updateButtons();
    setStatus('Streaming the world around your start point…');
    try {
      const answer = await onFreeDrive({ a: points.a });
      setStatus(answer.message, answer.ok ? 'ok' : 'err');
      if (answer.ok) {
        busy = false;
        close();
        return;
      }
    } catch (error) {
      log.error('free drive failed', error);
      setStatus(error.message || 'Free drive failed.', 'err');
    } finally {
      busy = false;
      updateButtons();
    }
  });
  coordEl?.addEventListener('keydown', (event) => {
    if (event.key !== 'Enter') return;
    const ll = parseLatLon(coordEl.value);
    if (!ll) {
      setStatus('Type a coordinate pair like 58.98, 6.19 and press Enter.', 'err');
      return;
    }
    coordEl.value = '';
    pick(ll.lat, ll.lon);
    map?.setView([ll.lat, ll.lon], Math.max(map.getZoom(), 12));
  });
  savedEl?.addEventListener('change', updateButtons);
  saveBtn?.addEventListener('click', () => {
    const described = onSave?.();
    if (!described) {
      setStatus('Nothing to save yet: drive a stage or free drive first, then save it here.', 'err');
      return;
    }
    const name = saveNameEl?.value || '';
    if (!name.trim()) {
      setStatus('Give the route a name first.', 'err');
      saveNameEl?.focus();
      return;
    }
    const entry = saveRoute(name, described);
    if (!entry) {
      setStatus('Could not save (storage blocked?).', 'err');
      return;
    }
    if (saveNameEl) saveNameEl.value = '';
    refreshSaved();
    savedEl.value = entry.name;
    updateButtons();
    setStatus(`Saved "${entry.name}". Pick it from SAVED ROUTES any time.`, 'ok');
    log.info(`saved route "${entry.name}" (${described.kind})`);
  });
  const shareWith = async (getUrl, missing) => {
    const url = getUrl?.();
    if (!url) {
      setStatus(missing, 'err');
      return;
    }
    const copied = await copyText(url);
    setStatus(`${copied ? 'Link copied: ' : 'Share this link: '}${url}`, 'ok');
    log.info(`share link ${url}`);
  };
  shareBtn?.addEventListener('click', () => shareWith(onShare, 'Nothing to share yet: drive a stage or free drive first.'));
  sharePosBtn?.addEventListener('click', () => shareWith(onSharePosition, 'No position yet: start a drive first.'));
  deleteBtn?.addEventListener('click', () => {
    const name = savedEl?.value;
    if (!name) return;
    deleteRoute(name);
    refreshSaved();
    setStatus(`Deleted "${name}".`);
  });
  loadBtn?.addEventListener('click', async () => {
    const name = savedEl?.value;
    const entry = listRoutes().find((r) => r.name === name);
    if (!entry || !onLoad || busy) return;
    busy = true;
    updateButtons();
    setStatus(`Loading "${entry.name}"…`);
    try {
      const answer = await onLoad(entry.route);
      setStatus(answer.message, answer.ok ? 'ok' : 'err');
      if (answer.ok) {
        busy = false;
        close();
        return;
      }
    } catch (error) {
      log.error('saved route failed', error);
      setStatus(error.message || 'Could not load that route.', 'err');
    } finally {
      busy = false;
      updateButtons();
    }
  });
  // NATIONAL TOURIST ROUTES beside the map (under it on a phone): SEARCH narrows the list by name, DRIVE routes the stage
  // from one end to the other (onTourist) and closes the screen like LOAD and GENERATE.
  function drawTourist() {
    if (!touristList) return;
    const q = (touristInput?.value || '').trim().toLowerCase();
    const shown = tourist.filter((r) => !q || r.name.toLowerCase().includes(q));
    touristList.replaceChildren(...shown.map((r) => {
      const li = document.createElement('li');
      li.dataset.id = r.id;
      const text = document.createElement('div');
      text.className = 'tourist-text';
      const name = Object.assign(document.createElement('div'), { className: 'tourist-name', textContent: r.name, title: r.name });
      const info = Object.assign(document.createElement('div'), { className: 'tourist-info', textContent: `${Math.round(r.km)} km of road` });
      text.append(name, info);
      const drive = Object.assign(document.createElement('button'), { className: 'primary', textContent: 'DRIVE' });
      drive.addEventListener('click', () => driveTourist(r));
      li.append(text, drive);
      return li;
    }));
    if (!shown.length) {
      touristList.append(Object.assign(document.createElement('li'), { className: 'tourist-empty', textContent: `No tourist route matches “${touristInput.value.trim()}”.` }));
    }
  }
  async function driveTourist(r) {
    if (!onTourist || busy) return;
    busy = true;
    updateButtons();
    setStatus(`Routing ${r.name} (${Math.round(r.km)} km)…`);
    try {
      const answer = await onTourist(r);
      setStatus(answer.message, answer.ok ? 'ok' : 'err');
      if (answer.ok) {
        busy = false;
        close();
        return;
      }
    } catch (error) {
      log.error('tourist route failed', error);
      setStatus(error.message || `${r.name} could not be routed.`, 'err');
    } finally {
      busy = false;
      updateButtons();
    }
  }
  touristInput?.addEventListener('input', drawTourist);
  // Keys typed in the box are the box's: without this R restarted, M muted and WASD drove while typing a name.
  // Esc clears the search, and on an empty box closes the screen like anywhere else on it.
  touristInput?.addEventListener('keydown', (event) => {
    if (event.key === 'Escape' && !touristInput.value) return;
    event.stopPropagation();
    if (event.key === 'Escape') { event.preventDefault(); touristInput.value = ''; drawTourist(); }
  });
  /** Fill the NATIONAL TOURIST ROUTES list ([{ id, name, a, b, km }], src/tourist.js); hidden while empty. */
  function setTouristRoutes(routes) {
    tourist = routes || [];
    if (touristEl) touristEl.hidden = tourist.length === 0;
    drawTourist();
    map?.invalidateSize();
  }

  closeBtn?.addEventListener('click', close);
  stageBtn?.addEventListener('click', useStage);
  window.addEventListener('keydown', (event) => {
    if (event.code === 'Escape' && visible) close();
  });

  return {
    open,
    close,
    isOpen: () => visible,
    setTouristRoutes,
    invalidate: () => map?.invalidateSize(),
    getMap: () => map,
  };
}
