// HOME: the numbers at a glance, and BONUS TO ALL.
import { HttpError, ok } from './http.js';
import { GATED, NEW_OP, amountOf, bad, change, newTok, opOf, stmt, textOf } from './db.js';
import { settings } from '../../src/settings.js';
import { DAY, IST_OFFSET, MINUTE } from '../../src/config.js';
import { istDay } from '../../src/util.js';

// GET home -> {accounts, open, blocked, moved, limit, seen5m, seen24h, new_today, deposit, winning,
//   escrow, withdrawals: {n, coins}, orders_today: {n, inr}, orphans: {n, inr}, rooms: {open,
//   running}, maintenance, notice, features, downloads}. orphans: every order paid after its account
//   was deleted (state 'orphan': no coins went anywhere; the owner refunds it by UPI; one he marked
//   REFUNDED BY UPI is 'upi_refunded' and no longer counts, nor does one credited when its phone
//   made the account again: 'paid' then, in orders_today of that day, src/pay.js creditOnReturn).
//   downloads: the download site's counter (downloadsOf).
export async function home(cx) {
  const db = cx.env.DB;
  const today = istDay(cx.now) * DAY - IST_OFFSET;
  const [r, cfg, downloads] = await Promise.all([
    db
      .prepare(`SELECT
          (SELECT COUNT(*) FROM accounts) AS accounts,
          (SELECT COUNT(*) FROM accounts WHERE closed = 0) AS open,
          (SELECT COUNT(*) FROM accounts WHERE blocked = 1) AS blocked,
          (SELECT COUNT(*) FROM accounts WHERE seen > ?1) AS seen5m,
          (SELECT COUNT(*) FROM accounts WHERE seen > ?2) AS seen24h,
          (SELECT COUNT(*) FROM accounts WHERE created >= ?3) AS new_today,
          (SELECT COALESCE(SUM(coins - win_coins), 0) FROM accounts) AS deposit,
          (SELECT COALESCE(SUM(win_coins), 0) FROM accounts) AS winning,
          (SELECT COALESCE(SUM(amt * held), 0) FROM entries WHERE st IN ('paid', 'in')) AS escrow,
          (SELECT COUNT(*) FROM withdrawals WHERE state = 'requested') AS wd_n,
          (SELECT COALESCE(SUM(amount), 0) FROM withdrawals WHERE state = 'requested') AS wd_coins,
          (SELECT COUNT(*) FROM pay_orders WHERE state = 'paid' AND paid_at >= ?3) AS paid_n,
          (SELECT COALESCE(SUM(CAST(ROUND(CAST(inr AS REAL) * 100) AS INTEGER)), 0) FROM pay_orders WHERE state = 'paid' AND paid_at >= ?3) AS paid_paise,
          (SELECT COUNT(*) FROM pay_orders WHERE state = 'orphan') AS orphan_n,
          (SELECT COALESCE(SUM(CAST(ROUND(CAST(inr AS REAL) * 100) AS INTEGER)), 0) FROM pay_orders WHERE state = 'orphan') AS orphan_paise,
          (SELECT COUNT(*) FROM challenges WHERE state = 'open') AS rooms_open,
          (SELECT COUNT(*) FROM challenges WHERE state = 'started') AS rooms_running`)
      .bind(cx.now - 5 * MINUTE, cx.now - DAY, today)
      .first(),
    settings(cx.env, cx.now),
    downloadsOf(db, cx.now),
  ]);
  const rupees = (paise) => `${Math.floor(paise / 100)}.${String(paise % 100).padStart(2, '0')}`;
  return ok({
    accounts: r.accounts, open: r.open, blocked: r.blocked, moved: r.accounts - r.open - r.blocked, limit: cfg.max_accounts,
    seen5m: r.seen5m, seen24h: r.seen24h, new_today: r.new_today, deposit: r.deposit, winning: r.winning, escrow: r.escrow,
    withdrawals: { n: r.wd_n, coins: r.wd_coins }, orders_today: { n: r.paid_n, inr: rupees(r.paid_paise) },
    orphans: { n: r.orphan_n, inr: rupees(r.orphan_paise) },
    rooms: { open: r.rooms_open, running: r.rooms_running },
    maintenance: cfg.maintenance, notice: cfg.notice, features: cfg.features, downloads,
  });
}

// The download site's counter (table downloads, migration 0010; only wa-dl writes it, one row a
// build an IST day, nothing about who): {today, week, all: {started, done}, builds: [{build, ver,
// started, done, first, last}]}: the downloads that started and the ones that finished today, in
// the last 7 days (today included) and in all, and the 3 newest builds (first, last: the first and
// the last day one was downloaded, as the start of that day in India, ms). null while the table is
// not there (0010 not applied yet): HOME works the same without it.
async function downloadsOf(db, now) {
  const today = istDay(now);
  let sum;
  let builds;
  try {
    [sum, builds] = await Promise.all([
      db
        .prepare(`SELECT
            COALESCE(SUM(CASE WHEN day = ?1 THEN started END), 0) AS today_started,
            COALESCE(SUM(CASE WHEN day = ?1 THEN done END), 0) AS today_done,
            COALESCE(SUM(CASE WHEN day > ?1 - 7 AND day <= ?1 THEN started END), 0) AS week_started,
            COALESCE(SUM(CASE WHEN day > ?1 - 7 AND day <= ?1 THEN done END), 0) AS week_done,
            COALESCE(SUM(started), 0) AS all_started,
            COALESCE(SUM(done), 0) AS all_done
          FROM downloads`)
        .bind(today)
        .first(),
      db
        .prepare(`SELECT build, MAX(ver) AS ver, SUM(started) AS started, SUM(done) AS done, MIN(day) AS first, MAX(day) AS last
          FROM downloads GROUP BY build ORDER BY first DESC, last DESC, build LIMIT 3`)
        .all(),
    ]);
  } catch (e) {
    if (/no such table/i.test(String(e && e.message))) return null;
    throw e;
  }
  const dayStart = (d) => d * DAY - IST_OFFSET;
  return {
    today: { started: sum.today_started, done: sum.today_done },
    week: { started: sum.week_started, done: sum.week_done },
    all: { started: sum.all_started, done: sum.all_done },
    builds: builds.results.map((b) => ({ build: b.build, ver: b.ver, started: b.started, done: b.done, first: dayStart(b.first), last: dayStart(b.last) })),
  };
}

