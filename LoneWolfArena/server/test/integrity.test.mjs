// THE INTEGRITY REPORT on the match ticket (src/match.js, audit B1-B3): an optional "integrity"
// string, read only in its one form, never a 400, never stored, logged or sent to a host; a
// sig=mismatch is refused (403 "integrity") only while match_integrity_refuse is on: a quick match's
// or a custom room's ticket, and a paid challenge's create and join (src/challenges.js) before any
// coin moves; a paid room's seat never (its player paid).
import assert from 'node:assert/strict';
import { after, before, test } from 'node:test';
import { handle } from '../match/src/cf/room_do.js';
import { makeMatchmakerObject } from '../match/src/cf/mm_do.js';
import { MODE, PROTO } from '../match/src/core/codec.js';
import { NUMBERS_V } from '../match/src/core/gen/weapons.js';
import { FakeCtx } from '../match/test/cf_fakes.mjs';
import { INTEGRITY_MAX, integrityOf } from '../src/match.js';
import { T0, audit, clock, makeEnv, makeKeys, players, post, q, q1, setCfg, startWith } from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(22);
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
    MATCH_SERVER_KEY_CF: SERVER_KEY,
    MATCH_TICKET_KEY: TICKET_KEY,
    ROOM: { idFromName: (name) => ({ name }), get: () => ({ make: async (config) => (made.push(config), true) }) },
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
  return { env, made, asks };
}

const ask = (env, p, body) => post(env, p, '/v1/match/ticket', { proto: PROTO, numbers: NUMBERS_V, q: `q-${p.name}`, ...body });

// A paid challenge's create body (1 a side, fee 10).
const ROOM = { code: '123456', name: 'ROOM', size: 1, fee: 10 };

// What a refused create or join must leave alone: the caller's wallets, every challenge and entry,
// the ledger.
const moneyOf = (env, p) => ({
  wallet: q1(env, 'SELECT coins, win_coins FROM accounts WHERE id = ?', p.id),
  challenges: q(env, 'SELECT tid, host, state FROM challenges ORDER BY tid'),
  entries: q(env, 'SELECT tid, pid, st, amt, held FROM entries ORDER BY tid, pid'),
  ledger: q1(env, 'SELECT COUNT(*) AS n FROM ledger').n,
});

const coinsOf = (env, p) => q1(env, 'SELECT coins FROM accounts WHERE id = ?', p.id).coins;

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

