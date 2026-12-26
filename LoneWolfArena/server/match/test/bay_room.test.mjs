// A room on the big map (core/bay/match.js, loot.js, told.js): twenty people land by lot, look round, find their things, go
// out one by one, and the last one standing has won; and what each phone is told meanwhile.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { BTN, C, KICK, PHASE, S, encodeClient, decodeClient, encodeServer, decodeServer, q } from '../src/core/codec.js';
import { BAY_WORLD, fieldAt } from '../src/core/bay/map.js';
import { BayLoot, KIND } from '../src/core/bay/loot.js';
import { LOOK_S } from '../src/core/bay/match.js';
import { LAST_S } from '../src/core/bay/water.js';
import { CROWD, SIGHT_M, THINGS_M } from '../src/core/bay/told.js';
import * as CB from '../src/core/combat.js';
import { ARMOUR, WEAPONS } from '../src/core/gen/weapons.js';
import { LIMITS } from '../src/core/room.js';
import { allIn, bayRoom, village, walker } from './bay_kit.mjs';
import { Phone, join, makeRoom, play, restart } from './room_harness.mjs';

const start = (n, o) => {
  const { host, room } = bayRoom(n, o), phones = allIn(room, n);
  play(host, room, phones, 5);
  return { host, room, phones, m: room.match };
};
const fight = (n, o) => {
  const x = start(n, o);
  play(x.host, x.room, x.phones, LOOK_S * 60 + 2);
  assert.equal(x.m.phase, PHASE.FIGHT);
  return x;
};
const put = (f, x, y, z) => { f.m.body.place(x, y, z); f.m.body.vx = f.m.body.vz = 0; };
const down = (x, slot, by = -1) => { const f = x.m.fighters[slot]; f.hp = 0; x.m.down(f, by < 0 ? null : x.m.fighters[by], false, 0); };

test('each lands at a place of his own, with empty hands, looks inland for ten seconds and does not move', () => {
  const x = start(20), { m, phones } = x, at = new Set();
  assert.equal(m.phase, PHASE.PREP);
  for (const f of m.fighters) {
    const l = BAY_WORLD.landings.findIndex((o) => Math.hypot(o.x - f.m.body.x, o.z - f.m.body.z) < 0.1);
    at.add(l);
    assert.ok(-Math.sin(f.m.yaw) * -f.m.body.x + -Math.cos(f.m.yaw) * -f.m.body.z > 0, 'he looks inland');
    assert.deepEqual([f.gunId, f.side, f.current, f.medkits, f.walls, f.frags], [255, 255, 1, 0, 0, 0]);
    assert.deepEqual([f.vestLevel, f.helmetLevel, f.vest, f.helmet], [0, 0, 0, 0]);
  }
  assert.equal(at.size, 20);
  assert.ok(!at.has(-1));
  const b = { ...m.fighters[3].m.body };
  play(x.host, x.room, phones, 60, () => ({ my: 1, yaw: 0.5 }));
  assert.equal(m.fighters[3].m.body.z, b.z);
  assert.ok(Math.abs(m.fighters[3].m.yaw - 0.5) < 0.001, 'the look turns');
  phones[0].send({ type: C.PICK, gun: 3 });
  assert.equal(phones[0].last(S.ERROR).about, C.PICK, 'nobody picks a gun here');
  play(x.host, x.room, phones, LOOK_S * 60);
  assert.equal(m.phase, PHASE.FIGHT);
  play(x.host, x.room, phones, 60, () => ({ my: 1, yaw: 0.5 }));
  assert.ok(Math.abs(m.fighters[3].m.body.z - b.z) > 1, 'now they go');
  assert.notDeepEqual(start(20, { seed: 8 }).m.lots, m.lots, 'another match, another lot');
});

