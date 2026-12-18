// D5: wa-diag drops a frame that is an exception's line (its message can hold anything, and frames
// get only the code rules of the scrub): never stored, the code frames kept in their order.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { isExceptionLine, reportOf } from '../src/diag.js';
import { diagEnv, report, rows, send } from './helpers.mjs';

const T = Date.UTC(2026, 11, 18, 6, 0, 0);

test('isExceptionLine: "Type: message", "Caused by:", "--->", "--- End ...", "Rethrow as"; never a place in the code', () => {
  const lines = [
    'NullReferenceException: Object reference not set to an instance of an object',
    'System.InvalidOperationException: the player Asha typed 98765', 'Caused by: java.lang.IllegalStateException: x',
    '---> System.Exception: inner', '--- End of stack trace from previous location ---', 'Rethrow as Exception: y',
    'Exception:', '  KeyNotFoundException: The given key was not present', 'java.lang.RuntimeException: Unable to start',
  ];
  for (const l of lines) assert.equal(isExceptionLine(l), true, l);
  const frames = [
    'WolfArena.Game.Arena.NextRound', 'UnityEngine.Debug:LogException(Exception)', 'Ns.Class.Method () (at Assets/Scripts/X.cs:12)',
    'at com.unity3d.player.UnityPlayer.nativeRender(Native Method)', 'at java.lang.Thread.run(Thread.java:1012)',
    '#00 pc 000000000004f4c4 /system/lib64/libc.so (abort+164) (BuildId: 8d9a2c)', 'Ns.Class.<Run>b__3_0',
    'System.Collections.Generic.Dictionary`2[TKey,TValue].get_Item (TKey key)', '<app>/x.cs', 'Ns.Outer+Inner.Run () [0x00012] in <abc>:0',
  ];
  for (const f of frames) assert.equal(isExceptionLine(f), false, f);
});

test('a report keeps only its code frames, in order; top is the first of them; only exception lines: no frames, no top', () => {
  const r = reportOf(report({
    frames: ['NullReferenceException: the name Asha 98765', 'WolfArena.Game.Arena.NextRound', 'Caused by: x: y', 'WolfArena.Game.Arena.Update'],
  }));
  assert.deepEqual(r.frames, ['WolfArena.Game.Arena.NextRound', 'WolfArena.Game.Arena.Update']);
  assert.equal(r.top, 'WolfArena.Game.Arena.NextRound');
  const only = reportOf(report({ frames: ['KeyNotFoundException: key 1234', '--- End of inner exception stack trace ---'] }));
  assert.deepEqual([only.frames, only.top], [[], '']);
  assert.deepEqual(reportOf(report()).frames, ['WolfArena.Game.Arena.NextRound', 'WolfArena.Game.Arena.Update'], 'the game\'s own frames as before');
});

test('through the Worker: nothing of an exception line among the frames is stored', async () => {
  const env = diagEnv();
  const res = await send(env, report({ frames: ['InvalidOperationException: player Asha', 'WolfArena.A.B'] }), { now: T });
  assert.equal(res.status, 200);
  assert.equal(res.body.kept, true);
  const samples = rows(env, 'crash_samples');
  assert.equal(samples.length, 1);
  assert.deepEqual(JSON.parse(samples[0].frames), ['WolfArena.A.B']);
  assert.equal(rows(env, 'crash_groups')[0].top, 'WolfArena.A.B');
  const dump = JSON.stringify([samples, rows(env, 'crash_groups')]);
  assert.ok(!dump.includes('Asha') && !dump.includes('InvalidOperationException'), 'no part of the line');
});
