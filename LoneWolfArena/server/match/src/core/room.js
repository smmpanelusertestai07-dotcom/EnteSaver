// MatchRoom (design/MATCH_SERVER.txt): one match's referee around its connections. It takes each
// socket's messages (HELLO and the admission, INPUT, PING / PONG, PICK, READY, LEAVE), keeps every
// player's input queue by the seq <-> tick contract (TIMING), steps the match 60 times a second on
// a loop that never drifts, and sends WELCOME, ROSTER, ROUND, SNAPSHOT (YOUR STATE, the others a
// phone may see, the frags, the events it may know of), ERROR, KICK and RESULT. It applies the
// LIMITS (sizes, the message bucket, timeouts, impossible values) and the kicks of ANTI-CHEAT b.
//
// Everything outside the room comes in through its host (HOSTS AND STORAGE): now() in ms, one
// timer, send / close per socket, admit(ticket, room id) for the ticket check, an optional store, and the
// random seed. The host calls open(conn), message(conn, data, text) and closed(conn) for each
// socket and start() once; after a restart it makes the room with MatchRoom.restore(host, its
// last save) instead (PERSISTENCE).

import { Match, TICK_HZ, END_S, ruleFlags, pickMask, GUN_MODE, RESULT_REASON } from './rules.js';
import * as C from './combat.js';
import { MASK_SIGHT } from './world.js';
import {
  PROTO, C as CT, S, BTN, BTN_PRESSES, BTN_KNOWN, KICK, ERR, PHASE, EV, NONE, NO_SEQ,
  MAX_CLIENT_BYTES, MAX_HELLO_BYTES, ProtoError, encodeServer, decodeClient, q, SHOP_FLAG,
} from './codec.js';
import { NUMBERS_V, WEAPON_IDS } from './gen/weapons.js';
import { SnapshotWriter, meOf, otherOf } from './snapshot.js';
import { Measures } from './measures.js';
import { NET, KIND, isPaidRoom, capOf, tripOf } from './netcheck.js';
import { BayMatch, isBay } from './bay/match.js';
import * as BAY from './bay/told.js';

export const LIMITS = {
  HELLO_MS: 5000,           // HELLO within 5 s of opening the socket (NO_HELLO)
  IDLE_MS: 10000,           // nothing from a socket for 10 s (IDLE)
  HOLD_MS: 30000,           // a player away this long has left the match
  AT_ONCE_MS: 2000,         // every line silent from the same moment on, give or take: it is not one player's line that failed
  CUT_MS: 20000,            // ... for this long: a phone's own 30 s may be over before it finds the way back (_backAt)
  FILL_MS: 20000,           // the lobby starts 20 s after the first join when every team is there
  VOID_MS: 60000,           // ... or the match is VOID 60 s after the room started
  BUCKET_RATE: 80,          // messages a second per socket
  BUCKET_DEPTH: 400,
  FLOOD: 160,               // dropped by the bucket within WINDOW_S: KICK FLOOD
  WINDOW_S: 10,
  BAD_TICKS: 240,           // early or duplicate input ticks within WINDOW_S: the line is closed (KICK IDLE)
  BAD_VALUES: 30,           // input ticks with impossible values in a match: KICK IMPOSSIBLE
  QUEUE: 12,                // input ticks a player may have waiting (early beyond)
  LATE_KEEP: 30,            // a late tick's presses are kept up to this many ticks late (a FIRE tap: behind the newest)
  LATE_ASKS: 6,             // late ticks waiting for a step of their own at most (each press once, and a shot)
  CATCH_UP: 6,              // ticks stepped at most per wake (a longer stall is skipped)
  REWIND: 20,               // ticks a shot may be traced back at most (333 ms)
  LINGER: 30,               // ticks an enemy stays sent after its last clear line (0.5 s)
  DEAF: 90,                 // ticks a phone may show past the last PING it answered (one a second): past that nothing reaches it
  SIGHT_M: 300,
  AHEAD_S: 0.1,             // the sight test also looks this far ahead along a run
  SIDE_M: 0.4,              // ... and this far either side of the chest
  SHOT_HEAR_M: 80,
  STEP_HEAR_M: 10,
  PING_MS: 1000,
  STICK_MAX: 1.01,          // a longer stick is impossible (the official client cuts it to 1)
  PITCH_SLACK: 0.5 * Math.PI / 180,
  EVENTS_KEPT: 2048,        // events waiting for one player's snapshots at most
  PENDING: 32,              // sockets not let in yet (no HELLO, or a ticket being checked): max_players + this
  NONCES_PER_SLOT: 16,      // a slot's ticket nonces kept at most (its 17th replaces its own oldest)
};

/** PERSISTENCE: the room's saves through its host's store, and what a restarted room does with them. */
export const PERSIST = {
  V: 1,                     // the save's format
  SAVE_TICKS: 300,          // a save every 5 s, and as each round begins, a player first joins or leaves
  RESUME_MS: 60000,         // a restarted room goes on when its last save is at most this old ...
  RESTARTS: 3,              // ... and it has not restarted this many times already in the match
};

const RING = 64;                                // seqs remembered (duplicates)
const HELD = BTN.FIRE | BTN.ADS | BTN.SPRINT | BTN.REVIVE;
const Q_LATE = 1 << 5, Q_EARLY = 1 << 6;
const KNOWS = -1, UNTOLD = -2, TELLING = -3;    // Player.told
const BANNED_FOR = new Set([KICK.BAD_MESSAGE, KICK.TOO_BIG, KICK.FLOOD, KICK.IMPOSSIBLE]);
const KICK_NAME = Object.fromEntries(Object.entries(KICK).map(([k, v]) => [v, k]));
const U32 = 4294967296;
/** The phones draw the others this many snapshot intervals behind the newest (SNAPSHOT interp_ticks). */
export const INTERP_SNAPS = 3;

const clamp = (v, lo, hi) => (v < lo ? lo : v > hi ? hi : v);
const u8 = (v) => clamp(Math.round(v), 0, 255);
const u16 = (v) => clamp(Math.round(v), 0, 65535);
const round2 = (m) => q.pos16(Math.round(m / 2) * 2);
/** The WALL event of a wall as it stands (or of rules.js's event of one put up: the same fields). */
const wallEvent = (w) => ({ kind: EV.WALL, id: w.id, team: w.team, x: q.pos16(w.x), y: q.pos16(w.y), z: q.pos16(w.z), yaw: q.yaw16(w.yaw), hp: u16(w.hp) });

/** An input tick as the room keeps it (_clean); view: the tick its next step's shot is traced at. */
const restTick = () => ({ mx: 0, my: 0, yaw: 0, pitch: 0, p16: 0, buttons: 0, hand: C.GUN, stance: 0, view: -1 });

/** Tick t's values into o. */
function put(o, t) {
  o.mx = t.mx; o.my = t.my; o.yaw = t.yaw; o.pitch = t.pitch; o.p16 = t.p16;
  o.buttons = t.buttons; o.hand = t.hand; o.stance = t.stance; o.view = t.view;
}

/** Counts within the last n seconds (one bucket a second). */
class Window {
  constructor(n) {
    this.b = new Float64Array(n);
    this.sec = -1;
    this.sum = 0;
  }

  add(nowMs, k = 1) {
    const s = Math.floor(nowMs / 1000), n = this.b.length;
    if (this.sec < 0 || s - this.sec >= n) {
      this.b.fill(0);
      this.sum = 0;
    } else {
      for (let t = this.sec + 1; t <= s; t++) {
        this.sum -= this.b[t % n];
        this.b[t % n] = 0;
      }
    }
    if (s > this.sec) this.sec = s;
    this.b[this.sec % n] += k;
    this.sum += k;
    return this.sum;
  }

  /** Nothing counted yet. */
  clear() {
    this.sec = -1;
    this.sum = 0;
  }
}

/** A socket as the room sees it. */
class Conn {
  constructor(conn, now, lim) {
    this.conn = conn;
    this.openedAt = now;
    this.lastRx = now;
    this.hello = false;          // its first message was a HELLO (admission may still be going on)
    this.player = null;          // admitted: the player it speaks for
    this.closed = false;
    this.tokens = lim.BUCKET_DEPTH;
    this.tokenAt = now;
    this.drops = new Window(lim.WINDOW_S);
    this.dropped = 0;
    this.pingAt = now;
    this.pinged = -1;            // the time in the last PING sent to it
    this.pongs = 0;              // answers to the room's PINGs (ROUND TRIPS: the 5th hands over the room's measure)
    this.probe = null;           // ROUND TRIPS: a paid room's first join being measured (_lineHeld)
    this.lineOk = false;         // ... and measured within the cap
  }
}

/** A slot of the match and the player who has it. */
class Player {
  constructor(p, lim) {
    this.slot = p.slot;
    this.team = p.team;
    this.account = p.account ?? '';
    this.name = '';
    this.outfit = '';
    this.conn = null;
    this.ready = false;
    this.left = false;
    this.joined = false;         // took the slot at least once (its seqs run from then on)
    this.awaySince = -1;         // ms; -1: here (or not held yet)
    this.wordAt = -1;            // ms: when the line it lost last said something
    this.cut = false;            // not here since every line was lost at once, and for long (_backAt)
    this.kept = false;           // not here because of the room's own standstills, one right after the other (_stoodStill)
    this.stayed = false;         // waited in the lobby until it ran out (_whoStayed)
    this.shown = -1;             // the newest tick its phone said it was showing (INPUT's view)
    this.heard = -1;             // the tick up to which its phone surely got everything (the PINGs it answered)
    // The room stood still and its phone's clock went on: its ticks come early until it heard so (_badTick).
    this.told = KNOWS;           // it KNOWS; UNTOLD; TELLING it now; or told: the time in the PING right behind that snapshot
    this.owed = 0;               // so many ticks the room lost that it has not heard of
    this.sent = -1;              // the newest tick it sent on this line; -1: none yet
    this.run = -1;               // the first of the ticks it sends one after the other now (_newRun)
    this.back = false;           // told that it is early, and not gone back since
    this.again = 0;              // it went back: so many of the ticks it sends again the room can have already
    this.deaf = 0;               // so many of its early ticks counted since the last one that came in time: it goes on as before
    this.nextSeq = 0;
    this.queue = new Map();      // seq -> a cleaned input tick
    this.recv = new Float64Array(RING).fill(-1);
    this.lateKept = -1;
    this.presses = 0;            // presses for the next step: of late ticks older than the newest (the others': asks)
    this.nonces = [];            // the nonces of the tickets this slot came in with, oldest first
    // the newest tick the room has of the phone, stepped in time or come late: it stands in for the
    // missing ones (TIMING); lastSeq: its seq (only a newer one replaces it); lastNew: late, not stepped yet
    this.last = restTick();
    this.lastSeq = -1;
    this.lastNew = false;
    this.asks = [];              // late ticks with a press or FIRE going down: a step each before the newest (_stand)
    // held: the room used an input again (missing: no input of the phone's on this tick)
    this.inp = { ...restTick(), held: false };
    this.qflags = 0;
    this.queueAvg = 0;
    this.rtt = -1;               // ms, smoothed
    this.bad = new Window(lim.WINDOW_S);
    this.counts = { missing: 0, late: 0, duplicate: 0, early: 0, impossible: 0, dropped: 0 };
    this.events = [];
  }
}

