// The load test for a machine with several cores (load/many.mjs; design/MATCH_SERVER.txt, LOAD TEST): that it
// runs, says what it saw in its form, and says by itself when its numbers are worth nothing. No number is
// looked at here: this machine may be busy with anything. For the same reason what a room process measures
// of it is put aside (machine_rooms.mjs): with every timer late, the server would take no room for minutes.
import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { createServer } from 'node:http';
import { connect } from 'node:net';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { HEAD, ask, coresOf, halvesOf, lineOf, needed, optionsOf, run, verdictOf, whyNot } from '../load/many.mjs';

const MANY = fileURLToPath(new URL('../load/many.mjs', import.meta.url));
process.env.ROOM_PROGRAM = fileURLToPath(new URL('./machine_rooms.mjs', import.meta.url));
const ROW = /^ solo +2 +\d+ +\d+ +\d+ +- +\d+\.\d +\d+ +\d+ +\d+\.\d +\d+ {2}\d+ \d+(?: {2}NOT VALID)?$/;

test('two processes for three seconds: the table has its form', async () => {
  const said = [];
  const out = await run({ procs: [2], modes: ['solo'], seconds: 3, most: 2 }, { say: (l) => said.push(l) });
  assert.match(said[0], /^THE MATCH SERVER ON A MACHINE WITH \d+ CORES$/);
  assert.equal(said[1], HEAD);
  assert.match(said[2], ROW);
  assert.match(said[3], /^(?:MEASURED {4}solo: 2 processes held \d+ players|(?:NOT VALID {3}|FAIL {8})solo, 2 processes: )/);
  assert.equal(said.length, 4);
  const [row] = out.rows;
  assert.deepEqual([out.v, out.rows.length, row.mode, row.procs, row.busy.length, row.rooms > 0, row.players > 0], [1, 1, 'solo', 2, 2, true, true]);
  assert.equal(out.good, !/^NOT VALID|^FAIL/.test(said[3]));
});

test('an ask whose line breaks is made again, as phones do; a server that is not there is said, with the reason', async (t) => {
  let asked = 0;
  const server = createServer((req, res) => (++asked < 3 ? req.socket.destroy() : res.end('{"ok":true,"wait":true}')));
  await new Promise((r) => server.listen(0, '127.0.0.1', r));
  t.after(() => server.close());
  const s = { url: `http://127.0.0.1:${server.address().port}`, keys: { server: 'k'.repeat(32) } };
  assert.deepEqual([await ask(s, { q: 'x' }), asked], [{ ok: true, wait: true }, 3]);
  await new Promise((r) => {
    server.close(r);
    server.closeAllConnections();
  });
  await assert.rejects(ask(s, { q: 'x' }), /^Error: many: the matchmaker does not answer \(ECONNREFUSED\)/);
});

const row = (o) => ({ mode: 'solo', procs: 1, rooms: 20, players: 40, late: 0.2, worst: 9, skipped: 0, busy: [80], parent: 3, phones: 40, waited: 0.4, why: [], ...o });
const judged = (rows, more = {}) => verdictOf({ rows: rows.map((r) => ({ ...r, why: whyNot(r) })), ...more });

