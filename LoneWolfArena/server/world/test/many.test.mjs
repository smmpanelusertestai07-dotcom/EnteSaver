// The match server on all cores of a machine: the kit's one setting (--procs N) from the tool's command to
// the files on the machine, the way through the front to what the match server says of its processes
// (GET /state), and what the check makes of it. Without --procs everything is as it was, byte for byte.
import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { mkdtempSync, readFileSync, rmSync } from 'node:fs';
import http from 'node:http';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { gunzipSync } from 'node:zlib';
import * as azureTool from '../azure.mjs';
import { wrongWays } from '../check.mjs';
import { setupText, startUp } from '../cloudinit.mjs';
import * as linodeTool from '../linode.mjs';
import { merged, numbersOf, rightFor, wrongN } from '../procs.mjs';
import * as vpsTool from '../vps.mjs';
import { APP, SUB, TENANT, WORD, azure } from './azure-provider.mjs';
import { filesOf } from './folder.mjs';
import { standIn } from './front.mjs';
import { linode } from './linode-provider.mjs';
import { provider } from './provider.mjs';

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
