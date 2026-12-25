#!/usr/bin/env node
// THE TOOL that puts the test world into a CLOUDFLARE account that is there already, beside the live game
// and apart from it (CLOUDFLARE.txt in this folder: what it is, what it costs, what holds it back). It
// speaks to api.cloudflare.com and to nothing else.
//
//   node world/cloudflare.mjs plan <commit>          what up would send, and nothing sent
//   node world/cloudflare.mjs up <commit> --go       the whole way: a look at the account, the database,
//                                                    money off, the four Workers, the front last, its check
//   node world/cloudflare.mjs update <commit> --go   the same world on another commit: its address, its
//                                                    database and its keys stay
//   node world/cloudflare.mjs status | health
//   node world/cloudflare.mjs usage                  what the account used today of each of its limits
//   node world/cloudflare.mjs down --go              everything away that this tool made, and what is left
//
//   --go             without it nothing that changes anything is sent: it is only printed
//   --share <1..40>  the world's part of the account's day, in per cent (40)
//   --messages 20    Cloudflare counts 20 messages at a socket as one request: only once that is proved for
//                    this account (CLOUDFLARE.txt, THE BRAKE); until then every message is counted
//   --gun pick|deal  who says the gun of a quick 1 V 1, a player or the server; the next up or update without
//                    the word is without it (README.txt, COMPANY FOR TWO PHONES). The scripted players of that
//                    part are no Worker: they are started on a computer (CLOUDFLARE.txt)
//   --money test|off a world with every money part ON, for a test (CLOUDFLARE.txt, WITH MONEY FOR A TEST): test coins,
//                    paid rooms, cups, gifts and withdrawals that a robot answers; buying takes REAL rupees. Kept
//                    until the other word is said; a world nobody said it of has money off
//   --even-with-open-orders  with down: also while somebody may still be paying for coins (real rupees)
//   --new-gate       with up: a new address for the world, when the file with the old one is lost
//   --file <path>    where the world's address is kept (world.json in the folder .lonewolf of the home
//                    folder), one file for each world
//
// up, update and down may be sent again at any time: after one that was cut off, or while another one runs.
//
// The token: CLOUDFLARE_API_TOKEN, or a dummy where a proxy puts the real one in. The account: the only one
// the token sees, or CLOUDFLARE_ACCOUNT_ID. The token wants the rights Workers Scripts and D1 (edit) and
// Account Analytics (read), and no other. One with those rights reaches the live game too, so what this tool
// may do is only in the list below (callsOf): four Workers of fixed names and one database, the one it made
// itself. A name, an id, a setting or a statement that is not in it is refused here, before it leaves, and
// so is anything with an id of the live game in it (the wrangler.toml files have them).
import { spawnSync } from 'node:child_process';
import { createHash, randomBytes } from 'node:crypto';
import { mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import {
  DATABASE, GATEWAY_KEY, MARK, MIGRATIONS_TABLE, MONEY_BACK, MONEY_OFF, MONEY_TEST, MONEY_TEST_SETTINGS, MONEY_WAS, NEEDS, OWN_TABLES, PARTS, OWN_DOORS, SECRETS, TEST_COINS, bundle, idsIn, migrationsOf, nameOf, newKeys, settingsOf, wrongIn,
} from './cf_build.mjs';
import { ALLOWANCE, SHARE, matchCost, nothing, usedOf } from './cf_day.js';
import { saidExtras, wrongExtras } from './extras.mjs';
import { MINUTE, Stop, Usage, answered, desk, filesOf, gitOf, misfit, readWorld, saveWorld, started, wordsOf } from './machine.mjs';
import { newGate } from './vps.mjs';
import { NO_MONEY, SERVER } from './world.mjs';

const HERE = dirname(fileURLToPath(import.meta.url));
const API = 'https://api.cloudflare.com/client/v4';
const DUMMY = 'put-in-by-the-proxy';
/** What a free account may have (CLOUDFLARE.txt, THE NUMBERS). */
export const ROOM = Object.freeze({ workers: 100, databases: 10 });
const PLANNED = '00000000-0000-4000-8000-000000000000';     // (in the place of a database that is not there yet)
const HOLD_S = 180;                                         // a run that was not heard of for so long is over
const TRIES = 5;

// ------------------------------------------------------------ the statements

const CLOCK = "CAST(strftime('%s', 'now') AS INTEGER)";
/** An order of coins as this tool speaks of it: open is one that may still be paid (src/pay.js isOpen). */
const ORDER = "CASE WHEN state IN ('pending', 'failed') THEN CASE closed_at WHEN 0 THEN 'open' ELSE 'closed' END ELSE state END";
/** What the world's own database is asked and told, beside the migrations of a commit: these texts and no other. */
export const SQL = Object.freeze({
  tables: "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT GLOB '_cf_*' AND name NOT GLOB 'sqlite_*' ORDER BY name",
  applied: 'SELECT name FROM d1_migrations ORDER BY id',
  money: "SELECT v FROM config WHERE k = 'features'",
  days: 'SELECT day, v FROM world_days ORDER BY day DESC LIMIT 1',
  counts: 'SELECT (SELECT COUNT(*) FROM accounts) AS accounts, (SELECT COUNT(*) FROM match_results) AS matches',
  setup: [...OWN_TABLES, MIGRATIONS_TABLE].join(';\n'),
  moneyOff: MONEY_OFF,
  ownDoors: OWN_DOORS,
  // a world with money for a test (--money test), and back
  moneyTest: MONEY_TEST, moneyWas: MONEY_WAS, moneyBack: MONEY_BACK, testCoins: TEST_COINS,
  // what the robot operator did there, and the orders of real rupees: only to be read
  robot: `SELECT (SELECT v FROM world_kit WHERE k = 'robot') AS last, ${CLOCK} AS now, (SELECT json_group_object(state, n) FROM (SELECT state, COUNT(*) AS n FROM cups GROUP BY state)) AS cups, (SELECT COUNT(*) FROM withdrawals WHERE state = 'requested' AND created < (${CLOCK} - 180) * 1000) AS waiting`,
  orders: `SELECT json_group_object(state, n) AS orders FROM (SELECT ${ORDER} AS state, COUNT(*) AS n FROM pay_orders GROUP BY 1)`,
});
/** One run at a time: the row is this run's when it is nobody's, its own already, or of one long gone (the database's clock). */
export const hold = (run) => `INSERT INTO world_kit (k, v) VALUES ('run', '${run} ' || ${CLOCK}) ON CONFLICT (k) DO UPDATE SET v = excluded.v WHERE substr(world_kit.v, 1, 16) = '${run}' OR CAST(substr(world_kit.v, 18) AS INTEGER) < ${CLOCK} - ${HOLD_S} RETURNING v`;
export const free = (run) => `DELETE FROM world_kit WHERE k = 'run' AND substr(v, 1, 16) = '${run}'`;

const literal = (text) => text.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
const RUN = '[0-9a-f]{16}';
const RUNS = [hold, free].map((of) => new RegExp(`^${literal(of('RUN')).replaceAll('RUN', RUN)}$`));

// ------------------------------------------------------------ what the account is asked about its day

// (GraphQL. {A}: the account, {D}: today, {B}: thirty days ago. The names of the fields for the objects' time
// and rows are in none of Cloudflare's pages: each is asked alone, and where one is not known there this tool
// says so. duration: GB-seconds; activeTime: microseconds. A message at a socket that may sleep, as all of
// the live relay's and of this world's, is one of the objects' requests there)
const today = 'filter: {date_geq: "{D}", date_leq: "{D}"}';
const ASKS = {
  workers: 'workersInvocationsAdaptive(limit: 1000, filter: {datetime_geq: "{D}T00:00:00Z", datetime_leq: "{D}T23:59:59Z"}) { sum { requests } dimensions { scriptName } }',
  objects: `durableObjectsInvocationsAdaptiveGroups(limit: 1000, ${today}) { sum { requests } dimensions { date } }`,
  before: 'durableObjectsInvocationsAdaptiveGroups(limit: 1000, filter: {date_geq: "{B}", date_leq: "{D}"}) { sum { requests } dimensions { date } }',
  duration: `durableObjectsPeriodicGroups(limit: 1000, ${today}) { sum { duration } dimensions { date } }`,
  awake: `durableObjectsPeriodicGroups(limit: 1000, ${today}) { sum { activeTime } dimensions { date } }`,
  shelf: `durableObjectsPeriodicGroups(limit: 1000, ${today}) { sum { rowsRead rowsWritten } dimensions { date } }`,
  database: `d1AnalyticsAdaptiveGroups(limit: 1000, ${today}) { sum { rowsRead rowsWritten } dimensions { date } }`,
};
const askOf = (what, a, d, b) => `{ viewer { accounts(filter: {accountTag: "{A}"}) { ${ASKS[what]} } } }`.replace('{A}', a).replaceAll('{D}', d).replaceAll('{B}', b);

// ------------------------------------------------------------ the calls, and what they may carry

const ACCOUNT = /^[0-9a-f]{32}$/;
const ID = /^[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}$/;
const KEY = /^[0-9a-f]{64}$/;
const SECRET = { MATCH_TICKET_KEY: KEY, MATCH_SERVER_KEY_CF: KEY, IP_KEY: /^[A-Za-z0-9+/]{43}=$/, GATE: /^[a-z0-9]{24,40}$/ };
/** The marks on each Worker: what it is, which run put it there, and which keys and which gate it has (not what they are). */
const MARKS = { commit: /^commit-[0-9a-f]{40}$/, run: /^run-[0-9a-f]{16}$/, keys: /^keys-[0-9a-f]{16}$/, gate: /^gate-[0-9a-f]{16}$/ };
const marksOf = (part) => ['commit', 'run', ...({ api: ['keys'], match: ['keys'], front: ['gate'] }[part] ?? [])];
const CLASSES = { api: ['Day'], match: ['MatchRoomObject', 'MatchmakerObject'], relay: ['Hub'], front: [] };
const NEW = '\\?excludeScript=true&bindings_inherit=strict';

/** What one Worker may be: its one module and these settings, each with nothing of anybody else in it. */
function uploadOf(part, db) {
  const service = (name, to) => ({ type: 'service', name, service: nameOf(to) });
  const own = (name, class_name) => ({ type: 'durable_object_namespace', name, class_name });
  const day = part === 'api' ? own('DAY', 'Day') : { ...own('DAY', 'Day'), script_name: nameOf('api') };
  const base = { type: 'd1', name: 'DB', id: db };
  const setting = { type: 'plain_text', name: /^[A-Z][A-Z0-9_]{0,40}$/, text: (t) => typeof t === 'string' && t.length <= 5000 };
  const may = [day, ...{
    api: [base, service('MATCH', 'match'), setting],
    match: [base, service('API', 'api'), own('ROOM', 'MatchRoomObject'), own('MM', 'MatchmakerObject'), { type: 'plain_text', name: 'DUEL_GUN', text: /^(?:pick|deal)$/ },
      { type: 'plain_text', name: 'MATCH_MAPS', text: /^[1-9][0-9]{0,2}(?:,[1-9][0-9]{0,2})*$/ }],
    relay: [base, own('HUB', 'Hub')],
    front: [service('API', 'api'), service('RELAY', 'relay'), service('MATCH', 'match')],
  }[part], ...SECRETS[part].flatMap((name) => [{ type: 'secret_text', name, text: SECRET[name] }, { type: 'inherit', name }]),
  // (the owner's own key: it may stay, and is never sent)
  ...(part === 'api' ? [{ type: 'inherit', name: GATEWAY_KEY }] : [])];
  return {
    metadata: {
      main_module: `cf_${part}.js`,
      compatibility_date: /^20\d\d-\d\d-\d\d$/,
      bindings: (list) => Array.isArray(list) && new Set(list.map((b) => b?.name)).size === list.length && list.every((b) => may.some((s) => misfit(b, s) === '')),
      ...(CLASSES[part].length ? { exports: Object.fromEntries(CLASSES[part].map((c) => [c, { type: 'durable-object', storage: 'sqlite' }])) } : {}),
      ...(part === 'match' ? { code_update_strategy: { mode: 'deferred', max_delay: (s) => Number.isInteger(s) && s >= 0 && s <= 86400 } } : {}),
      observability: { enabled: false },
      tags: [MARK, ...marksOf(part).map((k) => MARKS[k])],
      annotations: { 'workers/message': /^the test world, commit [0-9a-f]{12}$/ },
    },
    module: (t) => typeof t === 'string' && t.length >= 1000 && t.length <= 2 * 1024 * 1024,
  };
}

/**
 * The calls this tool may make. account: the account's id, db: the id of the database of this world, once
 * each is known; mine: whether this tool made that one (before it is known, its tables may be asked for and
 * nothing more); migrations: the statements of the commit that is put there.
 */
export function callsOf({ account = null, db = null, mine = true, migrations = [] } = {}) {
  if (account === null) return [['GET', /^\/accounts\?per_page=50$/]];
  const at = `^/accounts/${account}`;
  const path = (rest) => new RegExp(`${at}${rest}$`);
  const asks = Object.keys(ASKS).map((k) => new RegExp(`^${literal(askOf(k, account, 'DAY', 'DAY')).replaceAll('DAY', '20\\d\\d-\\d\\d-\\d\\d')}$`));
  const calls = [
    ['GET', path('/workers/scripts')], ['GET', path('/workers/subdomain')], ['GET', path('/d1/database\\?per_page=100&page=\\d{1,2}')],
    ['POST', /^\/graphql$/, { query: (q) => typeof q === 'string' && asks.some((re) => re.test(q)) }],
    ['POST', path('/d1/database'), { name: DATABASE, primary_location_hint: 'apac' }],
  ];
  for (const part of PARTS) {
    const script = `/workers/scripts/${nameOf(part)}`;
    calls.push(
      ['GET', path(`${script}/script-settings`)], ['GET', path(`${script}/subdomain`)],
      ['POST', path(`${script}/subdomain`), { enabled: part === 'front' ? (v) => typeof v === 'boolean' : false, previews_enabled: false }],
      ['DELETE', path(`${script}\\?force=true`)],
    );
    // (the names of its secrets, never what they are: Cloudflare gives that to nobody)
    if (part === 'api') calls.push(['GET', path(`${script}/secrets`)]);
    if (db !== null && mine) calls.push(['PUT', path(`${script}${NEW}`), uploadOf(part, db)]);
  }
  if (db !== null && !mine) calls.push(['POST', path(`/d1/database/${db}/query`), { sql: SQL.tables }]);
  if (db !== null && mine) {
    const ours = new Set([...Object.values(SQL), ...migrations]);
    calls.push(['POST', path(`/d1/database/${db}/query`), { sql: (s) => ours.has(s) || (typeof s === 'string' && RUNS.some((re) => re.test(s))) }], ['DELETE', path(`/d1/database/${db}`)]);
  }
  return calls;
}

/**
 * What Cloudflare said, no longer than most. It ends between two words: a piece of an id, a name or an address would
 * be known by nobody any more (clean). name: the account's at workers.dev, which may stand there alone.
 */
function said(text, most, name = '') {
  const all = name ? text.replace(new RegExp(`(?<![\\w.-])${name}(?![\\w-]|\\.workers\\.dev)`, 'gi'), '<name>') : text;
  return all.length > most ? `${all.slice(0, most + 1).replace(/\S*$/, '')}...` : all;
}

/** What Cloudflare says when it says no, in plain words. name: as said() takes it. */
export function wrongOf(status, answer, name = '') {
  const list = Array.isArray(answer?.errors) ? answer.errors : [];
  const codes = list.map((e) => e?.code);
  const why = said(list.map((e) => `${e?.message ?? ''}${e?.code ? ` [${e.code}]` : ''}`).join('; '), 500, name);
  const as = (kind, text) => ({ kind, text: `${text}${why ? ` (Cloudflare: ${why})` : ''}` });
  const is = (...some) => some.some((c) => codes.includes(c));
  if (status === 429) return as('busy', 'Cloudflare asks for a pause');
  if (is(7502)) return as('there', 'a database of this name is there already');
  if (is(7406)) return as('room', 'the account has as many databases as it may have');
  if (is(10037)) return as('room', 'the account has as many Workers as it may have');
  if (is(10035)) return as('twice', 'somebody else changes the same thing at this moment: the same command again in a minute');
  if (is(10057)) return as('keys', 'a key of the world is not there any more: down --go and up again make a new world with new ones');
  if (status === 401 || status === 403 || is(9106, 9109, 10000, 10001, 7403)) return as('right', 'the token is not taken, or has not the right for this: Workers Scripts and D1 (edit), Account Analytics (read)');
  return as('other', `Cloudflare says no, HTTP ${status}`);
}

/** A path as it is said: without the account, an id and what comes after the question mark. */
const short = (path) => path.replace(/\?.*$/s, '').replace(/^\/accounts\/[^/]+/, '/accounts/<account>').replace(/\/d1\/database\/[^/]+/, '/d1/database/<id>');

/**
 * The function every request goes through: send(method, path, body) gives the answer's body. What is not one
 * of the calls is refused here, and so is anything with an id of the live game (never) or with a secret where
 * none belongs (leaks says which). A body with a module goes as a form, as wrangler sends it, any other as
 * JSON. send.fits looks the same way and sends nothing. Only what reads is asked again when the network fails.
 */
export function clientFor({ api, calls, token, never = () => [], leaks = () => '', tell = () => {}, sleep, now = Date.now, wrong = () => null }) {
  const bare = (body) => (body?.metadata?.bindings ? { ...body, metadata: { ...body.metadata, bindings: body.metadata.bindings.map((b) => (b?.type === 'secret_text' ? { ...b, text: '' } : b)) } } : body);
  const fits = (method, path, body) => {
    const no = (why) => new Stop(`refused here, nothing was sent: ${method} ${short(path)} ${why}`);
    const text = `${path}\n${JSON.stringify(body) ?? ''}`.toLowerCase();
    if (never().some((id) => text.includes(id))) throw no('with an id of the live game in it');
    const fit = calls.filter((c) => c[0] === method && c[1].test(path)).map((c) => (c[2] === undefined ? (body === undefined ? '' : 'body') : misfit(body, c[2])));
    if (!fit.length) throw no('is not one of the calls this tool may make');
    if (!fit.includes('')) throw no(`with something at ${fit[0]} that this tool may not send`);
    const leak = leaks(`${path}\n${JSON.stringify(bare(body)) ?? ''}`);
    if (leak) throw no(`with ${leak} in it`);
  };
  const formOf = ({ metadata, module }) => {
    const form = new FormData();
    form.set('metadata', JSON.stringify(metadata));
    form.set(metadata.main_module, new File([module], metadata.main_module, { type: 'application/javascript+module' }));
    return form;
  };
  const send = async (method, path, body) => {
    fits(method, path, body);
    const reads = method === 'GET' || path === '/graphql' || /^SELECT /.test(body?.sql ?? '');
    for (let n = 1; ; n++) {
      let res = null;
      let why = '';
      try {
        const form = body?.module !== undefined;
        res = await fetch(api + path, {
          method, redirect: 'error', signal: AbortSignal.timeout(2 * MINUTE), body: body === undefined ? undefined : form ? formOf(body) : JSON.stringify(body),
          headers: {
            authorization: `Bearer ${token}`, accept: 'application/json', ...(body === undefined || form ? {} : { 'content-type': 'application/json' }),
            // (the form of these calls in which what previews_enabled is not said is not switched on by itself)
            ...(path.endsWith('/subdomain') ? { 'cloudflare-workers-script-api-date': '2025-08-01' } : {}),
          },
        });
      } catch (e) {
        why = e.cause?.code ?? e.name;
      }
      const answer = res && await res.json().catch(() => null);
      if (res?.ok && answer !== null && typeof answer === 'object' && answer.success !== false) return answer;
      const again = res?.status === 429 || (reads && (!res || res.status >= 500));
      if (!again || n >= TRIES) {
        if (!res) throw new Stop(`${method} ${short(path)}: no answer (${why})${reads ? '' : ' (it may have been done all the same: the same command again is safe)'}`);
        if (res.ok && !answer) throw new Stop(`${method} ${short(path)}: an answer that does not read (no JSON). Is it Cloudflare that answers here?`);
        throw wrong(res.status, answer, method, path) ?? new Stop(`${method} ${short(path)}: HTTP ${res.status}`);
      }
      const after = res?.headers.get('retry-after');
      const wait = res?.status === 429 ? Number(after) || (Date.parse(after) - now()) / 1000 || 30 : 2 ** n;
      if (res?.status === 429) tell(`   Cloudflare asks for a pause: ${Math.ceil(wait)} s`);
      await sleep(Math.min(Math.max(wait, 1), 300) * 1000);
    }
  };
  return Object.assign(send, { fits });
}

// ------------------------------------------------------------ the commit, its Workers, the check

const inRepo = (file) => `LoneWolfArena/server/${file}`;

function commitOf(git, word, tell, go, money) {
  if (!word) throw new Usage('which commit?');
  const commit = git(['rev-parse', '--verify', '--quiet', `${word}^{commit}`]).trim();
  if (!/^[0-9a-f]{40}$/.test(commit)) throw new Stop(`git knows no commit "${word}"`);
  if (!git(['branch', '-r', '--contains', commit]).trim()) {
    const why = 'no branch of origin has this commit as far as git here knows, and only what is pushed goes into the account';
    if (go) throw new Stop(`${why}. Push it (or git fetch, if it is there already)`);
    tell(`NOTE        ${why}`);
  }
  if (!git(['show', `${commit}:${inRepo('world/cf_front.js')}`])) throw new Stop('that commit has no world/cf_front.js: it is from before this way was there');
  if (money && !git(['show', `${commit}:${inRepo('world/cf_operator.js')}`])) throw new Stop('that commit has no world/cf_operator.js: with --money test nobody would answer a withdrawal there. A newer commit, or --money off');
  return commit;
}

/**
 * The files of a commit in an empty folder, and nothing that is only on this computer: its server folder. A link
 * in the commit is refused: it would be followed here, and what stands where it leads to would be sent.
 */
export function filesFrom(commit, dir, root = join(SERVER, '..', '..')) {
  const git = (...what) => {
    const r = spawnSync('git', ['-C', root, ...what, commit, '--', ...NEEDS.map(inRepo)], { maxBuffer: 1 << 28 });
    if (r.status !== 0) throw new Stop(`git does not give the files of this commit: ${String(r.stderr ?? r.error).trim().split('\n')[0]}`);
    return r.stdout;
  };
  const links = String(git('ls-tree', '-r', '-z')).split('\0').filter((l) => l && !/^100\d{3} blob /.test(l)).map((l) => l.split('\t')[1]);
  if (links.length) throw new Stop(`that commit is not taken: ${links.slice(0, 5).join(', ')} is no file of its own, but leads to another one`);
  const out = spawnSync('tar', ['-xf', '-', '-C', dir], { input: git('archive', '--format=tar') });
  if (out.status !== 0) throw new Stop(`the files of this commit cannot be unpacked: ${String(out.stderr ?? out.error).trim().split('\n')[0]}`);
  return join(dir, 'LoneWolfArena', 'server');
}

/** What is put into the account of a commit: { server (its folder), bundles }. dir: an empty folder of this run's own. */
export async function buildOf(commit, dir) {
  const server = filesFrom(commit, dir);
  return { server, bundles: await bundle(server, join(dir, 'work')) };
}

/** What a program that is started here may know of this one's surroundings: no provider's token. */
export const childEnv = (env) => Object.fromEntries(Object.entries(env).filter(([k]) => !/^(?:CLOUDFLARE|CF|AZURE|LINODE|HOSTINGER)_/.test(k)));

/** The check as a program of its own (cf_edge.mjs: check.mjs behind Cloudflare's edge). */
export function checkOutside(file, { env, say, look = false, money = false }) {
  const r = spawnSync(process.execPath, [join(HERE, 'cf_edge.mjs'), file, ...(look ? ['--look'] : ['--wait', '180']), ...(money ? ['--money', 'test'] : [])], { encoding: 'utf8', env: childEnv(env), timeout: 6 * MINUTE });
  for (const l of `${r.stdout ?? ''}${r.stderr ?? ''}`.split('\n').filter(Boolean)) say(`   ${l}`);
  return r.status === 0;
}

// ------------------------------------------------------------ the tool

const random = () => randomBytes(8).toString('hex');
/** Which gate a front has, without saying it: 64 bits of a hash of 165 random ones. */
const gateMark = (gate) => createHash('sha256').update(`wolf-world gate ${gate}`).digest('hex').slice(0, 16);
/** A line without what Cloudflare may have said in it: a name there, an id, a mail address. */
const clean = (line) => line.replace(/[\w.-]+\.workers\.dev\b/gi, '<name>.workers.dev').replace(/\b[0-9a-f]{32}\b/gi, '<id>').replace(/[^\s@<>(),;:"']+@[^\s@<>(),;:"']+\.[a-z]{2,}/gi, '<mail>');
const number = (n) => Math.round(n).toLocaleString('en-US');
// what stands in the kept file beside the address, as this tool writes it
const KEPT = {
  commit: (v) => /^[0-9a-f]{40}$/.test(v),
  good: (v) => /^[0-9a-f]{40}$/.test(v),
  share: (v) => Number.isInteger(v) && v >= 1 && v <= SHARE,
  messages: (v) => v === 1 || v === 20,
  money: (v) => v === 'test',                               // (money off is not written down: it is how a world is)
  before: (v) => /^20\d\d-\d\d-\d\d$/.test(v?.day) && Number.isInteger(v.matches) && Object.keys(nothing()).every((k) => Number.isFinite(v.n?.[k]) && v.n[k] >= 0),
};
/** What a world used of its day, from the row it wrote: the matches that were under way with their whole cost. */
export function useOf(row) {
  const v = JSON.parse(row.v);
  const n = { ...nothing(), ...v.n };
  for (const size of v.sizes ?? []) for (const [k, more] of Object.entries(matchCost(size))) n[k] += more;
  for (const k in n) n[k] = Math.ceil(n[k]);
  return { day: row.day, n, matches: v.matches };
}
const CLOSED = 'NOTE        the world had its part of the day: as long as it is closed for that (HTTP 503, until 00:00 UTC, 05:30 in India) its check can not pass. Then: health';
const FULL = 'NOTE        what is left of the world\'s part of the day is less than one match (until 00:00 UTC, 05:30 in India): the check gets no ticket for its own ("full"), and its other lines are what counts. health plays none';
/**
 * What the day means for the check that comes after an up: CLOSED, FULL, or '' when it can play its match.
 * n: what the world used today. all: that with the matches under way played to their end.
 */
function dayFor(n, all, { share, messages }) {
  const [used, held, one] = [n, all, matchCost(2)].map((x) => usedOf({ ...nothing(), ...x }, messages));
  const over = (v) => Object.keys(ALLOWANCE).some((u) => v(u) > ALLOWANCE[u] * share / 100);
  return over((u) => used[u]) ? CLOSED : over((u) => held[u] + one[u]) ? FULL : '';
}
/** How many matches of this size still fit into what is left of a day, one after the other (used, share: in the allowance's units). */
const stillFit = (used, share, messages, size) => {
  const one = usedOf(matchCost(size), messages);
  return Math.max(0, Math.floor(Math.min(...Object.keys(ALLOWANCE).map((u) => (share[u] - used[u]) / one[u]))));
};
/** The smallest part of a day, in per cent of it, in which one match has room. */
const least = (messages) => {
  const one = usedOf(matchCost(2), messages);
  return Math.max(...Object.keys(ALLOWANCE).map((u) => Math.ceil(one[u] / ALLOWANCE[u] * 100)));
};
const UNITS = {
  requests: 'requests of Workers', objects: 'requests of their objects', gbs: 'GB-seconds of the objects', shelfRead: 'rows read by the objects', shelfWritten: 'rows written by the objects',
  dbRead: 'rows read in databases', dbWritten: 'rows written in databases',
};

/** One run: argv without node and the file's name. Everything outside is handed in; resolves to the exit code. */
export async function run(argv, {
  api = API, env = process.env, say = console.log, sleep = (ms) => new Promise((r) => setTimeout(r, ms)), now = Date.now, git = gitOf, outside = checkOutside, build = buildOf, server = SERVER,
} = {}) {
  if (api !== API && !/^http:\/\/127\.0\.0\.1:\d+$/.test(api)) throw new Stop('the token goes to Cloudflare only');
  const d = desk({ say: (l) => say(clean(l)), sleep, now });
  const { tell } = d;
  d.short = short;
  const token = (env.CLOUDFLARE_API_TOKEN ?? '').trim() || DUMMY;
  if (token !== DUMMY) d.secret(token, '<token>');
  const calls = callsOf();
  const known = { account: null, db: null, mine: false, migrations: [] };
  const know = (more) => {
    Object.assign(known, more);
    calls.splice(0, calls.length, ...callsOf(known));
  };
  let live = [];
  let name = '';                                            // (the account's at workers.dev)
  const send = clientFor({
    api, calls, token, tell, sleep, now, leaks: d.leaks, never: () => live,
    wrong: (status, answer, method, path) => {
      const w = wrongOf(status, answer, name);
      return Object.assign(new Stop(`${method} ${short(path)}: ${w.text}`), { status, ...w });
    },
  });
  const at = (rest) => `/accounts/${known.account}${rest}`;
  const get = async (path) => (await send('GET', path)).result;
  const list = (v) => {
    if (!Array.isArray(v)) throw new Stop('an answer that is not the list it should be. Is it Cloudflare that answers here?');
    return v;
  };
  const change = (method, path, body, lines) => {
    send.fits(method, path, body);
    return d.change(send, method, path, body, lines);
  };
  const rows = (answer) => list(answer.result).at(-1)?.results ?? [];
  const ask = async (sql) => rows(await send('POST', at(`/d1/database/${known.db}/query`), { sql }));
  const statement = (sql, lines) => change('POST', at(`/d1/database/${known.db}/query`), { sql }, lines);
  const id = random();                                     // this run's own mark
  let held = false;
  let o = { words: [] };
  let world = {};

  // ---- what is there
  const look = async () => {
    if (known.account === null) {
      live = idsIn(server);
      if (!live.length) throw new Stop('no wrangler.toml here has the id of the live game\'s database, and without it this tool could not refuse it');
      let account = (env.CLOUDFLARE_ACCOUNT_ID ?? '').trim().toLowerCase();
      if (!account) {
        const all = list(await get('/accounts?per_page=50'));
        if (all.length !== 1) throw new Stop(`the token ${all.length ? 'sees more than one account' : 'does not say for which account it is'}: CLOUDFLARE_ACCOUNT_ID does`);
        account = String(all[0].id);
      }
      if (!ACCOUNT.test(account)) throw new Stop('the account\'s id is not one: 32 letters of a to f and 0 to 9');
      d.hide(account, '<account>', true);
      live = live.filter((x) => x !== account);
      know({ account });
    }
    const x = { parts: {}, db: null, others: { workers: 0, databases: 0 } };
    const scripts = list(await get(at('/workers/scripts')));
    for (const s of scripts) {
      const part = PARTS.find((p) => nameOf(p) === s.id);
      if (!part) {
        x.others.workers++;
        continue;
      }
      const tags = s.tags ?? (await get(at(`/workers/scripts/${s.id}/script-settings`)))?.tags ?? [];
      x.parts[part] = { mine: tags.includes(MARK), at: String(s.modified_on ?? '').slice(0, 16).replace('T', ' ') };
      for (const [k, re] of Object.entries(MARKS)) x.parts[part][k] = tags.find((t) => re.test(t))?.slice(k.length + 1) ?? '';
    }
    let all = [];
    for (let page = 1; page < 100; page++) {
      const more = list(await get(at(`/d1/database?per_page=100&page=${page}`)));
      all = all.concat(more);
      if (more.length < 100) break;
    }
    const found = all.find((b) => b.name === DATABASE);
    x.others.databases = all.length - (found ? 1 : 0);
    if (found) {
      if (!ID.test(found.uuid ?? '') || live.includes(found.uuid)) throw new Stop(`the database ${DATABASE} has an id that this tool does not touch`);
      know({ db: found.uuid, mine: false });
      const tables = (await ask(SQL.tables)).map((r) => r.name);
      x.db = { mine: tables.includes('world_kit'), empty: tables.length === 0, tables, size: found.file_size };
      know({ mine: x.db.mine || x.db.empty });
    }
    return x;
  };
  const strange = (x) => [...PARTS.filter((p) => x.parts[p] && !x.parts[p].mine).map((p) => `the Worker ${nameOf(p)}`), ...(x.db && !x.db.mine && !x.db.empty ? [`the database ${DATABASE}`] : [])];
  const begin = async () => {
    const x = await look();
    const not = strange(x);
    if (not.length) throw new Stop(`${not.join(' and ')}: something of this name is there that this tool did not make. It is left alone`);
    const sub = (await get(at('/workers/subdomain')).catch((e) => {
      if (e.status !== 404) throw e;
      return null;
    }))?.subdomain;
    if (!/^[a-z0-9][a-z0-9-]{0,62}$/.test(sub ?? '')) throw new Stop('this account has no name at workers.dev yet: the owner gives it one in the dashboard, Workers & Pages');
    name = sub;
    x.host = `${nameOf('front')}.${sub}.workers.dev`;
    d.hide(x.host, '<the world\'s name>', true);
    return x;
  };
  const room = (x) => {
    const [workers, databases] = [x.others.workers + PARTS.length, x.others.databases + 1];
    if (workers > ROOM.workers) throw new Stop(`no room: the account has ${x.others.workers} other Workers, a free one may have ${ROOM.workers}, and the world wants ${PARTS.length}`);
    if (databases > ROOM.databases) throw new Stop(`no room: the account has ${x.others.databases} other databases, a free one may have ${ROOM.databases}, and the world wants one`);
    tell(`OK          the account: ${x.others.workers} other Workers and ${x.others.databases} other databases; with the world ${workers} of ${ROOM.workers} and ${databases} of ${ROOM.databases}. It takes no cron trigger`);
  };
  const files = () => o.file ?? 'world.json and world.url in the folder .lonewolf of your home folder';
  const kept = () => {
    const w = readWorld(o);
    const stray = w.provider === 'cloudflare' ? Object.keys(KEPT).filter((k) => w[k] !== undefined && !KEPT[k](w[k])) : [];
    if (stray.length && !['status', 'health', 'down'].includes(o.command)) throw new Stop(`the file with the world's address is not as this tool wrote it: ${stray.join(', ')}. Put that right, or take it out of the file`);
    // (these three go on without it. before null: what was used is not known, which is not the same as nothing)
    return { ...w, ...Object.fromEntries(stray.map((k) => [k, k === 'before' ? null : undefined])) };
  };
  const keep = (w) => {
    world = { provider: 'cloudflare', ...w };
    d.secret(world.gate, '<gate>');
    saveWorld(o, world);
  };

  // ---- the day, which is one for the account however often a world is taken down and put up on it
  const today = () => new Date(now()).toISOString().slice(0, 10);
  const from = async (what) => {
    const answer = await send('POST', '/graphql', { query: askOf(what, known.account, today(), new Date(now() - 30 * 86400000).toISOString().slice(0, 10)) }).catch((e) => {
      if (!(e instanceof Stop)) throw e;
      return { errors: [{ message: e.message }] };
    });
    const got = answer.data?.viewer?.accounts?.[0];
    if (answer.errors?.length || !got) return { no: said(String(answer.errors?.[0]?.message ?? 'no answer to that'), 160, name) };
    return { got: Object.values(got)[0] ?? [] };
  };
  const sum = ({ got, no }, field, count = () => true) => (no ? { no } : { n: got.filter(count).reduce((s, g) => s + Number(g.sum?.[field] ?? 0), 0) });
  const rowOf = async (x) => {
    const [row] = x.db?.mine && x.db.tables.includes('world_days') ? await ask(SQL.days) : [];
    return row?.day === today() ? row : null;
  };
  let front = null;
  /** What a world that is not there any more used today (null: nothing, or the one that is there counts it itself). */
  const before = async (x) => {
    if (x.parts.api) return world.before?.day === today() ? world.before : null;
    const row = await rowOf(x);
    if (row) return useOf(row);
    if (world.before?.day === today()) return world.before;
    const first = front === null;
    front ??= sum(await from('workers'), 'requests', (g) => g.dimensions?.scriptName === nameOf('front'));
    const { n, no } = front;
    if (n > 0) throw new Stop('a world was up in this account today already, and what it used of the day is in the file of the computer that took it down, not here: up from there, or after 00:00 UTC (05:30 in India)');
    if (no && first) tell(`NOTE        whether a world was up here today already is not said (${no}). If one was, and not from this computer: wait until 00:00 UTC`);
    return null;
  };

  /**
   * Whether this world's part of a day has room beside the busiest day of the account: the brake holds this
   * world, and what the live game uses is not in its hands. (The smallest of the limits: the others are in usage.)
   */
  const crowd = async (share, messages) => {
    const { got, no } = await from('before');
    if (no) return tell(`NOTE        how many requests of objects on a busy day the account has is not said (${no}): the part of this world may be more than is left`);
    const { n, date } = got.reduce((a, g) => (Number(g.sum.requests) > a.n ? { n: Number(g.sum.requests), date: g.dimensions.date } : a), { n: 0, date: '' });
    const had = `requests of objects on the busiest of the last 30 days: ${number(n)}${date ? `, on ${date}` : ''} (with this world's own, if it was there)`;
    if (messages !== 1) return tell(`   ${had}, each message counted as one`);
    const all = ALLOWANCE.objects;
    const left = Math.floor((all - n) / all * 100);
    const beside = `beside that the ${number(all * share / 100)} of this world have`;
    if (left >= share) return tell(`OK          ${had}; ${beside} room in the ${number(all)} of a day`);
    if (n > all) return tell(`NOTE        ${had}, which is more than the ${number(all)} of a free day. Did the live game's relay work on that day until 00:00 UTC? Then Cloudflare counts twenty messages as one (--messages 20). Did it stop? Then this world has no room here`);
    return tell(`NOTE        ${had}; ${beside} no room in the ${number(all)} of a day: ${left >= least(messages) ? `--share ${left} has` : 'not even one match a day has'}`);
  };
  /** Whether the world has money for a test after this run: as said now, else as before. */
  const money = () => (o.money ?? world.money) === 'test';
  /** Whether wa-api has the gateway's key, which the owner puts in by hand: its name is asked for, and nothing else is ever known of it. */
  const gateway = async (x) => Boolean(x.parts.api?.mine) && list(await get(at(`/workers/scripts/${nameOf('api')}/secrets`))).some((v) => v?.name === GATEWAY_KEY);
  const WHERE = `the dashboard, Workers & Pages > ${nameOf('api')} > Settings > Variables and Secrets, a Secret with the name ${GATEWAY_KEY}`;

  /** How the world counts its day after this run: as said now, else as before. */
  const counts = () => [Number(o.share ?? world.share ?? SHARE), Number(o.messages ?? world.messages ?? 1)];

  // ---- one run at a time
  const holds = async () => {
    if (!d.go) return;
    if (!(await ask(hold(id))).length) {
      throw new Stop(held ? 'another run of this tool has taken over: this one stops here. Look with status when that one is done' : `another run of this tool is at work, or was cut off less than ${HOLD_S / 60} minutes ago: the same command again in ${HOLD_S / 60} minutes`);
    }
    held = true;
  };
  const release = async () => {
    if (!held) return;
    held = false;
    await send('POST', at(`/d1/database/${known.db}/query`), { sql: free(id) }).catch(() => {});
  };

  // ---- what is put there
  const made = async (commit, dir) => {
    tell(`the four Workers of commit ${commit.slice(0, 12)} are bundled here: that takes a minute`);
    let b;
    try {
      b = await build(commit, dir);
    } catch (e) {
      throw e instanceof Stop ? e : new Stop(e.message);
    }
    live = [...new Set([...live, ...idsIn(b.server)])].filter((x) => x !== known.account);
    for (const p of PARTS) {
      const bad = wrongIn(p, b.bundles[p], live);
      if (bad.length) throw new Stop(`the bundle of ${nameOf(p)} is not what it should be: ${bad.join('; ')}`);
    }
    tell(`OK          the bundles: ${PARTS.map((p) => `${p} ${Math.ceil(b.bundles[p].text.length / 1024)} KB`).join(', ')}; in each only the modules that belong there, and no id and no key`);
    return b;
  };

  const database = async (x, migrations) => {
    if (!x.db) {
      const r = await change('POST', at('/d1/database'), { name: DATABASE, primary_location_hint: 'apac' }, [`the world's own database ${DATABASE}, in Asia-Pacific (as near to India as Cloudflare has room)`]).catch((e) => {
        if (e.kind !== 'there') throw e;                    // (another run was quicker)
        return null;
      });
      const uuid = r?.result?.uuid ?? (d.go ? list(await get(at('/d1/database?per_page=100&page=1'))).find((b) => b.name === DATABASE)?.uuid : PLANNED);
      if (!ID.test(uuid ?? '')) throw new Stop('Cloudflare\'s answer has no id for the new database: the same command again looks for it');
      know({ db: uuid, mine: true, migrations });
    } else know({ migrations });
    await statement(SQL.setup, ['the tool\'s own tables, where they are not there yet']);
    await holds();
    const there = d.go || x.db?.tables.includes('d1_migrations') ? (await ask(SQL.applied)).map((r) => r.name) : [];
    const names = migrations.map((text) => /VALUES \('(\d{4}_\w+\.sql)'\);$/.exec(text)[1]);
    const ahead = there.filter((n) => !names.includes(n)).length;
    if (ahead) tell(`NOTE        the database has ${ahead} migrations that this commit does not know: they stay (none is ever taken back)`);
    const missing = migrations.filter((_, i) => !there.includes(names[i]));
    if (missing.length) {
      missing.forEach((sql) => send.fits('POST', at(`/d1/database/${known.db}/query`), { sql }));
      tell(`${d.go ? 'SEND' : 'WOULD SEND'}  POST ${short(at(`/d1/database/${known.db}/query`))}`);
      tell(`            ${missing.length} migrations in their order, one by one`);
      if (d.go) for (const sql of missing) await send('POST', at(`/d1/database/${known.db}/query`), { sql });
    }
    // (a world with money for a test keeps it on over an update; one that gets it has it off until its new Workers are there)
    const was = Boolean(x.db?.tables.includes('config')) && Number((await ask(SQL.moneyWas))[0]?.n) > 0;
    if (!was || !money()) {
      await statement(SQL.moneyOff, ['money off: no buying, no withdrawing, no gift, no paid room, before anything answers']);
      if (was) await statement(SQL.moneyBack, ['what else was set for the test of money is as in the game again (cups off); the coins stay']);
    }
    await statement(SQL.ownDoors, ['each room only for who has a seat in it: its address carries a pass; and the relay gives a phone only its own lines']);
    if (d.go && was && money()) tell(`OK          the database: ${names.length} migrations, money on for a test, as it was`);
    else if (d.go) {
      const v = (await ask(SQL.money))[0]?.v;
      if (v !== JSON.stringify(NO_MONEY)) throw new Stop('the database does not say that money is off: nothing more is put there');
      tell(`OK          the database: ${names.length} migrations, money off`);
    }
  };

  /** Money on for a test: once the Workers are there that answer for it. */
  const moneyOn = async () => {
    await statement(SQL.moneyTest, ['money on FOR A TEST: buying (1 and 10 rupees, real ones), paid rooms, cups free and with an entry, gifts, withdrawals (nothing is paid out)']);
    await statement(SQL.testCoins, ['test coins for every account that was there before, once']);
    if (!d.go) return;
    if ((await ask(SQL.money))[0]?.v !== JSON.stringify(MONEY_TEST_SETTINGS.features)) throw new Stop('the database does not say that money is on for a test: the same command again');
    tell('OK          money is on for a test');
  };

  const address = async (part, there, on) => {
    const now = there ? await get(at(`/workers/scripts/${nameOf(part)}/subdomain`)) : null;
    if (now && now.enabled === on && now.previews_enabled === false) return;
    await change('POST', at(`/workers/scripts/${nameOf(part)}/subdomain`), { enabled: on, previews_enabled: false }, [on ? 'the one address of the world is opened; no preview address' : 'no address of its own, and no preview address']);
    const then = d.go ? await get(at(`/workers/scripts/${nameOf(part)}/subdomain`)) : null;
    if (then && (then.enabled !== on || then.previews_enabled !== false)) throw new Stop(`${nameOf(part)} ${on ? 'has no address' : 'still has an address'} after it was told: look at it in the dashboard, Workers & Pages`);
  };

  const workers = async (x, commit, b, gate) => {
    // (the keys stay while wa-api and the match server have the same ones; else both get new ones)
    const same = Boolean(x.parts.api?.keys) && x.parts.api.keys === x.parts.match?.keys;
    const keys = same ? null : newKeys();
    for (const v of Object.values(keys ?? {})) d.secret(v, '<key>');
    const marks = { commit, run: id, keys: same ? x.parts.api.keys : random(), gate: gateMark(gate) };
    const kept = x.parts.front?.gate === marks.gate;
    const key = await gateway(x);
    const put = async (part, more = {}) => {
      await holds();
      const metadata = settingsOf(part, {
        server: b.server, database: known.db, origin: `https://${x.host}`, gate: kept ? null : gate, keys, share: world.share, messages: world.messages, before: world.before, gun: o.gun, money: world.money, gateway: key,
        note: `the test world, commit ${commit.slice(0, 12)}`, marks: marksOf(part).map((k) => `${k}-${marks[k]}`), ...more,
      });
      const secrets = metadata.bindings.filter((v) => v.type === 'secret_text').length;
      const stay = metadata.bindings.filter((v) => v.type === 'inherit').length;
      await change('PUT', at(`/workers/scripts/${nameOf(part)}?excludeScript=true&bindings_inherit=strict`), { metadata, module: b.bundles[part].text }, [
        `${nameOf(part)}${x.parts[part] ? '' : ', new'}: ${metadata.bindings.filter((v) => v.type !== 'secret_text' && v.type !== 'inherit').map((v) => v.name).join(', ')}${secrets ? `; ${secrets} new secret${secrets > 1 ? 's' : ''}` : ''}${stay ? `; ${stay} secret${stay > 1 ? 's' : ''} stay${stay > 1 ? '' : 's'}` : ''}`,
      ]);
      if (part !== 'front') await address(part, d.go || x.parts[part], false);
    };
    // (these two name each other, and neither may name one that is not there: the first of them goes twice)
    if (!x.parts.match) await put('api', { without: 'match' });
    else await put('api');
    await put('match');
    if (!x.parts.match) await put('api', { keys: null });
    await put('relay');
    await put('front');
    if (world.money) await moneyOn();
    await address('front', d.go || x.parts.front, true);
    if (world.money && !key) tell(`NOTE        buying answers "soon" until the owner puts the gateway's key in: ${WHERE}`);
  };

  // gateOf(x): the gate for the world that is there, or why there can not be one. It is asked before anything
  // is made, and again when this run is the only one: another one may have been here in between.
  const lay = async (commit, gateOf) => {
    let note = '';
    tell(money() ? 'MONEY       ON FOR A TEST: buying with REAL rupees (1 or 10), test coins, paid rooms, cups, gifts, withdrawals that are never paid out' : 'MONEY       off: no buying, no withdrawing, no gift, no paid room, no cup');
    let x = await begin();
    room(x);
    gateOf(x);
    await before(x);
    await crowd(...counts());
    const dir = mkdtempSync(join(tmpdir(), 'wolf-world-'));
    try {
      const b = await made(commit, dir);
      await database(x, migrationsOf(b.server).map(([, sql]) => sql));
      if (d.go) {
        x = await begin();
        world = kept();
      }
      const gate = gateOf(x);
      const [share, messages] = counts();
      const next = { ...world, gate, host: x.host, url: `https://${x.host}/${gate}`, commit, before: await before(x) ?? undefined, share, messages, money: money() ? 'test' : undefined };
      if (next.before) tell(`NOTE        a world was up here today already: what it used of the day stays counted (${number(usedOf(next.before.n, next.messages).objects)} requests of objects)`);
      const day = x.parts.api ? await rowOf(x) : null;
      const v = day && JSON.parse(day.v);
      if (v?.under) tell(`NOTE        ${v.under} match${v.under > 1 ? 'es are' : ' is'} under way: the phones in it may lose their line for some seconds when the Workers are changed`);
      const all = day ? useOf(day).n : next.before?.n;
      note = all ? dayFor(v?.n ?? all, all, next) : '';
      d.secret(gate, '<gate>');
      if (d.go) keep(next);
      else world = next;
      await workers(x, commit, b, gate);
      if (!d.go) return tell('nothing was sent that changes anything (--go sends it)');
      const y = await look();
      if (PARTS.some((p) => y.parts[p]?.run !== id)) throw new Stop('another run of this tool was at work at the same time: the same command once more, alone');
    } catch (e) {
      if (held) tell('NOTE        what is there so far stays there: the same command again goes on from it');
      throw e;
    } finally {
      await release();
      rmSync(dir, { recursive: true, force: true });
    }
    if (note) tell(note);
    const back = world.good && world.good !== commit ? `; update ${world.good.slice(0, 12)} --go brings back what ran before` : '';
    tell('OK          the four Workers. The world\'s check, from here:');
    if (!await outside(filesOf(o).url, { env, say: tell, money: money() })) {
      throw new Stop(note ? 'the check did not pass, and the note above may be all of the reason: look at its lines, and send the same command again after 00:00 UTC'
        : `the world is not good: see above. Again in a minute with health; the same command again is safe${back}`);
    }
    // (the file is written again only when it is still about this: the check took its time)
    const is = readWorld(o);
    if (is.gate === world.gate && is.commit === commit) keep({ ...is, good: commit });
    tell(`THE WORLD IS UP. Its address is in ${files()}`);
    for (const l of saidExtras(o)) tell(l);
  };

  const nobody = () => new Stop('there is no world in this account: up <commit>');
  const dayLines = (row) => {
    const v = JSON.parse(row.v);
    const used = usedOf(v.n, v.ratio);
    const when = new Date(v.at).toISOString().slice(11, 16);
    tell(`   the day ${row.day}, as it was at ${when} UTC: ${v.over ? 'its part is used up, closed until 00:00 UTC' : v.open ? 'open' : 'the matches under way hold the rest of it'}; ${v.matches} matches begun, ${v.under} under way${v.most ? `, one of ${v.most} still fits` : v.over ? '' : ', no other one fits'}`);
    for (const u of Object.keys(UNITS)) tell(`      ${UNITS[u].padEnd(30)} ${number(used[u]).padStart(10)} of ${number(v.share[u])}`);
    if (v.ratio !== 1) tell(`      (${v.ratio} messages at a socket counted as one request)`);
    if (v.turned > 0) tell(`      (besides, ${number(v.turned)} request${v.turned > 1 ? 's were' : ' was'} turned away at the front: no right way in, or too many from one caller. They close nothing)`);
  };

  /** How many matches of 1 v 1 still fit today, in plain words. */
  const fitLine = (row) => {
    const [share, messages] = counts();
    const whole = Object.fromEntries(Object.entries(ALLOWANCE).map(([u, v]) => [u, v * share / 100]));
    const v = row?.day === today() ? JSON.parse(row.v) : null;
    const n = v?.over ? 0 : v ? stillFit(usedOf(useOf(row).n, v.ratio), v.share, v.ratio, 2) : stillFit(usedOf(nothing(), 1), whole, messages, 2);
    tell(`   TODAY: ${n === 0 ? 'no match of 1 v 1 fits any more' : `${number(n)} more match${n > 1 ? 'es' : ''} of 1 v 1 fit${n > 1 ? '' : 's'}, when nothing else is played`} (until 00:00 UTC, 05:30 in India)`);
  };

  const told = (json, words = {}) => Object.entries(JSON.parse(json ?? '{}')).map(([k, n]) => `${number(n)} ${words[k] ?? k}`).join(', ') || 'none';
  const ordersOf = async (x) => (x.db?.mine && x.db.tables.includes('pay_orders') ? (await ask(SQL.orders))[0]?.orders : null);
  /** What the robot operator of a world with money for a test did, and what waits for it. */
  const robotLines = async (x) => {
    if (!['world_kit', 'cups', 'withdrawals'].every((t) => x.db.tables.includes(t))) return;
    const [r] = await ask(SQL.robot);
    const min = Math.floor((Number(r.now) * 1000 - Number(r.last)) / MINUTE);
    tell(`   the robot: ${r.last === null ? 'has not worked yet' : `last at work ${min < 1 ? 'within the last minute' : `${number(min)} minute${min > 1 ? 's' : ''} ago`}`} (it works every minute, and rests when nobody was there for ten)`);
    tell(`   cups: ${told(r.cups, { open: 'open', set: 'about to begin', run: 'under way', done: 'over and not paid yet', paid: 'over and paid', off: 'called off' })}`);
    tell(`   withdrawals that wait for more than 3 minutes: ${number(r.waiting)}`);
    tell(`   orders of coins (real rupees): ${told(await ordersOf(x))}`);
  };

  // ---- the commands
  const commands = {
    plan: async () => {
      d.go = false;
      await commands.up();
    },
    up: async () => {
      const commit = commitOf(git, o.words[0], tell, d.go, money());
      const fresh = newGate();
      await lay(commit, (x) => {
        if (o['new-gate']) return fresh;
        if (x.parts.front) {
          if (!world.gate) throw new Stop('the file with the world\'s address is not here, and Cloudflare gives a secret back to nobody: up <commit> --new-gate --go gives the world a new one (the test app has to be built again)');
          if (x.parts.front.gate !== gateMark(world.gate)) throw new Stop('the file here has another address than the world in the account: bring the right file here, or --new-gate gives the world a new one (the test app has to be built again)');
        }
        return world.gate ?? fresh;
      });
    },
    update: async () => {
      if (o['new-gate']) throw new Usage('--new-gate goes with up: update keeps the address');
      const commit = commitOf(git, o.words[0], tell, d.go, money());
      await lay(commit, (x) => {
        if (!PARTS.some((p) => x.parts[p])) throw nobody();
        if (!x.db || PARTS.some((p) => !x.parts[p])) throw new Stop('the world is not whole (an up was cut off?): up <commit> --go');
        if (!world.gate || x.parts.front.gate !== gateMark(world.gate)) throw new Stop('the file with this world\'s address is not here: update keeps the address, and cannot look at a world whose address it does not know. up <commit> --new-gate --go gives it a new one');
        return world.gate;
      });
    },
    status: async () => {
      const x = await look();
      if (!PARTS.some((p) => x.parts[p]) && !x.db) throw nobody();
      let good = Boolean(x.db?.mine);
      for (const p of PARTS) {
        const it = x.parts[p];
        const a = it ? await get(at(`/workers/scripts/${nameOf(p)}/subdomain`)) : null;
        const open = Boolean(a?.enabled || a?.previews_enabled);
        good &&= Boolean(it?.mine) && it.run === x.parts.front?.run && open === (p === 'front') && a.previews_enabled === false;
        tell(`   ${nameOf(p).padEnd(18)} ${!it ? 'is not there' : !it.mine ? 'was not made by this tool' : `commit ${it.commit.slice(0, 12)}, since ${it.at} UTC, ${open ? 'has the address' : 'no address of its own'}`}`);
      }
      if (x.parts.api?.mine) tell(`   the gateway's key ${GATEWAY_KEY}: ${await gateway(x) ? 'is there, and stays there over an update' : `not there (only a world with money for a test wants it). The owner puts it in by hand: ${WHERE}`}`);
      if (!x.db) tell(`   ${DATABASE.padEnd(18)} the database is not there`);
      else if (!x.db.tables.includes('match_results') || !x.db.mine) tell(`   ${DATABASE.padEnd(18)} the database is there, and not as it should be`);
      else {
        const on = x.db.tables.includes('config') && Number((await ask(SQL.moneyWas))[0]?.n) > 0;
        if (x.db.tables.includes('config')) tell(on ? '   money: ON FOR A TEST (update <commit> --money off --go takes it back)' : '   money: off');
        if (on) await robotLines(x);
        const [c] = await ask(SQL.counts);
        tell(`   ${DATABASE.padEnd(18)} the database: ${number(c.accounts)} test accounts, ${number(c.matches)} matches${x.db.size ? `, ${(x.db.size / 1e6).toFixed(1)} MB` : ''}`);
        const [day] = await ask(SQL.days);
        if (day) dayLines(day);
        else tell('   nobody has played yet');
        fitLine(day);
      }
      tell(good ? 'OK          the world is whole' : 'NOT WHOLE   up <commit> --go makes it so');
      return good;
    },
    health: async () => {
      const x = await begin();
      if (!x.parts.front) throw nobody();
      if (!world.gate) throw new Stop('the file with the world\'s address is not here: up <commit> --new-gate --go gives the world a new one');
      if (world.url !== `https://${x.host}/${world.gate}`) throw new Stop('the file here is about a world at another address than the one in this account: bring the right one here (--file), or up <commit> --go writes this one\'s into it');
      const row = await rowOf(x);
      if (row && JSON.parse(row.v).over) tell(CLOSED);
      const yes = await outside(filesOf(o).json, { env, say: tell, look: true, money: money() });
      tell(yes ? 'OK          it answers from outside' : 'NOT GOOD    it does not answer from outside');
      return yes;
    },
    usage: async () => {
      const x = await look();
      const inner = PARTS.filter((p) => p !== 'front').map(nameOf);
      const [workers, objects, shelf, base] = [await from('workers'), await from('objects'), await from('shelf'), await from('database')];
      let time = sum(await from('duration'), 'duration');
      if (time.no) {
        const awake = sum(await from('awake'), 'activeTime');
        if (!awake.no) time = { n: awake.n / 1e6 * 0.128 };
      }
      const used = {
        // (a call from Worker to Worker is in these numbers and not in the allowance)
        requests: sum(workers, 'requests', (g) => !inner.includes(g.dimensions?.scriptName)), objects: sum(objects, 'requests'), gbs: time,
        shelfRead: sum(shelf, 'rowsRead'), shelfWritten: sum(shelf, 'rowsWritten'), dbRead: sum(base, 'rowsRead'), dbWritten: sum(base, 'rowsWritten'),
      };
      tell(`the whole account on ${today()} (UTC, until 05:30 in India), the live game and everything else with it, of what a free one has a day:`);
      for (const u of Object.keys(UNITS)) {
        const v = used[u];
        tell(`   ${UNITS[u].padEnd(30)} ${v.no ? `not said (${v.no})` : `${number(v.n).padStart(10)} of ${number(ALLOWANCE[u])}${v.n >= ALLOWANCE[u] / 2 ? '   MORE THAN HALF' : ''}`}`);
      }
      tell('   (Cloudflare\'s own count, some minutes late; in it each message at an object\'s socket is one request)');
      await crowd(...counts());
      const [last] = x.db?.mine && x.db.tables.includes('world_days') ? await ask(SQL.days) : [];
      if (last) dayLines(last);
      return Object.values(used).some((v) => !v.no);
    },
    down: async () => {
      const x = await look();
      const alone = strange(x);
      const mine = ['front', 'relay', 'match', 'api'].filter((p) => x.parts[p]?.mine);   // (the address first)
      const base = x.db && (x.db.mine || x.db.empty);
      for (const s of alone) tell(`LEFT ALONE  ${s}: this tool did not make it`);
      if (!mine.length && !base) tell('there is nothing of the world in this account');
      else if (!d.go) tell('the world and all it keeps: the test accounts, the matches, the keys. An up after it has the same address, as long as the kept file is here');
      const { under } = JSON.parse((await rowOf(x))?.v ?? '{}');
      if (under) tell(`NOTE        ${under > 1 ? `${under} matches are under way: they end with the world, and nobody wins them` : '1 match is under way: it ends with the world, and nobody wins it'}`);
      const orders = JSON.parse(await ordersOf(x) ?? '{}');
      if (Object.keys(orders).length) tell(`NOTE        orders of coins for real rupees: ${number(orders.paid ?? 0)} paid, ${number(orders.open ?? 0)} open. All that is known of them here goes with the database`);
      if (orders.open && !o['even-with-open-orders']) {
        const why = 'an open one may still be paid, and then nobody could give the coins any more. It ends by itself within a day, while somebody plays here';
        if (d.go) throw new Stop(`nothing was taken away: ${why}. After that the same command again, or now with --even-with-open-orders`);
        tell(`NOTE        with --go this stops as long as one is open: ${why} (--even-with-open-orders does it all the same)`);
      }
      if (await gateway(x).catch(() => false)) tell(`NOTE        the gateway's key goes with ${nameOf('api')}: after the next up the owner puts it in again (${WHERE})`);
      try {
        if (x.db?.mine) await holds();
        if (d.go && world.gate && x.db?.mine) {
          // (the day goes on: an up before 00:00 UTC starts with what this world used)
          const row = await rowOf(x);
          const none = world.before === null ? undefined : { day: today(), n: nothing(), matches: 0 };
          keep({ ...world, before: row ? useOf(row) : world.before?.day === today() ? world.before : none });
        }
        for (const p of mine) {
          if (await change('DELETE', at(`/workers/scripts/${nameOf(p)}?force=true`), undefined, [`the Worker ${nameOf(p)}${CLASSES[p].length ? ' and all its objects keep' : ', and with it the address'}`])) tell(`OK          ${nameOf(p)}: gone`);
        }
        if (base && await change('DELETE', at(`/d1/database/${known.db}`), undefined, [`the database ${DATABASE}, with everything in it`])) {
          held = false;                                     // (the row went with it)
          tell(`OK          the database ${DATABASE}: gone`);
        }
      } finally {
        await release();
      }
      if (!d.go) return true;
      const y = await look();
      if (PARTS.some((p) => y.parts[p]?.mine) || (y.db && (y.db.mine || y.db.empty))) throw new Stop('something of the world is still there: the same command again');
      tell(alone.length ? 'NOTHING THAT THIS TOOL MADE IS IN THE ACCOUNT ANY MORE' : 'NOTHING OF THE WORLD IS IN THE ACCOUNT ANY MORE');
      tell(`LEFT        ${y.others.workers} other Workers and ${y.others.databases} other databases, which this tool never touched; what the world used today, which counts until 00:00 UTC; and here ${world.gate ? 'the file with its address, which also remembers that' : 'nothing: an up before then would not know it, so not before then'}`);
      return true;
    },
  };

  return answered('cloudflare.mjs', commands, d, (l) => say(clean(d.veil(l))), async () => {
    o = wordsOf(argv, ['go', 'new-gate', 'fill', 'even-with-open-orders'], ['share', 'messages', 'file', 'gun', 'money']);
    d.go = o.go;
    if (!Object.hasOwn(commands, o.command ?? '')) throw new Usage(o.command ? `what is ${o.command}?` : 'what shall it do?');
    if (o.share !== undefined && !(/^\d{1,2}$/.test(o.share) && Number(o.share) >= 1 && Number(o.share) <= SHARE)) throw new Usage(`--share needs a number from 1 to ${SHARE}`);
    if (o.messages !== undefined && !/^(?:1|20)$/.test(o.messages)) throw new Usage('--messages is 1 or 20');
    if ((o.share ?? o.messages) !== undefined && !['plan', 'up', 'update'].includes(o.command)) throw new Usage('--share and --messages go with up and update');
    if (o['even-with-open-orders'] && o.command !== 'down') throw new Usage('--even-with-open-orders goes with down');
    if (o.money !== undefined && !/^(?:test|off)$/.test(o.money)) throw new Usage('--money is test or off');
    if (o.money !== undefined && !['plan', 'up', 'update'].includes(o.command)) throw new Usage('--money goes with up and update');
    if (o.fill) throw new Usage('--fill is for a machine. Beside this world the scripted players are started on a computer with an open network: node match/load/fill.mjs (CLOUDFLARE.txt, TWO PHONES AND SIX SCRIPTED PLAYERS)');
    if (wrongExtras(o)) throw new Usage(wrongExtras(o));
    world = kept();
    const [share, messages] = counts();
    if (['plan', 'up', 'update'].includes(o.command) && share < least(messages)) {
      throw new Usage(`--share ${share} holds not one match a day ${messages === 1 ? 'while every message is counted' : 'with twenty messages as one'}: it takes ${least(messages)} at least`);
    }
    if (world.gate && world.provider !== 'cloudflare') throw new Stop('the kept file is about a world at another provider. Give this one a file of its own with --file, or move the old one away when that world is gone');
    d.secret(world.gate, '<gate>');
    if (world.host) d.hide(world.host, '<the world\'s name>', true);
    return commands[o.command]();
  });
}

await started(import.meta.url, run);
