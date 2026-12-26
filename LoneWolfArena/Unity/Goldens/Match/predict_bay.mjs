// Tests only: LoneWolfArena/Unity/Goldens/Match/predict_bay.mjs. THE OWN FIGHTER'S PREDICTION ON THE BIG MAP: what the match
// server's own room (server/match: core/bay/match.js on test/bay_kit.mjs' fake host) makes of a phone's inputs there, for
// Tests/Net.Protocol/Match/MatchPredictionBayTests.cs, which steps the phone's MatchPrediction with its MatchBayGround from a
// snapshot through the 20 input ticks after it (a round trip of a third of a second) and asks where the room had the fighter.
// Seven rooms of two phones, phone 0 recorded in each:
//   start    the look round's last two seconds and the fight's first ones, the stick forward and SPRINT held all the time
//   river    out into the river before a landing and back: over the knee (0.75 m)
//   rise     along the bank while the river rises: over the knee, the hip (no sprint) and the chest
//   gate     against the gate of the first place that goes, as it goes: free from one tick to the next, down into the canal
//   bank     on what the banks of that place stand on, as it goes
//   guns     the second hand asked for while there is nothing in it, a gun walked over, a second one asked for, the two in
//            turn and shots with each, one put down
//   shield   its own sand-bag walls before it, on the big map's boxes
// The fight's clock is moved on in each room at once (its fightStart: what the water does is a function of it alone). The file's
// ticks are the room's and LATER more, as if it had been open for so long: no fight begins before tick 0, on the wire neither.
//
//   node LoneWolfArena/Unity/Goldens/Match/predict_bay.mjs > LoneWolfArena/Unity/Goldens/Match/predict_bay.json
//
// THE FILE. "of": the map's file (gen/map_bay.js). weapons[]: as in predict_vectors.json. runs[]: {name, welcome, first_seq,
// chance, ticks, words, walls, stretches}:
//   ticks       every input tick phone 0 sent: [mx, my, yaw, pitch, buttons, hand, stance] (wire)
//   words       what ROUND and BAY say from a snapshot's tick on: [tick, phase, phase_end, fight_start, side, places told ...]
//   walls       [tick, up 1 or gone 0, id, x, y, z, yaw] (wire)
//   stretches   {at, room}: at: a snapshot [tick, phase, ack_seq, queue, YOUR STATE in at_fields]; room: the one STRETCH later in
//               end_fields. None in which something happened that no phone can know (a thing taken, the script's own hand), and none
//               that hangs on a hair: the room's own mover, begun again from the words of that YOUR STATE or HAIR beside and led by
//               the same inputs, comes out more than a centimetre elsewhere (whether the floor or the wall of a corner is touched
//               first makes a stop or a slide of it; the two movers differ by their boxes' last bits). "chance": how many those were
import { C as CT, S, BTN, PHASE, EV, q } from '../../../server/match/src/core/codec.js';
import { World } from '../../../server/match/src/core/world.js';
import { Mover, MoveState, resetMove, stepMove } from '../../../server/match/src/core/motion.js';
import { depthInRoom, initBody, moveBody } from '../../../server/match/src/core/bodies.js';
import * as C from '../../../server/match/src/core/combat.js';
import { WEAPONS, WEAPON_IDS } from '../../../server/match/src/core/gen/weapons.js';
import BAY from '../../../server/match/src/core/gen/map_bay.js';
import { BAY_WORLD } from '../../../server/match/src/core/bay/map.js';
import { BANK2, BREAKS, LAST_S } from '../../../server/match/src/core/bay/water.js';
import { KIND } from '../../../server/match/src/core/bay/loot.js';
import { allIn, bayRoom } from '../../../server/match/test/bay_kit.mjs';
import { play } from '../../../server/match/test/room_harness.mjs';

const N = C.N;
const STRETCH = 10, EVERY = 3;           // snapshots: every second tick one
const LATER = 100000;
const HAIR = 0.0003;                     // m
const BESIDE = [[0, 0], [1, 0], [0.7, 0.7], [0, 1], [-0.7, 0.7], [-1, 0], [-0.7, -0.7], [0, -1], [0.7, -0.7]];
const ME_FIELDS = ['x', 'y', 'z', 'vx', 'vy', 'vz', 'fnx', 'fny', 'fnz', 'stance', 'flags', 'stanceLock', 'sinceShot', 'hand', 'gun', 'gunMag',
  'gunReserve', 'sideMag', 'sideReserve', 'cooldown', 'reload', 'heal', 'revive', 'partner', 'extra', 'hp', 'medkits', 'eye'];