/**
 * config: { id (the room id), mode, map, teams, maxPlayers, numbers (NUMBERS_V), players:
 * [{slot, team, account}], rules (a custom room's, or null; {short: true}: a cup's match of teams, which
 * has no rules of its own: _seatsOut), deal (true: rules.js Match; else not there) }. host: see the top of
 * the file.
 */
export class MatchRoom {
  constructor(host, config) {
    this.host = host;
    this.store = host.store ?? {};
    this.config = config;
    this.id = String(config.id ?? '');
    this.numbers = config.numbers ?? NUMBERS_V;
    this.maxPlayers = config.maxPlayers;
    this.teams = config.teams ?? 2;
    const Kind = isBay(config) ? BayMatch : Match;
    this.match = new Kind({
      mode: config.mode, map: config.map ?? 1, teams: this.teams, maxPlayers: this.maxPlayers,
      players: config.players.map((p) => ({ slot: p.slot, team: p.team })), rules: config.rules?.short === true ? null : config.rules ?? null, deal: config.deal,
      seed: host.seed,
    });
    this.snapEvery = this.maxPlayers <= 8 ? 2 : 3;
    this.inputBatch = this.maxPlayers <= 8 ? 2 : 4;
    this.checkEvery = this.maxPlayers <= 8 ? 1 : Math.ceil(TICK_HZ / this.snapEvery / 5);
    // the big map's match: what its phones are told besides, and how far one sees there
    this.sightM = this.match.bay ? BAY.SIGHT_M : LIMITS.SIGHT_M;
    this.match.snapStep = this.snapEvery;
    this.bay = this.match.bay ? new BAY.BayTold(this.match, this.maxPlayers, (v, t, n) => this.sees(v, t, n),
      (slot, msg) => { if (this.players[slot].conn) this._send(this.players[slot].conn, msg); }, (slot, w) => this._push(this.players[slot], wallEvent(w))) : null;
    // THE HIDDEN NUMBERS (limits.js): the host's ROOM_LIMITS over LIMITS and MEASURE (none: the code's own)
    this.lim = { ...LIMITS, ...(host.limits?.room ?? {}) };
    this.players = [];
    for (const p of config.players) this.players[p.slot] = new Player(p, this.lim);
    this.slots = this.players.filter(Boolean);
    this.conns = new Map();
    this.nonces = new Map();                        // a ticket's nonce -> the slot it let in (Player.nonces: each slot's)
    this.tick = 0;
    this.zero = -1;                                 // when tick 0 was; as every time in here, by the room's own clock
    this.stood = 0;                                 // ms its host's clock is ahead of that: the machine stood still (_clock)
    this.hostAt = host.now();                       // its host's clock as it was read last
    this.createdAt = this.hostAt;
    this.firstJoin = -1;
    this.lateTicks = 0;
    this.skips = new Window(LIMITS.WINDOW_S);       // the ticks the room itself skipped of late (_stoodStill)
    this.stoodAt = -Infinity;                       // when it skipped the last ones
    this.endAt = -1;
    this.resultSent = false;
    this.finished = false;          // over, its sockets closed (closed() is the host's call)
    this.rosterChanged = false;
    // RECONNECT: what a phone that was not there missed of the round going on (_route, _missed)
    this.downs = [];                // its DOWNs and REVIVEDs, in order: {at: the snapshot's tick, e}
    this.wallsGone = new Set();     // the ids of its walls that went
    this.passes = 0;
    const N = this.maxPlayers;
    this.seenUntil = new Float64Array(N * N).fill(-1);
    this.losNow = new Uint8Array(N * N);
    this.rigs = [];
    for (let i = 0; i < N; i++) this.rigs.push(C.newRig());
    this.members = [];                              // team -> its fighters
    for (const f of this.match.fighters) if (f) (this.members[f.team] ??= []).push(f);
    this.snap = new SnapshotWriter(N);
    // ANTI-CHEAT c: each player's aim measures, from what the room sees and its gun shots
    this._in = new Array(N).fill(null);
    this._input = (slot) => this._in[slot];
    this.measures = new Measures(this.match, N, this.snapEvery * this.checkEvery, this.seenUntil, LIMITS.LINGER, this._input, host.limits?.measure);
    this.match.listener = this.measures;
    // PERSISTENCE
    this.saveTick = 0;                              // the next save is due at this tick
    this.roundTick = -1;                            // the tick the round going on began (Match.roundSaveTick)
    this.roundMeasures = null;                      // the aim measures as it began
    this.restarts = 0;                              // restarts in this match so far
    this.closedKick = KICK.ROOM_CLOSED;             // what a socket gets once the match is over
  }

  /**
   * PERSISTENCE: a room made again from its last save (_state) after its host restarted (_restore).
   * Null when the save holds no config a room can be made of: nothing to report then (a paid
   * room's deadline refunds it, RESULTS).
   */
  static restore(host, saved) {
    let room;
    try {
      room = new MatchRoom(host, saved.config);
    } catch (e) {
      if (host.error) host.error(e);
      return null;
    }
    room._guard(() => room._restore(saved));
    return room;
  }

  // ------------------------------------------------------------ the host's calls

  /** The room's clock starts (tick 0 now). */
  start() {
    if (this.zero >= 0) return;
    this.zero = this._clock();
    this._persist(this.zero);
    this._schedule();
  }

  /**
   * A new socket (LIMITS). A socket let in speaks for its slot (one a slot: a newer one replaces
   * it). Besides those, at most max_players + PENDING sockets not let in yet: past that the oldest
   * one that has not sent its HELLO is closed (an honest phone sends it at once, so the oldest
   * silent socket is the least likely to be one), and only when every one of them has sent a
   * ticket is the new socket refused. Sockets with no ticket never keep a ticket holder out.
   */
  open(conn) {
    const now = this._clock();
    if (this.finished) return this._kick(new Conn(conn, now, this.lim), this.closedKick, '');
    let waiting = 0, silent = null;
    for (const c of this.conns.values()) {        // (in the order they opened)
      if (c.player) continue;
      waiting++;
      if (!silent && !c.hello) silent = c;
    }
    if (waiting >= this.maxPlayers + LIMITS.PENDING) {
      if (!silent) return this._kick(new Conn(conn, now, this.lim), KICK.ROOM_FULL, '');
      this._kick(silent, KICK.ROOM_FULL, '');
    }
    this.conns.set(conn, new Conn(conn, now, this.lim));
  }

  /** A frame from a socket: bytes (Uint8Array / ArrayBuffer), or text (a string, or text true). */
  message(conn, data, text = false) {
    const c = this.conns.get(conn);
    if (!c || c.closed) return;
    this._guard(() => this._message(c, data, text));
  }

  _message(c, data, text) {
    const now = this._clock();
    c.lastRx = now;
    if (text || typeof data === 'string') return this._kick(c, KICK.BAD_MESSAGE, 'a text frame');
    const bytes = data instanceof Uint8Array ? data : new Uint8Array(data);
    if (bytes.length > (c.hello ? MAX_CLIENT_BYTES : MAX_HELLO_BYTES)) return this._kick(c, KICK.TOO_BIG, `${bytes.length} bytes`);
    if (!this._token(c, now)) {
      c.dropped++;
      if (c.player) c.player.counts.dropped++;
      const n = c.drops.add(now);
      if (n >= this.lim.FLOOD) this._kick(c, KICK.FLOOD, `${n} messages dropped in ${this.lim.WINDOW_S} s`);
      return;
    }
    let msg;
    try {
      msg = decodeClient(bytes);
    } catch (e) {
      if (!(e instanceof ProtoError)) throw e;
      if (e.code === 'BAD_VERSION' && !c.hello) return this._kick(c, KICK.BAD_VERSION, e.message);
      return this._kick(c, KICK.BAD_MESSAGE, e.message);
    }
    if (!c.hello) {
      if (msg.type !== CT.HELLO) return this._kick(c, KICK.BAD_MESSAGE, 'no HELLO first');
      c.hello = true;
      return this._hello(c, msg);
    }
    if (msg.type === CT.HELLO) return this._kick(c, KICK.BAD_MESSAGE, 'a second HELLO');
    if (!c.player) {                               // the ticket is being checked (or the line measured)
      if (msg.type === CT.PING) this._send(c, { type: S.PONG, time: msg.time, tick: this.tick });
      else if (msg.type === CT.PONG && c.probe) this._probed(c, msg, now);
      return;
    }
    const p = c.player;
    switch (msg.type) {
      case CT.INPUT: return this._inputs(p, msg, now);
      case CT.PING: return this._send(c, { type: S.PONG, time: msg.time, tick: this.tick });
      case CT.PONG: return this._pong(p, msg, now);
      case CT.PICK: {
        const code = this.match.pick(p.slot, msg.gun);
        if (code) this._send(c, { type: S.ERROR, code, about: CT.PICK });
        this._flush(now);
        return;
      }
      case CT.READY:
        if (this.match.phase !== PHASE.LOBBY) return this._send(c, { type: S.ERROR, code: ERR.NOT_NOW, about: CT.READY });
        if (p.ready !== (msg.ready !== 0)) {
          p.ready = msg.ready !== 0;
          this.rosterChanged = true;
          this._lobby(now);
          this._flush(now);
        }
        return;
      case CT.TAKE:
      case CT.DROP: {
        const m = this.match, code = !this.bay ? ERR.NOT_NOW : msg.type === CT.TAKE ? m.take(p.slot, msg.id) : m.drop(p.slot, msg.what);
        if (code) this._send(c, { type: S.ERROR, code, about: msg.type });
        return;
      }
      case CT.LEAVE:
        this._kick(c, KICK.LEFT, '');
        this._leave(p, now);
        return;
      default:
        return this._kick(c, KICK.BAD_MESSAGE, `type ${msg.type}`);
    }
  }

