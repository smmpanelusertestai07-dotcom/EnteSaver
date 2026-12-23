// The relay's two off-by-default checks (relay/src/hub.js; SERVER.txt THE RELAY):
//   relay_exact_subs   (audit D1): a filter with a wildcard the games never use gets SUBACK 0x80, and
//                      a socket that has one already is closed at the next alarm;
//   relay_replay_check (audit D3): a login whose signed ts was used before, or is more than
//                      REPLAY_SLACK older than the account's newest login, gets CONNACK 5.
import assert from 'node:assert/strict';
import { after, before, describe, test } from 'node:test';
import { CLOCK_SLACK, MAX_SUBS, PRUNE_EVERY, RECHECK_EVERY, REPLAY_SLACK } from '../src/hub.js';
import { ROOT, gamesWildcard, hasWildcard } from '../src/mqtt.js';
import { MIN, SEC, T0, clock, makeEnv, makeKeys, players, setCfg } from '../../test/helpers.mjs';
import { Client, makeHubFor, publish, relayPass, subscribePacket } from './fakes.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(6);
});
after(() => clock.restore());

const R = (t) => `${ROOT}/${t}`;
const HOUR = 3600 * 1000;
const CONNACK_OK = [{ type: 2, body: [0, 0] }];
const CONNACK_REFUSED = [{ type: 2, body: [0, 5] }];

async function setup(n = 2) {
  clock.set(T0);
  const env = makeEnv();
  const ps = await players(env, n, 'G');
  const hub = await makeHubFor(env);
  return { env, ps, hub };
}

async function online(hub, p, o = {}) {
  const c = new Client(hub);
  assert.deepEqual(await c.login(p, o), CONNACK_OK);
  return c;
}

// The SUBACK codes of one SUBSCRIBE of these filters (under ROOT).
async function codes(c, pid, ...filters) {
  await c.send(subscribePacket(pid, ...filters.map(R)));
  const [ack] = c.take();
  assert.equal(ack.type, 9);
  assert.deepEqual(ack.body.slice(0, 2), [pid >> 8, pid & 0xff]);
  return ack.body.slice(2);
}

// Every filter the released games subscribe to (Godot 1.12.0 to 1.14.1, scripts/cloud.gd; the
// Unity port the same): read from each version's code (lane notes, 18 Dec).
const gamesFilters = (me) => [
  'lobby', `u/${me}`, 'r/0f1e2d3c4b5a6978', 'g/gid0123', 'g/gid0123/v', 'c/123456', 'c/654321', 'gc/12',
  'mm/seek', 'mm/t1', 'mm/t2', 'mm/g2', 'mm/g4', `rm/${me}`, 'p/+', 'rm/+', `fr/${me}/+`, `fa/${me}/+`, `fm/${me}/+`,
];
// Wildcards no game uses: each would hear every match room, group, code room, search ... at once.
const WIDE = ['r/+', 'r/#', 'g/+', 'g/#', 'g/gid0123/#', 'g/+/v', 'c/+', 'gc/+', 'mm/+', 'mm/#', 'lobby/#', 'p/#', 'rm/#', 'p/+/x'];

