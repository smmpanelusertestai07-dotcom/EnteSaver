// WITHDRAWALS (SERVER.txt ADMIN PANEL): the list, PAID (an optional note) and REJECT (a reason;
// the coins back to WINNING in the same batch), answered once whoever taps first, the coins of a
// player who moved to a new phone going back to that phone, and what the player reads in /v1/tx.
import assert from 'node:assert/strict';
import { after, before, describe, test } from 'node:test';
import { MIN, Player, T0, audit, bought, buyCoins, challenge, clock, get, give, hello, makeKeys, post, q, q1, startWith, sweep, wallet } from '../../test/helpers.mjs';
import { CLAIM_WAIT, DAY, WITHDRAW_WAIT } from '../../src/config.js';
import { GIFTS_SEEN_D } from '../src/withdrawals.js';
import { istTime } from '../../src/util.js';
import { BACK_NOTES } from '../../src/withdraw.js';
import { adminEnv, loggedIn, logRows, newOp } from './helpers.mjs';
import { openPage } from './page.mjs';

before(async () => {
  clock.set(T0);
  await makeKeys(20);
});
after(() => clock.restore());

const freshEnv = () => {
  clock.set(T0);
  return adminEnv({ TEST_MODE: 'false' });
};
// The same with the automatic return on (the Worker variable WITHDRAW_AUTO_RETURN): a request made
// from then on comes back by itself and its player may cancel it, so it is CLAIMed before it is paid.
const autoEnv = () => {
  clock.set(T0);
  return adminEnv({ TEST_MODE: 'false', WITHDRAW_AUTO_RETURN: 'true' });
};

let ips = 0;
// A player with `win` WINNING (and `deposit` DEPOSIT) coins who asks to withdraw `amount` to `upi`
// (after buying the pack `buy` first, when given).
async function requester(env, name, { win = 150, deposit = 0, upi = 'player@okaxis', amount = 100, buy = '' } = {}) {
  const p = new Player(name, { ip: `198.51.100.${++ips % 200}` });
  const h = await hello(env, p);
  assert.equal(h.status, 200, JSON.stringify(h.body));
  give(env, p, deposit, win);
  if (buy) await buyCoins(env, p, buy);
  const r = await post(env, p, '/v1/withdraw', { upi, amount });
  assert.equal(r.status, 200, JSON.stringify(r.body));
  return { p, wid: r.body.wid, recovery: h.body.recovery };
}

const answer = (b, wid, action, note, op = newOp()) => b.post('withdrawals/answer', { wid, action, note, op });

describe('the list', () => {
  test('waiting requests oldest first, with the player, the UPI id, the coins, what the player bought and the counts; the others newest first', async () => {
    const env = freshEnv();
    const made = [];
    for (const [i, upi] of ['first@ybl', 'second@okicici', 'third@paytm'].entries()) {
      clock.set(T0 + i * MIN);
      made.push(await requester(env, `W${i + 1}`, { upi, buy: ['', 'p50', 'p10'][i] }));
    }
    const b = await loggedIn(env);
    const r = await b.get('withdrawals');
    assert.equal(r.status, 200);
    // (the automatic return is off, the default: each waits for the owner's answer, until 0)
    assert.deepEqual(r.body.list, made.map(({ p, wid }, i) => ({
      wid, pid: p.id, name: `W${i + 1}`, player: 'open', upi: ['first@ybl', 'second@okicici', 'third@paytm'][i], amount: 100,
      state: 'requested', created: T0 + i * MIN, done_at: 0, note: '', by: '', bought_inr: ['0.00', '50.00', '10.00'][i],
      claimed_at: 0, claimed_by: '', until: 0, result: '', auto_return: 0, bounced_at: 0, bounced_by: '',
      gifts_in: 0, gifts_from: 0, won: 0, won_free: 0, marks: [], loser: null, gifts_losers: 0, no_shows: 0,
      ban: null, ban_before: false,
    })));
    assert.equal(r.body.next, null);
    assert.deepEqual(r.body.counts, { requested: { n: 3, coins: 300 }, paid: { n: 0, coins: 0 }, rejected: { n: 0, coins: 0 } });
    await answer(b, made[0].wid, 'paid', 'UTR 1');
    const all = await b.get('withdrawals', { state: 'all' });
    assert.deepEqual(all.body.list.map((x) => [x.wid, x.state]), [[made[2].wid, 'requested'], [made[1].wid, 'requested'], [made[0].wid, 'paid']]);
    assert.deepEqual((await b.get('withdrawals', { state: 'paid' })).body.list.map((x) => x.wid), [made[0].wid]);
    assert.deepEqual((await b.get('withdrawals', { state: 'rejected' })).body.list, []);
    assert.deepEqual((await b.get('withdrawals', { state: 'done' })).body, { ok: false, err: 'bad', field: 'state', msg: 'No such state.' });
  });

  test('a ban of its player is shown: the one that holds longest, or that there was one for fair play; it holds nothing back', async () => {
    const env = freshEnv();
    const s = Math.floor(T0 / 1000);
    const all = [];
    for (const t of ['FREE', 'AIM', 'BOTH', 'ENDED', 'LIFTED', 'NAME']) all.push(await requester(env, t));
    const [free, aim, both, ended, lifted, name] = all;
    let n = 0;
    const auto = (x, reason, until, off = 0) => q(env, `INSERT INTO match_actions (report, account, at, reason, level, until, lifted) VALUES (?, ?, ?, ?, 1, ?, ?)`, `r:${++n}`, x.p.id, T0, reason, until, off);
    const own = (x, reason, until, off = 0) => q(env, "INSERT INTO player_bans (account, at, until, reason, admin, op, lifted) VALUES (?, ?, ?, ?, 'owner', ?, ?)", x.p.id, T0, until, reason, `op-${++n}`, off);
    auto(aim, 'AIM', s + 86400);
    auto(both, 'FLOOD', s + 7 * 86400);
    own(both, 'cheat', 0);
    auto(ended, 'AIM', s - 5);
    auto(lifted, 'AIM', 0, 1);
    own(lifted, 'cheat', 0, 1);
    own(name, 'name', s - 5);
    const b = await loggedIn(env);
    const { list } = (await b.get('withdrawals')).body;
    const of = (x) => { const w = list.find((l) => l.wid === x.wid); return [w.ban, w.ban_before]; };
    assert.deepEqual(all.map(of), [
      [null, false], [{ until: s + 86400, reason: 'AIM' }, true], [{ until: 0, reason: 'cheat' }, true], [null, true], [null, false], [null, false],
    ]);
    const page = await openPage(env, b, '#/withdrawals');
    const card = (x) => [...page.doc.querySelectorAll('.wd')].find((el) => [...el.querySelectorAll('a')].some((a) => a.getAttribute('href') === `#/user/${x.p.id}`));
    assert.match(page.text(card(both)), /BANNED CHEATING OR HACKS, for good/);
    assert.match(page.text(card(aim)), /BANNED AIM, until /);
    assert.ok([...card(both).querySelectorAll('a')].some((a) => a.getAttribute('href') === `#/report/${both.p.id}`), 'on to his reports and bans');
    assert.match(page.text(card(ended)), /CHECK Had a ban for fair play before/);
    for (const x of [free, lifted, name]) assert.doesNotMatch(page.text(card(x)), /BANNED|fair play/);
    assert.equal((await answer(b, both.wid, 'paid', 'UTR 9')).status, 200, 'it informs only');
  });

  test('50 a page; the cursor goes on exactly where a page ended', async () => {
    const env = freshEnv();
    const { p } = await requester(env, 'MANY');
    // (more requests than one player may make: written straight into the table, for the paging alone)
    for (let i = 0; i < 119; i++) {
      q(env, "INSERT INTO withdrawals (wid, pid, upi, amount, state, created) VALUES (?, ?, 'many@ybl', 100, 'requested', ?)",
        `WD${i.toString(16).toUpperCase().padStart(16, '0')}`, p.id, T0 + (i % 7) * MIN);
    }
    const b = await loggedIn(env);
    const seen = [];
    let after;
    for (let n = 0; n < 5; n++) {
      const r = await b.get('withdrawals', after ? { after } : undefined);
      assert.equal(r.status, 200, JSON.stringify(r.body));
      seen.push(...r.body.list);
      assert.ok(r.body.list.length <= 50);
      after = r.body.next;
      if (!after) break;
    }
    assert.equal(seen.length, 120);
    assert.equal(new Set(seen.map((x) => x.wid)).size, 120, 'no request twice');
    const order = seen.map((x) => [x.created, x.wid]);
    const sorted = [...order].sort((x, y) => x[0] - y[0] || (x[1] < y[1] ? -1 : 1));
    assert.deepEqual(order, sorted, 'oldest first, then by id');
    assert.equal((await b.get('withdrawals', { after: 'nonsense' })).status, 400);
  });
});

