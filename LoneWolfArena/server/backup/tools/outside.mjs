#!/usr/bin/env node
// A SEALED COPY OF THE MONEY DATABASE FOR A PLACE OUTSIDE (README.txt THE COPY OUTSIDE), made by hand by
// whoever runs the servers. The weekly copies lie in the same account as the original; a sealed one may lie
// anywhere, since only the owner's private key opens it.
//
//   node tools/outside.mjs keys <folder>                     once: the owner's two keys
//   node tools/outside.mjs seal <public key file> <folder>   the newest finished weekly copy, sealed
//        --run N            another weekly copy (HOME's LAST BACKUP names the runs)
//        --live             the tables of the money database as they are now
//        --local <folder>   wrangler's databases on this computer (its --persist-to), not the account's
//   node tools/outside.mjs open <sealed file> <private key file> [folder]
//                                                            opens it and compares it with what was sealed;
//                                                            with a folder: run.json for tools/restore.mjs
//
// seal asks through the pinned wrangler (npm ci and a login first), SELECTs only: wolf-arena-backup as the
// drill's step 3 does, or with --live wolf-arena itself by the Worker's own code (src/snapshot.js), all its
// rows in one question and so in one read. What it reads stays in its memory: no row lies on the disk, nor
// in the log that wrangler writes for itself.
//
// THE FILE. Three lines of text: OUTSIDE COPY 1 (its form and the form's version), the copy's time, and the
// public half of a key pair made for this one file. Behind them the packed copy (gzip) in pieces of 65,536
// bytes, each sealed with AES-256-GCM and so 16 bytes longer. The key of the pieces is HKDF-SHA256 of what
// X25519 makes of the file's pair and the owner's: 32 bytes, the owner's public key as the salt, the three
// lines as the info. A piece's nonce is its number from 0 (11 bytes) and 1 for the last piece, 0 for every
// other one. So nothing opens that is not whole and as it was sealed: a line, a bit, a piece less, two
// pieces exchanged, an end that is missing. (No name of the game in it: one of years ago opens the same.)
// Who has it without the key sees its size and its date. Who made it, it does not say: whoever has the
// public key can seal one. So seal says its checksum, for the private notes, and open says it again.
//
// THE COMPARISON. Before it is sealed and after it was opened, the copy is put into a database in this
// program's memory the way a restore does it, and a list is made: each table's rows and their checksum, and
// all COINS. open writes nothing when its list is not the sealed one. What it prints are counts and totals,
// never a row, and never a key.
import { spawn } from 'node:child_process';
import { createCipheriv, createDecipheriv, createHash, createPrivateKey, createPublicKey, diffieHellman, generateKeyPairSync, hkdfSync } from 'node:crypto';
import { existsSync, mkdirSync, readFileSync, readdirSync, realpathSync, renameSync, rmSync, writeFileSync } from 'node:fs';
import { basename, dirname, join, resolve } from 'node:path';
import { DatabaseSync } from 'node:sqlite';
import { fileURLToPath } from 'node:url';
import { parseArgs } from 'node:util';
import { gunzipSync, gzipSync } from 'node:zlib';
import { CUPS, MADE } from '../../watch/src/checks/ledger.js';
import { restoreSql } from '../src/restore.js';
import { CORE, KEEP_DAYS, SKIP, backup, istDay, quoted } from '../src/snapshot.js';

const BACKUP = fileURLToPath(new URL('../', import.meta.url));
const WRANGLER = join(BACKUP, '..', 'node_modules', 'wrangler', 'bin', 'wrangler.js');
const PRIVATE = 'outside.private.txt';
const PUBLIC = 'outside.public.txt';
const DAY = 86400000;
const IST = 19800000;                                                    // (India's clock: UTC + 5:30)
const OLD_DAYS = 8;                                                      // (HOME is red from then on too)
const LIVE_BYTES = 40000000;                                             // (D1 answers with 50 MB at most)
const ASK_BYTES = 8000000;                                               // of rows, in one question
const ASK_SQL = 120000;                                                  // (one word of a command: 128 KiB on Linux)
const ASK_MS = 300000;

