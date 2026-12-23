// The game's own Privacy Notice and Terms of Use on the site, /<TOKEN>/privacy and /<TOKEN>/terms:
// word for word LoneWolfArena/legal/ (the files the game itself is held to, LoginTests.cs), short
// enough to be read, up while the store is down, and as private and plain as the landing page.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { describe, test } from 'node:test';
import { FILES, LEGAL_DIR, OUT, appContact, legalModule, readLegal } from '../tools/legal_texts.mjs';
import { ASSETS, BASE, TOKEN, dlEnv, get, page } from './helpers.mjs';
// the keeping times the notice states, each where it is decided
import { KEEP_DAYS } from '../../backup/src/snapshot.js';
import { SAMPLES_DAYS } from '../../backup/src/prune.js';
import { BAN } from '../../match/src/core/anticheat.js';
import { KEEP_MAX } from '../../relay/src/hub.js';
import { CHAT_KEEP_H, IP_KEEP_DAYS } from '../../src/config.js';
import { REPORTS_KEEP_D } from '../../src/reports.js';

const { renderLegal, renderPage, GAME_TEXTS } = page;
const file = (name) => readFileSync(new URL(FILES[name], LEGAL_DIR), 'utf8');
const count = (text) => text.split(/\s+/).filter(Boolean).length;

