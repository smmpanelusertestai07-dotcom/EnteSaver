// Deciding a challenge (SERVER.txt, DECIDING A CHALLENGE) and the guarded batches that pay or
// refund it.
//
// The settle guard: a settle batch starts with the challenge's state change (started -> done,
// open|started -> refunded), which also sets a fresh random token (op) and holds only if nothing
// the decision rested on has changed. Every other statement of the batch (entries, balances,
// ledger rows) runs only where that token is set. D1 runs a batch as one transaction, one batch
// at a time, so of two settles of one challenge (two requests, or a request and the cron) only
// the first changes anything: a challenge pays or refunds once.
import { BEAT_GAP, CRON_BATCH, HOUSE_CUT, IP_KEEP_DAYS, NOSTART, NOSTART_DUE, QUIT_WAIT, REPORT_WAIT } from './config.js';
import { missingSql, readAccount } from './auth.js';
import { noteRows } from './notify.js';
import { settings } from './settings.js';
import { istDay, randomHex } from './util.js';

// The online referee's report on the room challenge ?1 is bound to: the side that won, -1 (no
// result), NULL (none yet, or no such room). match_paid is migration 0011's: every decision reads it.
const VERDICT = '(SELECT verdict FROM match_paid WHERE tid = ?1)';

const CH_SQL = `SELECT tid, host, host_name, name, code, fee, size, total, public, pw, rules, created, invited,
  state, started, ended, deadline, pot, first_report, outcome, app, ${VERDICT} AS verdict FROM challenges WHERE tid = ?1`;

// seat: this player took a seat in the referee's room (match_seats, migration 0013; src/match.js
// seat). Its report is his vote (applyResult there), his phone's own gets 409 "referee".
// (one row a player, at most 2 x size of them live. Those come first, so however many came and went
// before them, or were taken out, every player who is in the room is among the 64.)
const EN_SQL = `SELECT pid, name, amt, held, st, team, joined, beat, vote, voted, cheat, prize,
    EXISTS (SELECT 1 FROM match_seats s WHERE s.tid = entries.tid AND s.account = entries.pid) AS seat
  FROM entries WHERE tid = ?1 ORDER BY st = 'left', st = 'refunded', joined, pid LIMIT 64`;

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

// A room whose result the online referee alone gives: one of the Unity game (challenges.app). Its
// phones never report (POST /v1/t/<tid>/result: 409 "referee") and beat only from their seat on.
export const refereed = (c) => c.app === 'unity';
export const refereedSql = (c) => `${c}.app = 'unity'`; // (the same rule; c: the table challenges or its alias)

const reported = (c) => c.verdict !== null && c.verdict !== undefined;
// The referee's room holds his seat and has not reported yet: its report will be his vote.
const pending = (c, e) => !!e.seat && !reported(c);
// The referee's room has reported and gave him no vote (he came to it too late, or never), and his
// phone cannot give one: no vote of his can come any more.
const voteless = (c, e) => !hasVote(e) && reported(c) && (!!e.seat || refereed(c));

// The decision for a challenge at `now`: null (nothing to decide yet), {win: 0|1} (that team won)
// or {win: -1} (refund everybody); `why` names the rule.
//
// A result needs both sides (design/MONEY_AUTO.txt R8, R9). Every roster player should enter the
// match (a beat since START, or a report). While one has not, nothing decides it before NOSTART
// after START: a report waits (a slow phone has that long to load the match). From then on:
// - nobody entered it, or nobody of one side did: no match was played between the two sides. It is
//   void, everybody refunded, the host fee too, why 'nostart', whatever the side that came reports.
// - players of both sides entered it: the votes of the players who entered decide (THE VOTES
//   below). A player who has not entered has no vote, is not waited for, and does not make the
//   match void while another player of his side is in it.
// Each settle decides on what it reads, so a beat or a report that comes before the decision is
// written puts that player in the match (the batch's guard: the same number of missing players,
// MISSING_N). A player who entered the match and left it is in it (R11). One whose vote can never
// come any more (voteless) is not waited for: the referee's report decides a room at once.
export function decide(c, entries, now) {
  if (c.state === 'open') return now >= c.deadline ? { win: -1, why: 'timeout' } : null;
  if (c.state !== 'started') return null;
  const roster = entries.filter((e) => e.st === 'in' && !voteless(c, e));
  const entered = c.started > 0 ? roster.filter((e) => !isMissing(c, e)) : roster;
  if (entered.length < roster.length && now < c.started + NOSTART) return null;
  if ([0, 1].some((side) => !entered.some((e) => e.team === side))) return { win: -1, why: 'nostart' };
  return byVotes(c, entered, now);
}

