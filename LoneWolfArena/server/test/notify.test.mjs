// THE INBOX (src/notify.js, migration 0018, the runtime setting `notes`): the endpoints off and on,
// what a player sees and marks read, the lobby's bounded count, the texts, the statement builder,
// and the notes cron (its route, the expiry, the daily cleanup in pages). The hooks that write
// notes inside the coin moves have their own file (notify_hooks.test.mjs).
import assert from 'node:assert/strict';
import { after, before, describe, test } from 'node:test';
import { IST_OFFSET } from '../src/config.js';
import worker from '../src/index.js';
import {
  BODY_MAX, CLEAN_PAGE, INBOX_N, INBOX_SQL, KINDS, NOTES_CRON, NOTES_TABLES, NOTE_KEEP_D, TITLE_MAX, UNREAD_MAX, noteRows, render, sweepNotes, verOf,
} from '../src/notify.js';
import { MIN, Player, SEC, T0, clock, get, hello, makeEnv, makeKeys, post, q, q1, setCfg } from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(12);
});
after(() => clock.restore());

const DAY = 24 * 3600 * 1000;
const note = (env, pid, o = {}) =>
  env.DB.db
    .prepare('INSERT INTO notes (pid, kind, ref, num, title, body, go, at, push) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?)')
    .run(pid, o.kind ?? 'gift', o.ref ?? '', o.num ?? 5, o.title ?? 'You got a gift', o.body ?? 'A player sent you {n} coins.', o.go ?? 'coins', o.at ?? Date.now(), o.push ?? 2).lastInsertRowid;
const cast = (env, o = {}) =>
  env.DB.db
    .prepare("INSERT INTO note_casts (kind, title, body, go, ver_min, ver_max, at, until_at, who, op, state) VALUES (?, ?, ?, ?, ?, ?, ?, ?, 'owner', ?, ?)")
    .run(o.kind ?? 'service', o.title ?? 'Back online', o.body ?? 'Online play is back.', o.go ?? 'inbox', o.ver_min ?? 0, o.ver_max ?? 0, o.at ?? Date.now() - MIN, o.until ?? Date.now() + DAY, `op-${Math.random()}`, o.state ?? 'sending').lastInsertRowid;

describe('notes off (the default)', () => {
  test('GET /v1/notes and POST /v1/notes/read answer 404 off before any check; the lobby has no inbox; nothing is written', async () => {
    const env = makeEnv();
    const p = new Player('OFF');
    await hello(env, p);
    assert.deepEqual([(await get(env, p, '/v1/notes')).status, (await get(env, p, '/v1/notes')).body.err], [404, 'off']);
    assert.deepEqual([(await post(env, p, '/v1/notes/read', { n: 1 })).status, (await post(env, p, '/v1/notes/read', { n: 1 })).body.err], [404, 'off']);
    const l = await get(env, p, '/v1/lobby?v=31');
    assert.equal(l.status, 200);
    assert.ok(!('inbox' in l.body));
    for (const t of NOTES_TABLES.filter((x) => x !== 'push_runs')) assert.equal(q1(env, `SELECT COUNT(*) AS n FROM ${t}`).n, 0, t);
  });

  test('without the tables of 0018 (notes off) the game works as before: hello, lobby', async () => {
    const env = makeEnv();
    for (const t of NOTES_TABLES) env.DB.db.exec(`DROP TABLE ${t}`);
    const p = new Player('GONE');
    assert.equal((await hello(env, p)).status, 200);
    assert.equal((await get(env, p, '/v1/lobby')).status, 200);
    assert.equal((await get(env, p, '/v1/notes')).status, 404);
  });
});

