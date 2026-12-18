// The relay's Durable Object (index.js exports it as Hub): every connection, the fan-out of QoS 0
// publishes to matching subscriptions, the retained messages and their retention. One instance
// ("hub") holds every phone. WebSocket Hibernation: a connection's account id, its subscriptions
// and its accept time live in the socket's attachment, so an idle hub costs nothing.
//
// Login: CONNECT's user name is the account id, its password "<unix ms>.<base64 signature>" over
// relayText(ms), made with the account's key (the API's signing, src/auth.js). An unknown or closed
// account, a bad signature, a time more than CLOCK_SLACK off, or a database that does not answer:
// CONNACK 5 and the socket is closed. Nothing is logged.
//
// Rules (mqtt.js): topics under ROOT; a filter of one class at a time, and of the private classes
// (u, fr, fa, fm) only the account's own (else SUBACK 0x80 for that filter); cards and requests
// published only by their writer; retained messages only as mayRetain allows, at most
// MAX_RETAINED_PAYLOAD bytes, MAX_RETAINED_PER_ID per writer and MAX_RETAINED in all. A publish
// the rules refuse is dropped without a word; a packet that breaks the protocol, a payload over
// MAX_PAYLOAD, more than RATE_PER_S packets a second (a WebSocket message without a whole packet in
// it: one), more than CONNECT_PART bytes of a packet not yet whole before the socket signed in, or
// more than MAX_SUBS subscriptions close the socket.
//
// The daily budget, only when the Worker secret RELAY_LIMITS sets one (limitsOf): every packet a
// signed-in socket sends (a WebSocket message without a whole packet in it: one) counts against
// its account's budget for the day (IST). Past it every socket of the account is closed and its
// logins are refused (CONNACK 5) until the next day. The numbers live in the secret only; without
// it, or with one that cannot be read, there is no budget. A socket keeps what it counted in its
// attachment (as its account id and subscriptions: a hub that hibernates goes on from there) and
// writes it down in the hub's own SQLite (table budget) every so often and when it closes.
//
// Two checks, each only while its runtime setting is on (both off by default; SERVER.txt THE RELAY):
//   relay_exact_subs (audit D1): a filter with a wildcard the games never use gets SUBACK 0x80
//     (mqtt.js gamesWildcard).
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
import { NOSNIFF } from './front.js';

const EMPTY_SHA = 'e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855';
const HOUR = 3600 * 1000;

export const CLOCK_SLACK = 12 * HOUR; // phones with a wrong clock still get in
// Bytes of one PUBLISH's payload. The game reads none longer than 4096 (scripts/cloud.gd
// MAX_MESSAGE) and drops packets over 16384 (MAX_PACKET_IN): anything bigger is of no use to any
// phone.
export const MAX_PAYLOAD = 16 * 1024;
export const MAX_RETAINED = 5000; // retained messages in all
export const MAX_RETAINED_PAYLOAD = 8 * 1024; // bytes of one retained message (a card is at most 4096)
export const MAX_RETAINED_PER_ID = 128; // retained messages one account may have written
export const MAX_SUBS = 40; // subscriptions of one connection
export const RATE_PER_S = 120; // packets a second a connection may send
// Bytes of a packet not yet whole a socket that has not signed in may hold: its first packet is the
// CONNECT, about 430 bytes in the game (a 32-character id and "<ms>.<RSA-2048 signature in base64>"),
// and both games send each packet whole in one WebSocket message.
export const CONNECT_PART = 1024;
export const MAX_CONNS = 2000; // sockets in all: past it a new one gets 503 (after closing stale ones)
export const MAX_CONNS_PER_ID = 3; // an account's newest sockets; a fourth closes the oldest
export const CONNECT_WAIT = 30 * 1000; // a socket that has not signed in by then may be closed
export const PRUNE_EVERY = HOUR; // the retention alarm
export const RECHECK_EVERY = 5 * 60 * 1000; // the signed-in accounts read again (while there are any)
export const KEEP_MAX = 7 * 24 * HOUR; // cards, room cards, requests, answers
export const CHECK_CHUNK = 400; // account ids per database query of the alarm
// THE REPLAY CHECK (relay_replay_check): a password signs in again for CLOCK_SLACK, so a copied one
// could sign in as its account. With the check on, the hub keeps, per account, the ts of each login
// within REPLAY_SLACK of its newest one and that newest one's time (at: its ts, never later than
// the hub's clock, so a phone whose clock runs ahead cannot shut its own later logins out). A ts
// used before, or more than REPLAY_SLACK older than the newest, is refused. The game signs a new ts
// for every login, so a phone's several sockets (MAX_CONNS_PER_ID), CONNECTs that arrive out of
// order and a phone whose estimate of the server's clock moved back a little all still get in.
export const REPLAY_SLACK = 5 * 60 * 1000;

