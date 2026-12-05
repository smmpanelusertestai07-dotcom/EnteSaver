// The manifest (SERVER.txt DOWNLOAD SITE, THE MANIFEST): what makes a build servable, the notes it
// may show, and the switch from one build to the next and back (a rollback).
import assert from 'node:assert/strict';
import { describe, test } from 'node:test';
import { MONEY_RE, NOTES_MAX, NOTE_MAX, PART_BYTES, buildOf, manifest, partKey } from '../src/build.js';
import { BASE, TOKEN, dlEnv, get, makeBuild, publish } from './helpers.mjs';

const good = () => makeBuild().entry;

describe('buildOf: one build of a manifest', () => {
  test('a good entry comes back whole, its fields checked', () => {
    const e = good();
    assert.deepEqual(buildOf(e), { id: e.id, name: e.name, size: 2500, parts: 3, psize: 1000, sha256: e.sha256, version: '1.14.0', date: e.date, notes: e.notes });
  });

  test('anything needed to serve it missing or wrong: null', () => {
    const bad = [
      { id: undefined }, { id: 'ABCDEF012345' }, { id: '0123456789a' }, { id: '0123456789abc' }, { id: 12 },
      { name: 'Wolf.apk' }, { name: 'WolfArena-1.14.0.zip' }, { name: 'WolfArena/../m.apk' }, { name: 'WolfArena 1.apk' },
      { name: 'WolfArena".apk' }, { name: `WolfArena${'x'.repeat(65)}.apk` }, { name: undefined },
      { size: 0 }, { size: -1 }, { size: 2500.5 }, { size: '2500' }, { size: undefined },
      { psize: 0 }, { psize: 25 * 1024 * 1024 + 1 }, { psize: '1000' },
      { parts: 2 }, { parts: 4 }, { parts: '3' },
      { sha256: undefined }, { sha256: 'A'.repeat(64) }, { sha256: 'a'.repeat(63) },
    ];
    for (const o of bad) assert.equal(buildOf({ ...good(), ...o }), null, JSON.stringify(o));
    for (const o of [null, undefined, 'm', 7, []]) assert.equal(buildOf(o), null, String(o));
    const big = { ...good(), size: 1000 * 1000, psize: 1000, parts: 1000 };
    assert.equal(buildOf(big), null, 'at most 999 parts');
  });

  test('no psize: the parts of the first pack.sh (20 MiB); the version from the name when it has none', () => {
    const e = good();
    delete e.psize;
    assert.equal(buildOf(e), null, '3 parts of 20 MiB do not make 2500 bytes');
    const old = { ...e, size: PART_BYTES * 2 + 1, parts: 3, name: 'WolfArena-1.13.0-trial.apk' };
    delete old.version;
    delete old.date;
    delete old.notes;
    assert.deepEqual(buildOf(old), { ...old, psize: PART_BYTES, version: '1.13.0', date: 0, notes: [] });
    assert.equal(buildOf({ ...good(), version: 'beta', name: 'WolfArena.apk' }).version, '');
    assert.equal(buildOf({ ...good(), version: '1.15.0-rc.1' }).version, '1.15.0-rc.1');
    assert.equal(buildOf({ ...good(), version: '<b>1</b>' }).version, '1.14.0', 'a bad version: the one in the name');
    assert.equal(buildOf({ ...good(), date: -5 }).date, 0);
    assert.equal(buildOf({ ...good(), date: '2026-12-05' }).date, 0);
  });

  test('a money word in the version: the version of the name; in the name (the page shows it and links to it): no build', () => {
    for (const version of ['1.14.0-cash', '1.14.0-paid', '1.14.0-coins.2', '1.14.0-Rs10']) {
      assert.equal(buildOf({ ...good(), version }).version, '1.14.0', version);
    }
    for (const name of ['WolfArena-1.14.0-cash.apk', 'WolfArena-1.14.0-prize.apk', 'WolfArena_paid.apk', 'WolfArenaCoins.apk', 'WolfArena-Rs10.apk']) {
      assert.equal(buildOf({ ...good(), name }), null, name);
    }
    for (const name of ['WolfArena-1.14.0.apk', 'WolfArena-1.13.0-trial.apk', 'WolfArena-1.15.0-rc.1.apk', 'WolfArena.apk']) {
      assert.equal(buildOf({ ...good(), name })?.name, name, name);
    }
  });

  test('the notes: trimmed, at most 8 lines of at most 140 characters, never a word about money', () => {
    const notes = [
      '  New   arena:\tCARGO  CAGE ', 7, null, '', '   ', 'x'.repeat(NOTE_MAX + 1), 'x'.repeat(NOTE_MAX),
      'Win COINS in every match', 'Rs 10 bonus', 'Faster withdrawals', 'Earn more', 'Prize pool up', 'Get ₹50', 'UPI fixed',
      'Smoother aim', 'A new outfit', 'Learn the map', 'Display fixes', 'Line 9', 'Line 10', 'Line 11',
    ];
    const got = buildOf({ ...good(), notes }).notes;
    assert.deepEqual(got, ['New arena: CARGO CAGE', 'x'.repeat(NOTE_MAX), 'Smoother aim', 'A new outfit', 'Learn the map', 'Display fixes', 'Line 9', 'Line 10']);
    assert.equal(got.length, NOTES_MAX);
    assert.deepEqual(buildOf({ ...good(), notes: 'one line' }).notes, []);
    for (const w of ['coins', 'Diamonds', 'prize', 'cash', 'money', 'rupees', 'Rs', 'INR', 'withdraw', 'withdrawal', 'earning', 'paid', 'pay',
      'wallet', 'bet', 'jackpot', 'reward', 'bonus', 'gift', 'deposit', 'recharge', 'real money', 'real-money', '$', '€',
      // the game's own words for its paid parts, and buying, betting and cash
      'WINNING', 'winnings', 'balance', 'fee', 'fees', 'entry', 'entries', 'refund', 'Refunded', 'refunds', 'pool', 'pot', 'pots',
      'buy', 'buying', 'bought', 'purchase', 'purchases', 'price', 'pricing', 'shop', 'store', 'top-up', 'topup', 'cashback', 'cash-out',
      'tournament', 'tournaments', 'wager', 'stake', 'staking', 'gambling', 'escrow', 'bank', 'sale', 'discount', 'cheaper', 'gems',
      'paying', 'pays', 'payer', 'profit', 'casino', 'lottery', 'dollars', 'currency', 'Rs10', 'INR 50', '100rs', 'Rs. 5']) {
      assert.match(`a ${w} b`, MONEY_RE, w);
    }
    for (const w of ['learn', 'yearning', 'unpaid', 'display', 'shift', 'rsvp', 'alphabets', 'cashews', 'payload',
      'restore', 'hotspot', 'Play Store', 'stored', 'workshop', 'coffee', 'potion', 'spots', 'spool', 'entryway', 'better', '4 rounds',
      'win', 'wins', 'winner', 'free', 'credits', 'spent', '1.14.0', '1.15.0-rc.1']) {
      assert.doesNotMatch(`a ${w} b`, MONEY_RE, w);
    }
  });
});

