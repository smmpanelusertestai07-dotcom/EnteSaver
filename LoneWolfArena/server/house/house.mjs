#!/usr/bin/env node
// THE OPERATOR'S TOOL for a match host on a rented machine (HOUSE.txt in this folder):
//
//   node house/house.mjs keys <private file> <public file>      a new operator: once, before the first machine
//   node house/house.mjs mine                                   is the private file here the other half of operator.txt?
//   node house/house.mjs text --host <name> --api <https address> --commit <hash> --operator <public file>
//                             [--name h1] [--cores N] [--free-gb N] [--hours N] [--mail <address>]
//                             [--orders <address>] [--reserve <address>] [--repo <address>]
//                                                                the start text, for the field "user data"
//   node house/house.mjs paste --api <https address> --commit <hash> [--host <name>] [--name g1] [--cores 8|4|2]
//                                                                the one line for the browser shell (google.sh)
//   node house/house.mjs box <host>       opens the machine's keys, into a file for wa-api's secrets
//   node house/house.mjs line <text>      opens the line that GitHub's job has sealed for the operator (job.sh)
//   node house/house.mjs state <host>     how the machine is; ends with 1 when something is wrong
//   node house/house.mjs order <machine> <order> [--now] [--hours N] [--values <file>] [--out <file>]
//                                         writes and signs one order; it counts once it is published
//
//   the orders:  run <commit> | restart | join | host <name> | limits --values <file> | keys-gone | keys-again |
//                check | load [solo,squad,br] | stop
//
//   --keys <file>    the operator's private file (without it: house_operator.json in the folder .lonewolf of the
//                    home folder). It opens every machine's box and signs every order: never into the repository
//   --log            state: all of the last lines, not only the newest ten
//   --at <file>      box, state: a box that somebody saved, when this computer does not reach the host: it is the text a
//                    phone's browser shows at https://<host>/house/box, and it may be sent about
//
// It never prints a key. What it writes with keys in it is readable by its owner only, and it never overwrites
// an operator's file.
import { chmodSync, existsSync, mkdirSync, readFileSync, renameSync, writeFileSync } from 'node:fs';
import { homedir } from 'node:os';
import { dirname, join, relative } from 'node:path';
import { fileURLToPath } from 'node:url';
import { Stop, Usage, gitOf, started, wordsOf } from '../world/machine.mjs';
import { repoOf } from '../world/vps.mjs';
import { newPair, open, seal, sign, verify } from './seal.mjs';
import { FORMS, ORDERS_AT, operatorOf, orderOf, textOf } from './start.mjs';
import { long, look } from './state.mjs';

const HERE = dirname(fileURLToPath(import.meta.url));
const HOUR = 3600;
const FOLDER = join(homedir(), '.lonewolf');

function keep(file, text) {
  mkdirSync(dirname(file), { recursive: true, mode: 0o700 });
  writeFileSync(`${file}.part`, text, { mode: 0o600 });
  chmodSync(`${file}.part`, 0o600);
  renameSync(`${file}.part`, file);
}
const read = (file, what) => {
  try {
    return readFileSync(file, 'utf8');
  } catch (e) {
    throw new Stop(`${what} is not there: ${file} (${e.code})`);
  }
};
function operator(o) {
  const text = read(o.keys ?? join(FOLDER, 'house_operator.json'), 'the operator\'s private file');
  try {
    const k = JSON.parse(text);
    if (k.v === 1 && k.seal?.key && k.sign?.key) return k;
  } catch {
    // (what the parser says would show a piece of the file)
  }
  throw new Stop('the operator\'s private file does not read');
}
const machineFile = (o, name) => join(o.folder ?? FOLDER, `house-${name}.json`);

