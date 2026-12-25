// What the server says about the cups, held to one file that the game's own tests read too (Unity/Goldens/Server/cups_said.json,
// Tests/Server/CupsRulesTests.cs): the two can not drift apart. After a change on purpose:
//   CUPS_SAID=write node --test test/cups_said.test.mjs
import assert from 'node:assert/strict';
import { readFileSync, writeFileSync } from 'node:fs';
import { test } from 'node:test';
import { MIN, SEC, clock, give, makeKeys, players } from './helpers.mjs';
import { byId, cupWorld } from './cup_kit.mjs';

const FILE = new URL('../../Unity/Goldens/Server/cups_said.json', import.meta.url);
const START = Date.UTC(2026, 11, 27, 14, 30);   // Sunday 27 December, 8:00 pm in India

test('what a phone is told about the cups is what the game was tested with', async () => {
  await makeKeys(9);
  clock.set(START - 60 * MIN);
  const w = cupWorld();
  const ps = await players(w.env, 9);
  // (who is level stands in the order of the accounts' ids, which are drawn anew each time: the names follow them)
  ps.sort((a, b) => (a.id < b.id ? -1 : 1)).forEach((p, i) => {
    p.name = `P${i + 1}`;
    w.env.DB.db.prepare('UPDATE accounts SET name = ? WHERE id = ?').run(p.name, p.id);
  });
  const by = byId(ps);
  for (const p of ps) give(w.env, p, 40, 20);
  const said = {};
  const [me, two, three, four] = ps;
  const say = async (name, cid, p = me) => { said[name] = await w.page(p, cid); };
  const first = (a, b) => (ps.indexOf(a) < ps.indexOf(b) ? 0 : 1);

  // a free league of four, with a place left at first
  const free = w.make({ name: 'EVENING CUP', kind: 'league', start: START, least: 4, most: 5 });
  await w.join(free, two, three, four);
  await say('free_open', free);
  await w.join(free, me);
  await say('free_in', free);
  await w.join(free, ps[4]);
  await say('free_full', free, ps[5]);
  await w.join(free, ps[5]);
  await say('free_queue', free, ps[5]);
  // a knock-out of eight with an entry, a bye in it
  const paid = w.make({ name: 'NIGHT CUP', kind: 'knockout', start: START, least: 4, most: 8, entry: 20 });
  await w.join(paid, ...ps.slice(0, 7));
  await say('paid_in', paid);
  const few = w.make({ name: 'LATE CUP', kind: 'knockout', start: START + 30 * MIN, least: 8, most: 16, entry: 10 });
  await w.join(few, me);
  said.list = await w.list(me);

  clock.set(START - 12 * MIN);
  await say('free_check', free);
  said.list_check = await w.list(me);
  await w.check(free, me, two, three, four);
  await say('free_checked', free);
  await w.check(paid, ...ps.slice(0, 7));
  clock.set(START - 4 * MIN);
  await say('free_late', free, ps[4]);
  clock.set(START);
  for (const cid of [free, paid]) await w.push(cid, { draw: (k) => k - 1 });
  await say('free_run', free);
  await say('paid_run', paid);
  said.list_run = await w.list(two);
  await w.playAll(paid, by, first);
  await say('paid_won', paid);
  await say('paid_lost', paid, ps[6]);
  await w.playAll(paid, by, first);
  await say('paid_third', paid, by.get(w.games(paid).find((g) => g.state === 'call' && g.a !== me.id && g.b !== me.id).a));
  await w.playAll(paid, by, first);
  await w.push(paid);
  await say('paid_over', paid);
  for (const p of [me, two]) await w.do(p, free, 'ready');
  await say('free_next', free);
  await w.playAll(free, by, first);
  await say('free_table', free);
  clock.set(START + 105 * MIN + SEC);
  await w.push(free);
  await say('free_over', free);
  await say('few_off', few);
  said.list_over = await w.list(me);

  // (ids and matches are drawn anew each time: their order of appearance stands for them)
  const ids = new Map();
  let text = JSON.stringify(said);
  for (const p of ps) ids.set(p.id, `player${ps.indexOf(p) + 1}`);
  text = text.replace(/"(?:id|gid)":"([0-9a-f]+)"/g, (all, id) => {
    if (!ids.has(id)) ids.set(id, String(ids.size).padStart(16, '0'));
    return all.replace(id, ids.get(id));
  });
  const got = JSON.parse(text.replaceAll(/"cid":"c+(\d+)"/g, (_, k) => `"cid":"${String(Number(k)).padStart(16, 'c')}"`));
  const lines = Object.entries(got).map(([k, v]) => `"${k}": ${JSON.stringify(v)}`);
  const file = `{\n${lines.join(',\n')}\n}\n`;
  if (process.env.CUPS_SAID === 'write') writeFileSync(FILE, file);
  assert.deepEqual(JSON.parse(readFileSync(FILE, 'utf8')), JSON.parse(file));
});
