// The check of a test world (../check.mjs) against a whole world on this machine: the two Workers in
// workerd (../world.mjs), the match server as its own process (match/src/node/main.js, reaching
// wa-api through ../loopback.mjs as in compose.yaml) and a stand-in for the front (front.mjs). So the
// kit is played through, a real match included, with no Docker, no TLS and no network. The front's
// faults show that the check sees them.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import { createServer as createHttp } from 'node:http';
import { createServer } from 'node:net';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { Account, addressOf, check, spread, wrongWays } from '../check.mjs';
import { SERVER, clean, configOf, startWorld } from '../world.mjs';
import { freePort, standIn } from './front.mjs';

const GATE = 'abcdefghijklmnopqrstuvwxyz012345';

test('addressOf takes https://<host>/<gate>, alone in a file or in world.json, and nothing else', () => {
  const w = addressOf(`https://world.example/${GATE}\n`);
  assert.deepEqual([w.host, w.port, w.gate, w.tls], ['world.example', 443, GATE, true]);
  assert.equal(addressOf(JSON.stringify({ url: `https://world.example:8443/${GATE}` })).port, 8443);
  for (const bad of ['', 'https://world.example', `http://world.example/${GATE}`, `https://world.example/${GATE}/`, 'https://world.example/short', `https://world.example/${GATE.toUpperCase()}`, '{}', '{x']) {
    assert.throws(() => addressOf(bad), (e) => /address/.test(e.message) && !e.message.includes('world.example'), bad);
  }
});

test('the wrong ways never hold the right gate followed by a way that is open', () => {
  for (const [what, method, path, o] of wrongWays(GATE)) {
    const open = (path.startsWith(`/${GATE}/v1/`) && (method === 'GET' || method === 'POST'))
      || (o?.headers?.['sec-websocket-key'] && method === 'GET' && (path === `/${GATE}/mqtt` || /^\/v1\/match\/[A-Za-z0-9_-]{1,64}$/.test(path)));
    assert.ok(!open, what);
  }
  assert.ok(wrongWays(GATE).length >= 25);
});

test('spread: the median and the 95th percentile', () => {
  assert.deepEqual(spread(Array.from({ length: 100 }, (_, i) => 100 - i)), { n: 100, p50: 51, p95: 96 });
  assert.equal(spread([]).n, 0);
});

test('a network that does not let the world\'s name through is said as that, not as a world that is down', async (t) => {
  const dir = mkdtempSync(join(tmpdir(), 'wa-world-proxy-'));
  const asked = [];
  let says = '403 Forbidden';
  const proxy = createServer((s) => {
    s.on('error', () => {});
    s.once('data', (d) => {
      asked.push(String(d).split(' ', 1)[0]);
      s.end(`HTTP/1.1 ${says}\r\ncontent-length: 0\r\n\r\n`);
    });
  });
  await new Promise((ok) => proxy.listen(0, '127.0.0.1', ok));
  t.after(() => {
    proxy.close();
    rmSync(dir, { recursive: true, force: true });
  });
  const file = join(dir, 'world.url');
  writeFileSync(file, `https://world.example/${GATE}\n`);
  const at = `http://127.0.0.1:${proxy.address().port}`;
  for (const [answer, line] of [['403 Forbidden', 'does not let the name through: HTTP 403'], ['502 Bad Gateway', 'does not reach it: HTTP 502']]) {
    says = answer;
    const p = spawn(process.execPath, ['world/check.mjs', file, '--look'], { cwd: SERVER, env: { PATH: process.env.PATH, HTTPS_PROXY: at, https_proxy: at, NO_PROXY: '', no_proxy: '' } });
    let text = '';
    for (const s of [p.stdout, p.stderr]) s.on('data', (d) => (text += d));
    assert.equal(await new Promise((ok) => p.on('close', ok)), 1);
    assert.ok(text.includes(`FAIL  the world answers  (this network's proxy ${line})\n`), text);
    assert.ok(!text.includes(GATE) && !text.includes('world.example'), text);
  }
  assert.ok(asked.length > 0 && asked.every((m) => m === 'CONNECT'), 'the proxy is asked for a tunnel only: it never sees the gate');
});

test('a call whose line is shut before its answer is asked once more, signed anew; the second time it is said', async (t) => {
  const asked = [];
  let cuts = 1;
  const server = createHttp((req, res) => {
    asked.push(req.headers);
    if (cuts-- > 0) return req.socket.destroy();
    return res.writeHead(200, { 'content-type': 'application/json' }).end('{"ok":true,"fresh":false}');
  });
  await new Promise((ok) => server.listen(0, '127.0.0.1', ok));
  t.after(() => {
    server.close();
    server.closeAllConnections();
  });
  const at = `http://127.0.0.1:${server.address().port}`;
  const a = new Account(at, 'A');
  assert.deepEqual(await a.hello(), { status: 200, ok: true, fresh: false, again: true });
  assert.equal(asked.length, 2);
  // (the server takes a time once only)
  assert.ok(Number(asked[1]['x-wa-ts']) > Number(asked[0]['x-wa-ts']) && asked[1]['x-wa-sig'] !== asked[0]['x-wa-sig']);
  assert.deepEqual(await a.hello(), { status: 200, ok: true, fresh: false });
  assert.equal(asked.length, 3);
  cuts = 2;
  await assert.rejects(a.hello());
  assert.equal(asked.length, 5, 'twice, and no more');
  // where nobody is there at all it is said at once
  await assert.rejects(new Account(`http://127.0.0.1:${await freePort()}`, 'B').hello(), (e) => e.cause?.code === 'ECONNREFUSED');
});

