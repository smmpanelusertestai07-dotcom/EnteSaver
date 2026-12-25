// WHAT IS PUT INTO CLOUDFLARE for the test world, made on this computer (cloudflare.mjs is the tool that
// sends it): the files of one exact commit, the four bundles as the pinned wrangler makes them, a look
// at each, their settings, and the statements that make the database. Nothing here talks to anybody.
import { spawn } from 'node:child_process';
import { randomBytes } from 'node:crypto';
import { existsSync, mkdirSync, readFileSync, readdirSync, statSync, writeFileSync } from 'node:fs';
import { dirname, join, relative, resolve } from 'node:path';
import { FEES, GIFT_AMOUNTS, START_COINS } from '../src/config.js';
import { NO_MONEY, SERVER, bindingsOf } from './world.mjs';

/** The four Workers in the order they are put there: each needs the ones before it. */
export const PARTS = Object.freeze(['api', 'match', 'relay', 'front']);
export const nameOf = (part) => `wolf-world-${part}`;
export const DATABASE = 'wolf-world';
/** The mark on each of them that says that cloudflare.mjs made it. */
export const MARK = 'wolf-world-kit';
/** What only a Worker of this world knows, by its name there. */
export const SECRETS = Object.freeze({ api: ['MATCH_TICKET_KEY', 'MATCH_SERVER_KEY_CF', 'IP_KEY'], match: ['MATCH_TICKET_KEY', 'MATCH_SERVER_KEY_CF'], relay: [], front: ['GATE'] });
/** The key of the UPI gateway: the owner puts it into wolf-world-api by hand, and no program here ever has it (CLOUDFLARE.txt, WITH MONEY FOR A TEST). */
export const GATEWAY_KEY = 'TRANZUPI_KEY';

// What each of them is made of. from: the wrangler.toml of the game's Worker that it is (its vars, its
// crons, its Durable Objects and its compatibility date are read there); in: the folders of server/ its
// modules may come from, or single files (of the panel only what the robot operator uses, cf_operator.js); out: what its main module gives to the runtime, and no more.
const MADE = Object.freeze({
  api: { from: 'wrangler.toml', in: ['src/', 'match/src/', ...['books', 'collusion', 'cups', 'db', 'http', 'mint', 'runtime', 'withdrawals'].map((f) => `admin/src/${f}.js`)], out: ['Day', 'default'] },
  match: { from: 'match/wrangler.toml', in: ['match/src/'], out: ['MatchRoomObject', 'MatchmakerObject', 'default'] },
  relay: { from: 'relay/wrangler.toml', in: ['relay/src/', 'src/', 'match/src/'], out: ['Hub', 'default'] },
  front: { from: 'wrangler.toml', in: [], out: ['default'] },
});
const MAIN = (part) => `cf_${part}.js`;
/** The folders and files of LoneWolfArena/server that this needs of a commit. */
export const NEEDS = Object.freeze(['src', 'match/src', 'relay/src', 'admin/src', 'migrations', 'world', 'package.json', 'wrangler.toml', 'match/wrangler.toml', 'relay/wrangler.toml']);

// the tables of a wrangler.toml that this way knows what to do with (what the last four say is said here)
const TABLES = new Set(['', 'vars', 'd1_databases', 'services', 'durable_objects.bindings', 'durable_objects.code_update_strategy', 'triggers', 'migrations', 'observability', 'observability.logs']);
/**
 * What a wrangler.toml of the game says: {vars, crons, objects, update, compatibilityDate}. Anything in it that
 * this way would not give to the Worker is refused, so that a new setting is not simply missing there.
 */
