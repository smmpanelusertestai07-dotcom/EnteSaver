// What the tests of the Node host (node_host.test.mjs, over_once.test.mjs) ask of it over real sockets, asked of this host
// on workerd: the two hosts answer alike, so that a match can be on either of them and no phone sees a difference. Not
// here: what only a machine of our own has (its address limits, its stop, its one command), and a new process or a stop
// in the middle of a match: cf_restart.test.mjs. wa-api is a stand-in here (cf_stack.test.mjs has the real one).
import assert from 'node:assert/strict';
import { connect } from 'node:net';
import { after, before, describe, test } from 'node:test';
import { Phone } from '../load/phones.mjs';
import { KICK, MODE, PHASE } from '../src/core/codec.js';
import { MM } from '../src/core/matchmaker.js';
import { PERSIST } from '../src/core/room.js';
import { dayOf } from '../src/cf/guard.js';
import { MAX_ASK, MM_PATH } from '../src/host/mm.js';
import { REPORT_PATH } from '../src/host/report.js';
import { checkSigned, signHeaders } from '../src/host/sign.js';
import { CF_KEY, addressOf, configOf, search, sleep, startMatch, ticketOf, until } from './cf_local.mjs';

const LONG = 120000;
const acc = (i) => search(i).account;
const paidId = (n) => `t-${n.toString(16).padStart(16, '0')}-${'ab'.repeat(8)}`;

