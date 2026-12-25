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
// A quick 1 v 1's, DUO's or SQUAD's seat also names whom the match card names (vs: VS <NAME>, a player of the
// other side; with: WITH <NAME>, a teammate), the last of each side by slot, as the Godot game's card did; the
// players of every other room know each other's names before it, or read them in it.
// A seat is kept for KEEP_MS: an ask with the same q gets the same seat again (a lost answer, a
// phone that asks for a fresh ticket); an ask with another q is a new search and gives it up.
// Only phones of this server's protocol and numbers get a room (others: "version", update first).
//
// THE MAP (maps.js). An ask says which maps its phone has; a room is played on the first map of its
// mode's list (the host's, else the code's own) that every phone in it has, and a seat on another
// map than the first arena names it (map). A custom room is played on the map its host picked (its
// rules' map), when that map is open here (the host's `open`) and all its phones have it. A paid room keeps the map it was made on, by its first
// player's phone: another player whose phone has not got it updates first ("version").
//
// A HOST THAT CAN BE FULL answers two more questions (the Node host with MATCH_FULL_AT: node/
// place.js; without them nothing below changes). A new search and a new code are turned away
// ("full") while the host has no room for them; who waits already keeps his place and is never sent
// away: a set that is full waits until a room can be made, and the oldest play first. The owner's
// START hears "full" too, and his lobby and its code stay. A paid room is never asked about: its
// fee is taken.
//
// WHO MAY MEET WHOM (design MATCHMAKING: BLOCKS AND FRIENDS ONLY). An ask may carry the player's
// block list (blocked: accounts) and, only while wa-api's runtime setting match_friends_only is on and
// the player's DUEL CHALLENGES FROM is FRIENDS, his friends (friends: the only accounts he may
// meet). Two players never get one quick room when either blocks the other, nor when either is
// friends-only and the other is not his friend; the members of one group never count against each
// other (they chose each other). A custom room never takes a player who blocks one of its members
// or is blocked by one (DUEL CHALLENGES FROM never counts there, as in the Godot game). Paid rooms
// follow their roster. The lists live only in the waiting entry of that search, in memory: never
// written anywhere, never logged, gone with the entry. Old phones send none: nothing changes.
import { MODE, PROTO } from './codec.js';
import { NUMBERS_V } from './gen/weapons.js';
import { FIRST_MAP, MAPS_OF_MODE, mapFor, mapList } from './maps.js';
import { BAY_MAP } from './bay/map.js';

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
  BLOCKED_MAX: 200,          // accounts in an ask's block list (the game keeps so many blocks at most; wa-api reads this)
  FRIENDS_MAX: 50,           // accounts in an ask's friends-only list (the games keep 50 friends at most)
  STARTS: 8,                 // with lists in a bucket: the oldest groups a room is tried around, each ask
  LOOKED: 24,                // DUO, SQUAD: the groups two full sides are looked for among, going back over the choices ...
  STEPS: 400,                // ... in so many steps at most around each of them
};

// players a side and sides of the quick modes (BR: every group its own side)
const SHAPE = { [MODE.SOLO]: 1, [MODE.DUO]: 2, [MODE.SQUAD]: 4 };
const PREFIX = { quick: 'q-', custom: 'c-' };
const ACCOUNT = /^[0-9a-f]{32}$/;
const Q = /^[A-Za-z0-9_-]{1,64}$/;
const CODE = /^[0-9]{6}$/;
const PAID_ROOM = /^t-[0-9a-f]{16}-[0-9a-f]{16}$/;   // t-<tid>-<16 random hex>: wa-api makes it as it binds the challenge
const text = (v, max) => (typeof v === 'string' ? v.slice(0, max) : '');

/** An ask's list of accounts (blocked, friends): undefined when it is not one, null when absent. */
function accountList(v, max) {
  if (v == null) return null;
  if (!Array.isArray(v) || v.length > max || !v.every((x) => typeof x === 'string' && ACCOUNT.test(x))) return undefined;
  return [...new Set(v)];
}

/**
 * May x and y (waiting entries or custom room members: {account, blocked, friends}, each list a Set
 * or null) play in one room? Not when either blocks the other, nor when either is friends-only and
 * the other is not on his list.
 */
export function mayMeet(x, y) {
  if (x.blocked?.has(y.account) || y.blocked?.has(x.account)) return false;
  if (x.friends && !x.friends.has(y.account)) return false;
  return !(y.friends && !y.friends.has(x.account));
}

