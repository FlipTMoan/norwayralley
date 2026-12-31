/*
 * What the page makes outside the game's own memory, counted by origin (owner 2026-12-31: "more logging to work out where the 60mb rubbish comes from"). Such a buffer is waste once it is copied, and
 * the browser clears it when it likes. Numbers only: no buffer is held here. rallyMade(origin, bytes, buffer): one more; the buffer itself only to see, with ?memlog, how much is alive.
 * Loaded before everything else in index.html; the .jslib files and the game ask `window.rallyMade` first, so without this file all goes on.
 */
(function () {
  var by = {}, look = /[?&]memlog/.test(location.search), started = Date.now();
  var gone = look && window.FinalizationRegistry ? new FinalizationRegistry(function (h) { by[h.o].alive -= h.n; }) : null;
  function made(origin, bytes, buffer) {
    var o = by[origin] || (by[origin] = { n: 0, sum: 0, big: 0, before: 0, minute: 0, alive: 0 });
    bytes = bytes || 0;
    o.n++; o.sum += bytes; if (bytes > o.big) o.big = bytes;
    if (gone && buffer && typeof buffer === 'object') { o.alive += bytes; gone.register(buffer, { o: origin, n: bytes }); }
  }
  window.rallyMade = made;
  setInterval(function () {
    for (var k in by) { by[k].minute = by[k].sum - by[k].before; by[k].before = by[k].sum; }
  }, 60000);
  function mb(b) { return b >= 10485760 || !b ? Math.round(b / 1048576) + '' : (b / 1048576).toFixed(1); }
  /** all: every origin, one line each; else one line in plain words. */
  made.text = function (all) {
    var list = Object.keys(by).sort(function (a, b) { return by[b].sum - by[a].sum; }), sum = 0, n = 0, minute = 0, first = Date.now() - started < 60000;
    list.forEach(function (k) { sum += by[k].sum; n += by[k].n; minute += by[k].minute; });
    if (all) return list.map(function (k) {
      var o = by[k]; return k + ': ' + o.n + ' pieces, ' + mb(o.sum) + ' MB in all, ' + mb(o.minute) + ' MB in the last full minute, largest ' + mb(o.big) + ' MB' + (gone ? ', not cleared yet ' + mb(o.alive) + ' MB' : '');
    }).join('\n');
    return 'copies made outside the game\'s memory: ' + mb(sum) + ' MB in ' + n + ' pieces since the start' + (first ? '' : ', ' + mb(minute) + ' MB in the last full minute') + ' | most: ' +
      list.slice(0, 4).map(function (k) { return k + ' ' + mb(by[k].sum); }).join(', ');
  };
  // Where the browser hands out data: counted there, whoever asks. Nothing of the graphics.
  function wrap(proto, name, after) {
    var f = proto && proto[name]; if (typeof f !== 'function') return;
    proto[name] = function () { var r = f.apply(this, arguments); try { return after(r, arguments, this) || r; } catch (e) { return r; } };
  }
  function size(b) { return b ? b.byteLength || b.size || 0 : 0; }
  wrap(window.ReadableStreamDefaultReader && ReadableStreamDefaultReader.prototype, 'read', function (r) {
    r.then(function (c) { if (c && c.value) made('downloads, the pieces', c.value.byteLength, c.value.buffer); }, function () {});
  });
  ['Response', 'Blob'].forEach(function (c) {
    wrap(window[c] && window[c].prototype, 'arrayBuffer', function (r) { r.then(function (b) { made(c === 'Blob' ? 'files read whole' : 'downloads read whole', size(b), b); }, function () {}); });
  });
  wrap(window.Response && Response.prototype, 'clone', function () { made('downloads copied (clone)', 0); });
  // Unity's loader puts the whole file of a download on the answer.
  if (window.Response) Object.defineProperty(Response.prototype, 'parsedBody', {
    configurable: true, get: function () { return undefined; },
    set: function (v) { Object.defineProperty(this, 'parsedBody', { value: v, writable: true, configurable: true }); if (v && v.buffer) made('downloads, whole files', v.buffer.byteLength, v.buffer); }
  });
  var audio = (window.BaseAudioContext || window.webkitAudioContext || {}).prototype;
  function sound(b) { if (b && b.length) made('sounds, unpacked', b.length * b.numberOfChannels * 4, b); }
  wrap(audio, 'createBuffer', function (b) { sound(b); });
  if (audio && audio.decodeAudioData) {
    var decode = audio.decodeAudioData;
    audio.decodeAudioData = function (data, ok, bad) { return decode.call(this, data, function (b) { sound(b); if (ok) ok(b); }, bad || function () {}); };
  }
  wrap(window.CanvasRenderingContext2D && CanvasRenderingContext2D.prototype, 'getImageData', function (d) { made('pictures', d.data.length, d.data.buffer); });
  wrap(window.HTMLCanvasElement && HTMLCanvasElement.prototype, 'toDataURL', function (s) { made('pictures', s.length); });
  wrap(window.URL && URL, 'createObjectURL', function (u, a) { made('files for the browser (blob)', size(a[0]), a[0]); });
  wrap(window.Storage && Storage.prototype, 'setItem', function (r, a) { made('small store (localStorage)', 2 * String(a[1]).length); });
  wrap(window.XMLHttpRequest && XMLHttpRequest.prototype, 'send', function (r, a) { if (a[0]) made('sent away', typeof a[0] === 'string' ? a[0].length : size(a[0])); });
})();
