// The night count: what each number means, midnight in India, runs that come twice, late or not at all, and databases
// that do not answer.
import assert from 'node:assert/strict';
import { afterEach, describe, test } from 'node:test';
import { clock } from '../../test/helpers.mjs';
import worker from '../src/index.js';
import { DAY, HOUR, MIN, accounts, at, crash, dayOf, insertRow, match, quiet, rowsOf, searches, tickets, visits, world } from './helpers.mjs';

afterEach(() => clock.restore());
const D = dayOf(at(27));
/** The numbers of a day: { name: value }, one that is not "ok" as "value mark". */
const nights = (w, day = D) => Object.fromEntries(rowsOf(w.own, 'SELECT k, v, mark FROM nights WHERE day = ?', day).map((r) => [r.k, r.mark === 'ok' ? r.v : `${r.v} ${r.mark}`]));
const pick = (o, ...keys) => Object.fromEntries(keys.map((k) => [k, o[k]]));
/** Runs with no checks (they have tests of their own) at these moments. */
const runs = async (w, ...times) => { for (const t of times) { clock.set(t); await w.run(t, 'none'); } };
/** A watch that has been awake since the 26th. */
const awake = async (set) => { const w = world(set); await runs(w, at(26, '12:00')); return w; };

describe('who was here', () => {
  test('those who began 1, 3, 7, 14 and 30 days ago, and how many of them came back that day', async () => {
    const w = await awake();
    const begin = (days, n, back) => {
      const day = at(27, '15:00') - days * DAY;
      accounts(w, back, { created: day, seen: at(27, '21:00') });
      accounts(w, n - back, { created: day, seen: day + HOUR });
    };
    begin(1, 10, 4);
    begin(2, 50, 20);
    begin(3, 8, 2);
    begin(7, 20, 3);
    begin(14, 5, 0);
    begin(30, 40, 1);
    begin(31, 30, 30);
    accounts(w, 6, { created: at(27, '20:00') });
    await runs(w, at(28, '00:00'));
    const got = nights(w);
    assert.deepEqual(pick(got, 'of1', 'back1', 'of3', 'back3', 'of7', 'back7', 'of14', 'back14', 'of30', 'back30'), { of1: 10, back1: 4, of3: 8, back3: 2, of7: 20, back7: 3, of14: 5, back14: 0, of30: 40, back30: 1 });
    assert.deepEqual(pick(got, 'new', 'players', 'after', 'accounts'), { new: 6, players: 66, after: 0, accounts: 169 });
  });
  test('the day begins and ends at midnight in India', async () => {
    const w = await awake();
    accounts(w, 1, { created: at(26, '23:59') + 59999, seen: at(27, '00:00') });
    accounts(w, 1, { created: at(27, '00:00') });
    accounts(w, 1, { created: at(27, '23:59') + 59999 });
    accounts(w, 1, { created: at(26, '00:00'), seen: at(26, '23:59') + 59999 });
    accounts(w, 1, { created: at(28, '00:00') });
    await runs(w, at(27, '23:55'));
    assert.deepEqual(nights(w), {}, 'not before the day is over');
    assert.equal(at(28, '00:00') % DAY, 18.5 * HOUR, '18:30 UTC');
    await runs(w, at(28, '00:00'));
    assert.deepEqual(pick(nights(w), 'new', 'of1', 'back1', 'players', 'accounts'), { new: 2, of1: 2, back1: 1, players: 3, accounts: 4 });
  });
  test('it is the first thing of the run at midnight, before any look', async () => {
    const w = await awake();
    w.db.asked.length = 0;
    clock.set(at(28, '00:00'));
    await w.run(at(28, '00:00'));
    assert.match(w.db.asked[0], /AS back1/);
  });
});

