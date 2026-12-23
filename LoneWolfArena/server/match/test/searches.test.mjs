// SEARCHES COUNTED (src/host/searches.js): how many begin to search for a quick match, how many get a seat and after how long, and
// how many go without one. It is told to wa-api beside an answer, at most once a minute or as soon as nobody waits any more.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { handleMm, makeMatchmakerObject } from '../src/cf/mm_do.js';
import { MODE, PROTO } from '../src/core/codec.js';
import { NUMBERS_V } from '../src/core/gen/weapons.js';
import { MM } from '../src/core/matchmaker.js';
import { HostMatchmaker, MM_PATH } from '../src/host/mm.js';
import { SEARCHES } from '../src/host/searches.js';
import { signedJson } from '../src/host/sign.js';
import { NodeHost } from '../src/node/server.js';
import { NodeStore } from '../src/node/store.js';
import { Base, FakeCtx } from './cf_fakes.mjs';

const acc = (i) => i.toString(16).padStart(32, '0');
const { SOLO, SQUAD, BR } = MODE;

function desk(o) {
  const d = { t: 5000, told: [] };
  d.mm = new HostMatchmaker(async () => true, () => d.t, o);
  /** One ask of player i; what is told after it is kept in told: [mode, begun, seated, gone, seconds]. */
  d.ask = async (i, extra = {}) => {
    const out = await d.mm.ask({ account: acc(i), name: `p${i}`, outfit: 'o', q: `q${i}`, mode: SOLO, proto: PROTO, numbers: NUMBERS_V, ...extra });
    d.told.push(...(d.mm.told() ?? []));
    return out;
  };
  /** Everything told so far, added up for a mode. */
  d.sum = (mode) => d.told.filter(([m]) => m === mode).reduce((a, [, ...n]) => a.map((x, k) => x + n[k]), [0, 0, 0, 0]);
  return d;
}

test('two who meet: both began, both got a seat, and the first one waited five seconds', async () => {
  const d = desk();
  await d.ask(1);
  assert.deepEqual(d.told, [[SOLO, 1, 0, 0, 0]], 'told at once: nothing was told in the last minute');
  for (const s of [2, 4]) {
    d.t = 5000 + s * 1000;
    assert.equal((await d.ask(1)).wait, true);
  }
  assert.equal(d.told.length, 1, 'the same search again is nothing new');
  d.t = 10000;
  assert.ok((await d.ask(2)).room);
  assert.deepEqual(d.told[1], [SOLO, 1, 2, 0, 5], 'told at once: nobody waits any more');
  d.t = 11000;
  assert.ok((await d.ask(1)).room);
  assert.equal(d.told.length, 2, 'a seat asked for again is nothing new');
});

test('who goes: by leaving, by another search, by another mode, by a room with a code, by not asking any more', async () => {
  const d = desk();
  await d.ask(1);
  await d.ask(1, { leave: true });
  assert.deepEqual(d.sum(SOLO), [1, 0, 1, 0], 'he left');
  await d.ask(1, { q: 'again' });
  await d.ask(1, { q: 'and-again' });
  await d.ask(1, { q: 'third', mode: SQUAD });
  await d.ask(1, { q: 'fourth', mode: SQUAD, code: 'new' });
  assert.deepEqual([d.sum(SOLO), d.sum(SQUAD)], [[3, 0, 3, 0], [1, 0, 1, 0]]);
  await d.ask(2);
  d.t += 12000;                                    // (his game was closed)
  await d.ask(3, { mode: SQUAD });
  await d.ask(3, { leave: true });
  assert.deepEqual([d.sum(SOLO), d.sum(SQUAD)], [[4, 0, 4, 0], [2, 0, 2, 0]]);
  d.told.length = 0;
  await d.ask(4, { leave: true });
  await d.ask(5, { code: 'new' });
  assert.deepEqual(d.told, [], 'who waited for nothing gives up nothing; a room with a code is no search');
});

test('while people wait it is told once a minute, and nothing is lost in between', async () => {
  const d = desk();
  const phones = [];
  let begun = 0;
  for (let s = 0; s < 180; s++) {                  // (a squad needs eight: a new one comes every five seconds)
    d.t += 1000;
    if (s % 5 === 0) phones.push({ i: 100 + begun++, last: -9 });
    for (const p of phones) {
      if (s - p.last < 2) continue;
      p.last = s;
      if ((await d.ask(p.i, { mode: SQUAD })).room) p.done = true;
    }
    for (let k = phones.length; k--;) if (phones[k].done) phones.splice(k, 1);
  }
  const rooms = Math.floor(begun / 8);
  assert.ok(d.told.length <= 3 + rooms, `${d.told.length} times in three minutes`);
  for (const p of phones) await d.ask(p.i, { leave: true });
  const [b, seated, gone, waited] = d.sum(SQUAD);
  assert.deepEqual([b, seated, gone], [begun, 8 * rooms, begun - 8 * rooms]);
  const each = [35, 30, 25, 20, 15, 10, 5, 0].reduce((x, y) => x + y);
  assert.ok(Math.abs(waited - each * rooms) <= rooms, `${waited} seconds`);
});

