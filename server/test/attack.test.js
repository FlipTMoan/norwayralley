// What friends do not do (plan §8): every one of these must be refused, and the others must not notice.
import assert from 'node:assert/strict';
import { randomBytes } from 'node:crypto';
import http from 'node:http';
import { after, before, test } from 'node:test';
import { GUEST, HOST, Player, roomOfTwo, startServer } from './helpers.js';

const PORT = 8243, MINUTE = 60_000;
let server;
before(async () => { server = await startServer(PORT, { TRUSTED_FRONT: '127.0.9.9' }); });
after(() => server.stop());

test('10,000 code guesses: ten are looked at, then ever longer waits; other addresses are not held up', async () => {
  const host = await server.player({ address: '127.1.0.1' });
  const { code, ticket } = await host.ask(HOST, 'in');
  const answers = {};
  let sent = 0, connections = 0;
  while (sent < 10_000) {   // over real connections: a new one each time the server hangs up
    const p = new Player(PORT, { address: '127.1.0.2' });
    connections++;
    try { await p.open; } catch (e) { answers[e.message] = (answers[e.message] ?? 0) + 1; sent += 100; continue; }
    for (let i = 0; i < 100; i++, sent++) p.send({ t: 'knock', code: randomBytes(4).toString('hex').slice(0, 6), ...GUEST });
    await p.settled().catch(() => {});
    for (const m of p.inbox) if (m.t === 'no') answers[m.why] = (answers[m.why] ?? 0) + 1;
    p.ws.terminate();
  }
  assert.equal(answers['no-room'], 10, JSON.stringify(answers));
  assert.equal(answers.in, undefined);
  assert.ok(answers.wait > 1000 && answers[429] > 0, JSON.stringify(answers));

  server.pass(30_000);   // connections are allowed again, codes are not yet: even the right one is not looked at
  const guesser = await server.player({ address: '127.1.0.2' });
  await guesser.refused({ t: 'knock', code, ...GUEST }, 'wait');
  await guesser.ask({ t: 'join', ticket, ...GUEST }, 'in');   // a real link still works from that household
  const friend = await server.player({ address: '127.1.0.3' });
  await friend.ask({ t: 'knock', code, ...GUEST }, 'waiting');
});

test('guessing for a whole day from one address gets about 300 codes looked at, of a billion', async () => {
  let looked = 0;
  for (let s = 0; s < 86_400; s += 5) {
    if (server.app.addresses.tryCode('192.0.2.1') === 0) looked++;
    server.pass(5000);
  }
  assert.ok(looked >= 10 && looked < 400, String(looked));
});

test('made up, renewed, expired and foreign tickets', async () => {
  const { host, room } = await roomOfTwo(server, '127.1.1.2');
  const p = await server.player({ address: '127.1.1.3' });
  const join = (ticket) => ({ t: 'join', ticket, ...GUEST });
  await p.refused(join(`a.${randomBytes(16).toString('base64url')}`), 'no-ticket');
  await p.refused(join(`b.${room.ticket.slice(2)}`), 'no-ticket');   // of another server
  const { ticket } = await host.ask({ t: 'link' }, 'link');
  await p.refused(join(room.ticket), 'no-ticket');
  const keepUp = async (ms) => { for (let i = 0; i < ms; i += MINUTE) { server.pass(MINUTE); await host.settled(); await p.settled().catch(() => {}); } };
  await p.ask({ t: 'peek', ticket }, 'card');
  await keepUp(24 * 60 * MINUTE);
  const late = await server.player({ address: '127.1.1.4' });
  await late.refused(join(ticket), 'no-ticket');
  await late.ask(join((await host.ask({ t: 'link' }, 'link')).ticket), 'in');
});

test('a removed guest does not come back: not by place, old link, new link or code', async () => {
  const { host, room, guest, place } = await roomOfTwo(server, '127.1.2.2');
  await host.refused({ t: 'remove', id: room.you }, 'no-member');
  host.send({ t: 'remove', id: place.you });
  assert.equal((await guest.next('closed')).why, 'removed');
  assert.deepEqual(await host.next('left'), { t: 'left', id: place.you, why: 'removed' });
  const { ticket } = await host.next('link');
  await guest.refused({ t: 'signal', to: room.you, kind: 'offer', sdp: 'x' }, 'not-in-room');
  await guest.refused({ t: 'back', room: room.room, id: place.you, secret: place.secret }, 'no-place');
  await guest.refused({ t: 'join', ticket: room.ticket, ...GUEST }, 'no-ticket');
  await guest.refused({ t: 'join', ticket, ...GUEST }, 'removed');
  await guest.refused({ t: 'knock', code: room.code, ...GUEST }, 'removed');
  server.pass(5 * MINUTE);
  const again = await server.player({ address: '127.1.2.2' });
  await again.refused({ t: 'knock', code: room.code, ...GUEST }, 'removed');
  const elsewhere = await server.player({ address: '127.1.2.3' });   // from another address only the host's yes helps
  await elsewhere.refused({ t: 'join', ticket: room.ticket, ...GUEST }, 'no-ticket');
  await elsewhere.ask({ t: 'knock', code: room.code, ...GUEST }, 'waiting');
});

