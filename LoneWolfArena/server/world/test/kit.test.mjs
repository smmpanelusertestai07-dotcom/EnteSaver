// The texts the machine is given: compose.yaml (the test world), match_only.yaml (a match host of the
// live game, for later), the front's configuration and the small scripts. What they must never lose
// is written down here: a line that is dropped or loosened fails a test. How they behave is proven by
// running them (README.txt, TRYING IT HERE).
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { createServer } from 'node:http';
import { chmodSync, existsSync, mkdtempSync, readFileSync, readdirSync, rmSync, statSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { delimiter, join, relative } from 'node:path';
import { fileURLToPath } from 'node:url';

const WORLD = fileURLToPath(new URL('..', import.meta.url));
const text = (name) => readFileSync(join(WORLD, name), 'utf8');
const LIMIT = 8192;                                 // the provider's own limit for a compose text

// {service: its lines, without the comments}
function servicesOf(yaml) {
  const body = yaml.slice(yaml.indexOf('\nservices:\n') + 11, yaml.indexOf('\nnetworks:'));
  const out = {};
  let name = '';
  for (const line of `${body}\n`.split('\n')) {
    const m = /^ {2}([a-z]+):$/.exec(line);
    if (m) out[name = m[1]] = [];
    else if (line.trim() && !/^ {2}#/.test(line)) {
      assert.match(line, /^ {4}/, 'every line belongs to a service');
      out[name].push(line.slice(4).replace(/ # .*$/, ''));
    }
  }
  return out;
}
const valueOf = (lines, key) => {
  const l = lines.filter((x) => x.startsWith(`${key}:`));
  assert.ok(l.length <= 1, `${key} twice`);
  return l.length ? l[0].slice(key.length + 1).trim() : undefined;
};
const bytes = (v) => Number(v.slice(0, -1)) * { m: 1, g: 1024 }[v.slice(-1)];

const FILES = { 'compose.yaml': ['code', 'npm', 'world', 'match', 'front', 'check', 'fill'], 'match_only.yaml': ['code', 'match', 'front'] };
for (const [file, names] of Object.entries(FILES)) {
  test(`${file}: short enough, every service pinned, small, without rights, and only the front open`, () => {
    const yaml = text(file);
    assert.ok(yaml.length <= LIMIT && Buffer.byteLength(yaml) === yaml.length, `${yaml.length} characters`);
    const services = servicesOf(yaml);
    assert.deepEqual(Object.keys(services), names);
    let cpus = 0;
    let memory = 0;
    for (const [name, lines] of Object.entries(services)) {
      const v = (key) => valueOf(lines, key);
      const say = `${file} ${name}`;
      assert.match(v('image'), /^(docker|node|caddy)@sha256:[0-9a-f]{64}$/, `${say}: an official image, by its digest`);
      assert.equal(v('user'), '"1000:1000"', say);
      assert.equal(v('read_only'), 'true', say);
      assert.equal(v('cap_drop'), '[ALL]', say);
      assert.equal(v('security_opt'), '["no-new-privileges:true"]', say);
      assert.equal(v('init'), 'true', say);
      assert.match(v('mem_limit'), /^\d+[mg]$/, say);
      assert.match(v('cpus'), /^(1|0\.\d+)$/, say);
      assert.match(v('pids_limit'), /^\d+$/, say);
      assert.match(v('logging'), /^\{ driver: json-file, options: \{ max-size: [12]m, max-file: "2" \} \}$/, say);
      assert.match(v('volumes'), /^\["[a-z]+:\/[^"]*"(, "[a-z]+:\/[^"]*")*\]$/, `${say}: named volumes only, never a folder of the machine`);
      const once = ['code', 'npm', 'check'].includes(name);
      const asked = name === 'fill';                // the scripted players: there only when somebody asks for them by name
      assert.equal(v('profiles'), asked ? '[fill]' : undefined, `${say}: whether it starts by itself`);
      assert.equal(v('restart'), name === 'check' ? '"no"' : once ? 'on-failure:20' : 'unless-stopped', say);
      if (once || asked) assert.equal(v('healthcheck'), undefined, say);
      else {
        assert.match(v('healthcheck'), /^\{ test: \[CMD.*interval: \d+s, timeout: \d+s, retries: \d+, start_period: \dm \}$/, say);
        cpus += Number(v('cpus'));
        memory += bytes(v('mem_limit'));
      }
      assert.equal(v('ports'), name === 'front' ? '["${HTTP_PORT:-80}:80", "${HTTPS_PORT:-443}:443"]' : undefined, say);
      for (const key of ['privileged', 'cap_add', 'devices', 'network_mode', 'pid', 'ipc', 'userns_mode', 'extra_hosts', 'env_file', 'build', 'labels', 'group_add', 'volumes_from']) {
        assert.equal(v(key), undefined, `${say}: no ${key}`);
      }
      // a new commit is another configuration: an update makes the container anew
      assert.ok(lines.some((l) => l.includes('${COMMIT:?}')), `${say}: COMMIT is in it`);
    }
    // what runs all the time leaves the machine (2 processors, 8 GB) room
    assert.ok(cpus < 2 && memory <= 2560, `${cpus} processors, ${memory} MB`);
    assert.ok(!/docker\.sock|\bprivileged:|latest|&\w+ |<<:|0\.0\.0\.0:/.test(yaml.replace(/^\s*#.*$/gm, '')));
    assert.ok(!/\b\d{1,3}(\.\d{1,3}){3}\b/.test(yaml.replaceAll('127.0.0.1', '').replaceAll('0.0.0.0', '')), 'no address');
    // every variable is asked for by name: nothing of the world stands in the public file
    const vars = new Set([...yaml.matchAll(/(?<!\$)\$\{([A-Z_]+)(:[?-][^}]*)?\}/g)].map((m) => m[1] + (m[2] ?? '')));
    const want = file === 'compose.yaml' ? ['CERTS:-', 'COMMIT:?', 'DUEL_GUN:-', 'GATE:?', 'HOST:?', 'HTTPS_PORT:-443', 'HTTP_PORT:-80', 'REPO:?']
      : ['CERTS:-', 'COMMIT:?', 'HOST:?', 'HTTPS_PORT:-443', 'HTTP_PORT:-80', 'MATCH_API_URL:?', 'MATCH_SERVER_KEY_NODE:?', 'MATCH_TICKET_KEY:?', 'REPO:?'];
    assert.deepEqual([...vars].sort(), want);
  });
}

test('compose.yaml: what holds the database and the keys has no way out, and no way in but the front', () => {
  const yaml = text('compose.yaml');
  const s = servicesOf(yaml);
  assert.match(yaml, /\nnetworks: \{ in: \{ internal: true \}, out: \{\} \}\n/);
  const nets = Object.fromEntries(Object.entries(s).map(([k, l]) => [k, valueOf(l, 'networks')]));
  assert.deepEqual(nets, { code: '[out]', npm: '[out]', world: '[in]', match: '[in]', front: '[in, out]', check: '[in, out]', fill: '[out]' });
  // the code is written by the two that fetch it and only read by the rest; the keys are read by the match server only
  const vols = Object.fromEntries(Object.entries(s).map(([k, l]) => [k, JSON.parse(valueOf(l, 'volumes'))]));
  assert.deepEqual(vols, {
    code: ['code:/var/tmp'], npm: ['code:/code'], world: ['code:/code:ro', 'world:/home/node', 'keys:/var/tmp'],
    match: ['code:/code:ro', 'match:/home/node', 'keys:/var/tmp:ro'], front: ['code:/code:ro', 'front:/var/tmp'], check: ['code:/code:ro'],
    fill: ['code:/code:ro'],
  });
  const all = (name) => s[name].join('\n');
  // one commit, whole and checked, or nothing
  for (const line of ['[ $${#COMMIT} = 40 ]', 'git fetch -q --depth 1 --filter=blob:none origin $$COMMIT', '[ $$(git rev-parse HEAD) = $$COMMIT ]', 'mv $$new $$COMMIT']) {
    assert.ok(all('code').includes(line), line);
  }
  assert.ok(all('code').indexOf('rev-parse') < all('code').indexOf('mv $$new'), 'looked at before it is put in its place');
  // the match server gets its keys from the file only this world has
  assert.match(all('match'), /--env-file=\/var\/tmp\/match\.env /);
  assert.ok(!/TICKET_KEY|SERVER_KEY|IP_KEY|TEST_MODE/.test(yaml));
});

test('the scripted players: with the world\'s public address only, as a phone; the match server is told who says the gun', () => {
  const s = servicesOf(text('compose.yaml'));
  const [check, fill] = ['check', 'fill'].map((name) => valueOf(s[name], 'environment'));
  assert.equal(fill, check, 'the address the check has, and nothing more');
  assert.equal(valueOf(s.fill, 'command'), '["until [ -e $$AT/packages.ready ]; do sleep 1; done; umask 077; echo $$URL >/tmp/world; : >/tmp/world.test; exec node $$AT/match/load/fill.mjs /tmp/world --again"]');
  assert.ok(s.match.includes('  DUEL_GUN: "${DUEL_GUN:-}"'), 'empty: a player picks it, as without the setting');
  for (const file of Object.keys(FILES)) assert.ok(servicesOf(text(file)).match.includes('  MATCH_MAPS: "1,2"'), `${file}: both halls are open`);
});

// Everything the live game is deployed from, runs from or is started with: the folders of its Workers, the kit of its
// match host, the match host of this folder and the papers that say what is typed. (Not match/load and world/ itself,
// where the scripted players live, nor the tests.)
const SERVER = join(WORLD, '..');
const LIVE = ['wrangler.toml', 'package.json', 'src', 'migrations', 'match/src', 'match/wrangler.toml', 'relay', 'admin', 'backup', 'diag', 'dl', 'pay', 'site', 'watch', 'house', 'tools', 'world/match_only.yaml', 'world/Caddyfile.match_only', 'DEPLOY_MATCH_CF.txt'];
const under = (path) => (statSync(path).isDirectory() ? readdirSync(path).filter((f) => !['test', 'node_modules'].includes(f)).flatMap((f) => under(join(path, f))) : [path]);
test('the scripted players are in the test world only: nothing the live game is made of or started with names them', () => {
  const words = /match\/load\/fill|\bfill(?:_brain)?\.mjs|COMPOSE_PROFILES|--profile|\bprofiles: *\[ *"?fill/;
  assert.match(text('compose.yaml'), words, 'these words find them');
  for (const place of LIVE) assert.ok(existsSync(join(SERVER, place)), place);
  const files = LIVE.flatMap((place) => under(join(SERVER, place)));
  assert.ok(files.length > 150, `${files.length} files`);
  assert.deepEqual(files.filter((f) => words.test(readFileSync(f, 'latin1'))).map((f) => relative(SERVER, f)), []);
});

test('match_only.yaml says in its head that it needs the owner\'s yes, and fetches no more than the match server', () => {
  const yaml = text('match_only.yaml');
  const head = yaml.slice(0, yaml.indexOf('\nservices:'));
  assert.match(head, /^# FOR LATER, AND NEVER WITHOUT THE OWNER'S YES/);
  assert.match(yaml, /printf 'LoneWolfArena\/server\/%s ' match world/);
  assert.ok(!/8787|8788|GATE|wa-relay|mqtt/.test(yaml));
});

// ------------------------------------------------------------ the front

const plain = (name) => text(name).split('\n').filter((l) => !/^\s*#/.test(l)).join('\n');
test('the front: exactly the contract\'s ways in, limits, and nothing written about a caller', () => {
  const common = plain('Caddyfile.common');
  for (const line of ['admin off', 'persist_config off', 'auto_https disable_redirects', 'protocols h1 h2', 'max_header_size 8KB', 'read_header 10s', 'read_body 15s',
    'idle 2m', 'level WARN', 'exclude http', '-Server', '-Via', 'header_up -MF-*', '(?i)^websocket$', 'header Sec-WebSocket-Version 13', 'header Sec-WebSocket-Key *', 'dial_timeout 3s', 'response_header_timeout 20s', 'path_regexp ^/v1/match/[A-Za-z0-9_-]{1,64}$']) {
    assert.ok(common.includes(line), line);
  }
  // the caller's address is the socket's, whatever a header says; an error says nothing more than its number
  for (const line of ['header_up CF-Connecting-IP {remote_host}', 'header_up -Forwarded', 'header_up -X-Real-IP', 'handle_errors {', 'respond "" {err.status_code}']) assert.ok(common.includes(line), line);
  // why there is no certificate: the authority's words hold the machine's own name and address, the log does not
  assert.match(common, /identifier delete\n\s*identifiers delete\n/);
  const [, mask] = /error regexp "([^"]+)" "#"/.exec(common);
  const said = (line) => line.replace(new RegExp(mask.replace('{$HOST}', 'machine.example'), 'g'), '#');
  assert.equal(said('[machine.example] authorization failed: HTTP 400 urn:ietf:params:acme:error:connection - Get "http://machine.example/.well-known/x": dial tcp 192.0.2.7:80: connect: connection refused'),
    '[#] authorization failed: HTTP 400 urn:ietf:params:acme:error:connection - Get "http://#/.well-known/x": dial tcp #:80: connect: connection refused');
  assert.equal(said('192.0.2.7: Timeout; [2001:db8:12:abcd::1]:443: no route'), '#: Timeout; [#]:443: no route');
  // everybody else, port 80 too: the same empty 404
  assert.match(common, /\nhttps:\/\/, http:\/\/ \{\n\timport quiet\n\trespond 404\n\}\n/);
  const world = plain('Caddyfile');
  assert.deepEqual([...world.matchAll(/path_regexp (\S+)/g)].map((m) => m[1]), ['^/{$GATE}/v1/.', '^/{$GATE}/mqtt$']);
  assert.deepEqual([...world.matchAll(/reverse_proxy (\S+)/g)].map((m) => m[1]), ['world:8787', 'world:8788']);
  const later = plain('Caddyfile.match_only');
  assert.deepEqual([...later.matchAll(/path_regexp (\S+)/g)].map((m) => m[1]), ['^/v1/mm$']);
  assert.deepEqual([...later.matchAll(/reverse_proxy (\S+)/g)].map((m) => m[1]), ['match:8080']);
  for (const f of [world, later]) {
    assert.match(f, /\nhttps:\/\/\{\$HOST\} \{\n\timport quiet\n/);
    assert.match(f, /\n\thandle \{\n\t\trespond 404\n\t\}\n\}\n$/, 'what is not named ends in the 404');
    assert.equal(f.match(/max_size 64KB/g).length, 1);
    assert.equal(f.match(/^https?:/gm).length, 1);
  }
  // no access log anywhere, and no path without a matcher that knows its case (path_regexp does)
  for (const f of ['Caddyfile', 'Caddyfile.common', 'Caddyfile.match_only']) {
    assert.ok(!/^\s*(log|tracing|metrics|debug|log_credentials|file_server|path|path_prefix)\b(?! default)/m.test(plain(f)), f);
  }
});

// a folder with a stand-in program of that name, first in the PATH: it says how it was called
function called(t, name) {
  const dir = mkdtempSync(join(tmpdir(), 'wa-world-kit-'));
  t.after(() => rmSync(dir, { recursive: true, force: true }));
  writeFileSync(join(dir, name), '#!/bin/sh\necho "called $*"\n');
  chmodSync(join(dir, name), 0o755);
  return { dir, PATH: `${dir}${delimiter}${process.env.PATH}` };
}

test('front.sh starts Caddy only with a real name and a whole gate, and never says either', (t) => {
  const { PATH } = called(t, 'caddy');
  const GATE = 'abcdefghijklmnopqrstuvwxyz012345';
  const run = (env, file = 'Caddyfile') => spawnSync('sh', [join(WORLD, 'front.sh'), file], { env: { PATH, ...env }, encoding: 'utf8' });
  const good = run({ HOST: 'world.example', GATE });
  assert.equal(good.status, 0, good.stderr);
  assert.match(good.stdout, /^called run --adapter caddyfile --config .*\/Caddyfile\n$/);
  assert.equal(run({ HOST: 'world.example' }, 'Caddyfile.match_only').status, 0, 'that front has no gate');
  for (const [HOST, gate] of [
    ['world.example', ''], ['world.example', 'short'], ['world.example', GATE.toUpperCase()], ['world.example', `${GATE}/x`], ['world.example', 'a'.repeat(41)],
    ['world.example', `${GATE.slice(1)}.`], ['world.example', `${GATE}\n`], ['', GATE], ['localhost', GATE], ['world.example ', GATE], ['.example', GATE], ['world..example', GATE],
    ['world.example, http://', GATE], ['World.Example', GATE], ['world.example.', GATE],
  ]) {
    const r = run({ HOST, GATE: gate });
    assert.equal(r.status, 2, JSON.stringify([HOST, gate]));
    assert.match(r.stderr, /^front: (HOST|GATE) /);
    assert.ok(!(r.stdout + r.stderr).includes('called'));
    for (const secret of [HOST, gate]) if (secret.length > 5) assert.ok(!r.stderr.includes(secret));
  }
});

test('alive.sh: the status it is asked for and no other, and a program that is not there', async (t) => {
  const s = createServer((req, res) => {
    res.writeHead(req.url === '/alive' ? 200 : 404).end('{}');
  });
  await new Promise((ok) => s.listen(0, '127.0.0.1', ok));
  t.after(() => s.close());
  const { port } = s.address();
  const { spawn } = await import('node:child_process');
  const run = (...a) => new Promise((ok) => {
    spawn('bash', [join(WORLD, 'alive.sh'), ...a.map(String)], { stdio: 'ignore' }).on('close', ok);
  });
  assert.equal(await run(port, '/alive', 200), 0);
  assert.equal(await run(port, '/', 404), 0);
  assert.notEqual(await run(port, '/', 200), 0);
  assert.notEqual(await run(port, '/alive', 404), 0);
  assert.notEqual(await run(1, '/alive', 200), 0);
});

test('npm.sh installs the committed lock file as it is, once for each lock file', (t) => {
  const { dir, PATH } = called(t, 'npm');
  const run = spawnSync('sh', ['-c', `mkdir -p "$D/server/world" "$D/kept" && cp "$W/npm.sh" "$D/server/world/" && echo '{}' > "$D/server/package.json" && echo '{"a":1}' > "$D/server/package-lock.json"
    sh "$D/server/world/npm.sh" "$D/kept"; sh "$D/server/world/npm.sh" "$D/kept"; echo '{"a":2}' > "$D/server/package-lock.json"; sh "$D/server/world/npm.sh" "$D/kept"
    ls "$D/kept" | wc -l; readlink "$D/server/node_modules"; ls "$D/server"`], { env: { PATH, D: dir, W: WORLD }, encoding: 'utf8' });
  assert.equal(run.status, 0, run.stderr);
  const lines = run.stdout.split('\n');
  assert.deepEqual(lines.filter((l) => l.startsWith('called')), Array(2).fill('called ci --ignore-scripts --no-audit --no-fund --no-update-notifier --loglevel=error'), run.stdout);
  assert.ok(lines.includes('2') && lines.some((l) => /\/kept\/[0-9a-f]{64}\/node_modules$/.test(l)) && lines.includes('packages.ready'), run.stdout);
});