  /** The socket is gone (closed by the phone, the network or the host). */
  closed(conn) {
    const c = this.conns.get(conn);
    if (!c) return;
    this.conns.delete(conn);
    c.closed = true;
    if (c.player && c.player.conn === c) this._away(c.player, this._clock());
  }

  /** The timer's call: steps the ticks that are due (at most CATCH_UP: _clock), then the timeouts. */
  wake() {
    if (this.finished) return;
    if (this._guard(() => this._wake(this._clock()))) this._schedule();
  }

  _wake(now) {
    const due = this._due(now);
    while (this.tick < due) this._step(this.tick + 1, now);
    this._timeouts(now);
    this._flush(now, true);
    this._persist(now);
  }

  /** Runs fn; a fault in the room's own code ends the match VOID at once (it cannot go on fairly). */
  _guard(fn) {
    try {
      fn();
      return true;
    } catch (e) {
      if (this.host.error) this.host.error(e);
      if (!this.finished) {
        try {
          if (!this.match.result) this.match.voidMatch(this.tick);
          this._flush(this._clock());
        } catch {
          // no RESULT either: the sockets just close
        }
        this._close();
      }
      return false;
    }
  }

  // ------------------------------------------------------------ the loop

  /**
   * THE ROOM'S OWN CLOCK, ms (TIMING): its host's, less all the time in which the room stood still. The machine stands
   * still for a moment now and then (a garbage collection, a neighbour on the same computer, a copy of its disk), and
   * what the players sent waits in it unread: the match does not go on meanwhile, so nothing that waits for a player runs
   * out either (his HELLO, his first word, his PONG, his way back, the lobby, the time his ticket has). Every time in here
   * is this clock's. Once the machine moves again a message that waited is as often the first to find the loop behind as
   * the timer is, so every call asks here. A machine whose clock is set back stops nothing either.
   */
  _clock() {
    const at = this.host.now();
    if (this.hostAt - at > 1000 / TICK_HZ) this.stood -= this.hostAt - at;     // (set back)
    this.hostAt = at;
    if (this.zero >= 0 && !this.finished) {
      const skipped = this._due(at - this.stood) - this.tick - LIMITS.CATCH_UP;
      if (skipped > 0) this._stoodStill(skipped);
    }
    return at - this.stood;
  }

  /** When tick 0 would have been by its host's clock had the room never stood still (load/ measures the loop by it). */
  get t0() {
    return this.zero < 0 ? -1 : this.zero + this.stood;
  }

  /** The tick the loop should be at (a timer exactly on time is due). */
  _due(now) {
    return Math.floor(((now - this.zero) * TICK_HZ) / 1000 + 1e-6);
  }

  /** The room is more than CATCH_UP ticks behind: the rest is skipped, and counted; its clock stood still for it. */
  _stoodStill(skipped) {
    const ms = (skipped * 1000) / TICK_HZ;
    this.lateTicks += skipped;
    this.stood += ms;
    this.stoodAt = this.hostAt - this.stood;
    const lost = this.skips.add(this.stoodAt, skipped);
    this.measures.stood(this.tick);
    for (const p of this.slots) {
      p.owed += skipped;
      p.told = UNTOLD;
    }
    for (const c of this.conns.values()) {
      c.tokenAt -= ms;                             // (the phones sent on: their buckets filled meanwhile)
      if (c.probe) this._probeAgain(c.probe);
    }
    if (ms >= LIMITS.HOLD_MS) {
      if (!this._over()) this._tooLate();
    } else if ((lost * 1000) / TICK_HZ >= LIMITS.HOLD_MS) {
      for (const p of this.slots) if (p.awaySince >= 0 || p.sent < 0) p.kept = true;
    }
  }

  /**
   * It is no use going on: the room was away for as long as it holds a place itself (or a restart cannot resume), and the
   * phones gave up meanwhile; or it was in standstills right after each other, and a player who was not back in between did
   * not come any more (Player.kept); or every line was lost at once, and a side did not come back from that (_cutOff). The
   * match is VOID, and nobody is blamed for it (PERSISTENCE; RESULTS: a paid room's fees).
   */
  _tooLate() {
    this.closedKick = KICK.RESTARTED;
    this.match.voidMatch(this.tick);
  }

  _schedule() {
    if (this.finished) return;
    const due = this.zero + ((this.tick + 1) * 1000) / TICK_HZ;
    this.host.setTimer(() => this.wake(), Math.max(0, due - this._clock()));
  }

  _step(n, now) {
    this.tick = n;
    for (const p of this.slots) this._in[p.slot] = p.joined && !p.left ? this._take(p, n) : null;
    const m = this.match;
    m.step(n, this._input);
    const began = this._roundBegan();
    this.measures.look(n);
    this._route(n);
    if (began) {                                    // (this tick's events were the last round's)
      this.downs.length = 0;
      this.wallsGone.clear();
    }
    this._flush(now, true);
    if (n % this.snapEvery === 0) this._snapshots(n);
  }

  /**
   * ROUND and RESULT when they changed (also outside a tick); ROSTER only from a wake, so a burst
   * of joins, READYs or LEAVEs costs one ROSTER a tick, not one per change (100 players joining a
   * BR at once would be 100 x 100 of them).
   */
  _flush(now, wake = false) {
    const m = this.match;
    if (m.roundChanged) {
      m.roundChanged = false;
      this._broadcast(this._roundMsg());
    }
    if (m.shopTold !== 0) {
      for (const p of this.slots) if (p.conn && (m.shopTold >> p.team) & 1) this._send(p.conn, this._shopMsg(p));
      m.shopTold = 0;
    }
    if (this.rosterChanged && wake) {
      this.rosterChanged = false;
      this._broadcast(this._rosterMsg());
    }
    if (m.result && !this.resultSent) {
      this.resultSent = true;
      this.endAt = now + END_S * 1000;
      this._broadcast(this._resultMsg());
      // (the host keeps the row until wa-api has it, and drops the room's save in the same write)
      if (this.store.result) this.store.result(this._resultRow());
    }
  }

  _timeouts(now) {
    for (const c of [...this.conns.values()]) {
      if (!c.hello && now - c.openedAt >= LIMITS.HELLO_MS) this._kick(c, KICK.NO_HELLO, '');
      else if (c.probe) this._probeWake(c, now);
      else if (!c.player && now - c.openedAt >= 2 * LIMITS.HELLO_MS) this._kick(c, KICK.BAD_TICKET, '');   // no answer from the ticket check
      else if (now - c.lastRx >= LIMITS.IDLE_MS) this._kick(c, KICK.IDLE, '');
      else if (c.player && now - c.pingAt >= LIMITS.PING_MS) {
        const time = Math.floor(now) >>> 0, tells = c.player.told === TELLING;
        if (tells && time === c.pinged) continue;    // the one of just before, in this same ms, asked nothing yet: at the next wake
        c.pingAt = now;
        c.pinged = time;
        if (tells) c.player.told = time;
        this._send(c, { type: S.PING, time });
      }
    }
    const phase = this.match.phase;
    if (phase === PHASE.LOBBY) this._lobby(now);
    else if (phase === PHASE.PREP || phase === PHASE.FIGHT || phase === PHASE.BREAK) {
      // away past the hold: out, while somebody still in the match is here. With nobody here (the network they
      // all came by is gone, a restart nobody came back to) no hold ends before the last one's, and then the
      // match is VOID: neither a slot order nor who was heard last may decide a winner.
      let live = 0, here = 0, gone = 0, kept = false;
      for (const p of this.slots) {
        if (p.left) continue;
        live++;
        if (p.conn) here++;
        if (!this._holdOver(p, now)) continue;
        gone++;
        kept ||= p.kept;
      }
      const over = gone > 0 && (here > 0 || gone === live);
      if (kept || (over && this._cutOff(now))) this._tooLate();
      else if (over) {
        if (gone === live) this.match.voidMatch(this.tick);
        for (const p of this.slots) if (!p.left && this._holdOver(p, now)) this._leave(p, now, false);
      }
    }
    if (this.endAt >= 0 && now >= this.endAt) this._close();
  }

  _holdOver(p, now) {
    return !p.conn && p.awaySince >= 0 && now - p.awaySince >= LIMITS.HOLD_MS;
  }

  /**
   * Somebody comes back (or in). While nobody still in the match was here, nobody's hold ran: the others' go on from
   * where they were when the last one went. So who is back first (by a moment, when the network they all lost is there
   * again) puts nobody else out. And when all of them fell silent at once and nobody came for a long time, it was nobody's
   * own line, and a phone may have given up before the way back was there: see _cutOff.
   */
  _backAt(now) {
    let last = -1, first = Infinity, word = -1;
    for (const p of this.slots) {
      if (p.left) continue;
      if (p.conn) return;
      last = Math.max(last, p.awaySince);
      word = Math.max(word, p.wordAt);
      first = Math.min(first, p.wordAt);
    }
    const cut = first >= 0 && word - first <= LIMITS.AT_ONCE_MS && now - word >= LIMITS.CUT_MS;
    for (const p of this.slots) {
      if (p.left || p.awaySince < 0) continue;
      p.awaySince += now - last;
      p.cut ||= cut;
    }
  }

  /**
   * Whether only one side would be left without those whose time to come back is over now, and one of them never came back
   * from the time in which every line was lost (Player.cut): nobody has won by that. While two sides are still in it, the
   * match goes on without him.
   */
  _cutOff(now) {
    let cut = false, side = -1;
    for (const p of this.slots) {
      if (p.left) continue;
      if (this._holdOver(p, now)) cut ||= p.cut;
      else if (side < 0) side = p.team;
      else if (side !== p.team) return false;
    }
    return cut;
  }

