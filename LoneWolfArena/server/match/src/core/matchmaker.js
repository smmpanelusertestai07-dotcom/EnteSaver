// The matchmaker (design/MATCH_SERVER.txt, MATCHMAKING): who plays whom, in which room, in which
// slot. Plain code like the rest of src/core: its host gives it the clock, unique room ids and
// room codes, and makes the rooms it asks for (the Cloudflare host: the room's Durable Object; the
// Node host: a room in its process). wa-api is its only caller (a signed request per ask, host/
// sign.js); wa-api has already checked who asks, the bans and the trust, and signs the ticket for
// the seat the matchmaker gives.
//
// A phone asks again and again while it waits (each ask carries the same q, a random id of that
// search); the answer is a seat {room, slot, team, mode} or "wait". Three kinds of rooms:
//   quick   a bucket per (mode, protocol, numbers, trust): a full set of players makes a room
//           (2 for 1 v 1, 4 for DUO, 8 for SQUAD; BR: up to 100, or whoever waits once the first
//           has waited 60 s). A group (each member asks with the same list) is always one team.
//   custom  a room code: its owner makes it ("new"), the others join with the code and a team,
//           the owner starts it; until then each ask answers who is in.
//   paid    wa-api gives the roster of a PAID CUSTOM challenge it has checked and the room's id
//           (t-<tid>-<16 random hex>); the seats follow the roster, the same on every ask.
// A seat is kept for KEEP_MS: an ask with the same q gets the same seat again (a lost answer, a
// phone that asks for a fresh ticket); an ask with another q is a new search and gives it up.
// Only phones of this server's protocol and numbers get a room (others: "version", update first).
import { MODE, PROTO } from './codec.js';
import { NUMBERS_V } from './gen/weapons.js';

export const MM = {
  POLL_MS: 2000,             // retry_ms: a waiting phone asks again this often
  STALE_MS: 10000,           // a waiting player not heard from for this long is dropped
  KEEP_MS: 45 * 60000,       // a seat is kept this long (longer than any match)
  BR_MAX: 100,
  BR_WAIT_MS: 60000,         // a BR starts once its first player waited this long (2 sides at least)
  TEAM_MAX: 4,               // players in a group, and a side of a custom room
  CODE_MS: 30 * 60000,       // a custom room's code lives this long without a start
  CODES: 1000,               // custom rooms waiting at most (each needs its owner's asks)
  WAITING: 5000,             // players waiting at most, all buckets together
  SEATS: 100000,             // seats kept at most (the oldest go first)
  MADE: 10000,               // paid rooms remembered at most (the oldest go first)
};

// players a side and sides of the quick modes (BR: every group its own side)
const SHAPE = { [MODE.SOLO]: 1, [MODE.DUO]: 2, [MODE.SQUAD]: 4 };
const PREFIX = { quick: 'q-', custom: 'c-' };
const ACCOUNT = /^[0-9a-f]{32}$/;
const Q = /^[A-Za-z0-9_-]{1,64}$/;
const CODE = /^[0-9]{6}$/;
const PAID_ROOM = /^t-[0-9a-f]{16}-[0-9a-f]{16}$/;   // t-<tid>-<16 random hex>: wa-api makes it as it binds the challenge
const text = (v, max) => (typeof v === 'string' ? v.slice(0, max) : '');

/**
 * An ask as wa-api sends it (JSON, host/sign.js) in the form ask() takes, or null when it is not
 * one: every field checked, unknown ones dropped (wa-api is trusted, but a bad field must never
 * break the matchmaker).
 */
