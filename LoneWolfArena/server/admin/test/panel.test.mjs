// The panel's own script (ui/panel.js) against the server: every runtime setting has its place on
// SETTINGS with the server's own range, the pages show each player's BOUGHT total, which a
// withdrawal needs (POST /v1/withdraw, the setting withdraw_min_bought), and the words stay short,
// use the game's names and say when a change reaches the phones (the game's own timings); ROOMS
// tells why a room ended without a winner in the words its players read.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync, readdirSync } from 'node:fs';
import { SETTING_KEYS, AMOUNT_MAX, GIFT_AGE_MAX_D, GIFT_WAIT_MAX_H, INR_MAX, checkSetting } from '../../src/settings.js';
import { SETTINGS_TTL } from '../../src/config.js';
import { WHY } from '../../src/pay.js';
import { PRUNE_EVERY } from '../../relay/src/hub.js';
import { REPORT_REASONS } from '../../src/reports.js';
import { BAN_DAYS } from '../src/reports.js';
import { TOP_DAYS } from '../src/gifts.js';
import { GIFTS_SEEN_D } from '../src/withdrawals.js';

const js = readFileSync(new URL('../ui/panel.js', import.meta.url), 'utf8');

// A number the game's GDScript sets once (`const BLOCKED_RETRY_S := 600.0` in scripts/server_api.gd).
function gameConst(file, name) {
  const m = new RegExp(`\\nconst ${name} := ([\\d.]+)\\b`).exec(readFileSync(new URL(`../../../${file}`, import.meta.url), 'utf8'));
  assert.ok(m, `${file}: ${name}`);
  return Number(m[1]);
}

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

