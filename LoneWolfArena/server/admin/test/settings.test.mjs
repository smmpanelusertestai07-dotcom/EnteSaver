// SETTINGS (SERVER.txt ADMIN PANEL and RUNTIME SETTINGS): every runtime setting shown with its value
// in force and its default, changed only through the server's own check (settings.js checkSetting),
// stored as the checked value, written with an audit row (before -> after), reset to the default;
// and wa-api obeys a change within its 30 s cache, with no deploy and no game update.
import assert from 'node:assert/strict';
import { after, before, describe, test } from 'node:test';
import { SETTINGS_TTL } from '../../src/config.js';
import { HIDDEN, SETTING_KEYS, defaults, settings } from '../../src/settings.js';
import { MIN, Player, SEC, T0, challenge, clock, give, hello, makeKeys, players, post, q, q1, send, setCfg } from '../../test/helpers.mjs';
import { adminEnv, loggedIn, logRows, newOp } from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(16);
});
after(() => clock.restore());

const set = (b, key, value, o = {}) => b.post('settings', { key, value, reason: o.reason, op: o.op ?? newOp() });
const status = async (env) => (await send(env, new Request('http://wa.test/v1/status'))).body.cfg;

describe('the page', () => {
  test('every setting with the value in force, its default, and whether a row is stored (a bad row shows as bad)', async () => {
    clock.set(T0);
    const env = adminEnv({ TEST_MODE: 'false' }, {});
    setCfg(env, 'fees', 'RAW:not json');
    setCfg(env, 'notice', 'Hello');
    setCfg(env, 'packs', [{ id: 'c100', coins: 100, inr: '100.00' }]); // (saved before the old games' ids were refused)
    const b = await loggedIn(env);
    const r = await b.get('settings');
    assert.equal(r.status, 200);
    assert.deepEqual(r.body.list.map((x) => x.key), [...SETTING_KEYS]);
    const by = Object.fromEntries(r.body.list.map((x) => [x.key, x]));
    const def = defaults(env);
    assert.deepEqual(by.fees, { key: 'fees', value: def.fees, def: def.fees, stored: true, bad: true, at: 0, by: 'test' });
    assert.deepEqual(by.notice, { key: 'notice', value: 'Hello', def: '', stored: true, bad: false, at: 0, by: 'test' });
    assert.deepEqual(by.packs, { key: 'packs', value: def.packs, def: def.packs, stored: true, bad: true, at: 0, by: 'test' });
    assert.deepEqual(by.max_accounts, { key: 'max_accounts', value: 100, def: 100, stored: false, bad: false, at: 0, by: '' });
    assert.deepEqual(by.withdraw_amounts.value, [100]);
    assert.deepEqual(by.features.value, { buy: true, paid: true, withdraw: true, gift: true, direct_strangers: true });
    assert.deepEqual(by.withdraw_min_bought, { key: 'withdraw_min_bought', value: 10, def: 10, stored: false, bad: false, at: 0, by: '' });
    assert.deepEqual(by.gift_hold_h, { key: 'gift_hold_h', value: 0, def: 0, stored: false, bad: false, at: 0, by: '' }, 'the gift rules show too');
  });
});

