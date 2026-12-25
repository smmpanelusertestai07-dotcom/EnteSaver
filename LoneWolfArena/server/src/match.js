// The online match server's side of wa-api (LoneWolfArena/design/MATCH_SERVER.txt: TICKETS,
// MATCHMAKING, RESULTS, ANTI-CHEAT). Two calls:
//   POST /v1/match/ticket  a phone's ask for a seat (signed like every /v1 call): the ban and the
//                          trust checked here, the seat from a host's matchmaker, the ticket signed.
//   POST /v1/match/report  a host's report (signed with MATCH_SERVER_KEY): a match's end (the
//                          result row, the aim scores, the bans, a paid room's verdict) or proven
//                          tampering (a ban).
// Hosts (wrangler vars and bindings; none set: 503 "match_off"):
//   MATCH (a service binding to wa-match) + MATCH_CF_URL (its public https address): the
//     Cloudflare host, rooms of up to 8 players;
//   MATCH_NODE_URL (https address): the Node host: BR, and the rest while the owner's runtime setting
//     match_host says so or there is no Cloudflare host.
// Secrets: MATCH_TICKET_KEY (tickets) and MATCH_SERVER_KEY (wa-api <-> hosts), as the hosts have them;
// a host's own key once set (MATCH_SERVER_KEY_CF, MATCH_SERVER_KEY_NODE: hostKey), and its own for the
// tickets (MATCH_TICKET_KEY_CF, MATCH_TICKET_KEY_NODE: ticketKey). The server keys' rule and the room
// pass are the hosts' own code (match/src/host/sign.js hostKey, roomPass): one place.
// The tables are migration 0011's and 0013's (match_seats). Nothing here moves a coin: a paid room's
// report is the vote of every roster player it seated and the challenge is then settled by the usual
// rule (settle.js).
import { authenticate } from './auth.js';
import { cupDoor, cupHost, cupReported } from './cups.js';
import { HttpError, bad, ok, parseJson } from './http.js';
import { loadSnap, refereedSql, settleTid } from './settle.js';
import { cfgOf, settings } from './settings.js';
import { ID_RE, TID_RE, isInt, randomHex } from './util.js';
import { MOVED_BAN } from './config.js';
import { REASONS, banHolds, breakerTrips, flagsOf, nextBan, scoreMatch } from '../match/src/core/anticheat.js';
import { acOf } from './limits.js';
import { MODE } from '../match/src/core/codec.js';
import { mapList } from '../match/src/core/maps.js';
import { MM, modeOfSides } from '../match/src/core/matchmaker.js';
import { RULES_TEXT_MAX, rulesOfText } from '../match/src/core/rules_text.js';
import { SEARCHES } from '../match/src/host/searches.js';
import { checkSigned, hostKey, roomPass, signedJson } from '../match/src/host/sign.js';
import { hmacKey, outfitId, signTicket } from '../match/src/host/ticket.js';

export const TICKET_PATH = '/v1/match/ticket';
export const REPORT_PATH = '/v1/match/report';
export const REPORT_MAX = 256 * 1024;            // bytes of one report (a 100-player result row)
// Bytes of one ticket ask (most other calls take MAX_BODY, 4,096: too few once both id lists are
// full). An id in a list is 35 bytes; the lists hold at most MM.BLOCKED_MAX and MM.FRIENDS_MAX of them.
// All the rest of the largest ask the contract allows (askOfBody: each field in its form at its
// longest, every character of the free texts, outfit 64 and rules 400, written as a 6-byte \u escape)
// is 3,357 bytes; as the games' own JSON writes it (raw UTF-8, at most 3 bytes a character) 1,965. So
// a player with 200 blocks and 50 friends sends at most 12,107 bytes: 16 KB holds that with room for
// an encoder's spacing, and what wa-api sends on to a host stays under the host's own cap on an ask
// (MAX_ASK, 16 KB: the free texts are raw by then, the integrity report and the tid stay here).
export const TICKET_MAX = 16 * 1024;
const MM_PATH = '/v1/mm';
const HOST_TIMEOUT_MS = 5000;
const START_ASK_MS = 3000;                        // (START's batch comes after it, and the game waits 8 s)
const VOID = 2;                                   // RESULT reason
const Q_RE = /^[A-Za-z0-9_-]{1,64}$/;
const CODE_RE = /^[0-9]{6}$/;
const ROOM_RE = /^[A-Za-z0-9_-]{1,64}$/;
const PAID_ROOM_RE = /^t-([0-9a-f]{16})-[0-9a-f]{16}$/;   // t-<tid>-<16 random hex>: a paid challenge's room
const REPORT_ID_RE = /^[A-Za-z0-9_.:-]{8,80}$/;
const LOCAL_RE = /^http:\/\/(127\.0\.0\.1|localhost)(:[0-9]{1,5})?$/;
const HTTPS_RE = /^https:\/\/[A-Za-z0-9.-]+(:[0-9]{1,5})?$/;

// ------------------------------------------------------------ the hosts

const baseOf = (v) => {
  const s = typeof v === 'string' ? v.trim().replace(/\/+$/, '') : '';
  return HTTPS_RE.test(s) || LOCAL_RE.test(s) ? s : null;
};

/** The configured hosts: {cf?, node?}, each {name, url, fetch}. */
export function hostsOf(env) {
  const out = {};
  const cf = baseOf(env.MATCH_CF_URL);
  if (cf && env.MATCH && typeof env.MATCH.fetch === 'function') out.cf = { name: 'cf', url: cf, fetch: (r) => env.MATCH.fetch(r) };
  const node = baseOf(env.MATCH_NODE_URL);
  if (node) out.node = { name: 'node', url: node, fetch: (r) => fetch(r) };
  return out;
}

/**
 * Where a room of this kind is made: BR on the Node host only; the rest on the host the owner chose (the
 * runtime setting match_host: 'cf', its default, or 'node'), or on the other one when only that is set up.
 */
export const hostFor = (hosts, mode, chosen) => (mode === MODE.BR || (chosen === 'node' && hosts.node) ? hosts.node : hosts.cf ?? hosts.node) ?? null;

