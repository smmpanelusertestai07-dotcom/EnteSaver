// WHO SAYS THE GUN OF A QUICK 1 V 1 (the host's setting DUEL_GUN, design/MATCH_SERVER.txt MATCHMAKING and
// ROOM LIFECYCLE 3): pick, one player picks it for both, as ever; deal, the server deals it: every gun of
// the pick once, shuffled as the match begins, a new one every 2 rounds, the prep 10 s in round 1 and 5 s
// from then on. Here: 1,000 dealt matches; what the phone of today shows while its gun is dealt, through
// the real protocol; a line that breaks and a host that starts again in the middle of the wait; that the
// setting reaches the rooms of every host, is told in the start line and on the machine's page, and that a word
// nobody knows stops the start; and that nothing else changes in either setting.
import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { test as plain } from 'node:test';
import { fileURLToPath } from 'node:url';
import { MatchRoom } from '../src/core/room.js';
import { Match, GUN_MODE, RESULT_REASON, STATUS, ticksOf } from '../src/core/rules.js';
import * as C from '../src/core/combat.js';
import { MM, Matchmaker, askOf } from '../src/core/matchmaker.js';
import { C as CT, ERR, MODE, NONE, PHASE, PROTO, S } from '../src/core/codec.js';
import { ARENA, NUMBERS_V, ROUND, WEAPONS } from '../src/core/gen/weapons.js';
import { makeMatchmakerObject } from '../src/cf/mm_do.js';
import { configOf, startNodeHost } from '../src/node/server.js';
import { Base, FakeCtx } from './cf_fakes.mjs';
import { machine, test } from './machine_kit.mjs';
import { SERVER_KEY, TICKET_KEY, acc, ask, askOf as askFor, join as joinHost, paidId, paidOf, startHost, until } from './node_kit.mjs';
import { FakeHost, Phone, brawler, claims, join, play, restart } from './room_harness.mjs';

const SOLO = { mode: MODE.SOLO, map: 1, teams: 2, maxPlayers: 2, players: [{ slot: 0, team: 0 }, { slot: 1, team: 1 }], rules: null };
const ALL = Array.from({ length: C.PICKABLE_COUNT }, (_, g) => g);
const WAIT = (round) => ticksOf(round === 1 ? 10 : 5);

/** The match goes on to the end of its phase: nobody moves, the one with more HP takes a round. */
const next = (m) => m.step(m.phaseEnd, () => null);

/** Both sides hold gun with a full magazine and all of its reserve, drawn. */
function armed(m, gun, why) {
  const { mag, reserve } = WEAPONS[gun];
  for (const f of m.fighters) {
    const w = f.weapon();
    assert.deepEqual([f.gunId, w.id, w.ammo, w.reserve, f.awaitingPick], [gun, gun, mag, reserve, false], `${why}: slot ${f.slot}`);
  }
}

