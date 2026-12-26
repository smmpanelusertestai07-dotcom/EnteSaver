// The Node host of the match server (design/MATCH_SERVER.txt, HOSTS AND STORAGE): one Node.js
// process holds many rooms around core/room.js, as the Cloudflare host holds one a Durable Object.
// node:http and its own WebSocket server (ws.js); the matchmaker in its process (host/mm.js); each
// room's save and the outbox of its reports in one SQLite file (store.js).
//
//   GET  /v1/match/<room id>  a WebSocket upgrade: that room's socket (a room this host does not
//                             have: KICK ROOM_CLOSED, as on Cloudflare); without one: 426. The
//                             room id alone: an unknown one costs this host nothing (the
//                             Cloudflare host wants the room pass, host/sign.js)
//   POST /v1/mm               wa-api's ask (signed with this host's key MATCH_SERVER_KEY_NODE:
//                             host/sign.js)
//   anything else             404
//
// Tickets are checked with MATCH_TICKET_KEY (host/ticket.js); with no key every ticket is refused.
// Address limits: sockets open at once and new sockets a second per address (an IPv6 address
// counts by its /64, what a provider gives one subscriber), and all sockets together. Behind a
// reverse proxy on the same machine or a private network (the TLS in front), the address is the
// last one of its X-Forwarded-For.
import { createServer, STATUS_CODES } from 'node:http';
import { BlockList, isIP } from 'node:net';
import { availableParallelism } from 'node:os';
import { basename } from 'node:path';
import { MatchRoom } from '../core/room.js';
import { ROOM_DEFAULTS, roomLimitsOf } from '../core/limits.js';
import { isPaidRoom } from '../core/netcheck.js';
import { MODE, S, KICK, encodeServer } from '../core/codec.js';
import { KEY_MIN, ticketAdmit } from '../host/ticket.js';
import { HOST_KEY, SHARED_KEY, checkSigned, hostKey } from '../host/sign.js';
import { HostMatchmaker, MAX_ASK, MM_PATH, bayStartOf, duelGunOf, openMapsOf } from '../host/mm.js';
import { OUTBOX } from '../host/report.js';
import { clock } from './desk.js';
import { Meter, choose, costOf, heard, newPlace } from './place.js';
import { NodeStore, fileOf, filesBeside } from './store.js';
import { SEARCHES } from '../host/searches.js';
import { ServerSocket, WS, checkUpgrade, switching } from './ws.js';

export const NODE = {
  PER_ADDRESS: 600,          // sockets open at once from one address, at most
  RATE: 50,                  // new sockets a second from one address, on average ...
  BURST: 400,                // ... and at once (many rooms coming back after a restart); all three as the machine's firewall has them
  SOCKETS: 8192,             // sockets open at once on the host, at most
  LINGER_MS: 120000,         // a closed room still answers a late socket with its KICK this long
  HEADERS_MS: 10000,         // an HTTP request's headers come within this ...
  REQUEST_MS: 15000,         // ... and all of it within this
};

const ROOM_ID = /^[A-Za-z0-9_-]{1,64}$/;
const PATH = /^\/v1\/match\/([^/]*)$/;
const decoder = new TextDecoder('utf-8', { fatal: true });

// a peer here is a reverse proxy: loopback or a private network
const PROXIES = new BlockList();
PROXIES.addSubnet('127.0.0.0', 8);
PROXIES.addSubnet('10.0.0.0', 8);
PROXIES.addSubnet('172.16.0.0', 12);
PROXIES.addSubnet('192.168.0.0', 16);
PROXIES.addAddress('::1', 'ipv6');
PROXIES.addSubnet('fc00::', 7, 'ipv6');

/** The address a limit counts: IPv4 as it is, IPv6 by its /64. */
export function addressKey(a) {
  if (a.startsWith('::ffff:') && isIP(a.slice(7)) === 4) return a.slice(7);
  if (isIP(a) !== 6) return a;
  const [head, tail] = a.toLowerCase().split('::');
  const h = head ? head.split(':') : [];
  const t = tail ? tail.split(':') : [];
  const groups = tail === undefined ? h : [...h, ...new Array(8 - h.length - t.length).fill('0'), ...t];
  return `${groups.slice(0, 4).map((g) => g.replace(/^0+(?=.)/, '')).join(':')}::/64`;
}

