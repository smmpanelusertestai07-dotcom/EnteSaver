// Stand-ins for a room's host (the clock, the one timer, the sockets, the ticket check, the store)
// and phones that speak protocol v1 through the real codec, for room.test.mjs (and the hosts'
// tests). Every message the room sends is decoded on arrival, so each one is also checked
// against the codec.
import { MatchRoom } from '../src/core/room.js';
import { encodeClient, decodeServer, C as CT, S, BTN, KICK, MODE, q } from '../src/core/codec.js';
import { PITCH_MIN, PITCH_MAX, poseAt } from '../src/core/combat.js';
import { NUMBERS_V } from '../src/core/gen/weapons.js';

export const TICK_MS = 1000 / 60;

export class FakeHost {
  constructor({ seed = 7, tickets = {}, admit = null, t = T_START } = {}) {
    this.t = t;
    this.timer = null;
    this.timers = 0;
    this.seed = seed;
    this.tickets = tickets;
    this.tampered = [];
    this.results = [];
    this.saved = null;          // the room's last save, as a host keeps it (JSON); the result drops it
    this.saves = [];            // the tick of each save
    this.store = {
      tamper: (...a) => this.tampered.push(a),
      result: (row) => {
        this.results.push(row);
        this.saved = null;
      },
      save: (state) => {
        this.saved = JSON.parse(JSON.stringify(state));
        this.saves.push(state.tick);
      },
    };
    if (admit) this.admit = admit;
    this.finished = false;
  }

  now() {
    return this.t;
  }

  setTimer(fn, ms) {
    this.timer = { fn, at: this.t + Math.max(0, ms) };
    this.timers++;
  }

  clearTimer() {
    this.timer = null;
  }

  done() {
    this.finished = true;
  }

  send(conn, bytes) {
    conn.receive(bytes);
  }

  close(conn, code) {
    conn.onClose(code);
  }

  admit(ticket) {
    return this.tickets[ticket] ?? { kick: KICK.BAD_TICKET };
  }

  /** The clock moves on by ms; the room's timer runs whenever it is due. */
  advance(ms) {
    const end = this.t + ms;
    while (this.timer && this.timer.at <= end + 1e-6) {
      const { fn, at } = this.timer;
      this.timer = null;
      this.t = Math.max(this.t, at);
      fn();
    }
    this.t = end;
  }
}

/** A phone: its socket (the room's conn), what it got, and an honest input clock. */
export class Phone {
  constructor(room, { lead = 2 } = {}) {
    this.room = room;
    this.rx = [];
    this.code = null;
    this.welcome = null;
    this.lead = lead;
    this.next = 0;            // the next seq it makes
    this.pending = [];
    this.sent = 0;            // INPUT messages
    this.answers = false;     // the room's PINGs, at once, as the real phone does
    this.deaf = false;        // nothing comes down its line any more (what it sends still arrives)
    room.open(this);
  }

  receive(bytes) {
    if (this.deaf) return;
    const m = decodeServer(bytes);
    this.rx.push(m);
    if (m.type === S.PING && this.answers) this.send({ type: CT.PONG, time: m.time });
    if (m.type === S.WELCOME) {
      this.welcome = m;
      this.next = m.nextSeq;
      this.pending = [];
    }
  }

  onClose(code) {
    this.code = code;
  }

  send(msg) {
    this.room.message(this, encodeClient(msg));
  }

  raw(bytes, text = false) {
    this.room.message(this, bytes, text);
  }

  hello(ticket, numbers = NUMBERS_V) {
    this.send({ type: CT.HELLO, proto: 1, numbers, ticket });
  }

  input(seq, ticks, viewTick = 0) {
    this.send({ type: CT.INPUT, count: ticks.length, seq, viewTick, viewFrac: 0, ticks });
    this.sent++;
  }

  all(type) {
    return this.rx.filter((m) => m.type === type);
  }

  last(type) {
    return this.all(type).at(-1);
  }

  /** D = WELCOME.tick + 1 - WELCOME.next_seq: seq s is stepped on tick s + D. */
  get D() {
    return this.welcome.tick + 1 - this.welcome.nextSeq;
  }