test('out is out: the places count from the end, the bundle lies there, the last one has won and the room closes', () => {
  const x = fight(4), { m, phones } = x;
  Object.assign(m.fighters[2], { gunId: 1, side: 6, medkits: 1, vestLevel: 2, helmetLevel: 1 });
  m.fighters[2].weapons[0].set(1); m.fighters[2].weapons[2].set(6);
  down(x, 2, 0);
  assert.deepEqual([m.fighters[2].place, m.fighters[2].alive, m.fighters[2].knocked], [4, false, false]);
  const b = m.fighters[2].m.body, near = m.loot.things.filter((t) => t && Math.hypot(t.x - b.x, t.z - b.z) < 1);
  assert.deepEqual(near.map((t) => t.kind).sort(), [KIND.GUN, KIND.GUN, KIND.MEDKIT, KIND.VEST, KIND.HELMET]);
  assert.deepEqual(near.filter((t) => t.kind >= KIND.VEST).map((t) => t.count).sort(), [1, 2], 'each as good as he wore it');
  play(x.host, x.room, phones, 6);
  assert.deepEqual([phones[2].last(S.BAY).place, phones[0].last(S.BAY).alive, phones[0].last(S.BAY).kills], [4, 3, 1]);
  phones[0].send({ type: C.LEAVE });                       // out at that moment
  assert.equal(m.fighters[0].place, 3);
  play(x.host, x.room, phones, 6);
  assert.equal(m.phase, PHASE.FIGHT);
  down(x, 3);
  play(x.host, x.room, phones, 6);
  assert.equal(m.phase, PHASE.END);
  assert.deepEqual(m.fighters.map((f) => f.place), [3, 1, 4, 2]);
  assert.equal(phones[1].last(S.RESULT).winner, 1);
  assert.deepEqual(phones[2].last(S.BAY).places, [3, 1, 4, 2]);
  assert.deepEqual(x.host.results[0].players.map((p) => p.place), [3, 1, 4, 2]);
  play(x.host, x.room, phones, 11 * 60);
  assert.ok(x.host.finished, 'the room closed by itself');
});

test('a lost line has as long to come back as in the hall; then he is out, and who is out never wins by staying', () => {
  const x = fight(3), { m, phones, room, host } = x;
  room.closed(phones[1]);
  down(x, 2, 0);                                           // (out, still there and watching)
  play(host, room, phones, Math.floor(LIMITS.HOLD_MS / 1000 * 60) - 60);
  assert.equal(m.phase, PHASE.FIGHT);
  play(host, room, phones, 90);
  assert.equal(m.phase, PHASE.END);
  assert.deepEqual(m.fighters.map((f) => f.place), [1, 2, 3]);
  assert.equal(m.result.winner, 0);
});

test('a server that starts again ends the match as void, says so to each phone, and the room is gone', () => {
  const x = fight(3);
  play(x.host, x.room, x.phones, 700);
  assert.ok(x.host.saved, 'the room keeps itself as every room does');
  const { host, room } = restart(x.host);
  const ph = new Phone(room);
  ph.hello('t0');
  play(host, room, [ph], 60);
  assert.equal(room.match.phase, PHASE.VOID);
  assert.equal(ph.last(S.KICK).reason, KICK.RESTARTED);
  play(host, room, [ph], 11 * 60);
  assert.ok(host.finished);
});

test('everybody gone: the match is void and over', () => {
  const x = fight(3);
  for (const ph of x.phones) ph.send({ type: C.LEAVE });
  play(x.host, x.room, x.phones, 11 * 60);
  assert.ok(x.host.finished);
});

