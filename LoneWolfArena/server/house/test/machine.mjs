// A match host that is a folder, for the tests: the start text and the shell parts of the kit run in it for real
// (ROOT), git really fetches the commit from a repository beside it, openssl and node do their own work, and the
// programs that would change a system are stand-ins that write down how they were called. Nothing outside is touched.
import { spawnSync } from 'node:child_process';
import { chmodSync, cpSync, existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, statSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { after } from 'node:test';
import { fileURLToPath } from 'node:url';
import { newPair } from '../seal.mjs';
import { textOf } from '../start.mjs';

const SERVER = fileURLToPath(new URL('../..', import.meta.url));
export const REPO = 'https://github.com/owner/repo.git';
export const HOST = '203-0-113-7.sslip.io';
export const API = 'https://api.example.in';

const dirs = [];
after(() => dirs.forEach((d) => rmSync(d, { recursive: true, force: true })));
/** A new empty folder, gone after the tests. */
export const folder = () => {
  dirs.push(mkdtempSync(join(tmpdir(), 'house-')));
  return dirs.at(-1);
};

const git = (dir, ...args) => {
  const r = spawnSync('git', ['-C', dir, '-c', 'user.name=t', '-c', 'user.email=t@test.invalid', '-c', 'init.defaultBranch=main', ...args], { encoding: 'utf8' });
  if (r.status !== 0) throw new Error(`git ${args[0]}: ${r.stderr}`);
  return r.stdout.trim();
};
let store = null;
/** The repository the machines fetch from: the kit as it is here. again(change) makes one more commit of it. */
export function repository() {
  if (store) return store;
  const dir = folder();
  const at = join(dir, 'LoneWolfArena/server');
  mkdirSync(at, { recursive: true });
  git(dir, 'init', '-q');
  git(dir, 'config', 'uploadpack.allowAnySHA1InWant', 'true');
  git(dir, 'config', 'uploadpack.allowFilter', 'true');
  // (without what the real operator has published: this one has an operator and orders of its own)
  for (const part of ['house', 'world']) cpSync(join(SERVER, part), join(at, part), { recursive: true, filter: (f) => !/\/(?:test|house\/(?:operator|app|order)\.txt|house\/orders)$/.test(f) });
  mkdirSync(join(at, 'match'));
  writeFileSync(join(at, 'match/README.txt'), 'the match server is not needed here\n');
  mkdirSync(join(dir, 'LoneWolfArena/app'));
  writeFileSync(join(dir, 'LoneWolfArena/app/other.txt'), 'the machine does not fetch this\n');
  const again = (change = () => {}) => {
    change(at);
    git(dir, 'add', '-A');
    git(dir, 'commit', '-q', '--allow-empty', '-m', 'one more');
    return git(dir, 'rev-parse', 'HEAD');
  };
  store = { dir, again, first: again() };
  return store;
}

const DOCKER = `
case "$1" in
  inspect)
    n=\${@: -1}; n=\${n#house-}; n=\${n%-1}
    [ -e "$T/up/$n" ] || { echo "no such container" >&2; exit 1; }
    c=$(cat "$T/up/$n")
    h=healthy; { [ ! -e "$T/sick" ] || ! grep -q "$c" "$T/sick"; } || h=unhealthy
    case "$3" in
      *'{{.State.Running}}'*) echo true ;;
      part*) echo "part $n $h 0 2026-12-23T14:00:00.5Z false" ;;
      *) echo $h ;;
    esac ;;
  compose)
    [ -e "$T/docker.there" ] || exit 1
    case " $* " in
      *' version '*) exit 0 ;;
      *' pull '*) [ ! -e "$T/silent" ] || exec sleep 20 ;; # (a store of images that says nothing more)
      *' up -d '*)
        c=$(sed -n 's/^COMMIT=//p' "$ROOT/opt/house/house.env")
        case "$*" in *' front keeper') l='front keeper' ;; *) l='match front keeper' ;; esac
        for n in $l; do echo "$c" >"$T/up/$n"; done
        [ -z "\${OWN_CA:-}" ] || echo "(with the authority in $OWN_CA)" >>"$T/calls"
        # (the keeper, in one line)
        case "$*" in *load.yaml*) printf '%s done over\\nPASS  solo\\n' "$(date +%s)" >"$ROOT/opt/house/seen/load" ;; *) echo "$(date +%s) \${ROOMS:-0} 0 0" >"$ROOT/opt/house/seen/match" ;; esac ;;
      *' stop '*) rm -f "$T/up/match" ;;
    esac ;;
  run)
    # (its own part of the machine: node with the file that is named, the kit's folder in the place of /kit)
    kit=; a=()
    while [ $# -gt 0 ]; do case "$1" in *:/kit:ro) kit=\${1%:/kit:ro} ;; node@*) shift; break ;; esac; shift; done
    shift
    for x in "$@"; do a+=("\${x/#\\/kit/$kit}"); done
    case "$*" in */check.mjs*) cat >"$T/check.asked"; cat "$T/check.said" 2>/dev/null || echo 'GOOD        all of it'; [ ! -e "$T/check.bad" ]; exit ;; esac
    exec ${process.execPath} "\${a[@]}" ;;
  cp) echo "from $2" >"$3" ;;
  logs) cat "$T/logs/\${@: -1}" 2>/dev/null || true ;;
esac`;

let ready = null;
/** A machine after its first start; each call gives one of its own, a copy of the first one. */
export function up() {
  ready ??= machine().up();
  const root = folder(), T = folder();
  for (const [from, to] of [[ready.root, root], [ready.T, T]]) cpSync(from, to, { recursive: true, verbatimSymlinks: true, preserveTimestamps: true });
  const m = hands(root, T, ready.operator);
  m.write('run.env', m.read('run.env').replace(/^HOUSE=.*$/m, `HOUSE=${m.path('')}`));
  return m;
}

/** A machine made from a start text. o: what is different from the usual one (cores, memory, key of Docker, vars of the text). */
export function machine({ cores = 2, memory = 8000000, dockerKey = '9DC858229FC7DD38854AE2D88D81803C0EBFCD88', operator = { seal: newPair('seal'), sign: newPair('sign') }, ...vars } = {}) {
  const repo = repository();
  const root = folder(), T = folder();
  const bin = join(T, 'bin');
  for (const d of ['bin', 'up', 'logs']) mkdirSync(join(T, d));
  for (const d of ['etc', 'run', 'proc', 'dev', 'etc/systemd/system', 'sys/class/net/eth0/statistics']) mkdirSync(join(root, d), { recursive: true });
  const calls = join(T, 'calls');
  writeFileSync(calls, '');
  const stub = (name, body) => {
    writeFileSync(join(bin, name), `#!/bin/bash\necho "${name} $*" >>"$T/calls"\n${body}\n`);
    chmodSync(join(bin, name), 0o755);
  };
  stub('systemctl', '');
  // (held: so many calls find the packages in the hand of another program, as at the first start of a new machine)
  const held = 'n=$(cat "$T/held" 2>/dev/null || echo 0); [ "$n" = 0 ] || { echo $((n - 1)) >"$T/held"; echo "E: Could not get lock. It is held by process 1234" >&2; exit 100; }';
  stub('apt-get', `case "$*" in *' update') ${held} ;; *docker-ce*) touch "$T/docker.there" ;; esac`);
  stub('dpkg-query', '[ -e "$T/docker.there" ] || exit 1; printf installed');
  stub('gpg', `for k in ${dockerKey}; do printf 'pub:-:4096:1:8D81803C0EBFCD88:1487788586:::-:::scESCA::::::23::0:\\nfpr:::::::::%s:\\nsub:-:4096:1:7EA0A9C3F273FCD8:1487788586::::::s::::::23:\\nfpr:::::::::D3306A018370199E527AE7997EA0A9C3F273FCD8:\\n' $k; done`);
  stub('docker', DOCKER);
  for (const t of ['iptables', 'ip6tables']) {
    stub(t, `f="$T/${t}"; touch "$f"
[ ! -e "$T/no-connlimit" ] || ! [[ " $* " == *connlimit* ]] || exit 1
case "$1" in -N) ! grep -qxF -- "-N $2" "$f" || exit 1; echo "$*" >>"$f" ;; -F) sed -i "/^-A $2 /d" "$f" ;; -C) grep -qxF -- "-I \${*:2}" "$f" ;; *) echo "$*" >>"$f" ;; esac`);
  }
  stub('ip', "echo 'default via 10.20.0.1 dev eth0 proto dhcp src 10.20.0.4 metric 100 '");
  stub('nproc', `echo \${CORES:-${cores}}`);
  stub('chronyc', 'cat "$T/clock" 2>/dev/null || echo "A9FEA97B,169.254.169.254,3,1798036261.1,-0.000001234,0.1,0.1,-1.1,0.1,0.1,0.1,0.1,64.1,Normal"');
  stub('curl', `out=; url=; f=
while [ $# -gt 0 ]; do case "$1" in -o) out=$2; shift ;; https://*) url=$1 ;; -w) f=$2; shift ;; esac; shift; done
if [ -n "$f" ]; then cat "$T/door" 2>/dev/null || printf 401; exit; fi
case "$url" in *download.docker.com*) echo a key >"$out" ;; *) [ -e "$T/order" ] || exit 22; cp "$T/order" "$out" ;; esac`);
  stub('journalctl', 'cat "$T/journal" 2>/dev/null || true');
  stub('dpkg', held);
  for (const name of ['fallocate', 'mkswap', 'swapon', 'swapoff', 'sysctl', 'chown', 'sync']) stub(name, name === 'fallocate' ? 'touch "${@: -1}"' : '');
  writeFileSync(join(root, 'etc/fstab'), 'LABEL=cloudimg-rootfs / ext4 defaults 0 1\n');
  writeFileSync(join(root, 'etc/os-release'), 'NAME="Ubuntu"\nVERSION_ID="24.04"\n');
  writeFileSync(join(root, 'proc/meminfo'), `MemTotal:       ${memory} kB\nMemFree:         100000 kB\nMemAvailable:   ${Math.round(memory * 0.6)} kB\nSwapTotal:       1048576 kB\nSwapFree:        1048576 kB\n`);
  writeFileSync(join(root, 'proc/loadavg'), '0.10 0.20 0.30 1/200 1234\n');
  writeFileSync(join(root, 'proc/uptime'), '3600.10 7000.20\n');
  writeFileSync(join(root, 'sys/class/net/eth0/statistics/tx_bytes'), '5000000000\n');
  const text = textOf({ name: 'g1', host: HOST, api: API, repo: REPO, commit: repo.first, operator: `seal ${operator.seal.pub}\nsign ${operator.sign.pub}\n`, free: 200, ...vars });
  writeFileSync(join(T, 'start.sh'), text);
  return hands(root, T, operator);
}

/** What a test does with a machine: look into it, change it from outside, run its programs. */
function hands(root, T, operator) {
  const calls = join(T, 'calls'), bin = join(T, 'bin');
  const m = { root, T, operator, calls: [] };
  m.path = (path) => join(root, path.startsWith('/') ? path : join('/opt/house', path));
  m.has = (path) => existsSync(m.path(path));
  m.read = (path) => readFileSync(m.path(path), 'utf8');
  m.write = (path, what) => {
    mkdirSync(dirname(m.path(path)), { recursive: true });
    writeFileSync(m.path(path), what);
  };
  m.set = (name, what) => (what === null ? rmSync(join(T, name), { force: true }) : writeFileSync(join(T, name), what));
  m.mode = (path) => (statSync(m.path(path)).mode & 0o777).toString(8);
  m.env = (name) => Object.fromEntries(m.read(name).split('\n').filter(Boolean).map((l) => [l.slice(0, l.indexOf('=')), l.slice(l.indexOf('=') + 1)]));
  /** Runs one of the machine's programs (or the start text itself): { code, said, calls }. */
  m.run = (program, args = [], env = {}) => {
    writeFileSync(calls, '');
    const file = program === 'start' ? join(T, 'start.sh') : program === 'begin' ? m.path('begin.sh') : m.path(`now/house/machine/${program}.sh`);
    const r = spawnSync('bash', [file, ...args], {
      encoding: 'utf8', timeout: 600000, // (against one that hangs: on a busy computer all of this may be slow)
      env: {
        PATH: `${bin}:/usr/bin:/bin`, ROOT: root, T, HOME: T, PAUSE: '0.05', GIT_CONFIG_COUNT: '2', GIT_CONFIG_KEY_0: `url.file://${repository().dir}.insteadOf`, GIT_CONFIG_VALUE_0: REPO,
        GIT_CONFIG_KEY_1: 'safe.directory', GIT_CONFIG_VALUE_1: '*', ...env,
      },
    });
    m.calls = readFileSync(calls, 'utf8').split('\n').filter(Boolean).map((l) => l.replaceAll(root, ''));
    return { code: r.status, said: `${r.stdout}${r.stderr}`, calls: m.calls };
  };
  /** So many more files fit on its disk (null: as many as you like). What cat and cp cannot write is there, and empty: as they do it. */
  m.room = (files) => {
    m.set('room', files === null ? null : `${files}\n`);
    for (const name of ['cat', 'cp']) {
      const file = join(bin, name);
      rmSync(file, { force: true });
      if (files === null) continue;
      const writes = name === 'cat' ? '[ $# = 0 ] && [[ $(readlink "/proc/$$/fd/1") == "$ROOT"/opt/house/* ]]' : '[[ ${@: -1} == "$ROOT"/opt/house/* ]]';
      const empty = name === 'cat' ? ':' : 'for f in "${@:1:$#-1}"; do case $f in -*) ;; *) : >"${@: -1}/${f##*/}" ;; esac; done';
      writeFileSync(file, `#!/bin/bash\nif ${writes}; then\n  n=$(<"$T/room")\n  if [ "$n" = 0 ]; then ${empty}; echo "${name}: No space left on device" >&2; exit 1; fi\n  echo $((n - 1)) >"$T/room"\nfi\nexec /usr/bin/${name} "$@"\n`);
      chmodSync(file, 0o755);
    }
  };
  /** The machine as it stands after its first start. */
  m.up = () => {
    for (const p of ['start', 'begin']) {
      const r = m.run(p);
      if (r.code !== 0) throw new Error(`${p}: ${r.said}`);
    }
    return m;
  };
  return m;
}
