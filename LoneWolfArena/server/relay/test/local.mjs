// The relay as it is (../src/index.js, ../wrangler.toml) on the runtime that Cloudflare runs it on (workerd,
// by the miniflare that comes with wrangler), on this machine only, with the game's own database schema and the
// accounts it is given. For runtime.test.mjs, and as a program for the Unity game's own client
// (Unity/Assets/WolfArena/Tests/Net/Transport/RelayDoorTests.cs):
//   node relay/test/local.mjs
// reads one line of JSON after the other and answers each with one:
//   {"accounts": ["<public key PEM>", ...]}   {"url": "ws://127.0.0.1:<port>/mqtt", "ids": ["<account id>", ...]}
//   {"set": {"relay_signed_door": true}}      the same settings, in force at once
//   {"counts": 1}                             {"made", "asked", "messages"}: how often the hub was made, was asked
//                                             for a line and was handed a message
//   {"end": 1}                                a line that never signs in goes on after the hub closed it, until the
//                                             hub ends every line: {"messages": how many it sent}
// and ends when its input ends.
import { createHash, randomBytes } from 'node:crypto';
import { readFileSync } from 'node:fs';
import net from 'node:net';
import { dirname, resolve } from 'node:path';
import { createInterface } from 'node:readline';
import { DatabaseSync } from 'node:sqlite';
import { fileURLToPath } from 'node:url';
import { Log, LogLevel, Miniflare, convertV4MiniflareOptions } from 'miniflare';
import { MIGRATION_FILES, migrationSql } from '../../test/helpers.mjs';

const SERVER = fileURLToPath(new URL('../../', import.meta.url));
const SRC = resolve(SERVER, 'relay/src');

// The relay's own main module, and around it what a test needs to know: how often its hub was made, was asked for a
// line and was handed a message; and a way to change a setting that is in force at once.
const COUNTED = `
import relay, { Hub as Real } from './index.js';
import { forgetSettings } from '../../src/settings.js';
const n = { made: 0, asked: 0, messages: 0 };
export class Hub extends Real {
  constructor(ctx, env) { super(ctx, env); n.made++; }
  fetch(req) { n.asked++; return super.fetch(req); }
  webSocketMessage(ws, msg) { n.messages++; return super.webSocketMessage(ws, msg); }
}
export default {
  fetch(req, env) {
    const { pathname } = new URL(req.url);
    if (pathname === '/test/counts') return Response.json(n);
    if (pathname === '/test/forget') return forgetSettings(env), Response.json({});
    return relay.fetch(req, env);
  },
};
`;