const picky = (e) => !!(e.blocked || e.friends);
// the lists as a waiting entry keeps them: no blocks is null; a friends-only list stays a Set even
// when it is empty (friends-only with no friends: meets nobody)
const blockSet = (list) => (list && list.length ? new Set(list) : null);
const friendSet = (list) => (list ? new Set(list) : null);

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
    leave: v.leave === true, blocked: null, friends: null, maps: mapList(v.maps),
  };
  if (a.leave) return a;
  if (a.maps === undefined) return null;
  a.blocked = accountList(v.blocked, MM.BLOCKED_MAX);
  a.friends = accountList(v.friends, MM.FRIENDS_MAX);
  if (a.blocked === undefined || a.friends === undefined) return null;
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

/** The name of a side's last player that has one (loading.gd team_info: the last by slot), never of `me`; '': nobody. */
function lastName(side, me = '') {
  for (let i = side.length - 1; i >= 0; i--) if (side[i].name && side[i].account !== me) return side[i].name;
  return '';
}

export class Matchmaker {
  /**
   * host: { now() ms, roomId(prefix) a fresh unique room id, code() a fresh 6-digit code,
   * make(config) makes the room (core/room.js's config) }; maps: its own list of a mode's maps
   * ({mode: [map, ...]}, maps.js MAPS_OF_MODE without it); open: the maps the host of a custom room
   * may pick here (the first arena alone without it); and, for a host that can be full:
   * fits(mode, n) whether a room of n players can be made now, full(mode, n) whether a new search
   * for one is turned away; and back: true for a host that says of every room good(id) or drop(id):
   * a lobby whose START got no room is then there again. duelGun: 'deal' and the guns of a quick
   * 1 v 1 are dealt (its config says deal: true); else a player picks them, and no config says a word.
   */
  constructor(host) {
    this.host = host;
    this.open = (host.open ?? [FIRST_MAP]).filter((id) => id !== BAY_MAP);   // (the big map is no custom room's)
    this.bay = host.bay ?? null;     // {full, least, most}: BR is the big map's match, everybody alone (_formBay)
    this.buckets = new Map();        // bucket key -> Map account -> waiting entry
    this.where = new Map();          // account -> the bucket key it waits in
    this.seats = new Map();          // account -> {room, slot, team, mode, map, q, until}
    this.codes = new Map();          // code -> a custom room waiting for its start
    this.inCode = new Map();         // account -> the code of the custom room it is in
    this.starting = new Map();       // room id -> the lobby it was started from, until it is made (host.back)
    this.made = new Map();           // paid room id -> {map, until} (made already)
    this.swept = -Infinity;
  }

  /**
   * One ask (wa-api's, for one account): {account, name, outfit, q, mode, proto, numbers, low,
   * group: [accounts] | null, code: null | 'new' | 6 digits, team: 0 | 1 | null, rules, start,
   * paid: {room, roster: [{account, team}], rules} | null, leave, blocked: [accounts] | null,
   * friends: [accounts] | null (friends only: the only accounts it may meet), maps: [the maps its phone has]}.
   * -> a seat {ok, room, slot, team, mode[, map][, vs][, with]} | {ok, wait, retry_ms, ...} | {ok: false, err}.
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
    const out = { ok: true, room: s.room, slot: s.slot, team: s.team, mode: s.mode };
    if (s.map !== FIRST_MAP) out.map = s.map;
    if (s.vs) out.vs = s.vs;
    if (s.with) out.with = s.with;
    return out;
  }

  /** The map of a room of this mode: the first of the mode's list that every one of these phones (each one's maps) has. */
  _mapOf(mode, phones) {
    return mapFor(this.host.maps?.[mode] ?? MAPS_OF_MODE[mode], phones);
  }

  _seat(p, room, mode, map, now) {
    const s = { room, slot: p.slot, team: p.team, mode, map, q: p.q ?? '', until: now + MM.KEEP_MS, vs: p.vs ?? '', with: p.with ?? '' };
    this.seats.delete(p.account);                 // (re-inserted: the map stays oldest first)
    this.seats.set(p.account, s);
    capOldest(this.seats, MM.SEATS);
    return s;
  }

  /**
   * A room that could not be made (the host's make failed) or that is gone: its seats are given up,
   * so its players' next asks search again.
   */
  drop(room) {
    const lobby = this.starting.get(room);
    if (lobby) this._lobbyBack(lobby, room);
    for (const [acc, s] of this.seats) if (s.room === room) this.seats.delete(acc);
    this.made.delete(room);
  }

