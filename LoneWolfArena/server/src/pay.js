// BUY COINS through TranzUPI (a UPI QR the player scans). The API key is the Worker secret
// TRANZUPI_KEY and never leaves the server. A payment counts only after TranzUPI's
// check-order-status says SUCCESS for the order, with the amount paid; the coins are added once
// (a state guard in the same D1 batch). Bought coins go to coins (config ALLOW_PAID_STAKES).
//
// NOTHING WAITS ON A PERSON (design/MONEY_AUTO.txt D1-D17, E1-E3; SERVER.txt BUY COINS):
// - Three things ask TranzUPI about an order: its webhook (through wa-pay), the PAY page's poll
//   (GET /v1/buy/<oid>) and the cron (sweepOrders), which asks every OPEN order (pending or failed,
//   not closed, made from config ORDERS_WATCHED_FROM on) on its own schedule, the one due first
//   first: config ORDER_CHECKS after it was made, FAILED_CHECKS after TranzUPI said FAILURE. A check
//   without a usable answer counts for nothing: the order is asked again after MISS_WAIT, doubling
//   up to MISS_WAIT_MAX (no reply: TranzUPI is down) or ODD_WAIT_MAX (a reply that says nothing
//   usable about it). An open order ends by an answered check past its last time (closed: "No
//   payment came"), or, when TranzUPI still gives no usable answer ORDER_GIVE_UP after that, by the
//   next check (closed: "never confirmed"), so nothing waits for TranzUPI for good; its webhook
//   still credits a payment confirmed later.
// - The owner settles by hand an unfinished order made before ORDERS_WATCHED_FROM: only its webhook asks.
// - SUCCESS credits the order whatever it was (pending, failed, closed), once: the coins go to the
//   account the player uses now (HOME: through RESTORE COINS), or nowhere when that account was
//   deleted ('orphan': while the Worker variable CREDIT_ON_RETURN is on, credited when the same
//   phone makes that account again, creditOnReturn; until then, or for good, the admin panel shows
//   it to refund by UPI, and the owner marks it REFUNDED BY UPI before he sends the money back:
//   'upi_refunded', final, admin/src/books.js). A closed order still hears
//   its webhook (TranzUPI rechecks late payments): SUCCESS credits it, FAILURE watches it again as a
//   failed one, no word yet answers 503 so that TranzUPI sends it again.
// - Another amount than the price: what was paid is credited, at the order's own coins per rupee,
//   rounded down to whole coins (TranzUPI has no refund API: its public page shows none, and the money
//   goes straight into the owner's UPI account); the order is rewritten to what happened (inr = paid,
//   coins = credited; asked_inr, asked_coins = what the QR asked), so BOUGHT, tools/fill_bought.sql
//   and the admin panel count what was paid. Less than one coin's price: nothing can be credited, the
//   order is closed with the amount kept, and says so.
// - Every call to TranzUPI gives up after a few seconds (PAY_WAIT, POLL_WAIT, BUY_WAIT): a gateway
//   that never answers holds no call, no webhook and no cron run.
// - Every order says in plain words where it stands (orderReason: GET /v1/buy/<oid>, /v1/tx).
import { authenticate } from './auth.js';
import {
  BUY_WAIT,
  DAY,
  FAILED_CHECKS,
  MINUTE,
  MISS_WAIT,
  MISS_WAIT_MAX,
  ODD_WAIT_MAX,
  ORDER_GIVE_UP,
  ORDERS_PER_DAY,
  ORDERS_WATCHED_FROM,
  ORDER_CHECKS,
  ORDER_SWEEP_MS,
  ORDER_SWEEP_N,
  ORDER_TTL_S,
  PAY_BASE,
  PAY_WAIT,
  POLLS_A_MINUTE,
  POLL_GAP,
  POLL_WAIT,
  SAME_UTR_WITHIN,
  SELF_URL,
  SWEEP_MISSES,
  returnCredit,
} from './config.js';
import { HttpError, bad, ok, parseJson, readBody } from './http.js';
import { noteRows } from './notify.js';
import { INR_MAX, cfgOf, settings } from './settings.js';
import { randomHex, rupeesOf, toHex, utf8 } from './util.js';
import { withdrawalView } from './withdraw.js';

export const OID_RE = /^WA[0-9A-F]{24}$/;
export const WEBHOOK_PATHS = new Set(['/ntoaa/api/payment-webhook', '/api/payment-webhook']);
// The most a webhook's body may hold (TranzUPI posts a few short fields): past it the call is
// answered 413 "big" before anything is read from the database (wa-pay keeps the same limit).
export const WEBHOOK_MAX = 8192;

// THE WEBHOOK TOKEN (optional): the Worker secret TRANZUPI_HOOK_TOKEN, 32 to 128 of A-Z a-z 0-9 _ -,
// the same value as wa-pay's (pay/src/index.js). Not set: the webhook is taken on WEBHOOK_PATHS, as
// before. Set: only on <path>/<token> for either of them (where wa-pay sends it on), and the plain
// paths answer 404 "route" as any unknown path. Set but of another form: every webhook path answers
// 404 (one log line an isolate says so, never the value). No log line prints a webhook path.
const HOOK_TOKEN_RE = /^[A-Za-z0-9_-]{32,128}$/;
const hookSaid = new WeakSet(); // the bindings (one an isolate) the wrong form was logged for

function hookToken(env) {
  const t = env?.TRANZUPI_HOOK_TOKEN;
  if (t === undefined || t === null || (typeof t === 'string' && t.trim() === '')) return null;
  if (typeof t === 'string' && HOOK_TOKEN_RE.test(t)) return t;
  const seen = env.DB !== null && typeof env.DB === 'object' ? env.DB : env;
  if (!hookSaid.has(seen)) {
    hookSaid.add(seen);
    console.error('wa-api: the webhook token has the wrong form (32 to 128 of A-Z a-z 0-9 _ -): every webhook path answers 404');
  }
  return false;
}

// Whether a call on this path is TranzUPI's webhook now (src/index.js).
export function webhookPath(pathname, env) {
  const token = hookToken(env);
  if (token === null) return WEBHOOK_PATHS.has(pathname);
  if (token === false) return false;
  const cut = pathname.lastIndexOf('/');
  return cut > 0 && WEBHOOK_PATHS.has(pathname.slice(0, cut)) && sameToken(pathname.slice(cut + 1), token);
}

// A fetch that gives up after `wait` ms, its answer read by `read` within the same time: null when
// it fails, does not answer in time or its answer cannot be read.
async function fetchWithin(url, init, wait, read) {
  const ac = new AbortController();
  const timer = setTimeout(() => ac.abort(new Error('timeout')), Math.max(0, wait));
  try {
    return await read(await fetch(url, { ...init, signal: ac.signal }));
  } catch {
    return null;
  } finally {
    clearTimeout(timer);
  }
}

// The company's key as it is used: without the blank or the line end that a paste into the dashboard can leave.
const keyOf = (env) => String(env.TRANZUPI_KEY ?? '').trim();

function gateway(env, path, fields, wait) {
  const body = new URLSearchParams({ user_token: keyOf(env), ...fields });
  return fetchWithin(PAY_BASE + path, { method: 'POST', body, headers: { accept: 'application/json' } }, wait, (r) => r.json());
}

const clip = (v, n = 40) => (typeof v === 'string' || typeof v === 'number' ? String(v).replace(/[^\x20-\x7e]/g, '').slice(0, n) : '');
// What TranzUPI said when it made no order, for the log: its status and its words, short, and never the key.
function refusal(env, j) {
  if (j === null) return 'no answer';
  const words = [j?.message, j?.msg, j?.error].find((v) => typeof v === 'string' && v !== '') ?? '';
  const key = keyOf(env);
  return `status ${clip(String(j?.status), 20)}, "${clip(key ? words.replaceAll(key, '(the key)') : words, 120)}"`;
}
const paise = (v) => Math.round(Number(v) * 100);
const inrOf = (p) => `${Math.floor(p / 100)}.${String(p % 100).padStart(2, '0')}`;

