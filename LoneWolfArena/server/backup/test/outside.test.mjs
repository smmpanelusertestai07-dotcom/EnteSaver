// THE COPY OUTSIDE (tools/outside.mjs, README.txt THE COPY OUTSIDE), from the owner's keys to a restored
// database, on the tests' own databases: byte for byte what the money database held; a file that is not
// whole, not as it was sealed or sealed for another key does not open; nothing is asked but SELECTs, and
// no row lies on the disk before somebody opens a copy. A stand-in answers in wrangler's place; one test
// asks the pinned wrangler itself, on its databases of this computer.
import assert from 'node:assert/strict';
import { execFileSync, spawnSync } from 'node:child_process';
import { createDecipheriv, createHash, createPrivateKey, createPublicKey, diffieHellman, generateKeyPairSync, hkdfSync, randomBytes } from 'node:crypto';
import { existsSync, mkdirSync, mkdtempSync, readFileSync, readdirSync, rmSync, statSync, symlinkSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { describe, test } from 'node:test';
import { gunzipSync, gzipSync } from 'node:zlib';
import { literal, rowsOf as valuesOf } from '../src/restore.js';
import { CORE, KEEP_DAYS, backup } from '../src/snapshot.js';
import { CHUNK, Stop, main, sealed, unsealed } from '../tools/outside.mjs';
import {
  BACKUP_MIGRATIONS, MONEY_MIGRATIONS, PAY_MIGRATIONS, README, READ_ONLY, backupEnv, cronAt, drillInput, insertRow, masterOf, newDb, plain, rowOf, rowsOf, seed,
  snapshot, sunday, textOf, threeRuns,
} from './helpers.mjs';

const SERVER = new URL('../../', import.meta.url);
const pathOf = (f) => fileURLToPath(new URL(f, SERVER));
const TOOL = pathOf('backup/tools/outside.mjs');
const RESTORE = pathOf('backup/tools/restore.mjs');
const WRANGLER = pathOf('node_modules/wrangler/bin/wrangler.js');
const HOUR = 3600000;
const NOW = sunday(2) + 8 * HOUR;                                        // 3 Jan 2027, 10:53 IST
const THIRD = 'copy-2027-01-03-0253.sealed';                             // (threeRuns' last copy)
const sha256 = (b) => createHash('sha256').update(b).digest('hex');
const filesIn = (dir) => (existsSync(dir) ? readdirSync(dir).sort() : []);
const modeOf = (f) => statSync(f).mode & 0o777;

async function inFolder(f) {
  const dir = mkdtempSync(join(tmpdir(), 'wa-outside-'));
  try {
    return await f(dir);
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
}

// The tool as a person calls it: {code, said}. Who does not hand in a stand-in must not ask at all.
async function run(argv, o = {}) {
  const said = [];
  const say = (s) => said.push(String(s));
  const code = await main(argv, { say, cry: say, now: NOW, wrangler: () => assert.fail('nothing is asked here'), ...o });
  return { code, said: said.join('\n') };
}

// The stand-in: it runs the SQL of `d1 execute <database> --remote --json --command <SQL>` on the tests'
// databases, one question in one transaction as D1 does, and gives the text that wrangler prints. Only
// reading passes. asked: what it was asked.
function standIn(databases) {
  const asked = [];
  const wrangler = async (args) => {
    const [d1, execute, database, ...rest] = args;
    assert.deepEqual([d1, execute, ...rest.slice(0, -1)], ['d1', 'execute', '--remote', '--json', '--command']);
    const statements = rest.at(-1).split('; ');
    for (const s of statements) assert.match(s, READ_ONLY);
    asked.push({ database, statements });
    const { db } = databases[database];
    db.exec('BEGIN');
    const out = statements.map((sql) => ({ results: plain(db.prepare(sql).all()), success: true, meta: { duration: 0.5 } }));
    db.exec('COMMIT');
    return `${JSON.stringify(out, null, 2)}\n`;
  };
  return { wrangler, asked };
}

async function keysIn(dir, name = 'keys') {
  const at = join(dir, name);
  assert.equal((await run(['keys', at])).code, 0);
  return { at, secret: join(at, 'outside.private.txt'), open: join(at, 'outside.public.txt') };
}

// The drill's step 3 and 4 with a run.json that came out of a sealed copy: the restored database.
function restoredFrom(dir, runFile) {
  const db = newDb();
  writeFileSync(join(dir, 'schema.json'), JSON.stringify([{ results: masterOf(db) }]));
  execFileSync(process.execPath, [RESTORE, runFile, join(dir, 'schema.json'), join(dir, 'restore.sql')], { stdio: 'pipe' });
  db.exec(readFileSync(join(dir, 'restore.sql'), 'utf8'));
  return db;
}

// A sealed copy of the three runs' last one, in dir: what the tests below change or open.
async function sealedThird(dir) {
  const { env, at } = await threeRuns();
  const keys = await keysIn(dir);
  const { wrangler, asked } = standIn({ 'wolf-arena-backup': env.BACKUP });
  const out = join(dir, 'copies');
  const did = await run(['seal', keys.open, out], { wrangler });
  assert.equal(did.code, 0, did.said);
  return { env, at, keys, wrangler, asked, out, did, file: join(out, THIRD) };
}

describe('the owner\'s keys', () => {
  test('are made once: the private one is his alone to read and is never shown; what is there is never changed', () => inFolder(async (dir) => {
    const at = join(dir, 'keys');
    const made = await run(['keys', at]);
    assert.equal(made.code, 0, made.said);
    assert.deepEqual(filesIn(at), ['outside.private.txt', 'outside.public.txt']);
    const secret = readFileSync(join(at, 'outside.private.txt'), 'utf8');
    const open = readFileSync(join(at, 'outside.public.txt'), 'utf8');
    const key = /^private (\S{60,})$/m.exec(secret)[1];
    assert.match(open, /^public \S{50,}$/m);
    assert.ok(!made.said.includes(key) && !open.includes(key), 'the private key stands in its own file alone');
    assert.deepEqual([modeOf(at), modeOf(join(at, 'outside.private.txt'))], [0o700, 0o600]);
    const again = await run(['keys', at]);
    assert.equal(again.code, 1);
    assert.match(again.said, /outside\.private\.txt is there already/);
    // one of the two is enough to leave all as it is
    rmSync(join(at, 'outside.private.txt'));
    assert.equal((await run(['keys', at])).code, 1);
    assert.deepEqual(filesIn(at), ['outside.public.txt']);
    assert.equal(readFileSync(join(at, 'outside.public.txt'), 'utf8'), open);
  }));

  test('nothing of it goes into a repository: no key, no sealed copy, no opened one', () => inFolder(async (dir) => {
    const { keys, wrangler, file } = await sealedThird(dir);
    const repo = join(dir, 'repo');
    mkdirSync(join(repo, '.git'), { recursive: true });
    for (const folder of [repo, join(repo, 'deep', 'er')]) {
      for (const argv of [['keys', folder], ['seal', keys.open, folder], ['open', file, keys.secret, folder]]) {
        const got = await run(argv, { wrangler });
        assert.equal(got.code, 1, argv[0]);
        assert.match(got.said, /lies in a repository/);
      }
    }
    assert.deepEqual(filesIn(repo), ['.git']);
  }));

  test('each has its one use: the private key does not seal, the public one does not open, and both are said by name', () => inFolder(async (dir) => {
    const { keys, wrangler, file, out } = await sealedThird(dir);
    const other = join(dir, 'other');
    const seals = await run(['seal', keys.secret, other], { wrangler });
    assert.deepEqual([seals.code, filesIn(other)], [1, []]);
    assert.match(seals.said, /this is the PRIVATE key/);
    const opens = await run(['open', file, keys.open, other]);
    assert.deepEqual([opens.code, filesIn(other)], [1, []]);
    assert.match(opens.said, /this is the public key: it only seals/);
    // a file that is no key at all: refused without a word of what stands in it
    writeFileSync(join(dir, 'note.txt'), 'private milk and bread\n');
    const none = await run(['open', file, join(dir, 'note.txt'), other]);
    assert.equal(none.code, 1);
    assert.ok(!none.said.includes('milk'));
    assert.deepEqual(filesIn(out), [THIRD]);
  }));

  test('open with the one line that a password manager keeps, whatever program pasted it into a file', () => inFolder(async (dir) => {
    const { keys, file } = await sealedThird(dir);
    const line = /^private \S+$/m.exec(readFileSync(keys.secret, 'utf8'))[0];
    const pasted = join(dir, 'pasted.txt');
    for (const bytes of [Buffer.from(line), Buffer.from(`  ${line}  \r\n`), Buffer.from(`\ufeff${line}\r\n`), Buffer.from(`\ufeff${line}\r\n`, 'utf16le')]) {
      writeFileSync(pasted, bytes);
      const got = await run(['open', file, pasted]);
      assert.equal(got.code, 0, got.said);
    }
  }));
});

describe('a weekly copy', () => {
  test('sealed, opened and restored: every table byte for byte as it was, and the file itself shows its size and its date', () => inFolder(async (dir) => {
    const { env, at, keys, asked, out, did, file } = await sealedThird(dir);
    assert.deepEqual(filesIn(out), [THIRD]);
    // what was asked: the copies' own database, and only to read
    assert.deepEqual([...new Set(asked.map((a) => a.database))], ['wolf-arena-backup']);
    // what is said: rows and totals, never a row
    assert.match(did.said, /run 3 of 2027-01-03 02:53 IST/);
    assert.match(did.said, /^ {2}accounts +41 rows$/m);
    assert.match(did.said, /^ {2}ledger +640 rows$/m);
    assert.doesNotMatch(did.said, /quoted|plain|emoji|NOT IN IT/);
    const bytes = readFileSync(file);
    assert.ok(did.said.includes(sha256(bytes)), 'its checksum, for the notes');

    // without the key: three lines of text, then nothing that has a pattern
    const lines = bytes.toString('latin1').split('\n', 3);
    assert.deepEqual(lines.slice(0, 2), ['OUTSIDE COPY 1', '2027-01-03 02:53 IST']);
    assert.match(lines[2], /^[\w-]{43}$/);
    const rest = bytes.subarray(lines.join('\n').length + 1);
    assert.ok(gzipSync(rest).length >= rest.length, 'the rest is noise');
    const pub = /^public (\S+)$/m.exec(readFileSync(keys.open, 'utf8'))[1];
    for (const word of ['accounts', 'ledger', 'CREATE TABLE', 'emoji', pub, pub.slice(-40, -8)]) assert.ok(!bytes.includes(word), word);

    // with it: the run as the drill's own SELECT gives it, and the drill makes the same tables of it
    const back = join(dir, 'back');
    const opened = await run(['open', file, keys.secret, back]);
    assert.equal(opened.code, 0, opened.said);
    assert.deepEqual(filesIn(back), ['run.json']);
    assert.deepEqual([modeOf(back), modeOf(join(back, 'run.json'))], [0o700, 0o600]);
    const { runs, parts } = drillInput(env, 3);
    const [gotRuns, gotParts] = JSON.parse(readFileSync(join(back, 'run.json'), 'utf8')).map((r) => r.results);
    assert.deepEqual(gotRuns.map(({ run: n, started, state, manifest }) => ({ run: n, started, state, manifest })), runs);
    assert.deepEqual(gotParts, parts);
    const db = restoredFrom(dir, join(back, 'run.json'));
    assert.ok(Object.keys(at[3]).length > 15);
    for (const [t, rows] of Object.entries(at[3])) assert.deepEqual(textOf(db, t), rows, t);
    // it says what it compared, and how to go on
    assert.match(opened.said, /^ {2}accounts +41 rows, as sealed$/m);
    assert.ok(opened.said.includes(sha256(bytes)));
    assert.match(opened.said, /node tools\/restore\.mjs \S+run\.json schema\.json restore\.sql 3$/m);
    assert.ok(opened.said.includes(`server/migrations up to ${MONEY_MIGRATIONS.at(-1)}, server/pay/migrations up to ${PAY_MIGRATIONS.at(-1)}`), opened.said);
    assert.doesNotMatch(opened.said, /quoted|plain \w+ \w+ \d|emoji/);
  }));

  test('every copy has a key of its own: the same run sealed twice is two different files, and both open', () => inFolder(async (dir) => {
    const { keys, wrangler, file } = await sealedThird(dir);
    const two = join(dir, 'two');
    assert.equal((await run(['seal', keys.open, two], { wrangler })).code, 0);
    const [a, b] = [readFileSync(file), readFileSync(join(two, THIRD))];
    assert.notEqual(a.toString('latin1').split('\n')[2], b.toString('latin1').split('\n')[2]);
    const start = a.indexOf('\n', 40) + 1;
    assert.notDeepEqual(a.subarray(start, start + 64), b.subarray(start, start + 64));
    for (const f of [file, join(two, THIRD)]) assert.equal((await run(['open', f, keys.secret])).code, 0);
    // (without a folder it only looks)
    assert.deepEqual(filesIn(dir), ['copies', 'keys', 'two']);
  }));

  test('a big one is asked for in several questions, and is the same copy', () => inFolder(async (dir) => {
    const { env, keys, asked } = await sealedThird(dir);
    const few = asked.length;
    const w = standIn({ 'wolf-arena-backup': env.BACKUP });
    const out = join(dir, 'pieces');
    const did = await run(['seal', keys.open, out], { wrangler: w.wrangler, most: 40000 });
    assert.equal(did.code, 0, did.said);
    assert.ok(w.asked.length > few + 2, `${w.asked.length} questions`);
    assert.equal((await run(['open', join(out, THIRD), keys.secret, join(dir, 'back')])).code, 0);
    const [, parts] = JSON.parse(readFileSync(join(dir, 'back', 'run.json'), 'utf8')).map((r) => r.results);
    assert.deepEqual(parts, drillInput(env, 3).parts);
  }));

  test('an earlier one is taken by its number; the one that is there already is left as it is', () => inFolder(async (dir) => {
    const { env, at, keys, wrangler, out, file } = await sealedThird(dir);
    const was = readFileSync(file);
    const again = await run(['seal', keys.open, out], { wrangler });
    assert.equal(again.code, 1);
    assert.match(again.said, /copy-2027-01-03-0253\.sealed is there already: no newer copy was made since/);
    assert.deepEqual(readFileSync(file), was);
    // (a run of the first version: with rows that no copy may keep any more)
    env.BACKUP.db.exec("INSERT INTO backup_parts (run, part, tbl, kind, lo, rows, data) VALUES (2, 99, 'restores', 'full', 1, 1, '[[1]]')");
    assert.equal((await run(['seal', keys.open, out, '--run', '2'], { wrangler })).code, 0);
    assert.deepEqual(filesIn(out), ['copy-2026-12-27-0253.sealed', THIRD]);
    assert.equal((await run(['open', join(out, 'copy-2026-12-27-0253.sealed'), keys.secret, join(dir, 'back')])).code, 0);
    const db = restoredFrom(dir, join(dir, 'back', 'run.json'));
    for (const [t, rows] of Object.entries(at[2])) assert.deepEqual(textOf(db, t), rows, t);
    assert.doesNotMatch(readFileSync(join(dir, 'back', 'run.json'), 'utf8'), /"tbl":"restores"/);
    // opened into a folder that has a run.json: it is not written over
    const kept = readFileSync(join(dir, 'back', 'run.json'));
    const twice = await run(['open', file, keys.secret, join(dir, 'back')]);
    assert.equal(twice.code, 1);
    assert.match(twice.said, /run\.json is there already/);
    assert.deepEqual(readFileSync(join(dir, 'back', 'run.json')), kept);
    const none = await run(['seal', keys.open, out, '--run', '9'], { wrangler });
    assert.equal(none.code, 1);
    assert.match(none.said, /run 9 is no finished copy: 1, 2, 3 are/);
  }));

  test('one that could not be restored is not sealed: rows missing, no finished copy, a copy without the accounts', () => inFolder(async (dir) => {
    const { env } = await threeRuns();
    const keys = await keysIn(dir);
    const { wrangler } = standIn({ 'wolf-arena-backup': env.BACKUP });
    const out = join(dir, 'copies');
    const refused = async (argv, words, o = {}) => {
      const got = await run(['seal', keys.open, out, ...argv], { wrangler, ...o });
      assert.equal(got.code, 1, got.said);
      assert.match(got.said, words);
      assert.deepEqual(filesIn(out), []);
    };
    // the fourth Sunday: more than one run may hold
    seed(env.DB, 1000, 300, ['accounts']);
    seed(env.DB, 1000, 1500, ['ledger']);
    const cut = await backup(env, sunday(3), 100000);
    assert.equal(cut.state, 'partial');
    assert.ok(cut.skipped_size.includes('accounts'));
    await refused([], /^NOT SEALED {2}run 4 of [^\n]* has no accounts, only the older rows of ledger \(README\.txt SIZE\)[^\n]*--live[^\n]*--run 4[^\n]*$/);
    // who wants it all the same names it, and reads what is not in it
    const said = await run(['seal', keys.open, out, '--run', '4'], { wrangler });
    assert.equal(said.code, 0, said.said);
    assert.match(said.said, /^ {2}NOT IN IT: accounts \(whole in run 3\)$/m);
    assert.match(said.said, /^ {2}NOT IN IT: the newest [\d,]+ rows of ledger /m);
    assert.doesNotMatch(said.said, /COINS {2}/, 'no total of a part');
    rmSync(out, { recursive: true });
    // a part that does not read: refused, and not a word of its rows is repeated
    const part = env.BACKUP.db.prepare("SELECT part, data FROM backup_parts WHERE run = 3 AND tbl = 'accounts'").get();
    const write = (data) => env.BACKUP.db.prepare('UPDATE backup_parts SET data = ? WHERE run = 3 AND part = ?').run(data, part.part);
    for (const data of [part.data.replaceAll('"', ''), part.data.slice(0, 500)]) {
      write(data);
      await refused(['--run', '3'], /^NOT SEALED {2}run 3 [^\n]*cannot be restored: (?![^\n]*(plain|account))[^\n]+$/);
    }
    write(part.data);
    env.BACKUP.db.exec("DELETE FROM backup_parts WHERE run = 2 AND tbl = 'ledger'");
    await refused(['--run', '3'], /run 3 of 2027-01-03 02:53 IST cannot be restored: ledger: run 2 has 0 of its 10 rows/);
    env.BACKUP.db.exec("UPDATE backup_runs SET state = 'failed'");
    await refused([], /there is no finished copy yet/);
    // an answer that is none: refused, and not a word of it is repeated
    for (const answer of ['[{"results": [{"name": "somebody"', '[{"results": [{"name": somebody', '[{"results": []}]', '{}', 'null', '']) {
      await refused([], /^NOT SEALED {2}wrangler did not answer (?![^\n]*some)[^\n]*$/, { wrangler: async () => answer });
    }
  }));

  test('the finished rooms may be missing, and it is said; so is a copy that is old, and one that has to go', () => inFolder(async (dir) => {
    const env = backupEnv();
    const keys = await keysIn(dir);
    seed(env.DB, 0, 10);
    for (let i = 10; i < 300; i++) insertRow(env.DB, 'challenges', { ...rowOf(env.DB, 'challenges', i), state: 'done' });
    assert.equal((await backup(env, sunday(0), 45000)).state, 'partial');
    const { wrangler } = standIn({ 'wolf-arena-backup': env.BACKUP });
    const out = join(dir, 'copies');
    mkdirSync(out);
    // (8 weeks before 3 Jan 2027 was 8 Nov 2026; the Worker lets its own copies go on the same day)
    for (const d of ['2026-10-25', '2026-11-08', '2026-11-15']) writeFileSync(join(out, `copy-${d}-0253.sealed`), 'old');
    const did = await run(['seal', keys.open, out], { wrangler });
    assert.equal(did.code, 0, did.said);
    assert.match(did.said, /^ {2}NOT IN IT: the finished rooms of challenges \(whole in no run\)$/m);
    assert.match(did.said, /this copy is 14 days old/);
    assert.deepEqual([...did.said.matchAll(/^DELETE +(\S+) is 8 weeks old or older/gm)].map((m) => m[1]), ['copy-2026-10-25-0253.sealed', 'copy-2026-11-08-0253.sealed']);
    assert.equal(filesIn(out).length, 4, 'it deletes nothing by itself');
    assert.equal(KEEP_DAYS, 56);
    // the opened one says the same of what it lacks
    assert.match((await run(['open', join(out, 'copy-2026-12-20-0253.sealed'), keys.secret])).said, /^ {2}NOT IN IT: the finished rooms of challenges/m);
  }));
});

describe('a file', () => {
  const { publicKey, privateKey } = generateKeyPairSync('x25519');
  const TIME = '2027-01-03 02:53 IST';
  const bytes = randomBytes(4 * CHUNK + 1000);
  const file = sealed(publicKey, TIME, bytes);
  const head = file.length - bytes.length - 5 * 16;
  const piece = (k) => file.subarray(head + k * (CHUNK + 16), head + (k + 1) * (CHUNK + 16));
  const of = (...pieces) => Buffer.concat([file.subarray(0, head), ...pieces]);
  const refused = (changed, words = /./, key = privateKey) => assert.throws(() => unsealed(key, changed), (e) => e instanceof Stop && words.test(e.message));

  test('of any length comes back as it was', () => {
    for (const n of [0, 1, CHUNK - 1, CHUNK, CHUNK + 1, 2 * CHUNK, bytes.length]) {
      const got = unsealed(privateKey, sealed(publicKey, TIME, bytes.subarray(0, n)));
      assert.equal(got.time, TIME);
      assert.ok(got.bytes.equals(bytes.subarray(0, n)), `${n} bytes`);
    }
    assert.ok(of(...[0, 1, 2, 3, 4].map(piece)).equals(file));
  });

  test('is made as the head of the tool says: opened here by that text alone, without the tool', () => {
    const at = file.indexOf('\n', file.indexOf('\n', file.indexOf('\n') + 1) + 1) + 1;
    const [, , own] = file.toString('latin1', 0, at).split('\n');
    const theirs = createPublicKey({ key: Buffer.concat([Buffer.from('302a300506032b656e032100', 'hex'), Buffer.from(own, 'base64url')]), format: 'der', type: 'spki' });
    const salt = publicKey.export({ format: 'der', type: 'spki' }).subarray(-32);
    const key = Buffer.from(hkdfSync('sha256', diffieHellman({ privateKey, publicKey: theirs }), salt, file.subarray(0, at), 32));
    const out = [];
    for (let i = 0, p = at; p < file.length; i++, p += 65552) {
      const end = Math.min(p + 65552, file.length);
      const nonce = Buffer.alloc(12);
      nonce.writeUInt32BE(i, 7);
      nonce[11] = end === file.length ? 1 : 0;
      const d = createDecipheriv('aes-256-gcm', key, nonce, { authTagLength: 16 });
      d.setAuthTag(file.subarray(end - 16, end));
      out.push(d.update(file.subarray(p, end - 16)), d.final());
    }
    assert.ok(Buffer.concat(out).equals(bytes));
  });

  test('with one bit changed does not open, wherever it is', () => {
    const flipped = (at, bit) => {
      const b = Buffer.from(file);
      b[at] ^= 1 << bit;
      return b;
    };
    for (let at = 0; at < head; at++) for (let bit = 0; bit < 8; bit++) refused(flipped(at, bit));
    for (let k = 0; k < 5; k++) {
      const start = head + k * (CHUNK + 16);
      const end = Math.min(start + CHUNK + 16, file.length);
      for (const at of [start, start + 500, end - 17, end - 16, end - 1]) for (const bit of [0, 7]) refused(flipped(at, bit), k ? new RegExp(`part ${k + 1} of 5 does not open`) : /does not open with this key/);
    }
  });

  test('with a piece missing, moved, doubled or from another copy does not open; a cut one says that its end is missing', () => {
    const all = [0, 1, 2, 3, 4].map(piece);
    for (let k = 0; k < 5; k++) refused(of(...all.filter((_, i) => i !== k)), k === 4 ? /its end is missing: 4 parts are there/ : /does not open/);
    for (let a = 0; a < 5; a++) {
      for (let b = a + 1; b < 5; b++) {
        const moved = [...all];
        [moved[a], moved[b]] = [moved[b], moved[a]];
        refused(of(...moved));
      }
    }
    refused(of(all[0], all[1], all[1], all[2], all[3], all[4]));
    const other = sealed(publicKey, TIME, bytes);
    refused(of(all[0], other.subarray(head + CHUNK + 16, head + 2 * (CHUNK + 16)), all[2], all[3], all[4]), /part 2 of 5/);
    for (const n of [1, 2, 3]) refused(of(...all.slice(0, n)), /its end is missing/);
    for (const cut of [1, 15, 16, 17, 999, 1000, 1016]) refused(file.subarray(0, file.length - cut));
    refused(file.subarray(0, head), /its end is missing/);
    for (const n of [0, 5, 20, head - 1]) refused(file.subarray(0, n), /no sealed copy/);
    refused(Buffer.concat([file, Buffer.from('x')]));
    refused(of(...all, all[4]), /something stands behind its end|does not open/);
    // (exactly full pieces: the end is marked, not guessed from a short one)
    const even = sealed(publicKey, TIME, bytes.subarray(0, 2 * CHUNK));
    refused(even.subarray(0, even.length - CHUNK - 16), /its end is missing: 1 part is there/);
    refused(Buffer.concat([even, even.subarray(-(CHUNK + 16))]), /something stands behind its end/);
  });

  test('sealed for another key, of another form or of a later version does not open', () => {
    refused(file, /does not open with this key: it was sealed for another one, or it is damaged/, generateKeyPairSync('x25519').privateKey);
    refused(Buffer.from('PK\u0003\u0004 something else entirely, and longer than three lines of text would be'), /no sealed copy/);
    refused(Buffer.concat([Buffer.from('OUTSIDE COPY 2\n'), file.subarray(15)]), /version 2/);
  });

  test('that does not open leaves nothing behind, and says so in one line', () => inFolder(async (dir) => {
    const { keys, file: good } = await sealedThird(dir);
    const theirs = await keysIn(dir, 'theirs');
    const whole = readFileSync(good);
    const bad = join(dir, 'bad.sealed');
    const bit = Buffer.from(whole);
    bit[whole.length >> 1] ^= 4;
    for (const [b, key] of [[bit, keys.secret], [whole.subarray(0, whole.length - 100), keys.secret], [whole, theirs.secret]]) {
      writeFileSync(bad, b);
      const got = await run(['open', bad, key, join(dir, 'back')]);
      assert.equal(got.code, 1);
      assert.match(got.said, /^NOT OPENED {2}bad\.sealed: [^\n]+$/);
      assert.deepEqual(filesIn(join(dir, 'back')), []);
    }
  }));

  test('whose rows are not the ones of its own list is refused: another row, a row less, another sum', () => inFolder(async (dir) => {
    const { keys, file: good } = await sealedThird(dir);
    const der = (f, word) => Buffer.from(new RegExp(`^${word} (\\S+)$`, 'm').exec(readFileSync(f, 'utf8'))[1], 'base64');
    const mine = createPrivateKey({ key: der(keys.secret, 'private'), format: 'der', type: 'pkcs8' });
    const pub = createPublicKey({ key: der(keys.open, 'public'), format: 'der', type: 'spki' });
    const plainText = gunzipSync(unsealed(mine, readFileSync(good)).bytes).toString('utf8');
    const changed = async (change, words) => {
      const pack = JSON.parse(plainText);
      change(pack);
      writeFileSync(join(dir, 'other.sealed'), sealed(pub, TIME, gzipSync(JSON.stringify(pack))));
      const got = await run(['open', join(dir, 'other.sealed'), keys.secret, join(dir, 'back')]);
      assert.equal(got.code, words ? 1 : 0, got.said);
      if (words) assert.match(got.said, words);
      assert.deepEqual(filesIn(join(dir, 'back')), words ? [] : ['run.json']);
    };
    const accounts = (pack) => pack.parts.find((p) => p.run === 3 && p.tbl === 'accounts');
    await changed((pack) => {
      const p = accounts(pack);
      const rows = JSON.parse(p.data);
      rows[7][2] += '!';
      p.data = JSON.stringify(rows);
    }, /accounts: its rows are not the ones that were sealed/);
    await changed((pack) => { pack.list.tables.gifts.rows += 1; }, /gifts: 40 rows, and 41 were sealed/);
    await changed((pack) => { pack.list.coins.players += 1; }, /all COINS/);
    await changed((pack) => { delete pack.list.tables.gifts; }, /gifts/);
    await changed((pack) => { accounts(pack).rows -= 1; }, /cannot be restored/);
    // (whoever has the public key can seal: nothing of a copy is run but its tables and indexes)
    const made = join(dir, 'made.db');
    for (const sql of [`ATTACH DATABASE '${made}' AS made`, `CREATE TABLE x (a); ATTACH DATABASE '${made}' AS made; CREATE TABLE made.x (a)`]) {
      await changed((pack) => {
        const last = pack.runs.at(-1);
        const manifest = JSON.parse(last.manifest);
        manifest.schema.push(['table', 'x', sql]);
        last.manifest = JSON.stringify(manifest);
      }, /cannot be restored/);
      assert.ok(!existsSync(made), 'it made a file');
    }
    await changed(() => {}, null);
  }));
});

describe('--live', () => {
  test('the tables as they are now, in one question, with every account where the weekly copy had no room for them', () => inFolder(async (dir) => {
    const env = backupEnv();
    seed(env.DB, 0, 20);
    // (1,500 rows as long as five times as many players' would be: more than a weekly run has room for)
    for (let i = 20; i < 1520; i++) insertRow(env.DB, 'accounts', { ...rowOf(env.DB, 'accounts', i), pk: `${i} ${'k'.repeat(3500)}` });
    await cronAt(env, sunday(2));
    const [week] = rowsOf(env.BACKUP, 'SELECT state, manifest FROM backup_runs');
    assert.equal(week.state, 'partial');
    assert.ok(JSON.parse(week.manifest).skipped_size.includes('accounts'), 'over the size of a weekly run');
    // and since then: rows new, changed and gone
    seed(env.DB, 20, 300, ['ledger']);
    env.DB.db.exec('UPDATE accounts SET coins = coins + 1 WHERE rowid = 5');
    env.DB.db.exec('DELETE FROM accounts WHERE rowid = 6');
    const now = snapshot(env.DB.db);
    const keys = await keysIn(dir);
    const w = standIn({ 'wolf-arena': env.DB });
    const did = await run(['seal', keys.open, join(dir, 'copies'), '--live'], { wrangler: w.wrangler });
    assert.equal(did.code, 0, did.said);
    assert.match(did.said, /the live tables of 2027-01-03 10:53 IST/);
    assert.match(did.said, /^ {2}accounts +1,519 rows$/m);
    assert.doesNotMatch(did.said, /NOT IN IT/);
    assert.deepEqual(filesIn(join(dir, 'copies')), ['copy-2027-01-03-1053.sealed']);
    // one read of the database for all rows of all tables: they belong together
    const read = w.asked.filter((a) => a.statements.some((s) => s.includes('json_group_array')));
    assert.equal(read.length, 1);
    assert.ok(read[0].statements.length > 20);
    assert.deepEqual([...new Set(w.asked.map((a) => a.database))], ['wolf-arena']);
    assert.equal((await run(['open', join(dir, 'copies', 'copy-2027-01-03-1053.sealed'), keys.secret, join(dir, 'back')])).code, 0);
    const db = restoredFrom(dir, join(dir, 'back', 'run.json'));
    for (const [t, rows] of Object.entries(now)) assert.deepEqual(textOf(db, t), rows, t);
    // more than the tool has room for: nothing is sealed that would leave the accounts out
    const much = await run(['seal', keys.open, join(dir, 'much'), '--live'], { wrangler: w.wrangler, room: 100000 });
    assert.deepEqual([much.code, filesIn(join(dir, 'much'))], [1, []]);
    assert.match(much.said, /^NOT SEALED {2}the live tables of 2027-01-03 10:53 IST [^\n]*accounts[^\n]*$/);
    assert.doesNotMatch(much.said, /--live|run 1/);
    // --run is of the weekly copies
    assert.equal((await run(['seal', keys.open, join(dir, 'copies'), '--live', '--run', '1'], { wrangler: w.wrangler })).code, 2);
  }));

  test('all COINS are held against the book, and it is said whether they fit', () => inFolder(async (dir) => {
    const env = backupEnv();
    const keys = await keysIn(dir);
    const { wrangler } = standIn({ 'wolf-arena': env.DB });
    const row = (t, i, o) => insertRow(env.DB, t, { ...rowOf(env.DB, t, i), ...o });
    // 50 COINS given at the start, 10 of them are the fee of a room that runs
    row('accounts', 1, { id: 'a', coins: 40, win_coins: 15 });
    row('challenges', 1, { tid: 't', state: 'started' });
    row('entries', 2, { tid: 't', pid: 'a', st: 'in', amt: 10, held: 1 });
    row('ledger', 1, { pid: 'a', kind: 'start', d: 50 });
    row('ledger', 2, { pid: 'a', kind: 'fee', d: -10 });
    const seal = async (name) => (await run(['seal', keys.open, join(dir, name), '--live'], { wrangler })).said;
    assert.match(await seal('one'), /^ {2}COINS +the players hold 40 \(15 of them DIAMONDS\), rooms under way 10, cups 0, the book says 50: it fits$/m);
    const file = join(dir, 'one', 'copy-2027-01-03-1053.sealed');
    assert.match((await run(['open', file, keys.secret])).said, /^ {2}COINS +the players hold 40 .* it fits, as sealed$/m);
    env.DB.db.exec("UPDATE accounts SET coins = 41 WHERE id = 'a'");
    assert.match(await seal('two'), /^ {2}COINS +the players hold 41 .*, the book says 50: it does NOT fit/m);
    // a cup: two entries of 10, then 18 of them its prize and 2 the game's part
    env.DB.db.exec("UPDATE accounts SET coins = 20 WHERE id = 'a'");
    row('ledger', 3, { pid: 'a', kind: 'fee', d: -20 });
    row('cup_book', 1, { cid: 'c', pid: 'a', kind: 'in', amount: 20 });
    assert.match(await seal('three'), /players hold 20 .*, rooms under way 10, cups 20, the book says 50: it fits$/m);
    env.DB.db.exec("UPDATE accounts SET coins = 38 WHERE id = 'a'");
    row('ledger', 4, { pid: 'a', kind: 'prize', d: 18 });
    row('cup_book', 2, { cid: 'c', pid: 'a', kind: 'prize', amount: 18 });
    row('cup_book', 3, { cid: 'c', pid: '', kind: 'house', amount: 2 });
    assert.match(await seal('four'), /players hold 38 .*, cups 2, the book says 50: it fits$/m);
    // a database that has no cups yet
    env.DB.db.exec("DROP TABLE cup_book; DELETE FROM ledger WHERE kind != 'start'; DELETE FROM entries; UPDATE accounts SET coins = 50 WHERE id = 'a'");
    assert.match(await seal('five'), /players hold 50 .*, rooms under way 0, the book says 50: it fits$/m);
  }));
});

describe('the tool', () => {
  test('called wrongly says how it is called and does nothing', () => inFolder(async (dir) => {
    for (const argv of [[], ['what'], ['keys'], ['seal'], ['seal', 'x'], ['open', 'x'], ['keys', dir, 'more'], ['seal', 'x', dir, '--fast'], ['seal', 'x', dir, '--run'], ['seal', 'x', dir, '--run', 'two'], ['open', 'x', 'y', dir, '--live']]) {
      const got = await run(argv);
      assert.equal(got.code, 2, argv.join(' '));
      assert.match(got.said, /outside\.mjs keys <folder>/);
    }
    for (const argv of [['seal', join(dir, 'none.txt'), dir], ['open', join(dir, 'none.sealed'), join(dir, 'none.txt')]]) {
      const got = await run(argv);
      assert.equal(got.code, 1);
      assert.match(got.said, /cannot be read/);
    }
    assert.deepEqual(filesIn(dir), []);
    // (through a linked folder too it is the tool, and not a file that does nothing)
    symlinkSync(pathOf('.'), join(dir, 'server'));
    const linked = spawnSync(process.execPath, ['--disable-warning=ExperimentalWarning', join(dir, 'server', 'backup', 'tools', 'outside.mjs')], { encoding: 'utf8' });
    assert.deepEqual([linked.status, /outside\.mjs keys <folder>/.test(linked.stderr)], [2, true]);
  }));

  test('asks the pinned wrangler itself, on its databases of this computer: the same copy comes out, and wrangler\'s own log keeps no row of it', { timeout: 300000 }, () => inFolder(async (dir) => {
    const env = backupEnv();
    seed(env.DB, 0, 6);
    await cronAt(env, sunday(2));
    const state = join(dir, 'state');
    const home = join(dir, 'home');
    mkdirSync(home);
    const own = { ...process.env, HOME: home, USERPROFILE: home, XDG_CONFIG_HOME: join(home, 'config'), WRANGLER_SEND_METRICS: 'false', CI: '1' };
    const keys = await keysIn(dir);
    const tool = (...argv) => spawnSync(process.execPath, ['--disable-warning=ExperimentalWarning', TOOL, ...argv], { env: own, encoding: 'utf8', cwd: dir });
    // a computer whose wrangler has no copies yet: what wrangler says is passed on, in one line
    const none = tool('seal', keys.open, join(dir, 'copies'), '--local', state);
    assert.equal(none.status, 1);
    assert.match(none.stderr, /^NOT SEALED {2}[^\n]*no such table: backup_runs[^\n]*\n$/);
    // the copies as wrangler puts them there: the tables, then the rows as SQL
    const rows = (t) => env.BACKUP.db.prepare(`SELECT * FROM ${t}`).all().map((r) => `INSERT INTO ${t} (${Object.keys(r).join(', ')}) VALUES (${valuesOf(JSON.stringify([Object.values(r)]))[0].map(literal).join(', ')});`);
    const sql = [...BACKUP_MIGRATIONS.map((f) => readFileSync(new URL(`backup/migrations/${f}`, SERVER), 'utf8')), ...rows('backup_runs'), ...rows('backup_parts')].join('\n');
    writeFileSync(join(dir, 'copies.sql'), sql);
    execFileSync(process.execPath, [WRANGLER, 'd1', 'execute', 'wolf-arena-backup', '--local', '--persist-to', state, '--file', join(dir, 'copies.sql')], { env: { ...own, WRANGLER_WRITE_LOGS: 'false' }, cwd: pathOf('backup/'), stdio: 'pipe' });
    const did = tool('seal', keys.open, join(dir, 'copies'), '--local', state);
    assert.equal(did.status, 0, did.stderr);
    assert.match(did.stdout, /^ {2}accounts +6 rows$/m);
    const opened = tool('open', join(dir, 'copies', THIRD), keys.secret, join(dir, 'back'));
    assert.equal(opened.status, 0, opened.stderr);
    const [, parts] = JSON.parse(readFileSync(join(dir, 'back', 'run.json'), 'utf8')).map((r) => r.results);
    assert.deepEqual(parts, drillInput(env, 1).parts);
    // what wrangler wrote down for itself in the meantime
    const under = (d) => readdirSync(d, { recursive: true, withFileTypes: true }).filter((e) => e.isFile()).map((e) => join(e.parentPath, e.name));
    for (const f of under(home)) assert.ok(!readFileSync(f).includes('accounts name'), f);
    assert.deepEqual(under(home).filter((f) => f.endsWith('.log')), []);
  }));

  test('README.txt THE COPY OUTSIDE calls it as it is, and what it says of the keeping is what the code does', () => inFolder(async (dir) => {
    const part = README.slice(README.indexOf('\nTHE COPY OUTSIDE ('), README.indexOf('\nDEPLOY ('));
    assert.ok(part.length > 1000);
    const calls = [...part.matchAll(/^ +node tools\/outside\.mjs (.*)$/gm)].map((m) => m[1]);
    assert.deepEqual([...new Set(calls.map((c) => c.split(' ')[0]))].sort(), ['keys', 'open', 'seal']);
    assert.ok(calls.some((c) => c.startsWith('seal ') && c.endsWith(' --live')));
    // (2 is a call that the tool does not know)
    for (const c of calls) assert.notEqual((await run(c.replace(/<(\w+)>/g, (_, w) => join(dir, w)).split(' '))).code, 2, c);
    for (const f of ['outside.private.txt', 'outside.public.txt', 'run.json']) assert.ok(part.includes(f), f);
    assert.deepEqual([...new Set([...part.matchAll(/(\d+) weeks/g)].map((m) => Number(m[1])))], [KEEP_DAYS / 7]);
    assert.match(README, /^ {2}tools\/outside\.mjs /m);
    // (which tables a copy has to have before it is sealed)
    for (const t of CORE) assert.ok(part.includes(t), t);
  }));
});
