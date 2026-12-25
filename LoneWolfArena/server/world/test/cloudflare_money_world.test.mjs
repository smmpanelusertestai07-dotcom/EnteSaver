// The test world with money for a test, really running on this machine (cloudflare-local.mjs): the four Workers as
// they are bundled and uploaded after `--money test`, in workerd, on a database made by the tool's own statements.
// The tool's check plays it, and then two players play a whole cup with an entry to "paid" and one of them asks for
// a withdrawal. The match's report is made up and signed with this world's own key. Nothing here leaves the machine.
import assert from 'node:assert/strict';
import { mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { after, before, test } from 'node:test';
import { PROTO } from '../../match/src/core/codec.js';
import { NUMBERS_V } from '../../match/src/core/gen/weapons.js';
import { signedJson } from '../../match/src/host/sign.js';
import { MIGRATIONS_TABLE, MONEY_OFF, MONEY_TEST, OWN_TABLES, PARTS, OWN_DOORS, bundle, migrationsOf, nameOf, newKeys, settingsOf, wrongIn } from '../cf_build.mjs';
import { ROBOT } from '../cf_operator.js';
import { Account, addressOf, check } from '../check.mjs';
import { SERVER } from '../world.mjs';
import { runUploads } from './cloudflare-local.mjs';

const GATE = 'abcdefghijklmnopqrstuvwxyz012345';
const ID = '00000000-0000-4000-8000-000000000001';
const MIN = 60000;
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const until = async (what, fn, ms = 150000) => {
  for (const end = Date.now() + ms; Date.now() < end; await sleep(500)) {
    const v = await fn();
    if (v) return v;
  }
  throw new Error(`never: ${what}`);
};

const dir = mkdtempSync(join(tmpdir(), 'wolf-world-'));
const keys = newKeys();
let bundles = null;
before(async () => {
  bundles = await bundle(SERVER, dir);
});
after(() => rmSync(dir, { recursive: true, force: true }));

test('the bundle of wa-api has of the panel only what the robot uses', () => {
  assert.deepEqual(wrongIn('api', bundles.api), []);
  assert.deepEqual(bundles.api.inputs.filter((f) => f.startsWith('admin/')).map((f) => f.slice(10, -3)), ['books', 'collusion', 'cups', 'db', 'http', 'mint', 'runtime', 'withdrawals']);
  for (const f of ['admin/src/index.js', 'admin/src/cups.js.js', 'admin/src/more/cups.js']) assert.match(wrongIn('api', { ...bundles.api, inputs: [...bundles.api.inputs, f] }).join(), /do not belong/, f);
  for (const p of ['match', 'relay', 'front']) assert.ok(!bundles[p].inputs.some((f) => f.startsWith('admin/')), p);
});

test('the check plays a world with money for a test; then a whole paid cup, and a withdrawal that comes back', { timeout: 900000 }, async (t) => {
  const o = { server: SERVER, database: ID, origin: 'https://wolf-world-front.example.workers.dev', gate: GATE, keys, share: 40, messages: 1, note: 'a test', money: 'test' };
  const uploads = Object.fromEntries(PARTS.map((p) => [nameOf(p), { metadata: settingsOf(p, o), modules: { [bundles[p].file]: bundles[p].text } }]));
  const w = await runUploads(uploads, {
    front: nameOf('front'), database: ID, gate: GATE,
    fill: async (db) => {
      for (const sql of [...OWN_TABLES, MIGRATIONS_TABLE]) await db.prepare(sql).run();
      for (const [, sql] of migrationsOf(SERVER)) await db.batch([db.prepare(sql)]);
      for (const sql of [MONEY_OFF, OWN_DOORS, MONEY_TEST]) await db.prepare(sql).run();
    },
  });
  t.after(() => w.stop());
  const db = await w.db();
  const row = (sql, ...a) => db.prepare(sql).bind(...a).first();

  // ---- the check: all of it is on, and played
  let r, said;
  for (let i = 0; i < 3; i++) {
    said = [];
    r = await check(addressOf(w.url), { say: (l) => said.push(l), seconds: 5, money: true });
    if (r.ok || r.failed.join() !== 'inputs sent, snapshots received') break;
  }
  assert.ok(r.ok, `${said.join('\n')}\n${w.said.join('\n')}`);
  t.diagnostic(said.filter((l) => /coins|money|cup|room by|key/.test(l)).join('\n'));
  for (const name of ['money is ON for a test', 'both have test coins', 'buying, withdrawing and gifts are open', 'a paid room by its code', 'the next cups are on the list', 'a cup with an entry: signed up, left', 'a free cup: signed up and left']) {
    assert.ok(said.some((l) => l.startsWith(`PASS  ${name}`)), name);
  }
  // (a look alone says it too, and one that is told nothing of money says that it is not off)
  said = [];
  assert.equal((await check(addressOf(w.url), { say: (l) => said.push(l), look: true, money: true })).ok, true, said.join('\n'));
  assert.deepEqual((await check(addressOf(w.url), { say: () => {}, look: true })).failed, ['money is off, and so is the test mode']);

  // ---- a whole cup with an entry
  const two = ['ONE', 'TWO'].map((name) => new Account(w.url, name));
  const good = (x) => (assert.equal(x.status, 200, JSON.stringify(x)), x);
  for (const p of two) good(await p.hello());
  const me = async (p) => good(await p.call('GET', '/v1/me'));
  const had = [(await me(two[0])).coins, (await me(two[1])).coins];
  const cup = good(await two[0].call('GET', '/v1/cups')).list.find((c) => c.entry === ROBOT.entry && c.phase !== 'off');
  for (const p of two) assert.equal(good(await p.call('POST', `/v1/cup/${cup.cid}/join`)).me.st, 'in');
  for (const [i, p] of two.entries()) assert.equal((await me(p)).coins, had[i] - 10);
  // (its start is brought near: nobody waits ten minutes here. Both are checked in as those who sign up late are)
  await db.prepare('UPDATE cups SET start = ?2 WHERE cid = ?1').bind(cup.cid, Date.now() + 7 * MIN).run();
  for (const p of two) good(await p.call('POST', `/v1/cup/${cup.cid}/check`));
  await db.prepare('UPDATE cups SET start = ?2 WHERE cid = ?1').bind(cup.cid, Date.now() - 1000).run();
  const page = good(await two[0].call('GET', `/v1/cup/${cup.cid}`));
  const { gid } = page.next;
  const door = (p) => p.call('POST', '/v1/match/ticket', { proto: PROTO, numbers: NUMBERS_V, q: `q-${p.name}-1`, tid: gid });
  const seat = await until('both have a seat', async () => {
    await door(two[0]);
    const s = await door(two[1]);
    return s.room ? s : null;
  }, 30000);
  assert.ok(seat.url.includes('/v1/match/'));
  const g = await row('SELECT * FROM cup_games WHERE gid = ?1', gid);
  assert.equal(g.room, seat.room);
  const measures = { enc: 0, r: [0, 0], s: [0, 0], h: [0, 0], a: [0, 0] };
  const report = {
    id: 'a-made-up-report-1', host: 'cf', kind: 'result', row: {
      room: g.room, mode: 1, winner: 0, reason: 0, endTick: 9000, lateTicks: 0,
      players: [g.a, g.b].map((account, slot) => ({ slot, team: slot, kills: slot ? 2 : 5, deaths: slot ? 5 : 2, damage: 900, headshots: 0, flags: 0, account, joined: true, left: false, counts: {}, measures })),
    },
  };
  const s = await signedJson(keys.MATCH_SERVER_KEY_CF, 'POST', '/v1/match/report', report, Date.now());
  const api = await w.mf.getWorker(nameOf('api'));
  const res = await api.fetch('http://api/v1/match/report', { method: 'POST', headers: s.headers, body: s.body });
  assert.equal(res.status, 200, await res.text());
  assert.deepEqual(await row('SELECT state, players FROM cups WHERE cid = ?1', cup.cid), { state: 'paid', players: 2 }, 'paid with the report: nobody waits for a yes');
  const [winner, loser] = two[0].id === g.a ? [0, 1] : [1, 0];
  const won = await me(two[winner]);
  assert.deepEqual([won.coins, won.win_coins, (await me(two[loser])).coins], [had[winner] + 8, 18, had[loser] - 10]);

  // ---- and out again: it is answered by itself, by the world's own clock, and nothing is paid
  good(await two[winner].call('POST', '/v1/withdraw', { upi: 'some.body@okbank', amount: 10, op: 'a-press-of-his-own-1' }));
  assert.equal((await me(two[winner])).win_coins, 8);
  await db.prepare('UPDATE withdrawals SET created = created - 60000').run();
  await until('it is answered', async () => (await row('SELECT state FROM withdrawals')).state === 'rejected');
  assert.deepEqual(await row('SELECT note, by FROM withdrawals'), { note: ROBOT.note, by: 'world' });
  assert.equal((await me(two[winner])).win_coins, 18);

  assert.deepEqual([...new Set(w.outside)], ['GET https://www.cloudflare.com/cdn-cgi/trace'], 'the matchmaker looks where it stands; no Worker called anything else outside');
  assert.deepEqual(w.said.filter((l) => /^(error|warn)/.test(l)), []);
});
