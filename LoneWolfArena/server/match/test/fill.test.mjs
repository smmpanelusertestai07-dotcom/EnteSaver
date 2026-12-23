// THE SCRIPTED PLAYERS of a test world (../load/fill.mjs, ../load/fill_brain.mjs). First without a socket, in the
// test host's own time: a match of eight to its end, two of these tests' phones and six of them, and how well the two
// settings shoot. Then where they play and where not. Then the program itself in a test world on this machine (the
// accounts server in this process, the stand-in of the kit's front, the Node host, real sockets): it signs up,
// searches, is stopped in the middle of a match, plays again, and joins a custom room.
import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import { createServer } from 'node:http';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { after, before, test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { SERVER_KEY, TICKET_KEY, sleep, startHost, until } from './node_kit.mjs';
import { FakeHost, Phone, TICK_MS, brawler, claims } from './room_harness.mjs';
import { AIM, Field } from '../load/fill_brain.mjs';
import { Crew, Filler, Refused, isLiveName, socketsOpen, testWorld } from '../load/fill.mjs';
import { Phone as LoadPhone, mulberry32 } from '../load/phones.mjs';
import { flagsOf } from '../src/core/anticheat.js';
import { BTN, C as CT, MODE, PHASE, PROTO, S, decodeClient, q } from '../src/core/codec.js';
import { Rng } from '../src/core/combat.js';
import { NUMBERS_V } from '../src/core/gen/weapons.js';
import { MatchRoom } from '../src/core/room.js';
import { MAPS, RESULT_REASON } from '../src/core/rules.js';
import { Account, addressOf } from '../../world/check.mjs';
import { freePort, standIn } from '../../world/test/front.mjs';
import { NEW_ACCOUNTS, NO_MONEY } from '../../world/world.mjs';
import worker from '../../src/index.js';
import { makeEnv } from '../../test/helpers.mjs';

const SERVER = fileURLToPath(new URL('../../', import.meta.url));
const GATE = 'abcdefghijklmnopqrstuvwxyz012345';

// ------------------------------------------------------------ in the test host's own time

/** A 4 V 4 whose slots 0 to 3 are one side; own: the slots of these tests' phones, the others are fill players with the aim of their side. */
function stage({ own = [], aims = ['middle', 'middle'], seed = 1 } = {}) {
  const tickets = {}, players = [];
  for (let s = 0; s < 8; s++) {
    const team = s < 4 ? 0 : 1;
    players.push({ slot: s, team, account: `acct-${s}` });
    tickets[`t${s}`] = claims(s, { mode: MODE.SQUAD, team });
  }
  const host = new FakeHost({ seed, tickets });
  const room = new MatchRoom(host, { id: 'room-1', mode: MODE.SQUAD, map: 1, teams: 2, maxPlayers: 8, players, rules: null });
  room.start();
  const field = new Field(MAPS[1]), crew = [], phones = [], fight = brawler(room, new Rng(seed));
  for (let s = 0; s < 8; s++) {
    if (own.includes(s)) {
      const ph = new Phone(room);
      ph.hello(`t${s}`);
      ph.send({ type: CT.READY, ready: 1 });
      phones.push(ph);
      continue;
    }
    const f = new Filler({ url: '', ticket: `t${s}`, slot: s, seed: s, aim: AIM[aims[s < 4 ? 0 : 1]], rand: mulberry32(100 * seed + s), fieldOf: () => field });
    const line = {
      receive: (bytes) => f._got(bytes, host.t),
      onClose: (code) => {
        f.code = code;
        f._end();
      },
    };
    f.sent = [];                                   // (its PICKs and what else is no INPUT)
    f.pressed = 0;                                 // every button it ever pressed
    f.ws = {
      readyState: 1,
      send(bytes) {
        const m = decodeClient(bytes);
        if (m.type !== CT.INPUT) f.sent.push(m);
        else for (const k of m.ticks) f.pressed |= k.buttons;
        room.message(line, bytes);
      },
      close: () => room.closed(line),
    };
    room.open(line);
    f.hello();
    crew.push(f);
  }
  const step = () => {
    for (const ph of phones) ph.produce(room.tick, fight);
    host.advance(TICK_MS);
    for (const f of crew) f.pump(host.t);
  };
  return { host, room, crew, phones, step };
}

test('a match of eight to its end: two phones of these tests and six fill players, who walk, fight and leave nothing behind', () => {
  const { host, room, crew, phones, step } = stage({ own: [3, 7] });
  const m = room.match, walked = new Map(), at = new Map(), pushed = new Map();
  let longest = 0;
  for (let i = 0; i < 60 * 60 * 15 && !crew[0].result; i++) {
    step();
    for (const f of crew) {
      const him = m.fighters[f.slot], b = him.m.body, was = at.get(f.slot);
      if (m.phase !== PHASE.FIGHT || !him.alive || him.knocked) {
        at.delete(f.slot);
        pushed.delete(f.slot);
        continue;
      }
      if (was) walked.set(f.slot, (walked.get(f.slot) ?? 0) + Math.hypot(b.x - was.x, b.z - was.z));
      at.set(f.slot, { x: b.x, z: b.z });
      // how long it goes on pushing the stick without getting anywhere (in a duel it goes from side to side)
      const from = pushed.get(f.slot);
      if (f.brain.sees || Math.hypot(f.brain.out.mx, f.brain.out.my) < 40 || !from || Math.hypot(b.x - from.x, b.z - from.z) > 0.5) pushed.set(f.slot, { x: b.x, z: b.z, i });
      else longest = Math.max(longest, i - from.i);
    }
  }
  const [row] = host.results, six = crew.map((f) => row?.players.find((p) => p.slot === f.slot));
  assert.ok(row, 'the match has an end');
  assert.equal(row.reason, RESULT_REASON.ROUNDS, 'played to the last round');
  assert.ok(crew.every((f) => f.result) && phones.every((ph) => ph.last(S.RESULT)), 'everybody hears of it');
  assert.ok(row.players.every((p) => p.joined && !p.left), 'nobody left');
  assert.ok(crew.every((f) => f.kick === null && f.errors === 0), 'the room has nothing to say against what they send');
  assert.deepEqual(host.tampered, []);
  for (const p of six) assert.deepEqual(flagsOf(p.measures), { R: 0, S: 0, H: 0, A: 0 }, 'they play as people do');
  for (const f of crew) {
    assert.ok(f.sent.some((x) => x.type === CT.PICK), 'it takes a gun');
    assert.ok(f.pressed & BTN.FIRE, 'it fires');
    assert.equal(f.pressed & (BTN.THROW | BTN.WALL | BTN.ASSIST), 0, 'no frag, no wall');
    assert.ok(walked.get(f.slot) > 60, `it walks (${Math.round(walked.get(f.slot))} m)`);
  }
  assert.ok(longest < 60 * 3, `nobody pushes at one spot for ever (${(longest / 60).toFixed(1)} s)`);
  assert.ok(six.reduce((sum, p) => sum + p.damage, 0) > 600, 'their shots hit somebody');
});

test('how well they shoot: middle hits about one shot in three, weak about one in four', () => {
  const { room, crew, step } = stage({ aims: ['weak', 'middle'], seed: 5 }), m = room.match;
  for (let i = 0; i < 60 * 60 * 15 && !crew[0].result; i++) step();
  const of = (team, k) => crew.reduce((sum, f) => sum + (m.fighters[f.slot].team === team ? m.fighters[f.slot].stats[k] : 0), 0);
  const [weak, middle] = [0, 1].map((team) => {
    assert.ok(of(team, 'shots') > 100, `${of(team, 'shots')} shots`);
    return of(team, 'hits') / of(team, 'shots');
  });
  assert.ok(middle > 0.25 && middle < 0.45 && weak > 0.12 && weak < 0.35 && weak < middle, `weak: ${weak}, middle: ${middle}`);
});

test('the map as they walk it: a way from everywhere to everywhere, and round a wall that somebody puts up', () => {
  const map = MAPS[1], field = new Field(map), rand = mulberry32(3);
  const way = (a, b) => field.way(field.xOf(a), field.zOf(a), field.xOf(b), field.zOf(b));
  const [a, b] = [map.spawn_a, map.spawn_b].map((p) => field.near(p[0], p[2]));
  for (let i = 0; i < 60; i++) {
    const from = i ? field.any(rand) : a, to = i ? field.any(rand) : b, steps = way(from, to);
    assert.ok(from === to || steps.at(-1) === to, 'there is a way');
    let was = from;
    for (const c of steps) {
      assert.ok(field.free(c) && Math.hypot(field.xOf(c) - field.xOf(was), field.zOf(c) - field.zOf(was)) < 0.6, 'one step after the other, on the free floor');
      was = c;
    }
  }
  const plain = way(a, b), mid = plain[plain.length >> 1];
  const wall = { id: 7, x: q.pos16(field.xOf(mid)), y: 0, z: q.pos16(field.zOf(mid)), yaw: q.yaw16(Math.PI / 2) };
  field.wall(wall);
  field.wall(wall);                                // (each of the players tells of it)
  const round = way(a, b);
  assert.ok(!field.free(mid) && !round.includes(mid) && round.at(-1) === b, 'round the wall');
  field.gone(7);
  assert.deepEqual(way(a, b), plain, 'and as before once it is gone');
});

// ------------------------------------------------------------ where they play

/** A server on this machine that answers as answer(path) says: {status, body}, or {cut: true}: its line breaks. */
async function serverOf(t, answer) {
  const asked = [];
  const server = createServer((req, res) => {
    asked.push(req.url);
    const { status = 200, body = '', cut = false } = answer(req.url) ?? { status: 404 };
    if (cut) return req.socket.destroy();
    res.writeHead(status, { 'content-length': Buffer.byteLength(body) }).end(body);
  });
  await new Promise((ok) => server.listen(0, '127.0.0.1', ok));
  t.after(() => {
    server.close();
    server.closeAllConnections();
  });
  return { asked, url: `http://127.0.0.1:${server.address().port}/${GATE}` };
}

function folder(t) {
  const dir = mkdtempSync(join(tmpdir(), 'wa-fill-'));
  t.after(() => rmSync(dir, { recursive: true, force: true }));
  return dir;
}

const status = (o = {}) => JSON.stringify({ ok: true, v: 1, test_mode: false, cfg: { features: { buy: false, withdraw: false, gift: false, paid: false } }, ...o });

test('only a test world: a live name, an address nobody calls a test world, a server without a gate and one with money are refused', async (t) => {
  for (const host of ['wa-api.example.workers.dev', 'wa-match.example.workers.dev', 'wa-match.example.com', 'play.wa-api.example.com', 'other.example.workers.dev', 'site.pages.dev']) {
    assert.ok(isLiveName(host), host);
  }
  for (const host of ['world.example', 'wolf-world-front.example.workers.dev', 'wave.example', '127.0.0.1', 'localhost']) assert.ok(!isLiveName(host), host);

  const dir = folder(t), file = join(dir, 'world.url');
  const no = async (text, why) => {
    writeFileSync(file, `${text}\n`);
    await assert.rejects(testWorld(file), (e) => {
      assert.ok(e instanceof Refused, String(e.stack));
      assert.match(e.message, why);
      assert.ok(!/127\.0\.0\.1|example|abcdef/.test(e.message), 'the address is not said');
      return true;
    });
  };
  await assert.rejects(testWorld(join(dir, 'nothing')), /the file cannot be read \(ENOENT\)/);
  await no('https://world.example', /does not hold the address of a test world/);

  // nobody is asked anything before somebody says that it is a test world
  const says = { body: status() }, open = new Set();
  const { asked, url } = await serverOf(t, (path) => (path === `/${GATE}/v1/status` || open.has(path) ? says : null));
  await no(url, /nothing says that this is a test world.*world\.url\.test/);
  writeFileSync(join(dir, 'world.json'), JSON.stringify({ url: `https://another.example/${GATE}` }));
  await no(url, /nothing says that this is a test world/);
  assert.deepEqual(asked, []);

  // the flag file; or the kit's own world.json, beside it or given itself
  writeFileSync(`${file}.test`, '');
  await no(`https://wa-api.example.workers.dev/${GATE}`, /a server of the live game/);
  writeFileSync(file, `${url}\n`);
  assert.equal((await testWorld(file)).gate, GATE);
  rmSync(`${file}.test`);
  writeFileSync(join(dir, 'world.json'), JSON.stringify({ url }));
  assert.equal((await testWorld(file)).url, url);
  assert.equal((await testWorld(join(dir, 'world.json'))).url, url);

  // what the server itself says
  for (const on of ['buy', 'withdraw', 'gift', 'paid']) {
    says.body = status({ cfg: { features: { buy: false, withdraw: false, gift: false, paid: false, [on]: true } } });
    await no(url, /something about money switched on/);
  }
  says.body = status({ test_mode: true });
  await no(url, /something about money switched on/);
  says.body = status({ cfg: {} });
  await no(url, /something about money switched on/);
  says.body = '{"ok":false,"err":"off"}';
  await no(url, /does not say how it is \(HTTP 200\)/);
  says.body = status();
  open.add('/v1/status');
  await no(url, /answers without its gate/);
  open.clear();
  says.status = 502;
  await no(url, /does not say how it is \(HTTP 502\)/);
  const gone = url.replace(/:\d+\//, `:${await freePort()}/`);
  writeFileSync(join(dir, 'world.json'), JSON.stringify({ url: gone }));
  await no(gone, /the world does not answer from here \(ECONNREFUSED\)/);

  // a place that lets no socket through is found before anybody searches
  await assert.rejects(socketsOpen(addressOf(url)), (e) => e instanceof Refused && /socket does not open/.test(e.message));
});

/** Starts the program; its lines, and its exit code once it has ended. */
function program(t, ...args) {
  const p = spawn(process.execPath, ['match/load/fill.mjs', ...args], { cwd: SERVER, env: { PATH: process.env.PATH }, stdio: ['ignore', 'pipe', 'pipe'] });
  const out = { text: '', code: null, kill: (signal) => p.kill(signal) };
  for (const s of [p.stdout, p.stderr]) s.on('data', (d) => (out.text += d));
  out.ended = new Promise((ok) => p.on('close', (code) => ok((out.code = code))));
  t.after(() => p.kill('SIGKILL'));
  return out;
}

test('the command says what is wrong with it, and does nothing then', async (t) => {
  const file = join(folder(t), 'world.url');
  writeFileSync(file, `https://world.example/${GATE}\n`);
  const runs = [
    [[], /which world\?/], [[`https://world.example/${GATE}`], /the address stays out of the command/], [[file, '--players', '17'], /a number from 1 to 16/],
    [[file, '--aim', 'strong'], /weak or middle/], [[file, '--room', '12345'], /the six digits/], [[file, '--again', '--room', '123456'], /good for one match/],
    [[file, '--quick'], /what is --quick\?/],
  ].map(([args, why]) => ({ p: program(t, ...args), why }));
  for (const { p, why } of runs) {
    assert.equal(await p.ended, 2);
    assert.match(p.text, why);
    assert.match(p.text, /usage: node match\/load\/fill\.mjs/);
    assert.ok(!p.text.includes(GATE), 'the address is not said');
  }
  const p = program(t, file);
  assert.equal(await p.ended, 1);
  assert.match(p.text, /^nothing says that this is a test world\. .*world\.url\.test, and start again\n$/);
});

test('they ask for a seat as the app does: which build, which numbers, which maps they have, and what they look for', () => {
  const ask = (o) => new Crew({ url: 'https://world.example' }, o)._askOf({ q: 'x' });
  const same = { q: 'x', proto: PROTO, numbers: NUMBERS_V, app: 'unity', maps: Object.keys(MAPS).map(Number) };
  assert.deepEqual(ask({}), { ...same, mode: MODE.SQUAD });
  assert.deepEqual(ask({ room: '123456' }), { ...same, code: '123456' });
});

test('signing up: a player whose line breaks asks again; a world that takes no more accounts ends it with a word', async (t) => {
  let hellos = 0, full = false;
  const { url } = await serverOf(t, (path) => {
    if (!path.endsWith('/v1/hello')) return { body: '{"ok":true,"wait":true,"retry_ms":2000,"waiting":2}' };
    hellos++;
    return full ? { status: 429, body: '{"ok":false,"err":"accounts"}' } : hellos === 2 ? { cut: true } : { body: '{"ok":true}' };
  });
  const lines = [], crew = new Crew(addressOf(url), { players: 2, say: (line) => lines.push(line) });
  const over = crew.run();
  await Promise.race([over, until(() => lines.includes('2 players have signed up'), () => lines.join())]);
  crew.stop();
  await over;
  assert.equal(hellos, 3);
  full = true;
  await assert.rejects(new Crew(addressOf(url), { players: 2, say: () => {} }).run(), (e) => e instanceof Refused && /takes no more new accounts from here today/.test(e.message));
  assert.equal(hellos, 4, 'nobody asks a second time then');
});

// ------------------------------------------------------------ the program in a test world on this machine

const world = { host: null, front: null, api: null, dir: '', file: '', asked: new Set(), fetch: globalThis.fetch };

before(async () => {
  world.host = await startHost();
  const vars = { TEST_MODE: 'false', MATCH_TICKET_KEY: TICKET_KEY, MATCH_SERVER_KEY: SERVER_KEY, API_LIMITS: JSON.stringify({ NEW_ACCOUNTS_PER_IP: NEW_ACCOUNTS }) };
  const env = makeEnv(vars, { signup_bonus: 0, withdraw_min_bought: 0, features: NO_MONEY });
  world.api = createServer(async (req, res) => {
    world.asked.add(`${req.method} ${req.url}`);
    const parts = [];
    for await (const c of req) parts.push(c);
    const r = await worker.fetch(new Request(`http://127.0.0.1${req.url}`, { method: req.method, headers: req.headers, body: parts.length ? Buffer.concat(parts) : undefined }), env);
    res.writeHead(r.status, Object.fromEntries(r.headers)).end(Buffer.from(await r.arrayBuffer()));
  });
  await new Promise((ok) => world.api.listen(0, '127.0.0.1', ok));
  world.front = await standIn({ gate: GATE });
  Object.assign(world.front.to, { api: `http://127.0.0.1:${world.api.address().port}`, match: world.host.url });
  // the seats' addresses are the front's; the accounts server asks the match server on a way of its own, as in the kit
  env.MATCH_NODE_URL = world.front.origin;
  globalThis.fetch = (r, o) => world.fetch(r instanceof Request && r.url === `${world.front.origin}/v1/mm` ? new Request(`${world.host.url}/v1/mm`, r) : r, o);
  world.dir = mkdtempSync(join(tmpdir(), 'wa-fill-world-'));
  world.file = join(world.dir, 'world.url');
  writeFileSync(world.file, `${world.front.url}\n`);
  writeFileSync(`${world.file}.test`, '');
});

after(async () => {
  globalThis.fetch = world.fetch;
  world.front?.stop();
  world.api?.close();
  world.api?.closeAllConnections();
  if (world.host) await world.host.host.stop();
  if (world.dir) rmSync(world.dir, { recursive: true, force: true });
});

/** An ask made again when its line breaks, as a phone does (a server shuts a line on which nothing came for 5 s). */
async function again(ask) {
  for (let tries = 1; ; tries++) {
    try {
      return await ask();
    } catch (e) {
      if (tries === 5) throw e;
      await sleep(200);
    }
  }
}

/** A phone of these tests in the world: its account, and once it has a seat its line (it walks about at random). */
class Tester {
  constructor(t, name) {
    this.account = new Account(world.front.url, name);
    this.q = `tester-${name}`;
    this.phone = null;
    this.timer = null;
    t.after(() => this.leave());
  }

  async signUp() {
    assert.equal((await again(() => this.account.hello())).ok, true);
    return this;
  }

  ask(more) {
    return again(() => this.account.call('POST', '/v1/match/ticket', { q: this.q, proto: PROTO, numbers: NUMBERS_V, ...more }));
  }

  /** Searches (more: a quick match's mode, or a room's code) until there is a seat, and sits down. */
  async sit(more) {
    for (;;) {
      const r = await this.ask(more);
      assert.equal(r.ok, true, JSON.stringify(r));
      if (r.ticket) return this.join(r);
      await sleep(200);
    }
  }

  async join(seat) {
    const p = (this.phone = new LoadPhone({ url: seat.url, ticket: seat.ticket, slot: seat.slot, seed: seat.slot + 1, spots: 1 }));
    await p.open();
    p.hello();
    await until(() => p.welcome, 'a WELCOME');
    p.ready();
    this.timer = setInterval(() => p.pump(performance.now()), 8);
    return this;
  }

  leave() {
    clearInterval(this.timer);
    if (this.phone?.ws.readyState === 1) this.phone.leave();
  }
}

const sizeOfQueue = () => [...world.host.host.mm.mm.buckets.values()].reduce((n, b) => n + b.size, 0);
const said = (p, re) => until(() => re.test(p.text), () => `not said: ${re}\n${p.text}`);
/** What the program may never print: the address, its parts, a player's name or a ticket. */
const quiet = (p) => assert.ok(!new RegExp(`${GATE}|127\\.0\\.0\\.1|localhost|FILL|${world.front.origin.split(':').at(-1)}|[A-Za-z0-9_-]{24}`).test(p.text), p.text);

test('six players of the program and two phones meet in one 4 V 4; stopped in its middle they are gone at once and the others have their result', async (t) => {
  const p = program(t, world.file, '--aim', 'weak');
  await said(p, /6 of 8 are there/);
  const two = await Promise.all(['ONE', 'TWO'].map((name) => new Tester(t, name).signUp()));
  await Promise.all(two.map((x) => x.sit({ mode: MODE.SQUAD })));
  const room = world.host.host.rooms.get([...world.host.host.rooms.keys()].at(-1)), m = room.match;
  assert.deepEqual([m.fighters.length, two.map((x) => x.phone.welcome.team)], [8, [1, 1]], 'the four who came first are the other side');
  await until(() => m.phase === PHASE.FIGHT, 'the first fight');
  const ours = two.map((x) => x.phone.welcome.you), six = m.fighters.filter((f) => !ours.includes(f.slot)), from = six.map((f) => [f.m.body.x, f.m.body.z]);
  await until(() => six.every((f, i) => Math.hypot(f.m.body.x - from[i][0], f.m.body.z - from[i][1]) > 2), 'all six are on their way');

  p.kill('SIGINT');
  assert.equal(await p.ended, 0, p.text);
  await until(() => two.every((x) => x.phone.result), 'a result for those who stayed');
  assert.deepEqual([two[0].phone.result.winner, two[0].phone.result.reason], [1, RESULT_REASON.LEFT], 'the other side has nobody any more');
  await until(() => six.every((f) => room.players[f.slot].left), 'the six count as left');
  assert.ok(ours.every((s) => !room.players[s].left));
  assert.match(p.text, /6 players have signed up\n(.*\n)*a match has begun: 4 of these players on one side, 2 on the other\n {2}round 1, 0 : 0\nstopping: 6 players leave their match\nstopped: nobody of these players is left in the world\n$/);
  quiet(p);
  two.forEach((x) => x.leave());
  assert.deepEqual([...world.asked].sort(), [`GET /v1/status`, `POST /v1/hello`, `POST /v1/match/ticket`], 'they sign up and search, and that is all');
});

test('--again: a match that is over is followed by the next search; stopped then, nobody waits in the queue any more', async (t) => {
  const p = program(t, world.file, '--players', '4', '--again');
  await said(p, /4 of 8 are there/);
  const four = await Promise.all(['A', 'B', 'C', 'D'].map((name) => new Tester(t, name).signUp()));
  await Promise.all(four.map((x) => x.sit({ mode: MODE.SQUAD })));
  await said(p, /round 1, 0 : 0/);
  four.forEach((x) => x.leave());
  await said(p, /the match was won by the side with 4 of these players, after 0 min \d+ s \(this program took [\d.]+ % of one core meanwhile\)\n(.*\n)*searching a 4 V 4: 4 of 8 are there/);
  await until(() => sizeOfQueue() === 4, 'they wait again');
  p.kill('SIGTERM');
  assert.equal(await p.ended, 0, p.text);
  assert.equal(sizeOfQueue(), 0);
  quiet(p);
});

test('--room: they join a custom room by its code, its owner starts it, and the program ends with the match', async (t) => {
  const owner = await new Tester(t, 'OWNER').signUp(), open = await owner.ask({ code: 'new' });
  const p = program(t, world.file, '--players', '3', '--room', open.code);
  let there = 0;
  while (there < 4) {
    there = (await owner.ask({ code: open.code })).members.length;
    await sleep(200);
  }
  await owner.join(await owner.ask({ code: open.code, start: true }));
  assert.equal(owner.phone.welcome.mode, MODE.DUO);
  await said(p, /in the room: \d players; its owner starts it\n(.*\n)*a match has begun: 1 of these players on one side, 2 on the other/);
  owner.leave();
  p.kill('SIGINT');
  assert.equal(await p.ended, 0, p.text);
  assert.ok(!p.text.includes(open.code), 'the code is not said');

  const late = program(t, world.file, '--room', open.code);
  assert.equal(await late.ended, 1);
  assert.match(late.text, /there is no room with this code \(or its match has begun\)\n$/);
  quiet(late);
});