  /** A room that is made. */
  good(room) {
    this.starting.delete(room);
  }

  /** The lobby of a START that got no room, with its code: who is still in it goes on there. */
  _lobbyBack(c, room) {
    this.starting.delete(room);
    for (const acc of [...c.members.keys()]) if (this.seats.get(acc)?.room !== room) c.members.delete(acc);   // (gone elsewhere since)
    if (!c.members.has(c.owner) || this.codes.has(c.code)) return;
    this.codes.set(c.code, c);
    for (const acc of c.members.keys()) this.inCode.set(acc, c.code);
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
    const bay = a.mode === MODE.BR && this.bay;
    if (!group.includes(a.account) || group.length > (shape ?? (bay ? 1 : MM.TEAM_MAX))) return { ok: false, err: 'group' };
    if (bay && !a.maps.includes(BAY_MAP)) return { ok: false, err: 'version' };
    const key = this._bucket(a);
    if (this.where.get(a.account) !== key) this._unwait(a.account);
    let b = this.buckets.get(key);
    if (!b) this.buckets.set(key, (b = new Map()));
    const old = b.get(a.account);
    if (!old && (this.where.size >= MM.WAITING || this._turnedAway(b, group, a.mode, shape ? 2 * shape : b.size + 1, now))) {
      if (b.size === 0) this.buckets.delete(key);
      return { ok: false, err: 'full' };
    }
    const same = !!old && old.q === a.q && now - old.last < MM.STALE_MS;
    if (old && !same) this._search(a.mode, 'gone');
    if (!same) this._search(a.mode, 'begun');
    b.set(a.account, {
      account: a.account, name: a.name ?? '', outfit: a.outfit ?? '', q: a.q ?? '',
      group: group.join(','), size: group.length, last: now, since: same ? old.since : now,
      blocked: blockSet(a.blocked), friends: friendSet(a.friends),   // (this search's own, latest ask)
      maps: a.maps,
    });
    this.where.set(a.account, key);
    this._form(key, b, a, now);
    const seat = this.seats.get(a.account);
    if (seat) return this._answer(seat);
    if (bay && now - b.get(a.account)?.since >= MM.BR_WAIT_MS && b.size < this.bay.least) {
      this._unwait(a.account);                     // too few came in his minute: friendly words, and he is free again
      this._search(MODE.BR, 'gone');
      return { ok: false, err: 'few' };
    }
    return { ok: true, wait: true, retry_ms: MM.POLL_MS, waiting: b.size };
  }

  /**
   * Is a new search in bucket b turned away (a room of n in this mode)? Never when the player's
   * party waits there already: it plays together or not at all.
   */
  _turnedAway(b, group, mode, n, now) {
    if (!this.host.full) return false;
    const party = group.join(',');
    for (const x of group) {
      const e = b.get(x);
      if (e && e.group === party && now - e.last < MM.STALE_MS) return false;
    }
    return this.host.full(mode, n);
  }

  /** Has the host no room for n players now? */
  _noRoom(mode, n) {
    return !!this.host.fits && !this.host.fits(mode, n);
  }

  /** How many players wait for this mode. */
  waitFor(mode) {
    let n = 0;
    for (const trust of ['n', 'low']) n += this.buckets.get(`${mode}:${trust}`)?.size ?? 0;
    return n;
  }

  /**
   * The groups of a bucket whose members all wait now, oldest first: [{members, since, size,
   * picky, at}] (picky: a member carries a block list or a friends-only list; at: its place).
   */
  _units(b, now) {
    const byGroup = new Map();
    for (const e of b.values()) {
      if (now - e.last >= MM.STALE_MS) continue;
      let u = byGroup.get(e.group);
      if (!u) byGroup.set(e.group, (u = { members: [], since: e.since, size: e.size, picky: false }));
      u.members.push(e);
      if (e.since < u.since) u.since = e.since;
      if (picky(e)) u.picky = true;
    }
    const out = [];
    for (const u of byGroup.values()) if (u.members.length === u.size) out.push(u);
    out.sort((x, y) => x.since - y.since || (x.members[0].account < y.members[0].account ? -1 : 1));
    out.forEach((u, i) => { u.at = i; });
    return out;
  }

  /** May group u share a room with the groups taken (mayMeet for every member of u and of them)? */
  _fits(u, taken, pickyTaken) {
    if (!u.picky && !pickyTaken) return true;
    for (const v of taken) for (const x of u.members) for (const y of v.members) if (!mayMeet(x, y)) return false;
    return true;
  }

