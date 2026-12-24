// WHEN NO NEW ONLINE MATCH BEGINS (SERVER.txt RUNTIME SETTINGS, ONLINE MATCHES CLOSED): the owner's
// switch match_open (on as it ships) and a maintenance, against the real matchmaker of the hosts
// (match/src/host/mm.js, behind the Cloudflare host's Worker). Free: no quick match, no custom room, no
// START of one, and who waited already leaves the queue; the phone hears 403 "off" {what: "match", msg}
// or the maintenance's 503 {msg}. Paid rooms of the Unity game: none made, joined, invited to or
// started, before any coin moves; the rooms of the Godot game need no match server and go on. A match
// under way goes on to its end: whoever has a seat gets it again, whoever has not heard of his yet
// hears it, and so does every player of a paid room that was started; a leave always goes.
import assert from 'node:assert/strict';
import { after, before, describe, test } from 'node:test';
import { makeMatchmakerObject } from '../match/src/cf/mm_do.js';
import { handle } from '../match/src/cf/room_do.js';
import { HostMatchmaker, randomCode } from '../match/src/host/mm.js';
import { MODE, PROTO } from '../match/src/core/codec.js';
import { NUMBERS_V } from '../match/src/core/gen/weapons.js';
import { signedJson } from '../match/src/host/sign.js';
import { readTicket } from '../match/src/host/ticket.js';
import { FakeCtx } from '../match/test/cf_fakes.mjs';
import worker from '../src/index.js';
import { T0, audit, challenge, clock, coins, get, makeEnv, makeKeys, players, post, q, q1, send, setCfg, startWith } from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(48);
});
after(() => clock.restore());

const TICKET_KEY = 'test-only-ticket-key-0123456789abcdef';
const SERVER_KEY = 'test-only-server-key-0123456789abcdef';
const OFF_MSG = 'Online matches are switched off for now. Please try again later.';
const BACK = 'Back at 6 pm';

class Base {
  constructor(ctx, env) {
    this.ctx = ctx;
    this.env = env;
  }
}

/**
 * The Cloudflare host as it is deployed, with its two keys: its Worker and its matchmaker, the rooms' objects recording
 * make(); hold(p): a room is made only after p.
 */
function matchHost() {
  const made = [];
  let first = null;
  const env = {
    MATCH_SERVER_KEY_CF: SERVER_KEY,
    MATCH_TICKET_KEY: TICKET_KEY,
    ROOM: { idFromName: (name) => ({ name }), get: () => ({ make: async (config) => (await first, made.push(config), true) }) },
  };
  const mm = new (makeMatchmakerObject(Base))(new FakeCtx(), env);
  env.MM = { idFromName: (name) => ({ name }), get: () => mm };
  return { made, waiting: () => mm.mm.stats().waiting, hold: (p) => (first = p), fetch: (req) => handle(req, env) };
}

function setup() {
  const host = matchHost();
  const env = makeEnv({ MATCH_TICKET_KEY: TICKET_KEY, MATCH_SERVER_KEY: SERVER_KEY, MATCH_CF_URL: 'https://wa-match.test', MATCH: host });
  return { env, host };
}

const ask = (env, p, body) => post(env, p, '/v1/match/ticket', { proto: PROTO, numbers: NUMBERS_V, q: `q-${p.name}`, ...body });
const off = (r, what) => assert.deepEqual([r.status, r.body.err, r.body.what, r.body.msg], [403, 'off', 'match', OFF_MSG], what);
const shut = (r, what) => assert.deepEqual([r.status, r.body.err, r.body.msg], [503, 'maintenance', BACK], what);
const seatOf = (r) => [r.body.room, r.body.slot, r.body.team, r.body.mode];

