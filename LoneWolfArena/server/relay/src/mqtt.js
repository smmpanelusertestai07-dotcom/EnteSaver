// The small part of MQTT 3.1.1 the game speaks (scripts/cloud.gd): CONNECT (clean session, a user
// name and password), SUBSCRIBE / UNSUBSCRIBE (QoS 0, "+" and "#" filters), PUBLISH QoS 0 with or
// without retain, PINGREQ, DISCONNECT; and the relay's topic rules (okTopic, maySubscribe,
// mayPublish, mayRetain). Pure functions, tested in ../test/mqtt.test.mjs.

export const T = { CONNECT: 1, CONNACK: 2, PUBLISH: 3, SUBSCRIBE: 8, SUBACK: 9, UNSUBSCRIBE: 10, UNSUBACK: 11, PINGREQ: 12, PINGRESP: 13, DISCONNECT: 14 };

// Splits a byte buffer into whole packets: {packets: [{type, flags, body}], rest, bad}. It stops at
// the first packet over `most` (that one is still among them; what follows is not looked at).
export function split(buf, max = 1 << 20, most = Infinity) {
  const packets = [];
  let i = 0;
  while (i + 2 <= buf.length && packets.length <= most) {
    let mult = 1;
    let len = 0;
    let j = i + 1;
    let done = false;
    for (let k = 0; k < 4 && j < buf.length; k++, j++) {
      const b = buf[j];
      len += (b & 0x7f) * mult;
      mult *= 128;
      if ((b & 0x80) === 0) {
        done = true;
        j++;
        break;
      }
    }
    if (!done) {
      if (j - i - 1 >= 4) return { packets, rest: new Uint8Array(0), bad: true };
      break;
    }
    if (len > max) return { packets, rest: new Uint8Array(0), bad: true };
    if (j + len > buf.length) break;
    packets.push({ type: buf[i] >> 4, flags: buf[i] & 0x0f, body: buf.subarray(j, j + len) });
    i = j + len;
  }
  return { packets, rest: buf.subarray(i), bad: false };
}

export function packet(header, body) {
  const len = [];
  let n = body.length;
  do {
    let b = n % 128;
    n = Math.floor(n / 128);
    if (n > 0) b |= 0x80;
    len.push(b);
  } while (n > 0);
  const out = new Uint8Array(1 + len.length + body.length);
  out[0] = header;
  out.set(len, 1);
  out.set(body, 1 + len.length);
  return out;
}

const enc = new TextEncoder();
const dec = new TextDecoder('utf-8', { fatal: true });

function str(s) {
  const b = enc.encode(s);
  const out = new Uint8Array(2 + b.length);
  out[0] = b.length >> 8;
  out[1] = b.length & 0xff;
  out.set(b, 2);
  return out;
}

// Reads a length-prefixed string at o: [text, next offset] or null.
function readStr(b, o) {
  if (o + 2 > b.length) return null;
  const n = (b[o] << 8) | b[o + 1];
  if (o + 2 + n > b.length) return null;
  try {
    return [dec.decode(b.subarray(o + 2, o + 2 + n)), o + 2 + n];
  } catch {
    return null;
  }
}

// CONNECT -> {user, pass, keepAlive} or null.
export function parseConnect(b) {
  const p = readStr(b, 0);
  if (!p || p[0] !== 'MQTT' || p[1] + 4 > b.length || b[p[1]] !== 4) return null;
  const flags = b[p[1] + 1];
  const keepAlive = (b[p[1] + 2] << 8) | b[p[1] + 3];
  let o = p[1] + 4;
  const cid = readStr(b, o);
  if (!cid) return null;
  o = cid[1];
  if (flags & 0x04) {
    const wt = readStr(b, o); // a will: read past it (never used)
    if (!wt || wt[1] + 2 > b.length) return null;
    o = wt[1] + 2 + ((b[wt[1]] << 8) | b[wt[1] + 1]);
  }
  let user = '';
  let pass = '';
  if (flags & 0x80) {
    const u = readStr(b, o);
    if (!u) return null;
    user = u[0];
    o = u[1];
  }
  if (flags & 0x40) {
    const w = readStr(b, o);
    if (!w) return null;
    pass = w[0];
    o = w[1];
  }
  return { user, pass, keepAlive, clientId: cid[0] };
}

// SUBSCRIBE -> {pid, topics} / UNSUBSCRIBE (qos false) or null (also with more than `most` filters).
export function parseSub(b, qos = true, most = Infinity) {
  if (b.length < 2) return null;
  const pid = (b[0] << 8) | b[1];
  const topics = [];
  let o = 2;
  while (o < b.length) {
    const t = readStr(b, o);
    if (!t || topics.length >= most) return null;
    topics.push(t[0]);
    o = t[1] + (qos ? 1 : 0);
  }
  return topics.length ? { pid, topics } : null;
}

// PUBLISH (QoS 0) -> {topic, payload} or null.
export function parsePublish(flags, b) {
  const t = readStr(b, 0);
  if (!t) return null;
  const qos = (flags >> 1) & 3;
  const start = t[1] + (qos > 0 ? 2 : 0);
  if (start > b.length || qos > 0) return null;
  return { topic: t[0], payload: b.subarray(start), retain: (flags & 1) === 1 };
}

export const connack = (code) => packet(0x20, new Uint8Array([0, code]));
// codes: one return code per filter (0: granted at QoS 0, 0x80: refused), or how many were all granted.
export const suback = (pid, codes) =>
  packet(0x90, new Uint8Array([pid >> 8, pid & 0xff, ...(typeof codes === 'number' ? new Array(codes).fill(0) : codes)]));
