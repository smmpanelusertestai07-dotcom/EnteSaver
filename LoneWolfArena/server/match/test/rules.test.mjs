// The match (src/core/rules.js): arena.gd's 1 v 1 rounds with the picks and their cooldowns,
// team_arena.gd / team_referee.gd's team rounds with knock, bleed, revive and the wipe, the time-out,
// the zone's damage, leaving, a custom room's rules, the walls and frags, and each fighter's tick
// from its inputs. Ticks are stepped as the room steps them.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import {
  Match, ticksOf, cooldownLeft, legalPick, pickMask, matchOverAfter, sanitizeRules, ruleFlags,
  STATUS, DRAW, DOWN_FLAG, RESULT_REASON, PICK_SEEN_S, MAPS, zoneStartFor,
} from '../src/core/rules.js';
import * as C from '../src/core/combat.js';
import { PHASE, MODE, EV, BTN, NONE } from '../src/core/codec.js';
import { ARENA, FIGHTER, ROUND, TEAM, WEAPON_IDS } from '../src/core/gen/weapons.js';

const gun = (name) => WEAPON_IDS.indexOf(name);

function makeMatch(mode, perTeam, rules = null, seed = 42) {
  const players = [];
  for (let i = 0; i < perTeam * 2; i++) players.push({ slot: i, team: i % 2 });
  return new Match({ mode, map: 1, teams: 2, maxPlayers: perTeam * 2, players, rules, seed });
}

/** Steps n ticks; input(slot, tick) gives the tick's input (or null). */
function run(m, n, input = () => null) {
  const end = m.tick + n;
  for (let t = m.tick + 1; t <= end; t++) m.step(t, (slot) => input(slot, t));
}

function until(m, phase, limit = ticksOf(200), input = () => null) {
  for (let i = 0; i < limit && m.phase !== phase; i++) run(m, 1, input);
  assert.equal(m.phase, phase, `phase ${m.phase} after ${limit} ticks`);
}

const idle = (m, slot) => ({ mx: 0, my: 0, yaw: m.fighters[slot].m.yaw, pitch: 0, buttons: 0, hand: m.fighters[slot].wantHand, stance: m.fighters[slot].wantStance, view: -1 });

function kill(m, victim, by) {
  C.takeDamage(m, m.fighters[victim], 9999, C.ZONE.BODY, by >= 0 ? m.fighters[by] : null, C.CAUSE.GUN);
}

const eventsOf = (m, kind) => m.events.filter((e) => e.kind === kind);

test('picks: a gun picked for a pair of rounds rests for the next four (round_rules.gd)', () => {
  const picks = new Map([[1, 0]]);
  assert.equal(cooldownLeft(0, 1, picks), 0, 'not before its own pick');
  assert.equal(cooldownLeft(0, 3, picks), 4);
  assert.equal(cooldownLeft(0, 5, picks), 2);
  assert.equal(cooldownLeft(0, 7, picks), 0);
  assert.equal(cooldownLeft(1, 3, picks), 0);
  assert.equal(legalPick(0, 3, picks), 1, 'a resting gun gives the first free one');
  assert.equal(legalPick(5, 3, picks), 5);
  assert.equal(legalPick(99, 3, picks), 1);
  assert.equal(pickMask(3, picks), ((1 << C.PICKABLE_COUNT) - 1) & ~1);
  assert.equal(pickMask(1, new Map()), (1 << C.PICKABLE_COUNT) - 1);
});

test('the match is over at the rounds to win or after the last round (2 x goal - 1, at most 9)', () => {
  assert.ok(matchOverAfter(5, [5, 0], 5));
  assert.ok(!matchOverAfter(8, [4, 4], 5));
  assert.ok(matchOverAfter(9, [4, 4], 5), 'drawn rounds count');
  assert.ok(matchOverAfter(7, [3, 3], 4));
  assert.ok(matchOverAfter(1, [0, 0], 1));
  assert.ok(!matchOverAfter(8, [3, 3], 7), 'never past MAX_ROUNDS: 9');
  assert.ok(matchOverAfter(9, [3, 3], 7));
});

