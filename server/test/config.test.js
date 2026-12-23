// Settings, the relay plug, and how a page finds its server.
import assert from 'node:assert/strict';
import { createHmac } from 'node:crypto';
import { test } from 'node:test';
import { readConfig } from '../src/config.js';
import { makeRelay } from '../src/relay.js';
import { findServer } from './page/find-server.js';
import { HOST, startServer } from './helpers.js';

const card = (address, internal = false) => [{ address, family: 'IPv4', internal }];

test('without settings: this PC only, no relay, no files', () => {
  const c = readConfig({});
  assert.deepEqual([c.host, c.url, c.gameDir, c.dataDir, c.relay.kind, c.saveFile], ['127.0.0.1', 'http://127.0.0.1:8790', null, null, 'none', null]);
});

test('--lan takes the LAN address, and asks when it is not clear which', () => {
  const lan = (cards, env = {}) => readConfig({ GAME_DIR: new URL('./page', import.meta.url).pathname, ...env }, { lan: true, cards });
  const c = lan({ lo: card('127.0.0.1', true), docker0: card('172.17.0.1'), wlan0: card('192.168.2.33') });
  assert.deepEqual([c.host, c.url, [...c.origins], c.anyLocalOrigin], ['192.168.2.33', 'http://192.168.2.33:8790', ['http://192.168.2.33:8790'], false]);
  assert.throws(() => lan({ eth0: card('10.0.0.2'), wlan0: card('192.168.2.33') }), /10\.0\.0\.2, 192\.168\.2\.33.*HOST/);
  assert.throws(() => lan({ lo: card('127.0.0.1', true) }), /no LAN address/);
  assert.throws(() => lan({ wlan0: card('192.168.2.33') }, { HOST: '127.0.0.1' }), /--lan/);
});

test('behind a front only the named pages may connect', () => {
  const c = readConfig({ PUBLIC_URL: 'https://rooms.example.org/', ALLOWED_ORIGINS: 'https://pages.example.org, https://b.example.org', TRUSTED_FRONT: '127.0.0.1,172.16.0.0/12' });
  assert.deepEqual([...c.origins], ['https://rooms.example.org', 'https://pages.example.org', 'https://b.example.org']);
  assert.equal(c.anyLocalOrigin, false);
  assert.ok(c.front.check('172.17.0.5') && !c.front.check('192.168.0.1'));
});

test('everything that is wrong is said at once, in plain words, without showing secrets', () => {
  assert.throws(() => readConfig({
    PORT: '99999', PUBLIC_URL: 'rooms.example.org/x', TRUSTED_FRONT: 'caddy', GAME_DIR: '/nowhere', RELAY: 'coturn', RELAY_SECRET: 'short', SERVER_MARK: 'A!', MAX_PLAYERS: '9', STUN_URLS: 'http://x', SAVE_FILE: '/nowhere/rooms.json',
  }), (e) => {
    for (const name of ['PORT', 'PUBLIC_URL', 'TRUSTED_FRONT', 'GAME_DIR', 'RELAY_URLS', 'RELAY_SECRET', 'SERVER_MARK', 'MAX_PLAYERS', 'STUN_URLS', 'SAVE_FILE']) assert.ok(e.message.includes(name), name);
    assert.equal(e.message.includes('short'), false);
    return true;
  });
  assert.throws(() => readConfig({ HOST: '0.0.0.0' }), /PUBLIC_URL/);
});

test('relay kinds: none, static, and coturn passwords that end after two hours', async () => {
  const relay = (env) => makeRelay(readConfig(env).relay).iceServers('member', 1_000_000);
  assert.deepEqual(relay({ STUN_URLS: 'stun:s.example.org' }), { servers: [{ urls: ['stun:s.example.org'] }], renewMs: null });
  const turn = { RELAY_URLS: 'turn:t.example.org:3478' };
  assert.deepEqual(relay({ ...turn, RELAY: 'static', RELAY_USERNAME: 'u', RELAY_CREDENTIAL: 'p' }).servers, [{ urls: ['turn:t.example.org:3478'], username: 'u', credential: 'p' }]);
  const secret = 'a-long-enough-secret', coturn = relay({ ...turn, RELAY: 'coturn', RELAY_SECRET: secret });
  assert.deepEqual(coturn, { servers: [{ urls: ['turn:t.example.org:3478'], username: '8200:member', credential: createHmac('sha1', secret).update('8200:member').digest('base64') }], renewMs: 3_600_000 });

  const server = await startServer(8246, { ...turn, RELAY: 'coturn', RELAY_SECRET: secret });
  const host = await server.player(), room = await host.ask(HOST, 'in');
  assert.match(room.ice.servers[0].username, new RegExp(`:${room.you}$`));
  server.pass(5000);
  assert.notEqual((await host.ask({ t: 'ice' }, 'ice')).ice.servers[0].username, room.ice.servers[0].username);
  await server.stop();
});

test('a link may name a private server; any other only after the player says yes', async () => {
  const page = 'https://pages.example.org/game/';
  const find = async (query, { json = null, yes = false } = {}) => {
    const asked = [];
    const url = await findServer(page + query, { fetchJson: async () => { if (!json) throw new Error('404'); return json; }, askPlayer: async (host) => { asked.push(host); return yes; } });
    return [url, asked];
  };
  assert.deepEqual(await find(''), [null, []]);   // no server.json: today's way
  assert.deepEqual(await find('', { json: { v: 1, url: 'wss://rooms.example.org/ws' } }), ['wss://rooms.example.org/ws', []]);
  assert.deepEqual(await find('', { json: { v: 1, url: '/ws' } }), ['wss://pages.example.org/ws', []]);
  assert.deepEqual(await find('', { json: { v: 2, url: '/ws' } }), [null, []]);
  for (const mine of ['ws://localhost:8790/ws', 'ws://127.0.0.1:8790/ws', 'ws://192.168.2.33:8790/ws', 'ws://10.1.2.3/ws', 'ws://172.31.0.1/ws']) assert.deepEqual(await find(`?server=${mine}`), [mine, []]);
  for (const other of ['evil.example', '172.32.0.1', '192.168.1.1.evil.example', 'localhost.evil.example', '10.evil.example', '8.8.8.8']) {
    assert.deepEqual(await find(`?server=wss://${other}/ws`), [null, [other]], other);
    assert.deepEqual(await find(`?server=wss://${other}/ws`, { yes: true }), [`wss://${other}/ws`, [other]]);
  }
  assert.deepEqual(await find('?server=wss://localhost@evil.example/ws', { yes: true }), [null, []]);   // a name made to be misread
  assert.deepEqual(await find('?server=javascript:alert(1)', { yes: true }), [null, []]);
});