export const relayText = (ts) => `WA1\nRELAY\n/mqtt\n${ts}\n${EMPTY_SHA}`;

const IST_OFFSET = 330 * 60 * 1000; // IST = UTC+5:30 (as ../../src/config.js)
export const istDay = (ms) => Math.floor((ms + IST_OFFSET) / (24 * HOUR));
// Without a "save" in the secret, a socket's count is written down every 1/SAVE_PARTS of the budget.
const SAVE_PARTS = 16;
const PRUNE_KEY = 'pruneAt'; // the hub's storage: when the next retention run is due
let unreadable = false; // the line about a secret that cannot be read: once per isolate

/**
 * The daily budget from the Worker secret RELAY_LIMITS (JSON {"day": packets an account may send
 * a day, "save": optional, packets a socket counts between two writes of its count}): {day, save};
 * null when there is no secret, undefined when it cannot be read (no budget either way).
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

const FM = `${ROOT}/fm/`;
// The first text after every text that starts with prefix (prefix ends with an ASCII "/").
const past = (prefix) => prefix.slice(0, -1) + String.fromCharCode(prefix.charCodeAt(prefix.length - 1) + 1);

// The hub's behaviour on top of a Durable Object base class (index.js: cloudflare:workers'
// DurableObject; the tests: a stand-in), so it can be tested in Node.
export function makeHub(Base) {
  return class Hub extends Base {
    constructor(ctx, env) {
      super(ctx, env);
      this.ctx = ctx;
      this.env = env;
      this.conns = new Map(); // ws -> {id, subs, at, buf, n, sec, chain, u, ud, in}
      this.dropped = new WeakSet(); // sockets closed by the hub: what still comes from them is ignored
      this.count = null; // retained messages (counted once, then kept up to date)
      // account id -> {day, n: its count written down (undefined: not read yet), u: what its open
      // sockets counted since}; null until the budget is first needed after the hub woke
      this.budget = null;
      this.alarmAt = undefined; // the alarm set (ms; null none; undefined not read yet)
      this.pruneAt = undefined; // when the next retention run is due (undefined: not read yet)
      const lim = limitsOf(env);
      if (lim === undefined && !unreadable) {
        unreadable = true;
        console.error('wa-relay: RELAY_LIMITS cannot be read: no daily budget');
      }
      this.lim = lim || null;
      ctx.blockConcurrencyWhile(async () => {
        const sql = ctx.storage.sql;
        sql.exec('CREATE TABLE IF NOT EXISTS retained (topic TEXT PRIMARY KEY, payload BLOB NOT NULL, at INTEGER NOT NULL)');
        // the writer's id is a retained topic's last 32 characters (mayPublish)
        sql.exec('CREATE INDEX IF NOT EXISTS retained_by ON retained (substr(topic, -32))');
        sql.exec('CREATE TABLE IF NOT EXISTS budget (id TEXT PRIMARY KEY, day INTEGER NOT NULL, n INTEGER NOT NULL) WITHOUT ROWID');
        // THE REPLAY CHECK's logins (only while relay_replay_check is on): account, signed ts, at
        sql.exec('CREATE TABLE IF NOT EXISTS logins (id TEXT NOT NULL, ts INTEGER NOT NULL, at INTEGER NOT NULL, PRIMARY KEY (id, ts)) WITHOUT ROWID');
        this.alarmAt = await ctx.storage.getAlarm();
        if (this.alarmAt === null) {
          this.alarmAt = Date.now() + PRUNE_EVERY;
          this.pruneAt = this.alarmAt;
          await ctx.storage.put(PRUNE_KEY, this.pruneAt);
          await ctx.storage.setAlarm(this.alarmAt);
        }
      });
    }

    async fetch(req) {
      const pair = new WebSocketPair();
      if (!this.accept(pair[1], Date.now())) return new Response('full', { status: 503, headers: NOSNIFF });
      const proto = req.headers.get('sec-websocket-protocol') || '';
      const headers = proto.split(',').map((s) => s.trim()).includes('mqtt') ? { 'sec-websocket-protocol': 'mqtt' } : {};
      return new Response(null, { status: 101, webSocket: pair[0], headers });
    }

    // Takes a new socket; false when the hub is full even after closing the sockets that never
    // signed in within CONNECT_WAIT.
    accept(ws, now) {
      if (this.ctx.getWebSockets().length >= MAX_CONNS) {
        for (const w of this.ctx.getWebSockets()) {
          const c = this.conn(w);
          if (!c.id && now - c.at >= CONNECT_WAIT) this.drop(w);
        }
        if (this.ctx.getWebSockets().length >= MAX_CONNS) return false;
      }
      this.ctx.acceptWebSocket(ws);
      ws.serializeAttachment({ id: '', subs: [], at: now });
      return true;
    }

    conn(ws) {
      let c = this.conns.get(ws);
      if (!c) {
        const a = ws.deserializeAttachment() || {};
        // u, ud: as save(); in: whether u is in its account's count (this.budget) already
        c = { id: a.id || '', subs: a.subs || [], at: a.at || 0, buf: new Uint8Array(0), n: 0, sec: 0, chain: Promise.resolve(), u: a.u || 0, ud: a.ud || 0, in: false, dirty: false };
        this.conns.set(ws, c);
      }
      return c;
    }

    // The socket's attachment: its account, subscriptions and accept time; with a budget, what it
    // counted and has not written down (u) and the day of that count (ud). A count that changed
    // (dirty) is saved once at the end of the message that changed it (receive).
    save(ws, c) {
      const a = { id: c.id, subs: c.subs, at: c.at };
      if (c.ud) {
        a.u = c.u;
        a.ud = c.ud;
      }
      c.dirty = false;
      ws.serializeAttachment(a);
    }

    drop(ws) {
      this.closing(ws);
      this.dropped.add(ws);
      try {
        ws.close(1000, 'bye');
      } catch {
        /* closed */
      }
    }

    // A connection's messages are handled one after the other, even while a login waits for the
    // database.
    webSocketMessage(ws, msg) {
      if (this.dropped.has(ws)) return undefined;
      const c = this.conn(ws);
      c.chain = c.chain.then(() => this.receive(ws, c, msg)).catch(() => this.drop(ws));
      return c.chain;
    }

    async receive(ws, c, msg) {
      if (this.conns.get(ws) !== c) return; // dropped meanwhile
      const now = Date.now();
      const sec = Math.floor(now / 1000);
      if (sec !== c.sec) {
        c.sec = sec;
        c.n = 0;
      }
      const data = typeof msg === 'string' ? new TextEncoder().encode(msg) : new Uint8Array(msg);
      let buf = data;
      if (c.buf.length) {
        buf = new Uint8Array(c.buf.length + data.length);
        buf.set(c.buf, 0);
        buf.set(data, c.buf.length);
      }
      const { packets, rest, bad } = split(buf, MAX_PAYLOAD + 512);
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
          const who = await this.login(p.body, now);
          if (!who) {
            ws.send(connack(5));
            return this.drop(ws);
          }
          c.id = who;
          this.save(ws, c);
          ws.send(connack(0));
          this.onlyNewest(ws, who);
          await this.soon(now);
          continue;
        }
        if (!this.spend(ws, c, now)) return this.cut(c.id);
        switch (p.type) {
          case T.PUBLISH: {
            const m = parsePublish(p.flags, p.body);
            if (!m || !okTopic(m.topic) || m.payload.length > MAX_PAYLOAD) return this.drop(ws);
            const empty = m.payload.length === 0;
            if (!mayPublish(c.id, m.topic, m.retain, empty)) break; // refused: not stored, not sent
            if (m.retain) this.keep(m.topic, m.payload, now);
            this.fanout(m.topic, m.payload);
            break;
          }
          case T.SUBSCRIBE: {
            const s = parseSub(p.body, true);
            if (!s || !s.topics.every((t) => okTopic(t, true))) return this.drop(ws);
            // (the settings only for a filter with a wildcard: read at most once every 30 s)
            const exact = s.topics.some(hasWildcard) && (await settings(this.env, now)).relay_exact_subs === true;
            const codes = s.topics.map((t) => (maySubscribe(c.id, t) && (!exact || gamesWildcard(c.id, t)) ? 0 : 0x80));
            const granted = s.topics.filter((t, i) => codes[i] === 0);
            for (const t of granted) if (!c.subs.includes(t)) c.subs.push(t);
            if (c.subs.length > MAX_SUBS) return this.drop(ws);
            this.save(ws, c);
            ws.send(suback(s.pid, codes));
            for (const t of granted) this.sendRetained(ws, t);
            break;
          }
          case T.UNSUBSCRIBE: {
            const s = parseSub(p.body, false);
            if (!s) return this.drop(ws);
            c.subs = c.subs.filter((t) => !s.topics.includes(t));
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

    // The account id, or null (refused). A database error refuses too: the phone tries again.
    async login(body, now) {
      const m = parseConnect(body);
      if (!m || !ID_RE.test(m.user)) return null;
      const dot = m.pass.indexOf('.');
      if (dot < 1) return null;
      const tsText = m.pass.slice(0, dot);
      const ts = Number(tsText);
      if (!/^[1-9][0-9]{0,15}$/.test(tsText) || !Number.isSafeInteger(ts) || Math.abs(ts - now) > CLOCK_SLACK) return null;
      if (this.spent(m.user, now)) return null; // its budget is used up for the day
      const cfg = settings(this.env, now); // (alongside the account's row: no wait of its own; never fails)
      let a;
      try {
        a = await this.env.DB.prepare('SELECT pk FROM accounts WHERE id = ?1 AND closed = 0').bind(m.user).first();
      } catch {
        return null;
      }
      if (!a) return null;
      const key = await keyFor(m.user, a.pk);
      if (!key || !(await verifySig(key, relayText(tsText), m.pass.slice(dot + 1)))) return null;
      const replay = (await cfg).relay_replay_check === true;
      // again after the waits: the account's other sockets may have used its budget up meanwhile
      // (the check above saves the database read)
      if (this.spent(m.user, Date.now())) return null;
      if (replay && !this.fresh(m.user, ts, Date.now())) return null;
      return m.user;
    }

    // THE REPLAY CHECK: whether ts is new for the account, and if so it is kept. Run after every wait
    // of the login and without one of its own, so two logins with one password cannot both pass.
    fresh(id, ts, now) {
      const sql = this.ctx.storage.sql;
      let newest = -Infinity;
      for (const r of sql.exec('SELECT ts, at FROM logins WHERE id = ?', id)) {
        if (r.ts === ts) return false;
        if (r.at > newest) newest = r.at;
      }
      if (ts <= newest - REPLAY_SLACK) return false;
      const at = Math.min(ts, now);
      const top = Math.max(newest, at);
      sql.exec('INSERT INTO logins (id, ts, at) VALUES (?, ?, ?)', id, ts, at);
      // (what the slack refuses anyway goes; the newest stays)
      sql.exec('DELETE FROM logins WHERE id = ? AND ts <= ? AND at < ?', id, top - REPLAY_SLACK, top);
      return true;
    }

    // The accounts' counts: built at the first need after the hub woke, from what the open sockets
    // counted and have not written down (their attachments), summed by account.
    accounts(now) {
      if (this.budget === null) {
        this.budget = new Map();
        const day = istDay(now);
        for (const w of this.ctx.getWebSockets()) {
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
    // starts at 0), u (counted by its open sockets since)}. keep: remember it (only for a
    // signed-in account: a login's claimed id is not kept).
    tally(id, now, keep) {
      const day = istDay(now);
      const all = this.accounts(now);
      let b = all.get(id);
      if (!b || b.day !== day) {
        b = { day, n: undefined, u: 0 };
        if (keep) all.set(id, b);
      }
      if (b.n === undefined) {
        const row = this.ctx.storage.sql.exec('SELECT day, n FROM budget WHERE id = ?', id).toArray()[0];
        b.n = row && row.day === day ? row.n : 0;
      }
      return b;
    }

    // One packet of the account's budget, counted by the socket that sent it: false when the
    // account went past the budget (none: always true). The socket writes its count down every
    // lim.save packets (and when it closes: flush); its attachment takes the count at the end of
    // the message (dirty).
    spend(ws, c, now) {
      const lim = this.lim;
      if (!lim) return true;
      const day = istDay(now);
      const b = this.tally(c.id, now, true);
      if (c.ud !== day) {
        c.u = 0; // what it counted on a day before
        c.ud = day;
      } else if (!c.in) b.u += c.u; // what it counted before, not in the account's count yet
      c.in = true;
      c.u++;
      b.u++;
      if (c.u >= lim.save) this.flush(ws, c, now);
      else c.dirty = true;
      return b.n + b.u <= lim.day;
    }

    // Writes down what a socket counted and has not written yet; its attachment says so.
    flush(ws, c, now) {
      if (!this.lim || !c.id) return;
      const day = istDay(now);
      if (c.u > 0 && c.ud === day) {
        this.ctx.storage.sql.exec(
          'INSERT INTO budget (id, day, n) VALUES (?, ?, ?) ON CONFLICT (id) DO UPDATE SET n = CASE WHEN day = excluded.day THEN n + excluded.n ELSE excluded.n END, day = excluded.day',
          c.id,
          day,
          c.u,
        );
        const b = this.budget?.get(c.id);
        if (b && b.day === day) {
          if (b.n !== undefined) b.n += c.u;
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

    // A socket that closes: what it counted is written down (when the storage fails it is lost,
    // the socket closes all the same) and the hub forgets the socket.
    closing(ws) {
      try {
        this.flush(ws, this.conn(ws), Date.now());
      } catch {
        /* not written down */
      }
      this.conns.delete(ws);
    }

    // Whether the account's budget for the day is used up (then its logins are refused).
    spent(id, now) {
      if (this.lim === null) return false;
      const b = this.tally(id, now, false);
      return b.n + b.u > this.lim.day;
    }

    // Past the budget: every socket of the account closes (each writes its count down). One line in
    // the log, without the id.
    cut(id) {
      for (const w of this.ctx.getWebSockets()) if (this.conn(w).id === id) this.drop(w);
      console.error('wa-relay: an account used up its daily budget');
    }

    // A socket signed in: the alarm comes within RECHECK_EVERY (the re-check of its account).
    async soon(now) {
      try {
        if (this.alarmAt === undefined) this.alarmAt = await this.ctx.storage.getAlarm();
        if (this.alarmAt === null || this.alarmAt > now + RECHECK_EVERY) {
          this.alarmAt = now + RECHECK_EVERY;
          await this.ctx.storage.setAlarm(this.alarmAt);
        }
      } catch {
        /* the alarm set stays */
      }
    }

    // An account keeps its MAX_CONNS_PER_ID newest sockets (a phone that changed networks may leave
    // a dead one behind).
    onlyNewest(ws, id) {
      const others = this.ctx.getWebSockets().filter((w) => w !== ws && this.conn(w).id === id);
      others.sort((x, y) => this.conn(y).at - this.conn(x).at);
      for (const w of others.slice(MAX_CONNS_PER_ID - 1)) this.drop(w);
    }

    retainedCount() {
      if (this.count === null) this.count = this.ctx.storage.sql.exec('SELECT COUNT(*) AS n FROM retained').one().n;
      return this.count;
    }

    // Stores (or with an empty payload deletes) the retained copy of a topic mayRetain allowed.
    // A message over the limits is not stored (it is still passed on to who is listening now).
    keep(topic, payload, now) {
      const sql = this.ctx.storage.sql;
      const exists = sql.exec('SELECT 1 AS x FROM retained WHERE topic = ?', topic).toArray().length > 0;
      if (payload.length === 0) {
        if (!exists) return;
        sql.exec('DELETE FROM retained WHERE topic = ?', topic);
        if (this.count !== null) this.count--;
        return;
      }
      if (payload.length > MAX_RETAINED_PAYLOAD) return;
      if (!exists) {
        if (this.retainedCount() >= MAX_RETAINED) return;
        const mine = sql.exec('SELECT COUNT(*) AS n FROM retained WHERE substr(topic, -32) = ?', topic.slice(-32)).one().n;
        if (mine >= MAX_RETAINED_PER_ID) return;
      }
      sql.exec(
        'INSERT INTO retained (topic, payload, at) VALUES (?, ?, ?) ON CONFLICT (topic) DO UPDATE SET payload = excluded.payload, at = excluded.at',
        topic,
        payload,
        now,
      );
      if (!exists && this.count !== null) this.count++;
    }

    // The retained messages a new subscription matches, flagged retained. Read by the primary key:
    // the filter's text up to its first wildcard as a range.
    sendRetained(ws, filter) {
      const sql = this.ctx.storage.sql;
      const cut = filter.search(/[+#]/);
      const rows =
        cut < 0
          ? sql.exec('SELECT topic, payload FROM retained WHERE topic = ?', filter)
          : sql.exec('SELECT topic, payload FROM retained WHERE topic >= ? AND topic < ?', filter.slice(0, cut), past(filter.slice(0, cut)));
      for (const r of rows) {
        if (cut >= 0 && !matches(filter, r.topic)) continue;
        try {
          ws.send(publishPacket(r.topic, new Uint8Array(r.payload), true));
        } catch {
          return; // gone
        }
      }
    }

    fanout(topic, payload) {
      const out = publishPacket(topic, payload, false);
      for (const ws of this.ctx.getWebSockets()) {
        const c = this.conn(ws);
        if (c.id && c.subs.some((f) => matches(f, topic))) {
          try {
            ws.send(out);
          } catch {
            /* gone */
          }
        }
      }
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

    // A socket the phone closed (or that broke); one the hub closed (drop) is done with already.
    gone(ws) {
      if (this.dropped.has(ws)) this.conns.delete(ws);
      else this.closing(ws);
    }

    // The alarm: the retention run when it is due (every PRUNE_EVERY), else the re-check of the
    // signed-in accounts. Then the next one: in RECHECK_EVERY while sockets are signed in, else when
    // the retention run is due. Never throws (it is always set again).
    async alarm() {
      const now = Date.now();
      try {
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
        const busy = this.ctx.getWebSockets().some((w) => this.conn(w).id);
        this.alarmAt = busy ? Math.min(due, later + RECHECK_EVERY) : due;
        await this.ctx.storage.setAlarm(this.alarmAt);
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
      for (const w of this.ctx.getWebSockets()) {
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
