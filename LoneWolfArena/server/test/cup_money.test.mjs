// EVENINGS OF A CUP WITH AN ENTRY, by script (design/CUPS.txt): 7 and 16 players, 1 against 1 and 4 against 4, knock-out and league, then
// cups of every size, each with its own accidents out of the numbers of its seed: who leaves before the start, does not check in, does not come to the
// door, comes to it alone, goes from the lobby or out of the match, a match of which no report comes, a player taken out, a cup
// called off in the middle. Every call is made twice at the same moment, and after every step both books (tools/check_money.sql
// and check_cups.sql) agree to the coin. What each player has at the end is worked out here once more, by the rule as it is told.
// CUP_EVENINGS=<n>: so many cups of any size (a few by default). EVENING=say prints each.
import assert from 'node:assert/strict';
import { after, before, test } from 'node:test';
import { CUP } from '../src/cups.js';
import { byId, cupWorld } from './cup_kit.mjs';
import { MIN, SEC, T0, clock, give, makeKeys, players, q1, sweep, wallet } from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(34);
});
after(() => clock.restore());

/**
 * The rule as it is told to the players, worked out here on its own: 10 % for the game, rounded down; the rest by the number
 * who began; who shares a place shares what these places bring; whole coins, and what rounding leaves to place 1.
 * places: every player's place (every team's: entry is then what its four paid), the best first -> {house, want: his prize, in the same order}
 */
function told(entry, began, places) {
  const rest = entry * began - Math.floor((entry * began) / 10);
  const parts = began <= 6 ? [100] : began <= 12 ? [65, 35] : began <= 24 ? [50, 30, 20] : [40, 25, 15, 12, 8];
  const want = places.map((place) => {
    const here = places.filter((x) => x === place).length;
    const share = parts.slice(place - 1, place - 1 + here).reduce((a, b) => a + b, 0);
    return Math.floor((rest * share) / 100 / here);
  });
  let left = rest - want.reduce((a, b) => a + b, 0);
  for (let i = 0; left > 0; i = places[i + 1] === 1 ? i + 1 : 0, left--) want[i]++;
  return { house: entry * began - rest, want };
}

/** mulberry32: numbers from 0 to 1, the same ones for the same seed. */
function numbers(seed) {
  let a = seed >>> 0;
  return () => {
    a = (a + 0x6d2b79f5) >>> 0;
    let x = Math.imul(a ^ (a >>> 15), 1 | a);
    x = (x + Math.imul(x ^ (x >>> 7), 61 | x)) ^ x;
    return ((x ^ (x >>> 14)) >>> 0) / 4294967296;
  };
}

