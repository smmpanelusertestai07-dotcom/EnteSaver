// SETTINGS and a reported player's page as the owner sees them (page.mjs: ui/panel.js against the
// Worker's own API): what a coin pack does to WITHDRAW on every phone, and what a BAN does not do to a
// paid room its player is in, with what does it. (The words of the other settings: panel.test.mjs.)
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { after, before, test } from 'node:test';
import { SETTINGS_TTL } from '../../src/config.js';
import { COIN_INR } from '../src/runtime.js';
import { T0, audit, challenge, clock, give, makeKeys, players, q, q1, setCfg, startWith } from '../../test/helpers.mjs';
import { adminEnv, loggedIn, newOp } from './helpers.mjs';
import { openPage } from './page.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(8);
});
after(() => clock.restore());

const row = (page, key) => page.doc.getElementById(`set-${key}`);
const OFF = 'A pack sells a coin for less than ₹1: every phone has turned WITHDRAW off.';

test('a coin costs what a diamond pays out: the rule is the one every phone follows', () => {
  // (Unity ServerApi.Config.cs PricedRight, ClosedWhy; scripts/server_api.gd priced_right, closed_why)
  const at = (f) => readFileSync(new URL(`../../../${f}`, import.meta.url), 'utf8');
  assert.match(at('Unity/Assets/WolfArena/Scripts/Server/ServerApi.cs'), new RegExp(`public const long DIAMOND_INR = ${COIN_INR};`));
  assert.match(at('Unity/Assets/WolfArena/Scripts/Server/ServerApi.Config.cs'), /if \(what == "withdraw" && !WithdrawPriced\(\)\)\s+return OFF_TEXT\["withdraw"\];/);
  assert.match(at('scripts/server_api.gd'), new RegExp(`\\nconst DIAMOND_INR := ${COIN_INR}\\n`));
});

test('COIN PACKS: the editor refuses a pack that sells a coin for less than Rs 1 where it is typed, and sends nothing; Rs 1 a coin is saved', async () => {
  clock.set(T0);
  const env = adminEnv({ TEST_MODE: 'false' }, { packs: [{ id: 'p10', coins: 10, inr: '10.00' }] });
  const page = await openPage(env, await loggedIn(env), '#/settings?key=packs');
  assert.match(page.text(row(page, 'packs')), /The packs BUY COINS sells: an id, its COINS and its price, ₹1 a coin or more\./);
  await page.press('CHANGE', row(page, 'packs'));
  page.type('COINS', '11');
  await page.press('REVIEW');
  assert.match(page.text(page.sheet()), /A coin costs ₹1 or more: with a cheaper one every phone turns WITHDRAW off\./);
  // (the sentence stands under the pack's whole row, not in the third of it the price has; the price names it)
  const say = [...page.sheet().querySelectorAll('.field-err')].find((e) => !e.hidden);
  const price = [...page.sheet().querySelector('.pack-ed').querySelectorAll('input')].at(-1);
  assert.deepEqual([say.parentNode.className, price.getAttribute('aria-invalid'), price.getAttribute('aria-describedby')], ['pack-ed', 'true', say.id]);
  assert.match(readFileSync(new URL('../ui/panel.css', import.meta.url), 'utf8'), /\n\.pack-ed > \.field-err \{\n {2}grid-column: 1 \/ -1;\n\}/);
  assert.ok(!page.names().includes('YES, SAVE'), 'no way on');
  assert.deepEqual(page.calls.filter((c) => c.method === 'POST'), []);
  page.type('PRICE', '11');
  await page.press('REVIEW');
  await page.press('YES, SAVE');
  assert.equal(q1(env, "SELECT v FROM config WHERE k = 'packs'").v, '[{"id":"p10","coins":11,"inr":"11.00"}]');
});