// The key wa-api and a host ('cf' or 'node') sign with (hostKey: the host's own, MATCH_SERVER_KEY_CF
// or MATCH_SERVER_KEY_NODE, once it is set, else the one shared MATCH_SERVER_KEY; nothing for any
// other name), and the pass of a room on the Cloudflare host, which that host always asks for (it
// makes matches only while the runtime setting room_pass is on; roomPass: base64url of the first 16
// bytes of HMAC-SHA256(the host's key, "WAM1-ROOM\n" + room id), 22 characters; null without a usable
// key or for an id too long to carry one in the url's 64 characters). Both are the hosts' own
// functions, so the two sides cannot drift apart: a host keeps hearing wa-api when the keys are
// split, a key of one host never speaks for the other, and every pass wa-api writes is one the host
// takes.
export { hostKey, roomPass };

/**
 * The key a host's tickets are signed with here and checked with there: its own once it is set, else the
 * one MATCH_TICKET_KEY. A host has one key and knows it as MATCH_TICKET_KEY; only wa-api has them all.
 */
export const ticketKey = (env, host) => (host === 'cf' ? env.MATCH_TICKET_KEY_CF : env.MATCH_TICKET_KEY_NODE) || env.MATCH_TICKET_KEY;

// A room's address for the phone: with a pass, /v1/match/<room id>_<pass>.
const wsUrl = (base, room, pass = null) => `${base.replace(/^http/, 'ws')}/v1/match/${pass === null ? room : `${room}_${pass}`}`;

/** One signed ask to a host's matchmaker: its answer ({ok, ...}); 503 "match_off" when it cannot. */
async function askHost(env, host, body, now, wait = HOST_TIMEOUT_MS) {
  const s = await signedJson(hostKey(env, host.name), 'POST', MM_PATH, body, now);
  if (!s) throw new HttpError(503, 'match_off');
  let res;
  try {
    res = await host.fetch(new Request(`${host.url}${MM_PATH}`, { method: 'POST', headers: s.headers, body: s.body, signal: AbortSignal.timeout(wait) }));
  } catch {
    throw new HttpError(503, 'match_off');
  }
  let out = null;
  try {
    out = await res.json();
  } catch {
    out = null;
  }
  if (!out || typeof out !== 'object' || (res.status !== 200 && res.status !== 400)) {
    console.error(`wa-api: the match host ${host.name} answered ${res.status}`);
    throw new HttpError(503, 'match_off');
  }
  const searches = res.headers.get(SEARCHES);
  if (searches !== null) await countSearches(env, host.name, searches, now);
  return out;
}

// SEARCHES COUNTED (match/src/host/searches.js): beside some of its answers a host tells how many searches for a quick match
// began, got a seat and ended without one since it told last, and the seconds waited: [[mode, begun, seated, gone,
// seconds], ...]. They are added up in search_slots (migration 0024), one row for ten minutes, a host and a mode, and rows
// older than SEARCH_DAYS go. Only totals, for the owner's numbers (watch/README.txt): when they cannot be written the
// search goes on.
const SEARCH_SLOT_MS = 10 * 60000;
const SEARCH_DAYS = 60;
const SEARCH_MOST = 1000000;
async function countSearches(env, host, told, now) {
  try {
    const rows = JSON.parse(told);
    if (rows.length > 4 || !rows.every((r) => r.length === 5 && isInt(r[0], 1, 4) && r.every((n) => isInt(n, 0, SEARCH_MOST)))) throw new Error('no counts');
    const slot = Math.floor(now / SEARCH_SLOT_MS);
    const add = env.DB.prepare(`INSERT INTO search_slots (slot, host, mode, begun, seated, gone, wait_s) VALUES (?1, ?2, ?3, ?4, ?5, ?6, ?7)
      ON CONFLICT (slot, host, mode) DO UPDATE SET begun = begun + excluded.begun, seated = seated + excluded.seated,
        gone = gone + excluded.gone, wait_s = wait_s + excluded.wait_s`);
    await env.DB.batch([
      ...rows.map((r) => add.bind(slot, host, ...r)),
      env.DB.prepare('DELETE FROM search_slots WHERE slot < ?1').bind(slot - (SEARCH_DAYS * 86400000) / SEARCH_SLOT_MS),
    ]);
  } catch (e) {
    console.error('wa-api: searches not counted:', e && e.message ? e.message : String(e));
  }
}

/**
 * Before a START takes the fees of a room only the referee decides (src/settle.js refereed: the Unity
 * game's, whose phones play on a match server and never report): 503 "match_off" unless the seats of
 * this roster [{id, team}] can be given out, that is the host of such a room is set, wa-api has the
 * key of its tickets, and the host answers a signed ask within START_ASK_MS (the ask takes the caller
 * out of whatever he waits for there: his own match begins).
 */
export async function refereeThere(env, account, roster, now) {
  const on = (team) => roster.filter((p) => p.team === team).length;
  const host = hostFor(hostsOf(env), modeOfSides(on(0), on(1)), (await settings(env, now)).match_host);
  if (!host || !(await hmacKey(ticketKey(env, host.name)))) throw new HttpError(503, 'match_off');
  const out = await askHost(env, host, { account, leave: true }, now, START_ASK_MS);
  if (out.ok !== true) throw new HttpError(503, 'match_off');
}

// AFTER A SWITCH (match_host changed within the life of a room code and of the seats its start gave): what
// the other host has of this search counts first. A seat there is given again, and he no longer waits on
// the chosen host; a room code the chosen host does not know is asked there. A host that does not answer
// this is asked again DEAF_MS later at the soonest: nobody waits for it.
const SWITCHED_SQL = "SELECT at FROM config WHERE k = 'match_host'";
const SWITCH_MS = MM.CODE_MS + MM.KEEP_MS;
const OTHER_ASK_MS = 1500;
const DEAF_MS = 30000;
const deaf = new WeakMap();                       // the database (one an isolate) -> until when the other host is not asked

