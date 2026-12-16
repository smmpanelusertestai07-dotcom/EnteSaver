// The aim measures of a match (src/core/measures.js, design ANTI-CHEAT c), rule by rule and at
// each rule's edge: R reaction (the encounter, its 1 s gap, the 10 degrees off the body, the hit
// within 1 s, under 150 ms), S snap (the one-tick turn of more than 15 degrees, ending within 1.5
// degrees of the head or chest, from more than 10 degrees off the body, from a still look), H
// headshots without the drag headshot, A shots at more than 40 m within 3 degrees. Two real
// fighters stand still; the test plays the shooter's look tick by tick and gives the measures each
// sight check and each gun shot as the room does (room.js _interest, rules.js onShot).
import assert from 'node:assert/strict';
import { test } from 'node:test';
import * as C from '../src/core/combat.js';
import { Measures, MEASURE } from '../src/core/measures.js';
import { PHASE } from '../src/core/codec.js';

const DEG = Math.PI / 180;
const LINGER = 30;

/** Shooter A (slot 0) at the origin; enemy B (slot 1) `dist` m away, `side` degrees right of -Z. */
function scene({ dist = 11, side = 30, back = 2, stance = 0, held = null } = {}) {
  const A = new C.Fighter(0, 0);
  C.resetForRound(A, 0, 0, 0, 0, 200);
  const B = new C.Fighter(1, 1);
  C.resetForRound(B, Math.sin(side * DEG) * dist, 0, -Math.cos(side * DEG) * dist, Math.PI, 200);
  B.m.stance = stance;
  const seenUntil = new Float64Array(4).fill(-1);
  const match = { fighters: [A, B], tick: 300, phase: PHASE.FIGHT, fightStart: 0 };
  // held: the ticks on which the room held A's last input (its phone's did not come in time)
  const heldTicks = held ?? new Set();
  const ms = new Measures(match, 2, back, seenUntil, LINGER, (slot) => ({ held: slot === 0 && heldTicks.has(match.tick) }));
  const cx = { A, B, match, ms, seenUntil, heldTicks };
  // some ticks of history
  for (let i = 0; i < 20; i++) step(cx, look(cx, 'chest', 40));
  return cx;
}

const eye = (f) => ({ x: f.m.body.x, y: f.m.body.y + C.POSES[f.m.stance].eye, z: f.m.body.z });

/** Half B's body width as A's eye sees it, in degrees (what "off its body" takes off). */
function bodyAngle(cx) {
  const e = eye(cx.A), p = partOf(cx.B, 'chest');
  return Math.atan2(MEASURE.BODY_R, Math.hypot(p.x - e.x, p.y - e.y, p.z - e.z)) / DEG;
}

function partOf(f, key) {
  const b = f.m.body, out = { x: 0, y: 0, z: 0 };
  C.posePoint(b.x, b.y, b.z, f.m.yaw, C.POSES[f.m.stance][key], out);
  return out;
}

/** A's look onto B's part (chest / head), `up` degrees above it (a pitch change: exactly that far). */
function look(cx, key = 'chest', up = 0) {
  const e = eye(cx.A), p = partOf(cx.B, key);
  const dx = p.x - e.x, dy = p.y - e.y, dz = p.z - e.z, l = Math.hypot(dx, dy, dz);
  return { yaw: Math.atan2(-dx, -dz), pitch: Math.asin(dy / l) + up * DEG };
}

/**
 * The shot's rig as tryFire has it: from A's eye along its view now, the look plus the room's kick
 * (the room's own rig starts on the camera's line).
 */
function rig(cx) {
  const e = eye(cx.A), yaw = cx.A.m.yaw + cx.A.recoilYaw * DEG, pitch = cx.A.pitch + cx.A.recoilPitch * DEG;
  const cp = Math.cos(pitch);
  return { ox: e.x, oy: e.y, oz: e.z, dx: -Math.sin(yaw) * cp, dy: Math.sin(pitch), dz: -Math.cos(yaw) * cp };
}

/** One tick: A's look, then (as in rules.js) the shot of that tick, then the room's look record and the history. */
function step(cx, lk, shot = null) {
  const n = ++cx.match.tick;
  cx.A.m.yaw = lk.yaw;
  cx.A.pitch = lk.pitch;
  if (shot) shot(n);
  cx.ms.look(n);
  cx.A.remember(n);
  cx.B.remember(n);
  return n;
}

function tally(...hits) {
  const t = { n: hits.length, victims: [], head: [], body: [], wasStanding: [] };
  hits.forEach((h, i) => {
    t.victims[i] = h.victim ?? 1; t.head[i] = h.head ?? 0; t.body[i] = h.body ?? 0; t.wasStanding[i] = h.standing === false ? 0 : 1;
  });
  return t;
}

