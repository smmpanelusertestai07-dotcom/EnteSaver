// Wolf Arena relay: the game's own MQTT-over-WebSocket relay (wss://wa-relay.../mqtt), in place of
// the free public brokers. One Durable Object (Hub, SQLite storage, WebSocket Hibernation) holds
// every connection, relays QoS 0 publishes to matching subscriptions and keeps retained messages.
// Only the game server's accounts connect: CONNECT's user name is the account id and its password
// "<unix ms>.<base64 signature>" over "WA1\nRELAY\n/mqtt\n<ms>\n<sha256 hex of nothing>", made with
// the account's key (the same signing as the API, src/auth.js); a closed or unknown account, a bad
// signature or a time more than CLOCK_SLACK off is refused (CONNACK 5). Retained writes follow
// mqtt.mayRetain (one's own card, one's own requests / answers / chat lines). Nothing is logged.
import { DurableObject } from 'cloudflare:workers';
import { keyFor, verifySig } from '../../src/auth.js';
import { ID_RE } from '../../src/util.js';
import {
  T, ROOT, connack, mayRetain, matches, okTopic, packet, parseConnect, parsePublish, parseSub, pingresp, publishPacket, split, suback, unsuback,
} from './mqtt.js';

const EMPTY_SHA = 'e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855';
export const CLOCK_SLACK = 12 * 3600 * 1000; // phones with a wrong clock still get in
export const MAX_PAYLOAD = 256 * 1024;
export const MAX_RETAINED = 5000;
export const MAX_SUBS = 40;
export const RATE_PER_S = 120; // packets a second a connection may send

export const relayText = (ts) => `WA1\nRELAY\n/mqtt\n${ts}\n${EMPTY_SHA}`;

export default {
  async fetch(req, env) {
    const url = new URL(req.url);
    if (url.pathname === '/status') return new Response('{"ok":true}', { headers: { 'content-type': 'application/json' } });
    if (url.pathname !== '/mqtt') return new Response('not found', { status: 404 });
    if ((req.headers.get('upgrade') || '').toLowerCase() !== 'websocket') return new Response('websocket only', { status: 426 });
    const id = env.HUB.idFromName('hub');
    return env.HUB.get(id, { locationHint: 'apac' }).fetch(req);
  },
};

export class Hub extends DurableObject {
  constructor(ctx, env) {
    super(ctx, env);
    this.conns = new Map(); // ws -> {id, subs, buf, n, sec}
    this.ctx.blockConcurrencyWhile(async () => {
      this.ctx.storage.sql.exec('CREATE TABLE IF NOT EXISTS retained (topic TEXT PRIMARY KEY, payload BLOB NOT NULL, at INTEGER NOT NULL)');
    });
  }

  async fetch(req) {
    const pair = new WebSocketPair();
    this.ctx.acceptWebSocket(pair[1]);
    pair[1].serializeAttachment({ id: '', subs: [] });
    const proto = req.headers.get('sec-websocket-protocol') || '';
    const headers = proto.split(',').map((s) => s.trim()).includes('mqtt') ? { 'sec-websocket-protocol': 'mqtt' } : {};
    return new Response(null, { status: 101, webSocket: pair[0], headers });
  }

  conn(ws) {
    let c = this.conns.get(ws);
    if (!c) {
      const a = ws.deserializeAttachment() || { id: '', subs: [] };
      c = { id: a.id || '', subs: a.subs || [], buf: new Uint8Array(0), n: 0, sec: 0 };
      this.conns.set(ws, c);
    }
    return c;
  }

  save(ws, c) {
    ws.serializeAttachment({ id: c.id, subs: c.subs });
  }

  drop(ws) {
    this.conns.delete(ws);
    try {
      ws.close(1000, 'bye');
    } catch {
      /* closed */
    }
  }

  async webSocketMessage(ws, msg) {
    const c = this.conn(ws);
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
        continue;
      }
      switch (p.type) {
        case T.PUBLISH: {
          const m = parsePublish(p.flags, p.body);
          if (!m || !okTopic(m.topic) || m.payload.length > MAX_PAYLOAD) return this.drop(ws);
          if (m.retain) {
            if (!mayRetain(c.id, m.topic, m.payload.length === 0)) break; // refused: not stored, not sent
            this.keep(m.topic, m.payload, now);
          }
          this.fanout(m.topic, m.payload);
          break;
        }
        case T.SUBSCRIBE: {
          const s = parseSub(p.body, true);
          if (!s || !s.topics.every((t) => okTopic(t, true))) return this.drop(ws);
          for (const t of s.topics) if (!c.subs.includes(t)) c.subs.push(t);
          if (c.subs.length > MAX_SUBS) return this.drop(ws);
          this.save(ws, c);
          ws.send(suback(s.pid, s.topics.length));
          for (const t of s.topics) this.sendRetained(ws, t);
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
        case T.DISCONNECT:
          return this.drop(ws);
        default:
          return this.drop(ws);
      }
    }
  }

  async login(body, now) {
    const m = parseConnect(body);
    if (!m || !ID_RE.test(m.user)) return null;
    const dot = m.pass.indexOf('.');
    if (dot < 1) return null;
    const tsText = m.pass.slice(0, dot);
    const ts = Number(tsText);
    if (!/^[1-9][0-9]{0,15}$/.test(tsText) || !Number.isSafeInteger(ts) || Math.abs(ts - now) > CLOCK_SLACK) return null;
    const a = await this.env.DB.prepare('SELECT pk FROM accounts WHERE id = ?1 AND closed = 0').bind(m.user).first();
    if (!a) return null;
    const key = await keyFor(m.user, a.pk);
    if (!key || !(await verifySig(key, relayText(tsText), m.pass.slice(dot + 1)))) return null;
    return m.user;
  }

  keep(topic, payload, now) {
    const sql = this.ctx.storage.sql;
    if (payload.length === 0) {
      sql.exec('DELETE FROM retained WHERE topic = ?', topic);
      return;
    }
    const have = sql.exec('SELECT COUNT(*) AS n FROM retained').one().n;
    const exists = sql.exec('SELECT 1 AS x FROM retained WHERE topic = ?', topic).toArray().length > 0;
    if (!exists && have >= MAX_RETAINED) return;
    sql.exec(
      'INSERT INTO retained (topic, payload, at) VALUES (?, ?, ?) ON CONFLICT (topic) DO UPDATE SET payload = excluded.payload, at = excluded.at',
      topic,
      payload,
      now,
    );
  }

  sendRetained(ws, filter) {
    const cut = filter.search(/[+#]/);
    const prefix = cut < 0 ? filter : filter.slice(0, cut);
    const like = prefix.replace(/[\\%_]/g, (x) => '\\' + x) + '%';
    const rows = this.ctx.storage.sql.exec("SELECT topic, payload FROM retained WHERE topic LIKE ? ESCAPE '\\'", like).toArray();
    for (const r of rows) {
      if (matches(filter, r.topic)) ws.send(publishPacket(r.topic, new Uint8Array(r.payload), true));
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
  }

  async webSocketError(ws) {
    this.conns.delete(ws);
  }
}

export { ROOT, packet };
