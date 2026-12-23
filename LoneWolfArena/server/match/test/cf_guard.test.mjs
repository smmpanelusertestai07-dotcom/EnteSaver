// What the Cloudflare host may cost (src/cf/guard.js): so many rooms at once and so many new ones a day, whoever asks;
// the words for "no" are the ones a full machine has. The matchmaker's object with stand-ins for the runtime and a clock
// of the test's own; then the same with real objects on workerd.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { C as CT, KICK, MODE, PHASE, PROTO, S, decodeServer, encodeClient } from '../src/core/codec.js';
import { NUMBERS_V } from '../src/core/gen/weapons.js';
import { RESULT_REASON } from '../src/core/rules.js';
import { COUNT_PATH, DAYS, GUARD_TTL, LIFE_MS, LIMITS, dayOf } from '../src/cf/guard.js';
import { makeMatchmakerObject } from '../src/cf/mm_do.js';
import { WATCH_MS, handle, makeRoomObject } from '../src/cf/room_do.js';
import { signHeaders } from '../src/host/sign.js';
import { Base, FakeCtx, FakeStorage } from './cf_fakes.mjs';
import { CF_KEY, Line, TICKET_KEY, addressOf, search, startMatch, ticketOf, until } from './cf_local.mjs';

const T0 = Date.UTC(2026, 11, 27, 12, 30);         // 27 December 2026, 18:00 in India
const MIN = 60000;
const account = (i) => (i + 1).toString(16).padStart(32, '0');
const paidRoom = (i) => `t-${i.toString(16).padStart(16, '0')}-${'ab'.repeat(8)}`;
const paid = (room, a, b) => search(a, { q: 'paid', paid: { room, roster: [{ account: account(a), team: 0 }, { account: account(b), team: 1 }], rules: null } });

/** The matchmaker's object over stand-ins: cfg, the rows of the game's settings; made, every room it made. */
function host(t, cfg = {}, { storage = new FakeStorage(), fail = null } = {}) {
  t.mock.timers.enable({ apis: ['Date'], now: T0 });
  t.mock.method(console, 'error', () => {});
  const h = { cfg, made: [], reads: 0, storage };
  h.env = {
    MATCH_SERVER_KEY_CF: CF_KEY, MATCH_TICKET_KEY: TICKET_KEY,
    DB: { prepare: (sql) => ({ all: async () => {
      h.reads++;
      if (h.cfg === null) throw new Error('D1 is away');
      return { results: Object.entries(h.cfg).filter(([k]) => sql.includes(`'${k}'`)).map(([k, v]) => ({ k, v: JSON.stringify(v) })) };
    }, first: async () => ({ v: 'true' }) }) },
    ROOM: { idFromName: (name) => ({ name }), get: () => ({ make: async (config) => {
      if (fail?.()) throw new Error('the object is away');
      h.made.push(config.id);
      return true;
    } }) },
  };
  h.start = () => (h.mm = new (makeMatchmakerObject(Base))(new FakeCtx(storage), h.env));
  h.start();
  h.ask = (v) => h.mm.ask(v);
  /** Two players who search a 1 v 1 until they have it: their room's id. */
  h.pair = async (i) => {
    assert.equal((await h.ask(search(i))).wait, true, `player ${i} waits`);
    const b = await h.ask(search(i + 1));
    assert.ok(b.room, `players ${i} and ${i + 1} play: ${JSON.stringify(b)}`);
    return b.room;
  };
  h.wait = (ms) => t.mock.timers.tick(ms);
  h.env.MM = { idFromName: (name) => ({ name }), get: () => h.mm };
  h.count = async () => {
    const headers = await signHeaders(CF_KEY, 'GET', COUNT_PATH, new Uint8Array(0), Date.now());
    return (await handle(new Request(`https://wa-match.example${COUNT_PATH}`, { headers }), h.env)).json();
  };
  return h;
}
const FULL = { ok: false, err: 'full' };

