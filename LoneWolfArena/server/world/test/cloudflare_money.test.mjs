// THE TEST WORLD WITH MONEY FOR A TEST (../CLOUDFLARE.txt, WITH MONEY FOR A TEST): the switch of the tool against
// the stand-in for the account, the settings and the test coins as statements, and the robot operator
// (../cf_operator.js) at work on wa-api's own code with a clock of the test's own: its cups, a whole cup with an
// entry until the winner has his coins, and a withdrawal that comes back. (The four Workers with it in workerd:
// cloudflare_money_world.test.mjs.) Without the switch all of it stays as it is: that is looked at as well.
import assert from 'node:assert/strict';
import { mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { after, beforeEach, test } from 'node:test';
import { FEES, START_COINS } from '../../src/config.js';
import { MIGRATIONS_TABLE, GATEWAY_KEY, MONEY_BACK, MONEY_OFF, MONEY_TEST, MONEY_TEST_SETTINGS, OWN_TABLES, PARTS, TEST_COINS, idsIn, nameOf, newKeys, settingsOf } from '../cf_build.mjs';
import { ROBOT, afterCall, beforeCall, operate, overdue } from '../cf_operator.js';
import { makeDay } from '../cf_day.js';
import { notOn } from '../check.mjs';
import { callsOf, clientFor, run } from '../cloudflare.mjs';
import { FEATURES, SETTING_KEYS, checkSetting, defaults, forgetSettings, settings } from '../../src/settings.js';
import { sweepCups } from '../../src/cups.js';
import worker from '../../src/index.js';
import { cupWorld } from '../../test/cup_kit.mjs';
import { MIN, SEC, audit, buyCoins, clock, coins, get, give, hello, players, post, q, q1, wallet } from '../../test/helpers.mjs';
import { NO_MONEY, SERVER } from '../world.mjs';
import { ACCOUNT, cloudflare } from './cloudflare-provider.mjs';

const COMMIT = 'c0ffee'.padEnd(40, '0');
const OLD = 'def'.padEnd(40, '0');
const EXPORTS = { api: ['Day', 'default'], match: ['MatchRoomObject', 'MatchmakerObject', 'default'], relay: ['Hub', 'default'], front: ['default'] };
const bundles = () => Object.fromEntries(PARTS.map((p) => [p, { file: `cf_${p}.js`, files: [`cf_${p}.js`], text: `// ${p}\n${'x'.repeat(2000)}`, inputs: [`world/cf_${p}.js`], exports: EXPORTS[p], imports: [] }]));
// (the clock of the game's tests stands still in Date.now: the tool has its own here)
const own = Date.now;
after(() => (Date.now = own));

// ------------------------------------------------------------ the tool

async function desk(t, options = {}) {
  Date.now = own;
  const p = await cloudflare({ live: idsIn(SERVER)[0], ...options });
  const dir = mkdtempSync(join(tmpdir(), 'wolf-world-money-'));
  t.after(() => {
    p.stop();
    rmSync(dir, { recursive: true, force: true });
  });
  const file = join(dir, 'world.json');
  const asked = [];
  const git = (args) => {
    if (args[0] === 'rev-parse') return { 'main^{commit}': COMMIT, 'old^{commit}': OLD }[args.at(-1)] ?? '';
    if (args[0] === 'branch') return '  origin/main\n';
    return args[1].startsWith('def') && args[1].includes('cf_operator') ? '' : 'a file';
  };
  const tool = async (...argv) => {
    const lines = [];
    const code = await run([...argv, '--file', file], {
      api: p.api, env: { CLOUDFLARE_API_TOKEN: p.bearer }, say: (l) => lines.push(l), sleep: p.clock.sleep, now: p.clock.now, git, build: async () => ({ server: SERVER, bundles: bundles() }),
      outside: async (f, o) => (asked.push({ look: o.look === true, money: o.money }), true),
    });
    const text = lines.join('\n');
    assert.ok(!text.includes('a-key-of-the-owner') && !text.includes(ACCOUNT), text);
    assert.deepEqual(p.touched, [], 'the live game');
    return { code, text, kept: JSON.parse(readFileSync(file, 'utf8')) };
  };
  const api = () => Object.fromEntries(p.world().parts[nameOf('api')].upload.metadata.bindings.map((b) => [b.name, b]));
  const config = () => Object.fromEntries(p.world().base.prepare('SELECT k, v FROM config').all().map((r) => [r.k, JSON.parse(r.v)]));
  /** The owner puts the gateway's key in by hand, in the dashboard. */
  const owner = () => p.world().parts[nameOf('api')].upload.metadata.bindings.push({ type: 'secret_text', name: GATEWAY_KEY, text: 'a-key-of-the-owner' });
  return { ...p, tool, asked, file, api, config, owner };
}
const OFF = { features: { ...NO_MONEY }, room_pass: true, relay_exact_subs: true };
const ON = { ...MONEY_TEST_SETTINGS, room_pass: true, relay_exact_subs: true };

test('--money test: everything on, kept over an update until --money off is said, and then as it was before', async (t) => {
  const d = await desk(t);
  let r = await d.tool('up', 'main', '--go');
  assert.equal(r.code, 0, r.text);
  assert.match(r.text, /^MONEY {7}off/m);
  assert.deepEqual([d.config(), d.api().TEST_MODE.text, d.api().WORLD_MONEY, r.kept.money, d.asked.at(-1).money], [OFF, 'false', undefined, undefined, false]);
  assert.match((await d.tool('status')).text, /^ {3}money: off$/m);
  const plain = Object.keys(d.api()).sort();

  const base = d.world().base;
  const account = (id, coins, closed = 0) => base.prepare("INSERT INTO accounts (id, pk, name, created, coins, closed) VALUES (?, ?, 'P', 1000, ?, ?)").run(id, id, coins, closed);
  account('a', 10);
  account('b', 0);
  account('gone', 0, 1);
  account('had', 200);
  base.exec("INSERT INTO ledger (pid, d, kind, at, bal) VALUES ('had', 200, 'start', 1000, 200)");
  const has = () => base.prepare('SELECT id, coins FROM accounts ORDER BY id').all().map((x) => `${x.id} ${x.coins}`);
  const rows = () => base.prepare("SELECT pid, d, bal, at FROM ledger WHERE kind = 'start' ORDER BY pid").all().map((x) => ({ ...x }));

  // (plan says which of the two it is, and changes nothing)
  r = await d.tool('plan', 'main', '--money', 'test');
  assert.deepEqual([r.code, /^MONEY {7}ON FOR A TEST: buying with REAL rupees/m.test(r.text), r.kept.money], [0, true, undefined], r.text);
  assert.deepEqual([d.config(), has()], [OFF, ['a 10', 'b 0', 'gone 0', 'had 200']]);

  d.calls.length = 0;
  r = await d.tool('update', 'main', '--money', 'test', '--go');
  assert.equal(r.code, 0, r.text);
  assert.deepEqual([d.config(), d.api().TEST_MODE.text, d.api().WORLD_MONEY.text, r.kept.money, d.asked.at(-1).money], [ON, 'true', 'test', 'test', true]);
  assert.deepEqual(has(), [`a ${10 + START_COINS}`, `b ${START_COINS}`, 'gone 0', 'had 200'], 'each once, and nobody who had them');
  const at = Math.floor(d.clock.at / 1000) * 1000;
  assert.deepEqual(rows(), [{ pid: 'a', d: START_COINS, bal: 10 + START_COINS, at }, { pid: 'b', d: START_COINS, bal: START_COINS, at }, { pid: 'had', d: 200, bal: 200, at: 1000 }]);
  // (money comes on after the last Worker is there: nobody can ask for a withdrawal that nothing answers)
  const order = d.calls.filter((c) => !c.reads).map((c) => (c.method === 'PUT' ? 'PUT' : c.body?.sql === MONEY_TEST ? 'on' : c.body?.sql === MONEY_OFF ? 'off' : '')).filter(Boolean);
  assert.deepEqual(order, ['off', 'PUT', 'PUT', 'PUT', 'PUT', 'on']);
  assert.match(r.text, /NOTE {8}buying answers "soon" until the owner puts the gateway's key in: the dashboard, Workers & Pages > wolf-world-api > Settings > Variables and Secrets, a Secret with the name TRANZUPI_KEY/);

  // without the word it stays: money is not even off for a moment, and nobody gets coins twice
  const then = rows();
  d.calls.length = 0;
  r = await d.tool('update', 'main', '--go');
  assert.equal(r.code, 0, r.text);
  assert.ok(!d.calls.some((c) => c.body?.sql === MONEY_OFF));
  assert.deepEqual([d.config(), rows(), r.kept.money, d.api().TEST_MODE.text], [ON, then, 'test', 'true']);
  assert.match((await d.tool('status')).text, /^ {3}money: ON FOR A TEST/m);
  assert.equal((await d.tool('health')).code, 0);
  assert.deepEqual(d.asked.at(-1), { look: true, money: true });

  // and back: the settings, the test mode and what the Worker has are what they were; the coins stay
  const rich = has();
  r = await d.tool('update', 'main', '--money', 'off', '--go');
  assert.equal(r.code, 0, r.text);
  assert.deepEqual([d.config(), d.api().TEST_MODE.text, r.kept.money, has()], [OFF, 'false', undefined, rich]);
  assert.deepEqual(Object.keys(d.api()).sort(), plain);
  assert.equal((await d.tool('update', 'main', '--go')).kept.money, undefined);
});

test('the gateway\'s key: never sent and never lost; status says whether it is there and where it goes', async (t) => {
  const d = await desk(t);
  assert.equal((await d.tool('up', 'main', '--money', 'test', '--go')).code, 0);
  assert.match((await d.tool('status')).text, /the gateway's key TRANZUPI_KEY: not there \(.*The owner puts it in by hand: the dashboard, Workers & Pages > wolf-world-api > Settings > Variables and Secrets/);
  d.owner();
  assert.match((await d.tool('status')).text, /the gateway's key TRANZUPI_KEY: is there, and stays there over an update/);
  for (const more of [[], ['--money', 'off'], ['--money', 'test']]) {
    d.calls.length = 0;
    const r = await d.tool('update', 'main', ...more, '--go');
    assert.equal(r.code, 0, r.text);
    assert.equal(d.api()[GATEWAY_KEY]?.text, 'a-key-of-the-owner', more.join(' '));
    assert.ok(!JSON.stringify(d.calls.map((c) => c.body ?? '')).includes('a-key-of-the-owner'));
    assert.doesNotMatch(r.text, /answers "soon"/);
  }
  assert.match((await d.tool('down')).text, /NOTE {8}the gateway's key goes with wolf-world-api/);
  // (what Cloudflare does not say is no "it is not there": nothing is put over it then)
  d.faults.denied = /\/secrets$/;
  const r = await d.tool('update', 'main', '--go');
  assert.equal(r.code, 1, r.text);
  assert.equal(d.api()[GATEWAY_KEY]?.text, 'a-key-of-the-owner');
});

test('status says what the robot did and what waits for it; down stops while an order of real rupees is open', async (t) => {
  const d = await desk(t);
  assert.equal((await d.tool('up', 'main', '--go')).code, 0);
  assert.doesNotMatch((await d.tool('status')).text, /robot|cups:|orders/, 'a world without money has none');
  assert.equal((await d.tool('update', 'main', '--money', 'test', '--go')).code, 0);
  assert.match((await d.tool('status')).text, /\n {3}the robot: has not worked yet \([^\n]*\)\n {3}cups: none\n {3}withdrawals that wait for more than 3 minutes: 0\n {3}orders of coins \(real rupees\): none\n/);
  const { base } = d.world();
  const at = d.clock.at;
  base.prepare("INSERT INTO accounts (id, pk, name, created, coins) VALUES ('a', 'a', 'P', 1000, 10)").run();
  base.prepare("INSERT INTO world_kit (k, v) VALUES ('robot', ?)").run(String(at - 7.5 * MIN));
  const cup = base.prepare("INSERT INTO cups (cid, name, kind, start, ends, entry, house, least, most, state, made) VALUES (?, 'C', 'knockout', 1, 0, 0, 0, 2, 8, ?, 1)");
  for (const [i, state] of ['open', 'open', 'done', 'paid', 'off'].entries()) cup.run(String(i).repeat(16), state);
  const ask = base.prepare("INSERT INTO withdrawals (wid, pid, upi, amount, state, created) VALUES (?, 'a', 'x@y', 5, ?, ?)");
  ask.run('w1', 'requested', at - 4 * MIN);
  ask.run('w2', 'requested', at - MIN);
  ask.run('w3', 'rejected', at - 9 * MIN);
  const order = base.prepare("INSERT INTO pay_orders (oid, pid, pack, coins, inr, vkey, url, state, created, expires, next_check, closed_at, paid_at) VALUES (?, 'a', 't1', 1, '1.00', 'v', '', ?, ?, ?, 0, ?, ?)");
  order.run('o1', 'paid', at, at, 0, at);
  order.run('o2', 'pending', at, at, at, 0);
  let r = await d.tool('status');
  assert.equal(r.code, 0, r.text);
  assert.match(r.text, /the robot: last at work 7 minutes ago \(/);
  assert.match(r.text, /\n {3}cups: 1 over and not paid yet, 1 called off, 2 open, 1 over and paid\n/);
  assert.match(r.text, /wait for more than 3 minutes: 1\n {3}orders of coins \(real rupees\): 1 closed, 1 paid\n/);

  // (paid and closed ones are named; nothing holds the world)
  r = await d.tool('down');
  assert.match(r.text, /NOTE {8}orders of coins for real rupees: 1 paid, 0 open\./);
  assert.doesNotMatch(r.text, /even-with-open-orders/);
  order.run('o3', 'failed', at, at, 0, 0);
  r = await d.tool('down');
  assert.deepEqual([r.code, /1 paid, 1 open[^]*with --go this stops as long as one is open/.test(r.text)], [0, true], r.text);
  d.calls.length = 0;
  r = await d.tool('down', '--go');
  assert.deepEqual([r.code, /nothing was taken away: an open one may still be paid/.test(r.text), d.changes()], [1, true, []], r.text);
  assert.equal((await d.tool('status')).code, 0, 'the world is whole');
  assert.match((await d.tool('status', '--even-with-open-orders')).text, /goes with down/);
  r = await d.tool('down', '--go', '--even-with-open-orders');
  assert.deepEqual([r.code, /NOTHING OF THE WORLD IS IN THE ACCOUNT ANY MORE/.test(r.text), d.world().base], [0, true, null], r.text);
});

test('what the tool may send for it, and no more', () => {
  const db = '00000000-0000-4000-8000-000000000001';
  const send = clientFor({ api: 'http://127.0.0.1:9', calls: callsOf({ account: ACCOUNT, db }), token: 'x', sleep: async () => {} });
  const at = (rest) => `/accounts/${ACCOUNT}${rest}`;
  const no = (method, path, body) => assert.throws(() => send.fits(method, path, body), /refused here, nothing was sent/, `${method} ${path}`);
  const upload = (change = () => {}, part = 'api') => {
    const metadata = settingsOf(part, {
      server: SERVER, database: db, origin: 'https://wolf-world-front.example.workers.dev', gate: 'g'.repeat(32), keys: newKeys(), share: 40, messages: 1, money: 'test', gateway: true, note: 'the test world, commit c0ffee000000',
      marks: [`commit-${COMMIT}`, `run-${'0'.repeat(16)}`, `keys-${'0'.repeat(16)}`],
    });
    change(metadata);
    return { metadata, module: 'x'.repeat(2000) };
  };
  const put = (part) => at(`/workers/scripts/wolf-world-${part}?excludeScript=true&bindings_inherit=strict`);
  assert.equal(send.fits('PUT', put('api'), upload()), undefined);
  no('PUT', put('api'), upload((m) => Object.assign(m.bindings.find((b) => b.name === GATEWAY_KEY), { type: 'secret_text', text: 'x' })));
  no('PUT', put('api'), upload((m) => m.bindings.push({ type: 'inherit', name: 'PAY_HOOK_SECRET' })));
  no('PUT', put('match'), upload((m) => m.bindings.push({ type: 'inherit', name: GATEWAY_KEY }), 'match'));
  assert.equal(settingsOf('match', { server: SERVER, database: db, origin: 'x', keys: newKeys(), money: 'test', gateway: true, note: '' }).bindings.some((b) => b.name === GATEWAY_KEY || b.name === 'TEST_MODE'), false);
  assert.equal(send.fits('GET', at('/workers/scripts/wolf-world-api/secrets')), undefined);
  for (const p of ['wolf-world-front/secrets', 'wolf-world-match/secrets', 'wa-api/secrets', 'wolf-world-api/secrets/TRANZUPI_KEY']) no('GET', at(`/workers/scripts/${p}`));
  for (const m of ['PUT', 'DELETE', 'PATCH']) no(m, at('/workers/scripts/wolf-world-api/secrets'), m === 'DELETE' ? undefined : {});
  for (const sql of [MONEY_TEST, MONEY_BACK, TEST_COINS]) assert.equal(send.fits('POST', at(`/d1/database/${db}/query`), { sql }), undefined);
  for (const sql of [`${TEST_COINS};`, TEST_COINS.replace(String(START_COINS), '9999'), MONEY_TEST.replace('10.00', '99.00')]) no('POST', at(`/d1/database/${db}/query`), { sql });
});

test('the words of --money, a kept file that says something else, and a commit without the robot', async (t) => {
  const d = await desk(t);
  assert.equal((await d.tool('up', 'main', '--go')).code, 0);
  const good = readFileSync(d.file, 'utf8');
  d.calls.length = 0;
  for (const argv of [['up', 'main', '--money', 'on'], ['up', 'main', '--money', ''], ['up', 'main', '--money'], ['status', '--money', 'test'], ['down', '--money', 'off']]) {
    const r = await d.tool(...argv);
    // (the word of a file in the place of a missing one: --money --file)
    assert.equal(r.code, 2, argv.join(' '));
  }
  writeFileSync(d.file, JSON.stringify({ ...JSON.parse(good), money: 'real' }));
  assert.match((await d.tool('update', 'main', '--go')).text, /is not as this tool wrote it: money/);
  writeFileSync(d.file, good);
  const r = await d.tool('update', 'old', '--money', 'test', '--go');
  assert.deepEqual([r.code, /no world\/cf_operator\.js/.test(r.text)], [1, true], r.text);
  assert.deepEqual(d.changes(), []);
  assert.equal((await d.tool('update', 'old', '--go')).code, 0, 'with money off it goes as before');
});

test('the settings of such a world are each as the panel keeps them, and small', () => {
  for (const [k, v] of Object.entries(MONEY_TEST_SETTINGS)) {
    assert.ok(SETTING_KEYS.includes(k), k);
    assert.deepEqual(checkSetting(k, v), { ok: true, value: v }, k);
    assert.equal(JSON.stringify(checkSetting(k, v).value), JSON.stringify(v), k);
  }
  assert.ok(FEATURES.every((k) => MONEY_TEST_SETTINGS.features[k] === true));
  assert.deepEqual(MONEY_TEST_SETTINGS.packs.map((p) => [p.id, p.coins, p.inr]), [['t1', 1, '1.00'], ['t10', 10, '10.00']]);
  assert.match(MONEY_TEST_SETTINGS.notice, /TEST COINS.*REAL MONEY/);
  assert.equal(Math.min(...FEES), 5);
  // what the check calls not on
  const cfg = { ...MONEY_TEST_SETTINGS };
  assert.deepEqual(notOn({ test_mode: true, cfg }), []);
  assert.deepEqual(notOn({ test_mode: false, cfg: { ...cfg, cups: false, features: { ...cfg.features, gift: false } } }), ['gift', 'cups', 'the test mode']);
  assert.deepEqual(notOn({ test_mode: true, cfg: { ...cfg, notice: '', packs: [{ id: 'x', coins: 100, inr: '100.00' }] } }), ['packs of 10 rupees at most', 'the notice that buying takes real money']);
  assert.deepEqual(notOn({ test_mode: true, cfg: { ...cfg, notes: false } }), ['the INBOX']);
  assert.equal(notOn({}).length, 9);
});

test('the clock of such a world comes every minute; without the switch only with wa-api\'s own crons', () => {
  const Day = makeDay(class {});
  const ctx = { storage: { sql: { exec: () => ({ toArray: () => [] }) } } };
  assert.deepEqual(new Day(ctx, { WORLD_CRONS: '["*/5 * * * *"]' }).crons, ['*/5 * * * *']);
  assert.deepEqual(new Day(ctx, { WORLD_CRONS: '["*/5 * * * *"]', WORLD_MONEY: 'test' }).crons, ['*/5 * * * *', '* * * * *']);
});

// ------------------------------------------------------------ the robot

beforeEach(() => clock.set());

/** wa-api with the database as the tool leaves it, and a match host behind it. */
function moneyWorld(vars = { WORLD_MONEY: 'test', TEST_MODE: 'true' }) {
  const w = cupWorld({}, vars);
  const { db } = w.env.DB;
  db.exec('DELETE FROM config');
  for (const sql of [...OWN_TABLES, MIGRATIONS_TABLE, MONEY_OFF, ...(vars.WORLD_MONEY ? [MONEY_TEST] : [])]) db.exec(sql);
  forgetSettings(w.env);
  w.robot = () => operate(w.env, Date.now());
  /** A minute of the world's clock. */
  w.minute = async () => (clock.add(MIN), w.robot());
  w.next = () => q(w.env, "SELECT cid, name, start, entry, kind, least, most, house, state FROM cups WHERE state IN ('open', 'set') AND start > ? ORDER BY start", Date.now());
  w.call = async (p, path) => {
    const req = new Request(`http://wa.test${path}`);
    await beforeCall(req, w.env);
    return (await get(w.env, p, path)).body;
  };
  return w;
}

test('without the switch the robot does nothing, and nothing is looked at', async () => {
  const w = moneyWorld({});
  assert.equal(await w.robot(), false);
  assert.equal(beforeCall(new Request('http://wa.test/v1/cups'), w.env), null);
  assert.equal(afterCall(new Request('http://wa.test/v1/match/report', { method: 'POST' }), w.env), null);
  assert.deepEqual([q(w.env, 'SELECT * FROM cups'), q(w.env, 'SELECT * FROM world_kit'), q(w.env, 'SELECT * FROM admin_log')], [[], [], []]);
});

test('the next three cups are always there: ten minutes apart, a free one and one with an entry by turns', async () => {
  const w = moneyWorld();
  const [a] = await players(w.env, 1);
  assert.equal(wallet(w.env, a).coins, START_COINS + defaults(w.env).signup_bonus, 'a new account has test coins');
  // whoever opens the cups finds them, though the clock has not come yet
  const { list } = await w.call(a, '/v1/cups');
  assert.deepEqual(list.map((c) => [c.name, c.entry, c.kind, c.least, c.most, (c.start - Date.now()) / MIN]), [
    [ROBOT.names.free, 0, 'knockout', 2, 8, 10], [ROBOT.names.entry, 10, 'knockout', 2, 8, 20], [ROBOT.names.free, 0, 'knockout', 2, 8, 30],
  ]);
  // (again at once: it is not its turn, and two of it at the same moment make nothing twice)
  assert.equal(await w.robot(), false);
  assert.equal(q1(w.env, 'SELECT COUNT(*) AS n FROM cups').n, 3);
  // an hour of it: never more than three to come, never a gap, by turns
  for (let i = 0; i < 60; i++) {
    assert.equal(await w.minute(), true);
    const next = w.next();
    assert.equal(next.length, 3, `minute ${i}`);
    assert.ok(next[0].start - Date.now() <= 10 * MIN, `minute ${i}`);
    for (const k of [1, 2]) assert.deepEqual([next[k].start - next[k - 1].start, next[k].entry !== next[k - 1].entry], [10 * MIN, true]);
  }
  // those that nobody came to are called off, and are not in the way of the others
  assert.equal(q1(w.env, "SELECT COUNT(*) AS n FROM cups WHERE state = 'off' AND why = 'few'").n, 6);
  assert.equal((await w.call(a, '/v1/cups')).list.length, 3, 'only the next three');
  audit(w.env);
});

test('a night nobody plays: one minute later the list is as it should be, and one cup with a sign-up stays on it', async () => {
  const w = moneyWorld();
  const [a] = await players(w.env, 1);
  await w.robot();
  const [, paid] = w.next();
  assert.equal((await w.do(a, paid.cid, 'join')).status, 200);
  const had = coins(w.env, a);
  clock.add(9 * 60 * MIN);
  const { list } = await w.call(a, '/v1/cups');
  assert.deepEqual(list.map((c) => [c.phase, c.entry]), [['sign', 0], ['sign', 10], ['sign', 0], ['off', 10]].map(([p, e], i) => [i === 0 ? 'check' : p, e]));
  assert.equal(coins(w.env, a), had + 10, 'nobody else came: his entry is back');
  audit(w.env);
});

test('everybody was in and closed the app before the start: whoever comes back first finds the cup called off, and both entries are back', async () => {
  // (who comes first: a phone with that cup's page, one with the list, or the world's own clock)
  const first = {
    page: (w, a, cid) => w.call(a, `/v1/cup/${cid}`),
    list: (w, a) => w.call(a, '/v1/cups'),
    clock: async (w) => (await overdue(w.env, Date.now()), await sweepCups(w.env, Date.now())),
  };
  for (const [who, comes] of Object.entries(first)) {
    for (const closed of [false, true]) {
      clock.set();
      const w = moneyWorld();
      const pair = await players(w.env, 2);
      await w.robot();
      const cup = w.next().find((c) => c.entry === 10);
      const had = pair.map((p) => wallet(w.env, p));
      await w.join(cup.cid, ...pair);
      while (Date.now() < cup.start - 10 * MIN) await w.minute();
      await w.check(cup.cid, ...pair);
      if (closed) while (w.cup(cup.cid).state === 'open') await w.minute();
      assert.equal(w.cup(cup.cid).state, closed ? 'set' : 'open');
      // (three minutes are not too late: a clock that hangs a little still begins it)
      clock.set(cup.start + ROBOT.gone);
      await overdue(w.env, Date.now());
      assert.notEqual(w.cup(cup.cid).state, 'off', who);
      clock.set(cup.start + 8 * 60 * MIN);
      await comes(w, pair[1], cup.cid);
      assert.deepEqual([w.cup(cup.cid).state, w.games(cup.cid).length], ['off', 0], who);
      assert.deepEqual(pair.map((p) => wallet(w.env, p)), had, who);
      await w.minute();
      assert.deepEqual(pair.map((p) => coins(w.env, p)), had.map((x) => x.coins), 'once');
      assert.deepEqual(q(w.env, "SELECT user, COUNT(*) AS n FROM admin_log WHERE action = 'cup_off' AND target = ? GROUP BY user", cup.cid), [{ user: 'world', n: 1 }]);
      audit(w.env);
    }
  }
});

test('a whole cup with an entry, two players: sign-up, check-in, their match, and the winner has his coins', async () => {
  const w = moneyWorld();
  const pair = await players(w.env, 2);
  const by = new Map(pair.map((p) => [p.id, p]));
  await w.robot();
  const cup = w.next().find((c) => c.entry === 10);
  const before = pair.map((p) => wallet(w.env, p));
  await w.join(cup.cid, ...pair);
  assert.deepEqual(pair.map((p) => coins(w.env, p)), before.map((b) => b.coins - 10));
  while (Date.now() < cup.start - 10 * MIN) await w.minute();
  await w.check(cup.cid, ...pair);
  while (Date.now() < cup.start) await w.minute();
  await w.page(pair[0], cup.cid);
  const [g] = w.games(cup.cid);
  assert.equal(g.state, 'call');
  // the match server's report, as wa-api gets it, with what cf_api.js does after it
  for (const p of pair) await w.door(p, g.gid);
  await w.door(pair[0], g.gid);
  clock.add(6 * MIN);
  const winner = by.get(g.b);
  assert.equal((await w.report(g.gid, { win: 1 })).applied, true);
  assert.equal(w.cup(cup.cid).state, 'done', 'the places stand, and wait for a yes');
  await afterCall(new Request('http://wa.test/v1/match/report', { method: 'POST' }), w.env);
  assert.equal(w.cup(cup.cid).state, 'paid');
  const at = pair.indexOf(winner);
  assert.deepEqual(wallet(w.env, winner), { deposit: before[at].deposit - 10, coins: before[at].coins - 10 + 18, win_coins: 18 }, 'both entries without the game\'s 10 %, as diamonds');
  assert.equal(coins(w.env, pair[1 - at]), before[1 - at].coins - 10);
  assert.deepEqual(w.book(cup.cid), { in: 20, house: 2, prize: 18 });
  // (once: the robot's own turn a minute later changes nothing of it)
  await w.minute();
  assert.equal(coins(w.env, winner), before[at].coins + 8);
  assert.deepEqual(q(w.env, "SELECT user, action FROM admin_log WHERE action = 'cup_pay'"), [{ user: 'world', action: 'cup_pay' }]);
  assert.equal((await w.call(winner, '/v1/cups')).list.find((c) => c.cid === cup.cid).place, 1);
  audit(w.env);

  // and what he won he asks to be paid out: a minute later it is answered, and the diamonds are back
  const ask = await post(w.env, winner, '/v1/withdraw', { upi: 'some.body@okbank', amount: 10, op: 'a-press-of-his-own-1' });
  assert.equal(ask.status, 200, JSON.stringify(ask.body));
  assert.equal(wallet(w.env, winner).win_coins, 8);
  clock.add(30 * SEC);
  await w.robot();
  assert.equal(q1(w.env, 'SELECT state FROM withdrawals').state, 'requested', 'not at once');
  await w.minute();
  await w.minute();
  const back = q1(w.env, 'SELECT state, note, by FROM withdrawals');
  assert.deepEqual(back, { state: 'rejected', note: 'TEST WORLD: NOTHING IS PAID OUT. YOUR DIAMONDS ARE BACK', by: 'world' });
  assert.deepEqual([wallet(w.env, winner).win_coins, coins(w.env, winner)], [18, before[at].coins + 8]);
  const { body } = await get(w.env, winner, '/v1/tx');
  assert.ok(JSON.stringify(body).includes(ROBOT.note), 'he reads why');
  await w.minute();
  assert.equal(q1(w.env, "SELECT COUNT(*) AS n FROM ledger WHERE kind = 'withdraw_back'").n, 1);
  audit(w.env);
});

test('two fresh phones: a paid room for 5 by its code, joined and left; a coin that was bought can be given', async () => {
  const w = moneyWorld();
  const [a, b] = await players(w.env, 2);
  const cfg = await settings(w.env, Date.now());
  assert.ok(cfg.fees.includes(5) && cfg.withdraw_amounts[0] === 5);
  const r = await post(w.env, a, '/v1/t/create', { code: '123456', name: 'ROOM', size: 1, fee: 5, app: 'unity' });
  assert.equal(r.status, 200, JSON.stringify(r.body));
  assert.equal((await post(w.env, b, `/v1/t/${r.body.tid}/join`, { app: 'unity' })).status, 200);
  assert.equal((await post(w.env, b, `/v1/t/${r.body.tid}/leave`)).status, 200);
  assert.equal((await post(w.env, a, `/v1/t/${r.body.tid}/cancel`)).status, 200);
  assert.deepEqual([a, b].map((p) => coins(w.env, p)), [210, 210]);
  // (test coins are nobody's to give: only what was bought is, by the game's own rule)
  const gift = (n) => post(w.env, a, '/v1/gift', { to: b.id, amount: 1, op: `a-gift-of-one-coin-${n}` });
  const no = await gift(1);
  assert.notEqual(no.status, 200);
  assert.notEqual(no.body.err, 'off');
  // (the smallest pack through the gateway's stand-in: his phone asks for the order again until it is paid)
  await buyCoins(w.env, a, 't1');
  assert.equal(coins(w.env, a), 211);
  const yes = await gift(2);
  assert.equal(yes.status, 200, JSON.stringify(yes.body));
  assert.deepEqual([a, b].map((p) => coins(w.env, p)), [210, 211]);
  audit(w.env);
});

test('buying there: "soon" without the key; a webhook of an order nobody here knows changes nothing', async () => {
  const w = moneyWorld();
  const [a] = await players(w.env, 1);
  const r = await post(w.env, a, '/v1/buy', { pack: 't1' });
  assert.deepEqual([r.status, r.body.err], [501, 'soon']);
  // (so the live game answers for an order of this world, whose webhook goes there: src/pay.js webhook)
  w.env.TRANZUPI_KEY = 'x'.repeat(20);
  const was = w.dump();
  assert.equal(await (await worker.fetch(new Request('http://wa.test/v1/status'), w.env)).json().then((x) => x.test_mode), true);
  const res = await worker.fetch(new Request('http://wa.test/api/payment-webhook', { method: 'POST', body: `status=SUCCESS&order_id=WA${'B'.repeat(24)}`, headers: { 'content-type': 'application/x-www-form-urlencoded' } }), w.env);
  assert.deepEqual([res.status, await res.text()], [200, 'OK']);
  assert.equal(w.dump(), was);
});