test('clearing the place of a friend whose browser hung does not shut the friend out', async () => {
  const { host, guest, place } = await roomOfTwo(server, '127.1.2.9');
  guest.ws.terminate();
  await host.next('away');
  host.send({ t: 'remove', id: place.you, ban: false });
  const { ticket } = await host.next('link');
  const again = await server.player({ address: '127.1.2.9' });
  await again.ask({ t: 'join', ticket, ...GUEST }, 'in');
});

test('nobody speaks for another: sender, host rights, other rooms, people still at the door', async () => {
  const { host, room, guest, place } = await roomOfTwo(server, '127.1.3.2');
  guest.send({ t: 'signal', to: room.you, from: room.you, kind: 'offer', sdp: 'v=0' });
  assert.equal((await host.next('signal')).from, place.you);
  for (const t of [{ t: 'set', locked: true }, { t: 'link' }, { t: 'remove', id: room.you }, { t: 'answer', knock: 'x', yes: true }]) await guest.refused(t, 'not-host');
  const other = await roomOfTwo(server, '127.1.3.3');
  await other.guest.refused({ t: 'signal', to: room.you, kind: 'offer', sdp: 'v=0' }, 'no-member');
  await other.host.refused({ t: 'remove', id: place.you }, 'no-member');
  const p = await server.player({ address: '127.1.3.4' });
  await p.refused({ t: 'signal', to: room.you, kind: 'offer', sdp: 'v=0' }, 'not-in-room');
  await p.refused({ t: 'ice' }, 'not-in-room');   // no relay password without a room
  await p.ask({ t: 'knock', code: room.code, ...GUEST }, 'waiting');
  await p.refused({ t: 'signal', to: room.you, kind: 'offer', sdp: 'v=0' }, 'not-in-room');
  await p.refused({ t: 'ice' }, 'not-in-room');
  await p.refused({ t: 'join', ticket: room.ticket, ...GUEST }, 'already-in');
  await p.refused({ t: 'back', room: room.room, id: place.you, secret: 'x' }, 'already-in');
  assert.equal((await host.settled()).some((m) => m.t === 'signal'), false);
});

test('garbage: three strikes and out, too big is out at once, the server stays up', async () => {
  const bad = ['', 'x', '[]', 'null', '1', '{}', '{"t":"nope"}', '{"t":"constructor"}', '{"t":"__proto__"}', '{"t":["join"]}', Buffer.from([1, 2, 3]),
    '['.repeat(8000), { ...HOST, name: 'a b' }, { ...HOST, name: '<b>' }, { ...HOST, name: 'A'.repeat(17) }, { ...HOST, name: '' }, { ...HOST, car: '../x' },
    { ...HOST, stage: 'x'.repeat(81) }, { ...HOST, stage: 'a\nb' }, { ...HOST, stage: '\u202eabc' }, { ...HOST, ask: 1 }, { t: 'join', ticket: { $ne: 1 }, ...GUEST },
    { t: 'signal', to: 'x', kind: 'state', sdp: 'x' }, { t: 'back', room: 'a', id: '__proto__' }];
  for (let i = 0; i < bad.length; i += 3) {
    const p = await server.player({ address: `127.1.4.${i + 1}` });
    for (const b of bad.slice(i, i + 3)) p.send(b);
    assert.equal(await p.closed, 4003, JSON.stringify(bad.slice(i, i + 3)));
    assert.equal(p.inbox.filter((m) => m.why === 'bad-message').length, 2);
  }
  const big = await server.player({ address: '127.1.4.100' });
  big.send({ ...HOST, stage: 'x'.repeat(9000) });
  assert.equal(await big.closed, 1009);
  const early = await server.player({ address: '127.1.4.101', hello: false });
  await early.refused(HOST, 'hello-first');
});

test('random messages of the right types never break the server', async () => {
  const types = ['hello', 'create', 'peek', 'join', 'knock', 'back', 'answer', 'set', 'link', 'remove', 'signal', 'ice', 'leave'];
  const values = [undefined, null, true, false, 0, -1, 1e99, '', 'a', '__proto__', 'x'.repeat(5000), [], {}, { t: 1 }];
  const any = (list) => list[Math.floor(Math.random() * list.length)];
  for (let n = 0; n < 60; n++) {
    const p = await server.player({ address: `127.1.5.${n + 1}` });
    if (n % 2) p.send(HOST);
    for (let i = 0; i < 20 && p.ws.readyState === 1; i++) {
      const m = { t: any(types) };
      for (const f of ['v', 'game', 'ticket', 'name', 'car', 'stage', 'code', 'room', 'id', 'secret', 'knock', 'yes', 'locked', 'ask', 'to', 'kind', 'sdp', 'candidate']) m[f] = any(values);
      p.send(m);
    }
    await p.settled().catch(() => {});
    p.ws.terminate();
  }
  assert.deepEqual(server.lines.filter((l) => l.startsWith('error')), []);
  assert.equal((await fetch(`${server.url}/health`)).status, 200);
});