test('the water: told 45 seconds before, slower in it, HP after three seconds, the gate goes, the last one dry wins', () => {
  const x = fight(3), { m, phones, host, room } = x;
  for (const p of phones) assert.deepEqual(p.last(S.BAY).order, [], 'nothing told yet');
  const jump = (s) => { m.fightStart = m.tick - s * 60; };   // the clock on
  jump(136);
  play(host, room, phones, 3);
  assert.deepEqual(phones[0].last(S.BAY).order, m.water.order.slice(0, 2));
  const f0 = m.water.order[0], spot = BAY_WORLD.loot.find((l) => l.y < 2.6 && fieldAt(l.x, l.z) === f0);      // (on its lowest floor)
  put(m.fighters[0], spot.x, spot.y + 0.05, spot.z);
  const gate = BAY_WORLD.groups.find((g) => g.kind === 'gate' && g.a === f0).boxes[0];
  assert.equal(room.match.world.data[gate * 24 + 22], 1);
  jump(m.water.breakAt[f0] + 10);
  play(host, room, phones, 120);
  assert.equal(room.match.world.data[gate * 24 + 22], 0);
  assert.ok(m.fighters[0].depth > 1.4 && m.fighters[0].m.ruleSpeed === 0.4, `${m.fighters[0].depth} m deep`);
  assert.equal(m.fighters[0].hp, m.fighters[0].hpMax);
  play(host, room, phones, 150);
  assert.ok(m.fighters[0].hp < m.fighters[0].hpMax);
  assert.ok(phones[0].all(S.SNAPSHOT).some((s) => s.events.some((e) => e.kind === 3 && e.cause === 3)), 'he is told what hurts him');
  // in the last place, its water 2 m over the lowest floor: two stand there, one on the highest
  const heights = BAY_WORLD.loot.filter((l) => fieldAt(l.x, l.z) === m.water.order[8]).sort((a, b) => a.y - b.y), [low, top] = [heights[0], heights.at(-1)];
  assert.ok(top.y > low.y + 2);
  for (const [i, f] of m.fighters.entries()) if (f) { const at = i === 1 ? top : low; f.hp = f.hpMax; put(f, at.x, at.y + 0.05, at.z); }
  jump(m.water.breakAt[m.water.order[8]] + low.y * 10);
  for (let i = 0; i < 40 && m.phase === PHASE.FIGHT; i++) play(host, room, phones, 60);
  assert.equal(m.phase, PHASE.END, 'nobody waits for ever');
  assert.ok((m.tick - m.fightStart) / 60 < LAST_S - 60, 'the water ends it, not the clock');
  assert.equal(phones[1].last(S.RESULT).winner, 1, 'the last one dry');
});

test('no med kit in the water: none is begun in it, its bite stops one, and out of it nothing more is paid', () => {
  const x = fight(2), { m, phones, host, room } = x, f = m.fighters[0], f0 = m.water.order[0];
  const spot = BAY_WORLD.loot.find((l) => l.y < 2.6 && fieldAt(l.x, l.z) === f0);
  put(f, spot.x, spot.y + 0.05, spot.z);
  Object.assign(f, { medkits: 3, hp: 60 });
  let pressed = false;
  const heal = (ticks) => { pressed = false; play(host, room, phones, ticks, (ph) => (ph.welcome.you === 0 && !pressed ? ((pressed = true), { buttons: BTN.HEAL }) : {})); };
  const deep = (metres) => { m.fightStart = m.tick - Math.round((m.water.breakAt[f0] + (metres + f.m.body.y - 2) / 0.17) * 60); };
  heal(12);
  assert.ok(f.healing, 'on dry ground');
  deep(1);
  play(host, room, phones, 170);
  assert.ok(f.healing && f.medkits === 2, 'the water costs nothing yet');
  play(host, room, phones, 20);
  assert.ok(!f.healing, 'its first bite stops it');
  heal(12);
  assert.ok(!f.healing && f.medkits === 2, 'and none is begun in it');
  deep(0.3);
  play(host, room, phones, 2);
  const hp = f.hp;
  assert.ok(f.wet > 3 && f.depth > 0.1 && f.depth < 0.9, `${f.depth} m deep`);
  play(host, room, phones, 60);
  assert.equal(f.hp, hp, 'to the knees in it nothing is paid any more');
  heal(12);
  assert.ok(f.healing);
});

