// What a phone knows when it joins late, comes back after its line dropped or its app was closed, or finds
// its room made again from the save (design/MATCH_SERVER.txt RECONNECT): everything that still lasts, as
// one that never went away knows it. The walls that stand and those that went, who is out and who is
// knocked, the round's kills, who is there, the round and its clocks, and the match's result.
// `Known` is the phone's own bookkeeping (Net.Protocol/Match/MatchView.cs, and what
// Game/Online/OnlineArenaView.cs and OnlineFighterView.cs make of it), nothing more.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import * as C from '../src/core/combat.js';
import { LIMITS } from '../src/core/room.js';
import { C as CT, S, EV, BTN, KICK, PHASE, q } from '../src/core/codec.js';
import { DOWN_FLAG } from '../src/core/rules.js';
import { SHIELD, FIGHTER } from '../src/core/gen/weapons.js';
import { makeRoom, join, play, restart, brawler, Phone, TICK_MS } from './room_harness.mjs';

const ticksOf = (ms) => Math.ceil(ms / TICK_MS);
const ready = (phones) => phones.forEach((p) => p.send({ type: CT.READY, ready: 1 }));
const DEAD = 1 << 10, KNOCKED = 1 << 8;            // others' flags
const ME_ALIVE = 1 << 3, ME_KNOCKED = 1 << 4;      // YOUR STATE's

/** What a phone knows of the match from the messages it heard, kept as its code keeps it. */
class Known {
  constructor() {
    this.newest = -1;
    this.you = -1;
    this.walls = new Map();
    this.how = new Map();       // slot -> 'up' | 'knocked' | 'out'
    this.feed = [];             // the kill feed: DOWN and REVIVED, as told
    this.round = null;
    this.roster = [];
    this.result = null;
  }

  /** What `phone` got since the last call; `upTo`: only its first messages (the rest was lost with its line). */
  hear(phone, upTo = phone.rx.length) {
    for (let i = phone.heard ?? 0; i < upTo; i++) this.take(phone.rx[i]);
    phone.heard = upTo;
    return this;
  }

  take(m) {
    if (m.type === S.WELCOME) {
      this.you = m.you;
      if (m.tick < this.newest) this.walls.clear();              // a room that restarted
      this.newest = -1;
    } else if (m.type === S.ROSTER) this.roster = m.players;
    else if (m.type === S.RESULT) this.result = m;
    else if (m.type === S.ROUND) {
      const was = this.round;
      this.round = m;
      if (was ? m.round !== was.round || (m.phase === PHASE.PREP && was.phase !== PHASE.PREP) : m.phase === PHASE.PREP) {
        this.walls.clear();
        this.how.clear();
        for (const p of this.roster) if (p.flags & 4) this.how.set(p.slot, 'out');
      }
    } else if (m.type === S.SNAPSHOT) {
      this.newest = m.tick;
      this.how.set(this.you, !(m.me.flags & ME_ALIVE) ? 'out' : m.me.flags & ME_KNOCKED ? 'knocked' : 'up');
      for (const o of m.others) this.how.set(o.slot, o.flags & DEAD ? 'out' : o.flags & KNOCKED ? 'knocked' : 'up');
      for (const e of m.events) this.event(e);
    }
  }

  event(e) {
    if (e.kind === EV.WALL) this.walls.set(e.id, { id: e.id, team: e.team, x: e.x, y: e.y, z: e.z, yaw: e.yaw, hp: e.hp });
    else if (e.kind === EV.WALL_HP) {
      if (this.walls.has(e.id)) this.walls.get(e.id).hp = e.hp;
    } else if (e.kind === EV.WALL_GONE) this.walls.delete(e.id);
    else if (e.kind === EV.DOWN) {
      this.how.set(e.victim, e.flags & DOWN_FLAG.OUT ? 'out' : 'knocked');
      this.feed.push(`${e.by} ${e.flags & DOWN_FLAG.OUT ? 'out' : 'knocked'} ${e.victim}`);
    } else if (e.kind === EV.REVIVED) {
      this.how.set(e.slot, 'up');
      this.feed.push(`${e.by} revived ${e.slot}`);
    }
  }

