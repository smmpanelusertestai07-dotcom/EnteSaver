// The room's snapshot writer (src/core/snapshot.js) against the protocol's own codec: in whole
// matches where phones aim at each other (shots, hits, knocks, revives, deaths, frags, walls,
// noises; the living, the dead and the ones away), every snapshot the room sends is byte for byte
// what codec.js's encodeServer makes of the same message (room._snapshotMsg, from the same state
// and the same events), at 8 players and at 100.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { encodeServer, EVENT_LAYOUTS, C as CT, S, EV, BTN, PHASE, MODE, q } from '../src/core/codec.js';
import { Rng, PITCH_MIN, PITCH_MAX, poseAt } from '../src/core/combat.js';
import { makeRoom, join, play, Phone } from './room_harness.mjs';
import { SnapshotWriter, otherOf } from '../src/core/snapshot.js';

/**
 * Every snapshot the room writes is also built as a message and encoded by the codec: the same
 * bytes. What differs, and any fault of the room (which would end the match VOID), is kept for the
 * test to look at after the match: an assert inside the room would only be caught by its guard.
 */
function compareEach(host, room) {
  const seen = { snapshots: 0, kinds: new Set(), others: 0, dead: 0, fresh: 0, differ: [], errors: [] };
  host.error = (e) => seen.errors.push(String(e?.stack ?? e));
  const write = room._snapshotBytes.bind(room);
  room._snapshotBytes = (p, n, fresh) => {
    const head = room._snapHead(p);
    const want = Buffer.from(encodeServer(room._snapshotMsg(p, n, fresh, head)));
    const got = write(p, n, fresh, head);
    if (!Buffer.from(got).equals(want) && seen.differ.length < 5) {
      const g = Buffer.from(got);
      let i = 0;
      while (i < g.length && g[i] === want[i]) i++;
      seen.differ.push(`slot ${p.slot} tick ${n}: byte ${i} of ${g.length} (codec: ${want.length})`);
    }
    seen.snapshots++;
    for (const e of head.events) seen.kinds.add(e.kind);
    seen.others = Math.max(seen.others, got[11 + 72]);
    if (!room.match.fighters[p.slot].alive) seen.dead++;
    if (fresh) seen.fresh++;
    return got;
  };
  return seen;
}

/** Nothing differed, the room never faulted, and no phone was taken for a cheat. */
function allSame(host, seen, phones, gone = []) {
  assert.deepEqual(seen.differ, [], 'the writer\'s bytes are the codec\'s');
  assert.deepEqual(seen.errors, [], 'the room never faulted');
  assert.deepEqual(host.tampered, [], 'no phone was taken for a cheat');
  for (const ph of phones) if (!gone.includes(ph)) assert.ok(ph.code === null || ph.code === 1000, `a phone was closed with ${ph.code}`);
}

/**
 * A phone's inputs as a player would make them. Knocked, it waits for a teammate; next to a knocked
 * teammate it holds REVIVE, still; else it fights the nearest enemy where its screen shows it (two
 * snapshots back, as the phone draws the others: the room's rewind puts the enemy there too),
 * closing in from afar, sideways at mid range, backing off up close, shooting, now and then aiming,
 * jumping, crouching, throwing, putting up a wall, healing, taking the side arm. The stick is never
 * longer than 1 and the pitch never past its limits (as the game makes them).
 */
