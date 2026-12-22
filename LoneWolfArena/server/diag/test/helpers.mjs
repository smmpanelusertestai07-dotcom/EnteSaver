// wa-diag test helpers: its own database on the game's D1 stand-in (../../test/helpers.mjs) with
// every migration of diag/migrations, keeping what the Worker sends and what it writes; a crash
// report the way the Unity game makes one; and POST /v1/diag through the Worker's own handler.
import { randomBytes } from 'node:crypto';
import { readFileSync, readdirSync } from 'node:fs';
import { D1Shim } from '../../test/helpers.mjs';
import { handle } from '../src/diag.js';
import worker from '../src/index.js';

const DIR = new URL('../migrations/', import.meta.url);
export const DIAG_MIGRATIONS = readdirSync(DIR).filter((f) => /^\d{4}_.*\.sql$/.test(f)).sort();
export const diagSql = (f) => readFileSync(new URL(f, DIR), 'utf8');

// The game's D1 stand-in that also keeps what is sent to it:
//   prepared  every prepare() (a query never prepared is never sent)
//   sent      every statement run: {sql, params}
//   written   with meter on, D1's rows written, measured on the database around each statement:
//             every table row that is new or changed (sqlite_sequence's too) and every new index
//             entry (D1 counts one more row per index whose column a write sets)
export class DiagDb extends D1Shim {
  constructor() {
    super();
    this.prepared = 0;
    this.sent = [];
    this.meter = false;
    this.written = 0;
  }

  prepare(sql) {
    this.prepared++;
    return new Watched(this, super.prepare(sql));
  }
}

class Watched {
  constructor(db, st) {
    this.db = db;
    this.st = st;
  }

  bind(...params) {
    return new Watched(this.db, this.st.bind(...params));
  }

  execute() {
    const before = this.db.meter ? rowsOf(this.db.db) : null;
    const r = this.st.execute();
    if (before) this.db.written += newRows(before, rowsOf(this.db.db));
    this.db.sent.push({ sql: this.st.sql, params: this.st.params });
    return r;
  }

  async first(col) {
    await this.db.yieldTurn();
    this.db.calls++;
    const row = this.execute().results[0] ?? null;
    if (col === undefined) return row;
    return row ? (row[col] ?? null) : null;
  }

  async all() {
    await this.db.yieldTurn();
    this.db.calls++;
    return this.execute();
  }

  async run() {
    return this.all();
  }

  async raw() {
    return (await this.all()).results.map((row) => Object.values(row));
  }
}

// Every row of every table and every entry of every index, as keys (and a row's values).
function rowsOf(sqlite) {
  const out = new Map();
  const names = sqlite.prepare("SELECT type, name, tbl_name AS tbl FROM sqlite_master WHERE type IN ('table', 'index')").all();
  for (const { type, name, tbl } of names) {
    if (type === 'table') {
      for (const row of sqlite.prepare(`SELECT rowid AS _rowid_, * FROM "${name}"`).all()) out.set(`${name}#${row._rowid_}`, JSON.stringify(row));
    } else {
      const cols = sqlite.prepare(`PRAGMA index_info("${name}")`).all().map((c) => `"${c.name}"`);
      for (const row of sqlite.prepare(`SELECT ${[...cols, 'rowid'].join(', ')} FROM "${tbl}"`).all()) {
        out.set(`${name}@${JSON.stringify(Object.values(row))}`, '');
      }
    }
  }
  return out;
}

const newRows = (before, after) => [...after].filter(([k, v]) => before.get(k) !== v).length;

// A fresh wa-diag database (every migration, in order, as `wrangler d1 migrations apply` runs them).
export function diagDb() {
  const db = new DiagDb();
  for (const f of DIAG_MIGRATIONS) db.db.exec(diagSql(f));
  return db;
}

// Every row of a table (plain objects).
export const rows = (env, table, where = '') => env.DIAG.db.prepare(`SELECT * FROM ${table} ${where}`).all().map((r) => ({ ...r }));

// The Worker secret DIAG_IP_KEY: a new random one for every run, set through the env object.
export const DIAG_IP_KEY = randomBytes(32).toString('base64');

// The tests' builds have versionCodes far above the newest one given out (RULES code_max): their
// DIAG_RULES raises it; a text of rules that names no code_max of its own gets it too.
export const DIAG_RULES = '{"code_max": 1000}';
export function diagEnv(vars = {}) {
  const r = typeof vars.DIAG_RULES === 'string' && vars.DIAG_RULES.startsWith('{') ? { code_max: 1000, ...JSON.parse(vars.DIAG_RULES) } : null;
  return { DIAG: diagDb(), DIAG_IP_KEY, DIAG_RULES, ...vars, ...(r ? { DIAG_RULES: JSON.stringify(r) } : {}) };
}

// A report as the game sends one (o: fields to change; undefined drops one).
export function report(o = {}) {
  const r = {
    v: 1, app: 'unity', ver: '1.15.0', code: 33, os: 'Android 13', api: 33, model: 'SM-A145F', gfx: 'Vulkan', mem: 3800,
    scene: 'Arena', kind: 'exception', hash: '0123456789abcdef', type: 'NullReferenceException',
    frames: ['WolfArena.Game.Arena.NextRound', 'WolfArena.Game.Arena.Update'], log: ['+12.3s W Arena: round 3 of 5'],
    at: 1765000000000, count: 1, reason: '',
    ...o,
  };
  for (const k of Object.keys(r)) if (r[k] === undefined) delete r[k];
  return r;
}

// POST /v1/diag (o: ip, path, method, headers, raw: a body as it is, now: the server's clock, else
// the Worker's own fetch with Date.now()).
export async function send(env, body, o = {}) {
  const method = o.method ?? 'POST';
  const headers = { 'content-type': 'application/json', 'cf-connecting-ip': o.ip ?? '203.0.113.9', ...(o.headers || {}) };
  const init = { method, headers };
  if (method !== 'GET' && method !== 'HEAD') {
    init.body = o.raw ?? (typeof body === 'string' ? body : JSON.stringify(body));
    if (init.body instanceof ReadableStream) init.duplex = 'half';
  }
  const req = new Request(`http://wa-diag.test${o.path ?? '/v1/diag'}`, init);
  const res = o.now === undefined ? await worker.fetch(req, env) : await handle(req, env, o.now);
  const out = await res.json();
  return { status: res.status, body: out, headers: res.headers };
}