/** Who a request comes from: its peer, or the last X-Forwarded-For when the peer is a proxy. */
export function addressOf(req) {
  const peer = req.socket.remoteAddress ?? '';
  const type = isIP(peer);
  if (type && PROXIES.check(peer, type === 4 ? 'ipv4' : 'ipv6')) {
    const last = String(req.headers['x-forwarded-for'] ?? '').split(',').pop().trim();
    if (isIP(last)) return addressKey(last);
  }
  return addressKey(peer);
}

/** Sockets per address: open at once, and new ones through a bucket (now: a clock nobody sets, ms). */
export class AddressLimits {
  constructor(limits, now) {
    this.limits = limits;
    this.now = now;
    this.open = 0;
    this.by = new Map();            // address -> {open, tokens, at}
  }

  /** A new socket from addr: null when it may open (counted), else the HTTP status that refuses it. */
  take(addr) {
    const L = this.limits;
    if (this.open >= L.SOCKETS) return 503;
    const now = this.now();
    let e = this.by.get(addr);
    if (!e) this.by.set(addr, (e = { open: 0, tokens: L.BURST, at: now }));
    e.tokens = Math.min(L.BURST, e.tokens + ((now - e.at) * L.RATE) / 1000);
    e.at = now;
    if (e.open >= L.PER_ADDRESS || e.tokens < 1) return 429;
    e.tokens -= 1;
    e.open++;
    this.open++;
    return null;
  }

  release(addr) {
    const e = this.by.get(addr);
    if (e) e.open--;
    this.open--;
  }

  /** Forgets the addresses with nothing open and a full bucket (the map holds the recent ones only). */
  sweep() {
    const L = this.limits;
    const now = this.now();
    for (const [a, e] of this.by) if (e.open === 0 && e.tokens + ((now - e.at) * L.RATE) / 1000 >= L.BURST) this.by.delete(a);
  }
}

/** Answers an upgrade request with a refusal and ends its connection. */
export function refuse(socket, status, headers = {}, body = '') {
  const head = [`HTTP/1.1 ${status} ${STATUS_CODES[status]}`, 'connection: close', 'content-type: text/plain', `content-length: ${Buffer.byteLength(body)}`];
  for (const [k, v] of Object.entries(headers)) head.push(`${k}: ${v}`);
  socket.end(`${head.join('\r\n')}\r\n\r\n${body}`);
  setTimeout(() => socket.destroy(), 1000).unref();
}

export function reply(res, status, body, headers = {}) {
  res.writeHead(status, { 'content-type': 'text/plain', ...headers });
  res.end(body);
}

export function json(res, status, value) {
  res.writeHead(status, { 'content-type': 'application/json' });
  res.end(JSON.stringify(value));
}

/** At most max bytes of a request's body (null when there are more). */
function readBody(req, max) {
  const len = Number(req.headers['content-length'] ?? 0);
  if (!Number.isFinite(len) || len > max) return Promise.resolve(null);
  return new Promise((resolve, reject) => {
    const parts = [];
    let n = 0;
    req.on('data', (d) => {
      n += d.length;
      if (n > max) {
        resolve(null);
        req.pause();
        return;
      }
      parts.push(d);
    });
    req.on('end', () => resolve(new Uint8Array(Buffer.concat(parts, n))));
    req.on('error', reject);
  });
}

export const pathOf = (url) => {
  const q = url.indexOf('?');
  return q < 0 ? url : url.slice(0, q);
};

// ------------------------------------------------------------ the way in (one process here, and
// the parent of several: machine.js, whose processes hold the rooms)

