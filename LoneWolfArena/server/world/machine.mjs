// WHAT THE TOOLS FOR A MACHINE SHARE: azure.mjs and linode.mjs (README.txt in this folder). vps.mjs, the
// first of them, has its own copy of some of this and is left as it is; what it exports is used here.
//
//   clientOf()   the one way out: a list of calls with the exact shape of what each may carry, and
//                everything else refused before it leaves
//   desk()       one run of a tool: its words, what is never said, what is only said without --go
//   the kept file (world.json, world.url), git, the check from outside, a key nobody has
import { spawn, spawnSync } from 'node:child_process';
import { generateKeyPairSync } from 'node:crypto';
import { chmodSync, mkdirSync, readFileSync, renameSync, writeFileSync } from 'node:fs';
import { homedir } from 'node:os';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { lackingExtras } from './extras.mjs';
import { envOf, saidOf, wrongN } from './procs.mjs';
import { Stop } from './vps.mjs';

export { Stop };
/** Called in a way the tool does not know: it says how, and ends with 2. */
export class Usage extends Error {}

const HERE = dirname(fileURLToPath(import.meta.url));
export const MINUTE = 60000;
const TRIES = 5;
/** What is said beside a change whose answer never came. */
export const LOST = 'it may have been done all the same: look with status before you try again';

// ------------------------------------------------------------ what may leave

/**
 * Whether a value has exactly this shape: '' when it has, else the place where it has not. A shape is a
 * value (the same one), a pattern, a function, a list or an object of shapes; no key may be missing and
 * none may be there that the shape does not name.
 */
export function misfit(value, shape, at = 'body') {
  if (shape instanceof RegExp) return typeof value === 'string' && shape.test(value) ? '' : at;
  if (typeof shape === 'function') return shape(value) ? '' : at;
  if (shape === null || typeof shape !== 'object') return value === shape ? '' : at;
  if (value === null || typeof value !== 'object' || Array.isArray(value) !== Array.isArray(shape)) return at;
  for (const k of new Set([...Object.keys(shape), ...Object.keys(value)])) {
    if (!Object.hasOwn(shape, k)) return `${at}.${k}`;
    const no = misfit(value[k], shape[k], `${at}.${k}`);
    if (no) return no;
  }
  return '';
}

/**
 * The function every request goes through: send(method, path, body) gives { status, headers, body }.
 * calls: [method, pattern of the whole path, shape of the body (none: no body)]. What is not one of them
 * is refused here, and so is a body with a secret in it (leaks says which). A pause the provider asks for
 * (429) is kept; only what reads is asked again when the network or the provider fails.
 */
export function clientOf({ api, calls, headers, tell = () => {}, leaks = () => '', sleep, now = Date.now, wrong = () => null }) {
  return async (method, path, body) => {
    const fit = calls.filter((c) => c[0] === method && c[1].test(path)).map((c) => (c[2] === undefined ? (body === undefined ? '' : 'body') : misfit(body, c[2])));
    if (!fit.length) throw new Stop(`refused here, nothing was sent: ${method} ${path} is not one of the calls this tool may make`);
    const no = fit.includes('') ? '' : fit[0];
    if (no) throw new Stop(`refused here, nothing was sent: ${method} ${path} with something at ${no} that this tool may not send`);
    const text = body === undefined ? undefined : JSON.stringify(body);
    if (text && leaks(text)) throw new Stop(`refused here, nothing was sent: ${method} ${path} with ${leaks(text)} in it`);
    for (let n = 1, asked = 0; ; n++) {
      let res = null;
      let why = '';
      try {
        res = await fetch(api + path, {
          method, redirect: 'error', signal: AbortSignal.timeout(MINUTE), body: text,
          headers: { ...(await headers(asked)), accept: 'application/json', ...(body === undefined ? {} : { 'content-type': 'application/json' }) },
        });
      } catch (e) {
        if (e instanceof Stop) throw e;
        why = e.cause?.code ?? e.name;
      }
      const answer = res && await res.json().catch(() => null);
      if (res?.ok) return { status: res.status, headers: res.headers, body: answer };
      if (res?.status === 401 && asked === 0) {     // (a login that ran out during a long wait: once)
        asked = 1;
        continue;
      }
      const again = res?.status === 429 || (method === 'GET' && (!res || res.status >= 500));
      if (!again || n >= TRIES) {
        if (!res) throw Object.assign(new Stop(`${method} ${path}: no answer (${why})${method === 'GET' ? '' : ` (${LOST})`}`), { lost: method !== 'GET' });
        throw wrong(res.status, answer, method, path) ?? new Stop(`${method} ${path}: HTTP ${res.status}`);
      }
      const after = res?.headers.get('retry-after');
      const wait = res?.status === 429 ? Number(after) || (Date.parse(after) - now()) / 1000 || 30 : 2 ** n;
      if (res?.status === 429) tell(`   the provider asks for a pause: ${Math.ceil(wait)} s`);
      await sleep(Math.min(Math.max(wait, 1), 300) * 1000);
    }
  };
}

// ------------------------------------------------------------ one run of a tool

