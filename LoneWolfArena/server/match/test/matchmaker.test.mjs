// The matchmaker (src/core/matchmaker.js, design MATCHMAKING): wa-api's asks checked, the quick
// buckets (full sets, oldest first, groups as one team, who stopped asking dropped, trust kept
// apart), BR (up to 100, or whoever waits after 60 s), custom room codes, paid rooms (the same
// seats on every ask, made once), seats kept and given up, and the caps; who may meet whom (block
// lists always, friends-only lists as wa-api sends them).
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { MM, Matchmaker, askOf, mayMeet, modeOfSides } from '../src/core/matchmaker.js';
import { MODE, PROTO } from '../src/core/codec.js';
import { NUMBERS_V } from '../src/core/gen/weapons.js';

const T0 = 1_000_000;
const acc = (i) => i.toString(16).padStart(32, '0');

function fakeHost() {
  const h = { t: T0, rooms: 0, codes: [], made: [] };
  h.now = () => h.t;
  h.roomId = (prefix) => `${prefix}${++h.rooms}`;
  h.code = () => h.codes.shift() ?? String(100000 + h.made.length + h.rooms * 7 + h.codes.length);
  h.make = (c) => h.made.push(c);
  return h;
}

function setup() {
  const host = fakeHost();
  const mm = new Matchmaker(host);
  // one account's ask, through askOf as the hosts do it (i: the account's number)
  const ask = (i, extra = {}) => {
    const a = askOf({ account: acc(i), name: `p${i}`, outfit: 'o1', q: `q${i}`, mode: MODE.SOLO, proto: PROTO, numbers: NUMBERS_V, ...extra });
    assert.ok(a, `ask ${i} is well formed`);
    return mm.ask(a);
  };
  return { host, mm, ask };
}

const seatOf = (r) => ({ room: r.room, slot: r.slot, team: r.team, mode: r.mode });

test('askOf: every field checked, unknown ones dropped', () => {
  const good = { account: acc(1), q: 'abc', mode: 1, proto: PROTO, numbers: NUMBERS_V };
  const a = askOf({ ...good, extra: 'x', name: 'n'.repeat(100) });
  assert.equal(a.account, acc(1));
  assert.equal(a.name.length, 64);
  assert.equal('extra' in a, false);
  assert.equal(a.low, false);
  assert.equal(askOf({ ...good, low: 'yes' }).low, false, 'only true is low');
  assert.equal(askOf({ ...good, low: true }).low, true);
  for (const bad of [
    null, [], 'x', { ...good, account: 'ABC' }, { ...good, account: acc(1).toUpperCase().replace(/0/g, 'F') },
    { ...good, q: '' }, { ...good, q: 'a b' }, { ...good, q: 'x'.repeat(65) }, { ...good, mode: 1.5 }, { ...good, mode: -1 },
    { ...good, proto: '1' }, { ...good, numbers: 70000 }, { ...good, group: acc(2) }, { ...good, group: [acc(1), 'x'] },
    { ...good, group: [1, 2, 3, 4, 5].map(acc) }, { ...good, code: 12345 }, { ...good, code: '12345' }, { ...good, code: 'old' },
    { ...good, team: 2 }, { ...good, team: '0' }, { ...good, rules: [] }, { ...good, rules: 'x' },
    { ...good, rules: Object.fromEntries([...Array(33).keys()].map((k) => [`k${k}`, 1])) },
    { ...good, paid: { room: 'x-1', roster: [] } },
    { ...good, paid: { room: 't-42', roster: [{ account: acc(1), team: 0 }, { account: acc(2), team: 1 }] } },
    { ...good, paid: { room: 't-0000000000000001', roster: [{ account: acc(1), team: 0 }, { account: acc(2), team: 1 }] } },
    { ...good, paid: { room: 't-0000000000000001-00000000000000a', roster: [{ account: acc(1), team: 0 }, { account: acc(2), team: 1 }] } },
    { ...good, paid: { room: 't-0000000000000001-00000000000000aa', roster: [{ account: acc(1), team: 0 }] } },
    { ...good, paid: { room: 't-0000000000000001-00000000000000aa', roster: [{ account: acc(1), team: 0 }, { account: acc(1), team: 1 }] } },
    { ...good, paid: { room: 't-0000000000000001-00000000000000aa', roster: [{ account: acc(1), team: 0 }, { account: acc(2), team: 2 }] } },
    { ...good, paid: { room: 't-0000000000000001-00000000000000aa', roster: [...Array(9).keys()].map((k) => ({ account: acc(k + 1), team: k & 1 })) } },
  ]) assert.equal(askOf(bad), null, JSON.stringify(bad)?.slice(0, 80));
  assert.deepEqual(askOf({ account: acc(3), leave: true }).leave, true, 'leave needs the account only');
  assert.equal(askOf({ ...good, code: '012345' }).code, '012345');
  assert.equal(askOf({ ...good, code: 'new' }).code, 'new');
  const p = askOf({ ...good, paid: { room: 't-000000000000002a-00000000000000aa', roster: [{ account: acc(1), team: 0, x: 1 }, { account: acc(2), team: 1 }] } });
  assert.deepEqual(p.paid, { room: 't-000000000000002a-00000000000000aa', roster: [{ account: acc(1), team: 0 }, { account: acc(2), team: 1 }], rules: null });
  const roster2 = [{ account: acc(1), team: 0 }, { account: acc(2), team: 1 }];
  assert.deepEqual(askOf({ ...good, paid: { room: 't-000000000000002a-00000000000000aa', roster: roster2, rules: { rounds: 3 } } }).paid.rules, { rounds: 3 });
  assert.equal(askOf({ ...good, paid: { room: 't-000000000000002a-00000000000000aa', roster: roster2, rules: 'x' } }), null);
});

