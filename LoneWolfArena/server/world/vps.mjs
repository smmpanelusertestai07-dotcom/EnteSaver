#!/usr/bin/env node
// THE TOOL for a test world's machine (README.txt in this folder): it speaks to the provider's own
// API (developers.hostinger.com) and to nothing else, so no SSH, no password and no open port 22.
//
//   node world/vps.mjs machines | templates             what is there
//   node world/vps.mjs plan <commit>                    what up would send, and nothing sent
//   node world/vps.mjs up <commit> --go                 the whole way: a new machine set up, the
//                                                       firewall, the world, its check from inside
//                                                       and from outside
//   node world/vps.mjs update <commit> --go             the same world on another commit
//   node world/vps.mjs status | logs [service] | health | metrics [daily|weekly|monthly|6months]
//   node world/vps.mjs firewall [--go]                  whether it is as it should be (--go: made so)
//   node world/vps.mjs down --go                        the world away, its database with it
//
//   --go             without it nothing that changes anything is sent: it is only printed. (What
//                    reads is always sent.)
//   --machine <id>   which machine, when there is more than one (machines --show has the ids)
//   --show           the machine's id, name and address too (never the gate, never the token)
//   --file <path>    where the world's address is kept (world.json in the folder .lonewolf of the
//                    home folder; the same address alone, one line, beside it in world.url). Lost?
//                    status, health and update read it back from the machine
//   --inline         the variables written into the compose text itself, should the provider not
//                    fill them in from its field for them
//   --mirror         the images from Google's copy of Docker Hub instead (the same ones: a digest names
//                    their bytes), should Docker Hub have no more for the machine's address today
//   --procs N        a machine with more cores: N processes hold the match server's rooms (three quarters
//                    of the cores are right). It stays so with every update, until another N is said
//   --fill           six scripted players in the world, company for two phones in a 4 V 4 (README.txt, COMPANY
//                    FOR TWO PHONES); --gun pick|deal: who says the gun of a quick 1 V 1, a player or the server.
//                    Both are for as long as they are asked for: the next up or update without the word is without
//   --unpushed       a commit that no branch of origin has, as far as git here knows, all the same (git
//                    fetch first: the machine can only fetch what is there, and a world that runs
//                    stays down until it can)
//   --template <name>, --city <name>, --repo <https address>, --host <name>   instead of what it finds
//
// The token: HOSTINGER_API_TOKEN, or a dummy where a proxy puts the real one in. It is never printed.
// It can do everything in the owner's account, also spend money, so this file holds the list of the
// calls it may make (ALLOWED), and anything else is refused here, before it leaves: no order, no
// payment, no renewal, no upgrade, no machine made again or restored, no backup or snapshot deleted,
// no password, no recovery mode, no domain, no DNS.
import { spawnSync } from 'node:child_process';
import { createHash, randomInt } from 'node:crypto';
import { chmodSync, mkdirSync, readFileSync, renameSync, writeFileSync } from 'node:fs';
import { homedir } from 'node:os';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { extrasOf, lackingExtras, saidExtras, withFill, wrongExtras } from './extras.mjs';
import { merged, numbersOf, saidOf, wrongN } from './procs.mjs';

const API = 'https://developers.hostinger.com';
const HERE = dirname(fileURLToPath(import.meta.url));
export const PROJECT = 'wolf-world';                // the one project of the machine this tool touches
export const FIREWALL = 'wolf-world';               // and the one firewall
export const TEXT_LIMIT = 8192;                     // characters, of the compose text and of the variables
const RULES = [{ protocol: 'TCP', port: '80', source: 'any', source_detail: 'any' }, { protocol: 'TCP', port: '443', source: 'any', source_detail: 'any' }];
const LASTING = ['world', 'match', 'front'];        // run all the time; the others end by themselves
const PARTS = ['code', 'npm', ...LASTING, 'check'];
const SHOWN = [...PARTS, 'fill'];                   // (the scripted players: only with --fill, and no part of what makes a world good)
// what stands in the way when one of these ends in an error again and again
const STUCK = {
  code: 'does not get through: is the commit pushed, and does the machine reach the repository?', npm: 'does not get through: does the machine reach the package registry?',
  ...Object.fromEntries(LASTING.map((p) => [p, 'ends again after each start: its own last lines are above.'])),
};
const STUCK_MS = 90000;
const BROKEN = ['error', 'suspending', 'suspended', 'destroying', 'destroyed', 'stopping', 'recovery', 'stopping_recovery'];
const ANOTHER_WAY = 'again with --inline should a variable be missing there, with --mirror should Docker Hub have refused an image';
const MINUTE = 60000;
const POLL_MS = 5000;
const TRIES = 5;

const VM = '/api/vps/v1/virtual-machines';
const ID = '[1-9]\\d{0,11}';
/** Every call this tool may make: method and path, whole. */
export const ALLOWED = [
  ['GET', VM],
  ['GET', `${VM}/${ID}`],
  ['GET', `${VM}/${ID}/actions/${ID}`],
  ['GET', `${VM}/${ID}/ongoing-action`],
  ['GET', `${VM}/${ID}/docker`],
  ['GET', `${VM}/${ID}/docker/${PROJECT}`],         // (to read back an address that is lost here)
  ['GET', `${VM}/${ID}/docker/${PROJECT}/containers`],
  ['GET', `${VM}/${ID}/docker/${PROJECT}/logs`],
  ['GET', `/api/vps/v2/virtual-machines/${ID}/metrics\\?period=(?:daily|weekly|monthly|6months)`],
  ['GET', '/api/vps/v1/templates'],
  ['GET', '/api/vps/v1/data-centers'],
  ['GET', `/api/vps/v1/firewall\\?page=${ID}`],
  ['POST', `${VM}/${ID}/setup`],                    // (a machine that is bought and still "initial")
  ['POST', `${VM}/${ID}/docker`],
  ['DELETE', `${VM}/${ID}/docker/${PROJECT}/down`],
  ['POST', '/api/vps/v1/firewall'],
  ['PUT', `/api/vps/v1/firewall/${ID}/rules`],
  ['POST', `/api/vps/v1/firewall/${ID}/activate/${ID}`],
  ['POST', `/api/vps/v1/firewall/${ID}/sync`],
].map(([method, path]) => ({ method, path: new RegExp(`^${path}$`) }));

