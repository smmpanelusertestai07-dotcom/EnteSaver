// The non-money Workers stay non-money. wa-relay, wa-match and wa-dl hold the game's D1 database
// (the DB binding of their wrangler.toml), and D1 has no rights per table: what keeps them from the
// money tables is their code alone. This test reads their sources (src/ of each, every file) and
// fails on any SQL write that is not one they make today:
//   wa-relay  its Durable Object's own SQLite (retained, budget): nothing in D1
//   wa-match  its room objects' own SQLite (kv) and the Node host's own file (rooms, outbox): nothing in D1
//   wa-dl     the one D1 table it owns (downloads)
// and on any other way to D1: the binding is used only as DB.prepare('<one literal statement>') (a
// read, or for wa-dl a write of downloads), and code of the other Workers is imported only by the
// names listed here. Then the relay and the download site run through their paths against a
// database that records every statement: reads only (wa-dl: and its counter).
// A Worker that has to write something new is a change of this list, made on purpose.
import assert from 'node:assert/strict';
import { readFileSync, readdirSync, statSync } from 'node:fs';
import { DatabaseSync } from 'node:sqlite';
import { dirname, join, relative, resolve, sep } from 'node:path';
import { fileURLToPath } from 'node:url';
import { after, before, describe, test } from 'node:test';
import { ROOT } from '../src/mqtt.js';
import { MIGRATION_FILES, MIN, SEC, T0, clock, makeEnv, makeKeys, migrationSql, players, setCfg } from '../../test/helpers.mjs';
import { Client, makeHubFor, publish, relayPass, subscribePacket, unsubscribePacket, PINGREQ } from './fakes.mjs';

const SERVER = fileURLToPath(new URL('../../', import.meta.url));

// What each Worker writes today, and where. local: tables of its own SQLite (a Durable Object's, the
// Node host's file), never the game's database; d1: tables of the game's database.
const WORKERS = {
  'wa-relay': { dir: 'relay', local: ['retained', 'budget'], d1: [] },
  'wa-match': { dir: 'match', local: ['kv', 'rooms', 'outbox'], d1: [] },
  'wa-dl': { dir: 'dl', local: [], d1: ['downloads'] },
};

// Code of wa-api a Worker may import (path from server/ -> the names), all of it free of writes.
const BORROWED = {
  'wa-relay': { 'src/auth.js': ['keyFor', 'verifySig'], 'src/settings.js': ['settings'], 'src/util.js': ['ID_RE'] },
  'wa-match': {},
  'wa-dl': {},
};

// The money: balances and their ledger, the coin orders and the payment events, payouts, gifts,
// challenges and their entries, the paid rooms' referee rows, the runtime settings (prices, fees,
// bonuses) and the admin panel's log of money changes. Every table of the game's database is guarded
// all the same (none but wa-dl's own is written); these are named in a failure.
const MONEY = ['accounts', 'ledger', 'pay_orders', 'pay_events', 'withdrawals', 'gifts', 'challenges', 'entries', 'match_paid', 'match_seats', 'config', 'admin_log'];

// ---- the game's database: every table the migrations make (wa-api's and wa-pay's, one database)

function d1Tables() {
  const db = new DatabaseSync(':memory:');
  for (const f of MIGRATION_FILES) db.exec(migrationSql(f));
  const pay = join(SERVER, 'pay', 'migrations');
  for (const f of readdirSync(pay).filter((x) => /^\d{4}_.*\.sql$/.test(x)).sort()) db.exec(readFileSync(join(pay, f), 'utf8'));
  return new Set(db.prepare("SELECT name FROM sqlite_master WHERE type IN ('table', 'view') AND name NOT LIKE 'sqlite_%'").all().map((r) => r.name));
}

// ---- a small lexer: the string literals and the tokens of a JavaScript source

const REGEX_AFTER = new Set(['', 'r', '(', ',', '=', ':', '[', '!', '&', '|', '?', '{', '}', ';', '+', '-', '*', '%', '<', '>', '~', '^', '=>',
  'return', 'typeof', 'instanceof', 'in', 'of', 'new', 'delete', 'void', 'throw', 'case', 'do', 'else', 'yield', 'await']);
export const SUB = '\u0001'; // a template literal's ${...}, in its text

