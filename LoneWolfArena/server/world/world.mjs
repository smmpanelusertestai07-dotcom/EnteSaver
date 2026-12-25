// THE TEST WORLD's program (README.txt in this folder): the two Cloudflare Workers a phone talks
// to, wa-api (server/src) and wa-relay (server/relay), on a machine of our own. They are the files
// of the repository, not a copy of their rules, and they run in workerd, the runtime Cloudflare
// runs them in, through Miniflare (both come with the wrangler server/package.json pins). Their
// wrangler.toml gives their settings and their clock. One local D1 database for both, made from
// server/migrations in order; the relay's Durable Object keeps its own file. The match server is
// not in here: its Node host runs beside this program as it will in production
// (match/src/node/main.js; compose.yaml has all of it).
//
// What differs from the deployed Workers, all of it here:
//   keys      made at random at the first start, kept with mode 0600, never printed. None of the
//             live game's keys is ever given to this program.
//   money     buying, paid rooms, withdrawing and gifts are switched off with the server's own
//             setting (features, SETTINGS in the admin panel) at every start, the test mode is off,
//             and there is no payment gateway: this program does not start with money on.
//   limits    one address may make NEW_ACCOUNTS accounts a day (a handful of test phones behind one
//             address, the check's two new accounts for each match: with three processes twelve, inside
//             and once more from outside, at every update) and this world holds as many. Nothing else is
//             loosened.
//   outside   the Workers reach one address only: the match server's matchmaker beside them. Every
//             other call is refused here, before a connection is made.
//   numbers   the optional secrets that replace the limits and rules in the code (API_LIMITS,
//             AC_RULES, REPORT_RULES, RELAY_LIMITS) are not known here: the code's own values count.
//   matches   every match goes to the Node host. Where a Cloudflare host is deployed too, that one
//             takes every mode but BR (src/match.js hostFor).
//   runtime   Cloudflare's limits on one request (processor time, queries, calls) are not counted
//             here, and the database is a file beside the program: what is too slow or too much for
//             the deployed Workers can still pass here.
//   missing   the other Workers of this folder's parent (admin, pay, dl, diag, backup).
//
// Settings (the environment): configOf. Started by main.mjs.
import { randomBytes } from 'node:crypto';
import { closeSync, existsSync, fsyncSync, linkSync, mkdirSync, openSync, readFileSync, readdirSync, rmSync, writeFileSync, writeSync } from 'node:fs';
import { createServer } from 'node:http';
import { dirname, join, resolve } from 'node:path';
import { rootCertificates } from 'node:tls';
import { fileURLToPath } from 'node:url';
import { FEATURES } from '../src/settings.js';

export const SERVER = resolve(fileURLToPath(new URL('..', import.meta.url)));
export const NEW_ACCOUNTS = 10000;                 // new accounts of one address a day, and of this world in all
const MM_PATH = '/v1/mm';
const MM_TIMEOUT_MS = 5000;
const PROBE_MS = 15000;                            // how often this program asks both Workers whether they are up
const PROBE_TIMEOUT_MS = 10000;
const PROBE_MISSES = 4;                            // this many misses in a row: it ends (and is started again)
const SAY_MS = 60000;                              // how often it looks whether the counts changed, for the log

// ------------------------------------------------------------ settings

/** The address of this world without its gate: https://<host>[:port] (http: this machine only, for tests). */
export function originOf(text) {
  let u = null;
  try {
    u = new URL(String(text ?? ''));
  } catch {
    throw new Error('world: ORIGIN is not an address (https://<host>)');
  }
  const local = u.protocol === 'http:' && (u.hostname === '127.0.0.1' || u.hostname === 'localhost');
  if ((u.protocol !== 'https:' && !local) || u.username || u.password || u.pathname !== '/' || u.search || u.hash) {
    throw new Error('world: ORIGIN is https://<host>[:port] and nothing after it');
  }
  return u.origin;                                 // (without the port when it is 443)
}

const port = (v, d, name) => {
  const n = v === undefined || v === '' ? d : Number(v);
  if (!Number.isInteger(n) || n < 0 || n > 65535) throw new Error(`world: ${name} is not a port`);
  return n;
};

/**
 * ORIGIN        https://<host>: the seats' addresses are wss://<host>/v1/match/<room> (required)
 * MATCH_INSIDE  the match server's own address beside this program (http://127.0.0.1:8080)
 * DATA, KEYS    the folder of the databases, and the folder of the match server's keys (both kept)
 * LISTEN        the address the three ports listen on (127.0.0.1)
 * API_PORT 8787, RELAY_PORT 8788, STATUS_PORT 8789
 */
