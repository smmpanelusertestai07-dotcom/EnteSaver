// online lane, tests only: LoneWolfArena/Unity/Goldens/Match/local_match.mjs. THE LOCAL MATCH STACK: the game's own
// servers, run on this machine for the Unity client's end-to-end tests (and by hand, for a match in the Editor):
//   - wa-api (LoneWolfArena/server/src: the Worker's own fetch, every route as deployed) over node:http, with the
//     database the server's own tests use (server/test/helpers.mjs makeEnv: every migration on node:sqlite, in memory,
//     test mode), and
//   - the match server's Node host (LoneWolfArena/server/match/src/node: NodeHost, its matchmaker and rooms, the saves
//     in memory), which wa-api asks for seats (MATCH_NODE_URL) and which reports its results to that wa-api.
// Both listen on 127.0.0.1 only, on ports the system picks; the two secrets (MATCH_TICKET_KEY, MATCH_SERVER_KEY) are
// made at random for each run and never leave the process. Nothing here talks to anything but 127.0.0.1: no live
// server, no npm package (wa-api and the hosts need only node 22's own modules). Imports the server's code by relative
// path, as Goldens/Server/check_wa1.mjs does.
//
//   node LoneWolfArena/Unity/Goldens/Match/local_match.mjs [<api port> [<match port>]]
//
// (the ports: 0, the default, lets the system pick; the PlayMode test of the TeamArenaNet scene, which a Unity slot runs
// without the server's code beside it, looks for the stack's wa-api at 47850, the online lane's mock port (Tools/AGENTS.txt),
// with the match host on a port the system picks (wa-api's seats name it): `local_match.mjs 47850 0`, as
// TeamArenaNetSceneTests' head says)
// prints one line once both listen, then runs until its stdin closes (the test that started it ends) or SIGINT/SIGTERM:
//   local_match: api http://127.0.0.1:<port> match http://127.0.0.1:<port>
// The game asks wa-api at the api address (LW_SERVER_URL, read by ServerApi in the Editor and under dotnet only: never in
// a phone's build), and wa-api's seats send it to ws://127.0.0.1:<port>/v1/match/<room> (MatchSocket.AllowLocalWs).
//
// Besides wa-api's own routes, the tests' calls (under /local/, which wa-api does not have):
//   POST /local/seats {mode, n}   n accounts of the stack's own (keys made here, each hello'd as the game does, from an
//                                 address of its own) ask POST /v1/match/ticket for a quick match of `mode`, each with a
//                                 q of its own, again after retry_ms, until each has its seat: {seats: [{room, slot,
//                                 team, mode, url, ticket, account}]} (the tickets as wa-api signed them: THE LOCAL TICKET
//                                 SIGNER is wa-api itself)
//   GET  /local/room?id=<room>    the room on the Node host as it is now: {phase, finished, players: [{slot, team,
//                                 account, joined, left, ready, here, counts}]} (counts: the room's TIMING counts of the
//                                 player's ticks: missing, late, duplicate, early, impossible, dropped)
//   GET  /local/report            what the host reported to wa-api: {results: [{room, report, host, mode, reason, winner,
//                                 players}], actions: [{account, reason, level}]} (a ban or a kick for cheating is an
//                                 action)
//   POST /local/hurt {room, slot, damage, by?}   [sp-e2e] the room's own damage on a fighter, as a gun's hit on the body
//                                 by the fighter of slot `by` (none: nobody's): combat.js takeDamage, so the room's rules
//                                 decide (a team match knocks while a teammate is up, else out; a knocked one loses knock
//                                 HP, out at 0; nothing to a teammate of `by`); for the tests that need a knock, a revive,
//                                 a bleed-out or a side wiped without aiming: {dealt, hp, knock_hp, knocked, alive, phase}
//   POST /local/coins {account, coins}   [sp-e2e] coins for an account the game's own hello made, as a paid coin order
//                                 leaves them (server/test/helpers.mjs bought: the balance and a 'buy' ledger row; no
//                                 order, no payment): {coins, win_coins} its wallets now (404 for an account not made
//                                 yet); for the paid rooms' tests (entry fees and prizes with coins nobody paid for)
import { randomBytes } from 'node:crypto';
import { createServer } from 'node:http';
import * as C from '../../../server/match/src/core/combat.js';     // [sp-e2e] (/local/hurt)
import worker from '../../../server/src/index.js';
import { bought, makeEnv, players, post } from '../../../server/test/helpers.mjs';     // [sp-e2e] bought (/local/coins)
import { PROTO } from '../../../server/match/src/core/codec.js';
import { NUMBERS_V } from '../../../server/match/src/core/gen/weapons.js';
import { NodeHost } from '../../../server/match/src/node/server.js';
import { NodeStore } from '../../../server/match/src/node/store.js';

