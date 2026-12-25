// The match server's side of wa-api (src/match.js; design/MATCH_SERVER.txt TICKETS, MATCHMAKING,
// RESULTS, ANTI-CHEAT), end to end against the real Cloudflare host's Worker and matchmaker object
// (match/src/cf/, the rooms' objects stood in for, or real ones over stand-ins for the runtime) and
// the real Node host (match/src/node/, over HTTP and WebSockets on this machine):
// tickets for quick, custom and paid rooms, bans and the low-trust pool at the ticket, the hosts'
// reports (scores, bans, the breaker, a paid room's verdict settled by the usual rule: the vote of
// each player who took a seat in it, which every other vote waits for), the paid rooms of the Unity
// game, whose phones never vote, a whole match from the ticket to the reports in D1, and migrations
// 0011 and 0013 changing nothing that was there.
import assert from 'node:assert/strict';
import { createHmac } from 'node:crypto';
import { after, before, test } from 'node:test';
import { handle, makeRoomObject, PASS_TTL } from '../match/src/cf/room_do.js';
import { makeMatchmakerObject } from '../match/src/cf/mm_do.js';
import { C as CT, KICK, MODE, PROTO, S, encodeClient } from '../match/src/core/codec.js';
import { Base as CfBase, FakeCtx, FakeSocket } from '../match/test/cf_fakes.mjs';
import { NodeHost } from '../match/src/node/server.js';
import { NodeStore } from '../match/src/node/store.js';
import { decodeServer } from '../match/src/core/codec.js';
import { NUMBERS_V } from '../match/src/core/gen/weapons.js';
import { MM } from '../match/src/core/matchmaker.js';
import { checkSigned, signedJson } from '../match/src/host/sign.js';
import * as hostSign from '../match/src/host/sign.js';
import { readTicket } from '../match/src/host/ticket.js';
import { MATCH_MAX, NOSTART, REPORT_WAIT } from '../src/config.js';
import worker from '../src/index.js';
import { hostKey, roomPass } from '../src/match.js';
import { DUE_ROOMS_SQL, decide, dueParams, loadSnap, settleSnap } from '../src/settle.js';
import {
  D1Shim, MIGRATION_FILES, MIN, SEC, T0, audit, challenge, clock, coins, get, hello, makeEnv, makeKeys, migrationSql, players, post, q,
  q1, setCfg, startWith, sweep,
} from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(56);
});
after(() => clock.restore());

const TICKET_KEY = 'test-only-ticket-key-0123456789abcdef';
const SERVER_KEY = 'test-only-server-key-0123456789abcdef';
const DAY_S = 86400;

class Base {
  constructor(ctx, env) {
    this.ctx = ctx;
    this.env = env;
  }
}

/** A host as wa-match is: its Worker, one matchmaker object, the rooms' objects recording make(); key: its server key; vars: settings of its own. */
function fakeHost(key = SERVER_KEY, vars = {}) {
  const made = [];
  const env = {
    MATCH_SERVER_KEY_CF: key,
    MATCH_TICKET_KEY: TICKET_KEY,
    ROOM: { idFromName: (name) => ({ name }), get: () => ({ make: async (config) => (made.push(config), true) }) },
    ...vars,
  };
  const mm = new (makeMatchmakerObject(Base))(new FakeCtx(), env);
  env.MM = { idFromName: (name) => ({ name }), get: () => mm };
  return { made, mm, fetch: (req) => handle(req, env) };
}

function setup(vars = {}) {
  const cf = fakeHost();
  const env = makeEnv({ MATCH_TICKET_KEY: TICKET_KEY, MATCH_SERVER_KEY: SERVER_KEY, MATCH_CF_URL: 'https://wa-match.test', MATCH: cf, ...vars });
  return { env, cf };
}

const ask = (env, p, body) => post(env, p, '/v1/match/ticket', { proto: PROTO, numbers: NUMBERS_V, q: `q-${p.name}`, ...body });

async function report(env, body, o = {}) {
  const s = await signedJson(o.key ?? SERVER_KEY, 'POST', '/v1/match/report', body, o.at ?? Date.now());
  const res = await worker.fetch(new Request('http://wa.test/v1/match/report', { method: 'POST', headers: s.headers, body: s.body }), env);
  return { status: res.status, body: await res.json() };
}

let reports = 0;
const reportId = () => `rep-${String(++reports).padStart(6, '0')}`;
const measures = (o = {}) => ({ enc: 0, r: [0, 0], s: [0, 0], h: [0, 0], a: [0, 0], ...o });
const AIMBOT = measures({ r: [5, 3], s: [10, 5] });     // flags R and S: 6 points, k + 6

/** A result row as the room writes it (room.js _resultRow). */
function row(room, list, o = {}) {
  return {
    room, mode: o.mode ?? MODE.SOLO, winner: o.winner ?? 0, reason: o.reason ?? 0, endTick: 9000, lateTicks: 0,
    players: list.map(([p, team, m = measures(), extra = {}], slot) => ({
      slot, team, kills: 0, deaths: 0, damage: 0, headshots: 0, flags: 0, account: p.id, joined: true, left: false,
      counts: {}, measures: m, ...extra,
    })),
  };
}

const result = (env, room, list, o = {}) => report(env, { id: o.id ?? reportId(), host: 'cf', kind: 'result', row: row(room, list, o) });
const tamper = (env, p, reason = 'FLOOD', o = {}) =>
  report(env, { id: o.id ?? reportId(), host: 'cf', kind: 'tamper', room: 'q-1', account: p.id, reason, evidence: `${reason} 172 dropped in 10 s, room q-1` });

test('quick 1 v 1: wait, then a seat and a ticket for each; the room made on its host first', async () => {
  const { env, cf } = setup();
  const [a, b] = await players(env, 2);
  const w = await ask(env, a, { mode: MODE.SOLO });
  assert.equal(w.status, 200, JSON.stringify(w.body));
  assert.deepEqual({ ...w.body, now: 0 }, { ok: true, wait: true, retry_ms: 2000, waiting: 1, now: 0 });
  clock.add(1000);
  const sb = await ask(env, b, { mode: MODE.SOLO, outfit: 'night' });
  assert.equal(sb.status, 200, JSON.stringify(sb.body));
  assert.equal(cf.made.length, 1);
  const room = cf.made[0].id;
  assert.deepEqual([sb.body.room, sb.body.slot, sb.body.team, sb.body.mode], [room, 1, 1, MODE.SOLO]);
  assert.equal(sb.body.url, `wss://wa-match.test/v1/match/${room}`);
  const claims = await readTicket(TICKET_KEY, sb.body.ticket);
  assert.equal(claims.room, room);
  assert.equal(claims.account, b.id);
  assert.deepEqual([claims.slot, claims.team, claims.mode, claims.name, claims.outfit], [1, 1, MODE.SOLO, b.name, 'night']);
  assert.equal(claims.expires, Math.floor(Date.now() / 1000) + 120);
  const sa = await ask(env, a, { mode: MODE.SOLO });
  assert.deepEqual([sa.body.room, sa.body.slot, sa.body.team], [room, 0, 0]);
  assert.deepEqual([sa.body.vs, sb.body.vs], [b.name, a.name], 'each seat names the other player (the match card)');
  assert.notEqual((await readTicket(TICKET_KEY, sa.body.ticket)).nonce, claims.nonce, 'a fresh nonce for every ticket');
  assert.deepEqual(cf.made[0].players.map((p) => p.account), [a.id, b.id]);
  clock.set(T0);
});

test('the ask checked: bad fields, no host, a host that cannot be reached, another version', async () => {
  const { env } = setup();
  const [a] = await players(env, 1);
  for (const body of [
    { mode: 0 }, { mode: 5 }, { mode: MODE.SOLO, q: '' }, { mode: MODE.SOLO, q: 'a b' }, { mode: MODE.SOLO, proto: 'x' },
    { mode: MODE.SOLO, group: 'x' }, { mode: MODE.SOLO, group: ['x'] }, { mode: MODE.SOLO, group: Array(5).fill(a.id) },
    { code: '12345' }, { code: 'new', team: 2 }, { code: 'new', rules: 5 }, { tid: 'XYZ' }, { mode: MODE.SOLO, start: 'yes' },
    { mode: MODE.SOLO, outfit: 'o'.repeat(65) },
  ]) {
    const r = await ask(env, a, body);
    assert.deepEqual([r.status, r.body.err], [400, 'bad'], JSON.stringify(body));
  }
  assert.deepEqual((await ask(env, a, { mode: MODE.SOLO, proto: PROTO + 1 })).body.err, 'version');
  assert.equal((await ask(env, a, { mode: MODE.SOLO, proto: PROTO + 1 })).status, 409);
  // no host configured; the Cloudflare host with no public address; a Node host that is down
  const none = setup({ MATCH_CF_URL: undefined, MATCH: undefined }).env;
  const [n] = await players(none, 1);
  assert.deepEqual([(await ask(none, n, { mode: MODE.SOLO })).status, (await ask(none, n, { mode: MODE.SOLO })).body.err], [503, 'match_off']);
  const real = globalThis.fetch;
  globalThis.fetch = async () => {
    throw new TypeError('connection refused');
  };
  try {
    const down = setup({ MATCH_CF_URL: undefined, MATCH_NODE_URL: 'https://node.test' }).env;
    const [d] = await players(down, 1);
    assert.deepEqual((await ask(down, d, { mode: MODE.SOLO })).body.err, 'match_off');
  } finally {
    globalThis.fetch = real;
  }
  // keys that do not match: the host refuses the ask, the phone hears match_off
  const wrong = setup({ MATCH_SERVER_KEY: 'another-server-key-0123456789abcdef' }).env;
  const [x] = await players(wrong, 1);
  assert.deepEqual((await ask(wrong, x, { mode: MODE.SOLO })).body.err, 'match_off');
});

test('a seat goes by the ask\'s protocol and gun numbers, never by the version a phone said at hello (Godot 1.14.1 and Unity both say code 32)', async () => {
  const { env, cf } = setup();
  const ps = await players(env, 10);
  const [a, b, c, d, e, f, g, h, i, j] = ps;
  // what each phone says at hello (accounts.ver): Godot's code or name, Unity's name or test code
  const vers = [32, '1.14.1', '1.14.1-unity.3', 1000003, 31, '1.13.0', 32, '1.14.1-unity.3', 32, 32];
  for (const [k, p] of ps.entries()) assert.equal((await hello(env, p, { ver: vers[k] })).status, 200);
  assert.deepEqual([q1(env, 'SELECT ver FROM accounts WHERE id = ?', a.id).ver, q1(env, 'SELECT ver FROM accounts WHERE id = ?', c.id).ver], ['32', '1.14.1-unity.3']);
  // one ask a second (the queue's order is the order they came in)
  const askLater = (p, body) => (clock.add(1000), ask(env, p, body));
  // the same protocol and numbers: they meet, whatever they said (1 v 1, and a DUO group with two strangers)
  assert.equal((await askLater(a, { mode: MODE.SOLO })).body.wait, true);
  assert.ok((await askLater(b, { mode: MODE.SOLO })).body.room);
  assert.deepEqual(cf.made[0].players.map((p) => p.account), [a.id, b.id]);
  const duo = [c.id, d.id];
  assert.equal((await askLater(c, { mode: MODE.DUO, group: duo })).body.wait, true);
  assert.equal((await askLater(d, { mode: MODE.DUO, group: duo })).body.wait, true);
  assert.equal((await askLater(e, { mode: MODE.DUO })).body.wait, true);
  assert.ok((await askLater(f, { mode: MODE.DUO })).body.room);
  const teams = Object.fromEntries(cf.made[1].players.map((p) => [p.account, p.team]));
  assert.deepEqual(teams, { [c.id]: 0, [d.id]: 0, [e.id]: 1, [f.id]: 1 }, 'the group one team, the strangers the other');
  // another numbers or protocol: 409 "version", whatever the phone said at hello (g said 32)
  for (const body of [{ numbers: NUMBERS_V - 1 }, { numbers: NUMBERS_V + 1 }, { proto: PROTO + 1 }]) {
    const r = await askLater(g, { mode: MODE.SOLO, ...body });
    assert.deepEqual([r.status, r.body.err], [409, 'version'], JSON.stringify(body));
  }
  // a group with a member of other numbers is never made: its other member waits, and two strangers
  // who come for a DUO do not play with half a group
  const mixed = [h.id, i.id];
  assert.equal((await askLater(h, { mode: MODE.DUO, group: mixed })).body.wait, true);
  assert.equal((await askLater(i, { mode: MODE.DUO, group: mixed, numbers: NUMBERS_V - 1 })).status, 409);
  assert.equal((await askLater(g, { mode: MODE.DUO })).body.wait, true);
  assert.equal((await askLater(j, { mode: MODE.DUO })).body.wait, true);
  assert.equal(cf.made.length, 2, 'no room with half a group');
  clock.set(T0);
});

test('blocks and DUEL CHALLENGES FROM at the ticket: the fields checked (bad ones 400); none sent: the ask is as before', async () => {
  const { env, cf } = setup();
  const [a] = await players(env, 1);
  // (as many ids as the matchmaker takes, and one more)
  const list = (n) => [...Array(n).keys()].map((k) => k.toString(16).padStart(32, 'e'));
  const [blocks, friends] = [list(MM.BLOCKED_MAX), list(MM.FRIENDS_MAX)];
  for (const body of [
    { blocked: 'x' }, { blocked: [a.id.toUpperCase().replace(/[0-9]/g, 'A')] }, { blocked: ['x'] }, { blocked: [...blocks, a.id] }, { blocked: {} },
    { friends: 5 }, { friends: [7] }, { friends: [...friends, a.id] }, { challenges_from: 3 }, { challenges_from: -1 }, { challenges_from: '1' },
    { challenges_from: 1.5 }, { challenges_from: null },
  ]) {
    const r = await ask(env, a, { mode: MODE.SOLO, ...body });
    assert.deepEqual([r.status, r.body.err], [400, 'bad'], JSON.stringify(body).slice(0, 80));
  }
  // the asks the host gets: no list keys at all from a phone that sends none
  const asks = [];
  const keep = cf.mm.ask.bind(cf.mm);
  cf.mm.ask = (v) => (asks.push(v), keep(v));
  assert.equal((await ask(env, a, { mode: MODE.SOLO })).body.wait, true);
  assert.equal((await ask(env, a, { mode: MODE.SOLO, blocked: [], friends, challenges_from: 1 })).body.wait, true);
  assert.deepEqual(asks.map((v) => ['blocked', 'friends'].filter((k) => k in v)), [[], []], 'nothing to pass while the setting is off');
  assert.equal((await ask(env, a, { mode: MODE.SOLO, blocked: blocks })).status, 200, `${blocks.length} blocks: fine`);
  assert.deepEqual(asks[2].blocked, blocks);
});

test('blocks at the ticket: two who may not meet never get one room (quick and custom rooms; never in a paid room); always on', async () => {
  const { env, cf } = setup();
  const [a, b, c, d, e] = await players(env, 5);
  assert.equal((await ask(env, a, { mode: MODE.SOLO, blocked: [b.id] })).body.wait, true);
  clock.add(1000);
  assert.equal((await ask(env, b, { mode: MODE.SOLO })).body.wait, true, 'a blocks b');
  clock.add(1000);
  const sc = await ask(env, c, { mode: MODE.SOLO });
  assert.equal(sc.status, 200);
  assert.deepEqual(cf.made[0].players.map((p) => p.account), [a.id, c.id]);
  // a custom room: a member who blocks the joiner, or is blocked by him: as if no such code
  const o = await ask(env, d, { code: 'new', blocked: [b.id] });
  assert.equal(o.status, 200);
  const r1 = await ask(env, b, { code: o.body.code });
  assert.deepEqual([r1.status, r1.body.err], [404, 'code']);
  const r2 = await ask(env, e, { code: o.body.code, blocked: [d.id] });
  assert.deepEqual([r2.status, r2.body.err], [404, 'code']);
  assert.equal((await ask(env, e, { code: o.body.code })).body.members.length, 2);
  clock.set(T0);
});

