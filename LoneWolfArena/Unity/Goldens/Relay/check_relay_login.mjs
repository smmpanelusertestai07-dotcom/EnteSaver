// THE NODE CHECK of the Unity port (PLAN 7 kind 8): the relay logins the C# Cloud made (from_unity/relay_login.txt,
// written by CloudConnectionGoldenMaker with the golden TEST KEYS of ../Crypto: no account ever uses them) given to
// the relay's own code, imported by its path in this repository (no copy of it):
//   server/relay/src/mqtt.js  split, parseConnect: the WebSocket message and its CONNECT, as the relay reads them;
//   server/relay/src/hub.js   the Hub's login (makeHub): the user an account id, "<ms>.<signature>", the time
//                             within CLOCK_SLACK of the relay's clock, the account's key from the database, the
//                             signature over relayText;
//   server/relay/test/fakes.mjs  makeHubFor: a whole Hub on the relay's own stand-ins (its storage empty);
//   server/src/auth.js        importPk, verifySig; server/src/util.js sha256Hex, ID_RE (the hello's account id).
// Not here, so stood in for: the relay's database (one account: the golden key's, its id the server's hello makes,
// its public text the key's file after the TEST KEY line) and the relay's clock (the game's server's: the phone's
// clock + ServerOffset, as the CONNECT's time says; and the phone's own clock, 13 h off, which must be refused).
// Run by node 22 from any folder, with no npm install and no network:
//   node LoneWolfArena/Unity/Goldens/Relay/check_relay_login.mjs [<logins in> <answers out>]
// (default: from_unity/relay_login.txt and from_unity/relay_login_node.txt beside this script). It writes the
// answers, one line per login (read by CloudConnectionGoldenTests), and prints them. Exit code: 0 every login
// passes; 1 one does not, or a file is missing or malformed; 2 usage.
// WHEN THE RELAY'S LOGIN CHANGES (hub.js login, mqtt.js, auth.js): run it again; when the C# login changes: make the
// logins again (CloudConnectionGoldenMaker, WA_MAKE_GOLDENS=relay), then run it; commit both files.
import { readFileSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { CLOCK_SLACK, MAX_PAYLOAD, relayText } from '../../../server/relay/src/hub.js';
import { T, parseConnect, split } from '../../../server/relay/src/mqtt.js';
import { makeHubFor } from '../../../server/relay/test/fakes.mjs';
import { importPk, verifySig } from '../../../server/src/auth.js';
import { ID_RE, sha256Hex } from '../../../server/src/util.js';

const TEST_KEY = 'TEST KEY FOR GOLDENS ONLY\n';
const CLIENT_ID_RE = /^lw[0-9a-f]{20}$/;
const here = dirname(fileURLToPath(import.meta.url));

const args = process.argv.slice(2);
if (args.length !== 0 && args.length !== 2) {
  console.error('usage: node check_relay_login.mjs [<from_unity/relay_login.txt> <from_unity/relay_login_node.txt>]');
  process.exit(2);
}
const input = args[0] ?? join(here, 'from_unity', 'relay_login.txt');
const output = args[1] ?? join(here, 'from_unity', 'relay_login_node.txt');

// A golden key's public text: its file after the TEST KEY line.
function publicKey(n) {
  if (!/^[1-9][0-9]*$/.test(n)) throw new Error(`not a golden key number: ${n}`);
  const text = readFileSync(join(here, '..', 'Crypto', `key${n}_public.txt`), 'utf8');
  if (!text.startsWith(TEST_KEY)) throw new Error(`key${n}_public.txt does not start with the TEST KEY line`);
  return text.slice(TEST_KEY.length);
}

// A "login" line's fields (tab-separated name=value after the kind).
function fields(line) {
  const parts = line.split('\t');
  const f = { kind: parts[0] };
  for (const p of parts.slice(1)) {
    const at = p.indexOf('=');
    if (at < 1) throw new Error(`a field without '=': ${line}`);
    f[p.slice(0, at)] = p.slice(at + 1);
  }
  for (const name of ['key', 'user', 'phone_ms', 'offset_ms', 'ts', 'password', 'connect']) {
    if (typeof f[name] !== 'string') throw new Error(`a login without ${name}: ${line}`);
  }
  if (!/^(?:[0-9a-f]{2})+$/.test(f.connect)) throw new Error(`connect is not hex: ${line}`);
  return f;
}

// The relay's database with one account, as D1 answers hub.js's login query (prepare, bind, first).
const accounts = (id, pk) => ({
  prepare: () => ({ bind: (who) => ({ first: async () => (who === id ? { pk } : null) }) }),
});

// Whom a login lets in: the hub's answer is the account's id, or an object that has it (by its version).
const letIn = (login) => login?.id ?? login;

async function check(f) {
  const pk = publicKey(f.key);
  const id = (await sha256Hex(pk)).slice(0, 32); // the account the server's hello made for this key (accounts.js)
  const message = Uint8Array.from(Buffer.from(f.connect, 'hex'));
  const { packets, rest, bad } = split(message, MAX_PAYLOAD + 512);
  const one = !bad && rest.length === 0 && packets.length === 1 && packets[0].type === T.CONNECT && packets[0].flags === 0;
  const body = packets.length > 0 ? packets[0].body : new Uint8Array(0);
  const m = parseConnect(body);
  const pass = m ? m.pass : '';
  const dot = pass.indexOf('.');
  const tsText = dot >= 1 ? pass.slice(0, dot) : '';
  const sig = dot >= 1 ? pass.slice(dot + 1) : '';
  const ts = Number(tsText);
  const phone = Number(f.phone_ms);
  const server = phone + Number(f.offset_ms);
  const key = await importPk(pk);
  const relay = await makeHubFor({ DB: accounts(id, pk) });
  const a = {
    key: f.key,
    one_connect: one,
    parsed: m !== null && m.user === f.user && pass === f.password && tsText === f.ts && m.keepAlive === 0
      && CLIENT_ID_RE.test(m.clientId),
    user_ok: m !== null && ID_RE.test(m.user) && m.user === id,
    on_server_clock: ts === server,
    verified: key !== null && sig !== '' && (await verifySig(key, relayText(tsText), sig)),
    next_ts_verified: key !== null && sig !== '' && (await verifySig(key, relayText(String(ts + 1)), sig)),
    taken_at_server_time: one && letIn(await relay.login(body, server)) === id,
    refused_at_phone_time: one && (await relay.login(body, phone)) === null,
    connect_sha256: await sha256Hex(message),
  };
  a.ok = a.one_connect && a.parsed && a.user_ok && a.on_server_clock && a.verified && !a.next_ts_verified
    && a.taken_at_server_time && a.refused_at_phone_time;
  return a;
}

let logins;
try {
  logins = readFileSync(input, 'utf8').split('\n').filter((l) => l.startsWith('login\t')).map(fields);
} catch (e) {
  console.error(`check_relay_login: ${e.message}`);
  process.exit(1);
}
if (logins.length === 0) {
  console.error('check_relay_login: no login line in the input');
  process.exit(1);
}
const out = [
  '# THE NODE CHECK of the Unity port (PLAN 7 kind 8): what the relay\'s own code said of each login in',
  '# from_unity/relay_login.txt (server/relay/src/mqtt.js split and parseConnect, hub.js\'s Hub login with the golden',
  '# key as the account\'s stored key, auth.js verifySig over hub.js relayText, util.js sha256Hex and ID_RE), made by',
  `# check_relay_login.mjs (node ${process.versions.node}; the relay's CLOCK_SLACK ${CLOCK_SLACK} ms).`,
  '# login  key=<golden key n>  one_connect  parsed  user_ok  on_server_clock  verified  next_ts_verified',
  '#        taken_at_server_time  refused_at_phone_time  connect_sha256  ok',
];
const head = out.length;
let bad = 0;
for (const f of logins) {
  let a;
  try {
    a = await check(f);
  } catch (e) {
    console.error(`check_relay_login: key ${f.key}: ${e.message}`);
    process.exit(1);
  }
  bad += a.ok ? 0 : 1;
  out.push('login\t' + Object.entries(a).map(([k, v]) => `${k}=${v}`).join('\t'));
}
writeFileSync(output, out.join('\n') + '\n');
console.log(out.slice(head).join('\n'));
console.log(`check_relay_login: ${logins.length - bad} of ${logins.length} logins pass the relay's own checks`);
process.exit(bad === 0 ? 0 : 1);
