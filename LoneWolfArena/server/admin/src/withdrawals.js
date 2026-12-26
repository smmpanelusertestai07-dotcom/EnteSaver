// WITHDRAWALS: the requests (filter by state) and the owner's answer to one: PAID ('paid', an
// optional note such as the bank reference) or REJECT ('rejected', a reason; the coins go back to
// the player's WINNING wallet in the same batch, a withdraw_back row the player reads as
// "Withdrawal rejected: <reason>"). A guarded change: only a request still 'requested' is answered,
// once, whoever taps first. CLAIM, pressed before paying, keeps the player's cancel, the cron's
// return, a DELETE and the other admins off a request while the owner pays it (claim below). A
// request made with the automatic return on (src/withdraw.js, auto_return 1) must be claimed
// before it is paid: its UPI ID shows only once it is claimed (db.js UPI_SHOWN), and PAID is taken
// only from the admin who claimed it. BOUNCED gives back the diamonds of a paid request whose
// payment the bank returned (bounced below).
import { HttpError, ok } from './http.js';
import { GATED, HOME, NEW_OP, PAGE, UPI_MASKED, UPI_SHOWN, WID_RE, bad, change, cursorOf, inrOf, newTok, opOf, page, stmt, textOf } from './db.js';
import { Where } from './books.js';
import { CLAIM_WAIT, DAY, WITHDRAW_WAIT } from '../../src/config.js';
import { istTime } from '../../src/util.js';
import { BACK_NOTES, untilOf } from '../../src/withdraw.js';
import { collusionRules, marksOf } from './collusion.js';
import { cupTables } from './runtime.js';
import { ADMIN_WAIT_MS, noteRows } from '../../src/notify.js';
import { settings } from '../../src/settings.js';

const STATES = ['requested', 'paid', 'rejected'];

// The days the gift and win lines of a request look back (the list below): what the panel shows,
// not a limit of anything.
export const GIFTS_SEEN_D = 30;

// How a request ended, in one word ('' while it waits): paid; rejected (an admin's REJECT, or the
// DELETE of its account); returned (by 'SERVER': the cron gave its diamonds back, not paid in
// time, src/withdraw.js sweepWithdrawals); cancelled (by 'PLAYER': its player took it back,
// POST /v1/withdraw/cancel); bounced (paid, then the bank returned the payment: BOUNCED below).
// An admin's name is lower case (password.js NAME_RE), so it is never one of those two words.
export const resultOf = (w) =>
  w.state === 'requested'
    ? ''
    : w.state === 'paid'
      ? 'paid'
      : w.bounced_at > 0
        ? 'bounced'
        : w.by === 'SERVER'
          ? 'returned'
          : w.by === 'PLAYER'
            ? 'cancelled'
            : 'rejected';

// What the panel shows of a request's course besides its state (w: a withdrawals row): claimed_at
// and claimed_by (CLAIM below; 0 and '' while nobody claimed it), until (while it waits, when it
// comes back to the player by itself: src/withdraw.js untilOf, WITHDRAW_WAIT after it was made and
// no sooner than CLAIM_WAIT after a claim; 0 once answered, and for a request made with the
// automatic return off), result (resultOf), auto_return (1: CLAIM before paying it; its upi is
// null until then) and bounced_at, bounced_by (BOUNCED below; 0 and '' for every other request).
export const courseOf = (w) => ({
  claimed_at: w.claimed_at, claimed_by: w.claimed_by, until: untilOf(w), result: resultOf(w), auto_return: w.auto_return,
  bounced_at: w.bounced_at, bounced_by: w.bounced_by,
});

