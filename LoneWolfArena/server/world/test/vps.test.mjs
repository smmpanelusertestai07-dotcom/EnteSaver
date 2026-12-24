// The tool for the machine (../vps.mjs) against a stand-in for the provider's API (provider.mjs): no
// network, no waiting, no account. The two things that matter most come first: it can not make a call
// that is not on its list (nothing that spends, nothing that destroys), and without --go nothing that
// changes anything leaves.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { existsSync, mkdirSync, mkdtempSync, readFileSync, readdirSync, rmSync, statSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { ALLOWED, FIREWALL, PROJECT, TEXT_LIMIT, allowed, clientOf, filled, newGate, readyOf, repoOf, run } from '../vps.mjs';
import { boughtOf, clockOf, machineOf, provider } from './provider.mjs';

const COMPOSE = readFileSync(fileURLToPath(new URL('../compose.yaml', import.meta.url)), 'utf8');
const COMMIT = 'c0ffee'.padEnd(40, '0');
const NEXT = 'beef'.padEnd(40, '0');
const MINE = 'dad'.padEnd(40, '0');                   // (made here and not pushed)
const VM = '/api/vps/v1/virtual-machines';

// git as the tool asks it, with a key in origin's address that must go nowhere
const git = (compose = COMPOSE) => (args) => {
  if (args[0] === 'rev-parse') return { [`main^{commit}`]: COMMIT, [`next^{commit}`]: NEXT, [`mine^{commit}`]: MINE }[args.at(-1)] ?? '';
  if (args[0] === 'branch') return args.at(-1) === MINE ? '' : '  origin/main\n';
  if (args[0] === 'show') return compose;
  if (args[0] === 'remote') return 'https://someone:his-own-key@github.com/an-owner/a-game.git\n';
  throw new Error(`git ${args}`);
};

/** The tool at a stand-in: say(argv) runs it once and gives {code, text}. */
async function desk(t, options = {}, { outside = () => true, compose } = {}) {
  const p = await provider(options);
  const dir = mkdtempSync(join(tmpdir(), 'wa-world-vps-'));
  t.after(() => {
    p.stop();
    rmSync(dir, { recursive: true, force: true });
  });
  const file = join(dir, 'kept', 'world.json');
  const asked = [];
  const tool = async (...argv) => {
    const lines = [];
    const code = await run([...argv, '--file', file], {
      api: p.api, env: { HOSTINGER_API_TOKEN: options.wrong ?? p.token }, say: (l) => lines.push(l), sleep: p.clock.sleep, now: p.clock.now, git: git(compose),
      outside: async (f, o) => {
        asked.push({ url: readFileSync(f, 'utf8').trim(), look: o.look === true });
        return outside();
      },
    });
    const text = lines.join('\n');
    // whatever happens: never the token, never the gate
    assert.ok(!text.includes(p.token), text);
    let kept = null;
    try {
      kept = JSON.parse(readFileSync(file, 'utf8'));
    } catch {
      // (nothing is kept yet)
    }
    if (kept) assert.ok(!text.includes(kept.gate), text);
    if (!argv.includes('--show')) assert.ok(!/srv\d+|17923|192\.0\.2\.|2001:db8/.test(text), text);
    return { code, text, kept };
  };
  return { ...p, tool, asked, file, dir };
}

test('the list: what the tool may ask, and that nothing which spends, destroys or opens is on it', async () => {
  const id = '17923';
  for (const [method, path] of [
    // money: the whole of /billing, and the order of a machine
    ['GET', '/api/billing/v1/catalog'], ['POST', '/api/billing/v1/orders'], ['GET', '/api/billing/v1/payment-methods'], ['POST', '/api/billing/v1/payment-methods/1'],
    ['DELETE', '/api/billing/v1/payment-methods/1'], ['GET', '/api/billing/v1/subscriptions'], ['DELETE', '/api/billing/v1/subscriptions/a/auto-renewal/disable'],
    ['PATCH', '/api/billing/v1/subscriptions/a/auto-renewal/enable'], ['POST', '/api/billing/v1/subscriptions/a/renew'], ['POST', '/api/billing/v1/subscriptions/a/upgrade'],
    ['POST', '/api/billing/v1/promotions/a/claim'], ['POST', VM],
    // what empties or replaces a machine, or its copies
    ['POST', `${VM}/${id}/recreate`], ['POST', `${VM}/${id}/backups/1/restore`], ['DELETE', `${VM}/${id}/backups/1`], ['POST', `${VM}/${id}/snapshot`],
    ['DELETE', `${VM}/${id}/snapshot`], ['POST', `${VM}/${id}/snapshot/restore`], ['POST', `${VM}/${id}/recovery`], ['DELETE', `${VM}/${id}/recovery`],
    ['POST', `${VM}/${id}/stop`], ['POST', `${VM}/${id}/restart`],
    // ways in, names
    ['PUT', `${VM}/${id}/root-password`], ['PUT', `${VM}/${id}/panel-password`], ['POST', `${VM}/${id}/ssh-keys`], ['GET', '/api/vps/v1/public-keys'], ['POST', '/api/vps/v1/public-keys'],
    ['POST', '/api/vps/v1/post-install-scripts'], ['PUT', `${VM}/${id}/hostname`], ['PUT', `${VM}/${id}/nameservers`], ['POST', `${VM}/${id}/ptr/1`],
    ['DELETE', '/api/vps/v1/firewall/1'], ['POST', `/api/vps/v1/firewall/1/deactivate/${id}`], ['POST', '/api/vps/v1/firewall/1/rules'],
    ['GET', '/api/domains/v1/portfolio'], ['POST', '/api/domains/v1/portfolio'], ['PUT', '/api/dns/v1/zones/a.example'], ['GET', '/api/hosting/v1/websites'],
    // another project, and ways around the list
    ['DELETE', `${VM}/${id}/docker/other/down`], ['GET', `${VM}/${id}/docker/other`], ['POST', `${VM}/${id}/docker/${PROJECT}/update`],
    ['GET', `${VM}/`], ['GET', `${VM}/${id}/docker/../../../../../billing/v1/orders`], ['POST', `${VM}?x=${id}/setup`], ['POST', `${VM}/${id}/setup/`], ['GET', `${VM}/0`],
    ['GET', `${VM}/${id}\n`], ['get', VM], ['HEAD', VM], ['GET', `https://world.example${VM}`], ['GET', `//world.example${VM}`], ['GET', '/api/vps/v1/firewall?page=1&x=2'],
  ]) assert.equal(allowed(method, path), false, `${method} ${path}`);
  assert.deepEqual(ALLOWED.filter((a) => a.method !== 'GET').map((a) => a.method).sort(), ['DELETE', 'POST', 'POST', 'POST', 'POST', 'POST', 'PUT']);
});

