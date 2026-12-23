// The Cloudflare host of the match server (design/MATCH_SERVER.txt, HOSTS AND STORAGE): the
// Worker's request handling and one Durable Object per room around core/room.js, which does all the
// refereeing. The object gives the room its clock (Date.now, which moves between events), one
// setTimeout timer (a running match never hibernates), its sockets (line.js: a line it has closed is
// over), the ticket check, a random seed and its store (PERSISTENCE, RESULTS): the room's save and
// the outbox of its reports in the object's own SQLite storage, the reports sent to wa-api through
// the service binding API, an alarm that wakes a restarted object nobody comes back to and tries the
// reports again, and the storage emptied once the match is over and reported.
//
// A room exists only once one of our own Workers has called make(config) on its object (an RPC
// call; no public request reaches it). A phone reaches a room's object with the room's pass in its
// url (door.js; host/sign.js, the room pass: /v1/match/<room id>_<pass>, made by wa-api with this
// host's key), checked before the object is named: any other name gets 404 and no object. An object
// takes lines only while its match goes on; else it says so (KICK ROOM_CLOSED, or RESTARTED after a
// match that ended VOID in a restart), and the Worker tells the phone and closes its line: no object
// has a part in that. Tickets are checked with the secret MATCH_TICKET_KEY (host/ticket.js), reports
// are signed with this host's own key MATCH_SERVER_KEY_CF; without either no match is made (door.js
// whyOff).
//
// WHEN A LINE ENDS. A restart (a new version, a fault) ends every line of an object: the phones open
// theirs again with the tickets they have, and the room goes on from its save. After the match the
// room closes every line; one that is still there END_MS later ends with the object itself (end).
//
// ROUND TRIPS (net.js): the Worker hands each object the phone's line as Cloudflare saw it; the
// owner's runtime settings net_stats and paid_rtt_cap_ms (both off by default) are read once for
// each room and kept with its save (a restarted object goes on with them): the round trips counted
// by colo into D1 net_stats, the paid rooms' cap on a join.
import { MatchRoom } from '../core/room.js';
import { roomLimits } from '../core/limits.js';
import { KICK } from '../core/codec.js';
import { ticketAdmit } from '../host/ticket.js';
import { Outbox, OUTBOX, resultReport, tamperReport } from '../host/report.js';
import { KICK_HEADER, kicked, ownKey, refusal, roomOf, unpacked } from './door.js';
import { COUNT_PATH, LIFE_MS } from './guard.js';
import { Lines, close, hear, placeOf, send } from './line.js';
import { MM_PATH, handleCount, handleMm } from './mm_do.js';
import { LINE_HEADER, NET_OFF, NetStats, dayOf, lineOf, lineTagged, netOfKept, readNet, writeNet } from './net.js';
import { SOUTH_EAST, atMm } from './place.js';
import { Shelf } from './shelf.js';
import { KIND } from '../core/netcheck.js';

export { PASS_RETRY, PASS_TTL, ROOM_ID, passAsked } from './door.js';

const PATH = /^\/v1\/match\/([^/]*)$/;
const later = () => new Response('try later', { status: 503 });

/**
 * The Worker: GET /v1/match/<room id>_<pass> with a WebSocket upgrade goes to that room's object
 * (the name checked first: nothing else names an object); wa-api's signed POST /v1/mm and the signed
 * GET /v1/mm/count to the matchmaker's (mm_do.js). An object that does not answer: 503, and one line
 * in the log without the request (the phone tries again, as for any line it could not open).
 */
export async function handle(req, env) {
  const path = new URL(req.url).pathname;
  if (path === MM_PATH) return handleMm(req, env);
  if (path === COUNT_PATH) return handleCount(req, env);
  const m = PATH.exec(path);
  const room = m ? await roomOf(env, m[1]) : null;
  if (room === null) return new Response('not found', { status: 404 });
  if (req.method !== 'GET') return new Response('GET only', { status: 405, headers: { allow: 'GET' } });
  if ((req.headers.get('upgrade') || '').toLowerCase() !== 'websocket') return new Response('websocket only', { status: 426 });
  let answer;
  try {
    answer = await env.ROOM.get(env.ROOM.idFromName(room), SOUTH_EAST).fetch(lineTagged(req));   // ROUND TRIPS: net.js
  } catch (e) {
    console.error("wa-match: a room's object did not answer:", String(e));
    return later();
  }
  const kick = Number(answer.headers.get(KICK_HEADER));
  return unpacked(req, kick ? kicked(kick) : answer);
}