describe("the player's gifts and paid-room wins", () => {
  // A player made now (no request yet).
  async function joined(env, name) {
    const p = new Player(name, { ip: `198.51.100.${++ips % 200}` });
    assert.equal((await hello(env, p)).status, 200);
    return p;
  }
  let gifts = 0;
  const gift = async (env, from, to, amount) => {
    const r = await post(env, from, '/v1/gift', { to: to.id, amount, op: `wd_gift_${++gifts}_0123456789` });
    assert.equal(r.status, 200, JSON.stringify(r.body));
  };
  // A paid room of winner's that p joins and loses (both say the winner's team won).
  async function beat(env, winner, p, fee) {
    const tid = await challenge(env, winner, [p], { fee });
    await startWith(env, winner, tid, [[winner, 0], [p, 1]]);
    await post(env, winner, `/v1/t/${tid}/result`, { win_team: 0 });
    assert.equal((await post(env, p, `/v1/t/${tid}/result`, { win_team: 0 })).body.settled, true);
  }

  test(`each request: the coins its player got as gifts (from how many players) and won in paid rooms in ${GIFTS_SEEN_D} days, and what the losers who never bought coins paid in those rooms`, async () => {
    const env = freshEnv();
    clock.set(T0 - 41 * DAY);
    const [w, g, free, buyer] = [await joined(env, 'WINNER'), await joined(env, 'GIVER'), await joined(env, 'FREE'), await joined(env, 'BUYER')];
    give(env, w, 0, 150);
    give(env, free, 20); // (coins an admin added: no purchase)
    bought(env, g, 20); // (only bought coins can be sent)
    clock.set(T0 - 40 * DAY); // before the days the lines look back
    await gift(env, g, w, 10);
    await beat(env, w, free, 10);
    clock.set(T0 - DAY);
    await buyCoins(env, buyer, 'p10');
    await gift(env, g, w, 5);
    await gift(env, g, w, 1);
    await beat(env, w, free, 10);
    await beat(env, w, buyer, 10);
    clock.set(T0);
    const req = await post(env, w, '/v1/withdraw', { upi: 'winner@testbank', amount: 100 });
    assert.equal(req.status, 200, JSON.stringify(req.body));
    const b = await loggedIn(env);
    const [row] = (await b.get('withdrawals')).body.list;
    assert.equal(row.wid, req.body.wid);
    assert.deepEqual([row.gifts_in, row.gifts_from, row.won, row.won_free], [6, 1, 40, 10]);
    audit(env);
  });

  test('a deleted player: all four null; its phone back as a new account: only that account counts', async () => {
    const env = freshEnv();
    const g = await joined(env, 'GIVER');
    bought(env, g, 10);
    const { p, wid } = await requester(env, 'GONE');
    await gift(env, g, p, 5);
    const b = await loggedIn(env);
    const four = async () => {
      const [row] = (await b.get('withdrawals', { state: 'all' })).body.list;
      assert.equal(row.wid, wid);
      return [row.player, row.gifts_in, row.gifts_from, row.won, row.won_free];
    };
    assert.deepEqual(await four(), ['open', 5, 1, 0, 0]);
    const del = await b.post('user/delete', { id: p.id, reason: 'asked to', confirm: 'GONE', op: newOp() });
    assert.equal(del.status, 200, JSON.stringify(del.body));
    assert.deepEqual(await four(), ['deleted', null, null, null, null]);
    clock.add(MIN);
    assert.equal((await hello(env, p)).status, 200); // (the same id, a new account)
    assert.deepEqual(await four(), ['open', 0, 0, 0, 0]);
    audit(env);
  });

  // The review marks (money v3 M12, admin/src/collusion.js): words that only ask the owner to look.
  test('the review marks: the same loser, gifts from a loser, a new UPI ID; COLLUSION_RULES sets the thresholds; a mark changes nothing', async () => {
    const env = freshEnv();
    clock.set(T0 - 6 * DAY); // (after ORDERS_WATCHED_FROM: its coin order is checked and paid)
    const [w, l, f] = [await joined(env, 'WINNER'), await joined(env, 'LOSER'), await joined(env, 'FREE')];
    give(env, w, 0, 300);
    await buyCoins(env, l, 'p50'); // (a buyer: only bought coins can be sent)
    give(env, f, 20); // (coins an admin added: no purchase)
    clock.set(T0 - 4 * DAY);
    for (let i = 0; i < 3; i++) await beat(env, w, l, 10);
    await beat(env, w, f, 10);
    await gift(env, l, w, 5);
    clock.set(T0 - DAY);
    const first = await post(env, w, '/v1/withdraw', { upi: 'winner@okaxis', amount: 100 });
    assert.equal(first.status, 200, JSON.stringify(first.body));
    clock.set(T0);
    const second = await post(env, w, '/v1/withdraw', { upi: 'Other@ybl', amount: 100 });
    assert.equal(second.status, 200, JSON.stringify(second.body));
    const b = await loggedIn(env);
    const rows = async () => Object.fromEntries((await b.get('withdrawals')).body.list.map((x) => [x.wid === first.body.wid ? 'first' : 'second', x]));
    let r = await rows();
    // (the defaults: one player lost 3 of the rooms, gifts from a loser, the second UPI ID is not the first one)
    assert.deepEqual(r.second.marks, ['same_loser', 'gift_loser', 'new_upi']);
    assert.deepEqual(r.second.loser, { pid: l.id, name: 'LOSER', n: 3 });
    assert.equal(r.second.gifts_losers, 5);
    assert.deepEqual([r.second.won, r.second.won_free], [80, 10], 'an eighth of the winnings from a player who never bought coins: under the default 50 %');
    assert.deepEqual(r.first.marks, ['same_loser', 'gift_loser'], 'its UPI ID is the first one');
    // the owner's thresholds (the wa-admin secret COLLUSION_RULES): each field alone, 0 switches a mark off
    env.COLLUSION_RULES = JSON.stringify({ same_loser: 4, gift_loser: 0, free_pct: 10, free_min: 10, new_upi: 0 });
    r = await rows();
    assert.deepEqual([r.first.marks, r.second.marks], [['free_coins'], ['free_coins']]);
    env.COLLUSION_RULES = JSON.stringify({ free_pct: 10, free_min: 11 });
    assert.deepEqual((await rows()).second.marks, ['same_loser', 'gift_loser', 'new_upi'], 'free_min not reached; the other fields keep their defaults');
    // a field that cannot be used keeps its default (and the log names it); text that is not JSON: all defaults
    for (const text of ['{"same_loser": -1}', '{"same_loser": 2.5}', '{"nope": 1}', 'not json', '[]']) {
      env.COLLUSION_RULES = text;
      assert.deepEqual((await rows()).second.marks, ['same_loser', 'gift_loser', 'new_upi'], text);
    }
    delete env.COLLUSION_RULES;
    // a mark holds nothing back: the marked request is paid as any other
    const coins = q1(env, 'SELECT coins, win_coins FROM accounts WHERE id = ?', w.id);
    const paid = await answer(b, second.body.wid, 'paid', 'UTR 2');
    assert.equal(paid.status, 200, JSON.stringify(paid.body));
    assert.deepEqual(q1(env, 'SELECT coins, win_coins FROM accounts WHERE id = ?', w.id), coins);
    // the window: 30 days after those rooms and that gift, only the UPI ID mark is left
    clock.set(T0 - 4 * DAY + GIFTS_SEEN_D * DAY + MIN);
    await b.login(); // (a new session: the first one ended long ago)
    r = (await b.get('withdrawals', { state: 'all' })).body.list.find((x) => x.wid === second.body.wid);
    assert.deepEqual([r.marks, r.loser, r.gifts_losers, r.won], [['new_upi'], null, 0, 0]);
    audit(env);
  });

  test('the review mark of a win with nobody of the other side in the match: how many, and what the page says', async () => {
    const env = freshEnv();
    clock.set(T0 - 2 * DAY);
    const [w, a, c] = [await joined(env, 'WINNER'), await joined(env, 'FIRST'), await joined(env, 'SECOND')];
    give(env, w, 0, 200);
    give(env, a, 30);
    give(env, c, 30);
    await beat(env, w, a, 10);
    await beat(env, w, c, 10);
    const r = await post(env, w, '/v1/withdraw', { upi: 'winner@testbank', amount: 100 });
    assert.equal(r.status, 200, JSON.stringify(r.body));
    const b = await loggedIn(env);
    const row = async () => (await b.get('withdrawals')).body.list[0];
    assert.deepEqual([(await row()).marks, (await row()).no_shows], [[], 0], 'both players of each room were there');
    // (as such a room stands in the books: its loser neither came into the match nor said anything)
    const absent = (p) => q(env, 'UPDATE entries SET vote = NULL, voted = 0, beat = (SELECT started FROM challenges c WHERE c.tid = entries.tid) WHERE pid = ?', p.id);
    absent(a);
    assert.deepEqual([(await row()).marks, (await row()).no_shows], [['no_show'], 1]);
    absent(c);
    assert.deepEqual([(await row()).marks, (await row()).no_shows], [['no_show'], 2]);
    const page = await openPage(env, b, '#/withdrawals');
    assert.match(page.text(page.doc.querySelector('.wd')), /CHECK 2 wins in 30 days with nobody of the other side in the match/);
    // he was there but said nothing (his game sent a sign of life), or he said how it ended
    q(env, 'UPDATE entries SET beat = beat + 30000 WHERE pid = ?', a.id);
    q(env, 'UPDATE entries SET vote = 0 WHERE pid = ?', c.id);
    assert.deepEqual([(await row()).marks, (await row()).no_shows], [[], 0]);
    // the owner's threshold: COLLUSION_RULES no_show, 0 switches it off
    absent(a);
    for (const [n, marks] of [[2, []], [0, []], [1, ['no_show']]]) {
      env.COLLUSION_RULES = JSON.stringify({ no_show: n });
      assert.deepEqual((await row()).marks, marks, `no_show ${n}`);
    }
    audit(env);
  });

  test('the review marks of a deleted player: none; the UPI ID mark counts only this life of the account, in any case', async () => {
    const env = freshEnv();
    const { p, wid } = await requester(env, 'TWICE', { upi: 'twice@okaxis', win: 300 });
    const b = await loggedIn(env);
    clock.add(MIN);
    const same = await post(env, p, '/v1/withdraw', { upi: 'TWICE@OKAXIS', amount: 100 });
    assert.equal(same.status, 200, JSON.stringify(same.body));
    const marks = async () => Object.fromEntries((await b.get('withdrawals', { state: 'all' })).body.list.map((x) => [x.wid, x.marks]));
    assert.deepEqual(await marks(), { [wid]: [], [same.body.wid]: [] }, 'the same UPI ID in another case is not a new one');
    const del = await b.post('user/delete', { id: p.id, reason: 'asked to', confirm: 'TWICE', op: newOp() });
    assert.equal(del.status, 200, JSON.stringify(del.body));
    assert.deepEqual(await marks(), { [wid]: [], [same.body.wid]: [] });
    clock.add(MIN);
    assert.equal((await hello(env, p)).status, 200); // (the same id, a new account)
    give(env, p, 0, 100);
    const again = await post(env, p, '/v1/withdraw', { upi: 'new@ybl', amount: 100 });
    assert.equal(again.status, 200, JSON.stringify(again.body));
    assert.deepEqual((await marks())[again.body.wid], [], 'the first withdrawal of this life');
    audit(env);
  });
});