/** An HTTP server with the host's time limits: request(req, res), upgrade(req, socket, head). */
export function serverOf(limits, request, upgrade) {
  const server = createServer(request);
  server.headersTimeout = limits.HEADERS_MS;
  server.requestTimeout = limits.REQUEST_MS;
  server.on('upgrade', upgrade);
  return server;
}

/** Listens: the server's address, or what went wrong. */
export function listen(server, port, host) {
  return new Promise((resolve, reject) => {
    server.once('error', reject);
    server.listen(port, host, () => {
      server.off('error', reject);
      resolve(server.address());
    });
  });
}

/**
 * An upgrade request looked at, and its address counted: {id: the room's, accept, addr}, or null
 * when it was refused here. Who gets an answer releases addr once the socket is done.
 */
export function door(req, socket, addresses, stopping) {
  socket.on('error', () => {});
  if (stopping) return refuse(socket, 503, {}, 'restarting'), null;
  const m = PATH.exec(pathOf(req.url));
  if (!m || !ROOM_ID.test(m[1])) return refuse(socket, 404, {}, 'not found'), null;
  const hs = checkUpgrade(req);
  if (!hs.accept) return refuse(socket, hs.status, hs.headers, hs.body), null;
  const addr = addressOf(req);
  const no = addresses.take(addr);
  if (no) return refuse(socket, no, { 'retry-after': '1' }, no === 429 ? 'too many from this address' : 'busy'), null;
  return { id: m[1], accept: hs.accept, addr };
}

/**
 * A socket that came through the door goes into its room (null: no such room, KICK ROOM_CLOSED).
 * accept: the door's; head: the bytes that came with the request; limits: ws.js WS; sockets: the set
 * it is in while it is open; live(): whether its room still listens; gone(): once, when it is done.
 */
export function enter(socket, { accept, head, room, limits, sockets, live, gone }) {
  socket.write(switching(accept));
  const ws = new ServerSocket(socket, {
    limits,
    onMessage: (data, text) => {
      if (room && live()) room.message(ws, data, text);
    },
    onClose: () => {
      gone();
      sockets.delete(ws);
      if (room && live()) room.closed(ws);
    },
  });
  sockets.add(ws);
  if (room) room.open(ws);
  else {
    ws.send(encodeServer({ type: S.KICK, reason: KICK.ROOM_CLOSED }));
    ws.close(4000 + KICK.ROOM_CLOSED);
  }
  ws.start(head);
}

/**
 * Every HTTP request that is no upgrade. key: MATCH_SERVER_KEY_NODE; now, log: the host's; ask(v):
 * the matchmaker's answer to one of wa-api's asks (err "bad": HTTP 400; err "off": HTTP 503, it
 * cannot be answered now); told(): what is new of the searches (host/searches.js).
 */
export async function answer(req, res, { key, now, log, ask, told }) {
  try {
    const path = pathOf(req.url);
    if (path === MM_PATH) return await answerAsk(req, res, key, now, ask, told);
    const m = PATH.exec(path);
    if (!m || !ROOM_ID.test(m[1])) return reply(res, 404, 'not found');
    if (req.method !== 'GET') return reply(res, 405, 'GET only', { allow: 'GET' });
    return reply(res, 426, 'websocket only');
  } catch (e) {
    log(`wa-match: a request failed: ${e && e.stack ? e.stack : e}`);
    if (!res.headersSent) reply(res, 500, 'error');
    else res.destroy();
  }
}

const ASK_STATUS = { bad: 400, off: 503 };

/** wa-api's POST /v1/mm: a signed ask for this host's matchmaker. */
async function answerAsk(req, res, key, now, ask, told) {
  if (req.method !== 'POST') return reply(res, 405, 'POST only', { allow: 'POST' });
  const body = await readBody(req, MAX_ASK);
  if (!body) {
    res.setHeader('connection', 'close');
    return json(res, 413, { ok: false, err: 'big' });
  }
  if (!(await checkSigned(key, req.headers, 'POST', MM_PATH, body, now()))) return json(res, 401, { ok: false, err: 'sig' });
  let v;
  try {
    v = JSON.parse(decoder.decode(body));
  } catch {
    return json(res, 400, { ok: false, err: 'bad' });
  }
  const out = await ask(v);
  const searches = told();
  if (searches) res.setHeader(SEARCHES, JSON.stringify(searches));
  return json(res, (out.ok === false && ASK_STATUS[out.err]) || 200, out);
}

