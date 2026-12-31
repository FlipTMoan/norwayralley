/*
 * IndexedDB store for Rally.Geo.IdbBakeStore: baked track records (plan_20261130_baked_tracks §2) in their own database
 * `rally-bakes`, store `records`, value = the record's ArrayBuffer under an out-of-line key ("{routeId}/C12_34",
 * "{routeId}/manifest", "FACE:…"). Kept apart from `rally-cache` (idb.jslib), which the JS game shares and whose list
 * reads every value; here keys are listed with getAllKeys over a key range, so no record is read to list them.
 * Every call takes a request id and answers through the C# callback it was given.
 */
mergeInto(LibraryManager.library, {
  $RallyBake: {
    opening: null,
    open: function () {
      if (RallyBake.opening) return RallyBake.opening;
      RallyBake.opening = new Promise(function (resolve) {
        if (typeof indexedDB === 'undefined') { resolve(null); return; }
        try {
          var req = indexedDB.open('rally-bakes', 1);
          req.onupgradeneeded = function () { req.result.createObjectStore('records'); };
          req.onsuccess = function () { resolve(req.result); };
          req.onerror = function () { console.warn('rally-bakes: IndexedDB unavailable', req.error); resolve(null); };
        } catch (e) { console.warn('rally-bakes: IndexedDB unavailable', e); resolve(null); }
      });
      return RallyBake.opening;
    },
    store: function (db, mode) {
      return db.transaction('records', mode).objectStore('records');
    },
    request: function (req) {
      return new Promise(function (resolve, reject) {
        req.onsuccess = function () { resolve(req.result); };
        req.onerror = function () { reject(req.error || new Error('IndexedDB request failed')); };
      });
    },
    bool: function (cb, id, ok) {
      {{{ makeDynCall('vii', 'cb') }}}(id, ok ? 1 : 0);
    },
  },

  RallyBakeGet__deps: ['$RallyBake'],
  RallyBakeGet: function (id, keyPtr, cb) {
    var key = UTF8ToString(keyPtr);
    var miss = function () { {{{ makeDynCall('viiii', 'cb') }}}(id, 0, 0, 0); };
    RallyBake.open().then(function (db) {
      if (!db) { miss(); return; }
      return RallyBake.request(RallyBake.store(db, 'readonly').get(key)).then(function (value) {
        if (!value) { miss(); return; }
        var bytes = value instanceof ArrayBuffer ? new Uint8Array(value) : new Uint8Array(value.buffer, value.byteOffset, value.byteLength);
        var ptr = _malloc(Math.max(1, bytes.length)) >>> 0;   // unsigned: the heap may be past 2 GB
        HEAPU8.set(bytes, ptr);
        if (window.rallyMade) rallyMade('stored scenes, read', bytes.length, bytes.buffer);
        {{{ makeDynCall('viiii', 'cb') }}}(id, 1, ptr, bytes.length);
      });
    }).catch(function (e) { console.warn('rally-bakes get failed', e); miss(); });
  },

  RallyBakePut__deps: ['$RallyBake'],
  RallyBakePut: function (id, keyPtr, valuePtr, length, cb) {
    var key = UTF8ToString(keyPtr);
    valuePtr >>>= 0;   // the heap may grow past 2 GB (4 GB build): a pointer above it arrives negative
    var value = HEAPU8.slice(valuePtr, valuePtr + length).buffer;
    if (window.rallyMade) rallyMade('stored scenes, written', length, value);
    RallyBake.open().then(function (db) {
      if (!db) { RallyBake.bool(cb, id, false); return; }
      return RallyBake.request(RallyBake.store(db, 'readwrite').put(value, key)).then(function () { RallyBake.bool(cb, id, true); });
    }).catch(function (e) { console.warn('rally-bakes put failed', e); RallyBake.bool(cb, id, false); });
  },

  RallyBakeDelete__deps: ['$RallyBake'],
  RallyBakeDelete: function (id, keyPtr, cb) {
    var key = UTF8ToString(keyPtr);
    RallyBake.open().then(function (db) {
      if (!db) { RallyBake.bool(cb, id, false); return; }
      return RallyBake.request(RallyBake.store(db, 'readwrite').delete(key)).then(function () { RallyBake.bool(cb, id, true); });
    }).catch(function () { RallyBake.bool(cb, id, false); });
  },

  /** The keys starting with `prefix` as a JSON array of strings (getAllKeys over [prefix, prefix + U+FFFF]; "" lists all). */
  RallyBakeKeys__deps: ['$RallyBake'],
  RallyBakeKeys: function (id, prefixPtr, cb) {
    var prefix = UTF8ToString(prefixPtr);
    var answer = function (keys) {
      var json = JSON.stringify(keys);
      var size = lengthBytesUTF8(json) + 1;
      var ptr = _malloc(size);
      stringToUTF8(json, ptr, size);
      {{{ makeDynCall('vii', 'cb') }}}(id, ptr);
      _free(ptr);
    };
    RallyBake.open().then(function (db) {
      if (!db) { answer([]); return; }
      var range = prefix ? IDBKeyRange.bound(prefix, prefix + '￿') : undefined;
      return RallyBake.request(RallyBake.store(db, 'readonly').getAllKeys(range)).then(function (keys) { answer(keys || []); });
    }).catch(function (e) { console.warn('rally-bakes keys failed', e); answer([]); });
  },

  RallyBakeFree: function (ptr) { if (ptr) _free(ptr); },
});
