#!/usr/bin/env node
// The admin panel in a real browser: an optional check for a person (not part of npm test).
//
//   cd LoneWolfArena/server
//   node admin/tools/ui_smoke.mjs --out <a folder outside the repository>
//
// It serves wa-admin (src/index.js, its ui files bundled the way wrangler bundles them) from this
// machine on http://localhost, on the tests' stand-in database (every migration) filled with demo
// players made through the game's own API (rooms, prizes, gifts, withdrawals, orders, a moved
// account, a player named like an attack: <img src=x onerror=alert(1)>), and drives Chrome the way
// the owner does on a phone (360 x 780): log in (a wrong password first), BONUS TO ALL ("Welcome
// bonus", the one-time run the integrator makes, then the same again: nobody left), the MORE
// menu, PAID and REJECT of withdrawals (a double tap sends one request), I AM PAYING THIS NOW on a
// request that hides where to pay until then, BOUNCED on a paid one, the copy button, PLAYERS
// (a search, an order, a player with a fortune), ADD coins (too many first), BLOCK (a wrong name
// first), UNBLOCK, DELETE, a moved account, the transactions (a filter, a reference, the coin
// orders, REFUNDED BY UPI), a page that does not load, FORCE REFUND, settings (the notice, a switch,
// a refused value, a pack that is too cheap, NEW ONLINE MATCHES off, MAINTENANCE on and RESET TO
// DEFAULT), REPORTS (NO VIOLATION; a player in a paid room with reports, his words and copied chat
// lines like an attack, refereed matches and a check in shadow: BAN, a note first, then LIFT that
// tells his reporters), a password change and the audit log. Then every page again on a tablet
// (768 x 1024) and a desktop (1366 x 768), and LOG OUT EVERYWHERE. It
// fails on any script error, CSP report, dialog (an attack that ran), request to another site,
// page wider than the screen, target smaller than 44 px (a link inside a line too, and its tap
// area not cut by a box or another link), big number split or wider than its card, UPI id broken
// inside a word, field showing its hint and its error at once, error of a field out of sight in an
// open sheet, chosen tab or chip out of sight in its strip (and on a tablet or desktop a player's
// tab), control with no name for a screen reader, section with no heading, more than one message
// (toast) at once, one without its X, over what has the keyboard, the bottom bar or an open
// sheet's CANCEL and YES (a finger's tap on HOME while one shows must open HOME), or that a tap
// does not close, a copy that shows a message (its button says it), HOME on a phone whose MONEY IN
// THE GAME or DOWNLOADS is not one card, SETTINGS that says what old games do on the page and not
// with CHANGE, or a database that does not show what the page said it did. Screenshots of every
// step go to --out for a person to look at.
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
import { MIN, Player, challenge, dropCfg, give, hello, legacyGift, makeKeys, post, q, q1, setCfg, startWith } from '../../test/helpers.mjs';
import { PASSWORD, SECRET, addAdmin, admin, adminEnv } from '../test/helpers.mjs';
import { addMatch, measures } from '../../test/report_helpers.mjs';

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
  // one with a fortune: long numbers (the wallets, HOME's totals) must fit their cards on a phone
  const rich = fillers[44];
  give(env, rich, 1238705, 9876543);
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
  // withdrawals waiting, asked before the purchase rule (a withdrawal now needs coins bought for
  // withdraw_min_bought rupees, default 10): the page shows each one's bought total
  setCfg(env, 'withdraw_min_bought', 0);
  for (const [p, upi] of [[ravi, 'ravi.kumar@ybl'], [priya, 'priya.s@okaxis'], [ravi, 'ravi.kumar@ybl'], [gone, 'gone@paytm']]) {
    const r = await post(env, p, '/v1/withdraw', { upi, amount: 100 });
    assert.equal(r.status, 200, JSON.stringify(r.body));
  }
  dropCfg(env, 'withdraw_min_bought');
  // gifts (as from before only bought coins could be sent)
  for (const [from, to, amount] of [[priya, ravi, 5], [ravi, xss, 10], [neha, sneha, 1]]) legacyGift(env, from, to, amount, `gift_${randomBytes(8).toString('hex')}`);
  // coin orders: one paid (credited as pay.js credits it), one waiting, one failed, and one paid
  // after its account was deleted (an orphan: no coins anywhere, to refund by UPI)
  const order = (p, st, inr, coins, ago) => {
    const oid = `WA${randomBytes(12).toString('hex').toUpperCase()}`;
    const paid = st === 'paid' || st === 'orphan';
    q(env, `INSERT INTO pay_orders (oid, pid, pack, coins, inr, vkey, url, state, created, expires, paid_at, utr)
      VALUES (?, ?, ?, ?, ?, 'v', 'u', ?, ?, ?, ?, ?)`, oid, p.id, `c${coins}`, coins, inr, st, now - ago, now - ago + 3 * MIN, paid ? now - ago + MIN : 0, paid ? '412345678901' : '');
    if (st === 'paid') {
      q(env, 'UPDATE accounts SET coins = coins + ?, paid_coins = paid_coins + ?, bought_paise = bought_paise + ? WHERE id = ?', coins, coins, Math.round(Number(inr) * 100), p.id);
      q(env, "INSERT INTO ledger (pid, d, pd, w, kind, ref, at, bal) SELECT id, ?, ?, 0, 'buy', ?, ?, coins FROM accounts WHERE id = ?", coins, coins, oid, now - ago + MIN, p.id);
    }
    return oid;
  };
  order(ravi, 'paid', '50.00', 55, 40 * MIN);
  order(rich, 'paid', '12345.50', 12345, 20 * MIN);
  order(priya, 'pending', '10.00', 10, 2 * MIN);
  order(sneha, 'failed', '10.00', 10, 90 * MIN);
  // a long UPI id: on a phone it takes two lines, broken after its "@" or a dot
  assert.equal((await post(env, rich, '/v1/withdraw', { upi: 'player45.long.upi.id.example@okhdfcbank', amount: 100 })).status, 200);
  // (made as if with the automatic return on: it says where to pay only to who is paying it)
  q(env, 'UPDATE withdrawals SET auto_return = 1 WHERE pid = ?', rich.id);
  order({ id: 'de1e7ed0'.repeat(4) }, 'orphan', '20.00', 200, 30 * MIN);
  // the download site's counter (wa-dl writes it, HOME's DOWNLOADS reads it): two builds, ten days
  const today = Math.floor((now + 330 * MIN) / (1440 * MIN));
  for (let i = 9; i >= 0; i--) {
    const [build, ver] = i > 3 ? ['0a1b2c3d4e5f', '1.13.0'] : ['9f8e7d6c5b4a', '1.14.0'];
    const started = 6 + ((i * 7) % 9);
    q(env, 'INSERT INTO downloads (day, build, ver, started, done) VALUES (?, ?, ?, ?, ?)', today - i, build, ver, started, started - (i % 3));
  }
  // a recovery: Old Phone's coins moved to New Phone, the old account closed (as accounts.js does)
  const o = q1(env, 'SELECT coins, paid_coins, win_coins FROM accounts WHERE id = ?', old.id);
  q(env, 'UPDATE accounts SET coins = coins + ?, paid_coins = paid_coins + ?, win_coins = win_coins + ? WHERE id = ?', o.coins, o.paid_coins, o.win_coins, fresh.id);
  q(env, "INSERT INTO ledger (pid, d, pd, w, kind, ref, at, bal) SELECT id, ?, ?, ?, 'recover_in', ?, ?, coins FROM accounts WHERE id = ?", o.coins, o.paid_coins, o.win_coins, old.id, now, fresh.id);
  q(env, "INSERT INTO ledger (pid, d, pd, w, kind, ref, at, bal) VALUES (?, ?, ?, ?, 'recover_out', ?, ?, 0)", old.id, -o.coins, -o.paid_coins, -o.win_coins, fresh.id, now);
  q(env, 'UPDATE accounts SET coins = 0, paid_coins = 0, win_coins = 0, closed = 1, closed_at = ?, moved_to = ? WHERE id = ?', now, fresh.id, old.id);
  // REPORTS (README REPORTS), sent through the game's API: Vikram, in the running paid room, with
  // refereed matches, reported by three players (one from the chat: his words and the lines he
  // copied like an attack); the player named like an attack, for his name. No REPORT_RULES here:
  // every report waits for the owner; Vikram's check is stored as one made in shadow.
  for (let i = 0; i < 6; i++) {
    const m = measures({ r: [9, 1], s: [14, 2], h: [20, i < 2 ? 19 : 6], a: [4, 1] });
    addMatch(env, `q-${randomBytes(12).toString('hex')}`, [[vikram, m, { left: i === 5 }], [sneha]], now - (i + 1) * 60 * MIN);
  }
  for (const [from, to, body] of [
    [ravi, vikram, { reason: 'cheat', ctx: 'match', words: 'Every shot a headshot from across the map' }],
    [priya, vikram, { reason: 'cheat', ctx: 'room', ctx_id: running }],
    [neha, vikram, { reason: 'abuse_chat', ctx: 'chat', words: XSS, lines: [`${XSS} you all`, 'gg ez'] }],
    [arjun, xss, { reason: 'name', ctx: 'card' }],
  ]) {
    const r = await post(env, from, '/v1/reports/send', { target: to.id, ...body });
    assert.equal(r.status, 200, JSON.stringify(r.body));
  }
  q(env, "UPDATE reports SET why = 'shadow' WHERE target = ? AND reason = 'cheat'", vikram.id);
  const pool = { matches: 6, r: [54, 6], s: [84, 12], h: [120, 62], a: [24, 6], left: 1, flags: { R: 0, S: 0, H: 1, A: 0 }, since: 0 };
  q(env, 'INSERT INTO report_checks (target, at, verdict, matches, detail) VALUES (?, ?, ?, ?, ?)', vikram.id, now, 'ban', 6, JSON.stringify(pool));
  return { ravi, priya, arjun, xss, sneha, gone, old, fresh, vikram, neha, rich, stuck, running, early: 52 - 1 };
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
// failures a step makes on purpose (a lost answer): the text of the console line or request
const expected = new Set();
const meant = (text) => [...expected].some((x) => text.includes(x));

