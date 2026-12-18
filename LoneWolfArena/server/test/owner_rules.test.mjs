// MONEY V3 owner rules, all off by default (src/settings.js, auth.js accountGate, accounts.js hello
// and adult, names.js): the direct path with strangers (features.direct_strangers, on by default as
// before), paid rooms only for new enough games (paid_min_version, B15), the 18+ statement before
// paid rooms, BUY and WITHDRAW (adult_only, B16), and the team's names refused at hello
// (reserved_names, B18). With every one of them off, the calls behave exactly as before.
import assert from 'node:assert/strict';
import { after, before, beforeEach, describe, test } from 'node:test';
import { checkSetting, defaults, verAtLeast } from '../src/settings.js';
import { RESERVED, fold, reservedIn } from '../src/names.js';
import { DAY } from '../src/config.js';
import { Player, T0, audit, challenge, clock, fakePay, get, hello, makeEnv, players, post, q, q1, send, setCfg, startWith } from './helpers.mjs';

before(() => clock.set(T0));
beforeEach(() => clock.set(T0));
after(() => clock.restore());

const status = async (env) => (await send(env, new Request('http://wa.test/v1/status'))).body;
const ROOM = { code: '111111', name: 'X', size: 1, fee: 10 };

describe('the settings', () => {
  test('all off by default: paid_min_version "", adult_only and reserved_names false; direct_strangers on', () => {
    const d = defaults({});
    assert.deepEqual([d.paid_min_version, d.adult_only, d.reserved_names, d.features.direct_strangers], ['', false, false, true]);
    for (const v of ['', '1.14', '1.14.1', '2.0.0.1']) assert.equal(checkSetting('paid_min_version', v).ok, true, v);
    for (const v of ['1', 'v1.14', '1.14.1-beta', '1.2.3.4.5', 32, null, true]) assert.equal(checkSetting('paid_min_version', v).ok, false, String(v));
    for (const k of ['adult_only', 'reserved_names']) {
      assert.equal(checkSetting(k, true).ok, true);
      assert.equal(checkSetting(k, 1).ok, false);
    }
  });

  test('/v1/status shows direct_strangers, paid_min_version and adult_only (the games act on them), never reserved_names', async () => {
    const env = makeEnv({}, { reserved_names: true, paid_min_version: '1.14.1' });
    const cfg = (await status(env)).cfg;
    assert.equal(cfg.features.direct_strangers, true);
    assert.equal(cfg.paid_min_version, '1.14.1');
    assert.equal(cfg.adult_only, false);
    assert.ok(!('reserved_names' in cfg));
    setCfg(env, 'features', { direct_strangers: false });
    assert.equal((await status(env)).cfg.features.direct_strangers, false);
  });

  test('verAtLeast: number by number, a missing number is 0, anything but a version name is older than every minimum', () => {
    assert.equal(verAtLeast('', ''), true);
    assert.equal(verAtLeast('anything', ''), true);
    for (const [v, min] of [['1.14.1', '1.14.1'], ['1.14.2', '1.14.1'], ['1.15', '1.14.1'], ['2.0', '1.14.1'], ['1.14', '1.14.0'], ['1.14.0', '1.14']]) {
      assert.equal(verAtLeast(v, min), true, `${v} >= ${min}`);
    }
    for (const [v, min] of [['1.14.0', '1.14.1'], ['1.13.9', '1.14'], ['1.9.9', '1.14.1'], ['32', '1.14.1'], ['', '1.14.1'], [null, '1.14'], ['1.14.1-x', '1.14']]) {
      assert.equal(verAtLeast(v, min), false, `${v} < ${min}`);
    }
  });
});

describe('the direct path with strangers', () => {
  test('switched off it closes no call: paid rooms, BUY and gifts answer as before', async () => {
    const env = makeEnv({}, { signup_bonus: 0, withdraw_min_bought: 0, features: { direct_strangers: false } });
    const [a, b] = await players(env, 2, 'DS');
    const tid = await challenge(env, a, [b], { fee: 10, size: 2 });
    assert.equal((await get(env, a, `/v1/t/${tid}`)).status, 200);
    audit(env);
  });
});