describe('a change', () => {
  test('each key: the checked value is stored and answered, the audit row says before and after', async () => {
    clock.set(T0);
    const env = adminEnv({ TEST_MODE: 'false' }, {});
    const b = await loggedIn(env);
    const good = [
      ['fees', [50, 5, 10], [5, 10, 50]],
      ['packs', [{ id: 'p10', coins: 10, inr: 10 }, { id: 'p55', coins: 55, inr: '55.5' }], [{ id: 'p10', coins: 10, inr: '10.00' }, { id: 'p55', coins: 55, inr: '55.50' }]],
      ['withdraw_amounts', [200, 100], [100, 200]],
      ['features', { buy: false }, { buy: false, paid: true, withdraw: true, gift: true, direct_strangers: true }],
      ['notice', '  Diwali cup at 8 PM  ', 'Diwali cup at 8 PM'],
      ['maintenance', 'Back at 10 PM', 'Back at 10 PM'],
      ['min_version_code', 31, 31],
      ['update_url', 'https://wa-dl.wolfarena.workers.dev/abc123/', 'https://wa-dl.wolfarena.workers.dev/abc123/'],
      ['chat_keep_h', 48, 48],
      ['max_accounts', 150, 150],
      ['signup_bonus', 0, 0],
      ['gift_amounts', [2, 1], [1, 2]],
      ['gift_daily_max', 100, 100],
      ['withdraw_min_bought', 50, 50],
      ['gift_hold_h', 2, 2],
      ['gift_min_age_d', 1, 1],
      ['gift_restore_wait_h', 3, 3],
      ['gift_receive_max', 15, 15],
      ['withdraw_restore_wait_h', 6, 6],
      ['paid_restore_wait_h', 6, 6],
      ['recovery_keyed', true, true],
      ['room_pass', true, true],
      ['match_open', false, false],
      ['bay_open', true, true],
      ['match_friends_only', true, true],
      ['paid_same_app', true, true],
      ['match_integrity_refuse', true, true],
      ['relay_exact_subs', true, true],
      ['relay_replay_check', true, true],
      ['relay_signed_door', true, true],
      ['paid_min_version', '1.14.1', '1.14.1'],
      ['adult_only', true, true],
      ['reserved_names', true, true],
      ['buy_day_max_inr', 500, 500],
      ['notes', true, true],
      ['support', true, true],
      ['cups', true, true],
      ['cups_paid', true, true],
      ['cups_teams', true, true],
      ['cup_house', 0, 0],
      ['calendar', true, true],
      ['calendar_skip', '2027-01-01 2026-12-31', '2026-12-31, 2027-01-01'],
      ['net_stats', true, true],
      ['paid_rtt_cap_ms', 150, 150],
      ['match_host', 'node', 'node'],
      ['paid_sizes', [4, 1], [1, 4]],
      ['paid_rooms_day_max', 60, 60],
    ];
    assert.deepEqual(good.map((x) => x[0]).sort(), [...SETTING_KEYS].sort(), 'every key');
    for (const [key, value, want] of good) {
      clock.add(SEC);
      const r = await set(b, key, value, { reason: `set ${key}` });
      assert.deepEqual(r.body, { ok: true, again: false, value: want }, key);
      assert.deepEqual(q1(env, 'SELECT v, at, by FROM config WHERE k = ?', key), { v: JSON.stringify(want), at: Date.now(), by: 'owner' }, key);
    }
    const logs = logRows(env, 'setting');
    assert.equal(logs.length, good.length);
    assert.deepEqual([logs[0].target, logs[0].reason, logs[0].detail], ['fees', 'set fees', { before: [5, 10, 20, 30, 40, 50], after: [5, 10, 50] }]);
    assert.deepEqual(logs[3].detail, { before: { buy: true, paid: true, withdraw: true, gift: true, direct_strangers: true }, after: { buy: false, paid: true, withdraw: true, gift: true, direct_strangers: true } });
    const cfg = await status(env);
    const used = await settings(env, Date.now());
    for (const [key, , want] of good) {
      assert.deepEqual(used[key], want, `wa-api uses ${key}`);
      if (HIDDEN.includes(key)) assert.ok(!(key in cfg), `wa-api's /v1/status does not list ${key}`);
      else assert.deepEqual(cfg[key], want, `wa-api's /v1/status shows ${key}`);
    }
    for (const key of HIDDEN) assert.deepEqual(used[key], good.find((x) => x[0] === key)[2], `wa-api applies ${key}`);
    // the same op again: answered, nothing written twice
    const op = newOp();
    await set(b, 'notice', 'once', { op });
    assert.deepEqual((await set(b, 'notice', 'once', { op })).body, { ok: true, again: true, value: 'once' });
    assert.equal(logRows(env, 'setting').filter((x) => x.detail.after === 'once').length, 1);
  });

  test('a value the server does not take is refused with what is allowed, and nothing changes', async () => {
    clock.set(T0);
    const env = adminEnv({ TEST_MODE: 'false' }, {});
    const b = await loggedIn(env);
    const refused = [
      ['fees', []], ['fees', [0]], ['fees', [5, 5]], ['fees', [1, 2, 3, 4, 5, 6, 7, 8, 9]], ['fees', '5,10'], ['fees', [100001]],
      ['packs', []], ['packs', [{ id: 'C10', coins: 10, inr: '1.00' }]], ['packs', [{ id: 'x10', coins: 10, inr: '0.50' }]],
      // the old games' pack ids, at any price (an old phone's button would sell them as set here)
      ['packs', [{ id: 'c10', coins: 10, inr: 10 }]], ['packs', [{ id: 'c100', coins: 100, inr: '100.00' }]],
      ['packs', [{ id: 'p10', coins: 10, inr: 10 }, { id: 'c500', coins: 500, inr: 500 }]], ['packs', [{ id: 'c1000', coins: 1000, inr: '100.00' }]],
      ['packs', [{ id: 'a', coins: 1, inr: 1 }, { id: 'a', coins: 2, inr: 2 }]], ['packs', [{ id: 'a', coins: 0, inr: 1 }]],
      ['features', { buy: 'no' }], ['features', [true]], ['features', null],
      ['notice', 'two\nlines'], ['notice', 'x'.repeat(121)], ['notice', 5], ['maintenance', ['x']],
      ['min_version_code', -1], ['min_version_code', 1.5], ['min_version_code', '31'],
      ['update_url', 'http://example.com/x'], ['update_url', 'javascript:alert(1)'], ['update_url', 'https://user:pw@example.com/'], ['update_url', 'https://x/"<>'],
      ['update_url', 'https://example.com/wolf.apk'], ['update_url', 'https://wa-dl.wolfarena.workers.dev:8443/x'],
      ['match_host', ''], ['match_host', 'NODE'], ['match_host', true],
      ['withdraw_restore_wait_h', -1], ['withdraw_restore_wait_h', 721], ['withdraw_restore_wait_h', '6'],
      ['recovery_keyed', 1], ['recovery_keyed', 'true'], ['room_pass', null], ['match_friends_only', 1], ['match_friends_only', 'on'], ['paid_same_app', 1], ['paid_same_app', 'yes'], ['match_integrity_refuse', 1], ['match_integrity_refuse', 'on'], ['relay_exact_subs', 1], ['relay_replay_check', 'yes'], ['relay_signed_door', 1], ['relay_signed_door', 'on'],
      ['net_stats', 1], ['paid_rtt_cap_ms', -1], ['paid_rtt_cap_ms', 1001], ['paid_rtt_cap_ms', 150.5], ['paid_rtt_cap_ms', '150'],
      ['paid_sizes', []], ['paid_sizes', [3]], ['paid_sizes', [1, 1]], ['paid_sizes', 1], ['paid_sizes', ['1']], ['paid_rooms_day_max', -1], ['paid_rooms_day_max', 1001], ['paid_rooms_day_max', '60'],
      ['chat_keep_h', 0], ['chat_keep_h', 169], ['max_accounts', -1], ['signup_bonus', 10001], ['gift_daily_max', 0], ['withdraw_amounts', [0]],
      ['withdraw_min_bought', -1], ['withdraw_min_bought', 100001], ['withdraw_min_bought', 1.5], ['withdraw_min_bought', '10'], ['withdraw_min_bought', null],
      ['gift_hold_h', -1], ['gift_hold_h', 721], ['gift_min_age_d', 366], ['gift_restore_wait_h', 1.5], ['gift_receive_max', '3'], ['gift_receive_max', 100001],
    ];
    for (const [key, value] of refused) {
      const r = await set(b, key, value);
      assert.deepEqual([r.status, r.body.err, r.body.field], [400, 'bad', 'value'], `${key} ${JSON.stringify(value)}`);
      assert.ok(r.body.msg.startsWith(`${key}: `), r.body.msg);
    }
    assert.deepEqual((await set(b, 'fees', [0])).body.msg, 'fees: 1 to 8 different whole numbers from 1 to 100000');
    assert.deepEqual((await set(b, 'update_url', 'https://example.com/wolf.apk')).body.msg, 'update_url: The update link must be on the download site.');
    assert.deepEqual(
      (await set(b, 'packs', [{ id: 'c100', coins: 100, inr: 100 }])).body.msg,
      'packs: c10, c100, c500 and c1000 are the packs of 1.12.0 and 1.13.0 (shown there at 10 coins a rupee): use another id',
    );
    for (const key of ['nope', 'FEES', '__proto__', 'constructor', 7]) {
      const r = await set(b, key, 1);
      assert.deepEqual([r.status, r.body.field], [400, 'key'], String(key));
    }
    assert.deepEqual(q(env, 'SELECT k FROM config'), []);
    assert.equal(logRows(env, 'setting').length, 0);
  });

  test('COIN PACKS: a pack that sells a coin for less than Rs 1 is refused with what it would do, and nothing is saved; Rs 1 or more a coin is taken', async () => {
    clock.set(T0);
    const env = adminEnv({ TEST_MODE: 'false' }, {});
    const b = await loggedIn(env);
    const right = { id: 'p10', coins: 10, inr: '10.00' };
    for (const [pack, said] of [
      [{ id: 'big', coins: 110, inr: 100 }, 'big sells 110 coins for ₹100.00'],
      [{ id: 'x', coins: 100, inr: '99.99' }, 'x sells 100 coins for ₹99.99'],
      [{ id: 'y', coins: 2, inr: '1.50' }, 'y sells 2 coins for ₹1.50'],
    ]) {
      for (const list of [[pack], [right, pack]]) {
        const r = await set(b, 'packs', list);
        assert.deepEqual([r.status, r.body.err, r.body.field], [400, 'bad', 'value'], pack.id);
        assert.equal(r.body.msg, `packs: a coin must cost ₹1 or more, and ${said}. With such a pack every phone turns WITHDRAW off.`);
      }
    }
    assert.deepEqual(q(env, 'SELECT k FROM config'), []);
    assert.equal(logRows(env, 'setting').length, 0);
    const list = [right, { id: 'dear', coins: 100, inr: '100.01' }, { id: 'one', coins: 1, inr: '1.00' }];
    assert.deepEqual((await set(b, 'packs', list)).body, { ok: true, again: false, value: list });
  });

  test('COIN PACKS: a list saved before that rule stays in force, HOME says so, and any list can take its place', async () => {
    clock.set(T0);
    const env = adminEnv({ TEST_MODE: 'false' }, {});
    const old = [{ id: 'big', coins: 110, inr: '100.00' }];
    const b = await loggedIn(env);
    assert.equal((await b.get('home')).body.packs_cheap, false, 'the packs the code sells');
    setCfg(env, 'packs', old);
    clock.add(SETTINGS_TTL);
    assert.deepEqual((await status(env)).packs, old, 'no phone hears of other packs because of the rule');
    assert.equal((await b.get('home')).body.packs_cheap, true);
    const now = [{ id: 'p100', coins: 100, inr: '100.00' }];
    assert.equal((await set(b, 'packs', now)).status, 200);
    assert.equal((await b.get('home')).body.packs_cheap, false);
  });

  test('a change made on an older page is refused: 409 "changed" with the value in force, nothing written; the same press again still answers again', async () => {
    clock.set(T0);
    const env = adminEnv({ TEST_MODE: 'false' }, {});
    const b = await loggedIn(env);
    const all = { buy: true, paid: true, withdraw: true, gift: true, direct_strangers: true };
    const shown = (await b.get('settings')).body.list.find((x) => x.key === 'features').value;
    const save = (value, was, op = newOp()) => b.post('settings', { key: 'features', value, was, op });
    const op = newOp();
    assert.equal((await save({ ...all, withdraw: false }, shown, op)).status, 200, 'the value the page showed is in force');
    const rows = () => [q(env, 'SELECT * FROM config'), q1(env, 'SELECT COUNT(*) AS n FROM admin_log').n];
    const had = rows();
    const late = await save({ ...all, gift: false }, shown);
    assert.deepEqual([late.status, late.body.err, late.body.value], [409, 'changed', { ...all, withdraw: false }]);
    assert.match(late.body.msg, /^NOT saved: this setting was changed since this page was loaded\./);
    const reset = await b.post('settings/reset', { key: 'features', was: shown, op: newOp() });
    assert.deepEqual([reset.status, reset.body.err], [409, 'changed']);
    assert.deepEqual(rows(), had, 'nothing written');
    assert.deepEqual((await save({ ...all, withdraw: false }, shown, op)).body, { ok: true, again: true, value: { ...all, withdraw: false } });
    // one that comes in between the look at the old value and the save
    const real = env.DB.batch.bind(env.DB);
    env.DB.batch = async (list) => {
      env.DB.batch = real;
      setCfg(env, 'features', { ...all, withdraw: false, buy: false });
      return real(list);
    };
    const crossed = await save({ ...all, withdraw: false, gift: false }, { ...all, withdraw: false });
    assert.deepEqual([crossed.status, crossed.body.err, crossed.body.value], [409, 'changed', { ...all, withdraw: false, buy: false }]);
    // with the value in force it goes on
    const now = await b.post('settings/reset', { key: 'features', was: { ...all, withdraw: false, buy: false }, op: newOp() });
    assert.deepEqual([now.status, now.body.value], [200, all]);
  });

  test('RESET puts the default back (the row goes) with an audit row', async () => {
    clock.set(T0);
    const env = adminEnv({ TEST_MODE: 'false' }, {});
    const b = await loggedIn(env);
    await set(b, 'max_accounts', 300);
    const r = await b.post('settings/reset', { key: 'max_accounts', op: newOp() });
    assert.deepEqual(r.body, { ok: true, again: false, value: 100 });
    assert.equal(q1(env, 'SELECT k FROM config WHERE k = ?', 'max_accounts'), null);
    assert.deepEqual(logRows(env, 'setting_reset').map((x) => [x.target, x.detail]), [['max_accounts', { before: 300, after: 100 }]]);
    assert.equal((await status(env)).max_accounts, 100);
    assert.equal((await b.post('settings/reset', { key: 'nope', op: newOp() })).status, 400);
  });

  test('INBOX MESSAGES (notes) is off by default and turns on only once migration 0018 is applied', async () => {
    clock.set(T0);
    const env = adminEnv({ TEST_MODE: 'false' }, {});
    const b = await loggedIn(env);
    assert.equal(defaults(env).notes, false);
    assert.equal((await settings(env, Date.now())).notes, false);
    assert.equal((await status(env)).notes, false, 'shown in /v1/status');
    env.DB.db.exec('DROP TABLE note_casts');
    const r = await set(b, 'notes', true);
    assert.equal(r.status, 409);
    assert.equal(r.body.err, 'notes_table');
    assert.match(r.body.msg, /migration 0018/);
    assert.equal(q1(env, "SELECT k FROM config WHERE k = 'notes'"), null, 'nothing stored');
    assert.deepEqual(logRows(env, 'setting').filter((x) => x.target === 'notes'), [], 'no audit row');
    assert.deepEqual((await set(b, 'notes', false)).body, { ok: true, again: false, value: false }, 'off is always taken');
    env.DB.db.exec("CREATE TABLE note_casts (id INTEGER PRIMARY KEY)");
    assert.deepEqual((await set(b, 'notes', true)).body, { ok: true, again: false, value: true });
    assert.equal((await settings(env, Date.now())).notes, true);
  });
});