plain('1,000 dealt matches: in every round both sides the same full gun, a new one every 2 rounds, none twice; a restart in the middle of a wait changes nothing', () => {
  const first = new Array(C.PICKABLE_COUNT).fill(0), lengths = new Set();
  for (let seed = 1; seed <= 1000; seed++) {
    let m = new Match({ ...SOLO, deal: true, seed });
    const rng = new C.Rng(seed), again = 1 + rng.int(5), had = [];
    m.begin(100);
    first[m.gun]++;
    for (;;) {
      const at = `match ${seed}, round ${m.round}`;
      assert.equal(m.phase, PHASE.PREP, at);
      assert.equal(m.phaseEnd - m.phaseStart, WAIT(m.round), `${at}: the wait`);
      if (m.round === again) {
        // the host starts again half way through: the room is made from its save, with another seed
        m.step(m.tick + 100, () => null);
        const saved = JSON.parse(JSON.stringify(m.roundSave)), was = m;
        m = new Match({ ...SOLO, deal: true, seed: seed + 5000 });
        m.resume(saved, was.tick);
        assert.deepEqual([m.round, m.gun, m.scores], [was.round, was.gun, was.scores], `${at}: begun again`);
        assert.equal(m.phaseEnd - m.phaseStart, WAIT(m.round), `${at}: the whole wait again`);
      }
      assert.equal(m.picker, NONE, `${at}: nobody picks`);
      assert.equal(m.pick(0, 0), 3, `${at}: and nobody may (NOT_NOW)`);
      if (m.round % ROUND.PICK_ROUNDS === 1) {
        assert.ok(ALL.includes(m.gun) && !had.includes(m.gun), `${at}: a gun not had yet`);
        had.push(m.gun);
      }
      assert.equal(m.gun, had.at(-1), `${at}: the gun of its pair of rounds`);
      armed(m, m.gun, at);
      next(m);
      assert.equal(m.phase, PHASE.FIGHT, at);
      armed(m, had.at(-1), `${at}, the fight`);
      // every way a match can go: won in 5 rounds, or to the last one, with draws in between
      const w = seed % 3 === 0 ? 0 : seed % 3 === 1 ? m.round % 2 : rng.int(3);
      if (w < 2) m.fighters[1 - w].hp = 50;
      next(m);
      if (m.phase === PHASE.END) break;
      assert.equal(m.phase, PHASE.BREAK, at);
      next(m);
    }
    lengths.add(m.round);
    assert.equal(had.length, Math.ceil(m.round / ROUND.PICK_ROUNDS), `match ${seed}: as many guns as pairs of rounds`);
  }
  assert.deepEqual([...lengths].sort(), [5, 6, 7, 8, 9], 'matches of every length');
  assert.ok(first.every((n) => n > 40), `every gun begins a match about as often: ${first}`);
});

plain('the list of a dealt match is every gun of the pick once, in another order each time', () => {
  const orders = new Set();
  for (let seed = 1; seed <= 200; seed++) {
    const m = new Match({ ...SOLO, deal: true, seed });
    m.begin(0);
    assert.deepEqual([...m.dealt].sort((a, b) => a - b), ALL);
    orders.add(m.dealt.join());
  }
  assert.equal(orders.size, 200);
});

// ---------------------------------------------------------------- what a phone sees

/**
 * What the phone of today shows in a prep (the app's OnlineArenaView.StartPrep), from the room's WELCOME and ROUND:
 * the line with the gun's name, or the pick (its own panel, or the wait for the other one's).
 */
function shown(welcome, round) {
  const gun = round.gun === NONE ? welcome.gun : round.gun;
  if (welcome.gunMode !== GUN_MODE.pick) return `WEAPON: ${WEAPONS[gun].id}`;
  if (round.picker !== NONE) return round.picker === welcome.you ? 'the pick panel' : 'the other one picks';
  return round.gun === NONE ? '' : `WEAPON: ${WEAPONS[round.gun].id}`;
}

/** The config the matchmaker gives a room for two quick players, under a DUEL_GUN (undefined: the host says nothing). */
function quickConfig(duelGun) {
  const made = [];
  const mm = new Matchmaker({ now: () => 0, roomId: () => 'room-1', code: () => '123456', make: (c) => made.push(c), duelGun });
  for (const i of [0, 1]) mm.ask(askOf({ account: acc(i), q: `q${i}`, mode: MODE.SOLO, proto: PROTO, numbers: NUMBERS_V }));
  assert.equal(made.length, 1);
  return made[0];
}

/** Such a room on a host of its own, its two phones in it and ready. */
function quickRoom(duelGun, seed = 7) {
  const tickets = Object.fromEntries([0, 1].map((s) => [`t${s}`, claims(s, { account: acc(s) })]));
  const host = new FakeHost({ seed, tickets });
  const room = new MatchRoom(host, quickConfig(duelGun));
  room.start();
  const phones = join(room, 2);
  for (const p of phones) p.send({ type: CT.READY, ready: 1 });
  return { host, room, phones };
}