test('so many rooms at once: a new search hears "full", who waits plays as soon as a room is over, no lobby is lost', async (t) => {
  const h = host(t, { match_cf_rooms: 2, match_cf_day: 100 });
  const first = await h.pair(0);
  assert.equal((await h.ask(search(10))).wait, true);
  const { code } = await h.ask(search(20, { code: 'new' }));
  await h.ask(search(21, { code }));
  assert.ok((await h.ask(paid(paidRoom(1), 30, 31))).room);
  assert.deepEqual(await h.ask(search(4)), FULL);
  assert.deepEqual(await h.ask(search(5, { code: 'new' })), FULL);
  assert.equal((await h.ask(search(10))).wait, true, 'who waits already is not sent away');
  assert.deepEqual(await h.ask(search(20, { code, start: true })), FULL);
  assert.equal((await h.ask(search(20, { code }))).members.length, 2, 'the lobby is still there');
  assert.equal((await h.ask(search(0))).room, first, 'and who plays comes back to his seat');
  await h.mm.over(first);
  const seat = await h.ask(search(20, { code, start: true }));
  assert.match(seat.room, /^c-/);
  assert.deepEqual(await h.ask(search(4)), FULL);
  await h.mm.over(seat.room);
  assert.ok((await h.ask(search(11))).room, 'the one who waited longest plays next');
});

test("so many new rooms a day, by India's day", async (t) => {
  const h = host(t, { match_cf_rooms: 100, match_cf_day: 3 });
  for (const i of [0, 2, 4]) await h.mm.over(await h.pair(i));
  assert.deepEqual(await h.ask(search(6)), FULL);
  h.wait(6 * 60 * MIN - 1000);
  assert.equal(dayOf(Date.now()), '2026-12-27');
  assert.deepEqual(await h.ask(search(6)), FULL);
  h.wait(1000);
  assert.equal(dayOf(Date.now()), '2026-12-28');
  await h.pair(6);
});

test('once the day has no room more, or the owner allows none, who still waits hears "full" too: he would wait until tomorrow; a lobby and a paid room stay', async (t) => {
  const h = host(t, { match_cf_rooms: 100, match_cf_day: 2 });
  const duo = (i, more) => h.ask(search(i, { mode: MODE.DUO, ...more }));
  const pair = [account(12), account(13)];
  assert.equal((await duo(10)).wait, true);
  for (const i of [12, 13]) assert.equal((await duo(i, { group: pair })).wait, true);
  const { code } = await h.ask(search(20, { code: 'new' }));
  const first = await h.pair(0);
  assert.equal((await duo(10)).wait, true);
  await h.pair(2);                                  // (the last one of the day)
  for (const i of [12, 10, 13, 12, 10]) assert.deepEqual(await duo(i, i === 10 ? {} : { group: pair }), FULL);
  assert.deepEqual(h.mm.stats().waiting, {});
  assert.equal((await h.ask(search(20, { code }))).members.length, 1);
  assert.equal((await h.ask(search(0))).room, first, 'who plays comes back to his seat');
  assert.equal((await h.ask(paid(paidRoom(1), 30, 31))).room, paidRoom(1));
  assert.deepEqual(await h.ask({ account: account(10), leave: true }), FULL);
  h.wait(6 * 60 * MIN);
  assert.equal((await duo(10)).wait, true, 'the next day he waits again');
  h.cfg.match_cf_rooms = 0;
  h.wait(GUARD_TTL);
  await h.count();
  await new Promise((ok) => setImmediate(ok));
  assert.deepEqual(await duo(10), FULL);
});

test("the numbers are the owner's (config), in force within half a minute; another value is no number; none: the code's own", async (t) => {
  const h = host(t);
  await h.pair(0);
  assert.deepEqual([(await h.count()).at_once, (await h.count()).a_day], [LIMITS.rooms, LIMITS.day]);
  const reads = h.reads;
  await h.pair(2);
  assert.equal(h.reads, reads, 'not read for every ask');
  Object.assign(h.cfg, { match_cf_rooms: 0 });
  h.wait(GUARD_TTL);
  await h.count();
  await new Promise((ok) => setImmediate(ok));
  assert.deepEqual(await h.ask(search(4)), FULL, '0: no new room (before a deploy)');
  for (const bad of [-1, 1.5, '9', null, true, 1e9]) {
    h.cfg.match_cf_rooms = bad;
    h.wait(GUARD_TTL);
    await h.count();
    await new Promise((ok) => setImmediate(ok));
    assert.equal((await h.count()).at_once, LIMITS.rooms, String(bad));
  }
  h.cfg.match_cf_rooms = 7;
  h.wait(GUARD_TTL);
  await h.count();
  await new Promise((ok) => setImmediate(ok));
  h.cfg = null;
  h.wait(GUARD_TTL);
  await h.count();
  await new Promise((ok) => setImmediate(ok));
  assert.equal((await h.count()).at_once, 7, 'a read that failed changes nothing');
  h.cfg = { match_cf_rooms: 8 };
  h.wait(GUARD_TTL);
  await h.count();
  await new Promise((ok) => setImmediate(ok));
  h.cfg.match_cf_rooms = 9;
  t.mock.timers.setTime(T0 - 60 * MIN);
  await h.count();
  await new Promise((ok) => setImmediate(ok));
  assert.equal((await h.count()).at_once, 9, 'read also after its clock was set back');
});