test('SUPPORT is off by default and turns on only once migration 0022 is applied', async () => {
  clock.set(T0);
  const env = adminEnv({ TEST_MODE: 'false' }, {});
  const b = await loggedIn(env);
  assert.equal(defaults(env).support, false);
  assert.equal((await status(env)).support, false, 'shown in /v1/status');
  env.DB.db.exec('ALTER TABLE support_days RENAME TO not_yet');
  const r = await set(b, 'support', true);
  assert.deepEqual([r.status, r.body.err], [409, 'support_table']);
  assert.match(r.body.msg, /migration 0022/);
  assert.equal(q1(env, "SELECT k FROM config WHERE k = 'support'"), null, 'nothing stored');
  assert.deepEqual(logRows(env, 'setting').filter((x) => x.target === 'support'), [], 'no audit row');
  assert.deepEqual((await set(b, 'support', false)).body, { ok: true, again: false, value: false }, 'off is always taken');
  env.DB.db.exec('ALTER TABLE not_yet RENAME TO support_days');
  assert.deepEqual((await set(b, 'support', true)).body, { ok: true, again: false, value: true });
  assert.equal((await settings(env, Date.now())).support, true);
});

test('CUPS is off by default and turns on only once migrations 0026 to 0028 are applied', async () => {
  clock.set(T0);
  const env = adminEnv({ TEST_MODE: 'false' }, {});
  const b = await loggedIn(env);
  assert.deepEqual([defaults(env).cups, defaults(env).cups_paid, defaults(env).cups_teams, defaults(env).cup_house], [false, false, false, 10]);
  assert.equal((await status(env)).cups, false, 'shown in /v1/status');
  env.DB.db.exec('ALTER TABLE cup_book RENAME TO not_yet');
  const r = await set(b, 'cups', true);
  assert.deepEqual([r.status, r.body.err], [409, 'cups_table']);
  assert.match(r.body.msg, /migration 0026/);
  assert.equal(q1(env, "SELECT k FROM config WHERE k = 'cups'"), null, 'nothing stored');
  assert.deepEqual((await set(b, 'cups', false)).body, { ok: true, again: false, value: false }, 'off is always taken');
  env.DB.db.exec('ALTER TABLE not_yet RENAME TO cup_book');
  assert.deepEqual((await set(b, 'cups', true)).body, { ok: true, again: false, value: true });
  assert.equal((await settings(env, Date.now())).cups, true);
  assert.equal((await set(b, 'cup_house', 31)).status, 400, 'never more than 30');
});

