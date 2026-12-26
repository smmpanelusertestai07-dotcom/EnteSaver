// RUNTIME SETTINGS (SERVER.txt, RUNTIME SETTINGS): the check of every key, the loader (defaults,
// bad rows, the cache, a failing database), and the server obeying every key.
import assert from 'node:assert/strict';
import { after, afterEach, before, describe, test } from 'node:test';
import worker from '../src/index.js';
import { PAID_ROOMS_DAY, SETTINGS_RETRY, SETTINGS_TTL } from '../src/config.js';
import { HIDDEN, PAID_ROOMS_DAY_MAX, RTT_CAP_MAX_MS, SETTING_KEYS, UPDATE_HOSTS, checkSetting, defaults, forgetSettings, fromRows, isFallback, publicCfg, rupees, settings } from '../src/settings.js';
import {
  MIN,
  Player,
  QR_PAGE,
  SEC,
  T0,
  audit,
  buyCoins,
  challenge,
  clock,
  dropCfg,
  get,
  give,
  hello,
  makeEnv,
  makeKeys,
  players,
  post,
  q,
  q1,
  send,
  setCfg,
  startWith,
  sweep,
  wallet,
} from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(40);
});
after(() => clock.restore());

const good = (k, v, want = v) => {
  const r = checkSetting(k, v);
  assert.equal(r.ok, true, `${k} ${JSON.stringify(v)}: ${r.err}`);
  assert.deepEqual(r.value, want, `${k} ${JSON.stringify(v)}`);
};
const badValue = (k, v) => {
  const r = checkSetting(k, v);
  assert.equal(r.ok, false, `${k} ${JSON.stringify(v)} must be refused`);
  assert.match(r.err, new RegExp(`^${k}: .+`), 'the error names the key and what is allowed');
};
const status = async (env) => (await send(env, new Request('http://wa.test/v1/status'))).body;

