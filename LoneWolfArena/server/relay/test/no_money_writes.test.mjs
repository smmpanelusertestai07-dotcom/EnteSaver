// The non-money Workers stay non-money. wa-relay, wa-match and wa-dl hold the game's D1 database
// (the DB binding of their wrangler.toml), and D1 has no rights per table: what keeps them from the
// money tables is their code alone. This test reads their sources (src/ of each, every file) and
// fails on any SQL write that is not one they make today:
//   wa-relay  its Durable Object's own SQLite (retained, budget, logins): nothing in D1
//   wa-match  its room objects' own SQLite (kv) and the Node host's own file (rooms, outbox); in D1
//             the one table it owns (net_stats, the round-trip counts), by its one upsert
//   wa-dl     the one D1 table it owns (downloads), by its one INSERT
// and on any other way to D1: the binding is used only as DB.prepare('<one literal statement>') (a
// read, or the one write of the table the Worker owns), and code of the other Workers is imported
// only by the names listed here, all that code reaches being held to the same rule. SQL is read as
// SQLite reads it (comments, quoted names, aliases, index clauses; a JavaScript literal as its
// value).
// Then the relay and the download site run through their paths against a database whose tables
// refuse every write that does not come from the test itself (wa-dl: but downloads), whatever its
// spelling, and that records every statement it is given: reads only (wa-dl: and its counter).
// A Worker that has to write something new is a change of this list, made on purpose.
import assert from 'node:assert/strict';
import { readFileSync, readdirSync, statSync } from 'node:fs';
import { DatabaseSync } from 'node:sqlite';
import { dirname, extname, join, relative, resolve, sep } from 'node:path';
import { fileURLToPath } from 'node:url';
import { isDeepStrictEqual } from 'node:util';
import { after, before, describe, test } from 'node:test';
import { front } from '../src/front.js';
import { ROOT } from '../src/mqtt.js';
import { MIGRATION_FILES, MIN, SEC, T0, clock, makeEnv, makeKeys, migrationSql, players, setCfg } from '../../test/helpers.mjs';
import { Client, lineHeaders, makeHubFor, publish, relayPass, subscribePacket, unsubscribePacket, PINGREQ } from './fakes.mjs';

const SERVER = fileURLToPath(new URL('../../', import.meta.url));

// What each Worker writes today, and where. local: tables of its own SQLite (a Durable Object's, the
// Node host's file), never the game's database; d1: tables of the game's database -> the verbs.
const WORKERS = {
  'wa-relay': { dir: 'relay', local: ['retained', 'budget', 'logins', 'strays'], d1: {} },
  'wa-match': { dir: 'match', local: ['kv', 'rooms', 'outbox'], d1: { net_stats: ['INSERT'] } },
  'wa-dl': { dir: 'dl', local: [], d1: { downloads: ['INSERT'] } },
};

// Code of wa-api a Worker may import (path from server/ -> the names). What those names reach (in
// their modules and the modules these import) may send D1 only DB.prepare('<one literal read>').
const BORROWED = {
  'wa-relay': { 'src/auth.js': ['authHeaders', 'keyFor', 'verifySig'], 'src/settings.js': ['isFallback', 'settings'], 'src/util.js': ['ID_RE'] },
  'wa-match': {},
  'wa-dl': {},
};

// Files a Worker bundles from its own folder outside src/ (wrangler.toml rules, type Data).
const DATA = ['.webp', '.woff2', '.png'];

// The money: balances and their ledger, the coin orders and the payment events, payouts, gifts,
// challenges and their entries, the paid rooms' referee rows, the runtime settings (prices, fees,
// bonuses) and the admin panel's log of money changes. Every table of the game's database is guarded
// all the same (none but wa-dl's and wa-match's own is written); these are named in a failure.
const MONEY = ['accounts', 'ledger', 'pay_orders', 'pay_events', 'withdrawals', 'gifts', 'challenges', 'entries', 'match_paid', 'match_seats', 'config', 'admin_log'];

// ---- the game's database: every table the migrations make (wa-api's and wa-pay's, one database)

const PAY_MIGRATIONS = join(SERVER, 'pay', 'migrations');
const payMigrations = () => readdirSync(PAY_MIGRATIONS).filter((x) => /^\d{4}_.*\.sql$/.test(x)).sort().map((f) => readFileSync(join(PAY_MIGRATIONS, f), 'utf8'));

function d1Tables() {
  const db = new DatabaseSync(':memory:');
  for (const f of MIGRATION_FILES) db.exec(migrationSql(f));
  for (const sql of payMigrations()) db.exec(sql);
  return new Set(db.prepare("SELECT name FROM sqlite_master WHERE type IN ('table', 'view') AND name NOT LIKE 'sqlite_%'").all().map((r) => r.name));
}

// ---- a small lexer: the string literals and the tokens of a JavaScript source

const REGEX_AFTER = new Set(['', 'r', '(', ',', '=', ':', '[', '!', '&', '|', '?', '{', '}', ';', '+', '-', '*', '%', '<', '>', '~', '^', '=>',
  'return', 'typeof', 'instanceof', 'in', 'of', 'new', 'delete', 'void', 'throw', 'case', 'do', 'else', 'yield', 'await']);
export const SUB = '\u0001'; // a template literal's ${...}, in its text

// A literal's value: its escapes read as JavaScript reads them (\x41, A, \u{41}, \n, a line
// continuation, \' ...).
const ESCAPED = { n: '\n', t: '\t', r: '\r', b: '\b', f: '\f', v: '\v', 0: '\0', '\n': '', '\r\n': '', '\r': '', ' ': '', ' ': '' };
function cook(text) {
  return text.replace(/\\(u\{[0-9a-fA-F]{1,6}\}|u[0-9a-fA-F]{4}|x[0-9a-fA-F]{2}|\r\n|[\s\S])/g, (_, e) => {
    if (e.length > 2 && (e[0] === 'u' || e[0] === 'x')) {
      const n = parseInt(e.replace(/^u\{|^[ux]|\}$/g, ''), 16);
      return n <= 0x10ffff ? String.fromCodePoint(n) : e;
    }
    return ESCAPED[e] ?? e;
  });
}

