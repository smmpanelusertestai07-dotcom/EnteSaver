// A change whose answer got lost on the way (page.mjs lose: the server did it, the page heard
// nothing), pressed again in the panel. Pressed again in the same sheet, nothing is done twice. After
// the page was loaded again (a phone does that by itself) the panel knows nothing of the first press:
// it asks the audit log, and says that the same coins were added before. And a new change of
// something that was changed since is really done, never taken for the lost one.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { after, before, describe, test } from 'node:test';
import { MIN, Player, T0, audit, clock, give, hello, legacyGift, makeKeys, q, q1, wallet } from '../../test/helpers.mjs';
import { adminEnv, loggedIn, logRows, newOp } from './helpers.mjs';
import { openPage } from './page.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(12);
});
after(() => clock.restore());

let ips = 0;
async function player(env, name) {
  const p = new Player(name, { ip: `198.51.100.${(++ips % 200) + 1}` });
  assert.equal((await hello(env, p)).status, 200);
  return p;
}
const freshEnv = () => {
  clock.set(T0);
  return adminEnv({ TEST_MODE: 'false' }, { signup_bonus: 0 });
};
const coins = (env, p) => wallet(env, p).deposit;
// the next answer of that call is lost
const loseNext = (page, call) => {
  page.lose = (name, method) => {
    if (method !== 'POST' || name !== call) return false;
    page.lose = null;
    return true;
  };
};
const says = (page) => page.text(page.sheet());

async function fillAdd(page, amount, reason) {
  await page.press('ADD');
  page.type('AMOUNT', String(amount));
  page.type('REASON', reason);
  await page.press('REVIEW');
}

describe('ADD whose answer got lost', () => {
  test('pressed again in the same sheet: added once', async () => {
    const env = freshEnv();
    const p = await player(env, 'Same sheet');
    const page = await openPage(env, await loggedIn(env), `#/user/${p.id}`);
    await fillAdd(page, 100, 'prize');
    loseNext(page, 'user/coins');
    await page.press('YES, ADD');
    assert.match(says(page), /No answer from the server.*nothing is done twice/);
    await page.press('YES, ADD');
    assert.ok(!page.sheet());
    assert.match(page.toast(), /already/);
    assert.equal(coins(env, p), 100);
    assert.equal(logRows(env, 'coins_add').length, 1);
    audit(env);
  });

  test('after the page was loaded again: the review tells of the first one, and only a clear YES adds once more', async () => {
    const env = freshEnv();
    const p = await player(env, 'Loaded again');
    const b = await loggedIn(env);
    const lost = await openPage(env, b, `#/user/${p.id}`);
    await fillAdd(lost, 100, 'prize');
    loseNext(lost, 'user/coins');
    await lost.press('YES, ADD');
    assert.equal(coins(env, p), 100, 'the server did it');

    clock.add(3 * MIN);
    const page = await openPage(env, b, `#/user/${p.id}`);
    await fillAdd(page, 100, 'Prize'); // (typed a little differently: the same ADD all the same)
    assert.match(says(page), /The same ADD was made 3 min ago by owner: “prize”/);
    assert.deepEqual(page.names(), ['BACK', 'YES, ADD ONCE MORE']);
    assert.equal(coins(env, p), 100, 'nothing yet');
    await page.press('YES, ADD ONCE MORE');
    assert.ok(!page.sheet());
    assert.equal(coins(env, p), 200, 'asked for and done');
    assert.equal(logRows(env, 'coins_add').length, 2);

    // another amount, another player, or half a day later: no word about it
    await fillAdd(page, 50, 'prize');
    assert.doesNotMatch(says(page), /The same ADD/);
    const other = await player(env, 'Other');
    const page2 = await openPage(env, b, `#/user/${other.id}`);
    await fillAdd(page2, 100, 'prize');
    assert.doesNotMatch(says(page2), /The same ADD/);
    clock.add(12 * 60 * MIN + MIN);
    await b.login();
    const page3 = await openPage(env, b, `#/user/${p.id}`);
    await fillAdd(page3, 100, 'prize');
    assert.doesNotMatch(says(page3), /The same ADD/);
    audit(env);
  });

  test('on the same page, but in a new sheet: once more is really once more, and a lost answer of that adds nothing twice either', async () => {
    const env = freshEnv();
    const p = await player(env, 'New sheet');
    const page = await openPage(env, await loggedIn(env), `#/user/${p.id}`);
    await fillAdd(page, 7, 'prize');
    loseNext(page, 'user/coins');
    await page.press('YES, ADD');
    await page.press('BACK');
    await page.press('CANCEL');
    assert.ok(!page.sheet());
    await fillAdd(page, 7, 'prize');
    assert.match(says(page), /The same ADD was made just now by owner/);
    loseNext(page, 'user/coins');
    await page.press('YES, ADD ONCE MORE');
    assert.equal(coins(env, p), 14);
    await page.press('YES, ADD ONCE MORE');
    assert.ok(!page.sheet());
    assert.equal(coins(env, p), 14, 'the retry of the second one added nothing');
    audit(env);
  });

  test('MINUS the same way', async () => {
    const env = freshEnv();
    const p = await player(env, 'Minus');
    give(env, p, 100);
    const b = await loggedIn(env);
    const minus = async (page) => {
      await page.press('MINUS');
      page.type('AMOUNT', '30');
      page.type('REASON', 'a mistake');
      await page.press('REVIEW');
    };
    const lost = await openPage(env, b, `#/user/${p.id}`);
    await minus(lost);
    loseNext(lost, 'user/coins');
    await lost.press('YES, MINUS');
    const page = await openPage(env, b, `#/user/${p.id}`);
    await minus(page);
    assert.match(says(page), /The same MINUS was made just now by owner: “a mistake”/);
    await page.press('BACK');
    await page.press('CANCEL');
    assert.equal(coins(env, p), 70);
    audit(env);
  });
});

