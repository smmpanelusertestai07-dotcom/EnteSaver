// The check of a test world (../check.mjs) against a whole world on this machine: the two Workers in
// workerd (../world.mjs), the match server as its own process (match/src/node/main.js, reaching
// wa-api through ../loopback.mjs as in compose.yaml) and a stand-in for the front (front.mjs). So the
// kit is played through, a real match included, with no Docker, no TLS and no network. The front's
// faults show that the check sees them.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { mkdtempSync, rmSync } from 'node:fs';
import { createServer } from 'node:net';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { addressOf, check, spread, wrongWays } from '../check.mjs';
import { SERVER, clean, configOf, startWorld } from '../world.mjs';
import { standIn } from './front.mjs';

const GATE = 'abcdefghijklmnopqrstuvwxyz012345';
const freePort = () => new Promise((ok) => {
  const s = createServer().listen(0, '127.0.0.1', () => {
    const { port } = s.address();
    s.close(() => ok(port));
  });
});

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
  for (let i = 0; i < 200; i++) {
    const up = await fetch(`http://127.0.0.1:${matchPort}/`).then((r) => r.status === 404, () => false);
    if (up) break;
    await new Promise((r) => setTimeout(r, 50));
  }

  const said = [];
  const w = addressOf(front.url);
  const r = await check(w, { say: (l) => said.push(l), seconds: 3, inside: world.status });
  assert.ok(r.ok, `${said.join('\n')}\n${lines.join('\n')}`);
  assert.ok(r.trip.n > 20 && r.trip.p50 < 1000 && r.tick.n > 60, JSON.stringify(r));
  const all = said.join('\n');
  assert.match(all, /PASS {2}the result is stored/);
  assert.ok(!all.includes(GATE) && !all.includes('127.0.0.1'), 'the gate and the address are never said');
  assert.equal((await world.counts()).matches, 1);
  // nothing of a player in the programs' own lines either
  assert.ok(!/[0-9a-f]{32}|203\.0\.113/.test(lines.join('\n')), lines.join('\n'));

  // a look every now and then makes no accounts and no match
  const there = await world.counts();
  assert.ok((await check(w, { say: (l) => said.push(l), look: true })).ok, said.join('\n'));
  assert.deepEqual(await world.counts(), there);

  // three matches at the same time
  const three = await check(w, { say: (l) => said.push(l), seconds: 2, matches: 3, inside: world.status });
  assert.ok(three.ok, said.join('\n'));
  assert.equal((await world.counts()).matches, 4);

  // a front that lets the API through without the gate, says what it is, or answers with words
  for (const [faults, name] of [[{ open: true }, /every wrong way in/], [{ server: true }, /no answer says what gave it/], [{ body: true }, /every wrong way in/]]) {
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
