/*
 * The room server (server/PROTOCOL.md, plan_20261223_internet_multiplayer step 3): finds the server, holds the WebSocket and makes the direct
 * connections between the players itself, with the handshake going through the server instead of PeerJS. Only the rooms' coming and going is
 * here; what is said in them is Rally.Net.Session's business (Session.Server.cs).
 *
 * To C#, like peer.jslib through SendMessage('Net', 'OnPeerEvent', json):
 *   { ev: 'server', type: 'ask', message: host }    ?server= names an unknown server: RallyRoomAllow(1|0) answers
 *   { ev: 'server', type: 'none' }                  no server: PeerJS as before
 *   { ev: 'server', type: 'lost' }                  the line to it dropped
 *   { ev: 'server', type: 'msg', msg: {…} }         a message of the protocol (all but 'signal', 'pong')
 * The direct connections are two data channels each, '' (car states: unordered, not repeated) and 'ctl' (ordered, sure), dressed as PeerJS
 * connections in RallyPeer.conns, so sending, 'conn-open', 'data', 'close' and 'path' are the same as with PeerJS.
 */
mergeInto(LibraryManager.library, {
  $RallyRoom__deps: ['$RallyPeer'],
  $RallyRoom__postset: 'RallyRoom.links = RallyPeer.map();',   // see RallyPeer__postset
  $RallyRoom: {
    WAIT_MS: 2000,       // no answer within this: today's way
    MAX_QUEUED: 4096,    // bytes of car states waiting on a slow line: more of them would only be old when they arrive
    ws: null,
    url: null,           // of the server that answered
    game: 0,
    ice: [],
    iceTimer: 0,
    me: null,            // our member id and the host's, from the server's 'in'
    host: null,
    links: null,         // member id → { pc, early: [candidates before the description], ends: [the two channels] }
    emit: function (type, more) { RallyPeer.emit(Object.assign({ ev: 'server', type: type }, more || {})); },

    /** This PC or the home network, by number only: any other name can lead anywhere. */
    isPrivate: function (hostname) {
      if (hostname === 'localhost' || hostname === '[::1]') return true;
      var ip = /^(\d+)\.(\d+)\.\d+\.\d+$/.exec(hostname);   // URL has already turned 0x7f.1 and the like into this form
      if (!ip) return false;
      var a = Number(ip[1]), b = Number(ip[2]);
      return a === 127 || a === 10 || (a === 172 && b >= 16 && b <= 31) || (a === 192 && b === 168);
    },
    socketUrl: function (text) {
      try {
        var url = new URL(text, location.href);
        url.protocol = url.protocol.replace(/^http/, 'ws');
        url.hash = '';
        return /^wss?:$/.test(url.protocol) && !url.username && !url.password ? url : null;
      } catch (e) { return null; }
    },
    /**
     * ?server= (private addresses at once, others after the player's yes), else server.json beside the page. With `only`, that address or none:
     * the player used it before in this tab, and what the game wants to say (its place in a room) is for that server alone.
     */
    find: function (only) {
      var use = function (href) { if (!only || href === only) RallyRoom.open(href); else RallyRoom.emit('none'); };
      var asked = new URLSearchParams(location.search).get('server');
      if (asked) {
        var url = RallyRoom.socketUrl(asked);
        if (!url) return RallyRoom.emit('none');
        if (only || RallyRoom.isPrivate(url.hostname)) return use(url.href);
        RallyRoom.asking = url.href;
        return RallyRoom.emit('ask', { message: url.host });
      }
      var timer = setTimeout(function () { answer(null); }, RallyRoom.WAIT_MS);
      var answer = function (named) {
        if (!timer) return;
        clearTimeout(timer);
        timer = 0;
        var url = named && named.v === 1 && typeof named.url === 'string' ? RallyRoom.socketUrl(named.url) : null;
        if (url) use(url.href); else RallyRoom.emit('none');
      };
      fetch('server.json', { cache: 'no-cache' }).then(function (r) { return r.ok ? r.json() : null; }).then(answer, function () { answer(null); });
    },
    open: function (href) {
      var known = RallyRoom.url === href, greeted = false, ws;
      try { ws = new WebSocket(href); } catch (e) { return RallyRoom.emit(known ? 'lost' : 'none'); }   // https page, plain ws: the browser refuses
      var before = RallyRoom.ws;
      RallyRoom.ws = ws;
      if (before) { try { before.close(); } catch (e) {} }
      var over = function () {
        clearTimeout(timer);
        if (RallyRoom.ws !== ws) return;
        RallyRoom.ws = null;
        try { ws.close(); } catch (e) {}
        RallyRoom.emit(greeted || known ? 'lost' : 'none');
      };
      var timer = setTimeout(over, known ? 10000 : RallyRoom.WAIT_MS);
      ws.onopen = function () { ws.send(JSON.stringify({ t: 'hello', v: 1, game: RallyRoom.game })); };
      ws.onclose = ws.onerror = over;
      ws.onmessage = function (e) {
        if (window.rallyMade && e.data) rallyMade('friends, messages', e.data.length || e.data.byteLength || 0);
        if (RallyRoom.ws !== ws || typeof e.data !== 'string') return;
        var msg;
        try { msg = JSON.parse(e.data); } catch (x) { return; }
        if (msg.t === 'welcome') { greeted = true; clearTimeout(timer); RallyRoom.url = href; }
        if (msg.t === 'reload') { clearTimeout(timer); RallyRoom.ws = null; }   // it closes the line itself
        if (msg.t === 'in') { RallyRoom.me = msg.you; RallyRoom.host = msg.host; }
        if ((msg.t === 'in' || msg.t === 'ice') && msg.ice) RallyRoom.setIce(msg.ice);
        if (msg.t === 'signal') return RallyRoom.signal(msg);
        if (msg.t !== 'pong') RallyRoom.emit('msg', { msg: msg });
      };
    },
    setIce: function (ice) {
      RallyRoom.ice = Array.isArray(ice.servers) ? ice.servers : [];
      clearTimeout(RallyRoom.iceTimer);
      if (typeof ice.renewMs === 'number') RallyRoom.iceTimer = setTimeout(function () { RallyRoom.tell({ t: 'ice' }); }, Math.max(1000, ice.renewMs));
    },
    tell: function (msg) {
      if (!RallyRoom.ws || RallyRoom.ws.readyState !== 1) return 0;
      try { RallyRoom.ws.send(JSON.stringify(msg)); return 1; } catch (e) { return 0; }
    },

    link: function (id) {
      var pc = new RTCPeerConnection({ iceServers: RallyRoom.ice });
      var link = { pc: pc, early: [], ends: [] };
      pc.onicecandidate = function (e) {
        var c = e.candidate;
        if (c && c.candidate) RallyRoom.tell({ t: 'signal', to: id, kind: 'candidate', candidate: c.candidate, mid: c.sdpMid == null ? undefined : c.sdpMid, line: c.sdpMLineIndex == null ? undefined : c.sdpMLineIndex });
      };
      pc.onconnectionstatechange = function () { if (pc.connectionState === 'failed') RallyRoom.hangUp(id, link); };
      pc.ondatachannel = function (e) { RallyRoom.wire(id, link, e.channel); };
      RallyRoom.links[id] = link;
      return link;
    },
    /** A data channel with the face of a PeerJS connection. */
    wire: function (id, link, dc) {
      var label = dc.label === RallyPeer.CTL ? RallyPeer.CTL : '';
      var conn = {
        peer: id, label: label, peerConnection: link.pc,
        get open() { return dc.readyState === 'open'; },
        send: function (msg) { if (label || dc.bufferedAmount < RallyRoom.MAX_QUEUED) dc.send(JSON.stringify(msg)); },
        close: function () { RallyRoom.hangUp(id, link); },
      };
      link.ends.push(conn);
      dc.onopen = function () {
        if (RallyRoom.links[id] !== link || conn.told) return;   // told already: a channel can arrive open and still say so
        var s = RallyPeer.slot(id);
        if (label) s.ctl = conn; else s.state = conn;
        conn.told = true;
        RallyPeer.emit({ ev: 'conn-open', id: id, label: label });
        if (!label) RallyPeer.watchPath(conn);
      };
      dc.onmessage = function (e) {
        if (window.rallyMade && e.data) rallyMade('friends, messages', e.data.length || e.data.byteLength || 0);
        if (RallyRoom.links[id] !== link) return;
        var bytes = typeof e.data === 'string' ? e.data.length : RallyPeer.MAX_BYTES + 1, msg = null;
        if (bytes <= RallyPeer.MAX_BYTES) { try { msg = JSON.parse(e.data); } catch (x) {} }
        RallyPeer.hear(id, label, msg, bytes);
      };
      dc.onclose = function () { RallyRoom.hangUp(id, link); };
      if (dc.readyState === 'open') dc.onopen();
    },
    /** The newcomer calls; those already there only answer, so two never call each other at the same time. */
    call: function (id) {
      RallyRoom.hangUp(id);
      var link = RallyRoom.link(id), pc = link.pc;
      RallyRoom.wire(id, link, pc.createDataChannel('s', { ordered: false, maxRetransmits: 0 }));
      RallyRoom.wire(id, link, pc.createDataChannel(RallyPeer.CTL));
      pc.setLocalDescription().then(function () { RallyRoom.tell({ t: 'signal', to: id, kind: 'offer', sdp: pc.localDescription.sdp }); })
        .catch(function (e) { console.warn('room: no offer', e); RallyRoom.hangUp(id, link); });
    },
    signal: function (m) {
      var id = m.from, link;
      if (m.kind === 'candidate') {
        link = RallyRoom.links[id];
        var c = { candidate: m.candidate, sdpMid: m.mid, sdpMLineIndex: m.line };
        if (!link) return;
        if (link.pc.remoteDescription) link.pc.addIceCandidate(c).catch(function () {}); else link.early.push(c);
        return;
      }
      if (m.kind === 'offer' && RallyRoom.me !== RallyRoom.host && id !== RallyRoom.host) return;   // everybody calls the host; whoever calls a guest wants to pass for it
      if (m.kind === 'offer') { RallyRoom.hangUp(id); link = RallyRoom.link(id); } else link = RallyRoom.links[id];   // a new call replaces the old connection
      if (!link) return;
      var pc = link.pc;
      pc.setRemoteDescription({ type: m.kind, sdp: m.sdp }).then(function () {
        link.early.splice(0).forEach(function (c) { pc.addIceCandidate(c).catch(function () {}); });
        if (m.kind !== 'offer') return;
        return pc.setLocalDescription().then(function () { RallyRoom.tell({ t: 'signal', to: id, kind: 'answer', sdp: pc.localDescription.sdp }); });
      }).catch(function (e) { console.warn('room: the handshake failed', e); RallyRoom.hangUp(id, link); });
    },
    hangUp: function (id, only) {
      var link = RallyRoom.links[id];
      if (!link || (only && only !== link)) return;
      delete RallyRoom.links[id];
      var was = link.ends.some(function (c) { return c.told && !c.label; });
      delete RallyPeer.conns[id];
      RallyPeer.unwatch(id);
      try { link.pc.close(); } catch (e) {}
      if (was) RallyPeer.emit({ ev: 'close', id: id, label: '' });
    },
    close: function () {
      Object.keys(RallyRoom.links).forEach(function (id) { RallyRoom.links[id].ends.forEach(function (c) { c.told = false; }); RallyRoom.hangUp(id); });
      clearTimeout(RallyRoom.iceTimer);
      var ws = RallyRoom.ws;
      RallyRoom.ws = null; RallyRoom.url = null; RallyRoom.me = null; RallyRoom.host = null;
      if (ws) { try { ws.close(); } catch (e) {} }
    },
  },

  /** Find the server and say hello with our game protocol number; or, when one was found already, connect to it again. */
  RallyRoomConnect__deps: ['$RallyRoom'],
  RallyRoomConnect: function (game, onlyPtr) {
    var only = UTF8ToString(onlyPtr);
    RallyRoom.game = game;
    if (RallyRoom.url && (!only || RallyRoom.url === only)) RallyRoom.open(RallyRoom.url); else RallyRoom.find(only);
  },
  /** The address of the server that answered (kept with our place), or null. */
  RallyRoomUrl__deps: ['$RallyRoom', '$RallyDom'],
  RallyRoomUrl: function () { return RallyRoom.url ? RallyDom.cstr(RallyRoom.url) : 0; },
  RallyRoomAllow__deps: ['$RallyRoom'],
  RallyRoomAllow: function (yes) {
    var href = RallyRoom.asking;
    RallyRoom.asking = null;
    if (yes && href) RallyRoom.open(href); else RallyRoom.emit('none');
  },
  RallyRoomSend__deps: ['$RallyRoom'],
  RallyRoomSend: function (jsonPtr) { return RallyRoom.tell(JSON.parse(UTF8ToString(jsonPtr))); },
  RallyRoomCall__deps: ['$RallyRoom'],
  RallyRoomCall: function (idPtr) { RallyRoom.call(UTF8ToString(idPtr)); },
  RallyRoomClose__deps: ['$RallyRoom'],
  RallyRoomClose: function () { RallyRoom.close(); },

  /** The ticket of an opened invite link (#invite=…), once: it leaves the address bar, so SHARE and a bookmark do not carry it. */
  RallyTakeInvite__deps: ['$RallyDom'],
  RallyTakeInvite: function () {
    var m = /^#invite=([\w.-]{8,80})$/.exec(location.hash);
    if (/^#invite=/.test(location.hash)) { try { history.replaceState(null, '', location.pathname + location.search); } catch (e) {} }
    return m ? RallyDom.cstr(m[1]) : 0;
  },
  /** For this tab only, over a reload (our place in the room). */
  RallySessionGet__deps: ['$RallyDom'],
  RallySessionGet: function (keyPtr) {
    var v = null;
    try { v = window.sessionStorage.getItem(UTF8ToString(keyPtr)); } catch (e) {}
    return v == null ? 0 : RallyDom.cstr(v);
  },
  RallySessionSet: function (keyPtr, valuePtr) {
    var v = UTF8ToString(valuePtr), k = UTF8ToString(keyPtr);
    try { if (v) window.sessionStorage.setItem(k, v); else window.sessionStorage.removeItem(k); } catch (e) {}
  },
  /** Bytes nobody can guess, for room codes and passes (works on a plain http page too). */
  RallyRandomBytes: function (ptr, n) { var b = new Uint8Array(n); crypto.getRandomValues(b); HEAPU8.set(b, ptr >>> 0); },   // unsigned: the heap may be past 2 GB
  /** The page again with the newest files (index.html's rallyFresh). */
  RallyReloadFresh: function () { if (window.rallyReloadFresh) window.rallyReloadFresh(); else location.reload(); },
});
