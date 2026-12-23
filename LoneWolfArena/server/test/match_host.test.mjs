// The setting match_host (src/match.js hostFor, ticket): which match server makes the new rooms of up to 8 players,
// Cloudflare's or the machine's, changed while people play. What runs, waits in a lobby or is paid for stays where it
// is and is found there; what begins, begins on the server that is chosen now.
import { after, before, test } from 'node:test';
import assert from 'node:assert/strict';
import { MODE, PROTO } from '../match/src/core/codec.js';
import { NUMBERS_V } from '../match/src/core/gen/weapons.js';
import { MM } from '../match/src/core/matchmaker.js';
import { handle } from '../match/src/cf/room_do.js';
import { makeMatchmakerObject } from '../match/src/cf/mm_do.js';
import { signedJson } from '../match/src/host/sign.js';
import { readTicket } from '../match/src/host/ticket.js';
import { hostFor } from '../src/match.js';
import worker from '../src/index.js';
import { MIN, SEC, T0, audit, challenge, clock, coins, makeEnv, makeKeys, players, post, q1, setCfg, startWith } from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(24);
});
after(() => clock.restore());

const TICKET_KEY = 'test-only-ticket-key-0123456789abcdef';
const KEYS = { cf: 'test-only-cf-host-key-0123456789abcdef', node: 'test-only-node-host-key-0123456789abcdef' };
const OTHER = { cf: 'node', node: 'cf' };

class Base {
  constructor(ctx, env) {
    this.ctx = ctx;
    this.env = env;
  }
}

/** A match server: a matchmaker as both have it, the rooms it made, every ask it got; down: it does not answer. */
function server(key) {
  const s = { made: [], asks: [], down: false };
  const env = {
    MATCH_SERVER_KEY_CF: key, MATCH_TICKET_KEY: TICKET_KEY,
    ROOM: { idFromName: (name) => ({ name }), get: () => ({ make: async (config) => (s.made.push(config), true) }) },
  };
  const mm = new (makeMatchmakerObject(Base))({}, env);
  env.MM = { idFromName: (name) => ({ name }), get: () => mm };
  s.waiting = () => mm.stats().waiting;
  s.fetch = async (req) => {
    if (s.down) throw new TypeError('connection refused');
    s.asks.push(await req.clone().json());
    return handle(req, env);
  };
  return s;
}

/** wa-api with both servers, the setting at `first`; ask(player, body), switchTo(host), and how a test ends. */
function world(t, first, vars = {}) {
  clock.set(T0);
  const on = { cf: server(KEYS.cf), node: server(KEYS.node) };
  const real = globalThis.fetch;
  globalThis.fetch = (req) => (new URL(req.url).host === 'node.test' ? on.node.fetch(req) : real(req));
  t.after(() => {
    globalThis.fetch = real;
    clock.set(T0);
  });
  const env = makeEnv({
    MATCH_TICKET_KEY: TICKET_KEY, MATCH_SERVER_KEY_CF: KEYS.cf, MATCH_SERVER_KEY_NODE: KEYS.node,
    MATCH_CF_URL: 'https://wa-match.test', MATCH: { fetch: (r) => on.cf.fetch(r) }, MATCH_NODE_URL: 'https://node.test', ...vars,
  });
  const w = { env, on };
  w.switchTo = (host) => {
    env.DB.db.prepare("INSERT INTO config (k, v, at, by) VALUES ('match_host', ?1, ?2, 'owner') ON CONFLICT (k) DO UPDATE SET v = excluded.v, at = excluded.at").run(JSON.stringify(host), Date.now());
    setCfg(env, 'notice', String(Date.now()));     // (what this isolate remembers of the settings is read again)
  };
  w.ask = async (p, body, q = `q-${p.name}`) => {
    const r = await post(env, p, '/v1/match/ticket', { proto: PROTO, numbers: NUMBERS_V, q, ...body });
    return { status: r.status, ...r.body };
  };
  /** Whose address a seat's url is. */
  w.at = (seat) => ({ 'wa-match.test': 'cf', 'node.test': 'node' })[new URL(seat.url).host];
  if (first !== undefined) w.switchTo(first);
  clock.add(MM.CODE_MS + MM.KEEP_MS + SEC);        // (long ago)
  return w;
}

/** A quick 1 v 1 of two players: both seats. */
async function quick(w, a, b, q) {
  assert.equal((await w.ask(a, { mode: MODE.SOLO }, q)).wait, true);
  clock.add(100);
  const sb = await w.ask(b, { mode: MODE.SOLO }, q);
  assert.ok(sb.room, JSON.stringify(sb));
  return [await w.ask(a, { mode: MODE.SOLO }, q), sb];
}