test('DUEL CHALLENGES FROM at the ticket: only while match_friends_only is on, only in quick matches; NOBODY is 403 "nobody"', async () => {
  const { env, cf } = setup();
  const [a, b, c, d, e, f] = await players(env, 6);
  // off (the default): as before, whatever the phone says
  assert.equal((await ask(env, a, { mode: MODE.SOLO, challenges_from: 1, friends: [] })).body.wait, true);
  clock.add(1000);
  assert.equal((await ask(env, b, { mode: MODE.SOLO, challenges_from: 2 })).status, 200, 'off: a stranger, and NOBODY searches');
  assert.deepEqual(cf.made[0].players.map((p) => p.account), [a.id, b.id]);
  setCfg(env, 'match_friends_only', true);
  const n = await ask(env, c, { mode: MODE.DUO, challenges_from: 2 });
  assert.deepEqual([n.status, n.body.err], [403, 'nobody']);
  assert.equal((await ask(env, c, { mode: MODE.SOLO, challenges_from: 1, friends: [e.id] })).body.wait, true);
  clock.add(1000);
  assert.equal((await ask(env, d, { mode: MODE.SOLO })).body.wait, true, 'd is not c\'s friend');
  clock.add(1000);
  assert.equal((await ask(env, c, { mode: MODE.SOLO, challenges_from: 1, friends: [e.id] })).body.wait, true);
  const se = await ask(env, e, { mode: MODE.SOLO });
  assert.equal(se.status, 200);
  assert.deepEqual(cf.made[1].players.map((p) => p.account), [c.id, e.id], 'the friend: the room');
  // EVERYONE (or no field) meets anyone; custom rooms never read DUEL CHALLENGES FROM
  assert.equal((await ask(env, f, { mode: MODE.SOLO, challenges_from: 0 })).status, 200);
  assert.deepEqual(cf.made[2].players.map((p) => p.account), [d.id, f.id]);
  const room = await ask(env, a, { q: 'q-room-a', code: 'new', challenges_from: 2 });
  assert.equal(room.status, 200);
  assert.equal((await ask(env, b, { q: 'q-room-b', code: room.body.code, challenges_from: 1, friends: [] })).body.members.length, 2);
  setCfg(env, 'match_friends_only', false);
  clock.set(T0);
});

test('the lists are only for that ask: never written to the database, never in a log line', async () => {
  const { env } = setup();
  const [a, b] = await players(env, 2);
  setCfg(env, 'match_friends_only', true);
  const secretIds = ['b10c0000000000000000000000000001', 'f00d0000000000000000000000000002'];
  const lines = [];
  const real = { log: console.log, warn: console.warn, error: console.error, info: console.info };
  for (const k of Object.keys(real)) console[k] = (...x) => lines.push(x.map(String).join(' '));
  try {
    await ask(env, a, { mode: MODE.SOLO, blocked: [secretIds[0]], challenges_from: 1, friends: [secretIds[1], b.id] });
    await ask(env, b, { mode: MODE.SOLO, blocked: [secretIds[0]] });
    await ask(env, a, { code: 'new', blocked: [secretIds[0]] });
  } finally {
    Object.assign(console, real);
  }
  for (const id of secretIds) assert.ok(!lines.some((l) => l.includes(id)), `no log line names ${id}`);
  const tables = q(env, "SELECT name FROM sqlite_master WHERE type = 'table'").map((r) => r.name);
  for (const t of tables) {
    const dump = JSON.stringify(q(env, `SELECT * FROM "${t}"`));
    for (const id of secretIds) assert.ok(!dump.includes(id), `table ${t} keeps nothing of the lists`);
  }
  setCfg(env, 'match_friends_only', false);
});

test('BR goes to the Node host only; without one it is off', async () => {
  const { env } = setup();
  const [a] = await players(env, 1);
  assert.equal((await ask(env, a, { mode: MODE.BR })).body.err, 'match_off');
  const node = fakeHost();
  const real = globalThis.fetch;
  globalThis.fetch = (req) => (new URL(req.url).host === 'node.test' ? node.fetch(req) : real(req));
  try {
    const both = setup({ MATCH_NODE_URL: 'https://node.test/' });
    const [p, r] = await players(both.env, 2);
    assert.equal((await ask(both.env, p, { mode: MODE.BR })).body.wait, true);
    assert.equal((await ask(both.env, r, { mode: MODE.SOLO })).body.wait, true);
    assert.deepEqual(node.mm.stats().waiting, { '4:n': 1 }, 'the BR ask went to the Node host');
    assert.deepEqual(both.cf.mm.stats().waiting, { '1:n': 1 }, '1 v 1 to Cloudflare');
  } finally {
    globalThis.fetch = real;
  }
});

test('bans at the ticket: refused while one holds (until, level); lifted or ended ones do not count', async () => {
  const { env } = setup();
  const [a, b] = await players(env, 2);
  const now = Math.floor(Date.now() / 1000);
  const add = (p, o) =>
    env.DB.db
      .prepare('INSERT INTO match_actions (report, account, at, reason, level, until, evidence, room, lifted) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?)')
      .run(`x${Math.random()}`, p.id, Date.now(), o.reason ?? 'FLOOD', o.level, o.until, '', 'q-1', o.lifted ?? 0);
  add(a, { level: 1, until: now + 100 });
  const r = await ask(env, a, { mode: MODE.SOLO });
  assert.deepEqual([r.status, r.body.err, r.body.until, r.body.level], [403, 'banned', now + 100, 1]);
  add(b, { level: 1, until: now });                               // ended this second
  add(b, { level: 2, until: 0, lifted: 1 });                      // lifted by the breaker
  add(b, { level: 0, until: -1 });                                // a kick only
  assert.equal((await ask(env, b, { mode: MODE.SOLO })).status, 200);
  add(b, { level: 3, until: 0 });                                 // for good
  const g = await ask(env, b, { mode: MODE.SOLO });
  assert.deepEqual([g.status, g.body.until, g.body.level], [403, 0, 3]);
  const left = await post(env, a, '/v1/match/ticket', { leave: true });
  assert.equal(left.status, 200, 'a banned phone may still leave');
});

test('a ban never takes a paid room\'s seat: a player banned after he paid gets his ticket, votes through the room and is paid as it says; every other ticket is refused', async () => {
  const { env, cf } = setup();
  const [a, b] = await players(env, 2);
  const tid = await challenge(env, a, [b], { fee: 10, app: 'unity' });
  await startWith(env, a, tid, [[a, 0], [b, 1]]);
  const nowS = Math.floor(Date.now() / 1000);
  env.DB.db
    .prepare("INSERT INTO match_actions (report, account, at, reason, level, until, evidence, room) VALUES ('q-1:t', ?, ?, 'FLOOD', 1, ?, '', 'q-1')")
    .run(b.id, Date.now(), nowS + DAY_S);
  env.DB.db.prepare("INSERT INTO player_bans (account, at, until, reason, admin, op) VALUES (?, ?, 0, 'name', 'owner', 'op-1')").run(a.id, Date.now());
  for (const p of [a, b]) {
    assert.deepEqual((await ask(env, p, { mode: MODE.SOLO })).body.err, 'banned', 'a quick match');
    assert.deepEqual((await ask(env, p, { code: 'new', q: `c-${p.name}` })).body.err, 'banned', 'a custom room');
    const r = await ask(env, p, { tid });
    assert.equal(r.status, 200, JSON.stringify(r.body));
    assert.equal(r.body.room, paidRoomOf(env, tid));
  }
  assert.equal(cf.made.length, 1, 'only the paid room was made');
  assert.equal((await post(env, b, `/v1/t/${tid}/beat`, {})).status, 200);
  const before = [coins(env, a), coins(env, b)];
  assert.equal((await result(env, paidRoomOf(env, tid), [[a, 0], [b, 1]], { winner: 1 })).body.applied, true);
  assert.deepEqual([stateOf(env, tid), coins(env, a), coins(env, b)], [['done', 1, 'votes'], before[0], before[1] + 20]);
  // not one's own room: what the ban says comes after nothing else
  const [x] = await players(env, 1, 'OUT');
  env.DB.db.prepare("INSERT INTO player_bans (account, at, until, reason, admin, op) VALUES (?, ?, 0, 'cheat', 'owner', 'op-2')").run(x.id, Date.now());
  const [c, d] = await players(env, 2, 'NEXT');
  const next = await challenge(env, c, [d], { fee: 10, code: '222222', app: 'unity' });
  await startWith(env, c, next, [[c, 0], [d, 1]]);
  assert.deepEqual([(await ask(env, x, { tid: next })).status, (await ask(env, x, { tid: next })).body.err], [403, 'player']);
  audit(env);
});

test('the low-trust pool: a low account meets only low ones; a group with one low member queues low', async () => {
  const { env, cf } = setup();
  const [a, b, c, d, e] = await players(env, 5);
  env.DB.db.prepare('INSERT INTO match_trust (account, t, k, low, matches, updated) VALUES (?, 3, 0, 1, 2, 0)').run(a.id);
  assert.equal((await ask(env, a, { mode: MODE.SOLO })).body.wait, true);
  assert.equal((await ask(env, b, { mode: MODE.SOLO })).body.wait, true, 'b is not matched with a');
  assert.deepEqual(cf.mm.stats().waiting, { '1:n': 1, '1:low': 1 });
  // d asks in a group with a (low): its group queues low
  const group = [a.id, d.id];
  assert.equal((await ask(env, d, { mode: MODE.DUO, group })).body.wait, true);
  assert.deepEqual(cf.mm.stats().waiting['2:low'], 1);
  assert.equal((await ask(env, c, { mode: MODE.SOLO })).body.room !== undefined, true, 'c meets b');
  assert.equal(cf.made[0].players.some((p) => p.account === a.id), false);
  assert.equal(e.id.length, 32);
});

test('leave: out of the queue on every host', async () => {
  const { env } = setup();
  const [a, b, c] = await players(env, 3);
  await ask(env, a, { mode: MODE.SOLO });
  const l = await post(env, a, '/v1/match/ticket', { leave: true });
  assert.deepEqual([l.status, l.body.left], [200, true]);
  assert.equal((await ask(env, b, { mode: MODE.SOLO })).body.wait, true, 'a is gone');
  assert.ok((await ask(env, c, { mode: MODE.SOLO })).body.room);
});

test('a seat\'s other players as a host says them (vs, with): texts of 64 letters at most, else left out', async () => {
  for (const word of ['vs', 'with']) for (const [vs, want] of [[undefined, undefined], ['', undefined], [7, undefined], [{ a: 1 }, undefined], ['WOLF', 'WOLF'], ['w'.repeat(65), 'w'.repeat(64)]]) {
    const cf = { fetch: async () => new Response(JSON.stringify({ ok: true, room: 'q-1', slot: 0, team: 0, mode: MODE.SOLO, [word]: vs })) };
    const { env } = setup({ MATCH: cf });
    const [a] = await players(env, 1);
    const r = await ask(env, a, { mode: MODE.SOLO });
    assert.equal(r.status, 200, JSON.stringify(r.body));
    assert.equal(r.body[word], want, `${word} ${JSON.stringify(vs)}`);
    assert.equal(word in r.body, want !== undefined);
    assert.equal((word === 'vs' ? 'with' : 'vs') in r.body, false);
  }
});

test('what the matchmaker says no to: the phone hears its word, few: not enough players came; a word nobody knows is match_off', async () => {
  for (const [err, want] of [
    ['bad', [400, 'bad']], ['group', [400, 'group']], ['code', [404, 'code']], ['owner', [403, 'owner']], ['player', [403, 'player']], ['sides', [409, 'sides']],
    ['version', [409, 'version']], ['full', [503, 'full']], ['few', [409, 'few']], ['tea', [503, 'match_off']], [undefined, [503, 'match_off']],
  ]) {
    const { env } = setup({ MATCH: { fetch: async () => new Response(JSON.stringify({ ok: false, err })) } });
    const [a] = await players(env, 1);
    const r = await ask(env, a, { mode: MODE.SOLO });
    assert.deepEqual([r.status, r.body.err], want, String(err));
  }
});

test('custom room: a code, its lobby, the owner\'s start; the room plays the rules sent', async () => {
  const { env, cf } = setup();
  const [a, b] = await players(env, 2);
  const rules = JSON.stringify([1, 5, true, false, true, false, 150, 1, 1, 'fixed', 'ar', true, false, 'ROOM']);
  const o = await ask(env, a, { code: 'new', rules });
  assert.equal(o.status, 200, JSON.stringify(o.body));
  assert.match(o.body.code, /^[1-9][0-9]{5}$/);
  assert.deepEqual(o.body.members, [{ name: a.name, team: 0, owner: true }]);
  const j = await ask(env, b, { code: o.body.code });
  assert.deepEqual(j.body.members.map((m) => m.team), [0, 1]);
  assert.deepEqual([(await ask(env, b, { code: '999999' })).status], [404]);
  assert.deepEqual((await ask(env, b, { code: o.body.code, start: true })).body.err, 'owner');
  const s = await ask(env, a, { code: o.body.code, start: true });
  assert.equal(s.status, 200);
  assert.match(s.body.room, /^c-/);
  assert.equal(cf.made[0].rules.rounds, 5);
  assert.equal(cf.made[0].rules.gun, 'fixed');
  const sb = await ask(env, b, { code: o.body.code });
  assert.deepEqual([sb.body.room, sb.body.slot, sb.body.team], [s.body.room, 1, 1]);
});

test('custom room: the map its host picked goes with its rules, and the room is made on it when both phones have it', async () => {
  const cf = fakeHost(SERVER_KEY, { MATCH_MAPS: '1,2' });
  const { env } = setup({ MATCH: cf });
  const [a, b] = await players(env, 2);
  const rules = JSON.stringify([1, 5, false, false, false, true, 200, 100, 100, 'pick', 'ar', true, true, 'ROOM', 2]);
  const o = await ask(env, a, { code: 'new', rules, maps: [1, 2] });
  await ask(env, b, { code: o.body.code, maps: [1, 2] });
  const s = await ask(env, a, { code: o.body.code, start: true, maps: [1, 2] });
  assert.deepEqual([s.status, s.body.map, cf.made[0].map, cf.made[0].rules.map], [200, 2, 2, 2]);
});

// ------------------------------------------------------------ paid rooms

/** The room a paid challenge is bound to (t-<tid>-<16 random hex>; null: not bound). */
const paidRoomOf = (env, tid) => q1(env, 'SELECT room FROM match_paid WHERE tid = ?', tid)?.room ?? null;

async function paidPair(env, o = {}) {
  const [a, b] = await players(env, 2, o.prefix ?? 'PAID');
  const tid = await challenge(env, a, [b], { fee: 10 });
  await startWith(env, a, tid, [[a, 0], [b, 1]]);
  return { a, b, tid };
}

