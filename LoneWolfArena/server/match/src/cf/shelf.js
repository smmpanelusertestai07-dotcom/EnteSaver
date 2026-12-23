// What an object of this host keeps in its own storage (ctx.storage: SQLite, its synchronous SQL): one table of JSON
// values, made at the first write (an object that never keeps anything writes nothing). Any write in one event lands with
// all the others of it. A room's object (room_do.js) keeps "net", the round-trip settings read for it, and
// "out:<report id>", its outbox; the matchmaker's "live:<room id>", with the seats given in it, and "day:<date>"
// (guard.js), and "place" (place.js).
//
// A ROOM'S SAVE is kept beside the table, as the storage's value "room". After a write the runtime holds back what the
// object sends until the write is safe on several machines; it can be told not to for such a value alone (put's
// allowUnconfirmed). A room saves itself every 5 s in the middle of its match, and no player is to wait for that: when a
// save is lost with its machine, the one before it is there.
const SCHEMA = 'CREATE TABLE IF NOT EXISTS kv (k TEXT PRIMARY KEY, v TEXT NOT NULL) WITHOUT ROWID';
const ROOM = 'room';

export class Shelf {
  constructor(storage) {
    this.storage = storage;
    this.made = true;
  }

  /**
   * Every [key, value] kept ([] for an object that never wrote; a value that does not read is dropped). It throws when the
   * storage does not answer, for that is no empty one: the runtime makes the object again at its next call.
   */
  all() {
    const { sql } = this.storage;
    this.made = sql.exec("SELECT name FROM sqlite_master WHERE name = 'kv'").toArray().length > 0;
    if (!this.made) return [];
    const out = [];
    for (const { k, v } of sql.exec('SELECT k, v FROM kv').toArray()) {
      try {
        out.push([k, JSON.parse(v)]);
      } catch {
        this.del(k);
      }
    }
    return out;
  }

  put(k, value) {
    if (!this.made) {
      this.storage.sql.exec(SCHEMA);
      this.made = true;
    }
    this.storage.sql.exec('INSERT INTO kv (k, v) VALUES (?, ?) ON CONFLICT (k) DO UPDATE SET v = excluded.v', k, JSON.stringify(value));
  }

  del(k) {
    if (this.made) this.storage.sql.exec('DELETE FROM kv WHERE k = ?', k);
  }

  /** All that fn writes lands, or none of it (it throws then). */
  together(fn) {
    const { made } = this;
    try {
      this.storage.transactionSync(fn);
    } catch (e) {
      this.made = made;                             // (a table made by fn is gone too)
      throw e;
    }
  }

  /** The room's save (null: none, or one that does not read, which is dropped). */
  saved() {
    const v = this.storage.kv.get(ROOM);
    if (v === undefined) return null;
    try {
      return JSON.parse(v);
    } catch {
      this.unsave();
      return null;
    }
  }

  /** Saves the room. free: players are there, and what they are sent does not wait for it. */
  save(state, free) {
    this.storage.put(ROOM, JSON.stringify(state), { allowUnconfirmed: free })
      .catch((e) => console.error('wa-match: a save was not kept:', String(e)));       // (the next one may be)
  }

  unsave() {
    this.storage.kv.delete(ROOM);
  }

  /** Everything gone: the table, the save and the alarm (an object with no storage left costs nothing). */
  wipe() {
    this.made = false;
    return Promise.all([this.storage.deleteAlarm(), this.storage.deleteAll()]);
  }
}