test('the switch on: sig=mismatch is 403 "integrity" (quick matches and custom rooms; a paid room\'s seat is not asked about it); ok, unknown, absent and other forms play; leave is never refused', async () => {
  const { env, made } = setup();
  const [a, b, c, d] = await players(env, 4);
  setCfg(env, 'match_integrity_refuse', true);
  try {
    for (const body of [{ mode: MODE.SOLO }, { mode: MODE.DUO }, { code: 'new' }]) {
      const r = await ask(env, a, { ...body, integrity: 'v1 sig=mismatch emu=0' });
      assert.deepEqual([r.status, r.body.ok, r.body.err], [403, false, 'integrity'], JSON.stringify(body));
    }
    const paid = await ask(env, a, { tid: '0123456789abcdef', integrity: 'v1 sig=mismatch emu=0' });
    assert.deepEqual([paid.status, paid.body.err], [404, 'none'], 'a paid room\'s ask goes on to its own checks');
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
  const [a, b, c, d] = await players(env, 4);
  const mark = 'zqxwv';
  const lines = [];
  const real = { log: console.log, warn: console.warn, error: console.error, info: console.info, debug: console.debug };
  for (const k of Object.keys(real)) console[k] = (...x) => lines.push(x.map(String).join(' '));
  try {
    await ask(env, a, { mode: MODE.SOLO, integrity: `v1 sig=mismatch ${mark}=1` });
    await ask(env, b, { mode: MODE.SOLO, integrity: `v1 sig=ok ${mark}=0` });
    await ask(env, a, { code: 'new', integrity: `v1 sig=unknown ${mark}=?` });
    // a paid challenge's create and join carry it too
    const t = await post(env, c, '/v1/t/create', { ...ROOM, integrity: `v1 sig=mismatch ${mark}=1` });
    assert.equal(t.status, 200, JSON.stringify(t.body));
    assert.equal((await post(env, d, `/v1/t/${t.body.tid}/join`, { integrity: `v1 sig=ok ${mark}=0` })).status, 200);
    setCfg(env, 'match_integrity_refuse', true);
    const r = await ask(env, b, { mode: MODE.SOLO, integrity: `v1 sig=mismatch ${mark}=1` });
    assert.equal(r.status, 403);
    await ask(env, b, { mode: MODE.SOLO, integrity: `not the form ${mark}` });
    assert.equal((await post(env, b, '/v1/t/create', { ...ROOM, integrity: `v1 sig=mismatch ${mark}=1` })).status, 403);
    assert.equal((await post(env, a, `/v1/t/${t.body.tid}/join`, { integrity: `v1 sig=mismatch ${mark}=1` })).status, 403);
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

test('the switch off (the default): a paid challenge is made and joined whatever the report says, and the fee is paid as before', async () => {
  const { env } = setup();
  const [a, b] = await players(env, 2);
  assert.equal(q1(env, "SELECT COUNT(*) AS n FROM config WHERE k = 'match_integrity_refuse'").n, 0, 'no stored value: the default');
  const t = await post(env, a, '/v1/t/create', { ...ROOM, integrity: 'v1 sig=mismatch dbg=1' });
  assert.equal(t.status, 200, JSON.stringify(t.body));
  const was = coinsOf(env, b);
  const j = await post(env, b, `/v1/t/${t.body.tid}/join`, { integrity: 'v1 sig=mismatch' });
  assert.equal(j.status, 200, JSON.stringify(j.body));
  assert.equal(j.body.coins, was - ROOM.fee, 'the fee paid');
  assert.deepEqual(q(env, 'SELECT pid, st FROM entries ORDER BY joined, pid').map((e) => e.st), ['paid', 'paid']);
  audit(env);
});

test('paid challenges, the switch on: a create or a join whose game says sig=mismatch is 403 "integrity" before any coin moves (no challenge, no entry, no ledger row); ok, unknown, absent and other forms go on; a member\'s repeated join stays ok', async () => {
  const { env } = setup();
  const [a, b, c, d] = await players(env, 4);
  setCfg(env, 'match_integrity_refuse', true);
  try {
    let was = moneyOf(env, a);
    for (const body of [{ ...ROOM }, { ...ROOM, app: 'unity' }]) {
      const r = await post(env, a, '/v1/t/create', { ...body, integrity: 'v1 sig=mismatch dbg=0' });
      assert.deepEqual([r.status, r.body.ok, r.body.err], [403, false, 'integrity'], JSON.stringify(r.body));
      assert.deepEqual(moneyOf(env, a), was, 'no challenge, no entry, no ledger row');
    }
    // the same game reporting ok makes it; a room of 2 a side
    const t = await post(env, a, '/v1/t/create', { ...ROOM, size: 2, integrity: 'v1 sig=ok dbg=0' });
    assert.equal(t.status, 200, JSON.stringify(t.body));
    const tid = t.body.tid;
    was = moneyOf(env, b);
    for (const body of [{}, { app: 'unity' }]) {
      const r = await post(env, b, `/v1/t/${tid}/join`, { ...body, integrity: 'v1 sig=mismatch root=1' });
      assert.deepEqual([r.status, r.body.ok, r.body.err], [403, false, 'integrity'], JSON.stringify(r.body));
      assert.deepEqual(moneyOf(env, b), was, 'no entry, nothing paid, no ledger row');
    }
    // unknown, none sent (every old game) and another form: joined, the fee paid
    for (const [p, body] of [[b, { integrity: 'v1 sig=unknown' }], [c, {}], [d, { integrity: 'v1 sig=mismatch ' }]]) {
      const before = coinsOf(env, p);
      const r = await post(env, p, `/v1/t/${tid}/join`, body);
      assert.equal(r.status, 200, JSON.stringify(r.body));
      assert.equal(r.body.coins, before - ROOM.fee, `${p.name} paid`);
    }
    // a member asking again: ok whatever his game says now, nothing paid again
    const again = await post(env, b, `/v1/t/${tid}/join`, { integrity: 'v1 sig=mismatch' });
    assert.deepEqual([again.status, again.body.coins], [200, coinsOf(env, b)], JSON.stringify(again.body));
    assert.equal(q1(env, "SELECT COUNT(*) AS n FROM entries WHERE tid = ? AND st = 'paid'", tid).n, 4);
    // the report counts only with the switch on
    setCfg(env, 'match_integrity_refuse', false);
    const [e] = await players(env, 1, 'E');
    assert.equal((await post(env, e, '/v1/t/create', { ...ROOM, code: '654321', integrity: 'v1 sig=mismatch' })).status, 200, 'off again: as before');
  } finally {
    setCfg(env, 'match_integrity_refuse', false);
  }
  audit(env);
});

test('a paid room\'s seat is never refused for the report: the switch turned on after the fees were paid, or a game whose report changed since its join', async () => {
  const { env, made } = setup();
  const [a, b, c, d] = await players(env, 4);
  // made and joined while the switch is off, by games saying sig=mismatch: both paid at the start
  const t1 = await post(env, a, '/v1/t/create', { ...ROOM, integrity: 'v1 sig=mismatch' });
  assert.equal(t1.status, 200, JSON.stringify(t1.body));
  assert.equal((await post(env, b, `/v1/t/${t1.body.tid}/join`, { integrity: 'v1 sig=mismatch' })).status, 200);
  await startWith(env, a, t1.body.tid, [[a, 0], [b, 1]]);
  setCfg(env, 'match_integrity_refuse', true);
  try {
    // made and joined with the switch on by games saying ok and unknown
    const t2 = await post(env, c, '/v1/t/create', { ...ROOM, code: '654321', integrity: 'v1 sig=ok' });
    assert.equal(t2.status, 200, JSON.stringify(t2.body));
    assert.equal((await post(env, d, `/v1/t/${t2.body.tid}/join`, { integrity: 'v1 sig=unknown' })).status, 200);
    await startWith(env, c, t2.body.tid, [[c, 0], [d, 1]]);
    const paidAll = () => q(env, "SELECT st, held FROM entries ORDER BY pid").every((e) => e.st === 'in' && e.held === 1);
    assert.ok(paidAll(), 'every roster player paid');
    // every seat asked with sig=mismatch now: given, the same room for both players of a challenge
    for (const [p, o, tid] of [[a, b, t1.body.tid], [c, d, t2.body.tid]]) {
      const sp = await ask(env, p, { tid, integrity: 'v1 sig=mismatch emu=1' });
      assert.equal(sp.status, 200, JSON.stringify(sp.body));
      assert.ok(sp.body.ticket, 'a seat');
      const so = await ask(env, o, { tid, integrity: 'v1 sig=mismatch' });
      assert.equal(so.status, 200, JSON.stringify(so.body));
      assert.equal(so.body.room, sp.body.room);
      assert.match(sp.body.room, new RegExp(`^t-${tid}-`));
    }
    assert.equal(made.length, 2, 'both rooms made');
    assert.equal(q1(env, 'SELECT COUNT(*) AS n FROM match_seats').n, 4, 'four seats kept');
    // the same report on a quick match is still refused: the switch is on
    const quick = await ask(env, a, { mode: MODE.SOLO, integrity: 'v1 sig=mismatch' });
    assert.deepEqual([quick.status, quick.body.err], [403, 'integrity']);
  } finally {
    setCfg(env, 'match_integrity_refuse', false);
  }
  audit(env);
});