const isUp = (m) => m.fighters.every((f) => f.status === STATUS.UP);
/** Each phone's rounds as they came in: 'round phase' -> its messages. */
const roundsOf = (p, phase) => p.all(S.ROUND).filter((r) => r.phase === phase);

plain('the phone of today plays a dealt match to its end: never a pick to make, never one to wait for, the gun\'s name from the first moment of each wait', () => {
  const { host, room, phones } = quickRoom('deal');
  const m = room.match, brawl = brawler(room, new C.Rng(3));
  // they fight a moment in every round, then it is decided: a side each, so that the match goes the whole way
  while (!m.result) {
    if (m.phase === PHASE.FIGHT) {
      play(host, room, phones, 60, brawl);
      if (isUp(m) && m.phase === PHASE.FIGHT) C.takeDamage(m, m.fighters[m.round % 2], 9999, C.ZONE.BODY, m.fighters[1 - (m.round % 2)], C.CAUSE.GUN);
    }
    const { phase } = m;
    while (m.phase === phase) play(host, room, phones, 10, brawl);
  }
  assert.ok(m.round >= 7, `a long match: ${m.round} rounds`);
  const guns = [];
  for (const p of phones) {
    const { welcome } = p;
    assert.deepEqual([welcome.proto, welcome.gunMode], [PROTO, GUN_MODE.random], 'the way a custom room\'s RANDOM has always been told');
    assert.deepEqual(p.all(S.ERROR), []);
    assert.equal(p.all(S.RESULT).length, 1);
    const seen = [];
    for (const r of roundsOf(p, PHASE.PREP)) {
      assert.ok(ALL.includes(r.gun), `round ${r.round}: its gun is there with the wait's first word`);
      assert.deepEqual([r.picker, r.pickMask], [NONE, 0], `round ${r.round}: nobody picks`);
      assert.equal(r.phaseEnd - r.phaseStart, WAIT(r.round));
      assert.equal(shown(welcome, r), `WEAPON: ${WEAPONS[r.gun].id}`);
      seen[r.round] = r.gun;
    }
    assert.equal(seen.length - 1, m.round, 'every round\'s wait was told');
    for (let r = 1; r < seen.length; r++) assert.equal(seen[r], seen[r - ((r - 1) % 2)], `round ${r}`);
    guns.push(seen.filter((_, r) => r % 2 === 1));
  }
  assert.deepEqual(guns[0], guns[1], 'both phones the same guns');
  assert.equal(new Set(guns[0]).size, guns[0].length, 'none twice');
  assert.equal(host.results.length, 1);
});

plain('a phone of today that picks all the same is told NOT_NOW, which shuts a panel, and the gun stays', () => {
  const { host, room, phones } = quickRoom('deal');
  play(host, room, phones, 60);
  const { gun } = room.match;
  phones[0].send({ type: CT.PICK, gun: (gun + 1) % C.PICKABLE_COUNT });
  play(host, room, phones, 5);
  assert.deepEqual(phones[0].all(S.ERROR).map((e) => [e.code, e.about]), [[ERR.NOT_NOW, CT.PICK]]);
  assert.equal(room.match.gun, gun);
  armed(room.match, gun, 'after it');
});

plain('a line that breaks in the middle of a wait: back with its ticket it finds the same gun, the same clock and a full magazine', () => {
  const { host, room, phones } = quickRoom('deal');
  play(host, room, phones, 200);
  const was = phones[1].last(S.ROUND);
  assert.equal(was.phase, PHASE.PREP);
  room.closed(phones[1]);
  play(host, room, [phones[0]], 120);
  const back = new Phone(room);
  back.hello('t1');
  play(host, room, [phones[0], back], 5);
  const now = back.last(S.ROUND);
  assert.deepEqual([now.phase, now.round, now.gun, now.picker, now.phaseStart, now.phaseEnd], [PHASE.PREP, 1, was.gun, NONE, was.phaseStart, was.phaseEnd]);
  assert.equal(shown(back.welcome, now), shown(phones[0].welcome, was));
  armed(room.match, was.gun, 'back');
  play(host, room, [phones[0], back], WAIT(1));
  assert.equal(room.match.phase, PHASE.FIGHT);
  assert.ok(isUp(room.match));
  armed(room.match, was.gun, 'the fight');
});

