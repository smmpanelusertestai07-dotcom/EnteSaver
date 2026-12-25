// Accounts: status, hello (creates the account: the welcome bonus; daily coins), me, the lobby poll,
// recovery.
import { API_VERSION, DAILY_COINS, LEDGER_SHOWN, MOVED_BAN, PK_MAX, RECOVERY_KEEP, START_COINS, returnCredit, testMode } from './config.js';
import { apiLimits } from './limits.js';
import { ACCOUNT_SQL, authHeaders, authenticate, checkAhead, keyFor, missingSql, present, readAccount, signedText, take, verifySig } from './auth.js';
import { invitesStatement, card } from './challenges.js';
import { HttpError, bad, ok, parseJson } from './http.js';
import { ipDayHash } from './iphash.js';
import { reservedIn } from './names.js';
import { inboxOf, inboxStatement, noteRows, notesOn, verOf } from './notify.js';
import { creditOnReturn } from './pay.js';
import { cfgOf, publicCfg } from './settings.js';
import { isDue, settleActive, settleTid } from './settle.js';
import { moveTickets, supportOn, unreadOf, unreadStatement } from './support.js';
import { b64decode, cleanText, isInt, istDay, newRecoveryCode, randomHex, recoveryLetters, rupeesOf, sha256Hex, toHex, utf8 } from './util.js';

// GET /v1/status (no auth) -> {v, test_mode, fees, cfg}: cfg is every runtime setting but
// settings.js HIDDEN as it is now (settings.js: at most one database read every SETTINGS_TTL per
// isolate); fees = cfg.fees.
export async function status(cx) {
  const cfg = await cfgOf(cx);
  return ok({ v: API_VERSION, test_mode: testMode(cx.env), fees: cfg.fees, cfg: publicCfg(cfg) }, cx.now);
}

// POST /v1/hello {pk, name, ver} -> {id, coins, win_coins, bought, fresh, recovery, daily, bonus,
// update_url}: signed with the key in the body (the id must be the start of its hash); creates the
// account on first sight. bonus: the welcome bonus this call gave (only the call that made the
// account). update_url: the runtime setting (a link on the download site, or ""), also in /v1/status.
// bought: the BOUGHT total in whole rupees (src/withdraw.js; also in me, lobby, recover, withdraw
// and an order's state). coins and bought of the call that makes an account again after an admin
// DELETE include the orders of that id paid while it was deleted (createAccount).
export async function hello(cx) {
  const b = parseJson(cx.raw);
  const name = cleanText(b.name, 1, 16);
  // ver: the game's version name ("1.11.1") or code (28)
  const ver = b.ver === undefined ? '' : isInt(b.ver, 0, 1e9) ? String(b.ver) : cleanText(b.ver, 0, 24);
  if (typeof b.pk !== 'string' || b.pk.length > PK_MAX || name === null || ver === null) throw bad();
  const h = authHeaders(cx.req);
  const id = (await sha256Hex(b.pk)).slice(0, 32);
  if (id !== h.id) throw new HttpError(401, 'sig');
  const acct = await readAccount(cx.env, id);
  if (acct && acct.pk !== b.pk) throw new HttpError(401, 'sig'); // (a 128-bit id collision)
  const key = await keyFor(id, b.pk);
  if (!key) throw bad(); // not an RSA-2048 public key in the game's PEM form
  if (!(await verifySig(key, signedText(cx, h.tsText), h.sig))) throw new HttpError(401, 'sig');
  // (money v3 B18, while the runtime setting reserved_names is on: a name of the game's team is
  // refused, for a new account and an old one alike; nothing is written)
  const reserved = (await cfgOf(cx)).reserved_names ? reservedIn(name) : '';
  if (reserved) throw new HttpError(400, 'name', { why: 'reserved', msg: `Names with "${reserved}" are kept for the game's team. Choose another name.` });
  if (!acct) return createAccount(cx, h, b.pk, name, ver);

  await take(cx, h, acct);
  const db = cx.env.DB;
  const now = cx.now;
  const daily = testMode(cx.env) ? DAILY_COINS : 0;
  const op = randomHex(16);
  const r = await db.batch([
    db.prepare('UPDATE accounts SET name = ?2, ver = ?3 WHERE id = ?1').bind(id, name, ver),
    // the first hello of an IST day: the daily coins (guarded: once a day, even for two at once)
    db
      .prepare('UPDATE accounts SET coins = coins + ?2, daily_day = ?3, op = ?4 WHERE id = ?1 AND closed = 0 AND daily_day < ?3 AND ?2 > 0')
      .bind(id, daily, istDay(now), op),
    db
      .prepare(`INSERT INTO ledger (pid, d, kind, ref, at, bal) SELECT id, ?2, 'daily', '', ?3, coins FROM accounts WHERE id = ?1 AND op = ?4`)
      .bind(id, daily, now, op),
    db.prepare('SELECT coins, win_coins, bought_paise FROM accounts WHERE id = ?1').bind(id),
  ]);
  const a = present(r[3].results[0]);
  const { update_url } = await cfgOf(cx);
  return ok(
    { id, coins: a.coins, win_coins: a.win_coins, bought: rupeesOf(a.bought_paise), fresh: false, recovery: '', daily: r[1].meta.changes === 1 ? daily : 0, bonus: 0, update_url },
    now
  );
}