/** What the tool says and ends with, without a stack. */
export class Stop extends Error {}

export const allowed = (method, path) => ALLOWED.some((a) => a.method === method && a.path.test(path));

// ------------------------------------------------------------ small things

/** A gate: 32 random characters of a-z 0-9 (165 bits). */
export const newGate = () => Array.from({ length: 32 }, () => 'abcdefghijklmnopqrstuvwxyz0123456789'[randomInt(36)]).join('');

/** The public https address of a repository from what git calls origin (whatever form, never with a name or key in it). */
export function repoOf(origin) {
  const m = /[/:]([A-Za-z0-9_-][A-Za-z0-9_.-]*)\/([A-Za-z0-9_-][A-Za-z0-9_.-]*?)(?:\.git)?\/?\s*$/.exec(String(origin ?? ''));
  if (!m) throw new Stop('the public address of the repository is not clear: --repo https://<host>/<owner>/<name>');
  return `https://github.com/${m[1]}/${m[2]}.git`;
}

/** A compose text with its variables filled in (--inline). */
export const filled = (text, vars) => text.replace(/(?<!\$)\$\{([A-Z_]+)(?::([?-])([^}]*))?\}/g, (_, name, op, other) => {
  if (vars[name]) return vars[name];
  if (op === '-') return other;
  throw new Stop(`the compose text asks for ${name}`);
});

const mirrored = (text) => text.replace(/^( {4}image: )(?=[a-z]+@sha256:)/gm, '$1mirror.gcr.io/library/');

const envText = (vars) => Object.entries(vars).map(([k, v]) => `${k}=${v}`).join('\n');
const sameRules = (rules) => rules.length === RULES.length && RULES.every((w) => rules.some((r) => r.action !== 'drop'
  && r.protocol.toUpperCase() === w.protocol && String(r.port) === w.port && r.source === 'any'));
const partOf = (container) => SHOWN.find((p) => new RegExp(`(?:^|[-_])${p}(?:[-_]\\d+)?$`).test(container.name ?? '')) ?? null;
const endedWith = (c) => (c.state === 'exited' ? Number(/\((\d+)\)/.exec(c.status ?? '')?.[1] ?? NaN) : null);
const good = (c) => (LASTING.includes(partOf(c)) ? c.state === 'running' && c.health === 'healthy' : endedWith(c) === 0);

/** The check's last word in the logs ({good, at}), null while it has not said it. */
function wordOf(logs) {
  const e = (logs ?? []).filter((s) => partOf({ name: s.service }) === 'check').flatMap((s) => s.entries ?? []).filter((x) => /^(?:THE WORLD IS|NOT) GOOD\b/.test(x.line)).at(-1);
  return e ? { good: e.line.startsWith('THE'), at: e.timestamp } : null;
}

/** The parts that are not as they should be. (What ended and is not listed: the check's word stands for all three.) */
const badOf = (list, word) => PARTS.filter((p) => {
  const c = list.filter((x) => partOf(x) === p);
  return c.length === 0 && !LASTING.includes(p) ? p === 'check' && !word?.good : !c.some(good);
});

/**
 * What the world's log says last of its database: since when it is there, its accounts and matches, and
 * whether that is from its start or a later line (now: it writes one when they changed).
 */
export function countsOf(logs) {
  const lines = (logs ?? []).filter((s) => s.service === 'world' || /world(?:[-_]\d+)?$/.test(s.service ?? '')).flatMap((s) => s.entries ?? []).map((e) => e.line);
  const m = lines.map((l) => /(ready: money off,|now:) database of (.+?) UTC.*?(\d+) accounts?, (\d+) match/.exec(l)).filter(Boolean).at(-1);
  return m ? { born: m[2], accounts: Number(m[3]), matches: Number(m[4]), now: m[1] === 'now:' } : null;
}

/** The same without that word: when the database was made, its accounts and matches. */
export function readyOf(logs) {
  const c = countsOf(logs);
  return c && { born: c.born, accounts: c.accounts, matches: c.matches };
}

/** The world's address in what the provider keeps of its project: the variables, or the text they are written into. */
export function addressIn(project) {
  const text = `${project?.environment ?? ''}\n${project?.content ?? ''}`;
  const of = (name, form) => new RegExp(`(?:^|[\\s{,])${name}(?:=|: *"?)(${form})(?=["\\s,}]|$)`, 'm').exec(text)?.[1];
  const [host, gate, commit] = [of('HOST', '[a-z0-9.-]+'), of('GATE', '[a-z0-9]{24,40}'), of('COMMIT', '[0-9a-f]{40}')];
  const procs = Number(of('MATCH_PROCS', '\\d{1,2}'));   // (only a text with several processes has it: --procs)
  return host && gate ? { host, gate, url: `https://${host}/${gate}`, commit, ...(procs ? { procs } : {}) } : null;
}

