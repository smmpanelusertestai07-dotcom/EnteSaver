// THE PRIZES OF A CUP (src/prize.js, design/CUPS.txt HOW IT PAYS): the examples of the rules, and the law
// house + prizes = in over 200,000 drawn cups.
import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { ENTRIES, HOUSE_MAX, SHARES, checkHouse, houseOf, outOf, payTable, prizesOf, sharesOf } from '../src/prize.js';

// n players in the places 1..n; outs: what the first of them have
const line = (n, outs = []) => Array.from({ length: n }, (_, i) => ({ id: `p${i + 1}`, place: i + 1, outs: outs[i] ?? 0 }));
const paid = (r, n) => Array.from({ length: n }, (_, i) => r.prizes.get(`p${i + 1}`));
const sum = (r) => [...r.prizes.values()].reduce((a, b) => a + b, 0);
const holds = (r) => {
  assert.equal(r.house + sum(r), r.in, 'house + prizes = in');
  for (const v of r.prizes.values()) assert.ok(Number.isInteger(v) && v >= 0, 'whole coins, never below zero');
};

test('the shares by the number of players: up to 6, 7 to 12, 13 to 24, 25 and more', () => {
  for (const [n, parts] of [[1, [100]], [2, [100]], [6, [100]], [7, [65, 35]], [12, [65, 35]], [13, [50, 30, 20]], [24, [50, 30, 20]], [25, [40, 25, 15, 12, 8]], [64, [40, 25, 15, 12, 8]]]) {
    assert.deepEqual([...sharesOf(n)], parts, `${n} players`);
  }
  for (const s of SHARES) assert.equal(s.parts.reduce((a, b) => a + b, 0), 100);
});

// [entry, players, house %, in, house, the places]
const TABLES = [
  [10, 2, 10, 20, 2, [18]],
  [10, 6, 10, 60, 6, [54]],
  [10, 8, 10, 80, 8, [47, 25]],
  [10, 12, 10, 120, 12, [71, 37]],
  [10, 24, 10, 240, 24, [109, 64, 43]],
  [80, 8, 10, 640, 64, [375, 201]],
  [20, 12, 10, 240, 24, [141, 75]],
  [50, 16, 10, 800, 80, [360, 216, 144]],
  [10, 25, 10, 250, 25, [91, 56, 33, 27, 18]],
  [10, 12, 0, 120, 0, [78, 42]],
  [0, 12, 10, 0, 0, [0, 0]],
];
for (const [entry, n, house, taken, kept, places] of TABLES) {
  test(`${n} players at ${entry}, ${house} % for the game: ${taken} in, ${kept} kept, ${places.join(', ')}`, () => {
    const r = prizesOf({ entry, house, ranks: line(n) });
    assert.deepEqual([r.in, r.house, r.outs], [taken, kept, 0]);
    assert.deepEqual(paid(r, n), [...places, ...Array(n - places.length).fill(0)]);
    holds(r);
    assert.deepEqual(payTable(entry, n, house), { players: n, in: taken, house: kept, places });
  });
}

test('the table of design/CUPS.txt is what the server pays', () => {
  const rows = [...readFileSync(new URL('../../design/CUPS.txt', import.meta.url), 'utf8').matchAll(/^ {4,}(\d+) {3,}(\d+) {3,}(\d+) {3,}(\d+(?:, \d+)*)$/gm)];
  assert.equal(rows.length, 5);
  for (const [, n, taken, kept, places] of rows) {
    assert.deepEqual(payTable(10, Number(n)), { players: Number(n), in: Number(taken), house: Number(kept), places: places.split(', ').map(Number) }, `${n} players`);
  }
});

// [players, outs in all, coins of all outs, what each of the first gets] at 10 an entry, 10 % for the game, 6 an OUT
const WITH_OUTS = [
  [20, [5, 3, 2, 1, 6], 102, [70, 41, 27, 6, 36]],
  [12, [4, 2, 4], 60, [56, 28, 24]],
  [20, [0, 0, 0, 19], 114, [34, 19, 13, 114]],
  [50, [0, 0, 0, 0, 0, 49], 294, [64, 39, 23, 18, 12, 294]],
  [30, [0, 0, 0, 0, 0, 29], 174, [40, 24, 14, 11, 7, 174]],
];
for (const [n, outs, coins, want] of WITH_OUTS) {
  test(`${n} players, ${outs.reduce((a, b) => a + b, 0)} outs at 6 each: ${want.join(', ')}`, () => {
    const r = prizesOf({ entry: 10, out: 60, ranks: line(n, outs) });
    assert.equal(r.outs, coins);
    assert.deepEqual(paid(r, want.length), want);
    holds(r);
  });
}

test('sides that share a prize are places like any other: 10 pairs and 12 squads', () => {
  // (the engine pays places; 20 players in 10 pairs paid 10 each: 20 a pair. The outs are taken off by the caller)
  assert.deepEqual(payTable(20, 10).places, [117, 63]);
  assert.deepEqual(payTable(40, 12).places, [281, 151]);
});

