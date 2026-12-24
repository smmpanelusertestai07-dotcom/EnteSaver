// SUPPORT (README.txt SUPPORT; src/support.js; migration 0022_support.sql; the runtime setting
// `support`): the tables and what they refuse; the three calls off and on; what a message may be and
// how it is kept; the limits of a player, an address and the whole server; calls that overlap and
// requests sent twice; the answers not read yet, also in the lobby; the hourly upkeep. (The team's
// side has its own tests: admin/test/support.test.mjs. Here an answer is written straight into the
// tables.)
import assert from 'node:assert/strict';
import { after, before, describe, test } from 'node:test';
import {
  AUTO_CLOSE_D, DAYS_KEPT, DAY_ADDRESS, DAY_PLAYER, DAY_SERVER, DAY_SERVER_NEW, DEVICE_MAX, KEEP_D, MSGS_SHOWN, OPEN_MAX, SWEEP_ROWS, TICKETS_SHOWN, TOPICS, UNREAD_MAX,
  UNREAD_SQL, WORDS_MAX, WORDS_MIN, cleanWords, messageOf, sweepSupport,
} from '../src/support.js';
import { istDay } from '../src/util.js';
import {
  D1Shim, MIGRATION_FILES, MIN, Player, SEC, T0, audit, buyCoins, challenge, clock, get, give, hello, makeEnv, makeKeys, migrationSql, players, post, postOfMany, q, q1, send, setCfg,
  signedRequest, sweep,
} from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(60);
});
after(() => clock.restore());

const HOUR = 60 * MIN;
const DAY = 24 * HOUR;
const ON = { signup_bonus: 0, withdraw_min_bought: 0, support: true };
const WORDS = 'My coins are not there yet.';
const write = (env, p, o = {}, x) => post(env, p, '/v1/support/send', { topic: 'payment', words: WORDS, ver: 40, device: 'Test phone', ...o }, x);
const mine = async (env, p) => (await get(env, p, '/v1/support')).body;
const read = (env, p, id, o = {}) => post(env, p, '/v1/support/read', { id, ...o });
const lobby = async (env, p) => (await get(env, p, '/v1/lobby')).body;
const count = (env, t) => q1(env, `SELECT COUNT(*) AS n FROM ${t}`).n;
const row = (env, id) => q1(env, 'SELECT * FROM support_tickets WHERE id = ?', id);
const said = (r) => [r.status, r.body.err ?? 'ok'];

// What the team's answer leaves in the tables (admin/src/support.js writes it).
function answer(env, id, words = 'We are looking into it.', o = {}) {
  const at = o.at ?? Date.now();
  env.DB.db.prepare("INSERT INTO support_msgs (ticket, who, admin, at, words) VALUES (?, 'team', 'owner', ?, ?)").run(id, at, words);
  env.DB.db
    .prepare('UPDATE support_tickets SET state = ?, upd = ?, since = ?, unread = unread + 1, closed_by = ? WHERE id = ?')
    .run(o.close ? 'closed' : 'answered', at, at, o.close ? 'owner' : '', id);
}

const schemaUpTo = (last) => {
  const DB = new D1Shim();
  for (const f of MIGRATION_FILES.filter((x) => x <= last)) DB.db.exec(migrationSql(f));
  return DB.db.prepare("SELECT type, name, tbl_name, sql FROM sqlite_master WHERE name NOT LIKE 'sqlite_%' ORDER BY name").all().map((r) => ({ ...r }));
};

describe('the tables', () => {
  const F = '0022_support.sql';

  test('migration 0022: three new tables and their indexes only; every earlier table and index exactly as it was', () => {
    assert.ok(MIGRATION_FILES.includes(F), F);
    const before = schemaUpTo(MIGRATION_FILES[MIGRATION_FILES.indexOf(F) - 1]);
    const after = schemaUpTo(F);
    for (const o of before) assert.deepEqual(after.find((x) => x.name === o.name), o, o.name);
    assert.deepEqual(after.filter((o) => !before.some((x) => x.name === o.name)).map((o) => `${o.type} ${o.name}`), [
      'table support_days', 'table support_msgs', 'index support_msgs_ticket', 'table support_tickets', 'index support_tickets_pid', 'index support_tickets_state', 'index support_tickets_unread',
    ]);
    const code = migrationSql(F).replace(/--.*$/gm, '');
    assert.doesNotMatch(code, /\b(ALTER|DROP|UPDATE|DELETE|INSERT|BEGIN|COMMIT)\b/i, 'it creates and changes nothing else');
  });

  test('migration 0022: the defaults, and what the tables refuse', () => {
    const env = makeEnv();
    const ticket = env.DB.db.prepare('INSERT INTO support_tickets (pid, topic, at, upd, since) VALUES (?, ?, 1, 1, 1)');
    for (const t of TOPICS) ticket.run('a', t);
    assert.throws(() => ticket.run('a', 'spam'), /CHECK/);
    assert.deepEqual(row(env, 1), { id: 1, pid: 'a', topic: 'payment', ref: '', state: 'open', at: 1, upd: 1, since: 1, unread: 0, ver: 0, device: '', closed_by: '', op: '' });
    assert.throws(() => env.DB.db.exec("UPDATE support_tickets SET state = 'done'"), /CHECK/);
    assert.throws(() => env.DB.db.exec('UPDATE support_tickets SET unread = -1'), /CHECK/);
    assert.throws(() => env.DB.db.exec("INSERT INTO support_msgs (ticket, who, at, words) VALUES (1, 'admin', 1, 'x')"), /CHECK/);
    assert.throws(() => env.DB.db.exec('INSERT INTO support_days (day, n) VALUES (1, -1)'), /CHECK/);
  });
});

