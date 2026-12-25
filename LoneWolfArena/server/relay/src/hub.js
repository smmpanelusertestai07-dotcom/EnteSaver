// The relay's Durable Object (index.js exports it as Hub): every connection, the fan-out of QoS 0
// publishes to matching subscriptions, the retained messages and their retention. One instance
// ("hub") holds every phone. WebSocket Hibernation: a connection's account id, its subscriptions
// and its accept time live in the socket's attachment, so an idle hub costs nothing.
//
// Login: CONNECT's user name is the account id, its password "<unix ms>.<base64 signature>" over
// relayText(ms), made with the account's key (the API's signing, src/auth.js). An unknown or closed
// account, a bad signature or a time more than CLOCK_SLACK off: CONNACK 5 and the socket is closed.
// So is a CONNECT of another account than the one whose sign-in the socket's own request brought
// (door.js: the front let the request in by it).
// A database that does not answer is no such no: the socket closes with 1011 and without a CONNACK
// (a broken link to the games, which they try again within seconds; a refusal, that is a CONNACK 5
// or a close with 1000 before any CONNACK, they wait out for minutes). Nothing is logged.
//
// Rules (mqtt.js): topics under ROOT; a filter of one class at a time, and of the private classes
// (u, fr, fa, fm) only the account's own (else SUBACK 0x80 for that filter); cards and requests
// published only by their writer; retained messages only as mayRetain allows, at most
// MAX_RETAINED_PAYLOAD bytes, MAX_RETAINED_PER_ID per writer and MAX_RETAINED in all. A publish
// the rules refuse is dropped without a word; a packet that breaks the protocol, a payload over
// MAX_PAYLOAD, more than RATE_PER_S packets a second (a WebSocket message without a whole packet in
// it: one), more than CONNECT_PART bytes of a packet not yet whole before the socket signed in, or
// more than MAX_SUBS subscriptions, or filters in one packet, close the socket.
//
// Places: at most MAX_CONNS open sockets, and MAX_CONNS_PER_ID of one account. A socket that has not
// signed in keeps its place only while no new one needs it, and of one address there are at most
// MAX_STRANGE of them (accept).
//
// A line that is over: nothing is read of what still comes from a socket the hub has closed, of what comes
// beside the CONNECT before the sign-in, and of a message over MAX_MESSAGE, but it is counted (stray; a long
// one more than once: STRAY_PART). An account's sockets have STRAY_BURST such messages together, and so have
// those of one address that never signed in. Past that the account is let in no more until the next day (IST),
// or the address for SHUT_PLACE (but for requests that bring a sign-in, door.js), and the hub ends itself and
// every line it has (endAll); the phones open theirs again within seconds. At most once in END_REST, unless one
// sends STRAY_MORE on top of it. The count is written down in the hub's storage (table strays) every STRAY_SAVE
// of them: a hub that hibernates goes on from there.
//
// Bytes: a text message, one over MAX_MESSAGE, more than CONNECT_MESSAGE before the sign-in, or more
// than the account's sockets may send together (BYTES_PER_S, BYTES_BURST) close the socket as they
// come: nothing of them is read or kept (mayTake). The stored messages an account's SUBSCRIBEs bring
// have a limit of the same kind (STORED_PER_S, STORED_BURST): what is over it is not sent, a later
// SUBSCRIBE brings it. And so have the phones its messages reach (HEARD_PER_S, HEARD_BURST), its
// messages in the lobby (LOBBY_PER_S, LOBBY_BURST) and the bytes of those outside the rooms and groups
// (SLOW_PER_S, SLOW_BURST): one over it comes back to its own socket only.
//
// The daily budget, only when the Worker secret RELAY_LIMITS sets one (limitsOf): every packet a
// signed-in socket sends counts against its account's budget for the day (IST), one and one more for
// each whole KB of it (a WebSocket message without a whole packet in it: one), a message as much again
// for every HEARD_BY phones that hear it, and so does every row of the hub's storage read or written
// for it (costOf, WRITE_COST): the stored messages a SUBSCRIBE brings, a message it stores, the count
// itself as it is written down. Past it every socket of the account is closed and its logins are
// refused (CONNACK 5; 403 when the request for the socket brings the sign-in) until the next day. The
// numbers live in the secret only; without it, or with one that cannot be read, there is no budget. A
// socket keeps what it counted in its attachment (as its account id and subscriptions: a hub that
// hibernates goes on from there) and writes it down in the hub's own SQLite (table budget) every so
// often and when it closes.
//
// Without its storage (it does not answer; past a day's rows Cloudflare refuses more until 00:00 UTC)
// the hub goes on (stored): live messages need none. Nothing is stored then, a SUBSCRIBE brings no
// stored messages, the budget counts in memory, and the storage is asked again every STORE_REST.
// Only the check of used passwords (relay_replay_check, below) needs it: a sign-in then is a fault.
//
// Two checks, each only while its runtime setting is on (both off by default; SERVER.txt THE RELAY):
//   relay_exact_subs (audit D1): a filter with a wildcard the games never use gets SUBACK 0x80
//     (mqtt.js gamesWildcard), and a socket that has one already is closed at the next alarm (narrow).
//   relay_replay_check (audit D3): a login whose signed ts was used before by that account, or is
//     more than REPLAY_SLACK older than its newest login, gets CONNACK 5 (fresh; table logins).
//
// Retention (alarm, every PRUNE_EVERY): a chat line (fm/) older than the runtime setting
// chat_keep_h, any other retained message older than KEEP_MAX, and every retained message of an
// account that is gone or closed are deleted; sockets of such accounts and sockets that never
// signed in are closed. In between, while sockets are signed in, the alarm comes every
// RECHECK_EVERY and reads their accounts again (the same SELECT): the sockets of an account closed
// or blocked meanwhile are closed within minutes.
import { keyFor, verifySig } from '../../src/auth.js';
import { settings } from '../../src/settings.js';
import { ID_RE } from '../../src/util.js';
import {
  ROOT,
  T,
  connack,
  gamesWildcard,
  hasWildcard,
  matches,
  mayPublish,
  maySubscribe,
  okTopic,
  parseConnect,
  parsePublish,
  parseSub,
  pingresp,
  publishPacket,
  retainedIds,
  split,
  suback,
  unsuback,
} from './mqtt.js';
import { CLOCK_SLACK, relayText, signedBy } from './door.js';
import { NOSNIFF } from './front.js';
import { Listeners } from './listeners.js';

export { CLOCK_SLACK, relayText };
const HOUR = 3600 * 1000;