/** A gun shot of A's on the next tick with look lk, its view time `view`, B taking `hit`. */
function fire(cx, lk, { view = null, hit = { body: 50 }, dragged = false } = {}) {
  return step(cx, lk, (n) => {
    cx.A.view = view ?? n - 4;
    cx.ms.shot(cx.A, rig(cx), dragged, hit ? tally(hit) : tally());
  });
}

/** The room's sight check of (A, B) on the next tick: clear, so B is sent from now on. */
function sight(cx, lk) {
  const n = step(cx, lk);
  cx.ms.seen(cx.A, cx.B, n, rig(cx));
  cx.seenUntil[1] = n + LINGER;
  return n;
}

// ------------------------------------------------------------------ R

test('R: an enemy coming into sight with the aim more than 10 degrees off its body is an encounter', () => {
  const body = bodyAngle(scene());                           // half the body's width at 11 m, in degrees
  assert.ok(body > 2 && body < 3);
  for (const [up, encounter] of [[10 + body + 0.01, 1], [10 + body - 0.01, 0], [40, 1]]) {
    const cx = scene();
    step(cx, look(cx, 'chest', up));
    sight(cx, look(cx, 'chest', up));
    assert.equal(cx.ms.of(0).enc, encounter, `aim ${up.toFixed(2)} degrees off the chest`);
  }
});

test('R: an encounter needs the enemy out of sight for more than 1 s and no hit on it in that second', () => {
  for (const [lastClearAgo, encounter] of [[60, 0], [61, 1]]) {
    const cx = scene();
    const n = cx.match.tick + 1;
    cx.seenUntil[1] = n - lastClearAgo + LINGER;
    sight(cx, look(cx, 'chest', 30));
    assert.equal(cx.ms.of(0).enc, encounter, `last in sight ${lastClearAgo} ticks before`);
  }
  for (const [hitAgo, encounter] of [[60, 0], [61, 1]]) {
    const cx = scene();
    fire(cx, look(cx), { view: cx.match.tick });           // a hit while B was not sent (a blind spray)
    for (let i = 1; i < hitAgo; i++) step(cx, look(cx, 'chest', 30));
    sight(cx, look(cx, 'chest', 30));
    assert.equal(cx.ms.of(0).enc, encounter, `hit ${hitAgo} ticks before`);
  }
});

test('R: no encounter outside the fight, with a teammate, or with a knocked enemy', () => {
  const cx = scene();
  cx.match.phase = PHASE.PREP;
  sight(cx, look(cx, 'chest', 30));
  assert.equal(cx.ms.of(0).enc, 0);
  const cx2 = scene();
  cx2.B.team = 0;
  sight(cx2, look(cx2, 'chest', 30));
  assert.equal(cx2.ms.of(0).enc, 0);
  const cx3 = scene();
  cx3.B.knocked = true;
  sight(cx3, look(cx3, 'chest', 30));
  assert.equal(cx3.ms.of(0).enc, 0);
});

test('R: the first hit within 1 s counts; under 150 ms (9 ticks) of view time from the earliest sight tick is fast', () => {
  // back = 2 (a sight check every 2 ticks): the enemy can have come into sight on the tick after the last check
  for (const [after, counted, fast] of [[8.99, 1, 1], [9, 1, 0], [60, 1, 0], [60.5, 0, 0], [-3, 1, 1]]) {
    const cx = scene();
    const n = sight(cx, look(cx, 'chest', 30));
    const s0 = n - 1;
    fire(cx, look(cx), { view: s0 + after });
    fire(cx, look(cx), { view: s0 + 2 });                   // a second hit: not a new reaction
    const m = cx.ms.of(0);
    assert.deepEqual(m.r, [counted, fast], `first hit ${after} ticks after`);
  }
});

test('R: a coarse sight check (a big room) only makes a reaction longer, never shorter', () => {
  const cx = scene({ back: 12 });                            // checked every 12 ticks
  const n = sight(cx, look(cx, 'chest', 30));
  fire(cx, look(cx), { view: n + 0 });                       // a hit on the very tick it was found
  assert.deepEqual(cx.ms.of(0).r, [1, 0], '12 ticks back: 11 + 0 is not under 9');
  const cx2 = scene({ back: 12 });
  const n2 = sight(cx2, look(cx2, 'chest', 30));
  fire(cx2, look(cx2), { view: n2 - 3 });
  assert.deepEqual(cx2.ms.of(0).r, [1, 1]);
});

test('R: the aim tested is the one at the earliest tick the enemy can have come into sight', () => {
  // a big room: A turned onto B between the checks; at the earliest tick it looked 30 degrees away
  const cx = scene({ back: 12 });
  for (let i = 0; i < 6; i++) step(cx, look(cx, 'chest', 30));
  for (let i = 0; i < 5; i++) step(cx, look(cx));
  sight(cx, look(cx));
  assert.equal(cx.ms.of(0).enc, 1);
});