const USAGE = `node tools/outside.mjs keys <folder>
node tools/outside.mjs seal <public key file> <folder> [--live | --run N] [--local <folder>]
node tools/outside.mjs open <sealed file> <private key file> [folder]
README.txt THE COPY OUTSIDE says when, and who keeps what.`;

/** What a person can read and do something about. */
export class Stop extends Error {}
class Usage extends Error {}

const num = (n) => Number(n).toLocaleString('en-US');
const sha256 = (b) => createHash('sha256').update(b).digest('hex');
const timeOf = (ms) => `${new Date(Number(ms) + IST).toISOString().slice(0, 16).replace('T', ' ')} IST`;
const nameOf = (time) => `copy-${time.slice(0, 10)}-${time.slice(11, 13)}${time.slice(14, 16)}.sealed`;
const isOf = ({ kind, n, started }) => `${kind === 'live' ? 'the live tables' : `run ${n}`} of ${timeOf(started)}`;

// ------------------------------------------------------------ the file

const FORM = 'OUTSIDE COPY';
const VERSION = 1;
export const CHUNK = 65536;
const TAG = 16;
const GCM = 'aes-256-gcm';

// The 32 bytes of a public key, as they stand in the file.
const wordOf = (key) => key.export({ format: 'jwk' }).x;
const keyOf = (word) => createPublicKey({ key: { kty: 'OKP', crv: 'X25519', x: word }, format: 'jwk' });

// The key of a file's pieces. privateKey and publicKey: the half each side has, of two pairs.
const pieceKey = (privateKey, publicKey, owners, head) =>
  Buffer.from(hkdfSync('sha256', diffieHellman({ privateKey, publicKey }), Buffer.from(wordOf(owners), 'base64url'), head, 32));

function nonceOf(i, last) {
  const n = Buffer.alloc(12);
  n.writeBigUInt64BE(BigInt(i), 3);
  n[11] = last ? 1 : 0;
  return n;
}

/** bytes, sealed for the owner's public key; time: the copy's, as text. */
export function sealed(owners, time, bytes) {
  const own = generateKeyPairSync('x25519');
  const head = Buffer.from(`${FORM} ${VERSION}\n${time}\n${wordOf(own.publicKey)}\n`);
  const key = pieceKey(own.privateKey, owners, owners, head);
  const out = [head];
  const pieces = Math.max(1, Math.ceil(bytes.length / CHUNK));
  for (let i = 0; i < pieces; i++) {
    const c = createCipheriv(GCM, key, nonceOf(i, i === pieces - 1), { authTagLength: TAG });
    out.push(c.update(bytes.subarray(i * CHUNK, (i + 1) * CHUNK)), c.final(), c.getAuthTag());
  }
  return Buffer.concat(out);
}

/** What was sealed, {time, bytes}, with the owner's private key; a Stop when it is not whole and as it was. */
export function unsealed(privateKey, file) {
  const text = file.subarray(0, 200).toString('latin1');
  const form = new RegExp(`^${FORM} (\\d{1,4})\n`).exec(text);
  if (form && Number(form[1]) !== VERSION) throw new Stop(`this is version ${form[1]} of a sealed copy, and here is version ${VERSION}: open it with the tool that made it`);
  const lines = /^[^\n]+\n(\d{4}-\d\d-\d\d \d\d:\d\d IST)\n([\w-]{43})\n/.exec(text);
  if (!form || !lines) throw new Stop('this is no sealed copy, or its first lines are damaged');
  const head = file.subarray(0, lines[0].length);
  const body = file.subarray(lines[0].length);
  const another = 'it does not open with this key: it was sealed for another one, or it is damaged';
  let key;
  try {
    key = pieceKey(privateKey, keyOf(lines[2]), createPublicKey(privateKey), head);
  } catch {
    throw new Stop(another);
  }
  const long = CHUNK + TAG;
  const pieces = Math.ceil(body.length / long);
  const piece = (i, last) => {
    const p = body.subarray(i * long, (i + 1) * long);
    if (p.length < TAG) return null;
    const d = createDecipheriv(GCM, key, nonceOf(i, last), { authTagLength: TAG });
    d.setAuthTag(p.subarray(p.length - TAG));
    try {
      return Buffer.concat([d.update(p.subarray(0, p.length - TAG)), d.final()]);
    } catch {
      return null;
    }
  };
  const out = [];
  for (let i = 0; i < pieces; i++) {
    const last = i === pieces - 1;
    const got = piece(i, last);
    if (got) {
      out.push(got);
      continue;
    }
    if (piece(i, !last)) throw new Stop(last ? `its end is missing: ${i + 1} ${i ? 'parts are' : 'part is'} there, and more were sealed` : 'something stands behind its end');
    throw new Stop(i ? `part ${i + 1} of ${pieces} does not open: it is damaged, cut or put together wrongly` : another);
  }
  if (!out.length) throw new Stop('its end is missing: nothing stands behind its first lines');
  return { time: lines[1], bytes: Buffer.concat(out) };
}

