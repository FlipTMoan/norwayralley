// The server around the rooms: HTTP (health, the game's files) and the WebSocket connections with their limits.
import { createServer } from 'node:http';
import { existsSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { WebSocketServer } from 'ws';
import { sendFile } from './files.js';
import { Addresses, addressOf, Bucket } from './limits.js';
import { MAX_BYTES, OLDEST, PROTOCOL, read } from './messages.js';
import { makeRelay } from './relay.js';
import { Rooms } from './rooms.js';

const HELLO_MS = 10_000;          // to say hello
const IDLE_MS = 600_000;          // without a room
const PULSE_MS = 25_000;          // ping; no answer until the next one = gone
const BURST = 120, PER_SECOND = 5; // messages: a handshake with 7 others fits, driving data does not
const MOST_UNSENT = 256 * 1024;   // a player who does not read is let go
export const CLOSE = { reload: 4001, badMessages: 4003, tooFast: 4008, idle: 4009, restart: 1012 };

export function makeApp(config, { now = Date.now, log = defaultLog } = {}) {
  const addresses = new Addresses(now);
  const rooms = new Rooms({ config, relay: makeRelay(config.relay), addresses, now, log });
  const conns = new Set();
  const folders = { unity: config.gameDir, data: config.dataDir };
  let stopping = false;

  if (config.saveFile && existsSync(config.saveFile)) {
    const text = readFileSync(config.saveFile, 'utf8');
    rmSync(config.saveFile);
    try {
      const saved = JSON.parse(text);
      if (saved.v === PROTOCOL) rooms.load(saved.rooms);
      log(`${rooms.size} rooms taken over from before the restart`);
    } catch { log('SAVE_FILE could not be read: starting without the old rooms'); }
  }

  // ---- HTTP ---------------------------------------------------------------------------------------------------------------

  const http = createServer({ headersTimeout: 10_000, requestTimeout: 30_000 }, (req, res) => {
    answer(req, res).catch((e) => { log(`error: ${e.code ?? e.name}`); if (res.headersSent) res.destroy(); else plain(res, 500, 'error'); });
  });

  async function answer(req, res) {
    res.setHeader('X-Content-Type-Options', 'nosniff');
    if (req.method !== 'GET' && req.method !== 'HEAD') return plain(res, 405, 'GET only', { Allow: 'GET, HEAD', Connection: 'close' });
    const url = req.url.split('?')[0];
    if (url === '/health') return json(res, stopping ? 503 : 200, { ok: !stopping, v: PROTOCOL, rooms: rooms.size, players: rooms.players, connections: conns.size });
    if (config.gameDir) {
      if (url === '/' || url === '/unity') return res.writeHead(302, { Location: '/unity/' }).end();
      if (url === '/unity/server.json') return json(res, 200, { v: PROTOCOL, url: '/ws' });   // a game from here uses this server
    }
    if (!await sendFile(req, res, folders)) plain(res, 404, 'not found');
  }

  // ---- connections --------------------------------------------------------------------------------------------------------

  const sockets = new WebSocketServer({ noServer: true, maxPayload: MAX_BYTES, perMessageDeflate: false });

  http.on('upgrade', (req, socket, head) => {
    socket.on('error', () => socket.destroy());
    const refuse = (status) => socket.end(`HTTP/1.1 ${status}\r\nConnection: close\r\nContent-Length: 0\r\n\r\n`, () => socket.destroy());
    if (req.url.split('?')[0] !== '/ws') return refuse('404 Not Found');
    if (!originAllowed(req.headers.origin)) return refuse('403 Forbidden');
    if (stopping || conns.size >= config.maxConnections) return refuse('503 Service Unavailable');
    const address = addressOf(req, config.front), from = addresses.get(address);
    if (from.open >= config.maxPerAddress || !from.connects.take(now())) return refuse('429 Too Many Requests');
    sockets.handleUpgrade(req, socket, head, (ws) => connect(ws, address, from));
  });

  /** Browsers say truthfully which page connects, so other web pages cannot use the server through their visitors. */
  function originAllowed(origin) {
    return config.origins.has(origin) || (config.anyLocalOrigin && /^http:\/\/(localhost|127\.0\.0\.1|\[::1\])(:\d+)?$/.test(origin ?? ''));
  }

  function connect(ws, address, from) {
    const conn = {
      address, ws, game: null, room: null, member: null, knock: null, alive: true, strikes: 0, since: now(), bucket: new Bucket(BURST, PER_SECOND, now()),
      send(message) {
        if (ws.readyState !== ws.OPEN) return;
        if (ws.bufferedAmount > MOST_UNSENT) return ws.terminate();
        ws.send(JSON.stringify(message));
      },
    };
    from.open++;
    conns.add(conn);
    ws.on('message', (data, binary) => receive(conn, data, binary));
    ws.on('ping', () => inTime(conn));
    ws.on('pong', () => { conn.alive = true; });
    ws.on('error', () => {});   // too big, not UTF-8 ...: ws closes it itself, 'close' follows
    ws.on('close', () => {
      conns.delete(conn);
      addresses.get(address).open--;
      rooms.dropped(conn);
    });
  }

  function inTime(conn) {
    if (conn.bucket.take(now())) return true;
    if (conn.ws.readyState === conn.ws.OPEN) end(conn, CLOSE.tooFast, 'too-fast');
    return false;
  }

  function receive(conn, data, binary) {
    if (conn.ws.readyState !== conn.ws.OPEN || !inTime(conn)) return;   // what was still on its way after we closed
    const msg = binary ? { bad: 'binary' } : read(data.toString());
    if (msg.bad) {
      if (++conn.strikes >= 3) return end(conn, CLOSE.badMessages, 'bad-messages');
      return conn.send({ t: 'no', to: msg.t ?? null, why: 'bad-message', field: msg.bad });
    }
    if (msg.t === 'ping') return conn.send({ t: 'pong' });
    if (msg.t === 'hello') return hello(conn, msg);
    if (conn.game === null) return conn.send({ t: 'no', to: msg.t, why: 'hello-first' });
    try { rooms.handle(conn, msg); } catch (e) {   // a mistake of ours costs one player the connection, not everybody
      log(`error in ${msg.t}: ${e.name} ${e.stack.split('\n')[1]?.trim()}`);
      conn.ws.close(1011);
    }
  }

  function hello(conn, { v, game }) {
    if (v < OLDEST || v > PROTOCOL) {   // this answer and its code never change, so that every old client understands them
      conn.send({ t: 'reload', old: v < OLDEST ? 'game' : 'server' });
      return conn.ws.close(CLOSE.reload, 'reload');
    }
    if (conn.game !== null) return conn.send({ t: 'no', to: 'hello', why: 'bad-message', field: 't' });
    conn.game = game;
    conn.send({ t: 'welcome', v: PROTOCOL, maxPlayers: config.maxPlayers, awayMs: config.awayMs });
  }

  function end(conn, code, why) {
    conn.send({ t: 'closed', why });
    conn.ws.close(code, why);
  }

  // ---- time ---------------------------------------------------------------------------------------------------------------

  let lastPulse = now(), lastSweep = now();
  function tick() {
    rooms.tick();
    const t = now(), pulse = t - lastPulse >= PULSE_MS;
    if (pulse) lastPulse = t;
    for (const conn of conns) {
      if (conn.room || conn.knock) conn.since = t;
      if (t - conn.since >= (conn.game === null ? HELLO_MS : IDLE_MS)) end(conn, CLOSE.idle, 'idle');
      if (!pulse) continue;
      if (!conn.alive) { conn.ws.terminate(); continue; }
      conn.alive = false;
      if (conn.ws.readyState === conn.ws.OPEN) conn.ws.ping();
    }
    if (t - lastSweep >= 60_000) { lastSweep = t; addresses.sweep(); }
  }
  const timer = setInterval(tick, 1000);

  return {
    http, rooms, addresses, tick,
    listen: () => new Promise((resolve, reject) => { http.once('error', reject); http.listen(config.port, config.host, resolve); }),
    /** Say "back in a moment", keep the rooms for the next start when there is a place for them, and go. */
    async stop() {
      if (stopping) return;
      stopping = true;
      clearInterval(timer);
      if (config.saveFile) writeFileSync(config.saveFile, JSON.stringify({ v: PROTOCOL, rooms: rooms.save() }), { mode: 0o600 });
      const closed = new Promise((resolve) => http.close(resolve));
      for (const conn of conns) {   // spread out, so they do not all come back in the same second
        conn.send({ t: 'bye', kept: Boolean(config.saveFile), retryMs: 2000 + Math.floor(Math.random() * 3000) });
        conn.ws.close(CLOSE.restart, 'restart');
      }
      const late = setTimeout(() => { for (const conn of conns) conn.ws.terminate(); http.closeAllConnections(); }, 1500);
      await closed;
      clearTimeout(late);
    },
  };
}

function plain(res, status, text, headers) { res.writeHead(status, { 'Content-Type': 'text/plain', 'Content-Length': text.length, ...headers }).end(text); }

function json(res, status, value) {
  const text = JSON.stringify(value);
  res.writeHead(status, { 'Content-Type': 'application/json', 'Cache-Control': 'no-cache', 'Content-Length': Buffer.byteLength(text) }).end(text);
}

/** Time and event only: never an address, name, code, ticket or message. */
function defaultLog(line) { console.log(`${new Date().toISOString().slice(0, 19)}Z ${line}`); }
