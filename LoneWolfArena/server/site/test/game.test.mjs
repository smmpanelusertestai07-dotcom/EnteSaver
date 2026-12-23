// What the site says of the game is what the app does. These tests read the app's own code (the
// folder Unity beside server/): when a rule, a button or the place of something changes in the app,
// one of them fails, and the page has to say it the new way.
import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync, readdirSync } from 'node:fs';
import { FEATURES, SHOTS } from '../pages/home.mjs';
import { CONTACT, PHONE_SAYS, QUESTIONS } from '../pages/help.mjs';
import { siteFiles } from '../tools/files.mjs';
import { RAW, SITE, finished, read } from './helpers.mjs';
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

// the site once the game has its own SUPPORT page (contact.in_game in brand.json)
const asked = siteFiles(finished({ contact: { ...finished().contact, in_game: true } }));

// the names in capitals that the help says are in the game
const OURS = new Set(['DOWNLOAD', 'OPEN IN CHROME', 'MB', 'ID']); // the phone's own, or the site's
const placesIn = (...rows) => new Set([...rows.flat(2).map(textOf).join('\n').matchAll(/\b[A-Z][A-Z0-9]+(?: (?:& )?[A-Z][A-Z0-9]*)*\b/g)].map((m) => m[0]).filter((t) => !OURS.has(t)));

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
  const names = placesIn(PHONE_SAYS(site), QUESTIONS(site), CONTACT(site));
  for (const n of names) assert.ok(SAYS.has(n), `the help names "${n}", which the app does not say`);
  for (const n of ['UPDATE', 'ACCOUNT', 'DELETE MY DATA', 'RECOVERY CODE', 'GET A NEW CODE']) assert.ok(names.has(n), `the help does not say where ${n} is`);
});

test('the help says how to come back: on the same phone, on a new one, and from the old test game', () => {
  const q = QUESTIONS(site).map((r) => r.map(textOf));
  const again = q.find(([t]) => /installed the game again/.test(t));
  assert.match(again[1], /same phone/);
  assert.match(again[1], /Android 8 or newer/, 'as the app\'s own Privacy Notice says');
  assert.ok([...SAYS].some((t) => t.includes('On Android 8 or newer')) || code('UI/Screens/Login/Login.cs').includes('On Android 8 or newer'));
  assert.match(again[1], /The number with the plus beside your name comes back only with your code/);
  const moved = q.find(([t]) => /new phone/.test(t));
  assert.match(moved[0], /old test game/);
  assert.match(moved[1], /Show it to nobody/);
  // the code brings what stands in the two numbers of the lobby, and nothing else
  assert.ok([...SAYS].some((t) => /^Type the recovery code of your old phone: its coins and diamonds move onto this phone/.test(t)), 'the app says now that the code moves something else');
  assert.match(moved[1], /^Your account lives on one phone, without a password\. The number with the plus beside your name comes over with a code; your name, your look and your level start new\./);
  assert.match(moved[1], /No code there\? Tap GET A NEW CODE\./);
});

test('the help says how an account is really deleted: the button in the game alone does not do it', () => {
  // the app's own first question before it deletes anything
  assert.ok([...SAYS].some((t) => t.startsWith('STAYS ON OUR SERVERS: your account')), 'DELETE MY DATA deletes the account too now: the help has to say so');
  const [, answer] = QUESTIONS(site).map((r) => r.map(textOf)).find(([t]) => /delete my account/.test(t));
  assert.match(answer, /^Write to support@kelpvarn\.example with your player ID \(Settings, ACCOUNT shows it\) and something that shows it is yours\./, 'first the mail: the button takes the player ID away with it');
  assert.match(answer, /We delete the account.*Then .*DELETE MY DATA.*That button alone does not delete the account\./);
});

test('the help names SUPPORT in the game only when brand.json says that it is on, and then the app has it under that name', () => {
  const said = (made) => textOf(made.files.get('/support.html'));
  assert.doesNotMatch(said(siteFiles(finished())), /\bSUPPORT\b/, 'the app says SUPPORT OPENS SOON as long as it is off');
  assert.match(said(asked), /The quickest way is in the game: Settings, ACCOUNT, SUPPORT\. Our answer comes to the same place\. On Telegram: t\.me\/kelpvarn_tg\. By mail: support@kelpvarn\.example\./);
  const [, answer] = QUESTIONS(asked.site).map((r) => r.map(textOf)).find(([t]) => /delete my account/.test(t));
  assert.match(answer, /^Ask for it in the game: Settings, ACCOUNT, SUPPORT, MY DATA & PRIVACY\. Without the game write to support@kelpvarn\.example with your player ID and something that shows it is yours\./);
  assert.match(answer, /We answer you, and then we delete the account.*When you have our answer, tap DELETE MY DATA.*That button alone does not delete the account\./, 'the button takes the player ID away: first the answer, then the button');
  const names = placesIn(QUESTIONS(asked.site), CONTACT(asked.site));
  for (const n of ['SUPPORT', 'MY DATA & PRIVACY']) assert.ok(names.has(n), n);
  if (RAW.contact.in_game) for (const n of names) assert.ok(SAYS.has(n), `brand.json says that SUPPORT is in the game, but the app does not say "${n}"`);
});

test('the terms do not claim what others made: the app lists those parts, and the terms say where', () => {
  for (const word of ['HOW TO PLAY', 'LICENCES']) assert.ok(SAYS.has(word), `the app does not say ${word}`);
  const terms = read('legal/terms.txt');
  assert.doesNotMatch(terms, /made (?:it|them|everything|all of it) ourselves/i);
  if (/^status: draft/.test(terms)) assert.match(terms, /Parts that others made, such as its lettering, stand in the game with their licences: HOW TO PLAY, LICENCES\./);
});
