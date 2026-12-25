// SEVERAL PROCESSES ON ONE MACHINE (design/MATCH_SERVER.txt, HOSTS AND STORAGE: SEVERAL PROCESSES):
// the parent, started by main.js when MATCH_PROCS is set. One process uses one core; so the rooms
// lie in N processes (rooms.js), each with its own SQLite file, and the parent holds what must be
// one for the machine: the port, the address limits, the matchmaker (desk.js), and which process has
// which room. It runs no room, and no byte of a match passes through it: a phone's socket is checked
// and counted here, then handed over, still open, to its room's process.
//
//   /v1/match/<room id>, /v1/mm    as with one process (server.js)
//   GET /state                     how the processes are, in numbers (the front has no way to it)
//
// HANDING OVER. One socket at a time is on its way to a process, the next ones wait in its list
// here, and the parent keeps its own copy until the process says 'got' (else Node queues them inside
// itself and drops what a dead process never took: those phones would stay open for ever). Then it
// closes its copy and says 'free', and only then does the process speak: nobody else reads from the
// connection any more.
//
// A process that dies is started again and makes its rooms again from its file; phones that come
// meanwhile are held a moment. A process nobody hears is ended. Looks are counted for that, never
// time: a parent that stood still itself finds every process silent, and must not end them.
//
// THE FILES. Process 0 has MATCH_DB itself, process i <name>.<i>.db beside it: from one process to
// several, and back, every room and report is found. A file that no process has (there were more of
// them before) gets one that takes no new room; it ends once its last room and report have gone, and
// its file with it. A file that SQLite calls corrupt is put aside with its log (<file>.bad-<ms>), a
// new one begins, and the reports that can still be read go into it (if reading them ends the
// process, too, they stay where they are). Every other trouble (a full disk) says nothing against
// the file: it stays, and the process tries again.
import { fork } from 'node:child_process';
import { renameSync, rmSync } from 'node:fs';
import { basename } from 'node:path';
import { fileURLToPath } from 'node:url';
import { isPaidRoom } from '../core/netcheck.js';
import { WS } from './ws.js';
import { Desk, clock } from './desk.js';
import { heard, newPlace } from './place.js';
import { AddressLimits, NODE, answer, configOf, door, enter, json, listen, mapsWord, pathOf, refuse, reply, serverOf } from './server.js';
import { SIDE_FILES, fileOf, filesBeside } from './store.js';

export const MACHINE = {
  FULL_AT: 70,               // MATCH_FULL_AT when it is not set
  MAKE_MS: 1000,             // a process has this long to make a room
  LISTEN_MS: 5000,           // it listens once every process is ready, at the latest after this
  HOLD_MS: 3000,             // a socket whose room's process is starting is held this long, then 503 ...
  HELD: 512,                 // ... and at most so many of them
  LIST: 1024,                // sockets waiting for their turn at one process, at most
  HEAD: 4096,                // bytes that came with an upgrade request, at most
  LOOK_MS: 1000,             // it looks at its processes this often
  HUNG: 10,                  // a process not heard for this many looks, or that took no socket for as many, is ended ...
  HUNG_START: 30,            // ... one that is still starting: this many
  BLIND: 30,                 // no process ready for this many looks: GET / answers 503 (world/alive.sh)
  SAY: 60,                   // the line of the log comes at each change and every so many looks
  AGAIN_MS: 250,             // a process that died starts again after this, each time in a row double ...
  AGAIN_MAX_MS: 5000,        // ... up to this
  DEATHS: 5,                 // so many deaths ...
  DEATHS_MS: 60000,          // ... within this: a pause of ...
  PAUSE_MS: 60000,           // ... this (and so many in a row before a word speak against its file)
  FAULTS: 5,                 // so many faults nobody caught ...
  FAULTS_MS: 60000,          // ... within this are only logged: one more ends the parent
  WORDS_MS: 1000,            // the last words of a process that ended are waited for this long
  STOP_MS: 4000,             // a stop takes at most this
};

