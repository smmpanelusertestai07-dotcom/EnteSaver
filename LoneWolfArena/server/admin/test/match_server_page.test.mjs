// SETTINGS, MATCH SERVER (the setting match_host): the owner chooses where new matches are made, sees what is chosen,
// and changes it back by choosing. No RESET here: wa-api looks at when it was changed last (src/match.js).
import { after, before, test } from 'node:test';
import assert from 'node:assert/strict';
import { MIN, T0, clock, q1 } from '../../test/helpers.mjs';
import { settings } from '../../src/settings.js';
import { adminEnv, loggedIn, logRows } from './helpers.mjs';
import { openPage } from './page.mjs';

before(() => clock.set(T0));
after(() => clock.restore());

test('MATCH SERVER: chosen, shown, kept with its time, and changed back by choosing', async () => {
  const env = adminEnv({ TEST_MODE: 'false' }, {});
  const page = await openPage(env, await loggedIn(env), '#/settings');
  const card = () => [...page.doc.querySelectorAll('.set')].find((x) => page.text(x).startsWith('MATCH SERVER'));
  assert.match(page.text(card()), /CLOUDFLARE$/, 'as it is before anyone chose');
  for (const [name, value, before] of [['OWN MACHINE', 'node', 'CLOUDFLARE'], ['CLOUDFLARE', 'cf', 'OWN MACHINE']]) {
    clock.add(MIN);
    await page.press('CHANGE', card());
    assert.ok(!page.names().includes('RESET TO DEFAULT'));
    page.type('NEW VALUE', value);
    await page.press('REVIEW');
    assert.match(page.text(page.sheet()), new RegExp(`NOW\\s*${before}\\s*NEW\\s*${name}`));
    await page.press('YES, SAVE');
    assert.ok(!page.sheet(), 'saved');
    assert.match(page.text(card()), new RegExp(name));
    assert.deepEqual(q1(env, "SELECT v, at, by FROM config WHERE k = 'match_host'"), { v: JSON.stringify(value), at: Date.now(), by: 'owner' });
    clock.add(MIN);
    assert.equal((await settings(env, Date.now())).match_host, value);
  }
  assert.deepEqual(logRows(env, 'setting').map((x) => x.detail), [{ before: 'cf', after: 'node' }, { before: 'node', after: 'cf' }]);
});
