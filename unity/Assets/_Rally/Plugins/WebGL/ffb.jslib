/*
 * Steering-wheel force feedback through WebHID (Rally.Vehicle.BrowserWheelForce, Core/WheelForceModel, GameController.WheelForce;
 * tasks/plan_20261213_wheel_force.md). The Gamepad API has no force feedback, so the Logitech G923 for PlayStation/PC is opened
 * as a HID device (navigator.hid: Chrome / Edge on a desktop only) and driven with Logitech's classic wheel commands, as the
 * Linux driver does (drivers/hid/hid-lg4ff.c; new-lg4ff for the G923): 7-byte output reports
 *   spring     fe 0d a a b 00 00 then 14 00 00 00 00 00 00 (lg4ff_set_autocenter_default), off: f5 00 00 00 00 00 00
 *   constant   11 08 x 80 00 00 00, x = 0x80 + force·127 (lg4ff_play FF_CONSTANT), none: 13 00 00 00 00 00 00
 *   stop all   f3 00 00 00 00 00 00
 * The wheel starts in PlayStation mode (046d:c267) and is switched to its PC mode (046d:c266) with f8 09 07 01 01 00 00 on
 * report 0x30 (lg4ff_mode_switch_30_g923); it then reconnects as a new device, which the browser may ask for once more.
 * Only those two product ids are ever opened. Sends are rate-limited (at most ~60 reports a second: a job waits ~16.7 ms per report it sent, a spring change's two reports go together; only on change, one job at a time)
 * and every call is guarded: no WebHID, no device or an unplugged one does nothing. A hidden tab, the page going away or the
 * game pausing stops all forces and leaves a moderate centring spring on. The device chooser needs a user gesture: Chrome
 * still counts the click Unity handles a frame later; if it refuses, the chooser opens on the next click or key.
 */
