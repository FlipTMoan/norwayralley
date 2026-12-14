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
});