// POST /v1/adult {adult: true} -> {adult}: the player said in the game that he is 18 or older (money
// v3 B16): accounts.adult becomes the moment of the first such call (later ones change nothing) and
// is answered. While the runtime setting adult_only is on, paid rooms, BUY and WITHDRAW need it
// (auth.js accountGate). Never closed: a statement about the player, no money.
export async function adult(cx) {
  const b = parseJson(cx.raw);
  if (b.adult !== true) throw bad();
  const acct = await authenticate(cx);
  const db = cx.env.DB;
  const r = await db.batch([
    db.prepare('UPDATE accounts SET adult = ?2 WHERE id = ?1 AND adult = 0').bind(acct.id, cx.now),
    db.prepare('SELECT adult FROM accounts WHERE id = ?1').bind(acct.id),
  ]);
  return ok({ adult: r[1].results[0]?.adult ?? 0 }, cx.now);
}

// The accounts that count against the runtime setting max_accounts: every account row, closed ones
// too (an account closed by a recovery keeps its place until the admin panel deletes it).
const ALL_ACCOUNTS = 'SELECT COUNT(*) AS n FROM accounts';

// The first hello of an id: START_COINS (test mode), the welcome bonus (the runtime setting
// signup_bonus, DEPOSIT coins with a 'bonus' ledger row), a one-time recovery code (only its hash
// is kept), at most max_accounts accounts on the whole server (403 "server_full"), at most
// NEW_ACCOUNTS_PER_IP new accounts per IP and IST day (the IP is kept only as a keyed hash with
// the day: src/iphash.js; without the Worker secret IP_KEY no account is made, 500 "server"). The
// creation day's daily coins are the start coins. All of it is one batch: the account row exists
// exactly when its start and bonus rows do, so a hello gives a bonus once per account (a hello
// repeated after a crash finds the account and gives nothing; two at once: one batch makes the
// account, the other fails on its id and writes nothing). recover keeps it to one per player. A
// phone whose account the admin panel deleted makes the same id again: while the
// Worker variable CREDIT_ON_RETURN is on, the same batch credits it the orders of that id paid
// while it was deleted and the variable was on (src/pay.js creditOnReturn, MONEY_AUTO D13), so
// coins and bought tell the balance and the BOUGHT total with them.
async function createAccount(cx, h, pk, name, ver) {
  const db = cx.env.DB;
  const now = cx.now;
  checkAhead(h.ts, now); // (its ts is the account's first last_ts: src/auth.js THE TIME AHEAD)
  const ip = cx.req.headers.get('cf-connecting-ip') || 'none';
  const ipHash = await ipDayHash(cx.env, 'accounts', ip, now);
  const recovery = newRecoveryCode();
  const recHash = (await recHashes(cx.env, recovery.replaceAll('-', ''), (await cfgOf(cx)).recovery_keyed)).store;
  const start = testMode(cx.env) ? START_COINS : 0;
  const cfg = await cfgOf(cx);
  const cap = cfg.max_accounts;
  const bonus = cfg.signup_bonus;
  const full = await db.prepare(ALL_ACCOUNTS).first();
  if (full.n >= cap) throw new HttpError(403, 'server_full');
  const op = randomHex(16);
  const made = 'FROM accounts WHERE id = ?1 AND op = ?2';
  let r;
  try {
    r = await db.batch([
      db
        .prepare(`INSERT INTO ip_days (h, day, n, op) VALUES (?1, ?2, 1, ?3)
          ON CONFLICT (h) DO UPDATE SET n = n + 1, op = excluded.op WHERE ip_days.n < ?4`)
        .bind(ipHash, istDay(now), op, apiLimits(cx.env).NEW_ACCOUNTS_PER_IP),
      db
        .prepare(`INSERT INTO accounts (id, pk, name, ver, coins, last_ts, rate_win, rate_n, created, seen, daily_day, rec_hash, op)
          SELECT ?1, ?2, ?3, ?4, ?5, ?6, ?7, 1, ?7, ?7, ?8, ?9, ?10 WHERE EXISTS (SELECT 1 FROM ip_days WHERE h = ?11 AND op = ?10)
            AND (${ALL_ACCOUNTS}) < ?12`)
        .bind(h.id, pk, name, ver, start + bonus, h.ts, now, istDay(now), recHash, op, ipHash, cap),
      db.prepare(`INSERT INTO ledger (pid, d, kind, ref, at, bal) SELECT id, ?3, 'start', '', created, ?3 ${made} AND ?3 > 0`).bind(h.id, op, start),
      db.prepare(`INSERT INTO ledger (pid, d, kind, ref, at, bal) SELECT id, ?3, 'bonus', '', created, coins ${made} AND ?3 > 0`).bind(h.id, op, bonus),
      ...creditOnReturn(db, h.id, op, now, returnCredit(cx.env), await cfgOf(cx)),
      db.prepare(`SELECT coins, bought_paise ${made}`).bind(h.id, op),
    ]);
  } catch (e) {
    // the same new id said hello twice at once: the other call made the account (nothing of this
    // batch was written); the client repeats this call with a newer ts
    const again = await db.prepare('SELECT last_ts FROM accounts WHERE id = ?1').bind(h.id).first();
    if (again) throw new HttpError(409, 'ts', { last: again.last_ts });
    throw e;
  }
  if (r[1].meta.changes !== 1) {
    const n = await db.prepare(ALL_ACCOUNTS).first();
    throw n.n >= cap ? new HttpError(403, 'server_full') : new HttpError(429, 'accounts');
  }
  const a = r.at(-1).results[0];
  return ok({ id: h.id, coins: a.coins, win_coins: 0, bought: rupeesOf(a.bought_paise), fresh: true, recovery, daily: 0, bonus, update_url: cfg.update_url }, now);
}