describe('relay_exact_subs (D1)', () => {
  test('gamesWildcard: only p/+, rm/+ and the account\'s own fr|fa|fm/<me>/+; a filter without a wildcard is not its business', () => {
    const me = 'a'.repeat(32);
    for (const f of gamesFilters(me)) assert.equal(gamesWildcard(me, R(f)), true, f);
    for (const f of [...WIDE, `fr/${me}/#`, `fm/${'b'.repeat(32)}/+`, 'fr/+/+', `u/${me}/#`]) assert.equal(gamesWildcard(me, R(f)), false, f);
    assert.deepEqual(['lobby', 'p/+', 'lobby/#', 'r/x'].map((f) => hasWildcard(R(f))), [false, true, true, false]);
  });

  test('off (the default): every filter as before, the wide ones too', async () => {
    const { ps, hub } = await setup(2);
    const [a, b] = ps;
    const s = await online(hub, a);
    assert.deepEqual(await codes(s, 1, ...WIDE), WIDE.map(() => 0));
    const o = await online(hub, b);
    await o.send(publish(R('r/0f1e2d3c4b5a6978'), 'a room\'s packet'));
    assert.ok(s.publishes().includes('r/0f1e2d3c4b5a6978=a room\'s packet'), 'heard, as today');
  });

  test('on: every filter of every released version is granted; other wildcards get 0x80 each and hear nothing', async () => {
    const { env, ps, hub } = await setup(2);
    const [a, b] = ps;
    setCfg(env, 'relay_exact_subs', true);
    try {
      const s = await online(hub, a);
      const game = gamesFilters(a.id);
      assert.ok(game.length <= MAX_SUBS);
      assert.deepEqual(await codes(s, 2, ...game), game.map(() => 0), 'the games: all granted');
      const w = await online(hub, a);
      assert.deepEqual(await codes(w, 3, ...WIDE), WIDE.map(() => 0x80), 'the wide ones: all refused');
      assert.deepEqual(await codes(w, 4, 'p/+', 'r/+', `fm/${a.id}/+`, 'lobby/#', 'lobby'), [0, 0x80, 0, 0x80, 0], 'each filter its own code');
      assert.deepEqual(await codes(w, 5, `fr/${b.id}/+`, `fr/${a.id}/#`), [0x80, 0x80], 'another\'s letters, or all of one\'s own levels');
      assert.equal(w.closed, false, 'a refusal never closes the socket');
      const o = await online(hub, b);
      await o.send(publish(R('r/0f1e2d3c4b5a6978'), 'a room\'s packet'), publish(R('g/gid9999'), 'a group\'s'), publish(R('lobby'), 'hello'));
      assert.deepEqual(w.publishes(), ['lobby=hello'], 'only what it may hear');
      assert.ok(s.publishes().includes('r/0f1e2d3c4b5a6978=a room\'s packet'), 'the room\'s own subscriber hears it');
      setCfg(env, 'relay_exact_subs', false);
      assert.deepEqual(await codes(w, 6, 'r/+'), [0], 'off again: as before');
    } finally {
      setCfg(env, 'relay_exact_subs', false);
    }
  });

  test('on: a socket that has such a filter already is closed when the alarm comes, within minutes; the games\' sockets stay', async () => {
    const { env, ps, hub } = await setup(3);
    const [a, b, c] = ps;
    const game = await online(hub, a);
    const filters = gamesFilters(a.id);
    assert.deepEqual(await codes(game, 1, ...filters), filters.map(() => 0));
    const look = async () => {
      clock.add(RECHECK_EVERY);
      await hub.alarm();
    };
    // it subscribed before the setting was on
    const early = await online(hub, b);
    assert.deepEqual(await codes(early, 1, 'p/+', 'g/#'), [0, 0]);
    await look();
    assert.equal(early.closed, false, 'off: it stays');
    setCfg(env, 'relay_exact_subs', true);
    try {
      await look();
      assert.deepEqual([early.closed, game.closed], [true, false]);
      const again = await online(hub, b);
      assert.deepEqual(await codes(again, 1, 'p/+', 'g/#'), [0, 0x80], 'it may come back, without that filter');
      // it subscribed while the settings could not be read and the hub, just awake, had none from before
      setCfg(env, 'relay_exact_subs', true);
      const { prepare } = env.DB;
      env.DB.prepare = () => {
        throw new Error('D1 down');
      };
      assert.deepEqual(await codes(again, 2, 'r/+'), [0]);
      await look();
      assert.equal(again.closed, false, 'they still cannot be read: nobody is closed');
      env.DB.prepare = prepare;
      await look();
      assert.deepEqual([again.closed, game.closed], [true, false]);
      // the alarm of the retention run looks as well
      setCfg(env, 'relay_exact_subs', false);
      const late = await online(hub, c);
      assert.deepEqual(await codes(late, 1, 'mm/#'), [0]);
      setCfg(env, 'relay_exact_subs', true);
      clock.set(T0 + PRUNE_EVERY);
      await hub.alarm();
      assert.deepEqual([late.closed, game.closed], [true, false]);
      const o = await online(hub, b);
      await o.send(publish(R('r/0f1e2d3c4b5a6978'), 'a room\'s packet'));
      assert.ok(game.publishes().includes('r/0f1e2d3c4b5a6978=a room\'s packet'), 'and it hears what it asked for');
    } finally {
      setCfg(env, 'relay_exact_subs', false);
    }
  });
});

