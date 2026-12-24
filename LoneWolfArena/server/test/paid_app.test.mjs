// PAID ROOMS ACROSS APPS (SERVER.txt /v1/t/create and join, migration 0019): a paid challenge
// keeps the app it was made in (app "unity" from the Unity game; a create without it comes from the
// Godot game, every version, as every challenge made before 0019 did), and every list and page a
// phone reads before it pays says it. A join from the Unity game goes only into a room of the Unity
// game, whatever the settings say. While the runtime setting paid_same_app is on (it is off by
// default), a join from the Godot game goes only into a room of the Godot game too. A join from the
// other app is refused with 409 {"err": "other_app", "error": "other_app"} and pays nothing.
import assert from 'node:assert/strict';
import { after, before, describe, test } from 'node:test';
import { D1Shim, IP_KEY, MIGRATION_FILES, T0, audit, clock, coins, get, makeEnv, makeKeys, migrationSql, players, post, q, q1, setCfg } from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(24);
});
after(() => clock.restore());

const UNITY = { app: 'unity' };

// A paid room made by `host` (from the Unity game when unity is true), and its tid.
async function room(env, host, unity, o = {}) {
  const body = { code: o.code ?? '123456', name: 'ROOM', size: o.size ?? 1, fee: o.fee ?? 10, ...(unity ? UNITY : {}) };
  const r = await post(env, host, '/v1/t/create', body);
  assert.equal(r.status, 200, JSON.stringify(r.body));
  return r.body.tid;
}

// What a refused join must leave alone: the joiner's coins, the room's entries, the ledger.
const moneyOf = (env, p, tid) => ({
  coins: coins(env, p),
  entries: q(env, 'SELECT pid, st, amt, held FROM entries WHERE tid = ? ORDER BY rowid', tid),
  ledger: q1(env, 'SELECT COUNT(*) AS n FROM ledger').n,
});

async function refused(env, p, tid, body) {
  const was = moneyOf(env, p, tid);
  const r = await post(env, p, `/v1/t/${tid}/join`, body);
  assert.equal(r.status, 409, JSON.stringify(r.body));
  assert.deepEqual([r.body.ok, r.body.err, r.body.error], [false, 'other_app', 'other_app'], 'the body the Unity game reads');
  assert.deepEqual(moneyOf(env, p, tid), was, 'nothing paid, no entry, no ledger row');
}

async function joined(env, p, tid, body) {
  const was = coins(env, p);
  const r = await post(env, p, `/v1/t/${tid}/join`, body);
  assert.equal(r.status, 200, JSON.stringify(r.body));
  const fee = q1(env, 'SELECT fee FROM challenges WHERE tid = ?', tid).fee;
  assert.equal(r.body.coins, was - fee, 'the fee paid');
  assert.equal(q1(env, 'SELECT st FROM entries WHERE tid = ? AND pid = ?', tid, p.id).st, 'paid');
}

const appOfRoom = (env, tid) => q1(env, 'SELECT app FROM challenges WHERE tid = ?', tid).app;