describe('BONUS TO ALL whose answer got lost', () => {
  test('after the page was loaded again: the review tells of the first one', async () => {
    const env = freshEnv();
    const list = [await player(env, 'One'), await player(env, 'Two')];
    const b = await loggedIn(env);
    const bonus = async (page) => {
      await page.press('GIVE A BONUS');
      page.type('COINS FOR EACH PLAYER', '10');
      page.type('REASON (PLAYERS READ IT)', 'Diwali');
      page.sheet().querySelector('input[type=checkbox]').checked = false; // (every player, even one who had it)
      await page.press('REVIEW');
    };
    const lost = await openPage(env, b, '#/home');
    await bonus(lost);
    loseNext(lost, 'bonus');
    await lost.press('YES, GIVE IT');
    assert.deepEqual(list.map((p) => coins(env, p)), [10, 10]);
    clock.add(2 * MIN);
    const page = await openPage(env, b, '#/home');
    await bonus(page);
    assert.match(says(page), /The same bonus was given 2 min ago by owner: “Diwali”/);
    assert.deepEqual(list.map((p) => coins(env, p)), [10, 10], 'nothing yet');
    await page.press('YES, GIVE IT ONCE MORE');
    assert.deepEqual(list.map((p) => coins(env, p)), [20, 20], 'asked for and done');
    audit(env);
  });
});

