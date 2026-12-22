// CRASHES (src/crashes.js): the crash database of wa-diag (the binding DIAG) read through the panel's
// API, reports put in through wa-diag's own handler; a group's state changed once per op, with one
// audit row; the page without the binding (CRASH SERVER NOT SET UP).
import { describe, test } from 'node:test';
import assert from 'node:assert/strict';
import { Browser, adminEnv, logRows, loggedIn, newOp } from './helpers.mjs';
import { DIAG_IP_KEY, DIAG_RULES, diagDb, report, send } from '../../diag/test/helpers.mjs';
import { PAGE } from '../src/db.js';
import { COUNT_MAX } from '../src/crashes.js';
import { D1Shim } from '../../test/helpers.mjs';
import { DAY } from '../../src/config.js';
import { istDate } from '../../src/util.js';

const HASH = (i) => i.toString(16).padStart(16, '0');
const MARKUP = '<img src=x onerror=alert(1)>';

function crashEnv() {
  return adminEnv({ DIAG: diagDb() });
}

let ipN = 0;
// a report through wa-diag (its checks, scrub and caps), from an address of its own
async function post(env, o = {}, now = Date.now()) {
  ipN++;
  const r = await send({ DIAG: env.DIAG, DIAG_IP_KEY, DIAG_RULES }, report(o), { now, ip: `198.51.${(ipN >> 8) & 255}.${ipN & 255}` });
  assert.equal(r.status, 200, JSON.stringify(r.body));
  assert.equal(r.body.kept, true);
}

// a group and its counts straight into the crash database (lists bigger than wa-diag's day cap)
function putGroup(env, hash, o = {}) {
  const g = { kind: 'exception', type: `Error${hash.slice(-4)}`, top: 'A.B', first_at: 1, last_at: 1, total: 1, first_code: 30, last_code: 30, state: 'new', fixed_in: 0, back: 0, note: '', ...o };
  env.DIAG.db
    .prepare('INSERT INTO crash_groups (hash, kind, type, top, first_at, last_at, total, first_code, last_code, state, fixed_in, back, note) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)')
    .run(hash, g.kind, g.type, g.top, g.first_at, g.last_at, g.total, g.first_code, g.last_code, g.state, g.fixed_in, g.back, g.note);
}

function putHit(env, hash, day, code, n) {
  env.DIAG.db.prepare('INSERT INTO crash_hits (hash, day, code, n) VALUES (?, ?, ?, ?)').run(hash, day, code, n);
}

const groupRow = (env, hash) => ({ ...env.DIAG.db.prepare('SELECT state, fixed_in, back, note FROM crash_groups WHERE hash = ?').get(hash) });

// every page of a list, through its cursors
async function walk(b, view) {
  const pages = [];
  let after;
  for (let i = 0; i < 20; i++) {
    const r = await b.get('crashes', after ? { view, after } : { view });
    assert.equal(r.status, 200, JSON.stringify(r.body));
    pages.push(r.body);
    if (!r.body.next) return pages;
    after = r.body.next;
  }
  throw new Error('the list did not end');
}