export function askOf(v) {
  if (!v || typeof v !== 'object' || Array.isArray(v)) return null;
  if (typeof v.account !== 'string' || !ACCOUNT.test(v.account)) return null;
  const a = {
    account: v.account, name: text(v.name, 64), outfit: text(v.outfit, 64), q: '', mode: 0, proto: 0, numbers: 0,
    low: v.low === true, group: null, code: null, team: null, rules: null, start: v.start === true, paid: null,
    leave: v.leave === true,
  };
  if (a.leave) return a;
  if (typeof v.q !== 'string' || !Q.test(v.q)) return null;
  a.q = v.q;
  for (const k of ['mode', 'proto', 'numbers']) {
    if (!Number.isInteger(v[k]) || v[k] < 0 || v[k] > 0xffff) return null;
    a[k] = v[k];
  }
  if (v.group != null) {
    if (!Array.isArray(v.group) || v.group.length > MM.TEAM_MAX || !v.group.every((x) => typeof x === 'string' && ACCOUNT.test(x))) return null;
    a.group = [...v.group];
  }
  if (v.code != null) {
    if (v.code !== 'new' && !(typeof v.code === 'string' && CODE.test(v.code))) return null;
    a.code = v.code;
  }
  if (v.team != null) {
    if (v.team !== 0 && v.team !== 1) return null;
    a.team = v.team;
  }
  if (v.rules != null) {
    if (typeof v.rules !== 'object' || Array.isArray(v.rules) || Object.keys(v.rules).length > 32) return null;
    a.rules = v.rules;
  }
  if (v.paid != null) {
    const p = v.paid;
    if (!p || typeof p !== 'object' || typeof p.room !== 'string' || !PAID_ROOM.test(p.room) || !Array.isArray(p.roster)) return null;
    if (p.roster.length < 2 || p.roster.length > 2 * MM.TEAM_MAX) return null;
    const roster = [];
    const seen = new Set();
    for (const r of p.roster) {
      if (!r || typeof r.account !== 'string' || !ACCOUNT.test(r.account) || seen.has(r.account) || (r.team !== 0 && r.team !== 1)) return null;
      seen.add(r.account);
      roster.push({ account: r.account, team: r.team });
    }
    if (p.rules != null && (typeof p.rules !== 'object' || Array.isArray(p.rules) || Object.keys(p.rules).length > 32)) return null;
    a.paid = { room: p.room, roster, rules: p.rules ?? null };
  }
  return a;
}

/** The mode a two-sided room of these side sizes plays: 1 v 1, DUO or SQUAD. */
export const modeOfSides = (a, b) => (Math.max(a, b) <= 1 ? MODE.SOLO : Math.max(a, b) <= 2 ? MODE.DUO : MODE.SQUAD);

/** Drops a map's first (oldest) entries above max. */
function capOldest(map, max) {
  if (map.size <= max) return;
  for (const k of map.keys()) {
    map.delete(k);
    if (map.size <= max) return;
  }
}

/** Seats in slot order: side 0 takes the even slots, side 1 the odd ones (as room_harness and the tests). */
function seatsOf(sides) {
  const out = [];
  const n = Math.max(sides[0].length, sides[1].length);
  for (let i = 0; i < n; i++) {
    for (let t = 0; t < 2; t++) {
      if (i < sides[t].length) out.push({ ...sides[t][i], team: t });
    }
  }
  return out.map((p, slot) => ({ ...p, slot }));
}

export class Matchmaker {
  /**
   * host: { now() ms, roomId(prefix) a fresh unique room id, code() a fresh 6-digit code,
   * make(config) makes the room (core/room.js's config) }.
   */
  constructor(host) {
    this.host = host;
    this.buckets = new Map();        // bucket key -> Map account -> waiting entry
    this.where = new Map();          // account -> the bucket key it waits in
    this.seats = new Map();          // account -> {room, slot, team, mode, q, until}
    this.codes = new Map();          // code -> a custom room waiting for its start
    this.inCode = new Map();         // account -> the code of the custom room it is in
    this.made = new Map();           // paid room id -> until (made already)
    this.swept = -Infinity;
  }

  /**
   * One ask (wa-api's, for one account): {account, name, outfit, q, mode, proto, numbers, low,
   * group: [accounts] | null, code: null | 'new' | 6 digits, team: 0 | 1 | null, rules, start,
   * paid: {room, roster: [{account, team}], rules} | null, leave}.
   * -> a seat {ok, room, slot, team, mode} | {ok, wait, retry_ms, ...} | {ok: false, err}.
   */
  ask(a) {
    const now = this.host.now();
    this._sweep(now);
    if (a.leave) {
      this._unwait(a.account);
      this._leaveCodes(a.account);
      this.seats.delete(a.account);
      return { ok: true, left: true };
    }
    if (a.proto !== PROTO || a.numbers !== NUMBERS_V) return { ok: false, err: 'version' };
    const seat = this.seats.get(a.account);
    if (seat && seat.until > now && seat.q === a.q) return this._answer(seat);
    if (seat) this.seats.delete(a.account);       // a new search gives the old seat up
    if (a.paid) return this._paid(a, now);
    if (a.code) return this._custom(a, now);
    this._leaveCodes(a.account);
    return this._quick(a, now);
  }

