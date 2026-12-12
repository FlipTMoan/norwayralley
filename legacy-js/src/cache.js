/**
 * Local cache of everything the game fetches from the geodata services:
 * Kartverket DEM tiles, Overpass answers, NVDB signs and surfaces, SR16
 * forest images, OSRM routes and the map's OSM tiles. Entries live in
 * IndexedDB (ArrayBuffer, Blob or JSON) and stay there (owner, 2026-12-11: "not removed unless versioning requires it
 * or user asks for it"): nothing is evicted, and the database is shared with the Unity game on the same origin, so this
 * code never deletes an entry except on the player's CLEAR. At the write limit (32 GB at most, 10 % of the browser quota
 * kept free) or when the browser refuses a write (QuotaExceededError) the cache is full: answers are used, not stored. A hit
 * never touches the network, which is both the speed-up and the resilience:
 * a place driven once keeps working when a service is down.
 *
 * `createCache(backend)` takes any store with get/put/listByAge/clear (no per-key delete: nothing is
 * removed but by the player's CLEAR), so the logic is testable without a browser.
 */
import { logger } from './log.js';

const log = logger('cache');

export const MAX_BUDGET = 32 * 1024 ** 3;       // 32 GB at most (user, 2026-11-18)
export const DEFAULT_BUDGET = MAX_BUDGET;
export const KEEP_FREE = 0.10;                    // share of the browser quota never used by the cache
const RECHECK_MS = 5 * 60 * 1000;                 // measure the room again this often…
const RECHECK_BYTES = 256 * 1024 ** 2;            // …and after this much was written

/**
 * The budget for the room the browser reports (navigator.storage.estimate): at most 32 GB, and 10 % of the
 * origin's quota stays unused, with the origin's other data counting against it. A web page cannot see the
 * disk itself; Chrome derives the quota from the disk size and free space, so this is the closest a page can
 * get to "leave 10 % of the disk free". Unknown figures do not limit. Same rule as GeoCache.BudgetFor in Unity.
 */
export function budgetFor(estimate, ours) {
  let b = MAX_BUDGET;
  if (estimate && estimate.quota > 0 && estimate.usage >= 0) {
    b = Math.min(b, Math.max(0, Math.floor((1 - KEEP_FREE) * estimate.quota) - Math.max(0, estimate.usage - ours)));
  }
  return b;
}

async function browserEstimate() {
  try {
    if (typeof navigator !== 'undefined' && navigator.storage?.estimate) return await navigator.storage.estimate();
  } catch { /* unsupported */ }
  return null;
}
const DB_NAME = 'rally-cache';
const STORE = 'entries';
const TOUCH_EVERY = 60000;                     // ms between "last used" timestamp updates of one entry

/** A store refusal for lack of room (QuotaExceededError in Chrome, Firefox and Safari). */
export function isQuotaError(error) {
  return /quota/i.test(`${error?.name || ''} ${error?.message || ''}`);
}

/** Size in bytes of a value as stored. */
export function sizeOf(value) {
  if (value == null) return 0;
  if (value instanceof ArrayBuffer) return value.byteLength;
  if (ArrayBuffer.isView(value)) return value.byteLength;
  if (typeof Blob !== 'undefined' && value instanceof Blob) return value.size;
  if (typeof value === 'string') return value.length * 2;
  return JSON.stringify(value).length * 2;
}

/* ------------------------------------------------------------------ *
 *  IndexedDB backend                                                   *
 * ------------------------------------------------------------------ */
function request(req) {
  return new Promise((resolve, reject) => {
    req.onsuccess = () => resolve(req.result);
    req.onerror = () => reject(req.error || new Error('IndexedDB request failed'));
  });
}

async function openDb() {
  if (typeof indexedDB === 'undefined') return null;
  try {
    const req = indexedDB.open(DB_NAME, 1);
    req.onupgradeneeded = () => {
      const db = req.result;
      const store = db.createObjectStore(STORE, { keyPath: 'key' });
      store.createIndex('at', 'at');
    };
    return await request(req);
  } catch (error) {
    log.warn(`IndexedDB unavailable, caching disabled: ${error.message}`);
    return null;
  }
}