/** askHost of the host that was chosen before; null when it does not answer, or did not a moment ago. */
async function askOther(env, host, body, now) {
  if (now < (deaf.get(env.DB) ?? 0)) return null;
  try {
    return await askHost(env, host, body, now, OTHER_ASK_MS);
  } catch {
    deaf.set(env.DB, now + DEAF_MS);
    return null;
  }
}

/** One ask of a search, and the host that answered it (other: the one not chosen, after a switch; else null). */
async function asked(env, host, other, body, now) {
  // (a code nobody has: the seat of this q, or "code", and from then on he waits for nothing there)
  if (other && !CODE_RE.test(body.code ?? '')) {
    const seat = await askOther(env, other, { ...body, code: NO_CODE, start: false }, now);
    if (seat?.ok === true) {
      await askHost(env, host, { account: body.account, leave: true }, now).catch(() => null);
      return { host: other, out: seat };
    }
  }
  const out = await askHost(env, host, body, now);
  const there = other && out.err === 'code' ? await askOther(env, other, body, now) : null;
  return there ? { host: other, out: there } : { host, out };
}

// the matchmaker's refusals as this API's errors
const REFUSED = {
  bad: [400, 'bad'], group: [400, 'group'], version: [409, 'version'], full: [503, 'full'], code: [404, 'code'],
  owner: [403, 'owner'], sides: [409, 'sides'], player: [403, 'player'], few: [409, 'few'],
};

// DUEL CHALLENGES FROM, as both games keep it (the setting challenges_from)
export const CHALLENGES = Object.freeze({ EVERYONE: 0, FRIENDS: 1, NOBODY: 2 });

/** An optional list of account ids (blocked, friends): null when absent, undefined when it is not one. */
function idList(v, max) {
  if (v === undefined || v === null) return null;
  if (!Array.isArray(v) || v.length > max || !v.every((x) => typeof x === 'string' && ID_RE.test(x))) return undefined;
  return [...new Set(v)];
}

// THE INTEGRITY REPORT (audit B1-B3): optional on a ticket, the game's own check of itself: "v1
// sig=<ok|mismatch|unknown>" and at most 8 more " <name>=<0|1|?>", 80 characters at most. Anything
// else counts as absent (never 400: old games send none, and another build may send another form).
// It is never stored, never logged and never sent to a match host. While the runtime setting
// match_integrity_refuse is on (off by default), a ticket saying sig=mismatch (the game's APK is
// not signed with the game's own key) is 403 "integrity" for a quick match or a custom room; a
// leave is never refused, nor a paid room's seat (its fee is paid: a game that says sig=mismatch
// is refused where a paid challenge is made or joined, src/challenges.js create and join, before
// any coin moves).
export const INTEGRITY_MAX = 80;
const INTEGRITY_RE = /^v1 sig=(ok|mismatch|unknown)( [a-z]{2,5}=[01?]){0,8}$/;

/** The integrity report's sig ('ok', 'mismatch' or 'unknown'), or null (absent, or of another form). */
export function integrityOf(v) {
  if (typeof v !== 'string' || v.length > INTEGRITY_MAX) return null;
  const m = INTEGRITY_RE.exec(v);
  return m ? m[1] : null;
}

/** 403 "integrity" for a report's sig (integrityOf) of 'mismatch' while match_integrity_refuse is on (cfg: the runtime settings). */
export function refuseIntegrity(cfg, sig) {
  if (sig === 'mismatch' && cfg.match_integrity_refuse === true) throw new HttpError(403, 'integrity');
}

// ------------------------------------------------------------ when no new match begins

// ONLINE MATCHES CLOSED (SERVER.txt RUNTIME SETTINGS): while the owner's switch match_open is off (it
// is on by default), and while the setting maintenance has a text, no new match on the match server
// is begun, free or paid. Refused with 403 "off" {what: "match", msg} or
// 503 "maintenance" {msg: the text}: every ticket for a new quick match or custom room, also the next
// ask of a player who waits already (ticket); and, before any coin moves, a paid room of the Unity
// game made, joined, invited to or started (src/challenges.js; in a maintenance the gate 'paid' of
// src/index.js closes every paid room first). A match under way goes on to its end: a seat a search
// was given is given again to that search (ticket), and so are the seats of a started paid room; a
// leave always goes. Settings that cannot be read at all close no ticket: it moves no coins.
const MATCHES_OFF = 'Online matches are switched off for now. Please try again later.';

/** What a new match on the match server is refused with now (cfg: the runtime settings), or null: they are open. */
export function matchesShut(cfg) {
  if (cfg.maintenance) return new HttpError(503, 'maintenance', { msg: cfg.maintenance });
  return cfg.match_open ? null : new HttpError(403, 'off', { what: 'match', msg: MATCHES_OFF });
}

// A room code no host ever gives out (match/src/host/mm.js randomCode: never a 0 in front). An ask
// for it takes the player out of whatever he waits for and starts nothing; what it still answers is
// the seat its search (q) was given before, or a "wait" while that seat's room is being made.
const NO_CODE = '000000';

// ------------------------------------------------------------ POST /v1/match/ticket

/**
 * The phone's ask, checked (null: 400 "bad"). Besides the seat's fields, optional and only for
 * this ask (never stored, never logged: design MATCH_SERVER.txt TICKETS): blocked (the player's
 * block list), challenges_from (his DUEL CHALLENGES FROM: CHALLENGES) and friends (his friends);
 * integrity (THE INTEGRITY REPORT: only its sig is kept, as sig).
 */