test('paid room: bound at the first ticket, the same seats for both; the phones\' votes refused; the verdict settles it', async () => {
  const { env, cf } = setup();
  const { a, b, tid } = await paidPair(env);
  const before = [coins(env, a), coins(env, b)];
  const sa = await ask(env, a, { tid });
  assert.equal(sa.status, 200, JSON.stringify(sa.body));
  const room = sa.body.room;
  assert.match(room, new RegExp(`^t-${tid}-[0-9a-f]{16}$`), 'the tid is public, the room id is not');
  assert.equal(sa.body.mode, MODE.SOLO);
  const bound = q1(env, 'SELECT room, host, verdict FROM match_paid WHERE tid = ?', tid);
  assert.deepEqual(bound, { room, host: 'cf', verdict: null });
  const sb = await ask(env, b, { tid, q: 'another-q' });
  assert.equal(sb.body.room, room);
  assert.deepEqual([sa.body.slot, sb.body.slot].sort(), [0, 1]);
  assert.equal(sb.body.team, 1);
  assert.equal(cf.made.length, 1, 'made once');
  assert.deepEqual(cf.made[0].players.map((p) => [p.account, p.team]).sort(), [[a.id, 0], [b.id, 1]].sort());
  // the Godot way of voting is refused for a player who took a seat in the room: he votes through it
  const v = await post(env, a, `/v1/t/${tid}/result`, { win_team: 0 });
  assert.deepEqual([v.status, v.body.err], [409, 'referee']);
  // the room's verdict: b's side won
  assert.equal((await result(env, `t-${tid}`, [[a, 0], [b, 1]], { winner: 0 })).body.applied, true, 'the tid alone is another room');
  assert.equal(q1(env, 'SELECT state FROM challenges WHERE tid = ?', tid).state, 'started', 'which decides nothing');
  const r = await result(env, room, [[a, 0], [b, 1]], { winner: 1 });
  assert.deepEqual([r.status, r.body.applied], [200, true], JSON.stringify(r.body));
  const c = q1(env, 'SELECT state, outcome FROM challenges WHERE tid = ?', tid);
  assert.equal(c.state, 'done');
  assert.equal(JSON.parse(c.outcome).win_team, 1);
  assert.deepEqual([coins(env, a), coins(env, b)], [before[0], before[1] + 20], 'the pot to the winner');
  assert.equal(q1(env, 'SELECT verdict FROM match_paid WHERE tid = ?', tid).verdict, 1);
  assert.equal((await result(env, room, [[a, 0], [b, 1]], { winner: 0 })).body.applied, false, 'one report per room');
  assert.equal(q1(env, 'SELECT state FROM challenges WHERE tid = ?', tid).state, 'done');
  assert.equal((await ask(env, a, { tid })).status, 409, 'no ticket once it is decided');
  audit(env);
});

test('paid room: VOID or a draw refunds everybody; no report leaves the deadline\'s refund', async () => {
  // (a VOID never pays, whatever winner a report names; both players took their seats: the room's
  // report is the vote of each)
  for (const o of [{ reason: 2, winner: 255 }, { reason: 0, winner: 255 }, { reason: 2, winner: 0 }]) {
    const { env } = setup();
    const { a, b, tid } = await paidPair(env);
    const before = [coins(env, a), coins(env, b)];
    await ask(env, a, { tid });
    await ask(env, b, { tid });
    const r = await result(env, paidRoomOf(env, tid), [[a, 0], [b, 1]], o);
    assert.equal(r.body.applied, true);
    const c = q1(env, 'SELECT state, outcome FROM challenges WHERE tid = ?', tid);
    assert.deepEqual([c.state, JSON.parse(c.outcome).why], ['refunded', 'draw']);
    assert.deepEqual([coins(env, a), coins(env, b)], [before[0] + 10, before[1] + 10]);
    assert.equal((await get(env, a, '/v1/tx')).body.rows.find((x) => x.ref === tid).reason, 'Refund: TEST ROOM (draw or no result)');
    audit(env);
  }
});

test('paid room: only its players, only while started; a phone\'s vote before any ticket keeps nobody out of the room', async () => {
  const { env } = setup();
  const { a, b, tid } = await paidPair(env);
  const [x] = await players(env, 1, 'OUT');
  assert.deepEqual([(await ask(env, x, { tid })).status, (await ask(env, x, { tid })).body.err], [403, 'player']);
  assert.equal((await ask(env, x, { tid: '0123456789abcdef' })).status, 404);
  const open = await challenge(env, x, [], { code: '654321' });
  assert.deepEqual((await ask(env, x, { tid: open })).body.err, 'state');
  // past its deadline (before the sweep settles it): no room any more
  clock.add(MATCH_MAX);
  assert.deepEqual((await ask(env, a, { tid })).body.err, 'state');
  clock.set(T0);
  // a's phone voted before any ticket (a won): b's ticket binds the room all the same and seats b,
  // a's ticket seats a, and the room's report is the vote of both
  const v = await post(env, a, `/v1/t/${tid}/result`, { win_team: 0 });
  assert.equal(v.status, 200, JSON.stringify(v.body));
  const sb = await ask(env, b, { tid });
  assert.equal(sb.status, 200, JSON.stringify(sb.body));
  assert.equal(sb.body.room, paidRoomOf(env, tid));
  assert.equal((await ask(env, a, { tid })).status, 200);
  assert.equal(q1(env, 'SELECT COUNT(*) AS n FROM match_seats WHERE tid = ?', tid).n, 2);
  assert.deepEqual((await post(env, b, `/v1/t/${tid}/result`, { win_team: 0 })).body.err, 'referee');
  assert.equal((await result(env, paidRoomOf(env, tid), [[a, 0], [b, 1]], { winner: 0 })).body.applied, true);
  assert.deepEqual(stateOf(env, tid), ['done', 0, 'votes']);
  audit(env);
});

test('paid room: a report for an unbound t- room is a plain result (no votes written)', async () => {
  const { env } = setup();
  const { a, b, tid } = await paidPair(env);
  assert.equal((await result(env, `t-${tid}-0123456789abcdef`, [[a, 0], [b, 1]], { winner: 0 })).body.applied, true);
  assert.equal(q1(env, 'SELECT state FROM challenges WHERE tid = ?', tid).state, 'started');
  assert.equal(q(env, 'SELECT vote FROM entries WHERE tid = ? AND vote IS NOT NULL', tid).length, 0);
});

// A seat is one player's (src/match.js seat, migration 0013; MONEY_AUTO R9, R10): the player who
// took one votes through the room, every other roster player keeps his phone's vote (in a room of
// the Unity game no phone votes: further down), and the ticket counts as his entering the match.
// One player's ticket never decides for another.

const votesOf = (env, tid) => q(env, 'SELECT vote FROM entries WHERE tid = ? ORDER BY team, pid', tid).map((e) => e.vote);
const stateOf = (env, tid) => {
  const c = q1(env, 'SELECT state, outcome FROM challenges WHERE tid = ?', tid);
  const o = c.outcome ? JSON.parse(c.outcome) : null;
  return [c.state, o?.win_team ?? null, o?.why ?? null];
};

test('paid room 1 v 1: a seat is the player\'s own; the room\'s VOID is his vote only, the same outcome as his phone saying "no result"', async () => {
  // a's side won. b asks for a ticket (the room is bound, b alone has a seat; a never comes to it)
  // and the room VOIDs; or, with no ticket, b's phone says -1. Both: a contrary report in 1 v 1.
  const seen = [];
  for (const seated of [true, false]) {
    const { env } = setup();
    const { a, b, tid } = await paidPair(env);
    const before = [coins(env, a), coins(env, b)];
    clock.add(SEC);
    if (seated) {
      assert.equal((await ask(env, b, { tid })).status, 200);
      assert.deepEqual(q(env, 'SELECT account FROM match_seats WHERE tid = ?', tid).map((x) => x.account), [b.id], 'b only');
      const vb = await post(env, b, `/v1/t/${tid}/result`, { win_team: 1 });
      assert.deepEqual([vb.status, vb.body.err], [409, 'referee'], 'b votes through the room');
    }
    // a has no seat: his phone's vote counts, bound room or not
    const va = await post(env, a, `/v1/t/${tid}/result`, { win_team: 0 });
    assert.deepEqual([va.status, va.body.settled], [200, false], JSON.stringify(va.body));
    if (seated) assert.equal((await result(env, paidRoomOf(env, tid), [[b, 1]], { reason: 2, winner: 255 })).body.applied, true);
    else assert.equal((await post(env, b, `/v1/t/${tid}/result`, { win_team: -1 })).status, 200);
    assert.deepEqual(votesOf(env, tid), [0, -1]);
    seen.push([...stateOf(env, tid), coins(env, a) - before[0], coins(env, b) - before[1]]);
    audit(env);
    clock.set(T0);
  }
  assert.deepEqual(seen, [['refunded', -1, 'split', 10, 10], ['refunded', -1, 'split', 10, 10]]);
});

test('paid room 2 v 2: one player\'s ticket and the room\'s VOID are his one vote; the other three phones decide for both teams', async () => {
  const { env } = setup();
  const [a, b, c, d] = await players(env, 4, 'DUO');
  const tid = await challenge(env, a, [b, c, d], { fee: 10, size: 2 });
  await startWith(env, a, tid, [[a, 0], [b, 0], [c, 1], [d, 1]]);
  const before = [a, b, c, d].map((p) => coins(env, p));
  clock.add(SEC);
  // c, of the side that lost, asks for a ticket: the room is bound and c alone has a seat
  assert.equal((await ask(env, c, { tid })).status, 200);
  assert.deepEqual(q(env, 'SELECT account FROM match_seats WHERE tid = ?', tid).map((x) => x.account), [c.id]);
  // nobody else comes to the room: it VOIDs, which is c's vote alone and decides nothing
  assert.equal((await result(env, paidRoomOf(env, tid), [[c, 1]], { reason: 2, winner: 255 })).body.applied, true);
  assert.deepEqual(stateOf(env, tid), ['started', null, null]);
  for (const p of [a, b, d]) {
    const v = await post(env, p, `/v1/t/${tid}/result`, { win_team: 0 });
    assert.equal(v.status, 200, JSON.stringify(v.body));
  }
  assert.deepEqual(stateOf(env, tid), ['done', 0, 'votes']);
  const after = [a, b, c, d].map((p) => coins(env, p));
  assert.ok(after[0] > before[0] && after[1] > before[1], 'team 0 paid');
  assert.deepEqual([after[2], after[3]], [before[2], before[3]], 'team 1 lost its fees');
  audit(env);
  clock.set(T0);
});

test('paid room: the room\'s report is the vote of every player it seated, in place of the vote his phone sent before he took his seat, and the match waits for it', async () => {
  // 1 v 1, then 2 v 2 where the fourth player never comes: side 1 reports its own win from the
  // phones 2 s after START, then takes its seats and plays; the room says who won
  for (const size of [1, 2]) {
    for (const early of [true, false]) {
      for (const winner of [0, 1, 255]) {
        const label = `${size} a side, early ${early}, the room says ${winner}`;
        const { env } = setup();
        const ps = await players(env, 2 * size, 'P');
        const tid = await challenge(env, ps[0], ps.slice(1), { fee: 10, size });
        await startWith(env, ps[0], tid, ps.map((p, i) => [p, i < size ? 0 : 1]));
        const { started } = q1(env, 'SELECT started FROM challenges WHERE tid = ?', tid);
        clock.set(started + 2 * SEC);
        if (early) for (const p of ps.slice(size)) assert.equal((await post(env, p, `/v1/t/${tid}/result`, { win_team: 1 })).body.settled, false);
        clock.set(started + 4 * SEC);
        const came = ps.filter((p, i) => size === 1 || i !== 1);
        for (const p of came) assert.equal((await ask(env, p, { tid })).status, 200);
        for (const p of came) assert.deepEqual((await post(env, p, `/v1/t/${tid}/result`, { win_team: 1 })).body.err, 'referee');
        // past NOSTART, the phones beating or not: nothing is decided while the match is on
        for (const t of [NOSTART, NOSTART + MIN, 10 * MIN]) {
          clock.set(started + t);
          assert.equal((await post(env, ps[0], `/v1/t/${tid}/beat`)).body.state, 'started', label);
          await sweep(env);
          assert.deepEqual(stateOf(env, tid), ['started', null, null], label);
        }
        const list = ps.map((p, i) => [p, i < size ? 0 : 1, measures(), { joined: came.includes(p) }]);
        assert.equal((await result(env, paidRoomOf(env, tid), list, { winner, mode: size === 1 ? MODE.SOLO : MODE.DUO })).body.applied, true);
        const verdict = winner === 255 ? -1 : winner;
        assert.deepEqual(q(env, 'SELECT vote FROM entries WHERE tid = ? AND vote IS NOT NULL', tid).map((e) => e.vote), came.map(() => verdict), label);
        assert.deepEqual(stateOf(env, tid), verdict === -1 ? ['refunded', -1, 'draw'] : ['done', verdict, 'votes'], label);
        const net = verdict === -1 ? ps.map(() => 0) : ps.map((p, i) => ((i < size ? 0 : 1) === verdict ? 10 : -10));
        assert.deepEqual(ps.map((p) => coins(env, p) - 200), net, label);
        audit(env);
        clock.set(T0);
      }
    }
  }
});

test('paid room: a decision read before the room\'s report is not written after it, however many votes there are', async () => {
  // both phones vote (b won; or each his own side), then both take their seats, and the room has not
  // reported at the deadline: paid by the phones' votes, or refunded ('split')
  for (const first of [1, 0]) {
    const { env } = setup();
    const { a, b, tid } = await paidPair(env);
    const { started, deadline } = q1(env, 'SELECT started, deadline FROM challenges WHERE tid = ?', tid);
    clock.set(started + 5 * SEC);
    assert.equal((await post(env, b, `/v1/t/${tid}/result`, { win_team: 1 })).body.settled, false);
    assert.equal((await ask(env, a, { tid })).status, 200);
    assert.equal((await ask(env, b, { tid })).status, 200);
    env.DB.db.prepare('UPDATE entries SET vote = ?, voted = ? WHERE tid = ? AND pid = ?').run(first, Date.now(), tid, a.id);
    clock.set(deadline);
    const seen = await loadSnap(env, tid);
    assert.deepEqual(decide(seen.c, seen.entries, deadline), first === 1 ? { win: 1, why: 'votes' } : { win: -1, why: 'split' });
    // the room's report comes first: a won. As many votes as before, another result
    env.DB.db.prepare('UPDATE match_paid SET verdict = 0, reported = ? WHERE tid = ?').run(Date.now(), tid);
    env.DB.db.prepare('UPDATE entries SET vote = 0 WHERE tid = ?').run(tid);
    assert.deepEqual(await settleSnap(env, seen, Date.now()), { done: false, raced: true });
    assert.deepEqual(stateOf(env, tid), ['started', null, null]);
    await sweep(env);
    assert.deepEqual(stateOf(env, tid), ['done', 0, 'votes']);
    assert.deepEqual([coins(env, a), coins(env, b)], [210, 190]);
    audit(env);
    clock.set(T0);
  }
});

test('paid room: a ticket is the server\'s record that its player came: with seats and no beat, NOSTART refunds nothing and the verdict decides', async () => {
  const { env } = setup();
  const { a, b, tid } = await paidPair(env);
  const before = [coins(env, a), coins(env, b)];
  const { started } = q1(env, 'SELECT started FROM challenges WHERE tid = ?', tid);
  clock.add(SEC);
  for (const p of [a, b]) assert.equal((await ask(env, p, { tid })).status, 200);
  assert.deepEqual(q(env, 'SELECT beat FROM entries WHERE tid = ? ORDER BY team', tid).map((e) => e.beat), [started + SEC, started + SEC]);
  // the match goes on in the room past NOSTART, and neither phone beats: nothing decides it
  clock.set(started + NOSTART + MIN);
  await sweep(env);
  assert.equal((await get(env, a, '/v1/me')).status, 200);
  assert.deepEqual(stateOf(env, tid), ['started', null, null]);
  assert.equal((await result(env, paidRoomOf(env, tid), [[a, 0], [b, 1]], { winner: 0 })).body.applied, true);
  assert.deepEqual(stateOf(env, tid), ['done', 0, 'votes']);
  assert.deepEqual([coins(env, a), coins(env, b)], [before[0] + 20, before[1]]);
  audit(env);
  clock.set(T0);
});