// THE VOTES (SERVER.txt DECIDING A CHALLENGE), over the roster players in the match (`inMatch`).
// One who sits in the online referee's room that has not reported (pending) has no vote yet, whatever
// his phone said before he took his seat: that report will be it. Up to the deadline he counts as a
// player who is there without a report, so what the other votes do not decide waits for it.
// present = the players who reported (a report with cheat set drops its vote: that player is not
// counted at all), plus the ones who did not report yet and are still there: their last beat within
// BEAT_GAP of the first report and, once that report is REPORT_WAIT old, within BEAT_GAP of now
// (however many have reported: a player who is still playing is waited for). Then:
// - more than half of present say -1 ("a draw / no result"): refund, 'draw';
// - more than half of present say that one side won: it is paid, 'votes', when a present player of
//   the OTHER side says so too, or when nobody of the other side is there any more: none of them
//   present, and whoever of them has not reported beat last more than QUIT_WAIT ago (until then
//   wait: he can still come back and report). The votes of one side alone never pay it while a
//   player of the other side is there and does not say the same;
// - else, once every present player reported: refund, 'split' ('novotes' when no vote counts);
// - else, past the deadline (and the first report REPORT_WAIT old): refund, 'unconfirmed': a player
//   who is there never said his result. Past it with no report at all: refund, 'noreport'.
function byVotes(c, inMatch, now) {
  const entered = now < c.deadline ? inMatch.map((e) => (pending(c, e) ? { ...e, vote: null } : e)) : inMatch;
  const reports = entered.filter(hasVote);
  if (reports.length === 0) return now >= c.deadline ? { win: -1, why: 'noreport' } : null;
  const first = c.first_report > 0 ? c.first_report : Math.min(...reports.map((e) => e.voted));
  const fresh = now - first < REPORT_WAIT;
  const stillThere = (e) => pending(c, e) || (e.beat >= first - BEAT_GAP && (fresh || e.beat >= now - BEAT_GAP));
  const present = entered.filter((e) => (hasVote(e) ? !e.cheat : stillThere(e)));
  const most = (vote) => 2 * present.filter((e) => e.vote === vote).length > present.length;
  if (most(-1)) return { win: -1, why: 'draw' };
  const win = [0, 1].find(most);
  if (win !== undefined) {
    const other = present.filter((e) => e.team !== win);
    if (other.some((e) => e.vote === win)) return { win, why: 'votes' };
    if (other.length === 0) {
      const mayComeBack = entered.some((e) => e.team !== win && !hasVote(e) && e.beat >= now - QUIT_WAIT);
      return mayComeBack ? null : { win, why: 'votes' };
    }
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
// nothing, and the next settle decides on what is there. (A seat given after the read is the seated
// player's beat, as a beat: MISSING_N when he was missing. The referee's report may change votes
// and not their number: a settle also holds only while VERDICT is what the decision saw.)
const MISSING_N = `(SELECT COUNT(*) FROM entries x WHERE x.tid = challenges.tid AND x.st = 'in' AND x.vote IS NULL
  AND x.beat <= challenges.started AND challenges.started > 0)`;

// Refunds everybody's fee, each part to the wallet it came from (entries.win_amt back to WINNING).
// o.from 'open': the host's cancel (o.host) or a timeout; 'started': a vote rule, guarded by the
// number of votes (o.votes) and of missing roster players (o.missing) and the referee's report
// (o.verdict) the decision saw. o.viewer: also read that account's coins after. Returns {done,
// state, coins?, win_coins?} (done false: the guard did not hold, nothing was changed).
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
        AND ${MISSING_N} = ?6 AND ${VERDICT} IS ?7`)
      .bind(tid, op, now, outcome, o.votes, o.missing ?? 0, o.verdict ?? null);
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
// same votes, missing roster players and referee's report, the same winners, and the escrow of the
// roster still equal to the pot.
async function payout(env, snap, now, win, viewer) {
  const db = env.DB;
  const c = snap.c;
  const winners = snap.entries
    .filter((e) => e.st === 'in' && e.team === win)
    .map((e) => e.pid)
    .sort();
  const votes = snap.entries.filter(hasVote).length;
  const missing = missingCount(c, snap.entries);
  const verdict = c.verdict ?? null;
  if (winners.length === 0) return refund(env, c.tid, now, 'nowinner', { from: 'started', votes, missing, verdict, viewer });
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
          AND ${MISSING_N} = ?9 AND ${VERDICT} IS ?10`)
      .bind(c.tid, op, now, outcome, c.pot, votes, win, winners.length, missing, verdict),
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
      ? await refund(env, snap.c.tid, now, d.why, { from, votes, missing, verdict: snap.c.verdict, viewer })
      : await payout(env, snap, now, d.win, viewer);
  return r.done ? r : { done: false, raced: true };
}

