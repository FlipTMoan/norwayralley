/*
 * The map data's unpacking, off the thread that draws (owner 2026-12-26: "Threaded unpacking"; tasks/plan_20261226_unpacking.md).
 * A plain Web Worker: Plugins/WebGL/unpack.jslib posts { id, op, a: numbers, bytes } and gets { id, ok, buffer } back; the buffers are
 * handed over, not copied. The C# code it stands in for is Geo/Bundle/GtdmCell, Geo/Dem/BundleDem, Geo/Bundle/AdaptiveGround + FineBlock
 * and GtndCell.Raw; every result has the same bits (Math.fround after each step where C# has a float), so tiles made here
 * and tiles made by C# meet without a seam. unity/Tools/unpack-test.mjs holds the two against each other.
 */
'use strict';
const f = Math.fround;

// Memory: a drive takes more than a thousand tiles of 260 KB, and the browser clears used buffers late: 80 MB lay about (26 Dec 2026). So the buffers that go out come back
// (op 'back') and are used again, and the working arrays stay.
const pool = new Map(), kept = {};
function back(buffer) { const p = pool.get(buffer.byteLength); if (p && p.length < 3) p.push(buffer); }   // tiles only: the map layers are all of different lengths
/** An array of heights to send, not cleared. */
function out(n) { if (!pool.has(4 * n)) pool.set(4 * n, []); const p = pool.get(4 * n); return new Float32Array(p.length ? p.pop() : new ArrayBuffer(4 * n)); }
/** A working array of this name, cleared. */
function work(name, Type, n) { const a = kept[name]; return a && a.length === n ? a.fill(0) : (kept[name] = new Type(n)); }

async function inflate(bytes) {
  const s = new Blob([bytes]).stream().pipeThrough(new DecompressionStream('deflate-raw'));
  return new Uint8Array(await new Response(s).arrayBuffer());
}

// ---- GTDM (coarse terrain cells) --------------------------------------------------------------------------------------------

/** GtdmCell: { n, h: Float32Array } from the file's bytes. */
async function gtdm(b) {
  const dv = new DataView(b.buffer, b.byteOffset, b.byteLength);
  if (b.length < 18 || b[0] !== 71 || b[1] !== 84 || b[2] !== 68 || b[3] !== 77) throw new Error('not a GTDM cell');
  const version = dv.getUint16(4, true), n = dv.getUint16(6, true), quantum = dv.getFloat32(12, true);
  if (version !== 2 || n < 5) throw new Error('GTDM version ' + version + ', n ' + n);
  const k = b[16], sh = b[17], body = 18 + 4 * k;
  if (sh > 30 || b.length < body) throw new Error('GTDM taps');
  const off = new Int32Array(k), w = new Int32Array(k);
  for (let t = 0; t < k; t++) {
    const p = 18 + 4 * t, dr = dv.getInt8(p), dc = dv.getInt8(p + 1);
    if (dr < -2 || dr > 0 || dc < -2 || dc > 2 || (dr === 0 && dc >= 0)) throw new Error('GTDM tap');
    off[t] = dr * n + dc; w[t] = dv.getInt16(p + 2, true);
  }
  const u = await inflate(b.subarray(body)), end = u.length;
  const v = work('cell', Int32Array, n * n), half = sh > 0 ? 2 ** (sh - 1) : 0, div = 2 ** sh;
  let pos = 0;
  const next = () => {
    let z = u[pos++];
    if (z >= 128) {
      z &= 127;
      for (let s = 7; ; s += 7) {
        if (pos >= end || s > 28) throw new Error('GTDM varint');
        const c = u[pos++];
        z += (c & 127) * 2 ** s;
        if (c < 128) break;
      }
    }
    return (z >>> 1) ^ -(z & 1);
  };
  for (let r = 0, i = 0; r < n; r++) {
    for (let c = 0; c < n; c++, i++) {
      if (pos >= end) throw new Error('GTDM short');
      let p;
      if (r >= 2 && c >= 2 && c <= n - 3) {
        let acc = half;                                       // sums stay far under 2^53: exact, as C#'s long
        for (let t = 0; t < k; t++) acc += w[t] * v[i + off[t]];
        p = Math.floor(acc / div);
      } else p = r === 0 ? (c === 0 ? 0 : v[i - 1]) : c === 0 ? v[i - n] : v[i - 1] + v[i - n] - v[i - n - 1];
      v[i] = next() + p;
    }
  }
  if (pos !== end) throw new Error('GTDM left over');
  const h = new Float32Array(n * n);
  for (let i = 0; i < h.length; i++) h[i] = v[i] * quantum;
  return { n, h };
}

