// CUPS: tournaments that run by themselves, 1 against 1 or 4 against 4 (design/CUPS.txt; the tables: migrations 0026 to 0028; the prizes:
// prize.js). Off until the owner turns the runtime setting `cups` on; a cup with an entry besides needs `cups_paid`.
//
//   GET  /v1/cups                 the cups to come, the running ones and those of the last two days, as cards
//   GET  /v1/cup/<cid>            one cup: its players, its table or tree, HOW IT PAYS, my next match
//   POST /v1/cup/<cid>/join {integrity?, team?}   SIGN UP   (its entry is taken in one batch, or nothing is; a cup of teams: with
//                                 a new team, or with `team`: the code of one)
//   POST /v1/cup/<cid>/leave      LEAVE before the start (the entry comes back)
//   POST /v1/cup/<cid>/check      CHECK IN, 15 to 5 minutes before the start
//   POST /v1/cup/<cid>/ready      a league: "I wait for a match", asked again every few seconds
//   POST /v1/cup/<cid>/stop       .. and "I wait no more"
//   POST /v1/match/ticket {.., tid: <gid>}   the seat of a cup's match, through the door of a paid room (match.js ticket)
// Every answer of a cup is its whole page (viewOf), so the app has one thing to read.
//
// THE LIFE of a cup (cups.state): open (sign-up; from 15 minutes before the start also the check-in) > set (5 minutes
// before: who did not check in is out, the waiting list moved up) > run > done (every match over, the places known) >
// paid. off: called off, every entry given back.
//
// TEAMS (cups.team 4). The first of a team signs up and gets its code; three friends come with it, each with his own entry. Only a
// team of four has a place, and only one whose four have checked in keeps it. From then on the team is what a player is in a cup 1
// against 1 (unitsOf): it has the number of the draw, the row of the table, the box of the tree and the place; its prize is
// shared by its four in equal parts.
//
// THE STEPS. A cup moves by steps (nextStep: pure, it reads a snapshot and the clock) that pushCup carries out one by
// one until nothing is due. Whoever comes pushes it: a player's call, a match's report, the cron. A step is one D1 batch
// (one transaction). Its first statement is the gate: it holds only while cups.rev is the number the step was worked out
// from, raises it and stamps a fresh token (op); every other statement runs only where that token stands. Every other
// change of a cup's players or matches raises rev too. So of two pushes at once one changes something and the other
// nothing, a step done is never done again, and one that was cut off never happened at all.
//
// RESULTS come only from a match host's signed report as match.js stored it (match_results), of the room and from the
// host the match is bound to: a phone's word never counts, and a report that came while nobody pushed is not lost.
import { authenticate, present } from './auth.js';
import { MINUTE } from './config.js';
import { HttpError, ok, parseJson } from './http.js';
import { MODE } from '../match/src/core/codec.js';
import { modeOfSides } from '../match/src/core/matchmaker.js';
import { hostFor, integrityOf, matchesShut, refuseBanned, refuseIntegrity } from './match.js';
import { KINDS, noteRows, notesOn } from './notify.js';
import { ENTRIES, HOUSE_MAX, checkHouse, payTable, prizesOf } from './prize.js';
import { cfgOf, isFallback, settings } from './settings.js';
import { cleanText, randomHex, statement } from './util.js';

export const CUPS_PATH = '/v1/cups';
export const CUP_PATH = /^\/v1\/cup\/([0-9a-f]{16})(?:\/(join|leave|check|ready|stop))?$/;

export const CUP = Object.freeze({
  CHECK_MS: 15 * MINUTE,     // the check-in opens so long before the start
  CLOSE_MS: 5 * MINUTE,      // .. and closes so long before it; a free place can still be taken until the start
  LATE_MS: 3 * MINUTE,       // not at the door so long after the call: the match is lost
  HERE_MS: 15000,            // at the door: asked for the seat so short a time ago (a phone asks every 2 seconds)
  READY_MS: 20000,           // a league: waits for a match (a phone says so every few seconds)
  PLAY_MS: 25 * MINUTE,      // a match without a report so long after it began ended by the server's own fault
  AGAIN: 2,                  // .. and is played again so often; then the cup is called off, everything back (the match for
                             //    place 3 only ends without a winner: both have the place)
  GAMES: 4,                  // a league: the matches that count
  WIN: 30, ROUND: 1,         // points in tenths: a win 3, a round won .1
  WAITING: 32,               // on the waiting list at most
  TIMES: 5,                  // sign-ups of one player to one cup
  STEPS: 12,                 // steps of one push at most (the next one goes on)
  LIVE: 20,                  // cups the cron pushes in one run
  SHOWN_MS: 48 * 60 * MINUTE,   // a cup that is over stays on the list so long
});
// The same numbers for the game's own words (minutes, and matches): it writes no rule of its own.
const RULES = Object.freeze({ check: CUP.CHECK_MS / MINUTE, close: CUP.CLOSE_MS / MINUTE, late: CUP.LATE_MS / MINUTE, games: CUP.GAMES });
/** What the winner of a cup gets besides coins ('': for honour). A new one stands here once the game shows it. */
export const AWARDS = Object.freeze(['']);
/** How many may play on one side. */
export const TEAMS = Object.freeze([1, 4]);
const KNOCKOUT = 'knockout';
const LEAGUE = 'league';
const VOID = 2;                                   // a report's reason: the room ended without a match
const CODE_RE = /^[0-9]{6}$/;                     // a team's code, as a room's
const LIVE = ['call', 'play'];

// ------------------------------------------------------------ the snapshot

const BANNED = `(EXISTS (SELECT 1 FROM match_actions m WHERE m.account = p.pid AND m.level > 0 AND m.lifted = 0 AND (m.until = 0 OR m.until > ?2))
  OR EXISTS (SELECT 1 FROM player_bans b WHERE b.account = p.pid AND b.lifted = 0 AND (b.until = 0 OR b.until > ?2))
  OR EXISTS (SELECT 1 FROM accounts x WHERE x.id = p.pid AND x.blocked = 1))`;

// Whether more would be paid as prizes than the cup ?1 holds (or to somebody whose entry it does not hold): then nobody is.
const UNEVEN = 'EXISTS (SELECT 1 FROM cup_players WHERE cid = ?1 GROUP BY cid HAVING SUM(prize) > SUM(amt * held) OR SUM(prize * (1 - held)) > 0)';

/**
 * Whether the places of a cup can be paid as they stand, as SQL. cid and secs (the time in seconds): how the statement around it has
 * them. Somebody won, no prize is held, nobody who is banned or was taken out has a place (nextStep: the others move up first), and
 * the book is even.
 */
export const payable = (cid, secs) => `EXISTS (SELECT 1 FROM cup_players p WHERE p.cid = ${cid} AND p.st = 'in' AND p.prize > 0)
    AND NOT EXISTS (SELECT 1 FROM cup_players p WHERE p.cid = ${cid} AND ((p.st = 'in' AND (p.hold = 1 OR ${BANNED.replaceAll('?2', secs)})) OR (p.st = 'out' AND p.place > 0)))
    AND NOT ${UNEVEN.replace('?1', cid)}`;

/**
 * A cup as it is now: {c, players, games, reports: Map(gid -> the host's row)}. A game's `busy`: 1 while it is called and one of
 * its players is still in a match of another cup. null: no such cup.
 */
export async function loadCup(env, cid, now) {
  const db = env.DB;
  const [c, p, g, r] = await db.batch([
    db.prepare('SELECT * FROM cups WHERE cid = ?1').bind(cid),
    db.prepare(`SELECT p.*, ${BANNED} AS banned FROM cup_players p WHERE p.cid = ?1 ORDER BY p.joined, p.pid`).bind(cid, Math.floor(now / 1000)),
    db.prepare(`SELECT g.*, g.state = 'call' AND EXISTS (SELECT 1 FROM cup_players p JOIN cup_players q ON q.pid = p.pid AND q.cid <> p.cid AND q.st = 'in'
        JOIN cup_games o ON o.cid = q.cid AND o.state = 'play' AND ${unitOf('q')} IN (o.a, o.b)
        WHERE p.cid = g.cid AND p.st = 'in' AND ${unitOf('p')} IN (g.a, g.b)) AS busy
      FROM cup_games g WHERE g.cid = ?1 ORDER BY g.round, g.spot, g.again`).bind(cid),
    db.prepare(`SELECT g.gid, m.row FROM cup_games g JOIN match_results m ON m.room = g.room AND m.host = g.host
      WHERE g.cid = ?1 AND g.state = 'play'`).bind(cid),
  ]);
  if (!c.results[0]) return null;
  return { c: c.results[0], players: p.results, games: g.results, reports: new Map(r.results.map((x) => [x.gid, x.row])) };
}

// ------------------------------------------------------------ the rules (pure)

const isIn = (p) => p.st === 'in';
const headsOf = (c) => (c.team > 1 ? c.team : 1);      // (how many play on one side)
const unitOf = (p) => `CASE ${p}.side WHEN '' THEN ${p}.pid ELSE ${p}.side END`;
const UNIT = "CASE side WHEN '' THEN pid ELSE side END";
const live = (g) => LIVE.includes(g.state);
const other = (g, pid) => (g.a === pid ? g.b : g.a);
const count = (v) => (Number.isInteger(v) && v > 0 ? Math.min(v, 99) : 0);

/**
 * WHO PLAYS in a cup: a player, or in a cup of teams a team, by its code. The rules below and cup_games.a, b know them by this id:
 * [{pid, name: the first one's, st, seed, ready, members: [his rows]}]. A team is out or waits as soon as one of its members does.
 */
export function unitsOf(c, players) {
  if (headsOf(c) === 1) return players.map((p) => ({ ...p, members: [p] }));
  const sides = new Map();
  for (const p of players) if (p.side) sides.set(p.side, [...(sides.get(p.side) ?? []), p]);
  return [...sides].map(([pid, members]) => ({
    pid, name: members[0].name, st: ['out', 'wait'].find((st) => members.some((p) => p.st === st)) ?? 'in', seed: members[0].seed,
    ready: Math.max(...members.map((p) => p.ready)), members,
  }));
}

