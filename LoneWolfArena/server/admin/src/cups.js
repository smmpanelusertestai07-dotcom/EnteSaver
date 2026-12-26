// CUPS: the tournaments that the server runs by itself (../../src/cups.js; the rules: ../../design/CUPS.txt). The list, a
// new cup, and one cup's whole page: its players, its table or tree, its matches and its book. The owner's changes: CALL
// OFF (everybody gets everything back), TAKE OUT a player, HOLD A PRIZE and LET IT GO, and PAY PRIZES: a cup with an entry is
// paid only after a person said yes to its places. Each is one guarded change (db.js)
// that names the state the page showed: a cup that went on meanwhile is left alone (409 "state"), and the page shows it as
// it is now. After a change every step of the cup that is due is done at once, as any call of a player's phone does it.
import { HttpError, ok } from './http.js';
import { GATED, ID_RE, NEW_OP, PAGE, TID_RE, bad, change, cursorOf, newTok, opOf, page, stmt, textOf } from './db.js';
import { Where } from './books.js';
import { CUP_TABLE_MSG, cupTables } from './runtime.js';
import { TEAMS, callOff, cupOf, holdPrize, howMany, loadCup, payNow, payPrizes, payable, phaseOf, pushCup, tableOf, takeOut, unitsOf, viewOf } from '../../src/cups.js';
import { settings } from '../../src/settings.js';
import { sha256Hex, utf8 } from '../../src/util.js';

const STATES = ['open', 'set', 'run', 'done', 'paid', 'off'];
const VIEWS = { live: "c.state NOT IN ('paid', 'off')", over: "c.state IN ('paid', 'off')" };

const cidOf = (v) => {
  if (typeof v !== 'string' || !TID_RE.test(v)) throw bad('cid', 'No such cup.');
  return v;
};
const stateOf = (v) => {
  if (!STATES.includes(v)) throw bad('state', 'Reload the page and try again.');
  return v;
};
const pidOf = (v) => {
  if (typeof v !== 'string' || !ID_RE.test(v)) throw bad('pid', 'No such player.');
  return v;
};
async function tables(db) {
  if (!(await cupTables(db))) throw new HttpError(409, 'cups_table', { msg: `${CUP_TABLE_MSG}.` });
}

// GET cups?view=live|over&after= -> {list, next, counts, on, paid_on, teams, house, tables}: live: the next to begin first; over:
// the newest first. Of each cup the coins that came in, went back, were paid as prizes and stayed with the game, out of its
// book, and what it holds now. counts.asks: cups whose prizes wait for a person's yes. on, paid_on, teams: the owner's switches;
// house: the % a new cup starts with; tables: false before 0026 to 0028.
export async function cups(cx) {
  const s = cx.url.searchParams;
  const view = s.get('view') || 'live';
  if (!Object.hasOwn(VIEWS, view)) throw bad('view', 'No such list.');
  const after = cursorOf(s.get('after'), true);
  const db = cx.env.DB;
  const cfg = await settings(cx.env, cx.now);
  const top = { on: cfg.cups, paid_on: cfg.cups_paid && cfg.features.paid, teams: cfg.cups_teams, house: cfg.cup_house };
  if (!(await cupTables(db))) return ok({ list: [], next: null, counts: { live: 0, over: 0, asks: 0 }, tables: false, ...top });
  const [way, more] = view === 'live' ? ['ASC', '>'] : ['DESC', '<'];
  const w = new Where();
  w.add(VIEWS[view]);
  if (after) w.add(`(c.start ${more} $1 OR (c.start = $1 AND c.cid ${more} $2))`, after.n, after.key);
  const [l, c] = await db.batch([
    db
      .prepare(`SELECT c.cid, c.name, c.kind, c.start, c.ends, c.entry, c.house, c.team, c.least, c.most, c.award, c.state, c.why, c.ended, c.players,
          ${howMany('in')} AS n, ${howMany('wait')} AS waiting,
          (SELECT COALESCE(SUM(p.amt * p.held), 0) FROM cup_players p WHERE p.cid = c.cid) AS held,
          ${['in', 'back', 'prize', 'house'].map((k) => `(SELECT COALESCE(SUM(b.amount), 0) FROM cup_book b WHERE b.cid = c.cid AND b.kind = '${k}') AS m_${k}`).join(', ')},
          (SELECT COUNT(*) FROM cup_players p WHERE p.cid = c.cid AND p.st = 'in' AND p.hold = 1) AS holds
        FROM cups c WHERE ${w.sql} ORDER BY c.start ${way}, c.cid ${way} LIMIT ${PAGE + 1}`)
      .bind(...w.params),
    db.prepare("SELECT SUM(state NOT IN ('paid', 'off')) AS live, SUM(state IN ('paid', 'off')) AS over, SUM(state = 'done' AND entry > 0) AS asks FROM cups"),
  ]);
  const p = page(l.results, (x) => `${x.start}.${x.cid}`);
  const n = c.results[0];
  return ok({ list: p.list.map((x) => ({ ...x, phase: phaseOf(x, cx.now) })), next: p.next, counts: { live: n.live ?? 0, over: n.over ?? 0, asks: n.asks ?? 0 }, tables: true, ...top });
}

