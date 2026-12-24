// RESTORE AFTER A REINSTALL (SERVER.txt, RESTORE; the contract's part D): save (signed), find
// (unsigned, limited per IP and IST day), forget (signed). The blob is opaque, find never says
// whose it is, and a closed or deleted account's blob is never handed out. And which accounts a
// phone has had (table phones, migration 0025), under a keyed code of the phone.
import assert from 'node:assert/strict';
import { createHmac, randomBytes } from 'node:crypto';
import { after, before, test } from 'node:test';
import { DAY, PHONES_MAX, RESTORE_BLOB_MAX, RESTORE_FINDS_PER_IP } from '../src/config.js';
import {
  D1Shim, IP_KEY, MIGRATION_FILES, MIN, Player, T0, clock, hello, ipDayOf, makeEnv, makeKeys, migrationSql, players, post, q, q1, send, signedRequest, sweep,
} from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(28);
});
after(() => clock.restore());

const DEV1 = 'd1'.repeat(32);
const DEV2 = 'e2'.repeat(32);
const BLOB = Buffer.from('the account key, encrypted on the phone').toString('base64');

// find as a fresh install calls it: no signature, from an IP
function find(env, dev, ip = '203.0.113.5', body = { dev }) {
  return send(
    env,
    new Request('http://wa.test/v1/restore/find', {
      method: 'POST',
      headers: { 'content-type': 'application/json', 'cf-connecting-ip': ip },
      body: typeof body === 'string' ? body : JSON.stringify(body),
    }),
  );
}
const save = (env, p, dev, blob = BLOB) => post(env, p, '/v1/restore/save', { dev, blob });
// the look-ups that address has had today, set by hand (asking up to the limit would take a minute)
function asked(env, ip, n) {
  const r = env.DB.db.prepare('UPDATE ip_days SET n = ? WHERE h = ?').run(n, ipDayOf('restore', ip, T0));
  assert.equal(Number(r.changes), 1, `${ip} has asked before`);
}
const rows = (env) => q(env, 'SELECT dev, pid, blob FROM restores ORDER BY dev');

test('save, then find from another install: the blob and nothing else', async () => {
  clock.set(T0);
  const env = makeEnv();
  const [a] = await players(env, 1, 'S');
  const s = await save(env, a, DEV1);
  assert.deepEqual([s.status, s.body], [200, { ok: true, now: T0 }]);
  const f = await find(env, DEV1);
  assert.equal(f.status, 200);
  assert.deepEqual(f.body, { ok: true, blob: BLOB, now: T0 }, 'no account id, no name');
  assert.ok(!JSON.stringify(f.body).includes(a.id));
  assert.deepEqual(rows(env), [{ dev: DEV1, pid: a.id, blob: BLOB }]);
});

test('one row per phone and one per account: a save replaces the account\'s row, and takes the phone\'s row over', async () => {
  clock.set(T0);
  const env = makeEnv();
  const [a, b] = await players(env, 2, 'R');
  await save(env, a, DEV1, 'QUFBQQ==');
  await save(env, a, DEV1, 'QkJCQg==');
  assert.deepEqual(rows(env), [{ dev: DEV1, pid: a.id, blob: 'QkJCQg==' }], 'the same phone again: replaced');
  await save(env, a, DEV2, 'Q0NDQw==');
  assert.deepEqual(rows(env), [{ dev: DEV2, pid: a.id, blob: 'Q0NDQw==' }], 'the account on a new phone: the old row goes');
  await save(env, b, DEV2, 'RERERA==');
  assert.deepEqual(rows(env), [{ dev: DEV2, pid: b.id, blob: 'RERERA==' }], 'another account on this phone takes the row over');
  assert.equal((await find(env, DEV1)).body.err, 'none');
  assert.equal((await find(env, DEV2)).body.blob, 'RERERA==');
});