function askOfBody(b) {
  const a = {
    q: '', mode: 0, proto: 0, numbers: 0, group: null, outfit: '', code: null, team: null, rules: null, start: b.start === true,
    tid: null, leave: b.leave === true, blocked: null, from: CHALLENGES.EVERYONE, friends: null, sig: null, maps: null,
  };
  if (b.start !== undefined && typeof b.start !== 'boolean') return null;
  if (b.leave !== undefined && typeof b.leave !== 'boolean') return null;
  if (a.leave) return a;
  if (typeof b.q !== 'string' || !Q_RE.test(b.q) || !isInt(b.proto, 0, 0xffff) || !isInt(b.numbers, 0, 0xffff)) return null;
  Object.assign(a, { q: b.q, proto: b.proto, numbers: b.numbers });
  if (b.maps !== undefined) a.maps = mapList(b.maps);
  if (a.maps === undefined) return null;
  a.sig = integrityOf(b.integrity);
  a.blocked = idList(b.blocked, MM.BLOCKED_MAX);
  a.friends = idList(b.friends, MM.FRIENDS_MAX);
  if (a.blocked === undefined || a.friends === undefined) return null;
  if (b.challenges_from !== undefined) {
    if (!isInt(b.challenges_from, CHALLENGES.EVERYONE, CHALLENGES.NOBODY)) return null;
    a.from = b.challenges_from;
  }
  if (b.outfit !== undefined) {
    if (typeof b.outfit !== 'string' || b.outfit.length > 64) return null;
    a.outfit = outfitId(b.outfit);
  }
  if (b.group !== undefined && b.group !== null) {
    if (!Array.isArray(b.group) || b.group.length > 4 || !b.group.every((x) => typeof x === 'string' && ID_RE.test(x))) return null;
    a.group = [...new Set(b.group)];
  }
  if (b.tid !== undefined) {
    if (typeof b.tid !== 'string' || !TID_RE.test(b.tid)) return null;
    a.tid = b.tid;
    return a;
  }
  if (b.code !== undefined) {
    if (b.code !== 'new' && !(typeof b.code === 'string' && CODE_RE.test(b.code))) return null;
    a.code = b.code;
    if (b.team !== undefined && b.team !== 0 && b.team !== 1) return null;
    a.team = b.team ?? null;
    if (b.rules !== undefined) {
      if (typeof b.rules !== 'string' || b.rules.length > RULES_TEXT_MAX) return null;
      a.rules = rulesOfText(b.rules);
    }
    return a;
  }
  if (!isInt(b.mode, 1, 4)) return null;
  a.mode = b.mode;
  return a;
}

// The account's ban that holds now (the one that lasts longest; lifted ones count for nothing) and whether it or
// any member of its group is in the low-trust pool: one read.
const STANDING_SQL = `SELECT
  (SELECT level FROM match_actions WHERE account = ?1 AND level > 0 AND lifted = 0 AND (until = 0 OR until > ?2) ORDER BY until = 0 DESC, until DESC, id DESC LIMIT 1) AS level,
  (SELECT until FROM match_actions WHERE account = ?1 AND level > 0 AND lifted = 0 AND (until = 0 OR until > ?2) ORDER BY until = 0 DESC, until DESC, id DESC LIMIT 1) AS until,
  (SELECT reason FROM match_actions WHERE account = ?1 AND level > 0 AND lifted = 0 AND (until = 0 OR until > ?2) ORDER BY until = 0 DESC, until DESC, id DESC LIMIT 1) AS reason,
  (SELECT at FROM match_actions WHERE account = ?1 AND level > 0 AND lifted = 0 AND (until = 0 OR until > ?2) ORDER BY until = 0 DESC, until DESC, id DESC LIMIT 1) AS at,
  (SELECT MAX(low) FROM match_trust WHERE account IN (SELECT value FROM json_each(?3))) AS low`;
// The owner's ban that holds now (REPORTS in the admin panel, migration 0014: player_bans), the
// longest: read in the same batch.
const OWNER_BAN_SQL = `SELECT until, reason, at FROM player_bans WHERE account = ?1 AND lifted = 0 AND (until = 0 OR until > ?2)
  ORDER BY until = 0 DESC, until DESC, at DESC LIMIT 1`;

// Both reads as one batch: [the automatic ban with the group's trust, the owner's ban].
const standingStatements = (db, account, nowS, group = []) => [
  db.prepare(STANDING_SQL).bind(account, nowS, JSON.stringify([account, ...group])),
  db.prepare(OWNER_BAN_SQL).bind(account, nowS),
];

// x lasts longer than y: for good beats any end, else the later end; the same end: the newer ban.
function longer(x, y) {
  if ((x.until === 0) !== (y.until === 0)) return x.until === 0;
  if (x.until !== y.until) return x.until > y.until;
  return x.at >= y.at;
}

/**
 * The ban the ticket's 403 tells of at unix second nowS, from the automatic one (match_actions:
 * {level, until, reason, at}) and the owner's (player_bans: {until, reason, at}), either null or
 * one that no longer holds: the one that lasts longer. -> {until, level, reason} | null.
 * reason: 'aim' (the aim checks), 'tamper' (a tampered game: BAD_MESSAGE, TOO_BIG, FLOOD,
 * IMPOSSIBLE), or the owner's reason (cheat, abuse_chat, abuse_voice, name, leaving, other);
 * level: the automatic ban's number, 0 for the owner's.
 */
export function standingOf(auto, owner, nowS) {
  const a = banHolds(auto, nowS) ? { until: auto.until, level: auto.level, reason: auto.reason === 'AIM' ? 'aim' : 'tamper', at: auto.at } : null;
  const o = owner && (owner.until === 0 || owner.until > nowS) ? { until: owner.until, level: 0, reason: owner.reason, at: owner.at } : null;
  const ban = a && o ? (longer(o, a) ? o : a) : (a ?? o);
  return ban ? { until: ban.until, level: ban.level, reason: ban.reason } : null;
}

/**
 * 403 "banned" {until, level, reason} (standingOf) while a ban of this account holds, the ticket's own
 * check: where a paid challenge is made or joined (src/challenges.js), before any coin moves. His
 * seat in a room he paid for is never refused for one (ticket).
 */
export async function refuseBanned(env, account, now) {
  const nowS = Math.floor(now / 1000);
  const [auto, owner] = await env.DB.batch(standingStatements(env.DB, account, nowS));
  const ban = standingOf(auto.results[0] ?? null, owner.results[0] ?? null, nowS);
  if (ban) throw new HttpError(403, 'banned', ban);
}