const LOCAL = '127.0.0.1';
const BODY_MAX = 64 * 1024;
const SEATS_MAX = 8;                 // a SQUAD room's players
const SEAT_WAIT_MS = 20000;          // the stack's own accounts are seated within this, or /local/seats answers 504
const NEW_ACCOUNTS_PER_IP = 1000;    // every test phone comes from 127.0.0.1: the server's own 20 a day end before a whole run does
const MAX_ACCOUNTS = 1000;           // in all: the server's own 100 end after four runs of tests whose phones have new keys each time
const ASK_MS = 500;                  // they ask at most this often (wa-api's rate: 60 calls an account a minute)

// the ports asked for (argv: api, then match; 0 or none: the system's pick)
function portArg(i) {
  const v = process.argv[2 + i];
  if (v === undefined) return 0;
  const n = Number(v);
  if (!Number.isInteger(n) || n < 0 || n > 65535) throw new Error(`local_match: not a port: ${v}`);
  return n;
}
const apiPort = portArg(0);
const matchPort = portArg(1);
const ticketKey = randomBytes(24).toString('hex');
const serverKey = randomBytes(24).toString('hex');
let env = null;
let seatsMade = 0;

// the host's reports go to wa-api's own handler, as MATCH_API_URL's would
const store = new NodeStore({
  file: ':memory:', key: serverKey,
  post: (path, headers, body) => worker.fetch(new Request(`http://wa.test${path}`, { method: 'POST', headers, body }), env),
});
const node = new NodeHost({ ticketKey, serverKey, store, log: (line) => process.stderr.write(`${line}\n`) });
const match = await node.listen(matchPort, LOCAL);
env = makeEnv({
  MATCH_TICKET_KEY: ticketKey, MATCH_SERVER_KEY: serverKey, MATCH_NODE_URL: `http://${LOCAL}:${match.port}`,
  API_LIMITS: JSON.stringify({ NEW_ACCOUNTS_PER_IP }), MAX_ACCOUNTS,
});

const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

function readBody(req) {
  return new Promise((resolve, reject) => {
    const parts = [];
    let n = 0;
    req.on('data', (d) => {
      n += d.length;
      if (n > BODY_MAX) reject(new Error('body too big'));
      else parts.push(d);
    });
    req.on('end', () => resolve(Buffer.concat(parts)));
    req.on('error', reject);
  });
}

function json(res, status, value) {
  res.writeHead(status, { 'content-type': 'application/json' });
  res.end(JSON.stringify(value));
}

// wa-api: the request as the Worker gets it (its path and query, headers, body), from the caller's own address
async function api(req, res, body) {
  const headers = new Headers();
  for (const [k, v] of Object.entries(req.headers)) if (typeof v === 'string') headers.set(k, v);
  if (!headers.has('cf-connecting-ip')) headers.set('cf-connecting-ip', LOCAL);
  const method = req.method === 'POST' ? 'POST' : req.method;
  const r = await worker.fetch(new Request(`http://wa.test${req.url}`, { method, headers, body: method === 'POST' ? body : undefined }), env);
  const out = Buffer.from(await r.arrayBuffer());
  res.writeHead(r.status, { 'content-type': r.headers.get('content-type') ?? 'application/json' });
  res.end(out);
}

// POST /local/seats {mode, n}: the stack's own accounts seated in one quick room
async function seats(res, body) {
  let ask;
  try {
    ask = JSON.parse(body.toString('utf8') || '{}');
  } catch {
    return json(res, 400, { err: 'bad' });
  }
  const mode = ask.mode;
  const n = ask.n;
  if (!Number.isInteger(mode) || mode < 1 || mode > 3 || !Number.isInteger(n) || n < 1 || n > SEATS_MAX) return json(res, 400, { err: 'bad' });
  const run = ++seatsMade;
  const list = await players(env, n, `L${run}x`);
  const qs = list.map((p, i) => `local-${run}-${i}-${randomBytes(6).toString('hex')}`);
  const got = new Array(n).fill(null);
  const end = Date.now() + SEAT_WAIT_MS;
  while (got.some((s) => s === null) && Date.now() < end) {
    let retry = ASK_MS;
    for (let i = 0; i < n; i++) {
      if (got[i]) continue;
      const r = await post(env, list[i], '/v1/match/ticket', { q: qs[i], mode, proto: PROTO, numbers: NUMBERS_V });
      if (r.status !== 200) return json(res, 502, { err: r.body.err ?? 'ticket', status: r.status });
      if (r.body.wait) retry = Math.min(retry, Number(r.body.retry_ms) || ASK_MS);
      else got[i] = { room: r.body.room, slot: r.body.slot, team: r.body.team, mode: r.body.mode, url: r.body.url, ticket: r.body.ticket, account: list[i].id };
    }
    if (got.some((s) => s === null)) await sleep(Math.min(retry, ASK_MS));
  }
  if (got.some((s) => s === null)) return json(res, 504, { err: 'wait' });
  return json(res, 200, { seats: got });
}

