# Room server protocol, version 1

_Updated 2026-12-23. The released game does not use this yet; the next web build does (`Plugins/WebGL/room.jslib`, `Net/Session.Server.cs`). A small client that
works is in `test/page/client.js`, the search for the server in `test/page/find-server.js`; both are run by the tests._

The server knows who is in a room, lets people in, and passes the WebRTC handshake on. Everything about driving (positions, routes, start,
results) goes directly between the browsers and never through it.

## Connection

- WebSocket at the address found below, text messages, one JSON object each, at most 8192 bytes. `t` is the type.
- The browser sends the page's origin by itself. A page the server does not know gets HTTP 403, too many connections 429 or 503; a browser
  only sees "failed". No connection within 2 s: use today's way (PeerJS).
- First message: `hello`. Unknown fields are ignored, so new optional fields do not need a new version. Clients ignore unknown types from the server.
- Limit: 120 messages at once, 5 a second in the long run, per connection. Three bad messages, or too many, close the connection.
- The server pings every 25 s; browsers answer by themselves. A client that wants to know whether the line is alive sends `ping`.
- After `closed` the connection is still usable for a new `create` / `join` / `knock`, unless the server closed it too.

### Versions: who must reload

`v` is the version of this page. `game` is a whole number for what the game itself sends between browsers: raise it when old and new builds can no
longer drive together.

- `v` too old or too new: `{"t":"reload","old":"game"}` or `{"t":"reload","old":"server"}`, then the connection closes with code **4001**. This
  answer never changes in any later version. `game`: show "A new version is out: RELOAD" (the template's `fresh=` reload). `server`: use today's way.
- Another `game` than the host's: `no` with `why: "other-version"`, `host` and `you`. `you < host`: this player reloads. `you > host`: "ask the host to reload".

### Finding the server

1. `?server=<address>` in the page's address. Used at once only when it is `localhost` or a private **number** address (127.*, 10.*,
   172.16-31.*, 192.168.*, `[::1]`). Any other: ask first, "This link wants to use the room server at **evil.example**. Use it?" YES / NO, showing the host name
   from the parsed address and nothing else of the link. NO = no room server. An address with a user name in it is refused.
2. Otherwise `server.json` beside the game: `{"v":1,"url":"wss://rooms.example.org/ws"}`. The url may be relative to the page. The room server answers
   this file itself (`{"v":1,"url":"/ws"}`) for a game it hands out, so that game uses that server.
3. No file, another `v`, or no answer: today's way.

A page on https can only use a `wss:` server (or one on localhost).

## Coming in

```mermaid
sequenceDiagram
  participant H as Host
  participant S as Room server
  participant G as Guest
  H->>S: hello, create
  S->>H: in (code, ticket)
  H-->>G: link with #invite=ticket (SMS, QR ...)
  G->>S: hello, peek (ticket)
  S->>G: card (who, stage, players)
  G->>S: join (ticket), after the player pressed JOIN
  S->>G: in (members, ice)
  S->>H: came (guest)
  G->>S: signal offer / candidate to H
  S->>H: signal from G
  H->>S: signal answer / candidate to G
  S->>G: signal from H
  G->>H: direct data channels, both ways: driving
```

With a code it is `knock` instead of `join`: the guest gets `waiting`, the host `knock` and sends `answer`. Nobody can send a `signal`, see an address or
get relay passwords before they are in.

**A guest answers an offer from the `host` only** (as long as nobody else calls anybody): the server passes on any member's `signal`, and who is connected as the host is
believed.

**Who calls whom:** the one who comes in makes the offers, those already there only answer. In today's star shape a guest calls only `host`; with everyone to
everyone (plan step 4) it calls every member that is not `away`.

**Invite link:** `<page>#invite=<ticket>`. After the `#`, so it reaches no web server. Take it out of the address bar after reading it.

## Client to server

| Message | Fields | Answer | Example |
|---|---|---|---|
| `hello` | `v`, `game`: whole numbers | `welcome` or `reload` | `{"t":"hello","v":1,"game":7}` |
| `ping` | | `pong` | `{"t":"ping"}` |
| `create` | `name`, `car`, `stage`, `ask`? | `in` | `{"t":"create","name":"ELG-42","car":"porsche","stage":"Rv7 Hardangervidda"}` |
| `peek` | `ticket` | `card` | `{"t":"peek","ticket":"a.Zk3v0cJq2m8xQeT1bLw9Ag"}` |
| `join` | `ticket`, `name`, `car` | `in`, or `waiting` when the host wants to be asked | `{"t":"join","ticket":"a.Zk3v...","name":"REV-17","car":"mv6"}` |
| `knock` | `code`, `name`, `car` | `waiting`, later `in` or `no` | `{"t":"knock","code":"K7PXQ2","name":"REV-17","car":"mv6"}` |
| `back` | `room`, `id`, `secret` (from `in`) | `in` without `secret` | `{"t":"back","room":"a-x1Y...","id":"Qm...","secret":"9c..."}` |
| `signal` | `to`: member id, `kind`: `offer` / `answer` / `candidate`; `sdp`, or `candidate`, `mid`, `line` | none | `{"t":"signal","to":"Qm...","kind":"candidate","candidate":"candidate:1 1 udp ...","mid":"0","line":0}` |
| `ice` | | `ice`: fresh relay passwords | `{"t":"ice"}` |
| `leave` | | none. The host's `leave` ends the room for everybody. While waiting: stops waiting | `{"t":"leave"}` |
| `answer` *host* | `knock`, `yes` | | `{"t":"answer","knock":"Yw...","yes":true}` |
| `set` *host* | `locked`?, `ask`?, `stage`? | `room` to all | `{"t":"set","locked":true}` |
| `link` *host* | | `link`; the old link stops working | `{"t":"link"}` |
| `remove` *host* | `id`, `ban`? (default true) | `left` to all, and a new `link` | `{"t":"remove","id":"Qm..."}` |