// An order the cron (and an order's poll) still asks TranzUPI about: pending or failed, not closed,
// and made from config ORDERS_WATCHED_FROM on.
export const isOpen = (o) => (o.state === 'pending' || o.state === 'failed') && !o.closed_at && o.created >= ORDERS_WATCHED_FROM;
// An order the owner settles by hand: pending or failed and not closed, but made before
// ORDERS_WATCHED_FROM, so no automatic check asks TranzUPI about it (only its webhook decides it,
// as it decides a closed order: config.js).
export const byHand = (o) => (o.state === 'pending' || o.state === 'failed') && !o.closed_at && o.created < ORDERS_WATCHED_FROM;

// POST /v1/buy {pack} -> {oid, pack, coins, inr, qr_svg (base64 SVG), ttl (s), pay_url}. pack: the
// id of one of the runtime setting `packs` (400 "bad" else); its coins and price are taken from
// there now and kept with the order (a later change of the packs does not change an order). 502
// "pay" when TranzUPI does not make the order, or its QR cannot be read from the payment page, within
// BUY_WAIT for the two calls together: an order made but whose QR could not be read is closed at once
// (closed_at = created): nobody was shown a QR to pay, so it is never checked, never counts toward
// the day's ORDERS_PER_DAY and never shows in the player's orders; it is kept for the books (a
// payment TranzUPI still confirmed by its webhook would be credited). Except for the game 1.12
// (PAGE_GAME: the version its account's last hello gave), which shows OPEN PAYMENT PAGE (the
// payment service's own page, pay_url) when it gets no QR: it gets its order with qr_svg "", open
// and checked like any other, as before MONEY_AUTO D9 (1.13 and later have no such way to pay).
// The day's ORDERS_PER_DAY is read first (no order is made past it) and counted again inside the
// order's INSERT, so two calls at once cannot both pass it: an order refused there is stored closed
// at once like one without a QR (kept for the books; a payment its webhook still brings is credited
// as for any closed order) and answered 429 "slow" instead of its QR. The player's daily spending
// limit (the runtime setting buy_day_max_inr, money v3 B19; 0 = none, the default) is read and
// counted the same way: past it, 429 "slow" {why: "spend", limit, msg}.
const PAGE_GAME = /^1\.12(\.|$)/;

// The paise of this account's orders of the last DAY that count against buy_day_max_inr: paid, or
// still open (pending or failed and not closed: a payment may still come). An order closed unpaid
// (its checks ended, or it was never shown) counts no more. pid, since: the SQL of the account and
// of the moment the day starts.
const spentSql = (pid, since) => `COALESCE((SELECT SUM(CAST(ROUND(CAST(s.inr AS REAL) * 100) AS INTEGER)) FROM pay_orders s
  WHERE s.pid = ${pid} AND s.created > ${since} AND s.created >= (SELECT created FROM accounts WHERE id = ${pid})
    AND (s.state = 'paid' OR (s.state IN ('pending', 'failed') AND s.closed_at = 0))), 0)`;

// What else a new order must pass to be kept open, as SQL over the INSERT's binds: the daily
// spending limit (?14 its paise, 0 = none; ?15 this order's paise).
const SPEND_OK = `(?14 = 0 OR ${spentSql('?2', '?8 - ?12')} + ?15 <= ?14)`;

const spendErr = (limit) =>
  new HttpError(429, 'slow', { why: 'spend', limit, msg: `Your coin purchases have a limit of Rs ${limit} a day. Try again later.` });

export async function buy(cx) {
  const b = parseJson(cx.raw);
  const acct = await authenticate(cx);
  if (!keyOf(cx.env)) throw new HttpError(501, 'soon');
  const pack = (await cfgOf(cx)).packs.find((p) => p.id === b.pack);
  if (!pack) throw bad();
  const db = cx.env.DB;
  const now = cx.now;
  // (only this account's own orders: after an admin DELETE the same phone's new account has the
  // same id, and the old one's orders stay for the books)
  const limit = (await cfgOf(cx)).buy_day_max_inr;
  const n = await db
    .prepare(`SELECT COUNT(*) AS n, (SELECT ver FROM accounts WHERE id = ?1) AS ver, ${spentSql('?1', '?2')} AS spent FROM pay_orders
      WHERE pid = ?1 AND created > ?2 AND created >= (SELECT created FROM accounts WHERE id = ?1) AND closed_at != created`)
    .bind(acct.id, now - DAY)
    .first();
  if (Number(n.n) >= ORDERS_PER_DAY) throw new HttpError(429, 'slow');
  if (limit > 0 && Number(n.spent) + paise(pack.inr) > limit * 100) throw spendErr(limit);
  const oid = 'WA' + randomHex(12).toUpperCase();
  const vkey = randomHex(16);
  const until = Date.now() + BUY_WAIT; // (both calls together)
  // (remark1: a random word of this order alone, money v3 B8: TranzUPI is never told the player's
  // account id; the order id is what the owner looks up in ORDERS)
  const j = await gateway(
    cx.env,
    '/api/create-order',
    { amount: pack.inr, order_id: oid, redirect_url: SELF_URL + '/v1/pay/done', remark1: randomHex(16), remark2: pack.id, verify_key: vkey },
    BUY_WAIT
  );
  const url = String(j?.result?.payment_url || '');
  if (j?.status !== true || !url.startsWith(PAY_BASE + '/pay/')) {
    // (a wrong key and a used-up plan come this way too, and the player reads the same words for all of them)
    console.warn(`wa-api pay: ${oid}: TranzUPI made no order: ${refusal(cx.env, j)}`);
    throw new HttpError(502, 'pay');
  }
  // the QR and its life, from the hosted payment page, in what is left of BUY_WAIT
  const html = (await fetchWithin(url, {}, until - Date.now(), (r) => r.text())) || '';
  const qr = /id="qr-image"\s+src="data:image\/svg\+xml;base64,([A-Za-z0-9+/=]+)"/.exec(html)?.[1] || '';
  const t = /var ttl\s*=\s*(\d+)/.exec(html);
  const ttl = t ? Math.max(30, Math.min(Number(t[1]), 900)) : ORDER_TTL_S;
  const shown = qr !== '' || PAGE_GAME.test(String(n.ver ?? ''));
  // ?9 expires and ?10 the first check when it is kept open, ?11 shown, ?12 DAY, ?13 ORDERS_PER_DAY;
  // not kept open (no QR, or the day's orders are made): closed at once (closed_at = created)
  const kept = await db
    .prepare(
      `INSERT INTO pay_orders (oid, pid, pack, coins, inr, vkey, url, state, created, expires, next_check, closed_at)
       SELECT ?1, ?2, ?3, ?4, ?5, ?6, ?7, 'pending', ?8,
         CASE WHEN k.ok THEN ?9 ELSE ?8 END, CASE WHEN k.ok THEN ?10 ELSE 0 END, CASE WHEN k.ok THEN 0 ELSE ?8 END
       FROM (SELECT ?11 = 1
           AND (SELECT COUNT(*) FROM pay_orders WHERE pid = ?2 AND created > ?8 - ?12
             AND created >= (SELECT created FROM accounts WHERE id = ?2) AND closed_at != created) < ?13
           AND ${SPEND_OK} AS ok) k
       RETURNING closed_at`
    )
    .bind(oid, acct.id, pack.id, pack.coins, pack.inr, vkey, url, now, now + ttl * 1000, now + ORDER_CHECKS[0], shown ? 1 : 0, DAY, ORDERS_PER_DAY,
      limit * 100, paise(pack.inr))
    .first();
  if (!shown) throw new HttpError(502, 'pay');
  if (Number(kept.closed_at) !== 0) {
    console.warn(`wa-api pay: ${oid}: order closed at once: daily cap`);
    // (which cap: the count is read again; the decision was the INSERT's)
    const c = await db
      .prepare(`SELECT COUNT(*) AS n FROM pay_orders
        WHERE pid = ?1 AND created > ?2 AND created >= (SELECT created FROM accounts WHERE id = ?1) AND closed_at != created`)
      .bind(acct.id, now - DAY)
      .first();
    throw Number(c.n) >= ORDERS_PER_DAY || limit === 0 ? new HttpError(429, 'slow') : spendErr(limit);
  }
  return ok({ oid, pack: pack.id, coins: pack.coins, inr: pack.inr, qr_svg: qr, ttl, pay_url: url }, now);
}

