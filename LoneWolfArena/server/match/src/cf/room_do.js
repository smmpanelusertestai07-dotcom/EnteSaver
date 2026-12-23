// The Cloudflare host of the match server (design/MATCH_SERVER.txt, HOSTS AND STORAGE): the
// Worker's request handling and one Durable Object per room around core/room.js, which does all the
// refereeing. The object gives the room its clock (Date.now, which moves between events), one
// setTimeout timer (a running match never hibernates), its sockets (accepted with the hibernation
// API, as wa-relay's), the ticket check, a random seed and its store (PERSISTENCE, RESULTS): the
// room's save and the outbox of its reports in the object's own SQLite storage, the reports sent to
// wa-api through the service binding API, an alarm that wakes a restarted object nobody comes back
// to and tries the reports again, and the storage emptied once the match is over and reported.
//
// A room exists only once one of our own Workers has called make(config) on its object (an RPC
// call; no public request reaches it); a socket for a room nobody made gets KICK ROOM_CLOSED.
// A socket reaches a room's object with the room's pass in its url (host/sign.js, the room pass:
// /v1/match/<room id>_<pass>, made by wa-api with this host's key), checked before the object is
// named; while the owner's runtime setting room_pass is off, wa-api hands out urls without one
// (/v1/match/<room id>), and this host takes those too (roomOf), so wa-api and wa-match can be
// deployed in either order. With room_pass on, any other name gets 404 and no object. Tickets are
// checked with the secret MATCH_TICKET_KEY (host/ticket.js): with no key set, every ticket is
// refused (KICK BAD_TICKET, never a ban). Reports are signed with this host's key
// MATCH_SERVER_KEY_CF (sign.js hostKey); with no key, no room is reached and no report goes.
// ROUND TRIPS (net.js): the Worker hands each object the phone's line as Cloudflare saw it; the
// owner's runtime settings net_stats and paid_rtt_cap_ms (both off by default) are read once for
// each room and kept with its save (a restarted object goes on with them): the round trips counted
// by colo into D1 net_stats, the paid rooms' cap on a join.
import { MatchRoom } from '../core/room.js';
import { roomLimits } from '../core/limits.js';
import { S, KICK, encodeServer } from '../core/codec.js';
import { ticketAdmit } from '../host/ticket.js';
import { Outbox, OUTBOX, resultReport, tamperReport } from '../host/report.js';
import { hostKey, roomOfPassed } from '../host/sign.js';
import { hmacKey } from '../host/ticket.js';
import { MM_PATH, handleMm } from './mm_do.js';
import { LINE_HEADER, NET_OFF, NetStats, dayOf, lineOf, lineTagged, netOfKept, readNet, writeNet } from './net.js';
import { KIND } from '../core/netcheck.js';

/** A room id: what the matchmaker hands out (TICKETS), 1 to 64 of A-Z a-z 0-9 _ -. */
export const ROOM_ID = /^[A-Za-z0-9_-]{1,64}$/;
const PATH = /^\/v1\/match\/([^/]*)$/;

// The owner's runtime setting room_pass, as wa-api reads it (src/settings.js: the row of the game's
// table config, JSON; only true is on, no row or any other value is off), read here at most once
// every PASS_TTL per isolate. When the read fails the value known before stays; with none, the
// pass is asked for (as when on), and the next read comes PASS_RETRY later.
export const PASS_TTL = 30000;
export const PASS_RETRY = 5000;
const passes = new WeakMap(); // the Worker's env (one an isolate) -> {at, on}

/** Whether a room's url must carry its pass now (room_pass on, or not known). */
export async function passAsked(env, now = Date.now()) {
  if (!env || !env.DB) return true;
  const hit = passes.get(env);
  if (hit && now >= hit.at && now - hit.at < PASS_TTL) return hit.on;
  let on;
  let at = now;
  try {
    const row = await env.DB.prepare("SELECT v FROM config WHERE k = 'room_pass'").first();
    let v;
    try {
      v = typeof row?.v === 'string' ? JSON.parse(row.v) : undefined;
    } catch {
      v = undefined; // not JSON: off, as wa-api's default
    }
    on = v === true;
  } catch {
    on = hit ? hit.on : true;
    at = now - PASS_TTL + PASS_RETRY;
  }
  passes.set(env, { at, on });
  return on;
}