// Bytes of one PUBLISH's payload. The game reads none longer than 4096 (scripts/cloud.gd
// MAX_MESSAGE) and drops packets over 16384 (MAX_PACKET_IN): anything bigger is of no use to any
// phone.
export const MAX_PAYLOAD = 16 * 1024;
// Bytes of one WebSocket message: the games fill one up to 65,536 bytes (cloud.gd FLUSH_MAX) and then
// add the packet they are at, so theirs have about 82 KB at most.
export const MAX_MESSAGE = 128 * 1024;
export const CONNECT_MESSAGE = 4 * 1024; // bytes a socket may send before it signed in, all its messages together
// Bytes an account's sockets may send, all together: a new socket goes on with what is left. In a
// relayed match a phone sends about 4 KB a second in a 1 v 1, 11 KB while it talks, and in the worst
// case measured (a SQUAD of two phones, the host playing six bots, talking and firing all the time)
// 28 KB, 34 KB in the busiest second.
export const BYTES_PER_S = 64 * 1024;
export const BYTES_BURST = 256 * 1024; // at once
// Bytes of stored messages the SUBSCRIBEs of an account's sockets bring, all together. A player card has
// about 1,750 bytes, and the games keep 400 of them: five such lists one after the other.
export const STORED_PER_S = 128 * 1024;
export const STORED_BURST = 4 * 1024 * 1024; // at once
// The phones an account's messages may reach, a phone counted for each message it hears, all its sockets
// together. In a relayed match of eight phones that all talk it is about 500 a second, 960 at a socket's
// RATE_PER_S; an announce in the lobby is one for each phone there.
export const HEARD_PER_S = 1000;
export const HEARD_BURST = 4000; // at once
// An account's messages in the lobby that reach the others there: a phone announces itself about 3 times a
// minute (every 60 s, to a player new to it, when what it says changed).
export const LOBBY_PER_S = 0.1;
export const LOBBY_BURST = 10; // at once
// Bytes of an account's messages outside the rooms and groups (FAST) that reach others: announces, searches,
// invites, answers, cards, chat lines. The most a phone says there is about 6 KB a second, a room's host whom
// many ask to join.
export const SLOW_PER_S = 8 * 1024;
export const SLOW_BURST = 128 * 1024; // at once
export const SLOW_EACH = 256; // what a message counts beside its payload: its topic and what is around each one
export const MAX_RETAINED = 40000; // retained messages in all: a card of every account of a week, and what waits for who is away (raise it before max_accounts)
export const MAX_RETAINED_PAYLOAD = 8 * 1024; // bytes of one retained message (a card is at most 4096)
export const MAX_RETAINED_PER_ID = 128; // retained messages one account may have written
export const SAME_MS = HOUR; // a retained message that is stored as it is already is written again only after this
// What a row of the hub's storage counts in the daily budget (below): a row read as one packet, a row
// written as WRITE_COST. The free plan has 50 rows read a day for each row written.
export const WRITE_COST = 50;
export const HEARD_BY = 100; // for every so many phones that hear a message it counts as much again
export const MAX_SUBS = 40; // subscriptions of one connection
export const RATE_PER_S = 120; // packets a second a connection may send
// Bytes of a packet not yet whole a socket that has not signed in may hold: its first packet is the
// CONNECT, about 430 bytes in the game (a 32-character id and "<ms>.<RSA-2048 signature in base64>"),
// and both games send each packet whole in one WebSocket message.
export const CONNECT_PART = 1024;
export const MAX_CONNS = 2000; // open sockets in all: past it one that has not signed in makes room, else a new one gets 503
// Sockets from one address (fromOf) that have not signed in, or that the hub closed while their other side has
// not answered (the runtime keeps those too): past it a new one from there gets 503.
export const MAX_STRANGE = 200;
export const MAX_CONNS_PER_ID = 3; // an account's newest sockets; a fourth closes the oldest
export const CONNECT_WAIT = 30 * 1000; // a socket that has not signed in by then may be closed
// The messages that bring nothing (stray), of an account's sockets or of an address's that never signed in, all
// together: so many at once, and so many more a second. A phone sends at most 80 packets a second (cloud.gd
// SEND_RATE) and gives a line up after 10 seconds without an answer (ECHO_WAIT_MS; 6.5 in a match), so one that
// comes out of a tunnel just as the hub closes its line brings about 800 at the most, any other a hundred or two.
export const STRAY_BURST = 2000;
export const STRAY_PER_S = 1;
export const STRAY_SAVE = 20; // their count is written down after so many more
export const STRAY_PART = 16 * 1024; // a long one counts once more for every so many bytes (the games' longest: six in all)
export const STRAY_LEAST = 16; // what a message counts at least of CONNECT_MESSAGE, before the sign-in
export const SHUT_PLACE = 10 * 60 * 1000; // an address is let in no more for this (thousands of phones may share it)
// Between two ends of every line. A game comes back a second after a line that held for 30 s (cloud.gd
// STABLE_MS), and 2, 4, 8 ... seconds after one that was lost sooner: in a minute every phone is back and its
// line has held.
export const END_REST = 60 * 1000;
export const STRAY_MORE = 5000; // within END_REST so many more are borne (about what the phones' way back weighs), then there is an end all the same
export const END_WAIT = 2 * 1000; // what was written just before an end is waited for so long, at the most
export const PRUNE_EVERY = HOUR; // the retention alarm
export const RECHECK_EVERY = 5 * 60 * 1000; // the signed-in accounts read again (while there are any)
export const KEEP_MAX = 7 * 24 * HOUR; // cards, room cards, requests, answers
export const CHECK_CHUNK = 400; // account ids per database query of the alarm
export const STORE_REST = 10 * 1000; // a storage that did not answer is asked again after this
// THE REPLAY CHECK (relay_replay_check): a password signs in again for CLOCK_SLACK, so a copied one
// could sign in as its account. With the check on, the hub keeps, per account, the ts of each login
// within REPLAY_SLACK of its newest one and that newest one's time (at: its ts, never later than
// the hub's clock, so a phone whose clock runs ahead cannot shut its own later logins out). A ts
// used before, or more than REPLAY_SLACK older than the newest, is refused. The game signs a new ts
// for every login, so a phone's several sockets (MAX_CONNS_PER_ID), CONNECTs that arrive out of
// order and a phone whose estimate of the server's clock moved back a little all still get in.
export const REPLAY_SLACK = 5 * 60 * 1000;

const OPEN = 1; // the readyState of an open WebSocket
const IST_OFFSET = 330 * 60 * 1000; // IST = UTC+5:30 (as ../../src/config.js)
export const istDay = (ms) => Math.floor((ms + IST_OFFSET) / (24 * HOUR));
// Without a "save" in the secret, a socket's count is written down every 1/SAVE_PARTS of the budget.
const SAVE_PARTS = 16;
const PRUNE_KEY = 'pruneAt'; // the hub's storage: when the next retention run is due
const FULL_AGAIN = ((2 * BYTES_BURST) / BYTES_PER_S) * 1000; // ms after which what an account may send at once is all there again
const STORED_AGAIN = (STORED_BURST / STORED_PER_S) * 1000; // the same for what its SUBSCRIBEs may bring
const HEARD_AGAIN = (HEARD_BURST / HEARD_PER_S) * 1000; // and for the phones its messages may reach
const LOBBY_AGAIN = (LOBBY_BURST / LOBBY_PER_S) * 1000; // and for its messages in the lobby
const SLOW_AGAIN = (SLOW_BURST / SLOW_PER_S) * 1000; // and for those outside the rooms and groups
const STRAY_EACH = 1000 / STRAY_PER_S; // ms after which one of those that bring nothing no longer counts
const REST = 'rest'; // in the table strays: until when the lines are not ended again
const PLACE = '@'; // ... and in front of an address's part of the number (placeOf): an account's id has none
const ENDED = 'wa-relay: every line was ended, the phones open theirs again';
const STORED_ROOM = MAX_RETAINED_PAYLOAD + 1024; // less than this is no room for a stored message, however short
let unreadable = false; // the line about a secret that cannot be read: once per isolate