// ---- the coarse tile: the 20.48 m surface and its generated detail (BundleDem) ------------------------------------------------

const CELL = 8192, D = f(0.70710678), SEA = f(0.5);
const F005 = f(0.05), F07 = f(0.7), F06 = f(0.6), F12 = f(1.2), F035 = f(0.35), G = f(1.4142);
const INV = [1 / 40, 1 / 24, 1 / 16];

function hash(x, y, seed) {
  let h = Math.imul(x, 0x8da6b343) ^ Math.imul(y, 0xd8163841) ^ Math.imul(seed, 0xcb1ab31f);
  h ^= h >>> 16; h = Math.imul(h, 0x7feb352d);
  h ^= h >>> 15; h = Math.imul(h, 0x846ca68b);
  return h ^ h >>> 16;
}

function dot(h, x, y) {
  switch (h & 7) {
    case 0: return x;
    case 1: return -x;
    case 2: return y;
    case 3: return -y;
    case 4: return f(f(x + y) * D);
    case 5: return f(f(-x + y) * D);
    case 6: return f(f(x - y) * D);
    default: return f(f(-x - y) * D);
  }
}

const fade = (t) => f(f(f(t * t) * t) * f(f(t * f(f(t * 6) - 15)) + 10));

function gradient(x, y, seed) {
  const ix = Math.floor(x), iy = Math.floor(y), tx = f(x - ix), ty = f(y - iy), x1 = f(tx - 1), y1 = f(ty - 1);
  const g00 = dot(hash(ix, iy, seed), tx, ty), g10 = dot(hash(ix + 1, iy, seed), x1, ty);
  const g01 = dot(hash(ix, iy + 1, seed), tx, y1), g11 = dot(hash(ix + 1, iy + 1, seed), x1, y1);
  const u = fade(tx), v = fade(ty);
  const a = f(g00 + f(f(g10 - g00) * u)), b = f(g01 + f(f(g11 - g01) * u));
  return f(f(a + f(f(b - a) * v)) * G);
}

function smooth(a, b, x) {
  let t = f(f(x - a) / f(b - a));
  t = t < 0 ? 0 : t > 1 ? 1 : t;
  return f(f(t * t) * f(3 - f(2 * t)));
}

function detail(e, n, h, slope) {
  if (h <= SEA || slope <= F005) return 0;
  const shore = f(f(h - SEA) / 2), amp = f(f(F12 * smooth(F005, F07, slope)) * (shore < 1 ? shore : 1));
  let sum = 0, weight = 1, total = 0;
  for (let o = 0; o < 3; o++) {
    sum = f(sum + f(weight * gradient(e * INV[o], n * INV[o], o + 1)));
    total = f(total + weight);
    weight = f(weight * 0.5);
  }
  let v = f(f(sum / total) * 2);
  const ridged = smooth(F06, F12, slope);
  if (ridged > 0) v = f(v + f(f(f(f(1 - f(2 * Math.abs(v))) - F035) - v) * ridged));
  return f(amp * v);
}

/** BundleDem.Fetch's surface and detail. a: n, cellM, e0, n0, m, oi0, oj0, w, h, ci0, ci1, cj0, cj1, then w·h cell ids (−1 sea, −2 none). */
function coarse(a, cells) {
  const [n, cellM, e0, n0, m, oi0, oj0, w, h, ci0, ci1, cj0, cj1] = a, ne = n + 2 * m;
  const at = (i, j) => {
    let c = i - oi0, r = j - oj0, id = c < 0 || r < 0 || c >= w || r >= h ? -2 : a[13 + r * w + c];
    if (id === -2) return null;
    if (id === -1) return { n: 401, h: null };
    const cell = cells.get(id);
    if (!cell) throw new Error('cell ' + id + ' is not here');
    return cell;
  };
  const ext = work('ext', Float32Array, ne * ne);
  // per column: the cell column and its offset (the same for every row of a cell)
  const col = new Array(ne), e = new Float64Array(ne);
  for (let c = 0; c < ne; c++) { e[c] = e0 + (c - m) * cellM; col[c] = Math.floor(e[c] / CELL); }
  for (let r = 0; r < ne; r++) {
    const north = n0 + (r - m) * cellM, j0 = Math.floor(north / CELL);
    let li = NaN, cell = null, i = 0, j = 0, q = 0, H = null, perM = 0, row = 0, ty = 0;
    for (let c = 0; c < ne; c++) {
      if (col[c] !== li) {
        li = i = col[c]; j = j0; cell = at(i, j);
        if (!cell) { i = Math.max(ci0, Math.min(ci1, i)); j = Math.max(cj0, Math.min(cj1, j)); cell = at(i, j); }
        q = cell.n; H = cell.h; perM = (q - 1) / CELL;
        let y = (north - j * CELL) * perM;
        y = y < 0 ? 0 : y > q - 1 ? q - 1 : y;
        row = Math.min(Math.trunc(y), q - 2); ty = f(y - row);
      }
      if (H === null) continue;   // sea: 0
      let x = (e[c] - i * CELL) * perM;
      x = x < 0 ? 0 : x > q - 1 ? q - 1 : x;
      const k = Math.min(Math.trunc(x), q - 2), tx = f(x - k), o = row * q + k;
      const h00 = H[o], h10 = H[o + 1], h01 = H[o + q], h11 = H[o + q + 1];
      ext[r * ne + c] = f(f(f(h00 + f(f(h10 - h00) * tx)) * f(1 - ty)) + f(f(h01 + f(f(h11 - h01) * tx)) * ty));
    }
  }
  const scale = f(1 / f(2 * m * cellM)), g = out(n * n);
  for (let r = 0; r < n; r++) {
    const north = n0 + r * cellM, er = (r + m) * ne + m;
    for (let c = 0; c < n; c++) {
      const k = er + c, gx = f(f(ext[k + m] - ext[k - m]) * scale), gy = f(f(ext[k + m * ne] - ext[k - m * ne]) * scale);
      g[r * n + c] = f(ext[k] + detail(e0 + c * cellM, north, ext[k], f(Math.sqrt(f(f(gx * gx) + f(gy * gy))))));
    }
  }
  return g;
}

