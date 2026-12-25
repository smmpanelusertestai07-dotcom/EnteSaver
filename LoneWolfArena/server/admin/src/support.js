// SUPPORT (the pages #/support and #/ticket/<id>): what the players wrote to the team from the game
// (README.txt SUPPORT; ../../src/support.js), the one who waits longest first; one ticket with its
// talk, its player and the order, withdrawal or room it is about; and what the team does with it: an
// ANSWER (which may close it in the same step) and CLOSE. Both are guarded changes (db.js) with one
// admin_log row each (support_answer, support_close; the target is the player's id): it says which
// ticket, never the words, which only the ticket keeps. Both are taken only while the talk is still
// the one the page showed (`seen`: its newest message): what another admin answered or the player
// wrote meanwhile is read first, so two admins never send two answers by accident. The player reads
// THE TEAM: who answered stays here. Before migration 0022 the reads answer {off: true}.
import { HttpError, ok } from './http.js';
import { GATED, NEW_OP, OID_RE, PAGE, TID_RE, WID_RE, bad, change, cursorOf, inrOf, newTok, opOf, page, stmt } from './db.js';
import { Where, ordersPage } from './books.js';
import { courseOf } from './withdrawals.js';
import { supportTables } from './runtime.js';
import { DAY } from '../../src/config.js';
import { settings } from '../../src/settings.js';
import { AUTO_CLOSE_D, KEEP_D, TOPICS, cleanWords, supportOn } from '../../src/support.js';
import { isInt } from '../../src/util.js';

export const ANSWER_MAX = 800;      // characters of one answer
export const TALK_SHOWN = 200;      // one ticket's messages the page shows, the newest
export const OTHERS_SHOWN = 10;     // ... and the player's other tickets, the newest
const PREVIEW = 200;                // characters of the newest message in the list

const VIEWS = { waiting: 'open', answered: 'answered', closed: 'closed' };