test('a call that is not on the list is refused before it leaves, and the token goes to the provider only', async (t) => {
  const p = await provider();
  t.after(() => p.stop());
  const send = clientOf({ api: p.api, token: p.token, sleep: p.clock.sleep, now: p.clock.now });
  for (const [method, path] of [['POST', VM], ['POST', '/api/billing/v1/orders'], ['POST', `${VM}/17923/recreate`]]) {
    await assert.rejects(send(method, path, { item: 'x' }), /refused here, nothing was sent/);
  }
  assert.equal(p.calls.length, 0);
  assert.equal((await send('GET', VM)).length, 1);
  for (const api of ['http://world.example', 'https://developers.hostinger.com.world.example', 'http://127.0.0.1:80@world.example']) {
    assert.throws(() => clientOf({ api, token: 'x' }), /provider only/);
  }
});

test('a machine that is bought and still "initial": set up, shut, the world on it, checked, its address kept', async (t) => {
  const d = await desk(t, { machines: [boughtOf()] });
  const r = await d.tool('up', 'main', '--go');
  assert.equal(r.code, 0, r.text);
  const fw = d.firewalls[0].id;
  assert.deepEqual(d.changes(), [
    `POST ${VM}/17923/setup`, 'POST /api/vps/v1/firewall', `PUT /api/vps/v1/firewall/${fw}/rules`, `POST /api/vps/v1/firewall/${fw}/activate/17923`,
    `POST /api/vps/v1/firewall/${fw}/sync`, `POST ${VM}/17923/docker`,
  ]);
  const sent = (path) => d.calls.find((c) => c.method !== 'GET' && c.path.endsWith(path)).body;
  assert.deepEqual(sent('/setup'), { template_id: 1121, data_center_id: 19, enable_backups: false, install_monarx: false });
  assert.deepEqual(d.firewalls[0].rules.map((x) => [x.action, x.protocol, x.port, x.source]), [['accept', 'TCP', '80', 'any'], ['accept', 'TCP', '443', 'any']]);
  assert.equal(d.firewalls[0].name, FIREWALL);
  const { project_name: name, content, environment } = sent('/docker');
  assert.deepEqual([name, content], [PROJECT, COMPOSE]);
  assert.match(r.kept.gate, /^[a-z0-9]{32}$/);
  assert.equal(environment, `HOST=srv17923.hstgr.cloud\nGATE=${r.kept.gate}\nCOMMIT=${COMMIT}\nREPO=https://github.com/an-owner/a-game.git`);
  assert.deepEqual(r.kept, { host: 'srv17923.hstgr.cloud', gate: r.kept.gate, url: `https://srv17923.hstgr.cloud/${r.kept.gate}`, machine: 17923, commit: COMMIT, good: COMMIT });
  // for this user only, and the same address alone for the test app's build
  assert.equal(statSync(d.file).mode & 0o777, 0o600);
  assert.equal(statSync(join(d.dir, 'kept')).mode & 0o777, 0o700);
  assert.equal(statSync(d.file.replace('.json', '.url')).mode & 0o777, 0o600);
  assert.equal(readFileSync(d.file.replace('.json', '.url'), 'utf8'), `${r.kept.url}\n`);
  assert.deepEqual(readdirSync(join(d.dir, 'kept')).sort(), ['world.json', 'world.url']);
  assert.deepEqual(d.asked, [{ url: r.kept.url, look: false }]);
  assert.match(r.text, /code ended 0, npm ended 0, world healthy, match healthy, front healthy, check ended 0/);
  assert.match(r.text, /THE WORLD IS GOOD/);
  assert.match(r.text, /THE WORLD IS UP/);
});