describe('paid rooms across apps', () => {
  test('create keeps the app: none or "godot" is the Godot game\'s, "unity" the Unity game\'s; the card shows it; any other value is 400 and makes nothing', async () => {
    clock.set(T0);
    const env = makeEnv();
    const [a, b, c, d] = await players(env, 4);
    const t1 = await room(env, a, false, { code: '000001' });
    const t2 = await room(env, b, true, { code: '000002' });
    const r3 = await post(env, c, '/v1/t/create', { code: '000003', name: 'ROOM', size: 1, fee: 10, app: 'godot' });
    assert.equal(r3.status, 200, JSON.stringify(r3.body));
    assert.deepEqual([appOfRoom(env, t1), appOfRoom(env, t2), appOfRoom(env, r3.body.tid)], ['godot', 'unity', 'godot']);
    assert.equal((await get(env, d, `/v1/t/${t2}`)).body.t.app, 'unity', 'the challenge page');
    const list = (await get(env, d, '/v1/t/open')).body.list;
    assert.deepEqual(
      list.map((x) => [x.tid, x.app]).sort(),
      [[t1, 'godot'], [t2, 'unity'], [r3.body.tid, 'godot']].sort(),
      'the open list',
    );
    const made = q1(env, 'SELECT COUNT(*) AS n FROM challenges').n;
    for (const app of ['Unity', 'UNITY', 'web', '', 'unity ', 1, true, ['unity'], { app: 'unity' }]) {
      const r = await post(env, d, '/v1/t/create', { code: '000004', name: 'ROOM', size: 1, fee: 10, app });
      assert.deepEqual([r.status, r.body.err], [400, 'bad'], JSON.stringify(app));
    }
    assert.equal(q1(env, 'SELECT COUNT(*) AS n FROM challenges').n, made, 'nothing made');
    audit(env);
  });

  test('the switch off (as it ships): a Unity phone never joins a room of the Godot game and pays nothing; every other join goes as before; each room keeps its creator\'s app', async () => {
    clock.set(T0);
    const env = makeEnv();
    assert.equal(q1(env, "SELECT COUNT(*) AS n FROM config WHERE k = 'paid_same_app'").n, 0, 'no stored value: the default');
    const [a, b, c, d, e, f, g, h] = await players(env, 8);
    const godotRoom = await room(env, a, false, { size: 2, code: '000001' });
    const unityRoom = await room(env, b, true, { size: 2, code: '000002' });
    // a Unity phone into the Godot room: refused, asked twice too, and a room of its own is open to it
    await refused(env, c, godotRoom, UNITY);
    await refused(env, c, godotRoom, UNITY);
    await joined(env, c, unityRoom, UNITY);
    // the Godot game's phones among themselves, and into a Unity room
    await joined(env, d, unityRoom, {});
    await joined(env, e, unityRoom, { app: 'godot' });
    await joined(env, f, godotRoom, {});
    await joined(env, h, godotRoom, { app: 'godot' });
    assert.deepEqual([appOfRoom(env, godotRoom), appOfRoom(env, unityRoom)], ['godot', 'unity']);
    // one who left a Godot room does not come back to it from a Unity phone
    const l = await post(env, f, `/v1/t/${godotRoom}/leave`);
    assert.equal(l.status, 200, JSON.stringify(l.body));
    await refused(env, f, godotRoom, UNITY);
    await joined(env, f, godotRoom, {});
    // set off by hand: the same
    setCfg(env, 'paid_same_app', false);
    await refused(env, g, godotRoom, UNITY);
    audit(env);
  });

  test('a stored value of paid_same_app that is not true or false: a Unity phone still joins only rooms of the Unity game', async () => {
    clock.set(T0);
    const env = makeEnv();
    const [a, b, c, d] = await players(env, 4);
    const godotRoom = await room(env, a, false, { code: '000001' });
    const unityRoom = await room(env, b, true, { code: '000002' });
    for (const v of ['RAW:not json', 'RAW:"off"', 0, null]) {
      setCfg(env, 'paid_same_app', v);
      await refused(env, c, godotRoom, UNITY);
    }
    await joined(env, c, unityRoom, UNITY);
    await joined(env, d, godotRoom, {});
    audit(env);
  });

  test('a phone sees a room\'s app before it pays: the open list, the list by code, the lobby\'s invites and the room\'s page all say it, with the switch on or off', async () => {
    clock.set(T0);
    const env = makeEnv();
    const [a, b, c] = await players(env, 3);
    const rooms = [[await room(env, a, false, { code: '111111' }), a, 'godot', '111111'], [await room(env, b, true, { code: '222222' }), b, 'unity', '222222']];
    for (const [tid, host] of rooms) assert.equal((await post(env, host, `/v1/t/${tid}/invite`)).status, 200);
    for (const on of [false, true]) {
      setCfg(env, 'paid_same_app', on);
      const want = Object.fromEntries(rooms.map(([tid, , app]) => [tid, app]));
      const appsIn = (list) => Object.fromEntries(list.map((x) => [x.tid, x.app]));
      assert.deepEqual(appsIn((await get(env, c, '/v1/t/open')).body.list), want, `the open list (${on})`);
      assert.deepEqual(appsIn((await get(env, c, '/v1/lobby?since=0')).body.invites), want, `the invites (${on})`);
      for (const [tid, , app, code] of rooms) {
        assert.deepEqual(appsIn((await get(env, c, `/v1/t/open?code=${code}`)).body.list), { [tid]: app }, `by code (${on})`);
        assert.equal((await get(env, c, `/v1/t/${tid}`)).body.t.app, app, `the page (${on})`);
      }
    }
    audit(env);
  });

  test('the switch on: a join from the other app is 409 "other_app" both ways and pays nothing; joins from the same app go on; a member\'s repeated join stays ok', async () => {
    clock.set(T0);
    const env = makeEnv();
    setCfg(env, 'paid_same_app', true);
    const [a, b, c, d, e, f, g, h] = await players(env, 8);
    const godotRoom = await room(env, a, false, { size: 2, code: '000001' });
    const unityRoom = await room(env, b, true, { size: 2, code: '000002' });
    // Unity phone into the Godot room, Godot phone (no app, or "godot") into the Unity room
    await refused(env, c, godotRoom, UNITY);
    await refused(env, d, unityRoom, {});
    await refused(env, d, unityRoom, { app: 'godot' });
    // the same app: in
    await joined(env, d, godotRoom, {});
    await joined(env, e, godotRoom, { app: 'godot' });
    await joined(env, c, unityRoom, UNITY);
    await joined(env, f, unityRoom, UNITY);
    // a member asking again, from either app: ok, nothing more paid
    for (const [p, tid] of [[d, godotRoom], [c, unityRoom]]) {
      for (const body of [{}, UNITY]) {
        const r = await post(env, p, `/v1/t/${tid}/join`, body);
        assert.equal(r.status, 200, JSON.stringify(r.body));
        assert.equal(r.body.coins, coins(env, p));
      }
    }
    // a room that does not exist is still 404 "none"; a bad app 400 "bad"
    const none = await post(env, g, '/v1/t/0123456789abcdef/join', UNITY);
    assert.deepEqual([none.status, none.body.err], [404, 'none']);
    // after a leave, the other app cannot take the seat back
    const l = await post(env, e, `/v1/t/${godotRoom}/leave`);
    assert.equal(l.status, 200, JSON.stringify(l.body));
    await refused(env, e, godotRoom, UNITY);
    await joined(env, e, godotRoom, {});
    // switched off again: the next join of a Godot phone into a Unity room goes in, a Unity phone's
    // into a Godot room does not
    setCfg(env, 'paid_same_app', false);
    const third = await room(env, g, true, { code: '000003' });
    await joined(env, h, third, {});
    const fourth = await room(env, (await players(env, 1, 'Q'))[0], false, { code: '000004' });
    await refused(env, (await players(env, 1, 'R'))[0], fourth, UNITY);
    audit(env);
  });

  test('a bad app on a join is 400 "bad" with the switch on or off, and pays nothing', async () => {
    clock.set(T0);
    const env = makeEnv();
    const [a, b] = await players(env, 2);
    const tid = await room(env, a, false);
    for (const on of [false, true]) {
      setCfg(env, 'paid_same_app', on);
      for (const app of ['Unity', 'web', '', 7, false]) {
        const was = moneyOf(env, b, tid);
        const r = await post(env, b, `/v1/t/${tid}/join`, { app });
        assert.deepEqual([r.status, r.body.err], [400, 'bad'], `${on} ${JSON.stringify(app)}`);
        assert.deepEqual(moneyOf(env, b, tid), was);
      }
    }
    audit(env);
  });

  test('rooms made before the change (an open room in the database when 0019 is applied) are the Godot game\'s: Godot joins go on, a Unity join is refused with the switch on or off', async () => {
    clock.set(T0);
    const BEFORE = MIGRATION_FILES.filter((f) => f < '0019');
    const APP = MIGRATION_FILES.filter((f) => f >= '0019' && f < '0020');
    assert.deepEqual(APP, ['0019_challenge_app.sql'], 'the migration this test is about');
    const DB = new D1Shim();
    for (const f of BEFORE) DB.db.exec(migrationSql(f));
    const env = { DB, TEST_MODE: 'true', IP_KEY };
    setCfg(env, 'signup_bonus', 0);
    setCfg(env, 'withdraw_min_bought', 0);
    const [a, b, c, d] = await players(env, 4);
    // two open rooms as the wa-api of before made them (its create's two statements, no app)
    const oldCreate = (tid, host, code) => {
      const op = `${tid}op`;
      DB.db
        .prepare(`INSERT INTO challenges (tid, op, host, host_name, name, code, fee, size, total, public, pw, rules, created, deadline)
          SELECT ?1, ?2, a.id, a.name, 'OLD ROOM', ?4, 10, 1, 2, 1, 0, '', ?5, ?6 FROM accounts a WHERE a.id = ?3`)
        .run(tid, op, host.id, code, T0 - 60000, T0 + 600000);
      DB.db
        .prepare(`INSERT INTO entries (tid, pid, name, amt, st, joined, op, held)
          SELECT tid, host, host_name, fee, 'paid', created, op, 0 FROM challenges WHERE tid = ?1 AND op = ?2`)
        .run(tid, op);
    };
    const R1 = '0123456789abcdef';
    const R2 = 'fedcba9876543210';
    oldCreate(R1, a, '111111');
    oldCreate(R2, b, '222222');
    const rowsBefore = q(env, 'SELECT * FROM challenges ORDER BY rowid');
    audit(env);

    for (const f of APP) DB.db.exec(migrationSql(f));

    assert.deepEqual(q(env, 'SELECT * FROM challenges ORDER BY rowid'), rowsBefore.map((r) => ({ ...r, app: 'godot' })), 'every row kept, app godot');
    assert.equal((await get(env, c, `/v1/t/${R1}`)).body.t.app, 'godot');
    setCfg(env, 'paid_same_app', true);
    await refused(env, c, R1, UNITY);
    await joined(env, d, R1, {});
    setCfg(env, 'paid_same_app', false);
    await refused(env, c, R2, UNITY);
    await joined(env, c, R2, {});
    assert.deepEqual([appOfRoom(env, R1), appOfRoom(env, R2)], ['godot', 'godot']);
    audit(env);
  });
});