describe('PAID and REJECT', () => {
  test('PAID marks it paid with an optional note; no coins move; the player reads the state and the note', async () => {
    const env = freshEnv();
    const { p, wid } = await requester(env, 'PAYME');
    const before = wallet(env, p);
    const b = await loggedIn(env);
    clock.add(MIN);
    const r = await answer(b, wid, 'paid', '  UTR 412233445566 ');
    assert.deepEqual(r.body, { ok: true, again: false, state: 'paid', back_to: null });
    assert.deepEqual(q1(env, 'SELECT state, note, by, done_at FROM withdrawals WHERE wid = ?', wid), { state: 'paid', note: 'UTR 412233445566', by: 'owner', done_at: T0 + MIN });
    assert.deepEqual(wallet(env, p), before, 'paying by hand moves no coins');
    const tx = (await get(env, p, '/v1/tx')).body.rows[0];
    assert.deepEqual([tx.kind, tx.reason, tx.withdrawal], ['withdraw', 'Withdrawal to player@okaxis (paid)', { upi: 'player@okaxis', state: 'paid', note: 'UTR 412233445566' }]);
    const [row] = logRows(env, 'withdrawal_paid');
    assert.deepEqual([row.user, row.target, row.reason, row.at], ['owner', wid, 'UTR 412233445566', T0 + MIN]);
    assert.deepEqual(row.detail, {
      player: p.id, name: 'PAYME', upi: 'pl***@okaxis', amount: 100, state: { before: 'requested', after: 'paid' }, back_to: null, winning: null,
    });
    const without = await requester(env, 'NONOTE');
    assert.equal((await answer(b, without.wid, 'paid')).body.state, 'paid', 'the note may be left out');
    audit(env);
  });

  test('REJECT needs a reason; the coins go back to WINNING in the same batch and the player reads why', async () => {
    const env = freshEnv();
    const { p, wid } = await requester(env, 'REJECTME', { win: 150, deposit: 7 });
    assert.deepEqual(wallet(env, p), { coins: 57, win_coins: 50, deposit: 7 });
    const b = await loggedIn(env);
    for (const note of [undefined, '', '   ', 'two\nlines', 'x'.repeat(121)]) {
      const r = await answer(b, wid, 'rejected', note);
      assert.deepEqual([r.status, r.body.err, r.body.field], [400, 'bad', 'reason'], JSON.stringify(note));
    }
    assert.equal(q1(env, 'SELECT state FROM withdrawals WHERE wid = ?', wid).state, 'requested', 'nothing happened');
    clock.add(2 * MIN);
    const r = await answer(b, wid, 'rejected', 'UPI ID not found');
    assert.deepEqual(r.body, { ok: true, again: false, state: 'rejected', back_to: p.id });
    assert.deepEqual(wallet(env, p), { coins: 157, win_coins: 150, deposit: 7 }, 'back to WINNING, DEPOSIT untouched');
    assert.deepEqual(q(env, "SELECT pid, d, w, ref, bal, note, at FROM ledger WHERE kind = 'withdraw_back'"), [
      { pid: p.id, d: 100, w: 100, ref: wid, bal: 157, note: 'UPI ID not found', at: T0 + 2 * MIN },
    ]);
    const rows = (await get(env, p, '/v1/tx')).body.rows;
    assert.deepEqual(rows.slice(0, 2).map((x) => [x.kind, x.d, x.w, x.reason, x.withdrawal]), [
      ['withdraw_back', 100, 100, 'Withdrawal rejected: UPI ID not found', { upi: 'player@okaxis', state: 'rejected', note: 'UPI ID not found' }],
      ['withdraw', -100, -100, 'Withdrawal to player@okaxis (rejected)', { upi: 'player@okaxis', state: 'rejected', note: 'UPI ID not found' }],
    ]);
    const [row] = logRows(env, 'withdrawal_rejected');
    assert.deepEqual(row.detail, {
      player: p.id, name: 'REJECTME', upi: 'pl***@okaxis', amount: 100, state: { before: 'requested', after: 'rejected' },
      back_to: p.id, winning: { before: 50, after: 150 },
    });
    assert.equal(row.reason, 'UPI ID not found');
    // the coins are WINNING again: the player may ask again
    assert.equal((await post(env, p, '/v1/withdraw', { upi: 'player@okaxis', amount: 100 })).status, 200);
    audit(env);
  });

  test('a double tap, a retry and a second admin: each request is answered once', async () => {
    const env = freshEnv();
    const { p, wid } = await requester(env, 'ONCE');
    const owner = await loggedIn(env);
    const helper = await loggedIn(env, 'helper', { ip: '203.0.113.9' });
    const op = newOp();
    const first = await answer(owner, wid, 'rejected', 'wrong UPI', op);
    const again = await answer(owner, wid, 'rejected', 'wrong UPI', op);
    assert.deepEqual([first.body.again, again.body.again, again.body.state], [false, true, 'rejected']);
    const late = await answer(helper, wid, 'paid', 'UTR 9');
    assert.deepEqual([late.status, late.body.err, late.body.state, late.body.by], [409, 'state', 'rejected', 'owner']);
    assert.match(late.body.msg, /answered already \(REJECTED by owner\)/);
    assert.equal(q(env, "SELECT COUNT(*) AS n FROM ledger WHERE kind = 'withdraw_back'")[0].n, 1, 'one refund');
    assert.equal(logRows(env, 'withdrawal_rejected').length, 1);
    assert.equal(logRows(env, 'withdrawal_paid').length, 0);
    assert.equal(wallet(env, p).win_coins, 150);
    // the same token sent for another request is refused, not taken as that one's answer
    const other = await requester(env, 'OTHER');
    const misuse = await answer(owner, other.wid, 'rejected', 'wrong UPI', op);
    assert.deepEqual([misuse.status, misuse.body.err], [409, 'op']);
    assert.equal(q1(env, 'SELECT state FROM withdrawals WHERE wid = ?', other.wid).state, 'requested');
    // two admins at the same moment, PAID against REJECT: exactly one wins, the coins follow it; the
    // other is told who answered, and how (in the panel's words)
    const [x, y] = await Promise.all([answer(owner, other.wid, 'paid', 'UTR 7'), answer(helper, other.wid, 'rejected', 'duplicate')]);
    assert.deepEqual([x.status, y.status].sort(), [200, 409]);
    const won = x.status === 200 ? 'paid' : 'rejected';
    assert.equal((x.status === 409 ? x : y).body.msg, `This request was answered already (${won === 'paid' ? 'PAID by owner' : 'REJECTED by helper'}).`);
    assert.equal(q1(env, 'SELECT state FROM withdrawals WHERE wid = ?', other.wid).state, won);
    assert.equal(wallet(env, other.p).win_coins, won === 'rejected' ? 150 : 50);
    audit(env);
  });

  test('a player who moved to a new phone since the request gets the coins back there; with that account gone, only PAID is left', async () => {
    const env = freshEnv();
    const a = await requester(env, 'OLDPHONE', { win: 250 });
    const second = await post(env, a.p, '/v1/withdraw', { upi: 'player@okaxis', amount: 100 });
    assert.equal(second.status, 200);
    const fresh = new Player('NEWPHONE', { ip: '198.51.100.250' });
    await hello(env, fresh);
    const moved = await post(env, fresh, '/v1/recover', { code: a.recovery });
    assert.equal(moved.status, 200, JSON.stringify(moved.body));
    assert.deepEqual([wallet(env, a.p), wallet(env, fresh)], [{ coins: 0, win_coins: 0, deposit: 0 }, { coins: 50, win_coins: 50, deposit: 0 }]);
    const b = await loggedIn(env);
    const list = (await b.get('withdrawals')).body.list;
    assert.deepEqual(list.map((x) => [x.name, x.player]), [['OLDPHONE', 'moved'], ['OLDPHONE', 'moved']]);
    const r = await answer(b, a.wid, 'rejected', 'name does not match');
    assert.deepEqual(r.body, { ok: true, again: false, state: 'rejected', back_to: fresh.id });
    assert.deepEqual(wallet(env, fresh), { coins: 150, win_coins: 150, deposit: 0 }, 'on the phone the player uses now');
    assert.deepEqual(wallet(env, a.p), { coins: 0, win_coins: 0, deposit: 0 }, 'not on the closed account');
    const tx = (await get(env, fresh, '/v1/tx')).body.rows[0];
    assert.deepEqual([tx.kind, tx.reason], ['withdraw_back', 'Withdrawal rejected: name does not match']);
    assert.equal(logRows(env, 'withdrawal_rejected')[0].detail.back_to, fresh.id);
    audit(env);
    // the new account is deleted: the second request has nowhere to go back to
    const del = await b.post('user/delete', { id: fresh.id, reason: 'test', confirm: 'NEWPHONE', op: newOp() });
    assert.equal(del.status, 200, JSON.stringify(del.body));
    const gone = await answer(b, second.body.wid, 'rejected', 'too late');
    assert.deepEqual([gone.status, gone.body.err, gone.body.msg], [409, 'gone', "The player's account is gone, so the diamonds cannot go back: mark it PAID if you paid it, or leave it."]);
    assert.equal(q1(env, 'SELECT state FROM withdrawals WHERE wid = ?', second.body.wid).state, 'requested');
    assert.equal((await answer(b, second.body.wid, 'paid', 'paid by hand')).body.state, 'paid');
    audit(env);
  });

  test('bad input is refused before anything changes', async () => {
    const env = freshEnv();
    const { wid } = await requester(env, 'INPUT');
    const b = await loggedIn(env);
    const cases = [
      [{ wid: 'WD123', action: 'paid', op: newOp() }, 'wid'],
      [{ wid: wid.toLowerCase(), action: 'paid', op: newOp() }, 'wid'],
      [{ wid, action: 'done', op: newOp() }, 'action'],
      [{ wid, action: 'paid' }, 'op'],
      [{ wid, action: 'paid', op: 'short' }, 'op'],
      [{ wid, action: 'paid', op: newOp(), note: 'x'.repeat(121) }, 'note'],
      [{ wid, action: 'paid', op: newOp(), note: 7 }, 'note'],
    ];
    for (const [body, field] of cases) {
      const r = await b.post('withdrawals/answer', body);
      assert.deepEqual([r.status, r.body.err, r.body.field], [400, 'bad', field], JSON.stringify(body));
    }
    const none = await answer(b, 'WD0000000000000000', 'paid');
    assert.deepEqual([none.status, none.body.err], [404, 'none']);
    assert.equal(q(env, 'SELECT COUNT(*) AS n FROM admin_log WHERE action LIKE ?', 'withdrawal%')[0].n, 0);
  });

  test('a name and a UPI id that look like markup come back as plain data', async () => {
    const env = freshEnv();
    const { p, wid } = await requester(env, 'X');
    const evil = '<img src=x onerror=alert(1)>';
    q(env, 'UPDATE accounts SET name = ? WHERE id = ?', evil, p.id);
    q(env, 'UPDATE withdrawals SET upi = ? WHERE wid = ?', '"><script>alert(2)</script>@x', wid);
    const b = await loggedIn(env);
    const r = await b.get('withdrawals');
    assert.equal(r.headers.get('content-type'), 'application/json; charset=utf-8');
    assert.deepEqual([r.body.list[0].name, r.body.list[0].upi], [evil, '"><script>alert(2)</script>@x']);
    await answer(b, wid, 'rejected', '<b>no</b>');
    assert.equal(logRows(env, 'withdrawal_rejected')[0].detail.name, evil);
    assert.equal((await get(env, p, '/v1/tx')).body.rows[0].reason, 'Withdrawal rejected: <b>no</b>');
  });
});

