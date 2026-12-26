// THE CRASH ENDPOINT (src/diag.js, README.txt): the routes, the size cap before anything is read,
// each field's check, what is dropped and what is scrubbed; the store, its caps and their cost.
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { createHmac } from 'node:crypto';
import { readFileSync } from 'node:fs';
import { beforeEach, describe, test } from 'node:test';
import { DIAG_BODY, KINDS, RETRY_H, RULES, addressOf, forgetIsolate, reportOf, rulesOf } from '../src/diag.js';
import { netOf } from '../../src/iphash.js';
import { DIAG_IP_KEY, diagDb, diagEnv, report, rows, send } from './helpers.mjs';

// (the isolate's memory: the day found full, the key, the rules, what the log said)
beforeEach(() => forgetIsolate());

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

const HOUR = 3600000;
const DAY = 24 * HOUR;
const T = Date.UTC(2026, 11, 17, 6, 0, 0); // 17 Dec 2026, 11:30 IST
const NEXT_DAY = Date.UTC(2026, 11, 17, 18, 30, 0); // 18 Dec, 00:00 IST
const rules = (o) => JSON.stringify(o);
const keep = async (env, o = {}, body = report()) => (await send(env, body, { now: T, ...o })).body.kept;

// what console.warn says while fn runs
async function warnings(fn) {
  const lines = [];
  const real = console.warn;
  console.warn = (...a) => lines.push(a.map(String).join(' '));
  try {
    await fn();
  } finally {
    console.warn = real;
  }
  return lines;
}