// What the review marks read of the cups whose prizes the player of w took since `since` (SQL inside the list's own; me: his
// place there, also one he had before RESTORE COINS moved him here; b: its prize in the cup's book). A match has two sides, a
// player each, or in a cup of teams a team each (its code): SIDE.
const SIDE = (x) => `CASE ${x}.side WHEN '' THEN ${x}.pid ELSE ${x}.side END`;
function cupMarks(since) {
  const mine = `cup_players me JOIN cup_book b ON b.cid = me.cid AND b.kind = 'prize' AND b.pid = me.pid AND b.at >= ${since}`;
  const his = "me.prize > 0 AND me.pid IN (SELECT w.pid UNION ALL SELECT r.ref FROM ledger r WHERE r.pid = w.pid AND r.kind = 'recover_in')";
  const won = `g.cid = me.cid AND g.state = 'done' AND ((g.win = 0 AND g.a = ${SIDE('me')}) OR (g.win = 1 AND g.b = ${SIDE('me')}))`;
  return {
    // the players he won a match against (o), once a match
    lost: `FROM ${mine} JOIN cup_games g ON ${won} AND g.why IN ('played', 'late')
      JOIN cup_players o ON o.cid = me.cid AND ${SIDE('o')} = CASE g.win WHEN 0 THEN g.b ELSE g.a END WHERE ${his} AND o.pid != w.pid`,
    // the part of his prizes that came from players who never bought coins: as much as their entries are of all the cup kept
    free: `(SELECT COALESCE(SUM((SELECT b.amount * SUM(CASE WHEN x.pid != me.pid AND oa.bought_paise = 0 THEN CASE x.kind WHEN 'in' THEN x.amount ELSE -x.amount END ELSE 0 END)
        / SUM(CASE x.kind WHEN 'in' THEN x.amount ELSE -x.amount END)
        FROM cup_book x LEFT JOIN accounts oa ON oa.id = x.pid WHERE x.cid = me.cid AND x.kind IN ('in', 'back'))), 0) FROM ${mine} WHERE ${his})`,
    // the cups he won it in without one match played
    alone: `(SELECT COUNT(*) FROM ${mine} WHERE ${his} AND EXISTS (SELECT 1 FROM cup_games g WHERE ${won} AND g.why = 'late')
      AND NOT EXISTS (SELECT 1 FROM cup_games g WHERE g.cid = me.cid AND g.why = 'played' AND ${SIDE('me')} IN (g.a, g.b)))`,
  };
}