describe('manifest(): the key "m"', () => {
  test('nothing there, not JSON, or no servable current build: null', async () => {
    const env = dlEnv();
    assert.equal(await manifest(env), null);
    for (const v of ['{', 'null', '[]', '"m"', '{}', JSON.stringify({ ...good(), sha256: '' })]) {
      await env.KV.put('m', v);
      assert.equal(await manifest(env), null, v);
    }
  });

  test('the previous build comes along when it is usable, and is null when not', async () => {
    const env = dlEnv();
    const a = good();
    const b = { ...makeBuild({ version: '1.13.0' }).entry };
    await env.KV.put('m', JSON.stringify({ ...a, prev: b }));
    assert.deepEqual(await manifest(env), { cur: buildOf(a), prev: buildOf(b) });
    await env.KV.put('m', JSON.stringify({ ...a, prev: { ...b, id: 'x' } }));
    assert.deepEqual(await manifest(env), { cur: buildOf(a), prev: null });
    await env.KV.put('m', JSON.stringify(a));
    assert.deepEqual(await manifest(env), { cur: buildOf(a), prev: null });
  });

  test('a KV error is not taken for "nothing published"', async () => {
    const env = dlEnv();
    env.KV.fail = new Error('down');
    await assert.rejects(manifest(env), /down/);
  });

  test('partKey: "<id>:000", three digits', () => {
    assert.equal(partKey({ id: 'abcdef012345' }, 0), 'abcdef012345:000');
    assert.equal(partKey({ id: 'abcdef012345' }, 17), 'abcdef012345:017');
    assert.equal(partKey({ id: 'abcdef012345' }, 998), 'abcdef012345:998');
  });
});

describe('the switch to a new build, and back', () => {
  test("a new manifest: the page and the file move to the new build at once; the old name leads to the new build's file", async () => {
    const env = dlEnv();
    const v13 = await publish(env, makeBuild({ version: '1.13.0', notes: ['The first build'] }));
    let page = await get(env, BASE);
    assert.match(page.text, /VERSION 1\.13\.0/);
    assert.match(page.text, /href="WolfArena-1\.13\.0\.apk"/);
    assert.deepEqual((await get(env, BASE + v13.entry.name)).body, v13.bytes);

    const v14 = await publish(env, makeBuild({ version: '1.14.0', size: 3100, notes: ['A new build'] }), { prev: v13 });
    page = await get(env, BASE);
    assert.match(page.text, /VERSION 1\.14\.0/);
    assert.match(page.text, /href="WolfArena-1\.14\.0\.apk"/);
    assert.doesNotMatch(page.text, /1\.13\.0/, 'the page shows only the current build');
    assert.match(page.text, /A new build/);
    assert.deepEqual((await get(env, BASE + v14.entry.name)).body, v14.bytes);
    const old = await get(env, BASE + v13.entry.name);
    assert.equal(old.status, 302);
    assert.equal(old.headers.get('location'), `/${TOKEN}/WolfArena-1.14.0.apk`);
    assert.equal((await get(env, BASE + v13.entry.name, { headers: { range: 'bytes=100-' } })).status, 404, 'a resume of the old build is not spliced onto the new one');
    const m = await manifest(env);
    assert.equal(m.cur.version, '1.14.0');
    assert.equal(m.prev.version, '1.13.0');
  });

  test('a rollback (pack.sh --rollback: the two swapped) serves the previous build again from the parts it kept', async () => {
    const env = dlEnv();
    const v13 = await publish(env, makeBuild({ version: '1.13.0' }));
    const v14 = await publish(env, makeBuild({ version: '1.14.0' }), { prev: v13 });
    await env.KV.put('m', JSON.stringify({ ...v13.entry, prev: v14.entry }));
    const page = await get(env, BASE);
    assert.match(page.text, /VERSION 1\.13\.0/);
    assert.deepEqual((await get(env, BASE + v13.entry.name)).body, v13.bytes);
    assert.equal((await get(env, BASE + v14.entry.name)).status, 302);
    const r = await get(env, BASE + v13.entry.name, { headers: { range: 'bytes=990-1009' } });
    assert.deepEqual(r.body, v13.bytes.subarray(990, 1010));
  });
});