export function configOf(env) {
  if (!env.DATA || !env.KEYS) throw new Error('world: DATA and KEYS name the two folders that are kept');
  const inside = env.MATCH_INSIDE || 'http://127.0.0.1:8080';
  if (!/^http:\/\/[A-Za-z0-9.-]+(:[0-9]{1,5})?$/.test(inside)) throw new Error('world: MATCH_INSIDE is http://<name>:<port>');
  return {
    origin: originOf(env.ORIGIN),
    inside,
    data: resolve(env.DATA),
    keys: resolve(env.KEYS),
    listen: env.LISTEN || '127.0.0.1',
    apiPort: port(env.API_PORT, 8787, 'API_PORT'),
    relayPort: port(env.RELAY_PORT, 8788, 'RELAY_PORT'),
    statusPort: port(env.STATUS_PORT, 8789, 'STATUS_PORT'),
  };
}

// ------------------------------------------------------------ the log

/**
 * A line without anything that belongs to somebody: addresses (IPv4, IPv6) and every long run of
 * letters and digits (ids, keys, tickets, signatures, the gate) become "...". The Workers log no
 * such thing; this is the last look at what the runtime itself may say.
 */
export const clean = (text) => String(text)
  .replace(/\b\d{1,3}(\.\d{1,3}){3}(:\d+)?\b/g, '...')
  .replace(/(?<![\w:])(?=[0-9a-f:]*::|(?:[0-9a-f]{1,4}:){7})[0-9a-f:]{3,}(?!\w)/gi, '...')
  .replace(/[A-Za-z0-9_+=-]{20,}/g, '...');

const say = (line) => console.log(`world: ${clean(line)}`);

// ------------------------------------------------------------ the two Workers, from their files

