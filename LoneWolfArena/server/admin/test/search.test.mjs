// The search boxes of the panel under D1's own rule for LIKE: a pattern of more than 50 bytes is an
// error there (the documented limit; the stand-in of these tests has none, so it is put in front of it
// here). A name in another script or with pictures has 3 or 4 bytes a letter: it must be found all
// the same, in PLAYERS, COIN HISTORY and COIN ORDERS.
import assert from 'node:assert/strict';
import { after, before, test } from 'node:test';
import { Player, T0, clock, fakePay, give, hello, makeKeys, post } from '../../test/helpers.mjs';
import { adminEnv, loggedIn } from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(6);
});
after(() => clock.restore());

const LIKE_MAX = 50; // bytes

// D1's rule: a statement whose bound LIKE pattern is longer fails.
function asD1(env) {
  const prepare = env.DB.prepare.bind(env.DB);
  env.DB.prepare = (sql) => {
    const st = prepare(sql);
    const bind = st.bind.bind(st);
    st.bind = (...a) => {
      for (const m of sql.matchAll(/ (?:LIKE|GLOB) \?(\d+)/g)) {
        if (Buffer.byteLength(String(a[Number(m[1]) - 1])) > LIKE_MAX) throw new Error('D1_ERROR: LIKE or GLOB pattern too complex: SQLITE_ERROR');
      }
      return bind(...a);
    };
    return st;
  };
}

test('a name in another script, or in a fancy font, is found in every search', async () => {
  const env = adminEnv({ TEST_MODE: 'false' }, { signup_bonus: 0 });
  env.TRANZUPI_KEY = 'k-test';
  const gw = fakePay();
  const quiet = console.error;
  console.error = () => {};
  try {
    const names = ['अर्जुन विराट', '𝓐𝓻𝓳𝓾𝓷𝓥𝓲𝓻𝓪𝓽𝓢𝓲𝓷', '🐺🐺🐺🐺🐺🐺🐺🐺🐺🐺🐺🐺🐺', 'Plain_50%'];
    let ip = 0;
    for (const name of names) {
      const p = new Player(name, { ip: `198.51.100.${++ip}` });
      assert.equal((await hello(env, p)).status, 200, name);
      give(env, p, 5);
      assert.equal((await post(env, p, '/v1/buy', { pack: 'p10' })).status, 200);
    }
    const b = await loggedIn(env);
    asD1(env);
    const found = async (call, q, nameOf) => {
      const r = await b.get(call, { q });
      assert.equal(r.status, 200, `${call} "${q}": ${JSON.stringify(r.body)}`);
      return r.body.list.map(nameOf);
    };
    const asked = [...names.map((n) => [n, n]), ['विराट', names[0]], ['𝓥𝓲𝓻𝓪𝓽', names[1]], ['PLAIN_5', names[3]], ['50%', names[3]]];
    for (const [text, name] of asked) {
      assert.deepEqual(await found('users', text, (x) => x.name), [name], text);
      assert.deepEqual(await found('orders', text, (x) => x.name), [name], text);
      const rows = await found('ledger', text, (x) => x.player?.name ?? x.name ?? x.pname);
      assert.ok(rows.length > 0 && rows.every((n) => n === name), `${text}: ${rows.join(' | ')}`);
    }
    // (the signs of a LIKE are only text, and forty letters are the most)
    for (const text of ['%%', '\\', 'n__', "'"]) assert.deepEqual(await found('users', text, (x) => x.name), [], text);
    assert.equal((await b.get('users', { q: '🐺'.repeat(33) })).status, 400);
  } finally {
    console.error = quiet;
    gw.restore();
  }
});
