// ROOMS: the paid challenges by state with their entries, and FORCE REFUND for one that is open or
// running (stuck, or wrong): the challenge becomes 'refunded' (outcome why "admin") and every live
// entry's fee goes back to the wallets it came from, through the refund statements of
// ../../src/settle.js (refundTail), gated by this change's audit row. A challenge settled meanwhile
// (by a vote, a timeout or the cron) is not open or running any more: nothing happens (409).
import { HttpError, ok } from './http.js';
import { GATED, NEW_OP, PAGE, TID_RE, bad, change, cursorOf, newTok, opOf, page, stmt, textOf } from './db.js';
import { Where } from './books.js';
import { LIVE, refundTail } from '../../src/settle.js';
import { settings } from '../../src/settings.js';

const STATES = { open: 'open', running: 'started', done: 'done', refunded: 'refunded' };

const outcomeOf = (t) => {
  try {
    return t ? JSON.parse(t) : null;
  } catch {
    return null;
  }
};

// GET rooms?state=open|running|done|refunded|all&after= -> {list: [{..., entries}], next, counts}.
// A room's entries: the host first, then the others in the order they joined (the same moment: by
// id), the ones who left last.
export async function rooms(cx) {
  const s = cx.url.searchParams;
  const want = s.get('state') || 'all';
  if (want !== 'all' && !Object.hasOwn(STATES, want)) throw bad('state', 'No such state.');
  const after = cursorOf(s.get('after'), true);
  const w = new Where();
  if (want !== 'all') w.add('c.state = $1', STATES[want]);
  if (after) w.add('(c.created < $1 OR (c.created = $1 AND c.tid < $2))', after.n, after.key);
  const db = cx.env.DB;
  const [l, c] = await db.batch([
    db
      .prepare(`SELECT c.tid, c.host, c.host_name, c.name, c.code, c.fee, c.size, c.total, c.public, c.pw, c.created, c.state, c.started,
          c.ended, c.deadline, c.pot, c.first_report, c.outcome FROM challenges c WHERE ${w.sql}
        ORDER BY c.created DESC, c.tid DESC LIMIT ${PAGE + 1}`)
      .bind(...w.params),
    db.prepare('SELECT state, COUNT(*) AS n FROM challenges GROUP BY state'),
  ]);
  const p = page(l.results, (x) => `${x.created}.${x.tid}`);
  const tids = p.list.map((x) => x.tid);
  const entries = tids.length
    ? (
        await db
          .prepare(`SELECT e.tid, e.pid, e.name, e.amt, e.win_amt, e.held, e.st, e.team, e.prize, e.vote FROM entries e JOIN challenges c ON c.tid = e.tid
            WHERE e.tid IN (SELECT value FROM json_each(?1)) ORDER BY e.tid, e.st = 'left', e.pid != c.host, e.joined, e.pid`)
          .bind(JSON.stringify(tids))
          .all()
      ).results
    : [];
  const by = new Map(tids.map((t) => [t, []]));
  for (const e of entries) by.get(e.tid)?.push(e);
  const counts = { open: 0, running: 0, done: 0, refunded: 0 };
  for (const r of c.results) {
    const k = Object.keys(STATES).find((x) => STATES[x] === r.state);
    if (k) counts[k] = r.n;
  }
  const list = p.list.map((x) => ({
    ...x,
    public: x.public === 1,
    pw: x.pw === 1,
    state: x.state === 'started' ? 'running' : x.state,
    outcome: outcomeOf(x.outcome),
    stuck: (x.state === 'open' || x.state === 'started') && cx.now > x.deadline,
    escrow: by.get(x.tid).filter((e) => e.st === 'paid' || e.st === 'in').reduce((t, e) => t + e.amt * e.held, 0),
    entries: by.get(x.tid),
  }));
  return ok({ list, next: p.next, counts });
}

// POST rooms/refund {tid, reason, op} -> {again, state}
export async function refundRoom(cx) {
  const b = cx.body;
  if (typeof b.tid !== 'string' || !TID_RE.test(b.tid)) throw bad('tid', 'No such room.');
  const op = opOf(b);
  const reason = textOf(b.reason, 'reason', 1, 120);
  const tok = newTok();
  const db = cx.env.DB;
  const outcome = JSON.stringify({ win_team: -1, prize_each: 0, winners: [], why: 'admin' });
  // ?5 tid, ?6 reason, ?7 outcome
  const P = [op, tok, cx.now, cx.session.user, b.tid, reason, outcome];
  const res = await change(
    db,
    [
      stmt(db, `INSERT INTO admin_log (at, user, action, target, detail, reason, op, tok)
        SELECT ?3, ?4, 'room_refund', c.tid, json_object('room', c.name, 'code', c.code, 'fee', c.fee,
            'state', json_object('before', CASE c.state WHEN 'started' THEN 'running' ELSE c.state END, 'after', 'refunded'),
            'players', (SELECT COUNT(*) FROM entries WHERE tid = c.tid AND st IN ('paid', 'in') AND held = 1),
            'coins_back', (SELECT COALESCE(SUM(amt * held), 0) FROM entries WHERE tid = c.tid AND st IN ('paid', 'in'))), ?6, ?1, ?2
        FROM challenges c WHERE c.tid = ?5 AND c.state IN ('open', 'started') AND ${NEW_OP}`, P),
      // the challenge's own gate, as settle.js's refunds have it: its op is this batch's token
      stmt(db, `UPDATE challenges SET state = 'refunded', ended = ?3, outcome = ?7, op = ?2
        WHERE tid = ?5 AND state IN ('open', 'started') AND ${GATED}`, P),
      ...refundTail(db, b.tid, tok, cx.now, LIVE, { cfg: await settings(cx.env, cx.now), kind: 'room_refund' }),
    ],
    op, tok, 'room_refund', b.tid,
  );
  const c = await db.prepare('SELECT state FROM challenges WHERE tid = ?1').bind(b.tid).first();
  if (!c) throw new HttpError(404, 'none', { msg: 'No such room.' });
  if (res.state === 'no') {
    throw new HttpError(409, 'state', { state: c.state, msg: `This room is not open or running any more (${c.state === 'done' ? 'paid out' : c.state}).` });
  }
  return ok({ again: res.state === 'again', state: c.state });
}