/**
 * The host. ticketKey, serverKey: MATCH_TICKET_KEY and this host's MATCH_SERVER_KEY_NODE; store: a
 * NodeStore; now: the machine's clock (ms: the signatures and the rooms, which take it being set:
 * core/room.js _clock); steady: a clock nobody sets (what waits here is timed by it: an address's new
 * sockets, who searches a match); log(line); limits: NODE's numbers; ws: the sockets' (ws.js WS);
 * roomLimits: THE HIDDEN NUMBERS of its rooms (core/limits.js roomLimitsOf of ROOM_LIMITS); fullAt:
 * MATCH_FULL_AT (null: never full); measure: whether it measures how loaded and how late it is
 * (place.js: it does with fullAt).
 */
export class NodeHost {
  constructor({
    ticketKey, serverKey, store, now = () => Date.now(), steady = clock, log = (line) => console.error(line), limits = NODE, ws = WS,
    roomLimits = ROOM_DEFAULTS, fullAt = null, measure = fullAt !== null, duelGun = 'pick', open, bay,
  }) {
    this.roomLimits = roomLimits;
    this.store = store;
    this.now = now;
    this.log = log;
    this.limits = limits;
    this.wsLimits = ws;
    this.admit = ticketAdmit(ticketKey);
    this.rooms = new Map();                     // room id -> MatchRoom (a closed one lingers)
    this.timers = new Map();                    // room id -> its one timer
    this.sockets = new Set();
    this.addresses = new AddressLimits(limits, steady);
    this.fullAt = fullAt;
    this.meter = null;
    if (measure) this._measure();
    const fits = (mode, n) => this._takes(n, { br: mode === MODE.BR ? 0 : this.mm.gathering() });
    this.duelGun = duelGun;
    this.open = open;                           // (MATCH_MAPS; none: the first arena alone)
    this.mm = new HostMatchmaker((config) => this.make(config), steady, {
      duelGun, open, bay, ...(fullAt === null ? {} : { fits, full: (mode, n) => !fits(mode, n) }),
    });
    this.stopping = false;
    const way = { key: serverKey, now, log, ask: (v) => this.mm.ask(v), told: () => this.mm.told() };
    this.server = serverOf(limits, (req, res) => answer(req, res, way), (req, socket, head) => this._upgrade(req, socket, head));
    this.sweeper = setInterval(() => this.addresses.sweep(), 60000);
    this.runs = setInterval(() => this.mm.running(), 1000);
    this.runs.unref();
    this.sweeper.unref();
  }

  /** Makes every room the store has a save of again (resumed or VOID: core/room.js). */
  restore() {
    for (const [id, saved] of this.store.saves()) {
      const room = MatchRoom.restore(this._host(id), saved);
      if (room) {
        this.rooms.set(id, room);
        this.skipped?.set(room, room.lateTicks);
      } else this.store.drop(id);
    }
    if (this.store.outbox.size) this.store.send();
  }

  listen(port, host) {
    return listen(this.server, port, host);
  }

  /**
   * Makes a room (the matchmaker's call): true when made, or when this host has it already (it
   * keeps its first make, as a Cloudflare room's object does), or when it is over and its result
   * still waits in the outbox (nothing is made then: its sockets hear KICK ROOM_CLOSED).
   */
  make(config) {
    if (this.stopping) return false;
    if (this.rooms.has(config.id) || this.store.isOver(config.id)) return true;
    if (this.fullAt !== null && isPaidRoom(config.id) && !this._takes(config.maxPlayers, { paid: true })) {
      this.log('wa-match: full, and a paid room is made all the same');
    }
    let room;
    try {
      room = new MatchRoom(this._host(config.id), config);
    } catch (e) {
      this.log(`wa-match: a room could not be made: ${e && e.stack ? e.stack : e}`);
      return false;
    }
    this.rooms.set(config.id, room);
    room.start();
    return true;
  }