/**
 * The tokens of a source: {t: 's' (a string or template literal: v its text, each ${...} as SUB),
 * 'i' (a name), 'n' (a number), 'p' (a punctuation mark), line}. Comments and regular expressions
 * are skipped. Enough of JavaScript for this repository's Workers; anything it cannot read throws.
 */
export function lex(src) {
  const tokens = [];
  let prev = '';
  const lineAt = (i) => src.slice(0, i).split('\n').length;
  const fail = (i, what) => {
    throw new Error(`the lexer: ${what} at line ${lineAt(i)}`);
  };
  const push = (t, v, at) => tokens.push({ t, v, line: lineAt(at) });
  function quoted(i, q) {
    let j = i + 1;
    while (j < src.length && src[j] !== q) {
      if (src[j] === '\n') fail(i, 'a string that does not end');
      j += src[j] === '\\' ? 2 : 1;
    }
    if (j >= src.length) fail(i, 'a string that does not end');
    return { text: src.slice(i + 1, j), end: j + 1 };
  }
  function template(i) {
    let text = '';
    let j = i + 1;
    while (j < src.length && src[j] !== '`') {
      if (src[j] === '\\') {
        text += src.slice(j, j + 2);
        j += 2;
      } else if (src[j] === '$' && src[j + 1] === '{') {
        text += SUB;
        j = code(j + 2, true);
      } else text += src[j++];
    }
    if (j >= src.length) fail(i, 'a template that does not end');
    return { text, end: j + 1 };
  }
  function regex(i) {
    let j = i + 1;
    let inClass = false;
    for (; j < src.length; j++) {
      const c = src[j];
      if (c === '\\') j++;
      else if (c === '\n') fail(i, 'a regular expression that does not end');
      else if (inClass) inClass = c !== ']';
      else if (c === '[') inClass = true;
      else if (c === '/') break;
    }
    for (j++; j < src.length && /[a-z]/i.test(src[j]); j++);
    return j;
  }
  // code up to the end (or, in a template, up to the "}" that closes its ${): the index after it
  function code(i, inTemplate) {
    let depth = 0;
    while (i < src.length) {
      const c = src[i];
      const d = src[i + 1] ?? '';
      if (c === '/' && d === '/') {
        const e = src.indexOf('\n', i);
        i = e < 0 ? src.length : e;
      } else if (c === '/' && d === '*') {
        const e = src.indexOf('*/', i + 2);
        if (e < 0) fail(i, 'a comment that does not end');
        i = e + 2;
      } else if (c === '"' || c === "'" || c === '`') {
        const r = c === '`' ? template(i) : quoted(i, c);
        push('s', r.text, i);
        prev = 's';
        i = r.end;
      } else if (c === '/' && REGEX_AFTER.has(prev)) {
        i = regex(i);
        prev = 'r';
      } else if (/[A-Za-z_$]/.test(c)) {
        let j = i;
        while (j < src.length && /[\w$]/.test(src[j])) j++;
        push('i', src.slice(i, j), i);
        prev = src.slice(i, j);
        i = j;
      } else if (/[0-9]/.test(c) || (c === '.' && /[0-9]/.test(d))) {
        let j = i + 1;
        while (j < src.length && (/[\w.]/.test(src[j]) || (/[+-]/.test(src[j]) && /[eE]/.test(src[j - 1]) && !/^0[xX]/.test(src.slice(i, j))))) j++;
        push('n', src.slice(i, j), i);
        prev = 'n';
        i = j;
      } else if (/\s/.test(c)) i++;
      else {
        if (inTemplate && c === '}' && depth === 0) return i + 1;
        if (inTemplate && c === '{') depth++;
        if (inTemplate && c === '}') depth--;
        const p = c === '=' && d === '>' ? '=>' : c;
        push('p', p, i);
        prev = p;
        i += p.length;
      }
    }
    if (inTemplate) fail(i, 'a ${ that does not end');
    return i;
  }
  code(0, false);
  return tokens;
}

// ---- the SQL writes in a text: [{verb, table}] (table '?' when the text does not name it)