test('another protocol or other numbers get "version" and wait nowhere', () => {
  const { mm, ask } = setup();
  assert.deepEqual(ask(1, { proto: PROTO + 1 }), { ok: false, err: 'version' });
  assert.deepEqual(ask(1, { numbers: NUMBERS_V - 1 }), { ok: false, err: 'version' });
  assert.deepEqual(mm.stats().waiting, {});
});

test('1 v 1: two players make a room; the first gets the same seat on its next ask', () => {
  const { host, mm, ask } = setup();
  const w = ask(1);
  assert.deepEqual(w, { ok: true, wait: true, retry_ms: MM.POLL_MS, waiting: 1 });
  host.t += 1500;
  const b = ask(2);
  assert.equal(b.ok, true);
  assert.equal(b.wait, undefined);
  assert.deepEqual(mm.stats().waiting, {}, 'the bucket is gone with its last player');
  host.t += 1500;
  const a = ask(1);
  assert.equal(a.room, b.room);
  assert.equal(a.room, 'q-1');
  assert.deepEqual([a.slot, a.team, b.slot, b.team], [0, 0, 1, 1], 'the older player takes slot 0');
  assert.equal(a.mode, MODE.SOLO);
  assert.equal(host.made.length, 1);
  assert.deepEqual(host.made[0], {
    id: 'q-1', mode: MODE.SOLO, map: 1, teams: 2, maxPlayers: 2, numbers: NUMBERS_V, rules: null,
    players: [{ slot: 0, team: 0, account: acc(1) }, { slot: 1, team: 1, account: acc(2) }],
  });
  assert.deepEqual(seatOf(ask(2)), seatOf(b), 'asked again: the same seat');
  assert.equal(host.made.length, 1);
  assert.deepEqual(mm.stats(), { waiting: {}, codes: 0, seats: 2 });
});

test('1 v 1: each seat of a quick match names the other player (vs), the same on every ask; a custom room\'s names nobody', () => {
  const { host, ask } = setup();
  assert.equal('vs' in ask(1), false, 'nobody is found yet');
  const b = ask(2);
  assert.equal(b.vs, 'p1');
  assert.equal('with' in b, false, 'alone on its side');
  assert.equal(ask(1).vs, 'p2');
  assert.equal(ask(1).vs, 'p2', 'asked again: the same');
  assert.deepEqual(host.made[0].players.map((p) => Object.keys(p).sort()), [['account', 'slot', 'team'], ['account', 'slot', 'team']], 'the room is not told');
  ask(3, { name: '' });
  const d = ask(4);
  assert.equal(typeof d.room, 'string');
  assert.equal('vs' in d, false, 'a player without a name');
  const code = ask(21, { code: 'new' }).code;
  ask(22, { code, team: 1 });
  const custom = ask(21, { code, start: true });
  assert.equal(typeof custom.room, 'string');
  assert.equal('vs' in custom, false, 'a custom room: its players know each other');
  assert.equal('with' in custom, false);
});

test('DUO and SQUAD: each seat of a quick match names a teammate (with) and an opponent (vs), the last of each side by slot', () => {
  const { host, ask } = setup();
  const names = (mode, players, extra = () => ({})) => players.map((i) => { const s = ask(i, { mode, ...extra(i) }); return [s.slot, s.with, s.vs]; });
  const duo = [11, 12, 13, 14];
  for (const i of duo.slice(0, 3)) assert.deepEqual(Object.keys(ask(i, { mode: MODE.DUO })).sort(), ['ok', 'retry_ms', 'wait', 'waiting'], 'nobody is found yet');
  ask(14, { mode: MODE.DUO });
  const seen = names(MODE.DUO, duo);
  assert.deepEqual(seen, [[0, 'p12', 'p14'], [2, 'p11', 'p14'], [1, 'p14', 'p12'], [3, 'p13', 'p12']]);
  assert.deepEqual(names(MODE.DUO, duo), seen, 'asked again: the same');
  assert.deepEqual(host.made[0].players.map((p) => Object.keys(p).sort()), duo.map(() => ['account', 'slot', 'team']), 'the room is not told');
  // (the last with a name: 24 and 28 have none; a group of two in a full side)
  const squad = [21, 22, 23, 24, 25, 26, 27, 28];
  const as = (i) => ({ ...(i % 4 === 0 ? { name: '' } : {}), ...(i > 26 ? { group: [acc(27), acc(28)] } : {}) });
  names(MODE.SQUAD, squad, as);
  assert.deepEqual(names(MODE.SQUAD, squad, as), [[0, 'p23', 'p27'], [2, 'p23', 'p27'], [4, 'p22', 'p27'], [6, 'p23', 'p27'],
    [1, 'p27', 'p23'], [3, 'p27', 'p23'], [5, 'p26', 'p23'], [7, 'p27', 'p23']]);
  // nobody else on its side has a name: no word at all
  const quiet = [31, 32, 33, 34];
  const only = (i) => (i === 31 ? {} : { name: '' });
  names(MODE.DUO, quiet, only);
  const last = quiet.map((i) => ask(i, { mode: MODE.DUO, ...only(i) }));
  assert.deepEqual(last.map((s) => ['with' in s, 'vs' in s]), [[false, false], [true, false], [false, true], [false, true]]);
});

