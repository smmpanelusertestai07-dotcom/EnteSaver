// Signed calls, hello / accounts, daily coins, the rate and per-IP limits, input limits.
import assert from 'node:assert/strict';
import { createHash, generateKeyPairSync, sign } from 'node:crypto';
import { after, before, describe, test } from 'node:test';
import worker from '../src/index.js';
import { MAX_ACCOUNTS, NEW_ACCOUNTS_PER_IP, RATE, RATE_WINDOW, SEEN_STEP } from '../src/config.js';
import { pemDer } from '../src/auth.js';
import {
  MIN,
  Player,
  SEC,
  T0,
  audit,
  call,
  clock,
  get,
  hello,
  ipDayOf,
  makeEnv,
  makeKeys,
  post,
  q,
  q1,
  send,
  setCfg,
  sha256,
  signedRequest,
  sweep,
} from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(40);
});
after(() => clock.restore());

const CODE_RE = /^[A-HJ-NP-Z]{4}-[A-HJ-NP-Z]{4}-[A-HJ-NP-Z]{4}$/;

describe('status', () => {
  test('GET /v1/status needs no signature and says the fees, the mode and every runtime setting', async () => {
    const env = makeEnv({}, {});
    const r = await send(env, new Request('http://wa.test/v1/status'));
    assert.equal(r.status, 200);
    assert.deepEqual(r.body, {
      ok: true,
      v: 1,
      test_mode: true,
      fees: [5, 10, 20, 30, 40, 50],
      cfg: {
        fees: [5, 10, 20, 30, 40, 50],
        packs: [
          { id: 'p10', coins: 10, inr: '10.00' },
          { id: 'p50', coins: 50, inr: '50.00' },
          { id: 'p100', coins: 100, inr: '100.00' },
          { id: 'p500', coins: 500, inr: '500.00' },
        ],
        withdraw_amounts: [100],
        features: { buy: true, paid: true, withdraw: true, gift: true },
        notice: '',
        maintenance: '',
        min_version_code: 0,
        update_url: '',
        chat_keep_h: 24,
        max_accounts: 100,
        signup_bonus: 10,
        gift_amounts: [1, 5, 10],
        gift_daily_max: 50,
        withdraw_min_bought: 10,
      },
      now: T0,
    });
    const off = await send(makeEnv({ TEST_MODE: 'false' }), new Request('http://wa.test/v1/status'));
    assert.equal(off.body.test_mode, false);
    assert.equal(env.DB.calls, 1, 'one read of the settings');
    await send(env, new Request('http://wa.test/v1/status'));
    assert.equal(env.DB.calls, 1, 'then kept for a while (SETTINGS_TTL)');
  });

  test('unknown route 404, wrong method 405, buy 501 "soon"', async () => {
    const env = makeEnv();
    const p = new Player('A');
    assert.equal((await send(env, new Request('http://wa.test/v1/nothing'))).status, 404);
    assert.equal((await send(env, new Request('http://wa.test/v1/t/0123456789abcdef/explode'))).status, 404);
    assert.equal((await send(env, new Request('http://wa.test/v1/status', { method: 'POST' }))).body.err, 'method');
    await hello(env, p);
    const b = await post(env, p, '/v1/buy', { pack: 100 });
    assert.deepEqual([b.status, b.body.err], [501, 'soon']);
  });

  test('every JSON answer carries HSTS and nosniff', async () => {
    const env = makeEnv();
    const p = new Player('H');
    await hello(env, p);
    const answers = [
      await worker.fetch(new Request('http://wa.test/v1/status'), env),
      await worker.fetch(new Request('http://wa.test/v1/nothing'), env),
      await worker.fetch(new Request('http://wa.test/v1/status', { method: 'POST' }), env),
      await worker.fetch(signedRequest(p, 'GET', '/v1/me'), env),
      await worker.fetch(signedRequest(p, 'GET', '/v1/me', undefined, { sig: 'AAAA' }), env),
      await worker.fetch(signedRequest(p, 'GET', '/v1/me'), { ...env, DB: { prepare() { throw new Error('db down'); } } }),
    ];
    assert.deepEqual(answers.map((r) => r.status), [200, 404, 405, 200, 401, 500]);
    for (const r of answers) {
      assert.equal(r.headers.get('content-type'), 'application/json; charset=utf-8');
      assert.equal(r.headers.get('strict-transport-security'), 'max-age=63072000; includeSubDomains');
      assert.equal(r.headers.get('x-content-type-options'), 'nosniff');
      assert.equal(r.headers.get('cache-control'), 'no-store');
    }
  });
});

