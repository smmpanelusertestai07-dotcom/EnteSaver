// The rehearsal on a throw-away machine (../rehearsal.sh), gone through once in a folder: its own steps, what it counts as
// wrong, and the orders, which the machine's real programs do here. Docker, the front and the look from outside are stand-ins,
// so this proves only that the script itself is right; what it is for, only a real machine can prove.
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { chmodSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { REPO, machine, repository } from './machine.mjs';

const SERVER = fileURLToPath(new URL('../..', import.meta.url));

test('the rehearsal: from nothing to a joined machine, with every order; and it says what is wrong besides the certificate', () => {
  const m = machine();
  const stub = (name, body) => {
    writeFileSync(join(m.T, 'bin', name), `#!/bin/bash\n${body}\n`);
    chmodSync(join(m.T, 'bin', name), 0o755);
  };
  const docker = readFileSync(join(m.T, 'bin/docker'), 'utf8');
  mkdirSync(join(m.T, 'front/caddy/pki/authorities/local'), { recursive: true });
  writeFileSync(join(m.T, 'front/caddy/pki/authorities/local/root.crt'), 'the front\'s own\n');
  stub('docker', `case "$*" in
  'volume inspect'*) echo "$T/front"; exit ;;
  *'.Config.Env'*) cat "$ROOT/opt/house/limits.env"; exit ;;
  *'.Config.Image'*) echo node@sha256:x; exit ;;
  'run --rm node@'*) exit 0 ;;
esac
${docker}`);
  // (sudo: whoever runs the tests may do all of it in this folder; what is root's on a machine is said to be)
  stub('sudo', `while [[ $1 == *=* ]]; do export "$1"; shift; done
case "$1" in stat) echo '600 0' ;; pkill) echo "$*" >>"$T/killed" ;; *) exec "$@" ;; esac`);
  stub('systemctl', `case "$*" in
  *'--no-block house.service' | 'restart house.service') exec bash "$ROOT/opt/house/begin.sh" ;;
  'start house-order.service') exec bash "$ROOT/opt/house/now/house/machine/order.sh" ;;
  'start house-minute.service') exec bash "$ROOT/opt/house/now/house/machine/minute.sh" facts ;;
  is-enabled*) echo masked ;;
  set-environment*) echo "$*" >>"$T/environment" ;;
esac`);
  stub('ss', 'printf "LISTEN 0 4096 127.0.0.2:443 0.0.0.0:*\\n"'); // (as on a machine of GitHub's)
  stub('dpkg-query', '[ ! -e "$T/docker.there" ] || printf installed');
  // (the operator's tool is the real one for the keys, the text and the orders. The machine cannot be reached from here: what it
  // says of itself is well before it is joined, and afterwards its disk is full)
  stub('node', `R="${process.execPath}"
case "$1 $2" in
  'house/house.mjs text') exec "$R" "$@" --repo ${REPO.replace(/\.git$/, '')} ;;
  'house/house.mjs box') while [ "$1" != --folder ]; do shift; done; printf '{"v":1,"name":"r1","own":"%s"}' "$(cat "$ROOT/opt/house/own.pub")" >"$2/house-r1.json" ;;
  'house/house.mjs state') echo 'WRONG certificate  0 days left'; ! grep -q '^JOINED=yes' "$ROOT/opt/house/house.env" || echo 'WRONG disk         95 % of 19 GB in use'; exit 1 ;;
  'house/check.mjs '*) printf 'ok          the front answers\\nNOT OK      the certificate: 0 days left\\nNOT GOOD    1 of it\\n'; exit 1 ;;
  *) exec "$R" "$@" ;;
esac`);
  const config = [[`url.file://${repository().dir}.insteadOf`, REPO.replace(/\.git$/, '')], ['safe.directory', '*'], ['protocol.file.allow', 'always']];
  // (a version that starts and does not get well: the machine goes back by itself)
  const sick = repository().again();
  writeFileSync(join(m.T, 'sick'), sick);
  const r = spawnSync('bash', ['house/rehearsal.sh', repository().first], {
    cwd: SERVER, encoding: 'utf8', timeout: 600000,
    env: { PATH: `${join(m.T, 'bin')}:/usr/bin:/bin`, ROOT: m.root, T: m.T, HOME: m.T, PAUSE: '0.05', WELL_S: '5', SICK: sick, GIT_CONFIG_COUNT: '3', ...Object.fromEntries(config.flatMap(([k, v], i) => [[`GIT_CONFIG_KEY_${i}`, k], [`GIT_CONFIG_VALUE_${i}`, v]])) },
  });
  const all = `${r.stdout}${r.stderr}`;
  // (the stand-in for Docker is there all the time: the line that says so is right)
  assert.deepEqual(r.stdout.split('\n').filter((l) => /^NOT OK {6}(?!the certificate)/.test(l)), ['NOT OK      no Docker is there', 'NOT OK      the state: well, but for the certificate'], all);
  assert.equal(r.stdout.split('\nok          the state: well, but for the certificate\n').length, 2, all);
  assert.match(r.stdout, /\nNOT GOOD {4}2 of it\n$/);
  assert.equal(r.status, 1);
  assert.equal(m.env('house.env').HOST, 'rehearsal.example.in'); // (it had another name in between)
  assert.ok(r.stdout.includes('\nok          and what ran before is back by itself\n'), all);
  for (const o of ['check: done', 'restart: done', 'limits: done', 'run: failed', 'run: done', 'keys-gone: done', 'keys-again: done', 'host: done', 'stop: done', 'load: done', 'join: done']) assert.ok(r.stdout.includes(`\nok          the order ${o}\n`), `${o}\n${all}`);
  assert.equal(m.env('house.env').JOINED, 'yes');
  // (the port is taken at another inner address: the front gets its place at 127.0.0.1, and the machine is asked there)
  assert.match(r.stdout, /somebody is at 80 or 443 already: 127\.0\.0\.2:443\n/);
  assert.equal(readFileSync(join(m.T, 'environment'), 'utf8'), 'set-environment HTTP_PORT=127.0.0.1:80 HTTPS_PORT=127.0.0.1:443\n');
  assert.match(readFileSync(join(m.root, 'etc/hosts'), 'utf8'), /^127\.0\.0\.1 rehearsal\.example\.in$/m);
  // (what it kills is the match server, and not the line that kills it)
  const kill = /^pkill -9 -f (.+)$/m.exec(readFileSync(join(m.T, 'killed'), 'utf8'));
  assert.match('node --disable-warning=ExperimentalWarning match/src/node/main.js', new RegExp(kill[1]));
  assert.doesNotMatch(kill[0], new RegExp(kill[1]));
});
