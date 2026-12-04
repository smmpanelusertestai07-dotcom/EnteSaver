// BUY COINS through TranzUPI (a UPI QR the player scans). The API key is the Worker secret
// TRANZUPI_KEY and never leaves the server. A payment counts only after TranzUPI's
// check-order-status says SUCCESS for the same order and amount; the coins are added once
// (a state guard in the same D1 batch). LEGAL GUARD: bought coins go to paid_coins only, which
// never pay an entry fee (config ALLOW_PAID_STAKES) and never leave the game.
import { authenticate } from './auth.js';
import { DAY, ORDERS_PER_DAY, ORDER_TTL_S, PACKS, PAY_BASE, SELF_URL } from './config.js';
import { HttpError, bad, ok, parseJson } from './http.js';
import { randomHex, toHex, utf8 } from './util.js';

export const OID_RE = /^WA[0-9A-F]{24}$/;
export const WEBHOOK_PATHS = new Set(['/ntoaa/api/payment-webhook', '/api/payment-webhook']);

async function gateway(env, path, fields) {
  const body = new URLSearchParams({ user_token: env.TRANZUPI_KEY || '', ...fields });
  try {
    const r = await fetch(PAY_BASE + path, { method: 'POST', body, headers: { accept: 'application/json' } });
    return await r.json();
  } catch {
    return null;
  }
}

const clip = (v, n = 40) => (typeof v === 'string' || typeof v === 'number' ? String(v).replace(/[^\x20-\x7e]/g, '').slice(0, n) : '');
const paise = (v) => Math.round(Number(v) * 100);

// POST /v1/buy {pack} -> {oid, pack, coins, inr, qr_svg (base64 SVG), ttl (s), pay_url}
export async function buy(cx) {
  const b = parseJson(cx.raw);
  const acct = await authenticate(cx);
  if (!cx.env.TRANZUPI_KEY) throw new HttpError(501, 'soon');
  const pack = PACKS.find((p) => p.id === b.pack);
  if (!pack) throw bad();
  const db = cx.env.DB;
  const now = cx.now;
  const n = await db.prepare('SELECT COUNT(*) AS n FROM pay_orders WHERE pid = ?1 AND created > ?2').bind(acct.id, now - DAY).first();
  if (Number(n.n) >= ORDERS_PER_DAY) throw new HttpError(429, 'slow');
  const oid = 'WA' + randomHex(12).toUpperCase();
  const vkey = randomHex(16);
  const j = await gateway(cx.env, '/api/create-order', {
    amount: pack.inr,
    order_id: oid,
    redirect_url: SELF_URL + '/v1/pay/done',
    remark1: acct.id,
    remark2: pack.id,
    verify_key: vkey,
  });
  const url = String(j?.result?.payment_url || '');
  if (j?.status !== true || !url.startsWith(PAY_BASE + '/pay/')) throw new HttpError(502, 'pay');
  // the QR and its life, from the hosted payment page
  let qr = '';
  let ttl = ORDER_TTL_S;
  try {
    const html = await (await fetch(url)).text();
    qr = /id="qr-image"\s+src="data:image\/svg\+xml;base64,([A-Za-z0-9+/=]+)"/.exec(html)?.[1] || '';
    const t = /var ttl\s*=\s*(\d+)/.exec(html);
    if (t) ttl = Math.max(30, Math.min(Number(t[1]), 900));
  } catch {
    qr = '';
  }
  await db
    .prepare(
      `INSERT INTO pay_orders (oid, pid, pack, coins, inr, vkey, url, state, created, expires)
       VALUES (?1, ?2, ?3, ?4, ?5, ?6, ?7, 'pending', ?8, ?9)`
    )
    .bind(oid, acct.id, pack.id, pack.coins, pack.inr, vkey, url, now, now + ttl * 1000)
    .run();
  return ok({ oid, pack: pack.id, coins: pack.coins, inr: pack.inr, qr_svg: qr, ttl, pay_url: url }, now);
}

// GET /v1/buy/<oid> -> {oid, state: pending | paid | failed | expired, coins, paid_coins}
export async function buyState(cx, oid) {
  const acct = await authenticate(cx);
  const db = cx.env.DB;
  const o = await db.prepare('SELECT * FROM pay_orders WHERE oid = ?1 AND pid = ?2').bind(oid, acct.id).first();
  if (!o) throw new HttpError(404, 'none');
  const state = o.state === 'pending' ? await confirm(cx.env, o, cx.now) : o.state;
  const a = await db.prepare('SELECT coins, paid_coins FROM accounts WHERE id = ?1').bind(acct.id).first();
  const shown = state === 'pending' && cx.now > o.expires ? 'expired' : state;
  return ok({ oid, state: shown, coins: o.coins, paid_coins: a ? a.paid_coins : 0, balance: a ? a.coins : 0 }, cx.now);
}