/** What this program needs of a wrangler.toml (its form in this repository: one key a line). */
export function wranglerOf(file) {
  const text = readFileSync(file, 'utf8').replace(/^\s*#.*$/gm, '');
  const out = { vars: {}, crons: [], objects: {}, name: '', main: '', compatibilityDate: '' };
  let table = '', object = null;
  for (const line of text.split('\n')) {
    const t = /^\s*\[\[?([\w.]+)\]\]?\s*(?:#.*)?$/.exec(line);
    if (t) {
      table = t[1];
      if (!KNOWN_TABLES.has(table)) throw new Error(`world: ${file}: [${table}] is new: this program does not give it to the Worker yet`);
      if (table === 'durable_objects.bindings') object = {};
      continue;
    }
    const kv = /^\s*(\w+)\s*=\s*("([^"]*)"|\[.*\]|\w+)\s*(?:#.*)?$/.exec(line);
    if (!kv) {
      if (line.trim() !== '') throw new Error(`world: ${file}: a line this program cannot read`);
      continue;
    }
    const [, key, raw, word] = kv;
    if (table === '' && key === 'name') out.name = word;
    else if (table === '' && key === 'main') out.main = resolve(dirname(file), word);
    else if (table === '' && key === 'compatibility_date') out.compatibilityDate = word;
    else if (table === '' && key === 'compatibility_flags') throw new Error(`world: ${file}: compatibility_flags are new here`);
    else if (table === 'vars') out.vars[key] = word;
    else if (table === 'triggers' && key === 'crons') out.crons = [...raw.matchAll(/"([^"]*)"/g)].map((m) => m[1]);
    else if (table === 'durable_objects.bindings') {
      object[key] = word;
      if (object.name && object.class_name) out.objects[object.name] = object.class_name;
    }
  }
  if (!out.name || !out.main || !out.compatibilityDate) throw new Error(`world: ${file}: name, main or compatibility_date is missing`);
  return out;
}
const KNOWN_TABLES = new Set(['vars', 'd1_databases', 'triggers', 'observability', 'observability.logs', 'durable_objects.bindings', 'migrations']);

/** Every file a Worker loads, its main module first: the imports followed from there. */
export function modulesOf(main) {
  const seen = new Set();
  const todo = [main];
  while (todo.length > 0) {
    const file = todo.pop();
    if (seen.has(file)) continue;
    seen.add(file);
    for (const m of readFileSync(file, 'utf8').matchAll(/^\s*(?:(?:import|export)\b[^'"`;]*?\bfrom|import)\s*'([^']+)'/gm)) {
      if (m[1].startsWith('.')) todo.push(resolve(dirname(file), m[1]));
      else if (!m[1].startsWith('cloudflare:')) throw new Error(`world: ${file} imports a package (${m[1]}): this program gives a Worker its own files only`);
    }
  }
  return [...seen];
}

/** Whether a cron line (minute hour day month weekday, UTC: *, n, a-b, lists, steps) is due in this date's minute. */
export function cronDue(expr, date) {
  const parts = expr.trim().split(/\s+/);
  const now = [date.getUTCMinutes(), date.getUTCHours(), date.getUTCDate(), date.getUTCMonth() + 1, date.getUTCDay()];
  if (parts.length !== 5) throw new Error('world: a cron line has five fields');
  return parts.every((field, i) => field.split(',').some((one) => {
    const m = /^(?:\*|(\d+)(?:-(\d+))?)(?:\/(\d+))?$/.exec(one);
    if (!m) throw new Error('world: a cron field this program cannot read');
    const from = m[1] === undefined ? (i === 2 || i === 3 ? 1 : 0) : Number(m[1]);
    const to = m[1] === undefined || (m[3] !== undefined && m[2] === undefined) ? 59 : Number(m[2] ?? m[1]);
    return now[i] >= from && now[i] <= to && (now[i] - from) % Number(m[3] ?? 1) === 0;
  }));
}

// ------------------------------------------------------------ what is kept

/**
 * A file made once and only read after that, for this user alone (0600). It is written beside its
 * place and then linked in: a stop at any moment leaves the whole file or none.
 */
function once(path, make) {
  try {
    return readFileSync(path, 'utf8');
  } catch (e) {
    if (e.code !== 'ENOENT') throw e;
  }
  const part = `${path}.part`;
  rmSync(part, { force: true });
  const fd = openSync(part, 'wx', 0o600);
  try {
    writeSync(fd, make());
    fsyncSync(fd);
  } finally {
    closeSync(fd);
  }
  linkSync(part, path);                            // (never over a file that is there)
  rmSync(part, { force: true });
  return readFileSync(path, 'utf8');
}

/**
 * This world's own keys: made at the first start, read at every later one. match.env, in the KEYS
 * folder, is what the match server beside this program starts with (node --env-file); the key that
 * new accounts' addresses are hashed with (src/iphash.js) stays in the DATA folder.
 */
export function keysOf(config) {
  mkdirSync(config.data, { recursive: true });
  mkdirSync(config.keys, { recursive: true });
  const hex = () => randomBytes(32).toString('hex');
  const match = once(join(config.keys, 'match.env'), () => `MATCH_TICKET_KEY=${hex()}\nMATCH_SERVER_KEY_NODE=${hex()}\n`);
  const ip = once(join(config.data, 'ip.key'), () => randomBytes(32).toString('base64')).trim();
  const m = /^MATCH_TICKET_KEY=([0-9a-f]{64})\nMATCH_SERVER_KEY_NODE=([0-9a-f]{64})\n$/.exec(match);
  if (!m || Buffer.from(ip, 'base64').length !== 32) throw new Error('world: a key file does not read');
  return { MATCH_TICKET_KEY: m[1], MATCH_SERVER_KEY_NODE: m[2], IP_KEY: ip };
}

/**
 * workerd does not start on a system without a list of certificate authorities (the small Node image
 * of compose.yaml has none), though nothing here is called over TLS: there it gets Node's own list.
 */
export function authoritiesFor(data, env = process.env, has = existsSync) {
  if (env.SSL_CERT_FILE || env.SSL_CERT_DIR || has('/etc/ssl/certs')) return;
  env.SSL_CERT_FILE = join(data, 'authorities.crt');
  writeFileSync(env.SSL_CERT_FILE, `${rootCertificates.join('\n')}\n`);
}

/** The migrations that are not in yet, in order, each whole or not at all (wrangler's own table keeps the list). */
export async function migrate(db, dir = join(SERVER, 'migrations')) {
  await db.prepare(`CREATE TABLE IF NOT EXISTS d1_migrations (id INTEGER PRIMARY KEY AUTOINCREMENT, name TEXT UNIQUE,
    applied_at TIMESTAMP DEFAULT CURRENT_TIMESTAMP NOT NULL)`).run();
  const there = new Set((await db.prepare('SELECT name FROM d1_migrations').all()).results.map((r) => r.name));
  const files = readdirSync(dir).filter((f) => f.endsWith('.sql')).sort();
  const added = files.filter((f) => !there.has(f));
  for (const f of added) {
    await db.batch([
      db.prepare(readFileSync(join(dir, f), 'utf8')),
      db.prepare('INSERT INTO d1_migrations (name) VALUES (?1)').bind(f),
    ]);
  }
  return { files: files.length, added: added.length };
}

/** The setting features with everything about money off (whatever features there are: all but the direct path of free matches). */
export const NO_MONEY = Object.freeze(Object.fromEntries(FEATURES.map((k) => [k, k === 'direct_strangers'])));

/** What stands in the settings of every such world: money off, and the relay gives a phone only the lines the game asks for. */
async function ownSettings(db, now) {
  await db.prepare(`INSERT INTO config (k, v, at, by) VALUES ('features', ?1, ?2, 'world'), ('relay_exact_subs', 'true', ?2, 'world')
    ON CONFLICT (k) DO UPDATE SET v = excluded.v, at = excluded.at, by = excluded.by`).bind(JSON.stringify(NO_MONEY), now).run();
}

/** The Workers' settings: what their wrangler.toml says, this world's keys, and the differences above. */
export function bindingsOf(config, keys, vars) {
  return {
    ...vars,
    TEST_MODE: 'false',
    MAX_ACCOUNTS: String(NEW_ACCOUNTS),
    API_LIMITS: JSON.stringify({ NEW_ACCOUNTS_PER_IP: NEW_ACCOUNTS }),
    MATCH_NODE_URL: config.origin,
    ...keys,
  };
}

// ------------------------------------------------------------ the program

/** Starts the world; resolves once both Workers answer. log(line): each line goes through clean first. */
export async function startWorld(config, { log = say, onDead = () => process.exit(1), server = SERVER, sayMs = SAY_MS } = {}) {
  const { Log, LogLevel, Miniflare, Response, convertV4MiniflareOptions, fetch: call } = await import('miniflare');
  const { stripVTControlCharacters } = await import('node:util');
  const keys = keysOf(config);
  authoritiesFor(config.data);
  const api = wranglerOf(join(server, 'wrangler.toml'));
  const relay = wranglerOf(join(server, 'relay', 'wrangler.toml'));
  let refused = 0;
  const none = () => {
    if (refused++ === 0) log('a Worker called an address outside this machine: refused (said once)');
    return new Response(null, { status: 403 });
  };
  // the one address the Workers may call: the matchmaker, by the name the seats' addresses have
  const matchmaker = async (request) => {
    if (request.method !== 'POST' || request.url !== `${config.origin}${MM_PATH}`) return none();
    const headers = {};
    for (const h of ['content-type', 'x-wam-ts', 'x-wam-sig']) if (request.headers.has(h)) headers[h] = request.headers.get(h);
    const res = await call(`${config.inside}${MM_PATH}`, {
      method: 'POST', headers, body: await request.arrayBuffer(), signal: AbortSignal.timeout(MM_TIMEOUT_MS),
    });
    return new Response(await res.arrayBuffer(), { status: res.status, headers: { 'content-type': res.headers.get('content-type') ?? 'application/json' } });
  };
  const worker = (w, at, extra) => ({
    name: w.name,
    modulesRoot: server,
    modules: modulesOf(w.main).map((path) => ({ type: 'ESModule', path })),
    compatibilityDate: w.compatibilityDate,
    d1Databases: { DB: 'world' },
    unsafeDirectSockets: [{ host: config.listen, port: at }],
    ...extra,
  });
  class Quiet extends Log {
    log(message) {
      log(stripVTControlCharacters(message));
    }
  }
  const common = {
    cf: false,
    host: '127.0.0.1',                             // (Miniflare's own socket; the Workers' are the direct ones)
    port: 0,
    log: new Quiet(LogLevel.WARN),
    logRequests: false,
    handleStructuredLogs: ({ level, message }) => {
      if (level !== 'debug') log(message);
    },
    resourcePersistencePath: join(config.data, 'state'),
  };
  // the database first, by a runtime of its own without any of the Workers: they never answer on a
  // database that is not whole, or before the money is off (wa-api keeps what it read for a while)
  let done = null;
  const maker = new Miniflare(convertV4MiniflareOptions({ ...common, modules: true, script: 'export default {}', d1Databases: { DB: 'world' } }));
  try {
    const db = await maker.getD1Database('DB');
    done = await migrate(db, join(server, 'migrations'));
    await ownSettings(db, Date.now());
  } finally {
    await maker.dispose();
  }
  const mf = new Miniflare(convertV4MiniflareOptions({
    ...common,
    workers: [
      worker(api, config.apiPort, { bindings: bindingsOf(config, keys, api.vars), outboundService: matchmaker }),
      worker(relay, config.relayPort, {
        bindings: relay.vars,
        durableObjects: Object.fromEntries(Object.entries(relay.objects).map(([k, className]) => [k, { className, useSQLite: true }])),
        outboundService: none,
      }),
    ],
  }));
  const timers = new Set();
  let stopped = false;
  let status = null;
  const db = () => mf.getD1Database('DB', api.name);   // (asked for anew each time: a restart of the runtime ends the old one)
  try {
    await mf.ready;
    const base = (await mf.unsafeGetDirectURL(api.name)).origin;
    const relayBase = (await mf.unsafeGetDirectURL(relay.name)).origin;
    const ask = (url) => call(url, { signal: AbortSignal.timeout(PROBE_TIMEOUT_MS) });
    const first = await (await ask(`${base}/v1/status`)).json();
    const on = Object.keys(NO_MONEY).filter((k) => !NO_MONEY[k] && first.cfg?.features?.[k] !== false);
    if (first.ok !== true || first.test_mode !== false || on.length > 0) throw new Error('world: wa-api does not say that money is off');

    // the clock: what Cloudflare's does with the crons of wa-api's wrangler.toml
    const clock = async (due) => {
      const ended = [];
      for (const cron of api.crons.filter((c) => cronDue(c, due))) {
        const r = await (await mf.getWorker(api.name)).scheduled({ cron, scheduledTime: due });
        ended.push(r.outcome);
        if (r.outcome !== 'ok') log(`the clock's call ended: ${r.outcome}`);
      }
      return ended;
    };
    const tick = () => {
      after(60000 - (Date.now() % 60000) + 500, tick);
      clock(new Date(Math.floor(Date.now() / 60000) * 60000)).catch((e) => stopped || log(`the clock's call failed: ${e.message}`));
    };
    const after = (ms, fn) => {
      const t = setTimeout(() => {
        timers.delete(t);
        fn();
      }, ms);
      timers.add(t);
    };
    after(60000 - (Date.now() % 60000) + 500, tick);

    // whether both Workers answer: asked by this program itself, told to the container's health check
    let alive = true;
    let misses = 0;
    const probe = async () => {
      try {
        const [a, r] = await Promise.all([ask(`${base}/v1/status`), ask(`${relayBase}/status`)]);
        await Promise.all([a.arrayBuffer(), r.arrayBuffer()]);
        alive = a.status === 200 && r.status === 200;
      } catch {
        alive = false;
      }
      if (stopped) return;
      misses = alive ? 0 : misses + 1;
      if (misses === PROBE_MISSES) {
        log(`the Workers have not answered ${PROBE_MISSES} times: ending`);
        onDead();
      }
      after(PROBE_MS, probe);
    };
    after(PROBE_MS, probe);

    const counts = async () => {
      const row = await (await db()).prepare(`SELECT (SELECT COUNT(*) FROM accounts) AS accounts, (SELECT COUNT(*) FROM match_results) AS matches,
        (SELECT MIN(applied_at) FROM d1_migrations) AS born`).first();
      return { accounts: row.accounts, matches: row.matches, born: row.born };
    };
    // for the machine itself only (compose.yaml opens no way to it from outside)
    status = createServer(async (req, res) => {
      const answer = (code, body) => {
        res.writeHead(code, { 'content-type': 'application/json' });
        res.end(JSON.stringify(body));
      };
      try {
        if (req.method === 'GET' && req.url === '/alive') answer(alive ? 200 : 503, { alive });
        else if (req.method === 'GET' && req.url === '/counts') answer(200, await counts());
        else answer(404, {});
      } catch (e) {
        log(`the counts could not be read: ${e.message}`);
        answer(503, {});
      }
    });
    await new Promise((ok, no) => status.once('error', no).listen(config.statusPort, config.listen, ok));
    const c = await counts();
    log(`ready: money off, database of ${c.born} UTC (${done.files} migrations, ${done.added} new), ${c.accounts} accounts, ${c.matches} matches`);
    // and from then on, when they changed: who has only the log (vps.mjs status) sees there that two phones
    // have played. It says again since when the database is there: a provider may keep the last lines only.
    let told = `${c.accounts} accounts, ${c.matches} matches`;
    const tell = async () => {
      const n = await counts();
      const text = `${n.accounts} accounts, ${n.matches} matches`;
      if (text !== told && !stopped) log(`now: database of ${n.born} UTC, ${text}`);
      told = text;
    };
    // (counts that do not come are the probe's to see)
    const again = () => after(sayMs, () => tell().catch(() => {}).finally(() => stopped || again()));
    again();
    const stop = async () => {
      if (stopped) return;
      stopped = true;
      for (const t of timers) clearTimeout(t);
      status.close();
      status.closeAllConnections();
      await mf.dispose();
    };
    return { stop, counts, clock, api: base, relay: relayBase, status: `http://127.0.0.1:${status.address().port}` };
  } catch (e) {
    stopped = true;
    for (const t of timers) clearTimeout(t);
    status?.close();
    await mf.dispose().catch(() => {});
    throw e;
  }
}