describe('checkSetting: every key', () => {
  test('the keys, in the order of cfg', () => {
    assert.deepEqual(SETTING_KEYS, [
      'fees',
      'packs',
      'withdraw_amounts',
      'features',
      'notice',
      'maintenance',
      'min_version_code',
      'update_url',
      'chat_keep_h',
      'max_accounts',
      'signup_bonus',
      'gift_amounts',
      'gift_daily_max',
      'withdraw_min_bought',
      'gift_hold_h',
      'gift_min_age_d',
      'gift_restore_wait_h',
      'gift_receive_max',
      'withdraw_restore_wait_h',
      'paid_restore_wait_h',
      'recovery_keyed',
      'room_pass',
      'match_open',
      'bay_open',
      'match_friends_only',
      'paid_same_app',
      'match_integrity_refuse',
      'relay_exact_subs',
      'relay_replay_check',
      'relay_signed_door',
      'paid_min_version',
      'adult_only',
      'reserved_names',
      'buy_day_max_inr',
      'notes',
      'support',
      'cups',
      'cups_paid',
      'cups_teams',
      'cup_house',
      'calendar',
      'calendar_skip',
      'net_stats',
      'paid_rtt_cap_ms',
      'match_host',
      'paid_sizes',
      'paid_rooms_day_max',
    ]);
    for (const k of ['nope', '', '__proto__', 'constructor', 'toString', null, 7]) assert.deepEqual(checkSetting(k, 1), { ok: false, err: 'no such setting' });
  });

  test('fees, withdraw_amounts, gift_amounts: 1 to 8 different whole numbers from 1 to 100000, kept rising', () => {
    for (const k of ['fees', 'withdraw_amounts', 'gift_amounts']) {
      good(k, [100]);
      good(k, [50, 10, 20], [10, 20, 50]);
      good(k, [1, 2, 3, 4, 5, 6, 7, 8]);
      good(k, [100000]);
      for (const v of [[], [0], [-5], [1.5], [5, 5], [1, 2, 3, 4, 5, 6, 7, 8, 9], [100001], ['5'], [null], [true], '5', 5, null, {}, [[5]], [NaN], [Infinity]]) {
        badValue(k, v);
      }
    }
  });

  test('cups, cups_paid, cups_teams: on or off, off at first; cup_house: 0 to 30 %, 10 at first', () => {
    const d = defaults({});
    assert.deepEqual([d.cups, d.cups_paid, d.cups_teams, d.cup_house], [false, false, false, 10]);
    for (const k of ['cups', 'cups_paid', 'cups_teams']) {
      good(k, true);
      good(k, false);
      for (const v of [1, 0, 'on', null, {}]) badValue(k, v);
    }
    for (const v of [0, 10, 30]) good('cup_house', v);
    for (const v of [-1, 31, 1.5, '10', null, true]) badValue('cup_house', v);
  });

  test('calendar: on or off, off at first; calendar_skip: dates, kept rising and each once', () => {
    const d = defaults({});
    assert.deepEqual([d.calendar, d.calendar_skip], [false, '']);
    good('calendar', true);
    good('calendar', false);
    for (const v of [1, 'on', null]) badValue('calendar', v);
    good('calendar_skip', '');
    good('calendar_skip', '2026-12-31');
    good('calendar_skip', ' 2027-01-01 2026-12-31,2027-01-01, ', '2026-12-31, 2027-01-01');
    const month = (n) => Array.from({ length: n }, (_, i) => new Date(Date.UTC(2027, 0, 1 + i)).toISOString().slice(0, 10)).join(', ');
    good('calendar_skip', month(31));
    for (const v of [month(32), '2026-02-30', '2026-13-01', '31-12-2026', 'friday', '2026-12-31;2027-01-01', 20261231, null, [], true]) badValue('calendar_skip', v);
  });

  test('packs: 1 to 8 of {id, coins, inr}; the price as the gateway takes it ("10.00")', () => {
    good('packs', [{ id: 'x10', coins: 10, inr: '1.00' }]); // (the lowest price; the admin panel saves only Rs 1 a coin or more: admin/src/runtime.js cheapPack)
    good('packs', [{ id: 'p1', coins: 100, inr: 100, extra: 'dropped' }], [{ id: 'p1', coins: 100, inr: '100.00' }]);
    good('packs', [{ id: 'a', coins: 1, inr: '10.5' }, { id: 'b', coins: 1000000, inr: '100000' }], [
      { id: 'a', coins: 1, inr: '10.50' },
      { id: 'b', coins: 1000000, inr: '100000.00' },
    ]);
    const p = { id: 'c1', coins: 10, inr: '1.00' };
    for (const v of [
      [],
      {},
      null,
      [null],
      [[p]],
      Array.from({ length: 9 }, (_, i) => ({ ...p, id: `c${i}` })),
      [p, p], // the same id twice
      [{ ...p, id: 'C1' }],
      [{ ...p, id: 'c-1' }],
      [{ ...p, id: '' }],
      [{ ...p, id: 'abcdefghijklm' }],
      [{ ...p, id: 7 }],
      [{ ...p, coins: 0 }],
      [{ ...p, coins: 1.5 }],
      [{ ...p, coins: '10' }],
      [{ ...p, coins: 1000001 }],
      [{ ...p, inr: '0.99' }],
      [{ ...p, inr: '100000.01' }],
      [{ ...p, inr: '1.234' }],
      [{ ...p, inr: '1e3' }],
      [{ ...p, inr: ' 1.00' }],
      [{ ...p, inr: '-1' }],
      [{ ...p, inr: null }],
      [{ id: 'c1', coins: 10 }],
    ]) {
      badValue('packs', v);
    }
    assert.deepEqual([rupees(1), rupees('1'), rupees('1.5'), rupees('01.05'), rupees(0.5), rupees('abc')], ['1.00', '1.00', '1.50', '1.05', null, null]);
  });

  test('packs: never an id of the old games\' packs (c10, c100, c500, c1000), at any coins and price, alone or with others', () => {
    const ERR = "packs: c10, c100, c500 and c1000 are the packs of 1.12.0 and 1.13.0 (shown there at 10 coins a rupee): use another id";
    for (const id of ['c10', 'c100', 'c500', 'c1000']) {
      for (const v of [
        [{ id, coins: Number(id.slice(1)), inr: id.slice(1) }], // at 1 coin = Rs 1
        [{ id, coins: Number(id.slice(1)), inr: String(Number(id.slice(1)) / 10) }], // at their old price
        [{ id: 'p10', coins: 10, inr: '10.00' }, { id, coins: 50, inr: '50.00' }], // one of several
      ]) {
        assert.deepEqual(checkSetting('packs', v), { ok: false, err: ERR }, JSON.stringify(v));
      }
    }
    // only those four: other ids that start with c are taken
    good('packs', [{ id: 'c50', coins: 50, inr: '50.00' }, { id: 'c1', coins: 1, inr: '1.00' }, { id: 'c10000', coins: 10000, inr: '10000' }], [
      { id: 'c50', coins: 50, inr: '50.00' },
      { id: 'c1', coins: 1, inr: '1.00' },
      { id: 'c10000', coins: 10000, inr: '10000.00' },
    ]);
  });

  test('features: true or false for buy, paid, withdraw, gift, direct_strangers; one left out is on; other names are ignored', () => {
    good('features', {}, { buy: true, paid: true, withdraw: true, gift: true, direct_strangers: true });
    good('features', { buy: false, gift: false }, { buy: false, paid: true, withdraw: true, gift: false, direct_strangers: true });
    good('features', { paid: false, admin: true, chat: false }, { buy: true, paid: false, withdraw: true, gift: true, direct_strangers: true });
    good('features', { direct_strangers: false }, { buy: true, paid: true, withdraw: true, gift: true, direct_strangers: false });
    for (const v of [null, [], 'off', true, { buy: 'no' }, { paid: 0 }, { withdraw: null }]) badValue('features', v);
  });

  test('notice, maintenance: one line of at most 120 characters, trimmed', () => {
    for (const k of ['notice', 'maintenance']) {
      good(k, '');
      good(k, '  Server work at 6 pm  ', 'Server work at 6 pm');
      good(k, 'x'.repeat(120));
      good(k, 'Naya event 🎉');
      for (const v of ['x'.repeat(121), 'two\nlines', 'tab\there', 'bidi‮', 7, null, ['a'], {}]) badValue(k, v);
    }
  });

  test("update_url only on the download site's host", () => {
    const [host] = UPDATE_HOSTS;
    assert.deepEqual(UPDATE_HOSTS, ['wa-dl.wolfarena.workers.dev'], "the host the game's own list keeps");
    good('update_url', '');
    good('update_url', `https://${host}/abc123/`);
    good('update_url', `https://${host}/abc123/wolf.apk?v=32`);
    good('update_url', `https://${host.toUpperCase()}`, `https://${host}/`);
    good('update_url', `https://${host}:443/x`, `https://${host}/x`);
    // another host, a look-alike, a port: refused, saying where a link may point
    for (const v of [
      'https://example.com/wolf.apk',
      'https://wa-qa.wolfarena.workers.dev/x',
      `https://${host}.example.com/x`,
      `https://x.${host}/`,
      `https://${host}./x`,
      `https://${host}:8443/x`,
      `https://example.com/${host}/`,
      `https://example.com?${host}`,
      `https://example.com#${host}`,
    ]) {
      badValue('update_url', v);
      assert.equal(checkSetting('update_url', v).err, 'update_url: The update link must be on the download site.', v);
    }
    for (const v of [
      `http://${host}/x`,
      `https://user@${host}/`,
      `https://${host}@example.com/`,
      'http://example.com/x',
      'javascript:alert(1)',
      'https://user:pw@example.com/',
      'https://user@example.com/',
      'https://localhost/x',
      'https://exa mple.com',
      'https://example.com/"><script>',
      'https://example.com/' + 'a'.repeat(200),
      'HTTPS://example.com',
      'ftp://example.com',
      'example.com',
      7,
      null,
    ]) {
      badValue('update_url', v);
    }
  });

  test('withdraw_restore_wait_h: hours from 0 (no wait) to 720; recovery_keyed, room_pass, match_friends_only, paid_same_app, match_integrity_refuse, relay_exact_subs, relay_replay_check, relay_signed_door: true or false (off by default)', () => {
    good('withdraw_restore_wait_h', 0);
    good('withdraw_restore_wait_h', 720);
    for (const v of [-1, 721, 1.5, '3', null, true, [5], NaN]) badValue('withdraw_restore_wait_h', v);
    good('paid_restore_wait_h', 0);
    good('paid_restore_wait_h', 720);
    for (const v of [-1, 721, 1.5, '3', null, true, [5], NaN]) badValue('paid_restore_wait_h', v);
    assert.equal(defaults({}).paid_restore_wait_h, 0);
    for (const k of ['recovery_keyed', 'room_pass', 'match_friends_only', 'paid_same_app', 'match_integrity_refuse', 'relay_exact_subs', 'relay_replay_check', 'relay_signed_door']) {
      good(k, true);
      good(k, false);
      for (const v of [1, 0, 'true', null, [], {}]) badValue(k, v);
    }
    const d = defaults({});
    assert.deepEqual([d.withdraw_restore_wait_h, d.recovery_keyed, d.room_pass, d.match_friends_only, d.paid_same_app, d.match_integrity_refuse, d.relay_exact_subs, d.relay_replay_check, d.relay_signed_door], [0, false, false, false, false, false, false, false, false]);
  });

  test('bay_open: true or false; MONSOON BAY looks for real players only once the owner says so', () => {
    good('bay_open', true);
    good('bay_open', false);
    for (const v of [1, 0, 'true', null, [], {}]) badValue('bay_open', v);
    assert.equal(defaults({}).bay_open, false);
    assert.equal(publicCfg(defaults({})).bay_open, false, 'the game asks it before it searches');
  });

  test('match_open: true or false; new online matches are on by default, and stay on when the stored value is none', () => {
    good('match_open', true);
    good('match_open', false);
    for (const v of [1, 0, 'false', null, [], {}]) badValue('match_open', v);
    assert.equal(defaults({}).match_open, true);
    const of = (v) => fromRows({}, [{ k: 'match_open', v }]).match_open;
    assert.deepEqual([of('false'), of('true'), of('"off"'), of('0'), of('not json')], [false, true, true, true, true]);
  });

  test('net_stats: true or false; paid_rtt_cap_ms: whole ms from 0 (off) to 1000, as wa-match takes them (both off by default)', async () => {
    good('net_stats', true);
    good('net_stats', false);
    for (const v of [1, 0, 'true', null, [], {}]) badValue('net_stats', v);
    for (const v of [0, 1, 150, 1000]) good('paid_rtt_cap_ms', v);
    for (const v of [-1, 1001, 150.5, '150', null, true, [150], NaN]) badValue('paid_rtt_cap_ms', v);
    const d = defaults({});
    assert.deepEqual([d.net_stats, d.paid_rtt_cap_ms], [false, 0]);
    // wa-match reads the rows itself (match/src/cf/net.js): every value wa-api takes means the same there
    const { NET, capOf } = await import('../match/src/core/netcheck.js');
    const { netOfRows } = await import('../match/src/cf/net.js');
    assert.equal(NET.CAP_MAX_MS, RTT_CAP_MAX_MS);
    for (const v of [0, 1, 150, 1000]) assert.equal(capOf(v), v);
    assert.equal(capOf(RTT_CAP_MAX_MS + 1), 0);
    assert.deepEqual(netOfRows([{ k: 'net_stats', v: 'true' }, { k: 'paid_rtt_cap_ms', v: '150' }]), { stats: true, cap: 150 });
  });

  test('paid_sizes: one or more of 1, 2 and 4, kept rising (every size by default); paid_rooms_day_max: whole rooms from 0 (no limit) to 1000', () => {
    for (const v of [[1], [2], [4], [1, 2], [1, 2, 4]]) good('paid_sizes', v);
    good('paid_sizes', [4, 1, 2], [1, 2, 4]);
    for (const v of [[], [0], [3], [8], [1, 1], [1, 3], ['1'], [1.5], [null], [true], [[1]], 1, '1', null, {}, true]) badValue('paid_sizes', v);
    for (const v of [0, 1, 60, PAID_ROOMS_DAY_MAX]) good('paid_rooms_day_max', v);
    for (const v of [-1, PAID_ROOMS_DAY_MAX + 1, 1.5, '60', null, true, [60], NaN]) badValue('paid_rooms_day_max', v);
    const d = defaults({});
    assert.deepEqual([d.paid_sizes, d.paid_rooms_day_max], [[1, 2, 4], PAID_ROOMS_DAY]);
    const s = fromRows({}, [{ k: 'paid_sizes', v: '[2, 1]' }, { k: 'paid_rooms_day_max', v: '"9"' }]);
    assert.deepEqual([s.paid_sizes, s.paid_rooms_day_max], [[1, 2], PAID_ROOMS_DAY], 'a bad row: the default');
  });

  test('the numbers: min_version_code, chat_keep_h, max_accounts, signup_bonus, gift_daily_max, withdraw_min_bought, the gift rules', () => {
    for (const [k, lo, hi] of [
      ['min_version_code', 0, 1000000],
      ['chat_keep_h', 1, 168],
      ['max_accounts', 0, 1000000],
      ['signup_bonus', 0, 10000],
      ['gift_daily_max', 1, 100000],
      ['withdraw_min_bought', 0, 100000], // rupees (INR_MAX); 0 = a withdrawal needs no purchase
      ['gift_hold_h', 0, 720], // hours; 0 = no wait
      ['gift_min_age_d', 0, 365], // days; 0 = at once
      ['gift_restore_wait_h', 0, 720], // hours; 0 = at once
      ['gift_receive_max', 0, 100000], // coins an IST day; 0 = no limit
    ]) {
      good(k, lo);
      good(k, hi);
      for (const v of [lo - 1, hi + 1, 1.5, '10', null, true, [5], NaN]) badValue(k, v);
    }
  });

  test('the gift rules: whole numbers, 0 = off; -1, 721, 1.5 and "3" are refused', () => {
    for (const k of ['gift_hold_h', 'gift_min_age_d', 'gift_restore_wait_h', 'gift_receive_max']) {
      good(k, 0);
      good(k, 3);
      for (const v of [-1, 1.5, '3']) badValue(k, v);
    }
    for (const k of ['gift_hold_h', 'gift_min_age_d', 'gift_restore_wait_h']) badValue(k, 721);
    good('gift_receive_max', 721);
    badValue('gift_receive_max', 100001);
  });
});