plain('a host that starts again in the middle of a wait: both phones come back to the same gun, and the guns after it are the ones that were to come', () => {
  const { host, room, phones } = quickRoom('deal', 11);
  play(host, room, phones, 150);
  const { gun, dealt } = room.match;
  room.saveNow();
  const { host: h2, room: r2 } = restart(host);
  const back = join(r2, 2);
  play(h2, r2, back, 5);
  for (const p of back) assert.deepEqual([p.last(S.ROUND).phase, p.last(S.ROUND).gun, p.last(S.ROUND).picker], [PHASE.PREP, gun, NONE]);
  assert.deepEqual(r2.match.dealt, dealt);
  armed(r2.match, gun, 'after the restart');
  for (let r = 1; r < 5; r++) {
    while (r2.match.phase !== PHASE.FIGHT) play(h2, r2, back, 30);
    assert.equal(r2.match.gun, dealt[(r - 1) >> 1], `round ${r}`);
    C.takeDamage(r2.match, r2.match.fighters[r % 2], 9999, C.ZONE.BODY, r2.match.fighters[1 - (r % 2)], C.CAUSE.GUN);
    while (r2.match.phase !== PHASE.PREP) play(h2, r2, back, 30);
  }
  assert.equal(r2.match.gun, dealt[2], 'round 5');
  // a save that has lost its guns is one that cannot be read: the match is called off, nobody plays on with others
  const lost = structuredClone(host.saved), errors = [];
  delete lost.round.dealt;
  host.error = (e) => errors.push(e.message);
  const { host: h3, room: r3 } = restart(host, { saved: lost });
  assert.deepEqual([errors, r3.match.phase, h3.results.map((r) => r.reason)], [['not a dealt round start'], PHASE.VOID, [RESULT_REASON.VOID]]);
});

// ---------------------------------------------------------------- the setting, on every host

/** Asks of every kind of match on one matchmaker: what its rooms are made of (JSON), by kind. */
function everyRoom(duelGun) {
  const out = {};
  let n = 0, t = 0, made = [];
  const mm = new Matchmaker({ now: () => t, roomId: (p) => `${p}${++n}`, code: () => String(100000 + ++n), make: (c) => made.push(c), duelGun });
  const say = (i, extra) => mm.ask(askOf({ account: acc(i), name: `p${i}`, q: `q${i}`, mode: MODE.SOLO, proto: PROTO, numbers: NUMBERS_V, ...extra }));
  const kind = (name, run) => {
    made = [];
    run();
    assert.equal(made.length, 1, name);
    [out[name]] = made;
  };
  const RANDOM = { gun: 'random', rounds: 3 };
  const custom = (first, rules) => {
    const { code } = say(first, { code: 'new', rules });
    say(first + 1, { code, team: 1 });
    say(first, { code, start: true });
  };
  kind('quick 1 v 1', () => [1, 2].forEach((i) => say(i)));
  kind('quick 1 v 1, low trust', () => [3, 4].forEach((i) => say(i, { low: true })));
  kind('DUO', () => [11, 12, 13, 14].forEach((i) => say(i, { mode: MODE.DUO })));
  kind('SQUAD', () => ALL.slice(0, 8).forEach((i) => say(20 + i, { mode: MODE.SQUAD })));
  kind('BR', () => {
    say(31, { mode: MODE.BR });
    t += MM.STALE_MS - 1;
    say(32, { mode: MODE.BR });
    for (let k = 0; k * (MM.STALE_MS - 1) <= MM.BR_WAIT_MS; k++) {
      t += MM.STALE_MS - 1;
      say(31, { mode: MODE.BR });
      say(32, { mode: MODE.BR });
    }
  });
  kind('custom 1 v 1', () => custom(41, null));
  kind('custom 1 v 1, RANDOM', () => custom(43, RANDOM));
  kind('paid 1 v 1', () => say(51, { paid: paidOf(paidId(1), 51) }));
  kind('paid 1 v 1, RANDOM', () => say(53, { paid: { ...paidOf(paidId(2), 53), rules: RANDOM } }));
  return out;
}