  /** Everything that lasts, comparable. */
  all() {
    const { type, ...round } = this.round;
    return {
      walls: [...this.walls.values()].sort((a, b) => a.id - b.id), round,
      how: this.roster.map((p) => this.how.get(p.slot) ?? 'up'), roster: this.roster, result: this.result,
    };
  }
}

/** The walls standing in the room, as a phone should know them. */
const standing = (m) => m.walls.filter((w) => w.on).map((w) => ({
  id: w.id, team: w.team, x: q.pos16(w.x), y: q.pos16(w.y), z: q.pos16(w.z), yaw: q.yaw16(w.yaw), hp: Math.round(w.hp),
})).sort((a, b) => a.id - b.id);

/** A match of `perTeam` a side in the FIGHT of its first round, its phones and what each knows. */
function fighting(perTeam = 1) {
  const { host, room } = makeRoom({ perTeam });
  const phones = join(room, perTeam * 2);
  for (const p of phones) p.answers = true;
  ready(phones);
  to(host, room, phones, PHASE.FIGHT);
  const knows = phones.map((p) => new Known().hear(p));
  return { host, room, m: room.match, phones, knows };
}

function to(host, room, phones, phase, limit = ticksOf(60000)) {
  for (let i = 0; i < limit && room.match.phase !== phase; i++) play(host, room, phones, 1);
  assert.equal(room.match.phase, phase);
}

/** Slot s puts a wall up at (x, z), as its WALL does; its id. */
function wall(m, s, x, z, yaw = 0) {
  const f = m.fighters[s], b = f.m.body, was = [b.x, b.y, b.z];
  f.walls = 3; f.wallsUsed = 0;
  b.place(x, 0, z); f.m.yaw = yaw;
  assert.ok(m._quickWall(f), 'a wall goes up');
  b.place(...was);
  return m.wallIds;
}

const byId = (m, id) => m.walls.find((w) => w.on && w.id === id);
const hurt = (m, victim, by, dmg = 9999) => C.takeDamage(m, m.fighters[victim], dmg, C.ZONE.BODY, m.fighters[by], C.CAUSE.GUN);

/** Phone i's line drops: its socket goes. */
const drop = (room, phones, i) => room.closed(phones[i]);

/** It comes back with its ticket on a new socket. */
function back(room, phones, i) {
  phones[i] = new Phone(room);
  phones[i].answers = true;
  phones[i].hello(`t${i}`);
  assert.equal(phones[i].code, null, 'let in');
}

