// The tool for a machine at Azure (../azure.mjs) against a stand-in for Microsoft's login and API
// (azure-provider.mjs): no network, no waiting, no account. The things that matter most come first: it can
// not make a call that is not on its list (nothing dear, nothing that opens a way in, nothing outside its
// own group), without --go nothing that changes anything leaves, and no secret is ever shown or sent.
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { mkdirSync, mkdtempSync, readFileSync, rmSync, statSync, writeFileSync } from 'node:fs';
import { createServer } from 'node:http';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { gunzipSync } from 'node:zlib';
import { FIRST, SCRIPTS, SIZES, callsOf, placesOf, run, stateOf, wrongOf } from '../azure.mjs';
import { STATE, setupText } from '../cloudinit.mjs';
import { clientOf, misfit } from '../machine.mjs';
import { APP, IP, WORD, SUB, TENANT, azure } from './azure-provider.mjs';

const COMPOSE = readFileSync(fileURLToPath(new URL('../compose.yaml', import.meta.url)), 'utf8');
const COMMIT = 'c0ffee'.padEnd(40, '0');
const NEXT = 'beef'.padEnd(40, '0');
const [V7, V6] = ['Standard_D2als_v7', 'Standard_D2als_v6'];

// git as the tool asks it, with a key in origin's address that must go nowhere
const git = (args) => {
  if (args[0] === 'rev-parse') return { 'main^{commit}': COMMIT, 'next^{commit}': NEXT }[args.at(-1)] ?? '';
  if (args[0] === 'branch') return '  origin/main\n';
  if (args[0] === 'show') return args[1].startsWith(NEXT) ? `${COMPOSE}# next\n` : COMPOSE;
  if (args[0] === 'remote') return 'https://someone:his-own-key@github.com/an-owner/a-game.git\n';
  throw new Error(`git ${args}`);
};