// GET cup?cid= -> {cup, players, games, table | tree, pay, book}. book: in = back + house + prize + held, always. A cup of teams (team
// 4): n, waiting, least, most and players count teams; in the table, the tree and the matches a team goes by its first player, and
// each player's row says whose team is his.
export async function cup(cx) {
  const cid = cidOf(cx.url.searchParams.get('cid'));
  const db = cx.env.DB;
  await tables(db);
  const s = await loadCup(cx.env, cid, cx.now);
  if (!s) throw new HttpError(404, 'none', { msg: 'No such cup.' });
  return ok(await pageOf(db, s, cx.now));
}

async function pageOf(db, s, now) {
  const { c, players, games } = s;
  const { results } = await db.prepare('SELECT kind, SUM(amount) AS n FROM cup_book WHERE cid = ?1 GROUP BY kind').bind(c.cid).all();
  const book = { in: 0, back: 0, house: 0, prize: 0 };
  for (const r of results) book[r.kind] = r.n;
  book.held = players.reduce((n, p) => n + p.amt * p.held, 0);
  book.off = book.in - book.back - book.house - book.prize - book.held;
  const units = unitsOf(c, players);
  const first = new Map(units.map((u) => [u.pid, u.members[0]]));
  const seen = viewOf(s, null, now);
  const { op, ...open } = c;
  return {
    cup: { ...open, n: seen.cup.n, waiting: seen.cup.waiting, phase: seen.cup.phase, check: seen.cup.check, close: seen.cup.close },
    pay: seen.pay ?? null,
    tree: seen.tree ?? null,
    table: c.kind === 'league' && c.began ? tableOf(units, games).map((r) => ({ ...r, pid: first.get(r.pid).pid })) : null,
    players: players.map((p) => ({
      pid: p.pid, name: p.name, st: p.st, why: p.why, joined: p.joined, checked: p.checked, amt: p.amt, win_amt: p.win_amt, held: p.held, hold: p.hold, place: p.place,
      prize: p.prize, banned: p.banned === 1, ...(c.team > 1 ? { team: first.get(p.side)?.name ?? '' } : {}),
    })),
    games: games.map((g) => ({
      gid: g.gid, round: g.round, spot: g.spot, again: g.again, a: first.get(g.a)?.pid ?? '', b: first.get(g.b)?.pid ?? '', a_name: first.get(g.a)?.name ?? '', b_name: first.get(g.b)?.name ?? '', state: g.state, at: g.at, room: g.room,
      win: g.win, ra: g.ra, rb: g.rb, why: g.why, ended: g.ended,
    })),
    book,
  };
}

