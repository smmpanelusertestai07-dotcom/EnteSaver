// Deciding a challenge (SERVER.txt, DECIDING A CHALLENGE) and the guarded batches that pay or
// refund it.
//
// The settle guard: a settle batch starts with the challenge's state change (started -> done,
// open|started -> refunded), which also sets a fresh random token (op) and holds only if nothing
// the decision rested on has changed. Every other statement of the batch (entries, balances,
// ledger rows) runs only where that token is set. D1 runs a batch as one transaction, one batch
// at a time, so of two settles of one challenge (two requests, or a request and the cron) only
// the first changes anything: a challenge pays or refunds once.
import { BEAT_GAP, CRON_BATCH, HOUSE_CUT, IP_KEEP_DAYS, NOSTART, NOSTART_DUE, REPORT_WAIT } from './config.js';
import { missingSql, readAccount } from './auth.js';
import { noteRows } from './notify.js';
import { settings } from './settings.js';
import { istDay, randomHex } from './util.js';

const CH_SQL = `SELECT tid, host, host_name, name, code, fee, size, total, public, pw, rules, created, invited,
  state, started, ended, deadline, pot, first_report, outcome, app FROM challenges WHERE tid = ?1`;

// The entry `e` (an entries row of a challenge) is seated in the online referee's room its challenge
// is bound to, and that room has not reported yet: his vote is the room's to give (src/match.js
// seat, applyResult; his phone's own report gets 409 "referee"), so the votes wait for it (byVotes).
// match_seats is migration 0013's, match_paid 0011's: every decision reads them.
const seatSql = (e) => `EXISTS (SELECT 1 FROM match_seats s JOIN match_paid p ON p.tid = s.tid
    WHERE s.tid = ${e}.tid AND s.account = ${e}.pid AND p.verdict IS NULL)`;

// (a player who joined and left more than once keeps one row: at most 2 x size entries are live)
const EN_SQL = `SELECT pid, name, amt, held, st, team, joined, beat, vote, voted, cheat, prize, ${seatSql('entries')} AS seat
  FROM entries WHERE tid = ?1 ORDER BY st = 'left', joined, pid LIMIT 64`;

export const snapStatements = (db, tid) => [db.prepare(CH_SQL).bind(tid), db.prepare(EN_SQL).bind(tid)];
export const toSnap = (cRes, eRes) => (cRes.results[0] ? { c: cRes.results[0], entries: eRes.results } : null);

export async function loadSnap(env, tid) {
  const [c, e] = await env.DB.batch(snapStatements(env.DB, tid));
  return toSnap(c, e);
}

// True when time alone may decide a challenge now (the sweep and the account reads look for it).
// started: when it started; missing: whether a roster player has not entered its match (no beat
// since START, no report: src/auth.js missingSql, ACCOUNT_SQL a_missing). Such a match is not due
// before NOSTART after START (decide), then due for NOSTART_DUE (the moment NOSTART decides), then
// as any match: when its first report is REPORT_WAIT old, or at the deadline (in between, only a
// beat or a report changes what decide() says, and their own calls settle). A call without them
// never finds a room due by NOSTART: the cron's query and the account reads pass them.
export function isDue(state, deadline, first, now, started = 0, missing = false) {
  if (state !== 'open' && state !== 'started') return false;
  if (now >= deadline) return true;
  if (state !== 'started') return false;
  if (started > 0 && missing) {
    if (now < started + NOSTART) return false;
    if (now < started + NOSTART + NOSTART_DUE) return true;
  }
  return first > 0 && now - first >= REPORT_WAIT;
}

const hasVote = (e) => e.vote !== null && e.vote !== undefined;

// A roster player who has not entered the match: no beat since START (START sets each one's beat to
// the START time; a seat wa-api gave him in the online referee's room sets it too, src/match.js seat)
// and no report. (MONEY_AUTO R8, R9; src/auth.js missingSql is this rule in SQL)
const isMissing = (c, e) => !hasVote(e) && e.beat <= c.started;

// How many roster players of a challenge have not entered its match (0 without a START time). A
// player only ever leaves that set (a beat or a report puts him in the match, nothing takes him out
// again), so the same count means the same players: the guards of the settle batches hold on it.
export const missingCount = (c, entries) => (c.started > 0 ? entries.filter((e) => e.st === 'in' && isMissing(c, e)).length : 0);