plain('DUEL_GUN=pick, or none: every room is made of the same words as ever; deal adds one word to a quick 1 v 1\'s, and to no other room\'s', () => {
  const none = everyRoom(undefined), pick = everyRoom('pick'), deal = everyRoom('deal');
  assert.equal(JSON.stringify(pick), JSON.stringify(none));
  assert.equal(JSON.stringify(pick['quick 1 v 1']), JSON.stringify({
    id: 'q-1', mode: MODE.SOLO, map: 1, teams: 2, maxPlayers: 2, numbers: NUMBERS_V,
    players: [{ slot: 0, team: 0, account: acc(1) }, { slot: 1, team: 1, account: acc(2) }], rules: null,
  }));
  const quick = ['quick 1 v 1', 'quick 1 v 1, low trust'];
  for (const [name, config] of Object.entries(deal)) {
    assert.equal(JSON.stringify(config), JSON.stringify(quick.includes(name) ? { ...pick[name], deal: true } : pick[name]), name);
  }
});

plain('a picked match goes as ever: its picker, 15 s before a new gun, 5 s before the second round, and nothing of a deal in its save', () => {
  const { host, room, phones } = quickRoom('pick');
  play(host, room, phones, 30);
  const r = phones[0].last(S.ROUND);
  assert.deepEqual([phones[0].welcome.gunMode, r.gun, r.picker, r.phaseEnd - r.phaseStart], [GUN_MODE.pick, NONE, 0, ticksOf(ARENA.PREP_TIME)]);
  assert.deepEqual(phones.map((p) => shown(p.welcome, r)), ['the pick panel', 'the other one picks']);
  room.saveNow();
  assert.equal('dealt' in host.saved.round, false);
  assert.equal('deal' in host.saved.config, false);
  // a room that has rules of its own keeps them whatever its config says
  const custom = new Match({ ...SOLO, rules: { gun: 'fixed', gun_id: 'sg' }, deal: true });
  custom.begin(0);
  assert.deepEqual([custom.rules.gun, custom.gun, custom.phaseEnd], ['fixed', 3, ticksOf(ARENA.PREP_TIME)]);
});

const settings = { PORT: '0', MATCH_DB: ':memory:', MATCH_API_URL: 'http://127.0.0.1:1', MATCH_TICKET_KEY: TICKET_KEY, MATCH_SERVER_KEY_NODE: SERVER_KEY };

/** Two quick players of a running host: seated, in their room, ready; what both were told of round 1's wait. */
async function firstWait(h, i) {
  assert.equal((await ask(h.url, askFor(i))).body.wait, true);
  const { room } = (await ask(h.url, askFor(i + 1))).body;
  const { phones } = await joinHost(h, room, i);
  for (const p of phones) p.send({ type: CT.READY, ready: 1 });
  const wait = (p) => p.got.find((m) => m.type === S.ROUND && m.phase === PHASE.PREP);
  await until(() => phones.every(wait), 'round 1\'s wait');
  const told = phones.map((p) => ({ mode: p.last(S.WELCOME).gunMode, ...wait(p) }));
  for (const p of phones) p.ws.close();
  return told.map((r) => [r.mode, r.picker, r.gun, (r.phaseEnd - r.phaseStart) / 60]);
}

