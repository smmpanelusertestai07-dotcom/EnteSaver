// What a host sends wa-api (design/MATCH_SERVER.txt, RESULTS and HOSTS AND STORAGE), the same for
// both hosts: a room's result and its tampering kicks as reports, POST /v1/match/report signed with
// the host's own key (sign.js HOST_KEY), each kept in the host's outbox, in its own storage, until
// wa-api has answered it. Every report carries an id wa-api applies once (a room's result:
// "<room>:r"; a slot's tampering kick, at most one a slot: "<room>:t:<slot>"), so a report sent
// again after a restart or a lost answer changes nothing.
import { signedJson } from './sign.js';

export const REPORT_PATH = '/v1/match/report';

export const OUTBOX = {
  FIRST_MS: 30000,          // a report that did not go is tried again after 30 s ...
  SOON_MS: 60000,           // ... then every minute, 30 times (a paid room waits no longer than that for
  SOON_TRIES: 30,           //     its result: PAID ROOMS) ...
  MAX_MS: 6 * 3600000,      // ... then after 2, 4, 8 ... minutes, up to every 6 hours
  KEEP_MS: 3 * 86400000,    // and given up 3 days after it was made (logged)
  TIMEOUT_MS: 10000,        // one try waits this long for wa-api's answer
};

/** How long a report that was tried `tries` times waits for its next try (ms). */
const waitOf = (tries) =>
  tries <= 1 ? OUTBOX.FIRST_MS : Math.min(OUTBOX.SOON_MS * 2 ** Math.max(0, tries - 1 - OUTBOX.SOON_TRIES), OUTBOX.MAX_MS);

/** When an entry is due, by the clock as it is now: at once when that is further off than its own wait (the clock was set back since). */
const dueAt = (e, now) => (e.next - now > waitOf(e.tries) ? now : e.next);

/** The report of a room's result (core/room.js _resultRow). */
export const resultReport = (host, row) => ({ id: `${row.room}:r`, host, kind: 'result', row });

/** The report of a tampering kick (ANTI-CHEAT b): store.tamper's account, reason, evidence and slot. */
export const tamperReport = (host, room, account, reason, evidence, slot) => ({
  id: `${room}:t:${slot}`, host, kind: 'tamper', room, account, reason, evidence,
});

/**
 * Sends one report through post(path, headers, body bytes) -> a Response (the host's way to
 * wa-api; null: none). 'done' when wa-api has it (200: applied now or before); 'refused' when it
 * never will (400 or 413: a report it cannot take); 'retry' otherwise (no key or no way to wa-api
 * yet, a wrong signature, wa-api down, the network, a time-out).
 */
export async function sendReport(post, key, report, now) {
  if (!post) return 'retry';
  const signed = await signedJson(key, 'POST', REPORT_PATH, report, now);
  if (!signed) return 'retry';
  let res;
  try {
    res = await post(REPORT_PATH, signed.headers, signed.body);
  } catch {
    return 'retry';
  }
  if (res.status === 200) return 'done';
  return res.status === 400 || res.status === 413 ? 'refused' : 'retry';
}

/**
 * A host's outbox. Its entries ({report, at: ms made, tries, next: ms of the next try}) live in the
 * host's storage through keep(id, entry) and drop(id); load(id, entry) puts back what a restarted
 * host read. flush() sends every entry that is due, one at a time, the one that waits longest first;
 * next() is when one is due again.
 */
export class Outbox {
  constructor({ post, key, keep, drop, now, log = () => {} }) {
    this.post = post;
    this.key = key;
    this.keep = keep;
    this.drop = drop;
    this.now = now;
    this.log = log;
    this.entries = new Map();
    this.sending = null;
  }

  get size() {
    return this.entries.size;
  }

  load(id, entry) {
    if (entry && entry.report && typeof entry.report.id === 'string') this.entries.set(id, entry);
  }

  add(report) {
    const at = this.now();
    const entry = { report, at, tries: 0, next: at };
    this.entries.set(report.id, entry);
    this.keep(report.id, entry);
  }

  /** The ms when the next entry is due (-1: none waits). */
  next() {
    const now = this.now();
    let at = -1;
    for (const e of this.entries.values()) {
      const due = dueAt(e, now);
      if (at < 0 || due < at) at = due;
    }
    return at;
  }

  /** Sends what is due (one flush at a time: a call while one runs waits for it). */
  flush() {
    if (!this.sending) this.sending = this._flush().finally(() => { this.sending = null; });
    return this.sending;
  }

  async _flush() {
    for (let due = this._due(); due; due = this._due()) {
      const [id, e] = due;
      const at = this.now();
      const r = await sendReport(this.post, this.key, e.report, at);
      if (r === 'retry' && at - e.at < OUTBOX.KEEP_MS) {
        e.tries++;
        e.next = this.now() + waitOf(e.tries);
        this.keep(id, e);
        continue;
      }
      if (r !== 'done') this.log(`wa-match: report ${id} ${r === 'refused' ? 'refused by wa-api' : 'given up'} after ${e.tries + 1} tries`);
      this.entries.delete(id);
      this.drop(id);
    }
  }

  /**
   * The entry that has been due longest (null: none is). A try without an answer takes its whole
   * TIMEOUT_MS: so every other entry has its turn before the same one is tried again.
   */
  _due() {
    const now = this.now();
    let first = null;
    for (const kv of this.entries) if (dueAt(kv[1], now) <= now && (first === null || kv[1].next < first[1].next)) first = kv;
    return first;
  }
}