mergeInto(LibraryManager.library, {
  /** The shared state, created on first use (listeners for granted wheels, hidden tab, unload). */
  $RallyFfb: function () {
    var f = window.__rallyFfb;
    if (f) return f;
    var hid = (typeof navigator !== 'undefined' && navigator.hid) ? navigator.hid : null;
    f = window.__rallyFfb = {
      hid: hid, dev: null, state: hid ? 1 : 0, pid: 0, reportId: 0, reportLen: 7,
      want: { spring: 0.3, force: 0 }, sent: { spring: '', force: '' }, safeSpring: 0.3,
      busy: false, next: 0, timer: 0, suspended: false, armed: false, sends: 0, errors: 0, turn: 0, flip: false,
      VENDOR: 0x046d, PC: 0xc266, PS: 0xc267, GAP: 1000 / 60
    };
    try {
      var q = new URLSearchParams(location.search).get('wheelflip');
      if (q === '1' || q === '0') localStorage.setItem('rally.wheelforce.flip', q);
      f.flip = localStorage.getItem('rally.wheelforce.flip') === '1';
    } catch (e) { }
    var log = function (m) { try { console.log('wheel force: ' + m); } catch (e) { } };
    var z = function () { return [0, 0, 0, 0, 0, 0, 0]; };
    f.isG923 = function (d) { return !!d && d.vendorId === f.VENDOR && (d.productId === f.PC || d.productId === f.PS); };

    /** Spring strength 0..1 → reports (lg4ff_set_autocenter_default with magnitude = v·0xffff; 0 switches it off). */
    f.springReports = function (v) {
      var mag = Math.round(Math.round(Math.min(1, Math.max(0, v)) * 64) / 64 * 0xffff);   // 1/64 steps: a new spring only on a real change
      if (mag === 0) { var off = z(); off[0] = 0xf5; return [off]; }
      var a, b;
      if (mag <= 0xaaaa) { a = 0x0c * mag; b = 0x80 * mag; }
      else { a = 0x0c * 0xaaaa + 0x06 * (mag - 0xaaaa); b = 0x80 * 0xaaaa + 0xff * (mag - 0xaaaa); }
      a = a >> 1;   // every wheel but the MOMO
      var set = [0xfe, 0x0d, Math.floor(a / 0xaaaa), Math.floor(a / 0xaaaa), Math.floor(b / 0xaaaa), 0, 0];
      var on = z(); on[0] = 0x14;
      return [set, on];
    };
    /** Constant force −1..1 (+ pulls the wheel right) → one report (lg4ff_play FF_CONSTANT; 0x80 = none stops slot 1). */
    f.forceReport = function (v) {
      v = Math.min(1, Math.max(-1, v || 0));
      if (f.flip) v = -v;
      var x = Math.min(255, Math.max(0, Math.round(0x80 + v * 127)));
      if (x === 0x80) { var s = z(); s[0] = 0x13; return s; }
      return [0x11, 0x08, x, 0x80, 0, 0, 0];
    };
    f.stopReport = function () { var s = z(); s[0] = 0xf3; return s; };

    /** One report to the open wheel, padded to its output report's length; a promise that never rejects. */
    f.send = function (bytes, id) {
      var d = f.dev;
      if (!d || !d.opened) return Promise.resolve(false);
      var data = new Uint8Array(Math.max(bytes.length, id === undefined ? f.reportLen : bytes.length));
      data.set(bytes);
      f.sends++;
      try {
        return d.sendReport(id === undefined ? f.reportId : id, data).then(function () { return true; }, function (e) { f.errors++; log('send failed: ' + (e && e.message)); return false; });
      } catch (e) { f.errors++; return Promise.resolve(false); }
    };
    f.sendAll = function (list) {
      var p = Promise.resolve(true);
      list.forEach(function (r) { p = p.then(function () { return f.send(r); }); });
      return p;
    };

    /** Sends what changed, one job at a time; the next job waits GAP ms per report sent (≤ ~60 reports a second). */
    f.pump = function () {
      if (!f.dev || f.state !== 3 || f.busy || f.suspended) return;
      var now = performance.now();
      if (now < f.next) { if (!f.timer) f.timer = setTimeout(function () { f.timer = 0; f.pump(); }, f.next - now); return; }
      var spring = f.springReports(f.want.spring), force = f.forceReport(f.want.force);
      var sk = JSON.stringify(spring), fk = force.join(',');
      var doSpring = sk !== f.sent.spring, doForce = fk !== f.sent.force;
      if (doSpring && doForce) { doSpring = f.turn === 0; doForce = !doSpring; }   // take turns
      if (!doSpring && !doForce) return;
      f.turn = doSpring ? 1 : 0;
      var list = doSpring ? spring : [force];
      if (doSpring) f.sent.spring = sk; else f.sent.force = fk;
      f.busy = true;
      f.next = now + f.GAP * list.length;
      f.sendAll(list).then(function () { f.busy = false; f.pump(); });
    };

    /** Stop every force at once and leave the safe spring on (pause, hidden tab, unload); not rate-limited. */
    f.safe = function (why) {
      if (!f.dev || f.state !== 3) return;
      f.want.force = 0; f.want.spring = f.safeSpring;
      var spring = f.springReports(f.safeSpring);
      f.sent.force = f.forceReport(0).join(','); f.sent.spring = JSON.stringify(spring);
      f.send(f.stopReport());
      spring.forEach(function (r) { f.send(r); });
      f.next = performance.now() + f.GAP * 3;
      if (why) log('safe (' + why + '): forces stopped, spring ' + f.safeSpring);
    };

    /** The device's output report: the one 7 bytes long (Logitech's classic commands), else the first; its id and length. */
    f.pickReport = function (d) {
      var best = null;
      var walk = function (cs) {
        (cs || []).forEach(function (c) {
          (c.outputReports || []).forEach(function (r) {
            var bits = 0;
            (r.items || []).forEach(function (it) { bits += (it.reportSize || 0) * (it.reportCount || 0); });
            var len = Math.ceil(bits / 8);
            if (!best || (len === 7 && best.len !== 7)) best = { id: r.reportId || 0, len: len };
          });
          walk(c.children);
        });
      };
      try { walk(d.collections); } catch (e) { }
      f.reportId = best ? best.id : 0;
      f.reportLen = best && best.len >= 7 ? best.len : 7;
    };

    f.ready = function (d) {
      f.dev = d; f.pid = d.productId;
      if (d.productId === f.PS) {
        // PlayStation mode: switch to the PC mode (report 0x30); the wheel detaches and comes back as 046d:c266.
        f.state = 4;
        var sw = [0xf8, 0x09, 0x07, 0x01, 0x01, 0x00, 0x00];
        f.send(sw, 0x30).then(function (ok) { log('G923 in PlayStation mode (046d:c267): switch to PC mode sent (' + (ok ? 'ok' : 'failed') + ')'); });
        return;
      }
      f.pickReport(d);
      f.state = 3; f.sent.spring = ''; f.sent.force = ''; f.busy = false; f.next = 0;
      log('connected ' + (d.productName || 'G923') + ' (046d:' + d.productId.toString(16) + '), report id ' + f.reportId + ', ' + f.reportLen + ' bytes' + (f.flip ? ', force direction flipped' : ''));
      f.safe();
    };

    f.open = function (d) {
      if (!f.isG923(d)) return;
      if (d.opened) { f.ready(d); return; }
      f.state = 2;
      try {
        d.open().then(function () { f.ready(d); }, function (e) { f.state = 5; f.dev = null; log('could not open the wheel: ' + (e && e.message)); });
      } catch (e) { f.state = 5; }
    };

    /** The browser's device chooser, filtered to the G923 PlayStation/PC ids. */
    f.request = function () {
      if (!hid) return;
      f.state = 2;
      var filters = [{ vendorId: f.VENDOR, productId: f.PC }, { vendorId: f.VENDOR, productId: f.PS }];
      var refused = function (e) {
        if (e && (e.name === 'SecurityError' || e.name === 'NotAllowedError') && !f.armed) { f.arm(); return; }
        f.state = f.dev ? f.state : 1; log('chooser: ' + (e && e.message));
      };
      try {
        hid.requestDevice({ filters: filters }).then(function (list) {
          var d = (list || []).filter(f.isG923)[0];
          if (d) f.open(d); else { f.state = f.dev ? f.state : 1; log('no wheel chosen'); }
        }, refused);
      } catch (e) { refused(e); }
    };

    /** No gesture left: open the chooser on the next click, tap or key (capture phase, before Unity sees it). */
    f.arm = function () {
      if (f.armed) return;
      f.armed = true; f.state = 2;
      log('click once more to choose the wheel');
      var go = function () {
        ['click', 'touchend', 'keydown'].forEach(function (t) { window.removeEventListener(t, go, true); });
        f.armed = false;
        f.request();
      };
      ['click', 'touchend', 'keydown'].forEach(function (t) { window.addEventListener(t, go, true); });
    };

    if (hid) {
      try {
        hid.getDevices().then(function (list) { var d = (list || []).filter(f.isG923)[0]; if (d && !f.dev) f.open(d); }, function () { });
        hid.addEventListener('connect', function (e) { if (f.isG923(e.device) && (!f.dev || f.state === 4)) f.open(e.device); });
        hid.addEventListener('disconnect', function (e) {
          if (e.device !== f.dev) return;
          var was = f.state;
          f.dev = null; f.busy = false; if (was !== 4) f.state = 1;
          log('wheel unplugged');
        });
      } catch (e) { }
      document.addEventListener('visibilitychange', function () {
        if (document.visibilityState === 'hidden') { f.safe('tab hidden'); f.suspended = true; }
        else f.suspended = false;
      });
      window.addEventListener('pagehide', function () { f.safe('page closed'); });
      window.addEventListener('beforeunload', function () { f.safe('page closed'); });
    }
    return f;
  },

  /** Starts listening (a wheel granted on an earlier visit is opened at once). */
  RallyFfbInit__deps: ['$RallyFfb'],
  RallyFfbInit: function () { RallyFfb(); },

  /** 0 no WebHID, 1 no wheel yet, 2 choosing / opening, 3 connected, 4 switched to PC mode (connect again), 5 could not open. */
  RallyFfbState__deps: ['$RallyFfb'],
  RallyFfbState: function () { return RallyFfb().state; },

  /** The open wheel's USB product id (0 none). */
  RallyFfbProduct__deps: ['$RallyFfb'],
  RallyFfbProduct: function () { var f = RallyFfb(); return f.dev ? f.pid : 0; },

  /** CONNECT WHEEL FORCE: the browser's device chooser (or, without a gesture left, on the next click). */
  RallyFfbConnect__deps: ['$RallyFfb'],
  RallyFfbConnect: function () { RallyFfb().request(); },

  /** The wanted spring (0..1) and constant force (−1..1, + right); sent when they change, rate-limited. */
  RallyFfbSet__deps: ['$RallyFfb'],
  RallyFfbSet: function (spring, force) {
    var f = RallyFfb();
    if (f.state !== 3 || document.visibilityState === 'hidden') return;
    f.suspended = false;
    f.want.spring = spring; f.want.force = force;
    f.pump();
  },

  /** Stop all forces now and leave <spring> on; also what a hidden tab or closing the page leaves (0: the spring off too). */
  RallyFfbSafe__deps: ['$RallyFfb'],
  RallyFfbSafe: function (spring) {
    var f = RallyFfb();
    f.safeSpring = Math.min(1, Math.max(0, spring));
    f.safe('game');
  },
});