test('a group is as many searches as players; a BR counts as one mode of four', async () => {
  const d = desk();
  const group = [acc(1), acc(2), acc(3), acc(4)];
  for (let i = 1; i <= 4; i++) await d.ask(i, { mode: BR, group });
  for (let i = 5; i <= 8; i++) await d.ask(i, { mode: BR });
  for (let s = 0; s < 31; s++) {
    d.t += 2000;
    for (let i = 1; i <= 8; i++) await d.ask(i, { mode: BR, group: i <= 4 ? group : null });
  }
  const [begun, seated, gone, waited] = d.sum(BR);
  assert.deepEqual([begun, seated, gone], [8, 8, 0]);
  assert.ok(waited >= 8 * 60 && waited <= 8 * 62, `${waited} seconds`);
});

test('a full server: who is turned away has not begun', async () => {
  const d = desk({ full: () => true, fits: () => false });
  assert.deepEqual(await d.ask(1), { ok: false, err: 'full' });
  assert.deepEqual(d.told, []);
});

const KEY = 'test-only-host-key-0123456789abcdef0123';
const body = (i, extra) => ({ account: acc(i), name: 'p', outfit: 'o', q: `q${i}`, mode: SOLO, proto: PROTO, numbers: NUMBERS_V, ...extra });

test('at Cloudflare: told in a header of its own, also beside the answer "full"; the answer itself stays as it is', async () => {
  const env = { MATCH_SERVER_KEY_CF: KEY, MATCH_TICKET_KEY: KEY, ROOM: { idFromName: (name) => name, get: () => ({ make: async () => true }) } };
  const mm = new (makeMatchmakerObject(Base))(new FakeCtx(), env);
  env.MM = { idFromName: (name) => name, get: () => mm };
  const ask = async (i, extra) => {
    const { headers, body: b } = await signedJson(KEY, 'POST', MM_PATH, body(i, extra), Date.now());
    const r = await handleMm(new Request(`https://wa-match.test${MM_PATH}`, { method: 'POST', headers, body: b }), env);
    return [r.headers.get(SEARCHES), await r.json()];
  };
  const wait = { ok: true, wait: true, retry_ms: MM.POLL_MS, waiting: 1 };
  assert.deepEqual(await ask(1), ['[[1,1,0,0,0]]', wait]);
  assert.deepEqual(await ask(1), [null, wait]);
  mm.guard.free = () => false;
  assert.deepEqual(await ask(1, { leave: true }), ['[[1,0,0,1,0]]', { ok: false, err: 'full' }]);
  assert.deepEqual(await ask(1, { leave: true }), [null, { ok: false, err: 'full' }]);
  mm.guard.free = () => true;
  assert.deepEqual(await ask(2), [null, wait]);
  mm.guard.spent = () => true;
  assert.deepEqual(await ask(2), ['[[1,1,0,1,0]]', { ok: false, err: 'full' }], 'no room more today: his search ends, and that is told too');
});

test('on a machine of our own: the same', async (t) => {
  const store = new NodeStore({ file: ':memory:', post: null, key: KEY, log: () => {} });
  const host = new NodeHost({ ticketKey: KEY, serverKey: KEY, store, log: () => {} });
  const { port } = await host.listen(0, '127.0.0.1');
  t.after(() => host.stop());
  const ask = async (i, extra) => {
    const { headers, body: b } = await signedJson(KEY, 'POST', MM_PATH, body(i, extra), Date.now());
    const r = await fetch(`http://127.0.0.1:${port}${MM_PATH}`, { method: 'POST', headers, body: b });
    return [r.headers.get(SEARCHES), await r.json()];
  };
  assert.deepEqual(await ask(1), ['[[1,1,0,0,0]]', { ok: true, wait: true, retry_ms: MM.POLL_MS, waiting: 1 }]);
  assert.deepEqual(await ask(1, { leave: true }), ['[[1,0,0,1,0]]', { ok: true, left: true }]);
});
