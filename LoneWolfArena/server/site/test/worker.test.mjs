// The Worker (src/app.js): DOWNLOAD, the file, the short links, the small browsers inside other apps,
// the three states, and the numbers it writes (src/count.js).
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { PART_BYTES } from '../../dl/src/build.js';
import { istDay } from '../../dl/src/count.js';
import { downloads } from '../../dl/test/helpers.mjs';
import { Counter } from '../src/count.js';
import { CHROME, FACEBOOK, INSTAGRAM, LINKS, NOW, RAW, client, days, envWith, fakeApk, finished, sha } from './helpers.mjs';

const DAY = istDay(NOW);
// The clock stands still here: a finished download is counted at the clock's own time, and a run over
// midnight in India would find a day's numbers on two days.
Date.now = () => NOW;
const from = (page) => ({ 'user-agent': CHROME, referer: `https://kelpvarn.example${page}` });
const live = async (apk = fakeApk()) => {
  const env = await envWith(apk);
  return { apk, env, ask: client(finished({}, apk), env) };
};

test('DOWNLOAD counts one start with its source and hands over the whole file under its name and version', async () => {
  const { apk, env, ask } = await live();
  const got = await ask('/get', from('/?s=ig'));
  assert.equal(got.status, 302);
  assert.equal(got.to, '/dl/Kelpvarn-1.0.0.apk?s=ig');
  assert.equal(got.headers.get('cache-control'), 'no-store');
  const file = await ask(got.to, { 'user-agent': CHROME });
  assert.equal(file.status, 200);
  assert.ok(file.body.equals(apk), 'every byte');
  assert.equal(file.headers.get('content-type'), 'application/vnd.android.package-archive');
  assert.equal(file.headers.get('content-disposition'), 'attachment; filename="Kelpvarn-1.0.0.apk"');
  assert.equal(file.headers.get('etag'), `"${sha(apk)}"`);
  assert.equal(file.headers.get('accept-ranges'), 'bytes');
  assert.deepEqual(days(env), [{ day: DAY, source: 'ig', ver: '1.0.0', visits: 0, started: 1, done: 1 }]);
  assert.deepEqual(downloads(env), [{ day: DAY, build: sha(apk).slice(0, 12), ver: '1.0.0', started: 1, done: 1 }], 'and the admin panel sees it as before');
});

test('a file of two parts goes on in the middle after a break, and is counted as finished once', async () => {
  const { apk, env, ask } = await live(fakeApk(PART_BYTES + 5000));
  const url = (await ask('/get', from('/'))).to;
  const etag = `"${sha(apk)}"`;
  const rest = await ask(url, { 'user-agent': 'AndroidDownloadManager/14', range: `bytes=${PART_BYTES - 100}-`, 'if-range': etag });
  assert.equal(rest.status, 206);
  assert.equal(rest.headers.get('content-range'), `bytes ${PART_BYTES - 100}-${apk.length - 1}/${apk.length}`);
  assert.ok(rest.body.equals(apk.subarray(PART_BYTES - 100)));
  assert.deepEqual(days(env), [{ day: DAY, source: 'direct', ver: '1.0.0', visits: 0, started: 1, done: 1 }]);
  assert.equal((await ask(url, { range: 'bytes=5-', 'if-match': '"another"' })).status, 412, 'never the bytes of another file');
});

test('DOWNLOAD hands the file over once all of it is in the store; until then its page says "not ready", and nothing is counted', async () => {
  const apk = fakeApk(PART_BYTES + 5000);
  const env = await envWith(null);
  const id = `s:${sha(apk).slice(0, 12)}`;
  const ask = client(finished({}, apk), env);
  const words = [];
  const log = console.error;
  console.error = (...a) => words.push(a.join(' '));
  try {
    const waits = async (why) => {
      const r = await ask('/get', from('/?s=ig'));
      assert.equal(r.status, 503, why);
      assert.equal(r.text, 'BUSY', why);
      assert.equal(r.headers.get('retry-after'), '300', why);
    };
    await waits('nothing is there');
    await env.KV.put(`${id}:000`, apk.subarray(0, PART_BYTES));
    await waits('one part of two');
    await env.KV.put(`${id}:001`, apk.subarray(PART_BYTES));
    await waits('all parts, not yet read back (tools/load_apk.mjs says so with its last key)');
    await env.KV.put(`${id}:about`, '{}');
    env.KV.fail = new Error('down');
    await waits('the store does not answer');
    env.KV.fail = null;
  } finally {
    console.error = log;
  }
  assert.equal(words.length, 4);
  assert.match(words[0], /load_apk\.mjs/, 'the log says what to do');
  assert.deepEqual(days(env), []);

  const start = await ask('/get', from('/?s=ig'));
  assert.equal(start.status, 302);
  const asked = env.KV.reads.length;
  for (let i = 0; i < 5; i++) assert.equal((await ask('/get', from('/'))).status, 302);
  assert.equal(env.KV.reads.length, asked, 'the store is not asked again at every tap');
  assert.ok((await ask(start.to, { 'user-agent': CHROME })).body.equals(apk));
});