describe('CRASHES: login and the binding', () => {
  test('every crash route needs a login', async () => {
    const env = crashEnv();
    const b = new Browser(env);
    assert.equal((await b.get('crashes')).status, 401);
    assert.equal((await b.get('crash', { hash: HASH(1) })).status, 401);
    assert.equal((await b.post('crash/state', { hash: HASH(1), state: 'ignored', op: newOp() })).status, 401);
  });

  test('without the DIAG binding, or with a database that has no tables yet: {off: true} to read, 503 to change, nothing written', async () => {
    for (const env of [adminEnv(), adminEnv({ DIAG: new D1Shim() })]) {
      const b = await loggedIn(env);
      for (const [name, params] of [['crashes', undefined], ['crashes', { view: 'all' }], ['crashes', { after: 'b' }], ['crash', { hash: HASH(1) }]]) {
        const r = await b.get(name, params);
        assert.equal(r.status, 200, name);
        assert.deepEqual(r.body, { ok: true, off: true }, name);
      }
      const r = await b.post('crash/state', { hash: HASH(1), state: 'ignored', op: newOp() });
      assert.equal(r.status, 503);
      assert.equal(r.body.err, 'off');
      assert.deepEqual(logRows(env, 'crash_state'), []);
    }
  });

  test('bad input is refused before anything is read', async () => {
    const env = crashEnv();
    const b = await loggedIn(env);
    assert.equal((await b.get('crashes', { view: 'old' })).body.field, 'view');
    assert.equal((await b.get('crashes', { after: 'x1' })).body.field, 'cursor');
    assert.equal((await b.get('crash', { hash: 'ABCDEF0123456789' })).body.field, 'hash');
    assert.equal((await b.get('crash')).body.field, 'hash');
    putGroup(env, HASH(1));
    const cases = [
      [{ hash: HASH(1).slice(1), state: 'ignored' }, 'hash'],
      [{ hash: HASH(1), state: 'gone' }, 'state'],
      [{ hash: HASH(1), state: 'fixed' }, 'fixed_in'],
      [{ hash: HASH(1), state: 'fixed', fixed_in: 0 }, 'fixed_in'],
      [{ hash: HASH(1), state: 'fixed', fixed_in: '34' }, 'fixed_in'],
      [{ hash: HASH(1), state: 'fixed', fixed_in: 1000001 }, 'fixed_in'],
      [{ hash: HASH(1), state: 'ignored', note: 'x'.repeat(201) }, 'note'],
      [{ hash: HASH(1), state: 'ignored', note: 'two\nlines' }, 'note'],
    ];
    for (const [body, field] of cases) {
      const r = await b.post('crash/state', { ...body, op: newOp() });
      assert.equal(r.status, 400, JSON.stringify(body));
      assert.equal(r.body.field, field, JSON.stringify(body));
    }
    assert.equal((await b.post('crash/state', { hash: HASH(1), state: 'ignored', op: 'short' })).body.field, 'op');
    assert.deepEqual(groupRow(env, HASH(1)), { state: 'new', fixed_in: 0, back: 0, note: '' });
    assert.deepEqual(logRows(env, 'crash_state'), []);
  });
});