describe('support off (the default)', () => {
  test('the three calls answer 404 "off" before any check, the lobby has no `support`, nothing is written; the setting is off in /v1/status', async () => {
    const env = makeEnv();
    const [p] = await players(env, 1);
    assert.deepEqual(said(await get(env, p, '/v1/support')), [404, 'off']);
    assert.deepEqual(said(await write(env, p)), [404, 'off']);
    assert.deepEqual(said(await write(env, p, { words: 5 })), [404, 'off']);
    assert.deepEqual(said(await read(env, p, 'x')), [404, 'off']);
    assert.ok(!('support' in (await lobby(env, p))));
    assert.equal((await send(env, new Request('http://wa.test/v1/status'))).body.cfg.support, false);
    for (const t of ['support_tickets', 'support_msgs', 'support_days']) assert.equal(count(env, t), 0, t);
  });

  test('without the tables of 0022 the game works as before: hello, the lobby, the cron (which says nothing)', async () => {
    const env = makeEnv();
    for (const t of ['support_tickets', 'support_msgs', 'support_days']) env.DB.db.exec(`DROP TABLE ${t}`);
    const [p] = await players(env, 1);
    assert.equal((await get(env, p, '/v1/lobby')).status, 200);
    assert.deepEqual(said(await get(env, p, '/v1/support')), [404, 'off']);
    const errors = [];
    const real = console.error;
    console.error = (...a) => errors.push(a.join(' '));
    try {
      clock.set(Date.UTC(2026, 11, 17, 22, 31)); // 04:01 IST, a cron run in the first minutes of a UTC hour
      clock.add(-31 * MIN);
      await sweep(env);
      assert.deepEqual(await sweepSupport(env, Date.now()), { closed: 0, deleted: 0, orphans: 0 });
    } finally {
      console.error = real;
      clock.set(T0);
    }
    assert.deepEqual(errors, []);
  });
});