/** The browser store: entries are `{ key, kind, value, size, at }`. */
export function indexedDbBackend() {
  const dbPromise = openDb();
  const tx = async (mode, fn) => {
    const db = await dbPromise;
    if (!db) return undefined;
    const store = db.transaction(STORE, mode).objectStore(STORE);
    return fn(store);
  };
  /** A write counts once committed: a full store lets the request succeed and aborts the commit with QuotaExceededError. */
  const write = async (fn) => {
    const db = await dbPromise;
    if (!db) return undefined;
    return new Promise((resolve, reject) => {
      const t = db.transaction(STORE, 'readwrite');
      t.oncomplete = () => resolve();
      t.onabort = () => reject(t.error || new Error('IndexedDB write aborted'));
      try { fn(t.objectStore(STORE)); } catch (error) { reject(error); try { t.abort(); } catch { /* over */ } }
    });
  };
  return {
    available: () => dbPromise.then((db) => Boolean(db)),
    get: (key) => tx('readonly', (s) => request(s.get(key))),
    put: (entry) => write((s) => s.put(entry)),
    clear: () => tx('readwrite', (s) => request(s.clear())),
    /** All entries' { key, size, at }, oldest first (no values: cheap). */
    listByAge: () => tx('readonly', (s) => new Promise((resolve, reject) => {
      const out = [];
      const cursor = s.index('at').openCursor();
      cursor.onsuccess = () => {
        const c = cursor.result;
        if (!c) { resolve(out); return; }
        out.push({ key: c.value.key, size: c.value.size, at: c.value.at, kind: c.value.kind });
        c.continue();
      };
      cursor.onerror = () => reject(cursor.error);
    })),
  };
}

/** An in-memory store with the same shape (tests, or no IndexedDB); `quota` (bytes) makes a put past it throw like a full IndexedDB. */
export function memoryBackend({ quota = -1 } = {}) {
  const map = new Map();
  let puts = 0;
  return {
    available: async () => true,
    get: async (key) => map.get(key),
    get putsTried() { return puts; },
    put: async (entry) => {
      puts++;
      if (quota >= 0) {
        let used = 0;
        for (const e of map.values()) if (e.key !== entry.key) used += e.size || 0;
        if (used + (entry.size || 0) > quota) { const e = new Error('test quota'); e.name = 'QuotaExceededError'; throw e; }
      }
      map.set(entry.key, entry);
    },
    clear: async () => { map.clear(); },
    listByAge: async () => [...map.values()].map(({ key, size, at, kind }) => ({ key, size, at, kind })).sort((a, b) => a.at - b.at),
  };
}

/* ------------------------------------------------------------------ *
 *  The cache                                                           *
 * ------------------------------------------------------------------ */