const LEDGER_SQL = 'SELECT d, w, kind, ref, at, bal FROM ledger WHERE pid = ?1 ORDER BY n DESC LIMIT ?2';

// GET /v1/me -> {id, coins, win_coins, paid_coins, bought, active, ledger (newest 20: {d, w, kind, ref, at, bal})}
// (bought: the BOUGHT total in whole rupees: a withdrawal needs cfg.withdraw_min_bought, src/withdraw.js)
export async function me(cx) {
  const acct = await settleActive(cx.env, await authenticate(cx), cx.now);
  const db = cx.env.DB;
  const [a, l] = await db.batch([db.prepare(ACCOUNT_SQL).bind(acct.id), db.prepare(LEDGER_SQL).bind(acct.id, LEDGER_SHOWN)]);
  const s = present(a.results[0]);
  return ok(
    { id: s.id, coins: s.coins, win_coins: s.win_coins, paid_coins: s.paid_coins, bought: rupeesOf(s.bought_paise), active: s.active || '', ledger: l.results },
    cx.now
  );
}

const MS_RE = /^[0-9]{1,16}$/;

// GET /v1/lobby?since=<ms> -> {coins, win_coins, bought, active, invites (max 5, newest first)}: the lobby's poll.
export async function lobby(cx) {
  const s = cx.url.searchParams.get('since');
  if (s !== null && !(MS_RE.test(s) && Number.isSafeInteger(Number(s)))) throw bad();
  const since = s === null ? 0 : Number(s);
  const acct = await settleActive(cx.env, await authenticate(cx), cx.now);
  const db = cx.env.DB;
  // the INBOX's count, only while `notes` is on (src/notify.js): off, the batch is its two statements
  const cfg = await cfgOf(cx);
  const inbox = notesOn(cfg);
  // (the same for the answers of SUPPORT he has not read: src/support.js, always the last statement)
  const support = supportOn(cfg);
  const stmts = [db.prepare(ACCOUNT_SQL).bind(acct.id), invitesStatement(db, acct.id, since, cx.now)];
  if (inbox) stmts.push(inboxStatement(db, acct.id, cx.now, verOf(cx.url.searchParams.get('v'))));
  if (support) stmts.push(unreadStatement(db, acct.id));
  const r = await db.batch(stmts);
  const [a, inv, box] = r;
  const mine = present(a.results[0]);
  return ok(
    {
      coins: mine.coins,
      win_coins: mine.win_coins,
      bought: rupeesOf(mine.bought_paise),
      active: mine.active || '',
      invites: inv.results.map((c) => card(c)),
      ...(inbox ? { inbox: inboxOf(box.results[0]) } : {}),
      ...(support ? { support: unreadOf(r.at(-1).results[0]) } : {}),
    },
    cx.now
  );
}

