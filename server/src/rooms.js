// The rooms: who is in, who may come in, and passing the WebRTC handshake on between those who are in. No sockets and no clock of
// its own: a player's connection is `conn` ({ address, game, send(message), room, member, knock }), the time comes from now().
import { createHash, randomBytes, randomInt, timingSafeEqual } from 'node:crypto';

const CODE_CHARS = 'ABCDEFGHJKLMNPQRSTUVWXYZ23456789';   // RoomCodes.CodeChars: no 0/O/1/I
const CODE_LENGTH = 6;
const KNOCK_MS = 120_000;        // the host has this long to answer
const REFUSED_MS = 60_000;       // after a NO, this long before the same address may knock at that room again
const MOST_KNOCKS = 5;           // waiting at one room
const ROOMS_PER_ADDRESS = 5;

const token = () => randomBytes(16).toString('base64url');   // 128 random bits
const hash = (secret) => createHash('sha256').update(secret).digest('base64url');
const same = (a, b) => timingSafeEqual(Buffer.from(a), Buffer.from(b));
const makeCode = () => Array.from({ length: CODE_LENGTH }, () => CODE_CHARS[randomInt(CODE_CHARS.length)]).join('');

export class Rooms {
  constructor({ config, relay, addresses, now, log }) {
    Object.assign(this, { config, relay, addresses, now, log });
    this.byId = new Map();
    this.byCode = new Map();
    this.byTicket = new Map();   // hash of the ticket -> room; the ticket itself is not kept
    this.opened = 0;
  }

  get size() { return this.byId.size; }
  get players() { let n = 0; for (const room of this.byId.values()) n += room.members.size; return n; }

  /** One checked message from a player who has said hello. */
  handle(conn, msg) {
    if (MEMBER_ONLY.has(msg.t) && !conn.room) return no(conn, msg.t, 'not-in-room');
    if (HOST_ONLY.has(msg.t) && conn.room.host !== conn.member.id) return no(conn, msg.t, 'not-host');
    if (OUTSIDE_ONLY.has(msg.t) && (conn.room || conn.knock)) return no(conn, msg.t, 'already-in');
    this[msg.t](conn, msg);
  }

  // ---- coming in ----------------------------------------------------------------------------------------------------------

  create(conn, { name, car, stage, ask = false }) {
    const from = this.addresses.get(conn.address);
    if (this.size >= this.config.maxRooms || from.rooms >= ROOMS_PER_ADDRESS || !from.creates.take(this.now())) return no(conn, 'create', 'busy');
    let code;
    do code = makeCode(); while (this.byCode.has(code));
    const room = {
      id: `${this.config.mark}-${randomBytes(9).toString('base64url')}`, number: ++this.opened, code, game: conn.game, stage, ask, locked: false,
      ticketHash: null, ticketUntil: 0, host: null, members: new Map(), knocks: new Map(), shut: new Map(), from: conn.address,
    };
    from.rooms++;
    this.add(room);
    const ticket = this.newTicket(room);
    this.log(`room ${room.number} opened (${this.size} open)`);
    this.admit(room, conn, { name, car, by: 'host' }, { code, ...ticket });
  }

  peek(conn, { ticket }) {
    const room = this.byTicket.get(hash(ticket));
    if (!this.ticketIsGood(room)) return this.wrongSecret(conn, 'peek', 'no-ticket');
    const host = room.members.get(room.host);
    conn.send({ t: 'card', host: host.name, hostAway: !host.conn, stage: room.stage, players: room.members.size, max: this.config.maxPlayers, locked: room.locked, ask: room.ask });
  }

  join(conn, { ticket, name, car }) {
    const room = this.byTicket.get(hash(ticket));
    if (!this.ticketIsGood(room)) return this.wrongSecret(conn, 'join', 'no-ticket');
    const why = this.whyNot(room, conn);
    if (why) return no(conn, 'join', ...why);
    if (room.ask) this.wait(room, conn, { name, car, by: 'link' }); else this.admit(room, conn, { name, car, by: 'link' });
  }

  knock(conn, { code, name, car }) {
    const wait = this.addresses.tryCode(conn.address);   // before looking: a waiting address learns nothing
    if (wait) return no(conn, 'knock', 'wait', { retryMs: wait });
    const room = this.byCode.get(code.toUpperCase().replace(/[^A-Z0-9]/g, ''));
    if (!room) return no(conn, 'knock', 'no-room');
    const why = this.whyNot(room, conn);
    if (why) return no(conn, 'knock', ...why);
    this.wait(room, conn, { name, car, by: 'code' });
  }

