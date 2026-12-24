// The match server on all cores of a machine: the kit's one setting (--procs N) from the tool's command to
// the files on the machine, the way through the front to what the match server says of its processes
// (GET /state), and what the check makes of it. Without --procs everything is as it was, byte for byte.
// And the load test on a machine of its own (linode.mjs load): whatever comes in between, the machine goes.
import assert from 'node:assert/strict';
import { spawn, spawnSync } from 'node:child_process';
import { createHash } from 'node:crypto';
import { EventEmitter } from 'node:events';
import { mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import http from 'node:http';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { gunzipSync } from 'node:zlib';
import { RATE } from '../../src/config.js';
import * as azureTool from '../azure.mjs';
import { addressOf, check, seatsOf, wrongWays } from '../check.mjs';
import { LIMITS, STATE, setupText, startUp } from '../cloudinit.mjs';
import * as linodeTool from '../linode.mjs';
import { clientOf, misfit } from '../machine.mjs';
import { envOf, loadOf, merged, numbersOf, rightFor, wrongN } from '../procs.mjs';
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
      api: p.api, env, say: (l) => lines.push(l) && more.heard?.(l, p), sleep: p.clock.sleep, now: p.clock.now, git: gitOf(files), ...more.also?.(p),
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
    'azure: the start-up text': '9ab282f210b25e3f01c9d2e5',
    'azure: the same with a mail': 'a6e5dedf528c420db4ee23a9',
    'linode: the start-up text': 'c276ab89ec12c9323d7dc49b',
    'azure: setup.sh': 'da244423f102951dcb9a0d20',
    'linode: setup.sh': '912b059602773fc8c31835eb',
    'azure: what is run on the machine': '84283ff425371f290290dfdf',
    'linode: every call that changes something': '6 calls, ebbcb9b83af012f1ec865c32',
    'azure: every call that changes something': '20 calls, 71e252a044f662ed3afd4dd5',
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
  // and README.txt has the same for whoever writes them by hand
  const readme = text('README.txt').split('\n');
  const at = readme.findIndex((l) => /^ +cores +MATCH_PROCS \(N\) /.test(l));
  assert.ok(at > 0, 'the table');
  const names = readme[at].replace(' (N)', '').trim().split(/ +/).slice(1);
  const rows = readme.slice(at + 1, at + 4).map((l) => l.trim().split(/ +/));
  assert.deepEqual(rows.map(([cores, ...v]) => [cores, v.map((x, i) => `${names[i]}=${x}`).join(' ')]), [2, 4, 8].map((c) => [`${c}`, of('compose.yaml', c)]));
  assert.match(readme.join(' '), / MATCH_MEM=1536m and FRONT_CPUS=0\.5 at least/, 'what match_only.yaml has of its own');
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
  // (a machine of which the provider does not say how many it has)
  for (const cores of [undefined, null, NaN, 0]) {
    assert.match(wrongN(3, cores), /^--procs 3: it is not known how many cores this machine has/);
    assert.throws(() => numbersOf({ procs: 3, cores, compose: text('compose.yaml') }), /not known how many cores/);
  }
  assert.throws(() => numbersOf({ procs: 1, cores: 2, compose: 'services: {}\n' }), /the compose text has no mem_limit for match/);
});