// (recover's 409 "busy" when the caller's own account is the one in a live challenge)
const MINE = Object.freeze({ mine: true });

// POST /v1/recover {code} -> {coins, win_coins, bought, bonus_back}: moves the coins of the account
// the code belongs to (the whole balance with its winning part, and old paid_coins) onto the
// caller's account and closes that one for good: its restore blob goes too; a code works once. The
// code is the account's newest, or the one that replaced within its time (recoveryNew): whichever is
// used, both are used up.
// The old account's BOUGHT total (src/withdraw.js) is added to the caller's in the same batch (the
// old account keeps its own: an order of it paid later adds to both, src/pay.js credit), so a
// player who bought on an old phone may still withdraw after restoring. The old account's gift
// switches (accounts.gift_block, set in the admin panel; src/gift.js) carry over the same way: the
// caller's account keeps its own and gets the old one's too. So do the old account's bans, with their
// reasons and ends: the owner's that hold now, and the automatic ones that were not lifted (an ended
// one still counts for the number of the next: src/match.js earlierBans). 404 "code"
// (no such code), 409 "self" (the caller's own code), 409 "busy" (that account is in a live
// challenge, or checked in to a cup that is not over: seated), 409 "busy" {mine: true} (the caller's
// own account is in a live challenge: its fee is held there).
// ONE WELCOME BONUS PER PLAYER (the owner's rule, 5 Dec 2026): when the old account ever had a
// welcome bonus (its own 'bonus' row, or the admin's BONUS TO ALL "Welcome bonus"), the caller's
// own welcome bonus goes back in the same batch: a 'bonus' row (ref the old account, note "one per
// player") of minus what is left of it (its 'bonus' rows' sum: a second recovery takes nothing
// more), at most the DEPOSIT coins the caller holds after the move; bonus_back = those coins (0:
// none). WINNING coins are never touched. Only an account's own rows count, those since it was
// made: after an admin DELETE the same phone's new account has the same id, and the old rows stay
// for the books. The caller may not be in a live challenge either (a due one is settled first): a
// fee it paid is DEPOSIT out of the take-back's reach that comes back in full when the room ends.
// (seated: once the account is closed nobody can play that place any more, and its entry would be lost. A place that
// is not checked in stops nothing: its entry comes back by itself when the check-in closes, to where the coins are then)
const SEATED = `EXISTS (SELECT 1 FROM cup_players p JOIN cups c ON c.cid = p.cid
  WHERE p.pid = ?1 AND p.st IN ('in', 'wait') AND p.checked > 0 AND c.state IN ('open', 'set', 'run'))`;