const ROOMS = fileURLToPath(new URL('./rooms.js', import.meta.url));
// (its own arguments, not the parent's: an --import there would run again in every process)
const EXEC = ['--disable-warning=ExperimentalWarning'];
const CORRUPT = new Set([11, 26]);           // SQLite: a broken file, and one that is no database
const COMMIT = /(?:^|\/)([0-9a-f]{40})(?:\/|$)/.exec(fileURLToPath(import.meta.url))?.[1] ?? '';
const NO_START = 'no start';
const s1 = (x) => x.toFixed(1);

/** One room process as the parent sees it: a place of place.js, its child and the sockets on their way to it. */
class Proc {
  /** n: its number; file: its SQLite file; old: a file no process of this machine's N has: it takes no new room. */
  constructor(machine, n, file, old) {
    Object.assign(this, newPlace(), { on: false, mb: 0, outbox: 0 });
    this.machine = machine;
    this.numbers = machine.numbers;
    this.n = n;
    this.file = file;
    this.old = old;
    this.child = null;
    this.exit = null;                // how its child ended, until its last words are heard
    this.lost = false;               // it was not reached: it is ended
    this.spoke = false;              // it has said a word
    this.ready = false;              // its rooms are made, it takes sockets
    this.named = false;              // it was ready once since the parent began
    this.done = new Set();           // paid rooms that are over, their result maybe still in its outbox
    this.list = [];                  // sockets waiting for their turn
    this.way = null;                 // the one on its way
    this.socks = new Map();          // n -> what to do once that socket is closed
    this.deaths = 0;
    this.ends = [];                  // when the last DEATHS of them were
    this.row = 0;                    // deaths in a row (none of them after a minute of life)
    this.bad = null;                 // SQLite's code for its file, when its child found it bad
    this.dumb = 0;                   // deaths in a row before a word
    this.aside = null;               // its broken file: the reports in it go into the new one
    this.fresh = false;              // its file is a new one that it never came to use: nothing is in it
    this.wait = 0;                   // the pause before it starts again (ms)
    this.since = 0;                  // when it was started, or ready
    this.ver = '';
    this.timer = null;
  }

  /** On its way: started and not ready yet, or about to be started again. */
  get starting() {
    return !this.old && !this.ready && this.wait <= this.numbers.AGAIN_MAX_MS;
  }

  get state() {
    return !this.ready ? 'start' : this.old ? 'drain' : this.shut ? 'late' : 'on';
  }

  start() {
    const m = this.machine;
    this.timer = null;
    this.exit = this.bad = null;
    this.lost = this.spoke = false;
    this.quiet = this.wait = 0;
    this.since = clock();
    let child;
    try {
      child = fork(m.program, this.aside ? [this.aside] : [], { execArgv: EXEC, env: m.envOf(this) });
    } catch (e) {
      this.machine.log(`wa-match: process ${this.n} is not started: ${e?.code ?? e}`);
      return this.again(NO_START, 0);
    }
    this.child = child;
    const mine = (fn) => (...a) => {
      if (this.child === child) m.safe(() => fn(...a));
    };
    child.on('message', mine((msg) => this.said(msg)));
    child.on('error', mine((e) => this.failed(e)));
    const later = (fn, ms) => {
      clearTimeout(this.timer);
      this.timer = setTimeout(mine(fn), ms);
    };
    child.on('exit', mine((code, signal) => {
      this.exit = signal ?? `exit ${code}`;
      this.ready = this.on = false;
      later(() => this.ended(), this.numbers.WORDS_MS);        // ('close' comes once its last words are read)
    }));
    child.on('close', mine(() => this.ended()));
    child.on('disconnect', mine(() => {
      this.ready = this.on = false;
      if (this.exit === null) later(() => child.kill('SIGKILL'), this.numbers.STOP_MS);        // (it is about to end)
    }));
  }

  /** A word (and a socket) to the process. A word that does not go: the process is dead. */
  send(msg, socket) {
    const child = this.child;
    if (!child) return;
    child.send(msg, socket, { keepOpen: true }, (e) => {
      if (e && this.child === child) this.machine.safe(() => this.failed(e));
    });
  }

  failed(e) {
    if (this.exit !== null || !this.child || this.lost) return;
    this.lost = true;
    this.machine.log(`wa-match: process ${this.n} is not reached: ${e?.code ?? e}`);
    this.ready = this.on = false;
    if (this.child.pid === undefined) {              // (it did not even start: no 'exit' comes)
      this.exit = NO_START;
      return this.ended();
    }
    this.child.kill('SIGKILL');
  }