test('a whole world on this machine: two accounts, the relay, a match played and stored; and a front with a fault is caught', { timeout: 180000 }, async (t) => {
  const dir = mkdtempSync(join(tmpdir(), 'wa-world-play-'));
  const lines = [];
  const front = await standIn({ gate: GATE });
  const [matchPort, loopPort] = [await freePort(), await freePort()];
  const world = await startWorld(configOf({
    ORIGIN: front.origin, DATA: join(dir, 'data'), KEYS: join(dir, 'keys'), MATCH_INSIDE: `http://127.0.0.1:${matchPort}`,
    API_PORT: '0', RELAY_PORT: '0', STATUS_PORT: '0',
  }), { log: (l) => lines.push(clean(l)), onDead: () => {} });
  Object.assign(front.to, { api: world.api, relay: world.relay, match: `http://127.0.0.1:${matchPort}` });
  const match = spawn(process.execPath, [
    '--disable-warning=ExperimentalWarning', `--env-file=${join(dir, 'keys', 'match.env')}`, '--import', './world/loopback.mjs', 'match/src/node/main.js',
  ], {
    cwd: SERVER,
    env: { PATH: process.env.PATH, PORT: String(matchPort), MATCH_DB: join(dir, 'match.db'), MATCH_API_URL: `http://127.0.0.1:${loopPort}`, LOOPBACK: `${loopPort}:127.0.0.1:${new URL(world.api).port}` },
    stdio: ['ignore', 'pipe', 'pipe'],
  });
  match.stdout.on('data', (d) => lines.push(String(d)));
  match.stderr.on('data', (d) => lines.push(String(d)));
  t.after(async () => {
    match.kill('SIGKILL');
    front.stop();
    await world.stop();
    rmSync(dir, { recursive: true, force: true });
  });
  let up = false;
  for (const end = Date.now() + 60000; !up && Date.now() < end;) {
    up = await fetch(`http://127.0.0.1:${matchPort}/`).then((r) => r.status === 404, () => false);
    if (!up) await new Promise((r) => setTimeout(r, 50));
  }
  assert.ok(up, `the match server does not answer\n${lines.join('\n')}`);

  const said = [];
  const w = addressOf(front.url);
  // (a match in real time needs a little of this machine: when something else takes all of it for some
  // seconds, and for that reason alone, it is played again)
  let matches = 0;
  const played = async (o) => {
    for (let n = 1; ; n++) {
      said.length = 0;
      const r = await check(w, { say: (l) => said.push(l), inside: world.status, ...o });
      matches += o.matches ?? 1;
      if (r.ok || n === 3 || r.failed.join() !== 'inputs sent, snapshots received') return r;
    }
  };
  const r = await played({ seconds: 3 });
  assert.ok(r.ok, `${said.join('\n')}\n${lines.join('\n')}`);
  assert.ok(r.trip.n > 20 && r.trip.p50 < 1000 && r.tick.n > 60, JSON.stringify(r));
  const all = said.join('\n');
  assert.match(all, /PASS {2}the result is stored/);
  assert.ok(!all.includes(GATE) && !all.includes('127.0.0.1'), 'the gate and the address are never said');
  assert.equal((await world.counts()).matches, matches);
  // nothing of a player in the programs' own lines either
  assert.ok(!/[0-9a-f]{32}|203\.0\.113/.test(lines.join('\n')), lines.join('\n'));

  // a look every now and then makes no accounts and no match
  const there = await world.counts();
  assert.ok((await check(w, { say: (l) => said.push(l), look: true })).ok, said.join('\n'));
  assert.deepEqual(await world.counts(), there);

  // three matches at the same time
  const three = await played({ seconds: 2, matches: 3 });
  assert.ok(three.ok, said.join('\n'));
  assert.equal((await world.counts()).matches, matches);

  // the first hello's answer is lost on the way: the account is asked for again, is there already, and that is good
  const lossy = await standIn({ gate: GATE, faults: { lost: 1 } });
  Object.assign(lossy.to, front.to);
  said.length = 0;
  const back = await check(addressOf(lossy.url), { say: (l) => said.push(l), seconds: 1 });
  lossy.stop();
  assert.ok(!back.failed.includes('two new accounts say hello') && said.some((l) => l.startsWith('PASS  two new accounts say hello')), said.join('\n'));

  // a front that lets the API through without the gate, says what it is, or answers with words
  for (const [faults, name] of [[{ open: true }, /every wrong way in/], [{ server: true }, /no answer says what gave it/], [{ body: true }, /every wrong way in/], [{ known: true }, /two new accounts say hello/]]) {
    const wrong = await standIn({ gate: GATE, faults });
    Object.assign(wrong.to, front.to);
    const bad = await check(addressOf(wrong.url), { say: () => {}, seconds: 1 });
    wrong.stop();
    assert.equal(bad.ok, false);
    assert.ok(bad.failed.some((f) => name.test(f)), JSON.stringify([faults, bad.failed]));
  }
  // no world at all: said at once, nothing else tried
  const nobody = await check(addressOf(`http://127.0.0.1:${await freePort()}/${GATE}`), { say: () => {} });
  assert.deepEqual(nobody.failed, ['the world answers']);
});