// GET withdrawals?state=requested|paid|rejected|all&after= -> {list, next, counts}. Waiting ones
// oldest first (paid in the order asked; the ones nobody claimed also come back by themselves in
// that order), the others newest first. Each one's bought_inr: the player's BOUGHT total now
// ("10.00"; null when the account is deleted), which a request needs to reach the setting
// withdraw_min_bought (a request made before that rule, or while it was 0, may have less); and its
// course (courseOf). 'rejected' lists the returned and cancelled ones too (their result says which).
// upi: null on a request with auto_return that waits unclaimed (CLAIM answers it with its UPI ID).
// Its player's last GIFTS_SEEN_D days, in this life of the account (since its created; all of them
// null when it is deleted): gifts_in, gifts_from (the coins it got as gifts, from how many
// players); won (its prizes, of paid rooms and of cups); won_free (in the rooms of those prizes, the
// entry fees of the players who lost and never bought coins: bought_paise 0, which follows RESTORE
// COINS; a player deleted since is not counted; of a cup's prize as much as the entries of such
// players are of all its entries). And its review marks (money v3 M12, collusion.js; they never hold
// or refuse anything): marks, the words that apply (same_loser, gift_loser, free_coins, no_show,
// new_upi); loser {pid, name, n}: the player who lost the most of those rooms, and of the matches it
// won in the cups of those prizes (null: none); gifts_losers: the coins it got as gifts from players
// who lost those rooms or matches; no_shows: how many of those rooms had nobody of the losing side in
// the match (no beat after START and no report: src/settle.js isMissing), and how many of those cups
// it won a prize in without one match played, the other side of a match never being there. ban {until (unix s, 0: for good), reason}: its ban that holds now, automatic or
// the owner's, the one that lasts longest (null: none); ban_before: it once had a ban for fair play that was
// not lifted. Both inform only, as the marks.
export async function withdrawals(cx) {
  const s = cx.url.searchParams;
  const state = s.get('state') || 'requested';
  if (state !== 'all' && !STATES.includes(state)) throw bad('state', 'No such state.');
  const up = state === 'requested';
  const after = cursorOf(s.get('after'), true);
  const w = new Where();
  if (state !== 'all') w.add('w.state = $1', state);
  if (after) w.add(up ? '(w.created > $1 OR (w.created = $1 AND w.wid > $2))' : '(w.created < $1 OR (w.created = $1 AND w.wid < $2))', after.n, after.key);
  const dir = up ? 'ASC' : 'DESC';
  const db = cx.env.DB;
  const since = `MAX(?${w.params.length + 1}, a.created)`; // (bound after the filter's values)
  const nowS = `?${w.params.length + 2}`;
  const seen = `l.pid = w.pid AND l.at >= ${since}`;
  // (the rooms whose prize it took and who lost them: o)
  const lost = `FROM ledger l JOIN entries o ON o.tid = l.ref AND o.st = 'lost' AND o.pid != w.pid WHERE ${seen} AND l.kind = 'prize'`;
  const cups = (await cupTables(db)) ? cupMarks(since) : null; // (null: a database from before the cups)
  const [l, c] = await db.batch([
    db
      .prepare(`SELECT w.wid, w.pid, a.name, a.closed, a.blocked, a.bought_paise, ${UPI_SHOWN('w')} AS upi, w.amount, w.state, w.created,
          w.done_at, w.note, w.by, w.claimed_at, w.claimed_by, w.auto_return, w.bounced_at, w.bounced_by,
          CASE WHEN a.id IS NULL THEN NULL ELSE (SELECT COALESCE(SUM(l.d), 0) FROM ledger l WHERE ${seen} AND l.kind = 'gift' AND l.d > 0) END AS gifts_in,
          CASE WHEN a.id IS NULL THEN NULL ELSE (SELECT COUNT(DISTINCT l.ref) FROM ledger l WHERE ${seen} AND l.kind = 'gift' AND l.d > 0) END AS gifts_from,
          CASE WHEN a.id IS NULL THEN NULL ELSE (SELECT COALESCE(SUM(l.d), 0) FROM ledger l WHERE ${seen} AND l.kind = 'prize') END AS won,
          CASE WHEN a.id IS NULL THEN NULL ELSE (SELECT COALESCE(SUM(o.amt), 0) FROM ledger l
            JOIN entries o ON o.tid = l.ref AND o.st = 'lost' JOIN accounts oa ON oa.id = o.pid
            WHERE ${seen} AND l.kind = 'prize' AND oa.bought_paise = 0)${cups ? ` + ${cups.free}` : ''} END AS won_free,
          CASE WHEN a.id IS NULL THEN NULL ELSE (SELECT json_object('pid', o.pid, 'name', MAX(o.name), 'n', COUNT(*))
            FROM (SELECT o.pid, o.name ${lost}${cups ? ` UNION ALL SELECT o.pid, o.name ${cups.lost}` : ''}) o
            GROUP BY o.pid ORDER BY COUNT(*) DESC, o.pid LIMIT 1) END AS loser,
          CASE WHEN a.id IS NULL THEN NULL ELSE (SELECT COALESCE(SUM(g.d), 0) FROM ledger g WHERE g.pid = w.pid AND g.at >= ${since}
            AND g.kind = 'gift' AND g.d > 0 AND (EXISTS (SELECT 1 ${lost} AND o.pid = g.ref)${cups ? ` OR EXISTS (SELECT 1 ${cups.lost} AND o.pid = g.ref)` : ''})) END AS gifts_losers,
          CASE WHEN a.id IS NULL THEN NULL ELSE (SELECT COUNT(*) FROM ledger l JOIN challenges c ON c.tid = l.ref AND c.started > 0
            WHERE ${seen} AND l.kind = 'prize' AND NOT EXISTS (SELECT 1 FROM entries o WHERE o.tid = l.ref AND o.st = 'lost'
              AND (o.vote IS NOT NULL OR o.cheat = 1 OR o.beat > c.started)))${cups ? ` + ${cups.alone}` : ''} END AS no_shows,
          CASE WHEN a.id IS NULL OR w.upi = '' THEN NULL ELSE (SELECT lower(f.upi) != lower(w.upi) FROM withdrawals f
            WHERE f.pid = w.pid AND f.created >= a.created AND f.upi != '' ORDER BY f.created, f.wid LIMIT 1) END AS new_upi,
          (SELECT json_object('until', b.until, 'reason', b.reason) FROM
            (SELECT until, reason FROM match_actions WHERE account = w.pid AND level > 0 AND lifted = 0
              UNION ALL SELECT until, reason FROM player_bans WHERE account = w.pid AND lifted = 0) b
            WHERE b.until = 0 OR b.until > ${nowS} ORDER BY b.until = 0 DESC, b.until DESC LIMIT 1) AS ban,
          (EXISTS (SELECT 1 FROM match_actions WHERE account = w.pid AND level > 0 AND lifted = 0)
            OR EXISTS (SELECT 1 FROM player_bans WHERE account = w.pid AND lifted = 0 AND reason = 'cheat')) AS ban_before
        FROM withdrawals w LEFT JOIN accounts a ON a.id = w.pid WHERE ${w.sql} ORDER BY w.created ${dir}, w.wid ${dir} LIMIT ${PAGE + 1}`)
      .bind(...w.params, cx.now - GIFTS_SEEN_D * DAY, Math.floor(cx.now / 1000)),
    db.prepare('SELECT state, COUNT(*) AS n, COALESCE(SUM(amount), 0) AS coins FROM withdrawals GROUP BY state'),
  ]);
  const counts = Object.fromEntries(STATES.map((k) => [k, { n: 0, coins: 0 }]));
  for (const r of c.results) if (counts[r.state]) counts[r.state] = { n: r.n, coins: r.coins };
  const rules = collusionRules(cx.env);
  const p = page(
    l.results.map((r) => ({ ...r, loser: r.loser ? JSON.parse(r.loser) : null })).map((x) => ({
      wid: x.wid, pid: x.pid, name: x.name ?? null, player: x.name === null ? 'deleted' : x.closed ? (x.blocked ? 'blocked' : 'moved') : 'open',
      upi: x.upi, amount: x.amount, state: x.state, created: x.created, done_at: x.done_at, note: x.note, by: x.by,
      bought_inr: x.bought_paise === null ? null : inrOf(x.bought_paise), ...courseOf(x),
      gifts_in: x.gifts_in, gifts_from: x.gifts_from, won: x.won, won_free: x.won_free,
      marks: marksOf(x, rules), loser: x.loser, gifts_losers: x.gifts_losers, no_shows: x.no_shows,
      ban: x.ban ? JSON.parse(x.ban) : null, ban_before: x.ban_before === 1,
    })),
    (x) => `${x.created}.${x.wid}`,
  );
  return ok({ ...p, counts });
}