// CLAIM (MONEY_AUTO W3; withdrawals.js claim): "I am paying this one now", pressed before paying.
// Once claimed, nothing but its claimer's answer changes the request: its player cannot cancel it,
// the cron does not return it before CLAIM_WAIT after the claim, a DELETE of its account waits,
// another admin can neither claim nor answer it; so the owner never pays a request whose diamonds
// went back, and two admins never pay one. A request made with the automatic return on shows its
// UPI ID and takes PAID only once claimed. Every test that moves coins ends with audit().
const claimCall = (b, wid, op = newOp()) => b.post('withdrawals/claim', { wid, op });
const requestRow = (env, wid) => q1(env, 'SELECT state, by, note, done_at, claimed_at, claimed_by FROM withdrawals WHERE wid = ?', wid);
const backRows = (env, wid) => q(env, "SELECT pid, d, w FROM ledger WHERE kind = 'withdraw_back' AND ref = ?", wid);
// Makes a request due for the cron's return now (as if made WITHDRAW_WAIT ago).
const makeDue = (env, wid) => q(env, 'UPDATE withdrawals SET created = ? WHERE wid = ?', Date.now() - WITHDRAW_WAIT, wid);
// The race that matters, made to happen: `first` runs until its batch whose SQL has `mark` is about
// to go to D1; there `cut` runs to its end; then that batch goes (test/withdraw_auto.test.mjs has the
// same). -> [first's result, cut's result]
async function cutIn(env, mark, first, cut) {
  const real = env.DB.batch;
  let cutOut;
  let cutRan = false;
  env.DB.batch = async function (list) {
    if (!cutRan && list.some((st) => st.sql.includes(mark))) {
      cutRan = true;
      cutOut = await cut();
    }
    return real.call(this, list);
  };
  try {
    const out = await first();
    assert.ok(cutRan, `a batch with ${mark} ran`);
    return [out, cutOut];
  } finally {
    delete env.DB.batch;
  }
}
// The same, with `cut` run right after that batch, before `first` goes on.
async function cutAfter(env, mark, first, cut) {
  const real = env.DB.batch;
  let cutOut;
  let cutRan = false;
  env.DB.batch = async function (list) {
    const out = await real.call(this, list);
    if (!cutRan && list.some((st) => st.sql.includes(mark))) {
      cutRan = true;
      cutOut = await cut();
    }
    return out;
  };
  try {
    const res = await first();
    assert.ok(cutRan, `a batch with ${mark} ran`);
    return [res, cutOut];
  } finally {
    delete env.DB.batch;
  }
}
// The marks of the batches that change a request: the claim, an admin's answer, the player's cancel,
// the cron's return.
const CLAIM_MARK = "'withdrawal_claimed'";
const ANSWER_MARK = "THEN 'withdrawal_paid'";
const PLAYER_CANCEL = "by = 'PLAYER'";
const CRON_RETURN = "by = 'SERVER'";
const cancel = (env, p, wid) => post(env, p, '/v1/withdraw/cancel', { wid });
async function turns(n) {
  for (let i = 0; i < n; i++) await new Promise((r) => setImmediate(r));
}