describe('a ticket', () => {
  test('a new one: his alone, open, with his words, his version and his phone; the calls need a signature', async () => {
    clock.set(T0);
    const env = makeEnv({}, ON);
    const [p, other] = await players(env, 2);
    assert.deepEqual(await mine(env, p), { ok: true, open_max: OPEN_MAX, left_today: DAY_PLAYER, keep_days: KEEP_D, tickets: [], now: T0 });
    clock.add(SEC);
    const r = await write(env, p);
    assert.deepEqual(r.body, { ok: true, id: 1, left_today: DAY_PLAYER - 1, now: T0 + SEC });
    assert.deepEqual((await mine(env, p)).tickets, [
      { id: 1, topic: 'payment', ref: '', state: 'open', at: T0 + SEC, upd: T0 + SEC, unread: false, msgs: [{ who: 'me', at: T0 + SEC, words: WORDS }] },
    ]);
    assert.deepEqual([row(env, 1).ver, row(env, 1).device], [40, 'Test phone']);
    assert.deepEqual(await mine(env, other), { ok: true, open_max: OPEN_MAX, left_today: DAY_PLAYER, keep_days: KEEP_D, tickets: [], now: T0 + SEC });
    assert.equal((await get(env, new Player('NOBODY'), '/v1/support')).status, 401);
    const forged = await send(env, signedRequest(other, 'GET', '/v1/support', undefined, { id: p.id }));
    assert.deepEqual(said(forged), [401, 'sig'], 'another key never reads his tickets');
    assert.equal((await send(env, new Request('http://wa.test/v1/support'))).status, 401);
    assert.equal((await get(env, p, '/v1/support/send')).status, 405);
  });

  test('the team answers: answered, not read, until he reads it; his next words make it wait again; who answered is never told', async () => {
    clock.set(T0);
    const env = makeEnv({}, ON);
    const [p] = await players(env, 1);
    await write(env, p, { topic: 'bug' });
    clock.add(HOUR);
    answer(env, 1, 'Which phone is it?');
    let t = (await mine(env, p)).tickets[0];
    assert.deepEqual([t.state, t.unread, t.upd, t.msgs.map((m) => m.who)], ['answered', true, T0 + HOUR, ['me', 'team']]);
    assert.ok(!JSON.stringify(await mine(env, p)).includes('owner'), 'the admin who answered is not in it');
    assert.deepEqual((await lobby(env, p)).support, { unread: 1 });
    assert.deepEqual((await read(env, p, 1)).body.unread, 0);
    assert.deepEqual((await lobby(env, p)).support, { unread: 0 });
    clock.add(HOUR);
    assert.deepEqual((await write(env, p, { id: 1, words: 'It is a new phone, two weeks old.', ver: 41, device: '' })).body.id, 1);
    t = (await mine(env, p)).tickets[0];
    assert.deepEqual([t.state, t.unread, t.upd, t.msgs.length], ['open', false, T0 + 2 * HOUR, 3]);
    assert.deepEqual([row(env, 1).since, row(env, 1).ver, row(env, 1).device], [T0 + 2 * HOUR, 41, 'Test phone'], 'he waits since then; a phone that says nothing keeps the last name');
    clock.add(HOUR);
    await write(env, p, { id: 1, words: 'And the game is the newest one.' });
    assert.deepEqual([row(env, 1).since, row(env, 1).upd], [T0 + 2 * HOUR, T0 + 3 * HOUR], 'a second message does not move the time he waits since');
    audit(env);
  });

  test('one more message: only in a ticket of his own that is not closed (409 "support_closed" for any other)', async () => {
    clock.set(T0);
    const env = makeEnv({}, ON);
    const [p, other] = await players(env, 2);
    await write(env, p);
    assert.deepEqual(said(await write(env, other, { id: 1 })), [409, 'support_closed']);
    assert.deepEqual(said(await write(env, p, { id: 99 })), [409, 'support_closed']);
    answer(env, 1, 'Done, thank you.', { close: true });
    assert.deepEqual(said(await write(env, p, { id: 1, words: 'One more question, please.' })), [409, 'support_closed']);
    assert.equal(count(env, 'support_msgs'), 2, 'nothing was written');
    assert.deepEqual((await mine(env, p)).tickets.map((t) => [t.state, t.unread]), [['closed', true]], 'the closing answer is there to read');
    assert.equal((await mine(env, p)).left_today, DAY_PLAYER - 1, 'a refused message takes none of his day');
    assert.equal((await write(env, p, { words: 'One more question, please.' })).body.id, 2, 'a new ticket goes');
  });

  test('ref: his own order, withdrawal or room; one that is not his, not there or not an id at all is left out without a word', async () => {
    clock.set(T0);
    const env = makeEnv({ TEST_MODE: 'false' }, ON);
    const [p, other, c, d] = await players(env, 4);
    const order = await buyCoins(env, p);
    give(env, p, 100, 200);
    for (const x of [other, c, d]) give(env, x, 100, 0);
    const { wid } = (await post(env, p, '/v1/withdraw', { upi: 'me@ybl', amount: 100 })).body;
    const hosted = await challenge(env, p, [other], { fee: 10 });
    const theirs = await challenge(env, c, [d], { fee: 10 });
    const refs = [[p, order.oid], [p, wid], [p, hosted], [other, hosted]];
    for (const [who, ref] of refs) {
      const id = (await write(env, who, { ref, words: `About this one, please: ${ref}` })).body.id;
      assert.equal(row(env, id).ref, ref, ref);
      answer(env, id);
    }
    for (const ref of [order.oid, wid, theirs, `WA${'0'.repeat(24)}`, '0123456789abcdef', 'x', 7, null, '%', `${hosted} `]) {
      clock.add(DAY);
      const r = await write(env, other, { ref, words: `Not mine at all: ${String(ref)}` });
      assert.equal(r.status, 200, String(ref));
      assert.equal(row(env, r.body.id).ref, '', String(ref));
      answer(env, r.body.id);
    }
    audit(env);
  });

  test('the newest change first, TICKETS_SHOWN tickets at most, the newest MSGS_SHOWN messages of each, the oldest of them first', async () => {
    clock.set(T0);
    const env = makeEnv({}, ON);
    const [p] = await players(env, 1);
    for (let i = 1; i <= TICKETS_SHOWN + 2; i++) {
      env.DB.db.prepare("INSERT INTO support_tickets (pid, topic, state, at, upd, since) VALUES (?, 'idea', 'closed', ?, ?, ?)").run(p.id, T0 - DAY + i, T0 - DAY + i, T0 - DAY + i);
      env.DB.db.prepare("INSERT INTO support_msgs (ticket, who, at, words) VALUES (?, 'me', ?, 'An idea for a map.')").run(i, T0 - DAY + i);
    }
    for (let i = 0; i < MSGS_SHOWN + 5; i++) answer(env, 3, `Answer ${i}`, { at: T0 - HOUR + i });
    const list = (await mine(env, p)).tickets;
    assert.deepEqual(list.map((t) => t.id), [3, 12, 11, 10, 9, 8, 7, 6, 5, 4]);
    assert.deepEqual(list[0].msgs.map((m) => m.words), Array.from({ length: MSGS_SHOWN }, (_, i) => `Answer ${i + 5}`));
    assert.deepEqual(list[1].msgs.length, 1);
  });

  test('a recovery code takes his tickets along at once: the new phone says there is an answer before he opens the page', async () => {
    clock.set(T0);
    const env = makeEnv({}, ON);
    const [a, b, other] = [new Player('OLD'), new Player('NEW'), new Player('OTHER')];
    const code = (await hello(env, a)).body.recovery;
    await hello(env, other);
    await write(env, a);
    await write(env, other);
    answer(env, 1);
    await hello(env, b);
    assert.deepEqual((await lobby(env, b)).support, { unread: 0 });
    assert.equal((await post(env, b, '/v1/recover', { code: 'ABCD-EFGH-JKLM' })).status, 404);
    assert.equal(row(env, 1).pid, a.id, 'a refused code moves nothing');
    // nor does one that somebody else used up at the very same moment
    const { rec_hash } = q1(env, 'SELECT rec_hash FROM accounts WHERE id = ?', a.id);
    const keep = (hash) => env.DB.db.prepare('UPDATE accounts SET rec_hash = ? WHERE id = ?').run(hash, a.id);
    const batch = env.DB.batch.bind(env.DB);
    env.DB.batch = (list) => (keep(null), batch(list));
    assert.equal((await post(env, b, '/v1/recover', { code })).status, 404);
    env.DB.batch = batch;
    keep(rec_hash);
    assert.equal(row(env, 1).pid, a.id, 'a code used up meanwhile moves nothing');
    assert.equal((await post(env, b, '/v1/recover', { code })).status, 200);
    assert.deepEqual([row(env, 1).pid, row(env, 2).pid], [b.id, other.id]);
    assert.deepEqual((await lobby(env, b)).support, { unread: 1 });
    audit(env);
  });

  test('also when he moved while SUPPORT was off, one phone after the other: at his first look; an account that is blocked reads none', async () => {
    clock.set(T0);
    const env = makeEnv({}, ON);
    const [a, b, c] = [new Player('OLD'), new Player('NEW'), new Player('NEWER')];
    const code = (await hello(env, a)).body.recovery;
    await write(env, a);
    clock.add(MIN);
    const code2 = (await hello(env, b)).body.recovery;
    setCfg(env, 'support', false);
    assert.equal((await post(env, b, '/v1/recover', { code })).status, 200);
    clock.add(MIN);
    await hello(env, c);
    assert.equal((await post(env, c, '/v1/recover', { code: code2 })).status, 200);
    setCfg(env, 'support', true);
    assert.equal(row(env, 1).pid, a.id);
    answer(env, 1);
    assert.deepEqual((await mine(env, c)).tickets.map((t) => [t.id, t.state, t.unread, t.msgs.length]), [[1, 'answered', true, 2]]);
    assert.equal(row(env, 1).pid, c.id);
    assert.deepEqual((await lobby(env, c)).support, { unread: 1 });
    assert.equal((await write(env, c, { id: 1, words: 'It is me, on my new phone.' })).status, 200);
    assert.deepEqual(said(await get(env, a, '/v1/support')), [403, 'closed']);
    env.DB.db.prepare('UPDATE accounts SET closed = 1, blocked = 1 WHERE id = ?').run(c.id);
    assert.deepEqual(said(await get(env, c, '/v1/support')), [403, 'blocked']);
    audit(env);
  });

  test('a phone whose account was deleted and that began again: its new tickets go where its new player goes, and nobody of before reads them', async () => {
    clock.set(T0);
    const env = makeEnv({}, ON);
    const [phone, before, after] = [new Player('PHONE'), new Player('BEFORE'), new Player('AFTER')];
    const drop = (p) => env.DB.db.prepare('DELETE FROM accounts WHERE id = ?').run(p.id);
    const move = async (code, to) => {
      setCfg(env, 'support', false);
      assert.equal((await post(env, to, '/v1/recover', { code })).status, 200);
      setCfg(env, 'support', true);
      clock.add(MIN);
    };
    const code = (await hello(env, phone)).body.recovery;
    await hello(env, before);
    await move(code, before);
    // the team deletes the closed account; the phone's next player writes, and moves to another phone
    drop(phone);
    const code2 = (await hello(env, phone)).body.recovery;
    await write(env, phone, { words: 'I play on this phone now.' });
    assert.deepEqual((await mine(env, before)).tickets, []);
    await hello(env, after);
    await move(code2, after);
    assert.deepEqual((await mine(env, before)).tickets, [], 'he left that phone long ago');
    assert.deepEqual([row(env, 1).pid, (await mine(env, after)).tickets.map((t) => t.id), row(env, 1).pid], [phone.id, [1], after.id]);
    // the other way round: the account he moved to is gone, and that phone begins again
    const [old, next] = [new Player('OLD'), new Player('NEXT')];
    const code3 = (await hello(env, old)).body.recovery;
    await hello(env, next);
    const { id } = (await write(env, old)).body;
    await move(code3, next);
    drop(next);
    await hello(env, next);
    assert.deepEqual((await mine(env, next)).tickets, []);
    assert.equal(row(env, id).pid, old.id);
  });
});