// READY ANSWERS: words to start an answer with (the page puts them into the box, where the admin
// changes them; nothing is sent by itself). topics: the tickets they are offered first for; note:
// what the admin should know before he sends it. They name the game's pages as the game does.
export const READY = Object.freeze([
  {
    key: 'coins_wait', title: 'COINS NOT THERE YET', topics: ['payment'],
    text: 'Thank you for writing. A UPI payment sometimes needs a while before we hear of it. The game checks your order by itself for 24 hours: once the payment is found, your coins are added, and TRANSACTIONS on the COINS page shows it.\n\nPlease do not pay again for the same coins. If the money has left your bank, send us here the UTR number your UPI app shows for the payment: you get the coins or your money back within 7 days.',
  },
  {
    key: 'order_paid', title: 'ORDER FOUND, COINS ADDED', topics: ['payment'],
    text: 'We found your payment, and the coins of this order are in your account now. You can see them on the COINS page under TRANSACTIONS. Thank you for waiting, and sorry for the trouble.',
    note: 'Send it once the order reads PAID. Not yet? CREDIT THIS ORDER on its page first.',
  },
  {
    key: 'wd_way', title: 'WITHDRAWAL ON ITS WAY', topics: ['withdraw'],
    text: 'Your withdrawal is on its way. We check each request and pay it by hand to the UPI ID you gave, so it can take up to 7 days. TRANSACTIONS on the COINS page shows PAID once it is sent. If we cannot pay it, your diamonds come back to your account.',
  },
  {
    key: 'wd_upi', title: 'WRONG UPI ID OR NAME', topics: ['withdraw'],
    text: 'We could not pay your withdrawal: the UPI ID you gave, or the name on it, is not right. Your diamonds are back in your account. Please check your UPI ID in your UPI app, then ask again on the WITHDRAW page. Give only a UPI ID of your own.',
    note: 'REJECT the withdrawal first: only then are the DIAMONDS back.',
  },
  {
    key: 'room_back', title: 'ROOM FEE GIVEN BACK', topics: ['room'],
    text: 'We looked at your room. It did not end as it should, so your entry fee is back in your account: TRANSACTIONS on the COINS page shows it. Sorry for the trouble, and good luck in your next match.',
    note: 'FORCE REFUND the room first, if its fees are still held.',
  },
  {
    key: 'recovery', title: 'HOW TO USE THE RECOVERY CODE', topics: ['account'],
    text: 'To bring your coins and diamonds to a new phone: open COINS on the new phone and tap RESTORE COINS. Type the recovery code you wrote down: 12 letters, like ABCD-EFGH-JKLM. Your coins and diamonds then move to the new phone, and the account on the old phone closes.\n\nNo code written down? As long as you have the old phone, open COINS there and tap GET A NEW CODE.\n\nNever send your code to anyone, not even to us: whoever has it can take your coins. Type it only into RESTORE COINS.',
  },
  {
    key: 'update', title: 'UPDATE THE GAME', topics: ['bug', 'other'],
    text: 'Your game is an older version, and what you describe is put right in the newest one. Please get the update from our website and install it over the game you have. Do not delete the old one first: then your account, your coins and your settings stay.',
  },
  {
    key: 'bug', title: 'BUG NOTED, THANK YOU', topics: ['bug'],
    text: 'Thank you for telling us. We have noted this bug and are looking into it. If it happens again, please write here what you did just before it, on which map or page, and at what time: that helps us to find it faster.',
  },
  {
    key: 'delete', title: 'ACCOUNT DELETION', topics: ['privacy', 'account'],
    text: 'As you asked, we delete your account. Do you still have diamonds? Withdraw them first: we delete it only after they are paid. Then your coins, your recovery code and these messages are gone, and nobody can bring them back. The records of payments, coins, rooms, matches, bans and reports stay, for fairness and our books.\n\nWe do it one day after this answer. If you have changed your mind, write here before that. After that tap DELETE MY DATA in SETTINGS, ACCOUNT: it clears your phone.',
    note: 'Send it first, and press DELETE on the PLAYER page a day later: a deleted account takes its tickets along, so the player could not read it any more. Pay a waiting withdrawal first: DELETE rejects it and writes its diamonds off.',
  },
  {
    key: 'one_ticket', title: 'PLEASE USE ONE TICKET', topics: [],
    text: 'You have more than one ticket about the same thing. Please write everything in one of them: then one person sees it all and can help you faster. We close this one and answer you in the other.',
  },
]);

const readyFor = (topic) => {
  const [first, rest] = [READY.filter((r) => r.topics.includes(topic)), READY.filter((r) => !r.topics.includes(topic))];
  return [...first, ...rest].map(({ key, title, text, note }) => ({ key, title, text, note: note ?? '' }));
};

function idOf(v) {
  if (!isInt(v, 1, Number.MAX_SAFE_INTEGER)) throw bad('id', 'No such ticket.');
  return v;
}

