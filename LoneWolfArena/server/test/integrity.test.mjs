// THE INTEGRITY REPORT on the match ticket (src/match.js, audit B1-B3): an optional "integrity"
// string, read only in its one form, never a 400, never stored, logged or sent to a host; a
// sig=mismatch is refused (403 "integrity") only while match_integrity_refuse is on.
import assert from 'node:assert/strict';
import { after, before, test } from 'node:test';
import { handle } from '../match/src/cf/room_do.js';
import { makeMatchmakerObject } from '../match/src/cf/mm_do.js';
import { MODE, PROTO } from '../match/src/core/codec.js';
import { NUMBERS_V } from '../match/src/core/gen/weapons.js';
import { INTEGRITY_MAX, integrityOf } from '../src/match.js';
import { T0, clock, makeEnv, makeKeys, players, post, q, setCfg } from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(8);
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

/** wa-match as its Worker is (one matchmaker, rooms recording make()); asks: every body wa-api sent it. */
function setup() {
  const made = [];
  const asks = [];
  const hostEnv = {
    MATCH_SERVER_KEY: SERVER_KEY,
    ROOM: { idFromName: (name) => ({ name }), get: () => ({ make: async (config) => (made.push(config), true) }) },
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
  return { env, made, asks };
}

const ask = (env, p, body) => post(env, p, '/v1/match/ticket', { proto: PROTO, numbers: NUMBERS_V, q: `q-${p.name}`, ...body });

test('integrityOf: "v1 sig=<ok|mismatch|unknown>" and at most 8 checks of 2 to 5 letters = 0, 1 or ?; anything else is absent', () => {
  assert.equal(INTEGRITY_MAX, 80);
  const good = [
    ['v1 sig=ok', 'ok'], ['v1 sig=mismatch', 'mismatch'], ['v1 sig=unknown', 'unknown'],
    ['v1 sig=ok dbg=0 root=1 hook=? emu=0', 'ok'],
    [`v1 sig=mismatch${' abcde=1'.repeat(8)}`, 'mismatch'], // 79 characters: the longest of the form
  ];
  for (const [v, sig] of good) assert.equal(integrityOf(v), sig, v);
  const absent = [
    undefined, null, 0, 1, true, {}, [], ['v1 sig=ok'], '', 'v1', 'v1 sig=', 'v1 sig=bad', 'v2 sig=ok', 'V1 sig=ok',
    'v1 sig=OK', 'v1  sig=ok', ' v1 sig=ok', 'v1 sig=ok ', 'v1 sig=ok\n', 'v1 sig=ok dbg=2', 'v1 sig=ok d=1',
    'v1 sig=ok abcdef=1', 'v1 sig=ok DBG=1', 'v1 sig=ok dbg=1=1', 'v1 sig=mismatch,dbg=1', 'v1 sig=ok dbg:1',
    `v1 sig=ok${' ab=1'.repeat(9)}`, `v1 sig=ok${' ab=1'.repeat(20)}`, 'v1 sig=ok'.padEnd(10000, ' ab=1'),
  ];
  for (const v of absent) assert.equal(integrityOf(v), null, JSON.stringify(v)?.slice(0, 60));
});

test('the switch off (the default): every ticket is served as before, whatever integrity says; a bad one is never a 400', async () => {
  const { env, made } = setup();
  const [a, b, c, d] = await players(env, 4);
  const wa = await ask(env, a, { mode: MODE.SOLO, integrity: 'v1 sig=mismatch dbg=1' });
  assert.deepEqual([wa.status, wa.body.wait], [200, true]);
  clock.add(1000);
  const sb = await ask(env, b, { mode: MODE.SOLO, integrity: 12345 });
  assert.equal(sb.status, 200);
  assert.ok(sb.body.ticket, 'a seat');
  assert.deepEqual(made[0].players.map((p) => p.account), [a.id, b.id]);
  for (const integrity of ['x'.repeat(300), { sig: 'mismatch' }, ['v1 sig=mismatch'], null, 'v1 sig=mismatch']) {
    const r = await ask(env, c, { mode: MODE.DUO, integrity });
    assert.equal(r.status, 200, JSON.stringify(integrity).slice(0, 40));
  }
  const room = await ask(env, d, { q: 'q-room-d', code: 'new', integrity: 'v1 sig=mismatch' });
  assert.equal(room.status, 200, 'a custom room as before');
  clock.set(T0);
});

test('the switch on: sig=mismatch is 403 "integrity" (quick, custom and paid rooms); ok, unknown, absent and other forms play; leave is never refused', async () => {
  const { env, made } = setup();
  const [a, b, c, d] = await players(env, 4);
  setCfg(env, 'match_integrity_refuse', true);
  try {
    for (const body of [
      { mode: MODE.SOLO }, { mode: MODE.DUO }, { code: 'new' }, { tid: '0123456789abcdef' },
    ]) {
      const r = await ask(env, a, { ...body, integrity: 'v1 sig=mismatch emu=0' });
      assert.deepEqual([r.status, r.body.ok, r.body.err], [403, false, 'integrity'], JSON.stringify(body));
    }
    const left = await post(env, a, '/v1/match/ticket', { leave: true, integrity: 'v1 sig=mismatch' });
    assert.deepEqual([left.status, left.body.left], [200, true], 'leave');
    assert.equal((await ask(env, a, { mode: MODE.SOLO, integrity: 'v1 sig=ok dbg=0' })).body.wait, true, 'ok plays');
    clock.add(1000);
    const sb = await ask(env, b, { mode: MODE.SOLO, integrity: 'v1 sig=unknown root=?' });
    assert.equal(sb.status, 200, 'unknown plays');
    assert.deepEqual(made[0].players.map((p) => p.account), [a.id, b.id]);
    assert.equal((await ask(env, c, { mode: MODE.SOLO })).body.wait, true, 'none sent: plays (every old game)');
    clock.add(1000);
    const sd = await ask(env, d, { mode: MODE.SOLO, integrity: 'v1 sig=mismatch ' });
    assert.equal(sd.status, 200, 'another form counts as absent, even one that names a mismatch');
    assert.deepEqual(made[1].players.map((p) => p.account), [c.id, d.id]);
    setCfg(env, 'match_integrity_refuse', false);
    assert.equal((await ask(env, a, { mode: MODE.SOLO, integrity: 'v1 sig=mismatch' })).status, 200, 'off again: as before');
  } finally {
    setCfg(env, 'match_integrity_refuse', false);
    clock.set(T0);
  }
});

test('the report is only for that ask: never sent to a match host, never written to the database, never in a log line', async () => {
  const { env, asks } = setup();
  const [a, b] = await players(env, 2);
  const mark = 'zqxwv';
  const lines = [];
  const real = { log: console.log, warn: console.warn, error: console.error, info: console.info, debug: console.debug };
  for (const k of Object.keys(real)) console[k] = (...x) => lines.push(x.map(String).join(' '));
  try {
    await ask(env, a, { mode: MODE.SOLO, integrity: `v1 sig=mismatch ${mark}=1` });
    await ask(env, b, { mode: MODE.SOLO, integrity: `v1 sig=ok ${mark}=0` });
    await ask(env, a, { code: 'new', integrity: `v1 sig=unknown ${mark}=?` });
    setCfg(env, 'match_integrity_refuse', true);
    const r = await ask(env, b, { mode: MODE.SOLO, integrity: `v1 sig=mismatch ${mark}=1` });
    assert.equal(r.status, 403);
    await ask(env, b, { mode: MODE.SOLO, integrity: `not the form ${mark}` });
  } finally {
    Object.assign(console, real);
    setCfg(env, 'match_integrity_refuse', false);
  }
  assert.ok(asks.length >= 3, `the host was asked (${asks.length})`);
  for (const body of asks) {
    assert.ok(!body.includes(mark) && !body.includes('integrity') && !body.includes('sig='), 'no host ask carries it');
  }
  assert.ok(!lines.some((l) => l.includes(mark) || l.includes('sig=')), 'no log line names it');
  const tables = q(env, "SELECT name FROM sqlite_master WHERE type = 'table'").map((r) => r.name);
  for (const t of tables) assert.ok(!JSON.stringify(q(env, `SELECT * FROM "${t}"`)).includes(mark), `table ${t} keeps nothing of it`);
  clock.set(T0);
});
