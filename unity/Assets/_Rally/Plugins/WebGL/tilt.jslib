/*
 * Tilt steering on phones (Rally.Vehicle.BrowserTilt, Core/TiltSteer; SETTINGS > STEERING: TILT). One deviceorientation
 * listener (added at once) keeps the latest beta / gamma; a reading with values proves the phone has the sensor, an event
 * of nulls (desktop Chrome) proves it has none. iOS 13+ sends nothing until DeviceOrientationEvent.requestPermission() is
 * granted inside a user gesture, and Unity handles taps a frame later, outside the gesture: so when TILT is wanted and no
 * reading has come, the request is made by a capture listener on the next touchend / click (choosing TILT, or START ENGINE
 * with TILT, the default on phones). A tap that Safari does not take for one (the end of a drag) rejects the request: then the next tap asks again.
 * Chrome has requestPermission too but sends readings without it, so it is never asked there. Pointers are unsigned (>>> 0): the heap may pass 2 GB.
 */
mergeInto(LibraryManager.library, {
  /** The shared state, created on first use, with the listener. */
  $RallyTilt: function () {
    var t = window.__rallyTilt;
    if (t) return t;
    t = window.__rallyTilt = { beta: 0, gamma: 0, last: -1, seen: false, none: false, waiting: false, denied: false, armed: false };
    var D = window.DeviceOrientationEvent;
    t.ask = !!(D && typeof D.requestPermission === 'function');
    if (D) window.addEventListener('deviceorientation', function (e) {
      if (e.beta == null || e.gamma == null) { t.none = true; return; }
      t.beta = e.beta; t.gamma = e.gamma; t.last = performance.now(); t.seen = true; t.none = false;
    }, true);
    return t;
  },

  /** 1 when the option makes sense: the sensor has answered, or the browser may need permission first (iOS) and has not said it has none. */
  RallyTiltSupported__deps: ['$RallyTilt'],
  RallyTiltSupported: function () {
    var t = RallyTilt();
    return t.seen || (t.ask && !t.none) ? 1 : 0;
  },

  /** TILT is wanted: where readings have not come and permission can be asked (iOS), ask on the next tap. */
  RallyTiltWant__deps: ['$RallyTilt'],
  RallyTiltWant: function () {
    var t = RallyTilt();
    if (!t.ask || t.seen || t.armed) return;
    var tries = 0, arm = function (on) {
      t.armed = on;
      ['touchend', 'click'].forEach(function (e) { window[on ? 'addEventListener' : 'removeEventListener'](e, ask, true); });
    };
    var ask = function () {
      arm(false);
      if (t.seen) { t.waiting = false; return; }
      DeviceOrientationEvent.requestPermission().then(function (r) {
        t.waiting = false; t.denied = r !== 'granted';
      }, function () { if (++tries < 20) arm(true); else { t.waiting = false; t.denied = true; } });
    };
    t.waiting = true; t.denied = false;
    arm(true);
  },

  /**
   * out (4 floats): beta, gamma, the screen's rotation (screen.orientation.angle, or window.orientation), seconds since the
   * last reading (−1 none). Returns the state: 1 waiting for a tap to ask, 2 listening, 3 permission denied.
   */
  RallyTiltRead__deps: ['$RallyTilt'],
  RallyTiltRead: function (out) {
    out >>>= 0;
    var t = RallyTilt(), base = out >>> 2;
    var so = window.screen && screen.orientation;
    var angle = so && typeof so.angle === 'number' ? so.angle : (typeof window.orientation === 'number' ? window.orientation : 0);
    HEAPF32[base] = t.beta; HEAPF32[base + 1] = t.gamma; HEAPF32[base + 2] = angle;
    HEAPF32[base + 3] = t.last < 0 ? -1 : (performance.now() - t.last) / 1000;
    return t.seen ? 2 : t.denied ? 3 : t.waiting ? 1 : 2;
  },
});
