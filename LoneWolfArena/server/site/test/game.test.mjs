// What the site says of the game is what the app does. These tests read the app's own code (the
// folder Unity beside server/): when a rule, a button or the place of something changes in the app,
// one of them fails, and the page has to say it the new way.
import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync, readdirSync } from 'node:fs';
import { FEATURES, SHOTS } from '../pages/home.mjs';
import { PHONE_SAYS, QUESTIONS } from '../pages/help.mjs';
import { siteFiles } from '../tools/files.mjs';
import { RAW, SITE, finished } from './helpers.mjs';
import { textOf } from './html.mjs';

const UNITY = new URL('../../Unity/', SITE);
const CODE = readdirSync(new URL('Assets/', UNITY), { withFileTypes: true })
  .filter((e) => e.isDirectory())
  .map((e) => new URL(`Assets/${e.name}/Scripts/`, UNITY))
  .find((u) => { try { return readdirSync(u).includes('UI'); } catch { return false; } });
const code = (file) => readFileSync(new URL(file, CODE), 'utf8');
const constant = (file, name) => Number(new RegExp(String.raw`\bconst (?:int|long|double) ${name} = (\d+)`).exec(code(file))?.[1]);
const WORD = ['no', 'one', 'two', 'three', 'four', 'five', 'six', 'seven', 'eight', 'nine', 'ten'];

// every text in quotes of the app's screens
const SAYS = new Set(['UI', 'Server', 'Save'].flatMap((dir) => readdirSync(new URL(`${dir}/`, CODE), { recursive: true })
  .filter((f) => f.endsWith('.cs'))
  .flatMap((f) => [...code(`${dir}/${f}`).matchAll(/"([^"\n]*)"/g)].map((m) => m[1]))));

const { site } = siteFiles(finished());

test('the rules on the home page are the rules of the app', () => {
  const [modes, gun, revive, room] = FEATURES.map(([, text]) => text);
  const alone = WORD[constant('Save/GameState.cs', 'ROUNDS_TO_WIN')];
  const team = WORD[constant('Core.Rules/Combat/TeamRules.cs', 'TEAM_ROUNDS_TO_WIN')];
  assert.match(modes, new RegExp(`Win ${alone} rounds in a 1 vs 1, ${team} as a team`));
  assert.match(SHOTS[0][2], new RegExp(`win ${alone} rounds`));
  assert.match(gun, new RegExp(`Every ${WORD[constant('Core.Rules/RoundRules.cs', 'PICK_ROUNDS')]} rounds the other side picks`));
  assert.ok(constant('Core.Rules/Combat/FighterRules.cs', 'REVIVE_S') > 0, 'a teammate can be helped up');
  assert.match(revive, /a teammate who goes down is not out/);
  for (const word of ['PRIVATE', 'PASSWORD', 'EASY', 'HARD']) assert.ok(SAYS.has(word), `the app does not say ${word}`);
  assert.ok([...SAYS].some((t) => t.startsWith('ROOM ID')), 'the app does not say ROOM ID');
  assert.match(room, /private room .* room ID and password/, 'a room, in the words of the app');
  assert.match(SHOTS[4][2], /bots, from easy to hard/);
});

test('the oldest Android on the page is the one the app is built for', () => {
  const min = Number(/AndroidMinSdkVersion: (\d+)/.exec(readFileSync(new URL('ProjectSettings/ProjectSettings.asset', UNITY), 'utf8'))[1]);
  assert.equal(RAW.app.min_sdk, min);
});

test('every place in the game that the help names is there, under that name', () => {
  // words in capitals that are the phone's or the site's own
  const OURS = new Set(['DOWNLOAD', 'SCAN', 'INSTALL', 'MB', 'ID']);
  const text = [...PHONE_SAYS(site), ...QUESTIONS(site)].flat().map(textOf).join('\n');
  const names = new Set([...text.matchAll(/\b[A-Z][A-Z0-9]+(?: [A-Z][A-Z0-9]+)*\b/g)].map((m) => m[0]).filter((t) => !OURS.has(t)));
  for (const n of names) assert.ok(SAYS.has(n), `the help names "${n}", which the app does not say`);
  for (const n of ['UPDATE', 'ACCOUNT', 'DELETE MY DATA', 'RECOVERY CODE']) assert.ok(names.has(n), `the help does not say where ${n} is`);
});

test('the help says how to come back: on the same phone, on a new one, and from the old test game', () => {
  const q = QUESTIONS(site).map((r) => r.map(textOf));
  const again = q.find(([t]) => /installed the game again/.test(t));
  assert.match(again[1], /same phone/);
  assert.match(again[1], /Android 8 or newer/, 'as the app\'s own Privacy Notice says');
  assert.ok([...SAYS].some((t) => t.includes('On Android 8 or newer')) || code('UI/Screens/Login/Login.cs').includes('On Android 8 or newer'));
  const moved = q.find(([t]) => /new phone/.test(t));
  assert.match(moved[0], /old test game/);
  assert.match(moved[1], /Show it to nobody/);
});
