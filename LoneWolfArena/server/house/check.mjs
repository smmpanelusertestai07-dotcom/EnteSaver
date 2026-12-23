#!/usr/bin/env node
// THE CHECK of a match host (HOUSE.txt in this folder), as strangers and as two phones see it:
//
//   node house/check.mjs <host>                    from outside, with nothing in the hand: the certificate; every wrong way
//                                                  in gets the same empty 404; an ask that nobody signed 401; a socket
//                                                  without a ticket is shut; port 22 and others do not answer; the times
//   node house/check.mjs <host> --keys <file>      and one whole 1 v 1 of two simulated phones, with the machine's keys
//                                                  (the file that house.mjs box wrote), before the host is joined
//   ... --inside                                   the same match, on the machine itself: machine/lib.sh gives
//                                                  { host, ask, ticket, server } on the input, and nothing is printed of it
//
// The match is asked for as wa-api would ask, at /house/mm: that path is there only as long as the host is not joined
// (machine/lib.sh run_env), so no test match ever stands among real ones, and its result goes to nobody (nobody.mjs).
//
// Behind a proxy (HTTPS_PROXY) what a proxy does not carry is left out and said: sockets, ports, the host's own
// certificate. The machine plays the same match with itself at every start, and says in its state how that went.
//
// Exit 0: good. 1: something is not. 2: the command does not read.
import { randomBytes } from 'node:crypto';
import { readFileSync } from 'node:fs';
import http from 'node:http';
import https from 'node:https';
import net from 'node:net';
import tls from 'node:tls';
import { fileURLToPath } from 'node:url';
import { KICK, MODE, PROTO } from '../match/src/core/codec.js';
import { NUMBERS_V } from '../match/src/core/gen/weapons.js';
import { MM_PATH } from '../match/src/host/mm.js';
import { signedJson } from '../match/src/host/sign.js';
import { signTicket } from '../match/src/host/ticket.js';
import { Player, playMatch, spread } from '../world/check.mjs';

const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const ms1 = (x) => `${Math.round(x)} ms`;
export const ASK = '/house/mm';
/** Ports that some service or other listens at: none of them may answer. */
export const SHUT = [21, 22, 23, 25, 53, 111, 2375, 2376, 3000, 3306, 3389, 5432, 6379, 8080, 8090, 8443, 9000, 9100];

/** One request on a connection of its own: { status, headers, body, ms }. base: https://<host>. */
function get(base, path, { method = 'GET', headers = {}, body, proxied = false } = {}) {
  const u = new URL(path, base);
  const lib = u.protocol === 'https:' ? https : http;
  const from = performance.now();
  return new Promise((ok, no) => {
    const req = lib.request(u, { method, headers, timeout: 15000, agent: new lib.Agent({ keepAlive: false, proxyEnv: proxied ? process.env : undefined }) }, (res) => {
      const parts = [];
      res.on('data', (d) => parts.push(d)).on('error', no).on('end', () => ok({ status: res.statusCode, headers: res.headers, body: Buffer.concat(parts), ms: performance.now() - from }));
    });
    req.on('upgrade', (res, socket) => {
      socket.destroy();
      ok({ status: res.statusCode, headers: res.headers, body: Buffer.alloc(0), ms: performance.now() - from });
    });
    req.on('timeout', () => req.destroy(new Error('no answer in 15 s'))).on('error', no).end(body);
  });
}
const UPGRADE = () => ({ connection: 'Upgrade', upgrade: 'websocket', 'sec-websocket-version': '13', 'sec-websocket-key': randomBytes(16).toString('base64') });
const why = (e) => e.cause?.code ?? e.code ?? e.message;

/** Whether a port takes a connection: 'open', or how it does not. */
const knock = (host, port, ms = 4000) => new Promise((done) => {
  const s = net.connect({ host, port });
  const end = (how) => {
    s.destroy();
    done(how);
  };
  s.setTimeout(ms, () => end('no answer')).on('connect', () => end('open')).on('error', (e) => end(e.code));
});

/** The certificate a caller gets: { days, by }. */
const certificate = (host) => new Promise((ok, no) => {
  const s = tls.connect({ host, port: 443, servername: host, timeout: 15000 }, () => {
    const c = s.getPeerCertificate();
    s.destroy();
    ok({ days: Math.floor((Date.parse(c.valid_to) - Date.now()) / 86400000), by: c.issuer?.O ?? '?' });
  });
  s.on('timeout', () => s.destroy(new Error('no answer in 15 s'))).on('error', no);
});

/** The wrong ways in: [what, method, path, headers]; each gets the front's empty 404. */
export const WRONG = [
  ['the root', 'GET', '/'], ['a path of nobody', 'GET', '/robots.txt'], ['the box\'s folder', 'GET', '/house/'], ['more than the box', 'GET', '/house/box/'], ['a box with POST', 'POST', '/house/box'],
  ['around the box', 'GET', '/house/..%2fbox'], ['the matchmaker with GET', 'GET', MM_PATH], ['the state of the match server', 'GET', '/state'], ['a match without a socket', 'GET', '/v1/match/x'],
  ['a match, half an upgrade', 'GET', '/v1/match/x', { connection: 'Upgrade', upgrade: 'websocket' }], ['a match with a long name', 'GET', `/v1/match/${'x'.repeat(65)}`, UPGRADE()], ['wa-api\'s own paths', 'POST', '/v1/hello'],
];

