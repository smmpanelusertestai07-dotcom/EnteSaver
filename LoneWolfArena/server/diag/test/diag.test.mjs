// THE CRASH ENDPOINT (src/diag.js, README.txt): the routes, the size cap before anything is read,
// each field's check, what is dropped and what is scrubbed.
import assert from 'node:assert/strict';
import { describe, test } from 'node:test';
import { DIAG_BODY, KINDS, RETRY_H, reportOf } from '../src/diag.js';
import { diagEnv, report, send } from './helpers.mjs';

describe('routes', () => {
  test('only POST /v1/diag: another path 404, another method 405, every answer JSON with now', async () => {
    const env = diagEnv();
    for (const path of ['/', '/v1/diag/', '/v1/diagx', '/v1/me', '/v1/diag/x']) {
      const r = await send(env, report(), { path });
      assert.deepEqual([r.status, r.body.ok, r.body.err], [404, false, 'route'], path);
      assert.equal(typeof r.body.now, 'number');
      assert.equal(r.headers.get('content-type'), 'application/json; charset=utf-8');
      assert.equal(r.headers.get('cache-control'), 'no-store');
    }
    for (const method of ['GET', 'PUT', 'DELETE', 'PATCH']) {
      const r = await send(env, report(), { method });
      assert.deepEqual([r.status, r.body.err], [405, 'method'], method);
    }
  });

  test('a Content-Length over 8192 is 413 before a byte of the body is read', async () => {
    let pulled = false;
    // (a high-water mark of 0: the stream is pulled only when somebody reads it)
    const body = new ReadableStream(
      {
        pull() {
          pulled = true;
          throw new Error('the body was read');
        },
      },
      { highWaterMark: 0 },
    );
    const r = await send(diagEnv(), null, { raw: body, headers: { 'content-length': String(DIAG_BODY + 1) } });
    assert.deepEqual([r.status, r.body.err], [413, 'big']);
    assert.equal(pulled, false);
    for (const len of ['-1', '1e4', 'x', '99999999999']) {
      assert.equal((await send(diagEnv(), report(), { headers: { 'content-length': len } })).status, 413, len);
    }
  });

  test('a body over 8192 bytes without a Content-Length is 413 too (read up to the cap, no further)', async () => {
    const big = JSON.stringify(report({ log: Array.from({ length: 50 }, () => 'x'.repeat(200)) }));
    assert.ok(big.length > DIAG_BODY);
    let sent = 0;
    const enc = new TextEncoder().encode(big);
    const body = new ReadableStream({
      pull(c) {
        if (sent >= enc.length) return c.close();
        c.enqueue(enc.slice(sent, sent + 1024));
        sent += 1024;
        return undefined;
      },
    });
    const r = await send(diagEnv(), null, { raw: body });
    assert.deepEqual([r.status, r.body.err], [413, 'big']);
    assert.ok(sent <= DIAG_BODY + 2048, `read ${sent} bytes`);
  });

  test('not JSON, or JSON that is not an object: 400 "bad"', async () => {
    for (const raw of ['', 'x', '[1]', 'null', '"a"', '{"v":1', 'ÿ']) {
      const r = await send(diagEnv(), null, { raw });
      assert.deepEqual([r.status, r.body.err], [400, 'bad'], JSON.stringify(raw));
    }
  });
});