async function seated(db, pid) {
  try {
    return (await db.prepare(`SELECT ${SEATED} AS y`).bind(pid).first()).y === 1;
  } catch (e) {
    if (/no such table: cup/.test(e?.message ?? '')) return null; // (a database from before the cups: migration 0026)
    throw e;
  }
}

export async function recover(cx) {
  const letters = recoveryLetters(parseJson(cx.raw).code);
  if (!letters) throw bad();
  const acct = await settleActive(cx.env, await authenticate(cx), cx.now);
  const db = cx.env.DB;
  // the code in every form an account may keep it in (recHashes: keyed with REC_KEY, keyed with
  // REC_KEY_OLD, plain; null for a form there is no key for)
  const look = (await recHashes(cx.env, letters)).look;
  // (hash: the one of the account's codes that this is, as the account keeps it)
  const oldAccount = () =>
    db
      .prepare(`SELECT a.id, CASE WHEN a.rec_hash IN (?1, ?2, ?3) THEN a.rec_hash ELSE a.rec_old END AS hash,
          e.tid AS active, c.state, c.deadline, c.first_report, c.started, ${missingSql('c')} AS missing FROM accounts a
        LEFT JOIN entries e ON e.pid = a.id AND e.st IN ('paid', 'in') LEFT JOIN challenges c ON c.tid = e.tid
        WHERE (a.rec_hash IN (?1, ?2, ?3) OR (a.rec_old IN (?1, ?2, ?3) AND a.rec_old_until > ?4)) AND a.closed = 0`)
      .bind(...look, cx.now)
      .first();
  let old = await oldAccount();
  if (!old) {
    if (look[0] === null) recSay(cx.env, 'a keyed recovery form is unavailable (REC_KEY is not usable): a code kept with it cannot be found');
    throw new HttpError(404, 'code');
  }
  if (old.id === acct.id) throw new HttpError(409, 'self');
  if (old.active && isDue(old.state, old.deadline, old.first_report, cx.now, old.started, old.missing)) {
    await settleTid(cx.env, old.active, cx.now);
    old = (await oldAccount()) || old;
  }
  if (old.active) throw new HttpError(409, 'busy');
  const seat = await seated(db, old.id);
  if (seat) throw new HttpError(409, 'busy');
  if (acct.active) throw new HttpError(409, 'busy', MINE);

  const op = randomHex(16);
  const now = cx.now;
  const moved = 'EXISTS (SELECT 1 FROM accounts WHERE id = ?1 AND op = ?2)';
  // ?1 the old account, ?2 op, ?3 the caller, ?4 now, ?5 the code's hash as that account keeps it
  const r = await db.batch([
    // the gate: the code still that account's, neither account in a live challenge (the caller may
    // have joined one since the read), and that one not checked in to a cup
    db
      .prepare(`UPDATE accounts SET closed = 1, closed_at = ?4, moved_to = ?3, rec_hash = NULL, rec_old = NULL, rec_old_until = 0, op = ?2
        WHERE id = ?1 AND (rec_hash = ?5 OR (rec_old = ?5 AND rec_old_until > ?4)) AND closed = 0 AND id != ?3
          AND NOT EXISTS (SELECT 1 FROM entries WHERE pid IN (?1, ?3) AND st IN ('paid', 'in'))${seat === null ? '' : ` AND NOT ${SEATED}`}
          AND EXISTS (SELECT 1 FROM accounts m WHERE m.id = ?3 AND m.closed = 0)`)
      .bind(old.id, op, acct.id, now, old.hash),
    db
      .prepare(`UPDATE accounts SET coins = coins + (SELECT o.coins FROM accounts o WHERE o.id = ?1),
          paid_coins = paid_coins + (SELECT o.paid_coins FROM accounts o WHERE o.id = ?1),
          win_coins = win_coins + (SELECT o.win_coins FROM accounts o WHERE o.id = ?1),
          bought_paise = bought_paise + (SELECT o.bought_paise FROM accounts o WHERE o.id = ?1),
          gift_block = gift_block | (SELECT o.gift_block FROM accounts o WHERE o.id = ?1)
        WHERE id = ?3 AND ${moved}`)
      .bind(old.id, op, acct.id),
    db
      .prepare(`INSERT INTO ledger (pid, d, pd, w, kind, ref, at, bal)
        SELECT m.id, o.coins, o.paid_coins, o.win_coins, 'recover_in', o.id, ?4, m.coins FROM accounts o, accounts m
        WHERE o.id = ?1 AND o.op = ?2 AND m.id = ?3`)
      .bind(old.id, op, acct.id, now),
    db
      .prepare(`INSERT INTO ledger (pid, d, pd, w, kind, ref, at, bal)
        SELECT id, -coins, -paid_coins, -win_coins, 'recover_out', ?3, ?4, 0 FROM accounts WHERE id = ?1 AND op = ?2`)
      .bind(old.id, op, acct.id, now),
    db.prepare('UPDATE accounts SET coins = 0, paid_coins = 0, win_coins = 0 WHERE id = ?1 AND op = ?2').bind(old.id, op),
    // one welcome bonus per player (see above): the take-back row first, then the balance by it
    // (the newest ledger row, when this batch wrote it)
    db
      .prepare(`INSERT INTO ledger (pid, d, w, kind, ref, at, bal, note)
        SELECT m.id, -t.x, 0, 'bonus', ?1, ?4, m.coins - t.x, 'one per player'
        FROM accounts m, (SELECT MIN(
            (SELECT COALESCE(SUM(l.d), 0) FROM ledger l WHERE l.pid = ?3 AND l.kind = 'bonus' AND l.at >= (SELECT created FROM accounts WHERE id = ?3)),
            (SELECT coins - win_coins FROM accounts WHERE id = ?3)) AS x) t
        WHERE m.id = ?3 AND t.x > 0 AND ${moved}
          AND EXISTS (SELECT 1 FROM ledger lo WHERE lo.pid = ?1 AND lo.at >= (SELECT created FROM accounts WHERE id = ?1)
            AND ((lo.kind = 'bonus' AND lo.d > 0) OR (lo.kind = 'admin_bonus' AND lo.note = 'Welcome bonus' COLLATE NOCASE)))`)
      .bind(old.id, op, acct.id, now),
    db
      .prepare(`UPDATE accounts SET coins = coins + (SELECT d FROM ledger WHERE n = (SELECT MAX(n) FROM ledger))
        WHERE id = ?3 AND ${moved} AND EXISTS (SELECT 1 FROM ledger WHERE n = (SELECT MAX(n) FROM ledger)
          AND pid = ?3 AND kind = 'bonus' AND ref = ?1 AND at = ?4 AND d < 0)`)
      .bind(old.id, op, acct.id, now),
    // its bans (copies: MOVED_BAN), in their order
    db
      .prepare(`INSERT INTO match_actions (report, account, at, reason, level, until, evidence, room)
        SELECT '${MOVED_BAN}' || ?2 || ':' || id, ?3, at, reason, level, until, evidence, room FROM match_actions
        WHERE account = ?1 AND level > 0 AND lifted = 0 AND ${moved} ORDER BY id`)
      .bind(old.id, op, acct.id),
    db
      .prepare(`INSERT INTO player_bans (account, at, until, reason, note, admin, op)
        SELECT ?3, at, until, reason, note, admin, '${MOVED_BAN}' || ?2 || ':' || id FROM player_bans
        WHERE account = ?1 AND lifted = 0 AND (until = 0 OR until > ?4) AND ${moved} ORDER BY id`)
      .bind(old.id, op, acct.id, Math.floor(now / 1000)),
    // a closed account's key is never handed back (restore.js)
    db.prepare(`DELETE FROM restores WHERE pid = ?1 AND ${moved}`).bind(old.id, op),
    ...(supportOn(await cfgOf(cx)) ? [moveTickets(db, old.id, op, acct.id)] : []),
    // moved_away to the old account, as its recover_out row (INBOX; before the last statement)
    ...noteRows(db, await cfgOf(cx), { kind: 'moved_away', from: 'accounts', where: 'id = ?1 AND op = ?2', params: [old.id, op, acct.id, now], pid: 'id', at: now }),
    // the caller's wallets, and the take-back when this batch wrote it (still the newest row)
    db
      .prepare(`SELECT coins, win_coins, bought_paise, COALESCE((SELECT -d FROM ledger WHERE n = (SELECT MAX(n) FROM ledger)
          AND pid = ?1 AND kind = 'bonus' AND ref = ?2 AND at = ?3 AND d < 0), 0) AS bonus_back FROM accounts WHERE id = ?1`)
      .bind(acct.id, old.id, now),
  ]);
  if (r[0].meta.changes !== 1) {
    const again = await oldAccount();
    if (!again) throw new HttpError(404, 'code'); // used meanwhile
    if (again.active || await seated(db, old.id)) throw new HttpError(409, 'busy');
    if (present(await readAccount(cx.env, acct.id)).active) throw new HttpError(409, 'busy', MINE); // joined one meanwhile
    throw new HttpError(409, 'state');
  }
  const mine = r.at(-1).results[0];
  return ok({ coins: mine.coins, win_coins: mine.win_coins, bought: rupeesOf(mine.bought_paise), bonus_back: mine.bonus_back }, now);
}