/**
 * A paid challenge's room, bound to the referee at the first ask of one of its players while it is
 * started, whatever the phones voted before. Its id is t-<tid>-<16 random hex>: the tid of an open
 * challenge is public (GET /v1/t/open), the room's id only its players' tickets carry. Binding it
 * changes no player's vote: each roster player votes through the room only once he took a seat in
 * it himself (seat).
 */
async function paidRoom(cx, acct, tid, hosts) {
  const db = cx.env.DB;
  const snap = await loadSnap(cx.env, tid);
  if (!snap) throw new HttpError(404, 'none');
  const c = snap.c;
  if (c.state !== 'started' || cx.now >= c.deadline) throw new HttpError(409, 'state');
  const roster = snap.entries.filter((e) => e.st === 'in' && (e.team === 0 || e.team === 1)).map((e) => ({ account: e.pid, team: e.team }));
  if (!roster.some((p) => p.account === acct.id)) throw new HttpError(403, 'player');
  const mode = modeOfSides(roster.filter((p) => p.team === 0).length, roster.filter((p) => p.team === 1).length);
  const boundSql = db.prepare('SELECT room, host FROM match_paid WHERE tid = ?1').bind(tid);
  let bound = await boundSql.first();
  if (!bound) {
    const host = hostFor(hosts, mode, (await cfgOf(cx)).match_host);
    if (!host) throw new HttpError(503, 'match_off');
    // any started challenge, also one a phone has reported on: a player who comes to the room after
    // another one's phone report gets his seat, his entering and his vote all the same (review of
    // 11 Dec 2026, R-1)
    await db
      .prepare(`INSERT INTO match_paid (tid, room, host, at) SELECT ?1, ?2, ?3, ?4
        WHERE EXISTS (SELECT 1 FROM challenges WHERE tid = ?1 AND state = 'started')
        ON CONFLICT DO NOTHING`)
      .bind(tid, `t-${tid}-${randomHex(8)}`, host.name, cx.now)
      .run();
    bound = await boundSql.first();
    if (!bound) throw new HttpError(409, 'state');
  }
  const host = hosts[bound.host];
  if (!host) throw new HttpError(503, 'match_off');
  return { host, mode, paid: { room: bound.room, roster, rules: rulesOfText(c.rules) } };
}

/**
 * A seat in a paid challenge's room, given to one of its roster players (his ticket is signed):
 * from now on the room's report is his vote, in place of one his phone sent before, and his phone's
 * own report gets 409 "referee" (match_seats). Until the room reports, or the deadline, he counts as
 * a player who is there without a report: what the others' votes do not decide waits for the room's
 * (src/settle.js pending, byVotes). The ask also counts as his entering the match, as a beat does
 * (entries.beat: the server's own record that he came, MONEY_AUTO R8 and R9). Both only while the
 * challenge is started and he is on its roster; the beat never goes back.
 */
async function seat(env, tid, account, now) {
  const db = env.DB;
  const live = "EXISTS (SELECT 1 FROM challenges WHERE tid = ?1 AND state = 'started')";
  await db.batch([
    db
      .prepare(`INSERT INTO match_seats (tid, account, at) SELECT ?1, ?2, ?3
        WHERE ${live} AND EXISTS (SELECT 1 FROM match_paid WHERE tid = ?1)
          AND EXISTS (SELECT 1 FROM entries WHERE tid = ?1 AND pid = ?2 AND st = 'in')
        ON CONFLICT DO NOTHING`)
      .bind(tid, account, now),
    db.prepare(`UPDATE entries SET beat = MAX(beat, ?3) WHERE tid = ?1 AND pid = ?2 AND st = 'in' AND ${live}`).bind(tid, account, now),
  ]);
}

/**
 * Who this ask may meet, as its host's matchmaker takes it (matchmaker.js mayMeet): {blocked?,
 * friends?}. The block list always counts, in quick matches and custom rooms (never in a paid
 * room: its roster decides). DUEL CHALLENGES FROM counts only in quick matches and only while the
 * runtime setting match_friends_only is on: FRIENDS sends the friends (the only accounts he may
 * meet; none sent: nobody), NOBODY is 403 "nobody" (nobody can be matched with him). Off (the
 * default): the ask is the same as before.
 */
function meetingOf(a, cfg) {
  const out = {};
  if (a.tid) return out;
  if (a.blocked && a.blocked.length) out.blocked = a.blocked;
  if (a.code || cfg.match_friends_only !== true) return out;
  if (a.from === CHALLENGES.NOBODY) throw new HttpError(403, 'nobody');
  if (a.from === CHALLENGES.FRIENDS) out.friends = a.friends ?? [];
  return out;
}