/** What a stranger finds. base: https://<host>; say(ok, what, words): one line. */
export async function doors(base, say, { proxied = false } = {}) {
  const host = new URL(base).hostname;
  const none = await get(base, '/nothing', { proxied }).catch((e) => e);
  if (!say(none.status === 404 && none.body.length === 0, 'the front answers', none.status ? `HTTP ${none.status}` : why(none))) return;
  const own = (r) => JSON.stringify(Object.entries(r.headers).filter(([k]) => k !== 'date' && k !== 'connection').sort());
  const other = [];
  for (const [what, method, path, headers] of WRONG) {
    const r = await get(base, path, { method, headers, proxied, body: method === 'POST' ? '{}' : undefined }).catch((e) => ({ status: why(e) }));
    if (r.status !== 404 || r.body.length || own(r) !== own(none)) other.push(`${what}: ${r.status}`);
  }
  say(other.length === 0, 'every wrong way in is the same empty 404', other.join(', ') || `${WRONG.length} tried`);
  say(!('server' in none.headers) && !('via' in none.headers), 'no answer says what gave it');
  const asks = await Promise.all([MM_PATH, ASK].map((p) => get(base, p, { method: 'POST', body: '{}', headers: { 'content-type': 'application/json' }, proxied }).catch((e) => ({ status: why(e) }))));
  say(asks.filter((r) => r.status === 401).length === 1 && asks.filter((r) => r.status === 404).length === 1, 'an ask that nobody signed is refused', `HTTP ${asks[0].status} at wa-api's path, ${asks[1].status} at the check's: ${asks[0].status === 401 ? 'this host is joined' : 'not joined yet'}`);
  const box = await get(base, '/house/box', { proxied }).catch((e) => ({ status: why(e) }));
  say(box.status === 200 && /^\{"v":1,"name":"[a-z0-9-]+","at":\d+,"keys":(null|"[A-Za-z0-9+/=]+"),"state":"[A-Za-z0-9+/=]+"\}\n$/.test(box.body), 'the box is there, and all in it is sealed', `HTTP ${box.status}`);
  const times = [];
  for (let i = 0; i < 9; i++) times.push((await get(base, '/nothing', { proxied }).catch(() => ({ ms: NaN }))).ms);
  say(times.every(Number.isFinite), 'the time of an answer, with its connection', `${ms1(spread(times).p50)} in the middle, ${ms1(Math.max(...times))} the longest`);
  if (proxied) {
    say(null, 'the certificate, a socket without a ticket, the other ports', 'this network\'s proxy is in between');
    return;
  }
  if (base.startsWith('https:')) {
    const c = await certificate(host).catch((e) => e);
    say(c.days >= 7, 'the certificate', c.days === undefined ? why(c) : `${c.days} days left, from ${c.by}`);
    const http1 = await get(`http://${host}`, '/', {}).catch((e) => ({ status: why(e) }));
    say(http1.status === 404 && http1.body.length === 0 && !('location' in http1.headers), 'port 80 opens nothing', `HTTP ${http1.status}`);
    const open = (await Promise.all(SHUT.map(async (p) => [p, await knock(host, p)]))).filter(([, how]) => how === 'open').map(([p]) => p);
    say(open.length === 0, 'no other port answers', open.join(', ') || `${SHUT.length} tried`);
  }
  const p = await stranger(base, 'x', 'no-ticket');
  say(p !== null, 'a socket without a ticket is shut', p ?? 'IT STAYS OPEN');
}

/** A socket with a ticket that is none: how it is shut (null: it is not). */
async function stranger(base, room, ticket) {
  const p = new Player({ url: `${base.replace(/^http/, 'ws')}/v1/match/${room}`, ticket, slot: 0, seed: 9 });
  try {
    await p.open();
    p.hello();
    for (let i = 0; i < 400 && p.kick === null && p.code === null; i++) await sleep(25);
    return p.kick !== null ? `kick ${p.kick}` : p.code !== null ? `closed, ${p.code}` : null;
  } catch (e) {
    return why(e);
  } finally {
    p.close();
  }
}

/**
 * One whole 1 v 1, asked for as wa-api asks. keys: { ticket, server }: what the machine made. patience: so long (ms) it asks
 * again while the match server says that it is full: it says so for ten seconds and more after its ticks came late, and on
 * a machine that has only just started they do.
 */
