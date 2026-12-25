#!/usr/bin/env node
// THE CHECK of a test world (README.txt in this folder), as two phones see it, from outside:
//
//   node world/check.mjs <file with the world's address> [--wait <s>] [--seconds <s>] [--matches <n>]
//                        [--inside http://<name>:<port>] [--http <port>] [--procs <n>] [--look]
//                        [--money test]
//
// The file holds https://<host>/<gate> on its first line (or is the world.json of vps.mjs). The
// address never stands in the command, and neither the host nor the gate is ever printed.
//
//   ways in     every wrong path, gate, method and host name gets the same empty 404, on HTTP/1.1
//               and HTTP/2; no certificate for another name; port 80 answers nothing else either
//   accounts    two new test accounts (keys made here, kept in memory) say hello
//   money       buying, withdrawing, gifts and paid rooms are off, and so is the test mode
//               --money test (CLOUDFLARE.txt, WITH MONEY FOR A TEST): all of it is ON, the test mode and the cups
//               too, and it is played: both have test coins, a paid room by its code is made, joined and left
//               again, a cup with an entry and a free one take a sign-up and give it back, every coin comes
//               back. Nothing is bought there and no withdrawal is asked for
//   relay       both sign in; a line from one reaches the other; a wrong signature does not get in
//   match       a custom 1 v 1 (never the quick queue: a tester may be waiting in it), both sockets
//               joined, inputs sent and snapshots read for --seconds (12), the round trip and the
//               server's tick measured; one leaves, the other gets the result
//   processes   a match server that runs its rooms in several processes (many.yaml) says how they are;
//               one that runs in one says nothing, and then nothing of this is looked at. Two matches
//               for each process are played at once, a line for each process says its rooms, players,
//               how busy it is and how late, before and while they are played, and a process that does
//               not run, or took none of them, is named. --procs: how many there have to be
//   stored      the result is in the database (--inside: only on the machine itself, where the
//               world's own status can be asked)
//
// --wait: how long the world may take to answer first (a new certificate). --matches: that many
// matches at the same time (the load; the measures are of all of them), in the place of one, or of two
// for each process. --look: only the ways in, how the processes are and
// what the world says about money, for a look every now and then. Exit 0 when nothing failed. It
// leaves two accounts a match behind (none with --look) and touches no other player.
//
// Behind a proxy (HTTPS_PROXY) the calls go through it; what a proxy does not carry (the sockets,
// another host name) is then left out and said: the machine runs this same check on itself after
// every start (compose.yaml, the service check).
import { spawnSync } from 'node:child_process';
import { createHash, generateKeyPairSync, randomBytes, sign } from 'node:crypto';
import { readFileSync } from 'node:fs';
import http from 'node:http';
import http2 from 'node:http2';
import https from 'node:https';
import tls from 'node:tls';
import { fileURLToPath } from 'node:url';
import { C as CT, MODE, PROTO, S } from '../match/src/core/codec.js';
import { NUMBERS_V } from '../match/src/core/gen/weapons.js';
import { Phone } from '../match/load/phones.mjs';
import { ROOT, T, packet, parsePublish, publishPacket, split } from '../relay/src/mqtt.js';

const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const sha256 = (s) => createHash('sha256').update(s).digest('hex');
const ANSWER_MS = 15000;                           // one call's time at most
const PING_MS = 200;                               // a round trip is measured this often
const SHUT = new Set(['UND_ERR_SOCKET', 'ECONNRESET', 'EPIPE']);   // a line that was shut (fetch's word, and the system's two)

/** A world's address from the text of its file: {url, host, port, gate, tls}. */
export function addressOf(text) {
  let url = String(text).trim().split('\n')[0].trim();
  if (url.startsWith('{')) {
    try {
      url = JSON.parse(text).url;
    } catch {
      url = '';
    }
  }
  const m = /^(https:\/\/([a-z0-9-]+(?:\.[a-z0-9-]+)+)|http:\/\/(127\.0\.0\.1|localhost))(?::(\d{1,5}))?\/([a-z0-9]{24,40})$/.exec(url ?? '');
  if (!m) throw new Error('check: the file does not hold a world\'s address, https://<host>/<gate> (the gate: 24 to 40 of a-z 0-9)');
  const secure = m[2] !== undefined;
  return { url, host: m[2] ?? m[3], port: Number(m[4] ?? (secure ? 443 : 80)), gate: m[5], tls: secure };
}

/** median and 95th percentile (and the count) of a list of numbers. */
export function spread(list) {
  const s = Float64Array.from(list).sort();
  const at = (f) => (s.length ? s[Math.min(s.length - 1, Math.floor(f * s.length))] : NaN);
  return { n: s.length, p50: at(0.5), p95: at(0.95) };
}

// ------------------------------------------------------------ plain requests

// One request on a connection of its own: {status, headers (without the date), body}. another: a
// Host header that is not the world's.
function ask(w, method, path, { headers = {}, another = '', port = w.port, secure = w.tls, body } = {}) {
  return new Promise((resolve, reject) => {
    const lib = secure ? https : http;
    const h = { host: another || (port === (secure ? 443 : 80) ? w.host : `${w.host}:${port}`), ...headers };
    const req = lib.request({
      host: w.host, port, path, method, headers: h, servername: secure ? w.host : undefined,
      agent: new lib.Agent({ keepAlive: false, proxyEnv: w.proxied ? process.env : undefined }), timeout: ANSWER_MS,
    }, (res) => {
      const parts = [];
      res.on('data', (d) => parts.push(d));
      res.on('end', () => resolve(seen(res.statusCode, res.headers, Buffer.concat(parts))));
      res.on('error', reject);
    });
    req.on('upgrade', (res, socket) => {
      socket.destroy();
      resolve(seen(res.statusCode, res.headers, Buffer.alloc(0)));
    });
    req.on('timeout', () => req.destroy(new Error('no answer')));
    req.on('error', reject);
    req.end(body);
  });
}