const NAME = String.raw`(?:(?:"[^"]*"|\x60[^\x60]*\x60|\[[^\]]*\]|[\w$${SUB}]+)\s*\.\s*)?("[^"]*"|\x60[^\x60]*\x60|\[[^\]]*\]|[\w$${SUB}]+)`;
const WRITES = [
  ['INSERT', String.raw`\bINSERT\s+(?:OR\s+[A-Z]+\s+)?INTO\b(?:\s+${NAME})?`],
  ['REPLACE', String.raw`(?<!\bOR\s+)\bREPLACE\s+INTO\b(?:\s+${NAME})?`],
  ['UPDATE', String.raw`\bUPDATE\s+(?:OR\s+[A-Z]+\s+)?${NAME}\s+SET\b`],
  ['DELETE', String.raw`\bDELETE\s+FROM\b(?:\s+${NAME})?`],
  ['DROP', String.raw`\bDROP\s+(?:TABLE|INDEX|VIEW|TRIGGER)\b(?:\s+IF\s+EXISTS)?(?:\s+${NAME})?`],
  ['ALTER', String.raw`\bALTER\s+TABLE\b(?:\s+${NAME})?`],
  ['CREATE', String.raw`\bCREATE\s+(?:TEMP\s+|TEMPORARY\s+)?(?:VIRTUAL\s+)?TABLE\b(?:\s+IF\s+NOT\s+EXISTS)?(?:\s+${NAME})?`],
  ['CREATE INDEX', String.raw`\bCREATE\s+(?:UNIQUE\s+)?INDEX\b(?:\s+IF\s+NOT\s+EXISTS)?(?:\s+${NAME}\s+ON)?(?:\s+${NAME})?`],
  ['CREATE TRIGGER', String.raw`\bCREATE\s+(?:TEMP\s+|TEMPORARY\s+)?TRIGGER\b`],
].map(([verb, re]) => [verb, new RegExp(re, 'gi')]);