// GET support?view=waiting|answered|closed&topic=&after= -> {on (the setting `support`), counts
// {waiting, answered} (the first page only, else null), list, next}: waiting: the longest wait first;
// answered and closed: the newest first. A row: {id, pid, name (null: no such account), topic, ref,
// state, at, since (waiting: since when he waits; else when it was answered or closed), unread (he has
// not read the answer), closed_by ('': by itself), msgs (how many), who and text (the newest
// message, its first PREVIEW characters)}. {off: true} before migration 0022.
export async function support(cx) {
  const s = cx.url.searchParams;
  const view = s.get('view') || 'waiting';
  if (!Object.hasOwn(VIEWS, view)) throw bad('view', 'No such view.');
  const topic = s.get('topic') || '';
  if (topic && !TOPICS.includes(topic)) throw bad('topic', 'No such topic.');
  const after = cursorOf(s.get('after'), true);
  if (after && !/^[0-9]{1,16}$/.test(after.key)) throw bad('cursor', 'Reload the page.');
  const db = cx.env.DB;
  if (!(await supportTables(db))) return ok({ off: true });
  const [than, dir] = view === 'waiting' ? ['>', 'ASC'] : ['<', 'DESC'];
  const w = new Where();
  w.add('t.state = $1', VIEWS[view]);
  if (topic) w.add('t.topic = $1', topic);
  if (after) w.add(`(t.since ${than} $1 OR (t.since = $1 AND t.id ${than} $2))`, after.n, Number(after.key));
  const reads = [
    db
      .prepare(`SELECT t.id, t.pid, a.name, t.topic, t.ref, t.state, t.at, t.since, t.unread, t.closed_by, m.who, substr(m.words, 1, ${PREVIEW}) AS text,
          (SELECT COUNT(*) FROM support_msgs WHERE ticket = t.id) AS msgs
        FROM support_tickets t LEFT JOIN accounts a ON a.id = t.pid
          LEFT JOIN support_msgs m ON m.n = (SELECT MAX(n) FROM support_msgs WHERE ticket = t.id)
        WHERE ${w.sql} ORDER BY t.since ${dir}, t.id ${dir} LIMIT ${PAGE + 1}`)
      .bind(...w.params),
  ];
  if (!after) reads.push(db.prepare("SELECT COALESCE(SUM(state = 'open'), 0) AS waiting, COUNT(*) AS n FROM support_tickets WHERE state IN ('open', 'answered')"));
  const [r, cfg] = await Promise.all([db.batch(reads), settings(cx.env, cx.now)]);
  const p = page(r[0].results.map((x) => ({ ...x, name: x.name ?? null, unread: x.unread > 0 })), (x) => `${x.since}.${x.id}`);
  const c = after ? null : r[1].results[0];
  return ok({ ...p, on: supportOn(cfg), counts: c && { waiting: c.waiting, answered: c.n - c.waiting } });
}

// The bans of his that hold now (?2: unix s), as the page REPORT reads them (reports.js): the end of
// the longest automatic one and of the owner's longest (0: for good; null: none).
const BANS = `(SELECT until FROM match_actions WHERE account = a.id AND level > 0 AND lifted = 0 AND (until = 0 OR until > ?2)
    ORDER BY until = 0 DESC, until DESC LIMIT 1) AS auto_ban,
  (SELECT until FROM player_bans WHERE account = a.id AND lifted = 0 AND (until = 0 OR until > ?2)
    ORDER BY until = 0 DESC, until DESC LIMIT 1) AS owner_ban`;

const stateOf = (a) => (a.closed ? (a.blocked ? 'blocked' : 'moved') : 'open');

const whyOf = (t) => {
  try {
    return JSON.parse(t)?.why ?? '';
  } catch {
    return '';
  }
};

// What a ticket is about, as it stands now (its ref was checked when he wrote: src/support.js):
// {kind: order, state, reason (in the words its player reads), coins, inr, utr, created, paid_at},
// {kind: withdrawal, state, amount, created, done_at, note, by, and its course (withdrawals.js)} or
// {kind: room, state, name, code, fee, size, created, ended, why (it ended without a winner), and his
// entry: st, prize ('' and 0 when it is not found)}, each with its ref; {kind, ref, gone: true} when it
// is not there any more; null without a ref.
// A cup (its id looks like a room's), and how he did in it; null: there is none (or no table of the cups yet).
async function cupAbout(db, ref, pid) {
  try {
    const c = await db
      .prepare(`SELECT c.name, c.kind, c.state, c.why, c.entry, c.start, c.ended, p.st, p.why AS his, p.place, p.prize FROM cups c LEFT JOIN cup_players p
        ON p.cid = c.cid AND (p.pid = ?2 OR (SELECT moved_to FROM accounts WHERE id = p.pid) = ?2) WHERE c.cid = ?1`)
      .bind(ref, pid)
      .first();
    return c && {
      kind: 'cup', ref, name: c.name, cup: c.kind, state: c.state, why: c.why, entry: c.entry, start: c.start, ended: c.ended,
      st: c.st ?? '', his: c.his ?? '', place: c.place ?? 0, prize: c.prize ?? 0,
    };
  } catch (e) {
    if (/no such table/i.test(String(e && e.message))) return null;
    throw e;
  }
}