describe('hello', () => {
  test('the first hello makes the account: start coins, a one-time recovery code (only its hash kept)', async () => {
    const env = makeEnv();
    const p = new Player('ALPHA');
    const r = await hello(env, p);
    assert.equal(r.status, 200);
    assert.equal(r.body.id, p.id);
    assert.equal(r.body.coins, 200);
    assert.equal(r.body.fresh, true);
    assert.equal(r.body.daily, 0); // the start coins are the creation day's coins
    assert.match(r.body.recovery, CODE_RE);
    const row = q1(env, 'SELECT * FROM accounts WHERE id = ?', p.id);
    assert.equal(row.rec_hash, sha256(r.body.recovery.replaceAll('-', '')));
    assert.equal(row.pk, p.pk);
    const letters = r.body.recovery.replaceAll('-', '');
    for (const t of ['accounts', 'ledger', 'entries', 'challenges', 'ip_days']) {
      assert.ok(!JSON.stringify(q(env, `SELECT * FROM ${t}`)).includes(letters), `no recovery code in ${t}`);
    }
    assert.deepEqual(q(env, 'SELECT d, kind, bal FROM ledger WHERE pid = ?', p.id), [{ d: 200, kind: 'start', bal: 200 }]);

    const again = await hello(env, p, { name: 'BRAVO' });
    assert.deepEqual([again.body.fresh, again.body.recovery, again.body.coins, again.body.daily], [false, '', 200, 0]);
    assert.equal(q1(env, 'SELECT name FROM accounts WHERE id = ?', p.id).name, 'BRAVO');
    audit(env);
  });

  test('hello carries update_url', async () => {
    // (the runtime setting, as /v1/status has it: "" for none, else a link on the download site)
    const env = makeEnv();
    const keys = ['id', 'coins', 'win_coins', 'bought', 'fresh', 'recovery', 'daily', 'bonus', 'update_url'];
    const [p, p2] = [new Player('UPD1', { ip: '203.0.113.71' }), new Player('UPD2', { ip: '203.0.113.73' })];
    const first = await hello(env, p);
    assert.deepEqual([first.status, Object.keys(first.body).filter((k) => k !== 'ok' && k !== 'now'), first.body.update_url], [200, keys, '']);
    const link = 'https://wa-dl.wolfarena.workers.dev/abc123/';
    setCfg(env, 'update_url', link);
    const again = await hello(env, p);
    assert.deepEqual([again.status, Object.keys(again.body).filter((k) => k !== 'ok' && k !== 'now'), again.body.update_url], [200, keys, link]);
    const made = await hello(env, p2);
    assert.deepEqual([made.status, made.body.fresh, made.body.update_url], [200, true, link], 'the hello that makes an account too');
    assert.equal((await send(env, new Request('http://wa.test/v1/status'))).body.cfg.update_url, link, 'and /v1/status still');
  });

  test('recovery codes are 12 letters without I or O, all different', async () => {
    const env = makeEnv();
    const seen = new Set();
    for (let i = 0; i < 8; i++) {
      const r = await hello(env, new Player(`P${i}`, { ip: `203.0.113.${i}` }));
      assert.match(r.body.recovery, CODE_RE);
      seen.add(r.body.recovery);
    }
    assert.equal(seen.size, 8);
  });

  test('daily coins: the first hello of an IST day (UTC+5:30) adds 50, once', async () => {
    const env = makeEnv();
    const p = new Player('D');
    clock.set(Date.UTC(2026, 11, 3, 18, 0)); // 23:30 IST, Dec 3
    await hello(env, p);
    clock.set(Date.UTC(2026, 11, 3, 18, 29)); // 23:59 IST: same IST day
    assert.equal((await hello(env, p)).body.daily, 0);
    clock.set(Date.UTC(2026, 11, 3, 18, 30)); // 00:00 IST, Dec 4
    const r = await hello(env, p);
    assert.deepEqual([r.body.daily, r.body.coins], [50, 250]);
    assert.equal((await hello(env, p)).body.daily, 0);
    // two hellos of a new day at once: the coins come once
    clock.add(24 * 60 * MIN);
    const both = await Promise.all([hello(env, p), hello(env, p)]);
    assert.deepEqual(both.map((x) => x.body.daily).sort(), [0, 50]);
    assert.equal(q1(env, "SELECT COUNT(*) AS n FROM ledger WHERE pid = ? AND kind = 'daily'", p.id).n, 2);
    audit(env);
    clock.set(T0);
  });

  test('TEST_MODE off: no start coins and no daily coins', async () => {
    const env = makeEnv({ TEST_MODE: 'false' });
    const p = new Player('Z');
    const r = await hello(env, p);
    assert.deepEqual([r.body.coins, r.body.fresh], [0, true]);
    clock.add(24 * 60 * MIN);
    assert.deepEqual([(await hello(env, p)).body.daily, (await get(env, p, '/v1/me')).body.coins], [0, 0]);
    assert.equal(q(env, 'SELECT * FROM ledger').length, 0);
    clock.set(T0);
  });

  test('name: 1..16 printable characters, trimmed', async () => {
    const env = makeEnv();
    for (const name of ['', '   ', 'A'.repeat(17), 'BAD\u0007', 'X‮Y', 'TAB\tX', 7, null]) {
      const r = await post(env, new Player('N'), '/v1/hello', { pk: 'x', name, ver: '1' });
      assert.deepEqual([r.status, r.body.err], [400, 'bad'], JSON.stringify(name));
    }
    const p = new Player('N');
    const r = await hello(env, p, { name: '  WOLF 99  ' });
    assert.equal(r.status, 200);
    assert.equal(q1(env, 'SELECT name FROM accounts WHERE id = ?', p.id).name, 'WOLF 99');
    const p16 = new Player('N');
    assert.equal((await hello(env, p16, { name: 'ÀÉÎÕÜ-ÑÇ_.123456'.slice(0, 16) })).status, 200);
  });

  test('ver: the version name (<= 24 characters) or the version code', async () => {
    const env = makeEnv();
    for (const ver of ['v'.repeat(25), -1, 1.5, null, true, 'A\u0000']) {
      const r = await post(env, new Player('N'), '/v1/hello', { pk: 'x', name: 'N', ver });
      assert.deepEqual([r.status, r.body.err], [400, 'bad'], JSON.stringify(ver));
    }
    const p = new Player('N');
    assert.equal((await post(env, p, '/v1/hello', { pk: p.pk, name: 'N', ver: 28 })).status, 200);
    assert.equal(q1(env, 'SELECT ver FROM accounts WHERE id = ?', p.id).ver, '28');
    assert.equal((await post(env, p, '/v1/hello', { pk: p.pk, name: 'N', ver: '1.11.1' })).status, 200);
    assert.equal(q1(env, 'SELECT ver FROM accounts WHERE id = ?', p.id).ver, '1.11.1');
  });

  test('the key: id = the start of SHA-256(pk text); RSA-2048 only; one spelling per key', async () => {
    const env = makeEnv();
    const p = new Player('K');
    assert.equal(p.pk.length, 451);
    assert.ok(pemDer(p.pk));
    // the id must belong to the key
    const other = new Player('O');
    const wrongId = await post(env, p, '/v1/hello', { pk: other.pk, name: 'K' });
    assert.deepEqual([wrongId.status, wrongId.body.err], [401, 'sig']);
    // signed with another key than the one in the body
    const forged = await post(env, other, '/v1/hello', { pk: other.pk, name: 'O' }, { signKey: p.sk });
    assert.deepEqual([forged.status, forged.body.err], [401, 'sig']);
    // other spellings / sizes / kinds of key
    const kinds = [
      p.pk.replaceAll('\n', '\r\n'),
      p.pk.slice(0, -1),
      p.pk.replace(/\n(?=[^\n]*\n-----END)/, ''),
      generateKeyPairSync('rsa', { modulusLength: 1024, publicKeyEncoding: { type: 'spki', format: 'pem' }, privateKeyEncoding: { type: 'pkcs8', format: 'pem' } }).publicKey,
      generateKeyPairSync('rsa', { modulusLength: 2048, publicExponent: 3, publicKeyEncoding: { type: 'spki', format: 'pem' }, privateKeyEncoding: { type: 'pkcs8', format: 'pem' } }).publicKey,
      generateKeyPairSync('ec', { namedCurve: 'P-256', publicKeyEncoding: { type: 'spki', format: 'pem' }, privateKeyEncoding: { type: 'pkcs8', format: 'pem' } }).publicKey,
    ];
    for (const pk of kinds) {
      const id = createHash('sha256').update(pk).digest('hex').slice(0, 32);
      const r = await post(env, p, '/v1/hello', { pk, name: 'K' }, { id });
      assert.deepEqual([r.status, r.body.err], [400, 'bad']);
    }
    // a 4096-bit key's text is longer than 600 characters
    const big = generateKeyPairSync('rsa', { modulusLength: 4096, publicKeyEncoding: { type: 'spki', format: 'pem' }, privateKeyEncoding: { type: 'pkcs8', format: 'pem' } });
    assert.ok(big.publicKey.length > 600);
    const r = await post(env, p, '/v1/hello', { pk: big.publicKey, name: 'K' }, { id: createHash('sha256').update(big.publicKey).digest('hex').slice(0, 32), signKey: big.privateKey });
    assert.deepEqual([r.status, r.body.err], [400, 'bad']);
    assert.equal(q(env, 'SELECT * FROM accounts').length, 0);
  });
});

