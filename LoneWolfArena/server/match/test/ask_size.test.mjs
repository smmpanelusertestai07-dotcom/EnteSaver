// THE LARGEST ASK (design/MATCH_SERVER.txt TICKETS, and BLOCKS AND FRIENDS ONLY): a player's block list holds up to 200
// accounts and his friends-only list up to 50, and wa-api sends them with every ask of his search. The largest ask of
// every kind is within what a host reads (host/mm.js MAX_ASK) and is taken by both hosts, list and all; a list one
// account longer is no ask.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { makeMatchmakerObject } from '../src/cf/mm_do.js';
import { handle } from '../src/cf/room_do.js';
import { MODE, PROTO } from '../src/core/codec.js';
import { NUMBERS_V } from '../src/core/gen/weapons.js';
import { MM } from '../src/core/matchmaker.js';
import { RULES_TEXT_MAX, rulesOfText } from '../src/core/rules_text.js';
import { MAX_ASK } from '../src/host/mm.js';
import { signHeaders } from '../src/host/sign.js';
import { Base, FakeCtx } from './cf_fakes.mjs';
import { SERVER_KEY, TICKET_KEY, acc, ask, paidId, startHost } from './node_kit.mjs';

const BLOCKS = 200, FRIENDS = 50;
const WIDE = 'ह';                                       // (3 bytes; as a \u escape 6)
const list = (n, from) => Array.from({ length: n }, (_, i) => acc(from + i));
/** The rules of the longest text a room's owner may send (core/rules_text.js), as wa-api reads them. */
const RULES = (() => {
  const head = '[1,5,1,1,1,1,200,100,100,0,"kar98k",true,true,"', tail = '"]';
  return rulesOfText(head + WIDE.repeat(RULES_TEXT_MAX - head.length - tail.length) + tail);
})();
assert.equal(RULES.name.length > 300, true);

/** An ask as wa-api sends it (server/src/match.js ticket): every field, each text at its longest. */
const askOf = (i, o = {}) => ({
  account: acc(i), name: WIDE.repeat(64), outfit: WIDE.repeat(64), q: 'Q'.repeat(64), mode: MODE.SOLO, proto: PROTO, numbers: NUMBERS_V, low: false,
  group: null, code: null, team: null, rules: null, start: false, paid: null, ...o,
});
const lists = (blocks = BLOCKS, friends = FRIENDS) => ({ blocked: list(blocks, 0x1000), friends: list(friends, 0x2000) });
const LARGEST = {
  'a quick match, his whole team in it': askOf(1, { mode: MODE.SQUAD, group: list(4, 1), ...lists() }),
  'a custom room': askOf(5, { mode: 0, code: 'new', team: 1, rules: RULES, blocked: lists().blocked }),
  'a paid room of 4 v 4': askOf(6, { paid: { room: paidId(1), roster: list(8, 6).map((account, i) => ({ account, team: i % 2 })), rules: RULES } }),
};
const bytesOf = (text) => new TextEncoder().encode(text).length;
/** The same JSON with every character that is not ASCII as a \u escape. */
const ascii = (v) => JSON.stringify(v).replace(/[^\x20-\x7e]/g, (c) => `\\u${c.charCodeAt(0).toString(16).padStart(4, '0')}`);

test('the largest ask of every kind is within what a host reads; so is one of all of them at once, however its JSON is written', (t) => {
  for (const [what, v] of Object.entries(LARGEST)) {
    const n = bytesOf(JSON.stringify(v)), wide = bytesOf(ascii(v));
    t.diagnostic(`${what}: ${n} bytes (${wide} with escapes) of ${MAX_ASK}`);
    assert.ok(n <= wide && wide <= MAX_ASK, `${what}: ${wide} bytes`);
  }
  const all = Object.assign({}, ...Object.values(LARGEST), lists(), { group: list(4, 1) });
  t.diagnostic(`all at once: ${bytesOf(JSON.stringify(all))} bytes (${bytesOf(ascii(all))} with escapes)`);
  assert.ok(bytesOf(ascii(all)) <= MAX_ASK, `${bytesOf(ascii(all))} bytes`);
});

/** Both hosts: {name, ask(value) -> {status, body}, stop}. */
async function hosts() {
  const node = await startHost();
  const env = {
    MATCH_SERVER_KEY_CF: SERVER_KEY,
    MATCH_TICKET_KEY: TICKET_KEY,
    ROOM: { idFromName: (name) => ({ name }), get: () => ({ make: async () => true }) },
    MM: { idFromName: (name) => ({ name }), get: () => mm },
  };
  const mm = new (makeMatchmakerObject(Base))(new FakeCtx(), env);
  const cf = async (value) => {
    const body = new TextEncoder().encode(JSON.stringify(value));
    const headers = { ...(await signHeaders(SERVER_KEY, 'POST', '/v1/mm', body, Date.now())), 'content-type': 'application/json' };
    const r = await handle(new Request('https://wa-match.example/v1/mm', { method: 'POST', headers, body }), env);
    return { status: r.status, body: await r.json() };
  };
  return [
    { name: 'the Node host', ask: (value) => ask(node.url, value), stop: () => node.host.stop() },
    { name: 'the Cloudflare host', ask: cf, stop: async () => {} },
  ];
}

test('both hosts take the largest asks, and every account of the lists counts; one more in a list is no ask', async () => {
  for (const h of await hosts()) {
    try {
      for (const [what, v] of Object.entries(LARGEST)) {
        const r = await h.ask(v);
        assert.deepEqual([r.status, r.body.ok], [200, true], `${h.name}, ${what}: ${JSON.stringify(r)}`);
      }
      // 1 v 1: he waits with 200 blocks; the first and the last of them never get his room, somebody else does
      const { blocked } = lists();
      assert.equal((await h.ask(askOf(0x500, { blocked }))).body.wait, true);
      for (const who of [0x1000, 0x1000 + BLOCKS - 1]) assert.equal((await h.ask(askOf(who, { blocked: [acc(0x1000), acc(0x1000 + BLOCKS - 1)] }))).body.wait, true);
      const him = await h.ask(askOf(0x501));
      assert.match(him.body.room, /^q-/);
      assert.equal((await h.ask(askOf(0x500, { blocked }))).body.room, him.body.room, `${h.name}: the one he may meet`);
      // friends only, with the longest list: the last one on it
      assert.equal((await h.ask(askOf(0x502, lists()))).body.wait, true);
      const friend = await h.ask(askOf(0x2000 + FRIENDS - 1, { blocked: [acc(0x1000), acc(0x1000 + BLOCKS - 1)] }));
      assert.equal((await h.ask(askOf(0x502, lists()))).body.room, friend.body.room);
      assert.match(friend.body.room, /^q-/);
      for (const more of [lists(BLOCKS + 1), lists(BLOCKS, FRIENDS + 1)]) {
        assert.deepEqual(await h.ask(askOf(0x503, more)), { status: 400, body: { ok: false, err: 'bad' } }, h.name);
      }
    } finally {
      await h.stop();
    }
  }
  assert.deepEqual([MM.BLOCKED_MAX, MM.FRIENDS_MAX], [BLOCKS, FRIENDS]);
});