describe('the loader', () => {
  test('defaults: the owner\'s numbers; max_accounts from the Worker variable when that is sane', () => {
    const d = defaults({});
    assert.deepEqual([d.withdraw_amounts, d.signup_bonus, d.gift_amounts, d.gift_daily_max, d.max_accounts, d.chat_keep_h], [[100], 10, [1, 5, 10], 50, 100, 24]);
    assert.equal(d.withdraw_min_bought, 10, "the owner's rule: a withdrawal needs coins bought for at least Rs 10");
    assert.deepEqual([d.gift_hold_h, d.gift_min_age_d, d.gift_restore_wait_h, d.gift_receive_max], [0, 0, 0, 0], 'the gift rules: off until the owner sets them');
    assert.ok(Object.isFrozen(d) && Object.isFrozen(d.fees) && Object.isFrozen(d.packs[0]), 'nobody can change them by accident');
    assert.equal(defaults({ MAX_ACCOUNTS: '250' }).max_accounts, 250);
    for (const v of ['abc', '0', '-3', '2000000', '1.5', '']) assert.equal(defaults({ MAX_ACCOUNTS: v }).max_accounts, 100, v);
    assert.equal(defaults(undefined).max_accounts, 100);
  });

  test('OLD GAMES: the defaults keep every room fee 1.12.0 / 1.13.0 offer; none of their packs is sold any more (BUY: 400 "bad", no order); their withdrawal of 50 is still not taken; one of 100 needs a purchase first (402 "buy")', async () => {
    // those games read no setting: their lists are fixed in them (scripts/server_api.gd of 1.13.0)
    const d = defaults({});
    for (const fee of [5, 10, 20, 30, 40, 50]) assert.ok(d.fees.includes(fee), `fee ${fee}`);
    // the owner's decision (5 Dec 2026): 1 coin = Rs 1, so their 10-coins-per-rupee packs are gone
    const OLD_PACKS = ['c10', 'c100', 'c500', 'c1000'];
    assert.deepEqual(d.packs.filter((p) => OLD_PACKS.includes(p.id)), [], 'none of their pack ids is a default');
    assert.deepEqual(d.packs.map((p) => [p.id, p.coins, p.inr]), [['p10', 10, '10.00'], ['p50', 50, '50.00'], ['p100', 100, '100.00'], ['p500', 500, '500.00']]);
    assert.ok(d.packs.every((p) => Number(p.inr) === p.coins), '1 coin = Rs 1');
    // through the real route: an old phone's BUY of each of its packs is refused before any order
    clock.set(T0);
    const env = makeEnv({ TRANZUPI_KEY: 'k', TEST_MODE: 'false' }, {});
    const [a] = await players(env, 1, 'OLD');
    const realFetch = globalThis.fetch;
    const sent = [];
    globalThis.fetch = async (url, init = {}) => {
      const u = String(url);
      const f = Object.fromEntries(new URLSearchParams(String(init.body || '')));
      sent.push([u, f]);
      if (u.endsWith('/api/create-order')) return Response.json({ status: true, result: { payment_url: 'https://tranzupi.com/pay/T' } });
      return new Response(QR_PAGE); // (the payment page, with its QR)
    };
    try {
      for (const pack of OLD_PACKS) {
        const r = await post(env, a, '/v1/buy', { pack });
        assert.deepEqual([r.status, r.body.err], [400, 'bad'], pack);
      }
      assert.deepEqual([sent, q(env, 'SELECT oid FROM pay_orders')], [[], []], 'no order made, the gateway never asked');
      // (the route itself sells: the same phone's BUY of a pack of now)
      const sold = await post(env, a, '/v1/buy', { pack: 'p10' });
      assert.deepEqual([sold.status, sold.body.coins, sold.body.inr, sent[0][1].amount], [200, 10, '10.00', '10.00']);
    } finally {
      globalThis.fetch = realFetch;
    }
    assert.deepEqual([50, 100].filter((x) => d.withdraw_amounts.includes(x)), [100], "the owner's choice: 50 fails on those phones (SERVER.txt OLD GAMES)");
    give(env, a, 0, 150);
    const fifty = await post(env, a, '/v1/withdraw', { upi: 'old@ybl', amount: 50 });
    assert.deepEqual([fifty.status, fifty.body.err], [400, 'bad']);
    // the owner's rule (5 Dec 2026): coins bought for at least Rs 10 first. Those games send the same
    // request and get 402 "buy", an error they do not know (SERVER.txt OLD GAMES); nothing moves.
    const first = await post(env, a, '/v1/withdraw', { upi: 'old@ybl', amount: 100 });
    assert.deepEqual([first.status, first.body.err, first.body.need, first.body.bought], [402, 'buy', 10, 0]);
    assert.deepEqual([wallet(env, a).win_coins, q(env, 'SELECT wid FROM withdrawals')], [150, []]);
    await buyCoins(env, a, 'p10'); // (the pending p10 order above is never paid: it does not count)
    assert.equal((await post(env, a, '/v1/withdraw', { upi: 'old@ybl', amount: 100 })).status, 200);
    audit(env);
  });

  test('OLD GAMES: a stored COIN PACKS row with one of their pack ids (saved before this check) is not in force: the default packs sell, never theirs', async () => {
    clock.set(T0);
    const env = makeEnv({ TRANZUPI_KEY: 'k', TEST_MODE: 'false' }, {});
    setCfg(env, 'packs', [{ id: 'c100', coins: 100, inr: '100.00' }, { id: 'p20', coins: 20, inr: '20.00' }]);
    const [a] = await players(env, 1, 'ROW');
    assert.deepEqual((await status(env)).cfg.packs, defaults({}).packs, 'the default is in force');
    const realFetch = globalThis.fetch;
    const sent = [];
    globalThis.fetch = async (url, init = {}) => {
      const u = String(url);
      sent.push([u, Object.fromEntries(new URLSearchParams(String(init.body || '')))]);
      if (u.endsWith('/api/create-order')) return Response.json({ status: true, result: { payment_url: 'https://tranzupi.com/pay/T' } });
      return new Response(QR_PAGE); // (the payment page, with its QR)
    };
    try {
      // a 1.13.0 phone's c100 (its button says 100 coins for Rs 10) is never charged Rs 100
      for (const pack of ['c100', 'p20']) {
        const r = await post(env, a, '/v1/buy', { pack });
        assert.deepEqual([r.status, r.body.err], [400, 'bad'], pack);
      }
      assert.deepEqual([sent, q(env, 'SELECT oid FROM pay_orders')], [[], []], 'no order made, the gateway never asked');
      const sold = await post(env, a, '/v1/buy', { pack: 'p10' });
      assert.deepEqual([sold.status, sold.body.coins, sold.body.inr, sent[0][1].amount], [200, 10, '10.00', '10.00']);
    } finally {
      globalThis.fetch = realFetch;
    }
  });

  test('fromRows: a missing row, a row that is not JSON or fails its check, gets the default; never throws', () => {
    const d = defaults({});
    assert.deepEqual(fromRows({}, []), d);
    assert.deepEqual(fromRows({}, null), d);
    const s = fromRows({}, [
      { k: 'fees', v: '[20, 10]' },
      { k: 'signup_bonus', v: '"ten"' },
      { k: 'notice', v: 'not json' },
      { k: 'gift_amounts', v: '[2]' },
      { k: 'packs', v: JSON.stringify([{ id: 'p20', coins: 20, inr: '20.00' }, { id: 'c100', coins: 100, inr: '100.00' }]) },
      { k: 'unknown', v: '1' },
      { k: 'maintenance', v: 7 },
      { k: 'withdraw_min_bought', v: '-10' },
      { k: 'gift_hold_h', v: '721' },
      { k: 'gift_min_age_d', v: '"3"' },
      { k: 'gift_restore_wait_h', v: '1.5' },
      { k: 'gift_receive_max', v: '-1' },
      { k: 7, v: '1' },
      null,
      'junk',
    ]);
    assert.deepEqual([s.fees, s.signup_bonus, s.notice, s.gift_amounts, s.maintenance, s.withdraw_min_bought], [[10, 20], 10, '', [2], '', 10]);
    assert.deepEqual([s.gift_hold_h, s.gift_min_age_d, s.gift_restore_wait_h, s.gift_receive_max], [0, 0, 0, 0], 'bad gift rule rows: off');
    assert.deepEqual(s.packs, d.packs, "a stored row with an old game's pack id: the default packs");
    assert.ok(!('unknown' in s));
  });

  test('a stored link on another host reads as none', async () => {
    const link = `https://${UPDATE_HOSTS[0]}/abc123/`;
    assert.equal(fromRows({}, [{ k: 'update_url', v: JSON.stringify(link) }]).update_url, link);
    for (const v of ['https://example.com/wolf.apk', `http://${UPDATE_HOSTS[0]}/abc123/`, `https://${UPDATE_HOSTS[0]}:8443/`]) {
      assert.equal(fromRows({}, [{ k: 'update_url', v: JSON.stringify(v) }]).update_url, '', v);
    }
    // (a row written by hand: the phones get no link, never the other host)
    clock.set(T0);
    const env = makeEnv({}, {});
    setCfg(env, 'update_url', 'https://example.com/wolf.apk');
    assert.equal((await status(env)).cfg.update_url, '');
    const [a] = await players(env, 1, 'LNK');
    assert.equal((await hello(env, a)).body.update_url, '');
  });

  test('/v1/status never shows a HIDDEN key even when its row is set', async () => {
    assert.deepEqual([...HIDDEN], [
      'gift_hold_h', 'gift_min_age_d', 'gift_restore_wait_h', 'gift_receive_max',
      'withdraw_restore_wait_h', 'recovery_keyed', 'room_pass', 'match_friends_only',
      'paid_same_app', 'match_integrity_refuse', 'relay_exact_subs', 'relay_replay_check',
      'relay_signed_door', 'reserved_names', 'net_stats', 'paid_rtt_cap_ms', 'match_host', 'paid_rooms_day_max', 'paid_restore_wait_h', 'cups_paid', 'cups_teams', 'cup_house', 'calendar', 'calendar_skip',
    ]);
    for (const k of HIDDEN) assert.ok(SETTING_KEYS.includes(k), k);
    clock.set(T0);
    const env = makeEnv({}, { withdraw_restore_wait_h: 6, recovery_keyed: true, room_pass: true, notice: 'hi' });
    const s = await settings(env, T0);
    assert.deepEqual([s.withdraw_restore_wait_h, s.recovery_keyed, s.room_pass], [6, true, true], 'the server has them');
    const cfg = (await status(env)).cfg;
    assert.deepEqual(Object.keys(cfg), SETTING_KEYS.filter((k) => !HIDDEN.includes(k)), 'every other key, in its order');
    for (const k of HIDDEN) assert.ok(!(k in cfg), k);
    assert.equal(cfg.notice, 'hi');
    assert.deepEqual(publicCfg(s), cfg);
    assert.ok(Object.isFrozen(publicCfg(s)));
  });

  test('a failed config read gives defaults marked as fallback', async () => {
    clock.set(T0);
    const env = makeEnv({}, { notice: 'one' });
    const read = await settings(env, T0);
    assert.equal(read.notice, 'one');
    assert.equal(isFallback(read), false, 'read from the table');
    assert.equal(isFallback(fromRows(env, [])), false);
    assert.equal(isFallback(defaults(env)), false, 'the defaults as such are no fallback');
    for (const v of [null, undefined, 0, 'x']) assert.equal(isFallback(v), false);
    // D1 fails with an earlier copy: that copy, not marked
    const prepare = env.DB.prepare;
    env.DB.prepare = () => {
      throw new Error('D1 down');
    };
    const kept = await settings(env, T0 + SETTINGS_TTL);
    assert.deepEqual([kept.notice, isFallback(kept)], ['one', false]);
    // D1 fails with no copy: the defaults, marked, until a read works again
    const other = makeEnv({}, { notice: 'two' });
    other.DB.prepare = () => {
      throw new Error('D1 down');
    };
    const fb = await settings(other, T0);
    assert.deepEqual(fb, defaults({}));
    assert.equal(isFallback(fb), true);
    assert.equal(isFallback(await settings(other, T0 + SETTINGS_RETRY - 1)), true, 'kept until the next read');
    assert.equal(isFallback(await settings(other, T0 + SETTINGS_RETRY)), true, 'the next read failed too');
    other.DB.prepare = prepare;
    const back = await settings(other, T0 + 2 * SETTINGS_RETRY);
    assert.deepEqual([back.notice, isFallback(back)], ['two', false]);
    // no table yet, or no database: the same
    const bare = makeEnv({}, {});
    bare.DB.db.exec('DROP TABLE config');
    forgetSettings(bare);
    assert.equal(isFallback(await settings(bare, T0)), true);
    assert.equal(isFallback(await settings({}, T0)), true);
    env.DB.prepare = prepare;
  });

  test('settings(): one read per SETTINGS_TTL per database; a failing read keeps the last ones and asks again soon', async () => {
    clock.set(T0);
    const env = makeEnv({}, { notice: 'one' });
    const calls = () => env.DB.calls;
    assert.equal((await settings(env, T0)).notice, 'one');
    assert.equal(calls(), 1);
    setCfg(env, 'notice', 'two'); // (this also forgets: the admin panel's own isolate sees it at once)
    assert.equal((await settings(env, T0)).notice, 'two');
    env.DB.db.prepare("UPDATE config SET v = '\"three\"' WHERE k = 'notice'").run(); // another isolate wrote it
    assert.equal((await settings(env, T0 + SETTINGS_TTL - 1)).notice, 'two', 'kept for SETTINGS_TTL');
    assert.equal(calls(), 2);
    assert.equal((await settings(env, T0 + SETTINGS_TTL)).notice, 'three');
    assert.equal(calls(), 3);
    // D1 fails: the last ones known stay, the next read comes SETTINGS_RETRY later
    const prepare = env.DB.prepare;
    env.DB.prepare = () => {
      throw new Error('D1 down');
    };
    const t = T0 + 2 * SETTINGS_TTL;
    assert.equal((await settings(env, t)).notice, 'three');
    assert.equal((await settings(env, t + SETTINGS_RETRY - 1)).notice, 'three');
    env.DB.prepare = prepare;
    env.DB.db.prepare("UPDATE config SET v = '\"four\"' WHERE k = 'notice'").run();
    assert.equal((await settings(env, t + SETTINGS_RETRY)).notice, 'four');
    // another database has its own
    const other = makeEnv({}, {});
    assert.equal((await settings(other, t)).notice, '');
    // no database, or no table yet: the defaults
    assert.deepEqual(await settings({}, T0), defaults({}));
    const bare = makeEnv({}, {});
    bare.DB.db.exec('DROP TABLE config');
    forgetSettings(bare);
    assert.deepEqual(await settings(bare, T0), defaults({}));
  });

  test('GET /v1/status: stored values show (as checked), bad ones show their default; a missing table is no failure', async () => {
    clock.set(T0);
    const env = makeEnv({}, {});
    setCfg(env, 'notice', '  Tournament on Sunday ');
    setCfg(env, 'min_version_code', 31);
    setCfg(env, 'update_url', `https://${UPDATE_HOSTS[0]}/abc123/`);
    setCfg(env, 'fees', [20, 10]);
    setCfg(env, 'chat_keep_h', 500); // too many: the default
    setCfg(env, 'gift_amounts', 'RAW:{not json');
    const s = await status(env);
    assert.deepEqual(
      [s.cfg.notice, s.cfg.min_version_code, s.cfg.update_url, s.fees, s.cfg.fees, s.cfg.chat_keep_h, s.cfg.gift_amounts],
      ['Tournament on Sunday', 31, `https://${UPDATE_HOSTS[0]}/abc123/`, [10, 20], [10, 20], 24, [1, 5, 10]],
    );
    const bare = makeEnv({}, {});
    bare.DB.db.exec('DROP TABLE config');
    forgetSettings(bare);
    const b = await send(bare, new Request('http://wa.test/v1/status'));
    assert.deepEqual([b.status, b.body.cfg], [200, { ...publicCfg(defaults({})) }]);
  });

  test('GET /v1/status never shows a HIDDEN key, even when its row is set; the server has it all the same', async () => {
    clock.set(T0);
    const env = makeEnv({}, {});
    for (const [k, v] of [['gift_hold_h', 2], ['gift_min_age_d', 1], ['gift_restore_wait_h', 3], ['gift_receive_max', 15]]) setCfg(env, k, v);
    const s = await status(env);
    assert.deepEqual(Object.keys(s.cfg), SETTING_KEYS.filter((k) => !HIDDEN.includes(k)), 'every other key, in its order');
    for (const k of HIDDEN) assert.ok(!(k in s.cfg), k);
    assert.ok(!JSON.stringify(s).includes('gift_hold_h'));
    const all = await settings(env, T0);
    assert.deepEqual([all.gift_hold_h, all.gift_min_age_d, all.gift_restore_wait_h, all.gift_receive_max], [2, 1, 3, 15]);
    assert.ok(Object.isFrozen(publicCfg(all)));
  });
});