// A request that was answered, in the panel's words (the 409 "state" of a CLAIM, of PAID or REJECT).
export const answeredText = (w) =>
  ({
    paid: `This request was answered already (PAID by ${w.by || 'someone'}).`,
    rejected: `This request was answered already (REJECTED by ${w.by || 'someone'}).`,
    returned: 'Not paid in time: its diamonds went back to the player by themselves. Do not pay it.',
    cancelled: 'The player cancelled this request: its diamonds went back to the player. Do not pay it.',
    bounced: `The bank returned this payment (BOUNCED by ${w.bounced_by || 'someone'}): its diamonds went back to the player, who may ask again.`,
  })[resultOf(w)];
// The 409 "state" of a request that ended (w: its row; more: words after the answer's own): how,
// by whom and when, so the page can show the request as it is now.
const ended = (w, more = '') =>
  new HttpError(409, 'state', {
    state: w.state, by: w.by, result: resultOf(w), done_at: w.done_at, bounced_at: w.bounced_at, bounced_by: w.bounced_by, msg: answeredText(w) + more,
  });
// ... told to an admin who presses PAID on it: he may have paid it already
const PAID_LATE = " If you paid it already, the player has the money and the diamonds: take the diamonds back with MINUS on the player's page.";

// The 409 "claimed" of a request another admin claimed (or this one, in another tab).
function claimedBy(w, me) {
  return new HttpError(409, 'claimed', {
    by: w.claimed_by,
    at: w.claimed_at,
    until: untilOf(w),
    msg:
      w.claimed_by === me
        ? `You are paying this request already (since ${istTime(w.claimed_at)}): pay it, then press PAID.`
        : `${w.claimed_by} is paying this request (since ${istTime(w.claimed_at)}): leave it to them.`,
  });
}

