// Deciding a challenge (SERVER.txt, DECIDING A CHALLENGE) and the guarded batches that pay or
// refund it.
//
// The settle guard: a settle batch starts with the challenge's state change (started -> done,
// open|started -> refunded), which also sets a fresh random token (op) and holds only if nothing
// the decision rested on has changed. Every other statement of the batch (entries, balances,
// ledger rows) runs only where that token is set. D1 runs a batch as one transaction, one batch
// at a time, so of two settles of one challenge (two requests, or a request and the cron) only
// the first changes anything: a challenge pays or refunds once.
import { BEAT_GAP, CRON_BATCH, HOUSE_CUT, IP_KEEP_DAYS, REPORT_WAIT } from './config.js';
import { readAccount } from './auth.js';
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
export function isDue(state, deadline, first, now) {
  if (state !== 'open' && state !== 'started') return false;
  return now >= deadline || (state === 'started' && first > 0 && now - first >= REPORT_WAIT);
}

const hasVote = (e) => e.vote !== null && e.vote !== undefined;

// The decision for a challenge at `now`: null (nothing to decide yet), {win: 0|1} (that team won)
// or {win: -1} (refund everybody); `why` names the rule.
//
// present = the roster players who reported (a report with cheat set drops its vote: that player
// is not counted at all), plus the ones who did not report yet whose last beat is within BEAT_GAP
// of the first report, while that report is less than REPORT_WAIT old - or, past that, while
// they are still beating and at most half of the roster has reported (a match can still be on:
// one early report must not take the votes of players who are still playing).
// A side with more votes than half of present wins (-1: a draw, refund). With no such side:
// refund once every present player reported, or once the deadline passed (and the first report,
// if any, is REPORT_WAIT old); else wait. Past the deadline with no report at all: refund.
export function decide(c, entries, now) {
  if (c.state === 'open') return now >= c.deadline ? { win: -1, why: 'timeout' } : null;
  if (c.state !== 'started') return null;
  const roster = entries.filter((e) => e.st === 'in');
  const reports = roster.filter(hasVote);
  if (reports.length === 0) return now >= c.deadline ? { win: -1, why: 'noreport' } : null;
  const first = c.first_report > 0 ? c.first_report : Math.min(...reports.map((e) => e.voted));
  const fresh = now - first < REPORT_WAIT;
  const fewReported = 2 * reports.length <= roster.length;
  const present = [];
  for (const e of roster) {
    if (hasVote(e)) {
      if (!e.cheat) present.push(e);
    } else if (e.beat >= first - BEAT_GAP && (fresh || (fewReported && e.beat >= now - BEAT_GAP))) {
      present.push(e);
    }
  }
  const votes = new Map([[0, 0], [1, 0], [-1, 0]]);
  for (const e of present) if (hasVote(e)) votes.set(e.vote, votes.get(e.vote) + 1);
  for (const [side, n] of votes) {
    if (2 * n > present.length) return side === -1 ? { win: -1, why: 'draw' } : { win: side, why: 'votes' };
  }
  if (present.every(hasVote) || (now >= c.deadline && !fresh)) {
    return { win: -1, why: present.length > 0 ? 'split' : 'novotes' };
  }
  return null;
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

// Refunds everybody's fee, each part to the wallet it came from (entries.win_amt back to WINNING).
// o.from 'open': the host's cancel (o.host) or a timeout; 'started': a vote rule, guarded by the
// number of votes the decision saw (o.votes). o.viewer: also read that account's coins after.
// Returns {done, state, coins?, win_coins?} (done false: the guard did not hold, nothing was changed).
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
      .prepare(`${set} AND state = 'started' AND (SELECT COUNT(*) FROM entries WHERE tid = ?1 AND vote IS NOT NULL) = ?5`)
      .bind(tid, op, now, outcome, o.votes);
  }
  const stmts = [gate, ...refundTail(db, tid, op, now)];
  if (o.viewer) stmts.push(coinsOf(db, o.viewer));
  const r = await db.batch(stmts);
  return { done: r[0].meta.changes === 1, state: 'refunded', ...viewed(r, o.viewer) };
}

// Pays the pot to the roster players of team `win`: floor(pot / winners) each, the remainder to
// the winner with the lowest id, all of it into WINNING (win_coins). Guarded: still started, the
// same votes, the same winners, and the escrow of the roster still equal to the pot.
async function payout(env, snap, now, win, viewer) {
  const db = env.DB;
  const c = snap.c;
  const winners = snap.entries
    .filter((e) => e.st === 'in' && e.team === win)
    .map((e) => e.pid)
    .sort();
  const votes = snap.entries.filter(hasVote).length;
  if (winners.length === 0) return refund(env, c.tid, now, 'nowinner', { from: 'started', votes, viewer });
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
          AND (SELECT COALESCE(SUM(amt), 0) FROM entries WHERE tid = ?1 AND st = 'in') = ?5`)
      .bind(c.tid, op, now, outcome, c.pot, votes, win, winners.length),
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
  const from = snap.c.state;
  const r =
    d.win === -1
      ? await refund(env, snap.c.tid, now, d.why, { from, votes, viewer })
      : await payout(env, snap, now, d.win, viewer);
  return r.done ? r : { done: false, raced: true };
}

export async function settleTid(env, tid, now) {
  const snap = await loadSnap(env, tid);
  return snap ? settleSnap(env, snap, now) : { done: false };
}

// When the caller's active challenge is due, settles it before going on (a timed-out challenge
// does not keep its players "busy" until the next sweep). Returns the account as it is now.
export async function settleActive(env, acct, now) {
  if (!acct.active || !isDue(acct.a_state, acct.a_deadline, acct.a_first, now)) return acct;
  const r = await settleTid(env, acct.active, now);
  return r.done || r.raced ? (await readAccount(env, acct.id)) || acct : acct;
}

// The cron (every 5 minutes): settles the due challenges (the ones only time decides first, a few
// per run: the free plan allows few D1 queries per invocation) and deletes per-IP counters of
// days before yesterday.
export async function sweep(env, now) {
  const db = env.DB;
  const due = await db
    .prepare(`SELECT tid FROM challenges
      WHERE (state IN ('open', 'started') AND deadline <= ?1) OR (state = 'started' AND first_report > 0 AND first_report <= ?2)
      ORDER BY deadline > ?1, deadline LIMIT ?3`)
    .bind(now, now - REPORT_WAIT, CRON_BATCH)
    .all();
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
