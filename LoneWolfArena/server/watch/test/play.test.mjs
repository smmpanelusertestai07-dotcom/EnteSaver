// The checks of the matches: room at the match server, late steps, players put out, searches given up; and the crashes.
import assert from 'node:assert/strict';
import { afterEach, describe, test } from 'node:test';
import { clock } from '../../test/helpers.mjs';
import { atOnce } from '../src/checks/matchfull.js';
import { REASONS } from '../src/checks/matchouts.js';
import { MOVED_BAN } from '../../src/config.js';
import { REASONS as SERVERS_REASONS } from '../../match/src/core/anticheat.js';
import { DAY, HOUR, MACHINE, MIN, accounts, at, crash, dayOf, insertRow, match, rowsOf, searches, world } from './helpers.mjs';

const NOW = at(27, '21:05');
afterEach(() => clock.restore());
const looks = async (w, id, now = NOW) => {
  clock.set(now);
  const r = await w.look(id, now);
  return [r.kind ? `${r.state} ${r.kind}` : r.state, r.n];
};

describe('room at the match server', () => {
  test('the most matches at one moment', () => {
    assert.equal(atOnce([]), 0);
    assert.equal(atOnce([[0, 10], [10, 20], [20, 30]]), 1, 'one after the other');
    assert.equal(atOnce([[0, 10], [5, 15], [9, 12], [14, 20]]), 3);
  });
  test('the matches of today against what the owner lets it make', async () => {
    const w = world();
    w.set('match_cf_day', 10);
    for (let i = 0; i < 7; i++) match(w, NOW - 3 * HOUR - i * 10 * MIN);
    match(w, at(26, '23:59'));
    match(w, NOW - 3 * HOUR, { host: 'node' });
    assert.deepEqual(await looks(w, 'matchfull'), ['ok', { today: 7, day: 10, rooms: 50, most: 0 }]);
    match(w, NOW - 3 * HOUR);
    assert.deepEqual(await looks(w, 'matchfull'), ['bad day', { today: 8, day: 10, rooms: 50, most: 0 }]);
  });
  test('each match of the day is counted once, look after look, and a new day begins at nothing', async () => {
    const w = world();
    const today = async (now) => { await w.run(now, 'matchfull'); return JSON.parse(w.row('matchfull').n).today; };
    match(w, at(27, '00:00'));
    match(w, NOW - 90 * MIN);
    match(w, NOW - 10000);
    assert.equal(await today(NOW), 3);
    match(w, NOW + 5000);
    match(w, NOW + 14 * MIN);
    assert.equal(await today(NOW + 15 * MIN), 5);
    assert.equal(await today(NOW + 30 * MIN), 5);
    match(w, at(27, '23:59'));
    match(w, at(28, '00:01'));
    assert.equal(await today(at(28, '00:05')), 1);
    assert.equal(await today(at(28, '00:20')), 1);
  });
  test('the matches at the same moment, of the last hour', async () => {
    const w = world();
    w.set('match_cf_rooms', 5);
    for (let i = 0; i < 3; i++) match(w, NOW - 20 * MIN + i * MIN, { seconds: 300 });
    match(w, NOW - 40 * MIN, { seconds: 300 });
    assert.deepEqual(await looks(w, 'matchfull'), ['ok', { today: 4, day: 1000, rooms: 5, most: 3 }]);
    match(w, NOW - 19 * MIN, { seconds: 300 });
    assert.equal((await looks(w, 'matchfull'))[0], 'bad rooms');
  });
  test('none let in, a number nobody can read, a machine of our own', async () => {
    const w = world();
    w.set('match_cf_day', 0);
    assert.equal((await looks(w, 'matchfull'))[0], 'off closed');
    w.set('match_cf_day', 'many');
    assert.deepEqual((await looks(w, 'matchfull'))[1].day, 1000);
    const m = world({ MATCH: undefined, MATCH_NODE_URL: MACHINE });
    assert.equal((await looks(m, 'matchfull'))[0], 'off no_limit');
  });
});

describe('the match server keeps time', () => {
  test('late steps, of at least three matches of the last hour', async () => {
    const w = world();
    match(w, NOW - 5 * MIN, { seconds: 100, late: 1000 });
    match(w, NOW - 90 * MIN, { seconds: 100, late: 6000 });
    assert.equal((await looks(w, 'matchlate'))[0], 'ok', 'one alone says nothing');
    match(w, NOW - 15 * MIN, { seconds: 200 });
    match(w, NOW - 25 * MIN, { seconds: 200 });
    assert.deepEqual(await looks(w, 'matchlate'), ['bad late', { of: 3, pct: 3.3 }]);
    match(w, NOW - 26 * MIN, { seconds: 700 });
    assert.deepEqual(await looks(w, 'matchlate'), ['ok', { of: 4, n: 0, pct: 1.4 }]);
  });
  test('matches that were called off', async () => {
    const w = world();
    match(w, NOW - 5 * MIN, { reason: 2 });
    match(w, NOW - 6 * MIN, { reason: 2 });
    assert.equal((await looks(w, 'matchlate'))[0], 'ok');
    match(w, NOW - 7 * MIN, { reason: 2 });
    assert.deepEqual(await looks(w, 'matchlate'), ['bad called_off', { n: 3, of: 3, pct: 0 }]);
    for (let i = 0; i < 30; i++) match(w, NOW - 8 * MIN);
    assert.equal((await looks(w, 'matchlate'))[0], 'ok', 'three of many are none');
  });
});

