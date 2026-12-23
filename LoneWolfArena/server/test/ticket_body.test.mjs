// THE TICKET'S BODY (src/match.js TICKET_MAX; design MATCH_SERVER.txt TICKETS): the largest ask the
// contract allows always fits the ticket route's cap, however the phone's JSON writes its free texts
// (an encoder that writes every character that is not ASCII as a 6-byte \u escape included), so it
// reaches the ask's own checks; a body past the cap is still 413 "big", read no further.
import assert from 'node:assert/strict';
import { after, before, test } from 'node:test';
import { handle } from '../match/src/cf/room_do.js';
import { makeMatchmakerObject } from '../match/src/cf/mm_do.js';
import { PROTO } from '../match/src/core/codec.js';
import { NUMBERS_V } from '../match/src/core/gen/weapons.js';
import { MAPS_MAX } from '../match/src/core/maps.js';
import { MM } from '../match/src/core/matchmaker.js';
import { RULES_TEXT_MAX } from '../match/src/core/rules_text.js';
import { MAX_ASK } from '../match/src/host/mm.js';
import { MAX_BODY } from '../src/config.js';
import { INTEGRITY_MAX, TICKET_MAX, TICKET_PATH, integrityOf } from '../src/match.js';
import { T0, call, clock, makeEnv, makeKeys, players } from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(3);
});
after(() => clock.restore());

const TICKET_KEY = 'test-only-ticket-key-0123456789abcdef';
const SERVER_KEY = 'test-only-server-key-0123456789abcdef';

class Base {
  constructor(ctx, env) {
    this.ctx = ctx;
    this.env = env;
  }
}

/** wa-match as its Worker is (one matchmaker, its rooms stood in for); asks: every body wa-api sent it, as sent. */
function setup() {
  const asks = [];
  const hostEnv = {
    MATCH_SERVER_KEY: SERVER_KEY,
    ROOM: { idFromName: (name) => ({ name }), get: () => ({ make: async () => true }) },
  };
  const mm = new (makeMatchmakerObject(Base))({}, hostEnv);
  hostEnv.MM = { idFromName: (name) => ({ name }), get: () => mm };
  const cf = {
    fetch: async (req) => {
      asks.push(await req.clone().text());
      return handle(req, hostEnv);
    },
  };
  const env = makeEnv({ MATCH_TICKET_KEY: TICKET_KEY, MATCH_SERVER_KEY: SERVER_KEY, MATCH_CF_URL: 'https://wa-match.test', MATCH: cf });
  return { env, asks };
}

// JSON as an encoder that escapes everything but ASCII writes it: each such character 6 bytes
// (\uXXXX), the most any JSON encoder writes for one UTF-16 unit.
const asciiJson = (v) => JSON.stringify(v).replace(/[\u007f-\uffff]/g, (c) => `\\u${c.charCodeAt(0).toString(16).padStart(4, '0')}`);
const bytes = (s) => Buffer.byteLength(s, 'utf8');

const id = (n) => n.toString(16).padStart(32, '0');
const ids = (n, from) => Array.from({ length: n }, (_, i) => id(from + i));
const WIDE = '\u0939'; // a letter that is not ASCII (Devanagari HA)

// The largest custom room ask the contract allows (TICKETS: custom room and every field an ask may
// also carry): the longest q, both 50-id lists, the longest outfit and rules text, the longest
// integrity report.
const largestCustom = () => ({
  q: 'Q'.repeat(64), proto: PROTO, numbers: NUMBERS_V, code: 'new', team: 1, rules: WIDE.repeat(RULES_TEXT_MAX), start: false,
  outfit: WIDE.repeat(64), blocked: ids(MM.BLOCKED_MAX, 1), challenges_from: 2, friends: ids(MM.FRIENDS_MAX, 101),
  integrity: `v1 sig=mismatch${' abcde=1'.repeat(8)}`, maps: Array.from({ length: MAPS_MAX }, (_, i) => 255 - i),
});

test('the largest custom room ask the contract allows fits the cap, every free character a 6-byte escape: it is served (it was 413 at 4,096 bytes)', async () => {
  const { env, asks } = setup();
  const [a] = await players(env, 1);
  const ask = largestCustom();
  assert.ok(ask.integrity.length <= INTEGRITY_MAX);
  assert.equal(integrityOf(ask.integrity), 'mismatch', 'the longest report of the form (the switch is off: it plays)');
  const text = asciiJson(ask);
  assert.ok(bytes(text) > MAX_BODY, `${bytes(text)} bytes: more than most other calls take (MAX_BODY)`);
  assert.ok(bytes(text) <= TICKET_MAX, `${bytes(text)} bytes: within the ticket's cap`);
  assert.deepEqual(JSON.parse(text), ask, 'the same ask, only written another way');
  const r = await call(env, a, 'POST', TICKET_PATH, text);
  assert.equal(r.status, 200, JSON.stringify(r.body));
  assert.equal(r.body.wait, true, 'the new room\'s lobby: wait for its start');
  assert.match(r.body.code, /^[0-9]{6}$/);
  assert.equal(asks.length, 1);
  const sent = JSON.parse(asks[0]);
  assert.deepEqual([sent.blocked.length, sent.code], [MM.BLOCKED_MAX, 'new'], 'the host got the ask with its block list');
  assert.ok(bytes(asks[0]) < MAX_ASK, `what went on to the host (${bytes(asks[0])} bytes) is within its own cap`);
});

test('every field an ask may carry, each at its longest and every free character a 6-byte escape, still fits the cap; one byte past it is 413 "big"', async () => {
  const { env, asks } = setup();
  const [a, b] = await players(env, 2);
  // the union of every kind's fields (a tid makes it a paid room's ask: there is no such challenge)
  const all = { ...largestCustom(), mode: 4, proto: 0xffff, numbers: 0xffff, group: ids(4, 201), code: '123456', tid: 'f'.repeat(16), leave: false };
  const text = asciiJson(all);
  assert.equal(bytes(text), 6857, 'the size TICKET_MAX\'s comment gives');
  assert.ok(bytes(text) <= TICKET_MAX, `${bytes(text)} bytes`);
  // the same ask as the games' own JSON writes it (raw UTF-8: 3 bytes for this letter)
  assert.equal(bytes(JSON.stringify(all)), 5465);
  const r = await call(env, a, 'POST', TICKET_PATH, text);
  assert.deepEqual([r.status, r.body.err], [404, 'none'], 'read and checked to its end: no such paid challenge');
  // the cap holds: TICKET_MAX bytes are read, one more is refused before anything else
  const pad = (n) => {
    const body = { q: 'q-pad', proto: PROTO, numbers: NUMBERS_V, mode: 1, pad: '' };
    body.pad = 'x'.repeat(n - bytes(JSON.stringify(body)));
    const s = JSON.stringify(body);
    assert.equal(bytes(s), n);
    return s;
  };
  const edge = await call(env, b, 'POST', TICKET_PATH, pad(TICKET_MAX));
  assert.deepEqual([edge.status, edge.body.wait], [200, true], JSON.stringify(edge.body));
  const big = await call(env, b, 'POST', TICKET_PATH, pad(TICKET_MAX + 1));
  assert.deepEqual([big.status, big.body.err], [413, 'big']);
  assert.equal(asks.length, 1, 'only the ask within the cap reached a host');
});