// ------------------------------------------------------------ folders, files and keys

// A folder for what is made here: outside every repository (this one is public).
function placeOf(folder) {
  const at = resolve(folder);
  let d = at;
  while (!existsSync(d)) d = dirname(d);
  for (d = realpathSync(d); ; d = dirname(d)) {
    if (existsSync(join(d, '.git'))) throw new Stop(`${at} lies in a repository (${d}): nothing of this belongs there. Take a folder outside`);
    if (d === dirname(d)) return at;
  }
}

// A file that is there whole or not at all.
function put(file, data, mode) {
  const part = `${file}.part`;
  mkdirSync(dirname(file), { recursive: true, mode: 0o700 });
  rmSync(part, { force: true });
  try {
    writeFileSync(part, data, { mode });
    renameSync(part, file);
  } catch (e) {
    rmSync(part, { force: true });
    throw e;
  }
}

function read(file, what) {
  try {
    return readFileSync(file);
  } catch {
    throw new Stop(`${what} cannot be read: ${file}`);
  }
}

// A key file: a line with "private" or "public" and the key, and maybe other lines. (Some programs put a mark
// in front of a text, or a zero behind each letter.)
function keyFrom(file, want) {
  const text = read(file, 'the key').toString('latin1').replaceAll('\0', '');
  const [, is, word] = /(?:^|\W)(private|public) ([A-Za-z0-9+/]+=*)\s*$/m.exec(text) ?? [];
  if (is === 'private' && want === 'public') throw new Stop('this is the PRIVATE key: a copy is sealed with the public one. Put the private one away again');
  if (is === 'public' && want === 'private') throw new Stop('this is the public key: it only seals. A copy opens with the private one');
  try {
    const key = Buffer.from(word, 'base64');
    const got = want === 'private' ? createPrivateKey({ key, format: 'der', type: 'pkcs8' }) : createPublicKey({ key, format: 'der', type: 'spki' });
    if (got.asymmetricKeyType === 'x25519') return got;
  } catch {
    // (what the parser says could show a piece of the file)
  }
  throw new Stop(`${file} is no key of this tool (it makes them with: keys <folder>)`);
}

// ------------------------------------------------------------ asking

/** wrangler with these words: what it prints. Its own log is off: with --json every row would stand in it. */
function runWrangler(words) {
  if (!existsSync(WRANGLER)) throw new Stop('there is no wrangler here: npm ci in server/ first');
  return new Promise((ok, no) => {
    const p = spawn(process.execPath, [WRANGLER, ...words], {
      cwd: BACKUP, env: { ...process.env, WRANGLER_WRITE_LOGS: 'false', WRANGLER_SEND_METRICS: 'false', NO_COLOR: '1' },
      stdio: ['ignore', 'pipe', 'pipe'], timeout: ASK_MS,
    });
    const said = { out: [], err: [] };
    p.stdout.on('data', (d) => said.out.push(d));
    p.stderr.on('data', (d) => said.err.push(d));
    p.on('error', no);
    p.on('close', (code) => {
      const out = Buffer.concat(said.out).toString('utf8');
      if (code === 0) return ok(out);
      if (code === null) return no(new Stop(`wrangler did not come to an end within ${ASK_MS / 60000} minutes`));
      let why;
      try {
        const { text, notes = [] } = JSON.parse(out).error;
        why = [text, ...notes.map((n) => n.text)].join(' ');
      } catch {
        // (it stopped before it could answer in JSON)
        why = Buffer.concat(said.err).toString('utf8') || `it ended with ${code}`;
      }
      return no(new Stop(`wrangler says: ${why.replace(/\u001b\[[\d;]*m/g, '').replace(/\s+/g, ' ').trim().slice(0, 500)}`));
    });
  });
}