describe('CRASHES: the list and one crash', () => {
  test('reports from wa-diag: the most in the last 7 days first, then the rest; counts per state; versionCodes', async () => {
    const env = crashEnv();
    const b = await loggedIn(env);
    const now = Date.now();
    await post(env, { hash: HASH(0xa), type: 'IndexOutOfRangeException', code: 33 });
    await post(env, { hash: HASH(0xa), type: 'IndexOutOfRangeException', code: 34 });
    await post(env, { hash: HASH(0xa), type: 'IndexOutOfRangeException', code: 34 });
    await post(env, { hash: HASH(0xb), type: 'NullReferenceException', count: 5 }, now - DAY);
    await post(env, { hash: HASH(0xc), kind: 'anr', type: '', frames: [] }, now - 10 * DAY);
    let r = await b.get('crashes');
    assert.equal(r.status, 200, JSON.stringify(r.body));
    assert.deepEqual(r.body.list.map((g) => [g.hash, g.week]), [[HASH(0xb), 5], [HASH(0xa), 3], [HASH(0xc), 0]]);
    assert.deepEqual(r.body.counts, { new: 3, fixed: 0, ignored: 0 });
    assert.equal(r.body.next, null);
    const a = r.body.list[1];
    assert.deepEqual(
      { kind: a.kind, type: a.type, top: a.top, total: a.total, first_code: a.first_code, last_code: a.last_code, codes: a.codes, state: a.state, back: a.back },
      { kind: 'exception', type: 'IndexOutOfRangeException', top: 'WolfArena.Game.Arena.NextRound', total: 3, first_code: 33, last_code: 34, codes: [34, 33], state: 'new', back: false },
    );
    assert.deepEqual(r.body.list[2].codes, [33]);

    // FIXED in 35: out of NEW; a report from 34 leaves it fixed, one from 35 brings it back
    r = await b.post('crash/state', { hash: HASH(0xa), state: 'fixed', fixed_in: 35, note: 'bounds check', op: newOp() });
    assert.equal(r.status, 200, JSON.stringify(r.body));
    assert.deepEqual(r.body, { ok: true, again: false, state: 'fixed', fixed_in: 35, note: 'bounds check' });
    assert.deepEqual((await b.get('crashes')).body.list.map((g) => g.hash), [HASH(0xb), HASH(0xc)]);
    r = await b.get('crashes', { view: 'fixed' });
    assert.deepEqual(r.body.list.map((g) => [g.hash, g.fixed_in, g.note]), [[HASH(0xa), 35, 'bounds check']]);
    assert.deepEqual(r.body.counts, { new: 2, fixed: 1, ignored: 0 });
    await post(env, { hash: HASH(0xa), code: 34 });
    assert.equal(groupRow(env, HASH(0xa)).state, 'fixed');
    await post(env, { hash: HASH(0xa), code: 35 });
    r = await b.get('crashes');
    assert.deepEqual(r.body.list.map((g) => [g.hash, g.week, g.back]), [[HASH(0xa), 5, true], [HASH(0xb), 5, false], [HASH(0xc), 0, false]]);
    assert.deepEqual((await b.get('crashes', { view: 'all' })).body.list.map((g) => g.hash), [HASH(0xa), HASH(0xb), HASH(0xc)]);
    assert.deepEqual((await b.get('crashes', { view: 'ignored' })).body.list, []);
  });

  test('one crash: its samples (frames and log as lists), its days (30) and versionCodes, its audit rows; 404 for another hash', async () => {
    const env = crashEnv();
    const b = await loggedIn(env);
    const now = Date.now();
    const old = now - 40 * DAY;
    await post(env, { hash: HASH(0xd), code: 30, at: 1765000000000, frames: ['A.One', 'A.Two'], log: ['+1.0s I start', '+2.5s E boom'], reason: 'crash' }, old);
    await post(env, { hash: HASH(0xd), code: 31, count: 2 }, now - 2 * DAY);
    await post(env, { hash: HASH(0xd), code: 31 }, now);
    const r = await b.get('crash', { hash: HASH(0xd) });
    assert.equal(r.status, 200, JSON.stringify(r.body));
    const d = r.body;
    assert.equal(d.group.hash, HASH(0xd));
    assert.equal(d.group.total, 4);
    assert.deepEqual(d.group.codes, [31, 30]);
    assert.equal(d.samples.length, 3, 'one sample a day (sample_gap_h 24), at most 5');
    const s = d.samples.at(-1);
    assert.deepEqual(
      { at: s.at, got: s.got, code: s.code, ver: s.ver, os: s.os, api: s.api, model: s.model, gfx: s.gfx, mem: s.mem, scene: s.scene, frames: s.frames, log: s.log, reason: s.reason },
      { at: 1765000000000, got: old, code: 30, ver: '1.15.0', os: 'Android 13', api: 33, model: 'SM-A145F', gfx: 'Vulkan', mem: 3800, scene: 'Arena', frames: ['A.One', 'A.Two'], log: ['+1.0s I start', '+2.5s E boom'], reason: 'crash' },
    );
    assert.deepEqual(d.samples.map((x) => x.got), [now, now - 2 * DAY, old], 'the newest first');
    assert.deepEqual(d.days, [{ day: istDate(now), n: 1 }, { day: istDate(now - 2 * DAY), n: 2 }], 'the last 30 days only');
    assert.deepEqual(d.codes, [{ code: 31, n: 3, first: istDate(now - 2 * DAY), last: istDate(now) }, { code: 30, n: 1, first: istDate(old), last: istDate(old) }]);
    assert.deepEqual(d.log, []);
    await b.post('crash/state', { hash: HASH(0xd), state: 'ignored', note: 'old phones', op: newOp() });
    const after = (await b.get('crash', { hash: HASH(0xd) })).body;
    assert.deepEqual(after.log.map((l) => [l.action, l.target, l.user, l.detail.state]), [['crash_state', HASH(0xd), 'owner', { before: 'new', after: 'ignored' }]]);
    const none = await b.get('crash', { hash: HASH(0xe) });
    assert.equal(none.status, 404);
    assert.equal(none.body.err, 'none');
    assert.equal((await b.post('crash/state', { hash: HASH(0xe), state: 'ignored', op: newOp() })).status, 404);
  });

  test('a long list: every group once, in order, page by page (the weekly part, then the rest by last seen)', async () => {
    const env = crashEnv();
    const b = await loggedIn(env);
    const now = Date.now();
    const today = istDate(now);
    const states = ['new', 'fixed', 'ignored'];
    const want = [];
    // 70 groups with reports this week (some with the same count), 80 without; three states
    for (let i = 0; i < 70; i++) {
      const hash = HASH(0x1000 + i);
      putGroup(env, hash, { state: states[i % 3], last_at: now - i * 1000 });
      putHit(env, hash, today, 30, 1 + (i % 9));
      putHit(env, hash, istDate(now - 10 * DAY), 30, 100);
      want.push({ hash, week: 1 + (i % 9), last_at: now - i * 1000, state: states[i % 3] });
    }
    for (let i = 0; i < 80; i++) {
      const hash = HASH(0x2000 + i);
      // (some seen at the same moment: the hash orders them)
      const last = now - 8 * DAY - Math.floor(i / 2) * 60000;
      putGroup(env, hash, { state: states[i % 3], last_at: last });
      putHit(env, hash, istDate(last), 30, 1);
      want.push({ hash, week: 0, last_at: last, state: states[i % 3] });
    }
    const order = (a, c) => c.week - a.week || c.last_at - a.last_at || (a.week ? (a.hash < c.hash ? -1 : 1) : a.hash < c.hash ? 1 : -1);
    for (const view of ['all', 'new', 'fixed', 'ignored']) {
      const pages = await walk(b, view);
      const got = pages.flatMap((p) => p.list.map((g) => ({ hash: g.hash, week: g.week, last_at: g.last_at, state: g.state })));
      const exp = want.filter((g) => view === 'all' || g.state === view).sort(order);
      assert.deepEqual(got, exp, view);
      assert.ok(pages.every((p) => p.list.length <= PAGE), view);
      assert.ok(pages.slice(0, -1).every((p) => p.list.length === PAGE), `${view}: full pages but the last`);
      assert.deepEqual(pages[0].counts, Object.fromEntries(states.map((st) => [st, want.filter((g) => g.state === st).length])), view);
      assert.ok(pages.slice(1).every((p) => p.counts === undefined), `${view}: the counts come with the first page`);
    }
  });

  test(`a tab counts up to ${COUNT_MAX + 1} (the page says "10,000+")`, async () => {
    const env = crashEnv();
    const b = await loggedIn(env);
    const ins = env.DIAG.db.prepare("INSERT INTO crash_groups (hash, kind, first_at, last_at, state) VALUES (?, 'oom', 1, 1, 'ignored')");
    for (let i = 0; i < COUNT_MAX + 5; i++) ins.run(HASH(0x100000 + i));
    const r = await b.get('crashes', { view: 'ignored' });
    assert.deepEqual(r.body.counts, { new: 0, fixed: 0, ignored: COUNT_MAX + 1 });
    assert.equal(r.body.list.length, PAGE);
  });
});