// The decision for a challenge at `now`: null (nothing to decide yet), {win: 0|1} (that team won)
// or {win: -1} (refund everybody); `why` names the rule.
//
// Every roster player should enter the match (a beat since START, or a report). While one has not,
// nothing decides the match before NOSTART after START (a report waits: a slow phone has that long
// to load it). From then on (MONEY_AUTO R8, and R9 as the owner decided it on 10 Dec 2026, his
// Option A):
// - when no roster player entered it, it is void, everybody refunded, the host fee too, why
//   'nostart' (the relay was down, every app closed, or START's answer never reached the host's
//   game: R8). This is the only refund that a player's absence brings.
// - else the votes of the players who entered decide, by the same rule as in a match every roster
//   player entered (THE VOTES below): a player who has not entered has no vote, is not waited for,
//   and his absence never voids the match. So in 1v1 the report of the one who entered decides
//   alone, whatever it says: when it is his win he is paid, and the one who never entered loses
//   his fee as a player who leaves a match does (R11); in a team room the players who entered
//   decide for both teams.
// Each settle decides on what it reads, so a beat or a report that comes before the decision is
// written puts that player in the match (the batch's guard: the same number of missing players,
// MISSING_N). A player who entered the match and left it is in it: the votes decide (R11).
export function decide(c, entries, now) {
  if (c.state === 'open') return now >= c.deadline ? { win: -1, why: 'timeout' } : null;
  if (c.state !== 'started') return null;
  const roster = entries.filter((e) => e.st === 'in');
  const entered = c.started > 0 ? roster.filter((e) => !isMissing(c, e)) : roster;
  if (entered.length < roster.length) {
    if (now < c.started + NOSTART) return null;
    if (entered.length === 0) return { win: -1, why: 'nostart' };
  }
  return byVotes(c, roster, entered, now);
}

// THE VOTES (SERVER.txt DECIDING A CHALLENGE), over the roster players in the match (`entered`; the
// whole `roster` counts for fewReported). present = the players who reported (a report with cheat
// set drops its vote: that player is not counted at all), plus the ones who did not report yet whose
// last beat is within BEAT_GAP of the first report, while that report is less than REPORT_WAIT old -
// or, past that, while they are still beating and at most half of the roster has reported (a match
// can still be on: one early report must not take the votes of players who are still playing) -
// and the ones seated in the online referee's room of the challenge while that room has not
// reported (e.seat: seatSql): their vote is the room's report, which their phones cannot send
// for them (409 "referee"), so another player's report never decides without it; the deadline
// still ends the wait ('unconfirmed' below), as for a room whose host never reports.
// A side with more votes than half of present wins (-1: "a draw / no result", refund, 'draw'). With
// no such side: refund once every present player reported ('split'; 'novotes' when no vote counts),
// or once the deadline passed (and the first report, if any, is REPORT_WAIT old) while a present
// player never reported ('unconfirmed': no result got the votes of most of the players in the
// match, and one of them never said his); else wait. Past the deadline with no report at all:
// refund, 'noreport'. (This is the rule as it was before MONEY_AUTO R8 and R9, whose deadline
// refund with a present player who never reported was called 'split' too: the same decision. A
// player who never entered, his last beat START's, was never present from NOSTART on there either.)
function byVotes(c, roster, entered, now) {
  const reports = entered.filter(hasVote);
  if (reports.length === 0) return now >= c.deadline ? { win: -1, why: 'noreport' } : null;
  const first = c.first_report > 0 ? c.first_report : Math.min(...reports.map((e) => e.voted));
  const fresh = now - first < REPORT_WAIT;
  const fewReported = 2 * reports.length <= roster.length;
  const present = [];
  for (const e of entered) {
    if (hasVote(e)) {
      if (!e.cheat) present.push(e);
    } else if (e.seat || (e.beat >= first - BEAT_GAP && (fresh || (fewReported && e.beat >= now - BEAT_GAP)))) {
      present.push(e);
    }
  }
  const votes = new Map([[0, 0], [1, 0], [-1, 0]]);
  for (const e of present) if (hasVote(e)) votes.set(e.vote, votes.get(e.vote) + 1);
  for (const [side, n] of votes) {
    if (2 * n > present.length) return side === -1 ? { win: -1, why: 'draw' } : { win: side, why: 'votes' };
  }
  if (present.every(hasVote)) return { win: -1, why: present.length > 0 ? 'split' : 'novotes' };
  if (now >= c.deadline && !fresh) return { win: -1, why: 'unconfirmed' };
  return null;
}

const GATE = 'EXISTS (SELECT 1 FROM challenges WHERE tid = ?1 AND op = ?2)';
export const LIVE = "('paid', 'in')";