describe('the same coins added by another press meanwhile', () => {
  test('ADD: refused in its own batch, and the panel asks once more', async () => {
    const env = freshEnv();
    const p = await player(env, 'Two phones');
    const b = await loggedIn(env);
    const helper = await loggedIn(env, 'helper', { ip: '203.0.113.9' });
    const page = await openPage(env, b, `#/user/${p.id}`);
    await fillAdd(page, 100, 'prize');
    assert.doesNotMatch(says(page), /The same ADD/);
    // (the first press, still on its way when the review was shown; or another admin's)
    const body = { id: p.id, action: 'add', wallet: 'deposit', amount: 100, reason: 'prize' };
    assert.equal((await helper.post('user/coins', { ...body, op: newOp(), seen: 0 })).status, 200);
    await page.press('YES, ADD');
    assert.equal(coins(env, p), 100, 'not a second time without a word');
    assert.match(says(page), /The same ADD was made just now by helper: “prize”/);
    assert.match(says(page), /COINS 100 → 200/, 'what the player has now');
    await page.press('YES, ADD ONCE MORE');
    assert.ok(!page.sheet());
    assert.equal(coins(env, p), 200);

    // the API: seen 0 or an older row: refused, with the newest one; the newest: done; another
    // amount or wallet, or no seen at all: not asked about
    const last = logRows(env, 'coins_add').at(-1);
    for (const seen of [0, last.n - 1]) {
      const r = await b.post('user/coins', { ...body, op: newOp(), seen });
      assert.deepEqual([r.status, r.body.err, r.body.n, r.body.by, r.body.reason, r.body.at], [409, 'twice', last.n, 'owner', 'prize', last.at]);
    }
    assert.equal((await b.post('user/coins', { ...body, op: newOp(), seen: last.n })).status, 200);
    assert.equal((await b.post('user/coins', { ...body, amount: 99, op: newOp(), seen: 0 })).status, 200);
    assert.equal((await b.post('user/coins', { ...body, op: newOp() })).status, 200);
    assert.equal((await b.post('user/coins', { ...body, action: 'minus', op: newOp(), seen: 0 })).status, 200);
    for (const seen of [-1, 1.5, '3', null]) assert.equal((await b.post('user/coins', { ...body, op: newOp(), seen })).status, 400);
    assert.equal(coins(env, p), 399);
    audit(env);
  });

  test('BONUS TO ALL: the same; only with ONLY PLAYERS WHO NEVER GOT IT and the same reason is it no second one', async () => {
    const env = freshEnv();
    const a = await player(env, 'One');
    const b = await loggedIn(env);
    const give1 = (x) => b.post('bonus', { amount: 10, wallet: 'deposit', reason: 'Holi', once: false, expect: 1, op: newOp(), ...x });
    assert.equal((await give1({ seen: 0 })).status, 200);
    const r = await give1({ seen: 0 });
    assert.deepEqual([r.status, r.body.err, r.body.by, r.body.reason], [409, 'twice', 'owner', 'Holi']);
    assert.equal((await give1({ seen: r.body.n })).status, 200);
    assert.equal(coins(env, a), 20);
    // a new player: the ones who had it are left out, so it is given without a question
    const c = await player(env, 'New');
    assert.equal((await give1({ once: true, reason: 'holi', seen: 0 })).status, 200);
    assert.deepEqual([coins(env, a), coins(env, c)], [20, 10]);
    // (another reason would pay everybody a second time)
    assert.equal((await give1({ once: true, reason: 'Holi 2', expect: 2, seen: 0 })).body.err, 'twice');
    const page = await openPage(env, b, '#/home');
    await page.press('GIVE A BONUS');
    page.type('COINS FOR EACH PLAYER', '10');
    page.type('REASON (PLAYERS READ IT)', 'HOLI');
    const d = await player(env, 'Newer');
    await page.press('REVIEW');
    assert.doesNotMatch(says(page), /The same bonus/);
    await page.press('YES, GIVE IT');
    assert.deepEqual([coins(env, a), coins(env, c), coins(env, d)], [20, 10, 10]);
    // a player who came in between: the number is asked about again, and what was given before is
    // still said
    await page.press('GIVE A BONUS');
    page.type('COINS FOR EACH PLAYER', '10');
    page.type('REASON (PLAYERS READ IT)', 'Holi evening');
    await page.press('REVIEW');
    assert.match(says(page), /PLAYERS 3 .*The same bonus was given just now by owner: “HOLI”/);
    const f = await player(env, 'Newest');
    await page.press('YES, GIVE IT ONCE MORE');
    assert.match(says(page), /PLAYERS 4 .*The same bonus was given just now by owner: “HOLI”.*Now 4 players would get it/);
    await page.press('YES, GIVE IT ONCE MORE');
    assert.ok(!page.sheet());
    assert.deepEqual([a, c, d, f].map((x) => coins(env, x)), [30, 20, 20, 10]);
    audit(env);
  });
});

describe('REVERSE of a part of a gift whose answer got lost', () => {
  test('the same part once more, in a new sheet, is really given back', async () => {
    const env = freshEnv();
    const a = await player(env, 'Giver');
    const f = await player(env, 'Friend');
    give(env, a, 10);
    legacyGift(env, a, f, 10, newOp());
    const page = await openPage(env, await loggedIn(env), '#/gifts');
    const part = async () => {
      await page.press('REVERSE');
      page.type('AMOUNT', '5');
      page.type('REASON', 'half of it');
      page.type('TYPE THE NAME', 'Friend');
      await page.press('REVERSE');
    };
    loseNext(page, 'gifts/back');
    await part();
    assert.deepEqual([coins(env, a), coins(env, f)], [5, 5]);
    await page.press('CANCEL');
    await part();
    assert.ok(!page.sheet());
    assert.deepEqual([coins(env, a), coins(env, f)], [10, 0]);
    audit(env);
  });
});

