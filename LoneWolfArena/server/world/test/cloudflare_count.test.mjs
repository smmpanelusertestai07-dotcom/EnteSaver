// How the parts of the test world at Cloudflare count for its day (../cf_count.js), on their own: over
// stand-ins for a Durable Object's storage and for D1, with a clock that only moves when the test says so.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { counted, countedDb, rowsOf } from '../cf_count.js';
import { nothing } from '../cf_day.js';

const some = (n) => ({ ...nothing(), ...n });
const turn = async () => {
  for (let i = 0; i < 20; i++) await Promise.resolve();
};

/** An object of a class like the game's, counted; the day is a list of what it was told. */
function world(t, { match, calls, verdict = () => ({ open: true, rooms: true, most: 2, ms: 60000 }) } = {}) {
  t.mock.timers.enable({ apis: ['setTimeout', 'Date'], now: 1000000 });
  const w = { told: [], sockets: [], closed: [], dead: false };
  const stub = { add: async (n, room) => {
    if (w.dead) throw new Error('no day');
    w.told.push({ at: Date.now() - 1000000, n, room });
    return verdict(w);
  } };
  w.env = { DAY: { idFromName: (name) => name, get: (id, o) => (assert.deepEqual([id, o], ['day', { locationHint: 'apac' }]), stub) }, KEY: 'k' };
  const storage = {
    sql: { exec: (q) => ({ rowsRead: /^SELECT/.test(q) ? 3 : 0, rowsWritten: /^SELECT/.test(q) ? 0 : 2 }) },
    get: async () => 1, put: async () => {}, delete: async () => {}, deleteAll: async () => {}, setAlarm: async () => {}, deleteAlarm: async () => {},
  };
  class Game {
    constructor(ctx, env) {
      this.ctx = ctx;
      this.env = env;
      ctx.storage.sql.exec('SELECT 1');
    }

    fetch() { return 'answer'; }

    async webSocketMessage(ws, msg) {
      if (msg === 'write') this.ctx.storage.sql.exec('INSERT');
      if (msg === 'alarm') await this.ctx.storage.setAlarm(1);
      if (msg === 'wrong') throw new Error('the game\'s own');
      return msg;
    }

    make(v) {
      this.room = v;
      return true;
    }
  }
  const C = counted(Game, { match, calls });
  w.o = new C({ storage, getWebSockets: () => w.sockets.filter((s) => !s.gone) }, w.env);
  w.socket = () => {
    const s = { close: (code, reason) => (w.closed.push([code, reason]), (s.gone = true)) };
    w.sockets.push(s);
    return s;
  };
  w.pass = async (ms) => {
    for (let left = ms; left > 0; left -= 500) {
      t.mock.timers.tick(Math.min(500, left));
      await turn();
    }
  };
  return w;
}

test('what comes is told once for many, all of it, and then the object may sleep', async (t) => {
  const w = world(t);
  assert.equal(w.o.fetch(), 'answer');
  for (const m of ['a', 'write', 'alarm']) assert.equal(await w.o.webSocketMessage(null, m), m);
  await w.pass(500);
  assert.equal(w.told.length, 0);
  await w.pass(500);
  assert.equal(w.told.length, 1, 'a second after the first of it');
  assert.deepEqual(w.told[0], { at: 1000, n: some({ objects: 1, messages: 3, ms: 1000, shelfRead: 3, shelfWritten: 3 }), room: null });
  await w.pass(3000);
  await w.o.webSocketMessage(null, 'b');
  await w.o.webSocketMessage(null, 'c');
  await w.pass(1000);
  assert.deepEqual([w.told.length, w.told[1].at, w.told[1].n.messages, w.told[1].n.ms], [2, 5000, 2, 1000]);
  await w.pass(600000);
  assert.equal(w.told.length, 2, 'no timer runs while nothing is counted');
});

test('an object that is busy anyway tells every fifteen seconds, and all of its time counts', async (t) => {
  const w = world(t);
  w.o.fetch();
  for (let i = 0; i < 80; i++) {
    for (let k = 0; k < 4; k++) await w.o.webSocketMessage(null, 'x');
    await w.pass(500);
  }
  assert.deepEqual(w.told.map((x) => x.at), [1000, 16000, 31000]);
  await w.pass(600000);
  const sum = (k) => w.told.reduce((s, x) => s + x.n[k], 0);
  assert.deepEqual([w.told.length, sum('messages'), sum('ms')], [4, 320, 46000], 'the last of it too, and then it may sleep');
});

