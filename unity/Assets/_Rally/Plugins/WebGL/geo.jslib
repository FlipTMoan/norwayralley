/*
 * Start where you are (Rally.Geo.BrowserDom.GeoStart / GeoRead (state, then lat / lon / accuracy), Gameplay/GameController.StartHere.cs; owner 2026-12-14): one
 * navigator.geolocation.getCurrentPosition, low accuracy, asked once for a visit without a stage link. The answer is kept here
 * until C# reads it (polled every frame, no callbacks into the player) and then forgotten; nothing is stored or sent from here.
 * States: 0 waiting, 1 position, 2 denied, 3 no geolocation in this browser, 4 timeout, 5 other error.
 * No pointers cross: the values come back as doubles one at a time.
 */
mergeInto(LibraryManager.library, {
  $RallyGeo: { state: 0, lat: 0, lon: 0, acc: 0, asked: false },

  /** Ask once: timeoutMs once permission is given (a prompt left open is timed in C#), a fix up to maxAgeMs old is fine. */
  RallyGeoStart__deps: ['$RallyGeo'],
  RallyGeoStart: function (timeoutMs, maxAgeMs) {
    var g = RallyGeo;
    if (g.asked) return;
    g.asked = true;
    var geo = typeof navigator !== 'undefined' && navigator.geolocation;
    if (!geo || !window.isSecureContext) { g.state = 3; return; }
    try {
      geo.getCurrentPosition(function (p) {
        g.lat = p.coords.latitude; g.lon = p.coords.longitude; g.acc = p.coords.accuracy || 0; g.state = 1;
      }, function (e) {
        g.state = e && e.code === 1 ? 2 : e && e.code === 3 ? 4 : 5;
      }, { enableHighAccuracy: false, timeout: timeoutMs, maximumAge: maxAgeMs });
    } catch (e) { g.state = 5; }
  },

  /** The state (0-5 above; 6 once the position has been taken by RallyGeoTake). */
  RallyGeoState__deps: ['$RallyGeo'],
  RallyGeoState: function () { return RallyGeo.state; },

  /** In state 1: 0 latitude, 1 longitude, 2 accuracy (m); taking the accuracy (asked last) clears the page's copy (state 6). */
  RallyGeoTake__deps: ['$RallyGeo'],
  RallyGeoTake: function (i) {
    var g = RallyGeo;
    if (g.state !== 1) return 0;
    var v = i === 0 ? g.lat : i === 1 ? g.lon : g.acc;
    if (i === 2) { g.lat = 0; g.lon = 0; g.acc = 0; g.state = 6; }
    return v;
  },

  /**
   * GPS tracking mode (owner 2026-12-26; Rally.Geo.BrowserDom.Gps*, Gameplay/GameController.Gps.cs): navigator.geolocation.watchPosition with
   * high accuracy, only while the mode is on and the page is seen (hidden: the watch ends, seen again: it goes on), and the screen kept awake meanwhile.
   * The fixes wait here until C# takes them one by one; nothing is stored or sent. Times are seconds on performance.now()'s clock: a fix's
   * own timestamp, moved by the least delay seen, so a late answer does not look like a slow car.
   * States: 0 off, 1 waiting for the first fix, 2 fixes come, 3 denied, 4 no geolocation here, 5 no position now (the watch goes on).
   */
  $RallyGps: {
    on: false, state: 0, watch: null, lock: null, queue: [], cur: null, late: null, wired: false, facing: -1,
    begin: function () {
      var g = RallyGps;
      if (!g.on || g.watch !== null || document.visibilityState === 'hidden') return;
      g.watch = navigator.geolocation.watchPosition(function (p) {
        var c = p.coords, now = performance.now() / 1000, d = now - p.timestamp / 1000;
        g.late = g.late === null || d < g.late || d > g.late + 60 ? d : g.late + 0.0005;
        var none = function (v) { return typeof v === 'number' && isFinite(v) && v >= 0 ? v : -1; };
        g.queue.push([p.timestamp / 1000 + g.late, c.latitude, c.longitude, c.accuracy || 0, none(c.speed), none(c.heading), g.facing]);
        if (g.queue.length > 120) g.queue.shift();
        g.state = 2;
      }, function (e) {
        if (e && e.code === 1) { g.state = 3; g.on = false; g.end(); } else g.state = 5;
      }, { enableHighAccuracy: true, maximumAge: 0 });
      if (navigator.wakeLock && navigator.wakeLock.request) navigator.wakeLock.request('screen').then(function (l) { if (g.on) g.lock = l; else l.release(); }, function () {});
    },
    end: function () {
      var g = RallyGps;
      if (g.watch !== null) { navigator.geolocation.clearWatch(g.watch); g.watch = null; }
      if (g.lock) { g.lock.release().catch(function () {}); g.lock = null; }
    },
    /** The way the screen's back looks (degrees from north): the compass, for which way a car standing at the start faces. Only where it comes unasked. */
    turn: function (e) {
      var a = typeof e.webkitCompassHeading === 'number' ? 360 - e.webkitCompassHeading : e.absolute ? e.alpha : null;
      if (a === null || a === undefined || e.beta === null) return;
      var r = Math.PI / 180, ca = Math.cos(a * r), sa = Math.sin(a * r), cb = Math.cos(e.beta * r), sb = Math.sin(e.beta * r), cg = Math.cos(e.gamma * r), sg = Math.sin(e.gamma * r);
      // The device's back (-z) in east and north; lying flat it has none: its top edge (y) then.
      var x = -(ca * sg + sa * sb * cg), y = -(sa * sg - ca * sb * cg);
      if (x * x + y * y < 0.25) { x = -cb * sa; y = ca * cb; }
      RallyGps.facing = (Math.atan2(x, y) / r + 360) % 360;
    },
  },

  /** The mode on (1) or off (0). Asked again after a refusal it asks the browser again. */
  RallyGpsWatch__deps: ['$RallyGps'],
  RallyGpsWatch: function (on) {
    var g = RallyGps;
    g.on = !!on; g.queue = []; g.cur = null; g.late = null; g.facing = -1;
    g.end();
    window.removeEventListener('deviceorientation', g.turn); window.removeEventListener('deviceorientationabsolute', g.turn);
    if (!on) { g.state = 0; return; }
    if (!navigator.geolocation || !window.isSecureContext) { g.state = 4; return; }
    if (!g.wired) {
      g.wired = true;
      document.addEventListener('visibilitychange', function () { if (document.visibilityState === 'hidden') g.end(); else g.begin(); });
    }
    window.addEventListener('deviceorientation', g.turn); window.addEventListener('deviceorientationabsolute', g.turn);
    g.state = 1;
    try { g.begin(); } catch (e) { g.state = 4; }
  },

  RallyGpsState__deps: ['$RallyGps'],
  RallyGpsState: function () { return RallyGps.state; },

  /** The next fix, 1, or 0 when none waits; RallyGpsValue(i) reads it: 0 time, 1 latitude, 2 longitude, 3 accuracy (m), 4 speed (m/s), 5 course, 6 where the screen's back looks (degrees; -1 unknown). */
  RallyGpsNext__deps: ['$RallyGps'],
  RallyGpsNext: function () { RallyGps.cur = RallyGps.queue.shift() || null; return RallyGps.cur ? 1 : 0; },
  RallyGpsValue__deps: ['$RallyGps'],
  RallyGpsValue: function (i) { return RallyGps.cur ? RallyGps.cur[i] : -1; },
  RallyGpsNow: function () { return performance.now() / 1000; },
});
