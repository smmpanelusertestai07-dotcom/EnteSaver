// The panel's own script (ui/panel.js) against the server: every runtime setting has its place on
// SETTINGS with the server's own range, the pages show each player's BOUGHT total, which a
// withdrawal needs (POST /v1/withdraw, the setting withdraw_min_bought), and the words stay short
// and use the game's names.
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
  // (in words that cannot be read as a price: "Spent ₹500 on coins", "Never bought coins")
  assert.match(js, /`Spent \$\{rupees\(w\.bought_inr\)\} on coins`/, 'WITHDRAWALS: under the player');
  assert.match(js, /'Never bought coins'/, 'WITHDRAWALS: a player who bought nothing');
  assert.match(js, /\['SPENT ON COINS', [^\n]*rupees\(a\.bought_inr\)/, "a player's DETAILS");
});

// Every text in quotes in panel.js, or in a part of it (a string or a template; a ${...} counted
// as 8 characters), comments left out.
function quoted(src = js) {
  const code = src
    .split('\n')
    .filter((l) => !l.trim().startsWith('//'))
    .map((l) => l.replace(/(^|\s)\/\/\s.*$/, ''))
    .join('\n');
  return [...code.matchAll(/(['"`])((?:(?!\1)[^\\\n])*)\1/g)].map((m) => m[2].replace(/\$\{[^}]*\}/g, 'XXXXXXXX'));
}

test("the panel's words are short: no text over 100 characters", () => {
  const texts = quoted().filter((t) => t.split(' ').length >= 4);
  assert.ok(texts.length > 150, `the texts were found (${texts.length})`);
  assert.deepEqual(texts.filter((t) => t.length > 100), []);
});

// The source of one function of panel.js (up to its closing brace at the same indent).
function body(name) {
  const m = js.match(new RegExp(`\\n  (?:async )?function ${name}\\([\\s\\S]*?\\n  \\}\\n`));
  assert.ok(m, `${name}() was found in panel.js`);
  return m[0];
}

test('words that are true: MAINTENANCE closes the coin parts, never the game (free play goes on)', () => {
  // (src/index.js: a maintenance text closes the paid rooms, BUY COINS, WITHDRAW, gifts and
  // RESTORE COINS; free play, a match already running and the relay go on)
  assert.deepEqual(quoted().filter((t) => /GAME (?:IS )?CLOSED|clos\w* the game|game (?:is )?(?:open|clos)|game CLOSES|game OPENS/i.test(t)), []);
  const m = js.match(/\n    maintenance: \{([\s\S]*?)\n    \},/);
  assert.ok(m, 'maintenance has its entry on SETTINGS');
  assert.match(m[1], /what: '[^']*coin[^']*Free play goes on\.'/);
  assert.match(body('pageHome'), /'MAINTENANCE: COINS CLOSED'/);
  assert.match(body('settingRow'), /badge\('COINS CLOSED', 'bad'\)/);
});

test('words that are true: BLOCK keeps a player out of ONLINE play (the API and the relay refuse it)', () => {
  // (a blocked phone still plays PRACTICE and PLAY WITHOUT INTERNET: neither asks the server)
  const said = [body('blockSheet'), body('unblockSheet'), body('pageUser')].flatMap((src) => quoted(src)).filter((t) => /\bplay\b/i.test(t) && t.split(' ').length >= 4);
  assert.ok(said.length >= 4, `what BLOCK and UNBLOCK say was found (${said.length})`);
  assert.deepEqual(said.filter((t) => !/\bonline\b/i.test(t)), []);
});

test('words that are true: the block keeps a player out; UNBLOCK, then DELETE, only lets the phone start fresh', () => {
  // (src/accounts.js: a deleted phone's next hello makes its id again, a new open account with the
  // welcome bonus: a DELETE is never the way to be rid of a player, and the words never read so)
  const m = /\n {2}const NO_DELETE_BLOCKED = \['([^']+)', '([^']+)'\];/.exec(js);
  assert.ok(m, 'the help under a blocked player was found');
  const [why, what] = [m[1], m[2]];
  assert.equal(why, 'No DELETE while blocked: the phone would come back at once as a new player, with the welcome bonus.');
  assert.equal(what, 'To keep the player out, keep the block. To let the phone start fresh: UNBLOCK, then DELETE.');
  assert.match(body('pageUser'), /if \(a\.state === 'blocked'\) main\.push\(h\('p\.help', \{ text: NO_DELETE_BLOCKED\.join\(' '\) \}\)\);/);
  // the server says the same when it refuses one (a DELETE sent while another admin blocked the player)
  const users = readFileSync(new URL('../src/users.js', import.meta.url), 'utf8');
  assert.ok(users.includes(`msg: '${why} ${what}'`), 'src/users.js: its 409 "blocked" says the same');
  for (const src of [js, users]) assert.doesNotMatch(src, /UNBLOCK first/);
});

test("one name for one thing, the game's: PLAYERS (never USERS), a paid withdrawal PAID (never DONE)", () => {
  const texts = quoted();
  assert.deepEqual(texts.filter((t) => /\b(USERS|DONE)\b/.test(t)), []);
  assert.match(js, /\['users', 'PLAYERS', 'users'\]/, 'the menus');
  assert.match(js, /users: \{ title: 'PLAYERS'/, 'the page title');
  assert.match(js, /\['paid', 'PAID'\]/, 'the WITHDRAWALS tab');
  assert.match(js, /badge\('PAID', 'good'\)/, 'a paid request');
  assert.match(js, /\['withdrawal_paid', 'Withdrawal PAID'\]/, 'the AUDIT LOG');
});

test('SETTINGS says only what the owner needs: what old games do comes with CHANGE, not on every row', () => {
  // (a row: the setting, what it does, its value, and who changed it when it is not the default;
  // CHANGE: what games 1.13.0 and older do, at once and again in the review before YES)
  assert.doesNotMatch(body('settingRow'), /m\.old|oldLine|This is the default/);
  const sheet = body('settingSheet');
  assert.match(sheet, /top: \[[^\n]*oldLine\(m\)\]/, 'the first step');
  assert.match(sheet, /if \(m\.old\) review\.push\(oldLine\(m\)\)/, 'the review');
});

test('HOME on a phone: MONEY IN THE GAME and DOWNLOADS are one card each, a row for each number', () => {
  // (panel.css .grid-list: from 560 px a card each, side by side, as before)
  assert.match(body('pageHome'), /sectionHead\('MONEY IN THE GAME'\),\n\s+h\(\n\s+'div\.grid\.grid-3\.grid-list',/);
  assert.match(body('downloadsSection'), /'div\.grid\.grid-3\.grid-list'/);
});