describe('players put out of matches', () => {
  let n = 0;
  const out = (w, account, when = NOW - 10 * MIN) => insertRow(w.db, 'match_actions', { report: `r:${++n}`, account, at: when, reason: 'FLOOD', level: 1, until: 0 });
  test('the reasons are the server’s', () => assert.deepEqual(REASONS, SERVERS_REASONS));
  test('five different players in an hour, and not a few of very many', async () => {
    const w = world();
    for (const a of ['a', 'b', 'c', 'd', 'd', 'd']) out(w, a);
    out(w, 'e', NOW - 2 * HOUR);
    assert.deepEqual(await looks(w, 'matchouts'), ['ok', { n: 4, seats: 0 }]);
    out(w, 'e');
    assert.deepEqual(await looks(w, 'matchouts'), ['bad many', { n: 5, seats: 0 }]);
    for (let i = 0; i < 30; i++) match(w, NOW - 20 * MIN, { players: 8 });
    assert.deepEqual(await looks(w, 'matchouts'), ['ok', { n: 5, seats: 240 }]);
  });
  test('a ban that came along with RESTORE COINS is no new one', async () => {
    const w = world();
    for (const a of ['a', 'b', 'c', 'd']) out(w, a);
    insertRow(w.db, 'match_actions', { report: `${MOVED_BAN}op:1`, account: 'e', at: NOW - 10 * MIN, reason: 'FLOOD', level: 1, until: 0 });
    assert.deepEqual(await looks(w, 'matchouts'), ['ok', { n: 4, seats: 0 }]);
  });
  test('the server took its own blocks back', async () => {
    const w = world();
    insertRow(w.db, 'match_breaker', { reason: 'FLOOD', until: NOW + DAY - HOUR, at: NOW - HOUR });
    assert.deepEqual(await looks(w, 'matchouts'), ['bad mistake', { n: 0, seats: 0, reasons: 1 }]);
    assert.equal((await looks(w, 'matchouts', NOW + DAY))[0], 'ok', 'a day later it is over');
  });
});

describe('searches for a match', () => {
  test('nobody counts them yet: it says so and is no trouble', async () => {
    const w = world();
    w.db.db.exec('DROP TABLE IF EXISTS search_slots');
    assert.deepEqual(await looks(w, 'searches'), ['off not_there', {}]);
  });
  test('more than half of the last half hour given up', async () => {
    const w = world();
    const add = searches(w);
    add(NOW - 40 * MIN, { begun: 50, gone: 50 });
    add(NOW - 25 * MIN, { begun: 6, seated: 4, gone: 2 });
    assert.deepEqual(await looks(w, 'searches'), ['ok', { n: 2, of: 6, pct: 33 }]);
    add(NOW - 15 * MIN, { mode: 2, begun: 9, gone: 4 });
    assert.deepEqual(await looks(w, 'searches'), ['bad given_up', { n: 6, of: 10, pct: 60 }]);
    add(NOW, { host: 'node', begun: 3, seated: 2 });
    assert.deepEqual(await looks(w, 'searches'), ['ok', { n: 6, of: 12, pct: 50 }], 'just half is not more than half');
  });
  test('a handful at a quiet hour says nothing', async () => {
    const w = world();
    searches(w)(NOW - 5 * MIN, { begun: 5, gone: 5 });
    assert.deepEqual(await looks(w, 'searches'), ['ok', { n: 5, of: 5, pct: 100 }]);
  });
});