// ---- KEYED RECOVERY CODES
// An account keeps its recovery code only as a hash of the code's 12 letters: hex SHA-256 of them
// (the plain form), or, with the runtime setting recovery_keyed on and the Worker secret REC_KEY
// set, hex HMAC-SHA256(REC_KEY, "wolf-arena/rec/v2|" + letters) (the keyed form). REC_KEY is 32
// random bytes in base64, like IP_KEY (src/iphash.js). A code is looked up in every form it may be
// kept in: keyed with REC_KEY, keyed with REC_KEY_OLD (optional: a key that was replaced, looked up
// and never used to keep a code) and plain, so codes kept before keep working; nothing is ever
// hashed again. REC_KEY must never change or go: codes kept with it could no longer be found (a
// key that has to change moves to REC_KEY_OLD). A secret that is set but not 32 bytes in base64
// counts as not set. Without a usable REC_KEY new codes are kept in the plain form. The log says
// each of these once per isolate, never with a key or a code: a secret that is not 32 bytes in
// base64, recovery_keyed on without a usable REC_KEY, a code not found while REC_KEY is not usable.
const REC_LABEL = 'wolf-arena/rec/v2|';
// 32 bytes in base64: 43 characters and the padding "=" (or none); the URL-safe alphabet too
const REC_KEY_RE = /^[A-Za-z0-9+/_-]{43}=?$/;
const recKeys = new Map(); // secret name -> {text, key, set}: the key imported from that text
const recSaid = new WeakMap(); // database binding (one an isolate) -> the log lines written for it