export async function settleTid(env, tid, now) {
  const snap = await loadSnap(env, tid);
  return snap ? settleSnap(env, snap, now) : { done: false };
}

// When the caller's active challenge is due, settles it before going on (a timed-out challenge, or
// a match one side never entered, does not keep its players "busy" until the next sweep).
// Returns the account as it is now (acct: an ACCOUNT_SQL row).
export async function settleActive(env, acct, now) {
  if (!acct.active || !isDue(acct.a_state, acct.a_deadline, acct.a_first, now, acct.a_started, acct.a_missing)) return acct;
  const r = await settleTid(env, acct.active, now);
  return r.done || r.raced ? (await readAccount(env, acct.id)) || acct : acct;
}

// The started match `c` may be waiting for one of its players at the cron's moment (?5 = now -
// QUIT_WAIT), so that decide() has nothing to say yet: both sides came to it (else it is void from
// NOSTART on), and a player in it without a report beat within QUIT_WAIT (he is there, or can still
// come back: byVotes), or nobody has reported at all (the deadline ends that wait), or the online
// referee's room holds a seat and has not reported. (START's own beat puts nobody in the match.)
const heldOpenSql = (c) => {
  const player = `FROM entries y WHERE y.tid = ${c}.tid AND y.st = 'in'`;
  return `((SELECT COUNT(DISTINCT y.team) ${player} AND (y.vote IS NOT NULL OR y.beat > ${c}.started)) = 2
    AND (EXISTS (SELECT 1 ${player} AND y.vote IS NULL AND y.beat > ${c}.started AND (y.beat >= ?5 OR ${c}.first_report = 0))
      OR EXISTS (SELECT 1 FROM match_seats s JOIN match_paid p ON p.tid = s.tid WHERE s.tid = ${c}.tid AND p.verdict IS NULL)))`;
};

// The cron (every 5 minutes): settles the due challenges (the ones only time decides first, a few
// per run: the free plan allows few D1 queries per invocation) and deletes per-IP counters of
// days before yesterday. Due (isDue in SQL): past the deadline; a match a roster player has not
// entered, from NOSTART after START for NOSTART_DUE; a first report REPORT_WAIT old in a match
// every roster player entered, or NOSTART after START (decide() has the last word: a beat that
// came meanwhile keeps it on). The batch takes first the rooms past their deadline, then those that
// wait for no player (heldOpenSql), then the rest, each by deadline: a room a player holds open
// stays due, and is read every run, until its deadline, so without this order five of them would
// fill every run's batch and keep a room the cron can decide (a 1v1 one side never came to: void at
// NOSTART, R9) waiting until its own deadline. (An order only: which rooms are due is isDue's rule,
// and decide() still has the last word on each.)
export const DUE_ROOMS_SQL = `SELECT tid FROM challenges c
  WHERE (c.state IN ('open', 'started') AND c.deadline <= ?1)
    OR (c.state = 'started' AND c.started <= ?4 AND c.started > ?4 - ${NOSTART_DUE} AND ${missingSql('c')})
    OR (c.state = 'started' AND c.first_report > 0 AND c.first_report <= ?2 AND (c.started <= ?4 OR NOT ${missingSql('c')}))
  ORDER BY c.deadline > ?1, ${heldOpenSql('c')}, c.deadline LIMIT ?3`;

// DUE_ROOMS_SQL's parameters at `now`, for a batch of `n`.
export const dueParams = (now, n = CRON_BATCH) => [now, now - REPORT_WAIT, n, now - NOSTART, now - QUIT_WAIT];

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
