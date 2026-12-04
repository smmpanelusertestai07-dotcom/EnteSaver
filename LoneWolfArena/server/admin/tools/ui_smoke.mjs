#!/usr/bin/env node
// The admin panel in a real browser: an optional check for a person (not part of npm test).
//
//   cd LoneWolfArena/server
//   node admin/tools/ui_smoke.mjs --out <a folder outside the repository>
//
// It serves wa-admin (src/index.js, its ui files bundled the way wrangler bundles them) from this
// machine on http://localhost, on the tests' stand-in database (every migration) filled with demo
// players made through the game's own API (rooms, prizes, gifts, withdrawals, orders, a moved
// account, a player named like an attack: <img src=x onerror=alert(1)>), and drives Chrome through
// every page at 360 x 800 (a phone) and 1280 x 800 (a desktop): log in, BONUS TO ALL ("Welcome
// bonus", the one-time run the integrator makes), DONE and REJECT, ADD coins, BLOCK, UNBLOCK,
// DELETE, the transactions, FORCE REFUND, a setting, a password change, the audit log. It fails on
// any script error, CSP report, dialog (an attack that ran), request to another site, page wider
// than the screen, or a database that does not show what the page said it did. Screenshots of
// every step go to --out for a person to look at.
//
// Needs Playwright (the npm package "playwright") and Chrome or Chromium on the machine; neither is
// a dependency of this project. CHROME=<path> picks the browser (default: Playwright's own
// Chromium, else google-chrome on the PATH). Nothing is sent anywhere but localhost.
import assert from 'node:assert/strict';
import { createServer } from 'node:http';
import { existsSync, mkdirSync, rmSync } from 'node:fs';
import { createRequire } from 'node:module';
import { tmpdir } from 'node:os';
import { join, relative, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { randomBytes } from 'node:crypto';
import { MIN, Player, challenge, give, hello, makeKeys, post, q, q1, setCfg, startWith } from '../../test/helpers.mjs';
import { PASSWORD, SECRET, addAdmin, admin, adminEnv } from '../test/helpers.mjs';

const PROJECT = resolve(fileURLToPath(new URL('../../../', import.meta.url)));
const XSS = '<img src=x onerror=alert(1)>';

function args() {
  const a = process.argv.slice(2);
  const i = a.indexOf('--out');
  const out = resolve(i >= 0 && a[i + 1] ? a[i + 1] : join(tmpdir(), 'wa-admin-ui-smoke'));
  if (!relative(PROJECT, out).startsWith('..')) {
    console.error('ui_smoke: --out must be a folder outside the project (screenshots are never committed).');
    process.exit(2);
  }
  return { out };
}

function loadPlaywright() {
  try {
    return createRequire(import.meta.url)('playwright');
  } catch {
    console.error('ui_smoke: the npm package "playwright" is not installed on this machine (it is not a dependency of the project).');
    process.exit(2);
  }
  return null;
}

// ---------------------------------------------------------------- demo data, made through the API
const ip = (() => {
  let n = 0;
  return () => `198.51.100.${(++n % 250) + 1}`;
})();

async function join1(env, name) {
  const p = new Player(name, { ip: ip() });
  const r = await hello(env, p);
  assert.equal(r.status, 200, JSON.stringify(r.body));
  return p;
}

async function seed(env) {
  await makeKeys(64);
  const now = Date.now();
  // players from before the welcome bonus existed (the integrator's "Welcome bonus" is for them)
  setCfg(env, 'signup_bonus', 0);
  const ravi = await join1(env, 'Ravi Kumar');
  const priya = await join1(env, 'Priya Sharma');
  const arjun = await join1(env, 'Arjun_07');
  // (a name from the game is 1 to 16 characters; this one is longer, as if it had slipped past
  // the API: the panel must show it as text whatever it is)
  const xss = await join1(env, 'Attack');
  q(env, 'UPDATE accounts SET name = ? WHERE id = ?', XSS, xss.id);
  const sneha = await join1(env, 'Sneha');
  const gone = await join1(env, 'Gone Player');
  const old = await join1(env, 'Old Phone');
  const fillers = [];
  for (let i = 1; i <= 45; i++) fillers.push(await join1(env, `Player ${String(i).padStart(2, '0')}`));
  // and players who got the welcome bonus when they joined
  setCfg(env, 'signup_bonus', 10);
  const vikram = await join1(env, 'Vikram');
  const neha = await join1(env, 'Neha');
  const fresh = await join1(env, 'New Phone');
  // coins to play with (an admin's ADD, as the tests give them)
  for (const [p, d, w] of [[ravi, 60, 300], [priya, 40, 100], [arjun, 30, 0], [xss, 20, 0], [sneha, 20, 0], [vikram, 20, 0], [gone, 10, 100], [old, 25, 5]]) give(env, p, d, w);
  for (const [i, p] of fillers.entries()) give(env, p, (i * 37) % 120, (i * 11) % 40);
  // a finished room: Ravi won
  const done = await challenge(env, ravi, [priya], { name: 'FRIDAY CLASH', fee: 10 });
  await startWith(env, ravi, done, [[ravi, 0], [priya, 1]]);
  await post(env, ravi, `/v1/t/${done}/result`, { win_team: 0 });
  await post(env, priya, `/v1/t/${done}/result`, { win_team: 0 });
  // a room stuck open (past its time) and one running
  const stuck = await challenge(env, arjun, [xss], { name: 'STUCK ROOM', fee: 10 });
  q(env, 'UPDATE challenges SET deadline = ? WHERE tid = ?', now - MIN, stuck);
  const running = await challenge(env, sneha, [vikram], { name: 'SQUAD NIGHT', fee: 10 });
  await startWith(env, sneha, running, [[sneha, 0], [vikram, 1]]);
  // withdrawals waiting
  for (const [p, upi] of [[ravi, 'ravi.kumar@ybl'], [priya, 'priya.s@okaxis'], [ravi, 'ravi.kumar@ybl'], [gone, 'gone@paytm']]) {
    const r = await post(env, p, '/v1/withdraw', { upi, amount: 100 });
    assert.equal(r.status, 200, JSON.stringify(r.body));
  }
  // gifts
  for (const [from, to, amount] of [[priya, ravi, 5], [ravi, xss, 10], [neha, sneha, 1]]) {
    const r = await post(env, from, '/v1/gift', { to: to.id, amount, op: `gift_${randomBytes(8).toString('hex')}` });
    assert.equal(r.status, 200, JSON.stringify(r.body));
  }
  // coin orders: one paid (credited as pay.js credits it), one waiting, one failed, and one paid
  // after its account was deleted (an orphan: no coins anywhere, to refund by UPI)
  const order = (p, st, inr, coins, ago) => {
    const oid = `WA${randomBytes(12).toString('hex').toUpperCase()}`;
    const paid = st === 'paid' || st === 'orphan';
    q(env, `INSERT INTO pay_orders (oid, pid, pack, coins, inr, vkey, url, state, created, expires, paid_at, utr)
      VALUES (?, ?, ?, ?, ?, 'v', 'u', ?, ?, ?, ?, ?)`, oid, p.id, `c${coins}`, coins, inr, st, now - ago, now - ago + 3 * MIN, paid ? now - ago + MIN : 0, paid ? '412345678901' : '');
    if (st === 'paid') {
      q(env, 'UPDATE accounts SET coins = coins + ?, paid_coins = paid_coins + ? WHERE id = ?', coins, coins, p.id);
      q(env, "INSERT INTO ledger (pid, d, pd, w, kind, ref, at, bal) SELECT id, ?, ?, 0, 'buy', ?, ?, coins FROM accounts WHERE id = ?", coins, coins, oid, now - ago + MIN, p.id);
    }
    return oid;
  };
  order(ravi, 'paid', '50.00', 55, 40 * MIN);
  order(priya, 'pending', '10.00', 10, 2 * MIN);
  order(sneha, 'failed', '10.00', 10, 90 * MIN);
  order({ id: 'de1e7ed0'.repeat(4) }, 'orphan', '20.00', 200, 30 * MIN);
  // a recovery: Old Phone's coins moved to New Phone, the old account closed (as accounts.js does)
  const o = q1(env, 'SELECT coins, paid_coins, win_coins FROM accounts WHERE id = ?', old.id);
  q(env, 'UPDATE accounts SET coins = coins + ?, paid_coins = paid_coins + ?, win_coins = win_coins + ? WHERE id = ?', o.coins, o.paid_coins, o.win_coins, fresh.id);
  q(env, "INSERT INTO ledger (pid, d, pd, w, kind, ref, at, bal) SELECT id, ?, ?, ?, 'recover_in', ?, ?, coins FROM accounts WHERE id = ?", o.coins, o.paid_coins, o.win_coins, old.id, now, fresh.id);
  q(env, "INSERT INTO ledger (pid, d, pd, w, kind, ref, at, bal) VALUES (?, ?, ?, ?, 'recover_out', ?, ?, 0)", old.id, -o.coins, -o.paid_coins, -o.win_coins, fresh.id, now);
  q(env, 'UPDATE accounts SET coins = 0, paid_coins = 0, win_coins = 0, closed = 1, closed_at = ?, moved_to = ? WHERE id = ?', now, fresh.id, old.id);
  return { ravi, priya, arjun, xss, sneha, gone, old, fresh, vikram, neha, stuck, running, early: 52 - 1 };
}

// ---------------------------------------------------------------- the server (wa-admin on localhost)
function serve(env) {
  const server = createServer(async (req, res) => {
    try {
      const chunks = [];
      for await (const c of req) chunks.push(c);
      const headers = new Headers();
      for (const [k, v] of Object.entries(req.headers)) {
        if (['host', 'connection', 'content-length', 'transfer-encoding', 'keep-alive'].includes(k)) continue;
        headers.set(k, Array.isArray(v) ? v.join(', ') : v);
      }
      headers.set('cf-connecting-ip', '203.0.113.50');
      const body = req.method === 'GET' || req.method === 'HEAD' ? undefined : Buffer.concat(chunks);
      const r = await admin.fetch(new Request(`${server.origin}${req.url}`, { method: req.method, headers, body }), env);
      const out = {};
      for (const [k, v] of r.headers) out[k] = v;
      res.writeHead(r.status, out);
      res.end(Buffer.from(await r.arrayBuffer()));
    } catch (e) {
      res.writeHead(500);
      res.end(String(e && e.message));
    }
  });
  return new Promise((ok) => {
    server.listen(0, '127.0.0.1', () => {
      server.origin = `http://localhost:${server.address().port}`;
      ok(server);
    });
  });
}

// ---------------------------------------------------------------- the browser
const problems = [];
const shots = [];

function watch(page, origin, tag) {
  page.on('console', (m) => {
    // (an API answer of 4xx is logged by Chrome as "Failed to load resource": the page shows it;
    // the answers themselves are checked below)
    if ((m.type() === 'error' || m.type() === 'warning') && !m.text().startsWith('Failed to load resource: the server responded with a status of 4')) {
      problems.push(`${tag} console ${m.type()}: ${m.text()}`);
    }
  });
  page.on('response', (r) => {
    const api = new URL(r.url()).pathname.includes('/api/');
    if (api ? r.status() >= 500 : r.status() !== 200) problems.push(`${tag} ${r.status()} for ${r.url()}`);
  });
  page.on('pageerror', (e) => problems.push(`${tag} page error: ${e.message}`));
  page.on('dialog', async (d) => {
    problems.push(`${tag} a dialog opened (an attack ran?): ${d.message()}`);
    await d.dismiss();
  });
  page.on('request', (r) => {
    if (!r.url().startsWith(`${origin}/`)) problems.push(`${tag} a request to another site: ${r.url()}`);
  });
  page.on('requestfailed', (r) => problems.push(`${tag} request failed: ${r.url()} ${r.failure() && r.failure().errorText}`));
}

async function check(page, tag, out, name, fullPage = true) {
  const width = await page.evaluate(() => document.documentElement.scrollWidth);
  const view = page.viewportSize().width;
  if (width > view) problems.push(`${tag} ${name}: the page is ${width} px wide on a ${view} px screen`);
  if ((await page.locator('img').count()) > 0) problems.push(`${tag} ${name}: an <img> element is on the page (text put in as markup?)`);
  const file = join(out, `${tag}-${name}.png`);
  await page.screenshot({ path: file, fullPage });
  shots.push(file);
}

const heading = (page, name) => page.getByRole('heading', { level: 2, name, exact: true }).waitFor();
const cardOf = (page, title) => page.locator('section.card').filter({ has: page.getByRole('heading', { level: 3, name: title, exact: true }) });

async function login(page, base, password = PASSWORD) {
  await page.goto(base);
  await page.getByLabel('NAME').fill('owner');
  await page.getByLabel('PASSWORD', { exact: true }).fill(password);
  await page.getByRole('button', { name: 'LOG IN' }).click();
  await heading(page, 'HOME');
}

async function phone(browser, base, origin, env, d, out) {
  const tag = 'phone';
  const ctx = await browser.newContext({ viewport: { width: 360, height: 800 }, deviceScaleFactor: 2, isMobile: true, hasTouch: true, locale: 'en-IN' });
  const page = await ctx.newPage();
  watch(page, origin, tag);

  // the way in: a wrong password, then the right one
  await page.goto(base);
  await page.getByLabel('NAME').fill('owner');
  await page.getByLabel('PASSWORD', { exact: true }).fill('not the password at all');
  await page.getByRole('button', { name: 'LOG IN' }).click();
  await page.getByText('Wrong name or password.').waitFor();
  await check(page, tag, out, '01-login-wrong');
  await page.getByLabel('PASSWORD', { exact: true }).fill(PASSWORD);
  await page.getByRole('button', { name: 'LOG IN' }).click();
  await heading(page, 'HOME');
  await page.getByText('TO REFUND BY UPI').waitFor();
  await check(page, tag, out, '02-home');

  // BONUS TO ALL: the one-time "Welcome bonus" for the players from before it existed
  const bonus = cardOf(page, 'BONUS TO ALL');
  await bonus.getByLabel('COINS FOR EACH PLAYER').fill('10');
  await bonus.getByLabel('REASON (PLAYERS READ IT)').fill('Welcome bonus');
  await bonus.getByRole('button', { name: 'PREVIEW' }).click();
  await bonus.getByText(`Give 10 DEPOSIT (COINS) to ${d.early} players?`).waitFor();
  await check(page, tag, out, '03-bonus-confirm');
  await bonus.getByRole('button', { name: 'YES, GIVE IT' }).click();
  await bonus.getByText(`Done: ${d.early} players got 10 DEPOSIT (COINS) each, ${d.early * 10} in all.`).waitFor();
  assert.equal(q1(env, "SELECT COUNT(*) AS n FROM ledger WHERE kind = 'admin_bonus' AND note = 'Welcome bonus'").n, d.early);
  assert.equal(q1(env, "SELECT COUNT(*) AS n FROM admin_log WHERE action = 'bonus_all'").n, 1);
  await check(page, tag, out, '04-bonus-done');
  // the same again: nobody left to pay
  await bonus.getByLabel('COINS FOR EACH PLAYER').fill('10');
  await bonus.getByLabel('REASON (PLAYERS READ IT)').fill('welcome BONUS');
  await bonus.getByRole('button', { name: 'PREVIEW' }).click();
  await bonus.getByText('No player would get it').waitFor();

  // the menu
  await page.evaluate(() => window.scrollTo(0, 0));
  await page.getByRole('button', { name: 'MENU' }).click();
  await page.locator('nav.nav').waitFor({ state: 'visible' });
  await check(page, tag, out, '05-menu', false);
  await page.locator('nav.nav').getByRole('link', { name: /WITHDRAWALS/ }).click();
  await heading(page, 'WITHDRAWALS');
  await check(page, tag, out, '06-withdrawals');

  // DONE with a note, REJECT with a reason
  const [w1, w2] = q(env, "SELECT wid, pid FROM withdrawals WHERE state = 'requested' ORDER BY created, wid");
  const item1 = page.locator('div.item').filter({ hasText: w1.wid });
  await item1.getByRole('button', { name: 'COPY UPI' }).click();
  await item1.getByLabel('ANSWER').selectOption('paid');
  await item1.getByLabel(/NOTE/).fill('UTR 998877665544');
  await item1.getByRole('button', { name: 'SAVE', exact: true }).click();
  await item1.getByRole('button', { name: 'YES, DONE' }).waitFor();
  await check(page, tag, out, '07-withdrawal-confirm');
  await item1.getByRole('button', { name: 'YES, DONE' }).click();
  await item1.getByText('Marked DONE.').waitFor();
  const item2 = page.locator('div.item').filter({ hasText: w2.wid });
  await item2.getByLabel('ANSWER').selectOption('rejected');
  await item2.getByRole('button', { name: 'SAVE', exact: true }).click();
  await item2.getByText('Write the reason: the player reads it.').waitFor();
  await item2.getByLabel('REASON (THE PLAYER READS IT)').fill('UPI id does not exist');
  await item2.getByRole('button', { name: 'SAVE', exact: true }).click();
  await item2.getByRole('button', { name: 'YES, REJECT' }).click();
  await item2.getByText(/Rejected: 100 coins went back/).waitFor();
  assert.deepEqual(q(env, 'SELECT state, note FROM withdrawals WHERE wid IN (?, ?) ORDER BY created, wid', w1.wid, w2.wid), [
    { state: 'paid', note: 'UTR 998877665544' },
    { state: 'rejected', note: 'UPI id does not exist' },
  ]);
  await check(page, tag, out, '08-withdrawals-answered');

  // USERS: all of them, a search, an order
  await page.goto(`${base}#/users`);
  await heading(page, 'USERS');
  await page.getByText('55 players in all.').waitFor();
  await check(page, tag, out, '09-users');
  await page.getByRole('searchbox').fill('pri');
  await page.getByRole('button', { name: 'SEARCH' }).click();
  await page.getByText('1 player found.').waitFor();
  await page.getByRole('link', { name: /Priya Sharma/ }).waitFor();
  await page.getByLabel('ORDER').selectOption('deposit');
  await page.waitForURL(/sort=deposit/);

  // one player (named like an attack): the name is text, ADD coins
  await page.goto(`${base}#/user/${d.xss.id}`);
  await heading(page, XSS);
  await check(page, tag, out, '10-user');
  const coins = cardOf(page, 'ADD OR MINUS COINS');
  await coins.getByLabel('AMOUNT').fill('50');
  await coins.getByLabel('REASON (THE PLAYER READS IT)').fill(`Cup winner ${XSS}`);
  await coins.getByRole('button', { name: 'CHECK' }).click();
  await coins.getByRole('button', { name: 'YES, ADD' }).click();
  await page.getByText(/^Done\. Now DEPOSIT \(COINS\)/).waitFor();
  const xw = q1(env, 'SELECT coins - win_coins AS dep FROM accounts WHERE id = ?', d.xss.id).dep;
  await page.getByText(`Done. Now DEPOSIT (COINS) ${xw}`, { exact: false }).waitFor();

  // BLOCK (the name typed), then UNBLOCK
  const blockCard = cardOf(page, 'BLOCK');
  await blockCard.getByLabel('REASON', { exact: true }).fill('Abusive chat');
  await blockCard.getByLabel(/TYPE THE PLAYER/).fill('someone else');
  await blockCard.getByRole('button', { name: 'BLOCK', exact: true }).click();
  await blockCard.getByText("That is not this player's name").waitFor();
  await blockCard.getByLabel(/TYPE THE PLAYER/).fill(XSS);
  await blockCard.getByRole('button', { name: 'BLOCK', exact: true }).click();
  await blockCard.getByRole('button', { name: 'YES, BLOCK' }).click();
  await page.getByText('Blocked. The game refuses this player now.').waitFor();
  assert.equal(q1(env, 'SELECT blocked FROM accounts WHERE id = ?', d.xss.id).blocked, 1);
  await check(page, tag, out, '11-user-blocked');
  const unblock = cardOf(page, 'UNBLOCK');
  await unblock.getByRole('button', { name: 'UNBLOCK', exact: true }).click();
  await unblock.getByRole('button', { name: 'YES, UNBLOCK' }).click();
  await page.getByText('Unblocked. The player can play again.').waitFor();
  assert.equal(q1(env, 'SELECT blocked FROM accounts WHERE id = ?', d.xss.id).blocked, 0);

  // DELETE (the waiting withdrawal is rejected on the way)
  await page.goto(`${base}#/user/${d.gone.id}`);
  await heading(page, 'Gone Player');
  const del = cardOf(page, 'DELETE');
  await del.getByLabel('REASON (THE PLAYER MAY READ IT)').fill('Asked to start again');
  await del.getByLabel(/TYPE THE PLAYER/).fill(d.gone.id.slice(0, 8));
  await del.getByRole('button', { name: 'DELETE', exact: true }).click();
  await del.getByRole('button', { name: 'YES, DELETE' }).click();
  await page.getByText('Deleted. Its history stays on this page.').waitFor();
  assert.equal(q1(env, 'SELECT id FROM accounts WHERE id = ?', d.gone.id), null);
  await check(page, tag, out, '12-user-deleted');

  // a moved account
  await page.goto(`${base}#/user/${d.old.id}`);
  await page.getByRole('heading', { level: 3, name: 'MOVED TO ANOTHER PHONE' }).waitFor();
  await check(page, tag, out, '13-user-moved');

  // TRANSACTIONS: gifts, the bonus rows by reference, the orders
  await page.goto(`${base}#/tx`);
  await heading(page, 'TRANSACTIONS');
  await page.getByLabel('KIND').selectOption('gift');
  await page.waitForURL(/kind=gift/);
  await page.getByText('Gift to Ravi Kumar').waitFor();
  await check(page, tag, out, '14-tx-gifts');
  const ref = q1(env, "SELECT ref FROM ledger WHERE kind = 'admin_bonus' LIMIT 1").ref;
  await page.goto(`${base}#/tx?ref=${ref}`);
  await page.getByText('Bonus: Welcome bonus').first().waitFor();
  await page.getByRole('link', { name: 'COIN ORDERS' }).click();
  await page.getByText('₹50.00').waitFor();
  await page.getByText('Paid after this player was deleted: no coins went anywhere. Refund ₹20.00 by UPI').waitFor();
  await check(page, tag, out, '15-tx-orders');

  // ROOMS: FORCE REFUND of the stuck one
  await page.goto(`${base}#/rooms?state=open`);
  await heading(page, 'ROOMS');
  const room = page.locator('div.item').filter({ hasText: 'STUCK ROOM' });
  await room.getByText('stuck', { exact: true }).waitFor();
  await room.getByLabel('REASON FOR A FORCE REFUND').fill('Host left');
  await room.getByRole('button', { name: 'FORCE REFUND', exact: true }).click();
  await room.getByRole('button', { name: 'YES, REFUND' }).waitFor();
  await check(page, tag, out, '16-rooms-refund-confirm');
  await room.getByRole('button', { name: 'YES, REFUND' }).click();
  await room.getByText('Refunded: every held fee went back. The room has ended.').waitFor();
  assert.equal(q1(env, 'SELECT state FROM challenges WHERE tid = ?', d.stuck).state, 'refunded');

  // SETTINGS: the notice, a switch
  await page.goto(`${base}#/settings`);
  await heading(page, 'SETTINGS');
  await check(page, tag, out, '17-settings');
  const notice = page.locator('#set-notice');
  await notice.getByRole('button', { name: 'CHANGE' }).click();
  await notice.getByLabel('NEW VALUE').fill('Diwali cup at 8 PM <script>alert(2)</script>');
  await notice.getByRole('button', { name: 'SAVE', exact: true }).click();
  await notice.getByRole('button', { name: 'YES, SAVE' }).click();
  await page.getByText('NOTICE saved. Phones follow within about a minute.').waitFor();
  assert.equal(q1(env, "SELECT v FROM config WHERE k = 'notice'").v, JSON.stringify('Diwali cup at 8 PM <script>alert(2)</script>'));
  const sw = page.locator('#set-features');
  await sw.getByRole('button', { name: 'CHANGE' }).click();
  await sw.getByLabel('GIFTS').uncheck();
  await sw.getByRole('button', { name: 'SAVE', exact: true }).click();
  await sw.getByRole('button', { name: 'YES, SAVE' }).click();
  await page.getByText('SWITCHES saved.', { exact: false }).waitFor();
  assert.equal(JSON.parse(q1(env, "SELECT v FROM config WHERE k = 'features'").v).gift, false);
  const fees = page.locator('#set-fees');
  await fees.getByRole('button', { name: 'CHANGE' }).click();
  await fees.getByLabel('NEW VALUE').fill('5, 10, 10');
  await fees.getByRole('button', { name: 'SAVE', exact: true }).click();
  await fees.getByRole('button', { name: 'YES, SAVE' }).click();
  await fees.getByText('fees: 1 to 8 different whole numbers', { exact: false }).waitFor();
  await page.locator('#set-packs').getByRole('button', { name: 'CHANGE' }).click();
  await check(page, tag, out, '18-settings-refused');

  // ADMIN: a new password; the audit log
  await page.goto(`${base}#/admin`);
  await heading(page, 'ADMIN');
  await check(page, tag, out, '19-admin');
  const pw = cardOf(page, 'CHANGE PASSWORD');
  await pw.getByLabel('CURRENT PASSWORD').fill(PASSWORD);
  await pw.getByLabel('NEW PASSWORD', { exact: true }).fill('a brand new long passphrase 9');
  await pw.getByLabel('NEW PASSWORD AGAIN').fill('a brand new long passphrase 9');
  await pw.getByRole('button', { name: 'CHANGE PASSWORD' }).click();
  await page.getByText('Password changed.', { exact: false }).waitFor();
  await page.goto(`${base}#/log`);
  await heading(page, 'AUDIT LOG');
  await check(page, tag, out, '20-log');
  await ctx.close();
}

async function desktop(browser, base, origin, d, out) {
  const tag = 'desktop';
  const ctx = await browser.newContext({ viewport: { width: 1280, height: 800 }, locale: 'en-IN' });
  const page = await ctx.newPage();
  watch(page, origin, tag);
  await login(page, base, 'a brand new long passphrase 9');
  await check(page, tag, out, '01-home');
  for (const [name, hash, title] of [
    ['02-withdrawals', '#/withdrawals?state=all', 'WITHDRAWALS'],
    ['03-users', '#/users', 'USERS'],
    ['04-user', `#/user/${d.ravi.id}`, 'Ravi Kumar'],
    ['05-tx', '#/tx', 'TRANSACTIONS'],
    ['06-rooms', '#/rooms', 'ROOMS'],
    ['07-settings', '#/settings', 'SETTINGS'],
    ['08-admin', '#/admin', 'ADMIN'],
    ['09-log', '#/log', 'AUDIT LOG'],
  ]) {
    await page.goto(`${base}${hash}`);
    await heading(page, title);
    await check(page, tag, out, name);
  }
  // LOG OUT EVERYWHERE ends this browser's login too
  await page.goto(`${base}#/admin`);
  await heading(page, 'ADMIN');
  await page.getByRole('button', { name: 'LOG OUT EVERYWHERE' }).click();
  await page.getByRole('button', { name: 'YES, LOG OUT EVERYWHERE' }).click();
  await page.getByText('You are logged out everywhere.').waitFor();
  await page.goto(`${base}#/users`);
  await page.getByRole('button', { name: 'LOG IN' }).waitFor();
  await ctx.close();
}

async function main() {
  const { out } = args();
  rmSync(out, { recursive: true, force: true });
  mkdirSync(out, { recursive: true });
  const { chromium } = loadPlaywright();
  const env = adminEnv({ TEST_MODE: 'false' }, {});
  console.log('ui_smoke: making the demo players ...');
  const d = await seed(env);
  await addAdmin(env, 'owner', PASSWORD);
  const server = await serve(env);
  const base = `${server.origin}/${SECRET}/`;
  let browser;
  try {
    browser = await chromium.launch(process.env.CHROME ? { executablePath: process.env.CHROME } : {});
  } catch (e) {
    const found = (process.env.PATH || '').split(':').flatMap((dir) => ['google-chrome', 'chromium', 'chromium-browser'].map((n) => join(dir, n))).find((p) => existsSync(p));
    if (process.env.CHROME || !found) throw e;
    browser = await chromium.launch({ executablePath: found });
  }
  try {
    await phone(browser, base, server.origin, env, d, out);
    await desktop(browser, base, server.origin, d, out);
  } catch (e) {
    problems.push(`stopped: ${e && e.stack ? e.stack.split('\n').slice(0, 6).join('\n') : e}`);
  } finally {
    await browser.close();
    server.close();
  }
  console.log(`ui_smoke: ${shots.length} screenshots in ${out}`);
  if (problems.length) {
    console.log(`ui_smoke: ${problems.length} problem(s):`);
    for (const p of problems) console.log(`  - ${p}`);
    process.exit(1);
  }
  console.log('ui_smoke: every step worked; no script error, CSP report, dialog or outside request.');
}

await main();