test('walls: one that comes back knows those that stand, with their HP, and that others are gone; its app closed in between or not', () => {
  const { host, room, m, phones, knows } = fighting();
  const here = () => phones.filter((p) => p.open);
  const old = wall(m, 0, 0, -1.5), worn = wall(m, 0, 4, -1.5, 1);
  play(host, room, phones, 10);
  assert.deepEqual([...knows[1].hear(phones[1]).walls.keys()], [old, worn], 'both told as they went up');
  drop(room, phones, 1);
  play(host, room, here(), 30);
  m.damageWall(byId(m, old).slot, SHIELD.MAX_HP, null);          // shot down
  m.damageWall(byId(m, worn).slot, 130, null);
  const fresh = wall(m, 0, -4, -1.5, 2), brief = wall(m, 0, -8, -1.5, 2.5);
  play(host, room, here(), 30);
  m.damageWall(byId(m, brief).slot, SHIELD.MAX_HP, null);        // up and gone again while it was away
  play(host, room, here(), 300);
  const toldA = phones[0].all(S.SNAPSHOT).flatMap((s) => s.events).filter((e) => e.kind === EV.WALL).length;
  back(room, phones, 1);
  assert.equal(phones[1].rx.at(-1).type, S.SNAPSHOT);
  const restarted = new Known();
  for (const k of [knows[1], restarted]) {
    phones[1].heard = 0;
    k.hear(phones[1]);
    assert.deepEqual(k.all().walls, standing(m), 'with its first full snapshot');
    assert.deepEqual([...k.walls.keys()].sort(), [worn, fresh].sort());
    assert.equal(k.walls.get(worn).hp, SHIELD.MAX_HP - 130);
  }
  // nobody else is told again, and each wall ends for both in the same snapshot
  play(host, room, phones, 10);
  assert.equal(phones[0].all(S.SNAPSHOT).flatMap((s) => s.events).filter((e) => e.kind === EV.WALL).length, toldA);
  byId(m, worn).life = 0.5;
  byId(m, fresh).life = 0.75;
  play(host, room, phones, 60);
  const gone = (p) => p.all(S.SNAPSHOT).flatMap((s) => s.events.filter((e) => e.kind === EV.WALL_GONE && (e.id === worn || e.id === fresh)).map((e) => [s.tick, e.id]));
  assert.deepEqual(gone(phones[1]), gone(phones[0]));
  assert.equal(gone(phones[1]).length, 2);
  for (const k of [knows[1], restarted]) assert.equal(k.walls.size, 2);
  knows[1].hear(phones[1]);
  assert.equal(knows[1].walls.size, 0);
  assert.deepEqual(host.tampered, []);
});

test('walls of the round before are nobody\'s: one that comes back in the next round knows only the new ones', () => {
  const { host, room, m, phones, knows } = fighting();
  wall(m, 0, 0, -1.5); wall(m, 0, 4, -1.5);
  play(host, room, phones, 10);
  knows[1].hear(phones[1]);
  hurt(m, 1, 0);
  to(host, room, phones, PHASE.BREAK);
  play(host, room, phones, ticksOf(5000));
  drop(room, phones, 1);
  const here = [phones[0]];
  to(host, room, here, PHASE.PREP);
  to(host, room, here, PHASE.FIGHT);
  const id = wall(m, 0, 0, -1.5);
  play(host, room, here, 10);
  back(room, phones, 1);
  assert.deepEqual([...knows[1].hear(phones[1]).walls.keys()], [id]);
  assert.deepEqual(phones[1].last(S.SNAPSHOT).events.map((e) => e.kind), [EV.WALL], 'and no word of the round before');
});

test('who went out in the round before, and its walls that went: no word of them to one that was away then and comes back in the next', () => {
  const { host, room, m, phones, knows } = fighting();
  const id = wall(m, 0, 0, -1.5);
  play(host, room, phones, 10);
  drop(room, phones, 1);
  const here = [phones[0]];
  byId(m, id).life = 0.1;
  play(host, room, here, 20);
  assert.ok(!byId(m, id), 'the wall went');
  hurt(m, 1, 0);
  to(host, room, here, PHASE.BREAK);
  to(host, room, here, PHASE.PREP);
  back(room, phones, 1);
  assert.deepEqual(phones[1].last(S.SNAPSHOT).events, []);
  assert.deepEqual([knows[1].hear(phones[1]).feed, knows[1].all().how], [[], ['up', 'up']]);
});

