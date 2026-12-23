// The one reader for everything a player sends: known type, known fields, right kind and size. What is not listed here is dropped.
export const PROTOCOL = 1;      // what this server speaks (PROTOCOL.md)
export const OLDEST = 1;        // the oldest client it still understands
export const MAX_BYTES = 8192;  // one message; an SDP offer for data channels is 1 to 3 kB

const is = (pattern) => (v) => typeof v === 'string' && pattern.test(v);
const upTo = (max) => (v) => typeof v === 'string' && v.length <= max;
const whole = (max) => (v) => Number.isInteger(v) && v >= 0 && v <= max;
const yesNo = (v) => typeof v === 'boolean';
const maybe = (check) => (v) => v === undefined || check(v);

const name = is(/^[\p{L}\p{N}-]{1,16}$/u);           // letters, digits, dash: BJØRN-42
const car = is(/^[a-z0-9]{1,24}$/);
const stage = is(/^[^\p{C}\p{Zl}\p{Zp}]{0,80}$/u);   // one line to show; no control or direction characters
const id = is(/^[A-Za-z0-9_-]{1,40}$/);
const ticket = is(/^[a-z0-9]{1,4}\.[A-Za-z0-9_-]{22}$/);

const TYPES = {
  hello: { v: whole(1e6), game: whole(1e6) },
  ping: {},
  create: { name, car, stage, ask: maybe(yesNo) },
  peek: { ticket },
  join: { ticket, name, car },
  knock: { code: upTo(16), name, car },
  back: { room: id, id, secret: id },
  answer: { knock: id, yes: yesNo },
  set: { locked: maybe(yesNo), ask: maybe(yesNo), stage: maybe(stage) },
  link: {},
  remove: { id, ban: maybe(yesNo) },
  signal: {
    to: id, kind: is(/^(offer|answer|candidate)$/), sdp: maybe(upTo(MAX_BYTES)),
    candidate: maybe(upTo(1024)), mid: maybe(upTo(32)), line: maybe(whole(64)),
  },
  ice: {},
  leave: {},
};

/** The checked message, with only its known fields; or { bad: 'which field' }. */
export function read(text) {
  let raw;
  try { raw = JSON.parse(text); } catch { return { bad: 'json' }; }
  if (raw === null || typeof raw !== 'object' || !Object.hasOwn(TYPES, raw.t)) return { bad: 't' };
  const msg = { t: raw.t };
  for (const [field, check] of Object.entries(TYPES[raw.t])) {
    const value = Object.hasOwn(raw, field) ? raw[field] : undefined;
    if (!check(value)) return { t: raw.t, bad: field };
    if (value !== undefined) msg[field] = value;
  }
  return msg;
}