describe('CLAIM: "I am paying this one now", before paying', () => {
  test('claimed: its player cannot cancel it, the cron does not return it, the list and the player say so; PAID then answers it as before', async () => {
    const env = autoEnv();
    const { p, wid } = await requester(env, 'CLAIMME');
    const before = wallet(env, p);
    const b = await loggedIn(env);
    clock.add(60 * MIN);
    const op = newOp();
    const r = await claimCall(b, wid, op);
    // an hour after the request: its return stays WITHDRAW_WAIT after it was made (a claim never brings it closer)
    assert.deepEqual(r.body, {
      ok: true, again: false, state: 'requested', claimed_at: T0 + 60 * MIN, claimed_by: 'owner', until: T0 + WITHDRAW_WAIT, upi: 'player@okaxis', amount: 100,
    }, 'where to pay and how much');
    assert.deepEqual(requestRow(env, wid), { state: 'requested', by: '', note: '', done_at: 0, claimed_at: T0 + 60 * MIN, claimed_by: 'owner' });
    const [row] = logRows(env, 'withdrawal_claimed');
    assert.deepEqual([row.user, row.target, row.reason, row.at], ['owner', wid, '', T0 + 60 * MIN]);
    assert.deepEqual(row.detail, { player: p.id, name: 'CLAIMME', upi: 'pl***@okaxis', amount: 100, until: { before: T0 + WITHDRAW_WAIT, after: T0 + WITHDRAW_WAIT } });
    // the same op again (the answer was lost): the same answer, nothing more
    assert.deepEqual((await claimCall(b, wid, op)).body, { ...r.body, again: true });
    assert.equal(logRows(env, 'withdrawal_claimed').length, 1);
    // the list: who is paying it, since when, and when it would come back by itself
    const listed = (await b.get('withdrawals')).body.list[0];
    assert.deepEqual([listed.wid, listed.claimed_at, listed.claimed_by, listed.until, listed.result, listed.upi, listed.auto_return],
      [wid, T0 + 60 * MIN, 'owner', T0 + WITHDRAW_WAIT, '', 'player@okaxis', 1]);
    assert.deepEqual((await b.get('user', { id: p.id })).body.account.claimed, 1);
    // the player reads "Being paid now", without CANCEL; a cancel sent all the same is refused
    const line = (await get(env, p, '/v1/tx')).body.rows[0].withdrawal;
    assert.deepEqual(line, {
      upi: 'player@okaxis', state: 'requested', until: T0 + WITHDRAW_WAIT, cancel: false,
      note: `Being paid now. If it is not paid by ${istTime(T0 + WITHDRAW_WAIT)}, your diamonds come back by themselves.`,
    });
    const cx = await cancel(env, p, wid);
    assert.deepEqual([cx.status, cx.body.err, cx.body.until], [409, 'claimed', T0 + WITHDRAW_WAIT]);
    assert.deepEqual(wallet(env, p), before, 'nothing came back');
    // PAID right after paying: as always, no coins move; the cron never returns it
    clock.add(5 * MIN);
    assert.deepEqual((await answer(b, wid, 'paid', 'UTR 55')).body, { ok: true, again: false, state: 'paid', back_to: null });
    clock.set(T0 + WITHDRAW_WAIT + CLAIM_WAIT);
    await sweep(env);
    assert.deepEqual(requestRow(env, wid), { state: 'paid', by: 'owner', note: 'UTR 55', done_at: T0 + 65 * MIN, claimed_at: T0 + 60 * MIN, claimed_by: 'owner' });
    assert.deepEqual(wallet(env, p), before);
    await b.login(); // (a session lasts 12 hours at most)
    const paid = (await b.get('withdrawals', { state: 'paid' })).body.list[0];
    assert.deepEqual([paid.claimed_by, paid.until, paid.result], ['owner', 0, 'paid']);
    assert.deepEqual((await b.get('user', { id: p.id })).body.account.claimed, 0);
    audit(env);
  });

  test('claimed near the end: back no sooner than CLAIM_WAIT after the claim, "not paid in time"; the list and the books say what happened', async () => {
    const env = autoEnv();
    const { p, wid } = await requester(env, 'LATECLAIM');
    const before = wallet(env, p);
    const at = T0 + WITHDRAW_WAIT - 60 * MIN;
    clock.set(at);
    const b = await loggedIn(env);
    const until = at + CLAIM_WAIT;
    const r = await claimCall(b, wid);
    assert.deepEqual([r.status, r.body.claimed_at, r.body.until], [200, at, until]);
    assert.deepEqual(logRows(env, 'withdrawal_claimed')[0].detail.until, { before: T0 + WITHDRAW_WAIT, after: until }, 'the claim moved the return');
    for (const t of [T0 + WITHDRAW_WAIT, until - 1]) {
      clock.set(t);
      await sweep(env);
      assert.equal(requestRow(env, wid).state, 'requested', `still the owner's to pay at ${t - T0}`);
    }
    clock.set(until);
    await sweep(env);
    assert.deepEqual(requestRow(env, wid), { state: 'rejected', by: 'SERVER', note: BACK_NOTES.claimed, done_at: until, claimed_at: at, claimed_by: 'owner' });
    assert.deepEqual(wallet(env, p), { coins: before.coins + 100, win_coins: before.win_coins + 100, deposit: before.deposit }, 'back to WINNING, once');
    assert.equal(backRows(env, wid).length, 1);
    await b.login();
    const listed = (await b.get('withdrawals', { state: 'rejected' })).body.list[0];
    assert.deepEqual([listed.by, listed.result, listed.until, listed.claimed_by, listed.note], ['SERVER', 'returned', 0, 'owner', BACK_NOTES.claimed]);
    // the books read as the player reads it: "not paid", never "rejected" (the owner refused nothing)
    assert.deepEqual((await b.get('ledger', { ref: wid })).body.list.map((x) => [x.kind, x.reason]), [
      ['withdraw_back', 'Withdrawal not paid in time: diamonds returned'],
      ['withdraw', 'Withdrawal to player@okaxis (not paid)'],
    ]);
    // it cannot be claimed any more: "Do not pay it"
    const late = await claimCall(b, wid);
    assert.deepEqual([late.status, late.body.err, late.body.state, late.body.by, late.body.result], [409, 'state', 'rejected', 'SERVER', 'returned']);
    assert.equal(late.body.msg, 'Not paid in time: its diamonds went back to the player by themselves. Do not pay it.');
    audit(env);
  });

  test('claimed once: another admin, and the same admin in another tab, are told who is paying it; an answered request says how it ended', async () => {
    const env = autoEnv();
    const { p, wid } = await requester(env, 'ONECLAIM');
    const owner = await loggedIn(env);
    const helper = await loggedIn(env, 'helper', { ip: '203.0.113.9' });
    clock.add(MIN);
    // two admins at the same moment: one claims it, the other is told who
    const [x, y] = await Promise.all([claimCall(owner, wid), claimCall(helper, wid)]);
    assert.deepEqual([x.status, y.status].sort(), [200, 409]);
    const [won, lost] = x.status === 200 ? [x, y] : [y, x];
    const who = won.body.claimed_by;
    const [payer, other] = who === 'owner' ? [owner, helper] : [helper, owner];
    assert.deepEqual([lost.body.upi, lost.body.amount], [undefined, undefined], 'where to pay: only for the claimer');
    assert.deepEqual([lost.body.err, lost.body.by, lost.body.at, lost.body.until], ['claimed', who, T0 + MIN, T0 + WITHDRAW_WAIT]);
    assert.equal(lost.body.msg, `${who} is paying this request (since ${istTime(T0 + MIN)}): leave it to them.`);
    // the same admin with a new token (another tab, a reload): told it is theirs to pay
    const mine = await claimCall(payer, wid);
    assert.deepEqual([mine.status, mine.body.err, mine.body.by], [409, 'claimed', who]);
    assert.equal(mine.body.msg, `You are paying this request already (since ${istTime(T0 + MIN)}): pay it, then press PAID.`);
    assert.equal(logRows(env, 'withdrawal_claimed').length, 1);
    assert.deepEqual([requestRow(env, wid).claimed_at, requestRow(env, wid).claimed_by], [T0 + MIN, who]);
    // the token of one claim sent for another request is refused, not taken as that one's claim
    const two = await requester(env, 'TWO');
    const op = newOp();
    assert.equal((await claimCall(owner, two.wid, op)).status, 200);
    clock.add(MIN); // (the lists sort by when a request was made: three is the newer)
    const three = await requester(env, 'THREE');
    const misuse = await claimCall(owner, three.wid, op);
    assert.deepEqual([misuse.status, misuse.body.err], [409, 'op']);
    assert.equal(requestRow(env, three.wid).claimed_at, 0);
    // the other admin can answer it neither way while the claim holds: told who is paying it
    for (const action of ['paid', 'rejected']) {
      const no = await answer(other, wid, action, 'by hand');
      assert.deepEqual([no.status, no.body.err, no.body.by, no.body.at], [409, 'claimed', who, T0 + MIN], action);
      assert.equal(no.body.msg, `${who} is paying this request (since ${istTime(T0 + MIN)}): leave it to them.`);
    }
    assert.equal(requestRow(env, wid).state, 'requested');
    // answered: paid by its claimer, rejected by its claimer, cancelled by its player
    assert.equal((await answer(payer, wid, 'paid', 'UTR 1')).status, 200);
    const paid = await claimCall(other, wid);
    assert.deepEqual([paid.status, paid.body.err, paid.body.state, paid.body.by, paid.body.result], [409, 'state', 'paid', who, 'paid']);
    assert.equal(paid.body.msg, `This request was answered already (PAID by ${who}).`);
    assert.equal((await answer(owner, two.wid, 'rejected', 'name does not match')).status, 200, 'its claimer can still reject it');
    const rej = await claimCall(helper, two.wid);
    assert.deepEqual([rej.status, rej.body.result, rej.body.msg], [409, 'rejected', 'This request was answered already (REJECTED by owner).']);
    assert.equal((await cancel(env, three.p, three.wid)).status, 200);
    const gone = await claimCall(owner, three.wid);
    assert.deepEqual([gone.status, gone.body.state, gone.body.by, gone.body.result], [409, 'rejected', 'PLAYER', 'cancelled']);
    assert.equal(gone.body.msg, 'The player cancelled this request: its diamonds went back to the player. Do not pay it.');
    assert.deepEqual((await owner.get('withdrawals', { state: 'rejected' })).body.list.map((w) => [w.wid, w.result]), [[three.wid, 'cancelled'], [two.wid, 'rejected']]);
    assert.deepEqual((await owner.get('ledger', { ref: three.wid })).body.list.map((w) => w.reason), [
      'Withdrawal cancelled by you: diamonds returned', 'Withdrawal to player@okaxis (cancelled)',
    ], 'the books read the cancel as the player does');
    assert.deepEqual([wallet(env, p).win_coins, wallet(env, two.p).win_coins, wallet(env, three.p).win_coins], [50, 150, 150]);
    audit(env);
  });

  test('with the automatic return on, the panel shows where to pay only once the request is claimed; PAID needs that CLAIM, REJECT does not', async () => {
    const env = autoEnv();
    const { p, wid } = await requester(env, 'HIDDEN');
    const two = await requester(env, 'HIDDENTWO');
    const b = await loggedIn(env);
    // waiting unclaimed (its player may still cancel it, the cron may still return it): no UPI ID in the list, on the user page, in the books
    const listed = (await b.get('withdrawals')).body.list.find((w) => w.wid === wid);
    assert.deepEqual([listed.upi, listed.auto_return, listed.until, listed.amount, listed.claimed_at], [null, 1, T0 + WITHDRAW_WAIT, 100, 0]);
    const page = (await b.get('user', { id: p.id })).body;
    assert.deepEqual(page.withdrawals.map((w) => [w.wid, w.upi, w.auto_return, w.until]), [[wid, null, 1, T0 + WITHDRAW_WAIT]]);
    const books = async () => (await b.get('ledger', { ref: wid })).body.list.map((x) => x.reason);
    assert.deepEqual(await books(), ['Withdrawal to UPI (requested)']);
    // PAID before CLAIM: refused in words, nothing changes
    clock.add(MIN);
    const early = await answer(b, wid, 'paid', 'UTR 3');
    assert.deepEqual([early.status, early.body.err, early.body.until], [409, 'claim', T0 + WITHDRAW_WAIT]);
    assert.equal(early.body.msg,
      `Press I AM PAYING THIS NOW before you pay this request, then pay it, then press PAID: until then its player can cancel it, and it comes back by itself at ${istTime(T0 + WITHDRAW_WAIT)}.`);
    assert.deepEqual(requestRow(env, wid), { state: 'requested', by: '', note: '', done_at: 0, claimed_at: 0, claimed_by: '' });
    assert.equal(logRows(env, 'withdrawal_paid').length, 0);
    // CLAIM answers where to pay; from then on the panel shows it everywhere
    const c = await claimCall(b, wid);
    assert.deepEqual([c.status, c.body.upi, c.body.amount], [200, 'player@okaxis', 100]);
    assert.equal((await b.get('withdrawals')).body.list.find((w) => w.wid === wid).upi, 'player@okaxis');
    assert.equal((await b.get('user', { id: p.id })).body.withdrawals[0].upi, 'player@okaxis');
    assert.deepEqual(await books(), ['Withdrawal to player@okaxis (requested)']);
    assert.deepEqual((await answer(b, wid, 'paid', 'UTR 3')).body, { ok: true, again: false, state: 'paid', back_to: null });
    // REJECT pays nothing: it needs no claim, the diamonds go back at once
    assert.deepEqual((await answer(b, two.wid, 'rejected', 'name does not match')).body, { ok: true, again: false, state: 'rejected', back_to: two.p.id });
    // a request made while the variable is off (every request made before it, too) shows its UPI ID and takes PAID as before
    delete env.WITHDRAW_AUTO_RETURN;
    const old = await requester(env, 'OLDWAY');
    const row = (await b.get('withdrawals')).body.list.find((w) => w.wid === old.wid);
    assert.deepEqual([row.upi, row.auto_return, row.until], ['player@okaxis', 0, 0]);
    assert.equal((await answer(b, old.wid, 'paid', 'UTR 4')).status, 200);
    audit(env);
  });

  test('a claim CLAIM_WAIT old no longer holds: another admin may claim the request again and answer it; the first is told who has it now', async () => {
    const env = freshEnv();
    const { wid } = await requester(env, 'STALE');
    const owner = await loggedIn(env);
    assert.equal((await claimCall(owner, wid)).status, 200);
    clock.set(T0 + CLAIM_WAIT - 1);
    const helper = await loggedIn(env, 'helper', { ip: '203.0.113.9' });
    const held = [await claimCall(helper, wid), await answer(helper, wid, 'rejected', 'stale')];
    assert.deepEqual(held.map((r) => [r.status, r.body.err, r.body.by]), [[409, 'claimed', 'owner'], [409, 'claimed', 'owner']], 'still held');
    clock.set(T0 + CLAIM_WAIT);
    const again = await claimCall(helper, wid);
    assert.deepEqual([again.status, again.body.claimed_by, again.body.claimed_at, again.body.upi], [200, 'helper', T0 + CLAIM_WAIT, 'player@okaxis']);
    assert.deepEqual(logRows(env, 'withdrawal_claimed').map((r) => r.user).sort(), ['helper', 'owner']);
    await owner.login(); // (a session lasts 12 hours at most)
    const late = await answer(owner, wid, 'paid', 'UTR 9');
    assert.deepEqual([late.status, late.body.err, late.body.by], [409, 'claimed', 'helper']);
    assert.equal(late.body.msg, `helper is paying this request (since ${istTime(T0 + CLAIM_WAIT)}): leave it to them.`);
    assert.deepEqual((await answer(helper, wid, 'paid', 'UTR 9')).body.state, 'paid');
    audit(env);
  });

  test('PAID or REJECT on a request that came back by itself or that its player cancelled: refused in words; PAID says what to do if it was paid', async () => {
    const env = autoEnv();
    const b = await loggedIn(env);
    const a = await requester(env, 'TOOLATE');
    assert.equal((await claimCall(b, a.wid)).status, 200);
    const x = await requester(env, 'CHANGED');
    assert.equal((await cancel(env, x.p, x.wid)).status, 200);
    clock.set(T0 + WITHDRAW_WAIT);
    await sweep(env);
    assert.deepEqual([requestRow(env, a.wid).by, requestRow(env, a.wid).note], ['SERVER', BACK_NOTES.claimed]);
    await b.login();
    const paid = await answer(b, a.wid, 'paid', 'UTR 5');
    assert.deepEqual([paid.status, paid.body.err, paid.body.state, paid.body.by, paid.body.result], [409, 'state', 'rejected', 'SERVER', 'returned']);
    assert.equal(paid.body.msg,
      "Not paid in time: its diamonds went back to the player by themselves. Do not pay it. If you paid it already, the player has the money and the diamonds: take the diamonds back with MINUS on the player's page.");
    const rej = await answer(b, x.wid, 'rejected', 'wrong UPI');
    assert.deepEqual([rej.status, rej.body.err, rej.body.by, rej.body.result], [409, 'state', 'PLAYER', 'cancelled']);
    assert.equal(rej.body.msg, 'The player cancelled this request: its diamonds went back to the player. Do not pay it.');
    assert.deepEqual([backRows(env, a.wid).length, backRows(env, x.wid).length], [1, 1], 'back once each');
    assert.equal(q(env, "SELECT COUNT(*) AS n FROM admin_log WHERE action IN ('withdrawal_paid', 'withdrawal_rejected')")[0].n, 0);
    audit(env);
  });

  test('bad input is refused before anything changes; an unknown request is 404', async () => {
    const env = freshEnv();
    const { wid } = await requester(env, 'BADCLAIM');
    const b = await loggedIn(env);
    for (const [body, field] of [
      [{ wid: 'WD123', op: newOp() }, 'wid'], [{ wid: wid.toLowerCase(), op: newOp() }, 'wid'], [{ wid: 7, op: newOp() }, 'wid'],
      [{ wid }, 'op'], [{ wid, op: 'short' }, 'op'],
    ]) {
      const r = await b.post('withdrawals/claim', body);
      assert.deepEqual([r.status, r.body.err, r.body.field], [400, 'bad', field], JSON.stringify(body));
    }
    const none = await claimCall(b, 'WD0000000000000000');
    assert.deepEqual([none.status, none.body.err], [404, 'none']);
    assert.equal(q(env, "SELECT COUNT(*) AS n FROM admin_log WHERE action LIKE 'withdrawal%'")[0].n, 0);
    assert.equal(requestRow(env, wid).claimed_at, 0);
    assert.equal((await new (b.constructor)(env).post('withdrawals/claim', { wid, op: newOp() })).status, 401, 'only a logged-in admin');
  });

  test("a DELETE of the player's account waits for the answer of a request being paid", async () => {
    const env = freshEnv();
    const { p, wid } = await requester(env, 'DELWAIT');
    const b = await loggedIn(env);
    assert.equal((await claimCall(b, wid)).status, 200);
    const del = () => b.post('user/delete', { id: p.id, reason: 'asked to', confirm: 'DELWAIT', op: newOp() });
    const refused = await del();
    assert.deepEqual([refused.status, refused.body.err], [409, 'claimed']);
    assert.equal(refused.body.msg, 'A withdrawal of this player is being paid now: answer it first (PAID or REJECT), then DELETE.');
    assert.deepEqual([requestRow(env, wid).state, logRows(env, 'delete').length], ['requested', 0], 'nothing happened');
    assert.ok(q1(env, 'SELECT id FROM accounts WHERE id = ?', p.id));
    assert.equal((await answer(b, wid, 'paid', 'UTR 8')).status, 200);
    assert.deepEqual((await del()).body, { ok: true, again: false, deleted: true });
    assert.equal(requestRow(env, wid).state, 'paid', 'the paid request stays paid');
    audit(env);
  });
});

