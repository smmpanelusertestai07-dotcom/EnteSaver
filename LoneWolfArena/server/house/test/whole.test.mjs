// A whole match host in small: the real match server as a process of its own, not joined yet (nobody.mjs), the keeper beside it, a
// front that lets in what ../Caddyfile lets in, and the check from outside (../check.mjs) with a whole 1 v 1 of two phones.
import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { randomBytes } from 'node:crypto';
import { existsSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { createServer, request } from 'node:http';
import { connect } from 'node:net';
import { dirname, join, relative } from 'node:path';
import { after, test } from 'node:test';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { WRONG, doors, fight, run } from '../check.mjs';
import { Keeper } from '../keeper.mjs';
import { newPair, open } from '../seal.mjs';
import { folder } from './machine.mjs';

const SERVER = fileURLToPath(new URL('../..', import.meta.url));
const ends = [];
after(async () => {
  for (const end of ends.reverse()) await end();
});
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
async function port() {
  const s = createServer();
  await new Promise((r) => s.listen(0, '127.0.0.1', r));
  const p = s.address().port;
  await new Promise((r) => s.close(r));
  return p;
}

/** The front as ../Caddyfile says it (the real one read that file: HOUSE.txt, WHAT IS PROVEN). ask: where asks come in, and how many of them hear "full"; box: its folder. */
async function front(to, { ask, box }) {
  const s = createServer((req, res) => {
    const none = () => req.resume().on('end', () => res.writeHead(404, { 'content-length': 0 }).end());
    if (req.method === 'GET' && ['/house/box', '/house/well', '/house/idle'].includes(req.url) && existsSync(join(box, req.url.slice(7)))) return res.end(readFileSync(join(box, req.url.slice(7))));
    if (req.method !== 'POST' || req.url !== ask.is) return none();
    if (ask.full > 0) {
      ask.full -= 1;
      return req.resume().on('end', () => res.writeHead(200, { 'content-type': 'application/json' }).end('{"ok":false,"err":"full"}'));
    }
    return req.pipe(request({ host: '127.0.0.1', port: to, path: '/v1/mm', method: 'POST', headers: req.headers }, (r) => {
      res.writeHead(r.statusCode, r.headers);
      r.pipe(res);
    }));
  });
  s.on('upgrade', (req, socket, head) => {
    socket.on('error', () => {});
    if (!/^\/v1\/match\/[A-Za-z0-9_-]{1,64}$/.test(req.url) || !/^websocket$/i.test(req.headers.upgrade) || !req.headers['sec-websocket-key']) return socket.end('HTTP/1.1 404 Not Found\r\nConnection: close\r\nContent-Length: 0\r\n\r\n');
    const on = connect(to, '127.0.0.1', () => {
      on.write(`GET ${req.url} HTTP/1.1\r\n${Object.entries(req.headers).map(([k, v]) => `${k}: ${v}`).join('\r\n')}\r\n\r\n`);
      on.write(head);
      socket.pipe(on).pipe(socket);
    });
    return on.on('error', () => socket.destroy());
  });
  await new Promise((r) => s.listen(0, '127.0.0.1', r));
  ends.push(() => {
    s.closeAllConnections();
    s.close();
  });
  return `http://127.0.0.1:${s.address().port}`;
}
const said = () => {
  const lines = [];
  const say = (ok, what, more = '') => {
    lines.push(`${ok === null ? 'left out' : ok ? 'ok' : 'NOT OK'} ${what}: ${more}`);
    return ok;
  };
  return { lines, say, bad: () => lines.filter((l) => l.startsWith('NOT OK')) };
};

test('a host that is not joined: strangers get nothing, two phones play a whole match, and no result leaves it', async () => {
  const dir = folder();
  const dirs = Object.fromEntries(['facts', 'seen', 'box'].map((d) => [d, join(dir, d)]));
  Object.values(dirs).forEach((d) => mkdirSync(d));
  const keys = { ticket: randomBytes(32).toString('hex'), server: randomBytes(32).toString('hex') };
  const [at, reports] = [await port(), await port()];
  // (this computer may be as busy as it likes: the match server goes first where this user may say so, and it stays open for new
  // rooms however late its timers come. When late timers close it is place.js's rule, tested in match/test/place.test.mjs)
  const calm = `data:text/javascript,${encodeURIComponent(`import { PLACE } from ${JSON.stringify(pathToFileURL(join(SERVER, 'match/src/node/place.js')).href)}; PLACE.IDLE = PLACE.WORST_MS = 1e9;`)}`;
  const child = spawn('nice', ['-n', '-10', process.execPath, '--disable-warning=ExperimentalWarning', '--import', calm, '--import', join(SERVER, 'house/nobody.mjs'), 'match/src/node/main.js'], {
    cwd: SERVER, stdio: ['ignore', 'pipe', 'pipe'],
    env: { PATH: process.env.PATH, PORT: String(at), MATCH_PROCS: '1', MATCH_DB: join(dir, 'match.db'), MATCH_API_URL: `http://127.0.0.1:${reports}`, MATCH_TICKET_KEY: keys.ticket, MATCH_SERVER_KEY_NODE: keys.server, MATCH_FULL_AT: '80' },
  });
  let words = '';
  for (const s of [child.stdout, child.stderr]) s.on('data', (d) => { words += d; });
  ends.push(async () => {
    child.kill('SIGTERM');
    await new Promise((r) => (child.exitCode === null ? child.once('exit', r) : r()));
  });
  const op = newPair('seal');
  const k = new Keeper({ name: 'g1', to: op.pub, url: `http://127.0.0.1:${at}/state`, dirs });
  const stats = async () => {
    k.last = -Infinity;
    await k.once();
    return JSON.parse(open(op.key, 'state of g1', JSON.parse(readFileSync(join(dirs.box, 'box'), 'utf8')).state)).match;
  };
  for (const end = Date.now() + 30000; !(await stats())?.procs?.some((p) => p.state === 'on'); await sleep(200)) assert.ok(Date.now() < end, `the match server is not up:\n${words}`);
  const ask = { is: '/house/mm' };
  const base = await front(at, { ask, box: dirs.box });

  const one = said();
  await doors(base, one.say);
  assert.deepEqual(one.bad(), [], one.lines.join('\n'));
  assert.ok(one.lines.some((l) => /not joined yet/.test(l)) && one.lines.some((l) => /a socket without a ticket is shut: kick 7/.test(l)), one.lines.join('\n'));

  // (a match server whose ticks came late, as on a machine that has only just started, is full until ten good seconds are over)
  ask.full = 3;
  const two = said();
  await fight(base, keys, two.say, { seconds: 3, patience: 240000 });
  // (whoever asks first when it takes rooms again sits in slot 0)
  assert.match(two.lines[0], /^ok two seats in one room: (?:slot 0, slot 1|slot 1, slot 0), after it said "full" for \d+ s$/);
  // (how evenly the ticks come on a busy test computer says nothing of the host)
  assert.deepEqual([two.lines.length, two.bad().filter((l) => !/^NOT OK the pace/.test(l))], [5, []], two.lines.join('\n'));
  for (const secret of Object.values(keys)) assert.ok(!two.lines.join().includes(secret));
  // its result was taken by nobody: none waits, and none went anywhere
  for (const end = Date.now() + 15000; ; await sleep(250)) {
    const s = await stats();
    if (s.procs[0].outbox === 0 && s.procs[0].rooms === 0) break;
    assert.ok(Date.now() < end, JSON.stringify(s.procs));
  }

  // one that stays full is said, and is no match
  ask.full = Infinity;
  const never = said();
  assert.equal(await fight(base, keys, never.say, { patience: 1200 }), false);
  assert.match(never.bad().join(), /two seats in one room: it takes no new room: full, for \d s$/);
  ask.full = 0;

  // keys of another machine get no seat; and once players come here, no test match is played among them
  const wrong = said();
  assert.equal(await fight(base, { ...keys, server: randomBytes(32).toString('hex') }, wrong.say), false);
  assert.match(wrong.bad().join(), /the answer is 401/);
  ask.is = '/v1/mm';
  const joined = said();
  assert.equal(await fight(base, keys, joined.say), false);
  assert.match(joined.bad().join(), /this host is joined/);
});

test('a front that lets more in than it should is found', async () => {
  const dir = folder();
  writeFileSync(join(dir, 'box'), '{"v":1,"name":"g1","at":5,"keys":null,"state":"AAAA"}\n');
  const s = createServer((req, res) => {
    req.resume();
    if (req.url === '/house/box' && req.method === 'GET') return res.end(readFileSync(join(dir, 'box')));
    if (req.url === '/state') return res.end('{}');
    if (req.url === '/v1/mm' && req.method === 'POST') return res.writeHead(200).end('{}');
    return res.writeHead(404, req.url === '/robots.txt' ? { 'x-by': 'me' } : {}).end();
  });
  await new Promise((r) => s.listen(0, '127.0.0.1', r));
  ends.push(() => {
    s.closeAllConnections();
    s.close();
  });
  const r = said();
  await doors(`http://127.0.0.1:${s.address().port}`, r.say);
  const bad = r.bad().join('\n');
  assert.match(bad, /every wrong way in is the same empty 404: a path of nobody: 404, the state of the match server: 200/);
  assert.match(bad, /an ask that nobody signed is refused: HTTP 200/);
  assert.ok(WRONG.length > 8);
});

test('the command: what it does not read, and what a proxy leaves out', async () => {
  const lines = [];
  const say = (l) => lines.push(l);
  for (const argv of [[], ['a.example.in', 'b.example.in'], ['--inside', 'a.example.in'], ['a.example.in', '--what'], ['a.example.in', '--keys']]) assert.equal(await run(argv, { say, env: {} }), 2, argv.join(' '));
});

test('what runs on the machine finds all its files in the folders that the machine fetches', () => {
  const kit = /sparse-checkout set LoneWolfArena\/server\/\{([^}]+)\}/.exec(readFileSync(join(SERVER, 'house/start.sh'), 'utf8'))[1].split(',');
  const seen = new Set();
  const walk = (file) => {
    if (seen.has(file)) return;
    seen.add(file);
    const rel = relative(SERVER, file);
    assert.ok(kit.some((d) => rel.startsWith(`${d}/`)), `${rel} is not in ${kit.join(', ')}`);
    for (const [, path] of readFileSync(file, 'utf8').matchAll(/^(?:import|export)\b[^;]*?from '(\.[^']+)'/gm)) walk(join(dirname(file), path));
    for (const [, path] of readFileSync(file, 'utf8').matchAll(/new URL\('(\.[^']+)', import\.meta\.url\)/g)) assert.ok(existsSync(join(dirname(file), path)), path);
  };
  for (const f of ['house/check.mjs', 'house/keeper.mjs', 'house/seal.mjs', 'house/nobody.mjs', 'match/src/node/main.js', 'match/load/many.mjs']) walk(join(SERVER, f));
  assert.ok(seen.size > 20);
});