// Statements to a database, in one question: [{results}], one for each.
const asker = (wrangler, database, where) => async (statements) => {
  const sql = statements.join('; ');
  if (sql.length > ASK_SQL) throw new Stop(`${database} has too many rows to ask for them in one question (${num(sql.length)} characters)`);
  const text = await wrangler(['d1', 'execute', database, ...where, '--json', '--command', sql]);
  let got = null;
  try {
    got = JSON.parse(text);
  } catch {
    // (what the parser says could show a piece of a row)
  }
  if (!Array.isArray(got) || got.length !== statements.length || !got.every((r) => Array.isArray(r?.results))) throw new Stop(`wrangler did not answer what ${database} was asked`);
  return got;
};

// ------------------------------------------------------------ a copy

const RUNS = "SELECT run, day, started, state, manifest FROM backup_runs WHERE state IN ('ok', 'partial') ORDER BY run";
const SIZES = 'SELECT run, part, kind, tbl, length(CAST(data AS BLOB)) AS size FROM backup_parts ORDER BY run, part';
const PARTS = (n, a, b) =>
  `SELECT run, part, tbl, kind, lo, rows, data FROM backup_parts WHERE (run = ${n} OR (run < ${n} AND kind = 'append')) ` +
  `AND (run, part) >= (${a.run}, ${a.part}) AND (run, part) <= (${b.run}, ${b.part}) ORDER BY run, part`;

// A run with all that a restore of it needs (README.txt RESTORE DRILL step 3): {n, started, runs, parts}.
// n: its number, or undefined for the newest. most: the bytes of rows in one question.
async function copyOf(ask, n, most) {
  const [{ results: all }, { results: sizes }] = await ask([RUNS, SIZES]);
  if (!all.length) throw new Stop('there is no finished copy yet (HOME, LAST BACKUP)');
  const run = n ?? all.at(-1).run;
  if (!all.some((r) => r.run === run)) throw new Stop(`run ${run} is no finished copy: ${all.map((r) => r.run).join(', ')} are`);
  const runs = all.filter((r) => r.run <= run);
  const groups = [];
  let size = 0;
  for (const p of sizes) {
    if (!(p.run === run || (p.run < run && p.kind === 'append'))) continue;
    if (!groups.length || size + p.size > most) {
      groups.push([p, p]);
      size = 0;
    }
    groups.at(-1)[1] = p;
    size += p.size;
  }
  const parts = [];
  for (const [a, b] of groups) parts.push(...(await ask([PARTS(run, a, b)]))[0].results);
  // (no copy may keep these any more: README.txt WHAT IS COPIED, SKIP)
  return { n: run, started: runs.at(-1).started, runs, parts: parts.filter((p) => !SKIP.includes(p.tbl)) };
}

// What src/snapshot.js needs of a D1 database: run takes [{sql, values}] and gives [{results}].
function d1Of(run) {
  const statement = (sql, values) => {
    const one = async () => (await run([{ sql, values }]))[0];
    return { sql, values, bind: (...v) => statement(sql, v), all: one, run: one };
  };
  return { prepare: (sql) => statement(sql, []), batch: (list) => run(list) };
}

// A statement with its values written into it: wrangler takes no others.
const written = ({ sql, values }) =>
  sql.replace(/\?(\d+)/g, (_, i) => {
    const v = values[i - 1];
    return typeof v === 'string' ? `'${v.replaceAll("'", "''")}'` : String(v ?? 'NULL');
  });

// The live tables as the one run of a database in memory: the copy the Worker would make now, with more room.
async function liveCopy(ask, now, room, most) {
  const db = new DatabaseSync(':memory:');
  for (const f of readdirSync(join(BACKUP, 'migrations')).sort()) db.exec(readFileSync(join(BACKUP, 'migrations', f), 'utf8'));
  const here = async (list) => list.map(({ sql, values }) => ({ results: db.prepare(sql).all(...values) }));
  const got = await backup({ DB: d1Of((list) => ask(list.map(written))), BACKUP: d1Of(here) }, now, room);
  if (got.state === 'failed') throw new Stop(`the live tables could not be read: ${got.error}`);
  return copyOf((statements) => here(statements.map((sql) => ({ sql, values: [] }))), got.run, most);
}