describe('CLAIM against the cancel, the cron and the answers', () => {
  test("the CLAIM and the player's CANCEL, each made to land inside the other: only the first changes the request", async () => {
    const env = autoEnv();
    const b = await loggedIn(env);
    // the claim lands while the cancel is on its way: claimed; the cancel is refused, nothing comes back
    const a = await requester(env, 'CLFIRST');
    const aBefore = wallet(env, a.p);
    const [cx, cl] = await cutIn(env, PLAYER_CANCEL, () => cancel(env, a.p, a.wid), () => claimCall(b, a.wid));
    assert.equal(cl.status, 200, JSON.stringify(cl.body));
    assert.deepEqual([cx.status, cx.body.err, cx.body.until], [409, 'claimed', T0 + WITHDRAW_WAIT]);
    assert.deepEqual([requestRow(env, a.wid).state, backRows(env, a.wid).length], ['requested', 0]);
    assert.deepEqual(wallet(env, a.p), aBefore);
    // the cancel lands while the claim is on its way: cancelled, the diamonds back once; the claim is refused
    const c = await requester(env, 'CXFIRST');
    const cBefore = wallet(env, c.p);
    const [late, first] = await cutIn(env, CLAIM_MARK, () => claimCall(b, c.wid), () => cancel(env, c.p, c.wid));
    assert.equal(first.status, 200, JSON.stringify(first.body));
    assert.deepEqual([late.status, late.body.err, late.body.result], [409, 'state', 'cancelled']);
    assert.deepEqual([requestRow(env, c.wid).by, requestRow(env, c.wid).claimed_at, backRows(env, c.wid).length], ['PLAYER', 0, 1]);
    assert.deepEqual(wallet(env, c.p), { coins: cBefore.coins + 100, win_coins: cBefore.win_coins + 100, deposit: cBefore.deposit });
    assert.equal(logRows(env, 'withdrawal_claimed').length, 1, 'only the claim that changed something');
    audit(env);
  });

  test('a refused PAID says why as its gate found it, even when a CLAIM lands right after it', async () => {
    const env = autoEnv();
    const b = await loggedIn(env);
    const { wid } = await requester(env, 'JUSTAFTER');
    const [paid, cl] = await cutAfter(env, ANSWER_MARK, () => answer(b, wid, 'paid', 'UTR 6'), () => claimCall(b, wid));
    assert.equal(cl.status, 200, JSON.stringify(cl.body));
    assert.deepEqual([paid.status, paid.body.err, paid.body.until], [409, 'claim', T0 + WITHDRAW_WAIT], 'not "the account is gone"');
    assert.deepEqual([requestRow(env, wid).state, requestRow(env, wid).claimed_by], ['requested', 'owner']);
    assert.equal((await answer(b, wid, 'paid', 'UTR 6')).status, 200, 'claimed now: PAID again is taken');
    audit(env);
  });

  test("the CLAIM and the cron's return, each made to land inside the other: only the first changes the request", async () => {
    const env = autoEnv();
    const b = await loggedIn(env);
    // the cron found it due; the claim lands before the cron's batch: not returned, the owner's to pay
    const a = await requester(env, 'CLAIMWINS');
    const aBefore = wallet(env, a.p);
    makeDue(env, a.wid);
    const [, cl] = await cutIn(env, CRON_RETURN, () => sweep(env), () => claimCall(b, a.wid));
    assert.deepEqual([cl.status, cl.body.until], [200, T0 + CLAIM_WAIT], 'due already: CLAIM_WAIT from the claim');
    assert.deepEqual([requestRow(env, a.wid).state, backRows(env, a.wid).length], ['requested', 0]);
    assert.deepEqual(wallet(env, a.p), aBefore);
    // the cron's return lands while the claim is on its way: returned, the claim refused ("Do not pay it")
    const c = await requester(env, 'CRONWINS');
    const cBefore = wallet(env, c.p);
    makeDue(env, c.wid);
    const [late] = await cutIn(env, CLAIM_MARK, () => claimCall(b, c.wid), () => sweep(env));
    assert.deepEqual([late.status, late.body.err, late.body.by, late.body.result], [409, 'state', 'SERVER', 'returned']);
    assert.deepEqual([requestRow(env, c.wid).note, requestRow(env, c.wid).claimed_at, backRows(env, c.wid).length], [BACK_NOTES.late, 0, 1]);
    assert.deepEqual(wallet(env, c.p), { coins: cBefore.coins + 100, win_coins: cBefore.win_coins + 100, deposit: cBefore.deposit });
    audit(env);
  });

  test("CLAIM, its claimer's PAID or REJECT, another admin's REJECT, CANCEL and the cron all at once, again and again: one end each; once claimed, only its claimer ends it", async () => {
    const env = autoEnv();
    const owner = await loggedIn(env);
    const helper = await loggedIn(env, 'helper', { ip: '203.0.113.9' });
    const seen = new Set();
    let seed = 7; // (a small seeded source: the same orders every run)
    const rnd = (n) => {
      seed = (Math.imul(seed, 1103515245) + 12345) >>> 0;
      return (seed >>> 16) % n;
    };
    for (let i = 0; i < 40; i++) {
      const { p, wid } = await requester(env, `RACE${i}`);
      const before = wallet(env, p);
      makeDue(env, wid);
      const action = i % 2 ? 'paid' : 'rejected';
      const calls = [
        () => claimCall(owner, wid),
        () => answer(owner, wid, action, 'by hand'),
        () => answer(helper, wid, 'rejected', 'duplicate'),
        () => cancel(env, p, wid),
        () => sweep(env),
      ];
      // a random order, each call started `gap` turns after the one before it (0: all at once)
      const order = calls.map((_, k) => k);
      for (let k = order.length - 1; k > 0; k--) {
        const j = rnd(k + 1);
        [order[k], order[j]] = [order[j], order[k]];
      }
      const gap = rnd(5);
      const outs = await Promise.all(calls.map((f, k) => turns(order.indexOf(k) * gap + rnd(2)).then(f)));
      let end = requestRow(env, wid);
      if (end.state === 'requested') {
        // his PAID came before his CLAIM: refused, so he has not paid yet; claimed now, he pays and presses it again
        assert.deepEqual([action, outs[1].status, outs[1].body.err, end.claimed_by], ['paid', 409, 'claim', 'owner'], JSON.stringify(end));
        assert.equal((await answer(owner, wid, action, 'by hand')).status, 200);
        end = requestRow(env, wid);
        seen.add('PAID again');
      }
      seen.add(`${end.by}:${end.state}`);
      if (end.claimed_at > 0) assert.equal(end.by, 'owner', `claimed first, so only its claimer ended it (${JSON.stringify(end)})`);
      if (end.state === 'paid') assert.equal(end.claimed_by, 'owner', 'paid only once claimed');
      const backs = backRows(env, wid).length;
      if (end.state === 'paid') {
        assert.equal(backs, 0);
        assert.equal(wallet(env, p).win_coins, before.win_coins);
      } else {
        assert.equal(backs, 1, JSON.stringify(end));
        assert.equal(wallet(env, p).win_coins, before.win_coins + 100);
      }
      assert.ok(logRows(env, 'withdrawal_claimed').filter((r) => r.target === wid).length <= 1);
      audit(env);
    }
    // the races ended in several ways (of: the claimer's PAID, pressed again or not, and REJECT, the other admin's REJECT, the
    // cancel, the cron; each of them also has its own test above)
    assert.ok(seen.size >= 4, `several ends: ${[...seen].sort()}`);
  });
});