test('what the game throws is the game\'s, and it is counted all the same', async (t) => {
  const w = world(t);
  await assert.rejects(w.o.webSocketMessage(null, 'wrong'), /the game's own/);
  await w.pass(1000);
  assert.equal(w.told[0].n.messages, 1);
});

test('a match keeps its object awake: all of its time is counted, and its end is told at once', async (t) => {
  const w = world(t, { match: ({ room }) => room ?? null, calls: ['make'] });
  assert.equal(w.o.make({ id: 'q-1', over: false }), true);
  for (let i = 0; i < 60; i++) {
    await w.pass(1000);
    w.o.webSocketMessage(null, 'x');
  }
  assert.deepEqual(w.told.map((x) => x.at), [1000, 16000, 31000, 46000]);
  assert.ok(w.told.every((x) => x.room.id === 'q-1' && x.room.over === false));
  w.o.room.over = true;
  w.o.look();
  await turn();
  assert.deepEqual([w.told.length, w.told[4].room.over], [5, true]);
  const sum = (k) => w.told.reduce((s, x) => s + x.n[k], 0);
  assert.deepEqual([sum('messages'), sum('objects'), sum('ms')], [60, 1, 60000]);
  w.o.webSocketMessage(null, 'x');
  await w.pass(60000);
  assert.equal(w.told.length, 5, 'after that it may sleep');
});

test('a day that is over closes every socket: 1013, try again later', async (t) => {
  const w = world(t, { verdict: () => ({ open: false, rooms: false, most: 0, ms: 1000 }) });
  w.socket();
  w.socket();
  const lines = [];
  w.o.closeLines = (...how) => lines.push(how);       // (a room's object keeps its phones' lines itself)
  await w.o.webSocketMessage(null, 'x');
  await w.pass(2000);
  assert.deepEqual(w.closed, [[1013, 'closed until 00:00 UTC'], [1013, 'closed until 00:00 UTC']]);
  assert.deepEqual(lines, [[1013, 'closed until 00:00 UTC']]);
});

test('a day that does not answer loses nothing for two minutes, and then it counts as over', async (t) => {
  t.mock.method(console, 'error', () => {});
  const w = world(t);
  w.socket();
  w.dead = true;
  await w.o.webSocketMessage(null, 'x');
  await w.pass(60000);
  assert.deepEqual([w.told.length, w.closed.length], [0, 0]);
  w.dead = false;
  await w.pass(15000);
  assert.equal(w.told[0].n.messages, 1);
  w.dead = true;
  await w.o.webSocketMessage(null, 'x');
  await w.pass(110000);
  assert.equal(w.closed.length, 0);
  await w.pass(40000);
  assert.equal(w.closed.length, 1);
  const tries = console.error.mock.callCount();
  await w.pass(600000);
  assert.equal(console.error.mock.callCount(), tries, 'and it does not stay awake to ask for ever');
});

test('the game gets its own settings, a database that counts, and wa-api\'s rows are counted too', async (t) => {
  const meta = (r, w) => ({ rows_read: r, rows_written: w });
  t.mock.timers.enable({ apis: ['setTimeout', 'Date'], now: 1000000 });
  t.mock.timers.reset();
  const w = world(t);
  const db = { prepare: () => ({ run: async () => ({ meta: meta(4, 2) }) }) };
  const env = { ...w.env, DB: db, API: { fetch: async () => new Response('ok', { headers: { 'x-world-rows': '10,20' } }) } };
  let inside = null;
  const C = counted(class {
    constructor(ctx, e) {
      this.ctx = ctx;
      inside = e;
    }

    async fetch() {
      await inside.DB.prepare('x').run();
      return inside.API.fetch(new Request('https://wa-api/v1/match/report'));
    }
  });
  const o = new C({ storage: { sql: { exec: () => ({}) }, get() {}, put() {}, delete() {}, deleteAll() {}, setAlarm() {}, deleteAlarm() {} }, getWebSockets: () => [] }, env);
  assert.equal(inside.KEY, 'k');
  assert.equal(await (await o.fetch()).text(), 'ok');
  await w.pass(2000);
  assert.deepEqual([w.told[0].n.dbRead, w.told[0].n.dbWritten], [14, 22]);
});

test('the counted database answers as D1 does', async () => {
  const rows = [{ a: 1, b: null }, { a: 2, b: 'x' }];
  const asked = [];
  const statement = (sql, values = []) => ({
    sql, values,
    bind: (...v) => statement(sql, v),
    all: async () => (asked.push([sql, values]), { results: /none/.test(sql) ? [] : rows, success: true, meta: { rows_read: 2, rows_written: 0, changes: 0 } }),
    run: async () => (asked.push([sql, values]), { results: [], success: true, meta: { rows_read: 1, rows_written: 5, changes: 1 } }),
  });
  const got = { dbRead: 0, dbWritten: 0 };
  const db = countedDb({ prepare: statement, batch: async (list) => list.map((s) => ({ results: [s.sql, s.values], meta: { rows_read: 10, rows_written: 10 } })) }, (n) => {
    got.dbRead += n.dbRead;
    got.dbWritten += n.dbWritten;
  });
  assert.deepEqual((await db.prepare('all').bind(1, 'z').all()).results, rows);
  assert.deepEqual(asked, [['all', [1, 'z']]]);
  assert.equal((await db.prepare('run').run()).meta.changes, 1);
  assert.deepEqual(await db.prepare('first').first(), rows[0]);
  assert.equal(await db.prepare('first').first('a'), 1);
  assert.equal(await db.prepare('first').first('b'), null);
  assert.equal(await db.prepare('none').first(), null);
  assert.equal(await db.prepare('none').first('a'), null);
  await assert.rejects(db.prepare('first').first('c'), /D1_COLUMN_NOTFOUND/);
  assert.deepEqual((await db.batch([db.prepare('one').bind(1), db.prepare('two')])).map((r) => r.results), [['one', [1]], ['two', []]]);
  assert.deepEqual(got, { dbRead: 2 * 7 + 1 + 20, dbWritten: 5 + 20 });
  assert.deepEqual([rowsOf(new Response()), rowsOf(new Response(null, { headers: { 'x-world-rows': '7,3' } }))], [{ dbRead: 0, dbWritten: 0 }, { dbRead: 7, dbWritten: 3 }]);
});