describe('a run that comes twice, late, or not at all', () => {
  const people = (w) => {
    accounts(w, 100, { created: at(26, '12:00'), seen: at(27, '22:00') });
    accounts(w, 40, { created: at(26, '12:00'), seen: at(26, '13:00') });
  };
  /** So many of them come back after midnight. */
  const later = (w, n, t) => w.db.db.prepare('UPDATE accounts SET seen = ? WHERE rowid IN (SELECT rowid FROM accounts ORDER BY rowid LIMIT ?)').run(t, n);

  test('twice: the first count stays', async () => {
    const w = await awake();
    people(w);
    await runs(w, at(28, '00:00'));
    later(w, 50, at(28, '00:03'));
    accounts(w, 5, { created: at(27, '12:00') });
    w.own.db.prepare("UPDATE marks SET v = json_set(v, '$.players', ?) WHERE k = 'night'").run(D - 1);     // (as when two runs begin at once)
    await runs(w, at(28, '00:05'));
    assert.deepEqual(pick(nights(w), 'players', 'back1', 'new'), { players: 100, back1: 100, new: 0 });
  });
  test('a few minutes late is right; hours late with few back is marked; later it is missing, and the rest is counted all the same', async () => {
    for (const [time, back, want] of [['00:05', 30, 105], ['03:00', 1, 105], ['03:00', 6, '105 late'], ['09:00', 30, 'null missing']]) {
      const w = await awake();
      people(w);
      accounts(w, 5, { created: at(27, '10:00') });
      later(w, back, at(28, '00:01'));
      await runs(w, at(28, time));
      assert.deepEqual(pick(nights(w), 'players', 'new', 'of1'), { players: want, new: 5, of1: 140 }, `${time}, ${back} back`);
    }
  });
  test('the run of midnight that comes 40 minutes late: what it counts then is not passed off as right', async () => {
    const w = await awake({ SITE_URL: undefined });
    people(w);
    accounts(w, 5, { created: at(27, '10:00') });
    later(w, 30, at(28, '00:20'));
    clock.set(at(28, '00:40'));
    await quiet(() => worker.scheduled({ scheduledTime: at(28, '00:00') }, w.env, {}));
    assert.deepEqual(pick(nights(w), 'players', 'back1', 'new', 'of1'), { players: 'null missing', back1: 'null missing', new: 5, of1: 140 });
  });
  test('not at all for two days: what can still be counted is counted, the rest is marked', async () => {
    const w = await awake();
    people(w);
    accounts(w, 7, { created: at(28, '10:00'), seen: at(29, '20:00') });
    match(w, at(27, '20:00'));
    match(w, at(28, '20:00'), { mode: 2 });
    match(w, at(29, '20:00'), { mode: 3, reason: 1 });
    w.db.db.prepare('UPDATE accounts SET seen = ? WHERE rowid <= 60').run(at(29, '21:00'));
    await runs(w, at(30, '00:00'), at(30, '00:05'), at(30, '00:10'), at(30, '00:15'), at(30, '00:35'), at(30, '00:40'));
    assert.deepEqual(pick(nights(w, D - 1), 'players', 'new', 'matches.1'), { players: 'null missing', new: 140, 'matches.1': 0 }, 'the 26th, which nobody was awake to end');
    assert.deepEqual(pick(nights(w, D), 'players', 'back1', 'new', 'of1', 'matches.1', 'matches.2'), { players: 'null missing', back1: 'null missing', new: 0, of1: 140, 'matches.1': 1, 'matches.2': 0 });
    assert.deepEqual(pick(nights(w, D + 1), 'players', 'new', 'matches.2'), { players: 'null missing', new: 7, 'matches.2': 1 });
    assert.deepEqual(pick(nights(w, D + 2), 'players', 'back1', 'of1', 'back3', 'left.3'), { players: 67, back1: 7, of1: 7, back3: 60, 'left.3': 1 });
  });
  test('after a longer sleep only the last seven days', async () => {
    const w = await awake();
    people(w);
    await runs(w, at(10, '01:00', 1, 2027));
    assert.deepEqual(rowsOf(w.own, 'SELECT DISTINCT day FROM nights ORDER BY day').map((r) => r.day - dayOf(at(10, '01:00', 1, 2027))), [-7, -6, -5, -4, -3, -2, -1]);
  });
  test('before the watch began there is nothing: its first day is the first one counted', async () => {
    const w = world();
    people(w);
    await runs(w, at(27, '20:00'), at(27, '23:55'));
    assert.deepEqual(rowsOf(w.own, 'SELECT * FROM nights'), []);
    await runs(w, at(28, '00:00'), at(28, '00:35'));
    assert.deepEqual(rowsOf(w.own, 'SELECT DISTINCT day FROM nights').map((r) => r.day), [D]);
    assert.equal(JSON.parse(rowsOf(w.own, "SELECT v FROM marks WHERE k = 'night'")[0].v).first, D);
  });
  test('a database that does not answer at midnight is asked again five minutes later', () => quiet(async (log) => {
    const w = await awake();
    people(w);
    w.db.broken = new Error('D1_ERROR: busy');
    await runs(w, at(28, '00:00'));
    assert.deepEqual(nights(w), {});
    assert.match(log[0], /the night count: D1_ERROR: busy/);
    w.db.broken = null;
    await runs(w, at(28, '00:05'));
    assert.equal(nights(w).players, 100);
  }));
  test('one that says nothing at all does not keep the looks waiting', () => quiet(async (log) => {
    const w = await awake();
    people(w);
    w.o.lookMs = 1000;
    const { batch } = w.db;
    w.db.batch = () => new Promise(() => {});
    w.answers.RELAY = () => { throw new TypeError('gone'); };
    await w.run(at(28, '00:00'), 'relay');
    assert.equal(w.says('relay'), 'bad down');
    assert.match(log[0], /the night count: no answer in time/);
    w.db.batch = batch;
    w.o.lookMs = 60000;
    await runs(w, at(28, '00:05'));
    assert.equal(nights(w).players, 100);
  }));
});