// Asks TranzUPI; adds the coins on SUCCESS. Returns the order's state now.
async function confirm(env, o, now) {
  const j = await gateway(env, '/api/check-order-status', { order_id: o.oid });
  const r = j?.result;
  if (!r || String(r.orderId) !== o.oid) return o.state;
  const st = String(r.status || '').toUpperCase();
  if (st === 'SUCCESS' && paise(r.amount) === paise(o.inr)) return credit(env, o, now, clip(r.utr));
  if (st === 'FAILURE') {
    await env.DB.prepare("UPDATE pay_orders SET state = 'failed' WHERE oid = ?1 AND state = 'pending'").bind(o.oid).run();
    return 'failed';
  }
  return o.state;
}

// TEST STAKERS: the owner's own test accounts (Worker variable TEST_STAKERS, ids split by commas)
// get bought coins as normal coins, so they can pay entry fees while paid challenges are tested.
// Everyone else's bought coins stay in paid_coins (legal guard, config ALLOW_PAID_STAKES).
export function isTestStaker(env, pid) {
  return String(env.TEST_STAKERS || '').split(',').map((x) => x.trim()).includes(pid);
}

async function credit(env, o, now, utr) {
  const db = env.DB;
  const op = randomHex(16);
  const mine = 'EXISTS (SELECT 1 FROM pay_orders WHERE oid = ?1 AND op = ?2)';
  const free = isTestStaker(env, o.pid);
  const col = free ? 'coins' : 'paid_coins';
  const d = free ? '?3' : '0';
  const pd = free ? '0' : '?3';
  await db.batch([
    db
      .prepare("UPDATE pay_orders SET state = 'paid', paid_at = ?3, utr = ?4, op = ?2 WHERE oid = ?1 AND state IN ('pending', 'failed')")
      .bind(o.oid, op, now, utr),
    db.prepare(`UPDATE accounts SET ${col} = ${col} + ?3 WHERE id = ?4 AND ${mine}`).bind(o.oid, op, o.coins, o.pid),
    db
      .prepare(
        `INSERT INTO ledger (pid, d, pd, kind, ref, at, bal)
         SELECT id, ${d}, ${pd}, 'buy', ?1, ?5, coins FROM accounts WHERE id = ?4 AND ${mine}`
      )
      .bind(o.oid, op, o.coins, o.pid, now),
  ]);
  return 'paid'; // by this batch or an earlier one
}

// TranzUPI's webhook (form fields order_id, amount, utr, verify_key, ...). Its word alone adds
// nothing: the order must be ours, the verify_key must match, and check-order-status decides.
export async function webhook(req, env, now) {
  if (req.method !== 'POST') return text(405, 'POST only');
  let f;
  try {
    const raw = await req.text();
    if (raw.length > 8192) return text(413, 'too big');
    f = new URLSearchParams(raw);
  } catch {
    return text(400, 'bad');
  }
  const sig = req.headers.get('x-tranzupi-signature');
  if (sig && env.TRANZUPI_KEY) {
    const pairs = [...f.entries()].sort((a, b) => (a[0] < b[0] ? -1 : a[0] > b[0] ? 1 : 0)).map(([k, v]) => `${k}=${v}`);
    const key = await crypto.subtle.importKey('raw', utf8(env.TRANZUPI_KEY), { name: 'HMAC', hash: 'SHA-256' }, false, ['sign']);
    const want = toHex(await crypto.subtle.sign('HMAC', key, utf8(pairs.join('&'))));
    if (!same(want, sig.trim().toLowerCase())) return text(401, 'bad signature');
  }
  const oid = f.get('order_id') || '';
  if (!OID_RE.test(oid)) return text(200, 'OK'); // not one of ours: nothing to do, no retries
  const o = await env.DB.prepare('SELECT * FROM pay_orders WHERE oid = ?1').bind(oid).first();
  if (!o) return text(200, 'OK');
  if (!same(f.get('verify_key') || '', o.vkey)) return text(401, 'bad verify_key');
  if (o.state === 'paid') return text(200, 'OK');
  const state = await confirm(env, o, now);
  return state === 'pending' ? text(503, 'not confirmed yet') : text(200, 'OK'); // 503: it is sent again
}