test('a link straight to the file counts its own start; HEAD counts nothing', async () => {
  const { env, ask } = await live();
  assert.equal((await ask('/get', {}, 'HEAD')).status, 302);
  assert.equal((await ask('/dl/Kelpvarn-1.0.0.apk', {}, 'HEAD')).status, 200);
  assert.deepEqual(days(env), []);
  assert.equal((await ask('/dl/Kelpvarn-1.0.0.apk')).status, 200);
  assert.deepEqual(days(env), [{ day: DAY, source: 'direct', ver: '1.0.0', visits: 0, started: 1, done: 1 }]);
});

test('the address of an older version leads to the current file, but a download that goes on gets no other bytes', async () => {
  const { ask } = await live();
  assert.equal((await ask('/dl/Kelpvarn-0.9.0.apk?s=tg')).to, '/dl/Kelpvarn-1.0.0.apk?s=tg');
  assert.equal((await ask('/dl/Kelpvarn-0.9.0.apk', { range: 'bytes=100-' })).status, 404);
});

test('a short link counts one visit and sends on with its source; only the codes of the list work', async () => {
  const { env, ask } = await live();
  for (const code of Object.keys(LINKS)) {
    const r = await ask(`/${code}`, { 'user-agent': CHROME });
    assert.equal(r.status, 302, code);
    assert.equal(r.to, `/?s=${code}`);
    assert.equal(r.headers.get('cache-control'), 'no-store');
  }
  assert.deepEqual(days(env).map((r) => [r.source, r.visits]), Object.keys(LINKS).sort().map((c) => [c, 1]));
  for (const wrong of ['/ig999', '/igx', '/tg/', '/constructor', '/IG']) {
    const r = await ask(wrong);
    assert.equal(r.status, 404, wrong);
    assert.equal(r.text, 'NOT FOUND PAGE', wrong);
  }
  assert.equal(days(env).length, Object.keys(LINKS).length, 'and a wrong one counts nothing');
});

test('the source comes from our own page or the address, and only as a code of the list', async () => {
  const { ask } = await live();
  const to = async (path, headers) => (await ask(path, headers)).to.split('?')[1];
  assert.equal(await to('/get', from('/?s=yt1')), 's=yt1');
  assert.equal(await to('/get', from('/support?s=wa')), 's=wa');
  assert.equal(await to('/get?s=app', from('/?s=yt1')), 's=app');
  assert.equal(await to('/get', from('/')), 's=direct');
  assert.equal(await to('/get', from('/?s=whatever')), 's=direct');
  assert.equal(await to('/get', { referer: 'https://elsewhere.example/?s=ig' }), 's=direct');
  assert.equal(await to('/get', { referer: 'not an address' }), 's=direct');
  assert.equal(await to('/get'), 's=direct');
});

