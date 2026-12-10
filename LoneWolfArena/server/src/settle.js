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
import { istDay, randomHex } from './util.js';

const CH_SQL = `SELECT tid, host, host_name, name, code, fee, size, total, public, pw, rules, created, invited,
  state, started, ended, deadline, pot, first_report, outcome FROM challenges WHERE tid = ?1`;
// (a player who joined and left more than once keeps one row: at most 2 x size entries are live)
const EN_SQL = `SELECT pid, name, amt, held, st, team, joined, beat, vote, voted, cheat, prize FROM entries
  WHERE tid = ?1 ORDER BY st = 'left', joined, pid LIMIT 64`;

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
// the START time) and no report. (MONEY_AUTO R8, R9; src/auth.js missingSql is this rule in SQL)
const isMissing = (c, e) => !hasVote(e) && e.beat <= c.started;

// How many roster players of a challenge have not entered its match (0 without a START time). A
// player only ever leaves that set (a beat or a report puts him in the match, nothing takes him out
// again), so the same count means the same players: the guards of the settle batches hold on it.
export const missingCount = (c, entries) => (c.started > 0 ? entries.filter((e) => e.st === 'in' && isMissing(c, e)).length : 0);

const NONE = () => 0;

// The decision for a challenge at `now`: null (nothing to decide yet), {win: 0|1} (that team won)
// or {win: -1} (refund everybody); `why` names the rule.
//
// Every roster player should enter the match (a beat since START, or a report). While one has not,
// nothing decides the match before NOSTART after START (a report waits: a slow phone has that long
// to load it). From then on (MONEY_AUTO R8, R9):
// - when no roster player entered it, it is void, everybody refunded, why 'nostart' (the relay was
//   down, every app closed, or START's answer never reached the host's game: R8);
// - else the votes of those who entered decide, and each player who has not entered counts as a
//   vote for his own team against any other result (the other team's win, a draw), never for his
//   own team's win; a team none of whose players entered never wins. When that leaves no winner
//   (the votes rule refunds: every present player reported, or the deadline; or no report can make
//   a side win any more: canWin), the match is void, everybody refunded, why 'noshow' (a player's
//   app was in the background, or START never reached it: R9), or the votes' own why when they
//   refund without the missing ones too. So a player who keeps his beats and his report from the
//   server (or whose app failed) never gets more than a report for his own team would have got
//   him: in 1v1 the match is void (a report against the winner makes it 'split' anyway); in a team
//   room one silent player does not stop the others' votes, and his teammates who played can
//   still vote a draw (a refund, when the other team does not have the votes alone) if they lost
//   for it.
// Each settle decides on what it reads, so a beat or a report that comes before the decision is
// written puts that player in the match (the batch's guard: the same number of missing players,
// MISSING_N). A player who entered the match and left it is in it: the votes decide (R11).
export function decide(c, entries, now) {
  if (c.state === 'open') return now >= c.deadline ? { win: -1, why: 'timeout' } : null;
  if (c.state !== 'started') return null;
  const roster = entries.filter((e) => e.st === 'in');
  const missing = c.started > 0 ? roster.filter((e) => isMissing(c, e)) : [];
  if (missing.length === 0) return byVotes(c, roster, roster, now, NONE);
  if (now < c.started + NOSTART) return null;
  if (missing.length === roster.length) return { win: -1, why: 'nostart' };
  const played = roster.filter((e) => !isMissing(c, e));
  const against = (side) => (side !== -1 && !played.some((e) => e.team === side) ? Infinity : missing.filter((e) => e.team !== side).length);
  const d = byVotes(c, roster, played, now, against);
  if (d ? d.win !== -1 : canWin(played, against, 0) || canWin(played, against, 1)) return d;
  // a refund: why as the votes of those who played say it when they refund too ('split', 'draw',
  // 'novotes', 'noreport'), else 'noshow' (a missing player is why the winners are not paid)
  const plain = byVotes(c, roster, played, now, NONE);
  return plain && plain.win === -1 ? plain : { win: -1, why: 'noshow' };
}