describe('this host answers as the Node host does', { concurrency: true }, () => {
  let host;
  before(async () => {
    host = await startMatch();
  });
  after(() => host.stop());

  /** What wa-api was sent for a room: {path, signed, report} each. */
  const reportsOf = async (h, room) => {
    const all = await Promise.all(h.reports.map(async ({ headers, body }) => ({
      signed: await checkSigned(CF_KEY, headers, 'POST', REPORT_PATH, new TextEncoder().encode(body), Date.now()), report: JSON.parse(body),
    })));
    return all.filter((r) => r.report.id.startsWith(`${room}:`));
  };
  /** Two phones in a room, welcomed and ready; stop() ends their lines. */
  const joined = async (h, config) => {
    const url = await addressOf(h, config.id);
    const phones = await Promise.all([0, 1].map(async (slot) => new Phone({ url, ticket: await ticketOf(config, slot), slot, seed: slot + 1 })));
    await Promise.all(phones.map((p) => p.open()));
    for (const p of phones) p.hello();
    await until('both are welcomed', () => phones.every((p) => p.welcome), LONG);
    for (const p of phones) p.ready();
    const timer = setInterval(() => phones.forEach((p) => p.pump(performance.now())), 16);
    return { phones, stop: () => (clearInterval(timer), phones.forEach((p) => p.close())) };
  };
  const roundBegan = (p) => until('the round began', () => p.round?.phase === PHASE.PREP, LONG);

  test('HTTP: 404, 405, 426; a line to a room this host does not have hears ROOM_CLOSED', async () => {
    const at = (await addressOf(host, 'room-1')).replace('ws:', 'http:');
    const st = async (url, init) => (await fetch(url, init)).status;
    const root = new URL('/', at).href;
    assert.equal(await st(at), 426);
    assert.equal(await st(at, { method: 'POST' }), 405);
    assert.equal(await st(`${at}?x=1`), 426);
    for (const path of ['', 'v1/match/a.b', 'v1/match/a/b', `v1/match/${'x'.repeat(65)}`, 'v1/match/', 'v1/nope']) assert.equal(await st(root + path), 404, path);
    const p = new Phone({ url: await addressOf(host, 'nobody-made-it'), ticket: '', slot: 0, seed: 1 });
    await p.open();
    await until('its line is closed', () => p.code !== null, LONG);
    assert.deepEqual([p.code, p.kick, p.c.down], [4000 + KICK.ROOM_CLOSED, KICK.ROOM_CLOSED, 1]);
  });

  test("a whole match: wa-api's signed asks make the room; tickets checked; the result reported, signed, once, and nothing of the room kept", async () => {
    assert.deepEqual((await host.ask(search(1))).body, { ok: true, wait: true, retry_ms: MM.POLL_MS, waiting: 1 });
    const b = (await host.ask(search(2))).body;
    const a = (await host.ask(search(1))).body;
    assert.match(a.room, /^q-[0-9a-f]{24}$/);
    assert.deepEqual([a.room, a.slot, b.slot], [b.room, 0, 1]);
    const config = { ...configOf(a.room), players: [{ slot: 0, team: 0, account: acc(1) }, { slot: 1, team: 1, account: acc(2) }] };
    assert.equal(await host.make(config), false, 'made already: it keeps its first');
    const { phones: [pa, pb], stop } = await joined(host, config);
    try {
      assert.deepEqual([pa.welcome.you, pb.welcome.you], [0, 1]);
      await roundBegan(pa);
      pb.leave();
      await until('a wins, b is out', () => pa.result && pb.code !== null, LONG);
      assert.deepEqual([pa.result.winner, pa.result.reason, pb.code], [0, 1, 4000 + KICK.LEFT]);
      const [r, ...more] = await until('the report', async () => (await reportsOf(host, a.room)).length > 0 && reportsOf(host, a.room), LONG);
      assert.deepEqual([r.signed, r.report.id, r.report.host, r.report.kind, more], [true, `${a.room}:r`, 'cf', 'result', []]);
      assert.deepEqual([r.report.row.room, r.report.row.winner, r.report.row.reason], [a.room, 0, 1]);
      assert.deepEqual(r.report.row.players.map((p) => [p.account, p.left]), [[acc(1), false], [acc(2), true]]);
      await until('nothing kept', async () => (await host.look(a.room)).kept.length === 0, LONG);
      assert.equal((await reportsOf(host, a.room)).length, 1);
    } finally {
      stop();
    }
  });

  test("POST /v1/mm: signed with this host's key only, a minute at most, at most 16 KB, JSON only", async () => {
    const url = host.url.replace('ws:', 'http:') + MM_PATH;
    const send = async (value, { key = CF_KEY, at = Date.now(), raw = null } = {}) => {
      const body = raw ?? new TextEncoder().encode(JSON.stringify(value));
      const res = await fetch(url, { method: 'POST', headers: await signHeaders(key, 'POST', MM_PATH, body, at), body });
      return [res.status, await res.json()];
    };
    const sig = [401, { ok: false, err: 'sig' }];
    assert.deepEqual(await send(search(90), { key: 'another-key-0123456789abcdefghijkl' }), sig);
    assert.deepEqual(await send(search(90), { at: Date.now() - 61000 }), sig, 'too old');
    assert.equal((await fetch(url, { method: 'POST', body: '{}' })).status, 401);
    assert.equal((await fetch(url)).status, 405);
    const bad = [400, { ok: false, err: 'bad' }];
    assert.deepEqual(await send(null, { raw: new TextEncoder().encode('{"a":') }), bad);
    assert.deepEqual(await send(null, { raw: new Uint8Array([0xff, 0xfe]) }), bad, 'not UTF-8');
    assert.deepEqual(await send({ account: 'nope' }), bad);
    assert.deepEqual(await send({ pad: 'x'.repeat(MAX_ASK) }), [413, { ok: false, err: 'big' }]);
    const raw = (head, ...parts) => new Promise((ok, no) => {
      const s = connect(host.port, '127.0.0.1', () => {
        s.write(`POST ${MM_PATH} HTTP/1.1\r\nHost: x\r\n${head}\r\n\r\n`);
        for (const p of parts) s.write(p);
      });
      let got = '';
      s.on('data', (d) => {
        got += d.toString('latin1');
        if (got.includes('\r\n')) ok(Number(got.slice(9, 12))), s.destroy();
      });
      s.on('error', no);
    });
    assert.equal(await raw('Transfer-Encoding: chunked', ...Array(20).fill(`400\r\n${'x'.repeat(1024)}\r\n`)), 413, 'a body with no length that goes on past the cap');
    assert.equal(await raw(`Content-Length: ${MAX_ASK + 1}`, '{}'), 413, 'a length past the cap: at once');
  });

  test('a save too old when the object comes back: VOID at once, reported; a late phone hears RESTARTED, then ROOM_CLOSED', async () => {
    const config = configOf('r-old');
    await host.make(config);
    const { stop } = await joined(host, config);
    stop();
    await host.age('r-old', PERSIST.RESUME_MS + 1000);
    const url = await addressOf(host, 'r-old');
    const late = () => until('it is sent away', async () => {
      const p = new Phone({ url, ticket: await ticketOf(config, 0), slot: 0, seed: 1 });
      if (!(await p.open().then(() => true, () => false))) return false;   // (the object is just going: once more, as the app does)
      p.hello();
      await until('its line is closed', () => p.code !== null, LONG);
      return p.kick;
    }, LONG);
    assert.equal(await late(), KICK.RESTARTED);
    const [r] = await until('the report', async () => (await reportsOf(host, 'r-old')).length > 0 && reportsOf(host, 'r-old'), LONG);
    assert.deepEqual([r.signed, r.report.id, r.report.row.reason], [true, 'r-old:r', 2]);
    await until('nothing is kept of it', async () => (await host.look('r-old')).kept.length === 0, LONG);
    await host.crash('r-old');
    assert.equal(await late(), KICK.ROOM_CLOSED, 'once its object is gone too');
  });

  test('a report wa-api does not take is kept and goes again, from a new version of the host too; the match is not made again meanwhile', async () => {
    const own = await startMatch();
    const room = paidId(7);
    const seat = async (i) => (await own.ask(search(i, { q: `again-${i}`, paid: { room, roster: [1, 2].map((n, team) => ({ account: acc(n), team })), rules: null } }))).body;
    try {
      own.answer = 503;
      const want = { ok: true, room, slot: 0, team: 0, mode: MODE.SOLO };
      assert.deepEqual(await seat(1), want);
      const config = { ...configOf(room), players: [{ slot: 0, team: 0, account: acc(1) }, { slot: 1, team: 1, account: acc(2) }] };
      const { phones: [pa, pb], stop } = await joined(own, config);
      await roundBegan(pa);
      pb.leave();
      await until('it was tried', () => pa.result && own.reports.length === 1, LONG);
      stop();
      await until('what waits is written', async () => (await own.look(room)).kept.join() === `out:${room}:r`, LONG);
      await own.restart();
      for (const i of [1, 2, 1]) assert.deepEqual(await seat(i), { ...want, slot: i - 1, team: i - 1 }, 'its seat, never a wait');
      assert.deepEqual([(await own.look(room)).has, (await own.count()).days], [false, { [dayOf(Date.now())]: { 2: 1 } }], 'no second match');
      await until('the matchmaker knows that it is over', async () => (await own.count()).now === 0, LONG);
      const late = new Phone({ url: await addressOf(own, room), ticket: await ticketOf(config, 0), slot: 0, seed: 1 });
      await late.open();
      await until('the phone hears that it is over', () => late.code !== null, LONG);
      assert.equal(late.kick, KICK.ROOM_CLOSED);
      own.answer = 200;
      await until('wa-api has it', async () => (await own.look(room)).outbox === 0, LONG);
      const all = await reportsOf(own, room);
      assert.ok(all.length >= 2 && all.every((r) => r.signed && r.report.id === `${room}:r`), `${all.length} sent`);
      assert.deepEqual([all.at(-1).report.row.winner, all.at(-1).report.row.players.map((p) => [p.account, p.left])], [0, [[acc(1), false], [acc(2), true]]]);
      await sleep(100);
      assert.deepEqual((await own.look(room)).kept, []);
    } finally {
      await own.stop();
    }
  });
});
