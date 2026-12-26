// Where a shield wall stands, room and phone: the WALL event rounds its spot to 1/64 m and its turn to
// 1/65536 of a circle, and the phone's fighter walks against the wall the event says (its prediction). So
// the room puts the wall there too (src/core/combat.js wallSpot): the same box on both, a corner is the
// same corner. And moved to that grid it still never stands in a fighter: neither the one who puts it up,
// lying or not, nor one near it.
import assert from 'node:assert/strict';
import { existsSync, readFileSync } from 'node:fs';
import { test } from 'node:test';
import { MAPS } from '../src/core/rules.js';
import { World, BOX, BOX_STRIDE, shieldPanels } from '../src/core/world.js';
import { Mover, setStance } from '../src/core/motion.js';
import { initBody, partsOf } from '../src/core/bodies.js';
import * as C from '../src/core/combat.js';
import { FIGHTER, SHIELD } from '../src/core/gen/weapons.js';
import { C as CT, S, EV, BTN, PHASE, q } from '../src/core/codec.js';
import { makeRoom, join, play } from './room_harness.mjs';

/** The three boxes of a wall slot, as the movement and the shots meet them. */
const boxes = (world, slot) => {
  const o = (world.wallFirst + slot * 3) * BOX_STRIDE;
  return [...world.data.subarray(o, o + 3 * BOX_STRIDE)];
};

test('the room\'s wall is the one its event says, to the bit', () => {
  const { host, room } = makeRoom();
  const phones = join(room, 2);
  for (const p of phones) p.send({ type: CT.READY, ready: 1 });
  while (room.match.phase !== PHASE.FIGHT) play(host, room, phones, 1);
  const [a, b] = phones, m = room.match, f = m.fighters[0], phone = new World(MAPS[1], 8);
  const rng = new C.Rng(11);
  let seen = 0;
  for (let i = 0; i < 160; i++) {
    m.phaseEnd = m.tick + 100000;
    f.walls = 3; f.wallsUsed = 0;
    f.m.body.place(rng.range(-12, 12), rng.range(0, 1.2), rng.range(-2.5, 0));
    const look = { yaw: rng.range(0, 6.2831), pitch: rng.range(-0.6, 0.6) };
    const told = b.rx.length;
    play(host, room, phones, 1, (p) => (p === a ? { ...look, buttons: BTN.WALL } : {}));
    play(host, room, phones, 6);
    for (const s of b.rx.slice(told).filter((x) => x.type === S.SNAPSHOT)) {
      for (const e of s.events.filter((x) => x.kind === EV.WALL)) {
        const w = m.walls.find((x) => x.on && x.id === e.id);
        const at = phone.addWall(q.posOf16(e.x), q.posOf16(e.y), q.posOf16(e.z), q.yawOf16(e.yaw), SHIELD);
        assert.deepEqual(boxes(m.world, w.slot), boxes(phone, at), `wall ${e.id}`);
        assert.deepEqual([w.x, w.y, w.z, w.yaw], [q.posOf16(e.x), q.posOf16(e.y), q.posOf16(e.z), q.yawOf16(e.yaw)]);
        phone.removeWall(at);
        seen++;
      }
    }
    for (const w of m.walls) if (w.on) m._removeWall(w, false);
  }
  assert.ok(seen > 100, `${seen} walls`);
});

test('its three boxes are the engine\'s own, to the bit (Goldens/Arena/shield_wall.json, made by Godot)', (t) => {
  // (the phone builds the same ones: Goldens/Match/wall_boxes.json, made here, and MatchWallBoxesTests.cs)
  const file = new URL('../../../Unity/Goldens/Arena/shield_wall.json', import.meta.url);
  if (!existsSync(file)) {
    t.skip('the Unity project\'s Goldens/Arena is not in this tree');
    return;
  }
  const { at, fwd, shapes } = JSON.parse(readFileSync(file, 'utf8')).placed, F = Math.fround;
  const panels = shieldPanels(F(at[0]), F(at[1]), F(at[2]), F(fwd[0]), F(fwd[2]), SHIELD);
  const plain = (v) => v.map((x) => x + 0);                     // (-0 is 0)
  assert.equal(panels.length, shapes.length);
  shapes.forEach((s, k) => {
    assert.deepEqual(plain(panels[k].c), s.origin, `box ${k}: its centre`);
    assert.deepEqual(plain(panels[k].h), s.size.map((x) => F(x * 0.5)), 'half its size');
    assert.deepEqual([panels[k].ax, panels[k].ay, panels[k].az].map(plain), s.axes, 'its turn');
  });
});