  /** What core/room.js gets from its host (HOSTS AND STORAGE). */
  _host(id) {
    return {
      seed: crypto.getRandomValues(new Uint32Array(4)),
      now: this.now,
      setTimer: this.meter ? this._timed(id) : (fn, ms) => {
        clearTimeout(this.timers.get(id));
        this.timers.set(id, setTimeout(fn, ms));
      },
      clearTimer: () => this._stopTimer(id),
      send: (ws, bytes) => ws.send(bytes),
      close: (ws, code) => ws.close(code),
      admit: this.admit,
      limits: this.roomLimits,
      store: this.store.room(id),
      error: (e) => this.log(`wa-match: a room failed: ${e && e.stack ? e.stack : e}`),
      done: () => this._done(id),
    };
  }

  _stopTimer(id) {
    clearTimeout(this.timers.get(id));
    this.timers.delete(id);
  }

  /** A room has closed: its save goes; it answers late sockets a while, then it is forgotten. */
  _done(id) {
    this._stopTimer(id);
    setTimeout(() => this._forget(id), this.limits.LINGER_MS).unref();
    this.store.drop(id);                        // (last: it throws while the disk is full)
  }

  _forget(id) {
    const room = this.rooms.get(id);
    if (room && room.finished) this.rooms.delete(id);
  }

  // ------------------------------------------------------------ late and full (place.js)

  /** Begins to measure: the rooms' timers from now on, and the numbers of every second. */
  _measure() {
    const { active, idle } = performance.eventLoopUtilization();
    this.meter = new Meter(active, idle);
    this.place = newPlace();
    this.skipped = new WeakMap();               // a room -> its lateTicks at the last second
    this.seconds = setInterval(() => this._second(), 1000);
    this.seconds.unref();
    this._ownTimer();
  }

  /** A room's setTimer that also looks how late its timer came. */
  _timed(id) {
    let fn = null, due = 0;
    const run = () => {
      this.meter.came(performance.now() - due);
      fn();
    };
    return (f, ms) => {
      clearTimeout(this.timers.get(id));
      fn = f;
      due = performance.now() + ms;
      this.timers.set(id, setTimeout(run, ms));
    };
  }

  /** While no room's timer runs, one of its own is looked at, ten a second. */
  _ownTimer() {
    const due = performance.now() + 100;
    this.own = setTimeout(() => {
      if (this.timers.size === 0) this.meter.came(performance.now() - due);
      this._ownTimer();
    }, 100);
    this.own.unref();
  }

  /** The matches that run here now: how many, their players on the line, and what they cost. */
  _running() {
    let rooms = 0, players = 0, sum = 0;
    for (const room of this.rooms.values()) {
      if (room.finished || room.match.result) continue;
      rooms++;
      sum += costOf(room.maxPlayers);
      for (const p of room.slots) if (p.conn) players++;
    }
    return { rooms, players, sum };
  }

  /** A second is over: the numbers of the last ten. */
  _second() {
    let skipped = 0;
    for (const room of this.rooms.values()) {
      skipped += room.lateTicks - (this.skipped.get(room) ?? 0);
      this.skipped.set(room, room.lateTicks);
    }
    const running = this._running(), { active, idle } = performance.eventLoopUtilization();
    const was = this.place.shut;
    heard(this.place, { ...this.meter.second(active, idle, skipped, running.sum), ...running });
    const { shut, late, worst } = this.place;
    if (this.fullAt === null || shut === was) return;
    this.log(shut ? `wa-match: ${late} % of its timers come late (${worst} ms at worst): no new room` : 'wa-match: on time again: new rooms');
  }

  /** Is there room for n players here now (place.js choose: paid, br)? Asked only while MATCH_FULL_AT is set. */
  _takes(n, o) {
    Object.assign(this.place, this._running());
    return choose([this.place], { n, limit: this.fullAt, ...o }) !== null;
  }