const seen = (status, headers, body) => {
  const h = Object.entries(headers).filter(([k]) => k !== 'date' && k !== 'connection' && !k.startsWith(':')).sort();
  return { status, headers: Object.fromEntries(h), body };
};
const UPGRADE = () => ({ connection: 'Upgrade', upgrade: 'websocket', 'sec-websocket-version': '13', 'sec-websocket-key': randomBytes(16).toString('base64') });

/** Every wrong way in: [what, method, path, options]. */
export function wrongWays(gate) {
  const turned = gate.replace(/./g, (c) => (c === 'z' ? 'a' : c === '9' ? '0' : String.fromCharCode(c.charCodeAt(0) + 1)));
  return [
    ['the root', 'GET', '/'],
    ['the API without the gate', 'GET', '/v1/status'],
    ['a wrong gate', 'GET', `/${turned}/v1/status`],
    ['a wrong gate, a hello', 'POST', `/${turned}/v1/hello`, { body: '{}' }],
    ['a wrong gate, the relay', 'GET', `/${turned}/mqtt`, { headers: UPGRADE() }],
    ['the gate, one letter more', 'GET', `/${gate}x/v1/status`],
    ['the gate, one letter less', 'GET', `/${gate.slice(0, -1)}/v1/status`],
    ['the gate in capitals', 'GET', `/${gate.toUpperCase()}/v1/status`],
    ['the gate alone', 'GET', `/${gate}`],
    ['the gate and nothing after it', 'GET', `/${gate}/`],
    ['the gate, another path', 'GET', `/${gate}/status`],
    ['the gate, no version', 'GET', `/${gate}/v2/status`],
    ['the gate, PUT', 'PUT', `/${gate}/v1/status`, { body: '{}' }],
    ['the gate, DELETE', 'DELETE', `/${gate}/v1/status`],
    ['the gate, HEAD', 'HEAD', `/${gate}/v1/status`],
    ['the gate, OPTIONS', 'OPTIONS', `/${gate}/v1/status`],
    ['the relay without a socket', 'GET', `/${gate}/mqtt`],
    ['the relay, more path', 'GET', `/${gate}/mqtt/x`, { headers: UPGRADE() }],
    ['the relay without the gate', 'GET', '/mqtt', { headers: UPGRADE() }],
    ['a match behind the gate\'s place', 'GET', `/${turned}/v1/match/x`, { headers: UPGRADE() }],
    ['a match without a socket', 'GET', '/v1/match/x'],
    ['a match, half an upgrade', 'GET', '/v1/match/x', { headers: { connection: 'Upgrade', upgrade: 'websocket' } }],
    ['a match, POST', 'POST', '/v1/match/x', { body: '{}' }],
    ['a match, more path', 'GET', '/v1/match/x/y', { headers: UPGRADE() }],
    ['a match without a room', 'GET', '/v1/match/', { headers: UPGRADE() }],
    ['the matchmaker', 'POST', '/v1/mm', { body: '{}' }],
    ['a report of a match', 'POST', '/v1/match/report', { body: '{}' }],
    ['the processes without the gate', 'GET', '/match'],
    ['the processes under their inner name', 'GET', '/state'],
    ['the processes, a wrong gate', 'GET', `/${turned}/match`],
    ['the processes, the gate and the inner name', 'GET', `/${gate}/state`],
    ['the processes, POST', 'POST', `/${gate}/match`, { body: '{}' }],
    ['the processes, HEAD', 'HEAD', `/${gate}/match`],
    ['the processes, more path', 'GET', `/${gate}/match/x`],
  ].filter(([what]) => what !== 'the gate in capitals' || /[a-z]/.test(gate));
}

// a few of them again over HTTP/2: [status, headers, body length] each
function askH2(w, list) {
  return new Promise((resolve, reject) => {
    const c = http2.connect(`https://${w.host}:${w.port}`, { servername: w.host });
    const t = setTimeout(() => c.destroy(new Error('no answer on HTTP/2')), ANSWER_MS);
    c.on('error', reject);
    Promise.all(list.map(([method, path]) => new Promise((ok, no) => {
      const r = c.request({ ':method': method, ':path': path });
      let head = null;
      const parts = [];
      r.on('response', (h) => {
        head = h;
      });
      r.on('data', (d) => parts.push(d));
      r.on('end', () => ok(seen(head[':status'], head, Buffer.concat(parts))));
      r.on('error', no);
      r.end();
    }))).then(resolve, reject).finally(() => {
      clearTimeout(t);
      c.close();
    });
  });
}

// whether a TLS handshake under this name (or none) gets a certificate
function certificateFor(w, servername) {
  return new Promise((resolve) => {
    const s = tls.connect({ host: w.host, port: w.port, servername, rejectUnauthorized: false, timeout: ANSWER_MS }, () => {
      const cert = s.getPeerCertificate();
      s.destroy();
      resolve(Boolean(cert && Object.keys(cert).length > 0));
    });
    s.on('timeout', () => s.destroy(new Error('no answer')));
    s.on('error', () => resolve(false));
  });
}

// ------------------------------------------------------------ a phone: its account and its relay line

/** A test account that signs as the game does (src/auth.js; relay/src/hub.js for the relay). */
export class Account {
  constructor(base, name) {
    const k = generateKeyPairSync('rsa', {
      modulusLength: 2048,
      publicKeyEncoding: { type: 'spki', format: 'pem' },
      privateKeyEncoding: { type: 'pkcs8', format: 'pem' },
    });
    this.base = base;
    this.name = name;
    this.pk = k.publicKey;
    this.sk = k.privateKey;
    this.id = sha256(this.pk).slice(0, 32);
    this.last = 0;
  }

