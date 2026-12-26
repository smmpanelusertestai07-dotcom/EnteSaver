// The agent's login at AWS (../login.sh): the owner's one line, in a shell where aws is a stand-in with an account in a
// file. What AWS itself answers is not proven here.
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { appendFileSync, chmodSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { test } from 'node:test';
import { folder, REPO, repository } from './machine.mjs';

const { dir, again } = repository();
const github = (made) => `repository 77\nowner 55\nmade ${made}\n`;
const COMMIT = again((d) => writeFileSync(join(d, 'house/github.txt'), github('2026-08-23')));
const ACCOUNT = '123456789012';
const ROOT = `arn:aws:iam::${ACCOUNT}`;
const POLICY = `${ROOT}:policy/house-agent`;
const PROVIDER = `${ROOT}:oidc-provider/token.actions.githubusercontent.com`;
const RIGHTS = JSON.parse(readFileSync(new URL('../agent_policy.json', import.meta.url), 'utf8'));

// The stand-in. $CLOUD/account is what is there; no: "<operation>|<how often>|<word>|<message>".
const AWS = `#!${process.execPath}
const fs = require('fs');
const args = process.argv.slice(2), [service, op] = args, C = process.env.CLOUD;
fs.appendFileSync(C + '/calls', args.join(' ') + '\\n');
const a = JSON.parse(fs.readFileSync(C + '/account'));
const save = () => fs.writeFileSync(C + '/account', JSON.stringify(a));
const no = (word, message = 'x') => { save(); process.stderr.write('\\naws: [ERROR]: An error occurred (' + word + ') when calling the X operation: ' + message + '\\n'); process.exit(254); };
const of = (name) => { const i = args.findIndex((x) => x === name || x.startsWith(name + '=')); return i < 0 ? undefined : args[i].includes('=') && args[i].startsWith(name + '=') ? args[i].slice(name.length + 1) : args[i + 1]; };
const file = (name) => JSON.parse(fs.readFileSync(of(name).replace('file://', ''), 'utf8'));
const out = (x) => { save(); process.stdout.write(x === undefined ? '' : [x].flat().map((v) => (v === true ? 'True' : v === false ? 'False' : v === null ? 'None' : v)).join('\\t') + '\\n'); process.exit(0); };
const r = a.no.find((n) => n[0] === op && n[1] !== 0);
if (r) { r[1]--; no(r[2], r[3]); }
if (service === 'freetier' ? of('--region') !== 'us-east-1' : of('--region') !== 'ap-south-1') no('EndpointError');
const role = () => a.role ?? no('NoSuchEntity'), policy = () => a.policy ?? no('NoSuchEntity'), provider = () => a.provider ?? no('NoSuchEntity');
const list = (l) => (l.length ? out(l) : out());
({
  'sts get-caller-identity': () => out(['${ACCOUNT}', a.who]),
  'ec2 describe-instances': () => list(a.machines), 'ec2 describe-addresses': () => list(a.addresses),
  'iam get-open-id-connect-provider': () => list(provider().clients),
  'iam list-open-id-connect-provider-tags': () => list(provider().tag ? [provider().tag] : []),
  'iam create-open-id-connect-provider': () => { a.provider = { url: of('--url'), clients: [of('--client-id-list')], tag: of('--tags').split('Value=')[1] }; out('x'); },
  'iam add-client-id-to-open-id-connect-provider': () => { provider().clients.push(of('--client-id')); out(); },
  'iam delete-open-id-connect-provider': () => { delete a.provider; out(); },
  'iam get-policy': () => out('v' + policy().on),
  'iam get-policy-version': () => { if (of('--output') !== 'json') no('text'); process.stdout.write(JSON.stringify(policy().versions[of('--version-id')])); },
  'iam list-policy-versions': () => list(Object.keys(policy().versions).filter((v) => v !== 'v' + policy().on)),
  'iam delete-policy-version': () => { delete policy().versions[of('--version-id')]; out(); },
  'iam create-policy': () => { a.policy = { on: 1, versions: { v1: file('--policy-document') } }; out('x'); },
  'iam create-policy-version': () => { if (Object.keys(policy().versions).length > 4) no('LimitExceeded'); a.policy.on++; a.policy.versions['v' + a.policy.on] = file('--policy-document'); out('x'); },
  'iam delete-policy': () => { if (a.role || Object.keys(policy().versions).length > 1) no('DeleteConflict'); delete a.policy; out(); },
  'iam get-role': () => { role(); if (of('--output') === 'json') process.stdout.write(JSON.stringify({ RoleName: 'house-agent', MaxSessionDuration: a.role.max, AssumeRolePolicyDocument: a.role.trust, ...(a.role.ceiling ? { PermissionsBoundary: { PermissionsBoundaryArn: a.role.ceiling } } : {}) })); else out('x'); },
  'iam create-role': () => { policy(); provider(); a.role = { trust: file('--assume-role-policy-document'), ceiling: of('--permissions-boundary'), max: Number(of('--max-session-duration')), rights: [], own: [] }; out('x'); },
  'iam update-assume-role-policy': () => { role().trust = file('--policy-document'); out(); },
  'iam update-role': () => { role().max = Number(of('--max-session-duration')); out('x'); },
  'iam put-role-permissions-boundary': () => { role().ceiling = of('--permissions-boundary'); out(); },
  'iam list-attached-role-policies': () => list(role().rights), 'iam list-role-policies': () => list(role().own),
  'iam attach-role-policy': () => { role().rights.push(of('--policy-arn')); out(); },
  'iam detach-role-policy': () => { role().rights = role().rights.filter((p) => p !== of('--policy-arn')); out(); },
  'iam delete-role-policy': () => { role().own = role().own.filter((p) => p !== of('--policy-name')); out(); },
  'iam delete-role': () => { if (role().rights.length + role().own.length) no('DeleteConflict'); delete a.role; out(); },
  'iam get-account-summary': () => out([a.keys, a.mfa]),
  'ec2 get-ebs-encryption-by-default': () => out(a.encrypts), 'ec2 enable-ebs-encryption-by-default': () => { a.encrypts = true; out(true); }, 'ec2 disable-ebs-encryption-by-default': () => { a.encrypts = false; out(false); },
  'kms describe-key': () => { if (of('--key-id') !== 'alias/aws/ebs') no('NotFoundException'); a.key = true; out('x'); },
  'ec2 get-instance-metadata-defaults': () => out(a.door), 'ec2 modify-instance-metadata-defaults': () => { a.door = [of('--http-tokens'), of('--http-put-response-hop-limit')]; out(true); },
  's3control get-public-access-block': () => (a.files ? out([true, true, true, true]) : no('NoSuchPublicAccessBlockConfiguration')),
  's3control put-public-access-block': () => { a.files = of('--public-access-block-configuration'); out(); }, 's3control delete-public-access-block': () => { delete a.files; out(); },
  'ec2 describe-vpcs': () => list(a.vpc ? ['vpc-1'] : []), 'ec2 create-default-vpc': () => { a.vpc = true; out('x'); },
  'freetier get-account-plan-state': () => out(['FREE', 'ACTIVE', '100.0', '2027-06-25T06:25:00+00:00']),
  'service-quotas get-service-quota': () => out(a.cores), 'service-quotas list-requested-service-quota-change-history-by-quota': () => list(a.asked),
  'service-quotas request-service-quota-increase': () => { a.asked.push(of('--desired-value')); out('x'); },
}[service + ' ' + op] ?? (() => { process.stderr.write('the stand-in does not know ' + service + ' ' + op); process.exit(252); }))();
`;
// (GitHub's answer about the repository, or none)
const CURL = `#!/bin/bash
[ -s "$CLOUD/github" ] || exit 22
while [ $# -gt 0 ]; do [ "$1" != -o ] || cp "$CLOUD/github" "$2"; shift; done
`;

function account(more = {}, github = '{"id":77,"owner":{"id":55},"full_name":"Owner/Repo"}') {
  const T = folder();
  mkdirSync(join(T, 'bin'));
  writeFileSync(join(T, 'account'), JSON.stringify({ who: `${ROOT}:root`, no: [], machines: [], addresses: [], keys: 0, mfa: 1, encrypts: false, door: [null, null], vpc: true, cores: '5.0', asked: [], ...more }));
  writeFileSync(join(T, 'github'), github);
  for (const [k, v] of Object.entries({ aws: AWS, curl: CURL })) {
    writeFileSync(join(T, 'bin', k), v);
    chmodSync(join(T, 'bin', k), 0o755);
  }
  return {
    now: () => JSON.parse(readFileSync(join(T, 'account'), 'utf8')),
    set: (change) => writeFileSync(join(T, 'account'), JSON.stringify({ ...JSON.parse(readFileSync(join(T, 'account'), 'utf8')), ...change })),
    paste(what = '', commit = COMMIT) {
      writeFileSync(join(T, 'calls'), '');
      const line = `cd "$(mktemp -d)" && git init -q && git remote add origin ${REPO} && git fetch -q --depth 1 --filter=blob:none origin ${commit} && git checkout -q ${commit} -- LoneWolfArena/server/house && bash LoneWolfArena/server/house/login.sh ${what}\n`;
      const r = spawnSync('bash', ['-c', line], { encoding: 'utf8', timeout: 600000, env: { PATH: `${join(T, 'bin')}:/usr/bin:/bin`, CLOUD: T, HOME: T, TMPDIR: T, PAUSE: '0', GIT_CONFIG_COUNT: '2', GIT_CONFIG_KEY_0: `url.file://${dir}.insteadOf`, GIT_CONFIG_VALUE_0: REPO, GIT_CONFIG_KEY_1: 'safe.directory', GIT_CONFIG_VALUE_1: '*' } });
      const calls = readFileSync(join(T, 'calls'), 'utf8').trim().split('\n').filter(Boolean);
      if (process.env.AWS_CALLS) appendFileSync(process.env.AWS_CALLS, `${calls.map((c) => c.replace('agent (login.sh)', 'agent')).join('\n')}\n`);
      return { code: r.status, said: `${r.stdout}${r.stderr}`, last: r.stdout.trimEnd().split('\n').at(-1), calls, makes: calls.map((c) => c.split(' ')[1]).filter((c) => !/^(get|describe|list)-/.test(c)) };
    },
  };
}

test('one paste: the login without a key, only for this repository and its main, with a ceiling; the same line again changes nothing', () => {
  const a = account();
  const r = a.paste();
  assert.equal(r.code, 0, r.said);
  assert.equal(r.last, `READY ${ACCOUNT}`);
  const { role, policy, provider, encrypts, door, files, key } = a.now();
  assert.deepEqual(provider, { url: 'https://token.actions.githubusercontent.com', clients: ['sts.amazonaws.com'], tag: 'login' });
  assert.deepEqual(policy.versions, { v1: RIGHTS });
  assert.deepEqual([role.ceiling, role.rights, role.max], [POLICY, [POLICY], 3600], 'its rights are their own ceiling');
  const at = 'token.actions.githubusercontent.com:';
  assert.deepEqual(role.trust, { Version: '2012-10-17', Statement: [{ Effect: 'Allow', Principal: { Federated: PROVIDER }, Action: 'sts:AssumeRoleWithWebIdentity', Condition: { StringEquals: {
    [`${at}aud`]: 'sts.amazonaws.com', [`${at}sub`]: 'repo:Owner@55/Repo@77:ref:refs/heads/main', [`${at}repository_id`]: '77', [`${at}repository_owner_id`]: '55', [`${at}ref`]: 'refs/heads/main' } } }] });
  assert.deepEqual([encrypts, door, files, key], [true, ['required', '1'], 'BlockPublicAcls=true,IgnorePublicAcls=true,BlockPublicPolicy=true,RestrictPublicBuckets=true', true]);
  assert.match(r.said, /The Free plan: nothing can be charged\. Credit left: 100\.0 US dollars\. It ends on 2027-06-25 at the latest\./);
  assert.match(r.said, /may use: 5\. Our machine needs 2: enough\./);
  assert.match(r.said, /no access key: good\.[^]*second step: good\./);
  assert.match(r.said, new RegExp(`https://github\\.com/Owner/Repo/settings/secrets/actions/new\\nName: +HOUSE_ACCOUNT\\nSecret: +${ACCOUNT}\\n`));
  assert.ok(!r.makes.some((m) => /run-|allocate|access-key|create-user|login-profile|budget/.test(m)), 'no machine, no user, no key');
  const second = a.paste();
  assert.equal(second.last, r.last);
  assert.deepEqual(second.makes, [], second.said);
  assert.match(second.said, /Nothing was changed: all was so already\./);
  assert.doesNotMatch(second.said, /done now/);
});

test('GitHub\'s two forms: with the numbers for a repository made after 15 July 2026, without them for an older one, never both', () => {
  const old = again((d) => writeFileSync(join(d, 'house/github.txt'), github('2024-01-02')));
  const a = account();
  assert.equal(a.paste('', old).code, 0);
  const sub = () => a.now().role.trust.Statement[0].Condition.StringEquals['token.actions.githubusercontent.com:sub'];
  assert.equal(sub(), 'repo:Owner/Repo:ref:refs/heads/main');
  // the next paste puts the right one in its place
  const r = a.paste();
  assert.equal(sub(), 'repo:Owner@55/Repo@77:ref:refs/heads/main');
  assert.deepEqual(r.makes, ['update-assume-role-policy']);
  // without GitHub's answer the name of the line is taken; and a repository with other numbers is none of ours
  const b = account({}, '');
  assert.equal(b.paste().code, 0);
  assert.match(JSON.stringify(b.now().role.trust), /repo:owner@55\/repo@77:ref/);
  const c = account({}, '{"id":78,"owner":{"id":55},"full_name":"owner/repo"}');
  const no = c.paste();
  assert.deepEqual([no.code, no.makes], [1, []]);
  assert.match(no.last, /^LOGIN STOPPED at: 1: .*: the repository of this line is another one than github\.txt says$/);
});

test('what was changed by hand is put right, and nothing else is touched', () => {
  const a = account();
  a.paste();
  const was = a.now();
  a.set({ role: { ...was.role, trust: { Version: '2012-10-17', Statement: [] }, max: 43200, ceiling: undefined, rights: ['arn:other'] }, provider: { ...was.provider, clients: ['other'] },
    policy: { on: 5, versions: { v1: {}, v2: {}, v3: {}, v4: {}, v5: { Statement: [] } } }, encrypts: false, door: ['optional', '2'], files: undefined, vpc: false });
  const r = a.paste();
  assert.equal(r.code, 0, r.said);
  const now = a.now();
  assert.deepEqual([now.role.trust, now.role.max, now.role.ceiling, now.role.rights], [was.role.trust, 3600, POLICY, ['arn:other', POLICY]]);
  assert.deepEqual([now.provider.clients, now.policy.versions[`v${now.policy.on}`], now.encrypts, now.door, now.files, now.vpc], [['other', 'sts.amazonaws.com'], RIGHTS, true, ['required', '1'], was.files, true]);
  assert.deepEqual(a.paste().makes, []);
});

test('one processor thread: AWS is asked for 5, once', () => {
  const a = account({ cores: '1.0' });
  const r = a.paste();
  assert.equal(r.last, `READY ${ACCOUNT}`);
  assert.deepEqual(a.now().asked, ['5']);
  assert.match(r.said, /AWS is asked for 5 processor threads\. This account may use 1, and our machine needs 2/);
  const twice = a.paste();
  assert.deepEqual(a.now().asked, ['5']);
  assert.match(twice.said, /AWS was asked for more already/);
});

test('a key of the root user and a missing second step are said in plain words', () => {
  const r = account({ keys: 1, mfa: 0 }).paste();
  assert.match(r.said, /THE ROOT USER HAS AN ACCESS KEY/);
  assert.match(r.said, /THE ROOT LOGIN HAS NO SECOND STEP/);
  assert.match(account({ no: [['get-account-summary', -1, 'AccessDenied']] }).paste().said, /AWS does not say whether the root user has an access key/);
});

test('what a new account does not have yet: the protections are said and the login stands; the login itself is not half done', () => {
  const a = account({ no: ['enable-ebs-encryption-by-default', 'modify-instance-metadata-defaults', 'put-public-access-block', 'describe-key', 'describe-vpcs', 'get-service-quota', 'get-account-plan-state'].map((o) => [o, -1, 'OptInRequired', `not for ${ACCOUNT}`]) });
  const r = a.paste();
  assert.deepEqual([r.code, r.last], [0, `READY ${ACCOUNT}`], r.said);
  assert.equal(r.said.match(/NOT YET: /g).length, 5, r.said);
  assert.match(r.said, /5 things AWS did not do yet/);
  assert.match(r.said, /AWS does not say which plan the account has/);
  a.set({ no: [] });
  assert.match(a.paste().said, /every new disk is encrypted/);
  assert.equal(a.now().encrypts, true);
  for (const op of ['create-open-id-connect-provider', 'create-policy', 'create-role', 'attach-role-policy', 'get-role', 'get-policy', 'get-open-id-connect-provider']) {
    const b = account({ no: [[op, -1, 'AccessDenied', `User: ${ROOT}:root is not authorized`]] });
    const no = b.paste();
    assert.equal(no.code, 1, op);
    assert.match(no.last, /^LOGIN STOPPED at: 2: the agent's login: no password, no key: AccessDenied: /, op);
    assert.ok(!no.last.includes(ACCOUNT), 'the line for the chat has no number');
    b.set({ no: [] });
    assert.equal(b.paste().last, `READY ${ACCOUNT}`, `${op}: the same line goes on`);
  }
  // (made a moment ago, and not seen everywhere yet)
  assert.equal(account({ no: [['create-role', 2, 'MalformedPolicyDocument'], ['attach-role-policy', 3, 'NoSuchEntity']] }).paste().last, `READY ${ACCOUNT}`);
});

test('only the root user, and only a whole line', () => {
  const a = account({ who: `${ROOT}:user/somebody` });
  const r = a.paste();
  assert.deepEqual([r.code, r.makes], [1, []]);
  assert.match(r.last, /you are not logged in as the root user$/);
  const b = account().paste('awai');
  assert.deepEqual([b.code, b.calls], [1, []]);
});

test('away takes the login back, and only what is ours; away all also the protections; not while a machine is there', () => {
  const a = account();
  a.paste();
  a.set({ machines: ['i-1'] });
  const no = a.paste('away');
  assert.deepEqual([no.code, no.makes], [1, []]);
  assert.match(no.said, /First take it back with this line[^]*aws\.sh away/);
  a.set({ machines: [], role: { ...a.now().role, own: ['by-hand'] } });
  a.now();
  const r = a.paste('away');
  assert.equal(r.code, 0, r.said);
  const now = a.now();
  assert.deepEqual([now.role, now.policy, now.provider, now.encrypts], [undefined, undefined, undefined, true]);
  assert.match(r.last, /^LOGIN AWAY: the agent has no login any more\. 3 things were changed$/);
  assert.deepEqual(a.paste('away').makes, []);
  a.paste();
  assert.equal(a.paste('away all').code, 0);
  assert.deepEqual([a.now().encrypts, a.now().door, a.now().files], [false, ['no-preference', '-1'], undefined]);
  const other = account({ provider: { clients: ['sts.amazonaws.com'], tag: '' } });
  other.paste();
  assert.match(other.paste('away').said, /somebody else has set that up/);
  assert.ok(other.now().provider);
});

test('what the kit publishes says which repository it is', () => {
  assert.match(readFileSync(new URL('../github.txt', import.meta.url), 'utf8'), /\nrepository \d+\nowner \d+\nmade 20\d\d-\d\d-\d\d\n$/);
});
