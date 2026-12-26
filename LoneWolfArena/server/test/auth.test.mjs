// Signed calls, hello / accounts, daily coins, the rate and per-IP limits, input limits.
import assert from 'node:assert/strict';
import { createHash, createHmac, generateKeyPairSync, randomBytes, sign } from 'node:crypto';
import { after, before, describe, test } from 'node:test';
import worker from '../src/index.js';
import { DAY, MAX_ACCOUNTS, NEW_ACCOUNTS_PER_IP, RATE, RATE_WINDOW, SEEN_STEP, TS_AHEAD } from '../src/config.js';
import { pemDer } from '../src/auth.js';
import {
  MIN,
  Player,
  SEC,
  T0,
  audit,
  call,
  challenge,
  clock,
  get,
  give,
  hello,
  ipDayOf,
  makeEnv,
  makeKeys,
  players,
  post,
  q,
  q1,
  send,
  setCfg,
  sha256,
  signedRequest,
  startWith,
  sweep,
} from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(64);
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
        features: { buy: true, paid: true, withdraw: true, gift: true, direct_strangers: true },
        notice: '',
        maintenance: '',
        min_version_code: 0,
        update_url: '',
        chat_keep_h: 24,
        cups: false,
        max_accounts: 100,
        signup_bonus: 10,
        gift_amounts: [1, 5, 10],
        gift_daily_max: 50,
        withdraw_min_bought: 10,
        match_open: true,
        bay_open: false,
        paid_min_version: '',
        adult_only: false,
        buy_day_max_inr: 0,
        notes: false,
        support: false,
        paid_sizes: [1, 2, 4],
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

  test('an odd hello is a 4xx, of a new phone and of one the server knows: each field of every kind, a body that is no object, headers of no use; nothing is written for one', async (t) => {
    const errors = t.mock.method(console, 'error', () => {});
    const env = makeEnv();
    const known = new Player('KNOWN');
    assert.equal((await hello(env, known)).status, 200);
    const rows = () => JSON.stringify(['accounts', 'ledger', 'ip_days'].map((x) => q(env, `SELECT * FROM ${x}`)));
    const FIELDS = [undefined, null, 0, 1.5, true, '', '   ', 'x'.repeat(601), 'A\u0000', '\ud800', '\u202eA', [], ['A'], {}, { a: 1 }];
    const BODIES = ['', '{', '[]', '[{}]', 'null', 'true', '1', '"x"', '{"pk":{}}', '\ufeff{}', '['.repeat(4000), '['.repeat(5000), `{"name":${'['.repeat(900)}${']'.repeat(900)}}`];
    const HEADERS = [{ ts: 0 }, { ts: '1' }, { ts: '-5' }, { ts: '1e3' }, { ts: '9'.repeat(16) }, { ts: Date.now() + 2 * TS_AHEAD }, { sig: '' }, { sig: 'A'.repeat(701) }, { sig: Buffer.alloc(256).toString('base64') }, { id: '0'.repeat(32) }, { id: 'x' }];
    const seen = new Set();
    const odd = async (what, p, body, o) => {
      const was = rows();
      const r = await send(env, signedRequest(p, 'POST', '/v1/hello', body, o));
      assert.ok(r.status >= 400 && r.status < 500 && typeof r.body.err === 'string', `${what}: ${r.status} ${JSON.stringify(r.body)}`);
      assert.equal(rows(), was, `${what}: nothing written`);
      seen.add(`${r.status} ${r.body.err}`);
    };
    for (const [who, phone] of [['a known phone', () => known], ['a new phone', () => new Player('NEW')]]) {
      const right = (p) => ({ pk: p.pk, name: 'NAME', ver: '1.14.1' });
      for (const k of ['pk', 'name', 'ver']) {
        for (const v of FIELDS) {
          if (k === 'ver' && (v === undefined || v === 0 || v === '' || v === '   ')) continue; // (no ver, a version code and an empty one are fine)
          const p = phone();
          const what = `${who}, ${k} ${JSON.stringify(v)?.slice(0, 20)}`;
          await odd(what, p, { ...right(p), [k]: v });
          // (a pk that is the id's own: the check of the key itself)
          if (k === 'pk' && typeof v === 'string') await odd(what, p, { ...right(p), pk: v }, { id: sha256(v).slice(0, 32) });
        }
      }
      for (const body of BODIES) await odd(`${who}, body ${body.slice(0, 20)}`, phone(), body);
      for (const o of HEADERS) {
        if (o.ts === '1' && who === 'a new phone') continue; // (older than nothing: a first hello)
        const p = phone();
        await odd(`${who}, ${JSON.stringify(o).slice(0, 40)}`, p, right(p), o);
      }
    }
    assert.deepEqual([...seen].sort(), ['400 bad', '401 sig', '409 clock', '409 ts', '413 big']);
    assert.deepEqual(errors.mock.calls.map((c) => c.arguments.join(' ')), [], 'no error line');
    assert.equal((await hello(env, known, { ts: Date.now() + SEC })).status, 200, 'the known phone goes on');
    audit(env);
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

describe('an account the admin panel deletes while its call is under way', () => {
  // Each call that reads the caller's row in a batch of its own, by the account p (o: another player,
  // tid: a room of o's, code: the recovery code of o's old phone, hosted: READY's room of p's).
  const CALLS = {
    hello: (env, p) => hello(env, p),
    me: (env, p) => get(env, p, '/v1/me'),
    lobby: (env, p) => get(env, p, '/v1/lobby?since=0'),
    create: (env, p) => post(env, p, '/v1/t/create', { code: '222222', name: 'R2', size: 1, fee: 5 }),
    join: (env, p, x) => post(env, p, `/v1/t/${x.tid}/join`),
    leave: (env, p, x) => post(env, p, `/v1/t/${x.tid}/leave`),
    result: (env, p, x) => post(env, p, `/v1/t/${x.over}/result`, { win_team: 1 }),
    withdraw: (env, p) => post(env, p, '/v1/withdraw', { amount: 100, upi: 'me@ybl' }),
    gift: (env, p, x) => post(env, p, '/v1/gift', { to: x.o.id, amount: 1, op: 'g_0123456789abcdef' }),
    recover: (env, p, x) => post(env, p, '/v1/recover', { code: x.code }),
    'start, sent again': (env, p, x) => post(env, p, `/v1/t/${x.hosted.tid}/start`, { roster: x.hosted.roster }),
  };
  // What only one of them needs: a room p hosts, started with two others in it and without him.
  const READY = {
    'start, sent again': async (env, p) => {
      const two = await players(env, 2, 'Q');
      for (const y of two) give(env, y, 100);
      const tid = await challenge(env, p, two, { size: 2, fee: 5, code: '444444' });
      await startWith(env, p, tid, two.map((y, i) => [y, i]));
      return { hosted: { tid, roster: two.map((y, i) => ({ id: y.id, team: i })) } };
    },
  };

  test('401 "hello" whatever the call and whatever it had read before, never a 500; nothing is made or moved for it', async (t) => {
    const errors = t.mock.method(console, 'error', () => {});
    for (const [name, callIt] of Object.entries(CALLS)) {
      let reads = 1;
      for (let at = 1; at <= reads; at++) {
        clock.set(T0);
        const env = makeEnv({ TEST_MODE: 'false' }, { signup_bonus: 0, withdraw_min_bought: 0, withdraw_amounts: [100] });
        const [p, o, other] = await players(env, 3);
        for (const y of [p, o, other]) give(env, y, 100, 200);
        // a match p lost some time ago, and an open room of o's
        const over = await challenge(env, o, [p], { fee: 5, code: '111111' });
        await startWith(env, o, over, [[o, 0], [p, 1]]);
        clock.add(5 * SEC);
        for (const y of [o, p]) await post(env, y, `/v1/t/${over}/beat`);
        for (const y of [o, p]) await post(env, y, `/v1/t/${over}/result`, { win_team: 0 });
        const tid = await challenge(env, o, [], { fee: 5, code: '333333' });
        const code = (await post(env, other, '/v1/recovery/new')).body.recovery;
        const more = READY[name] ? await READY[name](env, p) : {};
        // the row goes right before the at-th batch of the call (the first call counts them)
        const batch = env.DB.batch.bind(env.DB);
        const state = () => JSON.stringify(['ledger', 'entries', 'challenges', 'withdrawals', 'gifts'].map((x) => q(env, `SELECT * FROM ${x}`)));
        const was = state();
        const others = () => q(env, 'SELECT id, coins, win_coins, closed FROM accounts WHERE id <> ? ORDER BY id', p.id);
        const had = others();
        let n = 0;
        env.DB.batch = async (list) => {
          if (++n === at) env.DB.db.prepare('DELETE FROM accounts WHERE id = ?').run(p.id);
          return batch(list);
        };
        const r = await callIt(env, p, { o, tid, over, code, ...more });
        if (at === 1) reads = n;
        assert.ok(n > 0, `${name} reads the account in a batch`);
        assert.deepEqual([r.status, r.body.err], [401, 'hello'], `${name}, before its batch ${at} of ${reads}: ${JSON.stringify(r.body)}`);
        assert.equal(state(), was, name);
        assert.deepEqual(others(), had, name);
      }
    }
    assert.deepEqual(errors.mock.calls.map((c) => c.arguments.join(' ')), [], 'no error line');
  });

  test('hello: 401 "hello" too, and the next hello makes the account again, as a new one', async () => {
    clock.set(T0);
    const env = makeEnv({ TEST_MODE: 'false' }, { signup_bonus: 7 });
    const [p] = await players(env, 1);
    const batch = env.DB.batch.bind(env.DB);
    env.DB.batch = async (list) => {
      env.DB.batch = batch;
      for (const t of ['ledger', 'accounts']) env.DB.db.prepare(`DELETE FROM ${t} WHERE ${t === 'ledger' ? 'pid' : 'id'} = ?`).run(p.id);
      return batch(list);
    };
    const gone = await hello(env, p, { name: 'NEWNAME' });
    assert.deepEqual([gone.status, gone.body.err], [401, 'hello']);
    assert.equal(q(env, 'SELECT * FROM accounts').length, 0, 'nothing made');
    const again = await hello(env, p, { name: 'NEWNAME' });
    assert.deepEqual([again.status, again.body.id, again.body.fresh, again.body.coins, again.body.bonus], [200, p.id, true, 7, 7]);
    assert.match(again.body.recovery, CODE_RE);
    audit(env);
  });
});

describe('the time ahead (TS_AHEAD)', () => {
  // (what the database holds of an account's calls, and the rows it has written in all)
  const callsRow = (env, p) => q1(env, 'SELECT last_ts, seen, rate_n, rate_win FROM accounts WHERE id = ?', p.id);
  const written = (env) => env.DB.db.prepare('SELECT total_changes() AS n').get().n;
  const HOUR = DAY / 24;

  test('a ts more than TS_AHEAD ahead: 409 "clock" with nothing written, last_ts unchanged; up to TS_AHEAD it is taken', async () => {
    assert.equal(TS_AHEAD, 12 * HOUR);
    const env = makeEnv();
    const p = new Player('AHEAD');
    await hello(env, p);
    clock.add(SEEN_STEP); // (a GET that writes its account row)
    const row = callsRow(env, p);
    const before = written(env);
    for (const ts of [Date.now() + TS_AHEAD + 1, Date.now() + DAY, Date.now() + 365 * DAY]) {
      for (const r of [await get(env, p, '/v1/me', { ts }), await post(env, p, '/v1/restore/forget', {}, { ts }), await hello(env, p, { ts })]) {
        assert.deepEqual([r.status, r.body.err, r.body.last], [409, 'clock', undefined], String(ts));
        assert.equal(typeof r.body.now, 'number', 'the server\'s clock in the answer');
      }
    }
    assert.deepEqual(callsRow(env, p), row, 'last_ts, seen and the rate count as they were');
    assert.equal(written(env) - before, 0, 'nothing written');
    // the refused ts were not taken: a call at the phone's clock is taken at once (no 409 "ts")
    const now = Date.now();
    const r = await get(env, p, '/v1/me', { ts: now });
    assert.equal(r.status, 200);
    assert.equal(callsRow(env, p).last_ts, now);
    // the edge: TS_AHEAD past the later of the clock and last_ts is taken, one ms more is not
    const over = await post(env, p, '/v1/restore/forget', {}, { ts: Date.now() + TS_AHEAD + 1 });
    assert.deepEqual([over.status, over.body.err], [409, 'clock']);
    const edge = Date.now() + TS_AHEAD;
    const atEdge = await post(env, p, '/v1/restore/forget', {}, { ts: edge });
    assert.equal(atEdge.status, 200);
    assert.equal(callsRow(env, p).last_ts, edge);
    clock.set(T0);
  });

  test('a replayed call is still 409 "ts", whatever its time; the bound moves with last_ts, a call at most TS_AHEAD past it', async () => {
    const env = makeEnv();
    const p = new Player('REPLAYAHEAD');
    await hello(env, p);
    clock.add(SEEN_STEP);
    for (const ahead of [0, TS_AHEAD / 2, TS_AHEAD]) {
      const req = signedRequest(p, 'POST', '/v1/restore/forget', {}, { ts: Date.now() + ahead });
      const copy = req.clone();
      assert.equal((await send(env, req)).status, 200, String(ahead));
      const replay = await send(env, copy);
      assert.deepEqual([replay.status, replay.body.err, replay.body.last], [409, 'ts', Date.now() + ahead], String(ahead));
    }
    // last_ts is TS_AHEAD ahead now: a call signed more than TS_AHEAD past it is refused and changes
    // nothing (held, it is taken only once its time is near); one signed TS_AHEAD past it is taken
    const last = callsRow(env, p).last_ts;
    assert.equal(last, Date.now() + TS_AHEAD);
    const before = written(env);
    const create = { code: '222222', name: 'H', size: 1, fee: 5 }; // (a room it can make)
    const held = await send(env, signedRequest(p, 'POST', '/v1/t/create', create, { ts: last + TS_AHEAD + 1 }));
    assert.deepEqual([held.status, held.body.err], [409, 'clock']);
    assert.equal(written(env) - before, 0, 'nothing written');
    assert.equal(q(env, 'SELECT tid FROM challenges').length, 0);
    assert.equal(callsRow(env, p).last_ts, last);
    assert.equal((await post(env, p, '/v1/t/create', create, { ts: last + TS_AHEAD })).status, 200);
    assert.equal(callsRow(env, p).last_ts, last + TS_AHEAD);
    assert.equal(q(env, 'SELECT tid FROM challenges').length, 1);
    audit(env);
    clock.set(T0);
  });

  test('the games\' one retry, max(now, last + 1): an account whose last ts is far ahead already still gets in; a phone a few hours fast works', async () => {
    const env = makeEnv();
    // last_ts a month ahead (taken before this rule): the call at the phone's clock is 409 "ts",
    // its one retry at last + 1 is taken (call() retries as the games do)
    const old = new Player('OLDAHEAD');
    await hello(env, old);
    clock.add(SEEN_STEP); // (a GET that writes its account row)
    const far = Date.now() + 30 * DAY;
    q(env, 'UPDATE accounts SET last_ts = ? WHERE id = ?', far, old.id);
    old.ts = 0; // (the phone's own record: a new run of the game)
    const first = await send(env, signedRequest(old, 'GET', '/v1/me', undefined, { ts: Date.now() }));
    assert.deepEqual([first.status, first.body.err, first.body.last], [409, 'ts', far]);
    const r = await get(env, old, '/v1/me');
    assert.equal(r.status, 200, 'the retry at last + 1');
    assert.equal(callsRow(env, old).last_ts, far + 1);
    // a phone whose clock runs 11 hours fast: hello, calls and DELETE MY DATA's forget (2 minutes and
    // 5 seconds past its newest call) are all taken
    const fast = new Player('FASTCLOCK', { ip: '203.0.113.77' });
    const skew = 11 * HOUR;
    const at = (ms = 0) => Date.now() + skew + ms;
    assert.equal((await hello(env, fast, { ts: at() })).status, 200);
    clock.add(10 * SEC);
    assert.equal((await get(env, fast, '/v1/me', { ts: at() })).status, 200);
    assert.equal((await post(env, fast, '/v1/restore/forget', {}, { ts: at(2 * MIN + 5 * SEC) })).status, 200);
    // a phone more than TS_AHEAD fast cannot make an account: nothing is written
    const wrong = new Player('WRONGCLOCK', { ip: '203.0.113.78' });
    const accounts = q1(env, 'SELECT COUNT(*) AS n FROM accounts').n;
    const refused = await hello(env, wrong, { ts: Date.now() + TS_AHEAD + 1 });
    assert.deepEqual([refused.status, refused.body.err], [409, 'clock']);
    assert.equal(q1(env, 'SELECT COUNT(*) AS n FROM accounts').n, accounts);
    assert.equal(q1(env, 'SELECT COUNT(*) AS n FROM ip_days').n, 2, 'no IP counted for it');
    wrong.ts = 0;
    const made = await hello(env, wrong);
    assert.deepEqual([made.status, made.body.fresh], [200, true]);
    clock.set(T0);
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

test('a missing column answers 503 maintenance, not 500', async (t) => {
  // wa-api deployed before its migration: a column, then a table, it reads is not there yet
  clock.set(T0);
  const env = makeEnv();
  const a = new Player('SCHEMA');
  assert.equal((await hello(env, a)).status, 200);
  const err = t.mock.method(console, 'error', () => {});
  const lines = () => err.mock.calls.map((c) => c.arguments.join(' '));
  const WAIT = [503, 'maintenance', 'Please try again in a minute.'];
  env.DB.db.exec('ALTER TABLE accounts RENAME COLUMN bought_paise TO bought_paise_later');
  const r = await get(env, a, '/v1/me');
  assert.deepEqual([r.status, r.body.err, r.body.msg], WAIT);
  assert.equal(lines().length, 1, 'one line');
  assert.match(lines()[0], /^wa-api: the database has no such column or table yet \(a migration to apply\): no such column: (a\.)?bought_paise$/);
  env.DB.db.exec('ALTER TABLE accounts RENAME COLUMN bought_paise_later TO bought_paise');
  env.DB.db.exec('ALTER TABLE ledger RENAME TO ledger_later');
  const l = await get(env, a, '/v1/me');
  assert.deepEqual([l.status, l.body.err, l.body.msg], WAIT);
  assert.equal(lines().length, 2, 'one line each');
  assert.match(lines()[1], /no such table: ledger$/);
  env.DB.db.exec('ALTER TABLE ledger_later RENAME TO ledger');
  assert.equal((await get(env, a, '/v1/me')).status, 200, 'migrated: as before');
  // any other failure is still 500 "server"
  const broken = { ...env, DB: { prepare() { throw new Error('db down'); }, batch() { throw new Error('db down'); } } };
  const b = await send(broken, signedRequest(a, 'GET', '/v1/me'));
  assert.deepEqual([b.status, b.body.err], [500, 'server']);
  assert.deepEqual(lines().slice(2), ['wa-api: internal error: db down']);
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

describe('recovery codes', () => {
  const newKey = () => randomBytes(32).toString('base64');
  const keyedForm = (key, code) => createHmac('sha256', Buffer.from(key, 'base64')).update(`wolf-arena/rec/v2|${code.replaceAll('-', '')}`).digest('hex');
  const plainForm = (code) => sha256(code.replaceAll('-', ''));
  const kept = (env, p) => q1(env, 'SELECT rec_hash FROM accounts WHERE id = ?', p.id).rec_hash;
  const coinsOf = (env, p) => q1(env, 'SELECT coins FROM accounts WHERE id = ?', p.id).coins;
  const restore = (env, p, code) => post(env, p, '/v1/recover', { code });
  const renew = (env, p) => post(env, p, '/v1/recovery/new', {});
  const saved = (env, p, code) => post(env, p, '/v1/recovery/saved', { code });
  const closedOf = (env, p) => q1(env, 'SELECT closed FROM accounts WHERE id = ?', p.id).closed;
  const lines = (m) => m.mock.calls.map((c) => c.arguments.join(' '));
  const UNAVAILABLE = 'wa-api: a keyed recovery form is unavailable (REC_KEY is not usable): a code kept with it cannot be found';
  const PLAIN = 'wa-api: recovery_keyed is on but REC_KEY is not usable: new recovery codes are kept in the plain form';

  // A new account (from its own address) with the recovery code its hello gave.
  async function fresh(env, name, ip) {
    const p = new Player(name, { ip });
    const h = await hello(env, p);
    assert.equal(h.status, 200, JSON.stringify(h.body));
    assert.match(h.body.recovery, CODE_RE);
    p.code = h.body.recovery;
    return p;
  }

  test('recovery/new: the new code restores; once the phone says it kept it (recovery/saved), the old one no longer does', async () => {
    clock.set(T0);
    const env = makeEnv();
    const a = await fresh(env, 'RN-A', '192.0.2.101');
    const b = await fresh(env, 'RN-B', '192.0.2.102');
    const c = await fresh(env, 'RN-C', '192.0.2.103');
    give(env, a, 50, 30);
    const r = await renew(env, a);
    assert.equal(r.status, 200, JSON.stringify(r.body));
    assert.deepEqual(Object.keys(r.body), ['ok', 'recovery', 'now']);
    assert.match(r.body.recovery, CODE_RE);
    assert.notEqual(r.body.recovery, a.code);
    assert.equal(kept(env, a), plainForm(r.body.recovery));
    // the phone kept the new code (typed any way a player may type it), and says so as often as it likes
    for (const code of [r.body.recovery, r.body.recovery.toLowerCase().replaceAll('-', ' ')]) {
      const s = await saved(env, a, code);
      assert.deepEqual([s.status, s.body.saved], [200, true], JSON.stringify(s.body));
    }
    assert.deepEqual([(await restore(env, b, a.code)).status, (await restore(env, b, a.code)).body.err], [404, 'code'], 'the old code');
    const [had, moving] = [coinsOf(env, c), coinsOf(env, a)];
    const moved = await restore(env, c, r.body.recovery);
    assert.equal(moved.status, 200, JSON.stringify(moved.body));
    assert.deepEqual([moved.body.coins, moved.body.win_coins], [had + moving, 30]);
    assert.deepEqual(q1(env, 'SELECT coins, closed, moved_to FROM accounts WHERE id = ?', a.id), { coins: 0, closed: 1, moved_to: c.id });
    assert.equal((await renew(env, a)).body.err, 'closed', 'a closed account gets no code');
    assert.equal((await saved(env, a, r.body.recovery)).body.err, 'closed');
    // the calls are closed with the money calls (maintenance) only
    setCfg(env, 'maintenance', 'Back soon.');
    assert.deepEqual([(await renew(env, b)).status, (await renew(env, b)).body.err], [503, 'maintenance']);
    assert.deepEqual([(await saved(env, b, b.code)).status, (await saved(env, b, b.code)).body.err], [503, 'maintenance']);
    setCfg(env, 'maintenance', '');
    setCfg(env, 'features', { paid: false, buy: false, withdraw: false, gift: false });
    assert.equal((await renew(env, b)).status, 200);
    audit(env);
  });

  test('recovery/new whose answer is lost: the code the player has still restores for 24 hours, also after a second lost answer; then only the newest does', async () => {
    clock.set(T0);
    const env = makeEnv();
    const [a, b, c] = [await fresh(env, 'RL-A', '192.0.2.104'), await fresh(env, 'RL-B', '192.0.2.105'), await fresh(env, 'RL-C', '192.0.2.106')];
    const [x, y] = [await fresh(env, 'RL-X', '192.0.2.107'), await fresh(env, 'RL-Y', '192.0.2.108')];
    // one answer lost: 24 hours later to the millisecond the old code is over
    await renew(env, a);
    clock.set(T0 + DAY - 1);
    assert.equal((await restore(env, x, a.code)).status, 200, 'the code on his paper');
    assert.equal(closedOf(env, a), 1);
    clock.set(T0);
    const newest = (await renew(env, b)).body.recovery;
    clock.set(T0 + DAY);
    assert.deepEqual((await restore(env, x, b.code)).body.err, 'code', 'over');
    assert.equal((await restore(env, x, newest)).status, 200, 'the newest has no end');
    // two answers lost, the second one 23 hours after the first: the code he has is still the one kept,
    // 24 hours from the second; the one in between never was anybody's
    clock.set(T0);
    const lost = (await renew(env, c)).body.recovery;
    clock.set(T0 + 23 * 60 * MIN);
    const last = (await renew(env, c)).body.recovery;
    assert.equal((await restore(env, y, lost)).body.err, 'code');
    clock.set(T0 + 46 * 60 * MIN);
    assert.equal((await restore(env, c, c.code)).body.err, 'self', 'his own code, the old one too');
    const had = coinsOf(env, c);
    const was = coinsOf(env, y);
    assert.equal((await restore(env, y, c.code)).status, 200);
    assert.equal(coinsOf(env, y), was + had);
    assert.equal((await restore(env, y, last)).body.err, 'code', 'one of the two is used: both are');
    assert.deepEqual(q1(env, 'SELECT rec_hash, rec_old, rec_old_until FROM accounts WHERE id = ?', c.id), { rec_hash: null, rec_old: null, rec_old_until: 0 });
    audit(env);
  });

  test('recovery/new after the old code\'s time: the code kept beside the new one is the one before it', async () => {
    clock.set(T0);
    const env = makeEnv();
    const [a, x] = [await fresh(env, 'RT-A', '192.0.2.109'), await fresh(env, 'RT-X', '192.0.2.113')];
    const second = (await renew(env, a)).body.recovery;
    clock.set(T0 + DAY);
    await renew(env, a);
    assert.equal((await restore(env, x, a.code)).body.err, 'code');
    assert.equal((await restore(env, x, second)).status, 200, 'he had it for a day');
    audit(env);
  });

  test('recovery/saved: only the account\'s own newest code counts; any other changes nothing', async () => {
    clock.set(T0);
    const env = makeEnv();
    const [a, b, x] = [await fresh(env, 'RS-A', '192.0.2.114'), await fresh(env, 'RS-B', '192.0.2.115'), await fresh(env, 'RS-X', '192.0.2.116')];
    const one = (await renew(env, a)).body.recovery;
    const two = (await renew(env, a)).body.recovery;
    for (const code of [one, a.code, b.code, 'ABCDEFGHJKLM']) {
      const r = await saved(env, a, code);
      assert.deepEqual([r.status, r.body.err], [404, 'code'], code === one ? 'the code of the answer before' : code);
    }
    for (const code of ['', 'ABC', 7, null, undefined]) assert.deepEqual([(await saved(env, a, code)).status], [400]);
    assert.equal((await saved(env, b, two)).body.err, 'code', "another account's");
    assert.equal(q1(env, 'SELECT rec_old FROM accounts WHERE id = ?', a.id).rec_old, plainForm(a.code), 'nothing changed');
    assert.equal((await saved(env, b, b.code)).status, 200, 'an account that never asked for a new one: nothing to end');
    assert.equal((await restore(env, x, a.code)).status, 200, 'the old code, since no phone said it kept the newest');
    audit(env);
  });

  test('the old and the new code used at the same moment: the coins move once', async () => {
    clock.set(T0);
    const env = makeEnv();
    const [old, b, c] = [await fresh(env, 'RB-OLD', '192.0.2.117'), await fresh(env, 'RB-B', '192.0.2.118'), await fresh(env, 'RB-C', '192.0.2.119')];
    const now2 = (await renew(env, old)).body.recovery;
    const [had, moving] = [coinsOf(env, b), coinsOf(env, old)];
    const batch = env.DB.batch.bind(env.DB);
    const held = [];
    const free = () => held.splice(0).forEach((go) => go());
    env.DB.batch = (list) =>
      new Promise((resolve, reject) => {
        held.push(() => batch(list).then(resolve, reject));
        if (held.length === 2) free();
      });
    const out = await Promise.all([restore(env, b, old.code), restore(env, c, now2)].map((x) => x.finally(free)));
    env.DB.batch = batch;
    assert.deepEqual(out.map((o) => `${o.status} ${o.body.err ?? ''}`).sort(), ['200 ', '404 code']);
    assert.deepEqual([b, c].map((p) => coinsOf(env, p)).sort((x, y) => x - y), [had, had + moving]);
    assert.equal(q1(env, "SELECT COUNT(*) AS n FROM ledger WHERE kind = 'recover_in'").n, 1);
    audit(env);
  });

  test('keyed codes: the old one restores in the form it was kept in, and recovery/saved finds the new one in its own', async () => {
    clock.set(T0);
    const key = newKey();
    const env = makeEnv({ REC_KEY: key });
    const a = await fresh(env, 'RF-A', '192.0.2.122');
    const [x, y] = [await fresh(env, 'RF-X', '192.0.2.123'), await fresh(env, 'RF-Y', '192.0.2.124')];
    setCfg(env, 'recovery_keyed', true);
    const second = (await renew(env, a)).body.recovery;
    assert.deepEqual({ ...q1(env, 'SELECT rec_hash, rec_old FROM accounts WHERE id = ?', a.id) }, { rec_hash: keyedForm(key, second), rec_old: plainForm(a.code) });
    assert.equal((await saved(env, a, second)).status, 200);
    assert.equal((await restore(env, x, a.code)).body.err, 'code');
    const third = (await renew(env, a)).body.recovery;
    assert.equal(q1(env, 'SELECT rec_old FROM accounts WHERE id = ?', a.id).rec_old, keyedForm(key, second));
    assert.equal((await restore(env, y, second)).status, 200, 'kept keyed, found keyed');
    assert.equal((await restore(env, x, third)).body.err, 'code');
    audit(env);
  });

  test('codes are stored keyed when recovery_keyed is on (no plain hash in the row)', async () => {
    clock.set(T0);
    const key = newKey();
    const env = makeEnv({ REC_KEY: key });
    const before = await fresh(env, 'RK-0', '192.0.2.110');
    assert.equal(kept(env, before), plainForm(before.code), 'off (the default): plain, REC_KEY or not');
    setCfg(env, 'recovery_keyed', true);
    const a = await fresh(env, 'RK-A', '192.0.2.111');
    assert.equal(kept(env, a), keyedForm(key, a.code));
    const r = await renew(env, a);
    assert.equal(kept(env, a), keyedForm(key, r.body.recovery), 'a renewed code too');
    assert.deepEqual(q(env, 'SELECT id FROM accounts WHERE rec_hash IN (?, ?)', plainForm(a.code), plainForm(r.body.recovery)), []);
    assert.equal(kept(env, before), plainForm(before.code), 'a code kept before is never hashed again');
    setCfg(env, 'recovery_keyed', false);
    const b = await fresh(env, 'RK-B', '192.0.2.112');
    assert.equal(kept(env, b), plainForm(b.code), 'off again: new codes plain');
    assert.equal(kept(env, a), keyedForm(key, r.body.recovery));
  });

  test('a keyed code restores (coins moved, recover_in row, old account closed)', async () => {
    clock.set(T0);
    const key = newKey();
    const env = makeEnv({ REC_KEY: key });
    setCfg(env, 'recovery_keyed', true);
    const old = await fresh(env, 'RKR-OLD', '192.0.2.120');
    const b = await fresh(env, 'RKR-B', '192.0.2.121');
    give(env, old, 40, 60);
    const [had, moving] = [coinsOf(env, b), coinsOf(env, old)];
    const r = await restore(env, b, old.code.toLowerCase().replaceAll('-', ' '));
    assert.equal(r.status, 200, JSON.stringify(r.body));
    assert.deepEqual([r.body.coins, r.body.win_coins], [had + moving, 60]);
    assert.deepEqual(q1(env, 'SELECT coins, win_coins, closed, moved_to, rec_hash FROM accounts WHERE id = ?', old.id), {
      coins: 0, win_coins: 0, closed: 1, moved_to: b.id, rec_hash: null,
    });
    assert.deepEqual(q(env, "SELECT pid, d, w, ref FROM ledger WHERE kind = 'recover_in'"), [{ pid: b.id, d: moving, w: 60, ref: old.id }]);
    assert.equal((await restore(env, b, old.code)).body.err, 'code', 'a code works once');
    assert.equal((await restore(env, old, b.code)).body.err, 'closed');
    audit(env);
  });

  test('a keyed code used twice at once restores once', async () => {
    clock.set(T0);
    const key = newKey();
    const env = makeEnv({ REC_KEY: key });
    setCfg(env, 'recovery_keyed', true);
    const old = await fresh(env, 'RK2-OLD', '192.0.2.130');
    const b = await fresh(env, 'RK2-B', '192.0.2.131');
    const c = await fresh(env, 'RK2-C', '192.0.2.132');
    const [had, moving] = [coinsOf(env, b), coinsOf(env, old)];
    assert.equal(coinsOf(env, c), had);
    // both find the code before either moves the coins
    const batch = env.DB.batch.bind(env.DB);
    const held = [];
    env.DB.batch = (list) =>
      new Promise((resolve, reject) => {
        held.push(() => batch(list).then(resolve, reject));
        if (held.length === 2) for (const go of held.splice(0)) go();
      });
    const out = await Promise.all([b, c].map((p) => restore(env, p, old.code)));
    env.DB.batch = batch;
    assert.deepEqual(out.map((o) => `${o.status} ${o.body.err ?? ''}`).sort(), ['200 ', '404 code']);
    assert.equal(q1(env, "SELECT COUNT(*) AS n FROM ledger WHERE kind = 'recover_in'").n, 1);
    assert.deepEqual([b, c].map((p) => coinsOf(env, p)).sort((x, y) => x - y), [had, had + moving]);
    audit(env);
  });

  test('a code stored in the plain form still restores after keyed codes are on', async () => {
    clock.set(T0);
    const env = makeEnv();
    const old = await fresh(env, 'RKP-OLD', '192.0.2.140');
    assert.equal(kept(env, old), plainForm(old.code));
    const key = newKey();
    env.REC_KEY = key;
    setCfg(env, 'recovery_keyed', true);
    const b = await fresh(env, 'RKP-B', '192.0.2.141');
    assert.equal(kept(env, b), keyedForm(key, b.code), 'new codes are keyed now');
    const moving = coinsOf(env, old);
    const r = await restore(env, b, old.code);
    assert.equal(r.status, 200, JSON.stringify(r.body));
    assert.deepEqual(q1(env, 'SELECT closed, moved_to FROM accounts WHERE id = ?', old.id), { closed: 1, moved_to: b.id });
    assert.equal(q1(env, "SELECT d FROM ledger WHERE kind = 'recover_in' AND pid = ?", b.id).d, moving);
    audit(env);
  });

  test('a code stored with REC_KEY_OLD still restores', async () => {
    clock.set(T0);
    const [first, next] = [newKey(), newKey()];
    const env = makeEnv({ REC_KEY: first });
    setCfg(env, 'recovery_keyed', true);
    const old = await fresh(env, 'RKO-OLD', '192.0.2.150');
    assert.equal(kept(env, old), keyedForm(first, old.code));
    // the key that had to change is looked up as REC_KEY_OLD; new codes are kept with the new one
    env.REC_KEY_OLD = first;
    env.REC_KEY = next;
    const b = await fresh(env, 'RKO-B', '192.0.2.151');
    assert.equal(kept(env, b), keyedForm(next, b.code), 'never with REC_KEY_OLD');
    assert.equal((await restore(env, b, old.code)).status, 200);
    assert.equal(q1(env, 'SELECT closed FROM accounts WHERE id = ?', old.id).closed, 1);
    const c = await fresh(env, 'RKO-C', '192.0.2.152');
    assert.equal((await restore(env, c, b.code)).status, 200, 'and a code kept with the new key');
    audit(env);
  });

  test('keyed code with REC_KEY gone: 404 code and one console line', async (t) => {
    clock.set(T0);
    const key = newKey();
    const env = makeEnv({ REC_KEY: key });
    setCfg(env, 'recovery_keyed', true);
    const old = await fresh(env, 'RKG-OLD', '192.0.2.160');
    const b = await fresh(env, 'RKG-B', '192.0.2.161');
    delete env.REC_KEY;
    const warn = t.mock.method(console, 'warn', () => {});
    for (let i = 0; i < 3; i++) {
      const r = await restore(env, b, old.code);
      assert.deepEqual([r.status, r.body.err], [404, 'code']);
    }
    assert.deepEqual(lines(warn), [UNAVAILABLE], 'once');
    for (const secret of [key, old.code, old.code.replaceAll('-', ''), kept(env, old)]) assert.ok(!lines(warn).join('\n').includes(secret));
    assert.equal(q1(env, 'SELECT closed FROM accounts WHERE id = ?', old.id).closed, 0, 'nothing moved');
    env.REC_KEY = key;
    assert.equal((await restore(env, b, old.code)).status, 200, 'the key back: the code restores');
    audit(env);
  });

  test('without REC_KEY the plain form is used and nothing fails', async (t) => {
    clock.set(T0);
    const env = makeEnv();
    setCfg(env, 'recovery_keyed', true);
    const warn = t.mock.method(console, 'warn', () => {});
    const old = await fresh(env, 'RKN-OLD', '192.0.2.170');
    const b = await fresh(env, 'RKN-B', '192.0.2.171');
    assert.deepEqual([kept(env, old), kept(env, b)], [plainForm(old.code), plainForm(b.code)]);
    const r = await renew(env, old);
    assert.equal(r.status, 200, JSON.stringify(r.body));
    assert.equal(kept(env, old), plainForm(r.body.recovery));
    assert.equal((await restore(env, b, r.body.recovery)).status, 200);
    assert.deepEqual(lines(warn), [PLAIN], 'said once');
    // a REC_KEY that is not 32 bytes in base64 counts as not set
    const bad = makeEnv({ REC_KEY: 'c2hvcnQ=' });
    setCfg(bad, 'recovery_keyed', true);
    const c = await fresh(bad, 'RKN-C', '192.0.2.172');
    assert.equal(kept(bad, c), plainForm(c.code));
    assert.deepEqual(lines(warn).slice(1), ['wa-api: REC_KEY is not 32 bytes in base64: no recovery code is kept or looked up with it', PLAIN]);
    assert.ok(!lines(warn).join('\n').includes('c2hvcnQ'));
    audit(env);
  });
});
