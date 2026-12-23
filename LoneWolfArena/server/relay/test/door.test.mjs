// THE DOOR (src/door.js; SERVER.txt THE RELAY): the request that opens a line brings the account's
// sign-in in three headers, front.js checks it before the hub is asked, and the CONNECT that follows
// must be the same account's.
//   relay_signed_door  a request without them is refused (off by default: such a line is let in)
import assert from 'node:assert/strict';
import { sign } from 'node:crypto';
import { after, before, describe, test } from 'node:test';
import { SETTINGS_TTL } from '../../src/config.js';
import { forgetSettings } from '../../src/settings.js';
import { front } from '../src/front.js';
import { CLOCK_SLACK } from '../src/hub.js';
import { MIN, Player, SEC, T0, clock, makeEnv, makeKeys, players, q, setCfg, signedRequest } from '../../test/helpers.mjs';
import { Client, FakeSocket, lineHeaders, makeHubFor, relayPass } from './fakes.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(8);
});
after(() => clock.restore());

const CONNACK_OK = [{ type: 2, body: [0, 0] }];
const CONNACK_REFUSED = [{ type: 2, body: [0, 5] }];
const UPGRADE = { upgrade: 'websocket', 'sec-websocket-protocol': 'mqtt' };

// The Worker's side: the game's database with n accounts, a hub that only notes what reaches it, and
// the statements the door sends the database.
async function setup(n = 2) {
  clock.set(T0);
  const env = makeEnv();
  const ps = await players(env, n, 'D');
  const asked = [];
  const reads = [];
  const prepare = env.DB.prepare.bind(env.DB);
  env.DB.prepare = (sql) => (reads.push(sql), prepare(sql));
  env.HUB = { idFromName: (name) => name, get: () => ({ fetch: (req) => (asked.push(Object.fromEntries(req.headers)), new Response('the hub')) }) };
  const open = async (headers = {}) => {
    const r = await front(new Request('https://relay.example/mqtt', { headers: { ...UPGRADE, ...headers } }), env);
    return [r.status, await r.text(), r.headers.get('x-content-type-options')];
  };
  return { env, ps, asked, reads, open };
}

const IN = [200, 'the hub', null];
const NO = [403, 'no', 'nosniff'];
const LATER = [503, 'try later', 'nosniff'];
const ACCOUNT = 'SELECT pk FROM accounts WHERE id = ?1 AND closed = 0';

