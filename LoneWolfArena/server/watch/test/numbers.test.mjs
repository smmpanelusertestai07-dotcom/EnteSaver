// GET /numbers: the totals and the state of all checks for the agent, behind a secret of its own, and nothing about a
// person. And everything else this Worker is asked for: 404.
import assert from 'node:assert/strict';
import { afterEach, describe, test } from 'node:test';
import { clock } from '../../test/helpers.mjs';
import { CHECKS } from '../src/checks/all.js';
import worker from '../src/index.js';
import { DAY, HOUR, MIN, accounts, at, dayOf, json, match, quiet, rowsOf, world } from './helpers.mjs';

afterEach(() => clock.restore());
const NOW = at(27, '19:05');
const KEY = 'made-up-key-of-a-test-'.padEnd(40, '0');
const get = (w, path = '/numbers', headers = { 'x-watch-key': KEY }, method = 'GET') => worker.fetch(new Request(`https://wa-watch.example${path}`, { method, headers }), w.env);
const numbers = async (w, now) => { clock.set(now); return (await get(w)).json(); };

describe('who gets them', () => {
  test('404 without the secret set, with a short one, with another one, in the address, or asked in another way', async () => {
    const w = world({ NUMBERS_KEY: KEY });
    clock.set(NOW);
    const asked = w.own.calls;
    const no = async (res, what) => assert.deepEqual([(await res).status, await (await res).text()], [404, 'Not found\n'], what);
    await no(get({ env: { ...w.env, NUMBERS_KEY: undefined } }), 'not set');
    await no(get({ env: { ...w.env, NUMBERS_KEY: KEY.slice(0, 31) } }, '/numbers', { 'x-watch-key': KEY.slice(0, 31) }), 'too short to be one');
    await no(get({ env: { ...w.env, NUMBERS_KEY: `${KEY} ${KEY}` } }, '/numbers', { 'x-watch-key': `${KEY} ${KEY}` }), 'two words are none');
    await no(get(w, '/numbers', {}), 'none given');
    await no(get(w, '/numbers', { 'x-watch-key': `${KEY.slice(0, -1)}1` }), 'another');
    await no(get(w, `/numbers?key=${KEY}`, {}), 'in the address');
    await no(get(w, `/numbers/${KEY}`, {}), 'in the address');
    await no(get(w, '/numbers', undefined, 'POST'), 'POST');
    await no(get({ env: { ...w.env, OK_WORD: KEY, NUMBERS_KEY: undefined } }), 'the word of the alarm is not this secret');
    assert.equal(w.own.calls, asked, 'and the database is not asked');
  });
  test('GET / and everything else is 404, with the secret too', async () => {
    const w = world({ NUMBERS_KEY: KEY });
    for (const path of ['/', '/index.html', '/robots.txt', '/favicon.ico', '/admin', '/numbers/', '/Numbers', '/checks', '//numbers']) assert.equal((await get(w, path)).status, 404, path);
  });
});