export async function fight(base, keys, say, { ask = ASK, seconds = 12, patience = 90000 } = {}) {
  const who = [0, 1].map((i) => ({ account: randomBytes(16).toString('hex'), name: `CHECK ${i}`, outfit: 'night', q: `check-${randomBytes(6).toString('hex')}` }));
  const call = async (v) => {
    const s = await signedJson(keys.server, 'POST', MM_PATH, v, Date.now());
    const r = await get(base, ask, { method: 'POST', headers: s.headers, body: Buffer.from(s.body) });
    return { status: r.status, ...(r.body.length ? JSON.parse(r.body) : {}) };
  };
  const seats = [null, null];
  let full = 0, waited = 0;
  try {
    for (let end = Date.now() + 30000; Date.now() < end && !(seats[0] && seats[1]); await sleep(500)) {
      for (const i of [0, 1]) {
        if (seats[i]) continue;
        const last = await call({ ...who[i], mode: MODE.SOLO, proto: PROTO, numbers: NUMBERS_V });
        if (last.status === 404) return say(false, 'two seats in one room', 'this host is joined, players come here: no test match among them'), false;
        if (last.err === 'full') {
          full ||= Date.now();
          waited = Math.ceil((Date.now() - full) / 1000);
          if (Date.now() - full >= patience) throw new Error(`it takes no new room: full, for ${waited} s`);
          end = Date.now() + 30000;
        } else if (last.ok !== true) throw new Error(`the answer is ${last.status} ${last.err ?? ''}`);
        else if (last.room) seats[i] = last;
      }
    }
  } catch (e) {
    return say(false, 'two seats in one room', why(e)), false;
  }
  if (!say(seats[0] !== null && seats[1] !== null && seats[0].room === seats[1].room, 'two seats in one room', `${seats.map((s) => (s ? `slot ${s.slot}` : 'none')).join(', ')}${full ? `, after it said "full" for ${waited} s` : ''}`)) return false;
  const now = Date.now();
  const url = `${base.replace(/^http/, 'ws')}/v1/match/${seats[0].room}`;
  const of = (key, i) => signTicket(key, { ...who[i], room: seats[i].room, slot: seats[i].slot, team: seats[i].team, mode: seats[i].mode }, now);
  const wrong = await stranger(base, seats[0].room, await of(randomBytes(32).toString('hex'), 0));
  let fine = say(wrong === `kick ${KICK.BAD_TICKET}`, 'a ticket of another key is refused', wrong ?? 'IT GETS IN');
  const tickets = [await of(keys.ticket, 0), await of(keys.ticket, 1)];
  const m = await playMatch(seats.map((s, i) => ({ url, ticket: tickets[i], slot: s.slot, team: s.team })), seconds, 7).catch((e) => e);
  if (m instanceof Error) return say(false, 'both phones are in', why(m)), false;
  fine = say(m.joined && m.fight, 'both phones are in and fight', m.joined ? `${m.inputs} inputs, ${m.snaps} pictures of the match, ${m.missed} missing` : m.players.map((p) => `kick ${p.kick}`).join(', ')) && fine;
  if (!m.joined) return false;
  const [trip, tick] = [spread(m.trips), spread(m.ticks)];
  fine = say(trip.n > 0 && tick.p50 > 15 && tick.p50 < 19, 'the pace', `the way there and back ${ms1(trip.p50)}, 1 of 20 more than ${ms1(trip.p95)}; a tick ${tick.p50.toFixed(1)} ms (it should be 16.7)`) && fine;
  return say(m.result?.reason === 1 && m.result.winner === m.team, 'one leaves, the other wins', m.result ? `winner ${m.result.winner}, reason ${m.result.reason}` : 'no result') && fine;
}

/** argv, and the input for --inside; say: a line. Resolves to the exit code. */
export async function run(argv, { say = console.log, read = () => readFileSync(0, 'utf8'), env = process.env } = {}) {
  const words = argv.filter((a) => !a.startsWith('--'));
  const inside = argv.includes('--inside');
  const k = argv.indexOf('--keys');
  const file = k < 0 ? '' : words.splice(words.indexOf(argv[k + 1]), 1)[0];
  if ((inside ? words.length !== 0 : words.length !== 1) || (k >= 0 && !file) || argv.some((a) => a.startsWith('--') && a !== '--inside' && a !== '--keys')) {
    say('usage: node house/check.mjs <host> [--keys <file>]     (the head of the file says what it does)');
    return 2;
  }
  let bad = 0;
  const line = (ok, what, more = '') => {
    if (ok === false) bad += 1;
    say(`${ok === null ? 'LEFT OUT    ' : ok ? 'ok          ' : 'NOT OK      '}${what}${more ? `: ${more}` : ''}`);
    return ok;
  };
  const known = inside ? JSON.parse(read()) : file ? JSON.parse(readFileSync(file, 'utf8')) : null;
  const base = `https://${inside ? known.host : words[0]}`;
  const proxied = !inside && !!(env.HTTPS_PROXY ?? env.https_proxy);
  if (!inside) await doors(base, line, { proxied });
  if (known && proxied) line(null, 'the match', 'this network\'s proxy passes no socket: the machine\'s own match has it (house.mjs state)');
  else if (known) await fight(base, known, line);
  say(bad ? `NOT GOOD    ${bad} of it` : 'GOOD        all of it');
  return bad ? 1 : 0;
}

if (process.argv[1] === fileURLToPath(import.meta.url)) process.exitCode = await run(process.argv.slice(2));
