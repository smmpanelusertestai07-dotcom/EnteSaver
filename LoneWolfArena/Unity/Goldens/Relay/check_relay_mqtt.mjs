// THE NODE CHECK of the Unity port (PLAN 7 kind 8), a whole session: every WebSocket message two phones of the C#
// Cloud sent (from_unity/relay_session.txt, written by CloudMqttSessionMaker with the golden TEST KEYS of ../Crypto:
// no account ever uses them), given in order to the relay's own code, imported by its path in this repository (no
// copy of it):
//   server/relay/src/hub.js        the Hub (makeHub): accept, webSocketMessage (its login, RATE_PER_S, the topic
//                                  rules, SUBACK / UNSUBACK / PINGRESP, the fan-out, the retained messages);
//   server/relay/src/mqtt.js       split (each message's packets, as the Hub reads them), okTopic (the topic cases);
//   server/relay/test/fakes.mjs    the relay's own stand-ins for the Durable Object runtime: FakeCtx (its storage on
//                                  node:sqlite), FakeSocket, makeHubFor;
//   server/src/util.js             sha256Hex (the account id the server's hello makes for a key).
// Not here, so stood in for: the relay's database (two accounts: the golden keys', their ids as the server's hello
// makes them, their public texts the key files after the TEST KEY line) and the relay's clock (Date.now: each
// message's time, as the session says).
// Run by node 22 from any folder, with no npm install and no network:
//   node LoneWolfArena/Unity/Goldens/Relay/check_relay_mqtt.mjs [<session in> <answers out>]
// (default: from_unity/relay_session.txt and from_unity/relay_session_node.txt beside this script; node:sqlite
// prints an ExperimentalWarning). It writes what the relay did and said (read by CloudMqttNodeTests), with the SHA-256
// of the session file's bytes it read (session_sha256: the tests hold the answers to the committed session with it),
// and prints a line a phone. Exit code: 0 every phone's link went as the relay's rules allow; 1 one did not, or a file
// is missing or malformed; 2 usage.
// WHEN THE RELAY CHANGES (hub.js, mqtt.js): run it again; when the C# MQTT layer changes: make the session again
// (CloudMqttSessionMaker, WA_MAKE_GOLDENS=relay), then run it; commit both files.
import { readFileSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { MAX_PAYLOAD, MAX_SUBS, RATE_PER_S } from '../../../server/relay/src/hub.js';
import { T, TOPIC_MAX, okTopic, split } from '../../../server/relay/src/mqtt.js';
import { FakeCtx, FakeSocket, makeHubFor } from '../../../server/relay/test/fakes.mjs';
import { sha256Hex } from '../../../server/src/util.js';

const TEST_KEY = 'TEST KEY FOR GOLDENS ONLY\n';
const here = dirname(fileURLToPath(import.meta.url));

const args = process.argv.slice(2);
if (args.length !== 0 && args.length !== 2) {
  console.error('usage: node check_relay_mqtt.mjs [<from_unity/relay_session.txt> <from_unity/relay_session_node.txt>]');
  process.exit(2);
}
const input = args[0] ?? join(here, 'from_unity', 'relay_session.txt');
const output = args[1] ?? join(here, 'from_unity', 'relay_session_node.txt');

// A golden key's public text: its file after the TEST KEY line.
function publicKey(n) {
  if (!/^[1-9][0-9]*$/.test(n)) throw new Error(`not a golden key number: ${n}`);
  const text = readFileSync(join(here, '..', 'Crypto', `key${n}_public.txt`), 'utf8');
  if (!text.startsWith(TEST_KEY)) throw new Error(`key${n}_public.txt does not start with the TEST KEY line`);
  return text.slice(TEST_KEY.length);
}

// A line's fields (tab-separated name=value after the kind), those named required.
function fields(line, ...required) {
  const parts = line.split('\t');
  const f = { kind: parts[0] };
  for (const p of parts.slice(1)) {
    const at = p.indexOf('=');
    if (at < 1) throw new Error(`a field without '=': ${line}`);
    f[p.slice(0, at)] = p.slice(at + 1);
  }
  for (const name of required) {
    if (typeof f[name] !== 'string') throw new Error(`a ${f.kind} line without ${name}: ${line}`);
  }
  for (const name of ['hex', 'topic_hex']) {
    if (name in f && !/^(?:[0-9a-f]{2})*$/.test(f[name])) throw new Error(`${name} is not hex: ${line}`);
  }
  return f;
}

const bytes = (hex) => Uint8Array.from(Buffer.from(hex, 'hex'));
const hexOf = (b) => Buffer.from(b).toString('hex');

// The relay's database with the session's accounts, as D1 answers hub.js's login query (prepare, bind, first).
// Nothing else is asked of it in a session (the retention alarm is not run).
const accounts = (pks) => ({
  prepare: (sql) => {
    if (!sql.startsWith('SELECT pk FROM accounts WHERE id = ?1')) throw new Error(`a query the stand-in does not answer: ${sql}`);
    return { bind: (who) => ({ first: async () => (pks.has(who) ? { pk: pks.get(who) } : null) }) };
  },
});

async function run() {
  const phones = new Map();
  const msgs = [];
  const topics = [];
  const raw = readFileSync(input);
  const sessionSha256 = await sha256Hex(raw); // the session these answers are for, byte for byte
  for (const line of raw.toString('utf8').split('\n')) {
    if (line.startsWith('phone\t')) {
      const f = fields(line, 'name', 'key', 'id');
      if (phones.has(f.name)) throw new Error(`phone ${f.name} twice`);
      const pk = publicKey(f.key);
      const id = (await sha256Hex(pk)).slice(0, 32); // the account the server's hello made for this key (accounts.js)
      phones.set(f.name, {
        name: f.name, key: f.key, id: f.id, pk, idOk: id === f.id, ws: new FakeSocket(), accepted: false,
        messages: 0, closedAt: -1, afterClose: 0, sec: -1, n: 0, maxPerS: 0, read: true,
        connects: 0, subscribes: 0, unsubscribes: 0, publishes: 0, pingreqs: 0, disconnects: 0,
      });
    } else if (line.startsWith('msg\t')) {
      const f = fields(line, 'phone', 'at', 'hex');
      if (!/^[1-9][0-9]{0,15}$/.test(f.at)) throw new Error(`at is not a time: ${line}`);
      msgs.push(f);
    } else if (line.startsWith('topic\t')) {
      topics.push(fields(line, 'topic_hex'));
    }
  }
  if (phones.size === 0 || msgs.length === 0) throw new Error('no phone or no message in the session');
  const pks = new Map([...phones.values()].map((p) => [p.id, p.pk]));

  const realNow = Date.now;
  let clock = Number(msgs[0].at);
  Date.now = () => clock;
  try {
    const hub = await makeHubFor({ DB: accounts(pks) }, new FakeCtx());
    for (const m of msgs) {
      const p = phones.get(m.phone);
      if (!p) throw new Error(`a message of no phone: ${m.phone}`);
      const at = Number(m.at);
      if (at < clock) throw new Error(`the session goes back in time at phone ${p.name}'s message ${p.messages}`);
      clock = at;
      if (!p.accepted) {
        if (!hub.accept(p.ws, at)) throw new Error('the hub is full');
        p.accepted = true;
      }
      const msg = bytes(m.hex);
      const open = p.ws.closed === null;
      if (open) {
        // what the Hub reads of it, counted as the Hub counts (hub.js receive: its second, ++c.n a packet), up to a
        // DISCONNECT (the Hub closes the link there)
        const sec = Math.floor(at / 1000);
        if (sec !== p.sec) {
          p.sec = sec;
          p.n = 0;
        }
        const { packets, rest, bad } = split(msg, MAX_PAYLOAD + 512);
        if (bad || rest.length !== 0) throw new Error(`phone ${p.name}'s message ${p.messages} is not whole packets`);
        for (const k of packets) {
          if (!p.read) break;
          p.n++;
          if (k.type === T.CONNECT) p.connects++;
          else if (k.type === T.SUBSCRIBE) p.subscribes++;
          else if (k.type === T.UNSUBSCRIBE) p.unsubscribes++;
          else if (k.type === T.PUBLISH) p.publishes++;
          else if (k.type === T.PINGREQ) p.pingreqs++;
          else if (k.type === T.DISCONNECT) {
            p.disconnects++;
            p.read = false;
          }
        }
        p.maxPerS = Math.max(p.maxPerS, p.n);
      } else {
        p.afterClose++;
      }
      await hub.webSocketMessage(p.ws, msg);
      const c = hub.conns.get(p.ws);
      if (c && c.n !== p.n) throw new Error(`the Hub counted ${c.n} packets in phone ${p.name}'s second, this script ${p.n}`);
      if (open && p.ws.closed !== null) p.closedAt = p.messages;
      p.messages++;
    }
    const kept = hub.ctx.storage.sql.exec('SELECT topic, payload FROM retained ORDER BY topic').toArray();
    return { phones: [...phones.values()], messages: msgs.length, topics, kept, sessionSha256 };
  } finally {
    Date.now = realNow;
  }
}

// What the relay sent a phone, counted: its CONNACK's code, SUBACKs (and the filters they refused), UNSUBACKs,
// PINGRESPs, PUBLISHes (and the retained ones), anything else.
function answers(p) {
  const a = { connack: -1, subacks: 0, refused_filters: 0, unsubacks: 0, pingresps: 0, publishes_in: 0, retained_in: 0, other_in: 0 };
  for (const out of p.ws.out) {
    const { packets, rest, bad } = split(out);
    if (bad || rest.length !== 0) throw new Error(`the relay sent phone ${p.name} a message that is not whole packets`);
    for (const k of packets) {
      if (k.type === T.CONNACK) {
        if (a.connack === -1) a.connack = k.body.length >= 2 ? k.body[1] : 255;
      } else if (k.type === T.SUBACK) {
        a.subacks++;
        a.refused_filters += [...k.body.subarray(2)].filter((code) => code !== 0).length;
      } else if (k.type === T.UNSUBACK) a.unsubacks++;
      else if (k.type === T.PINGRESP) a.pingresps++;
      else if (k.type === T.PUBLISH) {
        a.publishes_in++;
        if ((k.flags & 1) === 1) a.retained_in++;
      } else a.other_in++;
    }
  }
  return a;
}

const dec = new TextDecoder('utf-8', { fatal: true });

let r;
const out = [
  '# THE NODE CHECK of the Unity port (PLAN 7 kind 8), a whole session: what the relay\'s own code did with every',
  '# WebSocket message of from_unity/relay_session.txt (two phones of the C# Cloud), given in order to hub.js\'s Hub on',
  '# the relay\'s test stand-ins (server/relay/test/fakes.mjs) with Date.now at each message\'s time and the golden keys',
  `# as the accounts, and what mqtt.js okTopic says of the topic cases; made by check_relay_mqtt.mjs (node ${process.versions.node}).`,
  '# session  messages  phones  rate_per_s  max_subs  topic_max (hub.js, mqtt.js)  session_sha256 (of the session',
  '#          file\'s bytes as this script read them)',
  '# phone    name  key  id  id_ok (the account the server\'s hello makes for the key)  messages  closed_at (its message',
  '#          the relay closed the link at, -1 none)  after_close (messages after it)  connects  subscribes',
  '#          unsubscribes  publishes  pingreqs  disconnects (the packets the relay read, up to a DISCONNECT)',
  '#          max_per_s (its busiest second, as the Hub counts: RATE_PER_S)  rate_per_s  connack (-1 none)  subacks',
  '#          refused_filters  unsubacks  pingresps  publishes_in  retained_in  other_in (what the relay sent it)  ok',
  '# sent     phone  hex (one WebSocket message the relay sent the phone, in order)',
  '# kept     topic_hex  payload_hex (the retained messages the relay holds at the end)',
  '# topic    topic_hex  ok  ok_filter (mqtt.js okTopic of the topic, as a topic and as a filter)',
];
const head = out.length;
let bad = 0;
try {
  r = await run();
  out.push(`session\tmessages=${r.messages}\tphones=${r.phones.length}\trate_per_s=${RATE_PER_S}\tmax_subs=${MAX_SUBS}\ttopic_max=${TOPIC_MAX}`
    + `\tsession_sha256=${r.sessionSha256}`);
  for (const p of r.phones) {
    const a = answers(p);
    const f = {
      name: p.name, key: p.key, id: p.id, id_ok: p.idOk, messages: p.messages, closed_at: p.closedAt, after_close: p.afterClose,
      connects: p.connects, subscribes: p.subscribes, unsubscribes: p.unsubscribes, publishes: p.publishes, pingreqs: p.pingreqs,
      disconnects: p.disconnects, max_per_s: p.maxPerS, rate_per_s: RATE_PER_S, ...a,
    };
    f.ok = f.id_ok && f.connects === 1 && f.connack === 0 && f.subacks === f.subscribes && f.refused_filters === 0
      && f.unsubacks === f.unsubscribes && f.pingresps === f.pingreqs && f.max_per_s <= RATE_PER_S && f.after_close === 0
      && f.other_in === 0 && (f.disconnects === 0 ? f.closed_at === -1 : f.closed_at === f.messages - 1);
    bad += f.ok ? 0 : 1;
    out.push('phone\t' + Object.entries(f).map(([k, v]) => `${k}=${v}`).join('\t'));
  }
  for (const p of r.phones) for (const m of p.ws.out) out.push(`sent\tphone=${p.name}\thex=${hexOf(m)}`);
  for (const k of r.kept) out.push(`kept\ttopic_hex=${hexOf(Buffer.from(k.topic, 'utf8'))}\tpayload_hex=${hexOf(k.payload)}`);
  for (const t of r.topics) {
    const text = dec.decode(bytes(t.topic_hex));
    out.push(`topic\ttopic_hex=${t.topic_hex}\tok=${okTopic(text)}\tok_filter=${okTopic(text, true)}`);
  }
} catch (e) {
  console.error(`check_relay_mqtt: ${e.message}`);
  process.exit(1);
}
writeFileSync(output, out.join('\n') + '\n');
console.log(out.slice(head).filter((l) => l.startsWith('session\t') || l.startsWith('phone\t')).join('\n'));
console.log(`check_relay_mqtt: ${r.phones.length - bad} of ${r.phones.length} phones' links went as the relay's rules allow`);
process.exit(bad === 0 ? 0 : 1);