/** One cup from its first sign-up to its last coin. n: who signs up; team: how many play on one side; off: it is called off while it runs. */
async function evening(t, { n, kind, entry = 20, seed, most, team = 1, off = false }) {
  clock.set(T0);
  t.after(() => clock.set(T0));
  const rnd = numbers(seed);
  const one = (list) => list[Math.floor(rnd() * list.length)];
  const w = cupWorld();
  w.person = false;
  const all = await players(w.env, n + 1);
  const by = byId(all);
  const seen = { left: 0, late: 0, alone: 0, short: 0, lobby: 0, line: 0, none: 0, out: 0, draw: 0, played: 0 };
  for (const p of all.slice(0, n)) give(w.env, p, Math.floor(rnd() * entry), entry);     // (diamonds pay what the coins do not)
  give(w.env, all[n], entry - 1, 0);
  const had = new Map(all.map((p) => [p.id, wallet(w.env, p)]));
  const start = T0 + 60 * MIN;
  const least = team > 1 ? 2 : 4;
  const cid = w.make({ kind, entry, start, team, least, most: most ?? (kind === 'league' && team === 1 ? 32 : 16) });
  const same = (p) => assert.deepEqual(wallet(w.env, p), had.get(p.id), `${p.name}: every coin back in the purse it came from`);
  /** The same call twice at the same moment: what it does is done once. */
  const twice = async (call) => {
    const r = await Promise.all([call(), call()]);
    w.sound();
    return r;
  };
  const cron = async (ms = MIN) => {
    clock.add(ms);
    await twice(() => sweep(w.env));
  };

  // ---- the sign-up: the entry is taken once; one coin short is no place
  const list = all.slice(0, n);
  const code = new Map();                                               // (four by four: the first makes the team, the others have its code)
  const friends = (p) => list.filter((x, i) => Math.floor(i / team) === Math.floor(list.indexOf(p) / team));
  const join = (p) => w.do(p, cid, 'join', team > 1 && code.get(p) ? { team: code.get(p) } : {});
  for (const p of list) {
    const r = await twice(() => join(p));
    assert.ok(r.some((x) => x.status === 200), JSON.stringify(r));
    assert.equal(wallet(w.env, p).coins, had.get(p.id).coins - entry, 'one entry');
    if (team > 1) for (const x of friends(p)) code.set(x, w.of(cid, p).side);
    clock.add(10);
  }
  assert.deepEqual((await twice(() => w.do(all[n], cid, 'join'))).map((r) => r.err), ['coins', 'coins']);
  const goes = one(list);
  if (n > 5) {
    await twice(() => w.do(goes, cid, 'leave'));
    same(goes);
    seen.left++;
    if (rnd() < 0.5) await twice(() => join(goes));                    // (.. and comes again)
  }
  // ---- the check-in: one does not
  clock.set(start - CUP.CHECK_MS);
  const sleeps = n > 7 ? one(list.filter((p) => p !== goes)) : null;
  for (const p of list) if (p !== sleeps && ['in', 'wait'].includes(w.of(cid, p).st)) await twice(() => w.do(p, cid, 'check'));
  while (Date.now() < start) await cron();
  if (sleeps) {
    friends(sleeps).forEach(same);                                      // (.. and a team that has not its four has everything back)
    seen.late++;
  }
  const began = w.cup(cid).players;
  if (began < least) {
    assert.deepEqual([w.cup(cid).state, w.cup(cid).why], ['off', 'few']);
    all.forEach(same);
    return seen;
  }
  assert.equal(w.cup(cid).state, 'run');

  // ---- the matches of a round side by side, each with the accident its number says; a league's players look for the next one as
  // long as there is one
  const play = async (games) => {
    const round = games.map((g) => {
      const sides = w.sides(g).map((pids) => pids.map((pid) => by.get(pid)));
      const [x, win, lone] = [rnd(), rnd() < 0.5 ? 0 : 1, rnd() < 0.5 ? 0 : 1];
      const miss = team > 1 && rnd() < 0.3 ? one(sides.flat()) : null;  // (one of eight does not come: they play without him)
      return { g, x, win, lone, miss, here: x < 0.06 ? [] : (x < 0.16 ? sides[lone] : sides.flat()).filter((p) => x < 0.16 || p !== miss) };
    });
    const now = (m) => w.games(cid).find((y) => y.gid === m.g.gid);
    const knock = async (list) => {
      for (const m of list) for (const p of m.here) await twice(() => w.door(p, m.g.gid));
    };
    const waits = (m) => now(m).state === 'call' && m.here.length > 0;
    await knock(round);
    const called = Math.max(...round.map((m) => m.g.at));
    for (const at of [called + CUP.LATE_MS - 5 * SEC, called + CUP.LATE_MS, called + CUP.LATE_MS + 4 * SEC]) {
      if (!round.some(waits)) break;
      clock.set(Math.max(Date.now(), at));
      await knock(round.filter(waits));
    }
    clock.add(Math.floor((2 + 5 * rnd()) * MIN));
    for (const m of round) {
      const { g, x, win } = m;
      if (x < 0.16) {                                                   // nobody comes to the door, or one side, and waits
        seen[x < 0.06 ? 'late' : 'alone']++;
        if (now(m).state === 'call') {                                  // (once its three minutes are over)
          clock.set(Math.max(Date.now(), g.at + CUP.LATE_MS));
          await cron(SEC);
        }
        assert.deepEqual([now(m).state, now(m).win, now(m).why], x < 0.06 ? ['done', -1, 'nobody'] : ['done', m.lone, 'late']);
        continue;
      }
      assert.equal(now(m).state, 'play');
      if (m.miss) {
        seen.short++;
        assert.equal((await w.door(m.miss, g.gid)).err, 'late');
      }
      if (x < 0.22) {                                                   // no report ever comes
        seen.none++;
        continue;
      }
      const o = { win };
      if (x < 0.3) {                                                    // one side goes from the lobby: the other one waited
        seen.lobby++;
        Object.assign(o, { win: -1, reason: 2, stayed: [win === 0, win === 1], kills: [0, 0] });
      } else if (x < 0.38) {                                            // .. goes out of the match, or its line is gone
        seen.line++;
        Object.assign(o, { reason: 1, left: [win === 1, win === 0] });
      } else if (x < 0.42) {                                            // nobody has won it
        seen.draw++;
        Object.assign(o, { win: -1, damage: [0, 0], kills: [2, 2] });
      } else seen.played++;
      const r = await twice(() => w.report(g.gid, o));
      assert.deepEqual(r.map((y) => y.status), [200, 200]);
      assert.equal(r.filter((y) => y.applied).length, 1, 'one report of a match counts');
      assert.deepEqual([now(m).state, now(m).win], ['done', x < 0.38 || x >= 0.42 ? win : -1]);
    }
  };
  const stop = off ? Date.now() + (team > 1 ? 1 : 3 + Math.floor(rnd() * 12)) * MIN : Infinity;
  for (let minute = 0; w.cup(cid).state === 'run'; minute++) {
    assert.ok(minute < 400, 'the cup comes to its end');
    if (Date.now() >= stop) {
      const called = await Promise.all([w.owner(cid, 'off'), w.owner(cid, 'off')]);
      w.sound();
      assert.ok(called.includes(true));
      break;
    }
    if (kind === 'league') {
      for (const p of list) if (w.of(cid, p).st === 'in' && rnd() < 0.9) await w.do(p, cid, 'ready');
      w.sound();
    }
    const round = w.games(cid).filter((g) => g.state === 'call');
    if (round.length) await play(round);
    if (minute === 3 && rnd() < 0.5) {                                  // the owner takes one out: his entry stays in
      const p = one(list.filter((y) => w.of(cid, y).st === 'in'));
      if (await w.owner(cid, 'out', p.id)) seen.out++;
      w.sound();
    }
    await cron();
  }

  // ---- the end
  const cup = w.cup(cid);
  if (cup.state === 'off') {
    all.forEach(same);
    assert.deepEqual(w.book(cid), { in: w.book(cid).in, back: w.book(cid).in });
    return { ...seen, end: `off ${cup.why}` };
  }
  assert.equal(cup.state, 'done');
  for (const p of list) if (w.of(cid, p).held) assert.equal(wallet(w.env, p).coins, had.get(p.id).coins - entry, 'nobody is paid before the yes');
  const units = new Map();                                              // (who plays: a player, or a team with its four)
  for (const p of w.players(cid).filter((x) => x.place > 0)) units.set(p.side || p.pid, [...(units.get(p.side || p.pid) ?? []), p]);
  const sum4 = (u) => u.reduce((n, p) => n + p.prize, 0);
  const ranks = [...units.values()].sort((a, b) => a[0].place - b[0].place || sum4(b) - sum4(a));
  for (const u of ranks) {
    assert.deepEqual([u.length, new Set(u.map((p) => p.place)).size], [team, 1]);
    assert.ok(Math.max(...u.map((p) => p.prize)) - Math.min(...u.map((p) => p.prize)) <= 1, 'in equal parts, but for the odd rupees');
  }
  const { house, want } = told(entry * team, began, ranks.map((u) => u[0].place));
  assert.deepEqual(ranks.map(sum4), want, `the prizes of ${began}: places ${ranks.map((u) => u[0].place)}`);
  assert.equal(want.reduce((a, b) => a + b, 0), entry * team * began - house);
  const rev = w.cup(cid).rev;
  const yes = await Promise.all([w.owner(cid, 'pay', rev), w.owner(cid, 'pay', rev)]);
  assert.deepEqual(yes.filter(Boolean).length, 1, 'two persons press at the same moment: one yes');
  await Promise.all([w.tick(cid), w.tick(cid), sweep(w.env)]);
  w.sound();
  assert.equal(w.cup(cid).state, 'paid');
  let sum = 0;
  for (const p of all) {
    const r = w.of(cid, p);
    const [a, b] = [had.get(p.id), wallet(w.env, p)];
    const inIt = r && ['in', 'out'].includes(r.st) && r.seed > 0;
    assert.equal(b.coins, a.coins - (inIt ? entry : 0) + (r?.prize ?? 0), p.name);
    sum += b.coins - a.coins;
  }
  assert.equal(sum, -house, 'all of them together have what the game keeps less, and not a coin more or less');
  const was = w.dump();
  await cron(3 * MIN);
  assert.equal(await w.owner(cid, 'pay', w.cup(cid).rev), false);
  assert.equal(w.dump(), was, 'over: nothing moves any more');
  return { ...seen, end: `paid ${ranks.slice(0, 5).map(sum4)} of ${began}` };
}
const say = (what, o) => process.env.EVENING === 'say' && console.log(what, JSON.stringify(o));