  /**
   * LOBBY: start when everyone still in it is here and ready, or 20 s after the first join with
   * two sides there (both, with two teams; a slot banned in the lobby is not waited for; a paid
   * room with the round-trip cap on waits for every seat: _seatsOut).
   */
  _lobby(now) {
    const m = this.match;
    if (m.phase !== PHASE.LOBBY) return;
    const live = this.slots.filter((p) => !p.left);
    const teams = new Set(live.filter((p) => p.conn).map((p) => p.team));
    const sides = teams.size >= Math.min(2, this.teams);
    const allReady = sides && live.every((p) => p.conn && p.ready);
    if (allReady || (this.firstJoin >= 0 && now - this.firstJoin >= LIMITS.FILL_MS && sides && !this._seatsOut())) {
      m.begin(this.tick);
      for (const p of this.slots) if (!p.conn) p.awaySince = now;     // the hold starts for the absent
    } else if (now - this.createdAt >= LIMITS.VOID_MS) {
      this._whoStayed();
      m.voidMatch(this.tick);
    }
  }

  /**
   * The lobby ran out, and the row says who waited in it (RESULTS: a cup gives him the match): whoever is here now; with nobody
   * here any more, the last one to go. Nobody at all when it was no player's doing: the room itself went down in this lobby, or
   * every line was lost at once and somebody did not find back for long (Player.cut).
   */
  _whoStayed() {
    const all = this.slots.filter((p) => p.joined), here = all.filter((p) => p.conn && !p.left);
    if (this.restarts || (here.length && all.some((p) => p.cut && !p.conn && !p.left))) return;
    for (const p of here) p.stayed = true;
    if (here.length) return;
    const [last, before] = all.sort((a, b) => b.wordAt - a.wordAt);
    if (last && (!before || before.left || last.left || last.wordAt - before.wordAt > LIMITS.AT_ONCE_MS)) last.stayed = true;
  }

  _close() {
    if (this.finished) return;
    this.finished = true;
    for (const c of [...this.conns.values()]) {
      c.closed = true;
      this.host.close(c.conn, 1000);
    }
    this.conns.clear();
    if (this.host.clearTimer) this.host.clearTimer();
    if (this.host.done) this.host.done();
  }

  // ------------------------------------------------------------ persistence (PERSISTENCE)

  /** After each step: whether a round began (Match._saveRound). A restart goes on from there; saved at this wake. */
  _roundBegan() {
    const m = this.match;
    if (m.roundSaveTick === this.roundTick) return false;
    this.roundTick = m.roundSaveTick;
    this.roundMeasures = this.measures.save();
    this.saveTick = this.tick;
    return true;
  }

  /**
   * A save now, whatever is due (the host's own shutdown: a restart then counts its downtime from
   * this moment). Nothing once the match has its result.
   */
  saveNow() {
    this.saveTick = this.tick;
    this._persist(this._clock());
  }

  /** The save through the host's store when one is due; none once the match has its result. */
  _persist(now) {
    if (this.tick < this.saveTick || this.match.result || !this.store.save) return;
    this.saveTick = this.tick + PERSIST.SAVE_TICKS;
    try {
      this.store.save(this._state(now));
    } catch (e) {
      if (this.host.error) this.host.error(e);      // the match goes on; the next save may work
    }
  }

  /** What restore() takes back: plain data (the host keeps it as it is, as JSON or a clone), its times by the host's clock. */
  _state(now) {
    const players = [], ahead = this.stood;
    for (const p of this.slots) {
      players.push({
        slot: p.slot, joined: p.joined, left: p.left, ready: p.ready, nextSeq: p.nextSeq,
        account: p.account, name: p.name, outfit: p.outfit, counts: { ...p.counts },
      });
    }
    return {
      v: PERSIST.V, room: this.id, savedAt: now + ahead, restarts: this.restarts, tick: this.tick,
      createdAt: this.createdAt + ahead, firstJoin: this.firstJoin < 0 ? -1 : this.firstJoin + ahead,
      lateTicks: this.lateTicks, config: this.config,
      round: this.match.roundSave, measures: this.roundMeasures, players, nonces: [...this.nonces],
    };
  }

  /**
   * This new room takes a restarted room's last save s. Within RESUME_MS of it, and fewer than
   * RESTARTS restarts in the match, it goes on: the lobby as it was, or the round that was going
   * from its start (Match.resume: the scores, picks and numbers it began with); its players, their
   * seqs (D stays) and tickets as saved, every one of them away (30 s to come back: RECONNECT).
   * Otherwise, or with a save it cannot read, the match is VOID at once (KICK RESTARTED).
   */
  _restore(s) {
    const now = this._clock();
    let resumed = false;
    try {
      this._players(s);
      if (s.v === PERSIST.V && s.room === this.id && this.numbers === NUMBERS_V && (s.restarts | 0) < PERSIST.RESTARTS
        && now - s.savedAt <= PERSIST.RESUME_MS) {
        this._resume(s, now);
        resumed = true;
      }
    } catch (e) {
      if (this.host.error) this.host.error(e);
    }
    this.restarts = (s.restarts | 0) + 1;
    if (!resumed) {
      this.numbers = NUMBERS_V;     // (a phone with the numbers before is told to update)
      this.zero = now - (this.tick * 1000) / TICK_HZ;
      this._tooLate();
    }
    this._flush(now);
    this._schedule();               // (a save is due at its first wake: saveTick is 0)
  }

  /** The saved players (joined, left, ready, seqs, names, counts) and the tickets let in. */
  _players(s) {
    for (const x of s.players) {
      const p = x && Number.isInteger(x.slot) ? this.players[x.slot] : null;
      if (!p) continue;
      p.joined = x.joined === true;
      p.left = x.left === true;
      p.ready = x.ready === true && !p.left;
      if (Number.isInteger(x.nextSeq) && x.nextSeq >= 0) p.nextSeq = x.nextSeq;
      if (!p.account && typeof x.account === 'string') p.account = x.account;
      if (typeof x.name === 'string') p.name = cutUtf8(x.name, 24);
      if (typeof x.outfit === 'string') p.outfit = x.outfit.slice(0, 24);
      for (const k of Object.keys(p.counts)) if (Number.isFinite(x.counts?.[k])) p.counts[k] = x.counts[k];
    }
    for (const [nonce, slot] of s.nonces) {
      const p = Number.isInteger(slot) ? this.players[slot] : null;
      if (p && !this.nonces.has(String(nonce))) this._keepNonce(p, String(nonce));
    }
  }

  /**
   * A ticket's nonce this slot came in with: kept (its ticket then needs no expiry to come back).
   * A slot keeps NONCES_PER_SLOT at most: one more replaces its own oldest, never another slot's.
   */
  _keepNonce(p, nonce) {
    if (p.nonces.length >= LIMITS.NONCES_PER_SLOT) this.nonces.delete(p.nonces.shift());
    this.nonces.set(nonce, p.slot);
    p.nonces.push(nonce);
  }

  _resume(s, now) {
    const m = this.match;
    if (!(Number.isInteger(s.tick) && s.tick >= 0 && Number.isFinite(s.createdAt) && Number.isFinite(s.savedAt))) {
      throw new Error('a save without its clocks');
    }
    const down = Math.max(0, now - s.savedAt);       // the room's clocks stood still meanwhile
    this.tick = s.tick;
    this.zero = now - (s.tick * 1000) / TICK_HZ;
    this.createdAt = s.createdAt + down;
    this.firstJoin = s.firstJoin >= 0 ? s.firstJoin + down : -1;
    this.lateTicks = s.lateTicks | 0;
    if (s.round) {
      m.resume(s.round, s.tick);
      this.roundTick = m.roundSaveTick;
      this.measures.load(s.measures);
      this.roundMeasures = this.measures.save();
    }
    for (const p of this.slots) {
      if (p.left) m.leave(p.slot);                  // (one that left after the round began)
      const f = m.fighters[p.slot];
      Object.assign(p.last, { mx: 0, my: 0, yaw: f.m.yaw, pitch: 0, p16: 0, buttons: 0, hand: f.wantHand, stance: f.wantStance });
      if (s.round && !p.left) {                     // every socket is gone, at once: the hold starts for all
        p.awaySince = now;
        p.wordAt = s.savedAt;
      }
    }
    this.rosterChanged = true;
  }

  // ------------------------------------------------------------ joining

  _hello(c, msg) {
    if (msg.numbers !== this.numbers) return this._kick(c, KICK.BAD_NUMBERS, `numbers ${msg.numbers}`);
    if (this._over() && !this._ending()) return this._kick(c, this.closedKick, '');
    let who;
    try {
      who = this.host.admit(msg.ticket, this.id);
    } catch {
      who = { kick: KICK.BAD_TICKET };
    }
    if (who && typeof who.then === 'function') {
      who.then(
        (w) => this._guard(() => this._admitted(c, w)),
        () => this._guard(() => this._admitted(c, { kick: KICK.BAD_TICKET })),
      );
    } else this._admitted(c, who);
  }

  _over() {
    return this.finished || this.match.phase === PHASE.END || this.match.phase === PHASE.VOID;
  }

  /** Decided, its RESULT told, its sockets still open (END_S): one of the match may come back for it. */
  _ending() {
    return !this.finished && this.match.phase === PHASE.END && this.resultSent;
  }