async function aboutOf(cx, { ref, pid }) {
  const db = cx.env.DB;
  if (OID_RE.test(ref)) {
    const o = (await ordersPage(db, cx.now, { text: ref })).list[0];
    if (!o) return { kind: 'order', ref, gone: true };
    return { kind: 'order', ref, state: o.state, reason: o.reason, coins: o.coins, inr: o.inr, utr: o.utr, created: o.created, paid_at: o.paid_at };
  }
  if (WID_RE.test(ref)) {
    const w = await db
      .prepare(`SELECT amount, state, created, done_at, note, by, claimed_at, claimed_by, auto_return, bounced_at, bounced_by
        FROM withdrawals WHERE wid = ?1`)
      .bind(ref)
      .first();
    if (!w) return { kind: 'withdrawal', ref, gone: true };
    return { kind: 'withdrawal', ref, amount: w.amount, state: w.state, created: w.created, done_at: w.done_at, note: w.note, by: w.by, ...courseOf(w) };
  }
  if (TID_RE.test(ref)) {
    // (his entry may be the one of the account a recovery code moved him from)
    const c = await db
      .prepare(`SELECT c.name, c.code, c.fee, c.size, c.state, c.created, c.ended, c.outcome, e.st, e.prize FROM challenges c LEFT JOIN entries e
        ON e.tid = c.tid AND (e.pid = ?2 OR (SELECT moved_to FROM accounts WHERE id = e.pid) = ?2) WHERE c.tid = ?1`)
      .bind(ref, pid)
      .first();
    if (!c) return (await cupAbout(db, ref, pid)) ?? { kind: 'room', ref, gone: true };
    return {
      kind: 'room', ref, state: c.state === 'started' ? 'running' : c.state, name: c.name, code: c.code, fee: c.fee, size: c.size,
      created: c.created, ended: c.ended, why: whyOf(c.outcome), st: c.st ?? '', prize: c.prize ?? 0,
    };
  }
  return null;
}

