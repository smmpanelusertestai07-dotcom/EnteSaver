// WHERE THE ROOMS STAND (src/cf/place.js): as near to India as Cloudflare has them. The hint of each object's first call,
// which decides its place for good, and which matchmaker is the one, with stand-ins; then the same on workerd.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { COUNT_PATH } from '../src/cf/guard.js';
import { makeMatchmakerObject } from '../src/cf/mm_do.js';
import { NEAR_INDIA, placeNow } from '../src/cf/place.js';
import { handle } from '../src/cf/room_do.js';
import { MM_PATH } from '../src/host/mm.js';
import { signHeaders, signedJson } from '../src/host/sign.js';
import { Base, FakeCtx, FakeStorage } from './cf_fakes.mjs';
import { CF_KEY, TICKET_KEY, search, startMatch } from './cf_local.mjs';

const SOUTH_EAST = { locationHint: 'apac-se' };
const ALL_ASIA = { locationHint: 'apac' };

/**
 * wa-match with stand-ins: a matchmaker object for each name that is asked for, each made in the next of these cities (the
 * last for all that follow). rooms: [the matchmaker's name, the options of the room's first call]; looks: how often one read
 * where it is; anew(): every object starts again, in a Worker that knows nothing.
 */
function host(cities, { fail = () => false } = {}) {
  const h = { rooms: [], made: [], looks: 0 };
  const stores = new Map();
  h.anew = () => {
    const objects = new Map();
    h.env = { MATCH_SERVER_KEY_CF: CF_KEY, MATCH_TICKET_KEY: TICKET_KEY, DB: null };
    h.env.MM = {
      idFromName: (name) => name,
      get: (name, opts) => {
        if (!stores.has(name)) {
          h.made.push([name, opts]);
          stores.set(name, { storage: new FakeStorage(), city: cities[Math.min(stores.size, cities.length - 1)] });
        }
        const { storage, city } = stores.get(name);
        if (!objects.has(name)) {
          const env = { ROOM: { idFromName: (id) => ({ id }), get: (id, hint) => ({ make: async () => {
            h.rooms.push([name, hint]);
            if (fail(h.rooms.length)) throw new Error('the object is away');
            return true;
          } }) } };
          const where = city === null ? null : async () => (h.looks++, typeof city === 'function' ? city() : city);
          objects.set(name, new (makeMatchmakerObject(Base, { where }))(new FakeCtx(storage), env));
        }
        return objects.get(name);
      },
    };
    h.env.DB = { prepare: () => ({ first: async () => ({ v: 'true' }) }) };
  };
  h.anew();
  h.ask = async (v) => {
    const s = await signedJson(CF_KEY, 'POST', MM_PATH, v, Date.now());
    return (await handle(new Request(`https://wa-match.example${MM_PATH}`, { method: 'POST', headers: s.headers, body: s.body }), h.env)).json();
  };
  h.count = async () => {
    const headers = await signHeaders(CF_KEY, 'GET', COUNT_PATH, new Uint8Array(0), Date.now());
    return (await handle(new Request(`https://wa-match.example${COUNT_PATH}`, { headers }), h.env)).json();
  };
  h.pair = async (i) => {
    assert.equal((await h.ask(search(i))).wait, true);
    assert.ok((await h.ask(search(i + 1))).room, 'they play');
  };
  return h;
}

test('the matchmaker is made in the south-east of Asia; standing in Singapore it makes each room beside itself, without a hint', async () => {
  const h = host(['SIN']);
  await h.pair(1);
  await h.pair(3);
  assert.deepEqual([h.made, h.rooms, h.looks], [[['mm', SOUTH_EAST]], [['mm', undefined], ['mm', undefined]], 1]);
  const { city, days } = await h.count();
  assert.deepEqual([city, Object.values(days)], ['SIN', [{ 2: 2 }]]);
});

