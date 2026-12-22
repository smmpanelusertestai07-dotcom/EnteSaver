// A machine that is a folder, for the tests of the start-up text and of the two tools that send it: the files
// of the text are in it, and the system's programs are stand-ins that write down how they were called. The
// shell parts of the kit run in it for real, and touch nothing outside.
import { spawnSync } from 'node:child_process';
import { chmodSync, mkdirSync, mkdtempSync, readFileSync, rmSync, statSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { after } from 'node:test';
import { gunzipSync } from 'node:zlib';
import { DOCKER_KEY } from '../cloudinit.mjs';

const dirs = [];
after(() => dirs.forEach((d) => rmSync(d, { recursive: true, force: true })));
/** A new empty folder, gone after the tests. */
export const folder = () => {
  dirs.push(mkdtempSync(join(tmpdir(), 'wa-machine-')));
  return dirs.at(-1);
};

/** The files of a start-up text, read as cloud-init reads this one shape of it. */
export function filesOf(text) {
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
export function machineOf(text, { memory = 4000000, key = DOCKER_KEY, docker = false } = {}) {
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
  stub('apt-get', `case "$*" in *install*) touch '${root}/docker.there'; rm -f '${root}/docker.half';; esac`);
  stub('dpkg-query', `[ -e '${root}/docker.there' ] || exit 1\n[ -e '${root}/docker.half' ] && printf unpacked || printf installed`);
  stub('curl', `while [ $# -gt 0 ]; do [ "$1" != -o ] || echo a key >"$2"; shift; done\ncat '${root}/answer' 2>/dev/null || true`);
  stub('gpg', `for k in ${key}; do printf 'pub:-:4096:1:8D81803C0EBFCD88:1487788586:::-:::scESCA::::::23::0:\\nfpr:::::::::%s:\\nsub:-:4096:1:7EA0A9C3F273FCD8:1487788586::::::s::::::23:\\nfpr:::::::::D3306A018370199E527AE7997EA0A9C3F273FCD8:\\n' $k; done`);
  stub('docker', `[ -e '${root}/docker.there' ]`);
  stub('iptables', `[ "$1" != -C ] || grep -qxF -- "\${*:2}" '${root}/rules' 2>/dev/null || exit 1\n[ "$1" != -I ] || echo "\${*:2}" >>'${root}/rules'`);
  stub('ip', "echo 'default via 10.20.0.1 dev eth0 proto dhcp src 10.20.0.4 metric 100 '");
  for (const name of ['dpkg', 'fallocate', 'mkswap', 'swapon', 'swapoff', 'sysctl']) stub(name, name === 'fallocate' ? 'touch "${@: -1}"' : '');
  if (docker) writeFileSync(join(root, 'docker.there'), '');
  mkdirSync(join(root, 'proc'));
  mkdirSync(join(root, 'etc'));
  mkdirSync(join(root, 'run'));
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