test('DUO: groups play as one team, the oldest first (even a group complete only now)', () => {
  const { host, ask } = setup();
  const g = [acc(1), acc(2)];
  const duo = (i, extra = {}) => ask(i, { mode: MODE.DUO, ...extra });
  assert.equal(duo(1, { group: g }).wait, true);         // t 0: half of a group
  host.t += 1000;
  assert.equal(duo(3).wait, true);                       // t 1
  host.t += 1000;
  assert.equal(duo(4).wait, true);                       // t 2: 3 and 4 fill one side only
  host.t += 1000;
  assert.equal(duo(5).wait, true);                       // t 3: 5 on the other side, still short
  host.t += 1000;
  const a2 = duo(2, { group: [acc(2), acc(1)] });        // t 4: the group complete (its order is not the point)
  assert.equal(a2.room, 'q-1');
  const a1 = duo(1, { group: g });
  const a3 = duo(3);
  const a4 = duo(4);
  assert.equal(a1.team, a2.team, 'the group is one team');
  assert.equal(a3.team, a4.team);
  assert.notEqual(a1.team, a3.team);
  assert.equal(a1.mode, MODE.DUO);
  assert.equal(duo(5).wait, true, 'the newest waits on');
  assert.equal(host.made.length, 1);
  assert.equal(host.made[0].maxPlayers, 4);
  assert.deepEqual(host.made[0].players.map((p) => p.slot), [0, 1, 2, 3]);
});

// the groups of these sizes ask in this order, again and again for `rounds` polls: the setup, and each group's accounts
function queue(mode, sizes, rounds = 3, extra = () => ({})) {
  const s = setup();
  let next = 1;
  const groups = sizes.map((n) => Array.from({ length: n }, () => next++));
  for (let r = 0; r < rounds; r++) {
    groups.forEach((g, k) => {
      for (const i of g) s.ask(i, { mode, group: g.length > 1 ? g.map(acc) : null, ...extra(i, k) });
      s.host.t += 10;
    });
    s.host.t += MM.POLL_MS;
  }
  return { ...s, groups };
}

/** The sizes of each side's groups of a room, every group found whole on one side. */
function sidesOf(room, groups) {
  assert.equal(room.maxPlayers, room.players.length);
  const team = new Map(room.players.map((p) => [p.account, p.team]));
  const sides = [[], []];
  for (const g of groups) {
    const on = new Set(g.map((i) => team.get(acc(i))));
    assert.equal(on.size, 1, 'a group stays whole');
    const [t] = on;
    if (t !== undefined) sides[t].push(g.length);
  }
  return sides;
}

test('DUO / SQUAD: whoever waits longest never holds up two full sides behind him', () => {
  for (const [mode, sizes, want] of [
    [MODE.DUO, [1, 2, 2], [[2], [2]]],
    [MODE.DUO, [1, 2, 2, 2, 2], [[2], [2]]],
    [MODE.SQUAD, [1, 4, 4], [[4], [4]]],
    [MODE.SQUAD, [2, 4, 4], [[4], [4]]],
    [MODE.SQUAD, [1, 1, 4, 4], [[4], [4]]],
    [MODE.SQUAD, [1, 1, 3, 3], [[1, 3], [1, 3]]],
    [MODE.SQUAD, [1, 2, 3, 2], [[1, 3], [2, 2]]],
    [MODE.SQUAD, [...Array(30).fill(3), 4, 4], [[4], [4]]],
    [MODE.SQUAD, [2, ...Array(10).fill(3), 2, 2, ...Array(10).fill(3), 2], [[2, 2], [2, 2]]],
  ]) {
    const { host, groups } = queue(mode, sizes);
    assert.ok(host.made.length > 0, `${sizes}: a room`);
    assert.deepEqual(sidesOf(host.made[0], groups), want, `${sizes}`);
  }
  assert.equal(queue(MODE.DUO, [1, 2, 2, 2, 2]).host.made.length, 2, 'all four pairs play');
  assert.equal(queue(MODE.SQUAD, [3, 3, 2]).host.made.length, 0, 'eight that make no two sides');
  // a block still counts: the first four never meet the second, the third they may
  const b = queue(MODE.SQUAD, [1, 4, 4, 4], 3, (i) => (i === 2 ? { blocked: [acc(6)] } : {}));
  assert.equal(b.host.made.length, 1);
  assert.deepEqual(b.host.made[0].players.map((p) => p.account).sort(), [2, 3, 4, 5, 10, 11, 12, 13].map(acc).sort());
});

test('DUO / SQUAD: whenever the waiting groups hold two full sides, a room is made', () => {
  const holds = (sizes, size) => {                          // (every way to put them, on one side, the other, or none)
    let at = new Set(['0,0']);
    for (const n of sizes) {
      const to = new Set(at);
      for (const k of at) {
        const [x, y] = k.split(',').map(Number);
        if (x + n <= size) to.add(`${x + n},${y}`);
        if (y + n <= size) to.add(`${x},${y + n}`);
      }
      at = to;
    }
    return at.has(`${size},${size}`);
  };
  let seen = 0;
  const all = (mode, size, sizes, left) => {
    if (sizes.length) {
      const { host } = queue(mode, sizes, 2);
      assert.equal(host.made.length > 0, holds(sizes, size), `${sizes}`);
      seen++;
    }
    if (left > 0) for (let n = 1; n <= size; n++) all(mode, size, [...sizes, n], left - 1);
  };
  all(MODE.DUO, 2, [], 7);
  all(MODE.SQUAD, 4, [], 5);
  assert.equal(seen, 254 + 1364);
});

test('groups: a member must be in its own list, the list must fit a side, the lists must agree', () => {
  const { host, ask } = setup();
  assert.deepEqual(ask(1, { mode: MODE.DUO, group: [acc(2), acc(3)] }), { ok: false, err: 'group' });
  assert.deepEqual(ask(1, { mode: MODE.SOLO, group: [acc(1), acc(2)] }), { ok: false, err: 'group' });
  assert.deepEqual(ask(1, { mode: MODE.DUO, group: [acc(1), acc(2), acc(3)] }), { ok: false, err: 'group' });
  assert.equal(ask(1, { mode: MODE.SQUAD, group: [acc(1), acc(2), acc(3)] }).wait, true);
  // lists that do not agree never play together
  assert.equal(ask(4, { mode: MODE.DUO, group: [acc(4), acc(5)] }).wait, true);
  assert.equal(ask(5, { mode: MODE.DUO, group: [acc(5), acc(6)] }).wait, true);
  assert.equal(ask(6, { mode: MODE.DUO }).wait, true);
  assert.equal(ask(7, { mode: MODE.DUO }).wait, true);
  assert.equal(host.made.length, 0);
  assert.equal(ask(8, { mode: MODE.DUO }).wait, true, '6, 7, 8 are three: a side and a half');
  assert.equal(ask(9, { mode: MODE.DUO }).room, 'q-1');
  assert.deepEqual(host.made[0].players.map((p) => p.account).sort(), [6, 7, 8, 9].map(acc));
});