/**
 * The room a url's last part names, or null (404): "<room id>_<pass>" with the room's right pass;
 * a room id alone only while room_pass is off (wa-api's urls carry no pass until then). With no
 * usable key of this host, none (no room is reached at all).
 */
export async function roomOf(env, part, now = Date.now()) {
  const key = hostKey(env, 'cf');
  if (!(await hmacKey(key))) return null;
  const room = await roomOfPassed(key, part);
  if (room !== null) return room;
  return (await passAsked(env, now)) ? null : part;
}

/**
 * The Worker: GET /v1/match/<room id>_<pass> (while room_pass is off, also /v1/match/<room id>) with
 * a WebSocket upgrade goes to that room's object (the name checked first: nothing else names an
 * object); wa-api's signed POST /v1/mm to the matchmaker's (mm_do.js).
 */
export async function handle(req, env) {
  const path = new URL(req.url).pathname;
  if (path === MM_PATH) return handleMm(req, env);
  const m = PATH.exec(path);
  const room = m && ROOM_ID.test(m[1]) ? await roomOf(env, m[1]) : null;
  if (room === null) return new Response('not found', { status: 404 });
  if (req.method !== 'GET') return new Response('GET only', { status: 405, headers: { allow: 'GET' } });
  if ((req.headers.get('upgrade') || '').toLowerCase() !== 'websocket') return new Response('websocket only', { status: 426 });
  return env.ROOM.get(env.ROOM.idFromName(room), { locationHint: 'apac' }).fetch(lineTagged(req));   // ROUND TRIPS: net.js
}

function send(ws, bytes) {
  try {
    ws.send(bytes);
  } catch {
    // closed already
  }
}

function close(ws, code) {
  try {
    ws.close(code, '');
  } catch {
    // closed already
  }
}

/** While its room runs, the object's alarm is never further off than this (a restart nobody comes back to). */
export const WATCH_MS = 120000;
const SCHEMA = 'CREATE TABLE IF NOT EXISTS kv (k TEXT PRIMARY KEY, v TEXT NOT NULL) WITHOUT ROWID';
const NET_KEY = 'net';                              // ROUND TRIPS: the settings read for the room (netRead)

/**
 * The object's own storage (ctx.storage: SQLite, its synchronous SQL): one table of JSON values,
 * made at the first write (an object nobody made a room on writes nothing), "room" the room's save,
 * "net" the round-trip settings read for it, and "out:<report id>" its outbox. Any write in one
 * event lands with all the others of it.
 */
class Shelf {
  constructor(storage) {
    this.storage = storage;
    this.made = true;
  }

  /** Every [key, value] kept ([] for an object that never wrote; a value that does not read is dropped). */
  all() {
    let rows;
    try {
      rows = this.storage.sql.exec('SELECT k, v FROM kv').toArray();
    } catch {
      this.made = false;                            // no table yet
      return [];
    }
    const out = [];
    for (const { k, v } of rows) {
      try {
        out.push([k, JSON.parse(v)]);
      } catch {
        this.del(k);
      }
    }
    return out;
  }

  put(k, value) {
    if (!this.made) {
      this.storage.sql.exec(SCHEMA);
      this.made = true;
    }
    this.storage.sql.exec('INSERT INTO kv (k, v) VALUES (?, ?) ON CONFLICT (k) DO UPDATE SET v = excluded.v', k, JSON.stringify(value));
  }

  del(k) {
    if (this.made) this.storage.sql.exec('DELETE FROM kv WHERE k = ?', k);
  }

  /** Everything gone: the table and the alarm (an object with no storage left costs nothing). */
  wipe() {
    this.made = false;
    return Promise.all([this.storage.deleteAlarm(), this.storage.deleteAll()]);
  }
}

/**
 * The room's Durable Object class over the runtime's base class (cloudflare:workers'
 * DurableObject; the tests give a stand-in). admit(ticket, room id): the ticket check (by default
 * the MAC with env.MATCH_TICKET_KEY; the tests may give their own).
 */