  /**
   * who: the claims of a ticket whose MAC the host checked ({room, account, slot, team, mode,
   * expires (unix s), nonce, name, outfit}: host/ticket.js), or {kick: reason}. The room checks
   * them against itself (TICKETS): its own id and mode, the slot it expects for that account and
   * team, a nonce no other player took, and the expiry, which a reconnect with a ticket this slot
   * was let in with before (one of the last NONCES_PER_SLOT it came in with) does not need.
   */
  _admitted(c, who) {
    if (c.closed) return;
    const now = this._clock();
    if (!who || who.kick) return this._kick(c, who?.kick || KICK.BAD_TICKET, '');
    if (who.room !== this.id || who.mode !== this.match.mode || typeof who.nonce !== 'string') return this._kick(c, KICK.BAD_TICKET, '');
    const p = Number.isInteger(who.slot) ? this.players[who.slot] : null;
    if (!p || p.team !== who.team || (p.account && p.account !== who.account)) return this._kick(c, KICK.BAD_TICKET, '');
    const owner = this.nonces.get(who.nonce);
    if (owner !== undefined && owner !== p.slot) return this._kick(c, KICK.TICKET_USED, '');
    if (owner === undefined && !(who.expires * 1000 > now)) return this._kick(c, KICK.TICKET_EXPIRED, '');
    if (this._over() && !(this._ending() && p.joined && !p.left)) return this._kick(c, this.closedKick, '');
    if (p.left) return this._kick(c, KICK.LEFT, '');
    if (this._lineHeld(c, p, who, now)) return;    // ROUND TRIPS: a paid room's first join is measured first
    if (owner === undefined) this._keepNonce(p, who.nonce);
    if (p.conn && p.conn !== c) this._kick(p.conn, KICK.REPLACED, '');
    this._backAt(now);
    c.player = p;
    p.conn = c;
    p.account = String(who.account ?? p.account);
    p.name = cutUtf8(String(who.name ?? ''), 24);
    p.outfit = String(who.outfit ?? '').replace(/[^\x20-\x7e]/g, '').slice(0, 24);
    p.awaySince = -1;
    p.qflags = 0;
    p.sent = -1;
    const f = this.match.fighters[p.slot];
    if (!p.joined) {
      p.joined = true;
      p.nextSeq = 0;
      this.saveTick = this.tick;                 // saved at the next wake (its seqs and ticket)
      Object.assign(p.last, { mx: 0, my: 0, yaw: f.m.yaw, pitch: 0, p16: 0, buttons: 0, hand: f.wantHand, stance: f.wantStance });
    }
    p.lastSeq = p.nextSeq - 1;                   // a tick from before this WELCOME never stands in (_stand)
    if (this.firstJoin < 0) this.firstJoin = now;
    c.pingAt = now - LIMITS.PING_MS;             // a PING with the first wake: a quick round trip
    const m = this.match, r = m.rules;
    this._send(c, {
      type: S.WELCOME, proto: PROTO, numbers: this.numbers, you: p.slot, team: p.team, mode: m.mode,
      map: m.mapId, tickHz: TICK_HZ, snapEvery: this.snapEvery, inputBatch: this.inputBatch,
      maxPlayers: this.maxPlayers, tick: this.tick, nextSeq: p.nextSeq, rounds: m.goal,
      ruleFlags: ruleFlags(r), hp: r.hp, speed: r.speed, jump: r.jump, gunMode: m.counter ? GUN_MODE.counter : GUN_MODE[r.gun],
      gun: WEAPON_IDS.indexOf(r.gun_id),
    });
    this._send(c, this._rosterMsg());            // its own at once; everyone's with the next wake
    this.rosterChanged = true;
    this._send(c, this._roundMsg());
    if (m.counter) this._send(c, this._shopMsg(p));
    this._missed(p);
    this.snap.prepare(m);
    if (this.bay) this.bay.look(p.slot, this.tick);
    this._sendBytes(c, this._snapshotBytes(p, this.tick, true));
    if (this._ending()) this._send(c, this._resultMsg());
    this._lobby(now);
    this._flush(now);
  }

  /**
   * RECONNECT: the events p's first full snapshot takes with it, so that its phone knows what still lasts
   * of the round: every wall that stands, with its HP (also those it was told of: an app closed in between
   * knows none), the walls that went, and the DOWNs and REVIVEDs since the tick it last showed (all of
   * them on a first join). A phone shows on by its own clock when nothing comes any more, and gives such a
   * line up after 5 s: then since the last PING it answered.
   */
  _missed(p) {
    p.events.length = 0;
    if (this.bay) this.bay.joined(p.slot);
    for (const w of this.match.walls) if (w.on && (!this.bay || this.bay.wall(p.slot, w))) this._push(p, wallEvent(w));
    for (const id of this.wallsGone) this._push(p, { kind: EV.WALL_GONE, id });
    const had = p.shown - p.heard > LIMITS.DEAF ? p.heard : p.shown;
    for (const d of this.downs) if (d.at > had) this._push(p, d.e);
  }

  _away(p, now) {
    p.wordAt = p.conn.lastRx;
    p.conn = null;
    p.awaySince = now;
    for (const s of p.queue.keys()) p.recv[s % RING] = -1;   // never stepped: a new socket may send them
    p.queue.clear();
    // it stands still from the next step on, and after its return until its own first tick
    p.last.mx = 0; p.last.my = 0; p.last.buttons = 0;
    p.lastNew = false;
    for (const a of p.asks) p.presses |= a.presses;          // (what was pressed is done all the same)
    p.asks.length = 0;
    p.events.length = 0;
    if (!p.left) this.rosterChanged = true;
  }

  /** Out for the rest of the match (LEAVE, or away for HOLD_MS: the wake flushes after them all). */
  _leave(p, now, flush = true) {
    if (p.left) return;
    p.left = true;
    p.ready = false;
    this.rosterChanged = true;
    this.saveTick = this.tick;
    const lobby = this.match.phase === PHASE.LOBBY;
    this.match.leave(p.slot);
    if (lobby && this.match.phase === PHASE.VOID) this._whoStayed();      // (the last one went: the lobby is over at once)
    if (flush) this._flush(now);
  }

  _kick(c, reason, why) {
    if (c.closed) return;
    c.closed = true;
    this._send(c, { type: S.KICK, reason }, true);
    this.host.close(c.conn, 4000 + reason);
    this.conns.delete(c.conn);
    const p = c.player;
    const banned = p && BANNED_FOR.has(reason);
    if (banned && this.store.tamper) {
      this.store.tamper(p.account, KICK_NAME[reason], `${KICK_NAME[reason]} ${why}, room ${this.id}`.trim(), p.slot);
    }
    if (p && p.conn === c) this._away(p, this._clock());
    // proven tampering: out of this match for good too (its ticket cannot bring it back)
    if (banned) this._leave(p, this._clock());
  }

  // ------------------------------------------------------------ inputs (TIMING)

  _inputs(p, msg, now) {
    if (p.sent < 0 || msg.seq !== p.sent + 1) this._newRun(p, msg.seq, now);
    p.sent = msg.seq + msg.count - 1;
    const view0 = msg.viewTick + msg.viewFrac / 256;
    p.shown = Math.max(p.shown, Math.min(msg.viewTick + msg.count - 1, this.tick));
    for (let i = 0; i < msg.count; i++) {
      if (!p.conn) return;                       // kicked on the way
      const s = msg.seq + i, t = msg.ticks[i], k = s % RING;
      const rel = s - p.nextSeq;
      if (p.recv[k] === s) {
        p.counts.duplicate++;
        this._badTick(p, rel, now, false);
        continue;
      }
      if (rel < 0) {
        if (s > p.recv[k]) p.recv[k] = s;        // (a far older one must not make a newer one look new)
        p.counts.late++;
        p.qflags |= Q_LATE;
        let presses = 0;
        if (-rel <= LIMITS.LATE_KEEP && s > p.lateKept) {
          presses = t.buttons & BTN_PRESSES;
          p.lateKept = s;
        }
        if (s > p.lastSeq) this._stand(p, s, this._clean(p, t, view0 + i), presses);
        else p.presses |= presses;
        continue;
      }
      if (rel >= LIMITS.QUEUE || p.queue.size >= LIMITS.QUEUE) {
        p.counts.early++;
        p.qflags |= Q_EARLY;
        this._badTick(p, rel, now, true);
        continue;
      }
      p.recv[k] = s;
      p.deaf = 0;
      if (p.told === KNOWS) p.owed = 0;
      p.queue.set(s, this._clean(p, t, view0 + i));
    }
  }

  /**
   * A late tick newer than every tick the room has of this phone: from the next step on it stands in
   * for the ones still missing (TIMING), however late it is: it is nearer to what the player does now
   * than the older one it replaces. One with a press kept from it, or with FIRE going down, is stepped
   * itself before a newer one that came with it, in the player's order: so the shot and the wall go
   * where he looked, though he let go or turned away since, and what he asked for last wins (the shot,
   * then the reload; the wall, then the heal behind it). Of shots with no press between them the newest
   * is done: the gun would not fire them a tick apart.
   */
  _stand(p, s, t, presses) {
    if (!p.conn) return;                         // (kicked for this very tick)
    const down = (t.buttons & BTN.FIRE) !== 0 && (p.last.buttons & BTN.FIRE) === 0;
    put(p.last, t);
    p.lastSeq = s;
    p.lastNew = true;
    if (!down && !presses) return;
    const l = p.asks, before = l[l.length - 1];
    if (down && before !== undefined && before.shot && !before.presses) l.pop();
    // t: null once a newer tick was stepped; shot: its FIRE and ASSIST when FIRE went down in it
    l.push({ t, seq: s, presses, shot: down ? t.buttons & (BTN.FIRE | BTN.ASSIST) : 0 });
    if (l.length > LIMITS.LATE_ASKS) l[1].presses |= l.shift().presses;
  }

  /**
   * Its ticks do not go on from the last one it sent. It jumped on: it stood still itself, and its clock starts again where
   * it takes the room to be (after a standstill of the room's too far on, whatever it heard before). Or it went back: it
   * heard that it is early. Either way a snapshot before the room has stepped the first of them tells its phone nothing of
   * them (MatchClock: it is of the ticks before). Back though nothing told it to: what it was let send again before is over.
   */
  _newRun(p, seq, now) {
    p.run = seq;
    p.kept = false;
    p.cut = false;
    if (seq > p.sent) {
      if (this.skips.add(now, 0) > 0) p.told = UNTOLD;
    } else {
      p.again = p.back ? p.nextSeq + LIMITS.QUEUE - seq : 0;
      p.back = false;
    }
  }

