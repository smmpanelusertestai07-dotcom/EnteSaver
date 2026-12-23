// The two words of the tools for a test with two phones (../extras.mjs: --fill, --gun), and that the papers show
// them, and the scripted players' own command, as they are.
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { test } from 'node:test';
import { MM } from '../../match/src/core/matchmaker.js';
import { ALLOWANCE, SHARE, matchCost, usedOf } from '../cf_day.js';
import { EXTRAS, extrasOf, lackingExtras, saidExtras, withFill, wrongExtras } from '../extras.mjs';
import { merged, numbersOf } from '../procs.mjs';
import { TEXT_LIMIT, filled } from '../vps.mjs';
import { SERVER } from '../world.mjs';

const read = (f) => readFileSync(join(SERVER, 'world', f), 'utf8');
const COMPOSE = read('compose.yaml');
const flat = (s) => s.replace(/\s+/g, ' ');

test('what a run may ask for: --fill, and --gun with one of two words, with plan, up and update', () => {
  for (const command of ['plan', 'up', 'update']) {
    for (const o of [{}, { fill: true }, { gun: 'pick' }, { gun: 'deal' }, { fill: true, gun: 'deal' }]) assert.equal(wrongExtras({ command, ...o }), '', JSON.stringify([command, o]));
    for (const gun of ['', 'DEAL', 'deal ', 'dealt', 'deal\nGATE=x']) assert.match(wrongExtras({ command, gun }), /^--gun is pick .* or deal /, gun);
  }
  for (const command of ['status', 'down', 'load', 'logs', undefined]) {
    assert.equal(wrongExtras({ command }), '');
    for (const o of [{ fill: true }, { gun: 'deal' }]) assert.equal(wrongExtras({ command, ...o }), '--fill and --gun go with up and update');
  }
});

test('what it is in world.env, and in the compose text of a provider that may read no profiles', () => {
  assert.deepEqual([extrasOf({}), extrasOf({ fill: true }), extrasOf({ gun: 'pick' })], [{}, { COMPOSE_PROFILES: 'fill' }, { DUEL_GUN: 'pick' }]);
  assert.deepEqual(Object.keys(extrasOf({ fill: true, gun: 'deal' })), [...EXTRAS]);
  const on = withFill(COMPOSE);
  assert.equal(COMPOSE.length - on.length, '    profiles: [fill]\n'.length);
  assert.ok(on.includes('\n  fill:\n    image: ') && !on.includes('profiles:'));
  // the same with the match server in several processes, and the longest of all these texts still fits
  const many = withFill(merged(COMPOSE, numbersOf({ procs: 6, cores: 8, compose: COMPOSE }), read('many.yaml')));
  assert.ok(many.includes('\n  fill:\n    image: ') && !many.includes('profiles:') && many.includes('MATCH_PROCS: "6"'));
  const vars = { HOST: 'a-name-of-some-length.example.test', GATE: 'g'.repeat(32), COMMIT: 'c'.repeat(40), REPO: `https://github.com/${'o'.repeat(39)}/${'r'.repeat(39)}.git`, DUEL_GUN: 'deal' };
  const longest = filled(many.replace(/^( {4}image: )/gm, '$1mirror.gcr.io/library/'), vars);
  assert.ok(longest.length <= TEXT_LIMIT, `${longest.length} characters`);
});