test('NOT VALID is said when the phones were short of processor, or the server had to wait for one', () => {
  assert.deepEqual(whyNot(row({ phones: 85, waited: 2 })), []);
  const busy = judged([row(), row({ procs: 3, players: 120, busy: [80, 80, 80], phones: 97.4 })]);
  assert.deepEqual([busy.good, busy.lines], [false, ['NOT VALID   solo, 3 processes: the phones\' own process was 97 % busy (85 at most). So this says nothing about the server']]);
  const waits = judged([row({ waited: 12.34 }), row({ procs: 3, players: 120 }), row({ mode: 'br', players: 500 })]);
  assert.equal(waits.good, false);
  assert.match(waits.lines[0], /^NOT VALID {3}solo, 1 process: the server had to wait for a processor 12\.3 % of the time \(2 at most\)/);
  assert.match(waits.lines[1], /^MEASURED {4}br: 1 process held 500 players in time/, 'the other mode still says something');
  assert.match(lineOf({ ...row({ waited: 12 }), why: whyNot(row({ waited: 12 })) }), / 80 {2}NOT VALID$/);
  // (a system that does not say it is no proof that all was well)
  assert.match(judged([row({ waited: null })]).lines[0], /^NOT VALID .*this system does not say/);
  const asks = judged([row()], { asks: [{ rate: 333, why: whyNot({ phones: 90, waited: 0 }) }], front: [{ mode: 'br', why: whyNot({ phones: 20, waited: 3 }) }] });
  assert.equal(asks.good, false);
  assert.match(asks.lines.join('\n'), /\nNOT VALID {3}333 asks a second: .*\nNOT VALID {3}br through the front: /);
});

test('PASS: three processes hold 2.6 times the players of one, two 1.8 times; what stays late is no capacity', () => {
  assert.deepEqual([1, 2, 3, 4].map(needed), [0.9, 1.8, 2.6, 3.5]);
  const of = (procs, players, o) => judged([row(), row({ procs, players, ...o })]);
  assert.deepEqual(of(3, 104).lines, ['PASS        solo: 3 processes held 104 players in time, 2.60 times those of one (2.6 is needed)']);
  assert.match(of(3, 103).lines[0], /^FAIL {8}solo: /);
  assert.deepEqual([of(2, 72).good, of(2, 71).good, of(3, 103).good], [true, false, false]);
  const late = of(3, 120, { late: 1.4 });
  assert.deepEqual([late.good, late.lines], [false, ['FAIL        solo, 3 processes: 1.4 % of the ticks still came late with a quarter fewer rooms']]);
});

test('the halves of a machine: two threads of one core stay on one side', () => {
  assert.deepEqual(halvesOf(['0-1', '0-1', '2-3', '2-3', '4-5', '4-5', '6-7', '6-7']), { server: '0,1,2,3', phones: '4,5,6,7' });
  assert.deepEqual(halvesOf(['0,4', '1,5', '2,6', '3,7', '0,4', '1,5', '2,6', '3,7']), { server: '0,1,4,5', phones: '2,3,6,7' });
  assert.deepEqual(halvesOf(['0', '1', '2', '3']), { server: '0,1', phones: '2,3' });
  assert.equal(halvesOf(['0-1', '0-1']), null, 'one core has no halves');
  assert.deepEqual(coresOf('0-2,5'), [0, 1, 2, 5]);
});

test('what it does not know is said before anything starts', () => {
  const o = optionsOf(['--procs', '1,3', '--modes', 'br', '--server-cores', '0-3', '--phone-cores', '4-7']);
  assert.deepEqual([o.procs, o.modes, o.seconds, o.asks, o.serverCores, o.phoneCores, o.by, o.serve, o.most], [[1, 3], ['br'], 60, [], '0-3', '4-7', '', '', Infinity]);
  assert.equal(optionsOf(['--most', '2']).most, 2);
  for (const [argv, why] of [[['--what', '1'], /unknown option --what/], [['--procs', '0'], /from 1 to 32/], [['--most', '0'], /from 1 to 100000/], [['--modes', 'duel'], /knows solo, squad and br/], [['--server-cores', '0-3'], /go together/], [['--seconds'], /unknown option --seconds/], [['--by', 'air'], /knows front/]]) {
    assert.throws(() => optionsOf(argv), why);
  }
});

test('the server does not start where the front asks: that port comes back, so that the reason is heard there', { timeout: 300000 }, async (t) => {
  const taken = createServer().listen(0, '127.0.0.1');
  await new Promise((r) => taken.once('listening', r));
  t.after(() => taken.close());
  const did = [];
  const front = { url: 'ws://127.0.0.1:9', port: taken.address().port, before: async () => did.push('given'), after: async () => did.push('back'), told: () => {} };
  await assert.rejects(run({ procs: [1], modes: ['solo'], seconds: 1, most: 1, front }, { say: () => {} }), /EADDRINUSE/);
  assert.deepEqual(did, ['given', 'back']);
});

