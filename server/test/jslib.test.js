// The game's own page scripts (unity/Assets/_Rally/Plugins/WebGL/peer.jslib and room.jslib) against hostile peers and a hostile link, without Unity
// and without a browser: Emscripten's mergeInto, the page and WebRTC are played by a few lines here.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import vm from 'node:vm';

const folder = new URL('../../unity/Assets/_Rally/Plugins/WebGL/', import.meta.url);

function page(address = 'https://game.example/unity/', serverJson = null) {
  const events = [], sockets = [], calls = [];
  class Emitter { on(name, f) { ((this.handlers ??= {})[name] ??= []).push(f); return this; } emit(name, ...a) { for (const f of this.handlers?.[name] ?? []) f(...a); } }
  /** PeerJS 1.5.4's JSON connection: it parses in _handleDataMessage, looked up at each message. */
  class Conn extends Emitter {
    constructor(peer, label, serialization = 'json') { super(); Object.assign(this, { peer, label, serialization, open: true, metadata: null }); }
    _handleDataMessage({ data }) { const msg = JSON.parse(data), more = msg.__peerData; if (more?.type === 'close') return this.close(); this.emit('data', msg); }
    arrives(data) { this._handleDataMessage({ data }); }
    close() { this.closed = true; }
  }
  class Peer extends Emitter { constructor(id) { super(); this.id = id; page.peer = this; } destroy() {} }
  class RTCPeerConnection {
    constructor() { calls.push(this); this.remote = null; }
    createDataChannel(label) { return { label, readyState: 'connecting', bufferedAmount: 0 }; }
    get remoteDescription() { return this.remote; }
    get localDescription() { return { sdp: 'v=0' }; }
    async setLocalDescription() {} async setRemoteDescription(d) { this.remote = d; } async addIceCandidate() {}
    close() { this.closed = true; }
  }
  class WebSocket {
    constructor(url) { this.url = url; this.readyState = 1; this.sent = []; sockets.push(this); }
    send(text) { this.sent.push(JSON.parse(text)); } close() { this.readyState = 3; }
    says(msg) { this.onmessage({ data: JSON.stringify(msg) }); }
  }
  const library = {};
  const world = vm.createContext({
    LibraryManager: { library }, mergeInto: (lib, more) => Object.assign(lib, more), UTF8ToString: (s) => s ?? '', RallyDom: { cstr: (s) => s },
    SendMessage: (o, m, json) => events.push(JSON.parse(json)), console: { warn() {} }, location: new URL(address), URL, URLSearchParams, WebSocket, RTCPeerConnection,
    fetch: async () => (serverJson ? { ok: true, json: async () => serverJson } : { ok: false }), setTimeout: () => 1, clearTimeout() {}, setInterval: () => 1, clearInterval() {},
  });
  world.window = world; world.Peer = Peer;
  for (const name of ['peer.jslib', 'room.jslib']) vm.runInContext(readFileSync(new URL(name, folder), 'utf8'), world, { filename: name });
  for (const [k, v] of Object.entries(library)) if (!/__(deps|postset)$/.test(k)) world[k.replace(/^\$/, '')] = v;
  for (const [k, v] of Object.entries(library)) if (k.endsWith('__postset')) vm.runInContext(v, world);
  return { world, events, sockets, calls, Conn, get peer() { return page.peer; }, of: (ev) => events.filter((e) => e.ev === ev) };
}
const settled = () => new Promise((r) => setImmediate(r));
const nested = (n) => '['.repeat(n) + ']'.repeat(n);

test('what cannot be read is handed on as a fault without its text, also before anybody is let in', () => {
  const p = page();
  p.world.RallyPeerHost('ABCDEF', '');
  const conn = new p.Conn('stranger', 'x');
  p.peer.emit('connection', conn);
  conn.emit('open');
  for (const bad of ['{oops SECRET', 'null', '"SECRET"', '5', `{"t":"s","x":${nested(30)}}`, `{"t":"s","x":"${'y'.repeat(70000)}"}`]) conn.arrives(bad);
  const got = p.of('data');
  assert.equal(got.length, 6);
  for (const e of got) { assert.equal(e.msg, null); assert.equal(e.id, 'stranger'); assert.ok(e.bytes >= 0); }
  assert.ok(!JSON.stringify(got).includes('SECRET'));
  conn.arrives('{"t":"routes","routes":[{"a":[60.1,10.1]}]}');
  assert.equal(p.of('data').at(-1).msg.t, 'routes');
});