describe('the words', () => {
  test('cleanWords: plain text with its line breaks; what cannot be seen is dropped; any script stays as it was typed', () => {
    const same = [
      'My coins are not there yet.',
      'मेरे सिक्के अभी तक नहीं आए',
      'क्‍ष और क्‌ष अलग हैं', // (with the joiners U+200D and U+200C)
      'എന്റെ നാണയങ്ങൾ കിട്ടിയില്ല',
      'میرے سکے ابھی تک نہیں آئے',
      'இன்னும் வரவில்லை, உதவுங்கள்',
      'Thanks 👍🏽 ❤️ 👨‍👩‍👧',
      '\u2764\ufe0f\u200d\u{1f525} 1\ufe0f\u20e3 \u263a\ufe0e', // (an emoji mark and a joiner in a row)
      '<b>bold</b> & "quoted" <script>alert(1)</script>',
      'first line\nsecond line\n\nthird line',
    ];
    for (const t of same) assert.equal(cleanWords(t, 1, 500), t, t);
    for (const [raw, want] of [
      ['  hello   there \t friend  ', 'hello there friend'],
      ['one\r\ntwo\rthree\u2028four\u2029five\u0085six\vseven', 'one\ntwo\nthree\nfour\nfive\nsix\nseven'],
      ['one \n \n \n\n two', 'one\n\ntwo'],
      ['a\u0000b\u0007c\u001bd', 'abcd'],
      ['pay \u202egnp.exe\u202c now', 'pay gnp.exe now'],
      ['zero\u200bwidth\u2060\ufeff\u00ad', 'zerowidth'],
      ['\ud800lone\udc00', 'lone'],
      ['private\ue000use\u{f0000}', 'privateuse'],
      ['fill\u3164er\u115f\u{e0041}', 'filler'],
      ['a\u00a0\u2003\u3000b', 'a b'],
      // (joiners and emoji marks that join nothing: at the start, after a space, a third one in a row)
      ['\u200d one\u200d \u200ctwo\ufe0f', 'one\u200d two\ufe0f'],
      ['one\n\u200c\n\ufe0ftwo', 'one\n\ntwo'],
      ['a\u200d\u200d\u200c\ufe0fb', 'a\u200d\u200db'],
      ['\u2800one\u2800 \u2800two', 'one two'],
    ]) assert.equal(cleanWords(raw, 1, 500), want, JSON.stringify(raw));
    assert.equal(cleanWords('x'.repeat(500), 10, 500), 'x'.repeat(500));
    assert.equal(cleanWords('😀'.repeat(500), 10, 500), '😀'.repeat(500), 'characters are counted, not their halves');
    for (const v of ['x'.repeat(501), 'x'.repeat(9), ' \n '.repeat(50), '\u200b'.repeat(50), '', undefined, null, 5, ['a'], {}]) assert.equal(cleanWords(v, 10, 500), null, String(v).slice(0, 20));
    // nothing to read is no message, no answer, and no nine letters more beside one
    for (const v of ['\u200d', '\u200c', '\ufe0e', '\ufe0f', '\u2800', '\u200d ', '\u200c\n', '\u200d\ufe0f\u2800']) {
      for (const [words, min, max] of [[v.repeat(50), 10, 500], [v, 1, 800], [`a${v.repeat(50)}`, 10, 500]]) {
        assert.equal(cleanWords(words, min, max), null, Buffer.from(words).toString('hex').slice(0, 40));
      }
    }
  });

  test('what a body may be: 400 "bad" for its words, topic or id; the version and the phone are never a reason', async () => {
    clock.set(T0);
    const env = makeEnv({}, ON);
    const [p] = await players(env, 1);
    for (const o of [
      { words: 'x'.repeat(WORDS_MIN - 1) }, { words: `  ${'x'.repeat(WORDS_MIN - 1)}  ` }, { words: 'x'.repeat(WORDS_MAX + 1) }, { words: undefined }, { words: 5 }, { words: ['a'.repeat(20)] },
      { topic: 'spam' }, { topic: undefined }, { topic: 'PAYMENT' }, { id: -1 }, { id: 1.5 }, { id: '1' }, { id: true },
    ]) assert.deepEqual(said(await write(env, p, o)), [400, 'bad'], JSON.stringify(o));
    assert.deepEqual(said(await post(env, p, '/v1/support/send', '[]')), [400, 'bad']);
    assert.deepEqual(said(await write(env, p, { words: 'x'.repeat(9000) })), [413, 'big']);
    assert.equal(count(env, 'support_tickets'), 0);
    // every character written as \u escapes: the longest words still fit the body, emoji too
    for (const c of ['\u0939', '\u{1F600}']) {
      const long = c.repeat(WORDS_MAX);
      const escaped = JSON.stringify({ topic: 'other', words: long, ver: 40, device: 'Phone' }).replace(/[^ -~]/g, (x) => `\\u${x.charCodeAt(0).toString(16).padStart(4, '0')}`);
      assert.deepEqual(said(await post(env, p, '/v1/support/send', escaped)), [200, 'ok'], `${escaped.length} bytes`);
      assert.equal((await mine(env, p)).tickets[0].msgs[0].words, long);
    }
    const one = (o) => messageOf({ topic: 'bug', words: 'x'.repeat(20), ...o });
    assert.deepEqual([one({ id: 0 }).id, one({ id: null }).id], [0, 0], 'no id: a new ticket');
    for (const [device, want] of [['  Phone\n Model\u202e X ', 'Phone Model X'], ['d'.repeat(100), 'd'.repeat(DEVICE_MAX)], [undefined, ''], [7, ''], [null, '']]) assert.equal(one({ device }).device, want);
    for (const [ver, want] of [[41, 41], [0, 0], [-1, 0], ['41', 0], [1.5, 0], [10 ** 9, 0], [undefined, 0]]) assert.equal(one({ ver }).ver, want, String(ver));
  });
});