describe('paid rooms only for new enough games (paid_min_version)', () => {
  test('off (""): any version plays paid rooms, as before', async () => {
    const env = makeEnv();
    const [a, b] = await players(env, 2, 'V0');
    await hello(env, a, { ver: '28' });
    await challenge(env, a, [b], { fee: 10, size: 2 });
    audit(env);
  });

  test('on: create, join, invite and start refuse an older game (403 "update", the update link); leave, cancel, beat and result do not', async () => {
    const env = makeEnv({}, { signup_bonus: 0, withdraw_min_bought: 0, update_url: 'https://wa-dl.wolfarena.workers.dev/x' });
    const [a, b, c, d] = await players(env, 4, 'VM');
    const open = await challenge(env, a, [b], { fee: 10, size: 2 });
    const running = await challenge(env, c, [d], { fee: 10 });
    await startWith(env, c, running, [[c, 0], [d, 1]]);
    setCfg(env, 'paid_min_version', '1.14.1');
    const old = (r) => assert.deepEqual([r.status, r.body.err, r.body.what, r.body.update_url], [403, 'update', 'paid', 'https://wa-dl.wolfarena.workers.dev/x']);
    // (the helpers' hello says 1.11.1)
    old(await post(env, a, '/v1/t/create', ROOM));
    old(await post(env, d, `/v1/t/${open}/join`));
    old(await post(env, a, `/v1/t/${open}/invite`));
    old(await post(env, a, `/v1/t/${open}/start`, { roster: [{ id: a.id, team: 0 }, { id: b.id, team: 1 }] }));
    assert.equal((await post(env, c, `/v1/t/${running}/beat`)).status, 200);
    await post(env, c, `/v1/t/${running}/result`, { win_team: 1 });
    const end = await post(env, d, `/v1/t/${running}/result`, { win_team: 1 });
    assert.deepEqual([end.body.settled, end.body.outcome.winners], [true, [d.id]]);
    assert.equal((await post(env, b, `/v1/t/${open}/leave`)).status, 200);
    assert.equal((await post(env, a, `/v1/t/${open}/cancel`)).status, 200);
    assert.equal((await get(env, a, '/v1/me')).status, 200, 'everything else answers');
    // a hello from the new game: in
    assert.equal((await hello(env, a, { ver: '1.14.1' })).status, 200);
    assert.equal(q1(env, 'SELECT ver FROM accounts WHERE id = ?', a.id).ver, '1.14.1');
    assert.equal((await post(env, a, '/v1/t/create', ROOM)).status, 200);
    await hello(env, b, { ver: '1.15' });
    assert.equal((await post(env, b, '/v1/t/create', ROOM)).status, 200);
    audit(env);
  });

  test('a version code or no version is older than any minimum', async () => {
    const env = makeEnv({}, { signup_bonus: 0, withdraw_min_bought: 0, paid_min_version: '1.0' });
    const [a, b] = await players(env, 2, 'VC');
    await hello(env, a, { ver: '32' });
    assert.equal((await post(env, a, '/v1/t/create', ROOM)).body.err, 'update');
    await hello(env, b, { ver: '' });
    assert.equal((await post(env, b, '/v1/t/create', ROOM)).body.err, 'update');
  });
});

