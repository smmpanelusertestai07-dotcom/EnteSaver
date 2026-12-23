// RESTORE AFTER A REINSTALL (SERVER.txt; the contract's part D). The phone keeps its account key in
// app storage, which a reinstall wipes. Before that, it leaves the key here, encrypted with a key
// only that phone can make again (both derived from the phone's own install-independent id), under
// a look-up id `dev` derived from the same id. After a reinstall the phone asks for its blob by
// `dev`, decrypts it and is the same account again. The server never sees anything it could use:
//   - the blob is opaque (only its shape and size are checked) and is never logged;
//   - `dev` is 256 bits the server cannot link to a phone; find answers only {blob} (no account
//     id, no name), and the same 404 "none" for "no such dev" and "its account is closed";
//   - find is unsigned (a fresh install has no key yet), so it is limited per IP and IST day like
//     new accounts are (only a keyed hash of the IP with the day is kept, under a counter of its
//     own: src/iphash.js; the cron deletes it; without the Worker secret IP_KEY find answers 500);
//   - one row per phone (dev) and one per account (pid): a save replaces the account's older row
//     and takes over the phone's row; a recovery that closes an account deletes its row; forget
//     (DELETE MY DATA) deletes it.
//
//   POST /v1/restore/save   (signed) {dev: 64 hex, blob: base64 <= 8192 chars} -> {}
//   POST /v1/restore/find   (unsigned) {dev} -> {blob} | 404 "none" | 429 "rate"
//   POST /v1/restore/forget (signed) {} -> {}
import { authenticate } from './auth.js';
import { RESTORE_BLOB_MAX, RESTORE_FINDS_PER_IP } from './config.js';
import { HttpError, bad, ok, parseJson } from './http.js';
import { ipDayHash } from './iphash.js';
import { B64_RE, istDay, randomHex } from './util.js';

const DEV_RE = /^[0-9a-f]{64}$/;

const isDev = (v) => typeof v === 'string' && DEV_RE.test(v);
const isBlob = (v) => typeof v === 'string' && v.length >= 4 && v.length <= RESTORE_BLOB_MAX && B64_RE.test(v);

export async function restoreSave(cx) {
  const b = parseJson(cx.raw);
  if (!isDev(b.dev) || !isBlob(b.blob)) throw bad();
  const acct = await authenticate(cx);
  const db = cx.env.DB;
  await db.batch([
    db.prepare('DELETE FROM restores WHERE pid = ?1 AND dev != ?2').bind(acct.id, b.dev),
    db
      .prepare(`INSERT INTO restores (dev, pid, blob, at) VALUES (?2, ?1, ?3, ?4)
        ON CONFLICT (dev) DO UPDATE SET pid = excluded.pid, blob = excluded.blob, at = excluded.at`)
      .bind(acct.id, b.dev, b.blob, cx.now),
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
  const op = `restore ${randomHex(16)}`; // (whose row it is stands before the token: src/iphash.js)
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
  await cx.env.DB.prepare('DELETE FROM restores WHERE pid = ?1').bind(acct.id).run();
  return ok({}, cx.now);
}