// BOUNCED (MONEY_AUTO W5; withdrawals.js bounced): the bank returned the owner's payment of a paid
// request; its diamonds go back to the player, once, whoever presses it.
const bouncedCall = (b, wid, note, op = newOp()) => b.post('withdrawals/bounced', { wid, note, op });

describe('BOUNCED: the bank returned the payment of a paid request', () => {
  test('the diamonds go back to WINNING once; the request reads "returned by bank" for the player, the list and the books', async () => {
    const env = freshEnv();
    const { p, wid } = await requester(env, 'BOUNCEME');
    const b = await loggedIn(env);
    clock.add(MIN);
    assert.equal((await answer(b, wid, 'paid', 'UTR 777')).status, 200);
    const paidWallet = wallet(env, p);
    clock.add(60 * MIN);
    const op = newOp();
    const r = await bouncedCall(b, wid, 'UPI account closed', op);
    assert.deepEqual(r.body, { ok: true, again: false, state: 'rejected', back_to: p.id });
    assert.deepEqual(wallet(env, p), { coins: paidWallet.coins + 100, win_coins: paidWallet.win_coins + 100, deposit: paidWallet.deposit });
    assert.deepEqual(q1(env, 'SELECT state, by, note, done_at, bounced_at, bounced_by FROM withdrawals WHERE wid = ?', wid), {
      state: 'rejected', by: 'owner', note: BACK_NOTES.bounced, done_at: T0 + MIN, bounced_at: T0 + 61 * MIN, bounced_by: 'owner',
    }, 'PAID by and when stay; BOUNCED says what happened');
    assert.deepEqual(backRows(env, wid), [{ pid: p.id, d: 100, w: 100 }]);
    const [row] = logRows(env, 'withdrawal_bounced');
    assert.deepEqual([row.user, row.target, row.reason, row.at], ['owner', wid, 'UPI account closed', T0 + 61 * MIN]);
    assert.deepEqual(row.detail, {
      player: p.id, name: 'BOUNCEME', upi: 'pl***@okaxis', amount: 100, paid: { by: 'owner', at: T0 + MIN, note: 'UTR 777' },
      state: { before: 'paid', after: 'rejected' }, back_to: p.id, winning: { before: paidWallet.win_coins, after: paidWallet.win_coins + 100 },
    });
    // the player reads it (every game shows a rejected request and its note)
    const rows = (await get(env, p, '/v1/tx')).body.rows;
    assert.deepEqual(rows.slice(0, 2).map((x) => [x.kind, x.reason, x.withdrawal]), [
      ['withdraw_back', 'Withdrawal returned by the bank: diamonds returned', { upi: 'player@okaxis', state: 'rejected', note: BACK_NOTES.bounced }],
      ['withdraw', 'Withdrawal to player@okaxis (returned by bank)', { upi: 'player@okaxis', state: 'rejected', note: BACK_NOTES.bounced }],
    ]);
    assert.ok(rows[0].reason.length <= 64, 'within the 64 characters 1.12 and 1.13 show');
    // the panel: the list, the user page, the books
    const listed = (await b.get('withdrawals', { state: 'rejected' })).body.list[0];
    assert.deepEqual([listed.wid, listed.result, listed.bounced_at, listed.bounced_by, listed.by], [wid, 'bounced', T0 + 61 * MIN, 'owner', 'owner']);
    assert.deepEqual((await b.get('user', { id: p.id })).body.withdrawals.map((w) => [w.wid, w.result]), [[wid, 'bounced']]);
    assert.deepEqual((await b.get('ledger', { ref: wid })).body.list.map((x) => [x.kind, x.reason]), [
      ['withdraw_back', 'Withdrawal returned by the bank: diamonds returned'],
      ['withdraw', 'Withdrawal to player@okaxis (returned by bank)'],
    ]);
    // the same op again: the same answer, nothing more; another press: refused in words
    assert.deepEqual((await bouncedCall(b, wid, 'UPI account closed', op)).body, { ok: true, again: true, state: 'rejected', back_to: p.id });
    const twice = await bouncedCall(b, wid, 'again');
    assert.deepEqual([twice.status, twice.body.err, twice.body.result], [409, 'state', 'bounced']);
    assert.equal(twice.body.msg, 'The bank returned this payment (BOUNCED by owner): its diamonds went back to the player, who may ask again.');
    const claimed = await claimCall(b, wid);
    assert.deepEqual([claimed.status, claimed.body.result, claimed.body.msg], [409, 'bounced', twice.body.msg]);
    assert.equal(backRows(env, wid).length, 1);
    assert.equal(logRows(env, 'withdrawal_bounced').length, 1);
    // the diamonds are WINNING again: the player may ask again
    assert.equal((await post(env, p, '/v1/withdraw', { upi: 'right@okaxis', amount: 100 })).status, 200);
    audit(env);
  });

  test('only on a paid request; two admins at once: once; after RESTORE COINS to the phone the player uses now; a deleted account: "gone"', async () => {
    const env = freshEnv();
    const owner = await loggedIn(env);
    const helper = await loggedIn(env, 'helper', { ip: '203.0.113.9' });
    // waiting, rejected: refused, nothing moves
    const waiting = await requester(env, 'NOTPAID');
    const w1 = await bouncedCall(owner, waiting.wid);
    assert.deepEqual([w1.status, w1.body.err, w1.body.state, w1.body.result], [409, 'state', 'requested', '']);
    assert.equal(w1.body.msg, 'This request was not paid: answer it with PAID or REJECT.');
    assert.equal((await answer(owner, waiting.wid, 'rejected', 'wrong UPI')).status, 200);
    const w2 = await bouncedCall(owner, waiting.wid);
    assert.deepEqual([w2.status, w2.body.err, w2.body.result], [409, 'state', 'rejected']);
    assert.equal(backRows(env, waiting.wid).length, 1, 'the REJECT only');
    // two admins at the same moment: one gives the diamonds back
    const both = await requester(env, 'TWOADMINS');
    assert.equal((await answer(owner, both.wid, 'paid', 'UTR 1')).status, 200);
    const [x, y] = await Promise.all([bouncedCall(owner, both.wid), bouncedCall(helper, both.wid)]);
    assert.deepEqual([x.status, y.status].sort(), [200, 409]);
    assert.equal(backRows(env, both.wid).length, 1);
    assert.equal(wallet(env, both.p).win_coins, 150);
    // RESTORE COINS since: to the account the player uses now
    const moved = await requester(env, 'OLDPHONE2');
    assert.equal((await answer(owner, moved.wid, 'paid', 'UTR 2')).status, 200);
    const fresh = new Player('NEWPHONE2', { ip: '198.51.100.251' });
    await hello(env, fresh);
    assert.equal((await post(env, fresh, '/v1/recover', { code: moved.recovery })).status, 200);
    const m = await bouncedCall(owner, moved.wid, 'name does not match');
    assert.deepEqual(m.body, { ok: true, again: false, state: 'rejected', back_to: fresh.id });
    assert.deepEqual(wallet(env, fresh), { coins: 150, win_coins: 150, deposit: 0 });
    // the account deleted since: nothing can go back
    const gone = await requester(env, 'DELETEDP');
    assert.equal((await answer(owner, gone.wid, 'paid', 'UTR 3')).status, 200);
    assert.equal((await owner.post('user/delete', { id: gone.p.id, reason: 'asked to', confirm: 'DELETEDP', op: newOp() })).status, 200);
    const g = await bouncedCall(owner, gone.wid);
    assert.deepEqual([g.status, g.body.err], [409, 'gone']);
    assert.equal(g.body.msg, "The player's account is gone (deleted, its coins written off), so the diamonds cannot go back.");
    assert.deepEqual(q1(env, 'SELECT state, bounced_at FROM withdrawals WHERE wid = ?', gone.wid), { state: 'paid', bounced_at: 0 });
    audit(env);
  });

  test('the money audit sees diamonds given back twice, or given back for a paid request', async () => {
    const env = freshEnv();
    const b = await loggedIn(env);
    // a coins-back row for a request, kept in step with the wallet (as a change without its gate would write)
    const giveBack = (p, wid) => {
      q(env, `INSERT INTO ledger (pid, d, w, kind, ref, at, bal, note)
        SELECT id, 100, 100, 'withdraw_back', ?, ?, coins + 100, 'by hand' FROM accounts WHERE id = ?`, wid, Date.now(), p.id);
      q(env, 'UPDATE accounts SET coins = coins + 100, win_coins = win_coins + 100 WHERE id = ?', p.id);
    };
    const undo = (p) => {
      q(env, "DELETE FROM ledger WHERE note = 'by hand'");
      q(env, 'UPDATE accounts SET coins = coins - 100, win_coins = win_coins - 100 WHERE id = ?', p.id);
    };
    const a = await requester(env, 'AUDITED');
    assert.equal((await answer(b, a.wid, 'paid', 'UTR 5')).status, 200);
    assert.equal((await bouncedCall(b, a.wid)).status, 200);
    audit(env);
    giveBack(a.p, a.wid);
    assert.throws(() => audit(env), /given back at most once/, 'a bounced request given back twice');
    undo(a.p);
    audit(env);
    const c = await requester(env, 'AUDITED2');
    assert.equal((await answer(b, c.wid, 'paid', 'UTR 6')).status, 200);
    giveBack(c.p, c.wid);
    assert.throws(() => audit(env), /only for a rejected request/, 'a paid request given back');
  });

  test('bad input is refused before anything changes; an unknown request is 404; only a logged-in admin', async () => {
    const env = freshEnv();
    const { wid } = await requester(env, 'BADBOUNCE');
    const b = await loggedIn(env);
    assert.equal((await answer(b, wid, 'paid', 'UTR 4')).status, 200);
    for (const [body, field] of [
      [{ wid: 'WD123', op: newOp() }, 'wid'], [{ wid: wid.toLowerCase(), op: newOp() }, 'wid'], [{ wid, op: 'short' }, 'op'], [{ wid }, 'op'],
      [{ wid, op: newOp(), note: 'x'.repeat(121) }, 'note'], [{ wid, op: newOp(), note: 'two\nlines' }, 'note'], [{ wid, op: newOp(), note: 7 }, 'note'],
    ]) {
      const r = await b.post('withdrawals/bounced', body);
      assert.deepEqual([r.status, r.body.err, r.body.field], [400, 'bad', field], JSON.stringify(body));
    }
    const none = await bouncedCall(b, 'WD0000000000000000');
    assert.deepEqual([none.status, none.body.err], [404, 'none']);
    assert.equal(logRows(env, 'withdrawal_bounced').length, 0);
    assert.equal(q1(env, 'SELECT state FROM withdrawals WHERE wid = ?', wid).state, 'paid');
    assert.equal((await new (b.constructor)(env).post('withdrawals/bounced', { wid, op: newOp() })).status, 401);
  });
});