/**
 * What a host's row says of the match g: {state: 'done', win, ra, rb, oa, ob, why} or {state: 'void', why: 'broken'}
 * (the server's own fault: it is played again) or 'empty' (its lobby ran to its end and nobody ever came in: played again
 * too, nextStep). A VOID with only one side in the room: the other one never came, its match is lost. A draw goes to who made more outs, then more damage; two sides that did nothing: nobody won. sides: who plays
 * for a and for b.
 */
export function readReport(g, text, sides = [[g.a], [g.b]]) {
  let row = null;
  try {
    row = JSON.parse(text);
  } catch {
    row = null;
  }
  const seats = Array.isArray(row?.players) ? row.players : [];
  const both = sides.map((pids) => seats.filter((x) => pids.includes(x.account)));
  if (both.some((side) => !side.length)) return { state: 'void', why: 'broken' };
  if (row.reason === VOID) {
    // who waited in the lobby to its end has the match (stayed; a room from before says only who ever came in)
    const [sa, sb] = both.map((side) => side.some((x) => (x.stayed ?? x.joined) === true));
    if (sa === sb) return { state: 'void', why: row.empty === true ? 'empty' : 'broken' };
    return { state: 'done', win: sa ? 0 : 1, ra: 0, rb: 0, oa: 0, ob: 0, why: 'late' };
  }
  const [oa, ob] = both.map((side) => count(side.reduce((n, x) => n + count(x.kills), 0)));
  const s = Array.isArray(row.scores) && row.scores.length === 2 ? row.scores.map(count) : [oa, ob];
  let win = row.winner;
  if (win !== 0 && win !== 1) {
    const [da, db] = both.map((side) => side.reduce((n, x) => n + (x.damage | 0), 0));
    const d = oa - ob || da - db;
    win = d > 0 ? 0 : d < 0 ? 1 : -1;
  }
  return { state: 'done', win, ra: s[0], rb: s[1], oa, ob, why: win < 0 ? 'nobody' : 'played' };
}

// The places of a knock-out's first round: number i meets number size + 1 - i, and 1 and 2 meet in the final only.
export function drawOf(size) {
  let out = [1];
  for (let n = 2; n <= size; n *= 2) out = out.flatMap((s) => [s, n + 1 - s]);
  return out;
}

export const sizeOf = (n) => 2 ** Math.ceil(Math.log2(Math.max(2, n)));

/**
 * The tree of a knock-out: {rounds: [[{round, spot, a, b, game, win, lose}]], third}. a and b: a player's id, null
 * (nobody comes from there), undefined (not known yet); win and lose the same. A player who was taken out or has nobody
 * against him does not play: the other one goes on.
 */
export function treeOf(players, games) {
  const seeded = players.filter((p) => p.seed > 0);
  const size = sizeOf(seeded.length);
  const bySeed = new Map(seeded.map((p) => [p.seed, p.pid]));
  const out = new Set(seeded.filter((p) => !isIn(p)).map((p) => p.pid));
  const last = new Map();
  for (const g of games) last.set(`${g.round}.${g.spot}`, g);   // (in the order of `again`: the last one counts)
  const node = (round, spot, a, b) => {
    const n = { round, spot, a, b, game: last.get(`${round}.${spot}`) ?? null, win: undefined, lose: undefined };
    if (a === undefined || b === undefined) return n;
    const g = n.game;
    if (g && g.state === 'done') {
      n.win = g.win === 0 ? a : g.win === 1 ? b : null;
      n.lose = g.win === 0 ? b : g.win === 1 ? a : null;
      n.both = g.win === -1;
    } else if (a === null || b === null) {
      n.win = a ?? b;
      n.lose = null;
    } else if (out.has(a) || out.has(b)) {
      n.win = out.has(a) ? (out.has(b) ? null : b) : a;
      n.lose = out.has(a) ? a : b;
    } else if (round > 1 && spot === 0 && g && g.state === 'void' && g.again >= CUP.AGAIN) {
      [n.win, n.lose, n.both] = [null, null, true];       // (the match for place 3 broke too often: both have it)
    }
    return n;
  };
  const draw = drawOf(size).map((s) => bySeed.get(s) ?? null);
  const rounds = [Array.from({ length: size / 2 }, (_, i) => node(1, i + 1, draw[2 * i], draw[2 * i + 1]))];
  while (rounds.at(-1).length > 1) {
    const up = rounds.at(-1);
    rounds.push(Array.from({ length: up.length / 2 }, (_, i) => node(rounds.length + 1, i + 1, up[2 * i].win, up[2 * i + 1].win)));
  }
  const semi = rounds.length > 1 ? rounds.at(-2) : null;
  return { size, rounds, third: semi ? node(rounds.length, 0, semi[0].lose, semi[1].lose) : null };
}

/** The table of a league, best first: [{pid, name, st, games, wins, rounds, outs, pts, place}] (place 0: taken out). */
export function tableOf(players, games) {
  const rows = new Map(players.filter((p) => isIn(p) || (p.st === 'out' && p.seed > 0)).map((p) => [p.pid, {
    pid: p.pid, name: p.name, st: p.st, games: 0, wins: 0, rounds: 0, outs: 0, pts: 0, place: 0,
  }]));
  const beat = new Set();
  for (const g of games) {
    if (g.state !== 'done') continue;
    for (const [pid, won, rounds, outs] of [[g.a, g.win === 0, g.ra, g.oa], [g.b, g.win === 1, g.rb, g.ob]]) {
      const r = rows.get(pid);
      if (!r) continue;
      r.games++;
      r.wins += won ? 1 : 0;
      r.rounds += rounds;
      r.outs += outs;
      r.pts += (won ? CUP.WIN : 0) + CUP.ROUND * rounds;
      if (won) beat.add(`${pid}>${other(g, pid)}`);
    }
  }
  // ties: points, wins, outs, the direct match of two; else the place is shared
  const by = (x, y) => y.pts - x.pts || y.wins - x.wins || y.outs - x.outs;
  const list = [...rows.values()].filter((r) => r.st === 'in').sort((x, y) => by(x, y) || (x.pid < y.pid ? -1 : 1));
  for (let i = 0; i < list.length; ) {
    let n = i + 1;
    while (n < list.length && by(list[i], list[n]) === 0) n++;
    if (n - i === 2 && beat.has(`${list[i + 1].pid}>${list[i].pid}`)) [list[i], list[i + 1]] = [list[i + 1], list[i]];
    const direct = n - i === 2 && beat.has(`${list[i].pid}>${list[i + 1].pid}`);
    for (let k = i; k < n; k++) list[k].place = direct ? k + 1 : i + 1;
    i = n;
  }
  return [...list, ...[...rows.values()].filter((r) => r.st !== 'in')];
}

/** The places of a knock-out that is over, best first: [{pid, place}] (place 0: taken out). */
export function placesOf(players, tree) {
  const groups = [];
  const final = tree.rounds.at(-1)[0];
  groups.push(final.both ? [final.a, final.b] : [final.win], final.both ? [] : [final.lose]);
  if (tree.third) groups.push(tree.third.both ? [tree.third.a, tree.third.b] : [tree.third.win], tree.third.both ? [] : [tree.third.lose]);
  for (let r = tree.rounds.length - 2; r >= 0; r--) groups.push(tree.rounds[r].flatMap((n) => (n.both ? [n.a, n.b] : [n.lose])));
  const st = new Map(players.map((p) => [p.pid, p.st]));
  const seen = new Set();
  const out = [];
  let place = 1;
  for (const g of groups) {
    const here = g.filter((pid) => pid && !seen.has(pid) && st.get(pid) === 'in');
    for (const pid of here) {
      seen.add(pid);
      out.push({ pid, place });
    }
    place += here.length;
  }
  for (const p of players) if (p.seed > 0 && !seen.has(p.pid)) out.push({ pid: p.pid, place: 0 });
  return out;
}

const pairOf = (a, b) => (a < b ? `${a}.${b}` : `${b}.${a}`);

/** A league: who has met whom, and how many of his matches each has had (a match that broke counts for nobody). */
function metOf(games) {
  const met = new Set();
  const had = new Map();
  for (const g of games) {
    if (g.state === 'void') continue;
    met.add(pairOf(g.a, g.b));
    for (const pid of [g.a, g.b]) had.set(pid, (had.get(pid) ?? 0) + 1);
  }
  return { met, had };
}

/** The pairs a league makes now among the players who wait: who waits longest first, with the nearest in points he has not met. */
export function pairsOf(players, games, now) {
  const { met, had } = metOf(games);
  const busy = new Set(games.filter(live).flatMap((g) => [g.a, g.b]));
  const pts = new Map(tableOf(players, games).map((r) => [r.pid, r.pts]));
  const last = new Map();
  for (const g of games) for (const pid of [g.a, g.b]) last.set(pid, Math.max(last.get(pid) ?? 0, g.ended));
  const wait = players
    .filter((p) => isIn(p) && p.ready > now - CUP.READY_MS && !busy.has(p.pid) && (had.get(p.pid) ?? 0) < CUP.GAMES)
    .sort((x, y) => (last.get(x.pid) ?? 0) - (last.get(y.pid) ?? 0) || x.seed - y.seed);
  const pairs = [];
  while (wait.length > 1) {
    const a = wait.shift();
    let best = -1;
    wait.forEach((b, i) => {
      if (met.has(pairOf(a.pid, b.pid))) return;
      const far = (x) => Math.abs(pts.get(a.pid) - pts.get(x.pid));
      if (best < 0 || far(b) < far(wait[best])) best = i;
    });
    if (best >= 0) pairs.push([a.pid, wait.splice(best, 1)[0].pid]);
  }
  return pairs;
}

/** A league: whether two players are left who have not met and have a match to come. */
function pairLeft(players, games) {
  const { met, had } = metOf(games);
  const free = players.filter((p) => isIn(p) && (had.get(p.pid) ?? 0) < CUP.GAMES);
  return free.some((x, i) => free.slice(i + 1).some((y) => !met.has(pairOf(x.pid, y.pid))));
}

