// TIMING's late inputs through the room (src/core/room.js _inputs, _take): what an input tick that came
// after its step is still worth. The newest one's values stand in for the ticks that are still missing,
// so a line that turned slower means a fighter that obeys late, never one that does not obey: one step a
// tick all the same, a tick in time always first, never an older value for a newer one, over a save and a
// restart too; the shots, the taps, the hand and the stance asked in one; what an away player gets of it.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { LIMITS } from '../src/core/room.js';
import { C as CT, S, KICK, PHASE, EV, BTN, q } from '../src/core/codec.js';
import { FIGHTER, SHIELD } from '../src/core/gen/weapons.js';
import { Phone, play, makeRoom, join, restart, tickOf } from './room_harness.mjs';

const CROUCH = 1;
const evs = (ph, kind) => ph.all(S.SNAPSHOT).flatMap((s) => s.events).filter((e) => e.kind === kind);

/** A 1 v 1 in the fight, both phones honest so far; slot 0's fighter in the open middle of the hall. */
function fighting({ pick = 0 } = {}) {
  const { host, room } = makeRoom();
  const [a, b] = join(room, 2);
  for (const p of [a, b]) p.send({ type: CT.READY, ready: 1 });
  a.send({ type: CT.PICK, gun: pick });
  while (room.match.phase !== PHASE.FIGHT) play(host, room, [a, b], 1);
  const p = room.players[0], f = room.match.fighters[0];
  while (p.queue.size > 0) play(host, room, [b], 1);       // (what a sent so far is stepped)
  f.m.body.place(0, 0, -1.5);
  f.m.body.vx = 0; f.m.body.vz = 0;
  return { host, room, a, b, p, f, step: (n = 1) => play(host, room, [b], n) };
}

/** Slot 0's ticks from seq `from` on in one INPUT, view ticks as they were. */
const send = (a, from, ticks, view = 0) => a.input(from, ticks.map((t) => tickOf(t, a)), view);
/** The yaw the room has, on the wire's scale (what the phone sent). */
const yawOf = (f) => q.yaw16(f.m.yaw);
const at = (r) => q.yaw16(r);

test('a line that turned slower for good: the fighter does what the player does, so many ticks later, and nothing else', () => {
  // the same player twice: with every tick in time, and with every tick 14 ticks after its step
  const what = (i) => {
    const t = i / 60;
    return {
      mx: 0.7 * Math.cos(3 * t), my: 0.7 * Math.sin(2 * t), yaw: 1 + Math.sin(2 * t), pitch: 0.2 * Math.sin(t),
      buttons: i % 50 < 20 ? BTN.FIRE : i % 50 > 40 ? BTN.SPRINT : i % 50 === 30 ? BTN.JUMP : 0,
      stance: i % 200 > 150 ? CROUCH : 0,
    };
  };
  const path = (late) => {
    const { host, room, a, b, p, f } = fighting();
    const from = p.nextSeq, was = { ...p.counts }, out = [], N = 240;
    for (let i = 0; i < N + late; i++) {
      const k = i - late;                                   // the tick that comes before this step
      if (k >= 0) send(a, from + k, [what(k)], room.tick);
      play(host, room, [b], 1);
      const m = f.m.body;
      if (k >= 0) out.push([m.x, m.y, m.z, yawOf(f), f.pitch, f.m.stance, f.stats.shots, f.m.sprinting]);
    }
    assert.equal(p.counts.late - was.late, late ? N : 0);
    assert.equal(p.counts.early + p.counts.duplicate + p.counts.impossible, 0);
    return { out, missing: p.counts.missing - was.missing };
  };
  const inTime = path(0), slow = path(14);
  assert.deepEqual(slow.out, inTime.out, 'the same steps to the bit');
  assert.deepEqual([inTime.missing, slow.missing], [0, 240 + 14], 'each of those ticks is still a missing one');
});