test('a 1 v 1: the pick, the prep, the fight, the round to the one standing, first to 5', () => {
  const m = makeMatch(MODE.SOLO, 1);
  assert.equal(m.phase, PHASE.LOBBY);
  m.begin(0);
  assert.equal(m.phase, PHASE.PREP);
  assert.equal(m.round, 1);
  assert.equal(m.phaseEnd, ticksOf(ARENA.PREP_TIME));
  assert.equal(m.picker, 0, 'team 0 picks the first pair');
  assert.ok(m.fighters.every((f) => f.awaitingPick && f.current === C.FISTS));
  assert.equal(m.pick(1, gun('sg')), 3, 'not the picker');
  assert.equal(m.pick(0, 77), 4, 'not a gun');
  assert.equal(m.pick(0, gun('sg')), 0);
  assert.equal(m.pick(0, gun('ar')), 3, 'once');
  assert.equal(m.gun, gun('sg'));
  assert.ok(m.fighters.every((f) => f.gunId === gun('sg') && f.current === C.GUN && !f.awaitingPick));
  assert.ok(m.fighters.every((f) => f.holdFire && !f.frozen), 'the prep: move, no fire');
  assert.ok(m.barriers);
  until(m, PHASE.FIGHT);
  assert.equal(m.tick, ticksOf(PICK_SEEN_S + ARENA.PREP_SHORT), 'picked at once: nobody waits out the pick');
  assert.ok(!m.barriers);
  assert.ok(m.fighters.every((f) => !f.holdFire && !f.frozen));
  assert.equal(m.phaseEnd - m.phaseStart, ticksOf(ROUND.STAGE1_S + ROUND.STAGE2_S));
  run(m, 30);
  kill(m, 1, 0);
  const down = eventsOf(m, EV.DOWN).at(-1);
  assert.deepEqual([down.victim, down.by, down.weapon, down.flags], [1, 0, gun('sg'), DOWN_FLAG.OUT]);
  const decided = m.tick + 1 + ticksOf(ARENA.DEATH_SETTLE_S);
  until(m, PHASE.BREAK);
  assert.equal(m.tick, decided, 'decided DEATH_SETTLE_S after the elimination');
  assert.deepEqual(m.scores, [1, 0]);
  assert.equal(m.lastWinner, 0);
  assert.ok(m.fighters.every((f) => f.frozen));
  until(m, PHASE.PREP);
  assert.equal(m.tick - decided, ticksOf(ROUND.BREAK_S));
  assert.equal(m.round, 2);
  assert.equal(m.phaseEnd - m.phaseStart, ticksOf(ARENA.PREP_SHORT), 'round 2 keeps the gun: the short prep');
  assert.equal(m.picker, NONE);
  assert.ok(m.fighters.every((f) => f.alive && f.hp === 200 && f.gunId === gun('sg')));
  assert.equal(m.fighters[1].m.body.x, 23, 'back at its spot');
  // rounds 3-4: team 1 picks, and the shotgun rests
  for (let r = 2; r <= 5; r++) {
    until(m, PHASE.FIGHT);
    kill(m, 1, 0);
    until(m, r === 5 ? PHASE.END : PHASE.BREAK);
    if (r < 5) {
      until(m, PHASE.PREP);
      if (m.round === 3) {
        assert.equal(m.picker, 1);
        assert.equal(m.pick(1, gun('sg')), 4, 'the shotgun rests');
        assert.equal(m.pick(1, gun('sniper')), 0);
      }
    }
  }
  assert.deepEqual(m.scores, [5, 0]);
  assert.equal(m.result.winner, 0);
  assert.equal(m.result.reason, RESULT_REASON.ROUNDS);
  assert.deepEqual(m.result.players.map((p) => [p.slot, p.kills, p.deaths]), [[0, 5, 0], [1, 0, 5]]);
  assert.equal(m.phaseEnd - m.phaseStart, ticksOf(10), 'the sockets close 10 s after');
});

test('a pick nobody makes: DEFAULT_PICK, or the first gun off cooldown, when the fight starts', () => {
  const m = makeMatch(MODE.SOLO, 1);
  m.begin(0);
  until(m, PHASE.FIGHT);
  assert.equal(m.gun, C.DEFAULT_PICK);
  assert.ok(m.fighters.every((f) => f.gunId === C.DEFAULT_PICK && f.current === C.GUN && !f.awaitingPick));
  for (let r = 1; r <= 2; r++) {
    kill(m, 1, 0);
    until(m, PHASE.PREP);
    if (r === 1) until(m, PHASE.FIGHT);
  }
  assert.equal(m.round, 3);
  assert.equal(m.picker, 1);
  assert.ok(m.fighters.every((f) => f.awaitingPick && f.current === C.FISTS));
  until(m, PHASE.FIGHT);
  assert.equal(m.gun, 1, 'DEFAULT_PICK rests: the first free gun');
  assert.equal(WEAPON_IDS[m.fighters[1].gunId], 'smg');
});

test('both down within DEATH_SETTLE_S: a draw; later, the first one down loses', () => {
  const m = makeMatch(MODE.SOLO, 1);
  m.begin(0);
  until(m, PHASE.FIGHT);
  kill(m, 1, 0);
  run(m, ticksOf(ARENA.DEATH_SETTLE_S) - 2);
  kill(m, 0, 1);                         // a trade inside the window
  until(m, PHASE.BREAK);
  assert.deepEqual(m.scores, [0, 0]);
  assert.equal(m.lastWinner, DRAW);
  until(m, PHASE.FIGHT);
  kill(m, 0, 1);
  until(m, PHASE.BREAK);
  kill(m, 1, 0);                         // too late: the round is over
  assert.deepEqual(m.scores, [0, 1]);
  assert.ok(m.fighters[1].alive, 'nothing hurts once the round is decided');
});

test('who was put out in the air begins the next round on his spawn with all his HP', () => {
  const m = makeMatch(MODE.SOLO, 1);
  m.begin(0);
  until(m, PHASE.FIGHT);
  const f = m.fighters[0], b = f.m.body;
  b.place(b.x, b.y + 6, b.z);
  run(m, 3);
  assert.ok(!b.floor && f.alive, 'he falls');
  kill(m, 0, 1);
  until(m, PHASE.PREP);
  run(m, 30);
  assert.ok(b.floor, 'he stands on his spawn');
  assert.deepEqual(m.fighters.map((o) => o.hp), [m.rules.hp, m.rules.hp]);
  b.place(b.x + 3, b.y + 6, b.z);          // (a fall of the new round counts as ever)
  run(m, ticksOf(2));
  assert.ok(b.floor && f.hp < m.rules.hp, `${f.hp} HP after a fall of 6 m`);
});

test('time up: the higher HP wins; under 0.5 apart, a draw', () => {
  const m = makeMatch(MODE.SOLO, 1, { zone: false });
  m.begin(0);
  until(m, PHASE.FIGHT);
  const fight = m.tick;
  m.fighters[1].hp = 150;
  until(m, PHASE.BREAK);
  assert.equal(m.tick - fight, ticksOf(ROUND.STAGE1_S + ROUND.STAGE2_S), 'the whole fight');
  assert.deepEqual(m.scores, [1, 0]);
  until(m, PHASE.FIGHT);
  m.fighters[0].hp = 199.7;
  until(m, PHASE.BREAK);
  assert.deepEqual(m.scores, [1, 0]);
  assert.equal(m.lastWinner, DRAW);
});