  /**
   * One signed call: the answer, with its status. When the line is shut before an answer came (a server shuts one on
   * which nothing came for some seconds, and a busy machine hears of it too late), it is asked once more, and the
   * answer says so: again.
   */
  async call(method, path, body) {
    try {
      return await this._call(method, path, body);
    } catch (e) {
      if (!SHUT.has(whyOf(e))) throw e;
      return { ...await this._call(method, path, body), again: true };
    }
  }

  async _call(method, path, body) {
    const text = method === 'GET' ? '' : JSON.stringify(body ?? {});
    const ts = Math.max(Date.now(), this.last + 1);
    this.last = ts;
    const res = await fetch(this.base + path, {
      method,
      headers: {
        'content-type': 'application/json',
        'x-wa-id': this.id,
        'x-wa-ts': String(ts),
        // (the path without the gate: the front takes it off before the server sees it)
        'x-wa-sig': sign('sha256', Buffer.from(`WA1\n${method}\n${path}\n${ts}\n${sha256(text)}`), this.sk).toString('base64'),
      },
      body: method === 'GET' ? undefined : text,
      signal: AbortSignal.timeout(ANSWER_MS),
    });
    const json = await res.json().catch(() => ({ ok: false, err: 'not json' }));
    return { status: res.status, ...json };
  }

  hello() {
    return this.call('POST', '/v1/hello', { pk: this.pk, name: this.name, ver: 'check' });
  }

  /** The relay's password: the time and its signature. */
  relayPass(sk = this.sk) {
    const ts = Date.now();
    return `${ts}.${sign('sha256', Buffer.from(`WA1\nRELAY\n/mqtt\n${ts}\n${sha256('')}`), sk).toString('base64')}`;
  }
}

const utf8 = (s) => {
  const b = Buffer.from(s);
  return [b.length >> 8, b.length & 255, ...b];
};

/** One socket to the relay, with the packets the game sends. */
export class RelayLine {
  constructor(url, account, pass) {
    this.got = [];
    this.rest = new Uint8Array(0);
    this.closed = false;
    this.ws = new WebSocket(url, ['mqtt']);
    this.ws.binaryType = 'arraybuffer';
    this.ws.onopen = () => this.ws.send(packet(0x10, Uint8Array.from([
      ...utf8('MQTT'), 4, 0xc2, 0, 60, ...utf8(`lw${randomBytes(10).toString('hex')}`), ...utf8(account.id), ...utf8(pass),
    ])));
    this.ws.onmessage = (e) => {
      const buf = new Uint8Array(this.rest.length + e.data.byteLength);
      buf.set(this.rest);
      buf.set(new Uint8Array(e.data), this.rest.length);
      const { packets, rest } = split(buf);
      this.rest = rest;
      this.got.push(...packets);
    };
    this.ws.onclose = () => {
      this.closed = true;
    };
    this.ws.onerror = () => {};
  }

  /** The next packet of a type (null: none came in time, or the socket closed). */
  async next(type, ms = 8000) {
    const end = Date.now() + ms;
    for (;;) {
      const i = this.got.findIndex((p) => p.type === type);
      if (i >= 0) return this.got.splice(i, 1)[0];
      if (this.closed || Date.now() > end) return null;
      await sleep(10);
    }
  }

  subscribe(...topics) {
    this.ws.send(packet(0x82, Uint8Array.from([0, 1, ...topics.flatMap((t) => [...utf8(t), 0])])));
    return this.next(T.SUBACK);
  }

  publish(topic, text) {
    this.ws.send(publishPacket(topic, Buffer.from(text)));
  }

  close() {
    this.ws.close();
  }
}

// ------------------------------------------------------------ a match

/** The load test's honest phone (match/load/phones.mjs), which also measures its round trip. */
export class Player extends Phone {
  constructor(o) {
    super(o);
    this.trips = [];
    this.asked = new Map();
    this.nextAsk = 0;
  }

  send(msg) {
    if (msg.type === CT.PING) this.asked.set(msg.time, performance.now());
    super.send(msg);
  }

  pump(now) {
    super.pump(now);
    if (this.live && now >= this.nextAsk) {
      this.nextAsk = now + PING_MS;
      this.send({ type: CT.PING, time: Math.floor(now * 16) >>> 0 });
    }
  }

  _got(bytes, now) {
    if (bytes[0] === S.PONG) {
      const time = new DataView(bytes.buffer, bytes.byteOffset).getUint32(1, true);
      if (this.asked.has(time)) this.trips.push(now - this.asked.get(time));
      this.asked.delete(time);
    }
    super._got(bytes, now);
  }
}

/** Why a call did not come through, in a word: what lies deepest under the error. */
function whyOf(e) {
  let code = '';
  for (let x = e; x; x = x.cause) {
    const no = /Proxy response \((\d+)\)/.exec(x.message);
    if (no) return `this network's proxy ${no[1] < 500 ? 'does not let the name through' : 'does not reach it'}: HTTP ${no[1]}`;
    if (typeof x.code === 'string') code = x.code;
  }
  return code || e.message;
}

async function until(cond, ms) {
  const end = performance.now() + ms;
  while (!cond()) {
    if (performance.now() > end) return false;
    await sleep(15);
  }
  return true;
}

/**
 * Two accounts' seats in a custom 1 v 1 of their own: [seat a, seat b], or the answer that was wrong. A
 * server that is full is asked again for so many ms, every three seconds: each of the two makes two calls
 * then, and the API takes 60 a minute from an account (RATE in src/config.js).
 */
export async function seatsOf(a, b, ms = 0) {
  for (const end = Date.now() + ms; ; await sleep(3000)) {
    const s = await seatsNow(a, b);
    if (s.wrong?.err !== 'full' || Date.now() >= end) return s;
  }
}