// POST cups/make {name, kind, start, ends, entry, house, team?, least, most, award?, op} -> {again, cid}. (The cup's id comes from op, so
// the same press sent again finds the cup it made.)
export async function makeCup(cx) {
  const b = cx.body;
  const db = cx.env.DB;
  await tables(db);
  const c = cupOf(b, cx.now, (await settings(cx.env, cx.now)).cups_teams ? TEAMS : TEAMS.slice(0, 1));
  if (c.err) throw bad(...c.err);
  const op = opOf(b);
  const cid = (await sha256Hex(utf8(`cup:${op}`))).slice(0, 16);
  const tok = newTok();
  // ?5 cid, ?6 name, ?7 kind, ?8 start, ?9 ends, ?10 entry, ?11 house, ?12 least, ?13 most, ?14 award, ?15 team
  const P = [op, tok, cx.now, cx.session.user, cid, c.name, c.kind, c.start, c.ends, c.entry, c.house, c.least, c.most, c.award, c.team];
  const res = await change(
    db,
    [
      stmt(db, `INSERT INTO admin_log (at, user, action, target, detail, reason, op, tok)
        SELECT ?3, ?4, 'cup_make', ?5, json_object('cup', ?6, 'kind', ?7, 'start', ?8, 'entry', ?10, 'house', ?11, 'team', ?15, 'least', ?12, 'most', ?13), '', ?1, ?2
        WHERE NOT EXISTS (SELECT 1 FROM cups WHERE cid = ?5) AND ${NEW_OP}`, P),
      stmt(db, `INSERT INTO cups (cid, name, kind, start, ends, entry, house, team, least, most, award, made) SELECT ?5, ?6, ?7, ?8, ?9, ?10, ?11, ?15, ?12, ?13, ?14, ?3 WHERE ${GATED}`, P),
    ],
    op, tok, 'cup_make', cid,
  );
  if (res.state === 'no') throw new HttpError(409, 'op', { msg: 'Reload the page and try again.' });
  return ok({ again: res.state === 'again', cid });
}

// Every step of the cup that is due, before or after a change.
async function steps(cx, cid, when) {
  try {
    await pushCup(cx.env, cid, cx.now);
  } catch (e) {
    console.error(`wa-admin cups: the steps ${when} a change failed:`, e && e.message ? e.message : String(e));
  }
}

// One of the owner's changes of a cup: its audit row, where the cup is as the page showed it and `and` (SQL of c, ?5 cid,
// ?6 state, ?8 pid, ?9 rev) holds, then `list`. Then the steps that are due. Answers the cup's page.
async function changeCup(cx, { cid, state, action, target, reason, detail, and = '', pid = null, rev = null, list, no }) {
  const db = cx.env.DB;
  await tables(db);
  const op = opOf(cx.body);
  const tok = newTok();
  const P = [op, tok, cx.now, cx.session.user, cid, state, reason, pid, ...(rev === null ? [] : [rev])];
  const res = await change(
    db,
    [
      stmt(db, `INSERT INTO admin_log (at, user, action, target, detail, reason, op, tok)
        SELECT ?3, ?4, '${action}', ${target === cid ? '?5' : '?8'}, json_object('cup', c.name, 'cid', c.cid, 'entry', c.entry${detail}), ?7, ?1, ?2
        FROM cups c WHERE c.cid = ?5 AND c.state = ?6 AND c.state NOT IN ('paid', 'off')${and} AND ${NEW_OP}`, P),
      ...list(db, op, tok),
    ],
    op, tok, action, target,
  );
  const s = await loadCup(cx.env, cid, cx.now);
  if (!s) throw new HttpError(404, 'none', { msg: 'No such cup.' });
  if (res.state === 'no') {
    throw new HttpError(409, 'state', { state: s.c.state, msg: s.c.state === state ? no : 'The cup has gone on since this page was loaded: look at it, then press once more.' });
  }
  await steps(cx, cid, 'after');         // (the change is in: when they fail, the server's own clock does the rest)
  return ok({ again: res.state === 'again', ...(await pageOf(db, await loadCup(cx.env, cid, cx.now), cx.now)) });
}

const COUNTED = "(SELECT COUNT(*) FROM cup_players p WHERE p.cid = c.cid AND p.st IN ('in', 'wait'))";
const HELD = '(SELECT COALESCE(SUM(p.amt * p.held), 0) FROM cup_players p WHERE p.cid = c.cid)';

// POST cups/off {cid, state, reason, op}: called off; every entry the cup holds goes back to the coins it came from.
export const offCup = (cx) => {
  const [cid, state] = [cidOf(cx.body.cid), stateOf(cx.body.state)];
  return changeCup(cx, {
    cid, state, action: 'cup_off', target: cid, reason: textOf(cx.body.reason, 'reason', 1, 120),
    detail: `, 'players', ${COUNTED}, 'coins_back', ${HELD}`,
    list: (db, op, tok) => callOff(db, cid, state, op, tok, cx.now),
    no: 'This cup is over.',
  });
};

