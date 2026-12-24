/*
 * PeerJS bridge for the Rally.Net layer: the same rooms as multiplayer.js, so a JS client and a
 * Unity client can share one. Room id = 'nrr-' + the room code on the public PeerJS signalling
 * server (signalling needs the internet; the data path itself is a direct WebRTC channel, which on
 * one LAN uses host candidates and never leaves the network — see RallyPeer.path). Two channels per
 * peer: the PeerJS default (unreliable, unordered, JSON) for the 80 ms state packets, exactly the JS
 * channel, and 'ctl' (reliable, ordered) for roster, routes, challenges and results; a JS client
 * only opens the first. Messages pass as JSON text; the C# Session keeps the wire format.
 * ICE servers come in as JSON so a TURN server can be added without touching this file. Events reach
 * Unity via SendMessage('Net', 'OnPeerEvent', json):
 *   { ev: 'open'|'error'|'connection'|'conn-open'|'data'|'close'|'disconnected'|'path', id, label, ... }.
 */
mergeInto(LibraryManager.library, {
  // The linker writes the objects below out as literals, so a map without a prototype can only be made when the game runs.
  $RallyPeer__postset: 'RallyPeer.conns = RallyPeer.map(); RallyPeer.timers = RallyPeer.map(); RallyPeer.lastPath = RallyPeer.map();',
  $RallyPeer: {
    ROOM_PREFIX: 'nrr-',
    CTL: 'ctl',
    MAX_BYTES: 65536, // MessageCheck.MaxBytesLong
    peer: null,
    MAX_DEPTH: 20,    // of lists and objects in each other; our own messages have five
    // Maps by peer id, made in RallyPeer__postset: without a prototype, since a peer chooses its own id ("__proto__").
    conns: null,      // peer id → { state: DataConnection, ctl: DataConnection }
    timers: null,     // peer id → path stats interval
    lastPath: null,   // peer id → last reported candidate type
    map: function () { return Object.create(null); },
    emit: function (payload) {
      try { SendMessage('Net', 'OnPeerEvent', JSON.stringify(payload)); }
      catch (e) { console.warn('peer event lost', e); }
    },
    config: function (iceJson) {
      var cfg = { debug: 0 };
      try {
        var ice = JSON.parse(iceJson || 'null');
        if (ice && ice.iceServers) cfg.config = ice;
      } catch (e) { /* default STUN */ }
      return cfg;
    },
    slot: function (id) {
      return RallyPeer.conns[id] || (RallyPeer.conns[id] = { state: null, ctl: null });
    },
    /** What a guest says about itself when it connects (name, car), when it is of a sane size. */
    small: function (metadata) {
      try { return metadata && JSON.stringify(metadata).length <= 1024 && !RallyPeer.deep(metadata, 5) ? metadata : null; } catch (e) { return null; }
    },
    deep: function (v, left) {
      if (!v || typeof v !== 'object') return false;
      if (left <= 0) return true;
      for (var k in v) if (RallyPeer.deep(v[k], left - 1)) return true;
      return false;
    },
    /**
     * A message from somebody we may not know. What the game cannot read (not JSON, no object, too long, nested too deep) is not handed on: it
     * hears only that something of that length came, and counts it as a fault of the sender.
     */
    hear: function (id, label, msg, bytes) {
      var fine = bytes <= RallyPeer.MAX_BYTES && msg && typeof msg === 'object' && !RallyPeer.deep(msg, RallyPeer.MAX_DEPTH);
      RallyPeer.emit({ ev: 'data', id: id, label: label, bytes: bytes, msg: fine ? msg : null });
    },
    labelOf: function (conn) { return conn.label === RallyPeer.CTL ? RallyPeer.CTL : ''; },
    wire: function (conn) {
      var label = RallyPeer.labelOf(conn);
      conn.on('open', function () {
        var s = RallyPeer.slot(conn.peer);
        if (label) s.ctl = conn; else s.state = conn;
        RallyPeer.emit({ ev: 'conn-open', id: conn.peer, label: label, metadata: RallyPeer.small(conn.metadata) });
        if (!label) RallyPeer.watchPath(conn);
      });
      conn.on('data', function (msg) {
        var bytes = 0;
        try { bytes = (JSON.stringify(msg) || '').length; } catch (e) { bytes = RallyPeer.MAX_BYTES + 1; }
        RallyPeer.hear(conn.peer, label, msg, bytes);
      });
      // PeerJS 1.5.4 parses in here and throws at what is not JSON, before any 'data': that sender would never be counted.
      var parse = conn._handleDataMessage;
      if (parse) conn._handleDataMessage = function (e) {
        try { parse.call(conn, e); }
        catch (x) { RallyPeer.hear(conn.peer, label, null, e && e.data && (e.data.byteLength || e.data.length) || 0); }
      };
      var drop = function (err) {
        var s = RallyPeer.conns[conn.peer];
        if (s) {
          if (label) { if (s.ctl === conn) s.ctl = null; } else if (s.state === conn) s.state = null;
          if (!s.state && !s.ctl) { delete RallyPeer.conns[conn.peer]; RallyPeer.unwatch(conn.peer); }
        }
        RallyPeer.emit({ ev: 'close', id: conn.peer, label: label, message: err ? String(err.message || err) : null });
      };
      conn.on('close', drop);
      conn.on('error', drop);
    },
    /**
     * The selected ICE candidate pair: 'host' = both on one LAN (or the same machine), 'srflx'/'prflx' =
     * through the NAT over the internet, 'relay' = via TURN. Reported once the channel is open and every
     * 5 s while it changes (ICE can switch pairs). Browsers that hide addresses (mDNS .local candidates)
     * still report the type; a router with client isolation blocks host candidates, so the pair falls
     * back to srflx even on one Wi-Fi.
     */
    watchPath: function (conn) {
      RallyPeer.unwatch(conn.peer);
      var report = function () {
        var pc = conn.peerConnection;
        if (!pc || !pc.getStats || !conn.open) return;
        pc.getStats().then(function (stats) {
          var pairs = {}, cands = {}, selectedId = null;
          stats.forEach(function (r) {
            if (r.type === 'candidate-pair') pairs[r.id] = r;
            else if (r.type === 'local-candidate' || r.type === 'remote-candidate') cands[r.id] = r;
            else if (r.type === 'transport' && r.selectedCandidatePairId) selectedId = r.selectedCandidatePairId;
          });
          var pair = selectedId ? pairs[selectedId] : null;
          if (!pair) Object.keys(pairs).forEach(function (k) { var p = pairs[k]; if (!pair && p.state === 'succeeded' && (p.selected || p.nominated)) pair = p; });
          if (!pair) return;
          var local = cands[pair.localCandidateId] || {}, remote = cands[pair.remoteCandidateId] || {};
          var type = local.candidateType === 'relay' || remote.candidateType === 'relay' ? 'relay'
            : local.candidateType === 'host' && remote.candidateType === 'host' ? 'host'
            : (local.candidateType || remote.candidateType || 'unknown');
          var key = type + '|' + (local.address || local.ip || '') + '|' + (remote.address || remote.ip || '');
          if (RallyPeer.lastPath[conn.peer] === key) return;
          RallyPeer.lastPath[conn.peer] = key;
          RallyPeer.emit({ ev: 'path', id: conn.peer, type: type,
            local: (local.address || local.ip || '?') + ':' + (local.port || '?'),
            remote: (remote.address || remote.ip || '?') + ':' + (remote.port || '?') });
        }).catch(function () {});
      };
      report();
      RallyPeer.timers[conn.peer] = setInterval(report, 5000);
    },
    unwatch: function (id) {
      if (RallyPeer.timers[id]) { clearInterval(RallyPeer.timers[id]); delete RallyPeer.timers[id]; }
      delete RallyPeer.lastPath[id];
    },
    destroy: function () {
      Object.keys(RallyPeer.conns).forEach(function (id) {
        var s = RallyPeer.conns[id];
        try { if (s.state) s.state.close(); } catch (e) {}
        try { if (s.ctl) s.ctl.close(); } catch (e) {}
        RallyPeer.unwatch(id);
      });
      RallyPeer.conns = RallyPeer.map();
      // Forget the peer before destroying it (2026-12-18): destroy() fires 'disconnected', whose handler would otherwise still see
      // it as ours and reconnect() it, re-opening the signalling socket (WebSocket … id=null … 400) and, for a host, its room id.
      var old = RallyPeer.peer;
      RallyPeer.peer = null;
      if (old) { try { old.destroy(); } catch (e) {} }
    },
    send: function (conn, json) {
      if (!conn || !conn.open) return 0;
      try { conn.send(JSON.parse(json)); return 1; } catch (e) { return 0; }
    },
  },

  /** True when the template loaded PeerJS (window.Peer). */
  RallyPeerAvailable: function () { return typeof window.Peer === 'function' ? 1 : 0; },

  /**
   * Host: open a Peer with id 'nrr-' + code. Emits 'open' {id, code} or 'error' {type, message};
   * type 'unavailable-id' means the C# side should try another code (multiplayer.js host()).
   * A lost signalling connection is re-established with peer.reconnect(); open data channels survive it.
   */
  RallyPeerHost__deps: ['$RallyPeer'],
  RallyPeerHost: function (codePtr, icePtr) {
    var code = UTF8ToString(codePtr);
    var ice = UTF8ToString(icePtr);
    RallyPeer.destroy();
    var peer = new window.Peer(RallyPeer.ROOM_PREFIX + code, RallyPeer.config(ice));
    RallyPeer.peer = peer;
    peer.on('open', function (id) { if (RallyPeer.peer === peer) RallyPeer.emit({ ev: 'open', id: id, code: code, host: true }); });
    peer.on('error', function (err) { if (RallyPeer.peer === peer) RallyPeer.emit({ ev: 'error', type: err && err.type, message: err && (err.message || String(err)) }); });
    peer.on('connection', function (conn) {
      if (conn.serialization !== 'json') { conn.close(); return; }   // the caller chooses it: the others unpack pieces in memory before we see anything
      RallyPeer.emit({ ev: 'connection', id: conn.peer, label: RallyPeer.labelOf(conn), metadata: RallyPeer.small(conn.metadata) });
      RallyPeer.wire(conn);
    });
    peer.on('disconnected', function () {
      if (RallyPeer.peer !== peer || peer.destroyed) return;   // left or replaced: never reconnect a destroyed peer
      RallyPeer.emit({ ev: 'disconnected' });
      try { peer.reconnect(); } catch (e) {}
    });
  },

  /**
   * Guest: open an anonymous Peer and connect to the room twice — the state channel (reliable: false,
   * serialization: 'json', metadata { name, kind }, as multiplayer.js join()) and the 'ctl' channel
   * (reliable: true). Emits 'open', then 'conn-open' {id: 'nrr-CODE', label} per channel once the host
   * accepted, or 'error' (type 'peer-unavailable' = room not found). Called again to rejoin.
   */
  RallyPeerJoin__deps: ['$RallyPeer'],
  RallyPeerJoin: function (codePtr, metadataPtr, icePtr) {
    var code = UTF8ToString(codePtr);
    var metadata = {};
    try { metadata = JSON.parse(UTF8ToString(metadataPtr) || '{}'); } catch (e) {}
    RallyPeer.destroy();
    var peer = new window.Peer(RallyPeer.config(UTF8ToString(icePtr)));
    RallyPeer.peer = peer;
    peer.on('open', function (id) {
      if (RallyPeer.peer !== peer) return;
      RallyPeer.emit({ ev: 'open', id: id, code: code, host: false });
      var hostId = RallyPeer.ROOM_PREFIX + code;
      RallyPeer.wire(peer.connect(hostId, { reliable: false, serialization: 'json', metadata: metadata }));
      RallyPeer.wire(peer.connect(hostId, { label: RallyPeer.CTL, reliable: true, serialization: 'json', metadata: metadata }));
    });
    peer.on('error', function (err) { if (RallyPeer.peer === peer) RallyPeer.emit({ ev: 'error', type: err && err.type, message: err && (err.message || String(err)) }); });
    peer.on('disconnected', function () {
      if (RallyPeer.peer !== peer || peer.destroyed) return;   // left or replaced: never reconnect a destroyed peer
      RallyPeer.emit({ ev: 'disconnected' });
      try { peer.reconnect(); } catch (e) {}
    });
  },

  /** Send a JSON message to one peer id on the channel `label` ('' = state, 'ctl'). Returns 1 when it was open. */
  RallyPeerSend__deps: ['$RallyPeer'],
  RallyPeerSend: function (idPtr, jsonPtr, labelPtr) {
    var s = RallyPeer.conns[UTF8ToString(idPtr)];
    if (!s) return 0;
    var label = UTF8ToString(labelPtr);
    return RallyPeer.send(label === RallyPeer.CTL ? s.ctl : s.state, UTF8ToString(jsonPtr));
  },

  /** Is the channel `label` to this peer open right now? */
  RallyPeerIsOpen__deps: ['$RallyPeer'],
  RallyPeerIsOpen: function (idPtr, labelPtr) {
    var s = RallyPeer.conns[UTF8ToString(idPtr)];
    if (!s) return 0;
    var c = UTF8ToString(labelPtr) === RallyPeer.CTL ? s.ctl : s.state;
    return c && c.open ? 1 : 0;
  },

  /** Host fan-out on one channel: every open connection except `exceptId` (empty = none). */
  RallyPeerBroadcast__deps: ['$RallyPeer'],
  RallyPeerBroadcast: function (jsonPtr, exceptPtr, labelPtr) {
    var except = UTF8ToString(exceptPtr), json = UTF8ToString(jsonPtr), ctl = UTF8ToString(labelPtr) === RallyPeer.CTL;
    Object.keys(RallyPeer.conns).forEach(function (id) {
      if (id === except) return;
      var s = RallyPeer.conns[id];
      RallyPeer.send(ctl ? s.ctl : s.state, json);
    });
  },

  RallyPeerDisconnect__deps: ['$RallyPeer'],
  RallyPeerDisconnect: function (idPtr) {
    var id = UTF8ToString(idPtr);
    var s = RallyPeer.conns[id];
    if (s) { try { if (s.state) s.state.close(); } catch (e) {} try { if (s.ctl) s.ctl.close(); } catch (e) {} delete RallyPeer.conns[id]; RallyPeer.unwatch(id); }
  },

  RallyPeerClose__deps: ['$RallyPeer'],
  RallyPeerClose: function () { RallyPeer.destroy(); },
});