describe('signatures', () => {
  test('unknown id: 401 "hello"', async () => {
    const env = makeEnv();
    const r = await get(env, new Player('U'), '/v1/me');
    assert.deepEqual([r.status, r.body.err], [401, 'hello']);
  });

  test('bad signatures: 401 "sig" (another key, body, path, query, method, ts, garbage)', async () => {
    const env = makeEnv();
    const p = new Player('S');
    const x = new Player('X');
    await hello(env, p);
    const bads = [
      () => get(env, p, '/v1/me', { signKey: x.sk }),
      () => post(env, p, '/v1/t/0123456789abcdef/join', { a: 1 }, { signBody: '{"a":2}' }),
      () => get(env, p, '/v1/me', { signPath: '/v1/lobby' }),
      () => get(env, p, '/v1/lobby?since=5', { signPath: '/v1/lobby?since=6' }),
      () => get(env, p, '/v1/me', { signMethod: 'POST' }),
      () => get(env, p, '/v1/me', { sig: 'AAAA' }),
      () => get(env, p, '/v1/me', { sig: 'not base64!' }),
      () => get(env, p, '/v1/me', { sig: '' }),
      () => get(env, p, '/v1/me', { id: p.id.toUpperCase() }),
      () => get(env, p, '/v1/me', { ts: '0012' }),
      () => get(env, p, '/v1/me', { ts: 'soon' }),
    ];
    for (const b of bads) {
      const r = await b();
      assert.deepEqual([r.status, r.body.err], [401, 'sig']);
    }
    // a signature made for one ts does not pass with another
    const req = signedRequest(p, 'GET', '/v1/me');
    const h = new Headers(req.headers);
    h.set('x-wa-ts', String(p.ts + 5));
    const moved = await send(env, new Request(req.url, { headers: h }));
    assert.deepEqual([moved.status, moved.body.err], [401, 'sig']);
    assert.equal((await get(env, p, '/v1/me')).status, 200);
  });

  test('old and replayed timestamps: 409 "ts" with the last one taken', async () => {
    const env = makeEnv();
    const p = new Player('R');
    await hello(env, p);
    clock.add(SEEN_STEP); // (a GET writes its account row at most once a minute: this one does)
    const req = signedRequest(p, 'GET', '/v1/me');
    const copy = req.clone();
    assert.equal((await send(env, req)).status, 200);
    const replay = await send(env, copy);
    assert.deepEqual([replay.status, replay.body.err, replay.body.last], [409, 'ts', p.ts]);
    const old = await get(env, p, '/v1/me', { ts: p.ts - 1000 });
    assert.deepEqual([old.status, old.body.err], [409, 'ts']);
    // the client's fix: ts = max(now, last + 1)
    const fixed = await get(env, p, '/v1/me', { ts: Math.max(Date.now(), replay.body.last + 1) });
    assert.equal(fixed.status, 200);
    // a replayed money call changes nothing
    const tidReq = signedRequest(p, 'POST', '/v1/t/create', { code: '111111', name: 'R', size: 1, fee: 5 });
    const tidCopy = tidReq.clone();
    assert.equal((await send(env, tidReq)).status, 200);
    assert.equal((await send(env, tidCopy)).body.err, 'ts');
    assert.equal(q(env, 'SELECT * FROM challenges').length, 1);
    audit(env);
    clock.set(T0);
  });

  test('two calls with the same ts at once: only one is taken', async () => {
    const env = makeEnv();
    const p = new Player('C');
    await hello(env, p);
    clock.add(SEEN_STEP); // (GETs that write the account row)
    const ts = p.nextTs();
    const rs = await Promise.all([1, 2, 3].map(() => get(env, p, '/v1/me', { ts })));
    assert.deepEqual(rs.map((r) => r.status).sort(), [200, 409, 409]);
    const posts = await Promise.all([1, 2, 3].map(() => post(env, p, '/v1/restore/forget', {}, { ts: ts + 1 })));
    assert.deepEqual(posts.map((r) => r.status).sort(), [200, 409, 409]);
    clock.set(T0);
  });

  test('a closed account (its coins moved by a recovery) is refused: 403 "closed"', async () => {
    const env = makeEnv();
    const a = new Player('OLD');
    const b = new Player('NEW', { ip: '203.0.113.99' });
    const code = (await hello(env, a)).body.recovery;
    await hello(env, b);
    assert.equal((await post(env, b, '/v1/recover', { code })).status, 200);
    for (const r of [await get(env, a, '/v1/me'), await hello(env, a)]) assert.deepEqual([r.status, r.body.err], [403, 'closed']);
  });

  test('an account the admin panel blocked (closed = 1, blocked = 1) is refused: 403 "blocked"; unblocked it works again', async () => {
    const env = makeEnv();
    const a = new Player('BLK');
    await hello(env, a);
    q(env, 'UPDATE accounts SET closed = 1, blocked = 1 WHERE id = ?', a.id);
    for (const r of [await get(env, a, '/v1/me'), await hello(env, a), await get(env, a, '/v1/lobby'), await post(env, a, '/v1/restore/forget')]) {
      assert.deepEqual([r.status, r.body.err], [403, 'blocked']);
    }
    q(env, 'UPDATE accounts SET closed = 0, blocked = 0 WHERE id = ?', a.id);
    assert.equal((await get(env, a, '/v1/me')).status, 200);
  });
});

