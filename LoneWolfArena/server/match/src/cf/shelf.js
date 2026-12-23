// What an object of this host keeps in its own storage (ctx.storage: SQLite, its synchronous SQL): one table of JSON
// values, made at the first write (an object that never keeps anything writes nothing). Any write in one event lands with
// all the others of it. A room's object (room_do.js) keeps "room", the room's save, "net", the round-trip settings read
// for it, and "out:<report id>", its outbox; the matchmaker's "live:<room id>", with the seats given in it, and
// "day:<date>" (guard.js), and "place" (place.js).
const SCHEMA = 'CREATE TABLE IF NOT EXISTS kv (k TEXT PRIMARY KEY, v TEXT NOT NULL) WITHOUT ROWID';

export class Shelf {
  constructor(storage) {
    this.storage = storage;
    this.made = true;
  }

  /** Every [key, value] kept ([] for an object that never wrote; a value that does not read is dropped). */
  all() {
    let rows;
    try {
      rows = this.storage.sql.exec('SELECT k, v FROM kv').toArray();
    } catch {
      this.made = false;                            // no table yet
      return [];
    }
    const out = [];
    for (const { k, v } of rows) {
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

  /** Everything gone: the table and the alarm (an object with no storage left costs nothing). */
  wipe() {
    this.made = false;
    return Promise.all([this.storage.deleteAlarm(), this.storage.deleteAll()]);
  }
}