test('a paid room: its start is refused here before a coin moves while there is no room; one that has started gets its room', async (t) => {
  const h = host(t, { match_cf_rooms: 4, match_cf_day: 100 });
  const start = (i) => h.ask({ account: account(i), leave: true });
  for (const i of [0, 2, 4, 6]) await h.pair(i);
  assert.deepEqual(await h.ask(search(8)), FULL);
  assert.deepEqual(await start(30), { ok: true, left: true }, 'a quarter more for those who pay');
  assert.equal((await h.ask(paid(paidRoom(1), 30, 31))).room, paidRoom(1));
  assert.deepEqual(await start(32), FULL);
  assert.equal((await h.ask(paid(paidRoom(2), 32, 33))).room, paidRoom(2), 'started before: his fee is taken, he plays');
  assert.equal((await h.ask(paid(paidRoom(2), 33, 32))).room, paidRoom(2));
  assert.equal((await h.count()).now, 6, 'each room is counted once');
  h.cfg.match_cf_rooms = 0;
  h.wait(GUARD_TTL);
  await start(34);
  await new Promise((ok) => setImmediate(ok));
  for (const id of h.made) await h.mm.over(id);
  assert.deepEqual(await start(34), FULL, '0 is 0');
});

test('a new object (a deploy, a move) knows which rooms go on and what the day had; a room counts once, and costs few rows', async (t) => {
  const h = host(t, { match_cf_rooms: 2, match_cf_day: 3 });
  await h.mm.over(await h.pair(0));
  const second = await h.pair(2);
  assert.equal((await h.ask(paid(paidRoom(1), 30, 31))).room, paidRoom(1));
  assert.ok(h.storage.rows <= 3 * 3, `${h.storage.rows} rows written for three rooms`);
  h.start();
  assert.deepEqual(await h.ask(search(4)), FULL);
  assert.equal((await h.ask(paid(paidRoom(1), 31, 30))).room, paidRoom(1), 'its object keeps its first make');
  let c = await h.count();
  assert.deepEqual([c.now, c.days], [2, { '2026-12-27': { 2: 3 } }]);
  await h.mm.over(second);
  await h.mm.over(paidRoom(1));
  await h.mm.over(paidRoom(1));
  await h.mm.over('q-nobody');
  c = await h.count();
  assert.deepEqual([c.now, c.today], [0, '2026-12-27']);
  assert.deepEqual(await h.ask(search(4)), FULL, 'three rooms today');
});

test('a room that never said that it is over is counted for no longer than a match can last; one that was not made, not at all', async (t) => {
  let away = false;
  const h = host(t, { match_cf_rooms: 1, match_cf_day: 100 }, { fail: () => away });
  await h.pair(0);
  h.wait(LIFE_MS + WATCH_MS);
  assert.deepEqual(await h.ask(search(2)), FULL);
  h.wait(WATCH_MS);
  await h.pair(2);
  h.wait(LIFE_MS + 3 * WATCH_MS);
  away = true;
  await h.ask(search(4));
  assert.equal((await h.ask(search(5))).wait, true, 'its room could not be made');
  assert.equal((await h.count()).now, 0);
  away = false;
  h.wait(1000);
  await h.ask(search(4));
  assert.ok((await h.ask(search(5))).room);
  assert.deepEqual((await h.count()).days, { '2026-12-27': { 2: 3 } });
});