describe('relay_replay_check (D3)', () => {
  const rows = (hub) => hub.ctx.storage.sql.exec('SELECT id, ts, at FROM logins ORDER BY id, ts').toArray();

  test('off (the default): one password signs in again and again, as today; nothing is kept', async () => {
    const { ps, hub } = await setup(1);
    const pass = relayPass(ps[0], Date.now());
    for (let i = 0; i < 3; i++) await online(hub, ps[0], { pass });
    assert.deepEqual(rows(hub), []);
  });

  test('on: a used password is refused; a phone\'s several sockets, out of order and with a clock ahead, all get in', async () => {
    const { env, ps, hub } = await setup(2);
    const [a, b] = ps;
    setCfg(env, 'relay_replay_check', true);
    try {
      const t = Date.now();
      const pass = relayPass(a, t);
      await online(hub, a, { pass });
      const again = new Client(hub);
      assert.deepEqual(await again.login(a, { pass }), CONNACK_REFUSED, 'the same password: refused');
      assert.equal(again.closed, true);
      await online(hub, a, { ts: t + 5 });                       // a second socket: its own ts
      await online(hub, a, { ts: t - 20 * SEC });                // its CONNECT came late, or the offset moved back
      await online(hub, b, { ts: t });                           // another account's same ts: its own
      const old = new Client(hub);
      assert.deepEqual(await old.login(a, { ts: t - REPLAY_SLACK - 1 }), CONNACK_REFUSED, 'older than the newest by more than the slack');
      // a phone whose clock runs 2 h ahead (before it learnt the server's clock), then right
      const ahead = t + 2 * HOUR;
      await online(hub, a, { ts: ahead });
      clock.add(MIN);
      await online(hub, a, { ts: Date.now() }); // the newest counts at the hub's clock, not 2 h ahead
      const copy = new Client(hub);
      assert.deepEqual(await copy.login(a, { ts: ahead }), CONNACK_REFUSED, 'the ahead password: used');
      // later: the newest moves on, every password before the slack is gone
      clock.add(10 * MIN);
      await online(hub, a, { ts: Date.now() });
      for (const ts of [t, t + 5, t - 20 * SEC]) {
        const c = new Client(hub);
        assert.deepEqual(await c.login(a, { ts }), CONNACK_REFUSED, `ts ${ts - t}`);
      }
      // refusals keep nothing; the table keeps the slack's logins and the newest only
      assert.deepEqual(rows(hub).filter((r) => r.id === a.id).map((r) => r.ts - t), [2 * HOUR, 11 * MIN].sort((x, y) => x - y));
      assert.deepEqual(rows(hub).filter((r) => r.id === b.id).map((r) => r.ts - t), [0]);
    } finally {
      setCfg(env, 'relay_replay_check', false);
    }
  });

  test('the retention run drops the logins the clock check refuses anyway; off again, logins as before', async () => {
    const { env, ps, hub } = await setup(1);
    const [a] = ps;
    setCfg(env, 'relay_replay_check', true);
    try {
      const t = Date.now();
      const pass = relayPass(a, t);
      await online(hub, a, { pass });
      clock.add(CLOCK_SLACK - MIN);
      await hub.prune(Date.now());
      assert.equal(rows(hub).length, 1, 'within the clock slack: kept');
      assert.deepEqual(await new Client(hub).login(a, { pass }), CONNACK_REFUSED);
      clock.add(2 * MIN);
      await hub.prune(Date.now());
      assert.deepEqual(rows(hub), [], 'past it: gone');
      assert.deepEqual(await new Client(hub).login(a, { pass }), CONNACK_REFUSED, 'the clock check refuses it');
      setCfg(env, 'relay_replay_check', false);
      const t2 = Date.now();
      const p2 = relayPass(a, t2);
      await online(hub, a, { pass: p2 });
      await online(hub, a, { pass: p2 });
    } finally {
      setCfg(env, 'relay_replay_check', false);
      clock.set(T0);
    }
  });
});