// POST /v1/match/ticket {q, mode, proto, numbers, group?, outfit?} (quick match) | {..., code:
// "new" | "NNNNNN", team?, rules?, start?} (a custom room) | {..., tid} (a paid challenge's room) |
// {leave: true}; any of them but leave also {blocked?, challenges_from?, friends?} (meetingOf) and
// {integrity?} (THE INTEGRITY REPORT).
// -> a seat {room, slot, team, mode, url, ticket[, vs, with: an opponent's and a teammate's name, of a quick match]} | {wait, retry_ms, ...} | {left}.
// 403 "banned" {until, level, reason} (standingOf) and 403 "integrity" (sig=mismatch while
// match_integrity_refuse is on), neither ever for a paid room's seat; 403 "off" {what: "match", msg}
// and 503 "maintenance" {msg} (ONLINE MATCHES CLOSED); 403 "nobody" (meetingOf); 409 "few" (too few
// players came for a match that needs many: he may ask again); 503 "match_off" (no host, or it cannot
// be reached).
export async function ticket(cx) {
  const a = askOfBody(parseJson(cx.raw));
  if (!a) throw bad();
  const acct = await authenticate(cx);
  const env = cx.env;
  const now = cx.now;
  const hosts = hostsOf(env);
  if (a.leave) {
    // out of whatever it waits for, on every host (each answers even when it had nothing)
    await Promise.all(Object.values(hosts).map((h) => askHost(env, h, { account: acct.id, leave: true }, now).catch(() => null)));
    return ok({ left: true }, now);
  }
  const nowS = Math.floor(now / 1000);
  const both = hosts.cf && hosts.node && !a.tid && a.mode !== MODE.BR;
  const [stand, owned, switched] = await env.DB.batch([...standingStatements(env.DB, acct.id, nowS, a.group ?? []), ...(both ? [env.DB.prepare(SWITCHED_SQL)] : [])]);
  const st = stand.results[0] ?? null;
  const ban = standingOf(st, owned.results[0] ?? null, nowS);
  const cfg = await cfgOf(cx);
  // (a paid room's seat never: its player paid its fee; a banned player and such a game are refused
  // where a paid challenge is made or joined, before they pay. The room itself keeps out whoever it
  // removed: match/src/core/room.js)
  if (!a.tid) {
    if (ban) throw new HttpError(403, 'banned', ban);
    refuseIntegrity(cfg, a.sig);
  }
  const shut = a.tid ? null : matchesShut(cfg);
  const wants = shut ? { code: NO_CODE } : { group: a.group, code: a.code, team: a.team, rules: a.rules, start: a.start, ...meetingOf(a, cfg) };
  let host;
  let mode = a.mode;
  let paid = null;
  if (a.tid) {
    // (a cup's match comes through the same door: src/cups.js cupDoor)
    const cup = await cupDoor(cx, acct, a.tid, hosts, ban);
    if (cup?.wait) return ok(cup, now);
    ({ host, mode, paid } = cup ?? (await paidRoom(cx, acct, a.tid, hosts)));
  }
  else host = hostFor(hosts, a.mode, cfg.match_host);
  if (!host) throw new HttpError(503, 'match_off');
  const other = now - (switched?.results[0]?.at ?? -Infinity) < SWITCH_MS ? hosts[host.name === 'cf' ? 'node' : 'cf'] : null;
  let out;
  ({ host, out } = await asked(env, host, other, {
    account: acct.id, name: acct.name, outfit: a.outfit, q: a.q, mode, proto: a.proto, numbers: a.numbers, low: st?.low === 1, paid, maps: a.maps, ...wants,
  }, now));
  if (shut && out.ok !== true) throw shut;
  if (out.ok !== true) {
    const [status, err] = REFUSED[out.err] ?? [503, 'match_off'];
    throw new HttpError(status, err);
  }
  if (out.wait) {
    const { ok: _, ...rest } = out;
    return ok(rest, now);
  }
  if (!ROOM_RE.test(out.room ?? '') || !isInt(out.slot, 0, 254) || !isInt(out.team, 0, 254) || !isInt(out.mode, 1, 4)) throw new HttpError(503, 'match_off');
  // the Cloudflare host's rooms carry their pass while the runtime setting room_pass is on
  let pass = null;
  if (host.name === 'cf' && (await cfgOf(cx)).room_pass === true) {
    pass = await roomPass(hostKey(env, 'cf'), out.room);
    if (pass === null) throw new HttpError(503, 'match_off');
  }
  const t = await signTicket(ticketKey(env, host.name), { room: out.room, account: acct.id, slot: out.slot, team: out.team, mode: out.mode, name: acct.name, outfit: a.outfit }, now);
  if (!t) throw new HttpError(503, 'match_off');
  if (paid) await seat(env, a.tid, acct.id, now);
  const names = {};
  for (const k of ['vs', 'with']) if (typeof out[k] === 'string' && out[k] !== '') names[k] = out[k].slice(0, 64);
  const map = isInt(out.map, 1, 255) ? { map: out.map } : {};         // (a host names it when it is not the first arena)
  return ok({ room: out.room, slot: out.slot, team: out.team, mode: out.mode, ...map, url: wsUrl(host.url, out.room, pass), ticket: t, ...names }, now);
}

// ------------------------------------------------------------ the phones' votes on a referee's room

/**
 * Whether the vote of this player of the paid challenge is the referee's room's to give: he took a
 * seat in it (match_seats), or he is on the roster of a room of the Unity game, whose phones never
 * report (src/settle.js refereed). His phone's own vote (POST /v1/t/<tid>/result) is then refused,
 * 409 "referee"; the other players of a challenge keep theirs, bound or not. (Every decision reads
 * match_seats, src/settle.js EN_SQL: a wa-api without migration 0013 cannot work, so an error here
 * is an error, never "no seat".)
 */
export async function votesInRoom(env, tid, account) {
  return !!(await env.DB
    .prepare(`SELECT 1 AS x WHERE EXISTS (SELECT 1 FROM match_seats WHERE tid = ?1 AND account = ?2)
      OR EXISTS (SELECT 1 FROM entries e JOIN challenges c ON c.tid = e.tid
        WHERE e.tid = ?1 AND e.pid = ?2 AND e.team >= 0 AND ${refereedSql('c')})`)
    .bind(tid, account)
    .first('x'));
}

// ------------------------------------------------------------ POST /v1/match/report

/** A result report, checked (null: 400 "bad"). */
function resultOf(b) {
  const row = b.row;
  if (!row || typeof row !== 'object' || typeof row.room !== 'string' || !ROOM_RE.test(row.room)) return null;
  if (!isInt(row.mode, 1, 4) || !isInt(row.winner, 0, 255) || !isInt(row.reason, 0, 2)) return null;
  if (!Array.isArray(row.players) || row.players.length > 100) return null;
  const players = [];
  const seen = new Set();
  for (const p of row.players) {
    if (!p || typeof p !== 'object' || !isInt(p.slot, 0, 254) || !isInt(p.team, 0, 254)) return null;
    if (typeof p.account !== 'string' || !ID_RE.test(p.account) || seen.has(p.account)) return null;
    seen.add(p.account);
    players.push({ account: p.account, left: p.left === true, joined: p.joined === true, measures: p.measures ?? null });
  }
  return { room: row.room, mode: row.mode, winner: row.winner, reason: row.reason, row, players };
}

