// The small part of MQTT 3.1.1 the game speaks (scripts/cloud.gd): CONNECT (clean session, a user
// name and password), SUBSCRIBE / UNSUBSCRIBE (QoS 0, "+" and "#" filters), PUBLISH QoS 0 with or
// without retain, PINGREQ, DISCONNECT. Pure functions, tested in ../test/relay.test.mjs.

export const T = { CONNECT: 1, CONNACK: 2, PUBLISH: 3, SUBSCRIBE: 8, SUBACK: 9, UNSUBSCRIBE: 10, UNSUBACK: 11, PINGREQ: 12, PINGRESP: 13, DISCONNECT: 14 };

// Splits a byte buffer into whole packets: {packets: [{type, flags, body}], rest, bad}.
export function split(buf, max = 1 << 20) {
  const packets = [];
  let i = 0;
  while (i + 2 <= buf.length) {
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

// SUBSCRIBE -> {pid, topics} / UNSUBSCRIBE (qos false) or null.
export function parseSub(b, qos = true) {
  if (b.length < 2) return null;
  const pid = (b[0] << 8) | b[1];
  const topics = [];
  let o = 2;
  while (o < b.length) {
    const t = readStr(b, o);
    if (!t) return null;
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
export const suback = (pid, n) => packet(0x90, new Uint8Array([pid >> 8, pid & 0xff, ...new Array(n).fill(0)]));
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

// Who may write a RETAINED message (a stored one) on a topic: one's own card (p/<me>, rm/<me>);
// a friend request / answer / last chat line (fr|fa|fm/<to>/<from>) only as its sender, and
// either side may delete one (an empty payload). Any other retained publish is refused.
export function mayRetain(me, topic, empty) {
  const s = topic.split('/');
  if (s.length < 3 || `${s[0]}/${s[1]}` !== ROOT) return false;
  const kind = s[2];
  if ((kind === 'p' || kind === 'rm') && s.length === 4) return s[3] === me;
  if ((kind === 'fr' || kind === 'fa' || kind === 'fm') && s.length === 5) return s[4] === me || (empty && s[3] === me);
  return false;
}

// Any topic or filter the game uses lives under ROOT, has no empty level, no wildcard in a topic.
export function okTopic(t, filter = false) {
  if (typeof t !== 'string' || t.length > 200 || !t.startsWith(ROOT + '/')) return false;
  if (t.includes('\u0000')) return false;
  if (!filter && (t.includes('+') || t.includes('#'))) return false;
  return true;
}
