// The start text, and what a machine makes of it (../start.sh, ../machine/setup.sh): in a folder, with stand-ins.
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { chmodSync, readFileSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { test } from 'node:test';
import { numbersOf, rightFor } from '../../world/procs.mjs';
import { newPair, open } from '../seal.mjs';
import { LIMIT, textOf } from '../start.mjs';
import { API, HOST, REPO, machine, repository, up } from './machine.mjs';

const OP = { seal: newPair('seal'), sign: newPair('sign') };
const PUBLIC = `# public\nseal ${OP.seal.pub}\nsign ${OP.sign.pub}\n`;
const COMMIT = '0123456789abcdef0123456789abcdef01234567';
const whole = (more) => textOf({ name: 'g1', host: HOST, api: API, repo: REPO, commit: COMMIT, operator: PUBLIC, ...more });

test('the start text holds what it was given, nothing secret, and fits every provider\'s field', () => {
  const text = whole({ cores: 2, free: 200 });
  assert.ok(Buffer.byteLength(text) < LIMIT / 2, `${Buffer.byteLength(text)} bytes`);
  assert.match(text, /^#!\/bin\/bash\n/);
  assert.doesNotMatch(text, /@[A-Z_]+@/);
  for (const line of ['NAME=g1', `HOST=${HOST}`, `API=${API}`, `REPO=${REPO}`, `COMMIT=${COMMIT}`, 'CORES=2', 'FREE_GB=200', 'HOURS=', `SEAL=${OP.seal.pub}`, `SIGN=${OP.sign.pub}`, 'CERTS=', 'JOINED=no',
    'ORDERS=https://raw.githubusercontent.com/owner/repo/main/LoneWolfArena/server/house/orders/g1.txt',
    'RESERVE=https://api.github.com/repos/owner/repo/contents/LoneWolfArena/server/house/orders/g1.txt?ref=main']) assert.ok(text.includes(`\n${line}\n`), line);
  for (const secret of [OP.seal.key, OP.sign.key, 'MATCH_TICKET_KEY', 'MATCH_FULL_AT']) assert.ok(!text.includes(secret), 'nothing secret in it');
  assert.equal(spawnSync('bash', ['-n'], { input: text }).status, 0);
  assert.ok(whole({ mail: 'who@example.in' }).includes('\nCERTS=email who@example.in\n'));
});

test('a value that has not its form does not come into the text', () => {
  for (const [k, v] of [
    ['name', 'G1'], ['name', 'g'], ['name', 'g1;reboot'], ['host', 'one'], ['host', 'a.b\nJOINED=yes'], ['host', 'A.in'], ['api', 'http://api.example.in'], ['api', 'https://api.example.in/x'],
    ['commit', COMMIT.slice(1)], ['commit', 'main'], ['cores', '0'], ['cores', '2;'], ['free', 'much'], ['hours', '0'], ['hours', '73'], ['hours', '6;'], ['operator', 'seal AAAA'], ['operator', ''], ['mail', 'nobody'], ['orders', 'http://x.example.in/o'],
    ['orders', 'https://x.example.in/$(id)'], ['reserve', 'ftp://x'], ['repo', `git${'@'}github.com:owner/repo.git`],
  ]) assert.throws(() => whole({ [k]: v }), Error, `${k}: ${v}`);
});

test('the form of the text by itself does nothing', () => {
  const r = spawnSync('bash', [new URL('../start.sh', import.meta.url).pathname], { encoding: 'utf8', env: { PATH: '/usr/bin:/bin', ROOT: '/nowhere-at-all' } });
  assert.equal(r.status, 2);
  assert.match(r.stderr, /only the form/);
});

test('a machine for tests switches itself off: its clock stands before all else, and one without hours has none', () => {
  const m = machine({ operator: OP, hours: 6 });
  const s = m.run('start');
  assert.equal(s.code, 0, s.said);
  assert.deepEqual(s.calls, ['systemctl daemon-reload', 'systemctl enable --now house-clock.timer', 'systemctl daemon-reload', 'systemctl enable house.service', 'systemctl restart --no-block house.service']);
  assert.match(m.read('/etc/systemd/system/house-clock.timer'), /^\[Timer\]\nOnBootSec=6h\n/);
  assert.match(m.read('/etc/systemd/system/house-clock.service'), /\nExecStart=\/usr\/bin\/systemctl poweroff -i\n/);
  m.run('begin');
  // it says so (the machine is on since an hour), and no restart by night winds the clock up again
  m.run('minute', ['facts']);
  const ends = Number(/^ends (\d+)$/m.exec(m.read('facts/host'))[1]);
  assert.ok(Math.abs(ends - Date.now() / 1000 - 5 * 3600) < 120, `${ends}`);
  m.write('/run/reboot-required', '');
  m.write('seen/match', `${Math.floor(Date.now() / 1000)} 0 0 0\n`);
  writeFileSync(join(m.T, 'bin/date'), '#!/bin/bash\n[ "$*" != "-u +%H" ] || { echo 22; exit; }\nexec /usr/bin/date "$@"\n');
  chmodSync(join(m.T, 'bin/date'), 0o755);
  assert.ok(!m.run('night').calls.includes('systemctl reboot'));
  m.write('house.env', m.read('house.env').replace('HOURS=6', 'HOURS='));
  assert.ok(m.run('night').calls.includes('systemctl reboot'), 'and the one for players has its restart');
  m.run('minute', ['facts']);
  assert.doesNotMatch(m.read('facts/host'), /^ends /m);
});

test('a new machine: no SSH first, the kit by its commit, Docker by its key, the match server up, the keys in the box', () => {
  const m = machine({ operator: OP });
  const s = m.run('start');
  assert.equal(s.code, 0, s.said);
  assert.deepEqual(s.calls, ['systemctl daemon-reload', 'systemctl enable house.service', 'systemctl restart --no-block house.service']);
  assert.equal(m.mode('house.env'), '600');
  assert.equal(m.mode('/opt/house'), '700');
  assert.match(m.read('/etc/systemd/system/house.service'), /ExecStart=\/opt\/house\/begin\.sh\nRestart=on-failure\n/);

  const b = m.run('begin');
  assert.equal(b.code, 0, b.said);
  const at = (what) => {
    const i = b.calls.findIndex((c) => what.test(c));
    assert.ok(i >= 0, `${what} in\n${b.calls.join('\n')}`);
    return i;
  };
  const order = [/^systemctl disable --now ssh\.socket ssh\.service$/, /^systemctl mask ssh\.socket ssh\.service$/, /^curl .*download\.docker\.com/, /^gpg /, /^apt-get .*install .*docker-ce /, /^systemctl enable --now chrony/, /^swapon /,
    /^iptables -N HOUSE-IN$/, /^docker compose .* pull /, /^docker compose .* up -d/, /^docker run .*seal\.mjs seal$/, /^docker run .*check\.mjs --inside$/].map(at);
  assert.deepEqual(order, [...order].sort((x, y) => x - y), 'in this order');
  assert.equal(m.read('/run/house.state'), `done ${repository().first}\n`);
  assert.match(m.read('/dev/console'), /^house: done /m, 'the provider\'s console says where it is');
  // the compose texts of that commit, in their order, and the four files of variables
  assert.match(b.calls[at(/ up -d/)], /^docker compose -p house --env-file \S+house\.env --env-file \S+keys\.env --env-file \S+limits\.env --env-file \S+run\.env -f \S+world\/match_only\.yaml -f \S+world\/many\.yaml -f \S+house\/house\.yaml up -d --remove-orphans$/);
  // the kit is there, and only it
  assert.ok(m.has('now/house/machine/setup.sh') && m.has('now/world/match_only.yaml') && !m.has(`at/${repository().first}/LoneWolfArena/app`));

  // its keys: born here, readable by root only, and sealed for the operator alone
  const keys = m.env('keys.env');
  assert.match(keys.MATCH_TICKET_KEY, /^[0-9a-f]{64}$/);
  assert.match(keys.MATCH_SERVER_KEY_NODE, /^[0-9a-f]{64}$/);
  assert.notEqual(keys.MATCH_TICKET_KEY, keys.MATCH_SERVER_KEY_NODE);
  for (const f of ['keys.env', 'own.key', 'limits.env', 'run.env']) assert.equal(m.mode(f), '600', f);
  const opened = open(OP.seal.key, 'keys of g1', m.read('facts/keys')).toString();
  assert.equal(opened, `${m.read('keys.env')}OWN=${m.read('own.pub')}`);
  assert.throws(() => open(newPair('seal').key, 'keys of g1', m.read('facts/keys')));
  for (const secret of Object.values(keys)) assert.ok(!b.said.includes(secret) && !m.calls.join('\n').includes(secret), 'no key on a command line or in the journal');

  // not joined: the live wa-api hears nothing, and no player comes here
  const run = m.env('run.env');
  assert.equal(run.MATCH_API_URL, 'http://127.0.0.1:8090');
  assert.equal(run.ASK, '/house/mm');
  assert.equal(run.WITH, `--import /code/${repository().first}/LoneWolfArena/server/house/nobody.mjs`);
  assert.match(m.read('facts/check'), new RegExp(`^\\d+ good ${repository().first}\n`));

  // a second start leaves alone what is as it should be
  const again = m.run('begin');
  assert.equal(again.code, 0, again.said);
  assert.deepEqual(again.calls.filter((c) => /apt-get|daemon-reload|genpkey|mkswap|seal\.mjs|restart/.test(c)), []);
  assert.deepEqual(m.env('keys.env'), keys);
});

test('updates come at night, and only the kit\'s own hand restarts the machine', () => {
  const m = up();
  assert.match(m.read('/etc/apt/apt.conf.d/52house'), /Automatic-Reboot "false"/);
  assert.match(m.read('/etc/systemd/system/apt-daily-upgrade.timer.d/house.conf'), /^OnCalendar=\nOnCalendar=\*-\*-\* 22:05:00 UTC$/m);
  assert.match(m.read('/etc/systemd/system/house-night.timer'), /22:20\/5:00 UTC\nOnCalendar=\*-\*-\* 23:00\/5:00 UTC\n/);
  if (spawnSync('systemd-analyze', ['--version']).status === 0) {
    for (const when of ['*-*-* 22:20/5:00 UTC', '*-*-* 23:00/5:00 UTC', '*-*-* 22:05:00 UTC']) assert.equal(spawnSync('systemd-analyze', ['calendar', when]).status, 0, when);
  }
});

test('Docker\'s signing key with another fingerprint: nothing is installed, and the state says where it stopped', () => {
  const m = machine({ dockerKey: '0000000000000000000000000000000000000000' });
  m.run('start');
  const r = m.run('begin');
  assert.equal(r.code, 1);
  assert.match(m.read('/run/house.state'), /^FAILED at: 4 Docker, its key first/);
  assert.ok(!r.calls.some((c) => c.startsWith('apt-get')));
  assert.ok(!m.has('/etc/apt/keyrings/docker.asc'));
});

test('a new machine that is busy with its own first update: the setup waits for the packages, and does not call that a fault', () => {
  const m = machine();
  m.set('held', '3\n');
  m.run('start');
  const r = m.run('begin');
  assert.equal(r.code, 0, r.said);
  assert.doesNotMatch(r.said, /FAILED/);
  assert.equal(m.read('/run/house.state'), `done ${repository().first}\n`);
  // and one that never lets go of them is a fault, said where it is; the service then tries it all again
  const never = machine();
  never.set('held', '999\n');
  never.run('start');
  assert.notEqual(never.run('begin').code, 0);
  assert.match(never.read('/run/house.state'), /^FAILED at: 4 Docker, its packages/);
});

test('a line that falls silent does not hold the machine for ever: it ends, says where, and all is tried again', () => {
  const m = up();
  m.set('silent', '');
  assert.notEqual(m.run('begin', [], { PULL_S: '1' }).code, 0);
  assert.match(m.read('/run/house.state'), /^FAILED at: 8 the images/);
  m.set('silent', null);
  assert.equal(m.run('begin').code, 0);
  // and git ends a fetch by itself after a minute in which next to nothing came
  const git = m.read(`at/${repository().first}/.git/config`);
  assert.match(git, /^\tlowSpeedLimit = 1000$/im);
  assert.match(git, /^\tlowSpeedTime = 60$/im);
});

test('another system than Ubuntu 24.04 is said at once', () => {
  const m = machine();
  m.run('start');
  m.write('/etc/os-release', 'NAME="Debian GNU/Linux"\nVERSION_ID="12"\n');
  assert.equal(m.run('begin').code, 1);
  assert.match(m.read('/run/house.state'), /^FAILED at: 2 this is Ubuntu 24\.04/);
});

test('the firewall inside: nobody speaks to the machine itself, names still resolve, one address has its limit', () => {
  const m = up();
  const rules = readFileSync(`${m.T}/iptables`, 'utf8').split('\n');
  assert.ok(rules.includes('-I INPUT -j HOUSE-IN') && rules.includes('-I DOCKER-USER -j HOUSE-NET'));
  assert.equal(rules.filter((l) => l.startsWith('-A HOUSE-IN')).at(-1), '-A HOUSE-IN -j DROP');
  // the address where a provider tells about the machine is shut, but the question for a name passes
  assert.ok(rules.includes('-A HOUSE-NET -d 169.254.169.254 -p tcp ! --dport 53 -j DROP') && rules.includes('-A HOUSE-NET -d 169.254.169.254 -p udp ! --dport 53 -j DROP'));
  assert.ok(rules.some((l) => /connlimit-above 600/.test(l)) && rules.some((l) => /hashlimit-above 50\/second --hashlimit-burst 400/.test(l)));
  assert.equal(m.read('fire'), 'set\n');
  // run again: the same rules once
  m.run('begin');
  assert.deepEqual(readFileSync(`${m.T}/iptables`, 'utf8').split('\n').sort(), rules.sort());
  // a kernel that cannot count connections: the rest stands, and it is said
  const poor = machine();
  poor.set('no-connlimit', '');
  poor.up();
  assert.match(poor.read('fire'), /^not whole: iptables .*connlimit/);
});

test('the numbers for the match server are those of world/procs.mjs, on every size of machine', () => {
  const m = up();
  const compose = readFileSync(new URL('../../world/match_only.yaml', import.meta.url), 'utf8');
  for (const cores of [1, 2, 3, 4, 6, 8, 16, 32]) {
    const r = spawnSync('bash', ['-c', `. ${m.path('now/house/machine/lib.sh')}; numbers`], { encoding: 'utf8', env: { PATH: `${m.T}/bin:/usr/bin:/bin`, T: m.T, ROOT: m.root, CORES: String(cores) } });
    const mine = Object.fromEntries(r.stdout.trim().split('\n').map((l) => l.split('=')));
    for (const [k, v] of Object.entries(numbersOf({ procs: rightFor(cores), cores, compose }))) assert.equal(parseFloat(mine[k]), parseFloat(v), `${k} for ${cores} cores`);
  }
});