// ------------------------------------------------------------ the one way out

/**
 * The function every request goes through: send(method, path, body). What is not in ALLOWED is
 * refused before anything leaves; a pause the provider asks for (429) is kept.
 */
export function clientOf({ api = API, token, tell = () => {}, sleep, now = Date.now }) {
  if (api !== API && !/^http:\/\/127\.0\.0\.1:\d+$/.test(api)) throw new Stop('the token goes to the provider only');
  return async (method, path, body) => {
    if (!allowed(method, path)) throw new Stop(`refused here, nothing was sent: ${method} ${path} is not one of the calls this tool may make`);
    for (let n = 1; ; n++) {
      let res = null;
      let why = '';
      try {
        res = await fetch(api + path, {
          method, redirect: 'error', signal: AbortSignal.timeout(MINUTE), body: body === undefined ? undefined : JSON.stringify(body),
          headers: { authorization: `Bearer ${token}`, accept: 'application/json', ...(body === undefined ? {} : { 'content-type': 'application/json' }) },
        });
      } catch (e) {
        why = e.cause?.code ?? e.name;
      }
      const answer = res && await res.json().catch(() => null);
      if (res?.ok && answer !== null) return answer;
      if (res?.status === 401) throw new Stop('the provider does not take the token (HTTP 401): is it there, and not yet out of date?');
      // (429: it was not done, whatever it was. Anything else is asked again only when it just reads.)
      const lost = !res || res.ok;                  // (nothing came, or something that is no JSON)
      const again = res?.status === 429 || (method === 'GET' && (lost || res.status >= 500));
      if (!again || n >= TRIES) {
        const text = res ? [`HTTP ${res.status}`, res.ok && 'an answer that does not read', answer?.message, answer?.errors && JSON.stringify(answer.errors)].filter(Boolean).join(', ') : `no answer (${why})`;
        throw new Stop(`${method} ${path}: ${text}${lost && method !== 'GET' ? ' (it may have been done all the same: look with status before you try again)' : ''}`);
      }
      const after = res?.headers.get('retry-after');
      const wait = res?.status === 429 ? Number(after) || (Date.parse(after) - now()) / 1000 || 30 : 2 ** n;
      if (res?.status === 429) tell(`   the provider asks for a pause: ${Math.ceil(wait)} s`);
      await sleep(Math.min(Math.max(wait, 1), 300) * 1000);
    }
  };
}

// ------------------------------------------------------------ the tool

/**
 * One run: argv without node and the file's name. Everything outside is handed in (a test's own API,
 * clock and git); resolves to the exit code.
 */