export const unsuback = (pid) => packet(0xb0, new Uint8Array([pid >> 8, pid & 0xff]));
export const pingresp = () => new Uint8Array([0xd0, 0]);

export function publishPacket(topic, payload, retain = false) {
  const t = str(topic);
  const body = new Uint8Array(t.length + payload.length);
  body.set(t, 0);
  body.set(payload, t.length);
  return packet(retain ? 0x31 : 0x30, body);
}

// Whether topic matches the filter ("+": one level, "#": the rest).
export function matches(filter, topic) {
  const f = filter.split('/');
  const t = topic.split('/');
  for (let i = 0; i < f.length; i++) {
    if (f[i] === '#') return true;
    if (i >= t.length) return false;
    if (f[i] !== '+' && f[i] !== t[i]) return false;
  }
  return f.length === t.length;
}

export const ROOT = 'lonewolfarena/v1';
export const TOPIC_MAX = 200; // characters of a topic or a filter

const ID_RE = /^[0-9a-f]{32}$/; // an account id (the game server's: src/util.js ID_RE)

// The classes (the level after ROOT) whose topics belong to one account: u/<id> (what others send
// that phone), fr|fa|fm/<id>/<from> (friend requests, answers and chat lines waiting for it).
const PRIVATE = new Set(['u', 'fr', 'fa', 'fm']);
// The classes whose topics carry their writer's id: p/<id> (the player card), rm/<id> (a room's
// card), fr|fa|fm/<to>/<from>.
const CARDS = new Set(['p', 'rm']);
const LETTERS = new Set(['fr', 'fa', 'fm']);

// Any topic or filter the game uses lives under ROOT and has at most TOPIC_MAX characters. A topic
// has no wildcard; in a filter "+" is a whole level and "#" the whole last level (MQTT 3.1.1, 4.7).
export function okTopic(t, filter = false) {
  if (typeof t !== 'string' || t.length > TOPIC_MAX || !t.startsWith(ROOT + '/')) return false;
  if (t.includes('\u0000')) return false;
  const levels = t.split('/');
  for (let i = 0; i < levels.length; i++) {
    const l = levels[i];
    if (!filter) {
      if (l.includes('+') || l.includes('#')) return false;
    } else if ((l.includes('+') && l !== '+') || (l.includes('#') && (l !== '#' || i !== levels.length - 1))) {
      return false;
    }
  }
  return true;
}

// Whether account `me` may subscribe to a filter (okTopic already): one class at a time (no
// wildcard in the class level), and of the private classes only its own: u/<me>,
// fr|fa|fm/<me>/<from or +>. Anything else (the lobby, cards, rooms, groups, searches) is open.
export function maySubscribe(me, filter) {
  const s = filter.split('/');
  if (s.length < 3 || s[2] === '+' || s[2] === '#') return false;
  if (!PRIVATE.has(s[2])) return true;
  if (s[3] !== me) return false;
  return s[2] === 'u' ? s.length === 4 : s.length === 5;
}

// Whether a filter (okTopic already) has a wildcard ("+" or "#").
export const hasWildcard = (filter) => filter.includes('+') || filter.includes('#');

// THE GAMES' WILDCARDS (audit D1). The wildcard filters the released games subscribe to, the same in
// every Godot version from 1.12.0 to 1.14.1 (scripts/cloud.gd) and in the Unity port: every player
// card (p/+), every room card (rm/+), and the account's own friend requests, answers and chat lines
// (fr|fa|fm/<me>/+). Every other filter the games use has no wildcard (the lobby, u/<me>, r/<room>,
// g/<gid>, g/<gid>/v, c/<code>, gc/<2 letters>, mm/seek, mm/t<n>, mm/g<n>, rm/<me>). While the
// runtime setting relay_exact_subs is on (off by default), a filter with any other wildcard is
// refused (hub.js: SUBACK 0x80): nobody can listen to every match room (r/+), group (g/+, g/#),
// code room (c/+), search (mm/+) or the like at once.
export function gamesWildcard(me, filter) {
  if (!hasWildcard(filter)) return true;
  const s = filter.split('/');
  if (s.length === 4 && CARDS.has(s[2]) && s[3] === '+') return true;
  return s.length === 5 && LETTERS.has(s[2]) && s[3] === me && s[4] === '+';
}

// Whether account `me` may publish on a topic (okTopic already), retained or not; empty: the
// payload is empty (a retained one: the delete of the stored copy).
//   p/<id>, rm/<id>: only <id> itself;
//   fr|fa|fm/<to>/<from>: only <from>, to an account id; <to> may delete a retained one (it was
//     read, or answered);
//   any other class: anyone, never retained.
export function mayPublish(me, topic, retain, empty) {
  const s = topic.split('/');
  if (CARDS.has(s[2])) return s.length === 4 && s[3] === me;
  if (LETTERS.has(s[2])) {
    if (s.length !== 5) return false;
    if (s[4] === me) return ID_RE.test(s[3]) || (retain && empty);
    return retain && empty && s[3] === me;
  }
  return !retain;
}

// Who may write a RETAINED message (a stored one) on a topic: mayPublish's rule for retained.
export const mayRetain = (me, topic, empty) => mayPublish(me, topic, true, empty);

// The account ids a retained topic belongs to (the writer, and the receiver of a request, answer
// or chat line), or null for a topic nothing may keep.
export function retainedIds(topic) {
  const s = topic.split('/');
  if (`${s[0]}/${s[1]}` !== ROOT) return null;
  if (CARDS.has(s[2]) && s.length === 4) return [s[3]];
  if (LETTERS.has(s[2]) && s.length === 5) return [s[3], s[4]];
  return null;
}
