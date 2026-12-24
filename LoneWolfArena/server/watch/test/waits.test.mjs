// The checks of what runs out and of what waits: the free plan's day, tickets, the weekly copy, the name of the website;
// and the watch's own eyes.
import assert from 'node:assert/strict';
import { afterEach, describe, test } from 'node:test';
import { clock } from '../../test/helpers.mjs';
import { boughtName } from '../src/checks/domain.js';
import { DAY, HOUR, MIN, at, insertRow, json, quiet, tickets, world } from './helpers.mjs';

const NOW = at(27, '19:05');
afterEach(() => clock.restore());
const looks = async (w, id, now = NOW) => {
  clock.set(now);
  const r = await w.look(id, now);
  return [r.kind ? `${r.state} ${r.kind}` : r.state, r.n];
};

describe('what the free plan gives for a day', () => {
  const URL = 'https://api.cloudflare.com/client/v4/graphql';
  const KEYS = { CF_ACCOUNT: '0123456789abcdef0123456789abcdef', CF_READ: 'made up' };
  const used = (requests, rowsRead, rowsWritten) => (init) => {
    const { query } = JSON.parse(init.body);
    const sum = query.includes('workersInvocationsAdaptive') ? { requests } : { rowsRead, rowsWritten };
    return json(200, { data: { viewer: { accounts: [{ all: [{ sum }] }] } } });
  };
  test('requests, rows read, rows written: the fullest one is told', async () => {
    const w = world(KEYS);
    w.answers[URL] = used(79000, 1000000, 5000);
    assert.deepEqual(await looks(w, 'requests'), ['ok', { requests: 79000, reads: 1000000, writes: 5000, pct: 79 }]);
    w.answers[URL] = used(80000, 4250000, 5000);
    assert.deepEqual(await looks(w, 'requests'), ['bad reads', { requests: 80000, reads: 4250000, writes: 5000, pct: 85 }]);
    w.answers[URL] = used(81000, 0, 79000);
    assert.equal((await looks(w, 'requests'))[0], 'bad requests');
  });
  test('it asks for the day of the plan, which begins at 05:30 in India, and shows its key to nobody else', async () => {
    const w = world(KEYS);
    w.answers[URL] = used(1, 1, 1);
    await looks(w, 'requests', at(28, '03:00'));
    const asked = w.sent.map((s) => JSON.parse(s.init.body).variables);
    assert.deepEqual(asked, [
      { a: KEYS.CF_ACCOUNT, from: '2026-12-27T00:00:00Z', to: '2026-12-27T21:30:00.000Z' }, { a: KEYS.CF_ACCOUNT, day: '2026-12-27' }]);
    assert.ok(w.sent.every((s) => s.url === URL && s.init.headers.authorization === `Bearer ${KEYS.CF_READ}`));
  });
  test('nothing used yet, half an answer, none, no key, the paid plan', async () => {
    const w = world(KEYS);
    w.answers[URL] = () => json(200, { data: { viewer: { accounts: [{ all: [] }] } } });
    assert.deepEqual(await looks(w, 'requests'), ['ok', { requests: 0, reads: 0, writes: 0, pct: 0 }]);
    let n = 0;
    w.answers[URL] = (init) => (n++ ? json(400, { errors: [] }) : used(90000)(init));
    assert.equal((await looks(w, 'requests'))[0], 'bad requests', 'what it can read counts');
    n = 0;
    w.answers[URL] = (init) => (n++ ? json(400, { errors: [] }) : used(100)(init));
    assert.equal((await looks(w, 'requests'))[0], 'unknown half');
    w.answers[URL] = () => json(200, { data: null, errors: [{ message: 'not authorized' }] });
    assert.equal((await looks(w, 'requests'))[0], 'unknown no_answer');
    assert.equal((await looks(world(), 'requests'))[0], 'off no_key');
    assert.equal((await looks(world({ ...KEYS, PLAN: 'paid' }), 'requests'))[0], 'off no_limit');
  });
});