// What a refund does once its gate went through: every entry of the challenge in one of the
// states `sts` gets its fee back (a ledger row each), then is marked refunded.
export function refundTail(db, tid, op, now, sts = LIVE, note = null) {
  return [
    db.prepare(`UPDATE accounts SET coins = coins + (SELECT e.amt * e.held FROM entries e WHERE e.tid = ?1 AND e.pid = accounts.id AND e.st IN ${sts}),
        win_coins = win_coins + (SELECT e.win_amt * e.held FROM entries e WHERE e.tid = ?1 AND e.pid = accounts.id AND e.st IN ${sts})
      WHERE id IN (SELECT pid FROM entries WHERE tid = ?1 AND st IN ${sts}) AND ${GATE}`).bind(tid, op),
    db.prepare(`INSERT INTO ledger (pid, d, w, kind, ref, at, bal)
      SELECT e.pid, e.amt, e.win_amt, 'refund', e.tid, ?3, a.coins FROM entries e JOIN accounts a ON a.id = e.pid
      WHERE e.tid = ?1 AND e.st IN ${sts} AND e.held = 1 AND ${GATE} ORDER BY e.pid`).bind(tid, op, now),
    // the INBOX (note: {cfg, kind, except}): as the ledger INSERT, while e.st is still the old one
    ...(note
      ? noteRows(db, note.cfg, {
          kind: note.kind,
          from: 'entries e JOIN accounts a ON a.id = e.pid',
          where: `e.tid = ?1 AND e.st IN ${sts} AND e.held = 1 AND ${GATE}${note.except ? ' AND e.pid <> ?4' : ''}`,
          params: note.except ? [tid, op, now, note.except] : [tid, op, now],
          pid: 'e.pid',
          ref: 'e.tid',
          num: 'e.amt',
          at: now,
        })
      : []),
    db.prepare(`UPDATE entries SET st = 'refunded' WHERE tid = ?1 AND st IN ${sts} AND ${GATE}`).bind(tid, op),
  ];
}

const coinsOf = (db, id) => db.prepare('SELECT coins, win_coins FROM accounts WHERE id = ?1').bind(id);

// The viewer's balances read at the end of a settle batch ({} when there is no viewer).
const viewed = (r, viewer) => {
  if (!viewer) return {};
  const a = r.at(-1).results[0];
  return { coins: a?.coins, win_coins: a?.win_coins };
};

// How many roster players of the challenge being changed have not entered its match (missingSql's
// rule, counted: missingCount in SQL). Every settle of a started room (decide: R8, R9) holds only
// while it is what the decision saw, as it holds only while the votes are: a beat or a report that
// came after the decision's read and put a missing player in the match makes the batch change
// nothing, and the next settle decides on what is there. (A seat's wait, byVotes, ends only with
// the room's report, which writes the vote of every seated player who had none: the votes' guard.
// A seat given after the read is the seated player's beat, as a beat: MISSING_N when he was
// missing.)
const MISSING_N = `(SELECT COUNT(*) FROM entries x WHERE x.tid = challenges.tid AND x.st = 'in' AND x.vote IS NULL
  AND x.beat <= challenges.started AND challenges.started > 0)`;

// Refunds everybody's fee, each part to the wallet it came from (entries.win_amt back to WINNING).
// o.from 'open': the host's cancel (o.host) or a timeout; 'started': a vote rule, guarded by the
// number of votes (o.votes) and of missing roster players (o.missing) the decision saw. o.viewer:
// also read that account's coins after. Returns {done, state, coins?, win_coins?} (done false: the
// guard did not hold, nothing was changed).
export async function refund(env, tid, now, why, o) {
  const db = env.DB;
  const op = randomHex(16);
  const outcome = JSON.stringify({ win_team: -1, prize_each: 0, winners: [], why });
  const set = "UPDATE challenges SET state = 'refunded', ended = ?3, outcome = ?4, op = ?2 WHERE tid = ?1";
  let gate;
  if (o.from === 'open' && o.host) {
    gate = db.prepare(`${set} AND state = 'open' AND host = ?5`).bind(tid, op, now, outcome, o.host);
  } else if (o.from === 'open') {
    gate = db.prepare(`${set} AND state = 'open' AND deadline <= ?3`).bind(tid, op, now, outcome);
  } else {
    gate = db
      .prepare(`${set} AND state = 'started' AND (SELECT COUNT(*) FROM entries WHERE tid = ?1 AND vote IS NOT NULL) = ?5
        AND ${MISSING_N} = ?6`)
      .bind(tid, op, now, outcome, o.votes, o.missing ?? 0);
  }
  // room_refund to every player whose fee comes back, but the host who cancelled his own room
  const note = { cfg: await settings(env, now), kind: 'room_refund', except: o.from === 'open' && o.host ? o.host : '' };
  const stmts = [gate, ...refundTail(db, tid, op, now, LIVE, note)];
  if (o.viewer) stmts.push(coinsOf(db, o.viewer));
  const r = await db.batch(stmts);
  return { done: r[0].meta.changes === 1, state: 'refunded', ...viewed(r, o.viewer) };
}