/**
 * The next step of a cup at `now`, or null (nothing is due). shut: no match can begin now (match.js matchesShut): nobody
 * is late then, the clock of the called matches stands. draw: n -> a whole number below n (the draw of a knock-out).
 */
export function nextStep(s, now, { shut = false, draw = drawNumber, tell = false } = {}) {
  const { c, players, games } = s;
  const units = unitsOf(c, players);
  const here = units.filter(isIn);
  const banned = players.filter((p) => isIn(p) && p.banned).map((p) => p.pid);
  if (['open', 'set', 'run', 'done'].includes(c.state) && banned.length) return { do: 'out', pids: banned, back: c.state === 'open' || c.state === 'set' };
  if (c.state === 'done') {
    if (!here.length) return { do: 'off', why: 'nobody' };
    // (a player taken out while the prizes wait: the others move up)
    if (players.some((p) => p.st === 'out' && p.place > 0)) return { do: 'finish', ranks: ranksOf(c, units, games) };
    // (a cup with an entry is paid after a person looked at it and said yes: payPrizes; a free one has nothing to pay)
    return players.some((p) => isIn(p) && p.hold === 1) || (c.entry > 0 && !c.yes) ? null : { do: 'pay' };
  }
  if (c.state === 'open') {
    if (now < c.start - CUP.CLOSE_MS) {
      // (tell: the cron, with the INBOX on. Once a cup, when its check-in opens)
      return tell && !c.told && now >= c.start - CUP.CHECK_MS && players.some((p) => (isIn(p) || p.st === 'wait') && !p.checked) ? { do: 'tell' } : null;
    }
    // (a team that has not its four, all of them checked in, is no team: also who did check in goes, with his entry)
    const whole = (u) => u.members.length === headsOf(c) && u.members.every((p) => p.checked);
    const gone = units.filter((u) => (isIn(u) || u.st === 'wait') && !whole(u)).flatMap((u) => u.members);
    const [late, team] = [gone.filter((p) => !p.checked), gone.filter((p) => p.checked)].map((list) => list.map((p) => p.pid));
    const queue = units.filter((u) => u.st === 'wait' && whole(u)).sort((x, y) => x.members.at(-1).joined - y.members.at(-1).joined);
    const free = Math.max(0, c.most - here.filter(whole).length);
    const [up, full] = [queue.slice(0, free), queue.slice(free)].map((list) => list.flatMap((u) => u.members.map((p) => p.pid)));
    return { do: 'close', late, up, full, ...(headsOf(c) > 1 ? { team } : {}) };
  }
  if (c.state === 'set') {
    if (now < c.start) return null;
    if (here.length < c.least) return { do: 'off', why: 'few' };
    const seeds = here.map((p) => p.pid);
    for (let i = seeds.length - 1; i > 0; i--) {
      const k = draw(i + 1);
      [seeds[i], seeds[k]] = [seeds[k], seeds[i]];
    }
    return { do: 'start', seeds };
  }
  if (c.state !== 'run') return null;

  // the matches that ended: a report, a player taken out, nobody or only one at the door in time, no report at all
  const out = new Set(units.filter((p) => p.st === 'out').map((p) => p.pid));
  const pids = new Map(units.map((u) => [u.pid, u.members.map((p) => p.pid)]));
  const over = [];
  for (const g of games.filter(live)) {
    const report = s.reports.get(g.gid);
    const lost = { state: 'done', ra: 0, rb: 0, oa: 0, ob: 0 };
    if (report !== undefined) over.push({ gid: g.gid, ...readReport(g, report, [g.a, g.b].map((x) => pids.get(x) ?? [])) });
    else if (out.has(g.a) || out.has(g.b)) over.push({ gid: g.gid, ...lost, win: out.has(g.a) ? (out.has(g.b) ? -1 : 1) : 0, why: 'out' });
    else if (g.state === 'call' && !shut && !g.busy && now >= g.at + CUP.LATE_MS) {
      const came = (at) => at >= g.at + CUP.LATE_MS - CUP.HERE_MS;
      const [a, b] = [came(g.here_a), came(g.here_b)];
      if (!a || !b) over.push({ gid: g.gid, ...lost, win: a ? 0 : b ? 1 : -1, why: a || b ? 'late' : 'nobody' });
      // (both were at the door and no room came: our own fault)
      else if (now >= g.at + CUP.LATE_MS + CUP.HERE_MS) over.push({ gid: g.gid, ...lost, state: 'void', win: null, why: 'broken' });
    } else if (g.state === 'play' && now >= g.bound + CUP.PLAY_MS) over.push({ gid: g.gid, ...lost, state: 'void', win: null, why: 'broken' });
  }
  if (over.length) return { do: 'over', games: over };
  // nobody is left to play for it, or the cup does not hold what it took: everything back
  const began = players.filter((p) => p.seed > 0);
  if (!here.length) return { do: 'off', why: 'nobody' };
  if (began.reduce((n, p) => n + p.amt * p.held, 0) !== c.entry * began.length) return { do: 'off', why: 'broken' };
  // (.. nor of a match one of whose two players is still in a match of another cup: his time for this one begins after it)
  const held = games.filter((g) => g.state === 'call' && now - g.at > MINUTE && (shut || g.busy));
  if (held.length) return { do: 'wait', games: held };

  // two who never came into their room, three times, while another room of the cup worked: nobody has their match, and the cup goes on
  const empty = new Map();
  for (const g of games) if (g.state === 'void' && g.why === 'empty') empty.set(pairOf(g.a, g.b), [...(empty.get(pairOf(g.a, g.b)) ?? []), g]);
  const given = [...empty.values()].filter((l) => l.length > CUP.AGAIN && worked(games, l[0].at)).map((l) => l.at(-1).gid);
  if (given.length) return { do: 'give', games: given };

  if (c.kind === KNOCKOUT) {
    const tree = treeOf(units, games);
    const nodes = [...tree.rounds.flat(), ...(tree.third ? [tree.third] : [])];
    const call = [];
    for (const n of nodes) {
      if (!n.a || !n.b || n.win !== undefined || (n.game && live(n.game))) continue;
      const again = n.game ? n.game.again + 1 : 0;
      if (again > CUP.AGAIN) {
        // (three empty rooms: whether ours work, the matches that go on will show)
        if (empty.get(pairOf(n.a, n.b))?.length > CUP.AGAIN && games.some(live)) continue;
        return { do: 'off', why: 'broken' };
      }
      call.push({ round: n.round, spot: n.spot, again, a: n.a, b: n.b });
    }
    if (call.length) return { do: 'call', games: call };
    if (nodes.some((n) => n.win === undefined)) return null;
    if (!games.some((g) => g.state === 'done' && g.win !== -1)) return { do: 'off', why: 'nobody' };
    return { do: 'finish', ranks: ranksOf(c, units, games) };
  }
  if (now < c.ends) {
    const pairs = pairsOf(units, games, now);
    const next = games.reduce((n, g) => Math.max(n, g.round), 0) + 1;
    if (pairs.length) return { do: 'call', games: pairs.map(([a, b], i) => ({ round: next + i, spot: 1, again: 0, a, b })) };
  }
  if (games.some(live) || (now < c.ends && pairLeft(units, games))) return null;
  const played = games.filter((g) => g.state === 'done' && g.win !== -1).length;
  if (!played) return { do: 'off', why: 'nobody' };
  if (games.filter((g) => g.state === 'void' && !(g.why === 'empty' && worked(games, g.at))).length > played) return { do: 'off', why: 'broken' };
  return { do: 'finish', ranks: ranksOf(c, units, games) };
}

/** Whether somebody sat in a room of this cup to its end after `t` (a match was played, or he waited in the lobby alone). */
const worked = (games, t) => games.some((g) => g.state === 'done' && g.bound > 0 && (g.why === 'played' || g.why === 'late') && g.ended > t);

/** The places of a cup whose matches are over: [{pid, place, pids: a team's players}], place 0 = taken out. */
const ranksOf = (c, units, games) =>
  (c.kind === KNOCKOUT ? placesOf(units, treeOf(units, games)) : tableOf(units, games))
    .map((r) => ({ pid: r.pid, place: r.place, ...(headsOf(c) > 1 ? { pids: units.find((u) => u.pid === r.pid).members.map((p) => p.pid) } : {}) }));

function drawNumber(n) {
  const b = new Uint32Array(1);
  const top = Math.floor(2 ** 32 / n) * n;
  do crypto.getRandomValues(b); while (b[0] >= top);
  return b[0] % n;
}

// ------------------------------------------------------------ the statements

const GATE = 'EXISTS (SELECT 1 FROM cups WHERE cid = ?1 AND op = ?2)';
const LISTED = '(SELECT value FROM json_each(?4))';

// Where a player's coins are now: his account, or the one RESTORE COINS moved it to (and that one again), as the panel has it
// for a withdrawal (admin/src/db.js HOME). For everybody whose entry the cup ?1 still holds.
const HOMES = `homes(pid, home) AS (WITH RECURSIVE hop(pid, id, nxt, n) AS (
    SELECT p.pid, a.id, CASE WHEN a.closed = 1 AND a.moved_to != '' THEN a.moved_to END, 0
      FROM cup_players p JOIN accounts a ON a.id = p.pid WHERE p.cid = ?1 AND p.held = 1
    UNION ALL
    SELECT h.pid, a.id, CASE WHEN a.closed = 1 AND a.moved_to != '' THEN a.moved_to END, h.n + 1 FROM hop h JOIN accounts a ON a.id = h.nxt WHERE h.n < 8)
  SELECT pid, COALESCE(MAX(CASE WHEN nxt IS NULL THEN id END), pid) FROM hop GROUP BY pid)`;