describe('notes on', () => {
  test('the INBOX: own notes newest first with {n} filled, only since the account was made; messages to everybody by version and state; read marks; unread', async () => {
    const env = makeEnv({}, { signup_bonus: 0, withdraw_min_bought: 0, notes: true });
    const [p, o] = [new Player('INB'), new Player('OTH')];
    await hello(env, p);
    await hello(env, o);
    const created = q1(env, 'SELECT created FROM accounts WHERE id = ?', p.id).created;
    note(env, p.id, { at: created - 1, title: 'From an earlier life' });
    const n1 = note(env, p.id, { num: 7 });
    clock.add(SEC);
    const n2 = note(env, p.id, { kind: 'room_start', go: 'room', ref: 'T123', title: 'Your room started', body: 'A room you joined has started.' });
    note(env, o.id, { title: 'Not yours' });
    const c1 = cast(env, { title: 'For everybody' });
    cast(env, { title: 'For 30 and up', ver_min: 30 });
    cast(env, { title: 'Up to 29', ver_max: 29 });
    cast(env, { title: 'Removed', state: 'removed' });
    cast(env, { title: 'Later', at: Date.now() + MIN });
    cast(env, { title: 'Gone', until: Date.now() - 1 });
    clock.add(SEC);

    let r = await get(env, p, '/v1/notes');
    assert.equal(r.status, 200);
    assert.deepEqual(r.body.notes.map((x) => [x.id, x.title, x.body, x.go, x.read]), [
      [`n${n2}`, 'Your room started', 'A room you joined has started.', 'room:T123', false],
      [`n${n1}`, 'You got a gift', 'A player sent you 7 coins.', 'coins', false],
      [`c${c1}`, 'For everybody', 'Online play is back.', 'inbox', false],
    ]);
    const c1at = q1(env, 'SELECT at FROM note_casts WHERE id = ?', c1).at;
    assert.deepEqual([r.body.unread, r.body.n, r.body.c, r.body.keep_days], [3, Number(n2), c1at, NOTE_KEEP_D]);
    r = await get(env, p, '/v1/notes?v=31');
    assert.deepEqual(r.body.notes.map((x) => x.title), ['Your room started', 'You got a gift', 'For 30 and up', 'For everybody']);
    assert.equal((await get(env, p, '/v1/notes?v=12')).body.notes.map((x) => x.title).includes('Up to 29'), true);
    let l = await get(env, p, '/v1/lobby?v=31');
    assert.deepEqual(l.body.inbox, { unread: 4, n: Number(n2), c: Number(r.body.c) });

    // read up to n1 and every message: one row; a number past the newest is held to the newest
    const w = await post(env, p, '/v1/notes/read?v=31', { n: Number(n1), c: 10 ** 15 });
    assert.equal(w.body.unread, 1);
    assert.deepEqual(q(env, 'SELECT pid, read_n, cast_read FROM note_prefs'), [{ pid: p.id, read_n: Number(n1), cast_read: Date.now() }], 'never past now');
    assert.equal((await post(env, p, '/v1/notes/read', { n: 10 ** 9 })).body.unread, 0);
    assert.equal(q1(env, 'SELECT read_n FROM note_prefs WHERE pid = ?', p.id).read_n, Number(n2), 'never past the newest note');
    assert.equal((await post(env, p, '/v1/notes/read', { n: 1 })).body.unread, 0);
    assert.equal(q1(env, 'SELECT read_n FROM note_prefs WHERE pid = ?', p.id).read_n, Number(n2), 'never back');
    l = await get(env, p, '/v1/lobby?v=31');
    assert.deepEqual(l.body.inbox, { unread: 0, n: Number(n2), c: Number(r.body.c) });
    for (const b of [{ n: -1 }, { n: 1.5 }, { c: 'x' }, { n: 2 ** 60 }]) assert.equal((await post(env, p, '/v1/notes/read', b)).status, 400, JSON.stringify(b));
    assert.equal((await get(env, new Player('NOBODY'), '/v1/notes')).status, 401);
    // the other player sees only his own
    assert.deepEqual((await get(env, o, '/v1/notes')).body.notes.map((x) => x.title), ['Not yours', 'For everybody']);
  });

  test(`the newest ${INBOX_N} notes; the unread count stops at ${UNREAD_MAX} and reads a bounded number of rows (EXPLAIN: a search on notes_pid, never a scan of notes)`, async () => {
    const env = makeEnv({}, { notes: true });
    const p = new Player('MANY');
    await hello(env, p);
    for (let i = 0; i < 500; i++) note(env, p.id, { num: i });
    const r = await get(env, p, '/v1/notes');
    assert.equal(r.body.notes.length, INBOX_N);
    assert.equal(r.body.notes[0].body, 'A player sent you 499 coins.');
    assert.equal(r.body.unread, UNREAD_MAX);
    assert.equal((await get(env, p, '/v1/lobby')).body.inbox.unread, UNREAD_MAX);
    const plan = q(env, `EXPLAIN QUERY PLAN ${INBOX_SQL}`.replaceAll('?1', `'${p.id}'`).replaceAll('?2', String(Date.now())).replaceAll('?3', '0')).map((x) => x.detail);
    assert.ok(plan.some((d) => /SEARCH notes USING (COVERING )?INDEX notes_pid \(pid=\? AND n>\?\)/.test(d)), plan.join('\n'));
    assert.ok(!plan.some((d) => /SCAN notes\b/.test(d)), plan.join('\n'));
  });
});

