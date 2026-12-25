// The load test of the big map (match/load/bay.mjs) goes from its start to its end: rooms on the real Node host, walkers over
// real sockets, nobody turned away, and the numbers it prints are there. (How fast this machine is, is no matter of this test.)
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { run } from '../load/bay.mjs';

test('two small rooms of walkers play to the end of the window', async () => {
  const r = await run({ rooms: 2, people: 4, seconds: 3, warm: 0 });
  assert.equal(r.live, 8);
  assert.ok(r.ticks > 0 && r.cpu > 0 && r.rss > 0 && r.down.mean > 0 && r.up > 0);
});