export function createCache(backend, { budget = DEFAULT_BUDGET, now = Date.now, estimate = null } = {}) {
  let bytes = null;          // running total, counted on first use
  let disabled = false;
  let full = false, quotaHit = false, fullSince = 0;
  let lastRoomCheck = -Infinity;
  let writtenSinceCheck = 0;
  let checkingRoom = null;
  const pending = new Map(); // key → in-flight promise, so parallel asks share one load

  async function total() {
    if (bytes != null) return bytes;
    const list = (await backend.listByAge()) || [];
    bytes = list.reduce((s, e) => s + (e.size || 0), 0);
    return bytes;
  }

  function markFull(why, quota) {
    quotaHit = quotaHit || quota;
    if (full) return;
    full = true; fullSince = now();
    log.warn(`${why}: new map data is used but not stored, nothing stored is deleted (CLEAR frees room)`);
  }

  function checkLimit(ours) {
    if (ours >= budget) markFull(`write limit ${(budget / 1024 ** 3).toFixed(1)} GB reached`, false);
    else if (full && !quotaHit) { full = false; log.info('room again, storing new map data'); }
  }

  /** Measure the room (estimate()) and set the write limit from it; writing stops (nothing is deleted) when the room shrank. */
  async function refreshBudget() {
    if (!estimate || disabled) return budget;
    if (checkingRoom) return checkingRoom;
    checkingRoom = (async () => {
      lastRoomCheck = now();
      writtenSinceCheck = 0;
      try {
        const e = await estimate();
        const ours = await total();
        const next = budgetFor(e, ours);
        if (next !== budget) {
          const why = e?.quota > 0 ? `browser quota ${(e.quota / 1024 ** 3).toFixed(1)} GB, ${(e.usage / 1024 ** 3).toFixed(2)} GB used, 10 % kept free` : 'quota unknown';
          log.info(`budget ${(next / 1024 ** 3).toFixed(1)} GB (${why}; at most 32 GB)`);
        }
        budget = next;
        if (quotaHit && ours < budget && now() - fullSince >= RECHECK_MS) quotaHit = false;   // try writing again
        checkLimit(ours);
      } catch (error) {
        log.debug(`could not measure the storage room: ${error.message}`);
      }
      return budget;
    })().finally(() => { checkingRoom = null; });
    return checkingRoom;
  }

  const cache = {
    get budget() { return budget; },
    /** True while new answers are not stored (write limit reached, or the store had no room). */
    get full() { return full; },
    /** Set the write limit; nothing is deleted when the cache already holds more. */
    async setBudget(b) { budget = Math.max(0, b); if (bytes != null) checkLimit(bytes); },
    refreshBudget,

    /** The cached value for `key`, or `loader()`'s result after storing it. */
    async fetch(key, loader, { kind = 'data' } = {}) {
      if (disabled) return loader();
      if (pending.has(key)) return pending.get(key);
      const run = (async () => {
        let hit = null;
        try {
          hit = await backend.get(key);
        } catch (error) {
          log.warn(`cache read failed (${error.message}); caching disabled`);
          disabled = true;
        }
        if (hit) {
          const t = now();
          if (t - (hit.at || 0) > TOUCH_EVERY && !full) backend.put({ ...hit, at: t }).catch(() => {});
          return hit.value;
        }
        const value = await loader();
        if (value == null) return value;
        const size = sizeOf(value);
        if (full) return value;                                   // no room: played from the network, not stored
        try {
          const ours = await total();
          if (ours + size > budget) { markFull(`write limit ${(budget / 1024 ** 3).toFixed(1)} GB reached`, false); return value; }
          await backend.put({ key, kind, value, size, at: now() });
          bytes = ours + size;
          writtenSinceCheck += size;
          // Other data fills the disk too: measure again every few minutes and every 256 MB written.
          if (estimate && (writtenSinceCheck >= RECHECK_BYTES || now() - lastRoomCheck >= RECHECK_MS)) await refreshBudget();
        } catch (error) {
          if (isQuotaError(error)) markFull('browser storage full', true);
          else log.debug(`cache write skipped for ${kind}: ${error.message}`);
        }
        return value;
      })().finally(() => pending.delete(key));
      pending.set(key, run);
      return run;
    },

    async stats() {
      const list = (await backend.listByAge()) || [];
      const byKind = {};
      for (const e of list) byKind[e.kind] = (byKind[e.kind] || 0) + (e.size || 0);
      bytes = list.reduce((s, e) => s + (e.size || 0), 0);
      return { entries: list.length, bytes, budget, byKind, full };
    },

    /** The player's CLEAR: the only deletion this cache makes (the shared database's Unity entries go too). */
    async clear() {
      await backend.clear();
      bytes = 0;
      full = quotaHit = false;
    },
  };
  return cache;
}

/* The game's cache: IndexedDB when the browser has it, memory otherwise. */
const hasIdb = typeof indexedDB !== 'undefined';
export const cache = createCache(hasIdb ? indexedDbBackend() : memoryBackend(), { estimate: browserEstimate });

/** Ask the browser to keep the store across storage pressure (best effort). */
export async function requestPersistence() {
  try {
    if (navigator.storage?.persist) {
      const ok = await navigator.storage.persist();
      log.info(`persistent storage ${ok ? 'granted' : 'not granted'}`);
    }
  } catch { /* unsupported */ }
}

/** Convenience: cached JSON GET. */
export function cachedJson(url, init, { kind = 'json', signal } = {}) {
  return cache.fetch(url, async () => {
    const response = await fetch(url, { ...init, signal });
    if (!response.ok) throw new Error(`HTTP ${response.status}`);
    return response.json();
  }, { kind });
}