test('the newest late tick stands in, for as long as none comes; an older one never does; a tick in time goes first', () => {
  const { a, p, f, step } = fighting();
  step(20);
  const n = p.nextSeq, late0 = p.counts.late;
  send(a, n - 9, [{ yaw: 1, mx: 1 }, { yaw: 1.1, mx: -1 }]);
  step();
  assert.deepEqual([yawOf(f), p.inp.mx], [at(1.1), -1], 'the newer of the two');
  step(5);
  assert.deepEqual([yawOf(f), p.inp.mx], [at(1.1), -1], 'and it goes on');
  send(a, n - 12, [{ yaw: 2, mx: 0.5 }]);                    // (held up longer than the ones after it)
  step();
  assert.deepEqual([yawOf(f), p.inp.mx], [at(1.1), -1], 'an older one changes nothing');
  // a tick in time, and a late one that comes with it
  const s = p.nextSeq;
  send(a, s, [{ yaw: 3, mx: 0.25 }]);
  send(a, s - 1, [{ yaw: 2.5, mx: 0.75 }]);
  step();
  assert.deepEqual([yawOf(f), p.inp.held], [at(3), false], 'the tick in time is stepped');
  step();
  assert.deepEqual([yawOf(f), p.inp.held], [at(3), true], 'and is newer than the late one, so it is what is held');
  assert.equal(p.counts.late - late0, 4);
});

test('a tick that came before is dropped when it comes again with other values, after far older ones too', () => {
  const { a, p, f, step } = fighting();
  step(80);
  const n = p.nextSeq, was = { ...p.counts };
  send(a, n, [{ yaw: 1 }]);
  step();                                                   // one is stepped in time,
  send(a, n + 4, [{ yaw: 1.5 }]);                           // one waits for its step
  for (const s of [n, n + 4]) {
    send(a, s - 64, [{ yaw: 3 }]);                          // (64 seqs are remembered: this one has the same place)
    send(a, s, [{ yaw: 2, mx: 1, buttons: BTN.JUMP }]);
  }
  for (const yaw of [1, 1, 1, 1.5, 1.5]) {
    step();
    assert.deepEqual([yawOf(f), p.inp.mx, p.inp.buttons, f.m.body.y > 0.05], [at(yaw), 0, 0, false]);
  }
  assert.deepEqual([p.counts.duplicate - was.duplicate, p.counts.late - was.late], [2, 2], 'and each is counted');
});

test('one step a tick: a phone whose every tick is late runs no further than one in time', () => {
  const { a, p, f, step } = fighting();
  f.m.body.place(0, 0, -5);
  step(30);
  const z0 = f.m.body.z, from = p.nextSeq;
  for (let i = 0; i < 60; i++) {
    // three late ticks before every step: three times real time
    send(a, from - 20 + 3 * i > p.nextSeq - 1 ? p.nextSeq - 1 : from - 20 + 3 * i, [{ my: 1, yaw: Math.PI }]);
    step();
  }
  const ran = f.m.body.z - z0;
  assert.ok(ran > FIGHTER.RUN_SPEED * 0.8 && ran <= FIGHTER.RUN_SPEED + 0.05, `ran ${ran} m in 1 s`);
});

test('however late: a tick newer than what the room holds counts, 3 s old too', () => {
  const { a, p, f, step } = fighting();
  send(a, p.nextSeq, [{ my: 1, yaw: 1 }]);
  step(200);                                                // the line stands still for 3 s
  assert.equal(yawOf(f), at(1));
  send(a, p.nextSeq - 180, [{ my: 0.5, yaw: 2 }]);           // what it kept begins to come, slowly
  step();
  assert.deepEqual([yawOf(f), p.inp.my], [at(2), q.stickOf8(q.stick8(0.5))]);
  send(a, p.nextSeq - 100, [{ yaw: 2.5 }]);
  step();
  assert.deepEqual([yawOf(f), p.inp.my], [at(2.5), 0]);
});

test('FIRE let go in a late tick: the fire stops with the step after it came', () => {
  const { a, p, f, step } = fighting();
  send(a, p.nextSeq, [{ buttons: BTN.FIRE, pitch: -0.5 }]);
  step(40);
  const n = f.stats.shots;
  assert.ok(n >= 4, `held: ${n} shots`);
  send(a, p.nextSeq - 12, [{ pitch: -0.5 }]);
  step(60);
  assert.equal(f.stats.shots, n);
});