test('the zone: closes in stage 2; outside it takes 5 HP a second, 10 after 10 s, 20 after 20 s', () => {
  const m = makeMatch(MODE.SOLO, 1);
  m.begin(0);
  until(m, PHASE.FIGHT);
  const f = m.fighters[0];
  for (const o of m.fighters) o.hp = 1000;      // (both stay up in the water till then)
  run(m, ticksOf(ROUND.STAGE1_S) - 1);
  assert.equal(m.zoneR, m.zoneStartR, 'stage 1: the whole hall');
  run(m, ticksOf(ROUND.STAGE2_S / 2));
  assert.ok(Math.abs(m.zoneR - (m.zoneStartR + ROUND.ZONE_FINAL_R) / 2) < 0.3, `${m.zoneR}`);
  // put the zone's circle far away: every second outside costs its rate (both stay up for it)
  m.zoneStartR = 0.5; m.zoneFrom.x = 500; m.zoneTo.x = 500;
  for (const o of m.fighters) { o.hp = 1000; o.outside = 0; o.zoneHurt = 0; o.zoneHurtT = 0; }
  const from = m.events.length;
  const hp = [];
  for (let s = 0; s < 25; s++) { run(m, 60); hp.push(f.hp); }
  const lost = hp.map((h, i) => Math.round(((i ? hp[i - 1] : 1000) - h) * 100) / 100);
  assert.deepEqual(lost.slice(0, 9), new Array(9).fill(5));
  assert.deepEqual(lost.slice(11, 19), new Array(8).fill(10));
  assert.deepEqual(lost.slice(21, 25), new Array(4).fill(20));
  // the victim is told once a second (HURT), each time with that second's damage, nothing lost
  const told = m.events.slice(from).filter((e) => e.kind === EV.HURT && e.victim === 0 && e.cause === C.CAUSE.ZONE);
  assert.ok(told.length >= 24 && told.length <= 25, `told once a second: ${told.length} times in 25 s`);
  assert.ok(told.every((e) => e.damage >= 5 - 5 / 60 - 1e-9), 'each tells a whole second');
  const toldSum = told.reduce((a, e) => a + e.damage, 0);
  assert.ok(Math.abs(toldSum + f.zoneHurt - (1000 - f.hp)) < 1e-6, 'told + not yet told = lost');
});

test('the zone starts just beyond the farthest floor: it is in the hall a few seconds after stage 2 begins', () => {
  // each map's farthest floor from its middle (m), and how long after the horn it is outside, in a 1 v 1 and in teams
  for (const [map, farthest] of [[1, Math.hypot(27, 3)], [2, Math.hypot(27, 14)]]) {
    const start = zoneStartFor(MAPS[map]);
    assert.ok(Math.abs(start - (farthest + 1.8)) < 1e-6, `map ${map}: ${start}`);
    assert.ok(start < MAPS[map].zone_start_radius);
    assert.ok(Math.hypot(MAPS[map].constants.HX, MAPS[map].constants.HZ) < start, 'the whole hall is inside in stage 1');
    for (const [stage2, first] of [[ROUND.STAGE2_S, 6], [120, 8]]) {
      const wetAt = stage2 * 1.8 / (start - ROUND.ZONE_FINAL_R);
      assert.ok(wetAt > 4 && wetAt < first, `map ${map}, ${stage2} s: ${wetAt} s after the horn`);
    }
  }
  // the tests' own maps: their number where the floor is farther
  assert.equal(zoneStartFor({ constants: { HX: 90, HZ: 90 }, spawn_a: [0, 0, 0], zone_start_radius: 100 }), 100);
  assert.equal(zoneStartFor({ constants: { HX: 200, HZ: 200 }, zone_start_radius: 600 }), 600, 'a map without start rooms: its own');
  // a match starts with it, and tells it to the phones in ROUND
  const m = makeMatch(MODE.SOLO, 1);
  assert.equal(m.zoneStartR, zoneStartFor(m.map));
});

test('no med kit in the water: none is begun there, and the water stops the one going on', () => {
  const m = makeMatch(MODE.SOLO, 1);
  m.begin(0);
  until(m, PHASE.FIGHT);
  const f = m.fighters[0];
  f.hp = 100;
  assert.ok(C.useMedkit(f), 'on dry ground');
  run(m, 80);
  assert.ok(f.healing && f.medkits === FIGHTER.START_MEDKITS - 1 && f.hp > 100);
  m.zoneStartR = 0.5; m.zoneFrom.x = 500; m.zoneTo.x = 500;         // (the circle far away: he stands in the water)
  run(m, 1);
  assert.ok(f.inFlood && !f.healing, 'the water stops it');
  const left = f.medkits;
  assert.ok(!C.useMedkit(f) && !f.healing);
  assert.equal(f.medkits, left, 'and none is used up');
  m.zoneStartR = 47; m.zoneFrom.x = 0; m.zoneTo.x = 0;
  run(m, 1);
  assert.ok(!f.inFlood && C.useMedkit(f) && f.healing, 'on dry ground again');
  // the next round begins dry
  f.inFlood = true;
  kill(m, 0, 1);
  until(m, PHASE.BREAK);
  until(m, PHASE.PREP);
  assert.ok(!f.inFlood);
});

