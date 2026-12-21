// THE INBOX's hooks in wa-admin (src/notify.js noteRows; README THE INBOX): with the setting notes
// on, each money change of the panel writes its note, in its own guarded batch, to the account the
// player uses now; refused changes write none; with notes off every batch is exactly the batch
// without the INBOX. DELETE removes the deleted id's INBOX rows once the delete is in, and a missing
// table never fails it.
import assert from 'node:assert/strict';
import { after, before, test } from 'node:test';
import { DAY, ORDERS_WATCHED_FROM } from '../../src/config.js';
import { NOTES_TABLES } from '../../src/notify.js';
import { MIN, NOTES_GONE, Player, T0, clock, fakePay, give, hello, makeKeys, post, q, q1 } from '../../test/helpers.mjs';
import { adminEnv, loggedIn, newOp } from './helpers.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(24);
});
after(() => clock.restore());

const NOTE_SQL = /^\s*INSERT INTO notes\b/;
const INBOX_TABLE = new RegExp(`\\b(${NOTES_TABLES.join('|')})\\b`);
let ips = 0;
const player = (name) => new Player(name, { ip: `192.0.2.${(++ips % 200) + 1}` });

function recordBatches(env) {
  const seen = [];
  const batch = env.DB.batch.bind(env.DB);
  env.DB.batch = async (list) => {
    seen.push(list.map((s) => s.sql));
    return batch(list);
  };
  return seen;
}

// One of each money change of the panel that writes a note.
async function scenario(env) {
  env.TRANZUPI_KEY = 'k-test';
  const [z, y, x, w] = ['ZED', 'YAN', 'XAV', 'WEN'].map(player);
  const rec = {};
  for (const p of [z, y, x, w]) {
    const r = await hello(env, p);
    assert.equal(r.status, 200, JSON.stringify(r.body));
    rec[p.name] = r.body.recovery;
  }
  give(env, z, 100, 300);
  give(env, y, 100, 0);
  give(env, x, 0, 100);
  const owner = await loggedIn(env, 'owner');
  const ok = async (path, body) => {
    const r = await owner.post(path, { ...body, op: newOp() });
    assert.equal(r.status, 200, `${path} ${JSON.stringify(r.body)}`);
    return r.body;
  };
  const ask = async (p) => {
    const r = await post(env, p, '/v1/withdraw', { upi: 'player@ybl', amount: 100 });
    assert.equal(r.status, 200, JSON.stringify(r.body));
    return r.body.wid;
  };
  const w1 = await ask(z);
  const w2 = await ask(z);
  await ok('withdrawals/answer', { wid: w1, action: 'paid', note: 'UTR 1' });
  await ok('withdrawals/answer', { wid: w2, action: 'rejected', note: 'wrong UPI ID' });
  await ok('withdrawals/bounced', { wid: w1, note: 'the bank sent it back' });
  // refused: answered already, so no change and no note
  assert.equal((await owner.post('withdrawals/answer', { wid: w2, action: 'paid', note: 'x', op: newOp() })).status, 409);
  await ok('user/coins', { id: y.id, action: 'add', wallet: 'deposit', amount: 20, reason: 'goodwill' });
  await ok('user/coins', { id: z.id, action: 'minus', wallet: 'winning', amount: 5, reason: 'correction' });
  assert.equal((await owner.post('user/coins', { id: y.id, action: 'minus', wallet: 'deposit', amount: 10000, reason: 'x', op: newOp() })).status, 409);
  const open = q1(env, 'SELECT COUNT(*) AS n FROM accounts WHERE closed = 0').n;
  await ok('bonus', { amount: 1, wallet: 'deposit', reason: 'thank you', once: false, expect: open });
  const room = await post(env, z, '/v1/t/create', { code: '123456', name: 'ROOM', size: 1, fee: 10, rules: '', public: true, pw: false });
  assert.equal((await post(env, y, `/v1/t/${room.body.tid}/join`)).status, 200);
  await ok('rooms/refund', { tid: room.body.tid, reason: 'the match server failed' });
  // an old coin order of y, paid by hand
  const gw = fakePay();
  let oid;
  try {
    oid = (await post(env, y, '/v1/buy', { pack: 'p10' })).body.oid;
  } finally {
    gw.restore();
  }
  const made = ORDERS_WATCHED_FROM - DAY;
  q(env, "UPDATE pay_orders SET created = ?, expires = ?, state = 'failed', failed_at = ?, next_check = 0 WHERE oid = ?", made, made + 3 * MIN, made + MIN, oid);
  q(env, 'UPDATE accounts SET created = ? WHERE id = ?', made - DAY, y.id);
  const adds = q1(env, "SELECT COUNT(*) AS n FROM ledger WHERE pid = ? AND kind = 'admin' AND d > 0 AND at >= ?", y.id, made).n;
  await ok('orders/credit', { oid, note: 'seen in the payment dashboard', utr: 'UTR555', adds });
  // x moves to w's phone with a withdrawal waiting; deleting x returns it to w
  const w3 = await ask(x);
  assert.equal((await post(env, w, '/v1/recover', { code: rec.XAV })).status, 200);
  await ok('user/delete', { id: x.id, reason: 'left', confirm: 'XAV' });
  return { z, y, x, w, w1, w2, w3, oid, tid: room.body.tid };
}

