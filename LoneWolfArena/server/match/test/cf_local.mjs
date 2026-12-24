// wa-match as it is (../src/cf/index.js, ../wrangler.toml) on the runtime that Cloudflare runs it on (workerd, by
// the miniflare that comes with wrangler), on this machine only, with the game's own database schema; and, asked
// for, wa-api itself (../../src/index.js) in front of it, bound to it as at Cloudflare. For the cf_*.test.mjs files
// that need real sockets, real objects and a real restart. Nothing here calls anything outside this machine.
import { randomBytes } from 'node:crypto';
import { existsSync, mkdtempSync, readFileSync, rmSync } from 'node:fs';
import net from 'node:net';
import { tmpdir } from 'node:os';
import { dirname, join, resolve } from 'node:path';
import { DatabaseSync } from 'node:sqlite';
import { fileURLToPath } from 'node:url';
import { Log, LogLevel, Miniflare, Response as Answer, convertV4MiniflareOptions } from 'miniflare';
import { MIGRATION_FILES, migrationSql } from '../../test/helpers.mjs';
import { Phone } from '../load/phones.mjs';
import { KICK, MODE, PROTO } from '../src/core/codec.js';
import { NUMBERS_V } from '../src/core/gen/weapons.js';
import { COUNT_PATH } from '../src/cf/guard.js';
import { MM_PATH } from '../src/host/mm.js';
import { passedRoom, signHeaders, signedJson } from '../src/host/sign.js';
import { signTicket } from '../src/host/ticket.js';

const SERVER = fileURLToPath(new URL('../../', import.meta.url));
const CF = resolve(SERVER, 'match/src/cf');
export const TICKET_KEY = 'test-only-ticket-key-0123456789abcdef';
export const CF_KEY = 'test-only-cf-host-key-0123456789abcdef';

export const sleep = (ms) => new Promise((ok) => setTimeout(ok, ms));
/**
 * Waits for a truth: done() (it may be async) is asked for it every `every` ms. what: text, or () => text. A machine that
 * is busy with other things gets its time: the wait is over once ms have passed on the clock and in the asks as well, and
 * after four times as long at the latest.
 */
export async function until(what, done, ms = 30000, every = 5) {
  const t0 = performance.now();
  for (let asks = 1; ; asks++) {
    const v = await done();
    if (v) return v;
    const gone = performance.now() - t0;
    if (gone > 4 * ms || (gone > ms && asks * every > ms)) throw new Error(`not within ${Math.round(gone / 1000)} s: ${typeof what === 'function' ? what() : what}`);
    await sleep(every);
  }
}

// The host's own main module, and around it what a test needs to know and to do: how often a room's object was made,
// was asked for a line and was handed a message; the matchmaker's call that makes a room; an object that falls over
// (as when the runtime resets it), or that comes back only so long after its last save; a round that ends now (one side
// falls, by the room's own damage); a side that needs one round more to win; the settings read again at once.
const COUNTED = `
import match, { MatchRoomObject as Room, MatchmakerObject } from './index.js';
import { PASS_TTL, passAsked } from './room_do.js';
import * as C from '../core/combat.js';
const n = { made: 0, asked: 0, messages: 0 };
export { MatchmakerObject };
export class MatchRoomObject extends Room {
  constructor(ctx, env) { super(ctx, env); n.made++; }
  fetch(req) { n.asked++; return super.fetch(req); }
  webSocketMessage(ws, msg) { n.messages++; return super.webSocketMessage(ws, msg); }
  crash() { setTimeout(() => this.ctx.abort('a test: this object fell over'), 0); }
  async age(ms) {
    clearTimeout(this.timer);
    this.room.saveNow();
    const saved = this.shelf.saved();
    this.shelf.save({ ...saved, savedAt: saved.savedAt - ms }, false);
    await this.ctx.storage.sync();
    this.crash();
  }
  lead(team) { const m = this.room.match; m.scores[team] = m.goal - 1; }
  fall(team) {
    const m = this.room.match;
    const by = m.fighters.find((f) => f && f.team !== team);
    for (const f of m.fighters) if (f && f.team === team && f.alive) C.takeDamage(m, f, 9999, C.ZONE.BODY, by, C.CAUSE.GUN);
  }
  look() {
    const r = this.room;
    return {
      has: !!r, finished: !!r?.finished, tick: r?.tick ?? -1, late: r?.lateTicks ?? 0, phase: r?.match.phase ?? -1, round: r?.match.round ?? -1, scores: r ? [...r.match.scores] : [],
      restarts: r?.restarts ?? 0, lines: this.lines?.size ?? -1, outbox: this.outbox.size, kept: [...(this.shelf.saved() ? ['room'] : []), ...this.shelf.all().map(([k]) => k)],
    };
  }
}
export default {
  async fetch(req, env) {
    const url = new URL(req.url);
    const room = () => env.ROOM.get(env.ROOM.idFromName(url.searchParams.get('room')));
    switch (url.pathname) {
      case '/test/counts': return Response.json(n);
      case '/test/make': { const c = await req.json(); return Response.json(await env.ROOM.get(env.ROOM.idFromName(c.id)).make(c)); }
      case '/test/crash': await room().crash(); return Response.json(true);
      case '/test/age': await room().age(Number(url.searchParams.get('ms'))); return Response.json(true);
      case '/test/lead': await room().lead(Number(url.searchParams.get('team'))); return Response.json(true);
      case '/test/fall': await room().fall(Number(url.searchParams.get('team'))); return Response.json(true);
      case '/test/look': return Response.json(await room().look());
      case '/test/mm': return Response.json(await env.MM.get(env.MM.idFromName('mm')).stats());
      case '/test/forget': await passAsked(env, Date.now() + PASS_TTL); return Response.json(true);
      default: return match.fetch(req, env);
    }
  },
};
`;