describe('the fields', () => {
  // [field, a wrong value] (undefined: missing)
  const WRONG = [
    ['v', 2], ['v', '1'], ['v', undefined],
    ['app', 'godot'], ['app', undefined],
    ['ver', '1'], ['ver', '1.2.3.4.5'], ['ver', '1.15.0-beta'], ['ver', '1000.0'], ['ver', 115], ['ver', undefined],
    ['code', 0], ['code', 1000001], ['code', 33.5], ['code', '33'], ['code', undefined],
    ['os', 'x'.repeat(25)], ['os', 13], ['os', undefined],
    ['api', -1], ['api', 100], ['api', 3.3], ['api', undefined],
    ['model', 'x'.repeat(41)], ['model', 'Pixel<7>'], ['model', 'Pixel 7\n'], ['model', 'Pixel/7'], ['model', undefined],
    ['gfx', 'x'.repeat(25)], ['gfx', null], ['gfx', undefined],
    ['mem', -1], ['mem', 65537], ['mem', '3800'], ['mem', undefined],
    ['scene', 'x'.repeat(33)], ['scene', 'Main Menu'], ['scene', 'a-b'], ['scene', undefined],
    ['kind', 'panic'], ['kind', 'Exception'], ['kind', undefined],
    ['hash', '0123456789ABCDEF'], ['hash', '0123456789abcde'], ['hash', '0123456789abcdef0'], ['hash', undefined],
    ['type', 'x'.repeat(81)], ['type', 7], ['type', undefined],
    ['frames', 'WolfArena.Game.Arena.NextRound'], ['frames', Array(6).fill('a')], ['frames', ['x'.repeat(161)]], ['frames', [1]],
    ['log', Array(51).fill('a')], ['log', ['x'.repeat(201)]], ['log', [null]], ['log', {}],
    ['at', -1], ['at', 1.5], ['at', '1765000000000'], ['at', undefined],
    ['count', 0], ['count', 1001], ['count', undefined],
    ['reason', 'x'.repeat(201)], ['reason', 0],
  ];

  test('each check: 400 "bad" with the field', async () => {
    const env = diagEnv();
    for (const [field, value] of WRONG) {
      const r = await send(env, report({ [field]: value }));
      assert.deepEqual([r.status, r.body.err, r.body.field], [400, 'bad', field], `${field} = ${JSON.stringify(value)}`);
      assert.throws(() => reportOf(report({ [field]: value })), (e) => e.status === 400 && e.extra.field === field);
    }
  });

  test('the edges pass: sizes counted in characters, every kind, empty texts, frames and log optional', () => {
    const ok = [
      { ver: '1.15', code: 1, api: 0, mem: 0, count: 1, at: 0 },
      { ver: '999.999.999.999', code: 1000000, api: 99, mem: 65536, count: 1000 },
      { os: 'x'.repeat(24), model: 'Redmi Note 12 Pro+ 5G (2209116AG)', gfx: '', scene: '', type: '', reason: 'r'.repeat(200) },
      { os: '😀'.repeat(24), type: 'é'.repeat(80) },
      { frames: Array(5).fill('f'.repeat(160)), log: Array(50).fill('l'.repeat(200)) },
      { frames: undefined, log: undefined, reason: undefined },
      ...KINDS.map((kind) => ({ kind })),
    ];
    for (const o of ok) assert.doesNotThrow(() => reportOf(report(o)), JSON.stringify(o).slice(0, 80));
  });

  test('anything else is dropped; every string is scrubbed again (code names by the path and hex rules only)', () => {
    const r = reportOf(
      report({
        extra: 'dropped', id: '0123456789abcdef0123456789abcdef', name: 'Ravi', ip: '203.0.113.9',
        os: 'Android 13 a@example.com',
        model: 'X 0123456789ab',
        gfx: 'Vulkan 1234567',
        scene: 'Arena_0123456789ab',
        type: 'Bad.TypeX0123456789abc',
        frames: ['WolfArena.Online.MatchSessionReconnectCoordinator.HandleSocketClosedUnexpectedly', '/data/user/0/com.wolfarena.game/x.cs'],
        log: ['join q-0123456789abcdef01234567 by ravi.k@mybank from 203.0.113.9', 'code ABCD-EFGH-JKLM'],
        reason: 'killed at 198.51.100.1 pid 1234567',
      }),
    );
    assert.deepEqual(Object.keys(r).sort(), ['api', 'at', 'code', 'count', 'frames', 'gfx', 'hash', 'kind', 'log', 'mem', 'model', 'os', 'reason', 'scene', 'top', 'type', 'ver'].sort());
    assert.equal(r.os, 'Android 13 <email>');
    assert.equal(r.model, 'X <id>');
    assert.equal(r.gfx, 'Vulkan <n>');
    assert.equal(r.scene, 'Arena_<id>');
    assert.equal(r.type, 'Bad.TypeX<id>');
    assert.deepEqual(r.frames, ['WolfArena.Online.MatchSessionReconnectCoordinator.HandleSocketClosedUnexpectedly', '<app>/x.cs']);
    assert.equal(r.top, r.frames[0]);
    assert.deepEqual(r.log, ['join q-<id> by <upi> from <ip>', 'code <code>']);
    assert.equal(r.reason, 'killed at <ip> pid <n>');
  });

  test('a mark longer than what it stands for never makes a field longer than its size', () => {
    const r = reportOf(report({ os: 'a@b c@d e@f g@h i@j', log: ['x@y '.repeat(50).slice(0, 200)] }));
    assert.ok([...r.os].length <= 24, r.os);
    assert.ok([...r.log[0]].length <= 200);
  });
});

test('every 5xx says how long to wait: retry_h', async () => {
  // (until the store is there, a good report is refused like one sent while the store is off)
  const r = await send(diagEnv(), report());
  assert.equal(r.status, 503);
  assert.deepEqual([r.body.ok, r.body.err, r.body.retry_h], [false, 'off', RETRY_H]);
});
