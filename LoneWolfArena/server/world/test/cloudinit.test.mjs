// node --test world/test/cloudinit.test.mjs: the start-up text of a machine (cloudinit.mjs), and its shell
// parts really run, twice, in a folder of their own with stand-ins for the system's programs that write down
// how they were called. No network, no Docker, nothing outside that folder.
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { chmodSync, existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, statSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { after, test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { gunzipSync } from 'node:zlib';
import { DOCKER_KEY, LIMITS, packed, startUp } from '../cloudinit.mjs';

const COMPOSE = readFileSync(fileURLToPath(new URL('../compose.yaml', import.meta.url)), 'utf8');
const COMMIT = 'a'.repeat(40);
const GATE = 'gate0'.repeat(6);
const REPO = 'https://github.com/someone/something.git';
const AZURE = { provider: 'azure', compose: COMPOSE, vars: { HOST: 'machine.example.test', COMMIT, REPO } };
const LINODE = { provider: 'linode', compose: COMPOSE, vars: { GATE, COMMIT, REPO } };

const dirs = [];
after(() => dirs.forEach((d) => rmSync(d, { recursive: true, force: true })));
const folder = () => {
  dirs.push(mkdtempSync(join(tmpdir(), 'startup-')));
  return dirs.at(-1);
};

/** The files of a start-up text, read as cloud-init reads this one shape of it. */
function filesOf(text) {
  const files = {};
  for (const block of text.slice(text.indexOf('write_files:')).split(/^- path: /m).slice(1)) {
    const lines = block.split('\n');
    const f = { mode: /^ {2}permissions: "(\d+)"$/m.exec(block)?.[1] };
    const one = /^ {2}content: ([A-Za-z0-9+/=]{20,})$/m.exec(block);
    if (one) f.content = /^ {2}encoding: gz\+b64$/m.test(block) ? gunzipSync(Buffer.from(one[1], 'base64')).toString() : null;
    else {
      const from = lines.indexOf('  content: |') + 1;
      const rest = lines.slice(from);
      const to = rest.findIndex((l) => l !== '' && !l.startsWith('    '));
      f.content = `${rest.slice(0, to < 0 ? undefined : to).map((l) => l.slice(4)).join('\n').replace(/\n+$/, '')}\n`;
    }
    files[lines[0].trim()] = f;
  }
  return files;
}

/** A machine that is a folder: the text's files in it, and programs that only write down what they were asked. */
function machineOf(text, { memory = 4000000, key = DOCKER_KEY, docker = false } = {}) {
  const root = folder();
  const bin = join(root, 'bin');
  mkdirSync(bin);
  const calls = join(root, 'calls');
  writeFileSync(calls, '');
  const stub = (name, body) => {
    writeFileSync(join(bin, name), `#!/bin/bash\necho "${name} $*" >>'${calls}'\n${body}\n`);
    chmodSync(join(bin, name), 0o755);
  };
  stub('systemctl', '');
  stub('apt-get', `case "$*" in *install*) touch '${root}/docker.there';; esac`);
  stub('curl', `while [ $# -gt 0 ]; do [ "$1" != -o ] || echo a key >"$2"; shift; done\ncat '${root}/answer' 2>/dev/null || true`);
  stub('gpg', `for k in ${key}; do printf 'pub:-:4096:1:8D81803C0EBFCD88:1487788586:::-:::scESCA::::::23::0:\\nfpr:::::::::%s:\\nsub:-:4096:1:7EA0A9C3F273FCD8:1487788586::::::s::::::23:\\nfpr:::::::::D3306A018370199E527AE7997EA0A9C3F273FCD8:\\n' $k; done`);
  stub('docker', `[ -e '${root}/docker.there' ]`);
  stub('iptables', `[ "$1" != -C ] || grep -qxF -- "\${*:2}" '${root}/rules' 2>/dev/null || exit 1\n[ "$1" != -I ] || echo "\${*:2}" >>'${root}/rules'`);
  for (const name of ['fallocate', 'mkswap', 'swapon', 'swapoff', 'sysctl']) stub(name, name === 'fallocate' ? 'touch "${@: -1}"' : '');
  if (docker) writeFileSync(join(root, 'docker.there'), '');
  mkdirSync(join(root, 'proc'));
  mkdirSync(join(root, 'etc'));
  writeFileSync(join(root, 'etc/fstab'), 'LABEL=cloudimg-rootfs / ext4 defaults 0 1\n');
  writeFileSync(join(root, 'proc/meminfo'), `MemTotal:       ${memory} kB\n`);
  const files = filesOf(text);
  for (const [path, f] of Object.entries(files)) {
    mkdirSync(dirname(join(root, path)), { recursive: true });
    writeFileSync(join(root, path), f.content);
    chmodSync(join(root, path), parseInt(f.mode, 8));
  }
  return {
    root,
    read: (path) => readFileSync(join(root, path), 'utf8'),
    mode: (path) => (statSync(join(root, path)).mode & 0o777).toString(8),
    run: (path = '/opt/world/setup.sh', env = {}) => {
      writeFileSync(calls, '');
      const r = spawnSync('bash', [join(root, path)], { encoding: 'utf8', env: { PATH: `${bin}:/usr/bin:/bin`, ROOT: root, ...env } });
      return { code: r.status, said: `${r.stdout}${r.stderr}`, calls: readFileSync(calls, 'utf8').split('\n').filter(Boolean).map((l) => l.replaceAll(root, '')) };
    },
  };
}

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
  assert.throws(() => startUp({ ...LINODE, compose: Array.from({ length: 20000 }, (_, i) => Math.imul(i, 2654435761) >>> 0).join(' ') }), /bytes, .* takes 16384/);
});

