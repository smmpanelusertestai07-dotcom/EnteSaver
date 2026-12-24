// The tool for a machine at DigitalOcean (../digitalocean.mjs) against a stand-in for its API (ocean.mjs): no network, no
// waiting, no account. A token reaches every machine of the account, so the list of what the tool may do comes first.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { clientOf } from '../../world/machine.mjs';
import { callsOf, run, sizesOf, wrongOf } from '../digitalocean.mjs';
import { newPair } from '../seal.mjs';
import { textOf } from '../start.mjs';
import { ocean } from './ocean.mjs';

const COMMIT = 'c0ffee'.padEnd(40, '0');
const API = 'https://api.example.in';
const FORM = readFileSync(new URL('../start.sh', import.meta.url), 'utf8');
const OPERATOR = `seal ${newPair('seal').pub}\nsign ${newPair('sign').pub}\n`;
const gitWith = (more = {}) => (args) => {
  if (args[0] === 'rev-parse') return args.at(-1) === `${COMMIT}^{commit}` ? COMMIT : '';
  if (args[0] === 'branch') return '  origin/main\n';
  if (args[0] === 'remote') return `https://someone:his-own-word${'@'}github.com/an-owner/a-game.git\n`; // (a name and a word in it: neither may show)
  const file = args[1].split('/').at(-1);
  return { 'operator.txt': OPERATOR, 'start.sh': FORM, 'compose.yaml': 'services:\n', ...more }[file] ?? '';
};
const UP = ['up', '--api', API, '--commit', COMMIT, '--go'];

