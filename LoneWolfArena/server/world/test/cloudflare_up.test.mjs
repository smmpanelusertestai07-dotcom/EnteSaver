// The whole way of ../cloudflare.mjs on this machine: up makes the bundles of the commit that is checked out
// (the pinned wrangler, nothing sent) and puts them into a stand-in for the account (cloudflare-provider.mjs);
// exactly what it sent there, the statements for the database too, is then started in workerd behind a
// stand-in for the edge (cloudflare-edge.mjs), and there the tool's own check plays its match.
import assert from 'node:assert/strict';
import { mkdtempSync, readFileSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test } from 'node:test';
import { idsIn, nameOf } from '../cf_build.mjs';
import { checkEdge } from '../cf_edge.mjs';
import { addressOf } from '../check.mjs';
import { SQL, run } from '../cloudflare.mjs';
import { gitOf } from '../machine.mjs';
import { SERVER } from '../world.mjs';
import { HOST, edge } from './cloudflare-edge.mjs';
import { runUploads } from './cloudflare-local.mjs';
import { ACCOUNT, NAME, cloudflare } from './cloudflare-provider.mjs';

test('up puts a world there on which the check plays its match, and status then says what it cost', { timeout: 900000 }, async (t) => {
  const p = await cloudflare({ live: idsIn(SERVER)[0] });
  const dir = mkdtempSync(join(tmpdir(), 'wolf-world-up-'));
  const file = join(dir, 'world.json');
  const stops = [p.stop, () => rmSync(dir, { recursive: true, force: true })];
  t.after(async () => {
    for (const stop of stops.reverse()) await stop();
  });
  let w = null;
  const outside = async (f, { say }) => {
    const { gate } = addressOf(readFileSync(f, 'utf8'));
    const e = await edge({ to: () => w.origin });
    stops.push(e.stop);
    const uploads = Object.fromEntries(Object.entries(p.world().parts).map(([name, s]) => [name, s.upload]));
    const [id] = [...p.bases].find(([, b]) => b.name === 'wolf-world');
    w = await runUploads(uploads, {
      front: nameOf('front'), database: id, gate, as: e.origin,
      // (every statement the tool sent, those that only read as well: D1 takes less than SQLite does)
      fill: async (db) => {
        for (const c of p.calls.filter((x) => x.path.endsWith('/query'))) await db.batch([db.prepare(c.body.sql)]);
      },
    });
    stops.push(w.stop);
    // (a match in real time on a machine that is busy with other things: only its pace may be tried again)
    for (let n = 1; ; n++) {
      const r = await checkEdge(addressOf(`${e.origin}/${gate}`), { say, seconds: 12, httpPort: e.httpPort });
      if (r.ok || n === 3 || r.failed.join() !== 'inputs sent, snapshots received') return r.ok;
    }
  };
  const tool = async (...argv) => {
    const lines = [];
    const code = await run([...argv, '--file', file], {
      api: p.api, env: { CLOUDFLARE_API_TOKEN: p.bearer }, say: (l) => lines.push(l), sleep: p.clock.sleep, now: p.clock.now, outside,
      // (this commit need not be pushed for the test)
      git: (args) => (args[0] === 'branch' ? '  origin/main\n' : gitOf(args)),
    });
    const text = lines.join('\n');
    const { gate } = JSON.parse(readFileSync(file, 'utf8'));
    for (const s of [gate, HOST, NAME, ACCOUNT, p.live, p.bearer, '127.0.0.1']) assert.ok(!text.includes(s), text);
    assert.deepEqual(p.touched, [], 'the live game');
    return { code, text };
  };

  const r = await tool('up', 'HEAD', '--go');
  t.diagnostic(r.text.split('\n').filter((l) => /^(?: {3}| {6})|KB/.test(l)).join('\n'));
  assert.equal(r.code, 0, `${r.text}\n${w?.said.join('\n')}`);
  assert.match(r.text, /OK {10}the bundles: api \d+ KB, match \d+ KB, relay \d+ KB, front \d+ KB/);
  for (const name of [
    'every wrong way in: the same empty 404', 'HTTP/2 the same way', 'money is off, and so is the test mode', 'buying, withdrawing, a gift and a paid room are refused', 'the relay: a line from one reaches the other',
    'the seats are on this world\'s own address', 'one leaves, the other wins', 'a socket that sends no User-Agent gets in, as the app\'s',
  ]) assert.ok(r.text.includes(`PASS  ${name}`), `${name}\n${r.text}`);
  assert.match(r.text, /\nTHE WORLD IS UP/);
  assert.deepEqual([...new Set(w.outside)], ['GET https://www.cloudflare.com/cdn-cgi/trace'], 'the matchmaker looks where it stands; no Worker called anything else outside');

  // the day as this world itself wrote it down is what status reads
  await w.day('room', 'nobody', 99);
  const days = (await (await w.db()).prepare(SQL.days).all()).results;
  assert.equal(days.length, 1);
  p.world().base.prepare('INSERT INTO world_days (day, v) VALUES (?, ?)').run(days[0].day, days[0].v);
  const s = await tool('status');
  assert.equal(s.code, 0, s.text);
  assert.match(s.text, /the day 20\d\d-\d\d-\d\d, as it was at \d\d:\d\d UTC: open; [1-3] matches begun/);
  const [counts] = (await (await w.db()).prepare(SQL.counts).all()).results;
  assert.ok(counts.accounts >= 2, JSON.stringify(counts));
});
