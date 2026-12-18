// ROUND TRIPS on the Cloudflare host (design/MATCH_SERVER.txt; core/netcheck.js). The Worker hands
// each room's object the phone's line as Cloudflare saw it at the WebSocket upgrade, in LINE_HEADER:
// the colo code of the data centre the phone came through and Cloudflare's own TCP round trip to the
// phone (request.cf colo and clientTcpRtt), set by the Worker over whatever the phone sent. The
// room's object reads the two runtime settings (net_stats, paid_rtt_cap_ms: wa-api's
// src/settings.js) once for its room (kept with its save: netOfKept), counts the round trips while
// net_stats is on, by colo, kind and bucket (NetStats), and adds the counts to D1 net_stats once
// its match is over. Nothing here ever holds an address, an account, a device or a name: a day, a
// colo code, a kind, a bucket and a count. The Worker reads neither setting; with both off (the
// default) nothing is counted, nothing is written and no join is measured.
import { KIND, capOf } from '../core/netcheck.js';

export const LINE_HEADER = 'x-wa-line';
export const NET_OFF = Object.freeze({ stats: false, cap: 0 });

/** The buckets' upper bounds in ms (a round trip counts in the first that is not below it). */
export const BUCKETS = Object.freeze([25, 50, 75, 100, 125, 150, 175, 200, 250, 300, 400, 600, 1000, 60000]);

/** The (colo, kind, bucket) counts one room's NetStats keeps at most (its write stays small). */
export const STATS_KEYS = 1024;

const KINDS = new Set(Object.values(KIND));

/** A Cloudflare colo code (three capital letters: an airport's code), or '' for anything else. */
export const coloOf = (v) => (typeof v === 'string' && /^[A-Z]{3}$/.test(v) ? v : '');

/** The bucket (its upper bound in ms) of a round trip of ms, or -1 when ms is not one. */
export function bucketOf(ms) {
  if (typeof ms !== 'number' || !(ms >= 0)) return -1;
  for (const b of BUCKETS) if (ms <= b) return b;
  return -1;
}

/** The UTC day of a time in ms: YYYY-MM-DD. */
export const dayOf = (ms) => new Date(ms).toISOString().slice(0, 10);

/** Counts of round trips by (colo, kind, bucket), taken out as rows for one day at a time. */
export class NetStats {
  constructor() {
    this.counts = new Map();                        // "colo kind bucket" -> n
  }

  /** Counts one round trip of ms (false when it is not one, or the counts are full). */
  add(colo, kind, ms) {
    const b = bucketOf(ms);
    if (b < 0 || !KINDS.has(kind)) return false;
    const k = `${coloOf(colo)} ${kind} ${b}`;
    const n = this.counts.get(k);
    if (n === undefined && this.counts.size >= STATS_KEYS) return false;
    this.counts.set(k, (n ?? 0) + 1);
    return true;
  }

  get size() {
    return this.counts.size;
  }

  /** The counts as rows {day, colo, kind, le_ms, n}, and none kept after. */
  take(day) {
    const rows = [];
    for (const [k, n] of this.counts) {
      const [colo, kind, le] = k.split(' ');
      rows.push({ day, colo, kind: Number(kind), le_ms: Number(le), n });
    }
    this.counts.clear();
    return rows;
  }
}

/**
 * The upgrade request as the room's object gets it: LINE_HEADER "<colo>;<ms>" from request.cf
 * (either part empty when not known), over whatever the phone sent under that name.
 */
export function lineTagged(req) {
  const cf = req.cf ?? {};
  const rtt = cf.clientTcpRtt;
  const ms = typeof rtt === 'number' && rtt >= 0 && rtt <= 60000 ? String(Math.round(rtt)) : '';
  const headers = new Headers(req.headers);
  headers.set(LINE_HEADER, `${coloOf(cf.colo)};${ms}`);
  return new Request(req, { headers });
}

/** The line in a LINE_HEADER value: {colo ('' not known), rtt (ms; -1 not known)}. */
export function lineOf(v) {
  const m = /^([A-Z]{3})?;(\d{1,5})?$/.exec(typeof v === 'string' ? v : '');
  if (!m) return { colo: '', rtt: -1 };
  return { colo: m[1] ?? '', rtt: m[2] === undefined ? -1 : Number(m[2]) };
}

/**
 * The settings a room's object kept with its room's save (room_do.js netRead): a restarted object
 * goes on with what its room had, never a later read; anything that is not a kept value is off.
 */
export const netOfKept = (v) => Object.freeze({ stats: v?.stats === true, cap: capOf(v?.cap) });

/** The settings from config's rows ({k, v}: JSON, as wa-api stores them); a missing or bad value is off. */
export function netOfRows(rows) {
  let stats = false;
  let cap = 0;
  for (const r of Array.isArray(rows) ? rows : []) {
    let v;
    try {
      v = JSON.parse(r.v);
    } catch {
      continue;                                     // not JSON: off, as wa-api's default
    }
    if (r.k === 'net_stats') stats = v === true;
    else if (r.k === 'paid_rtt_cap_ms') cap = capOf(v);
  }
  return Object.freeze({ stats, cap });
}

/**
 * The two settings now (NET_OFF with no database, or when the read fails). The game's database is
 * used only as DB.prepare('<one literal statement>') (relay/test/no_money_writes.test.mjs).
 */
export async function readNet(env) {
  if (!env || !env.DB) return NET_OFF;
  try {
    const r = await env.DB.prepare("SELECT k, v FROM config WHERE k IN ('net_stats', 'paid_rtt_cap_ms')").all();
    return netOfRows(r?.results);
  } catch (e) {
    console.error('wa-match: the round-trip settings were not read:', String(e));
    return NET_OFF;
  }
}

/**
 * Adds the counts (NetStats.take's rows) to D1 net_stats (migrations/0016_net_stats.sql) in one
 * statement, all or nothing: the rows go as one JSON array of [day, colo, kind, le_ms, n], and a
 * count already there for the same day, colo, kind and bucket grows by n (the WHERE true is
 * SQLite's rule for an upsert that inserts from a SELECT). False when there was nothing to add.
 */
export async function writeNet(env, rows) {
  if (!env || !env.DB) return false;
  if (rows.length === 0) return false;
  const list = JSON.stringify(rows.map((r) => [r.day, r.colo, r.kind, r.le_ms, r.n]));
  await env.DB.prepare(`INSERT INTO net_stats (day, colo, kind, le_ms, n)
    SELECT json_extract(value, '$[0]'), json_extract(value, '$[1]'), json_extract(value, '$[2]'),
      json_extract(value, '$[3]'), json_extract(value, '$[4]')
    FROM json_each(?1) WHERE true
    ON CONFLICT (day, colo, kind, le_ms) DO UPDATE SET n = n + excluded.n`).bind(list).run();
  return true;
}
