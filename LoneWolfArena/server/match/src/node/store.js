// The Node host's storage (design/MATCH_SERVER.txt, HOSTS AND STORAGE, PERSISTENCE, RESULTS): one
// local SQLite file (node:sqlite) with two tables, rooms (each running room's last save, one row a
// room, replaced at each save) and outbox (the reports on their way to wa-api: host/report.js). A
// room's result goes into the outbox and its save out of rooms in one transaction. Reports go
// through post(path, headers, body) -> a Response; one that did not go is tried again on a timer.
import { readdirSync } from 'node:fs';
import { basename, dirname } from 'node:path';
import { DatabaseSync } from 'node:sqlite';
import { Outbox, resultReport, tamperReport } from '../host/report.js';

const SCHEMA = `
CREATE TABLE IF NOT EXISTS rooms (id TEXT PRIMARY KEY, state TEXT NOT NULL) WITHOUT ROWID;
CREATE TABLE IF NOT EXISTS outbox (id TEXT PRIMARY KEY, entry TEXT NOT NULL) WITHOUT ROWID;`;

/** SQLite's files of one database: the file itself, its log and the log's index. */
export const SIDE_FILES = ['', '-wal', '-shm'];

const stem = (db) => db.replace(/\.db$/, '');

/** The file of process i of a machine with several (machine.js): MATCH_DB itself, then <name>.<i>.db beside it. */
export const fileOf = (db, i) => (i === 0 || db === ':memory:' ? db : `${stem(db)}.${i}.db`);

/** The processes whose files lie beside MATCH_DB (never 0). */
export function filesBeside(db) {
  if (db === ':memory:') return [];
  const name = `${stem(basename(db))}.`;
  const out = [];
  for (const f of readdirSync(dirname(db))) {
    const i = f.startsWith(name) && f.endsWith('.db') ? f.slice(name.length, -3) : '';
    if (/^[1-9][0-9]{0,3}$/.test(i)) out.push(Number(i));
  }
  return out.sort((a, b) => a - b);
}

/**
 * The reports that can still be read in a broken file (machine.js has put it aside): [[id, entry]],
 * from both ends up to the pages that do not read.
 */
export function reportsIn(file) {
  const out = new Map();
  let db = null;
  try {
    db = new DatabaseSync(file, { readOnly: true });       // (it stays as it was found)
    for (const way of ['ASC', 'DESC']) {
      try {
        for (const { id, v } of db.prepare(`SELECT id, entry AS v FROM outbox ORDER BY id ${way}`).iterate()) out.set(id, JSON.parse(v));
      } catch {
        // (as far as it reads)
      }
    }
  } catch {
    // (it does not even open)
  } finally {
    db?.close();
  }
  return [...out];
}

export class NodeStore {
  /**
   * file: the SQLite file (':memory:' for tests); post, key: the outbox's way to wa-api and this
   * host's key (MATCH_SERVER_KEY_NODE); now: the clock (ms); log(line).
   */
  constructor({ file, post, key, now = () => Date.now(), log = () => {} }) {
    this.db = new DatabaseSync(file);
    this.db.exec('PRAGMA journal_mode = WAL');        // a save does not wait for a reader, nor a crash undo a commit
    this.db.exec('PRAGMA synchronous = NORMAL');
    this.db.exec(SCHEMA);
    const q = (sql) => this.db.prepare(sql);
    this.sql = {
      putRoom: q('INSERT INTO rooms (id, state) VALUES (?, ?) ON CONFLICT (id) DO UPDATE SET state = excluded.state'),
      delRoom: q('DELETE FROM rooms WHERE id = ?'),
      rooms: q('SELECT id, state AS v FROM rooms'),
      putOut: q('INSERT INTO outbox (id, entry) VALUES (?, ?) ON CONFLICT (id) DO UPDATE SET entry = excluded.entry'),
      delOut: q('DELETE FROM outbox WHERE id = ?'),
      outbox: q('SELECT id, entry AS v FROM outbox'),
    };
    this.now = now;
    this.log = log;
    this.timer = null;
    this.closed = false;
    this.outbox = new Outbox({
      post,
      key,
      keep: (id, entry) => this.sql.putOut.run(id, JSON.stringify(entry)),
      drop: (id) => this.sql.delOut.run(id),
      now,
      log,
    });
    for (const [id, entry] of this._read(this.sql.outbox, this.sql.delOut)) this.outbox.load(id, entry);
  }

  /** Every room's last save: [[room id, state]] (a row that does not read is dropped and logged). */
  saves() {
    return this._read(this.sql.rooms, this.sql.delRoom);
  }

  _read(select, del) {
    const out = [];
    for (const { id, v } of select.all()) {
      try {
        out.push([id, JSON.parse(v)]);
      } catch {
        del.run(id);
        this.log(`wa-match: a row that does not read dropped: ${id}`);
      }
    }
    return out;
  }

  /** The store of one room (core/room.js): its save, its result and its tampering kicks. */
  room(id) {
    return {
      save: (state) => this.sql.putRoom.run(id, JSON.stringify(state)),
      result: (row) => {
        try {
          this._transaction(() => {                     // both land, or neither
            this.outbox.add(resultReport('node', row));
            this.sql.delRoom.run(id);
          });
        } catch (e) {
          this.log(`wa-match: the result is not kept: ${e}`);   // (still sent from memory)
        }
        this.send();
      },
      tamper: (account, reason, evidence, slot) => {
        try {
          this.outbox.add(tamperReport('node', id, account, reason, evidence, slot));
        } catch (e) {
          this.log(`wa-match: a tampering kick's report is not kept: ${e}`);   // (still sent from memory)
        }
        this.send();
      },
    };
  }

  /** A report from another file (reportsIn): it waits here from now on. */
  take(id, entry) {
    this.sql.putOut.run(id, JSON.stringify(entry));
    this.outbox.load(id, entry);
  }

  /** Whether this room's match is over with its result still on its way to wa-api. */
  isOver(id) {
    return this.outbox.entries.has(`${id}:r`);
  }

  /** The rooms that are over with their result still on its way. */
  over() {
    const out = [];
    for (const id of this.outbox.entries.keys()) if (id.endsWith(':r')) out.push(id.slice(0, -2));
    return out;
  }

  /** A room that has closed: its save goes (its result took it already, but for a fault). */
  drop(id) {
    this.sql.delRoom.run(id);
  }

  _transaction(fn) {
    this.db.exec('BEGIN');
    try {
      fn();
      this.db.exec('COMMIT');
    } catch (e) {
      this.db.exec('ROLLBACK');
      throw e;
    }
  }

  /** Sends what the outbox has due, then sets the timer for its next try. */
  async send() {
    try {
      await this.outbox.flush();
    } catch (e) {
      this.log(`wa-match: the outbox failed: ${e && e.stack ? e.stack : e}`);
    }
    this._arm();
  }

  _arm() {
    clearTimeout(this.timer);
    this.timer = null;
    const next = this.outbox.next();
    if (next < 0 || this.closed) return;
    this.timer = setTimeout(() => {
      this.timer = null;
      this.send();
    }, Math.max(0, next - this.now()));
    this.timer.unref();                                 // (kept in the file: the next start sends it)
  }

  close() {
    this.closed = true;
    clearTimeout(this.timer);
    this.timer = null;
    this.db.close();
  }
}