test('where a new room is made: BR on the machine only; every other on the server chosen, or on the one there is', () => {
  const [cf, node] = [{ name: 'cf' }, { name: 'node' }];
  for (const [hosts, chosen, up8, br] of [
    [{ cf, node }, undefined, cf, node], [{ cf, node }, 'cf', cf, node], [{ cf, node }, 'node', node, node],
    [{ cf }, 'cf', cf, null], [{ cf }, 'node', cf, null], [{ node }, 'cf', node, node], [{ node }, 'node', node, node], [{}, 'node', null, null],
  ]) {
    for (const mode of [0, MODE.SOLO, MODE.DUO, MODE.SQUAD]) assert.equal(hostFor(hosts, mode, chosen), up8);
    assert.equal(hostFor(hosts, MODE.BR, chosen), br);
  }
});

for (const from of ['cf', 'node']) {
  const to = OTHER[from];

  test(`${from} to ${to} while a quick match runs: its players find their seats where they are, everybody else plays on ${to}`, async (t) => {
    const w = world(t, from);
    const [a, b, c, d] = await players(w.env, 4, 'RUN');
    const [sa, sb] = await quick(w, a, b, 'q-first');
    assert.deepEqual([w.at(sa), w.at(sb), sa.room], [from, from, sb.room]);
    w.switchTo(to);
    // a player whose game was closed asks for his seat again: the same one, with a new ticket
    clock.add(MIN);
    const again = await w.ask(a, { mode: MODE.SOLO }, 'q-first');
    assert.deepEqual([again.room, again.slot, again.team, again.url], [sa.room, sa.slot, sa.team, sa.url]);
    assert.equal((await readTicket(TICKET_KEY, again.ticket)).room, sa.room);
    assert.deepEqual(w.on[to].waiting(), {}, 'and he waits for no other match');
    // everybody else
    const [sc] = await quick(w, c, d, 'q-other');
    assert.equal(w.at(sc), to);
    // his next search
    clock.add(10 * MIN);
    const [next] = await quick(w, a, b, 'q-next');
    assert.equal(w.at(next), to);
    assert.deepEqual([w.on[from].made.length, w.on[to].made.length], [1, 2]);
  });

  test(`${from} to ${to} while a player waits: he meets the next one on ${to}`, async (t) => {
    const w = world(t, from);
    const [a, b] = await players(w.env, 2, 'WAIT');
    assert.equal((await w.ask(a, { mode: MODE.SOLO })).wait, true);
    w.switchTo(to);
    clock.add(2 * SEC);
    assert.equal((await w.ask(a, { mode: MODE.SOLO })).wait, true);
    assert.deepEqual([w.on[from].waiting(), w.on[to].waiting()], [{}, { '1:n': 1 }], 'he waits in one place only');
    clock.add(2 * SEC);
    const [sa, sb] = await quick(w, a, b);
    assert.deepEqual([w.at(sa), sa.room], [to, sb.room]);
    assert.deepEqual([w.on[from].made.length, w.on[to].made.length], [0, 1]);
  });

  test(`${from} to ${to} while friends gather: their lobby, its code and its match stay on ${from}; a new code is made on ${to}`, async (t) => {
    const w = world(t, from);
    const [a, b, c] = await players(w.env, 3, 'CODE');
    const { code } = await w.ask(a, { code: 'new' });
    assert.match(code, /^[1-9][0-9]{5}$/);
    w.switchTo(to);
    clock.add(2 * SEC);
    assert.equal((await w.ask(a, { code })).code, code);
    assert.equal((await w.ask(b, { code })).members.length, 2);
    assert.deepEqual([(await w.ask(b, { code, start: true })).err, (await w.ask(c, { code: code === '999999' ? '999998' : '999999' })).err], ['owner', 'code']);
    const seat = await w.ask(a, { code, start: true });
    assert.equal(w.at(seat), from);
    clock.add(5 * MIN);
    for (const p of [a, b]) assert.equal((await w.ask(p, { code })).room, seat.room, 'both find it again');
    assert.equal((await w.ask(a, { code: 'new' })).room, seat.room, 'also by the ask it began with');
    const fresh = await w.ask(c, { code: 'new' });
    assert.ok(fresh.code);
    assert.equal(w.on[to].asks.filter((x) => x.code === 'new').length, 1);
  });

  test(`${from} to ${to} while a paid room runs: it stays on ${from} for every player and its result counts; the next one is made on ${to}`, async (t) => {
    const w = world(t, from);
    const { env } = w;
    const [a, b, c, d] = await players(env, 4, 'PAID');
    const tid = await challenge(env, a, [b], { fee: 10, app: 'unity' });
    await startWith(env, a, tid, [[a, 0], [b, 1]]);
    assert.deepEqual(w.on[from].asks.map((x) => [x.account, x.leave]), [[a.id, true]], 'START asks the server chosen then');
    const sa = await w.ask(a, { tid });
    assert.deepEqual([w.at(sa), q1(env, 'SELECT host FROM match_paid WHERE tid = ?', tid).host], [from, from]);
    w.switchTo(to);
    clock.add(5 * SEC);
    const sb = await w.ask(b, { tid });
    assert.deepEqual([sb.url, sb.room], [sa.url, sa.room]);
    assert.equal(w.on[to].asks.length, 0, 'nobody else is asked about it');
    // the next room, started and seated after the switch
    const next = await challenge(env, c, [d], { fee: 10, app: 'unity', code: '222222' });
    await startWith(env, c, next, [[c, 0], [d, 1]]);
    assert.deepEqual(w.on[to].asks.map((x) => [x.account, x.leave]), [[c.id, true]]);
    assert.equal(w.at(await w.ask(c, { tid: next })), to);
    // the first one's result, from the server it is on
    clock.add(3 * MIN);
    const row = {
      room: sa.room, mode: MODE.SOLO, winner: 0, reason: 0, endTick: 9000, lateTicks: 0,
      players: [a, b].map((p, slot) => ({ slot, team: slot, account: p.id, joined: true, left: false, kills: 0, deaths: 0, damage: 0, headshots: 0, flags: 0, counts: {}, measures: null })),
    };
    const s = await signedJson(KEYS[from], 'POST', '/v1/match/report', { id: `${sa.room}:r`, host: from, kind: 'result', row }, Date.now());
    assert.equal((await worker.fetch(new Request('http://wa.test/v1/match/report', { method: 'POST', headers: s.headers, body: s.body }), env)).status, 200);
    assert.equal(q1(env, 'SELECT state FROM challenges WHERE tid = ?', tid).state, 'done');
    assert.ok(coins(env, a) > coins(env, b));
    audit(env);
  });

  test(`${from} to ${to} because ${from} is down: nobody waits for it, and it is asked once in half a minute at most`, async (t) => {
    const w = world(t, from);
    const [a, b, c, d] = await players(w.env, 4, 'DOWN');
    await quick(w, a, b, 'q-first');
    w.on[from].down = true;
    w.switchTo(to);
    clock.add(SEC);
    let tried = 0;
    w.on[from].fetch = async () => {
      tried++;
      throw new TypeError('connection refused');
    };
    t.mock.method(console, 'error', () => {});
    const [sc] = await quick(w, c, d, 'q-1');
    assert.deepEqual([w.at(sc), tried], [to, 1]);
    clock.add(31 * SEC);
    const [next] = await quick(w, a, b, 'q-2');
    assert.deepEqual([w.at(next), tried], [to, 2]);
    assert.equal((await w.ask(a, { code: '123456' })).err, 'code');
  });
}

