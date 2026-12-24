// The game's own Privacy and Terms on the old link (src/page.js renderLegal): what stands there while the new texts are a draft,
// and once they are final. The words themselves: ../../test/legal.test.mjs.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { ORIGIN, dlEnv, get, makeBuild, page, publish } from './helpers.mjs';
import { LEGAL } from '../src/legal_texts.js';
import { made, source } from '../../tools/legal.mjs';

const text = (html) => html.replace(/<[^>]+>/g, ' ').replace(/&gt;/g, '>').replace(/&quot;/g, '"').replace(/&#39;/g, "'").replace(/&amp;/g, '&').replace(/\s+/g, ' ');
const file = (p) => readFileSync(new URL(`../../../${p}`, import.meta.url), 'utf8');
const BRAND = { ...JSON.parse(file('server/site/brand.json')), name: 'Kelpvarn', domain: 'kelpvarn.example', match_host: '' };
const YES = Object.fromEntries(['privacy', 'terms'].map((n) => [n, { ...source(n), from: '2026-12-27' }]));
const FINAL = JSON.parse(/export const LEGAL = ([\s\S]*);\n$/.exec([...made(YES, BRAND)].at(-1)[1])[1]);

test('the privacy page names the code for the phone from the first day on, in the words of the source and of what the server does', () => {
  for (const texts of [null, FINAL]) {
    const said = text(page.renderLegal('privacy', texts));
    assert.ok(said.includes(page.PHONE_CODE));
    assert.ok(said.includes('its own Privacy Notice holds: in the game, SETTINGS > ACCOUNT.'));
  }
  assert.ok(file('legal/privacy_en.txt').includes(`\n${page.PHONE_CODE}\n`), 'the same sentence as the source');
  assert.match(file('server/src/restore.js'), /DELETE FROM restores WHERE pid = \?1[\s\S]*DELETE FROM phones WHERE phone IN/, 'DELETE MY DATA deletes both');
  assert.match(file('scripts/device_restore.gd'), /"\/v1\/restore\/save"/, 'the old game sends the copy too, and with it the server writes the code');
});

test('while the texts are a draft no word of them is on this link: the new terms have no page, the privacy page only the game of today', () => {
  assert.equal(page.renderLegal('terms', null), null);
  assert.doesNotMatch(text(page.renderLegal('privacy', null)), /THE NEW VERSION|16 or older|Grievance/);
});

test('once they are final both pages show every line of them, and no hole', () => {
  for (const n of ['privacy', 'terms']) {
    const said = text(page.renderLegal(n, FINAL));
    assert.match(said, /THE NEW VERSION, FROM 27\.12\.2026/);
    for (const [h, lines] of FINAL[n].parts) for (const l of [h, ...lines]) assert.ok(said.includes(l.replace('{OFFICER}', '(the name follows with the launch)')), l);
    assert.doesNotMatch(said, /[{}]|undefined/);
  }
});

test('the two pages answer under the secret link only, and the small print leads to them', async () => {
  const env = dlEnv();
  await publish(env, makeBuild());
  const home = (await get(env, '')).text;
  assert.match(home, /<a href="privacy">What the game itself keeps<\/a>/);
  assert.equal(/<a href="terms">/.test(home), Boolean(LEGAL));
  const r = await get(env, 'privacy');
  assert.equal(r.status, 200);
  assert.match(r.headers.get('content-type'), /text\/html/);
  assert.ok(text(r.text).includes(page.PHONE_CODE));
  assert.equal((await get(env, 'terms')).status, LEGAL ? 200 : 404);
  assert.equal((await get(env, `${ORIGIN}/privacy`)).status, 404);
});