// The state a player reads: a pending order whose QR ran out, or that is closed, is 'expired' (one
// still open may yet be credited: its reason says so). An order paid after its account was deleted
// ('orphan', which a phone that made that account again reads when THE CREDIT ON RETURN did not
// credit it: creditOnReturn) and one the owner refunded by UPI ('upi_refunded') read 'failed': no
// coins came to this account and none will, in a word 1.12-1.14 know and take as final (an unknown
// word would show as PENDING for good); its reason says the money goes back by UPI.
const shownState = (o, now) =>
  o.state === 'pending' && (o.closed_at > 0 || now > o.expires) ? 'expired' : o.state === 'upi_refunded' || o.state === 'orphan' ? 'failed' : o.state;

// Whether this poll of a player's open order asks TranzUPI: at most once in POLL_GAP for one order and
// POLLS_A_MINUTE times a minute for all of his (remembered by each isolate, as auth.js counts the reads;
// the webhook and the cron ask whatever the polls do). Our key's calls to TranzUPI stay few however
// often somebody polls.
const polls = new WeakMap(); // the database binding (one an isolate; the tests make many) -> {swept, by: account -> [{oid, at}]}

function mayAsk(db, pid, oid, now) {
  let p = polls.get(db);
  if (!p) polls.set(db, (p = { swept: now, by: new Map() }));
  const recent = (x) => x.at <= now && now - x.at < MINUTE;
  if (now - p.swept >= MINUTE || now < p.swept) {
    for (const [id, list] of p.by) if (!list.some(recent)) p.by.delete(id);
    p.swept = now;
  }
  const mine = (p.by.get(pid) ?? []).filter(recent);
  if (mine.length >= POLLS_A_MINUTE || mine.some((x) => x.oid === oid && now - x.at < POLL_GAP)) return false;
  p.by.set(pid, [...mine, { oid, at: now }]);
  return true;
}

// GET /v1/buy/<oid> -> {oid, state: pending | paid | failed | expired, coins, paid_coins, balance,
// win_coins, bought, reason} (an order paid while its account had been deleted reads failed unless
// the call that made the account again credited it, creditOnReturn; one the owner refunded by UPI
// reads failed too: shownState; coins: the pack's, or once paid what was credited; bought: the
// account's BOUGHT total in whole rupees, src/withdraw.js; reason: where the order stands, in plain
// words: orderReason). An open order is asked about first (isOpen: never one the owner settles by
// hand, byHand), but not at every poll (mayAsk); when TranzUPI does not answer within POLL_WAIT the
// stored state answers.
export async function buyState(cx, oid) {
  const acct = await authenticate(cx);
  const db = cx.env.DB;
  const ORDER = 'SELECT * FROM pay_orders WHERE oid = ?1 AND pid = ?2';
  const first = await db.prepare(ORDER).bind(oid, acct.id).first();
  if (!first) throw new HttpError(404, 'none');
  if (isOpen(first) && mayAsk(db, acct.id, oid, cx.now)) await confirm(cx.env, first, cx.now, POLL_WAIT);
  const [r, x] = await db.batch([
    db.prepare(ORDER).bind(oid, acct.id),
    db.prepare('SELECT coins, win_coins, paid_coins, bought_paise FROM accounts WHERE id = ?1').bind(acct.id),
  ]);
  const o = r.results[0] ?? first;
  const a = x.results[0];
  return ok(
    {
      oid,
      state: shownState(o, cx.now),
      coins: o.coins,
      paid_coins: a ? a.paid_coins : 0,
      balance: a ? a.coins : 0,
      win_coins: a ? a.win_coins : 0,
      bought: rupeesOf(a ? a.bought_paise : 0),
      reason: orderReason(o, cx.now),
    },
    cx.now
  );
}

// TranzUPI's word on an order: null when no reply came within `wait` ms (the call failed or timed
// out, or what came is not JSON: TranzUPI is down or slow); else {word, paise (the amount paid),
// utr}, word SUCCESS, FAILURE, PENDING ... or '' when the reply is not a usable word about this order
// (an error, another order, no status, a SUCCESS without a usable amount: none, 0 or less, more
// than INR_MAX rupees). An unusable reply is logged and never credited by a guess: the order is asked
// again, like a check without a reply.
const WORD_RE = /^[A-Z_]{2,24}$/;

async function ask(env, oid, wait) {
  const j = await gateway(env, '/api/check-order-status', { order_id: oid }, wait);
  if (j === null) return null;
  const r = j?.result;
  const word = r && typeof r === 'object' && String(r.orderId) === oid ? String(r.status ?? '').toUpperCase() : '';
  const p = word === 'SUCCESS' ? paise(r.amount) : 0;
  if (!WORD_RE.test(word) || (word === 'SUCCESS' && !(Number.isSafeInteger(p) && p > 0 && p <= INR_MAX * 100))) {
    const what =
      word === 'SUCCESS' ? 'SUCCESS without a usable amount' : `no usable word (status ${clip(String(j?.status), 20)}, message "${clip(j?.message, 60)}")`;
    console.warn(`wa-api pay: ${oid}: TranzUPI's reply has ${what}; asked again later`);
    return { word: '', paise: 0, utr: '' };
  }
  return { word, paise: p, utr: clip(r.utr) };
}

// Asks TranzUPI about an order (the PAY page's poll, the webhook): SUCCESS credits it, FAILURE makes
// a pending one failed. Returns TranzUPI's word ('' when it gave none in time).
async function confirm(env, o, now, wait) {
  const w = await ask(env, o.oid, wait);
  if (!w || !w.word) return '';
  if (w.word === 'SUCCESS') await credit(env, o, now, w);
  else if (w.word === 'FAILURE') await failed(env, o, now);
  return w.word;
}

// FAILURE: a pending order becomes failed and is watched from now on (FAILED_CHECKS): a bank debit
// that completes after all is still credited. A closed one (only its webhook asks about it then: a
// late try to pay it) is watched again the same way; one the owner settles by hand stays his
// (byHand: no check asks about it). Returns its state now.
async function failed(env, o, now) {
  if (o.state !== 'pending' || o.paid_at > 0) return o.state;
  const db = env.DB;
  const r = await db.batch([
    db
      .prepare(`UPDATE pay_orders SET state = 'failed', failed_at = ?2, next_check = ?3, misses = 0, closed_at = 0
        WHERE oid = ?1 AND state = 'pending' AND paid_at = 0`)
      .bind(o.oid, now, now + FAILED_CHECKS[0]),
    db.prepare('SELECT state FROM pay_orders WHERE oid = ?1').bind(o.oid),
  ]);
  return r[1].results[0]?.state ?? o.state;
}