// One log line, once per isolate.
function recSay(env, line) {
  const db = env?.DB;
  let said = db !== null && typeof db === 'object' ? recSaid.get(db) : null;
  if (!said) {
    said = new Set();
    if (db !== null && typeof db === 'object') recSaid.set(db, said);
  }
  if (said.has(line)) return;
  said.add(line);
  console.warn(`wa-api: ${line}`);
}

// The HMAC key of the secret env[name], or null (not set, or not 32 bytes in base64).
async function recKey(env, name) {
  const text = env?.[name];
  let k = recKeys.get(name);
  if (!k || k.text !== text) {
    const t = String(text ?? '').trim();
    let key = null;
    if (REC_KEY_RE.test(t)) {
      const raw = b64decode(`${t.replace(/=$/, '').replaceAll('-', '+').replaceAll('_', '/')}=`);
      if (raw && raw.length === 32) key = await crypto.subtle.importKey('raw', raw, { name: 'HMAC', hash: 'SHA-256' }, false, ['sign']);
    }
    k = { text, key, set: t !== '' };
    recKeys.set(name, k);
  }
  if (k.set && k.key === null) recSay(env, `${name} is not 32 bytes in base64: no recovery code is kept or looked up with it`);
  return k.key;
}

// A code's 12 letters as an account may keep them: {store, look: [k1, k2, plain]}. k1, k2: keyed
// with REC_KEY, REC_KEY_OLD (null without that key); plain: SHA-256. store: the form a new or
// renewed code is kept in: k1 when `keyed` (the runtime setting recovery_keyed) is on and REC_KEY
// is usable, else plain.
export async function recHashes(env, letters, keyed = false) {
  const mac = async (k) => (k ? toHex(await crypto.subtle.sign('HMAC', k, utf8(REC_LABEL + letters))) : null);
  const k1 = await mac(await recKey(env, 'REC_KEY'));
  const k2 = await mac(await recKey(env, 'REC_KEY_OLD'));
  const plain = await sha256Hex(letters);
  if (keyed === true && k1 === null) recSay(env, 'recovery_keyed is on but REC_KEY is not usable: new recovery codes are kept in the plain form');
  return { store: keyed === true && k1 !== null ? k1 : plain, look: [k1, k2, plain] };
}