test('things: walked over and had, a gun changed only when asked for, dropped, never two for one', () => {
  const x = fight(3), { m, phones, host, room } = x, [a, b] = m.fighters, L = m.loot;
  const at = { x: 0, y: 8.05, z: 148 };                      // on the ring road, nothing lies there
  put(a, at.x, at.y, at.z);
  const sniper = L.put({ kind: KIND.GUN, gun: 5, ammo: 3, reserve: 5, ...at });
  play(host, room, phones, 8, () => ({ hand: 1 }));
  assert.deepEqual([a.gunId, a.current, a.weapons[0].ammo, a.weapons[0].reserve, L.things[sniper]], [5, 0, 3, 5, null]);
  const ar = L.put({ kind: KIND.GUN, gun: 0, ammo: 30, reserve: 30, ...at });
  L.put({ kind: KIND.ROUNDS, ...at });
  L.put({ kind: KIND.MEDKIT, count: 5, ...at });
  play(host, room, phones, 8, () => ({ hand: 1 }));
  assert.equal(a.gunId, 5, 'his own gun stays');
  assert.equal(a.weapons[0].reserve, 5 + 2 * WEAPONS[5].mag);
  assert.deepEqual([a.medkits, L.things.find((t) => t?.kind === KIND.MEDKIT && t.x === at.x && t.z === at.z).count], [3, 2]);
  phones[1].send({ type: C.TAKE, id: ar });
  assert.deepEqual([b.gunId, phones[1].last(S.ERROR).about], [255, C.TAKE], 'who does not stand there has nothing');
  // the second gun into the free hand, a third in place of the one he holds; which hand he holds is his to say
  const lies = (gun) => L.things.filter((t) => t?.gun === gun && Math.hypot(t.x - at.x, t.z - at.z) < 1).length;
  const holds = () => [a.gunId, a.side, a.current, phones[0].last(S.BAY).side];
  phones[0].send({ type: C.TAKE, id: ar });
  play(host, room, phones, 6, () => ({ hand: 1 }));
  assert.deepEqual(holds(), [5, 0, 0, 0]);
  play(host, room, phones, 6, () => ({ hand: 2 }));
  const ak = L.put({ kind: KIND.GUN, gun: 6, ammo: 11, reserve: 30, ...at });
  phones[0].send({ type: C.TAKE, id: ak });
  play(host, room, phones, 6, () => ({ hand: 2 }));
  assert.deepEqual([...holds(), a.weapons[2].ammo, lies(0), lies(5)], [5, 6, 2, 6, 11, 1, 0]);
  L.put({ kind: KIND.ROUNDS, ...at });
  play(host, room, phones, 40, () => ({ hand: 0 }));
  assert.deepEqual([...holds(), a.weapons[0].reserve, a.weapons[2].reserve], [5, 6, 0, 6, WEAPONS[5].reserve, 30 + 2 * WEAPONS[6].mag], 'a box fills both');
  assert.equal(phones[0].last(S.SNAPSHOT).me.sideReserve, 90);
  L.put({ kind: KIND.ROUNDS, ...at });
  play(host, room, phones, 8, () => ({ hand: 0 }));
  L.put({ kind: KIND.ROUNDS, ...at });
  play(host, room, phones, 8, () => ({ hand: 0 }));
  assert.equal(L.things.filter((t) => t?.kind === KIND.ROUNDS && t.x === at.x).length, 1, 'who carries all he can leaves it');
  phones[0].send({ type: C.DROP, what: 0 });
  play(host, room, phones, 8, () => ({ hand: 0 }));
  assert.deepEqual([...holds(), lies(5)], [6, 255, 0, 255, 1], 'the other one comes into the first hand');
  play(host, room, phones, 8, () => ({ hand: 2 }));
  assert.equal(a.current, 0, 'nothing is in the second');
  phones[0].send({ type: C.DROP, what: 0 });
  play(host, room, phones, 8, () => ({ hand: 0 }));
  assert.deepEqual([...holds(), lies(6)], [255, 255, 1, 255, 1]);
  put(a, at.x, at.y, at.z); put(b, at.x + 0.9, at.y, at.z);
  a.medkits = b.medkits = 0;
  L.put({ kind: KIND.MEDKIT, ...at });
  play(host, room, phones, 8, () => ({ hand: 1 }));
  assert.equal(a.medkits + b.medkits >= 1, true);
  phones[1].send({ type: C.DROP, what: 9 });
  assert.equal(phones[1].code, null, 'a word it does not know is no fault of the line');
});