// The accounts the payment of an order of ?4 at ?3 (now) follows: ?4 itself and, when RESTORE COINS
// moved it into another account, that one, and so on (a payment that comes after the restore still
// counts for the player's account of now, as the recovery moved the old account's coins and BOUGHT
// total to the new one). The chain follows the ledger's recover_in rows (ref = the account moved,
// pid = the one it moved into, at = when), which an admin DELETE leaves: an account in the middle
// deleted after it moved on (a moved account the owner removed to free its place in max_accounts)
// does not cut it. After a DELETE the same phone comes back with the same id as a new account, so
// one id can have had several lives: a link counts only when no delete of the account it leaves lies
// between the moment the chain reached that account (now, for the buyer) and the link, so a new
// life's link is never taken for an old one's (and for a buyer deleted after it moved on, the payment
// is its new life's alone); an account counts only when its row is the life the link moved into
// (made before the link). tools/fill_bought.sql (migration 0009) counts the same from the other end.
// (pid, now: the SQL of the buyer's account and of the moment; ?4 and ?3 in credit's batch)
const hopsSql = (pid, now) => `WITH RECURSIVE hop(id, at, n) AS (
    SELECT ${pid}, ${now}, 0
    UNION ALL
    SELECT l.pid, l.at, hop.n + 1 FROM hop JOIN ledger l ON l.ref = hop.id AND l.kind = 'recover_in'
      WHERE hop.n < 32 AND NOT EXISTS (SELECT 1 FROM admin_log d WHERE d.action = 'delete' AND d.target = hop.id
        AND ((d.at > hop.at AND d.at < l.at) OR (d.at > l.at AND d.at <= hop.at))))`;
// (the buyer's own account counts whenever its row is there: a hello that made it again after this
// call's now, while this call waited for TranzUPI, made the life the payment is for)
const LIVES = 'FROM hop JOIN accounts a ON a.id = hop.id AND (a.created <= hop.at OR hop.n = 0)';
// BOUGHT: every account of the chain (the withdraw rule's total, src/withdraw.js).
export const boughtChainSql = (pid, now) => `${hopsSql(pid, now)} SELECT a.id ${LIVES}`;
const BOUGHT_CHAIN = boughtChainSql('?4', '?3');
// HOME: the account the coins go to: the last account of the chain that is there, unless that one
// moved on itself (the account it moved into is gone: deleted): then none, and the order is an
// orphan. A blocked account is its own home (it keeps its coins), as for the admin panel's REJECT.
// (The admin panel's CREDIT THIS ORDER credits the same way: admin/src/books.js creditOrder.)
export const payHomeSql = (pid, now) => `${hopsSql(pid, now)} SELECT id FROM (SELECT a.id, a.closed, a.moved_to ${LIVES} ORDER BY hop.n DESC LIMIT 1)
  WHERE NOT (closed = 1 AND moved_to != '')`;
const HOME = payHomeSql('?4', '?3');
// (the coins and the buy row only where this batch made the order paid)
const MINE = "EXISTS (SELECT 1 FROM pay_orders WHERE oid = ?1 AND op = ?2 AND state = 'paid')";

// The payment of an order came (w: TranzUPI's SUCCESS with the amount paid). One batch, which only
// changes a pending or failed order that no SUCCESS reached before (open or closed: the first
// SUCCESS wins, so a payment is credited once whatever asks, in whatever order). With a HOME, the
// order becomes 'paid' and its coins and 'buy' ledger row go there, and what was paid is added to
// the BOUGHT total of the order's account and of the accounts it was restored into; with none (the
// player's account was deleted), the order becomes 'orphan' (paid_at and the UTR kept): no coins go
// anywhere, nothing is bought, and the panel shows the order to be refunded by UPI, until the same
// phone makes that account again (creditOnReturn, while CREDIT_ON_RETURN is on: return_credit says
// whether it was on now). Another amount than the price: the coins of what
// was paid (see the top); less than one coin: the order is closed instead (paid_at, the UTR and the
// amount kept) and 'closed' is returned. Returns the order's state after the batch (the cron counts
// it).
async function credit(env, o, now, w) {
  const db = env.DB;
  const askedInr = o.asked_inr || o.inr;
  const askedCoins = o.asked_coins || o.coins;
  const asked = paise(askedInr);
  const same = w.paise === asked;
  const coins = same ? askedCoins : Math.floor((w.paise * askedCoins) / asked);
  const inr = same ? askedInr : inrOf(w.paise);
  // the INBOX (notify.js; nothing while the setting notes is off)
  const cfg = await settings(env, now);
  if (coins < 1) {
    console.error(`wa-api pay: ${o.oid}: paid less than one coin's price; closed without coins`);
    const r = await db.batch([
      db
        .prepare(`UPDATE pay_orders SET closed_at = ?2, next_check = 0, misses = 0, paid_at = ?2, utr = ?3, inr = ?4, asked_inr = ?5, asked_coins = ?6
          WHERE oid = ?1 AND state IN ('pending', 'failed') AND paid_at = 0`)
        .bind(o.oid, now, w.utr, inr, askedInr, askedCoins),
      db.prepare('SELECT state, paid_at FROM pay_orders WHERE oid = ?1').bind(o.oid),
      // paid_short to the order's HOME, when this batch closed it (r[1] is read: appended last)
      ...noteRows(db, cfg, {
        kind: 'paid_short',
        from: 'accounts',
        where: `id = (${payHomeSql('?3', '?2')})
          AND EXISTS (SELECT 1 FROM pay_orders WHERE oid = ?1 AND paid_at = ?2 AND closed_at = ?2 AND state IN ('pending', 'failed'))
          AND NOT EXISTS (SELECT 1 FROM notes x WHERE x.pid = accounts.id AND x.kind = 'paid_short' AND x.ref = ?1)`,
        params: [o.oid, now, o.pid],
        pid: 'id',
        ref: '?1',
        at: now,
      }),
    ]);
    const x = r[1].results[0];
    return x && x.paid_at > 0 && (x.state === 'pending' || x.state === 'failed') ? 'closed' : (x?.state ?? o.state);
  }
  const op = randomHex(16);
  const head = [o.oid, op, now, o.pid];
  // (paid_at: now, or the moment the buyer's account was made when a hello made it again after now,
  // so the payment falls in the life it is credited to, as tools/fill_bought.sql counts it; an
  // orphan made while CREDIT_ON_RETURN is on is marked to be credited on return: return_credit)
  const r = await db.batch([
    db
      .prepare(`UPDATE pay_orders SET state = CASE WHEN EXISTS (${HOME}) THEN 'paid' ELSE 'orphan' END,
          paid_at = MAX(?3, COALESCE((SELECT created FROM accounts WHERE id = ?4), 0)), utr = ?5, op = ?2,
          coins = ?6, inr = ?7, asked_inr = ?8, asked_coins = ?9, misses = 0,
          return_credit = CASE WHEN EXISTS (${HOME}) THEN 0 ELSE ?10 END
        WHERE oid = ?1 AND state IN ('pending', 'failed') AND paid_at = 0`)
      .bind(...head, w.utr, coins, inr, same ? '' : askedInr, same ? 0 : askedCoins, returnCredit(env) ? 1 : 0),
    db.prepare(`UPDATE accounts SET coins = coins + ?5 WHERE id = (${HOME}) AND ${MINE}`).bind(...head, coins),
    db
      .prepare(`INSERT INTO ledger (pid, d, pd, kind, ref, at, bal)
        SELECT id, ?5, 0, 'buy', ?1, (SELECT paid_at FROM pay_orders WHERE oid = ?1), coins FROM accounts WHERE id = (${HOME}) AND ${MINE}`)
      .bind(...head, coins),
    db.prepare(`UPDATE accounts SET bought_paise = bought_paise + ?5 WHERE id IN (${BOUGHT_CHAIN}) AND ${MINE}`).bind(...head, w.paise),
    // paid to the HOME, as its ledger row (the last statement is read: this goes before it)
    ...noteRows(db, cfg, { kind: 'paid', from: 'accounts', where: `id = (${HOME}) AND ${MINE}`, params: [...head, coins], pid: 'id', ref: '?1', num: '?5', at: now }),
    db.prepare('SELECT state FROM pay_orders WHERE oid = ?1').bind(o.oid),
  ]);
  if (r[0].meta.changes === 1) await markSameUtr(db, { oid: o.oid, pid: o.pid, utr: w.utr, inr }, now);
  return r.at(-1).results[0]?.state ?? 'paid'; // (made so by this batch or an earlier one)
}

