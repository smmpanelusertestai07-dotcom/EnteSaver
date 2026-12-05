// WITHDRAWALS: the requests (filter by state) and the owner's answer to one: PAID ('paid', an
// optional note such as the bank reference) or REJECT ('rejected', a reason; the coins go back to
// the player's WINNING wallet in the same batch, a withdraw_back row the player reads as
// "Withdrawal rejected: <reason>"). A guarded change: only a request still 'requested' is answered,
// once, whoever taps first.
import { HttpError, ok } from './http.js';
import { GATED, HOME, NEW_OP, PAGE, WID_RE, bad, change, cursorOf, inrOf, newTok, opOf, page, stmt, textOf } from './db.js';
import { Where } from './books.js';

const STATES = ['requested', 'paid', 'rejected'];

// GET withdrawals?state=requested|paid|rejected|all&after= -> {list, next, counts}. Waiting ones
// oldest first (paid in the order asked), the others newest first. Each one's bought_inr: the
// player's BOUGHT total now ("10.00"; null when the account is deleted), which a request needs to
// reach the setting withdraw_min_bought (a request made before that rule, or while it was 0, may
// have less).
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
  const [l, c] = await db.batch([
    db
      .prepare(`SELECT w.wid, w.pid, a.name, a.closed, a.blocked, a.bought_paise, w.upi, w.amount, w.state, w.created, w.done_at, w.note, w.by
        FROM withdrawals w LEFT JOIN accounts a ON a.id = w.pid WHERE ${w.sql} ORDER BY w.created ${dir}, w.wid ${dir} LIMIT ${PAGE + 1}`)
      .bind(...w.params),
    db.prepare('SELECT state, COUNT(*) AS n, COALESCE(SUM(amount), 0) AS coins FROM withdrawals GROUP BY state'),
  ]);
  const counts = Object.fromEntries(STATES.map((k) => [k, { n: 0, coins: 0 }]));
  for (const r of c.results) if (counts[r.state]) counts[r.state] = { n: r.n, coins: r.coins };
  const p = page(
    l.results.map((x) => ({
      wid: x.wid, pid: x.pid, name: x.name ?? null, player: x.name === null ? 'deleted' : x.closed ? (x.blocked ? 'blocked' : 'moved') : 'open',
      upi: x.upi, amount: x.amount, state: x.state, created: x.created, done_at: x.done_at, note: x.note, by: x.by,
      bought_inr: x.bought_paise === null ? null : inrOf(x.bought_paise),
    })),
    (x) => `${x.created}.${x.wid}`,
  );
  return ok({ ...p, counts });
}

// POST withdrawals/answer {wid, action: paid | rejected, note, op} -> {again, state, back_to}
//   paid: note optional (0..120); rejected: the reason required (1..120). A rejected request's coins
//   go back to WINNING of the account the player's coins are in now (db.js HOME: the account
//   itself, or the account a recovery moved it to since the request); back_to: that account (null
//   for paid). 409 "state" {state, by}: answered already (another tap or another admin); 409 "gone":
//   a rejection with no account left to take the coins; 404 "none".
export async function answer(cx) {
  const b = cx.body;
  if (typeof b.wid !== 'string' || !WID_RE.test(b.wid)) throw bad('wid', 'No such request.');
  if (b.action !== 'paid' && b.action !== 'rejected') throw bad('action', 'PAID or REJECT.');
  const op = opOf(b);
  const note = b.action === 'paid' ? textOf(b.note ?? '', 'note', 0, 120) : textOf(b.note, 'reason', 1, 120);
  const action = b.action === 'paid' ? 'withdrawal_paid' : 'withdrawal_rejected';
  const tok = newTok();
  const db = cx.env.DB;
  // ?5 wid, ?6 the new state, ?7 note
  const P = [op, tok, cx.now, cx.session.user, b.wid, b.action, note];
  const BACK = "?6 = 'rejected'";
  const home = HOME('(SELECT pid FROM withdrawals WHERE wid = ?5)');
  const res = await change(
    db,
    [
      stmt(db, `INSERT INTO admin_log (at, user, action, target, detail, reason, op, tok)
        SELECT ?3, ?4, CASE ?6 WHEN 'paid' THEN 'withdrawal_paid' ELSE 'withdrawal_rejected' END, w.wid,
            json_object('player', w.pid, 'name', a.name, 'upi', w.upi, 'amount', w.amount,
              'state', json_object('before', w.state, 'after', ?6),
              'back_to', CASE WHEN ${BACK} THEN h.id END,
              'winning', CASE WHEN ${BACK} THEN json_object('before', h.win_coins, 'after', h.win_coins + w.amount) END), ?7, ?1, ?2
        FROM withdrawals w LEFT JOIN accounts a ON a.id = w.pid LEFT JOIN accounts h ON h.id = ${home}
        WHERE w.wid = ?5 AND w.state = 'requested' AND (?6 = 'paid' OR h.id IS NOT NULL) AND ${NEW_OP}`, P),
      stmt(db, `UPDATE withdrawals SET state = ?6, note = ?7, by = ?4, done_at = ?3 WHERE wid = ?5 AND state = 'requested' AND ${GATED}`, P),
      stmt(db, `UPDATE accounts SET coins = coins + (SELECT amount FROM withdrawals WHERE wid = ?5),
          win_coins = win_coins + (SELECT amount FROM withdrawals WHERE wid = ?5)
        WHERE id = ${home} AND ${BACK} AND ${GATED}`, P),
      stmt(db, `INSERT INTO ledger (pid, d, w, kind, ref, at, bal, note)
        SELECT h.id, w.amount, w.amount, 'withdraw_back', w.wid, ?3, h.coins, ?7 FROM withdrawals w JOIN accounts h ON h.id = ${home}
        WHERE w.wid = ?5 AND ${BACK} AND ${GATED}`, P),
    ],
    op, tok, action, b.wid,
  );
  const now = await db
    .prepare("SELECT state, by, (SELECT json_extract(detail, '$.back_to') FROM admin_log WHERE op = ?2) AS back_to FROM withdrawals WHERE wid = ?1")
    .bind(b.wid, op)
    .first();
  if (!now) throw new HttpError(404, 'none', { msg: 'No such request.' });
  if (res.state === 'no') {
    if (now.state !== 'requested') {
      throw new HttpError(409, 'state', { state: now.state, by: now.by, msg: `This request was answered already (${now.state === 'paid' ? 'PAID' : 'REJECTED'} by ${now.by || 'someone'}).` });
    }
    throw new HttpError(409, 'gone', { msg: "The player's account is gone, so the diamonds cannot go back: mark it PAID if you paid it, or leave it." });
  }
  return ok({ again: res.state === 'again', state: now.state, back_to: now.back_to ?? null });
}
