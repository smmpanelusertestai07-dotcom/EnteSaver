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
// MAX_PAYLOAD, more than RATE_PER_S packets a second or MAX_SUBS subscriptions close the socket.
//
// Retention (alarm, every PRUNE_EVERY): a chat line (fm/) older than the runtime setting
// chat_keep_h, any other retained message older than KEEP_MAX, and every retained message of an
// account that is gone or closed are deleted; sockets of such accounts and sockets that never
// signed in are closed.
import { keyFor, verifySig } from '../../src/auth.js';
import { settings } from '../../src/settings.js';
import { ID_RE } from '../../src/util.js';
import {
  ROOT,
  T,
  connack,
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
export const MAX_CONNS = 2000; // sockets in all: past it a new one gets 503 (after closing stale ones)
export const MAX_CONNS_PER_ID = 3; // an account's newest sockets; a fourth closes the oldest
export const CONNECT_WAIT = 30 * 1000; // a socket that has not signed in by then may be closed
export const PRUNE_EVERY = HOUR; // the retention alarm
export const KEEP_MAX = 7 * 24 * HOUR; // cards, room cards, requests, answers
export const CHECK_CHUNK = 400; // account ids per database query of the alarm

export const relayText = (ts) => `WA1\nRELAY\n/mqtt\n${ts}\n${EMPTY_SHA}`;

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
      this.conns = new Map(); // ws -> {id, subs, at, buf, n, sec, chain}
      this.dropped = new WeakSet(); // sockets closed by the hub: what still comes from them is ignored
      this.count = null; // retained messages (counted once, then kept up to date)
      ctx.blockConcurrencyWhile(async () => {
        const sql = ctx.storage.sql;
        sql.exec('CREATE TABLE IF NOT EXISTS retained (topic TEXT PRIMARY KEY, payload BLOB NOT NULL, at INTEGER NOT NULL)');
        // the writer's id is a retained topic's last 32 characters (mayPublish)
        sql.exec('CREATE INDEX IF NOT EXISTS retained_by ON retained (substr(topic, -32))');
        if ((await ctx.storage.getAlarm()) === null) await ctx.storage.setAlarm(Date.now() + PRUNE_EVERY);
      });
    }

    async fetch(req) {
      const pair = new WebSocketPair();
      if (!this.accept(pair[1], Date.now())) return new Response('full', { status: 503 });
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
        c = { id: a.id || '', subs: a.subs || [], at: a.at || 0, buf: new Uint8Array(0), n: 0, sec: 0, chain: Promise.resolve() };
        this.conns.set(ws, c);
      }
      return c;
    }

    save(ws, c) {
      ws.serializeAttachment({ id: c.id, subs: c.subs, at: c.at });
    }

    drop(ws) {
      this.conns.delete(ws);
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
          continue;
        }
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
            const codes = s.topics.map((t) => (maySubscribe(c.id, t) ? 0 : 0x80));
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
      let a;
      try {
        a = await this.env.DB.prepare('SELECT pk FROM accounts WHERE id = ?1 AND closed = 0').bind(m.user).first();
      } catch {
        return null;
      }
      if (!a) return null;
      const key = await keyFor(m.user, a.pk);
      if (!key || !(await verifySig(key, relayText(tsText), m.pass.slice(dot + 1)))) return null;
      return m.user;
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
      this.conns.delete(ws);
      try {
        ws.close(1000, 'bye');
      } catch {
        /* closed already */
      }
    }

    async webSocketError(ws) {
      this.conns.delete(ws);
    }

    // The retention alarm: never throws (it is always set again).
    async alarm() {
      try {
        await this.prune(Date.now());
      } catch (e) {
        console.error('wa-relay: prune failed:', e && e.message ? e.message : String(e));
      } finally {
        await this.ctx.storage.setAlarm(Date.now() + PRUNE_EVERY);
      }
    }

    async prune(now) {
      const sql = this.ctx.storage.sql;
      const cfg = await settings(this.env, now);
      sql.exec('DELETE FROM retained WHERE topic >= ? AND topic < ? AND at < ?', FM, past(FM), now - cfg.chat_keep_h * HOUR);
      sql.exec('DELETE FROM retained WHERE at < ?', now - KEEP_MAX);
      // whose: the retained topics' accounts and the signed-in sockets' accounts
      const topics = new Map(); // topic -> its ids (null: nothing may keep it)
      for (const r of sql.exec('SELECT topic FROM retained')) topics.set(r.topic, retainedIds(r.topic));
      const sockets = [];
      for (const w of this.ctx.getWebSockets()) {
        const c = this.conn(w);
        if (c.id) sockets.push([w, c.id]);
        else if (now - c.at >= CONNECT_WAIT) this.drop(w);
      }
      const ids = new Set(sockets.map((s) => s[1]));
      for (const list of topics.values()) for (const id of list || []) if (ID_RE.test(id)) ids.add(id);
      const open = await this.openAccounts([...ids]);
      for (const [topic, list] of topics) {
        if (list === null || (open && !list.every((id) => open.has(id)))) sql.exec('DELETE FROM retained WHERE topic = ?', topic);
      }
      if (open) for (const [w, id] of sockets) if (!open.has(id)) this.drop(w);
      this.count = null;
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