  /**
   * Early and duplicate ticks: dropped, never stepped, so nobody is a step further on for them. More than BAD_TICKS within
   * WINDOW_S: the phone's clock and the room's have parted, and its line is closed as a silent one is (IDLE). It comes back
   * with its ticket and goes on from the room's tick (RECONNECT); its place is held, its new line is counted by itself, and
   * nothing is reported: an honest phone sends such ticks too, when the machine stood still together with its clock, for the
   * room cannot see that. rel: how far this one is ahead of the tick the room steps next.
   * What the room did see that it skipped is not even held against the line. The phone's clock went on while the machine
   * stood still, so its ticks are that much further ahead: none of them counts until it heard so. And once it goes back as
   * it is told to, the ticks it sends again come twice where the room has them: once each, and none of those counts. Who
   * goes on as before though he heard (longer than the few ticks that are on their way then: he is not waited for again
   * until one of his ticks came in time), who sends more of them twice and who is further ahead than the room fell behind
   * counts as ever.
   */
  _badTick(p, rel, now, early) {
    // what the room lost of late or, if that is more, all this phone has yet to hear of: so far ahead can it be, and so much
    // later does it hear (first the room has to step the ticks it sent before)
    const lost = Math.max(p.owed, this.skips.add(now, 0));
    if (now - this.stoodAt < LIMITS.WINDOW_S * 1000 + (lost * 1000) / TICK_HZ) {
      const waits = p.told !== KNOWS && p.deaf <= LIMITS.QUEUE && this._answers(p, now);
      if (early && waits && rel < LIMITS.QUEUE + LIMITS.CATCH_UP + lost) return;
      if (!early && p.again > 0) {
        p.again--;
        return;
      }
    }
    if (early) p.deaf++;
    if (p.bad.add(now) <= this.lim.BAD_TICKS || !p.conn) return;
    p.bad.clear();
    this._kick(p.conn, KICK.IDLE, '');
  }

  /**
   * Its phone may still have to hear what the room told it: it answers the PINGs, as every phone does on a line that lives,
   * or its line is new.
   */
  _answers(p, now) {
    return this.tick - p.heard < (LIMITS.IDLE_MS * TICK_HZ) / 1000 || now - p.conn.openedAt < LIMITS.IDLE_MS;
  }

  /** An input tick as the step reads it: clamped, its impossible values counted (LIMITS). */
  _clean(p, t, view) {
    // the stick: -128 is not on the scale; longer than 1 no phone sends (the step limits it to 1)
    const x = t.mx / 127, y = t.my / 127;
    let bad = t.mx === -128 || t.my === -128 || Math.hypot(x, y) > LIMITS.STICK_MAX;
    let pitch = q.pitchOf16(t.pitch);
    if (pitch < C.PITCH_MIN - LIMITS.PITCH_SLACK || pitch > C.PITCH_MAX + LIMITS.PITCH_SLACK) bad = true;
    pitch = clamp(pitch, C.PITCH_MIN, C.PITCH_MAX);
    let { hand, stance, buttons } = t;
    if (hand > 2) { bad = true; hand = 2; }
    if (stance > 2) { bad = true; stance = 2; }
    if (buttons & ~BTN_KNOWN) { bad = true; buttons &= BTN_KNOWN; }
    if (bad) {
      p.counts.impossible++;
      if (p.counts.impossible > this.lim.BAD_VALUES && p.conn) {
        this._kick(p.conn, KICK.IMPOSSIBLE, `${p.counts.impossible} input ticks with impossible values`);
      }
    }
    return { mx: x, my: y, yaw: q.yawOf16(t.yaw), pitch, p16: q.pitch16(pitch), buttons, hand, stance, view };
  }

  /**
   * What late ticks asked for (ask now, l behind it) goes along with a tick in time, inp: along its look,
   * the player's newest, and no older one comes back. A shot behind a press keeps its place, though FIRE
   * is held on in inp; and FIRE going down in inp itself stops a heal asked before it, as ever.
   */
  _along(ask, l, inp, last) {
    if ((inp.buttons & BTN.FIRE) !== 0 && (last.buttons & BTN.FIRE) === 0) {
      ask.presses &= ~BTN.HEAL;
      for (const a of l) a.presses &= ~BTN.HEAL;
    }
    if (!ask.shot && l.some((a) => a.shot)) inp.buttons &= ~BTN.FIRE;
    for (const a of l) a.t = null;
  }

  /** The input stepped on tick n for a player who has its slot: seq next_seq (TIMING). */
  _take(p, n) {
    const seq = p.nextSeq++;
    const t = p.queue.get(seq);
    const inp = p.inp, last = p.last, l = p.asks;
    while (l.length > 0 && !l[0].presses && p.lastSeq - l[0].seq > LIMITS.LATE_KEEP) l.shift();   // (a tap no longer meant)
    const ask = l.length > 0 ? l.shift() : null;
    // FIRE goes down as the player pressed it: a new press (a heal, a revive stops), though the step before
    // held FIRE and none has the tick he let go in
    if ((ask !== null && ask.shot) || (t !== undefined && (t.buttons & ~last.buttons & BTN.FIRE) !== 0)) {
      this.match.fighters[p.slot].wasFiring = false;
    }
    if (t !== undefined) {
      p.queue.delete(seq);
      put(inp, t);
      inp.held = false;
      if (ask !== null) this._along(ask, l, inp, last);
      put(last, t);
      last.view++;
      p.lastSeq = seq;
      p.lastNew = false;
    } else {
      // missing: the newest one the room has stands in. A late one's first step is the phone's own
      // input, so many ticks late; after that it is held. (Away: at rest, _away.)
      if (p.conn) p.counts.missing++;
      const own = ask !== null && ask.t !== null;
      put(inp, own ? ask.t : last);
      inp.held = !own && !p.lastNew && (ask === null || !ask.shot);
      inp.buttons &= own || p.lastNew ? HELD | BTN.ASSIST : HELD;
      if (!own || ask.seq === p.lastSeq) {
        p.lastNew = false;
        if (last.view >= 0) last.view++;
      }
    }
    if (ask !== null) inp.buttons |= ask.presses | ask.shot;
    if (p.presses) {
      inp.buttons |= p.presses;
      p.presses = 0;
    }
    p.queueAvg += (p.queue.size - p.queueAvg) / 30;
    inp.view = this._clampView(p, inp.view, n);
    return inp;
  }

  /**
   * LAG COMPENSATION: a shot of tick n is traced where its shooter saw the others: never past
   * the last tick kept (n - 1), never further back than the room's measure of that phone's delay
   * (its round trip, the interpolation, its queue and 2 ticks), at most REWIND.
   */
  _clampView(p, v, n) {
    if (!(v >= 0)) return -1;
    const now = n - 1;
    if (v > now) return now;
    const lo = now - this.rewindOf(p);
    return v < lo ? lo : v;
  }

  rewindOf(p) {
    const rtt = p.rtt > 0 ? (p.rtt * TICK_HZ) / 1000 : 0;
    return Math.min(LIMITS.REWIND, rtt + INTERP_SNAPS * this.snapEvery + p.queueAvg + 2);
  }

  _pong(p, msg, now) {
    let rtt = (Math.floor(now) >>> 0) - msg.time;
    if (rtt < 0) rtt += U32;
    if (rtt > 30000) return;                     // not one of ours
    if (p.told >= 0 && ((msg.time - p.told) | 0) >= 0) p.told = KNOWS;     // (or a later PING: it read that one before)
    p.rtt = p.rtt < 0 ? rtt : p.rtt + (rtt - p.rtt) / 8;
    p.heard = Math.max(p.heard, this.tick - Math.ceil((rtt * TICK_HZ) / 1000) - 1);
    if (p.conn && ++p.conn.pongs === NET.SETTLE_PONGS) this._netSample(p.conn, KIND.ROOM, p.rtt);
  }

  // ------------------------------------------------------------ round trips (ROUND TRIPS, netcheck.js)

  /**
   * A paid room's first join of a slot, while its host gives a cap (paid_rtt_cap_ms) and random
   * numbers, is let in only once the room's own PINGs measured its round trip within the cap: true
   * while it is being measured (its ticket checked, nothing of the room sent yet). A reconnect of a
   * slot that joined once is never measured (its match goes on).
   */
  _lineHeld(c, p, who, now) {
    if (c.lineOk || p.joined) return false;
    if (!c.probe) {
      const cap = this._rttCap();
      if (!cap) return false;
      // One socket of a slot is measured at a time: a newer one replaces it (as a newer socket
      // replaces one let in), so a ticket never holds more than one of the places of the sockets
      // not let in yet (open: max_players + PENDING), however often it is sent.
      for (const o of [...this.conns.values()]) {
        if (o.probe && o.probe.slot === p.slot) {
          o.probe = null;
          this._kick(o, KICK.REPLACED, '');
        }
      }
      c.probe = { slot: p.slot, who, cap, since: now, lastAt: now, n: 0, sent: new Map(), got: 0, best: Infinity };
      this._probeSend(c, now);
    }
    return true;
  }

  /**
   * With the cap on, a paid room's lobby does not start by its 20 s rule while one of its seats has
   * not got in yet (refused for its line, being measured, or not come): it waits for every seat,
   * and is VOID at VOID_MS when one is still out, so the room never plays a match short of a seat it
   * refused (the room's verdict is each seated player's vote: RESULTS, PAID ROOMS). With every seat
   * in at the start, no first join (no measure, no refusal) can come after it.
   * Not in a cup's match of teams (rules.short, wa-api's src/cups.js): its result is the teams', who play with those they have there.
   */
  _seatsOut() {
    return this._rttCap() > 0 && this.config.rules?.short !== true && this.slots.some((p) => !p.left && !p.joined);
  }

  /** The cap (ms) on this room's first joins: 0 (off) unless a paid room's host gives one and its random numbers. */
  _rttCap() {
    const h = this.host;
    if (!isPaidRoom(this.id) || typeof h.rttCap !== 'function' || typeof h.random32 !== 'function') return 0;
    return capOf(h.rttCap());
  }

  /** A probe: a PING of a random value (only an answer to one the room sent counts). */
  _probeSend(c, now) {
    const pr = c.probe;
    const v = this.host.random32() >>> 0;
    pr.sent.set(v, now);
    pr.n++;
    pr.lastAt = now;
    this._send(c, { type: S.PING, time: v });
  }