// ONE BANK REFERENCE ON TWO ORDERS. A payment's UTR is one bank transfer's, so an order credited with
// the UTR of another paid order is a thing for the owner to look at: it is credited all the same (the
// player may be right), and marked, once, by a row of the panel's AUDIT LOG (user SERVER, action
// order_same_utr, on this order; its detail: the UTR, the other order, both players) and a line in the
// log. After the credit and apart from it: a mark that fails never holds a payment back.
const UTR_RE = /^(?=.*[0-9])[0-9A-Za-z]{6,40}$/; // (a word such as "NA" or "none" is no reference)

async function markSameUtr(db, o, now) {
  if (!UTR_RE.test(o.utr)) return;
  try {
    const u = await db
      .prepare('SELECT oid, pid FROM pay_orders WHERE created > ?1 AND utr = ?2 AND oid != ?3 AND paid_at > 0 ORDER BY paid_at LIMIT 1')
      .bind(now - SAME_UTR_WITHIN, o.utr, o.oid)
      .first();
    if (!u) return;
    console.warn(`wa-api pay: ${o.oid}: credited; its bank reference is on ${u.oid} too: for the owner to look at`);
    await db
      .prepare(`INSERT OR IGNORE INTO admin_log (at, user, action, target, detail, op) VALUES (?1, 'SERVER', 'order_same_utr', ?2, ?3, ?4)`)
      .bind(now, o.oid, JSON.stringify({ utr: o.utr, other: u.oid, player: o.pid, other_player: u.pid, inr: o.inr }), `utr:${o.oid}`)
      .run();
  } catch (e) {
    console.error(`wa-api pay: ${o.oid}: credited; looking for its bank reference on other orders failed: ${e && e.message ? e.message : e}`);
  }
}

// What was paid, in paise, from an order's inr ("10.00"): the rounding tools/fill_bought.sql uses.
const PAISE_SQL = 'CAST(ROUND(CAST(o.inr AS REAL) * 100) AS INTEGER)';

// THE CREDIT ON RETURN (MONEY_AUTO D13): the statements the hello batch that makes an account ends
// with (src/accounts.js createAccount; ?1 the id, ?2 that batch's op, which the new account row
// carries, ?3 now; on: the Worker variable CREDIT_ON_RETURN, config.js returnCredit). Every order
// of that id still 'orphan' (paid while its account was deleted: no coins went anywhere) that
// became one while the variable was on (return_credit 1) becomes 'paid' and goes to the account
// made: its coins (what was paid, as credit made them: D7), a 'buy' row each (the oldest payment
// first, then the oldest order; the balance after each) and what was paid added to BOUGHT. paid_at
// becomes that moment, the start of the account's life, so tools/fill_bought.sql counts the order
// for that life as for any order paid in it; orphan_at keeps when the payment came. It is what
// credit would do with the payment at that moment: a life made now is its own HOME, and its chain
// holds only itself (each link of the id's earlier lives lies before a delete of it). Nothing while
// the variable is off (every orphan then waits for the owner's refund by UPI), and never an orphan
// with return_credit 0: one from before migration 0012, or made while the variable was off, when
// the owner's panel may have had no REFUNDED BY UPI and he may have refunded it already. Once
// whatever races: only the batch that made the account credits (a hello refused, server full or
// the IP's limit, makes nothing and credits nothing; a second hello at the same moment fails on the
// id and writes nothing), and only an 'orphan': one the owner marked REFUNDED BY UPI
// ('upi_refunded', admin/src/books.js refundUpi) never; the mark and this batch at the same moment:
// one wins, as both need the order 'orphan'. An order of another id (one that moved into the
// account deleted, through RESTORE COINS) stays an orphan, as credit's HOME has it.
export function creditOnReturn(db, id, op, now, on, cfg = null) {
  if (!on) return [];
  const made = 'EXISTS (SELECT 1 FROM accounts WHERE id = ?1 AND op = ?2)';
  const mine = "o.pid = ?1 AND o.op = ?2 AND o.state = 'paid'";
  return [
    db
      .prepare(`UPDATE pay_orders SET state = 'paid', op = ?2, orphan_at = paid_at, paid_at = ?3
        WHERE pid = ?1 AND state = 'orphan' AND return_credit = 1 AND ${made}`)
      .bind(id, op, now),
    db
      .prepare(`INSERT INTO ledger (pid, d, pd, kind, ref, at, bal)
        SELECT a.id, o.coins, 0, 'buy', o.oid, ?3, a.coins + SUM(o.coins) OVER (ORDER BY o.orphan_at, o.created, o.oid ROWS UNBOUNDED PRECEDING)
        FROM pay_orders o JOIN accounts a ON a.id = o.pid AND a.op = ?2 WHERE ${mine} ORDER BY o.orphan_at, o.created, o.oid`)
      .bind(id, op, now),
    db
      .prepare(`UPDATE accounts SET coins = coins + (SELECT SUM(o.coins) FROM pay_orders o WHERE ${mine}),
          bought_paise = bought_paise + (SELECT SUM(${PAISE_SQL}) FROM pay_orders o WHERE ${mine})
        WHERE id = ?1 AND op = ?2 AND EXISTS (SELECT 1 FROM pay_orders o WHERE ${mine})`)
      .bind(id, op),
    // paid_back (INBOX), gated as the accounts UPDATE: never with no order credited, so it can
    // never write a NULL and fail the hello
    ...noteRows(db, cfg, {
      kind: 'paid_back',
      from: 'accounts a',
      where: `a.id = ?1 AND a.op = ?2 AND EXISTS (SELECT 1 FROM pay_orders o WHERE ${mine})`,
      params: [id, op, now],
      pid: 'a.id',
      num: `(SELECT SUM(o.coins) FROM pay_orders o WHERE ${mine})`,
      at: now,
    }),
  ];
}