test('a vest and a helmet: the better one is put on, the old one lies there, and a hit costs what they let through', () => {
  const x = fight(3), { m, phones, host, room } = x, [a, b] = m.fighters, L = m.loot, at = { x: 0, y: 8.05, z: 148 };
  put(a, at.x, at.y, at.z);
  const wears = () => [a.vestLevel, a.helmetLevel, phones[0].last(S.BAY).vest, phones[0].last(S.BAY).helmet];
  const hit = (zone) => { const was = a.hp; CB.takeDamage(m, a, 60, zone, b, CB.CAUSE.GUN); const cost = was - a.hp; a.hp = a.hpMax; return cost; };
  const bare = [hit(CB.ZONE.BODY), hit(CB.ZONE.HEAD)];
  const lay = (kind, count) => { L.put({ kind, count, ...at }); play(host, room, phones, 8); };
  const lies = (kind) => L.things.filter((t) => t?.kind === kind && Math.hypot(t.x - at.x, t.z - at.z) < 1).map((t) => t.count);
  lay(KIND.VEST, 1); lay(KIND.HELMET, 2);
  assert.deepEqual(wears(), [1, 2, 1, 2]);
  assert.deepEqual([a.vest, a.helmet], [0.18, ARMOUR.HELMET_REDUCTION], 'the shares the phone counts with');
  for (const [i, zone] of [CB.ZONE.BODY, CB.ZONE.HEAD].entries()) {
    const cost = hit(zone);
    assert.equal(cost, CB.hitPoints(60, zone, a.vest, a.helmet));
    assert.ok(cost <= bare[i]);
  }
  lay(KIND.HELMET, 1);
  assert.deepEqual([...wears(), ...lies(KIND.HELMET)], [1, 2, 1, 2, 1], 'nobody puts on a worse one');
  lay(KIND.VEST, 2);
  assert.deepEqual([...wears(), ...lies(KIND.VEST)], [2, 2, 2, 2, 1]);
  assert.equal(a.vest, ARMOUR.VEST_REDUCTION);
});

test('what lies there: each place\'s share, more of it and better in the middle and upstairs', () => {
  const n = new Array(7).fill(0), good = [0, 0];
  for (let seed = 1; seed <= 20; seed++) for (const t of new BayLoot(new CB.Rng(seed)).things) {
    n[t.kind]++;
    if (t.kind >= KIND.VEST) good[t.count - 1]++;
  }
  const keeps = BAY_WORLD.loot.filter((l) => l.worth === 3).length > 0 ? new Set(BAY_WORLD.loot.filter((l) => l.worth === 3).map((l) => fieldAt(l.x, l.z))).size : 0;
  assert.deepEqual(n.map((k) => k / 20), [32 + keeps, 60 + keeps, 30, 15, 15, 22, 22]);
  assert.ok(good[1] > 0.2 * (good[0] + good[1]) && good[1] < 0.6 * (good[0] + good[1]), `${good}`);
});

test('a phone learns of a man only when it could see him, the nearest ten, and of things only near by', () => {
  const x = start(20), { m, phones, host, room } = x, go = walker(room, { fights: true });
  let most = 0, least = 0, sent = 0;
  play(host, room, phones, LOOK_S * 60, () => ({}));
  for (let k = 0; k < 40; k++) {
    play(host, room, phones, 30, go);
    for (const ph of phones) {
      const s = ph.last(S.SNAPSHOT), me = m.fighters[ph.welcome.you].m.body;
      assert.ok(s.others.length <= CROWD);
      most = Math.max(most, s.others.length);
      for (const o of s.others) {
        sent++;
        assert.ok(Math.hypot(o.x / 64 - me.x, o.z / 64 - me.z) < SIGHT_M + 8, 'nobody from beyond where one sees');
        if (!room.losNow[ph.welcome.you * 20 + o.slot]) least++;
      }
      for (const t of ph.all(S.THINGS).slice(-1).flatMap((v) => v.here)) assert.ok(t.id < m.loot.things.length);
    }
  }
  assert.ok(sent > 0, 'they did meet');
  for (const ph of phones) for (const v of ph.all(S.THINGS)) assert.ok(v.here.length <= 40);
  const ph = phones[0], f = m.fighters[0];
  if (f.status === 0) {
    const mine = room.bay.known[0];
    for (const [id] of mine) { const t = m.loot.things[id]; if (t) assert.ok(Math.hypot(t.x - f.m.body.x, t.z - f.m.body.z) < THINGS_M + 14); }
  }
  assert.equal(ph.code, null);
  console.log(`    at most ${most} people in one snapshot; ${sent} sent, ${least} of them just out of sight`);
});