const END_FIELDS = ['x', 'y', 'z', 'vx', 'vy', 'vz', 'stance', 'flags', 'hand', 'cooldown', 'reload', 'gunMag', 'sideMag'];
/** What the room sets anew on a man in every tick before he moves. */
const LED = ['moveX', 'moveY', 'yaw', 'alive', 'knocked', 'ads', 'healing', 'reviving', 'firing', 'firedRecently', 'moveMult', 'fireMove', 'ruleSpeed', 'ruleJump', 'sprinting'];
const short = (v) => (Number.isInteger(v) ? v : Number(v.toPrecision(9)));

/** Where a man stands a metre before a box of `group` and walks on through it only once the group is gone. */
function before(group) {
  const w = new World(BAY_WORLD, 4), hit = { t: 0, nx: 0, ny: 0, nz: 0, box: -1 };
  let best = null;
  for (const b of group.boxes) {
    const box = BAY_WORLD.boxes[b];
    for (const [ax, h] of [[box.az, box.h[2]], [box.ax, box.h[0]]]) for (const side of [1, -1]) {
      const dx = ax[0] * side, dz = ax[2] * side;
      if (Math.hypot(dx, dz) < 0.5) continue;
      const x = box.c[0] + dx * (h + 1), z = box.c[2] + dz * (h + 1), top = box.c[1] + box.h[1] + 0.4;
      if (!w.raycast(x, top, z, 0, -1, 0, 6, 1, hit)) continue;
      const at = [x, top - hit.t + 0.02, z, Math.atan2(dx, dz)];
      const walk = () => {
        const m = initBody(new MoveState(), 0), mover = new Mover(w);
        resetMove(m, N, ...at);
        if (depthInRoom(w, m) > 0.001) return null;
        for (let t = 0; t < 90; t++) { m.moveX = 0; m.moveY = 1; stepMove(mover, m, N); }
        return m.body;
      };
      const a = walk();
      for (const k of group.boxes) w.setBox(k, false);
      const c = a && walk();
      for (const k of group.boxes) w.setBox(k, true);
      const d = c ? Math.hypot(a.x - c.x, a.y - c.y, a.z - c.z) : 0;
      if (d > (best?.d ?? 1)) best = { d, at };
    }
  }
  return best.at;
}

/** The man of a room as his YOUR STATE has him, and as he would stand HAIR beside, moved on by the room's own mover for a stretch:
 *  Map tick -> how far from the man the farthest of them comes out. */
function beside(match, f) {
  const { mover } = match, slide = mover.moveAndSlide.bind(mover), run = [], apart = new Map();
  const own = new Mover(match.world);
  mover.moveAndSlide = (b, dt, feet) => {
    if (b === f.m.body) for (const { all } of run) for (const c of all) {
      for (const k of LED) c[k] = f.m[k];
      moveBody(own, [c], c, N);
    }
    return slide(b, dt, feet);
  };
  return {
    apart,
    /** After the room's tick n. */
    stepped(n) {
      const at = f.m.body;
      if (run[0]?.till === n) {
        const { all, from } = run.shift();
        apart.set(from, Math.max(...all.map((c) => Math.hypot(c.body.x - at.x, c.body.y - at.y, c.body.z - at.z))));
      }
      if (n % 2 !== 0) return;
      const all = BESIDE.map(([x, z]) => {
        const c = Object.assign(new MoveState(), f.m), b = c.body = Object.assign(Object.create(Object.getPrototypeOf(at)), at);
        b.place(Math.fround(at.x) + x * HAIR, Math.fround(at.y), Math.fround(at.z) + z * HAIR);
        for (const k of ['fnx', 'fny', 'fnz']) b[k] = Math.fround(q.nOf16(q.n16(b[k])));
        return c;
      });
      run.push({ all, from: n, till: n + 2 * STRETCH });
    },
  };
}