test('a value that could be more than a value is refused', () => {
  for (const [name, bad] of [
    ['HOST', 'a.b\nGATE=x'], ['HOST', 'machine'], ['HOST', '$(id).test'], ['COMMIT', 'main'], ['REPO', 'https://user:word@host/a/b'], ['REPO', 'https://h/a b'],
    ['MAIL', 'a@b.test }'], ['MAIL', 'nobody'], ['OTHER', 'x'],
  ]) assert.throws(() => startUp({ ...AZURE, vars: { ...AZURE.vars, [name]: bad } }), new RegExp(name), `${name} ${bad}`);
});

test('the files: the kit\'s own compose text, and the variables for root only', () => {
  const files = filesOf(startUp(AZURE));
  assert.equal(files['/opt/world/compose.yaml'].content, COMPOSE);
  assert.equal(files['/opt/world/world.env'].content, `HOST=machine.example.test\nCOMMIT=${COMMIT}\nREPO=${REPO}\n`);
  assert.equal(files['/opt/world/world.env'].mode, '0600');
  assert.equal(files['/opt/world/setup.sh'].mode, '0700');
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
  assert.equal(m.read('/opt/world/state'), `done ${COMMIT}\n`);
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
  const files = ['/opt/world/world.env', '/etc/docker/daemon.json', '/etc/apt/apt.conf.d/52world', '/rules', '/opt/world/state'];
  const before = files.map((f) => m.read(f));
  const r = m.run();
  assert.equal(r.code, 0, r.said);
  assert.deepEqual(files.map((f) => m.read(f)), before);
  assert.deepEqual(r.calls.filter((c) => /^(apt-get|gpg|curl|fallocate)/.test(c)), []);
  assert.equal(r.calls.filter((c) => /^docker compose .*up -d/.test(c)).length, 1);
  assert.equal(r.calls.filter((c) => /timer/.test(c)).length, 0, 'the timers are left alone');
});

test('another key than Docker\'s, or one more beside it: nothing is installed, and the state says so', () => {
  for (const key of ['0'.repeat(40), `${DOCKER_KEY} ${'0'.repeat(40)}`]) {
    const m = machineOf(startUp(AZURE), { key });
    const r = m.run();
    assert.notEqual(r.code, 0);
    assert.ok(!r.calls.some((c) => c.startsWith('apt-get')), r.calls.join('\n'));
    assert.match(m.read('/opt/world/state'), /^FAILED at: .*key/);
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
  assert.match(m.read('/opt/world/state'), /^FAILED at: .*Docker/);
  writeFileSync(join(m.root, 'bin/apt-get'), `#!/bin/bash\ntouch '${m.root}/docker.there'\n`);
  const r = m.run();
  assert.equal(r.code, 0);
  assert.match(m.read('/opt/world/state'), /^done /);
  assert.ok(r.calls.includes('systemctl restart apt-daily.timer apt-daily-upgrade.timer'), 'what the first run wrote is taken up now');
  assert.ok(r.calls.includes('systemctl enable --now chrony unattended-upgrades docker'));
});

test('a swap file that was begun is made again, and only then written down', () => {
  const m = machineOf(startUp(AZURE), { memory: 1900000 });
  writeFileSync(join(m.root, 'bin/mkswap'), '#!/bin/bash\nexit 1\n');
  assert.notEqual(m.run().code, 0);
  assert.match(m.read('/opt/world/state'), /^FAILED at: 4 /);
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
  assert.equal(m.read('/opt/world/world.env'), env);
  assert.equal(m.read('/opt/world/compose.yaml'), COMPOSE);

  const r = follow(['world', `commit-${next}`]);
  assert.equal(r.code, 0, r.said);
  assert.equal(m.read('/opt/world/world.env'), env.replace(COMMIT, next));
  assert.equal(m.mode('/opt/world/world.env'), '600');
  assert.equal(m.read('/opt/world/compose.yaml'), 'services: { other: {} }\n');
  assert.ok(r.calls.includes('systemctl restart --no-block world.service'));
});