test('no two settings share a title (the audit log, the CHANGE button and the saved line name a setting by it)', () => {
  const titles = groupedKeys().map((k) => new RegExp(`\\n    ${k}: \\{[\\s\\S]*?title: '([^']+)'`).exec(js)[1]);
  assert.deepEqual(titles.filter((t, i) => titles.indexOf(t) !== i), [], titles.join(', '));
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

test("GIFT RULES: one group of the four gift settings, each with the server's range and 0 = off", () => {
  const m = js.match(/\['GIFT RULES', \[([^\]]*)\]\]/);
  assert.ok(m, 'the GIFT RULES group');
  assert.deepEqual([...m[1].matchAll(/'([a-z_]+)'/g)].map((k) => k[1]), ['gift_hold_h', 'gift_min_age_d', 'gift_restore_wait_h', 'gift_receive_max']);
  for (const [k, max, unit] of [['gift_hold_h', GIFT_WAIT_MAX_H, 'hours'], ['gift_min_age_d', GIFT_AGE_MAX_D, 'days'], ['gift_restore_wait_h', GIFT_WAIT_MAX_H, 'hours'], ['gift_receive_max', AMOUNT_MAX, 'coins']]) {
    const e = js.match(new RegExp(`\\n    ${k}: \\{([\\s\\S]*?)\\n    \\},`));
    assert.ok(e, `${k} has its entry`);
    assert.match(e[1], /type: 'int'/, k);
    assert.match(e[1], /min: 0,/, k);
    assert.match(e[1], new RegExp(`max: ${max},`), k);
    assert.match(e[1], new RegExp(`unit: '${unit}'`), k);
    assert.match(e[1], /zero: '/, k);
    assert.equal(checkSetting(k, max).ok, true, k);
    assert.equal(checkSetting(k, max + 1).ok, false, k);
  }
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
  return [...code.matchAll(/(['"`])((?:\\.|(?!\1)[^\\\n])*)\1/g)].map((m) => m[2].replace(/\\(['"`])/g, '$1').replace(/\$\{[^}]*\}/g, 'XXXXXXXX'));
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

test('words that are true: MAINTENANCE closes the coin parts and new online matches, never the game (a match under way goes on, and so does the relay)', () => {
  // (src/index.js: a maintenance text closes the paid rooms, BUY COINS, WITHDRAW, gifts and
  // RESTORE COINS; src/match.js matchesShut: and every new match on the match server. A match
  // already running and the relay, that is the free matches of the Godot game, go on)
  assert.deepEqual(quoted().filter((t) => /GAME (?:IS )?CLOSED|clos\w* the game|game (?:is )?(?:open|clos)|game CLOSES|game OPENS/i.test(t)), []);
  const m = js.match(/\n    maintenance: \{([\s\S]*?)\n    \},/);
  assert.ok(m, 'maintenance has its entry on SETTINGS');
  assert.match(m[1], /what: '[^']*coin parts and new online matches[^']*Running matches go on\.'/);
  assert.match(m[1], /old: `[^`]*The Godot versions keep their free matches\.`/);
  assert.match(body('pageHome'), /'MAINTENANCE: COINS AND NEW MATCHES CLOSED'/);
  assert.match(body('pageHome'), /'GAME STATUS' \}\), d\.maintenance \? badge\('MAINTENANCE', 'bad'\)/);
  assert.match(body('settingRow'), /const on = s\.key === 'maintenance' && !!s\.value;[\s\S]*badge\('ON', 'bad'\)/);
});

test('words that are true: NEW ONLINE MATCHES says what it closes and what the game shows then, and HOME shows when it is off', () => {
  const m = js.match(/\n {4}match_open: \{([\s\S]*?)\n {4}\},/);
  assert.ok(m, 'match_open has its entry on SETTINGS');
  assert.match(m[1], /title: 'NEW ONLINE MATCHES',\n {6}type: 'flag',\n {6}what: 'OFF: no new match[^']*free or paid: NOT AVAILABLE RIGHT NOW\. Running ones go on\.'/);
  assert.match(m[1], /old: 'The Godot versions play phone to phone: nothing changes for them\.'/);
  assert.match(body('pageHome'), /\['NEW ONLINE MATCHES', d\.match_open !== false\]/);
  // the game's own words for a ticket refused with 403 "off" or 503 "maintenance"
  const api = readFileSync(new URL('../../../Unity/Assets/WolfArena/Scripts/Server/ServerApi.cs', import.meta.url), 'utf8');
  assert.match(api, /public const string CLOSED_TEXT = "NOT AVAILABLE RIGHT NOW";/);
  assert.match(api, /\["maintenance"\] = CLOSED_TEXT, \["off"\] = CLOSED_TEXT/);
});

test('words that are true: BLOCK refuses coin actions at once and online play within an hour; UNBLOCK lets the game back within 10 minutes', () => {
  // The API refuses a blocked account at once. The relay refuses its new logins at once, and closes
  // the connections it already has at its re-check (relay/src/hub.js RECHECK_EVERY, 5 minutes), at
  // the latest at its hourly alarm (PRUNE_EVERY): the panel promises within an hour. A
  // blocked game asks again every BLOCKED_RETRY_S while its lobby shows, and when it starts
  // (scripts/server_api.gd). Games 1.13.0 and older play online through other servers: a block
  // refuses only their coin actions (said where the block is made). And a blocked phone still plays
  // PRACTICE and PLAY WITHOUT INTERNET (neither asks the server): no word says it cannot play at all.
  assert.equal(PRUNE_EVERY, 60 * 60 * 1000, "the relay drops a blocked account's connections within an hour");
  assert.equal(gameConst('scripts/server_api.gd', 'BLOCKED_RETRY_S'), 600, 'a blocked game asks again every 10 minutes');
  const texts = (name) => quoted(body(name)).filter((t) => t.split(' ').length >= 4);
  const block = [...texts('blockSheet'), ...texts('pageUser').filter((t) => /\bonline\b/i.test(t))];
  const unblock = texts('unblockSheet');
  const online = (list) => list.filter((t) => /\bonline\b/i.test(t));
  assert.ok(online(block).length >= 3, `what BLOCK says of online play was found (${online(block).length})`);
  assert.deepEqual(online(block).filter((t) => !/\bwithin an hour\b/.test(t)), [], 'BLOCK: online play stops within an hour, not at once');
  assert.ok(online(unblock).length >= 2, `what UNBLOCK says of online play was found (${online(unblock).length})`);
  assert.deepEqual(online(unblock).filter((t) => !/\bwithin 10 minutes\b/.test(t)), [], 'UNBLOCK: back online within 10 minutes, not at once');
  assert.ok(texts('blockSheet').some((t) => /^XXXXXXXX keep free matches and chat; only their coin actions are refused\.$/.test(t)), 'what old games keep');
  assert.match(js, /\n {2}const OLD = 'Old games \(1\.13\.0 and older\)';/);
  assert.deepEqual([...block, ...unblock].filter((t) => /\bplay\b/i.test(t) && !/\bonline play\b/i.test(t)), []);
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

test('one name for one thing: COINS is the deposit only; what is both wallets says COINS and DIAMONDS', () => {
  // (src/withdrawals.js and src/users.js write back_to only for an account that a withdrawal's
  // DIAMONDS went back to; a FORCE REFUND gives each entry fee back to the wallets it came from; a
  // BLOCK, an UNBLOCK and a recovery keep or move both wallets)
  const keys = Object.fromEntries([.../\n {2}const DETAIL_KEYS = \{([\s\S]*?)\n {2}\};/.exec(js)[1].matchAll(/\n {4}(\w+): '([^']*)',/g)].map((x) => [x[1], x[2]]));
  assert.deepEqual([keys.deposit, keys.winning, keys.back_to, keys.coins_back], ['COINS', 'DIAMONDS', 'DIAMONDS back to', 'Entry fees back'], 'the AUDIT LOG');
  assert.deepEqual(quoted().filter((t) => /\b(?:[Tt]heir|[Ii]ts|[Tt]he) coins\b/.test(t)), [], '"coins" for both wallets, or COINS in small letters');
  for (const name of ['blockSheet', 'unblockSheet']) assert.ok(quoted(body(name)).some((t) => /\bCOINS and DIAMONDS\b/.test(t)), name);
});

test('words that are true: a setting reaches the server within a minute and the phones within 5 minutes', () => {
  // (src/config.js: an isolate reads the settings at most every SETTINGS_TTL; scripts/server_api.gd:
  // a game asks for them every CFG_REFRESH_S while its lobby shows, every CFG_MAINT_S during a
  // maintenance; the relay applies chat_keep_h at its hourly alarm, relay/src/hub.js PRUNE_EVERY)
  assert.ok(SETTINGS_TTL <= 60 * 1000, 'the server');
  assert.equal(gameConst('scripts/server_api.gd', 'CFG_REFRESH_S'), 300, 'a phone in the lobby');
  assert.ok(gameConst('scripts/server_api.gd', 'CFG_MAINT_S') * 1000 + SETTINGS_TTL <= 2 * 60 * 1000, 'a phone in a maintenance');
  const page = quoted(body('pageSettings'));
  assert.ok(page.includes('No game update needed: the server follows a change within a minute, phones within 5 minutes.'), 'SETTINGS');
  const sheet = body('settingSheet');
  assert.match(sheet, /: `\$\{m\.title\} saved\. Phones follow within 5 minutes\.`;/, 'the message after a save');
  assert.ok(quoted(sheet).includes('Coins and new online matches close within a minute. Matches under way go on.'), 'MAINTENANCE set');
  assert.ok(quoted(sheet).includes('Coins and online matches open again within 2 minutes.'), 'MAINTENANCE ended');
  assert.match(js, /\n {4}chat_keep_h: \{[^\n]*what: '[^']*\. Applied within an hour\.'/, 'CHAT KEPT FOR');
  assert.equal(PRUNE_EVERY, 60 * 60 * 1000);
  // no word says a change is live everywhere sooner
  assert.deepEqual(quoted().filter((t) => /\blive within\b|\bgo live\b/i.test(t)), []);
});

test('words that are true: the panel never edits or deletes the AUDIT LOG (it makes no promise for the database)', () => {
  // (migrations/0007_admin.sql guards admin_log with nothing: whoever holds the Cloudflare account
  // can change it with wrangler; what is true is that no code of the panel ever does)
  assert.match(body('pageLog'), /h\('p\.lede', \{ text: 'Every change and login in this panel, newest first\. The panel never edits or deletes it\.' \}\)/);
  for (const f of readdirSync(new URL('../src/', import.meta.url))) {
    assert.doesNotMatch(readFileSync(new URL(`../src/${f}`, import.meta.url), 'utf8'), /\b(?:DELETE FROM|UPDATE|REPLACE INTO) admin_log\b/i, f);
  }
  assert.deepEqual(quoted().filter((t) => /\b(?:nobody|nothing|no one) can (?:edit|delete|change)\b/i.test(t)), []);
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

test("ROOMS: every why a room can end without a winner has words, the ones its players read (src/pay.js WHY)", () => {
  // (the panel shows an unknown why as its bare code; it may put "the" before the players' words)
  const m = js.match(/\n  const WHY = \{\n([\s\S]*?)\n  \};\n/);
  assert.ok(m, 'WHY was found in panel.js');
  const panel = Object.fromEntries([...m[1].matchAll(/^    ([a-z]+): '([^'\n]+)',$/gm)].map((x) => [x[1], x[2]]));
  assert.equal(Object.keys(panel).length, m[1].split('\n').filter((l) => !l.trim().startsWith('//')).length, 'every line read');
  assert.deepEqual(Object.keys(panel).sort(), Object.keys(WHY).sort(), 'one entry for each why of the server');
  const bare = (w) => w.replace(/^the /, '');
  for (const [why, words] of Object.entries(WHY)) assert.equal(bare(panel[why]), bare(words), why);
  // the words of the review of 11 Dec 2026 (MONEY_AUTO R8, R10, R13), as the players read them
  assert.deepEqual([panel.nostart, panel.unconfirmed, panel.split, panel.draw], [
    'no player was seen playing', 'the result was not confirmed', 'players did not agree', 'draw or no result',
  ]);
});

// The entries of one of panel.js's small tables (`    key: 'Text',` lines), in their order.
function table(name) {
  const m = new RegExp(`\\n  const ${name} = \\{\\n([\\s\\S]*?)\\n  \\};\\n`).exec(js);
  assert.ok(m, `${name} was found in panel.js`);
  return Object.fromEntries([...m[1].matchAll(/^ {4}(\w+): '([^'\n]+)',$/gm)].map((x) => [x[1], x[2]]));
}

test("REPORTS: a reporter's words and copied chat lines go in as text only, the lines marked as unchecked", () => {
  // (a report's words and lines are a player's text, sent unchecked: src/reports.js keeps them
  // as typed; h() puts { text } in as textContent; access.test.mjs refuses every other way in)
  const row = body('reportRow');
  assert.equal([...js.matchAll(/\.words\b/g)].length, 2, 'the words: only in reportRow');
  assert.match(row, /r\.words \? h\('p\.log-why', \{ text: `“\$\{r\.words\}”` \}\) : null,/);
  assert.equal([...js.matchAll(/\.lines\b/g)].length, 2, 'the copied lines: only in reportRow');
  assert.match(row, /r\.lines\.map\(\(t\) => h\('div\.entry', null, h\('span\.log-why', \{ text: t \}\)\)\)/);
  assert.ok(quoted(row).includes('Copied by the reporter: the server cannot check chat.'));
});

// One setting's entry in SET: its source.
function entry(key) {
  const m = js.match(new RegExp(`\\n    ${key}: \\{([\\s\\S]*?)\\n    \\},`));
  assert.ok(m, `${key} has its entry on SETTINGS`);
  return m[1];
}

test('words that are true: the settings that only the Cloudflare match host knows say so, in a group of their own', () => {
  const at = (f) => readFileSync(new URL(`../../match/src/${f}`, import.meta.url), 'utf8');
  const node = readdirSync(new URL('../../match/src/node/', import.meta.url)).map((f) => at(`node/${f}`)).join('\n');
  const keys = ['room_pass', 'net_stats', 'paid_rtt_cap_ms'];
  assert.match(js, new RegExp(`\\['ONLINE MATCHES ON CLOUDFLARE', \\[${keys.map((k) => `'${k}'`).join(', ')}\\]\\]`));
  assert.match(js, /\n {2}const CF_ONLY = 'Only for rooms on Cloudflare \(wa-match\): our own match server does not know this setting\.';\n/);
  for (const k of keys) {
    assert.match(entry(k), /\n {6}old: CF_ONLY,/, k);
    assert.ok(!node.includes(k), `our own match server (match/src/node) knows ${k} now: say so in panel.js (CF_ONLY)`);
  }
  assert.ok(!/\brttCap\b/.test(node), 'our own match server measures a paid join now: say so in panel.js (CF_ONLY)');
});

test('words that are true: what each switch of a match and of a paid room does today, in the new game and in the Godot versions', () => {
  // DIRECT WITH STRANGERS: the Godot versions' free matches go phone to phone; the new game plays every
  // online match on the match server
  assert.ok(quoted().includes('Godot versions only: a free match goes phone to phone with players who are not friends'));
  // FRIENDS ONLY: src/match.js meetingOf (NOBODY: 403 "nobody"; the block list counts, on or off)
  assert.ok(quoted(entry('match_friends_only')).includes('Quick matches obey DUEL CHALLENGES FROM: FRIENDS meets friends only, NOBODY cannot search.'));
  // REFUSE RE-SIGNED GAMES: only what a game reports is refused (src/match.js integrityOf), and a paid
  // room only where its create or join brings the report (src/challenges.js)
  const words = quoted(entry('match_integrity_refuse'));
  assert.ok(words.includes('A game that reports a signature that is not ours gets no quick match and no custom room.'), words.join(' | '));
  assert.ok(words.includes('Only a game that sends the report is refused; paid rooms too, once games send it there.'), words.join(' | '));
  // PAID ROOMS NEED VERSION: compared with the version NAME a game gave at its hello
  assert.ok(quoted(entry('paid_min_version')).includes("Never higher than the newest game's own version: that would keep everybody out."));
  // INBOX MESSAGES: the new game has the page that shows them, the Godot versions have none
  assert.ok(quoted(entry('notes')).includes('Only the new game has the page. On any money error turn it off at once.'));
  assert.ok(quoted(entry('relay_exact_subs')).includes('Every game version listens only so, the new game too: nothing changes for them.'));
});

test('words that are true: what the new game and the Godot versions say past the most paid rooms a day, past the spending limit, and for a room size that is not offered', () => {
  // (each game's own words: a change there asks for the panel's words again)
  const unity = readFileSync(new URL('../../../Unity/Assets/WolfArena/Scripts/Server/ServerApi.Answers.cs', import.meta.url), 'utf8');
  const godot = readFileSync(new URL('../../../scripts/server_api.gd', import.meta.url), 'utf8');
  const said = (src, re) => {
    const m = re.exec(src);
    assert.ok(m, `${re} was found`);
    return m[1];
  };
  // 429 "slow" {what: "paid_rooms"}
  const rooms = said(unity, /ROOMS_DAY_TEXT = "([^":]+): TRY AGAIN TOMORROW"/);
  assert.match(unity, /case "slow" when Said\(data, "what"\) == "paid_rooms":\n\s+return ROOMS_DAY_TEXT;/);
  const slow = said(godot, /\nconst ERR_TEXT := \{[\s\S]*?"slow": "([^"]+)"/);
  assert.ok(quoted(entry('paid_rooms_day_max')).includes(`Past it the new game says ${rooms}, Godot versions ${slow}.`));
  // 429 "slow" {why: "spend", msg}: the new game shows the server's words, which name the limit
  assert.match(unity, /case "slow" when Said\(data, "why"\) == "spend":[\s\S]{0,80}?return ServersWords\(data\);/);
  const orders = said(godot, /\nconst BUY_ERR_TEXT := \{"slow": "([^"]+)"/);
  assert.ok(quoted(entry('buy_day_max_inr')).includes(`Past it the new game says what the limit is, the Godot versions ${orders}.`));
  // 403 "off" {what: "paid_size"} on CREATE: the new game offers only the sizes of the settings; the Godot
  // versions do not read them, and 1.14.1 opens its notice for a part that is closed (its title)
  assert.ok(!godot.includes('paid_size'), 'the Godot game reads the sizes now');
  const page = (f) => readFileSync(new URL(`../../../scripts/${f}`, import.meta.url), 'utf8');
  assert.match(page('lobby_friends.gd'), /\nfunc _paid_error\([\s\S]*?\n\tif err in \["maintenance", "off"\]:\n\t\tLobbyCoins\.closed_notice\(/);
  assert.match(page('lobby_coins.gd'), /\nstatic func closed_notice\([^\n]*\n[^\n]*\n\tvar v := lobby\.dialogs\.open_modal\(ServerApi\.CLOSED_TEXT,/);
  const closed = said(godot, /\nconst CLOSED_TEXT := "([^"]+)"/);
  assert.ok(quoted(entry('paid_sizes')).includes(`The Godot versions still offer 1, 2 and 4; for a missing one 1.14.1 says ${closed}.`));
});

test('REPORTS says what a ban here stops: online matches of the new game, not those of the Godot versions', () => {
  // (the ticket of an online match of the new game reads the ban, src/match.js standingOf; the Godot
  // versions, 1.14.1 and older, ask for no ticket: only BLOCK on PLAYERS keeps their players out)
  const m = /\n {2}const BAN_SCOPE = \['([^']+)', '([^']+)'\];/.exec(js);
  assert.ok(m, 'BAN_SCOPE was found');
  assert.equal(`${m[1]} ${m[2]}`, 'A ban here stops online matches in the new game only. For players of the Godot versions (1.14.1 and older), use BLOCK on PLAYERS.');
  for (const name of ['pageReports', 'pageReport', 'banSheet']) assert.match(body(name), /\{ text: BAN_SCOPE\.join\(' '\) \}/, name);
});

test("REPORTS speaks the server's words: every reason, length, state and why the server writes", () => {
  const api = readFileSync(new URL('../../src/reports.js', import.meta.url), 'utf8');
  const check = readFileSync(new URL('../../src/reportcheck.js', import.meta.url), 'utf8');
  const sql = readFileSync(new URL('../../migrations/0014_reports.sql', import.meta.url), 'utf8');
  // the reasons in the game's words (its REPORT sheet), in the server's order
  assert.deepEqual(Object.keys(table('REASON_TEXT')), REPORT_REASONS);
  assert.equal(table('REASON_TEXT').leaving, 'QUITTING MATCHES ON PURPOSE');
  // BAN's lengths: the server's (0: for good)
  const lengths = /\n {2}const BAN_LENGTHS = \[([\s\S]*?)\n {2}\];/.exec(js);
  assert.ok(lengths, 'BAN_LENGTHS was found');
  assert.deepEqual([...lengths[1].matchAll(/\['(\d+)', '([^']+)'\]/g)].map((x) => Number(x[1])), BAN_DAYS);
  // every state a report can have; what a reporter reads, in MY REPORTS' words
  const states = [.../state TEXT NOT NULL DEFAULT 'open' CHECK \(state IN \(([^)]*)\)\)/.exec(sql)[1].matchAll(/'([a-z]+)'/g)].map((x) => x[1]);
  const look = /\n {2}const REPORT_LOOK = \{([^\n]*)\};/.exec(js);
  assert.ok(look, 'REPORT_LOOK was found');
  assert.deepEqual([...look[1].matchAll(/(\w+): \['/g)].map((x) => x[1]).sort(), [...states].sort());
  for (const [state, words] of [['action', 'ACTION TAKEN'], ['clear', 'NO VIOLATION FOUND'], ['closed', 'CLOSED']]) {
    assert.match(look[1], new RegExp(`${state}: \\['${words}'`), state);
    assert.match(api, new RegExp(`\\n// {3}\\w+ +${words}\\b`), `${words}: the reporter's word`);
  }
  // every why: the rules of decide() (owner('...')), the held ban, the verdicts the owner gets
  const whys = new Set([...api.matchAll(/\bowner\('([a-z]+)'/g), ...api.matchAll(/\bwhy: '([a-z]+)'/g)].map((x) => x[1]));
  for (const v of [...check.matchAll(/\bverdict: '([a-z]+)'/g)].map((x) => x[1])) if (v !== 'ban' && v !== 'clear') whys.add(v);
  assert.ok(whys.size >= 12, `the whys were read (${whys.size})`);
  const waits = table('WAITS');
  assert.deepEqual([...whys].filter((w) => !waits[w]), [], 'a why without words');
});

test('GIFTS: a page of its own in the menus; TOP asks for at most the days GET gifts/top reads', () => {
  assert.match(js, /\n {4}\['gifts', 'GIFTS', 'gift'\],\n/, 'the side bar');
  assert.match(js, /\n {4}\['gifts', 'GIFTS', 'gift', '[^'\n]+'\],\n/, 'MORE');
  assert.match(js, /\n {4}gifts: \{ title: 'GIFTS', nav: 'gifts', [^\n]*page: pageGifts \},\n/, 'its page');
  assert.match(js, new RegExp(`\\n {2}const TOP_DAYS = ${TOP_DAYS};`));
});

test('GIFTS: REVERSE takes from COINS only and says so; the AUDIT LOG names REVERSE and GIFT SWITCHES', () => {
  assert.ok(quoted(body('reverseSheet')).some((t) => /^Takes the amount from XXXXXXXX's COINS \(never DIAMONDS\) and gives it to XXXXXXXX\.$/.test(t)));
  assert.ok(quoted(body('reverseSheet')).includes('The panel cannot undo a REVERSE.'));
  assert.match(js, /\n {4}\['gift_back', 'GIFT REVERSED'\],\n {4}\['gift_block', 'GIFT SWITCHES'\],\n/, 'ACTIONS');
  assert.match(js, /\n {4}gift_back: \['[a-z]+', '[a-z]+'\],\n {4}gift_block: \['[a-z]+', '[a-z]+'\],\n/, 'ACTION_LOOK');
});

test("the player page: COINS BOUGHT (THIS ACCOUNT) is what its 'buy' rows bought (GET user: gift), its GIFTS card, GIFT SWITCHES and the gifts with REVERSE", () => {
  const page = body('pageUser');
  assert.match(page, /\['COINS BOUGHT \(THIS ACCOUNT\)', d\.gift \? num\(d\.gift\.bought\) : null\],/, 'DETAILS');
  assert.ok(!page.includes('paid_coins'), 'never the legacy column paid_coins');
  assert.match(page, /giftBadges\(d\.gift\)/, 'NO GIFT SENDING / NO GIFT GETTING by the name');
  assert.match(page, /button\('GIFT SWITCHES', [^\n]*giftSwitchesSheet\(a, d\.gift, reload\)/, 'the action');
  assert.match(page, /main\.push\(giftCard\(d\.gift\)\)/, 'the GIFTS card');
  assert.match(page, /api\('GET', 'gifts', \{ pid: id \}\)/, 'the GIFTS tab reads GET gifts (rows that REVERSE can name)');
  assert.match(page, /row: \(g\) => giftRow\(g, reload\)/);
  const card = quoted(body('giftCard'));
  for (const k of ['CAN STILL SEND', 'CAN SEND NOW', 'WAITING', 'SENT', 'GOT']) assert.ok(card.includes(k), k);
  assert.ok(card.includes('MINUS does not change what this player can send. To stop gifts, use GIFT SWITCHES.'));
});

test('WITHDRAWALS: the gifts a player got and its paid-room wins, over the days GET withdrawals counts', () => {
  assert.match(js, new RegExp(`\\n {2}const GIFTS_SEEN_D = ${GIFTS_SEEN_D};`));
  const row = body('wdRow');
  assert.match(row, /w\.gifts_in > 0 \? h\('div\.meta', \{ text: `Got \$\{num\(w\.gifts_in\)\} coins as gifts from \$\{plural\(w\.gifts_from, 'player', 'players'\)\} in \$\{GIFTS_SEEN_D\} days` \}\)/);
  assert.match(row, /w\.won > 0\s*\? h\('div\.meta', null, `Won \$\{num\(w\.won\)\} coins in \$\{GIFTS_SEEN_D\} days\. `, `In those rooms, players who never bought coins paid \$\{num\(w\.won_free\)\} coins\.`\)/);
});
