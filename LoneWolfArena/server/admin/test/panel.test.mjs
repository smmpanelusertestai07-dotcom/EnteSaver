// The panel's own script (ui/panel.js) against the server: every runtime setting has its place on
// SETTINGS with the server's own range, and the pages show each player's BOUGHT total, which a
// withdrawal needs (POST /v1/withdraw, the setting withdraw_min_bought).
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { SETTING_KEYS, INR_MAX, checkSetting } from '../../src/settings.js';

const js = readFileSync(new URL('../ui/panel.js', import.meta.url), 'utf8');

function groupedKeys() {
  const m = js.match(/const GROUPS = \[([\s\S]*?)\n  \];/);
  assert.ok(m, 'GROUPS was found in panel.js');
  return [...m[1].matchAll(/\['[A-Z ]+', \[([^\]]*)\]\]/g)].flatMap((g) => [...g[1].matchAll(/'([a-z_]+)'/g)].map((k) => k[1]));
}

test('SETTINGS lists every runtime setting of the server, once', () => {
  const keys = groupedKeys();
  assert.deepEqual([...keys].sort(), [...SETTING_KEYS].sort());
  assert.equal(new Set(keys).size, keys.length, 'no setting twice');
  for (const k of keys) assert.match(js, new RegExp(`\\n    ${k}: \\{[\\s\\S]*?title: '`), `${k} has its title and words`);
});

test("BUY BEFORE WITHDRAW takes the server's range, rupees, 0 = none", () => {
  const m = js.match(/withdraw_min_bought: \{([\s\S]*?)\n    \},/);
  assert.ok(m, 'withdraw_min_bought has its entry');
  assert.match(m[1], /type: 'int'/);
  assert.match(m[1], /min: 0,/);
  assert.match(m[1], new RegExp(`max: ${INR_MAX},`));
  assert.match(m[1], /unit: 'rupees'/);
  assert.match(m[1], /zero: '/);
  assert.equal(checkSetting('withdraw_min_bought', 0).ok, true);
  assert.equal(checkSetting('withdraw_min_bought', INR_MAX).ok, true);
  assert.equal(checkSetting('withdraw_min_bought', INR_MAX + 1).ok, false);
});

test('a withdrawal and a player page show what the player bought (bought_inr)', () => {
  assert.match(js, /Bought for \$\{rupees\(w\.bought_inr\)\}/, 'WITHDRAWALS: under the player');
  assert.match(js, /\['BOUGHT FOR', [^\n]*rupees\(a\.bought_inr\)/, "a player's DETAILS");
});