test('one process: DUEL_GUN reaches its quick rooms and stands in its start line; without it a player picks', async () => {
  for (const [env, says] of [[{}, 'pick'], [{ DUEL_GUN: '' }, 'pick'], [{ DUEL_GUN: 'pick' }, 'pick'], [{ DUEL_GUN: 'deal' }, 'deal']]) {
    const logged = [];
    const host = await startNodeHost(configOf({ ...settings, ...env }), (l) => logged.push(l));
    try {
      assert.match(logged.at(-1), new RegExp(`^wa-match: listening on 127\\.0\\.0\\.1 port \\d+; 0 rooms restored; DUEL_GUN=${says}$`));
    } finally {
      await host.stop();
    }
  }
  const picks = await startHost();
  const deals = await startHost({ duelGun: 'deal' });
  try {
    assert.deepEqual(await firstWait(picks, 1), [[GUN_MODE.pick, 0, NONE, 15], [GUN_MODE.pick, 0, NONE, 15]]);
    const [a, b] = await firstWait(deals, 1);
    assert.deepEqual(a, b);
    assert.deepEqual([a[0], a[1], ALL.includes(a[2]), a[3]], [GUN_MODE.random, NONE, true, 10]);
  } finally {
    await picks.host.stop();
    await deals.host.stop();
  }
});

test('several processes: the parent\'s DUEL_GUN reaches the rooms, stands in its start line and on GET /state', async () => {
  const h = await machine({ procs: 1, env: { DUEL_GUN: 'deal' } });
  assert.match(h.logged.find((l) => l.startsWith('wa-match: machine on ')), /; 1 processes; 0 rooms restored; DUEL_GUN=deal$/);
  assert.equal((await h.state()).duel_gun, 'deal');
  const [a, b] = await firstWait(h, 1);
  assert.deepEqual(a, b);
  assert.deepEqual([a[0], a[1], ALL.includes(a[2]), a[3]], [GUN_MODE.random, NONE, true, 10]);
  const usual = await machine({ procs: 1 });
  assert.equal((await usual.state()).duel_gun, 'pick');
});

plain('the Cloudflare host: its variable DUEL_GUN says the same', async () => {
  for (const [more, deals] of [[{}, false], [{ DUEL_GUN: 'pick' }, false], [{ DUEL_GUN: 'deal' }, true]]) {
    const made = [];
    const env = { ...more, ROOM: { idFromName: (name) => ({ name }), get: () => ({ make: async (c) => made.push(c) > 0 }) } };
    const mm = new (makeMatchmakerObject(Base))(new FakeCtx(), env);
    await mm.ask(askFor(1));
    assert.ok((await mm.ask(askFor(2))).room);
    assert.equal(made.length, 1);
    assert.deepEqual([made[0].deal, 'deal' in made[0]], deals ? [true, true] : [undefined, false]);
  }
});

plain('a word DUEL_GUN does not know stops the start of every host, and it says which words there are', async () => {
  const says = /DUEL_GUN: pick \(.+\) or deal \(.+\)/;
  for (const word of ['Deal', 'DEAL', ' deal', 'dealt', 'random', 'true', '1', 'pick,deal']) {
    assert.throws(() => configOf({ ...settings, DUEL_GUN: word }), says, word);
    assert.throws(() => new (makeMatchmakerObject(Base))(new FakeCtx(), { DUEL_GUN: word }), says, word);
  }
  // the program itself, both ways it runs
  const main = fileURLToPath(new URL('../src/node/main.js', import.meta.url));
  for (const more of [{}, { MATCH_PROCS: '1' }]) {
    const p = spawn(process.execPath, ['--disable-warning=ExperimentalWarning', main], { env: { ...settings, ...more, DUEL_GUN: 'dealt' }, stdio: ['ignore', 'ignore', 'pipe'] });
    let err = '';
    p.stderr.setEncoding('utf8').on('data', (d) => { err += d; });
    const code = await new Promise((r) => { p.on('close', r); });
    assert.notEqual(code, 0);
    assert.match(err, says);
    assert.doesNotMatch(err, /listening on|machine on/);
  }
});
