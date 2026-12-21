// THE INBOX: the money tests three ways. npm test runs every file with the setting notes off (its
// default); this file runs the money tests again in a child `node --test`, once with notes on
// (WA_NOTES=on: every hook writes its notes inside the coin moves) and once with notes off and
// migration 0018's tables dropped (WA_NOTES=gone: the code before the migration is applied).
// test/helpers.mjs makeEnv obeys WA_NOTES. Every test must pass each way: no hook moved a result
// the code reads by index, a note never fails a coin move, and off needs none of the tables.
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import { test } from 'node:test';

const ROOT = fileURLToPath(new URL('..', import.meta.url));
export const MONEY_TESTS = Object.freeze([
  'test/money.test.mjs', 'test/money_auto.test.mjs', 'test/buy.test.mjs', 'test/deposits.test.mjs', 'test/gift.test.mjs',
  'test/withdraw.test.mjs', 'test/withdraw_auto.test.mjs', 'test/settle.test.mjs', 'test/rooms_auto.test.mjs', 'test/wallet.test.mjs',
  'test/bought.test.mjs', 'test/bonus.test.mjs', 'test/orders_by_hand.test.mjs', 'test/owner_rules.test.mjs', 'test/lobby.test.mjs',
  'test/match.test.mjs',
  'admin/test/withdrawals.test.mjs', 'admin/test/users.test.mjs', 'admin/test/bonus.test.mjs', 'admin/test/rooms.test.mjs',
  'admin/test/credit_order.test.mjs', 'admin/test/books.test.mjs', 'admin/test/mint.test.mjs', 'admin/test/notify_hooks.test.mjs',
]);

for (const mode of ['on', 'gone']) {
  test(`the money tests with WA_NOTES=${mode}: every one passes`, { timeout: 20 * 60 * 1000 }, () => {
    const r = spawnSync(process.execPath, ['--disable-warning=ExperimentalWarning', '--test', '--test-reporter=tap', ...MONEY_TESTS], {
      cwd: ROOT,
      // (NODE_TEST_CONTEXT, set for this file by the runner, would make the child report to it)
      env: { ...Object.fromEntries(Object.entries(process.env).filter(([k]) => k !== 'NODE_TEST_CONTEXT')), WA_NOTES: mode },
      encoding: 'utf8',
      maxBuffer: 256 * 1024 * 1024,
    });
    const failed = r.stdout.split('\n').filter((l) => /^\s*not ok /.test(l));
    assert.deepEqual(failed, [], `WA_NOTES=${mode}: failing tests`);
    assert.equal(r.status, 0, `WA_NOTES=${mode}: exit ${r.status} ${r.stderr.slice(-2000)}`);
    const pass = Number(/^# pass (\d+)$/m.exec(r.stdout)?.[1] ?? 0);
    assert.ok(pass >= 300, `WA_NOTES=${mode}: ${pass} tests passed`);
  });
}
