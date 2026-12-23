// One run: what is due, how a look becomes a row, that no check stops another, and what a run costs.
import assert from 'node:assert/strict';
import { afterEach, describe, test } from 'node:test';
import { clock } from '../../test/helpers.mjs';
import { CHECKS } from '../src/checks/all.js';
import worker from '../src/index.js';
import { due, momentOf } from '../src/run.js';
import { bad, blind, off, ok } from '../src/say.js';
import { next } from '../src/state.js';
import { DAY, HOUR, MIN, accounts, at, dayOf, insertRow, quiet, rowsOf, world } from './helpers.mjs';

const NOW = at(27, '19:05');
afterEach(() => clock.restore());

describe('a look becomes a row', () => {
  const after = (...looks) => looks.reduce((was, r, i) => next('x', was, r, NOW + i * 5 * MIN), undefined);
  const facts = (r) => [r.state, r.kind, r.bad_n, r.bad_kind, r.bad_since ? (r.bad_since - NOW) / MIN : 0, r.ok_n, r.dark ? (r.dark - NOW) / MIN : null];
  test('bad ones in a row are counted; a good one ends them', () => {
    assert.deepEqual(facts(after(ok())), ['ok', '', 0, '', 0, 2, null]);
    assert.deepEqual(facts(after(ok(), bad('down'))), ['bad', 'down', 1, 'down', 5, 0, null]);
    assert.deepEqual(facts(after(ok(), bad('down'), bad('down'))), ['bad', 'down', 2, 'down', 5, 0, null]);
    assert.deepEqual(facts(after(ok(), bad('down'), bad('down'), ok())), ['ok', '', 0, '', 0, 1, null]);
    assert.deepEqual(facts(after(bad('down'), off('gone'))), ['off', 'gone', 0, '', 0, 1, null]);
  });
  test('another trouble begins anew, but the thing stays bad', () => {
    assert.deepEqual(facts(after(bad('slow'), bad('down'))), ['bad', 'down', 2, 'down', 5, 0, null]);
  });
  test('"cannot tell" is neither: the count goes on after it, and what was kept stays kept', () => {
    assert.deepEqual(facts(after(bad('down'), blind('error'))), ['unknown', 'error', 1, 'down', 0, 0, 5]);
    assert.deepEqual(facts(after(bad('down'), blind('error'), blind('late'), bad('down'))), ['bad', 'down', 2, 'down', 0, 0, null]);
    assert.deepEqual(facts(after(ok(), blind('error'), blind('error'))), ['unknown', 'error', 0, '', 0, 2, 5]);
    assert.equal(after({ ...ok(), keep: { n: 7 } }, blind('error'), ok()).keep, '{"n":7}');
  });
});

describe('what is due', () => {
  const c = (id, every, more) => ({ id, every, ...more });
  const seen = (min, more = {}) => ({ at: NOW - min * MIN, state: 'ok', bad_n: 0, ok_n: 9, ...more });
  const ids = (checks, rows) => due(checks, new Map(Object.entries(rows)), NOW).map((x) => x.id);
  test('the ones of every run in every run, but not twice in the same', () => {
    assert.deepEqual(ids([c('a', 5), c('b', 5), c('z', 5, { last: true })], { b: seen(5) }), ['a', 'b']);
    assert.deepEqual(ids([c('a', 5), c('b', 5)], { a: seen(4.9), b: seen(0) }), ['a'], 'a run that began a little early, and one that began twice');
  });
  test('three of the others at most, the latest first', () => {
    const slow = [c('h', 60), c('q', 15), c('d', 1440), c('n', 60), c('m', 30)];
    assert.deepEqual(ids(slow, { h: seen(61), q: seen(45), d: seen(1500), n: seen(59), m: seen(120) }), ['m', 'q', 'd']);
    assert.deepEqual(ids(slow, { h: seen(61), q: seen(5), d: seen(1500), m: seen(5) }), ['n', 'd', 'h'], 'one that never looked before all');
  });
  test('one bad look, or the first good one after a trouble, is not sure: again in the next run', () => {
    const slow = [c('h', 60)];
    assert.deepEqual(ids(slow, { h: seen(5, { state: 'bad', bad_n: 1, ok_n: 0 }) }), ['h']);
    assert.deepEqual(ids(slow, { h: seen(5, { state: 'bad', bad_n: 2, ok_n: 0 }) }), []);
    assert.deepEqual(ids(slow, { h: seen(5, { ok_n: 1 }) }), ['h']);
  });
  test('one that could not tell does not wait for its day', () => {
    const blindOnes = { d: seen(61, { state: 'unknown' }), m: seen(16, { state: 'unknown' }) };
    assert.deepEqual(ids([c('d', 1440), c('m', 60, { must: true })], blindOnes), ['m', 'd']);
    assert.deepEqual(ids([c('d', 1440), c('m', 60)], { ...blindOnes, d: seen(59, { state: 'unknown' }) }), []);
  });
});

