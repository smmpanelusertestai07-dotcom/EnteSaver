// The checks that ask an address: the accounts server, a login, the relay, the pay page, the match server, the machine,
// the website and the file for download.
import assert from 'node:assert/strict';
import { afterEach, describe, test } from 'node:test';
import { Ctx } from '../../dl/test/helpers.mjs';
import { handle as matchHost } from '../../match/src/cf/room_do.js';
import { appOf } from '../../site/src/app.js';
import { Counter } from '../../site/src/count.js';
import { LINKS, days, envWith, fakeApk, finished } from '../../site/test/helpers.mjs';
import { clock } from '../../test/helpers.mjs';
import { APK, MACHINE, SITE, at, json, quiet, rowsOf, world } from './helpers.mjs';

const NOW = at(27, '19:05');
afterEach(() => clock.restore());
const looks = async (w, id, now = NOW, o) => {
  clock.set(now);
  const r = await w.look(id, now, o);
  return r.kind ? `${r.state} ${r.kind}` : r.state;
};
const down = () => { throw new TypeError('no answer'); };
const slow = (w, ms, answer) => (...a) => { w.time += ms; return answer(...a); };

describe('the real servers answer as the watch expects', () => {
  test('the accounts server: its status, and the word for a phone it does not know', async () => {
    const w = world();
    assert.equal(await looks(w, 'api'), 'ok');
    assert.equal(await looks(w, 'login'), 'ok');
    assert.deepEqual(w.asked, ['API GET /v1/status', 'API GET /v1/me']);
  });
  test('the relay and the pay page', async () => {
    const w = world();
    assert.equal(await looks(w, 'relay'), 'ok');
    assert.equal(await looks(w, 'pay'), 'ok');
    assert.deepEqual(w.asked, ['RELAY GET /status', 'PAY GET /']);
  });
  test('the match server at Cloudflare: while it plays, and while the setting is off that it plays with', async () => {
    for (const [pass, says] of [[true, 'ok'], [false, 'bad off']]) {
      const w = world();
      const env = { DB: w.db, MATCH_SERVER_KEY_CF: 'c'.repeat(40), MATCH_TICKET_KEY: 't'.repeat(40) };
      w.answers.MATCH = (req) => matchHost(req, env);
      w.set('room_pass', pass);
      assert.equal(await quiet(() => looks(w, 'match')), says);
    }
  });
  test('the website and its file, which count nobody of it; and the website before the launch', async () => {
    const apk = fakeApk(6 << 20);
    const env = await envWith(apk);
    for (const [state, says] of [['live', 'ok'], ['soon', 'off not_out']]) {
      const w = world();
      const ctx = new Ctx();
      const site = appOf({ ...finished({}, apk), state }, LINKS, new Counter(0));
      w.o.fetch = (url, init) => { assert.ok(url.startsWith(SITE)); return site(new Request(url, init), env, ctx, NOW); };
      assert.equal(await looks(w, 'site'), 'ok');
      assert.equal(await looks(w, 'file'), says);
      await ctx.settle();
      assert.deepEqual([days(env), rowsOf(env.DB, 'SELECT * FROM downloads')], [[], []]);
    }
  });
});

for (const [id, name] of [['api', 'API'], ['login', 'API'], ['relay', 'RELAY'], ['pay', 'PAY'], ['match', 'MATCH']]) {
  describe(`${id}: an address that does not answer`, () => {
    test('is asked once more before it counts as bad', async () => {
      const w = world();
      let n = 0;
      w.answers[name] = () => (n++ ? null : down());
      const real = world();
      w.answers[name] = (req) => (n++ === 0 ? down() : real.env[name].fetch(req));
      assert.equal(await looks(w, id), 'ok', 'one stumble is nothing');
      w.answers[name] = down;
      w.asked.length = 0;
      assert.equal(await looks(w, id), 'bad down');
      assert.equal(w.asked.length, 2);
    });
    test('an answer that never comes, one that is no answer, and one that comes late', async () => {
      const w = world();
      w.answers[name] = () => new Promise(() => {});
      assert.equal(await looks(w, id, NOW, { askMs: 20 }), 'bad down');
      w.answers[name] = () => json(500, { ok: false, err: 'server' });
      assert.equal(await looks(w, id), 'bad down');
      w.answers[name] = () => new Response('<html>busy</html>', { status: 200, headers: { 'content-type': 'text/html' } });
      assert.equal(await looks(w, id), 'bad down');
      const real = world();
      w.answers[name] = slow(w, 4200, (req) => real.env[name].fetch(req));
      clock.set(NOW);
      const r = await w.look(id, NOW);
      assert.deepEqual([r.state, r.kind, r.n.s, r.ms], ['bad', 'slow', 4, 4200]);
      w.answers[name] = slow(w, 2900, (req) => real.env[name].fetch(req));
      assert.equal(await looks(w, id), 'ok');
    });
  });
}