describe('the limits', () => {
  test(`${OPEN_MAX} of his tickets wait at most (409 "support_open"); one that is answered makes room`, async () => {
    clock.set(T0);
    const env = makeEnv({}, ON);
    const [p] = await players(env, 1);
    for (let i = 0; i < OPEN_MAX; i++) assert.equal((await write(env, p, { words: `Ticket number ${i}` })).status, 200);
    assert.deepEqual(said(await write(env, p, { words: 'And another one here.' })), [409, 'support_open']);
    assert.equal((await write(env, p, { id: 1, words: 'More about the first one.' })).status, 200, 'his open tickets take more words');
    answer(env, 2);
    assert.equal((await write(env, p, { words: 'And another one here.' })).status, 200);
    assert.equal((await write(env, p, { id: 2, words: 'Thank you, one more thing.' })).status, 200, 'an answer can always be answered');
    assert.equal(q1(env, "SELECT COUNT(*) AS n FROM support_tickets WHERE state = 'open'").n, OPEN_MAX + 1);
  });

  test(`${DAY_PLAYER} messages of a player per IST day (429 "support_day"), in all his tickets together; the next day begins at midnight in India`, async () => {
    const env = makeEnv({}, ON);
    clock.set(Date.UTC(2026, 11, 17, 18, 0)); // 23:30 IST
    const [p] = await players(env, 1);
    const left = [];
    for (let i = 0; i < DAY_PLAYER; i++) {
      const r = await write(env, p, { id: i > 1 ? 1 + (i % 2) : 0, words: `Message number ${i}` });
      assert.equal(r.status, 200, JSON.stringify(r.body));
      left.push(r.body.left_today);
    }
    assert.deepEqual(left, [4, 3, 2, 1, 0]);
    assert.deepEqual(said(await write(env, p, { id: 1, words: 'One too many today.' })), [429, 'support_day']);
    assert.deepEqual(said(await write(env, p, { words: 'One too many today.' })), [429, 'support_day']);
    assert.equal((await mine(env, p)).left_today, 0);
    answer(env, 1);
    assert.equal((await mine(env, p)).left_today, 0, 'an answer changes nothing in it');
    clock.set(Date.UTC(2026, 11, 17, 18, 29, 59)); // 23:59:59 IST
    assert.deepEqual(said(await write(env, p, { id: 1, words: 'One too many today.' })), [429, 'support_day']);
    clock.set(Date.UTC(2026, 11, 17, 18, 30)); // 00:00 IST
    assert.equal((await mine(env, p)).left_today, DAY_PLAYER);
    assert.equal((await write(env, p, { id: 1, words: 'The next day it goes.' })).body.left_today, DAY_PLAYER - 1);
  });

  test('the day of the whole server (503 "support_full"); its last part is for players who bought coins or have an account a day old', async () => {
    clock.set(T0);
    const env = makeEnv({ TEST_MODE: 'false' }, ON);
    const [fresh, buyer, old] = await players(env, 3);
    await buyCoins(env, buyer);
    env.DB.db.prepare('UPDATE accounts SET created = created - ? WHERE id = ?').run(DAY, old.id);
    await write(env, fresh);
    assert.deepEqual(q(env, 'SELECT day, n FROM support_days'), [{ day: istDay(T0), n: 1 }], 'each message counts');
    const full = (n) => env.DB.db.prepare('UPDATE support_days SET n = ?').run(n);
    full(DAY_SERVER_NEW - 1);
    assert.equal((await write(env, fresh, { id: 1, words: 'The last one of the first part.' })).status, 200);
    assert.deepEqual(said(await write(env, fresh, { id: 1, words: 'One past the first part.' })), [503, 'support_full']);
    assert.equal((await write(env, buyer)).status, 200, 'he bought coins');
    assert.equal((await write(env, old)).status, 200, 'an account a day old');
    full(DAY_SERVER);
    for (const p of [fresh, buyer, old]) assert.deepEqual(said(await write(env, p, { words: 'The day is full now.' })), [503, 'support_full']);
    assert.equal(q1(env, 'SELECT n FROM support_days').n, DAY_SERVER, 'a refused one takes no slot');
    assert.equal((await get(env, fresh, '/v1/support')).status, 200, 'reading goes on');
    clock.add(DAY);
    assert.equal((await write(env, buyer, { words: 'The next day it goes.' })).status, 200);
    audit(env);
  });

  test(`${DAY_ADDRESS} messages from one address a day; the address is kept as a keyed hash only, in a count of its own`, async () => {
    clock.set(T0);
    const env = makeEnv({}, ON);
    const ip = '203.0.113.77';
    const list = await players(env, 3);
    assert.equal((await write(env, list[0], {}, { ip })).status, 200);
    const own = q(env, 'SELECT h, day, n FROM ip_days WHERE n = 1 ORDER BY rowid DESC LIMIT 1')[0];
    assert.match(own.h, /^[0-9a-f]{64}$/);
    assert.equal(own.day, istDay(T0));
    env.DB.db.prepare('UPDATE ip_days SET n = ? WHERE h = ?').run(DAY_ADDRESS - 1, own.h);
    assert.equal((await write(env, list[1], {}, { ip })).status, 200);
    assert.deepEqual(said(await write(env, list[2], {}, { ip })), [503, 'support_full']);
    assert.equal((await write(env, list[2], {}, { ip: '203.0.113.78' })).status, 200, 'another address goes');
    // (the restore look-ups of the same address have their own count)
    assert.equal((await post(env, list[2], '/v1/restore/find', { dev: 'd'.repeat(64) }, { ip })).body.err, 'none');
    for (const t of ['ip_days', 'support_tickets', 'support_msgs']) assert.ok(!JSON.stringify(q(env, `SELECT * FROM ${t}`)).includes('203.0.113'), t);
    clock.add(DAY);
    assert.equal((await write(env, list[2], {}, { ip })).status, 200, 'the next day it goes');
  });

  test('without the Worker secret IP_KEY the address cannot be counted: no message is taken (500 "server", the log says why), and nothing is written; reading goes on', async (t) => {
    clock.set(T0);
    const env = makeEnv({}, ON);
    const [p] = await players(env, 1);
    assert.equal((await write(env, p)).status, 200);
    const { IP_KEY } = env;
    delete env.IP_KEY;
    const log = t.mock.method(console, 'error', () => {});
    assert.deepEqual(said(await write(env, p, { id: 1, words: 'One more word about it.' })), [500, 'server']);
    assert.match(log.mock.calls[0].arguments.map(String).join(' '), /IP_KEY is not set/);
    assert.deepEqual([count(env, 'support_msgs'), q1(env, 'SELECT n FROM support_days').n], [1, 1]);
    assert.equal((await mine(env, p)).tickets[0].msgs.length, 1);
    assert.equal((await read(env, p, 1)).status, 200);
    env.IP_KEY = IP_KEY;
    assert.equal((await write(env, p, { id: 1, words: 'One more word about it.' })).status, 200);
  });
});