// ---- the fine 1 m tiles (AdaptiveGround.Decode, FineBlock.Fill) ---------------------------------------------------------------

const STEP = 200, SEA_MM = 50, CLASSES = 5, RUN = 12, NEAR = 7, CONTEXTS = CLASSES * 2 * NEAR + 2;
const RATE = [1, 2, 2, 3, 3, 3, 4, 4, 4, 4, 4, 4, 5, 5, 5, 5];

function adaptive(data, n, top, lattice) {
  const g = work('fine', Int32Array, n * n), end = data.length;
  if (end === 0) return g;
  const chance = new Int32Array(CONTEXTS * RUN).fill(32768), seen = new Uint8Array(CONTEXTS * RUN);
  let at = 0, code = 0, range = 0xffffffff;
  const next = () => (at < end ? data[at++] : 0);
  for (let k = 0; k < 4; k++) code = (code * 256 + next()) >>> 0;
  const refill = () => { while (range < 16777216) { range = (range << 8) >>> 0; code = ((code << 8) | next()) >>> 0; } };
  const bit = (i) => {
    const p = chance[i], s = seen[i], rate = RATE[s];
    const bound = (range >>> 16) * (p < 256 ? 256 : p > 65280 ? 65280 : p), one = code >= bound;
    if (one) { code -= bound; range -= bound; chance[i] = p - (p >> rate); } else { range = bound; chance[i] = p + ((65536 - p) >> rate); }
    if (s < 15) seen[i] = s + 1;
    if (range < 16777216) refill();
    return one;
  };
  const plain = (bits) => {
    let v = 0;
    for (; bits > 0; bits--) {
      range >>>= 1;
      const one = code >= range;
      if (one) code -= range;
      v = v << 1 | (one ? 1 : 0);
      refill();
    }
    return v;
  };
  const signed = (context) => {
    const i = context * RUN;
    if (!bit(i)) return 0;
    const negative = plain(1) === 1;
    let a = 1;
    while (a < RUN && bit(i + a)) a++;
    if (a === RUN) {
      let z = 0;
      while (plain(1) === 1) if (++z > 20) return 0;
      a = RUN - 1 + (1 << z | plain(z));
    }
    return negative ? -a : a;
  };
  const between = (i, step, k, last) => {
    const b = g[i - step], c = g[i + step];
    const a = k >= 3 ? g[i - 3 * step] : 2 * b - c, d = k + 3 <= last ? g[i + 3 * step] : 2 * c - b;
    return (9 * (b + c) - a - d + 8) >> 4;
  };
  let before = 0;
  for (let r = 0; r < n; r += top)
    for (let c = 0; c < n; c += top) {
      before = r + c === 0 ? plain(16) : before + signed(CONTEXTS - 2);
      g[r * n + c] = before * STEP;
    }
  const points = ((n - 1) / lattice | 0) + 1, cls = new Int32Array(points * points);
  before = 0;
  for (let k = 0; k < cls.length; k++) cls[k] = before = Math.min(Math.max(before + signed(CONTEXTS - 1), 0), CLASSES - 1);
  let south = new Int32Array((n >> 1) + 4), here = new Int32Array((n >> 1) + 4);
  for (let s = top >> 1; s >= 1; s >>= 1) {
    const last = (n - 1) / s | 0, fine = s <= 2 ? 1 : 0;
    for (let kind = 0; kind < 3; kind++) {
      south.fill(0); here.fill(0);
      for (let r = kind === 0 ? 0 : 1; r <= last; r += 2) {
        const t = south; south = here; here = t; here.fill(0);
        const row = r * s * n, latticeRow = ((r * s + (lattice >> 1)) / lattice | 0) * points;
        for (let c = kind === 1 ? 0 : 1; c <= last; c += 2) {
          const i = row + c * s, m = c >> 1;
          let h = kind === 0 ? between(i, s, c, last) : kind === 1 ? between(i, s * n, r, last) : (between(i, s, c, last) + between(i, s * n, r, last) + 1) >> 1;
          if (h <= SEA_MM) h = 0;
          const k = cls[latticeRow + ((c * s + (lattice >> 1)) / lattice | 0)];
          const near = 2 * (here[m] + south[m + 1]) + south[m] + south[m + 2];
          const d = signed((k * 2 + fine) * NEAR + (near === 0 ? 0 : near <= 1 ? 1 : near <= 3 ? 2 : near <= 6 ? 3 : near <= 12 ? 4 : near <= 24 ? 5 : 6));
          here[m + 1] = Math.min(Math.abs(d), 1000);
          h = (h + d * (STEP << k)) | 0;
          g[i] = h > SEA_MM ? h : 0;
        }
      }
    }
  }
  return g;
}