const bare = (name) => (!name || name.includes(SUB) ? '?' : name.replace(/^["`[]|["`\]]$/g, '').toLowerCase());

export function writesOf(text) {
  const out = [];
  for (const [verb, re] of WRITES) {
    for (const m of text.matchAll(re)) out.push({ verb, table: bare(m.slice(1).filter((x) => x !== undefined).at(-1)), i: m.index });
  }
  return out.sort((a, b) => a.i - b.i).map(({ verb, table }) => ({ verb, table }));
}

/** A statement that only reads: no write in it, and it starts as a query does. */
export const isRead = (sql) => writesOf(sql).length === 0 && /^\s*(SELECT|WITH)\b/i.test(sql);

// ---- one Worker's sources

// The first token of the member chain that ends at tk[k] (env.DB, this.env.DB, env?.DB).
function chainStart(tk, k) {
  let s = k;
  for (;;) {
    if (tk[s - 1]?.v !== '.') return s;
    if (tk[s - 2]?.t === 'i') s -= 2;
    else if (tk[s - 2]?.v === '?' && tk[s - 3]?.t === 'i') s -= 3;
    else return s;
  }
}

// The import or re-export that starts at tk[k]: {from, names} ('default', '*' or the names in
// braces; [] for an import of its side effects only), or null when it is not one.
function importAt(tk, k) {
  const t = tk[k];
  if (t.t !== 'i' || (t.v !== 'import' && t.v !== 'export') || tk[k - 1]?.v === '.') return null;
  let j = k + 1;
  if (t.v === 'import' && tk[j]?.v === '.') return null; // import.meta
  if (t.v === 'import' && tk[j]?.v === '(') return { from: tk[j + 1]?.t === 's' ? tk[j + 1].v : '?', names: ['*'], dynamic: true };
  if (t.v === 'import' && tk[j]?.t === 's') return { from: tk[j].v, names: [] };
  if (t.v === 'export' && tk[j]?.v !== '{' && tk[j]?.v !== '*') return null; // export const, function, default ...
  const names = [];
  let braces = false;
  for (; j < tk.length; j++) {
    const x = tk[j];
    if (x.t === 'i' && x.v === 'from' && !braces) return tk[j + 1]?.t === 's' ? { from: tk[j + 1].v, names } : null;
    if (x.v === '{') braces = true;
    else if (x.v === '}') braces = false;
    else if (x.v === '*') names.push('*');
    else if (x.t === 'i' && x.v === 'as') j++; // the local name after "as" is not the one imported
    else if (x.t === 'i') names.push(braces ? x.v : 'default');
    else if (x.v !== ',') return null;
  }
  return null;
}

function jsFiles(dir) {
  const out = [];
  for (const e of readdirSync(dir).sort()) {
    const p = join(dir, e);
    if (statSync(p).isDirectory()) out.push(...jsFiles(p));
    else if (/\.(js|mjs)$/.test(e)) out.push(p);
  }
  return out;
}

/**
 * What a Worker's sources do: writes [{verb, table, at}], db (each use of the DB binding:
 * {ok, sql?, at}) and borrowed (imports from outside its folder: {from, names, at}).
 */
export function survey(dir, sources = null) {
  const root = join(SERVER, dir);
  const files = sources ?? jsFiles(join(root, 'src')).map((f) => [relative(SERVER, f).split(sep).join('/'), readFileSync(f, 'utf8')]);
  const writes = [];
  const db = [];
  const borrowed = [];
  for (const [file, src] of files) {
    const tk = lex(src);
    const at = (k) => `${file}:${tk[k].line}`;
    tk.forEach((t, k) => {
      if (t.t === 's') for (const w of writesOf(t.v)) writes.push({ ...w, at: at(k) });
      // the binding: only DB.prepare('<one literal>') or a presence check (!env.DB)
      if (t.v === 'DB' && (t.t === 'i' || t.t === 's')) {
        const p = (j, v) => tk[j]?.t === 'p' && tk[j].v === v;
        const member = t.t === 'i' && p(k - 1, '.');
        const lit = tk[k + 4];
        const shut = p(k + 5, ',') ? k + 6 : k + 5; // a trailing comma
        if (member && p(k + 1, '.') && tk[k + 2]?.v === 'prepare' && p(k + 3, '(') && lit?.t === 's' && !lit.v.includes(SUB) && p(shut, ')')) {
          db.push({ ok: true, sql: lit.v, at: at(k) });
        } else db.push({ ok: member && p(k + 1, ')') && p(chainStart(tk, k) - 1, '!'), at: at(k) });
      }
      const imp = importAt(tk, k);
      if (imp) borrowed.push({ ...imp, at: at(k), file });
    });
  }
  // only what reaches outside the Worker's own folder
  const outside = borrowed
    .filter((b) => b.dynamic || b.from.startsWith('.'))
    .map((b) => (b.dynamic ? b : { ...b, from: relative(SERVER, resolve(SERVER, dirname(b.file), b.from)).split(sep).join('/') }))
    .filter((b) => b.dynamic || !b.from.startsWith(`${dir}/`));
  return { writes, db, borrowed: outside };
}

const money = (t) => (MONEY.includes(t) ? ` (a money table)` : '');
const where = (list) => list.map((w) => `${w.verb} ${w.table}${money(w.table)} at ${w.at}`).join('; ');

// ---- the checks

describe('the non-money Workers never write the money', () => {
  const tables = d1Tables();

  test('the game\'s database: every money table named here is one of its tables; the Workers\' own tables are not', () => {
    for (const t of MONEY) assert.ok(tables.has(t), `${t}: not a table of the migrations (renamed? then rename it here)`);
    for (const [name, w] of Object.entries(WORKERS)) {
      for (const t of w.local) assert.ok(!tables.has(t), `${name}: its own table ${t} has the name of a table of the game's database`);
      for (const t of w.d1) assert.ok(tables.has(t) && !MONEY.includes(t), `${name}: ${t}`);
    }
  });

  for (const [name, w] of Object.entries(WORKERS)) {
    test(`${name}: writes exactly what it writes today (${[...w.local, ...w.d1].join(', ') || 'nothing'}), through the binding only DB.prepare of one literal statement, and borrows only read-only code`, () => {
      const s = survey(w.dir);
      const allowed = new Set([...w.local, ...w.d1]);
      const wrong = s.writes.filter((x) => !allowed.has(x.table));
      assert.deepEqual(wrong, [], `${name} writes where it must not: ${where(wrong)}`);
      assert.deepEqual([...new Set(s.writes.map((x) => x.table))].sort(), [...allowed].sort(), `${name}: the list of what it writes today is out of date`);
      const loose = s.db.filter((x) => !x.ok);
      assert.deepEqual(loose.map((x) => x.at), [], `${name}: the DB binding used other than as DB.prepare('<one literal statement>') or !env.DB`);
      for (const x of s.db.filter((y) => y.sql !== undefined)) {
        const ws = writesOf(x.sql);
        if (ws.length === 0) assert.ok(isRead(x.sql), `${name}: ${x.at}: not a statement that reads`);
        else assert.ok(ws.every((y) => w.d1.includes(y.table)), `${name} writes the game's database: ${where(ws.map((y) => ({ ...y, at: x.at })))}`);
      }
      const allowedNames = BORROWED[name];
      for (const b of s.borrowed) {
        assert.ok(!b.dynamic, `${name}: a dynamic import at ${b.at}`);
        const ok = allowedNames[b.from];
        assert.ok(ok, `${name} imports ${b.from} at ${b.at}: code of another Worker that this test has not cleared`);
        for (const n of b.names) assert.ok(ok.includes(n), `${name} imports ${n} from ${b.from} at ${b.at}: not one of ${ok.join(', ')}`);
      }
    });
  }

  test('the scanner itself: writes in strings and templates are found, comments and regular expressions do not fool it', () => {
    const one = (src) => survey('relay', [['relay/src/x.js', src]]);
    const tablesOf = (src) => one(src).writes.map((x) => `${x.verb} ${x.table}`);
    assert.deepEqual(tablesOf("db.prepare('update Accounts set coins = 1')"), ['UPDATE accounts']);
    assert.deepEqual(tablesOf('x(`INSERT OR REPLACE INTO "ledger" (a) VALUES (?)`)'), ['INSERT ledger']);
    assert.deepEqual(tablesOf('x(`DELETE FROM ${t} WHERE 1`)'), ['DELETE ?']);
    assert.deepEqual(tablesOf("x('DELETE FROM ' + t)"), ['DELETE ?']);
    assert.deepEqual(tablesOf('x(`REPLACE INTO main.gifts VALUES (1)`, `DROP TABLE IF EXISTS withdrawals`)'), ['REPLACE gifts', 'DROP withdrawals']);
    assert.deepEqual(tablesOf("x('CREATE UNIQUE INDEX IF NOT EXISTS i ON pay_orders (a)', 'ALTER TABLE challenges ADD x')"), ['CREATE INDEX pay_orders', 'ALTER challenges']);
    assert.deepEqual(tablesOf("x('INSERT INTO kv (k) VALUES (1) ON CONFLICT (k) DO UPDATE SET v = excluded.v')"), ['INSERT kv'], 'an upsert is one write');
    assert.deepEqual(tablesOf("// DELETE FROM accounts\n/* UPDATE ledger SET a = 1 */ const r = /'DELETE FROM x/; y = a / 2; z('ok')"), []);
    assert.deepEqual(tablesOf("const r = /[/'`]/g; q('UPDATE gifts SET a = 1')"), ['UPDATE gifts'], 'a quote inside a regular expression');
    assert.deepEqual(tablesOf('const t = `a ${`b ${"DELETE FROM entries"}`} c`'), ['DELETE entries'], 'nested templates');
    const db = (src) => one(src).db.map((x) => x.ok);
    assert.deepEqual(db("env.DB.prepare('SELECT 1').first(); if (!env.DB) return; this.env.DB.prepare(`SELECT 2`); env.DB.prepare(\n  `SELECT 3`,\n)"), [true, true, true, true]);
    const loose = "env.DB.batch([]); env.DB.exec('x'); const d = env.DB; f(env.DB); env.DB.prepare(sql); env.DB.prepare('A' + b); env['DB']; const { DB } = env; env.DB.prepare('SELECT 1', x); env.DB?.prepare('SELECT 1'); if (env.DB) x()";
    assert.deepEqual(db(loose), loose.split(';').map(() => false));
    const imp = one("import { keyFor as k, verifySig } from '../../src/auth.js';\nimport x, * as all from '../../src/pay.js';\nimport { a } from './y.js';\nconst m = await import('z');").borrowed;
    assert.deepEqual(imp.map((b) => [b.from, b.names]), [['src/auth.js', ['keyFor', 'verifySig']], ['src/pay.js', ['default', '*']], ['z', ['*']]]);
  });
});

