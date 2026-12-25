// WHAT A LOOK READS. The free plan gives the whole account 5 million rows a day, and the watch looks 288 times: a
// statement that reads a whole table which grows would take the game's own share. So every statement goes by an index to
// the few rows it needs; the ones below that do read more look only once an hour or less.
import assert from 'node:assert/strict';
import { afterEach, describe, test } from 'node:test';
import { clock } from '../../test/helpers.mjs';
import { MIN, at, json, quiet, searches, tickets, visits, world } from './helpers.mjs';

const NOW = at(27, '19:05');
afterEach(() => clock.restore());

/** The statements that a day of runs sends, each once: [database, sql]. (The other Workers' own are left out.) */
async function statements() {
  const w = world();
  tickets(w);
  searches(w);
  visits(w);
  w.answers.API = (req) => (req.url.endsWith('/v1/status') ? json(200, { ok: true, cfg: { max_accounts: 100 } }) : json(401, { err: 'hello' }));
  w.answers.PAY = () => json(200, { ok: true });
  await quiet(async () => { for (let m = 0; m <= 26 * 60; m += 30) for (const k of [0, 5]) await w.run(NOW + (m + k) * MIN); });
  return [w.db, w.diag, w.copies].flatMap((db) => [...new Set(db.asked)].map((sql) => [db, sql]));
}

/** What SQLite does for it: the lines of its plan that go through a whole table or index. */
function wholeTables(db, sql) {
  const values = Array(Math.max(0, ...[...sql.matchAll(/\?(\d+)/g)].map((m) => Number(m[1])))).fill(0);
  return db.db.prepare(`EXPLAIN QUERY PLAN ${sql}`).all(...values).map((r) => r.detail).filter((l) => /^SCAN (?!t$|value\b|\(subquery)/.test(l));
}

/** The whole tables a statement may go through, and why that is little. */
const MAY = {
  'SCAN accounts': /SUM\(coins\)|AS back30/,                           // the sum of everything: once an hour; the night count
  'SCAN support_tickets': /WHERE at >= \?1 AND at < \?2/,               // the night count (a ticket is kept for 90 days)
  'SCAN accounts USING COVERING INDEX sqlite_autoindex_accounts_2': /^SELECT COUNT\(\*\) AS n FROM accounts$/,   // only at the very first look
  'SCAN entries USING INDEX entries_live': /amt \* held/,               // only the entries of rooms under way are in this index
  'SCAN pay_orders USING INDEX pay_orders_due': /next_check/,           // only open orders are in this one
  'SCAN pay_orders': /state = 'orphan'/,                                // every three hours
  'SCAN cup_book': /AS coins FROM cup_book$/,                           // the sum of everything too: once an hour, two or three rows a player of a cup
  'SCAN match_breaker': /match_breaker/,                                // five rows at most, one a reason
};

describe('every statement goes to the rows it needs', () => {
  test('no whole table that grows, but for the ones named here', async () => {
    const all = await statements();
    assert.ok(all.length > 20);
    for (const [db, sql] of all) {
      for (const line of wholeTables(db, sql)) assert.ok(MAY[line]?.test(sql), `${line}\n${sql}`);
    }
  });
  test('the plan is read right: a statement that does read everything is seen', () => {
    const w = world();
    assert.deepEqual(wholeTables(w.db, 'SELECT SUM(d) FROM ledger'), ['SCAN ledger']);
    assert.deepEqual(wholeTables(w.db, 'SELECT SUM(d) FROM ledger WHERE n > ?1'), []);
    assert.deepEqual(wholeTables(w.db, 'SELECT pid, SUM(d) AS d FROM ledger WHERE n > ?1 GROUP BY pid'), ['SCAN ledger USING INDEX ledger_pid']);
  });
});
