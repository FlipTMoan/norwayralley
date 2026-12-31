/*
 * The bridge to the unpacking worker (WebGLTemplates/Rally/lib/unpack.js; C#: Rally.Geo.Unpacker). Every job is answered once: with its
 * bytes (malloc'd here, freed by C# through RallyUnpackFree), or with ok 0: the worker cannot start, a job failed, or the worker has said nothing for
 * 10 s (twice 5 s, so a page that slept gives it a second chance) while jobs wait. After a silent or broken worker every waiting job is answered 0 and C# goes on by itself.
 */
mergeInto(LibraryManager.library, {
  $RallyUnpack: {
    worker: null, dead: false, waiting: null, timer: 0, cb: 0,
    answer: function (id, ok, buffer, ms, error) {
      var cb = RallyUnpack.cb, ptr = 0, length = 0, text = 0;
      if (buffer) { length = buffer.byteLength; if (window.rallyMade) rallyMade('from the unpacking worker (handed over)', length, buffer); ptr = _malloc(Math.max(1, length)) >>> 0; HEAPU8.set(new Uint8Array(buffer), ptr); }
      if (error) { var n = lengthBytesUTF8(error) + 1; text = _malloc(n) >>> 0; stringToUTF8(error, text, n); }
      {{{ makeDynCall('viiiidi', 'cb') }}}(id, ok, ptr, length, ms, text);
      if (text) _free(text);
    },
    watch: function (again) {
      var u = RallyUnpack;
      clearTimeout(u.timer);
      u.timer = u.waiting.size ? setTimeout(function () { if (again) u.stop('no answer for 10 s'); else u.watch(true); }, 5000) : 0;
    },
    stop: function (why) {
      var u = RallyUnpack;
      if (u.dead) return;
      u.dead = true;
      clearTimeout(u.timer);
      if (u.worker) { u.worker.onmessage = u.worker.onerror = null; u.worker.terminate(); u.worker = null; }
      var ids = Array.from(u.waiting); u.waiting.clear();
      ids.forEach(function (id) { u.answer(id, 0, null, 0, why); });
      u.answer(0, 0, null, 0, why);   // id 0: the worker itself
    },
  },

  /** 1 when a worker could be started. */
  RallyUnpackStart__deps: ['$RallyUnpack', '$lengthBytesUTF8', '$stringToUTF8', 'malloc', 'free'],
  RallyUnpackStart: function (cb, versionPtr) {
    var u = RallyUnpack;
    if (u.worker) return 1;
    if (u.dead || typeof Worker === 'undefined' || typeof DecompressionStream === 'undefined') return 0;
    u.cb = cb; u.waiting = new Set();
    try { u.worker = new Worker('lib/unpack.js?v=' + encodeURIComponent(UTF8ToString(versionPtr))); } catch (e) { u.dead = true; return 0; }
    u.worker.onmessage = function (ev) {
      var d = ev.data;
      if (!u.waiting.delete(d.id)) return;
      u.watch();
      u.answer(d.id, d.ok, d.buffer, d.ms, d.error);
      if (d.buffer && d.buffer.byteLength > 100000 && u.worker) u.worker.postMessage({ op: 'back', bytes: d.buffer }, [d.buffer]);   // used again
    };
    u.worker.onerror = function (e) { u.stop((e && e.message) || 'the worker file did not load'); };
    return 1;
  },

  RallyUnpackPost__deps: ['$RallyUnpack'],
  RallyUnpackPost: function (id, opPtr, argsPtr, argCount, bytesPtr, length) {
    var u = RallyUnpack;
    if (!u.worker) { setTimeout(function () { u.answer(id, 0, null, 0, 'no worker'); }, 0); return; }
    argsPtr >>>= 0; bytesPtr >>>= 0;
    var a = argCount ? Array.from(new Float64Array(HEAPU8.slice(argsPtr, argsPtr + 8 * argCount).buffer)) : [];
    var bytes = length ? HEAPU8.slice(bytesPtr, bytesPtr + length).buffer : null;
    if (bytes && window.rallyMade) rallyMade('to the unpacking worker (handed over)', length, bytes);
    u.waiting.add(id);
    if (!u.timer) u.watch();
    u.worker.postMessage({ id: id, op: UTF8ToString(opPtr), a: a, bytes: bytes }, bytes ? [bytes] : []);
  },

  RallyUnpackFree__deps: ['free'],
  RallyUnpackFree: function (ptr) { _free(ptr); },
});