describe('a change of something that was changed since is a new one', () => {
  const inForce = (env, key) => q1(env, 'SELECT v FROM config WHERE k = ?', key)?.v ?? null;
  const card = (page, title) => [...page.doc.querySelectorAll('.set')].find((x) => page.text(x).startsWith(title));

  async function maintenance(page, text) {
    await page.press('CHANGE', card(page, 'MAINTENANCE'));
    const box = page.sheet().querySelector('input[type=checkbox]');
    if (box) {
      box.checked = true;
      box.dispatchEvent({ type: 'change' });
    }
    const area = page.sheet().querySelector('textarea') ?? page.sheet().querySelector('input:not([type=checkbox])');
    area.value = text;
    area.dispatchEvent({ type: 'input' });
    await page.press('REVIEW');
    await page.press('YES, SAVE');
    assert.ok(!page.sheet(), 'saved');
  }
  async function reset(page) {
    await page.press('CHANGE', card(page, 'MAINTENANCE'));
    await page.press('RESET TO DEFAULT');
  }

  test('RESET: lost, the setting set again, RESET again: the default is in force', async () => {
    const env = freshEnv();
    const page = await openPage(env, await loggedIn(env), '#/settings');
    await maintenance(page, 'Back at 6 pm.');
    await reset(page);
    loseNext(page, 'settings/reset');
    await page.press('YES, RESET');
    assert.match(says(page), /No answer from the server/);
    assert.equal(inForce(env, 'maintenance'), null, 'the server did it');
    await page.press('CANCEL');
    await maintenance(page, 'Back at 8 pm.');
    assert.equal(inForce(env, 'maintenance'), '"Back at 8 pm."');
    await reset(page);
    await page.press('YES, RESET');
    assert.equal(inForce(env, 'maintenance'), null, 'reset, not taken for the first one');
    assert.match(page.toast(), /back to its default/);
  });

  test('RESET pressed again after another admin changed the setting: the page tells what is in force, not what was asked', async () => {
    const env = freshEnv();
    const page = await openPage(env, await loggedIn(env), '#/settings');
    const helper = await loggedIn(env, 'helper', { ip: '203.0.113.9' });
    await maintenance(page, 'Back at 6 pm.');
    await reset(page);
    loseNext(page, 'settings/reset');
    await page.press('YES, RESET');
    assert.equal((await helper.post('settings', { key: 'maintenance', value: 'Back at 9 pm.', op: newOp() })).status, 200);
    await page.press('YES, RESET');
    assert.ok(!page.sheet());
    assert.doesNotMatch(page.toast(), /is back to its default/);
    assert.match(page.toast(), /changed since/);
    assert.match(page.text(card(page, 'MAINTENANCE')), /Back at 9 pm/, 'the page shows it');
    // the API's own answers: the value in force, whatever was asked
    const op = newOp();
    const b = await loggedIn(env, 'third', { ip: '203.0.113.10' });
    assert.deepEqual((await b.post('settings', { key: 'notice', value: 'one', op })).body, { ok: true, again: false, value: 'one' });
    assert.deepEqual((await b.post('settings', { key: 'notice', value: 'two', op: newOp() })).body, { ok: true, again: false, value: 'two' });
    assert.deepEqual((await b.post('settings', { key: 'notice', value: 'one', op })).body, { ok: true, again: true, value: 'two', other: true });
  });

  test('BLOCK: lost, UNBLOCK, BLOCK again with the same reason: the player is blocked', async () => {
    const env = freshEnv();
    const p = await player(env, 'Blocked');
    const b = await loggedIn(env);
    const page = await openPage(env, b, `#/user/${p.id}`);
    const block = async () => {
      await page.press('BLOCK');
      page.type('REASON', 'cheats');
      page.type("TYPE THE PLAYER'S NAME", 'Blocked');
      await page.press('YES, BLOCK');
    };
    const state = () => q1(env, 'SELECT blocked FROM accounts WHERE id = ?', p.id).blocked;
    loseNext(page, 'user/block');
    await block();
    assert.equal(state(), 1);
    await page.press('CANCEL');
    assert.ok(page.names().includes('UNBLOCK'), 'the page was loaded again: it shows what the server did');
    await page.press('UNBLOCK', page.doc.querySelector('.acts'));
    await page.press('YES, UNBLOCK');
    assert.equal(state(), 0);
    await block();
    assert.ok(!page.sheet());
    assert.equal(state(), 1, 'blocked, not only said so');
    assert.match(page.toast(), /^Blocked:/);
    // another admin's UNBLOCK between a lost BLOCK and its retry: the page says how the player stands
    await page.press('UNBLOCK', page.doc.querySelector('.acts'));
    await page.press('YES, UNBLOCK');
    loseNext(page, 'user/block');
    await block();
    assert.equal((await b.post('user/unblock', { id: p.id, reason: '', op: newOp() })).status, 200);
    await page.press('YES, BLOCK');
    assert.match(page.toast(), /somebody pressed UNBLOCK: the player is not blocked now/);
    assert.equal(state(), 0);
    // the API: a retry of an old BLOCK tells how the player stands now
    const op = newOp();
    const other = await player(env, 'Two');
    assert.deepEqual((await b.post('user/block', { id: other.id, reason: 'x', confirm: 'Two', op })).body, { ok: true, again: false, state: 'blocked' });
    assert.equal((await b.post('user/unblock', { id: other.id, reason: '', op: newOp() })).status, 200);
    assert.deepEqual((await b.post('user/block', { id: other.id, reason: 'x', confirm: 'Two', op })).body, { ok: true, again: true, state: 'open' });
  });

  test('GIFT SWITCHES: lost, switched back, switched on again: they are on', async () => {
    const env = freshEnv();
    const p = await player(env, 'Switches');
    const page = await openPage(env, await loggedIn(env), `#/user/${p.id}`);
    const set = async (on) => {
      await page.press('GIFT SWITCHES');
      page.sheet().querySelector('input[type=checkbox]').checked = on;
      page.type('REASON', 'asked to');
      await page.press('SAVE');
    };
    const bits = () => q1(env, 'SELECT gift_block FROM accounts WHERE id = ?', p.id).gift_block;
    loseNext(page, 'user/gift_block');
    await set(true);
    assert.equal(bits(), 1);
    await page.press('CANCEL');
    await set(false);
    assert.equal(bits(), 0);
    await set(true);
    assert.ok(!page.sheet());
    assert.equal(bits(), 1);
  });
});

