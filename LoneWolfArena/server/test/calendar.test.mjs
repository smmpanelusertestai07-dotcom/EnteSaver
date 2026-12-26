// THE CALENDAR (src/calendar.js): the free cup of every evening, made by the cron, each once.
import { after, before, test } from 'node:test';
import assert from 'node:assert/strict';
import { AHEAD, WEEK, evenings, fillCalendar } from '../src/calendar.js';
import { sweepCups } from '../src/cups.js';
import { cupWorld } from './cup_kit.mjs';
import { MIN, clock, makeKeys, players, q, setCfg, sweep } from './helpers.mjs';

const HOUR = 60 * MIN;
const DAY = 24 * HOUR;
const FRIDAY = Date.UTC(2027, 0, 1, 6, 30);      // Friday 1 January 2027, 12:00 in India
const india = (t) => new Date(t + 330 * MIN).toISOString().slice(0, 16).replace('T', ' ');

before(async () => {
  clock.set(FRIDAY);
  await makeKeys(20);
});
after(() => clock.restore());
const world = (t, cfg = {}) => {
  clock.set(FRIDAY);
  t.after(() => clock.set(FRIDAY));
  return cupWorld({ calendar: true, ...cfg });
};
const rows = (w) => q(w.env, 'SELECT * FROM cups ORDER BY start');

test('a week of evenings in India: a knock-out on Monday, Wednesday, Friday and Saturday, a league on the others', async () => {
  const seen = new Map();
  for (let d = 0; d < 7; d++) for (const c of await evenings(FRIDAY + d * DAY)) seen.set(c.cid, c);
  const week = [...seen.values()].sort((a, b) => a.start - b.start).slice(0, 7);
  assert.deepEqual(week.map((c) => [india(c.start), c.name, c.kind, c.most, c.kind === 'league' ? (c.ends - c.start) / MIN : c.ends]), [
    ['2027-01-01 22:00', 'FRIDAY CUP', 'knockout', 8, 0],
    ['2027-01-02 22:00', 'SATURDAY CUP', 'knockout', 16, 0],
    ['2027-01-03 21:00', 'SUNDAY LEAGUE', 'league', 64, 90],
    ['2027-01-04 22:00', 'MONDAY CUP', 'knockout', 8, 0],
    ['2027-01-05 22:00', 'TUESDAY LEAGUE', 'league', 32, 60],
    ['2027-01-06 22:00', 'WEDNESDAY CUP', 'knockout', 8, 0],
    ['2027-01-07 22:00', 'THURSDAY LEAGUE', 'league', 32, 60],
  ]);
  for (const c of week) assert.deepEqual([c.entry, c.least], [0, 4], 'free, from 4 players on');
  assert.ok(week.every((c) => /^[0-9a-f]{16}$/.test(c.cid)));
  assert.equal(WEEK.length, 7);
});

test('three days ahead, and never one that begins in less than ten minutes', async () => {
  const at = async (t) => (await evenings(t)).map((c) => india(c.start).slice(5, 10));
  assert.deepEqual(await at(FRIDAY), ['01-01', '01-02', '01-03']);
  assert.deepEqual(await at(FRIDAY + 10 * HOUR - 10 * MIN), ['01-01', '01-02', '01-03'], '21:50');
  assert.deepEqual(await at(FRIDAY + 10 * HOUR - 9 * MIN), ['01-02', '01-03'], '21:51: too late for this evening');
  assert.deepEqual(await at(FRIDAY + 10 * HOUR), ['01-02', '01-03', '01-04'], '22:00: the one of Monday is three days away');
  for (const c of await evenings(FRIDAY)) assert.ok(c.start <= FRIDAY + AHEAD);
});