// Coins of a cup into the wallets, with a ledger row and a row of the cup's book each. d, w: a player's coins and how many
// of them are won ones; who: which players (SQL of p).
const coinsOut = (st, kind, book, d, w, who) => [
  st(`WITH ${HOMES}, sums AS (SELECT h.home, SUM(${d}) AS d, SUM(${w}) AS w FROM cup_players p JOIN homes h ON h.pid = p.pid WHERE ${who} GROUP BY h.home)
    UPDATE accounts SET coins = coins + (SELECT s.d FROM sums s WHERE s.home = accounts.id), win_coins = win_coins + (SELECT s.w FROM sums s WHERE s.home = accounts.id)
    WHERE id IN (SELECT home FROM sums)`),
  st(`WITH ${HOMES} INSERT INTO ledger (pid, d, w, kind, ref, at, bal) SELECT h.home, ${d}, ${w}, '${kind}', p.cid, ?3,
      a.coins - COALESCE(SUM(${d}) OVER (PARTITION BY h.home ORDER BY p.pid ROWS BETWEEN 1 FOLLOWING AND UNBOUNDED FOLLOWING), 0)
    FROM cup_players p JOIN homes h ON h.pid = p.pid JOIN accounts a ON a.id = h.home WHERE ${who} ORDER BY p.pid`),
  st(`INSERT INTO cup_book (cid, kind, pid, amount, won, at) SELECT p.cid, '${book}', p.pid, ${d}, ${w}, ?3 FROM cup_players p WHERE ${who} ORDER BY p.pid`),
];

/**
 * Gives back the entries this cup still holds, once each, to the players of the JSON list ?4 (null: to everybody; a text: the
 * SQL that says to whom), every part to the coins it came from: the wallet, its ledger row, the cup's book, and the entry is not
 * held any more. Runs where cups.op is `op` (the caller's own change of the cup, in the same batch before this).
 */
export function backStatements(db, cid, op, now, pids = null) {
  const list = Array.isArray(pids);
  const params = [cid, op, now, list ? JSON.stringify(pids) : null];
  const who = `p.cid = ?1 AND p.held = 1 AND ${list ? `p.pid IN ${LISTED}` : pids ?? '1 = 1'} AND ${GATE}`;
  const st = (sql) => statement(db, sql, params);
  return [...coinsOut(st, 'refund', 'back', 'p.amt', 'p.win_amt', who), st(`UPDATE cup_players AS p SET held = 0 WHERE ${who}`)];
}

// A cup that is off: every entry back, and no place or prize of it stands.
const allBack = (db, cid, op, now) => [
  ...backStatements(db, cid, op, now),
  statement(db, `UPDATE cup_players SET place = 0, prize = 0 WHERE cid = ?1 AND place > 0 AND ${GATE}`, [cid, op]),
];

// The first statement of a step: the cup as the step read it (rev), now one change further, with the step's own token.
// (c.said: only on top of the change with this token)
const gateOf = (db, c, op, set, ...more) =>
  statement(db, `UPDATE cups SET rev = rev + 1, op = ?2${set ? `, ${set}` : ''} WHERE cid = ?1 AND rev = ?3 AND state = ?4${c.said ? ` AND op = ?${5 + more.length}` : ''}`,
    [c.cid, op, c.rev, c.state, ...more, ...(c.said ? [c.said] : [])]);

// A place became free: the first of the waiting list has it.
const NEXT_UP = `UPDATE cup_players SET st = 'in' WHERE cid = ?1 AND ${GATE}
  AND pid = (SELECT x.pid FROM cup_players x WHERE x.cid = ?1 AND x.st = 'wait' AND x.side = '' ORDER BY x.joined, x.pid LIMIT 1)
  AND (SELECT COUNT(*) FROM cup_players y WHERE y.cid = ?1 AND y.st = 'in') < (SELECT most FROM cups WHERE cid = ?1)`;
// .. in a cup of teams the team that has had its four longest. `gate`: where it may run.
const nextTeam = (gate) => `UPDATE cup_players SET st = 'in' WHERE cid = ?1 AND ${gate}
  AND side = (SELECT x.side FROM cup_players x WHERE x.cid = ?1 AND x.st = 'wait' AND x.side != '' GROUP BY x.side
    HAVING COUNT(*) = (SELECT team FROM cups WHERE cid = ?1) ORDER BY MAX(x.joined), x.side LIMIT 1)
  AND (SELECT COUNT(DISTINCT y.side) FROM cup_players y WHERE y.cid = ?1 AND y.st = 'in') < (SELECT most FROM cups WHERE cid = ?1)`;
const upOf = (c) => (headsOf(c) > 1 ? nextTeam(GATE) : NEXT_UP);

// A TEAM LOST ONE of its four (in a cup 1 against 1 nobody has a side: these find no row). While the sign-up is open the others stay,
// without a place, until somebody comes in his stead. Once it is closed nobody can come any more: they have their entries back. In
// a cup under way the whole team is out with him.
const SHORT = `p.side != '' AND (SELECT COUNT(*) FROM cup_players y WHERE y.cid = p.cid AND y.side = p.side) < (SELECT team FROM cups WHERE cid = p.cid)`;
function restStatements(db, cid, op, now, state) {
  const st = (sql) => statement(db, sql, [cid, op]);
  if (state === 'open') return [st(`UPDATE cup_players AS p SET st = 'wait' WHERE p.cid = ?1 AND p.st = 'in' AND ${SHORT} AND ${GATE}`)];
  if (state === 'set') {
    return [
      ...backStatements(db, cid, op, now, SHORT),
      st(`UPDATE cup_players AS p SET st = 'left', why = 'team', side = '' WHERE p.cid = ?1 AND ${SHORT} AND ${GATE}`),
    ];
  }
  return [st(`UPDATE cup_players AS p SET st = 'out', why = 'team' WHERE p.cid = ?1 AND p.st = 'in' AND p.side != ''
    AND EXISTS (SELECT 1 FROM cup_players y WHERE y.cid = p.cid AND y.side = p.side AND y.st = 'out') AND ${GATE}`)];
}

// THE OWNER'S CHANGES (the admin panel), as statements for its own batch, after the audit row it writes for them: `log` is
// that row's op and `tok` its token, and they run only where it stands. `state`: the cup as the panel saw it.
const ownGate = (db, cid, tok, log, state, set = '', and = '', ...more) =>
  statement(db, `UPDATE cups SET rev = rev + 1, op = ?2${set} WHERE cid = ?1 AND state = ?4 AND state NOT IN ('paid', 'off')
    AND EXISTS (SELECT 1 FROM admin_log WHERE op = ?3 AND tok = ?2)${and}`, [cid, tok, log, state, ...more]);

/** Calls the cup off: everybody gets everything back. */
export const callOff = (db, cid, state, log, tok, now) => [
  ownGate(db, cid, tok, log, state, ", state = 'off', why = 'admin', ended = ?5", '', now),
  ...allBack(db, cid, tok, now),
];

/** Takes a player out: before the start with his entry back, later without (the others move up). His team: restStatements. */
export const takeOut = (db, cid, state, pid, log, tok, now) => {
  const early = state === 'open' || state === 'set';
  return [
    ownGate(db, cid, tok, log, state, '', " AND EXISTS (SELECT 1 FROM cup_players WHERE cid = ?1 AND pid = ?5 AND st IN ('in', 'wait'))", pid),
    ...(early ? backStatements(db, cid, tok, now, [pid]) : []),
    statement(db, `UPDATE cup_players SET st = 'out', why = 'admin'${early ? ", side = ''" : ''} WHERE cid = ?1 AND pid = ?3 AND ${GATE}`, [cid, tok, pid]),
    ...restStatements(db, cid, tok, now, state),
    ...(early ? [NEXT_UP, nextTeam(GATE)].map((sql) => statement(db, sql, [cid, tok])) : []),
  ];
};

/** Holds a player's prize, or lets it go: while one is held nobody of the cup is paid. */
export const holdPrize = (db, cid, state, pid, on, log, tok) => [
  ownGate(db, cid, tok, log, state, '', " AND EXISTS (SELECT 1 FROM cup_players WHERE cid = ?1 AND pid = ?5 AND st = 'in' AND hold = ?6)", pid, on ? 0 : 1),
  statement(db, `UPDATE cup_players SET hold = ?4 WHERE cid = ?1 AND pid = ?3 AND ${GATE}`, [cid, tok, pid, on ? 1 : 0]),
];

/**
 * PAY PRIZES: a person looked at the places and says yes. `rev`: the cup's number as his page showed it, so that he says yes to
 * these places only (a player taken out meanwhile makes new ones, and they ask again). The next step pays all of it at once:
 * payNow, in the same batch, so that nothing comes between the yes and the prizes.
 */
export const payPrizes = (db, cid, state, rev, log, tok, now) => [
  ownGate(db, cid, tok, log, state, ', yes = ?5', ` AND state = 'done' AND entry > 0 AND yes = 0 AND rev = ?6 AND ${payable('?1', '?7')}`, now, rev, Math.floor(now / 1000)),
];
/** The prizes, in the batch of that yes: only where it was said (tok: its token), and as the step does it. cfg: the settings. */
export const payNow = (db, cid, rev, tok, now, cfg) =>
  stepStatements(db, { c: { cid, rev: rev + 1, state: 'done', said: tok } }, { do: 'pay' }, randomHex(16), now, cfg);

// THE INBOX (notify.js: nothing of it while `notes` is off). The check-in is open: to everybody who has not checked in.
const soonNotes = (db, cfg, cid, op, now) => noteRows(db, cfg, {
  kind: 'cup_soon', from: 'cup_players p JOIN cups c ON c.cid = p.cid', where: "p.cid = ?1 AND c.op = ?2 AND p.st IN ('in', 'wait') AND p.checked = 0",
  params: [cid, op], pid: 'p.pid', ref: 'p.cid', num: 'c.start / 60000', at: now,
});
// The cup is over and paid: to the first place, and to everybody who won something (where his coins are now).
const wonNotes = (db, cfg, cid, op, now) => [
  ['cup_won', 'x.place = 1 AND x.prize = 0'], ['cup_prize', 'x.place = 1 AND x.prize > 0', KINDS.cup_won[0]], ['cup_prize', 'x.place > 1 AND x.prize > 0'],
].flatMap(([kind, who, title]) => noteRows(db, cfg, {
  kind, title, params: [cid, op], pid: 'x.home', ref: 'x.cid', num: 'x.prize', at: now,
  from: `(WITH ${HOMES} SELECT p.cid, p.place, p.prize, COALESCE(h.home, p.pid) AS home FROM cup_players p LEFT JOIN homes h ON h.pid = p.pid
    WHERE p.cid = ?1 AND p.st = 'in' AND p.place > 0) x`,
  where: `${who} AND EXISTS (SELECT 1 FROM cups WHERE cid = ?1 AND op = ?2 AND state = 'paid')`,
}));