export function wranglerOf(file) {
  const all = [];
  let one = { table: '' };
  all.push(one);
  for (const line of readFileSync(file, 'utf8').split('\n')) {
    const table = /^\s*\[\[?([\w.]+)\]\]?\s*(?:#.*)?$/.exec(line);
    const pair = /^\s*(\w+)\s*=\s*("[^"]*"|\[[^\]]*\]|true|false|\d+)\s*(?:#.*)?$/.exec(line);
    if (table) all.push((one = { table: table[1] }));
    else if (pair) one[pair[1]] = JSON.parse(pair[2]);
    else if (!/^\s*(?:#.*)?$/.test(line)) throw new Error(`${relative(SERVER, file)}: a line this program cannot read`);
  }
  const of = (t) => all.filter((x) => x.table === t).map(({ table, ...rest }) => rest);
  const strange = [...all.filter((x) => !TABLES.has(x.table)).map((x) => `[${x.table}]`),
    ...of('d1_databases').filter((x) => x.binding !== 'DB').map((x) => `the database ${x.binding}`),
    ...of('services').filter((x) => x.binding !== 'API').map((x) => `the service ${x.binding}`),
    ...Object.keys(of('')[0]).filter((k) => !['name', 'main', 'compatibility_date', 'workers_dev', 'preview_urls'].includes(k))];
  if (strange.length) throw new Error(`${relative(SERVER, file)}: ${strange.join(', ')} is new: this program does not give it to the Worker yet`);
  return {
    vars: Object.assign({}, ...of('vars')), crons: of('triggers')[0]?.crons ?? [], compatibilityDate: of('')[0].compatibility_date,
    objects: Object.fromEntries(of('durable_objects.bindings').map((x) => [x.name, x.class_name])),
    update: of('durable_objects.code_update_strategy')[0] ?? null,       // (how long an object that is busy keeps its code)
  };
}

// ------------------------------------------------------------ the bundles

const WRANGLER = join(SERVER, 'node_modules', 'wrangler', 'bin', 'wrangler.js');
const LONGEST_MS = 240000;

/**
 * The four bundles of a server folder: part -> {file, text, inputs, others}. work: an empty folder of
 * its own, outside the repository. wrangler only bundles here (deploy --dry-run): it gets no token, no
 * account and no proxy, and it has nothing to say to anybody.
 */
export async function bundle(server, work, { wrangler = WRANGLER } = {}) {
  if (!existsSync(wrangler)) throw new Error('there is no wrangler here: npm ci in LoneWolfArena/server first');
  const here = JSON.parse(readFileSync(join(dirname(wrangler), '..', 'package.json'), 'utf8')).version;
  const wants = JSON.parse(readFileSync(join(server, 'package.json'), 'utf8')).devDependencies?.wrangler;
  if (wants !== here) throw new Error(`that commit is bundled with wrangler ${wants}, and here is ${here}: npm ci in LoneWolfArena/server of a checkout of it, and the tool from there`);
  const env = { HOME: work, USERPROFILE: work, WRANGLER_SEND_METRICS: 'false', CI: '1', NO_COLOR: '1' };
  for (const k of ['PATH', 'Path', 'SystemRoot', 'TEMP', 'TMP', 'TMPDIR']) if (process.env[k]) env[k] = process.env[k];
  const one = async (part) => {
    const dir = join(work, part);
    const out = join(dir, 'out');
    mkdirSync(out, { recursive: true });
    const { compatibilityDate } = wranglerOf(join(server, MADE[part].from));
    const main = join(server, 'world', MAIN(part));
    if (!existsSync(main)) throw new Error(`this commit has no world/${MAIN(part)}: it is from before this way was there`);
    writeFileSync(join(dir, 'wrangler.json'), JSON.stringify({ name: nameOf(part), main, compatibility_date: compatibilityDate, workers_dev: false, preview_urls: false }));
    const meta = join(dir, 'meta.json');
    await new Promise((ok, no) => {
      const said = [];
      const p = spawn(process.execPath, [wrangler, 'deploy', '--dry-run', '--config', join(dir, 'wrangler.json'), '--outdir', out, '--metafile', meta], {
        cwd: dir, env, stdio: ['ignore', 'pipe', 'pipe'], timeout: LONGEST_MS,
      });
      for (const s of [p.stdout, p.stderr]) s.on('data', (d) => said.push(d));
      p.on('error', no);
      p.on('close', (code) => (code === 0 ? ok() : no(new Error(`wrangler could not bundle ${nameOf(part)}:\n${Buffer.concat(said).toString('utf8').trim().split('\n').slice(-12).join('\n')}`))));
    });
    const { inputs, outputs } = JSON.parse(readFileSync(meta, 'utf8'));
    const js = readdirSync(out).filter((f) => !/\.map$|^README\.md$/.test(f));
    const whole = Object.values(outputs).filter((o) => o.entryPoint);
    return [part, {
      file: MAIN(part), files: js, text: js.includes(MAIN(part)) ? readFileSync(join(out, MAIN(part)), 'utf8') : '',
      inputs: Object.keys(inputs).map((f) => relative(server, resolve(dir, f)).replaceAll('\\', '/')).sort(),
      exports: whole.flatMap((o) => o.exports).sort(), imports: whole.flatMap((o) => o.imports).filter((i) => i.external).map((i) => i.path),
    }];
  };
  return Object.fromEntries(await Promise.all(PARTS.map(one)));
}

const SMALLEST = 1000;
const BIGGEST = 2 * 1024 * 1024;            // (a Worker may have 64 MiB; ours have less than half of one)

/** What is wrong with a bundle ([]: nothing). never: words that must not be in it (ids of the live game, keys). */
export function wrongIn(part, b, never = []) {
  const { in: from, out } = MADE[part];
  const bad = [];
  if (b.files.length !== 1 || b.files[0] !== b.file) bad.push(`it is not the one module ${b.file}: ${b.files.join(', ')}`);
  const strange = b.inputs.filter((f) => !/^world\/cf_[a-z]+\.js$/.test(f) && !from.some((d) => (d.endsWith('/') ? f.startsWith(d) : f === d)));
  if (strange.length) bad.push(`modules that do not belong there: ${strange.join(', ')}`);
  if (!b.inputs.includes(`world/${b.file}`)) bad.push(`it is not made of world/${b.file}`);
  if (b.exports.join() !== [...out].sort().join()) bad.push(`it gives the runtime ${b.exports.join(', ')}, not ${out.join(', ')}`);
  if (b.imports.some((i) => i !== 'cloudflare:workers')) bad.push(`it asks for ${b.imports.join(', ')}`);
  if (b.text.length < SMALLEST || b.text.length > BIGGEST) bad.push(`it has ${b.text.length} bytes`);
  if (never.some((w) => b.text.includes(w))) bad.push('an id or a key is written in it');
  return bad;
}

/** Every id of something real in the wrangler.toml files of a server folder (the live game's database above all). */
export function idsIn(server) {
  const out = new Set();
  const look = (dir, deep) => {
    for (const f of readdirSync(dir)) {
      if (f === 'node_modules' || f.startsWith('.')) continue;
      const path = join(dir, f);
      if (/^wrangler.*\.(toml|jsonc?)$/.test(f)) {
        for (const m of readFileSync(path, 'utf8').matchAll(/\b[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}\b|\b[0-9a-f]{32}\b/gi)) out.add(m[0].toLowerCase());
      } else if (deep > 0 && statSync(path).isDirectory()) look(path, deep - 1);
    }
  };
  look(server, 2);
  return [...out];
}

// ------------------------------------------------------------ the settings

/** New keys of a world, at random: the seats' tickets, wa-api and the match host among themselves, the hash of addresses. */
export const newKeys = () => ({
  MATCH_TICKET_KEY: randomBytes(32).toString('hex'), MATCH_SERVER_KEY_CF: randomBytes(32).toString('hex'), IP_KEY: randomBytes(32).toString('base64'),
});

/**
 * What one Worker is uploaded with (the API's "metadata"). o: {server, database (its id), origin, gate,
 * keys, share, messages, before, gun, note, marks, without}. keys and gate null: those it has stay, and an
 * upload that finds one of them gone is refused by Cloudflare as a whole. before: what an earlier world used of
 * this day ({day, n, matches}). gun: the match server's DUEL_GUN (--gun), left out without one. without: a part
 * that is not there yet (wa-api and the match server name each other). money: 'test' in a world with money for a
 * test: test coins for everybody, and the robot operator at work. gateway: wa-api has the owner's GATEWAY_KEY, which
 * stays (it is named, never sent).
 */
export function settingsOf(part, o) {
  const w = wranglerOf(join(o.server, MADE[part].from));
  const text = (vars) => Object.entries(vars).map(([name, value]) => ({ type: 'plain_text', name, text: value }));
  const secret = (name) => {
    const value = { ...o.keys, GATE: o.gate }[name];
    return value ? { type: 'secret_text', name, text: value } : { type: 'inherit', name };
  };
  const service = (name, to) => (to === o.without ? [] : [{ type: 'service', name, service: nameOf(to) }]);
  const own = (name, class_name) => ({ type: 'durable_object_namespace', name, class_name });
  const day = part === 'api' ? own('DAY', 'Day') : { ...own('DAY', 'Day'), script_name: nameOf('api') };
  const db = { type: 'd1', name: 'DB', id: o.database };
  // (as a machine's world has it, but for the match host: the one of this place instead of a program's)
  const { MATCH_NODE_URL, ...vars } = bindingsOf({ origin: o.origin }, {}, w.vars);
  const bindings = {
    api: () => [db, ...service('MATCH', 'match'), day, ...text({
      ...vars, ...(o.money === 'test' ? { TEST_MODE: 'true', WORLD_MONEY: 'test' } : {}), MATCH_CF_URL: MATCH_NODE_URL, WORLD_CRONS: JSON.stringify(w.crons), WORLD_SHARE: String(o.share), WORLD_MESSAGES: String(o.messages),
      ...(o.before ? { WORLD_BEFORE: JSON.stringify(o.before) } : {}),
    })],
    match: () => [db, ...service('API', 'api'), day, ...Object.entries(w.objects).map(([k, c]) => own(k, c)), ...text({ MATCH_MAPS: '1,2', ...(o.gun ? { DUEL_GUN: o.gun } : {}) })],
    relay: () => [db, day, ...Object.entries(w.objects).map(([k, c]) => own(k, c))],
    front: () => [...service('API', 'api'), ...service('RELAY', 'relay'), ...service('MATCH', 'match'), day],
  }[part]();
  const classes = MADE[part].out.filter((c) => c !== 'default');
  return {
    main_module: MAIN(part),
    compatibility_date: w.compatibilityDate,
    bindings: [...bindings, ...SECRETS[part].map(secret), ...(part === 'api' && o.gateway ? [{ type: 'inherit', name: GATEWAY_KEY }] : [])],
    ...(classes.length ? { exports: Object.fromEntries(classes.map((c) => [c, { type: 'durable-object', storage: 'sqlite' }])) } : {}),
    ...(w.update && part !== 'front' ? { code_update_strategy: w.update } : {}),
    observability: { enabled: false },       // (the account's logs of a day are for the live game)
    tags: [MARK, ...(o.marks ?? [])],
    annotations: { 'workers/message': o.note },
  };
}

// ------------------------------------------------------------ the database

const quoted = (v) => `'${v.replaceAll("'", "''")}'`;
/** The tables of the tool itself, beside the game's: what it did (world_kit), and each day as cf_day.js writes it down. */
export const OWN_TABLES = Object.freeze([
  'CREATE TABLE IF NOT EXISTS world_kit (k TEXT PRIMARY KEY, v TEXT NOT NULL) WITHOUT ROWID',
  'CREATE TABLE IF NOT EXISTS world_days (day TEXT PRIMARY KEY, v TEXT NOT NULL) WITHOUT ROWID',
]);
export const MIGRATIONS_TABLE = 'CREATE TABLE IF NOT EXISTS d1_migrations (id INTEGER PRIMARY KEY AUTOINCREMENT, name TEXT UNIQUE, applied_at TIMESTAMP DEFAULT CURRENT_TIMESTAMP NOT NULL)';
/** Money off, as world.mjs has it: before any Worker answers. */
export const MONEY_OFF = `INSERT INTO config (k, v, at, by) VALUES ('features', ${quoted(JSON.stringify(NO_MONEY))}, CAST(strftime('%s', 'now') AS INTEGER) * 1000, 'world') ON CONFLICT (k) DO UPDATE SET v = excluded.v, at = excluded.at, by = excluded.by`;

/**
 * Nobody near what is not his, in every world (two settings of the game's own). room_pass: each room's address with
 * its pass, and cf_match.js lets in nobody without it. relay_exact_subs: the relay gives a phone only the lines the
 * game asks for, never every room or group at once.
 */
export const OWN_DOORS = `INSERT INTO config (k, v, at, by) VALUES ${['room_pass', 'relay_exact_subs'].map((k) => `('${k}', 'true', CAST(strftime('%s', 'now') AS INTEGER) * 1000, 'world')`).join(', ')} ON CONFLICT (k) DO UPDATE SET v = excluded.v, at = excluded.at, by = excluded.by`;

// ---- with money for a test (cloudflare.mjs --money test)
/** Who wrote those rows: with --money off they go again, and every setting is the game's own default. */
const TESTER = 'money test';
/** The settings of such a world, each as the panel would keep it (checkSetting of src/settings.js). */
export const MONEY_TEST_SETTINGS = Object.freeze({
  features: Object.fromEntries(Object.keys(NO_MONEY).map((k) => [k, true])),
  cups: true, cups_paid: true, notes: true,
  reserved_names: true,                    // (nobody calls himself SUPPORT where coins change hands)
  packs: [{ id: 't1', coins: 1, inr: '1.00' }, { id: 't10', coins: 10, inr: '10.00' }],
  notice: 'TEST WORLD: TEST COINS. BUYING TAKES REAL MONEY, 1 RUPEE IS ENOUGH TO TRY.',
  fees: [...FEES], gift_amounts: [...GIFT_AMOUNTS],
  withdraw_amounts: [5, 10, 50, 100],      // (one room of the smallest fee won is enough to try it)
  withdraw_min_bought: 0,
  // no wait and no age: two new phones do all of it within minutes
  gift_hold_h: 0, gift_min_age_d: 0, gift_restore_wait_h: 0, withdraw_restore_wait_h: 0, paid_restore_wait_h: 0,
});
const NOW_MS = "CAST(strftime('%s', 'now') AS INTEGER) * 1000";
export const MONEY_TEST = `INSERT INTO config (k, v, at, by) VALUES ${Object.entries(MONEY_TEST_SETTINGS).map(([k, v]) => `('${k}', ${quoted(JSON.stringify(v))}, ${NOW_MS}, '${TESTER}')`).join(', ')} ON CONFLICT (k) DO UPDATE SET v = excluded.v, at = excluded.at, by = excluded.by`;
/** Whether such rows are there, and how they go again (MONEY_OFF has written its own over features by then). */
export const MONEY_WAS = `SELECT COUNT(*) AS n FROM config WHERE by = '${TESTER}'`;
export const MONEY_BACK = `DELETE FROM config WHERE by = '${TESTER}'`;
/**
 * The test coins of an account that was there before: what a new one gets in the test mode, once, with the same row
 * in the ledger (no account with such a row gets them, so it may be sent twice). Two statements, one transaction.
 */
const NO_START = "accounts.closed = 0 AND NOT EXISTS (SELECT 1 FROM ledger l WHERE l.pid = accounts.id AND l.kind = 'start')";
export const TEST_COINS = `UPDATE accounts SET coins = coins + ${START_COINS} WHERE ${NO_START};
INSERT INTO ledger (pid, d, kind, ref, at, bal) SELECT id, ${START_COINS}, 'start', '', ${NOW_MS}, coins FROM accounts WHERE ${NO_START}`;

/** The migrations of a server folder in order: [name, sql], each whole with its line in wrangler's own table, as wrangler sends it. */
export function migrationsOf(server) {
  const dir = join(server, 'migrations');
  return readdirSync(dir).filter((f) => /^\d{4}_\w+\.sql$/.test(f)).sort()
    .map((f) => [f, `${readFileSync(join(dir, f), 'utf8')}\nINSERT INTO d1_migrations (name) VALUES (${quoted(f)});`]);
}