async function seatsNow(a, b) {
  const at = { q: `check-${randomBytes(6).toString('hex')}`, proto: PROTO, numbers: NUMBERS_V };
  const ask = (who, more) => who.call('POST', '/v1/match/ticket', { ...at, ...more });
  const room = await ask(a, { code: 'new', team: 0 });
  if (!room.ok || !/^\d{6}$/.test(room.code ?? '')) return { wrong: room };
  const joined = await ask(b, { code: room.code, team: 1 });
  if (!joined.ok || joined.members?.length !== 2) return { wrong: joined };
  const one = await ask(a, { code: room.code, start: true });
  const two = await ask(b, { code: room.code });
  if (!one.ticket || !two.ticket || one.room !== two.room) return { wrong: one.ticket ? two : one };
  return { seats: [one, two] };
}

/** One match played by two phones for some seconds, then left by the first: what they saw. */
export async function playMatch(seats, seconds, seed = 1) {
  const players = seats.map((s, i) => new Player({ url: s.url, ticket: s.ticket, slot: s.slot, seed: seed * 10 + i }));
  const [a, b] = players;
  let pump = null;
  const out = { joined: false, fight: false, result: null, team: seats[1].team, trips: [], ticks: [], snaps: 0, missed: 0, inputs: 0, players };
  try {
    await Promise.all(players.map((p) => p.open()));
    for (const p of players) p.hello();
    out.joined = await until(() => players.every((p) => p.welcome || p.kick !== null), 10000) && players.every((p) => p.kick === null);
    if (!out.joined) return out;
    pump = setInterval(() => {
      const t = performance.now();
      for (const p of players) p.pump(t);
    }, 4);
    for (const p of players) p.ready();
    await until(() => players.every((p) => p.lastSnap >= 0), 10000);
    await sleep(500);                                // (the first second of a room is not its usual one)
    for (const p of players) {
      p.window(true);
      p.trips = [];
    }
    await sleep(seconds * 1000);
    for (const p of players) p.keepSpots = false;
    out.fight = players.some((p) => p.round !== null);
    for (const p of players) {
      out.trips.push(...p.trips);
      for (let i = 1; i < p.nSpots; i++) out.ticks.push((p.at[i] - p.at[i - 1]) / (p.tk[i] - p.tk[i - 1]));
      out.snaps += p.c.snaps;
      out.missed += p.c.missed;
      out.inputs += p.c.up;
    }
    a.leave();
    await until(() => b.result !== null || b.code !== null, 10000);
    out.result = b.result;
    return out;
  } finally {
    clearInterval(pump);
    for (const p of players) p.close();
  }
}

// ------------------------------------------------------------ the processes of the match server

/** What the match server says of its processes (its GET /state): null when it runs in one and says nothing. */
async function stateOf(w) {
  const r = await ask(w, 'GET', `/${w.gate}/match`);
  if (r.status === 404) return null;
  if (r.status !== 200) throw new Error(`HTTP ${r.status}`);
  let s = null;
  try {
    s = JSON.parse(r.body);
  } catch {
    // (said below)
  }
  const whole = (x) => Number.isInteger(x) && x >= 0;
  if (s?.v !== 1 || !Array.isArray(s.procs) || !s.procs.length || !s.procs.every((p) => [p?.n, p?.rooms, p?.players].every(whole) && typeof p.state === 'string')) throw new Error('an answer that does not read');
  return s;
}
const lasting = (p) => p.state !== 'drain';         // (one that drains only ends its last rooms, after an update)
const HOW = { start: ', it is starting', late: ', it comes late and takes no new room for now', drain: ', it ends its last rooms' };
const lineOf = (p) => `      process ${p.n}: ${p.rooms} room${p.rooms === 1 ? '' : 's'}, ${p.players} player${p.players === 1 ? '' : 's'}, busy ${p.busy} %, late ${p.late} %, commit ${String(p.commit ?? '').slice(0, 12) || 'not known'}${HOW[p.state] ?? ''}`;

// ------------------------------------------------------------ the check

/**
 * The whole check of the world at w (addressOf). say(line); options: wait, seconds, matches, inside,
 * httpPort, procs, look, money (a world with money for a test); patience: for so many ms it is waited for processes that take no new room at the
 * moment. Resolves to {ok, failed, left, trip, tick, ...}.
 */
