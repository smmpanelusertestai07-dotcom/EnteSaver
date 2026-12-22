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
//   --go             without it nothing that changes anything is sent: it is only printed
//   --cheap          g6-standard-2 (cores shared with others) in the place of g7-dedicated-4-2
//   --cores 4 | 8    with up: a machine with so many cores in the place of 2, and a match server that uses
//                    them (it costs twice and four times as much: plan says the price)
//   --procs N        how many processes hold the rooms. --cores sets it by itself (three quarters of the
//                    cores); by hand for another number, on a machine that is there only with --fresh
//   --fresh          with up or update: the machine's disk made new, with that commit on it for sure; the
//                    test accounts are gone then, and so is the certificate (Let's Encrypt gives five a week)
//   --mail <address> an e-mail address for the front, so that Caddy may ask a second authority by itself
//   --show --file --repo --unpushed    as in azure.mjs
//
// The token: LINODE_TOKEN, or a dummy where a proxy puts the real one in. It wants the rights Linodes and
// Firewalls (read and write) and Events (read), and no other. A token of Linode reaches the whole account,
// so what this tool may do is only in the list below (callsOf): one machine of two sizes in Mumbai (of a
// bigger one only in a run with --cores), one firewall, and nothing of what it did not make itself. Anything
// else is refused here, before it leaves.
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
import { envFile, startUp } from './cloudinit.mjs';
import { MINUTE, Stop, Usage, answered, checkOutside, clientOf, commitOf, countOf, desk, filesOf, gitOf, keyOfNobody, manyOf, readWorld, saveWorld, started, wordsOf } from './machine.mjs';
import { rightFor } from './procs.mjs';
import { newGate, repoOf } from './vps.mjs';

const API = 'https://api.linode.com/v4';
export const REGION = 'in-bom-2';                   // Mumbai 2
export const TYPES = ['g7-dedicated-4-2', 'g6-standard-2'];
/** The same machine with more cores (--cores). */
export const MORE_TYPES = { 4: 'g7-dedicated-8-4', 8: 'g7-dedicated-16-8' };
const IMAGE = 'linode/ubuntu24.04';
const TAG = 'world-linode';
const [MACHINE, WALL] = ['world-machine', 'world-firewall'];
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
const machineOf = ({ kind, wall, type, tag, key, text }) => ({ label: MACHINE, region: REGION, type, tags: [TAG, tag], backups_enabled: false, ...diskOf({ key, text }), ...cardOf[kind](wall) });

/**
 * The calls this tool may make; id and wall: those of its own machine and firewall, once they are known.
 * more: { type }, one of MORE_TYPES, in a run that was asked for it with --cores, and then no other size.
 */
