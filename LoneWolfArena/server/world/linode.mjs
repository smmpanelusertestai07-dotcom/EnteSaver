#!/usr/bin/env node
// THE TOOL for a test world's machine at AKAMAI (Linode), the second way when Azure does not work out
// (README.txt in this folder). It speaks to api.linode.com and to nothing else: no SSH, no password that
// anybody has.
//
//   node world/linode.mjs plan <commit>              what up would send, and nothing sent
//   node world/linode.mjs up <commit> --go           the whole way: the firewall, the machine (from here on
//                                                    it costs money), the world, its check from outside
//   node world/linode.mjs update <commit> --go       the same world on another commit
//   node world/linode.mjs status | health | metrics
//   node world/linode.mjs firewall [--go]            whether it is as it should be (--go: made so)
//   node world/linode.mjs down --go                  everything away that this tool made, the database with
//                                                    it: then nothing costs any more
//
//   node world/linode.mjs load <commit> --go         how many players ONE machine holds in time: a machine of
//                                                    its own with 8 cores, filled up with phones for about an
//                                                    hour (match/load/many.mjs), its table printed here, and
//                                                    then deleted, whatever comes in between. The world is not
//                                                    touched. Without --go: what it costs and what it does
//   node world/linode.mjs load --away --go           deletes what a load test left: only when the computer it
//                                                    was started on went away in the middle of it
//
//   --go             without it nothing that changes anything is sent: it is only printed
//   --cheap          g6-standard-2 (cores shared with others) in the place of g7-dedicated-4-2
//   --cores 4 | 8    with up: a machine with so many cores in the place of 2, and a match server that uses
//                    them (it costs twice and four times as much: plan says the price). With load: 4, when
//                    the account may not make a machine with 8 yet; it tries one process and two then
//   --procs N        how many processes hold the rooms. --cores sets it by itself (three quarters of the
//                    cores); by hand for another number, on a machine that is there only with --fresh
//   --fresh          with up or update: the machine's disk made new, with that commit on it for sure; the
//                    test accounts are gone then, and so is the certificate (Let's Encrypt gives five a week)
//   --fill           six scripted players in the world, company for two phones in a 4 V 4 (README.txt, COMPANY FOR
//                    TWO PHONES); --gun pick|deal: who says the gun of a quick 1 V 1, a player or the server. Both
//                    go into the text of a new disk only (a new machine, or --fresh), and a new disk without the
//                    word has it no more
//   --json <file>    with load: its numbers go into this file too
//   --mail <address> an e-mail address for the front, so that Caddy may ask a second authority by itself
//   --show --file --repo --unpushed    as in azure.mjs
//
// The token: LINODE_TOKEN, or a dummy where a proxy puts the real one in. It wants the rights Linodes and
// Firewalls (read and write) and Events (read), and no other. A token of Linode reaches the whole account,
// so what this tool may do is only in the list below (callsOf): one machine of two sizes in Mumbai (of a
// bigger one only in a run with --cores), one firewall, and nothing of what it did not make itself; for a load
// test the same once more, under a name of its own. Anything else is refused here, before it leaves.
//
// WHAT CAN NOT BE DONE HERE, because Linode has no way to run anything on a machine but SSH, which stays
// shut: no logs, and no look from inside. What there is instead:
//   update   the wanted commit is written into the machine's tags; the machine reads its own tags every
//            minute and takes the new commit itself (follow.sh in cloudinit.mjs). From here one sees it go
//            away and come back. If it does not: --fresh
//   sleep    left out: a Linode costs the same switched off. Only down stops the price
//   gate     this tool makes it, and only the kept file has it: Linode gives a start-up text back to nobody.
//            When the file is lost, up <commit> --fresh --go makes a new one
import { randomBytes } from 'node:crypto';
import { accessSync, constants, writeFileSync } from 'node:fs';
import { dirname, resolve } from 'node:path';
import { envFile, startUp } from './cloudinit.mjs';
import { extrasOf, saidExtras, wrongExtras } from './extras.mjs';
import { ENDS, LOST, MINUTE, Stop, Usage, answered, checkOutside, clientOf, commitOf, countOf, desk, filesOf, gitOf, keyOfNobody, manyOf, readWorld, saveWorld, started, wordsOf } from './machine.mjs';
import { loadOf, rightFor } from './procs.mjs';
import { newGate, repoOf } from './vps.mjs';

const API = 'https://api.linode.com/v4';
export const REGION = 'in-bom-2';                   // Mumbai 2
export const TYPES = ['g7-dedicated-4-2', 'g6-standard-2'];
/** The same machine with more cores (--cores). */
export const MORE_TYPES = { 4: 'g7-dedicated-8-4', 8: 'g7-dedicated-16-8' };
const IMAGE = 'linode/ubuntu24.04';
const TAG = 'world-linode';
const [MACHINE, WALL] = ['world-machine', 'world-firewall'];
const LOAD = 'world-load';                          // the machine of a load test, and its firewall
const HOUR = 60 * MINUTE;
const LOAD_HOURS = 3;                               // (a load test takes about one)
const DUMMY = 'put-in-by-the-proxy';
const ALL = '?page_size=100';

// ------------------------------------------------------------ the calls, and what they may carry

