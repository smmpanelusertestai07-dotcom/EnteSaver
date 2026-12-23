// RESTORE AFTER A REINSTALL (SERVER.txt; the contract's part D). A reinstall wipes the app's storage:
// the account's key and the player's progress. Before that, the phone leaves a copy of the progress
// here (name, look, level and counts; never the key), encrypted with a key only that phone can make
// again, under a look-up id `dev`; both come from the phone's own install-independent id. After a
// reinstall the phone makes a new key, so it is a new account with a new player ID: it asks for its
// blob by `dev`, decrypts it, and the new profile takes name, look, level and counts from it. The
// coins stay with the old player ID until its recovery code moves them (POST /v1/recover). The server
// never sees anything it could use:
//   - the blob is opaque (only its shape and size are checked) and is never logged;
//   - `dev` is 256 bits the server cannot link to a phone; find answers only {blob} (no account
//     id, no name), and the same 404 "none" for "no such dev" and "its account is closed";
//   - find is unsigned (a fresh install has no key yet), so it is limited per IP and IST day
//     (RESTORE_FINDS_PER_IP; only a keyed hash of the IP with the day is kept, under a counter of
//     its own: src/iphash.js; the cron deletes it; without the Worker secret IP_KEY find answers 500);
//   - one row per phone (dev) and one per account (pid): a save replaces the account's older row
//     and takes over the phone's row; a recovery that closes an account deletes its row; forget
//     (DELETE MY DATA) deletes it.
//
// WHICH ACCOUNTS A PHONE HAS HAD (table phones, migration 0025). A reinstall makes a new account, so
// the coins of the one before stay behind: this is what shows that the two were on one phone. A save
// writes the phone's code (src/iphash.js phoneCode: a keyed code of dev, never dev itself), the
// account, and the first and the last day; at most PHONES_MAX phones an account, its first ones. No
// call tells it to anybody. RESTORE COINS leaves the rows; forget deletes every row of the phones this
// account, or one whose coins moved to it, was on (the phone is then one the server has never seen);
// the panel's DELETE deletes the account's. Without the secret IP_KEY nothing of it is written.
//
//   POST /v1/restore/save   (signed) {dev: 64 hex, blob: base64 <= 8192 chars} -> {}
//   POST /v1/restore/find   (unsigned) {dev} -> {blob} | 404 "none" | 429 "rate"
//   POST /v1/restore/forget (signed) {} -> {}
import { authenticate } from './auth.js';
import { DAY, PHONES_MAX, RESTORE_BLOB_MAX, RESTORE_FINDS_PER_IP } from './config.js';
import { HttpError, bad, ok, parseJson } from './http.js';
import { ipDayHash, phoneCode } from './iphash.js';
import { WAS } from './support.js';
import { B64_RE, istDay, randomHex } from './util.js';

const DEV_RE = /^[0-9a-f]{64}$/;

const isDev = (v) => typeof v === 'string' && DEV_RE.test(v);
const isBlob = (v) => typeof v === 'string' && v.length >= 4 && v.length <= RESTORE_BLOB_MAX && B64_RE.test(v);

// The account on this phone: a new row while it has fewer than PHONES_MAX; one it has keeps its first
// day, and its last at most once a day.
const PHONE_SQL = `INSERT INTO phones (phone, pid, first, last) SELECT ?2, ?1, ?3, ?3
  WHERE EXISTS (SELECT 1 FROM phones WHERE phone = ?2 AND pid = ?1) OR (SELECT COUNT(*) FROM phones WHERE pid = ?1) < ?4
  ON CONFLICT (phone, pid) DO UPDATE SET last = excluded.last WHERE excluded.last - phones.last >= ?5`;

export async function restoreSave(cx) {
  const b = parseJson(cx.raw);
  if (!isDev(b.dev) || !isBlob(b.blob)) throw bad();
  const acct = await authenticate(cx);
  const phone = await phoneCode(cx.env, b.dev);
  const db = cx.env.DB;
  await db.batch([
    db.prepare('DELETE FROM restores WHERE pid = ?1 AND dev != ?2').bind(acct.id, b.dev),
    db
      .prepare(`INSERT INTO restores (dev, pid, blob, at) VALUES (?2, ?1, ?3, ?4)
        ON CONFLICT (dev) DO UPDATE SET pid = excluded.pid, blob = excluded.blob, at = excluded.at`)
      .bind(acct.id, b.dev, b.blob, cx.now),
    ...(phone ? [db.prepare(PHONE_SQL).bind(acct.id, phone, cx.now, PHONES_MAX, DAY)] : []),
  ]);
  return ok({}, cx.now);
}

// One batch: the IP's counter goes up (or not, at the limit: 429 "rate", nothing read), then the
// blob of an open account is read only where this call's token was stamped on the counter.
export async function restoreFind(cx) {
  const b = parseJson(cx.raw);
  if (!isDev(b.dev)) throw bad();
  const ip = cx.req.headers.get('cf-connecting-ip') || 'none';
  const h = await ipDayHash(cx.env, 'restore', ip, cx.now);
  const op = `restore ${randomHex(16)}`; // (whose count it is: src/iphash.js)
  const db = cx.env.DB;
  const r = await db.batch([
    db
      .prepare(`INSERT INTO ip_days (h, day, n, op) VALUES (?1, ?2, 1, ?3)
        ON CONFLICT (h) DO UPDATE SET n = n + 1, op = excluded.op WHERE ip_days.n < ?4`)
      .bind(h, istDay(cx.now), op, RESTORE_FINDS_PER_IP),
    db
      .prepare(`SELECT r.blob FROM restores r JOIN accounts a ON a.id = r.pid
        WHERE r.dev = ?1 AND a.closed = 0 AND EXISTS (SELECT 1 FROM ip_days WHERE h = ?2 AND op = ?3)`)
      .bind(b.dev, h, op),
  ]);
  if (r[0].meta.changes !== 1) throw new HttpError(429, 'rate');
  const row = r[1].results[0];
  if (!row) throw new HttpError(404, 'none');
  return ok({ blob: row.blob }, cx.now);
}

export async function restoreForget(cx) {
  parseJson(cx.raw);
  const acct = await authenticate(cx);
  await cx.env.DB.batch(
    ['DELETE FROM restores WHERE pid = ?1', `DELETE FROM phones WHERE phone IN (SELECT phone FROM phones WHERE pid IN ${WAS('?1')})`].map((sql) =>
      cx.env.DB.prepare(sql).bind(acct.id),
    ),
  );
  return ok({}, cx.now);
}