describe('the texts and the builder', () => {
  test('every kind: a title and a text within the limits, {n} or {t} the only placeholders, no link, UPI ID, price or game name', () => {
    for (const [k, [title, body, go, alert]] of Object.entries(KINDS)) {
      assert.ok(title.length >= 3 && render(title, 1000000).length <= TITLE_MAX, k);
      assert.ok(!/[{}]/.test(render(title, 1)), k);
      assert.ok(render(body, 1000000).length <= BODY_MAX, k);
      assert.ok(!/[{}]/.test(render(body, 1)), k);
      assert.ok(!/@|https?:|www\.|[a-z0-9-]\.[a-z]{2,}|₹|\bRs\b|rupee|paise|wolf|arena|upi/i.test(title + body), k);
      assert.ok(['coins', 'tx', 'room', 'cup', 'inbox', 'update', ''].includes(go), k);
      assert.equal(typeof alert, 'boolean', k);
    }
  });

  test('noteRows: nothing while notes is off; on, one INSERT ... SELECT with the mirrored statement\'s parameters first', () => {
    const env = makeEnv();
    const o = { kind: 'gift', from: 'accounts', where: 'id = ?1', params: ['X'], pid: 'id', num: '?2', at: 5 };
    assert.deepEqual(noteRows(env.DB, { notes: false }, o), []);
    assert.deepEqual(noteRows(env.DB, {}, o), []);
    assert.throws(() => noteRows(env.DB, { notes: true }, { ...o, kind: 'nope' }), /no such note kind/);
    const [s] = noteRows(env.DB, { notes: true }, { ...o, params: ['X', 7] });
    assert.match(s.sql, /^INSERT INTO notes \(pid, kind, ref, num, title, body, go, at, push, next_at\)\s+SELECT id, \?3, '', COALESCE\(\?2, 0\), \?4, \?5, \?6, \?7, CASE WHEN EXISTS/);
    assert.match(s.sql, /FROM accounts WHERE id = \?1$/);
    assert.deepEqual(s.params, ['X', 7, 'gift', ...KINDS.gift.slice(0, 3), 5, 5]);
  });

  test('{t}: India\'s clock at the minute the note\'s number says, {t-5} five minutes before', () => {
    const at = (h, m) => Date.UTC(2026, 11, 27, h, m) / 60000 - IST_OFFSET / 60000;
    for (const [h, m, text] of [[20, 0, '8:00 PM'], [0, 5, '12:05 AM'], [12, 30, '12:30 PM'], [9, 9, '9:09 AM']]) assert.equal(render('{t}', at(h, m)), text);
    assert.equal(render('until {t-5}, at {t}', at(20, 0)), 'until 7:55 PM, at 8:00 PM');
    assert.equal(render('{t-5}', at(0, 2)), '11:57 PM');
  });

  test('verOf: a version code from 1 to the most, else 0', () => {
    for (const [s, v] of [['31', 31], ['1', 1], ['1000000', 1000000], [null, 0], ['', 0], ['0', 0], ['-3', 0], ['3.1', 0], ['1000001', 0], ['12345678', 0], ['x', 0]]) assert.equal(verOf(s), v, String(s));
  });
});