test('twenty in one village, all shooting: one phone gets at most 6 kB a second, and its snapshot is the same both ways written', () => {
  const x = fight(20), { m, phones, host, room } = x, at = village(38), bytes = new Array(20).fill(0);
  m.fighters.forEach((f, i) => {
    const p = at[Math.floor(i * at.length / 20)];
    put(f, p[0], p[1] + 0.1, p[2]);
    m._arm(f, { id: m.loot.put({ kind: KIND.GUN, gun: [0, 1, 7, 8][i % 4], x: 0, y: 0, z: 0 }), gun: [0, 1, 7, 8][i % 4], ammo: 30, reserve: 180 });
  });
  const go = walker(room, { sky: true, home: 40 });
  play(host, room, phones, 60, go);
  phones.forEach((ph, i) => { const got = ph.receive; ph.receive = function count(b) { bytes[i] += b.length; got.call(this, b); }; });
  let people = 0, n = 0, most = 0;
  for (let k = 0; k < 20; k++) {
    play(host, room, phones, 30, go);
    for (const ph of phones) { const o = ph.last(S.SNAPSHOT).others.length; people += o; n++; most = Math.max(most, o); }
  }
  const mean = bytes.reduce((a, b) => a + b, 0) / 20 / 10;
  assert.ok(people / n > 2, `they do see each other (${(people / n).toFixed(1)})`);
  assert.ok(mean <= 6000, `${mean} bytes a second`);
  room.snap.prepare(m);
  for (const p of room.slots) {
    const head = { events: [], queue: 3, ackSeq: 100 };
    assert.deepEqual(Buffer.from(room._snapshotBytes(p, room.tick, false, head)), Buffer.from(encodeServer(room._snapshotMsg(p, room.tick, false, head))));
  }
  console.log(`    a phone gets ${(mean / 1000).toFixed(2)} kB a second (the most ${(Math.max(...bytes) / 10000).toFixed(2)}), ${(people / n).toFixed(1)} people in its snapshots (at most ${most})`);
});

test('a frag, a boom and a wall far off are nothing to a phone; a wall that still stands is told when it comes near', () => {
  const x = fight(3), { m, phones, host, room } = x, [a, b, c] = m.fighters;
  put(a, 0, 8.05, 148); put(b, 6, 8.05, 148); put(c, 0, 8.05, -148);          // on the ring road, the third at its other end
  a.walls = 1; a.frags = 1;
  play(host, room, phones, 30, () => ({ hand: 1 }));
  const wall = (ph) => ph.all(S.SNAPSHOT).flatMap((s) => s.events).filter((e) => e.kind === 8).length;
  const flies = (ph) => ph.all(S.SNAPSHOT).flatMap((s) => s.events).filter((e) => e.kind === 6 || e.kind === 7).length;
  const press = (what) => play(host, room, phones, 1, (ph) => (ph === phones[0] ? { hand: 1, buttons: what, yaw: 0, pitch: 0.2 } : { hand: 1 }));
  press(1 << 7);
  play(host, room, phones, 40, () => ({ hand: 1 }));
  press(1 << 6);
  play(host, room, phones, 300, () => ({ hand: 1 }));
  assert.deepEqual([wall(phones[0]), wall(phones[1]), wall(phones[2])], [1, 1, 0]);
  assert.ok(flies(phones[1]) >= 2, 'thrown and gone off');
  assert.equal(flies(phones[2]), 0);
  put(c, 60, 8.05, 148);
  play(host, room, phones, 20, () => ({ hand: 1 }));
  assert.equal(wall(phones[2]), 1);
});

test('the new words both ways, and in a hall they are only "not now"', () => {
  for (const msg of [{ type: C.TAKE, id: 639 }, { type: C.DROP, what: 3 }]) assert.deepEqual(decodeClient(encodeClient(msg)), msg);
  const bay = { type: S.BAY, alive: 12, place: 0, kills: 2, side: 255, vest: 2, helmet: 0, order: [3, 8], places: [] };
  const things = { type: S.THINGS, gone: [{ id: 5 }], here: [{ id: 7, kind: 0, gun: 11, count: 5, x: q.pos16(-150), y: q.pos16(8), z: q.pos16(193.5) }] };
  for (const msg of [bay, things]) assert.deepEqual(decodeServer(encodeServer(msg)), msg);
  const [ph] = join(makeRoom().room, 2);
  for (const msg of [{ type: C.TAKE, id: 0 }, { type: C.DROP, what: 0 }]) {
    ph.send(msg);
    assert.deepEqual([ph.last(S.ERROR).code, ph.last(S.ERROR).about, ph.code], [3, msg.type, null]);
  }
});