const CLAIMED_SQL = `SELECT state, by, done_at, upi, amount, created, claimed_at, claimed_by, auto_return, bounced_at, bounced_by
  FROM withdrawals WHERE wid = ?1`;
// (a request's return time before a claim: src/withdraw.js untilOf in SQL, w: the row)
const UNTIL_SQL = "CASE WHEN w.auto_return = 1 THEN max(w.created + ?6, CASE WHEN w.claimed_at > 0 THEN w.claimed_at + ?7 ELSE 0 END) ELSE 0 END";

// POST withdrawals/claim {wid, op} -> {again, state, claimed_at, claimed_by, until, upi, amount}:
// CLAIM, "I am paying this one now" (MONEY_AUTO W3), pressed BEFORE paying; its answer says where to
// pay (upi) and how much. From then on nothing but this admin's answer changes the request for
// CLAIM_WAIT: its player cannot cancel it (/v1/withdraw/cancel 409 "claimed"), the cron does not
// return it before `until` (no sooner than CLAIM_WAIT after the claim; a claim never brings the
// return closer), a DELETE of its account waits for the answer (users.js remove) and another admin
// can neither answer it nor claim it. So the owner never pays a request whose diamonds have gone
// back, and two admins never pay one request. PAID or REJECT then answers it as before. A claim
// CLAIM_WAIT old no longer holds: another admin may claim the request again or answer it. A guarded
// change (db.js): the audit row withdrawal_claimed (the player, the UPI ID, the amount, the return
// time before and after) is the gate, written only while the request still waits and nobody holds
// a claim on it: of a claim and the player's cancel, the cron's return or an answer at the same
// moment, only the first changes it; two admins: the first claims it. 409 "state" {state, by,
// result}: answered already (by an admin, returned by the cron, cancelled by its player: "Do not
// pay it"); 409 "claimed" {by, at, until}: claimed already (by another admin, or by this one in
// another tab); 404 "none".
export async function claim(cx) {
  const b = cx.body;
  if (typeof b.wid !== 'string' || !WID_RE.test(b.wid)) throw bad('wid', 'No such request.');
  const op = opOf(b);
  const tok = newTok();
  const db = cx.env.DB;
  // ?5 wid, ?6 WITHDRAW_WAIT, ?7 CLAIM_WAIT
  const P = [op, tok, cx.now, cx.session.user, b.wid, WITHDRAW_WAIT, CLAIM_WAIT];
  const res = await change(
    db,
    [
      stmt(db, `INSERT INTO admin_log (at, user, action, target, detail, reason, op, tok)
        SELECT ?3, ?4, 'withdrawal_claimed', w.wid, json_object('player', w.pid, 'name', a.name, 'upi', ${UPI_MASKED('w.upi')}, 'amount', w.amount,
            'until', json_object('before', ${UNTIL_SQL}, 'after', CASE WHEN w.auto_return = 1 THEN max(${UNTIL_SQL}, ?3 + ?7) ELSE 0 END)), '', ?1, ?2
        FROM withdrawals w LEFT JOIN accounts a ON a.id = w.pid
        WHERE w.wid = ?5 AND w.state = 'requested' AND (w.claimed_at = 0 OR w.claimed_at <= ?3 - ?7) AND ${NEW_OP}`, P),
      stmt(db, `UPDATE withdrawals SET claimed_at = ?3, claimed_by = ?4
        WHERE wid = ?5 AND state = 'requested' AND (claimed_at = 0 OR claimed_at <= ?3 - ?7) AND ${GATED}`, P),
    ],
    op, tok, 'withdrawal_claimed', b.wid,
  );
  const w = await db.prepare(CLAIMED_SQL).bind(b.wid).first();
  if (!w) throw new HttpError(404, 'none', { msg: 'No such request.' });
  if (res.state === 'no') {
    if (w.state !== 'requested') throw ended(w);
    throw claimedBy(w, cx.session.user);
  }
  const out = { again: res.state === 'again', state: w.state, claimed_at: w.claimed_at, claimed_by: w.claimed_by, until: untilOf(w) };
  // where to pay, for the admin who holds the claim
  return ok(w.state === 'requested' && w.claimed_by === cx.session.user ? { ...out, upi: w.upi, amount: w.amount } : out);
}