  said(msg) {
    const m = this.machine;
    this.spoke = true;
    switch (msg.t) {
      case 'bad':
        this.bad = msg.code;
        return;
      case 'load': {
        const { t, ...load } = msg;
        heard(this, load);
        if (this.outbox === 0) this.done.clear();
        return;
      }
      case 'got':
        if (this.way?.n !== msg.n) return;
        this.way.socket.destroy();               // (the parent's copy: the connection is the process's now)
        this.way = null;
        this.send({ t: 'free', n: msg.n });
        return this.next();
      case 'gone':
        this.socks.get(msg.n)?.();
        this.socks.delete(msg.n);
        return;
      case 'made':
        return m.desk.made(this, msg);
      case 'over':
        if (m.where.get(msg.id) === this) m.where.delete(msg.id);
        if (isPaidRoom(msg.id)) this.done.add(msg.id);
        return;
      case 'ready':                              // (not when it is gone already: that was its last word)
        if (this.exit === null && !this.lost) m.isReady(this, msg);
        return;
    }
  }

  /** A socket for one of its rooms: it waits for its turn. */
  take(s) {
    if (this.list.length >= this.numbers.LIST) return this.machine.refuse(s, 'busy');
    this.list.push(s);
    this.next();
  }

  next() {
    while (this.ready && !this.way && this.list.length) {
      const s = this.list.shift();
      if (s.socket.destroyed) {
        s.gone();
        continue;
      }
      s.n = ++this.machine.n;
      s.looks = 0;
      this.way = s;
      this.socks.set(s.n, s.gone);
      this.send({ t: 'sock', n: s.n, room: s.id, accept: s.accept, head: s.head.toString('base64') }, s.socket);
    }
  }

  /** Its child has ended, and all it said is heard. */
  ended() {
    const m = this.machine;
    clearTimeout(this.timer);
    this.child = null;
    // its sockets are closed with it; who was on his way or waited for his turn comes again
    for (const s of this.list.splice(0)) {
      s.socket.destroy();
      s.gone();
    }
    this.way?.socket.destroy();
    this.way = null;
    for (const gone of this.socks.values()) gone();
    this.socks.clear();
    m.desk.died(this);
    const rooms = this.rooms, how = this.exit;
    Object.assign(this, newPlace(), { on: false, mb: 0, outbox: 0 });
    if (m.stopping) return m.oneStopped();
    if (this.old && how === 'exit 0') return m.finished(this);
    this._suspect(how);
    this.again(how, rooms);
  }

  /** Does its end speak against its file? Then that is put aside. */
  _suspect(how) {
    if (this.spoke || how === NO_START) this.dumb = 0;
    else this.dumb++;
    const often = this.dumb >= this.numbers.DEATHS;
    let why = CORRUPT.has(this.bad) ? this.bad : null;
    if (often && (this.fresh || this.machine.procs.some((p) => p !== this && p.named))) why = 'it ends before a word';
    if (why === null || this.file === ':memory:') return;
    this.dumb = 0;
    try {
      if (this.fresh) {
        for (const side of SIDE_FILES) rmSync(this.file + side, { force: true });
        if (!often || !this.aside) return;
        this.machine.log(`wa-match: process ${this.n} ends before a word with ${basename(this.aside)} to read, too: what is in it stays there`);
        this.aside = null;
        return;
      }
      const aside = `${this.file}.bad-${Date.now()}`;
      renameSync(this.file, aside);
      this.aside = aside;
      this.fresh = true;
      for (const side of SIDE_FILES.slice(1)) {      // (the newest reports may lie in the log only)
        try {
          renameSync(this.file + side, aside + side);
        } catch (e) {
          if (e.code !== 'ENOENT') throw e;
        }
      }
      this.machine.log(`wa-match: the file of process ${this.n} is broken (${why}): it is put aside as ${basename(aside)}, a new one begins`);
    } catch (e) {
      this.machine.log(`wa-match: the broken file of process ${this.n} is not put aside: ${e?.code ?? e}`);
    }
  }