test('a custom room: HP, speed, jump, ONE GUN, no throwables, endless ammo, no zone', () => {
  const rules = { rounds: 3, hp: 100, speed: 150, jump: 200, gun: 'fixed', gun_id: 'sg', throw: false, ammo: true, zone: false, aim: false };
  assert.deepEqual(sanitizeRules({ hp: 123, speed: 'x', jump: 300, gun: 'other', gun_id: 'bfg', throw: 0, zone: 'no', rounds: '3' }), sanitizeRules({}));
  assert.deepEqual([9, 2.9, 0, -4].map((n) => sanitizeRules({ rounds: n }).rounds), [7, 2, 1, 1], 'room_rules.gd: clampi(int(r), 1, 7)');
  assert.equal(ruleFlags(sanitizeRules(rules)), 1);
  const m = makeMatch(MODE.SOLO, 1, rules);
  assert.equal(m.goal, 3);
  m.begin(0);
  assert.equal(m.picker, NONE);
  assert.equal(m.gun, gun('sg'));
  for (const f of m.fighters) {
    assert.equal(f.hp, 100);
    assert.equal(f.m.ruleSpeed, 1.5);
    assert.equal(f.m.ruleJump, Math.SQRT2);
    assert.equal(f.walls + f.frags, 0);
    assert.equal(f.weapons[C.GUN].reserve, 999);
  }
  assert.equal(m.pick(0, gun('ar')), 3, 'no pick in a ONE GUN room');
  until(m, PHASE.FIGHT);
  run(m, ticksOf(ROUND.STAGE1_S + ROUND.STAGE2_S) - 5);
  assert.equal(m.zoneR, m.zoneStartR, 'the zone never closes');
  assert.ok(m.fighters.every((f) => f.hp === 100));
});

test('team play: knocked while a mate is up; bleeds out over 30 s unless revived; the wipe', () => {
  const m = makeMatch(MODE.DUO, 2);
  m.begin(0);
  until(m, PHASE.FIGHT);
  // slot 1 (team 1) knocked by slot 0
  kill(m, 1, 0);
  const f1 = m.fighters[1];
  assert.ok(f1.alive && f1.knocked);
  assert.equal(f1.status, STATUS.KNOCKED);
  assert.equal(eventsOf(m, EV.DOWN).at(-1).flags, DOWN_FLAG.KNOCKED);
  assert.equal(m.fighters[0].stats.knocks, 1);
  run(m, ticksOf(10));
  assert.ok(Math.abs(f1.knockHp - FIGHTER.KNOCK_HP * (1 - 10 / FIGHTER.BLEED_S)) < 0.5, `${f1.knockHp}`);
  // its mate (slot 3) comes, holds REVIVE 5 s standing still
  const f3 = m.fighters[3];
  f3.m.body.place(f1.m.body.x + 1, f1.m.body.y, f1.m.body.z);
  const revive = (slot) => (slot === 3 ? { ...idle(m, 3), buttons: BTN.REVIVE } : null);
  run(m, 2, revive);
  assert.equal(f3.reviving, 1);
  assert.equal(f1.revivedBy, 3);
  const bled = f1.knockHp;
  run(m, ticksOf(FIGHTER.REVIVE_S) - 3, revive);
  assert.equal(f1.knockHp, bled, 'no bleeding while revived');
  assert.ok(f1.knocked);
  run(m, 2, revive);
  assert.ok(!f1.knocked && f1.alive);
  assert.equal(f1.hp, FIGHTER.REVIVE_HP);
  assert.equal(f1.status, STATUS.UP);
  assert.deepEqual(eventsOf(m, EV.REVIVED).at(-1), { kind: EV.REVIVED, slot: 1, by: 3, tick: m.tick });
  // knocked again, then the last one up goes down: both out (the wipe), team 0 wins the round
  kill(m, 1, 0);
  assert.ok(f1.knocked);
  kill(m, 3, 2);
  assert.ok(!f3.alive && !f1.alive);
  assert.equal(f1.status, STATUS.OUT);
  const downs = eventsOf(m, EV.DOWN).slice(-2);
  assert.deepEqual(downs.map((e) => [e.victim, e.by, e.flags]), [[3, 2, DOWN_FLAG.OUT], [1, 0, DOWN_FLAG.OUT]]);
  assert.equal(m.fighters[0].stats.kills, 1, 'the knocker gets the wiped one');
  until(m, PHASE.BREAK);
  assert.deepEqual(m.scores, [1, 0]);
  // bleeding out with nobody near: out after BLEED_S, the knocker's kill
  until(m, PHASE.FIGHT);
  kill(m, 0, 1);
  run(m, ticksOf(FIGHTER.BLEED_S) + 2);
  assert.ok(!m.fighters[0].alive);
  assert.equal(eventsOf(m, EV.DOWN).at(-1).weapon, 251, 'bleeding');
  assert.equal(m.fighters[1].stats.kills, 1);
});