describe('a run', () => {
  test('one that throws, one that never answers and one that is late do not stop the others', () => quiet(async (log) => {
    const w = world();
    w.o.checks = [
      { id: 'throws', every: 5, look: async () => { throw new Error('x'.repeat(500)); } },
      { id: 'now', every: 5, look() { throw new Error('at once'); } },
      { id: 'silent', every: 5, look: () => new Promise(() => {}) },
      { id: 'asks', every: 5, asks: true, look: async (cx) => { await cx.ask('RELAY', '/status'); return { ...ok({ n: 1 }), ms: 12 }; } },
    ];
    w.o.lookMs = 1000;
    const { looked } = await w.run(NOW);
    assert.deepEqual(looked, ['throws', 'now', 'silent', 'asks']);
    assert.deepEqual(['throws', 'now', 'silent', 'asks'].map((id) => w.says(id)), ['unknown error', 'unknown error', 'unknown late', 'ok']);
    assert.equal(w.row('asks').ms, 12);
    assert.equal(log.length, 2);
    assert.ok(log.every((l) => l.length < 260));
  }));

  test('runs that all begin at once, one twice or many after a silence, are one', async () => {
    const w = world();
    const n = async (...times) => (await Promise.all(times.map((t) => w.run(t, 'relay')))).map((r) => r.looked.length).join('');
    assert.equal(await n(NOW, NOW), '10');
    const came = NOW + 40 * MIN + 1234;
    assert.equal(await n(...[1, 2, 3, 4, 5, 6, 7, 8].map((i) => momentOf(NOW + i * 5 * MIN, came))), '10000000', 'eight that waited for forty minutes');
    assert.equal(await n(NOW + 45 * MIN), '1', 'and the next one looks again');
    assert.deepEqual(rowsOf(w.own, 'SELECT looks FROM speeds'), [{ looks: 3 }]);
  });

  test('a table that is not there is nothing to see, but never good where it must be there', async () => {
    const w = world();
    const look = (cx) => cx.money.ask(['SELECT n FROM no_such_table']);
    w.o.checks = [{ id: 'may', every: 5, look }, { id: 'must', every: 5, must: true, look }, { id: 'other', every: 5, look: async (cx) => ok((await cx.money.ask(['SELECT 1 AS n']))[0][0]) }];
    await w.run(NOW);
    assert.deepEqual(['may', 'must', 'other'].map((id) => w.says(id)), ['off not_there', 'unknown not_there', 'ok']);
  });

  test('all checks have their own name, words for each trouble, and look in turn', async () => {
    assert.equal(new Set(CHECKS.map((c) => c.id)).size, CHECKS.length);
    for (const c of CHECKS) {
      assert.match(c.id, /^[a-z]+$/);
      assert.ok(c.every >= 5 && c.every % 5 === 0, c.id);
      assert.ok(c.over && Object.keys(c.says).length > 0, c.id);
      for (const [kind, words] of Object.entries(c.says)) assert.ok(/^[a-z_]+$/.test(kind) && words.length === 3 && words.every((s) => /[.]$/.test(s)), `${c.id} ${kind}`);
      for (const list of [c.must, c.night]) if (Array.isArray(list)) for (const k of list) assert.ok(c.says[k], `${c.id} ${k}`);
      for (const other of c.after ?? []) assert.ok(CHECKS.some((x) => x.id === other), `${c.id} after ${other}`);
    }
  });

  test('within an hour every check has looked, and everything is well or not set up', async () => {
    const w = world();
    accounts(w, 5, { created: NOW - 2 * DAY, coins: 30 });
    w.copies.db.exec(`INSERT INTO backup_runs (run, day, started, state) VALUES (1, '2026-12-26', ${NOW - DAY}, 'ok')`);
    clock.set(NOW);
    for (let m = 0; m <= 40; m += 5) await w.run(NOW + m * MIN);
    const rows = rowsOf(w.own, 'SELECT id, state, kind FROM checks');
    assert.deepEqual(rows.map((r) => r.id).sort(), CHECKS.map((c) => c.id).sort());
    assert.deepEqual(rows.filter((r) => r.state !== 'ok').map((r) => `${r.id} ${r.state} ${r.kind}`).sort(),
      ['machine off no_machine', 'requests off no_key', 'searches off not_there', 'tickets off not_there'].filter((l) => rows.some((r) => l.startsWith(`${r.id} ${r.state}`))));
  });

  test('a check that a new version no longer has is forgotten: nobody would ever see it get well', async () => {
    const w = world();
    const old = { id: 'old', state: 'bad', kind: 'down', at: NOW - DAY, since: NOW - 2 * DAY, bad_n: 9, bad_kind: 'down', bad_since: NOW - 2 * DAY };
    insertRow(w.own, 'checks', old);
    insertRow(w.own, 'checks', { ...old, id: 'dark', state: 'unknown', kind: 'late', bad_n: 0, dark: NOW - 2 * DAY });
    insertRow(w.own, 'troubles', { id: 'old', kind: 'down', since: NOW - 2 * DAY, told: NOW - DAY, heard: 1 });
    const { rows } = await w.run(NOW);
    assert.deepEqual([rows.has('old'), rows.has('dark'), w.says('eyes')], [false, false, 'ok']);
    assert.deepEqual(rowsOf(w.own, "SELECT id FROM checks WHERE id IN ('old', 'dark')"), []);
    assert.deepEqual(rowsOf(w.own, 'SELECT id, heard, over FROM troubles'), [{ id: 'old', heard: 0, over: NOW }]);
  });

  test('how often and how fast an address answered is kept for the day', async () => {
    const w = world();
    const real = world();
    w.answers.RELAY = (req) => { w.time += 100; return real.env.RELAY.fetch(req); };
    await w.run(NOW, 'relay', 'rooms');
    w.answers.RELAY = (req) => { w.time += 300; return real.env.RELAY.fetch(req); };
    await w.run(NOW + 5 * MIN, 'relay', 'rooms');
    w.answers.RELAY = () => { throw new TypeError('gone'); };
    await w.run(NOW + 10 * MIN, 'relay', 'rooms');
    assert.deepEqual(rowsOf(w.own, 'SELECT * FROM speeds'), [{ day: dayOf(NOW), id: 'relay', looks: 3, bad: 1, ms_n: 2, ms_sum: 400, ms_max: 300 }]);
  });

  test('its calls stay far under the 50 of the free plan, on the worst day too', async () => {
    const most = async (w) => {
      let n = 0;
      clock.set(NOW);
      for (let m = 0; m <= 60; m += 5) {
        await quiet(() => w.run(NOW + m * MIN));
        const run = JSON.parse(rowsOf(w.own, "SELECT v FROM marks WHERE k = 'run'")[0].v);
        n = Math.max(n, run.asked + run.calls);
      }
      return n;
    };
    assert.ok(await most(world()) <= 25);
    const w = world({ MATCH_NODE_URL: 'https://match.example', CF_ACCOUNT: '0'.repeat(32), CF_READ: 'x' });
    for (const name of ['API', 'RELAY', 'PAY', 'MATCH', 'https://play.example/', 'https://play.example/get', 'https://match.example/v1/mm', 'https://match.example/house/well']) w.answers[name] = () => { throw new TypeError('gone'); };
    assert.ok(await most(w) <= 40, 'every address asked twice, every table missing');
  });
});

