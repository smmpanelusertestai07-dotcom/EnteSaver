// ../CLOUDFLARE.txt says in numbers what the code does: how many matches a day, what each costs, what the
// account has and what this world takes of it. They are compared here, so that neither changes alone.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { test } from 'node:test';
import { DAILY_COINS, START_COINS } from '../../src/config.js';
import { GATEWAY_KEY, MONEY_TEST_SETTINGS } from '../cf_build.mjs';
import { CALLS_A_MINUTE } from '../cf_count.js';
import { ALLOWANCE, SHARE, SIZES, matchCost, usedOf } from '../cf_day.js';
import { ROBOT } from '../cf_operator.js';
import { ROOM, callsOf, free, hold, run } from '../cloudflare.mjs';
import { SERVER } from '../world.mjs';

const read = (f) => readFileSync(join(SERVER, 'world', f), 'utf8');
const text = read('CLOUDFLARE.txt');
const lines = text.split('\n').map((l) => l.trim().replace(/ {2,}/g, '|'));
const number = (n) => Math.floor(n).toLocaleString('en-US');

test('the table: what a match costs, what the account has, what this world takes, and how many matches that is', () => {
  const cost = (u, ratio = 1) => SIZES.map((s) => number(usedOf(matchCost(s), ratio)[u]));
  const row = (name, u, ratio) => [name, ...cost(u, ratio), number(ALLOWANCE[u]), number(ALLOWANCE[u] * SHARE / 100)].join('|');
  for (const [name, u, ratio] of [
    ['requests of Workers', 'requests'], ['requests of their objects', 'objects'], ['the same, twenty messages one', 'objects', 20], ['GB-seconds of the objects', 'gbs'], ['rows read by the objects', 'shelfRead'],
    ['rows written by the objects', 'shelfWritten'], ['rows read in databases', 'dbRead'], ['rows written in databases', 'dbWritten'],
  ]) assert.ok(lines.includes(row(name, u, ratio)), row(name, u, ratio));
  const day = (ratio) => SIZES.map((s) => Math.min(...Object.keys(ALLOWANCE).map((u) => Math.floor(ALLOWANCE[u] * SHARE / 100 / usedOf(matchCost(s), ratio)[u]))));
  assert.ok(lines.includes(['MATCHES A DAY, strict', ...day(1)].join('|')), String(day(1)));
  assert.ok(lines.includes(['MATCHES A DAY, twenty as one', ...day(20)].join('|')), String(day(20)));
  const flat = text.replace(/\s+/g, ' ');
  assert.ok(flat.includes(`stops itself at ${SHARE} per cent of each part, and the live game has the other ${100 - SHARE}`));
  assert.ok(flat.includes(`${day(20)[0]}, or ${day(20)[1]} of 2 v 2, or ${day(20)[2]} SQUAD matches`));
  const least = Math.ceil(usedOf(matchCost(SIZES[0]), 1).objects / ALLOWANCE.objects * 100);
  assert.ok(flat.includes(`--share <${least} to ${SHARE}> makes the part smaller (below ${least} not one match has room`));
});

test('the limits an account has, and how long a run is waited for', () => {
  const flat = text.replace(/\s+/g, ' ');
  for (const n of [`${number(ALLOWANCE.requests)} requests of Workers`, `${number(ALLOWANCE.objects)} requests of Durable Objects`, `${number(ALLOWANCE.gbs)} GB-seconds`, `${ROOM.workers} Workers`, `${ROOM.databases} databases`]) assert.ok(flat.includes(n), n);
  const [, seconds] = / - (\d+) RETURNING v$/.exec(hold('0'.repeat(16)));
  assert.ok(flat.includes(`remembers for ${seconds / 60} minutes that somebody is at work`));
  assert.ok(free('0'.repeat(16)).includes("k = 'run'"));
});

test('money for a test: the numbers of the text are those of the settings, and its words those of the robot', () => {
  const flat = text.replace(/\s+/g, ' ');
  const s = MONEY_TEST_SETTINGS;
  for (const words of [
    `Test coins: ${START_COINS} for every new account and ${DAILY_COINS} a day, and ${START_COINS} once`, `Paid rooms by code from ${Math.min(...s.fees)} coins`, `Withdrawals, from ${Math.min(...s.withdraw_amounts)} diamonds`,
    `one for ${ROBOT.least} to ${ROBOT.most} players begins, one free, the next with an entry of ${ROBOT.entry} coins`, ROBOT.note, GATEWAY_KEY,
  ]) assert.ok(flat.includes(words), words);
  assert.deepEqual([ROBOT.apart, ROBOT.first, ROBOT.ahead, ROBOT.waits], [600000, 600000, 3, 60000]);
  assert.ok(flat.includes(`has not begun ${ROBOT.gone / 60000} minutes after its start`));
  assert.ok(flat.includes(`One caller has ${CALLS_A_MINUTE} requests a minute and gets 429`));
  // (the lines of the check that the text names are those it says)
  const [, named] = /Those about money: (.*?)\. In all of them/.exec(flat);
  const check = read('check.mjs');
  const quoted = [...named.matchAll(/"([^"]+)"/g)].map((m) => m[1]);
  assert.equal(quoted.length, 8);
  for (const words of quoted) assert.ok(check.includes(`'${words}`), words);
  assert.ok(readFileSync(join(SERVER, 'src/pay.js'), 'utf8').includes('TranzUPI made no order'));
  assert.deepEqual(s.packs.map((p) => `${p.coins} for ${Number(p.inr)}`), ['1 for 1', '10 for 10']);
});

test('every command the text shows is one of the tool\'s, and every one of the tool\'s is shown, in the README too', async () => {
  const said = [];
  assert.equal(await run([], { say: (l) => said.push(l) }), 2);
  const all = /usage: node world\/cloudflare\.mjs ([a-z| ]+)/.exec(said.join('\n'))[1].split('|').map((s) => s.trim());
  assert.deepEqual([...new Set([...text.matchAll(/node world\/cloudflare\.mjs ([a-z]+)/g)].map((m) => m[1]))].sort(), [...all].sort());
  const readme = read('README.txt');
  const [, part] = /node world\/cloudflare\.mjs (usage[^.]*)\./.exec(readme);
  assert.deepEqual(part.split('|').map((s) => s.trim().split(' ')[0]).sort(), [...all].sort());
  for (const f of ['cloudflare.mjs', 'CLOUDFLARE.txt', 'cf_front.js', 'cf_api.js', 'cf_relay.js', 'cf_match.js', 'cf_day.js', 'cf_count.js', 'cf_build.mjs', 'cf_edge.mjs', 'cf_operator.js']) assert.ok(readme.includes(f), f);
  assert.ok(callsOf({ account: '0'.repeat(32) }).length > 5);
});

test('where the numbers come from is said, and nothing of a real account stands in the text', () => {
  const from = [...text.matchAll(/https?:\/\/[^\s)<]+/g)].map((m) => m[0]).filter((u) => u !== 'https://');
  assert.ok(from.filter((u) => u.startsWith('https://developers.cloudflare.com/')).length >= 8, from.join('\n'));
  for (const u of from) assert.match(u, /^https:\/\/(?:developers\.cloudflare\.com|where\.durableobjects\.live|www\.cloudflare\.com\/terms|github\.com\/cloudflare)\//);
  assert.doesNotMatch(text, /[0-9a-f]{32}|[0-9a-f]{8}-[0-9a-f]{4}-|[\w-]+\.workers\.dev(?!\/<gate>)|@/);
  assert.ok(text.split('\n').every((l) => l.length <= 112));
});