  get open() {
    return this.welcome !== null && this.code === null;
  }

  /**
   * The honest phone at the room's tick T: it makes the input of the seq the room steps `lead`
   * ticks from now, and sends them input_batch at a time. what(phone, seq) gives the tick's game
   * values ({mx, my, yaw, pitch, buttons, hand, stance}, missing ones at rest).
   */
  produce(T, what) {
    if (!this.open) return;
    const seq = T + 1 + this.lead - this.D;
    if (seq < this.next) return;
    // a stall: the ticks it missed are never sent (the batch so far goes, a new one starts)
    if (this.pending.length && seq !== this.pendingFirst + this.pending.length) this.flush(T);
    if (this.pending.length === 0) this.pendingFirst = seq;
    this.next = seq + 1;
    this.pending.push(tickOf(what(this, seq) ?? {}, this));
    if (this.pending.length >= this.welcome.inputBatch) this.flush(T);
  }

  flush(T) {
    if (this.pending.length === 0) return;
    const view = Math.max(0, T - 2 * this.welcome.snapEvery);
    this.input(this.pendingFirst, this.pending, view);
    this.pending = [];
  }
}

/** One input tick on the wire from game values. */
export function tickOf(v, phone) {
  const f = phone?.room?.match.fighters[phone.welcome?.you];
  return {
    mx: q.stick8(v.mx ?? 0), my: q.stick8(v.my ?? 0),
    yaw: q.yaw16(v.yaw ?? (f ? f.m.yaw : 0)), pitch: q.pitch16(v.pitch ?? 0),
    buttons: v.buttons ?? 0, hand: v.hand ?? 0, stance: v.stance ?? 0,
  };
}

/** Steps `ticks` ticks of real time: each phone makes its inputs, then the clock moves 1/60 s. */
export function play(host, room, phones, ticks, what = () => ({})) {
  for (let i = 0; i < ticks; i++) {
    for (const ph of phones) ph.produce(room.tick, what);
    host.advance(TICK_MS);
  }
}

/** The hosts' clock in these tests starts here (ms); tickets made for it expire a day later. */
export const T_START = 1_000_000;
const FAR = Math.floor(T_START / 1000) + 86400;

/**
 * The claims a host's ticket check gives the room for a ticket of slot s (host/ticket.js
 * readTicket): room, account, slot, team, mode, expiry (unix s), nonce, name, outfit.
 */
export function claims(s, o = {}) {
  return {
    room: 'room-1', account: `acct-${s}`, slot: s, team: s % 2, mode: MODE.SOLO, expires: FAR,
    nonce: `${s}`.padStart(16, '0'), name: `P${s}`, outfit: 'night', ...o,
  };
}

/** A started room of `perTeam` a side (teams 0 and 1 alternating by slot) on `map`, its host and tickets. */
export function makeRoom({ perTeam = 1, mode = null, map = 1, rules = null, seed = 7, admit = null, limits = undefined } = {}) {
  const players = [];
  const tickets = {};
  const m = mode ?? (perTeam === 1 ? MODE.SOLO : perTeam === 2 ? MODE.DUO : MODE.SQUAD);
  for (let s = 0; s < perTeam * 2; s++) {
    players.push({ slot: s, team: s % 2, account: `acct-${s}` });
    tickets[`t${s}`] = claims(s, { mode: m });
  }
  const host = new FakeHost({ seed, tickets, admit });
  if (limits) host.limits = limits;          // THE HIDDEN NUMBERS (core/limits.js roomLimitsOf)
  const room = new MatchRoom(host, { id: 'room-1', mode: m, map, teams: 2, maxPlayers: perTeam * 2, players, rules });
  room.start();
  return { host, room };
}

/**
 * The host restarted `down` ms after the room's last save (a deploy, an eviction, the process): a
 * new host with the same tickets and a new seed makes the room again from that save.
 */