test('a room that was made, but its answer lost on the way, goes on: it is counted and its seats are kept; a paid one whose match is over is not counted again', async (t) => {
  const h = host(t, { match_cf_rooms: 1, match_cf_day: 100 });
  const there = new Set();
  let lost = 1;
  h.env.ROOM.get = ({ name }) => ({ make: async () => {
    if (there.has(name)) return false;
    there.add(name);
    if (lost-- > 0) throw new Error('its answer is lost');
    return true;
  } });
  const room = await h.pair(0);
  const c = await h.count();
  assert.deepEqual([c.now, c.days], [1, { '2026-12-27': { 2: 1 } }]);
  assert.deepEqual(await h.ask(search(4)), FULL);
  h.start();
  assert.equal((await h.ask(search(0))).room, room, 'who comes back finds his seat');
  there.add(paidRoom(1));
  assert.equal((await h.ask(paid(paidRoom(1), 30, 31))).room, paidRoom(1));
  assert.deepEqual([(await h.count()).now, (await h.count()).days], [1, c.days]);
});

test('each size of match is counted by itself, and the days of two months are kept', async (t) => {
  const h = host(t, { match_cf_rooms: 1000, match_cf_day: 1000 });
  await h.pair(0);
  for (let i = 10; i < 14; i++) await h.ask(search(i, { mode: MODE.DUO }));
  for (let i = 20; i < 28; i++) await h.ask(search(i, { mode: MODE.SQUAD }));
  assert.deepEqual((await h.count()).days, { '2026-12-27': { 2: 1, 4: 1, 8: 1 } });
  for (let d = 0; d < DAYS + 5; d++) {
    h.wait(24 * 60 * MIN);
    await h.pair(0);
  }
  const { days } = await h.count();
  assert.equal(Object.keys(days).length, DAYS);
  assert.ok(Object.keys(days).at(-1) === dayOf(Date.now()) && !('2026-12-27' in days));
  h.start();
  assert.deepEqual((await h.count()).days, days, 'as a new object reads them');
});

test('GET /v1/mm/count: with the signature of wa-api only, and it says what is missing while this host does not play', async (t) => {
  const h = host(t);
  await h.pair(0);
  await h.ask(search(2));
  const { env } = h;
  const c = await h.count();
  assert.deepEqual(c, {
    ok: true, off: '', now: 1, at_once: LIMITS.rooms, today: '2026-12-27', a_day: LIMITS.day, days: { '2026-12-27': { 2: 1 } }, city: '', waiting: { '1:n': 1 },
  });
  const ask = async (headers, method = 'GET', e = env) => (await handle(new Request(`https://wa-match.example${COUNT_PATH}`, { method, headers }), e)).status;
  const signed = (key, method = 'GET', path = COUNT_PATH) => signHeaders(key, method, path, new Uint8Array(0), Date.now());
  assert.deepEqual([
    await ask({}), await ask(await signed('another-key-0123456789abcdefghijkl')), await ask(await signed(CF_KEY, 'POST')), await ask(await signed(CF_KEY, 'GET', '/v1/mm')),
    await ask(await signed(CF_KEY), 'POST'), await ask(await signed(CF_KEY), 'GET', { ...env, MATCH_SERVER_KEY_CF: undefined }),
  ], [401, 401, 401, 401, 405, 503]);
  env.MATCH_TICKET_KEY = undefined;
  assert.equal((await h.count()).off, 'MATCH_TICKET_KEY');
});

test('a room as old as no match can be ends without a winner, and says so to the matchmaker', async (t) => {
  t.mock.timers.enable({ apis: ['Date', 'setTimeout'], now: T0 });
  const over = [];
  const env = { MM: { idFromName: (name) => ({ name }), get: () => ({ over: async (id) => over.push(id) }) } };
  const obj = new (makeRoomObject(Base, { admit: () => ({ kick: KICK.BAD_TICKET }) }))(new FakeCtx(), env);
  obj.make({ id: 'r-old', mode: MODE.SOLO, map: 1, teams: 2, maxPlayers: 2, players: [{ slot: 0, team: 0, account: 'a' }, { slot: 1, team: 1, account: 'b' }] });
  obj.room.match.begin(0);                         // (a match that nothing ends: for all it knows nobody is away, and it is slow)
  for (const p of obj.room.slots) p.awaySince = -1;
  const step = async (ms, each = 1000) => {
    for (let at = 0; at < ms; at += each) t.mock.timers.tick(each);
    await obj.alarm();
  };
  for (let at = 0; at < LIFE_MS - WATCH_MS; at += WATCH_MS) {
    await step(WATCH_MS);
    assert.ok(obj.room.match.phase >= PHASE.PREP && obj.room.match.phase <= PHASE.BREAK, `it goes on after ${at / MIN} minutes`);
  }
  assert.deepEqual(over, []);
  await step(2 * WATCH_MS);
  assert.deepEqual([obj.room.match.phase, obj.room.match.result.reason], [PHASE.VOID, RESULT_REASON.VOID]);
  await step(15000, 10);
  assert.deepEqual([obj.room.finished, over], [true, ['r-old']]);
});