export async function run(argv, {
  api = API, env = process.env, say = console.log, sleep = (ms) => new Promise((r) => setTimeout(r, ms)), now = Date.now, git = gitOf, outside = checkOutside,
} = {}) {
  const o = { words: [], go: false, show: false, inline: false, mirror: false, unpushed: false };
  const secrets = new Map();                        // what is never said -> what is said for it
  const veil = (text) => {
    let s = String(text);
    for (const [k, v] of secrets) s = s.replaceAll(k, v);
    return s.replace(/\b\d{1,3}(?:\.\d{1,3}){3}\b/g, (a) => (o.show || a === '127.0.0.1' ? a : '<address>'));
  };
  const tell = (line = '') => say(veil(line));
  const hide = (value, as, always = false) => {
    if (value && (always || !o.show)) secrets.set(String(value), as);
  };
  const token = (env.HOSTINGER_API_TOKEN ?? '').trim() || 'put-in-by-the-proxy';
  hide(token, '<token>', true);

  const send = clientOf({ api, token, tell, sleep, now });
  const get = (path) => send('GET', path);
  // a call that changes something: always said, sent only with --go (else null)
  const change = async (method, path, body, lines) => {
    if (!o.go && !allowed(method, path.replace('<firewall>', '1'))) throw new Stop('refused here: not one of the calls this tool may make');
    tell(`${o.go ? 'SEND' : 'WOULD SEND'}  ${method} ${path}`);
    for (const l of lines) tell(`            ${l}`);
    return o.go ? send(method, path, body) : null;
  };
  const until = async (what, limit, look) => {
    for (const end = now() + limit; ;) {
      const r = await look();
      if (r) return r;
      if (now() > end) throw new Stop(`${what}: not done after ${Math.round(limit / MINUTE)} minutes; nothing was undone: look with status and logs`);
      await sleep(POLL_MS);
    }
  };
  const ended = (vm, action, what, hint = '') => {
    let a = action;
    let first = true;
    let state = '';
    return until(what, 15 * MINUTE, async () => {
      if (!first) a = await get(`${VM}/${vm}/actions/${action.id}`);
      first = false;
      if (a.state !== state) tell(`   ${what}: ${state = a.state}`);
      if (a.state === 'error' || a.state === 'cancelled') throw new Stop(`${what}: the provider's action ended in "${a.state}"${hint}`);
      return a.state === 'success' && a;
    });
  };
  const free = (vm) => until('the machine is busy with another action', 15 * MINUTE, async () => (await get(`${VM}/${vm}/ongoing-action`)).actions_lock === 'unlocked');

  // ---- the machine
  const known = (m) => {
    hide(m.hostname, '<machine\'s name>');
    hide(`srv${m.id}.hstgr.cloud`, '<machine\'s name>');
    hide(m.id, '<machine>');
    for (const a of [...(m.ipv4 ?? []), ...(m.ipv6 ?? [])]) hide(a.address, '<address>');
    return m;
  };
  let world = {};                                   // what is kept: host, gate, url, machine, commit, good (the last one that was)
  const machines = async () => (await get(VM)).filter((m) => m.state !== 'destroyed' && m.state !== 'destroying').map(known);
  const theMachine = async () => {
    const list = await machines();
    if (list.length === 0) throw new Stop('there is no machine in this account yet (after a payment by UPI it can take some hours)');
    const id = Number(o.machine ?? (list.some((m) => m.id === world.machine) ? world.machine : NaN));
    const m = o.machine === undefined && list.length === 1 ? list[0] : list.find((x) => x.id === id);
    if (!m) throw new Stop(o.machine === undefined ? `there are ${list.length} machines: say which one with --machine <id> (machines --show has the ids)` : 'there is no machine with that id');
    return m;
  };
  const about = (m) => `${m.plan ?? 'a machine'}, ${m.cpus} processors, ${Math.round(m.memory / 1024)} GB, ${m.template?.name ?? 'no system yet'}, ${m.state}${m.actions_lock === 'locked' ? ', busy' : ''}`;
  const pages = async (path) => {
    const all = [];
    for (let p = 1; p <= 20; p++) {
      const r = await get(`${path}?page=${p}`);
      all.push(...r.data);
      if (r.data.length === 0 || all.length >= (r.meta?.total ?? 0)) break;
    }
    return all;
  };
  const oneOf = (list, wants, what, flag) => {
    for (const w of wants) {
      const hit = list.filter((x) => (w instanceof RegExp ? w.test(x) : x.toLowerCase() === w.toLowerCase()));
      if (hit.length === 1) return hit[0];
    }
    throw new Stop(`which ${what}? Say it with ${flag} "<name>": ${list.join('; ')}`);
  };

  // ---- the steps of up
  const setUp = async (m) => {
    const fresh = m.state === 'initial';
    if (fresh) {
      const templates = await get('/api/vps/v1/templates');
      const name = oneOf(templates.map((t) => t.name), o.template ? [o.template] : ['Ubuntu 24.04 with Docker', /^ubuntu 24\.04\b(?!.*(traefik|coolify|panel)).*\bdocker\b/i], 'system', '--template');
      const city = o.city ?? 'Mumbai';
      const centers = (await get('/api/vps/v1/data-centers')).filter((c) => (c.city ?? '').toLowerCase() === city.toLowerCase());
      const center = centers.find((c) => c.id === m.data_center_id) ?? centers[0];
      if (!center) throw new Stop(`the provider names no data centre in ${city}: say another with --city`);
      await change('POST', `${VM}/${m.id}/setup`, {
        template_id: templates.find((t) => t.name === name).id, data_center_id: center.id, enable_backups: false, install_monarx: false,
      }, [`system ${name}; ${center.city} (${center.name}); no backups, no scanner`, 'no password is sent: the provider makes a random one and shows it to nobody']);
    }
    if (!o.go || m.state === 'running') return { ...m, fresh };
    let state = m.state;
    const done = await until('the machine', 40 * MINUTE, async () => {
      const x = known(await get(`${VM}/${m.id}`));
      if (x.state !== state) tell(`   the machine: ${state = x.state}`);
      if (BROKEN.includes(x.state)) throw new Stop(`the machine is now "${x.state}": the provider's support chat has to look at it`);
      return x.state === 'running' && x.actions_lock === 'unlocked' && x;
    });
    return { ...done, fresh: true };
  };

  // the firewall lets in what a rule accepts and nothing else: 80 and 443. (22 stays shut: for an
  // emergency there is the browser console in the provider's panel.)
  const wall = async (m) => {
    const all = await pages('/api/vps/v1/firewall');
    let f = all.find((x) => x.name === FIREWALL);
    for (const x of all) hide(x.id, '<firewall>');
    const other = m.firewall_group_id && m.firewall_group_id !== f?.id;
    if (other) throw new Stop('another firewall is on this machine: take it off in the provider\'s panel first (VPS > Security > Firewall), then again');
    if (f && m.firewall_group_id === f.id && f.is_synced && sameRules(f.rules)) {
      tell('OK          the firewall: 80 and 443 are open, everything else is shut');
      return true;
    }
    if (!f) {
      f = await change('POST', '/api/vps/v1/firewall', { name: FIREWALL }, [`name ${FIREWALL}`]) ?? { id: '<firewall>', rules: [] };
      hide(f.id, '<firewall>');
    }
    if (!sameRules(f.rules ?? [])) {
      await change('PUT', `/api/vps/v1/firewall/${f.id}/rules`, { rules: RULES, sync: false }, ['accept TCP 80 and TCP 443 from anywhere, and nothing else']);
    }
    if (m.firewall_group_id !== f.id) {
      if (o.go) await free(m.id);
      const a = await change('POST', `/api/vps/v1/firewall/${f.id}/activate/${m.id}`, undefined, ['on this machine']);
      if (a) await ended(m.id, a, 'the firewall');
    }
    if (o.go) {
      let asked = -Infinity;
      await until('the firewall reaches the machine', 5 * MINUTE, async () => {
        const x = (await pages('/api/vps/v1/firewall')).find((y) => y.id === f.id);
        if (x?.is_synced && sameRules(x.rules)) return true;
        if (now() - asked > MINUTE) {
          asked = now();
          await change('POST', `/api/vps/v1/firewall/${f.id}/sync`, undefined, ['the rules to the machine']);
        }
        return false;
      });
      tell('OK          the firewall: 80 and 443 are open, everything else is shut');
    }
    return o.go;
  };

  const containersOf = async (m) => get(`${VM}/${m.id}/docker/${PROJECT}/containers`);
  const logsOf = (m) => get(`${VM}/${m.id}/docker/${PROJECT}/logs`);
  const printLog = (logs, service, most = 60) => {
    for (const s of logs.filter((x) => !service || partOf({ name: x.service }) === service)) {
      for (const e of s.entries.slice(-most)) tell(`   ${(partOf({ name: s.service }) ?? s.service).padEnd(6)} ${e.line}`);
    }
  };

  // the address, should this computer not have it (any more): the project on the machine still does
  const recall = async (m) => {
    if (world.gate || m.state !== 'running') return;
    const nothing = (e) => {
      if (!(e instanceof Stop) || /401/.test(e.message)) throw e;
      return null;                                  // (no Docker there yet)
    };
    if (!(await get(`${VM}/${m.id}/docker`).catch(nothing))?.some((p) => p.name === PROJECT)) return;
    const found = addressIn(await get(`${VM}/${m.id}/docker/${PROJECT}`).catch(nothing));
    if (!found) return;
    hide(found.gate, '<gate>', true);
    hide(found.host, '<machine\'s name>');
    world = { ...found, machine: m.id };
    saveWorld(o, world);
    tell('NOTE        the world\'s address was not kept here: read back from the machine, and kept again');
  };

  // the commit a word names, with its compose text: asked before anything is changed
  const commitOf = (word) => {
    const commit = git(['rev-parse', '--verify', '--quiet', `${word}^{commit}`]).trim();
    if (!/^[0-9a-f]{40}$/.test(commit)) throw new Stop(`git knows no commit "${word}"`);
    if (!git(['branch', '-r', '--contains', commit]).trim()) {
      const why = 'no branch of origin has this commit as far as git here knows, and the machine can only fetch what is pushed';
      if (o.go && !o.unpushed) throw new Stop(`${why}. Push it (or git fetch, if it is there already); --unpushed sends it all the same, and a world that runs then stays down until the commit is there`);
      tell(`NOTE        ${why}`);
    }
    const own = git(['show', `${commit}:LoneWolfArena/server/world/compose.yaml`]);
    if (!own) throw new Stop('that commit has no world/compose.yaml');
    if (lackingExtras(o, own)) throw new Stop(lackingExtras(o, own));
    return { commit, own };
  };

  // the compose text for this machine: that commit's own, or with several processes laid into it (--procs, or as it was)
  const laid = (m, { commit, own }) => {
    const procs = o.procs ?? world.procs;
    if (!procs) return { text: own };
    if (wrongN(procs, m.cpus)) throw new Usage(wrongN(procs, m.cpus));
    const over = git(['show', `${commit}:LoneWolfArena/server/world/many.yaml`]);
    if (!over) throw new Stop('that commit has no world/many.yaml: its match server can run in one process only. A newer commit is needed for --procs');
    const numbers = numbersOf({ procs, cores: m.cpus, compose: own });
    return { text: merged(own, numbers, over), procs, line: saidOf(numbers, m.cpus) };
  };

  // the world's address on this machine: its name (known from its number, long before it runs) and the gate
  const addressOn = (m) => {
    const host = o.host ?? (/^srv\d+\.hstgr\.cloud$/.test(m.hostname) ? m.hostname : `srv${m.id}.hstgr.cloud`);
    const gate = world.gate ?? newGate();
    hide(host, '<machine\'s name>');
    hide(gate, '<gate>', true);
    if (world.host && world.host !== host) tell('NOTE        the world gets another address than the one that is kept: the test app has to be built again');
    return { host, gate, url: `https://${host}/${gate}` };
  };

  const deploy = async (m, { commit, own }) => {
    const it = laid(m, { commit, own });
    const lit = o.fill ? withFill(it.text) : it.text;
    const text = o.mirror ? mirrored(lit) : lit;
    if (it.line) tell(it.line);
    const { host, gate, url } = addressOn(m);
    const vars = { HOST: host, GATE: gate, COMMIT: commit, REPO: o.repo ?? repoOf(git(['remote', 'get-url', 'origin'])), ...extrasOf({ gun: o.gun }) };
    const content = o.inline ? filled(text, vars) : text;
    const environment = o.inline ? null : envText(vars);
    for (const [name, t] of [['the compose text', content], ['the variables', environment ?? '']]) if (t.length > TEXT_LIMIT) throw new Stop(`${name}: ${t.length} characters, the provider takes ${TEXT_LIMIT}`);

    const kept = { host, gate, url, machine: m.id, commit, good: world.good, ...(it.procs ? { procs: it.procs } : {}) };
    const back = world.good && world.good !== commit ? `; update ${world.good.slice(0, 12)} --go brings back what ran before` : '';
    let before = null;
    let said = null;                                // the check's last word about the run before
    let old = [];
    if (o.go) {
      await free(m.id);
      // (the machine's Docker answers a little later than the machine itself. A run before this one may have been
      // cut off just then: so what counts is the system that is on it, not whether this run set it up)
      const has = m.fresh || /\bdocker\b/i.test(m.template?.name ?? '');
      let misses = 0;
      const there = await until('Docker on the machine', 10 * MINUTE, async () => {
        try {
          return await get(`${VM}/${m.id}/docker`);
        } catch (e) {
          if (!(e instanceof Stop) || /401/.test(e.message)) throw e;
          if (++misses === 1 && has) tell('   the machine runs, its Docker does not answer yet: waiting for it');
          if (misses > (has ? 72 : 1)) {
            throw new Stop(has
              ? `the machine's Docker does not answer (${e.message}), and its system has one: the same command again in some minutes, and if it stays so the provider's support chat`
              : `the machine does not say what runs in its Docker (${e.message}). Its system has to be "Ubuntu 24.04 with Docker"; another one is chosen in the provider's panel, and that empties the machine`);
          }
          return false;
        }
      });
      for (const p of there.filter((x) => x.name !== PROJECT)) tell(`NOTE        another project is on this machine: ${p.name}, ${p.state}. If it holds 80 or 443, the front cannot start`);
      if (there.some((x) => x.name === PROJECT)) {
        if (!world.gate) tell('NOTE        the address of the world that runs is not known here: it gets a new one, and the test app has to be built again');
        const logs = await logsOf(m);
        [before, said] = [readyOf(logs), wordOf(logs)];
        if (world.commit !== commit) old = (await containersOf(m)).map((c) => c.id);
      } else if (o.command === 'update') throw new Stop('there is no world on this machine yet: up <commit>');
      // the address is kept before anything is sent: a gate that is in use is never lost
      saveWorld(o, kept);
    }
    const a = await change('POST', `${VM}/${m.id}/docker`, { project_name: PROJECT, content, environment }, [
      `project ${PROJECT}, commit ${commit.slice(0, 12)}`,
      `compose.yaml of that commit, ${content.length} of ${TEXT_LIMIT} characters, sha256 ${createHash('sha256').update(content).digest('hex').slice(0, 16)}`,
      o.inline ? 'the variables are written into the text' : `the variables ${Object.keys(vars).join(', ')} (their values are not shown)`,
    ]);
    if (!a) return null;
    await ended(m.id, a, 'the deploy', ` (logs may say more; ${ANOTHER_WAY})`);

    // each part as it comes up
    let last = '';
    let empty = 0;
    const failing = new Map();                      // a part -> since when it ends in an error (and is started again)
    let up = null;                                  // since when the three are well
    const list = await until('the world\'s start', 15 * MINUTE, async () => {
      const c = (await containersOf(m)).filter((x) => !old.includes(x.id));
      if (c.length === 0 && ++empty > 24) throw new Stop(`the deploy left no new container: it failed on the machine (${ANOTHER_WAY})`);
      const line = PARTS.map((p) => [p, c.find((x) => partOf(x) === p)]).map(([p, x]) => `${p} ${!x ? '-' : x.state === 'exited' ? `ended ${endedWith(x)}` : LASTING.includes(p) && x.health ? x.health : x.state}`).join(', ');
      if (line !== last) tell(`   ${last = line}`);
      for (const p of Object.keys(STUCK)) {
        const x = c.find((y) => partOf(y) === p);
        if (!x || good(x)) failing.delete(p);
        else if ((x.state === 'restarting' || endedWith(x) > 0) && !failing.has(p)) failing.set(p, now());
        if (now() - failing.get(p) > STUCK_MS) {
          printLog(await logsOf(m), p, 20);         // (what Node says when it ends is a dozen lines, the reason first)
          throw new Stop(`${p} ${STUCK[p]} The machine goes on trying by itself (status shows it)${back}`);
        }
      }
      const check = c.find((x) => partOf(x) === 'check');
      if (up === null && LASTING.every((p) => c.some((x) => partOf(x) === p && good(x)))) up = now();
      if (up !== null && now() - up > STUCK_MS && check?.state !== 'exited') {
        up = Infinity;                              // (said once)
        tell('   the check still waits for the world to answer under its name (a certificate can take a while); the front says:');
        printLog(await logsOf(m), 'front', 5);
      }
      if (up === null || check) return check?.state === 'exited' && c;
      // (a provider may list only what runs: then the check's own last line says that it ended)
      const word = wordOf(await logsOf(m));
      return word !== null && (said === null || word.at !== said.at) && c;
    });
    const logs = await logsOf(m);
    tell('its check, on the machine itself:');
    printLog(logs, 'check');
    const after = readyOf(logs);
    if (before && after) {
      if (before.born === after.born && after.accounts >= before.accounts) tell(`OK          the database is the one from before (${after.accounts} accounts)`);
      else tell('ATTENTION   the database is a NEW one: the provider did not keep the volumes. The test accounts are gone; each phone makes a new one by itself');
    }
    const bad = badOf(list, wordOf(logs));
    if (bad.length) {
      tell(`NOT GOOD    ${bad.join(', ')}`);
      // (the check says what it saw; why, the three parts may say: a front without a certificate is healthy)
      for (const p of new Set([...bad.filter((x) => x !== 'check'), ...(bad.includes('check') ? LASTING : [])])) printLog(logs, p, 15);
    }
    if (bad.length === 0) saveWorld(o, { ...kept, good: commit });
    tell('its check, from here:');
    const from = await outside(filesOf(o).url, { env, say: tell, procs: it.procs });
    if (bad.length) throw new Stop(`the world is not good yet: see above${back}`);
    if (!from) throw new Stop('the world is good on the machine itself, but not from here: see above. The provider\'s firewall is between (the command firewall looks at it), and this network, which may not let that name through: a phone on mobile data tells the two apart');
    tell(`THE WORLD IS UP. Its address is in ${o.file ?? 'world.json and world.url in the folder .lonewolf of your home folder'}`);
    for (const l of saidExtras(o)) tell(l);
    // (the world is up whatever the answer to this is)
    if (!o.fill && (await containersOf(m).catch(() => [])).some((x) => partOf(x) === 'fill' && x.state !== 'exited')) {
      tell('NOTE        the scripted players of an earlier run are still there: the provider did not take them away with this update. They search a 4 V 4 as before until down --go (the test accounts go with it) and up again');
    }
    return true;
  };

  // ---- the commands
  const commands = {
    machines: async () => {
      const list = await machines();
      if (list.length === 0) tell('no machine in this account yet');
      for (const m of list) tell(`${o.show ? `${m.id}  ${m.hostname}  ${(m.ipv4 ?? []).map((a) => a.address).join(' ')}  ` : ''}${about(m)}`);
    },
    templates: async () => {
      for (const t of await get('/api/vps/v1/templates')) tell(t.name);
      tell(`data centres: ${(await get('/api/vps/v1/data-centers')).map((c) => `${c.city} (${c.name})`).join('; ')}`);
    },
    plan: async () => {
      o.go = false;
      await commands.up();
    },
    up: async () => {
      if (!o.words[0]) throw new Usage('which commit?');
      const commit = commitOf(o.words[0]);
      let m = await theMachine();
      tell(about(m));
      if (BROKEN.includes(m.state) || m.state === 'stopped') throw new Stop(`the machine is "${m.state}": the provider's panel says why`);
      laid(m, commit);                              // (a number that is wrong is said before anything is sent)
      if (o.go && m.state === 'initial') {          // (no world was ever on it: nothing to read back, no way back)
        world = { ...addressOn(m), machine: m.id };
        saveWorld(o, world);
        tell('OK          the address is kept: the test app can be built with it while the machine sets itself up');
      }
      m = await setUp(m);
      await wall(m);
      await recall(m);
      await deploy(m, commit);
      if (!o.go) tell('nothing was sent that changes anything (--go sends it)');
    },
    update: async () => commands.up(),
    status: async () => {
      const m = await theMachine();
      tell(about(m));
      const p = (await get(`${VM}/${m.id}/docker`)).find((x) => x.name === PROJECT);
      if (!p) throw new Stop('there is no world on this machine');
      await recall(m);
      const c = await containersOf(m);
      for (const x of c) tell(`   ${(partOf(x) ?? x.name).padEnd(6)} ${x.state.padEnd(10)} ${(x.health || '-').padEnd(10)} ${x.status}`);
      const logs = await logsOf(m);
      const r = countsOf(logs);
      if (r) tell(`   the database: from ${r.born} UTC; ${r.now ? 'now' : 'at the last start'} ${r.accounts} accounts, ${r.matches} matches`);
      return badOf(c, wordOf(logs)).length === 0;
    },
    logs: async () => {
      if (o.words[0] && !SHOWN.includes(o.words[0])) throw new Usage(`logs of what? ${SHOWN.join(', ')}`);
      printLog(await logsOf(await theMachine()), o.words[0], 300);
    },
    health: async () => {
      const m = await theMachine();
      await recall(m);
      const c = await containersOf(m);
      const bad = LASTING.filter((p) => !c.some((x) => partOf(x) === p && good(x)));
      tell(bad.length ? `NOT GOOD    ${bad.join(', ')}` : `OK          ${LASTING.join(', ')}`);
      if (!world.url) throw new Stop('the world\'s address is not kept here: only the machine\'s side was looked at');
      const from = await outside(filesOf(o).url, { env, say: tell, look: true, procs: world.procs });
      tell(from ? 'OK          it answers from outside' : 'NOT GOOD    it does not answer from outside');
      return bad.length === 0 && from;
    },
    metrics: async () => {
      const period = o.words[0] ?? 'daily';
      if (!['daily', 'weekly', 'monthly', '6months'].includes(period)) throw new Usage('metrics of daily, weekly, monthly or 6months');
      const m = await theMachine();
      const { points } = await get(`/api/vps/v2/virtual-machines/${m.id}/metrics?period=${period}`);
      // (any value of a point may be missing)
      const of = (f) => points.map(f).filter((v) => typeof v === 'number');
      const top = (f) => Math.max(0, ...of(f));
      const mean = (f) => of(f).reduce((x, v) => x + v, 0) / (of(f).length || 1);
      const gb = (v) => `${(v / 2 ** 30).toFixed(1)} GB`;
      const held = top((p) => p.cpu_usage_throttled?.max);
      const limits = of((p) => p.cpu_limit);
      tell(`${period}, ${points.length} points`);
      tell(`   processor: ${mean((p) => p.cpu_usage?.avg).toFixed(1)} % on average, ${top((p) => p.cpu_usage?.max).toFixed(1)} % at most`);
      if (held > 0 || limits.length) tell(`   ATTENTION: the provider held the processor back (${held.toFixed(1)} % at most${limits.length ? `; limited to ${Math.min(...limits)} %` : ''})`);
      tell(`   memory: ${gb(mean((p) => p.memory?.used_avg))} on average, ${gb(top((p) => p.memory?.used_max))} at most, of ${gb(top((p) => p.memory?.total))}`);
      tell(`   disk: ${gb(top((p) => p.disk?.used_max))} at most`);
      for (const x of await containersOf(m)) if (x.stats) tell(`   ${(partOf(x) ?? x.name).padEnd(6)} now ${x.stats.cpu_percentage} % processor, ${Math.round(x.stats.memory_used / 2 ** 20)} MB`);
    },
    firewall: async () => wall(await theMachine()),
    down: async () => {
      const m = await theMachine();
      await recall(m);
      const a = await change('DELETE', `${VM}/${m.id}/docker/${PROJECT}/down`, undefined, ['the world and all it keeps: accounts, matches, keys, the certificate', '(the machine stays, and so does its cost; the address that is kept here stays too, so the next up has the same one)']);
      if (!a) return;
      await ended(m.id, a, 'the removal');
      if (world.gate) saveWorld(o, { ...world, commit: undefined, good: undefined, procs: undefined });
    },
  };

  try {
    const takes = { '--machine': 'machine', '--file': 'file', '--template': 'template', '--city': 'city', '--repo': 'repo', '--host': 'host', '--procs': 'procs', '--gun': 'gun' };
    for (let i = 0; i < argv.length; i++) {
      const a = argv[i];
      if (['--go', '--show', '--inline', '--mirror', '--unpushed', '--fill'].includes(a)) o[a.slice(2)] = true;
      else if (takes[a]) {
        if (argv[i + 1] === undefined) throw new Usage(`${a} needs a value`);
        o[takes[a]] = argv[++i];
      } else if (a.startsWith('--')) throw new Usage(`what is ${a}?`);
      else if (o.command === undefined) o.command = a;
      else o.words.push(a);
    }
    if (!Object.hasOwn(commands, o.command ?? '')) throw new Usage(o.command ? `what is ${o.command}?` : 'what shall it do?');
    if (o.machine !== undefined && !new RegExp(`^${ID}$`).test(o.machine)) throw new Usage('--machine needs the id of a machine');
    if (o.repo !== undefined && !/^https:\/\/[a-z0-9.-]+\/[A-Za-z0-9_./-]+$/.test(o.repo)) throw new Usage('--repo needs an https address without a name or a key in it');
    if (o.host !== undefined && !/^[a-z0-9-]+(\.[a-z0-9-]+)+$/.test(o.host)) throw new Usage('--host needs a name');
    if (o.procs !== undefined && wrongN(o.procs = Number(o.procs || NaN), 32)) throw new Usage(wrongN(o.procs, 32));
    if (wrongExtras(o)) throw new Usage(wrongExtras(o));
    world = readWorld(o);
    // (the tools for other providers keep their world's address in the same place, and say whose it is)
    if (world.provider) throw new Stop(`the kept file is about a world at another provider (${world.provider}): it is left as it is. Give this one a file of its own with --file, or move that one away when its world is gone`);
    hide(world.gate, '<gate>', true);
    hide(world.host, '<machine\'s name>');
    return (await commands[o.command]()) === false ? 1 : 0;
  } catch (e) {
    if (e instanceof Usage) {
      say(`${e.message}\nusage: node world/vps.mjs ${Object.keys(commands).join(' | ')} (the head of this file says what each does)`);
      return 2;
    }
    // (what nobody expected is one plain line too, with its place in this file: a stack would go past the veil)
    tell(`STOPPED     ${e instanceof Stop ? '' : `not expected (${/\w+\.mjs:\d+/.exec(e?.stack ?? '')?.[0] ?? 'no place'}): `}${e?.message ?? e}`);
    return 1;
  }
}