test('notes on: each money change of the panel writes its note to the account the player uses now; refused ones none', { skip: NOTES_GONE }, async () => {
  clock.set(T0);
  const env = adminEnv({ TEST_MODE: 'false' }, { signup_bonus: 0, withdraw_min_bought: 0, notes: true });
  const { z, y, x, w, w1, w2, w3, oid, tid } = await scenario(env);
  const rows = q(env, 'SELECT pid, kind, ref, num, push, next_at - at AS wait FROM notes ORDER BY n');
  const bonus = rows.filter((r) => r.kind === 'bonus_all');
  assert.deepEqual(
    rows.filter((r) => r.kind !== 'bonus_all').map((r) => [r.pid, r.kind, r.ref.startsWith('L') ? 'L' : r.ref, r.num, r.wait]),
    [
      [z.id, 'wd_paid', w1, 100, 600000],
      [z.id, 'wd_back', w2, 100, 600000],
      [z.id, 'wd_bounced', w1, 100, 600000],
      [y.id, 'coins_add', 'L', 20, 600000],
      [z.id, 'diamonds_minus', 'L', 5, 600000],
      [y.id, 'room_refund', tid, 10, 0],
      [y.id, 'paid', oid, 10, 0],
      [w.id, 'wd_back', w3, 100, 600000],
    ],
  );
  assert.deepEqual(bonus.map((r) => r.num), bonus.map(() => 1));
  assert.ok(bonus.some((r) => r.pid === z.id) && bonus.some((r) => r.pid === y.id));
  assert.ok(rows.every((r) => r.push === 2), 'no phone: no alert');
  assert.equal(q1(env, 'SELECT COUNT(*) AS n FROM notes WHERE pid = ?', x.id).n, 0, 'the deleted id keeps no INBOX row');
});

test('notes off: every batch of the panel is exactly the batch without the INBOX, with its tables or without them', async () => {
  const runs = {};
  for (const mode of NOTES_GONE ? ['off', 'gone'] : ['on', 'off', 'gone']) {
    clock.set(T0);
    ips = 0;
    const env = adminEnv({ TEST_MODE: 'false' }, { signup_bonus: 0, withdraw_min_bought: 0, notes: mode === 'on' });
    if (mode === 'gone') for (const t of NOTES_TABLES) env.DB.db.exec(`DROP TABLE IF EXISTS ${t}`);
    const seen = recordBatches(env);
    await scenario(env);
    runs[mode] = seen.filter((b) => !b.every((sql) => /^\s*DELETE FROM (notes|push_devices|note_prefs) WHERE pid = \?1$/.test(sql)));
    if (mode !== 'on') assert.deepEqual(seen.flat().filter((sql) => INBOX_TABLE.test(sql)).filter((sql) => !/^\s*DELETE FROM/.test(sql)), [], `${mode}: no write but DELETE's cleanup`);
  }
  if (runs.on) assert.deepEqual(runs.off, runs.on.map((b) => b.filter((sql) => !NOTE_SQL.test(sql))), 'off = on without its note statements');
  assert.deepEqual(runs.gone, runs.off, 'the same without the tables');
});