export const RULES = {
  inbound_policy: 'DROP', outbound_policy: 'ACCEPT', outbound: [],
  inbound: [{ label: 'web', action: 'ACCEPT', protocol: 'TCP', ports: '80,443', addresses: { ipv4: ['0.0.0.0/0'], ipv6: ['::/0'] } }],
};
const COMMIT_TAG = /^commit-[0-9a-f]{40}$/;
const TEXT = /^[A-Za-z0-9+/]{100,21848}={0,2}$/;     // (16 KB before base64)
const KEY = /^ssh-rsa [A-Za-z0-9+/]+={0,2}$/;
const diskOf = ({ key, text }) => ({ image: IMAGE, booted: true, authorized_keys: [key], metadata: { user_data: text } });
// (for a new disk on an old machine Linode's reference names a password too, whatever else is given)
const newDiskOf = ({ key, text, word }) => ({ ...diskOf({ key, text }), root_pass: word });
const WORD = /^[A-Za-z0-9_-]{43}$/;
// (two kinds of network cards, by the account's own setting: the new one is tried first)
const cardOf = { linode: (wall) => ({ interface_generation: 'linode', interfaces: [{ firewall_id: wall, default_route: { ipv4: true }, public: {} }] }), legacy_config: (wall) => ({ interface_generation: 'legacy_config', firewall_id: wall }) };
const machineOf = ({ label, kind, wall, type, tag, key, text }) => ({ label, region: REGION, type, tags: [TAG, tag], backups_enabled: false, ...diskOf({ key, text }), ...cardOf[kind](wall) });

/**
 * The calls this tool may make; id and wall: those of its own machine and firewall, once they are known.
 * more: { type }, one of MORE_TYPES, in a run that was asked for it with --cores, and then no other size;
 * { type, load: true } for a load test: the names are its own then, and a machine is made and deleted only.
 */
export function callsOf({ id = null, wall = null, more = null } = {}) {
  const types = more ? [more.type] : TYPES;
  const [machine, firewall] = more?.load ? [LOAD, LOAD] : [MACHINE, WALL];
  const type = (t) => types.includes(t);
  const calls = [
    ['GET', /^\/linode\/instances\?page_size=100$/],
    ['GET', /^\/networking\/firewalls\?page_size=100$/],
    ['GET', new RegExp(`^/linode/types/(?:${types.join('|')})$`)],
    ['GET', new RegExp(`^/regions/${REGION}/availability$`)],
    ['GET', /^\/account\/events\?page_size=25$/],
    ['POST', /^\/networking\/firewalls$/, { label: firewall, tags: [TAG], rules: RULES }],
  ];
  if (wall !== null) {
    calls.push(['PUT', new RegExp(`^/networking/firewalls/${wall}/rules$`), RULES], ['DELETE', new RegExp(`^/networking/firewalls/${wall}$`)]);
    for (const kind of Object.keys(cardOf)) calls.push(['POST', /^\/linode\/instances$/, machineOf({ label: machine, kind, wall, type, tag: COMMIT_TAG, key: KEY, text: TEXT })]);
  }
  if (id !== null) {
    calls.push(['GET', new RegExp(`^/linode/instances/${id}$`)]);
    if (!more?.load) {
      calls.push(
        ['GET', new RegExp(`^/linode/instances/${id}/stats$`)],
        ['PUT', new RegExp(`^/linode/instances/${id}$`), { tags: [TAG, COMMIT_TAG] }],
        ['POST', new RegExp(`^/linode/instances/${id}/rebuild$`), newDiskOf({ key: KEY, text: TEXT, word: WORD })],
      );
    }
    calls.push(['DELETE', new RegExp(`^/linode/instances/${id}$`)]);
  }
  return calls;
}

/** What Linode says when it says no, in plain words. */
export function wrongOf(status, answer) {
  const list = Array.isArray(answer?.errors) ? answer.errors : [];
  const said = list.map((e) => `${e.field ? `${e.field}: ` : ''}${e.reason ?? ''}`).join('; ').slice(0, 400);
  const as = (kind, text) => ({ kind, text: `${text}${said ? ` (${said})` : ''}` });
  if (status === 401) return as('login', 'the token is not taken: is it there, and not out of date?');
  if (status === 403) return as('right', 'the token has not the right for this: Linodes and Firewalls read and write, Events read');
  if (status === 429) return as('busy', 'Linode asks for a pause');
  if (/interface/i.test(said) && status === 400) return as('card', 'this account wants another kind of network card');
  if (/limit|support ticket|not (?:yet )?activ|restricted|verif/i.test(said)) return as('account', 'the account may not make this yet: the owner opens Help & Support in Cloud Manager');
  return as('other', `Linode says no, HTTP ${status}`);
}

// ------------------------------------------------------------ the tool

// a price in dollars as a card in India pays it: 18 % GST comes on top; the bank's rate of the day decides
const RUPEES = 93.16;
const inRupees = (dollars, digits = 0) => (dollars * 1.18 * RUPEES).toLocaleString('en-IN', { minimumFractionDigits: digits, maximumFractionDigits: digits });

const answers = async (host) => {
  try {
    await fetch(`https://${host}/`, { redirect: 'manual', signal: AbortSignal.timeout(8000) });
    return true;
  } catch {
    return false;
  }
};

const deaf = () => {};

/** What a load test on its machine says of itself (match/load/many.mjs --serve), or null. */
const stateAt = async (url) => {
  try {
    const r = await fetch(url, { redirect: 'error', signal: AbortSignal.timeout(20000) });
    return r.ok ? await r.json() : null;
  } catch {
    return null;
  }
};