describe('login', () => {
  test('a database that does not answer: the status is still well, a login is not', async () => {
    const w = world();
    w.db.prepare = () => { throw new Error('D1_ERROR: storage is not there'); };
    assert.equal(await looks(w, 'api'), 'ok');
    assert.equal(await looks(w, 'login'), 'bad down');
  });
});

describe('match', () => {
  test('plays when it refuses an ask without a signature; off when it lacks a key', async () => {
    const w = world();
    assert.equal(await looks(w, 'match'), 'ok');
    assert.deepEqual(w.asked, ['MATCH POST /v1/mm']);
    w.answers.MATCH = () => json(503, { ok: false, err: 'match_off' });
    assert.equal(await looks(w, 'match'), 'bad off');
  });
  test('asks the one the owner chose, and the other one when only that is there', async () => {
    const both = world({ MATCH_NODE_URL: `${MACHINE}/` });
    both.set('match_host', 'node');
    assert.equal(await looks(both, 'match'), 'ok');
    assert.deepEqual(both.asked, ['MACHINE POST /v1/mm']);
    both.set('match_host', 'cf');
    both.asked.length = 0;
    await looks(both, 'match');
    assert.deepEqual(both.asked, ['MATCH POST /v1/mm']);

    const machine = world({ MATCH: undefined, MATCH_NODE_URL: MACHINE });
    assert.equal(await looks(machine, 'match'), 'ok');
    assert.deepEqual(machine.asked, ['MACHINE POST /v1/mm']);
    const cloud = world();
    cloud.set('match_host', 'node');
    await looks(cloud, 'match');
    assert.deepEqual(cloud.asked, ['MATCH POST /v1/mm']);
    assert.equal(await looks(world({ MATCH: undefined }), 'match'), 'off no_host');
    assert.equal(await looks(world({ MATCH: undefined, MATCH_NODE_URL: 'match.example' }), 'match'), 'off no_host');
  });
  test('closed by the owner is not down: nobody is asked', async () => {
    for (const [k, v] of [['match_open', false], ['maintenance', 'Back at 18:00']]) {
      const w = world();
      w.answers.MATCH = down;
      w.set(k, v);
      assert.equal(await looks(w, 'match'), 'off closed', k);
      assert.deepEqual(w.asked, []);
    }
    const w = world();
    w.set('maintenance', '');
    w.set('match_open', true);
    assert.equal(await looks(w, 'match'), 'ok');
  });
  test('is asked all the same when the settings cannot be read', async () => {
    const w = world();
    w.db.broken = new Error('D1_ERROR');
    assert.equal(await looks(w, 'match'), 'ok');
  });
  test('a machine that starts itself again at night is forgiven once', async () => {
    const w = world({ MATCH: undefined, MATCH_NODE_URL: MACHINE });
    w.answers[`${MACHINE}/v1/mm`] = down;
    clock.set(at(28, '03:50'));
    await w.run(at(28, '03:50'));
    assert.deepEqual([w.row('match').state, w.row('match').kind], ['ok', 'restart']);
    await w.run(at(28, '03:55'));
    assert.deepEqual([w.row('match').state, w.row('match').kind], ['bad', 'down'], 'a restart does not take five minutes');
    await w.run(at(28, '04:00'));
    assert.deepEqual([w.row('match').state, w.row('match').bad_n], ['bad', 2]);
    assert.equal(await looks(world({ MATCH: undefined, MATCH_NODE_URL: 'https://gone.example' }), 'match', at(28, '19:00')), 'bad down', 'by day never');
    const cloud = world();
    cloud.answers.MATCH = down;
    assert.equal(await looks(cloud, 'match', at(28, '04:00')), 'bad down', 'Cloudflare does not start itself again');
  });
});

describe('machine', () => {
  test('is well, is not, starts itself again, is not there', async () => {
    const w = world({ MATCH_NODE_URL: MACHINE });
    assert.equal(await looks(w, 'machine'), 'ok');
    assert.deepEqual(w.asked, ['MACHINE GET /house/well']);
    w.answers[`${MACHINE}/house/well`] = () => new Response('', { status: 404 });
    assert.equal(await looks(w, 'machine'), 'bad unwell');
    assert.equal(await looks(w, 'machine', at(28, '04:10')), 'ok restart');
    assert.equal(await looks(world(), 'machine'), 'off no_machine');
  });
});

