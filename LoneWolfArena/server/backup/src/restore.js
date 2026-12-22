// RESTORE (README.txt RESTORE DRILL): a run of wolf-arena-backup back into SQL for a NEW database
// that has the money database's migrations up to the run's (server/migrations, then
// server/pay/migrations). Used by tools/restore.mjs and the tests; the Worker never imports it.
// The statements only INSERT (and UPDATE the row they just inserted): nothing is ever deleted, and
// on a database that already has the rows the first INSERT fails on its primary key.
//
// Run N restores to: every FULL table from run N's parts; every APPEND table from a chain of good
// runs up to N: the newest run at or before N whose copy of it is a base (from 0), then every later
// good run that copied it, each starting where the one before ended (its from = the other's to). A
// table whose rows the input does not hold whole is an error, never a quiet gap. What the run itself
// does not hold (a 'partial' run: src/snapshot.js SIZE) is in `missing`: a table it left out, or copied
// only the rooms under way of, with the newest run that has it whole; and an APPEND table's rows it had
// still to copy. A table no run may copy any more (SKIP: the first version copied the phones' reinstall
// copies) is left out of an old run on purpose, in `left`: a player had his deleted since, maybe.
//
// Statements: INSERT INTO "t" ("c1", ...) VALUES (...), (...); each at most STATEMENT_MAX bytes
// (D1: 100,000 per statement), texts in '' with ' doubled and NUL as char(0), NULL, numbers as
// SQLite wrote them into the JSON (their text: no digit lost, 2.0 stays REAL), no BEGIN or COMMIT
// (https://developers.cloudflare.com/d1/best-practices/import-export-data/). A row too long for one
// statement is inserted with its long texts empty, then UPDATEs add them in pieces.

import { SKIP } from './snapshot.js';

export const STATEMENT_MAX = 90000;
const PIECE = 20000; // code points of a long text per UPDATE: at most 4 bytes each (' doubled: 2)
const GOOD = ['ok', 'partial'];
const encoder = new TextEncoder();
const bytes = (s) => encoder.encode(s).length;
const quoted = (name) => `"${String(name).replaceAll('"', '""')}"`;
const text = (s) => `'${s.replaceAll("'", "''")}'`;

// A part's rows; every number as {num: the text SQLite wrote}.
export function rowsOf(data) {
  return JSON.parse(data, (key, v, ctx) => {
    if (typeof v !== 'number') return v;
    if (ctx && typeof ctx.source === 'string') return { num: ctx.source };
    if (Number.isInteger(v) && !Number.isSafeInteger(v)) throw new Error('a number this Node cannot read exactly: use Node 22 or newer');
    return { num: String(v) };
  });
}

// One value of a row (rowsOf) as SQL.
export function literal(v) {
  if (v === null) return 'NULL';
  if (typeof v === 'string') return v.split('\0').map(text).join(' || char(0) || ');
  if (v && typeof v.num === 'string' && /^-?\d+(\.\d+)?([eE][+-]?\d+)?$/.test(v.num)) return v.num;
  throw new Error(`not a value a backup holds: ${JSON.stringify(v).slice(0, 40)}`);
}

// The INSERTs of rows of one table, appended to out.
function insertsOf(t, cols, rows, out) {
  const head = `INSERT INTO ${quoted(t)} (${cols.map(quoted).join(', ')}) VALUES `;
  const headBytes = bytes(head) + 1;
  let tuples = [];
  let size = headBytes;
  const flush = () => {
    if (tuples.length) out.push(`${head}${tuples.join(', ')};`);
    tuples = [];
    size = headBytes;
  };
  for (const row of rows) {
    if (!Array.isArray(row) || row.length !== cols.length) throw new Error(`${t}: a row that is not ${cols.length} values`);
    const tuple = `(${row.map(literal).join(', ')})`;
    const b = bytes(tuple);
    if (headBytes + b > STATEMENT_MAX) {
      flush();
      longRow(t, cols, row, head, out);
      continue;
    }
    if (size + b + 2 > STATEMENT_MAX) flush();
    tuples.push(tuple);
    size += b + 2;
  }
  flush();
}

// A row too long for one statement: its texts over PIECE bytes go in pieces, added to the row just
// inserted (the highest rowid: a new database gets its rows in the order of the copy).
function longRow(t, cols, row, head, out) {
  const long = row.map((v) => typeof v === 'string' && bytes(literal(v)) > PIECE);
  const insert = `${head}(${row.map((v, i) => (long[i] ? "''" : literal(v))).join(', ')});`;
  if (bytes(insert) > STATEMENT_MAX) throw new Error(`${t}: a row too long for one statement even without its long texts`);
  out.push(insert);
  row.forEach((v, i) => {
    if (!long[i]) return;
    const c = quoted(cols[i]);
    const points = Array.from(v);
    for (let k = 0; k < points.length; k += PIECE) {
      out.push(`UPDATE ${quoted(t)} SET ${c} = ${c} || ${literal(points.slice(k, k + PIECE).join(''))} WHERE rowid = (SELECT max(rowid) FROM ${quoted(t)});`);
    }
  });
}

const manifestOf = (r) => (typeof r.manifest === 'string' ? JSON.parse(r.manifest) : r.manifest);
const sameCols = (a, b) => a.length === b.length && a.every((c, i) => c === b[i]);