describe('18 or older before money (adult_only)', () => {
  test('off: nobody is asked, as before', async () => {
    const env = makeEnv({ TRANZUPI_KEY: 'k' });
    const [a, b] = await players(env, 2, 'A0');
    await challenge(env, a, [b], { fee: 10, size: 2 });
    assert.equal(q1(env, 'SELECT adult FROM accounts WHERE id = ?', a.id).adult, 0);
  });

  test('on: paid rooms, BUY and WITHDRAW refuse (403 "adult") until POST /v1/adult; gifts and reads do not ask', async () => {
    const env = makeEnv({ TRANZUPI_KEY: 'k' }, { signup_bonus: 0, withdraw_min_bought: 0, adult_only: true });
    const [a, b] = await players(env, 2, 'AD');
    const refused = (r, what) => assert.deepEqual([r.status, r.body.err, r.body.what], [403, 'adult', what]);
    refused(await post(env, a, '/v1/t/create', ROOM), 'paid');
    refused(await post(env, a, '/v1/buy', { pack: 'p10' }), 'buy');
    refused(await post(env, a, '/v1/withdraw', { upi: 'me@ybl', amount: 100 }), 'withdraw');
    assert.equal((await get(env, a, '/v1/me')).status, 200);
    assert.equal((await get(env, a, '/v1/lobby')).status, 200);
    assert.notEqual((await post(env, a, '/v1/gift', { to: b.id, amount: 5, op: 'op-0123456789abcdef' })).body.err, 'adult');
    for (const body of [{}, { adult: false }, { adult: 'yes' }, { adult: 1 }]) assert.equal((await post(env, a, '/v1/adult', body)).status, 400, JSON.stringify(body));
    const r = await post(env, a, '/v1/adult', { adult: true });
    assert.deepEqual([r.status, r.body.adult], [200, T0]);
    clock.set(T0 + 1000);
    assert.equal((await post(env, a, '/v1/adult', { adult: true })).body.adult, T0, 'the first statement stays');
    await post(env, b, '/v1/adult', { adult: true });
    const tid = await challenge(env, a, [b], { fee: 10, size: 2 });
    assert.equal((await get(env, a, `/v1/t/${tid}`)).status, 200);
    assert.notEqual((await post(env, a, '/v1/withdraw', { upi: 'me@ybl', amount: 100 })).body.err, 'adult');
    audit(env);
  });
});

describe('the team\'s names (reserved_names)', () => {
  test('the words and their look-alikes; a containment test', () => {
    assert.deepEqual([...RESERVED], ['admin', 'support', 'official', 'staff', 'owner', 'wolf arena']);
    for (const n of ['Admin', 'adm1n', 'ADMIN_01', '\u0410dmin', 'Supp0rt', '0ffic!al', 'st4ff', 'O W N E R', 'w0lf_arena', 'WOLFARENA', 'vvolf arena', 'adrnin', '\u00c1dm\u00edn', 'Wolf.Arena.Official']) {
      assert.notEqual(reservedIn(n), '', n);
    }
    for (const n of ['Rahul', 'Shadow', 'Wolfie', 'Arena King', 'Lone Wolf', 'Ownr', 'Sniper_07']) assert.equal(reservedIn(n), '', n);
    assert.equal(fold('Ádmín 01'), 'adminoi');
  });

  test('off: such a name is taken, as before', async () => {
    const env = makeEnv();
    const [a] = await players(env, 1, 'Admin');
    assert.match(q1(env, 'SELECT name FROM accounts WHERE id = ?', a.id).name, /^Admin/);
  });

  test('on: a new account with one is not made, an old account cannot take one (400 "name" {why}); other names pass', async () => {
    const env = makeEnv({}, { signup_bonus: 0, withdraw_min_bought: 0, reserved_names: true });
    const [a] = await players(env, 1, 'Fine');
    let r = await hello(env, a, { name: 'Support Team' });
    assert.deepEqual([r.status, r.body.err, r.body.why], [400, 'name', 'reserved']);
    assert.match(r.body.msg, /support/);
    assert.match(q1(env, 'SELECT name FROM accounts WHERE id = ?', a.id).name, /^Fine/, 'the name stays');
    assert.equal((await hello(env, a, { name: 'Rahul' })).status, 200);
    const x = new Player('W0lf Arena');
    r = await hello(env, x);
    assert.deepEqual([r.status, r.body.err], [400, 'name']);
    assert.equal(q1(env, 'SELECT COUNT(*) AS n FROM accounts WHERE id = ?', x.id).n, 0, 'no account made');
    assert.equal((await hello(env, x, { name: 'Lone Wolf' })).status, 200);
  });
});