const COUNTED_API = `
import api from './index.js';
import { forgetSettings } from './settings.js';
export default {
  fetch(req, env, ctx) {
    if (new URL(req.url).pathname === '/test/forget') return forgetSettings(env), Response.json(true);
    return api.fetch(req, env, ctx);
  },
  scheduled: (e, env, ctx) => api.scheduled(e, env, ctx),
};
`;

/**
 * A folder for what a host stores, in this machine's memory where it has a place for that: every write of an object's
 * waits until the disk has it, and a disk that others keep busy can take seconds for one.
 */
export const folder = (name) => mkdtempSync(join(existsSync('/dev/shm') ? '/dev/shm' : tmpdir(), name));

/** A Worker's main module and every file of ours it imports. */
function modulesOf(main) {
  const seen = new Set();
  const todo = [main];
  while (todo.length > 0) {
    const file = todo.pop();
    if (seen.has(file)) continue;
    seen.add(file);
    for (const m of readFileSync(file, 'utf8').matchAll(/^\s*(?:(?:import|export)\b[^'"`;]*?\bfrom|import)\s*'(\.[^']+)'/gm)) todo.push(resolve(dirname(file), m[1]));
  }
  return [...seen];
}

const dateOf = (toml) => /^compatibility_date = "([^"]+)"/m.exec(readFileSync(resolve(SERVER, toml), 'utf8'))[1];

export function freePort() {
  return new Promise((ok, no) => {
    const s = net.createServer().once('error', no);
    s.listen(0, '127.0.0.1', () => {
      const { port } = s.address();
      s.close(() => ok(port));
    });
  });
}

/**
 * Starts it. cfg: runtime settings (room_pass is on unless it says otherwise); vars: wa-match's own variables and
 * secrets over the two keys; api: wa-api with these variables too (true: none more); city: what an object that looks is
 * told of where it stands (a list: one after the other, the last for all that follow); log(line, level): what the Workers
 * write to their logs. -> {
 *   host, port, url,       wa-match's address
 *   api,                   wa-api's address (with api)
 *   reports,               what the rooms reported (without api: each {headers, body}; answer: the status it gets)
 *   set(values),           settings, in force at once
 *   db,                    the game's database: db(sql, ...values) -> rows
 *   ask(v), make(config),  a signed ask to the matchmaker {status, body}; a room as the matchmaker makes it
 *   count(),               the signed GET /v1/mm/count
 *   counts(), look(room), fall(room, team), lead(room, team), crash(room), age(room, ms), restart(), stop() }
 */
export async function startMatch(o = {}) {
  for (let i = 1; ; i++) {
    try {
      return await started(o);
    } catch (e) {
      if (i === 3) throw e;                          // (another program can take a free port before workerd has it)
    }
  }
}

async function started({ cfg = {}, vars = {}, api = null, city = '', log = () => {} }) {
  const dir = folder('wa-match-cf-');
  const [port, apiPort] = [await freePort(), await freePort()];
  const reports = [];
  const out = { host: '127.0.0.1', port, url: `ws://127.0.0.1:${port}`, api: api ? `http://127.0.0.1:${apiPort}` : null, reports, answer: 200 };
  const cities = [city].flat();
  const outside = ({ url }) => (url.endsWith('/cdn-cgi/trace') ? new Answer(`colo=${cities.length > 1 ? cities.shift() : cities[0]}\n`) : new Answer(null, { status: 403 }));
  const common = { d1Databases: { DB: 'wolf-arena' }, outboundService: outside };
  const workers = [{
    ...common,
    name: 'wa-match',
    modulesRoot: SERVER,
    modules: [
      { type: 'ESModule', path: resolve(CF, 'counted.js'), contents: COUNTED },
      ...modulesOf(resolve(CF, 'index.js')).map((path) => ({ type: 'ESModule', path })),
    ],
    compatibilityDate: dateOf('match/wrangler.toml'),
    bindings: { MATCH_TICKET_KEY: TICKET_KEY, MATCH_SERVER_KEY_CF: CF_KEY, ...vars },
    durableObjects: { ROOM: { className: 'MatchRoomObject', useSQLite: true }, MM: { className: 'MatchmakerObject', useSQLite: true } },
    serviceBindings: { API: api ? 'wa-api' : async (req) => (reports.push({ headers: Object.fromEntries(req.headers), body: await req.text() }), new Answer('{"ok":true}', { status: out.answer })) },
    unsafeDirectSockets: [{ host: '127.0.0.1', port }],
  }];
  if (api) {
    const src = resolve(SERVER, 'src');
    workers.push({
      ...common,
      name: 'wa-api',
      modulesRoot: SERVER,
      modules: [
        { type: 'ESModule', path: resolve(src, 'counted.js'), contents: COUNTED_API },
        ...modulesOf(resolve(src, 'index.js')).map((path) => ({ type: 'ESModule', path })),
      ],
      compatibilityDate: dateOf('wrangler.toml'),
      bindings: {
        TEST_MODE: 'true', MAX_ACCOUNTS: '100', IP_KEY: randomBytes(32).toString('base64'), MATCH_TICKET_KEY: TICKET_KEY, MATCH_SERVER_KEY_CF: CF_KEY,
        MATCH_CF_URL: `http://127.0.0.1:${port}`, ...(api === true ? {} : api),
      },
      serviceBindings: { MATCH: 'wa-match' },
      unsafeDirectSockets: [{ host: '127.0.0.1', port: apiPort }],
    });
  }
  const options = () => convertV4MiniflareOptions({
    cf: false, host: '127.0.0.1', port: 0, log: new Log(LogLevel.NONE), logRequests: false,
    handleStructuredLogs: ({ level, message }) => log(message, level),
    durableObjectsPersist: join(dir, 'do'), d1Persist: join(dir, 'd1'), workers,
  });
  const mf = new Miniflare(options());
  const db = async (sql, ...values) => (await (await mf.getD1Database('DB', 'wa-match')).prepare(sql).bind(...values).all()).results;
  const asked = async (path, init) => (await fetch(`http://127.0.0.1:${port}${path}`, init)).json();
  const set = async (values) => {
    for (const [k, v] of Object.entries(values)) await db("INSERT INTO config (k, v, at, by) VALUES (?1, ?2, 0, 'test') ON CONFLICT (k) DO UPDATE SET v = excluded.v", k, JSON.stringify(v));
    await asked('/test/forget');
    if (api) await fetch(`${out.api}/test/forget`);
  };
  Object.assign(out, {
    mf, db, set,
    async ask(v, key = CF_KEY) {
      const s = await signedJson(key, 'POST', MM_PATH, v, Date.now());
      const res = await fetch(`http://127.0.0.1:${port}${MM_PATH}`, { method: 'POST', headers: s.headers, body: s.body });
      return { status: res.status, body: await res.json() };
    },
    count: async () => asked(COUNT_PATH, { headers: await signHeaders(CF_KEY, 'GET', COUNT_PATH, new Uint8Array(0), Date.now()) }),
    make: (config) => asked('/test/make', { method: 'POST', body: JSON.stringify(config) }),
    counts: () => asked('/test/counts'),
    look: (room) => asked(`/test/look?room=${room}`),
    waiting: () => asked('/test/mm'),
    fall: (room, team) => asked(`/test/fall?room=${room}&team=${team}`),
    lead: (room, team) => asked(`/test/lead?room=${room}&team=${team}`),
    crash: (room) => asked(`/test/crash?room=${room}`),
    age: (room, ms) => asked(`/test/age?room=${room}&ms=${ms}`),
    /** The whole host again, on what it had stored: what a new version of it does at Cloudflare. */
    restart: () => mf.setOptions(options()),
    async stop() {
      await mf.dispose();
      rmSync(dir, { recursive: true, force: true });
    },
  });
  try {
    await mf.ready;
    const schema = new DatabaseSync(':memory:');
    for (const f of MIGRATION_FILES) schema.exec(migrationSql(f));
    const made = schema.prepare("SELECT sql FROM sqlite_schema WHERE sql IS NOT NULL AND name NOT LIKE 'sqlite_%' ORDER BY rowid").all();
    const d1 = await mf.getD1Database('DB', 'wa-match');
    await d1.batch(made.map((r) => d1.prepare(r.sql)));
    await set({ room_pass: true, ...cfg });
    return out;
  } catch (e) {
    await out.stop().catch(() => {});
    throw e;
  }
}

/** A room as the matchmaker makes it: 2 players 1 v 1, 4 DUO, 8 SQUAD; its account n is n + 1 in hex. */
export function configOf(id, n = 2) {
  const players = Array.from({ length: n }, (_, slot) => ({ slot, team: slot % 2, account: (slot + 1).toString(16).padStart(32, '0') }));
  return { id, mode: { 2: MODE.SOLO, 4: MODE.DUO, 8: MODE.SQUAD }[n], map: 1, teams: 2, maxPlayers: n, numbers: NUMBERS_V, players, rules: null };
}

/** wa-api's ask for player i who searches a quick 1 v 1 (more: other fields). */
export const search = (i, more = {}) => ({ account: (i + 1).toString(16).padStart(32, '0'), name: `p${i}`, q: `q${i}`, mode: MODE.SOLO, proto: PROTO, numbers: NUMBERS_V, ...more });

/** The address of a room (with its pass) and a player's ticket for it, as wa-api makes them. */
export const addressOf = async (host, room) => `${host.url}/v1/match/${await passedRoom(CF_KEY, room)}`;
export const ticketOf = (config, slot) => signTicket(TICKET_KEY, {
  room: config.id, account: config.players[slot].account, slot, team: config.players[slot].team, mode: config.mode, name: `P${slot}`, outfit: 'night',
}, Date.now());

/** One line over plain TCP, which keeps to no rule of its own: it need not answer a close, and may go on after it. */
export class Line {
  /** Asks for a room's address: the line, or the status it was refused with. */
  static open(url, headers = {}) {
    const at = new URL(url);
    return new Promise((ok, no) => {
      const me = new Line();
      me.closed = 0;         // the code of the host's Close frame
      me.ended = false;      // the connection itself is gone
      me.got = [];           // what came, one Buffer a message
      me.sock = net.connect({ host: at.hostname, port: Number(at.port), noDelay: true });
      me.gone = new Promise((done) => me.sock.on('close', () => done((me.ended = true))));
      let rest = Buffer.alloc(0);
      let open = false;
      me.sock.on('error', () => {});
      me.gone.then(() => open || no(new Error('the connection ended without an answer')));
      me.sock.on('data', (d) => {
        rest = Buffer.concat([rest, d]);
        if (!open) {
          const end = rest.indexOf('\r\n\r\n');
          if (end < 0) return;
          open = true;
          me.head = rest.toString('latin1', 0, end);
          const status = Number(/^HTTP\/1\.1 (\d+)/.exec(me.head)[1]);
          if (status !== 101) return me.sock.destroy(), ok(status);
          rest = rest.subarray(end + 4);
          ok(me);
        }
        rest = me.read(rest);
      });
      const all = {
        host: at.host, upgrade: 'websocket', connection: 'Upgrade', 'sec-websocket-version': '13', 'sec-websocket-key': randomBytes(16).toString('base64'), ...headers,
      };
      me.sock.write(`GET ${at.pathname} HTTP/1.1\r\n${Object.entries(all).map(([k, v]) => `${k}: ${v}\r\n`).join('')}\r\n`);
    });
  }

  read(rest) {
    while (rest.length >= 2) {
      let [n, at] = [rest[1] & 127, 2];
      if (n === 126) {
        if (rest.length < 4) return rest;
        [n, at] = [rest.readUInt16BE(2), 4];
      }
      if (rest.length < at + n) return rest;
      const body = rest.subarray(at, at + n);
      if ((rest[0] & 15) === 8) this.closed = body.readUInt16BE(0);
      else this.got.push(Buffer.from(body));
      rest = rest.subarray(at + n);
    }
    return rest;
  }

  /** A message as a frame (masked with zeros, as a phone's must be); op 0x81: text. */
  static frame(bytes, op = 0x82) {
    const n = bytes.length;
    const head = n < 126 ? [op, 0x80 | n] : n < 65536 ? [op, 0xfe, n >> 8, n & 255] : [op, 0xff, 0, 0, 0, 0, (n >>> 24) & 255, (n >>> 16) & 255, (n >>> 8) & 255, n & 255];
    return Buffer.concat([Buffer.from(head), Buffer.alloc(4), bytes]);
  }

  send(...messages) {
    this.sock.write(Buffer.concat(messages.map((m) => Line.frame(Buffer.from(m)))));
  }

  text(words) {
    this.sock.write(Line.frame(Buffer.from(words), 0x81));
  }

  /** The same message again and again until the connection is gone, or `most` of them: how many. */
  async goOn(bytes, most = Infinity) {
    const some = Buffer.concat(Array(bytes.length > 1000 ? 1 : 100).fill(Line.frame(bytes)));
    const each = bytes.length > 1000 ? 1 : 100;
    let n = 0;
    while (!this.ended && n < most) {
      n += each;
      if (!this.sock.write(some)) await Promise.race([new Promise((ok) => this.sock.once('drain', ok)), this.gone]);
      else if (n % 1000 === 0) await new Promise((ok) => setImmediate(ok));
    }
    return n;
  }
}

// (the kicks that are not the end of a player's match: his app comes back after them)
const BACK = new Set([KICK.IDLE, KICK.NO_HELLO]);

/**
 * A player and his app: ../load/phones.mjs's phone, which walks, turns and shoots at the protocol's own rates; and, as the
 * app does (Unity, OnlineMatch.Reconnect), when a line ends that is not the match's end, a new one at once with the same
 * ticket, then one a second after each that failed, for 30 s; READY again in the lobby.
 *   lines    each line he had, a Phone; phone: the one he is on
 *   away     how long he was without a line, each time (ms): from its end to the WELCOME of the next that worked
 *   over     '' while he plays; then 'result', 'kick', 'left' or 'gave up'
 *   asleep   true: his app is in the background. It sends nothing and reads nothing
 */
export class Player {
  constructor({ url, ticket, slot, seed = slot + 1 }) {
    Object.assign(this, { url, ticket, slot, seed, lines: [], away: [], over: '', asleep: false, lostAt: -1, nextAt: 0 });
  }

  get phone() {
    return this.lines.at(-1);
  }

  /** His lines so far, for a test that waits in vain: how each one ended. */
  said() {
    const of = (p) => `${p.welcome ? 'welcomed' : 'not let in'}${p.kick === null ? '' : `, kick ${p.kick}`}${p.code === null ? ', open' : `, closed with ${p.code}`}`;
    return `player ${this.slot}: ${this.lines.map(of).join('; ')}${this.over ? `: ${this.over}` : ''}`;
  }

  /** In the match, and on a line that works. */
  get plays() {
    return this.over === '' && this.phone?.welcome != null && this.phone.code === null;
  }

  leave() {
    this.phone.leave();
    this.over = 'left';
  }

  /** His line ends without a word of the game's: another network, a dead spot. */
  lose() {
    this.phone.ws.close();
  }

  step(now) {
    if (this.over || this.asleep) return;
    const p = this.phone;
    if (p && p.code === null) {
      if (!p.welcome) return;
      if (!p.greeted) {
        p.greeted = true;
        p.ready();
        if (this.lostAt >= 0) this.away.push(now - this.lostAt);
        this.lostAt = -1;
      }
      p.pump(now);
      return;
    }
    if (p && !p.seen) {                              // this line has just ended
      p.seen = true;
      if (p.result) this.over = 'result';
      else if (p.kick !== null && !BACK.has(p.kick)) this.over = 'kick';
      this.nextAt = this.lostAt < 0 ? now : now + 1000;
      if (this.lostAt < 0) this.lostAt = now;
    }
    if (!this.over && this.lostAt >= 0 && now - this.lostAt > 30000) this.over = 'gave up';
    if (this.over || now < this.nextAt) return;
    const next = new Phone({ url: this.url, ticket: this.ticket, slot: this.slot, seed: this.seed + 1000 * this.lines.length });
    const got = next._got.bind(next);
    next._got = (bytes, at) => this.asleep || got(bytes, at);
    this.lines.push(next);
    next.open().then(() => next.hello(), () => { next.code ??= 1006; });
  }
}

/** Lets players play, every 4 ms, until the returned function is called; it closes their lines. */
export function playing(players) {
  const timer = setInterval(() => {
    const now = performance.now();
    for (const p of players) p.step(now);
  }, 4);
  return () => {
    clearInterval(timer);
    for (const p of players) p.phone?.close();
  };
}