// The SQL that restores run n from runs (rows of backup_runs: run, state, manifest) and parts (rows
// of backup_parts: run, part, tbl, kind, rows, data): {statements, counts: {table: rows},
// chains: {table: [runs]}, manifest, missing: [{table, only, whole} or {table, rows}], left: [tables]}.
export function restoreSql(runs, parts, n) {
  const good = runs
    .filter((r) => GOOD.includes(r.state))
    .map((r) => ({ run: Number(r.run), manifest: manifestOf(r) }))
    .sort((a, b) => a.run - b.run);
  const at = good.findIndex((r) => r.run === n);
  if (at < 0) throw new Error(`run ${n} is not in the input as a good run ('ok' or 'partial')`);
  const { manifest } = good[at];
  const statements = [];
  const counts = {};
  const chains = {};
  const left = [];
  for (const [t, e] of Object.entries(manifest.tables)) {
    if (SKIP.includes(t)) {
      left.push(t);
      continue;
    }
    const chain = [];
    if (e.kind === 'append') {
      for (let i = at; i >= 0 && (chain.length === 0 || chain[0].e.from !== 0); i--) {
        const x = good[i].manifest.tables[t];
        if (!x) continue; // a run that left the table out ('partial'): its mark did not move
        if (chain.length && x.to !== chain[0].e.from) {
          throw new Error(`${t}: run ${good[i].run} ends at rowid ${x.to}, run ${chain[0].run} starts after ${chain[0].e.from}: a good run is missing from the input`);
        }
        if (!sameCols(x.cols, e.cols)) throw new Error(`${t}: run ${good[i].run} has other columns than run ${n}`);
        chain.unshift({ run: good[i].run, e: x });
      }
      if (chain[0].e.from !== 0) throw new Error(`${t}: no base (a copy from its first row) at or before run ${n} in the input: select every good run up to ${n}`);
    } else {
      chain.push({ run: n, e });
    }
    counts[t] = 0;
    chains[t] = chain.map((c) => c.run);
    for (const { run, e: x } of chain) {
      const mine = parts.filter((p) => Number(p.run) === run && p.tbl === t && (p.kind ?? 'full') === e.kind).sort((a, b) => a.part - b.part);
      const held = mine.reduce((a, p) => a + Number(p.rows), 0);
      if (held !== x.rows) {
        const why = e.kind === 'full' ? ' (a run keeps its FULL parts for 8 weeks)' : '';
        throw new Error(`${t}: run ${run} has ${held} of its ${x.rows} rows in the input${why}`);
      }
      for (const p of mine) {
        const rows = rowsOf(p.data);
        if (rows.length !== Number(p.rows)) throw new Error(`${t}: part ${p.part} of run ${run} holds ${rows.length} rows, not ${p.rows}`);
        insertsOf(t, e.cols, rows, statements);
        counts[t] += rows.length;
      }
    }
  }
  // (whole: null when no run up to n has every row of it)
  const missing = (manifest.skipped_size ?? []).map((t) => ({
    table: t,
    only: Boolean(manifest.tables[t]),
    whole: good.slice(0, at).findLast((r) => r.manifest.tables[t] && !r.manifest.tables[t].only)?.run ?? null,
  }));
  for (const [t, rows] of Object.entries(manifest.behind ?? {})) missing.push({ table: t, rows });
  return { statements, counts, chains, manifest, missing, left };
}

// The count check for the restored database: one statement a table, a line each, every one giving
// no row when its table has the rows it should (wrangler prints one result a statement: every result
// empty = every table right). One statement a table, never one compound SELECT of them all: D1
// refuses a compound SELECT of more than 5 terms ("too many terms in compound SELECT", SQLITE_ERROR
// [code: 7500]; probed on 21 Dec 2026: 5 terms ran, 6 did not), and a run has more tables than that.
export function checkSql(counts) {
  return Object.entries(counts)
    .map(([t, want]) => `SELECT t, n, want FROM (SELECT ${text(t)} AS t, (SELECT count(*) FROM ${quoted(t)}) AS n, ${want} AS want) WHERE n <> want;`)
    .join('\n');
}

// What differs between a run's schema ([[type, name, sql], ...]) and the sqlite_master rows of the
// new database ({type, name, tbl_name, sql}), for the run's tables and their indexes: [] when nothing.
export function schemaDiff(schema, master) {
  const want = new Map(schema.map(([type, name, sql]) => [`${type} ${name}`, sql]));
  const tables = new Set(schema.filter(([type]) => type === 'table').map(([, name]) => name));
  const have = new Map(master.filter((r) => r.sql && tables.has(r.tbl_name ?? r.name)).map((r) => [`${r.type} ${r.name}`, r.sql]));
  const diff = [];
  for (const [k, sql] of want) if (have.get(k) !== sql) diff.push(`${k}: ${have.has(k) ? 'another CREATE sql' : 'missing'}`);
  for (const k of have.keys()) if (!want.has(k)) diff.push(`${k}: not in the run`);
  return diff;
}

// The rows of `wrangler d1 execute ... --json` output ([{results: [...]}, ...]), or rows as they are.
export function wranglerRows(json) {
  const list = Array.isArray(json) ? json : [json];
  return list.flatMap((x) => (x && Array.isArray(x.results) ? x.results : [x]));
}