function run(name, seed, { clock = 0, secs, lead = 0, begin = () => {}, what }) {
  const { host, room } = bayRoom(2, { seed });
  const phones = allIn(room, 2), ph = phones[0], sent = new Map();
  const input = ph.input.bind(ph);
  ph.input = (seq, ticks, view) => {
    ticks.forEach((t, k) => sent.set(seq + k, t));
    input(seq, ticks, view);
  };
  const m = room.match, f = m.fighters[0], word = new Map(), moved = [];
  const step = m.step.bind(m), again = beside(m, f);
  let guns = '', chance = 0;
  m.step = (n, inp) => {
    const r = step(n, inp);
    again.stepped(n);
    word.set(n, [m.phase, m.phaseEnd + LATER, m.fightStart + LATER, f.side, ...(m.water?.order.slice(0, m.told) ?? [])]);
    const now = `${f.gunId},${f.side}`;                       // (a gun taken or put down: the room's own doing)
    if (now !== guns) moved.push(n);
    guns = now;
    return r;
  };
  const rest = () => ({ hand: C.FISTS });
  for (let i = 0; i < 100 && m.phase !== PHASE.PREP; i++) play(host, room, phones, 5, rest);
  const until = m.phaseEnd - lead;
  play(host, room, phones, until - room.tick, rest);
  if (lead === 0) play(host, room, phones, 2, rest);
  if (clock > 0) {
    m.fightStart = room.tick - Math.round(clock * 60);
    m.phaseEnd = m.fightStart + LAST_S * 60;
    play(host, room, phones, 2, rest);
  }
  const from = room.tick;
  const kit = {
    room, m, f, t: 0,
    put(x, y, z, yaw) {
      f.m.body.place(x, y, z);
      f.m.body.vx = f.m.body.vy = f.m.body.vz = 0;
      f.m.yaw = yaw;
      moved.push(room.tick, room.tick + 1);
    },
    lay(id, more = {}) {
      const gun = WEAPON_IDS.indexOf(id), b = f.m.body;
      return m.loot.put({ kind: KIND.GUN, gun, ammo: WEAPONS[gun].mag, reserve: WEAPONS[gun].mag * 2, x: b.x, y: b.y, z: b.z, ...more });
    },
    send: (msg) => ph.send(msg),
  };
  begin(kit);
  let seqWas = -1;
  play(host, room, phones, secs * 60, (p, seq) => {
    if (p !== ph) return rest();
    if (seq !== seqWas) { kit.t = room.tick - from; seqWas = seq; }
    f.hp = f.hpMax;                                           // (what the water costs is not asked here)
    return what(kit, kit.t);
  });

  const snaps = ph.all(S.SNAPSHOT).filter((s) => s.tick >= from), stretches = [], walls = [], words = [];
  let last = '';
  for (let k = 0; k < snaps.length; k++) {
    const a = snaps[k], b = snaps[k + STRETCH], w = word.get(a.tick);
    if (w && w.join() !== last) { last = w.join(); words.push([a.tick + LATER, ...w]); }
    for (const e of a.events) {
      if (e.kind === EV.WALL) walls.push([a.tick + LATER, 1, e.id, e.x, e.y, e.z, e.yaw]);
      if (e.kind === EV.WALL_GONE) walls.push([a.tick + LATER, 0, e.id, 0, 0, 0, 0]);
    }
    if (k % EVERY !== 0 || !b || a.ackSeq === 0xffffffff || b.ackSeq <= a.ackSeq || (b.queue & 0x60) !== 0) continue;
    if ((a.me.extra | b.me.extra) & 1 || !(a.me.flags & 8) || !(b.me.flags & 8)) continue;
    if (moved.some((t) => t > a.tick && t <= b.tick)) continue;
    if (walls.some((e) => e[0] === a.tick + LATER) || snaps.slice(k + 1, k + STRETCH + 1).some((s) => s.events.some((e) => e.kind === EV.WALL || e.kind === EV.WALL_GONE))) continue;
    let whole = true;
    for (let seq = a.ackSeq; seq <= b.ackSeq; seq++) if (!sent.has(seq)) whole = false;
    if (!whole) continue;
    if (again.apart.get(a.tick) > 0.01) { chance++; continue; }
    stretches.push({
      at: [a.tick + LATER, a.phase, a.ackSeq, a.queue, ...ME_FIELDS.map((x) => short(a.me[x]))],
      room: [b.ackSeq, ...END_FIELDS.map((x) => short(b.me[x]))],
    });
  }
  const first = Math.min(...stretches.map((s) => s.at[2])), end = Math.max(...stretches.map((s) => s.room[0])), ticks = [];
  for (let seq = first; seq <= end; seq++) {
    const t = sent.get(seq);
    ticks.push(t ? [t.mx, t.my, t.yaw, t.pitch, t.buttons, t.hand, t.stance] : null);
  }
  const w = ph.welcome;
  if (ph.code !== null) throw new Error(`${name}: the room closed the phone's line (${ph.code})`);
  process.stderr.write(`${name}: ${snaps.length} snapshots, ${stretches.length} stretches (${chance} left to chance), ${words.length} words; ends at ${[f.m.body.x, f.m.body.y, f.m.body.z].map((v) => v.toFixed(1))}\n`);
  return { name, welcome: { you: w.you, map: w.map, speed: w.speed, jump: w.jump }, first_seq: first, chance, ticks, words, walls, stretches };
}