test('a player who stopped asking is dropped after 10 s (and not before)', () => {
  for (const [gap, made] of [[MM.STALE_MS - 1, true], [MM.STALE_MS, false]]) {
    const { host, mm, ask } = setup();
    ask(1);
    host.t += gap;
    const b = ask(2);
    assert.equal(!!b.room, made, `gap ${gap}`);
    if (!made) assert.deepEqual(mm.stats().waiting, { '1:n': 1 }, 'the stale one is gone');
  }
  // the same edge between two upkeep passes (they run at most once a second)
  const { host, ask } = setup();
  ask(1);
  host.t = T0 + MM.STALE_MS - 500;
  ask(9, { mode: MODE.DUO });                            // an upkeep pass: 1 is still fresh
  host.t = T0 + MM.STALE_MS;
  assert.equal(ask(2).wait, true, 'not matched with one 10 s silent');
});

test('a group has waited since its first member asked (whatever the order its members ask in)', () => {
  const { host, ask } = setup();
  const g = [acc(1), acc(2)];
  const br = (i, extra = {}) => ask(i, { mode: MODE.BR, ...extra });
  br(2, { group: g, q: 'x' });                           // T0: 2 asks first...
  host.t = T0 + 1000;
  br(1, { group: g });                                   // ...1 at 1 s...
  host.t = T0 + 2000;
  br(2, { group: g, q: 'y' });                           // ...and 2 starts a new search at 2 s
  for (let t = 5000; t < 61000; t += 8000) {
    host.t = T0 + t;
    br(1, { group: g });
    br(2, { group: g, q: 'y' });
    br(3);
  }
  host.t = T0 + 61000;
  br(1, { group: g });
  br(2, { group: g, q: 'y' });
  assert.equal(br(3).mode, MODE.BR, 'the group has waited 60 s (since 1 asked)');
  assert.equal(host.made[0].teams, 2);
});

test('a seat is kept 45 min for the same q; another q gives it up and searches again', () => {
  const { host, ask } = setup();
  ask(1);
  const b = ask(2);
  host.t += MM.KEEP_MS - 1;
  assert.deepEqual(seatOf(ask(2)), seatOf(b));
  host.t += 1;
  assert.equal(ask(2).wait, true, 'after 45 min: a new search');
  const { host: h2, ask: ask2 } = setup();
  ask2(1);
  const s = ask2(2);
  assert.equal(s.room, 'q-1');
  h2.t += 1000;
  assert.equal(ask2(2, { q: 'other' }).wait, true, 'a new q: a new search');
  assert.equal(ask2(2, { q: 'q2' }).wait, true, 'the old q does not bring the seat back');
});

test('the low-trust pool is apart', () => {
  const { host, ask } = setup();
  assert.equal(ask(1, { low: true }).wait, true);
  assert.equal(ask(2).wait, true);
  const c = ask(3, { low: true });
  assert.equal(c.room, 'q-1');
  assert.deepEqual(host.made[0].players.map((p) => p.account), [acc(1), acc(3)]);
  assert.equal(ask(2).wait, true);
});

test('another mode is another bucket; a phone moving buckets waits in the new one only', () => {
  const { mm, ask } = setup();
  ask(1, { mode: MODE.DUO });
  ask(1, { mode: MODE.SQUAD });
  assert.deepEqual(mm.stats().waiting, { '3:n': 1 });
  assert.deepEqual(ask(1, { mode: 9 }), { ok: false, err: 'bad' });
});

test('BR: 100 players make a room at once; every group is one team', () => {
  const { host, ask } = setup();
  const br = (i, extra = {}) => ask(i, { mode: MODE.BR, ...extra });
  const g = [acc(1), acc(2), acc(3), acc(4)];
  for (const i of [1, 2, 3, 4]) assert.equal(br(i, { group: g }).wait, true);
  for (let i = 5; i < 100; i++) assert.equal(br(i).wait, true);
  const last = br(100);
  assert.equal(last.mode, MODE.BR);
  assert.equal(host.made.length, 1);
  const c = host.made[0];
  assert.equal(c.maxPlayers, 100);
  assert.equal(c.teams, 97, 'the group of 4 and 96 alone');
  assert.equal(new Set(c.players.filter((p) => g.includes(p.account)).map((p) => p.team)).size, 1);
  assert.deepEqual(c.players.map((p) => p.slot), [...Array(100).keys()]);
  assert.equal(c.players[0].account, acc(1), 'the oldest first');
});