// A copy put into a database in memory as a restore does it: what it lacks, and the list of what is in it.
function listed({ n, runs, parts }) {
  const db = new DatabaseSync(':memory:');
  const got = restoreSql(runs, parts, n);
  for (const kind of ['table', 'index']) {
    for (const [type, name, sql] of got.manifest.schema) {
      if (type !== kind) continue;
      // (nothing else of a file is ever run: whoever has the public key can make one)
      const one = db.prepare(sql);
      if (!/^CREATE (TABLE|(UNIQUE )?INDEX) /i.test(sql) || one.sourceSQL !== sql) throw new Error(`${name}: this is not what makes a ${kind}`);
      one.run();
    }
  }
  db.exec('BEGIN');
  for (const s of got.statements) db.exec(s);
  db.exec('COMMIT');
  const tables = {};
  for (const t of Object.keys(got.counts)) {
    const cols = db.prepare(`PRAGMA table_info(${quoted(t)})`).all().map((c) => quoted(c.name));
    const rows = db.prepare(`SELECT json_array(${cols.join(', ')}) AS j FROM ${quoted(t)} ORDER BY rowid`).all().map((r) => r.j);
    tables[t] = { rows: rows.length, sha256: sha256(rows.join('\n')) };
  }
  // all coins together, by the rule of ../../watch/src/checks/ledger.js (the finished rooms hold none; cups: what
  // the cups hold or the game kept of them, in a copy of a database that has cups)
  const cups = got.manifest.schema.some(([type, name]) => type === 'table' && name === 'cup_book');
  const whole = ['accounts', 'entries', 'ledger', ...(cups ? ['cup_book'] : [])].every((t) => t in tables && !got.missing.some((m) => m.table === t && !m.only));
  const coins = !whole ? null : {
    ...db.prepare('SELECT COALESCE(SUM(coins), 0) AS players, COALESCE(SUM(win_coins), 0) AS won FROM accounts').get(),
    ...db.prepare("SELECT COALESCE(SUM(amt * held), 0) AS rooms FROM entries WHERE st IN ('paid', 'in')").get(),
    ...db.prepare(`SELECT COALESCE(SUM(d), 0) AS book FROM ledger WHERE kind IN (${MADE.map((k) => `'${k}'`).join(', ')})`).get(),
    ...(cups ? { cups: db.prepare(CUPS).get().coins } : {}),
  };
  return { missing: got.missing, manifest: got.manifest, list: { tables, coins } };
}
function restored(copy) {
  try {
    return listed(copy);
  } catch (e) {
    // (what the parser says could show a piece of a row)
    throw new Stop(`${isOf(copy)} cannot be restored: ${e instanceof SyntaxError ? 'a part of it is damaged' : e.message}`);
  }
}

// What differs between the list of an opened copy and the sealed one: '' when nothing does.
function differs(list, was) {
  for (const t of new Set([...Object.keys(list.tables), ...Object.keys(was.tables)])) {
    const [a, b] = [list.tables[t], was.tables[t]];
    if (!a || !b) return `${t}: it stands only in the ${a ? 'copy' : 'list'}`;
    if (a.rows !== b.rows) return `${t}: ${num(a.rows)} rows, and ${num(b.rows)} were sealed`;
    if (a.sha256 !== b.sha256) return `${t}: its rows are not the ones that were sealed`;
  }
  return JSON.stringify(list.coins) === JSON.stringify(was.coins) ? '' : 'all COINS together are not the sum that was sealed';
}