// ---- the running Workers: every statement they send the game's database

/** The game's D1 stand-in, every statement it is given recorded in `seen`. */
function recorder(db) {
  const seen = [];
  return {
    seen,
    db: {
      db: db.db,
      prepare: (sql) => (seen.push(sql), db.prepare(sql)),
      batch: (list) => (seen.push(...list.map((s) => s.sql)), db.batch(list)),
      exec: (sql) => (seen.push(sql), db.exec(sql)),
    },
  };
}

describe('the running Workers send the game\'s database reads only', () => {
  before(async () => {
    clock.set(T0);
    await makeKeys(4);
  });
  after(() => clock.restore());

  test('wa-relay: logins, publishes, subscriptions, retained messages and the retention alarm', async () => {
    const env = makeEnv();
    const [a, b, c] = await players(env, 3, 'G');
    setCfg(env, 'chat_keep_h', 2);
    const rec = recorder(env.DB);
    env.DB = rec.db; // from here on only the relay talks to the database
    const hub = await makeHubFor(env);
    const R = (t) => `${ROOT}/${t}`;
    const sa = new Client(hub);
    await sa.login(a);
    await sa.send(subscribePacket(1, R('lobby'), R(`fm/${a.id}/+`)), publish(R(`p/${a.id}`), 'card', true), publish(R(`fm/${b.id}/${a.id}`), 'line', true));
    await sa.send(publish(R('lobby'), 'hi'), unsubscribePacket(2, R('lobby')), PINGREQ);
    const sb = new Client(hub);
    await sb.login(b);
    await sb.send(subscribePacket(1, R('p/+')));
    await new Client(hub).login(c, { pass: relayPass(c, Date.now(), a.sk) }); // refused
    clock.add(2 * 3600 * SEC + MIN);
    await hub.alarm();
    assert.ok(rec.seen.length >= 3, 'the relay read the database');
    assert.deepEqual(rec.seen.filter((s) => !isRead(s)), [], 'the relay sent a statement that is not a read');
  });

  test('wa-relay with a daily budget: an account past it, its refused login, the re-check of a blocked account', async () => {
    clock.set(T0);
    const env = makeEnv({ RELAY_LIMITS: JSON.stringify({ day: 6, save: 2 }) }); // the test's own numbers
    const [a, b] = await players(env, 2, 'H');
    const rec = recorder(env.DB);
    env.DB = rec.db;
    const hub = await makeHubFor(env);
    const sa = new Client(hub);
    await sa.login(a);
    const was = console.error;
    console.error = () => {};
    try {
      for (let i = 0; i < 7; i++) await sa.send(PINGREQ);
    } finally {
      console.error = was;
    }
    assert.ok(sa.closed, 'past the budget');
    await new Client(hub).login(a); // refused
    const sb = new Client(hub);
    await sb.login(b);
    env.DB.db.prepare('UPDATE accounts SET closed = 1, blocked = 1 WHERE id = ?').run(b.id); // the admin panel, not the relay
    clock.add(5 * MIN);
    await hub.alarm(); // the re-check
    assert.ok(sb.closed, 'the blocked account is out');
    await new Client(hub).login(b); // refused
    clock.set(T0 + 3600 * SEC);
    await hub.alarm(); // the retention run
    assert.ok(rec.seen.length >= 4, 'the relay read the database');
    assert.deepEqual(rec.seen.filter((x) => !isRead(x)), [], 'the relay sent a statement that is not a read');
  });

  test('wa-dl: the page, a download whole and in ranges, HEAD: reads, and writes of downloads only', async () => {
    const { dlEnv, get, makeBuild, publish: publishBuild, BASE, newDb } = await import('../../dl/test/helpers.mjs');
    const rec = recorder(newDb());
    const env = dlEnv({ DB: rec.db });
    const b = await publishBuild(env, makeBuild());
    const url = BASE + b.entry.name;
    await get(env, BASE);
    await get(env, url);
    await get(env, url, { headers: { range: 'bytes=0-99' } });
    await get(env, url, { method: 'HEAD' });
    await get(env, '/');
    const writes = rec.seen.flatMap((s) => writesOf(s).map((w) => w.table));
    assert.ok(writes.length > 0, 'the counter wrote');
    assert.deepEqual([...new Set(writes)], ['downloads']);
    assert.deepEqual(rec.seen.filter((s) => writesOf(s).length === 0 && !isRead(s)), []);
  });
});