describe('the server obeys them', () => {
  test('max_accounts: new accounts past it get 403 "server_full"; existing ones still work; closed ones count', async () => {
    clock.set(T0);
    const env = makeEnv({}, { max_accounts: 2 });
    const [a, b] = await players(env, 2, 'M');
    const c = new Player('M3', { ip: '198.51.100.3' });
    assert.deepEqual([(await hello(env, c)).status, (await hello(env, c)).body.err], [403, 'server_full']);
    assert.equal((await hello(env, a)).status, 200);
    setCfg(env, 'max_accounts', 3);
    const code = (await hello(env, c)).body.recovery;
    assert.equal((await post(env, a, '/v1/recover', { code })).status, 200, 'c is closed now');
    const d = new Player('M4', { ip: '198.51.100.4' });
    assert.equal((await hello(env, d)).body.err, 'server_full', 'a closed account keeps its place');
    setCfg(env, 'max_accounts', 0);
    assert.equal((await hello(env, b)).status, 200);
    // the Worker variable is the default; a stored value wins
    const env2 = makeEnv({ MAX_ACCOUNTS: '1' }, {});
    await players(env2, 1, 'V');
    assert.equal((await hello(env2, new Player('V2', { ip: '198.51.100.9' }))).body.err, 'server_full');
    setCfg(env2, 'max_accounts', 5);
    assert.equal((await hello(env2, new Player('V3', { ip: '198.51.100.10' }))).status, 200);
  });

  test('fees: create takes only one of them', async () => {
    clock.set(T0);
    const env = makeEnv({}, { fees: [7, 15] });
    const [a, b] = await players(env, 2, 'F');
    const r = await post(env, a, '/v1/t/create', { code: '111111', name: 'X', size: 1, fee: 10 });
    assert.deepEqual([r.status, r.body.err], [400, 'bad']);
    assert.equal((await post(env, a, '/v1/t/create', { code: '111111', name: 'X', size: 1, fee: 7 })).status, 200);
    // a change of the fees does not touch a challenge made before
    setCfg(env, 'fees', [50]);
    const tid = q1(env, 'SELECT tid FROM challenges').tid;
    assert.equal((await post(env, b, `/v1/t/${tid}/join`)).status, 200);
    assert.deepEqual(q(env, "SELECT d FROM ledger WHERE kind = 'fee'"), [{ d: -7 }]);
    audit(env);
  });

  test('features.paid off: create, join, invite and start answer 403 "off"; leave, cancel, beat and result still work', async () => {
    clock.set(T0);
    const env = makeEnv();
    const [a, b, c, d] = await players(env, 4, 'O');
    const open = await challenge(env, a, [b], { fee: 10, size: 2 });
    const running = await challenge(env, c, [d], { fee: 10 });
    await startWith(env, c, running, [[c, 0], [d, 1]]);
    setCfg(env, 'features', { paid: false });
    const off = (r) => assert.deepEqual([r.status, r.body.err, r.body.what], [403, 'off', 'paid']);
    off(await post(env, a, '/v1/t/create', { code: '111111', name: 'X', size: 1, fee: 10 }));
    off(await post(env, d, `/v1/t/${open}/join`));
    off(await post(env, a, `/v1/t/${open}/invite`));
    off(await post(env, a, `/v1/t/${open}/start`, { roster: [{ id: a.id, team: 0 }, { id: b.id, team: 1 }] }));
    assert.equal((await post(env, b, `/v1/t/${open}/leave`)).status, 200);
    assert.equal((await post(env, a, `/v1/t/${open}/cancel`)).status, 200);
    assert.equal((await post(env, c, `/v1/t/${running}/beat`)).status, 200);
    await post(env, c, `/v1/t/${running}/result`, { win_team: 1 });
    const end = await post(env, d, `/v1/t/${running}/result`, { win_team: 1 });
    assert.deepEqual([end.body.settled, end.body.outcome.winners], [true, [d.id]]);
    assert.equal((await get(env, a, '/v1/t/open')).status, 200);
    setCfg(env, 'features', { paid: true });
    assert.equal((await post(env, a, '/v1/t/create', { code: '111111', name: 'X', size: 1, fee: 10 })).status, 200);
    audit(env);
  });

  test('features.buy, .withdraw, .gift off: 403 "off" with what; an order\'s state still answers', async () => {
    clock.set(T0);
    const env = makeEnv({ TRANZUPI_KEY: 'k' });
    const [a, b] = await players(env, 2, 'G');
    q(env, "INSERT INTO pay_orders (oid, pid, pack, coins, inr, vkey, url, state, created, expires) VALUES ('WA0123456789ABCDEF01234567', ?, 'c10', 10, '1.00', 'k', 'u', 'paid', ?, ?)", a.id, T0, T0 + MIN);
    setCfg(env, 'features', { buy: false, withdraw: false, gift: false });
    const calls = [
      ['buy', () => post(env, a, '/v1/buy', { pack: 'p10' })],
      ['withdraw', () => post(env, a, '/v1/withdraw', { upi: 'me@ybl', amount: 100 })],
      ['gift', () => post(env, a, '/v1/gift', { to: b.id, amount: 5, op: 'op-0123456789abcdef' })],
    ];
    for (const [what, f] of calls) {
      const r = await f();
      assert.deepEqual([r.status, r.body.err, r.body.what], [403, 'off', what]);
    }
    assert.equal((await get(env, a, '/v1/buy/WA0123456789ABCDEF01234567')).body.state, 'paid');
    assert.equal((await get(env, a, '/v1/tx')).status, 200);
  });

  test('packs: buy takes only one of them, and an order keeps the coins and price it was made with', async () => {
    clock.set(T0);
    const env = makeEnv({ TRANZUPI_KEY: 'k' }, { packs: [{ id: 'p1', coins: 5, inr: 2 }] });
    const [a] = await players(env, 1, 'K');
    const sent = [];
    const realFetch = globalThis.fetch;
    let paid = false;
    globalThis.fetch = async (url, init = {}) => {
      const u = String(url);
      const f = Object.fromEntries(new URLSearchParams(String(init.body || '')));
      sent.push(f);
      if (u.endsWith('/api/create-order')) return Response.json({ status: true, result: { payment_url: 'https://tranzupi.com/pay/T' } });
      if (u.endsWith('/api/check-order-status')) {
        return Response.json({ result: { orderId: f.order_id, status: paid ? 'SUCCESS' : 'PENDING', amount: '2.00', utr: '1' } });
      }
      return new Response(QR_PAGE); // (the payment page, with its QR)
    };
    try {
      assert.deepEqual([(await post(env, a, '/v1/buy', { pack: 'p10' })).body.err], ['bad'], 'a default pack, but not one of the packs now');
      const r = await post(env, a, '/v1/buy', { pack: 'p1' });
      assert.deepEqual([r.status, r.body.coins, r.body.inr, sent[0].amount], [200, 5, '2.00', '2.00']);
      setCfg(env, 'packs', [{ id: 'p1', coins: 500, inr: '2.00' }]);
      paid = true;
      const s = await get(env, a, `/v1/buy/${r.body.oid}`);
      assert.deepEqual([s.body.state, s.body.coins], ['paid', 5]);
      assert.deepEqual(q(env, "SELECT d FROM ledger WHERE kind = 'buy'"), [{ d: 5 }]);
    } finally {
      globalThis.fetch = realFetch;
    }
    audit(env);
  });

  test('settings that cannot be read: the calls they could close are 503 "maintenance" until they can be, whatever they say; every other call goes on; with an earlier copy, that copy decides', async () => {
    clock.set(T0);
    const env = makeEnv({ TRANZUPI_KEY: 'k' });
    const [a, b, c, d, e] = await players(env, 5, 'F');
    const open = await challenge(env, a, [b], { fee: 10, size: 2 });
    const running = await challenge(env, c, [d], { fee: 10 });
    await startWith(env, c, running, [[c, 0], [d, 1]]);
    const code = (await hello(env, new Player('F6', { ip: '198.51.100.77' }))).body.recovery;
    give(env, a, 0, 100);
    // an isolate that has just started and whose read of the settings fails (nothing else does)
    const prepare = env.DB.prepare;
    let down = false;
    env.DB.prepare = function (sql) {
      if (down && /FROM config/.test(sql)) throw new Error('D1 down');
      return prepare.call(this, sql);
    };
    const gated = [
      ['create', () => post(env, e, '/v1/t/create', { code: '111111', name: 'X', size: 1, fee: 10 })],
      ['join', () => post(env, e, `/v1/t/${open}/join`)],
      ['invite', () => post(env, a, `/v1/t/${open}/invite`)],
      ['start', () => post(env, a, `/v1/t/${open}/start`, { roster: [{ id: a.id, team: 0 }, { id: b.id, team: 1 }] })],
      ['buy', () => post(env, a, '/v1/buy', { pack: 'p10' })],
      ['withdraw', () => post(env, a, '/v1/withdraw', { upi: 'me@ybl', amount: 100 })],
      ['gift', () => post(env, a, '/v1/gift', { to: b.id, amount: 5, op: 'op-0123456789abcdef' })],
      ['gift limits', () => get(env, a, '/v1/gift/limits')],
      ['recover', () => post(env, e, '/v1/recover', { code })],
      ['recovery/new', () => post(env, e, '/v1/recovery/new', {})],
    ];
    const kept = () => [
      q(env, 'SELECT id, coins, win_coins, closed, rec_hash FROM accounts ORDER BY id'), q(env, 'SELECT tid, state, invited FROM challenges ORDER BY tid'),
      q(env, 'SELECT tid, pid, st FROM entries ORDER BY tid, pid'), q(env, 'SELECT * FROM ledger'), q(env, 'SELECT oid FROM pay_orders'), q(env, 'SELECT wid FROM withdrawals'),
    ];
    // whatever the owner has set: all switched off, a maintenance, or nothing at all
    for (const [k, v] of [['features', { buy: false, paid: false, withdraw: false, gift: false }], ['maintenance', 'Back at 6 pm'], ['notice', 'hello']]) {
      setCfg(env, k, v);
      down = true;
      const was = kept();
      for (const [what, f] of gated) {
        const r = await f();
        assert.deepEqual([r.status, r.body.err, r.body.msg], [503, 'maintenance', 'Please try again in a minute.'], `${k}: ${what}`);
      }
      assert.deepEqual(kept(), was, 'nothing written');
      down = false;
      dropCfg(env, k);
    }
    // what never closes goes on
    down = true;
    forgetSettings(env);
    assert.equal((await status(env)).cfg.maintenance, '');
    for (const path of ['/v1/me', '/v1/lobby', '/v1/t/open', '/v1/tx', `/v1/t/${open}`]) assert.equal((await get(env, b, path)).status, 200, path);
    assert.equal((await post(env, b, `/v1/t/${open}/leave`)).status, 200);
    assert.equal((await post(env, a, `/v1/t/${open}/cancel`)).status, 200);
    for (const p of [c, d]) assert.equal((await post(env, p, `/v1/t/${running}/beat`)).status, 200);
    for (const p of [c, d]) await post(env, p, `/v1/t/${running}/result`, { win_team: 0 });
    assert.equal(q1(env, 'SELECT state FROM challenges WHERE tid = ?', running).state, 'done');
    // the next read, SETTINGS_RETRY later, works: as the settings say
    down = false;
    clock.add(SETTINGS_RETRY);
    const made = await post(env, e, '/v1/t/create', { code: '111111', name: 'X', size: 1, fee: 10 });
    assert.equal(made.status, 200, JSON.stringify(made.body));
    // a read that fails later keeps the copy it had: open stays open
    down = true;
    clock.add(SETTINGS_TTL);
    assert.equal((await post(env, a, `/v1/t/${made.body.tid}/join`)).status, 200);
    env.DB.prepare = prepare;
    audit(env);
  });

  test('maintenance: 503 with its text on every paid and money call, before anything else; nothing else stops', async () => {
    clock.set(T0);
    const env = makeEnv({ TRANZUPI_KEY: 'k' });
    const [a, b, c, d, e] = await players(env, 5, 'X');
    const open = await challenge(env, a, [b], { fee: 10, size: 2 });
    const running = await challenge(env, c, [d], { fee: 10 });
    await startWith(env, c, running, [[c, 0], [d, 1]]);
    const timedOut = await challenge(env, e, [], { fee: 5 });
    const code = (await hello(env, new Player('X6', { ip: '198.51.100.66' }))).body.recovery;
    give(env, a, 0, 100);
    // an order paid while the server is in maintenance (TranzUPI says SUCCESS)
    const OID = 'WA0123456789ABCDEF01234567';
    q(env, "INSERT INTO pay_orders (oid, pid, pack, coins, inr, vkey, url, state, created, expires) VALUES (?, ?, 'c10', 10, '1.00', 'vk', 'u', 'pending', ?, ?)", OID, b.id, T0, T0 + MIN);
    const realFetch = globalThis.fetch;
    globalThis.fetch = async () => Response.json({ result: { orderId: OID, status: 'SUCCESS', amount: '1.00', utr: '77' } });
    setCfg(env, 'maintenance', 'Back at 6 pm');
    const shut = (r, what) => assert.deepEqual([r.status, r.body.err, r.body.msg], [503, 'maintenance', 'Back at 6 pm'], what);
    shut(await post(env, a, '/v1/t/create', { code: '111111', name: 'X', size: 1, fee: 10 }), 'create');
    shut(await post(env, e, `/v1/t/${open}/join`), 'join');
    shut(await post(env, a, `/v1/t/${open}/invite`), 'invite');
    shut(await post(env, a, `/v1/t/${open}/start`, { roster: [{ id: a.id, team: 0 }, { id: b.id, team: 1 }] }), 'start');
    shut(await post(env, a, '/v1/buy', { pack: 'p10' }), 'buy');
    shut(await post(env, a, '/v1/withdraw', { upi: 'me@ybl', amount: 100 }), 'withdraw');
    shut(await post(env, a, '/v1/gift', { to: b.id, amount: 5, op: 'op-0123456789abcdef' }), 'gift');
    shut(await post(env, b, '/v1/recover', { code }), 'recover');
    // before the signature and the body are even looked at
    const raw = await send(env, new Request('http://wa.test/v1/t/create', { method: 'POST', body: 'garbage' }));
    shut(raw, 'unsigned');
    // what goes on: the status says it, every read, the refunds, a running match to its end, the restore calls, the cron
    const st = await status(env);
    assert.equal(st.cfg.maintenance, 'Back at 6 pm');
    for (const path of ['/v1/me', '/v1/lobby', '/v1/t/open', '/v1/tx', `/v1/t/${open}`]) assert.equal((await get(env, b, path)).status, 200, path);
    assert.equal((await hello(env, b)).status, 200);
    assert.equal((await post(env, b, `/v1/t/${open}/leave`)).status, 200);
    assert.equal((await post(env, a, `/v1/t/${open}/cancel`)).status, 200);
    assert.equal((await post(env, c, `/v1/t/${running}/beat`)).status, 200);
    await post(env, c, `/v1/t/${running}/result`, { win_team: 0 });
    assert.equal((await post(env, d, `/v1/t/${running}/result`, { win_team: 0 })).body.settled, true);
    assert.equal((await post(env, a, '/v1/restore/save', { dev: 'a'.repeat(64), blob: 'QUJDRA==' })).status, 200);
    assert.equal((await send(env, new Request('http://wa.test/v1/restore/find', { method: 'POST', body: JSON.stringify({ dev: 'a'.repeat(64) }) }))).status, 200);
    assert.equal((await post(env, a, '/v1/restore/forget')).status, 200);
    try {
      const hook = await worker.fetch(new Request('http://wa.test/api/payment-webhook', { method: 'POST', body: `order_id=${OID}&amount=1.00&verify_key=vk` }), env);
      assert.equal(hook.status, 200, 'the payment webhook never closes: a payment made is credited');
    } finally {
      globalThis.fetch = realFetch;
    }
    assert.deepEqual(q(env, "SELECT pid, d FROM ledger WHERE kind = 'buy'"), [{ pid: b.id, d: 10 }]);
    assert.equal((await get(env, b, `/v1/buy/${OID}`)).body.state, 'paid');
    clock.add(30 * MIN);
    await sweep(env);
    assert.equal(q1(env, 'SELECT state FROM challenges WHERE tid = ?', timedOut).state, 'refunded');
    assert.deepEqual(wallet(env, c), { coins: 210, win_coins: 20, deposit: 190 });
    // and back
    dropCfg(env, 'maintenance');
    assert.equal((await post(env, a, '/v1/withdraw', { upi: 'me@ybl', amount: 100 })).status, 200);
    void SEC;
    audit(env);
  });
});
