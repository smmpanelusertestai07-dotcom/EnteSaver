// The check of a world behind Cloudflare's edge (../cf_edge.mjs), against a stand-in for that edge
// (cloudflare-edge.mjs) and behind it a world of the size of this file: what the edge does by itself is said
// and left out, and what is wrong with the world is seen as before.
import assert from 'node:assert/strict';
import { spawn, spawnSync } from 'node:child_process';
import { createHash } from 'node:crypto';
import { mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import http from 'node:http';
import http2 from 'node:http2';
import https from 'node:https';
import net from 'node:net';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test } from 'node:test';
import tls from 'node:tls';
import { Worker } from 'node:worker_threads';
import { checkEdge } from '../cf_edge.mjs';
import { addressOf, check } from '../check.mjs';
import { childEnv, checkOutside } from '../cloudflare.mjs';
import { SERVER } from '../world.mjs';
import { HOST, edge } from './cloudflare-edge.mjs';

const GATE = 'abcdefghijklmnopqrstuvwxyz012345';
const STATUS = JSON.stringify({ ok: true, test_mode: false, cfg: { features: { buy: false, withdraw: false, gift: false, paid: false, direct_strangers: true } } });

/** A world as far as a look at it goes. wrong: what it does wrong on purpose. */
async function world({ wrong = {} } = {}) {
  const none = (res) => {
    res.writeHead(404, { 'content-length': wrong.words ? 2 : 0, ...(wrong.tells ? { 'x-powered-by': 'something' } : {}) });
    res.end(wrong.words ? 'no' : undefined);
  };
  const s = http.createServer((req, res) => {
    const right = req.url === `/${GATE}/v1/status` || (wrong.open && req.url === '/v1/status');
    if (Number(req.headers['content-length'] ?? 0) > 64000) {
      req.resume();
      res.writeHead(413, { 'content-length': 0 }).end();
    } else if (!right || req.method !== 'GET') none(res);
    else {
      res.writeHead(200, { 'content-type': 'application/json', 'content-length': STATUS.length });
      res.end(STATUS);
    }
  });
  s.on('upgrade', (req, socket) => {
    socket.on('error', () => {});
    const all = wrong.half || (req.headers['sec-websocket-version'] === '13' && req.headers['sec-websocket-key']);
    if (!all || (req.url !== `/${GATE}/mqtt` && !/^\/v1\/match\/[a-z]+$/.test(req.url))) return socket.end('HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\n\r\n');
    const accept = createHash('sha1').update(`${req.headers['sec-websocket-key']}258EAFA5-E914-47DA-95CA-C5AB0DC85B11`).digest('base64');
    return socket.write(`HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: ${accept}\r\n\r\n`);
  });
  await new Promise((ok) => s.listen(0, '127.0.0.1', ok));
  return { origin: `http://127.0.0.1:${s.address().port}`, stop: () => (s.closeAllConnections(), s.close()) };
}

async function look({ wrong, faults, by = checkEdge } = {}) {
  const w = await world({ wrong });
  const e = await edge({ to: () => w.origin, faults });
  const said = [];
  try {
    const r = await by(addressOf(`${e.origin}/${GATE}`), { say: (l) => said.push(l), look: true, httpPort: e.httpPort });
    return { ...r, said, text: said.join('\n') };
  } finally {
    e.stop();
    w.stop();
  }
}

test('what the edge does by itself is said once and left out, and everything else is looked at', async () => {
  const before = [https.request, http.request, http2.connect, tls.connect];
  const r = await look();
  assert.ok(r.ok, r.text);
  assert.deepEqual(r.left, []);
  for (const re of [/the edge puts headers of its own on every answer/, /another host name: the edge answers that by itself \(HTTP 403\)/, /port 80: the edge answers that by itself \(HTTP 301\)/, /the edge shows a certificate of its own/]) {
    assert.equal(r.said.filter((l) => l.startsWith('NOTE  ') && re.test(l)).length, 1, `${re}\n${r.text}`);
  }
  for (const name of ['every wrong way in: the same empty 404', 'HTTP/2 the same way', 'no certificate for another name, or for none', 'port 80 opens nothing', 'the right ways in are open', 'no answer says what gave it', 'a socket that sends no User-Agent gets in, as the app\'s']) assert.ok(r.text.includes(`PASS  ${name}`), `${name}\n${r.text}`);
  assert.ok(!r.text.includes(GATE) && !r.text.includes(HOST), r.text);
  assert.deepEqual([https.request, http.request, http2.connect, tls.connect], before, 'and Node is as it was');
});