describe('the AUDIT LOG keeps no whole UPI ID (money v3 B8)', () => {
  test('PAID, REJECT and BOUNCED write it masked (2 characters, ***@, the handle); the request keeps it whole to be paid', async () => {
    const env = freshEnv();
    const b = await loggedIn(env);
    const paid = await requester(env, 'MASKPAID', { upi: 'ab.c-d_9@okicici' });
    const rejected = await requester(env, 'MASKREJ', { upi: 'zz@ybl' });
    assert.equal((await answer(b, paid.wid, 'paid', 'UTR 5')).status, 200);
    assert.equal((await answer(b, rejected.wid, 'rejected', 'wrong ID')).status, 200);
    clock.add(MIN);
    assert.equal((await bouncedCall(b, paid.wid, 'UPI account closed')).status, 200);
    assert.deepEqual(['withdrawal_paid', 'withdrawal_rejected', 'withdrawal_bounced'].map((a) => logRows(env, a)[0].detail.upi), ['ab***@okicici', 'zz***@ybl', 'ab***@okicici']);
    assert.equal(q1(env, "SELECT COUNT(*) AS n FROM admin_log WHERE detail LIKE '%ab.c-d_9%' OR detail LIKE '%zz@ybl%'").n, 0);
    assert.deepEqual(q(env, 'SELECT upi FROM withdrawals ORDER BY created, wid').map((r) => r.upi).sort(), ['ab.c-d_9@okicici', 'zz@ybl']);
    audit(env);
  });
});