export function restart(host, { down = 3000, saved = host.saved } = {}) {
  const h = new FakeHost({ seed: host.seed + 1, tickets: host.tickets, t: (saved?.savedAt ?? host.t) + down });
  if (host.error) h.error = host.error;
  return { host: h, room: MatchRoom.restore(h, saved) };
}

/** Phones that joined (HELLO with their tickets), in slot order. */
export function join(room, n, opts) {
  const phones = [];
  for (let s = 0; s < n; s++) {
    const ph = new Phone(room, opts);
    ph.hello(`t${s}`);
    phones.push(ph);
  }
  return phones;
}

/**
 * A phone's inputs as a player would make them. Knocked, it waits for a teammate; next to a knocked
 * teammate it holds REVIVE, still; else it fights the nearest enemy where its screen shows it (two
 * snapshots back, as the phone draws the others: the room's rewind puts the enemy there too),
 * closing in from afar, sideways at mid range, backing off up close, shooting, now and then aiming,
 * jumping, crouching, throwing, putting up a wall, healing, taking the side arm. The stick is never
 * longer than 1 and the pitch never past its limits (as the game makes them).
 */
export function brawler(room, rng) {
  const seen = { x: 0, y: 0, z: 0, yaw: 0, stance: 0 };
  return (ph, seq) => {
    const m = room.match, me = m.fighters[ph.welcome.you];
    if (!me.alive || me.knocked) return {};
    const b = me.m.body;
    const toward = (x, z) => Math.atan2(-(x - b.x), -(z - b.z));
    let mate = null, md = 20;
    for (const o of m.fighters) {
      if (!o || o === me || o.team !== me.team || !o.knocked || (o.revivedBy >= 0 && o.revivedBy !== me.slot)) continue;
      const d = Math.hypot(o.m.body.x - b.x, o.m.body.z - b.z);
      if (d < md) { md = d; mate = o; }
    }
    if (mate) {
      const yaw = toward(mate.m.body.x, mate.m.body.z);
      // near enough from any side of the lying body (solid: its legs keep a reviver up to 1.57 m
      // off its feet), well within REVIVE_RANGE (2 m), as bot.gd's REVIVE_RANGE - 0.4
      return md > 1.6 ? { my: 1, yaw } : { yaw, buttons: BTN.REVIVE };
    }
    const view = room.tick - 2 * ph.welcome.snapEvery;
    let best = null, bd = Infinity;
    for (const o of m.fighters) {
      if (!o || o.team === me.team || !o.alive) continue;
      const d = Math.hypot(o.m.body.x - b.x, o.m.body.z - b.z);
      if (d < bd) { bd = d; best = o; }
    }
    const a = rng.range(-0.5, 0.5);
    const v = { mx: Math.sin(a), my: Math.cos(a), buttons: 0, hand: 0, stance: 0 };
    if (bd < 6) v.my = -v.my;                                      // too close: back off
    else if (bd < 14) { v.mx = seq % 240 < 120 ? Math.cos(a) : -Math.cos(a); v.my = Math.sin(a); }   // sideways
    if (best) {
      const p = poseAt(best, view, seen);
      const dy = p.y + 1.2 - (b.y + 1.55);
      v.yaw = toward(p.x, p.z) + rng.range(-0.03, 0.03);
      v.pitch = Math.min(PITCH_MAX, Math.max(PITCH_MIN, Math.atan2(dy, Math.hypot(p.x - b.x, p.z - b.z)) + rng.range(-0.02, 0.02)));
      if (rng.next() < 0.8) v.buttons |= BTN.FIRE;
    }
    if (rng.next() < 0.2) v.buttons |= BTN.ADS;
    if (rng.next() < 0.01) v.buttons |= BTN.JUMP;
    if (rng.next() < 0.004) v.buttons |= BTN.THROW;
    if (rng.next() < 0.003) v.buttons |= BTN.WALL;
    if (rng.next() < 0.002) v.buttons |= BTN.HEAL;
    if (seq % 400 > 380) v.stance = 1;
    if (seq % 900 > 880) v.hand = 2;
    return v;
  };
}

export { NUMBERS_V };