test('paid room: bound with nobody seated (no ticket was given): its report is nobody\'s vote, and the phones decide as before', async () => {
  const { env, cf } = setup({ MATCH_TICKET_KEY: 'short' });
  const { a, b, tid } = await paidPair(env);
  const { started } = q1(env, 'SELECT started FROM challenges WHERE tid = ?', tid);
  clock.add(SEC);
  assert.deepEqual((await ask(env, a, { tid })).body.err, 'match_off', 'the ticket cannot be signed');
  assert.ok(paidRoomOf(env, tid), 'bound');
  assert.equal(cf.made.length, 1, 'and made on its host');
  assert.equal(q1(env, 'SELECT COUNT(*) AS n FROM match_seats').n, 0);
  assert.equal(q1(env, 'SELECT beat FROM entries WHERE tid = ? AND pid = ?', tid, a.id).beat, started, 'no seat: no entering either');
  // nobody can come to it: it VOIDs
  assert.equal((await result(env, paidRoomOf(env, tid), [], { reason: 2, winner: 255 })).body.applied, true);
  assert.deepEqual(q1(env, 'SELECT state, first_report FROM challenges WHERE tid = ?', tid), { state: 'started', first_report: 0 });
  assert.deepEqual(votesOf(env, tid), [null, null]);
  for (const p of [a, b]) assert.equal((await post(env, p, `/v1/t/${tid}/result`, { win_team: 0 })).status, 200);
  assert.deepEqual(stateOf(env, tid), ['done', 0, 'votes']);
  audit(env);
  clock.set(T0);
});

test('paid room: one early phone report keeps nobody out: the other player\'s ticket binds the room and seats him, and that report alone decides nothing', async () => {
  // (the review of 11 Dec 2026, R-1: the room was refused once a phone had voted, so a player whose
  // online client then had no match never entered it, and from NOSTART that report decided alone)
  // b's phone says b won 5 s after START, before anyone asked for a ticket; a's online client asks
  // for the room 5 s later and plays in it alone (b never comes), with no beat of its own
  const { env } = setup();
  const { a, b, tid } = await paidPair(env);
  const before = [coins(env, a), coins(env, b)];
  const { started } = q1(env, 'SELECT started FROM challenges WHERE tid = ?', tid);
  clock.set(started + 5 * SEC);
  assert.deepEqual((await post(env, b, `/v1/t/${tid}/result`, { win_team: 1 })).body.settled, false);
  clock.set(started + 10 * SEC);
  const sa = await ask(env, a, { tid });
  assert.equal(sa.status, 200, JSON.stringify(sa.body));
  assert.deepEqual(q(env, 'SELECT account FROM match_seats WHERE tid = ?', tid).map((x) => x.account), [a.id]);
  assert.equal(q1(env, 'SELECT beat FROM entries WHERE tid = ? AND pid = ?', tid, a.id).beat, started + 10 * SEC, 'a entered the match');
  clock.set(started + NOSTART);
  await sweep(env);
  assert.deepEqual(stateOf(env, tid), ['started', null, null], "NOSTART: b's report does not decide alone");
  // the room's VOID (its lobby without b), late: a's -1 against b's 1
  clock.set(started + NOSTART + MIN);
  assert.equal((await result(env, paidRoomOf(env, tid), [[a, 0]], { reason: 2, winner: 255 })).body.applied, true);
  assert.deepEqual(stateOf(env, tid), ['refunded', -1, 'split']);
  assert.deepEqual([coins(env, a) - before[0], coins(env, b) - before[1]], [10, 10], 'b gets its fee back, never the pot');
  audit(env);
  clock.set(T0);
});

// A seated player's vote is the room's report, which his phone cannot send for him (409
// "referee"): until the room reports he is present, and the other players' votes wait for his
// (src/settle.js seatSql, byVotes). Without it the review of 11 Dec 2026 found (R-5): an unseated
// player's phone report won REPORT_WAIT later against a seated player whose room report was late
// and whose client did not beat, though that player could not answer by phone.

test('paid room: a seated player\'s vote is the room\'s to give: the other\'s phone report waits for it past REPORT_WAIT, NOSTART and the cron; the room\'s report or the deadline ends the wait', async () => {
  // a takes its seat and plays in the room (the online client sends no beat and, seated, no vote);
  // b never takes one, and its phone says b won 5 s later. The room's report is late (the host's
  // outbox tries again: 30 s, then 1, 2, 4 ... minutes), or never comes (a host gone for good).
  const seen = [];
  for (const end of ['void', 'a won', 'none']) {
    const { env } = setup();
    const { a, b, tid } = await paidPair(env);
    const before = [coins(env, a), coins(env, b)];
    const { started, deadline } = q1(env, 'SELECT started, deadline FROM challenges WHERE tid = ?', tid);
    clock.set(started + 5 * SEC);
    assert.equal((await ask(env, a, { tid })).status, 200);
    clock.set(started + 10 * SEC);
    const vb = await post(env, b, `/v1/t/${tid}/result`, { win_team: 1 });
    assert.deepEqual([vb.status, vb.body.settled], [200, false], JSON.stringify(vb.body));
    assert.deepEqual((await post(env, a, `/v1/t/${tid}/result`, { win_team: 0 })).body.err, 'referee', 'a cannot answer by phone');
    for (const t of [10 * SEC + REPORT_WAIT, NOSTART, NOSTART + 10 * MIN]) {
      clock.set(started + t);
      await sweep(env);
      assert.equal((await get(env, b, '/v1/me')).status, 200, "a member's read settles what is due");
      assert.deepEqual(stateOf(env, tid), ['started', null, null], `b's report alone decides nothing at +${t / SEC} s`);
    }
    if (end === 'void') assert.equal((await result(env, paidRoomOf(env, tid), [[a, 0]], { reason: 2, winner: 255 })).body.applied, true);
    if (end === 'a won') assert.equal((await result(env, paidRoomOf(env, tid), [[a, 0]], { winner: 0 })).body.applied, true);
    if (end === 'none') {
      clock.set(deadline);
      await sweep(env);
    }
    seen.push([end, ...stateOf(env, tid), coins(env, a) - before[0], coins(env, b) - before[1]]);
    audit(env);
    clock.set(T0);
  }
  // (the room's VOID is a's -1, its verdict a's 0: against b's 1, a refund as two phones that do
  // not agree; no report: the deadline's refund, a's vote never came)
  assert.deepEqual(seen, [
    ['void', 'refunded', -1, 'split', 10, 10],
    ['a won', 'refunded', -1, 'split', 10, 10],
    ['none', 'refunded', -1, 'unconfirmed', 10, 10],
  ]);
});

test('paid room 2 v 2: three phone votes wait for the seated fourth\'s room, however many reported; then the votes decide', async () => {
  const { env } = setup();
  const [a, b, c, d] = await players(env, 4, 'WAIT');
  const tid = await challenge(env, a, [b, c, d], { fee: 10, size: 2 });
  await startWith(env, a, tid, [[a, 0], [b, 0], [c, 1], [d, 1]]);
  const { started } = q1(env, 'SELECT started FROM challenges WHERE tid = ?', tid);
  clock.set(started + 5 * SEC);
  assert.equal((await ask(env, a, { tid })).status, 200, 'a is seated');
  clock.set(started + MIN);
  for (const [p, side] of [[c, 1], [d, 1], [b, 0]]) assert.equal((await post(env, p, `/v1/t/${tid}/result`, { win_team: side })).status, 200);
  // more than half of the roster reported (R11 would drop a player who only beats): 2 to 1 of 4
  // present, a's vote is still to come
  clock.set(started + NOSTART + MIN);
  await sweep(env);
  assert.deepEqual(stateOf(env, tid), ['started', null, null]);
  // the room VOIDs (a alone came to it): a's -1, and no side has more than half of the votes
  assert.equal((await result(env, paidRoomOf(env, tid), [[a, 0]], { reason: 2, winner: 255 })).body.applied, true);
  assert.deepEqual(votesOf(env, tid).sort((x, y) => x - y), [-1, 0, 1, 1]);
  assert.deepEqual(stateOf(env, tid), ['refunded', -1, 'split']);
  audit(env);
  clock.set(T0);
});

test('paid room 2 v 2: the votes of the three who are not seated decide at once when they agree; the seated fourth holds the room open only while they do not', async () => {
  for (const [said, end, net] of [
    [[1, 1, 1], ['done', 1, 'votes'], [-10, -10, 10, 10]],
    [[0, 0, 0], ['done', 0, 'votes'], [10, 10, -10, -10]],
    [[-1, -1, -1], ['refunded', -1, 'draw'], [0, 0, 0, 0]],
  ]) {
    const { env } = setup();
    const ps = await players(env, 4, 'THREE');
    const [a, b, c, d] = ps;
    const tid = await challenge(env, a, [b, c, d], { fee: 10, size: 2 });
    await startWith(env, a, tid, [[a, 0], [b, 0], [c, 1], [d, 1]]);
    const { started } = q1(env, 'SELECT started FROM challenges WHERE tid = ?', tid);
    clock.set(started + MIN);
    for (const p of [b, c, d]) assert.equal((await post(env, p, `/v1/t/${tid}/beat`)).body.state, 'started');
    assert.equal((await ask(env, a, { tid })).status, 200, 'a is seated');
    const settled = [];
    for (const [i, p] of [c, d, b].entries()) settled.push((await post(env, p, `/v1/t/${tid}/result`, { win_team: said[i] })).body.settled);
    assert.deepEqual([settled, stateOf(env, tid)], [[false, false, true], end]);
    assert.deepEqual(ps.map((p) => coins(env, p) - 200), net);
    audit(env);
    // (the room's report comes after all: nothing is paid again)
    assert.equal((await result(env, paidRoomOf(env, tid), [[a, 0]], { reason: 2, winner: 255 })).body.applied, true);
    assert.deepEqual([ps.map((p) => coins(env, p) - 200), stateOf(env, tid)], [net, end]);
    audit(env);
    clock.set(T0);
  }
});

test('paid room: the wait ends with the room\'s report: a seat taken after it brings no vote, and nobody waits for one', async () => {
  // 1 v 1: b alone came to the room, which reports b's side won; a takes a seat after the report
  let { env } = setup();
  const { a, b, tid } = await paidPair(env);
  const before = [coins(env, a), coins(env, b)];
  const { started } = q1(env, 'SELECT started FROM challenges WHERE tid = ?', tid);
  clock.set(started + 5 * SEC);
  assert.equal((await ask(env, b, { tid })).status, 200);
  clock.set(started + 3 * MIN);
  assert.equal((await result(env, paidRoomOf(env, tid), [[b, 1]], { winner: 1 })).body.applied, true);
  assert.deepEqual(stateOf(env, tid), ['started', null, null], "a's phone may still report, until NOSTART");
  clock.set(started + 4 * MIN);
  assert.equal((await ask(env, a, { tid })).status, 200);
  assert.deepEqual((await post(env, a, `/v1/t/${tid}/result`, { win_team: 0 })).body.err, 'referee');
  // nobody of a's side was in the match the room reported, and no vote of it can come any more
  clock.set(started + 3 * MIN + REPORT_WAIT);
  await sweep(env);
  assert.deepEqual(stateOf(env, tid), ['refunded', -1, 'nostart']);
  assert.deepEqual([coins(env, a) - before[0], coins(env, b) - before[1]], [10, 10]);
  audit(env);
  // 2 v 2: three were in the room when it reported, the fourth takes a seat after it: his beat and
  // his seat hold nothing open
  clock.set(T0);
  ({ env } = setup());
  const ps = await players(env, 4, 'LATE');
  const duo = await challenge(env, ps[0], ps.slice(1), { fee: 10, size: 2 });
  await startWith(env, ps[0], duo, ps.map((p, i) => [p, i < 2 ? 0 : 1]));
  clock.set(T0 + 5 * SEC);
  for (const p of ps.slice(1)) assert.equal((await ask(env, p, { tid: duo })).status, 200);
  clock.set(T0 + 3 * MIN);
  assert.equal((await result(env, paidRoomOf(env, duo), ps.map((p, i) => [p, i < 2 ? 0 : 1]), { winner: 1, mode: MODE.DUO })).body.applied, true);
  assert.deepEqual(stateOf(env, duo), ['started', null, null], 'the first phone may still report, until NOSTART');
  clock.set(T0 + 4 * MIN);
  assert.equal((await ask(env, ps[0], { tid: duo })).status, 200);
  assert.equal((await post(env, ps[0], `/v1/t/${duo}/beat`)).body.state, 'done');
  assert.deepEqual(stateOf(env, duo), ['done', 1, 'votes']);
  assert.deepEqual(ps.map((p) => coins(env, p)), [190, 190, 210, 210]);
  audit(env);
  clock.set(T0);
});

// THE PAID ROOMS OF THE UNITY GAME (challenges.app 'unity', src/settle.js refereed): the online
// referee alone gives their results. A roster player's phone never reports, and it beats only once
// he took his seat; the seat is what puts him in the match (R9).

test('a paid room of the Unity game: /result of every roster player is 409 "referee", /beat of one without a seat too, and neither writes anything; from his seat on he beats', async () => {
  const { env } = setup();
  const [a, b, c, x] = await players(env, 4, 'UN');
  const tid = await challenge(env, a, [b, c], { fee: 10, size: 2, app: 'unity' });
  const beat = async (p) => {
    const r = await post(env, p, `/v1/t/${tid}/beat`);
    return [r.status, r.body.err ?? r.body.state];
  };
  const say = async (p) => {
    const r = await post(env, p, `/v1/t/${tid}/result`, { win_team: 0 });
    return [r.status, r.body.err ?? r.body.settled];
  };
  const entry = (p) => q1(env, 'SELECT beat, vote FROM entries WHERE tid = ? AND pid = ?', tid, p.id);
  // not started yet: as in any room
  assert.deepEqual([await beat(b), await say(b)], [[409, 'state'], [409, 'state']]);
  await startWith(env, a, tid, [[a, 0], [b, 1]]);
  clock.set(T0 + 30 * SEC);
  for (const p of [a, b]) {
    assert.deepEqual([await beat(p), await say(p)], [[409, 'referee'], [409, 'referee']], p.name);
    assert.deepEqual(entry(p), { beat: T0, vote: null });
  }
  // a player left out at START and a stranger: not in this match
  for (const p of [c, x]) assert.deepEqual([await beat(p), await say(p)], [[403, 'player'], [403, 'player']], p.name);
  // b takes his seat: he is in the match and beats; his vote stays the room's
  assert.equal((await ask(env, b, { tid })).status, 200);
  assert.deepEqual(entry(b), { beat: T0 + 30 * SEC, vote: null });
  clock.set(T0 + MIN);
  assert.deepEqual([await beat(b), await say(b), await beat(a)], [[200, 'started'], [409, 'referee'], [409, 'referee']]);
  assert.deepEqual([entry(a).beat, entry(b).beat], [T0, T0 + MIN]);
  // once it is over: 409 "state" for a beat, as in any room
  clock.set(T0 + NOSTART);
  await sweep(env);
  assert.deepEqual(stateOf(env, tid), ['refunded', -1, 'nostart'], 'nobody of side 0 took a seat');
  assert.deepEqual([await beat(a), await beat(b)], [[409, 'state'], [409, 'state']]);
  assert.deepEqual([a, b, c].map((p) => coins(env, p)), [200, 200, 200]);
  audit(env);
  clock.set(T0);
});

