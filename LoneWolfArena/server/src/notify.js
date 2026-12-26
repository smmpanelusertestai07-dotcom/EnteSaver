// THE INBOX (NOTES step N1a: migration 0018, the runtime setting `notes`, off by default).
//
// A note is a message to one player, kept NOTE_KEEP_D days. It is written inside the batch that
// made the change it tells of: an INSERT ... SELECT with that change's own FROM and WHERE (the
// statement of its ledger row where it has one), so it is written exactly when the change is, to
// exactly the players the change reached, and a refused or repeated change writes none. A note
// statement that fails rolls back the change it rides in: that is why the setting starts off, and
// why wa-admin turns it on only once the tables are there (admin/src/runtime.js).
//
// While `notes` is off every builder here returns [] (so every batch is exactly as without the
// INBOX), GET /v1/lobby has no `inbox`, and GET /v1/notes and POST /v1/notes/read answer 404 "off"
// (the game hides its INBOX). Where a hook puts its statement in a batch: never before a result the
// code reads by its index; after the last one when the code reads fixed indexes, just before the
// last when it reads the last (r.at(-1)), and in wa-admin last before change()'s own SELECT.
//
// Phone alerts (step N1b: push_devices, a sender) are not in this step: nothing fills push_devices
// yet, so every note is written with push 2 (no alert), and nothing is sent anywhere.
//
//   GET  /v1/notes?v=<version code> -> {notes, unread, n, c, keep_days}: the newest INBOX_N notes of
//        the caller's account (those since the account was made), and the messages to everybody
//        (note_casts, the panel's NOTIFY) showing now for that version code; each {id: "n<n>" or
//        "c<id>", kind, title, body ({n} filled), go, at, read}; unread at most UNREAD_MAX; n the
//        newest note's number and c the newest message's time (`at`: a message set for later gets
//        its id when it is made, so only its time orders it among those shown), which POST
//        /v1/notes/read takes.
//   POST /v1/notes/read {n, c} -> {unread}: every note up to n and message up to time c is read;
//        one row written whatever the count (note_prefs), never past the newest note nor now.
//   GET  /v1/lobby?v=..: adds inbox {unread, n, c} (inboxStatement, a bounded read: lobby polls
//        every 20 s).
//   The notes cron (NOTES_CRON, index.js): sweepNotes, the daily cleanup from CLEAN_HOUR_IST.
import { authenticate } from './auth.js';
import { IST_OFFSET } from './config.js';
import { HttpError, bad, ok, parseJson } from './http.js';
import { VERSION_MAX, cfgOf, settings } from './settings.js';

export const NOTES_TABLES = Object.freeze(['notes', 'push_devices', 'note_prefs', 'note_casts', 'push_runs']);
export const NOTE_KEEP_D = 30; // days a note is kept
export const CAST_AFTER_D = 30; // days a message to everybody is kept after it left the INBOX
export const DEVICE_STALE_D = 60; // days a phone (N1b) is kept without a word from it
export const CLOSED_DEVICE_D = 7; // days the phones of a closed account are kept
export const INBOX_N = 50; // notes and messages GET /v1/notes gives, each
export const UNREAD_MAX = 10; // the unread count stops here (the game shows "9+")
export const TITLE_MAX = 40;
export const BODY_MAX = 160;
export const ADMIN_WAIT_MS = 10 * 60 * 1000; // an alert of the admin's money change waits (N1b)
export const DORMANT_DROP_MS = 10 * 60 * 1000; // an alert no sender took in this time is dropped
export const CLEAN_HOUR_IST = 4; // the daily cleanup runs from 04:00 IST
export const CLEAN_PAGE = 500; // rows one cleanup statement deletes at most
export const NOTES_CRON = '3,8,13,18,23,28,33,38,43,48,53,58 * * * *';
const DAY_MS = 24 * 3600 * 1000;