// POST withdrawals/answer {wid, action: paid | rejected, note, op} -> {again, state, back_to}
//   paid: note optional (0..120); rejected: the reason required (1..120). A rejected request's coins
//   go back to WINNING of the account the player's coins are in now (db.js HOME: the account
//   itself, or the account a recovery moved it to since the request); back_to: that account (null
//   for paid). Only the admin who holds a claim on the request answers it (a claim CLAIM_WAIT old no
//   longer holds), and PAID on a request with auto_return only from him: until it is claimed its
//   player can cancel it and the cron can return it. 409 "state" {state, by, result}: answered
//   already (another tap, another admin, returned by the cron, cancelled by its player: in words,
//   msg); 409 "claimed" {by, at, until}: another admin is paying it; 409 "claim": PAID on a request
//   with auto_return nobody claimed (CLAIM first, then pay, then PAID); 409 "gone": a rejection
//   with no account left to take the coins; 404 "none".
export async function answer(cx) {
  const b = cx.body;
  if (typeof b.wid !== 'string' || !WID_RE.test(b.wid)) throw bad('wid', 'No such request.');
  if (b.action !== 'paid' && b.action !== 'rejected') throw bad('action', 'PAID or REJECT.');
  const op = opOf(b);
  const note = b.action === 'paid' ? textOf(b.note ?? '', 'note', 0, 120) : textOf(b.note, 'reason', 1, 120);
  const action = b.action === 'paid' ? 'withdrawal_paid' : 'withdrawal_rejected';
  const tok = newTok();
  const db = cx.env.DB;
  // ?5 wid, ?6 the new state, ?7 note, ?8 CLAIM_WAIT
  const P = [op, tok, cx.now, cx.session.user, b.wid, b.action, note, CLAIM_WAIT];
  const BACK = "?6 = 'rejected'";
  const home = HOME('(SELECT pid FROM withdrawals WHERE wid = ?5)');
  const res = await change(
    db,
    [
      // the request as the gate below finds it (one batch, one transaction): why it was refused
      stmt(db, `SELECT w.state, w.by, w.done_at, w.created, w.claimed_at, w.claimed_by, w.auto_return, w.bounced_at, w.bounced_by, h.id AS home
        FROM withdrawals w LEFT JOIN accounts h ON h.id = ${home} WHERE w.wid = ?5`, P),
      stmt(db, `INSERT INTO admin_log (at, user, action, target, detail, reason, op, tok)
        SELECT ?3, ?4, CASE ?6 WHEN 'paid' THEN 'withdrawal_paid' ELSE 'withdrawal_rejected' END, w.wid,
            json_object('player', w.pid, 'name', a.name, 'upi', ${UPI_MASKED('w.upi')}, 'amount', w.amount,
              'state', json_object('before', w.state, 'after', ?6),
              'back_to', CASE WHEN ${BACK} THEN h.id END,
              'winning', CASE WHEN ${BACK} THEN json_object('before', h.win_coins, 'after', h.win_coins + w.amount) END), ?7, ?1, ?2
        FROM withdrawals w LEFT JOIN accounts a ON a.id = w.pid LEFT JOIN accounts h ON h.id = ${home}
        WHERE w.wid = ?5 AND w.state = 'requested' AND (?6 = 'paid' OR h.id IS NOT NULL)
          AND (w.claimed_at = 0 OR w.claimed_by = ?4 OR w.claimed_at <= ?3 - ?8)
          AND (?6 = 'rejected' OR w.auto_return = 0 OR (w.claimed_at > 0 AND w.claimed_by = ?4)) AND ${NEW_OP}`, P),
      stmt(db, `UPDATE withdrawals SET state = ?6, note = ?7, by = ?4, done_at = ?3 WHERE wid = ?5 AND state = 'requested' AND ${GATED}`, P),
      stmt(db, `UPDATE accounts SET coins = coins + (SELECT amount FROM withdrawals WHERE wid = ?5),
          win_coins = win_coins + (SELECT amount FROM withdrawals WHERE wid = ?5)
        WHERE id = ${home} AND ${BACK} AND ${GATED}`, P),
      stmt(db, `INSERT INTO ledger (pid, d, w, kind, ref, at, bal, note)
        SELECT h.id, w.amount, w.amount, 'withdraw_back', w.wid, ?3, h.coins, ?7 FROM withdrawals w JOIN accounts h ON h.id = ${home}
        WHERE w.wid = ?5 AND ${BACK} AND ${GATED}`, P),
      // the INBOX (src/notify.js): wd_paid as the request's change, wd_back as its ledger row, to
      // the account the player uses now; last, before change()'s own read
      ...noteRows(db, await settings(cx.env, cx.now), {
        kind: b.action === 'paid' ? 'wd_paid' : 'wd_back',
        from: `withdrawals w JOIN accounts h ON h.id = ${home}`,
        where: `w.wid = ?5 AND ${b.action === 'paid' ? "w.state = 'paid'" : BACK} AND ${GATED}`,
        params: P,
        pid: 'h.id',
        ref: 'w.wid',
        num: 'w.amount',
        at: cx.now,
        wait: ADMIN_WAIT_MS,
      }),
    ],
    op, tok, action, b.wid,
  );
  if (res.state === 'no') {
    // refused: said from what the gate found (a claim landing just after must not change the words)
    const w = res.r[0].results[0];
    if (!w) throw new HttpError(404, 'none', { msg: 'No such request.' });
    const me = cx.session.user;
    if (w.state !== 'requested') {
      const r = resultOf(w);
      throw ended(w, b.action === 'paid' && (r === 'returned' || r === 'cancelled') ? PAID_LATE : '');
    }
    if (w.claimed_at > 0 && w.claimed_by !== me && w.claimed_at > cx.now - CLAIM_WAIT) throw claimedBy(w, me);
    if (b.action === 'paid' && w.auto_return === 1 && !(w.claimed_at > 0 && w.claimed_by === me)) {
      throw new HttpError(409, 'claim', {
        until: untilOf(w),
        msg: `Press I AM PAYING THIS NOW before you pay this request, then pay it, then press PAID: until then its player can cancel it, and it comes back by itself at ${istTime(untilOf(w))}.`,
      });
    }
    throw new HttpError(409, 'gone', { msg: "The player's account is gone, so the diamonds cannot go back: mark it PAID if you paid it, or leave it." });
  }
  const now = await db
    .prepare("SELECT state, (SELECT json_extract(detail, '$.back_to') FROM admin_log WHERE op = ?2) AS back_to FROM withdrawals WHERE wid = ?1")
    .bind(b.wid, op)
    .first();
  if (!now) throw new HttpError(404, 'none', { msg: 'No such request.' });
  return ok({ again: res.state === 'again', state: now.state, back_to: now.back_to ?? null });
}