// THE VOTES (SERVER.txt DECIDING A CHALLENGE), over the roster players in the match (`played`; the
// whole `roster` counts for fewReported). present = the players who reported (a report with cheat
// set drops its vote: that player is not counted at all), plus the ones who did not report yet whose
// last beat is within BEAT_GAP of the first report, while that report is less than REPORT_WAIT old -
// or, past that, while they are still beating and at most half of the roster has reported (a match
// can still be on: one early report must not take the votes of players who are still playing).
// A side whose votes are more than half of present plus against(side) wins (-1: a draw, refund);
// against(side): the votes no report brought that go against that side (R9's missing players;
// none in a match every roster player entered). With no such side: refund once every present
// player reported, or once the deadline passed (and the first report, if any, is REPORT_WAIT old);
// else wait. Past the deadline with no report at all: refund.
function byVotes(c, roster, played, now, against) {
  const reports = played.filter(hasVote);
  if (reports.length === 0) return now >= c.deadline ? { win: -1, why: 'noreport' } : null;
  const first = c.first_report > 0 ? c.first_report : Math.min(...reports.map((e) => e.voted));
  const fresh = now - first < REPORT_WAIT;
  const fewReported = 2 * reports.length <= roster.length;
  const present = [];
  for (const e of played) {
    if (hasVote(e)) {
      if (!e.cheat) present.push(e);
    } else if (e.beat >= first - BEAT_GAP && (fresh || (fewReported && e.beat >= now - BEAT_GAP))) {
      present.push(e);
    }
  }
  const votes = new Map([[0, 0], [1, 0], [-1, 0]]);
  for (const e of present) if (hasVote(e)) votes.set(e.vote, votes.get(e.vote) + 1);
  for (const [side, n] of votes) {
    if (2 * n > present.length + against(side)) return side === -1 ? { win: -1, why: 'draw' } : { win: side, why: 'votes' };
  }
  if (present.every(hasVote) || (now >= c.deadline && !fresh)) {
    return { win: -1, why: present.length > 0 ? 'split' : 'novotes' };
  }
  return null;
}

// Whether team `side` can still win (R9: a match with missing players): in the best case for it,
// every player in the match who has not reported yet reports `side` (one who does not report and
// stays present only adds to the count it must beat; one who drops out of present takes away less
// than his vote would have brought).
function canWin(played, against, side) {
  let n = 0;
  let voters = 0;
  let open = 0;
  for (const e of played) {
    if (!hasVote(e)) open++;
    else if (!e.cheat) {
      voters++;
      if (e.vote === side) n++;
    }
  }
  return 2 * (n + open) > voters + open + against(side);
}

const GATE = 'EXISTS (SELECT 1 FROM challenges WHERE tid = ?1 AND op = ?2)';
export const LIVE = "('paid', 'in')";

// What a refund does once its gate went through: every entry of the challenge in one of the
// states `sts` gets its fee back (a ledger row each), then is marked refunded.
export function refundTail(db, tid, op, now, sts = LIVE) {
  return [
    db.prepare(`UPDATE accounts SET coins = coins + (SELECT e.amt * e.held FROM entries e WHERE e.tid = ?1 AND e.pid = accounts.id AND e.st IN ${sts}),
        win_coins = win_coins + (SELECT e.win_amt * e.held FROM entries e WHERE e.tid = ?1 AND e.pid = accounts.id AND e.st IN ${sts})
      WHERE id IN (SELECT pid FROM entries WHERE tid = ?1 AND st IN ${sts}) AND ${GATE}`).bind(tid, op),
    db.prepare(`INSERT INTO ledger (pid, d, w, kind, ref, at, bal)
      SELECT e.pid, e.amt, e.win_amt, 'refund', e.tid, ?3, a.coins FROM entries e JOIN accounts a ON a.id = e.pid
      WHERE e.tid = ?1 AND e.st IN ${sts} AND e.held = 1 AND ${GATE} ORDER BY e.pid`).bind(tid, op, now),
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
// nothing, and the next settle decides on what is there.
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
  const stmts = [gate, ...refundTail(db, tid, op, now)];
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

// The cron (every 5 minutes): settles the due challenges (the ones only time decides first, a few
// per run: the free plan allows few D1 queries per invocation) and deletes per-IP counters of
// days before yesterday. Due (isDue in SQL): past the deadline; a match a roster player has not
// entered, from NOSTART after START for NOSTART_DUE; a first report REPORT_WAIT old in a match
// every roster player entered, or NOSTART after START (decide() has the last word: a beat that
// came meanwhile keeps it on).
export const DUE_ROOMS_SQL = `SELECT tid FROM challenges c
  WHERE (c.state IN ('open', 'started') AND c.deadline <= ?1)
    OR (c.state = 'started' AND c.started <= ?4 AND c.started > ?4 - ${NOSTART_DUE} AND ${missingSql('c')})
    OR (c.state = 'started' AND c.first_report > 0 AND c.first_report <= ?2 AND (c.started <= ?4 OR NOT ${missingSql('c')}))
  ORDER BY deadline > ?1, deadline LIMIT ?3`;

export async function sweep(env, now) {
  const db = env.DB;
  const due = await db.prepare(DUE_ROOMS_SQL).bind(now, now - REPORT_WAIT, CRON_BATCH, now - NOSTART).all();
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