// A Worker's main module and every file of the game's it imports.
function modulesOf(main) {
  const seen = new Set();
  const todo = [main];
  while (todo.length > 0) {
    const file = todo.pop();
    if (seen.has(file)) continue;
    seen.add(file);
    for (const m of readFileSync(file, 'utf8').matchAll(/^\s*(?:(?:import|export)\b[^'"`;]*?\bfrom|import)\s*'(\.[^']+)'/gm)) todo.push(resolve(dirname(file), m[1]));
  }
  return [...seen];
}

export const idOf = (pem) => createHash('sha256').update(pem).digest('hex').slice(0, 32);

/** Starts it with these accounts (public keys as PEM text). log(line): what the relay writes to its log. */
export async function startRelay(pems, { log = () => {}, bindings = {} } = {}) {
  const toml = readFileSync(resolve(SERVER, 'relay/wrangler.toml'), 'utf8');
  const mf = new Miniflare(convertV4MiniflareOptions({
    cf: false,
    host: '127.0.0.1',
    port: 0,
    log: new Log(LogLevel.NONE),
    handleStructuredLogs: ({ level, message }) => log(message, level),
    unsafeDirectSockets: [{ host: '127.0.0.1', port: 0 }], // (the relay answers itself, not a tool in front of it)
    modulesRoot: SERVER,
    modules: [
      { type: 'ESModule', path: resolve(SRC, 'counted.js'), contents: COUNTED },
      ...modulesOf(resolve(SRC, 'index.js')).map((path) => ({ type: 'ESModule', path })),
    ],
    compatibilityDate: /^compatibility_date = "([^"]+)"/m.exec(toml)[1],
    bindings,
    d1Databases: { DB: 'relay-test' },
    durableObjects: { HUB: { className: 'Hub', useSQLite: true } },
  }));
  try {
    const db = await mf.getD1Database('DB');
    // the schema the migrations make, as SQLite itself says it
    const schema = new DatabaseSync(':memory:');
    for (const f of MIGRATION_FILES) schema.exec(migrationSql(f));
    const made = schema.prepare("SELECT sql FROM sqlite_schema WHERE sql IS NOT NULL AND name NOT LIKE 'sqlite_%' ORDER BY rowid").all();
    await db.batch(made.map((r) => db.prepare(r.sql)));
    if (pems.length > 0) await db.batch(pems.map((pem, i) => db.prepare('INSERT INTO accounts (id, pk, name, created) VALUES (?1, ?2, ?3, 0)').bind(idOf(pem), pem, `T${i}`)));
    const base = await mf.unsafeGetDirectURL();
    const ask = async (path) => (await fetch(new URL(path, base))).json();
    return {
      host: base.hostname,
      port: Number(base.port),
      url: `ws://${base.host}/mqtt`,
      ids: pems.map(idOf),
      counts: () => ask('/test/counts'),
      async set(values) {
        for (const [k, v] of Object.entries(values)) {
          await db.prepare("INSERT INTO config (k, v, at, by) VALUES (?1, ?2, 0, 'test') ON CONFLICT (k) DO UPDATE SET v = excluded.v").bind(k, JSON.stringify(v)).run();
        }
        await ask('/test/forget');
        return values;
      },
      stop: () => mf.dispose(),
    };
  } catch (e) {
    await mf.dispose().catch(() => {});
    throw e;
  }
}

/** One line over plain TCP, which keeps to no rule of its own: it can go on after the hub's close. */
export class Line {
  /** Asks for it: the line, or the status it was refused with. */
  static open(relay, headers = {}) {
    return new Promise((ok, no) => {
      const me = new Line();
      me.closed = 0; // the code of the hub's Close frame
      me.ended = false; // the connection itself is gone
      me.packets = []; // what came, one Buffer a message
      me.sock = net.connect({ host: relay.host, port: relay.port, noDelay: true });
      me.gone = new Promise((done) => me.sock.on('close', () => done((me.ended = true))));
      let got = Buffer.alloc(0);
      let open = false;
      me.sock.on('error', () => {});
      me.gone.then(() => open || no(new Error('the connection ended without an answer')));
      me.sock.on('data', (d) => {
        got = Buffer.concat([got, d]);
        if (!open) {
          const end = got.indexOf('\r\n\r\n');
          if (end < 0) return;
          const status = Number(/^HTTP\/1\.1 (\d+)/.exec(got.toString('latin1'))[1]);
          open = true;
          me.head = got.toString('latin1', 0, end); // the answer's head
          if (status !== 101) return me.sock.destroy(), ok(status);
          got = got.subarray(end + 4);
          ok(me);
        }
        got = me.read(got);
      });
      const all = {
        host: relay.host, upgrade: 'websocket', connection: 'Upgrade', 'sec-websocket-version': '13',
        'sec-websocket-key': randomBytes(16).toString('base64'), 'sec-websocket-protocol': 'mqtt', ...headers,
      };
      me.sock.write(`GET /mqtt HTTP/1.1\r\n${Object.entries(all).map(([k, v]) => `${k}: ${v}\r\n`).join('')}\r\n`);
    });
  }

  read(got) {
    while (got.length >= 2) {
      let [n, at] = [got[1] & 127, 2];
      if (n === 126) {
        if (got.length < 4) return got;
        [n, at] = [got.readUInt16BE(2), 4];
      }
      if (got.length < at + n) return got;
      const body = got.subarray(at, at + n);
      if ((got[0] & 15) === 8) this.closed = body.readUInt16BE(0);
      else this.packets.push(Buffer.from(body));
      got = got.subarray(at + n);
    }
    return got;
  }

  /** A binary message as a frame (masked with zeros, as a client's must be). */
  static frame(bytes) {
    const n = bytes.length;
    return Buffer.concat([Buffer.from(n < 126 ? [0x82, 0x80 | n] : [0x82, 0xfe, n >> 8, n & 255]), Buffer.alloc(4), bytes]);
  }

  send(...messages) {
    this.sock.write(Buffer.concat(messages.map(Line.frame)));
  }

  /** The same message again and again until the connection is gone, or `most` of them: how many. */
  async goOn(bytes, most = Infinity) {
    const hundred = Buffer.concat(Array(100).fill(Line.frame(bytes)));
    let n = 0;
    while (!this.ended && n < most) {
      n += 100;
      if (!this.sock.write(hundred)) await Promise.race([new Promise((ok) => this.sock.once('drain', ok)), this.gone]);
      else if (n % 1000 === 0) await new Promise((ok) => setImmediate(ok));
    }
    return n;
  }
}

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  let relay = null;
  const say = (v) => process.stdout.write(`${JSON.stringify(v)}\n`);
  for await (const text of createInterface({ input: process.stdin })) {
    const m = JSON.parse(text);
    if (m.accounts) {
      relay = await startRelay(m.accounts);
      say({ url: relay.url, ids: relay.ids });
    } else if (m.set) say(await relay.set(m.set));
    else if (m.counts) say(await relay.counts());
    else if (m.end) {
      const line = await Line.open(relay, { 'cf-connecting-ip': '203.0.113.99' });
      line.send(Buffer.from([0xe0, 0]));
      say({ messages: await line.goOn(Buffer.from([0xc0, 0]), 1e6) });
    } else say({ error: 'what?' });
  }
  await relay?.stop();
}