// What is in a copy, a line each; end: what stands behind each count.
function tell(say, copy, { missing, list }, end = '') {
  say(`  ${copy.kind === 'live' ? '' : 'the weekly copy, '}${isOf(copy)}: what came after it is not in it`);
  for (const [t, { rows }] of Object.entries(list.tables)) say(`  ${t.padEnd(16)} ${num(rows).padStart(9)} rows${end}`);
  if (list.coins) {
    const { players, won, rooms, book, cups = 0 } = list.coins;
    const over = players + rooms + cups - book;
    say(`  ${'COINS'.padEnd(16)} the players hold ${num(players)} (${num(won)} of them DIAMONDS), rooms under way ${num(rooms)}, ${'cups' in list.coins ? `cups ${num(cups)}, ` : ''}the book says ${num(book)}: it ${over ? 'does NOT fit' : 'fits'}${end}`);
    if (over) say(`  ${''.padEnd(16)} (${num(Math.abs(over))} ${over > 0 ? 'more' : 'fewer'} than the book: the copy is what the database was, so look there)`);
  }
  for (const m of missing) {
    if (m.rows) say(`  NOT IN IT: the newest ${num(m.rows)} rows of ${m.table} (it was too long for one night)`);
    else say(`  NOT IN IT: ${m.only ? `the finished rooms of ${m.table}` : m.table} (whole in ${m.whole ? `run ${m.whole}` : 'no run'})`);
  }
}

// ------------------------------------------------------------ the three things it does

const DO = {
  keys: {
    not: 'NOT MADE',
    words: [1, 1],
    async run({ words: [folder] }, { say }) {
      const at = placeOf(folder);
      const [secret, open] = [join(at, PRIVATE), join(at, PUBLIC)];
      for (const f of [secret, open]) if (existsSync(f)) throw new Stop(`${f} is there already: it is left as it is, and no other is made here`);
      const pair = generateKeyPairSync('x25519');
      mkdirSync(at, { recursive: true, mode: 0o700 });
      const told = 'of the copies outside (server/backup/README.txt THE COPY OUTSIDE)';
      writeFileSync(secret, `# THE PRIVATE KEY ${told}. It alone opens them.\n# The owner keeps it, twice; it is never in a repository, a mail or a chat.\nprivate ${pair.privateKey.export({ format: 'der', type: 'pkcs8' }).toString('base64')}\n`, { mode: 0o600, flag: 'wx' });
      writeFileSync(open, `# The public key ${told}. It only seals.\npublic ${pair.publicKey.export({ format: 'der', type: 'spki' }).toString('base64')}\n`, { flag: 'wx' });
      say(`WRITTEN     ${secret}: the PRIVATE key. The owner keeps it, in two places; without it no copy ever opens`);
      say(`WRITTEN     ${open}: the public key, for whoever makes the copies`);
      say('NEXT        seal a copy, open it with the private key, and only then take that key away from this computer');
    },
  },

  seal: {
    not: 'NOT SEALED',
    words: [2, 2],
    options: ['live', 'run', 'local'],
    async run({ words: [key, folder], live, run, local }, { say, wrangler, now, most, room }) {
      const owners = keyFrom(key, 'public');
      const at = placeOf(folder);
      const ask = (database) => asker(wrangler, database, local ? ['--local', '--persist-to', resolve(local)] : ['--remote']);
      const copy = live
        ? { kind: 'live', ...await liveCopy(ask('wolf-arena'), now, room, most) }
        : { kind: 'weekly', ...await copyOf(ask('wolf-arena-backup'), run === undefined ? undefined : Number(run), most) };
      const got = restored(copy);
      const has = got.missing.filter((m) => CORE.includes(m.table)).map((m) => (m.rows ? `only the older rows of ${m.table}` : `no ${m.table}`)).join(', ');
      if (has && live) throw new Stop(`${isOf(copy)} are more than this tool has room for (${num(room)} bytes): the copy would have ${has}`);
      if (has && run === undefined) throw new Stop(`${isOf(copy)} has ${has} (README.txt SIZE): it does not bring everything back. --live takes the tables as they are now, --run ${copy.n} this one all the same`);
      const time = timeOf(copy.started);
      const file = join(at, nameOf(time));
      if (existsSync(file)) throw new Stop(`${file} is there already: no newer copy was made since (HOME, LAST BACKUP); --live takes the tables as they are now`);
      const bytes = sealed(owners, time, gzipSync(JSON.stringify({ ...copy, list: got.list })));
      put(file, bytes, 0o644);
      say(`SEALED      ${file}: ${num(bytes.length)} bytes`);
      tell(say, copy, got);
      say(`CHECKSUM    ${sha256(bytes)}  into the private notes, beside the date`);
      const age = run === undefined ? istDay(now) - istDay(copy.started) : 0;
      if (age > OLD_DAYS) say(`NOTE        this copy is ${age} days old: HOME, LAST BACKUP says why there is no newer one; --live takes the tables as they are now`);
      for (const f of readdirSync(at).sort()) {
        const day = /^copy-(\d{4}-\d\d-\d\d)-\d{4}\.sealed$/.exec(f)?.[1];
        if (day && istDay(now) - Date.parse(day) / DAY >= KEEP_DAYS) say(`DELETE      ${f} is ${KEEP_DAYS / 7} weeks old or older: here, and wherever else it lies`);
      }
    },
  },

  open: {
    not: 'NOT OPENED',
    words: [2, 3],
    async run({ words: [file, key, folder] }, { say }) {
      const owner = keyFrom(key, 'private');
      const out = folder === undefined ? null : join(placeOf(folder), 'run.json');
      if (out && existsSync(out)) throw new Stop(`${out} is there already: it is left as it is`);
      const bytes = read(file, 'the copy');
      let copy;
      let got;
      try {
        copy = JSON.parse(gunzipSync(unsealed(owner, bytes).bytes).toString('utf8'));
        got = restored(copy);
        const other = differs(got.list, copy.list);
        if (other) throw new Stop(other);
      } catch (e) {
        throw e instanceof Stop ? new Stop(`${basename(file)}: ${e.message}`) : new Stop(`${basename(file)}: what was sealed in it does not read`);
      }
      say(`OPENED      ${file}: ${num(bytes.length)} bytes`);
      tell(say, copy, got, ', as sealed');
      say(`CHECKSUM    ${sha256(bytes)}  is it the one in the private notes?`);
      if (!out) return;
      put(out, `${JSON.stringify([{ results: copy.runs, success: true }, { results: copy.parts, success: true }])}\n`, 0o600);
      say(`WRITTEN     ${out}: every player's rows in plain text. Delete it, and restore.sql, once the new database stands`);
      const { migrations: ours = [], migrations_pay: pays = [] } = got.manifest;
      say(`NEXT        README.txt RESTORE DRILL. Its step 2: server/migrations up to ${ours.at(-1)}, server/pay/migrations up to ${pays.at(-1)}`);
      say(`            Its step 3, where this is the run: node tools/restore.mjs ${out} schema.json restore.sql ${copy.n}`);
    },
  },
};