test('the same over the room server\'s channels', async () => {
  const p = page('https://game.example/unity/?server=ws://127.0.0.1:1/ws');
  p.world.RallyRoomConnect(1, '');
  p.sockets[0].says({ t: 'welcome' });
  p.sockets[0].says({ t: 'in', you: 'H', host: 'H', ice: { servers: [] } });
  p.sockets[0].says({ t: 'signal', from: 'G', kind: 'offer', sdp: 'x' });
  await settled();
  const dc = { label: 'ctl', readyState: 'open', bufferedAmount: 0 };
  p.calls[0].ondatachannel({ channel: dc });
  for (const data of ['{oops SECRET', `{"t":"x","y":${nested(30)}}`, '7', new ArrayBuffer(8)]) dc.onmessage({ data });
  assert.deepEqual(p.of('data').map((e) => e.msg), [null, null, null, null]);
  assert.ok(!JSON.stringify(p.of('data')).includes('SECRET'));
});

test('a peer called __proto__ is a name like any other', () => {
  const p = page();
  p.world.RallyPeerHost('ABCDEF', '');
  for (const id of ['__proto__', 'constructor']) {
    assert.equal(p.world.RallyPeerIsOpen(id, ''), 0);
    const conn = new p.Conn(id, 'x');
    p.peer.emit('connection', conn);
    conn.emit('open');
    assert.equal(p.world.RallyPeerIsOpen(id, ''), 1);
  }
  assert.equal(vm.runInContext('({}).state', p.world), undefined);
  assert.equal(p.world.RallyPeerIsOpen('somebody', ''), 0);
  p.world.RallyPeerClose();                                         // the maps made anew
  p.world.RallyPeerHost('ABCDEF', '');
  const conn = new p.Conn('__proto__', 'x');
  p.peer.emit('connection', conn); conn.emit('open');
  assert.equal(vm.runInContext('({}).state', p.world), undefined);
  assert.equal(vm.runInContext('Object.getPrototypeOf(RallyRoom.links)', p.world), null);
});

test('only connections that speak JSON are taken: the others unpack in memory before we look', () => {
  const p = page();
  p.world.RallyPeerHost('ABCDEF', '');
  const conn = new p.Conn('x', 'x', 'binary');
  p.peer.emit('connection', conn);
  assert.ok(conn.closed);
  assert.equal(p.of('connection').length, 0);
});

test('a guest answers the host\'s call only; the host answers every member\'s', async () => {
  for (const [you, from, answered] of [['G', 'X', false], ['G', 'H', true], ['H', 'X', true]]) {
    const p = page('https://game.example/unity/?server=ws://127.0.0.1:1/ws');
    p.world.RallyRoomConnect(1, '');
    const ws = p.sockets[0];
    ws.says({ t: 'welcome' });
    ws.says({ t: 'in', you, host: 'H', ice: { servers: [] } });
    ws.says({ t: 'signal', from, kind: 'offer', sdp: 'x' });
    await settled();
    assert.equal(ws.sent.some((m) => m.kind === 'answer'), answered, `${from} calls ${you}`);
    assert.equal(p.calls.length, answered ? 1 : 0);
  }
});

test('our place in a room goes to no other server, whatever the next link or server.json says', async () => {
  const home = 'wss://rooms.example.org/ws';
  for (const [address, json] of [
    ['https://game.example/unity/?server=ws://192.168.1.66/ws', null], ['https://game.example/unity/?server=wss://evil.example/ws', null],
    ['https://game.example/unity/', { v: 1, url: 'wss://evil.example/ws' }], ['https://game.example/unity/', null],
  ]) {
    const p = page(address, json);
    p.world.RallyRoomConnect(1, home);
    await settled(); await settled();
    assert.equal(p.sockets.length, 0, address);
    assert.deepEqual(p.of('server').map((e) => e.type), ['none']);   // and no question to the player either
  }
  for (const [address, json] of [['https://game.example/unity/', { v: 1, url: home }], [`https://game.example/unity/?server=${home}`, null]]) {
    const p = page(address, json);
    p.world.RallyRoomConnect(1, home);
    await settled(); await settled();
    assert.deepEqual(p.sockets.map((s) => s.url), [home]);
    p.sockets[0].says({ t: 'welcome' });
    assert.equal(p.world.RallyRoomUrl(), home);
  }
  const p = page('https://game.example/unity/?server=wss://evil.example/ws');   // a newcomer with nothing to lose is asked
  p.world.RallyRoomConnect(1, '');
  assert.deepEqual([p.of('server')[0].type, p.sockets.length], ['ask', 0]);
});