  /**
   * The groups a room is tried around, in order: the oldest group; and when any group of the
   * bucket carries a list (a room around the oldest may then be impossible: a block, a friends-only
   * player without his friends there), the next oldest up to MM.STARTS and the asking player's own
   * group, so a player nobody may meet never holds the others up, and each one is tried on its
   * own asks whatever waits ahead of it.
   */
  _starts(units, a) {
    if (!units.some((u) => u.picky)) return [0];
    const out = [];
    for (let i = 0; i < units.length && i < MM.STARTS; i++) out.push(i);
    const mine = units.findIndex((u) => u.members.some((e) => e.account === a.account));
    if (mine >= MM.STARTS) out.push(mine);
    return out;
  }

  /** A full set from the oldest group on, if there is one: the room made, the seats given. */
  _form(key, b, a, now) {
    const units = this._units(b, now);
    if (units.length === 0) return;
    if (a.mode === MODE.BR) return this.bay ? this._formBay(key, b, units, a, now) : this._formBr(key, b, units, a, now);
    const size = SHAPE[a.mode];
    const starts = this._starts(units, a);
    const looked = size > 1 ? this._looked(units, size) : [];
    const around = size > 1 ? [...new Set([...looked.map((u) => u.at), ...starts])].sort((x, y) => x - y) : starts;
    for (const first of around) {
      const sides = (starts.includes(first) ? this._sides(units, first, size) : null)
        ?? (size > 1 ? this._sidesOf(looked, units[first], size) : null);
      if (!sides) continue;
      if (this._noRoom(a.mode, 2 * size)) return;                    // (they wait on, in their order)
      const players = seatsOf(sides.map((s) => s.map((e) => ({ account: e.account, q: e.q }))));
      const room = this.host.roomId(PREFIX.quick);
      const map = this._mapOf(a.mode, sides.flat().map((e) => e.maps));
      const deal = a.mode === MODE.SOLO && this.host.duelGun === 'deal';
      this._make({ id: room, mode: a.mode, map, teams: 2, maxPlayers: players.length, numbers: a.numbers, players, rules: null, deal });
      for (const p of players) {
        p.vs = lastName(sides[1 - p.team]);
        p.with = lastName(sides[p.team], p.account);
      }
      this._seatAll(key, b, players, room, a.mode, map, now);
      return;
    }
  }

  /**
   * Two full sides of `size` around the group units[first], then the others oldest first (a group
   * goes to the first side it fits, never with one it may not meet); null when they do not fill.
   * Each side's groups in the order they came, the side with the oldest group first (around the
   * oldest group: exactly the order they were taken in).
   */
  _sides(units, first, size) {
    const sides = [[], []];
    const n = [0, 0];
    const taken = [];
    let pickyTaken = false;
    for (let i = -1; i < units.length; i++) {
      if (i === first) continue;
      const u = units[i < 0 ? first : i];
      const t = n[0] + u.size <= size ? 0 : n[1] + u.size <= size ? 1 : -1;
      if (t < 0 || !this._fits(u, taken, pickyTaken)) continue;   // (the first group always fits: it plays first)
      sides[t].push(u);
      n[t] += u.size;
      taken.push(u);
      pickyTaken ||= u.picky;
      if (n[0] === size && n[1] === size) {
        const order = sides.map((s) => s.sort((x, y) => x.at - y.at));
        if (order[1][0].at < order[0][0].at) order.reverse();
        return order.map((s) => s.flatMap((x) => x.members));
      }
    }
    return null;
  }

  /**
   * The groups _sidesOf looks among, oldest first, MM.LOOKED at most: of those without a list the oldest of each
   * size, as many as one room can hold (more of them never help), then the oldest of the others.
   */
  _looked(units, size) {
    const n = [0, 0, 0, 0, 0];
    const out = units.filter((u) => !u.picky && ++n[u.size] <= Math.floor((2 * size) / u.size));
    for (const u of units) {
      if (out.length >= MM.LOOKED) break;
      if (u.picky) out.push(u);
    }
    return out.sort((x, y) => x.at - y.at);
  }