describe('the daily spending limit (buy_day_max_inr, B19)', () => {
  // (create-order calls TranzUPI was asked for: a refused BUY makes none when its first read refuses)
  const made = (gw) => Object.keys(gw.amounts).length;

  test('off (0, the default): orders of any size, as before', async () => {
    assert.equal(defaults({}).buy_day_max_inr, 0);
    assert.equal(checkSetting('buy_day_max_inr', 100000).ok, true);
    for (const v of [-1, 100001, 1.5, '10', null]) assert.equal(checkSetting('buy_day_max_inr', v).ok, false, String(v));
    const gw = fakePay();
    try {
      const env = makeEnv({ TRANZUPI_KEY: 'k' });
      const [a] = await players(env, 1, 'Big');
      for (const pack of ['p500', 'p500', 'p100']) assert.equal((await post(env, a, '/v1/buy', { pack })).status, 200, pack);
      assert.equal(made(gw), 3);
    } finally {
      gw.restore();
    }
  });

  test('on: paid and open orders of the last 24 hours count; past the limit 429 "slow" {why: "spend"} and TranzUPI is not asked', async () => {
    const gw = fakePay();
    try {
      const env = makeEnv({ TRANZUPI_KEY: 'k' }, { signup_bonus: 0, withdraw_min_bought: 0, buy_day_max_inr: 60 });
      const [a, b] = await players(env, 2, 'Lim');
      const o1 = await post(env, a, '/v1/buy', { pack: 'p50' });
      assert.equal(o1.status, 200);
      gw.status[o1.body.oid] = 'SUCCESS';
      assert.equal((await get(env, a, `/v1/buy/${o1.body.oid}`)).body.state, 'paid');
      assert.equal((await post(env, a, '/v1/buy', { pack: 'p10' })).status, 200, 'Rs 60 in all: at the limit');
      const r = await post(env, a, '/v1/buy', { pack: 'p10' });
      assert.deepEqual([r.status, r.body.err, r.body.why, r.body.limit], [429, 'slow', 'spend', 60]);
      assert.match(r.body.msg, /Rs 60 a day/);
      assert.equal(made(gw), 2, 'no order made with TranzUPI for the refused call');
      assert.equal((await post(env, b, '/v1/buy', { pack: 'p50' })).status, 200, 'each player has his own limit');
      // an order closed unpaid counts no more; a day later the paid one counts no more either
      env.DB.db.prepare('UPDATE pay_orders SET closed_at = ? WHERE pid = ? AND state = ?').run(T0, a.id, 'pending');
      assert.equal((await post(env, a, '/v1/buy', { pack: 'p10' })).status, 200);
      assert.equal((await post(env, a, '/v1/buy', { pack: 'p10' })).body.why, 'spend');
      clock.add(DAY + 1000);
      assert.equal((await post(env, a, '/v1/buy', { pack: 'p50' })).status, 200);
      // turned off again: no limit
      setCfg(env, 'buy_day_max_inr', 0);
      assert.equal((await post(env, a, '/v1/buy', { pack: 'p500' })).status, 200);
    } finally {
      gw.restore();
    }
  });

  test('two orders at once cannot pass it together: the second is kept closed at once (429 "spend")', async (t) => {
    const gw = fakePay();
    const create = globalThis.fetch;
    const held = [];
    // both calls pass the first read, then TranzUPI makes both orders, then both are stored
    globalThis.fetch = (url, init) => {
      if (!String(url).endsWith('/api/create-order')) return create(url, init);
      return new Promise((go) => {
        held.push(go);
        if (held.length === 2) for (const f of held.splice(0)) f();
      }).then(() => create(url, init));
    };
    try {
      const env = makeEnv({ TRANZUPI_KEY: 'k' }, { signup_bonus: 0, withdraw_min_bought: 0, buy_day_max_inr: 10 });
      const [a] = await players(env, 1, 'Two');
      t.mock.method(console, 'warn', () => {});
      const out = await Promise.all([1, 2].map(() => post(env, a, '/v1/buy', { pack: 'p10' })));
      out.sort((x, y) => x.status - y.status);
      assert.deepEqual(out.map((o) => [o.status, o.body.err ?? 'ok', o.body.why ?? '']), [[200, 'ok', ''], [429, 'slow', 'spend']]);
      const rows = q(env, 'SELECT closed_at, created FROM pay_orders WHERE pid = ? ORDER BY rowid', a.id);
      assert.equal(rows.length, 2);
      assert.equal(rows.filter((o) => o.closed_at === o.created).length, 1, 'the refused one is kept closed (for the books)');
    } finally {
      gw.restore();
    }
  });
});