// kind -> [title, text, go (the game page it opens), alert (N1b: may go to the phone)]. A text may
// hold {n}, the note's number, or, when that number is a time (minutes since 1970), {t}: India's clock then, and {t-5}: five
// minutes before. No UPI ID, link, price or game name in any of them.
export const KINDS = Object.freeze({
  paid: ['Coins added', 'Your payment went through: {n} coins are in your wallet.', 'coins', true],
  paid_short: ['Payment too small', 'Your payment was less than the price of one coin, so no coins were added. Ask SUPPORT for a refund, with the bank\'s UTR number.', 'tx', false],
  paid_back: ['Coins from an earlier payment', '{n} coins from a payment made before this account are now in your wallet.', 'coins', false],
  room_refund: ['Room fee back', 'A room did not take place: its fee of {n} coins is back in your wallet.', 'tx', true],
  room_out: ['Room started without you', 'A room started without you: your fee of {n} coins is back in your wallet.', 'tx', true],
  room_kicked: ['Removed from a room', 'The host removed you from a room: your fee of {n} coins is back in your wallet.', 'tx', true],
  room_start: ['Your room started', 'A room you joined has started. Open the game to play.', 'room', true],
  room_won: ['You won a room', '{n} diamonds from the room you won are in your wallet.', 'tx', true],
  room_lost: ['Room over', 'A room you played has ended. Its result is in your history.', 'tx', false],
  wd_late: ['Withdrawal returned', 'Your withdrawal was not paid in time: its {n} diamonds are back in your wallet.', 'tx', true],
  wd_paid: ['Withdrawal paid', 'Your withdrawal of {n} diamonds was paid.', 'tx', true],
  wd_back: ['Withdrawal returned', 'Your withdrawal was not paid: its {n} diamonds are back in your wallet.', 'tx', true],
  wd_bounced: ['Withdrawal returned', 'The payment of your withdrawal did not go through: its {n} diamonds are back in your wallet.', 'tx', true],
  gift: ['You got a gift', 'A player sent you {n} coins.', 'coins', true],
  moved_away: ['Account moved', 'Your recovery code was used on another phone and your coins moved there. Not you? Write to SUPPORT.', '', true],
  coins_add: ['Coins added', 'The team added {n} coins to your wallet.', 'coins', true],
  coins_minus: ['Coins taken back', 'The team took {n} coins from your wallet.', 'coins', true],
  diamonds_minus: ['Diamonds taken back', 'The team took {n} diamonds from your wallet.', 'tx', true],
  bonus_all: ['Coins from the team', 'The team gave every player {n} coins.', 'coins', false],
  cup_soon: ['Your cup begins at {t}', 'The check-in is open until {t-5}. Open the cup and press CHECK IN, or your place goes to the next player.', 'cup', true],
  cup_won: ['You won the cup', 'Well played: place 1 is yours. The cup shows how it went.', 'cup', true],
  cup_prize: ['You won a prize', 'Your place in the cup won {n} diamonds: they are in your wallet.', 'cup', true],
});

export const notesOn = (cfg) => cfg?.notes === true;

// 960 -> "9:30 PM": a minute since 1970, by India's clock
function clockText(min) {
  const m = (((min + IST_OFFSET / 60000) % 1440) + 1440) % 1440;
  const h = Math.floor(m / 60);
  return `${h % 12 || 12}:${String(m % 60).padStart(2, '0')} ${h < 12 ? 'AM' : 'PM'}`;
}

// A note's title or text with {n} and {t} filled.
export const render = (text, num) =>
  String(text).replaceAll('{n}', String(num)).replace(/\{t(-\d+)?\}/g, (_, d) => clockText(num + Number(d ?? 0)));

// noteRows(db, cfg, o): [] while `notes` is off; else one INSERT ... SELECT of notes rows:
//   kind    a KINDS key
//   from    the FROM of the statement it tells of (with its joins)
//   where   that statement's WHERE (and at most a narrower condition of the hook's own)
//   params  that statement's parameters (?1 .. ?k); the note's own follow them
//   pid     the SQL of the player it goes to, ref of its ref ('' none), num of its {n}
//   at      now (ms); wait: ms an alert waits (N1b); title: another title than its kind's
export function noteRows(db, cfg, o) {
  if (!notesOn(cfg)) return [];
  const k = KINDS[o.kind];
  if (!k) throw new Error(`no such note kind: ${o.kind}`);
  const p = o.params.length;
  const push = k[3] ? `CASE WHEN EXISTS (SELECT 1 FROM push_devices d WHERE d.pid = ${o.pid}) THEN 0 ELSE 2 END` : '2';
  const sql = `INSERT INTO notes (pid, kind, ref, num, title, body, go, at, push, next_at)
    SELECT ${o.pid}, ?${p + 1}, ${o.ref ?? "''"}, COALESCE(${o.num ?? '0'}, 0), ?${p + 2}, ?${p + 3}, ?${p + 4}, ?${p + 5}, ${push}, ?${p + 6}
    FROM ${o.from} WHERE ${o.where}`;
  return [db.prepare(sql).bind(...o.params, o.kind, o.title ?? k[0], k[1], o.go ?? k[2], o.at, o.at + (o.wait ?? 0))];
}

// The messages to everybody showing at ?2 (now) for version code ?3 (0: unknown, so none with a
// version bound).
const CASTS = `c.state != 'removed' AND c.at <= ?2 AND c.until_at > ?2
  AND (c.ver_min = 0 OR c.ver_min <= ?3) AND (c.ver_max = 0 OR (?3 > 0 AND c.ver_max >= ?3))`;