// POST withdrawals/bounced {wid, note?, op} -> {again, state, back_to}: BOUNCED (MONEY_AUTO W5), the
// bank returned the owner's payment of a PAID request (a closed UPI account, a name that does not
// match). Its diamonds go back to WINNING of the account the player's coins are in now (db.js
// HOME, as REJECT), with a withdraw_back row the player reads as "Withdrawal returned by the bank:
// diamonds returned"; the request becomes 'rejected' (what every game shows of diamonds that came
// back), its note BACK_NOTES.bounced, bounced_at and bounced_by saying what happened (result
// 'bounced'; by and done_at stay those of PAID). The player may then ask again. A guarded change:
// the audit row withdrawal_bounced (the player, the UPI ID, the amount, the PAID it undoes, where
// the diamonds went; reason: the note, 0..120, such as the bank's words) is the gate, written only
// while the request is 'paid' and that account is there: pressed twice, or by two admins, it
// changes the request once. 409 "state" {state, by, result}: not paid (a waiting one is answered
// with PAID or REJECT; one already rejected, returned, cancelled or bounced); 409 "gone": the
// player's account is gone (deleted: its coins were written off), so nothing can go back; 404
// "none".
export async function bounced(cx) {
  const b = cx.body;
  if (typeof b.wid !== 'string' || !WID_RE.test(b.wid)) throw bad('wid', 'No such request.');
  const op = opOf(b);
  const note = textOf(b.note ?? '', 'note', 0, 120);
  const tok = newTok();
  const db = cx.env.DB;
  // ?5 wid, ?6 the admin's note, ?7 the player's words
  const P = [op, tok, cx.now, cx.session.user, b.wid, note, BACK_NOTES.bounced];
  const home = HOME('(SELECT pid FROM withdrawals WHERE wid = ?5)');
  const res = await change(
    db,
    [
      // the request as the gate below finds it (one batch, one transaction): why it was refused
      stmt(db, `SELECT w.state, w.by, w.done_at, w.bounced_at, w.bounced_by, h.id AS home
        FROM withdrawals w LEFT JOIN accounts h ON h.id = ${home} WHERE w.wid = ?5`, P),
      stmt(db, `INSERT INTO admin_log (at, user, action, target, detail, reason, op, tok)
        SELECT ?3, ?4, 'withdrawal_bounced', w.wid,
            json_object('player', w.pid, 'name', a.name, 'upi', ${UPI_MASKED('w.upi')}, 'amount', w.amount,
              'paid', json_object('by', w.by, 'at', w.done_at, 'note', w.note),
              'state', json_object('before', w.state, 'after', 'rejected'),
              'back_to', h.id, 'winning', json_object('before', h.win_coins, 'after', h.win_coins + w.amount)), ?6, ?1, ?2
        FROM withdrawals w LEFT JOIN accounts a ON a.id = w.pid JOIN accounts h ON h.id = ${home}
        WHERE w.wid = ?5 AND w.state = 'paid' AND ${NEW_OP}`, P),
      stmt(db, `UPDATE withdrawals SET state = 'rejected', note = ?7, bounced_at = ?3, bounced_by = ?4
        WHERE wid = ?5 AND state = 'paid' AND ${GATED}`, P),
      stmt(db, `UPDATE accounts SET coins = coins + (SELECT amount FROM withdrawals WHERE wid = ?5),
          win_coins = win_coins + (SELECT amount FROM withdrawals WHERE wid = ?5)
        WHERE id = ${home} AND ${GATED}`, P),
      stmt(db, `INSERT INTO ledger (pid, d, w, kind, ref, at, bal, note)
        SELECT h.id, w.amount, w.amount, 'withdraw_back', w.wid, ?3, h.coins, ?7 FROM withdrawals w JOIN accounts h ON h.id = ${home}
        WHERE w.wid = ?5 AND ${GATED}`, P),
      // the INBOX: wd_bounced as the ledger row (last, before change()'s own read)
      ...noteRows(db, await settings(cx.env, cx.now), {
        kind: 'wd_bounced',
        from: `withdrawals w JOIN accounts h ON h.id = ${home}`,
        where: `w.wid = ?5 AND ${GATED}`,
        params: P,
        pid: 'h.id',
        ref: 'w.wid',
        num: 'w.amount',
        at: cx.now,
        wait: ADMIN_WAIT_MS,
      }),
    ],
    op, tok, 'withdrawal_bounced', b.wid,
  );
  if (res.state === 'no') {
    const w = res.r[0].results[0];
    if (!w) throw new HttpError(404, 'none', { msg: 'No such request.' });
    if (w.state === 'requested') {
      throw new HttpError(409, 'state', { state: w.state, by: w.by, result: '', msg: 'This request was not paid: answer it with PAID or REJECT.' });
    }
    if (w.state !== 'paid') throw ended(w);
    throw new HttpError(409, 'gone', { msg: "The player's account is gone (deleted, its coins written off), so the diamonds cannot go back." });
  }
  const now = await db
    .prepare("SELECT state, (SELECT json_extract(detail, '$.back_to') FROM admin_log WHERE op = ?2) AS back_to FROM withdrawals WHERE wid = ?1")
    .bind(b.wid, op)
    .first();
  return ok({ again: res.state === 'again', state: now.state, back_to: now.back_to ?? null });
}
