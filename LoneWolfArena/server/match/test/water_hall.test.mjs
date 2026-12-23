// COACH SHED under its water (src/core/water.js), with the match server's own world and mover: what stays dry, how far
// it is from everywhere, that both sides have it alike, and how a round ends there.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { MAPS, ticksOf } from '../src/core/rules.js';
import { MODE, PHASE } from '../src/core/codec.js';
import { ROUND } from '../src/core/gen/weapons.js';
import { waterDryAtTheEnd, waterOf } from '../src/core/water.js';
import { CELL, CLIMB, HALL, SHED, Walker, clock, fight, ground, hallMap, pieces, putOn, waysTo } from './water_hall.mjs';

const WATER = waterOf(SHED, ROUND.STAGE2_S);
const m2 = (piece) => piece.length * CELL * CELL;
const MAP = hallMap(), PLACES = ground(MAP);
const DRY = pieces(PLACES, (p) => waterDryAtTheEnd(WATER, p.y));

test('at the final level the middle stays dry, one place of 160 m2, and round it what a jump gets up on', () => {
  assert.ok(m2(DRY[0]) > 150 && m2(DRY[0]) < 175, `${m2(DRY[0])} m2`);
  assert.ok(DRY[0].every((p) => Math.abs(p.x) <= 10 && Math.abs(p.z) <= 6), 'the platform and the two coaches');
  const [x, z, r] = WATER.safe, round = [...PLACES.values()].filter((p) => Math.hypot(p.x - x, p.z - z) < r);
  assert.ok(round.length > 200 && round.every((p) => waterDryAtTheEnd(WATER, p.y)), 'where computer players go it is dry throughout');
  // the tops of the tall boxes that a running jump reaches (from a wheel frame, from the platform), the bins and their steps:
  // each on both sides
  const under = (p) => HALL.find(([, x, y, z, l, h, w]) => Math.abs(p.x - x) < l / 2 && Math.abs(p.z - z) < w / 2 && Math.abs(y + h / 2 - p.y) < 0.01);
  const tops = DRY.slice(1).map(([p]) => under(p)).map(([what, x, y, , , h]) => `${what} ${Math.abs(x)}: ${y + h / 2} m`).sort();
  assert.deepEqual(tops, ['bin 20.4: 2.4 m', 'high 12.4: 2.4 m', 'high 16.4: 2.6 m', 'high 3.8: 2.4 m', 'step 19.2: 1.2 m'].flatMap((t) => [t, t]).sort());
  // without the steps, and with every tall box as high as the highest of the lanes (2.8 m), nothing but the middle
  const high = hallMap((box) => (box[0] === 'step' ? null : box[0] === 'high' && box[2] < 1.4 ? box.with(2, 1.4).with(5, 2.8) : box));
  assert.deepEqual(pieces(ground(high), (p) => waterDryAtTheEnd(WATER, p.y)).map(m2), [m2(DRY[0])]);
});

test('a jump on the spot gets a body up on the platform (1.2 m) and on 1.5 m, never on 1.6 m', () => {
  for (const [height, up] of [[1.2, true], [CLIMB, true], [CLIMB + 0.1, false]]) {
    const box = (c, h) => ({ c, h, ax: [1, 0, 0], ay: [0, 1, 0], az: [0, 0, 1] });
    const walker = new Walker({ boxes: [box([0, -1, 0], [20, 1, 20]), box([0, height / 2, -6], [4, height / 2, 4])], barriers: [], map_rect: [-20, -20, 40, 40] });
    assert.equal(walker.run([[0, 0, 0], [0, height, -4]]) !== null, up, `${height} m`);
  }
});

test('from everywhere on the floor a runner stands dry within 4 s, and from both sides in the same time', () => {
  const { next } = waysTo(PLACES, DRY[0]), walker = new Walker(MAP);
  const starts = [...PLACES.values()].filter((p) => p.y < 0.1 && p.x < 0 && p.i % 4 === 0 && p.j % 4 === 0);
  let most = 0, walks = 0;
  for (const p of starts) {
    const path = [p];
    while (next.has(path.at(-1))) path.push(next.get(path.at(-1)));
    const a = walker.run(path.map((q) => [q.x, q.y, q.z])), b = walker.run(path.map((q) => [-q.x, q.y, -q.z]));
    assert.ok(a !== null && b !== null, `from ${p.x}, ${p.z} the way is open`);
    assert.ok(Math.abs(a - b) <= 1, `from ${p.x}, ${p.z}: ${a} ticks, from the other side ${b}`);
    most = Math.max(most, a);
    walks++;
  }
  assert.ok(walks > 80, `${walks} places`);
  assert.ok(most > ticksOf(3) && most <= ticksOf(4), `at most ${most} ticks`);
});

test('a round there: who waits on a wheel frame in the lane loses to who stands on the platform', () => {
  MAPS[SHED] ??= MAP;
  const m = fight(MODE.SOLO, 1, SHED), [low, high] = m.fighters;
  Object.assign(low.m.body, { x: -6.2, y: 1.01, z: -9.4 });
  Object.assign(high.m.body, { x: 0, y: 1.21, z: 0 });
  putOn(m, ticksOf(96));
  let first = -1;
  while (m.phase === PHASE.FIGHT) {
    m.step(m.tick + 1, () => null);
    if (first < 0 && low.hp < 200) first = clock(m);
  }
  assert.equal(first, ticksOf(96.5), 'nothing happens to him until the water is full');
  assert.ok(low.hp > 100 && low.hp < 130, `${low.hp} HP left at the round's end`);
  assert.equal(high.hp, 200);
  assert.equal(m.lastWinner, high.team);
});