// GET /v1/pay/done: where the payment page sends a browser after paying.
export function done() {
  const html =
    '<!doctype html><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">' +
    '<title>Wolf Arena</title><body style="font-family:sans-serif;background:#111;color:#eee;text-align:center;padding:40px">' +
    '<h2>Payment sent</h2><p>Go back to Wolf Arena. Your coins show there in a few seconds.</p></body>';
  return new Response(html, { headers: { 'content-type': 'text/html; charset=utf-8', 'cache-control': 'no-store' } });
}

function same(a, b) {
  if (a.length !== b.length) return false;
  let d = 0;
  for (let i = 0; i < a.length; i++) d |= a.charCodeAt(i) ^ b.charCodeAt(i);
  return d === 0;
}

const text = (status, s) => new Response(s, { status, headers: { 'content-type': 'text/plain' } });

// GET /v1/tx -> {rows: newest 50 coin changes with a reason (and the order of a buy),
//                orders: newest 30 orders in any state}
const TX_SQL = `SELECT l.at, l.kind, l.d, l.pd, l.ref, c.name AS cname, c.outcome AS cout,
    o.oid, o.inr, o.utr, o.state, o.pack, w.upi
  FROM ledger l
  LEFT JOIN challenges c ON l.kind IN ('fee', 'refund', 'prize') AND c.tid = l.ref
  LEFT JOIN pay_orders o ON l.kind = 'buy' AND o.oid = l.ref
  LEFT JOIN withdrawals w ON l.kind = 'withdraw' AND w.wid = l.ref
  WHERE l.pid = ?1 ORDER BY l.n DESC LIMIT 50`;
const ORDERS_SQL = `SELECT oid, inr, coins, pack, state, utr, created, expires FROM pay_orders
  WHERE pid = ?1 ORDER BY created DESC LIMIT 30`;
const WHY = {
  cancel: 'host closed the room',
  timeout: 'match did not start in time',
  noreport: 'no result was reported',
  novotes: 'no result was agreed',
  split: 'players did not agree on the result',
  draw: 'draw',
  nowinner: 'no winner',
};

export function reasonOf(r) {
  const room = r.cname ? `: ${r.cname}` : '';
  switch (r.kind) {
    case 'start': return 'Welcome coins';
    case 'daily': return 'Daily coins';
    case 'fee': return `Entry fee${room}`;
    case 'prize': return `Prize won${room}`;
    case 'refund': {
      let why = '';
      try { why = WHY[JSON.parse(r.cout || '{}').why] || ''; } catch { why = ''; }
      return `Refund${room}${why ? ' (' + why + ')' : ''}`;
    }
    case 'buy': return `Coins bought (UPI ₹${r.inr || '?'})`;
    case 'test': return 'Test coins (team code)';
    case 'withdraw': return `Withdrawal to ${r.upi || 'UPI'} (TEST - no money sent)`;
    case 'recover_in': return 'Coins moved from your old phone';
    case 'recover_out': return 'Coins moved to your new phone';
    default: return 'Adjusted by support';
  }
}

export async function tx(cx) {
  const acct = await authenticate(cx);
  const db = cx.env.DB;
  const [l, o] = await db.batch([db.prepare(TX_SQL).bind(acct.id), db.prepare(ORDERS_SQL).bind(acct.id)]);
  const rows = l.results.map((r) => ({
    at: r.at, kind: r.kind, d: r.d, pd: r.pd, ref: r.ref, reason: reasonOf(r),
    order: r.oid ? { oid: r.oid, inr: r.inr, utr: r.utr, state: r.state, pack: r.pack } : null,
  }));
  const orders = o.results.map((x) => ({
    oid: x.oid, inr: x.inr, coins: x.coins, pack: x.pack, utr: x.utr, created: x.created,
    state: x.state === 'pending' && cx.now > x.expires ? 'expired' : x.state,
  }));
  return ok({ rows, orders }, cx.now);
}

// The cron's safety net: if a webhook was lost, the newest pending orders of the last 24 h are
// asked again (at most 5 a run), so a paid order is credited even when the app was closed.
export async function sweepOrders(env, now) {
  if (!env.TRANZUPI_KEY) return 0;
  const r = await env.DB.prepare(
    "SELECT * FROM pay_orders WHERE state = 'pending' AND created > ?1 AND created < ?2 ORDER BY created DESC LIMIT 5"
  ).bind(now - DAY, now - 60 * 1000).all();
  let paid = 0;
  for (const o of r.results) if ((await confirm(env, o, now)) === 'paid') paid++;
  return paid;
}