const CUT = [4008, 1006];   // 1006: still writing when the server had hung up, so its reason was not read
test('a flood is cut off, and the room does not notice', async () => {
  const { host, room, guest } = await roomOfTwo(server, '127.1.6.2');
  for (let i = 0; i < 5000; i++) guest.send({ t: 'signal', to: room.you, kind: 'candidate', candidate: 'x'.repeat(100) });
  assert.ok(CUT.includes(await guest.closed));
  await host.next('away');
  assert.ok((await host.settled()).filter((m) => m.t === 'signal').length <= 120);
  const pinger = await server.player({ address: '127.1.6.3' });
  for (let i = 0; i < 500; i++) pinger.ws.ping();
  assert.ok(CUT.includes(await pinger.closed));
});

test('caps: connections and rooms per address, rooms in all', async () => {
  const mine = [];
  for (let i = 0; i < 20; i++) mine.push(await server.player({ address: '127.1.7.2' }));
  await assert.rejects(server.player({ address: '127.1.7.2' }), /429/);
  for (let i = 0; i < 5; i++) await mine[i].ask(HOST, 'in');
  await mine[5].refused(HOST, 'busy');
  mine[0].send({ t: 'leave' });
  await mine[0].settled();
  await mine[0].refused(HOST, 'busy');   // nor by opening and closing them

  const small = await startServer(8244, { MAX_ROOMS: '1', MAX_CONNECTIONS: '2' });
  const a = await small.player(), b = await small.player({ address: '127.0.0.2' });
  await a.ask(HOST, 'in');
  await b.refused(HOST, 'busy');
  await assert.rejects(small.player({ address: '127.0.0.3' }), /503/);
  await small.stop();
});

test('other web pages may not connect', async () => {
  for (const origin of ['https://evil.example', 'http://localhost.evil.example', 'null', 'http://192.168.1.5:8000', '']) {
    await assert.rejects(server.player({ address: '127.1.8.2', origin }), /403/, origin);
  }
});

test('X-Forwarded-For counts only from the front we were told about', async () => {
  const ask = async (address, forwarded, code = 'AAAAAA') => {
    const p = await server.player({ address, headers: forwarded ? { 'X-Forwarded-For': forwarded } : {} });
    const answer = await p.ask({ t: 'knock', code, ...GUEST }, 'no');
    p.ws.terminate();
    return answer.why;
  };
  for (let i = 0; i < 10; i++) assert.equal(await ask('127.1.9.2', `203.0.113.${i}`), 'no-room');   // made up: still one address
  assert.equal(await ask('127.1.9.2', '203.0.113.99'), 'wait');
  for (let i = 0; i < 10; i++) assert.equal(await ask('127.0.9.9', `198.51.100.${i}, 203.0.113.7`), 'no-room');   // the front's own entry is the last
  assert.equal(await ask('127.0.9.9', '198.51.100.77, 203.0.113.7'), 'wait');
  assert.equal(await ask('127.0.9.9', '203.0.113.8'), 'no-room');
  for (let i = 0; i < 10; i++) await ask('127.0.9.9', `2001:db8:1:2:${i}::1`);
  assert.equal(await ask('127.0.9.9', '2001:db8:1:2:ffff::9'), 'wait');   // one household = one /64
  assert.equal(await ask('127.0.9.9', '2001:db8:1:3::1'), 'no-room');
});

test('the log and /health hold no address, name, code, ticket or secret', async () => {
  const { host, room, place } = await roomOfTwo(server, '127.1.10.2');
  host.send({ t: 'leave' });
  await host.settled();
  const health = await (await fetch(`${server.url}/health`)).text();
  const all = server.lines.join('\n') + health;
  assert.ok(server.lines.length > 5);
  for (const secret of ['127.', 'ELG', 'BJØRN', room.code, room.ticket, room.secret, place.secret, room.room, HOST.stage]) assert.equal(all.includes(secret), false, secret);
});

test('only GET, only the known addresses', async () => {
  assert.equal((await fetch(`${server.url}/health`, { method: 'POST', body: 'x' })).status, 405);
  for (const p of ['/', '/ws', '/unity/', '/data/manifest.json', '/__proto__/x', '/constructor/x', '/%', '/server.json']) assert.equal((await fetch(server.url + p)).status, 404, p);
  const status = await new Promise((resolve) => http.get({ port: PORT, path: '/other', headers: { Connection: 'Upgrade', Upgrade: 'websocket' } }, (r) => resolve(r.statusCode)));
  assert.equal(status, 404);
});