test('404 "none" alike for an unknown phone, a closed account and a deleted account', async () => {
  clock.set(T0);
  const env = makeEnv();
  const [a, b, c] = await players(env, 3, 'N');
  await save(env, a, DEV1);
  await save(env, b, DEV2);
  const none = await find(env, 'ab'.repeat(32));
  assert.deepEqual([none.status, none.body], [404, { ok: false, err: 'none', now: T0 }]);
  // closed (by the admin panel, or any way that leaves the row): never handed back
  q(env, 'UPDATE accounts SET closed = 1 WHERE id = ?', a.id);
  assert.deepEqual([(await find(env, DEV1)).status, (await find(env, DEV1)).body], [404, { ok: false, err: 'none', now: T0 }]);
  // deleted
  q(env, 'DELETE FROM accounts WHERE id = ?', b.id);
  assert.deepEqual((await find(env, DEV2)).body, { ok: false, err: 'none', now: T0 });
  void c;
});

test('a recovery that closes an account deletes its row in the same batch', async () => {
  clock.set(T0);
  const env = makeEnv();
  const old = new Player('OLD', { ip: '203.0.113.20' });
  const code = (await hello(env, old)).body.recovery;
  const [n] = await players(env, 1, 'Y');
  await save(env, old, DEV1);
  await save(env, n, DEV2);
  assert.equal((await post(env, n, '/v1/recover', { code })).status, 200);
  assert.deepEqual(rows(env), [{ dev: DEV2, pid: n.id, blob: BLOB }]);
  assert.equal((await find(env, DEV1)).status, 404);
});

test('forget (DELETE MY DATA) deletes the row; again is fine', async () => {
  clock.set(T0);
  const env = makeEnv();
  const [a, b] = await players(env, 2, 'F');
  await save(env, a, DEV1);
  await save(env, b, DEV2);
  assert.deepEqual((await post(env, a, '/v1/restore/forget')).body, { ok: true, now: T0 });
  assert.deepEqual((await post(env, a, '/v1/restore/forget')).body, { ok: true, now: T0 });
  assert.deepEqual(rows(env).map((r) => r.pid), [b.id], 'only its own');
  assert.equal((await find(env, DEV1)).status, 404);
});

test(`find: at most ${RESTORE_FINDS_PER_IP} an IP and IST day (429 "rate", nothing read); only a keyed hash of the IP is kept`, async () => {
  clock.set(T0);
  const env = makeEnv();
  const [a] = await players(env, 1, 'L');
  await save(env, a, DEV1);
  assert.equal(RESTORE_FINDS_PER_IP, 3000, 'thousands of phones behind one address of a mobile company, each asking once a day it plays');
  for (let i = 1; i <= 3; i++) {
    assert.equal((await find(env, 'ab'.repeat(32), '203.0.113.7')).status, 404);
    assert.equal(q1(env, 'SELECT n FROM ip_days WHERE h = ?', ipDayOf('restore', '203.0.113.7', T0)).n, i, 'one that finds nothing counts too');
  }
  asked(env, '203.0.113.7', RESTORE_FINDS_PER_IP - 1);
  assert.equal((await find(env, DEV1, '203.0.113.7')).status, 200);
  const late = await find(env, DEV1, '203.0.113.7');
  assert.deepEqual([late.status, late.body], [429, { ok: false, err: 'rate', now: T0 }], 'the limit hides even a real row');
  assert.equal((await find(env, DEV1, '203.0.113.8')).status, 200, 'another IP');
  const h = ipDayOf('restore', '203.0.113.7', T0);
  assert.equal(q1(env, 'SELECT n FROM ip_days WHERE h = ?', h).n, RESTORE_FINDS_PER_IP);
  assert.ok(q(env, 'SELECT h FROM ip_days').every((r) => /^[0-9a-f]{64}$/.test(r.h)), 'no IP in the table');
  // its own counter: the new accounts of that IP are not used up
  const fresh = new Player('L2', { ip: '203.0.113.7' });
  assert.equal((await hello(env, fresh)).status, 200);
  // the next IST day it works again; the cron deletes old counters
  clock.add(DAY);
  assert.equal((await find(env, DEV1, '203.0.113.7')).status, 200);
  clock.add(2 * DAY);
  await sweep(env);
  assert.equal(q1(env, 'SELECT COUNT(*) AS n FROM ip_days WHERE h = ?', h).n, 0);
});

