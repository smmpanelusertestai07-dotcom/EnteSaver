// The game's PRIVACY POLICY and TERMS OF USE (LoneWolfArena/legal/, tools/legal.mjs): the made files are what the tool writes,
// no page shows a hole, a draft and the name of a person stay where they are, and every number a text says is the number of
// the code. The game's own numbers (matches, chat lines, report lines) are held by Unity's LegalTextsTests.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { COINS_FILE, DL_FILE, GAME_FILE, LIMITS, TEXTS, coinsFile, filled, gameFile, made, namesOf, parse, siteFile, source, websiteFile, words } from '../tools/legal.mjs';
import { legalHtml, legalText } from '../site/pages/legal.mjs';
import { siteOf } from '../site/src/brand.js';
import { REPORTS_KEEP_D } from '../src/reports.js';
import { KEEP_D } from '../src/support.js';
import { NOTE_KEEP_D } from '../src/notify.js';
import { CHAT_KEEP_H, IP_KEEP_DAYS, WITHDRAWS_PER_DAY, WITHDRAW_AMOUNTS, WITHDRAW_MIN_BOUGHT } from '../src/config.js';
import { KEEP_MAX } from '../relay/src/hub.js';
import { KEEP_DAYS } from '../backup/src/snapshot.js';
import { SAMPLES_DAYS } from '../backup/src/prune.js';
import { BAN } from '../match/src/core/anticheat.js';
import { LIMITS as ROOM } from '../match/src/core/room.js';

const file = (path) => readFileSync(new URL(`../../${path}`, import.meta.url), 'utf8');
const RAW = JSON.parse(file('server/site/brand.json'));
const T = Object.fromEntries(TEXTS.map((n) => [n, source(n)]));
const YES = Object.fromEntries(TEXTS.map((n) => [n, { ...T[n], from: '2026-12-27' }])); // as after the yes
// names nobody uses, as long as a name may be: 23 letters in three words, a company of two, an officer of three
const BRAND = { ...RAW, name: 'Kelpvarn Dowkum Gromvan', short_name: 'Kelpvarn', studio: 'Ombrel Works', domain: 'kelpvarn.example', match_host: 'Example Cloud',
  contact: { ...RAW.contact, mail: 'support', complaints_officer: 'Asha Devi Example' } };
const NAMES = namesOf(BRAND);
const NONE = { NAME: '', DOMAIN: '', CONTACT: '', MATCH_HOST: '' };
const lines = (t) => [t.note, ...t.parts.flatMap(([h, ls]) => [h, ...ls])];
const all = (t) => lines(t).join('\n');

test('the made files are what the tool writes from the source: node tools/legal.mjs after every change', () => {
  for (const [path, content] of made()) assert.equal(file(path), content, `${path} is not what tools/legal.mjs writes`);
  assert.deepEqual([...made().keys()], [GAME_FILE, COINS_FILE, siteFile('privacy'), siteFile('terms'), DL_FILE]);
});

test('short enough to be read: the words and parts of both texts, with every name at its longest', () => {
  for (const n of TEXTS) {
    const t = filled(T[n], NAMES);
    const long = { ...t, parts: t.parts.map(([h, ls]) => [h, ls.map((l) => l.replace('{OFFICER}', BRAND.contact.complaints_officer))]) };
    assert.ok(words(long) <= LIMITS[n][0], `${n}: ${words(long)} words, at most ${LIMITS[n][0]}`);
    assert.equal(t.parts.length, LIMITS[n][1], n);
  }
});

