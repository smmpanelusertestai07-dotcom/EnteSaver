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

// Java's inner classes ("$") and names in any script: Android's own exceptions among them.
const BAD_TOKEN = 'android.view.WindowManager$BadTokenException: Unable to add window -- token android.os.BinderProxy@5d4a1b2 is not valid; is your activity running?';
const NOT_FOUND = 'android.content.res.Resources$NotFoundException: String resource ID #0x0';

test('isExceptionLine: a type with "$" (an inner class) or letters of any script is a type too; a frame naming such a type stays', () => {
  const lines = [
    BAD_TOKEN, NOT_FOUND, `  ${NOT_FOUND}`, 'com.example.game.Outer$Inner$1: the player Asha typed 98765', '$Proxy12: Asha',
    'com.example.spiel.Spielfehler\u00df: Asha', 'com.example.\u043e\u0448\u0438\u0431\u043a\u0430.\u0418\u0433\u0440\u0430: Asha',
    'com.example.\u0939\u093f\u0902\u0926\u0940Error: Asha', 'com.example.Cafe\u0301Error: Asha',
  ];
  for (const l of lines) assert.equal(isExceptionLine(l), true, l);
  const frames = [
    'at android.view.ViewRootImpl.setView(ViewRootImpl.java:1093)', 'android.view.WindowManager$BadTokenException.<init>(WindowManager.java:44)',
    'at com.example.game.Outer$Inner$1.run(Outer.java:12)', 'com.example.game.Outer$Inner.run (Outer.java:12)',
    'at com.example.Foo$$ExternalSyntheticLambda0.run(D8$$SyntheticClass:0)', 'WolfArena.Game.Arena$Round:Next ()', '... 12 more',
  ];
  for (const f of frames) assert.equal(isExceptionLine(f), false, f);
});

test('Android\'s inner-class exception lines are dropped, the code frames around them kept, through the Worker too', async () => {
  const frames = [BAD_TOKEN, 'at android.view.ViewRootImpl.setView(ViewRootImpl.java:1093)', NOT_FOUND, 'at android.app.Activity.getString(Activity.java:812)'];
  const kept = ['at android.view.ViewRootImpl.setView(ViewRootImpl.java:1093)', 'at android.app.Activity.getString(Activity.java:812)'];
  const r = reportOf(report({ frames }));
  assert.deepEqual([r.frames, r.top], [kept, kept[0]]);
  const env = diagEnv();
  const res = await send(env, report({ frames }), { now: T });
  assert.deepEqual([res.status, res.body.kept], [200, true]);
  assert.deepEqual(JSON.parse(rows(env, 'crash_samples')[0].frames), kept);
  assert.equal(rows(env, 'crash_groups')[0].top, kept[0]);
  const dump = JSON.stringify([rows(env, 'crash_samples'), rows(env, 'crash_groups')]);
  for (const part of ['BadTokenException', 'BinderProxy', 'NotFoundException', '#0x0']) assert.ok(!dump.includes(part), `nothing of the lines: ${part}`);
});