test('a tap wholly in late ticks is one shot, along its own look and at its own view; then the newest tick goes on', () => {
  const { room, a, p, f, step } = fighting();
  room.players[0].rtt = 200;
  step(30);
  const n0 = f.stats.shots;
  // 8 ticks at once: the look turns on after the tap
  const s = p.nextSeq - 14, view = room.tick - 14;
  send(a, s, [0, 1, 2, 3, 4, 5, 6, 7].map((i) => ({ yaw: 1 + i / 10, pitch: -0.5, buttons: i === 3 ? BTN.FIRE : 0 })), view);
  step();
  assert.equal(f.stats.shots - n0, 1, 'the shot');
  assert.deepEqual([yawOf(f), f.view], [at(1.3), view + 3], 'where the player looked, at what it saw then');
  step();
  assert.deepEqual([yawOf(f), f.stats.shots - n0], [at(1.7), 1], 'then the newest');
  step(30);
  assert.equal(f.stats.shots - n0, 1);
  // the first tick of a pair (the ticks of an INPUT come together), then the second
  send(a, p.nextSeq - 14, [{ yaw: 2, pitch: -0.5, buttons: BTN.FIRE }, { yaw: 2.1, pitch: -0.5 }], room.tick - 14);
  step();
  assert.deepEqual([yawOf(f), f.stats.shots - n0], [at(2), 2]);
  step(20);
  assert.deepEqual([yawOf(f), f.stats.shots - n0], [at(2.1), 2]);
  // a burst that began in late ticks and goes on: its first shot along the look it began with
  send(a, p.nextSeq - 14, [0, 1, 2, 3].map((i) => ({ yaw: 3 + i / 10, pitch: -0.5, buttons: i > 0 ? BTN.FIRE : 0 })), room.tick - 14);
  step();
  assert.deepEqual([yawOf(f), f.stats.shots - n0], [at(3.1), 3]);
  step(14);
  assert.deepEqual([yawOf(f), f.stats.shots - n0], [at(3.3), 4], 'held on: the gun\'s own interval');
});

test('of two taps in one late bunch the newest is fired, along its own look; the newest tick waits six steps at most, whatever comes', () => {
  const { a, p, f, step } = fighting();
  step(30);
  const n0 = f.stats.shots, tap = (yaw) => ({ yaw, pitch: -0.5, buttons: BTN.FIRE }), up = (yaw) => ({ yaw, pitch: -0.5 });
  send(a, p.nextSeq - 20, [tap(1), up(1), up(1.2), up(1.4), up(1.6), up(1.8), tap(2), up(2.5)]);
  step();
  assert.deepEqual([yawOf(f), f.stats.shots - n0], [at(2), 1]);
  step(20);
  assert.deepEqual([yawOf(f), f.stats.shots - n0], [at(2.5), 1]);
  // ten ticks with a press each, more than any hand does: each has its step but the oldest, whose presses go along
  const s = p.nextSeq - 10, press = (i) => ({ yaw: i / 10, buttons: i ? BTN.JUMP : BTN.WALL });
  f.walls = 3;
  send(a, s, [0, 1, 2, 3, 4].map(press));
  send(a, s + 5, [5, 6, 7, 8, 9].map(press));
  const walls = f.wallsUsed;
  step();
  assert.deepEqual([yawOf(f), f.wallsUsed - walls], [at(0.4), 1]);
  step(5);
  assert.equal(yawOf(f), at(0.9));
});

test('a tap far behind the newest tick is no longer meant: none after half a second of what the line kept', () => {
  const { a, p, f, step } = fighting();
  step(130);
  const n0 = f.stats.shots, s = p.nextSeq - 100;
  // 100 ticks in one go; a tap at the first, none since
  for (let i = 0; i < 96; i += 8) send(a, s + i, [0, 1, 2, 3, 4, 5, 6, 7].map((k) => ({ buttons: i + k === 2 ? BTN.FIRE : 0, pitch: -0.5 })));
  step(20);
  assert.equal(f.stats.shots, n0);
  // all of a phone's ticks 40 late (more than LATE_KEEP): a tap is a tap all the same, as late as all it does
  for (let i = 0; i < 40; i += 2) {
    send(a, p.nextSeq - 40, [{ pitch: -0.5, buttons: i === 20 ? BTN.FIRE : 0 }, { pitch: -0.5 }]);
    step(2);
  }
  assert.equal(f.stats.shots, n0 + 1);
});

