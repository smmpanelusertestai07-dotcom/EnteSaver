// THE TICKET'S BODY (src/match.js TICKET_MAX; design MATCH_SERVER.txt TICKETS): the largest ask the
// contract allows always fits the ticket route's cap, however the phone's JSON writes its free texts
// (an encoder that writes every character that is not ASCII as a 6-byte \u escape included), so it
// reaches the ask's own checks; a body past the cap is still 413 "big", read no further. The lengths
// of the two id lists are the matchmaker's own (MM.BLOCKED_MAX, MM.FRIENDS_MAX), and the cap holds a
// block list of BLOCKS (200) whatever MM.BLOCKED_MAX is.
import assert from 'node:assert/strict';
import { after, before, test } from 'node:test';
import { handle } from '../match/src/cf/room_do.js';
import { makeMatchmakerObject } from '../match/src/cf/mm_do.js';
import { PROTO } from '../match/src/core/codec.js';
import { NUMBERS_V } from '../match/src/core/gen/weapons.js';
import { FakeCtx } from '../match/test/cf_fakes.mjs';
import { MAPS_MAX } from '../match/src/core/maps.js';
import { MM } from '../match/src/core/matchmaker.js';
import { RULES_TEXT_MAX } from '../match/src/core/rules_text.js';
import { MAX_ASK } from '../match/src/host/mm.js';
import { MAX_BODY } from '../src/config.js';
import { INTEGRITY_MAX, TICKET_MAX, TICKET_PATH, integrityOf } from '../src/match.js';
import { T0, call, clock, makeEnv, makeKeys, players, setCfg } from './helpers.mjs';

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
    MATCH_SERVER_KEY_CF: SERVER_KEY,
    MATCH_TICKET_KEY: TICKET_KEY,
    ROOM: { idFromName: (name) => ({ name }), get: () => ({ make: async () => true }) },
  };
  const mm = new (makeMatchmakerObject(Base))(new FakeCtx(), hostEnv);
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
const BLOCKS = 200; // the longest block list the games keep, or are to keep

// The largest custom room ask the contract allows (TICKETS: custom room and every field an ask may
// also carry): the longest q, both id lists full, the longest outfit and rules text, the longest
// integrity report.
const largestCustom = () => ({
  q: 'Q'.repeat(64), proto: PROTO, numbers: NUMBERS_V, code: 'new', team: 1, rules: WIDE.repeat(RULES_TEXT_MAX), start: false,
  outfit: WIDE.repeat(64), blocked: ids(MM.BLOCKED_MAX, 1), challenges_from: 2, friends: ids(MM.FRIENDS_MAX, 0x1000),
  integrity: `v1 sig=mismatch${' abcde=1'.repeat(8)}`, maps: Array.from({ length: MAPS_MAX }, (_, i) => 255 - i),
});
// The union of every kind's fields (a tid makes it a paid room's ask).
const everyField = () => ({ ...largestCustom(), mode: 4, proto: 0xffff, numbers: 0xffff, group: ids(4, 0x2000), code: '123456', tid: 'f'.repeat(16), leave: false });

// The matchmaker as it is once the games keep BLOCKS blocks, for the time of one test.
function longBlockList(t) {
  const was = MM.BLOCKED_MAX;
  MM.BLOCKED_MAX = Math.max(was, BLOCKS);
  t.after(() => {
    MM.BLOCKED_MAX = was;
  });
}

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

test(`a player with ${BLOCKS} blocks starts a match: his ask is served and the host gets the whole list, in a quick match (his friends with it) and in a custom room; one id more is 400 "bad"`, async (t) => {
  longBlockList(t);
  const { env, asks } = setup();
  setCfg(env, 'match_friends_only', true); // (only then a quick match's friends go on to the host)
  const [a, b] = await players(env, 2);
  const blocked = ids(MM.BLOCKED_MAX, 1);
  const friends = ids(MM.FRIENDS_MAX, 0x1000);
  const quick = { q: 'Q'.repeat(64), proto: PROTO, numbers: NUMBERS_V, mode: 3, group: [a.id, ...ids(3, 0x2000)], outfit: WIDE.repeat(64), blocked, challenges_from: 1, friends };
  for (const [p, ask] of [[a, quick], [b, { ...largestCustom(), blocked, challenges_from: 0 }]]) {
    const r = await call(env, p, 'POST', TICKET_PATH, asciiJson(ask));
    assert.deepEqual([r.status, r.body.wait], [200, true], JSON.stringify(r.body));
    const text = asks.at(-1);
    const sent = JSON.parse(text);
    assert.deepEqual(sent.blocked, blocked, 'every block, in its order');
    assert.deepEqual(sent.friends, ask === quick ? friends : undefined);
    assert.ok(bytes(text) < MAX_ASK, `what went on to the host (${bytes(text)} bytes) is within its own cap`);
  }
  const more = await call(env, a, 'POST', TICKET_PATH, JSON.stringify({ ...quick, blocked: ids(MM.BLOCKED_MAX + 1, 1) }));
  assert.deepEqual([more.status, more.body.err], [400, 'bad']);
  assert.equal(asks.length, 2);
});

test('every field an ask may carry, each at its longest and every free character a 6-byte escape, fits the cap, the block list at MM.BLOCKED_MAX and at 200; one byte past the cap is 413 "big"', async (t) => {
  const { env, asks } = setup();
  const [a, b] = await players(env, 2);
  // (35 bytes an id: its 32 letters, its quotes and a comma; 3,357 all the rest, 1,965 as the games'
  // own JSON writes it, raw UTF-8: 3 bytes for this letter)
  const fits = () => {
    const all = everyField();
    const text = asciiJson(all);
    const listed = 35 * (MM.BLOCKED_MAX + MM.FRIENDS_MAX);
    assert.equal(bytes(text), 3357 + listed, 'the size TICKET_MAX\'s comment gives');
    assert.equal(bytes(JSON.stringify(all)), 1965 + listed);
    // (an encoder that puts a blank after every comma and colon)
    const wide = bytes(text) + [...text.matchAll(/[,:]/g)].length;
    assert.ok(wide <= TICKET_MAX, `${wide} bytes, ${MM.BLOCKED_MAX} blocks`);
    return text;
  };
  const text = fits();
  longBlockList(t);
  fits();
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