  _answer(s) {
    return { ok: true, room: s.room, slot: s.slot, team: s.team, mode: s.mode };
  }

  _seat(p, room, mode, now) {
    const s = { room, slot: p.slot, team: p.team, mode, q: p.q ?? '', until: now + MM.KEEP_MS };
    this.seats.delete(p.account);                 // (re-inserted: the map stays oldest first)
    this.seats.set(p.account, s);
    capOldest(this.seats, MM.SEATS);
    return s;
  }

  /**
   * A room that could not be made (the host's make failed): its seats are given up, so its
   * players' next asks search again.
   */
  drop(room) {
    for (const [acc, s] of this.seats) if (s.room === room) this.seats.delete(acc);
    this.made.delete(room);
  }

  // ------------------------------------------------------------ quick match

  /** The bucket of an ask: its mode and its trust (wa-api's low: the account's, or any group member's). */
  _bucket(a) {
    return `${a.mode}:${a.low ? 'low' : 'n'}`;
  }

  _quick(a, now) {
    const shape = SHAPE[a.mode];
    if (!shape && a.mode !== MODE.BR) return { ok: false, err: 'bad' };
    const group = Array.isArray(a.group) && a.group.length > 1 ? [...new Set(a.group)].sort() : [a.account];
    if (!group.includes(a.account) || group.length > (shape ?? MM.TEAM_MAX)) return { ok: false, err: 'group' };
    const key = this._bucket(a);
    if (this.where.get(a.account) !== key) this._unwait(a.account);
    let b = this.buckets.get(key);
    if (!b) this.buckets.set(key, (b = new Map()));
    const old = b.get(a.account);
    if (!old && this.where.size >= MM.WAITING) return { ok: false, err: 'full' };
    b.set(a.account, {
      account: a.account, name: a.name ?? '', outfit: a.outfit ?? '', q: a.q ?? '',
      group: group.join(','), size: group.length, last: now,
      since: old && old.q === a.q && now - old.last < MM.STALE_MS ? old.since : now,
    });
    this.where.set(a.account, key);
    this._form(key, b, a, now);
    const seat = this.seats.get(a.account);
    if (seat) return this._answer(seat);
    return { ok: true, wait: true, retry_ms: MM.POLL_MS, waiting: b.size };
  }

  /** The groups of a bucket whose members all wait now, oldest first: [{members, since}]. */
  _units(b, now) {
    const byGroup = new Map();
    for (const e of b.values()) {
      if (now - e.last >= MM.STALE_MS) continue;
      let u = byGroup.get(e.group);
      if (!u) byGroup.set(e.group, (u = { members: [], since: e.since, size: e.size }));
      u.members.push(e);
      if (e.since < u.since) u.since = e.since;
    }
    const out = [];
    for (const u of byGroup.values()) if (u.members.length === u.size) out.push(u);
    out.sort((x, y) => x.since - y.since || (x.members[0].account < y.members[0].account ? -1 : 1));
    return out;
  }

  /** A full set from the oldest group on, if there is one: the room made, the seats given. */
  _form(key, b, a, now) {
    const units = this._units(b, now);
    if (units.length === 0) return;
    if (a.mode === MODE.BR) return this._formBr(key, b, units, a, now);
    const size = SHAPE[a.mode];
    const sides = [[], []];
    for (const u of units) {
      const t = sides[0].length + u.size <= size ? 0 : sides[1].length + u.size <= size ? 1 : -1;
      if (t < 0) continue;                           // (the oldest group always fits: it plays first)
      sides[t].push(...u.members);
      if (sides[0].length === size && sides[1].length === size) break;
    }
    if (sides[0].length !== size || sides[1].length !== size) return;
    const players = seatsOf(sides.map((s) => s.map((e) => ({ account: e.account, q: e.q }))));
    const room = this.host.roomId(PREFIX.quick);
    this._make({ id: room, mode: a.mode, teams: 2, maxPlayers: players.length, numbers: a.numbers, players, rules: null });
    this._seatAll(key, b, players, room, a.mode, now);
  }