test('a tap in late ticks when the next tick is in time: the shot goes with that one, along its look', () => {
  const { a, p, f, step } = fighting();
  step(30);
  const n0 = f.stats.shots, n = p.nextSeq;
  send(a, n - 4, [{ yaw: 1, pitch: -0.5, buttons: BTN.FIRE }, { yaw: 1.1, pitch: -0.5 }, { yaw: 1.2, pitch: -0.5 }, { yaw: 1.3, pitch: -0.5 },
    { yaw: 1.4, pitch: -0.5 }, { yaw: 1.5, pitch: -0.5 }]);
  step();
  assert.deepEqual([yawOf(f), p.inp.held, f.stats.shots - n0], [at(1.4), false, 1]);
  step();
  assert.deepEqual([yawOf(f), p.inp.held, f.stats.shots - n0], [at(1.5), false, 1]);
});

test('a shot and presses in one late bunch: the same things in the same order as in time, each along its own look', () => {
  const turned = (i) => (i >= 4 ? 2.5 : 1);
  const cases = {
    'the shot, then the wall': (i) => ({ buttons: i === 0 ? BTN.FIRE : i === 4 ? BTN.WALL : 0 }),
    'the wall, a turn, the shot': (i) => ({ yaw: turned(i), buttons: i === 0 ? BTN.WALL : i === 6 ? BTN.FIRE : 0 }),
    'the shot, a turn, the wall': (i) => ({ yaw: turned(i), buttons: i === 0 ? BTN.FIRE : i === 6 ? BTN.WALL : 0 }),
    'the wall, a turn, the shot, another wall': (i) => ({ yaw: turned(i), buttons: i === 0 || i === 9 ? BTN.WALL : i === 6 ? BTN.FIRE : 0 }),
    'the shot, then RELOAD': (i) => ({ buttons: i === 0 ? BTN.FIRE : i === 4 ? BTN.RELOAD : 0 }),
    'the shot, then HEAL': (i) => ({ buttons: i === 0 ? BTN.FIRE : i === 4 ? BTN.HEAL : 0 }),
    'HEAL, then FIRE down and held': (i) => ({ buttons: i === 0 ? BTN.HEAL : i >= 5 ? BTN.FIRE : 0 }),
    'the wall, then HEAL behind it': (i) => ({ buttons: i === 0 ? BTN.WALL : i === 5 ? BTN.HEAL : 0 }),
    'the frag, a turn, HEAL': (i) => ({ yaw: turned(i), buttons: i === 0 ? BTN.THROW : i === 5 ? BTN.HEAL : 0 }),
    'the shot, RELOAD, another shot': (i) => ({ buttons: i === 0 || i === 9 ? BTN.FIRE : i === 4 ? BTN.RELOAD : 0 }),
    // FIRE let go and pressed again stops the med kit, though no step has the tick it was let go in
    'FIRE held, HEAL in it, FIRE again': (i) => ({ buttons: (i < 0 || i === 2 ? 0 : BTN.FIRE) | (i === 1 ? BTN.HEAL : 0) }),
    'FIRE and HEAL at once, FIRE again': (i) => ({ buttons: (i < 0 || i === 1 ? 0 : BTN.FIRE) | (i === 0 ? BTN.HEAL : 0) }),
  };
  // what comes of ticks 0 to 13 and 30 more like the last: way 0 all in time, 1 the 14 at once after their steps and
  // everything after them late, 2 the same with what comes after them in time
  const happens = (what, way) => {
    const { room, a, p, f, step } = fighting();
    const tick = (i) => ({ yaw: 1, ...what(i) }), walls = () => room.match.walls.filter((w) => w.on), said = [];
    send(a, p.nextSeq, [tick(-1)]);
    step(way ? 15 : 1);
    f.walls = 3; f.hp = 100; f.weapons[0].ammo = 20;
    const s = p.nextSeq - (way ? 14 : 0);
    if (way) for (let i = 0; i < 14; i += 7) send(a, s + i, [0, 1, 2, 3, 4, 5, 6].map((k) => tick(i + k)));
    for (let i = way ? 14 : 0; i < 44; i++) {
      const was = [f.stats.shots, walls().length, f.weapon().reloading, f.healing, f.fragsUsed];
      send(a, way === 1 ? p.nextSeq - 1 : p.nextSeq, [tick(i)]);
      step();
      const look = way === 2 ? '' : ` ${yawOf(f)}`;
      if (walls().length > was[1]) said.push(`wall${look}`);
      if (f.stats.shots > was[0]) said.push(`shot${look}`);
      if (f.fragsUsed > was[4]) said.push(`frag${look}`);
      if (f.weapon().reloading && !was[2]) said.push('reload');
      if (f.healing !== was[3]) said.push(f.healing ? 'heal' : 'heal stopped');
    }
    return { said: said.slice(0, 4), unhurt: walls().every((w) => w.hp === SHIELD.MAX_HP) };
  };
  for (const [name, what] of Object.entries(cases)) {
    const inTime = happens(what, 0);
    assert.ok(inTime.said.length >= 2, name);
    assert.deepEqual(happens(what, 1), inTime, name);
    // the ticks after them in time: those are stepped, along their own look, with what was asked, in its order
    assert.deepEqual(happens(what, 2).said, inTime.said.map((x) => (/^(wall|shot|frag)/.test(x) ? x.split(' ')[0] : x)), `${name}, then in time`);
  }
  // one tick in time behind them and nothing after it: what still waits goes along that tick's look, no older one comes back
  const { room, a, p, f, step } = fighting();
  step(20);
  let n0 = f.stats.shots;
  const wall = () => room.match.walls.find((w) => w.on);
  send(a, p.nextSeq - 4, [{ yaw: 1, buttons: BTN.WALL }, { yaw: 1.5 }, { yaw: 1.5, buttons: BTN.FIRE | BTN.ASSIST }, { yaw: 1.5, mx: 1 }, { yaw: 2, buttons: BTN.FIRE }]);
  step();
  assert.deepEqual([yawOf(f), p.inp.buttons, q.yaw16(wall().yaw), f.stats.shots - n0], [at(2), BTN.WALL, at(2), 0]);
  step();
  assert.deepEqual([yawOf(f), p.inp.mx, p.inp.buttons, p.inp.held, f.stats.shots - n0], [at(2), 0, BTN.FIRE | BTN.ASSIST, false, 1], 'the shot: the phone\'s own');
  step();
  assert.deepEqual([yawOf(f), p.inp.buttons, p.inp.held], [at(2), BTN.FIRE, true]);
  // a tap of one tick, in time, while two late presses wait: on its own tick, along its own look
  send(a, p.nextSeq, [{ yaw: 2 }]);
  step(30);
  n0 = f.stats.shots;
  send(a, p.nextSeq - 3, [{ yaw: 1, buttons: BTN.JUMP }, { yaw: 1, buttons: BTN.THROW }, { yaw: 1 }, { yaw: 2.2, pitch: -0.5, buttons: BTN.FIRE }, { yaw: 2.3, pitch: -0.5 }]);
  step();
  assert.deepEqual([yawOf(f), p.inp.buttons, f.stats.shots - n0], [at(2.2), BTN.FIRE | BTN.JUMP, 1]);
  step();
  assert.deepEqual([yawOf(f), p.inp.buttons, f.stats.shots - n0], [at(2.3), BTN.THROW, 1]);
  // FIRE going down in time right behind a late HEAL: it stops the heal as ever, the gun does not stay dead under it
  step(60);
  n0 = f.stats.shots;
  f.hp = 100;
  send(a, p.nextSeq - 3, [{ buttons: BTN.HEAL }, {}, {}, { pitch: -0.5, buttons: BTN.FIRE }]);
  step();
  assert.deepEqual([f.healing, f.stats.shots - n0], [false, 1]);
  step(30);
  assert.ok(!f.healing && f.stats.shots - n0 >= 3, `${f.stats.shots - n0} shots`);
  // and when it was held on over a missing tick, let go in that one, which comes late, and pressed again in time
  send(a, p.nextSeq, [{}]);
  step(20);
  send(a, p.nextSeq, [{ buttons: BTN.FIRE }, { buttons: BTN.FIRE | BTN.HEAL }]);
  step(3);
  assert.ok(f.healing && (p.inp.buttons & BTN.FIRE) !== 0);
  send(a, p.nextSeq - 1, [{}, { buttons: BTN.FIRE }]);
  step();
  assert.equal(f.healing, false);
});