describe('the rest of the day', () => {
  test('matches by mode, how they ended, rooms, downloads, visits by source, crashes, tickets, searches', async () => {
    const w = await awake();
    match(w, at(27, '10:00'));
    match(w, at(27, '11:00'), { reason: 1 });
    match(w, at(27, '12:00'), { reason: 2 });
    match(w, at(27, '13:00'), { mode: 4, players: 24 });
    match(w, at(26, '23:59'));
    match(w, at(28, '00:00'));
    const room = (state, started, pot) => insertRow(w.db, 'challenges', {
      tid: `t${started}${state}`, host: 'h', host_name: 'H', name: 'N', code: '1', fee: 10, size: 1, total: 2, created: started - MIN, state, started, deadline: started + 30 * MIN, pot });
    room('done', at(27, '00:00'), 20);
    room('done', at(27, '23:59'), 40);
    room('refunded', at(27, '15:00'), 20);
    room('done', at(26, '23:59'), 80);
    insertRow(w.db, 'challenges', { tid: 'never', host: 'h', host_name: 'H', name: 'N', code: '1', fee: 10, size: 1, total: 2, created: at(27, '15:00'), state: 'refunded', deadline: at(27, '15:20') });
    for (const [build, started, done] of [['a', 5, 3], ['b', 2, 2]]) insertRow(w.db, 'downloads', { day: D, build, started, done });
    insertRow(w.db, 'downloads', { day: D - 1, build: 'a', started: 99, done: 99 });
    const visit = visits(w);
    visit({ day: D, source: 'ig', ver: '1', visits: 30, started: 5, done: 3 });
    visit({ day: D, source: 'ig', ver: '2', visits: 3, started: 1, done: 1 });
    visit({ day: D, source: '<b>', ver: '', visits: 1 });
    visit({ day: D, source: 'a name that is far too long', ver: '', visits: 2, started: 1 });
    crash(w, at(27, '09:00'), 4);
    crash(w, at(27, '09:00'), 2);
    crash(w, at(26, '09:00'), 9);
    const ticket = tickets(w);
    ticket({ since: at(27, '09:00') });
    ticket({ since: at(28, '09:00'), at: at(27, '09:00'), state: 'closed' });
    ticket({ since: at(26, '09:00') });
    insertRow(w.db, 'support_days', { day: D, n: 11 });
    const search = searches(w);
    search(at(27, '00:00'), { begun: 10, seated: 6, gone: 4, wait_s: 60 });
    search(at(27, '23:55'), { begun: 5, seated: 4, gone: 1, wait_s: 90 });
    search(at(27, '23:55'), { mode: 4, begun: 2, gone: 2 });
    search(at(28, '00:00'), { begun: 100, gone: 100 });
    await runs(w, at(28, '00:00'), at(28, '00:30'));
    assert.equal(nights(w)['matches.1'], undefined, 'a match that began before midnight may still go on');
    await runs(w, at(28, '00:35'));
    const { accounts: a, new: b, players: c, after: d, of1, back1, of3, back3, of7, back7, of14, back14, of30, back30, ...rest } = nights(w);
    assert.ok([a, b, c, d, of1, back1, of3, back3, of7, back7, of14, back14, of30, back30].every((v) => v === 0));
    assert.deepEqual(rest, {
      'matches.1': 3, 'ended.1': 1, 'left.1': 1, 'void.1': 1, 'matches.2': 0, 'ended.2': 0, 'left.2': 0, 'void.2': 0, 'matches.3': 0, 'ended.3': 0, 'left.3': 0, 'void.3': 0,
      'matches.4': 1, 'ended.4': 1, 'left.4': 0, 'void.4': 0,
      rooms: 3, rooms_sum: 80, rooms_back: 1,
      downloads: 7, downloads_done: 5, 'visits.ig': 33, 'downloads.ig': 6, 'done.ig': 4, 'visits.other': 3, 'downloads.other': 1, 'done.other': 0,
      crashes: 6, crash_kinds: 2, tickets: 2, messages: 11,
      'searches.1': 15, 'given_up.1': 5, 'waited.1': 15, 'searches.2': 0, 'given_up.2': 0, 'searches.3': 0, 'given_up.3': 0, 'searches.4': 2, 'given_up.4': 2,
    });
  });
  test('nobody searched for a match all day: that is a zero and no gap', async () => {
    const w = await awake();
    searches(w)(at(28, '00:00'), { begun: 1, seated: 1 });
    await runs(w, at(27, '00:00'), at(27, '00:35'), at(28, '00:00'), at(28, '00:35'));
    assert.deepEqual(pick(nights(w), 'searches.1', 'given_up.1', 'waited.1', 'searches.4', 'given_up.4'), { 'searches.1': 0, 'given_up.1': 0, 'waited.1': undefined, 'searches.4': 0, 'given_up.4': 0 });
  });
  test('of many sources the fifty with most visits have their own numbers, the others one together', async () => {
    const w = await awake();
    const visit = visits(w);
    for (let i = 1; i <= 60; i++) visit({ day: D, source: `yt${i}`, visits: i, started: i === 1 ? 7 : 0 });
    await runs(w, at(27, '00:00'), at(27, '00:35'), at(28, '00:00'), at(28, '00:35'));
    const got = nights(w);
    assert.equal(Object.keys(got).filter((k) => k.startsWith('visits.')).length, 51);
    assert.deepEqual(pick(got, 'visits.yt60', 'visits.yt11', 'visits.yt10', 'visits.other', 'downloads.other'), {
      'visits.yt60': 60, 'visits.yt11': 11, 'visits.yt10': undefined, 'visits.other': (10 * 11) / 2, 'downloads.other': 7 }, 'the ten smallest are in "other", none is lost');
  });
  test('a table that is not there yet has no number; a database that does not answer is asked three times, an hour apart', () => quiet(async () => {
    const w = await awake();
    w.db.db.exec('DROP TABLE IF EXISTS search_slots');
    await runs(w, at(27, '00:00'), at(27, '00:35'));
    match(w, at(27, '10:00'));
    crash(w, at(27, '10:00'), 3);
    w.diag.broken = new Error('D1_ERROR');
    await runs(w, at(28, '00:00'), at(28, '00:35'), at(28, '00:40'), at(28, '01:35'));
    assert.deepEqual(pick(nights(w), 'matches.1', 'crashes', 'crash_kinds', 'searches', 'searches.1'), { 'matches.1': 1, crashes: 'null missing', crash_kinds: 'null missing', searches: undefined, 'searches.1': undefined });
    const done = () => JSON.parse(rowsOf(w.own, "SELECT v FROM marks WHERE k = 'night'")[0].v);
    assert.deepEqual([done().rest, done().tries], [D - 1, 2]);
    w.diag.broken = null;
    await runs(w, at(28, '02:30'));
    assert.equal(nights(w).crashes, 'null missing');
    await runs(w, at(28, '02:35'));
    assert.equal(nights(w).crashes, 3);
    assert.deepEqual([done().rest, done().tries], [D, 0]);

    const v = await awake();
    await runs(v, at(27, '00:00'), at(27, '00:35'));
    v.diag.broken = new Error('D1_ERROR');
    await runs(v, at(28, '00:00'), at(28, '00:35'), at(28, '01:35'), at(28, '02:35'), at(28, '03:35'));
    assert.equal(nights(v).crashes, 'null missing');
    assert.equal(JSON.parse(rowsOf(v.own, "SELECT v FROM marks WHERE k = 'night'")[0].v).rest, D, 'and then it is left at that');
  }));
});

