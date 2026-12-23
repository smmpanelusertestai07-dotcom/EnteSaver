// A key of its own for each host's tickets (src/match.js ticketKey): a machine that makes its keys itself
// (server/house) and the Cloudflare host never share one. wa-api signs a ticket with the key of the host it
// is for: MATCH_TICKET_KEY_NODE for the Node host once it is set, else MATCH_TICKET_KEY, as before.
import assert from 'node:assert/strict';
import { before, test } from 'node:test';
import { MODE, PROTO } from '../match/src/core/codec.js';
import { NUMBERS_V } from '../match/src/core/gen/weapons.js';
import { readTicket } from '../match/src/host/ticket.js';
import { T0, clock, makeEnv, makeKeys, players, post } from './helpers.mjs';

const [SHARED, OWN, SERVER] = ['all hosts', 'the machine', 'the server key'].map((s) => `test-only, ${s} `.padEnd(40, '.'));

before(async () => {
  clock.set(T0);
  await makeKeys(3);
});

/** A host that gives every ask a seat at once. */
const seats = async (req) => {
  const { account, mode } = await req.json();
  return account && mode !== undefined ? Response.json({ ok: true, room: 'q-0123456789abcdef', slot: 0, team: 0, mode }) : Response.json({ ok: true });
};
async function on(vars, fn) {
  const real = globalThis.fetch;
  globalThis.fetch = (req) => (new URL(req.url).host === 'node.test' ? seats(req) : real(req));
  try {
    const env = makeEnv({ MATCH_SERVER_KEY: SERVER, MATCH: { fetch: seats }, MATCH_CF_URL: 'https://cf.test', MATCH_NODE_URL: 'https://node.test', ...vars });
    const [p] = await players(env, 1);
    const ask = async (mode) => post(env, p, '/v1/match/ticket', { proto: PROTO, numbers: NUMBERS_V, q: `q-${mode}`, mode });
    return await fn(ask);
  } finally {
    globalThis.fetch = real;
  }
}
const readers = async (r) => {
  assert.equal(r.status, 200, JSON.stringify(r.body));
  return (await Promise.all([SHARED, OWN].map((k) => readTicket(k, r.body.ticket)))).map((c) => c !== null);
};

test('each host\'s tickets are signed with its own key', () => on({ MATCH_TICKET_KEY: SHARED, MATCH_TICKET_KEY_NODE: OWN }, async (ask) => {
  assert.deepEqual(await readers(await ask(MODE.BR)), [false, true], 'BR is on the Node host: only its own key reads the ticket');
  assert.deepEqual(await readers(await ask(MODE.SOLO)), [true, false], 'the Cloudflare host: as before');
}));

test('without a key of its own a host has the shared one, as before', async () => {
  for (const vars of [{}, { MATCH_TICKET_KEY_NODE: '' }]) {
    await on({ MATCH_TICKET_KEY: SHARED, ...vars }, async (ask) => {
      for (const mode of [MODE.BR, MODE.SOLO]) assert.deepEqual(await readers(await ask(mode)), [true, false]);
    });
  }
});

test('a machine alone needs no shared key, and a key that is too short signs nothing', async () => {
  await on({ MATCH: undefined, MATCH_CF_URL: undefined, MATCH_TICKET_KEY_NODE: OWN }, async (ask) => assert.deepEqual(await readers(await ask(MODE.SOLO)), [false, true]));
  await on({ MATCH_TICKET_KEY: SHARED, MATCH_TICKET_KEY_NODE: 'short' }, async (ask) => {
    const r = await ask(MODE.BR);
    assert.deepEqual([r.status, r.body.err], [503, 'match_off']);
  });
});