async function result(env, room, list, winner) {
  const body = {
    id: `rep-${room.slice(-12)}`, host: 'cf', kind: 'result',
    row: {
      room, mode: MODE.SOLO, winner, reason: 0, endTick: 9000, lateTicks: 0,
      players: list.map((p, slot) => ({ slot, team: slot, account: p.id, joined: true, left: false, measures: null })),
    },
  };
  const s = await signedJson(SERVER_KEY, 'POST', '/v1/match/report', body, Date.now());
  const res = await worker.fetch(new Request('http://wa.test/v1/match/report', { method: 'POST', headers: s.headers, body: s.body }), env);
  return res.status;
}

// both ways to close them: [what, the setting, its value, the check of a refused call]
const WAYS = [
  ['the switch off', 'match_open', false, off],
  ['a maintenance', 'maintenance', BACK, shut],
];

describe('no new online match', () => {
  test('as it ships online matches are on, and the status says so; other switches do not touch them', async () => {
    clock.set(T0);
    const { env, host } = setup();
    const [a, b] = await players(env, 2, 'ON');
    const cfg = async () => (await send(env, new Request('http://wa.test/v1/status'))).body.cfg;
    assert.equal((await cfg()).match_open, true);
    setCfg(env, 'features', { buy: false, paid: false, withdraw: false, gift: false, direct_strangers: false });
    assert.equal((await ask(env, a, { mode: MODE.SOLO })).body.wait, true);
    assert.equal((await ask(env, b, { mode: MODE.SOLO })).status, 200);
    assert.equal(host.made.length, 1);
    setCfg(env, 'match_open', false);
    assert.equal((await cfg()).match_open, false, 'a game can say it before the search');
  });

  for (const [what, key, value, refused] of WAYS) {
    test(`${what}: no quick match and no custom room is begun, whoever waits already hears it at his next ask, and nobody is left in the queue`, async () => {
      clock.set(T0);
      const { env, host } = setup();
      const [a, b, c, d, e] = await players(env, 5, 'NEW');
      // one waits for a 1 v 1, two sit in a custom room's lobby
      assert.equal((await ask(env, a, { mode: MODE.SOLO })).body.wait, true);
      const lobby = await ask(env, c, { code: 'new' });
      const code = lobby.body.code;
      assert.equal((await ask(env, d, { code })).body.members.length, 2);
      setCfg(env, key, value);
      refused(await ask(env, a, { mode: MODE.SOLO }), 'the one who waited');
      assert.deepEqual(host.waiting(), {}, 'he waits no more');
      for (const mode of [MODE.SOLO, MODE.DUO, MODE.SQUAD]) refused(await ask(env, b, { mode, q: `b${mode}` }), `quick, mode ${mode}`);
      refused(await ask(env, b, { mode: MODE.DUO, group: [a.id, b.id] }), 'a group');
      refused(await ask(env, b, { code: 'new', q: 'b-new' }), 'a new custom room');
      refused(await ask(env, e, { code }), 'a custom room joined');
      refused(await ask(env, d, { code }), 'a member of the lobby');
      refused(await ask(env, c, { code, start: true }), 'its START');
      assert.equal(host.made.length, 0, 'no room was made');
      assert.deepEqual(host.waiting(), {});
      for (const p of [a, c]) assert.deepEqual([(await ask(env, p, { leave: true })).status, (await ask(env, p, { leave: true })).body.left], [200, true], 'a leave always goes');
      // open again: the next search is as before
      setCfg(env, 'match_open', true);
      setCfg(env, 'maintenance', '');
      assert.equal((await ask(env, a, { mode: MODE.SOLO, q: 'again' })).body.wait, true);
      clock.add(1000);
      assert.equal((await ask(env, b, { mode: MODE.SOLO, q: 'again' })).body.team, 1);
      assert.equal(host.made.length, 1);
    });

    test(`${what}: a match under way goes on: the same seat again with a fresh ticket, and whoever had not heard of his seat yet gets it; a new search is refused`, async () => {
      clock.set(T0);
      const { env, host } = setup();
      const [a, b, c, d] = await players(env, 4, 'RUN');
      // a quick match whose first player has not asked since its room was made, and a started custom room
      assert.equal((await ask(env, a, { mode: MODE.SOLO })).body.wait, true);
      const { code } = (await ask(env, c, { code: 'new' })).body;
      clock.add(1000);
      const sb = await ask(env, b, { mode: MODE.SOLO });
      assert.equal((await ask(env, d, { code })).status, 200);
      const sc = await ask(env, c, { code, start: true });
      assert.deepEqual([sb.status, sc.status, host.made.length], [200, 200, 2]);
      setCfg(env, key, value);
      clock.add(2000);
      const la = await ask(env, a, { mode: MODE.SOLO });
      assert.equal(la.status, 200, JSON.stringify(la.body));
      assert.deepEqual(seatOf(la), [host.made[0].id, 0, 0, MODE.SOLO], 'his seat, though he hears of it only now');
      assert.deepEqual([la.body.vs, sb.body.vs], [b.name, a.name]);
      const again = await ask(env, b, { mode: MODE.SOLO });
      assert.deepEqual(seatOf(again), seatOf(sb), 'a phone that comes back');
      const [t1, t2] = await Promise.all([sb, again].map((r) => readTicket(TICKET_KEY, r.body.ticket)));
      assert.deepEqual([t2.room, t2.account, t2.slot], [t1.room, b.id, 1]);
      assert.notEqual(t2.nonce, t1.nonce, 'a fresh ticket');
      assert.deepEqual(seatOf(await ask(env, c, { code, start: true })), seatOf(sc), 'the custom room\'s owner');
      const ld = await ask(env, d, { code });
      assert.deepEqual(seatOf(ld), [host.made[1].id, 1, 1, MODE.SOLO], 'its other player');
      clock.add(20 * 60 * 1000);
      assert.deepEqual(seatOf(await ask(env, b, { mode: MODE.SOLO })), seatOf(sb), 'as long as a seat is kept');
      refused(await ask(env, b, { mode: MODE.SOLO, q: 'another-search' }), 'a new search');
      assert.equal(host.made.length, 2, 'no room was made since');
    });
  }

  test('a room that is being made at that moment is played: its players wait for it and get their seats', async () => {
    clock.set(T0);
    const { env, host } = setup();
    const [a, b] = await players(env, 2, 'MAKE');
    let made;
    host.hold(new Promise((r) => { made = r; }));
    assert.equal((await ask(env, a, { mode: MODE.SOLO })).body.wait, true);
    clock.add(1000);
    const sb = ask(env, b, { mode: MODE.SOLO });
    while (host.waiting()['1:n'] !== undefined) await new Promise((r) => setTimeout(r, 1));
    setCfg(env, 'match_open', false);
    const wait = await ask(env, a, { mode: MODE.SOLO });
    assert.deepEqual([wait.status, wait.body.wait, wait.body.retry_ms], [200, true, 2000], 'not there yet: ask again');
    made();
    assert.equal((await sb).status, 200);
    assert.deepEqual(seatOf(await ask(env, a, { mode: MODE.SOLO })), [host.made[0].id, 0, 0, MODE.SOLO]);
  });

  test('BR plays on the Node host: closed in the same way, and its seats are asked for there', async () => {
    clock.set(T0);
    const { env, host } = setup();
    const made = [];
    const node = new HostMatchmaker(async (config) => (made.push(config), true));
    env.MATCH_NODE_URL = 'https://node.test';
    const real = globalThis.fetch;
    globalThis.fetch = async (r) => Response.json(await node.ask(await r.json()));
    try {
      const [a, b, c] = await players(env, 3, 'BR');
      let seat = null;
      for (let s = 0; s <= 60 && !seat?.body.room; s += 5) {
        clock.add(5000);
        await ask(env, a, { mode: MODE.BR });
        seat = await ask(env, b, { mode: MODE.BR });
      }
      assert.deepEqual([made.length, seat.body.room], [1, made[0].id]);
      setCfg(env, 'match_open', false);
      assert.deepEqual(seatOf(await ask(env, b, { mode: MODE.BR })), seatOf(seat));
      assert.equal((await ask(env, a, { mode: MODE.BR })).body.room, made[0].id);
      off(await ask(env, c, { mode: MODE.BR }), 'a new BR');
      assert.deepEqual([node.stats().waiting, made.length, host.made.length], [{}, 1, 0]);
    } finally {
      globalThis.fetch = real;
    }
  });

  test('the code asked for meanwhile is no room\'s: a host gives out codes from 100000 on, and is asked for one below', async () => {
    for (let i = 0; i < 2000; i++) assert.match(randomCode(), /^[1-9][0-9]{5}$/);
    clock.set(T0);
    const { env, host } = setup();
    const [a] = await players(env, 1, 'CODE');
    const codes = [];
    env.MATCH = { fetch: async (req) => (codes.push((await req.clone().json()).code), host.fetch(req)) };
    await ask(env, a, { mode: MODE.SOLO, code: 'new' });
    setCfg(env, 'match_open', false);
    for (const body of [{ mode: MODE.SOLO }, { mode: MODE.SOLO, code: 'new' }, { mode: MODE.SOLO, code: '123456' }]) off(await ask(env, a, body));
    assert.equal(codes.shift(), 'new', 'the ask as the host reads it');
    assert.equal(codes.length, 3);
    for (const code of codes) assert.match(code, /^0[0-9]{5}$/);
  });

  test('a host that does not answer, or none: 503 "match_off", which a phone asks again for a while (its match may be under way); a ban is said first', async () => {
    clock.set(T0);
    const { env } = setup();
    const [a, b] = await players(env, 2, 'DOWN');
    setCfg(env, 'match_open', false);
    env.DB.db.prepare("INSERT INTO player_bans (account, at, until, reason, admin, op) VALUES (?, ?, 0, 'cheat', 'owner', 'op-1')").run(b.id, T0);
    assert.deepEqual([(await ask(env, b, { mode: MODE.SOLO })).status, (await ask(env, b, { mode: MODE.SOLO })).body.err], [403, 'banned']);
    env.MATCH = { fetch: async () => { throw new TypeError('connection refused'); } };
    assert.deepEqual([(await ask(env, a, { mode: MODE.SOLO })).status, (await ask(env, a, { mode: MODE.SOLO })).body.err], [503, 'match_off']);
    delete env.MATCH;
    assert.deepEqual([(await ask(env, a, { mode: MODE.SOLO })).status, (await ask(env, a, { mode: MODE.SOLO })).body.err], [503, 'match_off']);
  });

  test('settings that cannot be read close no free match (it moves no coins)', async () => {
    clock.set(T0);
    const { env } = setup();
    const [a] = await players(env, 1, 'BLIND');
    setCfg(env, 'match_open', false);
    const prepare = env.DB.prepare;
    env.DB.prepare = function (sql) {
      if (/FROM config/.test(sql)) throw new Error('D1 down');
      return prepare.call(this, sql);
    };
    assert.equal((await ask(env, a, { mode: MODE.SOLO })).body.wait, true);
  });
});

