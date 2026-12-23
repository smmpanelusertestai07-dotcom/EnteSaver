#!/usr/bin/env node
// SCRIPTED PLAYERS FOR A TEST WORLD (server/world), so that two real phones can play a 4 V 4 with nobody else there.
//
//   node match/load/fill.mjs <file with the world's address> [--players <n>] [--aim weak|middle] [--again] [--room <code>]
//
// START, in LoneWolfArena/server, with Node 22.13 or newer. The file is the one the kit keeps the address in: world.url
// in the folder .lonewolf of the home folder. The players (6; --players 7 for one real phone) sign up as new accounts
// and search a 4 V 4 in the queue of quick matches, as phones do. Then the real phones search 4 V 4: once eight are
// there the match begins. --again: after it they search the next one, until stopped (without it the program ends with
// the match). --aim: how well they shoot, weak or middle (middle: about as the offline bots of the level NORMAL).
//   Who plays with whom: the four who search first are one side, the next four the other. So two phones that search
// after these players are on one side, a party of two as well. Against each other: one phone searches, then this program
// is started, then the other phone searches.
//   --room 123456: they go into the custom room with this code, as many as there is place for, and its owner starts it
// (two phones against each other, a room's own rules). A code is good for one match: --again does not go with it.
//
// STOP: Ctrl+C, or kill <its number>. They leave the queue, or the match (which goes on, or ends for want of players, as
// when real ones leave), and the program ends within some seconds. A second Ctrl+C ends it at once. When nobody came
// for two hours it ends by itself.
//
// WHAT IT TAKES: six players use 2 to 4 % of one core while they play, next to nothing while they search, and 90 MB of
// memory (measured over a whole match, 23 Dec 2026). It has to be where a socket to the world opens: a computer with an
// open network, or the machine the world is on; behind a proxy that passes no sockets it says so before it searches.
//
// ONLY A TEST WORLD. It refuses the live game's servers by name, and every server that does not look like the kit's:
// an address with a gate, nothing at all without that gate, and money switched off. No server of the kit says in so many
// words that it is a test world, so somebody has to: the kit's own file world.json for this very address beside the
// file given (its tools leave it there), or an empty file next to it with the same name and .test at the end:
//   touch <file>.test
// It prints no address, no name, no code and no ticket; its players are called FILL 1, FILL 2 and so on.
import { randomBytes, randomInt } from 'node:crypto';
import { existsSync, readFileSync } from 'node:fs';
import { basename, dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { C as CT, KICK, MODE, NONE, PHASE, PROTO, S, decodeServer } from '../src/core/codec.js';
import { NUMBERS_V } from '../src/core/gen/weapons.js';
import { MM } from '../src/core/matchmaker.js';
import { GUN_MODE, MAPS, RESULT_REASON, RULE_FLAG } from '../src/core/rules.js';
import { Account, addressOf, wrongWays } from '../../world/check.mjs';
import { AIM, Brain, Field } from './fill_brain.mjs';
import { Phone, TICK_MS, mulberry32 } from './phones.mjs';

const TICKET = '/v1/match/ticket';                 // wa-api's route (server/src/match.js)
const ANSWER_MS = 15000;                           // one answer's time at most
const PUMP_MS = 8;                                 // how often the phones look at their clock
const AGAIN_MAX_MS = 30000;                        // an ask that failed is made again after a wait that doubles up to this
const SIGN_UP_TRIES = 5;                           // a new account is asked for so many times at most
const LONELY_MS = 2 * 3600 * 1000;                 // no match for so long: the end
const PEOPLE = 8;                                  // of a 4 V 4

/** Why it does not play there, or cannot go on: a sentence without the address in it. */
export class Refused extends Error {}

/** Whether an ask that failed is made again (the app's MatchSearch): no answer at all, or one that says "not now". */
const passes = (r) => r.status === undefined || r.status === 429 || r.status >= 500;

/** What stopped a call, in a word (never the address, which Node's own messages hold). */
function wordOf(e) {
  if (e instanceof Refused) return e.message;
  let word = '';
  for (let x = e; x; x = x.cause) if (typeof x.code === 'string') word = x.code;
  return word || e.name;
}

// ---------------------------------------------------------------- only a test world

/** Whether a host is one of the live game's by its name (wa-api, wa-match and so on: the wrangler.toml files), or anything else at Cloudflare that the kit does not make. */
export const isLiveName = (host) => /(^|\.)wa-[a-z0-9-]*\./.test(host) || (/\.(workers|pages)\.dev$/.test(host) && !/^wolf-world-front\.[a-z0-9-]+\.workers\.dev$/.test(host));

// Whether somebody says that this is a test world: the kit's world.json with this address, or a file made for it.
function isSaid(file, text, w) {
  if (text.trimStart().startsWith('{') || existsSync(`${file}.test`)) return true;
  try {
    return JSON.parse(readFileSync(join(dirname(file), 'world.json'), 'utf8')).url === w.url;
  } catch {
    return false;
  }
}

/** The test world whose address a file holds ({url, host, port, gate, tls}: check.mjs addressOf). Throws Refused unless it is one. */
export async function testWorld(file) {
  let text = '', w = null;
  try {
    text = readFileSync(file, 'utf8');
  } catch (e) {
    throw new Refused(`the file cannot be read (${e.code})`);
  }
  try {
    w = addressOf(text);
  } catch {
    throw new Refused('the file does not hold the address of a test world, https://<host>/<gate> (the gate: 24 to 40 of a-z 0-9)');
  }
  if (isLiveName(w.host)) throw new Refused('that is a server of the live game: scripted players play in a test world only');
  if (!isSaid(file, text, w)) {
    throw new Refused(`nothing says that this is a test world. If it is one, put an empty file next to its address, ${basename(file)}.test, and start again`);
  }
  const get = async (path) => {
    const res = await fetch(new URL(path, w.url), { redirect: 'manual', signal: AbortSignal.timeout(ANSWER_MS) });
    return { status: res.status, body: await res.text() };
  };
  let own, wrong;
  try {
    own = await get(`/${w.gate}/v1/status`);
    wrong = await Promise.all(wrongWays(w.gate).filter(([, method, path]) => method === 'GET' && path.endsWith('/v1/status')).map(([, , path]) => get(path)));
  } catch (e) {
    throw new Refused(`the world does not answer from here (${wordOf(e)})${process.env.HTTPS_PROXY ? ': a proxy is in between, start it where the network is open' : ''}`);
  }
  if (wrong.some((r) => r.status !== 404 || r.body !== '')) throw new Refused('this server answers without its gate, as no test world does');
  let says = null;
  try {
    says = JSON.parse(own.body);
  } catch {
    // (said below)
  }
  if (own.status !== 200 || says?.ok !== true) throw new Refused(`the world does not say how it is (HTTP ${own.status})`);
  if (says.test_mode !== false || ['buy', 'withdraw', 'gift', 'paid'].some((k) => says.cfg?.features?.[k] !== false)) {
    throw new Refused('this server has something about money switched on, as no test world does');
  }
  return w;
}

/** Whether a match's socket opens from here (a room nobody has: the server takes the socket and says so in it). Throws Refused. */
export function socketsOpen(w) {
  return new Promise((ok, no) => {
    const ws = new WebSocket(new URL('/v1/match/nobody', w.url.replace(/^http/, 'ws')));
    const end = (error) => {
      clearTimeout(late);
      ws.onopen = ws.onerror = null;               // (to close one that never opened is an error once more)
      ws.close();
      if (error) no(new Refused('a match\'s socket does not open from here: start it where the network is open, or on the machine of the world'));
      else ok();
    };
    const late = setTimeout(end, ANSWER_MS, true);
    ws.onopen = () => end(false);
    ws.onerror = () => end(true);
  });
}

// ---------------------------------------------------------------- one player's phone

/** The load test's honest phone, with somebody who plays on it (fill_brain.mjs). */
export class Filler extends Phone {
  /**
   * Besides the phone's (phones.mjs): fieldOf(map id) the match's Field, null for a map that is not known here; aim:
   * AIM.weak or AIM.middle; rand: its random source.
   */
  constructor({ fieldOf, aim, rand, ...phone }) {
    super({ ...phone, spots: 1 });
    Object.assign(this, { fieldOf, aim, brain: null, said: false, onRound: null, heardAt: 0 });
    this.luck = rand;
    this.over = new Promise((ok) => (this._end = ok));   // the match is over for it, or its line is
  }

  /** The line is of no use any more, whether its other end still says so or not. */
  giveUp() {
    this.close();
    this._end();
  }

  async open() {
    await super.open();
    const was = this.ws.onclose;
    this.ws.onclose = (e) => {
      was(e);
      this._end();
    };
  }

  _got(bytes, now) {
    super._got(bytes, now);
    this.heardAt = now;
    const type = bytes[0];
    if (type === S.WELCOME) {
      const w = this.welcome, field = this.fieldOf(w.map);
      if (!field) return this._end();
      this.brain = new Brain({
        field, aim: this.aim, rand: this.luck, team: w.team, maxHp: w.hp, zone: (w.ruleFlags & RULE_FLAG.ZONE) !== 0, mayPick: w.gunMode === GUN_MODE.pick,
      });
    } else if (this.brain && (type === S.SNAPSHOT || type === S.ROUND || type === S.ROSTER)) {
      const m = decodeServer(bytes);
      this.brain.heard(m);
      if (type !== S.ROUND) return;
      // (its loading is over at once; back in a match that has begun there is nothing to be ready for)
      if (m.phase === PHASE.LOBBY && !this.said) this.ready(), (this.said = true);
      this.onRound?.(m);
    } else if (type === S.RESULT || type === S.KICK) this._end();
  }

  pump(now) {
    if (!this.brain) return;
    // (the tick the last input of this call is stepped on: phones.mjs pump)
    this.due = Math.floor((now - this.off) / TICK_MS) + this.b + 2;
    super.pump(now);
    if (this.brain.pick === NONE) return;
    this.send({ type: CT.PICK, gun: this.brain.pick });
    this.brain.pick = NONE;
  }

  _tick() {
    return this.brain.tick(Math.max(0, this.lastSnap - 2 * this.welcome.snapEvery), Math.min(Math.max(this.due - this.lastSnap, 0), 20));
  }
}

// ---------------------------------------------------------------- all of them

export class Crew {
  /**
   * w: the world (testWorld); players: how many; aim: 'weak' or 'middle'; again: after a match the next one; room: a
   * custom room's code ('' the quick 4 V 4); say(line); seed: of what they do.
   */
  constructor(w, { players = 6, aim = 'middle', again = false, room = '', say = console.log, seed = randomInt(2 ** 31) } = {}) {
    Object.assign(this, { w, count: players, aim: AIM[aim], again: again && room === '', room, say, seed });
    this.players = [];
    this.playing = new Set();                      // the phones in a match
    this.matches = new Map();                      // a room's id -> what is known of its match
    this.stopping = false;
    this.asleep = new Set();                       // who rests now (a stop wakes them)
    this.told = new Map();
    this.pump = null;
  }

  /** Signs up, searches and plays; resolves when it is over or stopped. Throws Refused when it cannot go on. */
  async run() {
    for (let n = 1; n <= this.count && !this.stopping; n++) {
      const p = { n, account: new Account(this.w.url, `FILL ${n}`), rand: mulberry32(this.seed + 7919 * n), q: '' };
      await this._signUp(p);
      this.players.push(p);
    }
    this.moved = Date.now();
    if (!this.stopping) this.say(`${this.players.length} players have signed up`);
    let fault = null;
    await Promise.all(this.players.map((p) => this._life(p).catch((e) => {
      fault ??= e;
      return this.stop();
    })));
    clearInterval(this.pump);
    if (fault) throw fault;
  }

  /** Everybody leaves: the match, the room or the queue. run() resolves then. */
  stop() {
    if (this.stopping) return;
    this.stopping = true;
    this.say(this.playing.size ? `stopping: ${this.playing.size} players leave their match` : 'stopping');
    for (const f of this.playing) this._leave(f);
    for (const wake of this.asleep) wake();
  }

  // (the server closes the line of one who leaves; when it does not, the line is given up here)
  _leave(f) {
    f.leave();
    setTimeout(() => f.giveUp(), 3000);
  }

  _rest(ms) {
    if (this.stopping) return Promise.resolve();
    return new Promise((ok) => {
      const wake = () => {
        clearTimeout(t);
        this.asleep.delete(wake);
        ok();
      };
      const t = setTimeout(wake, ms);
      this.asleep.add(wake);
    });
  }

  // a line about something, when it has changed, or once in ten minutes
  _tell(what, line) {
    const last = this.told.get(what), now = Date.now();
    if (last && last.line === line && now - last.at < 600000) return;
    this.told.set(what, { line, at: now });
    this.say(line);
  }

  // ------------------------------------------------------------ the accounts server

  async _call(p, path, body) {
    try {
      return await p.account.call('POST', path, body);
    } catch (e) {
      return { ok: false, err: 'net', word: wordOf(e) };
    }
  }

  _hello(p) { return this._call(p, '/v1/hello', { pk: p.account.pk, name: p.account.name, ver: 'fill' }); }

  // (the same account again when its first answer was lost on the way)
  async _signUp(p) {
    for (let tries = 1, wait = 1000; !this.stopping; tries++, wait *= 2) {
      const r = await this._hello(p);
      if (r.ok) return;
      if (SORRY[r.err] || !passes(r) || tries === SIGN_UP_TRIES) throw new Refused(SORRY[r.err] ?? `player ${p.n} cannot sign up (${r.word ?? r.err})`);
      await this._rest(wait);
    }
  }

  async _life(p) {
    await this._rest(150 * p.n);                   // (one after the other, as people come)
    do {
      const seat = await this._seat(p);
      if (!seat) return;
      await this._play(p, seat);
      if (!this.again) return;
      await this._rest(3000 + 5000 * p.rand());
    } while (!this.stopping);
  }

  // (app: as the Unity app says it, so that they are looked for among the same players; maps: those of this copy of the
  // game, for a server that plays on a map only when everybody in the match has it; another one pays no heed to it)
  _askOf(p) {
    return { q: p.q, proto: PROTO, numbers: NUMBERS_V, app: 'unity', maps: Object.keys(MAPS).map(Number), ...(this.room ? { code: this.room } : { mode: MODE.SQUAD }) };
  }

  /** A seat, asked for as the app does (its MatchSearch): the same q every 2 s until there is one. null: stopped. */
  async _seat(p) {
    p.q = randomBytes(18).toString('base64url');
    let passing = MM.POLL_MS;
    for (;;) {
      if (this.stopping) {
        await this._call(p, TICKET, { leave: true });
        return null;
      }
      const r = await this._call(p, TICKET, this._askOf(p));
      if (r.ticket) return this._ours(p, r);
      if (r.ok && r.wait) {
        passing = MM.POLL_MS;
        if (p.n === 1) this._tell('wait', this.room ? `in the room: ${r.members?.length ?? 0} players; its owner starts it` : `searching a 4 V 4: ${r.waiting ?? 0} of ${PEOPLE} are there`);
        if (Date.now() - this.moved > LONELY_MS && !this.playing.size) throw new Refused('nobody came for two hours');
        await this._rest(Math.min(Math.max(r.retry_ms ?? 0, 500), AGAIN_MAX_MS));
      } else if (r.err === 'hello') {
        // (the world has been made anew: it knows nobody)
        await this._hello(p);
        await this._rest(passing);
      } else if (this.room && r.err === 'full') {
        this._tell('full', `player ${p.n} finds no place in the room any more`);
        return null;
      } else if (passes(r)) {
        this._tell('passing', `the server has no answer or no place just now (${r.word ?? r.err}): they go on asking`);
        await this._rest(passing);
        passing = Math.min(2 * passing, AGAIN_MAX_MS);
      } else throw new Refused(SORRY[r.status === 404 && r.err === 'not json' ? 'gone' : r.err] ?? `the server says no (${r.err})`);
    }
  }

  // a seat of this very world, or none at all
  async _ours(p, seat) {
    const to = new URL('/v1/match/', this.w.url.replace(/^http/, 'ws')).href;
    if (String(seat.url).startsWith(to)) return seat;
    await this._call(p, TICKET, { leave: true });
    throw new Refused('the seat leads to another server than this world\'s: nobody goes there');
  }

  // ------------------------------------------------------------ a match

  _matchOf(seat) {
    let m = this.matches.get(seat.room);
    if (!m) this.matches.set(seat.room, (m = { sides: [0, 0], players: 0, field: null, said: 0, began: Date.now(), cpu: process.cpuUsage(), over: false }));
    return m;
  }

  _fieldOf(m, map) {
    return MAPS[map] ? (m.field ??= new Field(MAPS[map])) : null;
  }

  async _play(p, seat) {
    const m = this._matchOf(seat);
    m.sides[seat.team]++;
    m.players++;
    this.moved = Date.now();
    try {
      await this._stay(p, seat, m);
    } finally {
      if (--m.players === 0) this.matches.delete(seat.room);
    }
  }

  async _stay(p, seat, m) {
    for (let tries = 0; ; tries++) {
      const f = new Filler({ url: seat.url, ticket: seat.ticket, slot: seat.slot, seed: 1, aim: this.aim, rand: p.rand, fieldOf: (map) => this._fieldOf(m, map) });
      f.onRound = (r) => this._round(m, r);
      if (await this._sit(f, m) || tries >= 8 || m.over) return;
      // the line broke: a fresh ticket for the same seat, and back
      await this._rest(1000 + 500 * tries);
      if (this.stopping) return void (await this._call(p, TICKET, { leave: true }));
      const again = await this._call(p, TICKET, this._askOf(p));
      if (again.ticket) seat = await this._ours(p, again);
      else if (again.ok) return void (await this._call(p, TICKET, { leave: true }));   // (the match is over: that ask was a search)
    }
  }

  /** Plays on a phone until the match is over for it (true), or its line broke (false). */
  async _sit(f, m) {
    try {
      await f.open();
    } catch {
      return false;
    }
    f.hello();
    for (const end = Date.now() + ANSWER_MS; !f.welcome && f.kick === null && f.code === null && Date.now() < end;) await new Promise((ok) => setTimeout(ok, 10));
    if (f.welcome && !f.brain) {
      f.leave();
      throw new Refused('this world has a map that is not in this copy of the game: start it from the world\'s own commit');
    }
    if (f.welcome) {
      this.playing.add(f);
      this.pump ??= setInterval(() => this._pump(), PUMP_MS);
      if (this.stopping) this._leave(f);
      await f.over;
      this.playing.delete(f);
      if (!this.playing.size) {
        clearInterval(this.pump);
        this.pump = null;
      }
    }
    if (f.result) {
      this._result(m, f.result);
      await this._rest(2000 + 2000 * f.luck());    // (the result on the screen, then off)
    } else if (f.kick !== null && f.kick !== KICK.LEFT && f.kick !== KICK.ROOM_CLOSED) this._tell('kick', `the server sent a player away (reason ${f.kick})`);
    f.close();
    return f.result !== null || f.kick !== null || this.stopping;
  }

  _pump() {
    const now = performance.now();
    for (const f of this.playing) {
      if (now - f.heardAt > ANSWER_MS) f.giveUp();   // (a line can die without a word)
      else f.pump(now);
    }
  }

  // ------------------------------------------------------------ what it says of a match

  _round(m, r) {
    if (r.phase !== PHASE.PREP || m.said === r.round) return;
    if (!m.said) this.say(`a match has begun: ${m.sides[0]} of these players on one side, ${m.sides[1]} on the other`);
    m.said = r.round;
    this.told.clear();                             // (what comes after it is news again)
    this.say(`  round ${r.round}, ${r.scores.join(' : ')}`);
  }

  _result(m, r) {
    if (m.over) return;
    m.over = true;
    if (this.stopping) return;
    this.moved = Date.now();
    const s = Math.round((Date.now() - m.began) / 1000), cpu = process.cpuUsage(m.cpu), share = ((cpu.user + cpu.system) / 10000 / Math.max(s, 1)).toFixed(1);
    const how = r.reason === RESULT_REASON.VOID ? 'was called off' : r.winner === NONE || r.winner > 1 ? 'ended in a draw' : `was won by the side with ${m.sides[r.winner]} of these players`;
    this.say(`the match ${how}, after ${Math.floor(s / 60)} min ${s % 60} s (this program took ${share} % of one core meanwhile)`);
  }
}

// what the server's refusals mean here
const SORRY = {
  version: 'the world runs another version of the game than this program: start it from the world\'s own commit',
  code: 'there is no room with this code (or its match has begun)',
  banned: 'the server has shut one of these players out',
  accounts: 'the world takes no more new accounts from here today',
  clock: 'the clock of this computer is wrong',
  gone: 'nothing answers at this address any more: the world has another one now',
};

// ---------------------------------------------------------------- the command

async function main() {
  const args = process.argv.slice(2), o = {};
  let file = '';
  const usage = (why) => {
    console.log(`${why}\nusage: node match/load/fill.mjs <file with the world's address> [--players <1 to 16>] [--aim weak|middle] [--again] [--room <6 digits>]`);
    process.exit(2);
  };
  for (let i = 0; i < args.length; i++) {
    const a = args[i];
    if (a === '--players') {
      o.players = /^\d{1,2}$/.test(args[++i] ?? '') ? Number(args[i]) : 0;
      if (o.players < 1 || o.players > 16) usage('--players needs a number from 1 to 16');
    } else if (a === '--aim') {
      o.aim = args[++i];
      if (!Object.hasOwn(AIM, o.aim ?? '')) usage(`--aim is ${Object.keys(AIM).join(' or ')}`);
    } else if (a === '--room') {
      o.room = args[++i] ?? '';
      if (!/^[1-9]\d{5}$/.test(o.room)) usage('--room needs the six digits of a custom room');
    } else if (a === '--again') o.again = true;
    else if (a.startsWith('--') || file) usage(`what is ${a.startsWith('--') ? a : 'the second file'}?`);
    else file = a;
  }
  if (!file) usage('which world?');
  if (/^(https?|wss?):/.test(file)) usage('the address stays out of the command: put it into a file');
  if (o.again && o.room) usage('a room\'s code is good for one match: --again does not go with --room');
  let crew = null, asked = 0;
  const stop = () => {
    if (++asked > 1 || !crew) process.exit(1);
    crew.stop();
  };
  for (const signal of ['SIGINT', 'SIGTERM', 'SIGHUP']) process.on(signal, stop);
  try {
    const w = await testWorld(file);
    await socketsOpen(w);
    crew = new Crew(w, o);
    await crew.run();
    console.log(asked ? 'stopped: nobody of these players is left in the world' : 'done');
    process.exit(0);
  } catch (e) {
    const word = wordOf(e);
    console.log(e instanceof Refused ? e.message : `it cannot go on: ${word === e.name ? e.stack : word}`);
    process.exit(1);
  }
}

if (process.argv[1] && fileURLToPath(import.meta.url) === process.argv[1]) await main();