test('finds from one /64 share the count', async () => {
  clock.set(T0);
  const env = makeEnv();
  const [a] = await players(env, 1, 'N');
  await save(env, a, DEV1);
  const n = () => q1(env, 'SELECT n FROM ip_days WHERE h = ?', ipDayOf('restore', '2001:db8:5:6::/64', T0)).n;
  for (let i = 0; i < 4; i++) {
    assert.equal((await find(env, DEV1, `2001:db8:5:6:${i.toString(16)}::${i + 1}`)).status, 200, `find ${i + 1}`);
    assert.equal(n(), i + 1);
  }
  asked(env, '2001:db8:5:6::/64', RESTORE_FINDS_PER_IP - 1);
  assert.equal((await find(env, DEV1, '2001:db8:5:6:abcd::9')).status, 200);
  const late = await find(env, DEV1, '2001:0DB8:0005:0006:ffff::1');
  assert.deepEqual([late.status, late.body.err], [429, 'rate']);
  assert.equal((await find(env, DEV1, '2001:db8:5:7::1')).status, 200, 'another /64');
  // an IPv4-mapped address counts with its IPv4
  assert.equal((await find(env, DEV1, '203.0.113.44')).status, 200);
  asked(env, '203.0.113.44', RESTORE_FINDS_PER_IP);
  assert.equal((await find(env, DEV1, '::ffff:203.0.113.44')).status, 429);
  assert.equal(n(), RESTORE_FINDS_PER_IP, 'a refused one is not counted');
});

test('many finds at once from one IP: never more than the limit get an answer', async () => {
  clock.set(T0);
  const env = makeEnv();
  const [a] = await players(env, 1, 'C');
  await save(env, a, DEV1);
  assert.equal((await find(env, DEV1, '203.0.113.9')).status, 200);
  asked(env, '203.0.113.9', RESTORE_FINDS_PER_IP - 20);
  const out = await Promise.all(Array.from({ length: 30 }, () => find(env, DEV1, '203.0.113.9')));
  assert.deepEqual([out.filter((r) => r.status === 200).length, out.filter((r) => r.status === 429).length], [20, 10]);
});

test('shapes and sizes: dev 64 lowercase hex, blob strict base64 up to 8192; save and forget are signed', async () => {
  clock.set(T0);
  const env = makeEnv();
  const [a] = await players(env, 1, 'Z');
  const max = 'A'.repeat(RESTORE_BLOB_MAX);
  assert.equal((await save(env, a, DEV1, max)).status, 200, 'the biggest blob');
  for (const [dev, blob] of [
    [DEV1.toUpperCase(), BLOB],
    [DEV1.slice(1), BLOB],
    [DEV1 + '0', BLOB],
    [7, BLOB],
    [undefined, BLOB],
    [DEV1, 'A'.repeat(RESTORE_BLOB_MAX + 4)],
    [DEV1, ''],
    [DEV1, 'QQ='],
    [DEV1, 'QUFB QQ=='],
    [DEV1, 'QUFBQQ==\n'],
    [DEV1, '****'],
    [DEV1, 12345678],
    [DEV1, null],
  ]) {
    const r = await post(env, a, '/v1/restore/save', { dev, blob });
    assert.ok([400, 413].includes(r.status), `${String(dev).slice(0, 8)} ${String(blob).slice(0, 12)}: ${r.status}`);
  }
  const big = await post(env, a, '/v1/restore/save', { dev: DEV1, blob: 'A'.repeat(RESTORE_BLOB_MAX * 2) });
  assert.deepEqual([big.status, big.body.err], [413, 'big']);
  for (const body of [{ dev: DEV1.toUpperCase() }, { dev: 'x' }, {}, '[]', 'nope']) assert.equal((await find(env, DEV1, '203.0.113.1', body)).status, 400);
  // unsigned save and forget: refused
  for (const path of ['/v1/restore/save', '/v1/restore/forget']) {
    const r = await send(env, new Request(`http://wa.test${path}`, { method: 'POST', body: JSON.stringify({ dev: DEV1, blob: BLOB }) }));
    assert.equal(r.status, 401, path);
  }
  // a save signed for another body: refused
  const forged = signedRequest(a, 'POST', '/v1/restore/save', { dev: DEV2, blob: BLOB }, { signBody: JSON.stringify({ dev: DEV1, blob: BLOB }) });
  assert.equal((await send(env, forged)).status, 401);
  assert.deepEqual(rows(env).map((r) => [r.dev, r.blob.length]), [[DEV1, RESTORE_BLOB_MAX]]);
});