describe('a database that says nothing at all', () => {
  test('costs only its own numbers, and is asked again an hour later', () => quiet(async () => {
    const w = await awake();
    await runs(w, at(27, '00:00'), at(27, '00:35'));
    match(w, at(27, '10:00'));
    crash(w, at(27, '10:00'), 3);
    w.o.lookMs = 3000;                              // (the other databases do answer, on a busy machine too)
    const { batch } = w.diag;
    w.diag.batch = () => new Promise(() => {});
    await runs(w, at(28, '00:00'), at(28, '00:35'));
    assert.deepEqual(pick(nights(w), 'matches.1', 'crashes'), { 'matches.1': 1, crashes: 'null missing' });
    w.diag.batch = batch;
    w.o.lookMs = 60000;
    await runs(w, at(28, '01:35'));
    assert.deepEqual(pick(nights(w), 'matches.1', 'crashes'), { 'matches.1': 1, crashes: 3 });
  }));
});

describe('the check that it ran', () => {
  test('by one o’clock the day before is there', async () => {
    const w = await awake();
    const says = async (t) => { clock.set(t); const r = await w.look('night', t); return r.kind ? `${r.state} ${r.kind}` : r.state; };
    assert.equal(await says(at(26, '13:00')), 'ok');
    assert.equal(await says(at(27, '00:59')), 'ok');
    assert.equal(await says(at(27, '01:00')), 'bad missing');
    await runs(w, at(27, '00:00'), at(27, '00:35'));
    assert.equal(await says(at(27, '01:00')), 'ok');
    assert.equal(await says(at(28, '00:30')), 'ok');
    assert.equal(await says(at(28, '02:00')), 'bad missing');
    const fresh = world();
    clock.set(at(27));
    assert.equal((await fresh.look('night', at(27))).kind, 'not_yet');
  });
});