test('who is out, knocked or up again: one that comes back in the round has the kill feed it missed, once, in order', () => {
  const { host, room, m, phones, knows } = fighting(3);
  const all = (from = 0) => phones.forEach((p, i) => { if (i >= from && p.open) knows[i].hear(p); });
  hurt(m, 1, 0);                                                  // (known to everyone)
  play(host, room, phones, 20);
  all();
  assert.deepEqual(knows[4].feed, ['0 knocked 1']);
  drop(room, phones, 4);
  const here = () => phones.filter((p) => p.open);
  play(host, room, here(), 20);
  hurt(m, 1, 2);                                                  // finished
  play(host, room, here(), 20);
  hurt(m, 3, 0);
  play(host, room, here(), 20);
  hurt(m, 0, 5);
  play(host, room, here(), 5);
  const lies = m.fighters[0].m.body;                              // (slot 2 beside it gets it up again)
  m.fighters[2].m.body.place(lies.x + 1.2, lies.y, lies.z);
  play(host, room, here(), ticksOf(FIGHTER.REVIVE_S * 1000) + 20, (p) => (p === phones[2] ? { buttons: BTN.REVIVE } : {}));
  assert.equal(m.fighters[0].knocked, false, 'up again');
  back(room, phones, 4);
  play(host, room, phones, 10);
  all();
  assert.deepEqual(knows[4].all().how, knows[2].all().how);
  assert.deepEqual(knows[4].all().how, ['up', 'out', 'up', 'knocked', 'up', 'up']);
  assert.deepEqual(knows[4].feed, ['0 knocked 1', '2 out 1', '0 knocked 3', '5 knocked 0', '2 revived 0']);
  assert.deepEqual(knows[4].feed, knows[2].feed, 'every line, none twice');
});

test('an app closed in the round comes back with nothing in mind: it knows who is out all the same', () => {
  const { host, room, m, phones } = fighting(2);
  hurt(m, 1, 0); hurt(m, 1, 0);                                   // knocked, then finished
  play(host, room, phones, 30);
  m.fighters[1].m.body.place(20, 0, 12);                          // (it lies where slot 2 has no line to it)
  play(host, room, phones, 60);
  drop(room, phones, 2);
  play(host, room, phones.filter((p) => p.open), 300);
  back(room, phones, 2);
  const k = new Known().hear(phones[2]);
  assert.deepEqual(k.all().how, ['up', 'out', 'up', 'up']);
  play(host, room, phones, 10);
  assert.deepEqual(k.hear(phones[2]).all().how, ['up', 'out', 'up', 'up'], 'and still when it is sent no more of it');
});

test('what was sent down a line that was dead already is told again on the next one', () => {
  const { host, room, m, phones, knows } = fighting(2);
  play(host, room, phones, 20);
  knows[0].hear(phones[0]);
  const heard = phones[0].rx.length;                              // the line dies here; the room goes on sending
  const quiet = phones.slice(1);
  const id = wall(m, 1, 0, -1.5);
  hurt(m, 3, 0);
  play(host, room, quiet, 120);
  assert.ok(phones[0].rx.length > heard && phones[0].code === null, 'the room has not noticed');
  knows[0].hear(phones[0], heard);
  assert.equal(knows[0].walls.size, 0);
  back(room, phones, 0);
  play(host, room, phones, 10);
  knows[0].hear(phones[0]);
  knows[2].hear(phones[2]);
  assert.deepEqual([...knows[0].walls.keys()], [id]);
  assert.deepEqual(knows[0].feed, ['0 knocked 3']);
  assert.deepEqual(knows[0].all().how, knows[2].all().how);
});

test('the way down is dead, what it sends still arrives: its view runs on by itself, what it never got is told again', () => {
  const { host, room, m, phones, knows } = fighting(3);
  hurt(m, 1, 0);
  play(host, room, phones, 120);
  knows[4].hear(phones[4]);
  assert.deepEqual(knows[4].feed, ['0 knocked 1']);
  phones[4].deaf = true;
  play(host, room, phones, 60);
  hurt(m, 3, 0);
  play(host, room, phones, 120);
  const id = wall(m, 2, 0, -1.5);
  hurt(m, 1, 2);
  play(host, room, phones, 120);                                  // (the phone gives a silent line up after 5 s)
  assert.deepEqual(knows[4].hear(phones[4]).feed, ['0 knocked 1'], 'nothing of it came');
  assert.equal(phones[4].code, null, 'the room has not noticed');
  back(room, phones, 4);
  play(host, room, phones, 10);
  assert.deepEqual([...knows[4].hear(phones[4]).walls.keys()], [id]);
  assert.deepEqual(knows[4].feed, ['0 knocked 1', '0 knocked 3', '2 out 1'], 'once each');
  assert.deepEqual(knows[4].all().how, knows[2].hear(phones[2]).all().how);
});