  _formBr(key, b, units, a, now) {
    let total = 0;
    const take = [];
    for (const u of units) {
      if (total + u.size > MM.BR_MAX) continue;
      take.push(u);
      total += u.size;
    }
    const ready = total >= MM.BR_MAX || (take.length >= 2 && now - take[0].since >= MM.BR_WAIT_MS);
    if (!ready) return;
    const players = [];
    take.forEach((u, team) => { for (const e of u.members) players.push({ account: e.account, q: e.q, team }); });
    players.forEach((p, slot) => { p.slot = slot; });
    const room = this.host.roomId(PREFIX.quick);
    this._make({ id: room, mode: MODE.BR, teams: take.length, maxPlayers: players.length, numbers: a.numbers, players, rules: null });
    this._seatAll(key, b, players, room, MODE.BR, now);
  }

  /** A quick room's players: out of their bucket, into their seats. */
  _seatAll(key, b, players, room, mode, now) {
    for (const p of players) {
      b.delete(p.account);
      this.where.delete(p.account);
      this._seat(p, room, mode, now);
    }
    if (b.size === 0) this.buckets.delete(key);
  }

  _make(c) {
    this.host.make({
      id: c.id, mode: c.mode, map: 1, teams: c.teams, maxPlayers: c.maxPlayers, numbers: c.numbers ?? NUMBERS_V,
      players: c.players.map((p) => ({ slot: p.slot, team: p.team, account: p.account })), rules: c.rules ?? null,
    });
  }

  _unwait(account) {
    const key = this.where.get(account);
    if (key === undefined) return;
    this.where.delete(account);
    const b = this.buckets.get(key);
    if (!b) return;
    b.delete(account);
    if (b.size === 0) this.buckets.delete(key);
  }

  // ------------------------------------------------------------ custom rooms (codes)

  _custom(a, now) {
    this._unwait(a.account);
    if (a.code === 'new') {
      if (this.codes.size >= MM.CODES) return { ok: false, err: 'full' };
      this._leaveCodes(a.account);
      let code;
      do code = this.host.code(); while (this.codes.has(code));
      const c = { code, owner: a.account, rules: a.rules ?? null, numbers: a.numbers, created: now, members: new Map() };
      this.codes.set(code, c);
      this._member(c, a, 0, now);
      return this._lobby(c, a.account);
    }
    const c = this.codes.get(a.code);
    if (!c || !this._prune(c, now)) return { ok: false, err: 'code' };
    if (!c.members.has(a.account)) {
      this._leaveCodes(a.account);
      const t = a.team === 0 || a.team === 1 ? a.team : this._count(c, 0) <= this._count(c, 1) ? 0 : 1;
      if (this._count(c, t) >= MM.TEAM_MAX) return { ok: false, err: 'full' };
      this._member(c, a, t, now);
    } else {
      const m = c.members.get(a.account);
      m.last = now;
      m.q = a.q ?? m.q;
      if ((a.team === 0 || a.team === 1) && a.team !== m.team && this._count(c, a.team) < MM.TEAM_MAX) m.team = a.team;
    }
    if (a.start) {
      if (a.account !== c.owner) return { ok: false, err: 'owner' };
      if (this._count(c, 0) === 0 || this._count(c, 1) === 0) return { ok: false, err: 'sides' };
      return this._startCustom(c, a, now);
    }
    return this._lobby(c, a.account);
  }

  /**
   * Drops a code's members who stopped asking; false (the code dropped) when it is older than
   * CODE_MS or its owner stopped asking.
   */
  _prune(c, now) {
    const owner = c.members.get(c.owner);
    if (now - c.created >= MM.CODE_MS || !owner || now - owner.last >= MM.STALE_MS) {
      this._dropCode(c);
      return false;
    }
    for (const [acc, m] of c.members) {
      if (now - m.last < MM.STALE_MS) continue;
      c.members.delete(acc);
      if (this.inCode.get(acc) === c.code) this.inCode.delete(acc);
    }
    return true;
  }