// GET ticket?id= -> everything about one ticket: {on, ticket {id, pid, topic, state, at, since,
// unread (answers he has not read), ver and device (his game's version code and his phone, as his
// newest message said), closed_by, closes_at (answered: when it closes by itself), deleted_at
// (closed: when it is deleted)}, msgs (its newest TALK_SHOWN, the oldest first: {n, who, admin, at,
// text}), older (how many more there are), seen (the newest one's n: an answer sends it back),
// player ({id, name, ver, created, seen, state, deposit, winning, bought_inr, moved_to, auto_ban, owner_ban};
// moved_to: the account a recovery code moved him to; null: no such account), about (aboutOf), others
// (his OTHERS_SHOWN other tickets, the newest change first), waiting (how many tickets wait, for the
// menu), next (the one of the others that waits longest; 0: none), max (ANSWER_MAX), ready (READY,
// those for its topic first)}. {off: true} before migration 0022; 404 "none".
export async function ticket(cx) {
  const id = idOf(Number(cx.url.searchParams.get('id')));
  const db = cx.env.DB;
  if (!(await supportTables(db))) return ok({ off: true });
  const t = await db.prepare('SELECT * FROM support_tickets WHERE id = ?1').bind(id).first();
  if (!t) throw new HttpError(404, 'none', { msg: 'No such ticket. A ticket goes with its account, and 90 days after it was closed.' });
  const [r, about, cfg] = await Promise.all([
    db.batch([
      db.prepare(`SELECT n, who, admin, at, words AS text FROM support_msgs WHERE ticket = ?1 ORDER BY n DESC LIMIT ${TALK_SHOWN}`).bind(id),
      db.prepare('SELECT COUNT(*) AS n FROM support_msgs WHERE ticket = ?1').bind(id),
      db
        .prepare(`SELECT a.id, a.name, a.ver, a.created, a.seen, a.closed, a.blocked, a.moved_to, a.coins, a.win_coins, a.bought_paise, ${BANS}
          FROM accounts a WHERE a.id = ?1`)
        .bind(t.pid, Math.floor(cx.now / 1000)),
      db.prepare(`SELECT id, topic, state, upd FROM support_tickets WHERE pid = ?1 AND id <> ?2 ORDER BY upd DESC, id DESC LIMIT ${OTHERS_SHOWN}`).bind(t.pid, id),
      db
        .prepare(`SELECT COUNT(*) AS n, COALESCE((SELECT id FROM support_tickets WHERE state = 'open' AND id <> ?1 ORDER BY since, id LIMIT 1), 0) AS next
          FROM support_tickets WHERE state = 'open'`)
        .bind(id),
    ]),
    aboutOf(cx, t),
    settings(cx.env, cx.now),
  ]);
  const msgs = r[0].results.reverse();
  const a = r[2].results[0];
  return ok({
    on: supportOn(cfg),
    ticket: {
      id: t.id, pid: t.pid, topic: t.topic, state: t.state, at: t.at, since: t.since, unread: t.unread, ver: t.ver, device: t.device, closed_by: t.closed_by,
      closes_at: t.state === 'answered' ? t.since + AUTO_CLOSE_D * DAY : 0, deleted_at: t.state === 'closed' ? t.since + KEEP_D * DAY : 0,
    },
    msgs,
    older: r[1].results[0].n - msgs.length,
    seen: msgs.at(-1)?.n ?? 0,
    player: a
      ? {
          id: a.id, name: a.name, ver: a.ver, created: a.created, seen: a.seen, state: stateOf(a), deposit: a.coins - a.win_coins, winning: a.win_coins,
          bought_inr: inrOf(a.bought_paise), moved_to: a.moved_to, auto_ban: a.auto_ban, owner_ban: a.owner_ban,
        }
      : null,
    about,
    others: r[3].results,
    waiting: r[4].results[0].n,
    next: r[4].results[0].next,
    max: ANSWER_MAX,
    ready: readyFor(t.topic),
  });
}

// The gate of both changes (?5 the ticket, ?6 the newest message the page showed): it is not closed,
// and nothing was written in it since.
const CURRENT = "t.id = ?5 AND t.state <> 'closed' AND (SELECT MAX(n) FROM support_msgs WHERE ticket = t.id) = ?6";
const LOG = (action, more) => `INSERT INTO admin_log (at, user, action, target, detail, reason, op, tok)
  SELECT ?3, ?4, '${action}', t.pid, json_object('name', (SELECT name FROM accounts WHERE id = t.pid), 'ticket', t.id, 'topic', t.topic${more}), '', ?1, ?2
  FROM support_tickets t WHERE ${CURRENT} AND ${NEW_OP}`;

// Runs one of them; the 409 "state" of a refused one says what came first (by: who).
async function decide(cx, id, statements, op, tok, action) {
  const db = cx.env.DB;
  const gone = () => new HttpError(404, 'none', { msg: 'No such ticket: it was deleted meanwhile. Nothing was sent.' });
  const t = (await supportTables(db)) && (await db.prepare('SELECT pid FROM support_tickets WHERE id = ?1').bind(id).first());
  if (!t) throw gone();
  const res = await change(db, statements, op, tok, action, t.pid);
  if (res.state !== 'no') return res.state === 'again';
  const now = await db
    .prepare('SELECT t.state, t.closed_by, m.who, m.admin FROM support_tickets t LEFT JOIN support_msgs m ON m.ticket = t.id WHERE t.id = ?1 ORDER BY m.n DESC LIMIT 1')
    .bind(id)
    .first();
  if (!now) throw gone();
  if (now.state === 'closed') {
    throw new HttpError(409, 'state', { by: now.closed_by, msg: `Nothing was sent: this ticket is closed already${now.closed_by ? ` (by ${now.closed_by})` : ''}.` });
  }
  if (now.who === 'team') throw new HttpError(409, 'state', { by: now.admin, msg: `Nothing was sent: ${now.admin} answered meanwhile. Read that answer first.` });
  throw new HttpError(409, 'state', { by: '', msg: 'Nothing was sent: the player wrote again meanwhile. Read it first.' });
}