`?` = may be left out. `name`: 1 to 16 letters (any alphabet), digits, dash. `car`: 1 to 24 of a-z 0-9. `stage`: one line of at most 80 characters for the invite card.
A code may be typed with small letters, spaces and dashes; it never holds 0, O, 1 or I.

`remove` with `ban: false` is for a friend whose browser hung (shown as away): the place is free, the friend may come again. Otherwise that address is refused
for this room. Either way the link is renewed.

## Server to client

| Message | Fields | Meaning |
|---|---|---|
| `welcome` | `v`, `maxPlayers`, `awayMs` | the server is there |
| `reload` | `old` | see Versions |
| `pong` | | |
| `card` | `host`, `hostAway`, `stage`, `players`, `max`, `locked`, `ask` | for the invite card. The host is not told about the look |
| `waiting` | `hostAway` | the host has been asked; an answer within 2 minutes |
| `in` | `room`, `you`, `host`, `members`, `stage`, `locked`, `ask`, `ice`; the first time `secret`; host: `code`, and at `create` `ticket`, `ticketMs` | you are in |
| `no` | `to`: the type refused, `why`, sometimes `retryMs` | see below. After `waiting`, `to` is always `knock` |
| `knock` *host* | `knock`: its id, `name`, `car`, `by`: `code` / `link` | somebody wants to come in |
| `knock-gone` *host* | `knock` | they gave up or time ran out: take the question away |
| `came` | `member` | a new member. They will call you |
| `away` / `here` | `id` | lost the line to the server / is back. A direct connection may well go on: do not hang up |
| `left` | `id`, `why`: `left` / `gone` / `removed` | no longer a member. **Close the direct connection**: the server cannot |
| `room` | `locked`, `ask`, `stage` | the host changed something |
| `link` *host* | `ticket`, `ticketMs` | the new invite |
| `signal` | `from`, and as sent | `from` is set by the server and can be trusted |
| `ice` | `ice` | as in `in` |
| `closed` | `why` | you are out of the room: `host-left`, `host-gone` (10 min away), `removed`, `elsewhere` (another tab came `back`); or the connection ends: `idle`, `too-fast`, `bad-messages` |
| `bye` | `kept`, `retryMs` | the server restarts: "Back in a moment". Connect again after `retryMs` and send `back`; `kept: false` = the room is gone, direct connections go on |

```json
{"t":"in","room":"a-x1YbR0q3kPzD","you":"QmT...","host":"QmT...","secret":"9cV...","code":"K7PXQ2","ticket":"a.Zk3v0cJq2m8xQeT1bLw9Ag","ticketMs":86400000,
 "members":[{"id":"QmT...","name":"ELG-42","car":"porsche","slot":0,"by":"host","away":false}],
 "stage":"Rv7 Hardangervidda","locked":false,"ask":false,"ice":{"servers":[],"renewMs":null}}
```

- `slot` is the place on the starting grid, 0 to 7, the lowest free one. `ice.servers` goes into `RTCPeerConnection` as `iceServers`. When `renewMs` is a number, ask
  `ice` again after that long and use it for new connections.
- `ticket` and `secret` come once; the server keeps only hashes. Keep `room`, `you`, `secret` (host: also `ticket`) in `sessionStorage`, so that a reload
  or a phone that dropped the page can come `back`. A host who lost the ticket asks for a new `link`.
- Keep the server's address with them and offer them to that address only: the next link may name another server.
- `remove` and `set` sent while the line was down are lost. The host says them again after `back`, for every member it had removed that is still in `members`.
- Take the host from `host`, not from "the first one": step 4 lets it change.

### `why` in `no`

| `why` | What the player should read |
|---|---|
| `no-room` | No room with this code |
| `no-ticket` | This invite has ended. Ask for a new link (too old, renewed and made up all sound the same) |
| `no-place` | The room does not know you any more (from `back`): come in again by link or code |
| `full`, `locked` | The room is full / locked |
| `refused`, `no-answer` | The host said no / did not answer |
| `removed` | The host removed you from this room |
| `wait` | Too many tries. Try again in `retryMs` (1 minute, then 2, 4 ... 60) |
| `other-version` | see Versions |
| `busy` | The server has no room left: use today's way |
| `away` | (signal) that member has no line to the server now: try again at `here` |
| `no-member`, `no-knock`, `not-host`, `not-in-room`, `already-in`, `hello-first`, `bad-message` (`field`) | a mistake in the client, or the other one just left |

### Close codes

4001 reload, 4003 three bad messages, 4008 too many messages, 4009 idle (10 s without `hello`, 10 min without a room), 1009 message too big, 1011 the
server's own mistake, 1012 restart. Anything else, or 1006: the line was lost. Connect again after 1, 2, 4 ... 30 s and send `back`.