test('the day changes at midnight in India, not in Greenwich', async () => {
  const midnight = Date.UTC(2027, 0, 1, 18, 30);       // 00:00 on Saturday in India, still Friday in Greenwich
  assert.equal((await evenings(midnight - MIN))[0].name, 'SATURDAY CUP');
  assert.equal((await evenings(midnight + MIN))[0].name, 'SATURDAY CUP');
  assert.equal((await evenings(midnight - MIN))[0].cid, (await evenings(midnight + MIN))[0].cid, 'the same cup');
  assert.equal(india((await evenings(midnight + MIN))[0].start), '2027-01-02 22:00');
});

test('made once, whoever runs and however often; a cup that is there is never changed', async (t) => {
  const w = world(t);
  assert.equal(await fillCalendar(w.env, Date.now()), 3);
  const first = rows(w);
  assert.equal(await fillCalendar(w.env, Date.now()), 0);
  clock.add(5 * MIN);
  await Promise.all([fillCalendar(w.env, Date.now()), fillCalendar(w.env, Date.now())]);
  assert.deepEqual(rows(w), first);
  clock.set(FRIDAY + 10 * HOUR + MIN);
  assert.equal(await fillCalendar(w.env, Date.now()), 1, 'the next evening');
  assert.deepEqual(rows(w).map((c) => c.name), ['FRIDAY CUP', 'SATURDAY CUP', 'SUNDAY LEAGUE', 'MONDAY CUP']);
});

test('off by default, and nothing without the page CUPS; a date to skip; one called off stays off', async (t) => {
  let w = world(t, { calendar: false });
  assert.equal(await fillCalendar(w.env, Date.now()), 0);
  w = world(t, { cups: false });
  assert.equal(await fillCalendar(w.env, Date.now()), 0);
  assert.equal(rows(w).length, 0);
  w = world(t, { calendar_skip: '2027-01-02' });
  assert.equal(await fillCalendar(w.env, Date.now()), 2);
  assert.deepEqual(rows(w).map((c) => india(c.start).slice(0, 10)), ['2027-01-01', '2027-01-03']);
  w.env.DB.db.prepare("UPDATE cups SET state = 'off', why = 'admin', ended = ? WHERE name = 'SUNDAY LEAGUE'").run(Date.now());
  assert.equal(await fillCalendar(w.env, Date.now()), 0);
  assert.deepEqual(rows(w).map((c) => c.state), ['open', 'off']);
});

test('before migration 0026 there are no cups, and the cron goes on', async (t) => {
  const w = world(t);
  for (const x of ['cup_book', 'cup_games', 'cup_players', 'cups']) w.env.DB.db.exec(`DROP TABLE ${x}`);
  assert.equal(await fillCalendar(w.env, Date.now()), 0);
  await sweep(w.env);
});

test('the cron makes the evening, the players find it in the list, and it runs like one made by hand', async (t) => {
  const w = world(t);
  await sweep(w.env);
  const ps = await players(w.env, 10);
  const { list } = await w.list(ps[0]);
  assert.deepEqual(list.map((c) => [c.name, c.n, c.most, c.entry, c.phase]), [
    ['FRIDAY CUP', 0, 8, 0, 'sign'], ['SATURDAY CUP', 0, 16, 0, 'sign'], ['SUNDAY LEAGUE', 0, 64, 0, 'sign'],
  ]);
  const cid = list[0].cid;
  await w.join(cid, ...ps);
  const full = (await w.list(ps[9])).list[0];
  assert.deepEqual([full.n, full.waiting, full.me], [8, 2, 'wait'], 'full: the next ones wait');
  clock.set(FRIDAY + 10 * HOUR - 14 * MIN);
  for (const p of ps.slice(0, 6)) assert.equal((await w.do(p, cid, 'check')).status, 200);
  clock.set(FRIDAY + 10 * HOUR);
  await sweepCups(w.env, Date.now());
  assert.deepEqual([w.cup(cid).state, w.cup(cid).players], ['run', 6]);
  setCfg(w.env, 'calendar', false);
  clock.add(MIN);
  await sweep(w.env);
  assert.equal(rows(w).length, 3, 'off: no new one, and those that are there go on');
});