test('a paid room of the Unity game is decided by the room\'s report at once: the winner is paid, a draw or a VOID gives every fee back, and so does a side that never took a seat, whatever the report says', async () => {
  const cases = [
    // [players a side, who took no seat, the report, what follows]
    [1, [], { winner: 1 }, ['done', 1, 'votes']],
    [1, [], { winner: 255 }, ['refunded', -1, 'draw']],
    [1, [], { reason: 2, winner: 0 }, ['refunded', -1, 'draw']],
    [1, [0], { winner: 1 }, ['refunded', -1, 'nostart']],
    [1, [1], { reason: 2, winner: 255 }, ['refunded', -1, 'nostart']],
    [2, [0], { winner: 1 }, ['done', 1, 'votes']],
    [2, [0], { winner: 0 }, ['done', 0, 'votes']],
    [2, [0, 3], { winner: 0 }, ['done', 0, 'votes']],
    [2, [0, 1], { winner: 1 }, ['refunded', -1, 'nostart']],
    [4, [1, 2, 5], { winner: 1 }, ['done', 1, 'votes']],
    [4, [4, 5, 6, 7], { winner: 0 }, ['refunded', -1, 'nostart']],
  ];
  for (const [size, away, o, want] of cases) {
    const label = JSON.stringify([size, away, o]);
    const { env } = setup();
    const ps = await players(env, 2 * size, 'P');
    const side = (i) => (i < size ? 0 : 1);
    const tid = await challenge(env, ps[0], ps.slice(1), { fee: 10, size, app: 'unity' });
    await startWith(env, ps[0], tid, ps.map((p, i) => [p, side(i)]));
    clock.set(T0 + 5 * SEC);
    const came = ps.filter((p, i) => !away.includes(i));
    for (const p of came) assert.equal((await ask(env, p, { tid })).status, 200, label);
    // the phones of the others go on trying: that is not a seat
    for (const p of ps) if (!came.includes(p)) assert.equal((await post(env, p, `/v1/t/${tid}/beat`)).body.err, 'referee');
    clock.set(T0 + 3 * MIN);
    await sweep(env);
    assert.deepEqual(stateOf(env, tid), ['started', null, null], label);
    const mode = { 1: MODE.SOLO, 2: MODE.DUO, 4: MODE.SQUAD }[size];
    assert.equal((await result(env, paidRoomOf(env, tid), ps.map((p, i) => [p, side(i), measures(), { joined: came.includes(p) }]), { mode, ...o })).body.applied, true);
    assert.deepEqual(stateOf(env, tid), want, label);
    const net = ps.map((p, i) => (want[0] === 'done' ? (side(i) === want[1] ? 10 : -10) : 0));
    assert.deepEqual(ps.map((p) => coins(env, p) - 200), net, label);
    audit(env);
    clock.set(T0);
  }
});

test('a paid room of the Unity game whose room nobody could enter, or never reports: every fee back at NOSTART, with the report, or at the deadline', async () => {
  // no ticket can be signed any more after START: nobody is in the match, whatever the phones send
  let { env } = setup();
  let ps = await players(env, 2, 'NO');
  let tid = await challenge(env, ps[0], [ps[1]], { fee: 10, app: 'unity' });
  await startWith(env, ps[0], tid, [[ps[0], 0], [ps[1], 1]]);
  env.MATCH_TICKET_KEY = 'short';
  for (let s = 30; s < NOSTART / SEC; s += 90) {
    clock.set(T0 + s * SEC);
    for (const p of ps) assert.deepEqual([(await ask(env, p, { tid })).body.err, (await post(env, p, `/v1/t/${tid}/beat`)).body.err], ['match_off', 'referee']);
  }
  clock.set(T0 + NOSTART);
  await sweep(env);
  assert.deepEqual(stateOf(env, tid), ['refunded', -1, 'nostart']);
  audit(env);
  // the same with the room's VOID (nobody came to it): at once
  clock.set(T0);
  ({ env } = setup());
  ps = await players(env, 2, 'NV');
  tid = await challenge(env, ps[0], [ps[1]], { fee: 10, app: 'unity' });
  await startWith(env, ps[0], tid, [[ps[0], 0], [ps[1], 1]]);
  env.MATCH_TICKET_KEY = 'short';
  clock.set(T0 + SEC);
  await ask(env, ps[0], { tid });
  clock.set(T0 + MIN);
  assert.equal((await result(env, paidRoomOf(env, tid), [], { reason: 2, winner: 255 })).body.applied, true);
  assert.deepEqual(stateOf(env, tid), ['refunded', -1, 'nostart']);
  audit(env);
  // both in the room and beating, and the host is gone for good: the deadline's refund
  clock.set(T0);
  ({ env } = setup());
  ps = await players(env, 2, 'ND');
  tid = await challenge(env, ps[0], [ps[1]], { fee: 10, app: 'unity' });
  await startWith(env, ps[0], tid, [[ps[0], 0], [ps[1], 1]]);
  clock.set(T0 + 5 * SEC);
  for (const p of ps) assert.equal((await ask(env, p, { tid })).status, 200);
  for (let t = MIN; t < MATCH_MAX; t += 5 * MIN) {
    clock.set(T0 + t);
    for (const p of ps) assert.equal((await post(env, p, `/v1/t/${tid}/beat`)).body.state, 'started');
    await sweep(env);
  }
  clock.set(T0 + MATCH_MAX);
  await sweep(env);
  assert.deepEqual(stateOf(env, tid), ['refunded', -1, 'noreport']);
  assert.deepEqual(ps.map((p) => coins(env, p)), [200, 200]);
  audit(env);
  clock.set(T0);
});

test('START of a room of the Unity game while no match server can seat its players: 503 "match_off", no fee is taken, the room stays open; a room of the Godot game starts; the same START goes once the server is there', async () => {
  const cf = fakeHost();
  const here = { MATCH_CF_URL: 'https://wa-match.test', MATCH: cf };
  const answers = (res) => ({ MATCH: { fetch: async () => res() } });
  const cases = {
    'no host set': { MATCH_CF_URL: undefined, MATCH: undefined },
    'its address without its binding': { MATCH: undefined },
    'no key for the tickets': { MATCH_TICKET_KEY: undefined },
    'a ticket key that is too short': { MATCH_TICKET_KEY: 'short' },
    'no key for the host': { MATCH_SERVER_KEY: undefined },
    'a key the host does not take': { MATCH_SERVER_KEY: 'another-server-key-0123456789abcdef' },
    'the host cannot be reached': answers(() => Promise.reject(new TypeError('connection refused'))),
    'the host fails': answers(() => new Response('error', { status: 500 })),
    'the host refuses the ask': answers(() => Response.json({ ok: false, err: 'bad' })),
  };
  for (const [what, vars] of Object.entries(cases)) {
    clock.set(T0);
    const { env } = setup({ ...here, ...vars });
    const [a, b, c, d] = await players(env, 4, 'OFF');
    const tid = await challenge(env, a, [b], { fee: 10, app: 'unity' });
    const roster = [a, b].map((p, team) => ({ id: p.id, team }));
    const start = () => post(env, a, `/v1/t/${tid}/start`, { roster });
    const r = await start();
    assert.deepEqual([r.status, r.body.err], [503, 'match_off'], what);
    assert.equal(q1(env, 'SELECT state FROM challenges WHERE tid = ?', tid).state, 'open', what);
    assert.deepEqual([coins(env, a), coins(env, b)], [200, 190], `${what}: the host paid nothing`);
    assert.deepEqual(q(env, 'SELECT st, held FROM entries WHERE tid = ? ORDER BY rowid', tid), [{ st: 'paid', held: 0 }, { st: 'paid', held: 1 }], what);
    audit(env);
    // the phones of a Godot room need no match server
    const godot = await challenge(env, c, [d], { fee: 10, code: '222222' });
    await startWith(env, c, godot, [[c, 0], [d, 1]]);
    // the server is there again: the same START takes the fees, once, and its answer comes again whatever the server does then
    Object.assign(env, { MATCH_TICKET_KEY: TICKET_KEY, MATCH_SERVER_KEY: SERVER_KEY, ...here });
    const ok = await start();
    assert.deepEqual([ok.status, ok.body.pot, ok.body.coins], [200, 20, 190], `${what}: ${JSON.stringify(ok.body)}`);
    Object.assign(env, { MATCH_TICKET_KEY: TICKET_KEY, MATCH_SERVER_KEY: SERVER_KEY, ...here, ...vars });
    const again = await start();
    assert.deepEqual([again.status, again.body.pot, again.body.coins], [200, 20, 190], `${what}, sent again`);
    assert.deepEqual([coins(env, a), coins(env, b)], [190, 190], what);
    audit(env);
  }
  clock.set(T0);
});

test('START of a room of the Unity game asks its match server last, after everything the server itself can refuse; the caller waits in no quick match any more; with the Node host alone that one is asked', async () => {
  const cf = fakeHost();
  let asked = 0;
  const { env } = setup({ MATCH: { fetch: (r) => (asked++, cf.fetch(r)) } });
  const [a, b, c, x] = await players(env, 4, 'ASK');
  const tid = await challenge(env, a, [b], { fee: 10, app: 'unity' });
  const start = (p, list) => post(env, p, `/v1/t/${tid}/start`, { roster: list.map(([y, team]) => ({ id: y.id, team })) });
  const says = (r) => [r.status, r.body.err];
  assert.deepEqual(says(await start(b, [[a, 0], [b, 1]])), [403, 'host']);
  assert.deepEqual(says(await start(a, [[a, 0], [c, 1]])), [409, 'unpaid']);
  assert.deepEqual(says(await start(a, [[a, 0], [b, 0]])), [400, 'bad']);
  env.DB.db.prepare('UPDATE accounts SET coins = 5 WHERE id = ?').run(a.id);
  assert.deepEqual(says(await start(a, [[a, 0], [b, 1]])), [402, 'coins']);
  env.DB.db.prepare('UPDATE accounts SET coins = 200 WHERE id = ?').run(a.id);
  assert.equal(asked, 0);
  // the host of the room waits in a quick match, starts his room, and another player who asks meets nobody there
  assert.equal((await ask(env, a, { mode: MODE.SOLO })).body.wait, true);
  asked = 0;
  assert.equal((await start(a, [[a, 0], [b, 1]])).status, 200);
  assert.equal(asked, 1);
  assert.equal((await ask(env, x, { mode: MODE.SOLO })).body.wait, true);
  assert.equal(cf.made.length, 0);
  audit(env);
  // the Node host alone: it is the one asked
  const seen = [];
  const real = globalThis.fetch;
  globalThis.fetch = async (r) => {
    seen.push(new URL(r.url).host);
    return Response.json({ ok: true, left: true });
  };
  try {
    const { env: only } = setup({ MATCH_CF_URL: undefined, MATCH: undefined, MATCH_NODE_URL: 'https://node.test' });
    const [h, g] = await players(only, 2, 'NODE');
    const t2 = await challenge(only, h, [g], { fee: 10, app: 'unity' });
    await startWith(only, h, t2, [[h, 0], [g, 1]]);
    assert.deepEqual(seen, ['node.test']);
  } finally {
    globalThis.fetch = real;
  }
  clock.set(T0);
});

test('the cron: a room whose votes wait for a seated player\'s room comes after the rooms it can decide', async () => {
  clock.set(T0);
  const { env } = setup();
  // started first (the earliest deadline): a seated, b's phone report REPORT_WAIT old at NOSTART
  const { a, b, tid: waits } = await paidPair(env);
  clock.set(T0 + 5 * SEC);
  assert.equal((await ask(env, a, { tid: waits })).status, 200);
  clock.set(T0 + 10 * SEC);
  assert.equal((await post(env, b, `/v1/t/${waits}/result`, { win_team: 1 })).status, 200);
  // a minute later: h plays and reports its win, p never enters the match (void at NOSTART, R9)
  clock.set(T0 + MIN);
  const [h, p] = await players(env, 2, 'HOP');
  const tid = await challenge(env, h, [p], { fee: 10, code: '399999' });
  await startWith(env, h, tid, [[h, 0], [p, 1]]);
  clock.set(T0 + MIN + 30 * SEC);
  assert.equal((await post(env, h, `/v1/t/${tid}/beat`)).status, 200);
  clock.set(T0 + 2 * MIN);
  assert.equal((await post(env, h, `/v1/t/${tid}/result`, { win_team: 0 })).body.settled, false);
  clock.set(T0 + MIN + NOSTART);
  assert.deepEqual(q(env, DUE_ROOMS_SQL, ...dueParams(Date.now(), 100)).map((x) => x.tid), [tid, waits], 'both due; the one it can decide first');
  await sweep(env);
  assert.deepEqual([stateOf(env, tid), stateOf(env, waits)], [['refunded', -1, 'nostart'], ['started', null, null]]);
  audit(env);
  clock.set(T0);
});

test('paid room: wa-api needs migration 0013 (every decision reads the seats): without it a call that would decide fails and writes nothing', async (t) => {
  const { env } = setup();
  const { a, b, tid } = await paidPair(env);
  env.DB.db.exec('DROP TABLE match_seats');
  const before = [coins(env, a), coins(env, b)];
  const { beat } = q1(env, 'SELECT beat FROM entries WHERE tid = ? AND pid = ?', tid, a.id);
  clock.add(SEC);
  // (a table the database does not have yet: the answer is maintenance's, src/index.js)
  const err = t.mock.method(console, 'error', () => {});
  const r = await post(env, a, `/v1/t/${tid}/beat`);
  assert.deepEqual([r.status, r.body.err], [503, 'maintenance']);
  assert.equal(q1(env, 'SELECT beat FROM entries WHERE tid = ? AND pid = ?', tid, a.id).beat, beat, 'the beat and the read are one batch: nothing written');
  for (const p of [a, b]) assert.deepEqual((await post(env, p, `/v1/t/${tid}/result`, { win_team: 1 })).status, 503);
  assert.equal(err.mock.callCount(), 3);
  assert.deepEqual(votesOf(env, tid), [null, null]);
  assert.deepEqual([coins(env, a), coins(env, b)], before);
  clock.set(T0);
});

// ------------------------------------------------------------ reports and the account rules

test('reports: signed with MATCH_SERVER_KEY only, well formed only', async () => {
  const { env } = setup();
  const [a, b] = await players(env, 2);
  const body = { id: reportId(), host: 'cf', kind: 'result', row: row('q-x1', [[a, 0], [b, 1]]) };
  assert.equal((await report(env, body, { key: 'another-server-key-0123456789abcdef' })).status, 401);
  assert.equal((await report(env, body, { at: Date.now() - 61000 })).status, 401);
  const unsigned = await worker.fetch(new Request('http://wa.test/v1/match/report', { method: 'POST', body: JSON.stringify(body) }), env);
  assert.equal(unsigned.status, 401);
  const nokey = setup({ MATCH_SERVER_KEY: undefined }).env;
  assert.equal((await report(nokey, body)).status, 401, 'no key: no report is taken');
  for (const bad of [
    { ...body, id: 'short' }, { ...body, kind: 'x' }, { ...body, row: null }, { ...body, row: { ...body.row, room: 'a b' } },
    { ...body, row: { ...body.row, players: [{ ...body.row.players[0], account: 'x' }] } },
    { ...body, row: { ...body.row, players: [body.row.players[0], body.row.players[0]] } },
    { ...body, row: { ...body.row, reason: 3 } }, { id: reportId(), host: 'cf', kind: 'tamper', room: 'q-1', account: a.id, reason: 'AIM' },
    { id: reportId(), host: 'cf', kind: 'tamper', room: 'q-1', account: a.id, reason: 'NOPE' },
  ]) assert.equal((await report(env, bad)).status, 400, JSON.stringify(bad).slice(0, 120));
  // a report is checked with its host's key (src/match.js hostKey): a body that names neither host,
  // or is no JSON object, has no key to be checked with, as an unsigned one (401 "sig")
  for (const other of [{ ...body, host: 'x' }, { ...body, host: '__proto__' }, { ...body, host: undefined }, [body], 'text', null, 5]) {
    const r = await report(env, other);
    assert.deepEqual([r.status, r.body.err], [401, 'sig'], JSON.stringify(other)?.slice(0, 60));
  }
  assert.equal(q1(env, 'SELECT COUNT(*) AS n FROM match_results').n, 0, 'nothing written before the good one');
  const ok1 = await report(env, body);
  assert.deepEqual([ok1.status, ok1.body.applied], [200, true]);
  assert.equal((await report(env, body)).body.applied, false, 'the same report again: nothing');
  // the same report twice at once (a host that sent it again while the first was on its way)
  const twice = { id: reportId(), host: 'cf', kind: 'result', row: row('q-x2', [[a, 0, AIMBOT], [b, 1]]) };
  const both = await Promise.all([report(env, twice), report(env, twice)]);
  assert.deepEqual(both.map((r) => r.body.applied).sort(), [false, true]);
  assert.equal(q1(env, 'SELECT matches FROM match_trust WHERE account = ?', a.id).matches, 2, 'counted once');
  const kept = q1(env, 'SELECT host, mode, reason, winner, players, row FROM match_results WHERE room = ?', 'q-x1');
  assert.deepEqual({ ...kept, row: JSON.parse(kept.row).players.length }, { host: 'cf', mode: 1, reason: 0, winner: 0, players: 2, row: 2 });
});