test('one that joins for the first time in the middle of a fight knows the walls and the round so far', () => {
  const { host, room } = makeRoom({ perTeam: 2 });
  const phones = join(room, 3);
  ready(phones);
  play(host, room, phones, ticksOf(LIMITS.FILL_MS) + 2);
  to(host, room, phones, PHASE.FIGHT);
  const m = room.match, id = wall(m, 0, 0, -1.5);
  hurt(m, 1, 0);
  play(host, room, phones, 60);
  back(room, phones, 3);
  play(host, room, phones, 10);
  const late = new Known().hear(phones[3]), there = new Known().hear(phones[2]);
  assert.deepEqual([...late.walls.keys()], [id]);
  assert.deepEqual(late.feed, ['0 knocked 1']);
  assert.deepEqual(late.all(), there.all());
});

test('the match ended while a phone was away: back before the room closes it has the RESULT, as those who stayed', () => {
  const { host, room, m, phones, knows } = fighting();
  m.scores[0] = m.goal - 1;
  play(host, room, phones, 10);
  phones.forEach((p, i) => knows[i].hear(p));
  drop(room, phones, 0);                                          // the winner's line drops at the last shot
  hurt(m, 1, 0);
  to(host, room, [phones[1]], PHASE.END);
  play(host, room, [phones[1]], 120);
  back(room, phones, 0);
  assert.deepEqual(knows[0].hear(phones[0]).result, knows[1].hear(phones[1]).result);
  assert.deepEqual([knows[0].result.winner, knows[0].round.phase], [0, PHASE.END]);
  play(host, room, phones, 5);
  assert.deepEqual(knows[0].hear(phones[0]).all(), knows[1].hear(phones[1]).all());
  assert.equal(host.results.length, 1, 'one result, reported once');
  // the room closes for both together, 10 s after the end; then there is nothing left to come back to
  play(host, room, phones, ticksOf(10000));
  assert.deepEqual(phones.map((p) => p.code), [1000, 1000]);
  const later = new Phone(room);
  later.hello('t0');
  assert.equal(later.code, 4000 + KICK.ROOM_CLOSED);
});

test('after the end: one that left the match, one that never came and a wrong ticket are still turned away', () => {
  const { host, room } = makeRoom({ perTeam: 2 });
  const phones = join(room, 3);
  ready(phones);
  play(host, room, phones, ticksOf(LIMITS.FILL_MS) + 2);
  to(host, room, phones, PHASE.FIGHT);
  phones[2].send({ type: CT.LEAVE });
  const m = room.match;
  m.scores[0] = m.goal - 1;
  for (const s of [1, 3]) hurt(m, s, 0);
  to(host, room, phones.slice(0, 2), PHASE.END);
  for (const t of ['t2', 't3', 'none']) {
    const p = new Phone(room);
    p.hello(t);
    assert.equal(p.last(S.RESULT), undefined, t);
    assert.ok(p.code === 4000 + (t === 'none' ? KICK.BAD_TICKET : KICK.ROOM_CLOSED), `${t}: ${p.code}`);
  }
});