  /** The same player again after a lost connection or a reload: the secret from `in` is the proof. */
  back(conn, { room: roomId, id, secret }) {
    const room = this.byId.get(roomId), member = room?.members.get(id);
    if (!member || !same(member.secretHash, hash(secret))) return this.wrongSecret(conn, 'back', 'no-place');
    if (member.conn) {   // the old connection may not have noticed yet that it is dead
      const old = member.conn;
      old.room = old.member = null;
      old.send({ t: 'closed', why: 'elsewhere' });
    }
    Object.assign(member, { conn, awayAt: null });
    Object.assign(conn, { room, member });
    conn.send(this.welcome(room, member));
    this.toOthers(room, member, { t: 'here', id });
    if (id === room.host) for (const k of room.knocks.values()) conn.send(knockCard(k));
  }

  whyNot(room, conn) {
    const shut = room.shut.get(conn.address);
    if (shut === Infinity) return ['removed'];
    if (shut > this.now()) return ['wait', { retryMs: shut - this.now() }];
    if (room.game !== conn.game) return ['other-version', { host: room.game, you: conn.game }];
    if (room.locked) return ['locked'];
    if (room.members.size >= this.config.maxPlayers) return ['full'];
    return null;
  }

  wait(room, conn, who) {
    if (room.knocks.size >= MOST_KNOCKS) return no(conn, 'knock', 'busy');
    const k = { id: token(), conn, who, until: this.now() + KNOCK_MS };
    room.knocks.set(k.id, k);
    conn.knock = { room, id: k.id };
    const host = room.members.get(room.host).conn;
    conn.send({ t: 'waiting', hostAway: !host });
    host?.send(knockCard(k));
  }

  answer(conn, { knock, yes }) {
    const { room } = conn, k = room.knocks.get(knock);
    if (!k) return no(conn, 'answer', 'no-knock');
    this.endKnock(room, k);
    if (!yes) { room.shut.set(k.conn.address, this.now() + REFUSED_MS); return no(k.conn, 'knock', 'refused'); }
    if (room.members.size >= this.config.maxPlayers) { no(k.conn, 'knock', 'full'); return no(conn, 'answer', 'full'); }
    this.admit(room, k.conn, k.who);
  }

  endKnock(room, k) { room.knocks.delete(k.id); k.conn.knock = null; }

  admit(room, conn, who, extra = {}) {
    const secret = token(), used = new Set([...room.members.values()].map((m) => m.slot));
    const member = { id: token(), ...who, slot: 0, secretHash: hash(secret), conn, awayAt: null };
    while (used.has(member.slot)) member.slot++;
    room.members.set(member.id, member);
    room.host ??= member.id;
    Object.assign(conn, { room, member });
    conn.send({ ...this.welcome(room, member), secret, ...extra });
    this.toOthers(room, member, { t: 'came', member: card(member) });
  }

  welcome(room, member) {
    return {
      t: 'in', room: room.id, you: member.id, host: room.host, members: [...room.members.values()].map(card),
      stage: room.stage, locked: room.locked, ask: room.ask, ice: this.relay.iceServers(member.id, this.now()),
      ...(member.id === room.host && { code: room.code }),
    };
  }

  // ---- in the room --------------------------------------------------------------------------------------------------------

  signal(conn, { to, kind, sdp, candidate, mid, line }) {
    const target = conn.room.members.get(to);
    if (!target || target === conn.member) return no(conn, 'signal', 'no-member');
    if (!target.conn) return no(conn, 'signal', 'away');
    target.conn.send({ t: 'signal', from: conn.member.id, kind, sdp, candidate, mid, line });
  }

  ice(conn) { conn.send({ t: 'ice', ice: this.relay.iceServers(conn.member.id, this.now()) }); }

  set(conn, { locked, ask, stage }) {
    const { room } = conn;
    if (locked !== undefined) room.locked = locked;
    if (ask !== undefined) room.ask = ask;
    if (stage !== undefined) room.stage = stage;
    this.toAll(room, { t: 'room', locked: room.locked, ask: room.ask, stage: room.stage });
  }

  link(conn) { conn.send({ t: 'link', ...this.newTicket(conn.room) }); }

  /** Out, and not back in: the place and the link are gone, and (unless ban is false) the address is refused for this room. */
  remove(conn, { id, ban = true }) {
    const { room } = conn, member = room.members.get(id);
    if (!member || member === conn.member) return no(conn, 'remove', 'no-member');
    if (ban) room.shut.set(member.conn?.address ?? member.lastAddress, Infinity);
    this.takeOut(room, member, 'removed');
    this.link(conn);
  }