  /**
   * Two full sides with the group first and groups that came after it, or null: where _sides keeps every choice,
   * this one goes back over them (a group on the other side, or left out), the older groups first. Every group stays
   * whole, and none is put with one it may not meet.
   */
  _sidesOf(looked, first, size) {
    const rest = looked.filter((u) => u.at > first.at);
    const sides = [[first], []];
    const n = [first.size, 0];
    const taken = [first];
    let steps = MM.STEPS;
    const fill = (i, left) => {
      if (n[0] === size && n[1] === size) return true;
      if (i >= rest.length || n[0] + n[1] + left < 2 * size || --steps < 0) return false;
      const u = rest[i];
      if (this._fits(u, taken, taken.some((x) => x.picky))) {
        for (let t = 0; t < 2; t++) {
          if (n[t] + u.size > size || (t === 1 && n[0] === n[1])) continue;   // (two sides as full as each other: one try)
          sides[t].push(u);
          n[t] += u.size;
          taken.push(u);
          if (fill(i + 1, left - u.size)) return true;
          sides[t].pop();
          n[t] -= u.size;
          taken.pop();
        }
      }
      return fill(i + 1, left - u.size);
    };
    if (!fill(0, rest.reduce((s, u) => s + u.size, 0))) return null;
    return sides.map((s) => s.flatMap((x) => x.members));
  }

  _formBr(key, b, units, a, now) {
    for (const first of this._starts(units, a)) {
      let total = 0;
      const take = [];
      let pickyTaken = false;
      for (let i = -1; i < units.length; i++) {
        if (i === first) continue;
        const u = units[i < 0 ? first : i];
        if (total + u.size > MM.BR_MAX || !this._fits(u, take, pickyTaken)) continue;
        take.push(u);
        total += u.size;
        pickyTaken ||= u.picky;
      }
      take.sort((x, y) => x.at - y.at);                              // its teams oldest first
      const ready = total >= MM.BR_MAX || (take.length >= 2 && now - take[0].since >= MM.BR_WAIT_MS);
      if (!ready) continue;
      if (!this._noRoom(MODE.BR, total)) this._startBr(key, b, take, a, now);
      return;
    }
  }

  /**
   * The big map's match: everybody alone. It begins at once with `full` people in the line (up to `most` of them), and with
   * `least` once the oldest has waited BR_WAIT_MS.
   */
  _formBay(key, b, units, a, now) {
    for (const first of this._starts(units, a)) {
      const take = [];
      for (let i = -1; i < units.length && take.length < this.bay.most; i++) {
        const u = units[i < 0 ? first : i];
        if (i !== first && this._fits(u, take, take.some((o) => o.picky))) take.push(u);
      }
      take.sort((x, y) => x.at - y.at);
      if (take.length < this.bay.full && (take.length < this.bay.least || now - take[0].since < MM.BR_WAIT_MS)) continue;
      if (!this._noRoom(MODE.BR, take.length)) this._startBr(key, b, take, a, now, BAY_MAP);
      return;
    }
  }

  _startBr(key, b, take, a, now, on = 0) {
    const players = [];
    take.forEach((u, team) => { for (const e of u.members) players.push({ account: e.account, q: e.q, team }); });
    players.forEach((p, slot) => { p.slot = slot; });
    const room = this.host.roomId(PREFIX.quick);
    const map = on || this._mapOf(MODE.BR, take.flatMap((u) => u.members.map((e) => e.maps)));
    this._make({ id: room, mode: MODE.BR, map, teams: take.length, maxPlayers: players.length, numbers: a.numbers, players, rules: null });
    this._seatAll(key, b, players, room, MODE.BR, map, now);
  }

  /** A quick room's players: out of their bucket, into their seats. */
  _seatAll(key, b, players, room, mode, map, now) {
    for (const p of players) {
      this._search(mode, 'seated', now - b.get(p.account).since);
      b.delete(p.account);
      this.where.delete(p.account);
      this._seat(p, room, mode, map, now);
    }
    if (b.size === 0) this.buckets.delete(key);
  }

  _make(c) {
    const config = {
      id: c.id, mode: c.mode, map: c.map, teams: c.teams, maxPlayers: c.maxPlayers, numbers: c.numbers ?? NUMBERS_V,
      players: c.players.map((p) => ({ slot: p.slot, team: p.team, account: p.account })), rules: c.rules ?? null,
    };
    if (c.deal) config.deal = true;
    this.host.make(config);
  }

  _unwait(account) {
    const key = this.where.get(account);
    if (key === undefined) return;
    this.where.delete(account);
    const b = this.buckets.get(key);
    if (!b) return;
    if (b.delete(account)) this._search(parseInt(key, 10), 'gone');
    if (b.size === 0) this.buckets.delete(key);
  }