describe('CRASHES: the state of a group', () => {
  test('once per op: the same op again changes nothing and logs nothing more; another hash with that op is 409', async () => {
    const env = crashEnv();
    const b = await loggedIn(env);
    putGroup(env, HASH(1), { back: 1, type: 'TimeoutException', note: 'seen on 1.15.0' });
    putGroup(env, HASH(2));
    const op = newOp();
    const body = { hash: HASH(1), state: 'fixed', fixed_in: 40, note: 'retry added', op };
    const first = await b.post('crash/state', body);
    assert.deepEqual(first.body, { ok: true, again: false, state: 'fixed', fixed_in: 40, note: 'retry added' });
    assert.deepEqual(groupRow(env, HASH(1)), { state: 'fixed', fixed_in: 40, back: 0, note: 'retry added' });
    const again = await b.post('crash/state', body);
    assert.equal(again.status, 200);
    assert.equal(again.body.again, true);
    const rows = logRows(env, 'crash_state');
    assert.equal(rows.length, 1);
    assert.deepEqual(
      { user: rows[0].user, target: rows[0].target, detail: rows[0].detail },
      { user: 'owner', target: HASH(1), detail: { crash: 'TimeoutException', state: { before: 'new', after: 'fixed' }, fixed_in: 40, back_again: true, note: { before: 'seen on 1.15.0', after: 'retry added' } } },
    );
    const other = await b.post('crash/state', { ...body, hash: HASH(2) });
    assert.equal(other.status, 409);
    assert.equal(other.body.err, 'op');
    assert.equal(groupRow(env, HASH(2)).state, 'new');
    assert.equal(logRows(env, 'crash_state').length, 1);
  });

  test("a retry after another admin's change keeps that change", async () => {
    const env = crashEnv();
    const owner = await loggedIn(env);
    const helper = await loggedIn(env, 'helper');
    putGroup(env, HASH(3));
    const op = newOp();
    await owner.post('crash/state', { hash: HASH(3), state: 'ignored', op });
    await helper.post('crash/state', { hash: HASH(3), state: 'fixed', fixed_in: 41, op: newOp() });
    const r = await owner.post('crash/state', { hash: HASH(3), state: 'ignored', op });
    assert.deepEqual(r.body, { ok: true, again: true, state: 'fixed', fixed_in: 41, note: '' });
    assert.equal(groupRow(env, HASH(3)).state, 'fixed');
    assert.deepEqual(logRows(env, 'crash_state').map((l) => [l.user, l.detail.state.after]), [['owner', 'ignored'], ['helper', 'fixed']]);
  });

  test('a lost answer between the two writes: the retry updates again and writes the one audit row', async () => {
    const env = crashEnv();
    const b = await loggedIn(env);
    putGroup(env, HASH(4));
    const op = newOp();
    // the audit write fails once (the crash database was updated already)
    const batch = env.DB.batch.bind(env.DB);
    let failNext = true;
    env.DB.batch = async (list) => {
      if (failNext && list.some((s) => /crash_state/.test(s.sql ?? ''))) {
        failNext = false;
        throw new Error('D1_ERROR: network connection lost');
      }
      return batch(list);
    };
    const lost = await b.post('crash/state', { hash: HASH(4), state: 'ignored', op });
    assert.equal(lost.status, 500);
    assert.equal(groupRow(env, HASH(4)).state, 'ignored');
    assert.deepEqual(logRows(env, 'crash_state'), []);
    const r = await b.post('crash/state', { hash: HASH(4), state: 'ignored', op });
    assert.deepEqual(r.body, { ok: true, again: false, state: 'ignored', fixed_in: 0, note: '' });
    assert.equal(logRows(env, 'crash_state').length, 1);
  });

  test('NEW again clears BACK AGAIN and fixed_in; a note left out stays; the audit log lists the action', async () => {
    const env = crashEnv();
    const b = await loggedIn(env);
    putGroup(env, HASH(5), { state: 'new', back: 1, fixed_in: 0, note: 'keep me' });
    await b.post('crash/state', { hash: HASH(5), state: 'fixed', fixed_in: 50, op: newOp() });
    assert.deepEqual(groupRow(env, HASH(5)), { state: 'fixed', fixed_in: 50, back: 0, note: 'keep me' });
    await b.post('crash/state', { hash: HASH(5), state: 'new', fixed_in: 50, note: '', op: newOp() });
    assert.deepEqual(groupRow(env, HASH(5)), { state: 'new', fixed_in: 0, back: 0, note: '' });
    const r = await b.get('log', { action: 'crash_state' });
    assert.equal(r.status, 200);
    assert.deepEqual(r.body.list.map((l) => [l.target, l.detail.state.after]), [[HASH(5), 'new'], [HASH(5), 'fixed']]);
  });
});

describe('CRASHES: what a report holds is kept as it came', () => {
  test('markup in every text field reaches the API unchanged (the page puts it in as text)', async () => {
    const env = crashEnv();
    const b = await loggedIn(env);
    const short = '<svg onload=alert(1)>';
    await post(env, { hash: HASH(0x77), type: MARKUP, frames: [MARKUP, 'B.C'], log: [MARKUP], reason: MARKUP, os: short, gfx: short });
    const d = (await b.get('crash', { hash: HASH(0x77) })).body;
    assert.equal(d.group.type, MARKUP);
    assert.equal(d.group.top, MARKUP);
    const s = d.samples[0];
    assert.deepEqual([s.frames[0], s.log[0], s.reason, s.os, s.gfx], [MARKUP, MARKUP, MARKUP, short, short]);
  });
});