/**
 * The daily budget from the Worker secret RELAY_LIMITS (JSON {"day": packets an account may send
 * a day, with what counts as packets, "save": optional, packets a socket counts between two writes of
 * its count}): {day, save}; null when there is no secret, undefined when it cannot be read (no budget
 * either way).
 */
export function limitsOf(env) {
  const text = env?.RELAY_LIMITS;
  if (typeof text !== 'string' || text.trim() === '') return null;
  let v;
  try {
    v = JSON.parse(text);
  } catch {
    return undefined;
  }
  const whole = (x) => Number.isSafeInteger(x) && x > 0;
  if (v === null || typeof v !== 'object' || !whole(v.day)) return undefined;
  const save = v.save ?? Math.ceil(v.day / SAVE_PARTS);
  return whole(save) ? { day: v.day, save: Math.min(save, v.day) } : undefined;
}

// What a statement counts in the daily budget, once its rows were read: the runtime's own numbers. (A
// new retained message writes three rows, its own and one of each index; one replaced or deleted one.)
const costOf = (cursor) => cursor.rowsRead + WRITE_COST * cursor.rowsWritten;

const same = (a, b) => a.length === b.length && a.every((x, i) => x === b[i]);

// What of `burst` at once and `rate` a second an account has now, that had b.room of them at b.at.
const roomNow = (b, burst, rate, now) => Math.min(burst, b.room + (Math.max(0, now - b.at) * rate) / 1000);

// Takes n of what an account may use of a limit now (all: account id -> {room, at}), if that much is
// there; says whether it was.
function take(all, id, n, burst, rate, now) {
  const b = all.get(id) ?? { room: burst, at: now };
  b.room = roomNow(b, burst, rate, now);
  b.at = now;
  all.set(id, b);
  if (b.room < n) return false;
  b.room -= n;
  return true;
}

const LOBBY = `${ROOT}/lobby`;
const FAST = [`${ROOT}/r/`, `${ROOT}/g/`]; // the topics of matches and groups: states and voice, many a second
const FM = `${ROOT}/fm/`;
// The first text after every text that starts with prefix (prefix ends with an ASCII "/").
const past = (prefix) => prefix.slice(0, -1) + String.fromCharCode(prefix.charCodeAt(prefix.length - 1) + 1);

// Where a request comes from, as a number (FNV-1a; 0: not known): its address, an IPv6 one by its first 48
// bits. Kept in the socket's attachment only, that is in memory: the storage has 16 bits of it (placeOf).
export function fromOf(req) {
  const ip = req.headers.get('cf-connecting-ip') || '';
  const text = ip.includes(':') ? ip.split(':').slice(0, 3).join(':') : ip;
  let h = 0x811c9dc5;
  for (let i = 0; i < text.length; i++) h = Math.imul(h ^ text.charCodeAt(i), 0x01000193);
  return text === '' ? 0 : h >>> 0 || 1;
}

// An address in the table strays: the number's last 16 bits. Some 65,000 addresses share one (of IPv4 alone), so
// a row names none, and it stays no longer than its messages count and one more round of the alarm (forget).
const placeOf = (from) => PLACE + (from & 0xffff);