describe('the notes cron', () => {
  const at = (h, m = 0, d = 18) => Date.UTC(2026, 11, d, h, m) - IST_OFFSET; // h:m IST on 18 Dec 2026

  test('its own schedule runs only the notes part; the 5-minute one runs the money parts as before', async () => {
    const env = makeEnv();
    const asked = [];
    const prepare = env.DB.prepare.bind(env.DB);
    env.DB.prepare = (sql) => {
      asked.push(sql);
      return prepare(sql);
    };
    await worker.scheduled({ cron: NOTES_CRON, scheduledTime: at(5) }, env, { waitUntil() {} });
    assert.ok(asked.length > 0 && asked.every((s) => /push_runs|notes|note_casts|push_devices|note_prefs/.test(s)), asked.join('\n'));
    asked.length = 0;
    await worker.scheduled({ cron: '*/5 * * * *', scheduledTime: at(5) }, env, { waitUntil() {} });
    assert.ok(asked.some((s) => /FROM challenges/.test(s)) && !asked.some((s) => /push_runs|notes/.test(s)), asked.join('\n'));
  });

  test('alerts nobody sent are given up; the cleanup runs once a day from 04:00 IST, in pages, and ends the day only when done', async () => {
    const env = makeEnv({}, { notes: true });
    const p = new Player('KEEP');
    await hello(env, p);
    clock.set(at(3, 30) - (NOTE_KEEP_D + 1) * DAY);
    for (let i = 0; i < CLEAN_PAGE + 20; i++) note(env, p.id);
    clock.set(at(3, 30));
    note(env, p.id, { push: 0 });
    note(env, 'NOACCOUNT', {});
    env.DB.db.prepare('INSERT INTO note_prefs (pid, updated) VALUES (?, 1)').run('NOACCOUNT');
    cast(env, { until: at(3) - (NOTE_KEEP_D + 1) * DAY, at: at(3) - (NOTE_KEEP_D + 2) * DAY });
    env.DB.db.prepare("INSERT INTO push_devices (fid, pid, app, ver, created, seen) VALUES ('f-old', ?, 'g', 31, 1, ?)").run(p.id, at(3) - 61 * DAY);

    let r = await sweepNotes(env, at(3, 59));
    assert.deepEqual(r, { expired: 1, deleted: 0, cleaned: false, missing: false }, 'before 04:00 IST: no cleanup');
    r = await sweepNotes(env, at(4, 3));
    assert.equal(r.cleaned, false, 'a full page: the day is not done');
    assert.equal(r.deleted, CLEAN_PAGE + 4);
    r = await sweepNotes(env, at(4, 8));
    assert.deepEqual(r, { expired: 0, deleted: 20, cleaned: true, missing: false });
    assert.deepEqual(await sweepNotes(env, at(4, 13)), { expired: 0, deleted: 0, cleaned: false, missing: false }, 'once a day');
    assert.equal(q1(env, 'SELECT COUNT(*) AS n FROM notes').n, 1, 'the fresh note stays');
    assert.deepEqual(q(env, 'SELECT COUNT(*) AS n FROM note_casts UNION ALL SELECT COUNT(*) FROM push_devices UNION ALL SELECT COUNT(*) FROM note_prefs').map((x) => x.n), [0, 0, 0]);
    assert.equal(q1(env, 'SELECT cleaned_day FROM push_runs').cleaned_day, '2026-12-18');
    const d2 = await sweepNotes(env, at(4, 3, 19));
    assert.equal(d2.cleaned, true, 'the next IST day again');
    for (const t of NOTES_TABLES) env.DB.db.exec(`DROP TABLE ${t}`);
    assert.deepEqual(await sweepNotes(env, at(5, 0, 20)), { expired: 0, deleted: 0, cleaned: false, missing: true });
    await worker.scheduled({ cron: NOTES_CRON, scheduledTime: at(5, 0, 20) }, env, { waitUntil() {} });
  });
});