test('a revive stops when the reviver moves, fires or walks off', () => {
  const m = makeMatch(MODE.DUO, 2);
  m.begin(0);
  until(m, PHASE.FIGHT);
  kill(m, 1, 0);
  const f1 = m.fighters[1], f3 = m.fighters[3];
  f3.m.body.place(f1.m.body.x + 1, f1.m.body.y, f1.m.body.z);
  run(m, 10, (s) => (s === 3 ? { ...idle(m, 3), buttons: BTN.REVIVE } : null));
  assert.equal(f3.reviving, 1);
  run(m, 1, (s) => (s === 3 ? { ...idle(m, 3), buttons: BTN.REVIVE, my: 1 } : null));
  assert.equal(f3.reviving, -1, 'the stick moved');
  run(m, 2, (s) => (s === 3 ? { ...idle(m, 3), buttons: BTN.REVIVE } : null));
  assert.equal(f3.reviving, 1);
  run(m, 1, (s) => (s === 3 ? { ...idle(m, 3), buttons: BTN.REVIVE | BTN.FIRE } : null));
  assert.equal(f3.reviving, -1, 'FIRE');
  run(m, 2, (s) => (s === 3 ? { ...idle(m, 3), buttons: 0 } : null));
  run(m, 2, (s) => (s === 3 ? { ...idle(m, 3), buttons: BTN.REVIVE } : null));
  assert.equal(f3.reviving, 1);
  run(m, 1, (s) => (s === 3 ? idle(m, 3) : null));
  assert.equal(f3.reviving, -1, 'REVIVE let go');
  const enemy = m.fighters[0];
  enemy.m.body.place(f1.m.body.x - 1, f1.m.body.y, f1.m.body.z);
  run(m, 3, (s) => (s === 0 ? { ...idle(m, 0), buttons: BTN.REVIVE } : null));
  assert.equal(enemy.reviving, -1, 'never an enemy');
});

test('1 v 1: the prep goes on once the picker has a gun, never later than it would have ended', () => {
  const full = ticksOf(ARENA.PREP_TIME), seen = ticksOf(PICK_SEEN_S + ARENA.PREP_SHORT);
  assert.ok(PICK_SEEN_S >= 0.6, 'the choice is seen, and a slow phone has it, before PREPARE counts');
  const at = (tick) => {
    const m = makeMatch(MODE.SOLO, 1);
    m.begin(0);
    m.roundChanged = false;
    if (tick >= 0) {
      run(m, tick);
      assert.equal(m.phaseEnd, full, 'till then the whole time to pick in');
      assert.equal(m.pick(1, gun('sg')), 3, 'not the picker: it moves nothing');
      assert.deepEqual([m.phaseEnd, m.roundChanged], [full, false]);
      assert.equal(m.pick(0, gun('sg')), 0);
      assert.equal(m.roundChanged, true, 'both phones are told');
    }
    const end = m.phaseEnd;
    until(m, PHASE.FIGHT);
    assert.equal(m.tick, end);
    return end;
  };
  assert.equal(at(0), seen);
  assert.equal(at(120), 120 + seen);
  assert.equal(at(full - seen), full, 'just in time');
  assert.equal(at(full - 60), full, 'a late pick makes nothing longer');
  assert.equal(at(-1), full, 'who is away holds the other as long as ever');
});

test('a team match: the prep goes on once everyone has picked; who is away holds the others as long as ever', () => {
  const full = ticksOf(TEAM.TEAM_PREP_S), seen = ticksOf(PICK_SEEN_S + ARENA.PREP_SHORT);
  const m = makeMatch(MODE.DUO, 2);
  m.begin(0);
  run(m, 60);
  for (const slot of [2, 0, 3]) assert.equal(m.pick(slot, gun('ak')), 0);
  assert.equal(m.phaseEnd, full, 'one is still choosing');
  run(m, 30);
  assert.equal(m.pick(0, gun('sg')), 0, 'another gun meanwhile');
  assert.equal(m.phaseEnd, full);
  m.roundChanged = false;
  assert.equal(m.pick(1, gun('smg')), 0);
  assert.deepEqual([m.phaseEnd, m.roundChanged], [90 + seen, true], 'the last one');
  run(m, 30);
  m.roundChanged = false;
  assert.equal(m.pick(1, gun('sniper')), 0, 'a change of mind');
  assert.deepEqual([m.phaseEnd, m.roundChanged, m.fighters[1].gunId], [90 + seen, false, gun('sniper')], 'gives the gun and moves nothing');
  until(m, PHASE.FIGHT);
  assert.equal(m.tick, 90 + seen);
  // the next round asks everyone again
  for (const s of [1, 3]) kill(m, s, 0);
  until(m, PHASE.PREP);
  const from = m.tick;
  assert.equal(m.phaseEnd, from + full);
  for (const slot of [0, 1, 2]) m.pick(slot, gun('ak'));
  assert.equal(m.phaseEnd, from + full);
  run(m, 45);
  m.leave(3);
  assert.equal(m.phaseEnd, from + 45 + seen, 'the one the others waited for is gone');
  // nobody picks where the guns are given
  const one = makeMatch(MODE.DUO, 2, { gun: 'fixed', gun_id: 'sg' });
  one.begin(0);
  assert.deepEqual([0, 1, 2, 3].map((slot) => one.pick(slot, gun('ak'))), [3, 3, 3, 3]);
  assert.equal(one.phaseEnd, full);
  one.leave(3);
  assert.equal(one.phaseEnd, full);
});

