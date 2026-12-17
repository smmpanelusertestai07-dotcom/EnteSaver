// Stand-ins for the Durable Object runtime (the hub's storage, sockets, alarm) and a client that
// builds its packets the way the game does (scripts/cloud.gd), for ../test/hub.test.mjs.
import { sign } from 'node:crypto';
import { DatabaseSync } from 'node:sqlite';
import { serialize } from 'node:v8';
import { makeHub, relayText } from '../src/hub.js';
import { packet, publishPacket, split } from '../src/mqtt.js';

// ctx.storage.sql: exec(sql, ...params) -> a cursor (iterable, toArray, one), on node:sqlite.
class Cursor {
  constructor(rows) {
    this.rows = rows;
  }

  toArray() {
    return this.rows;
  }

  one() {
    if (this.rows.length !== 1) throw new Error(`Expected exactly one result from SQL query, but got ${this.rows.length}`);
    return this.rows[0];
  }

  [Symbol.iterator]() {
    return this.rows[Symbol.iterator]();
  }
}

export class FakeSql {
  constructor() {
    this.db = new DatabaseSync(':memory:');
    this.log = []; // every statement run
  }

  exec(sql, ...params) {
    this.log.push(sql);
    const st = this.db.prepare(sql);
    if (st.columns().length > 0) return new Cursor(st.all(...params).map((r) => ({ ...r })));
    st.run(...params);
    return new Cursor([]);
  }

  plan(sql) {
    return this.db
      .prepare(`EXPLAIN QUERY PLAN ${sql}`)
      .all(...Array.from({ length: (sql.match(/\?/g) || []).length }, () => 'x'))
      .map((r) => r.detail)
      .join(' | ');
  }
}

// The runtime keeps at most 16,384 bytes of a socket's attachment (V8-serialized, as node:v8 does:
// the same count) and throws past them ("A WebSocket 'attachment' cannot be larger than 16384
// bytes", workerd; Cloudflare's WebSocket best practices page says the same).
export const ATTACHMENT_MAX = 16384;

export class FakeSocket {
  constructor() {
    this.out = [];
    this.closed = null;
    this.att = null;
    this.saves = 0; // serializeAttachment calls
  }

  send(b) {
    if (this.closed) throw new Error('send on a closed socket');
    this.out.push(Uint8Array.from(b));
  }

  close(code, reason) {
    if (this.closed) throw new Error('closed already');
    this.closed = { code, reason };
  }

  serializeAttachment(v) {
    if (serialize(v).length > ATTACHMENT_MAX) throw new Error(`an attachment of ${serialize(v).length} bytes`);
    this.att = structuredClone(v);
    this.saves++;
  }

  deserializeAttachment() {
    return this.att === null ? null : structuredClone(this.att);
  }
}

export class FakeCtx {
  constructor() {
    this.sockets = [];
    this.alarm = null;
    this.kv = new Map(); // storage.get / put
    this.storage = {
      sql: new FakeSql(),
      get: async (k) => structuredClone(this.kv.get(k)),
      put: async (k, v) => {
        this.kv.set(k, structuredClone(v));
      },
      getAlarm: async () => this.alarm,
      setAlarm: async (t) => {
        this.alarm = t;
      },
      deleteAlarm: async () => {
        this.alarm = null;
      },
    };
  }

  acceptWebSocket(ws) {
    this.sockets.push(ws);
  }

  getWebSockets() {
    return this.sockets.filter((w) => !w.closed);
  }

  blockConcurrencyWhile(fn) {
    this.ready = fn();
    return this.ready;
  }
}

// The runtime's DurableObject base: keeps ctx and env.
class Base {
  constructor(ctx, env) {
    this.ctx = ctx;
    this.env = env;
  }
}
export const Hub = makeHub(Base);

export async function makeHubFor(env, ctx = new FakeCtx()) {
  const hub = new Hub(ctx, env);
  await ctx.ready;
  return hub;
}

const enc = new TextEncoder();
const dec = new TextDecoder();
function str(s) {
  const b = enc.encode(s);
  return [b.length >> 8, b.length & 0xff, ...b];
}

// The game's packets (cloud.gd _send_connect, _subscribe, _unsubscribe, _publish).
export const connectPacket = (user, pass, clientId = 'lw0123456789abcdef0123') =>
  packet(0x10, Uint8Array.from([...str('MQTT'), 4, 0xc2, 0, 60, ...str(clientId), ...str(user), ...str(pass)]));
export const subscribePacket = (pid, ...filters) => packet(0x82, Uint8Array.from([pid >> 8, pid & 0xff, ...filters.flatMap((f) => [...str(f), 0])]));
export const unsubscribePacket = (pid, ...filters) => packet(0xa2, Uint8Array.from([pid >> 8, pid & 0xff, ...filters.flatMap((f) => str(f))]));
export const publish = (topic, text = '', retain = false) => publishPacket(topic, enc.encode(text), retain);
export const PINGREQ = Uint8Array.from([0xc0, 0]);
export const DISCONNECT = Uint8Array.from([0xe0, 0]);

// The relay password the game makes: "<ms>.<base64 signature over relayText(ms)>".
export const relayPass = (p, ts = Date.now(), key = p.sk) => `${ts}.${sign('sha256', Buffer.from(relayText(ts), 'utf8'), key).toString('base64')}`;

// One phone's socket on the hub.
export class Client {
  constructor(hub, now = Date.now()) {
    this.hub = hub;
    this.ws = new FakeSocket();
    this.accepted = hub.accept(this.ws, now);
    this.seen = 0;
  }

  // Each argument is one WebSocket message (a packet, or several glued together).
  async send(...messages) {
    for (const m of messages) await this.hub.webSocketMessage(this.ws, m);
  }

  async login(p, o = {}) {
    await this.send(connectPacket(o.user ?? p.id, o.pass ?? relayPass(p, o.ts)));
    return this.take();
  }

  get closed() {
    return this.ws.closed !== null;
  }

  // The packets the hub sent since the last take(), parsed: PUBLISH as {type, topic, text, retain}.
  take() {
    const fresh = this.ws.out.slice(this.seen);
    this.seen = this.ws.out.length;
    const bytes = Uint8Array.from(fresh.flatMap((b) => [...b]));
    const { packets } = split(bytes);
    return packets.map((p) => {
      if (p.type !== 3) return { type: p.type, body: [...p.body] };
      const n = (p.body[0] << 8) | p.body[1];
      return { type: 3, topic: dec.decode(p.body.subarray(2, 2 + n)), text: dec.decode(p.body.subarray(2 + n)), retain: (p.flags & 1) === 1 };
    });
  }

  // Only the PUBLISH packets, as "topic=text" (retained ones marked with a *).
  publishes() {
    return this.take()
      .filter((p) => p.type === 3)
      .map((p) => `${p.retain ? '*' : ''}${p.topic.replace('lonewolfarena/v1/', '')}=${p.text}`);
  }
}