// GET /local/room?id=<room>
function room(res, url) {
  const r = node.rooms.get(url.searchParams.get('id') ?? '');
  if (!r) return json(res, 404, { err: 'none' });
  const out = r.players.filter(Boolean).map((p) => ({
    slot: p.slot, team: p.team, account: p.account, joined: p.joined, left: p.left, ready: p.ready, here: p.conn !== null, counts: { ...p.counts },
  }));
  return json(res, 200, { phase: r.match.phase, finished: r.finished, players: out });
}

// POST /local/hurt {room, slot, damage, by?}   [sp-e2e]
function hurt(res, body) {
  let ask;
  try {
    ask = JSON.parse(body.toString('utf8') || '{}');
  } catch {
    return json(res, 400, { err: 'bad' });
  }
  const r = node.rooms.get(typeof ask.room === 'string' ? ask.room : '');
  if (!r) return json(res, 404, { err: 'none' });
  const m = r.match;
  const f = Number.isInteger(ask.slot) ? m.fighters[ask.slot] : null;
  if (!f || !(typeof ask.damage === 'number' && ask.damage > 0)) return json(res, 400, { err: 'bad' });
  const by = Number.isInteger(ask.by) ? m.fighters[ask.by] ?? null : null;
  const dealt = C.takeDamage(m, f, ask.damage, C.ZONE.BODY, by, C.CAUSE.GUN);
  return json(res, 200, { dealt, hp: f.hp, knock_hp: f.knockHp, knocked: f.knocked, alive: f.alive, phase: m.phase });
}

// POST /local/coins {account, coins}   [sp-e2e]
function coins(res, body) {
  let ask;
  try {
    ask = JSON.parse(body.toString('utf8') || '{}');
  } catch {
    return json(res, 400, { err: 'bad' });
  }
  const id = typeof ask.account === 'string' && /^[0-9a-f]{32}$/.test(ask.account) ? ask.account : null;
  if (id === null || !Number.isInteger(ask.coins) || ask.coins < 1 || ask.coins > 100000) return json(res, 400, { err: 'bad' });
  const wallets = () => env.DB.db.prepare('SELECT coins, win_coins FROM accounts WHERE id = ?').get(id);
  if (!wallets()) return json(res, 404, { err: 'none' });
  bought(env, { id }, ask.coins);
  const w = wallets();
  return json(res, 200, { coins: w.coins, win_coins: w.win_coins });
}

// GET /local/report
function report(res) {
  const all = (sql) => env.DB.db.prepare(sql).all().map((row) => ({ ...row }));
  return json(res, 200, {
    results: all('SELECT room, report, host, mode, reason, winner, players FROM match_results ORDER BY room'),
    actions: all('SELECT account, reason, level FROM match_actions ORDER BY id'),
  });
}

const server = createServer(async (req, res) => {
  try {
    const url = new URL(req.url, `http://${LOCAL}`);
    const body = await readBody(req);
    if (url.pathname === '/local/seats' && req.method === 'POST') return await seats(res, body);
    if (url.pathname === '/local/room' && req.method === 'GET') return room(res, url);
    if (url.pathname === '/local/report' && req.method === 'GET') return report(res);
    if (url.pathname === '/local/hurt' && req.method === 'POST') return hurt(res, body);      // [sp-e2e]
    if (url.pathname === '/local/coins' && req.method === 'POST') return coins(res, body);    // [sp-e2e]
    return await api(req, res, body);
  } catch (e) {
    if (!res.headersSent) json(res, 500, { err: 'stack', msg: String(e?.message ?? e) });
    else res.end();
  }
});
await new Promise((ok, fail) => {
  server.once('error', fail);
  server.listen(apiPort, LOCAL, ok);
});

let stopping = false;
async function stop() {
  if (stopping) return;
  stopping = true;
  server.close();
  await node.stop(1000);
  process.exit(0);
}
process.once('SIGINT', stop);
process.once('SIGTERM', stop);
process.stdin.on('end', stop);
process.stdin.on('close', stop);
process.stdin.resume();

console.log(`local_match: api http://${LOCAL}:${server.address().port} match http://${LOCAL}:${match.port}`);