describe('calls that overlap, and calls sent twice', () => {
  test('the same request again (its answer was lost): the same id, nothing new; other words, another topic or another ref are new', async () => {
    clock.set(T0);
    const env = makeEnv({}, ON);
    const [p] = await players(env, 1);
    const tid = await challenge(env, p, [], { fee: 10 });
    const first = (await write(env, p)).body;
    clock.add(SEC);
    assert.deepEqual((await write(env, p)).body, { ok: true, id: first.id, left_today: first.left_today, now: T0 + SEC });
    assert.deepEqual([count(env, 'support_tickets'), count(env, 'support_msgs'), q1(env, 'SELECT n FROM support_days').n], [1, 1, 1]);
    assert.equal((await write(env, p, { ref: tid })).body.id, 2, 'the same words about a room of his: another ticket');
    assert.equal((await write(env, p, { ref: tid })).body.id, 2);
    assert.equal((await write(env, p)).body.id, 1);
    // in a ticket
    const more = { id: 1, words: 'I paid at 10 in the morning.' };
    assert.equal((await write(env, p, more)).body.left_today, DAY_PLAYER - 3);
    assert.equal((await write(env, p, more)).body.left_today, DAY_PLAYER - 3);
    assert.equal((await mine(env, p)).tickets.find((t) => t.id === 1).msgs.length, 2);
    answer(env, 1);
    assert.equal((await write(env, p, more)).body.left_today, DAY_PLAYER - 4, 'after an answer the same words are a new message');
    // (also when the day, the two waiting tickets or the whole server are full: it was taken before)
    await write(env, p, { id: 1, words: 'My fifth message of today.' });
    env.DB.db.prepare('UPDATE support_days SET n = ?').run(DAY_SERVER);
    assert.deepEqual(said(await write(env, p, { id: 1, words: 'My fifth message of today.' })), [200, 'ok']);
    assert.deepEqual(said(await write(env, p, { id: 1, words: 'Not taken before, though.' })), [429, 'support_day']);
  });

  test('twenty at the same moment: never more than his limits, one message for one text, the counters exact', async () => {
    clock.set(T0);
    const env = makeEnv({}, ON);
    const [p] = await players(env, 1);
    const same = await Promise.all(Array.from({ length: 10 }, () => postOfMany(env, p, '/v1/support/send', { topic: 'bug', words: 'The same words ten times.', ver: 40, device: '' })));
    assert.deepEqual([...new Set(same.map((r) => `${r.status} ${r.body.id}`))], ['200 1'], 'one ticket for all of them');
    const many = await Promise.all(Array.from({ length: 20 }, (_, i) => postOfMany(env, p, '/v1/support/send', { topic: 'bug', words: `Different words, number ${i}.`, ver: 40, device: '' })));
    const got = many.map((r) => r.body.err ?? 'ok');
    assert.equal(got.filter((x) => x === 'ok').length, OPEN_MAX - 1, 'the second waiting ticket');
    assert.ok(got.every((x) => ['ok', 'support_open'].includes(x)), got.join());
    const talk = await Promise.all(Array.from({ length: 20 }, (_, i) => postOfMany(env, p, '/v1/support/send', { id: 1, words: `More words, number ${i}.`, ver: 40, device: '' })));
    assert.equal(talk.filter((r) => r.status === 200).length, DAY_PLAYER - OPEN_MAX);
    assert.equal(count(env, 'support_msgs'), DAY_PLAYER);
    assert.equal(q1(env, 'SELECT n FROM support_days').n, DAY_PLAYER);
    assert.deepEqual(q(env, 'SELECT n FROM ip_days WHERE h NOT IN (SELECT h FROM ip_days ORDER BY rowid LIMIT 1)').map((r) => r.n), [DAY_PLAYER]);
  });

  test('an account deleted between the signature and the write: 401 "hello", nothing written', async () => {
    clock.set(T0);
    const env = makeEnv({}, ON);
    const [p] = await players(env, 1);
    const batch = env.DB.batch.bind(env.DB);
    env.DB.batch = (list) => {
      env.DB.db.prepare('DELETE FROM accounts WHERE id = ?').run(p.id);
      return batch(list);
    };
    assert.deepEqual(said(await write(env, p)), [401, 'hello']);
    assert.deepEqual([count(env, 'support_tickets'), count(env, 'support_msgs'), count(env, 'support_days')], [0, 0, 0]);
  });

  test('the team answers one of his two waiting tickets in the moment his new one is refused: it goes after all', async () => {
    clock.set(T0);
    const env = makeEnv({}, ON);
    const [p] = await players(env, 1);
    await write(env, p);
    await write(env, p, { topic: 'bug', words: 'And the lobby stays black.' });
    const batch = env.DB.batch.bind(env.DB);
    let calls = 0;
    env.DB.batch = async (list) => {
      const r = await batch(list);
      if (++calls === 1) answer(env, 1);
      return r;
    };
    assert.deepEqual((await write(env, p, { topic: 'idea', words: 'A map with more rain.' })).body, { ok: true, id: 3, left_today: DAY_PLAYER - 3, now: T0 });
    assert.deepEqual([calls, count(env, 'support_msgs')], [2, 4]);
  });
});