test('BR stays on the machine whatever is chosen, and Cloudflare is not asked about it', async (t) => {
  const w = world(t, 'cf');
  const [a] = await players(w.env, 1, 'BR');
  for (const host of ['node', 'cf']) {
    w.switchTo(host);
    clock.add(SEC);
    assert.equal((await w.ask(a, { mode: MODE.BR })).wait, true);
  }
  assert.deepEqual([w.on.cf.asks.length, w.on.node.asks.length], [0, 2]);
});

test('the other server is asked for as long as anything from before the switch can be there, and then no more; nor was it ever before a switch', async (t) => {
  const w = world(t);
  const [a, b] = await players(w.env, 2, 'LONG');
  await quick(w, a, b, 'q-0');
  assert.deepEqual([w.on.cf.made.length, w.on.node.asks.length], [1, 0], 'never changed: as before, Cloudflare first');
  w.switchTo('node');
  clock.add(MM.CODE_MS + MM.KEEP_MS - 5 * SEC);
  await quick(w, a, b, 'q-1');
  assert.ok(w.on.cf.asks.length > 3);
  clock.add(10 * SEC);
  const n = w.on.cf.asks.length;
  await quick(w, a, b, 'q-2');
  assert.deepEqual([w.on.cf.asks.length, w.on.node.made.length], [n, 2]);
});

test('with one server set up, the setting changes nothing', async (t) => {
  const cf = world(t, 'cf', { MATCH_NODE_URL: undefined });
  const [a, b] = await players(cf.env, 2, 'ONE');
  cf.switchTo('node');
  assert.equal(cf.at((await quick(cf, a, b, 'q-1'))[0]), 'cf');
  const node = world(t, 'node', { MATCH_CF_URL: undefined, MATCH: undefined });
  const [c, d] = await players(node.env, 2, 'ONLY');
  node.switchTo('cf');
  assert.equal(node.at((await quick(node, c, d, 'q-1'))[0]), 'node');
});
