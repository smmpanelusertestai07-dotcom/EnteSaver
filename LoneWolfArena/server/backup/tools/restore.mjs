#!/usr/bin/env node
// The SQL that restores a run of wolf-arena-backup into a NEW database (README.txt RESTORE DRILL):
//
//   node tools/restore.mjs <run.json> <schema.json> <restore.sql> [run]
//
//   run.json     the output of the drill's `wrangler d1 execute wolf-arena-backup ... --json` (the
//                good runs up to the run and their parts)
//   schema.json  the output of `wrangler d1 execute <the new database> ... --json` for
//                SELECT type, name, tbl_name, sql FROM sqlite_master
//   restore.sql  written: the INSERTs, for `wrangler d1 execute <the new database> --file`; and next
//                to it restore.check.sql: a query a table (one a line), each returning no rows when its
//                table has its rows
//   run          the run to restore (default: the newest good run in run.json)
//
// Nothing is written when the new database's schema is not the run's, or the input does not hold
// every row of the run. It prints the copy's time (what happened after it is entered by hand: the
// drill's step 6), rows per table, and what the run itself does not hold, never a value of a row.
import { readFileSync, writeFileSync } from 'node:fs';
import { checkSql, restoreSql, schemaDiff, wranglerRows } from '../src/restore.js';

const IST = 19800000; // India's clock: UTC + 5:30

function main(argv) {
  const [runFile, schemaFile, out, runArg] = argv;
  if (!out || !out.endsWith('.sql')) {
    console.error('usage: node tools/restore.mjs <run.json> <schema.json> <restore.sql> [run]');
    return 2;
  }
  const rows = wranglerRows(JSON.parse(readFileSync(runFile, 'utf8')));
  const runs = rows.filter((r) => r && 'manifest' in r);
  const parts = rows.filter((r) => r && 'data' in r);
  const good = runs.filter((r) => r.state === 'ok' || r.state === 'partial').map((r) => Number(r.run));
  const n = runArg === undefined ? Math.max(...good) : Number(runArg);
  if (!Number.isInteger(n) || n < 1) {
    console.error('no good run in the input: check the run number in the SELECT');
    return 1;
  }
  let got;
  try {
    got = restoreSql(runs, parts, n);
  } catch (e) {
    console.error(`run ${n} cannot be restored from this input: ${e.message}`);
    return 1;
  }
  const diff = schemaDiff(got.manifest.schema, wranglerRows(JSON.parse(readFileSync(schemaFile, 'utf8'))));
  if (diff.length) {
    console.error(`the new database's schema is not run ${n}'s (apply the migrations of the run: README.txt RESTORE DRILL step 2):`);
    for (const d of diff) console.error(`  ${d}`);
    return 1;
  }
  const check = out.replace(/\.sql$/, '.check.sql');
  writeFileSync(out, `${got.statements.join('\n')}\n`);
  writeFileSync(check, `${checkSql(got.counts)}\n`);
  console.log(`run ${n}: ${got.statements.length} statements in ${out}, the count check in ${check}`);
  const started = Number(runs.find((r) => Number(r.run) === n).started);
  const time = started > 0 ? `${new Date(started + IST).toISOString().slice(0, 16).replace('T', ' ')} IST` : `started of run ${n} in backup_runs`;
  console.log(`  THE COPY'S TIME: ${time}. The payouts and payments after it are NOT in it: README.txt RESTORE DRILL step 6, before any Worker but wa-admin uses the new database`);
  for (const [t, c] of Object.entries(got.counts)) {
    const ch = got.chains[t];
    console.log(`  ${t.padEnd(16)} ${String(c).padStart(9)} rows  ${ch.length > 1 ? `runs ${ch[0]}-${ch.at(-1)}` : `run ${ch[0]}`}`);
  }
  for (const t of got.left) console.log(`  LEFT OUT: ${t} (no copy may keep it any more: README.txt WHAT IS COPIED, SKIP)`);
  for (const m of got.missing) {
    if (m.rows) console.log(`  NOT IN RUN ${n}: the newest ${m.rows} rows of ${m.table} (it was too long for one night)`);
    else console.log(`  NOT IN RUN ${n}: ${m.only ? `the finished rooms of ${m.table}` : m.table} (${m.whole ? `whole in run ${m.whole}` : 'whole in no run'})`);
  }
  return 0;
}

process.exitCode = main(process.argv.slice(2));
