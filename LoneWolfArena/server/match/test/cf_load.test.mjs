// The measurement of the cloud host's rooms (cf_load.mjs) kept working: a short one of two 2 v 2 at once, on the runtime
// Cloudflare uses, to their end.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { MODE } from '../src/core/codec.js';
import { configOf, measure, told } from './cf_load.mjs';

test('its rooms: 2 a 1 v 1, 4 a 2 v 2, 8 a 4 v 4, any other number as many sides', () => {
  const of = (n) => {
    const { mode, teams, maxPlayers, players } = configOf(n, 'x');
    return [mode, teams, maxPlayers, players.map((p) => p.team).join('')];
  };
  assert.deepEqual([2, 4, 8, 5].map(of), [[MODE.SOLO, 2, 2, '01'], [MODE.DUO, 2, 4, '0101'], [MODE.SQUAD, 2, 8, '01010101'], [MODE.BR, 5, 5, '01234']]);
});

test('two rooms of 2 v 2 in one workerd: the thread, the memory, the messages, the time', { timeout: 900000 }, async () => {
  const r = await measure(4, { rooms: 2, seconds: 3, warm: 1 });
  assert.deepEqual([r.rooms, r.players, r.kicks, r.ticks.length], [2, 4, 0, 2]);
  assert.ok(r.in > 0 && r.out > 0 && r.gapMs.max > 0, JSON.stringify(r));
  assert.ok(r.heap0 > 1e5 && r.heap[0] > r.heap0 && r.heap[1] < 128 * 1048576, `heap ${r.heap0}, ${r.heap}`);
  assert.ok(r.msPerTick > 0 && r.cpu > 0 && r.cpu <= 1.01 && r.stepped > 0 && r.stepped < 1.1, `${r.msPerTick} ${r.cpu} ${r.stepped}`);
  assert.match(told(r), /^2 rooms of 4, .*\n {2}the thread: .*\n {2}memory: .*\n {2}messages: .*\n {2}on time: .*$/);
});
