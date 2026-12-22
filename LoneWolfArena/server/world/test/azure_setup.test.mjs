// What the owner runs once in his Azure account (../azure_setup.sh), against a stand-in for Microsoft's
// program "az" (az.mjs): it makes what azure.mjs needs and nothing else, it may run twice, and the one
// password is shown one time and written nowhere.
import assert from 'node:assert/strict';
import { execFileSync, spawn, spawnSync } from 'node:child_process';
import { once } from 'node:events';
import { chmodSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { text } from 'node:stream/consumers';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { FIRST, GROUP, REGION, SIZES, callsOf, placesOf } from '../azure.mjs';
import { ALIASES, az } from './az.mjs';

const at = (p) => fileURLToPath(new URL(p, import.meta.url));
const SETUP = at('../azure_setup.sh');
const TEXT = readFileSync(SETUP, 'utf8');
const SUB = '11111111-1111-4111-8111-111111111111';
const TENANT = '22222222-2222-4222-8222-222222222222';
const SCOPE = `/subscriptions/${SUB}/resourceGroups/${GROUP}`;

async function account(t, more = {}) {
  const dir = mkdtempSync(join(tmpdir(), 'wa-azure-setup-'));
  const holds = { sub: SUB, tenant: TENANT, user: 'live.com#owner@example.test', mail: 'owner@example.test', groups: {}, services: {}, rules: {}, roles: {}, budgets: {}, sizes: { v7: 10, v6: 10 }, ...more };
  const program = await az(holds);
  t.after(() => {
    program.stop();
    rmSync(dir, { recursive: true, force: true });
  });
  writeFileSync(join(dir, 'az'), program.PROGRAM);
  chmodSync(join(dir, 'az'), 0o755);
  return {
    holds,
    run: async (env = {}) => {
      program.calls.length = 0;
      const child = spawn('/bin/bash', [SETUP], { env: { PATH: `${dir}:${process.env.PATH}`, HOME: dir, TMPDIR: dir, AZ_PORT: program.port, PAUSE: '0', ...env }, stdio: ['ignore', 'pipe', 'pipe'] });
      const [out, err, [code]] = await Promise.all([text(child.stdout), text(child.stderr), once(child, 'exit')]);
      const calls = structuredClone(program.calls);
      return { code, out, err, all: out + err, calls, commands: calls.map((c) => c.command) };
    },
  };
}
const copy = (a) => structuredClone(a.holds);
const wordOf = (out) => /^password:\n(\S+)$/m.exec(out)?.[1];
const lineOf = (out) => /^world-azure .*$/m.exec(out)?.[0];
const valueOf = (rules, name) => Object.values(rules[name].params)[0].value;

test('the text: bash takes it, it asks nothing, deletes nothing, and runs only when it is there to its end', () => {
  execFileSync('bash', ['-n', SETUP]);
  assert.match(TEXT, /\n\)\nsetup\n$/);
  assert.equal(TEXT.match(/^\S/gm).filter((c) => c !== '#').length, 3, 'setup() (  and  )  and  setup');
  assert.doesNotMatch(TEXT, /\bdelete\b(?![,}])|--yes|read -[a-z]*p|sudo|curl|wget|eval(?!uationFrequency)/);
  // cut off anywhere, as a bad line of a phone may do, it does nothing at all
  for (const part of [0.2, 0.5, 0.8, 0.99]) {
    const r = spawnSync('/bin/bash', ['-c', TEXT.slice(0, Math.floor(TEXT.length * part))], { env: { PATH: '/nowhere' }, encoding: 'utf8' });
    assert.doesNotMatch(r.stderr, /command not found/);
    assert.equal(r.stdout, '');
  }
});

