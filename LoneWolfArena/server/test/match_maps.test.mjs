// THE MAP on the ticket (src/match.js; design MATCH_SERVER.txt TICKETS, MATCHMAKING: THE MAP): the
// maps a phone's ask says it has go on to the match host as they are (none: the host takes the
// first arena), a list of another form is 400 "bad", and a seat on another map names it.
import assert from 'node:assert/strict';
import { after, before, test } from 'node:test';
import { PROTO } from '../match/src/core/codec.js';
import { MAPS_MAX } from '../match/src/core/maps.js';
import { NUMBERS_V } from '../match/src/core/gen/weapons.js';
import { TICKET_PATH } from '../src/match.js';
import { T0, call, clock, makeEnv, makeKeys, players } from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(2);
});
after(() => clock.restore());

/** wa-api with a match host that keeps each ask and gives the seat it is told to. */
function setup(seat) {
  const asks = [];
  const host = { fetch: async (req) => (asks.push(await req.json()), Response.json({ ok: true, room: 'q-1', slot: 0, team: 0, mode: 1, ...seat })) };
  const env = makeEnv({
    MATCH_TICKET_KEY: 'test-only-ticket-key-0123456789abcdef', MATCH_SERVER_KEY: 'test-only-server-key-0123456789abcdef',
    MATCH_CF_URL: 'https://wa-match.test', MATCH: host,
  });
  return { env, asks };
}

const ask = (env, p, extra = {}) => call(env, p, 'POST', TICKET_PATH, JSON.stringify({ q: 'q-1', mode: 1, proto: PROTO, numbers: NUMBERS_V, ...extra }));

test('the maps of the ask reach the host, and the seat\'s map the phone', async () => {
  const { env, asks } = setup({ map: 2 });
  const [a] = await players(env, 1);
  const r = await ask(env, a, { maps: [1, 2] });
  assert.equal(r.status, 200, JSON.stringify(r.body));
  assert.deepEqual(asks[0].maps, [1, 2]);
  assert.equal(r.body.map, 2);
});

test('a phone that says nothing, and a seat in the first arena: the ask and the answer are what they were', async () => {
  const { env, asks } = setup({});
  const [a] = await players(env, 1);
  const r = await ask(env, a);
  assert.equal(r.status, 200, JSON.stringify(r.body));
  assert.equal(asks[0].maps ?? null, null);
  assert.equal('map' in r.body, false);
  // a number that is no map is not passed on
  for (const map of [0, 256, 1.5, '2', null]) {
    const other = setup({ map });
    const [b] = await players(other.env, 1);
    assert.equal('map' in (await ask(other.env, b, { maps: [1, 2] })).body, false, JSON.stringify(map));
  }
});

test('a list of another form is 400 "bad"', async () => {
  const { env, asks } = setup({});
  const [a] = await players(env, 1);
  for (const maps of ['1', 1, {}, [0], [256], [1.5], ['1'], [null], Array.from({ length: MAPS_MAX + 1 }, (_, i) => i + 1)]) {
    const r = await ask(env, a, { maps });
    assert.deepEqual([r.status, r.body.err], [400, 'bad'], JSON.stringify(maps));
  }
  assert.equal(asks.length, 0);
});
