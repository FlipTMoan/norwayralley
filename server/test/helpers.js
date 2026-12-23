// A server on a test port with a clock the test can move, and players who talk to it over real sockets.
import assert from 'node:assert/strict';
import WebSocket from 'ws';
import { makeApp } from '../src/app.js';
import { readConfig } from '../src/config.js';

export const TICKET = /^a\.[A-Za-z0-9_-]{22}$/;

export async function startServer(port, env = {}) {
  const clock = { ms: Date.UTC(2026, 11, 23) };
  const lines = [];
  const app = makeApp(readConfig({ PORT: String(port), ...env }), { now: () => clock.ms, log: (l) => lines.push(l) });
  await app.listen();
  const players = [];
  let computers = 0;
  return {
    app, lines, url: `http://127.0.0.1:${port}`,
    pass(ms) { clock.ms += ms; app.tick(); },
    /** Without an address given, everybody has a computer of their own (127.2.x.y). */
    async player(options = {}) {
      computers++;
      const p = new Player(port, { address: `127.2.${computers >> 8}.${computers & 255}`, ...options });
      players.push(p);
      await p.open;
      return p;
    },
    async stop() { for (const p of players) p.ws.terminate(); await app.stop(); },
  };
}

export class Player {
  constructor(port, { address, origin = `http://localhost:${port}`, headers = {}, hello = true, game = 7 } = {}) {
    this.ws = new WebSocket(`ws://127.0.0.1:${port}/ws`, { localAddress: address, origin, headers });
    this.inbox = [];
    this.waiting = [];
    this.closed = new Promise((resolve) => this.ws.on('close', (code) => resolve(code)));
    this.ws.on('close', () => { for (const w of this.waiting.splice(0)) w.reject(new Error('closed')); });
    this.ws.on('message', (data) => {
      const msg = JSON.parse(data), i = this.waiting.findIndex((w) => w.t === msg.t);
      if (i >= 0) this.waiting.splice(i, 1)[0].resolve(msg); else this.inbox.push(msg);
    });
    this.open = new Promise((resolve, reject) => {
      this.ws.on('open', resolve);
      this.ws.on('unexpected-response', (_, res) => { reject(new Error(String(res.statusCode))); this.ws.terminate(); });
      this.ws.on('error', reject);
    });
    this.open.catch(() => {});
    if (hello) this.open.then(() => this.send({ t: 'hello', v: 1, game }), () => {});
  }

  send(message) { this.ws.send(typeof message === 'string' || Buffer.isBuffer(message) ? message : JSON.stringify(message)); }

  /** The next message of this type, already here or still to come. */
  next(t, ms = 2000) {
    const i = this.inbox.findIndex((m) => m.t === t);
    if (i >= 0) return Promise.resolve(this.inbox.splice(i, 1)[0]);
    if (this.ws.readyState > 1) return Promise.reject(new Error('closed'));
    return new Promise((resolve, reject) => {
      const timer = setTimeout(() => reject(new Error(`no "${t}" came; here: ${JSON.stringify(this.inbox)}`)), ms);
      this.waiting.push({ t, resolve: (m) => { clearTimeout(timer); resolve(m); }, reject: (e) => { clearTimeout(timer); reject(e); } });
    });
  }

  ask(message, answer) { this.send(message); return this.next(answer); }

  /** Everything the server had to say is here once it answers this. */
  async settled() { await this.ask({ t: 'ping' }, 'pong'); return this.inbox; }

  async refused(message, why) {
    const no = await this.ask(message, 'no');
    assert.equal(no.why, why);
    return no;
  }
}

export const HOST = { t: 'create', name: 'ELG-42', car: 'porsche', stage: 'Rv7 Hardangervidda' };
export const GUEST = { name: 'BJØRN-17', car: 'volvo240' };

/** A room with its host and one guest who came by the link. */
export async function roomOfTwo(server, guestAddress) {
  const host = await server.player();
  const room = await host.ask(HOST, 'in');
  const guest = await server.player(guestAddress && { address: guestAddress });
  const place = await guest.ask({ t: 'join', ticket: room.ticket, ...GUEST }, 'in');
  await host.next('came');
  return { host, room, guest, place };
}