  _upgrade(req, socket, head) {
    const at = door(req, socket, this.addresses, this.stopping);
    if (at) this.enter(socket, at.id, at.accept, head, () => this.addresses.release(at.addr));
  }

  /** A socket for the room id: gone() once it is done. */
  enter(socket, id, accept, head, gone) {
    enter(socket, {
      accept, head, room: this.rooms.get(id) ?? null, limits: this.wsLimits, sockets: this.sockets, live: () => !this.stopping, gone,
    });
  }

  /**
   * Stops (SIGTERM): no new socket or ask; every room saved as it is now and its clock stopped;
   * every socket closed with 1012 (the phones come back with their tickets once a new process
   * runs: PERSISTENCE); a report on its way gets a moment; the file closed.
   */
  async stop(waitMs = 2000) {
    if (this.stopping) return;
    this.stopping = true;
    clearInterval(this.sweeper);
    clearInterval(this.runs);
    clearInterval(this.seconds);
    clearTimeout(this.own);
    this.server.close();
    for (const id of [...this.timers.keys()]) this._stopTimer(id);
    for (const room of this.rooms.values()) if (!room.finished) room.saveNow();
    for (const ws of this.sockets) ws.close(1012);
    const end = Date.now() + waitMs;          // the close frames go out, a report on its way lands
    while ((this.sockets.size || this.store.outbox.sending) && Date.now() < end) await new Promise((r) => setTimeout(r, 10));
    this.server.closeIdleConnections();
    this.store.close();
  }
}

// ------------------------------------------------------------ the one command (main.js)

const HTTPS_RE = /^https:\/\/[A-Za-z0-9.-]+(:[0-9]{1,5})?$/;
const LOCAL_RE = /^http:\/\/(127\.0\.0\.1|localhost)(:[0-9]{1,5})?$/;

/**
 * The host's settings from its environment: PORT (8080), MATCH_HOST (the address it listens on:
 * 127.0.0.1, the reverse proxy in front), MATCH_DB (the SQLite file: match.db), MATCH_API_URL
 * (wa-api's https address; http only to this machine, for tests), and the secrets
 * MATCH_TICKET_KEY and MATCH_SERVER_KEY_NODE (this host's own; until wa-api signs with a key per
 * host, the shared MATCH_SERVER_KEY when it is not set: sign.js hostKey). MATCH_FULL_AT (30 to 95):
 * no new room past this many % of a core (place.js); none: never full. MATCH_PROCS (1 to 32, or
 * auto: three quarters of the cores): so many processes (machine.js). DUEL_GUN (pick or deal): who
 * says the gun of a quick 1 v 1 (host/mm.js duelGunOf). MATCH_MAPS ("1,2"): the maps a custom room's
 * host may pick (openMapsOf). BAY_START ("12,6"): when a match on the big map begins, where MATCH_MAPS
 * opens it (bayStartOf). Throws on a value that cannot be right;
 * warnings for what is missing (the host runs, refusing what needs it, as the Cloudflare host does).
 * An optional setting is in the answer only when it is set.
 */