class Usage extends Error {}

// ------------------------------------------------------------ what is kept, and what is outside

function filesOf(o) {
  const json = o.file ?? join(homedir(), '.lonewolf', 'world.json');
  return { json, url: json.replace(/(\.json)?$/, '.url') };
}

function readWorld(o) {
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

function saveWorld(o, world) {
  const f = filesOf(o);
  mkdirSync(dirname(f.json), { recursive: true, mode: 0o700 });
  for (const [path, text] of [[f.json, `${JSON.stringify(world, null, 1)}\n`], [f.url, `${world.url}\n`]]) {
    writeFileSync(`${path}.part`, text, { mode: 0o600 });
    chmodSync(`${path}.part`, 0o600);
    renameSync(`${path}.part`, path);
  }
}

function gitOf(args) {
  const r = spawnSync('git', ['-C', HERE, ...args], { encoding: 'utf8', maxBuffer: 1 << 24 });
  return r.status === 0 ? r.stdout : '';
}

// the check, as a program of its own (check.mjs looks at the proxy itself); look: without an account or a match
function checkOutside(file, { env, say, look = false, procs }) {
  const r = spawnSync(process.execPath, [join(HERE, 'check.mjs'), file, ...(look ? ['--look'] : ['--wait', '120']), ...(procs ? ['--procs', String(procs)] : [])], {
    encoding: 'utf8', env: { ...env, HOSTINGER_API_TOKEN: '' }, timeout: 5 * MINUTE,
  });
  for (const l of `${r.stdout ?? ''}${r.stderr ?? ''}`.split('\n').filter(Boolean)) say(`   ${l}`);
  return r.status === 0;
}

if (process.argv[1] && fileURLToPath(import.meta.url) === process.argv[1]) {
  // Node's fetch looks at HTTPS_PROXY only when it is told to at its start
  if ((process.env.HTTPS_PROXY ?? process.env.https_proxy) && process.env.NODE_USE_ENV_PROXY !== '1') {
    const r = spawnSync(process.execPath, ['--disable-warning=UNDICI-EHPA', ...process.argv.slice(1)], { stdio: 'inherit', env: { ...process.env, NODE_USE_ENV_PROXY: '1' } });
    process.exit(r.status ?? 1);
  }
  process.exit(await run(process.argv.slice(2)));
}