describe('limits', () => {
  test(`more than ${RATE} calls a minute from one id: 429 "slow"`, async () => {
    const env = makeEnv();
    const p = new Player('L');
    await hello(env, p); // call 1
    for (let i = 2; i <= RATE; i++) assert.equal((await get(env, p, '/v1/me')).status, 200);
    const r = await get(env, p, '/v1/me');
    assert.deepEqual([r.status, r.body.err], [429, 'slow']);
    const other = new Player('M', { ip: '203.0.113.50' });
    assert.equal((await hello(env, other)).status, 200, 'per id');
    clock.add(MIN);
    assert.equal((await get(env, p, '/v1/me')).status, 200);
    clock.set(T0);
  });

  // (what the database holds of an account's calls, and the rows it has written in all)
  const rateRow = (env, p) => q1(env, 'SELECT last_ts, seen, rate_n, rate_win FROM accounts WHERE id = ?', p.id);
  const changes = (env) => env.DB.db.prepare('SELECT total_changes() AS n').get().n;

  test('rate limit: a refused call writes nothing (changes 0)', async () => {
    const env = makeEnv();
    const p = new Player('RL');
    await hello(env, p); // call 1
    for (let i = 2; i <= RATE; i++) assert.equal((await post(env, p, '/v1/restore/forget')).status, 200, `call ${i}`);
    const row = rateRow(env, p);
    assert.deepEqual([row.rate_n, row.rate_win], [RATE, T0]);
    const before = changes(env);
    for (const r of [await post(env, p, '/v1/restore/forget'), await hello(env, p), await get(env, p, '/v1/me')]) {
      assert.deepEqual([r.status, r.body.err], [429, 'slow']);
    }
    assert.equal(changes(env) - before, 0, 'nothing written');
    assert.deepEqual(rateRow(env, p), row, 'the ts of a refused call is not taken');
    // two at once with one call left in the window: one is taken, the other refused without a write
    clock.add(RATE_WINDOW);
    for (let i = 1; i < RATE; i++) assert.equal((await post(env, p, '/v1/restore/forget')).status, 200, `call ${i}`);
    const left = changes(env);
    const two = await Promise.all([1, 2].map(() => post(env, p, '/v1/restore/forget')));
    assert.deepEqual(two.map((r) => [r.status, r.body.err ?? '']).sort(), [[200, ''], [429, 'slow']]);
    assert.deepEqual([rateRow(env, p).rate_n, changes(env) - left], [RATE, 1], 'one row written: the call taken');
    clock.set(T0);
  });

  test('lobby polling for 10 minutes writes at most 10 account rows', async () => {
    const env = makeEnv();
    const p = new Player('POLL');
    await hello(env, p);
    env.DB.db.exec(`CREATE TABLE acct_writes (n INTEGER NOT NULL); INSERT INTO acct_writes VALUES (0);
      CREATE TRIGGER acct_writes_up AFTER UPDATE ON accounts BEGIN UPDATE acct_writes SET n = n + 1; END;`);
    let polls = 0;
    for (let t = 20 * SEC; t <= 10 * MIN; t += 20 * SEC) {
      clock.set(T0 + t);
      const r = await get(env, p, '/v1/lobby');
      assert.equal(r.status, 200, `the poll at ${t / SEC} s`);
      polls++;
    }
    const n = q1(env, 'SELECT n FROM acct_writes').n;
    assert.deepEqual([polls, n], [30, 10], 'one write a minute, not one a poll');
    assert.equal(rateRow(env, p).seen, T0 + 10 * MIN, 'seen to the minute');
    clock.set(T0);
  });

  test('an older ts is still 409 after GETs that did not write', async () => {
    const env = makeEnv();
    const p = new Player('OLDTS');
    await hello(env, p);
    const taken = rateRow(env, p).last_ts;
    for (let i = 0; i < 3; i++) assert.equal((await get(env, p, '/v1/me')).status, 200);
    assert.equal(rateRow(env, p).last_ts, taken, 'the GETs wrote nothing');
    for (const ts of [taken, taken - 1, taken - 1000]) {
      const r = await get(env, p, '/v1/me', { ts });
      assert.deepEqual([r.status, r.body.err, r.body.last], [409, 'ts', taken], String(ts));
    }
    const old = await post(env, p, '/v1/restore/forget', {}, { ts: taken });
    assert.deepEqual([old.status, old.body.err, old.body.last], [409, 'ts', taken]);
    // a minute on: the next GET writes its ts, and an older one is 409 again
    clock.add(SEEN_STEP);
    const ts = p.nextTs();
    assert.equal((await get(env, p, '/v1/me', { ts })).status, 200);
    assert.equal(rateRow(env, p).last_ts, ts);
    const again = await get(env, p, '/v1/me', { ts: ts - 1 });
    assert.deepEqual([again.status, again.body.err, again.body.last], [409, 'ts', ts]);
    clock.set(T0);
  });

  test('a GET within the minute is answered without a write and still needs a newer ts', async () => {
    const env = makeEnv();
    const p = new Player('NOWRITE');
    await hello(env, p);
    const row = rateRow(env, p);
    const before = changes(env);
    clock.add(SEEN_STEP - 1);
    const req = signedRequest(p, 'GET', '/v1/me');
    const copy = req.clone();
    const r = await send(env, req);
    assert.deepEqual([r.status, r.body.id], [200, p.id]);
    assert.equal(changes(env) - before, 0, 'nothing written');
    assert.deepEqual(rateRow(env, p), row);
    // (the same GET again inside the minute only reads)
    assert.equal((await send(env, copy)).status, 200);
    const stale = await get(env, p, '/v1/me', { ts: row.last_ts });
    assert.deepEqual([stale.status, stale.body.err, stale.body.last], [409, 'ts', row.last_ts]);
    // a POST writes as before
    const ts = p.nextTs();
    assert.equal((await post(env, p, '/v1/restore/forget', {}, { ts })).status, 200);
    assert.deepEqual([rateRow(env, p).last_ts, rateRow(env, p).seen], [ts, T0 + SEEN_STEP - 1]);
    // SEEN_STEP after the last write, a GET writes again
    clock.set(T0 + 2 * SEEN_STEP - 1);
    const g = p.nextTs();
    assert.equal((await get(env, p, '/v1/me', { ts: g })).status, 200);
    assert.deepEqual([rateRow(env, p).last_ts, rateRow(env, p).seen], [g, T0 + 2 * SEEN_STEP - 1]);
    clock.set(T0);
  });

  test('GET flood in one isolate: 429 without a D1 write', async () => {
    const env = makeEnv();
    const p = new Player('FLOOD');
    await hello(env, p); // call 1, written
    for (let i = 2; i <= RATE; i++) assert.equal((await get(env, p, '/v1/me')).status, 200, `call ${i}`);
    const row = rateRow(env, p);
    assert.deepEqual([row.rate_n, row.rate_win], [1, T0], 'only the hello was written');
    const [calls, written] = [env.DB.calls, changes(env)];
    for (let i = 0; i < 5; i++) {
      const r = await get(env, p, '/v1/lobby');
      assert.deepEqual([r.status, r.body.err], [429, 'slow']);
    }
    assert.deepEqual([env.DB.calls - calls, changes(env) - written], [0, 0], 'no database call at all');
    // a POST of the same window is refused too, without a write (it reads the account first)
    const post1 = await post(env, p, '/v1/restore/forget');
    assert.deepEqual([post1.status, post1.body.err, changes(env) - written], [429, 'slow', 0]);
    const other = new Player('FLOOD2', { ip: '203.0.113.51' });
    assert.equal((await hello(env, other)).status, 200, 'per id');
    assert.equal((await get(env, other, '/v1/me')).status, 200);
    // the next window: answered again
    clock.add(RATE_WINDOW);
    assert.equal((await get(env, p, '/v1/me')).status, 200);
    clock.set(T0);
  });

  test('the server takes at most MAX_ACCOUNTS accounts: then 403 "server_full"; existing ones still work', async () => {
    assert.equal(MAX_ACCOUNTS, 100);
    const env = makeEnv({ MAX_ACCOUNTS: '3' });
    const ps = [0, 1, 2].map((i) => new Player(`CAP${i}`, { ip: `198.51.100.${i + 1}` }));
    for (const p of ps) assert.equal((await hello(env, p)).status, 200);
    const late = new Player('CAPX', { ip: '198.51.100.9' });
    const r = await hello(env, late);
    assert.deepEqual([r.status, r.body.err], [403, 'server_full']);
    assert.equal(q1(env, 'SELECT COUNT(*) AS n FROM accounts').n, 3);
    clock.add(MIN);
    assert.equal((await hello(env, ps[0])).status, 200, 'an existing account says hello as before');
    clock.set(T0);
  });

  test(`new accounts per IP: ${NEW_ACCOUNTS_PER_IP} an IST day, then 429 "accounts"; only a keyed hash is stored`, async () => {
    const env = makeEnv();
    const ip = '100.64.12.34';
    for (let i = 0; i < NEW_ACCOUNTS_PER_IP; i++) assert.equal((await hello(env, new Player(`I${i}`, { ip }))).status, 200);
    const p = new Player('LATE', { ip });
    const r = await hello(env, p);
    assert.deepEqual([r.status, r.body.err], [429, 'accounts']);
    assert.equal(q1(env, 'SELECT COUNT(*) AS n FROM accounts WHERE id = ?', p.id).n, 0);
    assert.equal((await hello(env, new Player('ELSEWHERE', { ip: '100.64.12.35' }))).status, 200);
    const rows = q(env, 'SELECT * FROM ip_days');
    assert.ok(!JSON.stringify(rows).includes(ip));
    assert.ok(rows.some((x) => x.h === ipDayOf('accounts', ip, T0) && x.n === NEW_ACCOUNTS_PER_IP));
    // existing accounts are not limited, and the next IST day counts again
    assert.equal((await hello(env, new Player('I0', { ip, key: undefined }))).status, 429);
    clock.add(24 * 60 * MIN);
    assert.equal((await hello(env, p)).status, 200);
    // the sweep deletes counters of days before yesterday
    clock.add(2 * 24 * 60 * MIN);
    await sweep(env);
    assert.equal(q(env, 'SELECT * FROM ip_days').length, 0);
    clock.set(T0);
  });

  test("two addresses of one /64 share the day's new-account count", async () => {
    const env = makeEnv();
    const ipOf = (i) => `2001:db8:77:1:${(i + 1).toString(16)}::${i + 2}`; // one /64, a new address each time
    for (let i = 0; i < NEW_ACCOUNTS_PER_IP; i++) assert.equal((await hello(env, new Player(`V6${i}`, { ip: ipOf(i) }))).status, 200);
    const late = await hello(env, new Player('V6LATE', { ip: '2001:DB8:77:1:ABCD::1' }));
    assert.deepEqual([late.status, late.body.err], [429, 'accounts']);
    assert.equal((await hello(env, new Player('V6NEXT', { ip: '2001:db8:77:2::1' }))).status, 200, 'the next /64 counts on its own');
    const rows = q(env, 'SELECT h, n FROM ip_days');
    assert.ok(rows.some((x) => x.h === ipDayOf('accounts', '2001:db8:77:1::/64', T0) && x.n === NEW_ACCOUNTS_PER_IP));
    assert.ok(!JSON.stringify(rows).includes('2001:db8'), 'no address kept');
  });

  test('bodies: at most 4096 bytes (413 "big"), JSON objects only (400 "bad")', async () => {
    const env = makeEnv();
    const p = new Player('B');
    await hello(env, p);
    const big = await post(env, p, '/v1/t/create', { name: 'x'.repeat(4100) });
    assert.deepEqual([big.status, big.body.err], [413, 'big']);
    // a body streamed without a length is cut off too
    const stream = new ReadableStream({
      start(c) {
        for (let i = 0; i < 5; i++) c.enqueue(new Uint8Array(1000).fill(32));
        c.close();
      },
    });
    const req = signedRequest(p, 'POST', '/v1/t/create', '{}');
    const streamed = await send(env, new Request(req.url, { method: 'POST', headers: req.headers, body: stream, duplex: 'half' }));
    assert.deepEqual([streamed.status, streamed.body.err], [413, 'big']);
    for (const body of ['{"a":', '[1,2]', 'null', '"x"', 'ÿ']) {
      const r = await call(env, p, 'POST', '/v1/t/create', body);
      assert.deepEqual([r.status, r.body.err], [400, 'bad'], body);
    }
    // a body at the limit is fine
    const edge = await call(env, p, 'POST', '/v1/recover', JSON.stringify({ code: 'ABCD-EFGH-JKLM', pad: 'x'.repeat(4096 - 41) }));
    assert.equal(edge.status, 404);
  });

  test('every field is checked (types, ranges, lists)', async () => {
    const env = makeEnv();
    const p = new Player('V');
    await hello(env, p);
    const okBody = { code: '012345', name: 'ROOM', size: 2, fee: 20, rules: '[1,2]', public: true, pw: false };
    const badBodies = [
      { ...okBody, code: 12345 },
      { ...okBody, code: '12345' },
      { ...okBody, code: '1234567' },
      { ...okBody, code: 'ABCDEF' },
      { ...okBody, name: '' },
      { ...okBody, name: 'N'.repeat(25) },
      { ...okBody, size: 3 },
      { ...okBody, size: '2' },
      { ...okBody, fee: 15 },
      { ...okBody, fee: '20' },
      { ...okBody, fee: 0 },
      { ...okBody, rules: 'r'.repeat(301) },
      { ...okBody, rules: 5 },
      { ...okBody, public: 'yes' },
      { ...okBody, pw: 1 },
    ];
    for (const b of badBodies) assert.equal((await post(env, p, '/v1/t/create', b)).body.err, 'bad', JSON.stringify(b));
    assert.equal(q(env, 'SELECT * FROM challenges').length, 0);
    const tid = (await post(env, p, '/v1/t/create', okBody)).body.tid;
    assert.match(tid, /^[0-9a-f]{16}$/);
    for (const b of [{}, { win_team: 2 }, { win_team: '0' }, { win_team: 0, cheat: 'no' }, { win_team: null }]) {
      assert.equal((await post(env, p, `/v1/t/${tid}/result`, b)).body.err, 'bad');
    }
    for (const roster of [undefined, [], [{ id: p.id, team: 0 }], 'x', [{ id: p.id, team: 0 }, { id: p.id, team: 1 }], [{ id: p.id, team: 0 }, { id: 'zz', team: 1 }], [{ id: p.id, team: 0 }, { id: '0'.repeat(32), team: 2 }], [{ id: p.id, team: 0 }, { id: '0'.repeat(32), team: 0 }]]) {
      assert.equal((await post(env, p, `/v1/t/${tid}/start`, { roster })).body.err, 'bad', JSON.stringify(roster));
    }
    for (const s of ['x', '-1', '1.5', '99999999999999999']) assert.equal((await get(env, p, `/v1/lobby?since=${s}`)).body.err, 'bad');
    for (const c of ['12', 'abcdef']) assert.equal((await get(env, p, `/v1/t/open?code=${c}`)).body.err, 'bad');
    for (const code of [5, '', 'ABCD-EFGH-JKL', 'ABCD-EFGH-JKLI', 'ABCD-EFGH-JKL0', 'A'.repeat(41)]) {
      assert.equal((await post(env, p, '/v1/recover', { code })).body.err, 'bad', String(code));
    }
  });
});