/** The words of a command line: flags alone (--go) and flags with a value; the first bare word is the command. */
export function wordsOf(argv, flags, takes) {
  const o = { words: [] };
  for (const f of flags) o[f] = false;
  for (let i = 0; i < argv.length; i++) {
    const a = argv[i];
    const name = a.replace(/^--/, '');
    if (a.startsWith('--') && flags.includes(name)) o[name] = true;
    else if (a.startsWith('--') && takes.includes(name)) {
      if (argv[i + 1] === undefined) throw new Usage(`${a} needs a value`);
      o[name] = argv[++i];
    } else if (a.startsWith('--')) throw new Usage(`what is ${a}?`);
    else if (o.command === undefined) o.command = a;
    else o.words.push(a);
  }
  return o;
}

/**
 * What a run says, and what it never says. Every address and id is veiled, and so is what hide() was told,
 * until --show; secret() is veiled always and may not be in anything that is sent either (leaks). names:
 * patterns of what a machine is called at this provider.
 */
export function desk({ say, sleep, now, names = [] }) {
  const d = { show: false, go: false, short: (path) => path };
  const hidden = new Map();
  const add = (value, how) => {
    if (value) hidden.set(String(value), how);
  };
  d.hide = (value, as, always = false) => add(value, { as, always });
  d.secret = (value, as) => add(value, { as, always: true, secret: true });
  d.leaks = (text) => [...hidden].find(([k, v]) => v.secret && text.includes(k))?.[1].as ?? '';
  d.veil = (text) => {
    let s = String(text);
    for (const [k, v] of [...hidden].sort((a, b) => b[0].length - a[0].length)) if (v.always || !d.show) s = s.replaceAll(k, v.as);
    if (d.show) return s;
    for (const n of names) s = s.replace(n, '<machine\'s name>');
    return s.replace(/\b[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}\b/gi, '<id>').replace(/\b\d{1,3}(?:\.\d{1,3}){3}\b/g, (a) => (a === '127.0.0.1' ? a : '<address>'));
  };
  d.tell = (line = '') => say(d.veil(line));
  /** A call that changes something: always said, sent only with --go (else null). */
  d.change = async (send, method, path, body, lines) => {
    d.tell(`${d.go ? 'SEND' : 'WOULD SEND'}  ${method} ${d.short(path)}`);
    for (const l of lines) d.tell(`            ${l}`);
    return d.go ? send(method, path, body) : null;
  };
  d.until = async (what, limit, look, every = 5000, then = '; nothing was undone: look with status') => {
    for (const end = now() + limit; ;) {
      const r = await look();
      if (r) return r;
      if (now() > end) throw new Stop(`${what}: not done after ${Math.round(limit / MINUTE)} minutes${then}`);
      await sleep(every);
    }
  };
  return d;
}

/** Runs a command and turns what stops it into words and an exit code. */
export async function answered(name, commands, d, say, work) {
  try {
    return (await work()) === false ? 1 : 0;
  } catch (e) {
    if (e instanceof Usage) {
      say(`${e.message}\nusage: node world/${name} ${Object.keys(commands).join(' | ')} (the head of this file says what each does)`);
      return 2;
    }
    if (!(e instanceof Stop)) throw e;
    d.tell(`STOPPED     ${e.message}`);
    return 1;
  }
}

// ------------------------------------------------------------ the commit, the kept file, the check

export function gitOf(args) {
  const r = spawnSync('git', ['-C', HERE, ...args], { encoding: 'utf8', maxBuffer: 1 << 24 });
  return r.status === 0 ? r.stdout : '';
}

/**
 * A commit by any name git knows, with the kit's compose text as that commit has it. One that is not pushed
 * is refused with --go before anything is sent (unpushed: all the same; null: that is not offered): a world
 * that runs would go down for it, and stay down until the commit is there. extras: the words of this run
 * (extras.mjs) that the commit's compose text has to know.
 */
export function commitOf(git, word, tell, { go = false, unpushed = false, extras = {} } = {}) {
  if (!word) throw new Usage('which commit?');
  const commit = git(['rev-parse', '--verify', '--quiet', `${word}^{commit}`]).trim();
  if (!/^[0-9a-f]{40}$/.test(commit)) throw new Stop(`git knows no commit "${word}"`);
  if (!git(['branch', '-r', '--contains', commit]).trim()) {
    const why = 'no branch of origin has this commit as far as git here knows, and the machine can only fetch what is pushed';
    if (go && !unpushed) throw new Stop(`${why}. Push it (or git fetch, if it is there already)${unpushed === null ? '' : '; --unpushed sends it all the same, and a world that runs then stays down until the commit is there'}`);
    tell(`NOTE        ${why}`);
  }
  const compose = git(['show', `${commit}:LoneWolfArena/server/world/compose.yaml`]);
  if (!compose) throw new Stop('that commit has no world/compose.yaml');
  const lacks = lackingExtras(extras, compose);
  if (lacks) throw new Stop(lacks);
  return { commit, compose };
}

/**
 * The same commit for a machine whose match server runs in several processes (--procs N; procs.mjs): with
 * the overlay as that commit has it, the variables that go with it, and a line that says so. Without an N it
 * is left as it is.
 */