const landing = (k) => BAY_WORLD.landings[k.m.lots[0]];
const sway = (t) => 0.5 * Math.sin(t / 50);
/** Forward and a little to a side (the stick is never longer than 1). */
const stick = (side) => ({ mx: Math.sin(side), my: Math.cos(side) * 0.99 });
/** The group of a kind that goes with the first place of the order. */
const first = (k, kind) => BAY_WORLD.groups.find((g) => g.kind === kind && g.a === k.m.water.order[0]);

const guns = (k, t) => {
  if (t === 40) k.lay('ar');                                  // (walked over: his)
  if (t === 170) k.want = k.lay('sniper');
  if (t === 176) k.send({ type: CT.TAKE, id: k.want });       // (the second one, asked for)
  if (t === 520) k.send({ type: CT.DROP, what: 0 });
  const hand = t < 100 ? C.SIDE : t < 240 ? C.GUN : t < 330 ? C.SIDE : t < 400 ? C.GUN : t < 440 ? C.FISTS : t < 560 ? C.SIDE : C.GUN;
  let buttons = t % 90 < 30 ? 0 : BTN.SPRINT;
  if ((t > 120 && t < 160) || (t > 250 && t < 300) || (t > 340 && t < 380) || (t > 450 && t < 500)) buttons |= BTN.FIRE;
  if (t === 310) buttons |= BTN.RELOAD;
  const dir = Math.floor(t / 60) * 1.9;
  return { mx: Math.sin(dir), my: Math.cos(dir), yaw: landing(k).yaw + Math.PI + sway(t), pitch: 1, buttons, hand };
};

const out = {
  what: 'the own fighter\'s prediction on the big map: 20 ticks from YOUR STATE through the phone\'s own inputs, and where the room had him',
  made: 'node LoneWolfArena/Unity/Goldens/Match/predict_bay.mjs (server/match: test/bay_kit.mjs, src/core/bay)',
  of: BAY.of,
  at_fields: ['tick', 'phase', 'ack_seq', 'queue', ...ME_FIELDS],
  end_fields: ['seq', ...END_FIELDS],
  weapons: WEAPONS.map((d) => [C.moveMult(d), d.fire_move, d.equip, d.interval, d.reload, d.mag, d.melee ? 1 : 0, d.reload_short]),
  runs: [
    run('start', 7, { lead: 120, secs: 7, what: (k, t) => ({ ...stick(0.3 * Math.sin(t / 40)), yaw: landing(k).yaw + (t < 260 ? 0 : Math.PI) + sway(t), buttons: BTN.SPRINT, hand: C.GUN }) }),
    run('river', 8, { clock: 6, secs: 9, what: (k, t) => ({ my: 1, yaw: landing(k).yaw + (Math.floor(t / 130) % 2 === 0 ? 0 : Math.PI) + sway(t), buttons: t % 200 < 120 ? BTN.SPRINT : 0, hand: C.GUN }) }),
    run('rise', 9, { clock: 103, secs: 13, begin: (k) => { const l = landing(k); k.put(l.x - Math.sin(l.yaw) * 7, 1, l.z - Math.cos(l.yaw) * 7, l.yaw); },
      what: (k, t) => ({ my: 1, yaw: landing(k).yaw + (Math.floor(t / 90) % 2 === 0 ? Math.PI / 2 : -Math.PI / 2) + 0.4 * sway(t), buttons: BTN.SPRINT, hand: C.GUN }) }),
    run('gate', 10, { clock: BREAKS[0] - 2.5, secs: 6, begin: (k) => { k.at = before(first(k, 'gate')); k.put(...k.at); },
      what: (k, t) => ({ my: 1, yaw: k.at[3] + 0.2 * sway(t), buttons: BTN.SPRINT, hand: C.GUN }) }),
    run('bank', 11, { clock: BREAKS[0] + BANK2 - 2.5, secs: 6, begin: (k) => { k.at = before(first(k, 'bank2')); k.put(...k.at); },
      what: (k, t) => ({ my: 1, yaw: k.at[3] + 0.2 * sway(t), buttons: BTN.SPRINT, hand: C.GUN }) }),
    run('guns', 12, { clock: 20, secs: 11, what: guns }),
    run('shield', 13, { clock: 30, secs: 10, begin: (k) => { k.f.walls = 3; },
      what: (k, t) => ({ ...stick(0.4 * Math.sin(t / 25)), yaw: landing(k).yaw + Math.PI + sway(t), buttons: t === 60 || t === 260 ? BTN.WALL : 0, hand: C.GUN }) }),
  ],
};
process.stdout.write(JSON.stringify(out).replaceAll('{"at"', '\n{"at"').replaceAll('{"name"', '\n{"name"') + '\n');