for (const kind of ['knockout', 'league']) {
  for (const n of [16, 7]) {
    test(`an evening with an entry: ${n} players, ${kind}, and one that is called off in the middle`, async (t) => {
      say(`${kind} ${n}`, await evening(t, { n, kind, seed: n * 31 + kind.length }));
      say(`${kind} ${n} off`, await evening(t, { n, kind, seed: n * 57 + kind.length, off: true }));
    });
  }
}

for (const kind of ['knockout', 'league']) {
  test(`an evening with an entry, 4 against 4: 16 players are four teams, ${kind}, and one that is called off in the middle`, async (t) => {
    say(`${kind} 4v4`, await evening(t, { n: 16, kind, team: 4, seed: 5 + kind.length }));
    say(`${kind} 4v4 off`, await evening(t, { n: 16, kind, team: 4, seed: 41 + kind.length, off: true }));
  });
}

test('an evening with an entry, 4 against 4: 7 players are one team and three who wait: too few, and everybody has everything back', async (t) => {
  const seen = await evening(t, { n: 7, kind: 'knockout', team: 4, seed: 3 });
  assert.equal(seen.left, 1);
});

test('cups of any size, each with its own accidents: every coin is where the rule says', async (t) => {
  const want = Number(process.env.CUP_EVENINGS) || 4;
  for (let i = 1; i <= want; i++) {
    const rnd = numbers(i * 7919);
    const kind = rnd() < 0.5 ? 'knockout' : 'league';
    const team = i % 2 ? 1 : 4;
    const n = (team === 1 ? 4 : 8) + Math.floor(rnd() * (kind === 'league' || team > 1 ? 26 : 13));
    const entry = [10, 20, 50][Math.floor(rnd() * 3)];
    say(`${i}: ${kind} ${team}v${team} ${n} x ${entry}`, await evening(t, { n, kind, entry, team, seed: i, off: rnd() < 0.2 }));
  }
});