/** One run: argv without node and the file's name. Everything outside is handed in; resolves to the exit code. */
export async function run(argv, {
  api = API, env = process.env, say = console.log, sleep = (ms) => new Promise((r) => setTimeout(r, ms)), now = Date.now, git = gitOf, outside = checkOutside, there = answers,
  look = stateAt, signals = process,
} = {}) {
  if (api !== API && !/^http:\/\/127\.0\.0\.1:\d+$/.test(api)) throw new Stop('the token goes to the provider only');
  // (only a load test listens to Ctrl+C: it cuts off what the test waits for, and then the machine is deleted)
  let cut = null;
  let wake = () => {};
  const unlessCut = async (work) => {
    if (cut) throw cut;
    return Promise.race([work(), new Promise((_, no) => (wake = no))]);
  };
  const nap = (ms) => unlessCut(() => sleep(ms));
  const d = desk({ say, sleep: nap, now, names: [/\b\d+(?:-\d+){3}\.ip\.linodeusercontent\.com\b/g] });
  const { tell, hide, until } = d;
  const token = (env.LINODE_TOKEN ?? '').trim() || DUMMY;
  if (token !== DUMMY) d.secret(token, '<token>');
  // (a call as it is said: without the machine's number)
  d.short = (path) => path.replace(/\?.*$/, '').replace(/\/\d+/g, '');
  const calls = callsOf();
  const send = clientOf({
    api, calls, tell, sleep: nap, now, leaks: d.leaks, headers: async () => ({ authorization: `Bearer ${token}` }),
    wrong: (status, answer, method, path) => {
      const w = wrongOf(status, answer);
      return Object.assign(new Stop(`${method} ${d.short(path)}: ${w.text}`), { status, lost: method !== 'GET' && (status >= 500 || status === 408), ...w });
    },
  });
  const get = async (path) => {
    const { body } = await send('GET', path);
    if (body === null || typeof body !== 'object') throw new Stop(`GET ${path}: an answer that does not read (no JSON). Is it Linode that answers here?`);
    return body;
  };
  const change = async (method, path, body, lines) => {
    const r = await d.change(send, method, path, body, lines);
    if (r && (r.body === null || typeof r.body !== 'object')) throw Object.assign(new Stop(`${method} ${d.short(path)}: an answer that does not read (no JSON). Is it Linode that answers here? (${LOST})`), { lost: true });
    return r;
  };
  let o = { words: [] };
  let world = {};
  const testing = () => o.command === 'load';
  const more = () => (o.cores ? { type: MORE_TYPES[o.cores], ...(testing() ? { load: true } : {}) } : null);
  const names = () => (testing() ? [LOAD, LOAD] : [MACHINE, WALL]);

  // ---- what is there
  const mine = (x) => (x.tags ?? []).includes(TAG);
  const listed = async (path) => {
    const { data, pages = 1 } = await get(path + ALL);
    // (a list that does not read is not an empty one: nobody may take what costs money for gone)
    if (!Array.isArray(data)) throw new Stop(`GET ${path}: an answer without its list. Is it Linode that answers here?`);
    if (pages > 1) throw new Stop('this account has more than a hundred of them: this tool is not for it');
    return data;
  };
  // (which: only the one with this number, or true: whatever has the name)
  const the = async (path, label, what, which) => {
    const data = await listed(path);
    const named = data.filter((x) => x.label === label && (which === true || x.id === which));
    if (named.some((x) => !mine(x))) throw new Stop(`${what}: something of this name is there that this tool did not make. It is left alone`);
    // (a world and a load test may be there side by side)
    const own = (x) => mine(x) && [MACHINE, WALL, LOAD].includes(x.label);
    return { it: named[0] ?? null, test: data.find((x) => own(x) && x.label === LOAD && x !== named[0]) ?? null, others: data.filter((x) => x !== named[0] && !own(x)).length };
  };
  const wanted = (m) => m.tags.find((t) => COMMIT_TAG.test(t))?.slice(7) ?? '';
  const AWAY = 'When no load test runs at the moment: load --away --go deletes it';
  const begin = async ({ machine = true, wall = true } = {}) => {
    const m = await the('/linode/instances', names()[0], 'the machine', machine);
    const w = await the('/networking/firewalls', names()[1], 'the firewall', wall);
    know(m.it, w.it);
    if (m.test && !testing()) tell(`NOTE        a machine of a load test is there too, and costs money. ${AWAY}`);
    return { machine: m.it, wall: w.it, test: testing() ? m.test ?? w.test : m.test, others: m.others };
  };
  const ALONE = 'this account has another machine, which this tool did not make. It works only in an account where its own is the only one';
  let known = { machine: null, wall: null };        // (their numbers)
  const know = (m, w) => {
    for (const x of [m, w]) if (x && !Number.isSafeInteger(x.id)) throw Object.assign(new Stop('Linode\'s answer has no number for it'), { lost: true });
    known = { machine: m?.id ?? null, wall: w?.id ?? null };
    if (m) hide(m.id, '<machine>');
    calls.splice(0, calls.length, ...callsOf({ id: m?.id, wall: w?.id, more: more() }));
  };
  const needed = async () => {
    const x = await begin();
    if (!x.machine) throw new Stop('there is no machine yet: up <commit>');
    return x;
  };
  const about = (m) => `${m.type}, ${m.region}, ${m.status}`;
  const coresOf = (m) => m.specs?.vcpus ?? Number(Object.keys(MORE_TYPES).find((n) => MORE_TYPES[n] === m.type) ?? 2);
  // the commit as a machine takes it: with several processes when this run says so, or when it was made with them
  const laid = (what, m) => {
    const cores = m ? coresOf(m) : o.cores ?? 2;
    if (o.cores && o.cores !== cores) throw new Stop(`the machine has ${cores} cores, and a machine keeps its size: down --go, and up with --cores ${o.cores}, make another one, with another address`);
    if (m && !o.fresh && o.procs && o.procs !== world.procs) throw new Usage(`--procs ${o.procs} works for a new disk only: with --fresh (its test accounts are gone then)`);
    // (--cores says it for a new disk: of a machine that is made now, or of one whose kept file is lost)
    const procs = o.procs ?? ((m && world.procs) || (o.cores && (!m || o.fresh) ? rightFor(cores) : undefined));
    if (!procs && cores > 2) tell(`NOTE        the match server uses one of the ${cores} cores of this machine: --procs ${rightFor(cores)} --fresh makes it use them`);
    return manyOf(git, what, { procs, cores });
  };
  const kept = (what) => ({ commit: what.commit, ...(what.procs ? { procs: what.procs, base: what.commit } : {}) });
  const hostOf = (m) => {
    const ip = (m.ipv4 ?? []).find((a) => /^\d{1,3}(?:\.\d{1,3}){3}$/.test(a) && !/^(?:10|192\.168|172\.(?:1[6-9]|2\d|3[01]))\./.test(a));
    if (!ip) throw new Stop('the machine has no public address yet: again in a minute');
    return `${ip.replaceAll('.', '-')}.ip.linodeusercontent.com`;
  };
  const keep = (w) => {
    world = { provider: 'linode', ...w };
    d.secret(world.gate, '<gate>');
    hide(world.host, '<machine\'s name>');
    saveWorld(o, world);
  };
  const lost = () => new Stop('the file with the world\'s address is not here, and nobody else has it: up <commit> --fresh --go gives the machine a new one');

  // ---- the firewall
  const same = (r) => {
    const flat = (x) => JSON.stringify((x ?? []).map((i) => [i.action, i.protocol, String(i.ports ?? '').replaceAll(' ', ''), [...i.addresses?.ipv4 ?? []].sort(), [...i.addresses?.ipv6 ?? []].sort()]));
    return r?.inbound_policy === RULES.inbound_policy && r.outbound_policy === RULES.outbound_policy && flat(r.inbound) === flat(RULES.inbound) && flat(r.outbound) === flat(RULES.outbound);
  };
  const firewall = async ({ machine, wall }) => {
    if (machine && !(wall?.entities ?? []).some((e) => (e.type === 'linode' && e.id === machine.id) || e.parent_entity?.id === machine.id)) {
      throw new Stop(`the firewall ${wall ? 'is not on the machine' : 'is gone'}: down --go and up again, or the owner puts one on in Cloud Manager, Firewalls`);
    }
    if (wall && wall.status !== 'enabled') throw new Stop(`the firewall is "${wall.status}": the owner switches it on in Cloud Manager, Firewalls`);
    if (!same(wall?.rules)) {
      const lines = ['TCP 80 and 443 from anywhere, everything else is refused'];
      const r = wall ? await change('PUT', `/networking/firewalls/${wall.id}/rules`, RULES, lines) : await change('POST', '/networking/firewalls', { label: names()[1], tags: [TAG], rules: RULES }, lines);
      if (!r) return null;
      if (!wall) know(machine, r.body);
      wall ??= r.body;
      if (!same(r.body.rules ?? r.body)) throw new Stop('the firewall is not as it was sent: look at it in Cloud Manager');
    }
    tell('OK          the firewall: 80 and 443 are open, everything else is shut');
    return wall;
  };

  // ---- the machine
  const textOf = ({ commit, compose, over, vars }, gate) => Buffer.from(startUp({
    provider: 'linode', compose, over, vars: { GATE: gate, COMMIT: commit, REPO: o.repo ?? repoOf(git(['remote', 'get-url', 'origin'])), ...(o.mail ? { MAIL: o.mail } : {}), ...vars, ...extrasOf(o) },
  })).toString('base64');
  const NOBODY = 'the machine\'s only key is of nobody: its private half is thrown away at once; no password is set';
  const running = async (id, what, then) => {
    let m = null;
    await until(what, 15 * MINUTE, async () => (m = await get(`/linode/instances/${id}`)).status === 'running', 10000, then);
    return m;
  };
  const free = async (type) => {
    const list = (await get(`/regions/${REGION}/availability`)) ?? [];
    return !(list.data ?? list).some((x) => x.plan === type && x.available === false);
  };
  const priceOf = async (type) => {
    const { price, region_prices: other = [] } = await get(`/linode/types/${type}`);
    const p = other.find((r) => r.id === REGION) ?? price;
    // (what costs money is made after its price was said, never without one)
    if (!(p?.hourly > 0 && p.monthly > 0)) throw new Stop(`GET /linode/types/${type}: an answer without a price. Is it Linode that answers here?`);
    return p;
  };
  /** Makes a machine: what Linode says of it (null without --go). */
  const make = async (what, wall, type, gate) => {
    for (const kind of Object.keys(cardOf)) {
      try {
        const r = await change('POST', '/linode/instances', machineOf({ label: names()[0], kind, wall: wall?.id, type, tag: `commit-${what.commit}`, key: keyOfNobody(), text: textOf(what, gate) }), [`${type} in ${REGION}, ${IMAGE}, commit ${what.commit.slice(0, 12)}`, 'the firewall on it from its first moment; the start-up text, which nobody can read back', NOBODY]);
        return r?.body ?? null;
      } catch (e) {
        if (e.kind !== 'card' || kind === 'legacy_config') throw e;
        tell(`NOTE        ${e.text}`);
      }
    }
    return null;
  };
  const create = async (what, wall) => {
    const type = more()?.type ?? TYPES[o.cheap ? 1 : 0];
    if (!await free(type)) throw new Stop(`Mumbai has no free ${type} at the moment: again later${o.cheap ? '' : o.cores ? ', or without --cores' : ', or --cheap'}`);
    const cost = await priceOf(type);
    tell(`PRICE       ${cost.hourly} dollars an hour, at most ${cost.monthly} a month, and the same while it is switched off. With 18 % GST about ${inRupees(cost.hourly, 2)} rupees an hour, at most ${inRupees(cost.monthly)} a month (a dollar taken as ${RUPEES})`);
    if (what.line) tell(what.line);
    const gate = newGate();
    d.secret(gate, '<gate>');
    if (d.go) keep({ gate, ...kept(what) });          // (before anything is sent: a gate in use is never lost)
    const made = await make(what, wall, type, gate);
    if (!made) return null;
    know(made, wall);
    const m = await running(made.id, 'the machine\'s first start');
    tell(`OK          the machine: ${about(m)}`);
    const host = hostOf(m);
    keep({ host, gate, url: `https://${host}/${gate}`, ...kept(what) });
    return m;
  };
  const settled = async () => {
    tell('the machine sets itself up. All that can be seen from here is whether it answers: some 5 to 12 minutes the first time');
    const back = world.good && world.good !== world.commit ? `; update ${world.good.slice(0, 12)} --go brings back what ran before` : '';
    await until('the world\'s first answer (this network may not let that name through: a phone on mobile data tells; else --fresh)', 25 * MINUTE, () => there(world.host), 15000).catch((e) => {
      throw e instanceof Stop ? new Stop(`${e.message}${back}`) : e;
    });
    tell('it answers. Its check, from here:');
    if (!await outside(filesOf(o).url, { env, say: tell, procs: world.procs })) throw new Stop(`the world is not good: see above. Again in a minute with health; update <commit> --fresh --go makes its disk new${back}`);
    keep({ ...world, good: world.commit });
    tell(`THE WORLD IS UP. Its address is in ${o.file ?? 'world.json and world.url in the folder .lonewolf of your home folder'}`);
    for (const l of saidExtras(o)) tell(l);
    return true;
  };
  const fresh = async (m, what) => {
    const gate = world.gate ?? newGate();
    d.secret(gate, '<gate>');
    const host = hostOf(m);
    if (d.go) keep({ host, gate, url: `https://${host}/${gate}`, ...kept(what) });
    if (what.line) tell(what.line);
    await change('PUT', `/linode/instances/${m.id}`, { tags: [TAG, `commit-${what.commit}`] }, [`its tag: commit ${what.commit.slice(0, 12)}`]);
    const word = randomBytes(32).toString('base64url');
    hide(word, '<password>', true);
    const r = await change('POST', `/linode/instances/${m.id}/rebuild`, newDiskOf({ key: keyOfNobody(), text: textOf(what, gate), word }), ['its disk made new: the test accounts, the matches and the certificate are gone', 'the address stays', 'its only key and its password are of nobody: both are made for this and thrown away at once']);
    if (!r) return null;
    await running(m.id, 'the machine\'s new disk');
    return settled();
  };
  const refresh = async (m, what) => {
    if (m.status !== 'running') throw new Stop(`the machine is "${m.status}": the owner looks at it in Cloud Manager, Linodes`);
    if (o.fresh) return fresh(m, what);
    if (o.fill || o.gun !== undefined) throw new Usage(`${o.fill ? '--fill' : '--gun'} works for a new disk only: with --fresh (its test accounts are gone then)`);
    if (!world.gate) throw lost();
    // (the gate is kept before the machine is made, its name only after: a run that was cut off there)
    if (!world.host) keep({ ...world, host: hostOf(m), url: `https://${hostOf(m)}/${world.gate}` });
    if (wanted(m) === what.commit) {
      tell(`OK          the machine was told ${what.commit.slice(0, 12)} already`);
      return d.go ? settled() : true;
    }
    if (o.mail) throw new Usage('--mail works for a new disk only: with --fresh');
    const r = await change('PUT', `/linode/instances/${m.id}`, { tags: [TAG, `commit-${what.commit}`] }, [`its tag: commit ${what.commit.slice(0, 12)} in the place of ${wanted(m).slice(0, 12)}; it looks at its tags every minute`]);
    if (!r) return null;
    keep({ ...world, ...kept(what) });
    try {
      await until('gone', 8 * MINUTE, async () => !await there(world.host) && !await there(world.host), 1000);
    } catch (e) {
      if (!(e instanceof Stop)) throw e;
      throw new Stop('the machine answered all the time, so it has not taken the new commit: update <commit> --fresh --go makes its disk new with it');
    }
    tell('   it went away: it is taking the new commit');
    return settled();
  };

  // ---- a load test: a machine of its own, and whatever comes in between, it is deleted at the end
  const PARTS = { machine: ['/linode/instances/', 'the machine and its disk'], wall: ['/networking/firewalls/', 'its firewall'] };
  /** A machine by its number, for a list that shows a new one only a moment later (null: Linode knows none). */
  const numbered = async (id, wall) => {
    know({ id }, wall);
    const m = await get(`/linode/instances/${id}`).catch((e) => {
      if (e.status !== 404) throw e;
      return null;
    });
    if (!m) know(null, wall);
    return m;
  };
  /**
   * Deletes what a load test made and looks until nothing of it is there: for an hour, whatever goes wrong on
   * the way. its: the numbers of its machine and of its firewall (null: it has none, true: whatever has the name),
   * so that another load test keeps its own. unsure: something it asked for may still come, because no answer did.
   * { done: false: it is still there, machine: whether there was one, test: something of another load test }
   */
  const clear = async (its, unsure = false) => {
    let had = {};
    let [asked, again, said, machine] = ['', 0, '', false];
    const from = now();
    for (let n = 0; n < 30 || now() < from + HOUR; n++, await nap(10000)) {
      try {
        const x = await begin(its);
        if (!x.machine && !machine && Number.isSafeInteger(its.machine)) x.machine = await numbered(its.machine, x.wall);
        for (const [k, [, what]] of Object.entries(PARTS)) if (had[k] && !x[k]) tell(`OK          ${what}: gone`);
        had = x;
        machine ||= Boolean(x.machine);
        // (the firewall stays until it is sure that no machine comes any more)
        const sure = !unsure || now() > from + 5 * MINUTE;
        if (sure && !x.machine && !x.wall) return { done: true, machine, test: x.test };
        if (!sure && !machine && !said) tell(said = '   no machine is there. An answer was lost, so it is looked for 5 minutes more');
        const next = x.machine ? 'machine' : sure ? 'wall' : '';
        const path = next && PARTS[next][0] + x[next].id;
        if (path && (path !== asked || now() > again)) {
          await change('DELETE', path, undefined, [PARTS[next][1]]);
          [asked, again] = [path, now() + 5 * MINUTE];
        }
      } catch (e) {
        const why = e.message.replace(` (${LOST})`, '');
        if (why !== said) tell(`NOTE        not deleted yet: ${why}; it is tried again and again`);
        said = why;
      }
    }
    return { done: false, machine };
  };
  /** Waits for the end of the load test on its machine and says its lines as they come: its result. */
  const table = async (url) => {
    let [began, seen, silent, quiet, last] = [null, 0, 0, now(), now()];
    const plainly = (l) => String(l).replace(/[^\x20-\x7e]/g, '?').slice(0, 300);
    for (const end = now() + LOAD_HOURS * HOUR; ; await nap(15000)) {
      const told = (await unlessCut(() => look(url)))?.load;
      // (how long no answer came; a computer that slept in between has missed nothing)
      silent += Math.min(now() - last, MINUTE);
      last = now();
      if (Number.isFinite(told?.began) && Array.isArray(told.lines)) {
        silent = 0;
        if (began !== null && told.began !== began) throw new Stop('the load test fell over on the machine and began again');
        began = told.began;
        for (const l of told.lines.slice(seen)) tell(plainly(l));
        if (told.lines.length > seen) quiet = now();
        seen = told.lines.length;
        if (told.failed) {
          const [first, ...rest] = String(told.failed).split('\n').map(plainly);
          for (const l of rest.slice(0, 60)) tell(`   ${l}`);
          throw new Stop(`the load test could not go on: ${first}`);
        }
        if (told.done) return told.result;
        if (now() > quiet + 3 * MINUTE) {           // (a sign of life between two lines of the table)
          tell(`   ... ${plainly(told.at)}`);
          quiet = now();
        }
      }
      if (began === null && silent >= 25 * MINUTE) throw new Stop('the load test gave no answer in 25 minutes: the machine could not set itself up, or this network does not let its name through');
      if (began !== null && silent >= 10 * MINUTE) throw new Stop('the load test gave no answer any more, for 10 minutes');
      if (now() > end) throw new Stop(`the load test has not come to its end in ${LOAD_HOURS} hours`);
    }
  };
  const tested = async (word) => {
    const { commit, compose } = commitOf(git, word, tell, { go: d.go, unpushed: null });
    const over = git(['show', `${commit}:LoneWolfArena/server/world/load.yaml`]);
    if (!over) throw new Stop('that commit has no world/load.yaml: a newer one');
    const x = await begin();
    if (x.others) throw new Stop(ALONE);
    if (x.machine || x.wall) throw new Stop(`a ${x.machine ? 'machine of a load test is there already, and costs money' : 'firewall of a load test is there already'}. ${AWAY}`);
    if (!await free(more().type)) {
      if (o.fixed || o.cores === 4) throw new Stop(`Mumbai has no free ${more().type} at the moment: again later${o.cores === 8 ? ', or with --cores 4' : ''}`);
      tell('NOTE        Mumbai has no free machine with 8 cores at the moment: one with 4 is taken, which tries one process and two');
      o.cores = 4;
      know(null, null);
      if (!await free(more().type)) throw new Stop('and none with 4 either: again later');
    }
    const cost = await priceOf(more().type);
    for (const l of [
      `PRICE       ${cost.hourly} dollars an hour, and every hour that is begun counts. With 18 % GST about ${inRupees(cost.hourly, 2)} rupees an hour (a dollar taken as ${RUPEES})`,
      `            It takes about an hour, so most likely 2 hours are counted: about ${inRupees(2 * cost.hourly)} rupees. After ${LOAD_HOURS} hours it is ended, whatever it does`,
      `LOAD TEST   how many players one machine holds in time, with commit ${commit.slice(0, 12)}`,
      `            1. a machine of its own is made in Mumbai: ${LOAD}, ${o.cores} cores, half of them for the match server, half for the phones that`,
      '               play on it. A world that runs is not touched, and no player notices anything',
      '            2. the test runs there by itself, and its table is printed here line by line',
      '            3. the machine, its disk and its firewall are deleted: at the end, after an error, after Ctrl+C',
      '            This computer has to stay on, with this window open, until 3 is done. If it goes away before that, the machine stays and',
      '            costs money until this is run:  node world/linode.mjs load --away --go',
    ]) tell(l);
    const what = { commit, compose, over, vars: loadOf({ commit, cores: o.cores }) };
    const gate = newGate();
    d.secret(gate, '<gate>');
    if (!d.go) {
      await make(what, await firewall(x), more().type, gate);
      for (const [path, name] of Object.values(PARTS)) await change('DELETE', `${path}0`, undefined, [name]);
      tell('nothing was sent that changes anything (--go sends it)');
      return true;
    }

    // from here on there is something to delete
    let [ending, heard, made, unsure, result, wrong, other] = [false, 0, null, false, null, null, null];
    const stop = (by, why) => {
      if (!cut && !ending) {
        cut = why;
        tell(`STOP        ${by}: the machine is deleted now. A moment, please`);
        wake(cut);
      } else if (now() > heard + 1000) tell('            it is being deleted: a moment, please');
      heard = now();
    };
    const listen = Object.entries(ENDS).map(([name, by]) => [name, () => stop(by, new Stop(by))]);
    listen.push(['uncaughtException', (e) => (ending ? tell(`NOTE        an error in this program: ${e.message}`) : stop('an error in this program', e))]);
    for (const [name, on] of listen) signals.on(name, on);
    // (a window that is closed reads nothing any more, and what is said to nobody would end this program too)
    for (const s of [process.stdout, process.stderr]) if (!s.listeners('error').includes(deaf)) s.on('error', deaf);
    const from = now();
    try {
      try {
        const wall = await firewall(x);
        await unlessCut(() => {});
        made = await make(what, wall, more().type, gate);
        know(made, wall);
        const m = await running(made.id, 'the machine\'s first start', '');
        tell(`OK          the machine: ${about(m)}`);
        const host = hostOf(m);
        hide(host, '<machine\'s name>');
        tell('the machine sets itself up, and then the test begins: its first line comes in some 5 to 12 minutes');
        result = await table(`https://${host}/${gate}/match`);
        if (o.json) writeFileSync(o.json, `${JSON.stringify(result, null, 1)}\n`);
      } catch (e) {
        wrong = e;
        unsure = Boolean(e.lost);
        const more4 = e.kind === 'account' && o.cores === 8 ? `; one with 4 cores it may have all the same: load ${word} --cores 4 --go` : '';
        if (!cut) tell(`NOT DONE    ${e.message.replace(` (${LOST})`, '')}${more4}`);
      }
      [ending, cut] = [true, null];
      // (what it made has a number; what it asked for without an answer is whatever has the name)
      const { done, machine, test } = await clear({ ...known, ...(unsure && { [known.wall === null ? 'wall' : 'machine']: true }) }, unsure);
      made ||= machine;
      other = test;
      if (!done) {
        tell(`THE MACHINE IS STILL THERE AND COSTS MONEY, ${cost.hourly} dollars an hour. As soon as this computer is online again:`);
        tell('            node world/linode.mjs load --away --go');
        tell(`or by hand in Cloud Manager: Linodes, ${LOAD}, Delete`);
        return false;
      }
    } finally {
      for (const [name, on] of listen) signals.off(name, on);
    }
    const hours = Math.max(1, Math.ceil((now() - from) / HOUR));
    if (made) tell(`THE COST    ${hours} hour${hours === 1 ? ' is' : 's are'} begun: ${(hours * cost.hourly).toFixed(2)} dollars, with 18 % GST about ${inRupees(hours * cost.hourly)} rupees`);
    tell(other ? `NOTHING OF THIS LOAD TEST IS THERE. Another one is, which was not started here, and it costs money. ${AWAY}` : 'NOTHING OF THE LOAD TEST RUNS OR COSTS ANY MORE');
    if (wrong && !(wrong instanceof Stop)) throw wrong;
    return result?.good === true;
  };
  const cleared = async () => {
    const x = await begin();
    if (!x.machine && !x.wall) {
      tell('OK          nothing of a load test is there');
      return true;
    }
    if (d.go) {
      const { done } = await clear({ machine: true, wall: true });
      tell(done ? 'NOTHING OF THE LOAD TEST RUNS OR COSTS ANY MORE' : `IT IS STILL THERE. By hand in Cloud Manager: Linodes, ${LOAD}, Delete`);
      return done;
    }
    for (const [k, [path, name]] of Object.entries(PARTS)) if (x[k]) await change('DELETE', path + x[k].id, undefined, [name]);
    tell('nothing was sent that changes anything (--go sends it)');
    return true;
  };

  // ---- the commands
  const commands = {
    plan: async () => {
      d.go = false;
      await commands.up();
    },
    up: async () => {
      const what = commitOf(git, o.words[0], tell, { go: d.go, unpushed: o.unpushed, extras: o });
      const x = await begin();
      if (x.others) throw new Stop(ALONE);
      if (x.machine) tell(about(x.machine));
      const it = laid(what, x.machine);
      const wall = await firewall(x);
      if (x.machine) await refresh(x.machine, it);
      else if (await create(it, wall)) await settled();
      if (!d.go) tell('nothing was sent that changes anything (--go sends it)');
    },
    update: async () => {
      const what = commitOf(git, o.words[0], tell, { go: d.go, unpushed: o.unpushed, extras: o });
      const { machine } = await needed();
      tell(about(machine));
      await refresh(machine, laid(what, machine));
      if (!d.go) tell('nothing was sent that changes anything (--go sends it)');
    },
    status: async () => {
      const { machine: m, wall } = await needed();
      tell(about(m));
      tell(`   told: commit ${wanted(m).slice(0, 12) || '(none)'}; made ${m.created} UTC`);
      if (world.procs) tell(`   its match server: ${world.procs} process${world.procs === 1 ? '' : 'es'} for the rooms`);
      tell(`   the firewall ${wall && same(wall.rules) ? 'is as it should be' : 'is NOT as it should be: the command firewall'}`);
      const events = (await get('/account/events?page_size=25').catch(() => null))?.data ?? [];
      for (const e of events.filter((v) => v.entity?.id === m.id).slice(0, 5)) tell(`   ${e.created} UTC  ${e.action} ${e.status}`);
      if (!world.host) return true;
      const yes = await there(world.host);
      tell(yes ? '   it answers from here' : '   it does not answer from here (it is setting itself up, or this network does not let that name through)');
      return yes;
    },
    logs: async () => {
      throw new Stop('a Linode shows its logs to nobody without SSH, and SSH stays shut. What there is: status, health, and update <commit> --fresh --go, which makes its disk new');
    },
    health: async () => {
      await needed();
      if (!world.gate || !world.host) throw lost();
      const from = await outside(filesOf(o).url, { env, say: tell, look: true, procs: world.procs });
      tell(from ? 'OK          it answers from outside' : 'NOT GOOD    it does not answer from outside');
      return from;
    },
    metrics: async () => {
      const { machine: m } = await needed();
      const s = (await get(`/linode/instances/${m.id}/stats`))?.data ?? {};
      const of = (list) => (list ?? []).map((v) => v[1]).filter((v) => typeof v === 'number');
      const mean = (l) => l.reduce((a, b) => a + b, 0) / (l.length || 1);
      const cpu = of(s.cpu);
      tell(`the last day, ${cpu.length} points`);
      if (cpu.length) tell(`   processor: ${mean(cpu).toFixed(1)} % on average, ${Math.max(...cpu).toFixed(1)} % at most (100 % is one thread)`);
      const [into, out] = [of(s.netv4?.in), of(s.netv4?.out)];
      tell(`   network: ${(mean(into) / 1e6).toFixed(2)} Mbit/s in, ${(mean(out) / 1e6).toFixed(2)} out on average (4,000 GB out a month are in the price)`);
    },
    firewall: async () => Boolean(await firewall(await begin())),
    down: async () => {
      const { machine, wall, test } = await begin();
      if (!d.go) tell('the world and all it keeps: accounts, matches, keys, the certificate. The next up has another address');
      if (machine) {
        if (await change('DELETE', `/linode/instances/${machine.id}`, undefined, ['the machine and its disk'])) {
          await until('the machine: away', 10 * MINUTE, async () => !(await listed('/linode/instances')).some((x) => x.id === machine.id), 10000);
          tell('OK          the machine and its disk: gone');
        }
      }
      if (wall && await change('DELETE', `/networking/firewalls/${wall.id}`, undefined, ['the firewall'])) tell('OK          the firewall: gone');
      if (d.go) tell(test ? 'THE WORLD IS GONE, but the machine of a load test is still there and costs money: load --away --go deletes it' : 'NOTHING OF THE WORLD RUNS OR COSTS ANY MORE');
      if (d.go && machine) tell('NOTE        Linode itself keeps a copy of a deleted disk, free, for as many hours as the machine ran and 21 days at most (Cloud Manager, Images). It is in the owner\'s account only');
    },
  };

  commands.load = () => (o.away ? cleared() : tested(o.words[0]));

  return answered('linode.mjs', commands, d, say, async () => {
    o = wordsOf(argv, ['go', 'show', 'cheap', 'fresh', 'unpushed', 'away', 'fill'], ['mail', 'file', 'repo', 'procs', 'cores', 'json', 'gun']);
    d.go = o.go;
    d.show = o.show;
    if (!Object.hasOwn(commands, o.command ?? '')) throw new Usage(o.command ? `what is ${o.command}?` : 'what shall it do?');
    if (o.repo !== undefined && !/^https:\/\/[a-z0-9.-]+\/[A-Za-z0-9_./-]+$/.test(o.repo)) throw new Usage('--repo needs an https address without a name or a key in it');
    const given = (k) => o[k] !== undefined && o[k] !== false;
    for (const k of ['away', 'json']) if (given(k) && !testing()) throw new Usage(`--${k} goes with load only`);
    for (const k of ['procs', 'cheap', 'fresh', 'unpushed']) if (given(k) && testing()) throw new Usage(`--${k} does not go with load`);
    if (o.json !== undefined) {
      try {
        accessSync(dirname(resolve(o.json)), constants.W_OK);
      } catch {
        throw new Usage('the folder of --json is not there, or not to be written into');
      }
    }
    countOf(o);
    if (wrongExtras(o)) throw new Usage(wrongExtras(o));
    if (o.cores !== undefined && !Object.hasOwn(MORE_TYPES, o.cores)) throw new Usage('--cores is 4 or 8; without it the machine has 2');
    if (o.cores !== undefined && o.cheap) throw new Usage('--cheap and --cores are two different machines: one of them');
    o.fixed = o.cores !== undefined;
    if (o.fixed || testing()) o.cores = Number(o.cores ?? 8);
    hide(o.mail, '<mail>', true);
    if (o.mail !== undefined) {
      try {
        envFile({ MAIL: o.mail });
      } catch {
        throw new Usage('--mail needs an e-mail address');
      }
    }
    if (testing()) return commands.load();          // (it has nothing to do with the world that is kept)
    world = readWorld(o);
    if (world.gate && world.provider !== 'linode') throw new Stop('the kept file is about a world at another provider. Give this one a file of its own with --file, or move the old one away when that world is gone');
    d.secret(world.gate, '<gate>');
    hide(world.host, '<machine\'s name>');
    return commands[o.command]();
  });
}

await started(import.meta.url, run);
