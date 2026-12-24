// SEARCHES COUNTED (src/match.js countSearches, migration 0024): what a match host tells of the searches beside its answers
// is added up, ten minutes a row; it never holds a search up.
import { after, before, test } from 'node:test';
import assert from 'node:assert/strict';
import { MODE, PROTO } from '../match/src/core/codec.js';
import { NUMBERS_V } from '../match/src/core/gen/weapons.js';
import { makeMatchmakerObject } from '../match/src/cf/mm_do.js';
import { handle } from '../match/src/cf/room_do.js';
import { SEARCHES } from '../match/src/host/searches.js';
import { Base, FakeCtx } from '../match/test/cf_fakes.mjs';
import { MIN, SEC, T0, clock, makeEnv, makeKeys, players, post, q } from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(8);
});
after(() => clock.restore());

const KEYS = { MATCH_TICKET_KEY: 'test-only-ticket-key-0123456789abcdef', MATCH_SERVER_KEY_CF: 'test-only-cf-host-key-0123456789abcdef' };

/** wa-api with the match host at Cloudflare; said(): what the host tells of the searches instead (undefined: as it is). */
function world(said = () => undefined) {
  clock.set(T0);
  const host = { ...KEYS, ROOM: { idFromName: (name) => name, get: () => ({ make: async () => true }) } };
  const mm = new (makeMatchmakerObject(Base))(new FakeCtx(), host);
  host.MM = { idFromName: (name) => name, get: () => mm };
  const env = makeEnv({
    ...KEYS, MATCH_CF_URL: 'https://wa-match.test',
    MATCH: { fetch: async (r) => {
      const a = await handle(r, host);
      if (said() !== undefined) a.headers.set(SEARCHES, said());
      return a;
    } },
  });
  const ask = async (p, body) => {
    const r = await post(env, p, '/v1/match/ticket', { proto: PROTO, numbers: NUMBERS_V, q: `q-${p.name}`, mode: MODE.SOLO, ...body });
    assert.equal(r.status, 200, JSON.stringify(r.body));
    return r.body;
  };
  const rows = () => q(env, 'SELECT * FROM search_slots ORDER BY slot, host, mode').map((r) => ({ ...r }));
  return { env, ask, rows };
}

const DAY = 24 * 60 * MIN;
const SLOT = Math.floor(T0 / (10 * MIN));
const row = (slot, mode, begun, seated, gone, wait_s) => ({ slot, host: 'cf', mode, begun, seated, gone, wait_s });

test('a search that finds its match, one that is given up, and the next ten minutes: one row each, added up', async () => {
  const w = world();
  const [a, b, c] = await players(w.env, 3, 'SEEK');
  clock.set((SLOT + 1) * 10 * MIN);
  assert.equal((await w.ask(a)).wait, true);
  clock.add(4 * SEC);
  assert.ok((await w.ask(b)).room);
  await w.ask(c, { mode: MODE.DUO });
  clock.add(SEC);
  await w.ask(c, { leave: true });
  assert.deepEqual(w.rows(), [row(SLOT + 1, MODE.SOLO, 2, 2, 0, 4), row(SLOT + 1, MODE.DUO, 1, 0, 1, 0)]);
  clock.add(10 * MIN);
  await w.ask(c);
  await w.ask(c, { leave: true });
  assert.deepEqual(w.rows().slice(2), [row(SLOT + 2, MODE.SOLO, 1, 0, 1, 0)]);
});

test('rows of more than 60 days ago go', async () => {
  const w = world();
  const [a] = await players(w.env, 1, 'OLD');
  const now = Math.floor(Date.now() / (10 * MIN));
  const put = w.env.DB.db.prepare("INSERT INTO search_slots (slot, host, mode, begun) VALUES (?1, 'node', 1, 1)");
  for (const days of [60, 61]) put.run(now - (days * DAY) / (10 * MIN));
  await w.ask(a);
  assert.deepEqual(w.rows().map((r) => (now - r.slot) / 144), [60, 0]);
});

test('a database without the table, or one that fails: the search goes on as ever', async () => {
  const w = world();
  const [a, b] = await players(w.env, 2, 'BARE');
  w.env.DB.db.exec('DROP TABLE search_slots');
  assert.equal((await w.ask(a)).wait, true);
  assert.ok((await w.ask(b)).room);
});

test('what is no count is not written', async () => {
  let said;
  const w = world(() => (typeof said === 'string' ? said : JSON.stringify(said)));
  const [a] = await players(w.env, 1, 'ODD');
  const good = [1, 7, 0, 0, 0];
  for (said of ['', 'x', 'null', '7', '{}', '[', [], [[1, 2, 3]], [[0, 1, 1, 1, 1]], [[5, 1, 1, 1, 1]], [[1, -1, 0, 0, 0]], [[1, 1.5, 0, 0, 0]], [['1', 1, 0, 0, 0]], [[1, 1e9, 0, 0, 0]], [null], [good, [2, 1]], Array(5).fill(good)]) {
    await w.ask(a);
    assert.deepEqual(w.rows(), [], JSON.stringify(said));
  }
  said = [good, [2, 3, 2, 1, 9]];
  await w.ask(a);
  const slot = Math.floor(Date.now() / (10 * MIN));
  assert.deepEqual(w.rows(), [row(slot, ...good), row(slot, 2, 3, 2, 1, 9)]);
});
