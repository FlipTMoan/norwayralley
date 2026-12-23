/*
 * Browser glue the JS game used directly: URL params (share links, share.js), localStorage
 * (saved routes and settings, saved.js), the clipboard (share.js copyText), the document title,
 * and the Leaflet route-map overlay the template defines as window.rallyMap (map.js). Strings
 * returned to C# are malloc'd UTF-8 that the IL2CPP marshaller frees.
 */
mergeInto(LibraryManager.library, {
  $RallyDom: {
    cstr: function (s) {
      var size = lengthBytesUTF8(s) + 1;
      var ptr = _malloc(size);
      stringToUTF8(s, ptr, size);
      return ptr;
    },
  },

  /** location.search without the '?', e.g. "route=59.1,6.2;59.2,6.3&profile=driving". */
  RallyUrlParams__deps: ['$RallyDom'],
  RallyUrlParams: function () {
    return RallyDom.cstr((window.location.search || '').replace(/^\?/, ''));
  },

  /** history.replaceState with a new query string (empty clears it); the page does not reload. */
  RallyUrlReplace: function (queryPtr) {
    var query = UTF8ToString(queryPtr);
    var url = window.location.pathname + (query ? '?' + query : '') + window.location.hash;
    try { window.history.replaceState(null, '', url); } catch (e) { /* file:// */ }
  },

  RallyLocalGet__deps: ['$RallyDom'],
  RallyLocalGet: function (keyPtr) {
    var v = null;
    try { v = window.localStorage.getItem(UTF8ToString(keyPtr)); } catch (e) { /* private mode */ }
    return v == null ? 0 : RallyDom.cstr(v);
  },

  RallyLocalSet: function (keyPtr, valuePtr) {
    try { window.localStorage.setItem(UTF8ToString(keyPtr), UTF8ToString(valuePtr)); } catch (e) { /* quota / private mode */ }
  },

  /**
   * share.js copyText: navigator.clipboard, falling back to a hidden textarea + execCommand (no async clipboard, an
   * insecure origin, or writeText refused). Called from a click or key handled in the frame after the browser event:
   * still within the page's user activation.
   */
  /**
   * Shift+K: the 3D terrain map (3d_terrain on GitHub Pages) at the car's spot and the game's day, owner 2026-12-14. The game keeps the
   * link current here; the page opens it inside the key press itself (a new tab from Unity's late frame would be blocked as a pop-up).
   */
  RallySetTerrainMapUrl: function (urlPtr) {
    window.__rallyTerrainMap = UTF8ToString(urlPtr);
    if (window.__rallyTerrainMapKey) return;
    window.__rallyTerrainMapKey = true;
    window.addEventListener('keydown', function (e) {
      if (!e.shiftKey || e.ctrlKey || e.altKey || e.metaKey || (e.key !== 'K' && e.key !== 'k')) return;
      var t = e.target; if (t && (t.tagName === 'INPUT' || t.tagName === 'TEXTAREA')) return;
      if (window.__rallyTerrainMap) window.open(window.__rallyTerrainMap, '_blank', 'noopener');
    }, true);
  },

  RallyClipboardWrite: function (textPtr) {
    var text = UTF8ToString(textPtr);
    function fallback() {
      var ta = document.createElement('textarea');
      ta.value = text;
      ta.style.position = 'fixed';
      ta.style.opacity = '0';
      document.body.appendChild(ta);
      ta.select();
      try { document.execCommand('copy'); } catch (e) { /* unsupported */ }
      document.body.removeChild(ta);
    }
    if (navigator.clipboard && navigator.clipboard.writeText) {
      navigator.clipboard.writeText(text).catch(fallback);
      return;
    }
    fallback();
  },

  /** A touch device whose browser has the system's share sheet (on a PC COPY LINK is the quicker way). */
  RallyCanShare: function () {
    return navigator.share && window.matchMedia && window.matchMedia('(pointer: coarse)').matches ? 1 : 0;
  },

  /** The share sheet (SMS, Messenger, …); called like RallyClipboardWrite within the tap's activation. Refused: the link is copied; closed by the player: nothing. */
  RallyShare: function (titlePtr, textPtr, urlPtr) {
    var data = { title: UTF8ToString(titlePtr), text: UTF8ToString(textPtr), url: UTF8ToString(urlPtr) };
    var copy = function (e) {
      if (e && e.name === 'AbortError') return;
      if (navigator.clipboard && navigator.clipboard.writeText) navigator.clipboard.writeText(data.url).catch(function () {});
    };
    try { navigator.share(data).catch(copy); } catch (e) { copy(e); }
  },

  /**
   * The debug window's fixed facts, once per visit: "page\tbuild\tuserAgent" (page = origin + path, no query; build =
   * window.rallyBuild, which BuildWeb writes into index.html).
   */
  RallyPageInfo__deps: ['$RallyDom'],
  RallyPageInfo: function () {
    var page = window.location.origin + window.location.pathname;
    return RallyDom.cstr(page + '\t' + (window.rallyBuild || '') + '\t' + (navigator.userAgent || ''));
  },

  /** The wasm heap in bytes (it only grows). */
  RallyHeapBytes: function () { return HEAPU8.length; },

  /** The position map (K) as "left,top,right,bottom" fractions of the canvas, or "" when it is closed. */
  RallyMiniRect__deps: ['$RallyDom'],
  RallyMiniRect: function () {
    var m = document.getElementById('mini-map'), c = document.getElementById('unity-canvas');
    if (!m || !c || !m.classList.contains('open')) return RallyDom.cstr('');
    var r = m.getBoundingClientRect(), b = c.getBoundingClientRect();
    if (b.width <= 0 || b.height <= 0) return RallyDom.cstr('');
    return RallyDom.cstr([(r.left - b.left) / b.width, (r.top - b.top) / b.height, (r.right - b.left) / b.width, (r.bottom - b.top) / b.height].join(','));
  },

  RallySetTitle: function (titlePtr) { document.title = UTF8ToString(titlePtr); },

  /**
   * Open the Leaflet route picker (template: window.rallyMap). `optionsJson` carries
   * { start: {lat, lon}?, finish: {lat, lon}?, world: {minLat, minLon, maxLat, maxLon}? }.
   * Picks and buttons come back as SendMessage('Map', 'OnMapEvent', json).
   */
  RallyMapOpen: function (optionsPtr) {
    var options = {};
    try { options = JSON.parse(UTF8ToString(optionsPtr) || '{}'); } catch (e) { options = {}; }
    if (window.rallyMap) window.rallyMap.open(options);
  },

  RallyMapClose: function () { if (window.rallyMap) window.rallyMap.close(); },

  /** Status line under the map ("Click the map to set the START point…"). */
  RallyMapStatus: function (textPtr) { if (window.rallyMap) window.rallyMap.status(UTF8ToString(textPtr)); },

  /** Move a pin after a snap: which = 0 start, 1 finish. */
  RallyMapSetPin: function (which, lat, lon) { if (window.rallyMap) window.rallyMap.setPin(which, lat, lon); },

  /** Show the stage line on the map as [[lat, lon], …] JSON (empty clears). */
  RallyMapSetRoute: function (jsonPtr) {
    var pts = [];
    try { pts = JSON.parse(UTF8ToString(jsonPtr) || '[]'); } catch (e) { pts = []; }
    if (window.rallyMap) window.rallyMap.setRoute(pts);
  },

  /** Position map (K, template: window.rallyMini): open / close, the car's position and heading (degrees from north), the stage line. */
  RallyMiniOpen: function () { if (window.rallyMini) window.rallyMini.open(); },
  RallyMiniClose: function () { if (window.rallyMini) window.rallyMini.close(); },
  // Touch controls only for touch screens (owner 2026-12-10: no BRAKE / GAS / DRIFT circles on desktops): a phone or tablet
  // (primary pointer coarse), or any device once a finger has touched the page. Unity's own Touchscreen device exists in
  // desktop Chrome too, so it cannot tell.
  RallyTouchUi: function () {
    var t = window.__rallyTouch;
    if (!t) {
      t = window.__rallyTouch = { on: !!(window.matchMedia && matchMedia('(pointer: coarse)').matches) };
      window.addEventListener('touchstart', function () { t.on = true; }, { capture: true, passive: true });
    }
    return t.on ? 1 : 0;
  },
  RallyMiniUpdate: function (lat, lon, heading) { if (window.rallyMini) window.rallyMini.update(lat, lon, heading); },
  RallyMiniSetRoute: function (jsonPtr) {
    var pts = [];
    try { pts = JSON.parse(UTF8ToString(jsonPtr) || '[]'); } catch (e) { pts = []; }
    if (window.rallyMini) window.rallyMini.setRoute(pts);
  },

  /** MY ROUTES rows in the route screen (CHOOSE ROUTE): [{ id, name, info }] JSON and a note line (e.g. "may be cleared by the browser"). */
  RallyMapSetRoutes: function (jsonPtr, notePtr) {
    var rows = [];
    try { rows = JSON.parse(UTF8ToString(jsonPtr) || '[]'); } catch (e) { rows = []; }
    if (window.rallyMap && window.rallyMap.setRoutes) window.rallyMap.setRoutes(rows, UTF8ToString(notePtr));
  },

  /** NATIONAL TOURIST ROUTES in the route screen: [{ id, name, info }] JSON; DRIVE comes back as { ev: 'tourist', id }. */
  RallyMapSetTourist: function (jsonPtr) {
    var rows = [];
    try { rows = JSON.parse(UTF8ToString(jsonPtr) || '[]'); } catch (e) { rows = []; }
    if (window.rallyMap && window.rallyMap.setTourist) window.rallyMap.setTourist(rows);
  },

  /** FRIENDS' ROUTES in the route screen (MY ROUTES shared in a room): [{ id, name, info, a, b }] JSON; DRIVE / KEEP come back as { ev: 'friend', action, id, reverse }. */
  RallyMapSetFriends: function (jsonPtr) {
    var rows = [];
    try { rows = JSON.parse(UTF8ToString(jsonPtr) || '[]'); } catch (e) { rows = []; }
    if (window.rallyMap && window.rallyMap.setFriends) window.rallyMap.setFriends(rows);
  },

  /** A MY ROUTES row's saved line (asked for by { ev: 'route', action: 'line', id }): [[lat, lon], …] JSON, [] = not in the cache. */
  RallyMapRouteLine: function (idPtr, jsonPtr) {
    var pts = [];
    try { pts = JSON.parse(UTF8ToString(jsonPtr) || '[]'); } catch (e) { pts = []; }
    if (window.rallyMap && window.rallyMap.setRouteLine) window.rallyMap.setRouteLine(UTF8ToString(idPtr), pts);
  },

  /** The car icons on the route screen: { me: {lat, lon, heading}, friends: [{lat, lon, heading, color}] } or null (not driving). */
  RallyMapSetCars: function (jsonPtr) {
    var cars = null;
    try { cars = JSON.parse(UTF8ToString(jsonPtr) || 'null'); } catch (e) { cars = null; }
    if (window.rallyMap && window.rallyMap.setCars) window.rallyMap.setCars(cars);
  },

  /** Loader hook: the template's progress bar text once Unity is up. */
  RallyLoaderText: function (textPtr) {
    var el = document.getElementById('loading-text'), text = UTF8ToString(textPtr);
    if (el) el.textContent = text;
    if (window.rallyDiag) window.rallyDiag.step('game: ' + text);   // the start-up diagnostics window (index.html)
  },

  RallyLoaderHide: function () {
    if (window.rallyDiag) window.rallyDiag.done();
    var el = document.getElementById('loading');
    if (el) el.classList.add('hidden');
  },
});