test('BR: fewer than 100 start once the first waited 60 s (two sides at least); a group never overfills', () => {
  const alone = setup();
  for (let t = 0; t <= MM.BR_WAIT_MS + 9000; t += 9000) {
    alone.host.t = T0 + t;
    assert.equal(alone.ask(1, { mode: MODE.BR }).wait, true, `alone at ${t} ms: waits on`);
  }
  const h2 = setup();
  for (let t = 0; t < MM.BR_WAIT_MS; t += 9000) {         // the first keeps asking
    h2.host.t = T0 + t;
    h2.ask(1, { mode: MODE.BR });
  }
  h2.host.t = T0 + MM.BR_WAIT_MS - 1;
  h2.ask(1, { mode: MODE.BR });
  assert.equal(h2.ask(2, { mode: MODE.BR }).wait, true, '59.999 s');
  h2.host.t = T0 + MM.BR_WAIT_MS;
  const r = h2.ask(3, { mode: MODE.BR });
  assert.equal(r.mode, MODE.BR);
  assert.equal(h2.host.made[0].maxPlayers, 3);
  assert.equal(h2.host.made[0].teams, 3);
  // 98 alone, then a group of 4 (too many), then 2 more: 100 without the group
  const h3 = setup();
  for (let i = 1; i <= 98; i++) h3.ask(i, { mode: MODE.BR });
  const g = [201, 202, 203, 204].map(acc);
  for (const i of [201, 202, 203, 204]) assert.equal(h3.ask(i, { mode: MODE.BR, group: g }).wait, true);
  assert.equal(h3.host.made.length, 0);
  h3.ask(99, { mode: MODE.BR });
  h3.ask(100, { mode: MODE.BR });
  assert.equal(h3.host.made.length, 1);
  assert.equal(h3.host.made[0].maxPlayers, 100);
  assert.equal(h3.host.made[0].players.some((p) => g.includes(p.account)), false);
  assert.equal(h3.ask(201, { mode: MODE.BR, group: g }).wait, true);
});

test('waiting is capped (all buckets together)', () => {
  const keep = MM.WAITING;
  MM.WAITING = 3;
  try {
    const { ask } = setup();
    ask(1, { mode: MODE.DUO });
    ask(2, { mode: MODE.SQUAD });
    ask(3, { mode: MODE.BR });
    assert.deepEqual(ask(4, { mode: MODE.DUO }), { ok: false, err: 'full' });
    assert.equal(ask(1, { mode: MODE.DUO }).wait, true, 'one already waiting asks on');
  } finally {
    MM.WAITING = keep;
  }
});

test('custom room: made, joined, teams, started by its owner; the code gone after', () => {
  const { host, ask } = setup();
  host.codes.push('123456');
  const o = ask(1, { code: 'new', rules: { rounds: 5 } });
  assert.deepEqual(o, { ok: true, wait: true, retry_ms: MM.POLL_MS, code: '123456', owner: true, members: [{ name: 'p1', team: 0, owner: true }] });
  host.t += 100;
  const b = ask(2, { code: '123456' });
  assert.equal(b.owner, false);
  assert.deepEqual(b.members.map((m) => m.team), [0, 1], 'joins the smaller side');
  host.t += 100;
  ask(3, { code: '123456', team: 0 });
  assert.deepEqual(ask(4, { code: '654321' }), { ok: false, err: 'code' });
  assert.deepEqual(ask(2, { code: '123456', start: true }), { ok: false, err: 'owner' });
  const s = ask(1, { code: '123456', start: true });
  assert.equal(s.room, 'c-1');
  assert.equal(s.mode, MODE.DUO, '2 v 1 plays as DUO');
  const c = host.made[0];
  assert.deepEqual(c.rules, { rounds: 5 });
  assert.deepEqual(c.players.map((p) => [p.slot, p.team, p.account]), [[0, 0, acc(1)], [1, 1, acc(2)], [2, 0, acc(3)]]);
  assert.deepEqual(seatOf(ask(2, { code: '123456' })), { room: 'c-1', slot: 1, team: 1, mode: MODE.DUO });
  assert.deepEqual(ask(5, { code: '123456' }), { ok: false, err: 'code' }, 'the code is gone');
});

test('custom room: a side holds 4, a member may switch sides, a start needs both sides', () => {
  const { host, ask } = setup();
  host.codes.push('111111', '111111', '222222');   // a code in use is never given twice
  ask(1, { code: 'new' });
  assert.deepEqual(ask(1, { code: '111111', start: true }), { ok: false, err: 'sides' });
  for (const i of [2, 3, 4]) ask(i, { code: '111111', team: 0 });
  assert.deepEqual(ask(5, { code: '111111', team: 0 }), { ok: false, err: 'full' });
  assert.equal(ask(5, { code: '111111' }).members.at(-1).team, 1);
  const sw = ask(4, { code: '111111', team: 1 });
  assert.deepEqual(sw.members.map((m) => m.team), [0, 0, 0, 1, 1]);
  assert.deepEqual(ask(5, { code: '111111', team: 0 }).members.map((m) => m.team), [0, 0, 0, 1, 0], 'room on side 0 again');
  const other = ask(9, { code: 'new' });
  assert.equal(other.code, '222222');
});

test('custom room: expires after 30 min, with its owner gone, and a member who stopped asking is dropped', () => {
  {
    const { host, ask } = setup();
    host.codes.push('333333');
    ask(1, { code: 'new' });
    for (let t = 9000; t < MM.CODE_MS; t += 9000) {
      host.t = T0 + t;
      assert.equal(ask(1, { code: '333333' }).code, '333333');
    }
    host.t = T0 + MM.CODE_MS;
    assert.deepEqual(ask(1, { code: '333333' }), { ok: false, err: 'code' });
  }
  {
    const { host, ask } = setup();
    host.codes.push('444444');
    ask(1, { code: 'new' });
    ask(2, { code: '444444' });
    host.t += MM.STALE_MS;
    assert.deepEqual(ask(2, { code: '444444' }), { ok: false, err: 'code' }, 'the owner stopped asking');
  }
  {
    const { host, ask } = setup();
    host.codes.push('555555');
    ask(1, { code: 'new' });
    ask(2, { code: '555555' });
    host.t += MM.STALE_MS - 1;
    ask(1, { code: '555555' });
    host.t += 1;
    assert.deepEqual(ask(1, { code: '555555' }).members.length, 1, 'the member who stopped asking is out');
  }
  {
    const { host, mm, ask } = setup();
    host.codes.push('666666');
    ask(1, { code: 'new' });
    ask(2, { code: '666666' });
    assert.equal(ask(1).wait, true, 'the owner went to quick match');
    assert.equal(mm.stats().codes, 0, 'its code went with it');
    assert.deepEqual(ask(2, { code: '666666' }), { ok: false, err: 'code' });
    host.codes.push('777777');
    ask(3, { code: 'new' });
    ask(4, { code: '777777' });
    assert.equal(ask(4, { mode: MODE.DUO }).wait, true, 'a member went to quick match');
    assert.equal(ask(3, { code: '777777' }).members.length, 1);
  }
});