test('hand and stance asked in late ticks are done; in the order the player asked: the shot, then the other weapon', () => {
  const { a, p, f, step } = fighting();
  step(30);
  send(a, p.nextSeq - 14, [{ stance: CROUCH }, { stance: CROUCH, hand: 1 }]);
  step();
  assert.deepEqual([f.m.stance, f.current], [CROUCH, 1]);
  send(a, p.nextSeq - 10, [{ hand: 0 }, { hand: 1, stance: CROUCH }]);
  step(3);
  assert.deepEqual([f.m.stance, f.current], [CROUCH, 1], 'asked and taken back on the way: nothing');
  send(a, p.nextSeq - 6, [{ hand: 0 }]);
  step(50);
  assert.deepEqual([f.m.stance, f.current], [0, 0]);
  const n0 = f.stats.shots;
  send(a, p.nextSeq - 14, [{ buttons: BTN.FIRE, pitch: -0.5 }, { pitch: -0.5 }, { hand: 1, pitch: -0.5 }]);
  step(2);
  assert.deepEqual([f.stats.shots - n0, f.current], [1, 1]);
});

test('the view of a stand-in is the late tick\'s own, one tick on each time it stands in again; the bounds of LAG COMPENSATION as ever', () => {
  const { room, a, p, f, step } = fighting();
  p.rtt = 100;                                              // (believed: 6 + 6 + the queue + 2 ticks)
  step(60);
  const v = room.tick - 9;
  a.send({ type: CT.INPUT, count: 1, seq: p.nextSeq - 8, viewTick: v, viewFrac: 128, ticks: [tickOf({ yaw: 1 }, a)] });
  step();
  assert.equal(f.view, v + 0.5);
  step();
  assert.equal(f.view, v + 1.5);
  step(3);
  assert.equal(f.view, v + 4.5);
  // older than the room believes of this phone: its bound; newer than now: now
  send(a, p.nextSeq - 4, [{ yaw: 1 }], room.tick - 200);
  step();
  assert.equal(f.view, room.tick - 1 - room.rewindOf(p));
  send(a, p.nextSeq - 1, [{ yaw: 1 }], room.tick + 200);
  step();
  assert.equal(f.view, room.tick - 1);
});