// TranzUPI's webhook. wa-pay passes on every POST to the webhook's paths: form fields (as TranzUPI
// sends them), JSON (its top level, and a `data` or `result` object under it) or multipart, with
// order_id (or orderId) and verify_key (or verifyKey). Its word alone adds nothing: the order must
// be ours, the verify_key must match, and check-order-status decides. A refused call is logged (a
// wrong guess about TranzUPI's format shows there); the cron credits the payment all the same. It
// decides an order the owner settles by hand too (byHand: no automatic check asks about one, so a
// refused call leaves it to him), as it decides a closed one: a payment TranzUPI pushes to us is
// authoritative and is credited (ORDERS_WATCHED_FROM stops only the checks wa-api makes by itself).
export async function webhook(req, env, now) {
  if (req.method !== 'POST') return text(405, 'POST only');
  const type = req.headers.get('content-type') || '';
  // (past WEBHOOK_MAX: 413 "big" through the caller's catch, as any call with too big a body)
  const raw = new TextDecoder().decode(await readBody(req, WEBHOOK_MAX));
  let f;
  try {
    f = await fieldsOf(raw, type);
  } catch {
    f = null;
  }
  if (!f) return refused(400, 'bad', `a body that is not a form, JSON or multipart (${clip(type, 60)})`);
  const sig = req.headers.get('x-tranzupi-signature');
  if (sig && keyOf(env)) {
    const pairs = [...f.entries()].sort((a, b) => (a[0] < b[0] ? -1 : a[0] > b[0] ? 1 : 0)).map(([k, v]) => `${k}=${v}`);
    const key = await crypto.subtle.importKey('raw', utf8(keyOf(env)), { name: 'HMAC', hash: 'SHA-256' }, false, ['sign']);
    const want = toHex(await crypto.subtle.sign('HMAC', key, utf8(pairs.join('&'))));
    if (!same(want, sig.trim().toLowerCase())) return refused(401, 'bad signature', 'a signature that does not match');
  }
  const oid = f.get('order_id') || f.get('orderId') || '';
  if (!OID_RE.test(oid)) return text(200, 'OK'); // not one of ours: nothing to do, no retries
  const o = await env.DB.prepare('SELECT * FROM pay_orders WHERE oid = ?1').bind(oid).first();
  if (!o) {
    sayUnknown(env.DB, oid, now);
    return text(200, 'OK');
  }
  if (!same(f.get('verify_key') || f.get('verifyKey') || '', o.vkey)) return refused(401, 'bad verify_key', 'no matching verify_key');
  if (o.state === 'paid' || o.state === 'orphan' || o.paid_at > 0) return text(200, 'OK'); // (settled: upi_refunded has paid_at too)
  // 503 (TranzUPI sends it again) unless TranzUPI's word settles it: no word in time, or one that is
  // neither SUCCESS nor FAILURE (its status can lag its webhook, and a closed order has no checks)
  const word = await confirm(env, o, now, PAY_WAIT);
  return word === 'SUCCESS' || word === 'FAILURE' ? text(200, 'OK') : text(503, 'not confirmed yet');
}

// A webhook about an order of our own form that the database does not have. TranzUPI gets its 200 (it can
// do nothing about it), and the log says which order it was, UNKNOWN_LINES times a minute at the most:
// after a restore of the database, or a deploy that names another one, these lines are the only sign
// that payments come in which cannot be credited.
const UNKNOWN_LINES = 5;
const unknown = new WeakMap(); // the database binding (one an isolate) -> {at, n}: the lines since at

function sayUnknown(db, oid, now) {
  let u = unknown.get(db);
  if (!u || now < u.at || now - u.at >= MINUTE) unknown.set(db, (u = { at: now, n: 0 }));
  if (u.n++ < UNKNOWN_LINES) console.error(`wa-api webhook: ${oid} is not in the database: a payment for it cannot be credited`);
}

function refused(status, words, why) {
  console.warn(`wa-api webhook: refused, ${why}`);
  return text(status, words);
}

// A webhook's fields (URLSearchParams: the first of a name counts), or null.
async function fieldsOf(raw, type) {
  const t = type.toLowerCase();
  if (t.includes('json')) {
    const v = JSON.parse(raw);
    if (v === null || typeof v !== 'object' || Array.isArray(v)) return null;
    const f = new URLSearchParams();
    const take = (obj) => {
      for (const [k, x] of Object.entries(obj)) {
        if ((typeof x === 'string' || typeof x === 'number' || typeof x === 'boolean') && !f.has(k)) f.append(k, String(x));
      }
    };
    take(v);
    for (const k of ['data', 'result']) if (v[k] && typeof v[k] === 'object' && !Array.isArray(v[k])) take(v[k]);
    return f;
  }
  if (t.includes('multipart/form-data')) {
    const form = await new Response(raw, { headers: { 'content-type': type } }).formData();
    const f = new URLSearchParams();
    for (const [k, x] of form) if (typeof x === 'string') f.append(k, x);
    return f;
  }
  return new URLSearchParams(raw); // a form, or a body without a type (as TranzUPI's always were)
}

// THE CRON'S ORDER CHECKS (MONEY_AUTO D4, D5, D6, E2, E3): asks TranzUPI about the open orders due
// now, the one due first first, at most ORDER_SWEEP_N a run, for at most ORDER_SWEEP_MS, stopping
// after SWEEP_MISSES calls in a row that got no reply at all (TranzUPI is down: the next run tries
// again; a reply that is no usable word does not stop the run). For each: SUCCESS credits it
// (credit); FAILURE makes a pending one failed and watched; another word sets its next check, or
// closes it when that was its last (nextCheck); no usable answer: asked again after MISS_WAIT,
// doubling with each miss in a row up to MISS_WAIT_MAX (no reply) or ODD_WAIT_MAX (a reply that is
// no usable word about the order), never later than giveUpAt, and from giveUpAt on closed instead
// (misses kept: orderReason says the payment service never confirmed it). An error with one order
// (D1) is logged and that order is asked again after MISS_WAIT_MAX, so it never holds the others
// back. The orders an older wa-api made (next_check 0, migration 0012) come after the others due,
// so a backlog of them never holds back the checks of new orders. An order made before config
// ORDERS_WATCHED_FROM (?3) is never selected (the owner settles it by hand: byHand), so it never
// takes a place in a run either; the index pay_orders_due still answers the question (created only
// filters the open orders it reads). Returns what it did: {asked, paid, closed, missed}.
export const DUE_SQL = `SELECT * FROM pay_orders WHERE state IN ('pending', 'failed') AND closed_at = 0 AND next_check <= ?1
  AND created >= ?3 ORDER BY next_check = 0, next_check, created LIMIT ?2`;
const LATER = 'UPDATE pay_orders SET misses = misses + 1, next_check = ?2 WHERE oid = ?1 AND state = ?3 AND closed_at = 0';
const GIVE_UP = 'UPDATE pay_orders SET misses = misses + 1, next_check = 0, closed_at = ?2 WHERE oid = ?1 AND state = ?3 AND closed_at = 0';

export async function sweepOrders(env, now) {
  const out = { asked: 0, paid: 0, closed: 0, missed: 0 };
  if (!keyOf(env)) return out;
  const db = env.DB;
  const due = await db.prepare(DUE_SQL).bind(now, ORDER_SWEEP_N, ORDERS_WATCHED_FROM).all();
  const end = Date.now() + ORDER_SWEEP_MS;
  let silent = 0; // calls in a row without a reply
  for (const o of due.results) {
    if (silent >= SWEEP_MISSES || Date.now() > end) break;
    out.asked++;
    try {
      const w = await ask(env, o.oid, PAY_WAIT);
      silent = w ? 0 : silent + 1;
      if (!w || !w.word) {
        out.missed++;
        const last = giveUpAt(o);
        if (now >= last) {
          console.warn(`wa-api pay: ${o.oid}: no usable answer from TranzUPI by ${new Date(last).toISOString()}; closed`);
          await db.prepare(GIVE_UP).bind(o.oid, now, o.state).run();
          out.closed++;
          continue;
        }
        const most = w ? ODD_WAIT_MAX : MISS_WAIT_MAX;
        await db.prepare(LATER).bind(o.oid, Math.min(now + Math.min(MISS_WAIT * 2 ** Math.min(o.misses, 16), most), last), o.state).run();
        continue;
      }
      if (w.word === 'SUCCESS') {
        const st = await credit(env, o, now, w);
        if (st === 'paid' || st === 'orphan') out.paid++;
        else out.closed++; // (less than one coin)
        continue;
      }
      if (w.word === 'FAILURE' && o.state === 'pending') {
        await failed(env, o, now);
        continue;
      }
      const next = nextCheck(o, now);
      await db
        .prepare(
          next
            ? 'UPDATE pay_orders SET next_check = ?2, misses = 0 WHERE oid = ?1 AND state = ?3 AND closed_at = 0'
            : 'UPDATE pay_orders SET closed_at = ?2, next_check = 0, misses = 0 WHERE oid = ?1 AND state = ?3 AND closed_at = 0'
        )
        .bind(o.oid, next || now, o.state)
        .run();
      if (!next) out.closed++;
    } catch (e) {
      console.error(`wa-api sweep: order ${o.oid} failed:`, e && e.message ? e.message : String(e));
      await db.prepare(LATER).bind(o.oid, now + MISS_WAIT_MAX, o.state).run().catch(() => {});
    }
  }
  return out;
}