test('a 4 v 4 to the end: first to 4; time-up by the HP standing', () => {
  const m = makeMatch(MODE.SQUAD, 4);
  assert.equal(m.goal, TEAM.TEAM_ROUNDS_TO_WIN);
  assert.equal(m.stage2, ROUND.SQUAD_STAGE2_S);
  m.begin(0);
  assert.equal(m.phaseEnd, ticksOf(TEAM.TEAM_PREP_S));
  // spawns: beside and behind the alcove's spot, apart
  const xs = m.fighters.filter((f) => f.team === 0).map((f) => [f.m.body.x, f.m.body.z].join());
  assert.equal(new Set(xs).size, 4);
  assert.equal(m.pick(2, gun('sniper')), 0, 'everyone picks in team rounds');
  assert.equal(m.pick(4, gun('sniper')), 0, 'the same gun, again');
  until(m, PHASE.FIGHT);
  assert.equal(m.fighters[2].gunId, gun('sniper'));
  assert.equal(m.fighters[0].gunId, C.DEFAULT_PICK);
  for (let r = 1; r <= 4; r++) {
    if (r > 1) until(m, PHASE.FIGHT);
    for (const s of [1, 3, 5]) kill(m, s, 0);
    assert.ok([1, 3, 5].every((s) => m.fighters[s].knocked), 'knocked while slot 7 is up');
    kill(m, 7, 2);
    assert.ok([1, 3, 5, 7].every((s) => !m.fighters[s].alive));
    until(m, r === 4 ? PHASE.END : PHASE.BREAK);
  }
  assert.deepEqual(m.scores, [4, 0]);
  assert.equal(m.result.winner, 0);
  assert.equal(m.fighters[0].stats.kills, 12, 'the three it knocked, out in each wipe');
  assert.equal(m.fighters[2].stats.kills, 4);
  assert.equal(m.fighters[0].stats.knocks, 12);
  // the time-out of a squad: the HP standing decides
  const t = makeMatch(MODE.SQUAD, 4, { zone: false });
  t.begin(0);
  until(t, PHASE.FIGHT);
  kill(t, 1, 0);                         // knocked (then out): no HP standing
  for (const s of [0, 2, 4, 6]) t.fighters[s].hp = 140;
  until(t, PHASE.BREAK);
  assert.deepEqual(t.scores, [0, 1], '3 x 200 standing beats 4 x 140');
});

test('leaving: out for the rest of the match; the last side present wins it', () => {
  const m = makeMatch(MODE.SOLO, 1);
  m.begin(0);
  until(m, PHASE.FIGHT);
  m.leave(1);
  assert.equal(m.phase, PHASE.END);
  assert.equal(m.result.winner, 0);
  assert.equal(m.result.reason, RESULT_REASON.LEFT);
  assert.equal(m.result.players[1].flags, 1);
  const t = makeMatch(MODE.DUO, 2);
  t.begin(0);
  until(t, PHASE.FIGHT);
  t.leave(1);
  assert.equal(t.phase, PHASE.FIGHT, 'a mate is still there');
  kill(t, 3, 0);
  until(t, PHASE.BREAK);
  assert.deepEqual(t.scores, [1, 0]);
  until(t, PHASE.FIGHT);
  assert.ok(!t.fighters[1].alive, 'still out in the next round');
  t.leave(3);
  assert.equal(t.phase, PHASE.END);
  assert.equal(t.result.winner, 0);
  const v = makeMatch(MODE.SOLO, 1);
  v.voidMatch(5);
  assert.equal(v.phase, PHASE.VOID);
  assert.equal(v.result.winner, NONE);
  assert.equal(v.result.reason, RESULT_REASON.VOID);
});

test('resume: a restarted room begins the round that was going again exactly as it began (PERSISTENCE)', () => {
  // moving, turning and firing the same way in both: what each fighter does depends on the tick only
  const act = (m) => (slot, t) => ({ ...idle(m, slot), mx: Math.sin(t / 20 + slot), my: 0.6, yaw: (t + slot * 90) / 50, buttons: t % 9 < 4 ? BTN.FIRE : 0 });
  const state = (m) => JSON.stringify({
    phase: m.phase, round: m.round, scores: m.scores, lastWinner: m.lastWinner, gun: m.gun, picks: [...m.picks], rng: Array.from(m.rng.s), zone: m.zoneTo,
    f: m.fighters.map((f) => [f.m.body.x, f.m.body.y, f.m.body.z, f.hp, f.gunId, f.alive, f.left, f.weapon().ammo, f.stats]),
  });
  for (const [mode, perTeam, rules] of [[MODE.SOLO, 1, null], [MODE.SQUAD, 4, null], [MODE.SOLO, 1, { gun: 'random' }]]) {
    const m = makeMatch(mode, perTeam, rules);
    m.begin(0);
    assert.equal(m.roundSaveTick, 0);
    assert.equal(m.roundSave.round, 1);
    if (perTeam > 1) m.leave(5);
    until(m, PHASE.FIGHT);
    for (const f of m.fighters) if (f.team === 1 && f.alive) kill(m, f.slot, 0);
    until(m, PHASE.PREP);
    assert.equal(m.round, 2);
    assert.equal(m.roundSaveTick, m.tick, 'taken as round 2 began');
    const save = JSON.parse(JSON.stringify(m.roundSave));
    assert.deepEqual(save.scores, [1, 0]);
    // another seed and other ticks before: the save carries the generator's state
    const r = makeMatch(mode, perTeam, rules, 7);
    run(r, 30);
    assert.equal(r.resume(save, m.tick), true);
    assert.equal(state(r), state(m), `${mode}: as round 2 began`);
    if (perTeam > 1) assert.deepEqual([r.fighters[5].left, r.fighters[5].alive], [true, false]);
    run(m, ticksOf(25), act(m));
    run(r, ticksOf(25), act(r));
    assert.ok(m.fighters.some((f) => f.stats.shots > 0));
    assert.equal(state(r), state(m), `${mode}: the same round played the same way`);
    assert.equal(r.resume(save, m.tick), false, 'only from the lobby');
  }
  const m = makeMatch(MODE.SOLO, 1);
  m.begin(0);
  const save = JSON.parse(JSON.stringify(m.roundSave));
  assert.throws(() => makeMatch(MODE.SOLO, 1).resume({ ...save, round: 0 }, 5), /not a round start/);
  assert.throws(() => makeMatch(MODE.SOLO, 1).resume({ ...save, rng: [1] }, 5), /not a round start/);
});