  leave(conn) {
    const { room, member } = conn;
    if (!room) return conn.knock ? this.dropped(conn) : no(conn, 'leave', 'not-in-room');   // stops waiting at the door
    if (member.id === room.host) this.close(room, 'host-left'); else this.takeOut(room, member, 'left');
  }

  /** The connection is gone: the player keeps the place for a while. */
  dropped(conn) {
    if (conn.knock) {
      const { room, id } = conn.knock;
      this.endKnock(room, room.knocks.get(id));
      room.members.get(room.host).conn?.send({ t: 'knock-gone', knock: id });
    }
    if (!conn.room) return;
    const { room, member } = conn;
    Object.assign(member, { conn: null, awayAt: this.now(), lastAddress: conn.address });
    conn.room = conn.member = null;
    this.toOthers(room, member, { t: 'away', id: member.id });
  }

  takeOut(room, member, why) {
    room.members.delete(member.id);
    if (member.conn) {
      if (why !== 'left') member.conn.send({ t: 'closed', why });
      member.conn.room = member.conn.member = null;
    }
    this.toAll(room, { t: 'left', id: member.id, why });
  }

  close(room, why) {
    for (const k of [...room.knocks.values()]) { this.endKnock(room, k); no(k.conn, 'knock', 'no-room'); }
    for (const { conn } of room.members.values()) {
      if (!conn) continue;
      conn.send({ t: 'closed', why });
      conn.room = conn.member = null;
    }
    this.byId.delete(room.id);
    this.byCode.delete(room.code);
    this.byTicket.delete(room.ticketHash);
    if (room.from) this.addresses.get(room.from).rooms--;
    this.log(`room ${room.number} closed: ${why} (${this.size} open)`);
  }

  /** Called every second: what has run out of time. */
  tick() {
    const now = this.now();
    for (const room of [...this.byId.values()]) {
      for (const k of [...room.knocks.values()]) if (now >= k.until) {
        this.endKnock(room, k);
        no(k.conn, 'knock', 'no-answer');
        room.members.get(room.host).conn?.send({ t: 'knock-gone', knock: k.id });
      }
      for (const [address, until] of room.shut) if (now >= until) room.shut.delete(address);
      const gone = [...room.members.values()].filter((m) => !m.conn && now - m.awayAt >= this.config.awayMs);
      if (gone.some((m) => m.id === room.host)) this.close(room, 'host-gone');
      else for (const m of gone) this.takeOut(room, m, 'gone');
    }
  }

  // ---- small things -------------------------------------------------------------------------------------------------------

  add(room) { this.byId.set(room.id, room); this.byCode.set(room.code, room); }

  newTicket(room) {
    const ticket = `${this.config.mark}.${token()}`;
    this.byTicket.delete(room.ticketHash);
    room.ticketHash = hash(ticket);
    room.ticketUntil = this.now() + this.config.ticketMs;
    this.byTicket.set(room.ticketHash, room);
    return { ticket, ticketMs: this.config.ticketMs };
  }

  ticketIsGood(room) { return room && this.now() < room.ticketUntil; }

  /** Wrong tickets and secrets count like wrong codes; a right one is never held up by somebody else's wrong ones. */
  wrongSecret(conn, to, why) { this.addresses.tryCode(conn.address); no(conn, to, why); }

  toAll(room, message) { for (const m of room.members.values()) m.conn?.send(message); }
  toOthers(room, member, message) { for (const m of room.members.values()) if (m !== member) m.conn?.send(message); }

  // ---- over a restart: the rooms without connections, addresses, tickets or secrets (hashes only) --------------------------

  save() {
    return [...this.byId.values()].map(({ knocks, shut, from, number, members, ...room }) => ({
      ...room, members: [...members.values()].map(({ conn, awayAt, lastAddress, ...m }) => m),
    }));
  }

  load(saved) {
    for (const { members, ...room } of saved) {
      this.add(Object.assign(room, {
        number: ++this.opened, knocks: new Map(), shut: new Map(),
        members: new Map(members.map((m) => [m.id, { ...m, conn: null, awayAt: this.now() }])),
      }));
      this.byTicket.set(room.ticketHash, room);
    }
  }
}

const MEMBER_ONLY = new Set(['answer', 'set', 'link', 'remove', 'signal', 'ice']);
const HOST_ONLY = new Set(['answer', 'set', 'link', 'remove']);
const OUTSIDE_ONLY = new Set(['create', 'join', 'knock', 'back']);

const no = (conn, to, why, more) => { conn.send({ t: 'no', to, why, ...more }); };
const card = ({ id, name, car, slot, by, conn }) => ({ id, name, car, slot, by, away: !conn });
const knockCard = ({ id, who }) => ({ t: 'knock', knock: id, ...who });