/** The batch of one step. cfg: the settings (whether the INBOX is on). */
export function stepStatements(db, s, step, op, now, cfg = null) {
  const { c } = s;
  const st = (sql, ...more) => statement(db, sql, [c.cid, op, now, ...more]);
  // (who goes before the start is in no team any more; one taken out later stays a name of his)
  const gone = (pids, state, why, late = false) =>
    st(`UPDATE cup_players SET st = ?5, why = ?6${late ? '' : ", side = ''"} WHERE cid = ?1 AND pid IN ${LISTED} AND ${GATE}`, JSON.stringify(pids), state, why);
  switch (step.do) {
    case 'out':   // before the start the entry comes back; in a cup under way it stays in, and the others move up
      return [
        gateOf(db, c, op, ''), ...(step.back ? backStatements(db, c.cid, op, now, step.pids) : []), gone(step.pids, 'out', 'ban', !step.back),
        ...(headsOf(c) > 1 ? restStatements(db, c.cid, op, now, c.state) : []),
        ...(step.back ? step.pids.map(() => st(upOf(c))) : []),      // (his place goes to who waits, as when somebody leaves)
      ];
    case 'tell':
      return [gateOf(db, c, op, 'told = 1'), ...soonNotes(db, cfg, c.cid, op, now)];
    case 'close':
      return [
        gateOf(db, c, op, "state = 'set'"),
        ...backStatements(db, c.cid, op, now, [...step.late, ...step.full, ...(step.team ?? [])]),
        gone(step.late, 'left', 'late'),
        gone(step.full, 'left', 'full'),
        ...(step.team ? [gone(step.team, 'left', 'team')] : []),
        st(`UPDATE cup_players SET st = 'in' WHERE cid = ?1 AND pid IN ${LISTED} AND ${GATE}`, JSON.stringify(step.up)),
      ];
    case 'start':
      return [
        gateOf(db, c, op, "state = 'run', began = ?5, players = ?6", now, step.seeds.length),
        st(`UPDATE cup_players SET seed = (SELECT j.key + 1 FROM json_each(?4) j WHERE j.value = ${UNIT})
          WHERE cid = ?1 AND ${UNIT} IN ${LISTED} AND ${GATE}`, JSON.stringify(step.seeds)),
      ];
    case 'off':
      return [gateOf(db, c, op, "state = 'off', why = ?5, ended = ?6", step.why, now), ...allBack(db, c.cid, op, now)];
    case 'wait':
      return [
        gateOf(db, c, op, ''),
        ...step.games.map((g) => st(`UPDATE cup_games SET at = ?3 WHERE cid = ?1 AND gid = ?4 AND state = 'call' AND ${GATE}`, g.gid)),
      ];
    case 'over':
      return [
        gateOf(db, c, op, ''),
        ...step.games.map((g) => st(`UPDATE cup_games SET state = ?5, win = ?6, ra = ?7, rb = ?8, oa = ?9, ob = ?10, why = ?11, ended = ?3
          WHERE cid = ?1 AND gid = ?4 AND state IN ('call', 'play') AND ${GATE}`, g.gid, g.state, g.win ?? null, g.ra ?? 0, g.rb ?? 0, g.oa ?? 0, g.ob ?? 0, g.why)),
      ];
    case 'give':
      return [
        gateOf(db, c, op, ''),
        ...step.games.map((gid) => st(`UPDATE cup_games SET state = 'done', win = -1, why = 'nobody' WHERE cid = ?1 AND gid = ?4 AND state = 'void' AND why = 'empty' AND ${GATE}`, gid)),
      ];
    case 'call':
      return [
        gateOf(db, c, op, ''),
        ...step.games.map((g) => st(`INSERT INTO cup_games (gid, cid, round, spot, again, a, b, at) SELECT ?4, ?1, ?5, ?6, ?7, ?8, ?9, ?3 WHERE ${GATE}`,
          randomHex(8), g.round, g.spot, g.again, g.a, g.b)),
      ];
    case 'finish': {
      const p = prizesOf({ entry: c.entry * headsOf(c), house: c.house, ranks: step.ranks.map((r) => ({ id: r.pid, place: r.place })) });
      // (a team's prize in equal parts; the odd rupees one by one to its first players)
      const rows = step.ranks.flatMap(({ pid, place, pids = [pid] }) => {
        const all = p.prizes.get(pid);
        return pids.map((x, i) => ({ p: x, n: place, c: Math.floor(all / pids.length) + (i < all % pids.length ? 1 : 0) }));
      });
      return [
        // (the prizes are worked out from as many entries as the cup holds: another number would not be this cup)
        gateOf(db, c, op, 'state = CASE WHEN (SELECT COALESCE(SUM(amt), 0) FROM cup_players WHERE cid = ?1 AND held = 1) = ?6 THEN \'done\' ELSE state END, ended = ?5, yes = 0', now, p.in),
        st(`UPDATE cup_players SET place = (SELECT json_extract(j.value, '$.n') FROM json_each(?4) j WHERE json_extract(j.value, '$.p') = cup_players.pid),
            prize = (SELECT json_extract(j.value, '$.c') FROM json_each(?4) j WHERE json_extract(j.value, '$.p') = cup_players.pid)
          WHERE cid = ?1 AND seed > 0 AND ${GATE} AND (SELECT state FROM cups WHERE cid = ?1) = 'done'`, JSON.stringify(rows)),
      ];
    }
    case 'pay': {
      const paid = `${GATE} AND (SELECT state FROM cups WHERE cid = ?1) = 'paid'`;
      return [
        gateOf(db, c, op, `state = CASE WHEN (entry > 0 AND yes = 0) OR EXISTS (SELECT 1 FROM cup_players WHERE cid = ?1 AND hold = 1 AND st = 'in')
          OR ${UNEVEN} THEN state ELSE 'paid' END`),
        // the game's part: what the cup holds and nobody won
        st(`INSERT INTO cup_book (cid, kind, amount, at) SELECT ?1, 'house', h.n, ?3
          FROM (SELECT SUM(CASE WHEN held = 1 THEN amt - prize ELSE 0 END) AS n FROM cup_players WHERE cid = ?1) h WHERE h.n > 0 AND ${paid}`),
        ...coinsOut(st, 'prize', 'prize', 'p.prize', 'p.prize', `p.cid = ?1 AND p.held = 1 AND p.prize > 0 AND ${paid}`),
        ...wonNotes(db, cfg, c.cid, op, now),
        st(`UPDATE cup_players SET held = 0 WHERE cid = ?1 AND held = 1 AND ${paid}`),
      ];
    }
    default:
      throw new Error(`cups: no such step: ${step.do}`);
  }
}

/** Carries out every step that is due and gives the cup as it is then (null: no such cup). */
export async function pushCup(env, cid, now, o = {}) {
  const cfg = await settings(env, now);
  const shut = matchesShut(cfg) !== null;
  for (let i = 0; i < CUP.STEPS; i++) {
    const s = await loadCup(env, cid, now);
    const step = s && nextStep(s, now, { shut, ...o, tell: o.tell === true && notesOn(cfg) });
    if (!step) return s;
    await env.DB.batch(stepStatements(env.DB, s, step, randomHex(16), now, cfg));
  }
  return loadCup(env, cid, now);
}

// (the tables come with migration 0026: while they are not there, there are no cups)
const noTable = (e) => /no such table: cup/.test(e?.message ?? '');

/** The cron: every cup from its check-in on, the first to begin first, each on its own; last those that wait for a person's yes. */
export async function sweepCups(env, now) {
  const done = { cups: 0, failed: 0 };
  let list;
  try {
    list = await env.DB.prepare("SELECT cid FROM cups WHERE state IN ('open', 'set', 'run', 'done') AND start <= ?1 ORDER BY state = 'done', start, cid LIMIT ?2").bind(now + CUP.CHECK_MS, CUP.LIVE).all();
  } catch (e) {
    if (noTable(e)) return done;
    throw e;
  }
  for (const { cid } of list.results) {
    try {
      await pushCup(env, cid, now, { tell: true });        // (only here: a player's own call needs no word in his INBOX)
      done.cups++;
    } catch (e) {
      done.failed++;
      console.error('wa-api cups: a push failed:', e && e.message ? e.message : String(e));
    }
  }
  return done;
}

/**
 * A cup as the owner makes it (the admin panel), checked: {name, kind, start, ends, entry, house, team, least, most, award}, or
 * {err: [field, what is allowed]}. A knock-out has 4, 8 or 16 places; a league ends 30 minutes to 6 hours after its start. team: how
 * many play on one side; with more than one the places are teams.
 */