describe('the sign-in of the request', () => {
  test('a good one opens the line: one row of the database is read, and the hub gets the request as it came', async () => {
    const { ps, asked, reads, open } = await setup(1);
    const headers = lineHeaders(ps[0]);
    assert.deepEqual(await open(headers), IN);
    assert.deepEqual(reads, [ACCOUNT]);
    assert.deepEqual(asked, [{ ...UPGRADE, ...headers }]);
    // the signature is the CONNECT's own: the two parts of its password
    assert.equal(relayPass(ps[0]), `${headers['x-wa-ts']}.${headers['x-wa-sig']}`);
    // a phone whose clock is wrong by less than 12 hours, either way
    for (const off of [-CLOCK_SLACK, -MIN, MIN, CLOCK_SLACK]) assert.deepEqual(await open(lineHeaders(ps[0], Date.now() + off)), IN, `${off} ms`);
  });

  test('anything else gets one plain 403 and never reaches the hub: the form and the time are looked at first, without the database', async () => {
    const { env, ps, asked, reads, open } = await setup(3);
    const [a, b, c] = ps;
    q(env, 'UPDATE accounts SET closed = 1 WHERE id = ?', c.id);
    const now = Date.now();
    const good = lineHeaders(a);
    const without = (name) => Object.fromEntries(Object.entries(good).filter(([k]) => k !== name));
    for (const [why, headers] of [
      ['the id alone', { 'x-wa-id': a.id }],
      ['no id', without('x-wa-id')],
      ['no time', without('x-wa-ts')],
      ['no signature', without('x-wa-sig')],
      ['an empty signature', { ...good, 'x-wa-sig': '' }],
      ['an empty header alone', { 'x-wa-sig': '' }],
      ['an id that is none', { ...good, 'x-wa-id': 'A'.repeat(32) }],
      ['a longer id', { ...good, 'x-wa-id': `${a.id}0` }],
      ['two ids', { ...good, 'x-wa-id': `${a.id}, ${a.id}` }],
      ['a time that is no number', { ...good, 'x-wa-ts': 'now' }],
      ['a leading zero', { ...good, 'x-wa-ts': `0${good['x-wa-ts']}` }],
      ['a time past the whole numbers', { ...good, 'x-wa-ts': '9999999999999999' }],
      ['a signature of more than 700 characters', { ...good, 'x-wa-sig': 'A'.repeat(704) }],
      ['a time 12 hours and a second ago', lineHeaders(a, now - CLOCK_SLACK - SEC)],
      ['a time 12 hours and a second ahead', lineHeaders(a, now + CLOCK_SLACK + SEC)],
    ]) {
      assert.deepEqual(await open(headers), NO, why);
      assert.deepEqual(reads, [], why);
    }
    const api = signedRequest(a, 'GET', '/v1/lobby').headers;
    const one = (name) => api.get(name);
    for (const [why, headers] of [
      ['no such account', lineHeaders(new Player('X'))],
      ['a closed account', lineHeaders(c)],
      ['another key', lineHeaders(a, now, b.sk)],
      ['another account', { ...good, 'x-wa-id': b.id }],
      ['another time', { ...good, 'x-wa-ts': String(now + 1) }],
      ['a signature that is no base64', { ...good, 'x-wa-sig': '!'.repeat(344) }],
      ['a short signature', { ...good, 'x-wa-sig': 'AAAA' }],
      ['a call to the API', { 'x-wa-id': one('x-wa-id'), 'x-wa-ts': one('x-wa-ts'), 'x-wa-sig': one('x-wa-sig') }],
      ['the time alone signed', { ...good, 'x-wa-sig': sign('sha256', Buffer.from(good['x-wa-ts']), a.sk).toString('base64') }],
    ]) {
      reads.length = 0;
      assert.deepEqual(await open(headers), NO, why);
      assert.deepEqual(reads, [ACCOUNT], why);
    }
    assert.deepEqual(asked, [], 'none of them reached the hub');
  });

  test('a database that does not answer is no refusal: 503, without a word in the log, and the next one is let in', async () => {
    const { env, ps, asked, open } = await setup(1);
    const { prepare } = env.DB;
    const down = () => {
      throw new Error('D1 down');
    };
    const lines = [];
    const was = console.error;
    console.error = (...x) => lines.push(x.join(' '));
    try {
      for (const fail of [down, () => ({ bind: () => ({ first: async () => down() }) })]) {
        env.DB.prepare = fail;
        assert.deepEqual(await open(lineHeaders(ps[0])), LATER);
        assert.deepEqual(asked, []);
        env.DB.prepare = prepare;
        assert.deepEqual(await open(lineHeaders(ps[0])), IN);
        asked.length = 0;
      }
    } finally {
      console.error = was;
    }
    assert.deepEqual(lines, []);
  });

  test('nothing but /mqtt with an upgrade looks at the headers', async () => {
    const { env, ps, asked, reads } = await setup(1);
    for (const [path, headers, code] of [['status', {}, 200], ['x', UPGRADE, 404], ['mqtt', {}, 426]]) {
      const r = await front(new Request(`https://relay.example/${path}`, { headers: { ...headers, ...lineHeaders(ps[0]), 'x-wa-sig': 'no' } }), env);
      assert.equal(r.status, code, path);
    }
    assert.deepEqual([asked, reads], [[], []]);
  });
});

