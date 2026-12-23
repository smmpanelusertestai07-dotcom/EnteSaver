#!/usr/bin/env node
// A LOOK AT THE LIVE GAME'S MATCH HOST AT CLOUDFLARE (wa-match; ../DEPLOY_MATCH_CF.txt), from outside:
//
//   node world/look_match_cf.mjs https://<its address>
//
// It sees what anybody may see: that only what has to be open is open, and whether this host plays. With the host's
// own key in the environment (MATCH_SERVER_KEY_CF) it also says how many rooms go on and how many each day had, where
// they stand, whether there is room for one more, and that a phone's line opens. To give it the key for this one
// window, without its being shown or kept:
//
//   read -rs MATCH_SERVER_KEY_CF; export MATCH_SERVER_KEY_CF
//
// Each line begins with ok, with BAD, or with nothing (only to know). Exit 0: all is well; 1: something is BAD; 2: that
// is no address. It changes nothing: no match, no account, no seat, nothing written (the very first call that a new
// host gets makes its matchmaker, as anybody's would). About 20 requests; the key is never printed.
import { randomBytes } from 'node:crypto';
import http from 'node:http';
import https from 'node:https';
import { COUNT_PATH } from '../match/src/cf/guard.js';
import { NEAR_INDIA } from '../match/src/cf/place.js';
import { KICK } from '../match/src/core/codec.js';
import { MM_PATH } from '../match/src/host/mm.js';
import { ROOM_PASS_LEN, passedRoom, signHeaders } from '../match/src/host/sign.js';
import { started } from './machine.mjs';

const ANSWER_MS = 15000;
const AGENT = 'wolf-arena-look/1';                  // (Cloudflare turns away callers that look like nobody)
const TRIPS = 9;
const DAYS = 7;
const MODES = { 2: '1 v 1', 4: '2 v 2', 8: '4 v 4' };

/** An address of a match host: {base, port, secure}; null for anything else (plain http: this machine only). */
export function addressOf(text) {
  const m = /^(?:(https):\/\/[a-z0-9-]+(?:\.[a-z0-9-]+)+|http:\/\/127\.0\.0\.1)(?::(\d{1,5}))?\/?$/.exec(text ?? '');
  return m && { base: m[0].replace(/\/$/, ''), secure: m[1] === 'https' };
}

const many = (n, one, more) => `${n} ${n === 1 ? one : more}`;
const median = (list) => list.sort((a, b) => a - b)[list.length >> 1];
const jsonOf = (text) => {
  try {
    return JSON.parse(text) ?? {};
  } catch {
    return {};
  }
};

/**
 * A phone's line as the app opens it (it does not say what it is: no User-Agent), and the first thing that ends it:
 * {status} of a refusal, or {open: ms until it stood, code: of the Close that came (0: none)}.
 */
function line(at, path) {
  return new Promise((ok, no) => {
    const lib = at.secure ? https : http;
    const t0 = performance.now();
    const req = lib.request(`${at.base}${path}`, {
      agent: new lib.Agent({ proxyEnv: process.env }),
      timeout: ANSWER_MS,
      headers: { connection: 'Upgrade', upgrade: 'websocket', 'sec-websocket-version': '13', 'sec-websocket-key': randomBytes(16).toString('base64') },
    });
    req.on('timeout', () => req.destroy(new Error('no answer')));
    req.on('error', no);
    req.on('response', (res) => (res.resume(), ok({ status: res.statusCode })));
    req.on('upgrade', (res, sock, head) => {
      const open = performance.now() - t0;
      let got = head;
      const end = (code) => {
        clearTimeout(late);
        sock.destroy();
        ok({ status: 101, open, code });
      };
      const late = setTimeout(end, ANSWER_MS, 0);
      const read = () => {
        for (;;) {                                  // (a server's short messages: their kind, their length, what they say)
          if (got.length < 2 || got[1] > 125 || got.length < 2 + got[1]) return;
          if ((got[0] & 15) === 8) return end(got[1] >= 2 ? got.readUInt16BE(2) : 0);
          got = got.subarray(2 + got[1]);
        }
      };
      sock.on('data', (d) => { got = Buffer.concat([got, d]); read(); });
      sock.on('error', () => end(0));
      sock.on('close', () => end(0));
      read();
    });
    req.end();
  });
}

/**
 * Looks at the host at this address (addressOf) and says what it sees, a line each: how many are BAD. key: the host's own;
 * proxied: a proxy stands between (it may carry no line).
 */