test('a machine that still has to set itself up: its address is kept before that, so that the test app can be built meanwhile', async (t) => {
  const d = await desk(t, { machines: [boughtOf()] });
  const url = d.file.replace('.json', '.url');
  const { sleep } = d.clock;
  const seen = [];
  d.clock.sleep = (ms) => {
    seen.push([d.machines[0].state, existsSync(url) ? readFileSync(url, 'utf8') : null]);
    return sleep(ms);
  };
  const r = await d.tool('up', 'main', '--go');
  assert.equal(r.code, 0, r.text);
  const early = seen.filter(([state]) => state !== 'running').map(([, text]) => text);
  assert.ok(early.length > 1, 'the machine took its time');
  assert.deepEqual([...new Set(early)], [`${r.kept.url}\n`], 'the address that the world has in the end');
  assert.equal(r.text.match(/the address is kept/g).length, 1);
  assert.ok(r.text.indexOf('the address is kept') < r.text.indexOf('the machine: '), r.text);
  assert.ok(!r.text.includes('gets another address'), r.text);

  // the set-up ends badly: the address is there all the same, and the next up takes it again
  const e = await desk(t, { machines: [boughtOf()], faults: { sets: 'suspended' } });
  const bad = await e.tool('up', 'main', '--go');
  assert.equal(bad.code, 1);
  assert.match(bad.text, /^STOPPED {5}the machine is now "suspended"/m);
  assert.deepEqual(Object.keys(bad.kept), ['host', 'gate', 'url', 'machine']);
  delete e.faults.sets;
  // (it runs by then, but its Docker does not answer yet)
  const good = await e.tool('up', 'main', '--go');
  assert.equal(good.code, 0, good.text);
  assert.equal(good.text.match(/its Docker does not answer yet/g).length, 1);
  assert.equal(good.kept.url, bad.kept.url);

  // an address of a machine that is gone: the new one gets its own name, the gate stays, and it is said
  const f = await desk(t, { machines: [boughtOf()] });
  mkdirSync(join(f.dir, 'kept'));
  writeFileSync(f.file, JSON.stringify({ host: 'srv11.hstgr.cloud', gate: 'g'.repeat(32), url: `https://srv11.hstgr.cloud/${'g'.repeat(32)}`, machine: 11, commit: 'a'.repeat(40), good: 'a'.repeat(40) }));
  const other = await f.tool('up', 'main', '--go');
  assert.equal(other.code, 0, other.text);
  assert.deepEqual([other.kept.host, other.kept.gate, other.kept.good], ['srv17923.hstgr.cloud', 'g'.repeat(32), COMMIT]);
  assert.equal(other.text.match(/gets another address/g).length, 1);
});

test('without --go nothing that changes anything leaves: up and plan say what they would send', async (t) => {
  for (const machine of [boughtOf(), machineOf()]) {
    const d = await desk(t, { machines: [machine] });
    for (const argv of [['up', 'main'], ['plan', 'main'], ['plan', 'main', '--go']]) {
      const r = await d.tool(...argv);
      assert.equal(r.code, 0, r.text);
      assert.deepEqual(d.calls.filter((c) => c.method !== 'GET'), []);
      assert.equal(r.kept, null, 'no address is kept for a world that is not there');
      assert.equal(r.text.includes('/setup'), machine.state === 'initial');
      assert.match(r.text, /WOULD SEND {2}POST \/api\/vps\/v1\/virtual-machines\/<machine>\/docker/);
      assert.match(r.text, /accept TCP 80 and TCP 443/);
      assert.match(r.text, /HOST, GATE, COMMIT, REPO \(their values are not shown\)/);
      assert.ok(!/^SEND/m.test(r.text));
      assert.equal(d.asked.length, 0);
    }
    for (const argv of [['down'], ['firewall']]) {
      await d.tool(...argv);
      assert.deepEqual(d.calls.filter((c) => c.method !== 'GET'), []);
    }
  }
});

test('update: the same address on another commit, and whether the database is still the one from before', async (t) => {
  const d = await desk(t);
  const none = await d.tool('update', 'next', '--go');
  assert.equal(none.code, 1);
  assert.match(none.text, /no world on this machine yet/);
  assert.equal(none.kept, null);
  const first = await d.tool('up', 'main', '--go');
  assert.equal(first.code, 0, first.text);
  const n = d.changes().length;
  const second = await d.tool('update', 'next', '--go');
  assert.equal(second.code, 0, second.text);
  assert.deepEqual(d.changes().slice(n), [`POST ${VM}/17923/docker`], 'the firewall is as it should be: nothing is sent for it');
  assert.match(second.text, /OK {10}the firewall/);
  assert.match(second.text, /the database is the one from before \(2 accounts\)/);
  assert.deepEqual([second.kept.url, second.kept.commit], [first.kept.url, NEXT]);
  d.faults.lost = true;
  assert.match((await d.tool('update', 'main', '--go')).text, /ATTENTION {3}the database is a NEW one/);
});

