// HOME's THE WATCH (src/home.js): what wa-watch saw last, read from its own database (the binding WATCH) with SELECTs only;
// nothing is said of it without the binding; HOME loads when it does not answer. Then the page: a red line for each
// thing that is wrong, in the watch's own words, and one when the watch itself has stopped.
import assert from 'node:assert/strict';
import { describe, test } from 'node:test';
import { BASE, ORIGIN, admin, adminEnv, loggedIn } from './helpers.mjs';
import { runPanel, textsOf } from './minidom.mjs';
import { ownDb } from '../../watch/test/helpers.mjs';

const MIN = 60000;

/** The watch's database with these checks in it: [id, state, kind, how many bad looks in a row, since, numbers]. */
function saw(at, ...rows) {
  const db = ownDb();
  const put = db.db.prepare('INSERT INTO checks (id, state, kind, at, since, bad_n, bad_kind, bad_since, n) VALUES (?1, ?2, ?3, ?4, ?5, ?6, ?3, ?5, ?7)');
  for (const [id, state, kind, n, since, numbers = {}] of rows) put.run(id, state, kind, at, since, n, JSON.stringify(numbers));
  const { prepare } = db;
  db.prepare = (sql) => {
    if (!/^\s*SELECT\b/i.test(sql)) throw new Error(`the panel only reads here: ${sql.slice(0, 60)}`);
    return prepare.call(db, sql);
  };
  return db;
}

const homeOf = async (env) => (await (await loggedIn(env)).get('home')).body;
async function pageOf(env) {
  const b = await loggedIn(env);
  const p = runPanel({
    hash: '#/home',
    fetch: async (url, init) => {
      const headers = new Headers(init.headers);
      for (const [k, v] of [['cookie', `__Host-wa_admin=${b.cookie}`], ['sec-fetch-site', 'same-origin'], ['cf-connecting-ip', b.ip], ['user-agent', b.ua]]) headers.set(k, v);
      if (init.method === 'POST') headers.set('origin', ORIGIN);
      return admin.fetch(new Request(BASE + url, { method: init.method, headers, body: init.body }), env);
    },
  });
  await p.settle();
  return { texts: textsOf(p.doc), red: p.doc.querySelectorAll('.banner-bad').map((x) => x.querySelector('b').textContent) };
}

describe('HOME: THE WATCH', () => {
  test('without the binding, or before its tables are there: nothing is said of it', async () => {
    assert.equal((await homeOf(adminEnv())).watch, null);
    const { texts, red } = await pageOf(adminEnv());
    assert.ok(!texts.includes('THE WATCH'));
    assert.deepEqual(red, []);
  });
  test('all is well: one card says so, and when it looked', async () => {
    const now = Date.now();
    const env = () => adminEnv({ WATCH: saw(now - 2 * MIN, ['api', 'ok', '', 0, now - 9 * MIN], ['match', 'off', 'no_host', 0, now]) });
    assert.deepEqual((await homeOf(env())).watch, { at: now - 2 * MIN, asleep: false, red: [] });
    const { texts, red } = await pageOf(env());
    assert.ok(texts.includes('ALL IS WELL'), texts.join(' | '));
    assert.deepEqual(red, []);
  });
  test('what is wrong is a red line in the words of the watch, the longest first; one bad look alone is not sure yet', async () => {
    const now = Date.now();
    const env = adminEnv({ WATCH: saw(now - MIN,
      ['site', 'bad', 'down', 2, now - 10 * MIN], ['matchlate', 'bad', 'called_off', 5, now - 60 * MIN, { n: 4, of: 12 }], ['relay', 'bad', 'down', 1, now], ['api', 'bad', 'a_kind_of_later', 3, now - 5 * MIN]) });
    const { texts, red } = await pageOf(env);
    assert.deepEqual(red, ['4 OF 12 MATCHES OF THE LAST HOUR WERE CALLED OFF', 'THE WEBSITE DOES NOT OPEN', 'API: A_KIND_OF_LATER']);
    assert.ok(texts.includes('3 WRONG'));
  });
  test('the watch itself has stopped: that is the red line, whatever it saw last', async () => {
    const now = Date.now();
    const { texts, red } = await pageOf(adminEnv({ WATCH: saw(now - 20 * MIN, ['api', 'ok', '', 0, now]) }));
    assert.deepEqual(red, ['THE WATCH IS ASLEEP']);
    assert.ok(texts.includes('ASLEEP'));
    assert.deepEqual((await pageOf(adminEnv({ WATCH: saw(now) }))).red, ['THE WATCH IS ASLEEP'], 'it never looked');
  });
  test('its database does not answer: HOME is there all the same', async () => {
    const WATCH = Object.assign(ownDb(), { batch: async () => { throw new Error('D1_ERROR: network'); } });
    const d = await homeOf(adminEnv({ WATCH }));       // (the log says why)
    assert.deepEqual(d.watch, { err: true });
    assert.equal(typeof d.accounts, 'number');
    assert.deepEqual((await pageOf(adminEnv({ WATCH }))).red, []);
  });
});