// the sizes the panel is made for: a phone, a tablet, a desktop
const SIZES = {
  phone: { viewport: { width: 360, height: 780 }, deviceScaleFactor: 2, isMobile: true, hasTouch: true },
  tablet: { viewport: { width: 768, height: 1024 }, deviceScaleFactor: 1, isMobile: true, hasTouch: true },
  desktop: { viewport: { width: 1366, height: 768 }, deviceScaleFactor: 1 },
};

let current = null; // the page being driven (for a screenshot when a step fails)

async function open(browser, size, origin) {
  const ctx = await browser.newContext({ ...SIZES[size], locale: 'en-IN', timezoneId: 'Asia/Kolkata', permissions: ['clipboard-read', 'clipboard-write'] });
  const page = await ctx.newPage();
  watch(page, origin, size);
  current = page;
  return { ctx, page };
}

function watch(page, origin, tag) {
  page.on('console', (m) => {
    // (an API answer of 4xx is logged by Chrome as "Failed to load resource": the page shows it;
    // the answers themselves are checked below)
    if ((m.type() === 'error' || m.type() === 'warning') && !m.text().startsWith('Failed to load resource: the server responded with a status of 4') && !meant(m.text())) {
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
  page.on('requestfailed', (r) => {
    if (!meant(r.url())) problems.push(`${tag} request failed: ${r.url()} ${r.failure() && r.failure().errorText}`);
  });
}

// the page has loaded (no skeleton, no progress bar)
const settled = (page) => page.waitForFunction(() => !document.querySelector('main[aria-busy]') && !document.querySelector('.progress.on'));

// What every screen must be: no wider than the screen, no <img> (player text put in as markup),
// every target (every link too) at least 44 x 44 px, every control named for a screen reader, every
// big number on one line inside its card, a UPI id broken only after its "@" or a dot, a field's
// error in place of its hint, not beside it. A link inside a line of text (a player's name, a
// reference) gets its 44 px from padding over the text around it: a tap near each edge of that
// box must reach the link, not a box that clips it or another link over it. Then a screenshot.
async function check(page, tag, out, name, fullPage = true) {
  await settled(page);
  await page.waitForTimeout(200);
  const view = page.viewportSize().width;
  const found = await page.evaluate((wide) => {
    const res = { width: document.documentElement.scrollWidth, imgs: document.querySelectorAll('img').length, toasts: document.querySelectorAll('.toast').length, small: [], unnamed: [], cut: [], split: [], strips: [], twice: [], unseen: [], bare: [] };
    const what = (el) => `${el.tagName.toLowerCase()}${typeof el.className === 'string' && el.className ? `.${el.className.trim().split(/\s+/).join('.')}` : ''} "${(el.textContent || el.getAttribute('aria-label') || el.getAttribute('placeholder') || '').trim().slice(0, 30)}"`;
    const top = document.querySelector('dialog[open]') || document;
    // (shown: not in a closed DETAILS, not hidden)
    const shown = (el) => el.checkVisibility({ visibilityProperty: true, checkVisibilityCSS: true });
    // (the toasts are gone in a few seconds: out of the way while the links are tried)
    const toasts = [...document.querySelectorAll('.toasts')];
    for (const t of toasts) t.style.visibility = 'hidden';
    const scrolled = [document.scrollingElement, ...document.querySelectorAll('*')].filter((e) => e.scrollHeight > e.clientHeight || e.scrollWidth > e.clientWidth).map((e) => [e, e.scrollLeft, e.scrollTop]);
    for (const el of top.querySelectorAll('a.nm, a.ref')) {
      if (!shown(el)) continue;
      el.scrollIntoView({ block: 'center', inline: 'nearest', behavior: 'instant' });
      const r = el.getBoundingClientRect();
      const [x, y] = [r.left + r.width / 2, r.top + r.height / 2];
      for (const [px, py] of [[r.left + 3, y], [r.right - 3, y], [x, r.top + 3], [x, r.bottom - 3]]) {
        const at = document.elementFromPoint(px, py);
        if (at && el.contains(at)) continue;
        res.cut.push(`${what(el)} (${Math.round(r.width)}x${Math.round(r.height)}): a tap ${Math.round(px - r.left)}, ${Math.round(py - r.top)} px into it reaches ${at ? what(at) : 'nothing'}`);
        break;
      }
    }
    for (const [e, left, y] of scrolled) e.scrollTo(left, y);
    for (const t of toasts) t.style.visibility = '';
    // a UPI id on two lines breaks after its "@" or a dot, not inside a word
    for (const el of top.querySelectorAll('.copy .mono')) {
      if (!shown(el) || !el.textContent.includes('@')) continue;
      let [y0, seen] = [null, ''];
      for (const t of el.childNodes) {
        if (t.nodeType !== Node.TEXT_NODE) continue;
        for (let i = 0; i < t.length; i++) {
          const rg = document.createRange();
          rg.setStart(t, i);
          rg.setEnd(t, i + 1);
          const y = Math.round(rg.getBoundingClientRect().top);
          if (y0 !== null && y > y0 + 2 && !/[@.]$/.test(seen)) res.split.push(`the UPI id "${el.textContent}" breaks inside a word: "${seen}" / "${el.textContent.slice(seen.length)}"`);
          [y0, seen] = [y, seen + t.data[i]];
        }
      }
    }
    // a big number (a card's figure) is never split over two lines, nor wider than its box
    for (const el of top.querySelectorAll('.stat-value, .wallet-value')) {
      if (!shown(el)) continue;
      const box = el.getBoundingClientRect();
      for (const t of el.childNodes) {
        if (t.nodeType !== Node.TEXT_NODE || !t.textContent.trim()) continue;
        const rg = document.createRange();
        rg.selectNodeContents(t);
        const lines = new Set([...rg.getClientRects()].map((r) => Math.round(r.top))).size;
        const r = rg.getBoundingClientRect();
        if (lines > 1) res.split.push(`"${t.textContent}" on ${lines} lines`);
        else if (r.right > box.right + 1 || r.left < box.left - 1) res.split.push(`"${t.textContent}" ${Math.round(r.width)} px wide in ${Math.round(box.width)} px`);
      }
    }
    for (const el of top.querySelectorAll('button, input, select, textarea, summary, a')) {
      const r = el.getBoundingClientRect();
      if (!r.width || !r.height || !shown(el)) continue;
      // (a radio or a checkbox inside a label: the label is the target)
      const boxed = (el.type === 'checkbox' || el.type === 'radio') && el.closest('label');
      if (!boxed && (r.width < 44 || r.height < 44)) res.small.push(`${what(el)} ${Math.round(r.width)}x${Math.round(r.height)}`);
      const named = el.matches('input, select, textarea')
        ? el.labels.length > 0 || el.hasAttribute('aria-label') || el.hasAttribute('aria-labelledby')
        : (el.textContent || '').trim() !== '' || el.hasAttribute('aria-label');
      if (!named) res.unnamed.push(what(el));
    }
    // every section has a heading of its own, not only its inner sections' (the map of the page a
    // screen reader moves by)
    for (const el of top.querySelectorAll('section')) {
      if (![...el.querySelectorAll('h1, h2, h3, h4, h5, h6')].some((x) => x.closest('section') === el)) res.bare.push(what(el).slice(0, 60));
    }
    // a field with an error shows the error alone: its hint hides (not the same words twice)
    for (const f of top.querySelectorAll('.field')) {
      const [hint, err] = [f.querySelector(':scope > .field-hint'), f.querySelector(':scope > .field-err')];
      if (hint && err && shown(hint) && shown(err)) res.twice.push(`"${hint.textContent}" and "${err.textContent}"`);
    }
    // and the words that say what is wrong are in sight, not under the open sheet's buttons
    for (const e of top.querySelectorAll('.sheet-body .field-err')) {
      if (!shown(e)) continue;
      const [r, b] = [e.getBoundingClientRect(), e.closest('.sheet-body').getBoundingClientRect()];
      if (r.top < b.top - 1 || r.bottom > b.bottom + 1) res.unseen.push(`"${e.textContent}" is at ${Math.round(r.top)} to ${Math.round(r.bottom)} px, the sheet shows ${Math.round(b.top)} to ${Math.round(b.bottom)}`);
    }
    // a strip of tabs or chips shows its chosen one whole, not behind an edge or its fade; on a
    // tablet or a desktop a player's tabs are all in sight (no swiping with a mouse)
    for (const strip of top.querySelectorAll('.seg, .chips')) {
      if (!shown(strip)) continue;
      const s = strip.getBoundingClientRect();
      const on = strip.querySelector('[aria-current="page"], [aria-current="true"], [aria-selected="true"]');
      if (on) {
        const r = on.getBoundingClientRect();
        const [from, to] = [s.left + (strip.classList.contains('more-l') ? 40 : 0), s.right - (strip.classList.contains('more-r') ? 40 : 0)];
        if (r.left < from - 1 || r.right > to + 1) res.strips.push(`${what(on)} is out of sight: ${Math.round(r.left - s.left)} to ${Math.round(r.right - s.left)} px of a ${Math.round(s.width)} px strip`);
      }
      if (wide && strip.matches('[role="tablist"]') && strip.scrollWidth > strip.clientWidth + 1) res.strips.push(`the tabs "${strip.getAttribute('aria-label')}" do not all fit: ${strip.scrollWidth} px in ${strip.clientWidth}`);
    }
    return res;
  }, tag !== 'phone');
  if (found.width > view) problems.push(`${tag} ${name}: the page is ${found.width} px wide on a ${view} px screen`);
  if (found.imgs) problems.push(`${tag} ${name}: an <img> element is on the page (text put in as markup?)`);
  if (found.toasts > 1) problems.push(`${tag} ${name}: ${found.toasts} messages at once (they pile up over the page: one at a time)`);
  for (const x of [...new Set(found.small)].slice(0, 6)) problems.push(`${tag} ${name}: smaller than 44 px: ${x}`);
  for (const x of [...new Set(found.cut)].slice(0, 6)) problems.push(`${tag} ${name}: a link's tap area is cut: ${x}`);
  for (const x of [...new Set(found.split)].slice(0, 6)) problems.push(`${tag} ${name}: ${x.startsWith('the UPI id') ? x : `a big number does not fit: ${x}`}`);
  for (const x of [...new Set(found.strips)].slice(0, 6)) problems.push(`${tag} ${name}: ${x}`);
  for (const x of [...new Set(found.twice)].slice(0, 6)) problems.push(`${tag} ${name}: a field shows its hint and its error at once: ${x}`);
  for (const x of [...new Set(found.unseen)].slice(0, 6)) problems.push(`${tag} ${name}: a field's error is out of sight: ${x}`);
  for (const x of [...new Set(found.unnamed)].slice(0, 6)) problems.push(`${tag} ${name}: no name for a screen reader: ${x}`);
  for (const x of [...new Set(found.bare)].slice(0, 6)) problems.push(`${tag} ${name}: a section with no heading: ${x}`);
  const file = join(out, `${tag}-${name}.png`);
  await page.screenshot({ path: file, fullPage });
  shots.push(file);
}

const title = (page, name) => page.getByRole('heading', { level: 1, name, exact: true }).waitFor();
const sheet = (page, name) => page.getByRole('dialog', { name, exact: true });
// the message after a change: there, alone (a new one takes the last one's place at once), with
// its X, never over what has the keyboard once the page is drawn again (the button pressed, or the
// next one: the owner's next tap), and never over what must stay in reach while it shows: a tap on
// a tab of the bottom bar, or on the open sheet's CANCEL and YES, reaches it (Playwright's own
// click would only wait for the message to go: the middle of each is tried as a finger would)
async function toast(page, text) {
  const t = page.locator('.toasts .toast').filter({ hasText: text }).first();
  await t.waitFor();
  const n = await page.locator('.toast').count();
  assert.ok(n <= 1, `"${text}" is one of ${n} messages at once: they pile up over the page (one at a time)`);
  await t.locator('.toast-x').waitFor();
  await settled(page);
  const under = await page.evaluate(() => {
    const m = document.querySelector('.toasts');
    const f = document.activeElement;
    if (!m || !m.querySelector('.toast') || !f || f === document.body || m.contains(f)) return '';
    const [a, b] = [m.getBoundingClientRect(), f.getBoundingClientRect()];
    const over = a.left < b.right && b.left < a.right && a.top < b.bottom && b.top < a.bottom;
    return over ? `${f.tagName.toLowerCase()} "${(f.getAttribute('aria-label') || f.textContent || '').trim().slice(0, 30)}"` : '';
  });
  assert.equal(under, '', `the message "${text}" lies over what has the keyboard`);
  const hidden = await page.evaluate(() => {
    if (!document.querySelector('.toasts .toast')) return ['(the message went before it was tried)'];
    const open = document.querySelector('dialog.sheet[open]');
    const keep = open ? [...open.querySelectorAll('.sheet-foot button')] : [...document.querySelectorAll('nav.tabbar a, nav.tabbar button')];
    const out = [];
    for (const el of keep.filter((x) => x.checkVisibility())) {
      const r = el.getBoundingClientRect();
      const at = document.elementFromPoint(r.left + r.width / 2, r.top + r.height / 2);
      if (!at || !el.contains(at)) out.push(`${(el.getAttribute('aria-label') || el.textContent).trim()}: a tap reaches ${at && at.closest('.toast') ? 'the message' : at ? at.tagName.toLowerCase() : 'nothing'}`);
    }
    return out;
  });
  assert.deepEqual(hidden, [], `while "${text}" shows, the bottom bar and the sheet's buttons stay in reach`);
}
const tab = (page, name) => page.locator('nav.tabbar').getByRole('link', { name }).click();
// where the keyboard is: "button ADD", "h1 PLAYER" (never "body": a keyboard or screen reader user
// would have to start again from the top)
const focused = (page) => page.evaluate(() => {
  const a = document.activeElement;
  if (!a || a === document.body) return 'body';
  return `${a.tagName.toLowerCase()} ${(a.getAttribute('aria-label') || a.textContent || '').trim().slice(0, 40)}`;
});

async function login(page, base, password) {
  await page.goto(base);
  await page.getByLabel('NAME').fill('owner');
  await page.getByLabel('PASSWORD', { exact: true }).fill(password);
  await page.getByRole('button', { name: 'LOG IN' }).click();
  await title(page, 'HOME');
  await settled(page);
}

async function phone(browser, base, origin, env, d, out) {
  const tag = 'phone';
  const { ctx, page } = await open(browser, tag, origin);

  // the way in: a wrong password, then the right one
  await page.goto(base);
  await page.getByLabel('NAME').fill('owner');
  await page.getByLabel('PASSWORD', { exact: true }).fill('not the password at all');
  await page.getByRole('button', { name: 'LOG IN' }).click();
  await page.getByText('Wrong name or password.').waitFor();
  await check(page, tag, out, '01-login-wrong');
  await page.getByLabel('PASSWORD', { exact: true }).fill(PASSWORD);
  await page.getByRole('button', { name: 'LOG IN' }).click();
  await title(page, 'HOME');
  await page.getByText('PAYMENTS TO REFUND').waitFor();
  await check(page, tag, out, '02-home');
  // (on a phone MONEY IN THE GAME and DOWNLOADS are one card each: their rows touch, no gaps)
  const lists = await page.evaluate(() =>
    [...document.querySelectorAll('.grid-list')].map((g) => [...g.children].every((c, i, all) => !i || Math.abs(c.getBoundingClientRect().top - all[i - 1].getBoundingClientRect().bottom) < 1.5)),
  );
  assert.deepEqual(lists, [true, true], 'HOME on a phone: MONEY IN THE GAME and DOWNLOADS one card each');

  // BONUS TO ALL: the one-time "Welcome bonus" for the players from before it existed
  await page.getByRole('button', { name: 'GIVE A BONUS' }).click();
  let s = sheet(page, 'BONUS TO ALL');
  await s.getByLabel('COINS FOR EACH PLAYER').fill('10');
  await s.getByLabel('REASON (PLAYERS READ IT)').fill('Welcome bonus');
  await s.getByRole('button', { name: 'REVIEW' }).click();
  await s.getByRole('button', { name: 'YES, GIVE IT' }).waitFor();
  await s.locator('dd').filter({ hasText: String(d.early) }).first().waitFor();
  await check(page, tag, out, '03-bonus-review', false);
  await s.getByRole('button', { name: 'YES, GIVE IT' }).click();
  await toast(page, `Bonus given: 10 COINS each to ${d.early} players.`);
  assert.equal(q1(env, "SELECT COUNT(*) AS n FROM ledger WHERE kind = 'admin_bonus' AND note = 'Welcome bonus'").n, d.early);
  assert.equal(q1(env, "SELECT COUNT(*) AS n FROM admin_log WHERE action = 'bonus_all'").n, 1);
  // the same again: nobody left to pay
  await page.getByRole('button', { name: 'GIVE A BONUS' }).click();
  s = sheet(page, 'BONUS TO ALL');
  await s.getByLabel('COINS FOR EACH PLAYER').fill('10');
  await s.getByLabel('REASON (PLAYERS READ IT)').fill('welcome BONUS');
  await s.getByRole('button', { name: 'REVIEW' }).click();
  await s.getByText('No player would get it', { exact: false }).waitFor();
  await s.getByRole('button', { name: 'CANCEL' }).click();
  await s.waitFor({ state: 'detached' });

  // the MORE menu (it closes with Esc, as with the phone's back gesture)
  await page.locator('nav.tabbar').getByRole('button', { name: 'MORE' }).click();
  s = sheet(page, 'MORE');
  await s.getByRole('link', { name: /AUDIT LOG/ }).waitFor();
  await check(page, tag, out, '04-more', false);
  await page.keyboard.press('Escape');
  await s.waitFor({ state: 'detached' });

  // WITHDRAWALS: copy a UPI id, PAID with a note (a double tap sends one answer), REJECT with a reason
  await tab(page, /WITHDRAWALS/);
  await title(page, 'WITHDRAWALS');
  // (the message from HOME, if still there, is back over the bottom bar: the keyboard has left
  // the button it went up for, and the top of this page is free)
  await settled(page);
  assert.equal(await page.locator('.toasts.up .toast').count(), 0, 'a message from HOME still waits at the top of WITHDRAWALS');
  await check(page, tag, out, '05-withdrawals');
  const ravi = page.locator('div.wd').filter({ hasText: 'ravi.kumar@ybl' }).first();
  // (one answer, not two: the button turns into a check; only a screen reader hears it said)
  await ravi.getByRole('button', { name: 'Copy the UPI id' }).click();
  await ravi.locator('.copy .icon-btn.done').waitFor();
  await page.locator('.toasts .sr').filter({ hasText: 'Copied the UPI id.' }).waitFor({ state: 'attached' });
  assert.equal(await page.locator('.toast').count(), 0, 'copying shows no message over the page: its button says it');
  let answers = 0;
  page.on('request', (r) => {
    if (r.url().endsWith('/api/withdrawals/answer')) answers += 1;
  });
  await ravi.getByRole('button', { name: 'PAID', exact: true }).click();
  s = sheet(page, 'MARK AS PAID');
  await s.getByLabel(/NOTE/).fill('UTR 998877665544');
  // a browser that refuses the clipboard: the copy's message (a problem: 8 s) inside the sheet
  // leaves its CANCEL and YES in reach
  await page.evaluate(() => {
    navigator.clipboard.writeText = () => Promise.reject(new Error('refused'));
    document.execCommand = () => false;
  });
  await s.getByRole('button', { name: 'Copy the UPI id' }).click();
  await toast(page, 'Copying did not work here: select the UPI id and copy it.');
  await page.evaluate(() => {
    delete navigator.clipboard.writeText;
    delete document.execCommand;
  });
  await check(page, tag, out, '06-withdrawal-done', false);
  await s.getByRole('button', { name: 'YES, I PAID IT' }).dblclick();
  await toast(page, 'Marked as paid: ₹100 to ravi.kumar@ybl.');
  assert.equal(answers, 1, 'a double tap on YES sent one answer');
  // (the answered row has no PAID any more: the keyboard is on the next request's PAID)
  assert.equal(await focused(page), 'button PAID', 'the focus after PAID');
  // a tap closes a message (it does not stay its seconds over the page)
  const paidMsg = page.locator('.toasts .toast').filter({ hasText: 'Marked as paid' });
  await paidMsg.click();
  await paidMsg.waitFor({ state: 'detached', timeout: 1000 });
  const priya = page.locator('div.wd').filter({ hasText: 'priya.s@okaxis' });
  await priya.getByRole('button', { name: 'REJECT', exact: true }).click();
  s = sheet(page, 'REJECT THIS REQUEST');
  await s.getByRole('button', { name: 'YES, REJECT' }).click();
  await s.getByText('Write the reason: the player reads it.').waitFor();
  await s.getByLabel('REASON (THE PLAYER READS IT)').fill('UPI id does not exist');
  await s.getByRole('button', { name: 'YES, REJECT' }).click();
  await toast(page, 'Rejected: 100 DIAMONDS went back to Priya Sharma.');
  assert.equal(q1(env, "SELECT COUNT(*) AS n FROM withdrawals WHERE pid = ? AND state = 'paid' AND note = 'UTR 998877665544'", d.ravi.id).n, 1);
  assert.deepEqual(q(env, 'SELECT state, note FROM withdrawals WHERE pid = ?', d.priya.id), [{ state: 'rejected', note: 'UPI id does not exist' }]);
  await check(page, tag, out, '07-withdrawals-answered');
  // I AM PAYING THIS NOW: the UPI id and PAID come with it
  const long = page.locator('div.wd').filter({ hasText: 'Player 45' });
  assert.equal(await long.getByRole('button', { name: 'PAID', exact: true }).count(), 0, 'no PAID before the claim');
  await long.getByRole('button', { name: 'I AM PAYING THIS NOW' }).click();
  s = sheet(page, 'I AM PAYING THIS NOW');
  await check(page, tag, out, '07-claim-sheet', false);
  await s.getByRole('button', { name: 'YES, I AM PAYING IT' }).click();
  const { upi } = q1(env, "SELECT upi FROM withdrawals WHERE pid = ? AND state = 'requested'", d.rich.id);
  await toast(page, `Now pay ₹100 to ${upi}, then press PAID.`);
  await long.getByText('You are paying this').waitFor();
  await long.getByRole('button', { name: 'PAID', exact: true }).waitFor();
  await check(page, tag, out, '07-withdrawals-claimed');
  // the four states fit a phone's width; ALL, the last, in sight
  await page.locator('nav.seg').getByRole('link', { name: 'ALL', exact: true }).click();
  await page.waitForURL(/state=all/);
  await settled(page);
  if (!(await page.locator('nav.seg').evaluate((el) => el.scrollWidth <= el.clientWidth))) problems.push(`${tag} 07-withdrawals-all: the four WITHDRAWALS states do not fit a phone's width`);
  await check(page, tag, out, '07-withdrawals-all');
  // BOUNCED: the bank sent the paid one back
  const back = page.locator('div.wd').filter({ hasText: 'UTR 998877665544' });
  const had = q1(env, 'SELECT win_coins FROM accounts WHERE id = ?', d.ravi.id).win_coins;
  await back.getByRole('button', { name: 'BOUNCED' }).click();
  s = sheet(page, 'THE BANK SENT IT BACK');
  await check(page, tag, out, '07-bounced-sheet', false);
  await s.getByRole('button', { name: 'YES, IT CAME BACK' }).dblclick();
  await toast(page, '100 DIAMONDS went back to Ravi Kumar.');
  assert.equal(q1(env, 'SELECT win_coins FROM accounts WHERE id = ?', d.ravi.id).win_coins, had + 100, 'BOUNCED gave the DIAMONDS back once');
  await page.locator('div.wd').filter({ hasText: 'the bank sent the money back' }).waitFor();
  await check(page, tag, out, '07-withdrawals-bounced');

  // PLAYERS: all of them, a search, an order
  await tab(page, 'PLAYERS');
  await title(page, 'PLAYERS');
  await page.locator('p.lede').filter({ hasText: '55 players in all.' }).waitFor();
  await check(page, tag, out, '08-users');
  await page.getByRole('searchbox', { name: /Search players/ }).fill('pri');
  await page.keyboard.press('Enter');
  await page.locator('p.lede').filter({ hasText: '1 player found for “pri”.' }).waitFor();
  await page.getByRole('link', { name: /Priya Sharma/ }).waitFor();
  await page.getByRole('link', { name: 'MOST COINS' }).click();
  await page.waitForURL(/sort=deposit/);
  await page.getByRole('link', { name: 'MOST DIAMONDS' }).click();
  await page.waitForURL(/sort=winning/);
  await check(page, tag, out, '08-users-diamonds');
  // the player with a fortune: the long numbers fit their cards, whole
  await page.goto(`${base}#/user/${d.rich.id}`);
  await page.getByRole('heading', { level: 2, name: 'Player 45', exact: true }).waitFor();
  await check(page, tag, out, '08-user-rich');

  // one player (named like an attack): the name is text; ADD coins with a reason like an attack
  await page.goto(`${base}#/user/${d.xss.id}`);
  await page.getByRole('heading', { level: 2, name: XSS, exact: true }).waitFor();
  await check(page, tag, out, '09-user');
  const dep = q1(env, 'SELECT coins - win_coins AS dep FROM accounts WHERE id = ?', d.xss.id).dep;
  await page.getByRole('button', { name: 'ADD', exact: true }).click();
  s = sheet(page, 'ADD OR MINUS');
  // too much first: the error says what is wrong, in place of the hint
  await s.getByLabel('AMOUNT').fill('500000');
  await s.getByRole('button', { name: 'REVIEW' }).click();
  await s.getByText('5,00,000 is more than 1,00,000.').waitFor();
  await check(page, tag, out, '10-add-too-much', false);
  await s.getByLabel('AMOUNT').fill('50');
  await s.getByLabel('REASON (THE PLAYER READS IT)').fill(`Cup winner ${XSS}`);
  await s.getByRole('button', { name: 'REVIEW' }).click();
  await s.getByText(`Added by admin: Cup winner ${XSS}`).waitFor();
  await check(page, tag, out, '10-add-review', false);
  // the answer is lost on the way back (the server made the change): YES again does not add twice
  let lose = true;
  expected.add('/api/user/coins').add('ERR_CONNECTION_RESET');
  await page.route('**/api/user/coins', async (route) => {
    if (!lose) return route.continue();
    lose = false;
    await route.fetch();
    return route.abort('connectionreset');
  });
  await s.getByRole('button', { name: 'YES, ADD' }).click();
  await s.getByText('No answer from the server. Check your internet, then press YES, ADD again: nothing is done twice.').waitFor();
  assert.equal(q1(env, 'SELECT coins - win_coins AS dep FROM accounts WHERE id = ?', d.xss.id).dep, dep + 50);
  await check(page, tag, out, '10-add-lost-answer', false);
  await s.getByRole('button', { name: 'YES, ADD' }).click();
  await toast(page, 'Done already: nothing more changed.');
  assert.equal(q1(env, 'SELECT coins - win_coins AS dep FROM accounts WHERE id = ?', d.xss.id).dep, dep + 50);
  await page.unroute('**/api/user/coins');
  expected.clear();
  // and a second ADD of the same is a new change
  await page.getByRole('button', { name: 'ADD', exact: true }).click();
  s = sheet(page, 'ADD OR MINUS');
  await s.getByLabel('AMOUNT').fill('50');
  await s.getByLabel('REASON (THE PLAYER READS IT)').fill(`Cup winner ${XSS}`);
  await s.getByRole('button', { name: 'REVIEW' }).click();
  await s.getByRole('button', { name: 'YES, ADD' }).click();
  await toast(page, `Done. ${XSS} has ${dep + 100} COINS and`);
  assert.equal(q1(env, 'SELECT coins - win_coins AS dep FROM accounts WHERE id = ?', d.xss.id).dep, dep + 100);
  // the page is drawn again with the new coins: the keyboard is back on its ADD button
  await settled(page);
  assert.equal(await focused(page), 'button ADD', 'the focus after a change');

  // BLOCK (a wrong name, then the name typed), then UNBLOCK
  await page.getByRole('button', { name: 'BLOCK', exact: true }).click();
  s = sheet(page, 'BLOCK THIS PLAYER');
  await s.getByLabel('REASON', { exact: true }).fill('Abusive chat');
  await s.getByLabel(/TYPE THE PLAYER/).fill('someone else');
  await s.getByRole('button', { name: 'YES, BLOCK' }).click();
  await s.getByText("That is not this player's name", { exact: false }).waitFor();
  await s.getByLabel(/TYPE THE PLAYER/).fill(XSS);
  await s.getByRole('button', { name: 'YES, BLOCK' }).click();
  await toast(page, `Blocked: ${XSS}. Coin actions refused now, online play within an hour.`);
  assert.equal(q1(env, 'SELECT blocked FROM accounts WHERE id = ?', d.xss.id).blocked, 1);
  await page.getByText('BLOCKED', { exact: true }).first().waitFor();
  await check(page, tag, out, '11-user-blocked');
  await page.getByRole('button', { name: 'UNBLOCK', exact: true }).first().click();
  s = sheet(page, 'UNBLOCK THIS PLAYER');
  await s.getByRole('button', { name: 'YES, UNBLOCK' }).click();
  await toast(page, 'Unblocked: the player is back online within 10 minutes, or at once after a restart.');
  assert.equal(q1(env, 'SELECT blocked FROM accounts WHERE id = ?', d.xss.id).blocked, 0);

  // DELETE (the waiting withdrawal is rejected on the way)
  await page.goto(`${base}#/user/${d.gone.id}`);
  await page.getByRole('heading', { level: 2, name: 'Gone Player', exact: true }).waitFor();
  await settled(page);
  await page.getByRole('button', { name: 'DELETE', exact: true }).click();
  s = sheet(page, 'DELETE THIS PLAYER');
  // WRITTEN OFF: the deposit, and the diamonds with the waiting withdrawal's (it comes back first)
  const g = q1(env, "SELECT coins - win_coins AS dep, win_coins AS win, (SELECT SUM(amount) FROM withdrawals WHERE pid = ? AND state = 'requested') AS wait FROM accounts WHERE id = ?", d.gone.id, d.gone.id);
  assert.ok(g.wait > 0, 'the demo player has a withdrawal waiting');
  const nf = new Intl.NumberFormat('en-IN');
  assert.equal((await s.locator('.receipt dd').nth(0).textContent()).replace(/\s+/g, ' ').trim(), `${nf.format(g.dep)} coins and ${nf.format(g.win + g.wait)} diamonds`);
  assert.equal(await s.locator('.receipt dd').nth(1).textContent(), `${nf.format(g.win)} + ${nf.format(g.wait)} waiting = ${nf.format(g.win + g.wait)}`);
  await s.getByLabel('REASON (THE PLAYER MAY READ IT)').fill('Asked to start again');
  await s.getByLabel(/TYPE THE PLAYER/).fill(d.gone.id.slice(0, 8));
  await check(page, tag, out, '12-delete', false);
  await s.getByRole('button', { name: 'YES, DELETE FOR EVER' }).click();
  await toast(page, 'Deleted. Its history stays on this page.');
  assert.equal(q1(env, 'SELECT id FROM accounts WHERE id = ?', d.gone.id), null);
  assert.equal(JSON.parse(q1(env, "SELECT detail FROM admin_log WHERE action = 'delete' AND target = ?", d.gone.id).detail).written_off.winning, g.win + g.wait, 'what the sheet said');
  await page.getByText('DELETED', { exact: true }).first().waitFor();
  // (no DELETE button any more: the keyboard goes to the page title)
  await settled(page);
  assert.equal(await focused(page), 'h1 PLAYER', 'the focus after a delete');
  await check(page, tag, out, '13-user-deleted');

  // a moved account
  await page.goto(`${base}#/user/${d.old.id}`);
  await page.getByText('MOVED TO A NEW PHONE', { exact: true }).waitFor();
  await check(page, tag, out, '14-user-moved');

  // TRANSACTIONS: a filter, the bonus rows by reference, the coin orders
  await page.goto(`${base}#/tx`);
  await title(page, 'TRANSACTIONS');
  await settled(page);
  await page.getByRole('button', { name: /FILTERS/ }).click();
  await page.getByLabel('KIND').selectOption('gift');
  await page.getByRole('button', { name: 'APPLY' }).click();
  await page.waitForURL(/kind=gift/);
  await page.getByText('Gift to Ravi Kumar').first().waitFor();
  await check(page, tag, out, '15-tx-gifts');
  const ref = q1(env, "SELECT ref FROM ledger WHERE kind = 'admin_bonus' LIMIT 1").ref;
  await page.goto(`${base}#/tx?ref=${ref}`);
  await page.getByText('Bonus: Welcome bonus').first().waitFor();
  await page.getByRole('link', { name: 'COIN ORDERS' }).click();
  await page.getByText('Paid after the player was deleted: no coins were added. Send ₹20 back by UPI.').waitFor();
  await check(page, tag, out, '16-tx-orders');
  // HOME's PAYMENTS TO REFUND: its filter among the order states, in sight
  await page.goto(`${base}#/home`);
  await title(page, 'HOME');
  await page.getByRole('link', { name: /PAYMENTS TO REFUND/ }).click();
  await page.waitForURL(/state=orphan/);
  await page.getByText('Paid after the player was deleted: no coins were added. Send ₹20 back by UPI.').waitFor();
  await check(page, tag, out, '16-tx-to-refund');
  await page.getByRole('button', { name: 'REFUNDED BY UPI' }).click();
  s = sheet(page, 'REFUNDED BY UPI');
  await check(page, tag, out, '16-refunded-sheet', false);
  await s.getByRole('button', { name: 'YES, I WILL SEND IT BACK' }).click();
  await toast(page, 'Marked. Now send ₹20 back by UPI.');
  await page.getByText('NOTHING TO REFUND').waitFor();
  await page.goto(`${base}#/tx?tab=orders&state=upi_refunded`);
  await page.getByText('Refunded by UPI by owner', { exact: false }).waitFor();
  await check(page, tag, out, '16-tx-refunded');

  // ROOMS: the page does not load (no internet): it says so, without a word about changes, and
  // TRY AGAIN loads it
  expected.add('/api/rooms').add('ERR_INTERNET_DISCONNECTED');
  await page.route('**/api/rooms?*', (route) => route.abort('internetdisconnected'));
  await page.goto(`${base}#/rooms?state=open`);
  await page.getByText('THIS PAGE DID NOT LOAD').waitFor();
  await page.getByText('No answer from the server. Check your internet, then press TRY AGAIN.').waitFor();
  await check(page, tag, out, '17-rooms-no-answer', false);
  await page.unroute('**/api/rooms?*');
  expected.clear();
  await page.getByRole('button', { name: 'TRY AGAIN' }).click();
  // FORCE REFUND of the stuck one
  await title(page, 'ROOMS');
  const room = page.locator('div.room').filter({ hasText: 'STUCK ROOM' });
  await room.getByText('STUCK', { exact: true }).waitFor();
  await room.getByRole('button', { name: 'FORCE REFUND' }).click();
  s = sheet(page, 'FORCE REFUND');
  await s.getByRole('button', { name: 'YES, REFUND' }).click();
  await s.getByText('Write the reason.').waitFor();
  await s.getByLabel('REASON', { exact: true }).fill('Host left');
  await check(page, tag, out, '17-refund', false);
  await s.getByRole('button', { name: 'YES, REFUND' }).click();
  await toast(page, 'Refunded: every entry fee went back. The room has ended.');
  assert.equal(q1(env, 'SELECT state FROM challenges WHERE tid = ?', d.stuck).state, 'refunded');

  // SETTINGS: the notice (text like an attack), a switch, a refused value, MAINTENANCE on and off
  await page.goto(`${base}#/settings`);
  await title(page, 'SETTINGS');
  await check(page, tag, out, '18-settings');
  await page.getByRole('button', { name: 'Change NOTICE' }).click();
  s = sheet(page, 'NOTICE');
  // (what old games do: said at once and again before YES, and not on every row of the page)
  const oldGames = s.getByText('Old games (1.13.0 and older) do not show it.');
  await oldGames.waitFor();
  await s.getByLabel('NEW TEXT').fill('Diwali cup at 8 PM <script>alert(2)</script>');
  await s.getByRole('button', { name: 'REVIEW' }).click();
  await s.getByRole('button', { name: 'YES, SAVE' }).waitFor();
  await oldGames.waitFor();
  assert.equal(await page.locator('.sets .set-old').count(), 0, 'SETTINGS: what old games do is said with CHANGE, not on the page');
  await check(page, tag, out, '18-settings-review', false);
  await s.getByRole('button', { name: 'YES, SAVE' }).click();
  await toast(page, 'NOTICE saved. Phones follow within 5 minutes.');
  assert.equal(q1(env, "SELECT v FROM config WHERE k = 'notice'").v, JSON.stringify('Diwali cup at 8 PM <script>alert(2)</script>'));
  await settled(page);
  await page.getByRole('button', { name: 'Change SWITCHES' }).click();
  s = sheet(page, 'SWITCHES');
  await s.getByRole('switch', { name: /GIFTS/ }).uncheck();
  await s.getByRole('button', { name: 'REVIEW' }).click();
  await s.getByRole('button', { name: 'YES, SAVE' }).click();
  await toast(page, 'SWITCHES saved. Phones follow');
  assert.equal(JSON.parse(q1(env, "SELECT v FROM config WHERE k = 'features'").v).gift, false);
  await settled(page);
  await page.getByRole('button', { name: 'Change ROOM FEES' }).click();
  s = sheet(page, 'ROOM FEES');
  await s.getByLabel('NEW AMOUNTS').fill('5, 10, 10');
  await s.getByRole('button', { name: 'REVIEW' }).click();
  await s.getByText('Each amount only once.').waitFor();
  await check(page, tag, out, '19-settings-refused', false);
  await s.getByRole('button', { name: 'CANCEL' }).click();
  // (a pack that sells a coin for less than ₹1: refused where it is typed)
  await page.getByRole('button', { name: 'Change COIN PACKS' }).click();
  s = sheet(page, 'COIN PACKS');
  await s.getByLabel('PRICE ₹').last().fill('1');
  await s.getByRole('button', { name: 'REVIEW' }).click();
  await s.getByText('A coin costs ₹1 or more: with a cheaper one every phone turns WITHDRAW off.').waitFor();
  await check(page, tag, out, '19-packs-refused', false);
  await s.getByRole('button', { name: 'CANCEL' }).click();
  await page.getByRole('button', { name: 'Change NEW ONLINE MATCHES' }).click();
  s = sheet(page, 'NEW ONLINE MATCHES');
  await s.getByRole('switch', { name: 'NEW ONLINE MATCHES' }).uncheck();
  await s.getByRole('button', { name: 'REVIEW' }).click();
  await s.getByRole('button', { name: 'YES, SAVE' }).waitFor();
  await check(page, tag, out, '19-matches-off-review', false);
  await s.getByRole('button', { name: 'YES, SAVE' }).click();
  await toast(page, 'NEW ONLINE MATCHES saved. Phones follow');
  assert.equal(q1(env, "SELECT v FROM config WHERE k = 'match_open'").v, 'false');
  await settled(page);
  await page.getByRole('button', { name: 'Change MAINTENANCE' }).click();
  s = sheet(page, 'MAINTENANCE');
  await s.getByLabel('NEW TEXT').fill('Back at 9 PM');
  await s.getByRole('button', { name: 'REVIEW' }).click();
  await s.getByText('Coins and new online matches close within a minute. Matches under way go on.').waitFor();
  await s.getByRole('button', { name: 'YES, SAVE' }).click();
  await toast(page, 'MAINTENANCE saved. Phones follow');
  assert.equal(q1(env, "SELECT v FROM config WHERE k = 'maintenance'").v, JSON.stringify('Back at 9 PM'));
  // one tap of a finger on HOME while the message shows opens HOME (it never only closes the message)
  const home = await page.locator('nav.tabbar').getByRole('link', { name: 'HOME' }).boundingBox();
  assert.equal(await page.locator('.toasts .toast').count(), 1, 'the message still shows');
  await page.touchscreen.tap(home.x + home.width / 2, home.y + home.height / 2);
  await title(page, 'HOME');
  await page.getByText('MAINTENANCE: COINS AND NEW MATCHES CLOSED').waitFor();
  await check(page, tag, out, '20-home-closed');
  await page.getByRole('link', { name: 'CHANGE IN SETTINGS' }).first().click();
  await title(page, 'SETTINGS');
  await settled(page);
  await page.getByRole('button', { name: 'Change MAINTENANCE' }).click();
  await sheet(page, 'MAINTENANCE').getByRole('button', { name: 'RESET TO DEFAULT' }).click();
  s = sheet(page, 'RESET MAINTENANCE');
  await s.getByRole('button', { name: 'YES, RESET' }).click();
  await toast(page, 'MAINTENANCE is back to its default.');
  assert.equal(q1(env, "SELECT v FROM config WHERE k = 'maintenance'"), null);

  // REPORTS (MORE): the reported players; NO VIOLATION for the one named like an attack; Vikram's
  // page (a paid room, his words and copied lines as text, the check in shadow, his matches), BAN
  // (a note first), then LIFT that tells his reporters
  await page.locator('nav.tabbar').getByRole('button', { name: 'MORE' }).click();
  await sheet(page, 'MORE').getByRole('link', { name: /REPORTS/ }).click();
  await title(page, 'REPORTS');
  await page.locator('a.row').filter({ hasText: 'Vikram' }).getByText('3 WAITING', { exact: true }).waitFor();
  await check(page, tag, out, '21-reports');
  await page.locator('a.row').filter({ hasText: 'OFFENSIVE NAME' }).click();
  await title(page, 'REPORT');
  await page.getByRole('heading', { level: 2, name: XSS, exact: true }).waitFor();
  await page.getByRole('button', { name: 'NO VIOLATION', exact: true }).click();
  s = sheet(page, 'NO VIOLATION');
  await check(page, tag, out, '22-report-clear', false);
  await s.getByRole('button', { name: 'YES, NO VIOLATION' }).click();
  await toast(page, '1 report reads NO VIOLATION FOUND now.');
  assert.deepEqual(q(env, 'SELECT state, decider FROM reports WHERE target = ?', d.xss.id), [{ state: 'clear', decider: 'owner' }]);
  await page.goto(`${base}#/report/${d.vikram.id}`);
  await page.getByRole('heading', { level: 2, name: 'Vikram', exact: true }).waitFor();
  await page.getByText(`“${XSS}”`, { exact: true }).waitFor();
  await page.getByText(`${XSS} you all`, { exact: true }).waitFor();
  await page.getByText('WOULD BAN', { exact: true }).waitFor();
  await page.getByText('IN A PAID ROOM NOW', { exact: false }).first().waitFor();
  await check(page, tag, out, '23-report');
  await page.getByRole('tab', { name: /MATCHES/ }).click();
  await page.getByText('THEIR NEWEST REFEREED MATCHES').waitFor();
  await check(page, tag, out, '23-report-matches');
  await page.getByRole('button', { name: 'BAN', exact: true }).click();
  s = sheet(page, 'BAN FROM ONLINE MATCHES');
  await s.getByRole('button', { name: 'REVIEW' }).click();
  await s.getByText('Write a note: why you ban them.').waitFor();
  await s.getByLabel(/NOTE/).fill(`Headshots in every match ${XSS}`);
  await s.getByRole('button', { name: 'REVIEW' }).click();
  await s.getByRole('button', { name: 'YES, BAN' }).waitFor();
  await check(page, tag, out, '24-ban-review', false);
  await s.getByRole('button', { name: 'YES, BAN' }).click();
  await toast(page, '3 reports read ACTION TAKEN now.');
  const ban = q1(env, 'SELECT id, reason, note, lifted FROM player_bans WHERE account = ?', d.vikram.id);
  assert.deepEqual([ban.reason, ban.note, ban.lifted], ['cheat', `Headshots in every match ${XSS}`, 0]);
  assert.equal(q1(env, "SELECT COUNT(*) AS n FROM reports WHERE target = ? AND state = 'action'", d.vikram.id).n, 3);
  await page.getByRole('tab', { name: /BANS/ }).click();
  await page.getByText('HOLDS NOW', { exact: true }).waitFor();
  await check(page, tag, out, '25-report-banned');
  await page.getByRole('button', { name: 'LIFT', exact: true }).click();
  s = sheet(page, 'LIFT THIS BAN');
  await s.getByRole('switch', { name: /TELL THE REPORTERS/ }).check();
  await check(page, tag, out, '26-lift', false);
  await s.getByRole('button', { name: 'YES, LIFT' }).click();
  await toast(page, 'Lifted. 3 reports read NO VIOLATION FOUND now.');
  assert.equal(q1(env, 'SELECT lifted FROM player_bans WHERE id = ?', ban.id).lifted, 1);
  assert.equal(q1(env, "SELECT COUNT(*) AS n FROM reports WHERE target = ? AND state = 'clear'", d.vikram.id).n, 3);

  // ADMIN: a new password; the audit log
  await page.goto(`${base}#/admin`);
  await title(page, 'ADMIN');
  await check(page, tag, out, '21-admin');
  await page.getByLabel('CURRENT PASSWORD').fill(PASSWORD);
  await page.getByLabel('NEW PASSWORD', { exact: true }).fill('a brand new long passphrase 9');
  await page.getByLabel('NEW PASSWORD AGAIN').fill('a brand new long passphrase 9');
  await page.getByRole('button', { name: 'CHANGE PASSWORD' }).click();
  await toast(page, 'Password changed. Your other logins have ended.');
  await page.goto(`${base}#/log`);
  await title(page, 'AUDIT LOG');
  await page.locator('.logrow').filter({ hasText: 'BONUS TO ALL' }).first().waitFor();
  await check(page, tag, out, '22-log');
  await page.getByLabel('ACTION').selectOption('block');
  await page.waitForURL(/action=block/);
  await page.getByText('Reason: Abusive chat').waitFor();
  await page.getByLabel('ACTION').selectOption('reports_ban');
  await page.waitForURL(/action=reports_ban/);
  await page.locator('.logrow').filter({ hasText: 'For CHEATING OR HACKS' }).waitFor();
  await check(page, tag, out, '22-log-ban');
  await ctx.close();
}

// every page on a wider screen; on the desktop LOG OUT EVERYWHERE at the end
async function wider(browser, size, base, origin, d, out) {
  const { ctx, page } = await open(browser, size, origin);
  await login(page, base, 'a brand new long passphrase 9');
  await check(page, size, out, '01-home');
  for (const [name, hash, head] of [
    ['02-withdrawals', '#/withdrawals?state=all', 'WITHDRAWALS'],
    ['03-users', '#/users', 'PLAYERS'],
    ['04-user', `#/user/${d.ravi.id}`, 'PLAYER'],
    ['05-user-attack', `#/user/${d.xss.id}`, 'PLAYER'],
    ['06-tx', '#/tx', 'TRANSACTIONS'],
    ['07-orders', '#/tx?tab=orders', 'TRANSACTIONS'],
    ['08-rooms', '#/rooms', 'ROOMS'],
    ['09-settings', '#/settings', 'SETTINGS'],
    ['10-admin', '#/admin', 'ADMIN'],
    ['11-log', '#/log', 'AUDIT LOG'],
    ['13-reports', '#/reports?view=all', 'REPORTS'],
    ['14-report', `#/report/${d.vikram.id}`, 'REPORT'],
  ]) {
    await page.goto(`${base}${hash}`);
    await title(page, head);
    await check(page, size, out, name);
  }
  await page.goto(`${base}#/home`);
  await title(page, 'HOME');
  await settled(page);
  await page.getByRole('button', { name: 'GIVE A BONUS' }).click();
  await sheet(page, 'BONUS TO ALL').waitFor();
  await check(page, size, out, '12-bonus-sheet', false);
  await page.keyboard.press('Escape');
  if (size === 'desktop') {
    await page.goto(`${base}#/admin`);
    await title(page, 'ADMIN');
    await settled(page);
    await page.getByRole('button', { name: 'LOG OUT EVERYWHERE' }).click();
    await sheet(page, 'LOG OUT EVERYWHERE').getByRole('button', { name: 'YES, LOG OUT EVERYWHERE' }).click();
    await page.getByText('You are logged out everywhere.').waitFor();
    await page.goto(`${base}#/users`);
    await page.getByRole('button', { name: 'LOG IN' }).waitFor();
  }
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
    await wider(browser, 'tablet', base, server.origin, d, out);
    await wider(browser, 'desktop', base, server.origin, d, out);
  } catch (e) {
    problems.push(`stopped: ${e && e.stack ? e.stack.split('\n').slice(0, 6).join('\n') : e}`);
    if (current && !current.isClosed()) await current.screenshot({ path: join(out, 'stopped-here.png') }).catch(() => {});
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
  console.log('ui_smoke: every step worked; no script error, CSP report, dialog, outside request, page too wide, small or cut target, split number, hidden tab or error, unnamed control or section without a heading.');
}

await main();