test('custom codes are capped', () => {
  const keep = MM.CODES;
  MM.CODES = 2;
  try {
    const { host, ask } = setup();
    host.codes.push('100001', '100002', '100003');
    ask(1, { code: 'new' });
    ask(2, { code: 'new' });
    assert.deepEqual(ask(3, { code: 'new' }), { ok: false, err: 'full' });
  } finally {
    MM.CODES = keep;
  }
});

test('paid room: the seats follow the roster, the same on every ask; made once', () => {
  const { host, ask } = setup();
  const roster = [{ account: acc(9), team: 0 }, { account: acc(3), team: 1 }, { account: acc(5), team: 0 }, { account: acc(7), team: 1 }];
  const paid = { room: 't-000000000000004d-00000000000000aa', roster };
  const r9 = ask(9, { paid, mode: MODE.DUO });
  assert.deepEqual(r9, { ok: true, room: 't-000000000000004d-00000000000000aa', slot: 2, team: 0, mode: MODE.DUO });
  const r3 = ask(3, { paid, mode: MODE.DUO });
  assert.deepEqual(seatOf(r3), { room: 't-000000000000004d-00000000000000aa', slot: 1, team: 1, mode: MODE.DUO });
  assert.deepEqual(ask(5, { paid }).slot, 0, 'side 0 in account order: 5, 9');
  assert.deepEqual(ask(7, { paid }).slot, 3);
  assert.deepEqual(seatOf(ask(9, { paid, q: 'again' })), seatOf(r9), 'another q: the same seat');
  assert.equal(host.made.length, 1);
  assert.equal(host.made[0].rules, null);
  assert.deepEqual(host.made[0].players, [
    { slot: 0, team: 0, account: acc(5) }, { slot: 1, team: 1, account: acc(3) },
    { slot: 2, team: 0, account: acc(9) }, { slot: 3, team: 1, account: acc(7) },
  ]);
  assert.deepEqual(ask(4, { paid }), { ok: false, err: 'player' });
  assert.deepEqual(ask(9, { paid: { room: 't-000000000000004e-00000000000000aa', roster: [{ account: acc(9), team: 0 }, { account: acc(3), team: 0 }] } }), { ok: false, err: 'bad' });
  host.t += MM.KEEP_MS;
  ask(3, { paid });
  assert.equal(host.made.length, 2, 'made again after 45 min (the room keeps its first make)');
  const solo = { room: 't-000000000000004f-00000000000000aa', roster: [{ account: acc(1), team: 0 }, { account: acc(2), team: 1 }], rules: { rounds: 5 } };
  assert.equal(ask(1, { paid: solo }).mode, MODE.SOLO);
  assert.deepEqual(host.made.at(-1).rules, { rounds: 5 }, 'the challenge\'s rules');
});

test('leave: out of the queue, the code and the seat', () => {
  const { host, mm, ask } = setup();
  ask(1);
  assert.deepEqual(mm.ask(askOf({ account: acc(1), leave: true })), { ok: true, left: true });
  assert.equal(ask(2).wait, true, 'the one who left is not matched');
  host.codes.push('888888');
  ask(3, { code: 'new' });
  mm.ask(askOf({ account: acc(3), leave: true }));
  assert.deepEqual(ask(4, { code: '888888' }), { ok: false, err: 'code' });
  const b = ask(5);
  assert.equal(b.room, 'q-1');
  mm.ask(askOf({ account: acc(5), leave: true }));
  assert.equal(ask(5).wait, true, 'the seat is given up');
});

test('drop: a room that could not be made gives its seats up', () => {
  const { mm, ask } = setup();
  ask(1);
  const b = ask(2);
  mm.drop(b.room);
  assert.equal(ask(1).wait, true);
  assert.equal(ask(2).room, 'q-2');
});

test('seats and paid rooms are capped, the oldest given up first', () => {
  const keep = [MM.SEATS, MM.MADE];
  MM.SEATS = 3;
  MM.MADE = 1;
  try {
    const { host, mm, ask } = setup();
    ask(1);
    ask(2);
    ask(3);
    ask(4);
    assert.equal(mm.stats().seats, 3);
    assert.equal(ask(1).wait, true, 'the oldest seat went first');
    assert.equal(ask(4).room, 'q-2');
    const p1 = { room: 't-0000000000000001-00000000000000aa', roster: [{ account: acc(5), team: 0 }, { account: acc(6), team: 1 }] };
    const p2 = { room: 't-0000000000000002-00000000000000aa', roster: [{ account: acc(5), team: 0 }, { account: acc(6), team: 1 }] };
    ask(5, { paid: p1 });
    ask(5, { paid: p2 });
    const before = host.made.length;
    ask(6, { paid: p1 });
    assert.equal(host.made.length, before + 1, 't-1 forgotten: made again (the room keeps its first)');
  } finally {
    [MM.SEATS, MM.MADE] = keep;
  }
});