test('presses in late ticks: once, at most 30 ticks late, as ever; a wall goes up where its own tick looked', () => {
  const { room, a, p, f, step } = fighting();
  step(60);
  // the bound: 31 ticks late no press is kept, though the tick itself stands in; 30 late it is
  send(a, p.nextSeq - 31, [{ yaw: 0.5, buttons: BTN.JUMP }]);
  step(2);
  assert.deepEqual([yawOf(f), f.m.body.floor], [at(0.5), true], 'none from a tick 31 late');
  send(a, p.nextSeq - 30, [{ yaw: 0.6, buttons: BTN.JUMP }]);
  step(2);
  assert.deepEqual([yawOf(f), f.m.body.vy > 0], [at(0.6), true], 'one from a tick 30 late');
  step(60);
  f.walls = 3;
  const s = p.nextSeq - 12;
  send(a, s, [{ yaw: 1 }, { yaw: 1.2, buttons: BTN.WALL }, { yaw: 1.4 }, { yaw: 1.6 }]);
  step();
  const w = room.match.walls.filter((x) => x.on);
  assert.equal(w.length, 1);
  assert.equal(q.yaw16(w[0].yaw), at(1.2));
  step();
  assert.equal(yawOf(f), at(1.6));
  send(a, s - 1, [{ buttons: BTN.JUMP }]);
  step(2);
  assert.ok(f.m.body.floor, 'none from one older than a late tick kept before');
  send(a, p.nextSeq - 8, [{ buttons: BTN.JUMP }, {}]);
  step(2);
  assert.ok(f.m.body.vy > 0, 'a JUMP 8 late');
  step(60);
  assert.ok(f.m.body.floor, 'once');
});

test('a late tick\'s first step is the phone\'s own input, late; after that it is held; missing all the same, its values as strict', () => {
  const { room, a, p, f, step } = fighting();
  step(20);
  const before = { ...p.counts };
  assert.ok(room.measures._heldNow(0), 'nothing came: held');
  send(a, p.nextSeq - 4, [{ yaw: 1, pitch: 0.3, buttons: BTN.ADS | BTN.ASSIST }]);
  step();
  // its look rises (the drag headshot's flick) and R and S read it: a program that sends all it does
  // a tick late hides nothing
  assert.deepEqual([p.inp.held, room.measures._heldNow(0), f.flickP16], [false, false, q.pitch16(0.3)]);
  assert.equal(p.inp.buttons, BTN.ADS | BTN.ASSIST);
  step(2);
  assert.deepEqual([p.inp.held, room.measures._heldNow(0)], [true, true]);
  assert.equal(p.inp.buttons, BTN.ADS, 'what is held is held on; ASSIST is said of one tick\'s FIRE only');
  assert.deepEqual([p.counts.missing - before.missing, p.counts.late - before.late], [3, 1]);
  // impossible values: clamped, and counted as in a tick in time
  const crazy = { mx: 127, my: 127, yaw: 0, pitch: 32767, buttons: 0xfc00, hand: 7, stance: 9 };
  for (let i = 0; i < 30; i++) {
    a.input(p.nextSeq - 1, [crazy], room.tick);
    step();
  }
  assert.equal(p.counts.impossible, 30);
  assert.ok(f.pitch <= (62 * Math.PI) / 180 + 1e-9);
  assert.deepEqual([p.last.hand, p.last.stance, p.last.buttons & 0xfc00], [2, 2, 0]);
  assert.equal(a.code, null);
  a.input(p.nextSeq - 1, [crazy], room.tick);
  assert.equal(a.code, 4000 + KICK.IMPOSSIBLE);
});

