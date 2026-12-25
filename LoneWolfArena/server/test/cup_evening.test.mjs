// THE WHOLE EVENING OF THREE CUPS, by script (design/CUPS.txt): wa-api as it is with the matchmaker of the Cloudflare host, and
// every match in a room of the match server (../match/src/core/room.js) with two phones on it, all on one clock; the server's
// own cron is all that moves the cups. Twelve play the evening cup and eight the knock-out, both with an entry; the third cup
// is called off by the owner. One player leaves before the start and one does not check in (the waiting list takes both
// places), one comes too late to his match, one leaves in the middle of a match and one plays no more after his first; one
// room is made again from its last save in the middle of a match, and one is gone for good, so that its match is played again.
// At the end every coin is where the rules say. EVENING=say prints what was played.
import { after, before, test } from 'node:test';
import assert from 'node:assert/strict';
import { CUP, loadCup, tableOf } from '../src/cups.js';
import { houseOf } from '../src/prize.js';
import { C, PHASE } from '../match/src/core/codec.js';
import { CAUSE, ZONE, takeDamage } from '../match/src/core/combat.js';
import { MatchRoom } from '../match/src/core/room.js';
import { readTicket } from '../match/src/host/ticket.js';
import { FakeHost, Phone, play, restart } from '../match/test/room_harness.mjs';
import { TICKET_KEY, byId, cupWorld } from './cup_kit.mjs';
import { MIN, SEC, T0, bought, clock, give, makeKeys, players, q, q1, sweep, wallet } from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(40);
});
after(() => clock.restore());

const START = Date.UTC(2026, 11, 27, 14, 30);          // 8:00 PM in India
const say = (...a) => process.env.EVENING === 'say' && console.log(...a);
let seed = 1;

/** The side falls, by the room's own damage. */
function fall(m, team) {
  const by = m.fighters.find((f) => f && f.team !== team);
  for (const f of m.fighters) if (f && f.team === team && f.alive) takeDamage(m, f, 9999, ZONE.BODY, by, CAUSE.GUN);
}

/**
 * One match in a real room: both phones hello with their tickets and send their inputs until the room has its result; in each
 * round one falls, a second after it began: the seat `win` in the second one, else the other. o: {leaves: a seat that goes in
 * the second round, again: the room is made again from its last save in the third}. -> {row: the room's own row for wa-api,
 * took: ms}
 */
async function match(w, seats, win, o = {}) {
  const real = performance.now();
  const config = w.made.find((c) => c.id === seats[0].room);
  const tickets = {};
  for (const s of seats) tickets[s.ticket] = await readTicket(TICKET_KEY, s.ticket);
  let host = new FakeHost({ seed: ++seed, tickets });     // (its own clock: T_START)
  let room = new MatchRoom(host, config);
  room.start();
  const begun = host.t;
  const enter = () => seats.map((s) => {
    const p = new Phone(room);
    p.answers = true;
    p.hello(s.ticket);
    return p;
  });
  let phones = enter();
  let fell = 0, again = o.again === true;
  while (host.results.length === 0) {
    assert.ok(host.t - begun < 20 * MIN, 'a match comes to its end');
    play(host, room, phones, 60);
    const m = room.match;
    if (m.phase !== PHASE.FIGHT || m.round === fell) continue;
    if (m.round === 2 && o.leaves >= 0) phones[o.leaves].send({ type: C.LEAVE });
    if (m.round === 3 && again && host.saved) {
      again = false;
      ({ host, room } = restart(host));
      phones = enter();
      continue;
    }
    fell = m.round;
    fall(m, m.round === 2 ? win : 1 - win);
  }
  say(`  ${seats[0].room.slice(0, 8)}: ${host.results[0].players.map((p) => p.deaths).reverse().join(':')} in ${((host.t - begun) / 1000).toFixed(0)} s, worked out in ${(performance.now() - real).toFixed(0)} ms`);
  return { row: host.results[0], took: Math.ceil(host.t - begun) };
}