// What was typed: {what, words, live, run, local}.
function wordsOf([what, ...args]) {
  if (!Object.hasOwn(DO, what ?? '')) throw new Usage();
  const { words: [least, most], options = [] } = DO[what];
  let got;
  try {
    got = parseArgs({ args, allowPositionals: true, options: Object.fromEntries(options.map((o) => [o, { type: o === 'live' ? 'boolean' : 'string' }])) });
  } catch {
    throw new Usage();
  }
  const { values, positionals: words } = got;
  if (words.length < least || words.length > most) throw new Usage();
  if (values.run !== undefined && (values.live || !/^[1-9]\d{0,8}$/.test(values.run))) throw new Usage();
  return { what, words, ...values };
}

/** The tool: its exit code. wrangler stands for the program of that name (words in, what it prints out). */
export async function main(argv, { say = console.log, cry = console.error, wrangler = runWrangler, now = Date.now(), most = ASK_BYTES, room = LIVE_BYTES } = {}) {
  let o;
  try {
    o = wordsOf(argv);
    await DO[o.what].run(o, { say, wrangler, now, most, room });
    return 0;
  } catch (e) {
    if (e instanceof Usage) {
      cry(USAGE);
      return 2;
    }
    // (what the system refuses, on a full disk for one, is told in the same way)
    if (!(e instanceof Stop) && !e.syscall) throw e;
    cry(`${DO[o.what].not}  ${e.message}`);
    return 1;
  }
}

if (process.argv[1] && realpathSync(process.argv[1]) === fileURLToPath(import.meta.url)) process.exitCode = await main(process.argv.slice(2));