// a page's text a person reads, a line for each heading and paragraph of <main>
const lines = (html) =>
  [.../<main id="main">([\s\S]*?)<\/main>/.exec(html)[1].matchAll(/<(h1|h2|p)(?: class="[^"]*")?>([\s\S]*?)<\/\1>/g)].map((x) =>
    x[2].replace(/&#39;/g, "'").replace(/&quot;/g, '"').replace(/&lt;/g, '<').replace(/&gt;/g, '>').replace(/&amp;/g, '&'));

describe('the Privacy Notice and the Terms of Use', () => {
  test('src/legal_texts.js is what tools/legal_texts.mjs makes from LoneWolfArena/legal/ (run it after changing a file there)', () => {
    assert.equal(readFileSync(OUT, 'utf8'), legalModule());
  });

  test('each has an address of its own under the token, and shows its file word for word, line for line', async () => {
    assert.deepEqual(Object.keys(FILES).sort(), GAME_TEXTS.map(([href]) => href).sort());
    const words = { contact: appContact() || 'the person who gave you this test version' };
    for (const name of Object.keys(FILES)) {
      const { status, headers, text } = await get(dlEnv(), BASE + name);
      assert.equal(status, 200, name);
      assert.equal(headers.get('content-type'), 'text/html; charset=utf-8', name);
      const want = file(name).replace(/\{contact: [^}]*\}/, words.contact).split('\n').filter(Boolean);
      assert.deepEqual(lines(text), want, name);
      assert.doesNotMatch(text, /[{}]/, name);
    }
    assert.equal(file('privacy').match(/\{contact: ([^}]*)\}/)[1], 'the person who gave you this test version');
  });

  test('a contact address, once there is one, stands in the notice in place of those words', () => {
    const said = readLegal(file('privacy'), 'THE ADDRESS THERE WILL BE');
    const line = said.parts.flatMap(([, l]) => l).filter((l) => l.includes('THE ADDRESS THERE WILL BE'));
    assert.equal(line.length, 1);
    assert.match(line[0], /^Ask or complain: write to THE ADDRESS THERE WILL BE with your player ID\.$/);
    assert.ok(!JSON.stringify(said).includes('who gave you'));
    assert.throws(() => readLegal('A TITLE\nA line.\n\nA PART\nOne {contact} with no words'), /brace/);
    assert.throws(() => readLegal('A TITLE\nA line.\n\n\nA PART\nTwo empty lines before it'), /stray/);
    assert.throws(() => readLegal('A TITLE\nA line.\n\nA PART ALONE'), /without a heading/);
  });

  test('short enough to be read: the notice at most 650 words in 8 parts, the Terms 350', () => {
    const privacy = readLegal(file('privacy'));
    assert.ok(count(file('privacy')) <= 650, `${count(file('privacy'))} words`);
    assert.ok(privacy.parts.length <= 8, `${privacy.parts.length} parts`);
    assert.ok(count(file('terms')) <= 350, `${count(file('terms'))} words`);
  });

  test('every time the servers decide is the one in their code', () => {
    const said = file('privacy');
    const day = 24 * 3600 * 1000;
    const [first, second, ...more] = BAN.DAYS;
    assert.deepEqual([first, more], [1, []]);
    for (const line of [
      `your public room: so others find you. ${KEEP_MAX / day} days at most after your last visit.`,
      `to repair the game. ${SAMPLES_DAYS} days.`,
      `Kept only as a scrambled code, ${IP_KEEP_DAYS} days.`,
      `in case a server breaks. ${KEEP_DAYS / 7} weeks; coin history: no end date.`,
      `We keep it ${REPORTS_KEEP_D} days and never tell them who sent it.`,
    ]) assert.ok(said.includes(line), line);
    for (const text of [said, file('terms')]) assert.ok(text.includes(`${first} day, then ${second} days, then for good.`));
    assert.equal(CHAT_KEEP_H, 24); // "waits about a day on our server"
    assert.match(said, /^Your last message to an offline friend waits about a day on our server\.$/m);
  });

  test('up while the store is down, and nothing is read from it; HEAD has no body, any other method is refused', async () => {
    const env = dlEnv();
    env.KV.fail = new Error('down');
    for (const name of Object.keys(FILES)) {
      assert.equal((await get(env, BASE + name)).status, 200, name);
      const head = await get(env, BASE + name, { method: 'HEAD' });
      assert.deepEqual([head.status, head.text], [200, ''], name);
      assert.equal((await get(env, BASE + name, { method: 'POST' })).status, 405, name);
      for (const near of [`${name}/`, name.toUpperCase(), `${name}.txt`, `${name}_en.txt`]) {
        assert.equal((await get(env, BASE + near)).status, 404, near);
      }
    }
    assert.deepEqual(env.KV.reads, []);
  });

  test('as private and plain as the landing page: no script, no cookie, nothing from elsewhere, never the token, out of search engines', async () => {
    for (const name of Object.keys(FILES)) {
      const { headers, text } = await get(dlEnv(), BASE + name);
      assert.doesNotMatch(text, /<script|<iframe|<form|<object|<embed|\son[a-z]+=|\sstyle=|javascript:/i, name);
      assert.match(headers.get('content-security-policy'), /^default-src 'none'; img-src 'self'; style-src 'self'; font-src 'self';/, name);
      assert.equal(headers.get('set-cookie'), null, name);
      assert.equal(headers.get('cache-control'), 'no-store', name);
      assert.match(text, /<meta name="robots" content="noindex, nofollow, noarchive, nosnippet, noimageindex">/, name);
      assert.ok(!text.includes(TOKEN), name);
      const addresses = [...text.matchAll(/\s(?:href|src|srcset)="([^"]*)"/g)].map((x) => x[1]);
      for (const a of addresses) {
        assert.ok(a === './' || a === '#main' || GAME_TEXTS.some(([href]) => href === a) || Object.hasOwn(ASSETS, /^s\/([^?]+)\?v=[0-9a-f]{10}$/.exec(a)?.[1]), `${name}: ${a}`);
      }
      assert.ok(addresses.length > 6, name);
    }
  });

  test('one h1, a title of its own, and a way back; the landing page and each text lead to both', () => {
    for (const [name, words] of GAME_TEXTS) {
      const html = renderLegal(name);
      assert.equal(html.match(/<h1>/g).length, 1, name);
      assert.match(html, new RegExp(`<title>Wolf Arena · ${words}</title>`), name);
      assert.match(html, /<a class="brand" href="\.\/">/, name);
    }
    for (const html of [renderPage(null), ...GAME_TEXTS.map(([name]) => renderLegal(name))]) {
      assert.match(html, /<nav class="foot-nav" aria-label="The game's own texts"><a href="terms">Terms of Use<\/a><a href="privacy">Privacy Notice<\/a><\/nav>/);
    }
  });
});