test('R: hits on a knocked enemy and the fists are no reaction', () => {
  const cx = scene();
  sight(cx, look(cx, 'chest', 30));
  fire(cx, look(cx), { view: cx.match.tick, hit: { body: 30, standing: false } });
  assert.deepEqual(cx.ms.of(0).r, [0, 0]);
  assert.deepEqual(cx.ms.of(0).s, [0, 0]);
});

// ------------------------------------------------------------------ S

/** A still look `up` degrees above the chest for 8 ticks, then one tick onto the target, shot then. */
function snapShot(cx, { from = 40, onto = 'chest', ontoUp = 0, still = 0, shotLater = 0 } = {}) {
  const start = look(cx, 'chest', from);
  for (let i = 0; i < 8; i++) {
    // `still` degrees of turning in all over the 6 ticks before the snap, in equal parts
    const k = Math.max(0, i - 1);
    step(cx, { yaw: start.yaw, pitch: start.pitch + ((still * Math.min(k, 6)) / 6) * DEG });
  }
  const end = look(cx, onto, ontoUp);
  if (shotLater) {
    step(cx, end);
    for (let i = 1; i < shotLater; i++) step(cx, end);
  }
  fire(cx, end, { hit: { body: 50 } });
  return cx.ms.of(0).s;
}

test('S: a one-tick turn of more than 15 degrees that ends on the chest or head from a still look is a snap', () => {
  assert.deepEqual(snapShot(scene()), [1, 1]);
  assert.deepEqual(snapShot(scene(), { onto: 'head' }), [1, 1]);
  assert.deepEqual(snapShot(scene(), { shotLater: 1 }), [1, 1], 'the shot on the tick after the turn');
  assert.deepEqual(snapShot(scene(), { shotLater: 2 }), [1, 0], 'two ticks after: no');
});

test('S: each edge of the snap rule', () => {
  // the turn's size (it starts that far above the chest): 15 degrees is not more than 15
  assert.deepEqual(snapShot(scene(), { from: 15.05 }), [1, 1]);
  assert.deepEqual(snapShot(scene(), { from: 14.95 }), [1, 0]);
  // where it ends: within 1.5 degrees of the chest (or of the head)
  assert.deepEqual(snapShot(scene(), { from: 40, ontoUp: -1.45 }), [1, 1]);
  assert.deepEqual(snapShot(scene(), { from: 40, ontoUp: -1.55, onto: 'chest' }), [1, 0]);
  // where it starts: more than 10 degrees off the body (close by, the body is wide)
  const near = bodyAngle(scene({ dist: 3 }));
  assert.ok(near > 5 && near < 10);
  assert.deepEqual(snapShot(scene({ dist: 3 }), { from: 10 + near + 0.01 }), [1, 1]);
  assert.deepEqual(snapShot(scene({ dist: 3 }), { from: 10 + near - 0.01 }), [1, 0], 'a turn of more than 15 degrees, but from on the body');
  // from a still look: under 5 degrees of turning in all over the 6 ticks before
  assert.deepEqual(snapShot(scene(), { still: 4.9 }), [1, 1]);
  assert.deepEqual(snapShot(scene(), { still: 5.1 }), [1, 0]);
});

test('S: a thumb swipe that speeds up and slows down over several ticks is no snap, at any frame rate', () => {
  // a 60 degree flick over 6 ticks (bell shaped: 4, 10, 16, 16, 10, 4), shot on the last one
  const cx = scene();
  const end = look(cx);
  const parts = [4, 10, 16, 16, 10, 4];
  let off = 60;
  for (let i = 0; i < 8; i++) step(cx, { yaw: end.yaw, pitch: end.pitch + off * DEG });
  for (let i = 0; i < parts.length - 1; i++) {
    off -= parts[i];
    step(cx, { yaw: end.yaw, pitch: end.pitch + off * DEG });
  }
  fire(cx, end);
  assert.deepEqual(cx.ms.of(0).s, [1, 0]);
  // the same flick on a phone at 20 frames a second: the look jumps every third tick (16, 28, 16),
  // so its last jump is more than 15 degrees and ends on the chest, but the look was not still
  const cx2 = scene();
  const e2 = look(cx2);
  for (let i = 0; i < 8; i++) step(cx2, { yaw: e2.yaw, pitch: e2.pitch + 60 * DEG });
  for (const [o, n] of [[44, 3], [16, 3]]) for (let i = 0; i < n; i++) step(cx2, { yaw: e2.yaw, pitch: e2.pitch + o * DEG });
  fire(cx2, e2);
  assert.deepEqual(cx2.ms.of(0).s, [1, 0]);
});