describe('site', () => {
  test('is asked as every visitor asks it, but by a name that is not counted as a visitor', async () => {
    const w = world();
    assert.equal(await looks(w, 'site'), 'ok');
    assert.deepEqual(w.asked, ['SITE GET /']);
    assert.match(w.sent[0].init.headers['user-agent'], /(?<!cu)bot\b/, 'what the website takes for a robot');
    assert.equal(w.sent[0].init.redirect, 'manual');
  });
  test('down, without a valid certificate, slow, and not given', async () => {
    const w = world();
    const say = (status, type = 'text/html') => () => new Response('x', { status, headers: { 'content-type': type } });
    for (const [answer, want] of [[down, 'bad down'], [say(500), 'bad down'], [say(200, 'application/json'), 'bad down'], [say(526), 'bad certificate'], [say(525), 'bad certificate'], [slow(w, 3500, say(200)), 'bad slow']]) {
      w.answers[`${SITE}/`] = answer;
      assert.equal(await looks(w, 'site'), want);
    }
    assert.equal(await looks(world({ SITE_URL: undefined }), 'site'), 'off no_address');
    assert.equal(await looks(world({ SITE_URL: 'play.example' }), 'site'), 'off no_address');
  });
});

describe('file', () => {
  const file = `${SITE}${APK}?s=direct`;
  const bytes = (b, size = 150 << 20) => () => new Response(new Uint8Array(b), { headers: { 'content-length': String(size) } });
  test('is there, begins as an app does, and answers in its middle too', async () => {
    const w = world();
    clock.set(NOW);
    const r = await w.look('file', NOW);
    assert.deepEqual([r.state, r.n.mb], ['ok', 150]);
    assert.deepEqual(w.asked, ['SITE GET /get', `SITE GET ${APK}?s=direct`, `SITE GET ${APK}?s=direct`]);
    const places = new Set();
    for (let i = 0; i < 16; i++) {
      w.sent.length = 0;
      await w.look('file', NOW + i * 15 * 60000);
      places.add(w.sent.at(-1).init.headers.range);
    }
    assert.equal(places.size, 16, 'another place at each look');
  });
  test('an answer that does not say how long the file is: a part of it says so, and every place is looked at all the same', async () => {
    const w = world();
    clock.set(NOW);
    const size = 150 << 20;
    w.answers[file] = (init) => {
      const n = Number(/^bytes=(\d+)-\1$/.exec(init.headers?.range ?? '')?.[1] ?? -1);
      return n < 0 ? new Response(new Uint8Array([0x50, 0x4b, 3, 4])) : new Response(new Uint8Array([7]), { status: 206, headers: { 'content-range': `bytes ${n}-${n}/${size}` } });
    };
    const places = new Set();
    for (let i = 0; i < 16; i++) {
      w.sent.length = 0;
      const r = await w.look('file', NOW + i * 15 * 60000);
      assert.deepEqual([r.state, r.n.mb], ['ok', 150]);
      places.add(w.sent.at(-1).init.headers.range);
    }
    assert.equal(places.size, 16);
  });
  test('the site is not live yet, or pauses: nothing to download, nothing wrong', async () => {
    const w = world();
    w.answers[`${SITE}/get`] = () => new Response('', { status: 302, headers: { location: '/' } });
    assert.equal(await looks(w, 'file'), 'off not_out');
  });
  test('gone, another file, too short, broken off in its middle', async () => {
    const w = world();
    w.answers[`${SITE}/get`] = () => new Response('busy', { status: 503 });
    assert.equal(await looks(w, 'file'), 'bad down');
    w.answers[`${SITE}/get`] = () => new Response('', { status: 302, headers: { location: 'https://elsewhere.example/x.apk' } });
    assert.equal(await looks(w, 'file'), 'bad down');
    delete w.answers[`${SITE}/get`];
    w.answers[file] = () => new Response('Not found', { status: 404 });
    assert.equal(await looks(w, 'file'), 'bad down');
    w.answers[file] = bytes([0x3c, 0x68, 0x74, 0x6d]);
    assert.equal(await looks(w, 'file'), 'bad broken');
    w.answers[file] = bytes([0x50, 0x4b, 3, 4], 12345);
    assert.equal(await looks(w, 'file'), 'bad broken');
    w.answers[file] = (init) => (init.headers?.range ? down() : bytes([0x50, 0x4b, 3, 4])());
    assert.equal(await looks(w, 'file'), 'bad broken', 'a part that is missing');
  });
});

test('nobody is called whom the watch was not told of: a binding that is missing is "cannot tell"', async () => {
  const w = world({ RELAY: undefined });
  assert.equal(await looks(w, 'relay'), 'unknown not_there');
});