test('COIN PACKS: a list saved before that rule: SETTINGS and HOME say that WITHDRAW is off on every phone, and where to change it', async () => {
  clock.set(T0);
  const env = adminEnv({ TEST_MODE: 'false' }, {});
  const b = await loggedIn(env);
  const calm = await openPage(env, b, '#/settings');
  assert.ok(!calm.text().includes(OFF));
  assert.ok(!(await openPage(env, b, '#/')).text().includes('WITHDRAW IS OFF'));
  setCfg(env, 'packs', [{ id: 'big', coins: 110, inr: '100.00' }]);
  clock.add(SETTINGS_TTL);
  const page = await openPage(env, b, '#/settings');
  assert.ok(page.text(row(page, 'packs')).includes(OFF), page.text(row(page, 'packs')));
  assert.match(page.text(row(page, 'packs')), /^COIN PACKS WITHDRAW OFF /);
  const home = await openPage(env, b, '#/');
  const need = [...home.doc.querySelectorAll('a')].find((a) => home.text(a).startsWith('WITHDRAW IS OFF ON EVERY PHONE'));
  assert.ok(need, 'HOME: NEEDS YOU');
  assert.equal(home.text(need), 'WITHDRAW IS OFF ON EVERY PHONE COIN PACKS A pack sells a coin for less than ₹1. Change it in SETTINGS.');
  assert.equal(need.getAttribute('href'), '#/settings?key=packs');
});

test('two pages open on SETTINGS: the older one\'s save does not undo the other\'s change; it says so and shows the value now', async () => {
  clock.set(T0);
  const env = adminEnv({ TEST_MODE: 'false' }, {});
  const b = await loggedIn(env);
  const [phone, desk] = [await openPage(env, b, '#/settings?key=features'), await openPage(env, b, '#/settings?key=features')];
  const turn = async (page, what) => {
    await page.press('CHANGE', row(page, 'features'));
    const box = [...page.sheet().querySelectorAll('input[type=checkbox]')][['buy', 'paid', 'withdraw', 'gift'].indexOf(what)];
    box.checked = !box.checked;
    box.dispatchEvent({ type: 'change' });
    await page.press('REVIEW');
    await page.press('YES, SAVE');
  };
  const inForce = () => JSON.parse(q1(env, "SELECT v FROM config WHERE k = 'features'").v);
  await turn(phone, 'withdraw');
  assert.equal(inForce().withdraw, false);
  await turn(desk, 'gift');
  assert.deepEqual([inForce().withdraw, inForce().gift], [false, true], 'nothing of the older page was written');
  assert.ok(!desk.sheet());
  assert.match(desk.toast(), /NOT saved: this setting was changed since this page was loaded/);
  // the page was loaded again by itself: the same press now changes that one switch only
  await turn(desk, 'gift');
  assert.deepEqual([inForce().withdraw, inForce().gift], [false, false]);
});

test('a player in a paid room: his page and the BAN sheet say that a ban does not stop that match, and what does', async () => {
  clock.set(T0);
  const env = adminEnv({ TEST_MODE: 'false' }, { signup_bonus: 0 });
  const [host, guest] = await players(env, 2);
  for (const p of [host, guest]) give(env, p, 100);
  const tid = await challenge(env, host, [guest]);
  await startWith(env, host, tid, [[host, 0], [guest, 1]]);
  const b = await loggedIn(env);
  const page = await openPage(env, b, `#/report/${host.id}`);
  const line = 'IN A PAID ROOM NOW: a ban does not stop this match, and a prize they win stays theirs.';
  assert.ok(page.text().includes(line), page.text());
  assert.ok(page.text().includes('To stop it: FORCE REFUND on ROOMS (every fee goes back). BLOCK stops their WITHDRAW too.'));
  const links = [...page.doc.querySelector('.warn-line').querySelectorAll('a')].map((a) => [page.text(a), a.getAttribute('href')]);
  assert.deepEqual(links, [[tid, `#/tx?ref=${tid}`], ['RUNNING ROOMS', '#/rooms?state=running']]);
  assert.ok(!page.text().includes('out of the match they paid for'));
  await page.press('BAN');
  assert.ok(page.text(page.sheet()).includes(line), 'and before the ban is given');
  // the words are true: the ban leaves his place in the room as it is (and the match server's seat:
  // ../../test/match.test.mjs, "a ban never takes a paid room's seat") ...
  const ban = await b.post('reports/ban', { target: host.id, days: 7, reason: 'cheat', note: 'watched it', op: newOp() });
  assert.equal(ban.status, 200);
  assert.deepEqual(q(env, 'SELECT st FROM entries WHERE tid = ? ORDER BY pid', tid).map((x) => x.st), ['in', 'in']);
  // ... and FORCE REFUND ends the room and gives both fees back
  const r = await b.post('rooms/refund', { tid: tid, reason: 'a banned player', op: newOp() });
  assert.deepEqual([r.status, r.body.state], [200, 'refunded']);
  assert.deepEqual(q(env, 'SELECT coins FROM accounts WHERE id IN (?, ?)', host.id, guest.id).map((x) => x.coins), [100, 100]);
  audit(env);
});