async function desk(t, options, { git = gitWith(), env } = {}) {
  const p = await ocean(options);
  t.after(p.stop);
  const tool = async (...argv) => {
    const lines = [];
    const code = await run(argv, { api: p.api, env: env ?? { DIGITALOCEAN_TOKEN: p.bearer }, say: (l) => lines.push(l), sleep: p.clock.sleep, now: p.clock.now, git });
    const text = lines.join('\n');
    for (const s of [p.bearer, 'his-own-word', 'owner@example.com']) assert.ok(!text.includes(s), text);
    assert.doesNotMatch(text, /203\.0\.113\.|4123\d{4}|undefined|null|NaN|\[object/, text);
    return { code, text, last: lines.at(-1) };
  };
  return { ...p, tool };
}
// what there is after up, whatever came in between
const whole = (d) => {
  assert.deepEqual([d.droplets.length, d.ips.length, d.checks.length, d.keys.length], [1, 1, 1, 0]);
  assert.equal(d.ips[0].on, d.droplets[0].id);
  assert.equal(d.checks[0].alerts.length, 1);
  assert.equal(d.checks[0].target, 'https://203-0-113-7.sslip.io/house/well');
};

test('the list: one machine, one address, one look from outside, and nothing else of the account', async () => {
  const known = { own: 'house-b1', id: 7001, ip: '203.0.113.7', key: 7003, check: '5a4981aa-9653-4bd1-bef5-d6bff52042e4' };
  const send = clientOf({ api: 'http://127.0.0.1:9', calls: callsOf(known), headers: async () => assert.fail('it left'), sleep: async () => {} });
  const refused = (method, path, body) => assert.rejects(send(method, path, body), /refused here, nothing was sent/, `${method} ${path}`);
  for (const [method, path, body] of [
    ['GET', '/customers/my/invoices'], ['GET', '/customers/my/billing_history'], ['GET', '/databases'], ['GET', '/apps'], ['GET', '/domains'], ['POST', '/domains', { name: 'a' }], ['GET', '/droplets'], ['GET', '/droplets/7002'], ['DELETE', '/droplets/7002'],
    ['DELETE', '/droplets?tag_name=house'], ['DELETE', '/droplets/7001/destroy_with_associated_resources/dangerous'], ['GET', '/droplets/7001\n'], ['get', '/droplets/7001'], ['DELETE', '/reserved_ips/203.0.113.8'], ['DELETE', '/account/keys/7001'],
    ['DELETE', '/uptime/checks/5a4981aa-9653-4bd1-bef5-d6bff52042e5'], ['POST', '/firewalls', {}], ['POST', '/volumes', {}], ['POST', '/snapshots', {}], ['POST', '/projects', {}], ['POST', '/vpcs', {}],
    ...['reboot', 'shutdown', 'power_off', 'resize', 'rebuild', 'restore', 'snapshot', 'password_reset', 'enable_backups', 'enable_ipv6', 'rename'].map((type) => ['POST', '/droplets/7001/actions', { type }]),
    ['POST', '/droplets/7001/actions', { type: 'power_on', more: 1 }], ['POST', '/reserved_ips/203.0.113.7/actions', { type: 'assign', droplet_id: 7002 }], ['POST', '/reserved_ips/203.0.113.7/actions', { type: 'unassign' }], ['POST', '/reserved_ips', { region: 'nyc3' }],
    ['POST', '/account/keys', { name: 'house-b1', public_key: 'ssh-ed25519 AAAA' }], ['POST', '/account/keys', { name: 'mine', public_key: 'ssh-rsa AAAA' }],
  ]) await refused(method, path, body);
  const good = {
    name: 'house-b1', region: 'blr1', size: 'c-4', image: 'ubuntu-24-04-x64', ssh_keys: [7003], backups: false, ipv6: false, monitoring: false, with_droplet_agent: false, user_data: '#!/bin/bash\ntrue\n',
  };
  const fits = clientOf({ api: 'http://127.0.0.1:9', calls: callsOf(known), headers: async () => {
    throw new Error('it leaves');
  }, sleep: async () => {} });
  await assert.rejects(fits('POST', '/droplets', good), /no answer \(Error\)/, 'the good one is let through');
  for (const [what, more] of Object.entries({
    'shared cores': { size: 's-4vcpu-8gb' }, 'another place': { region: 'nyc3' }, 'somebody\'s key': { ssh_keys: [7004] }, 'no key: a password by mail': { ssh_keys: [] }, 'two keys': { ssh_keys: [7003, 7004] }, 'backups that cost': { backups: true },
    'a shell in the browser': { with_droplet_agent: true }, 'another system': { image: 'debian-13-x64' }, 'another name': { name: 'web' }, 'a tag': { tags: ['a'] }, 'a text too long': { user_data: `#!/bin/bash\n${'#'.repeat(16384)}` }, 'another text': { user_data: '#cloud-config\n' },
  })) {
    await refused('POST', '/droplets', { ...good, ...more });
    assert.ok(what);
  }
  // before its parts are known, none of them can be touched
  const early = clientOf({ api: 'http://127.0.0.1:9', calls: callsOf({ own: 'house-b1' }), headers: async () => assert.fail('it left'), sleep: async () => {} });
  for (const [method, path, body] of [['POST', '/droplets', { ...good, ssh_keys: [null] }], ['DELETE', '/droplets/null'], ['DELETE', '/reserved_ips/null'], ['DELETE', '/uptime/checks/null'], ['DELETE', '/account/keys/null']]) await assert.rejects(early(method, path, body), /refused here/);
});

test('plan: it says all that up would do, and sends nothing', async (t) => {
  const d = await desk(t);
  const r = await d.tool('plan', '--api', API, '--commit', COMMIT);
  assert.equal(r.code, 0, r.text);
  assert.deepEqual(d.changes(), []);
  assert.deepEqual(r.text.match(/^WOULD SEND {2}.*$/gm).map((l) => l.slice(12)), [
    'POST /reserved_ips', 'POST /uptime/checks', 'POST /account/keys', 'POST /droplets', 'POST /reserved_ips/actions', 'DELETE /account/keys', 'POST /uptime/checks/alerts',
  ]);
  assert.match(r.text, /c-4: 4 cores of its own, 8 GB, \$84 a month/);
  assert.equal(r.last, 'HOUSE b1 <address>.sslip.io c-4 blr1 WOULD BE MADE. Nothing was sent: --go does it');
});

test('up: the address first, then the machine with a key of nobody, the alarm when it answers', async (t) => {
  const d = await desk(t);
  const r = await d.tool(...UP);
  assert.equal(r.code, 0, r.text);
  assert.deepEqual(d.changes(), ['POST /reserved_ips', 'POST /uptime/checks', 'POST /account/keys', 'POST /droplets', 'POST /reserved_ips/N/actions', 'DELETE /account/keys/N', 'POST /uptime/checks/N/alerts']);
  whole(d);
  const { body } = d.droplets[0].at;
  assert.deepEqual({ ...body, user_data: 0, ssh_keys: 0 }, { name: 'house-b1', region: 'blr1', size: 'c-4', image: 'ubuntu-24-04-x64', ssh_keys: 0, backups: false, ipv6: false, monitoring: false, with_droplet_agent: false, user_data: 0 });
  // the text is the one that house.mjs text writes, and it knows its name and how much may leave the machine for nothing
  assert.equal(body.user_data, textOf({ name: 'b1', host: '203-0-113-7.sslip.io', api: API, repo: 'https://github.com/an-owner/a-game.git', commit: COMMIT, operator: OPERATOR, free: 5000 }));
  assert.deepEqual(d.checks[0].alerts[0].notifications, { email: ['owner@example.com'], slack: [] });
  assert.equal(r.last, 'HOUSE b1 203-0-113-7.sslip.io c-4 blr1 ready');

  // the same line again changes nothing; a machine that is switched off is started
  d.calls.length = 0;
  assert.equal((await d.tool(...UP)).last, r.last);
  assert.deepEqual(d.changes(), []);
  d.droplets[0].at.off = true;
  assert.equal((await d.tool(...UP)).last, r.last);
  assert.deepEqual(d.changes(), ['POST /droplets/N/actions']);
});

test('cut off at any call, the same line goes on and makes nothing twice', async (t) => {
  for (let cut = 0; cut < 7; cut++) {
    const d = await desk(t, { faults: { cut } });
    assert.equal((await d.tool(...UP)).code, 1, `cut ${cut}`);
    delete d.faults.cut;
    const r = await d.tool(...UP);
    assert.equal(r.code, 0, r.text);
    whole(d);
  }
  // done, and the answer lost on the way
  for (const [lost, code] of [[/^POST \/reserved_ips$/, 1], [/^POST \/uptime\/checks$/, 1], [/^POST \/account\/keys$/, 1], [/^POST \/droplets$/, 0], [/actions$/, 1], [/^DELETE/, 1], [/^POST .*alerts$/, 1]]) {
    const d = await desk(t, { faults: { lost, late: 50000 } });
    const first = await d.tool(...UP);
    assert.equal(first.code, code, `${lost}\n${first.text}`);
    if (code) assert.match(first.text, /it may have been done all the same/);
    d.clock.at += 60000;
    const r = await d.tool(...UP);
    assert.equal(r.code, 0, r.text);
    whole(d);
  }
});

test('a provider that closes a line between two calls: each call has a line of its own, so no change is lost on it', async (t) => {
  const d = await desk(t, { faults: { tired: true } });
  const r = await d.tool(...UP);
  assert.equal(r.code, 0, r.text);
  whole(d);
  const gone = await d.tool('away', '--go');
  assert.equal(gone.code, 0, gone.text);
});

test('a name of the operator\'s own, and another one later', async (t) => {
  const d = await desk(t);
  const r = await d.tool(...UP, '--host', 'match.example.in', '--name', 'b2');
  assert.equal(r.code, 0, r.text);
  assert.match(r.text, /match\.example\.in has to lead to the same address as 203-0-113-7\.sslip\.io/);
  assert.equal(r.last, 'HOUSE b2 match.example.in c-4 blr1 ready');
  assert.match(d.droplets[0].at.body.user_data, /^HOST=match\.example\.in$/m);
  assert.match(d.droplets[0].at.body.user_data, /orders\/b2\.txt$/m);
  d.calls.length = 0;
  assert.equal((await d.tool(...UP, '--name', 'b2')).last, r.last, 'the name is kept in the account');
  assert.deepEqual(d.changes(), []);
  assert.equal((await d.tool(...UP, '--name', 'b2', '--host', 'other.example.in')).last, 'HOUSE b2 other.example.in c-4 blr1 ready');
  assert.deepEqual(d.changes(), ['DELETE /uptime/checks/N', 'POST /uptime/checks', 'POST /uptime/checks/N/alerts']);
});

test('the size: the largest that the account may have, else nothing stays that costs', async (t) => {
  const at = (n) => sizesOf([['c-4', 4, 84], ['c-4-intel', 4, 109], ['c-2', 2, 42], ['c-8', 8, 168], ['s-8vcpu-16gb', 8, 96], ['c-4-b', 4, 300], ['c-2-far', 2, 9, ['nyc3']]].map(([slug, vcpus, price_monthly, regions = ['blr1']]) => ({ slug, vcpus, price_monthly, regions, memory: 8192, available: true })), n).map((s) => s.slug);
  assert.deepEqual([at(8), at(4), at(2)], [['c-8', 'c-4', 'c-2'], ['c-4', 'c-2'], ['c-2']]);
  const d = await desk(t, { faults: { most: 2 } });
  const r = await d.tool(...UP, '--cores', '8');
  assert.equal(r.code, 0, r.text);
  assert.equal(r.last, 'HOUSE b1 203-0-113-7.sslip.io c-2 blr1 ready');
  assert.match(d.droplets[0].at.body.user_data, /^FREE_GB=4000$/m);
  whole(d);

  const none = await desk(t, { faults: { most: 1 } });
  const n = await none.tool(...UP);
  assert.equal(n.code, 1);
  assert.match(n.text, /STOPPED {5}the account gets no machine with cores of its own yet\. They open when \$50 are paid in advance .*This size is currently restricted/);
  assert.deepEqual([none.droplets.length, none.ips.length, none.checks.length, none.keys.length], [0, 0, 0, 0]);
});

test('what stops it, in plain words, before anything is made', async (t) => {
  const at = async (options, words, more = {}, argv = UP) => {
    const d = await desk(t, options, more);
    const r = await d.tool(...argv);
    assert.equal(r.code, more.code ?? 1, r.text);
    assert.match(r.text, words);
    assert.deepEqual(d.changes().filter((c) => !/keys|actions/.test(c)), more.made ?? []);
  };
  await at({ account: { status: 'locked', status_message: 'Please contact support.' } }, /the account is "locked": Please contact support\. The owner writes to the provider's support, and opens no second account/);
  await at({ account: { droplet_limit: 0 } }, /the account may have 0 machines, and has them/);
  await at({}, /the token is not taken/, { env: {} });
  await at({ faults: { denied: /^GET \/droplets/ } }, /GET \/droplets: the token has not the right for this/);
  await at({ faults: { denied: /^POST \/reserved_ips/ } }, /POST \/reserved_ips: the token has not the right for this/, { made: ['POST /reserved_ips'] });
  await at({ faults: { odd: /^GET \/sizes/ } }, /an answer that does not read/);
  await at({ faults: { odd: /^GET \/droplets/ } }, /an answer that does not read/);
  await at({}, /has no house\/operator\.txt/, { git: gitWith({ 'operator.txt': '' }) });
  await at({}, /the start\.sh here is not that of the commit/, { git: gitWith({ 'start.sh': 'another\n' }) });
  await at({}, /git knows no commit/, {}, ['up', '--api', API, '--commit', 'nowhere', '--go']);
  const usage = { code: 2 };
  for (const argv of [[], ['plan', '--go', '--api', API, '--commit', COMMIT], ['up', '--go'], ['up', '--api', `${API}/v1`, '--commit', COMMIT], [...UP, '--cores', '16'], [...UP, '--name', 'B 1'], [...UP, '--host', 'x'], ['away', 'everything'], ['load']]) await at({}, /usage: node house\/digitalocean\.mjs plan \| up \| state \| again \| away/, usage, argv);
  assert.match(wrongOf(503, null), /a fault of its own, HTTP 503/);
  // a pause that the provider asks for is kept
  const slow = await desk(t, { faults: { rate: 2 } });
  assert.equal((await slow.tool('state')).code, 1);
  assert.deepEqual(slow.clock.slept.slice(0, 2), [7000, 7000]);
});

test('a token without the rights for the look from outside still makes the machine', async (t) => {
  const d = await desk(t, { faults: { denied: /uptime|balance/ } });
  const r = await d.tool(...UP);
  assert.equal(r.code, 0, r.text);
  assert.match(r.text, /nobody looks from outside, and no alarm: the token has not the rights of uptime/);
  assert.match(r.last, /^HOUSE b1 203-0-113-7\.sslip\.io c-4 blr1 MADE\./);
  assert.deepEqual([d.droplets.length, d.ips[0].on, d.keys.length], [1, d.droplets[0].id, 0]);
  const s = await d.tool('state');
  assert.match(s.text, /LOOK outside {3}the token may not see it[^]*LOOK money {5}the token may not see it/);
});

test('state: machine, address, look from outside, money, and it ends with 1 when something is wrong', async (t) => {
  const d = await desk(t);
  const none = await d.tool('state');
  assert.equal(none.code, 1);
  assert.match(none.text, /WRONG machine {3}none\nWRONG address {3}none\nWRONG outside {3}nobody looks/);
  await d.tool(...UP);
  const good = await d.tool('state');
  assert.equal(good.code, 0, good.text);
  assert.match(good.text, /ok {2}machine {3}c-4, active, since 2026-12-22 09:00\n {2}ok {2}address {3}on the machine\n {2}ok {2}outside {3}seen from se_asia: UP, eu_west: UP\n {1}LOOK money {5}\$8\.80 used this month, \$41\.20 in advance: enough for 13 days/);
  assert.match(good.last, /^HOUSE b1 203-0-113-7\.sslip\.io c-4 blr1 ready$/);
  d.droplets[0].at.off = true;
  const off = await d.tool('state');
  assert.equal(off.code, 1);
  assert.match(off.text, /WRONG machine {3}c-4, off, since .*: up --go starts it[^]*WRONG outside {3}seen from se_asia: DOWN, eu_west: DOWN[^]*NOT WELL {4}2 things wrong/);

  for (const [balance, words] of [
    [{ month_to_date_balance: '-9.00', month_to_date_usage: '41.00' }, /WRONG money {5}\$41\.00 used this month, \$9\.00 in advance: enough for 3 days/],
    [{ month_to_date_balance: '12.00', month_to_date_usage: '62.00' }, /LOOK money {5}\$62\.00 used this month, nothing paid in advance: \$12\.00 will be taken from the card/],
    [{ month_to_date_balance: 'x' }, /LOOK money {5}the balance does not read/],
  ]) {
    const e = await desk(t, { balance });
    await e.tool(...UP);
    assert.match((await e.tool('state')).text, words);
  }
});

test('again: a machine that hangs is switched off and on, and it is said when it answers', async (t) => {
  const d = await desk(t);
  assert.match((await d.tool('again', '--go')).text, /there is no machine of this name/);
  await d.tool(...UP);
  d.calls.length = 0;
  assert.match((await d.tool('again')).text, /WOULD SEND {2}POST \/droplets\/actions/);
  assert.deepEqual(d.changes(), []);
  const r = await d.tool('again', '--go');
  assert.equal(r.last, 'HOUSE b1 203-0-113-7.sslip.io c-4 blr1 ready', r.text);
  assert.deepEqual(d.calls.filter((c) => c.call.startsWith('POST')).map((c) => c.body), [{ type: 'power_cycle' }]);
});

test('away: only what up has made, the look first, and nothing stays that costs', async (t) => {
  const d = await desk(t);
  await d.tool(...UP);
  await d.tool(...UP, '--name', 'b2');
  // (what the owner has beside it)
  d.keys.push({ id: 41299001, name: 'my laptop', public_key: 'ssh-rsa AAAAB' });
  d.checks.push({ id: '5a4981aa-9653-4bd1-bef5-d6bff52042e4', name: 'my shop', target: 'https://shop.example.in', regions: [], alerts: [] });
  d.droplets.push({ id: 41299002, name: 'my-shop', size_slug: 's-1vcpu-1gb', region: { slug: 'blr1' }, at: { made: 0, start: 0, off: false } });
  d.ips.push({ ip: '203.0.113.99', region: { slug: 'blr1' }, locked: false, on: 41299002 });
  d.calls.length = 0;
  const said = await d.tool('away');
  assert.equal(said.code, 0, said.text);
  assert.deepEqual(d.changes(), []);
  const r = await d.tool('away', '--go');
  assert.equal(r.code, 0, r.text);
  assert.deepEqual(d.changes(), ['DELETE /uptime/checks/N', 'DELETE /droplets/N', 'DELETE /reserved_ips/N']);
  assert.equal(r.last, 'HOUSE b1 - - blr1 AWAY, nothing of it is left that costs money');
  assert.deepEqual([d.droplets, d.ips, d.checks, d.keys].map((all) => all.map((x) => x.name ?? x.ip)), [['house-b2', 'my-shop'], ['203.0.113.8', '203.0.113.99'], ['house-b2', 'my shop'], ['my laptop']]);
  assert.match((await d.tool('away', '--go')).text, /nothing of it is there/);

  // a run that was cut off: the rest goes too
  const half = await desk(t, { faults: { cut: 3 } });
  await half.tool(...UP);
  delete half.faults.cut;
  assert.equal((await half.tool('away', '--go')).code, 0);
  assert.deepEqual([half.droplets.length, half.ips.length, half.checks.length, half.keys.length], [0, 0, 0, 0]);
});