test('away: standing still; back on a new socket: still until its own first tick, late or not', () => {
  const { host, room, a, b, p, f, step } = fighting();
  step(5);
  send(a, p.nextSeq - 1, [{ my: 1, yaw: 1, buttons: BTN.FIRE }]);
  step(10);
  assert.ok(Math.hypot(f.m.body.vx, f.m.body.vz) > 3);
  room.closed(a);
  step(20);
  const shots = f.stats.shots, yaw = yawOf(f);
  assert.ok(Math.hypot(f.m.body.vx, f.m.body.vz) < 0.05);
  const a2 = new Phone(room);
  a2.hello('t0');
  step(20);
  assert.ok(Math.hypot(f.m.body.vx, f.m.body.vz) < 0.05, 'back, nothing heard yet: the old stick is let go');
  assert.deepEqual([f.stats.shots, yawOf(f)], [shots, yaw], 'and the trigger; the look stays');
  // a tick from before this WELCOME (no honest phone sends one) is nothing
  a2.input(a2.welcome.nextSeq - 3, [tickOf({ my: 1, yaw: 2 }, a2)], room.tick);
  step();
  assert.deepEqual([yawOf(f), p.inp.my], [yaw, 0]);
  a2.input(a2.welcome.nextSeq + 5, [tickOf({ my: 1, yaw: 2.5 }, a2)], room.tick);
  step();
  assert.deepEqual([yawOf(f), p.inp.my], [at(2.5), 1], 'its own late tick stands in');
  // the line goes before the step a late tick's asks wait for: the wall goes up all the same, as ever; it fires no more
  f.walls = 3;
  const up = f.wallsUsed;
  a2.input(p.nextSeq - 3, [tickOf({ yaw: 2.5, buttons: BTN.WALL }, a2), tickOf({ my: 1, yaw: 2.5, buttons: BTN.FIRE }, a2)], room.tick);
  room.closed(a2);
  step(5);
  assert.deepEqual([f.wallsUsed - up, f.stats.shots - shots, p.inp.my, p.inp.buttons], [1, 0, 0, 0]);
  assert.equal(b.code, null);
  assert.equal(host.tampered.length, 0);
});

test('a room made again from its save: what stood in before is gone, a tick from before its WELCOME never stands in, a later one does', () => {
  const { host, room, a, p, step } = fighting();
  send(a, p.nextSeq - 2, [{ my: 1, yaw: 1 }]);
  step(5);
  room.saveNow();
  const { host: h2, room: r2 } = restart(host);
  const p2 = r2.players[0], f2 = r2.match.fighters[0], yaw = yawOf(f2);
  assert.equal(p2.nextSeq, p.nextSeq);
  play(h2, r2, [], 10);
  const back = new Phone(r2);
  back.hello('t0');
  play(h2, r2, [], 5);
  assert.deepEqual([p2.inp.my, yawOf(f2)], [0, yaw], 'as the round placed it');
  back.input(back.welcome.nextSeq - 1, [tickOf({ my: 1, yaw: 1 }, back)], 0);
  play(h2, r2, [], 1);
  assert.deepEqual([p2.inp.my, yawOf(f2)], [0, yaw]);
  back.input(back.welcome.nextSeq + 1, [tickOf({ my: 1, yaw: 2 }, back)], 0);
  play(h2, r2, [], 1);
  assert.deepEqual([p2.inp.my, yawOf(f2)], [1, at(2)]);
  assert.equal(evs(back, EV.SHOT).length, 0);
  assert.equal(LIMITS.LATE_KEEP, 30);
});