const CREATED = '(SELECT created FROM accounts WHERE id = ?1)';

// The lobby's third statement (?1 the account, ?2 now, ?3 the version code): every part reads a
// bounded number of rows (a COUNT over a LIMIT, a MAX on an index), as the lobby polls every 20 s.
export const INBOX_SQL = `SELECT MIN(${UNREAD_MAX},
    (SELECT COUNT(*) FROM (SELECT 1 FROM notes WHERE pid = ?1 AND n > COALESCE((SELECT read_n FROM note_prefs WHERE pid = ?1), 0)
      AND at >= ${CREATED} ORDER BY n DESC LIMIT ${UNREAD_MAX}))
  + (SELECT COUNT(*) FROM (SELECT 1 FROM note_casts c WHERE ${CASTS}
      AND c.at > COALESCE((SELECT cast_read FROM note_prefs WHERE pid = ?1), 0) ORDER BY c.at DESC LIMIT ${UNREAD_MAX}))) AS unread,
  COALESCE((SELECT MAX(n) FROM notes WHERE pid = ?1), 0) AS n,
  COALESCE((SELECT MAX(c.at) FROM note_casts c WHERE ${CASTS}), 0) AS c`;
export const inboxStatement = (db, pid, now, ver) => db.prepare(INBOX_SQL).bind(pid, now, ver);
export const inboxOf = (row) => ({ unread: row?.unread ?? 0, n: row?.n ?? 0, c: row?.c ?? 0 });

// A version code from a query string: a whole number from 1 to VERSION_MAX, else 0 (unknown).
export function verOf(s) {
  if (s === null || !/^[0-9]{1,7}$/.test(s)) return 0;
  const v = Number(s);
  return v >= 1 && v <= VERSION_MAX ? v : 0;
}

async function needOn(cx) {
  if (!notesOn(await cfgOf(cx))) throw new HttpError(404, 'off');
}

// (a room and a cup: which one)
const goOf = (go, ref) => (go === 'room' || go === 'cup' ? (ref ? `${go}:${ref}` : '') : go);

// GET /v1/notes?v=<version code>
export async function notesList(cx) {
  await needOn(cx);
  const ver = verOf(cx.url.searchParams.get('v'));
  const acct = await authenticate(cx);
  const db = cx.env.DB;
  const [own, casts, prefs] = await db.batch([
    db
      .prepare(`SELECT n, kind, ref, num, title, body, go, at FROM notes WHERE pid = ?1 AND at >= ${CREATED} ORDER BY n DESC LIMIT ${INBOX_N}`)
      .bind(acct.id),
    db.prepare(`SELECT id, kind, title, body, go, at FROM note_casts c WHERE ${CASTS} ORDER BY c.at DESC, c.id DESC LIMIT ${INBOX_N}`).bind(acct.id, cx.now, ver),
    db.prepare('SELECT read_n, cast_read FROM note_prefs WHERE pid = ?1').bind(acct.id),
  ]);
  const p = prefs.results[0] ?? { read_n: 0, cast_read: 0 };
  const notes = [
    ...own.results.map((x) => ({ id: `n${x.n}`, kind: x.kind, title: render(x.title, x.num), body: render(x.body, x.num), go: goOf(x.go, x.ref), at: x.at, read: x.n <= p.read_n })),
    ...casts.results.map((x) => ({ id: `c${x.id}`, kind: x.kind, title: x.title, body: x.body, go: x.go, at: x.at, read: x.at <= p.cast_read })),
  ].sort((a, b) => b.at - a.at || Number(b.id.slice(1)) - Number(a.id.slice(1)));
  const unread = Math.min(UNREAD_MAX, notes.filter((x) => !x.read).length);
  return ok({ notes, unread, n: own.results[0]?.n ?? 0, c: casts.results[0]?.at ?? 0, keep_days: NOTE_KEEP_D }, cx.now);
}

// POST /v1/notes/read {n, c}
export async function notesRead(cx) {
  await needOn(cx);
  const b = parseJson(cx.raw);
  const n = b.n ?? 0;
  const c = b.c ?? 0;
  if (!Number.isSafeInteger(n) || n < 0 || !Number.isSafeInteger(c) || c < 0) throw bad();
  const ver = verOf(cx.url.searchParams.get('v'));
  const acct = await authenticate(cx);
  const db = cx.env.DB;
  const r = await db.batch([
    db
      .prepare(`INSERT INTO note_prefs (pid, read_n, cast_read, updated)
        VALUES (?1, MIN(?2, (SELECT COALESCE(MAX(n), 0) FROM notes WHERE pid = ?1)), MIN(?3, ?4), ?4)
        ON CONFLICT (pid) DO UPDATE SET read_n = MAX(read_n, excluded.read_n), cast_read = MAX(cast_read, excluded.cast_read), updated = excluded.updated`)
      .bind(acct.id, n, c, cx.now),
    inboxStatement(db, acct.id, cx.now, ver),
  ]);
  return ok({ unread: inboxOf(r[1].results[0]).unread }, cx.now);
}