describe('no new match in a paid room of the Unity game', () => {
  test('the switch off: none is made, joined, invited to or started, and no coin moves; who paid can leave, the host can cancel; the rooms of the Godot game go on', async () => {
    clock.set(T0);
    const { env } = setup();
    const [a, b, c, d, e, f] = await players(env, 6, 'PAID');
    const unity = await challenge(env, a, [b], { fee: 10, size: 2, app: 'unity' });
    const godot = await challenge(env, d, [], { fee: 10, code: '222222' });
    setCfg(env, 'match_open', false);
    const kept = () => [q(env, 'SELECT id, coins, win_coins FROM accounts ORDER BY id'), q(env, 'SELECT tid, pid, st, held FROM entries ORDER BY rowid'),
      q(env, 'SELECT tid, state, invited FROM challenges ORDER BY rowid'), q1(env, 'SELECT COUNT(*) AS n FROM ledger').n];
    const was = kept();
    off(await post(env, c, '/v1/t/create', { code: '333333', name: 'ROOM', size: 1, fee: 10, app: 'unity' }), 'create');
    off(await post(env, c, `/v1/t/${unity}/join`, { app: 'unity' }), 'join');
    off(await post(env, c, `/v1/t/${unity}/join`, {}), 'join from the Godot game');
    off(await post(env, a, `/v1/t/${unity}/invite`), 'invite');
    off(await post(env, a, `/v1/t/${unity}/start`, { roster: [{ id: a.id, team: 0 }, { id: b.id, team: 1 }] }), 'START');
    assert.deepEqual(kept(), was, 'nothing written');
    assert.equal((await post(env, b, `/v1/t/${unity}/join`, { app: 'unity' })).status, 200, 'a join he made before, sent again');
    assert.deepEqual([(await post(env, c, `/v1/t/${godot}/join`, { app: 'unity' })).body.err], ['other_app']);
    // what the server refused before is said first
    assert.deepEqual([(await post(env, c, `/v1/t/${'0'.repeat(16)}/join`, { app: 'unity' })).body.err], ['none']);
    assert.deepEqual([(await post(env, b, `/v1/t/${unity}/invite`)).body.err], ['host']);
    // the ways out
    assert.deepEqual([(await post(env, b, `/v1/t/${unity}/leave`)).status, coins(env, b)], [200, 200], 'his fee back');
    assert.equal((await post(env, a, `/v1/t/${unity}/cancel`)).status, 200);
    // a room of the Godot game: phone to phone
    assert.equal((await post(env, e, `/v1/t/${godot}/join`)).status, 200);
    assert.equal((await post(env, d, `/v1/t/${godot}/invite`)).status, 200);
    await startWith(env, d, godot, [[d, 0], [e, 1]]);
    assert.equal((await post(env, f, '/v1/t/create', { code: '444444', name: 'ROOM', size: 1, fee: 10 })).status, 200);
    audit(env);
    setCfg(env, 'match_open', true);
    assert.equal((await post(env, c, '/v1/t/create', { code: '333333', name: 'ROOM', size: 1, fee: 10, app: 'unity' })).status, 200);
    audit(env);
  });

  for (const [what, key, value, refused] of WAYS) {
    test(`${what}: a paid room that was started is played to its end: both get their seats, again and again, the room's report pays the winner`, async () => {
      clock.set(T0);
      const { env, host } = setup();
      const [a, b, c] = await players(env, 3, 'SEAT');
      const tid = await challenge(env, a, [b], { fee: 10, app: 'unity' });
      const roster = { roster: [{ id: a.id, team: 0 }, { id: b.id, team: 1 }] };
      assert.equal((await post(env, a, `/v1/t/${tid}/start`, roster)).status, 200);
      setCfg(env, key, value);
      const sa = await ask(env, a, { tid });
      const sb = await ask(env, b, { tid });
      assert.deepEqual([sa.status, sb.status], [200, 200], JSON.stringify([sa.body, sb.body]));
      assert.equal(sa.body.room, sb.body.room);
      assert.equal(host.made.length, 1);
      assert.deepEqual(seatOf(await ask(env, b, { tid, q: 'the-app-started-again' })), seatOf(sb));
      if (key === 'match_open') {
        const again = await post(env, a, `/v1/t/${tid}/start`, roster);
        assert.deepEqual([again.status, again.body.pot], [200, 20], 'the START that started it, sent again');
      }
      refused(await ask(env, c, { mode: MODE.SOLO }), 'a new free match');
      assert.equal((await post(env, a, `/v1/t/${tid}/beat`)).status, 200);
      assert.equal(await result(env, sa.body.room, [a, b], 1), 200);
      assert.equal((await get(env, b, `/v1/t/${tid}`)).body.t.state, 'done');
      assert.deepEqual([coins(env, a), coins(env, b)], [190, 210]);
      audit(env);
    });
  }
});