// When an open order is checked next after an answered check at `now` that brought no payment: the
// next of ORDER_CHECKS after it was made (a failed one: of FAILED_CHECKS after TranzUPI first said
// FAILURE; one failed before migration 0012 counts from its creation), or 0 when none is left: that
// check was its last, and the order is closed.
export function nextCheck(o, now) {
  const failedOne = o.state === 'failed';
  const base = failedOne ? o.failed_at || o.created : o.created;
  const after = (failedOne ? FAILED_CHECKS : ORDER_CHECKS).find((x) => base + x > now);
  return after === undefined ? 0 : base + after;
}

// An open order's last check by its schedule: the last of ORDER_CHECKS after it was made (a failed
// one: of FAILED_CHECKS after TranzUPI first said FAILURE, as nextCheck counts). The first check
// TranzUPI answers from then on ends it (closed, or credited).
function lastCheck(o) {
  const failedOne = o.state === 'failed';
  const base = failedOne ? o.failed_at || o.created : o.created;
  return base + (failedOne ? FAILED_CHECKS : ORDER_CHECKS).at(-1);
}

// When the wait for TranzUPI's answer about an open order ends: ORDER_GIVE_UP after its last check.
// From then on a check without a usable answer closes it (sweepOrders), so no order stays open for
// good (an order TranzUPI does not know any more, a gateway that stays down or answers no JSON).
export const giveUpAt = (o) => lastCheck(o) + ORDER_GIVE_UP;

// Whether an open order waits only for TranzUPI's answer: a check it did not answer put its next
// check after its last one.
export const waitsForAnswer = (o) => o.next_check > lastCheck(o);

// Until when an open order is checked at the most, a time that does not move: its last check while
// its checks are answered, else giveUpAt (the cron's check from then on ends it, answered or not).
// The admin panel's DELETE of its account waits for it (admin/src/users.js remove).
export function watchEnd(o) {
  return waitsForAnswer(o) ? giveUpAt(o) : lastCheck(o);
}

// Where an order stands, in plain words (GET /v1/buy/<oid>, /v1/tx orders). o: a pay_orders row.
// An order the owner settles by hand (byHand) promises nothing, as no automatic check asks about
// it: a failed one reads as a closed failed order, a pending one says only that no payment was
// confirmed.
const coinWord = (n) => `${n} coin${n === 1 ? '' : 's'}`;
const FAILED_WORDS = 'Payment failed. If money left your bank, your bank returns it.';
const UNCONFIRMED_WORDS = 'The payment service never confirmed a payment for this QR, so no coins were added.';

export function orderReason(o, now) {
  if (o.state === 'paid') {
    return o.asked_inr
      ? `You paid ₹${o.inr} instead of ₹${o.asked_inr}: ${coinWord(o.coins)} added for what you paid.`
      : `Payment received: ${coinWord(o.coins)} added.`;
  }
  if (o.state === 'orphan') return 'Paid after this account was deleted, so no coins were added. Wolf Arena sends the money back to the UPI account that paid.';
  if (o.state === 'upi_refunded') return 'Paid after this account was deleted, so no coins were added. The money is refunded to the UPI account that paid.';
  if (o.paid_at > 0) return `You paid ₹${o.inr} for a ₹${o.asked_inr} QR: less than one coin, so no coins were added.`;
  if (o.closed_at > 0 && o.closed_at === o.created) return 'No QR could be shown, so nothing was charged.';
  if (o.state === 'failed') {
    return o.closed_at > 0 || byHand(o) ? FAILED_WORDS : `${FAILED_WORDS} If the payment goes through after all, your coins are added by themselves.`;
  }
  if (byHand(o)) return UNCONFIRMED_WORDS;
  if (o.closed_at > 0) {
    // (closed without an answer, ORDER_GIVE_UP after its last check: misses kept)
    return o.misses > 0 ? `${UNCONFIRMED_WORDS} If it confirms one later, your coins are added by themselves.` : 'No payment came for this QR.';
  }
  if (now <= o.expires) return 'Waiting for your payment.';
  // (open past its last check time: only because TranzUPI has not answered about it since)
  return now < o.created + ORDER_CHECKS.at(-1)
    ? 'QR expired. If you paid, your coins are added by themselves within a day.'
    : 'QR expired. The payment service has not confirmed it yet: if you paid, your coins are added by themselves as soon as it does.';
}

// GET /v1/pay/done: where the payment page sends a browser after paying. A fixed page: its headers
// let it load nothing else (no script, no other source, no form, no referrer; HTTPS only, as the
// JSON answers). No frame headers: a payment page that shows the redirect in a frame still shows it.
const DONE_HEADERS = {
  'content-type': 'text/html; charset=utf-8',
  'cache-control': 'no-store',
  'content-security-policy': "default-src 'none'; style-src 'unsafe-inline'; base-uri 'none'; form-action 'none'",
  'x-content-type-options': 'nosniff',
  'referrer-policy': 'no-referrer',
  'strict-transport-security': 'max-age=63072000; includeSubDomains',
};

export function done() {
  const html =
    '<!doctype html><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">' +
    '<title>Wolf Arena</title><body style="font-family:sans-serif;background:#111;color:#eee;text-align:center;padding:40px">' +
    '<h2>Payment sent</h2><p>Go back to Wolf Arena. Your coins show there in a few seconds.</p></body>';
  return new Response(html, { headers: DONE_HEADERS });
}

function same(a, b) {
  if (a.length !== b.length) return false;
  let d = 0;
  for (let i = 0; i < a.length; i++) d |= a.charCodeAt(i) ^ b.charCodeAt(i);
  return d === 0;
}

// a === token, in a time that depends only on the token's length
function sameToken(a, token) {
  let d = a.length ^ token.length;
  for (let i = 0; i < token.length; i++) d |= a.charCodeAt(i) ^ token.charCodeAt(i);
  return d === 0;
}

const text = (status, s) => new Response(s, { status, headers: { 'content-type': 'text/plain' } });

// GET /v1/tx -> {rows: newest 50 coin changes with a reason (and the order of a buy, the request of
//                a withdrawal), orders: newest 30 orders in any state, each with its reason}
//   row: {at, kind, d, pd, w, ref, reason, withdrawal: {upi, state, note, until?, cancel?} | null, order | null}
//   (withdrawal: src/withdraw.js withdrawalView: while it waits, its note says when it comes back by
//   itself, until is that moment (0: it does not, made while the automatic return was off) and
//   cancel whether this player may cancel it now; an answered one has no until and no cancel)
//   order: {oid, inr, coins, pack, utr, created, state, reason} (an order closed at once, whose QR was
//   never shown, is not listed)
// (cups: whether this database has the cups' tables, migration 0026. A cup's fee, refund and prize rows have its id in ref)
const txSql = (cups) => `SELECT l.at, l.kind, l.d, l.pd, l.w, l.ref, l.note, ${cups ? 'COALESCE(c.name, k.name)' : 'c.name'} AS cname, c.outcome AS cout, c.tid AS ctid, c.started AS cstart, c.ended AS cend,
    o.oid, o.inr, o.utr, o.state, o.pack, w.upi, w.state AS wstate, w.note AS wnote, w.by AS wby, w.pid AS wpid,
    w.created AS wcreated, w.claimed_at AS wclaimed, w.auto_return AS wauto, w.bounced_at AS wbounced
  FROM ledger l
  LEFT JOIN challenges c ON l.kind IN ('fee', 'refund', 'prize') AND c.tid = l.ref${cups ? "\n  LEFT JOIN cups k ON l.kind IN ('fee', 'refund', 'prize') AND k.cid = l.ref" : ''}
  LEFT JOIN pay_orders o ON l.kind = 'buy' AND o.oid = l.ref
  LEFT JOIN withdrawals w ON l.kind IN ('withdraw', 'withdraw_back') AND w.wid = l.ref
  WHERE l.pid = ?1 ORDER BY l.n DESC LIMIT 50`;