  /** A PONG while measured: an answer to a probe counts once; the best within the cap lets the join in. */
  _probed(c, msg, now) {
    const pr = c.probe;
    const at = pr.sent.get(msg.time);
    if (at === undefined) return;                  // no probe of the room's (or one answered already)
    pr.sent.delete(msg.time);
    const ms = tripOf(now, at);
    if (ms === null) return;
    pr.got++;
    if (ms < pr.best) pr.best = ms;
    if (pr.best <= pr.cap) this._probeDone(c, true);
    else if (pr.got >= NET.PROBES) this._probeDone(c, false);
  }

  /** The wake of a join being measured: its next probe, or refused PROBE_MS after the first. */
  _probeWake(c, now) {
    const pr = c.probe;
    if (now - pr.since >= NET.PROBE_MS) this._probeDone(c, false);
    else if (pr.n < NET.PROBES && now - pr.lastAt >= NET.PROBE_GAP_MS) this._probeSend(c, now);
  }

  /** The room stood still while it measured: what is on its way says nothing of the line; its probes start again, at once. */
  _probeAgain(pr) {
    pr.sent.clear();
    pr.n = pr.got = 0;
    pr.lastAt = -Infinity;
  }

  /** Measured: the best answer handed to the host; within the cap the join goes on (all its checks again), else SLOW_LINE. */
  _probeDone(c, ok) {
    const pr = c.probe;
    c.probe = null;
    if (pr.best !== Infinity) this._netSample(c, KIND.PROBE, pr.best);
    if (!ok) return this._kick(c, KICK.SLOW_LINE, '');
    c.lineOk = true;
    this._admitted(c, pr.who);
  }

  /** One of the room's measures, to its host (nothing of the player: the socket, the kind and the ms). */
  _netSample(c, kind, ms) {
    if (typeof this.host.netSample === 'function') this.host.netSample(c.conn, kind, ms);
  }

  _token(c, now) {
    c.tokens = Math.min(this.lim.BUCKET_DEPTH, c.tokens + ((now - c.tokenAt) * this.lim.BUCKET_RATE) / 1000);
    c.tokenAt = now;
    if (c.tokens < 1) return false;
    c.tokens -= 1;
    return true;
  }

  // ------------------------------------------------------------ interest (INTEREST)

  /** Who sees whom now: every pair (up to 8 players) or a share of them each snapshot. */
  _interest(n) {
    const fs = this.match.fighters, world = this.match.world, N = this.maxPlayers;
    const pass = this.passes++;
    for (const v of fs) {
      if (!v) continue;
      const rig = C.aimRig(world, v, this.rigs[v.slot]);
      for (const t of fs) {
        if (!t || t === v) continue;
        const k = v.slot * N + t.slot;
        if (this.checkEvery > 1 && (v.slot + t.slot + pass) % this.checkEvery !== 0) continue;
        const clear = this._sight(v, rig, t);
        this.losNow[k] = clear ? 1 : 0;
        if (clear) {
          this.measures.seen(v, t, n, rig);          // (before the pair is marked: an encounter?)
          this.seenUntil[k] = n + LIMITS.LINGER;
        }
      }
    }
  }

  /** A clear line from v's eye or camera to t's head, chest, feet or chest sides, now or ahead. */
  _sight(v, rig, t) {
    const b = t.m.body, vb = v.m.body;
    const dx = b.x - vb.x, dz = b.z - vb.z;
    if (dx * dx + dz * dz + (b.y - vb.y) ** 2 > this.sightM * this.sightM) return false;
    const pose = C.POSES[t.m.stance], yaw = t.m.yaw;
    C.leanOf(t.m, _lean);                              // (a lying one lies along a slope)
    const hl = Math.hypot(dx, dz) || 1;
    const sx = (-dz / hl) * LIMITS.SIDE_M, sz = (dx / hl) * LIMITS.SIDE_M;
    const moving = Math.hypot(b.vx, b.vz) > 0.5 || Math.abs(b.vy) > 0.5;
    const pts = _pts;
    let k = 0;
    for (let ahead = 0; ahead < (moving ? 2 : 1); ahead++) {
      const ox = b.x + (ahead ? b.vx * LIMITS.AHEAD_S : 0);
      const oy = b.y + (ahead ? b.vy * LIMITS.AHEAD_S : 0);
      const oz = b.z + (ahead ? b.vz * LIMITS.AHEAD_S : 0);
      C.posePoint(ox, oy, oz, yaw, pose.chest, _p, _lean[0], _lean[1]);
      pts[k++] = _p.x; pts[k++] = _p.y; pts[k++] = _p.z;
      pts[k++] = _p.x + sx; pts[k++] = _p.y; pts[k++] = _p.z + sz;
      pts[k++] = _p.x - sx; pts[k++] = _p.y; pts[k++] = _p.z - sz;
      C.posePoint(ox, oy, oz, yaw, pose.head, _p, _lean[0], _lean[1]);
      pts[k++] = _p.x; pts[k++] = _p.y; pts[k++] = _p.z;
      C.posePoint(ox, oy, oz, yaw, pose.bottom, _p, _lean[0], _lean[1]);
      pts[k++] = _p.x; pts[k++] = _p.y; pts[k++] = _p.z;
    }
    const world = this.match.world;
    for (let src = 0; src < 2; src++) {
      const ax = src ? rig.cx : rig.ex, ay = src ? rig.cy : rig.ey, az = src ? rig.cz : rig.ez;
      for (let i = 0; i < k; i += 3) if (world.clear(ax, ay, az, pts[i], pts[i + 1], pts[i + 2], MASK_SIGHT)) return true;
    }
    return false;
  }

  /** Whether viewer slot v is sent slot t now: teammates always; enemies while seen (the dead: what their living teammates see). */
  sees(v, t, n = this.tick) {
    if (v === t) return true;
    const fs = this.match.fighters, fv = fs[v], ft = fs[t];
    if (!fv || !ft) return false;
    if (fv.team === ft.team) return true;
    const N = this.maxPlayers;
    if (fv.alive) return this.seenUntil[v * N + t] >= n;
    let mates = false;
    for (const a of this.members[fv.team]) {
      if (a === fv || !a.alive) continue;
      mates = true;
      if (this.seenUntil[a.slot * N + t] >= n) return true;
    }
    return !mates && this.seenUntil[v * N + t] >= n;
  }

  // ------------------------------------------------------------ events (EVENTS, INTEREST)

  _route(n) {
    const m = this.match, fs = m.fighters;
    const evs = m.events;
    if (evs.length === 0) return;
    m.events = [];
    for (const e of evs) {
      switch (e.kind) {
        case EV.SHOT: {
          const s = fs[e.shooter], sb = s.m.body;
          const shot = { kind: EV.SHOT, shooter: e.shooter, weapon: e.weapon, x: q.pos16(e.x), y: q.pos16(e.y), z: q.pos16(e.z), what: e.what };
          // (a blow with the fists is no gunshot: who does not see him hears nothing of it)
          const noise = e.weapon === C.FISTS_ID ? null : { kind: EV.NOISE, what: 0, x: round2(sb.x), y: round2(sb.y), z: round2(sb.z) };
          let blind = null;          // for those who cannot see the fighter it met: where the map stops it
          for (const p of this.slots) {
            if (!p.conn) continue;
            if (this._told(p, e.shooter, n)) {
              if (e.victim < 0 || this._told(p, e.victim, n)) this._push(p, shot);
              else {
                if (!blind) {
                  const end = C.shotMapEnd(m, s, e.line, _end);
                  blind = { ...shot, x: q.pos16(end.x), y: q.pos16(end.y), z: q.pos16(end.z), what: end.what };
                }
                this._push(p, blind);
              }
            } else if (noise && dist(fs[p.slot].m.body, sb) <= LIMITS.SHOT_HEAR_M) this._push(p, noise);
          }
          break;
        }
        case EV.HIT: {
          const p = this.players[e.by];
          if (p && p.conn) this._push(p, { kind: EV.HIT, victim: e.victim, zone: e.zone, damage: q.hp10(e.damage), flags: e.flags });
          break;
        }
        case EV.HURT: {
          const p = this.players[e.victim];
          if (!p || !p.conn) break;
          const vb = fs[e.victim].m.body;
          const known = Number.isFinite(e.sx);
          const dir = known && (e.sx !== vb.x || e.sz !== vb.z) ? q.dir8(Math.atan2(-(e.sx - vb.x), -(e.sz - vb.z))) : 0;
          const from = e.by >= 0 && this._told(p, e.by, n) ? e.by : NONE;
          this._push(p, { kind: EV.HURT, cause: e.cause, dir, damage: q.hp10(e.damage), zone: e.zone, from });
          break;
        }
        case EV.DOWN:
          this._allDown(n, { kind: EV.DOWN, victim: e.victim, by: e.by, weapon: e.weapon, flags: e.flags });
          break;
        case EV.REVIVED:
          this._allDown(n, { kind: EV.REVIVED, slot: e.slot, by: e.by });
          break;
        case EV.FRAG: {
          const base = {
            kind: EV.FRAG, id: e.id, thrower: NONE, x: q.pos16(e.x), y: q.pos16(e.y), z: q.pos16(e.z),
            vx: q.vel16(e.vx), vy: q.vel16(e.vy), vz: q.vel16(e.vz),
          };
          const known = { ...base, thrower: e.thrower };
          for (const p of this.slots) {
            if (p.conn && (!this.bay || this.bay.near(p.slot, e, BAY.FRAG_M))) this._push(p, this._told(p, e.thrower, n) ? known : base);
          }
          break;
        }
        case EV.BOOM:
          this._all({ kind: EV.BOOM, id: e.id, x: q.pos16(e.x), y: q.pos16(e.y), z: q.pos16(e.z) }, (p) => this.bay.near(p.slot, e, BAY.SIGHT_M));
          break;
        case EV.WALL:
          this._all(wallEvent(e), (p) => this.bay.wall(p.slot, e));
          this.wallsGone.delete(e.id);                 // (the ids go round)
          break;
        case EV.WALL_HP:
          this._all({ kind: EV.WALL_HP, id: e.id, hp: u16(Math.max(e.hp, 0)) }, (p) => this.bay.walls[p.slot].has(e.id));
          break;
        case EV.WALL_GONE:
          this._all({ kind: EV.WALL_GONE, id: e.id }, (p) => this.bay.walls[p.slot].delete(e.id));
          this.wallsGone.add(e.id);
          break;
        case 'step': {
          const rb = fs[e.slot].m.body;
          const noise = { kind: EV.NOISE, what: 1, x: round2(e.x), y: round2(e.y), z: round2(e.z) };
          for (const p of this.slots) {
            if (!p.conn || p.slot === e.slot || this.sees(p.slot, e.slot, n)) continue;
            if (dist(fs[p.slot].m.body, rb) <= LIMITS.STEP_HEAR_M) this._push(p, noise);
          }
          break;
        }
        default:
          break;
      }
    }
  }

