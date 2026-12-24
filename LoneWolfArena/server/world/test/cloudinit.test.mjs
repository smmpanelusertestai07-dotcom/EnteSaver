// node --test world/test/cloudinit.test.mjs: the start-up text of a machine (cloudinit.mjs), and its shell
// parts really run, twice, in a folder of their own with stand-ins for the system's programs that write down
// how they were called. No network, no Docker, nothing outside that folder.
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { chmodSync, existsSync, mkdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { gunzipSync } from 'node:zlib';
import { DOCKER_KEY, LIMITS, STATE, packed, setupText, startUp } from '../cloudinit.mjs';
import { filesOf, folder, machineOf } from './folder.mjs';

const COMPOSE = readFileSync(fileURLToPath(new URL('../compose.yaml', import.meta.url)), 'utf8');
const COMMIT = 'a'.repeat(40);
const GATE = 'gate0'.repeat(6);
const REPO = 'https://github.com/someone/something.git';
const AZURE = { provider: 'azure', compose: COMPOSE, vars: { HOST: 'machine.example.test', COMMIT, REPO } };
const LINODE = { provider: 'linode', compose: COMPOSE, vars: { GATE, COMMIT, REPO } };

test('both providers\' limits hold, and nothing secret is in the text of Azure', () => {
  for (const o of [AZURE, LINODE]) {
    const text = startUp(o);
    assert.ok(text.startsWith('#cloud-config\n'));
    assert.ok(Buffer.byteLength(text) <= LIMITS[o.provider], `${o.provider}: ${Buffer.byteLength(text)} bytes`);
    assert.ok(/^[\x20-\x7e\n]*$/.test(text), 'plain characters only');
  }
  assert.deepEqual(LIMITS, { azure: 65535, linode: 16384 });
  assert.throws(() => startUp({ ...AZURE, vars: { ...AZURE.vars, GATE } }), /no secret/);
  assert.throws(() => startUp({ ...LINODE, vars: { COMMIT, REPO } }), /GATE/);
  for (const k of ['HOST', 'COMMIT', 'REPO']) assert.throws(() => startUp({ ...AZURE, vars: { ...AZURE.vars, [k]: undefined } }), new RegExp(`^Error: ${k} is missing`));
  assert.throws(() => startUp({ ...LINODE, compose: Array.from({ length: 20000 }, (_, i) => Math.imul(i, 2654435761) >>> 0).join(' ') }), /bytes, .* takes 16384/);
});

test('a value that could be more than a value is refused', () => {
  for (const [name, bad] of [
    ['HOST', 'a.b\nGATE=x'], ['HOST', 'machine'], ['HOST', '$(id).test'], ['COMMIT', 'main'], ['REPO', 'https://user:word@host/a/b'], ['REPO', 'https://h/a b'],
    ['MAIL', 'a@b.test }'], ['MAIL', 'nobody'], ['OTHER', 'x'],
    ['HOST', 'a.test b'], ['COMMIT', 'abc1234'], ['COMMIT', 'a'.repeat(41)], ['COMMIT', 'A'.repeat(40)], ['REPO', 'http://h/a/b'], ['REPO', 'file:///a/b'], ['REPO', 'https://h/a;id'], ['MAIL', 'a@b.test\nGATE=x'],
    ['COMPOSE_PROFILES', '*'], ['COMPOSE_PROFILES', 'fill,other'], ['COMPOSE_PROFILES', ''], ['DUEL_GUN', 'dealt'], ['DUEL_GUN', 'deal\nGATE=x'],
  ]) assert.throws(() => startUp({ ...AZURE, vars: { ...AZURE.vars, [name]: bad } }), new RegExp(name), `${name} ${bad}`);
  for (const bad of ['g'.repeat(23), 'g'.repeat(41), 'G'.repeat(32), `${GATE}\nX=y`]) assert.throws(() => startUp({ ...LINODE, vars: { ...LINODE.vars, GATE: bad } }), /^Error: GATE has not the form/, bad);
});

test('letter by letter: what keeps the machine shut, up to date at night, small, and up again', () => {
  assert.equal(DOCKER_KEY, '9DC858229FC7DD38854AE2D88D81803C0EBFCD88', 'as Docker\'s own page prints it');
  const unit = '[Unit]\nDescription=The test world\nWants=network-online.target\nAfter=network-online.target docker.service\nStartLimitIntervalSec=0\n'
    + '[Service]\nType=oneshot\nRemainAfterExit=yes\nExecStart=/opt/world/setup.sh\nRestart=on-failure\nRestartSec=30\n[Install]\nWantedBy=multi-user.target\n';
  for (const [o, name, first, then] of [[AZURE, 'sent', '3m', '2m'], [LINODE, 'follow', '5m', '1m']]) {
    const text = startUp(o);
    assert.match(text, /\ntimezone: Etc\/UTC\nssh_pwauth: false\ndisable_root: true\nwrite_files:\n/);
    assert.ok(text.endsWith('\nruncmd:\n- [systemctl, daemon-reload]\n- [systemctl, enable, --now, --no-block, world.service]\n'));
    const files = filesOf(text);
    assert.deepEqual(Object.entries(files).map(([path, f]) => `${f.mode} ${path}`), [
      '0600 /opt/world/world.env', '0600 /opt/world/compose.yaml', '0700 /opt/world/setup.sh', '0644 /etc/systemd/system/world.service',
      `0700 /opt/world/${name}.sh`, `0644 /etc/systemd/system/world-${name}.service`, `0644 /etc/systemd/system/world-${name}.timer`,
    ]);
    assert.equal(files['/etc/systemd/system/world.service'].content, unit);
    assert.equal(files[`/etc/systemd/system/world-${name}.service`].content, `[Service]\nType=oneshot\nExecStart=/opt/world/${name}.sh\n`);
    assert.equal(files[`/etc/systemd/system/world-${name}.timer`].content, `[Timer]\nOnBootSec=${first}\nOnUnitInactiveSec=${then}\n[Install]\nWantedBy=timers.target\n`);
  }
  const m = machineOf(startUp(AZURE));
  const r = m.run();
  for (const c of ['systemctl disable --now ssh.socket ssh.service', 'systemctl mask ssh.socket ssh.service']) assert.ok(r.calls.includes(c), c);
  assert.equal(m.read('/etc/apt/apt.conf.d/52world'), 'APT::Periodic::Update-Package-Lists "1";\nAPT::Periodic::Unattended-Upgrade "1";\nUnattended-Upgrade::Allowed-Origins { "Docker:noble"; };\n'
    + 'Unattended-Upgrade::Automatic-Reboot "true";\nUnattended-Upgrade::Automatic-Reboot-WithUsers "true";\nUnattended-Upgrade::Automatic-Reboot-Time "22:00";\n');
  for (const [timer, time] of [['apt-daily', '20:30'], ['apt-daily-upgrade', '21:00']]) {
    assert.equal(m.read(`/etc/systemd/system/${timer}.timer.d/world.conf`), `[Timer]\nOnCalendar=\nOnCalendar=*-*-* ${time}:00 UTC\nRandomizedDelaySec=10m\n`);
  }
  assert.deepEqual(JSON.parse(m.read('/etc/docker/daemon.json')), {
    'log-driver': 'json-file', 'log-opts': { 'max-size': '2m', 'max-file': '2' }, 'live-restore': true, 'registry-mirrors': ['https://mirror.gcr.io'],
  });
  // no container reaches the two addresses where a provider tells a machine about itself (the second one is also its name server)
  assert.deepEqual(m.read('/rules').trim().split('\n').sort(), ['DOCKER-USER -d 168.63.129.16 -p tcp -m multiport --dports 80,32526 -j DROP', 'DOCKER-USER -d 169.254.169.254 -j DROP']);
  // (Docker's archive, or Ubuntu's own first updates, may be in the way at that very moment: both are waited for)
  assert.deepEqual(r.calls.filter((c) => /^(?:curl|apt-get) /.test(c)), [
    'curl -fsSL -m 60 --retry 5 --retry-all-errors -o /etc/apt/keyrings/docker.asc https://download.docker.com/linux/ubuntu/gpg',
    'apt-get -q -o Acquire::Retries=5 update',
    'apt-get -q -y -o Acquire::Retries=5 -o DPkg::Lock::Timeout=600 -o Dpkg::Options::=--force-confold --no-install-recommends install docker-ce docker-ce-cli containerd.io docker-compose-plugin chrony unattended-upgrades',
  ]);
  const kit = 'docker compose -p wolf-world --env-file world.env -f compose.yaml -f near.yaml';
  const all = [`${kit} pull -q --policy missing`, `${kit} --profile fill rm -sf fill`, `${kit} up -d --remove-orphans`];
  assert.deepEqual(r.calls.filter((c) => /^docker compose (?!version)/.test(c)), all);
  const l = machineOf(startUp(LINODE), { docker: true });
  writeFileSync(join(l.root, 'answer'), 'ipv4.public: 192.0.2.17/24\n');
  assert.deepEqual(l.run().calls.filter((c) => /^docker compose (?!version)/.test(c)), all.map((c) => c.replace(' -f near.yaml', '')));
});

test('the scripted players start with the world when they were asked for, and those of an earlier run go when they are not', () => {
  for (const [o, near] of [[AZURE, ' -f near.yaml'], [LINODE, '']]) {
    const m = machineOf(startUp({ ...o, vars: { ...o.vars, COMPOSE_PROFILES: 'fill', DUEL_GUN: 'deal' } }), { docker: true });
    writeFileSync(join(m.root, 'answer'), 'ipv4.public: 192.0.2.17/24\n');
    const does = () => {
      const r = m.run();
      assert.equal(r.code, 0, r.said);
      return r.calls.filter((c) => /^docker compose (?!version)/.test(c)).map((c) => c.replace(`docker compose -p wolf-world --env-file world.env -f compose.yaml${near} `, ''));
    };
    const [pull, up] = ['pull -q --policy missing', 'up -d --remove-orphans'];
    assert.match(m.read('/opt/world/world.env'), /^COMPOSE_PROFILES=fill\nDUEL_GUN=deal$/m);
    assert.deepEqual(does(), [pull, up]);
    // (they call the world by its public name, which leads to the machine's own door at Azure: as the check does)
    const door = (name) => `  ${name}: { extra_hosts: ["machine.example.test:host-gateway"] }\n`;
    if (near) assert.equal(m.read('/opt/world/near.yaml'), `services:\n${door('check')}${door('fill')}`);
    // not asked for any more: up alone would let them play on
    writeFileSync(join(m.root, 'opt/world/world.env'), m.read('/opt/world/world.env').replace(/^(?:COMPOSE_PROFILES|DUEL_GUN)=.*\n/gm, ''));
    assert.deepEqual(does(), [pull, '--profile fill rm -sf fill', up]);
    // the text of a commit from before they were there: nobody asks for a service it does not know
    writeFileSync(join(m.root, 'opt/world/compose.yaml'), COMPOSE.replace(/^ {2}fill:\n(?: {4}.*\n)+/m, ''));
    assert.deepEqual(does(), [pull, up]);
    if (near) assert.equal(m.read('/opt/world/near.yaml'), `services:\n${door('check')}`);
  }
});

test('the files: the kit\'s own compose text, and the variables for root only', () => {
  const files = filesOf(startUp(AZURE));
  assert.equal(files['/opt/world/compose.yaml'].content, COMPOSE);
  assert.equal(files['/opt/world/world.env'].content, `HOST=machine.example.test\nCOMMIT=${COMMIT}\nREPO=${REPO}\n`);
  assert.equal(files['/opt/world/world.env'].mode, '0600');
  assert.equal(files['/opt/world/setup.sh'].mode, '0700');
  assert.equal(files['/opt/world/setup.sh'].content, setupText('azure'), 'the text an update brings is the same one');
  assert.match(files['/etc/systemd/system/world.service'].content, /Restart=on-failure/);
  assert.equal(files['/opt/world/follow.sh'], undefined);
  const mail = filesOf(startUp({ ...AZURE, vars: { ...AZURE.vars, MAIL: 'someone@example.test' } }));
  assert.match(mail['/opt/world/world.env'].content, /^CERTS=email someone@example\.test$/m);
  const other = filesOf(startUp(LINODE));
  assert.equal(other['/opt/world/world.env'].content, `GATE=${GATE}\nCOMMIT=${COMMIT}\nREPO=${REPO}\n`);
  assert.equal(gunzipSync(Buffer.from(packed(COMPOSE), 'base64')).toString(), COMPOSE);
});

test('every shell part is sound (bash -n), and no line of the text opens a way in', () => {
  for (const o of [AZURE, LINODE]) {
    const text = startUp(o);
    for (const [path, f] of Object.entries(filesOf(text)).filter(([p]) => p.endsWith('.sh'))) {
      const r = spawnSync('bash', ['-n'], { input: f.content, encoding: 'utf8' });
      assert.equal(r.status, 0, `${path}: ${r.stderr}`);
    }
    assert.match(text, /^ssh_pwauth: false$/m);
    assert.doesNotMatch(text, /chpasswd|passwd:|lock_passwd: false|ssh_import_id/);
  }
});

test('the first start: Docker with its key looked at, updates at night, the gate made here, the world', () => {
  const m = machineOf(startUp(AZURE));
  const r = m.run();
  assert.equal(r.code, 0, r.said);
  assert.equal(m.read(STATE), `done ${COMMIT}\n`);
  const at = (re) => r.calls.findIndex((c) => re.test(c));
  assert.ok(at(/^gpg .*--show-keys/) >= 0 && at(/^gpg/) < at(/^apt-get .*install/), 'the key first');
  assert.match(r.calls[at(/^apt-get .*install/)], /docker-ce .*docker-compose-plugin.*chrony.*unattended-upgrades/);
  assert.ok(at(/^systemctl .*mask.*ssh/) >= 0);
  assert.ok(at(/^docker compose .*up -d/) > at(/^apt-get .*install/));
  assert.match(m.read('/etc/apt/sources.list.d/docker.sources'), /^URIs: https:\/\/download\.docker\.com\/linux\/ubuntu\nSuites: noble\n[^]*^Signed-By: \/etc\/apt\/keyrings\/docker\.asc$/m);
  const daemon = JSON.parse(m.read('/etc/docker/daemon.json'));
  assert.deepEqual(daemon['log-opts'], { 'max-size': '2m', 'max-file': '2' });
  assert.equal(daemon['live-restore'], true);
  assert.match(m.read('/etc/apt/apt.conf.d/52world'), /Automatic-Reboot-Time "22:00"/);
  for (const t of ['apt-daily', 'apt-daily-upgrade']) assert.match(m.read(`/etc/systemd/system/${t}.timer.d/world.conf`), /^OnCalendar=\nOnCalendar=\*-\*-\* 2[01]:\d\d:00 UTC$/m);
  const env = m.read('/opt/world/world.env');
  assert.match(env, /^GATE=[a-z0-9]{32}$/m);
  assert.match(m.read('/opt/world/near.yaml'), /^services:\n {2}check: \{ extra_hosts: \["machine\.example\.test:host-gateway"\] \}\n/);
  assert.ok(r.calls.some((c) => / -f compose\.yaml -f near\.yaml up -d /.test(c)));
  assert.equal(m.mode('/opt/world/world.env'), '600');
  assert.equal(m.mode('/opt/world'), '700');
  assert.ok(!r.said.includes(/^GATE=(.*)$/m.exec(env)[1]), 'the gate is never said');
  // no container reaches the two addresses where a provider tells a machine about itself
  assert.equal(m.read('/rules').trim().split('\n').length, 2);
  assert.ok(!existsSync(join(m.root, 'swapfile')), 'no swap with 4 GB');
});

test('again: nothing is installed, made or changed a second time', () => {
  const m = machineOf(startUp(AZURE));
  m.run();
  const files = ['/opt/world/world.env', '/etc/docker/daemon.json', '/etc/apt/apt.conf.d/52world', '/rules', STATE];
  const before = files.map((f) => m.read(f));
  const r = m.run();
  assert.equal(r.code, 0, r.said);
  assert.deepEqual(files.map((f) => m.read(f)), before);
  assert.deepEqual(r.calls.filter((c) => /^(apt-get|gpg|curl|fallocate)/.test(c)), []);
  assert.equal(r.calls.filter((c) => /^docker compose .*up -d/.test(c)).length, 1);
  assert.equal(r.calls.filter((c) => /timer/.test(c)).length, 0, 'the timers are left alone');
  // (what an update brought may be readable for others: not for long)
  chmodSync(join(m.root, 'opt/world/world.env'), 0o644);
  chmodSync(join(m.root, 'opt/world'), 0o755);
  m.run();
  assert.deepEqual([m.mode('/opt/world/world.env'), m.mode('/opt/world')], ['600', '700']);
});

test('Azure: before the outgoing data of a month costs money, the world is stopped; started again, it may send a little more', () => {
  const m = machineOf(startUp(AZURE));
  const card = join(m.root, 'sys/class/net/eth0/statistics');
  mkdirSync(card, { recursive: true });
  const GB = 1e9;
  const look = (bytes) => {
    writeFileSync(join(card, 'tx_bytes'), `${bytes}\n`);
    const r = m.run('/opt/world/sent.sh');
    assert.equal(r.code, 0, r.said);
    return { stopped: r.calls.some((c) => c === 'docker compose -p wolf-world stop'), sent: m.read('/opt/world/sent').trim().split(' ').map(Number) };
  };
  m.run();
  assert.match(m.read('/etc/systemd/system/world-sent.timer'), /^OnBootSec=3m\nOnUnitInactiveSec=2m$/m);
  assert.deepEqual([look(3 * GB).stopped, look(50 * GB).stopped], [false, false]);
  // a restart of the machine, after which the card counts from nothing
  assert.deepEqual([look(20 * GB).sent[1], look(29 * GB).stopped], [70 * GB, false]);
  assert.equal(m.read(STATE), `done ${COMMIT}\n`);
  assert.equal(look(31 * GB).stopped, true);
  assert.match(m.read(STATE), /^STOPPED: 81 GB have left this machine in this month\b.*\bat 101$/m);
  assert.deepEqual([look(32 * GB).stopped, look(52 * GB).stopped, look(52 * GB).stopped], [false, true, false]);
  // the machine may begin again at night (updates): the world does not, until the tool's update takes that word away
  const up = (r) => r.calls.some((c) => /^docker compose .* (?:pull|up)\b/.test(c));
  rmSync(join(m.root, STATE));
  const night = m.run();
  assert.deepEqual([night.code, up(night)], [0, false], night.said);
  assert.match(m.read(STATE), /^STOPPED: 102 GB have left this machine in this month\b.*\bat 122$/m);
  rmSync(join(m.root, 'opt/world/stopped'));
  assert.equal(up(m.run()), true);
  assert.equal(m.read(STATE), `done ${COMMIT}\n`);
  // another month begins at nothing
  writeFileSync(join(m.root, 'opt/world/sent'), `2026-01 ${900 * GB} ${52 * GB} 920\n`);
  assert.deepEqual(look(53 * GB), { stopped: false, sent: [NaN, GB, 53 * GB, 80] });
  assert.ok(!startUp(LINODE).includes('sent.sh'));
});

test('another key than Docker\'s, or one more beside it: nothing is installed, and the state says so', () => {
  for (const key of ['0'.repeat(40), `${DOCKER_KEY} ${'0'.repeat(40)}`]) {
    const m = machineOf(startUp(AZURE), { key });
    const r = m.run();
    assert.notEqual(r.code, 0);
    assert.ok(!r.calls.some((c) => c.startsWith('apt-get')), r.calls.join('\n'));
    assert.match(m.read(STATE), /^FAILED at: .*key/);
    assert.ok(!existsSync(join(m.root, 'etc/apt/keyrings/docker.asc')), 'and it does not stay');
  }
});

test('a small machine (2 GB) gets a swap file, once', () => {
  const m = machineOf(startUp(AZURE), { memory: 1900000 });
  assert.equal(m.run().code, 0);
  assert.equal(m.mode('/swapfile'), '600');
  assert.equal(m.read('/etc/fstab').match(/swapfile/g).length, 1);
  const r = m.run();
  assert.equal(r.calls.filter((c) => /^(fallocate|mkswap)/.test(c)).length, 0);
  assert.equal(m.read('/etc/fstab').match(/swapfile/g).length, 1);
});

test('a step that fails leaves its name in the state, and the next run goes on', () => {
  const m = machineOf(startUp(AZURE));
  writeFileSync(join(m.root, 'bin/apt-get'), '#!/bin/bash\nexit 100\n');
  assert.notEqual(m.run().code, 0);
  assert.match(m.read(STATE), /^FAILED at: .*Docker/);
  writeFileSync(join(m.root, 'bin/apt-get'), `#!/bin/bash\ntouch '${m.root}/docker.there'\n`);
  const r = m.run();
  assert.equal(r.code, 0);
  assert.match(m.read(STATE), /^done /);
  assert.ok(r.calls.includes('systemctl restart apt-daily.timer apt-daily-upgrade.timer'), 'what the first run wrote is taken up now');
  assert.ok(r.calls.includes('systemctl enable --now chrony unattended-upgrades docker world-sent.timer'));
});

test('an install that was cut off in the middle, where its program answers already, is finished; and none asks anything', () => {
  const m = machineOf(startUp(AZURE), { docker: true });
  writeFileSync(join(m.root, 'docker.half'), '');
  const r = m.run();
  assert.equal(r.code, 0, r.said);
  const [mend, install] = [/^dpkg .*--configure -a/, /^apt-get .*install/].map((re) => r.calls.findIndex((c) => re.test(c)));
  assert.ok(mend >= 0 && install > mend, r.calls.join('\n'));
  // (nobody is there to say which of two settings files stays: the one that is there does)
  for (const c of [r.calls[mend], r.calls[install]]) assert.match(c, /--force-confold/);
  assert.deepEqual(m.run().calls.filter((c) => /^(?:apt-get|dpkg) /.test(c)), []);
});

test('a swap file that was begun is made again, and only then written down', () => {
  const m = machineOf(startUp(AZURE), { memory: 1900000 });
  writeFileSync(join(m.root, 'bin/mkswap'), '#!/bin/bash\nexit 1\n');
  assert.notEqual(m.run().code, 0);
  assert.match(m.read(STATE), /^FAILED at: 4 /);
  assert.doesNotMatch(m.read('/etc/fstab'), /swapfile/);
  writeFileSync(join(m.root, 'bin/mkswap'), '#!/bin/bash\n');
  assert.equal(m.run().code, 0);
  assert.equal(m.read('/etc/fstab').match(/swapfile/g).length, 1);
});

test('Linode: the machine finds its own name, and the gate is the one it was given', () => {
  const m = machineOf(startUp(LINODE), { docker: true });
  writeFileSync(join(m.root, 'answer'), 'ipv4.public: 192.0.2.17/24\nipv6.slaac: 2600:3c05::1/128\n');
  assert.equal(m.run().code, 0);
  const env = m.read('/opt/world/world.env');
  assert.match(env, /^HOST=192-0-2-17\.ip\.linodeusercontent\.com$/m);
  assert.match(env, new RegExp(`^GATE=${GATE}$`, 'm'));
  assert.equal(env.match(/^GATE=/gm).length, 1);
  assert.equal(m.run().code, 0);
  assert.equal(m.read('/opt/world/world.env'), env);
  const none = machineOf(startUp(LINODE), { docker: true });
  writeFileSync(join(none.root, 'answer'), 'nothing\n');
  assert.notEqual(none.run().code, 0, 'no address: it stops, and systemd tries again');
});

test('Linode: the machine follows its own tag to another commit, and only to a real one', () => {
  const repo = folder();
  const git = (...a) => {
    const r = spawnSync('git', ['-C', repo, '-c', 'user.name=a', '-c', 'user.email=a@example.test', '-c', 'commit.gpgsign=false', ...a], { encoding: 'utf8' });
    assert.equal(r.status, 0, r.stderr);
    return r.stdout.trim();
  };
  git('init', '-q');
  for (const [k, v] of [['uploadpack.allowAnySHA1InWant', 'true'], ['uploadpack.allowFilter', 'true']]) git('config', k, v);
  mkdirSync(join(repo, 'LoneWolfArena/server/world'), { recursive: true });
  writeFileSync(join(repo, 'LoneWolfArena/server/world/compose.yaml'), 'services: { other: {} }\n');
  git('add', '.');
  git('commit', '-q', '-m', 'one');
  const next = git('rev-parse', 'HEAD');

  const m = machineOf(startUp(LINODE), { docker: true });
  const env = `HOST=a.test\nGATE=${GATE}\nCOMMIT=${COMMIT}\nREPO=file://${repo}\n`;
  writeFileSync(join(m.root, 'opt/world/world.env'), env);
  const follow = (tags) => {
    writeFileSync(join(m.root, 'answer'), JSON.stringify({ id: 1, tags }));
    return m.run('/opt/world/follow.sh', { HOME: m.root });
  };
  for (const tags of [[], ['world'], [`commit-${COMMIT}`], ['commit-main'], [`commit-${next}`, `commit-${COMMIT}`]]) {
    const r = follow(tags);
    assert.equal(r.code, 0, r.said);
    assert.equal(m.read('/opt/world/world.env'), env, `${tags}`);
    assert.ok(!r.calls.some((c) => c.startsWith('systemctl')));
  }
  assert.notEqual(follow([`commit-${'b'.repeat(40)}`]).code, 0, 'a commit that is not there');
  // (git looks at what it gets by itself; should it ever not, the machine does)
  writeFileSync(join(m.root, 'bin/git'), `#!/bin/bash\ncase "$*" in *'rev-parse FETCH_HEAD') echo ${'c'.repeat(40)} ;; *) exec /usr/bin/git "$@" ;; esac\n`, { mode: 0o755 });
  assert.notEqual(follow([`commit-${next}`]).code, 0, 'something else came');
  rmSync(join(m.root, 'bin/git'));
  assert.equal(m.read('/opt/world/world.env'), env);
  assert.equal(m.read('/opt/world/compose.yaml'), COMPOSE);

  const r = follow(['world', `commit-${next}`]);
  assert.equal(r.code, 0, r.said);
  assert.equal(m.read('/opt/world/world.env'), env.replace(COMMIT, next));
  assert.equal(m.mode('/opt/world/world.env'), '600');
  assert.equal(m.read('/opt/world/compose.yaml'), 'services: { other: {} }\n');
  assert.ok(r.calls.includes('systemctl restart --no-block world.service'));
});