test('R and S read only ticks with the phone\'s own input (a stalled phone\'s look stands still, then jumps)', () => {
  // the look held through a stall, then the phone's next input is on the chest: no snap
  const cx = scene();
  const start = look(cx, 'chest', 40);
  cx.heldTicks.add(cx.match.tick + 8);                      // the tick before the turn is held
  for (let i = 0; i < 8; i++) step(cx, start);
  fire(cx, look(cx));
  assert.deepEqual(cx.ms.of(0).s, [1, 0]);
  // a held tick inside the still window: no snap either
  const cx2 = scene();
  const s2 = look(cx2, 'chest', 40);
  cx2.heldTicks.add(cx2.match.tick + 5);
  for (let i = 0; i < 8; i++) step(cx2, s2);
  fire(cx2, look(cx2));
  assert.deepEqual(cx2.ms.of(0).s, [1, 0]);
  // the turn on the tick before (the phone's own), the shot on a held tick: the room's trigger, no snap
  const cx5 = scene();
  const s5 = look(cx5, 'chest', 40);
  for (let i = 0; i < 8; i++) step(cx5, s5);
  step(cx5, look(cx5));
  cx5.heldTicks.add(cx5.match.tick + 1);
  fire(cx5, look(cx5));
  assert.deepEqual(cx5.ms.of(0).s, [1, 0]);
  // the control: the same with no held tick is a snap
  const cx3 = scene();
  const s3 = look(cx3, 'chest', 40);
  for (let i = 0; i < 8; i++) step(cx3, s3);
  fire(cx3, look(cx3));
  assert.deepEqual(cx3.ms.of(0).s, [1, 1]);
  // a hit on a held tick (the room's held trigger) is no reaction; the phone's own next hit is
  const cx4 = scene();
  const n = sight(cx4, look(cx4, 'chest', 30));
  cx4.heldTicks.add(n + 1);
  fire(cx4, look(cx4), { view: n + 1 });
  assert.deepEqual(cx4.ms.of(0).r, [0, 0]);
  assert.deepEqual(cx4.ms.of(0).s, [1, 0]);
  fire(cx4, look(cx4), { view: n + 20 });
  assert.deepEqual(cx4.ms.of(0).r, [1, 0]);
});

test('S: the snap ends where the crosshair is: the look plus the room\'s kick', () => {
  // the look stops 3 degrees under the chest, the kick holds the view 3 degrees up: on the chest
  const cx = scene();
  cx.A.recoilPitch = 3;
  assert.deepEqual(snapShot(cx, { ontoUp: -3 }), [1, 1]);
  const cx2 = scene();
  assert.deepEqual(snapShot(cx2, { ontoUp: -3 }), [1, 0], 'no kick: 3 degrees under the chest');
});

// ------------------------------------------------------------------ H

test('H: hits with a head part count, unless the drag headshot was honoured on that shot', () => {
  const cx = scene();
  fire(cx, look(cx, 'head'), { hit: { head: 80 } });
  fire(cx, look(cx, 'head'), { hit: { head: 40, body: 30 } });
  fire(cx, look(cx, 'head'), { hit: { head: 80 }, dragged: true });
  fire(cx, look(cx), { hit: { body: 50 } });
  fire(cx, look(cx), { hit: null });
  fire(cx, look(cx), { hit: { head: 80, standing: false } });
  assert.deepEqual(cx.ms.of(0).h, [4, 2]);
});

// ------------------------------------------------------------------ A

test('A: shots aimed within 3 degrees of an enemy in sight more than 40 m away, and their hits', () => {
  for (const [dist, off, seen, counted] of [[41, 2.9, true, 1], [39, 0, true, 0], [41, 3.1, true, 0], [41, 0, false, 0]]) {
    const cx = scene({ dist });
    if (seen) cx.seenUntil[1] = cx.match.tick + 100;
    fire(cx, look(cx, 'chest', off), { hit: { body: 20 } });
    fire(cx, look(cx, 'chest', off), { hit: null });
    assert.deepEqual(cx.ms.of(0).a, [2 * counted, counted], `${dist} m, ${off} degrees, seen ${seen}`);
  }
});

test('the counts come back after a restart; a malformed save is ignored', () => {
  const cx = scene();
  fire(cx, look(cx, 'head'), { hit: { head: 80 } });
  const saved = cx.ms.save();
  const fresh = scene();
  fresh.ms.load(saved);
  assert.deepEqual(fresh.ms.of(0), cx.ms.of(0));
  fresh.ms.load([1, 2, 3]);
  assert.deepEqual(fresh.ms.of(0), cx.ms.of(0));
});
