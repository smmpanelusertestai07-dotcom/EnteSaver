// The big map on the server (core/bay/map.js, gen/map_bay.js by tools/match/bay_map.mjs): it is the phones' own file, a
// body goes where the phone's own movement takes it (Goldens/Match/bay_walks.json, walked by the phone's code), a room on it
// is made at once, and twenty people walking cost a tick next to nothing. The phone works in single precision, and so does the
// server where a body touches a box (bay/contacts.js); the rest it works out in double, 200 m from the middle a hundredth of a
// millimetre apart: so of the walks, each two and a half seconds against walls, stairs and trees, a few end on the other side
// of an edge (a room sets such a fighter right at once).
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import BAY from '../src/core/gen/map_bay.js';
import { BAY_WORLD, CANALS, RIVER, fieldAt, regionAt } from '../src/core/bay/map.js';
import { initBody, moveBody } from '../src/core/bodies.js';
import { FIGHTER } from '../src/core/gen/weapons.js';
import { MoveState, Mover, doJump, fighterNumbers, resetMove, setSprint, setStance, stepMove } from '../src/core/motion.js';
import { World } from '../src/core/world.js';
import { BYTES, makeModule, readBay } from '../../../tools/match/bay_map.mjs';

const N = fighterNumbers(FIGHTER);
const golden = JSON.parse(readFileSync(new URL('../../../Unity/Goldens/Match/bay_walks.json', import.meta.url), 'utf8'));

test('the big map is made of the game\'s own file', () => {
  const file = readFileSync(BYTES);
  assert.equal(makeModule(file), readFileSync(new URL('../src/core/gen/map_bay.js', import.meta.url), 'utf8'),
    'the map changed: node LoneWolfArena/tools/match/bay_map.mjs');
  assert.equal(golden.of, BAY.of, 'the map changed: walk it again (BayWalksTests.cs says how)');
  const m = readBay(file);
  assert.equal(BAY_WORLD.places.length, 9);
  assert.equal(BAY_WORLD.landings.length, 20);
  assert.ok(BAY_WORLD.loot.length >= 200, `${BAY_WORLD.loot.length} places for things`);
  assert.ok(BAY_WORLD.boxes.length >= 3500 && BAY_WORLD.boxes.length < m.shapes.length);
  for (const b of BAY_WORLD.boxes) for (const k of [...b.c, ...b.h, ...b.ax, ...b.ay, ...b.az]) assert.ok(Number.isFinite(k));
  for (const [f, p] of BAY_WORLD.places.entries()) {
    const [x, z] = [0, 1].map((k) => p.corners.reduce((s, c) => s + c[k], 0) / 4);
    assert.equal(fieldAt(x, z), f, p.name);
    for (const kind of ['gate', 'bank1', 'bank2']) assert.ok(BAY_WORLD.groups.some((g) => g.kind === kind && g.a === f && g.boxes.length > 0), `${p.name}: ${kind}`);
  }
  assert.equal(regionAt(-50, -100), CANALS);
  for (const l of BAY_WORLD.landings) assert.equal(regionAt(l.x, l.z), RIVER);
});

test('four hundred walks end where the phone\'s own movement ends them', () => {
  const world = new World(BAY_WORLD, 4), mover = new Mover(world), apart = [];
  let exact = 0;
  for (const [i, w] of golden.walks.entries()) {
    const [x, y, z, yaw, how] = w, at = w.slice(5);
    const m = new MoveState();
    resetMove(m, N, x, y, z, yaw);
    let off = 0;
    for (let t = 1; t <= at.length / 3 * 50; t++) {
      m.moveX = how === 3 ? 0.6 : 0; m.moveY = how === 3 ? 0.8 : 1;
      if (how === 1) m.yaw += 0.015625;
      if (how === 4 && t === 75) m.yaw += 2.5;
      if (how === 3 && t === 1) setStance(mover, m, N, 1);
      setSprint(m, how === 0 || how === 4);
      if (how === 2 && t % 40 === 0) doJump(m);
      stepMove(mover, m, N);
      if (t % 50) continue;
      const k = (t / 50 - 1) * 3;
      off = Math.max(off, Math.abs(m.body.x - at[k]), Math.abs(m.body.y - at[k + 1]), Math.abs(m.body.z - at[k + 2]));
    }
    assert.ok(m.body.y > at.at(-2) - 5, `walk ${i} fell through the ground`);
    if (off < 0.001) exact++;
    if (off > 0.02) apart.push(`${i}: ${off.toFixed(2)} m`);
  }
  console.log(`    400 walks: ${exact} the same to a millimetre, all but ${apart.length} to two centimetres (${apart.join(', ')})`);
  assert.ok(exact >= 300, `${exact} of 400`);
  assert.ok(apart.length <= 12, `${apart.length} of 400 end somewhere else`);
});

test('what goes away with the water is solid no more, in this room alone', () => {
  const a = new World(BAY_WORLD, 4), b = new World(BAY_WORLD, 4);
  const g = BAY_WORLD.groups.find((o) => o.kind === 'gate' && o.a === 4), box = BAY_WORLD.boxes[g.boxes[0]];
  const seen = (w) => w.query(box.c[0] - 0.1, box.c[1] - 0.1, box.c[2] - 0.1, box.c[0] + 0.1, box.c[1] + 0.1, box.c[2] + 0.1, 1);
  const n = seen(a);
  assert.ok(n > 0);
  for (const i of g.boxes) a.setBox(i, false);
  assert.ok(seen(a) < n);
  assert.equal(seen(b), n);
  assert.equal(seen(new World(BAY_WORLD, 4)), n);
});

test('a room\'s map is there at once and twenty people walking cost a tick next to nothing', () => {
  new World(BAY_WORLD, 40);
  let made = Infinity;
  for (let i = 0; i < 5; i++) {
    const t = performance.now();
    new World(BAY_WORLD, 40);
    made = Math.min(made, performance.now() - t);
  }
  const world = new World(BAY_WORLD, 40), mover = new Mover(world), solids = [], ticks = [];
  for (let i = 0; i < 20; i++) {
    const m = new MoveState(), l = BAY_WORLD.loot[i * 11];
    initBody(m, i);
    resetMove(m, N, l.x, l.y + 0.0625, l.z, i * 0.7);
    solids.push(m);
  }
  for (let t = 0; t < 1500; t++) {
    const at = performance.now();
    for (const m of solids) {
      if (t % 90 === 0) m.yaw += 1.9;
      m.moveY = 1;
      setSprint(m, true);
      moveBody(mover, solids, m, N, 1 / 60);
    }
    if (t >= 900) ticks.push(performance.now() - at);
  }
  ticks.sort((p, q) => p - q);
  console.log(`    a room's map: ${made.toFixed(2)} ms; a tick of twenty: ${ticks[300].toFixed(2)} ms, one in a hundred ${ticks[594].toFixed(2)} ms`);
  assert.ok(ticks[300] < 3, `${ticks[300].toFixed(2)} ms a tick`);
});