test('scores: flags move t and k; a low account is moved to the pool; k at 9 bans (1 day) and starts again', async () => {
  const { env } = setup();
  const [a, b, c] = await players(env, 3);
  await result(env, 'q-s1', [[a, 0, AIMBOT], [b, 1], [c, 1, measures(), { left: true }]]);
  assert.deepEqual(q1(env, 'SELECT t, k, low, matches FROM match_trust WHERE account = ?', a.id), { t: 6, k: 6, low: 1, matches: 1 });
  assert.deepEqual(q1(env, 'SELECT t, k, low, matches FROM match_trust WHERE account = ?', b.id), { t: 0, k: 0, low: 0, matches: 1 });
  assert.equal(q1(env, 'SELECT * FROM match_trust WHERE account = ?', c.id), null, 'left without a flag: unchanged');
  assert.equal(q(env, 'SELECT * FROM match_actions').length, 0);
  // the next flagged match: k = 0.8 x 6 + 6 = 10.8 -> a ban, k from 0 again
  await result(env, 'q-s2', [[a, 0, AIMBOT], [b, 1]]);
  assert.deepEqual(q1(env, 'SELECT t, k, low, matches FROM match_trust WHERE account = ?', a.id), { t: 10.8, k: 0, low: 1, matches: 2 });
  const ban = q1(env, 'SELECT reason, level, until, lifted, evidence FROM match_actions WHERE account = ?', a.id);
  assert.deepEqual({ ...ban, evidence: undefined }, { reason: 'AIM', level: 1, until: Math.floor(Date.now() / 1000) + DAY_S, lifted: 0, evidence: undefined });
  assert.match(ban.evidence, /^AIM R 1 S 1 H 0 A 0, room q-s2$/);
  const r = await ask(env, a, { mode: MODE.SOLO });
  assert.deepEqual([r.status, r.body.err, r.body.level], [403, 'banned', 1]);
  // a VOID match without flags changes nothing; with flags it counts
  await result(env, 'q-s3', [[b, 0], [c, 1, AIMBOT]], { reason: 2 });
  assert.equal(q1(env, 'SELECT matches FROM match_trust WHERE account = ?', b.id).matches, 2, 'b played q-s1 and q-s2 only');
  assert.equal(q1(env, 'SELECT k FROM match_trust WHERE account = ?', c.id).k, 6);
});

test('tampering: banned at once, the ladder 1 day, 7 days, for good; a report counts once', async () => {
  const { env } = setup();
  const [a] = await players(env, 1);
  const id = reportId();
  const r1 = await tamper(env, a, 'FLOOD', { id });
  assert.deepEqual([r1.status, r1.body.applied], [200, true]);
  assert.equal((await tamper(env, a, 'FLOOD', { id })).body.applied, false);
  const now = () => Math.floor(Date.now() / 1000);
  const levels = () => q(env, 'SELECT level, until FROM match_actions WHERE account = ? ORDER BY id', a.id);
  assert.deepEqual(levels(), [{ level: 1, until: now() + DAY_S }]);
  clock.add(DAY_S * 1000);
  assert.equal((await ask(env, a, { mode: MODE.SOLO })).status, 200, 'the day is over');
  await tamper(env, a, 'IMPOSSIBLE');
  await tamper(env, a, 'BAD_MESSAGE');
  assert.deepEqual(levels().map((x) => x.level), [1, 2, 3]);
  assert.equal(levels()[1].until, now() + 7 * DAY_S);
  assert.equal(levels()[2].until, 0, 'the third is for good');
  clock.add(400 * DAY_S * 1000);
  const r = await ask(env, a, { mode: MODE.SOLO });
  assert.deepEqual([r.status, r.body.until, r.body.level], [403, 0, 3]);
  clock.set(T0);
});

// Established accounts (anticheat.js BAN: made MIN_AGE_D days ago or more, MIN_MATCHES refereed
// matches or more) as the breaker counts them.
function establish(env, list, days = 4, matches = 1) {
  for (const p of list) {
    env.DB.db.prepare('UPDATE accounts SET created = ? WHERE id = ?').run(Date.now() - days * DAY_S * 1000, p.id);
    env.DB.db.prepare('INSERT INTO match_trust (account, t, k, low, matches, updated) VALUES (?, 0, 0, 0, ?, 0)').run(p.id, matches);
  }
}

test('the breaker: a 21st established account banned for one reason within the hour lifts those bans; that reason kicks only for 24 h', async () => {
  const { env } = setup();
  const many = await players(env, 23, 'BRK');
  establish(env, many);
  for (let i = 0; i < 20; i++) await tamper(env, many[i], 'TOO_BIG');
  assert.equal(q1(env, 'SELECT COUNT(*) AS n FROM match_actions WHERE lifted = 0 AND level = 1').n, 20, '20: no breaker yet');
  assert.equal(q1(env, 'SELECT COUNT(*) AS n FROM match_breaker').n, 0);
  await tamper(env, many[20], 'TOO_BIG');
  assert.equal(q1(env, 'SELECT COUNT(*) AS n FROM match_actions WHERE lifted = 1').n, 21, 'all 21 lifted');
  assert.equal((await ask(env, many[0], { mode: MODE.SOLO })).status, 200, 'a lifted ban lets the account play');
  await tamper(env, many[21], 'TOO_BIG');
  assert.deepEqual(q1(env, 'SELECT level, until FROM match_actions WHERE account = ?', many[21].id), { level: 0, until: -1 }, 'a kick only');
  await tamper(env, many[21], 'FLOOD');
  assert.equal(q1(env, "SELECT level FROM match_actions WHERE account = ? AND reason = 'FLOOD'", many[21].id).level, 1, 'other reasons still ban');
  clock.add(24 * 3600 * 1000);
  await tamper(env, many[22], 'TOO_BIG');
  assert.equal(q1(env, 'SELECT level FROM match_actions WHERE account = ?', many[22].id).level, 1, 'after 24 h it bans again');
  await tamper(env, many[0], 'FLOOD');
  assert.equal(q1(env, "SELECT level FROM match_actions WHERE account = ? AND reason = 'FLOOD'", many[0].id).level, 1, 'a lifted ban never counts');
  clock.set(T0);
});

test('the breaker: an account that is not established yet (young, or without a refereed match) counts only past ANY_ACCOUNTS', async () => {
  const { env } = setup();
  const fresh = await players(env, 24, 'NEW');
  // 21 brand-new accounts banned for one reason within the hour: no breaker
  for (let i = 0; i < 21; i++) await tamper(env, fresh[i], 'BAD_MESSAGE');
  assert.equal(q1(env, 'SELECT COUNT(*) AS n FROM match_breaker').n, 0);
  assert.equal(q1(env, "SELECT COUNT(*) AS n FROM match_actions WHERE reason = 'BAD_MESSAGE' AND level = 1 AND lifted = 0").n, 21, 'every ban stands');
  // half-established: made long ago but no refereed match, or with matches but made today
  establish(env, fresh.slice(21, 22), 4, 0);
  establish(env, fresh.slice(22, 23), 0, 5);
  for (const p of fresh.slice(21, 23)) await tamper(env, p, 'BAD_MESSAGE');
  assert.equal(q1(env, 'SELECT COUNT(*) AS n FROM match_breaker').n, 0, 'neither is established');
  // any age: past ANY_ACCOUNTS (100) it trips all the same (a broken build at a launch, every account new)
  const ins = env.DB.db.prepare("INSERT INTO match_actions (report, account, at, reason, level, until, evidence, room) VALUES (?, ?, ?, 'BAD_MESSAGE', 1, 0, '', 'q-1')");
  for (let i = 0; i < 77; i++) ins.run(`fake:${i}`, i.toString(16).padStart(32, '0'), Date.now());
  assert.equal(q1(env, "SELECT COUNT(DISTINCT account) AS n FROM match_actions WHERE reason = 'BAD_MESSAGE'").n, 100);
  assert.equal(q1(env, 'SELECT COUNT(*) AS n FROM match_breaker').n, 0, '100: not yet');
  await tamper(env, fresh[23], 'BAD_MESSAGE');
  assert.equal(q1(env, "SELECT until FROM match_breaker WHERE reason = 'BAD_MESSAGE'").until, Date.now() + DAY_S * 1000, 'the 101st');
  assert.equal(q1(env, "SELECT COUNT(*) AS n FROM match_actions WHERE reason = 'BAD_MESSAGE' AND lifted = 0 AND level > 0").n, 0, 'all lifted');
});

test('AC_RULES (a secret) sets the breaker\'s numbers: MIN_AGE_D and MIN_MATCHES 0 count every account (the old rule), ACCOUNTS its bar; a bad value keeps the code\'s', async () => {
  const { env } = setup({ AC_RULES: JSON.stringify({ BREAKER: { ACCOUNTS: 5, MIN_AGE_D: 0, MIN_MATCHES: 0, ANY_ACCOUNTS: 1 } }) });
  const six = await players(env, 6, 'AC');
  for (let i = 0; i < 5; i++) await tamper(env, six[i], 'FLOOD');
  assert.equal(q1(env, 'SELECT COUNT(*) AS n FROM match_breaker').n, 0, 'ANY_ACCOUNTS 1 is out of range: 100 stays');
  await tamper(env, six[5], 'FLOOD');
  assert.equal(q1(env, "SELECT COUNT(*) AS n FROM match_breaker WHERE reason = 'FLOOD'").n, 1, 'the 6th new account trips it');
});

test('AC_RULES FLAG (a secret): the hosts\' reports are scored with its flag, not the public one', async () => {
  const k = [];
  for (const vars of [{}, { AC_RULES: JSON.stringify({ FLAG: { R: { n: 3, share: [1, 2] } } }) }]) {
    const { env } = setup(vars);
    const [a, b] = await players(env, 2, 'FL');
    await result(env, 'q-fl1', [[a, 0, measures({ r: [4, 2] })], [b, 1]]);
    k.push(q1(env, 'SELECT k FROM match_trust WHERE account = ?', a.id).k);
  }
  assert.deepEqual(k, [0, 3], 'R at 2 of 4 encounters: a strong flag only with the secret\'s n 3 and 1/2');
});

test('aim bans count with the breaker too', async () => {
  const { env } = setup();
  env.DB.db.prepare("INSERT INTO match_breaker (reason, until, at) VALUES ('AIM', ?, ?)").run(Date.now() + MIN, Date.now());
  const [a, b] = await players(env, 2);
  env.DB.db.prepare('INSERT INTO match_trust (account, t, k, low, matches, updated) VALUES (?, 6, 6, 1, 1, 0)').run(a.id);
  await result(env, 'q-b1', [[a, 0, AIMBOT], [b, 1]]);
  assert.deepEqual(q1(env, 'SELECT level, until FROM match_actions WHERE account = ?', a.id), { level: 0, until: -1 });
  assert.equal((await ask(env, a, { mode: MODE.SOLO })).status, 200);
});

test('the breaker for AIM: with the bans it lifts, the scores behind them go to zero; nobody else\'s', async () => {
  const { env, cf } = setup();
  const many = await players(env, 22, 'AIM');
  establish(env, many);
  const score = env.DB.db.prepare('UPDATE match_trust SET t = 10.8, k = ?, low = 1 WHERE account = ?');
  const ins = env.DB.db.prepare("INSERT INTO match_actions (report, account, at, reason, level, until, evidence, room) VALUES (?, ?, ?, 'AIM', 1, ?, '', 'q-1')");
  for (const p of many.slice(0, 20)) {
    score.run(0, p.id);
    ins.run(`aim:${p.id}`, p.id, Date.now(), Math.floor(Date.now() / 1000) + DAY_S);
  }
  score.run(6, many[20].id);
  score.run(2, many[21].id);                     // low by his own matches, not banned
  await result(env, 'q-aim', [[many[20], 0, AIMBOT], [many[0], 1, measures(), { left: true }]]);
  assert.equal(q1(env, 'SELECT COUNT(*) AS n FROM match_actions WHERE lifted = 1').n, 21, 'all 21 lifted');
  const trust = (p) => q1(env, 'SELECT t, k, low FROM match_trust WHERE account = ?', p.id);
  for (const p of many.slice(0, 21)) assert.deepEqual(trust(p), { t: 0, k: 0, low: 0 });
  assert.deepEqual(trust(many[21]), { t: 10.8, k: 2, low: 1 });
  assert.equal((await ask(env, many[0], { mode: MODE.SOLO })).status, 200);
  assert.ok(cf);
});

test('the breaker: a ban that came along with RESTORE COINS is not counted, and it is lifted with the others', async () => {
  const { env } = setup();
  const many = await players(env, 23, 'MOV');
  establish(env, many);
  for (let i = 0; i < 19; i++) await tamper(env, many[i], 'TOO_BIG');
  const code = (await post(env, many[0], '/v1/recovery/new', {})).body.recovery;
  assert.equal((await post(env, many[22], '/v1/recover', { code })).status, 200);
  assert.equal(q1(env, 'SELECT level FROM match_actions WHERE account = ?', many[22].id).level, 1);
  await tamper(env, many[19], 'TOO_BIG');
  assert.equal(q1(env, 'SELECT COUNT(*) AS n FROM match_breaker').n, 0, '20 bans and a copy: not yet');
  await tamper(env, many[20], 'TOO_BIG');
  assert.equal(q1(env, 'SELECT COUNT(*) AS n FROM match_breaker').n, 1);
  assert.equal(q1(env, 'SELECT COUNT(*) AS n FROM match_actions WHERE lifted = 0').n, 0);
  assert.equal((await ask(env, many[22], { mode: MODE.SOLO })).status, 200);
});

// ------------------------------------------------------------ each host's own key; the room pass

// wa-api and a host sign with that host's own key once it is set (MATCH_SERVER_KEY_CF,
// MATCH_SERVER_KEY_NODE), else with the shared MATCH_SERVER_KEY, by the hosts' rule (src/match.js
// hostKey; match/src/host/sign.js). A paid room's report counts from the host it is bound to only.
// With the runtime setting room_pass on, a seat on the Cloudflare host comes with the room's pass in
// its url (src/match.js roomPass).

const CF_KEY = 'test-only-cf-host-key-0123456789abcdef';
const NODE_KEY = 'test-only-node-host-key-0123456789abcdef';
const OWN_KEYS = { MATCH_SERVER_KEY_CF: CF_KEY, MATCH_SERVER_KEY_NODE: NODE_KEY };