describe('players who wrote to us', () => {
  test('wait for a day, or many about the same', async () => {
    const w = world();
    const add = tickets(w);
    add({ since: NOW - 30 * HOUR, state: 'answered' });
    add({ since: NOW - 23 * HOUR });
    assert.deepEqual(await looks(w, 'tickets'), ['ok', { n: 1, h: 23, same: 1 }]);
    add({ since: NOW - 26 * HOUR });
    assert.deepEqual(await looks(w, 'tickets'), ['bad old', { n: 2, h: 26, same: 1 }]);
    for (let i = 0; i < 4; i++) add({ since: NOW - HOUR, topic: 'payment' });
    add({ since: NOW - HOUR, topic: 'payment', pid: 'player 5' });
    assert.deepEqual((await looks(w, 'tickets'))[1].same, 4, 'one player with two tickets is one');
    add({ since: NOW - HOUR, topic: 'payment' });
    assert.deepEqual(await looks(w, 'tickets'), ['bad many', { n: 8, h: 26, same: 5 }]);
  });
});

describe('the weekly copy', () => {
  const run = (w, n, started, state) => insertRow(w.copies, 'backup_runs', { run: n, day: '2026-12-20', started, state });
  test('fresh, old, only failed ones, none', async () => {
    const w = world();
    assert.equal((await looks(w, 'backup'))[0], 'bad none');
    run(w, 1, NOW - 9 * DAY, 'ok');
    run(w, 2, NOW - 2 * DAY, 'failed');
    assert.deepEqual(await looks(w, 'backup'), ['bad old', { days: 9 }]);
    run(w, 3, NOW - DAY, 'ok');
    run(w, 4, NOW - HOUR, 'started');
    assert.deepEqual(await looks(w, 'backup'), ['ok', { days: 1 }]);
    assert.equal((await looks(world({ BACKUP: undefined }), 'backup'))[0], 'off not_there');
  });
});

describe('the name of the website', () => {
  test('the name that was bought', () => {
    assert.equal(boughtName('play.example'), 'play.example');
    assert.equal(boughtName('www.play.example'), 'play.example');
    assert.equal(boughtName('www.play.co.in'), 'play.co.in');
    assert.equal(boughtName('www.play.in'), 'play.in');
  });
  test('how many days it is paid for', async () => {
    const w = world();
    assert.deepEqual(await looks(w, 'domain'), ['ok', { days: 338 }]);
    assert.deepEqual(w.asked, ['OUTSIDE GET https://rdap.org/domain/play.example']);
    assert.deepEqual(await looks(w, 'domain', Date.UTC(2027, 10, 11)), ['bad ends', { days: 20 }]);
    assert.deepEqual(await looks(w, 'domain', Date.UTC(2027, 11, 20)), ['bad ends', { days: 0 }]);
  });
  test('no answer, a registry that tells nobody, no name of our own', async () => {
    const w = world();
    const answer = (status) => { w.answers['https://rdap.org/domain/play.example'] = () => json(status, {}); };
    for (const [status, say] of [[429, 'unknown no_answer'], [500, 'unknown no_answer'], [200, 'unknown no_answer'], [403, 'off not_told'], [404, 'off not_told']]) {
      answer(status);
      assert.equal((await looks(w, 'domain'))[0], say, String(status));
    }
    assert.equal((await looks(world({ SITE_URL: 'https://wa-site.made-up.workers.dev' }), 'domain'))[0], 'off no_name');
    assert.equal((await looks(world({ SITE_URL: undefined }), 'domain'))[0], 'off no_address');
  });
});

describe('the watch sees', () => {
  test('a check that matters and cannot tell for half an hour is a trouble of its own', () => quiet(async (log) => {
    const w = world();
    clock.set(NOW);
    w.copies.broken = new Error('D1_ERROR: not there');
    w.db.broken = new Error('D1_ERROR: not there');
    for (let m = 0; m < 30; m += 5) await w.run(NOW + m * MIN);
    assert.equal(w.says('eyes'), 'ok');
    assert.equal(w.says('rooms'), 'unknown error');
    assert.equal(w.says('login'), 'bad down', '(the accounts server cannot look anybody up either)');
    await w.run(NOW + 30 * MIN);
    assert.equal(w.says('eyes'), 'bad blind');
    assert.ok(log.includes('error: wa-watch: rooms: D1_ERROR: not there'), 'the log says why');
    w.db.broken = null;
    for (const m of [35, 40, 45]) await w.run(NOW + m * MIN);
    assert.equal(w.says('rooms'), 'ok');
    assert.equal(w.says('ledger'), 'ok');
    assert.equal(w.says('backup'), 'unknown error');
    assert.equal(w.says('eyes'), 'ok', 'one that matters less may be blind for a day');
  }));
});