// The hub's behaviour on top of a Durable Object base class (index.js: cloudflare:workers'
// DurableObject; the tests: a stand-in), so it can be tested in Node.
export function makeHub(Base) {
  return class Hub extends Base {
    constructor(ctx, env) {
      super(ctx, env);
      this.ctx = ctx;
      this.env = env;
      this.conns = new Map(); // ws -> {id, subs, at, from, by, buf, first, n, sec, chain, u, ud, in}
      this.dropped = new WeakMap(); // sockets closed by the hub -> whose: what still comes from them only counts (stray)
      this.heard = null; // which sockets hear a topic (Listeners); null until a message needs it after the hub woke
      this.strange = null; // where from (fromOf) -> its sockets that count for MAX_STRANGE; null until a new one needs it after the hub woke
      this.count = null; // retained messages (counted once, then kept up to date)
      // account id -> {day, n: its count written down (undefined: not read yet), u: what its open
      // sockets counted since}; null until the budget is first needed after the hub woke
      this.budget = null;
      // account id -> {room: the bytes its sockets may send at once, at: when that was}; in memory
      // only: it is full again before a hub sleeps
      this.bytes = new Map();
      this.brought = new Map(); // account id -> the same for the stored messages its SUBSCRIBEs may bring
      this.reach = new Map(); // account id -> the same for the phones its messages may reach
      this.said = new Map(); // account id -> the same for its messages in the lobby
      this.slow = new Map(); // account id -> the same for the bytes of those outside the rooms and groups
      // whose (whose()) -> its messages that bring nothing: {full: when the last of them no longer counts (ms),
      // until: it is let in no more before this (0: it is let in), row: the two as they are written down
      // (null: they are not)}; REST: until when the lines are not ended again
      this.strays = new Map();
      this.straysRead = false; // whether those the storage keeps are in it
      this.ending = false; // every line is being ended (endAll)
      this.made = false; // whether the storage's tables are there (tables)
      this.restAt = -Infinity; // the storage is not asked before this (stored)
      this.away = false; // whether it did not answer the last time
      this.alarmAt = undefined; // the alarm set (ms; null none; undefined not read yet)
      this.pruneAt = undefined; // when the next retention run is due (undefined: not read yet)
      const lim = limitsOf(env);
      if (lim === undefined && !unreadable) {
        unreadable = true;
        console.error('wa-relay: RELAY_LIMITS cannot be read: no daily budget');
      }
      this.lim = lim || null;
      ctx.blockConcurrencyWhile(async () => {
        this.stored(null, () => null);
        try {
          this.alarmAt = await ctx.storage.getAlarm();
          if (this.alarmAt === null) {
            this.pruneAt = Date.now() + PRUNE_EVERY;
            await ctx.storage.put(PRUNE_KEY, this.pruneAt);
            await this.wakeAt(this.pruneAt);
          }
        } catch {
          this.alarmAt = undefined; // (the next sign-in asks again: soon)
        }
      });
    }

    tables(sql) {
      sql.exec('CREATE TABLE IF NOT EXISTS retained (topic TEXT PRIMARY KEY, payload BLOB NOT NULL, at INTEGER NOT NULL)');
      // the writer's id is a retained topic's last 32 characters (mayPublish)
      sql.exec('CREATE INDEX IF NOT EXISTS retained_by ON retained (substr(topic, -32))');
      sql.exec('CREATE TABLE IF NOT EXISTS budget (id TEXT PRIMARY KEY, day INTEGER NOT NULL, n INTEGER NOT NULL) WITHOUT ROWID');
      // THE REPLAY CHECK's logins (only while relay_replay_check is on): account, signed ts, at
      sql.exec('CREATE TABLE IF NOT EXISTS logins (id TEXT NOT NULL, ts INTEGER NOT NULL, at INTEGER NOT NULL, PRIMARY KEY (id, ts)) WITHOUT ROWID');
      // whose messages that bring nothing count, how long, and until when it is let in no more (stray)
      sql.exec('CREATE TABLE IF NOT EXISTS strays (who TEXT PRIMARY KEY, until INTEGER NOT NULL, full INTEGER NOT NULL) WITHOUT ROWID');
      this.made = true;
    }

    // One use of the hub's storage: what use(sql) returns, or `without` when the storage does not
    // answer (then it is not asked for STORE_REST; one line in the log until it answers again).
    stored(without, use) {
      const now = Date.now();
      if (now < this.restAt) return without;
      try {
        const { sql } = this.ctx.storage;
        if (!this.made) this.tables(sql);
        const out = use(sql);
        this.away = false;
        return out;
      } catch (e) {
        if (!this.away) console.error('wa-relay: the hub goes on without its storage:', e && e.message ? e.message : String(e));
        this.away = true;
        this.restAt = now + STORE_REST;
        return without;
      }
    }

    // Sets the alarm. When that fails, whether one is set is read again before the next.
    async wakeAt(at) {
      this.alarmAt = at;
      try {
        await this.ctx.storage.setAlarm(at);
      } catch (e) {
        this.alarmAt = undefined;
        throw e;
      }
    }

    async fetch(req) {
      const now = Date.now();
      const by = signedBy(req);
      // (as its CONNECT would be: one that is let in no more, or whose budget is used up for the day)
      if (by && (this.isShut(by, now) || this.spent(by, now))) return new Response('no', { status: 403, headers: NOSNIFF });
      const pair = new WebSocketPair();
      if (!this.accept(pair[1], now, fromOf(req), by)) return new Response('full', { status: 503, headers: NOSNIFF });
      const proto = req.headers.get('sec-websocket-protocol') || '';
      const headers = proto.split(',').map((s) => s.trim()).includes('mqtt') ? { 'sec-websocket-protocol': 'mqtt' } : {};
      return new Response(null, { status: 101, webSocket: pair[0], headers });
    }

    // Takes a new socket; false when its address is let in no more for a while (one whose request brought a
    // sign-in comes in all the same; those whose address is not known are one address), when there are
    // MAX_STRANGE from it already, or when every place has a signed-in socket. In a full hub one that has not
    // signed in makes room (1011: a phone tries again at once): of the address with the most of them the one
    // that has waited longest. by: the account whose sign-in its request brought: the socket signs in as no
    // other.
    accept(ws, now, from = 0, by = '') {
      if (!by && this.isShut(placeOf(from), now)) return false;
      const has = (addr) => this.strangers().get(addr)?.size ?? 0;
      if (has(from) >= MAX_STRANGE) return false;
      const all = this.open();
      if (all.length >= MAX_CONNS) {
        let first = null;
        let most = 0;
        for (const w of all) {
          const c = this.conn(w);
          const n = has(c.from);
          if (c.id || (first !== null && (n < most || (n === most && c.at >= this.conn(first).at)))) continue;
          first = w;
          most = n;
        }
        if (first === null) return false;
        this.drop(first, 1011);
      }
      this.ctx.acceptWebSocket(ws);
      ws.serializeAttachment({ id: '', subs: [], at: now, ...(from ? { from } : {}), ...(by ? { by } : {}) });
      this.counts(ws, from, true);
      return true;
    }

    // The sockets that count for their address (MAX_STRANGE), put together from the runtime's list at the first
    // new socket after the hub woke, then kept as they change.
    strangers() {
      if (this.strange === null) {
        this.strange = new Map();
        for (const w of this.ctx.getWebSockets()) {
          const a = w.deserializeAttachment() || {};
          if (!a.id || w.readyState !== OPEN) this.counts(w, a.from, true);
        }
      }
      return this.strange;
    }

    // Whether a socket counts for its address from now on (from: 0 or none: its address is not known).
    counts(ws, from, does) {
      if (this.strange === null || !from) return;
      const all = this.strange.get(from) ?? new Set();
      if (does) all.add(ws);
      else all.delete(ws);
      if (all.size > 0) this.strange.set(from, all);
      else this.strange.delete(from);
    }

    // The open sockets. The runtime also lists the ones the hub has closed, as long as their other side
    // has not answered: those take no place here and are not looked at again.
    open() {
      return this.ctx.getWebSockets().filter((w) => w.readyState === OPEN);
    }

    conn(ws) {
      let c = this.conns.get(ws);
      if (!c) {
        const a = ws.deserializeAttachment() || {};
        // first: the bytes it sent before it signed in; u, ud: as save(); in: whether u is in its
        // account's count (this.budget) already
        c = { id: a.id || '', subs: a.subs || [], at: a.at || 0, from: a.from || 0, by: a.by || '', buf: new Uint8Array(0), first: 0, n: 0, sec: 0, chain: Promise.resolve(), u: a.u || 0, ud: a.ud || 0, in: false, dirty: false };
        this.conns.set(ws, c);
        if (this.heard) this.hear(ws, c.subs);
      }
      return c;
    }

    // A socket listens to these filters too.
    hear(ws, filters) {
      if (!this.dropped.has(ws)) for (const f of filters) this.heard.add(ws, f);
    }

    // Which sockets hear a topic: put together from every socket's subscriptions at the first message
    // after the hub woke, then kept as they change.
    listeners() {
      if (this.heard === null) {
        for (const w of this.open()) this.conn(w);
        this.heard = new Listeners();
        for (const [w, c] of this.conns) this.hear(w, c.subs);
      }
      return this.heard;
    }

    // The attachment of a socket that has signed in: its account, subscriptions, accept time and where it
    // came from; with a budget, what it counted and has not written down (u) and the day of that count
    // (ud). A count that changed (dirty) is saved once at the end of the message that changed it (receive).
    save(ws, c) {
      const a = { id: c.id, subs: c.subs, at: c.at };
      if (c.from) a.from = c.from;
      if (c.ud) {
        a.u = c.u;
        a.ud = c.ud;
      }
      c.dirty = false;
      ws.serializeAttachment(a);
    }

    // code: 1000, but for a fault on this side (1011).
    drop(ws, code = 1000) {
      if (ws.readyState === OPEN) this.counts(ws, this.conn(ws).from, true); // until its other side has answered (gone)
      const whose = this.whose(ws);
      this.closing(ws);
      this.dropped.set(ws, whose);
      try {
        ws.close(code, 'bye');
      } catch {
        /* closed */
      }
    }

    // A connection's messages are handled one after the other, even while a login waits for the
    // database. Their bytes are counted as they come: what is past a limit does not wait for its turn.
    // (Text: MQTT's packets come in binary messages only; both games send no other.)
    webSocketMessage(ws, msg) {
      const now = Date.now();
      const size = typeof msg === 'string' ? msg.length : msg.byteLength;
      if (this.dropped.has(ws) || ws.readyState !== OPEN) return this.stray(ws, now, size);
      const c = this.conn(ws);
      // (the games send their CONNECT and wait for the answer, and no message as long as that)
      if ((!c.id && c.first > 0) || size > MAX_MESSAGE) {
        const done = this.stray(ws, now, size);
        if (this.dropped.has(ws)) return done;
      }
      if (typeof msg === 'string' || !this.mayTake(c, size, now)) return this.drop(ws);
      c.chain = c.chain.then(() => this.receive(ws, c, msg)).catch(() => this.drop(ws, 1011));
      return c.chain;
    }

    // Whether a socket may send `size` bytes more now.
    mayTake(c, size, now) {
      if (!c.id) return (c.first += Math.max(size, STRAY_LEAST)) <= CONNECT_MESSAGE;
      const b = this.bytes.get(c.id) ?? { room: BYTES_BURST, at: now };
      b.room = Math.max(-BYTES_BURST, roomNow(b, BYTES_BURST, BYTES_PER_S, now) - size); // (what goes over is owed)
      b.at = now;
      this.bytes.set(c.id, b);
      return size <= MAX_MESSAGE && b.room >= 0;
    }

    // Whose a socket is: its account's, the one's whose sign-in its request brought, else its address's.
    whose(ws) {
      const c = this.conns.get(ws) ?? ws.deserializeAttachment() ?? {};
      return c.id || c.by || placeOf(c.from || 0);
    }

    // A message of `size` bytes that brings nothing: it only counts. One more of them than an account or an address
    // may send, and it is let in no more. When a closed socket goes on then, every line is ended; within END_REST
    // of the last time, and while nobody can be written down, only after STRAY_MORE of them.
    async stray(ws, now, size) {
      if (this.ending) return; // (its line ends as well: nothing more is counted or written)
      const closed = this.dropped.has(ws) || ws.readyState !== OPEN;
      const who = this.dropped.get(ws) ?? this.whose(ws);
      if (closed) this.dropped.set(ws, who); // (the hub may have slept since it closed this one)
      const b = this.straysOf(who, now);
      b.full = Math.max(b.full, now) + STRAY_EACH * (1 + Math.floor(size / STRAY_PART));
      const n = (b.full - now) / STRAY_EACH;
      if (n > STRAY_BURST && b.until === 0) this.shutOut(who, b, now);
      if (b.until !== (b.row?.until ?? 0) || b.full - Math.max(b.row?.full ?? 0, now) >= STRAY_SAVE * STRAY_EACH) {
        this.writeDown(who, b);
        await this.soon(now); // (the alarm forgets it: forget)
      }
      const many = n > STRAY_BURST + STRAY_MORE || (n > STRAY_BURST && b.until === b.row?.until && !this.isShut(REST, now));
      if (closed && many) await this.endAll(now);
    }

    // Lets an account in no more until the next day (IST), or an address for SHUT_PLACE, and closes its open sockets.
    shutOut(who, b, now) {
      b.until = who.startsWith(PLACE) ? now + SHUT_PLACE : (istDay(now) + 1) * 24 * HOUR - IST_OFFSET;
      for (const w of this.open()) if (this.whose(w) === who) this.drop(w);
    }

    // What this.strays has about one: once it is let in again its count starts anew.
    straysOf(who, now) {
      this.readStrays();
      let b = this.strays.get(who);
      if (b === undefined) this.strays.set(who, (b = { full: 0, until: 0, row: null }));
      else if (b.until > 0 && b.until <= now) b.full = b.until = 0;
      return b;
    }

    // Whether an account or an address is let in no more now.
    isShut(who, now) {
      this.readStrays();
      return (this.strays.get(who)?.until ?? 0) > now;
    }

    // (Once after the hub woke. While the storage does not answer, they are counted in memory alone.)
    readStrays() {
      this.straysRead ||= this.stored(false, (sql) => {
        for (const { who, until, full } of sql.exec('SELECT who, until, full FROM strays')) {
          const b = this.strays.get(who);
          this.strays.set(who, { full: Math.max(full, b?.full ?? 0), until: Math.max(until, b?.until ?? 0), row: { until, full } });
        }
        return true;
      });
    }

    writeDown(who, b) {
      const { until, full } = b;
      this.stored(null, (sql) => {
        sql.exec(
          'INSERT INTO strays (who, until, full) VALUES (?, ?, ?) ON CONFLICT (who) DO UPDATE SET until = excluded.until, full = excluded.full',
          who, until, full,
        );
        b.row = { until, full };
      });
    }

    // Forgets those that are let in again and those that no longer count; says whether the storage keeps an address.
    forget(now) {
      this.readStrays();
      const over = [...this.strays].filter(([, b]) => (b.until || b.full) <= now);
      const gone = (sql) => sql.exec('DELETE FROM strays WHERE (until > 0 AND until <= ?) OR (until = 0 AND full <= ?)', now, now);
      if (over.every(([, b]) => b.row === null) || this.stored(null, gone)) for (const [who] of over) this.strays.delete(who);
      return [...this.strays].some(([who, b]) => b.row !== null && who.startsWith(PLACE));
    }

    // Ends every line the hub has: the runtime ends this object and all its sockets, and the next request starts
    // it anew. What only the sockets know is written down first, the budget's counts: the subscriptions come
    // again with each phone, and the stored messages, the logins, who is let in no more and the alarm are in the
    // storage already. (What was written is waited for, END_WAIT at the most: abort() drops the rest.)
    async endAll(now) {
      if (this.ending) return;
      this.ending = true;
      const rest = this.straysOf(REST, now);
      rest.until = now + END_REST;
      this.writeDown(REST, rest);
      for (const w of this.open()) this.flush(w, this.conn(w), now);
      let timer;
      try {
        await Promise.race([this.ctx.storage.sync(), new Promise((ok) => (timer = setTimeout(ok, END_WAIT)))]);
      } catch {
        /* it does not answer */
      }
      clearTimeout(timer);
      console.error(ENDED);
      this.ctx.abort(ENDED);
    }

    async receive(ws, c, msg) {
      if (this.conns.get(ws) !== c) return; // dropped meanwhile
      const now = Date.now();
      const sec = Math.floor(now / 1000);
      if (sec !== c.sec) {
        c.sec = sec;
        c.n = 0;
      }
      const data = new Uint8Array(msg);
      let buf = data;
      if (c.buf.length) {
        buf = new Uint8Array(c.buf.length + data.length);
        buf.set(c.buf, 0);
        buf.set(data, c.buf.length);
      }
      // (one packet over the second's is enough to see it: the rest of the message is not cut up)
      const { packets, rest, bad } = split(buf, MAX_PAYLOAD + 512, RATE_PER_S);
      if (bad) return this.drop(ws);
      c.buf = rest.length ? rest.slice() : new Uint8Array(0);
      if (packets.length === 0) {
        // a message without a whole packet counts as one: toward the rate, and once signed in
        // toward the budget; before sign-in the CONNECT comes whole within CONNECT_PART bytes
        if (++c.n > RATE_PER_S) return this.drop(ws);
        if (!c.id) return c.buf.length > CONNECT_PART ? this.drop(ws) : undefined;
        if (!this.spend(ws, c, now)) return this.cut(c.id);
      }
      for (const p of packets) {
        if (++c.n > RATE_PER_S) return this.drop(ws);
        if (!c.id) {
          if (p.type !== T.CONNECT) return this.drop(ws);
          const who = await this.login(p.body, now, c.by);
          if (this.conns.get(ws) !== c) return; // it hung up meanwhile
          if (who === undefined) return this.drop(ws, 1011);
          if (who === null) {
            ws.send(connack(5));
            return this.drop(ws);
          }
          c.id = who.id;
          this.counts(ws, c.from, false);
          this.save(ws, c);
          if (who.cost > 0 && !this.spend(ws, c, now, who.cost)) return this.cut(c.id);
          ws.send(connack(0));
          this.onlyNewest(ws, c.id);
          await this.soon(now);
          continue;
        }
        const size = 1 + Math.floor(p.body.length / 1024);
        if (!this.spend(ws, c, now, size)) return this.cut(c.id);
        switch (p.type) {
          case T.PUBLISH: {
            const m = parsePublish(p.flags, p.body);
            if (!m || !okTopic(m.topic) || m.payload.length > MAX_PAYLOAD) return this.drop(ws);
            const empty = m.payload.length === 0;
            if (!mayPublish(c.id, m.topic, m.retain, empty)) break; // refused: not stored, not sent
            if (m.retain && !this.spend(ws, c, now, this.stored(0, (sql) => this.keep(sql, m.topic, m.payload, now)))) return this.cut(c.id);
            const more = size * Math.floor(this.fanout(ws, c.id, m.topic, m.payload, now) / HEARD_BY);
            if (more > 0 && !this.spend(ws, c, now, more)) return this.cut(c.id);
            break;
          }
          case T.SUBSCRIBE: {
            const s = parseSub(p.body, true, MAX_SUBS);
            if (!s || !s.topics.every((t) => okTopic(t, true))) return this.drop(ws);
            // (the settings only for a filter with a wildcard: read at most once every 30 s)
            const exact = s.topics.some(hasWildcard) && (await settings(this.env, now)).relay_exact_subs === true;
            if (this.conns.get(ws) !== c) return; // it hung up meanwhile
            const codes = s.topics.map((t) => (maySubscribe(c.id, t) && (!exact || gamesWildcard(c.id, t)) ? 0 : 0x80));
            // what the connection listens to already brings no stored messages again
            const added = [...new Set(s.topics.filter((t, i) => codes[i] === 0 && !c.subs.includes(t)))];
            c.subs.push(...added);
            if (c.subs.length > MAX_SUBS) return this.drop(ws);
            if (this.heard) this.hear(ws, added);
            this.save(ws, c);
            ws.send(suback(s.pid, codes));
            for (const t of added) if (!this.spend(ws, c, now, this.stored(0, (sql) => this.sendRetained(sql, ws, t, c.id, now)))) return this.cut(c.id);
            break;
          }
          case T.UNSUBSCRIBE: {
            const s = parseSub(p.body, false, MAX_SUBS);
            if (!s) return this.drop(ws);
            c.subs = c.subs.filter((t) => !s.topics.includes(t));
            if (this.heard) for (const t of s.topics) this.heard.remove(ws, t);
            this.save(ws, c);
            ws.send(unsuback(s.pid));
            break;
          }
          case T.PINGREQ:
            ws.send(pingresp());
            break;
          default: // DISCONNECT, a second CONNECT, anything else
            return this.drop(ws);
        }
      }
      if (c.dirty) this.save(ws, c);
    }

    // Who signs in: {id, cost: what its rows count in the budget}; null: refused; undefined: the
    // database did not answer. by: the account the socket was opened for, if any.
    async login(body, now, by = '') {
      const m = parseConnect(body);
      if (!m || !ID_RE.test(m.user) || (by && m.user !== by)) return null;
      const dot = m.pass.indexOf('.');
      if (dot < 1) return null;
      const tsText = m.pass.slice(0, dot);
      const ts = Number(tsText);
      if (!/^[1-9][0-9]{0,15}$/.test(tsText) || !Number.isSafeInteger(ts) || Math.abs(ts - now) > CLOCK_SLACK) return null;
      if (this.isShut(m.user, now) || this.spent(m.user, now)) return null; // let in no more, or its budget is used up for the day
      const cfg = settings(this.env, now); // (alongside the account's row: no wait of its own; never fails)
      let a;
      try {
        a = await this.env.DB.prepare('SELECT pk FROM accounts WHERE id = ?1 AND closed = 0').bind(m.user).first();
      } catch {
        return undefined;
      }
      if (!a) return null;
      const key = await keyFor(m.user, a.pk);
      if (!key || !(await verifySig(key, relayText(tsText), m.pass.slice(dot + 1)))) return null;
      const replay = (await cfg).relay_replay_check === true;
      // again after the waits: the account may be let in no more by now, or its other sockets may have used
      // its budget up (the check above saves the database read)
      if (this.isShut(m.user, Date.now()) || this.spent(m.user, Date.now())) return null;
      const cost = replay ? this.fresh(m.user, ts, Date.now()) : 0;
      return cost === null ? null : { id: m.user, cost };
    }

    // THE REPLAY CHECK: null when ts is not new for the account, else it is kept, and what that counts
    // in the budget. Run after every wait of the login and without one of its own, so two logins with
    // one password cannot both pass.
    fresh(id, ts, now) {
      const { sql } = this.ctx.storage;
      const kept = sql.exec('SELECT ts, at FROM logins WHERE id = ?', id);
      let newest = -Infinity;
      for (const r of kept) {
        if (r.ts === ts) return null;
        if (r.at > newest) newest = r.at;
      }
      if (ts <= newest - REPLAY_SLACK) return null;
      const at = Math.min(ts, now);
      const top = Math.max(newest, at);
      const added = sql.exec('INSERT INTO logins (id, ts, at) VALUES (?, ?, ?)', id, ts, at);
      // (what the slack refuses anyway goes; the newest stays)
      const gone = sql.exec('DELETE FROM logins WHERE id = ? AND ts <= ? AND at < ?', id, top - REPLAY_SLACK, top);
      return costOf(kept) + costOf(added) + costOf(gone);
    }

    // The accounts' counts: built at the first need after the hub woke, from what the open sockets
    // counted and have not written down (their attachments), summed by account.
    accounts(now) {
      if (this.budget === null) {
        this.budget = new Map();
        const day = istDay(now);
        for (const w of this.open()) {
          const c = this.conn(w);
          if (!c.id || c.ud !== day || c.u <= 0 || c.in) continue;
          const b = this.budget.get(c.id) ?? { day, n: undefined, u: 0 };
          b.u += c.u;
          c.in = true;
          this.budget.set(c.id, b);
        }
      }
      return this.budget;
    }

    // The account's count for the day: {day, n (written down: read from storage once; a new day
    // starts at 0; undefined while the storage does not answer), u (counted by its open sockets
    // since)}. keep: remember it (only for a signed-in account: a login's claimed id is not kept).
    tally(id, now, keep) {
      const day = istDay(now);
      const all = this.accounts(now);
      let b = all.get(id);
      if (!b || b.day !== day) {
        b = { day, n: undefined, u: 0 };
        if (keep) all.set(id, b);
      }
      if (b.n === undefined) {
        b.n = this.stored(undefined, (sql) => {
          const row = sql.exec('SELECT day, n FROM budget WHERE id = ?', id).toArray()[0];
          return row && row.day === day ? row.n : 0;
        });
      }
      return b;
    }

    // A packet of the account's budget, or the rows read and written for it (cost: what it counts),
    // counted by the socket that sent it: false when the account went past the budget (none: always
    // true). The socket writes its count down every lim.save packets (and when it closes: flush); its
    // attachment takes the count at the end of the message (dirty).
    spend(ws, c, now, cost = 1) {
      const lim = this.lim;
      if (!lim) return true;
      const day = istDay(now);
      const b = this.tally(c.id, now, true);
      if (c.ud !== day) {
        c.u = 0; // what it counted on a day before
        c.ud = day;
      } else if (!c.in) b.u += c.u; // what it counted before, not in the account's count yet
      c.in = true;
      c.u += cost;
      b.u += cost;
      c.dirty = true;
      if (c.u >= lim.save) this.flush(ws, c, now);
      return (b.n ?? 0) + b.u <= lim.day;
    }

    // Writes down what a socket counted and has not written yet, and the row that takes; its
    // attachment says so. (Without the storage it stays the socket's own count.)
    flush(ws, c, now) {
      if (!this.lim || !c.id) return;
      const day = istDay(now);
      if (c.u > 0 && c.ud === day) {
        const n = c.u + WRITE_COST;
        const written = this.stored(null, (sql) =>
          sql.exec(
            'INSERT INTO budget (id, day, n) VALUES (?, ?, ?) ON CONFLICT (id) DO UPDATE SET n = CASE WHEN day = excluded.day THEN n + excluded.n ELSE excluded.n END, day = excluded.day',
            c.id,
            day,
            n,
          ),
        );
        if (!written) return;
        const b = this.budget?.get(c.id);
        if (b && b.day === day) {
          if (b.n !== undefined) b.n += n;
          if (c.in) b.u -= c.u;
        }
      }
      c.u = 0;
      c.ud = day;
      c.in = true;
      try {
        this.save(ws, c);
      } catch {
        /* closed */
      }
    }

    // A socket that closes: what it counted is written down (without the storage only the hub's memory
    // keeps it, the socket closes all the same) and the hub forgets the socket.
    closing(ws) {
      try {
        const c = this.conn(ws);
        if (this.heard) for (const f of c.subs) this.heard.remove(ws, f);
        this.flush(ws, c, Date.now());
      } catch {
        /* not written down */
      }
      this.conns.delete(ws);
    }

    // Whether the account's budget for the day is used up (then its logins are refused).
    spent(id, now) {
      if (this.lim === null) return false;
      const b = this.tally(id, now, false);
      return (b.n ?? 0) + b.u > this.lim.day;
    }

    // Past the budget: every socket of the account closes (each writes its count down). One line in
    // the log, without the id.
    cut(id) {
      for (const w of this.open()) if (this.conn(w).id === id) this.drop(w);
      console.error('wa-relay: an account used up its daily budget');
    }

    // A socket signed in: the alarm comes within RECHECK_EVERY (the re-check of its account).
    async soon(now) {
      try {
        if (this.alarmAt === undefined) this.alarmAt = await this.ctx.storage.getAlarm();
        if (this.alarmAt === null || this.alarmAt > now + RECHECK_EVERY) await this.wakeAt(now + RECHECK_EVERY);
      } catch {
        /* the alarm set stays */
      }
    }

    // An account keeps its MAX_CONNS_PER_ID newest sockets (a phone that changed networks may leave
    // a dead one behind).
    onlyNewest(ws, id) {
      const others = this.open().filter((w) => w !== ws && this.conn(w).id === id);
      others.sort((x, y) => this.conn(y).at - this.conn(x).at);
      for (const w of others.slice(MAX_CONNS_PER_ID - 1)) this.drop(w);
    }

    // Stores (or with an empty payload deletes) the retained copy of a topic mayRetain allowed, and
    // returns what that counts in the budget. A message over the limits is not stored, nor is one that
    // is stored as it is already, for SAME_MS (both are still passed on to who is listening now).
    keep(sql, topic, payload, now) {
      if (payload.length > MAX_RETAINED_PAYLOAD) return 0;
      const look = sql.exec('SELECT payload, at FROM retained WHERE topic = ?', topic);
      const [had] = look.toArray();
      let cost = costOf(look);
      if (payload.length === 0) {
        if (had) {
          cost += costOf(sql.exec('DELETE FROM retained WHERE topic = ?', topic));
          if (this.count !== null) this.count--;
        }
        return cost;
      }
      if (had) {
        if (now - had.at < SAME_MS && same(new Uint8Array(had.payload), payload)) return cost;
      } else {
        if (this.count === null) {
          // (counted once for everybody: nobody's own budget pays for it)
          this.count = sql.exec('SELECT COUNT(*) AS n FROM retained').one().n;
        }
        if (this.count >= MAX_RETAINED) return cost;
        const mine = sql.exec('SELECT COUNT(*) AS n FROM retained WHERE substr(topic, -32) = ?', topic.slice(-32));
        const { n } = mine.one();
        cost += costOf(mine);
        if (n >= MAX_RETAINED_PER_ID) return cost;
      }
      cost += costOf(
        sql.exec(
          'INSERT INTO retained (topic, payload, at) VALUES (?, ?, ?) ON CONFLICT (topic) DO UPDATE SET payload = excluded.payload, at = excluded.at',
          topic,
          payload,
          now,
        ),
      );
      if (!had && this.count !== null) this.count++;
      return cost;
    }

    // The retained messages a new subscription matches, flagged retained, as long as the account has
    // room for them (STORED_PER_S, STORED_BURST: the rest is neither read nor sent); returns what
    // reading them counts in the budget. Read by the primary key: the filter's text up to its first
    // wildcard as a range.
    sendRetained(sql, ws, filter, id, now) {
      const b = this.brought.get(id) ?? { room: STORED_BURST, at: now };
      b.room = roomNow(b, STORED_BURST, STORED_PER_S, now);
      b.at = now;
      this.brought.set(id, b);
      if (b.room < STORED_ROOM) return 0;
      const cut = filter.search(/[+#]/);
      const rows =
        cut < 0
          ? sql.exec('SELECT topic, payload FROM retained WHERE topic = ?', filter)
          : sql.exec('SELECT topic, payload FROM retained WHERE topic >= ? AND topic < ?', filter.slice(0, cut), past(filter.slice(0, cut)));
      for (const r of rows) {
        if (cut >= 0 && !matches(filter, r.topic)) continue;
        const out = publishPacket(r.topic, new Uint8Array(r.payload), true);
        try {
          ws.send(out);
        } catch {
          break; // gone
        }
        b.room -= out.length;
        if (b.room < STORED_ROOM) break;
      }
      return costOf(rows);
    }

    // Sends an account's message to every socket that hears its topic, while its limits allow (HEARD_PER_S;
    // in the lobby LOBBY_PER_S too; outside the rooms and groups SLOW_PER_S too), else to the socket it came
    // from only, if that hears it: the games time their link by their own announce. Returns how many got it.
    fanout(from, id, topic, payload, now) {
      let to = this.listeners().of(topic);
      let n = to.size ?? 0;
      if (n === 0) return 0;
      const far =
        (FAST.some((start) => topic.startsWith(start)) || take(this.slow, id, payload.length + SLOW_EACH, SLOW_BURST, SLOW_PER_S, now)) &&
        (topic !== LOBBY || take(this.said, id, 1, LOBBY_BURST, LOBBY_PER_S, now)) &&
        take(this.reach, id, n, HEARD_BURST, HEARD_PER_S, now);
      if (!far) {
        to = to.has(from) ? [from] : [];
        n = to.length;
      }
      const out = publishPacket(topic, payload, false);
      for (const ws of to) {
        try {
          ws.send(out);
        } catch {
          /* gone */
        }
      }
      return n;
    }

    async webSocketClose(ws) {
      this.gone(ws);
      try {
        ws.close(1000, 'bye');
      } catch {
        /* closed already */
      }
    }

    async webSocketError(ws) {
      this.gone(ws);
    }

    // A socket the phone closed (or that broke), or whose phone answered the hub's close (then the hub is
    // done with it already: drop).
    gone(ws) {
      this.counts(ws, (this.conns.get(ws) ?? ws.deserializeAttachment())?.from, false);
      if (this.dropped.has(ws)) this.conns.delete(ws);
      else this.closing(ws);
    }

    // The alarm: the retention run when it is due (every PRUNE_EVERY), else the re-check of the
    // signed-in accounts; before either a look at the filters (narrow). Then the next one: in
    // RECHECK_EVERY while sockets are signed in or an address is in the table strays (its number stays in the
    // storage no longer than that once it is over), else when the retention run is due. Throws only when the
    // alarm cannot be set (the runtime calls it again).
    async alarm() {
      const now = Date.now();
      for (const [id, b] of this.bytes) if (now - b.at >= FULL_AGAIN) this.bytes.delete(id);
      for (const [id, b] of this.brought) if (now - b.at >= STORED_AGAIN) this.brought.delete(id);
      for (const [id, b] of this.reach) if (now - b.at >= HEARD_AGAIN) this.reach.delete(id);
      for (const [id, b] of this.said) if (now - b.at >= LOBBY_AGAIN) this.said.delete(id);
      for (const [id, b] of this.slow) if (now - b.at >= SLOW_AGAIN) this.slow.delete(id);
      const places = this.forget(now);
      this.strange = null; // (counted anew at the next new socket)
      try {
        await this.narrow(now);
        if (this.pruneAt === undefined) this.pruneAt = (await this.ctx.storage.get(PRUNE_KEY)) ?? 0;
        if (now >= this.pruneAt) {
          this.pruneAt = now + PRUNE_EVERY; // first: a run that fails is not repeated at once
          await this.ctx.storage.put(PRUNE_KEY, this.pruneAt);
          await this.prune(now);
        } else await this.recheck(now);
      } catch (e) {
        console.error('wa-relay: the alarm failed:', e && e.message ? e.message : String(e));
      } finally {
        const later = Date.now();
        const due = this.pruneAt > later ? this.pruneAt : later + PRUNE_EVERY;
        const busy = places || this.open().some((w) => this.conn(w).id);
        await this.wakeAt(busy ? Math.min(due, later + RECHECK_EVERY) : due);
      }
    }

    async prune(now) {
      const sql = this.ctx.storage.sql;
      const cfg = await settings(this.env, now);
      sql.exec('DELETE FROM retained WHERE topic >= ? AND topic < ? AND at < ?', FM, past(FM), now - cfg.chat_keep_h * HOUR);
      sql.exec('DELETE FROM retained WHERE at < ?', now - KEEP_MAX);
      // the budgets of the days before
      const today = istDay(now);
      sql.exec('DELETE FROM budget WHERE day < ?', today);
      // logins whose ts the clock check refuses anyway (THE REPLAY CHECK)
      sql.exec('DELETE FROM logins WHERE ts < ?', now - CLOCK_SLACK);
      for (const [id, b] of this.budget ?? []) if (b.day < today) this.budget.delete(id);
      // whose: the retained topics' accounts and the signed-in sockets' accounts
      const topics = new Map(); // topic -> its ids (null: nothing may keep it)
      for (const r of sql.exec('SELECT topic FROM retained')) topics.set(r.topic, retainedIds(r.topic));
      const sockets = this.signedIn(now);
      const ids = new Set(sockets.map((s) => s[1]));
      for (const list of topics.values()) for (const id of list || []) if (ID_RE.test(id)) ids.add(id);
      const open = await this.openAccounts([...ids]);
      for (const [topic, list] of topics) {
        if (list === null || (open && !list.every((id) => open.has(id)))) sql.exec('DELETE FROM retained WHERE topic = ?', topic);
      }
      if (open) for (const [w, id] of sockets) if (!open.has(id)) this.drop(w);
      this.count = null;
    }

    // While relay_exact_subs is on: closes the sockets that have a filter with a wildcard the games never
    // use (they subscribed before it was on, or while the settings could not be read). The settings are
    // read only when there is such a socket.
    async narrow(now) {
      const wide = (w) => {
        const c = this.conn(w);
        return c.subs.some((t) => !gamesWildcard(c.id, t));
      };
      if (!this.open().some(wide) || (await settings(this.env, now)).relay_exact_subs !== true) return;
      for (const w of this.open()) if (wide(w)) this.drop(w);
    }

    // The re-check between two retention runs: the signed-in sockets' accounts read again; the
    // sockets of one that is gone or closed are closed (nothing when the database does not answer).
    async recheck(now) {
      const sockets = this.signedIn(now);
      if (sockets.length === 0) return;
      const open = await this.openAccounts([...new Set(sockets.map((s) => s[1]))]);
      if (open) for (const [w, id] of sockets) if (!open.has(id)) this.drop(w);
    }

    // [socket, account id] of every signed-in socket; a socket that has not signed in within
    // CONNECT_WAIT is closed.
    signedIn(now) {
      const out = [];
      for (const w of this.open()) {
        const c = this.conn(w);
        if (c.id) out.push([w, c.id]);
        else if (now - c.at >= CONNECT_WAIT) this.drop(w);
      }
      return out;
    }

    // The ids of `ids` whose account exists and is open, or null when the database does not answer
    // (then nothing is deleted for want of an account).
    async openAccounts(ids) {
      const open = new Set();
      try {
        for (let i = 0; i < ids.length; i += CHECK_CHUNK) {
          const part = JSON.stringify(ids.slice(i, i + CHECK_CHUNK));
          const r = await this.env.DB.prepare('SELECT id FROM accounts WHERE closed = 0 AND id IN (SELECT value FROM json_each(?1))').bind(part).all();
          for (const row of r.results) open.add(row.id);
        }
      } catch {
        return null;
      }
      return open;
    }
  };
}