test('an object made anew after its match, the report still on its way, says too that it is over; one whose match goes on does not', async (t) => {
  t.mock.timers.enable({ apis: ['Date', 'setTimeout'], now: T0 });
  t.mock.method(console, 'error', () => {});
  const over = [];
  const env = {
    MATCH_SERVER_KEY_CF: CF_KEY, API: { fetch: async () => new Response('{}', { status: 503 }) },
    MM: { idFromName: (name) => ({ name }), get: () => ({ over: async (id) => over.push(id) }) },
  };
  const ctx = new FakeCtx();
  const anew = () => new (makeRoomObject(Base, { admit: () => ({ kick: KICK.BAD_TICKET }) }))(ctx, env);
  const settled = async (obj) => {
    for (let i = 0; i < 1000 && (obj.outbox.sending || obj.outbox.entries.get('r-1:r')?.tries === 0); i++) await new Promise((ok) => setImmediate(ok));
  };
  anew().make({ id: 'r-1', mode: MODE.SOLO, map: 1, teams: 2, maxPlayers: 2, players: [{ slot: 0, team: 0, account: 'a' }, { slot: 1, team: 1, account: 'b' }] });
  const obj = anew();
  await obj.alarm();
  assert.ok(obj.room && !obj.room.finished);
  for (let ms = 0; ms < 61000; ms += 50) t.mock.timers.tick(50);
  await settled(obj);
  assert.deepEqual([obj.room.match.phase, obj.outbox.size, over], [PHASE.VOID, 1, []], 'over, and its lines not yet closed');
  t.mock.timers.setTime(Date.now() + 60 * MIN);      // (its next try)
  for (let i = 0; i < 2; i++) await settled(anew());
  assert.deepEqual(over, ['r-1', 'r-1'], 'each new object once');
});

// ------------------------------------------------------------ on the runtime itself

test('on workerd: one room at a time; its end makes room for the next, and a new version of the host knows what goes on', async (t) => {
  const h = await startMatch({ cfg: { match_cf_rooms: 1, match_cf_day: 3 } });
  t.after(() => h.stop());
  const seats = async (...who) => {
    let last;
    for (const i of who) last = (await h.ask(search(i))).body;
    return last;
  };
  const room = (await seats(0, 1)).room;
  assert.match(room, /^q-/);
  assert.deepEqual(await seats(2), FULL);
  const config = { id: room, mode: MODE.SOLO, players: [{ account: account(0), team: 0 }, { account: account(1), team: 1 }] };
  const lines = [];
  for (const slot of [0, 1]) {
    const line = await Line.open(await addressOf(h, room));
    line.send(encodeClient({ type: CT.HELLO, proto: PROTO, numbers: NUMBERS_V, ticket: await ticketOf(config, slot) }));
    await until('the welcome', () => line.got.some((m) => decodeServer(m).type === S.WELCOME));
    line.send(encodeClient({ type: CT.READY, ready: 1 }));
    lines.push(line);
  }
  assert.equal((await h.count()).now, 1);
  await h.restart();
  assert.equal((await h.count()).now, 1, 'it goes on: its players come back');
  assert.deepEqual(await seats(2), FULL);
  const back = await Line.open(await addressOf(h, room));
  back.send(encodeClient({ type: CT.HELLO, proto: PROTO, numbers: NUMBERS_V, ticket: await ticketOf(config, 0) }));
  await until('the welcome', () => back.got.some((m) => decodeServer(m).type === S.WELCOME));
  back.send(encodeClient({ type: CT.LEAVE }));
  await until('the room is over', async () => (await h.count()).now === 0, 60000);
  assert.match((await seats(2, 3)).room, /^q-/);
  const c = await h.count();
  assert.deepEqual([c.now, Object.values(c.days)], [1, [{ 2: 2 }]]);
  assert.equal(h.reports.map((r) => JSON.parse(r.body)).filter((r) => r.kind === 'result').length, 1);
});