// ---- which accounts a phone has had (table phones) --------------------------------------------------

// The code of a phone, worked out here with node:crypto: HMAC-SHA256 under the secret IP_KEY of the
// look-up id the phone sends, under a label of its own.
const phoneOf = (dev, key = IP_KEY) => createHmac('sha256', Buffer.from(key, 'base64')).update(`wolf-arena/phone/v1|${dev}`).digest('hex');
const phones = (env) => q(env, 'SELECT phone, pid, first, last FROM phones ORDER BY first, phone, pid');
const pairs = (env) => phones(env).map((r) => [r.phone, r.pid]);
const devOf = (i) => i.toString(16).padStart(2, '0').repeat(32);
const forget = (env, p) => post(env, p, '/v1/restore/forget');

test('phones: a save writes which account this phone has, once a day; a second account on it is a second row; a move leaves both', async () => {
  clock.set(T0);
  const env = makeEnv();
  const old = new Player('OLD', { ip: '203.0.113.21' });
  const code = (await hello(env, old)).body.recovery;
  const [a] = await players(env, 1, 'P');
  await save(env, old, DEV1);
  assert.deepEqual(phones(env), [{ phone: phoneOf(DEV1), pid: old.id, first: T0, last: T0 }]);
  clock.add(DAY - 1);
  await save(env, old, DEV1);
  assert.equal(phones(env)[0].last, T0, 'less than a day later: not written again');
  clock.add(1);
  await save(env, old, DEV1);
  assert.deepEqual(phones(env), [{ phone: phoneOf(DEV1), pid: old.id, first: T0, last: T0 + DAY }]);
  await save(env, a, DEV1, 'RERERA=='); // (a reinstall: a new account on the same phone)
  assert.deepEqual(pairs(env), [[phoneOf(DEV1), old.id], [phoneOf(DEV1), a.id]]);
  assert.equal((await post(env, a, '/v1/recover', { code })).status, 200);
  assert.deepEqual(pairs(env), [[phoneOf(DEV1), old.id], [phoneOf(DEV1), a.id]], 'after RESTORE COINS too');
  const f = await find(env, DEV1);
  assert.deepEqual(f.body, { ok: true, blob: 'RERERA==', now: Date.now() }, 'find says nothing of it');
});

test("phones: only a keyed code of the phone is kept there: nothing the phone sent, and no way back without the key", async () => {
  clock.set(T0);
  const env = makeEnv();
  const [a] = await players(env, 1, 'K');
  await save(env, a, DEV1);
  const [row] = phones(env);
  assert.match(row.phone, /^[0-9a-f]{64}$/);
  assert.ok(!JSON.stringify(row).includes(DEV1), 'not the id the phone sent');
  const guesses = [ipDayOf('restore', DEV1, T0), ipDayOf('accounts', DEV1, T0), createHmac('sha256', 'wolf-arena/phone/v1').update(DEV1).digest('hex'), createHmac('sha256', '').update(`wolf-arena/phone/v1|${DEV1}`).digest('hex')];
  assert.ok(!guesses.includes(row.phone), 'nor what an address is counted under, nor anything made without the key');
});

test('phones: without a usable IP_KEY the copy is kept all the same and nothing is written of the phone; a new key gives a phone a new code', async () => {
  clock.set(T0);
  const env = makeEnv();
  const [a] = await players(env, 1, 'W');
  for (const key of [undefined, '', 'not-a-key']) {
    env.IP_KEY = key;
    clock.add(MIN);
    assert.equal((await save(env, a, DEV1)).status, 200, String(key));
    assert.deepEqual(rows(env), [{ dev: DEV1, pid: a.id, blob: BLOB }]);
    assert.deepEqual(phones(env), []);
  }
  const next = randomBytes(32).toString('base64');
  for (const key of [IP_KEY, next]) {
    env.IP_KEY = key;
    clock.add(MIN);
    await save(env, a, DEV1);
  }
  assert.deepEqual(pairs(env), [[phoneOf(DEV1), a.id], [phoneOf(DEV1, next), a.id]]);
});