test('a fighter\'s tick: the stick moves it, FIRE fires only in the fight, hand and stance act on a change', () => {
  const m = makeMatch(MODE.SOLO, 1);
  m.begin(0);
  m.pick(0, gun('ar'));
  const f = m.fighters[0];
  const x0 = f.m.body.x;
  const fwd = (slot) => (slot === 0 ? { ...idle(m, 0), my: 1, buttons: BTN.FIRE } : null);
  run(m, 60, fwd);
  const barrier = m.map.barriers[0].c[0] - m.map.barriers[0].h[0];
  assert.ok(f.m.body.x - x0 > 1 && f.m.body.x < barrier, `ran ${f.m.body.x - x0} m (yaw -90 degrees: +X) up to the barrier`);
  assert.equal(eventsOf(m, EV.SHOT).length, 0, 'no fire in the prep');
  until(m, PHASE.FIGHT, ticksOf(20), fwd);
  assert.equal(eventsOf(m, EV.SHOT).length, 1, 'FIRE held through the prep: the first shot as the fight starts');
  assert.equal(eventsOf(m, EV.SHOT)[0].tick, m.phaseStart);
  assert.equal(f.weapon().ammo, 29);
  run(m, 30, (slot) => (slot === 0 ? { ...idle(m, 0), my: 1 } : null));
  assert.ok(f.m.body.x > barrier + 1, `the barrier is down in the fight: ${f.m.body.x}`);
  run(m, 2, (slot) => (slot === 0 ? { ...idle(m, 0), buttons: BTN.FIRE } : null));
  assert.equal(eventsOf(m, EV.SHOT).length, 2);
  assert.equal(f.weapon().ammo, 28);
  // a held FIRE fires at the gun's interval only (AR: 0.166 s), whatever the phone sends
  const first = eventsOf(m, EV.SHOT).length;
  run(m, 60, (slot) => (slot === 0 ? { ...idle(m, 0), buttons: BTN.FIRE } : null));
  const shots = eventsOf(m, EV.SHOT).length - first;
  assert.ok(shots >= 5 && shots <= 7, `${shots} shots in a second`);
  // the hand: acted on when it changes
  run(m, 1, (slot) => (slot === 0 ? { ...idle(m, 0), hand: C.SIDE } : null));
  assert.equal(f.current, C.SIDE);
  run(m, 1, (slot) => (slot === 0 ? { ...idle(m, 0), hand: C.SIDE } : null));
  assert.equal(f.current, C.SIDE);
  // the stance: crouch on the change, and he shoots on; lying down the lock holds fire
  run(m, 60, (slot) => (slot === 0 ? { ...idle(m, 0) } : null));
  let before = eventsOf(m, EV.SHOT).length;
  run(m, 1, (slot) => (slot === 0 ? { ...idle(m, 0), stance: 1, buttons: BTN.FIRE } : null));
  assert.equal(f.m.stance, 1);
  assert.equal(eventsOf(m, EV.SHOT).length, before + 1, 'a crouch holds no shot back');
  run(m, 60, (slot) => (slot === 0 ? { ...idle(m, 0), stance: 1 } : null));
  run(m, 1, (slot) => (slot === 0 ? { ...idle(m, 0), stance: 2 } : null));
  assert.equal(f.m.stance, 2);
  assert.ok(f.m.stanceLock > 0);
  before = eventsOf(m, EV.SHOT).length;
  run(m, 3, (slot) => (slot === 0 ? { ...idle(m, 0), stance: 2, buttons: BTN.FIRE } : null));
  assert.equal(eventsOf(m, EV.SHOT).length, before, 'lying down holds fire');
  // a jump from a crouch stands up; the wanted stance then simply follows
  run(m, 20, (slot) => (slot === 0 ? { ...idle(m, 0), stance: 1 } : null));
  run(m, 1, (slot) => (slot === 0 ? { ...idle(m, 0), stance: 1, buttons: BTN.JUMP } : null));
  assert.equal(f.m.stance, 0);
  run(m, 5, (slot) => (slot === 0 ? { ...idle(m, 0), stance: 1 } : null));
  assert.equal(f.m.stance, 0, 'no change asked: it stays up');
  run(m, 30, (slot) => (slot === 0 ? { ...idle(m, 0), stance: 0 } : null));
  run(m, 1, (slot) => (slot === 0 ? { ...idle(m, 0), stance: 0, buttons: BTN.JUMP } : null));
  run(m, 2);
  assert.ok(f.m.body.vy > 0, 'a jump');
});

