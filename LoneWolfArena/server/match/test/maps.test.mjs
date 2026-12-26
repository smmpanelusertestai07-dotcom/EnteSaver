// THE MAP OF A MATCH (src/core/maps.js, matchmaker.js, rules.js MAPS): the maps this server has, the
// ones a phone's ask says it has (maps; none: the first arena alone), the map a room gets (the
// first of its mode's list that every phone in it has), where its players read it (the seat's map,
// WELCOME's map), and that the room then plays there: its spawns, its walls, its safe zone.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { Matchmaker, askOf } from '../src/core/matchmaker.js';
import { FIRST_MAP, MAPS_MAX, MAPS_OF_MODE, mapFor } from '../src/core/maps.js';
import { MAPS } from '../src/core/rules.js';
import { MODE, PROTO, S } from '../src/core/codec.js';
import { NUMBERS_V } from '../src/core/gen/weapons.js';
import { MatchRoom } from '../src/core/room.js';
import { stepsOf } from '../src/core/steps.js';
import { HostMatchmaker, openMapsOf } from '../src/host/mm.js';
import { FakeHost, Phone, claims } from './room_harness.mjs';

const acc = (i) => i.toString(16).padStart(32, '0');
const box = (cx, cy, cz, hx, hy, hz) => ({ c: [cx, cy, cz], h: [hx, hy, hz], ax: [1, 0, 0], ay: [0, 1, 0], az: [0, 0, 1] });

// another map for the tests: a yard 60 m by 30 m with one wall in its middle, its spawns at the short sides
const YARD = 250;
MAPS[YARD] = {
  boxes: [box(0, -0.5, 0, 40, 0.5, 40), box(0, 1.5, 0, 2, 1.5, 2)],
  barriers: [box(-26, 2, 0, 0.15, 2, 3), box(26, 2, 0, 0.15, 2, 3)],
  map_rect: [-30, -15, 60, 30],
  spawn_a: [-28, 0, 1], spawn_a_yaw: -Math.PI / 2,
  spawn_b: [28, 0, -1], spawn_b_yaw: Math.PI / 2,
  zone_center: [0, 0, 0], zone_start_radius: 40,
  constants: { HX: 30, HZ: 15 }, obstacles: [[-2, -2, 4, 4]],
};
after(() => { delete MAPS[YARD]; });

/** A matchmaker whose host's list says `maps` ({mode: [map, ...]}; open: what a custom room may pick), and one account's ask of it. */
function setup(maps, open) {
  const host = { t: 1_000_000, rooms: 0, made: [], maps, open };
  host.now = () => host.t;
  host.roomId = (prefix) => `${prefix}${++host.rooms}`;
  host.code = () => String(100000 + host.rooms + host.made.length);
  host.make = (c) => host.made.push(c);
  const mm = new Matchmaker(host);
  const ask = (i, extra = {}) => {
    const a = askOf({ account: acc(i), name: `p${i}`, q: `q${i}`, mode: MODE.SOLO, proto: PROTO, numbers: NUMBERS_V, ...extra });
    assert.ok(a, `ask ${i} is well formed`);
    return mm.ask(a);
  };
  return { host, mm, ask };
}

test('every mode has its list, of maps this server has', () => {
  assert.equal(MAPS[FIRST_MAP].map_name, 'CARGO CAGE');
  assert.deepEqual(Object.keys(MAPS_OF_MODE).map(Number).sort(), Object.values(MODE).sort());
  for (const list of Object.values(MAPS_OF_MODE)) {
    assert.ok(list.length >= 1);
    for (const id of list) assert.ok(MAPS[id], `map ${id}`);
  }
});

test('every map this server has goes with the low steps round its pallets', () => {
  for (const [id, map] of Object.entries(MAPS)) if (Number(id) !== YARD) assert.deepEqual(map.steps, stepsOf(map.boxes), `map ${id}`);
});