  /** It starts again: at once, then ever later; five deaths in a minute: after a minute. */
  again(how, rooms) {
    const now = clock();
    this.deaths++;
    this.ends.push(now);
    if (this.ends.length > this.numbers.DEATHS) this.ends.shift();
    this.row = now - this.since < this.numbers.DEATHS_MS ? this.row + 1 : 1;
    const often = this.ends.length === this.numbers.DEATHS && now - this.ends[0] < this.numbers.DEATHS_MS;
    this.wait = often ? this.numbers.PAUSE_MS : Math.min(this.numbers.AGAIN_MAX_MS, this.numbers.AGAIN_MS * 2 ** (this.row - 1));
    this.machine.log(`wa-match: process ${this.n} ended (${how}), ${rooms} rooms: again in ${this.wait} ms`);
    this.timer = setTimeout(() => this.machine.safe(() => this.start()), this.wait);
  }
}

export class Machine {
  /**
   * cfg: configOf(env), with procs; env: what the processes get their settings from. In code only
   * (tests, the load test): log; limits: NODE's numbers; numbers: some of MACHINE's; program: what a
   * process runs (rooms.js).
   */
  constructor(cfg, env, { log = (line) => console.error(line), limits = NODE, numbers = {}, program = ROOMS } = {}) {
    this.cfg = cfg;
    this.env = env;
    this.log = log;
    this.program = program;
    this.numbers = { ...MACHINE, ...numbers };
    this.limit = cfg.fullAt ?? this.numbers.FULL_AT;
    this.duelGun = cfg.duelGun ?? 'pick';
    this.open = cfg.open;                      // (MATCH_MAPS; none: the first arena alone)
    this.n = 0;
    this.began = clock();
    this.stopping = false;
    this.where = new Map();                    // room id -> the process that has it
    this.held = new Set();                     // sockets that wait for a process to start
    this.sockets = new Set();                  // sockets for no room (they hear ROOM_CLOSED)
    this.procs = [];
    for (let i = 0; i < cfg.procs; i++) this.procs.push(new Proc(this, i, fileOf(cfg.db, i), false));
    for (const i of filesBeside(cfg.db)) if (i >= cfg.procs) this.procs.push(new Proc(this, i, fileOf(cfg.db, i), true));
    // (what waits here is timed by a clock nobody sets; the signatures alone need the machine's)
    this.addresses = new AddressLimits(limits, clock);
    this.desk = new Desk({
      procs: this.procs, where: this.where, limit: this.limit, count: cfg.procs, makeMs: this.numbers.MAKE_MS, now: clock, log, duelGun: this.duelGun,
      open: this.open, bay: cfg.bay,
    });
    const way = { key: cfg.serverKey, now: () => Date.now(), log, ask: (v) => (this.stopping ? { ok: false, err: 'off' } : this.desk.ask(v)), told: () => this.desk.mm.told() };
    this.server = serverOf(
      limits,
      (req, res) => this.safe(() => this._request(req, res, way), () => res.destroy()),
      (req, socket, head) => this.safe(() => this._upgrade(req, socket, head), () => socket.destroy()),
    );
    this.blind = 0;
    this.looks = 0;
    this.last = '';
  }

  /** Runs fn; a fault in it is logged, and the parent goes on (it holds no match and no file). */
  safe(fn, failed = () => {}) {
    try {
      return fn();
    } catch (e) {
      this.log(`wa-match: the parent failed: ${e && e.stack ? e.stack : e}`);
      failed();
    }
  }

  /** What a process gets of the environment: its own file and what it needs, nothing else. */
  envOf(p) {
    const { MATCH_TICKET_KEY, MATCH_NAME, ROOM_LIMITS } = this.env;
    const env = { MATCH_DB: p.file, MATCH_API_URL: this.cfg.api, MATCH_TICKET_KEY, MATCH_SERVER_KEY_NODE: this.cfg.serverKey, MATCH_NAME, ROOM_LIMITS };
    for (const k of Object.keys(env)) if (env[k] === undefined || env[k] === null) delete env[k];
    return env;
  }