export function makeRoomObject(Base, { admit = null } = {}) {
  return class MatchRoomObject extends Base {
    constructor(ctx, env) {
      super(ctx, env);
      this.ctx = ctx;
      this.env = env;
      this.room = null;
      this.timer = null;
      this.alarmAt = -1;                            // the alarm set (ms; -1 none)
      this.wiped = false;
      this.shelf = new Shelf(ctx.storage);
      const api = env?.API;
      this.outbox = new Outbox({
        post: api ? (path, headers, body) => api.fetch(new Request(`https://wa-api${path}`, {
          method: 'POST', headers, body, signal: AbortSignal.timeout(OUTBOX.TIMEOUT_MS),
        })) : null,
        key: hostKey(env, 'cf'),
        keep: (id, entry) => this.shelf.put(`out:${id}`, entry),
        drop: (id) => this.shelf.del(`out:${id}`),
        now: () => Date.now(),
        log: (line) => console.error(line),
      });
      this.net = NET_OFF;                           // ROUND TRIPS (net.js): the settings, read once for the room
      this.netAsk = null;
      this.lines = new WeakMap();                   // socket -> its line at the upgrade ({colo, rtt})
      this.stats = new NetStats();
      this.load();
    }

    /**
     * What a restarted object had (its storage is read before any event reaches it): its room made
     * again from the save (resumed or VOID: core/room.js), its outbox sent again. Sockets the old
     * instance accepted are closed (1012: the phones come back with their tickets).
     */
    load() {
      let saved = null, net = null;
      for (const [k, v] of this.shelf.all()) {
        if (k === 'room') saved = v;
        else if (k === NET_KEY) net = v;
        else if (k.startsWith('out:')) this.outbox.load(k.slice(4), v);
      }
      for (const ws of this.ctx.getWebSockets?.() ?? []) close(ws, 1012);
      if (saved) {
        if (net) this.net = netOfKept(net);         // ROUND TRIPS: the settings its room had (a cap and its lobby wait go on)
        this.room = MatchRoom.restore(this.host(), saved);
        if (this.room) {
          this.watch();
          if (!net) this.netRead();
        } else this.shelf.del('room');
      }
      if (this.outbox.size) this.send();
    }

    /**
     * Makes this object's room and starts its clock (the matchmaker's call, mm_do.js). config: core/
     * room.js's (id, mode, map, teams, maxPlayers, numbers, players, rules). False when it has one,
     * or had one whose reports are still on their way.
     */
    make(config) {
      if (this.room || this.outbox.size) return false;
      this.wiped = false;
      this.room = new MatchRoom(this.host(), config);
      this.room.start();
      this.watch();
      this.netRead();
      return true;
    }

    /**
     * ROUND TRIPS: the two settings (net_stats, paid_rtt_cap_ms) read for the room; off until known.
     * Kept with the room's save when one is on, so a restarted object goes on with them (load): a
     * read that fails after a restart never turns a running paid room's cap, or its lobby's wait
     * for every seat, off. (Both off, nothing is kept: a restart reads them again.)
     */
    netRead() {
      this.netAsk = readNet(this.env).then((net) => {
        this.net = net;
        if (!(net.stats || net.cap) || !this.room || this.room.finished || this.wiped) return;
        try {
          this.shelf.put(NET_KEY, net);
        } catch (e) {
          console.error('wa-match: the round-trip settings were not kept:', String(e));
        }
      });
    }

    /** A measure the room handed over: counted with its socket's colo while net_stats is on (the edge's with the room's own). */
    count(ws, kind, ms) {
      if (!this.net.stats) return;
      const line = this.lines.get(ws) ?? lineOf(null);
      this.stats.add(line.colo, kind, ms);
      if (kind === KIND.ROOM && line.rtt >= 0) this.stats.add(line.colo, KIND.EDGE, line.rtt);
    }

    /** The alarm: a restarted object restored its room on the way here; the reports go again. */
    async alarm() {
      this.alarmAt = -1;
      if (this.room && !this.room.finished) this.watch();
      await this.send();
    }

    /** While the room runs, an alarm at most WATCH_MS away (set again when it fires). */
    watch() {
      this.arm(Date.now() + WATCH_MS);
    }

    arm(at) {
      if (this.alarmAt >= 0 && this.alarmAt <= at) return;
      this.alarmAt = at;
      this.ctx.storage.setAlarm(at).catch((e) => console.error('wa-match: no alarm:', String(e)));
    }

    /** Sends what the outbox has due; then the next try's alarm, or the storage emptied once all is done. */
    async send() {
      try {
        await this.outbox.flush();
      } catch (e) {
        console.error('wa-match: the outbox failed:', e && e.stack ? e.stack : String(e));
      }
      this.settle();
    }

    settle() {
      if (this.room && this.room.finished && this.stats.size) {     // ROUND TRIPS: the counts to D1 once the match is over
        writeNet(this.env, this.stats.take(dayOf(Date.now()))).catch((e) => console.error('wa-match: the round-trip counts were not kept:', String(e)));
      }
      const next = this.outbox.next();
      if (next >= 0) return this.arm(next);
      if (this.room && !this.room.finished) return;
      if (this.wiped) return;
      this.wiped = true;
      this.alarmAt = -1;
      this.shelf.wipe().catch((e) => console.error('wa-match: storage not emptied:', String(e)));
    }

    async fetch(req) {
      if ((req.headers.get('upgrade') || '').toLowerCase() !== 'websocket') return new Response('websocket only', { status: 426 });
      if (this.room && this.netAsk) await this.netAsk;   // the room's settings known before its sockets
      const pair = new WebSocketPair();
      this.take(pair[1], lineOf(req.headers.get(LINE_HEADER)));
      return new Response(null, { status: 101, webSocket: pair[0] });
    }

    /** A new socket (line: as the Worker saw it, net.js lineOf): the room's, or KICK ROOM_CLOSED when this object has no room. */
    take(ws, line = null) {
      this.ctx.acceptWebSocket(ws);
      if (this.room) {
        if (line) this.lines.set(ws, line);
        this.room.open(ws);
        return;
      }
      send(ws, encodeServer({ type: S.KICK, reason: KICK.ROOM_CLOSED }));
      close(ws, 4000 + KICK.ROOM_CLOSED);
    }

    webSocketMessage(ws, msg) {
      if (this.room) this.room.message(ws, msg, typeof msg === 'string');
      else close(ws, 4000 + KICK.ROOM_CLOSED);
    }

    webSocketClose(ws) {
      if (this.room) this.room.closed(ws);
      close(ws, 1000);
    }

    webSocketError(ws) {
      if (this.room) this.room.closed(ws);
    }

    /** What core/room.js gets from its host (HOSTS AND STORAGE). */
    host() {
      return {
        seed: crypto.getRandomValues(new Uint32Array(1))[0],
        now: () => Date.now(),
        setTimer: (fn, ms) => {
          clearTimeout(this.timer);
          this.timer = setTimeout(fn, ms);
        },
        clearTimer: () => {
          clearTimeout(this.timer);
          this.timer = null;
        },
        send,
        close,
        admit: admit ?? ticketAdmit(this.env?.MATCH_TICKET_KEY),
        limits: roomLimits(this.env?.ROOM_LIMITS, (line) => console.error(line)),          // THE HIDDEN NUMBERS (core/limits.js)
        store: this.store(),
        error: (e) => console.error('wa-match: a room failed:', e && e.stack ? e.stack : String(e)),
        done: () => this.settle(),
        random32: () => crypto.getRandomValues(new Uint32Array(1))[0],   // ROUND TRIPS: the cap's PINGs
        rttCap: () => this.net.cap,
        netSample: (ws, kind, ms) => this.count(ws, kind, ms),
      };
    }

    /** The room's store (core/room.js): its save, its result and its tampering kicks. */
    store() {
      return {
        save: (state) => this.shelf.put('room', state),
        result: (row) => {
          try {
            this.ctx.storage.transactionSync(() => {    // both land, or neither
              this.outbox.add(resultReport('cf', row));
              this.shelf.del('room');
            });
          } catch (e) {
            console.error('wa-match: the result is not kept:', String(e));   // (still sent from memory)
          }
          this.send();
        },
        tamper: (account, reason, evidence, slot) => {
          try {
            this.outbox.add(tamperReport('cf', this.room ? this.room.id : '', account, reason, evidence, slot));
          } catch (e) {
            console.error("wa-match: a tampering kick's report is not kept:", String(e));   // (still sent from memory)
          }
          this.send();
        },
      };
    }
  };
}