test('askOf: an ask says which maps its phone has; none: the first arena alone', () => {
  const good = { account: acc(1), q: 'abc', mode: 1, proto: PROTO, numbers: NUMBERS_V };
  assert.deepEqual(askOf(good).maps, [1]);
  assert.deepEqual(askOf({ ...good, maps: [1, 2] }).maps, [1, 2]);
  assert.deepEqual(askOf({ ...good, maps: [2, 2, 1] }).maps, [2, 1]);
  assert.equal(askOf({ ...good, maps: [...Array(MAPS_MAX).keys()].map((k) => k + 1) }).maps.length, MAPS_MAX);
  for (const maps of ['1', 1, {}, [0], [256], [1.5], ['1'], [null], [...Array(MAPS_MAX + 1).keys()].map((k) => k + 1)]) {
    assert.equal(askOf({ ...good, maps }), null, JSON.stringify(maps));
  }
});

test('mapFor: the first of the list that every phone has; else the first arena', () => {
  assert.equal(mapFor([YARD, 1], [[1, YARD], [YARD, 1]]), YARD);
  assert.equal(mapFor([1, YARD], [[1, YARD], [YARD, 1]]), 1);
  assert.equal(mapFor([YARD, 1], [[1, YARD], [1]]), 1, 'one phone without it');
  assert.equal(mapFor([YARD], [[1, YARD], [1]]), 1, 'the first arena, listed or not');
  assert.equal(mapFor([], [[1]]), 1);
  assert.equal(mapFor(undefined, [[1]]), 1);
});

test('a quick match plays the first map of its mode\'s list that every phone in it has, and each seat names it', () => {
  const { host, ask } = setup({ [MODE.SOLO]: [YARD, 1], [MODE.DUO]: [1, YARD] });
  const have = { maps: [1, YARD] };
  ask(1, have);
  const b = ask(2, have);
  assert.equal(host.made[0].map, YARD);
  assert.deepEqual([b.map, ask(1, have).map, ask(2, have).map], [YARD, YARD, YARD], 'the seat, asked again too');

  // a phone that says nothing has the first arena alone: the match is played there, and its answers are what they were
  ask(3);
  const d = ask(4, have);
  assert.equal(host.made[1].map, 1);
  assert.deepEqual([Object.keys(d), Object.keys(ask(3))], [['ok', 'room', 'slot', 'team', 'mode', 'vs'], ['ok', 'room', 'slot', 'team', 'mode', 'vs']]);

  // each mode has its own list
  for (const i of [5, 6, 7]) ask(i, { ...have, mode: MODE.DUO });
  assert.equal('map' in ask(8, { ...have, mode: MODE.DUO }), false);
  assert.equal(host.made[2].map, 1);
  for (const i of [11, 12, 13, 14, 15, 16, 17, 18]) ask(i, { ...have, mode: MODE.SQUAD });
  assert.equal(host.made[3].map, 1, 'a mode the host\'s list does not name: the code\'s own list');
});

test('a custom room plays on a map every member\'s phone has', () => {
  const { host, ask } = setup({ [MODE.SOLO]: [YARD, 1] });
  const code = ask(1, { code: 'new', mode: 0, maps: [1, YARD] }).code;
  ask(2, { code, mode: 0, team: 1, maps: [1, YARD] });
  const s = ask(1, { code, mode: 0, start: true, maps: [1, YARD] });
  assert.deepEqual([host.made[0].map, s.map, ask(2, { code, maps: [1, YARD] }).map], [YARD, YARD, YARD]);
  const next = ask(3, { code: 'new', mode: 0, maps: [1, YARD] }).code;
  ask(4, { code: next, mode: 0, team: 1 });
  assert.equal('map' in ask(3, { code: next, mode: 0, start: true, maps: [1, YARD] }), false);
  assert.equal(host.made[1].map, 1);
});

test('a custom room is played on the map its host picked: when it is open here and every phone has it', () => {
  const start = (open, pick, first, second) => {
    const { host, ask } = setup(undefined, open);
    const code = ask(1, { code: 'new', mode: 0, maps: first, rules: { rounds: 3, map: pick } }).code;
    ask(2, { code, mode: 0, team: 1, maps: second });
    ask(1, { code, mode: 0, start: true, maps: first });
    return host.made[0].map;
  };
  const both = [1, YARD];
  assert.equal(start([1, YARD], YARD, both, both), YARD, 'picked, open, and on both phones');
  assert.equal(start(undefined, YARD, both, both), 1, 'a host that opens no other: the first arena');
  assert.equal(start([1], YARD, both, both), 1);
  assert.equal(start([1, YARD], YARD, both, undefined), 1, 'an older phone in the room: the arena both have');
  assert.equal(start([1, YARD], undefined, both, both), 1, 'nothing picked: the mode\'s own list');
  assert.equal(start([1, YARD], 77, both, both), 1, 'a map nobody has');
});