export const BONUS_MAX = 10000; // coins of one BONUS TO ALL, each

// The accounts a bonus goes to: every open one; with `once`, not those who had a bonus with this
// reason already (an admin_bonus row whose note is the reason, any case; for the reason "Welcome
// bonus" also the 'bonus' row a new account gets when it joins). Parameters ?5 reason, ?6 once.
const ELIGIBLE = `closed = 0 AND (?6 = 0 OR NOT EXISTS (SELECT 1 FROM ledger l WHERE l.pid = accounts.id
  AND ((l.kind = 'admin_bonus' AND l.note = ?5 COLLATE NOCASE) OR (l.kind = 'bonus' AND lower(?5) = 'welcome bonus'))))`;

function bonusOf(v) {
  const b = v;
  const amount = amountOf(typeof b.amount === 'string' && /^[0-9]{1,6}$/.test(b.amount) ? Number(b.amount) : b.amount, BONUS_MAX);
  const wallet = b.wallet ?? 'deposit';
  if (wallet !== 'deposit' && wallet !== 'winning') throw bad('wallet', 'DEPOSIT (COINS) or WINNING (DIAMONDS).');
  const reason = textOf(b.reason, 'reason', 1, 80);
  const once = b.once === true || b.once === '1' || b.once === 'true' ? 1 : 0;
  return { amount, wallet, reason, once };
}

// GET bonus/preview?amount=&wallet=&reason=&once= -> {count, total}: who a BONUS TO ALL would pay now.
export async function bonusPreview(cx) {
  const s = cx.url.searchParams;
  const o = bonusOf({ amount: s.get('amount'), wallet: s.get('wallet') || undefined, reason: s.get('reason'), once: s.get('once') });
  const r = await stmt(cx.env.DB, `SELECT COUNT(*) AS n FROM accounts WHERE ${ELIGIBLE}`, [0, 0, 0, 0, o.reason, o.once]).first();
  return ok({ count: r.n, total: r.n * o.amount, ...o });
}

// POST bonus {amount, wallet, reason, once, expect, op} -> {again, count, total}: ONE batch for every
// account it goes to: the audit row (the gate: the count must still be `expect`, the number the
// confirm showed), every balance, and a ledger row each (kind 'admin_bonus', note = the reason, ref
// "L<n>" = the audit row), which the player reads as "Bonus: <reason>". 409 "count" {count}: the
// number changed since the confirm (show it again).
export async function bonusAll(cx) {
  const b = cx.body;
  const o = bonusOf(b);
  const op = opOf(b);
  if (!Number.isSafeInteger(b.expect) || b.expect < 1) throw bad('expect', 'Press PREVIEW first.');
  const tok = newTok();
  const db = cx.env.DB;
  const w = o.wallet === 'winning' ? o.amount : 0;
  // ?5 reason, ?6 once, ?7 amount, ?8 w, ?9 expect, ?10 wallet
  const P = [op, tok, cx.now, cx.session.user, o.reason, o.once, o.amount, w, b.expect, o.wallet];
  const res = await change(
    db,
    [
      stmt(db, `INSERT INTO admin_log (at, user, action, target, detail, reason, op, tok)
        SELECT ?3, ?4, 'bonus_all', '', json_object('wallet', ?10, 'amount', ?7, 'once', ?6, 'accounts', c.n, 'total', c.n * ?7), ?5, ?1, ?2
        FROM (SELECT COUNT(*) AS n FROM accounts WHERE ${ELIGIBLE}) c WHERE c.n = ?9 AND ${NEW_OP}`, P),
      stmt(db, `UPDATE accounts SET coins = coins + ?7, win_coins = win_coins + ?8, op = ?2 WHERE ${ELIGIBLE} AND ${GATED}`, P),
      stmt(db, `INSERT INTO ledger (pid, d, w, kind, ref, at, bal, note)
        SELECT id, ?7, ?8, 'admin_bonus', 'L' || (SELECT n FROM admin_log WHERE op = ?1), ?3, coins, ?5 FROM accounts
        WHERE op = ?2 AND ${GATED} ORDER BY id`, P),
    ],
    op, tok, 'bonus_all', '',
  );
  const row = await db.prepare('SELECT detail FROM admin_log WHERE op = ?1').bind(op).first();
  if (res.state === 'no') {
    const n = await stmt(db, `SELECT COUNT(*) AS n FROM accounts WHERE ${ELIGIBLE}`, P).first();
    throw new HttpError(409, 'count', { count: n.n, total: n.n * o.amount, msg: `The number of players changed: ${n.n} now. Check and confirm again.` });
  }
  const d = JSON.parse(row.detail);
  return ok({ again: res.state === 'again', count: d.accounts, total: d.total });
}