test('a room made again from its save plays the round anew: no wall, nobody out, for those that knew better', () => {
  const { host, room, m, phones, knows } = fighting(2);
  wall(m, 0, 0, -1.5);
  hurt(m, 1, 0); hurt(m, 1, 0);
  play(host, room, phones, 320);
  phones.forEach((p, i) => knows[i].hear(p));
  assert.equal(knows[0].walls.size, 1);
  assert.equal(knows[0].all().how[1], 'out');
  const r = restart(host);
  const again = phones.map((_, i) => { const p = new Phone(r.room); p.hello(`t${i}`); return p; });
  play(r.host, r.room, again, 10);
  again.forEach((p, i) => knows[i].hear(p));
  for (const k of knows) {
    assert.equal(k.walls.size, 0);
    assert.deepEqual(k.all().how, ['up', 'up', 'up', 'up']);
    assert.deepEqual(k.all(), knows[0].all());
    assert.equal(k.round.phase, PHASE.PREP);
  }
});

test('a whole DUO match whose phones drop at any moment and come back, some with nothing in mind: they know what the others know', () => {
  const { host, room } = makeRoom({ perTeam: 2, rules: { rounds: 2 } });
  const errors = [];
  host.error = (e) => errors.push(String(e?.stack ?? e));
  const phones = join(room, 4), m = room.match, rng = new C.Rng(9), fight = brawler(room, new C.Rng(11));
  ready(phones);
  const knows = phones.map(() => new Known()), away = [0, 0, 0, 0], empty = [false, false, false, false], blank = [0, 0, 0, 0];
  const here = () => phones.filter((p) => p.open);
  const seen = { back: 0, empty: 0, walls: 0, gone: 0, out: 0, knocked: 0, lines: 0, twice: 0 };
  const hearAll = () => phones.forEach((p, i) => knows[i].hear(p));
  while (m.phase !== PHASE.END) {
    // slot 0 stays all along (the witness); each of the others is away for up to 12 s, now and then
    for (let i = 1; i < 4; i++) {
      if (away[i] === 0 && rng.next() < 0.03) {
        knows[i].hear(phones[i]);
        drop(room, phones, i);
        empty[i] = rng.next() < 0.3;                              // its app closes meanwhile
        away[i] = 1 + Math.floor(rng.range(0, 36));
      } else if (away[i] > 0 && --away[i] === 0) {
        if (empty[i]) {
          knows[i] = new Known();
          blank[i] = m.round;
        }
        const told = knows[i].feed.length, had = new Set(knows[i].walls.keys());
        back(room, phones, i);
        play(host, room, here(), 4, fight);
        hearAll();
        if (m.phase === PHASE.END) break;
        const mine = knows[i].all(), all = knows[0].all();
        assert.deepEqual(mine.walls, all.walls, `slot ${i} at tick ${room.tick}`);
        assert.deepEqual([mine.round, mine.roster], [all.round, all.roster]);
        // (one that came back in this round with nothing in mind is not told that an enemy it cannot see is only knocked)
        const outs = (how) => how.map((h) => (blank[i] === m.round && h !== 'out' ? 'in' : h));
        assert.deepEqual(outs(mine.how), outs(all.how), `slot ${i} at tick ${room.tick}`);
        seen.back++;
        if (empty[i]) seen.empty++;
        else {
          for (const id of had) if (!knows[i].walls.has(id)) seen.gone++;
          seen.lines += knows[i].feed.length - told;
          seen.twice += knows[i].feed.slice(told).filter((l) => knows[i].feed.slice(Math.max(0, told - 3), told).includes(l)).length;
        }
        seen.walls += mine.walls.length;
        seen.out += mine.how.filter((h) => h === 'out').length;
        seen.knocked += mine.how.filter((h) => h === 'knocked').length;
      }
    }
    play(host, room, here(), 20, fight);
  }
  play(host, room, here(), 4);
  assert.deepEqual([errors, host.tampered], [[], []]);
  assert.ok(seen.back > 15 && seen.empty > 3 && seen.walls > 10 && seen.gone > 0 && seen.out > 3 && seen.knocked > 0 && seen.lines > 5, JSON.stringify(seen));
  assert.ok(seen.twice <= 1, `${seen.twice} lines told twice of ${seen.lines}`);
});