describe('the log', () => {
  test('never shows a key, a signature or a recovery code', async () => {
    const lines = [];
    const saved = { log: console.log, error: console.error, warn: console.warn, info: console.info };
    for (const k of Object.keys(saved)) console[k] = (...a) => lines.push(a.join(' '));
    try {
      const env = makeEnv();
      const a = new Player('A');
      const b = new Player('B', { ip: '203.0.113.7' });
      const code = (await hello(env, a)).body.recovery;
      await hello(env, b);
      const req = signedRequest(b, 'POST', '/v1/recover', { code });
      const sig = req.headers.get('x-wa-sig');
      await send(env, req);
      await get(env, a, '/v1/me');
      // an internal error is logged by its message only
      const broken = { ...env, DB: { prepare() { throw new Error('db down'); }, batch() { throw new Error('db down'); } } };
      const r = await send(broken, signedRequest(b, 'GET', '/v1/me'));
      assert.deepEqual([r.status, r.body.err], [500, 'server']);
      await sweep(env);
      const all = lines.join('\n');
      for (const secret of [code, code.replaceAll('-', ''), a.pk.split('\n')[1], sig.slice(0, 40)]) assert.ok(!all.includes(secret));
      assert.ok(all.includes('db down'));
    } finally {
      Object.assign(console, saved);
    }
  });
});

test('the signature check is the game\'s: PKCS#1 v1.5 over SHA-256 of the UTF-8 text', async () => {
  // sign() over the text = sign over SHA-256(text) with the SHA-256 DigestInfo, which is what
  // Crypto.sign(HASH_SHA256, text.sha256_buffer(), key) makes
  const env = makeEnv();
  const p = new Player('ÜNÏ');
  const r = await hello(env, p);
  assert.equal(r.status, 200);
  const text = `WA1\nGET\n/v1/me\n${p.ts + 1}\n${sha256('')}`;
  const sig = sign('sha256', Buffer.from(text), p.sk).toString('base64');
  const res = await worker.fetch(
    new Request('http://wa.test/v1/me', { headers: { 'x-wa-id': p.id, 'x-wa-ts': String(p.ts + 1), 'x-wa-sig': sig } }),
    env,
  );
  assert.equal(res.status, 200);
  assert.equal(sig.length, 344);
  void SEC;
});