test('check.mjs alone takes the edge for a fault of the world', async () => {
  const r = await look({ by: check });
  assert.equal(r.ok, false);
  assert.ok(r.failed.includes('every wrong way in: the same empty 404'), r.text);
});

test('what is wrong with the world is seen behind the edge as well', async () => {
  for (const [o, name] of [
    [{ wrong: { words: true } }, 'every wrong way in: the same empty 404'], [{ wrong: { open: true } }, 'every wrong way in: the same empty 404'], [{ wrong: { half: true } }, 'every wrong way in: the same empty 404'],
    [{ wrong: { tells: true } }, 'no answer says what gave it'],
    [{ faults: { plain: true } }, 'port 80 opens nothing'], [{ faults: { named: true } }, 'no certificate for another name, or for none'], [{ faults: { sockets: true } }, 'a socket that sends no User-Agent gets in, as the app\'s'],
  ]) {
    const r = await look(o);
    assert.equal(r.ok, false, r.text);
    assert.ok(r.failed.includes(name), `${JSON.stringify(o)}\n${r.text}`);
  }
});

test('the tool runs it as a program of its own, which gets no key, and says what this network does not let through', async (t) => {
  const env = { PATH: '/bin', CLOUDFLARE_API_TOKEN: 'x', CLOUDFLARE_ACCOUNT_ID: 'x', CF_API_KEY: 'x', LINODE_TOKEN: 'x', AZURE_X: 'x', HOSTINGER_API_TOKEN: 'x', HTTPS_PROXY: 'y' };
  assert.deepEqual(childEnv(env), { PATH: '/bin', HTTPS_PROXY: 'y' });
  const dir = mkdtempSync(join(tmpdir(), 'wolf-world-edge-'));
  const asked = [];
  // (this proxy runs in a thread of its own: the tool waits for the check and does nothing else meanwhile)
  const proxy = new Worker(`
    const { parentPort } = require('node:worker_threads');
    const s = require('node:net').createServer((c) => {
      c.on('error', () => {});
      c.once('data', (d) => { parentPort.postMessage(String(d).split(' ', 1)[0]); c.end('HTTP/1.1 403 Forbidden\\r\\ncontent-length: 0\\r\\n\\r\\n'); });
    });
    s.listen(0, '127.0.0.1', () => parentPort.postMessage(s.address().port));`, { eval: true });
  const port = await new Promise((ok) => proxy.once('message', ok));
  proxy.on('message', (m) => asked.push(m));
  t.after(async () => {
    await proxy.terminate();
    rmSync(dir, { recursive: true, force: true });
  });
  const file = join(dir, 'world.url');
  writeFileSync(file, `https://${HOST}/${GATE}\n`);
  const lines = [];
  const at = `http://127.0.0.1:${port}`;
  const yes = checkOutside(file, { env: { PATH: process.env.PATH, HTTPS_PROXY: at, https_proxy: at, NO_PROXY: '', no_proxy: '' }, say: (l) => lines.push(l), look: true });
  assert.equal(yes, false);
  const text = lines.join('\n');
  assert.match(text, /FAIL {2}the world answers {2}\(this network's proxy does not let the name through: HTTP 403\)/);
  assert.match(text, /NOT GOOD: the world answers/);
  assert.ok(!text.includes(GATE) && !text.includes(HOST), text);
  await new Promise((ok) => setTimeout(ok, 100));
  assert.ok(asked.length > 0 && asked.every((m) => m === 'CONNECT'));
});

test('behind a proxy it looks at what gets through there, says what does not, and calls the world good', async (t) => {
  const w = await world();
  const e = await edge({ to: () => w.origin });
  const dir = mkdtempSync(join(tmpdir(), 'wolf-world-edge-'));
  const asked = new Set();
  const proxy = http.createServer((req, res) => {
    asked.add(req.url);
    res.writeHead(403, { 'content-length': 0 }).end();
  });
  proxy.on('connect', (req, socket) => {
    asked.add(req.url);
    const up = net.connect(e.port, '127.0.0.1', () => {
      socket.write('HTTP/1.1 200 OK\r\n\r\n');
      socket.pipe(up).pipe(socket);
    });
    for (const s of [up, socket]) s.on('error', () => s.destroy());
  });
  await new Promise((ok) => proxy.listen(0, '127.0.0.1', ok));
  t.after(() => {
    proxy.closeAllConnections();
    proxy.close();
    e.stop();
    w.stop();
    rmSync(dir, { recursive: true, force: true });
  });
  const [file, trust] = [join(dir, 'world.url'), join(dir, 'trust.crt')];
  writeFileSync(file, `https://${HOST}/${GATE}\n`);
  writeFileSync(trust, e.cert);
  const at = `http://127.0.0.1:${proxy.address().port}`;
  const child = spawn(process.execPath, [join(SERVER, 'world', 'cf_edge.mjs'), file, '--look'], { env: { PATH: process.env.PATH, HTTPS_PROXY: at, https_proxy: at, NO_PROXY: '', no_proxy: '', NODE_EXTRA_CA_CERTS: trust } });
  let text = '';
  for (const s of [child.stdout, child.stderr]) s.on('data', (d) => (text += d));
  const code = await new Promise((ok) => child.on('close', ok));
  assert.equal(code, 0, text);
  assert.match(text, /PASS {2}every wrong way in: the same empty 404/);
  assert.match(text, /PASS {2}the right ways in are open {2}\(200\)/);
  assert.match(text, /SKIP {2}HTTP\/2, the certificate and port 80 {2}\(this network's proxy is in between\)/);
  assert.match(text, /NOTE {2}a socket cannot be tried from here: that the relay and a match work, two phones show/);
  assert.match(text, /\nTHE WORLD IS GOOD \(not looked at here: [^)]+\) in \d+ s\n$/);
  assert.ok(!text.includes(GATE) && !text.includes(HOST) && !/FAIL|Warning/.test(text), text);
  assert.deepEqual([...asked], [`${HOST}:443`], 'by the proxy and by no other way');
});

test('the words of the command: what is no number of it, or the address itself, is refused before anything is asked', (t) => {
  const dir = mkdtempSync(join(tmpdir(), 'wolf-world-edge-'));
  t.after(() => rmSync(dir, { recursive: true, force: true }));
  const file = join(dir, 'world.url');
  writeFileSync(file, `http://127.0.0.1:1/${GATE}\n`);
  const cli = (...argv) => spawnSync(process.execPath, [join(SERVER, 'world', 'cf_edge.mjs'), ...argv], { encoding: 'utf8' });
  for (const argv of [[], [file, file], [file, '--matches', '0'], [file, '--seconds', 'x'], [file, '--wait'], [file, '--inside', '1'], [`https://a.example/${GATE}`]]) {
    const r = cli(...argv);
    assert.deepEqual([r.status, /\nusage: node world\/cf_edge\.mjs <file with the world's address>/.test(r.stdout)], [2, true], `${argv.slice(1)}: ${r.stdout}`);
  }
  const r = cli(file, '--matches', '4', '--seconds', '40', '--wait', '0');
  assert.deepEqual([r.status, /NOT GOOD: the world answers/.test(r.stdout), r.stdout.includes(GATE)], [1, true, false], r.stdout);
});