const ORDERS_SQL = `SELECT oid, inr, coins, pack, state, utr, created, expires, paid_at, closed_at, asked_inr FROM pay_orders
  WHERE pid = ?1 AND closed_at != created ORDER BY created DESC LIMIT 30`;
// A refund's why as the player reads it (the outcome's why: src/settle.js decide). Each says what the
// rule saw, and fits the 64 characters 1.13 keeps of a reason with the longest room name (24). The
// admin panel's ROOMS shows the same words (admin/ui/panel.js WHY; admin/test/panel.test.mjs).
export const WHY = {
  cancel: 'host closed the room',
  timeout: 'match did not start in time',
  // the settle made at or after NOSTART after START found that no roster player of one side (or of
  // both) had entered the match: none had beaten since START, taken a seat in the referee's room or
  // reported. (The words are the panel's too: admin/ui/panel.js WHY, kept the same by its test.)
  nostart: 'no player was seen playing',
  noreport: 'no result was reported',
  novotes: 'no result was agreed',
  // (present: the players whose votes count, src/settle.js byVotes)
  split: 'players did not agree', // every present player reported, and no result has most votes
  // the deadline, and a present player never reported: no result had the votes of most of them
  unconfirmed: 'the result was not confirmed',
  draw: 'draw or no result', // most votes said -1: "a draw / no result" (POST /v1/t/<tid>/result)
  nowinner: 'no winner',
  admin: 'refunded by admin', // the admin panel's FORCE REFUND
};

const room = (r) => (r.cname ? `: ${r.cname}` : '');
const told = (prefix, note) => (note ? `${prefix}: ${note}` : prefix);

// A withdrawal that came back without the owner's answer (src/withdraw.js: by 'SERVER', the cron,
// or 'PLAYER', a cancel; no admin's name is upper case) is told as what happened: its request row
// "(not paid)" or "(cancelled)" instead of "(rejected)", its coins-back row "Withdrawal " and the
// note ("Withdrawal not paid within 3 days: diamonds returned"). The owner's REJECT and DELETE read
// "Withdrawal rejected: <reason>" as before. A paid request whose payment the bank returned (the
// admin panel's BOUNCED, MONEY_AUTO W5: r.wbounced > 0) reads "(returned by bank)" and
// "Withdrawal returned by the bank: diamonds returned". (r.wby, r.wbounced: txSql's; a row
// without them reads as before.)
const RETURNED = { SERVER: 'not paid', PLAYER: 'cancelled' };
const bounced = (r) => r.wstate === 'rejected' && r.wbounced > 0;
const returned = (r) => r.wstate === 'rejected' && (Object.hasOwn(RETURNED, r.wby ?? '') || bounced(r));
const endOf = (r) => (bounced(r) ? 'returned by bank' : returned(r) ? RETURNED[r.wby] : r.wstate || 'requested');

// Why one refund row came. One that the host's kick wrote says so itself (its note, KICKED). Any other
// is told by its own moment (a refund row's `at` is the `now` of the call that wrote it): at the
// challenge's end (ended), how it ended (the outcome's why); at its start (started), the player was
// left out of the roster; at any other moment, the player left.
export const KICKED = 'kicked';

function refundWhy(r) {
  if (!r.ctid) return ''; // (the challenge is not there any more)
  if (r.note === KICKED) return 'removed by the host';
  if (r.cend !== null && r.at === r.cend) {
    try {
      return WHY[JSON.parse(r.cout || '{}').why] || '';
    } catch {
      return '';
    }
  }
  if (r.cstart !== null && r.at === r.cstart) return 'left out of the match';
  return 'you left';
}

// A ledger row's reason as the player reads it (r: a row of txSql: kind, d, w, note and the joined
// challenge or cup / order / withdrawal). One entry per kind; a kind not listed reads as an admin's.
// note is plain text (an admin's reason, a player's name): the game shows it as text, never markup.
const REASONS = {
  start: () => 'Welcome coins',
  daily: () => 'Daily coins',
  bonus: (r) => (r.d < 0 ? 'Welcome bonus taken back (one per player)' : 'Welcome bonus'),
  fee: (r) => `Entry fee${room(r)}`,
  prize: (r) => `Prize won${room(r)}`,
  refund: (r) => {
    const why = refundWhy(r);
    return `Refund${room(r)}${why ? ' (' + why + ')' : ''}`;
  },
  buy: (r) => `Coins bought (UPI ₹${r.inr || '?'})`,
  test: () => 'Test coins (team code)',
  withdraw: (r) => `Withdrawal to ${r.upi || 'UPI'} (${endOf(r)})`,
  withdraw_back: (r) => {
    const note = r.note || r.wnote;
    return returned(r) && note ? `Withdrawal ${note[0].toLowerCase()}${note.slice(1)}` : told('Withdrawal rejected', note);
  },
  recover_in: () => 'Coins moved from your old phone',
  recover_out: () => 'Coins moved to your new phone',
  gift: (r) => `${r.d < 0 ? 'Gift to' : 'Gift from'} ${r.note || 'a player'}`,
  admin: (r) => (!r.note ? 'Adjusted by admin' : r.d < 0 || (r.d === 0 && r.w < 0) ? `Removed by admin: ${r.note}` : `Added by admin: ${r.note}`),
  admin_bonus: (r) => told('Bonus', r.note),
  writeoff: (r) => told('Removed (account deleted)', r.note),
};

export const reasonOf = (r) => (Object.hasOwn(REASONS, r.kind) ? REASONS[r.kind] : REASONS.admin)(r);

export async function tx(cx) {
  const acct = await authenticate(cx);
  const db = cx.env.DB;
  const read = (cups) => db.batch([db.prepare(txSql(cups)).bind(acct.id), db.prepare(ORDERS_SQL).bind(acct.id)]);
  const [l, o] = await read(true).catch((e) => {
    if (!/no such table: cups/.test(e?.message ?? '')) throw e;
    return read(false);
  });
  const rows = l.results.map((r) => ({
    at: r.at, kind: r.kind, d: r.d, pd: r.pd, w: r.w, ref: r.ref, reason: reasonOf(r),
    withdrawal:
      r.upi !== null && r.upi !== undefined
        ? withdrawalView(
            { pid: r.wpid, upi: r.upi, state: r.wstate || 'requested', note: r.wnote, created: r.wcreated, claimed_at: r.wclaimed, auto_return: r.wauto },
            acct.id,
          )
        : null,
    order: r.oid ? { oid: r.oid, inr: r.inr, utr: r.utr, state: r.state, pack: r.pack } : null,
  }));
  const orders = o.results.map((x) => ({
    oid: x.oid, inr: x.inr, coins: x.coins, pack: x.pack, utr: x.utr, created: x.created,
    state: shownState(x, cx.now), reason: orderReason(x, cx.now),
  }));
  return ok({ rows, orders }, cx.now);
}