test('a new account: the group, its limits, the mails, and a key that reaches nothing else', async (t) => {
  const a = await account(t);
  const r = await a.run();
  assert.equal(r.code, 0, r.all);
  const h = a.holds;
  assert.deepEqual(Object.keys(h.groups), [GROUP]);
  assert.deepEqual([h.groups[GROUP].location, h.groups[GROUP].tags], [REGION, { 'made-by': 'world-azure' }]);
  assert.deepEqual([h.services['Microsoft.Compute'], h.services['Microsoft.Network']], ['Registered', 'Registered']);

  // the limits: the same sizes as the tool's, its six kinds of things, one of each by its name
  const { rules } = h.groups[GROUP];
  assert.deepEqual(Object.keys(rules).sort(), ['world-disk', 'world-extras', 'world-image', 'world-one', 'world-place', 'world-sizes', 'world-things']);
  assert.deepEqual([rules['world-sizes'].policy, rules['world-things'].policy, rules['world-place'].policy], ['cccc23c7-8427-4f53-ad12-b6a63eb452b3', 'a08ec900-254a-4555-9bf5-e42af04b5c5c', 'e56962a6-4747-49cd-b67b-bf8b01975c4c']);
  assert.deepEqual([...valueOf(rules, 'world-sizes')].sort(), Object.keys(SIZES).sort());
  assert.deepEqual(valueOf(rules, 'world-place'), [REGION]);
  const p = placesOf(SUB, GROUP);
  const own = ['vm', 'disk', 'wall', 'net', 'address', 'card'].map((k) => /\/providers\/([^?]+)\/([^/?]+)\?/.exec(p[k]).slice(1));
  // (and two that only the owner can make or change, for the mail that comes within minutes)
  own.push(['Microsoft.Insights/actionGroups', 'world-mail'], ['Microsoft.Insights/metricAlerts', 'world-alarm']);
  assert.deepEqual([...valueOf(rules, 'world-things')].sort(), own.map(([kind]) => kind).sort());
  const one = h.rules['world-one'];
  assert.equal(one.mode, 'Indexed');
  assert.deepEqual(one.rule.then, { effect: 'deny' });
  assert.deepEqual(one.rule.if.not.anyOf.map((x) => x.allOf.map((y) => y.equals).join(' ')).sort(), own.map((x) => x.join(' ')).sort());
  assert.match(JSON.stringify(h.rules['world-disk'].rule), /"greater":64.*UltraSSD_LRS.*dataDisks\[\*\]"\},"greater":0/);

  // the role: what the tool's own list of calls needs, no star, no right to give rights, only this group
  const role = h.roles[`World keeper of ${GROUP}`];
  assert.deepEqual(role.AssignableScopes, [SCOPE]);
  assert.ok(role.Actions.every((x) => /^Microsoft\.(Compute|Network|Insights|Resources)\/[A-Za-z/]+$/.test(x)), role.Actions.join(' '));
  const needs = new Set(['Microsoft.Compute/disks/write', 'Microsoft.Compute/disks/delete']);          // (the machine's disk is made and deleted with it)
  const outside = new Set();                         // (what is asked above the group: no right in the group is sure to reach it)
  for (const [method, path] of [...FIRST, ...callsOf(SUB, GROUP)]) {
    const said = path.source.replaceAll('\\', '');
    const kind = /providers\/(Microsoft\.\w+\/\w+)\/world-[a-z]+(?:\/(\w+))?\?/.exec(said) ?? /providers\/(Microsoft\.\w+\/virtualMachines)\?/.exec(said);
    if (/^\^\/subscriptions\?/.test(said)) outside.add('Microsoft.Resources/subscriptions/read');
    else if (/metrics/.test(said)) needs.add('Microsoft.Insights/Metrics/Read');
    else if (/\/locations\//.test(said)) for (const x of ['Microsoft.Compute/locations/operations/read', 'Microsoft.Network/locations/operations/read', 'Microsoft.Network/locations/operationResults/read']) needs.add(x) && outside.add(x);
    else if (!kind) needs.add('Microsoft.Resources/subscriptions/resourceGroups/read');
    else needs.add(`${kind[1]}/${kind[2] && method === 'POST' ? `${kind[2]}/action` : { GET: 'read', PUT: 'write', DELETE: 'delete' }[method]}`);
  }
  for (const x of needs) assert.ok(role.Actions.includes(x), `the tool needs ${x}`);
  assert.deepEqual(role.Actions.filter((x) => !needs.has(x) && !/\/join\/action$|\/subnets\/|instanceView/.test(x)), [], 'and nothing that it does not need');
  // (join: to put one of these on another one. Azure looks at it when the card and the machine are made)
  assert.deepEqual(role.Actions.filter((x) => !needs.has(x)).sort(), [
    'Microsoft.Compute/virtualMachines/instanceView/read',
    'Microsoft.Network/networkInterfaces/join/action', 'Microsoft.Network/networkSecurityGroups/join/action', 'Microsoft.Network/publicIPAddresses/join/action',
    ...['delete', 'join/action', 'read', 'write'].map((x) => `Microsoft.Network/virtualNetworks/subnets/${x}`),
  ]);
  assert.deepEqual(h.groups[GROUP].roles, [{ sp: h.sp, kind: 'ServicePrincipal', role: `World keeper of ${GROUP}` }]);
  // and a second one, for the account as a whole, with which it can only look
  const sees = h.roles[`World looker of ${GROUP}`];
  assert.deepEqual(sees?.AssignableScopes, [`/subscriptions/${SUB}`]);
  assert.deepEqual([...sees.Actions].sort(), [...outside].sort());
  assert.ok(sees.Actions.every((x) => x.endsWith('/read')));
  assert.deepEqual(h.whole.roles, [{ sp: h.sp, kind: 'ServicePrincipal', role: `World looker of ${GROUP}` }]);
  assert.equal(h.app.who, 'AzureADMyOrg');

  // the mails
  const b = h.budgets['world-budget'];
  assert.deepEqual([b.amount, b.category, b.timeGrain], [6000, 'Cost', 'Monthly']);
  assert.match(b.timePeriod.startDate, /^\d{4}-\d\d-01T00:00:00Z$/);
  assert.deepEqual(Object.values(b.notifications).map((n) => [n.threshold, n.contactRoles, n.contactEmails, n.enabled]), [50, 80, 100].map((x) => [x, ['Owner'], ['owner@example.test'], true]));

  // and one that does not wait for the bill: what leaves the machine is the one thing here that nothing limits
  const { 'world-mail': who, 'world-alarm': when } = h.groups[GROUP].watch;
  assert.deepEqual([who.location, who.properties.enabled, who.properties.emailReceivers.map((x) => x.emailAddress)], ['global', true, ['owner@example.test']]);
  assert.ok(who.properties.groupShortName.length <= 12);
  // (an address of its own has to be confirmed with a code, within half an hour; the account's owner by his role has not)
  assert.deepEqual(who.properties.armRoleReceivers.map((x) => x.roleId), ['8e3af657-a8ff-443c-a75c-2fe8c4bcb635']);
  const names = [...who.properties.emailReceivers, ...who.properties.armRoleReceivers].map((x) => x.name);
  assert.equal(new Set(names).size, names.length, 'a name is there once in such a group');
  assert.match(r.out, /5 GB[^]*a mail with a CODE[^]*30 minutes/);
  const w = when.properties;
  assert.deepEqual([when.location, w.enabled, w.scopes, w.targetResourceType, w.targetResourceRegion], ['global', true, [SCOPE], 'Microsoft.Compute/virtualMachines', REGION]);
  assert.deepEqual([w.evaluationFrequency, w.windowSize, w.actions], ['PT5M', 'PT1H', [{ actionGroupId: `${SCOPE}/providers/Microsoft.Insights/actionGroups/world-mail` }]]);
  assert.equal(w.criteria['odata.type'], 'Microsoft.Azure.Monitor.MultipleResourceMultipleMetricCriteria');
  assert.deepEqual(w.criteria.allOf.map((c) => [c.criterionType, c.metricNamespace, c.metricName, c.timeAggregation, c.operator, c.threshold]), [['StaticThresholdCriterion', 'Microsoft.Compute/virtualMachines', 'Network Out Total', 'Total', 'GreaterThan', 5e9]]);
  assert.ok(role.Actions.every((x) => !/^Microsoft\.Insights\/(?!Metrics\/Read$)/i.test(x)), 'the key can not touch them');

  // the key: 60 days, shown once, in no other place; the limits were there before it
  const word = wordOf(r.out);
  assert.equal(word, h.app.keys[0].word);
  assert.equal(r.all.split(word).length, 2);
  assert.ok(!JSON.stringify(r.calls).includes(word));
  assert.ok(!r.all.includes('owner@'), 'the address is not shown');
  const days = (new Date(h.app.keys[0].until) - Date.now()) / 86400000;
  assert.ok(days > 59 && days < 61, h.app.keys[0].until);
  assert.ok(r.commands.lastIndexOf('policy assignment create') < r.commands.indexOf('ad app create'));
  assert.match(lineOf(r.out), new RegExp(`^world-azure tenant=${TENANT} size=D2als_v7 account=paid limits=yes mails=yes until=\\d\\d-[A-Z][a-z]+-\\d{4}$`));
  assert.ok(!lineOf(r.out).includes(word));
  assert.match(r.out, new RegExp(`user name:\n${h.app.id}\n`));
});

// Azure's language of rules, as much of it as the script uses (Microsoft's page "policy rule"), on one thing
// as somebody would send it. (Words are the same in big and small letters, and a field that is not there is
// not equal to anything, not more than anything, and does not exist.)
function meets(c, thing) {
  if (c.allOf) return c.allOf.every((x) => meets(x, thing));
  if (c.anyOf) return c.anyOf.some((x) => meets(x, thing));
  if (c.not) return !meets(c.not, thing);
  const low = (x) => (typeof x === 'string' ? x.toLowerCase() : x);
  const of = (field) => {
    if (['type', 'name', 'location'].includes(field)) return thing[field];
    return field.startsWith(`${thing.type}/`) ? ALIASES[field].split('.').reduce((o, k) => o?.[k], thing) : undefined;
  };
  const v = c.count ? (of(c.count.field) ?? []).length : of(c.field);
  if ('equals' in c) return low(v) === low(c.equals);
  if ('notEquals' in c) return low(v) !== low(c.notEquals);
  if ('in' in c) return c.in.map(low).includes(low(v));
  if ('greater' in c) return typeof v === 'number' && v > c.greater;
  if ('exists' in c) return (v !== undefined) === (String(c.exists) === 'true');
  throw new Error(`not in this test's language: ${JSON.stringify(c)}`);
}

test('the limits as Azure reads them: what azure.mjs makes gets through, and nothing dear does', async (t) => {
  const a = await account(t);
  assert.equal((await a.run()).code, 0);
  const { rules } = a.holds.groups[GROUP];
  // (the three of Azure's own, as their definitions read)
  const own = {
    'world-sizes': (x) => x.type === 'Microsoft.Compute/virtualMachines' && !valueOf(rules, 'world-sizes').includes(x.properties.hardwareProfile.vmSize),
    'world-things': (x) => !valueOf(rules, 'world-things').includes(x.type),
    'world-place': (x) => !valueOf(rules, 'world-place').includes(x.location) && x.location !== 'global',
  };
  const refused = (x) => Object.entries(rules).filter(([name, r]) => (own[name] ? own[name](x) : meets(a.holds.rules[r.policy].rule.if, x))).map(([name]) => name).join(' ');
  // every thing that the tool can send, from its own list of calls; and the disk that Azure makes with the machine
  const sent = Object.fromEntries(callsOf(SUB, GROUP).filter(([method]) => method === 'PUT').map(([, path, shape]) => {
    const [, type, name] = /\/providers\/(Microsoft\.\w+\/\w+)\/([a-z-]+)\?/.exec(path.source.replaceAll('\\', ''));
    return [name, () => ({ type, name, ...JSON.parse(JSON.stringify(shape, (k, v) => (k === 'vmSize' ? 'Standard_D2als_v7' : v instanceof RegExp ? 'QUFB' : v))) })];
  }));
  sent['world-disk'] = () => ({ type: 'Microsoft.Compute/disks', name: 'world-disk', location: REGION, tags: {}, sku: { name: 'StandardSSD_LRS' }, properties: { diskSizeGB: 32, creationData: { createOption: 'FromImage' } } });
  assert.deepEqual(Object.keys(sent).sort(), ['world-address', 'world-card', 'world-disk', 'world-firewall', 'world-machine', 'world-network']);
  for (const [name, make] of Object.entries(sent)) assert.equal(refused(make()), '', `our own ${name} gets through`);
  for (const x of Object.values(a.holds.groups[GROUP].watch)) assert.equal(refused(x), '', `and ${x.name}`);
  for (const size of Object.keys(SIZES)) {
    const x = sent['world-machine']();
    x.properties.hardwareProfile.vmSize = size;
    assert.equal(refused(x), '', size);
  }
  // and what a stolen key would send
  const image = (publisher, offer, sku) => (x) => (x.properties.storageProfile.imageReference = { publisher, offer, sku, version: 'latest' });
  for (const [name, what, change, by] of [
    ['world-machine', 'a big machine', (x) => (x.properties.hardwareProfile.vmSize = 'Standard_D96als_v7'), 'world-sizes'],
    ['world-machine', 'one in another place', (x) => (x.location = 'eastus'), 'world-place'],
    ['world-machine', 'a second one', (x) => (x.name = 'second'), 'world-one'],
    ['world-address', 'a second address', (x) => (x.name = 'second'), 'world-one'],
    ['world-disk', 'a second disk', (x) => (x.name = 'second'), 'world-one'],
    ['world-network', 'something else that costs', (x) => Object.assign(x, { type: 'Microsoft.Network/natGateways' }), 'world-things world-one'],
    ['world-machine', 'a big disk', (x) => (x.properties.storageProfile.osDisk.diskSizeGB = 32767), 'world-disk'],
    ['world-machine', 'more disks', (x) => (x.properties.storageProfile.dataDisks = [{ lun: 0, createOption: 'Empty', diskSizeGB: 4 }]), 'world-disk'],
    ['world-disk', 'a disk made big', (x) => (x.properties.diskSizeGB = 32767), 'world-disk'],
    ...['Premium_LRS', 'Premium_ZRS', 'PremiumV2_LRS', 'UltraSSD_LRS', 'StandardSSD_ZRS'].flatMap((kind) => [
      ['world-disk', `a disk made ${kind}`, (x) => (x.sku.name = kind), 'world-disk'],
      ['world-machine', `a machine with ${kind}`, (x) => (x.properties.storageProfile.osDisk.managedDisk.storageAccountType = kind), 'world-disk'],
    ]),
    ['world-disk', 'one step over 64 GB', (x) => (x.properties.diskSizeGB = 65), 'world-disk'],
    ['world-machine', 'the same with the machine', (x) => (x.properties.storageProfile.osDisk.diskSizeGB = 65), 'world-disk'],
    // an image whose licence is paid by the hour costs twenty times what the machine does
    ['world-machine', 'BizTalk', image('MicrosoftBizTalkServer', 'BizTalk-Server', '2020-Enterprise'), 'world-image'],
    ['world-machine', 'SQL Server', image('MicrosoftSQLServer', 'sql2022-ws2022', 'enterprise-gen2'), 'world-image'],
    ['world-machine', 'Ubuntu Pro', image('Canonical', 'ubuntu-24_04-lts', 'ubuntu-pro'), 'world-image'],
    ['world-machine', 'the same words of another maker', image('SomebodyElse', 'ubuntu-24_04-lts', 'server'), 'world-image'],
    ['world-machine', 'another offer of the same maker', image('Canonical', '0001-com-ubuntu-pro-jammy', 'server'), 'world-image'],
    ['world-machine', 'an image of somebody\'s', (x) => (x.properties.storageProfile.imageReference = { communityGalleryImageId: '/CommunityGalleries/a/Images/b/Versions/latest' }), 'world-image'],
    ['world-machine', 'a disk in the place of an image', (x) => delete x.properties.storageProfile.imageReference, 'world-image'],
    ['world-machine', 'a licence put on it', (x) => (x.properties.licenseType = 'UBUNTU_PRO'), 'world-image'],
    // and the paid extras
    ['world-address', 'the paid guard of an address', (x) => (x.properties.ddosSettings = { protectionMode: 'Enabled' }), 'world-extras'],
    ['world-address', 'an address for the whole world', (x) => (x.sku.tier = 'Global'), 'world-extras'],
    ['world-machine', 'room kept for the fastest disks', (x) => (x.properties.additionalCapabilities = { ultraSSDEnabled: true }), 'world-extras'],
    ['world-machine', 'cards and addresses made along with it', (x) => (x.properties.networkProfile = { networkApiVersion: '2022-11-01', networkInterfaceConfigurations: [{ name: 'a', properties: {} }] }), 'world-extras'],
  ]) {
    const x = sent[name]();
    change(x);
    assert.equal(refused(x), by, what);
  }
});

test('a second time: nothing is made twice, the key goes on working and is not shown', async (t) => {
  const a = await account(t);
  const first = await a.run({ BUDGET: '4000' });
  const before = copy(a);
  const r = await a.run();
  assert.equal(r.code, 0, r.all);
  assert.deepEqual(a.holds, before);
  assert.deepEqual(r.commands.filter((c) => /create|reset|update/.test(c)), [...Array(3).fill('policy assignment create'), ...Array(4).fill(['policy definition create', 'policy assignment create']).flat()]);
  assert.ok(!r.all.includes(wordOf(first.out)));
  assert.match(r.out, /the one you have already/);
  assert.match(r.out, /50, 80 and 100 percent of 4000 INR/);
  assert.equal(lineOf(r.out), lineOf(first.out));

  const again = await a.run({ NEW_KEY: 'yes' });
  assert.notEqual(wordOf(again.out), wordOf(first.out));
  assert.equal(a.holds.app.keys.length, 1);
  // a key at its end is made anew by itself, and a role that is not as it should be is put right
  a.holds.app.keys[0].until = '2026-01-01T00:00:00Z';
  a.holds.roles[`World keeper of ${GROUP}`].Actions.push('Microsoft.Compute/disks/beginGetAccess/action');
  const late = await a.run({ BUDGET: '5000' });
  assert.ok(wordOf(late.out));
  assert.ok(late.commands.includes('role definition update'));
  assert.deepEqual(a.holds.roles[`World keeper of ${GROUP}`].Actions, before.roles[`World keeper of ${GROUP}`].Actions);
  assert.equal(a.holds.budgets['world-budget'].amount, 5000);
});

test('a group of this name that somebody else made is left alone', async (t) => {
  const a = await account(t, { groups: { [GROUP]: { location: REGION, tags: {}, rules: {}, roles: [] } } });
  const before = copy(a);
  const r = await a.run();
  assert.equal(r.code, 1);
  assert.match(r.err, /this text did not make it. Nothing was changed/);
  assert.deepEqual(a.holds, before);
  assert.equal(wordOf(r.out), undefined);
});

test('what may be made here: v7, or v6, or what has to be done first', async (t) => {
  const size = async (more) => {
    const a = await account(t, more);
    const r = await a.run();
    assert.equal(r.code, 0, r.all);
    return { holds: a.holds, size: / size=(\S+) account=(\S+) /.exec(lineOf(r.out)).slice(1).join(' '), also: / also=(\S+)$/.exec(lineOf(r.out))?.[1], out: r.out };
  };
  assert.equal((await size({ sizes: { v7: false, v6: 10 } })).size, 'D2als_v6 paid');
  const free = await size({ free: true, sizes: { v7: null, v6: false } });
  assert.equal(free.size, 'none free');
  assert.match(free.out, /still the free account[^]*v7: Azure does not name it[^]*v6: not open to this account[^]*Upgrade nothing yet/);
  assert.equal(free.also, undefined);
  // too few cores: Azure is asked for them, once, for the first size that is open
  const asked = await size({ sizes: { v7: false, v6: 0 } });
  assert.equal(asked.size, 'D2als_v6 paid');
  assert.deepEqual(asked.holds.asked, ['StandardDalsv6Family', 2]);
  assert.match(asked.out, /v6: open, but it needs 2 cores and this account may have 0 of that kind \(10 of all kinds\)[^]*that is free[^]*Azure said yes: Standard_D2als_v6 can be made/);
  for (const more of [{ silent: true }, { no: true }]) {
    const none = await size({ sizes: { v7: 0, v6: 0 }, ...more });
    assert.equal(none.size, 'none paid');
    assert.match(none.out, /Azure has not said yes[^]*part C/);
    assert.deepEqual(none.holds.asked, ['standardDalsv7Family', 2]);
  }
  // (more than there is now, never less: other machines of the account keep their cores)
  const more = await size({ sizes: { v7: 10, v6: false }, used: { standardDalsv7Family: 9, cores: 9 } });
  assert.deepEqual(more.holds.asked, ['standardDalsv7Family', 12]);
  // a free account can not have more, so nobody asks; what else it could have at once is in the line for the chat
  const small = await size({ free: true, sizes: { v7: 0, v6: 0 }, others: { D2as_v5: 4, D2as_v6: false, D2ls_v5: 0, B2als_v2: 4 } });
  assert.deepEqual([small.size, small.also, small.holds.asked], ['none free', 'D2as_v5,B2als_v2', undefined]);
  // Azure itself may hold a new account to a few places: said at once, nothing is asked for, and Claude hears which
  for (const more of [{ free: true }, { sizes: { v7: 0, v6: 0 } }]) {
    const far = await size({ ...more, places: ['westus3', 'southindia'] });
    assert.equal(far.size, `none ${more.free ? 'free' : 'paid'}`);
    assert.match(far.out, /only in these places: westus3 southindia\. Central India is not one of them/);
    assert.match(lineOf(far.out), / places=westus3,southindia$/);
    assert.equal(far.holds.asked, undefined);
  }
  assert.equal((await size({ free: true, places: ['westus3', 'centralindia'] })).size, 'D2als_v7 free');
  assert.equal((await size({ cores: 1 })).size, 'none paid');
  assert.equal((await size({ free: true })).size, 'D2als_v7 free');
  assert.equal((await size({ faults: { 'vm list-usage': [1, 'busy'] } })).size, 'unknown paid');
});

test('what Azure is slow with is asked again; what it does not take is said, and the rest is done', async (t) => {
  const slow = await account(t, { odd: 2, faults: { 'ad sp create': [2, 'not found yet'], 'role assignment create': [3, 'no such principal'], 'policy definition create': [1, '(InvalidPolicyAlias) world-one'] } });
  const r = await slow.run();
  assert.equal(r.code, 0, r.all);
  assert.equal(slow.holds.groups[GROUP].roles.length, 1);
  assert.match(r.out, /NOTE {3}Azure did not take this limit: world: one of each thing.*InvalidPolicyAlias/);
  assert.match(lineOf(r.out), / limits=no /, 'and Claude hears of it');
  assert.match(wordOf(r.out), /^wOrd~number\.3/);                                  // (two with other signs were thrown away)
  assert.match(lineOf((await slow.run()).out), / limits=yes /);
  assert.ok(slow.holds.groups[GROUP].rules['world-one']);

  const young = await account(t, { young: true, mail: '', user: 'live.com#owner@example.test', many: 2 });
  const y = await young.run();
  assert.equal(y.code, 0, y.all);
  assert.match(y.out, /there are 2 subscriptions[^]*takes no budget yet/);
  assert.match(lineOf(y.out), / mails=no /);
  young.holds.young = false;
  assert.match(lineOf((await young.run()).out), / mails=yes /);
  assert.deepEqual(young.holds.budgets['world-budget'].notifications.at50.contactEmails, ['owner@example.test']);
  const nobody = await account(t, { mail: '', user: 'owner_example.test#EXT#@x.example.test' });
  assert.match((await nobody.run()).out, /address was not found[^]* mails=no /);
  assert.equal(nobody.holds.groups[GROUP].watch, undefined);
  // the mails of the budget alone come a day or more late, and the line says so
  for (const quiet of ['actionGroups', 'metricAlerts']) {
    const late = await account(t, { quiet });
    const l = await late.run();
    assert.equal(l.code, 0, l.all);
    assert.match(l.out, new RegExp(`NOTE .*${quiet} are not for this account`));
    assert.match(lineOf(l.out), / limits=yes mails=late /);
    late.holds.quiet = '';
    assert.match(lineOf((await late.run()).out), / mails=yes /);
  }
});

test('an account that counts in another money: 6000 of them would be no warning at all', async (t) => {
  for (const [money, said] of [['USD', '70 USD'], ['EUR', '70 EUR'], [null, '6000 a month']]) {
    const a = await account(t, { money });
    const r = await a.run();
    assert.equal(r.code, 0, r.all);
    assert.equal(a.holds.budgets['world-budget'].amount, money ? 70 : 6000);
    assert.ok(r.out.includes(`at 50, 80 and 100 percent of ${said}`), r.out);
    assert.match(lineOf(r.out), / mails=yes /);
    // (Azure did not say which money it is: then a person has to look)
    if (!money) assert.match(r.out, /NOTE .*when that is not rupees, paste the line again with {2}BUDGET=70/);
    else assert.doesNotMatch(r.out, /BUDGET=/);
    // the same again: they stay, and nothing is said about it a second time
    const before = copy(a);
    const again = await a.run();
    assert.match(again.out, new RegExp(`they are set already: at 50, 80 and 100 percent of ${money ? `70 ${money}` : '6000'} a month`));
    assert.deepEqual(a.holds.budgets, before.budgets);
    // one that was cut off between the two amounts is put right
    if (money) {
      a.holds.budgets['world-budget'].amount = 6000;
      assert.match((await a.run()).out, new RegExp(`Azure writes to you at 50, 80 and 100 percent of 70 ${money}`));
      assert.deepEqual(a.holds.budgets, before.budgets);
    }
    // and an amount that the owner names is the one that is taken
    const own = await a.run({ BUDGET: '55' });
    assert.equal(a.holds.budgets['world-budget'].amount, 55);
    assert.match(own.out, /percent of 55/);
    assert.doesNotMatch(own.out, /BUDGET=/);
  }
});

test('when it stops: where, nothing half told, and the same line again goes on', async (t) => {
  const a = await account(t, { faults: { 'role definition create': [1, '(AuthorizationFailed) no'] } });
  const r = await a.run();
  assert.equal(r.code, 1);
  assert.match(r.err, /AuthorizationFailed[^]*STOPPED at: 7\. THE KEY\.\nNothing is lost/);
  assert.equal(lineOf(r.out), undefined);
  assert.equal(a.holds.app.keys.length, 0);
  assert.equal((await a.run()).code, 0);
  // (what it could not look at, it does not write over)
  const blind = await account(t, { groups: { [GROUP]: { location: REGION, tags: {}, rules: {}, roles: [] } }, faults: { 'group exists': [1, 'no connection'] } });
  assert.match((await blind.run()).err, /no connection[^]*STOPPED at: 2\. THE GROUP/);
  assert.deepEqual(blind.holds.groups[GROUP].tags, {});
  const off = await (await account(t, { state: 'Disabled' })).run();
  assert.equal(off.code, 1);
  assert.match(off.err, /Azure calls it "Disabled"/);
  assert.deepEqual(off.commands, ['account show']);
});