function tamperOf(b) {
  if (typeof b.room !== 'string' || !ROOM_RE.test(b.room) || typeof b.account !== 'string' || !ID_RE.test(b.account)) return null;
  if (!REASONS.includes(b.reason) || b.reason === 'AIM') return null;
  if (b.evidence !== undefined && typeof b.evidence !== 'string') return null;
  return { room: b.room, account: b.account, reason: b.reason, evidence: String(b.evidence ?? '').slice(0, 200) };
}

// Kicks only (no ban) while the reason's breaker is on.
export async function breakerOn(env, reason, now) {
  const until = await env.DB.prepare('SELECT until FROM match_breaker WHERE reason = ?1').bind(reason).first('until');
  return until !== null && until > now;
}

// The anti-cheat's numbers: the secret AC_RULES over the code's own (src/limits.js acOf,
// anticheat.js THE HIDDEN NUMBERS).

// The breaker (anticheat.js BAN): more than BREAKER.ACCOUNTS established accounts (made MIN_AGE_D
// days ago or more, with MIN_MATCHES refereed matches or more: match_trust.matches), or more than
// ANY_ACCOUNTS accounts of any age, banned for one reason within WINDOW_S: lift those bans (for AIM the
// scores behind them go to zero too), and that reason only kicks for OFF_S (a broken build, not
// cheaters). A ban that came along with RESTORE COINS (MOVED_BAN) is lifted with them, never counted.
// MIN_AGE_D and MIN_MATCHES both 0: every
// account is an established one.
export async function checkBreaker(env, reason, now) {
  const db = env.DB;
  const b = acOf(env).BREAKER;
  const since = now - b.WINDOW_S * 1000;
  const r = await db
    .prepare(`SELECT COUNT(DISTINCT m.account) AS n,
        COUNT(DISTINCT CASE WHEN a.created <= ?3 AND COALESCE(t.matches, 0) >= ?4 THEN m.account END) AS est
      FROM match_actions m LEFT JOIN accounts a ON a.id = m.account LEFT JOIN match_trust t ON t.account = m.account
      WHERE m.reason = ?1 AND m.level > 0 AND m.lifted = 0 AND m.at >= ?2 AND m.report NOT LIKE '${MOVED_BAN}%'`)
    .bind(reason, since, now - Math.round(b.MIN_AGE_D * 86400000), b.MIN_MATCHES)
    .first();
  const est = b.MIN_AGE_D === 0 && b.MIN_MATCHES === 0 ? r.n : r.est;
  if (!breakerTrips(est, r.n, b)) return false;
  await db.batch([
    ...(reason === 'AIM'
      ? [db.prepare(`UPDATE match_trust SET t = 0, k = 0, low = 0 WHERE account IN
          (SELECT account FROM match_actions WHERE reason = ?1 AND level > 0 AND lifted = 0 AND at >= ?2)`).bind(reason, since)]
      : []),
    db.prepare('UPDATE match_actions SET lifted = 1 WHERE reason = ?1 AND level > 0 AND lifted = 0 AND at >= ?2').bind(reason, since),
    db
      .prepare('INSERT INTO match_breaker (reason, until, at) VALUES (?1, ?2, ?3) ON CONFLICT (reason) DO UPDATE SET until = excluded.until, at = excluded.at')
      .bind(reason, now + b.OFF_S * 1000, now),
  ]);
  console.log(`wa-api: the anti-cheat breaker tripped for ${reason} (${est} established accounts, ${r.n} in all, within the window)`);
  return true;
}

// How many bans that still count an account has had (for the next level).
export const earlierBans = (env, account) =>
  env.DB.prepare('SELECT COUNT(*) AS n FROM match_actions WHERE account = ?1 AND level > 0 AND lifted = 0').bind(account).first('n');

/** A host's tampering report: a ban at the account's next level (a kick only under the breaker). */
async function applyTamper(env, id, t, now) {
  const kickOnly = await breakerOn(env, t.reason, now);
  const ban = kickOnly ? { level: 0, until: -1 } : nextBan(await earlierBans(env, t.account), now / 1000);
  const r = await env.DB
    .prepare(`INSERT INTO match_actions (report, account, at, reason, level, until, evidence, room) VALUES (?1, ?2, ?3, ?4, ?5, ?6, ?7, ?8)
      ON CONFLICT (report) DO NOTHING`)
    .bind(`${id}:${t.account}`, t.account, now, t.reason, ban.level, ban.until, t.evidence, t.room)
    .run();
  const applied = r.meta.changes === 1;
  if (applied && ban.level > 0) await checkBreaker(env, t.reason, now);
  return applied;
}

/**
 * A host's report of a match's end: its row kept, every player's scores (anticheat.js), the bans
 * they bring, and for a referee-bound paid room its verdict as the vote of every roster player it
 * seated (the challenge is then settled by the usual rule). All of it once per report (its id), in
 * one batch.
 */