  _member(c, a, team, now) {
    c.members.set(a.account, { account: a.account, name: a.name ?? '', outfit: a.outfit ?? '', team, q: a.q ?? '', joined: now, last: now });
    this.inCode.set(a.account, c.code);
  }

  _dropCode(c) {
    this.codes.delete(c.code);
    for (const acc of c.members.keys()) if (this.inCode.get(acc) === c.code) this.inCode.delete(acc);
  }

  _count(c, t) {
    let n = 0;
    for (const m of c.members.values()) if (m.team === t) n++;
    return n;
  }

  _lobby(c, account) {
    const members = [...c.members.values()]
      .sort((x, y) => x.joined - y.joined)
      .map((m) => ({ name: m.name, team: m.team, owner: m.account === c.owner }));
    return { ok: true, wait: true, retry_ms: MM.POLL_MS, code: c.code, owner: account === c.owner, members };
  }

  _startCustom(c, a, now) {
    const ordered = [...c.members.values()].sort((x, y) => x.joined - y.joined);
    const sides = [0, 1].map((t) => ordered.filter((m) => m.team === t).map((m) => ({ account: m.account, q: m.q })));
    const players = seatsOf(sides);
    const mode = modeOfSides(sides[0].length, sides[1].length);
    const room = this.host.roomId(PREFIX.custom);
    this._make({ id: room, mode, teams: 2, maxPlayers: players.length, numbers: c.numbers, players, rules: c.rules });
    this._dropCode(c);
    for (const p of players) this._seat(p, room, mode, now);
    return this._answer(this.seats.get(a.account));
  }

  _leaveCodes(account) {
    const code = this.inCode.get(account);
    if (code === undefined) return;
    this.inCode.delete(account);
    const c = this.codes.get(code);
    if (!c) return;
    c.members.delete(account);
    if (account === c.owner || c.members.size === 0) this._dropCode(c);
  }

  // ------------------------------------------------------------ paid rooms

  _paid(a, now) {
    const { room, roster } = a.paid;
    const sides = [0, 1].map((t) => roster
      .filter((p) => p.team === t)
      .map((p) => ({ account: p.account, q: '' }))
      .sort((x, y) => (x.account < y.account ? -1 : 1)));
    if (sides[0].length === 0 || sides[1].length === 0) return { ok: false, err: 'bad' };
    const players = seatsOf(sides);
    const me = players.find((p) => p.account === a.account);
    if (!me) return { ok: false, err: 'player' };
    const mode = modeOfSides(sides[0].length, sides[1].length);
    if (!((this.made.get(room) ?? 0) > now)) {
      this._make({ id: room, mode, teams: 2, maxPlayers: players.length, numbers: a.numbers, players, rules: a.paid.rules });
      this.made.delete(room);
      this.made.set(room, now + MM.KEEP_MS);
      capOldest(this.made, MM.MADE);
    }
    this._unwait(a.account);
    this._leaveCodes(a.account);
    return { ok: true, room, slot: me.slot, team: me.team, mode };
  }

  // ------------------------------------------------------------ upkeep

  /** Drops who stopped asking, old codes and old seats (at most once a second). */
  _sweep(now) {
    if (now - this.swept < 1000) return;
    this.swept = now;
    for (const [key, b] of this.buckets) {
      for (const [acc, e] of b) {
        if (now - e.last >= MM.STALE_MS) {
          b.delete(acc);
          this.where.delete(acc);
        }
      }
      if (b.size === 0) this.buckets.delete(key);
    }
    for (const c of [...this.codes.values()]) this._prune(c, now);
    for (const [acc, s] of this.seats) if (s.until <= now) this.seats.delete(acc);
    for (const [room, until] of this.made) if (until <= now) this.made.delete(room);
  }

  /** How many wait, per bucket (the hosts' stats). */
  stats() {
    const out = {};
    for (const [key, b] of this.buckets) out[key] = b.size;
    return { waiting: out, codes: this.codes.size, seats: this.seats.size };
  }
}