test(`phones: at most ${PHONES_MAX} for one account, its first ones; also when they come at the same moment`, async () => {
  clock.set(T0);
  const env = makeEnv();
  const [a, b] = await players(env, 2, 'M');
  for (let i = 1; i <= PHONES_MAX + 3; i++) {
    assert.equal((await save(env, a, devOf(i))).status, 200);
    clock.add(1000);
  }
  assert.deepEqual(phones(env).map((r) => r.phone), Array.from({ length: PHONES_MAX }, (_, i) => phoneOf(devOf(i + 1))), 'the first ones stay');
  assert.deepEqual(rows(env).map((r) => r.dev), [devOf(PHONES_MAX + 3)], 'its copy is the newest phone\'s, as ever');
  clock.add(DAY);
  await save(env, a, devOf(2));
  assert.equal(phones(env).find((r) => r.phone === phoneOf(devOf(2))).last, Date.now(), 'one it has is still written');
  // many at once (each call has its own ts)
  const at = Date.now();
  await Promise.all(Array.from({ length: PHONES_MAX + 4 }, (_, i) => send(env, signedRequest(b, 'POST', '/v1/restore/save', { dev: devOf(100 + i), blob: BLOB }, { ts: at + i }))));
  const n = phones(env).filter((r) => r.pid === b.id).length;
  assert.ok(n >= 1 && n <= PHONES_MAX, String(n));
});

test('phones: DELETE MY DATA deletes every row of the phones its account was on, and of those whose accounts moved to it; nobody else\'s', async () => {
  clock.set(T0);
  const env = makeEnv();
  const code = {};
  const make = async (name, i) => {
    const p = new Player(name, { ip: `203.0.113.${100 + i}` });
    code[name] = (await hello(env, p)).body.recovery;
    return p;
  };
  const [one, two, me, before, other] = await Promise.all(['ONE', 'TWO', 'ME', 'BEFORE', 'OTHER'].map(make));
  // ONE's coins went to TWO on another phone, TWO's to ME on a third one, where BEFORE was first
  await save(env, one, devOf(1));
  await save(env, two, devOf(2));
  await save(env, before, devOf(3));
  await save(env, me, devOf(3));
  await save(env, other, devOf(4));
  assert.equal((await post(env, two, '/v1/recover', { code: code.ONE })).status, 200);
  assert.equal((await post(env, me, '/v1/recover', { code: code.TWO })).status, 200);
  assert.equal(phones(env).length, 5);
  assert.deepEqual([(await forget(env, me)).status, (await forget(env, me)).status], [200, 200], 'twice is as good as once');
  assert.deepEqual(pairs(env), [[phoneOf(devOf(4)), other.id]]);
  assert.deepEqual(rows(env).map((r) => r.pid), [other.id], 'and its copy');
  // the phone's next account starts a new row
  clock.add(MIN);
  await save(env, before, devOf(3));
  assert.deepEqual(phones(env).at(-1), { phone: phoneOf(devOf(3)), pid: before.id, first: Date.now(), last: Date.now() });
});

test('migration 0025: one new table with its index, and nothing else changes; it takes no phone that is not a code', () => {
  const F = '0025_phones.sql';
  assert.ok(MIGRATION_FILES.includes(F), F);
  const upTo = (last) => {
    const DB = new D1Shim();
    for (const f of MIGRATION_FILES.filter((x) => x <= last)) DB.db.exec(migrationSql(f));
    return DB.db.prepare("SELECT type, name, sql FROM sqlite_master WHERE name NOT LIKE 'sqlite_%' ORDER BY name").all().map((r) => ({ ...r }));
  };
  const was = upTo(MIGRATION_FILES[MIGRATION_FILES.indexOf(F) - 1]);
  const now = upTo(F);
  for (const o of was) assert.deepEqual(now.find((x) => x.name === o.name), o, o.name);
  assert.deepEqual(now.filter((o) => !was.some((x) => x.name === o.name)).map((o) => `${o.type} ${o.name}`), ['table phones', 'index phones_pid']);
  assert.doesNotMatch(migrationSql(F).replace(/--.*$/gm, ''), /\b(ALTER|DROP|UPDATE|DELETE|INSERT)\b/i);
  const env = makeEnv();
  assert.throws(() => q(env, "INSERT INTO phones (phone, pid, first, last) VALUES ('short', 'a', 1, 1)"), /CHECK/);
});