// POST cups/out {cid, state, pid, reason, op}: a player out of the cup. Before the start his entry comes back; after it, it
// stays in, and everybody below him moves up.
export const outOfCup = (cx) => {
  const [cid, state, pid] = [cidOf(cx.body.cid), stateOf(cx.body.state), pidOf(cx.body.pid)];
  return changeCup(cx, {
    cid, state, pid, action: 'cup_out', target: pid, reason: textOf(cx.body.reason, 'reason', 1, 120),
    detail: `, 'player', (SELECT p.name FROM cup_players p WHERE p.cid = c.cid AND p.pid = ?8), 'coins_back',
      CASE WHEN c.state IN ('open', 'set') THEN (SELECT p.amt * p.held FROM cup_players p WHERE p.cid = c.cid AND p.pid = ?8) ELSE 0 END`,
    and: " AND EXISTS (SELECT 1 FROM cup_players p WHERE p.cid = c.cid AND p.pid = ?8 AND p.st IN ('in', 'wait'))",
    list: (db, op, tok) => takeOut(db, cid, state, pid, op, tok, cx.now),
    no: 'This player is not in the cup any more.',
  });
};

// POST cups/hold {cid, state, pid, on, op}: holds a player's prize, or lets it go. While one is held, nobody of the cup is
// paid; let go, all of it is paid at once.
export const holdCup = (cx) => {
  const [cid, state, pid, on] = [cidOf(cx.body.cid), stateOf(cx.body.state), pidOf(cx.body.pid), cx.body.on];
  if (typeof on !== 'boolean') throw bad('on', 'Reload the page and try again.');
  return changeCup(cx, {
    cid, state, pid, action: on ? 'cup_hold' : 'cup_free', target: pid, reason: textOf(cx.body.reason, 'reason', on ? 1 : 0, 120),
    detail: ", 'player', (SELECT p.name FROM cup_players p WHERE p.cid = c.cid AND p.pid = ?8), 'prize', (SELECT p.prize FROM cup_players p WHERE p.cid = c.cid AND p.pid = ?8)",
    and: ` AND c.state IN ('run', 'done') AND c.entry > 0 AND EXISTS (SELECT 1 FROM cup_players p WHERE p.cid = c.cid AND p.pid = ?8 AND p.st = 'in' AND p.hold = ${on ? 0 : 1})`,
    list: (db, op, tok) => holdPrize(db, cid, state, pid, on, op, tok),
    no: on ? 'This prize is held already, or the player is not in the cup.' : 'This prize is not held.',
  });
};

// POST cups/pay {cid, state, rev, op}: the prizes of a cup with an entry, after a person looked at its places. rev: the page's own
// number of the cup: places that changed meanwhile are not paid by this press. All of it is paid at once, or nothing: the audit
// row, the yes and the prizes are one batch, so CUP PRIZES PAID stands in the log only when they were.
export const payCup = async (cx) => {
  const [cid, state, rev] = [cidOf(cx.body.cid), stateOf(cx.body.state), cx.body.rev];
  if (!Number.isInteger(rev) || rev < 0) throw bad('rev', 'Reload the page and try again.');
  await tables(cx.env.DB);
  // (what is due first: somebody banned since the page was loaded is taken out here, and the others move up. Those are other
  // places than the page showed: this press is refused, and the page shows them)
  await steps(cx, cid, 'before');
  const cfg = await settings(cx.env, cx.now);
  return changeCup(cx, {
    cid, state, rev, action: 'cup_pay', target: cid, reason: '',
    detail: ", 'prizes', (SELECT SUM(p.prize) FROM cup_players p WHERE p.cid = c.cid), 'players', (SELECT COUNT(*) FROM cup_players p WHERE p.cid = c.cid AND p.prize > 0)",
    and: ` AND c.state = 'done' AND c.entry > 0 AND c.yes = 0 AND c.rev = ?9 AND ${payable('c.cid', '(?3 / 1000)')}`,
    list: (db, op, tok) => [...payPrizes(db, cid, state, rev, op, tok, cx.now), ...payNow(db, cid, rev, tok, cx.now, cfg)],
    no: 'The places have changed, or a prize is held: look at them, then press once more.',
  });
};
