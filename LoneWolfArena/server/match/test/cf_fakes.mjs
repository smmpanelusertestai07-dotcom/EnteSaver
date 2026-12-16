// Stand-ins for the Cloudflare runtime around the hosts' objects (src/cf/): a socket the object
// accepted, ctx.storage as a SQLite-backed object has it, ctx and the DurableObject base class.
// For test/cf_host.test.mjs and wa-api's end-to-end test (../../test/match.test.mjs).
import { DatabaseSync } from 'node:sqlite';
import { decodeServer } from '../src/core/codec.js';

/** A socket the object accepted (the server side of a WebSocketPair). */
export class FakeSocket {
  constructor() {
    this.got = [];
    this.closed = null;
  }

  send(bytes) {
    if (this.closed) throw new Error('send on a closed socket');
    this.got.push(decodeServer(Uint8Array.from(bytes)));
  }

  close(code, reason) {
    if (this.closed) throw new Error('closed already');
    this.closed = { code, reason };
  }

  last(type) {
    return this.got.filter((m) => m.type === type).at(-1);
  }
}

/**
 * ctx.storage as a SQLite-backed object has it: the synchronous SQL (here over node:sqlite),
 * transactionSync, one alarm and deleteAll. rows: the rows each write changed, summed.
 */
export class FakeStorage {
  constructor() {
    this.db = new DatabaseSync(':memory:');
    this.alarm = null;
    this.rows = 0;
    this.sql = { exec: (q, ...b) => this.exec(q, b) };
  }

  exec(q, b) {
    const st = this.db.prepare(q);
    if (/^\s*SELECT/i.test(q)) {
      const rows = st.all(...b);
      return { toArray: () => rows };
    }
    this.rows += Number(st.run(...b).changes);
    return { toArray: () => [] };
  }

  transactionSync(fn) {
    this.db.exec('BEGIN');
    try {
      const out = fn();
      this.db.exec('COMMIT');
      return out;
    } catch (e) {
      this.db.exec('ROLLBACK');
      throw e;
    }
  }

  async setAlarm(at) {
    this.alarm = at;
  }

  async deleteAlarm() {
    this.alarm = null;
  }

  async deleteAll() {
    for (const { name } of this.db.prepare("SELECT name FROM sqlite_master WHERE type = 'table'").all()) this.db.exec(`DROP TABLE "${name}"`);
  }

  /** What is kept: key -> the value read back. */
  kept() {
    try {
      return Object.fromEntries(this.db.prepare('SELECT k, v FROM kv ORDER BY k').all().map((r) => [r.k, JSON.parse(r.v)]));
    } catch {
      return null;                                  // no table
    }
  }
}

export class FakeCtx {
  constructor(storage = new FakeStorage(), sockets = []) {
    this.storage = storage;
    this.sockets = sockets;
  }

  acceptWebSocket(ws) {
    this.sockets.push(ws);
  }

  getWebSockets() {
    return [...this.sockets];
  }
}

// the runtime's DurableObject base: keeps ctx and env
export class Base {
  constructor(ctx, env) {
    this.ctx = ctx;
    this.env = env;
  }
}