test('modeOfSides', () => {
  assert.equal(modeOfSides(1, 1), MODE.SOLO);
  assert.equal(modeOfSides(2, 1), MODE.DUO);
  assert.equal(modeOfSides(2, 2), MODE.DUO);
  assert.equal(modeOfSides(3, 1), MODE.SQUAD);
  assert.equal(modeOfSides(4, 4), MODE.SQUAD);
});

// ------------------------------------------------------------ blocks and friends only

test('askOf: the block and friends-only lists are lists of accounts, 200 and 50 at most, each once', () => {
  const good = { account: acc(1), q: 'abc', mode: 1, proto: PROTO, numbers: NUMBERS_V };
  assert.deepEqual([askOf(good).blocked, askOf(good).friends], [null, null], 'none: null (old phones)');
  assert.deepEqual(askOf({ ...good, blocked: [acc(2), acc(3), acc(2)], friends: [] }), { ...askOf(good), blocked: [acc(2), acc(3)], friends: [] });
  const list = (n) => [...Array(n).keys()].map((k) => acc(k + 10));
  const both = askOf({ ...good, blocked: list(200), friends: list(50) });
  assert.deepEqual([both.blocked, both.friends], [list(200), list(50)]);
  for (const [k, most] of [['blocked', 200], ['friends', 50]]) {
    for (const v of ['x', acc(2), [acc(0xab).toUpperCase()], ['x'], [5], list(most + 1), {}, true]) {
      assert.equal(askOf({ ...good, [k]: v }), null, `${k} ${JSON.stringify(v)?.slice(0, 40)}`);
    }
  }
  assert.equal(askOf({ account: acc(1), leave: true, blocked: 'x' }).leave, true, 'leave reads no list');
});

test('mayMeet: a block either way, or a friends-only list either way without the other on it', () => {
  const p = (i, blocked = null, friends = null) => ({ account: acc(i), blocked: blocked && new Set(blocked.map(acc)), friends: friends && new Set(friends.map(acc)) });
  assert.equal(mayMeet(p(1), p(2)), true);
  assert.equal(mayMeet(p(1, [2]), p(2)), false);
  assert.equal(mayMeet(p(1), p(2, [1])), false);
  assert.equal(mayMeet(p(1, [3]), p(2)), true);
  assert.equal(mayMeet(p(1, null, [2]), p(2)), true);
  assert.equal(mayMeet(p(1, null, [3]), p(2)), false);
  assert.equal(mayMeet(p(1), p(2, null, [])), false, 'friends only with no friends: nobody');
  assert.equal(mayMeet(p(1, null, [2]), p(2, null, [1])), true);
  assert.equal(mayMeet(p(1, null, [2]), p(2, [1], [1])), false, 'a block beats friendship');
});

test('1 v 1: two players never meet when either blocks the other; each meets the next one who may', () => {
  for (const [first, second] of [[{ blocked: [acc(2)] }, {}], [{}, { blocked: [acc(1)] }]]) {
    const { host, ask } = setup();
    assert.equal(ask(1, first).wait, true);
    host.t += 1000;
    assert.equal(ask(2, second).wait, true, 'a block: no room');
    assert.equal(ask(1, first).wait, true);
    host.t += 1000;
    const c = ask(3);
    assert.equal(c.room, 'q-1', 'the third meets the oldest');
    assert.deepEqual(host.made[0].players.map((p) => p.account), [acc(1), acc(3)]);
    assert.equal(ask(2, second).wait, true, 'the blocked one waits on');
    assert.equal(ask(4).room, 'q-2');
    assert.deepEqual(host.made[1].players.map((p) => p.account), [acc(2), acc(4)]);
  }
});

test('1 v 1: friends only meets only friends, both ways; with no friends listed, nobody', () => {
  const { host, ask } = setup();
  assert.equal(ask(1, { friends: [acc(3)] }).wait, true);
  host.t += 1000;
  assert.equal(ask(2).wait, true, 'not a friend of 1');
  host.t += 1000;
  assert.equal(ask(3, { friends: [acc(9)] }).wait, true, '1 lists 3 but 3 does not list 1; 3 does not list 2');
  host.t += 1000;
  assert.equal(ask(3, { friends: [acc(1)] }).room, 'q-1', 'both list each other');
  assert.deepEqual(host.made[0].players.map((p) => p.account), [acc(1), acc(3)]);
  assert.equal(ask(4, { friends: [] }).wait, true);
  host.t += 1000;
  assert.equal(ask(2).wait, true, 'friends only with an empty list meets nobody');
  assert.equal(ask(5).room, 'q-2');
  assert.deepEqual(host.made[1].players.map((p) => p.account), [acc(2), acc(5)]);
});

test('lists are the latest ask\'s: a block lifted counts at the next ask', () => {
  const { host, ask } = setup();
  assert.equal(ask(1, { blocked: [acc(2)] }).wait, true);
  host.t += 1000;
  assert.equal(ask(2).wait, true);
  host.t += 1000;
  assert.equal(ask(1).room, 'q-1', 'unblocked: they meet');
});

test('a player nobody may meet never holds the queue: rooms are tried around the next oldest and around the asker', () => {
  const { host, mm, ask } = setup();
  // MM.STARTS + 2 friends-only players without friends wait first
  const lonely = MM.STARTS + 2;
  for (let i = 1; i <= lonely; i++) {
    assert.equal(ask(i, { friends: [] }).wait, true);
    host.t += 10;
  }
  assert.equal(ask(100).wait, true);
  host.t += 10;
  for (let i = 1; i <= lonely; i++) ask(i, { friends: [] });   // they keep asking
  const r = ask(101);
  assert.equal(r.room, 'q-1', 'the asker plays the one it may meet');
  assert.deepEqual(host.made[0].players.map((p) => p.account), [acc(100), acc(101)], 'the older one in slot 0, as ever');
  assert.equal(mm.stats().waiting['1:n'], lonely);
  // without lists, the oldest group first, as ever
  const plain = setup();
  plain.ask(1);
  plain.host.t += 10;
  plain.ask(2);
  assert.deepEqual(plain.host.made[0].players.map((p) => p.account), [acc(1), acc(2)]);
});

