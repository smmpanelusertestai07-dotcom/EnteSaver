// The water of the big map (core/bay/water.js): the phones' own draw, the order it comes in, what it does to a man. The
// numbers both sides are held to: Unity/Goldens/Match/bay_water.json.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { text } from '../../../Unity/Goldens/Match/bay_water.mjs';
import { BAY_WORLD, CANALS, RIVER } from '../src/core/bay/map.js';
import * as W from '../src/core/bay/water.js';

const read = (p) => readFileSync(new URL(`../../../Unity/Goldens/${p}`, import.meta.url), 'utf8');

test('the draw is the game\'s own random numbers', () => {
  const rows = JSON.parse(read('Core/rng.json')).sequences.filter((s) => (s.call ?? s.kind ?? s.fn) === 'randi');
  assert.ok(rows.length > 3, 'the recorded draws are there');
  for (const s of rows) {
    const u = W.pcg32(BigInt(s.seed)), values = s.values ?? s.value;
    for (const v of values) assert.equal(u(), Number(v), `seed ${s.seed}`);
  }
});

test('the golden is what the server does now', () => assert.equal(read('Match/bay_water.json'), text()));

test('one place after the other goes under, the last ones beside each other, and in the end all of it', () => {
  const lasts = new Set();
  for (let seed = 1; seed <= 300; seed++) {
    const w = new W.BayWater(seed), [a, b, c] = w.order.slice(6), x = (f) => f % 3, z = (f) => Math.floor(f / 3);
    assert.deepEqual([...w.order].sort(), [0, 1, 2, 3, 4, 5, 6, 7, 8]);
    assert.ok((x(a) === x(b) && x(b) === x(c)) || (z(a) === z(b) && z(b) === z(c)), `${w.order}`);
    assert.equal(Math.abs(x(b) - x(c)) + Math.abs(z(b) - z(c)), 1, 'the last two are neighbours');
    lasts.add(c);
    for (let f = 0; f < 9; f++) {
      assert.equal(w.level(f, w.breakAt[f] - 0.01), W.DRY);
      assert.ok(w.level(f, W.LAST_S) > 12, 'nobody stands dry at the end');
      for (let t = 0; t < 600; t += 7) assert.ok(w.level(f, t + 7) >= w.level(f, t));
    }
    for (const [g, o] of BAY_WORLD.groups.entries()) if (o.kind === 'bridge') assert.equal(w.goneAt[g], Math.min(w.breakAt[o.a], w.breakAt[o.b]) + 40);
  }
  assert.equal(lasts.size, 9, 'any of the nine can be the last');
});

test('the river rises by the clock, the canals stand from the start, a break is told 45 seconds before', () => {
  const w = new W.BayWater(5);
  assert.equal(w.level(RIVER, 0), 0.75);
  assert.equal(w.level(CANALS, 0), 5);
  assert.equal(w.level(CANALS, 300), 7.4);
  assert.deepEqual([0, 134.9, 135, 209, 210, 270, 330, 375, 420].map((t) => w.told(t)), [0, 0, 2, 2, 4, 6, 7, 8, 9]);
});

test('what it does to a man: slower from the knee on, HP after three seconds in deep water', () => {
  assert.deepEqual([0.2, 0.5, 1, 2].map(W.wade), [1, 0.85, 0.7, 0.4]);
  let wet = 0, hp = 200;
  for (let i = 0; i < 60 * 20; i++) {
    wet = W.wetAfter(wet, 1.2, 1 / 60);
    hp -= W.costOf(wet) / 60;
  }
  assert.ok(Math.abs(hp - (200 - 25 - 50 - 140)) < 1, `${hp}`);
  for (let i = 0; i < 60 * 5; i++) wet = W.wetAfter(wet, 0, 1 / 60);
  assert.ok(Math.abs(wet - 10) < 0.05, 'out of it the count goes down twice as fast');
});