export function cupOf(b, now, teams = TEAMS) {
  const err = (field, msg) => ({ err: [field, msg] });
  const whole = (v, lo, hi) => Number.isInteger(v) && v >= lo && v <= hi;
  const name = cleanText(b.name, 1, 24);
  if (name === null) return err('name', 'A name of 1 to 24 characters.');
  if (b.kind !== LEAGUE && b.kind !== KNOCKOUT) return err('kind', 'league or knockout.');
  if (!whole(b.start, now + 10 * MINUTE, now + 60 * 24 * 60 * MINUTE)) return err('start', 'A start between 10 minutes and 60 days from now.');
  if (!ENTRIES.includes(b.entry)) return err('entry', `One of ${ENTRIES.join(', ')} (0: free).`);
  if (!checkHouse(b.house)) return err('house', `A whole number from 0 to ${HOUSE_MAX}.`);
  const team = b.team ?? 1;
  if (!teams.includes(team)) return err('team', 'The game cannot show this yet.');
  const [who, top] = team > 1 ? ['teams', 16] : ['places', 64];
  if (b.kind === KNOCKOUT ? ![4, 8, 16].includes(b.most) : !whole(b.most, 2, top)) return err('most', b.kind === KNOCKOUT ? `4, 8 or 16 ${who}.` : `2 to ${top} ${who}.`);
  if (!whole(b.least, 2, b.most)) return err('least', `At least 2 ${team > 1 ? 'teams' : 'players'}, and not more than the places.`);
  const award = b.award ?? '';
  if (!AWARDS.includes(award)) return err('award', 'The game cannot show this yet.');
  if (b.kind === LEAGUE && !whole(b.ends, b.start + 30 * MINUTE, b.start + 6 * 60 * MINUTE)) return err('ends', 'An end 30 minutes to 6 hours after the start.');
  return { name, kind: b.kind, start: b.start, ends: b.kind === LEAGUE ? b.ends : 0, entry: b.entry, house: b.house, team, least: b.least, most: b.most, award };
}

// ------------------------------------------------------------ what a phone sees

/** SQL of the cup c: how many have a place (st 'in') or wait for one ('wait'); in a cup of teams, teams. */
export const howMany = (st) => `(SELECT COUNT(DISTINCT CASE p.side WHEN '' THEN p.pid ELSE p.side END) FROM cup_players p WHERE p.cid = c.cid AND p.st = '${st}')`;
const CARD = `c.cid, c.name, c.kind, c.start, c.ends, c.entry, c.team, c.least, c.most, c.state, c.why, c.players, c.ended, c.award,
  ${howMany('in')} AS n, ${howMany('wait')} AS waiting`;

/** Where a cup stands at `now`: sign | check | set | run | done | paid | off. */
export const phaseOf = (c, now) => (c.state !== 'open' ? c.state : now < c.start - CUP.CHECK_MS ? 'sign' : now < c.start - CUP.CLOSE_MS ? 'check' : 'set');

const cardOf = (c, now) => ({
  cid: c.cid, name: c.name, kind: c.kind, start: c.start, ends: c.ends, entry: c.entry, least: c.least, most: c.most,
  n: c.state === 'open' || c.state === 'set' ? c.n : c.players, waiting: c.waiting, phase: phaseOf(c, now), why: c.why,
  award: c.award, rules: RULES, ...(headsOf(c) > 1 ? { team: c.team } : {}),
});

// A called match of a player (g: {gid, at, state, bound}): against whom, when it was called, until when he must be there. here: when
// he was at its door last, in a cup of teams; without: his team plays, and he came too late for a seat.
const nextOf = (g, vs, here = null) => ({
  gid: g.gid, vs, at: g.at, late: g.at + CUP.LATE_MS, play: g.state === 'play', ...(here !== null && g.state === 'play' && here <= g.bound - CUP.HERE_MS ? { without: true } : {}),
});

// HOW IT PAYS for so many who play; in a cup of teams `places` say what each player of the team has at least.
function payOf(c, n) {
  const p = payTable(c.entry * headsOf(c), n, c.house);
  return { ...p, places: p.places.map((x) => Math.floor(x / headsOf(c))) };
}

/** The whole page of a cup for the player `me`. */
export function viewOf(s, me, now) {
  const { c, players, games } = s;
  const units = unitsOf(c, players);
  const mine = players.find((p) => p.pid === me) ?? null;
  const us = mine && headsOf(c) > 1 ? mine.side : me;
  const name = new Map(units.map((u) => [u.pid, u.name]));
  // (a team's code is for its own friends: to everybody else it is known by its first player, and mine by me)
  const idOf = new Map(units.map((u) => [u.pid, u.members.some((p) => p.pid === me) ? me : u.members[0].pid]));
  const n = units.filter(isIn).length;
  const began = c.state === 'run' || c.state === 'done' || c.state === 'paid';
  const out = {
    cup: { ...cardOf({ ...c, n, waiting: units.filter((u) => u.st === 'wait').length }, now), check: c.start - CUP.CHECK_MS, close: c.start - CUP.CLOSE_MS },
    me: mine && { st: mine.st, why: mine.why, checked: mine.checked > 0, place: mine.place, prize: mine.prize, held: mine.hold === 1 && c.state === 'done' },
    players: [], games: [], next: null,
  };
  if (mine?.side) out.me.team = { code: mine.side, players: units.find((u) => u.pid === us).members.map((p) => ({ name: p.name, checked: p.checked > 0, me: p.pid === me })) };
  if (c.entry > 0) {
    const at = began ? c.players : Math.min(c.most, Math.max(c.least, n));
    out.pay = { entry: c.entry, now: payOf(c, at), full: payOf(c, c.most) };
  }
  if (c.kind === LEAGUE && began) {
    out.players = tableOf(units, games).map((r) => ({ id: idOf.get(r.pid), name: r.name, st: r.st, place: r.place, games: r.games, wins: r.wins, rounds: r.rounds, outs: r.outs, pts: r.pts }));
    if (c.state !== 'run') for (const r of out.players) r.prize = players.find((p) => p.pid === r.id).prize;
  } else {
    const paid = c.state === 'done' || c.state === 'paid';
    out.players = units.filter((u) => (began ? u.seed > 0 : isIn(u) || u.st === 'wait')).map((u) => {
      const p = u.members.find((x) => x.pid === me) ?? u.members[0];
      return { id: p.pid, name: u.name, st: u.st, place: p.place, ...(headsOf(c) > 1 ? { n: u.members.length } : {}), ...(paid ? { prize: p.prize } : {}) };
    });
    if (began) out.players.sort((x, y) => (x.place || 99) - (y.place || 99));
  }
  if (c.kind === KNOCKOUT && began) {
    const tree = treeOf(units, games);
    const show = (n2) => ({
      round: n2.round, spot: n2.spot, a: name.get(n2.a) ?? '', b: name.get(n2.b) ?? '',
      win: n2.win === undefined || n2.win === null ? -1 : n2.win === n2.a ? 0 : 1, over: n2.win !== undefined,
      ra: n2.game?.ra ?? 0, rb: n2.game?.rb ?? 0, me: !us ? -1 : n2.a === us ? 0 : n2.b === us ? 1 : -1,
    });
    out.tree = { rounds: tree.rounds.map((r) => r.map(show)), third: tree.third && show(tree.third) };
    // (still in it: a match of his is to come, also the one for place 3)
    if (mine) out.me.still = isIn(mine) && [...tree.rounds.flat(), ...(tree.third ? [tree.third] : [])].some((n2) => n2.win === undefined && (n2.a === us || n2.b === us));
  }
  if (mine) {
    for (const g of games) {
      if (g.a !== us && g.b !== us) continue;
      const first = g.a === us;
      const vs = name.get(other(g, us)) ?? '';
      if (live(g)) out.next = nextOf(g, vs, headsOf(c) > 1 ? mine.here : null);
      else if (g.state === 'done') out.games.push({ vs, won: g.win === (first ? 0 : 1), mine: first ? g.ra : g.rb, his: first ? g.rb : g.ra, why: g.why });
    }
    if (c.kind === LEAGUE) {
      // (once it runs, not more than there are players he has not met who have a match to come)
      const { met, had } = metOf(games);
      const open = units.filter((p) => p.pid !== us && isIn(p) && (had.get(p.pid) ?? 0) < CUP.GAMES && !met.has(pairOf(us, p.pid))).length;
      out.left = Math.max(0, Math.min(CUP.GAMES - out.games.length - (out.next ? 1 : 0), began ? open : CUP.GAMES));
    }
  }
  return out;
}

const off = () => new HttpError(404, 'off');
const known = (e) => {
  throw noTable(e) ? off() : e;
};

// The cups the player ?1 plays in, and what he plays there as (unitsOf): himself or his team.
const MY_UNITS = `(SELECT cid, here, ${UNIT} AS unit FROM cup_players WHERE pid = ?1 AND st = 'in')`;

/**
 * GET /v1/cups -> {list: [card + me]}; 404 "off" while the owner's switch is off. A cup he is in says more: checked, his place
 * once it is known, next, his called match, and in a knock-out still, whether one can come: the game asks for this list on every page, so he hears of it wherever he is.
 * His own cups whose check-in closes or that begin now go on with this call.
 */
export async function cupList(cx) {
  const acct = await authenticate(cx);
  if (!(await cfgOf(cx)).cups) throw off();
  const db = cx.env.DB;
  const due = await db
    .prepare(`SELECT c.cid FROM cup_players p JOIN cups c ON c.cid = p.cid WHERE p.pid = ?1 AND p.st IN ('in', 'wait')
      AND ((c.state = 'open' AND c.start <= ?2 + ?3) OR (c.state = 'set' AND c.start <= ?2)) ORDER BY c.start LIMIT 3`)
    .bind(acct.id, cx.now, CUP.CLOSE_MS)
    .all()
    .catch(known);
  for (const { cid } of due.results) await pushCup(cx.env, cid, cx.now);
  const [l, g, over] = await db.batch([
    db.prepare(`SELECT ${CARD}, m.st, m.checked, m.place FROM cups c LEFT JOIN cup_players m ON m.cid = c.cid AND m.pid = ?1
      WHERE c.state IN ('open', 'set', 'run', 'done') OR (c.state IN ('paid', 'off') AND c.ended > ?2)
      ORDER BY c.state IN ('paid', 'off'), CASE WHEN c.state IN ('paid', 'off') THEN -c.start ELSE c.start END, c.cid LIMIT 24`).bind(acct.id, cx.now - CUP.SHOWN_MS),
    db.prepare(`SELECT g.cid, g.gid, g.at, g.state, g.bound, CASE WHEN m.unit = ?1 THEN NULL ELSE m.here END AS here,
        (SELECT o.name FROM cup_players o WHERE o.cid = g.cid AND CASE WHEN g.a = m.unit THEN g.b ELSE g.a END IN (o.pid, o.side) ORDER BY o.joined, o.pid LIMIT 1) AS vs
      FROM ${MY_UNITS} m JOIN cup_games g ON g.cid = m.cid AND g.state IN ('call', 'play') AND m.unit IN (g.a, g.b)`).bind(acct.id),
    db.prepare(`SELECT g.cid, g.round, g.win = (g.b = m.unit) AS won FROM ${MY_UNITS} m JOIN cups c ON c.cid = m.cid AND c.state = 'run' AND c.kind = 'knockout'
      JOIN cup_games g ON g.cid = m.cid AND g.state = 'done' AND m.unit IN (g.a, g.b)`).bind(acct.id),
  ]).catch(known);
  const next = new Map(g.results.map((x) => [x.cid, nextOf(x, x.vs ?? '', x.here)]));
  // (a knock-out: the last round is played, or a match before the semi-finals is lost: no match of his comes any more)
  const still = (c) => {
    const last = Math.log2(sizeOf(c.players));
    return !over.results.some((x) => x.cid === c.cid && (x.round === last || (!x.won && x.round < last - 1)));
  };
  return ok({
    list: l.results.map((c) => ({
      ...cardOf(c, cx.now), me: c.st ?? '',
      ...(c.st === 'in' || c.st === 'wait' ? { checked: c.checked > 0 } : {}), ...(c.place > 0 ? { place: c.place } : {}), ...(next.has(c.cid) ? { next: next.get(c.cid) } : {}),
      ...(c.state === 'run' && c.kind === KNOCKOUT && c.st === 'in' ? { still: still(c) } : {}),
    })),
  }, cx.now);
}