test('a commit that does not know one of them is refused for that one only', () => {
  const old = COMPOSE.replace(/\n {2}# only when asked for[^\n]*\n {2}fill:\n(?: {4}[^\n]*\n)+/, '\n').replace(/ {6}DUEL_GUN:.*\n/, '');
  assert.ok(old.length < COMPOSE.length - 800 && !/fill|DUEL_GUN/.test(old));
  for (const o of [{}, { fill: true }, { gun: 'deal' }, { fill: true, gun: 'deal' }]) assert.equal(lackingExtras(o, COMPOSE), '');
  assert.equal(lackingExtras({}, old), '');
  assert.match(lackingExtras({ fill: true }, old), /no scripted players in its world\/compose\.yaml: .*without --fill$/);
  assert.match(lackingExtras({ gun: 'deal' }, old), /does not hand DUEL_GUN on to its match server: .*without --gun$/);
});

test('what is said once the world is up: what is there, and what ends it', () => {
  assert.deepEqual(saidExtras({}), []);
  assert.equal(saidExtras({ fill: true, gun: 'deal' }).length, 2);
  for (const [o, words] of [[{ fill: true }, ['six scripted players', 'without --fill']], [{ gun: 'deal' }, ['the server deals it', 'without --gun']], [{ gun: 'pick' }, ['one of its two players picks it']]]) {
    const said = saidExtras(o).join('\n');
    for (const w of words) assert.ok(said.includes(w), said);
  }
});

test('the papers: every command for two phones has only words that its program takes, and the numbers of a day are the code\'s', () => {
  const readme = /\nCOMPANY FOR TWO PHONES \(--fill, --gun\)\n([^]*?)\n\n[A-Z]/.exec(read('README.txt'))[1];
  const paper = /\nTWO PHONES AND SIX SCRIPTED PLAYERS \(([^]*?)\n\n[A-Z]/.exec(read('CLOUDFLARE.txt'))[1];
  assert.ok(read('README.txt').includes('  extras.mjs  '));
  // the six by hand: the program itself reads the line, up to the file, which is not there
  const fill = (args) => {
    const r = spawnSync(process.execPath, ['match/load/fill.mjs', 'no-such-folder/world.url', ...args], { cwd: SERVER, encoding: 'utf8' });
    return [r.status, r.stdout];
  };
  const [no, why] = fill([]);
  assert.equal(no, 1, why);
  const lines = [...`${readme}\n${paper}`.matchAll(/node match\/load\/fill\.mjs <home folder>\/\.lonewolf\/world\.url(.*)$/gm)].map((m) => m[1].trim());
  assert.deepEqual(lines, ['--again', '--again']);
  for (const args of [...lines.map((l) => l.split(' ')), ['--aim', 'weak'], ['--room', '123456']]) {
    assert.deepEqual(fill(args), [no, why], args.join(' '));
    assert.ok(readme.includes(args[0]));
  }
  // the tools: which of them take --fill
  const tools = [...readme.matchAll(/node world\/(\w+)\.mjs update <commit>(.*?) --go/g)].map(([, tool, words]) => [tool, words.trim()]);
  assert.deepEqual(tools, [['azure', '--fill'], ['linode', '--fresh --fill']]);
  for (const f of ['vps.mjs', 'azure.mjs', 'linode.mjs', 'cloudflare.mjs']) assert.match(read(f), /\n\/\/ [^\n]*--gun pick\|deal/, f);
  // at Cloudflare: how many matches a day holds with twenty messages as one, and what a search takes
  const day = (list) => Object.keys(ALLOWANCE).every((u) => list.reduce((n, [players, count]) => n + count * usedOf(matchCost(players), 20)[u], 0) <= ALLOWANCE[u] * SHARE / 100);
  const most = (list) => {
    let n = 0;
    while (day([...list, [8, n + 1]])) n++;
    return n;
  };
  assert.ok(flat(paper).includes(`a day has room for ${most([])} of them, or for ${most([[2, 10]])} of them and ten 1 v 1: node world/cloudflare.mjs update <commit> --messages 20 --go`));
  assert.ok(!Object.keys(ALLOWANCE).every((u) => usedOf(matchCost(8), 1)[u] <= ALLOWANCE[u] * SHARE / 100), 'none while every message counts');
  const asks = 6 * 3600000 / MM.POLL_MS;
  assert.ok(flat(paper).includes(`each of them asks every ${MM.POLL_MS / 1000} seconds: an hour of that is ${asks.toLocaleString('en-US')} requests of Workers and as many of objects, more than a whole 4 v 4 takes`));
  assert.ok(asks > usedOf(matchCost(8), 20).objects);
});