const halfway = (a, b, c, d) => { const h = (9 * (b + c) - a - d + 8) >> 4; return h > SEA_MM ? h : 0; };
const MM = f(0.001);

/** FineBlock.Tile + Fill: the tile's bytes to 257 × 257 heights 1 m apart, metres. */
function fineTile(bytes) {
  const m = 129, n = 2 * m - 1, mm = adaptive(bytes, m, 64, 16), fine = work('metre', Int32Array, n * n);
  for (let r = 0; r < m; r++)
    for (let c = 0; c < m; c++) {
      const i = r * m + c, o = 2 * r * n + 2 * c, h = mm[i];
      fine[o] = h;
      if (c + 1 < m) fine[o + 1] = halfway(c > 0 ? mm[i - 1] : 2 * h - mm[i + 1], h, mm[i + 1], c + 2 < m ? mm[i + 2] : 2 * mm[i + 1] - h);
    }
  for (let r = 1; r < n; r += 2)
    for (let c = 0; c < n; c++) {
      const o = r * n + c, a = fine[o - n], b = fine[o + n];
      fine[o] = halfway(r > 1 ? fine[o - 3 * n] : 2 * a - b, a, b, r + 3 < n ? fine[o + 3 * n] : 2 * b - a);
    }
  const g = out(n * n);
  for (let k = 0; k < g.length; k++) g[k] = fine[k] * MM;
  return g;
}

// ---- the jobs ---------------------------------------------------------------------------------------------------------------

const cells = new Map();

/** One job: a typed array (its buffer goes back), or null for a job that answers nothing. */
async function run(op, a, bytes) {
  switch (op) {
    case 'hello': return new Uint8Array(await inflate(new Uint8Array([0xab, 0x02, 0x00])));   // deflate-raw of "z": the browser can inflate
    case 'cell': cells.set(a[0], await gtdm(bytes)); return null;
    case 'drop': cells.delete(a[0]); return null;
    case 'coarse': return coarse(a, cells);
    case 'fine': return fineTile(bytes);
    case 'inflate': {
      const r = await inflate(bytes);
      if (r.length !== a[0]) throw new Error(r.length + ' bytes, expected ' + a[0]);
      return r;
    }
    default: throw new Error('unknown job ' + op);
  }
}

if (typeof self !== 'undefined' && typeof self.postMessage === 'function' && typeof importScripts === 'function') {
  let line = Promise.resolve();   // one after the other: a tile's cells come before it
  self.onmessage = (ev) => {
    const { id, op, a, bytes } = ev.data;
    if (op === 'back') { back(bytes); return; }
    line = line.then(async () => {
      const t = performance.now();
      try {
        const r = await run(op, a, bytes ? new Uint8Array(bytes) : null);
        self.postMessage({ id, ok: 1, ms: performance.now() - t, buffer: r ? r.buffer : null }, r ? [r.buffer] : []);
      } catch (e) { self.postMessage({ id, ok: 0, ms: performance.now() - t, error: String(e && e.message || e) }); }
    });
  };
}
if (typeof module !== 'undefined') module.exports = { run, cells, back };