test('the small browsers of Instagram and Facebook get "Open in Chrome" with the source kept, everybody else the file', async () => {
  const { env, ask } = await live();
  for (const ua of [INSTAGRAM, FACEBOOK]) {
    const r = await ask('/get', { ...from('/?s=ig1'), 'user-agent': ua });
    assert.equal(r.status, 200);
    assert.match(r.text, /intent:\/\/x\/\?s=ig1#Intent/);
    assert.match(r.headers.get('content-security-policy'), /default-src 'none'/);
    assert.equal(r.headers.get('x-robots-tag'), 'noindex');
    assert.equal((await ask('/get?here=1&s=ig1', { 'user-agent': ua })).to, '/dl/Kelpvarn-1.0.0.apk?s=ig1', 'and the file when they ask for it');
  }
  assert.deepEqual(days(env).map((r) => [r.source, r.started]), [['ig1', 2]], 'only the two that took the file are counted');
  for (const ua of ['', 'SomethingNew/1.0', 'Mozilla/5.0 (Linux; Android 9; K; wv) Version/4.0 Chrome/80.0 Mobile Safari/537.36']) {
    assert.equal((await ask('/get', ua ? { 'user-agent': ua } : {})).status, 302, ua || 'no name at all');
  }
});

test('link previews and search engines are answered, but not counted; a phone whose name ends in "bot" is', async () => {
  const { env, ask } = await live();
  for (const ua of ['WhatsApp/2.26.10', 'TelegramBot (like TwitterBot)', 'facebookexternalhit/1.1', 'Mozilla/5.0 (compatible; Googlebot/2.1; +http://www.google.com/bot.html)']) {
    assert.equal((await ask('/ig', { 'user-agent': ua })).to, '/?s=ig');
    assert.equal((await ask('/get', { 'user-agent': ua })).status, 302);
    assert.equal((await ask('/dl/Kelpvarn-1.0.0.apk', { 'user-agent': ua })).status, 200);
  }
  assert.deepEqual(days(env), []);
  await ask('/ig', { 'user-agent': 'Mozilla/5.0 (Linux; Android 9; CUBOT X19) Chrome/120.0 Mobile Safari/537.36' });
  assert.equal(days(env)[0].visits, 1);
});

test('before the launch and while paused nobody gets the file; DOWNLOAD leads to the page that says why', async () => {
  const apk = fakeApk();
  for (const state of ['soon', 'paused']) {
    const env = await envWith(apk);
    const ask = client(finished({ state }, apk), env);
    assert.equal((await ask('/get', from('/?s=ig'))).to, '/', state);
    assert.equal((await ask('/dl/Kelpvarn-1.0.0.apk')).status, 404, state);
    assert.equal((await ask('/ig')).to, '/?s=ig', state);
    assert.deepEqual(env.KV.reads, [], `${state}: the store is not even asked`);
    assert.deepEqual(days(env).map((r) => [r.source, r.visits, r.started]), [['ig', 1, 0]]);
  }
});

test('the site of the repository answers, also while its values are still placeholders', async () => {
  const env = await envWith(null);
  const waiting = { ...RAW, state: 'soon', domain: 'placeholder.example', app: { ...RAW.app, version: 'VERSION', bytes: 0, sha256: 'SHA256' } };
  const ask = client(waiting, env);
  assert.equal((await ask('/tg')).to, '/?s=tg');
  assert.equal((await ask('/get')).to, '/');
  const open = client({ ...waiting, state: 'live' }, env);
  const r = await open('/get');
  assert.equal(r.status, 503);
  assert.equal(r.text, 'BUSY');
  assert.equal(r.headers.get('retry-after'), '300');
});

test('other methods are refused, and every other address is a static file', async () => {
  const { env, ask } = await live();
  for (const method of ['POST', 'PUT', 'DELETE']) assert.equal((await ask('/get', {}, method)).status, 405);
  assert.equal((await ask('/get', {}, 'POST')).headers.get('allow'), 'GET, HEAD');
  assert.equal((await ask('/')).text, 'HOME');
  assert.deepEqual(env.ASSETS.asked, ['/']);
});

test('many downloads at once are written together, and a database that is down changes nothing for them', async () => {
  const apk = fakeApk();
  const env = await envWith(apk);
  const ask = client(finished({}, apk), env, { counter: new Counter(30) });
  const before = env.DB.calls;
  await Promise.all(Array.from({ length: 40 }, (_, i) => ask('/get', from(i % 2 ? '/?s=ig' : '/?s=yt'))));
  assert.deepEqual(days(env).map((r) => [r.source, r.started]), [['ig', 20], ['yt', 20]]);
  assert.ok(env.DB.calls - before <= 2, `${env.DB.calls - before} trips to the database for 40 downloads`);
  assert.equal(downloads(env)[0].started, 40);

  const log = console.error;
  console.error = () => {};
  try {
    for (const DB of [undefined, { prepare: () => { throw new Error('down'); } }]) {
      const r = await client(finished({}, apk), { ...env, DB })('/dl/Kelpvarn-1.0.0.apk');
      assert.ok(r.status === 200 && r.body.equals(apk));
    }
  } finally {
    console.error = log;
  }
});

test('what comes later in the day is added to its numbers, and a visit alone is no download for the admin panel', async () => {
  const { env, ask } = await live();
  for (let i = 0; i < 3; i++) await ask('/ig', { 'user-agent': CHROME }); // (each is written by itself)
  assert.deepEqual(days(env), [{ day: DAY, source: 'ig', ver: '1.0.0', visits: 3, started: 0, done: 0 }]);
  assert.deepEqual(downloads(env), []);
  for (let i = 0; i < 2; i++) await ask((await ask('/get', from('/?s=ig'))).to, { 'user-agent': CHROME });
  assert.deepEqual(days(env), [{ day: DAY, source: 'ig', ver: '1.0.0', visits: 3, started: 2, done: 2 }]);
  assert.deepEqual(downloads(env).map((r) => [r.started, r.done]), [[2, 2]]);
});

test('counting goes on after a writer that never came back', async () => {
  const env = await envWith(null);
  const counter = new Counter(0);
  counter.since = NOW - 60_000; // (one that Cloudflare ended while it waited)
  await client(finished(), env, { counter })('/ig');
  assert.deepEqual(days(env).map((r) => r.visits), [1]);
});