/** fn run with a Node host stand-in at https://node.test (wa-api reaches it with fetch). */
async function withNode(node, fn) {
  const real = globalThis.fetch;
  globalThis.fetch = (req) => (new URL(req.url).host === 'node.test' ? node.fetch(req) : real(req));
  try {
    return await fn();
  } finally {
    globalThis.fetch = real;
  }
}

/** The lines console[name] gets while fn runs (and not printed). */
async function linesOf(name, fn) {
  const lines = [];
  const real = console[name];
  console[name] = (...x) => lines.push(x.join(' '));
  try {
    await fn();
  } finally {
    console[name] = real;
  }
  return lines;
}

/** A room's pass as the hosts check it (match/src/host/sign.js roomPass), with node:crypto. */
const passOf = (key, room) => createHmac('sha256', key).update(`WAM1-ROOM\n${room}`).digest().subarray(0, 16).toString('base64url');

/** A quick 1 v 1 on env: the seat of its second player. */
async function quickSeat(env, prefix) {
  const [a, b] = await players(env, 2, prefix);
  assert.equal((await ask(env, a, { mode: MODE.SOLO })).body.wait, true);
  clock.add(1000);
  const s = await ask(env, b, { mode: MODE.SOLO });
  assert.equal(s.status, 200, JSON.stringify(s.body));
  return s.body;
}

test('reports: a host\'s own key once set; the other host\'s key is refused', async () => {
  const { env } = setup(OWN_KEYS);
  const [a, b] = await players(env, 2);
  // each host's report verifies with its own key only: neither the other host's nor the shared one
  const seen = [];
  for (const [i, [host, key]] of [['cf', NODE_KEY], ['cf', SERVER_KEY], ['node', CF_KEY], ['node', SERVER_KEY], ['cf', CF_KEY], ['node', NODE_KEY]].entries()) {
    const r = await report(env, { id: reportId(), host, kind: 'result', row: row(`q-own${i}`, [[a, 0], [b, 1]]) }, { key });
    seen.push([host, r.status, r.body.err ?? r.body.applied]);
  }
  assert.deepEqual(seen, [['cf', 401, 'sig'], ['cf', 401, 'sig'], ['node', 401, 'sig'], ['node', 401, 'sig'], ['cf', 200, true], ['node', 200, true]]);
  assert.deepEqual(q(env, 'SELECT room, host FROM match_results ORDER BY room'), [{ room: 'q-own4', host: 'cf' }, { room: 'q-own5', host: 'node' }]);
  // a tampering report the same: the Node host's, signed with the Cloudflare host's key, bans nobody
  const t = { id: reportId(), host: 'node', kind: 'tamper', room: 'q-1', account: a.id, reason: 'FLOOD', evidence: 'FLOOD' };
  assert.equal((await report(env, t, { key: CF_KEY })).status, 401);
  assert.equal(q1(env, 'SELECT COUNT(*) AS n FROM match_actions').n, 0);
  assert.equal((await report(env, t, { key: NODE_KEY })).body.applied, true);
  // one host with its own key: the other one keeps the shared key, and only that
  const half = setup({ MATCH_SERVER_KEY_CF: CF_KEY }).env;
  const [c, d] = await players(half, 2, 'HALF');
  const statuses = [];
  for (const [i, [host, key]] of [['node', SERVER_KEY], ['node', CF_KEY], ['cf', SERVER_KEY], ['cf', CF_KEY]].entries()) {
    statuses.push((await report(half, { id: reportId(), host, kind: 'result', row: row(`q-half${i}`, [[c, 0], [d, 1]]) }, { key })).status);
  }
  assert.deepEqual(statuses, [200, 401, 401, 200]);
});

test('a report from the other host changes nothing and the bound host\'s report still applies', async () => {
  // (the shared key: both hosts' reports are signed right) the room is bound to the Cloudflare host
  const { env } = setup();
  const { a, b, tid } = await paidPair(env);
  const before = [coins(env, a), coins(env, b)];
  clock.add(SEC);
  for (const p of [a, b]) assert.equal((await ask(env, p, { tid })).status, 200);
  const room = paidRoomOf(env, tid);
  assert.equal(q1(env, 'SELECT host FROM match_paid WHERE tid = ?', tid).host, 'cf');
  let r;
  const lines = await linesOf('warn', async () => {
    r = await report(env, { id: reportId(), host: 'node', kind: 'result', row: row(room, [[a, 0, AIMBOT], [b, 1]], { winner: 0 }) });
  });
  assert.deepEqual([r.status, r.body.applied], [200, false]);
  assert.deepEqual(lines, [`wa-api: report from a host the room is not bound to (room ${room})`]);
  for (const t of ['match_results', 'match_trust', 'match_actions']) assert.equal(q1(env, `SELECT COUNT(*) AS n FROM ${t}`).n, 0, t);
  assert.deepEqual(votesOf(env, tid), [null, null]);
  assert.deepEqual(q1(env, 'SELECT verdict, reported FROM match_paid WHERE tid = ?', tid), { verdict: null, reported: 0 });
  assert.deepEqual(q1(env, 'SELECT state, first_report FROM challenges WHERE tid = ?', tid), { state: 'started', first_report: 0 });
  // the bound host's report of the room: its result, its verdict, the challenge settled
  const ok1 = await result(env, room, [[a, 0], [b, 1]], { winner: 1 });
  assert.deepEqual([ok1.status, ok1.body.applied], [200, true]);
  assert.deepEqual(q1(env, 'SELECT host, winner FROM match_results WHERE room = ?', room), { host: 'cf', winner: 1 });
  assert.deepEqual(stateOf(env, tid), ['done', 1, 'votes']);
  assert.deepEqual([coins(env, a), coins(env, b)], [before[0], before[1] + 20]);
  audit(env);
  clock.set(T0);
});

test('a verdict from another host than the room\'s is ignored (votes unchanged)', async () => {
  // the Node host reports a paid room not bound yet; between that report's first read and its
  // writes, a ticket binds the room to the Cloudflare host and both players take their seats
  const { env } = setup();
  const { a, b, tid } = await paidPair(env);
  const room = `t-${tid}-0123456789abcdef`;
  const batch = env.DB.batch.bind(env.DB);
  let bound = false;
  env.DB.batch = async (list) => {
    if (!bound) {
      bound = true;
      env.DB.db.prepare("INSERT INTO match_paid (tid, room, host, at) VALUES (?, ?, 'cf', ?)").run(tid, room, Date.now());
      for (const p of [a, b]) env.DB.db.prepare('INSERT INTO match_seats (tid, account, at) VALUES (?, ?, ?)').run(tid, p.id, Date.now());
    }
    return batch(list);
  };
  let r;
  try {
    r = await report(env, { id: reportId(), host: 'node', kind: 'result', row: row(room, [[a, 0], [b, 1]], { winner: 0 }) });
  } finally {
    env.DB.batch = batch;
  }
  assert.equal(bound, true);
  assert.deepEqual([r.status, r.body.applied], [200, true], 'its row kept: the room was bound to nobody when it came');
  assert.deepEqual(votesOf(env, tid), [null, null], 'the seated players\' votes are not its to give');
  assert.deepEqual(q1(env, 'SELECT host, verdict, reported FROM match_paid WHERE tid = ?', tid), { host: 'cf', verdict: null, reported: 0 });
  assert.deepEqual(q1(env, 'SELECT state, first_report FROM challenges WHERE tid = ?', tid), { state: 'started', first_report: 0 });
});

test('asks are signed with the host\'s own key', async () => {
  // hosts that take their own key only (each stand-in has one key), the asks they get kept
  const cf = fakeHost(CF_KEY);
  const node = fakeHost(NODE_KEY);
  const asked = [];
  const keep = (name, h) => ({
    fetch: async (req) => {
      asked.push({ name, headers: req.headers, body: new Uint8Array(await req.clone().arrayBuffer()) });
      return h.fetch(req);
    },
  });
  await withNode(keep('node', node), async () => {
    const { env } = setup({ MATCH: keep('cf', cf), MATCH_NODE_URL: 'https://node.test', ...OWN_KEYS });
    const [a, b, c] = await players(env, 3);
    assert.equal((await ask(env, a, { mode: MODE.SOLO })).body.wait, true);
    assert.equal((await ask(env, b, { mode: MODE.BR })).body.wait, true);
    assert.deepEqual([cf.mm.stats().waiting, node.mm.stats().waiting], [{ '1:n': 1 }, { '4:n': 1 }]);
    clock.add(1000);
    const sc = await ask(env, c, { mode: MODE.SOLO });
    assert.equal(sc.body.room, cf.made[0].id, 'a seat on the Cloudflare host');
    const signer = async (x) => {
      for (const [name, key] of [['cf', CF_KEY], ['node', NODE_KEY], ['shared', SERVER_KEY]]) {
        if (await checkSigned(key, x.headers, 'POST', '/v1/mm', x.body, Date.now())) return name;
      }
      return null;
    };
    assert.deepEqual(await Promise.all(asked.map(async (x) => [x.name, await signer(x)])), [['cf', 'cf'], ['node', 'node'], ['cf', 'cf']]);
    // wa-api with the shared key only: neither host takes its asks
    const shared = setup({ MATCH: cf, MATCH_NODE_URL: 'https://node.test' }).env;
    const [x, y] = await players(shared, 2, 'SHR');
    const errs = [];
    const lines = await linesOf('error', async () => {
      errs.push((await ask(shared, x, { mode: MODE.SOLO })).body.err, (await ask(shared, y, { mode: MODE.BR })).body.err);
    });
    assert.deepEqual(errs, ['match_off', 'match_off']);
    assert.deepEqual(lines, ['wa-api: the match host cf answered 401', 'wa-api: the match host node answered 401']);
  });
  clock.set(T0);
});

test('without own keys the shared key works as before', async () => {
  // nothing set, or set empty: both hosts' asks and reports with MATCH_SERVER_KEY, as before
  for (const vars of [{}, { MATCH_SERVER_KEY_CF: '', MATCH_SERVER_KEY_NODE: '' }]) {
    const node = fakeHost();
    await withNode(node, async () => {
      const { env, cf } = setup({ MATCH_NODE_URL: 'https://node.test', ...vars });
      const [a, b, c] = await players(env, 3);
      assert.equal((await ask(env, a, { mode: MODE.SOLO })).body.wait, true);
      assert.equal((await ask(env, b, { mode: MODE.BR })).body.wait, true);
      assert.deepEqual([cf.mm.stats().waiting, node.mm.stats().waiting], [{ '1:n': 1 }, { '4:n': 1 }]);
      clock.add(1000);
      const sc = await ask(env, c, { mode: MODE.SOLO });
      assert.equal(sc.body.url, `wss://wa-match.test/v1/match/${cf.made[0].id}`);
      for (const host of ['cf', 'node']) {
        const r = await report(env, { id: reportId(), host, kind: 'result', row: row(`q-shared-${host}`, [[a, 0], [b, 1]]) });
        assert.deepEqual([r.status, r.body.applied], [200, true], host);
      }
      const other = await report(env, { id: reportId(), host: 'cf', kind: 'result', row: row('q-shared-x', [[a, 0], [b, 1]]) }, { key: CF_KEY });
      assert.equal(other.status, 401, 'a key nobody set is no key');
    });
    clock.set(T0);
  }
});

test('hostKey and roomPass: wa-api uses the hosts\' own (one place), right for every env combination', () => {
  // src/match.js takes both from match/src/host/sign.js: they cannot drift apart
  assert.equal(hostKey, hostSign.hostKey);
  assert.equal(roomPass, hostSign.roomPass);
  // [MATCH_SERVER_KEY_CF, MATCH_SERVER_KEY_NODE, MATCH_SERVER_KEY] (null: not in env) -> [the
  // Cloudflare host's key, the Node host's key]: the known answers of match/src/host/sign.js hostKey
  const TABLE = [
    [['cf1', 'nd1', 'sh'], ['cf1', 'nd1']],
    [['cf1', 'nd1', null], ['cf1', 'nd1']],
    [['cf1', '', 'sh'], ['cf1', 'sh']],
    [['cf1', '', null], ['cf1', undefined]],
    [['cf1', null, 'sh'], ['cf1', 'sh']],
    [['cf1', null, null], ['cf1', undefined]],
    [['', 'nd1', 'sh'], ['sh', 'nd1']],
    [['', 'nd1', null], [undefined, 'nd1']],
    [['', '', 'sh'], ['sh', 'sh']],
    [['', '', null], [undefined, undefined]],
    [['', null, 'sh'], ['sh', 'sh']],
    [['', null, null], [undefined, undefined]],
    [[null, 'nd1', 'sh'], ['sh', 'nd1']],
    [[null, 'nd1', null], [undefined, 'nd1']],
    [[null, '', 'sh'], ['sh', 'sh']],
    [[null, '', null], [undefined, undefined]],
    [[null, null, 'sh'], ['sh', 'sh']],
    [[null, null, null], [undefined, undefined]],
  ];
  const envOf = (vals) =>
    Object.fromEntries(['MATCH_SERVER_KEY_CF', 'MATCH_SERVER_KEY_NODE', 'MATCH_SERVER_KEY'].map((k, i) => [k, vals[i]]).filter(([, v]) => v !== null));
  const rules = [['src/match.js', hostKey], ['match/src/host/sign.js', hostSign.hostKey]];
  for (const [where, rule] of rules) {
    for (const [vals, want] of TABLE) assert.deepEqual([rule(envOf(vals), 'cf'), rule(envOf(vals), 'node')], want, `${where} ${JSON.stringify(vals)}`);
    const all = { ...OWN_KEYS, MATCH_SERVER_KEY: 'sh' };
    for (const name of ['other', 'CF', 'toString', '__proto__', 'hasOwnProperty', undefined, null]) assert.equal(rule(all, name), undefined, `${where} ${String(name)}`);
    assert.equal(rule(undefined, 'cf'), undefined, where);
    assert.equal(rule({ MATCH_SERVER_KEY_CF: 5, MATCH_SERVER_KEY: 'sh' }, 'cf'), 'sh', `${where}: an own key that is not text is not set`);
  }
});

test('room pass: the url carries the pass when room_pass is on', async () => {
  // the known answer of match/test/sign.test.mjs (its key is this file's SERVER_KEY)
  const ROOM = 'q-0123456789abcdef01234567';
  assert.equal(await roomPass(SERVER_KEY, ROOM), 'syYGfhnPXuBAKP8nz76vXw');
  assert.equal(passOf(SERVER_KEY, ROOM), 'syYGfhnPXuBAKP8nz76vXw');
  assert.equal((await roomPass(SERVER_KEY, 'a'.repeat(41))).length, 22, 'the longest id with a pass fills the 64 characters');
  for (const id of ['a'.repeat(42), '', 'a b', null]) assert.equal(await roomPass(SERVER_KEY, id), null, String(id));
  for (const key of [undefined, '', 'short']) assert.equal(await roomPass(key, ROOM), null, String(key));
  // the shared key, then the Cloudflare host's own: a quick room's seat and a paid room's
  for (const [key, vars] of [[SERVER_KEY, {}], [CF_KEY, { MATCH_SERVER_KEY_CF: CF_KEY }]]) {
    const cf = fakeHost(key);
    const { env } = setup({ MATCH: cf, ...vars });
    setCfg(env, 'room_pass', true);
    const seat = await quickSeat(env, 'PASS');
    const room = cf.made[0].id;
    assert.equal(seat.url, `wss://wa-match.test/v1/match/${room}_${passOf(key, room)}`);
    assert.equal(seat.room, room, 'the room id itself as before');
    assert.equal((await readTicket(TICKET_KEY, seat.ticket)).room, room, 'the ticket names the room, without its pass');
    const { a, tid } = await paidPair(env);
    const sa = await ask(env, a, { tid });
    const paid = paidRoomOf(env, tid);
    assert.equal(sa.body.url, `wss://wa-match.test/v1/match/${paid}_${passOf(key, paid)}`);
    assert.equal(sa.body.url.length - 'wss://wa-match.test/v1/match/'.length, 35 + 1 + 22);
    clock.set(T0);
  }
  // a room id with no room for its pass: no seat while room_pass is on (the host would refuse it)
  const long = 'r'.repeat(42);
  const host = { fetch: async () => new Response(JSON.stringify({ ok: true, room: long, slot: 0, team: 0, mode: MODE.SOLO })) };
  const { env } = setup({ MATCH: host });
  const [p] = await players(env, 1, 'LONG');
  setCfg(env, 'room_pass', true);
  assert.deepEqual([(await ask(env, p, { mode: MODE.SOLO })).status, (await ask(env, p, { mode: MODE.SOLO })).body.err], [503, 'match_off']);
  setCfg(env, 'room_pass', false);
  assert.equal((await ask(env, p, { mode: MODE.SOLO })).body.url, `wss://wa-match.test/v1/match/${long}`);
});