function seenOf(b) {
  if (!isInt(b.seen, 1, Number.MAX_SAFE_INTEGER)) throw bad('seen', 'Reload the page and try again.');
  return b.seen;
}

// POST support/answer {id, text, close, seen, op} -> {again, state}: the team's answer: 1 to
// ANSWER_MAX characters as cleanWords leaves them (plain text with its line breaks); close: the ticket
// is closed in the same step. seen: the newest message the page showed. The player's lobby counts it
// as unread. 409 "state": closed, answered or written in since: nothing was sent.
export async function answerTicket(cx) {
  const b = cx.body;
  const id = idOf(b.id);
  const op = opOf(b);
  const text = cleanWords(b.text, 1, ANSWER_MAX);
  if (text === null) throw bad('text', `Write the answer: 1 to ${ANSWER_MAX} characters.`);
  if (typeof b.close !== 'boolean') throw bad('close', 'Close the ticket: yes or no.');
  const tok = newTok();
  // ?7 the text, ?8 close
  const P = [op, tok, cx.now, cx.session.user, id, seenOf(b), text, b.close ? 1 : 0];
  const s = (sql) => stmt(cx.env.DB, sql, P);
  const again = await decide(
    cx, id,
    [
      s(LOG('support_answer', ", 'closed', CASE WHEN ?8 = 1 THEN json('true') END")),
      s(`INSERT INTO support_msgs (ticket, who, admin, at, words) SELECT ?5, 'team', ?4, ?3, ?7 WHERE ${GATED}`),
      s(`UPDATE support_tickets SET state = CASE WHEN ?8 = 1 THEN 'closed' ELSE 'answered' END, closed_by = CASE WHEN ?8 = 1 THEN ?4 ELSE '' END,
        upd = ?3, since = ?3, unread = unread + 1, op = ?2 WHERE id = ?5 AND ${GATED}`),
    ],
    op, tok, 'support_answer',
  );
  return ok({ again, state: b.close ? 'closed' : 'answered' });
}

// POST support/close {id, seen, op} -> {again, state}: closes the ticket without a word. 409 "state"
// as above.
export async function closeTicket(cx) {
  const b = cx.body;
  const id = idOf(b.id);
  const op = opOf(b);
  const tok = newTok();
  const P = [op, tok, cx.now, cx.session.user, id, seenOf(b)];
  const s = (sql) => stmt(cx.env.DB, sql, P);
  const again = await decide(
    cx, id,
    [
      s(LOG('support_close', ", 'answered', json(CASE WHEN t.state = 'answered' THEN 'true' ELSE 'false' END)")),
      s(`UPDATE support_tickets SET state = 'closed', closed_by = ?4, upd = ?3, since = ?3, op = ?2 WHERE id = ?5 AND ${GATED}`),
    ],
    op, tok, 'support_close',
  );
  return ok({ again, state: 'closed' });
}

// HOME (home.js) and the menu: {n (tickets that wait), since (the longest wait)}; null before 0022.
export async function supportWaiting(db) {
  try {
    return await db.prepare("SELECT COUNT(*) AS n, COALESCE(MIN(since), 0) AS since FROM support_tickets WHERE state = 'open'").first();
  } catch (e) {
    if (/no such table/i.test(String(e && e.message))) return null;
    throw e;
  }
}