export function callsOf({ id = null, wall = null, more = null } = {}) {
  const types = more ? [more.type] : TYPES;
  const type = (t) => types.includes(t);
  const calls = [
    ['GET', /^\/linode\/instances\?page_size=100$/],
    ['GET', /^\/networking\/firewalls\?page_size=100$/],
    ['GET', new RegExp(`^/linode/types/(?:${types.join('|')})$`)],
    ['GET', new RegExp(`^/regions/${REGION}/availability$`)],
    ['GET', /^\/account\/events\?page_size=25$/],
    ['POST', /^\/networking\/firewalls$/, { label: WALL, tags: [TAG], rules: RULES }],
  ];
  if (wall !== null) {
    calls.push(['PUT', new RegExp(`^/networking/firewalls/${wall}/rules$`), RULES], ['DELETE', new RegExp(`^/networking/firewalls/${wall}$`)]);
    for (const kind of Object.keys(cardOf)) calls.push(['POST', /^\/linode\/instances$/, machineOf({ kind, wall, type, tag: COMMIT_TAG, key: KEY, text: TEXT })]);
  }
  if (id !== null) {
    calls.push(
      ['GET', new RegExp(`^/linode/instances/${id}$`)], ['GET', new RegExp(`^/linode/instances/${id}/stats$`)],
      ['PUT', new RegExp(`^/linode/instances/${id}$`), { tags: [TAG, COMMIT_TAG] }],
      ['POST', new RegExp(`^/linode/instances/${id}/rebuild$`), newDiskOf({ key: KEY, text: TEXT, word: WORD })],
      ['DELETE', new RegExp(`^/linode/instances/${id}$`)],
    );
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

/** One run: argv without node and the file's name. Everything outside is handed in; resolves to the exit code. */
export async function run(argv, {
  api = API, env = process.env, say = console.log, sleep = (ms) => new Promise((r) => setTimeout(r, ms)), now = Date.now, git = gitOf, outside = checkOutside, there = answers,
} = {}) {
  if (api !== API && !/^http:\/\/127\.0\.0\.1:\d+$/.test(api)) throw new Stop('the token goes to the provider only');
  const d = desk({ say, sleep, now, names: [/\b\d+(?:-\d+){3}\.ip\.linodeusercontent\.com\b/g] });
  const { tell, hide, until } = d;
  const token = (env.LINODE_TOKEN ?? '').trim() || DUMMY;
  if (token !== DUMMY) d.secret(token, '<token>');
  // (a call as it is said: without the machine's number)
  d.short = (path) => path.replace(/\?.*$/, '').replace(/\/\d+/g, '');
  const calls = callsOf();
  const send = clientOf({
    api, calls, tell, sleep, now, leaks: d.leaks, headers: async () => ({ authorization: `Bearer ${token}` }),
    wrong: (status, answer, method, path) => {
      const w = wrongOf(status, answer);
      return Object.assign(new Stop(`${method} ${d.short(path)}: ${w.text}`), { status, ...w });
    },
  });
  const get = async (path) => {
    const { body } = await send('GET', path);
    if (body === null || typeof body !== 'object') throw new Stop(`GET ${path}: an answer that does not read (no JSON). Is it Linode that answers here?`);
    return body;
  };
  const change = (method, path, body, lines) => d.change(send, method, path, body, lines);
  let o = { words: [] };
  let world = {};
  const more = () => (o.cores ? { type: MORE_TYPES[o.cores] } : null);

  // ---- what is there
  const mine = (x) => (x.tags ?? []).includes(TAG);
  const the = async (path, label, what) => {
    const { data = [], pages = 1 } = await get(path + ALL) ?? {};
    if (pages > 1) throw new Stop('this account has more than a hundred of them: this tool is not for it');
    const named = data.filter((x) => x.label === label);
    if (named.some((x) => !mine(x))) throw new Stop(`${what}: something of this name is there that this tool did not make. It is left alone`);
    return { it: named[0] ?? null, others: data.filter((x) => x !== named[0]).length };
  };
  const wanted = (m) => m.tags.find((t) => COMMIT_TAG.test(t))?.slice(7) ?? '';
  const begin = async () => {
    const m = await the('/linode/instances', MACHINE, 'the machine');
    const w = await the('/networking/firewalls', WALL, 'the firewall');
    know(m.it, w.it);
    return { machine: m.it, wall: w.it, others: m.others };
  };
  const know = (m, w) => {
    for (const x of [m, w]) if (x && !Number.isSafeInteger(x.id)) throw new Stop('Linode\'s answer has no number for it');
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
    const procs = o.procs ?? (m ? world.procs : o.cores && rightFor(cores));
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
      const r = wall ? await change('PUT', `/networking/firewalls/${wall.id}/rules`, RULES, lines) : await change('POST', '/networking/firewalls', { label: WALL, tags: [TAG], rules: RULES }, lines);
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
    provider: 'linode', compose, over, vars: { GATE: gate, COMMIT: commit, REPO: o.repo ?? repoOf(git(['remote', 'get-url', 'origin'])), ...(o.mail ? { MAIL: o.mail } : {}), ...vars },
  })).toString('base64');
  const NOBODY = 'the machine\'s only key is of nobody: its private half is thrown away at once; no password is set';
  const running = async (id, what) => {
    let m = null;
    await until(what, 15 * MINUTE, async () => (m = await get(`/linode/instances/${id}`)).status === 'running', 10000);
    return m;
  };
  const create = async (what, wall) => {
    const type = more()?.type ?? TYPES[o.cheap ? 1 : 0];
    const free = (await get(`/regions/${REGION}/availability`)) ?? [];
    if ((free.data ?? free).some((x) => x.plan === type && x.available === false)) throw new Stop(`Mumbai has no free ${type} at the moment: again later${o.cheap ? '' : o.cores ? ', or without --cores' : ', or --cheap'}`);
    const { price, region_prices: other = [] } = await get(`/linode/types/${type}`);
    const cost = other.find((r) => r.id === REGION) ?? price;
    tell(`PRICE       ${cost.hourly} dollars an hour, at most ${cost.monthly} a month, and the same while it is switched off. With 18 % GST about ${inRupees(cost.hourly, 2)} rupees an hour, at most ${inRupees(cost.monthly)} a month (a dollar taken as ${RUPEES})`);
    if (what.line) tell(what.line);
    const gate = newGate();
    d.secret(gate, '<gate>');
    if (d.go) keep({ gate, ...kept(what) });          // (before anything is sent: a gate in use is never lost)
    let made = null;
    for (const kind of Object.keys(cardOf)) {
      try {
        made = await change('POST', '/linode/instances', machineOf({ kind, wall: wall?.id, type, tag: `commit-${what.commit}`, key: keyOfNobody(), text: textOf(what, gate) }), [`${type} in ${REGION}, ${IMAGE}, commit ${what.commit.slice(0, 12)}`, 'the firewall on it from its first moment; the start-up text, which nobody can read back', NOBODY]);
        break;
      } catch (e) {
        if (e.kind !== 'card' || kind === 'legacy_config') throw e;
        tell(`NOTE        ${e.text}`);
      }
    }
    if (!made) return null;
    know(made.body, wall);
    const m = await running(made.body.id, 'the machine\'s first start');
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

  // ---- the commands
  const commands = {
    plan: async () => {
      d.go = false;
      await commands.up();
    },
    up: async () => {
      const what = commitOf(git, o.words[0], tell, { go: d.go, unpushed: o.unpushed });
      const x = await begin();
      if (x.others) throw new Stop('this account has another machine, which this tool did not make. It works only in an account where its own is the only one');
      if (x.machine) tell(about(x.machine));
      const it = laid(what, x.machine);
      const wall = await firewall(x);
      if (x.machine) await refresh(x.machine, it);
      else if (await create(it, wall)) await settled();
      if (!d.go) tell('nothing was sent that changes anything (--go sends it)');
    },
    update: async () => {
      const what = commitOf(git, o.words[0], tell, { go: d.go, unpushed: o.unpushed });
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
      const { machine, wall } = await begin();
      if (!d.go) tell('the world and all it keeps: accounts, matches, keys, the certificate. The next up has another address');
      if (machine) {
        if (await change('DELETE', `/linode/instances/${machine.id}`, undefined, ['the machine and its disk'])) {
          await until('the machine: away', 10 * MINUTE, async () => !(await get(`/linode/instances${ALL}`)).data.some((x) => x.id === machine.id), 10000);
          tell('OK          the machine and its disk: gone');
        }
      }
      if (wall && await change('DELETE', `/networking/firewalls/${wall.id}`, undefined, ['the firewall'])) tell('OK          the firewall: gone');
      if (d.go) tell('NOTHING OF THE WORLD RUNS OR COSTS ANY MORE');
      if (d.go && machine) tell('NOTE        Linode itself keeps a copy of a deleted disk, free, for as many hours as the machine ran and 21 days at most (Cloud Manager, Images). It is in the owner\'s account only');
    },
  };

  return answered('linode.mjs', commands, d, say, async () => {
    o = wordsOf(argv, ['go', 'show', 'cheap', 'fresh', 'unpushed'], ['mail', 'file', 'repo', 'procs', 'cores']);
    d.go = o.go;
    d.show = o.show;
    if (!Object.hasOwn(commands, o.command ?? '')) throw new Usage(o.command ? `what is ${o.command}?` : 'what shall it do?');
    if (o.repo !== undefined && !/^https:\/\/[a-z0-9.-]+\/[A-Za-z0-9_./-]+$/.test(o.repo)) throw new Usage('--repo needs an https address without a name or a key in it');
    countOf(o);
    if (o.cores !== undefined && !Object.hasOwn(MORE_TYPES, o.cores)) throw new Usage('--cores is 4 or 8; without it the machine has 2');
    if (o.cores !== undefined && o.cheap) throw new Usage('--cheap and --cores are two different machines: one of them');
    if (o.cores !== undefined) o.cores = Number(o.cores);
    hide(o.mail, '<mail>', true);
    if (o.mail !== undefined) {
      try {
        envFile({ MAIL: o.mail });
      } catch {
        throw new Usage('--mail needs an e-mail address');
      }
    }
    world = readWorld(o);
    if (world.gate && world.provider !== 'linode') throw new Stop('the kept file is about a world at another provider. Give this one a file of its own with --file, or move the old one away when that world is gone');
    d.secret(world.gate, '<gate>');
    hide(world.host, '<machine\'s name>');
    return commands[o.command]();
  });
}

await started(import.meta.url, run);