/** The box of a host: { box, sure: whether it came with the host's own certificate, saved: somebody saved it, who knows when }. */
async function boxOf(host, o, { plain = false } = {}) {
  if (!FORMS.HOST.test(host ?? '')) throw new Usage('which host? A name such as match.example.in');
  const boxIn = (text) => {
    try {
      const b = JSON.parse(text.replace(/\s+/g, '')); // (nothing in it has a space: what a chat breaks into lines is whole again)
      if (b.v === 1 && typeof b.name === 'string' && typeof b.state === 'string') return b;
    } catch {
      // (said here, in words)
    }
    throw new Stop('that is not the box of a match host');
  };
  const get = async (url) => {
    const r = await fetch(url, { signal: AbortSignal.timeout(20000), redirect: 'error', headers: { 'cache-control': 'no-cache' } });
    if (!r.ok) throw new Stop(`${host} answers ${r.status} for its box${r.status === 404 ? ': it is another machine, or it is not set up yet' : ''}`);
    return boxIn(await r.text());
  };
  if (o.at && !/^https?:/.test(o.at)) return { box: boxIn(read(o.at, 'the saved box')), sure: true, saved: true };
  try {
    return { box: await get(o.at ?? `https://${host}/house/box`), sure: true };
  } catch (e) {
    const why = e instanceof Stop ? e.message : `${host} does not answer with its certificate (${e.cause?.code ?? e.cause?.message ?? e.message})`;
    if (!plain || o.at) throw new Stop(why);
    const b = await get(`http://${host}/house/box`).catch(() => null);
    if (!b) throw new Stop(`${why}, and not without one either`);
    return { box: b, sure: false, why };
  }
}