export function configOf(env) {
  const port = env.PORT === undefined || env.PORT === '' ? 8080 : Number(env.PORT);
  if (!Number.isInteger(port) || port < 0 || port > 65535) throw new Error('PORT: not a port number');
  const raw = String(env.MATCH_API_URL ?? '').trim().replace(/\/+$/, '');
  if (raw && !HTTPS_RE.test(raw) && !LOCAL_RE.test(raw)) throw new Error('MATCH_API_URL: wa-api\'s https address (http only to 127.0.0.1 or localhost)');
  const warnings = [];
  if (!raw) warnings.push('no MATCH_API_URL: the reports wait in the file until it is set');
  const short = (k) => typeof k !== 'string' || k.length < KEY_MIN;
  if (short(env.MATCH_TICKET_KEY)) warnings.push(`no MATCH_TICKET_KEY (${KEY_MIN} characters at least): every ticket is refused`);
  const serverKey = hostKey(env, 'node');
  if (short(serverKey)) warnings.push(`no ${HOST_KEY.node} (${KEY_MIN} characters at least): no ask is taken and no report goes`);
  else if (serverKey !== env[HOST_KEY.node]) warnings.push(`no ${HOST_KEY.node}: the shared ${SHARED_KEY} signs (give this host its own key)`);
  // THE HIDDEN NUMBERS (core/limits.js): the keys not used are named, never a value
  const roomLimits = roomLimitsOf(env.ROOM_LIMITS);
  if (roomLimits.ignored.length) warnings.push(`ROOM_LIMITS: ${roomLimits.ignored.join(', ')} not used (the code's own values instead)`);
  const config = {
    port, host: env.MATCH_HOST || '127.0.0.1', db: env.MATCH_DB || 'match.db', api: raw || null,
    ticketKey: env.MATCH_TICKET_KEY, serverKey, warnings, roomLimits,
  };
  const full = env.MATCH_FULL_AT ?? '';
  if (full !== '') {
    config.fullAt = /^[0-9]{2}$/.test(full) ? Number(full) : 0;
    if (config.fullAt < 30 || config.fullAt > 95) throw new Error('MATCH_FULL_AT: 30 to 95 (% of a core)');
  }
  if (env.DUEL_GUN) config.duelGun = duelGunOf(env.DUEL_GUN);
  if (env.MATCH_MAPS) config.open = openMapsOf(env.MATCH_MAPS);
  const bay = env.BAY_START ? bayStartOf(env.BAY_START, config.open) : null;
  if (bay) config.bay = bay;
  const procs = env.MATCH_PROCS ?? '';
  if (procs !== '') {
    config.procs = /^[0-9]{1,2}$/.test(procs) ? Number(procs) : 0;
    if (procs === 'auto') config.procs = Math.min(32, Math.max(1, Math.floor(0.75 * availableParallelism())));
    if (config.procs < 1 || config.procs > 32) throw new Error('MATCH_PROCS: 1 to 32, or auto');
  }
  return config;
}

/** The log line's word on MATCH_MAPS: nothing when it is not set. */
export const mapsWord = (open) => (open ? `; MATCH_MAPS=${open.join(',')}` : '');

/** A POST to wa-api (the outbox's way): the Response, its body read (the connection is free again). */
export const postTo = (base) => async (path, headers, body) => {
  const res = await fetch(base + path, { method: 'POST', headers, body, signal: AbortSignal.timeout(OUTBOX.TIMEOUT_MS) });
  await res.arrayBuffer().catch(() => {});
  return res;
};

/** Opens the file, makes the saved rooms again and listens: the running host. */
export async function startNodeHost(cfg, log = (line) => console.error(line)) {
  for (const w of cfg.warnings) log(`wa-match: ${w}`);
  const store = new NodeStore({ file: cfg.db, post: cfg.api ? postTo(cfg.api) : null, key: cfg.serverKey, log });
  const host = new NodeHost({
    ticketKey: cfg.ticketKey, serverKey: cfg.serverKey, store, log, roomLimits: cfg.roomLimits ?? ROOM_DEFAULTS, fullAt: cfg.fullAt ?? null,
    duelGun: cfg.duelGun, open: cfg.open, bay: cfg.bay,
  });
  host.restore();
  try {
    const left = filesBeside(cfg.db).map((i) => basename(fileOf(cfg.db, i)));
    if (left.length) log(`wa-match: ${left.join(', ')}: from a machine with more processes; their rooms and reports wait until MATCH_PROCS=1`);
  } catch (e) {
    log(`wa-match: the folder of ${basename(cfg.db)} cannot be listed (${e.code}): files of more processes would not be named here`);
  }
  const a = await host.listen(cfg.port, cfg.host);
  log(`wa-match: listening on ${a.address} port ${a.port}; ${host.rooms.size} rooms restored; DUEL_GUN=${host.duelGun}${mapsWord(host.open)}`);
  return host;
}