// The IST day of a moment as text ('YYYY-MM-DD': push_runs.cleaned_day) and its IST hour. (util.js
// istDay is the day's number: another value, so another name.)
export const istDayText = (ms) => new Date(ms + IST_OFFSET).toISOString().slice(0, 10);
export const istHour = (ms) => new Date(ms + IST_OFFSET).getUTCHours();

// THE NOTES CRON (NOTES_CRON; index.js scheduled): alerts nobody sent in DORMANT_DROP_MS are given up
// (push 4: no sender in this step), then, once a day from CLEAN_HOUR_IST IST, the cleanup: notes
// older than NOTE_KEEP_D days (the oldest n first: no index on `at`), messages to everybody gone
// from the INBOX for CAST_AFTER_D days, phones not seen for DEVICE_STALE_D days or of an account
// closed for CLOSED_DEVICE_D days, and the rows of a player with no account any more (an admin
// DELETE whose own cleanup failed). Each statement deletes at most CLEAN_PAGE rows; the day counts
// as done (push_runs.cleaned_day) only when none of them reached that, so a backlog goes on in the
// next run. It runs whatever `notes` says (rows written while it was on still leave on time);
// without migration 0018's tables it does nothing. Returns {expired, deleted, cleaned, missing}.
export async function sweepNotes(env, now) {
  const db = env.DB;
  const out = { expired: 0, deleted: 0, cleaned: false, missing: false };
  let runs;
  try {
    runs = await db.prepare('SELECT cleaned_day FROM push_runs WHERE k = 1').first();
  } catch (e) {
    if (/no such table/i.test(String(e?.message ?? e))) return { ...out, missing: true };
    throw e;
  }
  const r0 = await db.prepare('UPDATE notes SET push = 4 WHERE push = 0 AND next_at < ?1').bind(now - DORMANT_DROP_MS).run();
  out.expired = r0.meta.changes ?? 0;
  const day = istDayText(now);
  if (istHour(now) < CLEAN_HOUR_IST || runs?.cleaned_day === day) return out;
  const page = `LIMIT ${CLEAN_PAGE}`;
  const gone = (t, col) => `DELETE FROM ${t} WHERE rowid IN (SELECT x.rowid FROM ${t} x WHERE NOT EXISTS (SELECT 1 FROM accounts a WHERE a.id = x.${col}) ${page})`;
  const list = [
    db.prepare(`DELETE FROM notes WHERE n IN (SELECT n FROM (SELECT n, at FROM notes ORDER BY n ${page}) WHERE at < ?1)`).bind(now - NOTE_KEEP_D * DAY_MS),
    db.prepare(`DELETE FROM note_casts WHERE id IN (SELECT id FROM note_casts WHERE until_at < ?1 ORDER BY id ${page})`).bind(now - CAST_AFTER_D * DAY_MS),
    db.prepare(`DELETE FROM push_devices WHERE fid IN (SELECT fid FROM push_devices WHERE seen < ?1 ORDER BY seen ${page})`).bind(now - DEVICE_STALE_D * DAY_MS),
    db
      .prepare(`DELETE FROM push_devices WHERE fid IN (SELECT d.fid FROM push_devices d JOIN accounts a ON a.id = d.pid
        WHERE a.closed = 1 AND a.closed_at < ?1 ${page})`)
      .bind(now - CLOSED_DEVICE_D * DAY_MS),
    db.prepare(gone('notes', 'pid')),
    db.prepare(gone('push_devices', 'pid')),
    db.prepare(gone('note_prefs', 'pid')),
  ];
  const r = await db.batch(list);
  out.deleted = r.reduce((s, x) => s + (x.meta.changes ?? 0), 0);
  if (r.every((x) => (x.meta.changes ?? 0) < CLEAN_PAGE)) {
    await db.prepare('UPDATE push_runs SET cleaned_day = ?1 WHERE k = 1').bind(day).run();
    out.cleaned = true;
  }
  return out;
}

// The settings now, for a hook outside a request (pay.js credit, settle.js): settings() reads D1
// at most once every SETTINGS_TTL per isolate.
export const notesCfg = (env, now) => settings(env, now);