describe('crashes', () => {
  const night = (w, day, crashes, players) => {
    for (const [k, v] of [['crashes', crashes], ['players', players]]) w.own.db.prepare("INSERT INTO nights (day, k, v, mark, at) VALUES (?, ?, ?, 'ok', 0)").run(day, k, v);
  };
  const full = async (w, players) => {
    accounts(w, players, { created: NOW - DAY, seen: NOW - HOUR });
    await w.run(NOW - 5 * MIN, 'ledger');
  };
  test('for each player of the day, against the usual of the nights before', async () => {
    const w = world();
    await full(w, 200);
    crash(w, NOW - HOUR, 3, { first: NOW - 9 * DAY });
    assert.deepEqual(await looks(w, 'crashes'), ['ok', { n: 3, kinds: 0, hits: 0, players: 200, per100: 1.5 }]);
    crash(w, NOW - 2 * HOUR, 3, { first: NOW - 9 * DAY });
    crash(w, NOW - DAY, 90, { first: NOW - 9 * DAY });
    assert.deepEqual(await looks(w, 'crashes'), ['bad many', { n: 6, kinds: 0, hits: 0, players: 200, per100: 3 }]);
    const today = dayOf(NOW);
    night(w, today - 1, 8, 400);
    night(w, today - 2, 8, 400);
    assert.equal((await looks(w, 'crashes'))[0], 'bad many', 'two nights are no usual yet');
    night(w, today - 3, 8, 400);
    assert.equal((await looks(w, 'crashes'))[0], 'ok', 'two for a hundred are usual here, so three are not twice of it');
    w.own.db.exec(`UPDATE nights SET v = NULL, mark = 'missing' WHERE k = 'players' AND day = ${today - 3}`);
    assert.equal((await looks(w, 'crashes'))[0], 'bad many', 'a night without its players says nothing');
  });
  test('without the players of today it does not guess', async () => {
    const w = world();
    crash(w, NOW - HOUR, 50, { first: NOW - 9 * DAY });
    assert.deepEqual(await looks(w, 'crashes'), ['ok', { n: 50, kinds: 0, hits: 0, players: 0, per100: 0 }]);
  });
  /** Runs from one moment to another; so many players were here at `seen`; how the check stands, and its troubles. */
  const runs = async (w, from, to) => { for (let t = from; t <= to; t += 5 * MIN) { clock.set(t); await w.run(t, 'ledger', 'crashes'); } };
  const here = (w, n, seen) => w.db.db.prepare('UPDATE accounts SET seen = ? WHERE rowid <= ?').run(seen, n);
  const stands = (w) => [w.says('crashes'), ...rowsOf(w.own, 'SELECT kind, over FROM troubles').map((t) => `${t.kind} ${t.over ? 'over' : 'goes on'}`)];
  test('at midnight the count begins anew: that alone does not end a trouble', async () => {
    const w = world();
    accounts(w, 200, { created: at(26, '12:00') });
    here(w, 200, at(27, '20:00'));
    crash(w, at(27, '20:00'), 20, { first: at(18, '20:00') });
    await runs(w, at(27, '22:00'), at(27, '22:20'));
    assert.deepEqual(stands(w), ['bad many', 'many goes on']);
    here(w, 10, at(28, '00:01'));
    await runs(w, at(27, '23:50'), at(28, '04:20'));
    assert.deepEqual(stands(w), ['unknown new_day', 'many goes on']);
    here(w, 49, at(28, '09:00'));
    await runs(w, at(28, '09:30'), at(28, '09:50'));
    assert.deepEqual(stands(w), ['unknown new_day', 'many goes on']);
    here(w, 50, at(28, '10:00'));                                      // (1 crash for 10 players would be five by now)
    await runs(w, at(28, '10:40'), at(28, '11:00'));
    assert.deepEqual(stands(w), ['ok', 'many over']);
  });
  test('... and when too few players come for a whole day to tell, it is over with that day', async () => {
    const w = world();
    accounts(w, 200, { created: at(26, '12:00') });
    here(w, 200, at(27, '20:00'));
    crash(w, at(27, '20:00'), 20, { first: at(18, '20:00') });
    await runs(w, at(27, '22:00'), at(27, '22:20'));
    here(w, 10, at(28, '00:01'));
    await runs(w, at(28, '00:05'), at(28, '00:20'));
    await runs(w, at(28, '12:00'), at(28, '12:20'));
    assert.deepEqual(stands(w), ['unknown new_day', 'many goes on']);
    await runs(w, at(28, '23:10'), at(28, '23:25'));
    assert.deepEqual(stands(w), ['ok', 'many over']);
  });
  test('the first hours of a day say nothing: the players of the day are counted once an hour, and double in it', async () => {
    const w = world();
    accounts(w, 300, { created: at(26, '12:00') });
    here(w, 2, at(28, '00:00'));
    await runs(w, at(28, '00:00'), at(28, '00:10'));
    here(w, 300, at(28, '00:40'));
    crash(w, at(28, '00:40'), 5, { first: at(18, '20:00') });
    await runs(w, at(28, '00:15'), at(28, '00:55'));
    assert.deepEqual(stands(w), ['ok'], '5 crashes for 300 players, and not for the 2 of midnight');
    crash(w, at(28, '03:00'), 4, { first: at(18, '20:00') });
    await runs(w, at(28, '03:30'), at(28, '03:50'));
    assert.deepEqual(stands(w), ['bad many', 'many goes on']);
  });
  test('a crash nobody has seen before', async () => {
    const w = world();
    crash(w, NOW - HOUR, 4);
    crash(w, NOW - HOUR, 9, { state: 'ignored' });
    assert.equal((await looks(w, 'crashes'))[0], 'ok');
    crash(w, NOW - 2 * HOUR, 5);
    assert.deepEqual(await looks(w, 'crashes'), ['bad kind', { n: 18, kinds: 2, hits: 5, players: 0, per100: 0 }]);
  });
});