describe('the answers he has not read', () => {
  test('up to the time he saw, or all; never another player\'s; the count of all his tickets', async () => {
    clock.set(T0);
    const env = makeEnv({}, ON);
    const [p, other] = await players(env, 2);
    await write(env, p);
    await write(env, p, { topic: 'idea', words: 'A map with a river, please.' });
    for (const [id, at] of [[1, 1], [1, 2], [1, 3], [2, 4]]) answer(env, id, `Answer at ${at}`, { at: T0 + at });
    assert.deepEqual((await lobby(env, p)).support, { unread: 4 });
    assert.equal((await read(env, other, 1)).body.unread, 0);
    assert.deepEqual((await lobby(env, p)).support, { unread: 4 }, 'nobody else reads them for him');
    assert.equal((await read(env, p, 1, { at: T0 + 2 })).body.unread, 2, 'the third came after what he saw');
    assert.equal((await read(env, p, 1, { at: T0 + 1 })).body.unread, 2, 'a late request takes nothing back');
    assert.equal((await read(env, p, 1)).body.unread, 1);
    assert.equal((await read(env, p, 1)).body.unread, 1);
    assert.equal((await read(env, p, 99)).body.unread, 1);
    assert.equal((await read(env, p, 2)).body.unread, 0);
    for (const b of [{}, { id: 0 }, { id: '1' }, { id: 1.5 }, { id: 1, at: -1 }, { id: 1, at: 'x' }]) assert.deepEqual(said(await post(env, p, '/v1/support/read', b)), [400, 'bad'], JSON.stringify(b));
  });

  test(`the lobby's count stops at ${UNREAD_MAX}, beside the INBOX; off again, it is gone`, async () => {
    clock.set(T0);
    const env = makeEnv({}, { ...ON, notes: true });
    const [p] = await players(env, 1);
    await write(env, p);
    for (let i = 0; i < 30; i++) answer(env, 1, `Answer ${i}`);
    const l = await lobby(env, p);
    assert.deepEqual([l.support, l.inbox.unread], [{ unread: UNREAD_MAX }, 0]);
    setCfg(env, 'support', false);
    assert.ok(!('support' in (await lobby(env, p))));
  });

  test('every call reads only the rows of the player it is for, each statement through an index (EXPLAIN)', async () => {
    clock.set(T0);
    const env = makeEnv({}, ON);
    const [p] = await players(env, 1);
    const asked = new Set();
    const prepare = env.DB.prepare.bind(env.DB);
    env.DB.prepare = (sql) => (asked.add(sql), prepare(sql));
    await write(env, p);
    await write(env, p, { id: 1, words: 'One more message in it.' });
    await write(env, p, { id: 7 });
    await mine(env, p);
    await read(env, p, 1);
    await lobby(env, p);
    const mineOnly = [...asked].filter((sql) => /support_/.test(sql));
    assert.ok(mineOnly.length >= 10 && mineOnly.includes(UNREAD_SQL), `${mineOnly.length} statements`);
    for (const sql of mineOnly) {
      const n = Math.max(0, ...[...sql.matchAll(/\?(\d+)/g)].map((m) => Number(m[1])));
      const plan = env.DB.db.prepare(`EXPLAIN QUERY PLAN ${sql}`).all(...Array(n).fill(1)).map((r) => r.detail).join('\n');
      assert.doesNotMatch(plan, /SCAN (support_|ledger|accounts|pay_orders|withdrawals|entries|ip_days|a\b|l\b|m\b)|support_tickets_state|ledger_kind_n/, `${sql}\n${plan}`);
    }
  });
});