describe('the store', () => {
  test('a good report is kept: one group, one hit row, one sample, as scrubbed; two queries', async () => {
    const env = diagEnv();
    const body = report({ log: ['+1.0s E Net: 203.0.113.50 said no', '+1.2s W Arena: round 3'], count: 2, reason: 'crash' });
    const r = await send(env, body, { now: T });
    assert.deepEqual([r.status, r.body], [200, { ok: true, kept: true, now: T }]);
    assert.equal(env.DIAG.calls, 2);
    assert.deepEqual(rows(env, 'crash_groups'), [{
      hash: body.hash, kind: 'exception', type: 'NullReferenceException', top: body.frames[0], first_at: T, last_at: T,
      total: 2, first_code: 33, last_code: 33, state: 'new', fixed_in: 0, back: 0, note: '',
    }]);
    assert.deepEqual(rows(env, 'crash_hits'), [{ hash: body.hash, day: '2026-12-17', code: 33, n: 2 }]);
    const [s] = rows(env, 'crash_samples');
    assert.deepEqual({ ...s, frames: JSON.parse(s.frames), log: JSON.parse(s.log) }, {
      id: 1, hash: body.hash, at: body.at, got: T, code: 33, ver: '1.15.0', os: 'Android 13', api: 33, model: 'SM-A145F',
      gfx: 'Vulkan', mem: 3800, scene: 'Arena', frames: body.frames, log: ['+1.0s E Net: <ip> said no', '+1.2s W Arena: round 3'],
      reason: 'crash',
    });
    assert.deepEqual(rows(env, 'diag_days'), [{ day: '2026-12-17', n: 1 }]);
    assert.deepEqual(rows(env, 'diag_ips').map((x) => [x.day, x.n]), [['2026-12-17', 1]]);
  });

  test('without DIAG_IP_KEY, with one that is not 32 bytes in base64, or without the database: 503 "off" with retry_h, nothing sent, the log says why once (never the address)', async () => {
    const short = Buffer.alloc(16, 7).toString('base64');
    const cases = [
      [{ DIAG_IP_KEY: undefined }, 'DIAG_IP_KEY is not set'],
      [{ DIAG_IP_KEY: '' }, 'DIAG_IP_KEY is not set'],
      [{ DIAG_IP_KEY: short }, 'DIAG_IP_KEY is not 32 bytes in base64'],
      [{ DIAG_IP_KEY: `${DIAG_IP_KEY.slice(0, 42)}!=` }, 'DIAG_IP_KEY is not 32 bytes in base64'],
      [{ DIAG: undefined }, 'the D1 binding DIAG is missing'],
    ];
    for (const [vars, why] of cases) {
      forgetIsolate();
      const env = diagEnv(vars);
      const db = env.DIAG ?? diagDb();
      const said = await warnings(async () => {
        for (let i = 0; i < 3; i++) {
          const r = await send(env, report(), { now: T, ip: '198.51.100.77' });
          assert.deepEqual([r.status, r.body.ok, r.body.err, r.body.retry_h, r.body.now], [503, false, 'off', RETRY_H, T], why);
        }
      });
      assert.equal(db.prepared, 0, why);
      assert.equal(said.length, 1, why);
      assert.ok(said[0].startsWith(`wa-diag: ${why}: every report is refused with 503`), said[0]);
      assert.ok(!said[0].includes('198.51.100.77'));
    }
    // a key in base64url, with or without its "=", is taken
    const url = DIAG_IP_KEY.replaceAll('+', '-').replaceAll('/', '_');
    for (const k of [url, url.replace(/=$/, '')]) assert.equal(await keep(diagEnv({ DIAG_IP_KEY: k })), true, k);
  });

  test('the 11th report of a day from one address is not kept and writes no row; another address is kept; the next IST day starts again', async () => {
    const env = diagEnv();
    env.DIAG.meter = true;
    for (let i = 0; i < RULES.ip_day; i++) assert.equal(await keep(env, { ip: '198.51.100.7' }), true, `report ${i + 1}`);
    const written = env.DIAG.written;
    const calls = env.DIAG.calls;
    const r = await send(env, report(), { now: T + HOUR, ip: '198.51.100.7' });
    assert.deepEqual([r.status, r.body], [200, { ok: true, kept: false, now: T + HOUR }]);
    assert.equal(env.DIAG.written, written, 'no row written');
    assert.equal(env.DIAG.calls, calls + 1, 'one query');
    assert.deepEqual(rows(env, 'diag_days').map((x) => x.n), [RULES.ip_day], 'the day\'s counter did not move');
    assert.equal(rows(env, 'crash_groups')[0].total, RULES.ip_day);
    assert.equal(await keep(env, { ip: '198.51.100.8' }), true);
    assert.equal(await keep(env, { ip: '198.51.100.7', now: NEXT_DAY }), true);
    assert.deepEqual(rows(env, 'diag_days').map((x) => [x.day, x.n]), [['2026-12-17', RULES.ip_day + 1], ['2026-12-18', 1]]);
  });

  test('two requests of one address at the same moment never pass ip_day; nor do many addresses pass day_max', async () => {
    const env = diagEnv({ DIAG_RULES: rules({ ip_day: 1, day_max: 3 }) });
    const one = await Promise.all(Array.from({ length: 6 }, () => keep(env, { ip: '198.51.100.9' })));
    assert.equal(one.filter(Boolean).length, 1);
    const many = await Promise.all(Array.from({ length: 12 }, (_, i) => keep(env, { ip: `10.0.0.${i + 1}` })));
    assert.equal(many.filter(Boolean).length, 2);
    assert.deepEqual(rows(env, 'diag_days').map((x) => x.n), [3]);
    assert.equal(rows(env, 'crash_groups')[0].total, 3);
  });

  test('IPv6 is counted per /64: two addresses of one /64 share one count, two /64s do not; ::ffff:a.b.c.d counts as a.b.c.d', async () => {
    const env = diagEnv({ DIAG_RULES: rules({ ip_day: 2 }) });
    assert.equal(await keep(env, { ip: '2001:db8:1:2::1' }), true);
    assert.equal(await keep(env, { ip: '2001:0DB8:0001:0002:ffff:ffff:ffff:fffe' }), true);
    assert.equal(await keep(env, { ip: '2001:db8:1:2:0:0:0:3' }), false);
    assert.equal(await keep(env, { ip: '2001:db8:1:3::1' }), true);
    assert.equal(await keep(env, { ip: '192.0.2.4' }), true);
    assert.equal(await keep(env, { ip: '::ffff:192.0.2.4' }), true);
    assert.equal(await keep(env, { ip: '::FFFF:c000:204' }), false);
    const cases = [
      ['2001:db8:1:2::1', '2001:db8:1:2::/64'], ['2001:DB8:1:2:a:b:c:d', '2001:db8:1:2::/64'], ['::1', '0:0:0:0::/64'],
      ['fe80::1%wlan0', 'fe80:0:0:0::/64'], ['1:2:3:4:5:6:1.2.3.4', '1:2:3:4::/64'], ['::ffff:1.2.3.4', '1.2.3.4'],
      ['192.0.2.4', '192.0.2.4'], [' 192.0.2.4 ', '192.0.2.4'], ['', ''], [null, ''], ['1:::2', '1:::2'], ['::ffff:1.2.3.400', '::ffff:1.2.3.400'],
    ];
    for (const [ip, want] of cases) assert.equal(addressOf(ip), want, String(ip));
  });

  test('the address rule is wa-api\'s own netOf (src/iphash.js): one IPv6 /64 helper for both Workers', () => {
    for (const ip of ['2001:db8:1:2::1', '2001:DB8:1:2:a:b:c:d', 'fe80::1%wlan0', '::ffff:1.2.3.4', '::FFFF:c000:204', '0:0:0:0:0:ffff:cb00:714d', '192.0.2.4', '1:::2', 'none']) {
      assert.equal(addressOf(ip), netOf(ip.toLowerCase()), ip);
    }
    const src = readFileSync(new URL('../src/diag.js', import.meta.url), 'utf8');
    assert.match(src, /^import \{ netOf \} from '\.\.\/\.\.\/src\/iphash\.js';$/m);
    assert.doesNotMatch(src, /::\/64/, 'no /64 rule of its own');
  });

  test('the day key is HMAC-SHA256 under DIAG_IP_KEY of "wa-diag/ip-day/v1|" + IST date + "|" + address; no address is stored', async () => {
    const env = diagEnv();
    await keep(env, { ip: '198.51.100.20' });
    await keep(env, { ip: '2001:db8:aa:bb:1:2:3:4', now: NEXT_DAY });
    const hmac = (text) => createHmac('sha256', Buffer.from(DIAG_IP_KEY, 'base64')).update(text).digest('hex');
    assert.deepEqual(rows(env, 'diag_ips', 'ORDER BY day').map((x) => [x.k, x.day]), [
      [hmac('wa-diag/ip-day/v1|2026-12-17|198.51.100.20'), '2026-12-17'],
      [hmac('wa-diag/ip-day/v1|2026-12-18|2001:db8:aa:bb::/64'), '2026-12-18'],
    ]);
    const all = JSON.stringify(Object.fromEntries(['crash_groups', 'crash_hits', 'crash_samples', 'diag_ips', 'diag_days'].map((t) => [t, rows(env, t)])));
    for (const bit of ['198.51.100.20', '2001:db8:aa', '198.51.100']) assert.ok(!all.includes(bit), bit);
  });

  test('day_max: past it nothing is written; 2,000 requests from distinct addresses then send no query at all in this isolate; the next IST day starts again', async () => {
    const env = diagEnv({ DIAG_RULES: rules({ day_max: 40 }) });
    env.DIAG.meter = true;
    let most = 0;
    for (let i = 0; i < 40; i++) {
      const before = env.DIAG.written;
      // the dearest case: a new address, a new group, a new hit row and a sample every time
      assert.equal(await keep(env, { ip: `10.1.0.${i + 1}` }, report({ hash: (0x1000000000000000n + BigInt(i)).toString(16) })), true);
      most = Math.max(most, env.DIAG.written - before);
    }
    assert.ok(most <= 15, `a kept report wrote ${most} rows`);
    assert.ok(env.DIAG.written < 40 * 15, `${env.DIAG.written} rows for 40 reports`);
    assert.equal(rows(env, 'crash_samples').length, 40);
    const written = env.DIAG.written;
    // the first one past the cap: one query, no row; it tells the isolate the day is full
    assert.equal(await keep(env, { ip: '10.2.0.1' }), false);
    assert.equal(env.DIAG.written, written);
    const prepared = env.DIAG.prepared;
    const calls = env.DIAG.calls;
    for (let i = 0; i < 2000; i++) {
      const r = await send(env, report(), { now: T + i * 1000, ip: `2001:db8:${i.toString(16)}::1` });
      assert.deepEqual([r.status, r.body.kept], [200, false]);
    }
    assert.equal(env.DIAG.prepared, prepared, 'no statement prepared');
    assert.equal(env.DIAG.calls, calls, 'no query sent');
    assert.equal(env.DIAG.written, written, 'no row written');
    assert.deepEqual(rows(env, 'diag_days').map((x) => x.n), [40]);
    // a bad report is still a bad report
    assert.equal((await send(env, report({ v: 2 }), { now: T })).status, 400);
    // the next IST day
    assert.equal(await keep(env, { ip: '10.2.0.1', now: NEXT_DAY }), true);
  });

  test('day_max 0 keeps nothing (one query, then none that day)', async () => {
    const env = diagEnv({ DIAG_RULES: rules({ day_max: 0 }) });
    assert.equal(await keep(env), false);
    assert.equal(await keep(env, { ip: '10.9.9.9' }), false);
    assert.equal(env.DIAG.calls, 1);
    assert.deepEqual(rows(env, 'crash_groups'), []);
  });

  test('no query ever sums or scans diag_ips: each reads or writes one row by its key', async () => {
    const env = diagEnv({ DIAG_RULES: rules({ ip_day: 2, day_max: 6 }) });
    for (let i = 0; i < 10; i++) await keep(env, { ip: `10.3.0.${i % 4}`, now: T + i });
    await keep(env, { now: NEXT_DAY });
    const touching = [...new Map(env.DIAG.sent.filter((x) => /diag_ips/.test(x.sql)).map((x) => [x.sql, x])).values()];
    assert.equal(touching.length, 2);
    for (const { sql, params } of touching) {
      assert.doesNotMatch(sql, /\b(sum|count|total|avg|min|max|group_concat)\s*\(|GROUP BY/i, sql);
      const plan = env.DIAG.db.prepare(`EXPLAIN QUERY PLAN ${sql}`).all(...params).map((x) => x.detail);
      assert.ok(!plan.some((d) => /\bSCAN diag_ips\b/.test(d)), `${sql}\n${plan.join('\n')}`);
    }
  });

  test('the group: total and last seen add up, first seen and first_code stay, last_code is the highest; another hash is another group', async () => {
    const env = diagEnv();
    await keep(env, { now: T }, report({ code: 33, count: 3 }));
    await keep(env, { now: T + HOUR }, report({ code: 35, count: 1 }));
    await keep(env, { now: T + 2 * HOUR }, report({ code: 34, count: 2 }));
    await keep(env, { now: T + 3 * HOUR }, report({ hash: 'fedcba9876543210', kind: 'anr', type: '', frames: [] }));
    assert.deepEqual(rows(env, 'crash_groups', 'ORDER BY first_at').map((g) => [g.hash, g.kind, g.top, g.first_at, g.last_at, g.total, g.first_code, g.last_code]), [
      ['0123456789abcdef', 'exception', 'WolfArena.Game.Arena.NextRound', T, T + 2 * HOUR, 6, 33, 35],
      ['fedcba9876543210', 'anr', '', T + 3 * HOUR, T + 3 * HOUR, 1, 33, 33],
    ]);
    assert.deepEqual(rows(env, 'crash_hits', 'ORDER BY hash, code').map((h) => [h.hash.slice(0, 4), h.day, h.code, h.n]), [
      ['0123', '2026-12-17', 33, 3], ['0123', '2026-12-17', 34, 2], ['0123', '2026-12-17', 35, 1], ['fedc', '2026-12-17', 33, 1],
    ]);
    await keep(env, { now: NEXT_DAY }, report({ code: 35, count: 4 }));
    assert.deepEqual(rows(env, 'crash_hits', "WHERE hash = '0123456789abcdef' ORDER BY day, code").map((h) => [h.day, h.code, h.n]), [
      ['2026-12-17', 33, 3], ['2026-12-17', 34, 2], ['2026-12-17', 35, 1], ['2026-12-18', 35, 4],
    ]);
  });

  test('a FIXED group reported from its fixed_in or a later versionCode is NEW again with back = 1; from an older one it stays FIXED; IGNORED stays ignored', async () => {
    const env = diagEnv();
    await keep(env, { now: T }, report({ code: 33 }));
    await keep(env, { now: T }, report({ code: 33, hash: 'aaaaaaaaaaaaaaaa' }));
    env.DIAG.db.exec("UPDATE crash_groups SET state = 'fixed', fixed_in = 40 WHERE hash = '0123456789abcdef'");
    env.DIAG.db.exec("UPDATE crash_groups SET state = 'ignored' WHERE hash = 'aaaaaaaaaaaaaaaa'");
    const group = (hash = '0123456789abcdef') => rows(env, 'crash_groups', `WHERE hash = '${hash}'`).map((g) => [g.state, g.back, g.fixed_in, g.total])[0];
    await keep(env, { now: T + 1 }, report({ code: 39 }));
    assert.deepEqual(group(), ['fixed', 0, 40, 2]);
    await keep(env, { now: T + 2 }, report({ code: 40 }));
    assert.deepEqual(group(), ['new', 1, 40, 3]);
    await keep(env, { now: T + 3 }, report({ code: 41 }));
    assert.deepEqual(group(), ['new', 1, 40, 4]);
    await keep(env, { now: T + 4 }, report({ code: 99, hash: 'aaaaaaaaaaaaaaaa' }));
    assert.deepEqual(group('aaaaaaaaaaaaaaaa'), ['ignored', 0, 0, 2]);
  });

  test('a versionCode above the newest one given out is refused with 503, so the phone keeps its report, and nothing is stored: no group keeps it as its code, a FIXED one stays FIXED', async () => {
    const env = diagEnv({ DIAG_RULES: rules({ code_max: 40 }) });
    await keep(env, { now: T }, report({ code: 39 }));
    env.DIAG.db.exec("UPDATE crash_groups SET state = 'fixed', fixed_in = 40");
    const before = ['crash_groups', 'crash_hits', 'crash_samples', 'diag_ips', 'diag_days'].map((t) => rows(env, t));
    const asked = env.DIAG.prepared;
    const said = await warnings(async () => {
      for (const code of [41, 1000, 1000000]) {
        const r = await send(env, report({ code }), { now: T + 1 });
        assert.deepEqual([r.status, r.body.ok, r.body.err, r.body.retry_h], [503, false, 'code', RETRY_H], String(code));
      }
    });
    assert.equal(env.DIAG.prepared, asked, 'no query, so nothing of the day is used up');
    assert.deepEqual(['crash_groups', 'crash_hits', 'crash_samples', 'diag_ips', 'diag_days'].map((t) => rows(env, t)), before);
    // (the log says it once, and never the number that a stranger can choose)
    assert.deepEqual(said, ['wa-diag: a report from a versionCode above code_max (40) was refused with 503: a new release? raise it (README.txt DEPLOY)']);
    // the newest one itself is taken, and brings the group back
    assert.equal(await keep(env, { now: T + 2 }, report({ code: 40 })), true);
    assert.deepEqual(rows(env, 'crash_groups').map((g) => [g.state, g.back, g.last_code]), [['new', 1, 40]]);
  });

  test('code_max is the newest code of tools/version_codes.txt; DIAG_RULES can raise it, never lower it (a forgotten one would refuse a new release)', async () => {
    const lines = readFileSync(new URL('../../../tools/version_codes.txt', import.meta.url), 'utf8').split('\n').filter((l) => /^\d+ /.test(l));
    const newest = Math.max(...lines.map((l) => Number(l.split(' ')[0])));
    assert.ok(lines.length > 5 && newest >= 31, 'the file has its lines');
    assert.equal(RULES.code_max, newest, `the newest build is ${newest}, NEWEST in server/diag/src/diag.js is ${RULES.code_max}: python3 LoneWolfArena/tools/qa/release_codes.py says which list is behind and what to write; deploy wa-diag before that build goes out`);
    for (const [text, want] of [[undefined, newest], [rules({ code_max: newest + 9 }), newest + 9], [rules({ code_max: newest - 1 }), newest], [rules({ code_max: 1000001 }), newest]]) {
      forgetIsolate();
      await warnings(() => assert.equal(rulesOf({ DIAG_RULES: text }).code_max, want, String(text)));
    }
    forgetIsolate();
    const real = { DIAG: diagDb(), DIAG_IP_KEY }; // (as it runs without the optional secret)
    assert.equal(await keep(real, {}, report({ code: newest })), true);
    await warnings(async () => assert.equal((await send(real, report({ code: newest + 1 }), { now: T })).status, 503));
  });

  test('samples: at most 5 a group and one per 24 hours (code defaults); DIAG_RULES changes both', async () => {
    const env = diagEnv();
    for (let i = 0; i < 9; i++) await keep(env, { now: T + i * 12 * HOUR, ip: `10.4.0.${i}` });
    assert.deepEqual(rows(env, 'crash_samples').map((x) => (x.got - T) / HOUR), [0, 24, 48, 72, 96]);
    assert.equal(rows(env, 'crash_groups')[0].total, 9);
    forgetIsolate();
    const two = diagEnv({ DIAG_RULES: rules({ samples: 2, sample_gap_h: 1 }) });
    for (let i = 0; i < 5; i++) await keep(two, { now: T + i * 40 * 60000 });
    assert.deepEqual(rows(two, 'crash_samples').map((x) => (x.got - T) / 60000), [0, 80]);
    forgetIsolate();
    const none = diagEnv({ DIAG_RULES: rules({ samples: 0 }) });
    await keep(none);
    assert.deepEqual([rows(none, 'crash_samples').length, rows(none, 'crash_groups').length], [0, 1]);
  });

  test('no field of the request is stored unscrubbed', async () => {
    const env = diagEnv();
    const secret = {
      email: 'ravi.k@example.com', upi: 'ravi@mybank', ip4: '203.0.113.77', ip6: '2001:db8:77::77', query: 'tok=abcdef',
      path: '/data/user/0/com.wolfarena.game/files', code: 'ABCD-EFGH-JKLM', hex: '0123456789abcdef0123', b64: 'Zm9vYmFyYmF6cXV4MTIzNDU2Nzg5', digits: '8641975',
    };
    // (a query is a query after a "?" of a URL or path: the rule takes nothing else)
    const text = Object.entries(secret).map(([k, v]) => (k === 'query' ? `/a?${v}` : v)).join(' ');
    const body = report({
      os: `A ${secret.ip4}`, gfx: `G ${secret.digits}`, model: `M ${secret.hex}`, scene: `S_${secret.hex}`,
      type: `T ${secret.path}/x ${secret.hex}`, frames: [`F ${secret.path}/y.cs ${secret.hex}`],
      log: [text.slice(0, 200), `${secret.email} https://x.test/a?${secret.query} ${secret.ip6}`], reason: text.slice(0, 200),
    });
    assert.equal(await keep(env, { ip: secret.ip4 }, body), true);
    const [s] = rows(env, 'crash_samples');
    const want = reportOf(body);
    for (const f of ['os', 'gfx', 'model', 'scene', 'reason']) assert.equal(s[f], want[f], f);
    assert.deepEqual([JSON.parse(s.frames), JSON.parse(s.log)], [want.frames, want.log]);
    assert.deepEqual([rows(env, 'crash_groups')[0].type, rows(env, 'crash_groups')[0].top], [want.type, want.frames[0]]);
    const all = JSON.stringify(['crash_groups', 'crash_hits', 'crash_samples', 'diag_ips', 'diag_days'].map((t) => rows(env, t)));
    for (const [what, bit] of Object.entries(secret)) assert.ok(!all.includes(bit), `${what} stored: ${bit}`);
  });

  test('a database error is 500 "server" with retry_h; the log names neither the report nor the address', async () => {
    const env = diagEnv();
    env.DIAG.db.exec('DROP TABLE crash_hits');
    const lines = [];
    const real = console.error;
    console.error = (...a) => lines.push(a.map(String).join(' '));
    let r;
    try {
      r = await send(env, report({ log: ['secret line'] }), { now: T, ip: '198.51.100.99' });
    } finally {
      console.error = real;
    }
    assert.deepEqual([r.status, r.body.err, r.body.retry_h], [500, 'server', RETRY_H]);
    assert.equal(lines.length, 1);
    assert.ok(!/secret line|198\.51/.test(lines[0]), lines[0]);
    assert.deepEqual(rows(env, 'crash_groups'), [], 'the batch is one transaction');
  });
});

describe('DIAG_RULES', () => {
  test('each key on its own: an integer in its range replaces the default, anything else keeps it; the log names the key, never the value', async () => {
    assert.deepEqual(rulesOf({}), RULES);
    const cases = [
      [undefined, {}], ['', {}], ['  ', {}], [null, {}],
      [rules({ ip_day: 3 }), { ip_day: 3 }],
      [rules({ ip_day: 0, day_max: 0, samples: 0, sample_gap_h: 0 }), { ip_day: 0, day_max: 0, samples: 0, sample_gap_h: 0 }],
      [rules({ ip_day: 1000, day_max: 100000, samples: 50, sample_gap_h: 720 }), { ip_day: 1000, day_max: 100000, samples: 50, sample_gap_h: 720 }],
      [rules({ ip_day: 1001, day_max: -1, samples: 2.5, sample_gap_h: '6' }), {}],
      [rules({ day_max: 7, other: 1 }), { day_max: 7 }],
    ];
    for (const [text, want] of cases) {
      forgetIsolate();
      assert.deepEqual(rulesOf({ DIAG_RULES: text }), { ...RULES, ...want }, String(text));
    }
    for (const text of ['x', '[3]', '7', 'null', '"a"', '{"ip_day":3']) {
      forgetIsolate();
      const said = await warnings(() => assert.deepEqual(rulesOf({ DIAG_RULES: text }), RULES, text));
      assert.deepEqual(said, ['wa-diag: DIAG_RULES is not a JSON object: the code defaults apply'], text);
    }
    forgetIsolate();
    const said = await warnings(() => rulesOf({ DIAG_RULES: rules({ ip_day: 4321, samples: 3 }) }));
    assert.deepEqual(said, ['wa-diag: DIAG_RULES.ip_day is not an integer from 0 to 1000: its default applies']);
    assert.ok(!said.join().includes('4321'));
    // read once per text
    const a = rulesOf({ DIAG_RULES: rules({ samples: 3 }) });
    assert.equal(rulesOf({ DIAG_RULES: rules({ samples: 3 }) }), a);
    assert.ok(Object.isFrozen(a));
  });
});

describe('README.txt and wrangler.toml', () => {
  const README = readFileSync(new URL('../README.txt', import.meta.url), 'utf8');

  test('DIAG_IP_KEY and DIAG_RULES are secrets: never a variable in wrangler.toml; the README\'s commands make keys the Worker takes', async () => {
    const toml = readFileSync(new URL('../wrangler.toml', import.meta.url), 'utf8');
    assert.doesNotMatch(toml, /^\s*(DIAG_IP_KEY|DIAG_RULES)\s*=/m);
    assert.doesNotMatch(toml, /^\s*\[vars\]/m);
    const deploy = /^ {7}node -e "(process\.stdout\.write\(require\('crypto'\)\.randomBytes\(32\)\.toString\('base64'\)\))" \| npx wrangler secret put DIAG_IP_KEY$/m.exec(README)?.[1];
    const local = /^ {2}node -e "(console\.log\('\\nDIAG_IP_KEY=' \+ require\('crypto'\)\.randomBytes\(32\)\.toString\('base64'\)\))" >> \.dev\.vars$/m.exec(README)?.[1];
    assert.ok(deploy && local, 'README has both commands');
    const run = (js) => execFileSync(process.execPath, ['-e', js], { encoding: 'utf8' });
    const piped = run(deploy);
    assert.match(piped, /^[A-Za-z0-9+/]{43}=$/, 'only the key on the pipe');
    const added = run(local);
    assert.match(added, /^\nDIAG_IP_KEY=[A-Za-z0-9+/]{43}=\n$/);
    for (const k of [piped, added.trim().replace(/^DIAG_IP_KEY=/, '')]) {
      forgetIsolate();
      assert.equal(await keep(diagEnv({ DIAG_IP_KEY: k })), true);
    }
  });

  test('the README\'s sample report is one the Worker keeps', async () => {
    const body = /--data '(\{.*\})'$/m.exec(README)?.[1];
    assert.ok(body, 'README has the sample');
    const r = await send(diagEnv(), body, { now: T });
    assert.deepEqual([r.status, r.body.kept], [200, true]);
  });

  test('every cap the README names is the code default (the newest code by its name in the code: it changes with every release)', () => {
    for (const [k, v] of Object.entries({ ...RULES, code_max: 'NEWEST' })) assert.match(README, new RegExp(`^ {4}${k} +${v} {2,}`, 'm'), k);
  });
});
