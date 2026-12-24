// THE PAPER for the live start at Cloudflare (../../DEPLOY_MATCH_CF.txt) against what it speaks of, so that neither changes
// alone: its commands are run (the statements on the game's schema, the making of the keys with a stand-in for wrangler),
// its settings, secrets and files are there, and its numbers are the code's and follow from Cloudflare's prices.
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { existsSync, mkdtempSync, readFileSync, rmSync, statSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { DatabaseSync } from 'node:sqlite';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { MIGRATION_FILES, migrationSql } from '../../test/helpers.mjs';
import { SETTING_KEYS } from '../../src/settings.js';
import { Guard, LIFE_MS, LIMITS } from '../src/cf/guard.js';
import { ARENA, ROUND, TEAM } from '../src/core/gen/weapons.js';
import { END_S } from '../src/core/rules.js';
import { hmacKey } from '../src/host/ticket.js';

const SERVER = fileURLToPath(new URL('../../', import.meta.url));
const read = (f) => readFileSync(join(SERVER, f), 'utf8');
const text = read('DEPLOY_MATCH_CF.txt');
const flat = text.replace(/\s+/g, ' ');
const number = (n) => n.toLocaleString('en-US');

test('its statements: run on the game\'s schema; they only read, but for the owner\'s number of rooms, which this host obeys', async () => {
  const db = new DatabaseSync(':memory:');
  for (const f of MIGRATION_FILES) db.exec(migrationSql(f));
  const put = db.prepare('INSERT INTO net_stats (day, colo, kind, le_ms, n) VALUES (?, ?, ?, ?, ?)');
  for (const row of [['2026-12-27', 'BOM', 1, 75, 5], ['2026-12-27', 'DEL', 1, 150, 3], ['2026-12-27', 'DEL', 1, 250, 2], ['2026-12-27', 'DEL', 0, 1000, 9]]) put.run(...row);
  const played = db.prepare("INSERT INTO match_results (room, report, host, mode, reason, winner, players, row, op, at) VALUES (?1, ?1, 'cf', 1, 0, 1, 2, ?2, ?1, ?3)");
  const evening = Date.UTC(2026, 11, 27, 17, 30);       // (23:00 in India)
  for (const [i, late] of [0, 60, 61, 700].entries()) played.run(`q-${i}`, JSON.stringify({ lateTicks: late }), evening + i);
  const all = [...text.matchAll(/--command "([^"]+)"/g)].map((m) => m[1]);
  assert.equal(all.length, 6);
  assert.equal(text.match(/--command/g).length, all.length);
  for (const s of all) assert.equal(execFileSync('bash', ['-c', `printf %s "${s}"`], { encoding: 'utf8' }), s, 'the shell hands it on as it stands');
  const rows = all.filter((s) => s.startsWith('SELECT ')).map((s) => db.prepare(s).all());
  assert.equal(rows.length, 5);
  const said = (key) => rows.find((r) => r.length && key in r[0]).map((r) => ({ ...r }));
  assert.deepEqual(said('to_100_ms'), [{ day: '2026-12-27', lines: 10, to_100_ms: 50, to_150_ms: 80 }]);
  assert.deepEqual(said('stood_still'), [{ day: '2026-12-27', host: 'cf', matches: 4, stood_still: 2 }]);
  assert.deepEqual(said('india')[0], { india: '2026-12-27 23:00:00', host: 'cf', mode: 1, players: 2, reason: 0, winner: 1 });
  const [change] = all.filter((s) => !s.startsWith('SELECT '));
  for (const n of [100, 0]) {
    db.exec(change.replace("'100'", `'${n}'`));
    const row = { ...db.prepare("SELECT k, v, at, by FROM config WHERE k = 'match_cf_rooms'").get() };
    assert.ok(Math.abs(row.at - Date.now()) < 60000);
    assert.equal(db.prepare('SELECT COUNT(*) AS n FROM config').get().n, 1);
    const DB = { prepare: (sql) => ({ all: async () => ({ results: db.prepare(sql).all() }) }) };
    const guard = new Guard(null, new Map(), { DB });
    await guard.fresh();
    assert.deepEqual(guard.limits, { rooms: n, day: LIMITS.day });
  }
});

test('its two keys: made at random, the same on both Workers, in a file of the owner\'s only, and shown nowhere', async () => {
  const dir = mkdtempSync(join(tmpdir(), 'wa-paper-'));
  try {
    const [, block] = /In bash:\n\n((?: {4}.*\n)+)\n/.exec(text);
    writeFileSync(join(dir, 'npx'), `#!/bin/bash\nprintf '%s %s ' "\${PWD##*/}" "$*" >> "${dir}/said"\ncat >> "${dir}/said"\necho >> "${dir}/said"\n`, { mode: 0o755 });
    const printed = execFileSync('bash', ['-c', block], { cwd: SERVER, env: { PATH: `${dir}:${process.env.PATH}`, HOME: dir }, encoding: 'utf8', stdio: ['ignore', 'pipe', 'inherit'] });
    assert.equal(printed, '');
    const here = SERVER.replace(/\/$/, '').split('/').pop();
    const said = readFileSync(join(dir, 'said'), 'utf8').trim().split('\n').map((l) => l.split(' '));
    assert.deepEqual(said.map((w) => w.slice(0, -1).join(' ')), ['MATCH_TICKET_KEY', 'MATCH_SERVER_KEY_CF'].flatMap((k) => [here, 'match'].map((d) => `${d} wrangler secret put ${k}`)));
    const [a, b, c, d] = said.map((w) => w.at(-1));
    assert.ok(a === b && c === d && a !== c);
    for (const key of [a, c]) assert.ok(/^[\w-]{43}$/.test(key) && await hmacKey(key));
    const file = join(dir, 'wa_match_keys');
    assert.equal(statSync(file).mode & 0o777, 0o600);
    const [, look] = /CHECK +export (MATCH_SERVER_KEY_CF="[^\n]+")\n/.exec(text);
    assert.equal(execFileSync('bash', ['-c', `${look}; printf %s "$MATCH_SERVER_KEY_CF"`], { env: { PATH: process.env.PATH, HOME: dir }, encoding: 'utf8' }), c);
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});

test('what it names is there: settings and their titles in the panel, secrets, files, the names in wrangler.toml', () => {
  const panel = read('admin/ui/panel.js');
  for (const [key, title] of [['room_pass', 'ROOM PASS'], ['match_open', 'NEW ONLINE MATCHES'], ['match_host', 'MATCH SERVER'], ['net_stats', 'ROUND-TRIP COUNTS'], ['max_accounts', 'PLAYER LIMIT']]) {
    assert.ok(SETTING_KEYS.includes(key) && text.includes(title), key);
    assert.match(panel, new RegExp(`${key}: \\{\\s*title: '${title}'`));
  }
  assert.ok(panel.includes("['cf', 'CLOUDFLARE'], ['node', 'OWN MACHINE']") && text.includes('OWN MACHINE'));
  const guard = read('match/src/cf/guard.js');
  for (const key of ['match_cf_rooms', 'match_cf_day']) assert.ok(guard.includes(`said.${key}`) && text.includes(key), key);
  const code = `${read('src/match.js')}${read('match/src/host/sign.js')}${read('match/src/host/ticket.js')}${guard}`;
  for (const name of new Set(text.match(/MATCH_[A-Z_]+/g))) assert.ok(code.includes(name), name);
  const toml = read('match/wrangler.toml');
  for (const name of ['ROOM', 'MM', 'DB', 'API']) assert.match(toml, new RegExp(`^(name|binding) = "${name}"$`, 'm'));
  assert.match(toml, /^name = "wa-match"$/m);
  assert.match(toml, /^class_name = "MatchmakerObject"$/m);
  assert.match(toml, /^workers_dev = true$/m);
  assert.match(toml, /^invocation_logs = false$/m);
  assert.doesNotMatch(toml, /^\s*(\[\[routes\]\]|routes? =)/m);
  assert.ok(toml.includes('DEPLOY_MATCH_CF.txt'));
  for (const f of ['DEPLOY_MONEY_V3.txt', 'README.txt', '../design/MATCH_SERVER.txt', 'world/look_match_cf.mjs']) assert.ok(existsSync(join(SERVER, f)) && text.includes(f.replace('../', '')), f);
});

test('its numbers: how many rooms, how long a version waits, how long a match can last', () => {
  assert.ok(flat.includes(`at most ${LIMITS.rooms} rooms at once and ${number(LIMITS.day)} a day (a day in India)`));
  const [, wait] = /^max_delay = (\d+)$/m.exec(read('match/wrangler.toml'));
  assert.ok(Number(wait) === 3600 && LIFE_MS < 3600000 && flat.includes('Cloudflare waits up to an hour for it'));
  assert.ok(flat.includes(`(${Math.round(longest() / 60)} minutes)`), String(longest() / 60));
});

/** The longest match by the rules, in s: a full minute in the lobby, every round of 4 v 4 to its last second. */
function longest() {
  const round = TEAM.TEAM_PREP_S + ROUND.STAGE1_S + ROUND.SQUAD_STAGE2_S + ARENA.DEATH_SETTLE_S + ROUND.BREAK_S;
  return 60 + ARENA.MAX_ROUNDS * round + END_S;
}

// Cloudflare's prices for Durable Objects, as its page had them on 23 December 2026. What a month has beyond the plan is
// rounded up to the next million, each of the two by itself. An object that could sleep (no timer, no line, no call on
// its way: the matchmaker between two asks) is not paid for.
const PLAN = { requests: 1e6, gbs: 400000 };
const PRICE = { requests: 0.15e-6, gbs: 12.5e-6 };
const UNIT = 1e6;
const A_MESSAGE = 1 / 20;                           // of a request
const GB = 0.128;
const A_PHONE = 32;                                 // messages a second
const DAYS = 365 / 12;                              // a month
const used = (players, s) => ({ requests: s * players * A_PHONE * A_MESSAGE, gbs: s * GB });
const price = ({ requests, gbs }) => requests * PRICE.requests + gbs * PRICE.gbs;
const beyond = (used, plan) => Math.ceil(Math.max(0, used - plan) / UNIT) * UNIT;

test('its prices: each number of the table follows from Cloudflare\'s', () => {
  const lines = text.split('\n').map((l) => l.trim().replace(/ {2,}/g, '|'));
  const kinds = [['1 v 1', 2, 8], ['2 v 2', 4, 10], ['4 v 4', 8, 14]].map(([name, players, minutes]) => ({ name, minutes, one: used(players, minutes * 60) }));
  for (const { name, minutes, one } of kinds) {
    const row = `${name}, ${minutes} minutes|${number(one.requests)}|${Math.round(one.gbs)}|${(price(one) * 1000).toFixed(2)}`;
    assert.ok(lines.includes(row), row);
  }
  const each = (u) => kinds.map(({ one }) => Math.floor(PLAN[u] / DAYS / one[u]));
  const [r, t] = [each('requests'), each('gbs')];
  assert.ok(flat.includes(`the requests of ${r[0]} matches of 1 v 1, or ${r[1]} of 2 v 2, or ${r[2]} of 4 v 4; the time of ${t[0]}, ${t[1]} or ${t[2]}`), `${r} ${t}`);
  assert.ok(flat.includes('What is used beyond the plan is rounded up to the next full million'));
  const month = (n) => price({ requests: beyond(n * DAYS * kinds[0].one.requests, PLAN.requests), gbs: beyond(n * DAYS * kinds[0].one.gbs, PLAN.gbs) });
  const days = [20, 100, 300, 1000];
  assert.ok(lines.includes(['matches a day', ...days.map(number)].join('|')));
  assert.ok(lines.includes(['dollars a month on top of the 5', ...days.map((n) => Math.round(month(n)))].join('|')), days.map(month).join(' '));
  const from = (dollars) => { let n = 0; while (month(n) < dollars) n += 5; return n; };
  assert.ok(flat.includes(`12 dollars a month from about ${from(12)} matches of 1 v 1 a day on, and more than one of 24 dollars from about ${from(24)}`), `${from(12)} ${from(24)}`);
  const [, brake] = /Durable Objects: (\d+) dollars/.exec(flat);
  assert.ok(flat.includes(`Its ${brake} dollars are reached with about ${from(Number(brake))} matches of 1 v 1 a day`), String(from(Number(brake))));
  const most = [kinds[2].one, used(8, longest())].map((one) => `${(LIMITS.day * price(one)).toFixed(1)}0`);
  assert.ok(flat.includes(`at most about ${most[0]} dollars a day, and ${most[1]} if every one of them`), String(most));
});

test('its form: plain letters, short lines, no address, id or key of a real account', () => {
  assert.doesNotMatch(text, /[^\n\x20-\x7e]/);
  for (const l of text.split('\n')) assert.ok(l.length <= 112 || l.includes('--command "'), l);
  assert.doesNotMatch(text, /[0-9a-f]{32}|[0-9a-f]{8}-[0-9a-f]{4}-|@/);
  for (const m of text.matchAll(/https?:\/\/[^\s)"]+/g)) assert.match(m[0], /^https:\/\/(developers\.cloudflare\.com\/|wa-match\.<|match\.<domain>)/);
});