export async function check(w, { say = console.log, wait = 0, seconds = 12, matches, inside = '', httpPort = 80, proxied = false, procs = 0, look = false, patience = 60000, money = false } = {}) {
  w = { ...w, proxied };
  const out = { ok: false, failed: [], left: [], trip: null, tick: null };
  // (whatever an error says: never the host, the gate, an address)
  const veil = (s) => String(s).replaceAll(w.gate, '<gate>').replaceAll(w.host, '<host>').replace(/\b\d{1,3}(\.\d{1,3}){3}\b/g, '<address>');
  const step = (name, ok, detail = '') => {
    say(`${ok ? 'PASS' : 'FAIL'}  ${name}${detail ? `  (${veil(detail)})` : ''}`);
    if (!ok) out.failed.push(name);
    return ok;
  };
  const skip = (name, why) => {
    say(`SKIP  ${name}  (${why})`);
    out.left.push(name);
  };
  const show = (r) => (r?.ok ? '' : `HTTP ${r?.status} ${r?.err ?? ''}`);
  const ways = async (name, fn) => {
    try {
      return await fn();
    } catch (e) {
      step(name, false, whyOf(e));
      return null;
    }
  };

  // ---- up
  const t0 = Date.now();
  const get = async (url) => {
    const res = await fetch(url, { signal: AbortSignal.timeout(ANSWER_MS) });
    const body = await res.json().catch(() => null);
    return res.status === 200 ? body : Promise.reject(new Error(`HTTP ${res.status}`));
  };
  let st = null;
  let last = '';
  for (;;) {
    try {
      if (inside) await get(`${inside}/alive`);
      st = await get(`${w.url}/v1/status`);
    } catch (e) {
      last = whyOf(e);
    }
    if (st || Date.now() - t0 > wait * 1000) break;
    await sleep(2000);
  }
  if (!step('the world answers', st?.ok === true, st ? `after ${Math.round((Date.now() - t0) / 1000)} s` : last)) return out;

  // (what the match server says of its processes, when it has several. One that is only starting is waited for:
  // until all of them are there, it cannot say of a match room that it does not know it)
  let has = null;
  let silent = null;                                // (why it says nothing)
  let dead = [];
  try {
    for (const end = Date.now() + patience; ; await sleep(1000)) {
      has = await stateOf(w);
      dead = has?.procs.filter((p) => p.state === 'start') ?? [];
      if (!dead.length || Date.now() >= end) break;
    }
  } catch (e) {
    silent = e;
  }

  // ---- the ways in
  await ways('every wrong way in: the same empty 404', async () => {
    const list = wrongWays(w.gate).filter(([, , , o]) => !(proxied && o?.headers));
    const want = await ask(w, 'GET', '/nothing');
    const same = (r) => r.status === 404 && r.body.length === 0 && JSON.stringify(r.headers) === JSON.stringify(want.headers);
    const got = [];
    for (const [what, method, path, o] of list) {
      const r = await ask(w, method, path, o);
      if (method === 'HEAD') r.headers = { ...want.headers, ...r.headers };   // (an answer to HEAD may leave its length out)
      got.push([what, r]);
    }
    if (!proxied) got.push(['another host name', await ask(w, 'GET', `/${w.gate}/v1/status`, { another: 'world.example' })]);
    const bad = got.filter(([, r]) => !same(r)).map(([what, r]) => `${what}: ${r.status}, ${r.body.length} bytes`);
    step('every wrong way in: the same empty 404', same(want) && bad.length === 0, bad.length ? bad.join('; ') : `${got.length + 1} requests`);
    const mute = (r) => !['server', 'via', 'x-powered-by', 'alt-svc'].some((h) => h in r.headers);
    // (the right ways in as well; a match room that is not there takes the socket and says so in it)
    const good = [await ask(w, 'GET', `/${w.gate}/v1/status`)];
    if (!proxied) {
      good.push(await ask(w, 'GET', `/${w.gate}/mqtt`, { headers: { ...UPGRADE(), 'sec-websocket-protocol': 'mqtt' } }));
      good.push(await ask(w, 'GET', '/v1/match/nobody', { headers: UPGRADE() }));
    }
    const big = await ask(w, 'POST', `/${w.gate}/v1/hello`, { body: Buffer.alloc(70000, 32), headers: { 'content-type': 'application/json' } });
    step('a body of more than 64 KB is refused', big.status === 413 && big.body.length === 0, `HTTP ${big.status}`);
    const open = (r, i) => r.status === (i ? 101 : 200) || (i === 2 && r.status === 503 && dead.length > 0);
    step('the right ways in are open', good.every(open), good.map((r) => r.status).join(', '));
    step('no answer says what gave it', [want, big, ...good].every(mute), `headers ${[...new Set([want, big, ...good].flatMap((r) => Object.keys(r.headers)))].join(', ')}`);
  });
  if (!w.tls) skip('HTTP/2 and the certificate', 'this address has no TLS');
  else if (proxied) skip('HTTP/2, the certificate and port 80', 'this network\'s proxy is in between');
  else {
    await ways('HTTP/2 the same way', async () => {
      const want = await ask(w, 'GET', '/nothing');
      const [yes, ...no] = await askH2(w, [['GET', `/${w.gate}/v1/status`], ['GET', '/'], ['GET', `/${w.gate}/mqtt`], ['PUT', `/${w.gate}/v1/status`], ['POST', '/v1/mm']]);
      step('HTTP/2 the same way', yes.status === 200 && no.every((r) => r.status === 404 && r.body.length === 0 && JSON.stringify(r.headers) === JSON.stringify(want.headers)));
    });
    const [other, none] = [await certificateFor(w, 'world.example'), await certificateFor(w, '')];
    step('no certificate for another name, or for none', !other && !none);
    await ways('port 80 opens nothing', async () => {
      const r = [await ask(w, 'GET', '/', { port: httpPort, secure: false }), await ask(w, 'GET', `/${w.gate}/v1/status`, { port: httpPort, secure: false })];
      step('port 80 opens nothing', r.every((x) => x.status === 404 && x.body.length === 0 && !('server' in x.headers) && !('location' in x.headers)), r.map((x) => x.status).join(', '));
    });
  }

  // ---- money and accounts
  const f = st.cfg?.features ?? {};
  if (money) {
    for (const end = Date.now() + STALE_MS; notOn(st).length && Date.now() < end; await sleep(3000)) st = await get(`${w.url}/v1/status`).catch(() => st);
    const off = notOn(st);
    step('money is ON for a test: buying, withdrawing, gifts, paid rooms, the cups, and the test mode', off.length === 0, off.length ? `not there: ${off.join(', ')}` : 'packs of 10 real rupees at most, and the lobby says so');
  } else step('money is off, and so is the test mode', st.test_mode === false && ['buy', 'withdraw', 'gift', 'paid'].every((k) => f[k] === false), `features ${Object.keys(f).filter((k) => f[k]).join(', ') || 'none'} on`);
  // ---- the processes of the match server, when it has several
  const count = has ? has.procs.filter(lasting).length : 1;
  const not = dead.map((p) => `process ${p.n} does not run${p.deaths > 0 ? `: it ended ${p.deaths} time${p.deaths === 1 ? '' : 's'} so far` : ''}`).join('; ');
  if (silent) step('what the match server says of its processes', false, whyOf(silent));
  else if (procs) step(`the match server runs in ${procs} process${procs === 1 ? '' : 'es'}`, has !== null && count === procs && !not, has ? `it says ${count}${not ? `, but ${not}` : ''}` : 'it runs in one and says nothing of processes');
  else if (not) step('every process of the match server runs', false, not);
  if (has) say(`      ${count} process${count === 1 ? ' holds' : 'es hold'} the rooms; one that is ${has.full_at} % busy counts as full`);
  if (look || proxied) for (const p of has?.procs ?? []) say(lineOf(p));
  if (look) {
    out.ok = out.failed.length === 0;
    return out;
  }
  matches ??= has ? 2 * count : 1;
  const pairs = [];
  await ways('two new accounts say hello', async () => {
    const answers = [];
    for (let i = 0; i < matches; i++) {
      const pair = [new Account(w.url, `CHECK A${i || ''}`), new Account(w.url, `CHECK B${i || ''}`)];
      for (const p of pair) answers.push(await p.hello());
      pairs.push(pair);
    }
    // (one that was asked for again may be there since the first time, whose answer was lost)
    const bad = answers.find((r) => !r.ok || (r.fresh !== true && !r.again));
    step(matches === 1 ? 'two new accounts say hello' : `${2 * matches} new accounts say hello`, !bad, bad ? show(bad) : '');
    if (bad) pairs.length = 0;
  });
  if (pairs.length === 0) return out;
  const [A, B] = pairs[0];
  if (money) await playMoney(A, B, { ways, step, show, say });
  else await ways('buying, withdrawing, a gift and a paid room are refused', async () => {
    const r = [];
    for (const [path, what] of [['/v1/buy', 'buy'], ['/v1/withdraw', 'withdraw'], ['/v1/gift', 'gift'], ['/v1/t/create', 'paid']]) {
      const x = await A.call('POST', path, {});
      r.push(x.status === 403 && x.err === 'off' && x.what === what);
    }
    step('buying, withdrawing, a gift and a paid room are refused', r.every(Boolean), r.join(', '));
  });

  if (proxied) {
    skip('the relay and the match', 'this network\'s proxy passes no WebSocket: the machine\'s own check has them');
    out.ok = out.failed.length === 0;
    return out;
  }

  // ---- the relay
  await ways('the relay: a line from one reaches the other', async () => {
    const url = `${w.url.replace(/^http/, 'ws')}/mqtt`;
    const [a, b] = [new RelayLine(url, A, A.relayPass()), new RelayLine(url, B, B.relayPass())];
    const in2 = [await a.next(T.CONNACK), await b.next(T.CONNACK)];
    if (step('the relay: both sign in', in2.every((p) => p?.body[1] === 0))) {
      const mine = await b.subscribe(`${ROOT}/u/${B.id}`);
      const his = await a.subscribe(`${ROOT}/u/${B.id}`);
      step('the relay: each may hear its own line only', mine?.body[2] === 0 && his?.body[2] === 0x80);
      let all = await b.subscribe(`${ROOT}/r/+`);
      for (const end = Date.now() + STALE_MS; all?.body[2] === 0 && Date.now() < end; all = await b.subscribe(`${ROOT}/r/+`)) await sleep(3000);
      step('the relay: nobody may hear every room at once', all?.body[2] === 0x80);
      const text = `check ${randomBytes(8).toString('hex')}`;
      const t = performance.now();
      a.publish(`${ROOT}/u/${B.id}`, text);
      const p = await b.next(T.PUBLISH);
      const m = p && parsePublish(p.flags, p.body);
      step('the relay: a line from one reaches the other', Boolean(m) && Buffer.from(m.payload).toString() === text, m ? `${(performance.now() - t).toFixed(1)} ms` : 'nothing came');
    }
    const c = new RelayLine(url, A, A.relayPass(B.sk));
    const no = await c.next(T.CONNACK);
    step('the relay: a wrong signature does not get in', no === null || no.body[1] !== 0);
    for (const x of [a, b, c]) x.close();
  });

  // ---- the matches
  let before = null;
  if (inside) await ways('the world\'s own counts', async () => (before = await get(`${inside}/counts`)));
  // which process took a room since the last look: its rooms (or its players) have become more
  const took = new Set();
  let seen0 = null;
  let most = null;                                  // the look with the most players
  let blind = null;                                 // why a look during the matches came to nothing
  const lookAt = async () => {
    const s = has && await stateOf(w);
    if (!s) return;
    const sum = (x) => x.procs.reduce((n, p) => n + p.players, 0);
    for (const p of seen0 ? s.procs : []) {
      const last = seen0.procs.find((x) => x.n === p.n);
      if (last && (p.rooms > last.rooms || p.players > last.players)) took.add(p.n);
    }
    if (seen0 && (!most || sum(s) >= sum(most))) most = s;
    seen0 = s;
  };
  // (that is no reason to say nothing of the matches: it is said for itself, after them)
  const glance = () => lookAt().catch((e) => {
    blind ??= e;
  });
  if (has) {
    await ways('what the match server says of its processes', async () => {
      // (one that a busy machine makes late takes its rooms a little later; what does not run was waited for above)
      for (const end = Date.now() + (dead.length ? 0 : patience); ; await sleep(1000)) {
        await lookAt();
        if (seen0?.procs.filter(lasting).every((p) => p.state === 'on') || Date.now() > end) break;
      }
      say('      before the matches:');
      for (const p of seen0?.procs ?? []) say(lineOf(p));
      took.clear();
      most = null;
    });
  }
  const seats = [];                                 // those of each match that was made
  await ways('the match', async () => {
    for (const [a, b] of pairs) {
      // (a process that came late takes no room for ten seconds: a player tries again too)
      const s = await seatsOf(a, b, has ? patience : 0);
      if (!s.seats) {
        step('a ticket for each of two players', false, show(s.wrong));
        return;
      }
      seats.push(s.seats);
      await glance();
    }
    step('a ticket for each of two players', true, matches === 1 ? '' : `${matches} matches`);
    const to = `wss://${w.host}${w.port === 443 ? '' : `:${w.port}`}/v1/match/`.replace(/^wss/, w.tls ? 'wss' : 'ws');
    step('the seats are on this world\'s own address', seats.flat().every((s) => s.url.startsWith(to) && !s.url.includes(w.gate)));
    let playing = true;
    const looks = has ? (async () => {
      for (; playing; await sleep(1000)) await glance();
    })() : null;
    const played = await Promise.all(seats.map((s, i) => playMatch(s, seconds, i + 1))).finally(() => (playing = false));
    await looks;
    const all = (k) => played.flatMap((p) => p[k]);
    step('both sockets joined', played.every((p) => p.joined), played.filter((p) => !p.joined).map((p) => `KICK ${p.players.map((x) => x.kick)}, closed ${p.players.map((x) => x.code)}`).join('; '));
    const [snaps, missed, inputs] = ['snaps', 'missed', 'inputs'].map((k) => all(k).reduce((x, y) => x + y, 0));
    step('inputs sent, snapshots received', played.every((p) => p.snaps > 20 * seconds && p.fight), `${inputs} messages up, ${snaps} snapshots down, ${missed} missed, in ${seconds} s`);
    out.trip = spread(all('trips'));
    out.tick = spread(all('ticks'));
    out.missed = missed;
    out.snaps = snaps;
    out.sent = inputs;
    step('one leaves, the other wins', played.every((p) => p.result?.reason === 1 && p.result.winner === p.team), played.map((p) => (p.result ? `winner ${p.result.winner}, reason ${p.result.reason}` : 'no result'))[0]);
    if (out.trip.n > 0) say(`      round trip of the match socket: median ${out.trip.p50.toFixed(1)} ms, 95 in 100 within ${out.trip.p95.toFixed(1)} ms (${out.trip.n} measured)`);
    if (out.tick.n > 0) say(`      the server's tick as the phones see it: median ${out.tick.p50.toFixed(1)} ms, 95 in 100 within ${out.tick.p95.toFixed(1)} ms (60 a second is 16.7)`);
  });
  if (blind) step('what the match server says of its processes during the matches', false, whyOf(blind));
  else if (has && most) {
    const made = seats.length;
    const all = `${made} match${made === 1 ? '' : 'es'}`;
    say(made < matches ? `      only ${made} of the ${matches} matches ${made === 1 ? 'was' : 'were'} made:` : `      while ${made === 1 ? 'the match is' : `the ${all} are`} played:`);
    for (const p of most.procs) say(lineOf(p));
    const none = most.procs.filter((p) => lasting(p) && !took.has(p.n));
    // (a room goes to the emptiest process: one with more players than those that took one is only fuller)
    const fullest = Math.max(0, ...most.procs.filter((p) => took.has(p.n)).map((p) => p.players));
    const wrong = none.filter((p) => p.players <= fullest);
    const what = `every ${none.length > wrong.length ? 'emptier ' : ''}process of the match server took a room`;
    if (made < count) skip(what, `${all} ${made === 1 ? 'is' : 'are'} too few for ${count} processes`);
    else if (!wrong.length) step(what, true, `${all} on ${count}`);
    else for (const p of wrong) step(`process ${p.n} of the match server took no room`, false, `${all} went to the others${HOW[p.state] ?? ''}`);
  }
  if (!inside) skip('the result is stored', 'only the machine itself can ask the database');
  else if (before) {
    await ways('the result is stored', async () => {
      let now = null;
      const end = Date.now() + 45000;                // (a report that did not get through goes again after 30 s: match/src/host/report.js)
      do {
        now = await get(`${inside}/counts`);
        if (now.matches >= before.matches + matches) break;
        await sleep(300);
      } while (Date.now() < end);
      step('the result is stored', now.matches >= before.matches + matches, `matches ${before.matches} -> ${now.matches}, accounts ${now.accounts}`);
    });
  }
  out.ok = out.failed.length === 0;
  return out;
}