async function applyResult(env, id, host, r, now) {
  const db = env.DB;
  // a paid room's report counts only from the host the room is bound to (match_paid.host): one from
  // another host writes nothing, so it can neither take the room's one result nor give its votes
  const tid = PAID_ROOM_RE.exec(r.room)?.[1] ?? null;
  if (tid) {
    const bound = (await db.prepare('SELECT host FROM match_paid WHERE tid = ?1 AND room = ?2').bind(tid, r.room).first('host')) ?? (await cupHost(env, r.room));
    if (bound !== null && bound !== host) {
      console.warn(`wa-api: report from a host the room is not bound to (room ${r.room})`);
      return false;
    }
  }
  const done = await db.prepare('SELECT 1 AS x FROM match_results WHERE report = ?1 OR room = ?2').bind(id, r.room).first('x');
  if (done) return false;
  const accounts = r.players.map((p) => p.account);
  const prev = new Map();
  const rows = await db
    .prepare('SELECT account, t, k FROM match_trust WHERE account IN (SELECT value FROM json_each(?1))')
    .bind(JSON.stringify(accounts))
    .all();
  for (const x of rows.results) prev.set(x.account, x);
  const trust = [];
  const bans = [];
  const ac = acOf(env);
  for (const p of r.players) {
    const flags = flagsOf(p.measures, ac.FLAG);
    const s = scoreMatch(prev.get(p.account), flags, p.joined && !p.left && r.reason !== VOID, ac.SCORE);
    if (!s.changed) continue;
    trust.push({ a: p.account, t: s.t, k: s.k, low: s.low ? 1 : 0 });
    if (s.ban) bans.push({ account: p.account, flags });
  }
  const actions = [];
  if (bans.length) {
    const kickOnly = await breakerOn(env, 'AIM', now);
    for (const b of bans) {
      const ban = kickOnly ? { level: 0, until: -1 } : nextBan(await earlierBans(env, b.account), now / 1000);
      const f = b.flags;
      actions.push({ r: `${id}:${b.account}`, a: b.account, l: ban.level, u: ban.until, e: `AIM R ${f.R} S ${f.S} H ${f.H} A ${f.A}, room ${r.room}`.slice(0, 200) });
    }
  }
  const op = randomHex(16);
  const gate = 'EXISTS (SELECT 1 FROM match_results WHERE report = ?1 AND op = ?2)';
  const statements = [
    db
      .prepare(`INSERT INTO match_results (room, report, host, mode, reason, winner, players, row, op, at)
        VALUES (?3, ?1, ?4, ?5, ?6, ?7, ?8, ?9, ?2, ?10) ON CONFLICT DO NOTHING`)
      .bind(id, op, r.room, host, r.mode, r.reason, r.winner, r.players.length, JSON.stringify(r.row), now),
    db
      .prepare(`INSERT INTO match_trust (account, t, k, low, matches, updated)
        SELECT json_extract(value, '$.a'), json_extract(value, '$.t'), json_extract(value, '$.k'), json_extract(value, '$.low'), 1, ?4
        FROM json_each(?3) WHERE ${gate}
        ON CONFLICT (account) DO UPDATE SET t = excluded.t, k = excluded.k, low = excluded.low, matches = match_trust.matches + 1,
          updated = excluded.updated`)
      .bind(id, op, JSON.stringify(trust), now),
    db
      .prepare(`INSERT INTO match_actions (report, account, at, reason, level, until, evidence, room)
        SELECT json_extract(value, '$.r'), json_extract(value, '$.a'), ?4, 'AIM', json_extract(value, '$.l'), json_extract(value, '$.u'),
          json_extract(value, '$.e'), ?5
        FROM json_each(?3) WHERE ${gate} ON CONFLICT (report) DO NOTHING`)
      .bind(id, op, JSON.stringify(actions), now, r.room),
  ];
  // a paid room the referee decides: its verdict (the winning team; -1 for a draw or a VOID) is the
  // vote of each roster player it seated, in place of one his phone sent before he took his seat:
  // who sat in the room says what the room saw. A player who never took a seat keeps his phone's
  // vote (in a room of the Unity game there is none). One player's ticket never decides for another.
  // (Until this report they have no vote before the deadline: src/settle.js byVotes.)
  const verdict = r.reason !== VOID && (r.winner === 0 || r.winner === 1) ? r.winner : -1;
  if (tid) {
    statements.push(
      db.prepare(`UPDATE match_paid SET verdict = ?4, reported = ?5 WHERE tid = ?3 AND room = ?6 AND host = ?7 AND verdict IS NULL AND ${gate}`)
        .bind(id, op, tid, verdict, now, r.room, host),
      db
        .prepare(`UPDATE entries SET vote = ?4, voted = ?5, cheat = 0 WHERE tid = ?3 AND st = 'in'
          AND pid IN (SELECT account FROM match_seats WHERE tid = ?3)
          AND EXISTS (SELECT 1 FROM match_paid WHERE tid = ?3 AND room = ?6 AND host = ?7) AND ${gate}`)
        .bind(id, op, tid, verdict, now, r.room, host),
      // (no vote before this one: first_report 0; set only when the verdict was somebody's vote)
      db
        .prepare(`UPDATE challenges SET first_report = ?4 WHERE tid = ?3 AND state = 'started' AND first_report = 0
          AND EXISTS (SELECT 1 FROM entries WHERE tid = ?3 AND st = 'in' AND vote IS NOT NULL)
          AND EXISTS (SELECT 1 FROM match_paid WHERE tid = ?3 AND room = ?5 AND host = ?6) AND ${gate}`)
        .bind(id, op, tid, now, r.room, host),
    );
  }
  const res = await db.batch(statements);
  if (res[0].meta.changes !== 1) return false;
  if (actions.some((x) => x.l > 0)) await checkBreaker(env, 'AIM', now);
  // (the report, or a vote it gave: what can be decided now is decided at once)
  if (tid && (res.at(-3).meta.changes > 0 || res.at(-2).meta.changes > 0)) await settleTid(env, tid, now);
  else if (tid) await cupReported(env, tid, now);
  return true;
}

// POST /v1/match/report (a host; X-WAM-Ts, X-WAM-Sig with that host's key, hostKey): {id, host: "cf"
// | "node", kind: "result", row} | {id, host, kind: "tamper", room, account, reason, evidence}.
// -> {applied}: false when this report was applied before (a host sends again until it hears 200).
// 401 "sig" for a report its host's key did not sign (a body that is not JSON, or names no host).
export async function report(cx) {
  const env = cx.env;
  let b = null;
  try {
    b = parseJson(cx.raw);
  } catch {
    b = null;
  }
  if (!(await checkSigned(b === null ? undefined : hostKey(env, b.host), cx.req.headers, 'POST', REPORT_PATH, cx.raw, cx.now))) {
    throw new HttpError(401, 'sig');
  }
  if (typeof b.id !== 'string' || !REPORT_ID_RE.test(b.id) || (b.host !== 'cf' && b.host !== 'node')) throw bad();
  if (b.kind === 'result') {
    const r = resultOf(b);
    if (!r) throw bad();
    return ok({ applied: await applyResult(env, b.id, b.host, r, cx.now) }, cx.now);
  }
  if (b.kind === 'tamper') {
    const t = tamperOf(b);
    if (!t) throw bad();
    return ok({ applied: await applyTamper(env, b.id, t, cx.now) }, cx.now);
  }
  throw bad();
}
