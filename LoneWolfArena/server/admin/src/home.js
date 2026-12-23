// HOME: the numbers at a glance, and BONUS TO ALL.
import { HttpError, ok } from './http.js';
import { GATED, NEW_OP, amountOf, bad, change, newTok, opOf, stmt, textOf } from './db.js';
import { mintLimit, mintOk, mintUsedSql, overMint } from './mint.js';
import { cheapPack } from './runtime.js';
import { notTwice, seenOf, twiceBefore } from './twice.js';
import { supportWaiting } from './support.js';
import { settings } from '../../src/settings.js';
import { ADMIN_WAIT_MS, noteRows } from '../../src/notify.js';
import { DAY, IST_OFFSET, MINUTE } from '../../src/config.js';
import { istDay } from '../../src/util.js';
import { CHECKS } from '../../watch/src/checks/all.js';
import { Words, fill } from '../../watch/src/words.js';

// The rupees of some orders together, in paise.
const PAISE = 'COALESCE(SUM(CAST(ROUND(CAST(inr AS REAL) * 100) AS INTEGER)), 0)';

// GET home -> {accounts, open, blocked, moved, limit, seen5m, seen24h, new_today, deposit, winning,
//   escrow, withdrawals: {n, coins}, orders_today: {n, inr}, by_hand_today: {n, inr}, orphans: {n,
//   inr}, rooms: {open, running}, maintenance, notice, features, match_open, packs_cheap, downloads}.
//   packs_cheap: a pack in force sells a coin for less than a diamond pays out, so every phone has its
//   WITHDRAW off (runtime.js cheapPack). orders_today: the orders whose money came in today;
//   by_hand_today: the older ones an admin closed today (books.js CREDIT THIS ORDER, SETTLED WITH ADD:
//   their money came in before). orphans: every order paid after its account
//   was deleted (state 'orphan': no coins went anywhere; the owner refunds it by UPI; one he marked
//   REFUNDED BY UPI is 'upi_refunded' and no longer counts, nor does one credited when its phone
//   made the account again: 'paid' then, in orders_today of that day, src/pay.js creditOnReturn).
//   downloads: the download site's counter (downloadsOf). backup: wa-backup's copies (backupOf);
//   crashes: the crash groups waiting (newCrashesOf). support: the tickets that wait (supportWaiting).
//   watch: what the program that watches saw last (watchOf).
export async function home(cx) {
  const db = cx.env.DB;
  const today = istDay(cx.now) * DAY - IST_OFFSET;
  const [r, cfg, downloads, backup, crashes, support, watch] = await Promise.all([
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
          (SELECT COUNT(*) FROM pay_orders WHERE state = 'paid' AND paid_at >= ?3 AND credited_by = '') AS paid_n,
          (SELECT ${PAISE} FROM pay_orders WHERE state = 'paid' AND paid_at >= ?3 AND credited_by = '') AS paid_paise,
          (SELECT COUNT(*) FROM pay_orders WHERE state = 'paid' AND paid_at >= ?3 AND credited_by != '') AS hand_n,
          (SELECT ${PAISE} FROM pay_orders WHERE state = 'paid' AND paid_at >= ?3 AND credited_by != '') AS hand_paise,
          (SELECT COUNT(*) FROM pay_orders WHERE state = 'orphan') AS orphan_n,
          (SELECT ${PAISE} FROM pay_orders WHERE state = 'orphan') AS orphan_paise,
          (SELECT COUNT(*) FROM challenges WHERE state = 'open') AS rooms_open,
          (SELECT COUNT(*) FROM challenges WHERE state = 'started') AS rooms_running`)
      .bind(cx.now - 5 * MINUTE, cx.now - DAY, today)
      .first(),
    settings(cx.env, cx.now),
    downloadsOf(db, cx.now),
    backupOf(cx.env, cx.now),
    newCrashesOf(cx.env, cx.now),
    supportWaiting(db),
    watchOf(cx.env, cx.now),
  ]);
  const rupees = (paise) => `${Math.floor(paise / 100)}.${String(paise % 100).padStart(2, '0')}`;
  return ok({
    accounts: r.accounts, open: r.open, blocked: r.blocked, moved: r.accounts - r.open - r.blocked, limit: cfg.max_accounts,
    seen5m: r.seen5m, seen24h: r.seen24h, new_today: r.new_today, deposit: r.deposit, winning: r.winning, escrow: r.escrow,
    withdrawals: { n: r.wd_n, coins: r.wd_coins }, orders_today: { n: r.paid_n, inr: rupees(r.paid_paise) },
    by_hand_today: { n: r.hand_n, inr: rupees(r.hand_paise) },
    support,
    orphans: { n: r.orphan_n, inr: rupees(r.orphan_paise) },
    rooms: { open: r.rooms_open, running: r.rooms_running },
    watch,
    maintenance: cfg.maintenance, notice: cfg.notice, features: cfg.features, match_open: cfg.match_open,
    packs_cheap: cheapPack(cfg.packs) !== null, downloads, backup, crashes,
  });
}

// A database of another Worker (admin/wrangler.toml): null when the binding or its table is not there
// (NOT SET UP), {err: true} when the read fails (HOME loads all the same; the log says which).
async function other(name, db, read) {
  if (!db) return null;
  try {
    return await read(db);
  } catch (e) {
    const msg = String(e && e.message ? e.message : e);
    if (/no such table/i.test(msg)) return null;
    console.error(`wa-admin: HOME could not read ${name}: ${msg.slice(0, 200)}`);
    return { err: true };
  }
}

export const BACKUP_LATE = 8 * DAY; // HOME turns red when the last good copy is older

// wa-backup's weekly copies of this database (its own database wolf-arena-backup, the binding
// BACKUP; ../../backup/README.txt), only SELECTs: {last: the newest good run ('ok', or 'partial': not
// everything fitted) {run, at, state, tables, rows, bytes, took_ms, size, skipped_size: the tables
// left out, only: those of them whose rooms under way are in it all the same, behind: {table: rows
// still to copy}} or null, newest: the newest run of any state {run, at, state, error} or null,
// db_size: the backup database's bytes after its newest measured run, late: no good copy in
// BACKUP_LATE}.
function backupOf(env, now) {
  return other('BACKUP', env.BACKUP, async (db) => {
    const [good, newest, size] = await db.batch([
      db.prepare(`SELECT run, started, state, tables, rows, bytes, took_ms, size, manifest FROM backup_runs
        WHERE state IN ('ok', 'partial') ORDER BY run DESC LIMIT 1`),
      db.prepare('SELECT run, started, state, error FROM backup_runs ORDER BY run DESC LIMIT 1'),
      db.prepare('SELECT size FROM backup_runs WHERE size > 0 ORDER BY run DESC LIMIT 1'),
    ]);
    const g = good.results[0];
    const n = newest.results[0];
    let m = {};
    try {
      m = JSON.parse(g ? g.manifest : '{}') ?? {};
    } catch {
      m = {};
    }
    const skipped = (Array.isArray(m.skipped_size) ? m.skipped_size : []).filter((t) => typeof t === 'string');
    const last = g && {
      run: g.run, at: g.started, state: g.state, tables: g.tables, rows: g.rows, bytes: g.bytes, took_ms: g.took_ms, size: g.size,
      skipped_size: skipped, only: skipped.filter((t) => m.tables?.[t]?.only), behind: m.behind ?? {},
    };
    return {
      last: last ?? null,
      newest: n ? { run: n.run, at: n.started, state: n.state, error: n.error } : null,
      db_size: size.results[0] ? size.results[0].size : 0,
      late: !g || now - g.started > BACKUP_LATE,
    };
  });
}

const WATCH_ASLEEP = 15 * MINUTE; // (it looks every five minutes)

// THE WATCH (wa-watch's own database, the binding WATCH; ../../watch/README.txt), only SELECTs: {at: when it
// looked last, asleep: that was too long ago, red: what is bad twice in a row, the longest first: [{what: the
// watch's own sentence, since}]}.
function watchOf(env, now) {
  return other('WATCH', env.WATCH, async (db) => {
    const [last, red] = await db.batch([
      db.prepare('SELECT COALESCE(MAX(at), 0) AS at FROM checks'),
      db.prepare("SELECT id, bad_kind AS kind, bad_since AS since, n FROM checks WHERE state = 'bad' AND bad_n > 1 ORDER BY bad_since, id"),
    ]);
    const { at } = last.results[0];
    const words = new Words(CHECKS);
    const what = (r) => fill(words.text(`${r.id}.${r.kind}.what`), JSON.parse(r.n)) || `${r.id}: ${r.kind}`;
    return { at, asleep: now - at > WATCH_ASLEEP, red: red.results.map((r) => ({ what: what(r), since: r.since })) };
  });
}

// NEW CRASHES: the crash groups in state 'new' reported in the last 7 days (wa-diag's database, the
// binding DIAG; its index on state and last_at), only a SELECT: {new}.
function newCrashesOf(env, now) {
  return other('DIAG', env.DIAG, async (db) => {
    const r = await db.prepare("SELECT COUNT(*) AS n FROM crash_groups WHERE state = 'new' AND last_at > ?1").bind(now - 7 * DAY).first();
    return { new: r.n };
  });
}

// The downloads (table downloads, migration 0010; wa-dl and the public website wa-site write it, one
// row a build an IST day, nothing about who): {today, week, all: {started, done}, builds: [{build, ver,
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
  // (DEPOSIT only, money v3 B5: DIAMONDS come only from prizes; users.js NO_DIAMONDS)
  const wallet = b.wallet ?? 'deposit';
  if (wallet === 'winning') {
    throw new HttpError(400, 'bad', { field: 'wallet', why: 'diamonds', msg: 'A bonus gives COINS (DEPOSIT) only. DIAMONDS come only from prizes.' });
  }
  if (wallet !== 'deposit') throw bad('wallet', 'DEPOSIT (COINS).');
  const reason = textOf(b.reason, 'reason', 1, 80);
  const once = b.once === true || b.once === '1' || b.once === 'true' ? 1 : 0;
  return { amount, wallet, reason, once };
}

// GET bonus/preview?amount=&wallet=&reason=&once= -> {count, total, mint_left}: who a BONUS TO ALL
// would pay now; mint_left: the COINS the panel may still add in these 24 hours (mint.js; null: no
// limit), which the total must not pass.
export async function bonusPreview(cx) {
  const s = cx.url.searchParams;
  const o = bonusOf({ amount: s.get('amount'), wallet: s.get('wallet') || undefined, reason: s.get('reason'), once: s.get('once') });
  const limit = mintLimit(cx.env);
  const r = await stmt(cx.env.DB, `SELECT COUNT(*) AS n, ${mintUsedSql('?3')} AS used FROM accounts WHERE ${ELIGIBLE}`, [0, 0, cx.now, 0, o.reason, o.once]).first();
  return ok({ count: r.n, total: r.n * o.amount, ...o, mint_left: limit ? Math.max(0, limit - r.used) : null });
}

// POST bonus {amount, wallet, reason, once, expect, op, seen?} -> {again, count, total}: ONE batch for every
// account it goes to: the audit row (the gate: the count must still be `expect`, the number the
// confirm showed), every balance, and a ledger row each (kind 'admin_bonus', note = the reason, ref
// "L<n>" = the audit row), which the player reads as "Bonus: <reason>". 409 "count" {count}: the
// number changed since the confirm (show it again). Its total counts toward the panel's daily limit
// of added COINS (mint.js): 409 "mint" {why, limit, used, left} past it, nothing paid. seen: as of
// ADD (twice.js): 409 "twice" when the same bonus was given since the admin looked.
export async function bonusAll(cx) {
  const b = cx.body;
  const o = bonusOf(b);
  const op = opOf(b);
  if (!Number.isSafeInteger(b.expect) || b.expect < 1) throw bad('expect', 'Press REVIEW first.');
  const tok = newTok();
  const db = cx.env.DB;
  const w = o.wallet === 'winning' ? o.amount : 0;
  const limit = mintLimit(cx.env);
  // ?5 reason, ?6 once, ?7 amount, ?8 w, ?9 expect, ?10 wallet, ?11 the mint limit (0: none), ?12 seen
  const P = [op, tok, cx.now, cx.session.user, o.reason, o.once, o.amount, w, b.expect, o.wallet, limit, seenOf(b)];
  // (with once, a bonus of the same reason is no second one: its players are left out)
  const same = { of: "action = 'bonus_all' AND NOT (?6 = 1 AND reason = ?5 COLLATE NOCASE)", wallet: '?10', amount: '?7', seen: '?12' };
  const res = await change(
    db,
    [
      stmt(db, `INSERT INTO admin_log (at, user, action, target, detail, reason, op, tok)
        SELECT ?3, ?4, 'bonus_all', '', json_object('wallet', ?10, 'amount', ?7, 'once', ?6, 'accounts', c.n, 'total', c.n * ?7), ?5, ?1, ?2
        FROM (SELECT COUNT(*) AS n FROM accounts WHERE ${ELIGIBLE}) c WHERE c.n = ?9 AND ${mintOk('?11', 'c.n * ?7')}
          AND ${notTwice(same)} AND ${NEW_OP}`, P),
      stmt(db, `UPDATE accounts SET coins = coins + ?7, win_coins = win_coins + ?8, op = ?2 WHERE ${ELIGIBLE} AND ${GATED}`, P),
      stmt(db, `INSERT INTO ledger (pid, d, w, kind, ref, at, bal, note)
        SELECT id, ?7, ?8, 'admin_bonus', 'L' || (SELECT n FROM admin_log WHERE op = ?1), ?3, coins, ?5 FROM accounts
        WHERE op = ?2 AND ${GATED} ORDER BY id`, P),
      // the INBOX: bonus_all as each ledger row
      ...noteRows(db, await settings(cx.env, cx.now), {
        kind: 'bonus_all',
        from: 'accounts',
        where: `op = ?2 AND ${GATED}`,
        params: P,
        pid: 'id',
        ref: "'L' || (SELECT n FROM admin_log WHERE op = ?1)",
        num: '?7',
        at: cx.now,
        wait: ADMIN_WAIT_MS,
      }),
    ],
    op, tok, 'bonus_all', '',
  );
  const row = await db.prepare('SELECT detail FROM admin_log WHERE op = ?1').bind(op).first();
  if (res.state === 'no') {
    const twice = await twiceBefore(db, same, P);
    if (twice) throw twice;
    const n = await stmt(db, `SELECT COUNT(*) AS n FROM accounts WHERE ${ELIGIBLE}`, P).first();
    const over = n.n === b.expect ? await overMint(db, cx.now, limit, n.n * o.amount) : null;
    if (over) throw over;
    throw new HttpError(409, 'count', { count: n.n, total: n.n * o.amount, msg: `The number of players changed: ${n.n} now. Check and confirm again.` });
  }
  const d = JSON.parse(row.detail);
  return ok({ again: res.state === 'again', count: d.accounts, total: d.total });
}