// ------------------------------------------------------------ a world with money for a test

const MONEY_PARTS = ['buy', 'withdraw', 'gift', 'paid'];
const STALE_MS = 45000;                            // a setting that was just changed is known everywhere after 30 s
const ENTRY = 10;                                  // the entry of the cups with one (cf_operator.js)

/** What is not on in the status of a world with money for a test ([]: all of it is). */
export function notOn(st) {
  const cfg = st?.cfg ?? {};
  const packs = Array.isArray(cfg.packs) ? cfg.packs : [];
  return [
    ...MONEY_PARTS.filter((k) => cfg.features?.[k] !== true), ...(cfg.cups === true ? [] : ['cups']), ...(cfg.notes === true ? [] : ['the INBOX']), ...(st?.test_mode === true ? [] : ['the test mode']),
    // (what is bought there costs real rupees: nothing above ten of them, and the text on the lobby says so)
    ...(packs.length && packs.every((p) => Number(p.inr) > 0 && Number(p.inr) <= 10) ? [] : ['packs of 10 rupees at most']),
    ...(/REAL MONEY/.test(cfg.notice ?? '') ? [] : ['the notice that buying takes real money']),
  ];
}

/** Money as two new players use it: every coin that goes comes back. The rest: as in check(). */
async function playMoney(A, B, { ways, step, show, say }) {
  const need = (r, what) => {
    if (!r.ok) throw new Error(`${what}: ${show(r)}`);
    return r;
  };
  const coins = async (p) => need(await p.call('GET', '/v1/me'), 'GET /v1/me').coins;
  await ways('both have test coins', async () => {
    const c = [await coins(A), await coins(B)];
    step('both have test coins', c.every((n) => n >= ENTRY), c.join(' and '));
  });
  await ways('buying, withdrawing and gifts are open', async () => {
    // (each is asked for something that is not on offer: nothing begins, and the answer is not "off")
    const r = [await A.call('POST', '/v1/buy', { pack: 'none' }), await A.call('POST', '/v1/withdraw', {}), await A.call('GET', '/v1/gift/limits')];
    const key = r[0].status !== 501;
    step('buying, withdrawing and gifts are open', (r[0].status === 400 || !key) && r[1].status === 400 && r[2].ok === true, r.map((x) => show(x) || 'yes').join(', '));
    say(key ? '      a key of the gateway is there; only a real purchase shows whether it is right (1 rupee is enough)' : '      NOTE: the gateway\'s key is not there yet, and buying answers "soon" (CLOUDFLARE.txt, WITH MONEY FOR A TEST)');
  });
  await ways('the INBOX is there', async () => {
    const { inbox } = need(await A.call('GET', '/v1/lobby'), 'GET /v1/lobby');
    step('the INBOX is there', Number.isInteger(inbox?.unread), inbox ? `${inbox.unread} unread` : 'the lobby\'s answer has none');
  });
  const room = 'a paid room by its code: made, joined, left, and every coin back';
  await ways(room, async () => {
    const before = [await coins(A), await coins(B)];
    const code = String(100000 + randomBytes(4).readUInt32LE() % 900000);
    const { tid } = need(await A.call('POST', '/v1/t/create', { code, name: 'CHECK', size: 1, fee: 5, public: false, app: 'unity' }), 'make it');
    try {
      const { list } = need(await B.call('GET', `/v1/t/open?code=${code}`), 'look for its code');
      const there = list.some((t) => t.tid === tid);
      const paid = need(await B.call('POST', `/v1/t/${tid}/join`, { app: 'unity' }), 'join it').coins;
      const back = need(await B.call('POST', `/v1/t/${tid}/leave`), 'leave it').coins;
      const end = need(await A.call('POST', `/v1/t/${tid}/cancel`), 'close it').coins;
      step(room, there && paid === before[1] - 5 && back === before[1] && end === before[0], `${before[1]} -> ${paid} -> ${back} coins`);
    } catch (e) {
      await A.call('POST', `/v1/t/${tid}/cancel`).catch(() => {});
      throw e;
    }
  });
  await ways('the next cups are on the list, free ones and ones with an entry', async () => {
    const { list, now } = need(await A.call('GET', '/v1/cups'), 'GET /v1/cups');
    const next = list.filter((c) => c.start > (now ?? Date.now()) && ['sign', 'check', 'set'].includes(c.phase));
    const of = (entry) => next.findLast((c) => c.entry === entry);
    if (!step('the next cups are on the list, free ones and ones with an entry', Boolean(of(0) && of(ENTRY)), `${next.length} to come`)) return;
    for (const [p, c, what] of [[A, of(ENTRY), 'a cup with an entry: signed up, left, and every coin back'], [B, of(0), 'a free cup: signed up and left']]) {
      await ways(what, async () => {
        const before = await coins(p);
        const mine = async (r, how) => [need(r, how).me?.st, await coins(p)];
        const into = await mine(await p.call('POST', `/v1/cup/${c.cid}/join`), 'sign up');
        const out = await mine(await p.call('POST', `/v1/cup/${c.cid}/leave`), 'leave');
        step(what, into.join() === `in,${before - c.entry}` && out.join() === `left,${before}`, `${before} -> ${into[1]} -> ${out[1]} coins`);
      });
    }
  });
}