test('with a name that is not known yet no page shows a hole: its sentences say it in other words', () => {
  for (const names of [NONE, NAMES, ...Object.keys(NONE).map((k) => ({ ...NAMES, [k]: '' })), ...Object.keys(NONE).map((k) => ({ ...NONE, [k]: NAMES[k] }))]) {
    for (const n of TEXTS) {
      const t = filled(T[n], names);
      for (const l of lines(t)) {
        assert.doesNotMatch(l.replace('{OFFICER}', 'X'), /[{}<>]|undefined|\s{2}|\s$|^\s|\s[.,;:]|\bto [.,;:]|\bor [.,;:]/, l);
        assert.ok(/[.?")]$/.test(l) || l === l.toUpperCase(), `a sentence with no end: ${l}`);
      }
      assert.equal(all(t).includes('@'), names.CONTACT !== '', 'the address, or no word of one');
      if (!names.CONTACT) assert.doesNotMatch(all(t), /\bMails to\b|[Ww]rite to (?!SUPPORT)/);
    }
  }
  assert.match(all(filled(T.terms, NONE)), /Is your ban wrong\? Write to SUPPORT; a person looks at it\.[\s\S]*Is something in this game yours\? Write to SUPPORT\. We answer within 7 days\./);
  assert.match(all(filled(T.privacy, NONE)), /officer, for everybody: \{OFFICER\}, through SUPPORT\. We confirm/);
  assert.match(all(filled(T.privacy, NONE)), /Cloudflare runs our servers; some stand outside India\./);
  assert.match(all(filled(T.privacy, NAMES)), /Cloudflare runs our servers, Example Cloud the match server; some stand outside India\./);
  assert.deepEqual(namesOf(RAW).NAME, RAW.name === 'NAME' ? '' : RAW.name, 'a placeholder is no name');
  assert.equal(NAMES.CONTACT, 'support@kelpvarn.example');
});

test('a draft stays in the test builds of the game: the website shows its short note, the old link nothing', () => {
  const draft = made(Object.fromEntries(TEXTS.map((n) => [n, { ...T[n], from: null }])), BRAND);
  for (const n of TEXTS) {
    assert.match(draft.get(siteFile(n)), /^status: draft\n[\s\S]*This is a short note about this website\./);
    assert.ok(!draft.get(siteFile(n)).includes('16 or older') && !draft.get(siteFile(n)).includes('player ID,'));
  }
  assert.match(draft.get(DL_FILE), /export const LEGAL = null;/);
  assert.match(draft.get(GAME_FILE), /public const string FINAL = "";/);
  const yes = made(YES, BRAND);
  assert.match(yes.get(GAME_FILE), /public const string FINAL = "2026-12-27";/);
  for (const n of TEXTS) assert.equal(legalText(yes.get(siteFile(n))).from, '2026-12-27');
  // one yes for both: a final text beside a draft is no release
  assert.match(gameFile({ ...YES, terms: { ...YES.terms, from: null } }, NAMES), /FINAL = "";/);
});

test('the website shows every line of the two texts, with a link for each mail address and its own parts under them', () => {
  const s = siteOf(BRAND);
  for (const n of TEXTS) {
    const { title, body } = legalText(websiteFile(n, YES[n], NAMES));
    assert.equal(title, n === 'privacy' ? 'Privacy' : 'Terms');
    const html = legalHtml(s, body);
    const text = html.replace(/<!--[\s\S]*?-->|<\/?a\b[^>]*>/g, '').replace(/<[^>]+>/g, '\n').replace(/&(amp|quot|#39);/g, (_, k) => ({ amp: '&', quot: '"', '#39': "'" })[k]);
    const t = filled(T[n], NAMES);
    for (const l of [t.note, ...t.parts.flatMap(([, ls]) => ls)]) assert.ok(text.split('\n').includes(l.replace('{OFFICER}', 'Asha Devi Example')), l);
    assert.equal((html.match(/<h2 /g) || []).length, t.parts.length + 2);
    assert.doesNotMatch(text, /[{}]/);
    assert.match(html, /<h2 id="this-website">/);
    assert.ok(!/@/.test(html.replace(/<!--email_off-->.*?<!--\/email_off-->/g, '')), 'a mail address that is no link');
  }
  assert.match(legalHtml(s, legalText(websiteFile('privacy', YES.privacy, NAMES)).body), /<h2 id="delete-my-account">Delete my account<\/h2>/);
});

test('no made file holds the name of a person: every one keeps the bracket, whatever brand.json or private.json says', () => {
  for (const texts of [T, YES]) {
    for (const [path, content] of made(texts, BRAND)) {
      assert.ok(!content.includes('Asha'), path);
      if (path === GAME_FILE) assert.equal(content.split('{OFFICER}').length, 3, 'once in the text, once in the comment that says so');
    }
  }
  assert.match(websiteFile('privacy', YES.privacy, NAMES), /officer, for everybody: \{officer\}, through SUPPORT or \{mail\}\./);
  // in the repository as it is: a name in the bracket's place is a made file that differs, and so the first test here fails
  assert.match(file(GAME_FILE), /officer, for everybody: \{OFFICER\}, through SUPPORT/);
  assert.match(file('server/site/.gitignore'), /^private\.json$/m);
  assert.doesNotMatch(file('server/tools/legal.mjs'), /readFileSync\([^)]*private|read\('server\/site\/private/, 'the tool never opens the file with the name');
});

test('the tool says in plain words what is wrong with a source', () => {
  const ok = 'status: final 2026-12-27\n\nTITLE\n{NAME}, 27 December 2026.\n\nPART\nA line.\n';
  assert.equal(parse(ok).from, '2026-12-27');
  assert.equal(parse(ok.replace('final 2026-12-27', 'draft')).from, null);
  for (const [text, why] of [
    [ok.replace('status: final 2026-12-27', 'status: soon'), /first line is "status: draft"/],
    [ok.replace('27 December', '28 December'), /the status says 27 December 2026, the line under the title another day/],
    [ok.replace('A line.', 'By {OWNER}.'), /no word is known for \{OWNER\}/],
    [ok.replace('A line.', 'By {NAME.'), /no word is known for \{NAME\./],
    [ok.replace('PART', 'Part'), /a part is a heading in capitals/],
    [ok.replace('A line.', 'A  line.'), /a part is a heading in capitals/],
  ]) assert.throws(() => parse(text), why);
  assert.throws(() => coinsFile('no such line', NAMES), /exactly one line/);
  assert.match(coinsFile('  public const string CONTACT = "";   // x\n', NAMES), /^ {2}public const string CONTACT = "support@kelpvarn\.example"; {3}\/\/ x\n$/);
});

test('every number of the texts is the number of the servers', () => {
  const p = all(T.privacy);
  const t = all(T.terms);
  const says = (text, words_) => assert.ok(text.includes(words_), words_);
  says(p, `Questions to SUPPORT (your words, player ID, game version, phone model): ${KEEP_D} days after we close them.`);
  says(p, `Messages in your INBOX: ${NOTE_KEEP_D} days. Your last message to an offline friend: about ${CHAT_KEEP_H} hours. Reports about players: ${REPORTS_KEEP_D} days.`);
  says(p, `at most ${KEEP_MAX / 86_400_000} days after your last visit.`);
  says(p, `to repair the game: ${SAMPLES_DAYS} days.`);
  says(p, `only as a scrambled code, ${IP_KEEP_DAYS} days.`);
  says(p, `up to ${KEEP_DAYS / 7} weeks longer.`);
  assert.deepEqual([...WITHDRAW_AMOUNTS], [100]);
  says(t, `1 diamond = Rs 1, ${WITHDRAW_AMOUNTS[0]} at a time, up to ${WITHDRAWS_PER_DAY} times a day, and only after you bought coins for at least Rs ${WITHDRAW_MIN_BOUGHT}.`);
  says(t, `The server bans cheating by itself: ${BAN.DAYS[0]} day, then ${BAN.DAYS[1]} days, then for good.`);
  assert.equal(BAN.DAYS.length, 2);
  says(t, `stays offline for ${ROOM.HOLD_MS / 1000} seconds loses.`);
});

test('the policy names what the reinstall copy leaves on the server, and what takes it away', () => {
  const p = all(T.privacy);
  assert.ok(p.includes('Copy of your progress only this phone can open, a code for the phone and its player IDs, for reinstalls and lost coins: until DELETE MY DATA.'));
  assert.ok(p.includes('clears this phone and, on our servers, only your card, waiting messages, progress copy and phone code.'));
  assert.match(file('server/src/restore.js'), /'DELETE FROM restores WHERE pid = \?1', `DELETE FROM phones WHERE phone IN/);
});