test('an evening of three cups: every match played in a real room, and the books agree to the coin', async (t) => {
  clock.set(START - 60 * MIN);
  t.after(() => clock.set(T0));
  const w = cupWorld();
  const env = w.env;
  const evening = w.make({ name: 'EVENING CUP', kind: 'league', start: START, entry: 10, least: 4, most: 12 });
  const night = w.make({ name: 'NIGHT CUP', kind: 'knockout', start: START, entry: 20, least: 4, most: 8 });
  const late = w.make({ name: 'LATE CUP', kind: 'knockout', start: START + 60 * MIN, entry: 50, least: 4, most: 16 });
  const all = await players(env, 27);
  const by = byId(all);
  for (const [i, p] of all.entries()) {
    bought(env, p, 60);
    if (i % 3 === 0) give(env, p, 0, 15);            // (a third of them has diamonds too)
  }
  const [league, tree, third] = [all.slice(0, 13), all.slice(13, 22), all.slice(22, 27)];
  const had = new Map(all.map((p) => [p.id, wallet(env, p)]));
  const rows = q1(env, 'SELECT MAX(n) AS n FROM ledger').n;
  const name = (id) => by.get(id).name;

  // ---- the sign-up: thirteen for twelve places, nine for eight, five for the cup that will not be
  await w.join(evening, ...league);
  await w.join(night, ...tree);
  await w.join(late, ...third);
  assert.deepEqual([w.of(evening, league[12]).st, w.of(night, tree[8]).st], ['wait', 'wait']);
  clock.add(20 * MIN);
  assert.equal((await w.do(league[1], evening, 'leave')).status, 200);
  assert.deepEqual(wallet(env, league[1]), had.get(league[1].id), 'his entry came back into the purses it came from');

  // ---- the check-in: one of the eight does not
  clock.set(START - 14 * MIN);
  await w.check(evening, ...league.filter((_, i) => i !== 1));
  await w.check(night, ...tree.filter((_, i) => i !== 3));
  const cron = async () => {
    clock.add(MIN);
    await sweep(env);
  };
  while (Date.now() < START) await cron();
  assert.deepEqual([w.of(evening, league[12]).st, w.of(night, tree[8]).st, w.of(night, tree[3]).st], ['in', 'in', 'left']);
  assert.deepEqual(wallet(env, tree[3]), had.get(tree[3].id));
  assert.deepEqual([w.cup(evening).state, w.cup(night).state, w.cup(late).state], ['run', 'run', 'open']);

  // ---- both cups run side by side
  const done = [];                                   // what was played, for the paper
  const seen = { late: 0, left: 0, again: 0, gone: 0 };
  const stays = (p) => p === league[6] && w.games(evening).some((g) => g.state === 'done' && (g.a === p.id || g.b === p.id));   // (he plays no more)
  const strength = new Map(all.map((p, i) => [p.id, (i * 7) % 27]));      // (who fights better in this evening)

  /** All matches that are called now, of both cups, side by side: the doors, the rooms, the reports as they come in. */
  const playOut = async () => {
    const called = [evening, night].flatMap((cid) => w.games(cid).filter((g) => g.state === 'call'));
    const rooms = [], waits = [];
    for (const g of called) {
      const { cid } = g;
      const [a, b] = [by.get(g.a), by.get(g.b)];
      if (cid === night && seen.late === 0) {        // one does not come; the other one's phone goes on asking
        seen.late = 1;
        waits.push({ g, a });
        continue;
      }
      assert.equal((await w.door(a, g.gid)).wait, true);
      clock.add(2 * SEC);
      const sb = await w.door(b, g.gid);
      const sa = await w.door(a, g.gid);
      assert.equal(sa.room, sb.room, JSON.stringify([sa, sb]));
      if (cid === night && g.round === 2 && seen.gone === 0) {
        seen.gone = 1;                               // the machine of this room is gone: nobody ever reports it
        continue;
      }
      const o = {};
      if (cid === evening && seen.left === 0) { seen.left = 1; o.leaves = 1; }
      else if (cid === evening && seen.again === 0) { seen.again = 1; o.again = true; }
      rooms.push({ g, ...(await match(w, [sa, sb], strength.get(g.a) >= strength.get(g.b) ? 0 : 1, o)) });
    }
    const from = Date.now();
    for (const r of rooms.sort((x, y) => x.took - y.took)) {
      clock.set(Math.max(Date.now(), from + r.took));
      const said = await w.hostSays(r.row);
      assert.deepEqual([said.status, said.applied], [200, true], JSON.stringify(said));
      assert.equal((await w.hostSays(r.row)).applied, false, 'the same report once more moves nothing');
      const { ra, rb } = q1(env, 'SELECT ra, rb FROM cup_games WHERE gid = ?', r.g.gid);
      assert.deepEqual([ra, rb], r.row.scores, 'the rounds are the room\'s own');
      done.push(r);
    }
    for (const { g, a } of waits) {
      let r;
      do {
        clock.add(2 * SEC);
        r = await w.door(a, g.gid);
      } while (r.wait);
      assert.deepEqual([r.status, r.err, Date.now() - g.at < CUP.LATE_MS + 3 * SEC], [409, 'state', true], JSON.stringify(r));
      assert.deepEqual([q1(env, 'SELECT win, why FROM cup_games WHERE gid = ?', g.gid)].map((x) => [x.win, x.why]), [[0, 'late']], 'three minutes: the one who came has won');
    }
  };

  for (let minute = 0; minute < 180 && !(w.cup(evening).state === 'paid' && w.cup(night).state === 'paid'); minute++) {
    if (minute === 30) assert.equal(await w.owner(late, 'off'), true, 'the owner calls the third cup off');
    for (const p of league) {
      if (w.cup(evening).state !== 'run' || w.of(evening, p).st !== 'in' || stays(p)) continue;
      const r = await w.do(p, evening, 'ready');
      assert.equal(r.status, 200, JSON.stringify(r));
    }
    await playOut();
    await cron();
    for (const cid of [evening, night]) if (w.cup(cid).state === 'done') await w.pay(cid);     // (a person looks at it and says yes)
  }

  // ---- how it ended
  assert.deepEqual([w.cup(evening).state, w.cup(night).state, w.cup(late).state, w.cup(late).why], ['paid', 'paid', 'off', 'admin']);
  assert.deepEqual(seen, { late: 1, left: 1, again: 1, gone: 1 });
  assert.equal(w.games(night).filter((g) => g.state === 'void').length, 1, 'the match of the room that was gone was played again');
  assert.equal(done.filter((d) => d.row.players.some((p) => p.left)).length, 1);
  const pairs = w.games(evening).map((g) => [g.a, g.b].sort().join());
  assert.equal(new Set(pairs).size, pairs.length, 'nobody met the same player twice');
  for (const p of w.players(evening)) assert.ok(w.games(evening).filter((g) => g.a === p.pid || g.b === p.pid).length <= CUP.GAMES);

  // ---- every coin
  let kept = 0;
  for (const [cid, entry, n] of [[evening, 10, 12], [night, 20, 8]]) {
    const house = houseOf(n * entry);
    const book = w.book(cid);
    const won = w.players(cid).filter((p) => p.prize > 0).map((p) => p.prize).sort((x, y) => y - x);
    assert.equal(won.reduce((s, x) => s + x, 0) + house, n * entry, 'what came in went out again, or to the game');
    kept += house;
    say(`\n${w.cup(cid).name}: ${n} entries of ${entry} = ${n * entry}, the game keeps ${house}, prizes ${won.join(', ')}   (book ${JSON.stringify(book)})`);
  }
  let sum = 0;
  for (const p of all) {
    const [a, b] = [had.get(p.id), wallet(env, p)];
    const mine = q(env, "SELECT COALESCE(SUM(d), 0) AS d FROM ledger WHERE pid = ? AND n > ?", p.id, rows)[0].d;
    assert.equal(b.coins, a.coins + mine, `${p.name}: his balance is his ledger's`);
    sum += b.coins - a.coins;
    if (third.includes(p)) assert.deepEqual(b, a, 'called off: everything is back in the purse it came from');
  }
  assert.equal(sum, -kept, 'the players together have exactly what the game kept less');
  w.sound();

  if (process.env.EVENING === 'say') {
    const s = await loadCup(env, evening, Date.now());
    say('\nEVENING CUP, the table');
    for (const r of tableOf(s.players, s.games)) say(`  ${String(r.place).padStart(2)}  ${name(r.pid).padEnd(4)} points ${(r.pts / 10).toFixed(1).padStart(4)}  prize ${w.of(evening, by.get(r.pid)).prize}`);
    say('\nNIGHT CUP, the matches');
    for (const g of w.games(night)) say(`  round ${g.round}  ${name(g.a)} - ${name(g.b)}  ${g.state} ${g.why}  ${g.ra}:${g.rb}  ${g.win === 0 ? name(g.a) : g.win === 1 ? name(g.b) : ''}`);
    for (const p of w.players(night)) say(`  ${name(p.pid).padEnd(4)} ${p.st} ${p.why} place ${p.place} prize ${p.prize}`);
    say(`\nrooms played: ${done.length}, together ${(done.reduce((x, d) => x + d.took, 0) / MIN).toFixed(1)} minutes of match; the game kept ${kept} coins`);
    say(`ledger rows: ${q1(env, 'SELECT COUNT(*) AS n FROM ledger').n}, book rows: ${q1(env, 'SELECT COUNT(*) AS n FROM cup_book').n}`);
  }
});
