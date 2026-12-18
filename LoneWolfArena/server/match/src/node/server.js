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
import { MatchRoom } from '../core/room.js';
import { ROOM_DEFAULTS, roomLimitsOf } from '../core/limits.js';
import { S, KICK, encodeServer } from '../core/codec.js';
import { KEY_MIN, ticketAdmit } from '../host/ticket.js';
import { HOST_KEY, SHARED_KEY, checkSigned, hostKey } from '../host/sign.js';
import { HostMatchmaker, MAX_ASK, MM_PATH } from '../host/mm.js';
import { OUTBOX } from '../host/report.js';
import { NodeStore } from './store.js';
import { ServerSocket, WS, checkUpgrade, switching } from './ws.js';

export const NODE = {
  PER_ADDRESS: 256,          // sockets open at once from one address, at most
  RATE: 20,                  // new sockets a second from one address, on average ...
  BURST: 200,                // ... and at once (a whole room coming back after a restart)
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

/** Sockets per address: open at once, and new ones through a bucket. */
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

function refuse(socket, status, headers = {}, body = '') {
  const head = [`HTTP/1.1 ${status} ${STATUS_CODES[status]}`, 'connection: close', 'content-type: text/plain', `content-length: ${Buffer.byteLength(body)}`];
  for (const [k, v] of Object.entries(headers)) head.push(`${k}: ${v}`);
  socket.end(`${head.join('\r\n')}\r\n\r\n${body}`);
  setTimeout(() => socket.destroy(), 1000).unref();
}

function reply(res, status, body, headers = {}) {
  res.writeHead(status, { 'content-type': 'text/plain', ...headers });
  res.end(body);
}

function json(res, status, value) {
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

const pathOf = (url) => {
  const q = url.indexOf('?');
  return q < 0 ? url : url.slice(0, q);
};

/**
 * The host. ticketKey, serverKey: MATCH_TICKET_KEY and this host's MATCH_SERVER_KEY_NODE; store: a
 * NodeStore; now: the clock (ms); log(line); limits: NODE's numbers; ws: the sockets' (ws.js WS);
 * roomLimits: THE HIDDEN NUMBERS of its rooms (core/limits.js roomLimitsOf of ROOM_LIMITS).
 */
export class NodeHost {
  constructor({ ticketKey, serverKey, store, now = () => Date.now(), log = (line) => console.error(line), limits = NODE, ws = WS, roomLimits = ROOM_DEFAULTS }) {
    this.serverKey = serverKey;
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
    this.addresses = new AddressLimits(limits, now);
    this.mm = new HostMatchmaker((config) => this.make(config), now);
    this.stopping = false;
    this.server = createServer((req, res) => this._request(req, res));
    this.server.headersTimeout = limits.HEADERS_MS;
    this.server.requestTimeout = limits.REQUEST_MS;
    this.server.on('upgrade', (req, socket, head) => this._upgrade(req, socket, head));
    this.sweeper = setInterval(() => this.addresses.sweep(), 60000);
    this.sweeper.unref();
  }

  /** Makes every room the store has a save of again (resumed or VOID: core/room.js). */
  restore() {
    for (const [id, saved] of this.store.saves()) {
      const room = MatchRoom.restore(this._host(id), saved);
      if (room) this.rooms.set(id, room);
      else this.store.drop(id);
    }
    if (this.store.outbox.size) this.store.send();
  }

  listen(port, host) {
    return new Promise((resolve, reject) => {
      this.server.once('error', reject);
      this.server.listen(port, host, () => {
        this.server.off('error', reject);
        resolve(this.server.address());
      });
    });
  }

  /**
   * Makes a room (the matchmaker's call): true when made, or when this host has it already (it
   * keeps its first make, as a Cloudflare room's object does).
   */
  make(config) {
    if (this.stopping) return false;
    if (this.rooms.has(config.id)) return true;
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
      seed: crypto.getRandomValues(new Uint32Array(1))[0],
      now: this.now,
      setTimer: (fn, ms) => {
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
    this.store.drop(id);
    setTimeout(() => {
      const room = this.rooms.get(id);
      if (room && room.finished) this.rooms.delete(id);
    }, this.limits.LINGER_MS).unref();
  }

  _upgrade(req, socket, head) {
    socket.on('error', () => {});
    if (this.stopping) return refuse(socket, 503, {}, 'restarting');
    const m = PATH.exec(pathOf(req.url));
    if (!m || !ROOM_ID.test(m[1])) return refuse(socket, 404, {}, 'not found');
    const hs = checkUpgrade(req);
    if (!hs.accept) return refuse(socket, hs.status, hs.headers, hs.body);
    const addr = addressOf(req);
    const no = this.addresses.take(addr);
    if (no) return refuse(socket, no, { 'retry-after': '1' }, no === 429 ? 'too many from this address' : 'busy');
    socket.write(switching(hs.accept));
    const room = this.rooms.get(m[1]) ?? null;
    const ws = new ServerSocket(socket, {
      limits: this.wsLimits,
      onMessage: (data, text) => {
        if (room && !this.stopping) room.message(ws, data, text);
      },
      onClose: () => {
        this.addresses.release(addr);
        this.sockets.delete(ws);
        if (room && !this.stopping) room.closed(ws);
      },
    });
    this.sockets.add(ws);
    if (room) room.open(ws);
    else {
      ws.send(encodeServer({ type: S.KICK, reason: KICK.ROOM_CLOSED }));
      ws.close(4000 + KICK.ROOM_CLOSED);
    }
    ws.start(head);
  }

  async _request(req, res) {
    try {
      const path = pathOf(req.url);
      if (path === MM_PATH) return await this._ask(req, res);
      const m = PATH.exec(path);
      if (!m || !ROOM_ID.test(m[1])) return reply(res, 404, 'not found');
      if (req.method !== 'GET') return reply(res, 405, 'GET only', { allow: 'GET' });
      return reply(res, 426, 'websocket only');
    } catch (e) {
      this.log(`wa-match: a request failed: ${e && e.stack ? e.stack : e}`);
      if (!res.headersSent) reply(res, 500, 'error');
      else res.destroy();
    }
  }

  /** wa-api's POST /v1/mm: a signed ask for this host's matchmaker. */
  async _ask(req, res) {
    if (req.method !== 'POST') return reply(res, 405, 'POST only', { allow: 'POST' });
    const body = await readBody(req, MAX_ASK);
    if (!body) {
      res.setHeader('connection', 'close');
      return json(res, 413, { ok: false, err: 'big' });
    }
    if (!(await checkSigned(this.serverKey, req.headers, 'POST', MM_PATH, body, this.now()))) return json(res, 401, { ok: false, err: 'sig' });
    let v;
    try {
      v = JSON.parse(decoder.decode(body));
    } catch {
      return json(res, 400, { ok: false, err: 'bad' });
    }
    const out = await this.mm.ask(v);
    return json(res, out.ok === false && out.err === 'bad' ? 400 : 200, out);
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
 * host, the shared MATCH_SERVER_KEY when it is not set: sign.js hostKey). Throws on a value that
 * cannot be right; warnings for what is missing (the host runs, refusing what needs it, as the
 * Cloudflare host does).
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
  return {
    port, host: env.MATCH_HOST || '127.0.0.1', db: env.MATCH_DB || 'match.db', api: raw || null,
    ticketKey: env.MATCH_TICKET_KEY, serverKey, warnings, roomLimits,
  };
}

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
  const host = new NodeHost({ ticketKey: cfg.ticketKey, serverKey: cfg.serverKey, store, log, roomLimits: cfg.roomLimits ?? ROOM_DEFAULTS });
  host.restore();
  const a = await host.listen(cfg.port, cfg.host);
  log(`wa-match: listening on ${a.address} port ${a.port}; ${host.rooms.size} rooms restored`);
  return host;
}