// Pays the pot to the roster players of team `win`: floor(pot / winners) each, the remainder to
// the winner with the lowest id, all of it into WINNING (win_coins). Guarded: still started, the
// same votes and missing roster players, the same winners, and the escrow of the roster still
// equal to the pot.
async function payout(env, snap, now, win, viewer) {
  const db = env.DB;
  const c = snap.c;
  const winners = snap.entries
    .filter((e) => e.st === 'in' && e.team === win)
    .map((e) => e.pid)
    .sort();
  const votes = snap.entries.filter(hasVote).length;
  const missing = missingCount(c, snap.entries);
  if (winners.length === 0) return refund(env, c.tid, now, 'nowinner', { from: 'started', votes, missing, viewer });
  const share = c.pot - Math.floor((c.pot * HOUSE_CUT) / 100);
  const each = Math.floor(share / winners.length);
  const rest = share - each * winners.length;
  const op = randomHex(16);
  const outcome = JSON.stringify({ win_team: win, prize_each: each, winners, why: 'votes' });
  const stmts = [
    db
      .prepare(`UPDATE challenges SET state = 'done', ended = ?3, outcome = ?4, op = ?2
        WHERE tid = ?1 AND state = 'started' AND pot = ?5
          AND (SELECT COUNT(*) FROM entries WHERE tid = ?1 AND vote IS NOT NULL) = ?6
          AND (SELECT COUNT(*) FROM entries WHERE tid = ?1 AND st = 'in' AND team = ?7) = ?8
          AND (SELECT COALESCE(SUM(amt), 0) FROM entries WHERE tid = ?1 AND st = 'in') = ?5
          AND ${MISSING_N} = ?9`)
      .bind(c.tid, op, now, outcome, c.pot, votes, win, winners.length, missing),
    db
      .prepare(`UPDATE entries SET st = 'won', prize = ?3 + (CASE WHEN pid = ?4 THEN ?5 ELSE 0 END)
        WHERE tid = ?1 AND st = 'in' AND team = ?6 AND ${GATE}`)
      .bind(c.tid, op, each, winners[0], rest, win),
    db
      .prepare(`UPDATE accounts SET coins = coins + (SELECT e.prize FROM entries e WHERE e.tid = ?1 AND e.pid = accounts.id),
          win_coins = win_coins + (SELECT e.prize FROM entries e WHERE e.tid = ?1 AND e.pid = accounts.id)
        WHERE id IN (SELECT pid FROM entries WHERE tid = ?1 AND st = 'won') AND ${GATE}`)
      .bind(c.tid, op),
    db
      .prepare(`INSERT INTO ledger (pid, d, w, kind, ref, at, bal)
        SELECT e.pid, e.prize, e.prize, 'prize', e.tid, ?3, a.coins FROM entries e JOIN accounts a ON a.id = e.pid
        WHERE e.tid = ?1 AND e.st = 'won' AND ${GATE} ORDER BY e.pid`)
      .bind(c.tid, op, now),
    db.prepare(`UPDATE entries SET st = 'lost' WHERE tid = ?1 AND st = 'in' AND ${GATE}`).bind(c.tid, op),
  ];
  // the INBOX: room_won as the prize rows, room_lost to the rest (before the viewer's read)
  const cfg = await settings(env, now);
  stmts.push(
    ...noteRows(db, cfg, { kind: 'room_won', from: 'entries e JOIN accounts a ON a.id = e.pid', where: `e.tid = ?1 AND e.st = 'won' AND ${GATE}`, params: [c.tid, op, now], pid: 'e.pid', ref: 'e.tid', num: 'e.prize', at: now }),
    ...noteRows(db, cfg, { kind: 'room_lost', from: 'entries e', where: `e.tid = ?1 AND e.st = 'lost' AND ${GATE}`, params: [c.tid, op], pid: 'e.pid', ref: 'e.tid', at: now }),
  );
  if (viewer) stmts.push(coinsOf(db, viewer));
  const r = await db.batch(stmts);
  return { done: r[0].meta.changes === 1, state: 'done', ...viewed(r, viewer) };
}