describe('the handlers', () => {
  test('whoever comes finds nothing here', async () => {
    const w = world();
    for (const path of ['/', '/status', '/numbers', '/ok', '/ok/']) {
      const res = await worker.fetch(new Request(`https://wa-watch.example${path}`), w.env);
      assert.equal(res.status, 404, path);
    }
    assert.deepEqual(w.asked, []);
  });
  test('the cron runs the watch at its own time, and a run that fails does not throw', () => quiet(async (log) => {
    const w = world({ SITE_URL: undefined, API: undefined });
    clock.set(NOW + 3 * MIN);
    await worker.scheduled({ cron: '*/5 * * * *', scheduledTime: NOW }, w.env, { waitUntil() {} });
    assert.equal(w.row('relay').at, NOW);
    assert.match(log.join('\n'), /not well: .*api not_there/);
    await worker.scheduled({ scheduledTime: NOW }, { ...w.env, WATCH: undefined }, {});
    assert.match(log.at(-1), /^error: wa-watch: the run failed/);
  }));
  test('a run that comes much later than its time goes by the clock', async () => {
    assert.deepEqual([-0.01, 0, 3.9, 4, 40].map((late) => (momentOf(NOW, NOW + late * MIN) - NOW) / MIN), [0, 0, 0, 4, 40]);
    assert.equal(momentOf(undefined, NOW), NOW, 'and one without a time of its own');
    const w = world({ SITE_URL: undefined });
    clock.set(NOW + 40 * MIN);
    await quiet(() => worker.scheduled({ scheduledTime: NOW }, w.env, {}));
    assert.equal(w.row('relay').at, NOW + 40 * MIN, 'when it really looked');
  });
  test('an hour between two runs is made up for', async () => {
    const w = world();
    await w.run(NOW, 'relay', 'orphans');
    await w.run(NOW + 3 * HOUR, 'relay', 'orphans');
    assert.equal(w.row('orphans').at, NOW + 3 * HOUR);
  });
});