/** While its room runs, the object's alarm is never further off than this (a restart nobody comes back to). */
export const WATCH_MS = 120000;
/** After the match a phone has this long to answer the close; what is still there then ends with the object. */
export const END_MS = 5000;
const SYNC_MS = 2000;                               // the storage's word that all is written, waited for at most so long
const NET_KEY = 'net';                              // ROUND TRIPS: the settings read for the room (netRead)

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
      this.armed = null;                            // ... and the storage's word that it is
      this.wiped = false;
      this.shelf = new Shelf(ctx.storage);
      const api = env?.API;
      this.outbox = new Outbox({
        post: api ? (path, headers, body) => api.fetch(new Request(`https://wa-api${path}`, {
          method: 'POST', headers, body, signal: AbortSignal.timeout(OUTBOX.TIMEOUT_MS),
        })) : null,
        key: ownKey(env),
        keep: (id, entry) => {
          this.shelf.put(`out:${id}`, entry);
          this.unkept.delete(id);
        },
        drop: (id) => {
          this.unkept.delete(id);
          this.shelf.del(`out:${id}`);
        },
        now: () => Date.now(),
        log: (line) => console.error(line),
      });
      this.net = NET_OFF;                           // ROUND TRIPS (net.js): the settings, read once for the room
      this.netAsk = null;
      this.lines = new Lines();                     // the phones' lines, each with what the Worker saw of it
      this.ending = null;                           // the timer of end()
      this.unkept = new Set();                      // the reports that could not be written down: only this object has them
      this.again = null;                            // ... and the timer that keeps it awake for their next try (stay)
      this.said = false;                            // the matchmaker knows that the match is over (over)
      this.was = '';                                // the room of a match that was over before this object was made anew
      this.stats = new NetStats();
      this.load();
    }

    /**
     * What a restarted object had (its storage is read before any event reaches it): its room made
     * again from the save (resumed or VOID: core/room.js), its outbox sent again. The old instance's
     * lines ended with it: the phones come back with their tickets.
     */
    load() {
      let saved = this.shelf.saved();
      let net = null;
      for (const [k, v] of this.shelf.all()) {
        if (k === NET_KEY) net = v;
        else if (k.startsWith('out:')) {
          this.outbox.load(k.slice(4), v);
          this.was = k.slice(4).split(':')[0];      // (a report's id: host/report.js)
        }
      }
      if (saved && this.outbox.entries.has(`${saved.config?.id}:r`)) {
        this.shelf.unsave();                        // (its result is there: the match is over, whatever its last save says)
        saved = null;
      }
      if (saved) {
        if (net) this.net = netOfKept(net);         // ROUND TRIPS: the settings its room had (a cap and its lobby wait go on)
        this.room = MatchRoom.restore(this.host(), saved);
        if (this.room) {
          this.watch();
          if (!net) this.netRead();
        } else this.shelf.unsave();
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
      this.said = false;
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

    /**
     * The alarm: a restarted object restored its room on the way here; the reports go again. A room older than any match
     * can be (guard.js LIFE_MS) is VOID. It throws when the next alarm could not be set: the runtime calls it again then.
     */
    async alarm() {
      this.alarmAt = -1;
      this.armed = null;
      const { room } = this;
      if (room && !room.finished) {
        if (Date.now() - room.createdAt >= LIFE_MS) room.match.voidMatch(room.tick);
        this.watch();
      }
      await this.send();
      await this.armed;
    }

    /** The match is over: the matchmaker, told once, can make one room more (guard.js). */
    async over() {
      const id = !this.room ? this.was : this.room.finished ? this.room.id : '';
      if (this.said || !id || !this.env?.MM) return;
      this.said = true;
      for (let i = 0; i < 2; i++) {
        try {
          await atMm(this.env, (mm, last) => mm.over(id, last));
          return;
        } catch (e) {
          console.error('wa-match: the matchmaker did not hear that a match is over:', String(e));
        }
      }
    }

    /** While the room runs, an alarm at most WATCH_MS away (set again when it fires; one that was not taken, with the next save). */
    watch() {
      this.arm(Date.now() + WATCH_MS);
    }

    arm(at) {
      if (this.alarmAt >= 0 && this.alarmAt <= at) return;
      this.alarmAt = at;
      this.armed = this.ctx.storage.setAlarm(at, { allowUnconfirmed: this.lines.size > 0 });       // (shelf.js: no player waits for it)
      this.armed.catch((e) => {
        if (this.alarmAt === at) this.alarmAt = -1;
        console.error('wa-match: no alarm:', String(e));
      });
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
      this.over();
      if (this.room && this.room.finished && this.stats.size) {     // ROUND TRIPS: the counts to D1 once the match is over
        writeNet(this.env, this.stats.take(dayOf(Date.now()))).catch((e) => console.error('wa-match: the round-trip counts were not kept:', String(e)));
      }
      this.endSoon();
      const next = this.outbox.next();
      if (next >= 0) {
        if (this.unkept.size) this.stay(next);
        return this.arm(next);
      }
      if (this.room && !this.room.finished) return;
      if (this.wiped) return;
      this.wiped = true;
      this.alarmAt = -1;
      this.shelf.wipe().catch((e) => console.error('wa-match: storage not emptied:', String(e)));
    }

    /** Only this object has a report: it stays awake until the next try, whether its alarm could be set or not. */
    stay(at) {
      clearTimeout(this.again);
      this.again = setTimeout(() => this.send(), Math.max(0, at - Date.now()));
    }

    /** The match is over and every line closed: a look END_MS later at whether they are gone. */
    endSoon(ms = END_MS) {
      if (this.ending === null && this.room?.finished && this.lines.size) this.ending = setTimeout(() => this.end(), ms);
    }

    /**
     * Ends the lines that are still there with the object itself (a phone that is gone without a word
     * would keep it awake). Everything it has to keep is in its storage by then, and its alarm set;
     * the next one to call it makes it again.
     */
    async end() {
      this.ending = null;
      if (!this.lines.size) return;
      if (this.unkept.size && this.outbox.size) return this.endSoon(OUTBOX.FIRST_MS);
      const written = this.ctx.storage.sync().catch((e) => console.error('wa-match: the storage did not say that all is written:', String(e)));
      await Promise.race([written, new Promise((ok) => setTimeout(ok, SYNC_MS))]);
      this.ctx.abort('wa-match: the match is over, its last lines are ended');
    }

    /** A line is gone. */
    left(ws) {
      this.lines.gone(ws);
      if (this.ending === null || this.lines.size) return;
      clearTimeout(this.ending);
      this.ending = null;
    }

    async fetch(req) {
      if ((req.headers.get('upgrade') || '').toLowerCase() !== 'websocket') return new Response('websocket only', { status: 426 });
      if (this.room && this.netAsk) await this.netAsk;   // the room's settings known before its sockets
      if (!this.room || this.room.finished) return refusal(this.room ? this.room.closedKick : KICK.ROOM_CLOSED);
      const place = placeOf(req.headers.get('cf-connecting-ip'));
      if (this.lines.full(place)) return later();
      const pair = new WebSocketPair();
      this.take(pair[1], lineOf(req.headers.get(LINE_HEADER)), place);
      return new Response(null, { status: 101, webSocket: pair[0] });
    }

    /** A new line for the room (line: as the Worker saw it, net.js lineOf; place: line.js placeOf). */
    take(ws, line = lineOf(null), place = 0) {
      this.lines.add(ws, place, line);
      hear(ws, {
        message: (msg) => this.webSocketMessage(ws, msg),
        closed: (code, reason, clean) => this.webSocketClose(ws, code, reason, clean),
        error: (e) => this.webSocketError(ws, e),
      });
      this.room.open(ws);
    }

    webSocketMessage(ws, msg) {
      if (this.lines.reads(ws, msg)) this.room.message(ws, msg, typeof msg === 'string');
    }

    webSocketClose(ws) {
      this.room.closed(ws);
      close(ws, 1000);
      this.left(ws);
    }

    webSocketError(ws) {
      this.room.closed(ws);
      this.left(ws);
    }

    /** Closes every line (the test world, once its day is over: ../../../world/cf_count.js). */
    closeLines(code, reason) {
      for (const ws of [...this.lines.all.keys()]) this.lines.shut(ws, code, reason);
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
        close: (ws, code) => this.lines.shut(ws, code),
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
        save: (state) => {
          this.shelf.save(state, this.lines.size > 0);
          this.watch();
        },
        result: (row) => {
          const report = resultReport('cf', row);
          try {
            this.shelf.together(() => {
              this.outbox.add(report);
              this.shelf.unsave();
            });
          } catch (e) {
            this.unkept.add(report.id);
            console.error('wa-match: the result is not kept:', String(e));   // (still sent from memory)
          }
          this.send();
        },
        tamper: (account, reason, evidence, slot) => {
          const report = tamperReport('cf', this.room ? this.room.id : '', account, reason, evidence, slot);
          try {
            this.outbox.add(report);
          } catch (e) {
            this.unkept.add(report.id);
            console.error("wa-match: a tampering kick's report is not kept:", String(e));   // (still sent from memory)
          }
          this.send();
        },
      };
    }
  };
}