// ---- never in a fighter

const FLOOR = { boxes: [{ c: [0, -0.5, 0], h: [60, 0.5, 60], ax: [1, 0, 0], ay: [0, 1, 0], az: [0, 0, 1] }], barriers: [], map_rect: [-60, -60, 120, 120] };

function fighter(mover, slot, stance, x, z, yaw, lies) {
  const f = new C.Fighter(slot, slot);
  C.resetForRound(f, x, 0, z, yaw, FIGHTER.MAX_HP);
  initBody(f.m, slot);
  f.holdFire = false; f.frozen = false; f.m.alive = true;
  if (stance) assert.ok(setStance(mover, f.m, C.N, stance));
  f.m.bodyYaw = lies;
  return f;
}

/** The free way between body m (its capsule and a lying one's pads) and the wall in slot, flat: under 0 it is in it. */
function freeOf(world, slot, m) {
  const parts = new Float64Array(28), n = partsOf(m, parts), d = world.data;
  let least = Infinity;
  for (let k = 0; k < n; k++) {
    for (let i = 0; i < 3; i++) {
      const o = (world.wallFirst + slot * 3 + i) * BOX_STRIDE;
      const dx = parts[k * 7] - d[o + BOX.CX], dz = parts[k * 7 + 2] - d[o + BOX.CX + 2];
      const u = Math.abs(dx * d[o + BOX.AX] + dz * d[o + BOX.AX + 2]) - d[o + BOX.HX];
      const v = Math.abs(dx * d[o + BOX.AZ] + dz * d[o + BOX.AZ + 2]) - d[o + BOX.HX + 2];
      least = Math.min(least, Math.hypot(Math.max(u, 0), Math.max(v, 0)) - parts[k * 7 + 6]);
    }
  }
  return least;
}

test('on the wire\'s grid a wall never stands in a fighter, and next to where the ghost showed it', () => {
  const world = new World(FLOOR, 4), mover = new Mover(world), rng = new C.Rng(5);
  const ghost = {}, spot = {};
  let walls = 0, near = 0, none = 0, least = Infinity, moved = 0;
  for (let i = 0; i < 20000; i++) {
    const stance = Math.floor(rng.range(0, 3)), yaw = rng.range(0, 6.2831);
    const x = rng.range(-10, 10), z = rng.range(-10, 10);
    const f = fighter(mover, 0, stance, x, z, yaw, stance === 2 && rng.next() < 0.5 ? rng.range(0, 6.2831) : yaw);
    f.pitch = rng.range(-1, 1);
    const all = [f.m];
    for (let k = rng.next() < 0.5 ? 1 : 2; k > 0; k--) {
      const way = yaw + rng.range(-1, 1), d = rng.range(0.8, 4);
      all.push(fighter(mover, k, Math.floor(rng.range(0, 3)), x - Math.sin(way) * d, z - Math.cos(way) * d, 0, rng.range(0, 6.2831)).m);
    }
    const shown = C.ghostSpot(world, f, ghost, all), put = C.wallSpot(world, f, spot, all);
    assert.equal(put === null, shown === null, 'a wall where the ghost shows one, none where it shows none');
    if (!put) { none++; continue; }
    walls++;
    for (const k of ['x', 'y', 'z']) assert.equal(spot[k], q.posOf16(q.pos16(spot[k])), `${k} on the grid`);
    assert.equal(spot.yaw, q.yawOf16(q.yaw16(ghost.yaw)));
    const off = Math.max(Math.abs(spot.x - ghost.x), Math.abs(spot.z - ghost.z));
    assert.ok(off <= 2.5 / 64 + 1e-12, `${off} m from the ghost`);
    if (off > 1 / 128 + 1e-12) moved++;
    const slot = world.addWall(spot.x, spot.y, spot.z, spot.yaw, SHIELD);
    let free = Infinity;
    for (const m of all) free = Math.min(free, freeOf(world, slot, m));
    world.removeWall(slot);
    least = Math.min(least, free);
    if (free < 0.1) near++;
    assert.ok(free >= -1e-12, `case ${i}: ${(free * 1000).toFixed(1)} mm`);
  }
  assert.ok(walls > 8000 && none > 5000 && near > 2000 && moved > 50, `${walls} walls, ${none} none, ${near} next to a body, ${moved} moved out of one, ${least} m`);
});