// A NEW CODE (accounts.rec_hash; rec_old, rec_old_until: migration 0021)
// POST /v1/recovery/new {} -> {recovery: "ABCD-EFGH-JKLM"}: a new recovery code for the caller's
// account, in place of the one it had. The answer can get lost on its way, and nobody has seen the new
// code then: so the code it had still restores the account too, for RECOVERY_KEEP after the newest
// such call, or until the phone says that it kept the new one (recoverySaved). Asked again before
// that, the code that stays is still the one from before the first call, never the one in between
// that no phone said it had. A closed account is refused (403 "closed", as by any call).
export async function recoveryNew(cx) {
  parseJson(cx.raw);
  const acct = await authenticate(cx);
  const recovery = newRecoveryCode();
  const { store } = await recHashes(cx.env, recovery.replaceAll('-', ''), (await cfgOf(cx)).recovery_keyed);
  const r = await cx.env.DB
    .prepare(`UPDATE accounts SET rec_old = CASE WHEN rec_old_until > ?3 THEN rec_old ELSE rec_hash END, rec_old_until = ?4, rec_hash = ?2
      WHERE id = ?1 AND closed = 0 RETURNING id`)
    .bind(acct.id, store, cx.now, cx.now + RECOVERY_KEEP)
    .first();
  if (!r) throw new HttpError(403, 'closed');
  return ok({ recovery }, cx.now);
}

// POST /v1/recovery/saved {code} -> {saved: true}: the phone kept `code` (and showed it): the code it
// replaced restores nothing from now on. Only for the account's newest code: 404 "code" for any other
// one, and nothing changes (the phone's code is not the account's: it asks for a new one). Sent again,
// it answers the same.
export async function recoverySaved(cx) {
  const letters = recoveryLetters(parseJson(cx.raw).code);
  if (!letters) throw bad();
  const acct = await authenticate(cx);
  const { look } = await recHashes(cx.env, letters);
  const r = await cx.env.DB
    .prepare('UPDATE accounts SET rec_old = NULL, rec_old_until = 0 WHERE id = ?1 AND closed = 0 AND rec_hash IN (?2, ?3, ?4) RETURNING id')
    .bind(acct.id, ...look)
    .first();
  if (!r) throw new HttpError(404, 'code');
  return ok({ saved: true }, cx.now);
}