describe('the upkeep, once an hour', () => {
  const at = (h, m = 0) => Date.UTC(2026, 11, 18, h, m);

  test(`closed ${AUTO_CLOSE_D} days after an answer without a word from him; deleted ${KEEP_D} days after that; one that waits for the team never`, async () => {
    clock.set(T0);
    const env = makeEnv({}, ON);
    const [p] = await players(env, 1);
    await write(env, p);
    await write(env, p, { topic: 'bug', words: 'The game stops at the start.' });
    answer(env, 1);
    clock.set(T0 + AUTO_CLOSE_D * DAY);
    assert.deepEqual(await sweepSupport(env, Date.now()), { closed: 0, deleted: 0, orphans: 0 });
    clock.add(1);
    assert.deepEqual(await sweepSupport(env, Date.now()), { closed: 1, deleted: 0, orphans: 0 });
    const closed = Date.now();
    assert.deepEqual([row(env, 1).state, row(env, 1).upd, row(env, 1).since, row(env, 1).closed_by], ['closed', closed, closed, '']);
    assert.deepEqual((await mine(env, p)).tickets.map((t) => [t.id, t.state]), [[1, 'closed'], [2, 'open']]);
    assert.equal((await mine(env, p)).tickets[0].unread, true, 'an answer he never read is still there to read');
    clock.set(closed + KEEP_D * DAY);
    assert.equal((await sweepSupport(env, Date.now())).deleted, 0);
    clock.add(1);
    assert.equal((await sweepSupport(env, Date.now())).deleted, 1);
    assert.deepEqual(q(env, 'SELECT id, state FROM support_tickets'), [{ id: 2, state: 'open' }]);
    assert.deepEqual(q(env, 'SELECT ticket FROM support_msgs').map((m) => m.ticket), [2], 'its messages went with it');
  });

  test('from the cron: in the first minutes of an hour only', async () => {
    const env = makeEnv({}, ON);
    clock.set(at(1));
    const [p] = await players(env, 1);
    await write(env, p);
    answer(env, 1, undefined, { at: at(1) - 8 * DAY });
    clock.set(at(2, 5));
    await sweep(env);
    assert.equal(row(env, 1).state, 'answered');
    clock.set(at(3, 4));
    await sweep(env);
    assert.equal(row(env, 1).state, 'closed');
  });

  test(`at most ${SWEEP_ROWS} tickets a run; old day counters go; tickets of no account go once a day; whatever the setting says`, async () => {
    const env = makeEnv();
    clock.set(at(10));
    const [p] = await players(env, 1);
    const add = env.DB.db.prepare("INSERT INTO support_tickets (pid, topic, state, at, upd, since) VALUES (?, 'bug', ?, 1, 1, 1) RETURNING id");
    const words = env.DB.db.prepare("INSERT INTO support_msgs (ticket, who, at, words) VALUES (?, 'me', 1, 'words')");
    const make = (pid, state) => words.run(add.get(pid, state).id);
    for (let i = 0; i < SWEEP_ROWS + 1; i++) {
      make(p.id, 'answered');
      make(p.id, 'closed');
    }
    make('f'.repeat(32), 'open');
    const days = env.DB.db.prepare('INSERT INTO support_days (day, n) VALUES (?, 5)');
    for (const d of [0, 1, DAYS_KEPT, DAYS_KEPT + 1]) days.run(istDay(Date.now()) - d);
    assert.deepEqual(await sweepSupport(env, Date.now()), { closed: SWEEP_ROWS, deleted: SWEEP_ROWS, orphans: 0 });
    assert.deepEqual(q(env, 'SELECT day FROM support_days ORDER BY day DESC').map((r) => istDay(Date.now()) - r.day), [0, 1, DAYS_KEPT]);
    assert.deepEqual(await sweepSupport(env, Date.now()), { closed: 1, deleted: 1, orphans: 0 });
    assert.deepEqual(q(env, 'SELECT state, COUNT(*) AS n FROM support_tickets GROUP BY state').map((r) => [r.state, r.n]), [['closed', SWEEP_ROWS + 1], ['open', 1]]);
    clock.set(at(23)); // 04:30 IST
    assert.equal((await sweepSupport(env, Date.now())).orphans, 1);
    assert.equal(q1(env, "SELECT COUNT(*) AS n FROM support_tickets WHERE state = 'open'").n, 0);
    assert.equal(count(env, 'support_msgs'), count(env, 'support_tickets'), 'no message without its ticket');
  });
});
