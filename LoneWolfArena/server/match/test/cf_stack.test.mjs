// THE WHOLE WAY OF A MATCH on this host, on this machine: the app's signed calls to wa-api as it is (../../src, bound to
// wa-match as at Cloudflare), its seats and tickets, the phones' lines to the rooms, and the rooms' reports back, all on
// workerd (cf_local.mjs). Each scene has players of its own; two at a time are played on one host.
import assert from 'node:assert/strict';
import { after, before, describe, test } from 'node:test';
import { Player as User, signedRequest } from '../../test/helpers.mjs';
import { KICK, MODE, PHASE, PROTO } from '../src/core/codec.js';
import { NUMBERS_V } from '../src/core/gen/weapons.js';
import { RESULT_REASON } from '../src/core/rules.js';
import { Player, playing, sleep, startMatch, until } from './cf_local.mjs';

const ONE_ROUND = JSON.stringify([1, 1, true, true, true, true, 200, 1, 1, 'pick', 'ar', true, true, 'ROOM']);   // (a room's rules as the app writes them)
const LONG = 150000;                                 // (a machine that is busy with other things gets its time ...
const CALM = 100;                                    // ... and is not kept busier: the host is asked this often at most, ms)
const URL_OF = (host, prefix) => new RegExp(`^${host.url}/v1/match/${prefix}_[A-Za-z0-9_-]{22}$`);

/** An account of the app and its calls, signed as the app signs them. */
class Account extends User {
  static made = 0;

  /** n of them that said hello (each gets the test mode's coins). */
  static many(host, n, name) {
    return Promise.all(Array.from({ length: n }, async (_, i) => {
      const a = new Account(`${name}${i + 1}`, { ip: `198.51.100.${++Account.made}` });
      Object.assign(a, { host, searches: 0 });
      const r = await a.call('POST', '/v1/hello', { pk: a.pk, name: a.name, ver: '1.15.0' });
      assert.equal(r.status, 200, JSON.stringify(r));
      return a;
    }));
  }

  async call(method, path, body) {
    const req = signedRequest(this, method, path, body);
    const res = await fetch(this.host.api + path, { method, headers: req.headers, body: method === 'GET' ? undefined : await req.text() });
    return { status: res.status, ...(await res.json()) };
  }

  /** One ask for a seat; search(): the next ask is a new search, as a new START in the app is. */
  ask(more) {
    return this.call('POST', '/v1/match/ticket', { proto: PROTO, numbers: NUMBERS_V, q: `q${this.searches}-${this.name}`, outfit: 'night', ...more });
  }

  /** Asks as the app's search does, every retry_ms, until there is a seat (or another answer than "wait"). */
  async seat(more) {
    for (;;) {
      const r = await this.ask(more);
      if (!r.ok || r.ticket) return r;
      await sleep(r.retry_ms);
    }
  }

  /** Out of the match that is over, as the app goes: LEAVE in the room, and wa-api told; the next ask is a new search. */
  async quit(player) {
    player.leave();
    this.searches++;
    const r = await this.call('POST', '/v1/match/ticket', { leave: true });
    assert.deepEqual([r.status, r.left], [200, true], JSON.stringify(r));
  }

  async coins() {
    return (await this.call('GET', '/v1/me')).coins;
  }
}

/** A paid challenge of two players for `fee`, not started: its tid; startOf: the answer to its START. */
async function challengeOf([a, b], fee) {
  const c = await a.call('POST', '/v1/t/create', { code: '123456', name: 'ROOM', size: 1, fee, rules: ONE_ROUND, public: true, pw: false, app: 'unity' });
  assert.equal(c.status, 200, JSON.stringify(c));
  const j = await b.call('POST', `/v1/t/${c.tid}/join`, { app: 'unity' });
  assert.equal(j.status, 200, JSON.stringify(j));
  return c.tid;
}
const startOf = ([a, b], tid) => a.call('POST', `/v1/t/${tid}/start`, { roster: [{ id: a.id, team: 0 }, { id: b.id, team: 1 }] });
const coinsOf = (all) => Promise.all(all.map((p) => p.coins()));