test('MATCH_MAPS: the numbers of this server\'s maps, the first arena always; anything else stops the host', () => {
  assert.deepEqual([openMapsOf(undefined), openMapsOf(''), openMapsOf('1'), openMapsOf('2'), openMapsOf('1, 2')], [[1], [1], [1], [1, 2], [1, 2]]);
  for (const bad of ['0', '77', '1,', 'two', '1;2', '-1', '1.5', 'constructor']) assert.throws(() => openMapsOf(bad), /^Error: MATCH_MAPS: /, bad);
});

test('a paid room keeps the map it was made on; a phone without it updates first', () => {
  const { host, ask } = setup({ [MODE.SOLO]: [YARD, 1] });
  const paid = { room: 't-0000000000000001-00000000000000aa', roster: [{ account: acc(1), team: 0 }, { account: acc(2), team: 1 }] };
  const a = ask(1, { mode: 0, paid, maps: [1, YARD] });
  assert.deepEqual([host.made[0].map, a.map], [YARD, YARD]);
  assert.deepEqual(ask(2, { mode: 0, paid }), { ok: false, err: 'version' });
  assert.equal(ask(2, { mode: 0, paid, maps: [1, YARD] }).map, YARD);
  assert.equal(host.made.length, 1);
  // the first to ask has the first arena alone: the room is there, for the other too
  const other = { ...paid, room: 't-0000000000000002-00000000000000aa' };
  assert.equal('map' in ask(1, { mode: 0, paid: other }), false);
  assert.equal('map' in ask(2, { mode: 0, paid: other, maps: [1, YARD] }), false);
  assert.equal(host.made[1].map, 1);
});

test('the hosts\' matchmaker takes its lists from its host', async () => {
  const made = [];
  const mm = new HostMatchmaker(async (c) => (made.push(c), true), () => 1e6, { maps: { [MODE.SOLO]: [YARD, 1] } });
  const ask = (i) => mm.ask({ account: acc(i), q: `q${i}`, mode: MODE.SOLO, proto: PROTO, numbers: NUMBERS_V, maps: [1, YARD] });
  await ask(1);
  assert.equal((await ask(2)).map, YARD);
  assert.equal(made[0].map, YARD);
});

test('a room plays on the map it is made with: WELCOME names it, and its spawns, barriers and safe zone are that map\'s', () => {
  const tickets = { t0: claims(0), t1: claims(1) };
  const host = new FakeHost({ tickets });
  const config = { id: 'room-1', mode: MODE.SOLO, map: YARD, teams: 2, maxPlayers: 2, players: [0, 1].map((s) => ({ slot: s, team: s, account: `acct-${s}` })), rules: null };
  const room = new MatchRoom(host, config);
  room.start();
  const phones = [0, 1].map(() => new Phone(room));
  phones.forEach((p, s) => p.hello(`t${s}`));
  for (const p of phones) assert.equal(p.last(S.WELCOME).map, YARD);
  host.advance(20000);
  assert.deepEqual(room.match.fighters.map((f) => [f.m.body.x, f.m.body.z].map(Math.round)), [[-28, 1], [28, -1]], 'at this map\'s spawns');
  assert.deepEqual([room.match.world.boxCount, room.match.world.barrierCount], [2, 2], 'among its boxes');
  // the last circle inside this hall (HX 30, HZ 15), off its one wall
  const far = [0, 0], z = { x: 0, z: 0 };
  for (let r = 1; r <= 400; r++) {
    room.match._zoneFinal(z);
    assert.ok(Math.abs(z.x) <= 30 && Math.abs(z.z) <= 15, `${z.x}, ${z.z}`);
    assert.ok(Math.abs(z.x) >= 3 || Math.abs(z.z) >= 3, `off the wall: ${z.x}, ${z.z}`);
    far[0] = Math.max(far[0], Math.abs(z.x));
    far[1] = Math.max(far[1], Math.abs(z.z));
  }
  assert.ok(far[0] > 22, `as far as this hall goes: ${far[0]}`);
  assert.throws(() => new MatchRoom(new FakeHost({ tickets }), { ...config, map: 249 }), /no map 249/);
});