test('one that finds itself elsewhere leaves the work to the next name, for all who ask, and says the same after a restart', async () => {
  const h = host(['HKG', 'NRT', 'SIN']);
  await h.pair(1);
  assert.deepEqual([h.made.map(([name]) => name), h.rooms, h.looks], [['mm', 'mm2', 'mm3'], [['mm3', undefined]], 3]);
  assert.equal((await h.count()).city, 'SIN');
  h.anew();
  await h.pair(3);
  assert.deepEqual([h.made.length, h.rooms.at(-1), h.looks], [3, ['mm3', undefined], 3], 'nothing made or read again');
  assert.deepEqual(Object.values((await h.count()).days), [{ 2: 2 }]);
});

test('the last name is it wherever it stands; its rooms go to the south-east', async () => {
  const h = host(['HKG']);
  await h.pair(1);
  assert.deepEqual([h.made.length, h.rooms], [5, [['mm5', SOUTH_EAST]]]);
  assert.equal((await h.count()).city, 'HKG');
});

test('one that cannot read where it is stays the one for good; it looks again after its next start', async () => {
  let page = '';
  const h = host([() => page]);
  await h.pair(1);
  assert.deepEqual([h.made.length, h.rooms, (await h.count()).city, h.looks], [1, [['mm', SOUTH_EAST]], '', 1]);
  for (const [i, city, hint] of [[3, 'HKG', SOUTH_EAST], [5, 'SIN', SOUTH_EAST]]) {
    page = city;
    h.anew();
    await h.pair(i);
    assert.deepEqual([h.made.length, h.rooms.at(-1), h.looks], [1, ['mm', hint], 2], 'read once, then known');
  }
  const later = host([() => page]);
  page = '';
  await later.pair(1);
  page = 'SIN';
  later.anew();
  await later.pair(3);
  assert.deepEqual([later.made.length, later.rooms], [1, [['mm', SOUTH_EAST], ['mm', undefined]]]);
});

test('a room that could not be made is tried once more, in all of Asia', async (t) => {
  t.mock.method(console, 'error', () => {});
  const h = host(['SIN'], { fail: (n) => n === 1 });
  await h.pair(1);
  assert.deepEqual(h.rooms, [['mm', undefined], ['mm', ALL_ASIA]]);
});

test('placeNow: the city from Cloudflare\'s own page about a call, and "" when it does not say', async () => {
  const say = (body, status = 200) => placeNow(async (url, o) => {
    assert.equal(url, 'https://www.cloudflare.com/cdn-cgi/trace');
    assert.ok(o.signal instanceof AbortSignal, 'it does not wait for ever');
    return new Response(body, { status });
  });
  assert.equal(await say('fl=1f1\nh=www.cloudflare.com\nip=2001:db8::1\nts=1\nvisit_scheme=https\ncolo=SIN\nhttp=http/2\nloc=SG\n'), 'SIN');
  for (const [body, status] of [['colo=\n'], ['colo=Singapore\n'], ['<html>'], [''], ['colo=SIN\n', 403]]) assert.equal(await say(body, status), '', body);
  assert.equal(await placeNow(async () => { throw new Error('no way out'); }), '');
  assert.ok(NEAR_INDIA.has('SIN') && !NEAR_INDIA.has('HKG'));
});

test('on workerd: made in Hong Kong first, then in Singapore: all find the second one, before and after the host starts again', async () => {
  const h = await startMatch({ city: ['HKG', 'SIN'] });
  try {
    for (const i of [1, 3]) {
      assert.equal((await h.ask(search(i))).body.wait, true);
      assert.ok((await h.ask(search(i + 1))).body.room);
      const { city, days, now } = await h.count();
      assert.deepEqual([city, now, Object.values(days)], ['SIN', i === 1 ? 1 : 2, [{ 2: i === 1 ? 1 : 2 }]]);
      if (i === 1) await h.restart();
    }
  } finally {
    await h.stop();
  }
});