/**
 * The tokens of a source: {t: 's' (a string or template literal: v its value, each ${...} as SUB,
 * raw its text as written), 'r' (a regular expression), 'i' (a name), 'n' (a number), 'p' (a
 * punctuation mark), v, line}. Comments are skipped. Enough of JavaScript for this repository's
 * Workers; anything it cannot read throws (a backslash outside a literal too: a name written with
 * escapes is a name the checks would not see).
 */
export function lex(src) {
  const tokens = [];
  let prev = '';
  const lineAt = (i) => src.slice(0, i).split('\n').length;
  const fail = (i, what) => {
    throw new Error(`the lexer: ${what} at line ${lineAt(i)}`);
  };
  const push = (t, v, at, more = {}) => tokens.push({ t, v, ...more, line: lineAt(at) });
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
        push('s', cook(r.text), i, { raw: r.text });
        prev = 's';
        i = r.end;
      } else if (c === '/' && REGEX_AFTER.has(prev)) {
        const e = regex(i);
        push('r', src.slice(i, e), i);
        prev = 'r';
        i = e;
      } else if (/[A-Za-z_$]/.test(c)) {
        let j = i;
        while (j < src.length && /[\w$]/.test(src[j])) j++;
        if (src[j] === '\\') fail(j, 'a backslash outside a literal');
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
        if (c === '\\') fail(i, 'a backslash outside a literal');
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

// ---- SQL as SQLite reads it

const WORD = /[\w$\u0001\u0080-￿]/;

/**
 * The words of an SQL text: comments skipped, a string literal one token {s}, a quoted name one
 * word {w, q: true}, a name or keyword {w}, any other character {p}. plain: no comments and no
 * strings, quote marks read as nothing (a part of a statement read on its own, as a literal that
 * is only a piece of one, hides nothing behind them).
 */
function sqlWords(text, plain = false) {
  const out = [];
  for (let i = 0; i < text.length; ) {
    const c = text[i];
    const d = text[i + 1];
    if (/\s/.test(c) || (plain && `'"\`[]`.includes(c))) i++;
    else if (!plain && c === '-' && d === '-') {
      const e = text.indexOf('\n', i);
      i = e < 0 ? text.length : e + 1;
    } else if (!plain && c === '/' && d === '*') {
      const e = text.indexOf('*/', i + 2);
      i = e < 0 ? text.length : e + 2;
    } else if (!plain && `'"\`[`.includes(c)) {
      const close = c === '[' ? ']' : c;
      let v = '';
      let j = i + 1;
      for (; j < text.length; j++) {
        if (text[j] !== close) v += text[j];
        else if (close !== ']' && text[j + 1] === close) v += text[j++];
        else break;
      }
      out.push(c === "'" ? { s: v } : { w: v, q: true });
      i = j + 1;
    } else if (WORD.test(c)) {
      let j = i;
      while (j < text.length && WORD.test(text[j])) j++;
      out.push({ w: text.slice(i, j) });
      i = j;
    } else {
      out.push({ p: c });
      i++;
    }
  }
  return out;
}

const OBJECTS = ['TABLE', 'INDEX', 'VIEW', 'TRIGGER'];

// The writes in one reading of a text (sqlWords): [{verb, table}].
function writesIn(w) {
  const out = [];
  const key = (k) => (w[k]?.w !== undefined && !w[k].q ? w[k].w.toUpperCase() : null); // an unquoted word
  // the [schema.]name at k: [its table ('?' when it is built at run time or missing), the index after it]
  const nameAt = (k) => {
    if (w[k]?.w === undefined) return ['?', k];
    if (w[k + 1]?.p === '.' && w[k + 2]?.w !== undefined) k += 2;
    return [w[k].w.includes(SUB) ? '?' : w[k].w.toLowerCase(), k + 1];
  };
  for (let k = 0; k < w.length; k++) {
    const v = key(k);
    if ((v === 'INSERT' || v === 'REPLACE') && key(k - 1) !== 'OR') {
      const into = v === 'INSERT' && key(k + 1) === 'OR' ? k + 3 : k + 1; // INSERT OR <what> INTO
      if (key(into) === 'INTO') out.push({ verb: v, table: nameAt(into + 1)[0] });
    } else if (v === 'UPDATE') {
      // UPDATE [OR <what>] [schema.]table [AS alias] [INDEXED BY index | NOT INDEXED] SET (the
      // upsert's DO UPDATE SET is a part of its INSERT, which is the write)
      let j = key(k + 1) === 'OR' ? k + 3 : k + 1;
      if (key(j) === 'SET') continue;
      const [table, end] = nameAt(j);
      j = end;
      if (key(j) === 'AS') j += 2;
      if (key(j) === 'INDEXED' && key(j + 1) === 'BY') j += 3;
      else if (key(j) === 'NOT' && key(j + 1) === 'INDEXED') j += 2;
      if (key(j) === 'SET') out.push({ verb: 'UPDATE', table });
    } else if (v === 'DELETE' && key(k + 1) === 'FROM') out.push({ verb: 'DELETE', table: nameAt(k + 2)[0] });
    else if (v === 'DROP' && OBJECTS.includes(key(k + 1))) {
      const j = key(k + 2) === 'IF' && key(k + 3) === 'EXISTS' ? k + 4 : k + 2;
      out.push({ verb: 'DROP', table: nameAt(j)[0] });
    } else if (v === 'ALTER' && key(k + 1) === 'TABLE') out.push({ verb: 'ALTER', table: nameAt(k + 2)[0] });
    else if (v === 'CREATE') {
      let j = k + 1;
      while (['TEMP', 'TEMPORARY', 'UNIQUE', 'VIRTUAL'].includes(key(j))) j++;
      const what = key(j);
      if (!OBJECTS.includes(what)) continue;
      j++;
      if (key(j) === 'IF' && key(j + 1) === 'NOT' && key(j + 2) === 'EXISTS') j += 3;
      const [name, end] = nameAt(j);
      if (what === 'TABLE') out.push({ verb: 'CREATE', table: name });
      else if (what === 'INDEX') out.push({ verb: 'CREATE INDEX', table: key(end) === 'ON' ? nameAt(end + 1)[0] : '?' });
      else out.push({ verb: `CREATE ${what}`, table: what === 'VIEW' ? name : '?' });
    }
  }
  return out;
}

/** The SQL writes in a text: [{verb, table}] (table '?' when the text does not name it). */
export function writesOf(text) {
  const out = writesIn(sqlWords(text));
  // what a literal that is only a piece of a statement could hide behind a quote or a comment mark
  const left = out.map((x) => `${x.verb} ${x.table}`);
  for (const x of writesIn(sqlWords(text, true))) {
    const at = left.indexOf(`${x.verb} ${x.table}`);
    if (at >= 0) left.splice(at, 1);
    else out.push(x);
  }
  return out;
}

/** A statement that only reads: one statement, starting as a query does, with no write in it. */
export function isRead(sql) {
  if (writesOf(sql).length > 0) return false;
  const w = sqlWords(sql);
  const first = w[0]?.w !== undefined && !w[0].q ? w[0].w.toUpperCase() : '';
  const semi = w.findIndex((x) => x.p === ';');
  return (first === 'SELECT' || first === 'WITH') && (semi < 0 || w.slice(semi).every((x) => x.p === ';'));
}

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

// Every file under dir: [the .js / .mjs ones, the others] (a Worker's src/ holds only the first).
function filesUnder(dir) {
  const js = [];
  const other = [];
  for (const e of readdirSync(dir).sort()) {
    const p = join(dir, e);
    if (statSync(p).isDirectory()) {
      const [a, b] = filesUnder(p);
      js.push(...a);
      other.push(...b);
    } else (/\.(js|mjs)$/.test(e) ? js : other).push(p);
  }
  return [js, other];
}

const fromServer = (p) => relative(SERVER, p).split(sep).join('/');
const resolvePath = (file, spec) => fromServer(resolve(SERVER, dirname(file), spec));

/**
 * What a Worker's sources do: writes [{verb, table, at}], db (each use of the DB binding:
 * {ok, sql?, at}), borrowed (imports of code outside its src/: {from, names, at}) and other
 * (files under src/ that are not .js or .mjs, which nothing here reads).
 */
export function survey(dir, sources = null) {
  const root = join(SERVER, dir);
  let other = [];
  let files = sources;
  if (!files) {
    const [js, rest] = filesUnder(join(root, 'src'));
    files = js.map((f) => [fromServer(f), readFileSync(f, 'utf8')]);
    other = rest.map(fromServer);
  }
  const writes = [];
  const db = [];
  const borrowed = [];
  for (const [file, src] of files) {
    const tk = lex(src);
    const at = (k) => `${file}:${tk[k].line}`;
    tk.forEach((t, k) => {
      if (t.t === 's') for (const text of new Set([t.v, t.raw])) for (const w of writesOf(text)) writes.push({ ...w, at: at(k) });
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
  // only what reaches outside the Worker's own src/ (the data files its wrangler.toml bundles aside)
  const outside = borrowed
    .filter((b) => b.dynamic || b.from.startsWith('.'))
    .map((b) => (b.dynamic ? b : { ...b, from: resolvePath(b.file, b.from) }))
    .filter((b) => b.dynamic || !(b.from.startsWith(`${dir}/src/`) || (b.from.startsWith(`${dir}/`) && DATA.includes(extname(b.from)))));
  return { writes, db, borrowed: outside, other };
}

// ---- code a Worker borrows: what the borrowed names reach

/**
 * A module's top-level statements: {start, end (token indexes), names (what it declares), refs
 * (every name in it), imports [{local, from, name}], exports [{name, local} | {name, from,
 * imported} | {star}]}. A statement ends at a ";" or at the "}" of a function's or a class's body.
 */
function topLevel(tk) {
  const out = [];
  const declaresBlock = (s) => {
    let k = s;
    if (tk[k]?.v === 'export') k++;
    if (tk[k]?.v === 'default') k++;
    if (tk[k]?.v === 'async') k++;
    return tk[k]?.t === 'i' && (tk[k].v === 'function' || tk[k].v === 'class');
  };
  const statement = (s, e) => {
    const body = tk.slice(s, e + 1);
    const v = (i) => (body[i]?.t === 's' ? null : body[i]?.v);
    const names = new Set();
    const imports = [];
    const exports = [];
    if (v(0) === 'import' && v(1) !== '(' && v(1) !== '.') {
      let j = 1;
      let braces = false;
      const specs = [];
      for (; j < body.length && !(v(j) === 'from' && !braces) && body[j].t !== 's'; j++) {
        if (v(j) === '{') braces = true;
        else if (v(j) === '}') braces = false;
        else if (v(j) === '*' && v(j + 1) === 'as') {
          specs.push(['*', v(j + 2)]);
          j += 2;
        } else if (body[j].t === 'i' && braces && v(j + 1) === 'as') {
          specs.push([v(j), v(j + 2)]);
          j += 2;
        } else if (body[j].t === 'i') specs.push([braces ? v(j) : 'default', v(j)]);
      }
      const from = body[j]?.t === 's' ? body[j].v : body[j + 1]?.v;
      for (const [name, local] of specs) imports.push({ local, from, name });
      imports.push({ from, name: null }); // the module runs when it is imported
    } else if (v(0) === 'export' && v(1) === '*') {
      const from = v(2) === 'as' ? body[5]?.v : body[3]?.v;
      if (v(2) === 'as') exports.push({ name: v(3), from, imported: '*' });
      else exports.push({ star: from });
      imports.push({ from, name: null }); // the module runs when it is imported
    } else if (v(0) === 'export' && v(1) === '{') {
      const close = body.findIndex((t) => t.v === '}' && t.t === 'p');
      const from = v(close + 1) === 'from' ? body[close + 2]?.v : null;
      for (let j = 2; j < close; j++) {
        if (body[j].t !== 'i') continue;
        const local = v(j);
        const name = v(j + 1) === 'as' ? v(j + 2) : local;
        if (v(j + 1) === 'as') j += 2;
        exports.push(from ? { name, from, imported: local } : { name, local });
      }
      if (from !== null) imports.push({ from, name: null });
    } else {
      let i = 0;
      const exported = v(0) === 'export';
      if (exported) i++;
      if (v(i) === 'default') {
        names.add('default');
        i++;
      }
      if (v(i) === 'async') i++;
      if (v(i) === 'function' || v(i) === 'class') {
        i++;
        if (v(i) === '*') i++;
        if (body[i]?.t === 'i') names.add(v(i));
      } else if (['const', 'let', 'var'].includes(v(i))) {
        // its names: the first and each one after a "," of its own level; every name of a pattern
        let depth = 0;
        let next = true;
        for (let j = i + 1; j < body.length; j++) {
          const t = body[j];
          if (t.t === 'p' && '([{'.includes(t.v)) {
            if (next && depth === 0) {
              let d = 0;
              for (; j < body.length; j++) {
                if (body[j].t === 'p' && '([{'.includes(body[j].v)) d++;
                else if (body[j].t === 'p' && ')]}'.includes(body[j].v)) d--;
                else if (body[j].t === 'i') names.add(body[j].v);
                if (d === 0) break;
              }
              next = false;
            } else depth++;
          } else if (t.t === 'p' && ')]}'.includes(t.v)) depth--;
          else if (depth === 0 && t.t === 'p' && t.v === ',') next = true;
          else if (depth === 0 && next && t.t === 'i') {
            names.add(t.v);
            next = false;
          }
        }
      }
      if (exported) for (const n of names) exports.push({ name: n, local: n });
    }
    const refs = new Set(body.filter((t) => t.t === 'i').map((t) => t.v));
    return { start: s, end: e, names, refs, imports, exports };
  };
  // a block that ends a statement without a ";" (if, for, try ...): the next one starts a new one
  const STARTS = ['export', 'import', 'const', 'let', 'var', 'function', 'class', 'async', 'if', 'for', 'try', 'switch'];
  let depth = 0;
  let start = 0;
  for (let k = 0; k < tk.length; k++) {
    const t = tk[k];
    if (t.t !== 'p') continue;
    if ('([{'.includes(t.v)) depth++;
    else if (')]}'.includes(t.v)) {
      depth--;
      if (depth === 0 && t.v === '}' && (declaresBlock(start) || (tk[k + 1]?.t === 'i' && STARTS.includes(tk[k + 1].v)))) {
        out.push(statement(start, k));
        start = k + 1;
      }
    } else if (t.v === ';' && depth === 0) {
      out.push(statement(start, k));
      start = k + 1;
    }
  }
  if (start < tk.length) out.push(statement(start, tk.length - 1));
  return out;
}

/**
 * The top-level statements that roots ([[path from server/, exported name]]) reach: the ones that
 * declare them, then every statement that declares a name used in a statement reached (in its own
 * module, or through an import or a re-export in another), and every statement of a module that
 * runs (one that is imported) but declares nothing. A name is "used" wherever it is written, a
 * property's name too: more than is reached, never less. files: sources by path, else the disk.
 * {reached: [{path, tk, s}], problems: [text]}.
 */
export function reach(roots, files = null) {
  const modules = new Map();
  const problems = [];
  const moduleAt = (path) => {
    if (!modules.has(path)) {
      const src = files?.get(path) ?? readFileSync(join(SERVER, path), 'utf8');
      const tk = lex(src);
      modules.set(path, { path, tk, statements: topLevel(tk) });
    }
    return modules.get(path);
  };
  const reached = [];
  const marked = new Set();
  const done = new Set();
  const work = roots.map(([path, name]) => ({ path, name, exported: true }));
  const mark = (m, i) => {
    if (marked.has(`${m.path}#${i}`)) return;
    marked.add(`${m.path}#${i}`);
    const s = m.statements[i];
    reached.push({ path: m.path, tk: m.tk, s });
    for (const r of s.refs) work.push({ path: m.path, name: r, exported: false });
    for (const imp of s.imports) {
      if (!imp.from) problems.push(`${m.path}:${m.tk[s.start].line}: an import this test cannot read`);
      else if (imp.from.startsWith('.')) work.push({ path: resolvePath(m.path, imp.from), name: null, exported: false });
    }
  };
  while (work.length) {
    const { path, name, exported } = work.pop();
    const id = `${path}|${exported}|${name}`;
    if (done.has(id)) continue;
    done.add(id);
    const m = moduleAt(path);
    if (name === null) {
      // the module runs: what it does at the top
      m.statements.forEach((s, i) => {
        if (s.names.size === 0 && s.exports.every((e) => e.local === undefined)) mark(m, i);
      });
    } else if (exported) {
      let found = false;
      for (const s of m.statements) {
        for (const e of s.exports) {
          if (e.name === name && e.local !== undefined) work.push({ path, name: e.local, exported: false });
          else if (e.name === name && e.from) work.push({ path: resolvePath(path, e.from), name: e.imported === '*' ? null : e.imported, exported: e.imported !== '*' });
          else continue;
          found = true;
        }
      }
      if (!found) {
        const stars = m.statements.flatMap((s) => s.exports.filter((e) => e.star));
        for (const e of stars) work.push({ path: resolvePath(path, e.star), name, exported: true });
        if (stars.length === 0) problems.push(`${path} exports no ${name}`);
      }
      work.push({ path, name: null, exported: false });
    } else {
      m.statements.forEach((s, i) => {
        if (s.names.has(name)) mark(m, i);
        for (const imp of s.imports) {
          if (imp.local !== name || !imp.from?.startsWith('.')) continue;
          const target = resolvePath(path, imp.from);
          if (imp.name === '*') moduleAt(target).statements.forEach((x) => x.names.forEach((n) => work.push({ path: target, name: n, exported: false })));
          else work.push({ path: target, name: imp.name, exported: true });
        }
      });
    }
  }
  return { reached, problems };
}

// Whether the token at k is a regular expression, or names one (a top-level const of its module).
function regexAt(m, k) {
  const t = m.tk[k];
  if (t?.t === 'r') return true;
  if (t?.t !== 'i' || m.tk[k - 1]?.v === '.') return false;
  return m.statements.some((s) => {
    const body = m.tk.slice(s.start, s.end + 1).filter((x) => x.v !== 'export');
    return body[0]?.v === 'const' && body[1]?.v === t.v && body[2]?.v === '=' && body[3]?.t === 'r' && (body.length === 4 || (body.length === 5 && body[4].v === ';'));
  });
}

/**
 * What the code reached may not do: hold an SQL write in a literal, or send D1 anything but
 * .prepare('<one literal statement that reads>') (no exec, batch, computed or detached method,
 * dynamic import). [text] of each.
 */
export function borrowedProblems(reached) {
  const bad = [];
  const sends = ['prepare', 'exec', 'batch'];
  const statements = new Map();
  for (const r of reached) statements.set(r.path, [...(statements.get(r.path) ?? []), r.s]);
  for (const { path, tk, s } of reached) {
    const m = { tk, statements: statements.get(path) };
    for (let k = s.start; k <= s.end; k++) {
      const t = tk[k];
      const at = `${path}:${t.line}`;
      if (t.t === 's') {
        for (const text of new Set([t.v, t.raw])) for (const w of writesOf(text)) bad.push(`${w.verb} ${w.table} at ${at}`);
        if (sends.includes(t.v)) bad.push(`"${t.v}" as a name at ${at}`);
      } else if (t.t === 'i' && sends.includes(t.v)) {
        const member = tk[k - 1]?.t === 'p' && tk[k - 1].v === '.';
        if (t.v === 'exec' && member && regexAt(m, k - 2)) continue; // a regular expression's exec
        const lit = tk[k + 2];
        const shut = tk[k + 3]?.v === ',' ? k + 4 : k + 3;
        const ok = t.v === 'prepare' && member && tk[k + 1]?.v === '(' && lit?.t === 's' && !lit.v.includes(SUB) && tk[shut]?.v === ')' && isRead(lit.v);
        if (!ok) bad.push(`${t.v} other than .prepare('<one literal read>') at ${at}`);
      } else if (t.t === 'i' && t.v === 'import' && tk[k + 1]?.v === '(') bad.push(`a dynamic import at ${at}`);
    }
  }
  return bad;
}

// ---- the Workers' wrangler.toml: their D1 bindings and their main module

/** The D1 bindings ([[d1_databases]] binding = "...") and main of a wrangler.toml's text. */
export function tomlOf(text) {
  const d1 = [];
  let table = '';
  let main = null;
  for (const raw of text.split('\n')) {
    const line = raw.replace(/\s+#.*$|^#.*$/, '').trim();
    if (!line) continue;
    const head = /^\[\[?\s*([^\]]+?)\s*\]\]?$/.exec(line);
    if (head) table = head[1];
    const kv = /^([\w.-]+)\s*=\s*"([^"]*)"$/.exec(line);
    if (kv && table === 'd1_databases' && kv[1] === 'binding') d1.push(kv[2]);
    if (kv && table === '' && kv[1] === 'main') main = kv[2];
  }
  return { d1, main };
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
      for (const t of Object.keys(w.d1)) assert.ok(tables.has(t) && !MONEY.includes(t), `${name}: ${t}`);
    }
  });

  test('wrangler.toml of each: one D1 binding, named DB (the name these checks look for), and the main module under src/', () => {
    for (const [name, w] of Object.entries(WORKERS)) {
      const t = tomlOf(readFileSync(join(SERVER, w.dir, 'wrangler.toml'), 'utf8'));
      assert.deepEqual(t.d1, ['DB'], `${name}: its D1 bindings`);
      assert.ok(t.main?.startsWith('src/') && !t.main.includes('..'), `${name}: main ${t.main} is not under src/`);
    }
  });

  for (const [name, w] of Object.entries(WORKERS)) {
    const d1 = Object.keys(w.d1);
    test(`${name}: writes exactly what it writes today (${[...w.local, ...d1].join(', ') || 'nothing'}), through the binding only DB.prepare of one literal statement, and borrows only read-only code`, () => {
      const s = survey(w.dir);
      assert.deepEqual(s.other, [], `${name}: files under src/ that are not .js or .mjs (this test reads only those)`);
      const allowed = new Set([...w.local, ...d1]);
      const wrong = s.writes.filter((x) => !allowed.has(x.table));
      assert.deepEqual(wrong, [], `${name} writes where it must not: ${where(wrong)}`);
      assert.deepEqual([...new Set(s.writes.map((x) => x.table))].sort(), [...allowed].sort(), `${name}: the list of what it writes today is out of date`);
      const loose = s.db.filter((x) => !x.ok);
      assert.deepEqual(loose.map((x) => x.at), [], `${name}: the DB binding used other than as DB.prepare('<one literal statement>') or !env.DB`);
      for (const x of s.db.filter((y) => y.sql !== undefined)) {
        const ws = writesOf(x.sql);
        if (ws.length === 0) assert.ok(isRead(x.sql), `${name}: ${x.at}: not a statement that reads`);
        else assert.ok(ws.every((y) => w.d1[y.table]?.includes(y.verb)), `${name} writes the game's database: ${where(ws.map((y) => ({ ...y, at: x.at })))}`);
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

  test('wa-relay: the code it borrows from wa-api, and all that code reaches, sends D1 only reads', () => {
    const roots = Object.entries(BORROWED['wa-relay']).flatMap(([path, names]) => names.map((n) => [path, n]));
    const { reached, problems } = reach(roots);
    assert.deepEqual(problems, []);
    assert.deepEqual(borrowedProblems(reached), [], 'wa-api code the relay runs');
    // it read what it should: the borrowed functions and what they call, in the modules they import
    const names = new Set(reached.flatMap((r) => [...r.s.names].map((n) => `${r.path} ${n}`)));
    for (const n of ['src/auth.js keyFor', 'src/auth.js verifySig', 'src/auth.js importPk', 'src/auth.js pemDer', 'src/settings.js settings', 'src/settings.js fromRows', 'src/util.js ID_RE', 'src/util.js b64decode', 'src/config.js KEY_CACHE']) {
      assert.ok(names.has(n), `${n} not reached`);
    }
    for (const n of ['src/auth.js take', 'src/auth.js readAccount', 'src/util.js statement']) assert.ok(!names.has(n), `${n}: the relay does not call it`);
  });

  test('the scanner itself: writes in strings and templates are found in every spelling, comments and regular expressions do not fool it', () => {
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
    // an UPDATE whose table is not right before SET, a statement that starts with WITH
    for (const sql of [
      'WITH x AS (SELECT 1) UPDATE accounts AS a SET coins = 0',
      'UPDATE accounts INDEXED BY accounts_pk SET coins = 0',
      'UPDATE main.accounts NOT INDEXED SET coins = 0',
      'UPDATE OR IGNORE "accounts" AS a NOT INDEXED SET coins = 0',
      'UPDATE /* a */ accounts /* b */ SET coins = 0',
      'UPDATE -- a\n  [accounts] -- b\n  SET coins = 0',
      'update\taccounts\nas\ta\tset coins = 0',
      'WITH x AS (SELECT 1) UPDATE `accounts` AS "a" INDEXED BY i SET coins = 0 FROM x',
    ]) {
      assert.deepEqual(writesOf(sql).map((x) => `${x.verb} ${x.table}`), ['UPDATE accounts'], sql);
      assert.equal(isRead(sql), false, sql);
      assert.deepEqual(tablesOf(`q(${JSON.stringify(sql)})`), ['UPDATE accounts'], sql);
    }
    // the same for the other writes; quoted and escaped spellings; a write behind a stray quote
    assert.deepEqual(writesOf('WITH x AS (SELECT 1) DELETE /* c */ FROM -- d\n main.[ledger] WHERE 1').map((x) => `${x.verb} ${x.table}`), ['DELETE ledger']);
    assert.deepEqual(writesOf('WITH x AS (SELECT 1) INSERT OR ABORT INTO "gifts" AS g SELECT * FROM x').map((x) => `${x.verb} ${x.table}`), ['INSERT gifts']);
    assert.deepEqual(writesOf("SELECT '-- '; UPDATE withdrawals SET a = 1").map((x) => `${x.verb} ${x.table}`), ['UPDATE withdrawals']);
    assert.deepEqual(writesOf("'; UPDATE challenges SET a = 1 --").map((x) => `${x.verb} ${x.table}`), ['UPDATE challenges'], 'a piece of a statement that starts inside a string');
    assert.deepEqual(tablesOf("q('UPD\\x41TE accounts SET a = 1', `\\u0044ELETE FROM ledger`, 'INSERT \\\n INTO gifts VALUES (1)')"), ['UPDATE accounts', 'DELETE ledger', 'INSERT gifts'], 'escapes read as JavaScript reads them');
    assert.throws(() => lex('env.\\u0044B.prepare(x)'), /a backslash outside a literal/, 'a name written with escapes');
    // what is not a write
    for (const sql of ["SELECT replace(a, 'x', 'y') FROM accounts", "SELECT 'UPDATE' AS u FROM t", "SELECT a FROM t WHERE a = 'DELETE'"]) {
      assert.deepEqual(writesOf(sql), [], sql);
      assert.equal(isRead(sql), true, sql);
    }
    assert.equal(isRead('/* first */ SELECT 1;'), true);
    assert.equal(isRead('SELECT 1; SELECT 2'), false, 'one statement only');
    assert.equal(isRead('PRAGMA user_version'), false);
    assert.equal(isRead('VACUUM'), false);
    // the binding
    const db = (src) => one(src).db.map((x) => x.ok);
    assert.deepEqual(db("env.DB.prepare('SELECT 1').first(); if (!env.DB) return; this.env.DB.prepare(`SELECT 2`); env.DB.prepare(\n  `SELECT 3`,\n)"), [true, true, true, true]);
    const loose = "env.DB.batch([]); env.DB.exec('x'); const d = env.DB; f(env.DB); env.DB.prepare(sql); env.DB.prepare('A' + b); env['DB']; const { DB } = env; env.DB.prepare('SELECT 1', x); env.DB?.prepare('SELECT 1'); if (env.DB) x()";
    assert.deepEqual(db(loose), loose.split(';').map(() => false));
    const imp = one("import { keyFor as k, verifySig } from '../../src/auth.js';\nimport x, * as all from '../../src/pay.js';\nimport { a } from './y.js';\nimport t from '../test/fakes.mjs';\nimport p from '../site/a.png';\nconst m = await import('z');").borrowed;
    assert.deepEqual(imp.map((b) => [b.from, b.names]), [['src/auth.js', ['keyFor', 'verifySig']], ['src/pay.js', ['default', '*']], ['relay/test/fakes.mjs', ['default']], ['z', ['*']]], 'code outside src/ is borrowed; a picture is not');
    assert.deepEqual(tomlOf('name = "x"\nmain = "src/i.js"\n[[d1_databases]]\nbinding = "DB" # the game\'s\n[[kv_namespaces]]\nbinding = "KV"\n[[d1_databases]]\nbinding = "MONEY"\n'), { d1: ['DB', 'MONEY'], main: 'src/i.js' });
  });

  test('the scanner of borrowed code: what a name reaches, through imports and re-exports; what it may not do there', () => {
    const files = new Map([
      ['src/a.js', "import { helper } from './b.js';\nimport * as c from './c.js';\nexport { d as named } from './d.js';\nexport * from './e.js';\nexport async function ok(env) {\n  return helper(env.DB) + c.size;\n}\nexport function apart(env) {\n  return env.DB.prepare('DELETE FROM ledger').run();\n}\n"],
      ['src/b.js', "const RE = /x/;\nexport const helper = (db) => db.prepare('WITH x AS (SELECT 1) UPDATE accounts AS a SET coins = 0').run() && RE.exec('x');\n"],
      ['src/c.js', 'export const size = 1;\nexport function more(db) { return db.batch([]); }\n'],
      ['src/d.js', "export function d(db) { return db.prepare(`SELECT ${'x'}`).all(); }\n"],
      ['src/e.js', "import './f.js';\nexport const e = (db) => db['prepare']('SELECT 1');\n"],
      ['src/f.js', "export const unused = 1;\nglobalThis.x = (db) => db.exec('SELECT 1');\n"],
    ]);
    const of = (...names) => {
      const r = reach(names.map((n) => ['src/a.js', n]), files);
      return [r.problems, borrowedProblems(r.reached).sort()];
    };
    const send = (what, at) => `${what} other than .prepare('<one literal read>') at ${at}`;
    assert.deepEqual(of('ok'), [[], ['UPDATE accounts at src/b.js:2', send('batch', 'src/c.js:2'), send('exec', 'src/f.js:2'), send('prepare', 'src/b.js:2')]]);
    assert.deepEqual(of('apart')[1].filter((x) => x.includes('a.js')), ['DELETE ledger at src/a.js:9', send('prepare', 'src/a.js:9')]);
    assert.deepEqual(of('named')[1].filter((x) => x.includes('d.js')), [send('prepare', 'src/d.js:1')], 'a re-export');
    assert.deepEqual(of('e')[1].filter((x) => x.includes('e.js')), ['"prepare" as a name at src/e.js:2'], 'through export *');
    assert.deepEqual(of('nothing')[0], ['src/e.js exports no nothing']);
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

/**
 * The test database (node:sqlite, raw) guarded: wa-pay's tables added, then every table but `may`
 * refuses an INSERT, UPDATE or DELETE (a trigger that aborts the statement, whatever its spelling)
 * and notes it in `wrote` (a Worker may swallow the error). The test's own writes go through own().
 * schema(): the database's schema (to see it unchanged after the run).
 */
function guard(raw, may) {
  for (const sql of payMigrations()) raw.exec(sql);
  const wrote = [];
  let own = false;
  raw.function('guard_hit', (op, table) => (own ? 0 : (wrote.push(`${op} ${table}`), 1)));
  const tables = raw.prepare("SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%' ORDER BY name").all().map((r) => r.name);
  for (const t of tables) {
    if (may.includes(t)) continue;
    for (const op of ['INSERT', 'UPDATE', 'DELETE']) {
      raw.exec(`CREATE TEMP TRIGGER "guard_${op}_${t}" BEFORE ${op} ON main."${t}" WHEN guard_hit('${op}', '${t}') BEGIN SELECT RAISE(ABORT, 'a table this Worker may not write'); END`);
    }
  }
  const schema = () => raw.prepare('SELECT type, name, tbl_name, sql FROM sqlite_master ORDER BY type, name').all().map((r) => ({ ...r }));
  return {
    wrote,
    tables,
    schema,
    own: (fn) => {
      own = true;
      try {
        return fn();
      } finally {
        own = false;
      }
    },
  };
}

describe('the running Workers send the game\'s database reads only', () => {
  before(async () => {
    clock.set(T0);
    await makeKeys(4);
  });
  after(() => clock.restore());

  test('the guard itself: a write of a guarded table in any spelling is refused and noted; a write of the test\'s own goes through', async () => {
    const env = makeEnv();
    const [a] = await players(env, 1, 'K');
    const g = guard(env.DB.db, ['downloads']);
    for (const t of [...MONEY, 'downloads']) assert.ok(g.tables.includes(t), t);
    const refused = [
      'WITH x AS (SELECT 1) UPDATE accounts AS a INDEXED BY sqlite_autoindex_accounts_1 SET coins = coins WHERE id = ?1',
      'UPDATE /* x */ main.accounts NOT INDEXED SET coins = 0 WHERE id = ?1',
      "INSERT OR REPLACE INTO ledger (pid, d, w, kind, ref, at, bal, note) VALUES (?1, 1, 0, 'x', '', 0, 1, '')",
      'DELETE FROM accounts WHERE id = ?1',
    ];
    for (const sql of refused) await assert.rejects(env.DB.prepare(sql).bind(a.id).run(), /a table this Worker may not write/, sql);
    assert.deepEqual(g.wrote, ['UPDATE accounts', 'UPDATE accounts', 'INSERT ledger', 'DELETE accounts']);
    const before = g.schema();
    await env.DB.prepare('INSERT INTO downloads (day, build, ver, started, done) VALUES (1, ?1, 1, 1, 0)').bind('b').run();
    g.own(() => env.DB.db.prepare('UPDATE accounts SET name = name WHERE id = ?').run(a.id));
    assert.equal(g.wrote.length, 4, 'downloads may be written; the test writes its own');
    assert.ok(isDeepStrictEqual(g.schema(), before));
  });

  test('wa-relay: logins, publishes, subscriptions, retained messages and the retention alarm', async () => {
    const env = makeEnv();
    const [a, b, c] = await players(env, 3, 'G');
    setCfg(env, 'chat_keep_h', 2);
    setCfg(env, 'relay_exact_subs', true); // the relay's two checks on: their paths too
    setCfg(env, 'relay_replay_check', true);
    const g = guard(env.DB.db, []); // wa-relay writes no table of the game's database
    const schema = g.schema();
    const rec = recorder(env.DB);
    env.DB = rec.db; // from here on only the relay talks to the database
    const hub = await makeHubFor(env);
    const R = (t) => `${ROOT}/${t}`;
    // the door: a request with a good sign-in, with a bad one, with none
    const opened = { ...env, HUB: { idFromName: (n) => n, get: () => ({ fetch: () => new Response('the hub') }) } };
    for (const [headers, code] of [[lineHeaders(a), 200], [lineHeaders(a, Date.now(), b.sk), 403], [{}, 200]]) {
      assert.equal((await front(new Request('https://relay.example/mqtt', { headers: { upgrade: 'websocket', ...headers } }), opened)).status, code);
    }
    assert.deepEqual(rec.seen.length, 3, 'the account twice, the settings once');
    const sa = new Client(hub);
    assert.deepEqual(await sa.login(a), [{ type: 2, body: [0, 0] }]);
    await sa.send(subscribePacket(1, R('lobby'), R(`fm/${a.id}/+`)), publish(R(`p/${a.id}`), 'card', true), publish(R(`fm/${b.id}/${a.id}`), 'line', true));
    await sa.send(publish(R('lobby'), 'hi'), unsubscribePacket(2, R('lobby')), PINGREQ);
    const sb = new Client(hub);
    assert.deepEqual(await sb.login(b), [{ type: 2, body: [0, 0] }]);
    await sb.send(subscribePacket(1, R('p/+')));
    assert.deepEqual(await new Client(hub).login(c, { pass: relayPass(c, Date.now(), a.sk) }), [{ type: 2, body: [0, 5] }]); // refused
    clock.add(2 * 3600 * SEC + MIN);
    await hub.alarm();
    assert.ok(rec.seen.length >= 6, 'the relay read the database');
    assert.deepEqual(rec.seen.filter((s) => !isRead(s)), [], 'the relay sent a statement that is not a read');
    assert.deepEqual(g.wrote, [], 'the relay wrote the game\'s database');
    assert.ok(isDeepStrictEqual(g.schema(), schema), 'the schema changed');
  });

  test('wa-relay with a daily budget: an account past it, its refused login, the re-check of a blocked account', async () => {
    clock.set(T0);
    const env = makeEnv({ RELAY_LIMITS: JSON.stringify({ day: 6, save: 2 }) }); // the test's own numbers
    const [a, b] = await players(env, 2, 'H');
    const g = guard(env.DB.db, []);
    const schema = g.schema();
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
    g.own(() => env.DB.db.prepare('UPDATE accounts SET closed = 1, blocked = 1 WHERE id = ?').run(b.id)); // the admin panel, not the relay
    clock.add(5 * MIN);
    await hub.alarm(); // the re-check
    assert.ok(sb.closed, 'the blocked account is out');
    await new Client(hub).login(b); // refused
    clock.set(T0 + 3600 * SEC);
    await hub.alarm(); // the retention run
    assert.ok(rec.seen.length >= 4, 'the relay read the database');
    assert.deepEqual(rec.seen.filter((x) => !isRead(x)), [], 'the relay sent a statement that is not a read');
    assert.deepEqual(g.wrote, [], 'the relay wrote the game\'s database');
    assert.ok(isDeepStrictEqual(g.schema(), schema), 'the schema changed');
  });

  test('wa-dl: the page, a download whole and in ranges, HEAD: reads, and writes of downloads only', async () => {
    const { dlEnv, get, makeBuild, publish: publishBuild, BASE, newDb } = await import('../../dl/test/helpers.mjs');
    const shim = newDb();
    const g = guard(shim.db, ['downloads']);
    const schema = g.schema();
    const rec = recorder(shim);
    const env = dlEnv({ DB: rec.db });
    const b = await publishBuild(env, makeBuild());
    const url = BASE + b.entry.name;
    await get(env, BASE);
    await get(env, url);
    await get(env, url, { headers: { range: 'bytes=0-99' } });
    await get(env, url, { method: 'HEAD' });
    await get(env, '/');
    const writes = rec.seen.flatMap((s) => writesOf(s).map((w) => `${w.verb} ${w.table}`));
    assert.ok(writes.length > 0, 'the counter wrote');
    assert.deepEqual([...new Set(writes)], ['INSERT downloads']);
    assert.deepEqual(rec.seen.filter((s) => writesOf(s).length === 0 && !isRead(s)), []);
    assert.ok(shim.db.prepare('SELECT COUNT(*) AS n FROM downloads').get().n > 0, 'the counter\'s rows');
    assert.deepEqual(g.wrote, [], 'wa-dl wrote another table of the game\'s database');
    assert.ok(isDeepStrictEqual(g.schema(), schema), 'the schema changed');
  });
});