describe('what they hold', () => {
  test('the nights of the last 35 days, what is marked, every check, the troubles, the speeds, the last run, which settings are there', () => quiet(async () => {
    const w = world({ NUMBERS_KEY: KEY, OK_WORD: 'a-word-of-a-test-0' });
    accounts(w, 9, { created: at(27, '10:00') });
    match(w, at(27, '12:00'));
    clock.set(NOW);
    await w.run(NOW);
    w.answers.RELAY = () => json(500, {});
    for (const t of [at(28, '00:00'), at(28, '00:05'), at(28, '00:35')]) { clock.set(t); await w.run(t); }
    const today = dayOf(at(28));
    const keep = (day, k, v, mark) => w.own.db.prepare('INSERT INTO nights (day, k, v, mark, at) VALUES (?, ?, ?, ?, 0)').run(day, k, v, mark);
    keep(today - 35, 'players', 5, 'ok');
    keep(today - 35, 'back7', null, 'missing');
    keep(today - 36, 'players', 6, 'ok');
    const n = await numbers(w, at(28, '00:36'));
    assert.deepEqual([n.ok, n.at, n.day], [true, at(28, '00:36'), today]);
    assert.deepEqual(Object.keys(n.nights), [String(today - 35), String(today - 1)]);
    assert.deepEqual(n.nights[today - 35], { back7: null, players: 5 });
    assert.deepEqual(n.marked, { [today - 35]: { back7: 'missing' } });
    assert.deepEqual([n.nights[today - 1].players, n.nights[today - 1].new, n.nights[today - 1]['matches.1']], [9, 9, 1]);
    assert.deepEqual(Object.keys(n.checks).sort(), rowsOf(w.own, 'SELECT id FROM checks ORDER BY id').map((r) => r.id));
    assert.deepEqual([n.checks.relay.state, n.checks.relay.kind, n.checks.relay.bad_since], ['bad', 'down', at(28, '00:00')]);
    assert.deepEqual([n.checks.ledger.state, n.checks.ledger.n.accounts], ['ok', 9]);
    assert.deepEqual(n.troubles, [{ id: 'relay', kind: 'down', since: at(28, '00:00'), told: 0, heard: 0, over: 0 }]);
    const relay = n.speeds.find((s) => s.id === 'relay' && s.day === today);
    assert.deepEqual([relay.looks, relay.bad], [3, 3]);
    assert.equal(n.marks.run.at, at(28, '00:35'));
    assert.equal(n.marks.night.first, today - 1);
    assert.deepEqual(n.set, ['SITE_URL', 'MATCH', 'OK_WORD'], 'names, never a value');
  }));
  test('before the first run it is empty, not an error', async () => {
    const n = await numbers(world({ NUMBERS_KEY: KEY }), NOW);
    assert.deepEqual([n.ok, n.nights, n.marked, n.checks, n.troubles, n.speeds, n.marks], [true, {}, {}, {}, [], [], {}]);
  });
  test('nothing about a person: numbers, and words of the watch itself', () => quiet(async () => {
    const w = world({ NUMBERS_KEY: KEY });
    accounts(w, 3, { created: at(26, '10:00'), coins: 77 });
    for (let t = NOW; t < NOW + 6 * HOUR; t += 10 * MIN) { clock.set(t); await w.run(t); }
    clock.set(NOW + 6 * HOUR);
    const text = await (await get(w)).text();
    for (const r of rowsOf(w.db, 'SELECT id, name FROM accounts')) assert.ok(!text.includes(r.id) && !text.includes(r.name));
    assert.ok(!text.includes(KEY) && !text.includes('example'));
    const words = [];
    const walk = (v) => { if (typeof v === 'string') words.push(v); else if (v && typeof v === 'object') for (const [k, x] of Object.entries(v)) { words.push(k); walk(x); } };
    walk(JSON.parse(text));
    for (const s of words) assert.match(s, /^[A-Za-z0-9_.-]{0,24}$/);
    assert.ok(CHECKS.every((c) => words.includes(c.id)));
  }));
  test('not to be kept or shown by anybody', async () => {
    clock.set(NOW);
    const res = await get(world({ NUMBERS_KEY: KEY }));
    assert.deepEqual([res.status, res.headers.get('cache-control'), res.headers.get('content-type'), res.headers.get('x-robots-tag')], [200, 'no-store', 'application/json; charset=utf-8', 'noindex']);
  });
});

describe('a minute', () => {
  test('one answer is good for a minute, then the database is asked again', async () => {
    const w = world({ NUMBERS_KEY: KEY });
    const first = await numbers(w, NOW);
    const asked = w.own.calls;
    assert.equal((await numbers(w, NOW + MIN - 1)).at, first.at);
    assert.equal(w.own.calls, asked);
    assert.equal((await numbers(w, NOW + MIN)).at, NOW + MIN);
    assert.ok(w.own.calls > asked);
    assert.equal((await numbers(world({ NUMBERS_KEY: KEY }), NOW + 2)).at, NOW + 2, 'of another database it knows nothing');
  });
  test('one statement a table, and only the days it shows', async () => {
    const w = world({ NUMBERS_KEY: KEY });
    const keep = w.own.db.prepare(`INSERT INTO nights (day, k, v, mark, at) VALUES (?, ?, 1, 'ok', 0)`);
    for (let d = 1; d <= 400; d++) for (let i = 0; i < 60; i++) keep.run(dayOf(NOW) - d, `k${i}`);
    const n = await numbers(w, NOW);
    assert.equal(Object.keys(n.nights).length, 35);
    assert.ok(JSON.stringify(n).length < 40000);
    assert.equal(Object.keys(n.nights).map(Number).sort()[0], dayOf(NOW - 35 * DAY));
  });
  test('its own database does not answer: 503, and the next one asks again', () => quiet(async (log) => {
    const w = world({ NUMBERS_KEY: KEY });
    const real = w.own.batch.bind(w.own);
    w.own.batch = async () => { throw new Error('D1_ERROR: busy'); };
    clock.set(NOW);
    const res = await get(w);
    assert.deepEqual([res.status, await res.json()], [503, { ok: false, err: 'memory' }]);
    assert.match(log[0], /\/numbers: D1_ERROR: busy/);
    w.own.batch = real;
    assert.equal((await numbers(w, NOW + 1)).ok, true);
  }));
});
