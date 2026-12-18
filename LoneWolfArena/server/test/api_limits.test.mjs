// THE HIDDEN NUMBERS of wa-api's request limits (src/limits.js): the optional secret API_LIMITS sets
// RATE, RATE_WINDOW_S and NEW_ACCOUNTS_PER_IP; each key optional, a bad one keeps config.js's value
// and is named (never its value) in one log line.
import assert from 'node:assert/strict';
import { after, before, test } from 'node:test';
import { NEW_ACCOUNTS_PER_IP, RATE, RATE_WINDOW } from '../src/config.js';
import { API_DEFAULTS, apiLimits, apiLimitsOf } from '../src/limits.js';
import { MIN, Player, SEC, T0, clock, get, hello, makeEnv, makeKeys } from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(16);
});
after(() => clock.restore());

test('API_LIMITS missing or unreadable: config.js\'s numbers; in range: used (the window in seconds); else named and config.js\'s kept', () => {
  for (const t of [undefined, '']) assert.equal(apiLimitsOf(t), API_DEFAULTS);
  assert.deepEqual({ ...API_DEFAULTS }, { RATE, RATE_WINDOW, NEW_ACCOUNTS_PER_IP, ignored: [] });
  for (const t of ['{', '[]', '5']) assert.deepEqual([...apiLimitsOf(t).ignored], ['json']);
  assert.deepEqual({ ...apiLimitsOf(JSON.stringify({ RATE: 45, RATE_WINDOW_S: 30, NEW_ACCOUNTS_PER_IP: 12 })) }, { RATE: 45, RATE_WINDOW: 30 * SEC, NEW_ACCOUNTS_PER_IP: 12, ignored: [] });
  const bad = apiLimitsOf(JSON.stringify({ RATE: 19, RATE_WINDOW_S: 1.5, NEW_ACCOUNTS_PER_IP: 4, BURST: 9 }));
  assert.deepEqual({ ...bad }, { RATE, RATE_WINDOW, NEW_ACCOUNTS_PER_IP, ignored: ['RATE', 'RATE_WINDOW_S', 'NEW_ACCOUNTS_PER_IP', 'BURST'] });
  const lines = [];
  const was = console.error;
  console.error = (x) => lines.push(x);
  try {
    apiLimits({ API_LIMITS: '{"RATE": 7777777}' });
    apiLimits({ API_LIMITS: '{"RATE": 7777777}' });
  } finally {
    console.error = was;
  }
  assert.deepEqual(lines, ['wa-api: API_LIMITS: RATE not used (the code\'s own values instead)']);
});

test('API_LIMITS RATE and RATE_WINDOW_S: the 21st call within 30 s is 429 "slow" with RATE 20; the next window lets it through', async () => {
  clock.set(T0);
  const env = makeEnv({ API_LIMITS: JSON.stringify({ RATE: 20, RATE_WINDOW_S: 30 }) });
  const p = new Player('HID');
  assert.equal((await hello(env, p)).status, 200); // call 1
  for (let i = 2; i <= 20; i++) assert.equal((await get(env, p, '/v1/me')).status, 200, `call ${i}`);
  const r = await get(env, p, '/v1/me');
  assert.deepEqual([r.status, r.body.err], [429, 'slow']);
  clock.add(30 * SEC);
  assert.equal((await get(env, p, '/v1/me')).status, 200);
  clock.set(T0);
});

test('API_LIMITS NEW_ACCOUNTS_PER_IP: 5 new accounts an IST day from one IP, then 429 "accounts"; without the secret it is config.js\'s', async () => {
  clock.set(T0);
  const env = makeEnv({ API_LIMITS: JSON.stringify({ NEW_ACCOUNTS_PER_IP: 5 }) });
  const ip = '100.64.9.9';
  for (let i = 0; i < 5; i++) assert.equal((await hello(env, new Player(`N${i}`, { ip }))).status, 200);
  const r = await hello(env, new Player('N5', { ip }));
  assert.deepEqual([r.status, r.body.err], [429, 'accounts']);
  const plain = makeEnv();
  for (let i = 0; i < 6; i++) assert.equal((await hello(plain, new Player(`O${i}`, { ip }))).status, 200, 'public 20');
  clock.add(MIN);
  clock.set(T0);
});