test('off: the url is as before', async () => {
  for (const v of [undefined, false]) {
    const { env, cf } = setup();
    if (v !== undefined) setCfg(env, 'room_pass', v);
    const seat = await quickSeat(env, 'OFF');
    assert.equal(seat.url, `wss://wa-match.test/v1/match/${cf.made[0].id}`);
    const { a, tid } = await paidPair(env);
    assert.equal((await ask(env, a, { tid })).body.url, `wss://wa-match.test/v1/match/${paidRoomOf(env, tid)}`);
    clock.set(T0);
  }
});

test('node-host urls never carry a pass', async () => {
  const node = fakeHost();
  await withNode(node, async () => {
    // the Node host alone: a quick room's seat and a paid room's
    const alone = setup({ MATCH_CF_URL: undefined, MATCH: undefined, MATCH_NODE_URL: 'https://node.test' }).env;
    setCfg(alone, 'room_pass', true);
    const seat = await quickSeat(alone, 'NODE');
    assert.equal(seat.url, `wss://node.test/v1/match/${node.made[0].id}`);
    const { a, tid } = await paidPair(alone);
    assert.equal((await ask(alone, a, { tid })).body.url, `wss://node.test/v1/match/${paidRoomOf(alone, tid)}`);
    clock.set(T0);
    // next to a Cloudflare host: a paid room bound to the Node host has no pass, the Cloudflare one has
    const both = setup({ MATCH_NODE_URL: 'https://node.test' });
    setCfg(both.env, 'room_pass', true);
    const { a: p, tid: t } = await paidPair(both.env);
    const room = `t-${t}-00112233445566aa`;
    both.env.DB.db.prepare("INSERT INTO match_paid (tid, room, host, at) VALUES (?, ?, 'node', ?)").run(t, room, Date.now());
    const sp = await ask(both.env, p, { tid: t });
    assert.equal(sp.status, 200, JSON.stringify(sp.body));
    assert.equal(sp.body.url, `wss://node.test/v1/match/${room}`);
    const next = await quickSeat(both.env, 'NEXT');
    assert.equal(next.url, `wss://wa-match.test/v1/match/${next.room}_${passOf(SERVER_KEY, next.room)}`);
  });
  clock.set(T0);
});

test('room_pass and the Cloudflare host: with it on, every seat\'s url reaches its room on the real Worker; unset or off, the host makes no match (match_off), and a url with its pass still leads back to its room', async () => {
  // wa-match's Worker (handle) and its matchmaker, as deployed, over the game's database (its D1
  // binding: the host reads room_pass itself); the rooms' objects stand in, answering a socket with
  // their name
  const made = [];
  const host = { MATCH_SERVER_KEY_CF: CF_KEY, MATCH_TICKET_KEY: TICKET_KEY };
  host.ROOM = {
    idFromName: (name) => ({ name }),
    get: (id) => ({ make: async (config) => (made.push(config), true), fetch: async () => new Response(`the room ${id.name}`) }),
  };
  const mm = new (makeMatchmakerObject(Base))(new FakeCtx(), host);
  host.MM = { idFromName: (name) => ({ name }), get: () => mm };
  const env = makeEnv({ MATCH_TICKET_KEY: TICKET_KEY, MATCH_SERVER_KEY_CF: CF_KEY, MATCH_CF_URL: 'https://wa-match.test', MATCH: { fetch: (req) => handle(req, host) } });
  host.DB = env.DB;
  const socket = async (url) => {
    const res = await handle(new Request(url.replace(/^wss:/, 'https:'), { headers: { upgrade: 'websocket' } }), host);
    return res.status === 200 ? res.text() : res.status;
  };
  const before = [];
  for (const [step, v] of [['unset', undefined], ['off', false], ['on', true], ['off again', false], ['on again', true]]) {
    if (v !== undefined) setCfg(env, 'room_pass', v);
    clock.add(PASS_TTL); // the host's copy of the setting is read again
    if (v === true) {
      const seat = await quickSeat(env, `RP${before.length}`);
      assert.equal(seat.url, `wss://wa-match.test/v1/match/${seat.room}_${passOf(CF_KEY, seat.room)}`, step);
      assert.equal(await socket(`wss://wa-match.test/v1/match/${seat.room}`), 404, `${step}: the room id alone`);
      before.push(seat);
    } else {
      const [p] = await players(env, 1, `RPOFF${step.length}`);
      const no = await ask(env, p, { mode: MODE.SOLO });
      assert.deepEqual([no.status, no.body.err], [503, 'match_off'], step);
    }
    for (const b of before) assert.equal(await socket(b.url), `the room ${b.room}`, `${step}: ${b.url}`);
  }
  assert.deepEqual(made.map((c) => c.id), before.map((b) => b.room), 'each room made on its host first');
  clock.set(T0);
});

test('end to end: a ticket lets a phone into the real room; its kick bans, its result lands; the next ticket is refused', async () => {
  // wa-match as deployed: its Worker, its matchmaker and real room objects (stand-ins for the
  // runtime), its reports to wa-api through the API binding
  const objects = new Map();
  const host = { MATCH_SERVER_KEY_CF: SERVER_KEY, MATCH_TICKET_KEY: TICKET_KEY };
  host.ROOM = {
    idFromName: (name) => ({ name }),
    get: (id) => {
      if (!objects.has(id.name)) objects.set(id.name, new (makeRoomObject(CfBase))(new FakeCtx(), host));
      return objects.get(id.name);
    },
  };
  const mm = new (makeMatchmakerObject(CfBase))(new FakeCtx(), host);
  host.MM = { idFromName: (name) => ({ name }), get: () => mm };
  const env = makeEnv({ MATCH_TICKET_KEY: TICKET_KEY, MATCH_SERVER_KEY: SERVER_KEY, MATCH_CF_URL: 'https://wa-match.test', MATCH: { fetch: (req) => handle(req, host) } });
  host.API = { fetch: (req) => worker.fetch(req, env) };
  const until = async (cond, what) => {
    const end = performance.now() + 10_000;                 // (by a clock that no test sets)
    while (!cond() && performance.now() < end) await new Promise((r) => setImmediate(r));
    assert.ok(cond(), what);
  };
  const [a, b] = await players(env, 2);
  await ask(env, a, { mode: MODE.SOLO });
  clock.add(1000);
  const tb = (await ask(env, b, { mode: MODE.SOLO })).body;
  const ta = (await ask(env, a, { mode: MODE.SOLO })).body;
  assert.equal(ta.room, tb.room);
  const obj = objects.get(ta.room);
  assert.ok(obj && obj.room, 'made on its own object');
  const sockets = [];
  for (const t of [ta, tb]) {
    const ws = new FakeSocket();
    obj.take(ws);
    obj.webSocketMessage(ws, encodeClient({ type: CT.HELLO, proto: PROTO, numbers: NUMBERS_V, ticket: t.ticket }).slice().buffer);
    sockets.push(ws);
  }
  await until(() => sockets.every((ws) => ws.got.length > 0), 'both tickets checked');
  assert.deepEqual(sockets.map((ws) => [ws.got[0].type, ws.got[0].you]), [[S.WELCOME, 0], [S.WELCOME, 1]]);
  for (const ws of sockets) obj.webSocketMessage(ws, encodeClient({ type: CT.READY, ready: 1 }).slice().buffer);
  // a's phone sends what no honest client does: kicked and banned; b wins (a left)
  obj.webSocketMessage(sockets[0], 'a text frame');
  assert.equal(sockets[0].last(S.KICK).reason, KICK.BAD_MESSAGE);
  assert.deepEqual([sockets[1].last(S.RESULT).winner, sockets[1].last(S.RESULT).reason], [1, 1]);
  await until(() => obj.outbox.size === 0 && obj.outbox.sending === null, 'both reports taken by wa-api');
  const res = q1(env, 'SELECT room, report, host, mode, reason, winner, players FROM match_results');
  assert.deepEqual(res, { room: ta.room, report: `${ta.room}:r`, host: 'cf', mode: MODE.SOLO, reason: 1, winner: 1, players: 2 });
  const act = q1(env, 'SELECT report, account, reason, level, room FROM match_actions');
  assert.deepEqual(act, { report: `${ta.room}:t:0:${a.id}`, account: a.id, reason: 'BAD_MESSAGE', level: 1, room: ta.room });
  assert.equal(q1(env, 'SELECT matches FROM match_trust WHERE account = ?', b.id).matches, 1, 'b played it to the end');
  const again = await ask(env, a, { mode: MODE.SOLO, q: 'q-again' });
  assert.deepEqual([again.status, again.body.err, again.body.level], [403, 'banned', 1]);
  assert.equal(again.body.until, Math.floor(Date.now() / 1000) + DAY_S);
  obj.room._close();
  await until(() => obj.ctx.storage.kept() === null, 'the room object emptied its storage');
  clock.set(T0);
});

test('end to end on the Node host: wa-api asks it over HTTP, phones play over real WebSockets, its report lands', async () => {
  // the Node host as a VM runs it (src/node/), its reports to wa-api's own handler
  let env = null;
  const store = new NodeStore({
    file: ':memory:', key: SERVER_KEY,
    post: (path, headers, body) => worker.fetch(new Request(`http://wa.test${path}`, { method: 'POST', headers, body }), env),
  });
  const node = new NodeHost({ ticketKey: TICKET_KEY, serverKey: SERVER_KEY, store, log: () => {} });
  const { port } = await node.listen(0, '127.0.0.1');
  env = makeEnv({ MATCH_TICKET_KEY: TICKET_KEY, MATCH_SERVER_KEY: SERVER_KEY, MATCH_NODE_URL: `http://127.0.0.1:${port}` });
  const until = async (cond, what) => {
    for (let i = 0; i < 2000 && !cond(); i++) await new Promise((r) => setTimeout(r, 5));
    assert.ok(cond(), what);
  };
  try {
    const [a, b] = await players(env, 2);
    await ask(env, a, { mode: MODE.SOLO });
    clock.add(1000);
    const tb = (await ask(env, b, { mode: MODE.SOLO })).body;
    const ta = (await ask(env, a, { mode: MODE.SOLO })).body;
    assert.equal(ta.url, `ws://127.0.0.1:${port}/v1/match/${ta.room}`);
    assert.equal(tb.url, ta.url);
    assert.ok(node.rooms.get(ta.room), 'made on the Node host');
    const phones = [ta, tb].map((t) => {
      const ws = new WebSocket(t.url);
      ws.binaryType = 'arraybuffer';
      const ph = { ws, got: [], code: null };
      ws.onmessage = (e) => ph.got.push(decodeServer(new Uint8Array(e.data)));
      ws.onclose = (e) => (ph.code = e.code);
      ph.open = new Promise((ok) => (ws.onopen = ok));
      ph.send = (msg) => ws.send(encodeClient(msg));
      ph.last = (type) => ph.got.filter((m) => m.type === type).at(-1);
      return ph;
    });
    await Promise.all(phones.map((ph) => ph.open));
    phones.forEach((ph, i) => ph.send({ type: CT.HELLO, proto: PROTO, numbers: NUMBERS_V, ticket: [ta, tb][i].ticket }));
    await until(() => phones.every((ph) => ph.last(S.WELCOME)), 'both tickets checked');
    assert.deepEqual(phones.map((ph) => ph.last(S.WELCOME).you), [0, 1]);
    phones.forEach((ph) => ph.send({ type: CT.READY, ready: 1 }));
    await until(() => phones[0].got.some((m) => m.type === S.ROUND && m.round === 1), 'the round began');
    phones[1].send({ type: CT.LEAVE });
    await until(() => phones[0].last(S.RESULT) && phones[1].code !== null, 'b left: a wins');
    assert.deepEqual([phones[0].last(S.RESULT).winner, phones[0].last(S.RESULT).reason, phones[1].code], [0, 1, 4000 + KICK.LEFT]);
    await until(() => store.outbox.size === 0 && store.outbox.sending === null, 'reported to wa-api');
    const res = q1(env, 'SELECT room, report, host, mode, reason, winner, players FROM match_results');
    assert.deepEqual(res, { room: ta.room, report: `${ta.room}:r`, host: 'node', mode: MODE.SOLO, reason: 1, winner: 0, players: 2 });
    assert.equal(q1(env, 'SELECT matches FROM match_trust WHERE account = ?', a.id).matches, 1, 'a played it to the end');
    assert.equal(q1(env, 'SELECT COUNT(*) AS n FROM match_actions').n, 0, 'nobody punished for leaving');
    phones[0].ws.close();
  } finally {
    await node.stop();
    clock.set(T0);
  }
});

// Every table and index (type, name, sql) of a database with the migrations up to `last`.
const schemaUpTo = (last) => {
  const DB = new D1Shim();
  for (const f of MIGRATION_FILES.filter((x) => x <= last)) DB.db.exec(migrationSql(f));
  return DB.db.prepare("SELECT type, name, sql FROM sqlite_master WHERE name NOT LIKE 'sqlite_%' ORDER BY name").all().map((r) => ({ ...r }));
};

test('migration 0011: new tables only; every earlier table and index exactly as it was', () => {
  const upTo = schemaUpTo;
  const f11 = MIGRATION_FILES.find((f) => f.startsWith('0011'));
  assert.equal(f11, '0011_match_results.sql');
  const prev = MIGRATION_FILES[MIGRATION_FILES.indexOf(f11) - 1];
  const before = upTo(prev);
  const after = upTo(f11);
  for (const o of before) assert.deepEqual(after.find((x) => x.name === o.name), o, o.name);
  const added = after.filter((o) => !before.some((x) => x.name === o.name)).map((o) => o.name);
  assert.ok(added.every((n) => n.startsWith('match_')), added.join());
  assert.deepEqual(added.filter((n) => !n.includes('_at') && !n.includes('_account') && !n.includes('_reason')).sort(),
    ['match_actions', 'match_breaker', 'match_paid', 'match_results', 'match_trust']);
});

test('migration 0013: the table match_seats only; every earlier table and index exactly as it was', () => {
  const f13 = MIGRATION_FILES.find((f) => f.startsWith('0013'));
  assert.equal(f13, '0013_match_seats.sql');
  const before = schemaUpTo(MIGRATION_FILES[MIGRATION_FILES.indexOf(f13) - 1]);
  const after = schemaUpTo(f13);
  for (const o of before) assert.deepEqual(after.find((x) => x.name === o.name), o, o.name);
  assert.deepEqual(after.filter((o) => !before.some((x) => x.name === o.name)).map((o) => [o.type, o.name]), [['table', 'match_seats']]);
});
