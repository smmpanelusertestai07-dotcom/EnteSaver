// ONE ROOM PROCESS of a machine with several (design/MATCH_SERVER.txt, HOSTS AND STORAGE: SEVERAL
// PROCESSES). machine.js starts it with fork: a NodeHost (server.js) that never listens, with its
// rooms, their sockets and timers, and a SQLite file of its own. It takes its orders from the
// parent, over fork's own channel (JSON):
//
//   {t: 'sock', n, room, accept, head} and the socket: a phone for one of its rooms, checked and
//                    counted by the parent (head: the bytes after the request, base64); -> 'got'
//   {t: 'free', n}   the parent has let go of that socket: only now is the 101 written, for until
//                    then both processes read from the connection
//   {t: 'make', n, until, config}   a room (until: on the clock all processes of a machine share,
//                    process.hrtime in ms; later than that nobody waits for it any more)
//   {t: 'drain'}     no new rooms: once the last one is forgotten and every report has gone, it
//                    deletes its file and ends
//   {t: 'stop'}      as a stop of the one process: every room saved, every phone told to come back
//
// and says
//
//   {t: 'ready', ipc: 1, ver, rooms: [ids], done: [ids], outbox}   the rooms of its file are made
//                    again (done: over, their result still waits)
//   {t: 'bad', code} its file does not open or does not read (SQLite's code); it ends
//   {t: 'got', n}, {t: 'gone', n}   it has that socket; that socket is closed
//   {t: 'made', n, ok}
//   {t: 'over', id}  a room is forgotten (server.js LINGER_MS after its end)
//   {t: 'load', ...} each second, after a make and with 'ready': load() below
//
// Its argument, when it has one: its file from before, which was broken; the reports that can still be
// read there go into the new one. It never learns a phone's address. Only the parent ends it: by
// 'stop', by going away ('disconnect': the rooms are saved, a new parent goes on from the file), or
// with SIGKILL.
import { rmSync } from 'node:fs';
import { PROTO } from '../core/codec.js';
import { NUMBERS_V } from '../core/gen/weapons.js';
import { clock } from './desk.js';
import { NodeHost, configOf, postTo } from './server.js';
import { NodeStore, SIDE_FILES, reportsIn } from './store.js';

for (const signal of ['SIGTERM', 'SIGINT']) process.on(signal, () => {});      // (the parent has them, and says 'stop')

const log = (line) => console.error(line);
const tell = (m, then = () => {}) => {
  if (process.connected) process.send(m, then);
  else then();
};

class RoomHost extends NodeHost {
  _second() {
    super._second();
    tell(this.load());
  }

  _forget(id) {
    super._forget(id);
    if (!this.rooms.has(id)) tell({ t: 'over', id });
  }

  /** How loaded it is (place.js), its matches and their players, its memory (MB) and its reports that wait. */
  load() {
    Object.assign(this.place, this._running());
    const { busy, late, worst, p99, skipped, sum, own, rooms, players } = this.place;
    const mb = Math.round(process.memoryUsage.rss() / 1048576);
    return { t: 'load', busy, late, worst, p99, skipped, sum, own, rooms, players, mb, outbox: this.store.outbox.size };
  }
}

const cfg = configOf(process.env);
const held = new Map();                    // n -> a socket the parent still holds too
let host = null;
let ending = null;

/** Ends, once: the rooms saved, the phones told (up to waitMs), the file closed; then last(). */
function end(waitMs, last = () => {}) {
  ending ??= host.stop(waitMs).then(last).finally(() => process.exit(0));
}

/** A process that takes no new rooms: with nothing left to do, its file goes and it ends. */
function empty() {
  if (host.rooms.size || host.store.outbox.size || host.store.outbox.sending) return;
  end(2000, () => {
    for (const side of SIDE_FILES) rmSync(cfg.db + side, { force: true });
  });
}

const orders = {
  sock(m, socket) {
    tell({ t: 'got', n: m.n });
    if (!socket) return tell({ t: 'gone', n: m.n });          // (closed on its way)
    socket.on('error', () => {});
    held.set(m.n, { ...m, socket });
  },
  free({ n }) {
    const s = held.get(n);
    if (!s) return;
    held.delete(n);
    try {
      host.enter(s.socket, s.room, s.accept, Buffer.from(s.head, 'base64'), () => tell({ t: 'gone', n }));
    } catch (e) {
      log(`wa-match: a socket failed: ${e && e.stack ? e.stack : e}`);
      s.socket.destroy();
    }
  },
  make({ n, until, config }) {
    tell({ t: 'made', n, ok: clock() <= until && host.make(config) });
    tell(host.load());
  },
  drain() {
    setInterval(empty, 1000);
    empty();
  },
  stop: () => end(2000),
};

function start() {
  const store = new NodeStore({ file: cfg.db, post: cfg.api ? postTo(cfg.api) : null, key: cfg.serverKey, log });
  const [, , broken] = process.argv;
  if (broken) {
    const reports = reportsIn(broken);
    for (const [id, entry] of reports) store.take(id, entry);
    log(`wa-match: reports that still read in the broken file: ${reports.length}`);
  }
  host = new RoomHost({ ticketKey: cfg.ticketKey, serverKey: cfg.serverKey, store, log, roomLimits: cfg.roomLimits, measure: true });
  host.restore();
  tell({ t: 'ready', ipc: 1, ver: `${PROTO}.${NUMBERS_V}`, rooms: [...host.rooms.keys()], done: store.over(), outbox: store.outbox.size });
  tell(host.load());
  process.on('message', (m, socket) => orders[m.t]?.(m, socket));
  process.on('disconnect', () => end(500));
  if (!process.connected) end(500);
}

try {
  start();
} catch (e) {
  log(`wa-match: a room process does not start: ${e && e.stack ? e.stack : e}`);
  tell({ t: 'bad', code: (e?.errcode ?? 0) & 255 }, () => process.exit(1));
}