/** What the front does with a match's socket and with the gated way (world/Caddyfile.common), without TLS. */
async function frontTo(port) {
  const server = createServer(async (req, res) => {
    const r = await fetch(`http://127.0.0.1:${port}/state`, { headers: { 'x-forwarded-for': '192.0.2.9' } }).catch(() => null);
    res.writeHead(r?.status ?? 502).end(await r?.text());
  });
  server.on('upgrade', (req, socket, head) => {
    const to = connect(port, '127.0.0.1', () => {
      const lines = Object.entries(req.headers).map(([k, v]) => `${k}: ${v}`);
      to.write([`GET ${req.url} HTTP/1.1`, ...lines, 'x-forwarded-for: 192.0.2.9', '', ''].join('\r\n'));
      to.write(head);
      socket.pipe(to).pipe(socket);
    });
    for (const [a, b] of [[to, socket], [socket, to]]) a.on('error', () => b.destroy()).on('close', () => b.destroy());
  });
  await new Promise((r) => server.listen(0, '127.0.0.1', r));
  return { server, port: server.address().port };
}

const freePort = () => new Promise((resolve) => {
  const s = createServer().listen(0, '127.0.0.1', () => {
    const { port } = s.address();
    s.close(() => resolve(port));
  });
});

test('with --serve it says on its port how far it is, also while the match server itself has that port, and then the table', async (t) => {
  const port = await freePort();
  const front = await frontTo(port);
  const lines = [];
  const child = spawn(process.execPath, ['--disable-warning=ExperimentalWarning', MANY, '--serve', String(port), '--procs', '1', '--modes', 'solo', '--seconds', '3', '--asks', '20', '--seats', '20', '--most', '2'], {
    env: { ...process.env, FRONT: `ws://127.0.0.1:${front.port}` }, stdio: ['ignore', 'pipe', 'pipe'],
  });
  const ended = new Promise((r) => child.on('exit', r));
  for (const s of [child.stdout, child.stderr]) s.setEncoding('utf8').on('data', (x) => lines.push(x));
  t.after(async () => {
    child.kill('SIGKILL');
    await ended;
    front.server.close();
    front.server.closeAllConnections();
  });
  const ats = new Set();
  let load = null;
  for (const end = Date.now() + 400000; !load?.done;) {
    assert.ok(Date.now() < end && child.exitCode === null, `it goes on: ${lines.join('')}`);
    const r = await fetch(`http://127.0.0.1:${front.port}/gate/match`).then((x) => (x.ok ? x.json() : null)).catch(() => null);
    // (in its first moment on that port the match server still speaks of itself)
    if (r?.load) {
      assert.equal(r.v, 1);
      ats.add(r.load.at);
      ({ load } = r);
    }
    await new Promise((x) => setTimeout(x, 200));
  }
  assert.equal(load.failed, '');
  // (its last word on that way it says again once it has its port back, so that one proves nothing)
  assert.ok([...ats].some((a) => /^solo, 1 process, through the front: .*, until all fight$/.test(a)), `asked while the match server had the port: ${[...ats].join(' | ')}`);
  assert.deepEqual([load.result.rows.length, load.result.asks.map((a) => [a.seats, a.rate]), load.result.front.map((f) => [f.mode, f.procs, f.players > 0])], [1, [[20, 20]], [['solo', 1, true]]]);
  assert.ok(load.lines.includes(HEAD) && load.lines.some((l) => l.startsWith('THROUGH THE FRONT')) && load.lines.some((l) => l.startsWith('ASKS AT THE PARENT')));
  assert.deepEqual(load.lines.slice(-load.result.lines.length), load.result.lines, 'the last word is the verdict');
  assert.equal((await fetch(`http://127.0.0.1:${port}/`)).status, 404, 'what the health check of its container asks for');
});