test('BAN, LIFT, BAN again with the same words: banned; a retry of a ban lifted since says so', async () => {
  const env = freshEnv();
  const p = await player(env, 'Rude');
  const b = await loggedIn(env);
  const page = await openPage(env, b, `#/report/${p.id}`);
  const holds = () => q1(env, 'SELECT COUNT(*) AS n FROM player_bans WHERE account = ? AND lifted = 0', p.id).n;
  const ban = async () => {
    await page.press('BAN');
    page.type('NOTE', 'insults');
    await page.press('REVIEW');
    await page.press('YES, BAN');
  };
  loseNext(page, 'reports/ban');
  await ban();
  assert.equal(holds(), 1);
  await page.press('BACK');
  await page.press('CANCEL');
  await page.press('BANS 1');
  await page.press('LIFT');
  await page.press('YES, LIFT');
  assert.equal(holds(), 0);
  await ban();
  assert.ok(!page.sheet());
  assert.equal(holds(), 1, 'banned, not only said so');
  assert.match(page.toast(), /^Banned until/);
  // (the owner reads the time the ban ends as it is stored, not as the retry would make it)
  const op = newOp();
  const body = { target: p.id, days: 7, reason: 'abuse_chat', note: 'again', op };
  const first = await b.post('reports/ban', body);
  clock.add(5 * MIN);
  assert.deepEqual((await b.post('reports/ban', body)).body, { ok: true, again: true, until: first.body.until, reports: 0 });
  q(env, 'UPDATE player_bans SET lifted = 1 WHERE op = ?', op);
  assert.deepEqual((await b.post('reports/ban', body)).body, { ok: true, again: true, until: first.body.until, reports: 0, lifted: true });
});

test('every sheet that changes something says whether it can be done twice', () => {
  // A change that only sets a state starts anew with each sheet (fresh); every other one keeps its op
  // until it is answered. A new sheet has to be put on one side here, knowing which.
  const js = readFileSync(new URL('../ui/panel.js', import.meta.url), 'utf8');
  const keyed = [...js.matchAll(/changeSheet\(\{([\s\S]*?)\n {4}\}\);/g)].map((m) => ({
    key: /\n {6}key: [`']([a-z_]+)/.exec(m[1])[1], fresh: /\n {6}fresh: true,/.test(m[1]),
  }));
  assert.ok(keyed.length > 18, `the sheets were read (${keyed.length})`);
  const names = (on) => keyed.filter((x) => x.fresh === on).map((x) => x.key).sort();
  assert.deepEqual(names(true), ['block', 'clear', 'crash', 'gift_block', 'logout_all', 'reset', 'set', 'unblock']);
  assert.deepEqual(names(false), ['ban', 'bonus', 'bounced', 'claim', 'coins', 'credit', 'cup', 'cup_make', 'delete', 'gift_back', 'lift', 'refund', 'refunded', 'settled', 'ticket', 'wd']);
});
