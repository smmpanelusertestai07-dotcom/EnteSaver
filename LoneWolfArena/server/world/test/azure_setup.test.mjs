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
import { GROUP, REGION, SIZES, callsOf, placesOf } from '../azure.mjs';
import { az } from './az.mjs';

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
  assert.doesNotMatch(TEXT, /\bdelete\b(?![,}])|--yes|read -[a-z]*p|sudo|curl|wget|eval/);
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
  assert.deepEqual(Object.keys(rules).sort(), ['world-disk', 'world-one', 'world-place', 'world-sizes', 'world-things']);
  assert.deepEqual([rules['world-sizes'].policy, rules['world-things'].policy, rules['world-place'].policy], ['cccc23c7-8427-4f53-ad12-b6a63eb452b3', 'a08ec900-254a-4555-9bf5-e42af04b5c5c', 'e56962a6-4747-49cd-b67b-bf8b01975c4c']);
  assert.deepEqual([...valueOf(rules, 'world-sizes')].sort(), Object.keys(SIZES).sort());
  assert.deepEqual(valueOf(rules, 'world-place'), [REGION]);
  const p = placesOf(SUB, GROUP);
  const own = ['vm', 'disk', 'wall', 'net', 'address', 'card'].map((k) => /\/providers\/([^?]+)\/([^/?]+)\?/.exec(p[k]).slice(1));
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
  for (const [method, path] of callsOf(SUB, GROUP)) {
    const said = path.source.replaceAll('\\', '');
    const kind = /providers\/(Microsoft\.\w+\/\w+)\/world-[a-z]+(?:\/(\w+))?\?/.exec(said) ?? /providers\/(Microsoft\.\w+\/virtualMachines)\?/.exec(said);
    if (/metrics/.test(said)) needs.add('Microsoft.Insights/Metrics/Read');
    else if (/\/locations\//.test(said)) for (const x of ['Microsoft.Compute/locations/operations/read', 'Microsoft.Network/locations/operations/read', 'Microsoft.Network/locations/operationResults/read']) needs.add(x);
    else if (!kind) needs.add('Microsoft.Resources/subscriptions/resourceGroups/read');
    else needs.add(`${kind[1]}/${kind[2] && method === 'POST' ? `${kind[2]}/action` : { GET: 'read', PUT: 'write', DELETE: 'delete' }[method]}`);
  }
  for (const x of needs) assert.ok(role.Actions.includes(x), `the tool needs ${x}`);
  assert.deepEqual(role.Actions.filter((x) => !needs.has(x) && !/\/join\/action$|\/subnets\/|instanceView/.test(x)), [], 'and nothing that it does not need');
  assert.deepEqual(h.groups[GROUP].roles, [{ sp: h.sp, kind: 'ServicePrincipal', role: `World keeper of ${GROUP}` }]);
  assert.equal(h.app.who, 'AzureADMyOrg');

  // the mails
  const b = h.budgets['world-budget'];
  assert.deepEqual([b.amount, b.category, b.timeGrain], [6000, 'Cost', 'Monthly']);
  assert.match(b.timePeriod.startDate, /^\d{4}-\d\d-01T00:00:00Z$/);
  assert.deepEqual(Object.values(b.notifications).map((n) => [n.threshold, n.contactRoles, n.contactEmails, n.enabled]), [50, 80, 100].map((x) => [x, ['Owner'], ['owner@example.test'], true]));

  // the key: 60 days, shown once, in no other place; the limits were there before it
  const word = wordOf(r.out);
  assert.equal(word, h.app.keys[0].word);
  assert.equal(r.all.split(word).length, 2);
  assert.ok(!JSON.stringify(r.calls).includes(word));
  assert.ok(!r.all.includes('owner@'), 'the address is not shown');
  const days = (new Date(h.app.keys[0].until) - Date.now()) / 86400000;
  assert.ok(days > 59 && days < 61, h.app.keys[0].until);
  assert.ok(r.commands.lastIndexOf('policy assignment create') < r.commands.indexOf('ad app create'));
  assert.match(lineOf(r.out), new RegExp(`^world-azure tenant=${TENANT} size=D2als_v7 account=paid mails=yes until=\\d\\d-[A-Z][a-z]+-\\d{4}$`));
  assert.ok(!lineOf(r.out).includes(word));
  assert.match(r.out, new RegExp(`user name:\n${h.app.id}\n`));
});

test('a second time: nothing is made twice, the key goes on working and is not shown', async (t) => {
  const a = await account(t);
  const first = await a.run({ BUDGET: '4000' });
  const before = copy(a);
  const r = await a.run();
  assert.equal(r.code, 0, r.all);
  assert.deepEqual(a.holds, before);
  assert.deepEqual(r.commands.filter((c) => /create|reset|update/.test(c)), ['policy assignment create', 'policy assignment create', 'policy assignment create', 'policy definition create', 'policy assignment create', 'policy definition create', 'policy assignment create']);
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
    assert.match(none.out, /Azure has not said yes[^]*part B/);
    assert.deepEqual(none.holds.asked, ['standardDalsv7Family', 2]);
  }
  // (more than there is now, never less: other machines of the account keep their cores)
  const more = await size({ sizes: { v7: 10, v6: false }, used: { standardDalsv7Family: 9, cores: 9 } });
  assert.deepEqual(more.holds.asked, ['standardDalsv7Family', 12]);
  // a free account can not have more, so nobody asks; what else it could have at once is in the line for the chat
  const small = await size({ free: true, sizes: { v7: 0, v6: 0 }, others: { D2as_v5: 4, D2as_v6: false, D2ls_v5: 0, B2als_v2: 4 } });
  assert.deepEqual([small.size, small.also, small.holds.asked], ['none free', 'D2as_v5,B2als_v2', undefined]);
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
  assert.match(wordOf(r.out), /^wOrd~number\.3/);                                  // (two with other signs were thrown away)
  assert.equal((await slow.run()).code, 0);
  assert.ok(slow.holds.groups[GROUP].rules['world-one']);

  const young = await account(t, { young: true, mail: '', user: 'live.com#owner@example.test', many: 2 });
  const y = await young.run();
  assert.equal(y.code, 0, y.all);
  assert.match(y.out, /there are 2 subscriptions[^]*takes no budget yet/);
  assert.match(lineOf(y.out), / mails=no /);
  Object.assign(young.holds, { young: false, money: 'USD' });
  assert.match((await young.run()).out, /percent of 6000 USD[^]*counts in USD/);
  assert.deepEqual(young.holds.budgets['world-budget'].notifications.at50.contactEmails, ['owner@example.test']);
  const nobody = await (await account(t, { mail: '', user: 'owner_example.test#EXT#@x.example.test' })).run();
  assert.match(nobody.out, /address was not found[^]* mails=no /);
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