test('players in one place share what those places bring, the odd rupees go to place 1, one by one', () => {
  const at = (...places) => prizesOf({ entry: 10, ranks: places.map((place, i) => ({ id: `p${i + 1}`, place })) });
  const twelve = (...first) => [...first, ...Array.from({ length: 12 - first.length }, (_, i) => first.length + i + 1)];
  const two = at(...twelve(1, 1));
  assert.deepEqual(paid(two, 3), [54, 54, 0]);
  const second = at(...twelve(1, 2, 2));
  assert.deepEqual(paid(second, 4), [72, 18, 18, 0]);
  const three = at(...twelve(1, 1, 1));
  assert.deepEqual(paid(three, 4), [36, 36, 36, 0]);
  const all = at(...Array(12).fill(1));
  assert.deepEqual(paid(all, 12), Array(12).fill(9));
  const seven = at(...Array(7).fill(1));
  assert.deepEqual(paid(seven, 7), Array(7).fill(9));
  const five = at(1, 1, 1, 1, 1, 6, 7);
  assert.deepEqual(paid(five, 7), [13, 13, 13, 12, 12, 0, 0]);
  for (const r of [two, second, three, all, seven, five]) holds(r);
});

test('a player who was taken out gets nothing, his entry stays in, the others keep the table of all', () => {
  const ranks = [{ id: 'p1', place: 1 }, { id: 'p2', place: 2 }, ...Array.from({ length: 9 }, (_, i) => ({ id: `p${i + 3}`, place: i + 3 })), { id: 'gone', place: 0 }];
  const r = prizesOf({ entry: 10, ranks });
  assert.deepEqual([r.in, r.house, r.prizes.get('p1'), r.prizes.get('p2'), r.prizes.get('gone')], [120, 12, 71, 37, 0]);
  holds(r);
});

test('what is not a cup is refused, and so is more than 30 % for the game', () => {
  assert.ok(checkHouse(0) && checkHouse(HOUSE_MAX) && !checkHouse(HOUSE_MAX + 1) && !checkHouse(-1) && !checkHouse(2.5) && !checkHouse('10'));
  const bad = [
    { entry: 10, house: 31, ranks: line(4) },
    { entry: -1, ranks: line(4) },
    { entry: 2.5, ranks: line(4) },
    { entry: 10, ranks: [] },
    { entry: 10, ranks: null },
    { entry: 10, out: 91, ranks: line(4) },
    { entry: 10, out: -1, ranks: line(4) },
    { entry: 10, out: 60, ranks: line(4, [4]) },
    { entry: 10, out: 60, ranks: line(4, [2, 2]) },
    { entry: 10, ranks: [{ id: 'a', place: 1 }, { id: 'a', place: 2 }] },
    { entry: 10, ranks: [{ id: 'a', place: 2 }] },
    { entry: 10, ranks: [{ id: 'a', place: 1 }, { id: 'b', place: 3 }] },
    { entry: 10, ranks: [{ id: 'a', place: 1 }, { id: 'b', place: 1 }, { id: 'c', place: 2 }] },
    { entry: 10, ranks: [{ id: 'a', place: 0 }, { id: 'b', place: 0 }] },
  ];
  for (const b of bad) assert.throws(() => prizesOf(b), RangeError, JSON.stringify(b));
});

test('200,000 drawn cups: house + prizes = in, a better place never gets less, one table for the same players', () => {
  // a small generator with its own seed, so a failure comes again
  let s = 0x2f6e2b1;
  const draw = (n) => {
    s ^= s << 13;
    s ^= s >>> 17;
    s ^= s << 5;
    return (s >>> 0) % n;
  };
  for (let c = 0; c < 200000; c++) {
    const n = 1 + draw(c % 10 === 0 ? 100 : 26);
    const entry = draw(4) === 0 ? 1 + draw(200) : ENTRIES[draw(ENTRIES.length)];
    const house = draw(HOUSE_MAX + 1);
    const out = draw(3) === 0 ? draw(101 - house) : 0;
    const ranks = [];
    let free = n - 1;
    for (let i = 0; i < n; i++) {
      const place = i > 0 && draw(4) === 0 ? ranks[i - 1].place : i + 1;
      const outs = draw(3) === 0 ? 0 : draw(Math.min(free, 6) + 1);
      free -= outs;
      ranks.push({ id: i, place, outs });
    }
    const r = prizesOf({ entry, house, out, ranks });
    let total = 0;
    for (let i = 0; i < n; i++) {
      const v = r.prizes.get(i);
      const plain = v - (out > 0 ? outOf(entry, out) * ranks[i].outs : 0);
      if (!Number.isInteger(v) || plain < 0) assert.fail(`cup ${c}: player ${i} gets ${v}`);
      if (i > 0) {
        const up = r.prizes.get(i - 1) - (out > 0 ? outOf(entry, out) * ranks[i - 1].outs : 0);
        if (plain > up) assert.fail(`cup ${c}: place ${ranks[i].place} gets ${plain}, above it ${up}`);
        if (ranks[i].place === ranks[i - 1].place && up - plain > (ranks[i].place === 1 ? 1 : 0)) assert.fail(`cup ${c}: one place, ${up} and ${plain}`);
      }
      total += v;
    }
    if (r.house !== houseOf(entry * n, house) || r.house + total !== entry * n || r.in !== entry * n) assert.fail(`cup ${c}: ${r.house} + ${total} of ${entry * n}`);
  }
});
