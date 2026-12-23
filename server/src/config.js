// Every setting comes from the environment (or the one .env file index.js reads into it) and is checked here, once, at the start.
import { existsSync, realpathSync } from 'node:fs';
import { BlockList, isIP } from 'node:net';
import { networkInterfaces } from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const REPO = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..');
const LOOPBACK = /^(127\.\d+\.\d+\.\d+|::1|localhost)$/;
const VIRTUAL_CARD = /^(docker|br-|veth|virbr|vmnet|vboxnet|tun|tap|wg|tailscale|zt|utun)/;

/** The settings of `env` as one object; throws an Error whose message lists everything that is wrong, one per line. */
export function readConfig(env, { lan = false, cards = networkInterfaces() } = {}) {
  const wrong = [];
  const text = (name, fallback = '') => (env[name] ?? '').trim() || fallback;
  const list = (name) => text(name).split(',').map((s) => s.trim()).filter(Boolean);
  const number = (name, fallback, min, max) => {
    const n = Number(text(name, String(fallback)));
    if (Number.isInteger(n) && n >= min && n <= max) return n;
    wrong.push(`${name} must be a whole number from ${min} to ${max}, not "${text(name)}".`);
    return fallback;
  };
  const origin = (name, value) => {
    try {
      const url = new URL(value);
      if (/^https?:$/.test(url.protocol) && url.pathname === '/' && !url.search && !url.hash && !url.username) return url.origin;
    } catch { /* said below */ }
    wrong.push(`${name}: "${value}" must be an address like https://rooms.example.org, without a path.`);
    return null;
  };
  const folder = (name, fallback, mustHold, what) => {
    const dir = text(name) ? path.resolve(text(name)) : fallback;
    if (!dir) return null;
    if (existsSync(path.join(dir, mustHold))) return realpathSync(dir);
    wrong.push(`${name}: no ${mustHold} in ${dir}. It must be ${what}.`);
    return null;
  };

  const port = number('PORT', 8790, 1, 65535);
  const host = text('HOST') || (lan ? lanAddress(cards, wrong) : '127.0.0.1');
  if (lan && LOOPBACK.test(host)) wrong.push('--lan with HOST on this PC only: leave HOST out, or set it to this PC\'s address on the LAN.');

  const publicUrl = text('PUBLIC_URL') && origin('PUBLIC_URL', text('PUBLIC_URL'));
  const local = LOOPBACK.test(host) && !text('PUBLIC_URL');
  const own = publicUrl || (host && new URL(`http://${isIP(host) === 6 ? `[${host}]` : host}:${port}`).origin);
  const origins = new Set([own, ...list('ALLOWED_ORIGINS').map((o) => origin('ALLOWED_ORIGINS', o))].filter(Boolean));

  if (/^(0\.0\.0\.0|::)$/.test(host) && !text('PUBLIC_URL') && !list('ALLOWED_ORIGINS').length) {
    wrong.push(`HOST=${host} listens on every network: also set PUBLIC_URL (the address players use) or ALLOWED_ORIGINS (the game's pages).`);
  }

  const front = new BlockList();
  for (const entry of list('TRUSTED_FRONT')) {
    const [ip, bits] = entry.split('/');
    const family = isIP(ip) === 6 ? 'ipv6' : 'ipv4';
    try {
      if (bits === undefined) front.addAddress(ip, family); else front.addSubnet(ip, Number(bits), family);
    } catch { wrong.push(`TRUSTED_FRONT: "${entry}" must be an address (127.0.0.1) or a range (172.16.0.0/12).`); }
  }

  const relay = {
    kind: text('RELAY', 'none'), urls: list('RELAY_URLS'), username: text('RELAY_USERNAME'),
    credential: text('RELAY_CREDENTIAL'), secret: text('RELAY_SECRET'), stun: list('STUN_URLS'),
  };
  if (!['none', 'static', 'coturn'].includes(relay.kind)) wrong.push(`RELAY must be none, static or coturn, not "${relay.kind}".`);
  if (relay.kind !== 'none' && !relay.urls.length) wrong.push(`RELAY=${relay.kind} needs RELAY_URLS, e.g. turn:turn.example.org:3478`);
  if (relay.kind === 'static' && !(relay.username && relay.credential)) wrong.push('RELAY=static needs RELAY_USERNAME and RELAY_CREDENTIAL.');
  if (relay.kind === 'coturn' && relay.secret.length < 16) wrong.push('RELAY=coturn needs RELAY_SECRET, at least 16 characters (coturn\'s static-auth-secret).');
  for (const url of relay.urls) if (!/^turns?:\S+$/.test(url)) wrong.push(`RELAY_URLS: "${url}" must start with turn: or turns:`);
  for (const url of relay.stun) if (!/^stun:\S+$/.test(url)) wrong.push(`STUN_URLS: "${url}" must start with stun:`);

  const mark = text('SERVER_MARK', 'a');
  if (!/^[a-z0-9]{1,4}$/.test(mark)) wrong.push('SERVER_MARK must be 1 to 4 small letters or digits.');

  const built = path.join(REPO, 'unity', 'Build', 'Web');
  const gameDir = folder('GAME_DIR', lan ? built : null, 'index.html', 'the web build of the game (unity/Build/Web)');
  const dataDir = folder('DATA_DIR', null, 'manifest.json', 'the map data folder');

  const saveFile = text('SAVE_FILE') ? path.resolve(text('SAVE_FILE')) : null;
  if (saveFile && !existsSync(path.dirname(saveFile))) wrong.push(`SAVE_FILE: the folder ${path.dirname(saveFile)} does not exist.`);

  const config = {
    host, port, lan, origins, anyLocalOrigin: local, front, relay, mark, gameDir, dataDir,
    url: own,
    saveFile,
    maxRooms: number('MAX_ROOMS', 200, 1, 10000),
    maxPlayers: number('MAX_PLAYERS', 8, 2, 8),
    maxConnections: number('MAX_CONNECTIONS', 1000, 1, 100000),
    maxPerAddress: number('MAX_CONNECTIONS_PER_ADDRESS', 20, 1, 100000),
    awayMs: number('AWAY_MINUTES', 10, 1, 1440) * 60_000,
    ticketMs: number('TICKET_HOURS', 24, 1, 168) * 3_600_000,
  };
  if (wrong.length) throw new Error(wrong.join('\n'));
  return config;
}

/** This PC's address on the home network. More than one, or none: say so rather than guess. */
function lanAddress(cards, wrong) {
  const found = Object.entries(cards).filter(([name]) => !VIRTUAL_CARD.test(name))
    .flatMap(([, addresses]) => addresses).filter((a) => a.family === 'IPv4' && !a.internal).map((a) => a.address);
  if (found.length === 1) return found[0];
  wrong.push(found.length ? `This PC has several LAN addresses (${found.join(', ')}): set HOST to the one the others can reach.`
    : 'This PC has no LAN address: is the network on? Otherwise set HOST.');
  return '';
}