  /** Tells a host that counts them (its search) of a player's search for a quick match: 'begun', 'seated' after ms, or 'gone' without a seat. */
  _search(mode, what, ms = 0) {
    this.host.search?.(mode, what, ms);
  }

  // ------------------------------------------------------------ custom rooms (codes)

  _custom(a, now) {
    this._unwait(a.account);
    if (a.code === 'new') {
      if (this.codes.size >= MM.CODES || this.host.full?.(MODE.SOLO, 2)) return { ok: false, err: 'full' };   // (the smallest room)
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
      // a room with a member he blocks or who blocks him: as if there were no such code
      const me = { account: a.account, blocked: blockSet(a.blocked), friends: null };
      for (const m of c.members.values()) if (!mayMeet(m, me)) return { ok: false, err: 'code' };
      this._leaveCodes(a.account);
      const t = a.team === 0 || a.team === 1 ? a.team : this._count(c, 0) <= this._count(c, 1) ? 0 : 1;
      if (this._count(c, t) >= MM.TEAM_MAX) return { ok: false, err: 'full' };
      this._member(c, a, t, now);
    } else {
      const m = c.members.get(a.account);
      m.last = now;
      m.q = a.q ?? m.q;
      m.maps = a.maps;
      m.blocked = blockSet(a.blocked);
      if ((a.team === 0 || a.team === 1) && a.team !== m.team && this._count(c, a.team) < MM.TEAM_MAX) m.team = a.team;
      // a block made in the lobby: of two members who may not meet, the one who came later leaves
      this._keepApart(c);
      if (!c.members.has(a.account)) return { ok: false, err: 'code' };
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
    c.members.set(a.account, {
      account: a.account, name: a.name ?? '', outfit: a.outfit ?? '', team, q: a.q ?? '', joined: now, last: now,
      blocked: blockSet(a.blocked), friends: null, maps: a.maps,
    });
    this.inCode.set(a.account, c.code);
  }

  /**
   * Of the room's members, in the order they came (the owner first), each one who may not meet a
   * member kept before him leaves the room (his next ask: "code").
   */
  _keepApart(c) {
    const kept = [];
    for (const m of [...c.members.values()]) {
      if (kept.every((k) => mayMeet(k, m))) {
        kept.push(m);
        continue;
      }
      c.members.delete(m.account);
      if (this.inCode.get(m.account) === c.code) this.inCode.delete(m.account);
    }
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
    if (this._noRoom(mode, players.length)) return { ok: false, err: 'full' };       // (the lobby and its code stay)
    const room = this.host.roomId(PREFIX.custom);
    const phones = ordered.map((m) => m.maps), picked = c.rules?.map;
    const map = this.open.includes(picked) && phones.every((maps) => maps.includes(picked)) ? picked : this._mapOf(mode, phones);
    this._make({ id: room, mode, map, teams: 2, maxPlayers: players.length, numbers: c.numbers, players, rules: c.rules });
    this._dropCode(c);
    if (this.host.back) this.starting.set(room, c);
    for (const p of players) this._seat(p, room, mode, map, now);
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
    let made = this.made.get(room);
    if (!(made?.until > now)) {
      made = { map: this._mapOf(mode, [a.maps]), until: now + MM.KEEP_MS };
      this._make({ id: room, mode, map: made.map, teams: 2, maxPlayers: players.length, numbers: a.numbers, players, rules: a.paid.rules });
      this.made.delete(room);
      this.made.set(room, made);
      capOldest(this.made, MM.MADE);
    }
    if (made.map !== FIRST_MAP && !a.maps.includes(made.map)) return { ok: false, err: 'version' };
    this._unwait(a.account);
    this._leaveCodes(a.account);
    return this._answer({ room, slot: me.slot, team: me.team, mode, map: made.map });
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
          this._search(parseInt(key, 10), 'gone');
        }
      }
      if (b.size === 0) this.buckets.delete(key);
    }
    for (const c of [...this.codes.values()]) this._prune(c, now);
    for (const [acc, s] of this.seats) if (s.until <= now) this.seats.delete(acc);
    for (const [room, m] of this.made) if (m.until <= now) this.made.delete(room);
  }

  /** How many wait, per bucket (the hosts' stats). */
  stats() {
    const out = {};
    for (const [key, b] of this.buckets) out[key] = b.size;
    return { waiting: out, codes: this.codes.size, seats: this.seats.size };
  }
}
