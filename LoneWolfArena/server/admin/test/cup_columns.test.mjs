// MIGRATIONS 0027 AND 0028 ON A DATABASE THAT HAS THE CUPS OF 0026 (a file that was applied is never applied again, so what the cups got
// later is a file of its own): the cups in it go on, and new ones are made, read, played and paid from the panel.
import assert from 'node:assert/strict';
import { after, before, test } from 'node:test';
import { D1Shim, MIGRATION_FILES, MIN, T0, clock, give, makeKeys, migrationSql, players, q, q1, setCfg, wallet } from '../../test/helpers.mjs';
import { byId, cupWorld } from '../../test/cup_kit.mjs';
import { SECRET, loggedIn, newOp } from './helpers.mjs';
import { openPage } from './page.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(8);
});
after(() => clock.restore());

const [NEW, TEAMS] = ['0027_cup_prizes.sql', '0028_cup_teams.sql'];
const columns = (DB, table = 'cups') => DB.db.prepare(`PRAGMA table_info(${table})`).all().map((c) => ({ ...c, cid: 0 }));
const three = [['award', 'TEXT', "''"], ['told', 'INTEGER', '0'], ['yes', 'INTEGER', '0']];

test('0026 is there with its cups: 0027 and 0028 add their columns to it, the old cup goes on, a new one is made, read, played and paid', async () => {
  // the database as 0001 to 0026 leave it, with what this world writes into every one
  const w = cupWorld({}, { ADMIN_PATH: SECRET });
  const DB = new D1Shim();
  for (const f of MIGRATION_FILES.filter((x) => x < NEW)) DB.db.exec(migrationSql(f));
  w.env.DB = DB;
  for (const [k, v] of Object.entries({ signup_bonus: 0, withdraw_min_bought: 0, cups: true, cups_paid: true })) setCfg(w.env, k, v);
  assert.deepEqual(MIGRATION_FILES.filter((x) => x >= '0026'), ['0026_cups.sql', NEW, TEAMS]);
  const had = columns(DB);
  assert.ok(!had.some((c) => three.some(([name]) => c.name === name)), '0026 stays as it was applied');

  const b = await loggedIn(w.env);
  const send = async (what, body) => {
    const r = await b.post(`cups/${what}`, { op: newOp(), ...body });
    return { status: r.status, ...r.body };
  };
  const one = async (cid) => (await b.get('cup', { cid })).body;
  const start = T0 + 60 * MIN;
  const old = w.make({ name: 'OLD CUP', entry: 10, start, most: 4 });
  DB.db.prepare("INSERT INTO cups (cid, name, kind, start, entry, least, most, state, made, ended) VALUES (?, 'OVER', 'knockout', 1, 0, 2, 4, 'paid', 1, 2)").run('d'.repeat(16));

  // before the columns are there the panel says what is missing, and nobody can turn the cups on
  assert.deepEqual([(await b.get('cups')).body.tables, (await b.get('cup', { cid: old })).body.err, (await send('make', {})).err], [false, 'cups_table', 'cups_table']);
  assert.match((await b.get('cup', { cid: old })).body.msg, /migrations 0027 and 0028/);

  DB.db.exec(migrationSql(NEW));
  assert.deepEqual(columns(DB).slice(had.length).map((c) => [c.name, c.type, c.dflt_value, c.notnull]), three.map((c) => [...c, 1]));
  assert.throws(() => DB.db.exec("UPDATE cups SET award = 'gold'"), /CHECK/);
  assert.equal((await b.get('cups')).body.tables, false, 'not before the last file');
  const men = columns(DB, 'cup_players').length;
  DB.db.exec(migrationSql(TEAMS));
  assert.deepEqual(columns(DB).slice(had.length + 3).map((c) => [c.name, c.dflt_value, c.notnull]), [['team', '1', 1]]);
  assert.deepEqual(columns(DB, 'cup_players').slice(men).map((c) => [c.name, c.dflt_value, c.notnull]), [['side', "''", 1], ['here', '0', 1]]);
  assert.throws(() => DB.db.exec('UPDATE cups SET team = 2'), /CHECK/);
  const fresh = new D1Shim();
  for (const f of MIGRATION_FILES) fresh.db.exec(migrationSql(f));
  for (const t of ['cups', 'cup_players']) assert.deepEqual(columns(DB, t), columns(fresh, t), 'a new database has the same table');

  // the old cup as it is now, and two new ones made in the panel: one with an entry, a free one
  assert.deepEqual(q(w.env, 'SELECT name, state, award, told, yes, team FROM cups ORDER BY name'), [
    { name: 'OLD CUP', state: 'open', award: '', told: 0, yes: 0, team: 1 }, { name: 'OVER', state: 'paid', award: '', told: 0, yes: 0, team: 1 }]);
  const form = { name: 'NEW CUP', kind: 'knockout', start: start + 2 * 60 * MIN, ends: 0, entry: 20, house: 10, least: 2, most: 4 };
  const made = await send('make', form);
  const free = await send('make', { ...form, name: 'FREE CUP', entry: 0, start: form.start + 2 * 60 * MIN });
  assert.deepEqual([made.status, free.status], [200, 200], JSON.stringify([made, free]));
  assert.equal((await one(free.cid)).cup.award, '');
  assert.deepEqual((await b.get('cups')).body.list.map((c) => c.name), ['OLD CUP', 'NEW CUP', 'FREE CUP']);

  const ps = await players(w.env, 4);
  const by = byId(ps);
  for (const p of ps) give(w.env, p, 40, 0);
  assert.deepEqual((await w.list(ps[0])).list.map((c) => c.name).slice(0, 3), ['OLD CUP', 'NEW CUP', 'FREE CUP']);
  w.person = false;
  for (const [cid, entry, prizes] of [[old, 10, 36], [made.cid, 20, 72], [free.cid, 0, 0]]) {
    const s = w.cup(cid).start;
    await w.join(cid, ...ps);
    clock.set(s - 10 * MIN);
    await w.check(cid, ...ps);
    clock.set(s);
    await w.push(cid);
    while (await w.playAll(cid, by, () => 0)) await w.push(cid);
    await b.login();                       // (hours went by)
    const { cup } = await one(cid);
    if (entry) {
      assert.deepEqual([cup.state, cup.yes], ['done', 0], 'with an entry it waits for a yes, also when it was made before the column');
      const paid = await send('pay', { cid, state: 'done', rev: cup.rev });
      assert.deepEqual([paid.status, paid.cup?.state], [200, 'paid'], JSON.stringify(paid));
    }
    assert.deepEqual([w.cup(cid).state, w.cup(cid).yes > 0, w.book(cid)], ['paid', entry > 0, entry ? { in: 4 * entry, house: 0.4 * entry, prize: prizes } : {}]);
    w.sound();
  }
  assert.equal(ps.reduce((n, p) => n + wallet(w.env, p).coins, 0), 160 - 4 - 8);
  assert.ok((await openPage(w.env, b, '#/cups')).text().includes('CUPS'));
  assert.equal(q1(w.env, "SELECT COUNT(*) AS n FROM cups WHERE state = 'paid'").n, 4);
});
