// The match server on all cores of a machine: the kit's one setting (--procs N) from the tool's command to
// the files on the machine, the way through the front to what the match server says of its processes
// (GET /state), and what the check makes of it. Without --procs everything is as it was, byte for byte.
import assert from 'node:assert/strict';
import { spawn, spawnSync } from 'node:child_process';
import { createHash } from 'node:crypto';
import { mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import http from 'node:http';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { gunzipSync } from 'node:zlib';
import * as azureTool from '../azure.mjs';
import { addressOf, check, seatsOf, wrongWays } from '../check.mjs';
import { LIMITS, STATE, setupText, startUp } from '../cloudinit.mjs';
import * as linodeTool from '../linode.mjs';
import { clientOf } from '../machine.mjs';
import { envOf, merged, numbersOf, rightFor, wrongN } from '../procs.mjs';
import * as vpsTool from '../vps.mjs';
import { SERVER, clean, configOf, startWorld } from '../world.mjs';
import { APP, SUB, TENANT, WORD, azure } from './azure-provider.mjs';
import { filesOf, folder, machineOf } from './folder.mjs';
import { freePort, standIn } from './front.mjs';
import { linode } from './linode-provider.mjs';
import { provider, machineOf as rented } from './provider.mjs';

const WORLD = fileURLToPath(new URL('..', import.meta.url));
const text = (name) => readFileSync(join(WORLD, name), 'utf8');
const plain = (name) => text(name).split('\n').filter((l) => !/^\s*#/.test(l)).join('\n');
const GATE = 'abcdefghijklmnopqrstuvwxyz012345';
const COMMIT = 'c0ffee'.padEnd(40, '0');
const NEXT = 'beef'.padEnd(40, '0');

// git as the tools ask it: two commits, whose files are the ones given here
const gitOf = (files) => (args) => {
  if (args[0] === 'rev-parse') return { 'main^{commit}': COMMIT, 'next^{commit}': NEXT }[args.at(-1)] ?? '';
  if (args[0] === 'branch') return '  origin/main\n';
  if (args[0] === 'show') return files[args[1].replace(/^\w+:LoneWolfArena\/server\/world\//, '')] ?? '';
  if (args[0] === 'remote') return 'https://github.com/an-owner/a-game.git\n';
  throw new Error(`git ${args}`);
};

/** One of the three tools at its stand-in: tool(argv) runs it once and gives {code, text, kept}. */
async function desk(t, { tool: { run }, at, env, files, ...more }) {
  const p = await at;
  const dir = mkdtempSync(join(tmpdir(), 'wa-world-many-'));
  t.after(() => {
    p.stop();
    rmSync(dir, { recursive: true, force: true });
  });
  const file = join(dir, 'kept', 'world.json');
  const asked = [];
  const tool = async (...argv) => {
    const lines = [];
    const code = await run([...argv, '--file', file], {
      api: p.api, env, say: (l) => lines.push(l), sleep: p.clock.sleep, now: p.clock.now, git: gitOf(files), ...more.also?.(p),
      outside: async (f, o) => {
        asked.push(o);
        return true;
      },
    });
    let kept = null;
    try {
      kept = JSON.parse(readFileSync(file, 'utf8'));
    } catch {
      // (nothing is kept yet)
    }
    return { code, text: lines.join('\n'), kept };
  };
  return { ...p, tool, asked, file };
}
const TOOLS = {
  linode: (t, files, options = {}) => desk(t, { tool: linodeTool, at: linode(options), env: { LINODE_TOKEN: 'the-word-of-nobody' }, files, also: (p) => ({ there: p.there }) }),
  azure: (t, files, options = {}) => desk(t, { tool: azureTool, at: azure(options), env: { AZURE_TENANT_ID: TENANT, AZURE_CLIENT_ID: APP, AZURE_CLIENT_SECRET: WORD }, files, also: (p) => ({ login: p.api }) }),
  vps: (t, files, options = {}) => desk(t, { tool: vpsTool, at: provider(options), env: { HOSTINGER_API_TOKEN: 'the-word-of-nobody' }, files }),
};

// ------------------------------------------------------------ nothing set: nothing changed

// a start-up text (or a script) as it is, but what gzip packed is unpacked: another Node may pack it otherwise
const opened = (s) => s.replace(/(?<=^ {2}content: |<<<')[A-Za-z0-9+/=]{20,}(?=$|')/gm, (b) => {
  const raw = Buffer.from(b, 'base64');
  return raw[0] === 0x1f && raw[1] === 0x8b ? gunzipSync(raw).toString() : b;
});
// what is another one each time (the gate, the keys and the password of nobody, a name of chance) has its own word
const masked = (s) => opened(s).replace(/ssh-rsa [A-Za-z0-9+/=]+/g, '<key>').replace(/(?<=<<<')MIIB[A-Za-z0-9+/=]+/, '<key>').replace(/(?<="root_pass":")[\w-]+/, '<word>')
  .replace(/(?<="domainNameLabel":")\w+/, '<name>').replace(/\bw[a-z0-9]{13}(?=\.centralindia)/g, '<name>');
const words = (body) => JSON.stringify(body, (k, v) => (k === 'user_data' || k === 'customData' ? masked(Buffer.from(v, 'base64').toString()) : Array.isArray(v) && k === 'script' ? masked(v.join('\n')) : v));
const sent = (p) => p.calls.filter((c) => c.method !== 'GET' && c.method !== 'LOGIN').map((c) => `${c.method} ${c.path.replace(/\/\d{4,}/g, '/N')} ${masked(words(c.body) ?? '')}`);
const hash = (s) => createHash('sha256').update(typeof s === 'string' ? s : s.join('\n')).digest('hex').slice(0, 24);

test('without --procs every text is today\'s, byte for byte', async (t) => {
  // (a compose text of our own: the kit's may change for its own reasons)
  const compose = 'services:\n  match:\n    image: node@sha256:0\n    environment: { HOST: "${HOST:?}", GATE: "${GATE:-}" }\nnetworks: { in: {}, out: {} }\n';
  const vars = { COMMIT, REPO: 'https://github.com/an-owner/a-game.git' };
  const got = {
    'azure: the start-up text': hash(opened(startUp({ provider: 'azure', compose, vars: { HOST: 'machine.example.test', ...vars } }))),
    'azure: the same with a mail': hash(opened(startUp({ provider: 'azure', compose, vars: { HOST: 'machine.example.test', ...vars, MAIL: 'someone@example.test' } }))),
    'linode: the start-up text': hash(opened(startUp({ provider: 'linode', compose, vars: { GATE, ...vars } }))),
    'azure: setup.sh': hash(setupText('azure')),
    'linode: setup.sh': hash(setupText('linode')),
    'azure: what is run on the machine': hash(opened([
      azureTool.SCRIPTS.state(), azureTool.SCRIPTS.logs(), azureTool.SCRIPTS.logs('match'), azureTool.SCRIPTS.address('A KEY'), azureTool.SCRIPTS.now(),
      azureTool.SCRIPTS.update({ commit: NEXT, compose }), azureTool.SCRIPTS.update({ commit: NEXT, compose, host: 'a.example.test', mail: 'someone@example.test' }),
    ].join('\n'))),
  };
  for (const [name, runs] of [
    ['linode', [['up', 'main', '--go'], ['update', 'next', '--go'], ['update', 'main', '--fresh', '--go'], ['up', 'next', '--cheap', '--go']]],
    ['azure', [['up', 'main', '--go'], ['update', 'next', '--go']]],
    ['vps', [['up', 'main', '--go'], ['update', 'next', '--go'], ['up', 'main', '--go', '--inline'], ['up', 'main', '--go', '--mirror']]],
  ]) {
    const d = await TOOLS[name](t, { 'compose.yaml': compose, 'many.yaml': 'services: { match: {} }\n' });
    let gate = '';
    for (const argv of runs) {
      const r = await d.tool(...argv);
      assert.equal(r.code, 0, `${name} ${argv}\n${r.text}`);
      assert.ok(!gate || gate === r.kept.gate, 'one gate for all of them');
      gate = r.kept.gate;
    }
    got[`${name}: every call that changes something`] = `${sent(d).length} calls, ${hash(sent(d).map((l) => l.replaceAll(gate, '<gate>').replaceAll(SUB, '<subscription>')))}`;
  }
  // (made with the tools as they were before --procs. A text that is changed on purpose gets its new value here)
  assert.deepEqual(got, {
    'azure: the start-up text': '5250f71d78c2563f2958f8ca',
    'azure: the same with a mail': '5a30a78f8fe19894fa84fd02',
    'linode: the start-up text': 'da432aef83db731c195f6c4e',
    'azure: setup.sh': 'ce05064a965db27f9b9fe542',
    'linode: setup.sh': '121572df9863d7cf158ef72f',
    'azure: what is run on the machine': 'de0cc3e678730b32e8fb84d7',
    'linode: every call that changes something': '6 calls, eab033264dfe2eacaf1d295a',
    'azure: every call that changes something': '20 calls, 01b52b80aaac1ba313de9930',
    'vps: every call that changes something': '8 calls, d374b7865a1afc80ee7da5db',
  });
});

// ------------------------------------------------------------ the front

test('the gated way, and no such way in the live front', () => {
  const common = plain('Caddyfile.common');
  assert.equal(/\n\(gated\) \{\n([^]*?\n)\}\n/.exec(common)?.[1], `\t@gated {
\t\tmethod GET
\t\tpath_regexp ^/{$GATE}/match$
\t}
\thandle @gated {
\t\trewrite * /state
\t\treverse_proxy match:8080 {
\t\t\timport behind
\t\t}
\t}
`);
  // the test world's front has it, beside the match sockets and before its last word, the 404
  assert.match(plain('Caddyfile'), /\n\timport match\n\timport gated\n\n\thandle \{\n\t\trespond 404\n\t\}\n\}\n$/);
  // no front of the live game takes it, and nothing outside the snippet opens the way by itself
  assert.doesNotMatch(plain('Caddyfile.match_only'), /gated|GATE|\/state/);
  assert.equal(common.match(/\/state\b/g).length, 1);
  assert.equal(common.match(/import gated/g), null);
});

/** One request, as a stranger sends it: [status, body]. */
const ask = (origin, method, path, { headers = {}, body } = {}) => new Promise((ok, no) => {
  const u = new URL(origin);
  const req = http.request({ host: u.hostname, port: u.port, path, method, headers, agent: false }, (res) => {
    let got = '';
    res.on('data', (d) => (got += d));
    res.on('end', () => ok([res.statusCode, got]));
  });
  req.on('upgrade', (res, socket) => {
    socket.destroy();
    ok([res.statusCode, 'a socket']);
  });
  req.on('error', no);
  req.end(body);
});

test('a stranger gets the same 404', async (t) => {
  const heard = [];
  const match = http.createServer((req, res) => {
    heard.push(`${req.method} ${req.url}`);
    res.writeHead(200, { 'content-type': 'application/json' }).end('{"v":1}');
  });
  await new Promise((ok) => match.listen(0, '127.0.0.1', ok));
  const front = await standIn({ gate: GATE });
  t.after(() => {
    front.stop();
    match.close();
  });
  assert.deepEqual(await ask(front.origin, 'GET', `/${GATE}/match`), [404, ''], 'the match server is not there yet');
  Object.assign(front.to, { api: 'http://127.0.0.1:1', relay: 'http://127.0.0.1:1', match: `http://127.0.0.1:${match.address().port}` });
  assert.deepEqual(await ask(front.origin, 'GET', `/${GATE}/match`), [200, '{"v":1}']);
  assert.deepEqual(heard, ['GET /state']);
  // every other way to it, by its name inside and outside, with a wrong gate, none, another method or more path
  const about = wrongWays(GATE).filter(([what]) => what.startsWith('the processes'));
  assert.deepEqual(about.map(([, method, path]) => `${method} ${path.replace(GATE, '<gate>').replace(/^\/[a-z0-9]{32}/, '<another>')}`), [
    'GET /match', 'GET /state', 'GET <another>/match', 'GET /<gate>/state', 'POST /<gate>/match', 'HEAD /<gate>/match', 'GET /<gate>/match/x',
  ]);
  for (const [what, method, path, o] of wrongWays(GATE)) assert.deepEqual(await ask(front.origin, method, path, o), [404, ''], what);
  assert.equal(heard.length, 1);
});

// ------------------------------------------------------------ the numbers, and the overlay they go into

const BASES = ['compose.yaml', 'match_only.yaml'];

test('the numbers for 2, 4 and 8 cores', () => {
  assert.deepEqual([1, 2, 4, 6, 8, 16].map(rightFor), [1, 1, 3, 4, 6, 12]);
  const of = (file, cores, procs = rightFor(cores)) => Object.entries(numbersOf({ procs, cores, compose: text(file) })).map(([k, v]) => `${k}=${v}`).join(' ');
  assert.deepEqual([2, 4, 8].map((c) => of('compose.yaml', c)), [
    'MATCH_PROCS=1 MATCH_CPUS=1.5 MATCH_MEM=768m MATCH_PIDS=100 FRONT_CPUS=0.35',
    'MATCH_PROCS=3 MATCH_CPUS=3.5 MATCH_MEM=1404m MATCH_PIDS=172 FRONT_CPUS=1.05',
    'MATCH_PROCS=6 MATCH_CPUS=6.5 MATCH_MEM=2424m MATCH_PIDS=280 FRONT_CPUS=2.1',
  ]);
  // (a match host of the live game has more of its own, and keeps it)
  assert.deepEqual([2, 4, 8].map((c) => of('match_only.yaml', c)), [
    'MATCH_PROCS=1 MATCH_CPUS=1.5 MATCH_MEM=1536m MATCH_PIDS=100 FRONT_CPUS=0.5',
    'MATCH_PROCS=3 MATCH_CPUS=3.5 MATCH_MEM=1536m MATCH_PIDS=172 FRONT_CPUS=1.05',
    'MATCH_PROCS=6 MATCH_CPUS=6.5 MATCH_MEM=2424m MATCH_PIDS=280 FRONT_CPUS=2.1',
  ]);
  // Docker refuses more processors than there are
  assert.match(of('compose.yaml', 2, 2), /MATCH_PROCS=2 MATCH_CPUS=2 .*FRONT_CPUS=0\.7$/);
  assert.match(of('compose.yaml', 1), /MATCH_CPUS=1 .*FRONT_CPUS=0\.35$/);
  // a number that is none, or that the machine has no cores for, is said in plain words
  for (const [procs, cores] of [[0, 4], [1.5, 4], [NaN, 4], [-1, 4], [33, 64]]) {
    assert.match(wrongN(procs, cores), /^--procs needs a whole number from 1 to 32/, `${procs}`);
    assert.throws(() => numbersOf({ procs, cores, compose: text('compose.yaml') }), /--procs needs/);
  }
  assert.match(wrongN(3, 2), /^--procs 3 is too much for a machine with 2 cores: 1 is right for it/);
  assert.match(wrongN(2, 1), /a machine with 1 core: 1 is right/);
  for (const [procs, cores] of [[1, 1], [1, 2], [2, 2], [3, 4], [32, 32]]) assert.equal(wrongN(procs, cores), '');
  assert.throws(() => numbersOf({ procs: 1, cores: 2, compose: 'services: {}\n' }), /the compose text has no mem_limit for match/);
});

// {service: its lines without the four blanks}, of a text as the kit writes them
function servicesOf(yaml) {
  const out = {};
  let name = '';
  for (const line of yaml.slice(yaml.indexOf('services:\n') + 10).split('\n')) {
    if (/^\S/.test(line)) break;
    const m = /^ {2}([a-z]+):$/.exec(line);
    if (m) out[name = m[1]] = [];
    else if (line.trim() && !/^ *#/.test(line)) out[name].push(line.slice(4));
  }
  return out;
}

test('the overlay by the rules of kit.test', () => {
  const yaml = text('many.yaml');
  assert.ok(/^[\x20-\x7e\n]*$/.test(yaml) && yaml.length < 2048, `${yaml.length} plain characters`);
  // it touches the match server and the front, both there in both texts it is laid over, and these of their lines only
  const services = servicesOf(yaml);
  assert.deepEqual(services, {
    match: ['cpus: ${MATCH_CPUS:?}', 'mem_limit: ${MATCH_MEM:?}', 'pids_limit: ${MATCH_PIDS:?}', 'environment: { MATCH_PROCS: "${MATCH_PROCS:?}", MATCH_FULL_AT: "${MATCH_FULL_AT:-}" }'],
    front: ['cpus: ${FRONT_CPUS:?}', 'mem_limit: 512m', 'ulimits: { nofile: 16384 }'],
  });
  for (const base of BASES) for (const name of Object.keys(services)) assert.ok(servicesOf(text(base))[name], `${base}: ${name}`);
  // every number has its variable, and a missing one stops compose; only the limit of a process may be left to the server
  const vars = [...yaml.replace(/^#.*$/gm, '').matchAll(/\$\{([A-Z_]+)(:[?-][^}]*)?\}/g)].map((m) => m[1] + m[2]).sort();
  assert.deepEqual(vars, ['FRONT_CPUS:?', 'MATCH_CPUS:?', 'MATCH_FULL_AT:-', 'MATCH_MEM:?', 'MATCH_PIDS:?', 'MATCH_PROCS:?']);
  assert.deepEqual(Object.keys(numbersOf({ procs: 1, cores: 2, compose: text('compose.yaml') })).sort(), vars.filter((v) => v.endsWith('?')).map((v) => v.slice(0, -2)));
  assert.doesNotMatch(yaml, /\b\d{1,3}(\.\d{1,3}){3}\b|KEY|SECRET|TOKEN/, 'no address, no key');
});

test('the same overlay in one text, for the provider that takes only one', () => {
  for (const base of BASES) {
    const own = text(base);
    for (const cores of [2, 4, 8]) {
      const n = numbersOf({ procs: rightFor(cores), cores, compose: own });
      const one = merged(own, n, text('many.yaml'));
      assert.ok(one.length <= vpsTool.TEXT_LIMIT, `${base}: ${one.length} characters`);
      // the lines that are another, and no other line
      const [before, after] = [own, one].map((x) => x.split('\n'));
      const gone = before.filter((l) => !after.includes(l));
      const come = after.filter((l) => !before.includes(l)).map((l) => l.trim());
      assert.ok(gone.every((l) => /^ {4}(?:mem_limit|cpus|pids_limit|ulimits): /.test(l)), gone.join());
      assert.deepEqual(come.filter((l) => l.startsWith('MATCH_')), [`MATCH_PROCS: "${n.MATCH_PROCS}"`, 'MATCH_FULL_AT: ""']);
      assert.equal(after.length, before.length + 2);
      const [was, is] = [servicesOf(own), servicesOf(one)];
      for (const [name, lines] of Object.entries(is)) if (!['match', 'front'].includes(name)) assert.deepEqual(lines, was[name], name);
      for (const [name, lines] of Object.entries({
        match: [`cpus: ${n.MATCH_CPUS}`, `mem_limit: ${n.MATCH_MEM}`, `pids_limit: ${n.MATCH_PIDS}`, `  MATCH_PROCS: "${n.MATCH_PROCS}"`, '  MATCH_FULL_AT: ""', '  MATCH_DB: /home/node/match.db'],
        front: [`cpus: ${n.FRONT_CPUS}`, 'mem_limit: 512m', 'ulimits: { nofile: 16384 }', 'pids_limit: 64'],
      })) for (const l of lines) assert.equal(is[name].filter((x) => x.replace(/ +#.*$/, '') === l).length, 1, `${base} ${name}: ${l}`);
      // (what the provider fills in itself is left to it)
      for (const v of ['${HOST:?}', '${COMMIT:?}']) assert.equal(one.split(v).length, own.split(v).length, v);
      assert.doesNotMatch(one, /MATCH_(?:CPUS|MEM|PIDS)/);
    }
  }
  assert.throws(() => merged(text('compose.yaml'), {}, text('many.yaml')), /asks for MATCH_CPUS/);
  const n = numbersOf({ procs: 1, cores: 2, compose: text('compose.yaml') });
  assert.throws(() => merged('services:\n  match:\n    cpus: 1\n', n, text('many.yaml')), /no environment of its own lines for match/);
  assert.throws(() => merged('services:\n  match:\n    environment:\n      A: b\n', n, text('many.yaml')), /has no service front/);
});

// ------------------------------------------------------------ on the machine

const REPO = 'https://github.com/an-owner/a-game.git';
const [COMPOSE, MANY] = [text('compose.yaml'), text('many.yaml')];
const started = (provider, procs, cores) => startUp({
  provider, compose: COMPOSE, over: MANY,
  vars: { ...(provider === 'azure' ? { HOST: 'machine.example.test' } : { GATE }), COMMIT, REPO, ...envOf({ commit: COMMIT, compose: COMPOSE, procs, cores }) },
});

test('the start-up text with the overlay: one file and its variables more, and compose is asked with both', () => {
  for (const provider of ['azure', 'linode']) {
    for (const cores of [2, 4, 8]) {
      const whole = started(provider, rightFor(cores), cores);
      assert.ok(Buffer.byteLength(whole) < LIMITS[provider] - 1024, `${provider}: ${Buffer.byteLength(whole)} bytes`);
      const files = filesOf(whole);
      assert.deepEqual(Object.keys(files).slice(0, 3), ['/opt/world/world.env', '/opt/world/compose.yaml', '/opt/world/over.yaml']);
      assert.deepEqual([files['/opt/world/over.yaml'].mode, files['/opt/world/over.yaml'].content, files['/opt/world/compose.yaml'].content], ['0600', MANY, COMPOSE]);
      const env = files['/opt/world/world.env'].content;
      for (const [k, v] of Object.entries({ OVER: 'many.yaml', BASE: COMMIT, COMMIT, ...numbersOf({ procs: rightFor(cores), cores, compose: COMPOSE }) })) assert.equal(env.split(`\n${k}=${v}\n`).length, 2, `${k}=${v} in ${env}`);
    }
    // it really runs, in a folder
    const m = machineOf(started(provider, 3, 4), { docker: true });
    writeFileSync(join(m.root, 'answer'), 'ipv4.public: 192.0.2.17/24\n');
    const r = m.run();
    assert.equal(r.code, 0, r.said);
    assert.equal(m.read(STATE), `done ${COMMIT}\n`);
    const kit = `docker compose -p wolf-world --env-file world.env -f compose.yaml -f over.yaml${provider === 'azure' ? ' -f near.yaml' : ''}`;
    assert.deepEqual(r.calls.filter((c) => /^docker compose (?!version)/.test(c)), [`${kit} pull -q --policy missing`, `${kit} up -d --remove-orphans`]);
  }
  // the two belong together, and no variable may be more than a value
  const vars = { GATE, COMMIT, REPO };
  assert.throws(() => startUp({ provider: 'linode', compose: COMPOSE, over: MANY, vars }), /the overlay and its variables go together/);
  assert.throws(() => startUp({ provider: 'linode', compose: COMPOSE, vars: { ...vars, OVER: 'many.yaml' } }), /the overlay and its variables go together/);
  const good = envOf({ commit: COMMIT, compose: COMPOSE, procs: 3, cores: 4 });
  for (const [k, bad] of [
    ['OVER', '../../etc/x'], ['OVER', 'compose.yaml'], ['BASE', 'main'], ['MATCH_PROCS', '0'], ['MATCH_PROCS', '33'], ['MATCH_PROCS', 'auto'], ['MATCH_PROCS', '3\nGATE=x'],
    ['MATCH_CPUS', '3,5'], ['MATCH_CPUS', '$(id)'], ['MATCH_MEM', '1404'], ['MATCH_MEM', '1g; id'], ['MATCH_PIDS', '-1'], ['FRONT_CPUS', '1.05\nX=y'], ['MATCH_FULL_AT', '70'],
  ]) assert.throws(() => startUp({ provider: 'linode', compose: COMPOSE, over: MANY, vars: { ...vars, ...good, [k]: bad } }), new RegExp(`^Error: ${k} has not the form`), `${k} ${bad}`);
});

test('Linode: the machine that follows its tag takes the overlay of the new commit too, or nothing', () => {
  const repo = folder();
  const git = (...a) => {
    const r = spawnSync('git', ['-C', repo, '-c', 'user.name=a', '-c', 'user.email=a@example.test', '-c', 'commit.gpgsign=false', ...a], { encoding: 'utf8' });
    assert.equal(r.status, 0, r.stderr);
    return r.stdout.trim();
  };
  git('init', '-q');
  for (const [k, v] of [['uploadpack.allowAnySHA1InWant', 'true'], ['uploadpack.allowFilter', 'true']]) git('config', k, v);
  const world = join(repo, 'LoneWolfArena/server/world');
  mkdirSync(world, { recursive: true });
  const commit = (files) => {
    for (const [name, content] of Object.entries(files)) writeFileSync(join(world, name), content);
    git('add', '.');
    git('commit', '-q', '-m', 'one');
    return git('rev-parse', 'HEAD');
  };
  const old = commit({ 'compose.yaml': 'services: { old: {} }\n' });
  const next = commit({ 'compose.yaml': 'services: { other: {} }\n', 'many.yaml': 'services: { more: {} }\n' });

  const m = machineOf(started('linode', 3, 4), { docker: true });
  const env = m.read('/opt/world/world.env').replace(/^REPO=.*$/m, `REPO=file://${repo}`);
  writeFileSync(join(m.root, 'opt/world/world.env'), env);
  const follow = (commitOf) => {
    writeFileSync(join(m.root, 'answer'), JSON.stringify({ id: 1, tags: [`commit-${commitOf}`] }));
    return m.run('/opt/world/follow.sh', { HOME: m.root });
  };
  // a commit from before the overlay: the world that runs stays as it is
  const no = follow(old);
  assert.notEqual(no.code, 0);
  assert.ok(!no.calls.some((c) => c.startsWith('systemctl')));
  assert.deepEqual([m.read('/opt/world/world.env'), m.read('/opt/world/compose.yaml'), m.read('/opt/world/over.yaml')], [env, COMPOSE, MANY]);
  const yes = follow(next);
  assert.equal(yes.code, 0, yes.said);
  assert.equal(m.read('/opt/world/world.env'), env.replaceAll(COMMIT, next));
  assert.equal(env.split(COMMIT).length, 3, '(COMMIT and BASE)');
  assert.deepEqual([m.read('/opt/world/compose.yaml'), m.read('/opt/world/over.yaml')], ['services: { other: {} }\n', 'services: { more: {} }\n']);
  assert.deepEqual([m.mode('/opt/world/world.env'), m.mode('/opt/world/over.yaml')], ['600', '600']);
  assert.ok(yes.calls.includes('systemctl restart --no-block world.service'));
});

// ------------------------------------------------------------ the tools with --procs

const FILES = { 'compose.yaml': COMPOSE, 'many.yaml': MANY };
const envIn = (content) => Object.fromEntries(content.trim().split('\n').map((l) => [l.slice(0, l.indexOf('=')), l.slice(l.indexOf('=') + 1)]));

test('Linode: --cores is a machine with more cores that uses them, and only that run may make one', async (t) => {
  const d = await TOOLS.linode(t, FILES);
  const plan = await d.tool('plan', 'main', '--cores', '4');
  assert.equal(plan.code, 0, plan.text);
  assert.match(plan.text, /PRICE {7}0\.129 dollars an hour, at most 86 a month, [^\n]* 18 % GST[^\n]* 14\.18 rupees an hour, at most 9,454 a month/);
  assert.match(plan.text, /PROCESSES {3}3 hold the rooms, on 4 cores: the match server may take 3\.5 of them and 1404 MB, the front 1\.05\n/);
  assert.match(plan.text, /g7-dedicated-8-4 in in-bom-2/);
  assert.match((await d.tool('plan', 'main', '--cores', '8')).text, /PRICE {7}0\.26 dollars an hour, at most 173 a month[^]*PROCESSES {3}6 hold the rooms, on 8 cores/);
  assert.deepEqual([d.changes(), plan.kept], [[], null]);

  const up = await d.tool('up', 'main', '--cores', '4', '--go');
  assert.equal(up.code, 0, up.text);
  const body = d.calls.findLast((c) => c.path === '/linode/instances' && c.method === 'POST').body;
  assert.equal(body.type, 'g7-dedicated-8-4');
  const files = filesOf(Buffer.from(body.metadata.user_data, 'base64').toString());
  assert.equal(files['/opt/world/over.yaml'].content, MANY);
  assert.deepEqual(envIn(files['/opt/world/world.env'].content), {
    GATE: up.kept.gate, COMMIT, REPO, OVER: 'many.yaml', BASE: COMMIT, MATCH_PROCS: '3', MATCH_CPUS: '3.5', MATCH_MEM: '1404m', MATCH_PIDS: '172', FRONT_CPUS: '1.05',
  });
  assert.deepEqual([up.kept.procs, up.kept.base, d.asked.at(-1).procs], [3, COMMIT, 3]);

  // the next commit goes by the tag, as ever, and the machine keeps its processes
  d.calls.length = 0;
  const next = await d.tool('update', 'next', '--go');
  assert.equal(next.code, 0, next.text);
  assert.deepEqual(d.changes(), ['PUT /linode/instances/N']);
  assert.deepEqual([next.kept.procs, next.kept.base, next.kept.commit, d.asked.at(-1).procs], [3, NEXT, NEXT, 3]);
  assert.equal((await d.tool('health')).code, 0);
  assert.equal(d.asked.at(-1).procs, 3);
  // another number stands in the machine's first text, so it wants a new disk
  d.calls.length = 0;
  const no = await d.tool('update', 'main', '--procs', '2', '--go');
  assert.equal(no.code, 2);
  assert.match(no.text, /^--procs 2 [^\n]*with --fresh/m);
  assert.deepEqual(d.changes(), []);
  assert.equal((await d.tool('update', 'main', '--procs', '3')).code, 0, 'the number it has is no other one');
  const fresh = await d.tool('update', 'main', '--procs', '2', '--fresh', '--go');
  assert.equal(fresh.code, 0, fresh.text);
  assert.deepEqual(d.changes(), ['PUT /linode/instances/N', 'POST /linode/instances/N/rebuild']);
  assert.match(filesOf(Buffer.from(d.machines[0].at.text, 'base64').toString())['/opt/world/world.env'].content, /^MATCH_PROCS=2\nMATCH_CPUS=2\.5\n/m);
  assert.deepEqual([fresh.kept.procs, d.asked.at(-1).procs], [2, 2]);
  // a machine keeps its size
  assert.match((await d.tool('up', 'main', '--cores', '8', '--go')).text, /STOPPED {5}the machine has 4 cores, [^\n]*down --go/);
  assert.equal((await d.tool('up', 'main', '--cores', '4')).code, 0);
});

test('Linode: --procs on the usual machine, and what makes no sense is said before anything is sent', async (t) => {
  const d = await TOOLS.linode(t, FILES);
  for (const [argv, why] of [
    [['--procs', '3'], /^--procs 3 is too much for a machine with 2 cores: 1 is right for it/m], [['--procs', '0'], /^--procs needs a whole number from 1 to 32/m], [['--procs', 'all'], /^--procs needs a whole number/m],
    [['--cores', '3'], /^--cores is 4 or 8/m], [['--cores', '16'], /^--cores is 4 or 8/m], [['--cores', '4', '--cheap'], /^--cheap and --cores/m], [['--cores', '4', '--procs', '5'], /too much for a machine with 4 cores: 3 is right/],
  ]) {
    const r = await d.tool('up', 'main', '--go', ...argv);
    assert.equal(r.code, 2, `${argv}: ${r.text}`);
    assert.match(r.text, why);
  }
  assert.deepEqual(d.changes(), []);
  const up = await d.tool('up', 'main', '--procs', '1', '--go');
  assert.equal(up.code, 0, up.text);
  assert.equal(d.machines[0].type, 'g7-dedicated-4-2');
  assert.deepEqual([up.kept.procs, d.asked.at(-1).procs], [1, 1]);
  // after down, a machine that is made without the word is today's again
  await d.tool('down', '--go');
  const plain2 = await d.tool('up', 'main', '--go');
  assert.equal(plain2.code, 0, plain2.text);
  assert.deepEqual([plain2.kept.procs, plain2.kept.base, d.asked.at(-1).procs], [undefined, undefined, undefined]);
  assert.doesNotMatch(Buffer.from(d.machines[0].at.text, 'base64').toString(), /OVER|over\.yaml/);
  assert.match((await d.tool('update', 'next', '--procs', '1')).text, /--procs 1 [^\n]*with --fresh/);
});

test('a commit without the overlay is refused before anything is sent', async (t) => {
  const files = { 'compose.yaml': COMPOSE };
  for (const [name, argv, options] of [['linode', ['--cores', '4']], ['azure', ['--procs', '1']], ['vps', ['--procs', '3'], { machines: [rented({ cpus: 4 })] }]]) {
    const d = await TOOLS[name](t, files, options);
    const r = await d.tool('up', 'main', ...argv, '--go');
    assert.equal(r.code, 1, r.text);
    assert.match(r.text, /STOPPED {5}that commit has no world\/many\.yaml/);
    assert.deepEqual(d.changes?.() ?? sent(d), []);
  }
});

test('Azure: --procs goes into the first text and into an update, another number too, and the machine keeps it', async (t) => {
  const d = await TOOLS.azure(t, FILES);
  const no = await d.tool('up', 'main', '--procs', '3', '--go');
  assert.equal(no.code, 2);
  assert.match(no.text, /^--procs 3 is too much for a machine with 2 cores/m);
  const plan = await d.tool('plan', 'main', '--size', 'Standard_D4als_v7', '--procs', '3');
  assert.equal(plan.code, 0, plan.text);
  assert.match(plan.text, /\nPROCESSES {3}3 hold the rooms, on 4 cores: the match server may take 3\.5 of them and 1404 MB, the front 1\.05\n/);
  assert.deepEqual(d.changes(), []);

  const up = await d.tool('up', 'main', '--size', 'Standard_D4als_v7', '--procs', '3', '--go');
  assert.equal(up.code, 0, up.text);
  const env = () => envIn(d.vm().machine.read('/opt/world/world.env'));
  const gate = env().GATE;
  const many = (procs, cores = 4) => numbersOf({ procs, cores, compose: COMPOSE });
  assert.deepEqual(env(), { HOST: up.kept.host, COMMIT, REPO, OVER: 'many.yaml', BASE: COMMIT, ...many(3), GATE: gate });
  assert.deepEqual([up.kept.procs, up.kept.base, d.asked.at(-1).procs], [3, COMMIT, 3]);

  // an update brings the overlay of its commit, and the machine asks compose with both files
  const next = await d.tool('update', 'next', '--go');
  assert.equal(next.code, 0, next.text);
  assert.deepEqual(env(), { HOST: up.kept.host, COMMIT: NEXT, REPO, GATE: gate, OVER: 'many.yaml', BASE: NEXT, ...many(3) });
  assert.equal(d.vm().machine.read('/opt/world/over.yaml'), MANY);
  assert.match(d.vm().machine.read('/opt/world/setup.sh'), / -f compose\.yaml -f over\.yaml -f near\.yaml "\$@"/);
  assert.deepEqual([d.vm().machine.mode('/opt/world/over.yaml'), next.kept.base, d.asked.at(-1).procs], ['600', NEXT, 3]);
  // another number needs no new disk here; the same one again is nothing to do
  assert.match((await d.tool('update', 'next')).text, /the world runs on beef00000000 already/);
  const two = await d.tool('update', 'next', '--procs', '2', '--go');
  assert.equal(two.code, 0, two.text);
  assert.deepEqual([env().MATCH_PROCS, env().MATCH_CPUS, two.kept.procs, d.asked.at(-1).procs], ['2', '2.5', 2, 2]);
  assert.match((await d.tool('update', 'next', '--procs', '2')).text, /the world runs on beef00000000 already/);
  // the kept file is lost: the machine's own check has said how many there are
  rmSync(d.file);
  const docker = join(d.vm().machine.root, 'bin/docker');
  writeFileSync(docker, readFileSync(docker, 'utf8').replace('cat log.check ;;', "cat log.check; echo '      2 processes hold the rooms; one that is 70 % busy counts as full' ;;"));
  const lost = await d.tool('update', 'main', '--go');
  assert.equal(lost.code, 0, lost.text);
  assert.deepEqual([env().MATCH_PROCS, env().COMMIT, env().BASE, lost.kept.procs, lost.kept.gate], ['2', COMMIT, COMMIT, 2, gate]);

  // a machine that was made without the word gets it by an update, and one that is made anew is today's again
  await d.tool('down', '--go');
  const plain2 = await d.tool('up', 'main', '--go');
  assert.equal(plain2.code, 0, plain2.text);
  assert.deepEqual([plain2.kept.procs, plain2.kept.base, env().OVER, d.asked.at(-1).procs], [undefined, undefined, undefined, undefined]);
  const later = await d.tool('update', 'next', '--procs', '1', '--go');
  assert.equal(later.code, 0, later.text);
  assert.deepEqual([env().MATCH_PROCS, env().MATCH_CPUS, d.vm().machine.read('/opt/world/over.yaml'), later.kept.procs], ['1', '1.5', MANY, 1]);
});

test('the provider that takes one text: --procs is laid into it, stays, and is read back from the machine', async (t) => {
  const d = await TOOLS.vps(t, FILES, { machines: [rented({ cpus: 4 })] });
  const last = () => d.calls.findLast((c) => c.method === 'POST' && c.path.endsWith('/docker')).body;
  const one = merged(COMPOSE, numbersOf({ procs: 3, cores: 4, compose: COMPOSE }), MANY);
  const no = await d.tool('up', 'main', '--procs', '5', '--go');
  assert.equal(no.code, 2);
  assert.match(no.text, /^--procs 5 is too much for a machine with 4 cores: 3 is right/m);
  assert.deepEqual(d.changes(), [], 'nothing was sent');
  const up = await d.tool('up', 'main', '--procs', '3', '--go');
  assert.equal(up.code, 0, up.text);
  assert.equal(last().content, one);
  assert.deepEqual(Object.keys(envIn(last().environment)), ['HOST', 'GATE', 'COMMIT', 'REPO']);
  assert.match(up.text, /\nPROCESSES {3}3 hold the rooms, on 4 cores: /);
  assert.deepEqual([up.kept.procs, d.asked.at(-1).procs], [3, 3]);
  const next = await d.tool('update', 'next', '--go');
  assert.equal(next.code, 0, next.text);
  assert.deepEqual([last().content, next.kept.procs, d.asked.at(-1).procs], [one, 3, 3]);
  assert.equal((await d.tool('health')).code, 0);
  assert.equal(d.asked.at(-1).procs, 3);
  // the kept file is lost: the text on the machine says it
  rmSync(d.file);
  const lost = await d.tool('update', 'main', '--go', '--inline');
  assert.equal(lost.code, 0, lost.text);
  assert.deepEqual([lost.kept.procs, last().environment, /^ {6}MATCH_PROCS: "3"$/m.test(last().content), /\$\{/.test(last().content.replaceAll('$${', ''))], [3, null, true, false]);
  const two = await d.tool('update', 'main', '--procs', '2', '--go');
  assert.equal(two.code, 0, two.text);
  assert.equal(last().content, merged(COMPOSE, numbersOf({ procs: 2, cores: 4, compose: COMPOSE }), MANY));
  // a world that is made anew is today's again
  assert.equal((await d.tool('down', '--go')).kept.procs, undefined);
  assert.equal((await d.tool('up', 'main', '--go')).code, 0);
  assert.deepEqual([last().content, d.asked.at(-1).procs], [COMPOSE, undefined]);
  // a machine without the word gets today's text
  const plain2 = await TOOLS.vps(t, FILES, { machines: [rented({ cpus: 4 })] });
  const r = await plain2.tool('up', 'main', '--go');
  assert.equal(r.code, 0, r.text);
  assert.deepEqual([plain2.calls.findLast((c) => c.path.endsWith('/docker') && c.method === 'POST').body.content, r.kept.procs, plain2.asked.at(-1).procs], [COMPOSE, undefined, undefined]);
});

test('the list of calls: the bigger sizes only in a run that was asked for one', async () => {
  const good = {
    label: 'world-machine', region: 'in-bom-2', type: 'g7-dedicated-8-4', tags: ['world-linode', `commit-${COMMIT}`], backups_enabled: false, image: 'linode/ubuntu24.04', booted: true,
    authorized_keys: ['ssh-rsa AAAA'], metadata: { user_data: 'A'.repeat(200) }, interface_generation: 'legacy_config', firewall_id: 8,
  };
  const send = (more) => clientOf({ api: 'http://127.0.0.1:9', calls: linodeTool.callsOf({ wall: 8, ...more }), headers: async () => {
    throw new Error('it leaves');
  }, sleep: async () => {} });
  const { MORE_TYPES } = linodeTool;
  assert.deepEqual(MORE_TYPES, { 4: 'g7-dedicated-8-4', 8: 'g7-dedicated-16-8' });
  await assert.rejects(send()('POST', '/linode/instances', good), /refused here, nothing was sent/);
  await assert.rejects(send()('GET', '/linode/types/g7-dedicated-8-4'), /refused here/);
  await assert.rejects(send({ more: { type: MORE_TYPES[4] } })('POST', '/linode/instances', good), /no answer \(Error\)/, 'let through');
  for (const type of ['g7-dedicated-16-8', 'g7-dedicated-4-2', 'g6-dedicated-56']) await assert.rejects(send({ more: { type: MORE_TYPES[4] } })('POST', '/linode/instances', { ...good, type }), /refused here/, type);
  await assert.rejects(send({ more: { type: MORE_TYPES[4] } })('GET', '/linode/types/g7-dedicated-16-8'), /refused here/);
});

// ------------------------------------------------------------ the check, and the processes

/** A whole world on this machine (check.test.mjs), its match server with these settings. */
async function wholeWorld(t, settings = {}, main = ['match/src/node/main.js']) {
  const dir = mkdtempSync(join(tmpdir(), 'wa-world-procs-'));
  const lines = [];
  const front = await standIn({ gate: GATE });
  const [matchPort, loopPort] = [await freePort(), await freePort()];
  const world = await startWorld(configOf({
    ORIGIN: front.origin, DATA: join(dir, 'data'), KEYS: join(dir, 'keys'), MATCH_INSIDE: `http://127.0.0.1:${matchPort}`, API_PORT: '0', RELAY_PORT: '0', STATUS_PORT: '0',
  }), { log: (l) => lines.push(clean(l)), onDead: () => {} });
  Object.assign(front.to, { api: world.api, relay: world.relay, match: `http://127.0.0.1:${matchPort}` });
  const match = spawn(process.execPath, ['--disable-warning=ExperimentalWarning', `--env-file=${join(dir, 'keys', 'match.env')}`, '--import', './world/loopback.mjs', ...main], {
    cwd: SERVER, stdio: ['ignore', 'pipe', 'pipe'],
    env: { PATH: process.env.PATH, PORT: String(matchPort), MATCH_DB: join(dir, 'match.db'), MATCH_API_URL: `http://127.0.0.1:${loopPort}`, LOOPBACK: `${loopPort}:127.0.0.1:${new URL(world.api).port}`, ...settings },
  });
  for (const s of [match.stdout, match.stderr]) s.on('data', (d) => lines.push(String(d)));
  t.after(async () => {
    const gone = new Promise((ok) => match.on('close', ok));
    match.kill('SIGTERM');                          // (its own processes end with it)
    await Promise.race([gone, new Promise((ok) => setTimeout(ok, 10000))]);
    match.kill('SIGKILL');
    front.stop();
    await world.stop();
    rmSync(dir, { recursive: true, force: true });
  });
  let up = false;
  for (const end = Date.now() + 60000; !up && Date.now() < end; await new Promise((ok) => setTimeout(ok, 50))) up = await fetch(`http://127.0.0.1:${matchPort}/`).then((r) => r.status === 404, () => false);
  assert.ok(up, `the match server does not answer\n${lines.join('\n')}`);
  const w = addressOf(front.url);
  // one check: what it says and what came of it. (Matches in real time need a little of this machine: when something
  // else takes all of it for some seconds, and for that reason alone, they are played again)
  const play = async (o) => {
    for (let n = 1; ; n++) {
      const said = [];
      o.first?.();
      const r = await check(w, { say: (l) => said.push(l), inside: world.status, seconds: 1, ...o });
      if (r.ok || n === 3 || r.failed.join() !== 'inputs sent, snapshots received') return { ...r, text: said.join('\n') };
    }
  };
  const file = join(dir, 'world.url');
  writeFileSync(file, `${front.url}\n`);
  return { front, w, file, counts: () => world.counts(), lines, play, match };
}

test('the real match server in two processes: each of them takes a room, and the check says so', { timeout: 300000 }, async (t) => {
  // (machine_rooms.mjs: what a process measures of this computer is put aside, so that only its rooms decide)
  const d = await wholeWorld(t, { MATCH_PROCS: '2' }, ['match/test/machine_main.mjs', JSON.stringify({ program: join(SERVER, 'match/test/machine_rooms.mjs'), numbers: { MAKE_MS: 60000 } })]);
  const before = (await d.counts()).matches;
  const r = await d.play({ procs: 2 });
  assert.ok(r.ok, `${r.text}\n${d.lines.join('\n')}`);
  assert.match(r.text, /\nPASS {2}the match server runs in 2 processes {2}\(it says 2\)\n {6}2 processes hold the rooms; one that is 70 % busy counts as full\nPASS {2}8 new accounts say hello\n/);
  assert.match(r.text, /\n {6}before the matches:\n {6}process 0: \d+ rooms?, \d+ players?, busy 0 %, late 0 %, commit not known\n {6}process 1: /);
  assert.match(r.text, /\nPASS {2}every process of the match server took a room {2}\(4 matches on 2\)\n/);
  assert.equal(((await d.counts()).matches - before) % 4, 0, 'and every result came back');
  // the gate's holder alone sees it, and by no other way
  const of = async (path) => {
    const x = await fetch(`${d.front.origin}${path}`);
    return [x.status, (await x.text()).length > 0];
  };
  assert.deepEqual([await of(`/${GATE}/match`), await of('/state'), await of(`/${GATE}/state`)], [[200, true], [404, false], [404, false]]);
});

test('a server that is full for a moment only: the check tries again, as a player does', async () => {
  const says = { new: [], start: [] };
  const asked = [];
  const account = (name) => ({
    call: async (_, path, v) => {
      const what = v.start ? 'start' : v.code === 'new' ? 'new' : v.team === undefined ? 'seat' : 'join';
      asked.push(`${name} ${what}`);
      if (says[what]?.shift()) return { ok: false, status: 503, err: 'full' };
      if (what === 'new') return { ok: true, code: '123456' };
      return what === 'join' ? { ok: true, members: [1, 2] } : { ok: true, ticket: 't', room: 'r', slot: name === 'a' ? 0 : 1 };
    },
  });
  const [a, b] = [account('a'), account('b')];
  Object.assign(says, { new: [true], start: [true] });
  assert.equal((await seatsOf(a, b, 60000)).seats?.length, 2);
  assert.deepEqual(asked, ['a new', 'a new', 'b join', 'a start', 'b seat', 'a new', 'b join', 'a start', 'b seat']);
  says.new = [true];
  assert.equal((await seatsOf(a, b)).wrong?.err, 'full', 'without that patience it is said at once');
  a.call = async () => ({ ok: false, status: 409, err: 'version' });
  assert.equal((await seatsOf(a, b, 60000)).wrong?.err, 'version', 'and what is no such moment too');
});

test('check.mjs names the process that took no room', { timeout: 300000 }, async (t) => {
  const d = await wholeWorld(t);
  // The match server here runs in one process. What it would say with two of them is made up: until the third look
  // no room is there, and from then on each look finds one more, on the next of the processes that take any.
  let looks = 0;
  let takes = [];
  const last = { v: 1, commit: NEXT, up_s: 9, full_at: 70, waiting: {}, codes: 0, seats: 0 };
  const says = http.createServer((req, res) => {
    const rooms = [0, 0];
    for (let i = 0; i < Math.min(looks - 2, 4); i++) rooms[takes[i % takes.length]]++;
    looks++;
    const procs = rooms.map((r, n) => ({ n, commit: NEXT, ver: '1.2', state: 'on', rooms: r, players: 2 * r, busy: 1 + 4 * r, late: 0, worst: 2, skipped: 0, mb: 80, outbox: 0, up_s: 9, deaths: 0 }));
    res.writeHead(req.url === '/state' ? 200 : 404, { 'content-type': 'application/json' }).end(JSON.stringify({ ...last, procs }));
  });
  await new Promise((ok) => says.listen(0, '127.0.0.1', ok));
  t.after(() => {
    says.close();
    says.closeAllConnections();
  });
  d.front.to.state = `http://127.0.0.1:${says.address().port}`;
  const first = () => (looks = 0);

  takes = [0, 1];
  const before = (await d.counts()).matches;
  const good = await d.play({ first });
  assert.ok(good.ok, `${good.text}\n${d.lines.join('\n')}`);
  assert.match(good.text, /\n {6}2 processes hold the rooms; one that is 70 % busy counts as full\n/);
  assert.match(good.text, /\n {6}before the matches:\n {6}process 0: 0 rooms, 0 players, busy 1 %, late 0 %, commit beef00000000\n {6}process 1: 0 rooms, 0 players, busy 1 %, late 0 %, commit beef00000000\n/);
  assert.match(good.text, /\n {6}while the 4 matches are played:\n {6}process 0: 2 rooms, 4 players, busy 9 %, late 0 %, commit beef00000000\n {6}process 1: 2 rooms, 4 players, [^\n]*\nPASS {2}every process of the match server took a room {2}\(4 matches on 2\)\n/);
  assert.equal(((await d.counts()).matches - before) % 4, 0, 'two matches for each process');

  takes = [1];
  const bad = await d.play({ first, matches: 2 });
  assert.deepEqual(bad.failed, ['process 0 of the match server took no room'], bad.text);
  assert.match(bad.text, /\nFAIL {2}process 0 of the match server took no room {2}\(2 matches went to the others\)\n/);
  // fewer matches than processes prove nothing of it, and another number of processes than the one that was asked for does
  const few = await d.play({ first, matches: 1 });
  assert.deepEqual([few.ok, few.left.at(-1)], [true, 'every process of the match server took a room'], few.text);
  first();
  const look = await d.play({ look: true, procs: 3 });
  assert.deepEqual(look.failed, ['the match server runs in 3 processes'], look.text);
  assert.match(look.text, /FAIL {2}the match server runs in 3 processes {2}\(it says 2\)\n[^]*\n {6}process 1: 0 rooms/);
  assert.deepEqual((await d.play({ look: true, procs: 2 })).failed, []);
  // and as the tools call it, a program of its own with the number they keep
  for (const [procs, code] of [[3, 1], [2, 0]]) {
    const p = spawn(process.execPath, ['--input-type=module', '-e', `import { checkOutside } from './world/machine.mjs';
      process.exit(checkOutside(process.argv[1], { env: process.env, say: console.log, look: true, procs: ${procs} }) ? 0 : 1);`, d.file], { cwd: SERVER, env: { PATH: process.env.PATH } });
    let out = '';
    for (const s of [p.stdout, p.stderr]) s.on('data', (b) => (out += b));
    assert.equal(await new Promise((ok) => p.on('close', ok)), code, out);
    assert.ok(out.includes(`   ${code ? 'FAIL' : 'PASS'}  the match server runs in ${procs} processes  (it says 2)\n`), out);
  }

  // the server as it really is, in one process: not a word of all this, but when somebody asks for several
  d.front.to.state = '';
  const one = await d.play({ look: true });
  assert.ok(one.ok && !/process/.test(one.text), one.text);
  assert.deepEqual((await d.play({ look: true, procs: 1 })).failed, ['the match server runs in 1 process']);
  assert.ok(![good, bad, look].some((r) => r.text.includes(GATE) || r.text.includes('127.0.0.1')));
});