  /** Starts the processes, then listens. */
  async start() {
    for (const w of this.cfg.warnings) this.log(`wa-match: ${w}`);
    for (const p of this.procs) p.start();
    this.looker = setInterval(() => this.safe(() => this._look()), this.numbers.LOOK_MS);
    this.sweeper = setInterval(() => this.addresses.sweep(), 60000);
    await new Promise((resolve) => {
      this.allReady = resolve;
      this.late = setTimeout(resolve, this.numbers.LISTEN_MS);
    });
    clearTimeout(this.late);
    if (this.stopping) return;
    const a = await listen(this.server, this.cfg.port, this.cfg.host);
    this.last = this._states();
    this.log(`wa-match: machine on ${a.address} port ${a.port}; ${this.procs.length} processes; ${this.where.size} rooms restored; DUEL_GUN=${this.duelGun}${mapsWord(this.open)}`);
  }

  // ------------------------------------------------------------ the way in

  _request(req, res, way) {
    const path = pathOf(req.url);
    if (path === '/state') return req.method === 'GET' ? json(res, 200, this.state()) : reply(res, 405, 'GET only', { allow: 'GET' });
    if (path === '/' && this.blind >= this.numbers.BLIND) return reply(res, 503, 'no process is ready');
    return answer(req, res, way);
  }

  _upgrade(req, socket, head) {
    const at = door(req, socket, this.addresses, this.stopping);
    if (!at) return;
    let counted = true;
    const gone = () => {
      if (counted) this.addresses.release(at.addr);
      counted = false;
    };
    if (head.length > this.numbers.HEAD) {
      refuse(socket, 400, {}, 'too much at once');
      return gone();
    }
    const s = { socket, id: at.id, accept: at.accept, head, gone };
    this.safe(() => this._route(s) || this._hold(s), () => {
      socket.destroy();
      gone();
    });
  }

  /**
   * A counted socket on its way: to its room's process, or, for a room nobody has, told so. false:
   * that cannot be said yet (its process is starting, or not every process has named its rooms).
   */
  _route(s) {
    const p = this.where.get(s.id);
    if (p?.ready) p.take(s);
    else if (p || !this.desk.named) return false;
    else enter(s.socket, { accept: s.accept, head: s.head, room: null, limits: WS, sockets: this.sockets, live: () => true, gone: s.gone });
    return true;
  }

  _hold(s) {
    if (this.held.size >= this.numbers.HELD) return this.refuse(s, 'busy');
    this.held.add(s);
    s.timer = setTimeout(() => {
      this.held.delete(s);
      this.refuse(s, 'starting');
    }, this.numbers.HOLD_MS);
  }

  /** No answer yet: the phone comes again in a second (it is never told that its room is closed by mistake). */
  refuse(s, why) {
    refuse(s.socket, 503, { 'retry-after': '1' }, why);
    s.gone();
  }

  /** A process is ready: the held sockets look again where to go. */
  _release() {
    for (const s of this.held) {
      if (s.socket.destroyed) s.gone();
      else if (!this._route(s)) continue;
      clearTimeout(s.timer);
      this.held.delete(s);
    }
  }

  // ------------------------------------------------------------ the processes

  /** A process is ready: what it has is known now, and what it has not is gone. */
  isReady(p, msg) {
    const rooms = new Set(msg.rooms);
    for (const [id, of] of this.where) {
      if (of !== p || rooms.has(id)) continue;
      this.where.delete(id);
      this.desk.lost(id);
    }
    for (const id of rooms) if (!this.where.has(id)) this.where.set(id, p);
    p.done = new Set(msg.done.filter(isPaidRoom));
    p.outbox = msg.outbox;
    p.ver = String(msg.ver);
    p.since = clock();
    p.quiet = 0;
    p.aside = null;
    p.fresh = false;
    p.ready = p.named = true;
    p.on = !p.old;
    if (p.deaths) this.log(`wa-match: process ${p.n} is back: ${rooms.size} rooms`);
    if (p.old) p.send({ t: 'drain' });
    this.desk.sure(p);
    if (this.desk.named) this.allReady?.();
    this._release();
  }

  /** The process of an old file has nothing left to do and has ended; its file is gone. */
  finished(p) {
    this.procs.splice(this.procs.indexOf(p), 1);
    this.log(`wa-match: process ${p.n}, of an old file, is done`);
  }