describe('relay_signed_door', () => {
  test('off (the default): a request without the headers is let in; on: 403, and it never reaches the hub; one with them is checked the same either way', async () => {
    const { env, ps, asked, reads, open } = await setup(2);
    const [a, b] = ps;
    for (const on of [false, true, false]) {
      setCfg(env, 'relay_signed_door', on);
      asked.length = 0;
      assert.deepEqual(await open(), on ? NO : IN, `no headers, the flag ${on}`);
      assert.equal(asked.length, on ? 0 : 1);
      assert.deepEqual(await open(lineHeaders(a)), IN, `a good sign-in, the flag ${on}`);
      assert.deepEqual(await open(lineHeaders(a, Date.now(), b.sk)), NO, `a bad one, the flag ${on}`);
      assert.deepEqual(await open({ 'x-wa-id': a.id }), NO, `one of the three, the flag ${on}`);
    }
    // the settings are read for a request without the headers only, and at most once every 30 s
    reads.length = 0;
    await open();
    await open();
    await open(lineHeaders(a));
    assert.deepEqual(reads, [ACCOUNT]);
    clock.add(SETTINGS_TTL);
    await open();
    assert.deepEqual(reads, [ACCOUNT, 'SELECT k, v FROM config']);
  });

  test('turned on in the panel it is in force within 30 seconds', async () => {
    const { env, open } = await setup(1);
    assert.deepEqual(await open(), IN);
    env.DB.db.prepare("INSERT INTO config (k, v, at, by) VALUES ('relay_signed_door', 'true', 0, 'owner')").run(); // (another Worker: this one's memory stays)
    clock.add(SETTINGS_TTL - 1);
    assert.deepEqual(await open(), IN);
    clock.add(1);
    assert.deepEqual(await open(), NO);
  });

  test('settings that cannot be read: the last ones known stay; none known yet: 503', async () => {
    const { env, asked, open } = await setup(1);
    setCfg(env, 'relay_signed_door', true);
    assert.deepEqual(await open(), NO);
    const { prepare } = env.DB;
    env.DB.prepare = () => {
      throw new Error('D1 down');
    };
    clock.add(10 * MIN);
    assert.deepEqual(await open(), NO, 'the last known: on');
    forgetSettings(env);
    assert.deepEqual(await open(), LATER);
    assert.deepEqual(asked, []);
    env.DB.prepare = prepare;
    clock.add(MIN);
    assert.deepEqual(await open(), NO);
    setCfg(env, 'relay_signed_door', false);
    assert.deepEqual(await open(), IN);
  });
});

describe('the hub', () => {
  test('a line opened for an account signs in as that account only, also after the hub slept', async () => {
    const { env, ps } = await setup(2);
    const [a, b] = ps;
    const hub = await makeHubFor(env);
    const line = () => new Client(hub, Date.now(), 0, a.id);
    const [mine, other, late, wrong] = [line(), line(), line(), line()];
    assert.deepEqual([await mine.login(a), mine.closed], [CONNACK_OK, false]);
    // b's own password is a good one: on a line of its own
    assert.deepEqual(await new Client(hub).login(b), CONNACK_OK);
    assert.deepEqual([await other.login(b), other.ws.closed], [CONNACK_REFUSED, { code: 1000, reason: 'bye' }]);
    const woke = await makeHubFor(env, hub.ctx);
    late.hub = woke;
    wrong.hub = woke;
    assert.deepEqual([await wrong.login(b), wrong.closed], [CONNACK_REFUSED, true]);
    assert.deepEqual([await late.login(a), late.closed], [CONNACK_OK, false]);
    // the CONNECT's own check stays: the right name with a bad signature is refused
    const bad = new Client(woke, Date.now(), 0, a.id);
    assert.deepEqual([await bad.login(a, { pass: relayPass(a, Date.now(), b.sk) }), bad.closed], [CONNACK_REFUSED, true]);
  });

  test('it takes the account from the request the front let through', async () => {
    const { env, ps } = await setup(2);
    const [a, b] = ps;
    const hub = await makeHubFor(env);
    env.HUB = { idFromName: (name) => name, get: () => hub };
    const had = globalThis.WebSocketPair;
    let far;
    globalThis.WebSocketPair = class {
      constructor() {
        this[0] = new FakeSocket();
        this[1] = far = new FakeSocket();
      }
    };
    const answer = globalThis.Response;
    // (Node's Response takes no 101 and no webSocket: the status alone)
    globalThis.Response = function (body, init = {}) {
      return init.status === 101 ? { status: 101, body } : new answer(body, init);
    };
    try {
      for (const [headers, who, connack] of [[lineHeaders(a), a, CONNACK_OK], [lineHeaders(a), b, CONNACK_REFUSED], [{}, b, CONNACK_OK]]) {
        const r = await front(new Request('https://relay.example/mqtt', { headers: { ...UPGRADE, ...headers } }), env);
        assert.equal(r.status, 101);
        const line = Object.assign(Object.create(Client.prototype), { hub, ws: far, seen: 0 });
        assert.deepEqual(await line.login(who), connack);
      }
    } finally {
      globalThis.WebSocketPair = had;
      globalThis.Response = answer;
    }
  });
});
