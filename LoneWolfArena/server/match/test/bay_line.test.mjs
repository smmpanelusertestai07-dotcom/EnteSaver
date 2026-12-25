// The line for the big map (src/core/matchmaker.js _formBay, host/mm.js bayStartOf): when a match begins, who is in it, what
// one hears for whom nobody came, and that a host which does not open that map knows nothing of all this.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { MM, Matchmaker, askOf } from '../src/core/matchmaker.js';
import { MODE, PROTO } from '../src/core/codec.js';
import { NUMBERS_V } from '../src/core/gen/weapons.js';
import { bayStartOf, openMapsOf } from '../src/host/mm.js';
import { configOf } from '../src/node/server.js';

const acc = (i) => i.toString(16).padStart(32, '0');

function line({ bay = { full: 12, least: 6, most: 20 }, open = [1, 3], full = false } = {}) {
  const host = { t: 1_000_000, rooms: 0, made: [], bay, open, now: () => host.t, roomId: (p) => `${p}${++host.rooms}`, code: () => '123456', make: (c) => host.made.push(c) };
  if (full) host.fits = () => !host.busy;
  const mm = new Matchmaker(host);
  const ask = (i, more = {}) => mm.ask(askOf({ account: acc(i), name: `p${i}`, q: `q${i}`, mode: MODE.BR, proto: PROTO, numbers: NUMBERS_V, maps: [1, 3], ...more }));
  return { host, mm, ask };
}

test('with twelve in the line it begins at once: one room on the big map, everybody alone', () => {
  const { host, ask } = line();
  for (let i = 1; i <= 11; i++) assert.equal(ask(i).wait, true);
  const last = ask(12);
  assert.equal(host.made.length, 1);
  const c = host.made[0];
  assert.deepEqual([c.mode, c.map, c.teams, c.maxPlayers, c.players.length], [MODE.BR, 3, 12, 12, 12]);
  assert.deepEqual(c.players.map((p) => p.team), c.players.map((p) => p.slot));
  assert.equal(last.map, 3);
  assert.equal(ask(1).room, last.room);
});

test('after a minute six are enough; five hear that too few came, each after his own minute, and are free again', () => {
  const x = line();
  for (let i = 1; i <= 6; i++) x.ask(i);
  for (let s = 5; s < 60; s += 5) { x.host.t += 5000; for (let i = 1; i <= 6; i++) assert.equal(x.ask(i).wait, true); }
  x.host.t += 5000;
  assert.equal(x.ask(1).mode, MODE.BR);
  assert.equal(x.host.made[0].players.length, 6);

  const y = line();
  for (let i = 1; i <= 4; i++) y.ask(i);
  y.host.t += 5000;
  for (let i = 1; i <= 5; i++) y.ask(i);                   // (the fifth comes five seconds later)
  for (let s = 10; s < 60; s += 5) { y.host.t += 5000; for (let i = 1; i <= 5; i++) assert.equal(y.ask(i).wait, true); }
  y.host.t += 5000;
  for (let i = 1; i <= 4; i++) assert.deepEqual(y.ask(i), { ok: false, err: 'few' });
  assert.equal(y.ask(5).waiting, 1, 'the fifth has not waited his minute');
  assert.equal(y.mm.where.size, 1);
  assert.equal(y.ask(1).wait, true, 'he may ask again');
  assert.equal(y.host.made.length, 0);
});

test('twenty at most, those who waited longest', () => {
  const { host, ask } = line({ full: true });
  host.busy = true;                                        // no room can be made for a while: the line grows
  for (let i = 1; i <= 25; i++) ask(i);
  assert.equal(host.made.length, 0);
  host.busy = false;
  ask(1);
  assert.deepEqual(host.made.map((c) => c.players.length), [20]);
  assert.deepEqual(host.made[0].players.map((p) => p.account).sort(), Array.from({ length: 20 }, (_, i) => acc(i + 1)).sort());
  assert.equal(ask(25).waiting, 5, 'the other five are the first of the next one');
});

test('a phone without the big map has no place in the line, nor has a group; a custom room is never on it', () => {
  const { host, ask } = line();
  assert.equal(ask(1, { maps: [1, 2] }).err, 'version');
  assert.equal(ask(1, { group: [acc(1), acc(2)] }).err, 'group');
  const code = ask(1, { mode: MODE.SOLO, code: 'new', rules: { map: 3 } }).code;
  ask(2, { mode: MODE.SOLO, code });
  ask(1, { mode: MODE.SOLO, code, start: true, rules: { map: 3 } });
  assert.deepEqual(host.made.map((c) => c.map), [1]);
});

test('a host that does not open it goes on as before', () => {
  const { host, ask } = line({ bay: null, open: [1] });
  for (let i = 1; i <= 12; i++) assert.equal(ask(i).wait, true);
  host.t += MM.BR_WAIT_MS;
  for (let i = 1; i <= 12; i++) ask(i);
  assert.notEqual(host.made[0]?.map, 3);
});

test('BAY_START: twelve and six, or the host\'s own two numbers; nothing without the map; a wrong one stops the host', () => {
  assert.deepEqual(bayStartOf(undefined, [1, 3]), { full: 12, least: 6, most: 20 });
  assert.deepEqual(bayStartOf('8, 4', [1, 3]), { full: 8, least: 4, most: 20 });
  assert.equal(bayStartOf('8,4', [1]), null);
  for (const bad of ['4,8', '21,6', '6', '6,1', 'a,b', '12;6']) assert.throws(() => bayStartOf(bad, [3]), /BAY_START/);
  assert.deepEqual(openMapsOf('1,3'), [1, 3]);
  assert.deepEqual(configOf({ MATCH_MAPS: '1,3', BAY_START: '8,4' }).bay, { full: 8, least: 4, most: 20 });
  assert.deepEqual(['bay' in configOf({}), 'bay' in configOf({ MATCH_MAPS: '1,2', BAY_START: '8,4' })], [false, false]);
});