// ------------------------------------------------------------ the command

async function main() {
  const args = process.argv.slice(2);
  const o = {};
  let file = '';
  const usage = (why) => {
    console.log(`${why}\nusage: node world/check.mjs <file with the world's address> [--wait <s>] [--seconds <s>] [--matches <n>] [--inside <address>] [--http <port>] [--procs <n>] [--look] [--money test]`);
    process.exit(2);
  };
  for (let i = 0; i < args.length; i++) {
    const n = { '--wait': 'wait', '--seconds': 'seconds', '--matches': 'matches', '--http': 'httpPort', '--procs': 'procs' }[args[i]];
    if (n) {
      o[n] = Number(args[++i]);
      if (!Number.isInteger(o[n]) || o[n] < 0 || o[n] > 65535) usage(`${args[i - 1]} needs a whole number`);
    } else if (args[i] === '--look') o.look = true;
    else if (args[i] === '--money') o.money = args[++i] === 'test' || usage('--money is test (without the word: money is off)');
    else if (args[i] === '--inside') o.inside = args[++i] ?? usage('--inside needs an address');
    else if (args[i].startsWith('--') || file) usage(`what is ${args[i].startsWith('--') ? args[i] : 'the second file'}?`);
    else file = args[i];
  }
  if (!file) usage('which world?');
  if (/^(https?|wss?):/.test(file)) usage('the address stays out of the command: put it into a file');
  const w = addressOf(readFileSync(file, 'utf8'));
  // Node's fetch looks at HTTPS_PROXY only when it is told to at its start
  const proxied = w.tls && Boolean(process.env.HTTPS_PROXY ?? process.env.https_proxy);
  if (proxied && process.env.NODE_USE_ENV_PROXY !== '1') {
    const r = spawnSync(process.execPath, ['--disable-warning=UNDICI-EHPA', ...process.argv.slice(1)], { stdio: 'inherit', env: { ...process.env, NODE_USE_ENV_PROXY: '1' } });
    process.exit(r.status ?? 1);
  }
  const t0 = Date.now();
  const r = await check(w, { ...o, proxied });
  console.log(`${r.ok ? 'THE WORLD IS GOOD' : `NOT GOOD: ${r.failed.join('; ') || 'it does not answer'}`}${r.left.length ? ` (not looked at here: ${r.left.join('; ')})` : ''} in ${Math.round((Date.now() - t0) / 1000)} s`);
  process.exit(r.ok ? 0 : 1);
}

if (process.argv[1] && fileURLToPath(import.meta.url) === process.argv[1]) await main();
