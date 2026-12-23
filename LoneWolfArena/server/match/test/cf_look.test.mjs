// THE LOOK at a deployed host from outside (../../world/look_match_cf.mjs; ../../DEPLOY_MATCH_CF.txt), here at the host on
// this machine: what it says of one that plays, of one that does not and why, and of an address behind which something
// else is; that it changes nothing, and that the key it is given is never shown.
import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { createServer } from 'node:http';
import { after, before, test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { addressOf, look } from '../../world/look_match_cf.mjs';
import { CF_KEY, search, startMatch, until } from './cf_local.mjs';

const TOOL = fileURLToPath(new URL('../../world/look_match_cf.mjs', import.meta.url));
let host;
let at;
before(async () => {
  host = await startMatch({ city: 'SIN' });
  at = `http://127.0.0.1:${host.port}`;
});
after(() => host?.stop());

/** What it says of an address: {bad: how much is not as it should be, text}. */
async function seen(address, more = {}) {
  const lines = [];
  const bad = await look(address, { say: (l) => lines.push(l), ...more });
  assert.equal(lines.filter((l) => l.startsWith('BAD')).length, bad);
  for (const l of lines) assert.match(l, /^(ok   |BAD  |     ( {2})?)\S/);
  assert.ok(!lines.join('\n').includes(CF_KEY), 'the key is never shown');
  return { bad, text: lines.join('\n') };
}

test('a host that plays: with its key and without; nothing is changed by it', async () => {
  const before = await host.count();
  const { bad, text } = await seen(at, { key: CF_KEY });
  assert.equal(bad, 0, text);
  for (const word of [/plays/, /stands? in SIN/, /\b0 rooms? go(es)? on \(at most 50\)/, /at most 1000/, /line opens/, /\d ms there and back/]) assert.match(text, word);
  const anybody = await seen(at);
  assert.equal(anybody.bad, 0, anybody.text);
  assert.match(anybody.text, /plays/);
  assert.match(anybody.text, /MATCH_SERVER_KEY_CF/);              // (what more it could say, and with what)
  assert.doesNotMatch(anybody.text, /SIN|at most/);
  assert.deepEqual(await host.count(), before);
});

test('what goes on: the rooms of now and of each day, by their size, and who waits', async () => {
  for (const i of [0, 1, 2]) await host.ask(search(i));
  const { bad, text } = await seen(at, { key: CF_KEY });
  assert.equal(bad, 0, text);
  assert.match(text, /\b1 room goes on/);
  assert.match(text, /\b1 player waits/);
  assert.match(text, /\d{4}-\d\d-\d\d +1 room +\(1 v 1: 1\)/);
});

test('no new room: it says which of the owner\'s two numbers is reached', async () => {
  await host.set({ match_cf_rooms: 0 });
  // (the two numbers are read again only after a while: a new object reads them at once)
  await host.restart();
  const { bad, text } = await seen(at, { key: CF_KEY });
  assert.equal(bad, 1, text);
  assert.match(text, /BAD .*match_cf_rooms/);
  assert.equal((await seen(at)).bad, 0, 'without the key nobody sees it');
  await host.set({ match_cf_rooms: 50 });
  await host.restart();
});

test('a host that does not play, and what it lacks', async () => {
  await host.set({ room_pass: false });
  const { bad, text } = await seen(at, { key: CF_KEY });
  assert.ok(bad >= 1, text);
  assert.match(text, /BAD .*room_pass/);
  const anybody = await seen(at);
  assert.equal(anybody.bad, 1, anybody.text);
  assert.match(anybody.text, /BAD .*room_pass.*MATCH_TICKET_KEY|BAD .*MATCH_TICKET_KEY.*room_pass/);
  await host.set({ room_pass: true });
  const other = await seen(at, { key: 'another-key-0123456789abcdef0123456789' });
  assert.match(other.text, /BAD .*not this host's/);
});

test('something else at that address, or nothing', async () => {
  // (a host that is open: it takes an address without its pass and an ask that nobody signed)
  const open = createServer((req, res) => res.writeHead(200, { 'content-type': 'application/json' }).end('{"ok":true}'));
  await new Promise((ok) => open.listen(0, '127.0.0.1', ok));
  const port = open.address().port;
  const { bad, text } = await seen(`http://127.0.0.1:${port}`);
  assert.equal(bad, 3, text);
  assert.doesNotMatch(text, /plays/);
  open.closeAllConnections();
  await new Promise((ok) => open.close(ok));
  const none = await seen(`http://127.0.0.1:${port}`, { key: CF_KEY });
  assert.equal(none.bad, 1, none.text);
  assert.match(none.text, /BAD .*no answer/);
});

test('an address: https and a name, nothing more', () => {
  assert.equal(addressOf('https://match.example.com/').base, 'https://match.example.com');
  assert.equal(addressOf('https://wa-match.example.workers.dev').base, 'https://wa-match.example.workers.dev');
  for (const no of ['', 'match.example.com', 'http://match.example.com', 'https://match.example.com/v1/mm', 'https://a@match.example.com', 'https://match.example.com?x', 'wss://match.example.com', 'https://localhost']) {
    assert.equal(addressOf(no), null, no);
  }
});

test('the tool itself: its exit says whether all is well, and it shows no key', async () => {
  const run = (args, env) => new Promise((ok) => {
    const child = spawn(process.execPath, [TOOL, ...args], { env: { PATH: process.env.PATH, ...env } });
    let text = '';
    for (const s of [child.stdout, child.stderr]) s.on('data', (d) => { text += d; });
    child.on('close', (code) => ok({ code, text }));
  });
  const good = await run([at], { MATCH_SERVER_KEY_CF: CF_KEY });
  assert.equal(good.code, 0, good.text);
  assert.match(good.text, /plays/);
  assert.ok(!good.text.includes(CF_KEY));
  assert.equal((await run([], {})).code, 2);
  const wrong = await run(['http://match.example.com'], { MATCH_SERVER_KEY_CF: CF_KEY });
  assert.equal(wrong.code, 2);
  assert.match(wrong.text, /https:\/\//);
  await host.set({ room_pass: false });
  await until('the setting', async () => (await host.count()).off !== '');
  assert.equal((await run([at], {})).code, 1);
  await host.set({ room_pass: true });
});
