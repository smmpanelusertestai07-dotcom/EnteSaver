// The tool for a machine at Linode (../linode.mjs) against a stand-in for its API (linode-provider.mjs): no
// network, no waiting, no account. A token of Linode reaches the whole account, so the list of what the tool
// may do comes first here too.
import assert from 'node:assert/strict';
import { mkdtempSync, readFileSync, rmSync, statSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { RULES, TYPES, callsOf, run, wrongOf } from '../linode.mjs';
import { clientOf, misfit } from '../machine.mjs';
import { filesOf } from './folder.mjs';
import { linode } from './linode-provider.mjs';

const COMPOSE = readFileSync(fileURLToPath(new URL('../compose.yaml', import.meta.url)), 'utf8');
const COMMIT = 'c0ffee'.padEnd(40, '0');
const NEXT = 'beef'.padEnd(40, '0');
const git = (args) => {
  if (args[0] === 'rev-parse') return { 'main^{commit}': COMMIT, 'next^{commit}': NEXT }[args.at(-1)] ?? '';
  if (args[0] === 'branch') return '  origin/main\n';
  if (args[0] === 'show') return COMPOSE;
  if (args[0] === 'remote') return 'https://someone:his-own-key@github.com/an-owner/a-game.git\n';
  throw new Error(`git ${args}`);
};

async function desk(t, options = {}, { outside = () => true, env, repository = git } = {}) {
  const p = await linode(options);
  const dir = mkdtempSync(join(tmpdir(), 'wa-world-linode-'));
  t.after(() => {
    p.stop();
    rmSync(dir, { recursive: true, force: true });
  });
  const file = join(dir, 'kept', 'world.json');
  const asked = [];
  const tool = async (...argv) => {
    const lines = [];
    const code = await run([...argv, '--file', file], {
      api: p.api, env: env ?? { LINODE_TOKEN: p.bearer }, say: (l) => lines.push(l), sleep: p.clock.sleep, now: p.clock.now, git: repository, there: p.there,
      outside: async (f, o) => {
        asked.push({ url: readFileSync(f, 'utf8').trim(), look: o.look === true });
        return outside();
      },
    });
    const text = lines.join('\n');
    let kept = null;
    try {
      kept = JSON.parse(readFileSync(file, 'utf8'));
    } catch {
      // (nothing is kept yet)
    }
    for (const s of [p.bearer, kept?.gate, 'his-own-key'].filter((x) => typeof x === 'string')) assert.ok(!text.includes(s), text);
    if (!argv.includes('--show')) assert.doesNotMatch(text, /192\.0\.2\.|192-0-2-|4[01]\d{3}/, text);
    return { code, text, kept };
  };
  return { ...p, tool, asked, file };
}
const up = async (t, options, more) => {
  const d = await desk(t, options, more);
  const r = await d.tool('up', 'main', '--go');
  assert.equal(r.code, 0, r.text);
  d.calls.length = 0;
  return d;
};
const textOf = (d) => filesOf(Buffer.from(d.machines[0].at.text, 'base64').toString());

test('the list: one machine and one firewall, and nothing else of the account', async () => {
  const send = clientOf({ api: 'http://127.0.0.1:9', calls: callsOf({ id: 7, wall: 8 }), headers: async () => assert.fail('it left'), sleep: async () => {} });
  const refused = (method, path, body) => assert.rejects(send(method, path, body), /refused here, nothing was sent/, `${method} ${path}`);
  for (const [method, path] of [
    ['GET', '/account'], ['GET', '/account/payment-methods'], ['POST', '/account/payments'], ['PUT', '/account/settings'], ['POST', '/account/users'], ['POST', '/account/cancel'], ['GET', '/profile'], ['POST', '/profile/tokens'], ['GET', '/profile/tokens'],
    ['POST', '/volumes'], ['POST', '/nodebalancers'], ['POST', '/lke/clusters'], ['POST', '/databases/mysql/instances'], ['POST', '/object-storage/buckets'], ['POST', '/images'], ['POST', '/domains'], ['POST', '/networking/ips'],
    ['DELETE', '/linode/instances/9'], ['PUT', '/linode/instances/9'], ['GET', '/linode/instances/9'], ['POST', '/linode/instances/9/rebuild'], ['DELETE', '/networking/firewalls/9'], ['PUT', '/networking/firewalls/9/rules'],
    ['POST', '/linode/instances/7/resize'], ['POST', '/linode/instances/7/clone'], ['POST', '/linode/instances/7/password'], ['POST', '/linode/instances/7/disks'], ['POST', '/linode/instances/7/ips'], ['POST', '/linode/instances/7/backups/enable'], ['POST', '/linode/instances/7/shutdown'],
    ['GET', '/linode/instances/7/'], ['GET', '/linode/instances/77'], ['GET', '/linode/instances/7\n'], ['GET', '/linode/instances'], ['GET', '//world.example/linode/instances/7'], ['get', '/linode/instances/7'],
  ]) await refused(method, path);
  const good = {
    label: 'world-machine', region: 'in-bom-2', type: 'g7-dedicated-4-2', tags: ['world-linode', `commit-${COMMIT}`], backups_enabled: false, image: 'linode/ubuntu24.04', booted: true,
    authorized_keys: ['ssh-rsa AAAA'], metadata: { user_data: 'A'.repeat(200) }, interface_generation: 'legacy_config', firewall_id: 8,
  };
  const fits = clientOf({ api: 'http://127.0.0.1:9', calls: callsOf({ wall: 8 }), headers: async () => {
    throw new Error('it leaves');
  }, sleep: async () => {} });
  await assert.rejects(fits('POST', '/linode/instances', good), /no answer \(Error\)/, 'the good one is let through');
  for (const [what, more] of Object.entries({
    'another size': { type: 'g6-dedicated-56' }, 'another place': { region: 'us-ord' }, 'no firewall': { firewall_id: -1 }, 'another firewall': { firewall_id: 9 }, 'a password': { root_pass: 'x' }, 'somebody\'s key': { authorized_users: ['a'] },
    'a copy that costs': { backups_enabled: true }, 'another system': { image: 'linode/debian13' }, 'a script of somebody': { stackscript_id: 1 }, 'a text too long': { metadata: { user_data: 'A'.repeat(21852) } }, 'no tag': { tags: [] },
  })) {
    await refused('POST', '/linode/instances', { ...good, ...more });
    assert.ok(what);
  }
  await refused('PUT', '/networking/firewalls/8/rules', { ...RULES, inbound: [{ ...RULES.inbound[0], ports: '22,80,443' }] });
  await refused('PUT', '/networking/firewalls/8/rules', { ...RULES, inbound_policy: 'ACCEPT' });
  await refused('PUT', '/linode/instances/7', { tags: ['world-linode', 'commit-main'] });
  await refused('PUT', '/linode/instances/7', { tags: ['world-linode', `commit-${COMMIT}`], label: 'x' });
  const disk = { image: 'linode/ubuntu24.04', booted: true, authorized_keys: ['ssh-rsa AAAA'], metadata: { user_data: 'A'.repeat(200) }, root_pass: 'x'.repeat(43) };
  const own = clientOf({ api: 'http://127.0.0.1:9', calls: callsOf({ id: 7 }), headers: async () => {
    throw new Error('it leaves');
  }, sleep: async () => {} });
  await assert.rejects(own('POST', '/linode/instances/7/rebuild', disk), /no answer \(Error\)/, 'the good one is let through');
  for (const more of [{ root_pass: undefined }, { root_pass: 'hello' }, { type: 'g6-dedicated-56' }, { authorized_users: ['a'] }, { image: 'linode/debian13' }]) await refused('POST', '/linode/instances/7/rebuild', { ...disk, ...more });
  // before its own things are known, nothing can be deleted or changed at all
  assert.deepEqual(callsOf().filter((c) => c[0] !== 'GET').map((c) => c[0]), ['POST']);
});

test('the list, letter by letter: what each thing has to be, and how far a path, a text or a key may go', () => {
  assert.deepEqual(TYPES, ['g7-dedicated-4-2', 'g6-standard-2'], 'two sizes, and none that is dearer');
  const calls = callsOf({ id: 7, wall: 8 });
  const [text, key, word] = ['A'.repeat(200), 'ssh-rsa AAAA', 'x'.repeat(43)];
  const rules = { inbound_policy: 'DROP', outbound_policy: 'ACCEPT', outbound: [], inbound: [{ label: 'web', action: 'ACCEPT', protocol: 'TCP', ports: '80,443', addresses: { ipv4: ['0.0.0.0/0'], ipv6: ['::/0'] } }] };
  const disk = { image: 'linode/ubuntu24.04', booted: true, authorized_keys: [key], metadata: { user_data: text } };
  const machine = { label: 'world-machine', region: 'in-bom-2', type: 'g6-standard-2', tags: ['world-linode', `commit-${COMMIT}`], backups_enabled: false, ...disk };
  // every call with a body that is written out here (none: it has none): so no word of the list has changed, gone or come to it
  const wants = [
    ['GET', '/linode/instances?page_size=100'], ['GET', '/networking/firewalls?page_size=100'], ['GET', '/linode/types/g7-dedicated-4-2'], ['GET', '/regions/in-bom-2/availability'], ['GET', '/account/events?page_size=25'],
    ['POST', '/networking/firewalls', { label: 'world-firewall', tags: ['world-linode'], rules }],
    ['PUT', '/networking/firewalls/8/rules', rules], ['DELETE', '/networking/firewalls/8'],
    ['POST', '/linode/instances', { ...machine, interface_generation: 'linode', interfaces: [{ firewall_id: 8, default_route: { ipv4: true }, public: {} }] }],
    ['POST', '/linode/instances', { ...machine, interface_generation: 'legacy_config', firewall_id: 8 }],
    ['GET', '/linode/instances/7'], ['GET', '/linode/instances/7/stats'], ['PUT', '/linode/instances/7', { tags: ['world-linode', `commit-${COMMIT}`] }],
    ['POST', '/linode/instances/7/rebuild', { ...disk, root_pass: word }], ['DELETE', '/linode/instances/7'],
  ];
  assert.equal(calls.length, wants.length);
  wants.forEach(([method, path, body], i) => {
    const [m, pattern, shape] = calls[i];
    assert.ok(m === method && pattern.test(path), `${method} ${path}`);
    if (body === undefined) assert.equal(shape, undefined, `${method} ${path}`);
    else {
      assert.equal(misfit(body, shape), '', `${method} ${path}`);
      assert.equal(misfit({ ...body, more: 1 }, shape), 'body.more', `${method} ${path}`);
    }
    for (const wrong of [`x${path}`, `//world.example${path}`, `${path}/x`, `${path}x`, `${path}&x=1`, `${path}\n`]) assert.ok(!pattern.test(wrong), wrong);
  });
  // what may differ, and how far: the commit in the tag, the start-up text, the key and the password of nobody
  const [, , rebuild] = calls.find((c) => c[0] === 'POST' && c[1].test('/linode/instances/7/rebuild'));
  const [, , tag] = calls.find((c) => c[0] === 'PUT' && c[1].test('/linode/instances/7'));
  for (const [what, shape, bad] of [
    ['a tag', tag.tags[1], ['', 'commit-', `commit-${COMMIT.slice(1)}`, `commit-${COMMIT}0`, `x commit-${COMMIT}`, `commit-${COMMIT}\n`, 'commit-main', `COMMIT-${COMMIT}`]],
    ['a start-up text', rebuild.metadata.user_data, ['', 'A'.repeat(99), 'A'.repeat(21851), `#${text}`, `${text}#`, `${text}\n`]],
    ['a key', rebuild.authorized_keys[0], ['', 'ssh-rsa ', 'ssh-ed25519 AAAA', 'command="id" ssh-rsa AAAA', 'ssh-rsa AAAA me@home', 'ssh-rsa AAAA\nssh-rsa AAAA']],
    ['a password', rebuild.root_pass, ['', 'x'.repeat(42), 'x'.repeat(44), `${'x'.repeat(42)}!`, `${word}\n`]],
  ]) for (const x of bad) assert.notEqual(misfit(x, shape), '', `${what}, wrong: ${JSON.stringify(x).slice(0, 60)}`);
});

test('plan: the price of today, and nothing sent', async (t) => {
  const d = await desk(t);
  const r = await d.tool('plan', 'main', '--go');
  assert.equal(r.code, 0, r.text);
  assert.match(r.text, /WOULD SEND {2}POST \/networking\/firewalls\n[^]*PRICE {7}0\.0645 dollars an hour, at most 43 a month, and the same while it is switched off[^]*WOULD SEND {2}POST \/linode\/instances\n[^]*nothing was sent/);
  assert.match((await d.tool('up', 'main', '--cheap')).text, /0\.036 dollars an hour, at most 24 a month/);
  assert.deepEqual(d.changes(), []);
  assert.equal(r.kept, null);
});

test('up: the firewall first and on the machine from its first moment, the gate kept before it is sent', async (t) => {
  const d = await desk(t);
  const r = await d.tool('up', 'main', '--go');
  assert.equal(r.code, 0, r.text);
  assert.deepEqual(d.changes(), ['POST /networking/firewalls', 'POST /linode/instances']);
  assert.deepEqual(d.walls[0].rules.inbound.map((x) => [x.action, x.protocol, x.ports]), [['ACCEPT', 'TCP', '80,443']]);
  assert.equal(d.walls[0].rules.inbound_policy, 'DROP');
  const body = d.calls.find((c) => c.method === 'POST' && c.path === '/linode/instances').body;
  assert.equal(body.interfaces[0].firewall_id, d.walls[0].id);
  assert.deepEqual(body.tags, ['world-linode', `commit-${COMMIT}`]);
  assert.equal(body.root_pass, undefined);
  assert.match(body.authorized_keys[0], /^ssh-rsa /);
  const env = textOf(d)['/opt/world/world.env'].content;
  assert.equal(env, `GATE=${r.kept.gate}\nCOMMIT=${COMMIT}\nREPO=https://github.com/an-owner/a-game.git\n`);
  assert.deepEqual([r.kept.provider, r.kept.host, r.kept.commit], ['linode', '192-0-2-77.ip.linodeusercontent.com', COMMIT]);
  assert.equal((statSync(d.file).mode & 0o777).toString(8), '600');
  assert.deepEqual(d.asked, [{ url: `https://${r.kept.host}/${r.kept.gate}`, look: false }]);
  assert.match(r.text, /THE WORLD IS UP/);
  // and once more: nothing is made twice
  d.calls.length = 0;
  const again = await d.tool('up', 'main', '--go');
  assert.equal(again.code, 0, again.text);
  assert.deepEqual(d.changes(), []);
  assert.equal(d.calls[0].authorization, `Bearer ${d.bearer}`);
});

test('an account that takes only the older kind of network card', async (t) => {
  const d = await desk(t, { faults: { cards: 'legacy_config' } });
  const r = await d.tool('up', 'main', '--go');
  assert.equal(r.code, 0, r.text);
  assert.match(r.text, /NOTE .*another kind of network card/);
  assert.equal(d.machines[0].interface_generation, 'legacy_config');
  assert.match((await d.tool('firewall')).text, /^OK/m);
});

test('update: told by its tag, seen to go away and come back; one that does not hear is said, and --fresh is sure', async (t) => {
  const d = await up(t);
  const gate = JSON.parse(readFileSync(d.file, 'utf8')).gate;
  const plan = await d.tool('update', 'next');
  assert.match(plan.text, /WOULD SEND {2}PUT \/linode\/instances\n {12}its tag: commit beef00000000 in the place of c0ffee000000/);
  assert.deepEqual(d.changes(), []);
  const r = await d.tool('update', 'next', '--go');
  assert.equal(r.code, 0, r.text);
  assert.deepEqual(d.changes(), ['PUT /linode/instances/N']);
  assert.deepEqual(d.machines[0].tags, ['world-linode', `commit-${NEXT}`]);
  assert.match(r.text, /it went away: it is taking the new commit[^]*THE WORLD IS UP/);
  assert.deepEqual([r.kept.gate, r.kept.commit], [gate, NEXT]);

  d.faults.deaf = true;
  const deaf = await d.tool('update', 'main', '--go');
  assert.equal(deaf.code, 1);
  assert.match(deaf.text, /answered all the time.*--fresh --go/);
  d.calls.length = 0;
  const fresh = await d.tool('update', 'main', '--fresh', '--mail', 'someone@example.test', '--go');
  assert.equal(fresh.code, 0, fresh.text);
  assert.deepEqual(d.changes(), ['PUT /linode/instances/N', 'POST /linode/instances/N/rebuild']);
  assert.match(textOf(d)['/opt/world/world.env'].content, new RegExp(`^GATE=${gate}\nCOMMIT=${COMMIT}\n[^]*^CERTS=email someone@example.test$`, 'm'));
  assert.ok(!fresh.text.includes('someone@'));
  // the new disk wants a password too: one of chance, another one each time, said and kept nowhere
  await d.tool('update', 'main', '--fresh', '--go');
  const words = d.calls.filter((c) => /rebuild$/.test(c.path)).map((c) => c.body.root_pass);
  assert.equal(new Set(words).size, 2);
  for (const w of words) assert.ok(/^[A-Za-z0-9_-]{43}$/.test(w) && !fresh.text.includes(w) && !JSON.stringify(fresh.kept).includes(w));
});

test('--fill and --gun go into the text of a new machine or a new disk, and nowhere else', async (t) => {
  const d = await desk(t);
  const env = () => textOf(d)['/opt/world/world.env'].content;
  const r = await d.tool('up', 'main', '--fill', '--gun', 'deal', '--go');
  assert.equal(r.code, 0, r.text);
  assert.match(env(), /^COMPOSE_PROFILES=fill\nDUEL_GUN=deal$/m);
  assert.match(r.text, /^COMPANY {5}six scripted players[^\n]*\nTHE GUN {5}/m);
  // a machine that is there reads nothing but a commit from its tags: that is said, and nothing sent
  d.calls.length = 0;
  for (const argv of [['up', 'main', '--fill'], ['update', 'main', '--gun', 'pick'], ['update', 'next', '--fill']]) {
    const no = await d.tool(...argv, '--go');
    assert.equal(no.code, 2, no.text);
    assert.match(no.text, /works for a new disk only: with --fresh/);
  }
  assert.ok(d.calls.every((c) => c.method === 'GET'));
  assert.equal((await d.tool('update', 'next', '--fresh', '--gun', 'deal', '--go')).code, 0);
  assert.match(env(), /^DUEL_GUN=deal$/m);
  assert.doesNotMatch(env(), /COMPOSE_PROFILES/);
  assert.equal((await d.tool('update', 'main', '--fresh', '--go')).code, 0);
  assert.doesNotMatch(env(), /COMPOSE_PROFILES|DUEL_GUN/);
  for (const argv of [['up', 'main', '--gun', 'strong'], ['health', '--fill'], ['load', 'main', '--fill'], ['load', 'main', '--gun', 'deal']]) assert.equal((await d.tool(...argv)).code, 2, argv.join(' '));
});

test('a commit whose world never answers: the way back is said', async (t) => {
  const d = await up(t);
  assert.equal(JSON.parse(readFileSync(d.file, 'utf8')).good, COMMIT);
  d.faults.dark = true;
  const r = await d.tool('update', 'next', '--go');
  assert.equal(r.code, 1);
  assert.match(r.text, /STOPPED {5}the world's first answer[^\n]*update c0ffee000000 --go brings back what ran before\n?$/);
  assert.deepEqual([r.kept.commit, r.kept.good], [NEXT, COMMIT]);
  d.faults.dark = false;
  assert.equal((await d.tool('update', 'main', '--go')).code, 0);
  assert.ok(d.machines[0].tags.includes(`commit-${COMMIT}`));
});

test('a lost file: nobody has the gate, so a new one goes on a new disk, and only when asked for', async (t) => {
  const d = await up(t);
  const old = JSON.parse(readFileSync(d.file, 'utf8'));
  rmSync(d.file);
  for (const argv of [['up', 'main', '--go'], ['update', 'next', '--go'], ['health']]) {
    const r = await d.tool(...argv);
    assert.equal(r.code, 1);
    assert.match(r.text, /nobody else has it: up <commit> --fresh --go/);
  }
  assert.deepEqual(d.changes(), []);
  const r = await d.tool('up', 'main', '--fresh', '--go');
  assert.equal(r.code, 0, r.text);
  assert.notEqual(r.kept.gate, old.gate);
  assert.equal(r.kept.host, old.host);
  // a run that was cut off after the machine was made: the gate is there, its name is found again
  writeFileSync(d.file, JSON.stringify({ provider: 'linode', gate: r.kept.gate, commit: COMMIT }));
  assert.equal((await d.tool('up', 'main', '--go')).kept.url, r.kept.url);
  writeFileSync(d.file, JSON.stringify({ provider: 'azure', host: 'a.example.test', gate: 'g'.repeat(32) }));
  assert.match((await d.tool('up', 'main', '--go')).text, /at another provider/);
});

test('status, health, metrics, firewall; and logs, which there are none of', async (t) => {
  const d = await up(t);
  const s = await d.tool('status');
  assert.equal(s.code, 0, s.text);
  assert.match(s.text, /g7-dedicated-4-2, in-bom-2, running\n {3}told: commit c0ffee000000[^]*firewall is as it should be\n[^]*linode_create finished\n {3}it answers from here/);
  assert.equal((await d.tool('health')).code, 0);
  assert.equal(d.asked.at(-1).look, true);
  assert.match((await d.tool('metrics')).text, /processor: 4\.0 % on average, 6\.0 % at most.*\n {3}network: 2\.00 Mbit\/s in, 5\.00 out/);
  assert.match((await d.tool('logs')).text, /without SSH, and SSH stays shut/);
  d.walls[0].rules.inbound.push({ action: 'ACCEPT', protocol: 'TCP', ports: '22', addresses: { ipv4: ['0.0.0.0/0'] } });
  assert.match((await d.tool('status')).text, /firewall is NOT as it should be/);
  assert.equal((await d.tool('firewall')).code, 1);
  assert.deepEqual(d.changes(), []);
  assert.equal((await d.tool('firewall', '--go')).code, 0);
  assert.deepEqual(d.changes(), ['PUT /networking/firewalls/N/rules']);
  d.walls[0].status = 'disabled';
  assert.match((await d.tool('firewall', '--go')).text, /the firewall is "disabled"/);
  d.walls[0].status = 'enabled';
  d.walls[0].entities = [];
  assert.match((await d.tool('up', 'main', '--go')).text, /the firewall is not on the machine/);
});

test('down: its own machine and its own firewall, and nothing else', async (t) => {
  const d = await up(t);
  d.walls.push({ id: 5, label: 'the-owners-own', tags: [], status: 'enabled', rules: {}, entities: [] });
  await d.tool('down');
  assert.deepEqual(d.changes(), []);
  const r = await d.tool('down', '--go');
  assert.equal(r.code, 0, r.text);
  assert.deepEqual([d.machines.length, d.walls.map((w) => w.label)], [0, ['the-owners-own']]);
  assert.match(r.text, /NOTHING OF THE WORLD RUNS OR COSTS ANY MORE\nNOTE .*a copy of a deleted disk, free, .*21 days at most/);
  const again = await d.tool('down', '--go');
  assert.equal(again.code, 0);
  assert.doesNotMatch(again.text, /copy of a deleted disk/);
});

test('what is not its own is left alone, and beside another machine it makes none', async (t) => {
  const other = (more) => ({ id: 6, label: 'other', tags: [], status: 'running', type: 'g6-nanode-1', region: 'us-ord', ipv4: ['192.0.2.1'], at: { start: 0, gone: null, first: 'running', up: 0, away: null }, ...more });
  const d = await desk(t);
  d.machines.push(other());
  assert.match((await d.tool('up', 'main', '--go')).text, /another machine, which this tool did not make/);
  d.machines[0].label = 'world-machine';
  for (const argv of [['up', 'main', '--go'], ['down', '--go'], ['status']]) assert.match((await d.tool(...argv)).text, /something of this name is there that this tool did not make/);
  assert.deepEqual(d.changes(), []);
});

test('what Linode refuses, in plain words; a pause is kept; a proxy may hold the token', async (t) => {
  const wrong = await desk(t, {}, { env: { LINODE_TOKEN: 'an-older-word' } });
  assert.match((await wrong.tool('status')).text, /the token is not taken.*\(Invalid Token\)/);
  const right = await desk(t, { faults: { denied: /POST .*firewalls/ } });
  assert.match((await right.tool('up', 'main', '--go')).text, /has not the right for this: Linodes and Firewalls read and write/);
  const young = await desk(t, { faults: { limit: true } });
  assert.match((await young.tool('up', 'main', '--go')).text, /may not make this yet: the owner opens Help & Support.*Account Limit reached/);
  const full = await desk(t, { faults: { full: 'g7-dedicated-4-2' } });
  assert.match((await full.tool('up', 'main', '--go')).text, /no free g7-dedicated-4-2 at the moment: again later, or --cheap/);
  assert.equal((await full.tool('up', 'main', '--cheap', '--go')).code, 0);
  const slow = await desk(t, { faults: { rate: 2 }, bearer: 'put-in-by-the-proxy' }, { env: {} });
  assert.equal((await slow.tool('plan', 'main')).code, 0);
  assert.deepEqual(slow.clock.slept, [11000, 11000]);
  const dark = await desk(t, { faults: { dark: true } });
  const r = await dark.tool('up', 'main', '--go');
  assert.equal(r.code, 1);
  assert.match(r.text, /not done after 25 minutes/);
  assert.equal(wrongOf(500, null).kind, 'other');
});

test('a commit that is not pushed is refused before anything is sent', async (t) => {
  const d = await desk(t, {}, { repository: (args) => (args[0] === 'branch' ? '' : git(args)) });
  const r = await d.tool('up', 'main', '--go');
  assert.equal(r.code, 1);
  assert.match(r.text, /no branch of origin has this commit[^\n]*--unpushed/);
  assert.equal(d.calls.length, 0);
  assert.match((await d.tool('plan', 'main')).text, /NOTE {8}no branch of origin has this commit/);
  assert.equal((await d.tool('up', 'main', '--go', '--unpushed')).code, 0);
});

test('an answer that is no JSON ends in one plain line', async (t) => {
  const d = await desk(t, { faults: { odd: /^GET \/linode\/instances$/ } });
  const odd = await d.tool('up', 'main', '--go');
  assert.equal(odd.code, 1);
  assert.match(odd.text, /STOPPED {5}GET [^\n]*: an answer that does not read[^\n]*$/);
});

test('called in a way it does not know: how, and nothing sent', async (t) => {
  const d = await desk(t);
  for (const argv of [[], ['sleep'], ['up'], ['up', 'main', '--mail', 'x y'], ['up', 'main', '--repo', 'http://a/b'], ['status', '--loud']]) assert.equal((await d.tool(...argv)).code, 2, `${argv}`);
  assert.equal(d.calls.length, 0);
  await assert.rejects(run(['status'], { api: 'https://world.example' }), /to the provider only/);
});