test('walls and frags in the room: a wall stands and takes bullets, a frag flies and goes off', () => {
  const m = makeMatch(MODE.SOLO, 1);
  m.begin(0);
  until(m, PHASE.FIGHT);
  const f = m.fighters[0];
  run(m, 1, (slot) => (slot === 0 ? { ...idle(m, 0), buttons: BTN.WALL } : null));
  const wall = eventsOf(m, EV.WALL).at(-1);
  assert.ok(wall, 'a wall');
  assert.equal(f.walls, FIGHTER.START_SHIELDS - 1);
  assert.ok(Math.abs(wall.x - (f.m.body.x + 2.2)) < 0.01, 'ahead along the aim (+X)');
  const hit = { t: 0, nx: 0, ny: 0, nz: 0, box: -1 };
  assert.ok(m.world.raycast(f.m.body.x, 1, f.m.body.z, 1, 0, 0, 5, 8, hit), 'it blocks');
  const w = m.walls.find((x) => x.on);
  m.damageWall(w.slot, 100, f);
  assert.equal(eventsOf(m, EV.WALL_HP).at(-1).hp, 500);
  m.damageWall(w.slot, 500, f);
  assert.equal(eventsOf(m, EV.WALL_GONE).at(-1).id, wall.id);
  assert.ok(!m.world.raycast(f.m.body.x, 1, f.m.body.z, 1, 0, 0, 5, 8, hit), 'gone');
  run(m, 1, (slot) => (slot === 0 ? { ...idle(m, 0), buttons: BTN.WALL } : null));
  run(m, 1, (slot) => (slot === 0 ? { ...idle(m, 0), buttons: BTN.WALL } : null));
  assert.equal(f.walls, 0);
  assert.equal(m.walls.filter((x) => x.on).length, 1, 'two walls a round, then none');
  run(m, ticksOf(45) + 1);
  assert.equal(m.walls.filter((x) => x.on).length, 0, 'gone after 45 s');
  // the frag leaves the hand THROW_RELEASE after the press, goes off FUSE after that
  run(m, 1, (slot) => (slot === 0 ? { ...idle(m, 0), buttons: BTN.THROW } : null));
  const thrown = m.tick;
  assert.equal(f.frags, 0);
  run(m, ticksOf(FIGHTER.THROW_RELEASE) + 1);
  const frag = eventsOf(m, EV.FRAG).at(-1);
  assert.ok(frag && frag.thrower === 0);
  assert.ok(Math.abs(frag.tick - thrown - ticksOf(FIGHTER.THROW_RELEASE)) <= 1);
  run(m, ticksOf(3) + 2);
  const boom = eventsOf(m, EV.BOOM).at(-1);
  assert.ok(boom && boom.id === frag.id);
});

test('UNLIMITED WALLS with every place taken: the new wall stands, and the one with the least time left goes: his own, else his team\'s, else any', () => {
  const m = makeMatch(MODE.SQUAD, 4, { walls: true });
  m.begin(0);
  until(m, PHASE.FIGHT);
  const press = (who) => {
    run(m, 1, (slot) => (slot === who ? { ...idle(m, who), buttons: BTN.WALL } : null));
  };
  const up = () => m.walls.filter((w) => w.on);
  const full = m.walls.length;
  /** Every place taken, by these players in turn; the later a wall, the more time it has left. */
  const fill = (by) => {
    for (const w of up()) m._removeWall(w, false);
    for (let i = 0; i < full; i++) {
      const f = m.fighters[by[i % by.length]];
      f.wallsUsed = 0;
      f.walls = 9;
      run(m, 1);
      press(f.slot);
    }
    assert.equal(up().length, full, 'every place is taken');
    m.fighters[0].wallsUsed = 0;
    m.fighters[0].walls = 9;
  };
  for (const [by, whose, why] of [[[1, 0, 2], 0, 'his own'], [[1, 2, 3], 2, 'his team\'s'], [[1, 3], 1, 'of all']]) {
    fill(by);
    const goes = up().filter((w) => w.by === whose).sort((x, y) => x.life - y.life)[0].id;
    const stood = up().map((w) => w.id);
    press(0);
    const now = up().map((w) => w.id);
    assert.equal(now.length, full, why);
    assert.deepEqual(stood.filter((id) => !now.includes(id)), [goes], why);
    assert.equal(up().filter((w) => w.by === 0 && !stood.includes(w.id)).length, 1, `${why}: the new one stands`);
    assert.equal(eventsOf(m, EV.WALL_GONE).at(-1).id, goes, 'every phone hears it');
    assert.equal(m.fighters[0].wallsUsed, 1);
  }
});

test('rulesOfText: room_rules.gd text() read back; anything else is no rules', async () => {
  const { rulesOfText } = await import('../src/core/rules_text.js');
  const line = JSON.stringify([1, 5, true, false, true, false, 150, 1.2, 1, 'fixed', 'ar', true, false, 'MY ROOM']);
  assert.deepEqual(rulesOfText(line), {
    rounds: 5, ammo: true, walls: false, frags: true, throw: false, hp: 150, speed: 1.2, jump: 1, gun: 'fixed', gun_id: 'ar',
    zone: true, aim: false, name: 'MY ROOM',
  });
  for (const bad of [undefined, 5, '', 'FIRST TO 3, NO WALLS', '[2,5]', JSON.stringify([2, 5, true, false, true, false, 150, 1, 1, 'fixed', 'ar', true, false, 'x']),
    JSON.stringify([1, 5, true]), '[1, 5', `[${'1,'.repeat(250)}1]`]) assert.deepEqual(rulesOfText(bad), {}, String(bad).slice(0, 40));
  // the map the room's host picked stands after them; the first arena, or none, says nothing
  const picked = (...map) => rulesOfText(JSON.stringify([...JSON.parse(line), ...map])).map;
  assert.deepEqual([picked(), picked(1), picked(2), picked(255), picked(0), picked(256), picked('2'), picked(2.5), picked(null)],
    [undefined, undefined, 2, 255, undefined, undefined, undefined, undefined, undefined]);
  const odd = rulesOfText(JSON.stringify([1, { x: 1 }, [1], true, false, false, 100, 1, 1, 'pick', 'ar', false, false, 'n']));
  assert.equal('rounds' in odd, false, 'a value of another type is left out');
  assert.equal('ammo' in odd, false);
  assert.equal(odd.walls, true);
  // what the room makes of them: sanitized as room_rules.gd does
  const r = new Match({ mode: MODE.SOLO, map: 1, teams: 2, maxPlayers: 2, players: [{ slot: 0, team: 0 }, { slot: 1, team: 1 }], rules: rulesOfText(line), seed: 1 });
  assert.equal(r.rules.rounds, 5);
  assert.equal(r.goal, 5);
});
