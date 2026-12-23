// Who is asking, and how often they may. Addresses live only here, in memory; they are never written or logged.
import { isIP } from 'node:net';

const MINUTE = 60_000;
const TRIES = 10;                     // room codes tried per minute and address
const LONGEST_WAIT = 60 * MINUTE;
const FORGET_AFTER = 6 * 60 * MINUTE; // a wait stops growing when nothing happened for this long
const MOST_ADDRESSES = 50_000;

/** Allows `burst` at once and `perSecond` in the long run. */
export class Bucket {
  constructor(burst, perSecond, now) { Object.assign(this, { burst, perSecond, left: burst, at: now }); }
  take(now) {
    this.left = Math.min(this.burst, this.left + ((now - this.at) / 1000) * this.perSecond);
    this.at = now;
    if (this.left < 1) return false;
    this.left -= 1;
    return true;
  }
}

/** The player's address: the socket's, or what the trusted front (and nobody else) says in X-Forwarded-For. */
export function addressOf(req, front) {
  const trusted = (ip) => front.check(ip, isIP(ip) === 6 ? 'ipv6' : 'ipv4');
  let address = plain(req.socket.remoteAddress);
  if (address && trusted(address)) {
    // The last entry was written by the front itself; anything before the first untrusted one may be made up.
    for (const hop of (req.headers['x-forwarded-for'] ?? '').split(',').map(plain).reverse()) {
      if (!isIP(hop)) break;
      address = hop;
      if (!trusted(hop)) break;
    }
  }
  return isIP(address) === 6 ? network64(address) : address;
}

const plain = (ip = '') => ip.trim().replace(/%.*$/, '').replace(/^::ffff:(?=\d+\.)/i, '');

/** One IPv6 household is a whole /64, so that is what counts as "one address". */
function network64(ip) {
  const [head, tail] = new URL(`http://[${ip}]`).hostname.slice(1, -1).split('::');
  const left = head ? head.split(':') : [], right = tail ? tail.split(':') : [];
  return [...left, ...Array(8 - left.length - right.length).fill('0'), ...right].slice(0, 4).join(':') + '::/64';
}

export class Addresses {
  constructor(now) { this.now = now; this.known = new Map(); }

  get(address) {
    let a = this.known.get(address);
    if (!a) {
      const now = this.now();
      if (this.known.size >= MOST_ADDRESSES) this.sweep(0);
      a = { open: 0, rooms: 0, connects: new Bucket(30, 0.5, now), creates: new Bucket(5, 1 / 60, now), tries: 0, since: now, waitUntil: 0, level: 0, seen: now };
      this.known.set(address, a);
    }
    a.seen = this.now();
    return a;
  }

  /** Count one try of a room code. 0 = go on; otherwise the ms to wait: 1 minute, then 2, 4 ... 60. */
  tryCode(address) {
    const a = this.get(address), now = this.now();
    if (now < a.waitUntil) return a.waitUntil - now;
    if (now - a.waitUntil > FORGET_AFTER) a.level = 0;
    if (now - a.since > MINUTE) { a.since = now; a.tries = 0; }
    if (++a.tries <= TRIES) return 0;
    const wait = Math.min(MINUTE * 2 ** a.level++, LONGEST_WAIT);
    a.waitUntil = now + wait;
    a.since = a.waitUntil;
    a.tries = 0;
    return wait;
  }

  sweep(idle = 10 * MINUTE) {
    const now = this.now();
    for (const [key, a] of this.known) {
      const waiting = idle > 0 && a.level > 0 && now - a.waitUntil < FORGET_AFTER;
      if (!a.open && !a.rooms && !waiting && now - a.seen >= idle) this.known.delete(key);
    }
  }
}