export async function look(address, { key = '', say = console.log, proxied = false } = {}) {
  const at = addressOf(address);
  let bad = 0;
  const know = (text) => say(`     ${text}`);
  const tell = (good, text) => {
    if (!good) bad++;
    say(`${good ? 'ok  ' : 'BAD '} ${text}`);
    return good;
  };
  const ask = async (method, path, { headers = {}, body } = {}) => {
    const res = await fetch(at.base + path, { method, redirect: 'manual', headers: { 'user-agent': AGENT, ...headers }, body, signal: AbortSignal.timeout(ANSWER_MS) });
    return { status: res.status, ray: res.headers.get('cf-ray') ?? '', said: jsonOf(await res.text()) };
  };

  // what anybody sees
  let first;
  try {
    first = await ask('GET', '/');
  } catch (e) {
    tell(false, `no answer from there (${e.cause?.code ?? e.name})`);
    return bad;
  }
  const trips = [];
  for (let i = 0; i < TRIPS; i++) {
    const t0 = performance.now();
    await ask('GET', '/');
    trips.push(performance.now() - t0);
  }
  tell(first.status === 404, `the address by itself shows nothing (HTTP ${first.status})`);
  const room = `look-${randomBytes(8).toString('hex')}`;
  const bare = await ask('GET', `/v1/match/${room}`);
  const wrong = await ask('GET', `/v1/match/${room}_${'A'.repeat(ROOM_PASS_LEN)}`);
  tell(bare.status === 404 && wrong.status === 404, `a room's address without its pass, or with a wrong one, leads nowhere (HTTP ${bare.status}, ${wrong.status})`);
  const count = await ask('GET', COUNT_PATH);
  const asked = await ask('POST', MM_PATH, { headers: { 'content-type': 'application/json' }, body: '{}' });
  if (count.status === 503) tell(false, 'this host does not play: it has no key of its own (MATCH_SERVER_KEY_CF)');
  else if (asked.status === 503) tell(false, 'this host does not play: it lacks the key of the tickets (MATCH_TICKET_KEY), or the setting room_pass is off');
  else tell(asked.status === 401 && count.status === 401, asked.status === 401 && count.status === 401
    ? 'this host plays, and hears only who signs with its key (HTTP 401)'
    : `an ask that nobody signed is not refused as it should be (HTTP ${asked.status}, ${count.status})`);
  const city = /-([A-Z]{3})$/.exec(first.ray)?.[1];
  know(`from this computer to Cloudflare${city ? ` (${city})` : ''}: ${Math.round(median(trips))} ms there and back`);
  if (!key) {
    know('with the key MATCH_SERVER_KEY_CF in the environment: the rooms, where they stand, and a phone\'s line too');
    return bad;
  }

  // what only the key's holder sees
  const { status, said } = await ask('GET', COUNT_PATH, { headers: await signHeaders(key, 'GET', COUNT_PATH, new Uint8Array(0), Date.now()) ?? {} });
  if (status !== 200 || said.ok !== true) {
    tell(false, status === 401 ? 'the key here is not this host\'s (or this computer\'s clock is more than a minute off)' : `the count is not given (HTTP ${status})`);
    return bad;
  }
  if (said.off) tell(false, `this host does not play, for want of ${said.off}`);
  if (NEAR_INDIA.has(said.city)) tell(true, `the matchmaker, and with it the rooms, stands in ${said.city}`);
  else know(said.city ? `the matchmaker stands in ${said.city}: every phone in India has a longer way than to SIN` : 'where the matchmaker stands is not known: it looks again when it starts anew');
  const sum = (parts) => Object.values(parts).reduce((a, b) => a + b, 0);
  const today = sum(said.days[said.today] ?? {});
  know(`${many(said.now, 'room goes', 'rooms go')} on (at most ${said.at_once}); ${today} made today, ${said.today} in India (at most ${said.a_day}); ${many(sum(said.waiting), 'player waits', 'players wait')}`);
  for (const [day, sizes] of Object.entries(said.days).slice(-DAYS)) {
    know(`  ${day}  ${many(sum(sizes), 'room', 'rooms')} (${Object.entries(sizes).map(([n, rooms]) => `${MODES[n] ?? `${n} players`}: ${rooms}`).join(', ')})`);
  }
  if (said.now >= said.at_once) tell(false, `no new room until one is over: ${said.at_once} at once (the setting match_cf_rooms)`);
  if (today >= said.a_day) tell(false, `no new room until tomorrow in India: ${said.a_day} a day (the setting match_cf_day)`);
  if (proxied) {
    know('a phone\'s line was not tried: this network\'s proxy stands between');
    return bad;
  }
  try {
    // (a room that nobody ever made: its pass is right, so its object hears the phone, and says that this match is over)
    const { status: http101, open, code } = await line(at, `/v1/match/${await passedRoom(key, room)}`);
    const right = http101 === 101 && code === 4000 + KICK.ROOM_CLOSED;
    tell(right, right ? `a phone's line opens (${Math.round(open)} ms), and hears of a match that is over`
      : `a phone's line does not go as it should (HTTP ${http101}${http101 === 101 ? `, closed with ${code}` : ''})`);
  } catch (e) {
    tell(false, `a phone's line does not open (${e.code ?? e.message})`);
  }
  return bad;
}

await started(import.meta.url, async ([address, ...more]) => {
  if (more.length > 0 || !addressOf(address)) {
    console.error('look_match_cf: node world/look_match_cf.mjs https://<the address of the match host>');
    return 2;
  }
  const proxied = addressOf(address).secure && Boolean(process.env.HTTPS_PROXY ?? process.env.https_proxy);
  return (await look(address, { key: (process.env.MATCH_SERVER_KEY_CF ?? '').trim(), proxied })) > 0 ? 1 : 0;
});