// {service: its lines without the four blanks}, of a text as the kit writes them
function servicesOf(yaml) {
  const out = {};
  let name = '';
  for (const line of yaml.slice(yaml.indexOf('services:\n') + 10).split('\n')) {
    if (/^\S/.test(line)) break;
    const m = /^ {2}([a-z]+):(?: \{ (.*) \})?$/.exec(line);
    if (m) out[name = m[1]] = m[2] ? [m[2]] : [];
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
    assert.deepEqual(r.calls.filter((c) => /^docker compose (?!version)/.test(c)), [`${kit} pull -q --policy missing`, `${kit} --profile fill rm -sf fill`, `${kit} up -d --remove-orphans`]);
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
  // the file with its address is lost, so its disk is made new: with --cores it uses its cores again, as when it was made
  rmSync(d.file);
  const again = await d.tool('up', 'main', '--cores', '4', '--fresh', '--go');
  assert.equal(again.code, 0, again.text);
  assert.match(filesOf(Buffer.from(d.machines[0].at.text, 'base64').toString())['/opt/world/world.env'].content, /^MATCH_PROCS=3\nMATCH_CPUS=3\.5\n/m);
  assert.deepEqual([again.kept.procs, d.asked.at(-1).procs], [3, 3]);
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
  const names = d.vm().machine.read('/opt/world/world.env').trim().split('\n').map((l) => l.split('=')[0]);
  assert.deepEqual(names.filter((n, i) => names.indexOf(n) !== i), [], 'each variable is there once');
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

test('Azure: an update that the machine does not take leaves every file of it as it was', async (t) => {
  const files = { ...FILES };
  const d = await TOOLS.azure(t, files);
  const up = await d.tool('up', 'main', '--procs', '1', '--go');
  assert.equal(up.code, 0, up.text);
  // (a damaged file: the new ones are looked at before any of them takes the place of an old one)
  const { machine } = d.vm();
  writeFileSync(join(machine.root, 'opt/world/world.env'), machine.read('/opt/world/world.env').replace(/^COMMIT=.*\n/m, ''));
  const all = () => Object.fromEntries(['compose.yaml', 'over.yaml', 'setup.sh', 'world.env'].map((f) => [f, machine.read(`/opt/world/${f}`)]));
  const before = all();
  Object.assign(files, { 'compose.yaml': `${COMPOSE}# another one\n`, 'many.yaml': `${MANY}# another one\n` });
  const r = await d.tool('update', 'next', '--go');
  assert.equal(r.code, 1, r.text);
  assert.match(r.text, /the machine did not take the update; it runs on as before$/m);
  assert.deepEqual(all(), before);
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

// ------------------------------------------------------------ the load test on a machine of its own

const LOAD = text('load.yaml');

test('the overlay of the load test: only the test itself, the front and the commit, on the whole machine', () => {
  assert.ok(/^[\x20-\x7e\n]*$/.test(LOAD) && LOAD.length < 2048, `${LOAD.length} plain characters`);
  const [own, all] = [servicesOf(LOAD), servicesOf(COMPOSE)];
  const off = (s) => own[s]?.join() === 'profiles: ["no"]' || all[s].includes('profiles: [fill]');   // (the scripted players: only when asked for)
  assert.deepEqual(Object.keys(all).filter((s) => !off(s)), ['code', 'match', 'front'], 'nothing else of the world starts');
  assert.deepEqual(own, {
    npm: ['profiles: ["no"]'], world: ['profiles: ["no"]'], check: ['profiles: ["no"]'],
    match: [
      'cpus: ${MATCH_CPUS:?}', 'mem_limit: ${MATCH_MEM:?}', 'pids_limit: ${MATCH_PIDS:?}', 'environment: { MATCH_API_URL: "", FRONT: "${HOST:?}" }',
      'command: ["until [ -d $$AT ]; do sleep 1; done; cd $$AT; exec node --disable-warning=ExperimentalWarning match/load/many.mjs --serve 8080"]',
    ],
    front: ['cpus: ${FRONT_CPUS:?}', 'mem_limit: 512m', 'ulimits: { nofile: 16384 }', 'networks: { in: { aliases: ["${HOST:?}"] }, out: {} }'],
  });
  for (const cores of [4, 8]) {
    const vars = loadOf({ commit: COMMIT, cores });
    assert.deepEqual(vars, { OVER: 'load.yaml', BASE: COMMIT, MATCH_CPUS: `${cores}`, MATCH_MEM: `${1536 * cores}m`, MATCH_PIDS: '512', FRONT_CPUS: `${cores}` });
    for (const [, name] of LOAD.replace(/^#.*$/gm, '').matchAll(/\$\{([A-Z_]+):\?\}/g)) assert.ok(name === 'HOST' || vars[name], name);
    assert.ok(startUp({ provider: 'linode', compose: COMPOSE, over: LOAD, vars: { GATE, COMMIT, REPO, ...vars } }).length < LIMITS.linode);
  }
});

test('the list of calls of a load test: names and a size of its own, and no way to change a machine', () => {
  const calls = linodeTool.callsOf({ id: 7, wall: 8, more: { type: 'g7-dedicated-16-8', load: true } });
  const world = linodeTool.callsOf({ id: 7, wall: 8 });
  const may = (list, method, path, body) => list.some((c) => c[0] === method && c[1].test(path) && (body === undefined ? c[2] === undefined : c[2] && !misfit(body, c[2])));
  const machine = {
    label: 'world-load', region: 'in-bom-2', type: 'g7-dedicated-16-8', tags: ['world-linode', `commit-${COMMIT}`], backups_enabled: false, image: 'linode/ubuntu24.04', booted: true,
    authorized_keys: ['ssh-rsa AAAA'], metadata: { user_data: 'A'.repeat(200) }, interface_generation: 'legacy_config', firewall_id: 8,
  };
  assert.ok(may(calls, 'POST', '/linode/instances', machine));
  for (const more of [{ label: 'world-machine' }, { type: 'g7-dedicated-8-4' }, { type: 'g7-dedicated-4-2' }, { firewall_id: 9 }]) assert.ok(!may(calls, 'POST', '/linode/instances', { ...machine, ...more }), JSON.stringify(more));
  const wall = { label: 'world-load', tags: ['world-linode'], rules: linodeTool.RULES };
  assert.ok(may(calls, 'POST', '/networking/firewalls', wall) && !may(calls, 'POST', '/networking/firewalls', { ...wall, label: 'world-firewall' }));
  assert.ok(!may(world, 'POST', '/linode/instances', machine) && !may(world, 'POST', '/networking/firewalls', wall), 'and a world has no load test\'s names');
  assert.ok(may(calls, 'DELETE', '/linode/instances/7') && !may(calls, 'DELETE', '/linode/instances/9') && !may(calls, 'DELETE', '/networking/firewalls/9'));
  assert.deepEqual(calls.filter((c) => c[0] !== 'GET').map((c) => c[0]).sort(), ['DELETE', 'DELETE', 'POST', 'POST', 'POST', 'PUT'], 'one PUT: the rules of its firewall');
  assert.ok(!may(calls, 'PUT', '/linode/instances/7', { tags: ['world-linode', `commit-${COMMIT}`] }));
});

const TABLE = ['THE MATCH SERVER ON A MACHINE WITH 8 CORES: it runs on 0,1,2,3, the phones on 4,5,6,7', ' mode   N  rooms', ' solo   1     10', ' solo   3     28', 'PASS        solo: 3 processes held 56 players in time, 2.80 times those of one (2.6 is needed)'];
const RESULT = { v: 1, good: true, rows: [{ mode: 'solo', procs: 1 }], lines: TABLE.slice(-1) };

/**
 * linode.mjs at its stand-in, with a load test on the machine that says one line more at every look. at(k, p): what is
 * another at look k (null: no answer); on: [a line of the tool, what happens when it says it]; signal(name): Ctrl+C and the like.
 */
async function loading(t, { faults = {}, at = () => ({}), on = [], files = { 'compose.yaml': COMPOSE, 'load.yaml': LOAD, 'many.yaml': MANY } } = {}) {
  const signals = new EventEmitter();
  const urls = new Set();
  let looks = 0;
  const signal = (name = 'SIGINT') => assert.ok(signals.emit(name), `${name}: nobody listens`);
  const d = await desk(t, {
    tool: linodeTool, at: linode({ faults }), env: { LINODE_TOKEN: 'the-word-of-nobody' }, files,
    heard: (line, p) => {
      for (const [what, then] of on) if (what.test(line)) then({ signal, p });
    },
    also: (p) => ({
      there: p.there, signals,
      look: async (url) => {
        urls.add(url);
        if (!await p.there(new URL(url).hostname)) return null;
        const k = ++looks;
        const more = at(k, { signal, signals, p });
        const done = k > TABLE.length;
        return more && { v: 1, load: { began: 5, at: `solo, 1 process: ${k} rooms`, done, failed: '', lines: TABLE.slice(0, k), result: done ? RESULT : null, ...more } };
      },
    }),
  });
  const left = () => [d.machines, d.walls].map((l) => l.map((x) => x.label));
  return { ...d, urls, left, signals };
}

test('load without --go: what it costs comes first, then what it makes and what it deletes; nothing is sent', async (t) => {
  const d = await loading(t);
  const r = await d.tool('load', 'main');
  assert.equal(r.code, 0, r.text);
  assert.equal(r.text, `PRICE       0.26 dollars an hour, and every hour that is begun counts. With 18 % GST about 28.58 rupees an hour (a dollar taken as 93.16)
            It takes about an hour, so most likely 2 hours are counted: about 57 rupees. After 3 hours it is ended, whatever it does
LOAD TEST   how many players one machine holds in time, with commit c0ffee000000
            1. a machine of its own is made in Mumbai: world-load, 8 cores, half of them for the match server, half for the phones that
               play on it. A world that runs is not touched, and no player notices anything
            2. the test runs there by itself, and its table is printed here line by line
            3. the machine, its disk and its firewall are deleted: at the end, after an error, after Ctrl+C
            This computer has to stay on, with this window open, until 3 is done. If it goes away before that, the machine stays and
            costs money until this is run:  node world/linode.mjs load --away --go
WOULD SEND  POST /networking/firewalls
            TCP 80 and 443 from anywhere, everything else is refused
WOULD SEND  POST /linode/instances
            g7-dedicated-16-8 in in-bom-2, linode/ubuntu24.04, commit c0ffee000000
            the firewall on it from its first moment; the start-up text, which nobody can read back
            the machine's only key is of nobody: its private half is thrown away at once; no password is set
WOULD SEND  DELETE /linode/instances
            the machine and its disk
WOULD SEND  DELETE /networking/firewalls
            its firewall
nothing was sent that changes anything (--go sends it)`);
  assert.deepEqual([d.changes(), r.kept, d.signals.eventNames()], [[], null, []]);
});

test('load: beside a world that runs, from its machine to its table, and everything of it is gone', async (t) => {
  // (this computer sleeps for twenty minutes in the middle, and the line is not there at once after it)
  const d = await loading(t, { at: (k, { p }) => (k === 3 ? (p.clock.at += 1200000, {}) : k === 4 || k === 5 ? null : {}) });
  const world = await d.tool('up', 'main', '--go');
  assert.equal(world.code, 0, world.text);
  const [ids, gate] = [[d.machines[0].id, d.walls[0].id].map(String), world.kept.gate];
  d.calls.length = 0;
  const json = `${d.file}.numbers`;
  const r = await d.tool('load', 'next', '--go', '--json', json);
  assert.equal(r.code, 0, r.text);
  assert.match(r.text, /^PRICE {7}0\.26 dollars an hour/, 'the price first');
  for (const l of TABLE) assert.equal(r.text.split('\n').filter((x) => x === l).length, 1, l);
  assert.match(r.text, /\nSEND {2}DELETE \/linode\/instances\n {12}the machine and its disk\nOK {10}the machine and its disk: gone\nSEND {2}DELETE \/networking\/firewalls\n {12}its firewall\nOK {10}its firewall: gone\nTHE COST {4}1 hour is begun: 0\.26 dollars, with 18 % GST about 29 rupees\nNOTHING OF THE LOAD TEST RUNS OR COSTS ANY MORE$/);
  assert.deepEqual(d.left(), [['world-machine'], ['world-firewall']], 'the world is there as before');
  assert.deepEqual(r.kept, world.kept, 'and so is what is kept about it');
  assert.deepEqual(JSON.parse(readFileSync(json, 'utf8')), RESULT);
  assert.deepEqual(d.changes(), ['POST /networking/firewalls', 'POST /linode/instances', 'DELETE /linode/instances/N', 'DELETE /networking/firewalls/N']);
  assert.ok(d.calls.every((c) => !ids.some((id) => c.path.split('/').includes(id))), 'no call to anything of the world');
  // the machine has the test on it, a gate of its own, and nobody's key
  const { body } = d.calls.find((c) => c.method === 'POST' && c.path === '/linode/instances');
  assert.deepEqual([body.label, body.type, body.tags], ['world-load', 'g7-dedicated-16-8', ['world-linode', `commit-${NEXT}`]]);
  const on = filesOf(Buffer.from(body.metadata.user_data, 'base64').toString());
  const [env, over] = ['world.env', 'over.yaml'].map((f) => on[`/opt/world/${f}`].content);
  assert.equal(over.trim(), LOAD.trim());
  const own = /^GATE=([a-z0-9]{32})$/m.exec(env)[1];
  assert.notEqual(own, gate);
  assert.equal(env.replace(own, '<gate>').trim(), ['GATE=<gate>', `COMMIT=${NEXT}`, `REPO=${REPO}`, 'OVER=load.yaml', `BASE=${NEXT}`, 'MATCH_CPUS=8', 'MATCH_MEM=12288m', 'MATCH_PIDS=512', 'FRONT_CPUS=8'].join('\n'));
  assert.deepEqual([...d.urls], [`https://192-0-2-78.ip.linodeusercontent.com/${own}/match`]);
  assert.ok(!r.text.includes(own) && !/192[.-]0[.-]2/.test(r.text), 'no gate and no address in what it says');
  assert.deepEqual(d.signals.eventNames(), [], 'Ctrl+C is as it was');
});

test('load: whatever comes in between, the machine is deleted', { timeout: 300000 }, async (t) => {
  const [POST_WALL, POST, DELETE] = [/^SEND {2}POST \/networking/, /^SEND {2}POST \/linode/, /^SEND {2}DELETE \/linode/];
  const MINUTE = 60000;
  for (const [what, o, said] of [
    ['the answer to its making is lost', { faults: { lost: /^POST \/linode\/instances$/ } }, /^NOT DONE {4}POST \/linode\/instances: no answer \([A-Z_]+\)$[^]*^THE COST {4}1 hour is begun: /m],
    ['and it is made only two minutes after that', { faults: { lost: /^POST \/linode\/instances$/, late: 2 * MINUTE } }, /^NOT DONE {4}POST \/linode\/instances: no answer[^]*^ {3}no machine is there\. An answer was lost, so it is looked for 5 minutes more$[^]*^SEND {2}DELETE \/linode\/instances$[^]*^THE COST/m],
    ['the answer to its firewall is lost', { faults: { lost: /^POST \/networking\/firewalls$/ } }, /^NOT DONE {4}POST \/networking\/firewalls: no answer/m],
    ['a page comes instead of an answer, and it is made two minutes after that', { faults: { odd: /^POST \/linode\/instances$/, late: 2 * MINUTE } }, /^NOT DONE {4}POST \/linode\/instances: an answer that does not read \(no JSON\)[^]*^ {3}no machine is there\. An answer was lost, so it is looked for 5 minutes more$[^]*^THE COST/m],
    ['an answer without its number', { faults: { bare: [/^POST \/linode\/instances$/, 1] } }, /^NOT DONE {4}Linode's answer has no number for it$[^]*^ {3}no machine is there\. An answer was lost/m],
    ['lists without a list when it is deleted', { at: (k, { p }) => (k > 3 ? (p.faults.bare ??= [/^GET \//, 3], null) : {}) }, /^NOTE {8}not deleted yet: GET \/linode\/instances: an answer without its list\. Is it Linode that answers here\?; it is tried again and again$[^]*^THE COST/m],
    ['Ctrl+C at once, and the list does not show the new machine yet', { faults: { behind: 2 * MINUTE }, on: [[POST, ({ signal }) => signal()]] }, /^STOP {8}Ctrl\+C: [^]*^OK {10}the machine and its disk: gone$[^]*^THE COST/m],
    ['it never starts', { faults: { slow: true } }, /^NOT DONE {4}the machine's first start: not done after 15 minutes$/m],
    ['the test never answers', { faults: { dark: true } }, /^NOT DONE {4}the load test gave no answer in 25 minutes: the machine could not set itself up, or this network does not let its name through$/m],
    ['no answers any more in the middle', { at: (k) => (k > 3 ? null : {}) }, /^NOT DONE {4}the load test gave no answer any more, for 10 minutes$/m],
    ['answers that are none', { at: (k) => (k > 3 ? { lines: 7 } : {}) }, /^NOT DONE {4}the load test gave no answer any more/m],
    ['the test cannot go on', { at: (k) => (k > 3 ? { done: true, failed: 'Error: many: the server ended (1)\n    at x', result: null } : {}) }, /^NOT DONE {4}the load test could not go on: Error: many: the server ended \(1\)$/m],
    ['the test fell over and began again', { at: (k) => (k > 3 ? { began: 6 } : {}) }, /^NOT DONE {4}the load test fell over on the machine and began again$/m],
    ['it never comes to an end', { at: () => ({ done: false }) }, /^NOT DONE {4}the load test has not come to its end in 3 hours$/m],
    ['this account may not make such a machine', { faults: { limit: true } }, /^NOT DONE {4}POST \/linode\/instances: the account may not make this yet: [^\n]*; one with 4 cores it may have all the same: load next --cores 4 --go$/m],
    ['deleting is refused at first', { faults: { busy: 3 }, at: (k) => (k > 3 ? null : {}) }, /^NOTE {8}not deleted yet: DELETE \/linode\/instances: Linode says no, HTTP 400 \(Linode busy\.\); it is tried again and again$/m],
    ['the line is down for ten minutes when it is deleted', { at: (k, { p }) => (k > 3 ? (p.faults.down ??= p.clock.at + 20 * MINUTE, null) : {}) }, /^NOTE {8}not deleted yet: GET \/linode\/instances[^\n]*: no answer/m],
    ['and for fifty', { at: (k, { p }) => (k > 3 ? (p.faults.down ??= p.clock.at + 60 * MINUTE, null) : {}) }, /^NOTE {8}not deleted yet: GET \/linode\/instances[^\n]*: no answer[^]*^THE COST {4}2 hours are begun: /m],
    ['Ctrl+C before the machine is made', { on: [[POST_WALL, ({ signal }) => signal()]] }, /^STOP {8}Ctrl\+C: /m],
    ['Ctrl+C while it is made', { on: [[POST, ({ signal }) => signal()]] }, /^STOP {8}Ctrl\+C: /m],
    ['Ctrl+C while its answer is lost', { faults: { lost: /^POST \/linode\/instances$/, late: MINUTE }, on: [[POST, ({ signal }) => signal()]] }, /^STOP {8}Ctrl\+C: /m],
    ['Ctrl+C while the test is waited for', { on: [[/^the machine sets itself up/, ({ signal }) => signal()]] }, /^STOP {8}Ctrl\+C: /m],
    ['Ctrl+C in the middle, and again and again', { at: (k, { signal }) => (k === 3 ? signal() : {}), on: [[DELETE, ({ signal, p }) => {
      signal();
      p.clock.at += MINUTE;
      signal('SIGTERM');
    }]] }, /^STOP {8}Ctrl\+C: [^]*^SEND {2}DELETE \/linode\/instances$[^]*^ {12}it is being deleted: a moment, please$/m],
    ['the window is closed', { at: (k, { signal }) => (k === 3 ? signal('SIGHUP') : {}) }, /^STOP {8}this window was closed: /m],
    ['this computer is switched off', { at: (k, { signal }) => (k === 3 ? signal('SIGTERM') : {}) }, /^STOP {8}this program was told to end: /m],
  ]) {
    const d = await loading(t, o);
    const r = await d.tool('load', 'next', '--go');
    assert.equal(r.code, 1, `${what}\n${r.text}`);
    assert.match(r.text, said, what);
    assert.match(r.text, /\nNOTHING OF THE LOAD TEST RUNS OR COSTS ANY MORE$/, what);
    assert.deepEqual(d.left(), [[], []], `${what}: nothing is left\n${r.text}`);
    if (/before the machine/.test(what)) assert.ok(!d.changes().includes('POST /linode/instances'), 'and none was made');
    assert.equal(r.kept, null);
    d.stop();
  }
  // a fault of the tool itself, wherever it comes up: the same, and only then it is said as one
  for (const o of [
    { at: (k, { signals }) => (k === 3 ? signals.emit('uncaughtException', new TypeError('a fault of its own')) : {}) },
    { on: [[/^the machine sets itself up/, () => {
      throw new TypeError('a fault of its own');
    }]] },
  ]) {
    const d = await loading(t, o);
    await assert.rejects(d.tool('load', 'next', '--go'), /^TypeError: a fault of its own$/);
    assert.deepEqual(d.left(), [[], []]);
    assert.deepEqual(d.signals.eventNames(), []);
  }
});

test('load: Ctrl+C, a closed window and the end of the computer, for real: the program that works gets it and puts everything away', { timeout: 200000 }, async (t) => {
  const dir = mkdtempSync(join(tmpdir(), 'wa-world-load-'));
  t.after(() => rmSync(dir, { recursive: true, force: true }));
  // the tool as it is started by hand, but at the stand-in, and with a load test that never says anything
  const program = join(dir, 'tool.mjs');
  const from = (file) => JSON.stringify(new URL(file, import.meta.url).href);
  writeFileSync(program, `import { writeFileSync } from 'node:fs';
import { run } from ${from('../linode.mjs')};
import { started } from ${from('../machine.mjs')};
import { linode } from ${from('./linode-provider.mjs')};
await started(import.meta.url, async ([end]) => {
  const p = await linode();
  const git = ([what, arg]) => ({ 'rev-parse': '${COMMIT}', branch: 'origin/main', show: 'services: {}', remote: '${REPO}' })[what];
  const code = await run(['load', 'main', '--go'], { api: p.api, env: { LINODE_TOKEN: p.bearer }, sleep: p.clock.sleep, now: p.clock.now, git, there: p.there, look: () => new Promise((r) => setTimeout(r, 1e9)) });
  writeFileSync(end, JSON.stringify([code, p.machines.length, p.walls.length, process.env.NODE_USE_ENV_PROXY ?? 'itself', p.changes().length]));
  return code;
});
`);
  const plainEnv = Object.fromEntries(Object.entries(process.env).filter(([k]) => !/proxy/i.test(k)));
  for (const [signal, proxy, closed] of [['SIGINT', false], ['SIGTERM', true], ['SIGHUP', true, true], ['SIGINT', true]]) {
    const end = join(dir, `${signal}-${proxy}`);
    const child = spawn(process.execPath, [program, end], { env: { ...plainEnv, ...(proxy ? { HTTPS_PROXY: 'http://127.0.0.1:9', NO_PROXY: '127.0.0.1' } : {}) }, stdio: ['ignore', 'pipe', 'pipe'] });
    let said = '';
    const gone = new Promise((ok) => child.on('exit', ok));
    const waits = new Promise((ok) => {
      for (const s of [child.stdout, child.stderr]) {
        s.on('data', (x) => {
          said += x;
          if (/sets itself up/.test(said)) ok();
        });
      }
    });
    await Promise.race([waits, gone]);
    if (closed) for (const s of [child.stdout, child.stderr]) s.destroy();      // (nobody reads any more)
    child.kill(signal);
    assert.equal(await gone, 1, `${signal}\n${said}`);
    assert.deepEqual(JSON.parse(readFileSync(end, 'utf8')), [1, 0, 0, proxy ? '1' : 'itself', 4], `${signal}: made and deleted\n${said}`);
    if (!closed) assert.match(said, /\nSTOP {8}[^\n]+: the machine is deleted now\. A moment, please\n[^]*\nNOTHING OF THE LOAD TEST RUNS OR COSTS ANY MORE\n$/);
  }
});

test('load: two of them at the same time: each one deletes what it made itself, and nothing else', async (t) => {
  // the second one gets its firewall while the wish of the first one for its own is still on its way
  let second;
  let on;
  const beside = (d, word) => () => {
    second = d.tool('load', word, '--go');
    return new Promise((r) => (on = r));
  };
  const goes = [/^the machine sets itself up/, () => on?.()];
  const d = await loading(t, { on: [goes] });
  d.faults.held = [/^POST \/networking\/firewalls$/, beside(d, 'next')];
  const first = await d.tool('load', 'main', '--go');
  assert.equal(first.code, 1, first.text);
  assert.match(first.text, /^NOT DONE {4}POST \/networking\/firewalls: Linode says no, HTTP 400 \(label: Label must be unique\)$/m);
  assert.match(first.text, /\nNOTHING OF THIS LOAD TEST IS THERE\. Another one is, which was not started here, and it costs money\. When no load test runs at the moment: load --away --go deletes it$/);
  assert.doesNotMatch(first.text, /DELETE|THE COST/);
  const other = await second;
  assert.equal(other.code, 0, other.text);
  assert.match(other.text, /\nPASS {8}solo: [^]*\nNOTHING OF THE LOAD TEST RUNS OR COSTS ANY MORE$/);
  assert.deepEqual([d.changes(), d.left()], [['POST /networking/firewalls', 'POST /networking/firewalls', 'POST /linode/instances', 'DELETE /linode/instances/N', 'DELETE /networking/firewalls/N'], [[], []]]);

  // one is started while another one looks for the last time whether its own things are gone
  on = null;
  const e = await loading(t, { on: [goes, [/^ {12}its firewall$/, ({ p }) => {
    if (!on) p.faults.held = [/^GET \/linode\/instances$/, beside(e, 'next')];
  }]] });
  const ended = await e.tool('load', 'main', '--go');
  assert.equal(ended.code, 0, ended.text);
  assert.match(ended.text, /\nOK {10}its firewall: gone\nTHE COST {4}1 hour is begun: [^\n]*\nNOTHING OF THIS LOAD TEST IS THERE\. Another one is, /);
  const begun = await second;
  assert.equal(begun.code, 0, begun.text);
  const once = ['POST /networking/firewalls', 'POST /linode/instances', 'DELETE /linode/instances/N', 'DELETE /networking/firewalls/N'];
  assert.deepEqual([e.changes(), e.left()], [[...once, ...once], [[], []]]);
});

test('load: a line that stays down for an hour is said loudly, and load --away deletes it later', async (t) => {
  const HOUR = 3600000;
  const d = await loading(t, { at: (k, { p }) => (k > 3 ? (p.faults.down ??= p.clock.at + 2 * HOUR, null) : {}) });
  const r = await d.tool('load', 'next', '--go');
  assert.equal(r.code, 1);
  assert.match(r.text, /\nTHE MACHINE IS STILL THERE AND COSTS MONEY, 0\.26 dollars an hour\. As soon as this computer is online again:\n {12}node world\/linode\.mjs load --away --go\nor by hand in Cloud Manager: Linodes, world-load, Delete$/);
  assert.deepEqual(d.left(), [['world-load'], ['world-load']]);
  d.clock.at += 2 * HOUR;
  // it is in nobody's way: a world comes up beside it, and each command says that it is there
  const NOTE = /^NOTE {8}a machine of a load test is there too, and costs money\. When no load test runs at the moment: load --away --go deletes it$/m;
  const up = await d.tool('up', 'main', '--go');
  assert.equal(up.code, 0, up.text);
  for (const r2 of [up, await d.tool('status'), await d.tool('plan', 'next')]) assert.match(r2.text, NOTE);
  const again = await d.tool('load', 'next', '--go');
  assert.deepEqual([again.code, /STOPPED {5}a machine of a load test is there already, and costs money\. When no load test runs at the moment: load --away --go deletes it$/.test(again.text)], [1, true], again.text);
  const down = await d.tool('down', '--go');
  assert.match(down.text, /\nTHE WORLD IS GONE, but the machine of a load test is still there and costs money: load --away --go deletes it\n/);
  assert.doesNotMatch(down.text, /NOTHING OF THE WORLD/);
  d.calls.length = 0;
  const look = await d.tool('load', '--away');
  assert.equal(look.text, `WOULD SEND  DELETE /linode/instances
            the machine and its disk
WOULD SEND  DELETE /networking/firewalls
            its firewall
nothing was sent that changes anything (--go sends it)`);
  assert.deepEqual(d.changes(), []);
  const away = await d.tool('load', '--away', '--go');
  assert.equal(away.code, 0, away.text);
  assert.match(away.text, /\nNOTHING OF THE LOAD TEST RUNS OR COSTS ANY MORE$/);
  assert.deepEqual(d.left(), [[], []]);
  assert.deepEqual((await d.tool('load', '--away', '--go')).text, 'OK          nothing of a load test is there');
});

test('without a price that reads nothing is made: neither a world nor a load test', async (t) => {
  const d = await loading(t);
  for (const argv of [['load', 'main', '--go'], ['up', 'main', '--go'], ['up', 'main', '--cores', '4', '--go']]) {
    d.faults.bare = [/^GET \/linode\/types\//, 1];
    const r = await d.tool(...argv);
    assert.equal(r.code, 1, r.text);
    assert.match(r.text, /^STOPPED {5}GET \/linode\/types\/[\w-]+: an answer without a price\. Is it Linode that answers here\?$/m, `${argv}`);
  }
  assert.deepEqual([d.changes().filter((c) => /instances/.test(c)), d.machines], [[], []]);
});

test('load: which machine it takes, and what it does not take', async (t) => {
  const four = await loading(t, { faults: { full: 'g7-dedicated-16-8' } });
  const r = await four.tool('load', 'main', '--go');
  assert.equal(r.code, 0, r.text);
  assert.match(r.text, /^NOTE {8}Mumbai has no free machine with 8 cores at the moment: one with 4 is taken, which tries one process and two\nPRICE {7}0\.129 dollars an hour/);
  assert.equal(four.calls.find((c) => c.method === 'POST' && c.path === '/linode/instances').body.type, 'g7-dedicated-8-4');
  const no = await four.tool('load', 'main', '--cores', '8', '--go');
  assert.match(no.text, /^STOPPED {5}Mumbai has no free g7-dedicated-16-8 at the moment: again later, or with --cores 4$/);
  const other = await loading(t, { files: { 'compose.yaml': COMPOSE } });
  assert.match((await other.tool('load', 'main', '--go')).text, /^STOPPED {5}that commit has no world\/load\.yaml: a newer one$/);
  for (const [argv, why] of [
    [['load'], /^which commit\?/], [['load', 'main', '--unpushed'], /^--unpushed does not go with load/], [['load', 'main', '--procs', '3'], /^--procs does not go with load/], [['load', 'main', '--cheap'], /^--cheap does not go with load/],
    [['load', 'main', '--fresh'], /^--fresh does not go with load/], [['load', 'main', '--cores', '2'], /^--cores is 4 or 8/], [['up', 'main', '--away'], /^--away goes with load only/], [['up', 'main', '--json', 'x'], /^--json goes with load only/],
    [['load', 'main', '--go', '--json', join(other.file, 'no', 'folder.json')], /^the folder of --json is not there, or not to be written into/],
  ]) {
    const x = await other.tool(...argv);
    assert.deepEqual([x.code, why.test(x.text)], [2, true], `${argv}\n${x.text}`);
  }
  // somebody else's machine: as with up, this tool is not for that account; and nobody's name is taken
  const mixed = await loading(t);
  mixed.machines.push({ id: 5, label: 'web', tags: [], status: 'running', at: { start: 0, gone: null, up: 0, away: null } });
  assert.match((await mixed.tool('load', 'main', '--go')).text, /^STOPPED {5}this account has another machine, which this tool did not make/);
  mixed.machines[0].label = 'world-load';
  for (const argv of [['load', 'main', '--go'], ['load', '--away', '--go']]) assert.match((await mixed.tool(...argv)).text, /^STOPPED {5}the machine: something of this name is there that this tool did not make\. It is left alone$/);
  assert.deepEqual([other.changes(), mixed.changes()], [[], []]);
});

// ------------------------------------------------------------ the check, and the processes

/** A whole world on this machine (check.test.mjs), its match server with these settings. */
async function wholeWorld(t, settings = {}, main = ['match/src/node/main.js']) {
  const dir = mkdtempSync(join(tmpdir(), 'wa-world-procs-'));
  const lines = [];
  const faults = {};
  const front = await standIn({ gate: GATE, faults });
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
  return { front, faults, w, file, counts: () => world.counts(), lines, play, match };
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

test('a process that does not come up: the check says which one, and one that only needs a moment is waited for', { timeout: 300000 }, async (t) => {
  const dir = folder();
  const until = join(dir, 'until');
  writeFileSync(until, '');
  writeFileSync(join(dir, 'test.json'), JSON.stringify({ 1: { die: true, until } }));
  const d = await wholeWorld(t, { MATCH_PROCS: '2', MATCH_DB: join(dir, 'match.db') }, ['match/test/machine_main.mjs', JSON.stringify({ program: join(SERVER, 'match/test/machine_rooms.mjs'), numbers: { MAKE_MS: 60000, PAUSE_MS: 500 } })]);
  // (the match rooms it cannot know of are not open for that long: that alone would say nothing of the reason)
  const dead = await d.play({ look: true, procs: 2, patience: 0 });
  assert.deepEqual(dead.failed, ['the match server runs in 2 processes'], dead.text);
  assert.match(dead.text, /\nFAIL {2}the match server runs in 2 processes {2}\(it says 2, but process 1 does not run: it ended \d+ times? so far\)\n/);
  assert.deepEqual((await d.play({ look: true, patience: 0 })).failed, ['every process of the match server runs']);
  const soon = d.play({ look: true, procs: 2 });
  setTimeout(() => rmSync(until), 1500);
  const up = await soon;
  assert.ok(up.ok, `${up.text}\n${d.lines.join('')}`);
  assert.match(up.text, /\nPASS {2}the right ways in are open {2}\(200, 101, 101\)\n[^]*\nPASS {2}the match server runs in 2 processes {2}\(it says 2\)\n/);
  // and a match server that is not there at all has not "one process"
  d.match.kill('SIGKILL');
  await new Promise((ok) => (d.match.exitCode !== null || d.match.signalCode ? ok() : d.match.on('exit', ok)));
  const gone = await d.play({ look: true, procs: 2 });
  assert.ok(gone.failed.includes('what the match server says of its processes'), gone.text);
  assert.match(gone.text, /\nFAIL {2}what the match server says of its processes {2}\(HTTP 502\)$/);
  assert.doesNotMatch(gone.text, /runs in one/);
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

test('a server that stays full: the check asks for a minute, but never so often that the API stops its accounts', async (t) => {
  t.mock.timers.enable({ apis: ['setTimeout', 'Date'] });
  for (const at of ['new', 'start']) {
    const calls = { a: 0, b: 0 };
    const account = (name) => ({
      call: async (_, path, v) => {
        calls[name]++;
        if (v.start ? at === 'start' : v.code === 'new' && at === 'new') return { ok: false, status: 503, err: 'full' };
        return v.code === 'new' ? { ok: true, code: '123456' } : { ok: true, members: [1, 2], ticket: 't', room: 'r', slot: 0 };
      },
    });
    const from = Date.now();
    let said = null;
    seatsOf(account('a'), account('b'), 60000).then((x) => (said = x));
    for (let s = 0; !said && s < 1000; s++) {
      for (let i = 0; i < 20; i++) await new Promise((ok) => setImmediate(ok));
      t.mock.timers.tick(500);
    }
    assert.equal(said?.wrong?.err, 'full', at);
    assert.ok(Date.now() - from >= 60000, `${at}: a minute`);
    // (before them, in the same minute: one hello and four calls that have to be refused)
    assert.ok(Math.max(calls.a, calls.b) + 5 <= RATE, `${at}: ${JSON.stringify(calls)} calls of ${RATE} a minute`);
  }
});

test('check.mjs names the process that took no room', { timeout: 300000 }, async (t) => {
  const d = await wholeWorld(t);
  // The match server here runs in one process. What it would say with two of them is made up: until the third look
  // no room is there, and from then on each look finds one more, on the next of the processes that take any.
  let looks = 0;
  let takes = [];
  let silentFrom = Infinity;                        // (the number of the look from which on it says nothing more)
  const last = { v: 1, commit: NEXT, up_s: 9, full_at: 70, waiting: {}, codes: 0, seats: 0 };
  const says = http.createServer((req, res) => {
    const rooms = [0, 0];
    for (let i = 0; i < Math.min(looks - 2, 4); i++) rooms[takes[i % takes.length]]++;
    if (++looks >= silentFrom) return void req.socket.destroy();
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
  d.faults.full = 1;                                // (for a moment only: that is no fault of the server, and is waited out)
  const good = await d.play({ first });
  assert.ok(good.ok, `${good.text}\n${d.lines.join('\n')}`);
  assert.ok(d.faults.full <= 0);
  delete d.faults.full;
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
  // a server that is full before all matches are made: what is said is about those that were (each takes four calls for a ticket)
  for (const [made, only, says] of [
    [3, 'only 3 of the 4 matches were made', 'PASS  every process of the match server took a room  (3 matches on 2)'],
    [1, 'only 1 of the 4 matches was made', 'SKIP  every process of the match server took a room  (1 match is too few for 2 processes)'],
  ]) {
    takes = [0, 1];
    d.faults.tickets = 4 * made;
    const full = await d.play({ first, patience: 0, inside: '' });
    delete d.faults.tickets;
    assert.deepEqual(full.failed, ['a ticket for each of two players'], full.text);
    const after = full.text.slice(full.text.indexOf('FAIL')).split('\n').map((l) => l.replace(/: \d rooms?, .*/, ': ...'));
    assert.deepEqual(after.slice(0, 5), ['FAIL  a ticket for each of two players  (HTTP 503 full)', `      ${only}:`, '      process 0: ...', '      process 1: ...', says], full.text);
  }
  // what it says of its processes breaks off: how the matches went is said all the same, and that it broke off for itself
  for (const from of [3, 5]) {                      // (while the tickets are asked for; while the matches are played)
    takes = [0, 1];
    silentFrom = from;
    const cut = await d.play({ first, matches: 2 });
    silentFrom = Infinity;
    assert.deepEqual(cut.failed.filter((f) => f !== 'inputs sent, snapshots received'), ['what the match server says of its processes during the matches'], cut.text);
    assert.match(cut.text, /\nPASS {2}both sockets joined\n[^]*\nPASS {2}one leaves, the other wins[^]*\nFAIL {2}what the match server says of its processes during the matches {2}\(HTTP 502\)\n/);
    assert.doesNotMatch(cut.text, /took (?:a|no) room/, 'nobody is blamed for what was not seen');
  }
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