async function page(cx, cid, me) {
  const s = await pushCup(cx.env, cid, cx.now).catch(known);
  if (!s) throw new HttpError(404, 'none');
  return ok(viewOf(s, me, cx.now), cx.now);
}

/** GET /v1/cup/<cid>: the page of one cup (it pushes the cup first). */
export async function cupOne(cx, cid) {
  const acct = await authenticate(cx);
  return page(cx, cid, acct.id);
}

// What a cup with an entry asks besides: the gate 'paid' of index.js ROUTES (maintenance, features.paid, 18+, the least
// version: auth.js accountGate) and its own switch.
async function paidGate(cx) {
  const cfg = await cfgOf(cx);
  if (isFallback(cfg)) throw new HttpError(503, 'maintenance', { msg: 'Please try again in a minute.' });
  if (cfg.maintenance) throw new HttpError(503, 'maintenance', { msg: cfg.maintenance });
  if (!cfg.features.paid || !cfg.cups_paid) throw new HttpError(403, 'off', { what: 'paid' });
  cx.gate = 'paid';
}

/**
 * SIGN UP: a place, or one on the waiting list. The entry is taken at once, in the batch that gives the place: coins
 * bought first, then coins won (as in a paid room), or nothing happens. From the check-in on, who signs up is there.
 * 404 "none"; 409 "state" (closed, or begun), "full" (the waiting list too); 402 "coins"; 429 "slow" (signed up and left
 * CUP.TIMES times); 403 "banned", "integrity", "off", "moved_wait". Sent again: the page.
 * A cup of teams: he is the first of a new team, or comes to the one whose code is `team`. It has a place once it has its four, and
 * nobody comes to it after the check-in closed. 404 "code": no such team here; 409 "team": it has its four; 409 "other": he is in another one.
 */
export async function cupJoin(cx, cid) {
  const b = parseJson(cx.raw);
  const db = cx.env.DB;
  const c = await db.prepare('SELECT entry, team FROM cups WHERE cid = ?1').bind(cid).first().catch(known);
  if (!c) throw new HttpError(404, 'none');
  const teams = headsOf(c) > 1;
  const code = teams ? b.team ?? '' : '';
  if (code !== '' && !(typeof code === 'string' && CODE_RE.test(code))) throw new HttpError(400, 'bad');
  if (c.entry > 0) await paidGate(cx);
  const acct = await authenticate(cx);
  const cfg = await cfgOf(cx);
  if (!cfg.cups) throw off();
  const shut = matchesShut(cfg);
  if (shut) throw shut;
  refuseIntegrity(cfg, integrityOf(b.integrity));
  await refuseBanned(cx.env, acct.id, cx.now);
  const was = await pushCup(cx.env, cid, cx.now);
  const now = cx.now;
  const op = randomHex(16);
  let side = code;
  while (teams && (side === '' || (code === '' && was.players.some((p) => p.side === side)))) side = String(drawNumber(1e6)).padStart(6, '0');
  // (AFTER RESTORE COINS, as challenges.js: no paid entry for so long after another account's coins came here)
  const wait = c.entry > 0 ? cfg.paid_restore_wait_h * 60 * MINUTE : 0;
  const params = [cid, op, now, acct.id, CUP.CHECK_MS, CUP.WAITING, CUP.TIMES, wait, side];
  const st = (sql) => statement(db, sql, params);
  const mine = 'EXISTS (SELECT 1 FROM cup_players WHERE cid = ?1 AND pid = ?4 AND op = ?2)';
  const filled = "(SELECT COUNT(*) FROM cup_players x WHERE x.cid = ?1 AND x.st = 'in')";
  const queue = "(SELECT COUNT(*) FROM cup_players x WHERE x.cid = ?1 AND x.st = 'wait')";
  const moved = "(SELECT COALESCE(MAX(l.at), 0) FROM ledger l WHERE l.pid = ?4 AND l.kind = 'recover_in' AND l.at >= a.created)";
  const four = '(SELECT COUNT(*) FROM cup_players x WHERE x.cid = ?1 AND x.side = ?9)';
  const count = "(SELECT COUNT(DISTINCT x.side) FROM cup_players x WHERE x.cid = ?1 AND x.side != '')";
  const [place, free] = teams
    ? ["'wait'", `c.state = 'open' AND ${code === '' ? `${four} = 0 AND ${count} < c.most + ?6` : `${four} BETWEEN 1 AND c.team - 1`}`]
    : [`CASE WHEN ${filled} < c.most THEN 'in' ELSE 'wait' END`, `((c.state = 'open' AND (${filled} < c.most OR ${queue} < ?6)) OR (c.state = 'set' AND ${filled} < c.most))`];
  const r = await db.batch([
    st(`INSERT INTO cup_players (cid, pid, name, st, side, joined, checked, amt, win_amt, held, op)
      SELECT c.cid, a.id, a.name, ${place}, ?9, ?3, CASE WHEN ?3 >= c.start - ?5 THEN ?3 ELSE 0 END,
        c.entry, MAX(0, c.entry - (a.coins - a.win_coins)), c.entry > 0, ?2
      FROM cups c, accounts a WHERE c.cid = ?1 AND a.id = ?4 AND a.closed = 0 AND a.coins >= c.entry AND c.start > ?3
        AND ${free}
        AND (?8 = 0 OR ${moved} <= ?3 - ?8)
      ON CONFLICT (cid, pid) DO UPDATE SET st = excluded.st, why = '', name = excluded.name, side = excluded.side, joined = excluded.joined, checked = excluded.checked,
        amt = excluded.amt, win_amt = excluded.win_amt, held = excluded.held, op = excluded.op, times = cup_players.times + 1
      WHERE cup_players.st = 'left' AND cup_players.times < ?7`),
    st(`UPDATE accounts SET coins = coins - (SELECT amt FROM cup_players WHERE cid = ?1 AND pid = ?4),
        win_coins = win_coins - (SELECT win_amt FROM cup_players WHERE cid = ?1 AND pid = ?4) WHERE id = ?4 AND ${mine}`),
    st(`INSERT INTO ledger (pid, d, w, kind, ref, at, bal) SELECT p.pid, -p.amt, -p.win_amt, 'fee', p.cid, ?3, a.coins
      FROM cup_players p JOIN accounts a ON a.id = p.pid WHERE p.cid = ?1 AND p.pid = ?4 AND p.op = ?2 AND p.amt > 0`),
    st(`INSERT INTO cup_book (cid, kind, pid, amount, won, at) SELECT cid, 'in', pid, amt, win_amt, ?3 FROM cup_players
      WHERE cid = ?1 AND pid = ?4 AND op = ?2 AND amt > 0`),
    ...(teams ? [st(nextTeam(mine))] : []),
    st(`UPDATE cups SET rev = rev + 1 WHERE cid = ?1 AND ${mine}`),
    st(`SELECT a.coins, c.state, c.start, c.entry, c.most, ${filled} AS n, ${queue} AS q, ${four} AS four, ${count} AS teams, ${moved} AS moved, p.st, p.times, p.side
      FROM accounts a JOIN cups c ON c.cid = ?1 LEFT JOIN cup_players p ON p.cid = c.cid AND p.pid = a.id WHERE a.id = ?4`),
  ]);
  const s = present(r.at(-1).results[0]);
  if (r[0].meta.changes !== 1 && s.st !== 'in' && s.st !== 'wait') {
    if (s.st === 'out') throw new HttpError(403, 'kicked');
    if (!(teams ? ['open'] : ['open', 'set']).includes(s.state) || s.start <= now) throw new HttpError(409, 'state');
    if (code !== '' && s.four === 0) throw new HttpError(404, 'code');
    if (code !== '' && s.four >= c.team) throw new HttpError(409, 'team');
    if (teams ? code === '' && s.teams >= s.most + CUP.WAITING : s.n >= s.most && (s.state === 'set' || s.q >= CUP.WAITING)) throw new HttpError(409, 'full');
    if ((s.times ?? 0) >= CUP.TIMES) throw new HttpError(429, 'slow', { what: 'cup' });
    if (wait > 0 && s.moved > now - wait) throw new HttpError(403, 'moved_wait', { until: s.moved + wait, msg: 'RESTORE COINS was used on this phone: a cup with an entry is open to you later.' });
    if (s.coins < s.entry) throw new HttpError(402, 'coins');
    throw new HttpError(409, 'state');
  }
  if (code !== '' && s.side !== code) throw new HttpError(409, 'other');
  return page(cx, cid, acct.id);
}