  _push(p, e) {
    if (p.events.length >= LIMITS.EVENTS_KEPT) p.events.shift();
    p.events.push(e);
  }

  _all(e, near = null) {
    for (const p of this.slots) if (p.conn && (!this.bay || !near || near(p))) this._push(p, e);
  }

  /** Whether p is told that it was this fighter: one it sees (and, on the big map, has in its snapshots). */
  _told(p, slot, n) {
    return this.sees(p.slot, slot, n) && (!this.bay || this.bay.room(p.slot, slot));
  }

  /** A DOWN or REVIVED of tick n, to everyone; kept for who is not there now (_missed), with the snapshot that takes it. */
  _allDown(n, e) {
    this._all(e);
    this.downs.push({ at: Math.ceil(n / this.snapEvery) * this.snapEvery, e });
  }

  // ------------------------------------------------------------ messages

  _snapshots(n) {
    this._interest(n);
    this.snap.prepare(this.match);
    for (const p of this.slots) {
      if (!p.conn) continue;
      if (this.bay) this.bay.look(p.slot, n);
      this._sendBytes(p.conn, this._snapshotBytes(p, n, false));
      if (this.bay) this.bay.tell(p.slot, n);
    }
    for (const f of this.match.fighters) {
      if (!f) continue;
      f.fired = false;
      f.moved = false;
    }
  }

  /** What a snapshot of p takes with it: its waiting events (255 at most) and the queue byte. */
  _snapHead(p) {
    const events = p.events.length > 255 ? p.events.splice(0, 255) : p.events.splice(0);
    const queue = Math.min(p.queue.size, 31) | p.qflags;
    if ((p.qflags & Q_EARLY) !== 0) this._tellsEarly(p);
    p.qflags = 0;
    return { events, queue, ackSeq: p.joined && p.nextSeq > 0 ? p.nextSeq - 1 : NO_SEQ };
  }

  /**
   * Whether p's snapshot carries fighter o: one it sees (INTEREST); in the first full one after a join also
   * every enemy out of the round, wherever it lies: its phone may have nothing in mind (_missed), and nobody
   * takes one out twice.
   */
  _shows(p, o, n, fresh) {
    if (this.bay) return this.bay.shows(p.slot, o.slot);
    return this.sees(p.slot, o.slot, n) || (fresh && !o.alive);
  }

  /** The snapshot going out says "early" to p; its answer to a PING right behind it says that it heard (_pong). */
  _tellsEarly(p) {
    p.back = true;
    if (p.told !== UNTOLD || p.nextSeq <= p.run) return;
    p.told = TELLING;
    if (p.conn) p.conn.pingAt = -Infinity;
  }

  /** p's SNAPSHOT as a message (the reference: _snapshotBytes gives its encodeServer bytes). */
  _snapshotMsg(p, n, fresh, head = this._snapHead(p)) {
    const m = this.match, fs = m.fighters, f = fs[p.slot], N = this.maxPlayers;
    const others = [];
    for (const o of fs) {
      if (!o || o === f || !this._shows(p, o, n, fresh)) continue;
      const seen = o.team !== f.team || this.losNow[p.slot * N + o.slot] === 1;
      others.push(otherOf(o, seen));
    }
    const frags = [];
    for (const g of m.frags) if (g.on && (!this.bay || this.bay.near(p.slot, g, BAY.FRAG_M))) frags.push({ id: g.id, x: q.pos16(g.x), y: q.pos16(g.y), z: q.pos16(g.z) });
    return {
      type: S.SNAPSHOT, tick: n, ackSeq: head.ackSeq, queue: head.queue,
      phase: m.phase, me: meOf(m, f, fresh), others: others.slice(0, 255), frags: frags.slice(0, 255), events: head.events,
    };
  }

  /** p's SNAPSHOT bytes, written straight from the room (this.snap prepared for this tick). */
  _snapshotBytes(p, n, fresh, head = this._snapHead(p)) {
    const m = this.match, fs = m.fighters, f = fs[p.slot], N = this.maxPlayers, sw = this.snap;
    if (this.bay) sw.frags(m, (g) => this.bay.near(p.slot, g, BAY.FRAG_M));
    sw.begin(n, head.ackSeq, head.queue, m.phase, meOf(m, f, fresh));
    for (const o of fs) {
      if (!o || o === f || !this._shows(p, o, n, fresh)) continue;
      sw.other(o.slot, o.team !== f.team || this.losNow[p.slot * N + o.slot] === 1);
    }
    return sw.end(head.events);
  }

  _roundMsg() {
    const m = this.match;
    let mask = 0;
    if (m.phase === PHASE.PREP && m.rules.gun === 'pick' && !m.counter) {
      if (!m.team && m.picker !== NONE && m.gun === C.NO_WEAPON) mask = pickMask(m.round, m.picks);
      else if (m.team) mask = (1 << C.PICKABLE_COUNT) - 1;
    }
    return {
      type: S.ROUND, phase: m.phase, round: u8(m.round), phaseStart: m.phaseStart, phaseEnd: m.phaseEnd,
      scores: m.scores.map(u8), lastWinner: m.lastWinner, flags: (m.barriers ? 1 : 0) | (m.rules.zone ? 2 : 0),
      gun: m.gun, picker: m.picker, pickMask: mask,
      zoneFromX: q.pos16(m.zoneFrom.x), zoneFromZ: q.pos16(m.zoneFrom.z),
      zoneToX: q.pos16(m.zoneTo.x), zoneToZ: q.pos16(m.zoneTo.z),
      zoneStartR: q.zoneR16(m.zoneStartR), stage2: u16(m.stage2), fightStart: m.fightStart,
    };
  }

  /** GUN COUNTER: the counter of p's own team, and what the round before brought p. */
  _shopMsg(p) {
    const k = this.match.counter, me = k.men[p.slot], F = SHOP_FLAG;
    return {
      type: S.SHOP, flags: k.full ? 1 : 0, gotRound: me.gotRound, gotKills: me.gotKills,
      men: k.men.filter((x) => x && x.team === p.team).map((x) => ({
        slot: x.slot, points: x.points, gun: x.gun, gunOld: x.gunOld, gunPaid: x.gunPaid,
        vest: x.vest + 4 * x.vestOld, vestPaid: x.vestPaid,
        flags: (x.helmet ? F.HELMET : 0) | (x.helmetPaid > 0 ? F.HELMET_PAID : 0) | (x.bags ? F.BAGS : 0) | (x.frag ? F.FRAG : 0)
          | (x.kits ? F.KITS : 0) | (x.laid ? F.LAID : 0) | (x.ready ? F.READY : 0) | (x.left ? F.LEFT : 0),
      })),
    };
  }

  _rosterMsg() {
    return {
      type: S.ROSTER,
      players: this.slots.map((p) => ({
        slot: p.slot, team: p.team, flags: (p.conn ? 1 : 0) | (p.ready ? 2 : 0) | (p.left ? 4 : 0),
        name: p.name, outfit: p.outfit,
      })),
    };
  }

  _resultMsg() {
    const r = this.match.result;
    return {
      type: S.RESULT, winner: r.winner, reason: r.reason, tick: r.tick,
      players: r.players.map((x) => ({
        slot: x.slot, team: x.team, kills: u8(x.kills), deaths: u8(x.deaths), damage: u16(x.damage),
        headshots: u8(x.headshots), flags: x.flags,
      })),
    };
  }

  /**
   * The row the host reports at END (RESULTS): the match, and per player its numbers, its
   * counts (TIMING, LIMITS), whether it was still in the match at the end, and its aim measures
   * (ANTI-CHEAT c: anticheat.js makes the flags and the scores of them).
   */
  _resultRow() {
    const r = this.match.result;
    return {
      room: this.id, mode: this.match.mode, winner: r.winner, reason: r.reason, endTick: r.tick,
      lateTicks: this.lateTicks,
      ...(this.match.teams === 2 ? { scores: [...this.match.scores] } : {}),   // the rounds each side won (two sides only)
      // (the lobby ran to its end in one go and nobody ever came in)
      ...(r.reason === RESULT_REASON.VOID && !this.restarts && this.slots.every((p) => !p.joined) ? { empty: true } : {}),
      players: r.players.map((x) => {
        const p = this.players[x.slot];
        // (stayed: of a match that was VOID only)
        return { ...x, account: p.account, joined: p.joined, left: p.left, ...(r.reason === RESULT_REASON.VOID ? { stayed: p.stayed } : {}), counts: { ...p.counts }, measures: this.measures.of(x.slot) };
      }),
    };
  }

  _send(c, msg, last = false) {
    if (c.closed && !last) return;
    this.host.send(c.conn, encodeServer(msg));
  }

  _sendBytes(c, bytes) {
    if (!c.closed) this.host.send(c.conn, bytes);
  }

  _broadcast(msg, except = null) {
    let bytes = null;
    for (const p of this.slots) {
      if (!p.conn || p.conn === except) continue;
      bytes ??= encodeServer(msg);
      this.host.send(p.conn.conn, bytes);
    }
  }
}

const _p = { x: 0, y: 0, z: 0 };
const _lean = new Float64Array(2);
const _end = { x: 0, y: 0, z: 0, what: 0 };
const _pts = new Float64Array(30);

function dist(a, b) {
  return Math.hypot(a.x - b.x, a.y - b.y, a.z - b.z);
}

/** A name cut to at most `max` bytes of UTF-8, never inside a character. */
function cutUtf8(s, max) {
  const enc = new TextEncoder();
  let out = '';
  let bytes = 0;
  for (const ch of s) {
    const n = enc.encode(ch).length;
    if (bytes + n > max) break;
    out += ch;
    bytes += n;
  }
  return out;
}