export function manyOf(git, what, { procs, cores }) {
  if (!procs) return what;
  const no = wrongN(procs, cores);
  if (no) throw new Usage(no);
  const over = git(['show', `${what.commit}:LoneWolfArena/server/world/many.yaml`]);
  if (!over) throw new Stop('that commit has no world/many.yaml: its match server can run in one process only. A newer commit, or a machine without --procs');
  const vars = envOf({ ...what, procs, cores });
  return { ...what, procs, over, vars, line: saidOf(vars, cores) };
}

/** The value of --procs as a number; what is none is said at once. */
export function countOf(o) {
  if (o.procs === undefined) return;
  o.procs = Number(o.procs || NaN);
  if (wrongN(o.procs, 32)) throw new Usage(wrongN(o.procs, 32));
}

export function filesOf(o) {
  const json = o.file ?? join(homedir(), '.lonewolf', 'world.json');
  return { json, url: json.replace(/(\.json)?$/, '.url') };
}

/**
 * What is kept here about the world: { provider, host, gate, url, commit } (and good: the last commit that was
 * well; with --procs N also procs and base, the commit its lasting parts were started on), or {}.
 */
export function readWorld(o) {
  let text = '';
  try {
    text = readFileSync(filesOf(o).json, 'utf8');
  } catch (e) {
    if (e.code !== 'ENOENT') throw e;
    return {};
  }
  let w = null;
  try {
    w = JSON.parse(text);
  } catch {
    // (what the parser says would show a piece of the file)
  }
  if (!/^[a-z0-9]{24,40}$/.test(w?.gate ?? '')) throw new Stop('the file with the world\'s address does not read: it is left as it is');
  return w;
}

export function saveWorld(o, world) {
  const f = filesOf(o);
  mkdirSync(dirname(f.json), { recursive: true, mode: 0o700 });
  for (const [path, text] of [[f.json, `${JSON.stringify(world, null, 1)}\n`], [f.url, `${world.url}\n`]]) {
    writeFileSync(`${path}.part`, text, { mode: 0o600 });
    chmodSync(`${path}.part`, 0o600);
    renameSync(`${path}.part`, path);
  }
}

/** The check as a program of its own (check.mjs); look: without an account or a match; procs: how many processes the match server has to have. It gets none of the keys. */
export function checkOutside(file, { env, say, look = false, procs }) {
  const clean = Object.fromEntries(Object.entries(env).filter(([k]) => !/^(?:AZURE|LINODE|HOSTINGER)_/.test(k)));
  const r = spawnSync(process.execPath, [join(HERE, 'check.mjs'), file, ...(look ? ['--look'] : ['--wait', '120']), ...(procs ? ['--procs', String(procs)] : [])], { encoding: 'utf8', env: clean, timeout: 5 * MINUTE });
  for (const l of `${r.stdout ?? ''}${r.stderr ?? ''}`.split('\n').filter(Boolean)) say(`   ${l}`);
  return r.status === 0;
}

/** The public half of a key whose private half is gone when this returns: both providers want one for SSH, which stays shut. */
export function keyOfNobody() {
  const { n, e } = generateKeyPairSync('rsa', { modulusLength: 2048 }).publicKey.export({ format: 'jwk' });
  const part = (b) => {
    const long = Buffer.alloc(4);
    const whole = b[0] & 0x80 ? Buffer.concat([Buffer.from([0]), b]) : b;
    long.writeUInt32BE(whole.length);
    return Buffer.concat([long, whole]);
  };
  return `ssh-rsa ${Buffer.concat([part(Buffer.from('ssh-rsa')), part(Buffer.from(e, 'base64url')), part(Buffer.from(n, 'base64url'))]).toString('base64')}`;
}

/** What ends a program from outside: Ctrl+C, its window that is closed, a computer that is switched off. */
export const ENDS = { SIGINT: 'Ctrl+C', SIGHUP: 'this window was closed', SIGTERM: 'this program was told to end' };

/** For the last line of a tool: runs it when the file itself was called (Node's fetch looks at HTTPS_PROXY only when told so at its start). */
export async function started(url, run) {
  if (!process.argv[1] || fileURLToPath(url) !== process.argv[1]) return;
  if ((process.env.HTTPS_PROXY ?? process.env.https_proxy) && process.env.NODE_USE_ENV_PROXY !== '1') {
    const child = spawn(process.execPath, ['--disable-warning=UNDICI-EHPA', ...process.argv.slice(1)], { stdio: 'inherit', env: { ...process.env, NODE_USE_ENV_PROXY: '1' } });
    // (this one waits: the one that works may have something to put away first. What ends this one goes on to
    // it; on Windows the console tells both by itself, and a kill there would not let it finish)
    for (const s of Object.keys(ENDS)) process.on(s, () => process.platform !== 'win32' && child.kill(s));
    process.exit(await new Promise((r) => child.on('error', () => r(1)).on('exit', (code) => r(code ?? 1))));
  }
  process.exit(await run(process.argv.slice(2)));
}