describe('wa-api obeys', () => {
  test('a change reaches wa-api within its 30 s cache, with no deploy: maintenance, a switch, the fees, the limit, the welcome bonus, the withdrawal amounts and the purchase a withdrawal needs', async () => {
    clock.set(T0);
    const env = adminEnv({ TEST_MODE: 'false' }, {});
    // the panel is another Worker (its own isolate, its own settings cache) on the same database
    const panel = { ...env, DB: { prepare: (s) => env.DB.prepare(s), batch: (l) => env.DB.batch(l), db: env.DB.db } };
    const [a, c] = await players(env, 2, 'S');
    give(env, a, 100, 300);
    const b = await loggedIn(panel);
    assert.equal((await status(env)).maintenance, '', 'wa-api has read (and keeps) the settings');
    await set(b, 'maintenance', 'Upgrade, back at 10 PM');
    assert.equal((await status(env)).maintenance, '', 'not yet: within its 30 s');
    clock.add(SETTINGS_TTL);
    assert.equal((await status(env)).maintenance, 'Upgrade, back at 10 PM');
    for (const [path, body] of [['/v1/withdraw', { upi: 'aa@ybl', amount: 100 }], ['/v1/gift', { to: c.id, amount: 5, op: 'gift_op_0123456789ab' }], ['/v1/buy', { pack: 'p10' }]]) {
      const r = await post(env, a, path, body);
      assert.deepEqual([r.status, r.body.err, r.body.msg], [503, 'maintenance', 'Upgrade, back at 10 PM'], path);
    }
    await b.post('settings/reset', { key: 'maintenance', op: newOp() });
    await set(b, 'features', { gift: false });
    await set(b, 'fees', [7, 14]);
    await set(b, 'withdraw_amounts', [50]);
    clock.add(SETTINGS_TTL);
    assert.deepEqual((await post(env, a, '/v1/gift', { to: c.id, amount: 5, op: 'gift_op_0123456789cd' })).body.err, 'off');
    assert.deepEqual((await status(env)).fees, [7, 14]);
    const fee10 = await post(env, a, '/v1/t/create', { code: '123456', name: 'R', size: 1, fee: 10, rules: '', public: true, pw: false });
    assert.deepEqual([fee10.status, fee10.body.err], [400, 'bad'], 'a fee no longer offered');
    assert.ok(await challenge(env, a, [], { fee: 7 }));
    // the owner's withdraw rule: by default coins bought for Rs 10 first (a never bought any)
    const unbought = await post(env, a, '/v1/withdraw', { upi: 'aa@ybl', amount: 50 });
    assert.deepEqual([unbought.status, unbought.body.err, unbought.body.need, unbought.body.bought], [402, 'buy', 10, 0]);
    await set(b, 'withdraw_min_bought', 0);
    assert.equal((await status(env)).withdraw_min_bought, 10, 'not yet: within its 30 s');
    clock.add(SETTINGS_TTL);
    assert.equal((await status(env)).withdraw_min_bought, 0);
    assert.equal((await post(env, a, '/v1/withdraw', { upi: 'aa@ybl', amount: 50 })).status, 200, '0: no purchase needed');
    assert.equal((await post(env, a, '/v1/withdraw', { upi: 'aa@ybl', amount: 100 })).status, 400, '100 is no longer an amount');
    await set(b, 'withdraw_min_bought', 50);
    clock.add(SETTINGS_TTL);
    const fifty = await post(env, a, '/v1/withdraw', { upi: 'aa@ybl', amount: 50 });
    assert.deepEqual([fifty.status, fifty.body.err, fifty.body.need, fifty.body.bought], [402, 'buy', 50, 0]);
    assert.equal(q1(env, "SELECT COUNT(*) AS n FROM withdrawals WHERE state = 'requested'").n, 1, 'the request made while it was 0 stays');
    await set(b, 'max_accounts', 2);
    clock.add(SETTINGS_TTL);
    assert.equal((await hello(env, new Player('Third', { ip: '198.51.100.99' }))).body.err, 'server_full');
    await set(b, 'max_accounts', 10);
    await set(b, 'signup_bonus', 25);
    clock.add(SETTINGS_TTL);
    const r = await hello(env, new Player('Fourth', { ip: '198.51.100.98' }));
    assert.deepEqual([r.status, r.body.bonus, r.body.coins], [200, 25, 25]);
    clock.add(MIN);
  });
});
