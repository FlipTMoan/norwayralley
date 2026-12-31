/*
 * IndexedDB store for Rally.Geo.IdbBackend — the same database cache.js uses (`rally-cache`,
 * store `entries`, records { key, kind, value, size, at, pins? } with an index on `at`; `pins` lists the saved
 * routes that keep a record; the Unity game evicts nothing, CLEAR KEEP MY ROUTES skips pinned records), so the JS
 * game and the Unity game share one cache on the origin. Values: ArrayBuffer for binary
 * entries; for text entries the parsed JSON object (what the JS client stores and expects).
 * Every call takes a request id and answers through the C# callback it was given.
 */
mergeInto(LibraryManager.library, {
  $RallyIdb: {
    db: null,
    opening: null,
    /** A browser's store can stop answering (an open that never ends, a long walk or a queue of writes in front): the game never waits longer
     *  than this for a read, or for a write to end. A late store gets LATE_MS per question until it answers again. */
    DEADLINE_MS: 8000,
    LATE_MS: 1000,
    late: false,
    /** fn(value) once: with the store's answer, or with `none` when the deadline passed first. */
    once: function (what, none, fn) {
      var open = true, timer = 0;
      var arm = function (ms) {
        var due = Date.now() + ms;
        timer = setTimeout(function () {
          // The page itself stood still (a long frame): the answer may be waiting behind this timer, so give it a moment.
          if (Date.now() > due + 1000) { arm(2000); return; }
          open = false;
          if (what && !RallyIdb.late) { RallyIdb.late = true; console.warn('rally-cache: no answer to ' + what + ' in ' + RallyIdb.DEADLINE_MS / 1000 + ' s; going on without the stored data until it answers'); }
          fn(none);
        }, ms);
      };
      arm(RallyIdb.late ? RallyIdb.LATE_MS : RallyIdb.DEADLINE_MS);
      return function (value) {
        RallyIdb.late = false;
        if (!open) return;
        open = false;
        clearTimeout(timer);
        fn(value);
      };
    },
    open: function () {
      if (RallyIdb.opening) return RallyIdb.opening;
      RallyIdb.opening = new Promise(function (resolve) {
        if (typeof indexedDB === 'undefined') { resolve(null); return; }
        try {
          var req = indexedDB.open('rally-cache', 1);
          req.onupgradeneeded = function () {
            var store = req.result.createObjectStore('entries', { keyPath: 'key' });
            store.createIndex('at', 'at');
          };
          req.onsuccess = function () { RallyIdb.db = req.result; resolve(req.result); };
          req.onerror = function () { console.warn('rally-cache: IndexedDB unavailable', req.error); resolve(null); };
        } catch (e) { console.warn('rally-cache: IndexedDB unavailable', e); resolve(null); }
      });
      return RallyIdb.opening;
    },
    store: function (mode) {
      return RallyIdb.db.transaction('entries', mode).objectStore('entries');
    },
    request: function (req) {
      return new Promise(function (resolve, reject) {
        req.onsuccess = function () { resolve(req.result); };
        req.onerror = function () { reject(req.error || new Error('IndexedDB request failed')); };
      });
    },
    /** A stored value as bytes: ArrayBuffer as is, Blob read, anything else JSON text. */
    toBytes: function (value) {
      if (value instanceof ArrayBuffer) return Promise.resolve({ bytes: new Uint8Array(value), isText: 0 });
      if (ArrayBuffer.isView(value)) return Promise.resolve({ bytes: new Uint8Array(value.buffer, value.byteOffset, value.byteLength), isText: 0 });
      if (typeof Blob !== 'undefined' && value instanceof Blob) {
        return value.arrayBuffer().then(function (ab) { return { bytes: new Uint8Array(ab), isText: 0 }; });
      }
      var text = typeof value === 'string' ? value : JSON.stringify(value);
      return Promise.resolve({ bytes: new TextEncoder().encode(text), isText: 1 });
    },
    cstr: function (s) {
      var size = lengthBytesUTF8(s) + 1;
      var ptr = _malloc(size);
      stringToUTF8(s, ptr, size);
      return ptr;
    },
    bool: function (cb, id, ok) {
      {{{ makeDynCall('vii', 'cb') }}}(id, ok ? 1 : 0);
    },
    /** A store refusal for lack of room: QuotaExceededError (Chrome, Safari) or NS_ERROR_DOM_QUOTA_REACHED (Firefox). */
    isQuota: function (e) {
      var name = (e && (e.name || e.message)) || '';
      return /quota/i.test(name);
    },
  },

  RallyIdbOpen__deps: ['$RallyIdb'],
  RallyIdbOpen: function (id, cb) {
    var answer = RallyIdb.once('open', false, function (ok) { RallyIdb.bool(cb, id, ok); });
    RallyIdb.open().then(function (db) { answer(!!db); });
  },

  RallyIdbGet__deps: ['$RallyIdb'],
  RallyIdbGet: function (id, keyPtr, cb) {
    var key = UTF8ToString(keyPtr);
    var answer = RallyIdb.once('get', null, function (v) {
      if (!v) { {{{ makeDynCall('viiiiiidd', 'cb') }}}(id, 0, 0, 0, 0, 0, 0, 0); return; }
      var ptr = _malloc(Math.max(1, v.bytes.length)) >>> 0;   // unsigned: the heap may be past 2 GB
      HEAPU8.set(v.bytes, ptr);
      var kind = RallyIdb.cstr(v.hit.kind || 'data');
      {{{ makeDynCall('viiiiiidd', 'cb') }}}(id, 1, ptr, v.bytes.length, v.isText, kind, v.hit.size || 0, v.hit.at || 0);
      _free(kind);
    });
    RallyIdb.open().then(function (db) {
      if (!db) { answer(null); return; }
      return RallyIdb.request(RallyIdb.store('readonly').get(key)).then(function (hit) {
        if (!hit) { answer(null); return; }
        return RallyIdb.toBytes(hit.value).then(function (v) { if (window.rallyMade) rallyMade('map store, read', v.bytes.byteLength, v.bytes.buffer); v.hit = hit; answer(v); });
      });
    }).catch(function (e) { console.warn('rally-cache get failed', e); answer(null); });
  },

  RallyIdbPut__deps: ['$RallyIdb'],
  RallyIdbPut: function (id, keyPtr, kindPtr, valuePtr, length, isText, size, at, cb) {
    var key = UTF8ToString(keyPtr);
    var kind = UTF8ToString(kindPtr);
    valuePtr >>>= 0;   // the heap may grow past 2 GB (4 GB build): a pointer above it arrives negative
    var bytes = HEAPU8.slice(valuePtr, valuePtr + length);
    if (window.rallyMade) rallyMade('map store, written', length, bytes.buffer);
    var value;
    if (isText) {
      var text = new TextDecoder().decode(bytes);
      try { value = JSON.parse(text); } catch (e) { value = text; }
    } else if (kind === 'sr16' || kind === 'tile') {
      value = new Blob([bytes], { type: 'image/png' }); // what the JS client stores for images
    } else {
      value = bytes.buffer;
    }
    // Answers 1 stored, 2 no room (quota), 0 failed, 3 not known yet: still in the store's queue when the deadline passed (the caller goes
    // on, the write goes on too). Only the transaction's end counts: a full store lets the put request succeed and aborts the
    // commit with QuotaExceededError.
    var once = RallyIdb.once(null, 3, function (result) { {{{ makeDynCall('vii', 'cb') }}}(id, result); });
    var answered = false;
    var answer = function (result, e) {
      if (answered) return;
      answered = true;
      if (result === 2) console.warn('rally-cache: storage full, the record was not stored', e);
      else if (result === 0) console.warn('rally-cache put failed', e);
      once(result);
    };
    var failed = function (e) { answer(RallyIdb.isQuota(e) ? 2 : 0, e); };
    RallyIdb.open().then(function (db) {
      if (!db) { answer(0, 'no database'); return; }
      // One transaction: an existing record's pins (the saved routes that keep it) survive the rewrite.
      var tx = db.transaction('entries', 'readwrite');
      var store = tx.objectStore('entries');
      tx.oncomplete = function () { answer(1); };
      tx.onabort = function () { failed(tx.error); };
      tx.onerror = function (ev) { var e = ev && ev.target && ev.target.error; if (RallyIdb.isQuota(e)) failed(e); };   // others end in onabort
      var get = store.get(key);
      get.onsuccess = function () {
        var old = get.result;
        var rec = { key: key, kind: kind, value: value, size: size, at: at };
        if (old && old.pins && old.pins.length) rec.pins = old.pins;
        try { store.put(rec); } catch (e) { failed(e); try { tx.abort(); } catch (e2) { /* already over */ } }
      };
    }).catch(failed);
  },

  RallyIdbDelete__deps: ['$RallyIdb'],
  RallyIdbDelete: function (id, keyPtr, cb) {
    var key = UTF8ToString(keyPtr);
    RallyIdb.open().then(function (db) {
      if (!db) { RallyIdb.bool(cb, id, false); return; }
      return RallyIdb.request(RallyIdb.store('readwrite').delete(key)).then(function () { RallyIdb.bool(cb, id, true); });
    }).catch(function () { RallyIdb.bool(cb, id, false); });
  },

  /** Delete the keys of a JSON array in one transaction (the version sweep, CLEAR KEEP MY ROUTES); cb(1) when committed. */
  RallyIdbDeleteMany__deps: ['$RallyIdb'],
  RallyIdbDeleteMany: function (id, keysPtr, cb) {
    var keys = JSON.parse(UTF8ToString(keysPtr));
    RallyIdb.open().then(function (db) {
      if (!db) { RallyIdb.bool(cb, id, false); return; }
      var tx = db.transaction('entries', 'readwrite');
      var store = tx.objectStore('entries');
      tx.oncomplete = function () { RallyIdb.bool(cb, id, true); };
      tx.onabort = tx.onerror = function () { RallyIdb.bool(cb, id, false); };
      for (var i = 0; i < keys.length; i++) store.delete(keys[i]);
    }).catch(function () { RallyIdb.bool(cb, id, false); });
  },

  /** Add saved route `pin` to a record's pins (value untouched, in one transaction); false when the key is not stored. */
  RallyIdbAddPin__deps: ['$RallyIdb'],
  RallyIdbAddPin: function (id, keyPtr, pinPtr, cb) {
    var key = UTF8ToString(keyPtr), pin = UTF8ToString(pinPtr);
    RallyIdb.open().then(function (db) {
      if (!db) { RallyIdb.bool(cb, id, false); return; }
      var store = RallyIdb.store('readwrite');
      return RallyIdb.request(store.get(key)).then(function (rec) {
        if (!rec) { RallyIdb.bool(cb, id, false); return; }
        var pins = rec.pins || [];
        if (pins.indexOf(pin) >= 0) { RallyIdb.bool(cb, id, true); return; }
        rec.pins = pins.concat([pin]);
        return RallyIdb.request(store.put(rec)).then(function () { RallyIdb.bool(cb, id, true); });
      });
    }).catch(function (e) { console.warn('rally-cache pin failed', e); RallyIdb.bool(cb, id, false); });
  },

  /** Take saved route `pin` off every record (nothing is deleted). */
  RallyIdbRemovePin__deps: ['$RallyIdb'],
  RallyIdbRemovePin: function (id, pinPtr, cb) {
    var pin = UTF8ToString(pinPtr);
    RallyIdb.open().then(function (db) {
      if (!db) { RallyIdb.bool(cb, id, false); return; }
      var cursor = RallyIdb.store('readwrite').openCursor();
      cursor.onsuccess = function () {
        var c = cursor.result;
        if (!c) { RallyIdb.bool(cb, id, true); return; }
        var rec = c.value;
        if (rec.pins && rec.pins.indexOf(pin) >= 0) {
          rec.pins = rec.pins.filter(function (p) { return p !== pin; });
          if (!rec.pins.length) delete rec.pins;
          c.update(rec);
        }
        c.continue();
      };
      cursor.onerror = function () { RallyIdb.bool(cb, id, false); };
    }).catch(function () { RallyIdb.bool(cb, id, false); });
  },

  RallyIdbClear__deps: ['$RallyIdb'],
  RallyIdbClear: function (id, cb) {
    RallyIdb.open().then(function (db) {
      if (!db) { RallyIdb.bool(cb, id, false); return; }
      return RallyIdb.request(RallyIdb.store('readwrite').clear()).then(function () { RallyIdb.bool(cb, id, true); });
    }).catch(function () { RallyIdb.bool(cb, id, false); });
  },

  /** All entries' { key, size, at, kind, pins } oldest first as JSON (no values: cheap). */
  RallyIdbList__deps: ['$RallyIdb'],
  RallyIdbList: function (id, cb) {
    var answer = function (rows) {
      var ptr = RallyIdb.cstr(JSON.stringify(rows));
      {{{ makeDynCall('vii', 'cb') }}}(id, ptr);
      _free(ptr);
    };
    RallyIdb.open().then(function (db) {
      if (!db) { answer([]); return; }
      var out = [];
      var cursor = RallyIdb.store('readonly').index('at').openCursor();
      cursor.onsuccess = function () {
        var c = cursor.result;
        if (!c) { answer(out); return; }
        out.push({ key: c.value.key, size: c.value.size, at: c.value.at, kind: c.value.kind, pins: (c.value.pins || []).join(',') });
        c.continue();
      };
      cursor.onerror = function () { answer(out); };
    }).catch(function () { answer([]); });
  },

  RallyIdbFree: function (ptr) { if (ptr) _free(ptr); },

  /** navigator.storage.estimate(): the origin's quota and usage in bytes; −1 each when the browser cannot tell. */
  RallyStorageEstimate: function (id, cb) {
    var done = function (quota, usage) { {{{ makeDynCall('vidd', 'cb') }}}(id, quota, usage); };
    try {
      if (navigator.storage && navigator.storage.estimate) {
        navigator.storage.estimate().then(function (e) { done(e.quota || -1, e.usage || 0); }, function () { done(-1, -1); });
        return;
      }
    } catch (e) { /* unsupported */ }
    done(-1, -1);
  },

  /**
   * Ask the browser to keep the store across storage pressure (navigator.storage.persist()). Already persistent: no ask.
   * ask = 0 (session start): Firefox, which shows a permission prompt for it, is not asked (cb(2)), so nothing pops up at
   * boot; Chrome, Edge and Safari decide silently. ask = 1 (the first SAVE ROUTE): asked everywhere.
   * cb(1) persistent, cb(0) refused, cb(2) not asked, cb(-1) unsupported.
   */
  RallyStoragePersist: function (ask, cb) {
    var done = function (state) { if (cb) {{{ makeDynCall('vi', 'cb') }}}(state); };
    try {
      var st = navigator.storage;
      if (!st || !st.persist || !st.persisted) { done(-1); return; }
      st.persisted().then(function (already) {
        if (already) { console.info('rally-cache: storage is persistent'); done(1); return; }
        if (!ask && /Firefox\//.test(navigator.userAgent)) { console.info('rally-cache: storage not persistent; Firefox is asked at the first SAVE ROUTE'); done(2); return; }
        st.persist().then(function (ok) { console.info('rally-cache: persistent storage ' + (ok ? 'granted' : 'not granted')); done(ok ? 1 : 0); }, function () { done(0); });
      }, function () { done(-1); });
    } catch (e) { done(-1); }
  },
});