test('a slow action is waited for; one that never ends, or ends in an error, stops the tool', async (t) => {
  const slow = await desk(t, { faults: { slow: 9 } });
  assert.equal((await slow.tool('up', 'main', '--go')).code, 0);
  const never = await desk(t, { faults: { slow: 60 } });
  const r = await never.tool('up', 'main', '--go');
  assert.equal(r.code, 1);
  assert.match(r.text, /STOPPED {5}the firewall: not done after 15 minutes/);
  assert.ok(never.changes().every((c) => !c.endsWith('/docker')), 'nothing is put behind a firewall that is not there');
  const bad = await desk(t, { faults: { action: 'error' } });
  const e = await bad.tool('up', 'main', '--go');
  assert.equal(e.code, 1);
  assert.match(e.text, /STOPPED {5}the deploy: the provider's action ended in "error" \(.*--inline/);
  assert.equal(bad.asked.length, 0);
});

test('a deploy that leaves no container, or a part that does not start, is said and is no success', async (t) => {
  const empty = await desk(t, { faults: { empty: true } });
  const r = await empty.tool('up', 'main', '--go');
  assert.equal(r.code, 1);
  assert.match(r.text, /left no new container.*--inline/);
  for (const part of ['world', 'front', 'npm', 'check']) {
    const bad = await desk(t, { faults: { bad: part } });
    const w = await bad.tool('up', 'main', '--go');
    assert.equal(w.code, 1, part);
    assert.match(w.text, new RegExp(`NOT GOOD {4}${part}`));
    // (a part's own lines are shown, without what they must not say. A check that fails: the front's as
    // well, which is healthy without a certificate and says there why it has none)
    if (part === 'front' || part === 'check') assert.match(w.text, /front {2}an error about <machine's name> at <address> and <gate>/, part);
  }
  // the three are up and the check waits on, for a certificate most of all: said once, with the front's own lines
  const late = await desk(t, { faults: { late: 400 } });
  const l = await late.tool('up', 'main', '--go');
  assert.equal(l.code, 0);
  assert.match(l.text, /the check still waits[^\n]*\n {3}front {2}an error about <machine's name>/);
  assert.equal(l.text.split('still waits').length, 2);
  assert.ok(!(await (await desk(t)).tool('up', 'main', '--go')).text.includes('still waits'));
  const out = await desk(t, {}, { outside: () => false });
  const o = await out.tool('up', 'main', '--go');
  assert.equal(o.code, 1, 'good inside is not good enough');
  assert.match(o.text, /STOPPED {5}the world is good on the machine itself, but not from here/);
  assert.ok(!o.text.includes('NOT GOOD'), o.text);
});

test('a part that ends in an error again and again is said soon, with its own words and the way back', async (t) => {
  for (const [part, words, why] of [
    ['code', /fatal: remote error/, /does not get through: is the commit pushed/], ['npm', /npm error network/, /does not get through: .*package registry/],
    // (a commit whose program ends at its start: the check would wait ten minutes for it)
    ['world', /world {2}world: a file of this commit does not load/, /ends again after each start/], ['match', /match {2}match: a file of this commit/, /ends again after each start/],
    ['front', /front {2}an error about/, /ends again after each start/],
  ]) {
    const d = await desk(t);
    assert.equal((await d.tool('up', 'main', '--go')).code, 0);
    d.faults.stuck = part;
    const at = d.clock.now();
    const r = await d.tool('update', 'next', '--go');
    assert.equal(r.code, 1);
    assert.match(r.text, words);
    assert.match(r.text, new RegExp(`STOPPED {5}${part} .*${why.source}`));
    assert.ok(r.text.includes(`update ${COMMIT.slice(0, 12)} --go`), 'the commit from before is named');
    assert.ok(d.clock.now() - at < 5 * 60000, `${(d.clock.now() - at) / 1000} s`);
    // (said again when it is tried again; once the machine gets through, the same command is all it takes)
    assert.ok((await d.tool('update', 'next', '--go')).text.includes(`update ${COMMIT.slice(0, 12)} --go`));
    d.faults.stuck = '';
    const good = await d.tool('update', 'next', '--go');
    assert.deepEqual([good.code, good.kept.good], [0, NEXT]);
  }
});

test('an update whose check is not good names the way back too', async (t) => {
  const d = await desk(t);
  assert.equal((await d.tool('up', 'main', '--go')).code, 0);
  for (const part of ['check', 'match']) {
    d.faults.bad = part;
    const r = await d.tool('update', 'next', '--go');
    assert.equal(r.code, 1);
    assert.match(r.text, new RegExp(`STOPPED {5}the world is not good yet: see above; update ${COMMIT.slice(0, 12)} --go brings back what ran before`), part);
    assert.equal(r.kept.good, COMMIT);
  }
  // the first one ever has nothing to go back to
  const first = await desk(t, { faults: { bad: 'check' } });
  assert.doesNotMatch((await first.tool('up', 'main', '--go')).text, /brings back/);
});

test('a commit that is not pushed, or that git does not know: refused before anything is changed', async (t) => {
  for (const machine of [boughtOf(), machineOf()]) {
    const d = await desk(t, { machines: [machine] });
    for (const [word, says] of [['mine', /no branch of origin has this commit.*[Pp]ush it/], ['nothing', /git knows no commit "nothing"/]]) {
      const r = await d.tool('up', word, '--go');
      assert.equal(r.code, 1);
      assert.match(r.text, says);
      assert.deepEqual([d.changes(), r.kept], [[], null], 'not even the machine is set up');
    }
    // to look at it is no harm; and git here may know less than the repository has
    const plan = await d.tool('plan', 'mine');
    assert.deepEqual([plan.code, /NOTE {8}no branch of origin has this commit/.test(plan.text)], [0, true], plan.text);
    assert.equal((await d.tool('up', 'mine', '--go', '--unpushed')).code, 0);
  }
  // a world that runs goes on
  const d = await desk(t);
  await d.tool('up', 'main', '--go');
  const n = d.changes().length;
  const r = await d.tool('update', 'mine', '--go');
  assert.deepEqual([r.code, d.changes().length, r.kept.commit], [1, n, COMMIT], r.text);
});

test('a provider that lists only what runs: the check\'s own last line says that it ended, and how', async (t) => {
  const d = await desk(t, { faults: { hides: true } });
  const r = await d.tool('up', 'main', '--go');
  assert.equal(r.code, 0, r.text);
  assert.match(r.text, /THE WORLD IS UP/);
  assert.equal(r.kept.good, COMMIT);
  assert.equal((await d.tool('status')).code, 0);
  // the line of the run before is not taken for this one's
  d.faults.late = 300;
  const at = d.clock.now();
  assert.equal((await d.tool('up', 'main', '--go')).code, 0);
  assert.ok(d.clock.now() - at > 300000, `${(d.clock.now() - at) / 1000} s`);
  delete d.faults.late;
  d.faults.bad = 'check';
  const bad = await d.tool('update', 'next', '--go');
  assert.equal(bad.code, 1);
  assert.match(bad.text, /NOT GOOD {4}check\n/);
  assert.equal(bad.kept.good, COMMIT);
  assert.equal((await d.tool('status')).code, 1);
});

test('an answer that is no JSON: asked again when it only reads, else said as something that may have been done', async (t) => {
  const d = await desk(t);
  assert.equal((await d.tool('up', 'main', '--go')).code, 0);
  d.faults.garbled = 2;
  assert.equal((await d.tool('status')).code, 0);
  d.faults.garbled = 100;
  const never = await d.tool('status');
  assert.equal(never.code, 1);
  assert.match(never.text, /STOPPED {5}GET \/api\/vps\/v1\/virtual-machines: HTTP 200, an answer that does not read$/);
  d.faults.garbled = 0;
  const send = clientOf({ api: d.api, token: d.token, sleep: d.clock.sleep, now: d.clock.now });
  d.faults.garbled = 1;
  const n = d.calls.length;
  await assert.rejects(send('POST', `${VM}/17923/docker`, { project_name: PROJECT, content: 'x' }), /an answer that does not read \(it may have been done all the same/);
  assert.equal(d.calls.length, n + 1, 'a change is asked for once');
});

test('answers of a form nobody expects: one plain line, no stack, nothing secret, and no other call', async (t) => {
  const at = `${VM}/17923`;
  const odd = [
    { [VM]: { data: 'srv17923.hstgr.cloud 192.0.2.15' } }, { [VM]: [null] }, { [VM]: 'x' }, { [`${at}/docker`]: { a: 1 } }, { [`${at}/ongoing-action`]: 7 },
    { '/api/vps/v1/firewall': { meta: {} } }, { '/api/vps/v1/firewall': { data: [{ id: 1, name: FIREWALL, rules: 5 }] } },
    // ids that would make another path of it
    ...['17923/recreate', '../../billing/v1/orders', '17923?x=', '%2e%2e/%2e%2e', '17923#', -1, 1.5, null, '1\n'].flatMap((id) => [
      { [VM]: [machineOf({ id })] }, { '/api/vps/v1/firewall': { data: [{ id, name: FIREWALL, rules: [], is_synced: false }], meta: { total: 1 } } },
    ]),
  ];
  for (const says of odd) {
    const d = await desk(t, { faults: { says } });
    const r = await d.tool('up', 'main', '--go');
    const what = `${JSON.stringify(says)}\n${r.text}`;
    assert.equal(r.code, 1, what);
    assert.match(r.text, /^STOPPED {5}\S.*$/m, what);
    assert.doesNotMatch(r.text, /^\s+at |node:internal|file:\/\//m, what);
    for (const c of d.calls) assert.ok(allowed(c.method, c.path), `${c.method} ${c.path}`);
    assert.ok(d.changes().every((c) => !/recreate|billing|\/docker$/.test(c)), what);
    d.stop();
  }
});

test('a wrong or old token: said once, asked once', async (t) => {
  const d = await desk(t, { wrong: 'an-old-token-of-his' });
  const r = await d.tool('machines');
  assert.equal(r.code, 1);
  assert.match(r.text, /does not take the token \(HTTP 401\)/);
  assert.ok(!r.text.includes('an-old-token-of-his'));
  assert.equal(d.calls.length, 1);
});

test('429: the pause the provider names is kept, then the same call again; a server\'s error is asked again only when it reads', async (t) => {
  const d = await desk(t, { faults: { rate: 2 } });
  const r = await d.tool('machines');
  assert.equal(r.code, 0, r.text);
  assert.deepEqual(d.clock.slept, [17000, 17000]);
  assert.deepEqual(d.calls.map((c) => c.status), [429, 429, 200]);
  const send = clientOf({ api: d.api, token: d.token, sleep: d.clock.sleep, now: d.clock.now });
  d.faults.rate = 1;
  assert.equal((await send('POST', '/api/vps/v1/firewall', { name: 'x' })).name, 'x', 'a change that was turned away with 429 was not done: once more');
  d.faults.rate = 100;
  await assert.rejects(send('GET', VM), /HTTP 429/);
  d.faults.rate = 0;
  d.faults.broken = 2;
  assert.equal((await send('GET', VM)).length, 1);
  const before = d.calls.length;
  await assert.rejects(send('POST', `${VM}/17923/docker`, { project_name: 'x' }), /HTTP 422, The given data was invalid\., \{"content":\["too long"\]\}/);
  assert.equal(d.calls.length, before + 1);
  d.stop();
  await assert.rejects(send('POST', '/api/vps/v1/firewall', { name: 'y' }), /no answer.*it may have been done all the same/);
});

test('an address that is not kept here any more is read back from the machine, never made anew while a world runs', async (t) => {
  for (const flags of [[], ['--inline']]) {
    const d = await desk(t);
    const lose = () => rmSync(join(d.dir, 'kept'), { recursive: true });
    const first = await d.tool('up', 'main', '--go', ...flags);
    assert.equal(first.code, 0);
    lose();
    // whatever is asked first: a look, or the next commit
    const look = await d.tool('health');
    assert.equal(look.code, 0, look.text);
    assert.match(look.text, /NOTE {8}the world's address was not kept here: read back from the machine/);
    assert.ok(!look.text.includes(first.kept.gate), look.text);
    assert.deepEqual([look.kept.url, look.kept.machine, look.kept.commit], [first.kept.url, 17923, COMMIT]);
    assert.equal(readFileSync(d.file.replace('.json', '.url'), 'utf8'), `${first.kept.url}\n`);
    assert.equal(statSync(d.file).mode & 0o777, 0o600);
    lose();
    const next = await d.tool('update', 'next', '--go', ...flags);
    assert.deepEqual([next.code, next.kept.url], [0, first.kept.url]);
    assert.ok(!next.text.includes(first.kept.gate), next.text);
  }
  // the provider does not say it: a new one, and what that means
  const d = await desk(t);
  const first = await d.tool('up', 'main', '--go');
  rmSync(join(d.dir, 'kept'), { recursive: true });
  d.faults.silent = true;
  const look = await d.tool('health');
  assert.deepEqual([look.code, look.kept], [1, null]);
  assert.match(look.text, /address is not kept here/);
  const next = await d.tool('update', 'next', '--go');
  assert.equal(next.code, 0);
  assert.notEqual(next.kept.gate, first.kept.gate);
  assert.match(next.text, /NOTE {8}the address of the world that runs is not known here: it gets a new one, and the test app has to be built again/);
});

test('a kept file about a world at another provider is not taken for this one\'s', async (t) => {
  const d = await desk(t);
  const text = `${JSON.stringify({ provider: 'azure', host: 'a.example', gate: 'z'.repeat(32), url: `https://a.example/${'z'.repeat(32)}` })}\n`;
  mkdirSync(join(d.dir, 'kept'));
  writeFileSync(d.file, text);
  for (const argv of [['up', 'main', '--go'], ['update', 'main', '--go'], ['down', '--go'], ['health'], ['status']]) {
    const r = await d.tool(...argv);
    assert.equal(r.code, 1);
    assert.match(r.text, /^STOPPED {5}the kept file is about a world at another provider \(azure\).*--file/, argv[0]);
  }
  assert.equal(d.calls.length, 0);
  assert.equal(readFileSync(d.file, 'utf8'), text);
  assert.deepEqual(readdirSync(join(d.dir, 'kept')), ['world.json']);
});

test('two machines: it asks which one, takes it, and keeps to it', async (t) => {
  const d = await desk(t, { machines: [machineOf({ id: 17924, hostname: 'srv17924.hstgr.cloud', plan: 'KVM 1' }), machineOf()] });
  const r = await d.tool('up', 'main', '--go');
  assert.equal(r.code, 1);
  assert.match(r.text, /there are 2 machines: say which one with --machine/);
  assert.deepEqual(d.changes(), []);
  assert.match((await d.tool('machines', '--show')).text, /17924 {2}srv17924\.hstgr\.cloud/);
  assert.equal((await d.tool('up', 'main', '--go', '--machine', '99')).code, 1);
  assert.equal((await d.tool('up', 'main', '--go', '--machine', '17923')).code, 0);
  assert.ok(d.changes().every((c) => !c.includes('17924')));
  const s = await d.tool('status');
  assert.equal(s.code, 0, s.text);
  assert.match(s.text, /^KVM 2/);
});

test('no machine yet, a machine the provider stopped, one without Docker, one with another firewall: said, nothing sent', async (t) => {
  for (const [options, says] of [
    [{ machines: [] }, /no machine in this account yet/],
    [{ machines: [machineOf({ state: 'suspended' })] }, /the machine is "suspended"/],
    [{ machines: [machineOf({ firewall_group_id: 5 })], firewalls: [{ id: 5, name: 'mine', is_synced: true, rules: [] }] }, /another firewall is on this machine/],
  ]) {
    const d = await desk(t, options);
    const r = await d.tool('up', 'main', '--go');
    assert.equal(r.code, 1);
    assert.match(r.text, says);
    assert.deepEqual(d.changes(), []);
  }
  const plain = await desk(t, { machines: [machineOf({ template: { id: 1000, name: 'Ubuntu 24.04 LTS' } })], faults: { docker: false } });
  const r = await plain.tool('up', 'main', '--go');
  assert.equal(r.code, 1);
  assert.match(r.text, /has to be "Ubuntu 24\.04 with Docker"/);
  assert.equal(r.kept, null);
  // the right system, but its Docker is silent: waited for, and no word about another system
  const silent = await desk(t, { faults: { docker: false } });
  const from = silent.clock.at;
  const s = await silent.tool('up', 'main', '--go');
  assert.equal(s.code, 1);
  assert.match(s.text, /its Docker does not answer yet/);
  assert.match(s.text, /^STOPPED {5}.*its system has one.*the same command again/m);
  assert.ok(!/empties/.test(s.text), s.text);
  assert.ok(silent.clock.at - from > 5 * 60000);
  assert.equal(s.kept, null);
});

test('status, logs, health, metrics, firewall: what they say, and the exit code for a script', async (t) => {
  const d = await desk(t);
  assert.equal((await d.tool('firewall')).code, 1, 'not as it should be yet');
  await d.tool('up', 'main', '--go');
  assert.equal((await d.tool('firewall')).code, 0);
  const s = await d.tool('status');
  assert.equal(s.code, 0);
  assert.match(s.text, /world +running +healthy/);
  assert.match(s.text, /the database: from .* UTC; at the last start 0 accounts, 3 matches/);
  const logs = await d.tool('logs');
  assert.match(logs.text, /front {2}an error about <machine's name> at <address> and <gate>/, 'whatever a program writes');
  assert.ok(!(await d.tool('logs', 'world')).text.includes('front'));
  assert.equal((await d.tool('logs', 'nothing')).code, 2);
  assert.match((await d.tool('metrics', 'weekly')).text, /processor: 5\.5 % on average, 41\.0 % at most[\s\S]*memory: 1\.0 GB on average, 2\.0 GB at most, of 8\.0 GB/);
  assert.ok(!(await d.tool('metrics')).text.includes('ATTENTION'));
  d.faults.held = 12.5;
  assert.match((await d.tool('metrics')).text, /ATTENTION: the provider held the processor back \(12\.5 % at most; limited to 50 %\)/);
  assert.equal((await d.tool('metrics', 'yearly')).code, 2);
  const h = await d.tool('health');
  assert.equal(h.code, 0);
  assert.equal(d.asked.at(-1).look, true, 'a look makes no accounts');
  assert.match((await d.tool('templates')).text, /Ubuntu 24\.04 with Docker\n[\s\S]*data centres: .*Mumbai \(bom\)/);
  const down = await d.tool('down', '--go');
  assert.equal(down.code, 0);
  assert.equal(d.changes().at(-1), `DELETE ${VM}/17923/docker/${PROJECT}/down`);
  assert.ok(down.kept.gate, 'the address stays, for the next up');
  // (nothing of it is on the machine any more: the next up names no way back to it)
  assert.deepEqual([down.kept.commit, down.kept.good], [undefined, undefined]);
  d.faults.stuck = 'code';
  const stuck = await d.tool('up', 'next', '--go');
  assert.match(stuck.text, /STOPPED {5}code does not get through/);
  assert.doesNotMatch(stuck.text, /brings back/);
  assert.equal((await d.tool('status')).code, 1);
});

test('a compose text that is too long is not sent; --inline writes the variables into it', async (t) => {
  const long = await desk(t, {}, { compose: COMPOSE + '#'.repeat(TEXT_LIMIT) });
  const r = await long.tool('up', 'main', '--go');
  assert.match(r.text, /characters, the provider takes 8192/);
  assert.ok(long.changes().every((c) => !c.endsWith('/docker')));
  const d = await desk(t);
  assert.equal((await d.tool('up', 'main', '--go', '--inline')).code, 0);
  const { body } = d.calls.find((c) => c.method === 'POST' && c.path.endsWith('/docker'));
  assert.equal(body.environment, null);
  assert.ok(body.content.includes('ORIGIN: https://srv17923.hstgr.cloud:443\n') && body.content.length <= TEXT_LIMIT);
  assert.ok(!/(?<!\$)\$\{/.test(body.content) && body.content.includes('$${#COMMIT}'), 'only compose\'s own variables, not the shell\'s');
});

test('--fill and --gun: the scripted players are switched on in the text, the gun goes with the variables; the next update has neither', async (t) => {
  const d = await desk(t);
  const sent = () => d.calls.filter((c) => c.method === 'POST' && c.path.endsWith('/docker')).at(-1).body;
  const on = COMPOSE.replace('    profiles: [fill]\n', '');
  const r = await d.tool('up', 'main', '--fill', '--gun', 'deal', '--go');
  assert.equal(r.code, 0, r.text);
  assert.equal(sent().content, on);
  assert.match(sent().environment, /^DUEL_GUN=deal$/m);
  assert.match(r.text, /^COMPANY {5}six scripted players[^\n]*\nTHE GUN {5}/m);
  assert.match((await d.tool('status')).text, /^ {3}fill {3}running /m);
  assert.equal((await d.tool('logs', 'fill')).code, 0);
  const u = await d.tool('update', 'next', '--go');
  assert.equal(u.code, 0, u.text);
  assert.equal(sent().content, COMPOSE);
  assert.doesNotMatch(`${sent().environment}${u.text}`, /DUEL_GUN|COMPANY|scripted players/);
  assert.doesNotMatch((await d.tool('status')).text, /fill/);
  // written into the text it is the same
  assert.equal((await d.tool('update', 'next', '--fill', '--gun', 'deal', '--inline', '--go')).code, 0);
  assert.ok(sent().content.includes('\n      DUEL_GUN: "deal"\n') && !sent().content.includes('profiles:') && sent().content.length <= TEXT_LIMIT);
  // should the provider let the old ones play on, that is said, with what ends them
  d.faults.leaves = true;
  const left = await d.tool('update', 'next', '--go');
  assert.equal(left.code, 0, left.text);
  assert.equal(sent().content, COMPOSE);
  assert.match(left.text, /NOTE {8}the scripted players of an earlier run are still there: .*down --go/);
  for (const argv of [['up', 'main', '--gun', 'strong'], ['up', 'main', '--gun'], ['status', '--fill']]) assert.equal((await d.tool(...argv)).code, 2, argv.join(' '));
  const old = await desk(t, {}, { compose: 'services:\n' });
  assert.match((await old.tool('up', 'main', '--fill', '--go')).text, /no scripted players in its world\/compose\.yaml/);
  assert.deepEqual(old.changes(), []);
});

test('--mirror: the same images by the same digests from the other place, should Docker Hub refuse', async (t) => {
  const images = (text) => [...text.matchAll(/^ {4}image: (\S+)/gm)].map((m) => m[1]);
  const d = await desk(t, { faults: { empty: true } });
  const refused = await d.tool('up', 'main', '--go');
  assert.match(refused.text, /left no new container.*--mirror/, 'what may help is said');
  d.faults.empty = false;
  assert.equal((await d.tool('up', 'main', '--go', '--mirror')).code, 0);
  const [plain, other] = d.calls.filter((c) => c.method === 'POST' && c.path.endsWith('/docker')).map((c) => c.body.content);
  assert.equal(plain, COMPOSE);
  assert.ok(images(other).length === 7 && images(other).every((i) => /^mirror\.gcr\.io\/library\/[a-z]+@sha256:[0-9a-f]{64}$/.test(i)), images(other).join());
  assert.equal(other.replaceAll('mirror.gcr.io/library/', ''), COMPOSE, 'nothing else is another');
  assert.ok(other.length <= TEXT_LIMIT);
});

test('status says how many accounts and matches there are now, also when the start line has left the log', async (t) => {
  const d = await desk(t);
  await d.tool('up', 'main', '--go');
  assert.match((await d.tool('status')).text, /the database: from (?:.+) UTC; at the last start 0 accounts, 3 matches/);
  d.faults.now = '2 accounts, 4 matches';
  assert.match((await d.tool('status')).text, /the database: from (?:.+) UTC; now 2 accounts, 4 matches/);
  // the provider hands out the last lines only
  d.faults.long = true;
  const s = await d.tool('status');
  assert.equal(s.code, 0, s.text);
  assert.match(s.text, /the database: from (?:.+) UTC; now 2 accounts, 4 matches/);
  assert.deepEqual(readyOf([{ service: 'world', entries: [{ line: 'world: now: database of 2026-12-22 14:05:27 UTC, 24 accounts, 13 matches' }] }]), { born: '2026-12-22 14:05:27', accounts: 24, matches: 13 });
});

test('the small things: a gate, the repository\'s address, the world\'s start line, a kept file that does not read', async (t) => {
  const gates = new Set(Array.from({ length: 50 }, newGate));
  assert.equal(gates.size, 50);
  for (const g of gates) assert.match(g, /^[a-z0-9]{32}$/);
  for (const from of ['https://github.com/an-owner/a-game', 'git@github.com:an-owner/a-game.git', 'https://x:y@github.com/an-owner/a-game.git', 'http://proxy@127.0.0.1:1234/git/an-owner/a-game']) {
    assert.equal(repoOf(from), 'https://github.com/an-owner/a-game.git', from);
  }
  assert.throws(() => repoOf(''), /--repo/);
  assert.equal(filled('a ${A:?} ${B:-7} $${A} $$C', { A: 'x' }), 'a x 7 $${A} $$C');
  assert.throws(() => filled('${A:?}', {}), /asks for A/);
  assert.equal(readyOf([{ service: 'match', entries: [{ line: 'ready: money off, database of 1 UTC (2 migrations, 0 new), 3 accounts, 4 matches' }] }]), null);
  assert.deepEqual(readyOf([{ service: 'wolf-world-world-1', entries: ['1', '2'].map((b) => ({ line: `world: ready: money off, database of ${b} UTC (2 migrations, 0 new), 1 accounts, 4 matches` })) }]), { born: '2', accounts: 1, matches: 4 });
  const d = await desk(t);
  await d.tool('up', 'main', '--go');
  for (const text of ['{"gate":"x"}', 'https://world.example/secret', 'null']) {
    writeFileSync(d.file, text);
    const r = await d.tool('up', 'main', '--go');
    assert.equal(r.code, 1);
    assert.match(r.text, /^STOPPED {5}the file with the world's address does not read: it is left as it is$/);
    assert.equal(readFileSync(d.file, 'utf8'), text);
  }
  const e = await desk(t);
  for (const argv of [[], ['buy'], ['up'], ['status', '--now'], ['up', 'main', '--machine', 'x'], ['up', 'main', '--repo', 'https://a:b@x/y'], ['constructor']]) assert.equal((await e.tool(...argv)).code, 2, argv.join(' '));
  assert.deepEqual(e.changes(), []);
});