const COMMANDS = {
  keys(o, say) {
    const [secret, open_] = o.words;
    if (!secret || !open_) throw new Usage('keys: where to? A private file and a public file');
    for (const f of [secret, open_]) if (existsSync(f)) throw new Stop(`${f} is there already: it is left as it is`);
    const k = { v: 1, seal: newPair('seal'), sign: newPair('sign') };
    keep(secret, `${JSON.stringify(k)}\n`);
    writeFileSync(open_, `# The operator's public keys: what a machine seals for him, and how it knows his orders (HOUSE.txt). Not secret.\nseal ${k.seal.pub}\nsign ${k.sign.pub}\n`);
    say(`WRITTEN     ${secret}: the private file. It alone opens the boxes and signs the orders. A second copy away from this computer`);
    say(`WRITTEN     ${open_}: the public one. It goes into the start text; for google.sh it has to be house/operator.txt of the commit`);
  },

  // A machine is made with the public half of the commit: without the other half here nobody could open its box or order it
  mine(o, say) {
    const k = operator(o);
    const { SEAL, SIGN } = operatorOf(read(o.operator ?? join(HERE, 'operator.txt'), 'the operator\'s public file'));
    let same = false;
    try {
      same = open(k.seal.key, 'mine', seal(SEAL, 'mine', 'yes')).toString() === 'yes' && verify(SIGN, 'mine', sign(k.sign.key, 'mine'));
    } catch {
      // (said here, in words)
    }
    if (!same) throw new Stop('the private file here is NOT the other half of operator.txt');
    say(`MINE        ${SEAL.slice(0, 8)}: this private file opens and orders what operator.txt makes`);
  },

  text(o, say, out) {
    const repo = o.repo ?? repoOf(o.git(['remote', 'get-url', 'origin']));
    let text;
    try {
      text = textOf({
        name: o.name ?? 'h1', host: o.host, api: o.api, repo, commit: o.commit, cores: o.cores, free: o['free-gb'], hours: o.hours, mail: o.mail, orders: o.orders, reserve: o.reserve,
        operator: read(o.operator ?? join(HERE, 'operator.txt'), 'the operator\'s public file'),
      });
    } catch (e) {
      throw e instanceof Stop ? e : new Usage(e.message);
    }
    out(text);
  },

  // The kit comes from git by the commit's hash, so what runs in the browser shell is what is in that commit
  paste(o, say, out) {
    const repo = o.repo ?? repoOf(o.git(['remote', 'get-url', 'origin']));
    const forms = { api: FORMS.API, commit: FORMS.COMMIT, host: FORMS.HOST, name: FORMS.NAME, cores: /^[248]$/ };
    for (const [k, form] of Object.entries(forms)) if (o[k] === undefined ? k === 'api' || k === 'commit' : !form.test(o[k])) throw new Usage(`paste: --${k} has not the form it should have`);
    const { SEAL, SIGN } = operatorOf(o.git(['show', `${o.commit}:LoneWolfArena/server/house/operator.txt`]));
    if (!SEAL || !SIGN) throw new Stop('that commit has no house/operator.txt as far as git here knows, and google.sh stops without it: house.mjs keys, then a commit of the public file');
    const more = ['cores', 'host', 'name'].filter((k) => o[k] !== undefined).map((k) => ` --${k} ${o[k]}`).join('');
    out(`cd "$(mktemp -d)" && git init -q && git remote add origin ${repo} && git fetch -q --depth 1 --filter=blob:none origin ${o.commit} && git checkout -q ${o.commit} -- LoneWolfArena/server/house && bash LoneWolfArena/server/house/google.sh up --api ${o.api}${more}\n`);
  },

  async box(o, say) {
    const { box } = await boxOf(o.words[0], o);
    if (!box.keys) throw new Stop('the keys are not in the box any more: the order keys-again puts them back for a day');
    const text = open(operator(o).seal.key, `keys of ${box.name}`, box.keys).toString();
    const key = (k, form = /^[0-9a-f]{64}$/) => {
      const v = new RegExp(`^${k}=(.*)$`, 'm').exec(text)?.[1] ?? '';
      if (!form.test(v)) throw new Stop(`the box opens, and ${k} in it has not its form`);
      return v;
    };
    const ticket = key('MATCH_TICKET_KEY'), server = key('MATCH_SERVER_KEY_NODE'), own = key('OWN', /^[A-Za-z0-9+/]{43}=$/);
    const file = machineFile(o, box.name), secrets = file.replace(/\.json$/, '.secrets.json');
    keep(file, `${JSON.stringify({ v: 1, name: box.name, host: o.words[0], ticket, server, own })}\n`);
    keep(secrets, `${JSON.stringify({ MATCH_TICKET_KEY_NODE: ticket, MATCH_SERVER_KEY_NODE: server })}\n`);
    say(`OPENED      the keys of ${box.name} are in two files that only you can read:`);
    say(`            ${file}: for the check from outside and for the order limits`);
    say(`            ${secrets}: for wa-api`);
    say(`NEXT        1 node house/check.mjs ${o.words[0]} --keys ${file}`);
    say('              a whole 1 v 1 of two simulated phones, before any player comes');
    say(`            2 the order join: node house/house.mjs order ${box.name} join, then published (HOUSE.txt, ORDERS)`);
    say('            3 once the state says that it is joined, in LoneWolfArena/server, logged in at the live account:');
    say(`              npx wrangler secret bulk ${secrets}`);
    say(`              and MATCH_NODE_URL = "https://${o.words[0]}" in [vars] of wrangler.toml, then npx wrangler deploy`);
    say('              (MATCH_TICKET_KEY_NODE is a key for this host alone: a wa-api that does not know the name yet signs');
    say('              with MATCH_TICKET_KEY for every host, and HOUSE.txt, JOINING, says what to do then)');
    say('            4 players are on it? The order keys-gone, and both files deleted');
  },

  line(o, say, out) {
    if (!o.words[0]) throw new Usage('line: which one? The text after SEALED in the log of the job');
    out(`${open(operator(o).seal.key, 'the line of the job', o.words[0]).toString().trim()}\n`);
  },

  async state(o, say) {
    const { box, sure, why, saved } = await boxOf(o.words[0], o, { plain: true });
    const s = JSON.parse(open(operator(o).seal.key, `state of ${box.name}`, box.state).toString());
    const old = Math.round(o.now() / 1000 - s.at);
    const rows = look(s, saved && old > 0 ? s.at * 1000 : o.now());
    if (saved && old > 180) rows[0] = ['look', 'age', `so it was at ${new Date(s.at * 1000).toISOString().slice(0, 16).replace('T', ' ')} UTC, ${long(old)} ago. Was the page opened more than three minutes after that? Then the machine has stopped saying how it is`];
    if (!sure) rows.unshift(['bad', 'certificate', `${why}. What follows came without one: nothing proves that it is our machine`]);
    const sign = { ok: '  ok  ', look: ' LOOK ', bad: 'WRONG ' };
    say(`${box.name} at ${o.words[0]}`);
    for (const [level, what, words] of rows) say(`${sign[level]}${what.padEnd(13)}${words}`);
    const load = String(s.load ?? '').trim().split('\n').filter(Boolean);
    if (load.length) say(`THE LOAD TEST (${new Date(Number(load[0].split(' ')[0]) * 1000).toISOString().slice(0, 16).replace('T', ' ')} UTC)\n${load.slice(1).map((l) => `      ${l}`).join('\n')}`);
    const words = String(s.words ?? '').trim().split('\n').filter(Boolean);
    if (words.length) say(`THE LAST LINES${o.log ? '' : ' (all of them: --log)'}\n${words.slice(o.log ? 0 : -10).map((l) => `      ${l}`).join('\n')}`);
    const bad = rows.filter(([level]) => level === 'bad').length;
    say(bad ? `NOT WELL    ${bad} thing${bad === 1 ? '' : 's'} wrong` : 'WELL        nothing is wrong');
    return bad === 0;
  },

  order(o, say) {
    const [machine, ...words] = o.words;
    let what = words.join(' ');
    if (!machine || !what) throw new Usage('order: for which machine, and what?');
    if (what === 'limits') {
      const lines = read(o.values ?? '', 'the file with the values (--values)').split('\n').map((l) => l.trim()).filter((l) => l && !l.startsWith('#')).map((l) => {
        const [, k, v] = /^(MATCH_FULL_AT|ROOM_LIMITS|DUEL_GUN)=(.*)$/.exec(l) ?? [];
        if (k === 'MATCH_FULL_AT' && /^(?:3\d|[4-8]\d|9[0-5])$/.test(v)) return `${k}=${v}`;
        if (k === 'DUEL_GUN' && /^(?:pick|deal)$/.test(v)) return `${k}=${v}`;
        if (k === 'ROOM_LIMITS' && /^[A-Za-z0-9_":,.{}[\] -]*$/.test(v)) {
          try {
            if (JSON.parse(v)) return `${k}='${JSON.stringify(JSON.parse(v))}'`;
          } catch {
            // (said below, without the value)
          }
        }
        throw new Stop(`a line of the values has not its form${k ? `: ${k}` : ''}: MATCH_FULL_AT=<30 to 95>, DUEL_GUN=<pick or deal>, ROOM_LIMITS=<JSON on one line>`);
      });
      const m = JSON.parse(read(machineFile(o, machine), `the file of ${machine} (house.mjs box makes it)`));
      what = `limits ${seal(m.own, `limits of ${machine}`, lines.map((l) => `${l}\n`).join(''))}`;
    }
    const now = Math.floor(o.now() / 1000);
    let text;
    try {
      const hours = Number(o.hours ?? (o.now_ ? 1 : 24));
      if (!(hours > 0 && hours <= 24 * 14)) throw new Error('--hours: how long it counts, two weeks at most');
      text = orderOf({ machine, what, when: o.now_ ? 'now' : 'quiet', from: now - 120, until: now + Math.round(hours * HOUR), number: now }, operator(o).sign.key);
    } catch (e) {
      throw e instanceof Stop ? e : new Usage(e.message);
    }
    const file = o.out ?? join(HERE, 'orders', `${machine}.txt`);
    writeFileSync(file, text);
    say(`WRITTEN     ${file}`);
    say(`            ${what.slice(0, 60)}: ${o.now_ ? 'at once' : 'in the first moment without matches'}, until ${new Date((now + Number(o.hours ?? (o.now_ ? 1 : 24)) * HOUR) * 1000).toISOString().slice(0, 16).replace('T', ' ')} UTC`);
    say(`NEXT        published on the branch main as ${ORDERS_AT}/${machine}.txt it is done within minutes; the state says how it went`);
  },
};

export async function run(argv, { say = console.log, note = console.error, out = (t) => process.stdout.write(t), now = Date.now, git = gitOf } = {}) {
  try {
    const o = wordsOf(argv, ['now', 'log'], ['keys', 'host', 'api', 'commit', 'operator', 'name', 'cores', 'free-gb', 'mail', 'orders', 'reserve', 'repo', 'hours', 'values', 'out', 'at', 'folder']);
    if (!Object.hasOwn(COMMANDS, o.command ?? '')) throw new Usage(o.command ? `what is ${o.command}?` : 'what shall it do?');
    o.now_ = o.now;
    o.now = now;
    o.git = git;
    return (await COMMANDS[o.command](o, (line, aside) => (aside ? note(line) : say(line)), out)) === false ? 1 : 0;
  } catch (e) {
    if (e instanceof Usage) {
      note(`${e.message}\nusage: node house/house.mjs ${Object.keys(COMMANDS).join(' | ')} (the head of ${relative(process.cwd(), fileURLToPath(import.meta.url)) || 'the file'} says what each does)`);
      return 2;
    }
    if (!(e instanceof Stop) && !/^seal: /.test(e.message)) throw e;
    note(`STOPPED     ${e.message}`);
    return 1;
  }
}

await started(import.meta.url, run);
