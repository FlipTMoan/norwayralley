// The smallest client of the room server: enough to open a room, get in, and have a data channel to everybody already there.

export class RoomClient {
  constructor(url, { game = 1, onMessage = () => {} } = {}) {
    Object.assign(this, { url, game, onMessage, links: new Map(), log: [], waiting: [], place: null });
  }

  async open() {
    this.ws = new WebSocket(this.url);
    this.ws.onmessage = (e) => this.receive(JSON.parse(e.data));
    await new Promise((resolve, reject) => { this.ws.onopen = resolve; this.ws.onerror = () => reject(new Error('no server')); });
    this.send({ t: 'hello', v: 1, game: this.game });
    return this.next('welcome');
  }

  send(message) { this.ws.send(JSON.stringify(message)); }

  next(t) {
    const i = this.log.findIndex((m) => m.t === t);
    if (i >= 0) return Promise.resolve(this.log.splice(i, 1)[0]);
    return new Promise((resolve) => this.waiting.push({ t, resolve }));
  }

  receive(msg) {
    if (msg.t === 'in') {
      this.place = { room: msg.room, id: msg.you, secret: msg.secret ?? this.place.secret };   // the game: also in sessionStorage
      this.ice = msg.ice.servers;
      // Who comes in calls the others; they only answer. So two never call each other at the same time.
      for (const m of msg.members) if (m.id !== msg.you && !m.away && !this.links.has(m.id)) this.call(m.id);
    }
    if (msg.t === 'signal') this.signal(msg);
    if (msg.t === 'left') this.hangUp(msg.id);        // also for "removed": the server cannot cut a direct connection
    if (msg.t === 'closed') for (const id of [...this.links.keys()]) this.hangUp(id);
    const i = this.waiting.findIndex((w) => w.t === msg.t);
    if (i >= 0) this.waiting.splice(i, 1)[0].resolve(msg); else this.log.push(msg);
  }

  link(id) {
    const pc = new RTCPeerConnection({ iceServers: this.ice });
    const link = { pc, channel: null, early: [] };
    pc.onicecandidate = ({ candidate: c }) => {
      if (c?.candidate) this.send({ t: 'signal', to: id, kind: 'candidate', candidate: c.candidate, mid: c.sdpMid ?? undefined, line: c.sdpMLineIndex ?? undefined });
    };
    pc.ondatachannel = (e) => this.wire(id, link, e.channel);
    this.links.set(id, link);
    return link;
  }

  wire(id, link, channel) {
    link.channel = channel;
    channel.onmessage = (e) => this.onMessage(id, e.data);
  }

  async call(id) {
    const link = this.link(id);
    this.wire(id, link, link.pc.createDataChannel('ctl'));
    await link.pc.setLocalDescription();
    this.send({ t: 'signal', to: id, kind: 'offer', sdp: link.pc.localDescription.sdp });
  }

  async signal({ from, kind, sdp, candidate, mid, line }) {
    if (kind === 'candidate') {
      const link = this.links.get(from), c = { candidate, sdpMid: mid, sdpMLineIndex: line };
      if (link?.pc.remoteDescription) link.pc.addIceCandidate(c).catch(() => {}); else link?.early.push(c);
      return;
    }
    if (kind === 'offer') this.hangUp(from);   // a new call replaces the old connection
    const link = kind === 'offer' ? this.link(from) : this.links.get(from);
    if (!link) return;
    await link.pc.setRemoteDescription({ type: kind, sdp });
    for (const c of link.early.splice(0)) link.pc.addIceCandidate(c).catch(() => {});
    if (kind === 'offer') {
      await link.pc.setLocalDescription();
      this.send({ t: 'signal', to: from, kind: 'answer', sdp: link.pc.localDescription.sdp });
    }
  }

  hangUp(id) { this.links.get(id)?.pc.close(); this.links.delete(id); }
}