/** The tool at a stand-in: tool(argv) runs it once and gives {code, text, kept}. */
async function desk(t, options = {}, { outside = () => true, env = { AZURE_CLIENT_ID: APP, AZURE_CLIENT_SECRET: WORD }, repository = git } = {}) {
  const p = await azure(options);
  const dir = mkdtempSync(join(tmpdir(), 'wa-world-azure-'));
  t.after(() => {
    p.stop();
    rmSync(dir, { recursive: true, force: true });
  });
  const file = join(dir, 'kept', 'world.json');
  const asked = [];
  const tool = async (...argv) => {
    const lines = [];
    const code = await run([...argv, '--file', file], {
      api: p.api, login: p.api, env: { AZURE_TENANT_ID: TENANT, ...env }, say: (l) => lines.push(l), sleep: p.clock.sleep, now: p.clock.now, git: repository,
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
    // whatever happens: never a token, the secret or the gate, neither shown nor sent
    const gate = p.vm()?.machine ? p.env('GATE') : undefined;
    const sent = JSON.stringify(p.calls.map((c) => [c.path, c.query, c.body]));
    for (const s of [WORD, ...p.tokens.keys(), kept?.gate, gate, 'his-own-key'].filter((x) => typeof x === 'string')) {
      assert.ok(!text.includes(s), text);
      assert.ok(!sent.includes(s), 'sent');
    }
    if (!argv.includes('--show')) assert.doesNotMatch(text, /00000000-0000-4000|192\.0\.2\.|cloudapp\.azure\.com(?!: |$)|sslip\.io|centralindia\.cloudapp/, text);
    return { code, text, kept, count: p.calls.length };
  };
  return { ...p, tool, asked, file, dir };
}
const up = async (t, options, more) => {
  const d = await desk(t, options, more);
  const r = await d.tool('up', 'main', '--go');
  assert.equal(r.code, 0, r.text);
  d.calls.length = 0;
  return d;
};

// ------------------------------------------------------------ what may leave

test('the list: nothing dear, nothing that opens a way in, and nothing outside its own group', async () => {
  const sent = [];
  const calls = [...FIRST, ...callsOf(SUB, 'wolf-world')];
  const p = placesOf(SUB, 'wolf-world');
  const send = clientOf({ api: 'http://127.0.0.1:9', calls, headers: async () => {
    sent.push(1);
    throw new Error('it left');
  }, sleep: async () => {} });
  const refused = (method, path, body) => assert.rejects(send(method, path, body), /refused here, nothing was sent/, `${method} ${path} ${JSON.stringify(body)?.slice(0, 200)}`);
  const RG = `/subscriptions/${SUB}/resourceGroups/wolf-world`;
  const v = '?api-version=2025-04-01';
  for (const [method, path] of [
    // rights, rules, money, keys, other people's things
    ['PUT', `${RG}/providers/Microsoft.Authorization/roleAssignments/a?api-version=2022-04-01`], ['PUT', `/subscriptions/${SUB}/providers/Microsoft.Authorization/roleDefinitions/a?api-version=2022-04-01`],
    ['DELETE', `${RG}/providers/Microsoft.Authorization/policyAssignments/sizes?api-version=2023-04-01`], ['PUT', `/subscriptions/${SUB}/providers/Microsoft.Consumption/budgets/a?api-version=2026-06-01`],
    ['GET', '/providers/Microsoft.Billing/billingAccounts?api-version=2024-04-01'], ['GET', `${RG}/providers/Microsoft.KeyVault/vaults?api-version=2022-07-01`], ['POST', `/subscriptions/${SUB}/providers/Microsoft.Compute/register?api-version=2021-04-01`],
    ['PUT', `${RG}?api-version=2021-04-01`], ['DELETE', `${RG}?api-version=2021-04-01`], ['GET', `/subscriptions/${SUB}/resourceGroups?api-version=2021-04-01`],
    // another machine, and other things of one
    ['PUT', `${RG}/providers/Microsoft.Compute/virtualMachines/second${v}`], ['PUT', `${RG}/providers/Microsoft.Compute/virtualMachineScaleSets/a${v}`], ['PUT', `${RG}/providers/Microsoft.Compute/disks/more${v}`],
    ['PUT', `${RG}/providers/Microsoft.Compute/virtualMachines/world-machine/extensions/CustomScript${v}`], ['PUT', `${RG}/providers/Microsoft.Compute/virtualMachines/world-machine/runCommands/a${v}`],
    ['PATCH', p.vm], ['POST', p.vm.replace('?', '/retrieveBootDiagnosticsData?')], ['POST', p.vm.replace('?', '/redeploy?')], ['POST', p.vm.replace('?', '/powerOff?')], ['POST', p.vm.replace('?', '/generalize?')],
    ['PUT', `${RG}/providers/Microsoft.Network/publicIPAddresses/second?api-version=2026-03-01`], ['PUT', `${RG}/providers/Microsoft.Network/networkSecurityGroups/world-firewall/securityRules/ssh?api-version=2026-03-01`],
    ['PUT', `${RG}/providers/Microsoft.Network/bastionHosts/a?api-version=2026-03-01`], ['PUT', `${RG}/providers/Microsoft.Network/natGateways/a?api-version=2026-03-01`],
    // another subscription or group, and ways around the list
    ['GET', p.vm.replace(SUB, TENANT)], ['GET', p.vm.replace('wolf-world', 'other')], ['PUT', p.vm.replace('wolf-world', 'other')], ['GET', `${p.vm}&x=1`], ['GET', `https://world.example${p.vm}`], ['GET', `//world.example${p.vm}`],
    ['get', p.vm], ['GET', `${p.vm}\n`], ['GET', RG], ['GET', `/subscriptions/${SUB}/providers/Microsoft.Compute/locations/centralindia/operations/../../../../../x?a=b`],
    ['GET', `/subscriptions/${SUB}/providers/Microsoft.Compute/locations/centralindia/operations/%2E%2e/x?a=b`], ['GET', `/subscriptions/${SUB}/providers/Microsoft.Compute/locations/westus/operations/a?b=c`],
    ['GET', `/subscriptions/${TENANT}/providers/Microsoft.Compute/locations/centralindia/operations/a?b=c`], ['GET', `/subscriptions/${SUB}/providers/Microsoft.Billing/locations/centralindia/operations/a?b=c`],
  ]) await refused(method, path);
  assert.deepEqual(calls.filter((c) => c[0] !== 'GET').map((c) => c[0]).sort(), [...Array(6).fill('DELETE'), ...Array(3).fill('POST'), ...Array(5).fill('PUT')]);

  // the machine that may be made: and every way in which it may not be another one
  const net = (kind, name) => `${RG}/providers/Microsoft.Network/${kind}/${name}`;
  const good = () => ({
    location: 'centralindia', tags: { 'made-by': 'world-azure' },
    properties: {
      hardwareProfile: { vmSize: V7 },
      securityProfile: { securityType: 'TrustedLaunch', uefiSettings: { secureBootEnabled: true, vTpmEnabled: true } },
      storageProfile: {
        imageReference: { publisher: 'Canonical', offer: 'ubuntu-24_04-lts', sku: 'server', version: 'latest' },
        osDisk: { name: 'world-disk', createOption: 'FromImage', diskSizeGB: 32, deleteOption: 'Delete', managedDisk: { storageAccountType: 'StandardSSD_LRS' } },
      },
      osProfile: {
        computerName: 'world', adminUsername: 'keeper', customData: 'A'.repeat(200),
        linuxConfiguration: { disablePasswordAuthentication: true, provisionVMAgent: true, ssh: { publicKeys: [{ path: '/home/keeper/.ssh/authorized_keys', keyData: 'ssh-rsa AAAA' }] } },
      },
      networkProfile: { networkInterfaces: [{ id: net('networkInterfaces', 'world-card'), properties: { primary: true, deleteOption: 'Delete' } }] },
      diagnosticsProfile: { bootDiagnostics: { enabled: true } },
    },
  });
  const shape = calls.find((c) => c[0] === 'PUT' && c[1].test(p.vm))[2];
  assert.equal(misfit(good(), shape), '');
  for (const size of Object.keys(SIZES)) {
    const b = good();
    b.properties.hardwareProfile.vmSize = size;
    assert.equal(misfit(b, shape), '', size);
  }
  for (const [what, change] of Object.entries({
    'another size': (b) => (b.properties.hardwareProfile.vmSize = 'Standard_D8als_v7'),
    'a size by a name of the language': (b) => (b.properties.hardwareProfile.vmSize = 'constructor'),
    'a size with a list': (b) => (b.properties.hardwareProfile.vmSize = [V7]),
    'another place': (b) => (b.location = 'eastus'),
    'a spot price': (b) => (b.properties.priority = 'Spot'),
    'a marketplace plan': (b) => (b.plan = { name: 'a', publisher: 'b', product: 'c' }),
    'another image': (b) => (b.properties.storageProfile.imageReference.offer = 'other'),
    'a big disk': (b) => (b.properties.storageProfile.osDisk.diskSizeGB = 32767),
    'a dear disk': (b) => (b.properties.storageProfile.osDisk.managedDisk.storageAccountType = 'Premium_LRS'),
    'a disk that stays': (b) => (b.properties.storageProfile.osDisk.deleteOption = 'Detach'),
    'more disks': (b) => (b.properties.storageProfile.dataDisks = [{ lun: 0, createOption: 'Empty', diskSizeGB: 32767 }]),
    'a password': (b) => (b.properties.osProfile.adminPassword = 'a'),
    'a login with a password': (b) => (b.properties.osProfile.linuxConfiguration.disablePasswordAuthentication = false),
    'two keys': (b) => b.properties.osProfile.linuxConfiguration.ssh.publicKeys.push({ path: 'a', keyData: 'b' }),
    'an identity': (b) => (b.identity = { type: 'SystemAssigned' }),
    'user data': (b) => (b.properties.userData = 'QQ=='),
    'extensions': (b) => (b.properties.extensionsTimeBudget = 'PT90M'),
    'no secure start': (b) => delete b.properties.securityProfile,
    'another card': (b) => (b.properties.networkProfile.networkInterfaces[0].id = net('networkInterfaces', 'other')),
    'no tag': (b) => delete b.tags,
  })) {
    const b = good();
    change(b);
    assert.notEqual(misfit(b, shape), '', what);
    await refused('PUT', p.vm, b);
  }
  await refused('PUT', p.vm);

  // the firewall: exactly the two ports
  const wall = calls.find((c) => c[0] === 'PUT' && c[1].test(p.wall))[2];
  assert.deepEqual(wall.properties.securityRules.map((r) => [r.properties.access, r.properties.protocol, r.properties.destinationPortRange, r.properties.direction]), [['Allow', 'Tcp', '80', 'Inbound'], ['Allow', 'Tcp', '443', 'Inbound'], ['Deny', '*', '*', 'Inbound']]);
  for (const port of ['22', '*', '80-443']) {
    const b = structuredClone(wall);
    b.properties.securityRules[0].properties.destinationPortRange = port;
    await refused('PUT', p.wall, b);
  }
  // Run Command: one kind, and only this tool's scripts
  for (const b of [undefined, { commandId: 'RunShellScript' }, { commandId: 'EnableRemotePS', script: ['#!/bin/bash', '# world/azure.mjs: state'] }, { commandId: 'RunShellScript', script: ['id'] }, { commandId: 'RunShellScript', script: ['#!/bin/bash', '# world/azure.mjs: other'] },
    { commandId: 'RunShellScript', script: ['#!/bin/bash', '# world/azure.mjs: state'], parameters: [{ name: 'a', value: 'b' }] }]) await refused('POST', p.run, b);
  for (const place of [p.on, p.off]) await refused('POST', place, { a: 1 });
  for (const place of [p.vm, p.disk, p.card, p.address, p.net, p.wall]) await refused('DELETE', place, {});
  assert.equal(sent.length, 0);
});

test('the list, letter by letter: what each thing has to be, and how far a path, a text or a key may go', () => {
  const calls = [...FIRST, ...callsOf(SUB, 'wolf-world')];
  const p = placesOf(SUB, 'wolf-world');
  const shapeOf = (method, path) => calls.find((c) => c[0] === method && c[1].test(path))?.[2];
  const RG = `/subscriptions/${SUB}/resourceGroups/wolf-world`;
  const net = (kind, name) => `${RG}/providers/Microsoft.Network/${kind}/${name}`;
  const of = (properties, more = {}) => ({ location: 'centralindia', tags: { 'made-by': 'world-azure' }, ...more, properties });
  const rule = (name, priority, access, protocol, port) => ({ name, properties: { priority, access, protocol, direction: 'Inbound', sourceAddressPrefix: '*', sourcePortRange: '*', destinationAddressPrefix: '*', destinationPortRange: port } });
  // a body that is written out here fits, so no word of the list has changed, gone or come to it
  const wants = {
    wall: of({ securityRules: [rule('http', 100, 'Allow', 'Tcp', '80'), rule('https', 110, 'Allow', 'Tcp', '443'), rule('nothing-else', 4096, 'Deny', '*', '*')] }),
    net: of({ addressSpace: { addressPrefixes: ['10.20.0.0/24'] }, subnets: [{ name: 'world', properties: { addressPrefix: '10.20.0.0/24' } }] }),
    address: of({ publicIPAllocationMethod: 'Static', publicIPAddressVersion: 'IPv4', dnsSettings: { domainNameLabel: 'w0123456789abc' } }, { sku: { name: 'Standard' } }),
    card: of({
      enableAcceleratedNetworking: true, networkSecurityGroup: { id: net('networkSecurityGroups', 'world-firewall') },
      ipConfigurations: [{ name: 'world', properties: { subnet: { id: `${net('virtualNetworks', 'world-network')}/subnets/world` }, publicIPAddress: { id: net('publicIPAddresses', 'world-address') } } }],
    }),
  };
  for (const [k, body] of Object.entries(wants)) {
    assert.equal(misfit(body, shapeOf('PUT', p[k])), '', k);
    assert.equal(misfit({ ...body, more: 1 }, shapeOf('PUT', p[k])), 'body.more', k);
  }

  // what may differ, and how far: the first part of the name, the start-up text, the key of nobody
  const vm = shapeOf('PUT', p.vm).properties.osProfile;
  for (const [what, shape, good, bad] of [
    ['a name', shapeOf('PUT', p.address).properties.dnsSettings.domainNameLabel, ['a0123456789abc', 'zzzzzzzzzzzzzz'], ['', 'a', '0123456789abcd', 'a0123456789ab', 'a0123456789abcd', '-a0123456789abc', 'A0123456789abc', 'a0123456789ab.', 'a0123456789abc\n']],
    ['a start-up text', vm.customData, ['A'.repeat(100), `${'A'.repeat(98)}==`.padStart(200, 'B'), 'A'.repeat(87380)], ['', 'A'.repeat(99), 'A'.repeat(87383), `#${'A'.repeat(200)}`, `${'A'.repeat(200)}#`, `${'A'.repeat(200)}\n`, `${'A'.repeat(100)} ${'A'.repeat(100)}`]],
    ['a key', vm.linuxConfiguration.ssh.publicKeys[0].keyData, ['ssh-rsa AAAA', 'ssh-rsa AAA='], ['', 'ssh-rsa ', 'ssh-ed25519 AAAA', 'command="id" ssh-rsa AAAA', 'ssh-rsa AAAA me@home', 'ssh-rsa AAAA\nssh-rsa AAAA']],
    ['a script', shapeOf('POST', p.run).script, Object.keys(SCRIPTS).map((k) => ['#!/bin/bash', `# world/azure.mjs: ${k}`, 'x']), [
      [], ['#!/bin/bash'], ['#!/bin/sh', '# world/azure.mjs: state'], ['', '# world/azure.mjs: state'], ['#!/bin/bash', '# world/azure.mjs: state; id'], ['#!/bin/bash', 'id # world/azure.mjs: state'],
      ['#!/bin/bash', '# world/azure.mjs: x'], ['#!/bin/bash', '# world/azure.mjs: state', 5], { 0: '#!/bin/bash', 1: '# world/azure.mjs: state', every: () => true }, '#!/bin/bash',
    ]],
  ]) {
    for (const x of good) assert.equal(misfit(x, shape), '', `${what}: ${JSON.stringify(x).slice(0, 60)}`);
    for (const x of bad) assert.notEqual(misfit(x, shape), '', `${what}, wrong: ${JSON.stringify(x)?.slice(0, 60)}`);
  }

  // what is only read: these, whole, and nothing that begins, ends or is spelled a little otherwise
  const reads = (path) => calls.some((c) => c[0] === 'GET' && c[1].test(path));
  const metrics = `${p.metrics}&metricnames=Percentage%20CPU,A%20B&aggregation=average,total&interval=PT1H&timespan=2026-12-01T00:00:00Z/2026-12-02T00:00:00Z`;
  const operation = `/subscriptions/${SUB}/providers/Microsoft.Compute/locations/centralindia/operations/a-b?p=c&api-version=2025-04-01`;
  const first = '/subscriptions?api-version=2022-12-01';
  const good = [first, metrics, operation, operation.replace('Compute', 'Network').replace('operations/', 'operationResults/'), ...['group', 'vms', 'vm', 'look', 'disk', 'wall', 'net', 'address', 'card'].map((k) => p[k])];
  for (const path of good) {
    assert.ok(reads(path), path);
    // (the end of an operation's address is Azure's own, so only its characters are looked at)
    const more = path.includes('/locations/') ? [] : [`${path}&x=1`, path.replace('api-version=20', 'api-version=19')];
    for (const wrong of [`https://world.example${path}`, `x${path}`, `${path}\n`, `${path} x`, ...more]) assert.ok(!reads(wrong), wrong);
  }
  assert.equal(calls.filter((c) => c[0] === 'GET').length, 12);
  for (const path of [
    p.run, p.off, p.on, p.metrics, p.vm.replace('Microsoft.Compute', 'MicrosoftxCompute'), metrics.replace('Percentage%20CPU', 'a;b'), metrics.replace('average,total', 'average&$filter=a'), metrics.replace('PT1H', 'PT1H;'),
    operation.replace('/operations/', '/vmSizes/'), operation.replace('/operations/', '/operations'), operation.replace('centralindia', 'eastus'), operation.replace('a-b', 'a..b'), operation.replace('a-b', 'a%2E%2Eb'), `${operation.replace(/\?.*/, '')}?${'a'.repeat(8000)}`,
  ]) assert.ok(!reads(path), path);
  // and another group is another list
  assert.ok(!callsOf(SUB, 'other').some((c) => c[1].test(p.vm)));
  assert.ok(callsOf(SUB, 'other').some((c) => c[1].test(placesOf(SUB, 'other').vm)));
});

test('a shape is exactly a shape: nothing more, nothing less, and nothing that only looks like it', () => {
  const shape = { a: /^x+$/, b: [1, { c: true }], d: null, e: (v) => v === 'yes', f: 'text' };
  const good = () => ({ a: 'xx', b: [1, { c: true }], d: null, e: 'yes', f: 'text' });
  assert.equal(misfit(good(), shape), '');
  for (const [at, change] of [
    ['body.a', (v) => (v.a = ['xx'])], ['body.a', (v) => (v.a = 'y')], ['body.a', (v) => delete v.a], ['body.b', (v) => (v.b = { 0: 1, 1: { c: true } })], ['body.b.0', (v) => (v.b[0] = '1')], ['body.b.1.c', (v) => (v.b[1].c = 1)], ['body.b.1.x', (v) => (v.b[1].x = undefined)],
    ['body.b.2', (v) => v.b.push(1)], ['body.b.1', (v) => v.b.pop()], ['body.b.1', (v) => (v.b[1] = null)], ['body.d', (v) => (v.d = 0)], ['body.d', (v) => delete v.d], ['body.e', (v) => (v.e = 'no')], ['body.f', (v) => (v.f = ['text'])], ['body.g', (v) => (v.g = 1)],
    ['body.toString', (v) => (v.toString = 'text')],
  ]) {
    const v = good();
    change(v);
    assert.equal(misfit(v, shape), at, at);
  }
  for (const v of [undefined, null, 'text', [], 5]) assert.notEqual(misfit(v, shape), '');
  assert.equal(misfit([1], { 0: 1 }), 'body');
});

test('the one way out: what is asked again and what never, and no answer leads to another place', async (t) => {
  const seen = [];
  const slept = [];
  let answers = [];
  const server = createServer((req, res) => {
    seen.push(`${req.method} ${req.url} ${req.headers.authorization}`);
    res.writeHead(...(answers.shift() ?? [200])).end('{}');
  });
  await new Promise((ready) => server.listen(0, '127.0.0.1', ready));
  t.after(() => server.close());
  const api = `http://127.0.0.1:${server.address().port}`;
  const send = clientOf({ api, calls: [['GET', /^\/a$/], ['PUT', /^\/a$/, { x: 1 }], ['DELETE', /^\/a$/]], headers: async (asked) => ({ authorization: `login-${asked}` }), sleep: async (ms) => slept.push(ms), now: () => 0 });
  const go = async (method, ...list) => {
    seen.length = 0;
    slept.length = 0;
    answers = list;
    return send(method, '/a', method === 'PUT' ? { x: 1 } : undefined).then((r) => r.status, (e) => e.message);
  };
  // what only reads: again when the provider has trouble, five times and no more
  assert.equal(await go('GET', [500], [503], [200]), 200);
  assert.deepEqual(slept, [2000, 4000]);
  assert.match(await go('GET', [500], [500], [500], [500], [500], [200]), /HTTP 500/);
  assert.equal(seen.length, 5);
  // what changes something: once, whatever comes back (it may have been done); a pause is another thing
  for (const method of ['PUT', 'DELETE']) {
    assert.match(await go(method, [500], [200]), /HTTP 500/);
    assert.equal(seen.length, 1);
    assert.equal(await go(method, [429, { 'retry-after': '7' }], [429], [429, { 'retry-after': '99999' }], [200]), 200);
    assert.deepEqual(slept, [7000, 30000, 300000]);
  }
  // a login that ran out: one more, with a new one
  assert.equal(await go('GET', [401], [200]), 200);
  assert.deepEqual(seen, ['GET /a login-0', 'GET /a login-1']);
  assert.match(await go('PUT', [401], [401], [200]), /HTTP 401/);
  assert.equal(seen.length, 2);
  // the login goes to no address that an answer names
  for (const method of ['GET', 'PUT']) {
    assert.match(await go(method, ...Array(5).fill([307, { location: `${api}/elsewhere` }])), /no answer/);
    assert.ok(!seen.some((s) => s.includes('elsewhere')), seen.join());
  }
  assert.equal(seen.length, 1);
});

test('a body with a secret in it is refused before it leaves', async () => {
  const calls = [['POST', /^\/a$/, { x: /./ }]];
  const send = clientOf({ api: 'http://127.0.0.1:9', calls, headers: async () => assert.fail('it left'), sleep: async () => {}, leaks: (text) => (text.includes('the-gate') ? '<gate>' : '') });
  await assert.rejects(send('POST', '/a', { x: 'say the-gate' }), (e) => /refused here/.test(e.message) && !e.message.includes('the-gate'));
});

// ------------------------------------------------------------ the whole way

test('plan, and up without --go: what would be sent, and nothing that changes anything', async (t) => {
  const d = await desk(t);
  for (const argv of [['plan', 'main'], ['up', 'main'], ['plan', 'main', '--go']]) {
    const r = await d.tool(...argv);
    assert.equal(r.code, 0, r.text);
    for (const what of ['world-firewall', 'world-network', 'world-address', 'world-card', 'world-machine']) assert.match(r.text, new RegExp(`^WOULD SEND {2}PUT wolf-world/\\w+/${what}$`, 'm'));
    assert.match(r.text, /Standard_D2als_v7, or if the account can not have it Standard_D2als_v6/);
    assert.match(r.text, /PRICE .* 4\.83 rupees an hour .*584 a month/);
    // (and what no list of machines says: a disk's every read and write is counted, up to 86,800 an hour)
    assert.match(r.text, /Besides: .*at most 1\.61 an hour.*after 100 GB in a month.*about 11 for each GB.*tax/);
    assert.match(r.text, /nothing was sent that changes anything/);
    assert.equal(r.kept, null);
  }
  assert.deepEqual(d.changes(), []);
  assert.deepEqual(d.scripts(), []);
  assert.equal(d.asked.length, 0);
});

test('up: the firewall first, the machine as it should be, its own gate, and the checks from inside and outside', async (t) => {
  const d = await desk(t);
  const r = await d.tool('up', 'main', '--go');
  assert.equal(r.code, 0, r.text);
  assert.deepEqual(d.changes(), ['PUT world-firewall', 'PUT world-network', 'PUT world-address', 'PUT world-card', 'PUT world-machine']);
  assert.match(r.text, /OK {10}the machine: Standard_D2als_v7/);
  assert.match(r.text, /3 Docker, its packages\n/);
  assert.match(r.text, /PASS {2}the world answers/);
  assert.match(r.text, /THE WORLD IS UP/);
  // the login is a Basic header and not a word in the text (only the application's id is)
  const login = d.calls.find((c) => c.method === 'LOGIN');
  assert.equal(login.authorization, `Basic ${Buffer.from(`${APP}:${encodeURIComponent(WORD)}`).toString('base64')}`);
  assert.deepEqual(login.form, { grant_type: 'client_credentials', scope: 'https://management.azure.com/.default', client_id: APP });
  // the machine made its gate, and it came here sealed: into a file for this user only
  assert.match(d.env('GATE'), /^[a-z0-9]{32}$/);
  assert.equal(r.kept.gate, d.env('GATE'));
  assert.equal(r.kept.host, d.env('HOST'));
  assert.match(r.kept.host, /^w[a-z0-9]{13}\.centralindia\.cloudapp\.azure\.com$/);
  assert.doesNotMatch(r.kept.host, /wolf|arena|world/);
  assert.deepEqual([r.kept.provider, r.kept.commit, r.kept.url], ['azure', COMMIT, `https://${r.kept.host}/${r.kept.gate}`]);
  assert.equal((statSync(d.file).mode & 0o777).toString(8), '600');
  assert.deepEqual(d.asked, [{ url: r.kept.url, look: false }]);
  assert.equal(d.env('REPO'), 'https://github.com/an-owner/a-game.git');
  // two machines never have the same key or name
  const e = await desk(t);
  await e.tool('up', 'main', '--go');
  const key = (x) => x.calls.find((c) => c.method === 'PUT' && c.path.endsWith('/world-machine')).body.properties.osProfile.linuxConfiguration.ssh.publicKeys[0].keyData;
  assert.notEqual(key(d), key(e));
  const fingerprint = spawnSync('ssh-keygen', ['-l', '-f', '-'], { input: `${key(d)}\n`, encoding: 'utf8' });
  if (!fingerprint.error) assert.match(fingerprint.stdout, /^2048 SHA256:.*\(RSA\)$/m, 'a key as SSH knows it');
  assert.notEqual(d.env('HOST'), e.env('HOST'));
});

test('through a proxy that puts the login in, the tool itself has only a dummy', async (t) => {
  const d = await desk(t, { proxy: true }, { env: {} });
  const r = await d.tool('plan', 'main');
  assert.equal(r.code, 0, r.text);
  const login = d.calls.find((c) => c.method === 'LOGIN');
  assert.equal(Buffer.from(login.authorization.slice(6), 'base64').toString(), 'put-in-by-the-proxy:put-in-by-the-proxy');
  assert.deepEqual(Object.keys(login.form).sort(), ['grant_type', 'scope']);
});

test('up again: nothing is made twice, whatever is missing is made, and a world that is good is only checked', async (t) => {
  const d = await up(t);
  const r = await d.tool('up', 'main', '--go');
  assert.equal(r.code, 0, r.text);
  assert.deepEqual(d.changes(), []);
  assert.match(r.text, /runs on c0ffee000000 already/);
  // broken off after the address: the rest is made, the address stays the same one
  const e = await desk(t, { faults: { fail: /world-card/ } });
  assert.equal((await e.tool('up', 'main', '--go')).code, 1);
  const name = e.calls.find((c) => c.path.endsWith('/world-address') && c.method === 'PUT').body.properties.dnsSettings.domainNameLabel;
  e.faults.fail = null;
  e.calls.length = 0;
  for (const path of ['/providers/Microsoft.Network/networkInterfaces/world-card']) e.things.delete(`${e.RG}${path}`.toLowerCase());
  const again = await e.tool('up', 'main', '--go');
  assert.equal(again.code, 0, again.text);
  assert.deepEqual(e.changes(), ['PUT world-card', 'PUT world-machine']);
  assert.equal(again.kept.host.split('.')[0], name);
});

test('v7 refused (not for this account, not in this region, or no quota): v6, and it says which and why', async (t) => {
  for (const [why, words] of [['size', /Standard_D2als_v7: this account can not have this size/], ['absent', /Standard_D2als_v7: Central India has no machines of this size \(InvalidParameter\)/], ['quota', /Standard_D2als_v7: the account's limit .* is too low: "standardDalsv7Family", limit 0, wanted 2\./]]) {
    const d = await desk(t, { faults: { refuse: { [V7]: why } } });
    const r = await d.tool('up', 'main', '--go');
    assert.equal(r.code, 0, r.text);
    assert.match(r.text, words);
    assert.match(r.text, /OK {10}the machine: Standard_D2als_v6/);
    assert.equal(d.vm().properties.hardwareProfile.vmSize, V6);
    assert.deepEqual(d.changes().slice(-2), ['PUT world-machine', 'PUT world-machine']);
  }
});

test('no free v7 in the region (said only after it was begun): away with it, card and all, and then v6', async (t) => {
  const d = await desk(t, { faults: { refuse: { [V7]: 'allocation' } } });
  const r = await d.tool('up', 'main', '--go');
  assert.equal(r.code, 0, r.text);
  assert.match(r.text, /Standard_D2als_v7: the region has no free machine of this size/);
  assert.deepEqual(d.changes().slice(-4), ['PUT world-machine', 'DELETE world-machine', 'PUT world-card', 'PUT world-machine']);
  assert.equal(d.vm().properties.hardwareProfile.vmSize, V6);
});

test('quota 0 for both: where the owner asks for it, no machine, and down leaves nothing', async (t) => {
  const d = await desk(t, { faults: { refuse: { [V7]: 'quota', [V6]: 'quota' } } });
  const r = await d.tool('up', 'main', '--go');
  assert.equal(r.code, 1);
  assert.match(r.text, /Quotas.*Compute.*Central India.*New Quota Request/);
  assert.match(r.text, /STOPPED .*limits have to be raised first/);
  assert.equal(d.vm(), undefined);
  assert.equal((await d.tool('down', '--go')).code, 0);
  assert.equal(d.things.size, 0);
  // one size asked for by name: only that one is tried
  d.calls.length = 0;
  await d.tool('up', 'main', '--size', 'Standard_F1als_v7', '--go');
  assert.equal(d.vm().properties.hardwareProfile.vmSize, 'Standard_F1als_v7');
});

test('the free account: it says that the card is not charged, and when it is too small that only an upgrade helps', async (t) => {
  const d = await desk(t, { free: true });
  assert.match((await d.tool('plan', 'main')).text, /ACCOUNT {5}still the free one: .*the card is not charged/);
  assert.equal((await d.tool('up', 'main', '--go')).code, 0);
  assert.match((await d.tool('status')).text, /ACCOUNT {5}still the free one/);
  // too few cores, or a size that it can not have: no word of asking for more cores, which a free account never gets
  for (const why of ['quota', 'size']) {
    const small = await desk(t, { free: true, faults: { refuse: { [V7]: why, [V6]: why } } });
    const r = await small.tool('up', 'main', '--go');
    assert.equal(r.code, 1);
    assert.match(r.text, /STOPPED .*no machine: the free account is too small for it.*nothing was charged.*"Upgrade subscription".*ask the owner first.*limits=yes mails=yes/is);
    assert.doesNotMatch(r.text, /New Quota Request|Another one with --size/);
    assert.equal(small.vm(), undefined);
  }
  const shut = await desk(t, { free: true, faults: { refuse: { [V7]: 'region' } } });
  assert.match((await shut.tool('up', 'main', '--go')).text, /Central India takes nothing new from the free account.*"Allowed resource deployment regions".*"Upgrade subscription"/);
  // the credit or its 30 days are over
  const over = await desk(t, { subscriptions: [{ subscriptionId: SUB, state: 'Disabled', subscriptionPolicies: { spendingLimit: 'On' } }] });
  assert.match((await over.tool('status')).text, /free credit or its 30 days are over.*nothing was charged.*"Upgrade subscription"/is);
  // and one that pays says so too
  const paid = await desk(t);
  assert.match((await paid.tool('plan', 'main')).text, /ACCOUNT {5}pay as you go: what is used is paid for/);
});

test('a subscription that Azure has switched off: it can be looked at and taken away, and nothing else', async (t) => {
  const subscriptions = [{ subscriptionId: SUB, state: 'Enabled', subscriptionPolicies: { spendingLimit: 'On' } }];
  const d = await up(t, { subscriptions });
  // a payment is late: everything goes on there, the price too, so all of it can be done
  subscriptions[0].state = 'PastDue';
  assert.equal((await d.tool('sleep', '--go')).code, 0);
  assert.equal((await d.tool('wake', '--go')).code, 0);
  d.calls.length = 0;
  // the credit or its 30 days are over
  for (const state of ['Disabled', 'Warned']) {
    subscriptions[0].state = state;
    for (const argv of [['up', 'main', '--go'], ['update', 'next', '--go'], ['wake', '--go'], ['sleep', '--go'], ['logs'], ['health'], ['metrics'], ['firewall', '--go']]) {
      const r = await d.tool(...argv);
      assert.equal(r.code, 1);
      assert.match(r.text, /STOPPED .*free credit or its 30 days are over.*nothing was charged.*down --go.*"Upgrade subscription"/is);
    }
  }
  assert.deepEqual(d.calls.filter((c) => !['LOGIN', 'GET'].includes(c.method)), []);
  const s = await d.tool('status');
  assert.equal(s.code, 1);
  assert.match(s.text, /ATTENTION .*free credit or its 30 days are over[^]*Standard_D2als_v7, centralindia/i);
  const r = await d.tool('down', '--go');
  assert.equal(r.code, 0, r.text);
  assert.match(r.text, /NOTHING OF THE WORLD IS LEFT/);
  assert.equal(d.vm(), undefined);
  // one that pays: other words, and the same way out
  const paid = [{ subscriptionId: SUB, state: 'Enabled', subscriptionPolicies: { spendingLimit: 'Off' } }];
  const p = await up(t, { subscriptions: paid });
  paid[0].state = 'Disabled';
  assert.match((await p.tool('update', 'next', '--go')).text, /STOPPED .*the subscription is "Disabled".*down --go/);
  assert.equal((await p.tool('down', '--go')).code, 0);
});

test('what Azure refuses, in plain words, and nothing more is tried', async (t) => {
  for (const [fault, words] of [['region', /Central India takes nothing new from this account.*Help \+ support/], ['policy', /the fence that azure_setup\.sh put round/]]) {
    const d = await desk(t, { faults: { refuse: { [V7]: fault } } });
    const r = await d.tool('up', 'main', '--go');
    assert.equal(r.code, 1);
    assert.match(r.text, words);
    assert.equal(d.changes().filter((c) => c === 'PUT world-machine').length, 1);
  }
  const d = await desk(t, { faults: { denied: /PUT .*networkSecurityGroups/ } });
  const r = await d.tool('up', 'main', '--go');
  assert.equal(r.code, 1);
  assert.match(r.text, /the key has no right for Microsoft\.Network\/networkSecurityGroups\/write: .*setup text once more/);
  for (const [answer, kind, words] of [
    [{ error: { code: 'MissingSubscriptionRegistration', message: 'x' } }, 'setup', /not switched on/], [{ error: { code: 'QuotaExceeded', message: 'Maximum allowed: 4, Current in use: 4, Additional requested: 2.' } }, 'quota', /limit 4/],
    [{ error: { code: 'ReadOnlyDisabledSubscription', message: 'x' } }, 'account', /switched off/], [{ error: { code: 'DeploymentFailed', details: [{ code: 'SkuNotAvailable', message: 'x' }] } }, 'size', /SkuNotAvailable/], [null, 'other', /says no/],
    // (the page of the error codes writes this one with a big C, the others with a small one)
    [{ error: { code: 'OverConstrainedAllocationRequest', message: 'x' } }, 'size', /no free machine/], [{ error: { code: 'OverconstrainedZonalAllocationRequest', message: 'x' } }, 'size', /no free machine/],
    [{ error: { code: 'InvalidParameter', target: 'vmSize', message: 'The value Standard_D2als_v7 provided for the VM size is not valid. The valid sizes in the current region are: Standard_B2als_v2.' } }, 'size', /no machines of this size/],
    [{ error: { code: 'InvalidParameter', message: 'Required parameter \'osProfile\' is missing (null).' } }, 'other', /osProfile/],
  ]) {
    const w = wrongOf(400, answer);
    assert.equal(w.kind, kind);
    assert.match(w.text, words);
  }
});

test('the login: every way it can be wrong, in words of ours only', async (t) => {
  for (const [code, words] of [[7000215, /secret is wrong/], [7000222, /secret is out of date/], [700016, /no such application/], [90002, /no such directory/], [900144, /AZURE_CLIENT_ID/], [12345, /AADSTS12345/]]) {
    const d = await desk(t, { faults: { login: code } });
    const r = await d.tool('status');
    assert.equal(r.code, 1);
    assert.match(r.text, words);
    assert.doesNotMatch(r.text, /words with an id/);
    assert.equal(d.calls.length, 1);
  }
  const none = await desk(t, {}, { env: { AZURE_TENANT_ID: '' } });
  assert.match((await none.tool('status')).text, /AZURE_TENANT_ID is missing/);
  assert.equal(none.calls.length, 0);
});

test('a login that runs out during a long wait is renewed, and a pause that Azure asks for is kept', async (t) => {
  const d = await desk(t, { faults: { rate: 2, slow: 5000 } });
  const r = await d.tool('plan', 'main');
  assert.equal(r.code, 0, r.text);
  assert.equal(r.text.match(/asks for a pause: 17 s/g).length, 2);
  assert.deepEqual(d.clock.slept, [17000, 17000]);
  d.faults.slow = 1100;
  await d.tool('up', 'main', '--go');
  assert.ok(d.calls.filter((c) => c.method === 'LOGIN').length > 2);
  assert.ok(!d.calls.some((c) => c.status === 401));
});

test('a slow operation is waited for as Azure asks, one that fails or never ends is said', async (t) => {
  const d = await desk(t, { faults: { slow: 600 } });
  const r = await d.tool('up', 'main', '--go');
  assert.equal(r.code, 0, r.text);
  assert.ok(d.clock.slept.filter((ms) => ms === 10000).length > 50, 'Retry-After: 10');
  const bad = await desk(t, { faults: { fail: /world-network/ } });
  const f = await bad.tool('up', 'main', '--go');
  assert.equal(f.code, 1);
  assert.match(f.text, /STOPPED .*the network: Azure says: An error occurred\. \(InternalServerError\)/);
  assert.deepEqual(bad.changes(), ['PUT world-firewall', 'PUT world-network']);
  const never = await desk(t, { faults: { stuck: /world-machine/ } });
  const n = await never.tool('up', 'main', '--go');
  assert.equal(n.code, 1);
  assert.match(n.text, /the machine: not done after 20 minutes; nothing was undone/);
});

test('only where its own machine is the only one, in its own region, in a group that is there', async (t) => {
  const mine = { 'made-by': 'world-azure' };
  for (const [name, tags] of [['other', {}], ['world-machine', {}], ['second', mine]]) {
    const d = await desk(t);
    d.put(`/providers/Microsoft.Compute/virtualMachines/${name}`, { tags, properties: { provisioningState: 'Succeeded', hardwareProfile: { vmSize: V7 }, instanceView: { statuses: [{ code: 'PowerState/running' }] } } });
    for (const argv of [['up', 'main', '--go'], ['down', '--go'], ['sleep', '--go'], ['status']]) {
      const r = await d.tool(...argv);
      assert.equal(r.code, 1);
      assert.match(r.text, /that this tool did not make/);
    }
    assert.deepEqual(d.changes(), []);
  }
  const taken = await desk(t);
  taken.put('/providers/Microsoft.Network/networkSecurityGroups/world-firewall', { tags: {}, properties: { securityRules: [] } });
  assert.match((await taken.tool('up', 'main', '--go')).text, /the firewall: something of this name is there that this tool did not make/);
  assert.deepEqual(taken.changes(), []);
  const far = await desk(t, { region: 'eastus' });
  assert.match((await far.tool('up', 'main', '--go')).text, /the resource group is in eastus/);
  const none = await desk(t);
  assert.match((await none.tool('up', 'main', '--group', 'other', '--go')).text, /there is no such resource group: the owner's setup text makes it/);
  assert.deepEqual([...far.changes(), ...none.changes()], []);
  // the account: none, asleep, or more than one
  const s = (id, state = 'Enabled') => ({ subscriptionId: id, state });
  for (const [subscriptions, words] of [[[], /sees no subscription/], [[s(SUB, 'Disabled')], /subscription is "Disabled"/], [[s(SUB), s(TENANT)], /sees 2 subscriptions/]]) {
    assert.match((await (await desk(t, { subscriptions })).tool('status')).text, words);
  }
  // (and one that is wanted by its id but not seen is not "switched off")
  const wrong = await desk(t, { free: true }, { env: { AZURE_CLIENT_ID: APP, AZURE_CLIENT_SECRET: WORD, AZURE_SUBSCRIPTION_ID: TENANT } });
  assert.match((await wrong.tool('status')).text, /STOPPED .*does not see the subscription .*AZURE_SUBSCRIPTION_ID/);
  const two = await desk(t, { subscriptions: [s(TENANT), s(SUB)] }, { env: { AZURE_CLIENT_ID: APP, AZURE_CLIENT_SECRET: WORD, AZURE_SUBSCRIPTION_ID: SUB } });
  assert.equal((await two.tool('plan', 'main')).code, 0);
});

test('a name that somebody has already: another one', async (t) => {
  const d = await desk(t, { faults: { taken: 2 } });
  assert.equal((await d.tool('up', 'main', '--go')).code, 0);
  const names = d.calls.filter((c) => c.path.endsWith('/world-address') && c.method === 'PUT').map((c) => c.body.properties.dnsSettings.domainNameLabel);
  assert.equal(new Set(names).size, 3);
});

// ------------------------------------------------------------ the machine

test('a machine that can not set itself up at once goes on by itself; one that never can is said, with its own words', async (t) => {
  const d = await desk(t, { faults: { setup: 2, busy: 2, mute: 1 } });
  const r = await d.tool('up', 'main', '--go');
  assert.equal(r.code, 0, r.text);
  assert.match(r.text, /FAILED at: 3 Docker, its packages\n/);
  assert.match(r.text, /no answer this time: .*VMAgentStatusCommunicationError/);
  const never = await desk(t, { faults: { setup: 99 } });
  const n = await never.tool('up', 'main', '--go');
  assert.equal(n.code, 1);
  assert.match(n.text, /Could not get lock[^]*STOPPED .*can not set itself up/);
  const deaf = await desk(t, { faults: { never: true } });
  const f = await deaf.tool('up', 'main', '--go');
  assert.equal(f.code, 1);
  assert.match(f.text, /status: error[^]*STOPPED .*start-up text has not begun/);
  const mute = await desk(t, { faults: { mute: 99 } });
  assert.match((await mute.tool('up', 'main', '--go')).text, /STOPPED .*VMAgentStatusCommunicationError/);
});

test('a part that does not come up, and a world that is good there but not from here', async (t) => {
  const d = await desk(t, { faults: { bad: 'front' } });
  const r = await d.tool('up', 'main', '--go');
  assert.equal(r.code, 1);
  assert.match(r.text, /NOT GOOD {4}front, check\n.*update c0ffee000000 --name sslip --go\)\n {12}front says:\n {3}an error about <machine's name> at <address> and <gate>\n {12}world says:/);
  assert.equal(r.kept.gate, d.env('GATE'), 'the address is kept all the same');
  assert.equal(r.kept.good, undefined, 'and this commit is not the one to go back to');
  // (when the machine does not even give its last lines, what is not well is said all the same)
  const m = await desk(t, { faults: { bad: 'front', mute: 'logs' } });
  assert.match((await m.tool('up', 'main', '--go')).text, /front says:\n {3}\(no answer this time: [^\n]*\)\n[^]*STOPPED {5}the world is not good yet/);
  const e = await desk(t, {}, { outside: () => false });
  const f = await e.tool('up', 'main', '--go');
  assert.equal(f.code, 1);
  assert.match(f.text, /good on the machine itself, but not from here/);
  assert.doesNotMatch(f.text, /says:/);
});

test('a certificate that is long in coming: what the front says about it is shown while one waits', async (t) => {
  const d = await desk(t, { faults: { waits: 400 } });
  const r = await d.tool('up', 'main', '--go');
  assert.equal(r.code, 0, r.text);
  assert.match(r.text, /world healthy, match healthy, front healthy, check running\n {3}the check still waits[^\n]*certificate[^\n]*front says:\n {3}an error about/);
  assert.equal(r.text.split('still waits').length, 2, 'once');
});

test('a part that ends again after each start: said within minutes, with its own last lines and the way back', async (t) => {
  for (const [part, why] of [['npm', /npm does not get through: does the machine reach the package registry/], ['front', /front ends again after each start/], ['code', /code does not get through: is the commit pushed/]]) {
    const d = await desk(t, { faults: { ends: part } });
    const from = d.clock.now();
    const r = await d.tool('up', 'main', '--go');
    assert.equal(r.code, 1, part);
    assert.match(r.text, /\n {3}an older line 0\n(?: {3}an older line \d\n){8} {3}this is why, <gate>\nSTOPPED/, 'the reason is first in what Node says when it ends');
    assert.match(r.text, why);
    assert.doesNotMatch(r.text, /brings back/);
    assert.ok(d.clock.now() - from < 10 * 60000, `${part}: not half an hour of waiting`);
    assert.equal(r.kept.gate, d.env('GATE'));
    if (part !== 'code') continue;
    // it may mend itself, or the same command begins anew
    d.faults.ends = undefined;
    assert.equal((await d.tool('up', 'main', '--go')).code, 0);
  }
  // what fetches may get through late, at its second or third try
  for (const part of ['code', 'npm']) assert.equal((await (await desk(t, { faults: { ends: part, mends: 200 } })).tool('up', 'main', '--go')).code, 0, part);
  const d = await up(t);
  d.faults.ends = 'world';
  assert.match((await d.tool('update', 'next', '--go')).text, /STOPPED {5}world ends again[^\n]*update c0ffee000000 --go brings back what ran before/);
  d.faults.ends = undefined;
  assert.equal((await d.tool('update', 'main', '--go')).code, 0);
  assert.equal(d.env('COMMIT'), COMMIT);
});

test('a commit that is not pushed is refused before anything is sent, unless it is asked for', async (t) => {
  const repository = (args) => (args[0] === 'branch' ? '' : git(args));
  const d = await desk(t, {}, { repository });
  const r = await d.tool('up', 'main', '--go');
  assert.equal(r.code, 1);
  assert.match(r.text, /no branch of origin has this commit[^\n]*Push it[^\n]*--unpushed/);
  assert.equal(r.count, 0, 'not even a login');
  const p = await d.tool('plan', 'main');
  assert.equal(p.code, 0, p.text);
  assert.match(p.text, /NOTE {8}no branch of origin has this commit/);
  assert.equal((await d.tool('up', 'main', '--go', '--unpushed')).code, 0);
  assert.equal((await d.tool('update', 'next', '--go')).code, 1);
  assert.equal(d.env('COMMIT'), COMMIT, 'the world that runs is left as it is');
});

test('an answer that is no JSON ends in one plain line', async (t) => {
  for (const odd of [/^GET \/subscriptions$/, /^GET .*\/wolf-world$/, /^GET .*\/virtualMachines$/, /^GET .*\/world-address$/]) {
    const d = await desk(t, { faults: { odd } });
    const r = await d.tool('up', 'main', '--go');
    assert.equal(r.code, 1);
    assert.match(r.text, /STOPPED {5}GET [^\n]*: an answer that does not read[^\n]*$/);
    assert.ok(!r.text.includes('sign in'));
  }
});

test('update: the new commit with its compose text and its setup, the gate and the accounts as they were', async (t) => {
  const d = await up(t);
  const gate = d.env('GATE');
  const plan = await d.tool('update', 'next');
  assert.equal(plan.code, 0, plan.text);
  assert.match(plan.text, /WOULD SEND {2}POST wolf-world\/virtualMachines\/world-machine\/runCommand\n.*commit beef00000000 in the place of c0ffee000000/);
  assert.deepEqual(d.scripts(), ['state']);
  assert.equal(d.env('COMMIT'), COMMIT);
  const r = await d.tool('update', 'next', '--go');
  assert.equal(r.code, 0, r.text);
  const m = d.vm().machine;
  assert.equal(d.env('COMMIT'), NEXT);
  assert.equal(d.env('GATE'), gate);
  assert.equal(m.read('/opt/world/compose.yaml'), `${COMPOSE}# next\n`);
  assert.equal(m.read('/opt/world/setup.sh'), setupText('azure'));
  assert.deepEqual(['/opt/world/world.env', '/opt/world/compose.yaml', '/opt/world/setup.sh'].map(m.mode), ['600', '600', '700']);
  assert.match(r.text, /the database is the one from before \(2 accounts\)/);
  assert.equal(r.kept.commit, NEXT);
  assert.deepEqual(d.changes(), []);
  // a database that is not the one from before is said
  d.faults.empty = true;
  const lost = await d.tool('update', 'main', '--go');
  assert.match(lost.text, /ATTENTION {3}the database is a NEW one/);
});

test('update to another name, and with an e-mail address for a second authority (never shown)', async (t) => {
  const d = await up(t);
  const mail = 'someone@example.test';
  const r = await d.tool('update', 'main', '--name', 'sslip', '--mail', mail, '--go');
  assert.equal(r.code, 0, r.text);
  assert.equal(d.env('HOST'), `${IP.replaceAll('.', '-')}.sslip.io`);
  assert.equal(d.env('CERTS'), `email ${mail}`);
  assert.equal(r.kept.host, d.env('HOST'));
  assert.ok(!r.text.includes(mail));
  assert.match(r.text, /another address than the one that was kept here: the test app has to be built again/);
  await d.tool('update', 'main', '--name', 'azure', '--mail', 'other@example.test', '--go');
  assert.match(d.env('HOST'), /\.cloudapp\.azure\.com$/);
  assert.equal(d.vm().machine.read('/opt/world/world.env').match(/^CERTS=/gm).length, 1);
  const first = await desk(t);
  await first.tool('up', 'main', '--name', 'sslip', '--mail', mail, '--go');
  assert.equal(first.env('HOST'), `${IP.replaceAll('.', '-')}.sslip.io`);
  assert.equal(first.env('CERTS'), `email ${mail}`);
});

test('--fill and --gun: the scripted players and the dealt gun for as long as they are asked for, on a commit that runs already too', async (t) => {
  const d = await up(t);
  const has = () => d.env('COMMIT') && d.vm().machine.read('/opt/world/world.env').split('\n').filter((l) => /^(?:COMPOSE_PROFILES|DUEL_GUN)=/.test(l));
  assert.deepEqual(has(), []);
  assert.doesNotMatch((await d.tool('status')).text, /fill/);
  const plan = await d.tool('update', 'main', '--fill', '--gun', 'deal');
  assert.match(plan.text, /WOULD SEND {2}POST wolf-world\/virtualMachines\/world-machine\/runCommand\n.*\n.*the scripted players start; DUEL_GUN=deal\n/);
  const r = await d.tool('update', 'main', '--fill', '--gun', 'deal', '--go');
  assert.equal(r.code, 0, r.text);
  assert.deepEqual(has(), ['COMPOSE_PROFILES=fill', 'DUEL_GUN=deal']);
  assert.match(r.text, /^COMPANY {5}six scripted players search a 4 V 4 there now/m);
  assert.match(r.text, /^THE GUN {5}of a quick 1 V 1: the server deals it/m);
  const s = await d.tool('status');
  assert.equal(s.code, 0, s.text);
  assert.match(s.text, /^ {3}fill {3}running /m);
  assert.equal((await d.tool('logs', 'fill')).code, 0);
  // the same words again change nothing, others do
  assert.match((await d.tool('up', 'main', '--fill', '--gun', 'deal', '--go')).text, /runs on c0ffee000000 already/);
  assert.equal((await d.tool('update', 'main', '--fill', '--go')).code, 0);
  assert.deepEqual(has(), ['COMPOSE_PROFILES=fill']);
  // without the word they are gone, on the same commit and on another one
  const gone = await d.tool('update', 'main', '--go');
  assert.equal(gone.code, 0, gone.text);
  assert.doesNotMatch(gone.text, /already|COMPANY|THE GUN/);
  assert.match(gone.text, /the scripted players go/);
  assert.deepEqual(has(), []);
  assert.doesNotMatch((await d.tool('status')).text, /fill/);
  await d.tool('update', 'main', '--fill', '--gun', 'pick', '--go');
  assert.deepEqual(has(), ['COMPOSE_PROFILES=fill', 'DUEL_GUN=pick']);
  assert.equal((await d.tool('update', 'next', '--go')).code, 0);
  assert.deepEqual([has(), d.env('COMMIT')], [[], NEXT]);
  // asked for while the machine is still at work on that commit: it is waited for, and what was not taken is said
  const m = d.vm().machine;
  Object.assign(m, { begun: d.clock.at, again: true, up: null });
  writeFileSync(join(m.root, STATE), '7 the images\n');
  const early = await d.tool('up', 'next', '--fill', '--go');
  assert.equal(early.code, 0, early.text);
  assert.match(early.text, /^NOTE {8}the machine was still at work, so --fill and --gun were not taken: the same command once more$/m);
  assert.doesNotMatch(early.text, /COMPANY/);
  // a new machine has them from its first start
  const first = await desk(t);
  assert.equal((await first.tool('up', 'main', '--fill', '--gun', 'deal', '--go')).code, 0);
  assert.deepEqual([first.env('COMPOSE_PROFILES'), first.env('DUEL_GUN')], ['fill', 'deal']);
  assert.match((await first.tool('status')).text, /^ {3}fill {3}running /m);
  // a commit from before they were there, and words that make no sense: said before anything is sent
  const old = await desk(t, {}, { repository: (args) => (args[0] === 'show' ? 'services:\n' : git(args)) });
  assert.match((await old.tool('up', 'main', '--fill', '--go')).text, /no scripted players in its world\/compose\.yaml/);
  assert.match((await old.tool('up', 'main', '--gun', 'deal', '--go')).text, /does not hand DUEL_GUN on/);
  for (const argv of [['up', 'main', '--gun', 'strong'], ['up', 'main', '--gun'], ['status', '--fill'], ['down', '--gun', 'deal']]) assert.equal((await old.tool(...argv)).code, 2, argv.join(' '));
  assert.deepEqual(old.changes(), []);
});

test('an update that the machine can not take changes nothing there', async (t) => {
  const d = await up(t);
  const m = d.vm().machine;
  const before = m.read('/opt/world/world.env');
  writeFileSync(join(m.root, 'bin/gunzip'), '#!/bin/bash\necho no space left >&2\nexit 1\n', { mode: 0o755 });
  const r = await d.tool('update', 'next', '--go');
  assert.equal(r.code, 1);
  assert.match(r.text, /no space left\nSTOPPED .*did not take the update; it runs on as before/);
  assert.equal(m.read('/opt/world/world.env'), before);
  assert.equal(m.read('/opt/world/compose.yaml'), COMPOSE);
});

test('status, logs, health, metrics', async (t) => {
  const d = await up(t);
  const s = await d.tool('status');
  assert.equal(s.code, 0, s.text);
  assert.match(s.text, /Standard_D2als_v7, centralindia, running\n {3}setup {2}done c0ffee0+\n[^]*world +running +healthy/);
  assert.match(s.text, /the database: from 2026-12-22 09:10 UTC; at the last start 2 accounts, 3 matches/);
  // (the world writes the counts down again when they changed)
  d.faults.played = 4;
  assert.match((await d.tool('status')).text, /the database: from 2026-12-22 09:10 UTC; now 2 accounts, 4 matches/);
  const l = await d.tool('logs', 'front');
  assert.equal(l.code, 0, l.text);
  assert.match(l.text, /an error about <machine's name> at <address> and <gate>/);
  // (and it was hidden on the machine already: Azure keeps for a while what Run Command says)
  assert.ok(d.said.length > 2);
  for (const a of d.said) assert.ok(!gunzipSync(Buffer.from(/WORLD:([^:]*):/.exec(a)[1], 'base64')).includes(d.env('GATE')));
  assert.match((await d.tool('logs')).text, /the commit is in place/);
  assert.match((await d.tool('logs', 'setup')).text, /Could not get lock/);
  assert.equal((await d.tool('logs', 'passwords')).code, 2);
  d.asked.length = 0;
  const h = await d.tool('health');
  assert.equal(h.code, 0, h.text);
  assert.deepEqual(d.asked.map((a) => a.look), [true]);
  const m = await d.tool('metrics');
  assert.equal(m.code, 0, m.text);
  assert.match(m.text, /processor: 5\.0 % on average, 81\.5 % at most\n {3}memory: at least 2\.5 GB were free\n {3}network: 1\.50 GB in, 2\.50 GB out/);
  assert.match(m.text, /now: memory \d+ of \d+ MB[^]*now: world 1\.50%/);
  assert.equal((await d.tool('metrics', 'yearly')).code, 2);
  assert.deepEqual(d.changes(), []);
});

test('a lost file: the machine is asked for its address, sealed; and nothing it says is shown before', async (t) => {
  const d = await up(t);
  const { good, ...known } = JSON.parse(readFileSync(d.file, 'utf8'));
  assert.equal(good, COMMIT);
  const kept = `${JSON.stringify(known, null, 1)}\n`;      // (which commit was well, only the file knows)
  rmSync(d.file);
  const l = await d.tool('logs', 'front');
  assert.match(l.text, /<machine's name> at <address> and <gate>/);
  assert.equal(readFileSync(d.file, 'utf8'), kept);
  assert.deepEqual(d.scripts(), ['address', 'logs']);
  // the question carries a public key only, and each question another one
  rmSync(d.file);
  await d.tool('health');
  const keys = d.calls.filter((c) => c.body?.script?.[1] === '# world/azure.mjs: address').map((c) => /'(MIIB[A-Za-z0-9+/=]+)'/.exec(c.body.script.join('\n'))[1]);
  assert.equal(new Set(keys).size, 2);
  // a file that does not read, or is about a world somewhere else, is left as it is
  for (const [text, words] of [['{"gate": 1}', /does not read/], [JSON.stringify({ host: 'a.example.test', gate: 'g'.repeat(32), machine: 1 }), /at another provider/]]) {
    writeFileSync(d.file, text);
    const r = await d.tool('up', 'main', '--go');
    assert.equal(r.code, 1);
    assert.match(r.text, words);
    assert.equal(readFileSync(d.file, 'utf8'), text);
  }
});

test('the firewall: looked at, and put right only with --go', async (t) => {
  const d = await up(t);
  assert.match((await d.tool('firewall')).text, /OK .*80 and 443 are open, everything else is shut/);
  const x = d.things.get(`${d.RG}/providers/Microsoft.Network/networkSecurityGroups/world-firewall`.toLowerCase());
  x.properties.securityRules.push({ name: 'ssh', properties: { ...x.properties.securityRules[0].properties, destinationPortRange: '22', priority: 120 } });
  const w = await d.tool('firewall');
  assert.equal(w.code, 1);
  assert.match(w.text, /WOULD SEND/);
  assert.deepEqual(d.changes(), []);
  assert.equal((await d.tool('firewall', '--go')).code, 0);
  assert.deepEqual(d.changes(), ['PUT world-firewall']);
  d.things.get(`${d.RG}/providers/Microsoft.Network/networkInterfaces/world-card`.toLowerCase()).properties.networkSecurityGroup = undefined;
  assert.match((await d.tool('firewall', '--go')).text, /network card has not this firewall/);
});

test('a world that has stopped itself because of its outgoing data: said, and up or update starts it again', async (t) => {
  const d = await up(t);
  const m = d.vm().machine;
  const card = join(m.root, 'sys/class/net/eth0/statistics');
  mkdirSync(card, { recursive: true });
  const sent = (gb) => {
    writeFileSync(join(card, 'tx_bytes'), `${gb * 1e9}\n`);
    assert.equal(m.run('/opt/world/sent.sh').code, 0);
  };
  sent(81);
  const s = await d.tool('status');
  assert.equal(s.code, 1);
  assert.match(s.text, /setup {2}STOPPED: 81 GB have left this machine in this month.*\n.*up c0ffee000000 --go starts it again/);
  // the machine is on, the world is not: said at once, not waited for
  const at = d.clock.now();
  const w = await d.tool('wake', '--go');
  assert.equal(w.code, 1);
  assert.match(w.text, /STOPPED {5}the world has stopped itself.*up c0ffee000000 --go/);
  assert.ok(d.clock.now() - at < 120000);
  assert.match((await d.tool('up', 'main')).text, /81 GB have left[^]*WOULD SEND {2}POST wolf-world\/virtualMachines\/world-machine\/runCommand/);
  assert.equal((await d.tool('status')).code, 1);
  // nor does a restart of the machine start it: it would send, and cost, a little more each time
  assert.equal((await d.tool('sleep', '--go')).code, 0);
  assert.match((await d.tool('wake', '--go')).text, /STOPPED {5}the world has stopped itself.*up c0ffee000000 --go/);
  assert.match((await d.tool('status')).text, /setup {2}STOPPED: 81 GB have left/);
  // the same commit is enough, and the world is the same one
  const again = await d.tool('up', 'main', '--go');
  assert.equal(again.code, 0, again.text);
  assert.match(again.text, /81 GB have left[^]*the database is the one from before[^]*THE WORLD IS UP/);
  sent(90);
  assert.equal((await d.tool('status')).code, 0);
  sent(101);
  const next = await d.tool('update', 'next', '--go');
  assert.equal(next.code, 0, next.text);
  assert.match(next.text, /101 GB have left[^]*THE WORLD IS UP/);
});

test('sleep and wake: the price stops, the world is the same one', async (t) => {
  const d = await up(t);
  const kept = readFileSync(d.file, 'utf8');
  await d.tool('sleep');
  assert.deepEqual(d.changes(), []);
  const s = await d.tool('sleep', '--go');
  assert.equal(s.code, 0, s.text);
  assert.deepEqual(d.changes(), ['POST deallocate']);
  assert.match(s.text, /its hourly price has stopped\n.*584 rupees a month before tax/);
  assert.match((await d.tool('status')).text, /deallocated\n.*price has stopped/);
  assert.match((await d.tool('sleep', '--go')).text, /asleep already/);
  for (const argv of [['update', 'next', '--go'], ['logs'], ['health'], ['up', 'main', '--go']]) {
    const r = await d.tool(...argv);
    assert.equal(r.code, 1);
    assert.match(r.text, /the machine is "deallocated": wake --go/);
  }
  const plan = await d.tool('wake');
  assert.match(plan.text, /PRICE[^]*WOULD SEND/);
  const w = await d.tool('wake', '--go');
  assert.equal(w.code, 0, w.text);
  assert.match(w.text, /THE WORLD IS UP/);
  assert.equal(readFileSync(d.file, 'utf8'), kept);
  assert.deepEqual(d.changes(), ['POST deallocate', 'POST start']);
});

test('down: everything it made itself, the disk looked at, and nothing else', async (t) => {
  const d = await up(t);
  d.put('/providers/Microsoft.Network/publicIPAddresses/the-owners-own', { tags: {}, properties: {} });
  const plan = await d.tool('down');
  assert.deepEqual(d.changes(), []);
  assert.match(plan.text, /WOULD SEND {2}DELETE wolf-world\/virtualMachines\/world-machine/);
  const r = await d.tool('down', '--go');
  assert.equal(r.code, 0, r.text);
  assert.deepEqual(d.changes(), ['DELETE world-machine', 'DELETE world-address', 'DELETE world-network', 'DELETE world-firewall']);
  assert.match(r.text, /NOTHING OF THE WORLD IS LEFT/);
  assert.deepEqual([...d.things.values()].map((x) => x.name), ['the-owners-own']);
  assert.equal((await d.tool('down', '--go')).code, 0, 'and once more');
});

test('a disk that was left over: down takes it away too, up says what is in the way, and another one is left alone', async (t) => {
  const d = await up(t);
  d.faults.keeps = true;
  const r = await d.tool('down', '--go');
  assert.equal(r.code, 0, r.text);
  assert.match(r.text, /DELETE wolf-world\/disks\/world-disk\n.*did not go with its machine[^]*NOTHING OF THE WORLD IS LEFT/);
  assert.equal(d.things.size, 0);
  // one that is there without a machine
  const e = await desk(t);
  e.put('/providers/Microsoft.Compute/disks/world-disk', { tags: { 'made-by': 'world-azure' }, properties: {} });
  const no = await e.tool('up', 'main', '--go');
  assert.equal(no.code, 1);
  assert.match(no.text, /STOPPED .*the disk of an earlier machine is still there, with its database: down --go takes it away/);
  assert.deepEqual(e.changes(), []);
  assert.equal((await e.tool('down', '--go')).code, 0);
  assert.equal(e.things.size, 0);
  // and one that this tool did not make
  const f = await desk(t);
  f.put('/providers/Microsoft.Compute/disks/world-disk', { tags: {}, properties: {} });
  for (const argv of [['down', '--go'], ['up', 'main', '--go']]) {
    const other = await f.tool(...argv);
    assert.equal(other.code, 1);
    assert.match(other.text, /STOPPED .*the disk: something of this name is there that this tool did not make. It is left alone/);
  }
  assert.deepEqual([...f.things.values()].map((x) => x.name), ['world-disk']);
});

// ------------------------------------------------------------ what runs on the machine

test('an answer of the machine always fits into what Azure hands back, and is only an answer', async () => {
  const dir = mkdtempSync(join(tmpdir(), 'wa-scripts-'));
  try {
    mkdirSync(join(dir, 'bin'));
    mkdirSync(join(dir, 'opt/world'), { recursive: true });
    const noise = Array.from({ length: 900 }, (_, i) => `${i} ${Math.imul(i + 7, 2654435761) >>> 0} ${Math.imul(i + 9, 1597334677) >>> 0} ${Math.imul(i + 3, 3812015801) >>> 0}`).join('\n');
    writeFileSync(join(dir, 'noise'), `${noise}\n`);
    writeFileSync(join(dir, 'bin/docker'), `#!/bin/bash\necho to-stderr >&2\ncase "$*" in 'ps -aq'*) echo one ;; 'ps -a '*) echo 'part world|running|Up 3 minutes (healthy)' ;; *) cat '${dir}/noise' ;; esac\n`, { mode: 0o755 });
    for (const shell of ['sh', 'bash']) {
      for (const [name, args] of [['state', []], ['logs', []], ['logs', ['front']], ['now', []]]) {
        writeFileSync(join(dir, 'script'), SCRIPTS[name](...args));
        const r = spawnSync(shell, [join(dir, 'script')], { encoding: 'utf8', env: { PATH: `${dir}/bin:/usr/bin:/bin`, ROOT: dir } });
        assert.equal(r.stderr, '');
        assert.match(r.stdout, /^WORLD:[A-Za-z0-9+/=]+:\n$/);
        assert.ok(r.stdout.length < 4000, `${name}: ${r.stdout.length}`);
        const said = gunzipSync(Buffer.from(r.stdout.slice(6), 'base64')).toString();
        if (name === 'logs') assert.match(said, /^899 .*\n$/m, 'the last lines');
        if (name === 'state') assert.deepEqual([stateOf(said).setup, stateOf(said).parts.world.health], ['not begun', 'healthy']);
      }
    }
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
  for (const s of [SCRIPTS.state(), SCRIPTS.logs('front'), SCRIPTS.logs('setup'), SCRIPTS.now(), SCRIPTS.address('MIIB'), SCRIPTS.update({ commit: NEXT, compose: COMPOSE, host: 'a.b', mail: 'a@b.test' })]) {
    assert.equal(spawnSync('bash', ['-n'], { input: s }).status, 0);
    assert.match(s, /^#!\/bin\/bash\n# world\/azure\.mjs: \w+\n\[ -n "\$BASH_VERSION" \]/);
  }
});

test('called in a way it does not know: how, and nothing sent', async (t) => {
  const d = await desk(t);
  for (const argv of [[], ['buy'], ['up'], ['up', 'main', '--size', 'Standard_M128s'], ['up', 'main', '--name', 'mine'], ['up', 'main', '--mail', 'x y'], ['up', 'main', '--group', 'a/../b'], ['up', 'main', '--repo', 'https://a:b@c/d'], ['status', '--loud'], ['status', '--size'], ['constructor']]) {
    const r = await d.tool(...argv);
    assert.equal(r.code, 2, `${argv}: ${r.text}`);
  }
  assert.equal((await d.tool('up', 'nothing', '--go')).code, 1);
  assert.equal(d.calls.length, 0);
  await assert.rejects(run(['status'], { api: 'https://world.example' }), /to the provider only/);
});