function brawler(room, rng) {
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

test('every snapshot of a SQUAD match is the codec\'s bytes: all event kinds, the dead, a rejoin', () => {
  const { host, room } = makeRoom({ perTeam: 4, rules: { rounds: 3, zone: true } });
  const seen = compareEach(host, room);
  const phones = join(room, 8);
  phones.forEach((p) => p.send({ type: CT.READY, ready: 1 }));
  const fight = brawler(room, new Rng(3));
  const gone = [phones[5]];
  for (let s = 0; s < 150 && room.match.phase !== PHASE.END; s++) {
    if (s === 40) {                                // one phone drops and comes back: a fresh snapshot
      room.closed(phones[5]);
      play(host, room, phones.filter((p) => p !== phones[5]), 60, fight);
      phones[5] = new Phone(room);
      phones[5].hello('t5');
    }
    play(host, room, phones, 60, fight);
  }
  allSame(host, seen, phones, gone);
  assert.ok(seen.snapshots > 3000, `${seen.snapshots} snapshots compared`);
  for (const k of [EV.SHOT, EV.HIT, EV.HURT, EV.DOWN, EV.REVIVED, EV.FRAG, EV.BOOM, EV.WALL, EV.WALL_HP, EV.NOISE]) {
    assert.ok(seen.kinds.has(k), `event kind ${k} came up`);
  }
  assert.ok(seen.dead > 100 && seen.fresh >= 9 && seen.others === 7);
});

test('every snapshot of a 100-player room is the codec\'s bytes (20 a second, up to 99 others)', () => {
  const { host, room } = makeRoom({ perTeam: 50, mode: MODE.BR, rules: { rounds: 1, zone: false } });
  const seen = compareEach(host, room);
  const phones = join(room, 100);
  phones.forEach((p) => p.send({ type: CT.READY, ready: 1 }));
  assert.equal(phones[0].welcome.snapEvery, 3);
  play(host, room, phones, 60 * 25, brawler(room, new Rng(4)));
  allSame(host, seen, phones);
  assert.ok(seen.snapshots > 40000, `${seen.snapshots} snapshots compared`);
  assert.ok(seen.others >= 90, `up to ${seen.others} others in one snapshot`);
  assert.ok(seen.kinds.has(EV.HIT) && seen.kinds.has(EV.DOWN) && seen.kinds.has(EV.SHOT));
  const last = phones[0].last(S.SNAPSHOT);
  assert.equal(last.me.x, Math.fround(room.match.fighters[0].m.body.x));
  assert.equal(q.pos16(room.match.fighters[1].m.body.x), last.others.find((o) => o.slot === 1)?.x ?? q.pos16(room.match.fighters[1].m.body.x));
});

/** YOUR STATE's fields and kinds (design SNAPSHOT), for values made at random. */
const ME_KINDS = [
  ['x', 'f32'], ['y', 'f32'], ['z', 'f32'], ['vx', 'f32'], ['vy', 'f32'], ['vz', 'f32'],
  ['fnx', 'i16'], ['fny', 'i16'], ['fnz', 'i16'], ['stance', 'u8'], ['flags', 'u8'],
  ['stanceLock', 'u16'], ['sinceShot', 'u16'], ['hp', 'u16'], ['knockHp', 'u16'],
  ['hand', 'u8'], ['gun', 'u8'], ['gunMag', 'u8'], ['gunReserve', 'u16'], ['sideMag', 'u8'], ['sideReserve', 'u16'],
  ['cooldown', 'u16'], ['reload', 'u16'], ['bloom', 'u16'], ['burst', 'u8'],
  ['medkits', 'u8'], ['walls', 'u8'], ['frags', 'u8'], ['heal', 'u16'], ['throw', 'u16'], ['revive', 'u16'],
  ['recoilPitch', 'i16'], ['recoilYaw', 'i16'], ['zoneOut', 'u16'], ['partner', 'u8'], ['extra', 'u8'],
];
const RANGE = { u8: [0, 255], u16: [0, 65535], i16: [-32768, 32767] };

test('the writer at its limits: every field\'s whole range, 255 others, frags and events at most (the rest wait)', () => {
  const rng = new Rng(9);
  const pick = (kind) => {
    if (kind === 'f32') return Math.fround(rng.range(-1000, 1000));
    const [lo, hi] = RANGE[kind];
    const r = rng.next();
    return r < 0.2 ? lo : r < 0.4 ? hi : lo + rng.int(hi - lo + 1);
  };
  // 256 fighters (every slot a u8 can name; a snapshot may list one twice here) and 300 frags,
  // some not in the air: more than a snapshot may carry
  const fighters = [];
  for (let slot = 0; slot < 256; slot++) {
    const w = { reloading: rng.next() < 0.5, id: rng.int(14) };
    fighters.push({
      slot, alive: rng.next() < 0.8, knocked: rng.next() < 0.2, ads: rng.next() < 0.5, healing: rng.next() < 0.2,
      throwLeft: rng.next() < 0.3 ? 0.4 : 0, reviving: rng.next() < 0.2 ? 3 : -1, fired: rng.next() < 0.5, moved: rng.next() < 0.1,
      pitch: rng.range(-1.6, 1.6), hp: rng.range(-5, 400), knockHp: rng.range(0, 120),
      m: { stance: rng.int(3), sprinting: rng.next() < 0.3, yaw: rng.range(-20, 20),
        body: { x: rng.range(-600, 600), y: rng.range(-20, 80), z: rng.range(-600, 600), floor: rng.next() < 0.7 } },
      weapon: () => w,
    });
  }
  const frags = [];
  for (let i = 0; i < 300; i++) frags.push({ on: rng.next() < 0.9, id: i & 255, x: rng.range(-500, 500), y: rng.range(-5, 60), z: rng.range(-500, 500) });
  const sw = new SnapshotWriter(256);
  sw.prepare({ fighters, frags });
  for (let round = 0; round < 20; round++) {
    const me = Object.fromEntries(ME_KINDS.map(([name, kind]) => [name, pick(kind)]));
    const nOthers = round < 10 ? rng.int(60) : 255 + rng.int(40);
    const shown = [];
    for (let k = 0; k < nOthers; k++) shown.push({ i: rng.int(256), seen: rng.next() < 0.5 });
    const events = [];
    const nEvents = round % 2 ? 255 + rng.int(60) : rng.int(40);
    for (let k = 0; k < nEvents; k++) {
      const kind = 1 + rng.int(11);
      const e = { kind };
      for (const [name, t] of EVENT_LAYOUTS[kind]) e[name] = pick(t === 'i16' || t === 'u16' || t === 'u8' ? t : 'u8');
      events.push(e);
    }
    const tick = rng.int(2 ** 31), ack = rng.next() < 0.1 ? 0xffffffff : rng.int(2 ** 31), queue = rng.int(256), phase = rng.int(6);
    sw.begin(tick, ack, queue, phase, me);
    for (const o of shown) sw.other(fighters[o.i].slot, o.seen);
    const got = Buffer.from(sw.end(events));
    // the reference: the same snapshot as a message (the lists cut at 255, as the room cuts them)
    const others = shown.slice(0, 255).map((o) => {
      const f = fighters[o.i];
      const r = (({ slot, x, y, z, yaw, pitch, flags, weapon, hp }) => ({ slot, x, y, z, yaw, pitch, flags, weapon, hp }))(otherRecord(f));
      if (o.seen) r.flags |= 4096;
      return r;
    });
    const air = frags.filter((g) => g.on).slice(0, 255).map((g) => ({ id: g.id, x: q.pos16(g.x), y: q.pos16(g.y), z: q.pos16(g.z) }));
    const want = Buffer.from(encodeServer({ type: S.SNAPSHOT, tick, ackSeq: ack, queue, phase, me, others, frags: air, events: events.slice(0, 255) }));
    assert.ok(got.equals(want), `round ${round}: ${nOthers} others, ${nEvents} events`);
    assert.equal(got[11 + 72], Math.min(nOthers, 255));
  }
  // a position that is not a number: the codec refuses it, and so does the writer
  const bad = { ...Object.fromEntries(ME_KINDS.map(([n]) => [n, 0])), y: NaN };
  assert.throws(() => encodeServer({ type: S.SNAPSHOT, tick: 1, ackSeq: 1, queue: 0, phase: 0, me: bad, others: [], frags: [], events: [] }), TypeError);
  assert.throws(() => sw.begin(1, 1, 0, 0, bad), TypeError);
});

/** An other's record (snapshot.js otherOf, seen clear) for a fake fighter. */
function otherRecord(f) {
  return otherOf(f, false);
}