/**
 * LEAVE, until the start: his entry comes back, the first of the waiting list has his place (his team: restStatements). 409 "state":
 * the cup has begun. Sent again, or by one who is not in it: the page.
 */
export async function cupLeave(cx, cid) {
  parseJson(cx.raw);
  const acct = await authenticate(cx);
  const db = cx.env.DB;
  for (let again = 2; ; again--) {
    const s = await pushCup(cx.env, cid, cx.now).catch(known);
    if (!s) throw new HttpError(404, 'none');
    const op = randomHex(16);
    const st = (sql) => statement(db, sql, [cid, op, cx.now, acct.id, s.c.state]);
    const r = await db.batch([
      st(`UPDATE cups SET rev = rev + 1, op = ?2 WHERE cid = ?1 AND state = ?5 AND state IN ('open', 'set') AND start > ?3
        AND EXISTS (SELECT 1 FROM cup_players WHERE cid = ?1 AND pid = ?4 AND st IN ('in', 'wait'))`),
      ...backStatements(db, cid, op, cx.now, [acct.id]),
      st(`UPDATE cup_players SET st = 'left', why = 'self', side = '' WHERE cid = ?1 AND pid = ?4 AND ${GATE}`),
      ...(headsOf(s.c) > 1 ? restStatements(db, cid, op, cx.now, s.c.state) : []),
      st(upOf(s.c)),
      st('SELECT (SELECT st FROM cup_players WHERE cid = ?1 AND pid = ?4) AS st, (SELECT state FROM cups WHERE cid = ?1) AS state'),
    ]);
    const now = r.at(-1).results[0];
    if (r[0].meta.changes === 1 || !['in', 'wait', 'out'].includes(now.st)) break;
    if (now.state === s.c.state || again === 0) throw new HttpError(409, 'state');      // (the cup went on in between: once more)
  }
  return page(cx, cid, acct.id);
}

/** CHECK IN, 15 to 5 minutes before the start. 409 "early" {at}, "state" (too late, or not in this cup). Sent again: the page. */
export async function cupCheck(cx, cid) {
  parseJson(cx.raw);
  const acct = await authenticate(cx);
  const db = cx.env.DB;
  await refuseBanned(cx.env, acct.id, cx.now);
  const s = await pushCup(cx.env, cid, cx.now).catch(known);
  if (!s) throw new HttpError(404, 'none');
  const p = s.players.find((x) => x.pid === acct.id);
  if (!p || !['in', 'wait'].includes(p.st)) throw new HttpError(409, 'state');
  if (p.checked) return page(cx, cid, acct.id);
  if (cx.now < s.c.start - CUP.CHECK_MS) throw new HttpError(409, 'early', { at: s.c.start - CUP.CHECK_MS });
  const r = await db.batch([
    db.prepare(`UPDATE cup_players SET checked = ?3 WHERE cid = ?1 AND pid = ?2 AND st IN ('in', 'wait') AND checked = 0
      AND EXISTS (SELECT 1 FROM cups WHERE cid = ?1 AND state = 'open')`).bind(cid, acct.id, cx.now),
    db.prepare('UPDATE cups SET rev = rev + 1 WHERE cid = ?1').bind(cid),
  ]);
  if (r[0].meta.changes !== 1) throw new HttpError(409, 'state');
  return page(cx, cid, acct.id);
}

/** A league: this player waits for a match now (his phone says so every few seconds). The push after it makes the pairs. */
export async function cupReady(cx, cid) {
  parseJson(cx.raw);
  const acct = await authenticate(cx);
  await cx.env.DB.prepare(`UPDATE cup_players SET ready = ?3 WHERE cid = ?1 AND pid = ?2 AND st = 'in'
    AND EXISTS (SELECT 1 FROM cups WHERE cid = ?1 AND state = 'run' AND kind = 'league')`).bind(cid, acct.id, cx.now).run().catch(known);
  return page(cx, cid, acct.id);
}

/** STOP, or the page closed while he waited: no match is made for him any more (one already called stands). */
export async function cupStop(cx, cid) {
  parseJson(cx.raw);
  const acct = await authenticate(cx);
  await cx.env.DB.prepare('UPDATE cup_players SET ready = 0 WHERE cid = ?1 AND pid = ?2').bind(cid, acct.id).run().catch(known);
  return page(cx, cid, acct.id);
}

// ------------------------------------------------------------ the door of a match (match.js ticket, applyResult)

/**
 * A ticket's ask with a cup's match in place of a room's id: null when `gid` is none. {wait: true, retry_ms} until both
 * players are at the door (within HERE_MS of each other), then the seat's room: {host, mode, paid: {room, roster, rules}}
 * as a paid room has it. 403 "player" (not his match), "banned"; 409 "state": it is over (late, or played).
 * Teams: until all eight are at the door ({wait, retry_ms, n, of}: so many are), at LATE_MS with who is there if each side has one;
 * the others have no seat in this match (409 "late"). The room does not wait for a seat that stays empty (rules.short).
 */
export async function cupDoor(cx, acct, gid, hosts, ban) {
  const db = cx.env.DB;
  const now = cx.now;
  const read = () => db.prepare('SELECT * FROM cup_games WHERE gid = ?1').bind(gid).first();
  let g;
  try {
    g = await read();
  } catch (e) {
    if (noTable(e)) return null;
    throw e;
  }
  if (!g) return null;
  const mate = g.a === acct.id || g.b === acct.id ? null
    : await db.prepare("SELECT p.side, c.team FROM cup_players p JOIN cups c ON c.cid = p.cid WHERE p.cid = ?1 AND p.pid = ?2 AND p.side IN (?3, ?4)").bind(g.cid, acct.id, g.a, g.b).first();
  if (g.a !== acct.id && g.b !== acct.id && !mate) throw new HttpError(403, 'player');
  if (ban) throw new HttpError(403, 'banned', ban);
  let wait = {};
  if (g.state === 'call') {
    const shut = matchesShut(await cfgOf(cx));
    if (now >= g.at + CUP.LATE_MS || shut) await pushCup(cx.env, g.cid, now);
    if (shut) throw shut;
    const host = hostFor(hosts, mate ? MODE.SQUAD : MODE.SOLO, (await cfgOf(cx)).match_host);
    const [me, he] = g.a === (mate?.side ?? acct.id) ? ['here_a', 'here_b'] : ['here_b', 'here_a'];
    const at = `(SELECT COUNT(*) FROM cup_players p WHERE p.cid = cup_games.cid AND p.side IN (cup_games.a, cup_games.b) AND p.here > ?5)`;
    const r = await db.batch([
      db.prepare(`UPDATE cup_games SET ${me} = ?2 WHERE gid = ?1 AND state = 'call'`).bind(gid, now),
      ...(mate ? [db.prepare("UPDATE cup_players SET here = ?3 WHERE cid = ?1 AND pid = ?2 AND EXISTS (SELECT 1 FROM cup_games WHERE gid = ?4 AND state = 'call')").bind(g.cid, acct.id, now, gid)] : []),
      ...(host
        ? [
            db.prepare(`UPDATE cup_games SET state = 'play', room = ?2, host = ?3, bound = ?4 WHERE gid = ?1 AND state = 'call' AND ${he} > ?5
              ${mate ? `AND (${at} = ${2 * mate.team} OR ?4 >= at + ${CUP.LATE_MS})` : ''}`)
              .bind(gid, `t-${gid}-${randomHex(8)}`, host.name, now, now - CUP.HERE_MS),
            db.prepare("UPDATE cups SET rev = rev + 1 WHERE cid = ?1 AND EXISTS (SELECT 1 FROM cup_games WHERE gid = ?2 AND state = 'play' AND bound = ?3)").bind(g.cid, gid, now),
          ]
        : []),
    ]);
    if (r[0].meta.changes === 1 && !host) throw new HttpError(503, 'match_off');
    g = await read();
    if (mate && g.state === 'call') wait = { n: (await atDoor(db, g, now)).length, of: 2 * mate.team };
  }
  if (g.state === 'call') return { wait: true, retry_ms: 2000, ...wait };
  if (g.state !== 'play') throw new HttpError(409, 'state');
  const host = hosts[g.host];
  if (!host) throw new HttpError(503, 'match_off');
  if (!mate) return { host, mode: MODE.SOLO, paid: { room: g.room, roster: [{ account: g.a, team: 0 }, { account: g.b, team: 1 }], rules: {} } };
  const roster = (await atDoor(db, g, g.bound)).map((p) => ({ account: p.pid, team: p.side === g.a ? 0 : 1 }));
  if (!roster.some((p) => p.account === acct.id)) throw new HttpError(409, 'late');
  const on = (team) => roster.filter((p) => p.team === team).length;
  return { host, mode: modeOfSides(on(0), on(1)), paid: { room: g.room, roster, rules: { short: true } } };
}

/** The players of both teams of the match g who were at its door at `now`. (Once its room is made nobody comes to it any more.) */
const atDoor = async (db, g, now) =>
  (await db.prepare('SELECT pid, side FROM cup_players WHERE cid = ?1 AND side IN (?2, ?3) AND here > ?4 ORDER BY joined, pid').bind(g.cid, g.a, g.b, now - CUP.HERE_MS).all()).results;

/** The host a cup's match is bound to (null: no cup's match): a report from any other one writes nothing. */
export async function cupHost(env, room) {
  try {
    return await env.DB.prepare('SELECT host FROM cup_games WHERE room = ?1').bind(room).first('host');
  } catch (e) {
    if (noTable(e)) return null;
    throw e;
  }
}

/** After a match's report was stored: its cup goes on (a push that fails is the cron's: the report is there). */
export async function cupReported(env, gid, now) {
  try {
    const cid = await env.DB.prepare('SELECT cid FROM cup_games WHERE gid = ?1').bind(gid).first('cid');
    if (cid) await pushCup(env, cid, now);
  } catch (e) {
    if (!noTable(e)) console.error('wa-api cups: the push after a report failed:', e && e.message ? e.message : String(e));
  }
}
