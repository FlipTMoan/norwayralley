// What friends do: open a room, come in by link or by knocking, shake hands, get lost and come back.
import assert from 'node:assert/strict';
import { mkdtempSync, readFileSync, rmSync, statSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import path from 'node:path';
import { after, before, test } from 'node:test';
import { GUEST, HOST, roomOfTwo, startServer, TICKET } from './helpers.js';

const PORT = 8241, MINUTE = 60_000;
let server;
before(async () => { server = await startServer(PORT); });
after(() => server.stop());

test('a room has a 6 character code and a link ticket of 128 bits', async () => {
  const host = await server.player();
  assert.deepEqual(await host.next('welcome'), { t: 'welcome', v: 1, maxPlayers: 8, awayMs: 10 * MINUTE });
  const room = await host.ask(HOST, 'in');
  assert.match(room.code, /^[A-HJ-NP-Z2-9]{6}$/);
  assert.match(room.ticket, TICKET);
  assert.equal(room.ticketMs, 24 * 60 * MINUTE);
  assert.equal(room.host, room.you);
  assert.deepEqual(room.members, [{ id: room.you, name: 'ELG-42', car: 'porsche', slot: 0, by: 'host', away: false }]);
  assert.deepEqual(room.ice, { servers: [], renewMs: null });
});

test('the invite card tells who asks before anything connects, and the link leads straight in', async () => {
  const { host, room, guest, place } = await roomOfTwo(server);
  const third = await server.player();
  assert.deepEqual(await third.ask({ t: 'peek', ticket: room.ticket }, 'card'),
    { t: 'card', host: 'ELG-42', hostAway: false, stage: HOST.stage, players: 2, max: 8, locked: false, ask: false });
  assert.deepEqual(await host.settled(), [{ t: 'welcome', v: 1, maxPlayers: 8, awayMs: 10 * MINUTE }]);   // the host heard nothing of the look

  assert.equal(place.code, undefined);
  assert.equal(place.ticket, undefined);
  const third2 = await third.ask({ t: 'join', ticket: room.ticket, name: 'REV-3', car: 'mv6' }, 'in');
  assert.deepEqual(third2.members.map((m) => [m.name, m.slot, m.by]), [['ELG-42', 0, 'host'], ['BJØRN-17', 1, 'link'], ['REV-3', 2, 'link']]);
  for (const p of [host, guest]) assert.equal((await p.next('came')).member.id, third2.you);
});

test('with the code you knock, and the host says yes or no', async () => {
  const host = await server.player();
  const { code } = await host.ask(HOST, 'in');
  const guest = await server.player();
  assert.equal((await guest.ask({ t: 'knock', code: ` ${code.toLowerCase().slice(0, 3)}-${code.slice(3)} `, ...GUEST }, 'waiting')).hostAway, false);
  const knock = await host.next('knock');
  assert.deepEqual([knock.name, knock.car, knock.by], ['BJØRN-17', 'volvo240', 'code']);
  assert.equal(guest.inbox.some((m) => m.t === 'in'), false);
  host.send({ t: 'answer', knock: knock.knock, yes: true });
  assert.equal((await guest.next('in')).members.length, 2);

  const other = await server.player();
  await other.ask({ t: 'knock', code, ...GUEST }, 'waiting');
  host.send({ t: 'answer', knock: (await host.next('knock')).knock, yes: false });
  assert.equal((await other.next('no')).why, 'refused');
  assert.ok((await other.refused({ t: 'knock', code, ...GUEST }, 'wait')).retryMs <= MINUTE);   // no pestering
  server.pass(MINUTE);
  await other.ask({ t: 'knock', code, ...GUEST }, 'waiting');
  other.send({ t: 'leave' });   // had enough of waiting
  assert.equal((await host.next('knock-gone')).knock, (await host.next('knock')).knock);
});

test('a knock nobody answers ends after two minutes', async () => {
  const host = await server.player();
  const { code } = await host.ask(HOST, 'in');
  const guest = await server.player();
  await guest.ask({ t: 'knock', code, ...GUEST }, 'waiting');
  server.pass(2 * MINUTE);
  assert.equal((await guest.next('no')).why, 'no-answer');
  await host.next('knock-gone');
});

test('ALWAYS ASK makes the link knock too, LOCK keeps everybody out, a new link replaces the old one', async () => {
  const { host, room, guest } = await roomOfTwo(server);
  host.send({ t: 'set', ask: true, stage: 'E16 Voss' });
  assert.deepEqual(await guest.next('room'), { t: 'room', locked: false, ask: true, stage: 'E16 Voss' });
  const third = await server.player();
  await third.ask({ t: 'join', ticket: room.ticket, ...GUEST }, 'waiting');
  const knock = await host.next('knock');
  assert.equal(knock.by, 'link');
  host.send({ t: 'answer', knock: knock.knock, yes: true });
  await third.next('in');

  host.send({ t: 'set', locked: true });
  const fourth = await server.player();
  await fourth.refused({ t: 'join', ticket: room.ticket, ...GUEST }, 'locked');
  await fourth.refused({ t: 'knock', code: room.code, ...GUEST }, 'locked');
  host.send({ t: 'set', locked: false, ask: false });
  const { ticket } = await host.ask({ t: 'link' }, 'link');
  await fourth.refused({ t: 'join', ticket: room.ticket, ...GUEST }, 'no-ticket');
  await fourth.ask({ t: 'join', ticket, ...GUEST }, 'in');
});

test('eight players, not nine; a place that is left is free again', async () => {
  const host = await server.player();
  const { ticket } = await host.ask(HOST, 'in');
  const guests = [];
  for (let i = 1; i <= 7; i++) {
    const g = await server.player();
    assert.equal((await g.ask({ t: 'join', ticket, name: `G-${i}`, car: 'baja' }, 'in')).members.at(-1).slot, i);
    guests.push(g);
  }
  const ninth = await server.player();
  await ninth.refused({ t: 'join', ticket, ...GUEST }, 'full');
  guests[2].send({ t: 'leave' });
  assert.equal((await host.next('left')).why, 'left');
  assert.equal((await ninth.ask({ t: 'join', ticket, ...GUEST }, 'in')).members.at(-1).slot, 3);
});

test('the handshake is passed on between members, and only what a handshake needs', async () => {
  const { host, room, guest, place } = await roomOfTwo(server);
  guest.send({ t: 'signal', to: room.you, kind: 'offer', sdp: 'v=0', x: 'extra' });
  assert.deepEqual(await host.next('signal'), { t: 'signal', from: place.you, kind: 'offer', sdp: 'v=0' });
  host.send({ t: 'signal', to: place.you, kind: 'candidate', candidate: 'candidate:1', mid: '0', line: 0 });
  assert.deepEqual(await guest.next('signal'), { t: 'signal', from: room.you, kind: 'candidate', candidate: 'candidate:1', mid: '0', line: 0 });
});

test('the host goes away to send the link and comes back within ten minutes', async () => {
  const { host, room, guest, place } = await roomOfTwo(server);
  host.ws.terminate();
  assert.deepEqual(await guest.next('away'), { t: 'away', id: room.you });
  const third = await server.player();
  assert.equal((await third.ask({ t: 'knock', code: room.code, ...GUEST }, 'waiting')).hostAway, true);
  server.pass(MINUTE);
  await guest.refused({ t: 'signal', to: room.you, kind: 'offer', sdp: 'v=0' }, 'away');

  const again = await server.player();
  const back = await again.ask({ t: 'back', room: room.room, id: room.you, secret: room.secret }, 'in');
  assert.deepEqual([back.host, back.code, back.secret, back.members.length], [room.you, room.code, undefined, 2]);
  assert.equal((await guest.next('here')).id, room.you);
  again.send({ t: 'answer', knock: (await again.next('knock')).knock, yes: true });   // who knocked meanwhile
  await third.next('in');

  again.ws.terminate();
  await guest.next('away');
  server.pass(10 * MINUTE);
  assert.equal((await guest.next('closed')).why, 'host-gone');
  const late = await server.player();
  await late.refused({ t: 'back', room: room.room, id: room.you, secret: room.secret }, 'no-place');
  await late.refused({ t: 'peek', ticket: room.ticket }, 'no-ticket');
  assert.equal(place.host, room.you);
});

test('a guest who is lost keeps the place; coming back replaces a connection that is only half dead', async () => {
  const { host, room, guest, place } = await roomOfTwo(server);
  const again = await server.player();   // now on mobile data
  await again.ask({ t: 'back', room: room.room, id: place.you, secret: place.secret }, 'in');
  assert.equal((await guest.next('closed')).why, 'elsewhere');
  guest.ws.terminate();
  await guest.closed;
  assert.equal((await host.settled()).some((m) => m.t === 'away'), false);
  again.ws.terminate();
  await host.next('away');
  server.pass(10 * MINUTE);
  assert.deepEqual(await host.next('left'), { t: 'left', id: place.you, why: 'gone' });
});

test('the host leaving ends the room for everybody; empty rooms end after ten minutes', async () => {
  const { host, guest } = await roomOfTwo(server);
  const before = server.app.rooms.size;
  host.send({ t: 'leave' });
  assert.equal((await guest.next('closed')).why, 'host-left');
  assert.equal(server.app.rooms.size, before - 1);
  await guest.ask(HOST, 'in');   // the same connection may open or join another
  guest.ws.terminate();
  await guest.closed;
  server.pass(9 * MINUTE);
  assert.equal(server.app.rooms.size > 0, true);
  server.pass(MINUTE);
  assert.equal([...server.app.rooms.byId.values()].some((r) => [...r.members.values()].every((m) => !m.conn)), false);
});

test('old clients are told to reload, different game versions are not mixed', async () => {
  const old = await server.player({ hello: false });
  assert.deepEqual(await old.ask({ t: 'hello', v: 0, game: 1 }, 'reload'), { t: 'reload', old: 'game' });
  assert.equal(await old.closed, 4001);
  const newer = await server.player({ hello: false });
  assert.deepEqual(await newer.ask({ t: 'hello', v: 2, game: 1 }, 'reload'), { t: 'reload', old: 'server' });

  const host = await server.player();
  const { ticket } = await host.ask(HOST, 'in');
  const guest = await server.player({ game: 6 });
  assert.deepEqual(await guest.refused({ t: 'join', ticket, ...GUEST }, 'other-version'), { t: 'no', to: 'join', why: 'other-version', host: 7, you: 6 });
});

test('connections that do nothing are closed', async () => {
  const silent = await server.player({ hello: false });
  const { host } = await roomOfTwo(server);
  const idle = await server.player();
  await idle.next('welcome');
  server.pass(11_000);
  assert.equal(await silent.closed, 4009);
  for (let i = 0; i < 11; i++) { server.pass(59_000); await Promise.all([host.settled(), idle.settled().catch(() => {})]); }   // both still answer pings
  assert.equal(await idle.closed, 4009);
  assert.equal(host.ws.readyState, 1);
});

test('a clean stop says "back in a moment" and the rooms are there again after it', async () => {
  const dir = mkdtempSync(path.join(tmpdir(), 'rooms-')), SAVE_FILE = path.join(dir, 'rooms.json');
  try {
    const first = await startServer(8242, { SAVE_FILE });
    const { host, room, guest, place } = await roomOfTwo(first);
    const stopped = first.app.stop();
    const bye = await guest.next('bye');
    assert.ok(bye.kept && bye.retryMs >= 2000);
    assert.equal(await host.closed, 1012);
    await stopped;
    const saved = readFileSync(SAVE_FILE, 'utf8');
    for (const secret of [room.secret, room.ticket, place.secret, '127.']) assert.equal(saved.includes(secret), false);
    assert.equal(statSync(SAVE_FILE).mode & 0o777, 0o600);

    const second = await startServer(8242, { SAVE_FILE });
    const again = await second.player();
    assert.equal((await again.ask({ t: 'back', room: room.room, id: place.you, secret: place.secret }, 'in')).members.length, 2);
    const late = await second.player();
    await late.ask({ t: 'join', ticket: room.ticket, ...GUEST }, 'in');
    await second.stop();
    writeFileSync(SAVE_FILE, '{broken');
    const third = await startServer(8242, { SAVE_FILE });
    assert.equal(third.app.rooms.size, 0);
    await third.stop();
  } finally { rmSync(dir, { recursive: true }); }
});