// Runs the rule on a snapshot and, when it decides, writes the decision. Returns {done: true,
// state, coins?} when this call settled it, {done: false, raced: true} when the guard did not
// hold (another settle came first, or a vote arrived meanwhile), {done: false} when there is
// nothing to decide yet.
export async function settleSnap(env, snap, now, viewer) {
  const d = decide(snap.c, snap.entries, now);
  if (!d) return { done: false };
  const votes = snap.entries.filter(hasVote).length;
  const missing = missingCount(snap.c, snap.entries);
  const from = snap.c.state;
  const r =
    d.win === -1
      ? await refund(env, snap.c.tid, now, d.why, { from, votes, missing, viewer })
      : await payout(env, snap, now, d.win, viewer);
  return r.done ? r : { done: false, raced: true };
}

export async function settleTid(env, tid, now) {
  const snap = await loadSnap(env, tid);
  return snap ? settleSnap(env, snap, now) : { done: false };
}

// When the caller's active challenge is due, settles it before going on (a timed-out challenge, or
// a match a roster player never entered, does not keep its players "busy" until the next sweep).
// Returns the account as it is now (acct: an ACCOUNT_SQL row).
export async function settleActive(env, acct, now) {
  if (!acct.active || !isDue(acct.a_state, acct.a_deadline, acct.a_first, now, acct.a_started, acct.a_missing)) return acct;
  const r = await settleTid(env, acct.active, now);
  return r.done || r.raced ? (await readAccount(env, acct.id)) || acct : acct;
}

// A roster player holds the started match `c` open at the cron's moment (?5 = now - BEAT_GAP): he
// is in it without a report and still beating (decide() waits for his vote, R11), or nobody has
// reported yet and he entered it (decide() waits for a report, or the deadline), or he is seated
// in the referee's room and it has not reported (decide() waits for the room's report: seatSql).
const heldOpenSql = (c) => `EXISTS (SELECT 1 FROM entries y WHERE y.tid = ${c}.tid AND y.st = 'in' AND y.vote IS NULL
    AND (y.beat >= ?5 OR (${c}.first_report = 0 AND y.beat > ${c}.started) OR ${seatSql('y')}))`;

// The cron (every 5 minutes): settles the due challenges (the ones only time decides first, a few
// per run: the free plan allows few D1 queries per invocation) and deletes per-IP counters of
// days before yesterday. Due (isDue in SQL): past the deadline; a match a roster player has not
// entered, from NOSTART after START for NOSTART_DUE; a first report REPORT_WAIT old in a match
// every roster player entered, or NOSTART after START (decide() has the last word: a beat that
// came meanwhile keeps it on). The batch takes first the rooms past their deadline, then those no
// roster player holds open (heldOpenSql), then the rest, each by deadline: a room a player holds
// open stays due, and is read every run, until its deadline, so without this order five of them
// would fill every run's batch and keep a room the cron can decide (a 1v1 whose one player who
// entered reported: paid at NOSTART, R9) waiting until its own deadline. (An order only: which
// rooms are due is isDue's rule, and decide() still has the last word on each.)
export const DUE_ROOMS_SQL = `SELECT tid FROM challenges c
  WHERE (c.state IN ('open', 'started') AND c.deadline <= ?1)
    OR (c.state = 'started' AND c.started <= ?4 AND c.started > ?4 - ${NOSTART_DUE} AND ${missingSql('c')})
    OR (c.state = 'started' AND c.first_report > 0 AND c.first_report <= ?2 AND (c.started <= ?4 OR NOT ${missingSql('c')}))
  ORDER BY c.deadline > ?1, ${heldOpenSql('c')}, c.deadline LIMIT ?3`;

// DUE_ROOMS_SQL's parameters at `now`, for a batch of `n`.
export const dueParams = (now, n = CRON_BATCH) => [now, now - REPORT_WAIT, n, now - NOSTART, now - BEAT_GAP];

export async function sweep(env, now) {
  const db = env.DB;
  const due = await db.prepare(DUE_ROOMS_SQL).bind(...dueParams(now)).all();
  let settled = 0;
  let failed = 0;
  for (const { tid } of due.results) {
    try {
      if ((await settleTid(env, tid, now)).done) settled++;
    } catch (e) {
      failed++;
      console.error('sweep: a settle failed:', e && e.message ? e.message : String(e));
    }
  }
  const pruned = await db.prepare('DELETE FROM ip_days WHERE day <= ?1').bind(istDay(now) - IP_KEEP_DAYS).run();
  return { due: due.results.length, settled, failed, pruned: pruned.meta.changes };
}