  /** Once a second. */
  _look() {
    this.desk.mm.running();
    for (const p of this.procs) {
      if (!p.child) continue;
      p.quiet++;
      if (p.quiet !== (p.ready ? this.numbers.HUNG : this.numbers.HUNG_START) && !(p.way && ++p.way.looks === this.numbers.HUNG)) continue;
      this.log(`wa-match: process ${p.n} does not answer: it is ended`);
      p.child.kill('SIGKILL');
    }
    this.blind = this.procs.some((p) => p.ready) ? 0 : this.blind + 1;
    const states = this._states();
    if (this.server.listening && (states !== this.last || ++this.looks >= this.numbers.SAY)) {
      this.last = states;
      this.looks = 0;
      this.log(this._line());
    }
  }

  _states() {
    return this.procs.map((p) => `${p.n} ${p.state} ${p.deaths}`).join();
  }

  _line() {
    const all = this.procs, n = all.length;
    const sum = (k) => all.reduce((t, p) => t + p[k], 0);
    const wait = Object.values(this.desk.stats().waiting).reduce((a, b) => a + b, 0);
    return `wa-match: ${n} process${n === 1 ? '' : 'es'}, ${sum('rooms')} rooms, ${sum('players')} players; busy ${all.map((p) => Math.round(p.busy)).join(' ')} %, `
      + `late ${all.map((p) => s1(p.late)).join(' ')} %; ${wait} wait; ${sum('deaths')} deaths`;
  }

  /** GET /state: numbers, and one word of the settings; no id, account, address or key. */
  state() {
    const now = clock(), secs = (t) => Math.floor((now - t) / 1000);
    return {
      v: 1, commit: COMMIT, up_s: secs(this.began), full_at: this.limit, duel_gun: this.duelGun, ...this.desk.stats(),
      procs: this.procs.map((p) => ({
        n: p.n, commit: COMMIT, ver: p.ver, state: p.state, rooms: p.rooms, players: p.players, busy: p.busy, late: p.late,
        worst: p.worst, skipped: p.skipped, mb: p.mb, outbox: p.outbox, up_s: p.child ? secs(p.since) : 0, deaths: p.deaths,
      })),
    };
  }

  // ------------------------------------------------------------ the stop

  /** Stops: no new socket or ask, every process as the one process does (NodeHost.stop); done after STOP_MS at the latest. */
  stop() {
    this.stopped ??= this._stop();
    return this.stopped;
  }

  async _stop() {
    this.stopping = true;
    clearInterval(this.looker);
    clearInterval(this.sweeper);
    this.allReady?.();
    this.server.close();                       // (its callback would wait for the sockets handed over)
    for (const s of this.held) clearTimeout(s.timer);
    for (const s of [...this.held, ...this.procs.flatMap((p) => p.list.splice(0))]) this.refuse(s, 'restarting');
    this.held.clear();
    await new Promise((resolve) => {
      this.oneStopped = () => {
        if (this.procs.every((p) => !p.child)) resolve();
      };
      for (const p of this.procs) {
        if (p.child) p.send({ t: 'stop' });
        else clearTimeout(p.timer);
      }
      setTimeout(() => {
        for (const p of this.procs) p.child?.kill('SIGKILL');
        resolve();
      }, this.numbers.STOP_MS).unref();
      this.oneStopped();
    });
    this.server.closeIdleConnections();
    this.unguard?.();
  }
}

/**
 * A fault that nobody caught is logged and the parent goes on: it holds no match and no file, and if
 * it ended, every match of the machine would. One too many within FAULTS_MS ends it with an error:
 * whoever started it starts it again. Returns what takes the guard away.
 */
function guard(log, { FAULTS, FAULTS_MS }) {
  let last = [];
  const caught = (e) => {
    log(`wa-match: the parent failed: ${e && e.stack ? e.stack : e}`);
    const now = clock();
    last = [...last.filter((t) => t > now - FAULTS_MS), now];
    if (last.length > FAULTS) process.exit(1);
  };
  process.on('uncaughtException', caught);
  return () => process.off('uncaughtException', caught);
}

/** The machine started from its settings (configOf of server.js, MATCH_PROCS set): it listens. opts: Machine's. */
export async function startMachine(env, opts = {}) {
  const machine = new Machine(configOf(env), env, opts);
  machine.unguard = guard(machine.log, machine.numbers);
  try {
    await machine.start();
  } catch (e) {
    await machine.stop();                      // (the port is taken: no process stays behind)
    throw e;
  }
  return machine;
}
