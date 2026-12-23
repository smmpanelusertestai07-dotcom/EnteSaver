// NEW ONLINE MATCHES off (match_open), or a maintenance, right after the owner chose the other match server (match_host):
// a match under way goes on where it is, and nothing new is begun on either (src/match.js ticket).
import { after, before, test } from 'node:test';
import assert from 'node:assert/strict';
import { MODE, PROTO } from '../match/src/core/codec.js';
import { NUMBERS_V } from '../match/src/core/gen/weapons.js';
import { MM } from '../match/src/core/matchmaker.js';
import { handle } from '../match/src/cf/room_do.js';
import { makeMatchmakerObject } from '../match/src/cf/mm_do.js';
import { Base, FakeCtx } from '../match/test/cf_fakes.mjs';
import { MIN, SEC, T0, clock, makeEnv, makeKeys, players, post, setCfg } from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(24);
});
after(() => clock.restore());

const TICKET_KEY = 'test-only-ticket-key-0123456789abcdef';
const KEYS = { cf: 'test-only-cf-host-key-0123456789abcdef', node: 'test-only-node-host-key-0123456789abcdef' };
const OTHER = { cf: 'node', node: 'cf' };

/** A match server: a matchmaker as both have it, the rooms it made, every ask it got; down: it does not answer. */
function server(key) {
  const s = { made: [], asks: [], down: false };
  const env = {
    MATCH_SERVER_KEY_CF: key, MATCH_TICKET_KEY: TICKET_KEY,
    ROOM: { idFromName: (name) => ({ name }), get: () => ({ make: async (config) => (s.made.push(config), true) }) },
  };
  const mm = new (makeMatchmakerObject(Base))(new FakeCtx(), env);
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

for (const from of ['cf', 'node']) {
  const to = OTHER[from];
  for (const [what, key, value, answer] of [['the switch off', 'match_open', false, [403, 'off']], ['a maintenance', 'maintenance', 'Back at 6 pm', [503, 'maintenance']]]) {
    test(`${what} right after ${from} to ${to}: the players of a running match find their seats, who waits or searches is refused and waits nowhere`, async (t) => {
      const w = world(t, from);
      const [a, b, c, d] = await players(w.env, 4, 'SHUT');
      const [sa, sb] = await quick(w, a, b, 'q-first');
      assert.equal((await w.ask(c, { mode: MODE.SOLO })).wait, true);
      w.switchTo(to);
      setCfg(w.env, key, value);
      clock.add(MIN);
      for (const [p, seat] of [[a, sa], [b, sb]]) {
        const again = await w.ask(p, { mode: MODE.SOLO }, 'q-first');
        assert.deepEqual([again.room, again.slot, again.team, again.url], [seat.room, seat.slot, seat.team, seat.url]);
      }
      for (const [p, body] of [[c, { mode: MODE.SOLO }], [d, { mode: MODE.SOLO }], [d, { code: 'new' }], [a, { mode: MODE.SOLO }]]) {
        const r = await w.ask(p, body, p === a ? 'q-next' : `q-${p.name}`);
        assert.deepEqual([r.status, r.err], answer);
      }
      assert.deepEqual([w.on[from].waiting(), w.on[to].waiting()], [{}, {}]);
      assert.deepEqual([w.on[from].made.length, w.on[to].made.length], [1, 0]);
      // open again: on the server that is chosen now
      setCfg(w.env, key, key === 'match_open' ? true : '');
      clock.add(MIN);
      const [next] = await quick(w, c, d, 'q-open');
      assert.equal(w.at(next), to);
    });
  }
}