test('DUO / SQUAD: nobody in a room blocks anybody in it, teammate or opponent; a group never counts against itself', () => {
  const { host, ask } = setup();
  const duo = (i, extra = {}) => ask(i, { mode: MODE.DUO, ...extra });
  duo(1, { blocked: [acc(3)] });
  host.t += 10;
  duo(2);
  host.t += 10;
  duo(3);
  host.t += 10;
  assert.equal(duo(4).wait, true, '1 blocks 3: no room of 1, 2, 3, 4');
  host.t += 10;
  const r = duo(5);
  assert.equal(r.room, 'q-1');
  assert.deepEqual(host.made[0].players.map((p) => p.account).sort(), [1, 2, 4, 5].map(acc));
  assert.equal(duo(3).wait, true);
  // a group whose member is friends only: his own group never counts, the others must be his friends
  const f = setup();
  const fd = (i, extra = {}) => f.ask(i, { mode: MODE.DUO, ...extra });
  const g = [acc(10), acc(11)];
  fd(10, { group: g, friends: [acc(12), acc(13)] });
  fd(11, { group: g });
  f.host.t += 10;
  fd(14);
  f.host.t += 10;
  assert.equal(fd(12).wait, true, '14 is not a friend of 10: 12 and 14 cannot play the group');
  f.host.t += 10;
  const s = fd(13);
  assert.equal(s.room, 'q-1');
  assert.deepEqual(f.host.made[0].players.map((p) => p.account), [10, 12, 11, 13].map(acc), 'the group on side 0, 12 and 13 on side 1');
  assert.equal(fd(14).wait, true);
  const squad = setup();
  const sq = (i, extra = {}) => squad.ask(i, { mode: MODE.SQUAD, ...extra });
  for (let i = 1; i <= 7; i++) sq(i, i === 7 ? { blocked: [acc(2)] } : {});
  assert.equal(sq(8).wait, true, '7 blocks 2: no room of the eight');
  const nine = sq(9);
  assert.equal(nine.room, 'q-1');
  assert.deepEqual(squad.host.made[0].players.map((p) => p.account).sort(), [1, 2, 3, 4, 5, 6, 8, 9].map(acc), 'the older of the two plays');
  assert.equal(sq(7, { blocked: [acc(2)] }).wait, true);
});

test('BR: two who may not meet never share one; the others start without one of them', () => {
  const { host, ask } = setup();
  const br = (i, extra = {}) => ask(i, { mode: MODE.BR, ...extra });
  br(1, { blocked: [acc(2)] });
  host.t += 10;
  for (let i = 2; i <= 100; i++) br(i);
  assert.equal(host.made.length, 0, '100 waiting, but 1 and 2 may not meet');
  br(101);
  assert.equal(host.made.length, 1);
  const ids = host.made[0].players.map((p) => p.account);
  assert.equal(ids.length, 100);
  assert.equal(ids.includes(acc(1)) && ids.includes(acc(2)), false);
  assert.equal(ids[0], acc(1), 'the oldest first');
});

test('custom room: a player a member blocks, or who blocks a member, cannot join (as if no such code)', () => {
  const { host, ask } = setup();
  host.codes.push('123456');
  ask(1, { code: 'new', blocked: [acc(3)] });
  host.t += 10;
  assert.equal(ask(2, { code: '123456', blocked: [acc(9)] }).members.length, 2);
  assert.deepEqual(ask(3, { code: '123456' }), { ok: false, err: 'code' }, 'the owner blocks 3');
  assert.deepEqual(ask(4, { code: '123456', blocked: [acc(2)] }), { ok: false, err: 'code' }, '4 blocks a member');
  assert.equal(ask(5, { code: '123456', friends: [] }).members.length, 3, 'DUEL CHALLENGES FROM never counts in custom rooms');
  const s = ask(1, { code: '123456', start: true, blocked: [acc(3)] });
  assert.equal(s.room, 'c-1');
  assert.deepEqual(host.made[0].players.map((p) => p.account).sort(), [1, 2, 5].map(acc));
});

test('custom room: a block made in the lobby: of the two, the one who came later leaves; the owner stays', () => {
  const { host, ask } = setup();
  host.codes.push('222222');
  ask(1, { code: 'new' });
  host.t += 10;
  ask(2, { code: '222222' });
  host.t += 10;
  ask(3, { code: '222222' });
  host.t += 10;
  assert.deepEqual(ask(3, { code: '222222', blocked: [acc(1)] }), { ok: false, err: 'code' }, '3 blocks the owner: 3 leaves');
  assert.deepEqual(ask(1, { code: '222222', blocked: [acc(2)] }).members.map((m) => m.name), ['p1'], 'the owner blocks 2: 2 leaves');
  assert.deepEqual(ask(2, { code: '222222' }), { ok: false, err: 'code' });
  assert.equal(ask(4, { code: '222222' }).members.length, 2);
  const s = ask(1, { code: '222222', start: true, blocked: [acc(2)] });
  assert.deepEqual(host.made[0].players.map((p) => p.account), [acc(1), acc(4)]);
  assert.equal(s.mode, MODE.SOLO);
});

test('paid room: its roster decides; the lists change nothing', () => {
  const { host, ask } = setup();
  const paid = { room: 't-000000000000002a-00000000000000aa', roster: [{ account: acc(1), team: 0 }, { account: acc(2), team: 1 }] };
  assert.equal(ask(1, { paid, blocked: [acc(2)], friends: [] }).room, paid.room);
  assert.equal(ask(2, { paid, blocked: [acc(1)] }).room, paid.room);
  assert.equal(host.made.length, 1);
});
