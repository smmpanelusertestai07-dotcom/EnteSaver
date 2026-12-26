// The old link once the game lives at its own website (src/page.js NEW_HOME, renderMoved): the old game opens no
// address but this one, so its page stays, as the way there.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { dlEnv, get, makeBuild, page, publish } from './helpers.mjs';
import { LEGAL } from '../src/legal_texts.js';

const HOME = 'https://kelpvarn.example';
const text = (html) => html.replace(/<wbr>/g, '').replace(/<[^>]+>/g, ' ').replace(/&gt;/g, '>').replace(/&#39;/g, "'").replace(/&amp;/g, '&').replace(/\s+/g, ' ');
const links = (html) => [...html.matchAll(/<a\b[^>]*\bhref="([^"]*)"/g)].map((m) => m[1]);
const SMALL_PRINT = LEGAL ? ['terms', 'privacy'] : ['privacy'];

async function opened(env, build = makeBuild()) {
  await publish(env, build);
  return get(env, '');
}

test('the new home is empty or the website of brand.json, nothing else, and the page takes it from there', () => {
  const { domain } = JSON.parse(readFileSync(new URL('../../site/brand.json', import.meta.url), 'utf8'));
  assert.ok(page.NEW_HOME === '' || page.NEW_HOME === `https://${domain}`, `NEW_HOME is "${page.NEW_HOME}": write "" or "https://<domain>", the domain of site/brand.json`);
  assert.equal(page.homeOf({}), page.NEW_HOME, 'and in a form the page takes');
});

test('until it is set, and with anything that is not a website\'s bare address, the page offers the file as ever', async () => {
  const build = makeBuild();
  const today = (await opened(dlEnv(), build)).text;
  assert.match(today, /DOWNLOAD/);
  for (const not of ['', 'kelpvarn.example', 'http://kelpvarn.example', `${HOME}/`, `${HOME}/x`, `${HOME}?a=1`, 'https://kelpvarn', 'https://a"b.example', 'https://me@kelpvarn.example', 7]) {
    assert.equal(page.homeOf({ NEW_HOME: not }), '', String(not));
    assert.equal((await opened(dlEnv({ NEW_HOME: not }), build)).text, today, String(not));
  }
});

test('once it is set the page is one line and one button that lead there, whatever lies in the store', async () => {
  const none = await get(dlEnv({ NEW_HOME: HOME }), '');
  const some = await opened(dlEnv({ NEW_HOME: HOME }));
  const down = await get(dlEnv({ NEW_HOME: HOME, KV: { get: async () => { throw new Error('down'); }, getWithMetadata: async () => { throw new Error('down'); } } }), '');
  for (const r of [none, some, down]) {
    assert.equal(r.status, 200);
    assert.equal(r.text, none.text);
  }
  assert.equal(text(none.text).split(`The game has a new home: ${HOME} `).length, 2, 'the line, once');
  assert.equal((none.text.match(/<a class="btn /g) ?? []).length, 1, 'one button');
  assert.deepEqual(links(none.text), [`${HOME}/`, ...SMALL_PRINT]);
  assert.doesNotMatch(none.text, /\.apk|download|install|undefined/i);
  assert.equal(none.headers.get('referrer-policy'), 'no-referrer', 'the website is not told the secret address of this page');
});

test('the small print stays under the old link: what this link keeps, and no link of it leads nowhere', async () => {
  const env = dlEnv({ NEW_HOME: HOME });
  const build = makeBuild();
  await publish(env, build);
  const r = await get(env, 'privacy');
  assert.equal(r.status, 200);
  for (const l of [page.PHONE_CODE, ...page.PRIVACY]) assert.ok(text(r.text).includes(l), l);
  assert.deepEqual(links(r.text), ['./', ...SMALL_PRINT]);
  assert.equal((await get(env, 'terms')).status, LEGAL ? 200 : 404);
  assert.equal((await get(env, build.entry.name)).status, 200, 'the file keeps its address');
});
