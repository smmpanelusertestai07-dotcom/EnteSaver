// RESTORE AFTER A REINSTALL (SERVER.txt, RESTORE; the contract's part D): save (signed), find
// (unsigned, limited per IP and IST day), forget (signed). The blob is opaque, find never says
// whose it is, and a closed or deleted account's blob is never handed out.
import assert from 'node:assert/strict';
import { after, before, test } from 'node:test';
import { DAY, RESTORE_BLOB_MAX, RESTORE_FINDS_PER_IP } from '../src/config.js';
import { Player, T0, clock, hello, ipDayOf, makeEnv, makeKeys, players, post, q, q1, send, signedRequest, sweep } from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(12);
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
  for (let i = 0; i < RESTORE_FINDS_PER_IP - 1; i++) assert.equal((await find(env, 'ab'.repeat(32), '203.0.113.7')).status, 404);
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
  for (let i = 0; i < RESTORE_FINDS_PER_IP; i++) {
    assert.equal((await find(env, DEV1, `2001:db8:5:6:${i.toString(16)}::${i + 1}`)).status, 200, `find ${i + 1}`);
  }
  const late = await find(env, DEV1, '2001:0DB8:0005:0006:ffff::1');
  assert.deepEqual([late.status, late.body.err], [429, 'rate']);
  assert.equal((await find(env, DEV1, '2001:db8:5:7::1')).status, 200, 'another /64');
  // an IPv4-mapped address counts with its IPv4
  for (let i = 0; i < RESTORE_FINDS_PER_IP; i++) assert.equal((await find(env, DEV1, '203.0.113.44')).status, 200);
  assert.equal((await find(env, DEV1, '::ffff:203.0.113.44')).status, 429);
  assert.equal(q1(env, 'SELECT n FROM ip_days WHERE h = ?', ipDayOf('restore', '2001:db8:5:6::/64', T0)).n, RESTORE_FINDS_PER_IP);
});

test('many finds at once from one IP: never more than the limit get an answer', async () => {
  clock.set(T0);
  const env = makeEnv();
  const [a] = await players(env, 1, 'C');
  await save(env, a, DEV1);
  const out = await Promise.all(Array.from({ length: RESTORE_FINDS_PER_IP + 10 }, () => find(env, DEV1, '203.0.113.9')));
  assert.deepEqual(
    [out.filter((r) => r.status === 200).length, out.filter((r) => r.status === 429).length],
    [RESTORE_FINDS_PER_IP, 10],
  );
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