describe('the whole way of a match, on workerd', { concurrency: 2 }, () => {
  let host;
  before(async () => {
    host = await startMatch({ api: true });
  });
  after(() => host.stop());

  const accounts = (n, name) => Account.many(host, n, name);
  const onLine = (seat) => new Player({ url: seat.url, ticket: seat.ticket, slot: seat.slot });
  const report = async (room) => {
    const [r] = await host.db('SELECT host, mode, reason, winner, players, row FROM match_results WHERE room = ?', room);
    return r ? { ...r, row: JSON.parse(r.row) } : null;
  };
  const reported = (room) => until(`the result of ${room} is with wa-api`, () => report(room), LONG, CALM);
  const resultOf = (p) => (p.phone?.result ? [p.phone.result.winner, p.phone.result.reason] : null);
  const began = (room, phase = PHASE.FIGHT) => until(`${room}: a round begins`, async () => {
    const r = await host.look(room);
    return r.phase === phase && r;
  }, LONG, CALM);

  /**
   * Plays a room's rounds until the match is over: in each one, a while after it began, the side that loses falls (from
   * the second round on the other side needs only that one more).
   */
  async function playOut(room, losers, players) {
    let round = 0;
    await until(`${room}: its result`, async () => {
      if (players.every((p) => p.over !== '' || p.phone?.result)) return true;
      const r = await host.look(room);
      if (r.phase === PHASE.FIGHT && r.round !== round) {
        round = r.round;
        await sleep(1000);
        if (round > 1) await host.lead(room, 1 - losers);
        await host.fall(room, losers);
      }
      return false;
    }, LONG, CALM);
    return round;
  }

  /** A paid challenge of two players for `fee`, started: its tid. */
  async function paid(both, fee) {
    const tid = await challengeOf(both, fee);
    const s = await startOf(both, tid);
    assert.equal(s.status, 200, JSON.stringify(s));
    return tid;
  }

  test('quick 1 v 1: found, played to its end, the result with wa-api; then again, in a new room, until one leaves', async () => {
    const [a, b] = await accounts(2, 'QUICK');
    const w = await a.ask({ mode: MODE.SOLO });
    assert.deepEqual([w.status, w.wait, w.retry_ms, w.waiting], [200, true, 2000, 1], JSON.stringify(w));
    const sb = await b.seat({ mode: MODE.SOLO });
    const sa = await a.seat({ mode: MODE.SOLO });
    assert.deepEqual([sa.room, sa.slot, sa.team, sb.slot, sb.team], [sb.room, 0, 0, 1, 1]);
    assert.match(sa.url, URL_OF(host, sa.room), 'the room\'s address, with its pass');
    assert.deepEqual([sa.vs, sb.vs], [b.name, a.name]);
    const first = [sa, sb].map(onLine);
    let stop = playing(first);
    try {
      const rounds = await playOut(sa.room, 1, first);
      assert.deepEqual(first.map(resultOf), [[0, RESULT_REASON.ROUNDS], [0, RESULT_REASON.ROUNDS]]);
      assert.ok(first.every((p) => p.lines.length === 1), `one line each, from the first round to the last: ${first.map((p) => p.said()).join('; ')}`);
      const r = await reported(sa.room);
      assert.deepEqual([r.host, r.mode, r.reason, r.winner, r.players], ['cf', MODE.SOLO, RESULT_REASON.ROUNDS, 0, 2]);
      assert.deepEqual(r.row.players.map((p) => [p.account, p.deaths, p.joined, p.left]), [[a.id, 0, true, false], [b.id, rounds, true, false]]);
      for (const p of [a, b]) assert.equal((await host.db('SELECT matches FROM match_trust WHERE account = ?', p.id))[0].matches, 1);
      await a.quit(first[0]);
      await b.quit(first[1]);
    } finally {
      stop();
    }
    const [ta, tb] = await Promise.all([a, b].map((p) => p.seat({ mode: MODE.SOLO })));
    assert.equal(ta.room, tb.room);
    assert.notEqual(ta.room, sa.room, 'a room of its own');
    const again = [ta, tb].map(onLine);
    stop = playing(again);
    try {
      await began(ta.room);
      const [stays, leaves] = again;
      leaves.leave();
      await until('who stays has won', () => resultOf(stays), LONG);
      assert.deepEqual(resultOf(stays), [stays.slot, RESULT_REASON.LEFT]);
      const r = await reported(ta.room);
      assert.deepEqual([r.reason, r.winner, r.row.players.map((p) => p.left)], [RESULT_REASON.LEFT, stays.slot, [leaves.slot === 0, leaves.slot === 1]]);
      assert.deepEqual(await host.db('SELECT * FROM match_actions'), [], 'nobody is punished for leaving');
    } finally {
      stop();
    }
  });

  test('a custom room, 2 v 2: its code, its lobby, its owner\'s start and rules; one leaves, his side plays on and wins', async () => {
    const [a, b, c, d] = await accounts(4, 'CUSTOM');
    const { code, ...o } = await a.ask({ code: 'new', rules: ONE_ROUND });
    assert.match(code ?? '', /^[1-9][0-9]{5}$/, JSON.stringify(o));
    assert.deepEqual((await b.ask({ code, team: 1 })).members, [{ name: a.name, team: 0, owner: true }, { name: b.name, team: 1, owner: false }]);
    assert.equal((await b.ask({ code, start: true })).err, 'owner');
    // (each phone asks on by itself, as in the app's lobby: who is silent for ten seconds is no longer in the room)
    const others = Promise.all([[b, 1], [c, 0], [d, 1]].map(([p, team]) => p.seat({ code, team })));
    await until('all four are in it', async () => (await a.ask({ code })).members?.length === 4, LONG, 500);
    const sa = await until('its owner starts it', async () => {
      const r = await a.ask({ code, start: true });
      return r.ticket && r;
    }, LONG, 500);
    assert.match(sa.room, /^c-/);
    const seats = [sa, ...(await others)];
    assert.ok(seats.every((s) => s.room === sa.room && s.mode === MODE.DUO), JSON.stringify(seats));
    assert.deepEqual(seats.map((s) => s.team), [0, 1, 0, 1]);
    const players = seats.map(onLine);
    const stop = playing(players);
    try {
      await began(sa.room);
      players[2].leave();
      assert.equal(await playOut(sa.room, 1, players), 1, 'one round, as the owner said');
      assert.deepEqual([0, 1, 3].map((i) => resultOf(players[i])), Array(3).fill([0, RESULT_REASON.ROUNDS]));
      const r = await reported(sa.room);
      assert.deepEqual([r.mode, r.reason, r.winner, r.players], [MODE.DUO, RESULT_REASON.ROUNDS, 0, 4]);
      assert.deepEqual(r.row.players.filter((p) => p.left).map((p) => p.account), [c.id]);
    } finally {
      stop();
    }
  });

  test('a paid room (the test mode\'s coins): the fees taken, the seats by its roster, the pot to the side the room says has won', async () => {
    const [a, b] = await accounts(2, 'PAID');
    const before = await coinsOf([a, b]);
    const tid = await paid([a, b], 10);
    assert.deepEqual(await coinsOf([a, b]), before.map((n) => n - 10));
    const sa = await a.seat({ tid });
    const sb = await b.seat({ tid });
    assert.match(sa.room ?? '', new RegExp(`^t-${tid}-[0-9a-f]{16}$`), JSON.stringify(sa));
    assert.deepEqual([sb.room, sa.team, sb.team], [sa.room, 0, 1]);
    assert.deepEqual(await host.db('SELECT host, verdict FROM match_paid WHERE tid = ?', tid), [{ host: 'cf', verdict: null }]);
    const players = [sa, sb].map(onLine);
    const stop = playing(players);
    try {
      await playOut(sa.room, 0, players);
      assert.deepEqual(players.map(resultOf), [[1, RESULT_REASON.ROUNDS], [1, RESULT_REASON.ROUNDS]]);
      await reported(sa.room);
      assert.deepEqual(await coinsOf([a, b]), [before[0] - 10, before[1] + 10]);
      const now = await a.ask({ tid });
      assert.deepEqual([now.status, now.err], [409, 'state'], 'no seat once it is decided');
    } finally {
      stop();
    }
  });

  test('a paid room to which one never comes: a minute later it is over without a winner, and every fee is back', async () => {
    const [a, b] = await accounts(2, 'ALONE');
    const before = await coinsOf([a, b]);
    const tid = await paid([a, b], 10);
    const sa = await a.seat({ tid });
    const alone = onLine(sa);
    const stop = playing([alone]);
    try {
      await until('its result', () => resultOf(alone) || alone.over, LONG);
      assert.equal(resultOf(alone)?.[1] ?? RESULT_REASON.VOID, RESULT_REASON.VOID);
      assert.equal((await reported(sa.room)).reason, RESULT_REASON.VOID);
      assert.deepEqual(await coinsOf([a, b]), before);
    } finally {
      stop();
    }
  });

  test('quick 4 v 4 of two groups: one never comes, one loses his line, one was away from his app, one starts it anew; all play on until a side has gone', async () => {
    const all = await accounts(8, 'SQUAD');
    const groups = [all.slice(0, 4), all.slice(4)];
    const seats = (await Promise.all(groups.map((g) => Promise.all(g.map((p) => p.seat({ mode: MODE.SQUAD, group: g.map((x) => x.id) })))))).flat();
    const { room } = seats[0];
    assert.ok(seats.every((s) => s.room === room && s.mode === MODE.SQUAD), JSON.stringify(seats));
    for (const g of [seats.slice(0, 4), seats.slice(4)]) assert.ok(g.every((s) => s.team === g[0].team), 'a group is one side');
    assert.deepEqual(seats.map((s) => s.slot).sort(), [0, 1, 2, 3, 4, 5, 6, 7]);
    const side = seats[0].team;
    const players = seats.map(onLine);
    const here = players.slice(0, 7);                  // (the eighth never comes)
    let stop = playing(here);
    try {
      await until('seven of them in the room', () => here.every((p) => p.plays), LONG);
      const { tick } = await host.look(room);
      const waited = ((await began(room, PHASE.PREP)).tick - tick) / 60;
      assert.ok(waited < 30, `by its own clock the room waited ${waited} s for him: half a minute at most`);
      await began(room);
      const [loses, sleeps, anew] = here;
      loses.lose();
      sleeps.asleep = true;
      // (the app was closed: it asks for its seat again and gets the same one, with a new ticket)
      const back = await all[2].ask({ mode: MODE.SQUAD, group: groups[0].map((x) => x.id) });
      assert.deepEqual([back.room, back.slot, back.team], [room, anew.slot, side], JSON.stringify(back));
      assert.notEqual(back.ticket, seats[2].ticket);
      const second = onLine(back);
      stop();
      here[2] = second;
      stop = playing(here);
      const words = (what) => () => [what, ...here.map((p) => p.said())].join('; ');
      await until(words('he is back whose app was closed'), () => second.plays, LONG);
      await until(words('and he whose line was lost'), () => loses.lines.length > 1 && loses.plays, LONG);
      await until(words('the one away from his app has no line any more'), () => sleeps.phone.code !== null, LONG);
      sleeps.asleep = false;
      await until(words('he is back too'), () => sleeps.lines.length > 1 && sleeps.plays, LONG);
      const r = await host.look(room);
      assert.deepEqual([r.round, r.finished], [1, false], 'the round goes on all the while');
      for (const p of here.slice(4)) p.leave();
      await until('the side that stays has won', () => here.slice(0, 4).every(resultOf), LONG);
      assert.deepEqual(here.slice(0, 4).map(resultOf), Array(4).fill([side, RESULT_REASON.LEFT]));
      const row = (await reported(room)).row;
      const of = (p) => row.players.find((x) => x.account === p.id);
      assert.deepEqual(all.map((p) => [of(p).joined, of(p).left]), [...Array(4).fill([true, false]), ...Array(3).fill([true, true]), [false, true]]);
    } finally {
      stop();
    }
  });

  test('no room left on this host, or one of its settings missing: the app hears it in the words it knows, and no coin is taken', async () => {
    const own = await startMatch({ api: true, cfg: { match_cf_rooms: 0 } });
    try {
      const both = await Account.many(own, 2, 'FULL');
      const said = async (r) => [(await r).status, (await r).err];
      assert.deepEqual(await said(both[0].ask({ mode: MODE.SOLO })), [503, 'full']);
      assert.deepEqual(await said(both[0].ask({ code: 'new', rules: ONE_ROUND })), [503, 'full']);
      const tid = await challengeOf(both, 10);
      const had = await coinsOf(both);                 // (who joins pays as he joins, who made it at START)
      assert.deepEqual(await said(startOf(both, tid)), [503, 'match_off']);
      assert.deepEqual(await coinsOf(both), had, 'the room waits for its next START');
      await own.set({ match_cf_rooms: 1 });
      await until('START goes once there is room', async () => (await startOf(both, tid)).status === 200, LONG, 1000);
      assert.deepEqual(await coinsOf(both), [had[0] - 10, had[1]]);
      await own.set({ room_pass: false });
      assert.deepEqual(await said(both[0].ask({ mode: MODE.SOLO })), [503, 'match_off']);
    } finally {
      await own.stop();
    }
  });
});
